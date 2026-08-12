// S2/S3/S4 boot script.
//
// S2: spawns pieces at correct board positions.
// S3: verifies SyncToState positions across a 3-step replay, then logs result.
// S4: wires InputController + HighlightManager for manual click-click play.
//
// Wire up: add to root GameObject, assign PieceKindMap from Assets/Livay/PieceKindMap.asset.

using System.Collections;
using UnityEngine;
using Livay.Runtime;
using Livay.Runtime.Presentation;

public class BoardTestBoot : MonoBehaviour
{
    public PieceKindMap KindMap;

    IEnumerator Start()
    {
        var def = DefinitionLoader.Assert(StepGameDef());

        // S2 — spawn
        var spawnerGo = new GameObject("PieceSpawner");
        var spawner = spawnerGo.AddComponent<PieceSpawner>();
        spawner.KindMap = KindMap;
        spawner.CellSize = 1f;
        yield return StartCoroutine(spawner.SpawnInitial(def, Engine.CreateInitialState(def)));
        Debug.Log("[Boot] S2 spawn done. Children: " + spawnerGo.transform.childCount);

        // S3 — controller + position verification
        var ctrlGo = new GameObject("GameController");
        var ctrl = ctrlGo.AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Init(def);

        VerifyPos(spawnerGo, "wp0", 0, 0, "initial");

        ctrl.Apply(new Command { Type = "move", Piece = "wp0", To = "r1c0" });
        yield return new WaitForSeconds(0.1f);
        VerifyPos(spawnerGo, "wp0", 0, 1, "after step 1");

        ctrl.Apply(new Command { Type = "move", Piece = "bp0", To = "r2c3" });
        yield return new WaitForSeconds(0.1f);
        VerifyPos(spawnerGo, "bp0", 3, 2, "after step 2");

        ctrl.Apply(new Command { Type = "move", Piece = "wp0", To = "r2c0" });
        yield return new WaitForSeconds(0.1f);
        VerifyPos(spawnerGo, "wp0", 0, 2, "after step 3");

        Debug.Log("[Boot] S3 verification complete. Status: " + ctrl.State.Status);

        // S4 — reset to initial positions, wire input
        ctrl.Init(def);
        spawner.SyncToState(def, ctrl.State);

        var hlGo = new GameObject("HighlightManager");
        var hl = hlGo.AddComponent<HighlightManager>();

        var inputGo = new GameObject("InputController");
        var input = inputGo.AddComponent<InputController>();
        input.Controller = ctrl;
        input.Highlights = hl;

        Debug.Log("[Boot] S4 ready — click a piece then click a yellow disc to move.");
    }

    static void VerifyPos(GameObject spawnerGo, string pieceId, float ex, float ez, string label)
    {
        // Addressables path names the GO just pieceId; fallback path uses "pieceId [kind]".
        Transform child = spawnerGo.transform.Find(pieceId);
        if (child == null)
        {
            // Try prefix scan for fallback naming convention.
            foreach (Transform t in spawnerGo.transform)
                if (t.name.StartsWith(pieceId + " [")) { child = t; break; }
        }
        if (child == null) { Debug.LogWarning("[Boot] " + label + ": " + pieceId + " not found"); return; }
        var pos = child.position;
        bool ok = Mathf.Abs(pos.x - ex) < 0.01f && Mathf.Abs(pos.z - ez) < 0.01f;
        Debug.Log("[Boot] " + label + ": " + pieceId + " at (x=" + pos.x + ",z=" + pos.z + ") expect (" + ex + "," + ez + ") " + (ok ? "OK" : "FAIL"));
    }

    // 4×4 squareGrid. Both pawns can move in either row direction.
    static string StepGameDef()
    {
        return @"{
  ""schemaVersion"": ""1.1.0"",
  ""id"": ""step-test"",
  ""metadata"": { ""name"": { ""ko"": ""이동 테스트"" } },
  ""board"": { ""type"": ""squareGrid"", ""width"": 4, ""height"": 4 },
  ""players"": [""white"", ""black""],
  ""turn"": { ""order"": [""white"", ""black""], ""mode"": ""sequential"" },
  ""pieces"": [
    { ""id"": ""wp0"", ""owner"": ""white"", ""node"": ""r0c0"", ""kind"": ""pawn"" },
    { ""id"": ""bp0"", ""owner"": ""black"", ""node"": ""r3c3"", ""kind"": ""pawn"" }
  ],
  ""moves"": [
    { ""id"": ""advance"", ""rule"": ""step"",
      ""params"": { ""vectors"": [[0,1],[0,-1]], ""target"": ""move-or-capture"" } }
  ],
  ""winConditions"": [
    { ""primitive"": ""noLegalMoves"", ""subject"": ""active"", ""outcome"": ""activeLoses"" }
  ]
}";
    }
}
