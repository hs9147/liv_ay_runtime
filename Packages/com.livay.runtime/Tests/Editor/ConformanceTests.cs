// The runtime's completion criterion, as a test (U3).
//
// These assertions are deliberately hostile to a vacuous pass: a suite that found no
// fixtures, or found them and ran nothing, fails rather than reports success. The
// fixtures come from the contract checkout — never a copy inside this repository,
// because a vendored corpus is how two implementations start agreeing with
// themselves instead of with each other.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Livay.Runtime;
using NUnit.Framework;

namespace Livay.Runtime.Tests
{
    public class ConformanceTests
    {
        private static string Fixtures()
        {
            var found = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            if (found == null)
            {
                Assert.Ignore("liv_ay_contract is not checked out beside this project; set LIVAY_FIXTURES to run the suite");
            }
            return found;
        }

        [Test]
        public void GoldenReplaySuiteRunsWithoutDrift()
        {
            var result = ConformanceRunner.Run(Fixtures());
            Assert.That(result.Drift.Select(d => d.ToString()), Is.Empty);
            // A suite that ran nothing is not a passing suite.
            Assert.That(result.Replays, Is.GreaterThan(0), "no replays were executed");
            Assert.That(result.Commands, Is.GreaterThan(0), "no commands were applied");
        }

        [Test]
        public void HarnessImplementsTheRecordedProtocol()
        {
            var manifest = ConformanceRunner.LoadManifest(Fixtures());
            Assert.That(manifest.ProtocolVersion, Is.EqualTo(ConformanceRunner.ProtocolVersion));
            Assert.That(manifest.Fixtures, Is.Not.Empty);
        }

        [Test]
        public void EveryShippedDefinitionResolvesItsReferences()
        {
            var dir = Fixtures();
            var faults = new List<string>();
            var checkedDefs = 0;
            foreach (var entry in ConformanceRunner.LoadManifest(dir).Fixtures)
            {
                var def = DefinitionLoader.Load(File.ReadAllText(Path.Combine(dir, entry.Definition)));
                checkedDefs++;
                faults.AddRange(DefinitionLoader.CheckReferences(def).Select(i => entry.Id + " " + i));
            }
            Assert.That(faults, Is.Empty);
            Assert.That(checkedDefs, Is.GreaterThan(0));
        }

        [Test]
        public void TheComparisonRuleTreatsAPresentNullAsDifferentFromAnAbsentKey()
        {
            // The rule that caught the reference's own `proposedTeam = undefined` bug. If
            // this ever loosens, the suite stops being able to see that class of fault.
            var withKey = Newtonsoft.Json.Linq.JObject.Parse("{\"a\":1,\"b\":null}");
            var withoutKey = Newtonsoft.Json.Linq.JObject.Parse("{\"a\":1}");
            Assert.That(ConformanceRunner.StructurallyEqual(withKey, withoutKey), Is.False);
            // Key order is not content; array order is.
            Assert.That(ConformanceRunner.StructurallyEqual(
                Newtonsoft.Json.Linq.JObject.Parse("{\"a\":1,\"b\":2}"),
                Newtonsoft.Json.Linq.JObject.Parse("{\"b\":2,\"a\":1}")), Is.True);
            Assert.That(ConformanceRunner.StructurallyEqual(
                Newtonsoft.Json.Linq.JArray.Parse("[1,2]"),
                Newtonsoft.Json.Linq.JArray.Parse("[2,1]")), Is.False);
        }

        [Test]
        public void TheSeededGeneratorMatchesTheReferenceStream()
        {
            // mulberry32 from seed 42, as the TypeScript reference emits it. Wrong 32-bit
            // wrapping produces plausible-looking numbers, so the stream is pinned here
            // rather than left for a fixture to notice indirectly.
            uint s = 42;
            var stream = new List<uint>();
            for (var i = 0; i < 5; i++)
            {
                s = Rng.Next(s);
                stream.Add(s);
            }
            Assert.That(stream, Is.EqualTo(new List<uint> { 2581720956, 1063514341, 882327927, 668280921, 1226019649 }));
        }
    }
}
