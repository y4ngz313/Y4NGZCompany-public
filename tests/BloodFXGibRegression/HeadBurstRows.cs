using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibRegression
{
    /// <summary>
    /// The head crush's blast (BloodFXHeadBurstPlan): its heading from the death velocity the crush
    /// message carries, its tune, where its pool lands, which deaths hold their pool, the corpse-bound
    /// two-stage ledger that holds it and the check that drops a stale one, the kill, queue and blast
    /// order on the real queue and ledger, and that only a live crush plays it. The hooks that call
    /// these, whether the cone throws the blood along the heading, the pool shows where the blood
    /// lands and every peer sees the same blast need an in-game check.
    /// </summary>
    internal static partial class Program
    {
        private static void RunHeadBurstRows()
        {
            Run("head burst: the blast heads along a death velocity of at least the minimum speed, else along the neck, and a zero neck stays zero",
                HeadBurstHeading);
            Run("head burst: a death velocity on the claim's velocity grid still aims the blast; one step under the minimum speed falls back to the neck",
                HeadBurstGridVelocity);
            Run("head burst: only a live crush plays it; a crush's join replay shows no blood, and impact tears, dog tears and splits play spurts",
                HeadBurstOnlyLiveCrush);
            Run("head burst: bigger, faster and at least as dense as a spurt, in a cone narrower than a hemisphere; a held pool waits a positive time "
                + "no longer than the queue's for its message, then at least the queue's wait for that message's outcome",
                HeadBurstTune);
            Run("head burst: the pool lands level ahead of the neck at the landing distance, at the neck for a vertical or zero heading",
                HeadBurstLandingProbe);
            Run("head burst: a pool that waited goes down only while its death is the player's current one; a revive or a newer corpse drops it, "
                + "a revive just before the wait ends included",
                HeadBurstCurrentDeath);
            Run("head burst: a held pool goes once to an outcome on its own corpse; an outcome on another corpse of the slot, or a repeat, leaves it; "
                + "it expires only after the wait, a newer death of the slot replaces it, and clear drops it",
                HeadBurstPoolLedger);
            Run("head burst: only a Crushing death on the head-gone ragdoll on a machine sent head crushes holds its pool at the kill",
                HeadBurstHoldsPool);
            Run("head burst: a held pool with no message of its death queued goes to the kill spot after the message wait; a live message of its death "
                + "queued after or before the kill (not a replay, not another slot's or death's) makes it wait for that message's outcome up to the queue's "
                + "wait; that death's message expiring unshown releases it, another death's does not",
                HeadBurstPoolStages);
            Run("head burst (order A): a crush death holds its pool at the kill, no tick before or past the message wait places it while its crush "
                + "waits for the ragdoll, and the crush's blast on the corpse takes it",
                HeadBurstOrderCrushQueued);
            Run("head burst (order B): an old live message of a slot that never found its ragdoll is dropped at the slot's next death; that crush "
                + "death's corpse is ready before its crush arrives, only the crush is handed out, and its blast takes the new pool",
                HeadBurstOrderRevivedThenCrushed);
            Run("head burst (order C): death 1's live message still waiting when its slot is crushed again (no tick between) is dropped at its wait's "
                + "end, not expired, so it releases nothing; death 2's pool starts in the first stage and stays held, and a release for death 1 leaves it",
                HeadBurstOrderEarlierDeathExpiry);
        }

        private static void HeadBurstHeading()
        {
            var outward = new Vector3(0f, 0f, 2f);
            AssertClose(BloodFXHeadBurstPlan.Heading(new Vector3(3f, 4f, 0f), outward), new Vector3(0.6f, 0.8f, 0f), "A 5 m/s death velocity");
            AssertClose(BloodFXHeadBurstPlan.Heading(new Vector3(0f, 0f, -0.11f), outward), Vector3.back, "A death just over the minimum speed");
            AssertClose(BloodFXHeadBurstPlan.Heading(Vector3.zero, outward), Vector3.forward, "A still death");
            AssertClose(BloodFXHeadBurstPlan.Heading(new Vector3(0.05f, -0.05f, 0f), outward), Vector3.forward, "A 0.07 m/s death");
            AssertClose(BloodFXHeadBurstPlan.Heading(Vector3.zero, Vector3.zero), Vector3.zero, "A still death with no neck direction");
            Assert(BloodFXHeadBurstPlan.HeadsAlongVelocity(new Vector3(0f, 0.11f, 0f)) && !BloodFXHeadBurstPlan.HeadsAlongVelocity(new Vector3(0f, 0.09f, 0f)),
                "The minimum speed does not split 0.11 from 0.09 m/s.");
        }

        private static void HeadBurstGridVelocity()
        {
            var outward = new Vector3(1f, 0f, 0f);
            BloodFXGibVec3 punch = BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(-3.3f, 1.2f, 4.7f));
            Vector3 heading = BloodFXHeadBurstPlan.Heading(new Vector3(punch.X, punch.Y, punch.Z), outward);
            Assert(Vector3.Dot(heading, new Vector3(-3.3f, 1.2f, 4.7f).normalized) > 0.9999f,
                $"A gridded 5.9 m/s punch heads {heading}, not along the punch.");

            BloodFXGibVec3 slow = BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, 0f, 7f * BloodFXGibClaim.VelocityStep));
            AssertClose(BloodFXHeadBurstPlan.Heading(new Vector3(slow.X, slow.Y, slow.Z), outward), Vector3.forward, "Seven grid steps forward");

            BloodFXGibVec3 under = BloodFXGibClaim.QuantizeVelocity(new BloodFXGibVec3(0f, 0f, 6f * BloodFXGibClaim.VelocityStep));
            AssertClose(BloodFXHeadBurstPlan.Heading(new Vector3(under.X, under.Y, under.Z), outward), outward, "Six grid steps forward");
        }

        private static void HeadBurstOnlyLiveCrush()
        {
            byte[] bytes = S2EncodeV2(S2Crush());
            Assert(S2DecodeV2(bytes, bytes.Length, out BloodFXGibPartialMessage live) && live.Crush, "Setup: the live crush did not read back from GibPartial.v2.");
            BloodFXGibPartialActions replay = BloodFXGibPartialApply.Decide(live.WithReplay(), BloodFXGibRagdollVariant.HeadGone);
            Assert(!replay.Blood && !replay.HeadBurst, $"A crush's join replay plays blood {replay.Blood}, head burst {replay.HeadBurst}.");

            BloodFXGibRagdollVariant[] variants =
            {
                BloodFXGibRagdollVariant.Plain, BloodFXGibRagdollVariant.Other, BloodFXGibRagdollVariant.SlicedInHalf,
                BloodFXGibRagdollVariant.HeadGone, BloodFXGibRagdollVariant.HeadBurst,
            };
            foreach (BloodFXGibRagdollVariant variant in variants)
            {
                Assert(BloodFXGibPartialApply.Decide(live, variant).HeadBurst, $"A live crush on a {variant} ragdoll plays no head burst.");
                Assert(!BloodFXGibPartialApply.DecideImpactTear(BloodFXGibPartialLimb.Head, variant).HeadBurst, $"A head impact tear on a {variant} ragdoll plays the head burst.");
                Assert(!BloodFXGibPartialApply.DecideTear(new BloodFXGibDogTearEvent(BloodFXGibPartialLimb.Head, false), variant).HeadBurst,
                    $"A loud dog head tear on a {variant} ragdoll plays the head burst.");
            }

            Assert(!BloodFXGibPartialApply.Decide(S2Message(BloodFXGibKind.Split, BloodFXGibPartialLimb.None), BloodFXGibRagdollVariant.Plain).HeadBurst,
                "A split plays the head burst.");
        }

        private static void HeadBurstTune()
        {
            Assert(BloodFXHeadBurstPlan.SizeScale > 1f, $"The blast is {BloodFXHeadBurstPlan.SizeScale}x a spurt's size.");
            Assert(BloodFXHeadBurstPlan.StartSpeedMultiplier > 1f, $"The blast flies {BloodFXHeadBurstPlan.StartSpeedMultiplier}x a spurt's speed.");
            Assert(BloodFXHeadBurstPlan.EmissionMultiplier >= 1f, $"The blast throws {BloodFXHeadBurstPlan.EmissionMultiplier}x the heavy tier's droplets.");
            Assert(BloodFXHeadBurstPlan.ConeHalfAngleDegrees > 0f && BloodFXHeadBurstPlan.ConeHalfAngleDegrees < 90f,
                $"The cone's half-angle is {BloodFXHeadBurstPlan.ConeHalfAngleDegrees} degrees.");
            Assert(BloodFXHeadBurstPlan.ConeRadiusMetres > 0f && BloodFXHeadBurstPlan.LandingDistanceMetres > 0f && BloodFXHeadBurstPlan.MistLeadMetres > 0f,
                "A cone radius, landing distance or mist lead is not positive.");
            Assert(BloodFXHeadBurstPlan.MessageWaitSeconds > 0.0 && BloodFXHeadBurstPlan.MessageWaitSeconds <= BloodFXGibPartialQueue.MaxWaitSeconds,
                $"A held pool waits {BloodFXHeadBurstPlan.MessageWaitSeconds}s for its message; expected more than 0 and at most the queue's "
                + $"{BloodFXGibPartialQueue.MaxWaitSeconds}s.");
            Assert(BloodFXHeadBurstPlan.PoolWaitSeconds >= BloodFXGibPartialQueue.MaxWaitSeconds,
                $"A pool waits {BloodFXHeadBurstPlan.PoolWaitSeconds}s for its queued message, less than the message may wait for the ragdoll "
                + $"({BloodFXGibPartialQueue.MaxWaitSeconds}s).");
        }

        private static void HeadBurstLandingProbe()
        {
            var neck = new Vector3(2f, 1.5f, -4f);
            float d = BloodFXHeadBurstPlan.LandingDistanceMetres;
            AssertClose(BloodFXHeadBurstPlan.LandingProbe(neck, new Vector3(0.6f, -0.8f, 0f)), new Vector3(2f + d, 1.5f, -4f), "A heading down and east");
            AssertClose(BloodFXHeadBurstPlan.LandingProbe(neck, new Vector3(0f, 0.6f, -0.8f)), new Vector3(2f, 1.5f, -4f - d), "A heading up and south");
            AssertClose(BloodFXHeadBurstPlan.LandingProbe(neck, Vector3.up), neck, "A vertical heading");
            AssertClose(BloodFXHeadBurstPlan.LandingProbe(neck, Vector3.zero), neck, "A zero heading");
        }

        private static void HeadBurstCurrentDeath()
        {
            const int Corpse = 501;
            Assert(BloodFXHeadBurstPlan.IsCurrentDeath(true, Corpse, Corpse), "A pool of the player's current death was dropped.");
            Assert(!BloodFXHeadBurstPlan.IsCurrentDeath(true, 777, Corpse), "A pool of an older death went down under the player's newer corpse.");
            Assert(!BloodFXHeadBurstPlan.IsCurrentDeath(true, 0, Corpse), "A pool went down for a player with no corpse.");

            // Revived just before the wait ends: the pool expires to the placement check, which drops it.
            var ledger = new BloodFXHeadBurstPoolLedger();
            var expired = new List<BloodFXWaitingPool>();
            ledger.Defer(2, 1, Corpse, 10.0, false, HeadBurstPool(1f));
            ledger.Expire(10.0 + BloodFXHeadBurstPlan.MessageWaitSeconds, expired);
            Assert(expired.Count == 1 && expired[0].Slot == 2 && expired[0].Corpse == Corpse, "The pool did not expire with its slot and corpse.");
            Assert(!BloodFXHeadBurstPlan.IsCurrentDeath(false, Corpse, expired[0].Corpse), "A pool went down for a player alive again.");
        }

        private static void HeadBurstPoolLedger()
        {
            const int Old = 400, Corpse = 501, Newer = 602;
            double wait = BloodFXHeadBurstPlan.PoolWaitSeconds;
            var ledger = new BloodFXHeadBurstPoolLedger();
            var expired = new List<BloodFXWaitingPool>();
            BloodFXDeathPool first = HeadBurstPool(1f);
            BloodFXDeathPool second = HeadBurstPool(2f);

            ledger.Defer(2, 1, Corpse, 10.0, true, first);
            ledger.Expire(10.0 + wait - 0.01, expired);
            Assert(expired.Count == 0 && ledger.Count == 1, "A held pool expired before the wait.");
            Assert(!ledger.Take(3, Corpse, out _) && !ledger.Take(1, Corpse, out _), "Another slot's outcome took the pool.");
            Assert(!ledger.Take(2, Old, out _) && !ledger.Take(2, Newer, out _) && ledger.Count == 1,
                "An outcome on another corpse of the slot (an older or newer death) took the pool.");
            Assert(ledger.Take(2, Corpse, out BloodFXDeathPool taken) && HeadBurstSamePool(taken, first), "An outcome on the pool's corpse did not take it.");
            Assert(!ledger.Take(2, Corpse, out _) && ledger.Count == 0, "A repeated outcome took the pool again.");

            ledger.Defer(0, 1, Corpse, 30.0, true, first);
            ledger.Defer(1, 2, Newer, 31.0, true, second);
            ledger.Expire(30.0 + wait, expired);
            Assert(expired.Count == 1 && expired[0].Slot == 0 && HeadBurstSamePool(expired[0].Pool, first) && ledger.Count == 1,
                "The first pool did not expire alone at the wait.");
            ledger.Expire(31.0 + wait, expired);
            Assert(expired.Count == 1 && expired[0].Corpse == Newer && HeadBurstSamePool(expired[0].Pool, second) && ledger.Count == 0,
                "Expire kept last call's pool in its list or missed the second pool.");

            ledger.Defer(3, 1, Corpse, 40.0, true, first);
            ledger.Defer(3, 2, Newer, 45.0, true, second);
            ledger.Expire(40.0 + wait, expired);
            Assert(ledger.Count == 1 && expired.Count == 0, "A newer death of the slot did not replace the older pool and restart the wait.");
            Assert(!ledger.Take(3, Corpse, out _), "The older death's outcome took the newer death's pool.");
            Assert(ledger.Take(3, Newer, out BloodFXDeathPool newer) && HeadBurstSamePool(newer, second), "The newer death's outcome did not take its pool.");

            ledger.Defer(0, 1, Corpse, 50.0, true, first);
            ledger.Defer(1, 2, Newer, 50.0, true, second);
            ledger.Clear();
            ledger.Expire(1000.0, expired);
            Assert(ledger.Count == 0 && expired.Count == 0 && !ledger.Take(1, Newer, out _), "Clear left a held pool.");
        }

        private static void HeadBurstHoldsPool()
        {
            Assert(BloodFXHeadBurstPlan.HoldsPool(true, true, true), "A head crush death placed its pool at the kill.");
            Assert(!BloodFXHeadBurstPlan.HoldsPool(false, true, true), "A death of another cause on the head-gone ragdoll held its pool.");
            Assert(!BloodFXHeadBurstPlan.HoldsPool(true, false, true), "A Crushing death on another ragdoll (vanilla's crush) held its pool.");
            Assert(!BloodFXHeadBurstPlan.HoldsPool(true, true, false), "A machine not sent head crushes held a crushed body's pool.");
        }

        private static void HeadBurstPoolStages()
        {
            const int Corpse = 501;
            double message = BloodFXHeadBurstPlan.MessageWaitSeconds;
            double pool = BloodFXHeadBurstPlan.PoolWaitSeconds;
            var ledger = new BloodFXHeadBurstPoolLedger();
            var expired = new List<BloodFXWaitingPool>();
            BloodFXDeathPool first = HeadBurstPool(1f);

            ledger.Defer(2, 1, Corpse, 10.0, false, first);
            ledger.Expire(10.0 + message - 0.01, expired);
            Assert(expired.Count == 0, "A held pool gave up on its message before the message wait.");
            ledger.Expire(10.0 + message, expired);
            Assert(expired.Count == 1 && !expired[0].MessageQueued && HeadBurstSamePool(expired[0].Pool, first),
                "A held pool with no message queued did not go at the message wait.");

            ledger.Defer(2, 1, Corpse, 20.0, false, first);
            ledger.NoteQueued(5, 1, 20.2);
            ledger.NoteQueued(2, 2, 20.3);
            ledger.Expire(20.0 + message, expired);
            Assert(expired.Count == 1, "Another slot's or another death's queued message held the pool past its message wait.");

            ledger.Defer(2, 1, Corpse, 30.0, false, first);
            ledger.NoteQueued(2, 1, 30.4);
            ledger.Expire(30.0 + message, expired);
            Assert(expired.Count == 0, "A pool whose message was queued went at the message wait.");
            ledger.Expire(30.4 + pool - 0.01, expired);
            Assert(expired.Count == 0, "A pool gave up on its queued message before the queue's wait.");
            ledger.Expire(30.4 + pool, expired);
            Assert(expired.Count == 1 && expired[0].MessageQueued && ledger.Count == 0, "A pool waited past the queue's wait for its queued message.");

            // The host queues its own publish before the kill reaches the pool: the pool starts in the second stage.
            var queue = new BloodFXGibPartialQueue();
            queue.NoteDeath(3);
            Assert(queue.Enqueue(S2Crush(9u, slot: 3), 40.0) && queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 4u, slot: 6, replay: true), 40.0),
                "Setup: the crush or slot 6's replay was refused.");
            Assert(queue.HasLivePending(3) && !queue.HasLivePending(6) && !queue.HasLivePending(2),
                "HasLivePending missed the queued crush, or counted a replay or an empty slot.");
            ledger.Defer(3, queue.CurrentDeath(3), Corpse, 40.1, queue.HasLivePending(3), first);
            ledger.Expire(40.1 + message, expired);
            Assert(expired.Count == 0, "A pool whose crush was queued before the kill went at the message wait.");

            ledger.Defer(4, 1, Corpse, 50.0, false, first);
            ledger.NoteQueued(4, 1, 50.1);
            Assert(!ledger.Release(4, 2, out _) && ledger.Count == 2, "Another death's expired message released the slot's pool.");
            Assert(ledger.Release(4, 1, out BloodFXWaitingPool released) && released.Corpse == Corpse && HeadBurstSamePool(released.Pool, first),
                "An expired message did not release its death's pool.");
            Assert(!ledger.Release(4, 1, out _) && ledger.Count == 1, "A second expiry released a pool again, or took another slot's.");
        }

        // Death 1's live message still waits when its slot is revived and crushed again with no tick
        // between, and death 2's corpse is not ready yet when death 1's wait ends.
        private static void HeadBurstOrderEarlierDeathExpiry()
        {
            const int Slot = 2, Newer = 602;
            var queue = new BloodFXGibPartialQueue();
            var ledger = new BloodFXHeadBurstPoolLedger();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            Func<int, bool> noBody = slot => false;

            queue.NoteDeath(Slot);
            int oldDeath = queue.CurrentDeath(Slot);
            Assert(queue.Enqueue(S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: Slot), 0.0), "Setup: death 1's message was refused.");
            ledger.NoteQueued(Slot, oldDeath, 0.0);

            queue.NoteDeath(Slot);
            bool queued = queue.HasLivePending(Slot);
            Assert(!queued, "Death 1's message still waiting put death 2's pool straight into the second stage.");
            ledger.Defer(Slot, queue.CurrentDeath(Slot), Newer, 9.9, queued, HeadBurstPool(2f));

            int dropped = queue.Drain(10.0, noBody, ready, expired);
            Assert(dropped == 1 && expired.Count == 0 && ready.Count == 0,
                $"Death 1's message at its wait's end: {dropped} dropped, {expired.Count} expired, {ready.Count} ready; expected dropped, not expired.");
            Assert(ledger.Count == 1, "Death 2's pool left the ledger when death 1's message gave up.");
            Assert(!ledger.Release(Slot, oldDeath, out _) && ledger.Count == 1, "A release for death 1's message took death 2's pool.");
        }

        private static void HeadBurstOrderCrushQueued()
        {
            const int Slot = 3, Corpse = 501;
            var queue = new BloodFXGibPartialQueue();
            var ledger = new BloodFXHeadBurstPoolLedger();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            var placed = new List<BloodFXWaitingPool>();
            bool bodyUp = false;
            Func<int, bool> body = slot => bodyUp && slot == Slot;

            queue.NoteDeath(Slot);
            Assert(BloodFXHeadBurstPlan.HoldsPool(true, true, true), "The kill placed the crushed body's pool.");
            ledger.Defer(Slot, queue.CurrentDeath(Slot), Corpse, 0.0, queue.HasLivePending(Slot), HeadBurstPool(1f));
            ledger.Expire(0.5, placed);
            Assert(placed.Count == 0, "A tick placed the pool before its crush arrived.");

            BloodFXGibPartialMessage crush = S2Crush(9u, Slot);
            Assert(queue.Enqueue(crush, 0.6), "Setup: the crush was refused.");
            ledger.NoteQueued(Slot, queue.CurrentDeath(Slot), 0.6);
            double t = 0.6 + BloodFXHeadBurstPlan.MessageWaitSeconds;
            queue.Drain(t, body, ready, expired);
            ledger.Expire(t, placed);
            Assert(ready.Count == 0 && placed.Count == 0, "A tick at the message wait placed the pool while its crush waited for the ragdoll.");
            queue.Drain(t + 0.5, body, ready, expired);
            ledger.Expire(t + 0.5, placed);
            Assert(ready.Count == 0 && placed.Count == 0, "A tick past the message wait placed the pool while its crush waited for the ragdoll.");

            bodyUp = true;
            queue.Drain(t + 0.6, body, ready, expired);
            Assert(ready.Count == 1 && ready[0].DeathId == 9u, $"{ready.Count} message(s) were handed out once the corpse was ready; expected the crush.");
            string outcome = HeadBurstShow(ledger, ready[0], Corpse);
            Assert(outcome == "blast", $"The crush on its corpse gave the pool to the {outcome}; expected the blast.");
            ledger.Expire(1000.0, placed);
            Assert(placed.Count == 0 && ledger.Count == 0, "The pool the blast took was placed again.");
        }

        private static void HeadBurstOrderRevivedThenCrushed()
        {
            const int Slot = 2, Newer = 602;
            var queue = new BloodFXGibPartialQueue();
            var ledger = new BloodFXHeadBurstPoolLedger();
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            var shown = new List<string>();
            bool bodyUp = false;
            Func<int, bool> body = slot => bodyUp && slot == Slot;

            queue.NoteDeath(Slot);
            BloodFXGibPartialMessage old = S2Message(BloodFXGibKind.Partial, BloodFXGibPartialLimb.ArmLeft, deathId: 5u, slot: Slot);
            Assert(queue.Enqueue(old, 0.0), "Setup: the old message was refused.");
            ledger.NoteQueued(Slot, queue.CurrentDeath(Slot), 0.0);
            queue.Drain(0.5, body, ready, expired);
            Assert(ready.Count == 0 && queue.Count == 1, "Setup: the old message left before the revive.");

            // Revived, then dies again by a head crush; the corpse is ready a frame later, before the crush arrives.
            queue.NoteDeath(Slot);
            Assert(BloodFXHeadBurstPlan.HoldsPool(true, true, true), "The new crush death placed its pool at the kill.");
            ledger.Defer(Slot, queue.CurrentDeath(Slot), Newer, 2.0, queue.HasLivePending(Slot), HeadBurstPool(2f));
            bodyUp = true;
            int dropped = queue.Drain(2.05, body, ready, expired);
            Assert(dropped == 1 && queue.Count == 0, "The new death did not drop the slot's old live message.");
            foreach (BloodFXGibPartialMessage message in ready)
                shown.Add(message.DeathId + ":" + HeadBurstShow(ledger, message, Newer));

            BloodFXGibPartialMessage crush = S2Crush(9u, Slot);
            Assert(queue.Enqueue(crush, 2.1), "Setup: the new crush was refused.");
            ledger.NoteQueued(Slot, queue.CurrentDeath(Slot), 2.1);
            Assert(!queue.Enqueue(old, 2.15), "The dropped old message was queued again.");
            queue.Drain(2.2, body, ready, expired);
            foreach (BloodFXGibPartialMessage message in ready)
                shown.Add(message.DeathId + ":" + HeadBurstShow(ledger, message, Newer));

            Assert(shown.Count == 1 && shown[0] == "9:blast", $"The new corpse showed [{string.Join(", ", shown)}]; expected the crush alone, its blast taking the pool.");
            Assert(ledger.Count == 0, "The new pool still waits after its blast.");
        }

        // One ready message shown on corpse as the Partial network's tick shows it: the apply plays the
        // blast, which takes the corpse's pool to where its blood lands, and the release after the
        // apply takes what is left to the kill spot.
        private static string HeadBurstShow(BloodFXHeadBurstPoolLedger ledger, in BloodFXGibPartialMessage message, int corpse)
        {
            if (BloodFXGibPartialApply.Decide(message, BloodFXGibRagdollVariant.HeadGone).HeadBurst && ledger.Take(message.Slot, corpse, out _))
                return "blast";

            return ledger.Take(message.Slot, corpse, out _) ? "kill spot" : "nothing";
        }

        private static BloodFXDeathPool HeadBurstPool(float x)
        {
            return new BloodFXDeathPool(new Vector3(x, 0f, -x), Vector3.up, x > 1f, 1.4f + x / 10f);
        }

        private static bool HeadBurstSamePool(in BloodFXDeathPool a, in BloodFXDeathPool b)
        {
            return a.Point.Equals(b.Point) && a.Normal.Equals(b.Normal) && a.Aboard == b.Aboard && a.Width.Equals(b.Width);
        }

        private static void AssertClose(Vector3 actual, Vector3 expected, string what)
        {
            Assert(Vector3.Distance(actual, expected) < 0.0001f, $"{what} gave {actual.ToString("0.0000")}, expected {expected.ToString("0.0000")}.");
        }
    }
}
