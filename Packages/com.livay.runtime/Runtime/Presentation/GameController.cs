// S3 — Game loop: the single point where state transitions happen.
//
// Every call to Apply() goes through Engine.ApplyCommand() and immediately
// notifies the PieceSpawner. Nothing else may write to the GameState — this
// class is the only gate, enforcing the architecture rule from the handover doc:
//
//   "게임 상태를 바꾸는 유일한 경로는 커맨드 → Rules Engine이다."
//
// Consumers (UI, replay, AI) call Apply() and read State; they never call
// Engine directly. LegalMoves() is provided for highlight queries.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class GameController : MonoBehaviour
    {
        public PieceSpawner Spawner;

        [Tooltip("Whose eyes the board is drawn through. Empty = show everything, " +
                 "which is only correct for hotseat play on one screen.")]
        public string Viewer;

        GameDefinition _def;
        GameState _state;

        public GameDefinition Def => _def;
        public GameState State => _state;
        public bool IsInitialised => _def != null;

        /// The state as `Viewer` may see it — a hidden runner's square, another player's
        /// hand and every deck's order are redacted out of it.
        ///
        /// Drawing `State` instead leaks that information into the scene, where a
        /// player can read it off the screen or out of a screenshot, and nothing about
        /// the game looks wrong while it happens. Engine calls still take `_state`:
        /// visibility is a projection for the renderer, never a second source of truth.
        public GameState Rendered
        {
            get
            {
                return string.IsNullOrEmpty(Viewer) ? _state : Engine.View(_def, _state, Viewer);
            }
        }

        public void Init(GameDefinition def)
        {
            _def = def;
            _state = Engine.CreateInitialState(def);
            Spawner?.SyncToState(_def, Rendered);
        }

        /// What a UI may offer now — not just the active player's moves. See
        /// TableReadout.PlayableMoves: a vote game leaves the active list empty while
        /// other players still owe commands, and a UI driven by that shows a stuck game.
        public List<LegalMove> LegalMoves()
        {
            return TableReadout.PlayableMoves(_def, _state);
        }

        // Applies cmd and syncs the spawner. Throws EngineError on illegal input.
        public GameState Apply(Command cmd)
        {
            _state = Engine.ApplyCommand(_def, _state, cmd);
            Spawner?.SyncToState(_def, Rendered);
            return _state;
        }

        // Replays a recorded command sequence with a configurable pause between steps.
        // Yields control each step so the spawner's position updates are visible.
        public IEnumerator PlayReplay(IList<Command> commands, float stepDelay = 0.3f)
        {
            foreach (var cmd in commands)
            {
                Apply(cmd);
                yield return new WaitForSeconds(stepDelay);
            }
        }
    }
}
