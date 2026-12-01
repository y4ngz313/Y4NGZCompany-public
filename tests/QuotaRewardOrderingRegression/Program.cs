using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.Takeover;
using CoreModules = Y4NGZCore.Modules;
using CoreQuota = Y4NGZCore.Modules.Quota;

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

    // #1741: a reward provider that records every grant it is offered, so the targeted-id rows
    // can see exactly which action ids and targets reached it.
    internal sealed class RecordingProvider : CoreQuota.IQuotaRewardProvider
    {
        internal CoreQuota.QuotaRewardResult Result;
        internal readonly List<CoreQuota.QuotaRewardGrant> Received = new List<CoreQuota.QuotaRewardGrant>();

        internal RecordingProvider(string kind, CoreQuota.QuotaRewardResult result)
        {
            RewardKind = kind;
            Result = result;
        }

        public string RewardKind { get; }

        public CoreQuota.QuotaRewardResult TryGrant(CoreQuota.QuotaRewardGrant grant)
        {
            Received.Add(grant);
            return Result;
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
            TestRolloverDedupSuppressesTheSecondHookOnly();
            TestLedgerSerializationIsBackwardCompatible();
            TestPaidAndDeferredStatesAreDistinct();
            TestTargetedRewardIdsLeaveLegacyIdsUnchanged();
            TestTwoUpgradesInOneQuotaAreBothPaidUnderDistinctIds();
            TestNamedRewardStaysOwedAndRetriesUntilGranted();
            TestExistingDeferredFuelStillRetries();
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
            var ledger = QuotaRewardLedger.Parse("q1:credits;q1:fuel;q2:fuel;q2:tokens");

            Assert(QuotaRewardLedger.HealFalsePaidFuelRewards(ledger), "A ledger without the heal marker must be healed.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, "q1:fuel"), "A false-paid fuel milestone must stop reading as paid.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q1:fuel"), "A healed fuel milestone becomes deferred.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q2:fuel"), "Every false-paid fuel milestone is healed.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q1:credits") && QuotaRewardLedger.IsPaid(ledger, "q2:tokens"),
                "Healing must not disturb credit or token rewards.");
            Assert(ledger.Contains(QuotaRewardLedger.FuelHealMarker), "Healing records its marker token.");

            string serialized = QuotaRewardLedger.Serialize(ledger);
            var reloaded = QuotaRewardLedger.Parse(serialized);
            Assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(reloaded), "A second load must be a no-op.");
            Assert(QuotaRewardLedger.Serialize(reloaded) == serialized, "A second load must not modify the healed ledger.");

            // The healed milestone now pays out the first time there is headroom.
            var tank = new FakeFuelTank { Fuel = 50f };
            QuotaRewardOutcome outcome = GrantFuelMilestone(tank, reloaded, 1);
            Assert(outcome == QuotaRewardOutcome.Granted, "A healed fuel milestone grants once headroom exists.");
            Assert(Math.Abs(tank.Fuel - 75f) < 0.001f, "The healed milestone fuel must reach the tank.");
            Assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(reloaded), "Paying a healed milestone must not re-trigger healing.");
            Assert(QuotaRewardLedger.IsPaid(reloaded, "q1:fuel"), "Once genuinely granted, the milestone is paid for good.");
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

        private static void TestLedgerSerializationIsBackwardCompatible()
        {
            // v1 ledger data: paid ids only, joined with ';'.
            var ledger = QuotaRewardLedger.Parse("q1:credits;q2:tokens");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q1:credits"), "Existing paid entries must still read as paid.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q2:tokens"), "Existing paid entries must still read as paid.");
            Assert(!QuotaRewardLedger.IsDeferred(ledger, "q1:credits"), "A paid entry is never deferred.");

            QuotaRewardLedger.Apply(ledger, "q3:fuel", 25f, true, _ => false);
            string serialized = QuotaRewardLedger.Serialize(ledger);
            Assert(serialized.Contains("q3:fuel" + QuotaRewardLedger.DeferredSuffix), "The deferred marker must round-trip through the save string.");
            Assert(!serialized.Split(';').Contains("q3:fuel"), "A deferred reward must not be serialized as a paid id.");

            // An older build only tests for the bare id, so it sees the reward as unpaid
            // and re-grants it, which is the correct behaviour for a reward never granted.
            var reloaded = QuotaRewardLedger.Parse(serialized);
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

        // ---- #1741: targeted milestone rewards (items, ship upgrades) share the ledger ----
        private static void TestTargetedRewardIdsLeaveLegacyIdsUnchanged()
        {
            Assert(QuotaRewardLedger.RewardId(2, "item", "Shovel") == "q2:item:shovel",
                "A targeted reward id must be qN:kind:<lower-cased target>.");
            Assert(QuotaRewardLedger.RewardId(2, "upgrade", "Signal Translator") == "q2:upgrade:signal translator",
                "A target keeps its spaces; only the case is normalised.");
            Assert(QuotaRewardLedger.RewardId(2, "item", " A:B;C ") == "q2:item:a_b_c",
                "':' and ';' in a target would break the ledger string and must not survive into the id.");
            Assert(QuotaRewardLedger.RewardId(2, "credits") == "q2:credits",
                "The legacy qN:kind id that saves already hold must not change.");
            Assert(QuotaRewardLedger.RewardId(2, "credits", string.Empty) == "q2:credits"
                   && QuotaRewardLedger.RewardId(2, "credits", "  ") == "q2:credits",
                "A blank target must fall back to the legacy id.");
        }

        private static void TestTwoUpgradesInOneQuotaAreBothPaidUnderDistinctIds()
        {
            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
            var provider = new RecordingProvider(CoreQuota.QuotaRewardKinds.ShipUpgrade, CoreQuota.QuotaRewardResult.Granted);
            CoreQuota.QuotaRewardBroker.RegisterProvider(provider);
            var ledger = NewLedger();

            QuotaRewardLedger.OfferMilestoneGrants(ledger, 2, null, new[] { "Teleporter", "Signal Translator" }, out bool changed);

            Assert(changed, "Paying two upgrades must change the ledger.");
            Assert(provider.Received.Count == 2 && provider.Received[0].ActionId != provider.Received[1].ActionId,
                "Two upgrades in one quota must be offered under distinct action ids.");
            Assert(QuotaRewardLedger.IsPaid(ledger, "q2:upgrade:teleporter") && QuotaRewardLedger.IsPaid(ledger, "q2:upgrade:signal translator"),
                "Both upgrades must be ledgered as paid; the second must not read as already paid.");
            Assert(provider.Received[0].TargetId == "Teleporter" && provider.Received[1].TargetId == "Signal Translator"
                   && provider.Received[0].Amount == 1d && provider.Received[1].Amount == 1d,
                "Each upgrade is one level of its own target.");

            QuotaRewardLedger.OfferMilestoneGrants(ledger, 2, null, new[] { "Teleporter", "Signal Translator" }, out bool again);
            Assert(!again && provider.Received.Count == 2, "A second pass must not pay either upgrade twice.");

            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
        }

        private static void TestNamedRewardStaysOwedAndRetriesUntilGranted()
        {
            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
            var provider = new RecordingProvider(CoreQuota.QuotaRewardKinds.NextLandingItem, CoreQuota.QuotaRewardResult.Deferred);
            CoreQuota.QuotaRewardBroker.RegisterProvider(provider);
            var ledger = NewLedger();

            QuotaRewardOutcome owed = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "item", CoreQuota.QuotaRewardKinds.NextLandingItem, 2f, "Shovel", out _, out _, out _);
            Assert(owed == QuotaRewardOutcome.Deferred && ledger.Contains("q2:item:shovel:deferred") && !ledger.Contains("q2:item:shovel"),
                "A deferred item reward must leave a marker under its own id and no paid id.");

            provider.Result = CoreQuota.QuotaRewardResult.Granted;
            QuotaRewardOutcome paid = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "item", CoreQuota.QuotaRewardKinds.NextLandingItem, 2f, "Shovel",
                out bool wasDeferred, out _, out _);
            Assert(paid == QuotaRewardOutcome.Granted && wasDeferred && provider.Received[1].IsReplay
                   && ledger.Contains("q2:item:shovel") && !ledger.Contains("q2:item:shovel:deferred"),
                "The retry must be offered as a replay, pay the item and clear its marker.");

            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
        }

        private static void TestExistingDeferredFuelStillRetries()
        {
            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
            var provider = new RecordingProvider(CoreQuota.QuotaRewardKinds.ShipFuel, CoreQuota.QuotaRewardResult.Granted);
            CoreQuota.QuotaRewardBroker.RegisterProvider(provider);

            // A marker written before #1741: untargeted, so its id is still qN:kind.
            var ledger = QuotaRewardLedger.Parse("q3:fuel:deferred");
            Assert(QuotaRewardLedger.IsDeferred(ledger, "q3:fuel"),
                "An existing q3:fuel:deferred marker must still read as owed.");
            QuotaRewardOutcome outcome = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "fuel", CoreQuota.QuotaRewardKinds.ShipFuel, 25f,
                out bool wasDeferred, out _, out bool changed);
            Assert(outcome == QuotaRewardOutcome.Granted && wasDeferred && changed
                   && ledger.Contains("q3:fuel") && !ledger.Contains("q3:fuel:deferred"),
                "An existing deferred fuel reward must be retried and paid under its old id.");
            Assert(provider.Received.Count == 1 && provider.Received[0].ActionId == "q3:fuel"
                   && provider.Received[0].IsReplay && provider.Received[0].TargetId.Length == 0,
                "The retry must reach the provider as a replay of the untargeted id.");

            CoreModules.ModuleCapabilityRegistry.ResetForTests();
            CoreQuota.QuotaRewardBroker.ResetForTests();
        }

        private static HashSet<string> NewLedger() => new HashSet<string>(StringComparer.Ordinal);

        private static void Assert(bool condition, string message)
        {
            if (condition) return;
            Console.Error.WriteLine("FAIL: " + message);
            Environment.Exit(1);
        }
    }
}
