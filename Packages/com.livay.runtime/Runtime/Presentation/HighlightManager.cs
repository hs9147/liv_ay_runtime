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
        public float YOffset = 0.02f;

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
                go.transform.localScale = new Vector3(0.75f, 0.01f, 0.75f);

                var r = go.GetComponent<Renderer>();
                r.material = new Material(Shader.Find("Standard"));
                r.material.color = HighlightColor;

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
