// Mechanics primitive library — port of liv_ay_contract/engine/primitives.ts.
//
// Win conditions are expressed as combinations of these general primitives, never
// as named per-game rules (B2). Extending this library is runtime work and is
// declared as such; the extension is always a general primitive, never a game.

using System.Collections.Generic;

namespace Livay.Runtime
{
    public static class Primitives
    {
        /// True when `player` has no legal action. Powers stalemate/trap victory.
        public static bool NoLegalMoves(GameDefinition def, GameState state, string player)
        {
            return Engine.LegalMovesFor(def, state, player).Count == 0;
        }

        private static readonly int[][] LineDirections =
        {
            new[] { 1, 0 }, new[] { 0, 1 }, new[] { 1, 1 }, new[] { 1, -1 }
        };

        /// True when `player` has n pieces in an unbroken straight line on a coordinate
        /// board. Vacuously false on a coordinate-less topology.
        public static bool LineOfN(GameDefinition def, GameState state, string player, int n)
        {
            if (n <= 0 || def.Board == null) return false;
            var board = Board.Build(def, state);
            var owner = Board.OwnerMap(def);
            var own = new HashSet<string>();
            foreach (var entry in state.Pieces)
            {
                if (entry.Value == null || owner.GetOr(entry.Key, null) != player) continue;
                var c = board.CoordOf(entry.Value);
                if (c != null) own.Add(Key(c[0], c[1]));
            }
            if (own.Count < n) return false;
            foreach (var cell in own)
            {
                var parts = cell.Split(',');
                int x = int.Parse(parts[0]), y = int.Parse(parts[1]);
                foreach (var d in LineDirections)
                {
                    var count = 1;
                    int nx = x + d[0], ny = y + d[1];
                    while (own.Contains(Key(nx, ny)))
                    {
                        count++;
                        if (count >= n) return true;
                        nx += d[0];
                        ny += d[1];
                    }
                }
            }
            return false;
        }

        private static string Key(int x, int y) { return x + "," + y; }

        /// True when every player whose role's team differs from `team` is dead.
        public static bool TeamElimination(GameDefinition def, GameState state, string team)
        {
            if (def.RoleTeams == null || state.Roles == null || state.Alive == null) return false;
            foreach (var entry in state.Roles)
            {
                if (def.RoleTeams.GetOr(entry.Value, null) == team) continue;
                if (state.Alive.GetOr(entry.Key, false)) return false;
            }
            return true;
        }

        /// True when `team`'s living headcount is at least every other team's, and at
        /// least one member is alive — the hidden minority wins once it cannot be outvoted.
        public static bool TeamParity(GameDefinition def, GameState state, string team)
        {
            if (def.RoleTeams == null || state.Roles == null || state.Alive == null) return false;
            var own = 0;
            var otherCounts = new OrderedMap<int>();
            foreach (var entry in state.Roles)
            {
                if (!state.Alive.GetOr(entry.Key, false)) continue;
                var t = def.RoleTeams.GetOr(entry.Value, null);
                if (t == team) own++;
                else otherCounts[t ?? ""] = otherCounts.GetOr(t ?? "", 0) + 1;
            }
            if (own == 0) return false;
            foreach (var n in otherCounts.Values) if (own < n) return false;
            return true;
        }

        /// True when every piece not owned by `player` is off-board.
        public static bool Elimination(GameDefinition def, GameState state, string player)
        {
            if (def.Pieces == null) return true;
            foreach (var p in def.Pieces)
            {
                if (p.Owner == player) continue;
                if (state.Pieces.GetOr(p.Id, null) != null) return false;
            }
            return true;
        }

        /// True when any enemy PSEUDO-move would capture `player`'s royal — the royal is
        /// in check. Pseudo-moves, not legal ones, or attack detection would recurse.
        public static bool IsThreatened(GameDefinition def, GameState state, string player)
        {
            if (def.Royal == null) return false;
            var royalIds = new HashSet<string>();
            if (def.Pieces != null)
            {
                foreach (var p in def.Pieces)
                {
                    if (p.Owner != player) continue;
                    var kind = state.Kinds != null ? state.Kinds.GetOr(p.Id, p.Kind) : p.Kind;
                    if (kind == def.Royal.Kind) royalIds.Add(p.Id);
                }
            }
            if (royalIds.Count == 0) return false;
            foreach (var enemy in def.Turn.Order)
            {
                if (enemy == player) continue;
                foreach (var m in Engine.PseudoMovesFor(def, state, enemy))
                {
                    if (m.Captures != null && royalIds.Contains(m.Captures)) return true;
                }
            }
            return false;
        }

        /// True when `player` has a piece on the far rank relative to their facing.
        public static bool RaceToGoal(GameDefinition def, GameState state, string player,
                                      List<string> goalNodes = null)
        {
            // Widening (contract matrix §6.13): the goal named as a node set. A nodeGraph
            // has no coordinates, so a track's finish cannot be a far rank — but the
            // question is the same one, asked of a different topology.
            if (goalNodes != null && goalNodes.Count > 0)
            {
                var goal = new HashSet<string>(goalNodes);
                var ownerByPiece = Board.OwnerMap(def);
                foreach (var entry in state.Pieces)
                {
                    if (entry.Value == null || ownerByPiece.GetOr(entry.Key, null) != player) continue;
                    if (goal.Contains(entry.Value)) return true;
                }
                return false;
            }
            if (def.Board == null || def.Board.Type != "squareGrid") return false;
            var goalY = Board.Facing(def, player) > 0 ? def.Board.Height - 1 : 0;
            var board = Board.Build(def, state);
            var owner = Board.OwnerMap(def);
            foreach (var entry in state.Pieces)
            {
                if (entry.Value == null || owner.GetOr(entry.Key, null) != player) continue;
                var c = board.CoordOf(entry.Value);
                if (c != null && c[1] == goalY) return true;
            }
            return false;
        }

        /// How many pairs of `player`'s pieces sit on adjacent nodes, each counted once.
        /// Unlike the others this returns a count: what a tile is worth depends on what
        /// it touches, so the objective pays per pair.
        public static int AdjacentPairs(GameDefinition def, GameState state, string player)
        {
            if (def.Board == null) return 0;
            var board = Board.Build(def, state);
            var owner = Board.OwnerMap(def);
            var mine = new HashSet<string>();
            foreach (var entry in state.Pieces)
            {
                if (entry.Value != null && owner.GetOr(entry.Key, null) == player) mine.Add(entry.Value);
            }
            var pairs = 0;
            foreach (var node in mine)
            {
                foreach (var other in board.Adjacent(node))
                {
                    // Ordinal, matching the reference's `other > node` on UTF-16 units.
                    if (mine.Contains(other) && string.CompareOrdinal(other, node) > 0) pairs++;
                }
            }
            return pairs;
        }
    }
}
