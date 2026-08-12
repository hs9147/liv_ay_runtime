// Divergences from the TypeScript reference that the Golden Replay corpus does not
// happen to exercise.
//
// The suite is the acceptance gate, but it only proves the port agrees on the games
// somebody wrote a fixture for. Each case below was found by reading the two engines
// side by side, then confirmed by running the reference and watching the two disagree.
// The expected values here are what the reference actually produced, not what the port
// happened to do.

using System.Collections.Generic;
using Livay.Runtime;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Livay.Runtime.Tests
{
    public class PortParityTests
    {
        // ---------------------------------------------------------------- key order

        [Test]
        public void IntegerLikeKeysEnumerateBeforeTheRest()
        {
            // A JavaScript object hands back array-index keys first, ascending, and only
            // then the others in creation order. `state.pieces` is walked to build the
            // node→piece map, so this decides which piece a capture removes.
            var map = new OrderedMap<int>();
            foreach (var key in new[] { "b", "10", "a", "2", "0" }) map[key] = 1;
            Assert.That(new List<string>(map.Keys), Is.EqualTo(new List<string> { "0", "2", "10", "b", "a" }));
        }

        [TestCase("0", true)]
        [TestCase("2", true)]
        [TestCase("10", true)]
        [TestCase("4294967294", true)]   // the largest array index
        [TestCase("4294967295", false)]  // 2^32-1 is not one
        [TestCase("01", false)]          // not the canonical form of 1
        [TestCase("", false)]
        [TestCase("-1", false)]
        [TestCase("1.0", false)]
        [TestCase("1e2", false)]
        [TestCase(" 1", false)]
        public void ArrayIndexRecognitionMatchesEcmascript(string key, bool expected)
        {
            uint index;
            Assert.That(OrderedMap<int>.IsArrayIndex(key, out index), Is.EqualTo(expected), key);
        }

        [Test]
        public void AStackedNodeResolvesToTheSameOccupantAsTheReference()
        {
            // Pieces "10" and "2" share a node. The reference enumerates 2 then 10, so the
            // last writer — and therefore the capture target — is "10". Plain insertion
            // order would have answered "2".
            var def = DefinitionLoader.Assert(StackedDefinition);
            var state = Engine.CreateInitialState(def);
            state = Engine.ApplyCommand(def, state, new Command { Type = "place", To = "r0c0" });

            var moves = Engine.LegalMoves(def, state);
            Assert.That(moves, Has.Count.EqualTo(1));
            Assert.That(moves[0].Captures, Is.EqualTo("10"));
        }

        // ------------------------------------------------------------------ overlay

        [Test]
        public void CampaignCarryInKeepsKeysTheStateClassDoesNotModel()
        {
            // `initialState` is a bare object in the schema and the reference merges it
            // with an object spread, so anything it carries survives into the snapshot.
            var definition = JObject.Parse(StackedDefinition);
            definition["initialState"] = JObject.Parse("{\"turnIndex\":1,\"campaignScar\":\"burned-bridge\"}");
            var def = DefinitionLoader.Assert(definition.ToString());

            var state = LivayJson.ToJObject(Engine.CreateInitialState(def));
            Assert.That((int)state["turnIndex"], Is.EqualTo(1));
            Assert.That((string)state["campaignScar"], Is.EqualTo("burned-bridge"));
        }

        // ------------------------------------------------------------------ pattern

        [Test]
        public void PatternAnchorsAtTheAbsoluteEndAsJavaScriptDoes()
        {
            // .NET's `$` also matches before a trailing newline and no RegexOptions turns
            // that off, so an unrewritten pattern would accept what ajv rejects — the
            // "studio says no, runtime says yes" split B3 exists to prevent.
            var definition = JObject.Parse(StackedDefinition);
            definition["schemaVersion"] = "1.0.0\n";
            Assert.That(DefinitionLoader.Validate(definition.ToString()).Valid, Is.False);

            definition["schemaVersion"] = "1.0.0";
            Assert.That(DefinitionLoader.Validate(definition.ToString()).Valid, Is.True);
        }

        [Test]
        public void OnlyAnUnescapedDollarOutsideACharacterClassIsAnAnchor()
        {
            Assert.That(JsonSchemaValidator.EndAnchored(@"^1\.\d+$"), Is.EqualTo(@"^1\.\d+\z"));
            Assert.That(JsonSchemaValidator.EndAnchored(@"a\$b"), Is.EqualTo(@"a\$b"));
            Assert.That(JsonSchemaValidator.EndAnchored("[a$]"), Is.EqualTo("[a$]"));
        }

        // ------------------------------------------------------------------ visibility

        [Test]
        public void ViewHidesAHiddenPiecesSquareFromEveryoneButItsOwner()
        {
            // What the renderer is given must already be redacted. Drawing the raw state
            // puts a hidden runner's square on screen — readable by the other player, and
            // by anyone the screenshot reaches — while nothing about the game looks wrong.
            var dir = ConformanceRunner.FindFixtures(System.IO.Directory.GetCurrentDirectory());
            if (dir == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");

            var def = DefinitionLoader.Assert(
                System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "scotland-yard-hidden-mini", "definition.json")));
            var state = Engine.CreateInitialState(def);
            Assert.That(state.Pieces.GetOr("mrx", null), Is.Not.Null, "the fixture should place the hidden piece");

            Assert.That(Engine.View(def, state, "X").Pieces.GetOr("mrx", null),
                Is.EqualTo(state.Pieces.GetOr("mrx", null)), "its owner still sees it");
            Assert.That(Engine.View(def, state, "D").Pieces.GetOr("mrx", "sentinel"),
                Is.Null, "everyone else sees it nowhere");
        }

        // ------------------------------------------------------------------ resource game

        [Test]
        public void GainCommandTransfersOneTokenFromSupplyToPlayer()
        {
            var dir = ConformanceRunner.FindFixtures(System.IO.Directory.GetCurrentDirectory());
            if (dir == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");

            var def = DefinitionLoader.Assert(System.IO.File.ReadAllText(
                System.IO.Path.Combine(dir, "splendor-mini", "definition.json")));
            var state = Engine.CreateInitialState(def);

            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "r" });

            Assert.That(state.Resources.GetOr("A", null).GetOr("r", 0), Is.EqualTo(1));
            Assert.That(state.Supply.GetOr("r", 0), Is.EqualTo(3));
        }

        [Test]
        public void BuyCommandGrantsPointsAndPermanentBonus()
        {
            var dir = ConformanceRunner.FindFixtures(System.IO.Directory.GetCurrentDirectory());
            if (dir == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");

            var def = DefinitionLoader.Assert(System.IO.File.ReadAllText(
                System.IO.Path.Combine(dir, "splendor-mini", "definition.json")));
            var state = Engine.CreateInitialState(def);
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "r" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "g" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "buy", Card = "c3" });

            Assert.That(state.Points.GetOr("A", 0), Is.EqualTo(2));
            Assert.That(state.Bonuses.GetOr("A", null).GetOr("r", 0), Is.EqualTo(1));
        }

        [Test]
        public void BuyCommandRefillsMarketFromDeck()
        {
            var dir = ConformanceRunner.FindFixtures(System.IO.Directory.GetCurrentDirectory());
            if (dir == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");

            var def = DefinitionLoader.Assert(System.IO.File.ReadAllText(
                System.IO.Path.Combine(dir, "splendor-mini", "definition.json")));
            var state = Engine.CreateInitialState(def);
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "r" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "g" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "buy", Card = "c3" });

            Assert.That(state.Market, Contains.Item("c1"));
        }

        [Test]
        public void PrestigeThresholdEndsGame()
        {
            var dir = ConformanceRunner.FindFixtures(System.IO.Directory.GetCurrentDirectory());
            if (dir == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");

            var def = DefinitionLoader.Assert(System.IO.File.ReadAllText(
                System.IO.Path.Combine(dir, "splendor-mini", "definition.json")));
            var state = Engine.CreateInitialState(def);
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "r" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "gain", Resource = "g" });
            state = Engine.ApplyCommand(def, state, new Command { Type = "buy", Card = "c3" });

            Assert.That(state.Status, Is.EqualTo("ended"));
            Assert.That(state.Winner, Is.EqualTo("A"));
        }

        // A two-square board where A stacks a second piece onto r0c0 and B can take it.
        private const string StackedDefinition = @"{
          ""schemaVersion"": ""1.0.0"",
          ""id"": ""digit-ids"",
          ""metadata"": { ""name"": { ""ko"": ""숫자 아이디"" } },
          ""board"": { ""type"": ""squareGrid"", ""width"": 2, ""height"": 2 },
          ""players"": [""A"", ""B""],
          ""turn"": { ""order"": [""A"", ""B""], ""mode"": ""sequential"" },
          ""pieces"": [
            { ""id"": ""10"", ""owner"": ""A"", ""node"": ""r0c0"" },
            { ""id"": ""2"",  ""owner"": ""A"" },
            { ""id"": ""b1"", ""owner"": ""B"", ""node"": ""r1c0"" }
          ],
          ""moves"": [
            { ""id"": ""p"", ""rule"": ""place"", ""stack"": true },
            { ""id"": ""s"", ""rule"": ""step"",
              ""params"": { ""vectors"": [[0,-1]], ""target"": ""move-or-capture"", ""capture"": ""replace"" } }
          ],
          ""winConditions"": [
            { ""primitive"": ""elimination"", ""subject"": ""active"", ""outcome"": ""subjectWins"" }
          ]
        }";
    }
}
