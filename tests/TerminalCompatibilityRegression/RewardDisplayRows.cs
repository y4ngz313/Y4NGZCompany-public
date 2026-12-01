using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// The reward text shortened for the ship monitor's REWARD line and the MOONS REWARD cell. The summaries
    /// below are data: the shortener reads text only.
    /// </summary>
    internal static class RewardDisplayRows
    {
        // Summary, ship monitor value (20, ", +n MORE"), MOONS cell value (13, " +n").
        private static readonly (string Summary, string Monitor, string Cell)[] Table =
        {
            ("QUOTA -20%", "QUOTA -20%", "QUOTA -20%"),
            ("QUOTA -20%, HAZARD PAY: QUOTA -10%", "QUOTA -20%, +1 MORE", "QUOTA -20% +1"),
            ("+$500 CREDITS", "+$500 CREDITS", "+$500 CREDITS"),
            ("+$500 CREDITS, 2x SHOVEL ON NEXT LANDING", "+$500, +1 MORE", "+$500 +1"),
            ("QUOTA -10%, +$250 CREDITS, 2x SHOVEL ON NEXT LANDING, SHIP UPGRADE: LOUD HORN, +1 MORE",
                "QUOTA -10%, +4 MORE", "QUOTA -10% +4"),
            ("QUOTA -$150, +$500 CREDITS", "QUOTA -$150, +1 MORE", "QUOTA -$150"),
            ("HAZARD PAY: QUOTA -10%", "QUOTA -10%", "QUOTA -10%"),
            ("SHIP UPGRADE: LOUD HORN, QUOTA -15%", "LOUD HORN, +1 MORE", "LOUD HORN +1"),
            ("QUOTA -10%, +12 MORE", "QUOTA -10%, +12 MORE", "QUOTA -10%"),
            ("2x BIG, RED ON NEXT LANDING, QUOTA -15%", "2x BIG, +2 MORE", "2x BIG +2"),
            ("+3 MORE", "+3 MORE", "+3 MORE"),
            ("+1234567890 MORE", "+1234567890 MORE", ""),
            ("ABCDEFGHIJKLMNOPQRSTUVWXYZ", "ABCDEFGHIJKLMNOPQRS.", "ABCDEFGHIJKL."),
            (null, "", ""),
            ("", "", ""),
            ("   ", "", ""),
            ("+2000 XP", "+2000 XP", "+2000 XP"),
            ("+2000 XP, +$500 CREDITS, 2x SHOVEL ON NEXT LANDING", "+2000 XP, +2 MORE", "+2000 XP +2"),
        };

        internal static void Run()
        {
            ShortenFitsTheShipMonitor();
            ShortenFitsTheMoonsCell();
            ShipMonitorTextAddsRewardLast();
            XpStaysWholeWhenShortened();
            FitDropsWholeItemsAtTheFooterWidth();
        }

        private static void ShortenFitsTheShipMonitor()
        {
            const string row = "[1955-S10-F-01] the ship monitor shortens a reward to 20 characters with a MORE count";
            foreach (var (summary, monitor, _) in Table)
            {
                string shown = ContractEffectSummaryFit.Shorten(summary, MoonContractShipMonitorText.ShipMonitorWidth, more: true);
                Assert(shown == monitor, row + ": '" + summary + "' read '" + shown + "', expected '" + monitor + "'");
                Assert(MoonContractShipMonitorText.Reward(summary) == shown, row + ": Reward must be Shorten at the monitor width");
                CheckShape(row, summary, shown, MoonContractShipMonitorText.ShipMonitorWidth);
            }
        }

        private static void ShortenFitsTheMoonsCell()
        {
            const string row = "[1955-S10-F-02] the MOONS cell shortens a reward to 13 characters with a plain count";
            foreach (var (summary, _, cell) in Table)
            {
                string shown = ContractEffectSummaryFit.Shorten(summary, 13, more: false);
                Assert(shown == cell, row + ": '" + summary + "' read '" + shown + "', expected '" + cell + "'");
                CheckShape(row, summary, shown, 13);
            }
        }

        // Never wider than the place, and no number in the shown reward that the summary does not hold.
        private static void CheckShape(string row, string summary, string shown, int width)
        {
            Assert(shown.Length <= width, row + ": '" + shown + "' is wider than " + width);
            if (summary == null)
                return;

            string reward = Regex.Replace(shown, @"(, \+\d+ MORE| \+\d+)$", string.Empty);
            var inputNumbers = new HashSet<string>();
            foreach (Match number in Regex.Matches(summary, @"\d+"))
                inputNumbers.Add(number.Value);
            foreach (Match number in Regex.Matches(reward, @"\d+"))
                Assert(inputNumbers.Contains(number.Value),
                    row + ": '" + shown + "' shows " + number.Value + ", which '" + summary + "' lacks");
        }

        private static void ShipMonitorTextAddsRewardLast()
        {
            const string row = "[1955-S10-F-03] the ship monitor ends with REWARD after OBJECTIVE and shows it only with an objective";
            string[] lines = MoonContractShipMonitorText.Build(
                "Titan", "Salvage", "S", "Rainy", "Recover valuable scrap", "QUOTA -20%, HAZARD PAY: QUOTA -10%")
                .Split('\n');
            Assert(lines.Length == 6, row + ": expected six lines, read " + lines.Length);
            Assert(lines[0] == Line("ORBITING", "Titan") && lines[3] == Line("WEATHER", "Rainy"), row + ": the first four lines changed");
            Assert(lines[4] == Line("OBJECTIVE", "Recover valuable scrap"), row + ": OBJECTIVE must precede REWARD");
            Assert(lines[5] == RewardLine("QUOTA -20%, +1 MORE"), row + ": REWARD must be last, white and shortened, read '" + lines[5] + "'");

            foreach (string empty in new[] { null, "", "   " })
            {
                string[] none = MoonContractShipMonitorText.Build("Titan", "Salvage", "S", "Rainy", "Recover valuable scrap", empty).Split('\n');
                Assert(none.Length == 5 && none[4] == Line("OBJECTIVE", "Recover valuable scrap"),
                    row + ": an empty summary must leave no REWARD line");
            }

            string[] noContract = MoonContractShipMonitorText.Build("Titan", "-", "S", "Rainy", null, "QUOTA -20%").Split('\n');
            Assert(noContract.Length == 4 && noContract[3] == Line("WEATHER", "Rainy"),
                row + ": a no-contract moon shows neither OBJECTIVE nor REWARD");

            string[] escaped = MoonContractShipMonitorText.Build("Titan", "Salvage", "S", "Rainy", "A<B", "A<B&C").Split('\n');
            Assert(escaped[4] == Line("OBJECTIVE", "A&lt;B") && escaped[5] == RewardLine("A&lt;B&amp;C"),
                row + ": '<' and '&' in a value must be escaped, read '" + escaped[5] + "'");
        }

        private static string Line(string label, string value) =>
            "<color=#00D7E6>" + label + ":</color> <color=#00FF0D>" + value + "</color>";

        private static string RewardLine(string value) =>
            "<color=#FFFFFF>REWARD:</color> <color=#FFFFFF>" + value + "</color>";

        private static void XpStaysWholeWhenShortened()
        {
            const string row = "[1955-S9-T-01] +2000 XP leading a summary stays whole on the ship monitor and in the MOONS cell, never a bare +2000";
            var items = new List<string> { "+2000 XP" };
            for (int extra = 0; extra <= 8; extra++)
            {
                if (extra > 0)
                    items.Add(extra % 2 == 0 ? "+$250 CREDITS" : "2x EXTENSION LADDER ON NEXT LANDING");
                string built = string.Join(", ", items);
                foreach (string summary in new[] { built, built + ", +9 MORE" })
                {
                    foreach ((int width, bool more) in new[] { (MoonContractShipMonitorText.ShipMonitorWidth, true), (13, false) })
                    {
                        string shown = ContractEffectSummaryFit.Shorten(summary, width, more);
                        Assert(shown.StartsWith("+2000 XP", StringComparison.Ordinal) && !Regex.IsMatch(shown, @"\+2000(?! XP)"),
                            row + ": '" + summary + "' at " + width + " read '" + shown + "'");
                        CheckShape(row, summary, shown, width);
                    }
                }
            }
        }

        private static void FitDropsWholeItemsAtTheFooterWidth()
        {
            const string row = "[1955-S9-T-02] a reward holding XP fits the 96-character footer by dropping whole items, every XP shown whole";
            string[] items =
            {
                "+2000 XP", "QUOTA -10%", "+$250 CREDITS", "2x EXTENSION LADDER ON NEXT LANDING",
                "SHIP UPGRADE: SIGNAL TRANSLATOR", "+1500 XP", "+$100 CREDITS",
            };
            string fitted = ContractEffectSummaryFit.Fit(items, 96);
            const string expected = "+2000 XP, QUOTA -10%, +$250 CREDITS, 2x EXTENSION LADDER ON NEXT LANDING, +3 MORE";
            Assert(fitted == expected, row + ": read '" + fitted + "', expected '" + expected + "'");
            Assert(fitted.Length <= 96, row + ": '" + fitted + "' is wider than 96");
            Assert(Regex.Matches(fitted, "XP").Count == Regex.Matches(fitted, @"\+\d+ XP").Count,
                row + ": every XP shown must keep its amount");
        }
    }
}
