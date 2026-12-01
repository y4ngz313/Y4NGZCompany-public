using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.ShipSystems.Layout;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1904 S1: the host's Starting Upgrades list. Rows drive the pure parser, the raise the host
    // runs at every save load (ShipCommandController.LoadOwnedRefits), the fired reset
    // (OnSavedGameValuesReset) and the RefitState snapshot that carries the result to clients.
    // Not exercised here: the controller's call sites, the save write and the broadcast, which
    // need a live host.
    internal static class StartingUpgradeChecks
    {
        private const ShipUpgradeId TestId = (ShipUpgradeId)90;
        private const int Rows = 12;

        private static readonly Func<ShipUpgradeId, StartingUpgradeGate> Open =
            _ => new StartingUpgradeGate(enabled: true, modInstalled: true, quotaUnlocked: true);

        internal static void Run()
        {
            int failed = 0;
            failed += RunRow("[1904-S1-U1] NamesMatchEnumConfigNameAndTitleInAnyCaseOrPunctuation", NamesMatchEnumConfigNameAndTitleInAnyCaseOrPunctuation);
            failed += RunRow("[1904-S1-U2] BareNameGivesTheHighestLevel", BareNameGivesTheHighestLevel);
            failed += RunRow("[1904-S1-U3] LevelSuffixSetsTheLevelCappedAtTheHighest", LevelSuffixSetsTheLevelCappedAtTheHighest);
            failed += RunRow("[1904-S1-U4] UnknownAndMalformedEntriesWarnOnceAndAreIgnored", UnknownAndMalformedEntriesWarnOnceAndAreIgnored);
            failed += RunRow("[1904-S1-U5] DisabledUpgradeIsSkipped", DisabledUpgradeIsSkipped);
            failed += RunRow("[1904-S1-U6] UpgradeWhoseModIsMissingIsSkipped", UpgradeWhoseModIsMissingIsSkipped);
            failed += RunRow("[1904-S1-U7] SavedLowerLevelIsRaisedToTheList", SavedLowerLevelIsRaisedToTheList);
            failed += RunRow("[1904-S1-U8] SavedHigherLevelIsNeverLowered", SavedHigherLevelIsNeverLowered);
            failed += RunRow("[1904-S1-U9] PaintJobsGetsTheListedSchemeOnlyWhileUnowned", PaintJobsGetsTheListedSchemeOnlyWhileUnowned);
            failed += RunRow("[1904-S1-U10] QuotaLockDoesNotBlockAStartingUpgrade", QuotaLockDoesNotBlockAStartingUpgrade);
            failed += RunRow("[1904-S1-U11] FiredResetStartsOverWithJustTheList", FiredResetStartsOverWithJustTheList);
            failed += RunRow("[1904-S1-U12] HostResultReachesClientsAndLateJoinersWhateverTheirOwnList", HostResultReachesClientsAndLateJoinersWhateverTheirOwnList);
            if (failed > 0)
                throw new InvalidOperationException($"Starting upgrade regression checks failed ({failed} of {Rows} rows).");

            Console.WriteLine($"Starting upgrade regression checks passed ({Rows} rows).");
        }

        // A name is an upgrade's enum name, config name or terminal title in any case, with
        // spaces and punctuation ignored. A number, a part of a name and the retired EMP refit
        // name nothing.
        private static void NamesMatchEnumConfigNameAndTitleInAnyCaseOrPunctuation()
        {
            var warnings = new List<string>();
            foreach ((string text, ShipUpgradeId expected) in new[]
                     {
                         ("wider ship", ShipUpgradeId.WiderShip),
                         ("WiderShip", ShipUpgradeId.WiderShip),
                         ("WIDER SHIP", ShipUpgradeId.WiderShip),
                         ("two-story ship", ShipUpgradeId.TwoStoryShip),
                         ("2-STORY SHIP", ShipUpgradeId.TwoStoryShip),
                         ("twostoryship", ShipUpgradeId.TwoStoryShip),
                         ("Beacon", ShipUpgradeId.Beacon),
                         ("Brighter Floodlights", ShipUpgradeId.Beacon),
                         ("brighter-FLOODLIGHTS", ShipUpgradeId.Beacon),
                         ("  fuel   EFFICIENCY ", ShipUpgradeId.FuelEfficiency),
                         ("Paint_Jobs", ShipUpgradeId.PaintJobs),
                         ("ship.cameras", ShipUpgradeId.ShipCameras),
                     })
            {
                IReadOnlyList<RefitLevel> parsed = StartingUpgrades.Parse(text, warnings.Add);
                Assert(parsed.Count == 1 && parsed[0].Id == expected,
                    "'" + text + "' must name " + expected + ", got [" + Describe(parsed) + "].");
            }

            Equal(0, warnings.Count, "names that match an upgrade must not warn.");

            foreach (string text in new[] { "EmpPulse", "1", "7", "Wider", "Floodlights", "Ship" })
            {
                Assert(StartingUpgrades.Parse(text, warnings.Add).Count == 0,
                    "'" + text + "' must name no upgrade.");
            }

            using var catalog = ShipUpgradeCatalog.OverrideForTests(TestUpgrade(TestId, 2));
            Assert(StartingUpgrades.Parse("90", null).Count == 0,
                "a catalogue id with no enum member must not be named by its number.");
            IReadOnlyList<RefitLevel> byConfigName = StartingUpgrades.Parse("test refit", null);
            Assert(byConfigName.Count == 1 && byConfigName[0].Id == TestId,
                "an entry the catalogue holds must be named by its config name, got [" + Describe(byConfigName) + "].");
        }

        // A name alone is the upgrade's highest level, for one-level and multi-level upgrades.
        private static void BareNameGivesTheHighestLevel()
        {
            Assert(MaxLevel(ShipUpgradeId.FuelEfficiency) == 3 && MaxLevel(ShipUpgradeId.Beacon) == 2,
                "the shipped Fuel Efficiency and Brighter Floodlights must stay multi-level for this row.");

            var ledger = new RefitLedger();
            Assert(Apply(ledger, "Fuel Efficiency, Beacon, Door Capacitor, Turret, Wider Ship"),
                "a list of unowned upgrades must change the ledger.");
            foreach (ShipUpgradeId id in new[]
                     {
                         ShipUpgradeId.FuelEfficiency, ShipUpgradeId.Beacon, ShipUpgradeId.DoorCapacitor,
                         ShipUpgradeId.Turret, ShipUpgradeId.WiderShip,
                     })
            {
                Equal(MaxLevel(id), ledger.LevelOf(id), id + " named alone must start at its highest level.");
            }

            Equal(5, ledger.Count, "only the listed upgrades may be owned.");
        }

        // Name:N is level N; a level above the highest is capped there, and spaces around the
        // colon do not matter.
        private static void LevelSuffixSetsTheLevelCappedAtTheHighest()
        {
            var ledger = new RefitLedger();
            Assert(Apply(ledger, "Fuel Efficiency:2, Beacon:1, Door Capacitor:99, Turret:5"),
                "a list of unowned upgrades with levels must change the ledger.");
            Equal(2, ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "Fuel Efficiency:2 must start at level 2.");
            Equal(1, ledger.LevelOf(ShipUpgradeId.Beacon), "Beacon:1 must start at level 1, not its highest.");
            Equal(3, ledger.LevelOf(ShipUpgradeId.DoorCapacitor), "Door Capacitor:99 must be capped at level 3.");
            Equal(1, ledger.LevelOf(ShipUpgradeId.Turret), "Turret:5 must be capped at its one level.");

            var spaced = new RefitLedger();
            Apply(spaced, " Fuel Efficiency : 2 ");
            Equal(2, spaced.LevelOf(ShipUpgradeId.FuelEfficiency), "spaces around the colon must not change the level.");
        }

        // An unknown name or a level that is not a whole number of 1 or more is warned about
        // once per entry, even when the list is read again at the next save load, and ignored;
        // the rest of the list still applies. Blank entries are skipped silently.
        private static void UnknownAndMalformedEntriesWarnOnceAndAreIgnored()
        {
            const string list = "Wider Ship, Nope, Fuel Efficiency:0, Beacon:x, Turret:, , EmpPulse, Door Capacitor:-1";
            string[] bad = { "Nope", "Fuel Efficiency:0", "Beacon:x", "Turret:", "EmpPulse", "Door Capacitor:-1" };
            var warnings = new List<string>();

            var first = new RefitLedger();
            Assert(Apply(first, list, warnings: warnings), "the good entry must still change the ledger.");
            var second = new RefitLedger();
            Assert(Apply(second, list, warnings: warnings), "a second save load must apply the good entry again.");

            foreach (RefitLedger ledger in new[] { first, second })
            {
                Equal("v2;1:1", RefitSaveCodec.Encode(ledger), "only Wider Ship may be granted from the list.");
            }

            Equal(bad.Length, warnings.Count,
                "each bad entry must warn exactly once across two loads, got [" + string.Join(" | ", warnings) + "].");
            foreach (string entry in bad)
            {
                Assert(warnings.Count(warning => warning.Contains("'" + entry + "'")) == 1,
                    "the warning for '" + entry + "' must name it once.");
            }
        }

        // A host-disabled upgrade is skipped, reported once, and the rest of the list applies.
        private static void DisabledUpgradeIsSkipped()
        {
            Func<ShipUpgradeId, StartingUpgradeGate> gate =
                id => new StartingUpgradeGate(enabled: id != ShipUpgradeId.FuelEfficiency, modInstalled: true, quotaUnlocked: true);
            var info = new List<string>();
            var ledger = new RefitLedger();

            Assert(Apply(ledger, "Fuel Efficiency, Beacon", gate, info: info), "the enabled entry must change the ledger.");
            Assert(!Apply(ledger, "Fuel Efficiency, Beacon", gate, info: info), "a second load must change nothing.");
            Equal(0, ledger.LevelOf(ShipUpgradeId.FuelEfficiency), "a disabled upgrade must not be granted.");
            Equal(2, ledger.LevelOf(ShipUpgradeId.Beacon), "an enabled upgrade beside it must still be granted.");
            Equal(1, info.Count, "the skip must be reported once, got [" + string.Join(" | ", info) + "].");
        }

        // An upgrade whose required mod is not loaded is skipped (the host's mod check, as the
        // controller asks it); an upgrade needing no mod is granted either way.
        private static void UpgradeWhoseModIsMissingIsSkipped()
        {
            Func<ShipUpgradeId, StartingUpgradeGate> gate =
                id => new StartingUpgradeGate(enabled: true, modInstalled: RefitModPresence.IsRequiredModPresent(id), quotaUnlocked: true);
            const string list = "Wider Ship, Two-Story Ship, Ship Cameras, Flashlight Shelf";

            using (RefitModPresence.OverrideForTests(_ => false))
            {
                var info = new List<string>();
                var ledger = new RefitLedger();
                Apply(ledger, list, gate, info: info);
                Equal("v2;6:1", RefitSaveCodec.Encode(ledger),
                    "only the Flashlight Shelf, which needs no mod, may be granted without the mods.");
                Assert(info.Any(line => line.Contains("Wider Ship Mod")),
                    "the skipped Wider Ship must name its missing mod, got [" + string.Join(" | ", info) + "].");
            }

            using (RefitModPresence.OverrideForTests(_ => true))
            {
                var ledger = new RefitLedger();
                Apply(ledger, list, gate);
                Equal("v2;1:1;2:1;4:1;6:1", RefitSaveCodec.Encode(ledger),
                    "every listed upgrade must be granted once its mod is loaded.");
            }
        }

        // An existing save below the list is raised to it, upgrade by upgrade, and an unlisted
        // owned upgrade is kept.
        private static void SavedLowerLevelIsRaisedToTheList()
        {
            RefitLedger ledger = Saved("v2;5:1;7:1;9:1");
            Assert(Apply(ledger, "Fuel Efficiency, Beacon:2, Turret"), "raising a save must change the ledger.");
            Equal("v2;5:1;7:3;9:2;10:1", RefitSaveCodec.Encode(ledger),
                "the save must be raised to the list and keep its unlisted Battery Shield.");
        }

        // A save already above the list keeps its levels: the list never lowers, and a list at or
        // below every saved level changes nothing.
        private static void SavedHigherLevelIsNeverLowered()
        {
            RefitLedger ledger = Saved("v2;7:3;9:2;13:2");
            Assert(!Apply(ledger, "Fuel Efficiency:1, Beacon:1, Door Capacitor:2"),
                "a list at or below every saved level must change nothing.");
            Equal("v2;7:3;9:2;13:2", RefitSaveCodec.Encode(ledger), "no saved level may be lowered.");

            Assert(Apply(ledger, "Fuel Efficiency:2, Door Capacitor:3"), "a level above the save must still be raised.");
            Equal("v2;7:3;9:2;13:3", RefitSaveCodec.Encode(ledger),
                "Door Capacitor must rise to 3 while Fuel Efficiency keeps its higher level.");
        }

        // Paint Jobs alone is the first scheme, Paint Jobs:N scheme N (capped), and only while the
        // ship has no paint job: a scheme the crew owns is never repainted, up or down.
        private static void PaintJobsGetsTheListedSchemeOnlyWhileUnowned()
        {
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.PaintJobs, out ShipUpgradeDefinition paint)
                    && paint.SelectableLevels && paint.MaxLevel == 8,
                "the shipped Paint Jobs must stay an eight-scheme selectable upgrade for this row.");

            foreach ((string list, int scheme) in new[] { ("Paint Jobs", 1), ("Paint Jobs:5", 5), ("paint jobs:20", 8) })
            {
                var ledger = new RefitLedger();
                Assert(Apply(ledger, list), "'" + list + "' must paint an unpainted ship.");
                Equal(scheme, ledger.LevelOf(ShipUpgradeId.PaintJobs), "'" + list + "' must start an unpainted ship on scheme " + scheme + ".");
            }

            foreach ((string save, string list, int kept) in new[]
                     {
                         ("v2;3:3", "Paint Jobs:5", 3),
                         ("v2;3:3", "Paint Jobs", 3),
                         ("v2;3:6", "Paint Jobs:2", 6),
                     })
            {
                RefitLedger ledger = Saved(save);
                Assert(!Apply(ledger, list), "'" + list + "' must not repaint a ship saved as '" + save + "'.");
                Equal(kept, ledger.LevelOf(ShipUpgradeId.PaintJobs), "the crew's scheme " + kept + " must be kept under '" + list + "'.");
            }
        }

        // A quota lock that would refuse a purchase does not hold back a starting upgrade.
        private static void QuotaLockDoesNotBlockAStartingUpgrade()
        {
            Func<ShipUpgradeId, StartingUpgradeGate> locked =
                _ => new StartingUpgradeGate(enabled: true, modInstalled: true, quotaUnlocked: false);
            var info = new List<string>();
            var ledger = new RefitLedger();

            Assert(Apply(ledger, "Turret, Fuel Efficiency:2", locked, info: info), "quota-locked starting upgrades must be granted.");
            Equal("v2;7:2;10:1", RefitSaveCodec.Encode(ledger), "both quota-locked upgrades must be owned.");
            Equal(0, info.Count, "a quota lock must not be reported as a skip, got [" + string.Join(" | ", info) + "].");
        }

        // Fired: every owned level goes, then the list applies again at once, so the crew owns
        // exactly the list - lower than before where the list is lower. An empty list leaves
        // nothing.
        private static void FiredResetStartsOverWithJustTheList()
        {
            RefitLedger ledger = Saved("v2;1:1;7:3;10:1");
            StartingUpgrades.ResetLedgerForFiredCrew(ledger, StartingUpgrades.Parse("Fuel Efficiency:1, Beacon", null), Open, null);
            Equal("v2;7:1;9:2", RefitSaveCodec.Encode(ledger), "a fired crew must own exactly the starting list.");

            StartingUpgrades.ResetLedgerForFiredCrew(ledger, StartingUpgrades.Parse(string.Empty, null), Open, null);
            Equal("v2", RefitSaveCodec.Encode(ledger), "a fired crew with no starting list must own nothing.");
        }

        // The host raises its own ledger; the RefitState snapshot carries the result to a
        // connected client and a late joiner, whose ledgers end equal to the host's whatever
        // their own list says. Wider and 2-Story granted at load are the clean load's target.
        private static void HostResultReachesClientsAndLateJoinersWhateverTheirOwnList()
        {
            RefitLedger host = Saved("v2;7:1");
            Assert(Apply(host, "Wider Ship, Two-Story Ship, Fuel Efficiency"), "the host list must raise the host save.");
            ShipLayoutType target = host.ComputeLayout(widerInstalled: true, twoStoryInstalled: true);
            Equal(ShipLayoutType.WiderAndTwoStory, target, "the starting layout upgrades must be the ship load's target.");

            // The clean ship load built the target before the first snapshot went out.
            ShipLayoutType applied = target;
            bool due = RefitLayoutRules.IsRefitDue(applied, target, ShipLayoutType.Vanilla);
            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(_ => true, _ => true, _ => 500);
            int[] wire = RefitStateMessage.FromHost(host, offers, applied, target, false, due).ToWire();

            // A client's own list reaches nothing it keeps: even a ledger holding it ends as the host's.
            var client = new RefitLedger();
            Apply(client, "Turret, Paint Jobs:4");
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage broadcast), "the host snapshot must decode.");
            client.ReplaceWith(broadcast.Owned);
            Equal(RefitSaveCodec.Encode(host), RefitSaveCodec.Encode(client), "a connected client must hold exactly the host's levels.");

            var lateJoiner = new RefitLedger();
            var sync = new RefitJoinSync();
            Assert(sync.ShouldRequest(0f), "a late joiner must ask the host for its refit state.");
            Assert(RefitStateMessage.TryFromWire(wire, out RefitStateMessage answer), "the answer to the late joiner must decode.");
            lateJoiner.ReplaceWith(answer.Owned);
            sync.OnHostState();
            Equal(RefitSaveCodec.Encode(host), RefitSaveCodec.Encode(lateJoiner), "a late joiner must hold exactly the host's levels.");
            Equal(ShipLayoutType.WiderAndTwoStory, answer.Applied, "a late joiner must see the starting layout built.");
            Assert(!answer.RefitDue, "a starting layout built at ship load must not be due again.");
        }

        private static bool Apply(
            RefitLedger ledger,
            string list,
            Func<ShipUpgradeId, StartingUpgradeGate> gate = null,
            List<string> warnings = null,
            List<string> info = null)
        {
            IReadOnlyList<RefitLevel> entries = StartingUpgrades.Parse(list, warnings == null ? null : warnings.Add);
            return StartingUpgrades.Raise(ledger, entries, gate ?? Open, info == null ? null : info.Add);
        }

        private static RefitLedger Saved(string save)
        {
            var ledger = new RefitLedger();
            ledger.ReplaceWith(RefitSaveCodec.Decode(save));
            Equal(save, RefitSaveCodec.Encode(ledger), "the save fixture must decode whole.");
            return ledger;
        }

        private static int MaxLevel(ShipUpgradeId id) => ShipUpgradeCatalog.MaxLevelOf(id);

        private static string Describe(IReadOnlyList<RefitLevel> levels) =>
            string.Join(", ", levels.Select(level => level.Id + ":" + level.Level));

        private static ShipUpgradeDefinition TestUpgrade(ShipUpgradeId id, int maxLevel)
        {
            return new ShipUpgradeDefinition(
                id, "TEST REFIT", "Regression refit.", string.Empty, "T", "Test Refit", 400, maxLevel: maxLevel);
        }

        // Every row starts with nothing reported, so a warning from an earlier row cannot hide one.
        private static int RunRow(string row, Action check)
        {
            StartingUpgrades.ResetReportedForTests();
            try
            {
                check();
                Console.WriteLine("PASS " + row);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + row + ": " + ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }

        private static void Equal<T>(T expected, T actual, string reason)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(reason + " Expected " + expected + ", got " + actual + ".");
        }
    }
}
