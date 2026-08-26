// Deterministic rules engine — the SECOND implementation of the contract (U3).
//
// The semantics are owned by liv_ay_contract/engine/engine.ts. Nothing here may
// extend or vary a rule for Unity's convenience: a needed extension goes to the
// contract as a general primitive, lands in the TS engine, gains a fixture, and
// only then arrives here. This file's completion criterion is not "a testbed game
// runs" — it is the Golden Replay suite passing in full (B3).
//
// The engine knows no game. It interprets element-axis options: move rules
// (axis E) generate and apply commands; win primitives (axis J) are evaluated as
// combinations over general primitives (axis F). Games are pure data (B2).

using System;
using System.Collections.Generic;
using System.Linq;

namespace Livay.Runtime
{
    public static class Engine
    {
        // ---------------------------------------------------------------- turn order

        /// Seat order in force: the one play decided this round, or the declared one.
        public static List<string> OrderOf(GameDefinition def, GameState state)
        {
            return state.Order ?? def.Turn.Order;
        }

        public static string ActivePlayer(GameDefinition def, GameState state)
        {
            return OrderOf(def, state)[state.TurnIndex];
        }

        // ------------------------------------------------------------------- setup

        /// Games that score players need a points ledger: a threshold to reach, or a
        /// final comparison.
        private static bool UsesPoints(GameDefinition def)
        {
            foreach (var wc in def.WinConditions)
            {
                if (wc.Outcome == "mostPointsWins" || wc.Primitive == "threshold") return true;
                if (wc.Of != null) foreach (var s in wc.Of) if (s.Primitive == "threshold") return true;
            }
            return false;
        }

        private static bool AnyMove(GameDefinition def, Func<MoveDef, bool> test)
        {
            foreach (var m in def.Moves) if (test(m)) return true;
            return false;
        }

        /// Roll the action-die pool from the seeded PRNG.
        private static List<string> RollDicePool(GameDefinition def, ref uint seed)
        {
            var pool = new List<string>();
            for (var i = 0; i < def.ActionDice.Count; i++)
            {
                seed = Rng.Next(seed);
                pool.Add(def.ActionDice.Faces[(int)(seed % (uint)def.ActionDice.Faces.Count)]);
            }
            return pool;
        }

        public static GameState CreateInitialState(GameDefinition def)
        {
            var pieces = new OrderedMap<string>();
            if (def.Pieces != null) foreach (var p in def.Pieces) pieces[p.Id] = p.Node;
            var state = new GameState { Status = "playing", Winner = null, TurnIndex = 0, Pieces = pieces };

            if (def.ResourceTypes != null || UsesPoints(def))
            {
                var points = new OrderedMap<int>();
                foreach (var player in def.Players) points[player] = 0;
                state.Points = points;
            }
            if (def.ResourceTypes != null)
            {
                var resources = new OrderedMap<OrderedMap<int>>();
                var bonuses = new OrderedMap<OrderedMap<int>>();
                foreach (var player in def.Players)
                {
                    resources[player] = new OrderedMap<int>();
                    bonuses[player] = new OrderedMap<int>();
                    foreach (var r in def.ResourceTypes)
                    {
                        resources[player][r] = 0;
                        bonuses[player][r] = 0;
                    }
                }
                var size = def.Market != null ? def.Market.Size : 0;
                var deck = def.Market != null && def.Market.Deck != null ? def.Market.Deck : new List<string>();
                if (def.Market != null && def.Market.Shuffle && def.RngSeed.HasValue)
                {
                    var seed = (uint)def.RngSeed.Value;
                    var shuffled = Rng.Shuffle(deck, ref seed);
                    deck = shuffled;
                    state.Deck = shuffled; // persist the shuffled order for market refills
                    state.Rng = seed;
                }
                state.Resources = resources;
                state.Bonuses = bonuses;
                state.Supply = def.Supply != null ? def.Supply.Clone() : new OrderedMap<int>();
                state.Market = deck.Take(size).ToList();
                state.DeckPos = size;
            }
            if (def.PlayerDecks != null)
            {
                var deckZone = new OrderedMap<List<string>>();
                var hand = new OrderedMap<List<string>>();
                var discard = new OrderedMap<List<string>>();
                foreach (var player in def.Players)
                {
                    deckZone[player] = new List<string>(def.PlayerDecks.GetOr(player, new List<string>()));
                    hand[player] = new List<string>();
                    discard[player] = new List<string>();
                }
                for (var i = 0; i < (def.InitialHandSize ?? 0); i++)
                {
                    foreach (var player in def.Players)
                    {
                        if (deckZone[player].Count == 0) continue;
                        var card = deckZone[player][0];
                        deckZone[player].RemoveAt(0);
                        hand[player].Add(card);
                    }
                }
                state.DeckZone = deckZone;
                state.Hand = hand;
                state.Discard = discard;
            }
            if (def.Sequence != null)
            {
                state.StackTop = 0;
                state.Strikes = 0;
            }
            if (def.PlayerRoles != null)
            {
                state.Roles = def.PlayerRoles.Clone();
                var alive = new OrderedMap<bool>();
                foreach (var player in def.Players) alive[player] = true;
                state.Alive = alive;
                state.Votes = new OrderedMap<string>();
            }
            if (AnyMove(def, m => m.Rule == "questVote"))
            {
                state.TeamScore = new OrderedMap<int>();
                state.Round = 0;
            }
            if (def.Rounds.HasValue) state.Round = 0;
            if (def.Phases != null) state.PhaseIndex = 0;
            if (def.ActionPoints.HasValue) state.ApLeft = def.ActionPoints.Value;
            if (def.Turn.OrderBy == "initiative") state.Initiative = new OrderedMap<int>();
            if (AnyMove(def, m => m.Rule == "pass")) state.PassStreak = 0;
            if (AnyMove(def, m => m.UnmovedOnly)) state.Moved = new OrderedMap<bool>();
            if (AnyMove(def, m => m.LastMoveThrough)) state.LastMove = null;
            if (AnyMove(def, m => m.ChainCapture == true)) state.Chained = null;
            if (def.KindVisibility != null)
            {
                // Hidden kinds live in state so view() has something to redact — the
                // definition's printed kinds are the deal, as playerRoles is for mafia.
                var kinds = state.Kinds != null ? state.Kinds.Clone() : new OrderedMap<string>();
                if (def.Pieces != null) foreach (var p in def.Pieces) if (p.Kind != null) kinds[p.Id] = p.Kind;
                state.Kinds = kinds;
            }
            if (def.Auction != null)
            {
                state.HighBid = 0;
                state.HighBidder = null;
            }
            if (def.QuestTeamSize.HasValue)
            {
                state.LeaderIndex = 0;
                state.RejectionStreak = 0;
                state.Phase = "propose";
            }
            if (def.RngSeed.HasValue)
            {
                if (!state.Rng.HasValue) state.Rng = def.RngSeed.Value;
                if (AnyMove(def, m => m.Rule == "roll" || m.Rule == "hold" || m.Rule == "trackMove"))
                    state.Pending = 0;
            }
            if (def.ActionDice != null)
            {
                var seed = (uint)(state.Rng ?? 0);
                state.DicePool = RollDicePool(def, ref seed);
                state.Rng = seed;
            }
            if (def.DiceSetup != null)
            {
                // Dice as pieces: the roll lands on each piece's kind, so what a player
                // holds is dealt, not chosen. Everything downstream is ordinary kind machinery.
                var kinds = state.Kinds != null ? state.Kinds.Clone() : new OrderedMap<string>();
                var seed = (uint)(state.Rng ?? 0);
                foreach (var id in def.DiceSetup.Pieces)
                {
                    seed = Rng.Next(seed);
                    kinds[id] = def.DiceSetup.Faces[(int)(seed % (uint)def.DiceSetup.Faces.Count)];
                }
                state.Kinds = kinds;
                state.Rng = seed;
            }
            if (def.RandomSetup != null)
            {
                // Where the game starts is drawn, not written: the same seed always deals
                // the same board.
                var seed = (uint)(state.Rng ?? def.RngSeed ?? 0);
                var shuffled = Rng.Shuffle(def.RandomSetup.Nodes, ref seed);
                for (var i = 0; i < def.RandomSetup.Pieces.Count; i++)
                {
                    if (i < shuffled.Count) state.Pieces[def.RandomSetup.Pieces[i]] = shuffled[i];
                }
                state.Rng = seed;
            }
            // Campaign: what the previous session left behind overrides this setup (axis C).
            return def.InitialState != null ? LivayJson.Overlay(state, def.InitialState) : state;
        }

        // -------------------------------------------------------------- legal moves

        public static List<LegalMove> LegalMoves(GameDefinition def, GameState state)
        {
            return LegalMovesFor(def, state, ActivePlayer(def, state));
        }

        /// Everything that may be submitted right now, by anyone — the port of the
        /// reference's `playableMoves`.
        ///
        /// `LegalMoves` answers for the ACTIVE player, which is the whole answer in a
        /// sequential game and not the whole answer during a simultaneous round: once the
        /// first voter has voted it goes empty with the round still open, and a UI driven
        /// off it shows a stuck game for most of a hidden-role game's length.
        ///
        /// Asking every player unconditionally is wrong the other way — `LegalMovesFor`
        /// means "if it were their turn", so on white's move it returns black's and the
        /// engine refuses the first one played.
        public static List<LegalMove> PlayableMoves(GameDefinition def, GameState state)
        {
            var active = LegalMoves(def, state);
            if (active.Count > 0) return active;

            var everyone = new List<LegalMove>();
            foreach (var player in def.Players) everyone.AddRange(LegalMovesFor(def, state, player));
            return everyone;
        }

        /// Ordinal comparison — the reference compares strings by UTF-16 code unit, and a
        /// culture-aware compare would reorder move lists between machines.
        private static int Cmp(string a, string b)
        {
            return string.CompareOrdinal(a ?? "", b ?? "");
        }

