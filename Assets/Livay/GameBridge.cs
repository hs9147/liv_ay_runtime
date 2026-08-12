// S-E — Flutter ↔ Unity message bridge for Unity as a Library (결정 26).
//
// Flutter (native layer) → Unity:
//   UnitySendMessage("GameBridge", "LaunchGame", jsonPayload)
//   UnitySendMessage("GameBridge", "QuitGame", "")
//
// Unity → Flutter (native layer):
//   iOS:     GameBridge.SendToFlutter(json)  →  [[UnityBridge shared] onEvent:json]
//   Android: GameBridge.SendToFlutter(json)  →  com.livay.runtime.UnityBridge.onEvent(json)
//
// JSON for LaunchGame:
//   { "gameId": "bg_xxx", "baseUrl": "https://...", "authToken": "eyJ...", "viewer": "" }
//
// JSON for events sent to Flutter:
//   { "type": "ready"|"error"|"quit", "message": "..." }
//
// Lifecycle: NetworkBoot is created on LaunchGame and destroyed on QuitGame.
// Only one game runs at a time — LaunchGame while a game is running replaces it.

using System.Collections;
using UnityEngine;
using Livay.Runtime.Presentation;

public class GameBridge : MonoBehaviour
{
    // The single live NetworkBoot created by LaunchGame.
    GameObject _bootGo;

    // ---------------------------------------------------------------
    // Flutter → Unity
    // ---------------------------------------------------------------

    // Called via UnitySendMessage("GameBridge", "LaunchGame", json).
    public void LaunchGame(string json)
    {
        if (_bootGo != null)
            Destroy(_bootGo);

        LaunchParams p;
        try { p = JsonUtility.FromJson<LaunchParams>(json); }
        catch (System.Exception e)
        {
            SendToFlutter("{\"type\":\"error\",\"message\":\"bad json: " + e.Message + "\"}");
            return;
        }

        if (string.IsNullOrEmpty(p.gameId) || string.IsNullOrEmpty(p.baseUrl))
        {
            SendToFlutter("{\"type\":\"error\",\"message\":\"gameId and baseUrl are required\"}");
            return;
        }

        _bootGo = new GameObject("NetworkBoot");
        _bootGo.transform.SetParent(transform);
        var boot = _bootGo.AddComponent<NetworkBoot>();
        boot.GameId = p.gameId;
        boot.BaseUrl = p.baseUrl;
        boot.AuthToken = p.authToken ?? "";
        boot.Viewer = p.viewer ?? "";
        StartCoroutine(WaitForReady(boot));
    }

    // Called via UnitySendMessage("GameBridge", "QuitGame", "").
    public void QuitGame(string unused)
    {
        if (_bootGo != null)
        {
            Destroy(_bootGo);
            _bootGo = null;
        }
        SendToFlutter("{\"type\":\"quit\",\"message\":\"\"}");
    }

    // ---------------------------------------------------------------
    // Unity → Flutter
    // ---------------------------------------------------------------

    // Sends an event JSON string to the Flutter side via platform bridge.
    // The native host app must register a listener before Unity starts.
    public static void SendToFlutter(string eventJson)
    {
#if UNITY_IOS && !UNITY_EDITOR
        _SendEvent(eventJson);
#elif UNITY_ANDROID && !UNITY_EDITOR
        using (var bridge = new AndroidJavaClass("com.livay.runtime.UnityBridge"))
            bridge.CallStatic("onEvent", eventJson);
#else
        Debug.Log("[GameBridge] SendToFlutter: " + eventJson);
#endif
    }

    // ---------------------------------------------------------------
    // Internals
    // ---------------------------------------------------------------

    IEnumerator WaitForReady(NetworkBoot boot)
    {
        // NetworkBoot.Start() is a coroutine; wait until it logs ready or fails.
        // We detect completion by polling IsInitialised on the GameController.
        float timeout = 30f;
        float elapsed = 0f;
        GameController ctrl = null;

        while (elapsed < timeout)
        {
            yield return null;
            elapsed += Time.deltaTime;
            if (_bootGo == null) yield break; // QuitGame was called

            if (ctrl == null)
                ctrl = _bootGo.GetComponentInChildren<GameController>();

            if (ctrl != null && ctrl.IsInitialised)
            {
                SendToFlutter("{\"type\":\"ready\",\"message\":\"" + ctrl.Def?.Id + "\"}");
                yield break;
            }
        }

        SendToFlutter("{\"type\":\"error\",\"message\":\"timeout waiting for game\"}");
    }

    [System.Serializable]
    struct LaunchParams
    {
        public string gameId;
        public string baseUrl;
        public string authToken;
        public string viewer;
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void _SendEvent(string json);
#endif
}
