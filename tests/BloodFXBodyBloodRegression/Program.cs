using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace BloodFXBodyBloodRegression
{
    /// <summary>
    /// #1301 body blood: the wound gate against the cosmetic limiter, the bone selector, and the
    /// per-player wound queue's cap, FIFO and first-person mirror pairing; #1843: the local body
    /// projector gate and the shin clearance. Drives the linked production classes with explicit
    /// clocks and seeded rolls.
    /// </summary>
    internal static class Program
    {
        // The director's numbers: DuplicateSuppressionSeconds, the PvP direction stash window, and the
        // default "Max Blood Bursts Per Second".
        private const double Duplicate = 0.12;
        private const double StashWindow = 1.5;
        private const double DefaultEventsPerSecond = 2.0;

        private const int PlayerA = 101;
        private const int PlayerB = 202;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("rate-limited hits still become wounds", RateLimitedHitsStillBecomeWounds);
            Run("cosmetic limiter keeps its fixed window", CosmeticLimiterKeepsFixedWindow);
            Run("true duplicate inside the window is rejected", TrueDuplicateIsRejected);
            Run("wound exactly at the window boundary is distinct", WoundAtWindowBoundaryIsDistinct);
            Run("rejected duplicate does not extend the window", RejectedDuplicateDoesNotExtendWindow);
            Run("players are gated independently", PlayersAreGatedIndependently);
            Run("no rate limit keeps the duplicate floor", NoRateLimitKeepsDuplicateFloor);
            Run("death limits bursts but not wounds", DeathLimitsBurstsButNotWounds);
            Run("stashed direction is taken once inside its window", StashedDirectionTakenOnce);
            Run("stashed direction expires", StashedDirectionExpires);
            Run("newer stash replaces older", NewerStashReplacesOlder);
            Run("stash belongs to one player", StashBelongsToOnePlayer);
            Run("zero direction is not stashed", ZeroDirectionIsNotStashed);
            Run("clear forgets wounds, bursts and stashes", ClearForgetsEverything);
            Run("a critical edge right after a heal is not a wound; one 0.5 s later is", CriticalEdgeAfterHealIsNotAWound);
            Run("remote players keep body projectors whatever their renderer says", RemotePlayersKeepBodyProjectors);
            Run("local living player in first person hides their own body projectors", FirstPersonHidesOwnBodyProjectors);
            Run("local body hidden outright hides their own body projectors", HiddenLocalBodyHidesOwnBodyProjectors);
            Run("local body drawn in third person shows their own body projectors", ThirdPersonShowsOwnBodyProjectors);

            Run("no direction reaches every wound bone and never the head", NoDirectionReachesEveryWoundBone);
            Run("side hit never wounds the far side", SideHitNeverWoundsFarSide);
            Run("facing side is preferred", FacingSideIsPreferred);
            Run("facing side follows lateral sign and threshold", FacingSideFollowsLateral);
            Run("roll extremes stay on eligible bones", RollExtremesStayOnEligibleBones);
            Run("wound segments end on their own side", WoundSegmentsEndOnTheirOwnSide);
            Run("box reach along the bone covers every roll", BoxReachCoversEveryRoll);
            Run("vanilla shin wounds keep the heavy box above the ankle", VanillaShinKeepsBoxAboveAnkle);
            Run("thigh, arm and torso wounds keep their full span", ThighArmTorsoWoundsKeepFullSpan);
            Run("a segment shorter than the box reach collapses the span to the knee", ShortSegmentCollapsesSpanToKnee);
            Run("no segment length or no clearance leaves the span unchanged", NoLengthOrClearanceLeavesSpan);

            Run("cap holds and evicts oldest first", CapHoldsAndEvictsOldestFirst);
            Run("eviction takes the mirror along", EvictionTakesTheMirrorAlong);
            Run("mirrors take no cap slot", MirrorsTakeNoCapSlot);
            Run("taking mirrors keeps the wounds", TakingMirrorsKeepsTheWounds);
            Run("destroyed wounds stop counting and release their mirror", DestroyedWoundsStopCounting);
            Run("lowered cap evicts down to it", LoweredCapEvictsDownToIt);
            Run("zero cap evicts everything", ZeroCapEvictsEverything);
            Run("drain hands back everything once", DrainHandsBackEverythingOnce);
            Run("removing one wound releases only its pair", RemovingOneWoundReleasesOnlyItsPair);

            if (_failed == 0)
            {
                Console.WriteLine($"BloodFX body blood regression passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"BloodFX body blood regression failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------ wound gate

        private static void RateLimitedHitsStillBecomeWounds()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            double interval = BloodFXWoundGate.CosmeticInterval(DefaultEventsPerSecond, Duplicate);
            int wounds = 0;
            int bursts = 0;

            // Six distinct hits 0.2 s apart, in the director's order: wound decision, then burst.
            for (int i = 0; i < 6; i++)
            {
                double now = i * 0.2;
                if (gate.TryAcceptWound(PlayerA, now))
                    wounds++;
                if (gate.TryAcceptCosmetic(PlayerA, now, interval))
                    bursts++;
            }

            Assert(wounds == 6, $"Distinct hits inside the cosmetic rate-limit window were refused as wounds: {wounds}/6 accepted.");
            Assert(bursts == 2, $"The cosmetic limiter let {bursts} bursts through six hits in one second at 2 events/s; expected 2.");
        }

        private static void CosmeticLimiterKeepsFixedWindow()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            double interval = BloodFXWoundGate.CosmeticInterval(DefaultEventsPerSecond, Duplicate);
            bool[] expected = { true, false, false, true, false, false };
            for (int i = 0; i < expected.Length; i++)
            {
                double now = i * 0.2;
                bool accepted = gate.TryAcceptCosmetic(PlayerA, now, interval);
                Assert(
                    accepted == expected[i],
                    $"Cosmetic event at {now:0.0}s was {(accepted ? "accepted" : "rejected")}; the 0.5 s window runs from the last accepted burst.");
            }
        }

        private static void TrueDuplicateIsRejected()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            Assert(gate.TryAcceptWound(PlayerA, 1.0), "The first canonical wound was rejected.");
            Assert(!gate.TryAcceptWound(PlayerA, 1.05), "A second canonical wound 0.05 s after the first was accepted; one hit would leave two wounds.");
        }

        private static void WoundAtWindowBoundaryIsDistinct()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            Assert(gate.TryAcceptWound(PlayerA, 0.0), "The first canonical wound was rejected.");
            Assert(gate.TryAcceptWound(PlayerA, 0.12), "A wound exactly one duplicate window after the last was treated as a duplicate.");
            Assert(!gate.TryAcceptWound(PlayerA, 0.2399), "A wound 0.1199 s after an accepted one was not treated as a duplicate.");
        }

        private static void RejectedDuplicateDoesNotExtendWindow()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.TryAcceptWound(PlayerA, 0.0);
            Assert(!gate.TryAcceptWound(PlayerA, 0.1), "A duplicate 0.1 s after the first wound was accepted.");
            Assert(gate.TryAcceptWound(PlayerA, 0.13), "A rejected duplicate restarted the window and swallowed the distinct hit after it.");
        }

        private static void PlayersAreGatedIndependently()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            Assert(gate.TryAcceptWound(PlayerA, 0.0), "Player A's first wound was rejected.");
            Assert(gate.TryAcceptWound(PlayerB, 0.01), "Player A's wound suppressed player B's wound.");
            Assert(!gate.TryAcceptWound(PlayerA, 0.02), "Player B's wound reset player A's duplicate window.");
        }

        private static void NoRateLimitKeepsDuplicateFloor()
        {
            Assert(BloodFXWoundGate.CosmeticInterval(0.0, Duplicate) == Duplicate, "A rate limit of 0 (no limit) dropped the duplicate floor.");
            Assert(BloodFXWoundGate.CosmeticInterval(-1.0, Duplicate) == Duplicate, "A negative rate limit dropped the duplicate floor.");
            Assert(BloodFXWoundGate.CosmeticInterval(20.0, Duplicate) == Duplicate, "20 events/s undercut the duplicate floor.");
            Assert(Math.Abs(BloodFXWoundGate.CosmeticInterval(DefaultEventsPerSecond, Duplicate) - 0.5) < 1e-9, "2 events/s did not give a 0.5 s cosmetic interval.");

            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            double interval = BloodFXWoundGate.CosmeticInterval(0.0, Duplicate);
            Assert(gate.TryAcceptCosmetic(PlayerA, 0.0, interval), "First burst with no rate limit was rejected.");
            Assert(!gate.TryAcceptCosmetic(PlayerA, 0.05, interval), "With no rate limit, one event arriving twice still produced two bursts.");
            Assert(gate.TryAcceptCosmetic(PlayerA, 0.2, interval), "With no rate limit, a distinct burst 0.2 s later was rejected.");
        }

        private static void DeathLimitsBurstsButNotWounds()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            double interval = BloodFXWoundGate.CosmeticInterval(DefaultEventsPerSecond, Duplicate);
            gate.MarkCosmetic(PlayerA, 5.0);
            Assert(!gate.TryAcceptCosmetic(PlayerA, 5.2, interval), "A hit burst stacked on top of the death burst 0.2 s earlier.");
            Assert(gate.TryAcceptWound(PlayerA, 5.2), "The death burst's cosmetic mark blocked a wound.");
        }

        private static void StashedDirectionTakenOnce()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.StashDirection(PlayerA, 1f, 0f, 0f, 10.0);
            Assert(gate.TryTakeDirection(PlayerA, 11.0, out float x, out float y, out float z), "A direction stashed 1.0 s earlier was not available to the wound.");
            Assert(x == 1f && y == 0f && z == 0f, $"The stash returned ({x},{y},{z}) instead of the stashed direction.");
            Assert(!gate.TryTakeDirection(PlayerA, 11.1, out _, out _, out _), "One hit's direction was handed to a second wound.");
        }

        private static void StashedDirectionExpires()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.StashDirection(PlayerA, 0f, 0f, 1f, 0.0);
            Assert(!gate.TryTakeDirection(PlayerA, 1.6, out _, out _, out _), "A direction stashed 1.6 s earlier was applied to a wound.");
            Assert(!gate.TryTakeDirection(PlayerA, 1.7, out _, out _, out _), "An expired stash stayed available.");
        }

        private static void NewerStashReplacesOlder()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.StashDirection(PlayerA, 1f, 0f, 0f, 0.0);
            gate.StashDirection(PlayerA, 0f, 0f, 1f, 0.5);
            Assert(gate.TryTakeDirection(PlayerA, 0.6, out float x, out _, out float z), "The newer stash was not available.");
            Assert(x == 0f && z == 1f, "The wound took an older hit's direction instead of the latest one.");
        }

        private static void StashBelongsToOnePlayer()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.StashDirection(PlayerA, 1f, 0f, 0f, 0.0);
            Assert(!gate.TryTakeDirection(PlayerB, 0.1, out _, out _, out _), "Player A's hit direction was applied to player B's wound.");
            Assert(gate.TryTakeDirection(PlayerA, 0.1, out _, out _, out _), "Player B's lookup consumed player A's stash.");
        }

        private static void ZeroDirectionIsNotStashed()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            gate.StashDirection(PlayerA, 0f, 0f, 0f, 0.0);
            Assert(!gate.TryTakeDirection(PlayerA, 0.1, out _, out _, out _), "A zero vector was stored as a known hit direction.");
        }

        private static void ClearForgetsEverything()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            double interval = BloodFXWoundGate.CosmeticInterval(DefaultEventsPerSecond, Duplicate);
            gate.TryAcceptWound(PlayerA, 0.0);
            gate.TryAcceptCosmetic(PlayerA, 0.0, interval);
            gate.StashDirection(PlayerA, 1f, 0f, 0f, 0.0);
            gate.Clear();
            Assert(gate.TryAcceptWound(PlayerA, 0.01), "A wound timestamp survived the round clear.");
            Assert(gate.TryAcceptCosmetic(PlayerA, 0.01, interval), "A burst timestamp survived the round clear.");
            Assert(!gate.TryTakeDirection(PlayerA, 0.01, out _, out _, out _), "A stashed direction survived the round clear.");
        }

        private static void CriticalEdgeAfterHealIsNotAWound()
        {
            var gate = new BloodFXWoundGate(Duplicate, StashWindow);
            Assert(!gate.IsHealReassert(PlayerA, 3.0), "A critical edge with no heal before it was treated as a re-assert.");
            gate.MarkHeal(PlayerA, 3.0);
            Assert(gate.IsHealReassert(PlayerA, 3.05), "A critical edge 0.05 s after a heal was treated as a hit.");
            Assert(!gate.IsHealReassert(PlayerB, 3.05), "Player A's heal hid player B's critical hit.");
            Assert(!gate.IsHealReassert(PlayerA, 3.5), "A critical edge 0.5 s after a heal was still treated as a re-assert.");
            gate.MarkHeal(PlayerA, 4.0);
            gate.Clear();
            Assert(!gate.IsHealReassert(PlayerA, 4.05), "A heal timestamp survived the round clear.");
        }

        // ------------------------------------------------------------------ local body gate (#1843)

        private static void RemotePlayersKeepBodyProjectors()
        {
            // Other machines draw this body, so its blood stays whatever this machine's copy of the
            // renderer is doing (LOD switching, a rig hidden by Bundy's finisher).
            foreach (bool enabled in new[] { false, true })
            {
                foreach (bool shadowsOnly in new[] { false, true })
                {
                    Assert(
                        BloodFXWoundGate.BodyProjectorsLive(false, enabled, shadowsOnly),
                        $"A remote player's body blood went off with LOD0 enabled={enabled} shadowsOnly={shadowsOnly}.");
                }
            }
        }

        private static void FirstPersonHidesOwnBodyProjectors()
        {
            Assert(
                !BloodFXWoundGate.BodyProjectorsLive(true, true, true),
                "The local player's own body blood stayed on in first person (LOD0 shadows-only); it paints their first-person arms and the floor.");
        }

        private static void HiddenLocalBodyHidesOwnBodyProjectors()
        {
            Assert(
                !BloodFXWoundGate.BodyProjectorsLive(true, false, false),
                "The local player's own body blood stayed on with LOD0 disabled (station focus, Bundy finisher); nothing of the body is drawn for it to land on.");
            Assert(
                !BloodFXWoundGate.BodyProjectorsLive(true, false, true),
                "The local player's own body blood stayed on with LOD0 disabled and shadows-only.");
        }

        private static void ThirdPersonShowsOwnBodyProjectors()
        {
            Assert(
                BloodFXWoundGate.BodyProjectorsLive(true, true, false),
                "The local player's own body blood stayed off while their body is drawn in colour (third person).");
        }

        // ------------------------------------------------------------------ bone selector

        private const int Sweep = 20000;

        private static int[] SweepCounts(BloodFXBodySide facing)
        {
            var counts = new int[BloodFXWoundBones.RigSlotCount];
            for (int i = 0; i < Sweep; i++)
            {
                int wound = BloodFXWoundBones.Select((i + 0.5) / Sweep, facing);
                Assert(wound >= 0 && wound < BloodFXWoundBones.RigSlotCount, $"Selector returned slot {wound}, outside the rig.");
                counts[wound]++;
            }

            return counts;
        }

        private static double SideShare(int[] counts, BloodFXBodySide side)
        {
            int hits = 0;
            for (int wound = 0; wound < BloodFXWoundBones.WoundBoneCount; wound++)
            {
                if (BloodFXWoundBones.SideOf(wound) == side)
                    hits += counts[wound];
            }

            return (double)hits / Sweep;
        }

        private static void NoDirectionReachesEveryWoundBone()
        {
            int[] counts = SweepCounts(BloodFXBodySide.Center);
            for (int wound = 0; wound < BloodFXWoundBones.WoundBoneCount; wound++)
                Assert(counts[wound] > 0, $"With no hit direction, '{BloodFXWoundBones.NameOf(wound)}' can never be wounded.");

            for (int slot = BloodFXWoundBones.WoundBoneCount; slot < BloodFXWoundBones.RigSlotCount; slot++)
                Assert(counts[slot] == 0, $"The selector wounded '{BloodFXWoundBones.NameOf(slot)}', a joint that only ends a segment.");

            int head = BloodFXWoundBones.SlotOf("spine.004");
            Assert(!BloodFXWoundBones.IsWoundBone(head), "The head (spine.004) became a wound bone; the helmet covers it.");
        }

        private static void SideHitNeverWoundsFarSide()
        {
            int[] fromRight = SweepCounts(BloodFXBodySide.Right);
            Assert(SideShare(fromRight, BloodFXBodySide.Left) == 0.0, "A hit from the right wounded a left limb through the torso.");
            Assert(SideShare(fromRight, BloodFXBodySide.Right) > 0.0, "A hit from the right never wounded a right limb.");

            int[] fromLeft = SweepCounts(BloodFXBodySide.Left);
            Assert(SideShare(fromLeft, BloodFXBodySide.Right) == 0.0, "A hit from the left wounded a right limb through the torso.");
            Assert(SideShare(fromLeft, BloodFXBodySide.Left) > 0.0, "A hit from the left never wounded a left limb.");
        }

        private static void FacingSideIsPreferred()
        {
            double unknownRight = SideShare(SweepCounts(BloodFXBodySide.Center), BloodFXBodySide.Right);
            double facingRight = SideShare(SweepCounts(BloodFXBodySide.Right), BloodFXBodySide.Right);
            Assert(facingRight > unknownRight, $"A hit from the right wounded right limbs no more often ({facingRight:0.000}) than a hit with no direction ({unknownRight:0.000}).");

            double unknownLeft = SideShare(SweepCounts(BloodFXBodySide.Center), BloodFXBodySide.Left);
            double facingLeft = SideShare(SweepCounts(BloodFXBodySide.Left), BloodFXBodySide.Left);
            Assert(facingLeft > unknownLeft, $"A hit from the left wounded left limbs no more often ({facingLeft:0.000}) than a hit with no direction ({unknownLeft:0.000}).");
        }

        private static void FacingSideFollowsLateral()
        {
            Assert(BloodFXWoundBones.FacingSide(true, 0.9) == BloodFXBodySide.Right, "A hit from the right (+0.9) did not face the right side.");
            Assert(BloodFXWoundBones.FacingSide(true, -0.9) == BloodFXBodySide.Left, "A hit from the left (-0.9) did not face the left side.");
            Assert(BloodFXWoundBones.FacingSide(true, 0.0) == BloodFXBodySide.Center, "A frontal hit picked a side.");
            Assert(BloodFXWoundBones.FacingSide(true, BloodFXWoundBones.SideThreshold) == BloodFXBodySide.Center, "A hit exactly at the side threshold picked a side.");
            Assert(BloodFXWoundBones.FacingSide(false, 0.9) == BloodFXBodySide.Center, "An unknown direction picked a side.");
        }

        private static void RollExtremesStayOnEligibleBones()
        {
            BloodFXBodySide[] facings = { BloodFXBodySide.Center, BloodFXBodySide.Left, BloodFXBodySide.Right };
            double[] rolls = { 0.0, 1.0, -0.5, 1.5, 0.9999999 };
            foreach (BloodFXBodySide facing in facings)
            {
                foreach (double roll in rolls)
                {
                    int wound = BloodFXWoundBones.Select(roll, facing);
                    Assert(BloodFXWoundBones.IsWoundBone(wound), $"Roll {roll} facing {facing} returned slot {wound}, not a wound bone.");
                    Assert(BloodFXWoundBones.WeightOf(wound, facing) > 0.0, $"Roll {roll} facing {facing} returned '{BloodFXWoundBones.NameOf(wound)}', which that hit cannot reach.");
                }
            }
        }

        private static void WoundSegmentsEndOnTheirOwnSide()
        {
            for (int slot = 0; slot < BloodFXWoundBones.RigSlotCount; slot++)
            {
                string name = BloodFXWoundBones.NameOf(slot);
                Assert(BloodFXWoundBones.SlotOf(name) == slot, $"Bone name '{name}' resolves to slot {BloodFXWoundBones.SlotOf(name)}, not {slot}; two slots share a name.");
            }

            for (int wound = 0; wound < BloodFXWoundBones.WoundBoneCount; wound++)
            {
                int end = BloodFXWoundBones.SegmentEndOf(wound);
                string name = BloodFXWoundBones.NameOf(wound);
                Assert(end != wound, $"'{name}' ends its own segment, so a wound on it has no length to sit along.");
                Assert(
                    BloodFXWoundBones.SideOf(end) == BloodFXWoundBones.SideOf(wound),
                    $"'{name}' segment ends on '{BloodFXWoundBones.NameOf(end)}', on the other side of the body.");

                BloodFXWoundBones.SegmentSpan(wound, out float from, out float to);
                Assert(from >= 0f && to <= 1f && from < to, $"'{name}' wound span [{from}, {to}] leaves its segment.");
            }

            Assert(BloodFXWoundBones.SlotOf("spine") == -1, "The rig root 'spine' matched a wound slot.");
            Assert(BloodFXWoundBones.SlotOf(null) == -1, "A null bone name matched a wound slot.");
        }

        // ------------------------------------------------------------------ shin clearance (#1843)

        // Vanilla v81 rig: knee to ankle, with the ankle 0.079 m above the floor. The heavy leg width
        // is BloodFXBodyWounds' LegProfile MaxWidth x HeavyScale (0.26 x 1.15), the widest leg wound.
        private const float VanillaShinLength = 0.586f;
        private const float HeavyLegWidth = 0.299f;

        // Float slack for comparisons against a limit the production code computes in float.
        private const float Slack = 1e-5f;

        private static void BoxReachCoversEveryRoll()
        {
            float reach = BloodFXWoundBones.BoxReachAlongBone(HeavyLegWidth);
            float widest = 0f;
            for (int degrees = 0; degrees < 360; degrees++)
            {
                // A square of side w rolled by this angle about an axis across the bone spans
                // w/2 (|cos| + |sin|) along the bone on each side of its centre.
                double radians = degrees * Math.PI / 180.0;
                float extent = (float)(HeavyLegWidth * 0.5 * (Math.Abs(Math.Cos(radians)) + Math.Abs(Math.Sin(radians))));
                Assert(
                    extent <= reach + Slack,
                    $"Rolled {degrees} degrees, a heavy leg box reaches {extent:0.0000} m along the bone, past the {reach:0.0000} m clearance.");
                widest = Math.Max(widest, extent);
            }

            Assert(
                reach - widest < 0.001f,
                $"The clearance ({reach:0.0000} m) is wider than any roll reaches ({widest:0.0000} m), so shin wounds are held back for nothing.");
        }

        private static void VanillaShinKeepsBoxAboveAnkle()
        {
            float reach = BloodFXWoundBones.BoxReachAlongBone(HeavyLegWidth);
            foreach (int shin in new[] { BloodFXWoundBones.ShinLeft, BloodFXWoundBones.ShinRight })
            {
                string name = BloodFXWoundBones.NameOf(shin);
                BloodFXWoundBones.DrawSpan(shin, VanillaShinLength, HeavyLegWidth, out float from, out float to);

                Assert(to < 0.8f, $"'{name}' wounds still reach {to:0.000} of the way to the ankle.");
                Assert(Math.Abs(from - 0.2f) < Slack, $"'{name}' span start moved to {from:0.000}; the knee end needs no clearance.");
                Assert(to > from, $"'{name}' span collapsed to {from:0.000}: every shin wound would sit at one height.");

                for (int step = 0; step <= 10; step++)
                {
                    float along = from + (to - from) * step / 10f;
                    float aboveAnkle = (1f - along) * VanillaShinLength;
                    Assert(
                        aboveAnkle + Slack >= reach,
                        $"A '{name}' wound {along:0.000} down the shin sits {aboveAnkle:0.000} m above the ankle, but its heavy box reaches {reach:0.000} m and projects onto the floor.");
                }
            }
        }

        // Vanilla v81 segments beyond the shins: thigh, upper arm, forearm, and the shortest torso
        // segment (they run about 0.15-0.31 m). Each is short enough that a shin-style limit under the
        // heavy leg box would cut its span, so a misapplied limit cannot pass unseen.
        private const float VanillaThighLength = 0.508f;
        private const float VanillaUpperArmLength = 0.404f;
        private const float VanillaForearmLength = 0.375f;
        private const float VanillaTorsoSegmentLength = 0.15f;

        private static void ThighArmTorsoWoundsKeepFullSpan()
        {
            for (int wound = 0; wound < BloodFXWoundBones.WoundBoneCount; wound++)
            {
                if (wound == BloodFXWoundBones.ShinLeft || wound == BloodFXWoundBones.ShinRight)
                    continue;

                string name = BloodFXWoundBones.NameOf(wound);
                float length = VanillaSegmentLength(wound);
                BloodFXWoundBones.SegmentSpan(wound, out float fullFrom, out float fullTo);
                BloodFXWoundBones.DrawSpan(wound, length, HeavyLegWidth, out float from, out float to);
                Assert(
                    from == fullFrom && to == fullTo,
                    $"A '{name}' wound on a {length:0.000} m segment is drawn from [{from:0.000}, {to:0.000}], not its full span [{fullFrom:0.000}, {fullTo:0.000}]; that segment has more body beyond its end.");
            }

            foreach (int shin in new[] { BloodFXWoundBones.ShinLeft, BloodFXWoundBones.ShinRight })
            {
                string name = BloodFXWoundBones.NameOf(shin);
                BloodFXWoundBones.DrawSpan(shin, VanillaShinLength, HeavyLegWidth, out _, out float to);
                Assert(to <= 0.64f, $"A '{name}' wound on the vanilla shin may sit {to:0.000} of the way to the ankle, past 0.64.");
            }
        }

        private static float VanillaSegmentLength(int wound)
        {
            switch (wound)
            {
                case BloodFXWoundBones.ThighLeft:
                case BloodFXWoundBones.ThighRight:
                    return VanillaThighLength;
                case BloodFXWoundBones.UpperArmLeft:
                case BloodFXWoundBones.UpperArmRight:
                    return VanillaUpperArmLength;
                case BloodFXWoundBones.LowerArmLeft:
                case BloodFXWoundBones.LowerArmRight:
                    return VanillaForearmLength;
                default:
                    return VanillaTorsoSegmentLength;
            }
        }

        private static void ShortSegmentCollapsesSpanToKnee()
        {
            float reach = BloodFXWoundBones.BoxReachAlongBone(HeavyLegWidth);
            foreach (int shin in new[] { BloodFXWoundBones.ShinLeft, BloodFXWoundBones.ShinRight })
            {
                BloodFXWoundBones.DrawSpan(shin, 0.15f, HeavyLegWidth, out float from, out float to);
                Assert(
                    from == 0f && to == 0f,
                    $"A 0.15 m '{BloodFXWoundBones.NameOf(shin)}' under a {reach:0.000} m box reach left the span [{from:0.000}, {to:0.000}]; it must collapse onto the knee, never pass the ankle.");
            }
        }

        private static void NoLengthOrClearanceLeavesSpan()
        {
            // A length of 0 is what placement passes when the segment's end joint is missing.
            (float Length, float Width)[] cases = { (0f, HeavyLegWidth), (-0.5f, HeavyLegWidth), (VanillaShinLength, 0f), (VanillaShinLength, -0.1f) };
            foreach ((float length, float width) in cases)
            {
                BloodFXWoundBones.DrawSpan(BloodFXWoundBones.ShinLeft, length, width, out float from, out float to);
                Assert(
                    from == 0.2f && to == 0.8f,
                    $"Length {length} m and box width {width} m changed the span to [{from:0.000}, {to:0.000}].");
            }
        }

        // ------------------------------------------------------------------ wound queue

        private sealed class Decal
        {
            private readonly string _name;

            internal Decal(string name)
            {
                _name = name;
            }

            public override string ToString()
            {
                return _name;
            }
        }

        private static Decal[] Make(string prefix, int count)
        {
            var decals = new Decal[count];
            for (int i = 0; i < count; i++)
                decals[i] = new Decal(prefix + i);
            return decals;
        }

        private static void AssertSequence(List<Decal> actual, string rule, params Decal[] expected)
        {
            Assert(
                actual.Count == expected.Length,
                $"{rule}: got [{string.Join(", ", actual)}], expected [{string.Join(", ", (object[])expected)}].");
            for (int i = 0; i < expected.Length; i++)
            {
                Assert(
                    ReferenceEquals(actual[i], expected[i]),
                    $"{rule}: got [{string.Join(", ", actual)}], expected [{string.Join(", ", (object[])expected)}].");
            }
        }

        private static void CapHoldsAndEvictsOldestFirst()
        {
            var queue = new BloodFXWoundQueue<Decal>(4);
            var evicted = new List<Decal>();
            Decal[] wounds = Make("w", 6);
            foreach (Decal wound in wounds)
                queue.Add(wound, null, 4, evicted);

            Assert(queue.Count == 4, $"Six wounds under a cap of 4 left {queue.Count} on the body.");
            AssertSequence(evicted, "Cap eviction order", wounds[0], wounds[1]);

            var remaining = new List<Decal>();
            queue.CopyWounds(remaining);
            AssertSequence(remaining, "Surviving wounds, oldest first", wounds[2], wounds[3], wounds[4], wounds[5]);
        }

        private static void EvictionTakesTheMirrorAlong()
        {
            var queue = new BloodFXWoundQueue<Decal>(2);
            var evicted = new List<Decal>();
            Decal[] wounds = Make("w", 5);
            Decal[] mirrors = Make("m", 5);

            queue.Add(wounds[0], mirrors[0], 2, evicted);
            queue.Add(wounds[1], null, 2, evicted);
            queue.Add(wounds[2], mirrors[2], 2, evicted);
            AssertSequence(evicted, "Evicting a mirrored wound", wounds[0], mirrors[0]);

            evicted.Clear();
            queue.Add(wounds[3], null, 2, evicted);
            AssertSequence(evicted, "Evicting an unmirrored wound", wounds[1]);

            evicted.Clear();
            queue.Add(wounds[4], null, 2, evicted);
            AssertSequence(evicted, "Evicting the next mirrored wound", wounds[2], mirrors[2]);
        }

        private static void MirrorsTakeNoCapSlot()
        {
            var queue = new BloodFXWoundQueue<Decal>(3);
            var evicted = new List<Decal>();
            Decal[] wounds = Make("w", 3);
            Decal[] mirrors = Make("m", 3);
            for (int i = 0; i < 3; i++)
                queue.Add(wounds[i], mirrors[i], 3, evicted);

            Assert(evicted.Count == 0, $"Three mirrored wounds under a cap of 3 evicted [{string.Join(", ", evicted)}]: mirrors took cap slots.");
            Assert(queue.Count == 3, $"Three mirrored wounds counted as {queue.Count}.");
        }

        private static void TakingMirrorsKeepsTheWounds()
        {
            var queue = new BloodFXWoundQueue<Decal>(4);
            var released = new List<Decal>();
            Decal[] wounds = Make("w", 2);
            Decal[] mirrors = Make("m", 2);
            queue.Add(wounds[0], mirrors[0], 4, released);
            queue.Add(wounds[1], mirrors[1], 4, released);

            queue.TakeMirrors(released);
            AssertSequence(released, "Mirrors detached at death", mirrors[0], mirrors[1]);
            Assert(queue.Count == 2, $"Detaching mirrors dropped wounds: {queue.Count} left of 2.");

            released.Clear();
            queue.Trim(1, released);
            AssertSequence(released, "Eviction after the mirrors were detached", wounds[0]);
        }

        private static void DestroyedWoundsStopCounting()
        {
            var queue = new BloodFXWoundQueue<Decal>(4);
            var released = new List<Decal>();
            Decal[] wounds = Make("w", 6);
            Decal[] mirrors = Make("m", 3);
            queue.Add(wounds[0], mirrors[0], 4, released);
            queue.Add(wounds[1], null, 4, released);
            queue.Add(wounds[2], mirrors[2], 4, released);

            // The corpse carrying w1 and w2 was destroyed.
            var destroyed = new HashSet<Decal> { wounds[1], wounds[2] };
            int removed = queue.RemoveWhere(destroyed.Contains, released);
            Assert(removed == 2, $"Pruning reported {removed} destroyed wounds, expected 2.");
            AssertSequence(released, "Pruned wounds and their mirrors", wounds[1], wounds[2], mirrors[2]);
            Assert(queue.Count == 1, $"Destroyed wounds still count: {queue.Count} held, expected 1.");

            released.Clear();
            queue.Add(wounds[3], null, 4, released);
            queue.Add(wounds[4], null, 4, released);
            queue.Add(wounds[5], null, 4, released);
            Assert(released.Count == 0, $"Live wounds were evicted to make room for destroyed ones: [{string.Join(", ", released)}].");
        }

        private static void LoweredCapEvictsDownToIt()
        {
            var queue = new BloodFXWoundQueue<Decal>(8);
            var evicted = new List<Decal>();
            Decal[] wounds = Make("w", 6);
            for (int i = 0; i < 5; i++)
                queue.Add(wounds[i], null, 8, evicted);
            Assert(evicted.Count == 0, "Five wounds under a cap of 8 evicted something.");

            queue.Add(wounds[5], null, 3, evicted);
            AssertSequence(evicted, "Eviction after the cap dropped to 3", wounds[0], wounds[1], wounds[2]);
            Assert(queue.Count == 3, $"After the cap dropped to 3, {queue.Count} wounds remain.");
        }

        private static void ZeroCapEvictsEverything()
        {
            var queue = new BloodFXWoundQueue<Decal>(1);
            var evicted = new List<Decal>();
            var wound = new Decal("w0");
            var mirror = new Decal("m0");
            queue.Add(wound, mirror, 0, evicted);
            AssertSequence(evicted, "Cap 0 (body blood off)", wound, mirror);
            Assert(queue.Count == 0, $"Cap 0 left {queue.Count} wounds on the body.");
        }

        private static void DrainHandsBackEverythingOnce()
        {
            var queue = new BloodFXWoundQueue<Decal>(4);
            var released = new List<Decal>();
            Decal[] wounds = Make("w", 3);
            Decal[] mirrors = Make("m", 3);
            queue.Add(wounds[0], mirrors[0], 4, released);
            queue.Add(wounds[1], null, 4, released);
            queue.Add(wounds[2], mirrors[2], 4, released);

            queue.Drain(released);
            AssertSequence(released, "Respawn clear", wounds[0], mirrors[0], wounds[1], wounds[2], mirrors[2]);
            Assert(queue.Count == 0, $"Respawn clear left {queue.Count} wounds.");

            released.Clear();
            queue.Drain(released);
            Assert(released.Count == 0, "A second clear handed back decals that were already released.");
        }

        private static void RemovingOneWoundReleasesOnlyItsPair()
        {
            var queue = new BloodFXWoundQueue<Decal>(4);
            var released = new List<Decal>();
            Decal[] wounds = Make("w", 3);
            Decal[] mirrors = Make("m", 2);
            queue.Add(wounds[0], mirrors[0], 4, released);
            queue.Add(wounds[1], mirrors[1], 4, released);
            queue.Add(wounds[2], null, 4, released);

            Assert(queue.Remove(wounds[1], released), "A held wound could not be removed.");
            AssertSequence(released, "Removing one wound", wounds[1], mirrors[1]);
            Assert(queue.Count == 2, $"Removing one of three wounds left {queue.Count}.");
            Assert(
                ReferenceEquals(queue.WoundAt(0), wounds[0]) && ReferenceEquals(queue.MirrorAt(0), mirrors[0])
                && ReferenceEquals(queue.WoundAt(1), wounds[2]) && queue.MirrorAt(1) == null,
                "Removing one wound disturbed another wound's pairing or order.");

            released.Clear();
            Assert(!queue.Remove(new Decal("stranger"), released), "Removing a wound the queue never held reported success.");
            Assert(released.Count == 0, "Removing an unknown wound released decals.");
        }

        // ------------------------------------------------------------------ harness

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
