// Layer 1 — the server's envelope, and the gate it goes through.
//
// The envelope is built here in the shape the backend returns
// (app/domains/studio/routes/boardgame_packages.py). What is actually being
// checked is that a definition arriving over the wire ends up identical to the
// same definition read off disk, and that the Loader still gets to refuse one.

using System.IO;
using Newtonsoft.Json.Linq;
using Livay.Runtime;
using Livay.Runtime.Package;
using NUnit.Framework;

namespace Livay.Runtime.Tests
{
    public class PackageTests
    {
        private static string Fixtures()
        {
            var found = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            if (found == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");
            return found;
        }

        /// The backend's response shape.
        private static string Envelope(string definitionJson, int version = 3)
        {
            var body = new JObject
            {
                ["game_id"] = "bg_test",
                ["version"] = version,
                ["name"] = "test",
                ["contract_version"] = "1.1.0",
                ["definition"] = JToken.Parse(definitionJson),
            };
            return body.ToString();
        }

        [Test]
        public void EveryFixtureSurvivesTheRoundTripThroughAPackage()
        {
            var dir = Fixtures();
            var checked_ = 0;

            foreach (var entry in ConformanceRunner.LoadManifest(dir).Fixtures)
            {
                var json = File.ReadAllText(Path.Combine(dir, entry.Definition));
                var package = GamePackage.Parse(Envelope(json));
                Assert.That(package.Version, Is.EqualTo(3), entry.Id);

                // Same definition, whichever way it arrived. Serialising both sides through
                // the runtime's own writer is what makes "same" mean same to the ENGINE
                // rather than same bytes on disk.
                var overTheWire = LivayJson.Write(package.Load());
                var offDisk = LivayJson.Write(DefinitionLoader.Assert(json));
                Assert.That(overTheWire, Is.EqualTo(offDisk), entry.Id);
                checked_++;
            }

            Assert.That(checked_, Is.GreaterThanOrEqualTo(50), "fixtures look short — check the contract checkout");
        }

        [Test]
        public void ADefinitionThisBuildRefusesIsStillRefusedWhenItArrivesInAPackage()
        {
            // The server validated against ITS vendored schema. That is not a reason to
            // skip the Loader here, and this is the negative control proving it runs.
            var package = GamePackage.Parse(Envelope("{\"id\":\"broken\",\"players\":\"not-an-array\"}"));
            Assert.Throws<EngineError>(() => package.Load());
        }

        [Test]
        public void ADraftIsNotAPackage()
        {
            // No version means nobody froze it — the definition could change under a game
            // already in progress.
            var json = File.ReadAllText(Path.Combine(Fixtures(), "tic-tac-toe", "definition.json"));
            var e = Assert.Throws<EngineError>(() => GamePackage.Parse(Envelope(json, version: 0)));
            Assert.That(e.Code, Is.EqualTo("INVALID_PACKAGE"));
        }

        [Test]
        public void AnEmptyBodyIsRefusedRatherThanLoadedAsAnEmptyGame()
        {
            var e = Assert.Throws<EngineError>(() => GamePackage.Parse("{\"game_id\":\"bg_test\",\"version\":1}"));
            Assert.That(e.Code, Is.EqualTo("INVALID_PACKAGE"));
        }

        [Test]
        public void VersionZeroAsksForLatestAndAnythingElsePinsIt()
        {
            Assert.That(GamePackage.Endpoint("https://h", "bg_1", 0),
                        Is.EqualTo("https://h/api/v1/boardgames/bg_1"));
            Assert.That(GamePackage.Endpoint("https://h/", "bg_1", 4),
                        Is.EqualTo("https://h/api/v1/boardgames/bg_1/versions/4"));
        }
    }
}
