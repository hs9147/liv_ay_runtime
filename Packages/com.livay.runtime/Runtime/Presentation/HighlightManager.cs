// S4 — Shows legal move destinations as flat yellow discs in the XZ plane.
// Call Show() after piece selection, Clear() on deselect or after Apply().
// Discs own a Collider so InputController's Raycast can hit them.

using System.Collections.Generic;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class HighlightManager : MonoBehaviour
    {
        [Tooltip("Y offset above board surface.")]
        // 판의 윗면이 y=0이다(BoardRenderer가 타일 중심을 -Thickness/2에 둔다). 0.02는
        // 너무 얇아 깊이 정밀도에서 판에 묻혔다 — 원반 아홉 개가 만들어졌는데 화면에는
        // 아무것도 없었다. 눈에 띄게 띄운다.
        public float YOffset = 0.12f;

        static readonly Color HighlightColor = new Color(1f, 0.85f, 0f, 0.8f);

        const string Prefix = "highlight:";

        readonly List<GameObject> _markers = new List<GameObject>();

        public void Show(IList<LegalMove> moves, Dictionary<string, Vector2> layout)
        {
            Clear();
            foreach (var lm in moves)
            {
                Vector2 pos;
                if (!layout.TryGetValue(lm.To, out pos)) continue;

                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = Prefix + lm.To;
                go.transform.SetParent(transform);
                go.transform.position = new Vector3(pos.x, YOffset, pos.y);
                go.transform.localScale = new Vector3(0.62f, 0.03f, 0.62f);

                // Standard로 칠하던 자리다. 빌드에서 그 셰이더가 스트리핑되면
                // Shader.Find가 null을 주고 하이라이트가 **하나도 그려지지 않는다** —
                // 실측에서 돌을 놓을 자리가 보이지 않았다.
                UnlitPaint.Apply(go.GetComponent<Renderer>(), HighlightColor);

                _markers.Add(go);
            }
        }

        // Returns true and sets node if go is one of our markers.
        public bool TryGetNode(GameObject go, out string node)
        {
            if (go.name.StartsWith(Prefix))
            {
                node = go.name.Substring(Prefix.Length);
                return true;
            }
            node = null;
            return false;
        }

        public void Clear()
        {
            foreach (var m in _markers)
                if (m != null) Destroy(m);
            _markers.Clear();
        }

        void OnDestroy() => Clear();
    }
}
