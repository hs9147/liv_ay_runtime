// Divergences from the TypeScript reference that the Golden Replay corpus does not
// happen to exercise.
//
// The suite is the acceptance gate, but it only proves the port agrees on the games
// somebody wrote a fixture for. Each case below was found by reading the two engines
// side by side, then confirmed by running the reference and watching the two disagree.
// The expected values here are what the reference actually produced, not what the port
// happened to do.

using System.Collections.Generic;
using System.Linq;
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
        // ------------------------------------------------------------------ trackMove

        // The Golden Replay corpus walks a track but never OVERSHOOTS one: seed 42 happens
        // to land a1 exactly on n10. The clamp is therefore unexercised by the suite, and
        // it is the branch a race deadlocks on if the port gets it wrong.

        [Test]
        public void AWalkPastTheEndStopsOnTheEnd()
        {
            var def = DefinitionLoader.Assert(RaceDefinition);
            var state = Engine.CreateInitialState(def);
            state.Pieces["a1"] = "n8";
            state.Pending = 4; // n8 + 4 would be n12, and there is no n12

            var moves = Engine.LegalMovesFor(def, state, "A");
            Assert.That(moves.Count, Is.EqualTo(1));
            Assert.That(moves[0].To, Is.EqualTo("n10"));
        }

        [Test]
        public void ALoopWrapsPastTheLastSpaceAndACompleteLapIsStillAWalk()
        {
            var def = DefinitionLoader.Assert(LoopDefinition);
            var state = Engine.CreateInitialState(def);

            state.Pieces["a1"] = "s4";
            state.Pending = 3; // wraps: s4 -> s5 -> s0 -> s1
            Assert.That(Engine.LegalMovesFor(def, state, "A")[0].To, Is.EqualTo("s1"));

            state.Pieces["a1"] = "s5";
            state.Pending = 6; // a full lap on a six-space loop — a real move, not a no-op
            Assert.That(Engine.LegalMovesFor(def, state, "A")[0].To, Is.EqualTo("s5"));
        }

        [Test]
        public void ARaceRollIsNotOfferedAgainWhileADistanceIsStanding()
        {
            // Pig rolls on top of a standing pending; that IS press-your-luck. A distance
            // waiting to be spent is the opposite — a second roll would discard it.
            var def = DefinitionLoader.Assert(RaceDefinition);
            var state = Engine.CreateInitialState(def);
            Assert.That(Engine.LegalMovesFor(def, state, "A")[0].Rule, Is.EqualTo("roll"));

            state.Pending = 3;
            var moves = Engine.LegalMovesFor(def, state, "A");
            Assert.That(moves.Any(m => m.Rule == "roll"), Is.False);
            Assert.That(moves.All(m => m.Rule == "trackMove"));
        }

        [Test]
        public void ATrackOrAGoalNamingAMissingNodeIsRejected()
        {
            // Both failures are symptomless at run time: the pawn stands nowhere, or the
            // race simply never ends.
            // Both engines fold the reference pass into their assert (the reference's
            // validateDefinition runs checkReferences too) and both also export the pass
            // on its own, which is what the studio lints with. No divergence here.
            var broken = JObject.Parse(RaceDefinition);
            broken["track"]["order"][3] = "ghost";
            Assert.That(() => DefinitionLoader.Assert(broken.ToString()),
                Throws.TypeOf<EngineError>().With.Message.Contains("track.order[3]"));

            broken = JObject.Parse(RaceDefinition);
            broken["winConditions"][0]["params"]["nodes"][0] = "n99";
            Assert.That(() => DefinitionLoader.Assert(broken.ToString()),
                Throws.TypeOf<EngineError>().With.Message.Contains("winConditions[0].params.nodes[0]"));
        }

        [Test]
        public void ARuleThatWalksATrackNeedsOne()
        {
            // The importer produced exactly this once trackMove entered its vocabulary:
            // roll offered, distance banked, no walk to spend it on.
            var trackless = JObject.Parse(RaceDefinition);
            trackless.Remove("track");
            Assert.That(() => DefinitionLoader.Assert(trackless.ToString()),
                Throws.TypeOf<EngineError>().With.Message.Contains("declares no track"));
        }

        [Test]
        public void ARaceNeedsAGoalThePrimitiveCanRead()
        {
            // What the deployed importer actually produced on its first run: params {n: 9}
            // on a nodeGraph. `n` means nothing to raceToGoal, so it falls back to a
            // squareGrid far rank, returns false forever, and the race never ends.
            var broken = JObject.Parse(RaceDefinition);
            broken["winConditions"][0]["params"] = JObject.Parse("{\"n\": 9}");
            Assert.That(() => DefinitionLoader.Assert(broken.ToString()),
                Throws.TypeOf<EngineError>().With.Message.Contains("no far rank"));
        }

        // hitReturn: the golden replay sends one pawn home, but every piece in the corpus
        // has a starting node, so the reserve branch is never walked there — and neither is
        // the "leave our own alone" branch.

        [Test]
        public void APawnThatStartedInReserveGoesBackToReserve()
        {
            var def = DefinitionLoader.Assert(LudoDefinition.Replace(
                "{ \"id\": \"b1\", \"owner\": \"B\", \"node\": \"s4\" }",
                "{ \"id\": \"b1\", \"owner\": \"B\" }"));
            var state = Engine.CreateInitialState(def);
            state.Pieces["a1"] = "s3";
            state.Pieces["b1"] = "s6";
            state.Pending = 3;

            var after = Engine.ApplyCommand(def, state, new Command { Type = "trackMove", Piece = "a1" });
            Assert.That(after.Pieces.GetOr("a1", "?"), Is.EqualTo("s6"));
            Assert.That(after.Pieces.GetOr("b1", "?"), Is.Null, "losing your progress loses all of it");
        }

        [Test]
        public void OurOwnPawnsShareASpaceInsteadOfGoingHome()
        {
            var def = DefinitionLoader.Assert(LudoDefinition.Replace(
                "{ \"id\": \"b1\", \"owner\": \"B\", \"node\": \"s4\" }",
                "{ \"id\": \"a2\", \"owner\": \"A\", \"node\": \"s2\" }, { \"id\": \"b1\", \"owner\": \"B\", \"node\": \"s0\" }"));
            var state = Engine.CreateInitialState(def);
            state.Pieces["a1"] = "s3";
            state.Pieces["a2"] = "s4";
            state.Pending = 1;

            var walk = Engine.LegalMovesFor(def, state, "A").First(m => m.Piece == "a1");
            Assert.That(walk.To, Is.EqualTo("s4"));
            Assert.That(walk.Returns, Is.Null);
        }

        [Test]
        public void TheFlagIsRefusedOnARuleThatNeverLands()
        {
            var broken = JObject.Parse(LudoDefinition);
            broken["moves"][0]["hitReturn"] = true;   // roll never lands on anything
            Assert.That(() => DefinitionLoader.Assert(broken.ToString()),
                Throws.TypeOf<EngineError>().With.Message.Contains("only trackMove reads this flag"));
        }

        private const string LudoDefinition = @"{
          ""schemaVersion"": ""1.0.0"",
          ""id"": ""parity-ludo"",
          ""metadata"": { ""name"": { ""ko"": ""파리티 루도"" } },
          ""board"": {
            ""type"": ""nodeGraph"",
            ""nodes"": [""s0"",""s1"",""s2"",""s3"",""s4"",""s5"",""s6"",""s7""],
            ""edges"": [[""s0"",""s1""],[""s1"",""s2""],[""s2"",""s3""],[""s3"",""s4""],
                        [""s4"",""s5""],[""s5"",""s6""],[""s6"",""s7""],[""s7"",""s0""]]
          },
          ""players"": [""A"", ""B""],
          ""turn"": { ""order"": [""A"", ""B""], ""mode"": ""sequential"" },
          ""pieces"": [{ ""id"": ""a1"", ""owner"": ""A"", ""node"": ""s0"" }, { ""id"": ""b1"", ""owner"": ""B"", ""node"": ""s4"" }],
          ""track"": { ""order"": [""s0"",""s1"",""s2"",""s3"",""s4"",""s5"",""s6"",""s7""], ""loop"": true },
          ""rngSeed"": 3,
          ""moves"": [
            { ""id"": ""roll"", ""rule"": ""roll"", ""pressLuck"": false },
            { ""id"": ""walk"", ""rule"": ""trackMove"", ""hitReturn"": true }
          ],
          ""winConditions"": [
            { ""primitive"": ""raceToGoal"", ""subject"": ""lastMoved"", ""outcome"": ""subjectWins"",
              ""params"": { ""nodes"": [""s7""] } }
          ]
        }";

        private const string RaceDefinition = @"{
          ""schemaVersion"": ""1.0.0"",
          ""id"": ""parity-race"",
          ""metadata"": { ""name"": { ""ko"": ""파리티 경주"" } },
          ""board"": {
            ""type"": ""nodeGraph"",
            ""nodes"": [""n0"",""n1"",""n2"",""n3"",""n4"",""n5"",""n6"",""n7"",""n8"",""n9"",""n10""],
            ""edges"": [[""n0"",""n1""],[""n1"",""n2""],[""n2"",""n3""],[""n3"",""n4""],[""n4"",""n5""],
                        [""n5"",""n6""],[""n6"",""n7""],[""n7"",""n8""],[""n8"",""n9""],[""n9"",""n10""]]
          },
          ""players"": [""A"", ""B""],
          ""turn"": { ""order"": [""A"", ""B""], ""mode"": ""sequential"" },
          ""pieces"": [{ ""id"": ""a1"", ""owner"": ""A"", ""node"": ""n0"" }],
          ""track"": { ""order"": [""n0"",""n1"",""n2"",""n3"",""n4"",""n5"",""n6"",""n7"",""n8"",""n9"",""n10""] },
          ""rngSeed"": 42,
          ""moves"": [
            { ""id"": ""roll"", ""rule"": ""roll"", ""pressLuck"": false },
            { ""id"": ""walk"", ""rule"": ""trackMove"" }
          ],
          ""winConditions"": [
            { ""primitive"": ""raceToGoal"", ""subject"": ""lastMoved"", ""outcome"": ""subjectWins"",
              ""params"": { ""nodes"": [""n10""] } }
          ]
        }";

        private const string LoopDefinition = @"{
          ""schemaVersion"": ""1.0.0"",
          ""id"": ""parity-loop"",
          ""metadata"": { ""name"": { ""ko"": ""파리티 순환"" } },
          ""board"": {
            ""type"": ""nodeGraph"",
            ""nodes"": [""s0"",""s1"",""s2"",""s3"",""s4"",""s5""],
            ""edges"": [[""s0"",""s1""],[""s1"",""s2""],[""s2"",""s3""],[""s3"",""s4""],[""s4"",""s5""],[""s5"",""s0""]]
          },
          ""players"": [""A"", ""B""],
          ""turn"": { ""order"": [""A"", ""B""], ""mode"": ""sequential"" },
          ""pieces"": [{ ""id"": ""a1"", ""owner"": ""A"", ""node"": ""s0"" }],
          ""track"": { ""order"": [""s0"",""s1"",""s2"",""s3"",""s4"",""s5""], ""loop"": true },
          ""rngSeed"": 7,
          ""moves"": [
            { ""id"": ""roll"", ""rule"": ""roll"", ""pressLuck"": false },
            { ""id"": ""walk"", ""rule"": ""trackMove"" }
          ],
          ""winConditions"": [
            { ""primitive"": ""threshold"", ""subject"": ""lastMoved"", ""outcome"": ""subjectWins"", ""params"": { ""n"": 5 } }
          ]
        }";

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
