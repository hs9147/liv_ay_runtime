// What a boardless game has to show, as data.
//
// Splendor and its kin put nothing on a board: the whole game is the market, the
// players' resources and their points. Layers S2–S4 draw pieces on nodes and so
// show an empty scene for them, which is why the Phase 3b DoD could not honestly
// be called met.
//
// Deliberately free of UnityEngine. Deciding WHAT to show is ordinary logic over
// the state and can be tested outside the editor; drawing it is the
// MonoBehaviour's job and is the only part that needs one. Keeping the seam here
// is what lets the rows below be checked against the reference engine at all.

using System.Collections.Generic;
using System.Text;

namespace Livay.Runtime.Presentation
{
    /// One labelled line of the readout.
    public struct ReadoutRow
    {
        public string Label;
        public string Value;

        public ReadoutRow(string label, string value)
        {
            Label = label;
            Value = value;
        }

        public override string ToString() { return Label + ": " + Value; }
    }

    public static class TableReadout
    {
        /// The rows a boardless game needs on screen, in a fixed order so the display
        /// does not reshuffle itself between frames.
        ///
        /// Pass the state the renderer is allowed to see — GameController.Rendered, not
        /// the authoritative one — or a hand's contents leak into the readout.
        public static List<ReadoutRow> Build(GameDefinition def, GameState state)
        {
            var rows = new List<ReadoutRow>();
            if (def == null || state == null) return rows;

            rows.Add(new ReadoutRow("turn", state.Status == "ended"
                ? "ended — winner " + (state.Winner ?? "none")
                : Engine.ActivePlayer(def, state)));

            if (state.Market != null && state.Market.Count > 0)
            {
                rows.Add(new ReadoutRow("market", string.Join(" ", state.Market.ToArray())));
            }

            foreach (var player in def.Players)
            {
                var line = new StringBuilder();
                if (state.Points != null) line.Append(state.Points.GetOr(player, 0)).Append(" pts");

                var held = state.Resources.GetOrDefault(player, null);
                if (held != null)
                {
                    foreach (var resource in def.ResourceTypes ?? new List<string>())
                    {
                        var amount = held.GetOr(resource, 0);
                        var bonus = state.Bonuses == null
                            ? 0
                            : state.Bonuses.GetOr(player, null).GetOrDefault(resource, 0);
                        if (amount == 0 && bonus == 0) continue;
                        line.Append("  ").Append(resource).Append(' ').Append(amount);
                        // A bonus is a permanent discount, not a token in hand; showing it
                        // as one more of the resource would misstate what the player can spend.
                        if (bonus > 0) line.Append("(+").Append(bonus).Append(')');
                    }
                }

                var hand = state.Hand.GetOrDefault(player, null);
                if (hand != null && hand.Count > 0)
                {
                    line.Append("  hand ").Append(string.Join(",", hand.ToArray()));
                }

                rows.Add(new ReadoutRow(player, line.ToString().Trim()));
            }

            return rows;
        }

        /// The same rows as one block of text, for a UI that draws a single label.
        public static string Text(GameDefinition def, GameState state)
        {
            var lines = new List<string>();
            foreach (var row in Build(def, state)) lines.Add(row.ToString());
            return string.Join("\n", lines.ToArray());
        }

        /// The moves a UI may offer right now.
        ///
        /// `Engine.LegalMoves` enumerates the ACTIVE player only. In a simultaneous-vote
        /// game (avalon, mafia) the other voters still owe a command after the first one
        /// votes, and that list goes empty while the round is still open — a readout
        /// driven by it shows "0 legal move(s)" and the game looks stuck with no way
        /// forward. It is not stuck; it is waiting for players it did not ask.
        ///
        /// Enumerating everyone unconditionally is wrong the other way: `LegalMovesFor`
        /// answers "if it were their turn", so on white's move it hands back black's
        /// moves and the engine rejects the first one played. So this falls back only
        /// when the active list is empty.
        public static List<LegalMove> PlayableMoves(GameDefinition def, GameState state)
        {
            var active = Engine.LegalMoves(def, state);
            if (active.Count > 0) return active;

            var everyone = new List<LegalMove>();
            foreach (var player in def.Players) everyone.AddRange(Engine.LegalMovesFor(def, state, player));
            return everyone;
        }

        /// Turn a legal move into the command that performs it.
        ///
        /// `LegalMove.Rule` is the MOVE RULE and `Command.Type` is the COMMAND TYPE;
        /// they share most names but not all. The three rules that reposition a piece
        /// — step, jump-capture, slide-adjacent-empty — are all carried by the one
        /// "move" command, and sending the rule name instead produces UNKNOWN_COMMAND.
        ///
        /// A UI must build commands this way rather than assembling its own: everything
        /// here comes from a move the engine already offered.
        public static Command ToCommand(LegalMove move)
        {
            switch (move.Rule)
            {
                case "step":
                case "jump-capture":
                case "slide-adjacent-empty":
                    return new Command { Type = "move", Piece = move.Piece, To = move.To };
                case "place":
                    return new Command { Type = "place", To = move.To };
                case "gain":
                    return new Command { Type = "gain", Resource = move.Resource };
                case "buy":
                case "play":
                    return new Command { Type = move.Rule, Card = move.Card };
                case "bid":
                    return new Command { Type = "bid", Amount = move.Amount ?? 0 };
                case "trade":
                    return new Command { Type = "trade", With = move.With };
                case "playSequence":
                    return new Command { Type = "playSequence", Index = move.Index ?? 0 };
                case "vote":
                    return new Command { Type = "vote", Voter = move.Voter, Target = move.To };
                case "questVote":
                case "approve":
                    return new Command { Type = move.Rule, Voter = move.Voter, Choice = move.To };
                case "propose":
                    return new Command { Type = "propose", Leader = move.Voter, Team = move.Team };
                default:
                    // roll, hold, draw, pass — the payload-free ones.
                    return new Command { Type = move.Rule };
            }
        }

        /// A one-line description of a move, for a button label.
        public static string Describe(LegalMove m)
        {
            if (m.Card != null) return m.Rule + " " + m.Card;
            if (m.Resource != null) return m.Rule + " " + m.Resource;
            if (m.Piece != null) return m.Rule + " " + m.Piece + " → " + m.To;
            if (m.Amount.HasValue) return m.Rule + " " + m.Amount.Value;
            if (m.Voter != null) return m.Rule + " " + m.Voter + " " + m.To;
            if (m.To != null) return m.Rule + " " + m.To;
            return m.Rule;
        }
    }
}
