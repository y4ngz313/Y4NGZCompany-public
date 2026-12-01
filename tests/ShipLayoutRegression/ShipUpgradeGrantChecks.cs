using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using static Checks;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    // #1702 S2a: free host grants of ship upgrades. G rows drive the pure grant rule and the name
    // resolver ShipCommandController.ServerGrantUpgrade calls; P rows drive the ship_upgrade
    // reward provider with a fake grant; L1 follows a granted layout level through the pure
    // snapshot, late-join and lever rules. Not exercised here: the engine half of a grant
    // (SetRefitLevel's save, named-message broadcast and HUD tip) and the absence of any
    // credits write, which need a live host.
    internal static class ShipUpgradeGrantChecks
    {
        private const ShipUpgradeId Sequential = (ShipUpgradeId)90;
        private const ShipUpgradeId Selectable = (ShipUpgradeId)91;
        private const ShipUpgradeId OneLevel = (ShipUpgradeId)92;
        private const int Rows = 12;

        internal static void Run()
        {
            int failed = 0;
            failed += RunRow("[S2a-G1] GrantRefusalsFollowThePurchaseGateOrder", GrantRefusalsFollowThePurchaseGateOrder);
            failed += RunRow("[S2a-G2] SequentialGrantAddsOnlyTheNextLevel", SequentialGrantAddsOnlyTheNextLevel);
            failed += RunRow("[S2a-G3] SelectableGrantGivesOwnershipOnly", SelectableGrantGivesOwnershipOnly);
            failed += RunRow("[S2a-G4] OwnedOneLevelUpgradeIsAlreadyOwned", OwnedOneLevelUpgradeIsAlreadyOwned);
            failed += RunRow("[S2a-G5] GrantNamesResolveOnlyCatalogueEnumNames", GrantNamesResolveOnlyCatalogueEnumNames);
            failed += RunRow("[S2a-P1] GrantedActionIsNeverGrantedTwice", GrantedActionIsNeverGrantedTwice);
            failed += RunRow("[S2a-P2] AlreadyOwnedIsNoHeadroomAndStaysOwed", AlreadyOwnedIsNoHeadroomAndStaysOwed);
            failed += RunRow("[S2a-P3] RefusedGrantsDeferAndStayOwed", RefusedGrantsDeferAndStayOwed);
            failed += RunRow("[S2a-P4] MalformedActionsDeferWithoutGranting", MalformedActionsDeferWithoutGranting);
            failed += RunRow("[S2a-P5] NewSessionGenerationGrantsAgain", NewSessionGenerationGrantsAgain);
            failed += RunRow("[S2a-P6] SaveLoadDuringTheGrantKeepsTheRecord", SaveLoadDuringTheGrantKeepsTheRecord);
            failed += RunRow("[S2a-L1] GrantedLayoutQueuesForTheLeverAndReachesLateJoiners", GrantedLayoutQueuesForTheLeverAndReachesLateJoiners);
            if (failed > 0)
                throw new InvalidOperationException($"Ship upgrade grant regression checks failed ({failed} of {Rows} rows).");

            Console.WriteLine($"Ship upgrade grant regression checks passed ({Rows} rows).");
        }

        // A grant passes the purchase's host gates in the purchase's order, and a refusal names
        // no level: a free upgrade must never bypass a disabled key, a quota lock, the orbit
        // rule or a missing mod.
        private static void GrantRefusalsFollowThePurchaseGateOrder()
        {
            using var catalog = ShipUpgradeCatalog.OverrideForTests(TestUpgrade(Sequential, 3));

            ShipUpgradeGrantResult Grant(
                ShipUpgradeId id = Sequential,
                bool enabled = true,
                bool unlocked = true,
                bool inOrbit = true,
                bool modInstalled = true,
                int current = 0)
            {
                ShipUpgradeGrantResult result = RefitPurchaseRules.EvaluateGrant(
                    new RefitGrantContext(id, enabled, unlocked, inOrbit, modInstalled, current), out int level);
                Assert(result == ShipUpgradeGrantResult.Granted || level == 0,
                    "a refused grant (" + result + ") must name no level, got " + level + ".");
                return result;
            }

            Equal(ShipUpgradeGrantResult.Granted, Grant(),
                "an enabled, unlocked, installed upgrade in orbit must be granted.");
            Equal(ShipUpgradeGrantResult.UnknownUpgrade, Grant(id: (ShipUpgradeId)99),
                "an id the catalogue does not hold must be UnknownUpgrade.");
            Equal(ShipUpgradeGrantResult.Disabled, Grant(enabled: false),
                "a host-disabled upgrade must not be granted.");
            Equal(ShipUpgradeGrantResult.Locked, Grant(unlocked: false),
                "a quota-locked upgrade must not be granted.");
            Equal(ShipUpgradeGrantResult.WrongPhase, Grant(inOrbit: false),
                "an upgrade must not be granted outside orbit.");
            Equal(ShipUpgradeGrantResult.RequiredModMissing, Grant(modInstalled: false),
                "an upgrade whose required mod is absent must not be granted.");

            // Each gate answers before every later one, ownership last, as Evaluate's do.
            Equal(ShipUpgradeGrantResult.UnknownUpgrade,
                Grant(id: (ShipUpgradeId)99, enabled: false, unlocked: false, inOrbit: false, modInstalled: false),
                "an unknown id must be refused before every other gate.");
            Equal(ShipUpgradeGrantResult.Disabled,
                Grant(enabled: false, unlocked: false, inOrbit: false, modInstalled: false, current: 3),
                "the Enabled key must be judged before the quota lock, phase, mod and ownership.");
            Equal(ShipUpgradeGrantResult.Locked,
                Grant(unlocked: false, inOrbit: false, modInstalled: false, current: 3),
                "the quota lock must be judged before phase, mod and ownership.");
            Equal(ShipUpgradeGrantResult.WrongPhase,
                Grant(inOrbit: false, modInstalled: false, current: 3),
                "the phase must be judged before the mod and ownership.");
            Equal(ShipUpgradeGrantResult.RequiredModMissing,
                Grant(modInstalled: false, current: 3),
                "the required mod must be judged before ownership.");
        }

        // A sequential upgrade is granted one level at a time from the ledger's level: 0 -> 1,
        // 1 -> 2, 2 -> 3, then AlreadyOwned. Skipping a level or passing MaxLevel would hand
        // out a level nobody could have bought.
        private static void SequentialGrantAddsOnlyTheNextLevel()
        {
            using var catalog = ShipUpgradeCatalog.OverrideForTests(TestUpgrade(Sequential, 3));
            List<int> granted = GrantUntilRefused(Sequential, new RefitLedger(), out ShipUpgradeGrantResult last);

            Assert(granted.SequenceEqual(new[] { 1, 2, 3 }),
                "grants from level 0 must add levels 1, 2, 3 in turn, got [" + string.Join(", ", granted) + "].");
            Equal(ShipUpgradeGrantResult.AlreadyOwned, last, "a maxed sequential upgrade must answer AlreadyOwned.");

            Equal(ShipUpgradeGrantResult.Granted, EvaluateAt(Sequential, 1, out int fromOne),
                "an upgrade owned at level 1 must be granted.");
            Equal(2, fromOne, "a grant from level 1 must add level 2 exactly.");
        }

        // A selectable upgrade is granted ownership only: level 1 from 0, then AlreadyOwned at
        // every owned level, so a free grant never replaces the crew's chosen selection.
        private static void SelectableGrantGivesOwnershipOnly()
        {
            using (ShipUpgradeCatalog.OverrideForTests(TestUpgrade(Selectable, 4, selectableLevels: true)))
            {
                List<int> granted = GrantUntilRefused(Selectable, new RefitLedger(), out ShipUpgradeGrantResult last);
                Assert(granted.SequenceEqual(new[] { 1 }),
                    "grants of an unowned selectable upgrade must add level 1 only, got [" + string.Join(", ", granted) + "].");
                Equal(ShipUpgradeGrantResult.AlreadyOwned, last, "a selectable upgrade owned at level 1 must answer AlreadyOwned.");

                var chosen = new RefitLedger();
                Assert(chosen.SetLevel(Selectable, 2), "the crew's selection of level 2 must be stored.");
                Assert(GrantUntilRefused(Selectable, chosen, out ShipUpgradeGrantResult atTwo).Count == 0,
                    "a selectable upgrade owned at level 2 must be granted nothing.");
                Equal(ShipUpgradeGrantResult.AlreadyOwned, atTwo, "a selectable upgrade owned at level 2 must answer AlreadyOwned.");
                Equal(2, chosen.LevelOf(Selectable), "a refused grant must leave the chosen level 2 selected.");
            }

            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.PaintJobs, out ShipUpgradeDefinition paint) && paint.SelectableLevels,
                "the shipped Paint Jobs must stay a selectable upgrade for this row.");
            Equal(ShipUpgradeGrantResult.Granted, EvaluateAt(ShipUpgradeId.PaintJobs, 0, out int firstPaint),
                "unowned Paint Jobs must be granted.");
            Equal(1, firstPaint, "unowned Paint Jobs must be granted level 1.");
            Equal(ShipUpgradeGrantResult.AlreadyOwned, EvaluateAt(ShipUpgradeId.PaintJobs, 1, out int ownedPaint),
                "owned Paint Jobs must answer AlreadyOwned rather than change colour.");
            Equal(0, ownedPaint, "owned Paint Jobs must be granted no level.");
        }

        // A one-level upgrade is granted once; owned, it answers AlreadyOwned. Checked on the
        // shipped one-level Turret as well as a test entry.
        private static void OwnedOneLevelUpgradeIsAlreadyOwned()
        {
            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.Turret, out ShipUpgradeDefinition turret) && turret.MaxLevel == 1,
                "the shipped Turret must stay a one-level upgrade for this row.");
            Equal(ShipUpgradeGrantResult.Granted, EvaluateAt(ShipUpgradeId.Turret, 0, out int turretLevel),
                "an unowned Turret must be granted.");
            Equal(1, turretLevel, "an unowned Turret must be granted level 1.");
            Equal(ShipUpgradeGrantResult.AlreadyOwned, EvaluateAt(ShipUpgradeId.Turret, 1, out int ownedTurret),
                "an owned Turret must answer AlreadyOwned.");
            Equal(0, ownedTurret, "AlreadyOwned must name no level.");

            using var catalog = ShipUpgradeCatalog.OverrideForTests(TestUpgrade(OneLevel, 1));
            Equal(ShipUpgradeGrantResult.AlreadyOwned, EvaluateAt(OneLevel, 1, out _),
                "an owned one-level upgrade must answer AlreadyOwned.");
        }

        // The grant ID is an upgrade's enum name only. Enum.TryParse would read "1" as Wider
        // Ship and "WiderShip, TwoStoryShip" as Paint Jobs (1 | 2 = 3): a config typo granting a
        // different upgrade.
        private static void GrantNamesResolveOnlyCatalogueEnumNames()
        {
            foreach ((string text, ShipUpgradeId expected) in new[]
                     {
                         ("WiderShip", ShipUpgradeId.WiderShip),
                         ("  widership\t", ShipUpgradeId.WiderShip),
                         ("FUELEFFICIENCY", ShipUpgradeId.FuelEfficiency),
                         ("turret", ShipUpgradeId.Turret),
                     })
            {
                Assert(RefitPurchaseRules.TryResolveUpgradeName(text, out ShipUpgradeId resolved) && resolved == expected,
                    "'" + text + "' must resolve to " + expected + ".");
            }

            foreach (string text in new[]
                     {
                         null, string.Empty, "   ", "1", "3", "+1", "0x1",
                         "WiderShip, TwoStoryShip", "WiderShip,TwoStoryShip", "Wider Ship", "NotAnUpgrade",
                     })
            {
                Assert(!RefitPurchaseRules.TryResolveUpgradeName(text, out _),
                    "'" + (text ?? "<null>") + "' must not resolve to any upgrade.");
            }

            Assert(ShipUpgradeCatalog.TryGet(ShipUpgradeId.TwoStoryShip, out ShipUpgradeDefinition twoStory),
                "the shipped 2-Story Ship refit must be available.");
            using var catalog = ShipUpgradeCatalog.OverrideForTests(twoStory, TestUpgrade(Sequential, 3));
            Assert(!RefitPurchaseRules.TryResolveUpgradeName("WiderShip", out _),
                "an enum name the host catalogue does not hold must not resolve.");
            Assert(!RefitPurchaseRules.TryResolveUpgradeName("90", out _),
                "a catalogue id with no enum member must not resolve from its number.");
            Assert(RefitPurchaseRules.TryResolveUpgradeName("twostoryship", out ShipUpgradeId held) && held == ShipUpgradeId.TwoStoryShip,
                "an enum name the host catalogue holds must still resolve.");
        }

        // Offered through the broker: a granted action answers Granted on every replay without
        // a second grant (each grant adds another level), keyed by the action ID alone.
        private static void GrantedActionIsNeverGrantedTwice()
        {
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();
            try
            {
                var fake = new FakeGrant();
                Assert(QuotaRewardBroker.RegisterProvider(fake.Provider()),
                    "the ship_upgrade provider must register with the broker.");

                Equal(QuotaRewardResult.Granted, QuotaRewardBroker.Offer(UpgradeAction("q1:ship_upgrade")),
                    "a granted upgrade must answer Granted through the broker.");
                Assert(fake.Targets.SequenceEqual(new[] { "WiderShip" }),
                    "the grant must be asked for the action's target once, got [" + string.Join(", ", fake.Targets) + "].");

                Equal(QuotaRewardResult.Granted, QuotaRewardBroker.Offer(UpgradeAction("q1:ship_upgrade").AsReplay()),
                    "a replay of a granted action must answer Granted.");
                Equal(QuotaRewardResult.Granted, QuotaRewardBroker.Offer(UpgradeAction("q1:ship_upgrade", "TwoStoryShip")),
                    "a re-offer of a granted action with another target is the same payout.");
                Equal(1, fake.Calls, "a granted action must never be granted a second level.");

                Equal(QuotaRewardResult.Granted, QuotaRewardBroker.Offer(UpgradeAction("q2:ship_upgrade")),
                    "a different action must be granted on its own.");
                Equal(2, fake.Calls, "a different action must ask for its own grant.");
            }
            finally
            {
                QuotaRewardBroker.ResetForTests();
                ModuleCapabilityRegistry.ResetForTests();
            }
        }

        // AlreadyOwned is the right owner with nothing to add: NoHeadroom, which keeps the
        // action owed, and is not remembered as granted.
        private static void AlreadyOwnedIsNoHeadroomAndStaysOwed()
        {
            var fake = new FakeGrant { Answer = ShipUpgradeGrantResult.AlreadyOwned };
            ShipUpgradeRewardProvider provider = fake.Provider();

            QuotaRewardResult result = provider.TryGrant(UpgradeAction("q1:ship_upgrade"));
            Equal(QuotaRewardResult.NoHeadroom, result, "AlreadyOwned must answer NoHeadroom.");
            Assert(!QuotaRewardOutcome.Consumes(result), "AlreadyOwned must leave the action owed.");

            Equal(QuotaRewardResult.NoHeadroom, provider.TryGrant(UpgradeAction("q1:ship_upgrade")),
                "a repeat of an AlreadyOwned action must ask again.");
            Equal(2, fake.Calls, "an AlreadyOwned action must not be remembered as granted.");

            fake.Answer = ShipUpgradeGrantResult.Granted;
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")),
                "once a level can be added the owed action must be granted.");
            Equal(3, fake.Calls, "the owed action must be granted by a real grant.");
        }

        // Every verdict but Granted and AlreadyOwned - including any added later - defers:
        // the action stays owed and the next offer asks again.
        private static void RefusedGrantsDeferAndStayOwed()
        {
            var fake = new FakeGrant();
            ShipUpgradeRewardProvider provider = fake.Provider();
            int expectedCalls = 0;
            foreach (ShipUpgradeGrantResult refusal in Enum.GetValues(typeof(ShipUpgradeGrantResult)))
            {
                if (refusal == ShipUpgradeGrantResult.Granted || refusal == ShipUpgradeGrantResult.AlreadyOwned)
                    continue;

                fake.Answer = refusal;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Equal(QuotaRewardResult.Deferred, provider.TryGrant(UpgradeAction("q1:ship_upgrade")),
                        refusal + " must answer Deferred.");
                    expectedCalls++;
                    Equal(expectedCalls, fake.Calls, refusal + " must not be remembered as granted.");
                }
            }

            fake.Answer = ShipUpgradeGrantResult.Granted;
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")),
                "a deferred action must be granted once the host can grant it.");
        }

        // A blank target or an amount other than one level is a configuration error: deferred,
        // warned about once per action, and never granted - not even a guessed level.
        private static void MalformedActionsDeferWithoutGranting()
        {
            ModuleDiagnostics.ResetForTests();
            var warnings = new List<string>();
            ModuleDiagnostics.WarningSink = warnings.Add;
            try
            {
                var fake = new FakeGrant();
                ShipUpgradeRewardProvider provider = fake.Provider();
                foreach ((string actionId, string target, double amount) in new[]
                         {
                             ("q1:blank", string.Empty, 1d),
                             ("q1:spaces", "   ", 1d),
                             ("q1:two", "WiderShip", 2d),
                             ("q1:half", "WiderShip", 0.5d),
                             ("q1:infinite", "WiderShip", double.PositiveInfinity),
                         })
                {
                    Equal(QuotaRewardResult.Deferred, provider.TryGrant(UpgradeAction(actionId, target, amount)),
                        actionId + " (target '" + target + "', amount " + amount + ") must answer Deferred.");
                }

                Equal(0, fake.Calls, "a malformed action must never reach the grant.");
                Equal(5, warnings.Count, "each malformed action must be warned about.");

                Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:fraction", "WiderShip", 1.5d)),
                    "an amount that rounds toward zero to one level must be granted.");
                Equal(1, fake.Calls, "a one-level amount must ask for exactly one grant.");
            }
            finally
            {
                ModuleDiagnostics.ResetForTests();
            }
        }

        // A new host session or run reset moves the generation: q1 of the next run is a new
        // payout and must be granted, not answered from the previous run's record.
        private static void NewSessionGenerationGrantsAgain()
        {
            var fake = new FakeGrant { Generation = 1 };
            ShipUpgradeRewardProvider provider = fake.Provider();

            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "the first run's q1 must be granted.");
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "a replay in the same run must answer Granted.");
            Equal(1, fake.Calls, "a replay in the same run must not grant again.");

            fake.Generation = 2;
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "the next run's q1 must be granted.");
            Equal(2, fake.Calls, "a new generation must ask for a real grant.");
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "a replay in the next run must answer Granted.");
            Equal(2, fake.Calls, "a replay in the next run must not grant again.");
        }

        // The host grant loads the save first, which moves the generation inside the call. The
        // action belongs to the generation it was granted in; recorded under the stale one, its
        // replay would be granted a second level.
        private static void SaveLoadDuringTheGrantKeepsTheRecord()
        {
            var fake = new FakeGrant { Generation = 5 };
            fake.DuringGrant = () => fake.Generation++;
            ShipUpgradeRewardProvider provider = fake.Provider();

            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "the first offer must be granted.");
            fake.DuringGrant = null;
            Equal(QuotaRewardResult.Granted, provider.TryGrant(UpgradeAction("q1:ship_upgrade")), "the replay must answer Granted.");
            Equal(1, fake.Calls, "a save load inside the grant must not let the replay grant a second level.");
        }

        // A granted layout level is only queued: the host snapshot carries it to a late joiner
        // with the layout still unbuilt and due, and the next lever pull runs the refit. A grant
        // stacked on a built layout queues the combined one the same way.
        private static void GrantedLayoutQueuesForTheLeverAndReachesLateJoiners()
        {
            var host = new RefitLedger();
            ShipLayoutType applied = ShipLayoutType.Vanilla;
            IReadOnlyList<RefitOffer> offers = RefitPurchaseRules.BuildOffers(_ => true, _ => true, _ => 500);

            Equal(ShipUpgradeGrantResult.Granted, GrantLayout(ShipUpgradeId.WiderShip),
                "an unowned Wider Ship refit must be granted.");
            ShipLayoutType target = host.ComputeLayout(widerInstalled: true, twoStoryInstalled: true);
            Equal(ShipLayoutType.Wider, target, "the granted level must make Wider the host's target layout.");
            bool due = RefitLayoutRules.IsRefitDue(applied, target, ShipLayoutType.Vanilla);
            Assert(due, "the granted layout must be due, not applied.");

            var client = new RefitLedger();
            var sync = new RefitJoinSync();
            Assert(sync.ShouldRequest(0f), "a late joiner must ask the host for its refit state.");
            int[] answer = RefitStateMessage.FromHost(host, offers, applied, target, false, due).ToWire();
            Assert(RefitStateMessage.TryFromWire(answer, out RefitStateMessage message),
                "the host's answer to the late joiner must decode.");
            client.ReplaceWith(message.Owned);
            sync.OnHostState();
            Equal(1, client.LevelOf(ShipUpgradeId.WiderShip), "the late joiner must hold the granted level.");
            Equal(ShipLayoutType.Vanilla, message.Applied, "the late joiner must see the granted layout still unbuilt.");
            Equal(ShipLayoutType.Wider, message.Target, "the late joiner must see the granted layout as the target.");
            Assert(message.RefitDue && !message.RefitActive, "the late joiner must see the refit queued, not running.");

            Equal(LeverStartDecision.BeginRefit, PullLever(due),
                "the next start-lever pull must run the granted refit.");
            Equal(ShipUpgradeGrantResult.AlreadyOwned, GrantLayout(ShipUpgradeId.WiderShip),
                "a second Wider Ship grant must add nothing.");

            // The lever refit built Wider; a 2-Story grant now queues the combined layout.
            applied = ShipLayoutType.Wider;
            Equal(ShipUpgradeGrantResult.Granted, GrantLayout(ShipUpgradeId.TwoStoryShip),
                "an unowned 2-Story Ship refit must be granted on a built Wider ship.");
            target = host.ComputeLayout(widerInstalled: true, twoStoryInstalled: true);
            Equal(ShipLayoutType.WiderAndTwoStory, target, "the stacked grant must target the combined layout.");
            due = RefitLayoutRules.IsRefitDue(applied, target, ShipLayoutType.Vanilla);
            Equal(LeverStartDecision.BeginRefit, PullLever(due),
                "the next pull must run the stacked refit, not depart on the built layout.");

            ShipUpgradeGrantResult GrantLayout(ShipUpgradeId id)
            {
                ShipUpgradeGrantResult result = RefitPurchaseRules.EvaluateGrant(
                    new RefitGrantContext(id, true, true, true, true, host.LevelOf(id)), out int level);
                if (result == ShipUpgradeGrantResult.Granted)
                    Assert(host.SetLevel(id, level), "the host ledger must take granted level " + level + " of " + id + ".");
                return result;
            }

            static LeverStartDecision PullLever(bool refitDue) => RefitDepartureRules.Decide(
                isServer: true, inOrbit: true, vanillaWouldStart: true, refitActive: false, refitDue: refitDue);
        }

        private static List<int> GrantUntilRefused(ShipUpgradeId id, RefitLedger ledger, out ShipUpgradeGrantResult last)
        {
            var granted = new List<int>();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                last = EvaluateAt(id, ledger.LevelOf(id), out int level);
                if (last != ShipUpgradeGrantResult.Granted)
                {
                    Equal(0, level, "a refused grant must name no level.");
                    return granted;
                }

                Assert(ledger.SetLevel(id, level), "the ledger must take granted level " + level + ".");
                granted.Add(level);
            }

            throw new InvalidOperationException("grants of " + id + " never stopped.");
        }

        private static ShipUpgradeGrantResult EvaluateAt(ShipUpgradeId id, int currentLevel, out int grantLevel) =>
            RefitPurchaseRules.EvaluateGrant(
                new RefitGrantContext(id, enabled: true, quotaUnlocked: true, inOrbit: true, modInstalled: true, currentLevel),
                out grantLevel);

        private static QuotaRewardGrant UpgradeAction(string actionId, string target = "WiderShip", double amount = 1d) =>
            new QuotaRewardGrant(QuotaRewardKinds.ShipUpgrade, actionId, 1, amount, false, target);

        private static ShipUpgradeDefinition TestUpgrade(ShipUpgradeId id, int maxLevel, bool selectableLevels = false)
        {
            return new ShipUpgradeDefinition(
                id, "TEST REFIT", "Regression refit.", string.Empty, "T", "Test Refit", 400,
                maxLevel: maxLevel, selectableLevels: selectableLevels);
        }

        // The host grant, answering a set verdict; DuringGrant runs inside the call, where the
        // real grant loads the host save.
        private sealed class FakeGrant
        {
            public ShipUpgradeGrantResult Answer = ShipUpgradeGrantResult.Granted;
            public int Generation;
            public Action DuringGrant;
            public readonly List<string> Targets = new List<string>();

            public int Calls => Targets.Count;

            public ShipUpgradeRewardProvider Provider() => new ShipUpgradeRewardProvider(Grant, () => Generation);

            private ShipUpgradeGrantResult Grant(string target)
            {
                Targets.Add(target);
                DuringGrant?.Invoke();
                return Answer;
            }
        }

        private static int RunRow(string row, Action check)
        {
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