        private class MoveOrder : IComparer<LegalMove>
        {
            public int Compare(LegalMove a, LegalMove b)
            {
                var c = Cmp(a.Rule, b.Rule);
                if (c != 0) return c;
                c = Cmp(a.Piece, b.Piece);
                if (c != 0) return c;
                c = Cmp(a.To, b.To);
                if (c != 0) return c;
                c = Cmp(a.Resource, b.Resource);
                if (c != 0) return c;
                c = Cmp(a.Card, b.Card);
                if (c != 0) return c;
                return (a.Amount ?? 0).CompareTo(b.Amount ?? 0);
            }
        }

        private static readonly MoveOrder MoveComparer = new MoveOrder();

        /// Candidate moves before royal-safety filtering. A pseudo-move may leave the
        /// mover's own royal in check; use it for attack detection, not as the set a
        /// player may pick from.
        ///
        /// `forAttack` generates only the capturing reach and excludes throughSafety
        /// rules, which cannot capture and whose own guard would recurse into this
        /// very projection.
        public static List<LegalMove> PseudoMovesFor(GameDefinition def, GameState state, string player)
        {
            return PseudoMovesFor(def, state, player, false);
        }

        public static List<LegalMove> PseudoMovesFor(GameDefinition def, GameState state, string player, bool forAttack)
        {
            var result = new List<LegalMove>();
            if (state.Status != "playing") return result;
            var board = def.Board != null ? Board.Build(def, state) : null;
            var pieces = def.Pieces ?? new List<PieceDef>();
            var owner = Board.OwnerMap(def);
            var nodeToPiece = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in state.Pieces) if (entry.Value != null) nodeToPiece[entry.Value] = entry.Key;
            Func<string, bool> occupied = node => node != null && nodeToPiece.ContainsKey(node);
            // Effective kind: a transformed piece (promotion) moves by its new kind.
            Func<PieceDef, string> kindOf = p => state.Kinds != null ? state.Kinds.GetOr(p.Id, p.Kind) : p.Kind;

            PhaseDef phase = null;
            if (def.Phases != null)
            {
                var pi = state.PhaseIndex ?? 0;
                if (pi >= 0 && pi < def.Phases.Count) phase = def.Phases[pi];
            }

