using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.Takeover;

namespace Y4NGZCompany.Tests.QuotaRewardOrderingRegression
{
    // Mirrors ShipSystemsController's fuel arithmetic: the rollover postfix refills to
    // capacity first, then the milestone grant adds into whatever headroom is left, and
    // AddFuel returns what it actually added (0 when clamped at capacity).
    internal sealed class FakeFuelTank
    {
        internal float Capacity = 100f;
        internal float Fuel = 100f;
        internal bool SystemEnabled = true;
        internal int AddFuelCalls;

        internal void ResetFuelForQuota()
        {
            Fuel = Capacity;
        }

        internal float AddFuel(float amount)
        {
            AddFuelCalls++;
            if (!SystemEnabled || amount <= 0f) return 0f;
            float before = Fuel;
            Fuel = Math.Min(Capacity, Fuel + amount);
            return Fuel - before;
        }
    }

    internal static class Program
    {
        private const float MilestoneFuel = 25f;

        private static int Main()
        {
            TestFullTankRolloverDefersInsteadOfConsumingTheSlot();
            TestLaterRolloverWithHeadroomGrantsTheDeferredMilestone();
            TestFuelSystemDisabledNeverCallsTheProviderAndStaysOwed();
            TestRepeatedRewardPassesGrantExactlyOnce();
            TestPoisonedLedgerHealsOnceAndThenPays();
            TestDeferredRewardsRetryWithTheRetryConfigOff();
            TestRolloverDedupSuppressesTheSecondHookOnly();
            TestUnchangedRetryPassPerformsNoSave();
            TestLedgerSerializationIsBackwardCompatible();
            TestPaidAndDeferredStatesAreDistinct();
            TestSourceContracts();
            Console.WriteLine("Quota reward ordering regression tests passed.");
            return 0;
        }

        // One rollover: refill (Priority.First postfix) then milestone grant (Priority.Normal).
        private static QuotaRewardOutcome Rollover(FakeFuelTank tank, ISet<string> ledger, int quota)
        {
            tank.ResetFuelForQuota();
            return GrantFuelMilestone(tank, ledger, quota);
        }

        private static QuotaRewardOutcome GrantFuelMilestone(FakeFuelTank tank, ISet<string> ledger, int quota)
        {
            return QuotaRewardLedger.Apply(
                ledger,
                QuotaRewardLedger.RewardId(quota, "fuel"),
                MilestoneFuel,
                tank.SystemEnabled,
                amount => tank.AddFuel(amount) > 0f);
        }

        private static void TestFullTankRolloverDefersInsteadOfConsumingTheSlot()
        {
            var tank = new FakeFuelTank();
            var ledger = NewLedger();

            QuotaRewardOutcome outcome = Rollover(tank, ledger, 1);

            Assert(outcome == QuotaRewardOutcome.Deferred, "A full tank must defer the fuel milestone.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, "q1:fuel"), "A full-tank rollover must not mark the fuel milestone paid.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q1:fuel"), "A full-tank rollover must record the fuel milestone as deferred.");
            Assert(Math.Abs(tank.Fuel - tank.Capacity) < 0.001f, "The tank stays at capacity when nothing could be granted.");
        }

        private static void TestLaterRolloverWithHeadroomGrantsTheDeferredMilestone()
        {
            var tank = new FakeFuelTank();
            var ledger = NewLedger();

            Rollover(tank, ledger, 1);
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q1:fuel"), "Precondition: the milestone is deferred.");

            // Fuel is spent on routes, then the retry pass runs before the next refill.
            tank.Capacity = 100f;
            tank.Fuel = 40f;
            QuotaRewardOutcome retry = GrantFuelMilestone(tank, ledger, 1);

            Assert(retry == QuotaRewardOutcome.Granted, "Headroom must let the deferred milestone land.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q1:fuel"), "A granted milestone must be ledgered as paid.");
            Assert(!QuotaRewardLedger.IsDeferred(ledger, "q1:fuel"), "Paying a deferred milestone clears its deferred marker.");
            Assert(!ledger.Contains("q1:fuel" + QuotaRewardLedger.DeferredSuffix), "The deferred marker must be removed from the ledger.");
            Assert(Math.Abs(tank.Fuel - 65f) < 0.001f, "The milestone fuel must actually reach the tank.");
        }

