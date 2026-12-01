using System;
using System.Linq;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using static Checks;
using Decision = Y4NGZCompany.Contracts._Shared.MoonContractShipMonitorPolicy.Decision;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// The ship monitor's Ship Monitor Text setting and its text budget. The decisions come from
    /// <see cref="MoonContractShipMonitorPolicy"/>, the one the monitor acts on; the Unity writes themselves
    /// (TMP properties, the game's refresh) are a Pilot proof.
    /// </summary>
    internal static class ShipMonitorTextRows
    {
        internal static void Run()
        {
            SettingOffLeavesAMonitorTheModNeverWroteTo();
            SettingOnWritesAndDropsAPendingRefresh();
            SwitchingOffRestoresOnceThenLeaves();
            SwitchingOffUnderALeaseWaitsForTheGamesRefresh();
            RewardMarkupKeepsTheWholeValueInWhite();
            WorstCaseFitsTheRowBudget();
        }

        private static bool Idle(Decision d) => !d.Write && !d.RestoreStyle && !d.VanillaRefresh && !d.VanillaPending;

        // Fails if the setting stops gating the write, or the game's refresh or a style restore runs on a monitor
        // (a lobby) the mod never wrote to.
        private static void SettingOffLeavesAMonitorTheModNeverWroteTo()
        {
            const string row = "[1955-S10-RW-01] the setting off leaves a monitor the mod never wrote to alone: nothing built, no restore, no game refresh";
            foreach (bool lease in new[] { false, true })
                foreach (bool label in new[] { false, true })
                    Assert(Idle(MoonContractShipMonitorPolicy.Decide(
                            enabled: false, wroteThisMonitor: false, vanillaPending: false, leaseHolds: lease, labelShown: label)),
                        row + " (lease " + lease + ", label " + label + ")");
        }

        // Fails if switching back on keeps owing the game's refresh (it would overwrite the text just written) or
        // the on state ever restores.
        private static void SettingOnWritesAndDropsAPendingRefresh()
        {
            const string row = "[1955-S10-RW-02] the setting on writes, and a refresh owed from an earlier switch-off is dropped";
            foreach (bool wrote in new[] { false, true })
                foreach (bool pending in new[] { false, true })
                {
                    Decision d = MoonContractShipMonitorPolicy.Decide(
                        enabled: true, wroteThisMonitor: wrote, vanillaPending: pending, leaseHolds: true, labelShown: true);
                    Assert(d.Write && !d.RestoreStyle && !d.VanillaRefresh && !d.VanillaPending,
                        row + " (wrote " + wrote + ", pending " + pending + ")");
                }
        }

        // Fails if the style is not put back, the game's refresh is missing, or either repeats on later ticks.
        private static void SwitchingOffRestoresOnceThenLeaves()
        {
            const string row = "[1955-S10-RW-03] switching off after text was shown restores the style and calls the game's refresh once, then leaves";
            bool wrote = true, pending = false;
            int restores = 0, refreshes = 0;
            for (int tick = 0; tick < 6; tick++)
            {
                Decision d = MoonContractShipMonitorPolicy.Decide(
                    enabled: false, wroteThisMonitor: wrote, vanillaPending: pending, leaseHolds: false, labelShown: true);
                Assert(!d.Write, row + ": a write while off on tick " + tick);
                if (d.RestoreStyle) { restores++; wrote = false; }
                if (d.VanillaRefresh) refreshes++;
                pending = d.VanillaPending;
            }

            Assert(restores == 1, row + ": the style was restored " + restores + " times");
            Assert(refreshes == 1, row + ": the game's refresh ran " + refreshes + " times");
            Assert(!wrote && !pending, row + ": it must leave nothing owed");
        }

        // Fails if the game's refresh (video, map camera) runs under a monitor lease or on the radar view, never runs
        // once they clear, or the restore waits for the lease.
        private static void SwitchingOffUnderALeaseWaitsForTheGamesRefresh()
        {
            const string row = "[1955-S10-RW-04] switching off under a monitor lease restores the style now and calls the game's refresh once, after the lease";
            Decision d = MoonContractShipMonitorPolicy.Decide(false, wroteThisMonitor: true, vanillaPending: false, leaseHolds: true, labelShown: false);
            Assert(d.RestoreStyle && !d.VanillaRefresh && d.VanillaPending && !d.Write, row + ": under the lease");

            d = MoonContractShipMonitorPolicy.Decide(false, wroteThisMonitor: false, vanillaPending: true, leaseHolds: true, labelShown: false);
            Assert(!d.RestoreStyle && !d.VanillaRefresh && d.VanillaPending, row + ": still under the lease, the restore must not repeat");

            d = MoonContractShipMonitorPolicy.Decide(false, wroteThisMonitor: false, vanillaPending: true, leaseHolds: false, labelShown: false);
            Assert(!d.VanillaRefresh && d.VanillaPending, row + ": lease gone but the label not on screen (landed round) must keep waiting");

            d = MoonContractShipMonitorPolicy.Decide(false, wroteThisMonitor: false, vanillaPending: true, leaseHolds: false, labelShown: true);
            Assert(d.VanillaRefresh && !d.VanillaPending && !d.RestoreStyle && !d.Write, row + ": the first tick with no lease must run the refresh");

            d = MoonContractShipMonitorPolicy.Decide(false, wroteThisMonitor: false, vanillaPending: d.VanillaPending, leaseHolds: false, labelShown: true);
            Assert(Idle(d), row + ": after the refresh it must leave");
        }

        // Fails if the shortener runs after the markup (a cut tag), the REWARD colours are not white, a space or a
        // character is added around the value, or the row's width no longer holds "REWARD: " plus the value.
        private static void RewardMarkupKeepsTheWholeValueInWhite()
        {
            const string row = "[1955-S10-RW-05] a 20-character reward value sits whole inside the white REWARD markup, on one row";
            const string value = "2x SHOVEL ON LANDING";
            Assert(value.Length == MoonContractShipMonitorText.ShipMonitorWidth, row + ": the fixture value must be 20 characters");
            Assert(MoonContractShipMonitorText.Reward(value) == value, row + ": the shortener must keep a value that fits");

            string[] lines = MoonContractShipMonitorText.Build("Titan", "Salvage", "S", "Rainy", "Recover valuable scrap", value).Split('\n');
            string reward = lines[lines.Length - 1];
            Assert(reward == "<color=#FFFFFF>REWARD:</color> <color=#FFFFFF>" + value + "</color>",
                row + ": the markup around the value, read '" + reward + "'");
            Assert(StripMarkup(reward) == "REWARD: " + value, row + ": the visible row, read '" + StripMarkup(reward) + "'");
            Assert(StripMarkup(reward).Length <= MoonContractShipMonitorText.ShipMonitorRowCharacters,
                row + ": the row is wider than the monitor's " + MoonContractShipMonitorText.ShipMonitorRowCharacters + " characters");
            Assert(lines.Take(lines.Length - 1).All(line => !line.Contains("#FFFFFF")),
                row + ": only the REWARD line is white");
        }

        // The longest objective text Contracted shows: every catalog objective (MoonContractCatalog is compiled into
        // this project) and the Pest Control count line at the highest tier count (Captures Required By Risk is 1-8).
        // Fails if a longer objective, a narrower row constant, a longer REWARD or an added line pushes the text past
        // the row budget, or REWARD stops being the last row.
        private static void WorstCaseFitsTheRowBudget()
        {
            const string row = "[1955-S10-RW-06] the worst-case ship monitor text fits the row budget with REWARD on the last row";
            string[] objectives = Enum.GetValues(typeof(MoonContractType)).Cast<MoonContractType>()
                .Select(type => MoonContractCatalog.Get(type).Objective)
                .Append(MoonContractShipMonitorText.TrapObjective(8))
                .ToArray();
            string[] names = Enum.GetValues(typeof(MoonContractType)).Cast<MoonContractType>()
                .Select(type => MoonContractCatalog.Get(type).DisplayName)
                .ToArray();
            string longestName = names.OrderByDescending(name => name.Length).First();
            string longestObjective = objectives.OrderByDescending(text => text.Length).First();
            Assert(longestObjective.Length > 25, row + ": the longest objective '" + longestObjective + "' is unexpectedly short");

            int worst = 0;
            foreach (string objective in objectives)
            {
                string[] lines = MoonContractShipMonitorText.Build(
                    "41 Experimentation", longestName, "S", "Dust Clouds", objective, "2x SHOVEL ON LANDING").Split('\n');
                Assert(lines.Length == 6, row + ": expected six lines for '" + objective + "', read " + lines.Length);
                string[] visible = lines.Select(StripMarkup).ToArray();
                int rows = visible.Sum(line => Rows(line, MoonContractShipMonitorText.ShipMonitorRowCharacters));
                worst = Math.Max(worst, rows);
                Assert(rows <= MoonContractShipMonitorText.ShipMonitorRowBudget,
                    row + ": '" + objective + "' takes " + rows + " rows, over the budget of " + MoonContractShipMonitorText.ShipMonitorRowBudget);
                Assert(visible[visible.Length - 1].StartsWith("REWARD: ", StringComparison.Ordinal)
                        && Rows(visible[visible.Length - 1], MoonContractShipMonitorText.ShipMonitorRowCharacters) == 1,
                    row + ": REWARD must be one row and last for '" + objective + "'");
            }

            Assert(worst >= 6, row + ": the worst case read " + worst + " rows; the wrap is not counting");
        }

        private static string StripMarkup(string line) => Regex.Replace(line, "<[^>]*>", string.Empty);

        // Greedy word wrap at width; a word longer than a row breaks across rows.
        private static int Rows(string line, int width)
        {
            int rows = 1;
            int used = 0;
            foreach (string word in line.Split(' '))
            {
                if (used == 0)
                    used = word.Length;
                else if (used + 1 + word.Length <= width)
                    used += 1 + word.Length;
                else
                {
                    rows++;
                    used = word.Length;
                }

                while (used > width)
                {
                    rows++;
                    used -= width;
                }
            }

            return rows;
        }
    }
}
