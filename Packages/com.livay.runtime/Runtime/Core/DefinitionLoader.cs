// Loader-stage validation (boardgame-runtime-final §3.2) — port of the contract's
// engine/references.ts.
//
// The JSON Schema says a field holds a string; only this pass says the string names
// something that exists — a card id in a deck, a move id in a phase, a node in
// withinNodes, a piece in a movePiece effect. A schema-valid definition can still be
// nonsense, and that nonsense surfaces at run time as a silently missing rule rather
// than an error, which is the worst possible failure mode for a data-driven engine.
// Catching it at load is the Loader's first line of defence (U6).

using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime
{
    public class ReferenceIssue
    {
        /// JSON path into the definition, e.g. `moves[2].withinNodes[0]`.
        public string Path;
        /// The name that does not resolve.
        public string Value;
        /// What it was expected to name.
        public string Expected;

        public override string ToString() { return Path + ": \"" + Value + "\" is not " + Expected; }
    }

    public class ValidationResult
    {
        public List<SchemaError> SchemaErrors = new List<SchemaError>();
        public List<ReferenceIssue> References = new List<ReferenceIssue>();
        public bool Valid { get { return SchemaErrors.Count == 0 && References.Count == 0; } }

        /// One line per fault, addressed by path — the form the Studio editor puts beside
        /// the line. An error dump is not an acceptable output for an author.
        public List<string> Describe()
        {
            var lines = new List<string>();
            foreach (var e in SchemaErrors) lines.Add(e.ToString());
            foreach (var r in References) lines.Add(r.Path + ": \"" + r.Value + "\" does not name " + r.Expected);
            return lines;
        }
    }

    public static class DefinitionLoader
    {
        private static JObject _schema;

        public static JObject Schema
        {
            get
            {
                if (_schema == null) _schema = JObject.Parse(GameDefinitionSchema.Json);
                return _schema;
            }
        }

        /// Parse only. Use Validate or Assert when the definition comes from outside.
        public static GameDefinition Load(string json)
        {
            return LivayJson.Parse<GameDefinition>(json);
        }

        public static ValidationResult Validate(string json)
        {
            return Validate(JToken.Parse(json));
        }

        public static ValidationResult Validate(JToken definition)
        {
            var result = new ValidationResult();
            result.SchemaErrors = JsonSchemaValidator.Validate(definition, Schema);
            // References are only meaningful over a schema-shaped definition; checking a
            // malformed one would report the same fault twice in two vocabularies.
            if (result.SchemaErrors.Count == 0)
            {
                result.References = CheckReferences(definition.ToObject<GameDefinition>(LivayJson.Serializer));
            }
            return result;
        }

        /// Load a definition or refuse it — the Loader's gate (§3.2).
        public static GameDefinition Assert(string json)
        {
            var parsed = JToken.Parse(json);
            var result = Validate(parsed);
            if (!result.Valid)
            {
                throw new EngineError("INVALID_DEFINITION",
                    "Invalid Game Definition:\n- " + string.Join("\n- ", result.Describe().ToArray()));
            }
            return parsed.ToObject<GameDefinition>(LivayJson.Serializer);
        }

        // NOT checked: winConditions[].subject. It is "active"/"lastMoved", a player, a
        // team, or a bare cooperative winner label — and nothing distinguishes that last
        // case from a typo, so checking it would only manufacture false positives. A check
        // that cannot tell a fault from a legal value is worse than no check.

        public static List<ReferenceIssue> CheckReferences(GameDefinition def)
        {
            var issues = new List<ReferenceIssue>();
            System.Action<string, string, string> bad = (path, value, expected) =>
                issues.Add(new ReferenceIssue { Path = path, Value = value, Expected = expected });
            System.Action<string, string, HashSet<string>, string> check = (path, value, known, expected) =>
            {
                if (value != null && !known.Contains(value)) bad(path, value, expected);
            };

            var pieces = def.Pieces ?? new List<PieceDef>();
            var players = new HashSet<string>(def.Players);
            var pieceIds = new HashSet<string>(pieces.Select(p => p.Id));
            // A kind exists if a piece starts as one, a transform creates one, or a die can
            // roll one: the promoted queen and the face a window pattern demands are both
            // real kinds even though no piece is printed with them.
            var kinds = new HashSet<string>();
            foreach (var p in pieces) if (p.Kind != null) kinds.Add(p.Kind);
            foreach (var m in def.Moves)
            {
                foreach (var e in m.Effects ?? new List<EffectDef>())
                {
                    if (e.Op == "transformKind" && e.Kind != null) kinds.Add(e.Kind);
                }
            }
            if (def.DiceSetup != null) foreach (var f in def.DiceSetup.Faces) kinds.Add(f);

            var moveIds = new HashSet<string>(def.Moves.Select(m => m.Id));
            var cardIds = new HashSet<string>(def.Cards != null ? def.Cards.Keys : new string[0]);
            var moduleIds = new HashSet<string>(def.Modules != null ? def.Modules.Keys : new string[0]);
            var resources = new HashSet<string>(def.ResourceTypes ?? new List<string>());
            var roles = new HashSet<string>(def.RoleTeams != null ? def.RoleTeams.Keys : new string[0]);
            var teams = new HashSet<string>(def.RoleTeams != null ? def.RoleTeams.Values : new string[0]);
            var dieFaces = new HashSet<string>(def.ActionDice != null ? def.ActionDice.Faces : new List<string>());

            // A definition without a board has no nodes to check against. A module's nodes
            // count as real: they are not on the map yet, but they will be.
            HashSet<string> nodes = null;
            if (def.Board != null)
            {
                nodes = new HashSet<string>(Board.Build(def, null).Nodes);
                if (def.Modules != null)
                {
                    foreach (var module in def.Modules) foreach (var n in module.Value.Nodes ?? new List<string>()) nodes.Add(n);
                }
            }
            System.Action<string, string> node = (path, value) =>
            {
                if (nodes != null) check(path, value, nodes, "a board node");
            };

            for (var i = 0; i < def.Turn.Order.Count; i++)
            {
                check("turn.order[" + i + "]", def.Turn.Order[i], players, "a declared player");
            }
            foreach (var p in def.Players)
            {
                if (!def.Turn.Order.Contains(p)) bad("players", p, "a player present in turn.order");
            }

            for (var i = 0; i < pieces.Count; i++)
            {
                check("pieces[" + i + "].owner", pieces[i].Owner, players, "a declared player");
                node("pieces[" + i + "].node", pieces[i].Node);
            }

            if (def.Royal != null) check("royal.kind", def.Royal.Kind, kinds, "a kind some piece has");
            if (def.Recall != null) check("recall.kind", def.Recall.Kind, kinds, "a kind some piece has");

            for (var i = 0; i < def.Moves.Count; i++)
            {
                var m = def.Moves[i];
                var at = "moves[" + i + "]";
                check(at + ".kind", m.Kind, kinds, "a kind some piece has");
                if (m.Players != null)
                {
                    for (var j = 0; j < m.Players.Count; j++) check(at + ".players[" + j + "]", m.Players[j], players, "a declared player");
                }
                if (m.WithinNodes != null)
                {
                    for (var j = 0; j < m.WithinNodes.Count; j++) node(at + ".withinNodes[" + j + "]", m.WithinNodes[j]);
                }
                if (m.RequiresEmpty != null)
                {
                    for (var j = 0; j < m.RequiresEmpty.Count; j++) node(at + ".requiresEmpty[" + j + "]", m.RequiresEmpty[j]);
                }
                if (m.RequiresDie != null && !dieFaces.Contains(m.RequiresDie))
                {
                    bad(at + ".requiresDie", m.RequiresDie, "a face of actionDice.faces");
                }
                CheckResourceKeys(check, at + ".cost", m.Cost, resources);
                CheckResourceKeys(check, at + ".give", m.Give, resources);
                CheckResourceKeys(check, at + ".get", m.Get, resources);
                if (m.Params != null)
                {
                    if (m.Params.ScreenNotKinds != null)
                    {
                        for (var j = 0; j < m.Params.ScreenNotKinds.Count; j++)
                            check(at + ".params.screenNotKinds[" + j + "]", m.Params.ScreenNotKinds[j], kinds, "a kind some piece has");
                    }
                    if (m.Params.CaptureNotKinds != null)
                    {
                        for (var j = 0; j < m.Params.CaptureNotKinds.Count; j++)
                            check(at + ".params.captureNotKinds[" + j + "]", m.Params.CaptureNotKinds[j], kinds, "a kind some piece has");
                    }
                    // A leaper's legs are declared per vector, so a `through` entry that
                    // outlives its vector is a silent no-op: the leg never applies.
                    if (m.Params.Through != null && m.Params.Through.Count > m.Params.Vectors.Count)
                    {
                        bad(at + ".params.through", m.Params.Through.Count.ToString(),
                            "at most one leg list per vector (" + m.Params.Vectors.Count + ")");
                    }
                }
                if (m.Effects != null)
                {
                    for (var j = 0; j < m.Effects.Count; j++)
                    {
                        var e = m.Effects[j];
                        var eat = at + ".effects[" + j + "]";
                        if (e.Op == "gain") check(eat + ".resource", e.Resource, resources, "a declared resourceType");
                        if (e.Op == "addModule") check(eat + ".module", e.Module, moduleIds, "a declared module");
                        if (e.Op == "movePiece")
                        {
                            check(eat + ".piece", e.Piece, pieceIds, "a declared piece");
                            node(eat + ".to", e.To);
                        }
                        // transformKind may name a kind no starting piece has (a promoted-only
                        // kind), but the rules that kind unlocks must exist or it does nothing.
                        if (e.Op == "transformKind" && !def.Moves.Any(other => other.Kind == e.Kind))
                        {
                            bad(eat + ".kind", e.Kind, "a kind some move rule is written for");
                        }
                    }
                }
            }

            if (def.Phases != null)
            {
                for (var i = 0; i < def.Phases.Count; i++)
                {
                    for (var j = 0; j < def.Phases[i].Moves.Count; j++)
                        check("phases[" + i + "].moves[" + j + "]", def.Phases[i].Moves[j], moveIds, "a declared move id");
                }
            }

            if (def.Cards != null)
            {
                foreach (var entry in def.Cards)
                {
                    var id = entry.Key;
                    var card = entry.Value;
                    if (card.Requires != null)
                    {
                        for (var j = 0; j < card.Requires.Count; j++)
                            check("cards." + id + ".requires[" + j + "]", card.Requires[j], cardIds, "a declared card");
                    }
                    if (card.Bonus != null) check("cards." + id + ".bonus", card.Bonus, resources, "a declared resourceType");
                    CheckResourceKeys(check, "cards." + id + ".cost", card.Cost, resources);
                    if (card.Effects != null)
                    {
                        for (var j = 0; j < card.Effects.Count; j++)
                        {
                            var e = card.Effects[j];
                            if (e.Op == "gain") check("cards." + id + ".effects[" + j + "].resource", e.Resource, resources, "a declared resourceType");
                            if (e.Op == "addModule") check("cards." + id + ".effects[" + j + "].module", e.Module, moduleIds, "a declared module");
                        }
                    }
                }
            }

            if (def.Market != null && def.Market.Deck != null)
            {
                for (var i = 0; i < def.Market.Deck.Count; i++)
                    check("market.deck[" + i + "]", def.Market.Deck[i], cardIds, "a declared card");
            }
            if (def.PlayerDecks != null)
            {
                foreach (var entry in def.PlayerDecks)
                {
                    check("playerDecks." + entry.Key, entry.Key, players, "a declared player");
                    for (var i = 0; i < entry.Value.Count; i++)
                        check("playerDecks." + entry.Key + "[" + i + "]", entry.Value[i], cardIds, "a declared card");
                }
            }

            if (def.PlayerRoles != null)
            {
                foreach (var entry in def.PlayerRoles)
                {
                    check("playerRoles." + entry.Key, entry.Key, players, "a declared player");
                    if (def.RoleTeams != null) check("playerRoles." + entry.Key, entry.Value, roles, "a role in roleTeams");
                }
            }
            if (def.QuestFailTeams != null)
            {
                for (var i = 0; i < def.QuestFailTeams.Count; i++)
                    check("questFailTeams[" + i + "]", def.QuestFailTeams[i], teams, "a team in roleTeams");
            }
            if (def.QuestOutcomeTeams != null)
            {
                check("questOutcomeTeams.succeed", def.QuestOutcomeTeams.Succeed, teams, "a team in roleTeams");
                check("questOutcomeTeams.fail", def.QuestOutcomeTeams.Fail, teams, "a team in roleTeams");
            }

            if (def.Production != null)
            {
                for (var i = 0; i < def.Production.Count; i++)
                {
                    check("production[" + i + "].resource", def.Production[i].Resource, resources, "a declared resourceType");
                    check("production[" + i + "].from", def.Production[i].From, resources, "a declared resourceType");
                }
            }
            CheckResourceKeys(check, "supply", def.Supply, resources);

            // hitReturn on anything but a walk does nothing at all — the flag is read only
            // where a pawn lands on a track. A silent no-op reads as "the rule is in there".
            if (def.Moves != null)
            {
                for (var i = 0; i < def.Moves.Count; i++)
                {
                    if (def.Moves[i].HitReturn && def.Moves[i].Rule != "trackMove")
                        bad("moves[" + i + "].hitReturn", def.Moves[i].Rule,
                            "a rule that lands on a space — only trackMove reads this flag");
                }
            }

            // raceToGoal with nothing to read the goal off. Without params.nodes the
            // primitive falls back to a squareGrid far rank, and on any other topology that
            // returns false forever: the race never ends and nothing says why. The importer
            // produced exactly this on its first deployed run — params {n: 9} on a
            // nodeGraph, where `n` means nothing to this primitive.
            System.Action<string, NParams> goalless = (path, prms) =>
            {
                if (prms != null && prms.Nodes != null && prms.Nodes.Count > 0) return;
                if (def.Board != null && def.Board.Type == "squareGrid") return;
                bad(path, "raceToGoal",
                    "a readable goal — the board is no squareGrid, so there is no far rank, and params.nodes is absent");
            };
            if (def.WinConditions != null)
            {
                for (var i = 0; i < def.WinConditions.Count; i++)
                {
                    var wc = def.WinConditions[i];
                    if (wc.Primitive == "raceToGoal") goalless("winConditions[" + i + "].primitive", wc.Params);
                    if (wc.Of == null) continue;
                    for (var j = 0; j < wc.Of.Count; j++)
                    {
                        if (wc.Of[j].Primitive == "raceToGoal")
                            goalless("winConditions[" + i + "].of[" + j + "].primitive", wc.Of[j].Params);
                    }
                }
            }
            if (def.Objectives != null)
            {
                for (var i = 0; i < def.Objectives.Count; i++)
                {
                    if (def.Objectives[i].Primitive == "raceToGoal")
                        goalless("objectives[" + i + "].primitive", def.Objectives[i].Params);
                }
            }

            // A rule that walks a track, in a definition that declares none. Symptomless at
            // run time and exactly the shape the importer produced once trackMove entered
            // its vocabulary: the roll is offered, the distance lands in pending, and there
            // is no walk to spend it on — legal moves go empty and turn one deadlocks. Same
            // standing as requiresDie needing a face of actionDice.faces.
            if (def.Track == null && def.Moves != null)
            {
                for (var i = 0; i < def.Moves.Count; i++)
                {
                    if (def.Moves[i].Rule == "trackMove")
                        bad("moves[" + i + "].rule", "trackMove",
                            "a walkable rule — the definition declares no track");
                }
            }

            // A track made of nodes the board does not have is a walk off the edge.
            if (def.Track != null && def.Track.Order != null)
            {
                for (var i = 0; i < def.Track.Order.Count; i++) node("track.order[" + i + "]", def.Track.Order[i]);
            }
            // A goal node that does not exist can never be reached, so the race silently
            // has no winner — the symptomless failure a ruleless transform target makes.
            if (def.WinConditions != null)
            {
                for (var i = 0; i < def.WinConditions.Count; i++)
                {
                    var wp = def.WinConditions[i].Params;
                    if (wp == null || wp.Nodes == null) continue;
                    for (var j = 0; j < wp.Nodes.Count; j++)
                        node("winConditions[" + i + "].params.nodes[" + j + "]", wp.Nodes[j]);
                }
            }

            if (def.NodeEffects != null)
            {
                foreach (var entry in def.NodeEffects)
                {
                    node("nodeEffects." + entry.Key, entry.Key);
                    for (var j = 0; j < entry.Value.Count; j++)
                    {
                        var e = entry.Value[j];
                        if (e.Op == "gain") check("nodeEffects." + entry.Key + "[" + j + "].resource", e.Resource, resources, "a declared resourceType");
                        if (e.Op == "addModule") check("nodeEffects." + entry.Key + "[" + j + "].module", e.Module, moduleIds, "a declared module");
                    }
                }
            }

            // A rank for a kind nothing is (or can become) is dead data hiding a typo.
            if (def.Ranks != null)
            {
                foreach (var kind in def.Ranks.Keys) check("ranks." + kind, kind, kinds, "a kind some piece has");
            }
            if (def.DiceSetup != null)
            {
                for (var i = 0; i < def.DiceSetup.Pieces.Count; i++)
                    check("diceSetup.pieces[" + i + "]", def.DiceSetup.Pieces[i], pieceIds, "a declared piece");
            }
            if (def.RandomSetup != null)
            {
                for (var i = 0; i < def.RandomSetup.Pieces.Count; i++)
                    check("randomSetup.pieces[" + i + "]", def.RandomSetup.Pieces[i], pieceIds, "a declared piece");
                for (var i = 0; i < def.RandomSetup.Nodes.Count; i++)
                    node("randomSetup.nodes[" + i + "]", def.RandomSetup.Nodes[i]);
            }

            return issues;
        }

        private static void CheckResourceKeys(System.Action<string, string, HashSet<string>, string> check,
            string prefix, OrderedMap<int> map, HashSet<string> resources)
        {
            if (map == null) return;
            foreach (var name in map.Keys) check(prefix + "." + name, name, resources, "a declared resourceType");
        }
    }
}
