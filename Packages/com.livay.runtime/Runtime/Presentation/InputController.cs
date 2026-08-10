// S4 — Click-click input: click a piece to select, click a highlighted cell to move.
//
// State machine:
//   Idle   → (click own piece with legal moves) → Selected
//   Selected → (click highlight) → Apply + back to Idle
//   Selected → (click elsewhere)               → back to Idle
//
// Nothing here writes to GameState directly — all mutations go through GameController.Apply().

using System.Collections.Generic;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class InputController : MonoBehaviour
    {
        public GameController Controller;
        public HighlightManager Highlights;
        public Camera Cam;

        string _selectedPieceId;
        List<LegalMove> _legal;

        void Update()
        {
            if (Controller == null || !Controller.IsInitialised) return;
            if (Controller.State == null || Controller.State.Status != "playing") return;
            if (!Input.GetMouseButtonDown(0)) return;

            var cam = Cam != null ? Cam : Camera.main;
            if (cam == null) return;

            RaycastHit hit;
            if (!Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out hit)) return;

            var go = hit.collider.gameObject;

            // Priority 1: highlight disc → execute move
            if (_selectedPieceId != null && Highlights != null)
            {
                string node;
                if (Highlights.TryGetNode(go, out node))
                {
                    var legal = _legal != null ? _legal.Find(lm => lm.To == node) : null;
                    if (legal != null)
                    {
                        Highlights.Clear();
                        _selectedPieceId = null;
                        _legal = null;
                        Controller.Apply(new Command { Type = "move", Piece = legal.Piece, To = legal.To });
                    }
                    return;
                }
            }

            // Priority 2: piece → select and show highlights
            if (Controller.Spawner != null)
            {
                string pieceId;
                if (Controller.Spawner.TryGetPieceId(go, out pieceId))
                {
                    Highlights?.Clear();
                    _selectedPieceId = pieceId;
                    _legal = Controller.LegalMoves().FindAll(lm => lm.Piece == pieceId);
                    if (_legal.Count > 0 && Highlights != null)
                    {
                        var layout = BoardLayout.Compute(
                            Controller.Def, Controller.State, Controller.Spawner.CellSize);
                        Highlights.Show(_legal, layout);
                    }
                    return;
                }
            }

            // Anything else → deselect
            Highlights?.Clear();
            _selectedPieceId = null;
            _legal = null;
        }
    }
}
