// S1 — Layout module: BoardDef → per-node world position.
//
// squareGrid/hex: Board.CoordOf() already provides integer coordinates; this
// layer only scales them to world space.
//
// nodeGraph: CoordOf() returns null, so positions are derived from the graph
// topology via BFS ring placement. The algorithm is deterministic — same
// definition always produces the same layout across clients, which is required
// for replay video reproduction.
//
// squareGrid origin note: r0c0 maps to (0,0), with row index == y-axis value
// (row 0 at the bottom), matching the studio editor's visual convention.

using System.Collections.Generic;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public static class BoardLayout
    {
        // Returns a world position (x, y) for every node in the board.
        // Pass the initial state (or any in-game state) so that modular boards
        // with addedNodes/addedEdges are covered. Null state = definition-only nodes.
        public static Dictionary<string, Vector2> Compute(
            GameDefinition def, GameState state = null, float cellSize = 1f)
        {
            if (def.Board == null) return new Dictionary<string, Vector2>();

            var board = Board.Build(def, state);
            var result = new Dictionary<string, Vector2>(board.Nodes.Count);

            switch (def.Board.Type)
            {
                case "hex":
                    foreach (var node in board.Nodes)
                    {
                        var c = board.CoordOf(node);
                        result[node] = HexToWorld(c[0], c[1], cellSize);
                    }
                    break;

                case "nodeGraph":
                    PlaceGraph(board, result, cellSize);
                    break;

                default: // squareGrid
                    foreach (var node in board.Nodes)
                    {
                        var c = board.CoordOf(node);
                        // c[0]=col=x, c[1]=row=y; row 0 is at the bottom (y=0).
                        result[node] = new Vector2(c[0] * cellSize, c[1] * cellSize);
                    }
                    break;
            }

            return result;
        }

        // Pointy-top axial hex to Unity world position.
        // Axial (q, r): q is column, r is row (same direction as squareGrid r).
        static Vector2 HexToWorld(int q, int r, float size)
        {
            float x = size * (Mathf.Sqrt(3f) * q + Mathf.Sqrt(3f) * 0.5f * r);
            float y = size * 1.5f * r;
            return new Vector2(x, y);
        }

        // BFS ring layout for nodeGraph.
        //
        // Starting from the first node (deterministic via board.Nodes insertion
        // order), BFS assigns each node to a level. Level 0 is placed at the
        // component's origin; each subsequent level is placed evenly on a circle
        // of radius level * RingSpacing * cellSize. Disconnected components are
        // placed side-by-side along the x-axis.
        //
        // No-overlap guarantee: nodes in the same ring have distinct angles and
        // the same radius; nodes in different rings have different radii (radius
        // is level * R, and levels are distinct positive integers), so no two
        // nodes in the same component can coincide. Components are offset by
        // enough space to clear the previous component's outermost ring.
        static void PlaceGraph(Board board, Dictionary<string, Vector2> result, float cellSize)
        {
            const float RingSpacing = 2.5f;

            var visited = new HashSet<string>();
            var originX = 0f;

            foreach (var startNode in board.Nodes)
            {
                if (visited.Contains(startNode)) continue;

                // BFS — builds byLevel[lv] = ordered list of nodes at that BFS depth.
                var nodeLevel = new Dictionary<string, int>();
                var byLevel = new List<List<string>>();
                var queue = new Queue<string>();

                nodeLevel[startNode] = 0;
                byLevel.Add(new List<string> { startNode });
                visited.Add(startNode);
                queue.Enqueue(startNode);

                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    int nextLv = nodeLevel[cur] + 1;
                    foreach (var adj in board.Adjacent(cur))
                    {
                        if (visited.Contains(adj)) continue;
                        visited.Add(adj);
                        nodeLevel[adj] = nextLv;
                        queue.Enqueue(adj);
                        while (byLevel.Count <= nextLv)
                            byLevel.Add(new List<string>());
                        byLevel[nextLv].Add(adj);
                    }
                }

                // Place nodes for this component.
                var origin = new Vector2(originX, 0f);
                float maxRadius = (byLevel.Count - 1) * RingSpacing * cellSize;

                for (int lv = 0; lv < byLevel.Count; lv++)
                {
                    var nodes = byLevel[lv];
                    if (lv == 0)
                    {
                        result[nodes[0]] = origin;
                        continue;
                    }
                    float radius = lv * RingSpacing * cellSize;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        // Start at the top (-π/2) and go clockwise for a natural
                        // reading order when the graph is shallow.
                        float angle = 2f * Mathf.PI * i / nodes.Count - Mathf.PI * 0.5f;
                        result[nodes[i]] = origin + new Vector2(
                            radius * Mathf.Cos(angle),
                            radius * Mathf.Sin(angle));
                    }
                }

                // Advance x so the next component starts clear of this one's outermost ring.
                originX += maxRadius * 2f + RingSpacing * cellSize * 2f;
            }
        }
    }
}
