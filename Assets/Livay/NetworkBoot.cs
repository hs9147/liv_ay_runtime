// The chain end to end: a game id becomes a game you can play.
//
// BoardTestBoot does the same wiring from a contract checkout on disk, which is
// what the conformance work needs and what no player has. This one asks the
// backend for a PUBLISHED package, so the game came from an author through
// Studio rather than from this repository.
//
// Wire up: add to a root GameObject, fill in BaseUrl / GameId / AuthToken, press play.
// The KindMap is loaded from Addressables at livay/kindmap/{GameId}.
// Board games get pieces on nodes; boardless ones (the
// Phase 3b DoD) get the readout panel and are played from its buttons.
//
// Version 0 asks for the latest. A saved game or a replay must pass the version it
// was played under instead — "latest" replays yesterday's commands against today's
// rules.

using System.Collections;
using UnityEngine;
using Livay.Runtime;
using Livay.Runtime.Package;
using Livay.Runtime.Presentation;

public class NetworkBoot : MonoBehaviour
{
    [Tooltip("universe-api root, e.g. https://<host>. Not app-api — receiving a "
             + "published package moved to its own deployment unit.")]
    public string BaseUrl;

    [Tooltip("Published game to open, e.g. bg_1a2b3c4d5e6f.")]
    public string GameId;

    [Tooltip("0 = latest published version. Anything else pins that version.")]
    public int Version;

    [Tooltip("Firebase ID token of the signed-in user. The endpoint requires one.")]
    public string AuthToken;

    [Tooltip("Whose eyes to draw through. Empty = show everything — correct only for " +
             "hotseat play on one screen, and wrong for any game with hidden information.")]
    public string Viewer;

    // Invoked immediately when the fetch fails, before yielding. GameBridge registers
    // this so it can forward the reason without waiting for the 30-second timeout.
    public System.Action<string> OnFailure;

    IEnumerator Start()
    {
        var client = new GamePackageClient { BaseUrl = BaseUrl, AuthToken = AuthToken };

        GamePackage package = null;
        GameDefinition def = null;
        string failure = null;

        yield return StartCoroutine(client.Fetch(GameId, Version,
            (p, d) => { package = p; def = d; },
            e => failure = e));

        if (def == null)
        {
            // Stopping here is the point. A boot that carried on with a placeholder
            // would put something playable on screen that is not the author's game.
            var msg = failure ?? "no definition";
            Debug.LogError("[NetworkBoot] " + msg);
            OnFailure?.Invoke(msg);
            yield break;
        }

        Debug.Log("[NetworkBoot] " + package.Name + " v" + package.Version +
                  " (contract " + package.ContractVersion + ")");

        var initial = Engine.CreateInitialState(def);

        // 판을 먼저 세운다. 말보다 뒤에 세우면 한 프레임 동안 말이 허공에 뜬다.
        var boardGo = new GameObject("BoardRenderer");
        boardGo.transform.SetParent(transform);
        boardGo.AddComponent<BoardRenderer>().Render(def, initial);

        var spawnerGo = new GameObject("PieceSpawner");
        spawnerGo.transform.SetParent(transform);
        var spawner = spawnerGo.AddComponent<PieceSpawner>();
        spawner.KindMapAddress = "livay/kindmap/" + GameId;
        yield return StartCoroutine(spawner.SpawnInitial(def, initial));

        var ctrlGo = new GameObject("GameController");
        ctrlGo.transform.SetParent(transform);
        var ctrl = ctrlGo.AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Viewer = Viewer;
        ctrl.Init(def);

        var readoutGo = new GameObject("TableReadout");
        readoutGo.transform.SetParent(transform);
        var readout = readoutGo.AddComponent<TableReadoutView>();
        readout.Controller = ctrl;

        if (def.Board != null)
        {
            var hlGo = new GameObject("HighlightManager");
            hlGo.transform.SetParent(transform);
            var hl = hlGo.AddComponent<HighlightManager>();

            var inputGo = new GameObject("InputController");
            inputGo.transform.SetParent(transform);
            var input = inputGo.AddComponent<InputController>();
            input.Controller = ctrl;
            input.Highlights = hl;
        }

        Debug.Log(def.Board == null
            ? "[NetworkBoot] ready — no board; play from the readout buttons."
            : "[NetworkBoot] ready — click a piece then click a yellow disc to move.");
    }
}