            foreach (var mv in def.Moves)
            {
                // Attack projection: only rules that could capture threaten a square.
                if (forAttack && (mv.ThroughSafety || mv.Rule != "step" || (mv.Params != null && mv.Params.Target == "empty"))) continue;
                // Turn phases: only the moves this phase allows exist right now.
                if (phase != null && !phase.Moves.Contains(mv.Id)) continue;
                // Variable player powers: asymmetric factions differ in the verbs they may use.
                if (mv.Players != null && !mv.Players.Contains(player)) continue;
                // Action dice: what you rolled decides what you may do this round.
                if (mv.RequiresDie != null && !(state.DicePool != null && state.DicePool.Contains(mv.RequiresDie))) continue;
                // Guard config: on offer only while the named nodes are empty.
                if (mv.RequiresEmpty != null && mv.RequiresEmpty.Any(n => occupied(n))) continue;
                // A rule you cannot pay for is not on offer. A trade's `give` is a cost too.
                if (mv.Cost != null && !CanPay(state, player, mv.Cost)) continue;
                if (mv.Give != null && !CanPay(state, player, mv.Give)) continue;

                var before = result.Count;

                if (mv.Rule == "slide-adjacent-empty" && board != null)
                {
                    foreach (var p in pieces)
                    {
                        if (p.Owner != player) continue;
                        var from = state.Pieces.GetOr(p.Id, null);
                        if (from == null) continue;
                        foreach (var to in board.Adjacent(from))
                        {
                            if (!occupied(to)) result.Add(new LegalMove { Rule = "slide-adjacent-empty", Piece = p.Id, To = to });
                        }
                    }
                }
                else if (mv.Rule == "place" && board != null)
                {
                    // A kind-filtered placement draws only from reserves of that kind — with
                    // dice pieces, that is the pattern rule. zoneRestricted walls where it may place.
                    var zone = mv.WithinNodes != null ? new HashSet<string>(mv.WithinNodes) : null;
                    var hasReserve = pieces.Any(p =>
                        p.Owner == player && state.Pieces.GetOr(p.Id, null) == null &&
                        (mv.Kind == null || kindOf(p) == mv.Kind));
                    if (hasReserve)
                    {
                        // Stacking placements share a node (cubes pile up); ordinary ones claim it.
                        foreach (var node in board.Nodes)
                        {
                            if (zone != null && !zone.Contains(node)) continue;
                            if (mv.Stack || !occupied(node))
                            {
                                result.Add(new LegalMove { Rule = "place", To = node, Kind = mv.Kind });
                            }
                        }
                    }
                }
                else if (mv.Rule == "gain")
                {
                    foreach (var r in def.ResourceTypes ?? new List<string>())
                    {
                        if (state.Supply.GetOrDefault(r, 0) > 0) result.Add(new LegalMove { Rule = "gain", Resource = r });
                    }
                }
                else if (mv.Rule == "buy")
                {
                    foreach (var card in state.Market ?? new List<string>())
                    {
                        if (CanAfford(def, state, player, card)) result.Add(new LegalMove { Rule = "buy", Card = card });
                    }
                }
                else if (mv.Rule == "trade")
                {
                    // A deal is on offer with any partner who can cover their side of it.
                    foreach (var partner in def.Players)
                    {
                        if (partner == player) continue;
                        if (mv.Get != null && !CanPay(state, partner, mv.Get)) continue;
                        result.Add(new LegalMove { Rule = "trade", With = partner, Give = mv.Give, Get = mv.Get });
                    }
                }
                else if (mv.Rule == "bid")
                {
                    // The legal bids are a finite ladder: above the standing bid, up to what
                    // the player holds. Enumerating them keeps legalMoves a list.
                    var lot = state.Market != null && state.Market.Count > 0 ? state.Market[0] : null;
                    var currency = def.Auction != null ? def.Auction.Resource : null;
                    if (lot != null && currency != null)
                    {
                        var purse = state.Resources == null ? 0 : state.Resources.GetOr(player, null).GetOrDefault(currency, 0);
                        for (var amount = (state.HighBid ?? 0) + 1; amount <= purse; amount++)
                        {
                            result.Add(new LegalMove { Rule = "bid", Amount = amount });
                        }
                    }
                }
                else if (mv.Rule == "pass") result.Add(new LegalMove { Rule = "pass" });
                else if (mv.Rule == "roll")
                {
                    // Press-your-luck rolls again on top of a standing pending — that IS the
                    // game. A race roll does not: the value is a distance waiting to be
                    // spent, so rolling twice would silently discard the first roll.
                    if (mv.PressLuck != false || (state.Pending ?? 0) == 0)
                        result.Add(new LegalMove { Rule = "roll" });
                }
                else if (mv.Rule == "trackMove")
                {
                    var steps = state.Pending ?? 0;
                    if (steps > 0 && def.Track != null)
                    {
                        foreach (var p in pieces)
                        {
                            if (p.Owner != player) continue;
                            var from = state.Pieces.GetOr(p.Id, null);
                            if (from == null) continue;
                            var to = TrackAdvance(def.Track, from, steps);
                            // Landing where you started means two different things. On a
                            // looping track it is a full lap — a real walk, and refusing it
                            // deadlocks the game whenever the die matches the lap length. On
                            // a finite track it can only mean the pawn is already on the
                            // finish with nowhere left to go.
                            if (to == null || (!def.Track.Loop && to == from)) continue;
                            var walk = new LegalMove { Rule = "trackMove", Piece = p.Id, To = to };
                            if (mv.HitReturn)
                            {
                                // Contact's third outcome: the occupant is neither taken nor
                                // compared — it loses its progress. Everyone standing there
                                // who is not ours goes home.
                                var sent = new List<string>();
                                foreach (var q in pieces)
                                {
                                    if (q.Owner != player && state.Pieces.GetOr(q.Id, null) == to) sent.Add(q.Id);
                                }
                                if (sent.Count > 0) walk.Returns = sent;
                            }
                            result.Add(walk);
                        }
                    }
                }
                else if (mv.Rule == "hold") result.Add(new LegalMove { Rule = "hold" });
                else if (mv.Rule == "draw")
                {
                    var deckCount = state.DeckZone.GetOrDefault(player, null);
                    var discardCount = state.Discard.GetOrDefault(player, null);
                    if ((deckCount == null ? 0 : deckCount.Count) + (discardCount == null ? 0 : discardCount.Count) > 0)
                    {
                        result.Add(new LegalMove { Rule = "draw" });
                    }
                }
                else if (mv.Rule == "play")
                {
                    var seen = new HashSet<string>();
                    foreach (var card in state.Hand.GetOrDefault(player, null) ?? new List<string>())
                    {
                        if (seen.Add(card)) result.Add(new LegalMove { Rule = "play", Card = card });
                    }
                }
                else if (mv.Rule == "playSequence")
                {
                    // Addressed by hand position: with handVisibility "others" the actor cannot
                    // see these cards, so naming them would leak information they do not hold.
                    var hand = state.Hand.GetOrDefault(player, null) ?? new List<string>();
                    for (var i = 0; i < hand.Count; i++) result.Add(new LegalMove { Rule = "playSequence", Index = i });
                }
                else if (mv.Rule == "vote")
                {
                    if (state.Alive.GetOrDefault(player, false) && !(state.Votes != null && state.Votes.ContainsKey(player)))
                    {
                        foreach (var target in def.Players)
                        {
                            if (target != player && state.Alive.GetOrDefault(target, false))
                            {
                                result.Add(new LegalMove { Rule = "vote", Voter = player, To = target });
                            }
                        }
                    }
                }
                else if (mv.Rule == "questVote")
                {
                    var onTeam = state.ProposedTeam == null || state.ProposedTeam.Contains(player);
                    var rightPhase = state.Phase == null || state.Phase == "quest";
                    if (rightPhase && onTeam && state.Alive.GetOrDefault(player, false) &&
                        !(state.Votes != null && state.Votes.ContainsKey(player)))
                    {
                        result.Add(new LegalMove { Rule = "questVote", Voter = player, To = "succeed" });
                        // Only players on a designated team may sabotage; expressed as data via
                        // questFailTeams, not a hardcoded team name.
                        var role = state.Roles.GetOrDefault(player, "");
                        var team = def.RoleTeams.GetOrDefault(role ?? "", null);
                        if (def.QuestFailTeams == null || (team != null && def.QuestFailTeams.Contains(team)))
                        {
                            result.Add(new LegalMove { Rule = "questVote", Voter = player, To = "fail" });
                        }
                    }
                }
                else if (mv.Rule == "propose")
                {
                    if (state.Phase == "propose" && def.Turn.Order[state.LeaderIndex ?? 0] == player && def.QuestTeamSize.HasValue)
                    {
                        foreach (var team in Combinations(def.Players, def.QuestTeamSize.Value))
                        {
                            result.Add(new LegalMove { Rule = "propose", Voter = player, Team = team });
                        }
                    }
                }
                else if (mv.Rule == "approve")
                {
                    if (state.Phase == "approve" && state.Alive.GetOrDefault(player, false) &&
                        !(state.Votes != null && state.Votes.ContainsKey(player)))
                    {
                        result.Add(new LegalMove { Rule = "approve", Voter = player, To = "approve" });
                        result.Add(new LegalMove { Rule = "approve", Voter = player, To = "reject" });
                    }
                }
                else if (mv.Rule == "step" && mv.Params != null && board != null)
                {
                    var pr = mv.Params;
                    Func<string, string> kindAt = id =>
                    {
                        var pc = pieces.FirstOrDefault(p => p.Id == id);
                        return pc != null ? kindOf(pc) : null;
                    };
                    // lastMoveGuard: only squares the previous move flew over are on offer.
                    var throughSet = mv.LastMoveThrough ? PassedThrough(def, state) : null;
                    // zoneRestricted: destinations walled into a fixed node set (the palace).
                    var zone = mv.WithinNodes != null ? new HashSet<string>(mv.WithinNodes) : null;
                    // throughSafety: the enemy's capturing reach, computed once for this rule.
                    var unsafeSquares = mv.ThroughSafety ? UnsafeFor(def, state, player) : null;
                    // Castling: the partner piece the effect displaces must be unmoved too.
                    var partnerMoved = mv.UnmovedOnly && mv.Effects != null &&
                        mv.Effects.Any(e => e.Op == "movePiece" && state.Moved.GetOrDefault(e.Piece, false));
                    var f = pr.Forward ? Board.Facing(def, player) : 1;
                    var reach = pr.Range ?? 1;

                    foreach (var p in pieces)
                    {
                        if (p.Owner != player) continue;
                        if (mv.Kind != null && kindOf(p) != mv.Kind) continue;
                        if (mv.UnmovedOnly && (state.Moved.GetOrDefault(p.Id, false) || partnerMoved)) continue;
                        var from = state.Pieces.GetOr(p.Id, null);
                        if (from == null) continue;
                        // Cannot castle out of check: may not start from an attacked square.
                        if (unsafeSquares != null && unsafeSquares.Contains(from)) continue;
                        var c = board.CoordOf(from);
                        if (c == null) continue;

                        for (var vi = 0; vi < pr.Vectors.Count; vi++)
                        {
                            int dx = pr.Vectors[vi][0], dy = pr.Vectors[vi][1];
                            // legBlock: a blockable leaper's legs must all be empty.
                            if (pr.Through != null && vi < pr.Through.Count && pr.Through[vi] != null)
                            {
                                var blocked = false;
                                foreach (var leg in pr.Through[vi])
                                {
                                    var legNode = board.NodeAt(c[0] + leg[0], c[1] + leg[1] * f);
                                    if (legNode == null || occupied(legNode)) { blocked = true; break; }
                                }
                                if (blocked) continue;
                            }
                            // Screen slide: the piece flies over pieces and may land only once it
                            // has crossed exactly `screens` of them.
                            var jumped = 0;
                            for (var k = 1; k <= reach; k++)
                            {
                                var dest = board.NodeAt(c[0] + dx * k, c[1] + dy * f * k);
                                if (dest == null) break;
                                // throughSafety: every square strictly between must be empty and
                                // outside the enemy's capturing reach.
                                if (unsafeSquares != null && TransitUnsafe(board, c, dx * k, dy * f * k, nodeToPiece, unsafeSquares)) continue;
                                string occupantId;
                                nodeToPiece.TryGetValue(dest, out occupantId);
                                var mayLand = !pr.Screens.HasValue || jumped == pr.Screens.Value;
                                if (occupantId == null)
                                {
                                    if (mayLand &&
                                        (pr.Target == "empty" || pr.Target == "move-or-capture") &&
                                        (throughSet == null || throughSet.Contains(dest)) &&
                                        (zone == null || zone.Contains(dest)))
                                    {
                                        result.Add(new LegalMove { Rule = "step", Piece = p.Id, To = dest });
                                    }
                                    continue; // slide through empties (range > 1)
                                }
                                if (mayLand &&
                                    owner.GetOr(occupantId, null) != player &&
                                    (pr.Target == "enemy" || pr.Target == "move-or-capture") &&
                                    (throughSet == null || throughSet.Contains(dest)) &&
                                    (zone == null || zone.Contains(dest)) &&
                                    !(pr.CaptureNotKinds != null && pr.CaptureNotKinds.Contains(kindAt(occupantId) ?? "")))
                                {
                                    var lm = new LegalMove { Rule = "step", Piece = p.Id, To = dest };
                                    if (pr.Capture == "replace" || pr.Capture == "byRank") lm.Captures = occupantId;
                                    // byRank: the attack is legal whatever the ranks — you may charge
                                    // a stronger piece and die learning what it was.
                                    if (pr.Capture == "byRank") lm.Resolve = "byRank";
                                    result.Add(lm);
                                }
                                if (!pr.Screens.HasValue) break; // any piece blocks an ordinary slide
                                if (pr.ScreenNotKinds != null && pr.ScreenNotKinds.Contains(kindAt(occupantId) ?? "")) break;
                                jumped++;
                                if (jumped > pr.Screens.Value) break;
                            }
                        }
                    }
                }
                else if (mv.Rule == "jump-capture" && mv.Params != null && board != null)
                {
                    var pr = mv.Params;
                    var zone = mv.WithinNodes != null ? new HashSet<string>(mv.WithinNodes) : null;
                    var f = pr.Forward ? Board.Facing(def, player) : 1;
                    foreach (var p in pieces)
                    {
                        if (p.Owner != player) continue;
                        if (mv.Kind != null && kindOf(p) != mv.Kind) continue;
                        if (mv.UnmovedOnly && state.Moved.GetOrDefault(p.Id, false)) continue;
                        var from = state.Pieces.GetOr(p.Id, null);
                        if (from == null) continue;
                        var c = board.CoordOf(from);
                        if (c == null) continue;
                        foreach (var v in pr.Vectors)
                        {
                            int dx = v[0], dy = v[1];
                            var mid = board.NodeAt(c[0] + dx, c[1] + dy * f);
                            if (mid == null) continue;
                            string jumpedId;
                            nodeToPiece.TryGetValue(mid, out jumpedId);
                            if (jumpedId == null || owner.GetOr(jumpedId, null) == player) continue; // must leap an enemy
                            var land = board.NodeAt(c[0] + 2 * dx, c[1] + 2 * dy * f);
                            if (land == null || nodeToPiece.ContainsKey(land)) continue; // landing must be empty
                            if (zone != null && !zone.Contains(land)) continue;
                            var lm = new LegalMove { Rule = "jump-capture", Piece = p.Id, To = land };
                            if (pr.Capture == "replace") lm.Captures = jumpedId;
                            result.Add(lm);
                        }
                    }
                }

                // Tag whatever this rule generated with what it spends — the die face and
                // the resources — so applyCommand charges for it without re-deriving the rule.
                var tag = mv.RequiresDie != null || mv.Cost != null || mv.Into != null ||
                          mv.Effects != null || mv.ChainCapture.HasValue;
                if (tag)
                {
                    for (var i = before; i < result.Count; i++)
                    {
                        var m = result[i];
                        if (mv.RequiresDie != null) m.Die = mv.RequiresDie;
                        if (mv.Cost != null) m.Cost = mv.Cost;
                        if (mv.Into != null) m.Into = mv.Into;
                        if (mv.Effects != null)
                        {
                            m.Effects = mv.Effects;
                            if (mv.When != null) m.When = mv.When;
                        }
                        if (mv.ChainCapture == true) m.Chain = true;
                    }
                }
            }

            // Mid-capture-chain the mover is pinned: only the chained piece's captures exist.
            if (state.Chained != null && owner.GetOr(state.Chained, null) == player)
            {
                result = result.Where(m => m.Piece == state.Chained && m.Captures != null).ToList();
            }
            // OrderBy is a stable sort, which the reference's Array.prototype.sort also is.
            return result.OrderBy(m => m, MoveComparer).ToList();
        }

