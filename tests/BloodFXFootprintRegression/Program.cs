using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXFootprintRegression
{
    /// <summary>
    /// #1301 bloody footprints: owner contamination, the owner step rules, the pool registry, the
    /// print budget and timed fade, the host token bucket and ring, and the Footprint and
    /// FootprintSnapshot codecs, executed against the production sources linked by the csproj.
    /// </summary>
    internal static class Program
    {
        private const int StepsFromWound = 8;
        private const int StepsFromPool = 14;
        private const double Lifetime = 45.0;

        private static readonly BloodFXOwnerStepState Walking = State();

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            // Contamination and the owner step rules.
            Run("wound gives finite prints then stops", WoundGivesFinitePrints);
            Run("pool pickup: wet picks up, dry and removed do not", PoolPickupWetDryRemoved);
            Run("pool pickup needs the same floor and the pool's own frame", PoolPickupNeedsFloorAndFrame);
            Run("prints never replenish the trail", PrintsNeverReplenish);
            Run("a trail fades from full to its last print and a refill restarts it", TrailIntensityFalls);
            Run("prints alternate strictly left and right", PrintsAlternateStrictly);
            Run("contacts are rejected airborne, on ladders, steep, missed and on actors", ContactRejection);
            Run("prints keep 0.22 s apart", PrintSpacing);

            // Pool registry.
            Run("pool registry keeps 16 pools, oldest out first", PoolRegistryFifoCap);
            Run("pool records carry ages that keep a joiner's wet time", PoolRecordsKeepWetTime);

            // Budget and fade.
            Run("budget bounds live and fading prints together", BudgetCountsLiveAndFading);
            Run("timed fade is independent of budget pressure", FadeIndependentOfBudget);
            Run("fade holds until 60% of the lifetime, then falls linearly", FadeCurve);

            // Host relay.
            Run("token bucket: burst 8, then 5 per second, per sender", TokenBucket);
            Run("ring keeps the newest up to the budget and filters by age", RingBoundAndAge);
            Run("full ring snapshot keeps 16 pools and the newest prints that fit its ceiling", SnapshotBound);

            // Codecs.
            Run("contact codec round-trips every parent kind", ContactRoundTrip);
            Run("contact codec rejects malformed payloads", ContactRejectsMalformed);
            Run("snapshot codec round-trips pools and aged prints", SnapshotRoundTrip);
            Run("snapshot codec rejects malformed payloads", SnapshotRejectsMalformed);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX footprint regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX footprint regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------ contamination and steps

        private static void WoundGivesFinitePrints()
        {
            var owner = new Owner();
            owner.Contamination.Raise(StepsFromWound);

            int printed = 0;
            for (int i = 0; i < 40; i++)
            {
                if (owner.Step(Walking, i * 0.5) == BloodFXStepResult.Printed)
                    printed++;
            }

            Assert(printed == StepsFromWound, $"A wound worth {StepsFromWound} steps left {printed} prints.");
            Assert(owner.Contamination.Steps == 0, "Steps remained after the trail ran out.");
            Assert(owner.Step(Walking, 100.0) == BloodFXStepResult.Clean, "Clean feet still printed.");

            // "Steps After A Wound" = 0 means a wound wets nothing.
            var dry = new Owner();
            dry.Contamination.Raise(0);
            Assert(dry.Step(Walking, 1.0) == BloodFXStepResult.Clean, "A zero-step wound left a print.");
        }

        private static void PoolPickupWetDryRemoved()
        {
            var pools = new BloodFXPoolRegistry<string>();
            var evicted = new List<string>();
            pools.Add("pool", BloodFXPoolParent.World, 10f, 0f, 10f, 0.8f, 0.0, evicted);

            var wet = new Owner(pools);
            wet.Surface.At(10.3f, 0f, 10.2f);
            Assert(wet.Step(Walking, 30.0) == BloodFXStepResult.Printed, "A contact inside a wet pool left no print.");
            Assert(wet.Contamination.Steps == StepsFromPool - 1, $"A wet pool gave {wet.Contamination.Steps + 1} steps, not {StepsFromPool}.");

            var dry = new Owner(pools);
            dry.Surface.At(10.3f, 0f, 10.2f);
            Assert(dry.Step(Walking, BloodFXPoolRegistry.WetSeconds) == BloodFXStepResult.Clean,
                "A pool exactly 120 s old still wet the feet.");
            Assert(dry.Step(Walking, 500.0) == BloodFXStepResult.Clean, "A dry pool wet the feet.");
            Assert(dry.Surface.Probes == 0, "Only dry pools left, yet the ray was cast.");

            var removed = new Owner(pools);
            removed.Surface.At(10.3f, 0f, 10.2f);
            var drained = new List<string>();
            pools.RemoveWhere(visual => visual == "pool", drained);
            Assert(drained.Count == 1 && pools.Count == 0, "Removing the pool did not take it out.");
            Assert(removed.Step(Walking, 30.0) == BloodFXStepResult.Clean, "A removed pool still wet the feet.");
        }

        private static void PoolPickupNeedsFloorAndFrame()
        {
            var pools = new BloodFXPoolRegistry<string>();
            var evicted = new List<string>();
            pools.Add("ship pool", BloodFXPoolParent.Ship, 2f, 0.5f, -3f, 0.8f, 0.0, evicted);
            pools.Add("world pool", BloodFXPoolParent.World, 0f, 0f, 0f, 0.8f, 0.0, evicted);

            var outside = new Owner(pools);
            outside.Surface.At(0.9f, 0f, 0f);
            Assert(outside.Step(Walking, 1.0) == BloodFXStepResult.Clean, "A contact past the pool radius picked up.");

            var upstairs = new Owner(pools);
            upstairs.Surface.At(0f, 1f, 0f);
            Assert(upstairs.Step(Walking, 1.0) == BloodFXStepResult.Clean, "A contact a floor above the pool picked up.");

            var shipWorldOnly = new Owner(pools);
            shipWorldOnly.Surface.At(2f, 0.5f, -3f);
            Assert(shipWorldOnly.Step(Walking, 1.0) == BloodFXStepResult.Clean,
                "World coordinates matched a ship pool without a ship frame.");

            var aboard = new Owner(pools);
            aboard.Surface.At(50f, 3f, 50f).InShip(2.2f, 0.5f, -3.1f);
            Assert(aboard.Step(Walking, 1.0) == BloodFXStepResult.Printed, "A contact inside a ship pool, in ship space, did not pick up.");
        }

        private static void PrintsNeverReplenish()
        {
            var owner = new Owner();
            owner.Contamination.Raise(5);

            // Walk back and forth over the same few spots, i.e. over the owner's own prints.
            int previous = owner.Contamination.Steps;
            int printed = 0;
            for (int i = 0; i < 30; i++)
            {
                owner.Surface.At(i % 2 == 0 ? 1f : 1.2f, 0f, 1f);
                if (owner.Step(Walking, i * 0.4) == BloodFXStepResult.Printed)
                {
                    printed++;
                    Assert(owner.Contamination.Steps == previous - 1, "A print did not take exactly one step.");
                }

                Assert(owner.Contamination.Steps <= previous, "Steps grew back while walking over prints.");
                previous = owner.Contamination.Steps;
            }

            Assert(printed == 5, $"A 5-step trail left {printed} prints.");

            // A smaller wound while steps remain does not stack.
            var stacked = new Owner();
            stacked.Contamination.Raise(10);
            stacked.Contamination.Raise(3);
            Assert(stacked.Contamination.Steps == 10, "A smaller raise changed the steps.");
            stacked.Contamination.Raise(12);
            Assert(stacked.Contamination.Steps == 12, "A larger raise did not lift the steps to it.");
        }

        private static void TrailIntensityFalls()
        {
            var contamination = new BloodFXFootprintContamination();
            contamination.Raise(StepsFromWound);

            var intensities = new List<float>();
            while (contamination.TryTakeStep(out float intensity))
                intensities.Add(intensity);

            Assert(intensities.Count == StepsFromWound, "The trail length changed.");
            Assert(Near(intensities[0], 1f), $"The first print was {intensities[0]}, not full strength.");
            Assert(Near(intensities[intensities.Count - 1], BloodFXFootprintContamination.LastPrintIntensity),
                $"The last print was {intensities[intensities.Count - 1]}.");
            for (int i = 1; i < intensities.Count; i++)
                Assert(intensities[i] < intensities[i - 1], "A later print was not fainter.");

            contamination.Raise(4);
            contamination.TryTakeStep(out float fresh);
            contamination.TryTakeStep(out _);
            contamination.Raise(StepsFromWound);
            contamination.TryTakeStep(out float refilled);
            Assert(Near(fresh, 1f) && Near(refilled, 1f), "A refill did not restart the trail at full strength.");

            var single = new BloodFXFootprintContamination();
            single.Raise(1);
            Assert(single.TryTakeStep(out float only) && only == 1f, "A one-step trail was not full strength.");
        }

        private static void PrintsAlternateStrictly()
        {
            var owner = new Owner();
            owner.Contamination.Raise(32);

            var feet = new List<BloodFXFoot>();
            double now = 0.0;
            for (int i = 0; i < 24; i++)
            {
                now += 0.3;

                // Every third step something rejects the contact; the next print keeps alternating.
                if (i % 3 == 1)
                    owner.Surface.Missing();
                else if (i % 3 == 2)
                    owner.Surface.Floor(0.5f);
                else
                    owner.Surface.Floor(1f);

                BloodFXStepResult result = owner.Step(i % 5 == 4 ? State(grounded: false) : Walking, now);
                if (result == BloodFXStepResult.Printed)
                    feet.Add(owner.LastFoot);
            }

            Assert(feet.Count >= 4, $"Only {feet.Count} prints in the alternation run.");
            Assert(feet[0] == BloodFXFoot.Left, "The first print was not a left foot.");
            for (int i = 1; i < feet.Count; i++)
                Assert(feet[i] != feet[i - 1], $"Prints {i - 1} and {i} used the same foot.");

            for (int i = 0; i < owner.Surface.ProbedFeet.Count; i++)
            {
                Assert(owner.Surface.ProbedFeet[i] == owner.Surface.ExpectedFeet[i],
                    "The ray was cast under a foot other than the one the next print uses.");
            }
        }

        private static void ContactRejection()
        {
            AssertRejected(State(grounded: false), BloodFXStepResult.Airborne, "not grounded");
            AssertRejected(State(jumping: true), BloodFXStepResult.Airborne, "jumping");
            AssertRejected(State(fallingFromJump: true), BloodFXStepResult.Airborne, "falling from a jump");
            AssertRejected(State(fallingNoJump: true), BloodFXStepResult.Airborne, "falling without a jump");
            AssertRejected(State(ladder: true), BloodFXStepResult.Ladder, "on a ladder");
            AssertRejected(State(special: true), BloodFXStepResult.SpecialAnimation, "in a special animation");
            AssertRejected(State(underwater: true), BloodFXStepResult.Underwater, "underwater");
            AssertRejected(State(dead: true), BloodFXStepResult.NotPlaying, "dead");
            AssertRejected(State(controlled: false), BloodFXStepResult.NotPlaying, "not player-controlled");

            var steep = new Owner();
            steep.Contamination.Raise(4);
            steep.Surface.Floor(0.69f);
            Assert(steep.Step(Walking, 1.0) == BloodFXStepResult.Steep, "A slope past the floor limit took a print.");
            steep.Surface.Floor(BloodFXFootprintGait.MinimumFloorNormalY);
            Assert(steep.Step(Walking, 2.0) == BloodFXStepResult.Printed, "A floor exactly at the limit was refused.");
            steep.Surface.Floor(0f);
            Assert(steep.Step(Walking, 3.0) == BloodFXStepResult.Steep, "A wall took a print.");

            var miss = new Owner();
            miss.Contamination.Raise(4);
            miss.Surface.Missing();
            Assert(miss.Step(Walking, 1.0) == BloodFXStepResult.Miss, "A missed ray took a print.");
            Assert(miss.Contamination.Steps == 4, "A missed ray took a step.");

            var actor = new Owner();
            actor.Contamination.Raise(4);
            actor.Surface.OnActor();
            Assert(actor.Step(Walking, 1.0) == BloodFXStepResult.Actor, "A player, enemy or item took a print.");
            Assert(actor.Contamination.Steps == 4, "A print refused on an actor took a step.");
        }

        private static void PrintSpacing()
        {
            var owner = new Owner();
            owner.Contamination.Raise(10);
            // Times from 0, so the boundary step lands on exactly the spacing constant.
            Assert(owner.Step(Walking, 0.0) == BloodFXStepResult.Printed, "The first contact did not print.");
            Assert(owner.Step(Walking, 0.21) == BloodFXStepResult.TooSoon, "A print 0.21 s after the last was allowed.");
            Assert(owner.Contamination.Steps == 9, "A too-soon contact took a step.");
            Assert(owner.Step(Walking, BloodFXFootprintGait.MinimumSpacingSeconds) == BloodFXStepResult.Printed,
                "A print 0.22 s after the last was refused.");
            Assert(owner.LastFoot == BloodFXFoot.Right, "The too-soon contact moved the alternation.");
            Assert(owner.Step(Walking, 0.3) == BloodFXStepResult.TooSoon, "Spacing was not measured from the latest print.");

            owner.Gait.Reset();
            Assert(owner.Step(Walking, 0.3) == BloodFXStepResult.Printed && owner.LastFoot == BloodFXFoot.Left,
                "A round reset did not restart at the left foot with no spacing owed.");
        }

        // ------------------------------------------------------------------ pools

        private static void PoolRegistryFifoCap()
        {
            var pools = new BloodFXPoolRegistry<string>();
            var evicted = new List<string>();
            uint previousId = 0;
            for (int i = 0; i < BloodFXPoolRegistry.Capacity; i++)
            {
                uint id = pools.Add("p" + i, BloodFXPoolParent.World, i, 0f, 0f, 0.6f, i, evicted);
                Assert(id > previousId, "Pool ids did not increase.");
                previousId = id;
            }

            Assert(pools.Count == BloodFXPoolRegistry.Capacity && evicted.Count == 0, "The registry evicted below its cap.");

            pools.Add("p16", BloodFXPoolParent.Ship, 16f, 0f, 0f, 0.6f, 16.0, evicted);
            Assert(pools.Count == BloodFXPoolRegistry.Capacity, "The registry grew past 16.");
            AssertSequence(evicted, new[] { "p0" }, "The 17th pool did not evict exactly the oldest.");
            Assert(pools.VisualAt(0) == "p1" && pools.PoolAt(0).X == 1f, "The oldest survivor's visual and metadata came apart.");
            Assert(pools.VisualAt(15) == "p16" && pools.PoolAt(15).Parent == BloodFXPoolParent.Ship,
                "The newest pool's visual and metadata came apart.");

            var removed = new List<string>();
            Assert(pools.RemoveWhere(visual => visual == "p5" || visual == "p9", removed) == 2, "RemoveWhere missed a match.");
            Assert(pools.Count == 14 && !Contains(pools, "p5") && !Contains(pools, "p9"), "Removed pools are still kept.");
            for (int i = 0; i < pools.Count; i++)
                Assert(pools.PoolAt(i).X.ToString() == pools.VisualAt(i).Substring(1), "Removal misaligned a visual and its metadata.");

            var drained = new List<string>();
            pools.Drain(drained);
            Assert(drained.Count == 14 && pools.Count == 0 && !pools.AnyWet(0.0), "Drain did not hand back and forget every pool.");
        }

        private static void PoolRecordsKeepWetTime()
        {
            var host = new BloodFXPoolRegistry<string>();
            var evicted = new List<string>();
            host.Add("a", BloodFXPoolParent.World, 1f, 2f, 3f, 0.7f, 100.0, evicted);
            host.Add("b", BloodFXPoolParent.Ship, -1f, 0f, 4f, 0.5f, 190.0, evicted);

            var records = new List<BloodFXPoolRecord>();
            host.CollectRecords(200.0, records);
            Assert(records.Count == 2, "Not every pool became a record.");
            Assert(Near(records[0].AgeSeconds, 100f) && Near(records[1].AgeSeconds, 10f), "Record ages are wrong.");
            Assert(records[1].Parent == BloodFXPoolParent.Ship && records[1].Radius == 0.5f, "A record lost its metadata.");

            // A joiner rebuilds with its own clock: createdAt = its now - age.
            var joiner = new BloodFXPoolRegistry<string>();
            double joinNow = 5000.0;
            for (int i = 0; i < records.Count; i++)
            {
                BloodFXPoolRecord record = records[i];
                joiner.Add("j" + i, record.Parent, record.X, record.Y, record.Z, record.Radius, joinNow - record.AgeSeconds, evicted);
            }

            Assert(joiner.IsInsideWetPool(BloodFXPoolParent.World, 1f, 2f, 3f, joinNow + 19.0), "A pool aged 100 s dried early.");
            Assert(!joiner.IsInsideWetPool(BloodFXPoolParent.World, 1f, 2f, 3f, joinNow + 21.0), "A pool aged 100 s stayed wet past 120 s.");
            Assert(joiner.IsInsideWetPool(BloodFXPoolParent.Ship, -1f, 0f, 4f, joinNow + 109.0), "A pool aged 10 s dried early.");
        }

        // ------------------------------------------------------------------ budget and fade

        private static void BudgetCountsLiveAndFading()
        {
            var ledger = new BloodFXFootprintLedger<string>();
            var recycled = new List<string>();
            const int budget = 4;
            const double lifetime = 10.0;

            for (int i = 0; i < budget; i++)
                Place(ledger, "print" + i, i, budget, recycled);
            Assert(ledger.Count == budget && recycled.Count == 0, "The budget recycled before it was full.");

            // At t = 8 prints 0 and 1 (ages 8 and 7) are fading, prints 2 and 3 are not; all four hold slots.
            double now = 8.0;
            ledger.Expire(now, lifetime, recycled);
            Assert(ledger.Count == budget, "Fading prints stopped counting before their fade ended.");
            Assert(BloodFXFootprintLedger.FadeFactor(now - 0.0, lifetime, 1f) > 0f, "The oldest print was not still visible.");

            Place(ledger, "print4", now, budget, recycled);
            Assert(ledger.Count == budget, "A print past the budget grew the count.");
            AssertSequence(recycled, new[] { "print0" }, "Overflow did not recycle exactly the oldest print.");

            recycled.Clear();
            ledger.Expire(11.5, lifetime, recycled);
            AssertSequence(Sorted(recycled), new[] { "print1" }, "Only prints whose fade ended should expire.");

            recycled.Clear();
            ledger.Trim(1, recycled);
            Assert(ledger.Count == 1 && ledger.ItemAt(0) == "print4", "A lowered budget did not keep the newest print.");

            recycled.Clear();
            ledger.MakeRoom(0, recycled);
            Assert(ledger.Count == 0 && recycled.Count == 1, "A budget of 0 kept a print.");
        }

        private static void FadeIndependentOfBudget()
        {
            var pressured = new BloodFXFootprintLedger<string>();
            var free = new BloodFXFootprintLedger<string>();
            var recycled = new List<string>();
            const double lifetime = 20.0;

            for (int i = 0; i < 12; i++)
            {
                double created = i * 1.5;
                float intensity = 1f - i * 0.05f;
                pressured.MakeRoom(3, recycled);
                pressured.Add("p" + i, created, intensity, intensity);
                free.MakeRoom(BloodFXFootprintLedger.MaxBudget, recycled);
                free.Add("p" + i, created, intensity, intensity);
            }

            Assert(pressured.Count == 3, "The pressured ledger is over its budget.");

            double now = 30.0;
            for (int i = 0; i < pressured.Count; i++)
            {
                string item = pressured.ItemAt(i);
                pressured.TryRefreshFade(i, now, lifetime, out float underPressure);
                int index = IndexOf(free, item);
                free.TryRefreshFade(index, now, lifetime, out float unpressured);
                Assert(underPressure == unpressured,
                    $"{item} fades to {underPressure} under budget pressure and {unpressured} without.");

                int n = int.Parse(item.Substring(1));
                float expected = BloodFXFootprintLedger.FadeFactor(now - n * 1.5, lifetime, 1f - n * 0.05f);
                Assert(underPressure == expected, $"{item} does not fade by its age alone.");
            }

            Assert(!pressured.TryRefreshFade(0, now, lifetime, out _), "An unchanged fade reported a change.");
        }

        private static void FadeCurve()
        {
            Assert(BloodFXFootprintLedger.FadeFactor(0.0, Lifetime, 0.8f) == 0.8f, "A new print is not at its intensity.");
            Assert(BloodFXFootprintLedger.FadeFactor(Lifetime * 0.6, Lifetime, 0.8f) == 0.8f, "The print faded before 60%.");
            Assert(Near(BloodFXFootprintLedger.FadeFactor(Lifetime * 0.8, Lifetime, 1f), 0.5f), "The fade is not linear.");
            Assert(Near(BloodFXFootprintLedger.FadeFactor(Lifetime * 0.8, Lifetime, 0.5f), 0.25f), "Intensity does not scale the fade.");
            Assert(BloodFXFootprintLedger.FadeFactor(Lifetime, Lifetime, 1f) == 0f, "A print at its lifetime is still visible.");
            Assert(BloodFXFootprintLedger.IsExpired(Lifetime, Lifetime) && !BloodFXFootprintLedger.IsExpired(Lifetime - 0.01, Lifetime),
                "Expiry is not exactly at the lifetime.");
            Assert(BloodFXFootprintLedger.IsExpired(0.0, 0.0), "A zero lifetime kept a print.");
        }

        // ------------------------------------------------------------------ relay

        private static void TokenBucket()
        {
            var buckets = new BloodFXFootprintBuckets();
            const ulong a = 3;
            const ulong b = 4;

            for (int i = 0; i < 8; i++)
                Assert(buckets.TryTake(a, 10.0), $"Burst contact {i + 1} of 8 was refused.");
            Assert(!buckets.TryTake(a, 10.0), "A ninth contact inside the burst was allowed.");
            Assert(buckets.TryTake(b, 10.0), "One sender's flood starved another.");

            Assert(!buckets.TryTake(a, 10.1), "A token came back faster than 5 per second.");
            Assert(buckets.TryTake(a, 10.25), "A token did not come back after 0.25 s.");
            Assert(!buckets.TryTake(a, 10.25), "One token paid for two contacts.");

            int afterRest = 0;
            for (int i = 0; i < 20; i++)
            {
                if (buckets.TryTake(a, 100.0))
                    afterRest++;
            }

            Assert(afterRest == 8, $"A rested sender got {afterRest} contacts, not a burst of 8.");

            // An honest owner prints every 0.22 s and never runs dry.
            for (int i = 0; i < 200; i++)
                Assert(buckets.TryTake(b, 200.0 + i * BloodFXFootprintGait.MinimumSpacingSeconds), "An honest owner was rate limited.");

            buckets.Remove(a);
            for (int i = 0; i < 8; i++)
                Assert(buckets.TryTake(a, 100.0), "A removed sender did not start with a fresh burst.");
        }

        private static void RingBoundAndAge()
        {
            var ring = new BloodFXFootprintRing();
            for (uint i = 1; i <= 6; i++)
                ring.Add(Contact(i, BloodFXFootprintParent.World), i, 4);

            Assert(ring.Count == 4, "The ring grew past its capacity.");
            var collected = new List<BloodFXAgedFootprint>();
            ring.Collect(10.0, Lifetime, collected);
            AssertSequence(Serials(collected), new uint[] { 3, 4, 5, 6 }, "The ring did not keep the newest, oldest first.");
            Assert(Near(collected[0].AgeSeconds, 7f) && Near(collected[3].AgeSeconds, 4f), "Ring ages are wrong.");

            collected.Clear();
            ring.Collect(50.0, Lifetime, collected);
            AssertSequence(Serials(collected), new uint[] { 6 }, "Faded prints were not filtered out by age.");

            ring.Add(Contact(7, BloodFXFootprintParent.Ship), 51.0, 2);
            Assert(ring.Count == 2, "A lowered budget did not shrink the ring.");

            ring.Add(Contact(8, BloodFXFootprintParent.World), 52.0, 0);
            Assert(ring.Count == 0, "A budget of 0 kept prints in the ring.");

            for (uint i = 0; i < 400; i++)
                ring.Add(Contact(i, BloodFXFootprintParent.World), 60.0, 1000);
            Assert(ring.Count == BloodFXFootprintLedger.MaxBudget, "The ring grew past the largest budget.");
        }

        private static void SnapshotBound()
        {
            // Worst case: more pools than the registry keeps and a full ring of the largest prints.
            var pools = new List<BloodFXPoolRecord>();
            for (int i = 0; i < 20; i++)
                pools.Add(new BloodFXPoolRecord(BloodFXPoolParent.World, i, 0f, 0f, 0.6f, 1f));

            var prints = new List<BloodFXAgedFootprint>();
            for (uint i = 0; i < BloodFXFootprintLedger.MaxBudget; i++)
                prints.Add(new BloodFXAgedFootprint(Contact(i, BloodFXFootprintParent.NetworkObject), 1f));

            var writer = new BloodFXWireWriter(BloodFXWire.FootprintSnapshot.MaxPayloadBytes);
            BloodFXFootprintWire.WriteSnapshot(writer, pools, prints);
            Assert(!writer.Overflowed, "A full-ring snapshot overflowed its ceiling.");
            Assert(BloodFXWire.IsSendable(BloodFXWire.FootprintSnapshot, writer.Buffer, writer.Length), "A full-ring snapshot is not sendable.");

            BloodFXWireReader reader = Open(writer, BloodFXWire.FootprintSnapshot);
            var readPools = new List<BloodFXPoolRecord>();
            var readPrints = new List<BloodFXAgedFootprint>();
            Assert(BloodFXFootprintWire.TryReadSnapshot(ref reader, readPools, readPrints), "A full-ring snapshot did not decode.");
            Assert(readPools.Count == BloodFXFootprintWire.MaxSnapshotPools && readPools[0].X == 4f,
                "The snapshot did not keep the newest 16 pools.");
            Assert(readPrints.Count > 0 && readPrints.Count < prints.Count, $"A full ring sent {readPrints.Count} of {prints.Count} prints.");

            uint first = (uint)(prints.Count - readPrints.Count);
            for (int i = 0; i < readPrints.Count; i++)
            {
                Assert(readPrints[i].Contact.Serial == first + (uint)i,
                    $"Print {i} is #{readPrints[i].Contact.Serial}; the snapshot did not keep the newest prints, oldest first.");
            }

            // As many as fit: the next older print (its contact body, a Footprint.v1 payload less the
            // schema byte, plus its age) would have pushed the snapshot past the ceiling.
            var one = new BloodFXWireWriter(BloodFXWire.Footprint.MaxPayloadBytes);
            BloodFXFootprintWire.WriteContact(one, prints[0].Contact);
            int printBytes = one.Length - 1 + sizeof(float);
            Assert(writer.Length + printBytes > BloodFXWire.FootprintSnapshot.MaxPayloadBytes,
                $"The snapshot stopped at {readPrints.Count} prints with room for another ({writer.Length} bytes).");
        }

        // ------------------------------------------------------------------ codecs

        private static void ContactRoundTrip()
        {
            var parents = new[] { BloodFXFootprintParent.World, BloodFXFootprintParent.Ship, BloodFXFootprintParent.NetworkObject };
            for (int i = 0; i < parents.Length; i++)
            {
                var sent = new BloodFXFootprintContact(
                    3, 0xFEEDBEEF, BloodFXFoot.Right, parents[i], 0x0102030405060708UL,
                    -1234.5f, -207.25f, 88.125f, 0f, 0.38268343f, 0f, 0.9238795f, 77);

                var writer = new BloodFXWireWriter(BloodFXWire.Footprint.MaxPayloadBytes);
                BloodFXFootprintWire.WriteContact(writer, sent);
                Assert(BloodFXWire.IsSendable(BloodFXWire.Footprint, writer.Buffer, writer.Length), "A contact is not sendable.");
                Assert(writer.Length == (parents[i] == BloodFXFootprintParent.NetworkObject ? 45 : 37),
                    $"A {parents[i]} contact is {writer.Length} bytes.");

                BloodFXWireReader reader = Open(writer, BloodFXWire.Footprint);
                Assert(BloodFXFootprintWire.TryReadContact(ref reader, out BloodFXFootprintContact got), $"A {parents[i]} contact did not decode.");
                Assert(got.Slot == 3 && got.Serial == 0xFEEDBEEF && got.Foot == BloodFXFoot.Right && got.Parent == parents[i],
                    "Contact header fields did not round-trip.");
                Assert(got.NetworkObjectId == (parents[i] == BloodFXFootprintParent.NetworkObject ? 0x0102030405060708UL : 0UL),
                    "The NetworkObjectId travelled for a parent that has none, or was lost.");
                Assert(got.PositionX == -1234.5f && got.PositionY == -207.25f && got.PositionZ == 88.125f, "Position did not round-trip.");
                Assert(got.RotationY == 0.38268343f && got.RotationW == 0.9238795f, "Rotation did not round-trip.");
                Assert(got.Intensity == 77, "Intensity did not round-trip.");
            }

            Assert(BloodFXFootprintContact.QuantizeIntensity(1f) == 255
                   && BloodFXFootprintContact.QuantizeIntensity(0.2f) == 51
                   && BloodFXFootprintContact.QuantizeIntensity(0.0001f) == 1
                   && BloodFXFootprintContact.QuantizeIntensity(float.NaN) == 1,
                "Intensity quantization lost a print or left the 1..255 range.");
        }

        private static void ContactRejectsMalformed()
        {
            byte[] good = EncodeContact(Contact(9, BloodFXFootprintParent.NetworkObject), out int length);
            Assert(DecodeContact(good, length), "The reference contact did not decode.");

            AssertContactRejected(good, length, 6, 2, "foot 2");
            AssertContactRejected(good, length, 7, 3, "parent 3");
            AssertContactRejected(good, length, length - 1, 0, "intensity 0");
            Assert(!DecodeContact(good, length - 1), "A truncated contact decoded.");

            byte[] trailing = new byte[length + 1];
            Array.Copy(good, trailing, length);
            Assert(!DecodeContact(trailing, length + 1), "A contact with a trailing byte decoded.");

            byte[] nan = (byte[])good.Clone();
            WriteSingle(nan, 16, float.NaN);
            Assert(!DecodeContact(nan, length), "A NaN position decoded.");

            byte[] far = (byte[])good.Clone();
            WriteSingle(far, 16, 1e9f);
            Assert(!DecodeContact(far, length), "A position past the coordinate bound decoded.");

            byte[] stretched = (byte[])good.Clone();
            WriteSingle(stretched, 40, 2f);
            Assert(!DecodeContact(stretched, length), "A non-unit rotation decoded.");
        }

        private static void SnapshotRoundTrip()
        {
            var pools = new List<BloodFXPoolRecord>
            {
                new BloodFXPoolRecord(BloodFXPoolParent.World, 10f, -200f, 3f, 0.72f, 130.5f),
                new BloodFXPoolRecord(BloodFXPoolParent.Ship, 1.5f, 0.25f, -6f, 0.6f, 4f),
            };
            var prints = new List<BloodFXAgedFootprint>
            {
                new BloodFXAgedFootprint(Contact(1, BloodFXFootprintParent.Ship), 40.5f),
                new BloodFXAgedFootprint(Contact(2, BloodFXFootprintParent.NetworkObject), 0.25f),
            };

            var writer = new BloodFXWireWriter(BloodFXWire.FootprintSnapshot.MaxPayloadBytes);
            BloodFXFootprintWire.WriteSnapshot(writer, pools, prints);
            BloodFXWireReader reader = Open(writer, BloodFXWire.FootprintSnapshot);

            var readPools = new List<BloodFXPoolRecord> { new BloodFXPoolRecord() };
            var readPrints = new List<BloodFXAgedFootprint>();
            Assert(BloodFXFootprintWire.TryReadSnapshot(ref reader, readPools, readPrints), "A snapshot did not decode.");
            Assert(readPools.Count == 2 && readPrints.Count == 2, "The snapshot did not replace the lists' contents.");
            Assert(readPools[0].Parent == BloodFXPoolParent.World && readPools[0].Y == -200f && readPools[0].Radius == 0.72f
                   && readPools[0].AgeSeconds == 130.5f, "A world pool did not round-trip.");
            Assert(readPools[1].Parent == BloodFXPoolParent.Ship && readPools[1].Z == -6f && readPools[1].AgeSeconds == 4f,
                "A ship pool did not round-trip.");
            Assert(readPrints[0].Contact.Parent == BloodFXFootprintParent.Ship && readPrints[0].AgeSeconds == 40.5f,
                "A ship print or its age did not round-trip.");
            Assert(readPrints[1].Contact.NetworkObjectId == 42UL && readPrints[1].AgeSeconds == 0.25f,
                "A NetworkObject print or its age did not round-trip.");

            var empty = new BloodFXWireWriter(BloodFXWire.FootprintSnapshot.MaxPayloadBytes);
            BloodFXFootprintWire.WriteSnapshot(empty, new List<BloodFXPoolRecord>(), new List<BloodFXAgedFootprint>());
            BloodFXWireReader emptyReader = Open(empty, BloodFXWire.FootprintSnapshot);
            Assert(BloodFXFootprintWire.TryReadSnapshot(ref emptyReader, readPools, readPrints)
                   && readPools.Count == 0 && readPrints.Count == 0, "An empty snapshot did not decode to nothing.");
        }

        private static void SnapshotRejectsMalformed()
        {
            // schema | 17 pools: over the bound before any pool is read.
            AssertSnapshotRejected(new byte[] { BloodFXWire.SchemaV1, 17 }, "17 pools");

            // schema | 0 pools | 257 prints.
            AssertSnapshotRejected(new byte[] { BloodFXWire.SchemaV1, 0, 0x01, 0x01 }, "257 prints");

            var pools = new List<BloodFXPoolRecord> { new BloodFXPoolRecord(BloodFXPoolParent.World, 1f, 2f, 3f, 0.6f, 5f) };
            var prints = new List<BloodFXAgedFootprint> { new BloodFXAgedFootprint(Contact(1, BloodFXFootprintParent.World), 2f) };
            var writer = new BloodFXWireWriter(BloodFXWire.FootprintSnapshot.MaxPayloadBytes);
            BloodFXFootprintWire.WriteSnapshot(writer, pools, prints);
            byte[] good = new byte[writer.Length];
            Array.Copy(writer.Buffer, good, writer.Length);

            // Pool layout: [1] count, [2] parent, [3..14] position, [15..18] radius, [19..22] age.
            byte[] parent = (byte[])good.Clone();
            parent[2] = 2;
            AssertSnapshotRejected(parent, "a NetworkObject pool parent");

            byte[] radius = (byte[])good.Clone();
            WriteSingle(radius, 15, 0f);
            AssertSnapshotRejected(radius, "a zero pool radius");

            byte[] age = (byte[])good.Clone();
            WriteSingle(age, 19, -1f);
            AssertSnapshotRejected(age, "a negative pool age");

            byte[] printAge = (byte[])good.Clone();
            WriteSingle(printAge, good.Length - 4, float.PositiveInfinity);
            AssertSnapshotRejected(printAge, "an infinite print age");

            byte[] truncated = new byte[good.Length - 1];
            Array.Copy(good, truncated, truncated.Length);
            AssertSnapshotRejected(truncated, "a truncated snapshot");

            byte[] trailing = new byte[good.Length + 1];
            Array.Copy(good, trailing, good.Length);
            AssertSnapshotRejected(trailing, "a trailing byte");
        }

        // ------------------------------------------------------------------ helpers

        private static BloodFXOwnerStepState State(
            bool controlled = true,
            bool dead = false,
            bool grounded = true,
            bool jumping = false,
            bool fallingFromJump = false,
            bool fallingNoJump = false,
            bool ladder = false,
            bool special = false,
            bool underwater = false)
        {
            return new BloodFXOwnerStepState(
                controlled, dead, grounded, jumping, fallingFromJump, fallingNoJump, ladder, special, underwater);
        }

        private static void AssertRejected(BloodFXOwnerStepState state, BloodFXStepResult expected, string what)
        {
            var owner = new Owner();
            owner.Contamination.Raise(4);
            BloodFXStepResult result = owner.Step(state, 1.0);
            Assert(result == expected, $"A contact {what} came back {result}, not {expected}.");
            Assert(owner.Contamination.Steps == 4 && owner.Surface.Probes == 0, $"A contact {what} took a step or cast a ray.");
        }

        private static BloodFXFootprintContact Contact(uint serial, BloodFXFootprintParent parent)
        {
            return new BloodFXFootprintContact(
                1, serial, serial % 2 == 0 ? BloodFXFoot.Left : BloodFXFoot.Right, parent, 42UL,
                1f, 2f, 3f, 0f, 0f, 0f, 1f, 200);
        }

        private static void Place(BloodFXFootprintLedger<string> ledger, string item, double createdAt, int budget, List<string> recycled)
        {
            ledger.MakeRoom(budget, recycled);
            ledger.Add(item, createdAt, 1f, 1f);
        }

        private static int IndexOf(BloodFXFootprintLedger<string> ledger, string item)
        {
            for (int i = 0; i < ledger.Count; i++)
            {
                if (ledger.ItemAt(i) == item)
                    return i;
            }

            throw new InvalidOperationException($"{item} is not in the ledger.");
        }

        private static bool Contains(BloodFXPoolRegistry<string> pools, string visual)
        {
            for (int i = 0; i < pools.Count; i++)
            {
                if (pools.VisualAt(i) == visual)
                    return true;
            }

            return false;
        }

        private static List<string> Sorted(List<string> items)
        {
            var copy = new List<string>(items);
            copy.Sort(StringComparer.Ordinal);
            return copy;
        }

        private static List<uint> Serials(List<BloodFXAgedFootprint> prints)
        {
            var serials = new List<uint>(prints.Count);
            for (int i = 0; i < prints.Count; i++)
                serials.Add(prints[i].Contact.Serial);
            return serials;
        }

        private static byte[] EncodeContact(in BloodFXFootprintContact contact, out int length)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.Footprint.MaxPayloadBytes);
            BloodFXFootprintWire.WriteContact(writer, contact);
            length = writer.Length;
            byte[] copy = new byte[length];
            Array.Copy(writer.Buffer, copy, length);
            return copy;
        }

        /// <summary>Contact layout: [0] schema, [1] slot, [2..5] serial, [6] foot, [7] parent, [8..15] id (NetworkObject), then floats.</summary>
        private static void AssertContactRejected(byte[] good, int length, int offset, byte value, string what)
        {
            byte[] bad = (byte[])good.Clone();
            bad[offset] = value;
            Assert(!DecodeContact(bad, length), $"A contact with {what} decoded.");
        }

        private static bool DecodeContact(byte[] payload, int length)
        {
            if (!BloodFXWireReader.TryOpen(payload, length, BloodFXWire.Footprint.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader))
                return false;

            return BloodFXFootprintWire.TryReadContact(ref reader, out _);
        }

        private static void AssertSnapshotRejected(byte[] payload, string what)
        {
            var pools = new List<BloodFXPoolRecord> { new BloodFXPoolRecord() };
            var prints = new List<BloodFXAgedFootprint> { new BloodFXAgedFootprint() };
            bool opened = BloodFXWireReader.TryOpen(
                payload, payload.Length, BloodFXWire.FootprintSnapshot.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader);
            Assert(opened, $"The snapshot with {what} did not even open.");
            Assert(!BloodFXFootprintWire.TryReadSnapshot(ref reader, pools, prints), $"A snapshot with {what} decoded.");
            Assert(pools.Count == 0 && prints.Count == 0, $"A rejected snapshot with {what} left entries behind.");
        }

        private static void WriteSingle(byte[] buffer, int offset, float value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            if (!BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            Array.Copy(bytes, 0, buffer, offset, 4);
        }

        private static BloodFXWireReader Open(BloodFXWireWriter writer, BloodFXWireKind kind)
        {
            Assert(!writer.Overflowed, "Test payload overflowed its writer.");
            Assert(BloodFXWireReader.TryOpen(writer.Buffer, writer.Length, kind.MaxPayloadBytes, kind.Schema, out BloodFXWireReader reader),
                "A well-framed payload did not open.");
            return reader;
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < 0.0001f;
        }

        private static void AssertSequence<T>(IReadOnlyList<T> actual, IReadOnlyList<T> expected, string message)
        {
            bool same = actual.Count == expected.Count;
            for (int i = 0; same && i < actual.Count; i++)
                same = EqualityComparer<T>.Default.Equals(actual[i], expected[i]);

            Assert(same, $"{message} Got [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}].");
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }

        /// <summary>One owner: its contamination, its step rules, a scripted floor and the pools it walks among.</summary>
        private sealed class Owner
        {
            internal readonly BloodFXFootprintContamination Contamination = new BloodFXFootprintContamination();
            internal readonly BloodFXFootprintGait Gait = new BloodFXFootprintGait();
            internal readonly ScriptedSurface Surface = new ScriptedSurface();
            private readonly BloodFXPoolRegistry<string> _pools;

            internal Owner(BloodFXPoolRegistry<string> pools = null)
            {
                _pools = pools ?? new BloodFXPoolRegistry<string>();
            }

            internal BloodFXFoot LastFoot { get; private set; }

            internal BloodFXStepResult Step(in BloodFXOwnerStepState state, double now)
            {
                Surface.ExpectedFeet.Add(Gait.NextFoot);
                int probes = Surface.Probes;
                BloodFXStepResult result = Gait.TryStep(
                    state, now, Contamination, _pools, StepsFromPool, Surface, out BloodFXFoot foot, out _);
                if (Surface.Probes == probes)
                    Surface.ExpectedFeet.RemoveAt(Surface.ExpectedFeet.Count - 1);
                if (result == BloodFXStepResult.Printed)
                    LastFoot = foot;
                return result;
            }
        }

        /// <summary>The floor under the owner's feet, scripted per step.</summary>
        private sealed class ScriptedSurface : IBloodFXFootSurface
        {
            internal readonly List<BloodFXFoot> ProbedFeet = new List<BloodFXFoot>();
            internal readonly List<BloodFXFoot> ExpectedFeet = new List<BloodFXFoot>();
            private bool _hit = true;
            private float _normalY = 1f;
            private bool _onActor;
            private float _x;
            private float _y;
            private float _z;
            private bool _inShip;
            private float _shipX;
            private float _shipY;
            private float _shipZ;

            internal int Probes => ProbedFeet.Count;

            internal ScriptedSurface At(float x, float y, float z)
            {
                _hit = true;
                _normalY = 1f;
                _onActor = false;
                _inShip = false;
                _x = x;
                _y = y;
                _z = z;
                return this;
            }

            internal ScriptedSurface InShip(float x, float y, float z)
            {
                _inShip = true;
                _shipX = x;
                _shipY = y;
                _shipZ = z;
                return this;
            }

            internal void Floor(float normalY)
            {
                _hit = true;
                _onActor = false;
                _normalY = normalY;
            }

            internal void Missing()
            {
                _hit = false;
            }

            internal void OnActor()
            {
                _hit = true;
                _normalY = 1f;
                _onActor = true;
            }

            public bool TryProbe(BloodFXFoot foot, out BloodFXFootHit hit)
            {
                ProbedFeet.Add(foot);
                hit = new BloodFXFootHit(_normalY, _onActor, _x, _y, _z, _inShip, _shipX, _shipY, _shipZ);
                return _hit;
            }
        }
    }
}
