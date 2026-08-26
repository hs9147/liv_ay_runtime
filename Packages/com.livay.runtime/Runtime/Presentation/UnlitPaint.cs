// 판·말·하이라이트가 같은 이유로 같은 셰이더를 쓴다.
//
// CreatePrimitive의 기본 머티리얼은 Standard다. 빌드에서 그 셰이더가 스트리핑되면
// `Shader.Find("Standard")`가 **null을 돌려주고**, 색을 칠하려던 오브젝트가 마젠타로
// 나오거나(머티리얼이 남은 경우) 아예 안 보인다(new Material(null)이 던진 경우).
//
// 실측에서 세 번 겪었다: 판이 마젠타로 나왔고(§보드 렌더링 기록), 말이 같은 위험에
// 있었고, 하이라이트는 **아무것도 그려지지 않아** 돌을 놓을 자리가 보이지 않았다.
//
// 이 셋은 전부 평면이거나 단색이라 조명 계산이 필요 없다. Unlit이면 조명 설정에도
// 기대지 않는다 — Bootstrap 씬에는 조명이 없었다.

using UnityEngine;

namespace Livay.Runtime.Presentation
{
    internal static class UnlitPaint
    {
        static Shader _unlit;
        static bool _searched;
        static bool _warned;

        /// 빌드에 남아 있는 unlit 셰이더. 없으면 null이고, 부르는 쪽은 기본 머티리얼을
        /// 그대로 둔다 — null로 Material을 만들면 그 오브젝트는 통째로 사라진다.
        public static Shader Shader()
        {
            if (_searched) return _unlit;
            _searched = true;
            _unlit = UnityEngine.Shader.Find("Unlit/Color") ?? UnityEngine.Shader.Find("Sprites/Default");
            return _unlit;
        }

        /// 렌더러를 unlit으로 갈아 끼우고 색을 칠한다. 셰이더가 없으면 색만 바꾼다.
        public static void Apply(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            var unlit = Shader();
            if (unlit != null)
            {
                renderer.material = new Material(unlit);
            }
            else if (!_warned)
            {
                _warned = true;
                Debug.LogWarning("[UnlitPaint] unlit 셰이더가 빌드에 없다 — 색이 기본값으로 " +
                                 "나온다. GraphicsSettings의 Always Included Shaders를 보라.");
            }
            renderer.material.color = color;
        }
    }
}
