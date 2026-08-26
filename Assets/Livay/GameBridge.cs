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
// Android host launch (UaaL): the Flutter host starts UnityPlayerGameActivity with a
// string extra "livay.launch" carrying the same JSON as LaunchGame. Start() reads it, so
// the host does not have to guess when GameBridge is alive — waiting for that would mean
// polling UnitySendMessage until something sticks.
//
// Lifecycle: NetworkBoot is created on LaunchGame and destroyed on QuitGame.
// Only one game runs at a time — LaunchGame while a game is running replaces it.

using System.Collections;
using Newtonsoft.Json;
using UnityEngine;
using Livay.Runtime.Presentation;

public class GameBridge : MonoBehaviour
{
    // The single live NetworkBoot created by LaunchGame.
    GameObject _bootGo;

    // Extra key the Android host puts the launch payload under. The host side of this
    // name is GameHostPlugin.EXTRA_LAUNCH — the two move together.
    const string LaunchExtra = "livay.launch";

    // ---------------------------------------------------------------
    // Host start-up
    // ---------------------------------------------------------------

    void Start()
    {
        var pending = PendingLaunchFromIntent();
        // 이 한 줄이 "브리지가 살아 있다"는 유일한 증거다. 없으면 인텐트가 비어서
        // 조용한 것인지, 게임 루프가 안 돌아 Start까지 오지도 못한 것인지 구분할 수
        // 없다 — 그 둘은 화면에서 똑같이 "아무 일도 안 일어남"으로 보인다.
        Debug.Log("[GameBridge] Start — pending launch: " +
                  (string.IsNullOrEmpty(pending) ? "(none)" : pending));
        if (!string.IsNullOrEmpty(pending))
            LaunchGame(pending);
    }

    // Reads the launch payload the host attached to the activity intent, if any.
    // Returns null off Android, or when the host did not attach one (editor play,
    // a launch that will arrive by UnitySendMessage instead).
    static string PendingLaunchFromIntent()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
                return intent.Call<string>("getStringExtra", LaunchExtra);
        }
        catch (System.Exception e)
        {
            // Not fatal: the host can still send LaunchGame. But a silent null here would
            // look exactly like "the host launched nothing", so say which one it was.
            Debug.LogWarning("[GameBridge] could not read launch intent: " + e.Message);
            return null;
        }
#else
        return null;
#endif
    }

    // ---------------------------------------------------------------
    // Flutter → Unity
    // ---------------------------------------------------------------

    /// 안드로이드 백 키는 KeyCode.Escape로 온다. **Unity는 그것을 스스로 처리하지
    /// 않는다** — 실측에서 백 키를 눌러도 아무 일이 없었고, 게임에 들어가면 앱을
    /// 죽이는 것 말고 나갈 길이 없었다(UnityPlayerGameActivity의 moveTaskToBack은
    /// 백 키가 아니라 onUnityPlayerUnloaded의 처리다).
    ///
    /// 여기서 Activity를 닫지는 않는다. QuitGame이 quit 이벤트를 올리면 화면이 그것을
    /// 받아 뒤로 가고, 그 dispose가 호스트의 quit()을 불러 Activity를 끝낸다 — 한
    /// 바퀴가 이미 깔려 있고 시작점만 없었다.
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) QuitGame("");
    }

    // Called via UnitySendMessage("GameBridge", "LaunchGame", json).
    public void LaunchGame(string json)
    {
        if (_bootGo != null)
            Destroy(_bootGo);

        LaunchParams p;
        try { p = JsonConvert.DeserializeObject<LaunchParams>(json); }
        catch (System.Exception e)
        {
            SendToFlutter(MakeEvent("error", "bad json: " + e.Message));
            return;
        }

        if (string.IsNullOrEmpty(p.gameId) || string.IsNullOrEmpty(p.baseUrl))
        {
            SendToFlutter(MakeEvent("error", "gameId and baseUrl are required"));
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
        SendToFlutter(MakeEvent("quit", ""));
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
        // Capture NetworkBoot failures immediately so the caller gets a real reason
        // rather than a 30-second timeout. OnFailure fires before Start() yields.
        string failureReason = null;
        boot.OnFailure = reason => { failureReason = reason; };

        float timeout = 30f;
        float elapsed = 0f;
        GameController ctrl = null;

        while (elapsed < timeout)
        {
            yield return null;
            elapsed += Time.deltaTime;
            if (_bootGo == null) yield break; // QuitGame was called

            if (failureReason != null)
            {
                SendToFlutter(MakeEvent("error", failureReason));
                yield break;
            }

            if (ctrl == null)
                ctrl = _bootGo.GetComponentInChildren<GameController>();

            if (ctrl != null && ctrl.IsInitialised)
            {
                SendToFlutter(MakeEvent("ready", ctrl.Def?.Id ?? ""));
                yield break;
            }
        }

        SendToFlutter(MakeEvent("error", "timeout waiting for game"));
    }

    static string MakeEvent(string type, string message) =>
        JsonConvert.SerializeObject(new { type, message });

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
