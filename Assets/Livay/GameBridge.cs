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
using Livay.Runtime;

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

    /// **백 키가 앱을 죽이는 것을 막으려는 자리 — 아직 절반만 막는다.**
    ///
    /// 실측(2026-08-27, GameActivity + enableOnBackInvokedCallback=true, 에뮬레이터):
    ///
    ///   1회차 나가기: `wantsToQuit`도 `Escape`도 뜨지 않는다. 백 키를 GameActivity가
    ///                자기 콜백으로 처리하고, 그 결과로 호스트 쪽 경로가 돌아
    ///                `UnityPlayer.unload()`까지 간다. 프로세스가 산다.
    ///   2회차 나가기: `wantsToQuit`이 뜬다. **false를 돌려줘도 35ms 뒤
    ///                `Quitting process`가 찍히고 앱이 죽는다** — 거부권이 먹지 않는다.
    ///
    /// 그래서 이 핸들러는 지금 증상을 고치지 못한다. 남겨 두는 이유는 둘이다:
    /// 두 회차가 서로 다른 경로로 간다는 것을 이 로그가 보여 줬고, 다음 시도가
    /// 어디서부터 갈라지는지 알려면 이 자리가 있어야 한다.
    ///
    /// 판을 내리는 것과 프로세스를 죽이는 것은 다른 일이다. QuitGame이 quit 이벤트를
    /// 올리면 화면이 뒤로 가고 호스트가 게임을 내린다 — 백 키가 원하는 것은 그쪽이다.
    void OnEnable() { Application.wantsToQuit += OnWantsToQuit; }
    void OnDisable() { Application.wantsToQuit -= OnWantsToQuit; }

    bool OnWantsToQuit()
    {
        Debug.Log("[GameBridge] quit requested — 게임만 내리고 프로세스는 유지한다");
        QuitGame("");
        return false;
    }

    /// 안드로이드 백 키가 Escape로 오는 경로. **이 기기에서는 한 번도 뜨지 않았다** —
    /// enableOnBackInvokedCallback이 켜져 있어 백 키가 키 이벤트로 내려오지 않는다.
    /// 그 값이 꺼진 조합에서는 이쪽으로 오므로 남겨 둔다. 두 경로가 겹쳐 불려도
    /// QuitGame은 안전하다(_bootGo가 이미 null이다).
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) QuitGame("");
    }

    // Called via UnitySendMessage("GameBridge", "LaunchGame", json).
    public void LaunchGame(string json)
    {
        // 앞 판을 지켜보던 WaitForReady를 먼저 세운다. 그것이 보는 것은 지역 변수가
        // 아니라 `_bootGo` 필드라, 여기서 새 판을 넣으면 **옛 코루틴이 새 판을 보며
        // 계속 돈다.** 그러면 둘 중 하나가 일어난다: ready가 두 번 가거나, 옛
        // 코루틴의 30초 시계가 먼저 끝나 멀쩡히 뜬 게임 위에 "timeout waiting for
        // game"이 덮인다(universe의 game_play_screen이 error를 실패 화면으로 그린다).
        //
        // 재실행은 예외 경로가 아니다 — 호스트는 Activity가 살아 있으면 인텐트 대신
        // LaunchGame 메시지를 보내고(GameHostPlugin.launchGame), 화면을 벗어날 때
        // 보내는 QuitGame은 기다려 주지 않는다. 두 개가 같은 프레임에 닿으면
        // QuitGame이 null로 바꾼 것을 옛 코루틴이 보기 전에 새 판이 들어선다.
        //
        // 이 컴포넌트가 시작하는 코루틴은 WaitForReady뿐이라 전부 세워도 안전하다.
        ClearGame();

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
        ClearGame();
        SendToFlutter(MakeEvent("quit", ""));
    }

    void ClearGame()
    {
        StopAllCoroutines();
        if (_bootGo != null)
        {
            // Disable immediately: Destroy is deferred, including the old camera.
            _bootGo.SetActive(false);
            Destroy(_bootGo);
            _bootGo = null;
        }
    }

    // Studio author preview: raw, unpublished definition; no network or auth token.
    public void LaunchDraft(string json)
    {
        ClearGame();
        try
        {
            var def = DefinitionLoader.Assert(json);
            _bootGo = new GameObject("DraftBoot");
            _bootGo.transform.SetParent(transform);
            var initial = Engine.CreateInitialState(def);
            _bootGo.AddComponent<BoardRenderer>().Render(def, initial);
            // Boardless games still need a camera for the IMGUI readout.
            if (Camera.main == null)
            {
                var cameraGo = new GameObject("Draft Camera");
                cameraGo.transform.SetParent(_bootGo.transform);
                cameraGo.tag = "MainCamera";
                var camera = cameraGo.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.10f, 0.11f, 0.13f);
            }
            var spawner = _bootGo.AddComponent<PieceSpawner>();
            // With no KindMap/address, SpawnInitial uses primitives synchronously.
            var spawn = spawner.SpawnInitial(def, initial);
            while (spawn.MoveNext()) { }
            var ctrl = _bootGo.AddComponent<GameController>();
            ctrl.Spawner = spawner;
            ctrl.Viewer = ""; // Explicit author view, including hidden information.
            ctrl.Init(def);
            _bootGo.AddComponent<TableReadoutView>().Controller = ctrl;
            if (def.Board != null)
            {
                var input = _bootGo.AddComponent<InputController>();
                input.Controller = ctrl;
                input.Highlights = _bootGo.AddComponent<HighlightManager>();
            }
            SendToFlutter(MakeEvent("ready", def.Id));
        }
        catch (System.Exception e)
        {
            ClearGame();
            SendToFlutter(MakeEvent("error", "draft failed: " + e.Message));
        }
    }

    // ---------------------------------------------------------------
    // Unity → Flutter
    // ---------------------------------------------------------------

    // Sends an event JSON string to the Flutter side via platform bridge.
    // The native host app must register a listener before Unity starts.
    public static void SendToFlutter(string eventJson)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        LivayRuntimeEvent(eventJson);
#elif UNITY_IOS && !UNITY_EDITOR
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

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void LivayRuntimeEvent(string json);
#endif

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