        /// Moves a player may actually make. With a `royal` piece declared, moves that
        /// leave it in check are removed.
        public static List<LegalMove> LegalMovesFor(GameDefinition def, GameState state, string player)
        {
            var moves = PseudoMovesFor(def, state, player, false);
            List<LegalMove> safe;
            if (def.Royal == null) safe = moves;
            else
            {
                safe = new List<LegalMove>();
                foreach (var m in moves)
                {
                    if (m.Piece == null || m.To == null) { safe.Add(m); continue; }
                    var probe = state.Clone();
                    var pieces = state.Pieces.Clone();
                    pieces[m.Piece] = m.To;
                    if (m.Captures != null) pieces[m.Captures] = null;
                    probe.Pieces = pieces;
                    if (!Primitives.IsThreatened(def, probe, player)) safe.Add(m);
                }
            }
            // Forced capture (checkers): when any capture is legal, only captures are.
            if (def.MandatoryCapture)
            {
                var captures = safe.Where(m => m.Captures != null).ToList();
                if (captures.Count > 0) return captures;
            }
            return safe;
        }

        // ------------------------------------------------------------ cost & payment

        private static bool CanPay(GameState state, string player, OrderedMap<int> cost)
        {
            var res = state.Resources == null ? null : state.Resources.GetOr(player, null);
            foreach (var need in cost) if (res.GetOrDefault(need.Key, 0) < need.Value) return false;
            return true;
        }

        /// Charge an action's cost, returning it to supply.
        private static void PayCost(GameState next, string player, OrderedMap<int> cost)
        {
            if (cost == null) return;
            var resources = CloneCounts(next.Resources);
            var supply = next.Supply != null ? next.Supply.Clone() : new OrderedMap<int>();
            foreach (var need in cost)
            {
                resources[player][need.Key] = resources[player].GetOr(need.Key, 0) - need.Value;
                supply[need.Key] = supply.GetOr(need.Key, 0) + need.Value;
            }
            next.Resources = resources;
            next.Supply = supply;
        }

        /// Remove one die of the given face from the pool.
        private static void SpendDie(GameState next, string die)
        {
            if (die == null || next.DicePool == null) return;
            var pool = new List<string>(next.DicePool);
            var i = pool.IndexOf(die);
            if (i >= 0) pool.RemoveAt(i);
            next.DicePool = pool;
        }

        /// Every card the player has acquired, wherever it sits.
        private static List<string> OwnedCards(GameState state, string player)
        {
            var owned = new List<string>();
            owned.AddRange(state.DeckZone.GetOrDefault(player, null) ?? new List<string>());
            owned.AddRange(state.Hand.GetOrDefault(player, null) ?? new List<string>());
            owned.AddRange(state.Discard.GetOrDefault(player, null) ?? new List<string>());
            return owned;
        }