        private static void TestFuelSystemDisabledNeverCallsTheProviderAndStaysOwed()
        {
            var tank = new FakeFuelTank { SystemEnabled = false, Fuel = 10f };
            var ledger = NewLedger();

            QuotaRewardOutcome outcome = GrantFuelMilestone(tank, ledger, 3);

            Assert(outcome == QuotaRewardOutcome.Deferred, "A disabled fuel system defers the milestone.");
            Assert(tank.AddFuelCalls == 0, "The grant must not be attempted while the fuel system is disabled.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, "q3:fuel"), "A disabled fuel system must never mark the milestone paid.");

            tank.SystemEnabled = true;
            QuotaRewardOutcome afterEnable = GrantFuelMilestone(tank, ledger, 3);
            Assert(afterEnable == QuotaRewardOutcome.Granted, "Re-enabling fuel must pay out the milestone already passed.");
            Assert(Math.Abs(tank.Fuel - 35f) < 0.001f, "The milestone fuel must land once the system is enabled.");
        }

        // Ledger-level idempotency: whatever fires the reward pass, one milestone pays once.
        private static void TestRepeatedRewardPassesGrantExactlyOnce()
        {
            var tank = new FakeFuelTank { Fuel = 0f };
            var ledger = NewLedger();

            QuotaRewardOutcome first = GrantFuelMilestone(tank, ledger, 2);
            QuotaRewardOutcome second = GrantFuelMilestone(tank, ledger, 2);

            Assert(first == QuotaRewardOutcome.Granted, "The first hook grants the milestone.");
            Assert(second == QuotaRewardOutcome.AlreadyPaid, "A duplicate hook must be a no-op.");
            Assert(tank.AddFuelCalls == 1, "A duplicate hook must not attempt a second grant.");
            Assert(Math.Abs(tank.Fuel - MilestoneFuel) < 0.001f, "A duplicate hook must not double the granted fuel.");

            int credited = 0;
            for (int fire = 0; fire < 3; fire++)
                QuotaRewardLedger.Apply(ledger, QuotaRewardLedger.RewardId(2, "credits"), 500f, true, _ => { credited++; return true; });
            Assert(credited == 1, "Repeated credit grants for one milestone must apply exactly once.");
        }

        private static void TestPoisonedLedgerHealsOnceAndThenPays()
        {
            // A ledger written by the old >= 0f predicate: every fuel milestone reads as paid
            // although the refill meant nothing was ever granted.
            var ledger = Parse("q1:credits;q1:fuel;q2:fuel;q2:tokens");

            Assert(QuotaRewardLedger.HealFalsePaidFuelRewards(ledger), "A ledger without the heal marker must be healed.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, "q1:fuel"), "A false-paid fuel milestone must stop reading as paid.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q1:fuel"), "A healed fuel milestone becomes deferred.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q2:fuel"), "Every false-paid fuel milestone is healed.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q1:credits") && QuotaRewardLedger.IsPaid(ledger, "q2:tokens"),
                "Healing must not disturb credit or token rewards.");
            Assert(ledger.Contains(QuotaRewardLedger.FuelHealMarker), "Healing records its marker token.");

            string serialized = Serialize(ledger);
            var reloaded = Parse(serialized);
            Assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(reloaded), "A second load must be a no-op.");
            Assert(Serialize(reloaded) == serialized, "A second load must not modify the healed ledger.");

            // The healed milestone now pays out the first time there is headroom.
            var tank = new FakeFuelTank { Fuel = 50f };
            QuotaRewardOutcome outcome = GrantFuelMilestone(tank, reloaded, 1);
            Assert(outcome == QuotaRewardOutcome.Granted, "A healed fuel milestone grants once headroom exists.");
            Assert(Math.Abs(tank.Fuel - 75f) < 0.001f, "The healed milestone fuel must reach the tank.");
            Assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(reloaded), "Paying a healed milestone must not re-trigger healing.");
            Assert(QuotaRewardLedger.IsPaid(reloaded, "q1:fuel"), "Once genuinely granted, the milestone is paid for good.");
        }

