// S3: 판을 세운다 — BoardLayout이 계산한 좌표에 실제로 무엇인가를 놓는 자리.
//
// 여기가 없던 동안 화면에는 말만 있었다. 초기 상태에 보드 위 말이 없는 게임
// (틱택토처럼 전부 reserve에서 시작하는 것)은 **빈 화면**이었고, 판이 어디인지
// 알 방법이 없었다.
//
// 좌표 규약은 PieceSpawner와 같다: BoardLayout은 Vector2(x, y)를 주고 월드 위치는
// (x, 0, y)다. 타일은 말보다 낮게 깔린다 — 같은 높이면 말이 판에 묻힌다.
//
// **에셋을 쓰지 않는다.** 프리미티브로 그린다. Game Package의 `assets/`(U6)는 아직
// 절반이고, 판이 보이는 것과 판이 예쁜 것은 다른 문제다. 에셋이 붙으면 여기를
// 갈아 끼우면 된다 — 그때까지 작가는 자기 보드의 모양과 크기를 볼 수 있어야 한다.

using System.Collections.Generic;
using Livay.Runtime;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class BoardRenderer : MonoBehaviour
    {
        [Tooltip("PieceSpawner와 같은 값이어야 판과 말이 겹친다.")]
        public float CellSize = 1f;

        [Tooltip("타일 두께. 말(높이 0.5)보다 훨씬 낮아야 묻히지 않는다.")]
        public float Thickness = 0.05f;

        [Tooltip("squareGrid에서 번갈아 칠하는 두 색. 좌표를 눈으로 세는 데 쓴다.")]
        public Color Light = new Color(0.82f, 0.82f, 0.78f);
        public Color Dark = new Color(0.42f, 0.45f, 0.50f);

        [Tooltip("판을 담고도 남는 여백. 1이면 판이 화면에 꽉 찬다.")]
        public float ViewMargin = 1.25f;

        readonly List<GameObject> _tiles = new List<GameObject>();
        GameObject _rig;
        static Shader _unlit;
        static bool _unlitSearched;

        /// 빌드에 남아 있는 unlit 셰이더. 없으면 null — 그때는 기본 머티리얼로 두고,
        /// 색이 이상해도 판의 모양과 위치는 볼 수 있게 한다.
        static Shader UnlitShader()
        {
            if (_unlitSearched) return _unlit;
            _unlitSearched = true;
            _unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            if (_unlit == null)
                Debug.LogWarning("[BoardRenderer] unlit 셰이더가 빌드에 없다 — 타일 색이 " +
                                 "기본값으로 나온다. GraphicsSettings의 Always Included Shaders를 보라.");
            return _unlit;
        }

        /// 판을 다시 세운다. 이미 세운 것이 있으면 걷어낸다 — 게임을 바꿔 실행할 때
        /// 옛 판이 남아 두 판이 겹치는 것을 막는다.
        public void Render(GameDefinition def, GameState state)
        {
            Clear();
            if (def?.Board == null) return;

            var layout = BoardLayout.Compute(def, state, CellSize);
            if (layout.Count == 0) return;

            var board = Board.Build(def, state);
            var square = def.Board.Type != "hex" && def.Board.Type != "nodeGraph";

            foreach (var pair in layout)
            {
                var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = "Cell_" + pair.Key;
                tile.transform.SetParent(transform);
                tile.transform.position = new Vector3(pair.Value.x, -Thickness * 0.5f, pair.Value.y);
                tile.transform.localScale = square
                    ? new Vector3(CellSize * 0.98f, Thickness, CellSize * 0.98f)
                    // 격자가 아니면 칸 개념이 없다 — 노드를 점으로 세운다.
                    : new Vector3(CellSize * 0.55f, Thickness, CellSize * 0.55f);

                // 타일은 클릭 대상이 아니다. 콜라이더를 남기면 말을 고르려는 클릭을
                // 판이 가로챈다(InputController는 레이캐스트로 말을 찾는다).
                var collider = tile.GetComponent<Collider>();
                if (collider != null) Destroy(collider);

                var renderer = tile.GetComponent<Renderer>();
                if (renderer != null)
                {
                    // CreatePrimitive의 기본 머티리얼은 Standard다. 빌드에서 그 셰이더가
                    // 스트리핑되면 **판 전체가 마젠타로 나온다** — 형태는 맞는데 색이
                    // 없어서 무엇이 잘못됐는지 알기 어려운 종류의 실패다.
                    //
                    // 타일은 평면이라 조명 계산이 필요 없다. Unlit이면 조명 설정에도
                    // 기대지 않는다(Bootstrap 씬에는 조명도 없었다).
                    var unlit = UnlitShader();
                    if (unlit != null) renderer.material = new Material(unlit);
                    renderer.material.color = ColorFor(board, pair.Key, square);
                }

                _tiles.Add(tile);
            }

            FrameBoard(layout);
        }

        /// 판이 화면에 들어오게 카메라를 놓고, 없으면 만든다.
        ///
        /// **Bootstrap 씬에는 카메라도 조명도 없다.** UaaL로 띄우는 씬이라 GameBridge
        /// 하나만 들고 있고, 그래서 지금까지 3D는 무엇을 세워도 보이지 않았다 —
        /// 합법수 버튼(Canvas)만 보이니 "판이 없다"와 "판을 못 본다"가 구분되지 않았다.
        ///
        /// 판 크기는 게임마다 다르다(3×3부터 8×8까지). 크기를 아는 자리가 여기이므로
        /// 여기서 맞춘다 — 씬에 고정 카메라를 두면 어떤 판은 잘리고 어떤 판은 점이 된다.
        void FrameBoard(Dictionary<string, Vector2> layout)
        {
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var p in layout.Values)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            var center = (min + max) * 0.5f;
            // 한 칸짜리 판도 있다 — 크기가 0이면 카메라가 판에 붙는다.
            var span = Mathf.Max(max.x - min.x, max.y - min.y, CellSize) + CellSize;

            var cam = Camera.main;
            if (cam == null)
            {
                _rig = new GameObject("Livay Camera");
                _rig.transform.SetParent(transform);
                _rig.tag = "MainCamera";
                cam = _rig.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f);

                // 조명도 없다. 없으면 타일이 검은 덩어리로만 보인다.
                var lightGo = new GameObject("Livay Light");
                lightGo.transform.SetParent(_rig.transform);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
                lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }

            // 위에서 비스듬히 내려다본다 — 정수리에서 보면 말의 높이가 사라지고,
            // 옆에서 보면 뒷줄이 앞줄에 가린다.
            const float pitch = 55f;

            // **세로와 가로를 둘 다 본다.** fieldOfView는 세로 기준이라, 세로로 긴
            // 화면(휴대폰)에서는 가로 시야가 훨씬 좁다. 세로만 맞추면 판이 좌우로
            // 잘린다 — 3×3 판에서 가운데 세 칸만 화면에 남는 식이다.
            var half = span * 0.5f * ViewMargin;
            var vTan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var hTan = vTan * Mathf.Max(cam.aspect, 0.01f);
            var distance = Mathf.Max(half / vTan, half / hTan);
            var target = new Vector3(center.x, 0f, center.y);
            var back = Quaternion.Euler(pitch, 0f, 0f) * Vector3.back;

            cam.transform.position = target - back * distance;
            cam.transform.LookAt(target);
        }

        public void Clear()
        {
            foreach (var t in _tiles)
                if (t != null) Destroy(t);
            _tiles.Clear();
            // 우리가 만든 카메라만 걷는다. 호스트가 씬에 둔 카메라는 우리 것이 아니다.
            if (_rig != null) Destroy(_rig);
            _rig = null;
        }

        /// squareGrid는 칸을 번갈아 칠한다 — 체스판의 그 관례가 좌표를 세는 일을
        /// 눈으로 할 수 있게 만든다. 좌표가 없는 보드는 한 색이다.
        Color ColorFor(Board board, string node, bool square)
        {
            if (!square) return Light;
            var c = board.CoordOf(node);
            if (c == null || c.Length < 2) return Light;
            return (c[0] + c[1]) % 2 == 0 ? Dark : Light;
        }

        void OnDestroy() => Clear();
    }
}