        private static bool CanAfford(GameDefinition def, GameState state, string player, string cardId)
        {
            var card = def.Cards.GetOrDefault(cardId, null);
            if (card == null) return false;
            // Prerequisites: a technology is unavailable until what it builds on is owned.
            if (card.Requires != null && card.Requires.Count > 0)
            {
                var owned = OwnedCards(state, player);
                foreach (var r in card.Requires) if (!owned.Contains(r)) return false;
            }
            var res = state.Resources == null ? null : state.Resources.GetOr(player, null);
            var bon = state.Bonuses == null ? null : state.Bonuses.GetOr(player, null);
            if (card.Cost != null)
            {
                foreach (var need in card.Cost)
                {
                    var pay = Math.Max(0, need.Value - bon.GetOrDefault(need.Key, 0));
                    if (res.GetOrDefault(need.Key, 0) < pay) return false;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ geometry

        /// Squares the last-moved piece passed over: strictly between from and to.
        private static HashSet<string> PassedThrough(GameDefinition def, GameState state)
        {
            var found = new HashSet<string>();
            var lm = state.LastMove;
            if (lm == null || def.Board == null) return found;
            var board = Board.Build(def, state);
            var a = board.CoordOf(lm.From);
            var b = board.CoordOf(lm.To);
            if (a == null || b == null) return found;
            var spanX = b[0] - a[0];
            var spanY = b[1] - a[1];
            // Only a straight or diagonal line has a well-defined path.
            if (spanX != 0 && spanY != 0 && Math.Abs(spanX) != Math.Abs(spanY)) return found;
            var steps = Math.Max(Math.Abs(spanX), Math.Abs(spanY));
            for (var k = 1; k < steps; k++)
            {
                var node = board.NodeAt(a[0] + Math.Sign(spanX) * k, a[1] + Math.Sign(spanY) * k);
                if (node != null) found.Add(node);
            }
            return found;
        }

        /// Every square some enemy of `player` could capture on right now.
        private static HashSet<string> UnsafeFor(GameDefinition def, GameState state, string player)
        {
            var found = new HashSet<string>();
            foreach (var enemy in def.Turn.Order)
            {
                if (enemy == player) continue;
                foreach (var m in PseudoMovesFor(def, state, enemy, true)) if (m.To != null) found.Add(m.To);
            }
            return found;
        }

        /// True when the straight/diagonal transit from `c` by (tx,ty) crosses an
        /// occupied or attacked square.
        private static bool TransitUnsafe(Board board, int[] c, int tx, int ty,
            Dictionary<string, string> nodeToPiece, HashSet<string> unsafeSquares)
        {
            if (tx != 0 && ty != 0 && Math.Abs(tx) != Math.Abs(ty)) return false; // no well-defined path
            var steps = Math.Max(Math.Abs(tx), Math.Abs(ty));
            for (var s = 1; s < steps; s++)
            {
                var node = board.NodeAt(c[0] + Math.Sign(tx) * s, c[1] + Math.Sign(ty) * s);
                if (node == null || nodeToPiece.ContainsKey(node) || unsafeSquares.Contains(node)) return true;
            }
            return false;
        }

        /// Does a finished move satisfy its rule's `when` gate?
        private static bool MoveWhenHolds(GameDefinition def, GameState state, string player, LegalMove move)
        {
            var when = move.When;
            if (when == null) return true;
            if (when.FarRank == true)
            {
                if (def.Board == null || def.Board.Type != "squareGrid" || move.To == null) return false;
                var goalY = Board.Facing(def, player) > 0 ? def.Board.Height - 1 : 0;
                var c = Board.Build(def, state).CoordOf(move.To);
                if (c == null || c[1] != goalY) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------- effects

        /// Apply effects to one player, mutating the working state. The engine dispatches
        /// on `op` and never reads a card id, so what a card does lives in the definition.
        private static void ApplyEffects(GameDefinition def, GameState next, string player,
            List<EffectDef> effects, string ctxPiece, string ctxLastMoved)
        {
            // Captured before any mutation: the reference computes a patch against the
            // state it was handed, so a second deckInsert would still read the original pile.
            var baseDiscard = next.Discard;
            bool touchedResources = false, touchedPoints = false, touchedKinds = false;
            bool touchedPieces = false, touchedMoved = false, touchedZones = false;

            foreach (var e in effects)
            {
                if (e.Op == "gain")
                {
                    if (!touchedResources) { next.Resources = CloneCounts(next.Resources); touchedResources = true; }
                    next.Resources[player][e.Resource] = next.Resources[player].GetOr(e.Resource, 0) + (e.Amount ?? 0);
                }
                else if (e.Op == "score")
                {
                    if (!touchedPoints)
                    {
                        next.Points = next.Points != null ? next.Points.Clone() : new OrderedMap<int>();
                        touchedPoints = true;
                    }
                    next.Points[player] = next.Points.GetOr(player, 0) + (e.Amount ?? 0);
                }
                else if (e.Op == "transformKind")
                {
                    // Promotion: the moved piece's kind changes and every kind-filtered rule follows.
                    if (ctxPiece != null)
                    {
                        if (!touchedKinds)
                        {
                            next.Kinds = next.Kinds != null ? next.Kinds.Clone() : new OrderedMap<string>();
                            touchedKinds = true;
                        }
                        next.Kinds[ctxPiece] = e.Kind;
                    }
                }
                else if (e.Op == "removePiece")
                {
                    // En passant: the removed piece is the one that just moved, not the occupant.
                    if (e.Target == "lastMoved" && ctxLastMoved != null)
                    {
                        if (!touchedPieces) { next.Pieces = next.Pieces.Clone(); touchedPieces = true; }
                        next.Pieces[ctxLastMoved] = null;
                    }
                }
                else if (e.Op == "movePiece")
                {
                    // Castling's second half: the rook travels by the king's rule, and its
                    // history closes too.
                    if (!touchedPieces) { next.Pieces = next.Pieces.Clone(); touchedPieces = true; }
                    next.Pieces[e.Piece] = e.To;
                    if (next.Moved != null)
                    {
                        if (!touchedMoved) { next.Moved = next.Moved.Clone(); touchedMoved = true; }
                        next.Moved[e.Piece] = true;
                    }
                }
                else if (e.Op == "addModule")
                {
                    // Modular board: the map grows by the module this effect names.
                    var module = def.Modules.GetOrDefault(e.Module, null);
                    if (module != null)
                    {
                        var nodes = new List<string>(next.AddedNodes ?? new List<string>());
                        nodes.AddRange(module.Nodes ?? new List<string>());
                        next.AddedNodes = nodes;
                        var edges = new List<string[]>(next.AddedEdges ?? new List<string[]>());
                        edges.AddRange(module.Edges ?? new List<string[]>());
                        next.AddedEdges = edges;
                    }
                }
                else
                {
                    // deckInsert: the discard comes back shuffled and on top, so what was
                    // already drawn is drawn again soon.
                    var seed = (uint)(next.Rng ?? 0);
                    var shuffled = Rng.Shuffle(baseDiscard.GetOrDefault(player, null) ?? new List<string>(), ref seed);
                    if (!touchedZones)
                    {
                        next.DeckZone = CloneZones(next.DeckZone);
                        next.Discard = CloneZones(next.Discard);
                        touchedZones = true;
                    }
                    shuffled.AddRange(next.DeckZone[player]);
                    next.DeckZone[player] = shuffled;
                    next.Discard[player] = new List<string>();
                    next.Rng = seed;
                }
            }
        }

        // ------------------------------------------------------------ round boundary

        /// Every player gains each entry's `resource` equal to what they hold of `from`.
        /// Production pays out of the general stock, not `supply` — which is why holding
        /// it is worth more than taking the resource once.
        private static OrderedMap<OrderedMap<int>> Produce(GameDefinition def, GameState state)
        {
            var resources = CloneCounts(state.Resources);
            foreach (var player in def.Players)
            {
                foreach (var p in def.Production)
                {
                    resources[player][p.Resource] = resources[player].GetOr(p.Resource, 0) + resources[player].GetOr(p.From, 0);
                }
            }
            return resources;
        }

        /// Players sorted by the initiative they declared; unset counts as last, ties keep
        /// seat order.
        private static List<string> ByInitiative(GameDefinition def, GameState state)
        {
            var seats = new List<int>();
            for (var i = 0; i < def.Turn.Order.Count; i++) seats.Add(i);
            return seats
                .OrderBy(seat => state.Initiative != null && state.Initiative.ContainsKey(def.Turn.Order[seat])
                    ? state.Initiative[def.Turn.Order[seat]]
                    : int.MaxValue)
                .ThenBy(seat => seat)
                .Select(seat => def.Turn.Order[seat])
                .ToList();
        }

        /// Move every hand `direction` seats along the turn order (drafting).
        private static OrderedMap<List<string>> RotateHands(GameDefinition def, GameState state)
        {
            var order = def.Turn.Order;
            var n = order.Count;
            var shift = ((def.PassHands.Direction % n) + n) % n;
            // Assigned in turn order, not rotated order: key order is part of a
            // deterministic snapshot (B4).
            var hand = new OrderedMap<List<string>>();
            for (var i = 0; i < n; i++)
            {
                hand[order[i]] = state.Hand.GetOrDefault(order[((i - shift) % n + n) % n], null) ?? new List<string>();
            }
            return hand;
        }

        /// Return placed pieces of the recalled kind to reserve.
        private static OrderedMap<string> RecallPieces(GameDefinition def, GameState state)
        {
            var kind = def.Recall.Kind;
            var pieces = state.Pieces.Clone();
            if (def.Pieces != null)
            {
                foreach (var p in def.Pieces) if (kind == null || p.Kind == kind) pieces[p.Id] = null;
            }
            return pieces;
        }

        /// Award the lot when the bidding wraps. Nobody pays for losing — that, not the
        /// amount, is what separates an auction from a cost.
        private static void ResolveAuction(GameDefinition def, GameState next)
        {
            var winner = next.HighBidder;
            var lot = next.Market != null && next.Market.Count > 0 ? next.Market[0] : null;
            if (string.IsNullOrEmpty(winner) || lot == null)
            {
                next.HighBid = 0;
                next.HighBidder = null;
                return;
            }
            var currency = def.Auction.Resource;
            var price = next.HighBid ?? 0;
            var resources = CloneCounts(next.Resources);
            var supply = next.Supply != null ? next.Supply.Clone() : new OrderedMap<int>();
            resources[winner][currency] = resources[winner].GetOr(currency, 0) - price;
            supply[currency] = supply.GetOr(currency, 0) + price;
            var points = next.Points != null ? next.Points.Clone() : new OrderedMap<int>();
            var card = def.Cards.GetOrDefault(lot, null);
            points[winner] = points.GetOr(winner, 0) + (card != null ? card.Points : 0);
            var market = next.Market.Where(c => c != lot).ToList();
            var deckPos = next.DeckPos ?? 0;
            var deck = next.Deck ?? (def.Market != null ? def.Market.Deck : null) ?? new List<string>();
            if (deckPos < deck.Count)
            {
                market.Add(deck[deckPos]);
                deckPos++;
            }
            next.Resources = resources;
            next.Supply = supply;
            next.Points = points;
            next.Market = market;
            next.DeckPos = deckPos;
            next.HighBid = 0;
            next.HighBidder = null;
        }

        // ---------------------------------------------------------------- scoring

        /// How many complete groups of `n` identical cards the player collected — counted
        /// over the played pile, since a set is what you laid down.
        private static int CompleteSets(GameState state, string player, int? n)
        {
            if (!n.HasValue || n.Value <= 0) return 0;
            var counts = new OrderedMap<int>();
            foreach (var card in state.Discard.GetOrDefault(player, null) ?? new List<string>())
            {
                counts[card] = counts.GetOr(card, 0) + 1;
            }
            var sets = 0;
            foreach (var held in counts.Values) sets += held / n.Value;
            return sets;
        }

        /// True when this player has strictly more pieces on the board than anyone else.
        private static bool HasMajority(GameDefinition def, GameState state, string player)
        {
            var owner = Board.OwnerMap(def);
            var count = new OrderedMap<int>();
            foreach (var entry in state.Pieces)
            {
                if (entry.Value == null) continue;
                var who = owner.GetOr(entry.Key, "");
                count[who] = count.GetOr(who, 0) + 1;
            }
            var mine = count.GetOr(player, 0);
            foreach (var p in def.Players)
            {
                if (p == player) continue;
                if (count.GetOr(p, 0) >= mine) return false;
            }
            return true;
        }

        /// Most pieces standing on any one node. Board-wide, so the subject is irrelevant.
        private static int TallestPile(GameState state)
        {
            var perNode = new OrderedMap<int>();
            var tallest = 0;
            foreach (var entry in state.Pieces)
            {
                if (entry.Value == null) continue;
                var n = perNode.GetOr(entry.Value, 0) + 1;
                perNode[entry.Value] = n;
                if (n > tallest) tallest = n;
            }
            return tallest;
        }

        /// Award every objective's points to each player who satisfies it.
        private static void ScoreObjectives(GameDefinition def, GameState next)
        {
            if (def.Objectives == null || def.Objectives.Count == 0) return;
            var points = next.Points != null ? next.Points.Clone() : new OrderedMap<int>();
            foreach (var player in def.Players)
            {
                foreach (var obj in def.Objectives)
                {
                    // A personal objective pays nobody else — the private half of a semi-co-op.
                    if (obj.Player != null && obj.Player != player) continue;
                    var n = obj.Params != null ? obj.Params.N : null;
                    if (obj.Primitive == "setCollection")
                    {
                        points[player] = points.GetOr(player, 0) + obj.Points * CompleteSets(next, player, n);
                    }
                    else if (obj.Primitive == "adjacencyScoring")
                    {
                        points[player] = points.GetOr(player, 0) + obj.Points * Primitives.AdjacentPairs(def, next, player);
                    }
                    else if (LeafHolds(def, next, obj.Primitive, player, n,
                                       obj.Params != null ? obj.Params.Nodes : null))
                    {
                        points[player] = points.GetOr(player, 0) + obj.Points;
                    }
                }
            }
            next.Points = points;
        }

        /// Player with the strictly highest points, or null when tied — a shared result,
        /// not an arbitrary winner.
        private static string HighestScorer(GameDefinition def, GameState state)
        {
            string best = null;
            var bestScore = 0;
            var first = true;
            var tied = false;
            foreach (var player in def.Players)
            {
                var score = state.Points.GetOrDefault(player, 0);
                if (first || score > bestScore)
                {
                    bestScore = score;
                    best = player;
                    tied = false;
                    first = false;
                }
                else if (score == bestScore) tied = true;
            }
            return tied ? null : best;
        }

        // ---------------------------------------------------------------- primitives

        /// Walk `steps` spaces from `from`. A looping track wraps; otherwise a walk that
        /// would pass the end stops ON the end — refusing it deadlocks a race the moment a
        /// pawn is closer to the finish than the die can land on it.
        private static string TrackAdvance(TrackDef track, string from, int steps)
        {
            var at = track.Order.IndexOf(from);
            if (at < 0) return null;
            var raw = at + steps;
            if (!track.Loop) return track.Order[System.Math.Min(raw, track.Order.Count - 1)];
            var n = track.Order.Count;
            return track.Order[((raw % n) + n) % n];
        }

        private static bool LeafHolds(GameDefinition def, GameState state, string primitive, string player, int? n,
                                      List<string> goalNodes = null)
        {
            switch (primitive)
            {
                case "noLegalMoves": return Primitives.NoLegalMoves(def, state, player);
                case "lineOfN": return Primitives.LineOfN(def, state, player, n ?? 0);
                case "elimination": return Primitives.Elimination(def, state, player);
                case "raceToGoal": return Primitives.RaceToGoal(def, state, player, goalNodes);
                case "isThreatened": return Primitives.IsThreatened(def, state, player);
                case "threshold": return n.HasValue && state.Points.GetOrDefault(player, 0) >= n.Value;
                case "teamElimination": return Primitives.TeamElimination(def, state, player);
                case "teamParity": return Primitives.TeamParity(def, state, player);
                case "teamThreshold": return n.HasValue && state.TeamScore.GetOrDefault(player, 0) >= n.Value;
                case "rejectionLimit": return n.HasValue && (state.RejectionStreak ?? 0) >= n.Value;
                case "sequenceComplete": return def.Sequence != null && (state.StackTop ?? 0) >= def.Sequence.Max;
                case "strikeLimit": return n.HasValue && (state.Strikes ?? 0) >= n.Value;
                case "roundLimit":
                    {
                        var limit = n ?? def.Rounds;
                        return limit.HasValue && (state.Round ?? 0) >= limit.Value;
                    }
                case "pileLimit": return n.HasValue && TallestPile(state) >= n.Value;
                case "allPassed": return (state.PassStreak ?? 0) >= def.Players.Count;
                case "majority": return HasMajority(def, state, player);
                default: return false;
            }
        }

        private static bool PrimitiveHolds(GameDefinition def, GameState state, WinConditionDef wc, string player)
        {
            if (wc.Primitive == "all")
            {
                if (wc.Of == null) return true;
                foreach (var s in wc.Of)
                {
                    var v = LeafHolds(def, state, s.Primitive, player, s.Params != null ? s.Params.N : null,
                                      s.Params != null ? s.Params.Nodes : null);
                    if (s.Not) v = !v;
                    if (!v) return false;
                }
                return true;
            }
            return LeafHolds(def, state, wc.Primitive, player, wc.Params != null ? wc.Params.N : null,
                             wc.Params != null ? wc.Params.Nodes : null);
        }

        private static GameState EvaluateWin(GameDefinition def, GameState state, string lastMoved)
        {
            foreach (var wc in def.WinConditions)
            {
                var subject = wc.Subject == "active" ? ActivePlayer(def, state)
                    : wc.Subject == "lastMoved" ? lastMoved
                    : wc.Subject;
                if (!PrimitiveHolds(def, state, wc, subject)) continue;
                if (wc.Outcome == "subjectWins")
                {
                    state.Status = "ended";
                    state.Winner = subject;
                    return state;
                }
                if (wc.Outcome == "draw")
                {
                    state.Status = "ended";
                    state.Winner = null;
                    return state;
                }
                if (wc.Outcome == "mostPointsWins")
                {
                    // Final scoring happens once, at resolution: award objectives, then
                    // compare. Objectives never affect play, only the closing total.
                    ScoreObjectives(def, state);
                    state.Status = "ended";
                    state.Winner = HighestScorer(def, state);
                    return state;
                }
                // activeLoses
                state.Status = "ended";
                state.Winner = def.Turn.Order.FirstOrDefault(p => p != subject);
                return state;
            }
            return state;
        }

        // ------------------------------------------------------------------ helpers

        /// All size-k subsets of `items`, in stable order (deterministic enumeration, B4).
        private static List<List<string>> Combinations(List<string> items, int k)
        {
            var found = new List<List<string>>();
            if (k < 0 || k > items.Count) return found;
            if (k == 0)
            {
                found.Add(new List<string>());
                return found;
            }
            if (k == items.Count)
            {
                found.Add(new List<string>(items));
                return found;
            }
            var head = items[0];
            var rest = items.GetRange(1, items.Count - 1);
            foreach (var c in Combinations(rest, k - 1))
            {
                var withHead = new List<string> { head };
                withHead.AddRange(c);
                found.Add(withHead);
            }
            found.AddRange(Combinations(rest, k));
            return found;
        }

        private static string LowestReserve(GameDefinition def, GameState state, string player, string kind)
        {
            string lowest = null;
            foreach (var p in def.Pieces ?? new List<PieceDef>())
            {
                if (p.Owner != player) continue;
                if (state.Pieces.GetOr(p.Id, null) != null) continue;
                var effective = state.Kinds != null ? state.Kinds.GetOr(p.Id, p.Kind) : p.Kind;
                if (kind != null && effective != kind) continue;
                if (lowest == null || Cmp(p.Id, lowest) < 0) lowest = p.Id;
            }
            return lowest;
        }

        private static OrderedMap<OrderedMap<int>> CloneCounts(OrderedMap<OrderedMap<int>> src)
        {
            var copy = new OrderedMap<OrderedMap<int>>();
            if (src != null) foreach (var entry in src) copy[entry.Key] = entry.Value.Clone();
            return copy;
        }

        private static OrderedMap<List<string>> CloneZones(OrderedMap<List<string>> src)
        {
            var copy = new OrderedMap<List<string>>();
            if (src != null) foreach (var entry in src) copy[entry.Key] = new List<string>(entry.Value);
            return copy;
        }

        private static bool SameTeam(List<string> a, List<string> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            var x = new List<string>(a);
            var y = new List<string>(b);
            x.Sort(Cmp);
            y.Sort(Cmp);
            for (var i = 0; i < x.Count; i++) if (x[i] != y[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ the turn

        private static GameState Advance(GameDefinition def, GameState state, GameState next, string mover, bool patchSetPassStreak)
        {
            // Action points: the turn stays with the same player until their budget runs out.
            var apLeft = def.ActionPoints.HasValue ? (state.ApLeft ?? def.ActionPoints.Value) - 1 : 0;
            var keepsTurn = def.ActionPoints.HasValue && apLeft > 0;
            var turnIndex = keepsTurn ? state.TurnIndex : (state.TurnIndex + 1) % OrderOf(def, state).Count;
            // A round completes when play wraps back to the first seat. Counting it here
            // rather than per move keeps it correct for any move rule, including ones that
            // pass the turn early or not at all.
            var wrapped = !keepsTurn && turnIndex == 0;
            // With phases, one wrap ends a phase; the round ends only when phases wrap too.
            var phaseIndex = wrapped && def.Phases != null
                ? (int?)(((state.PhaseIndex ?? 0) + 1) % def.Phases.Count)
                : state.PhaseIndex;
            var roundEnded = wrapped && (def.Phases == null || phaseIndex == 0);

            next.Status = "playing";
            next.Winner = null;
            next.TurnIndex = turnIndex;
            if (roundEnded && def.Rounds.HasValue) next.Round = (state.Round ?? 0) + 1;
            if (phaseIndex.HasValue) next.PhaseIndex = phaseIndex;
            if (def.ActionPoints.HasValue) next.ApLeft = keepsTurn ? apLeft : def.ActionPoints.Value;
            // Acting breaks the streak; only `pass` sets it.
            if (state.PassStreak.HasValue && !patchSetPassStreak) next.PassStreak = 0;

            // Production pays out before the round's win check, so the round it completes
            // can end the game.
            if (roundEnded && def.Production != null) next.Resources = Produce(def, next);
            // The auction closes when everyone has had their one say (once-around).
            if (roundEnded && def.Auction != null) ResolveAuction(def, next);
            // Workers come home: the spaces they held are free again next round.
            if (roundEnded && def.Recall != null) next.Pieces = RecallPieces(def, next);
            // Drafting: hands move on, so the cards you passed over are someone else's choice.
            if (roundEnded && def.PassHands != null) next.Hand = RotateHands(def, next);
            // Variable order: the initiative just declared decides who acts first from here
            // — at the end of the card phase, which makes committing to a slow card a cost.
            if (wrapped && def.Turn.OrderBy == "initiative")
            {
                next.Order = ByInitiative(def, next);
                if (roundEnded) next.Initiative = new OrderedMap<int>();
            }
            // A fresh pool is rolled each round: unspent dice do not carry over.
            if (roundEnded && def.ActionDice != null)
            {
                var seed = (uint)(next.Rng ?? 0);
                next.DicePool = RollDicePool(def, ref seed);
                next.Rng = seed;
            }
            return EvaluateWin(def, next, mover);
        }

        public static GameState ApplyCommand(GameDefinition def, GameState state, Command cmd)
        {
            if (state.Status != "playing") throw new EngineError("GAME_ENDED");
            var mover = ActivePlayer(def, state);

            if (cmd.Type == "move")
            {
                var piece = (def.Pieces ?? new List<PieceDef>()).FirstOrDefault(p => p.Id == cmd.Piece);
                if (piece == null) throw new EngineError("UNKNOWN_PIECE");
                if (piece.Owner != mover) throw new EngineError("NOT_YOUR_PIECE");
                if (state.Pieces.GetOr(cmd.Piece, null) == null) throw new EngineError("PIECE_IN_RESERVE");
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Piece == cmd.Piece && m.To == cmd.To);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");

                var fromNode = state.Pieces[cmd.Piece];
                var pieces = state.Pieces.Clone();
                if (chosen.Resolve == "byRank" && chosen.Captures != null)
                {
                    // Contact: compare effective kinds' ranks. The attacker advances only by
                    // winning, dies in place by losing, and a tie removes both pieces.
                    var attacker = RankOf(def, state, cmd.Piece);
                    var defender = RankOf(def, state, chosen.Captures);
                    if (attacker > defender)
                    {
                        pieces[cmd.Piece] = cmd.To;
                        pieces[chosen.Captures] = null;
                    }
                    else if (attacker < defender) pieces[cmd.Piece] = null;
                    else
                    {
                        pieces[cmd.Piece] = null;
                        pieces[chosen.Captures] = null;
                    }
                }
                else
                {
                    pieces[cmd.Piece] = cmd.To;
                    if (chosen.Captures != null) pieces[chosen.Captures] = null;
                }

                var next = state.Clone();
                next.Pieces = pieces;
                SpendDie(next, chosen.Die);
                PayCost(next, mover, chosen.Cost);
                if (chosen.Effects != null && MoveWhenHolds(def, state, mover, chosen))
                {
                    var lastMovedPiece = state.LastMove != null ? state.LastMove.Piece : null;
                    ApplyEffects(def, next, mover, chosen.Effects, cmd.Piece, lastMovedPiece);
                }
                // The moved ledger exists only when a rule cares; first-move-only rules close
                // here. Effects may have marked pieces too (castling's rook), so build on that.
                if (state.Moved != null)
                {
                    var moved = next.Moved.Clone();
                    moved[cmd.Piece] = true;
                    next.Moved = moved;
                }
                // Overwriting lastMove is what closes the en-passant window after one turn.
                if (state.HasLastMove)
                {
                    next.LastMove = new LastMoveRec { Piece = cmd.Piece, From = fromNode, To = cmd.To };
                }

                if (state.HasChained)
                {
                    // Chain capture: a capture the same piece can continue keeps the turn,
                    // pinned to that piece. Like pig's roll, keeping the turn means not
                    // advancing; unlike pig's, the keep is conditional on the board.
                    var probe = next.Clone();
                    probe.Chained = cmd.Piece;
                    var continues = chosen.Chain == true && chosen.Captures != null &&
                                    PseudoMovesFor(def, probe, mover, false).Count > 0;
                    if (continues)
                    {
                        next.Chained = cmd.Piece;
                        next.Status = "playing";
                        next.Winner = null;
                        return EvaluateWin(def, next, mover);
                    }
                    next.Chained = null;
                }
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "place")
            {
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Rule == "place" && m.To == cmd.To);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                var reserve = LowestReserve(def, state, mover, chosen.Kind);
                if (reserve == null) throw new EngineError("NO_RESERVE");
                var next = state.Clone();
                var pieces = state.Pieces.Clone();
                pieces[reserve] = cmd.To;
                next.Pieces = pieces;
                SpendDie(next, chosen.Die);
                PayCost(next, mover, chosen.Cost);
                // Worker placement: the space pays whoever occupies it.
                var nodeEffects = def.NodeEffects.GetOrDefault(cmd.To, null);
                if (nodeEffects != null) ApplyEffects(def, next, mover, nodeEffects, null, null);
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "gain")
            {
                var legal = LegalMovesFor(def, state, mover).Any(m => m.Rule == "gain" && m.Resource == cmd.Resource);
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var supply = state.Supply.Clone();
                supply[cmd.Resource] = supply.GetOr(cmd.Resource, 0) - 1;
                var resources = CloneCounts(state.Resources);
                resources[mover][cmd.Resource] = resources[mover].GetOr(cmd.Resource, 0) + 1;
                next.Supply = supply;
                next.Resources = resources;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "buy")
            {
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Rule == "buy" && m.Card == cmd.Card);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                var card = def.Cards[cmd.Card];
                var next = state.Clone();
                var supply = state.Supply != null ? state.Supply.Clone() : new OrderedMap<int>();
                var resources = CloneCounts(state.Resources);
                if (card.Cost != null)
                {
                    foreach (var need in card.Cost)
                    {
                        var bonus = state.Bonuses == null ? 0 : state.Bonuses.GetOr(mover, null).GetOrDefault(need.Key, 0);
                        var pay = Math.Max(0, need.Value - bonus);
                        resources[mover][need.Key] = resources[mover].GetOr(need.Key, 0) - pay;
                        supply[need.Key] = supply.GetOr(need.Key, 0) + pay;
                    }
                }
                var points = state.Points != null ? state.Points.Clone() : new OrderedMap<int>();
                points[mover] = points.GetOr(mover, 0) + card.Points;
                var bonuses = CloneCounts(state.Bonuses);
                if (card.Bonus != null) bonuses[mover][card.Bonus] = bonuses[mover].GetOr(card.Bonus, 0) + 1;
                var market = (state.Market ?? new List<string>()).Where(c => c != cmd.Card).ToList();
                var deckPos = state.DeckPos ?? 0;
                var deck = state.Deck ?? (def.Market != null ? def.Market.Deck : null) ?? new List<string>();
                if (deckPos < deck.Count)
                {
                    market.Add(deck[deckPos]);
                    deckPos++;
                }
                next.Supply = supply;
                next.Resources = resources;
                next.Points = points;
                next.Bonuses = bonuses;
                next.Market = market;
                next.DeckPos = deckPos;
                // Deck building: the card goes into the buyer's own discard, so their next
                // reshuffle deals it back to them. Nothing else about buying changes.
                if (chosen.Into == "discard")
                {
                    next.Discard = CloneZones(state.Discard);
                    next.Discard[mover].Add(cmd.Card);
                }
                else if (chosen.Into == "hand")
                {
                    next.Hand = CloneZones(state.Hand);
                    next.Hand[mover].Add(cmd.Card);
                }
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "bid")
            {
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Rule == "bid" && m.Amount == cmd.Amount);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                // Nothing is charged here: a bid is a promise, and only the winner keeps it.
                var next = state.Clone();
                next.HighBid = cmd.Amount;
                next.HighBidder = mover;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "pass")
            {
                if (!LegalMovesFor(def, state, mover).Any(m => m.Rule == "pass")) throw new EngineError("ILLEGAL_MOVE");
                // Passing is the one move that counts itself: when everyone declines in turn,
                // play is over.
                var next = state.Clone();
                next.PassStreak = (state.PassStreak ?? 0) + 1;
                return Advance(def, state, next, mover, true);
            }

            if (cmd.Type == "trade")
            {
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Rule == "trade" && m.With == cmd.With);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var resources = CloneCounts(state.Resources);
                if (chosen.Give != null)
                {
                    foreach (var g in chosen.Give)
                    {
                        resources[mover][g.Key] = resources[mover].GetOr(g.Key, 0) - g.Value;
                        resources[cmd.With][g.Key] = resources[cmd.With].GetOr(g.Key, 0) + g.Value;
                    }
                }
                if (chosen.Get != null)
                {
                    foreach (var g in chosen.Get)
                    {
                        resources[cmd.With][g.Key] = resources[cmd.With].GetOr(g.Key, 0) - g.Value;
                        resources[mover][g.Key] = resources[mover].GetOr(g.Key, 0) + g.Value;
                    }
                }
                next.Resources = resources;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "roll")
            {
                if (!LegalMovesFor(def, state, mover).Any(m => m.Rule == "roll")) throw new EngineError("ILLEGAL_MOVE");
                var rng = Rng.Next((uint)(state.Rng ?? def.RngSeed ?? 0));
                var die = (int)(rng % 6u) + 1;
                var next = state.Clone();
                next.Rng = rng;
                var rollRule = def.Moves.FirstOrDefault(m => m.Rule == "roll");
                if (rollRule != null && rollRule.PressLuck == false)
                {
                    // No bust and no banking: the value is a distance, and the turn stays
                    // with the roller because a `trackMove` still has to spend it.
                    next.Status = "playing";
                    next.Winner = null;
                    next.Pending = die;
                    return EvaluateWin(def, next, mover);
                }
                if (die == 1)
                {
                    next.Pending = 0; // bust: lose the turn's pending, pass
                    return Advance(def, state, next, mover, false);
                }
                // Otherwise the same player keeps the turn (press-your-luck): do not advance.
                next.Status = "playing";
                next.Winner = null;
                next.Pending = (state.Pending ?? 0) + die;
                return EvaluateWin(def, next, mover);
            }

            if (cmd.Type == "trackMove")
            {
                var chosen = LegalMovesFor(def, state, mover)
                    .FirstOrDefault(m => m.Rule == "trackMove" && m.Piece == cmd.Piece);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var pieces = state.Pieces.Clone();
                pieces[cmd.Piece] = chosen.To;
                if (chosen.Returns != null)
                {
                    foreach (var sent in chosen.Returns)
                    {
                        // Home is where the definition put it. A piece that started in
                        // reserve returns to reserve — losing your progress loses all of it.
                        string home = null;
                        if (def.Pieces != null)
                        {
                            foreach (var q in def.Pieces) if (q.Id == sent) { home = q.Node; break; }
                        }
                        pieces[sent] = home;
                    }
                }
                next.Pieces = pieces;
                next.Pending = 0;
                // Widening (contract matrix §6.13): nodeEffects already pays whoever occupies
                // a space — until now only a `place` could put them there. A ladder, a rent, a
                // reward for landing: the space carries it, and arriving is arriving.
                var arrived = def.NodeEffects.GetOrDefault(chosen.To, null);
                if (arrived != null) ApplyEffects(def, next, mover, arrived, cmd.Piece, null);
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "hold")
            {
                if (!LegalMovesFor(def, state, mover).Any(m => m.Rule == "hold")) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var points = state.Points != null ? state.Points.Clone() : new OrderedMap<int>();
                points[mover] = points.GetOr(mover, 0) + (state.Pending ?? 0);
                next.Points = points;
                next.Pending = 0;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "draw")
            {
                if (!LegalMovesFor(def, state, mover).Any(m => m.Rule == "draw")) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var deckZone = CloneZones(state.DeckZone);
                var discard = CloneZones(state.Discard);
                var hand = CloneZones(state.Hand);
                var seed = (uint)(state.Rng ?? def.RngSeed ?? 0);
                if (deckZone[mover].Count == 0)
                {
                    // Reshuffle the discard into the deck (seeded), then draw.
                    deckZone[mover] = Rng.Shuffle(discard[mover], ref seed);
                    discard[mover] = new List<string>();
                }
                hand[mover].Add(deckZone[mover][0]);
                deckZone[mover].RemoveAt(0);
                next.DeckZone = deckZone;
                next.Discard = discard;
                next.Hand = hand;
                next.Rng = seed;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "play")
            {
                var chosen = LegalMovesFor(def, state, mover).FirstOrDefault(m => m.Rule == "play" && m.Card == cmd.Card);
                if (chosen == null) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var hand = CloneZones(state.Hand);
                hand[mover].RemoveAt(hand[mover].IndexOf(cmd.Card));
                next.Hand = hand;
                var card = def.Cards.GetOrDefault(cmd.Card, null);
                var points = state.Points != null ? state.Points.Clone() : new OrderedMap<int>();
                points[mover] = points.GetOr(mover, 0) + (card != null ? card.Points : 0);
                next.Points = points;
                // The cost is charged first, so a card's own effects build on what is left.
                PayCost(next, mover, chosen.Cost);
                if (card != null && card.Effects != null) ApplyEffects(def, next, mover, card.Effects, null, null);
                // The card lands in the discard after its effects resolve, so an effect that
                // clears the discard (deckInsert) does not take the card that caused it.
                var discard = CloneZones(next.Discard);
                discard[mover].Add(cmd.Card);
                next.Discard = discard;
                // Variable order: a card's value is the initiative its player declared.
                if (def.Turn.OrderBy == "initiative" && card != null && card.Value.HasValue)
                {
                    var initiative = state.Initiative != null ? state.Initiative.Clone() : new OrderedMap<int>();
                    initiative[mover] = card.Value.Value;
                    next.Initiative = initiative;
                }
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "vote")
            {
                var legal = LegalMovesFor(def, state, cmd.Voter)
                    .Any(m => m.Rule == "vote" && m.Voter == cmd.Voter && m.To == cmd.Target);
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var votes = state.Votes.Clone();
                votes[cmd.Voter] = cmd.Target;
                var aliveCount = state.Alive.Values.Count(v => v);
                var next = state.Clone();
                next.Votes = votes;
                if (votes.Count < aliveCount) return next; // round not yet resolved
                var tally = new OrderedMap<int>();
                foreach (var target in votes.Values) tally[target] = tally.GetOr(target, 0) + 1;
                var maxVotes = tally.Values.Max();
                string eliminated = null;
                foreach (var entry in tally)
                {
                    if (entry.Value != maxVotes) continue;
                    if (eliminated == null || Cmp(entry.Key, eliminated) < 0) eliminated = entry.Key; // deterministic tie-break (B4)
                }
                var alive = state.Alive.Clone();
                alive[eliminated] = false;
                next.Alive = alive;
                next.Votes = new OrderedMap<string>();
                return EvaluateWin(def, next, cmd.Voter);
            }

            if (cmd.Type == "playSequence")
            {
                var legal = LegalMovesFor(def, state, mover).Any(m => m.Rule == "playSequence" && m.Index == cmd.Index);
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                var hand = CloneZones(state.Hand);
                var discard = CloneZones(state.Discard);
                var card = hand[mover][cmd.Index];
                hand[mover].RemoveAt(cmd.Index);
                var stackTop = state.StackTop ?? 0;
                var strikes = state.Strikes ?? 0;
                var cardDef = def.Cards.GetOrDefault(card, null);
                if ((cardDef != null && cardDef.Value.HasValue ? cardDef.Value.Value : 0) == stackTop + 1)
                {
                    stackTop += 1; // correct rank — the card joins the shared stack
                }
                else
                {
                    strikes += 1; // misplay — the card is burned
                    discard[mover].Add(card);
                }
                next.Hand = hand;
                next.Discard = discard;
                next.StackTop = stackTop;
                next.Strikes = strikes;
                return Advance(def, state, next, mover, false);
            }

            if (cmd.Type == "questVote")
            {
                var legal = LegalMovesFor(def, state, cmd.Voter)
                    .Any(m => m.Rule == "questVote" && m.Voter == cmd.Voter && m.To == cmd.Choice);
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var votes = state.Votes.Clone();
                votes[cmd.Voter] = cmd.Choice;
                var requiredVoters = state.ProposedTeam != null
                    ? state.ProposedTeam.Count
                    : state.Alive.Values.Count(v => v);
                var next = state.Clone();
                next.Votes = votes;
                if (votes.Count < requiredVoters) return next; // round not yet resolved
                var outcome = votes.Values.Contains("fail") ? "fail" : "succeed";
                var scoringTeam = def.QuestOutcomeTeams != null
                    ? (outcome == "fail" ? def.QuestOutcomeTeams.Fail : def.QuestOutcomeTeams.Succeed)
                    : outcome;
                var teamScore = state.TeamScore != null ? state.TeamScore.Clone() : new OrderedMap<int>();
                teamScore[scoringTeam] = teamScore.GetOr(scoringTeam, 0) + 1;
                next.TeamScore = teamScore;
                next.Votes = new OrderedMap<string>();
                next.Round = (state.Round ?? 0) + 1;
                if (def.QuestTeamSize.HasValue)
                {
                    // Leadership rotates every round regardless of quest outcome.
                    next.LeaderIndex = ((state.LeaderIndex ?? 0) + 1) % def.Turn.Order.Count;
                    next.RejectionStreak = 0;
                    next.Phase = "propose";
                    // Cleared, not set to a present-but-empty value: a key that survives in
                    // memory but vanishes in JSON makes the state stop matching its own
                    // serialization — the one thing a cross-implementation replay compares.
                    next.ProposedTeam = null;
                }
                return EvaluateWin(def, next, cmd.Voter);
            }

            if (cmd.Type == "propose")
            {
                var legal = LegalMovesFor(def, state, cmd.Leader)
                    .Any(m => m.Rule == "propose" && m.Voter == cmd.Leader && m.Team != null && SameTeam(m.Team, cmd.Team));
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var next = state.Clone();
                next.ProposedTeam = new List<string>(cmd.Team);
                next.Phase = "approve";
                next.Votes = new OrderedMap<string>();
                return next;
            }

            if (cmd.Type == "approve")
            {
                var legal = LegalMovesFor(def, state, cmd.Voter)
                    .Any(m => m.Rule == "approve" && m.Voter == cmd.Voter && m.To == cmd.Choice);
                if (!legal) throw new EngineError("ILLEGAL_MOVE");
                var votes = state.Votes.Clone();
                votes[cmd.Voter] = cmd.Choice;
                var aliveCount = state.Alive.Values.Count(v => v);
                var next = state.Clone();
                next.Votes = votes;
                if (votes.Count < aliveCount) return next; // not everyone has voted yet
                var approvals = votes.Values.Count(v => v == "approve");
                if (approvals * 2 > aliveCount)
                {
                    // Approved: move to the quest phase with the current proposal.
                    next.Votes = new OrderedMap<string>();
                    next.Phase = "quest";
                    return next;
                }
                // Rejected: leadership passes, rejection streak grows, back to proposing.
                next.Votes = new OrderedMap<string>();
                next.Phase = "propose";
                next.LeaderIndex = ((state.LeaderIndex ?? 0) + 1) % def.Turn.Order.Count;
                next.RejectionStreak = (state.RejectionStreak ?? 0) + 1;
                next.ProposedTeam = null; // see above: a phantom key breaks serialization parity
                return EvaluateWin(def, next, cmd.Voter);
            }

            throw new EngineError("UNKNOWN_COMMAND");
        }

        private static int RankOf(GameDefinition def, GameState state, string pieceId)
        {
            var kind = state.Kinds != null ? state.Kinds.GetOr(pieceId, null) : null;
            if (kind == null)
            {
                var p = (def.Pieces ?? new List<PieceDef>()).FirstOrDefault(x => x.Id == pieceId);
                kind = p != null ? p.Kind : null;
            }
            return def.Ranks.GetOrDefault(kind ?? "", 0);
        }

        /// Replay a command sequence from the initial state — the basis of Golden Replay.
        public static List<GameState> Replay(GameDefinition def, IList<Command> commands)
        {
            var snapshots = new List<GameState>();
            var state = CreateInitialState(def);
            foreach (var cmd in commands)
            {
                state = ApplyCommand(def, state, cmd);
                snapshots.Add(state);
            }
            return snapshots;
        }

        // -------------------------------------------------------------------- view

        /// Axis G — the state as one player may see it. Deterministic engine state is
        /// complete; visibility is a per-viewer projection, never a second source of truth.
        public static GameState View(GameDefinition def, GameState state, string viewer)
        {
            var anyHiddenPiece = (def.Pieces ?? new List<PieceDef>()).Any(p => p.Hidden);
            if (state.Hand == null && state.DeckZone == null && state.Roles == null &&
                def.KindVisibility == null && !anyHiddenPiece)
            {
                return state;
            }
            var seen = state.Clone();
            Func<List<string>, List<string>> hide = cards => cards.Select(c => "hidden").ToList();

            // "own": you see only your own hand. "others": you see every hand except your
            // own (Hanabi) — the exact inverse.
            var seesOwnHand = (def.HandVisibility ?? "own") == "own";
            if (state.Hand != null)
            {
                var hand = new OrderedMap<List<string>>();
                foreach (var entry in state.Hand)
                {
                    hand[entry.Key] = (entry.Key == viewer) == seesOwnHand
                        ? new List<string>(entry.Value)
                        : hide(entry.Value);
                }
                seen.Hand = hand;
            }
            if (state.DeckZone != null)
            {
                var deckZone = new OrderedMap<List<string>>();
                foreach (var entry in state.DeckZone) deckZone[entry.Key] = hide(entry.Value);
                seen.DeckZone = deckZone;
            }
            if (state.Roles != null)
            {
                var roles = new OrderedMap<string>();
                foreach (var entry in state.Roles) roles[entry.Key] = entry.Key == viewer ? entry.Value : "hidden";
                seen.Roles = roles;
            }
            // Secret ballot: individual questVote choices are redacted while the round runs;
            // only the aggregate is ever revealed, via teamScore. The `vote` rule is an open
            // ballot by design and stays public.
            var secretBallot = AnyMove(def, m => m.Rule == "questVote");
            if (secretBallot && state.Votes != null)
            {
                var votes = new OrderedMap<string>();
                foreach (var entry in state.Votes) votes[entry.Key] = entry.Key == viewer ? entry.Value : "hidden";
                seen.Votes = votes;
            }
            // Hidden kinds: the table sees where every piece stands and not what any of them is.
            var owner = Board.OwnerMap(def);
            if (def.KindVisibility != null && state.Kinds != null)
            {
                var kinds = new OrderedMap<string>();
                foreach (var entry in state.Kinds)
                {
                    kinds[entry.Key] = owner.GetOr(entry.Key, null) == viewer ? entry.Value : "hidden";
                }
                seen.Kinds = kinds;
            }
            // Hidden pieces: where they stand is the owner's information, not the table's.
            var hiddenIds = new HashSet<string>((def.Pieces ?? new List<PieceDef>())
                .Where(p => p.Hidden && p.Owner != viewer).Select(p => p.Id));
            if (hiddenIds.Count > 0)
            {
                var pieces = new OrderedMap<string>();
                foreach (var entry in state.Pieces) pieces[entry.Key] = hiddenIds.Contains(entry.Key) ? null : entry.Value;
                seen.Pieces = pieces;
            }
            return seen;
        }
    }
}
