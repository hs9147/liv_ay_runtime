// Inspector 필드 Fixture를 설정하면 해당 픽스처 모드로 동작.
//
// "chess"        — 32개 말 스폰, 21수 리플레이, misplaced:N 로그
// "splendor-mini" — 보드 말 없음, TableReadoutView 패널에 각 상태 표시 (S6)
//
// 픽스처 파일은 나란히 체크아웃된 liv_ay_contract 에서 읽는다.
// KindMap 은 Addressables 프리팹이 없는 종류에 대해 캡슐 폴백을 쓴다.

using System.Collections;
using System.Collections.Generic;
using System.IO;
using Livay.Runtime;
using Livay.Runtime.Presentation;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class BoardTestBoot : MonoBehaviour
{
    public PieceKindMap KindMap;
    public string Fixture = "chess";

    IEnumerator Start()
    {
        var fixturesDir = ConformanceRunner.FindFixtures(Application.dataPath);
        if (fixturesDir == null)
        {
            Debug.LogError("[Boot] liv_ay_contract 를 찾을 수 없습니다. LIVAY_FIXTURES 환경변수를 설정하세요.");
            yield break;
        }

        if (Fixture == "splendor-mini")
            yield return StartCoroutine(RunSplendorMini(fixturesDir));
        else
            yield return StartCoroutine(RunChess(fixturesDir));
    }

    IEnumerator RunSplendorMini(string fixturesDir)
    {
        var fixDir = Path.Combine(fixturesDir, "splendor-mini");
        var def = DefinitionLoader.Assert(File.ReadAllText(Path.Combine(fixDir, "definition.json")));
        var replay = JObject.Parse(File.ReadAllText(Path.Combine(fixDir, "replay.json")));

        var readoutGo = new GameObject("TableReadoutView");
        var readout = readoutGo.AddComponent<TableReadoutView>();

        var state = Engine.CreateInitialState(def);
        readout.Refresh(state);

        foreach (var cmd in (JArray)replay["commands"])
        {
            var command = LivayJson.Parse<Command>(cmd.ToString());
            state = Engine.ApplyCommand(def, state, command);
            readout.Refresh(state);
            yield return new WaitForSeconds(0.5f);
        }

        Debug.Log("[Boot] splendor-mini 완료. status=" + state.Status
            + " winner=" + (state.Winner ?? "none"));
    }

    IEnumerator RunChess(string fixturesDir)
    {
        var fixDir = Path.Combine(fixturesDir, "chess");
        var def = DefinitionLoader.Assert(File.ReadAllText(Path.Combine(fixDir, "definition.json")));
        var replay = JObject.Parse(File.ReadAllText(Path.Combine(fixDir, "replay.json")));

        var spawnerGo = new GameObject("PieceSpawner");
        var spawner = spawnerGo.AddComponent<PieceSpawner>();
        spawner.KindMap = KindMap;
        spawner.CellSize = 1f;
        yield return StartCoroutine(spawner.SpawnInitial(def, Engine.CreateInitialState(def)));
        Debug.Log("[Boot] chess 스폰 완료. 자식 수: " + spawnerGo.transform.childCount);

        var ctrlGo = new GameObject("GameController");
        var ctrl = ctrlGo.AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Init(def);

        foreach (var cmd in (JArray)replay["commands"])
        {
            ctrl.Apply(LivayJson.Parse<Command>(cmd.ToString()));
            yield return new WaitForSeconds(0.1f);
        }

        var layout = BoardLayout.Compute(def, ctrl.State, 1f);
        var misplaced = CountMisplaced(spawnerGo, ctrl.State, layout);
        Debug.Log("[Boot] chess 리플레이 완료. status=" + ctrl.State.Status
            + " misplaced: " + misplaced);
    }

    static int CountMisplaced(GameObject spawnerGo, GameState state, Dictionary<string, Vector2> layout)
    {
        var count = 0;
        foreach (var pair in state.Pieces)
        {
            var pieceId = pair.Key;
            var node = pair.Value;
            if (node == null) continue;

            Vector2 expected;
            if (!layout.TryGetValue(node, out expected)) continue;

            Transform child = spawnerGo.transform.Find(pieceId);
            if (child == null)
                foreach (Transform t in spawnerGo.transform)
                    if (t.name.StartsWith(pieceId + " [")) { child = t; break; }

            if (child == null || !child.gameObject.activeSelf) { count++; continue; }

            var pos = child.position;
            if (Mathf.Abs(pos.x - expected.x) > 0.01f || Mathf.Abs(pos.z - expected.y) > 0.01f)
                count++;
        }
        return count;
    }
}
