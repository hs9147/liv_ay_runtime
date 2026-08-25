// S2/S3/S4 boot script, driven by the contract's own fixtures.
//
// It used to run a definition hand-written into this file and check three
// hand-written positions. That proves the renderer agrees with whoever typed the
// expectations. Reading the fixture instead makes the contract the authority:
// the same definitions and command sequences the conformance suite replays are
// what appears on screen, so a fixture change moves the picture too, and the
// expected position of every piece is derived from BoardLayout rather than typed
// in.
//
// Wire up: add to a root GameObject, assign PieceKindMap from
// Assets/Livay/PieceKindMap.asset, and check the console.
//
// Requires liv_ay_contract checked out beside this project, or LIVAY_FIXTURES
// pointing at its fixtures directory. Without it the scene reports that and
// stops — it does not fall back to something that merely looks like it worked.

using System.Collections;
using System.IO;
using UnityEngine;
using Livay.Runtime;
using Livay.Runtime.Presentation;

public class BoardTestBoot : MonoBehaviour
{
    public PieceKindMap KindMap;

    [Tooltip("Fixture id under liv_ay_contract/fixtures. Board games (chess, checkers, " +
             "janggi, well-gonu) show pieces; boardless ones (splendor-mini — the Phase 3b " +
             "DoD) are played entirely from the readout panel.")]
    public string Fixture = "chess";

    [Tooltip("Seconds between replayed commands.")]
    public float StepDelay = 0.35f;

    IEnumerator Start()
    {
        var fixtures = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
        if (string.IsNullOrEmpty(fixtures))
        {
            Debug.LogError("[Boot] no fixtures — check out liv_ay_contract beside this project " +
                           "or set LIVAY_FIXTURES.");
            yield break;
        }

        var dir = Path.Combine(fixtures, Fixture);
        var def = DefinitionLoader.Assert(File.ReadAllText(Path.Combine(dir, "definition.json")));
        var replay = LivayJson.Parse<ReplayFile>(File.ReadAllText(Path.Combine(dir, "replay.json")));
        Debug.Log("[Boot] " + Fixture + ": " + replay.Commands.Count + " recorded commands");

        var initial = Engine.CreateInitialState(def);

        // S3 — 판. 에디터에서 픽스처를 열 때도 보드가 보여야 좌표를 눈으로 짚는다.
        var boardGo = new GameObject("BoardRenderer");
        boardGo.AddComponent<BoardRenderer>().Render(def, initial);

        // S2 — spawn the fixture's opening position.
        var spawnerGo = new GameObject("PieceSpawner");
        var spawner = spawnerGo.AddComponent<PieceSpawner>();
        spawner.KindMap = KindMap;
        spawner.CellSize = 1f;
        yield return StartCoroutine(spawner.SpawnInitial(def, initial));
        Debug.Log("[Boot] S2 spawn done. Children: " + spawnerGo.transform.childCount);

        // S3 — replay the recorded commands, checking the board after each one.
        var ctrlGo = new GameObject("GameController");
        var ctrl = ctrlGo.AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Init(def);

        var faults = VerifyBoard(def, ctrl, spawnerGo, "initial");
        for (var i = 0; i < replay.Commands.Count; i++)
        {
            ctrl.Apply(replay.Commands[i]);
            yield return new WaitForSeconds(StepDelay);
            faults += VerifyBoard(def, ctrl, spawnerGo, "after command " + (i + 1));
        }
        Debug.Log("[Boot] S3 replay complete — status " + ctrl.State.Status +
                  ", winner " + (ctrl.State.Winner ?? "none") + ", misplaced " + faults);

        // S4 — back to the opening, then hand the board to the mouse.
        ctrl.Init(def);

        var hlGo = new GameObject("HighlightManager");
        var hl = hlGo.AddComponent<HighlightManager>();

        var inputGo = new GameObject("InputController");
        var input = inputGo.AddComponent<InputController>();
        input.Controller = ctrl;
        input.Highlights = hl;

        // S6 — a boardless game has nothing to raycast, so the readout is the whole
        // interface for it. Shown for every game: on a board it is a scoreboard, and
        // for splendor it is the game.
        var readoutGo = new GameObject("TableReadout");
        var readout = readoutGo.AddComponent<TableReadoutView>();
        readout.Controller = ctrl;

        Debug.Log(def.Board == null
            ? "[Boot] S6 ready — no board; play from the readout buttons."
            : "[Boot] S4 ready — click a piece then click a yellow disc to move.");
    }

    /// Every on-board piece must stand where the layout puts its node. The expected
    /// position comes from the same module the spawner uses, so this catches a
    /// renderer that stopped following state — not a typo in a hand-written table.
    static int VerifyBoard(GameDefinition def, GameController ctrl, GameObject spawnerGo, string label)
    {
        var layout = BoardLayout.Compute(def, ctrl.State, ctrl.Spawner.CellSize);
        var faults = 0;
        foreach (var entry in ctrl.Rendered.Pieces)
        {
            if (entry.Value == null) continue;               // in reserve, nothing drawn
            Vector2 expected;
            if (!layout.TryGetValue(entry.Value, out expected)) continue;   // boardless game
            var child = Find(spawnerGo, entry.Key);
            if (child == null)
            {
                Debug.LogWarning("[Boot] " + label + ": " + entry.Key + " missing");
                faults++;
                continue;
            }
            var pos = child.position;
            if (Mathf.Abs(pos.x - expected.x) > 0.01f || Mathf.Abs(pos.z - expected.y) > 0.01f)
            {
                Debug.LogWarning("[Boot] " + label + ": " + entry.Key + " at (" + pos.x + "," + pos.z +
                                 ") expected (" + expected.x + "," + expected.y + ")");
                faults++;
            }
        }
        return faults;
    }

    static Transform Find(GameObject spawnerGo, string pieceId)
    {
        // Addressables names the object just pieceId; the fallback path uses "pieceId [kind]".
        var child = spawnerGo.transform.Find(pieceId);
        if (child != null) return child;
        foreach (Transform t in spawnerGo.transform)
        {
            if (t.name.StartsWith(pieceId + " [")) return t;
        }
        return null;
    }
}
