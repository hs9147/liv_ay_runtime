// The readout a boardless game depends on, and the LegalMove → Command mapping
// underneath its buttons.
//
// The mapping is the part worth pinning. `LegalMove.Rule` and `Command.Type` share
// most of their names but not all — the three rules that reposition a piece are all
// carried by the one "move" command — so a UI that passes the rule name straight
// through works for most games and fails on the rest, whenever somebody first
// clicks that kind of button.

using System.Collections.Generic;
using System.IO;
using Livay.Runtime;
using Livay.Runtime.Presentation;
using NUnit.Framework;

namespace Livay.Runtime.Tests
{
    public class TableReadoutTests
    {
        private static string Fixtures()
        {
            var found = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            if (found == null) Assert.Ignore("liv_ay_contract is not checked out; set LIVAY_FIXTURES");
            return found;
        }

        private static GameDefinition Load(string id)
        {
            return DefinitionLoader.Assert(File.ReadAllText(Path.Combine(Fixtures(), id, "definition.json")));
        }

        [Test]
        public void EveryLegalMoveTheEngineOffersSurvivesTheRoundTripToACommand()
        {
            var dir = Fixtures();
            var rejected = new List<string>();
            var converted = 0;
            var rules = new HashSet<string>();

            foreach (var entry in ConformanceRunner.LoadManifest(dir).Fixtures)
            {
                var def = DefinitionLoader.Assert(File.ReadAllText(Path.Combine(dir, entry.Definition)));
                var commands = entry.Replay == null
                    ? new List<Command>()
                    : LivayJson.Parse<ReplayFile>(File.ReadAllText(Path.Combine(dir, entry.Replay))).Commands;

                var state = Engine.CreateInitialState(def);
                var i = 0;
                while (true)
                {
                    foreach (var move in Engine.LegalMoves(def, state))
                    {
                        converted++;
                        rules.Add(move.Rule);
                        try { Engine.ApplyCommand(def, state, TableReadout.ToCommand(move)); }
                        catch (EngineError e) { rejected.Add(entry.Id + " " + move.Rule + " → " + e.Code); }
                    }
                    if (i >= commands.Count || state.Status != "playing") break;
                    state = Engine.ApplyCommand(def, state, commands[i]);
                    i++;
                }
            }

            Assert.That(rejected, Is.Empty);
            Assert.That(converted, Is.GreaterThan(0), "no moves were converted");
            // Every rule the engine can emit, not just the ones a board game happens to use.
            Assert.That(rules, Has.Count.GreaterThanOrEqualTo(18), "rules covered: " + string.Join(",", new List<string>(rules).ToArray()));
        }

        [Test]
        public void PieceMovesBecomeMoveCommandsRatherThanTheirRuleName()
        {
            foreach (var rule in new[] { "step", "jump-capture", "slide-adjacent-empty" })
            {
                var cmd = TableReadout.ToCommand(new LegalMove { Rule = rule, Piece = "p", To = "r0c0" });
                Assert.That(cmd.Type, Is.EqualTo("move"), rule);
                Assert.That(cmd.Piece, Is.EqualTo("p"));
                Assert.That(cmd.To, Is.EqualTo("r0c0"));
            }
        }

        [Test]
        public void TheReadoutShowsWhatABoardlessGameHasInsteadOfABoard()
        {
            var def = Load("splendor-mini");
            Assert.That(def.Board, Is.Null, "splendor is the boardless case this exists for");

            var text = TableReadout.Text(def, Engine.CreateInitialState(def));
            Assert.That(text, Does.Contain("turn"));
            Assert.That(text, Does.Contain("market"));
            foreach (var player in def.Players) Assert.That(text, Does.Contain(player));
        }

        [Test]
        public void TheReadoutReportsTheEndingRatherThanAPlayerToMove()
        {
            var dir = Fixtures();
            var def = Load("splendor-mini");
            var file = LivayJson.Parse<ReplayFile>(File.ReadAllText(Path.Combine(dir, "splendor-mini", "replay.json")));
            var states = Engine.Replay(def, file.Commands);
            var final = states[states.Count - 1];
            Assert.That(final.Status, Is.EqualTo("ended"));

            var text = TableReadout.Text(def, final);
            Assert.That(text, Does.Contain("ended"));
            Assert.That(text, Does.Contain(final.Winner));
        }
    }
}
