// S1 verification — BoardLayout correctness (handover §4 S1 criteria ① and ②).
//
// ① Every node in every fixture definition gets a world position.
// ② No two nodes share the same position (within floating-point tolerance).
//
// ③ (adjacent nodes are visually close) is a screenshot criterion and is not
// automated here — run the editor scene instead.
//
// These tests require the contract checkout (same prerequisite as ConformanceTests).
// If fixtures are not found, the tests skip via Assert.Ignore rather than fail.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Livay.Runtime;
using Livay.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Livay.Runtime.Tests
{
    public class LayoutTests
    {
        // Minimum world-space distance that counts as "not the same point".
        const float kMinSeparation = 0.001f;

        static string Fixtures()
        {
            var found = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            if (found == null)
                Assert.Ignore("liv_ay_contract not checked out; set LIVAY_FIXTURES to run layout tests");
            return found;
        }

        static IEnumerable<GameDefinition> AllDefsWithBoard()
        {
            var fixturesDir = Fixtures();
            var manifest = ConformanceRunner.LoadManifest(fixturesDir);
            foreach (var entry in manifest.Fixtures)
            {
                var def = DefinitionLoader.Assert(
                    File.ReadAllText(Path.Combine(fixturesDir, entry.Definition)));
                if (def.Board != null) yield return def;
            }
        }

        [Test]
        public void AllNodesGetPosition()
        {
            foreach (var def in AllDefsWithBoard())
            {
                var state = Engine.CreateInitialState(def);
                var layout = BoardLayout.Compute(def, state);
                var board = Board.Build(def, state);
                foreach (var node in board.Nodes)
                    Assert.IsTrue(layout.ContainsKey(node),
                        $"{def.Id}: node '{node}' has no position");
            }
        }

        [Test]
        public void NoNodesOverlap()
        {
            foreach (var def in AllDefsWithBoard())
            {
                var state = Engine.CreateInitialState(def);
                var layout = BoardLayout.Compute(def, state);
                var entries = layout.ToList();
                for (int i = 0; i < entries.Count; i++)
                    for (int j = i + 1; j < entries.Count; j++)
                    {
                        float dist = Vector2.Distance(entries[i].Value, entries[j].Value);
                        Assert.Greater(dist, kMinSeparation,
                            $"{def.Id}: nodes '{entries[i].Key}' and '{entries[j].Key}' overlap at {entries[i].Value}");
                    }
            }
        }
    }
}
