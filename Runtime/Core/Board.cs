// Board abstraction (element axis A) — port of liv_ay_contract/engine/board.ts.
//
// Both topologies expose the same interface: adjacency for movement, coordinates
// for geometric primitives. squareGrid is a real topology rather than sugar over
// nodeGraph, because line-of-N needs coordinates a bare graph lacks.

using System.Collections.Generic;

namespace Livay.Runtime
{
    public class Board
    {
        public List<string> Nodes;
        private Dictionary<string, List<string>> _adjacency;
        private Dictionary<string, int[]> _coords;
        private System.Func<int, int, string> _nodeAt;

        public List<string> Adjacent(string node)
        {
            List<string> found;
            if (node != null && _adjacency.TryGetValue(node, out found)) return found;
            return EmptyNodes;
        }

        /// Grid coordinate [x, y], or null for coordinate-less topologies (nodeGraph).
        public int[] CoordOf(string node)
        {
            int[] found;
            if (node != null && _coords != null && _coords.TryGetValue(node, out found)) return found;
            return null;
        }

        /// Node at grid coordinate, or null if out of bounds / coordinate-less.
        public string NodeAt(int x, int y)
        {
            return _nodeAt == null ? null : _nodeAt(x, y);
        }

        private static readonly List<string> EmptyNodes = new List<string>();

        private static readonly int[][] Orthogonal =
        {
            new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 }
        };
        private static readonly int[][] King =
        {
            new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 },
            new[] { 1, 1 }, new[] { 1, -1 }, new[] { -1, 1 }, new[] { -1, -1 }
        };
        /// The six axial directions of a hex grid: [dq, dr].
        private static readonly int[][] Hex =
        {
            new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 },
            new[] { 1, -1 }, new[] { -1, 1 }
        };

        public static string CellId(int x, int y)
        {
            return "r" + y + "c" + x;
        }

        public static OrderedMap<string> OwnerMap(GameDefinition def)
        {
            var map = new OrderedMap<string>();
            if (def.Pieces != null) foreach (var p in def.Pieces) map[p.Id] = p.Owner;
            return map;
        }

        /// Player facing on a coordinate board (+1 = toward increasing y). Convention:
        /// turn.order[0] faces +1, everyone else -1, so owner-relative "forward" vectors
        /// are declared once instead of duplicated per player.
        public static int Facing(GameDefinition def, string player)
        {
            return def.Turn.Order.IndexOf(player) == 0 ? 1 : -1;
        }

        public static Board Build(GameDefinition def, GameState state)
        {
            var board = def.Board;
            if (board == null) throw new EngineError("NO_BOARD", "Build called on a game without a board");

            if (board.Type == "nodeGraph")
            {
                // Modular boards grow during play: a module's nodes and edges join the map.
                var nodes = new List<string>(board.Nodes ?? new List<string>());
                if (state != null && state.AddedNodes != null) nodes.AddRange(state.AddedNodes);
                var edges = new List<string[]>(board.Edges ?? new List<string[]>());
                if (state != null && state.AddedEdges != null) edges.AddRange(state.AddedEdges);

                var adj = new Dictionary<string, List<string>>();
                foreach (var n in nodes) if (!adj.ContainsKey(n)) adj[n] = new List<string>();
                foreach (var e in edges)
                {
                    List<string> a, b;
                    if (adj.TryGetValue(e[0], out a)) a.Add(e[1]);
                    if (adj.TryGetValue(e[1], out b)) b.Add(e[0]);
                }
                return new Board { Nodes = nodes, _adjacency = adj, _coords = null, _nodeAt = null };
            }

            if (board.Type == "hex")
            {
                // Axial coordinates (q, r): six neighbours, and `step` vectors are read in
                // the same space, so a hex direction slides the way a rook does.
                int width = board.Width, height = board.Height;
                var nodes = new List<string>();
                var coords = new Dictionary<string, int[]>();
                for (var r = 0; r < height; r++)
                {
                    for (var q = 0; q < width; q++)
                    {
                        var id = "q" + q + "r" + r;
                        nodes.Add(id);
                        coords[id] = new[] { q, r };
                    }
                }
                System.Func<int, int, string> nodeAt = (q, r) =>
                    q >= 0 && q < width && r >= 0 && r < height ? "q" + q + "r" + r : null;
                var adj = new Dictionary<string, List<string>>();
                foreach (var n in nodes)
                {
                    var c = coords[n];
                    var neighbours = new List<string>();
                    foreach (var d in Hex)
                    {
                        var to = nodeAt(c[0] + d[0], c[1] + d[1]);
                        if (to != null) neighbours.Add(to);
                    }
                    adj[n] = neighbours;
                }
                return new Board { Nodes = nodes, _adjacency = adj, _coords = coords, _nodeAt = nodeAt };
            }

            {
                int width = board.Width, height = board.Height;
                var nodes = new List<string>();
                var coords = new Dictionary<string, int[]>();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var id = CellId(x, y);
                        nodes.Add(id);
                        coords[id] = new[] { x, y };
                    }
                }
                var deltas = board.Adjacency == "king" ? King : Orthogonal;
                System.Func<int, int, string> nodeAt = (x, y) =>
                    x >= 0 && x < width && y >= 0 && y < height ? CellId(x, y) : null;
                var adj = new Dictionary<string, List<string>>();
                foreach (var n in nodes)
                {
                    var c = coords[n];
                    var neighbours = new List<string>();
                    foreach (var d in deltas)
                    {
                        var to = nodeAt(c[0] + d[0], c[1] + d[1]);
                        if (to != null) neighbours.Add(to);
                    }
                    adj[n] = neighbours;
                }
                return new Board { Nodes = nodes, _adjacency = adj, _coords = coords, _nodeAt = nodeAt };
            }
        }
    }
}
