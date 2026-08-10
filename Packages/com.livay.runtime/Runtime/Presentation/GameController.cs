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

        GameDefinition _def;
        GameState _state;

        public GameDefinition Def => _def;
        public GameState State => _state;
        public bool IsInitialised => _def != null;

        public void Init(GameDefinition def)
        {
            _def = def;
            _state = Engine.CreateInitialState(def);
        }

        public List<LegalMove> LegalMoves()
        {
            return Engine.LegalMoves(_def, _state);
        }

        // Applies cmd and syncs the spawner. Throws EngineError on illegal input.
        public GameState Apply(Command cmd)
        {
            _state = Engine.ApplyCommand(_def, _state, cmd);
            Spawner?.SyncToState(_def, _state);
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
