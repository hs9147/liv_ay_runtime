// S4 — Click input for the two shapes a move takes on a board.
//
// MOVING a piece already on the board (chess, checkers, gonu):
//   Idle     → (click own piece with legal moves) → Selected
//   Selected → (click highlight)                  → Apply + back to Idle
//   Selected → (click elsewhere)                  → back to Idle
//
// PLACING a piece from reserve (tic-tac-toe, gomoku, azul): there is nothing to select —
// the rule names a destination and the engine takes the piece from reserve itself. So the
// empty squares that accept a stone are highlighted whenever it is somebody's turn, and
// clicking one places there. Without this a `place` game has no input at all: the pieces
// are in reserve, so there is no object on the board to click.
//
// Whose stone appears is not decided here. `place` moves belong to the player to move, and
// PieceSpawner paints each piece by its owner — so the colours alternate because the turn
// does, not because anything here tracks it.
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

        // 놓을 자리 하이라이트는 **상태가 바뀔 때만** 다시 그린다. 엔진이 명령마다 새
        // GameState를 돌려주므로 참조 비교로 충분하다 — 매 프레임 지웠다 그리면 깜빡인다.
        GameState _placeShownFor;
        List<LegalMove> _placeMoves;

        void Update()
        {
            if (Controller == null || !Controller.IsInitialised) return;
            if (Controller.State == null || Controller.State.Status != "playing") return;
            RefreshPlaceHighlights();

            if (!Input.GetMouseButtonDown(0)) return;

            var cam = Cam != null ? Cam : Camera.main;
            if (cam == null) return;

            RaycastHit hit;
            if (!Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out hit)) return;

            var go = hit.collider.gameObject;

            // Priority 0: a place highlight → put a stone there. Checked first because a
            // place game never has a selection, so nothing below can claim the click.
            if (_selectedPieceId == null && _placeMoves != null && _placeMoves.Count > 0 && Highlights != null)
            {
                string placeNode;
                if (Highlights.TryGetNode(go, out placeNode))
                {
                    var chosen = _placeMoves.Find(lm => lm.To == placeNode);
                    if (chosen != null)
                    {
                        Highlights.Clear();
                        _placeMoves = null;
                        _placeShownFor = null;
                        Controller.Apply(new Command { Type = "place", To = chosen.To });
                    }
                    return;
                }
            }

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
                    _placeMoves = null;
                    _placeShownFor = null;   // 선택이 풀리면 놓을 자리를 다시 그린다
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
            _placeShownFor = null;
        }

        /// 놓을 수 있는 빈 칸을 보여 준다. 고른 말이 있을 때는 그 말의 갈 자리가
        /// 하이라이트를 쓰고 있으므로 건드리지 않는다.
        void RefreshPlaceHighlights()
        {
            if (Highlights == null || _selectedPieceId != null) return;
            if (ReferenceEquals(_placeShownFor, Controller.State)) return;
            _placeShownFor = Controller.State;

            _placeMoves = Controller.LegalMoves().FindAll(lm => lm.Rule == "place");
            Highlights.Clear();
            if (_placeMoves.Count == 0) return;

            var layout = BoardLayout.Compute(
                Controller.Def, Controller.State, Controller.Spawner != null ? Controller.Spawner.CellSize : 1f);
            Highlights.Show(_placeMoves, layout);
        }
    }
}
