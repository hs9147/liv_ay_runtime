// Commands and legal moves (liv_ay_contract/engine/types.ts).
//
// The reference models these as discriminated unions on `type` / `rule`. C# gets
// one transport class each, dispatched on that same tag: a class hierarchy would
// buy nothing here and would make the replay files harder to deserialize, which
// is the only thing these types exist for.

using System.Collections.Generic;
using Newtonsoft.Json;

namespace Livay.Runtime
{
    public class Command
    {
        [JsonProperty("type")] public string Type;
        [JsonProperty("piece")] public string Piece;
        [JsonProperty("to")] public string To;
        [JsonProperty("resource")] public string Resource;
        [JsonProperty("card")] public string Card;
        /// The acting player. Simultaneous rounds have no single implicit mover.
        [JsonProperty("voter")] public string Voter;
        [JsonProperty("target")] public string Target;
        [JsonProperty("choice")] public string Choice;
        [JsonProperty("leader")] public string Leader;
        [JsonProperty("team")] public List<string> Team;
        /// Hand position, not a card id — the actor may not be able to see the card.
        [JsonProperty("index")] public int Index;
        [JsonProperty("with")] public string With;
        /// The one payload a player names rather than selects (axis E — bid).
        [JsonProperty("amount")] public int Amount;
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class LegalMove
    {
        [JsonProperty("rule")] public string Rule;
        [JsonProperty("piece")] public string Piece;
        [JsonProperty("to")] public string To;
        [JsonProperty("voter")] public string Voter;
        [JsonProperty("team")] public List<string> Team;
        [JsonProperty("index")] public int? Index;
        /// Piece id removed as a result; absent for non-capturing moves.
        [JsonProperty("captures")] public string Captures;
        /// Piece ids sent back to their starting node (hitReturn) — removed from nothing.
        [JsonProperty("returns")] public List<string> Returns;
        /// This move's rule declares chainCapture: a continuable capture keeps the turn.
        [JsonProperty("chain")] public bool? Chain;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("amount")] public int? Amount;
        /// "byRank": resolution compares ranks instead of replacing.
        [JsonProperty("resolve")] public string Resolve;
        [JsonProperty("die")] public string Die;
        [JsonProperty("cost")] public OrderedMap<int> Cost;
        [JsonProperty("effects")] public List<EffectDef> Effects;
        [JsonProperty("when")] public MoveWhen When;
        [JsonProperty("into")] public string Into;
        [JsonProperty("resource")] public string Resource;
        [JsonProperty("card")] public string Card;
        [JsonProperty("with")] public string With;
        [JsonProperty("give")] public OrderedMap<int> Give;
        [JsonProperty("get")] public OrderedMap<int> Get;
    }
}