        private static void TestDeferredRewardsRetryWithTheRetryConfigOff()
        {
            var ledger = NewLedger();
            Assert(!QuotaRewardLedger.ShouldRetryRewards(false, ledger),
                "With no deferred rewards and the retry config off, no retry pass is needed.");
            Assert(QuotaRewardLedger.ShouldRetryRewards(true, ledger), "The retry config still drives the optional retry pass.");

            var tank = new FakeFuelTank();
            Rollover(tank, ledger, 5);
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q5:fuel"), "Precondition: the full-tank milestone deferred.");
            Assert(QuotaRewardLedger.ShouldRetryRewards(false, ledger),
                "A deferred reward must retry even with RetryPendingOptionalRewards off.");

            tank.Fuel = 30f;
            Assert(GrantFuelMilestone(tank, ledger, 5) == QuotaRewardOutcome.Granted,
                "The retry pass must grant the deferred milestone once headroom exists.");
            Assert(!QuotaRewardLedger.ShouldRetryRewards(false, ledger),
                "With nothing owed and the retry config off, the pass goes quiet again.");
        }

        private static void TestRolloverDedupSuppressesTheSecondHookOnly()
        {
            var dedup = new QuotaRolloverDedup();
            string rollover = QuotaRolloverDedup.BuildKey("SaveFile1", 3);

            Assert(dedup.TryClaim(rollover), "The first hook of a rollover owns its side effects.");
            Assert(!dedup.TryClaim(rollover), "The host's second hook for the same rollover is suppressed.");
            Assert(!dedup.TryClaim(rollover), "Any further duplicate stays suppressed.");

            Assert(dedup.TryClaim(QuotaRolloverDedup.BuildKey("SaveFile1", 4)), "The next rollover is a new key.");
            Assert(dedup.TryClaim(QuotaRolloverDedup.BuildKey("SaveFile2", 4)), "A different save file is a new key.");
            Assert(QuotaRolloverDedup.BuildKey("SaveFile1", 3) != QuotaRolloverDedup.BuildKey("SaveFile1", 4),
                "The key must change with timesFulfilledQuota.");
            Assert(QuotaRolloverDedup.BuildKey("SaveFile1", 3) != QuotaRolloverDedup.BuildKey("SaveFile2", 3),
                "The key must change with the save file name.");
            Assert(QuotaRolloverDedup.BuildKey(null, 1) == QuotaRolloverDedup.BuildKey(string.Empty, 1),
                "An unnamed save normalizes to one key.");

            dedup.Reset();
            Assert(dedup.TryClaim(QuotaRolloverDedup.BuildKey("SaveFile2", 4)),
                "Reset (disconnect / save reset) must clear the guard.");

            // A key that could not be computed must fail open, never latch.
            var failOpen = new QuotaRolloverDedup();
            Assert(failOpen.TryClaim(null), "An uncomputable key must not suppress the rollover.");
            Assert(failOpen.TryClaim(null), "Repeated uncomputable keys must keep failing open.");
            Assert(failOpen.TryClaim(QuotaRolloverDedup.BuildKey("SaveFile1", 1)),
                "A failed key must not poison the guard for later rollovers.");
        }

        // Mirrors ApplyRewardsThroughQuota: one pass over the milestone rewards, saved only
        // when the ledger actually moved.
        private static bool RewardPass(FakeFuelTank tank, ISet<string> ledger, int quota, ref int saves)
        {
            bool dirty = false;
            QuotaRewardLedger.Apply(ledger, QuotaRewardLedger.RewardId(quota, "fuel"), MilestoneFuel,
                tank.SystemEnabled, amount => tank.AddFuel(amount) > 0f, out bool fuelChanged);
            dirty |= fuelChanged;
            QuotaRewardLedger.Apply(ledger, QuotaRewardLedger.RewardId(quota, "credits"), 500f, true,
                _ => true, out bool creditsChanged);
            dirty |= creditsChanged;
            if (dirty) saves++;
            return dirty;
        }

