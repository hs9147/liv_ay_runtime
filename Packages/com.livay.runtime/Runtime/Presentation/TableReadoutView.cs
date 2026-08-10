// Draws the boardless readout, and offers the legal moves as buttons.
//
// Deliberately IMGUI: a uGUI version needs a canvas, prefabs and font assets in
// the scene before anything appears, and none of that is what the DoD is asking
// about. This shows the market, every player's holdings and what may be done
// next, with no scene setup at all.
//
// The buttons come from Engine.LegalMoves via GameController — the UI never
// decides what is playable. Re-deriving that here would be the B2 violation the
// architecture exists to prevent, and the two answers would drift.

using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class TableReadoutView : MonoBehaviour
    {
        public GameController Controller;

        [Tooltip("Offer the current legal moves as buttons. Off = read-only display.")]
        public bool Interactive = true;

        [Tooltip("Screen rect for the panel.")]
        public Rect Area = new Rect(12f, 12f, 460f, 620f);

        Vector2 _scroll;

        void OnGUI()
        {
            if (Controller == null || !Controller.IsInitialised) return;

            GUILayout.BeginArea(Area, GUI.skin.box);
            GUILayout.Label(TableReadout.Text(Controller.Def, Controller.Rendered));

            if (Interactive && Controller.State.Status == "playing")
            {
                GUILayout.Space(8f);
                var legal = Controller.LegalMoves();
                GUILayout.Label(legal.Count + " legal move(s)");
                _scroll = GUILayout.BeginScrollView(_scroll);
                foreach (var move in legal)
                {
                    if (GUILayout.Button(TableReadout.Describe(move))) Controller.Apply(TableReadout.ToCommand(move));
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }

    }
}
