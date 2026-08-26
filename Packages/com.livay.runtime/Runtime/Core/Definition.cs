// Game Definition — the contract (liv_ay_contract/engine/types.ts, schemaVersion 1.x).
//
// These are transport shapes, not semantics: the authority for what any field
// MEANS is the contract repository (U2/U3). Nothing here may add a field the
// contract does not define, and nothing may interpret one differently — the
// Golden Replay suite is what proves that held.

using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime
{
    // Axis A — Space / Board. The three topologies share one transport shape;
    // `type` selects which fields are meaningful.
    public class BoardDef
    {
        [JsonProperty("type")] public string Type;
        [JsonProperty("nodes")] public List<string> Nodes;
        [JsonProperty("edges")] public List<string[]> Edges;
        [JsonProperty("width")] public int Width;
        [JsonProperty("height")] public int Height;
        [JsonProperty("adjacency")] public string Adjacency;
    }

    // Axis B — Components. `node` omitted => the piece starts in reserve.
    public class PieceDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("owner")] public string Owner;
        [JsonProperty("node")] public string Node;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("hidden")] public bool Hidden;
    }

    /// Config for the `step` rule: move along owner-relative direction vectors.
    public class StepParams
    {
        [JsonProperty("vectors")] public List<int[]> Vectors;
        [JsonProperty("forward")] public bool Forward;
        [JsonProperty("target")] public string Target;
        [JsonProperty("capture")] public string Capture;
        [JsonProperty("range")] public int? Range;
        [JsonProperty("screens")] public int? Screens;
        /// Per-vector leg squares, parallel to `vectors` (axis E — legBlock).
        [JsonProperty("through")] public List<List<int[]>> Through;
        [JsonProperty("screenNotKinds")] public List<string> ScreenNotKinds;
        [JsonProperty("captureNotKinds")] public List<string> CaptureNotKinds;
    }

    /// Condition gating a move rule's effects. Every present field must hold (AND).
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class MoveWhen
    {
        [JsonProperty("farRank")] public bool? FarRank;
    }

    /// What a card or a move does. The engine dispatches on `op` and never reads a
    /// card by name (B2), so behaviour lives entirely in the definition.
    ///
    /// One transport class stands in for the reference's tagged union, so the fields
    /// an op does not use must stay ABSENT rather than serialize as null/0 — a
    /// LegalMove carries its effects out to the client, and a phantom `"amount": 0`
    /// on a transformKind is a shape the contract does not define.
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class EffectDef
    {
        [JsonProperty("op")] public string Op;
        [JsonProperty("resource")] public string Resource;
        [JsonProperty("amount")] public int? Amount;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("target")] public string Target;
        [JsonProperty("piece")] public string Piece;
        [JsonProperty("to")] public string To;
        [JsonProperty("module")] public string Module;
    }

    public class MoveDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("rule")] public string Rule;
        [JsonProperty("requiresDie")] public string RequiresDie;
        [JsonProperty("cost")] public OrderedMap<int> Cost;
        [JsonProperty("into")] public string Into;
        [JsonProperty("stack")] public bool Stack;
        [JsonProperty("give")] public OrderedMap<int> Give;
        [JsonProperty("get")] public OrderedMap<int> Get;
        [JsonProperty("effects")] public List<EffectDef> Effects;
        [JsonProperty("when")] public MoveWhen When;
        [JsonProperty("lastMoveThrough")] public bool LastMoveThrough;
        [JsonProperty("unmovedOnly")] public bool UnmovedOnly;
        [JsonProperty("throughSafety")] public bool ThroughSafety;
        /// Nullable on purpose: the reference tags a generated move when the field is
        /// PRESENT, whatever its value, so `false` is not the same as absent.
        [JsonProperty("chainCapture")] public bool? ChainCapture;
        [JsonProperty("requiresEmpty")] public List<string> RequiresEmpty;
        [JsonProperty("withinNodes")] public List<string> WithinNodes;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("players")] public List<string> Players;
        [JsonProperty("params")] public StepParams Params;
        /// `roll` only. Nullable on purpose: ABSENT means press-your-luck (the default),
        /// and a plain `bool` would default to false and silently turn every existing
        /// pig-style definition into a race roll.
        /// `trackMove` only. Landing on an opposing pawn sends it back to where it
        /// started — the node its `pieces[]` entry names. Contact's third outcome beside
        /// removing the occupant and comparing ranks: the pawn loses its progress.
        [JsonProperty("hitReturn")] public bool HitReturn;
        [JsonProperty("pressLuck")] public bool? PressLuck;
    }

    /// Axis A/E — the track a `trackMove` walks (contract matrix §6.13). A nodeGraph's
    /// edges are undirected and its nodes carry no coordinates, so "advance n spaces" has
    /// nothing to read a direction from; the order is declared here.
    public class TrackDef
    {
        [JsonProperty("order")] public List<string> Order;
        [JsonProperty("loop")] public bool Loop;
    }

    public class CardDef
    {
        [JsonProperty("cost")] public OrderedMap<int> Cost;
        [JsonProperty("points")] public int Points;
        [JsonProperty("bonus")] public string Bonus;
        [JsonProperty("value")] public int? Value;
        [JsonProperty("requires")] public List<string> Requires;
        [JsonProperty("effects")] public List<EffectDef> Effects;
    }

    public class MarketDef
    {
        [JsonProperty("size")] public int Size;
        [JsonProperty("deck")] public List<string> Deck;
        [JsonProperty("shuffle")] public bool Shuffle;
    }

    public class NParams
    {
        [JsonProperty("n")] public int? N;
        /// `raceToGoal` only: the goal as a node set. Without it the primitive reads a
        /// squareGrid far rank, which a coordinate-less nodeGraph cannot express.
        [JsonProperty("nodes")] public List<string> Nodes;
    }

    public class SubCondition
    {
        [JsonProperty("primitive")] public string Primitive;
        [JsonProperty("not")] public bool Not;
        [JsonProperty("params")] public NParams Params;
    }

    public class WinConditionDef
    {
        [JsonProperty("primitive")] public string Primitive;
        [JsonProperty("subject")] public string Subject;
        [JsonProperty("outcome")] public string Outcome;
        [JsonProperty("params")] public NParams Params;
        [JsonProperty("of")] public List<SubCondition> Of;
    }

    public class ObjectiveDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("primitive")] public string Primitive;
        [JsonProperty("params")] public NParams Params;
        [JsonProperty("points")] public int Points;
        /// Scored for this player alone — the private half of a semi-cooperative game.
        [JsonProperty("player")] public string Player;
    }

    public class TurnDef
    {
        [JsonProperty("order")] public List<string> Order;
        [JsonProperty("mode")] public string Mode;
        [JsonProperty("orderBy")] public string OrderBy;
    }

    public class RoyalDef { [JsonProperty("kind")] public string Kind; }
    public class SequenceDef { [JsonProperty("max")] public int Max; }
    public class ActionDiceDef
    {
        [JsonProperty("count")] public int Count;
        [JsonProperty("faces")] public List<string> Faces;
    }
    public class ProductionDef
    {
        [JsonProperty("resource")] public string Resource;
        [JsonProperty("from")] public string From;
    }
    public class RecallDef { [JsonProperty("kind")] public string Kind; }
    public class PhaseDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("moves")] public List<string> Moves;
    }
    public class PassHandsDef { [JsonProperty("direction")] public int Direction; }
    public class RandomSetupDef
    {
        [JsonProperty("pieces")] public List<string> Pieces;
        [JsonProperty("nodes")] public List<string> Nodes;
    }
    public class DiceSetupDef
    {
        [JsonProperty("pieces")] public List<string> Pieces;
        [JsonProperty("faces")] public List<string> Faces;
    }
    public class AuctionDef { [JsonProperty("resource")] public string Resource; }
    public class QuestOutcomeTeams
    {
        [JsonProperty("succeed")] public string Succeed;
        [JsonProperty("fail")] public string Fail;
    }
    public class ModuleDef
    {
        [JsonProperty("nodes")] public List<string> Nodes;
        [JsonProperty("edges")] public List<string[]> Edges;
    }

    public class GameDefinition
    {
        [JsonProperty("schemaVersion")] public string SchemaVersion;
        [JsonProperty("id")] public string Id;
        [JsonProperty("metadata")] public JObject Metadata;
        [JsonProperty("board")] public BoardDef Board;
        [JsonProperty("players")] public List<string> Players;
        [JsonProperty("turn")] public TurnDef Turn;
        [JsonProperty("pieces")] public List<PieceDef> Pieces;
        [JsonProperty("moves")] public List<MoveDef> Moves;
        [JsonProperty("winConditions")] public List<WinConditionDef> WinConditions;
        [JsonProperty("royal")] public RoyalDef Royal;
        [JsonProperty("mandatoryCapture")] public bool MandatoryCapture;
        [JsonProperty("resourceTypes")] public List<string> ResourceTypes;
        [JsonProperty("supply")] public OrderedMap<int> Supply;
        [JsonProperty("cards")] public OrderedMap<CardDef> Cards;
        [JsonProperty("market")] public MarketDef Market;
        [JsonProperty("rngSeed")] public long? RngSeed;
        [JsonProperty("playerDecks")] public OrderedMap<List<string>> PlayerDecks;
        [JsonProperty("playerRoles")] public OrderedMap<string> PlayerRoles;
        [JsonProperty("roleTeams")] public OrderedMap<string> RoleTeams;
        [JsonProperty("questFailTeams")] public List<string> QuestFailTeams;
        [JsonProperty("questOutcomeTeams")] public QuestOutcomeTeams QuestOutcomeTeams;
        [JsonProperty("questTeamSize")] public int? QuestTeamSize;
        [JsonProperty("maxRejections")] public int? MaxRejections;
        [JsonProperty("initialHandSize")] public int? InitialHandSize;
        [JsonProperty("kindVisibility")] public string KindVisibility;
        [JsonProperty("handVisibility")] public string HandVisibility;
        [JsonProperty("sequence")] public SequenceDef Sequence;
        [JsonProperty("rounds")] public int? Rounds;
        [JsonProperty("objectives")] public List<ObjectiveDef> Objectives;
        [JsonProperty("track")] public TrackDef Track;
        [JsonProperty("actionDice")] public ActionDiceDef ActionDice;
        [JsonProperty("production")] public List<ProductionDef> Production;
        [JsonProperty("nodeEffects")] public OrderedMap<List<EffectDef>> NodeEffects;
        [JsonProperty("recall")] public RecallDef Recall;
        [JsonProperty("phases")] public List<PhaseDef> Phases;
        [JsonProperty("passHands")] public PassHandsDef PassHands;
        [JsonProperty("actionPoints")] public int? ActionPoints;
        [JsonProperty("randomSetup")] public RandomSetupDef RandomSetup;
        [JsonProperty("diceSetup")] public DiceSetupDef DiceSetup;
        [JsonProperty("ranks")] public OrderedMap<int> Ranks;
        [JsonProperty("auction")] public AuctionDef Auction;
        [JsonProperty("modules")] public OrderedMap<ModuleDef> Modules;
        /// Campaign carry-in. Kept as raw JSON because the reference merges it as a
        /// spread over the computed setup: only the keys actually present override.
        [JsonProperty("initialState")] public JObject InitialState;
    }
}