        private static void TestUnchangedRetryPassPerformsNoSave()
        {
            var tank = new FakeFuelTank();
            var ledger = NewLedger();
            int saves = 0;

            // First pass on a full tank: credits land, fuel defers — both are changes.
            tank.ResetFuelForQuota();
            Assert(RewardPass(tank, ledger, 6, ref saves), "The first reward pass changes the ledger.");
            Assert(saves == 1, "The first reward pass saves once.");

            // Steady state: credits are paid, fuel is already deferred and still ungrantable.
            for (int pass = 0; pass < 5; pass++)
            {
                tank.ResetFuelForQuota();
                Assert(!RewardPass(tank, ledger, 6, ref saves), "A retry pass that changes nothing must not dirty the ledger.");
            }
            Assert(saves == 1, "A steady-state retry pass must perform no save.");

            // Headroom appears: the deferred milestone lands and that pass saves once.
            tank.Fuel = 10f;
            Assert(RewardPass(tank, ledger, 6, ref saves), "Granting a deferred reward is a ledger change.");
            Assert(saves == 2, "A pass that grants something saves exactly once.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q6:fuel"), "The granted milestone is now paid.");

            tank.Fuel = 10f;
            Assert(!RewardPass(tank, ledger, 6, ref saves), "With everything paid, later passes are read-only.");
            Assert(saves == 2, "No further saves once every reward is settled.");

