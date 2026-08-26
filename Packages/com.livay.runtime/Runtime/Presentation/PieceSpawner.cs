// S2/S3 — Spawns piece GameObjects from GameState and keeps them in sync.
//
// S2: SpawnInitial() — loads each piece's prefab from Addressables (or falls
//     back to a primitive capsule per U6) and places it at its board position.
// S3: SyncToState() — moves existing GameObjects to match a new GameState;
//     call this after every Engine.ApplyCommand().
//
// Coordinate convention: board layout is in the XZ plane.
// BoardLayout.Compute() returns Vector2(x, y); world position = (x, 0, y).
// This keeps y-axis as "up" for lighting / camera, matching Unity's default.
//
// State is authoritative — this component only reads GameState, never writes it.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Livay.Runtime.Presentation
{
    public class PieceSpawner : MonoBehaviour
    {
        public PieceKindMap KindMap;

        // Address convention: livay/kindmap/{gameId}
        // NetworkBoot sets this before SpawnInitial; BoardTestBoot uses the inspector KindMap.
        [Tooltip("Addressables address of the PieceKindMap for this game. " +
                 "Leave blank to use the inspector KindMap field.")]
        public string KindMapAddress;

        [Tooltip("World-space units between adjacent board cells.")]
        public float CellSize = 1f;

        // pieceId → live GameObject (or fallback primitive)
        readonly Dictionary<string, GameObject> _live = new Dictionary<string, GameObject>();

        // Addressables handles kept for proper release on destroy.
        readonly List<AsyncOperationHandle<GameObject>> _handles =
            new List<AsyncOperationHandle<GameObject>>();

        AsyncOperationHandle<PieceKindMap> _kindMapHandle;

        // ------------------------------------------------------------------
        // S2: Initial spawn
        // ------------------------------------------------------------------

        // Pre-creates GameObjects for ALL pieces in def.Pieces, including those in
        // reserve (SetActive false). This lets SyncToState handle any transition —
        // board→board, board→reserve, reserve→board — without additional spawning.
        public IEnumerator SpawnInitial(GameDefinition def, GameState state)
        {
            if (def.Pieces == null) yield break;

            if (KindMap == null && !string.IsNullOrEmpty(KindMapAddress))
            {
                _kindMapHandle = Addressables.LoadAssetAsync<PieceKindMap>(KindMapAddress);
                yield return _kindMapHandle;
                if (_kindMapHandle.Status == AsyncOperationStatus.Succeeded)
                {
                    KindMap = _kindMapHandle.Result;
                }
                else
                {
                    Addressables.Release(_kindMapHandle);
                    _kindMapHandle = default;

                    const string defaultAddress = "livay/kindmap/default";
                    if (KindMapAddress != defaultAddress)
                    {
                        Debug.LogWarning("[PieceSpawner] KindMap not found for '" + KindMapAddress +
                                         "'; falling back to '" + defaultAddress + "'.");
                        _kindMapHandle = Addressables.LoadAssetAsync<PieceKindMap>(defaultAddress);
                        yield return _kindMapHandle;
                        if (_kindMapHandle.Status == AsyncOperationStatus.Succeeded)
                            KindMap = _kindMapHandle.Result;
                        else
                        {
                            Debug.LogWarning("[PieceSpawner] Default KindMap also failed; spawning dummy capsules (U6).");
                            Addressables.Release(_kindMapHandle);
                            _kindMapHandle = default;
                        }
                    }
                    else
                    {
                        Debug.LogWarning("[PieceSpawner] KindMap load failed for '" + KindMapAddress +
                                         "'; spawning dummy capsules (U6).");
                    }
                }
            }

            var layout = BoardLayout.Compute(def, state, CellSize);

            foreach (var pieceDef in def.Pieces)
            {
                string pieceId = pieceDef.Id;
                string node = null;
                state.Pieces?.TryGetValue(pieceId, out node);

                // Position: on-board pieces use layout; reserve pieces get origin.
                Vector2 pos = Vector2.zero;
                if (node != null) layout.TryGetValue(node, out pos);

                string kind = pieceDef.Kind ?? "pawn";
                AssetReferenceGameObject prefabRef = KindMap != null ? KindMap.Get(kind) : null;

                if (prefabRef == null || !prefabRef.RuntimeKeyIsValid())
                {
                    var go = SpawnFallback(pieceId, kind, pos, pieceDef.Owner, def);
                    go.SetActive(node != null);
                    continue;
                }

                var handle = prefabRef.InstantiateAsync(
                    new Vector3(pos.x, 0f, pos.y), Quaternion.identity, transform);
                yield return handle;

                if (handle.Status == AsyncOperationStatus.Succeeded)
                {
                    handle.Result.name = pieceId;
                    Paint(handle.Result, pieceDef.Owner, def);
                    handle.Result.SetActive(node != null);
                    _live[pieceId] = handle.Result;
                    _handles.Add(handle);
                }
                else
                {
                    Debug.LogWarning("[PieceSpawner] Load failed for kind '" + kind + "' (piece '" + pieceId + "'); using fallback.");
                    Addressables.Release(handle);
                    var go = SpawnFallback(pieceId, kind, pos, pieceDef.Owner, def);
                    go.SetActive(node != null);
                }
            }
        }

        // ------------------------------------------------------------------
        // S3: Sync existing objects to a new state
        // ------------------------------------------------------------------

        public void SyncToState(GameDefinition def, GameState state)
        {
            if (state.Pieces == null) return;

            var layout = BoardLayout.Compute(def, state, CellSize);

            foreach (var pair in state.Pieces)
            {
                string pieceId = pair.Key;
                string node = pair.Value;

                GameObject go;
                if (!_live.TryGetValue(pieceId, out go) || go == null) continue;

                if (node == null)
                {
                    go.SetActive(false); // sent to reserve
                    continue;
                }

                go.SetActive(true);
                Vector2 pos;
                if (layout.TryGetValue(node, out pos))
                    go.transform.position = new Vector3(pos.x, 0f, pos.y);
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        GameObject SpawnFallback(string pieceId, string kind, Vector2 pos, string owner, GameDefinition def)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = pieceId + " [" + kind + "]";
            go.transform.SetParent(transform);
            go.transform.position = new Vector3(pos.x, 0f, pos.y);
            go.transform.localScale = new Vector3(0.4f, 0.5f, 0.4f);
            Paint(go, owner, def);
            _live[pieceId] = go;
            return go;
        }

        /// 누구의 말인지는 **색으로만** 알 수 있다. 대체 캡슐은 종류도 모양도 같으므로,
        /// 칠하지 않으면 두 사람의 돌이 구별되지 않는다 — 틱택토 판이 그냥 캡슐 아홉 개가 된다.
        ///
        /// CreatePrimitive의 기본 머티리얼은 Standard이고, 빌드에서 그 셰이더가 스트리핑되면
        /// **말이 통째로 마젠타로 나온다**(판이 겪은 것과 같은 실패). Unlit으로 칠한다.
        static void Paint(GameObject go, string owner, GameDefinition def)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer == null) return;
            var unlit = UnlitShader();
            if (unlit != null) renderer.material = new Material(unlit);
            renderer.material.color = OwnerColor(owner, def);
        }

        /// 첫 번째 플레이어가 흰 돌, 두 번째가 검은 돌 — 판 위의 관습 그대로다.
        /// 셋 이상이면 이어서 배정한다. 색은 `turn.order`가 아니라 `players`로 정한다:
        /// 차례는 돌아가지만 누구의 돌인지는 게임 내내 바뀌지 않는다.
        static readonly Color[] OwnerPalette =
        {
            new Color(0.94f, 0.94f, 0.92f),   // 흰 돌
            new Color(0.12f, 0.12f, 0.14f),   // 검은 돌
            new Color(0.80f, 0.30f, 0.30f),
            new Color(0.30f, 0.50f, 0.85f),
        };

        static Color OwnerColor(string owner, GameDefinition def)
        {
            if (def?.Players != null && owner != null)
            {
                var index = def.Players.IndexOf(owner);
                if (index >= 0) return OwnerPalette[index % OwnerPalette.Length];
            }
            return new Color(0.6f, 0.6f, 0.6f);
        }

        static Shader _unlit;
        static bool _unlitSearched;

        static Shader UnlitShader()
        {
            if (_unlitSearched) return _unlit;
            _unlitSearched = true;
            _unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            if (_unlit == null)
                Debug.LogWarning("[PieceSpawner] unlit 셰이더가 빌드에 없다 — 말 색이 기본값으로 " +
                                 "나온다. GraphicsSettings의 Always Included Shaders를 보라.");
            return _unlit;
        }

        public bool TryGetPieceId(GameObject go, out string pieceId)
        {
            foreach (var pair in _live)
                if (pair.Value == go) { pieceId = pair.Key; return true; }
            pieceId = null;
            return false;
        }

        static string FindKind(GameDefinition def, string pieceId)
        {
            if (def.Pieces != null)
                foreach (var p in def.Pieces)
                    if (p.Id == pieceId) return p.Kind ?? "pawn";
            return "pawn";
        }

        void OnDestroy()
        {
            foreach (var h in _handles)
                if (h.IsValid()) Addressables.Release(h);
            _handles.Clear();
            if (_kindMapHandle.IsValid()) Addressables.Release(_kindMapHandle);
        }
    }
}
