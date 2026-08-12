using Newtonsoft.Json;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    // Overlays the serialized game state as text for non-board games (Splendor, etc.)
    // where there are no board pieces to look at. Wire up in BoardTestBoot.
    public class TableReadoutView : MonoBehaviour
    {
        private string _text = "";
        private GUIStyle _style;

        public void Refresh(GameState state)
        {
            _text = LivayJson.ToJObject(state).ToString(Formatting.Indented);
        }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_text)) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label);
                _style.normal.textColor = Color.white;
                _style.fontSize = 11;
                _style.wordWrap = false;
                _style.padding = new RectOffset(8, 8, 8, 8);
            }
            GUI.Box(new Rect(0, 0, 380, Screen.height), GUIContent.none);
            GUI.Label(new Rect(4, 4, 372, Screen.height - 8), _text, _style);
        }
    }
}
