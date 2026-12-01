using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXGibImpactRegression
{
    /// <summary>
    /// #1571 Track B impact tears: the contact decision (threshold, window, pin, hold, dedupe,
    /// cap), the host ledger and its join merge, the GibTear.v1 codec, the peer queue's order and
    /// corpse binding, the joiner's queue for a Split corpse's tears and the policy decision that
    /// turns impact tears off for a lobby with a peer that lacks them.
    /// </summary>
    internal static class Program
    {
        private const BloodFXGibPartialLimb Arm = BloodFXGibPartialLimb.ArmLeft;
        private const BloodFXGibPartialLimb Leg = BloodFXGibPartialLimb.LegRight;
        private const int Slot = 1;
        private const int Body = 4242;

        private static readonly BloodFXGibImpactRules Defaults = BloodFXGibImpactRules.Defaults;
        private static readonly BloodFXGibVec3 Up = new BloodFXGibVec3(0f, 1f, 0f);

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("the 1.32 m spawn drop's ~5 m/s floor contact never tears at the default", SpawnDropNeverTears);
            Run("a 15 m/s contact along the normal tears at the default 14 m/s", FifteenTears);
            Run("only the speed along the contact normal counts", OnlyNormalSpeedCounts);
            Run("a contact after the window, or before the spawn, does not tear", WindowExpiry);
            Run("a limb whose chain holds the pin, or a held body, does not tear", PinAndHoldExcluded);
            Run("kinematic parts, gib pieces and the corpse's own parts do not tear", OtherExclusions);
            Run("a torn limb and rules that are off do not tear", TornAndOff);
            Run("the ledger tears each limb once and stops at max limbs, in sequence", LedgerDedupeAndCap);
            Run("a new corpse of the slot starts a fresh ledger entry", LedgerNewCorpse);
            Run("GibTear.v1 round-trips and refuses malformed payloads", TearRoundTrip);
            Run("the peer queue hands tears out in host order, once each", QueueOrderAndDedupe);
            Run("the queue refuses an older death's tear once the slot showed a newer one", QueueRefusesOlderDeath);
            Run("a queued tear is void when its slot leaves, is revived, or holds another death's corpse; it waits for the next corpse, never a stale one",
                QueuedTearBindsToItsCorpse);
            Run("the join merge folds torn limbs into the slot's replay or adds one", JoinMerge);
            Run("an older joiner only gets merges that keep the live shape", JoinMergeOlderPeer);
            Run("a Split corpse's impact-torn arm reaches a capable joiner as Split + Tear(arm), an older one as Split only; the joiner's queue keeps both",
                SplitJoinGetsTearReplay);
            Run("a merged multi-limb Partial replay decodes; a live one does not", ReplayShape);
            Run("Policy.v4 round-trips the impact rules; Policy.v3 carries none", PolicyV4RoundTrip);
            Run("a peer without impact tears turns them off lobby-wide, gibs stay on", PeerLackingFeatureDisablesImpact);
            Run("impact rules clamp and reject out-of-range values", RulesClampAndReject);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX impact regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX impact regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ decision

        private static void SpawnDropNeverTears()
        {
            // sqrt(2 * 9.81 * 1.32) = 5.09 m/s straight into the floor.
            float drop = (float)Math.Sqrt(2.0 * 9.81 * 1.32);
            Assert(drop > 5f && drop < 5.2f, $"The spawn drop speed is {drop}.");
            AssertVerdict(Contact(Arm, 0.5f, new BloodFXGibVec3(0f, drop, 0f)), BloodFXGibImpactVerdict.TooSlow, "spawn drop");

            // Even a few times the drop stays below the default.
            AssertVerdict(Contact(Arm, 0.5f, new BloodFXGibVec3(0f, 13.9f, 0f)), BloodFXGibImpactVerdict.TooSlow, "13.9 m/s");
        }

        private static void FifteenTears()
        {
            AssertVerdict(Contact(Arm, 0.5f, new BloodFXGibVec3(0f, -15f, 0f)), BloodFXGibImpactVerdict.Tear, "15 m/s (sign ignored)");
            AssertVerdict(Contact(Leg, 1.9f, new BloodFXGibVec3(0f, 14f, 0f)), BloodFXGibImpactVerdict.Tear, "exactly 14 m/s");
        }

        private static void OnlyNormalSpeedCounts()
        {
            // 30 m/s sliding along the floor (tangent) is not an impact.
            AssertVerdict(Contact(Arm, 0.5f, new BloodFXGibVec3(30f, 0f, 0f)), BloodFXGibImpactVerdict.TooSlow, "30 m/s tangent");

            // A normal that is not unit length is normalised.
            float speed = BloodFXGibImpactDecision.NormalSpeed(new BloodFXGibVec3(0f, 15f, 0f), new BloodFXGibVec3(0f, 2f, 0f));
            Assert(Math.Abs(speed - 15f) < 0.001f, $"A 2-long normal gave {speed} m/s, expected 15.");

            // No contact point: no normal, nothing to project on.
            Assert(BloodFXGibImpactDecision.NormalSpeed(new BloodFXGibVec3(0f, 50f, 0f), default) == 0f, "A zero normal gave a speed.");
            Assert(BloodFXGibImpactDecision.NormalSpeed(new BloodFXGibVec3(float.NaN, 50f, 0f), Up) == 0f, "A NaN velocity gave a speed.");
        }

        private static void WindowExpiry()
        {
            var fast = new BloodFXGibVec3(0f, 20f, 0f);
            AssertVerdict(Contact(Arm, 2f, fast), BloodFXGibImpactVerdict.Tear, "at the window's end");
            AssertVerdict(Contact(Arm, 2.01f, fast), BloodFXGibImpactVerdict.OutsideWindow, "past the window");
            AssertVerdict(Contact(Arm, -0.01f, fast), BloodFXGibImpactVerdict.OutsideWindow, "before the spawn");
            AssertVerdict(Contact(Arm, float.NaN, fast), BloodFXGibImpactVerdict.OutsideWindow, "NaN seconds");
        }

        private static void PinAndHoldExcluded()
        {
            var fast = new BloodFXGibVec3(0f, 20f, 0f);
            AssertVerdict(Contact(Arm, 0.5f, fast, chainHoldsPin: true), BloodFXGibImpactVerdict.PinChain, "pin chain");
            AssertVerdict(Contact(Arm, 0.5f, fast, held: true), BloodFXGibImpactVerdict.BodyHeld, "held body");
        }

        private static void OtherExclusions()
        {
            var fast = new BloodFXGibVec3(0f, 20f, 0f);
            AssertVerdict(Contact(Arm, 0.5f, fast, kinematic: true), BloodFXGibImpactVerdict.Kinematic, "kinematic part");
            AssertVerdict(Contact(Arm, 0.5f, fast, otherIgnored: true), BloodFXGibImpactVerdict.IgnoredCollider, "ignored collider");
            AssertVerdict(Contact(BloodFXGibPartialLimb.None, 0.5f, fast), BloodFXGibImpactVerdict.NotALimb, "no limb");
            AssertVerdict(Contact(Arm | Leg, 0.5f, fast), BloodFXGibImpactVerdict.NotALimb, "two limbs");
        }

        private static void TornAndOff()
        {
            var fast = new BloodFXGibVec3(0f, 20f, 0f);
            AssertVerdict(Contact(Arm, 0.5f, fast, torn: Arm), BloodFXGibImpactVerdict.LimbTorn, "torn limb");
            AssertVerdict(Contact(Arm, 0.5f, fast, impactTears: 2), BloodFXGibImpactVerdict.CapReached, "cap reached");
            Assert(
                BloodFXGibImpactDecision.Decide(BloodFXGibImpactRules.Off, Contact(Arm, 0.5f, fast)) == BloodFXGibImpactVerdict.Off,
                "Rules that are off let a limb tear.");
            Assert(
                BloodFXGibImpactDecision.Decide(new BloodFXGibImpactRules(14f, 2f, 0), Contact(Arm, 0.5f, fast)) == BloodFXGibImpactVerdict.Off,
                "Max limbs 0 let a limb tear.");
        }

        // ------------------------------------------------------------------ ledger

        private static void LedgerDedupeAndCap()
        {
            var ledger = new BloodFXGibImpactLedger();
            Assert(ledger.TryTear(Slot, Body, 9u, Arm, 2, out byte first) && first == 1, "The first tear did not get sequence 1.");
            Assert(!ledger.TryTear(Slot, Body, 9u, Arm, 2, out byte again) && again == 0, "The same limb tore twice.");
            Assert(ledger.TryTear(Slot, Body, 9u, Leg, 2, out byte second) && second == 2, "The second limb did not get sequence 2.");
            Assert(!ledger.TryTear(Slot, Body, 9u, BloodFXGibPartialLimb.Head, 2, out _), "A third limb tore past max limbs 2.");
            Assert(ledger.TearCount(Slot, Body) == 2 && ledger.TornLimbs(Slot, Body) == (Arm | Leg), "The ledger lost a tear.");
            Assert(!ledger.TryTear(Slot, Body, 10u, BloodFXGibPartialLimb.Head, 5, out _), "A tear under another deathId joined the corpse.");
            Assert(ledger.RemoveSlot(Slot) && ledger.Count == 0 && ledger.DeathIdOf(Slot, Body) == 0u, "RemoveSlot kept the entry.");
        }

        private static void LedgerNewCorpse()
        {
            var ledger = new BloodFXGibImpactLedger();
            ledger.TryTear(Slot, Body, 9u, Arm, 1, out _);
            Assert(ledger.TryTear(Slot, Body + 1, 12u, Arm, 1, out byte sequence) && sequence == 1, "A revived slot's new corpse could not tear.");
            Assert(ledger.Count == 1 && ledger.DeathIdOf(Slot, Body + 1) == 12u && ledger.DeathIdOf(Slot, Body) == 0u, "The old corpse's entry stayed.");
        }

        // ------------------------------------------------------------------ wire

        private static void TearRoundTrip()
        {
            BloodFXGibTear sent = Tear(77u, Slot, Leg, 2);
            byte[] bytes = Encode(sent);
            Assert(bytes.Length == BloodFXGibTear.PayloadBytes, $"GibTear.v1 is {bytes.Length} bytes, expected {BloodFXGibTear.PayloadBytes}.");
            Assert(bytes.Length <= BloodFXWire.GibTear.MaxPayloadBytes, "GibTear.v1 does not fit its ceiling.");
            Assert(BloodFXWire.GibTear.Allows(BloodFXWireDirection.ToClients) && !BloodFXWire.GibTear.Allows(BloodFXWireDirection.ToServer),
                "GibTear.v1 must travel host to clients only.");
            Assert(Decode(bytes, bytes.Length, out BloodFXGibTear back), "A valid GibTear.v1 was rejected.");
            Assert(back.DeathId == 77u && back.Slot == Slot && back.Limb == Leg && back.Sequence == 2 && back.Seed == sent.Seed
                   && back.Velocity.X == sent.Velocity.X && back.ContactPoint.Z == sent.ContactPoint.Z
                   && back.SuitId == sent.SuitId && back.LifetimeSeconds == sent.LifetimeSeconds,
                "GibTear.v1 lost a field.");

            Assert(!Decode(bytes, bytes.Length - 1, out _), "A truncated GibTear.v1 decoded.");
            Assert(!Decode(Encode(Tear(0u, Slot, Leg, 1)), BloodFXGibTear.PayloadBytes, out _), "deathId 0 decoded.");
            Assert(!Decode(Encode(Tear(5u, Slot, Arm | Leg, 1)), BloodFXGibTear.PayloadBytes, out _), "Two limbs decoded.");
            Assert(!Decode(Encode(Tear(5u, Slot, Leg, 0)), BloodFXGibTear.PayloadBytes, out _), "Sequence 0 decoded.");
            Assert(!Decode(Encode(Tear(5u, Slot, Leg, BloodFXGibImpactRules.MaxLimbCount + 1)), BloodFXGibTear.PayloadBytes, out _),
                "A sequence past every limb decoded.");
        }

        // ------------------------------------------------------------------ queue

        private static void QueueOrderAndDedupe()
        {
            var queue = new BloodFXGibTearQueue();
            Assert(queue.Enqueue(Tear(5u, Slot, Leg, 2), 0.0, CorpseOf(Slot, false)), "The second tear was refused.");
            Assert(queue.Enqueue(Tear(5u, Slot, Arm, 1), 0.0, CorpseOf(Slot, false)), "The first tear was refused.");
            Assert(!queue.Enqueue(Tear(5u, Slot, Arm, 1), 0.0, CorpseOf(Slot, false)), "A pending duplicate was queued.");

            var ready = new List<BloodFXGibTear>();
            var expired = new List<BloodFXGibTear>();
            var voided = new List<BloodFXGibTear>();
            queue.Drain(0.1, slot => CorpseOf(slot, false), ready, expired, voided);
            Assert(ready.Count == 0 && expired.Count == 0 && voided.Count == 0 && queue.Count == 2, "Tears left before their body was ready.");

            queue.Drain(0.2, slot => CorpseOf(slot, true), ready, expired, voided);
            Assert(ready.Count == 2 && ready[0].Sequence == 1 && ready[1].Sequence == 2, "Tears did not come out in the host's order.");
            Assert(!queue.Enqueue(Tear(5u, Slot, Arm, 1), 0.3, CorpseOf(Slot, true)), "A shown tear was queued again.");

            queue.Enqueue(Tear(6u, Slot + 1, Arm, 1), 1.0, CorpseOf(Slot + 1, false));
            queue.Drain(1.0 + BloodFXGibTearQueue.MaxWaitSeconds, slot => CorpseOf(slot, false), ready, expired, voided);
            Assert(ready.Count == 0 && expired.Count == 1 && voided.Count == 0 && queue.Count == 0, "A tear past the wait did not expire.");
        }

        private static void QueueRefusesOlderDeath()
        {
            var queue = new BloodFXGibTearQueue();
            var ready = new List<BloodFXGibTear>();
            var expired = new List<BloodFXGibTear>();
            var voided = new List<BloodFXGibTear>();
            queue.Enqueue(Tear(9u, Slot, Arm, 1), 0.0, CorpseOf(Slot, true));
            queue.Drain(0.0, slot => CorpseOf(slot, true), ready, expired, voided);
            Assert(!queue.Enqueue(Tear(8u, Slot, Leg, 1), 0.1, CorpseOf(Slot, true)), "An older death's late tear was queued for the slot.");
            Assert(queue.Enqueue(Tear(8u, Slot + 1, Leg, 1), 0.1, CorpseOf(Slot + 1, true)), "Another slot's tear was refused.");

            queue.Clear();
            Assert(queue.Enqueue(Tear(8u, Slot, Leg, 1), 0.2, CorpseOf(Slot, true)), "Clear kept the slot's newest death.");
        }

        // Finding 1 of the Track B review: a tear waiting for its corpse must never tear the
        // corpse of the slot's next death, whatever happened to the slot meanwhile.
        private static void QueuedTearBindsToItsCorpse()
        {
            const int OldBody = Body;
            const int NewBody = Body + 50;
            var ready = new List<BloodFXGibTear>();
            var expired = new List<BloodFXGibTear>();
            var voided = new List<BloodFXGibTear>();
            BloodFXGibTearSlotView view = default;
            Func<int, BloodFXGibTearSlotView> slotView = slot => slot == Slot ? view : CorpseOf(slot, false);

            // The slot disconnects (or goes to a joiner) while the tear waits; a replacement corpse
            // is ready a moment later. Only the slot's tears go, and a late copy is refused.
            var queue = new BloodFXGibTearQueue();
            queue.Enqueue(Tear(5u, Slot, Arm, 1), 0.0, DeadOn(OldBody, false));
            queue.Enqueue(Tear(6u, Slot + 1, Leg, 1), 0.0, CorpseOf(Slot + 1, false));
            Assert(queue.DropSlot(Slot) == 1 && queue.Count == 1, $"DropSlot left {queue.Count} tear(s), expected the other slot's alone.");
            Assert(!queue.Enqueue(Tear(5u, Slot, Arm, 1), 0.1, DeadOn(OldBody, false)), "A dropped tear's late copy was queued again.");
            view = DeadOn(NewBody, true);
            queue.Drain(0.2, slotView, ready, expired, voided);
            Assert(ready.Count == 0, "A tear dropped on disconnect tore the replacement corpse.");

            // Another mod revives the player (no ReviveDeadPlayers, so no round clear): the tear is
            // void at the first tick that sees the slot alive, before the next death's corpse.
            queue = new BloodFXGibTearQueue();
            queue.Enqueue(Tear(7u, Slot, Arm, 1), 0.0, DeadOn(OldBody, false));
            view = Alive(OldBody);
            queue.Drain(0.1, slotView, ready, expired, voided);
            Assert(voided.Count == 1 && voided[0].DeathId == 7u && queue.Count == 0, "A revived slot's tear kept waiting.");
            view = DeadOn(NewBody, true);
            queue.Drain(0.2, slotView, ready, expired, voided);
            Assert(ready.Count == 0, "A revived slot's tear tore its next corpse.");

            // A tear that came before this peer saw the death binds to the first corpse; the slot
            // alive again afterwards voids it too.
            queue.Enqueue(Tear(8u, Slot, Arm, 1), 1.0, Alive(OldBody));
            view = DeadOn(NewBody, false);
            queue.Drain(1.1, slotView, ready, expired, voided);
            view = Alive(NewBody);
            queue.Drain(1.2, slotView, ready, expired, voided);
            Assert(voided.Count == 1 && voided[0].DeathId == 8u && queue.Count == 0, "A tear bound after its arrival survived a revive.");

            // The slot's deadBody becomes another death's corpse with no tick seeing it alive.
            queue.Enqueue(Tear(9u, Slot, Leg, 1), 2.0, DeadOn(OldBody, false));
            view = DeadOn(NewBody, true);
            queue.Drain(2.1, slotView, ready, expired, voided);
            Assert(ready.Count == 0 && voided.Count == 1 && voided[0].DeathId == 9u, "Another death's ready corpse took the tear.");

            // Contrast: the tear's own corpse takes it once ready, and a tear that came while the
            // slot still named its last death's corpse skips that one and waits for the new corpse.
            queue.Enqueue(Tear(10u, Slot, Arm, 1), 3.0, DeadOn(NewBody, false));
            view = DeadOn(NewBody, true);
            queue.Drain(3.1, slotView, ready, expired, voided);
            Assert(ready.Count == 1 && ready[0].DeathId == 10u && voided.Count == 0, "A tear's own corpse did not take it.");

            queue.Enqueue(Tear(11u, Slot, Arm, 1), 4.0, Alive(NewBody));
            view = DeadOn(NewBody, true);
            queue.Drain(4.1, slotView, ready, expired, voided);
            Assert(ready.Count == 0 && voided.Count == 0 && queue.Count == 1, "A tear that came while the slot was alive took the stale corpse.");
            view = DeadOn(NewBody + 1, true);
            queue.Drain(4.2, slotView, ready, expired, voided);
            Assert(ready.Count == 1 && ready[0].DeathId == 11u, "A tear that came before the death did not take the death's corpse.");
        }

        // ------------------------------------------------------------------ late join

        private static void JoinMerge()
        {
            var ledger = new BloodFXGibImpactLedger();
            ledger.TryTear(Slot, Body, 9u, Leg, 2, out _);
            ledger.TryTear(Slot, Body, 9u, BloodFXGibPartialLimb.Head, 2, out _);
            ledger.TryTear(Slot + 1, Body + 1, 10u, Arm, 2, out _);

            byte partialOnly = BloodFXGibKinds.Bit(BloodFXGibKind.Partial);
            var replays = new List<BloodFXGibPartialMessage> { PartialReplay(3u, Slot, BloodFXGibKind.Partial, Arm) };

            ledger.MergeForJoin(replays, partialOnly, true);
            Assert(replays.Count == 2, $"The merge made {replays.Count} replays, expected 2.");
            Assert(replays[0].DeathId == 3u && replays[0].Replay && replays[0].Limbs == (Arm | Leg | BloodFXGibPartialLimb.Head),
                "The slot's Partial replay did not gain the impact-torn limbs.");
            Assert(replays[1].DeathId == 10u && replays[1].Slot == Slot + 1 && replays[1].Kind == BloodFXGibKind.Partial
                   && replays[1].Replay && replays[1].Limbs == Arm,
                "A slot with only impact tears got no replay of its own.");

            var none = new List<BloodFXGibPartialMessage>();
            ledger.MergeForJoin(none, 0, true);
            Assert(none.Count == 0, "A joiner without the Partial kind got an impact replay.");
        }

        private static void JoinMergeOlderPeer()
        {
            var ledger = new BloodFXGibImpactLedger();
            ledger.TryTear(Slot, Body, 9u, Leg, 2, out _);
            ledger.TryTear(Slot + 1, Body + 1, 10u, Arm, 2, out _);
            ledger.TryTear(Slot + 1, Body + 1, 10u, Leg, 2, out _);

            byte partialOnly = BloodFXGibKinds.Bit(BloodFXGibKind.Partial);
            var replays = new List<BloodFXGibPartialMessage> { PartialReplay(3u, Slot, BloodFXGibKind.Partial, Arm) };
            ledger.MergeForJoin(replays, partialOnly, false);
            Assert(replays.Count == 1 && replays[0].Limbs == Arm,
                "An older joiner got a two-limb Partial replay its decoder refuses, or a two-limb replay of its own.");

            var single = new BloodFXGibImpactLedger();
            single.TryTear(Slot, Body, 9u, Leg, 2, out _);
            var fresh = new List<BloodFXGibPartialMessage>();
            single.MergeForJoin(fresh, partialOnly, false);
            Assert(fresh.Count == 1 && fresh[0].Limbs == Leg, "An older joiner did not get a one-limb Partial replay.");
        }

        // Finding 2 of the Track B review: a Split replay hides nothing and keeps its shape, so a
        // joiner that reads impact tears needs the torn limbs on a replay of their own.
        private static void SplitJoinGetsTearReplay()
        {
            var ledger = new BloodFXGibImpactLedger();
            ledger.TryTear(Slot, Body, 12u, Arm, 2, out _);
            byte kinds = (byte)(BloodFXGibKinds.Bit(BloodFXGibKind.Partial) | BloodFXGibKinds.Bit(BloodFXGibKind.Split));

            var capable = new List<BloodFXGibPartialMessage> { PartialReplay(4u, Slot, BloodFXGibKind.Split, BloodFXGibPartialLimb.None) };
            ledger.MergeForJoin(capable, kinds, true);
            Assert(capable.Count == 2, $"A capable joiner got {capable.Count} replay(s) for the Split corpse, expected Split + Tear.");
            Assert(capable[0].Kind == BloodFXGibKind.Split && capable[0].DeathId == 4u && capable[0].Limbs == BloodFXGibPartialLimb.None
                   && capable[0].Replay,
                "The Split replay changed.");
            BloodFXGibPartialMessage tear = capable[1];
            Assert(tear.Kind == BloodFXGibKind.Tear && tear.DeathId == 12u && tear.Slot == Slot && tear.Limbs == Arm && tear.Replay,
                $"The Split's impact tear replay is {tear.Kind} #{tear.DeathId} slot {tear.Slot} {tear.Limbs}, expected Tear #12 slot {Slot} {Arm}.");

            var older = new List<BloodFXGibPartialMessage> { PartialReplay(4u, Slot, BloodFXGibKind.Split, BloodFXGibPartialLimb.None) };
            ledger.MergeForJoin(older, kinds, false);
            Assert(older.Count == 1 && older[0].Kind == BloodFXGibKind.Split && older[0].Limbs == BloodFXGibPartialLimb.None,
                "An older joiner got more than the Split replay, or a changed one.");

            // The joiner's queue keeps both, Split first, whether the Split's deathId is lower or
            // higher than the impact tears' (a claim held past the first contact certifies later).
            var ready = new List<BloodFXGibPartialMessage>();
            var expired = new List<BloodFXGibPartialPending>();
            foreach (uint splitDeath in new[] { 4u, 20u })
            {
                var queue = new BloodFXGibPartialQueue();
                Assert(queue.Enqueue(PartialReplay(splitDeath, Slot, BloodFXGibKind.Split, BloodFXGibPartialLimb.None), 0.0),
                    $"Split replay #{splitDeath} was refused.");
                Assert(queue.Enqueue(tear, 0.0) && queue.Count == 2, $"The Tear replay was refused or replaced Split replay #{splitDeath}.");
                queue.Drain(0.1, _ => true, ready, expired);
                Assert(ready.Count == 2 && ready[0].Kind == BloodFXGibKind.Split && ready[1].Kind == BloodFXGibKind.Tear && ready[1].Limbs == Arm,
                    $"With Split replay #{splitDeath} the joiner's queue handed out {ready.Count} message(s), expected Split then Tear(arm).");
            }
        }

        private static void ReplayShape()
        {
            BloodFXGibPartialLimb two = Arm | Leg;
            Assert(BloodFXGibPartialMessage.IsValidShape(BloodFXGibKind.Partial, two, true), "A merged replay shape is refused.");
            Assert(!BloodFXGibPartialMessage.IsValidShape(BloodFXGibKind.Partial, two, false), "A live two-limb Partial is accepted.");
            Assert(!BloodFXGibPartialMessage.IsValidShape(BloodFXGibKind.Split, Arm, true), "A Split replay with a limb is accepted.");
            Assert(!BloodFXGibPartialMessage.IsValidShape(BloodFXGibKind.Partial, BloodFXGibPartialLimb.None, true), "An empty replay is accepted.");

            BloodFXGibPartialMessage merged = PartialReplay(3u, Slot, BloodFXGibKind.Partial, two);
            var writer = new BloodFXWireWriter(BloodFXWire.GibPartial.MaxPayloadBytes);
            merged.Write(writer);
            Assert(BloodFXWireReader.TryOpen(writer.Buffer, writer.Length, BloodFXWire.GibPartial.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader)
                   && BloodFXGibPartialMessage.TryRead(ref reader, out BloodFXGibPartialMessage back) && back.Limbs == two && back.Replay,
                "A merged two-limb Partial replay did not decode.");

            BloodFXGibPartialMessage live = new BloodFXGibPartialMessage(3u, Slot, BloodFXGibKind.Partial, two, false, 1u, default, 0, 10f);
            live.Write(writer);
            Assert(!(BloodFXWireReader.TryOpen(writer.Buffer, writer.Length, BloodFXWire.GibPartial.MaxPayloadBytes, BloodFXWire.SchemaV1, out reader)
                     && BloodFXGibPartialMessage.TryRead(ref reader, out _)),
                "A live two-limb Partial decoded.");
        }

        // ------------------------------------------------------------------ policy

        private static void PolicyV4RoundTrip()
        {
            BloodFXPolicy policy = AllowedPolicy(withFeature: true);
            Assert(policy.HasImpactRules && policy.Impact.SameContentAs(Defaults), "The decided policy lost the impact rules.");

            var writer = new BloodFXWireWriter(BloodFXWire.PolicyV4.MaxPayloadBytes);
            policy.WriteV4(writer);
            Assert(writer.Length == BloodFXPolicy.PayloadBytesV4, $"Policy.v4 is {writer.Length} bytes, expected {BloodFXPolicy.PayloadBytesV4}.");
            BloodFXPolicy back = default;
            Assert(BloodFXWireReader.TryOpen(writer.Buffer, writer.Length, BloodFXWire.PolicyV4.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader)
                   && BloodFXPolicy.TryReadV4(ref reader, out back),
                "A valid Policy.v4 was rejected.");
            Assert(back.HasImpactRules && back.Impact.SameContentAs(Defaults) && back.SameContentAs(policy), "Policy.v4 lost a field.");

            var v3 = new BloodFXWireWriter(BloodFXWire.PolicyV3.MaxPayloadBytes);
            policy.WriteV3(v3);
            Assert(BloodFXWireReader.TryOpen(v3.Buffer, v3.Length, BloodFXWire.PolicyV3.MaxPayloadBytes, BloodFXWire.SchemaV1, out reader)
                   && BloodFXPolicy.TryReadV3(ref reader, out BloodFXPolicy older) && !older.HasImpactRules,
                "A Policy.v3 copy carried impact rules.");
        }

        private static void PeerLackingFeatureDisablesImpact()
        {
            BloodFXPolicy without = AllowedPolicy(withFeature: false);
            Assert(without.GibAllowed, "A peer without impact tears turned gib deaths off.");
            Assert(!without.Impact.IsOn, "A peer without impact tears left them on.");

            BloodFXPolicy with = AllowedPolicy(withFeature: true);
            Assert(with.GibAllowed && with.Impact.IsOn, "Every peer with impact tears still left them off.");
        }

        private static void RulesClampAndReject()
        {
            BloodFXGibImpactRules clamped = BloodFXGibImpactRules.Clamped(float.NaN, 99f, 9);
            Assert(clamped.Velocity == 0f && clamped.WindowSeconds == BloodFXGibImpactRules.MaxWindowSeconds
                   && clamped.MaxLimbs == BloodFXGibImpactRules.MaxLimbCount && !clamped.IsOn,
                "Clamped did not clamp.");

            var writer = new BloodFXWireWriter(32);
            writer.Begin(BloodFXWire.SchemaV1);
            new BloodFXGibImpactRules(14f, 2f, 9).Write(writer);
            Assert(BloodFXWireReader.TryOpen(writer.Buffer, writer.Length, 32, BloodFXWire.SchemaV1, out BloodFXWireReader reader)
                   && !BloodFXGibImpactRules.TryRead(ref reader, out _),
                "Rules with nine limbs decoded.");
        }

        // ------------------------------------------------------------------ helpers

        private static BloodFXPolicy AllowedPolicy(bool withFeature)
        {
            var peers = new BloodFXCapabilityRegistry();
            peers.Reset(0ul);
            peers.MarkConnected(1ul);
            peers.Announce(1ul, new BloodFXHello(BloodFXHello.ProtocolV1, (BloodFXCapabilities)0xFF, "1.1.1"));
            if (withFeature)
                peers.AnnounceFeatures(1ul, BloodFXFeatures.GibImpactTear);

            var inputs = new BloodFXPolicyInputs(true, true, true, 1u << 3, 60f, BloodFXGibRules.Defaults(7u, 0x3E), Defaults);
            return BloodFXPolicyDecision.Decide(inputs, peers, out _);
        }

        private static BloodFXGibImpactContact Contact(
            BloodFXGibPartialLimb limb,
            float seconds,
            BloodFXGibVec3 relativeVelocity,
            BloodFXGibPartialLimb torn = BloodFXGibPartialLimb.None,
            int impactTears = 0,
            bool held = false,
            bool chainHoldsPin = false,
            bool kinematic = false,
            bool otherIgnored = false)
        {
            return new BloodFXGibImpactContact(limb, seconds, torn, impactTears, held, chainHoldsPin, kinematic, otherIgnored, relativeVelocity, Up);
        }

        private static void AssertVerdict(in BloodFXGibImpactContact contact, BloodFXGibImpactVerdict expected, string what)
        {
            BloodFXGibImpactVerdict got = BloodFXGibImpactDecision.Decide(Defaults, contact);
            Assert(got == expected, $"{what}: got {got}, expected {expected}.");
        }

        private static BloodFXGibTearSlotView DeadOn(int bodyId, bool ready)
        {
            return new BloodFXGibTearSlotView(true, bodyId, ready);
        }

        private static BloodFXGibTearSlotView Alive(int staleBodyId)
        {
            return new BloodFXGibTearSlotView(false, staleBodyId, false);
        }

        // The slot's one corpse throughout: each slot its own.
        private static BloodFXGibTearSlotView CorpseOf(int slot, bool ready)
        {
            return DeadOn(Body + slot, ready);
        }

        private static BloodFXGibTear Tear(uint deathId, int slot, BloodFXGibPartialLimb limb, int sequence)
        {
            return new BloodFXGibTear(
                deathId, slot, limb, (byte)sequence, 0xC0FFEEu,
                new BloodFXGibVec3(1f, 2f, 3.5f), new BloodFXGibVec3(4.25f, -1f, 0.5f), 3, 60f);
        }

        private static BloodFXGibPartialMessage PartialReplay(uint deathId, int slot, BloodFXGibKind kind, BloodFXGibPartialLimb limbs)
        {
            return new BloodFXGibPartialMessage(deathId, slot, kind, limbs, true, 1u, default, 0, 10f);
        }

        private static byte[] Encode(in BloodFXGibTear tear)
        {
            var writer = new BloodFXWireWriter(BloodFXWire.GibTear.MaxPayloadBytes);
            tear.Write(writer);
            var bytes = new byte[writer.Length];
            Array.Copy(writer.Buffer, bytes, writer.Length);
            return bytes;
        }

        private static bool Decode(byte[] bytes, int length, out BloodFXGibTear tear)
        {
            tear = default;
            return BloodFXWireReader.TryOpen(bytes, length, BloodFXWire.GibTear.MaxPayloadBytes, BloodFXWire.SchemaV1, out BloodFXWireReader reader)
                   && BloodFXGibTear.TryRead(ref reader, out tear);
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
    }
}
