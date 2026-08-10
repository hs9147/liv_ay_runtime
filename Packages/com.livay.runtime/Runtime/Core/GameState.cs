// Runtime state (liv_ay_contract/engine/types.ts — GameState).
//
// Serialization parity is a hard requirement, not a convenience: the Golden
// Replay suite compares this object's JSON against snapshots the reference
// engine recorded, and a field that is ABSENT there must be absent here.
// Hence `ItemNullValueHandling = Ignore` for the optional ledgers, plus three
// fields that are genuinely tri-state — absent, present-and-null, or set — which
// carry their own presence flag. The reference hit exactly this bug once
// (`proposedTeam = undefined` left a key alive in memory that vanished in JSON)
// and the suite is what caught it.

using System.Collections.Generic;
using Newtonsoft.Json;

namespace Livay.Runtime
{
    public class LastMoveRec
    {
        [JsonProperty("piece")] public string Piece;
        [JsonProperty("from")] public string From;
        [JsonProperty("to")] public string To;
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class GameState
    {
        [JsonProperty("status")] public string Status;
        [JsonProperty("winner", NullValueHandling = NullValueHandling.Include)] public string Winner;
        [JsonProperty("turnIndex")] public int TurnIndex;
        [JsonProperty("pieces")] public OrderedMap<string> Pieces;

        // Tier 2 economy.
        [JsonProperty("resources")] public OrderedMap<OrderedMap<int>> Resources;
        [JsonProperty("bonuses")] public OrderedMap<OrderedMap<int>> Bonuses;
        [JsonProperty("points")] public OrderedMap<int> Points;
        [JsonProperty("supply")] public OrderedMap<int> Supply;
        [JsonProperty("market")] public List<string> Market;
        [JsonProperty("deck")] public List<string> Deck;
        [JsonProperty("deckPos")] public int? DeckPos;

        // Axis H — randomness / press-your-luck.
        [JsonProperty("rng")] public long? Rng;
        [JsonProperty("pending")] public int? Pending;
        [JsonProperty("dicePool")] public List<string> DicePool;

        // Axis B/G — deck zones.
        [JsonProperty("deckZone")] public OrderedMap<List<string>> DeckZone;
        [JsonProperty("hand")] public OrderedMap<List<string>> Hand;
        [JsonProperty("discard")] public OrderedMap<List<string>> Discard;

        // Axis G/D/K — hidden roles, simultaneous voting, team victory.
        [JsonProperty("roles")] public OrderedMap<string> Roles;
        [JsonProperty("alive")] public OrderedMap<bool> Alive;
        [JsonProperty("votes")] public OrderedMap<string> Votes;
        [JsonProperty("teamScore")] public OrderedMap<int> TeamScore;
        [JsonProperty("round")] public int? Round;

        // Cooperative sequence.
        [JsonProperty("stackTop")] public int? StackTop;
        [JsonProperty("strikes")] public int? Strikes;

        // Leader / proposal phase.
        [JsonProperty("leaderIndex")] public int? LeaderIndex;
        [JsonProperty("proposedTeam")] public List<string> ProposedTeam;
        [JsonProperty("rejectionStreak")] public int? RejectionStreak;
        [JsonProperty("phase")] public string Phase;

        [JsonProperty("phaseIndex")] public int? PhaseIndex;
        [JsonProperty("apLeft")] public int? ApLeft;
        [JsonProperty("passStreak")] public int? PassStreak;
        [JsonProperty("order")] public List<string> Order;
        [JsonProperty("initiative")] public OrderedMap<int> Initiative;
        [JsonProperty("kinds")] public OrderedMap<string> Kinds;
        [JsonProperty("moved")] public OrderedMap<bool> Moved;
        [JsonProperty("highBid")] public int? HighBid;

        [JsonProperty("addedNodes")] public List<string> AddedNodes;
        [JsonProperty("addedEdges")] public List<string[]> AddedEdges;

        /// Keys this class does not model, carried through untouched.
        ///
        /// A campaign's `initialState` is schema-typed as a bare object and the reference
        /// merges it with an object spread, which keeps whatever it finds. Round-tripping
        /// through a typed class would drop anything unrecognised, and the loss would only
        /// show up as a missing key in a snapshot much later.
        [JsonExtensionData] private IDictionary<string, Newtonsoft.Json.Linq.JToken> Unmodelled { get; set; }

        // --- Tri-state fields ---------------------------------------------------
        // A capability's ledger ships with the capability: `lastMove` exists (as null)
        // the moment a rule declares lastMoveThrough, and does not exist at all
        // otherwise. Assigning through the property marks it present, which is what
        // the reference's `state.lastMove !== undefined` test reads.

        private LastMoveRec _lastMove;
        private bool _hasLastMove;
        [JsonProperty("lastMove", NullValueHandling = NullValueHandling.Include)]
        public LastMoveRec LastMove
        {
            get { return _lastMove; }
            set { _lastMove = value; _hasLastMove = true; }
        }
        [JsonIgnore] public bool HasLastMove { get { return _hasLastMove; } }
        public bool ShouldSerializeLastMove() { return _hasLastMove; }

        private string _chained;
        private bool _hasChained;
        [JsonProperty("chained", NullValueHandling = NullValueHandling.Include)]
        public string Chained
        {
            get { return _chained; }
            set { _chained = value; _hasChained = true; }
        }
        [JsonIgnore] public bool HasChained { get { return _hasChained; } }
        public bool ShouldSerializeChained() { return _hasChained; }

        private string _highBidder;
        private bool _hasHighBidder;
        [JsonProperty("highBidder", NullValueHandling = NullValueHandling.Include)]
        public string HighBidder
        {
            get { return _highBidder; }
            set { _highBidder = value; _hasHighBidder = true; }
        }
        [JsonIgnore] public bool HasHighBidder { get { return _hasHighBidder; } }
        public bool ShouldSerializeHighBidder() { return _hasHighBidder; }

        /// Shallow copy — the reference's `{ ...state }`. Nested collections are
        /// SHARED, exactly as they are there; every site that mutates one clones it
        /// first. Copying deeply here would hide a missing clone rather than fix it.
        public GameState Clone()
        {
            return (GameState)MemberwiseClone();
        }
    }
}
