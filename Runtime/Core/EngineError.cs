using System;

namespace Livay.Runtime
{
    /// Carries the reference engine's error code (ILLEGAL_MOVE, GAME_ENDED, …) so a
    /// caller can react to the kind of refusal rather than parse a message.
    public class EngineError : Exception
    {
        public readonly string Code;

        public EngineError(string code) : base(code) { Code = code; }
        public EngineError(string code, string message) : base(message) { Code = code; }
    }
}