            // A newly deferred reward is a change exactly once, not on every later pass.
            var second = NewLedger();
            QuotaRewardLedger.Apply(second, "q7:fuel", MilestoneFuel, false, _ => true, out bool firstDefer);
            QuotaRewardLedger.Apply(second, "q7:fuel", MilestoneFuel, false, _ => true, out bool secondDefer);
            Assert(firstDefer, "Recording a deferral is a ledger change.");
            Assert(!secondDefer, "Re-deferring an already deferred reward is not a change.");
        }

        private static void TestLedgerSerializationIsBackwardCompatible()
        {
            // v1 ledger data: paid ids only, joined with ';'.
            var ledger = Parse("q1:credits;q2:tokens");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q1:credits"), "Existing paid entries must still read as paid.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q2:tokens"), "Existing paid entries must still read as paid.");
            Assert(!QuotaRewardLedger.IsDeferred(ledger, "q1:credits"), "A paid entry is never deferred.");

            QuotaRewardLedger.Apply(ledger, "q3:fuel", 25f, true, _ => false);
            string serialized = Serialize(ledger);
            Assert(serialized.Contains("q3:fuel" + QuotaRewardLedger.DeferredSuffix), "The deferred marker must round-trip through the save string.");
            Assert(!serialized.Split(';').Contains("q3:fuel"), "A deferred reward must not be serialized as a paid id.");

            // An older build only tests for the bare id, so it sees the reward as unpaid
            // and re-grants it, which is the correct behaviour for a reward never granted.
            var reloaded = Parse(serialized);
            Assert(!reloaded.Contains("q3:fuel"), "An old build must read a deferred reward as unpaid.");
            Assert(reloaded.Contains("q1:credits") && reloaded.Contains("q2:tokens"), "Old paid entries survive the round trip.");
        }

        private static void TestPaidAndDeferredStatesAreDistinct()
        {
            var ledger = NewLedger();
            Assert(QuotaRewardLedger.RewardId(4, "fuel") == "q4:fuel", "Reward ids must keep their stable format.");
            Assert(QuotaRewardLedger.DeferredId("q4:fuel") == "q4:fuel:deferred", "Deferred ids must keep their stable format.");
            Assert(QuotaRewardLedger.Apply(ledger, "q4:fuel", 0f, true, _ => true) == QuotaRewardOutcome.NotConfigured,
                "A zero-amount reward is not configured and must not touch the ledger.");
            Assert(ledger.Count == 0, "A zero-amount reward must leave the ledger untouched.");
        }

        // These are ordering and predicate facts that cannot be exercised without Unity and
        // Harmony, so they are asserted against the source text instead.
        private static void TestSourceContracts()
        {
            string root = FindRepositoryRoot();

            string registry = ReadSource(root, "src", "Y4NGZMonitorTakeover", "Core", "QuotaProgressionRegistry.cs");

            // #611 task 1.3 moved the fuel grant itself out of the milestone owner and behind
            // the Y4NGZCore reward-provider contract, so the predicate this pins now lives with
            // Ship Systems. The rule it pins is unchanged and is what matters: fuel counts as
            // granted only when AddFuel returned more than zero. Checking the old file for a
            // call it no longer contains would pass vacuously the moment the expression moved
            // again, so it is followed rather than relaxed.
            string fuelProvider = ReadSource(
                root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "ShipSystemsModuleProviders.cs");
            string fuelGrant = SingleLineContaining(fuelProvider, "added > 0f", "the ship-fuel grant predicate");
            Assert(fuelGrant.Contains("QuotaRewardResult.Granted"),
                "The ship-fuel provider must report Granted only when AddFuel returned more than zero.");
            Assert(fuelGrant.Contains("QuotaRewardResult.NoHeadroom"),
                "A full tank must report NoHeadroom, which does not consume the ledger action.");
            Assert(!fuelProvider.Contains(">= 0f"), "The old >= 0f fuel success predicate must be gone.");
            Assert(fuelProvider.Contains("QuotaRewardResult.Deferred"),
                "A disabled or unspawned fuel system must defer rather than consume the milestone.");

            Assert(registry.Contains("QuotaRewardLedger.Apply"), "The registry must route rewards through the ledger policy.");
            // The ledger action IDs are save-persisted; the Y4NGZCore reward kind is not the
            // same string, and conflating them would orphan every qN:fuel entry ever written.
            Assert(registry.Contains("FuelLedgerKind = \"fuel\""),
                "The ship-fuel ledger kind must stay the literal 'fuel' that existing saves contain.");
            Assert(registry.Contains("QuotaRewardOutcome.Consumes("),
                "The offer result must reach the ledger through the Consumes rule, not an enum compare.");
            Assert(registry.Contains("QuotaRewardLedger.HealFalsePaidFuelRewards"), "Ledger load must heal false-paid fuel milestones.");
            Assert(registry.Contains("QuotaRewardLedger.ShouldRetryRewards"), "The retry pass must run deferred rewards unconditionally.");
            Assert(SingleLineContaining(registry, "if (dirty) SaveLedger", "the reward-pass save").Length > 0,
                "The reward pass must only save when the ledger changed.");
            // A failed ES3 read yields an empty set, which must never be healed and written back
            // over real reward history.
            Assert(SingleLineContaining(registry, "HealFalsePaidFuelRewards", "the heal call").Contains("!loadFailed &&"),
                "The heal must be skipped when the ledger failed to load.");

            // #666: the rollover postfix split with the plugin — the fuel refill stayed in
            // Ship Systems (now parameterless), the vote-arming half moved to Terminal +
            // Upgrades' CommandPatches. Both must stay at Priority.First, ahead of the
            // milestone grants at Priority.Normal.
            string layout = ReadSource(root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "Patches.cs");
            AssertPostfixPriority(layout, "OnSetNewProfitQuota()", "Priority.First", "ship-systems rollover refill");
            string commandLayout = ReadSource(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "CommandPatches.cs");
            AssertPostfixPriority(commandLayout, "OnSetNewProfitQuota(bool __state)", "Priority.First", "terminal-upgrades vote arming");

            string takeover = ReadSource(root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "Patches.cs");

            // #612 task 1.4 item (a): the takeover's host leg used to be a second postfix on
            // TimeOfDay.SetNewProfitQuota at Priority.Normal, sitting on the same vanilla method
            // as QuotaRolloverPublisher's publish. Two host-authoritative rollover detectors on
            // one method is a duplicate the DLL split must not carry into two assemblies, so the
            // host leg is a subscriber to the single QuotaRolloverFinalized event now. These
            // three assertions are the convergence: no patch, one subscription, and the
            // subscription still funnels through the same dedup as the client leg.
            Assert(!takeover.Contains("[HarmonyPatch(typeof(TimeOfDay), \"SetNewProfitQuota\")]"),
                "The takeover must not patch TimeOfDay.SetNewProfitQuota. That method already "
                + "carries the one host-authoritative rollover publish; a second detector on it "
                + "is the duplicate #612 task 1.4 converged away.");
            Assert(takeover.Contains("QuotaRolloverNotifications.QuotaRolloverFinalized += OnQuotaRolloverFinalized"),
                "The takeover's host leg must subscribe to the single QuotaRolloverFinalized event.");

            // The client leg is deliberately NOT converged: QuotaRolloverFinalized is host-only
            // and not networked, so this postfix is the only thing that gives a non-host peer the
            // takeover, Mask Man and finale flags. Deleting it would silently remove all three
            // for every client in the lobby, and nothing in a host-only test would notice.
            Assert(takeover.Contains("[HarmonyPatch(typeof(TimeOfDay), \"SyncNewProfitQuotaClientRpc\")]"),
                "The client-sync rollover postfix must stay: it is the only peer coverage there is.");

            Assert(takeover.Contains("HandleQuotaRollover(\"server\")") && takeover.Contains("HandleQuotaRollover(\"client\")"),
                "Both quota legs must funnel into the deduplicated rollover handler.");
            Assert(takeover.Contains("RolloverDedup.TryClaim(key)"), "The rollover handler must gate on the dedup guard.");
            Assert(takeover.Contains("key = null;"), "An uncomputable rollover key must fail open, not latch a placeholder.");

            string contracts = ReadSource(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractPatches.cs");
            AssertPostfixPriority(contracts, "Postfix(TimeOfDay __instance)", "Priority.Last", "quota-overhaul rewrite");
        }

        // Anchored on the attribute pair immediately preceding the method, so an unrelated
        // attribute elsewhere in the file cannot satisfy the assertion.
        private static void AssertPostfixPriority(string source, string methodSignature, string priority, string label)
        {
            Assert(source.Contains(methodSignature), $"Could not find the {label} hook ({methodSignature}).");
            string pattern =
                @"\[HarmonyPostfix\]\s*\r?\n\s*\[HarmonyPriority\(" + Regex.Escape(priority) + @"\)\]\s*\r?\n\s*" +
                @"(?:private |internal |public )?static void " + Regex.Escape(methodSignature);
            Assert(Regex.IsMatch(source, pattern),
                $"The {label} postfix must declare {priority} directly above its signature so ordering does not depend on module init order.");
        }

        private static string SingleLineContaining(string source, string needle, string label)
        {
            string[] matches = source
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.Contains(needle))
                .ToArray();
            Assert(matches.Length == 1, $"Expected exactly one line for {label}, found {matches.Length}.");
            return matches[0];
        }

        private static HashSet<string> NewLedger() => new HashSet<string>(StringComparer.Ordinal);

        private static HashSet<string> Parse(string raw) => new HashSet<string>(
            (raw ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

        private static string Serialize(IEnumerable<string> ledger) =>
            string.Join(";", ledger.OrderBy(item => item, StringComparer.Ordinal));

        private static string ReadSource(string root, params string[] segments)
        {
            string path = Path.Combine(new[] { root }.Concat(segments).ToArray());
            Assert(File.Exists(path), $"Expected source file '{path}' is missing.");
            return File.ReadAllText(path);
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Y4NGZCompany.slnx")))
                directory = directory.Parent;
            Assert(directory != null, "Could not locate the repository root from the test output directory.");
            return directory.FullName;
        }

        private static void Assert(bool condition, string message)
        {
            if (condition) return;
            Console.Error.WriteLine("FAIL: " + message);
            Environment.Exit(1);
        }
    }
}
