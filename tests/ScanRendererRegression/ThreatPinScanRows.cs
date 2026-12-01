using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 (K2) rows K2-S1 to K2-S12 (threat tags: the UNKNOWN ENTITY header over <c>scannedEnemyIDs</c>, the enemy-only
    /// threat and its pulse; hold-to-pin: the hold, the pick, the pins' expiry, fade, capacity and pickup, the edge
    /// arrow's placement, the tag's return grace after its marker, the tag's hide edge and the sweep's held slots) and
    /// K2-O1 (Threat Tags and Pin On Hold off read wave 5 / K1). They run the real <see cref="ScanPrefabRules"/>,
    /// <see cref="ScanBestiary"/>, <see cref="ScanPinHold"/>, <see cref="ScanPins{T}"/>, <see cref="ScanPinPick"/>,
    /// <see cref="ScanPinTagGate"/> and <see cref="ScanSweep"/> with an explicit clock, no engine. Each failure message
    /// starts with its row id.
    /// </summary>
    internal static class ThreatPinScanRows
    {
        private const float Frame = 1f / 60f;
        private const float InsetX = 0.05f;
        private const float InsetY = 0.08f;

        internal static void Run()
        {
            Program.Row("K2-S1", UnknownEntityHeader);
            Program.Row("K2-S2", ThreatOnlyOnEnemies);
            Program.Row("K2-S3", PulseClamps);
            Program.Row("K2-S4", HoldPinsOncePerHold);
            Program.Row("K2-S5", PickMostValuableVisibleScrap);
            Program.Row("K2-S6", PinExpiryAndFade);
            Program.Row("K2-S7", PinCapacity);
            Program.Row("K2-S8", PickupReleases);
            Program.Row("K2-S9", EdgeArrowPlacement);
            Program.Row("K2-S10", TagReturnGrace);
            Program.Row("K2-S11", TagHideEdge);
            Program.Row("K2-S12", SweepHoldsSlots);
            Program.Row("K2-O1", SettingsOffReadToday);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static bool Close(float value, float expected, float tolerance) => Math.Abs(value - expected) <= tolerance;

        // K2-S1: a creature reads UNKNOWN ENTITY until the bestiary (scannedEnemyIDs) has it from before this scan.
        private static void UnknownEntityHeader()
        {
            ScanBestiary.Clear();
            try
            {
                var listed = new List<int> { 3, 7 };
                Check(ScanBestiary.IsKnown(-1, listed) && ScanBestiary.IsKnown(-1, new List<int>()),
                    "K2-S1: a node with no creature id (-1) must read known.");
                Check(ScanBestiary.IsKnown(3, listed) && ScanBestiary.IsKnown(7, listed),
                    "K2-S1: a creature in scannedEnemyIDs must read known.");
                Check(!ScanBestiary.IsKnown(5, listed), "K2-S1: a creature not in scannedEnemyIDs must read unknown.");

                // Vanilla's AttemptScanNewCreature adds the id on its first scan; the bestiary records that scan found it.
                ScanBestiary.MarkDiscovered(5);
                listed.Add(5);
                Check(!ScanBestiary.IsKnown(5, listed),
                    "K2-S1: a creature listed only because this scan discovered it must still read unknown.");
                Check(ScanBestiary.IsKnown(3, listed), "K2-S1: a creature listed before this scan must stay known while another is discovered.");
                ScanBestiary.Clear();
                Check(ScanBestiary.IsKnown(5, listed), "K2-S1: after the next ping clears the set the discovered creature must read known.");
                Check(ScanBestiary.IsKnown(5, null) && ScanBestiary.IsKnown(42, null),
                    "K2-S1: with no terminal list (null) a name must never be hidden.");

                var all = new List<int>();
                for (int id = 0; id <= ScanBestiary.Capacity; id++)
                    all.Add(id);
                for (int id = 0; id < ScanBestiary.Capacity; id++)
                    ScanBestiary.MarkDiscovered(id);
                // A duplicate or a negative id taking a place would push the oldest (0) out.
                ScanBestiary.MarkDiscovered(1);
                ScanBestiary.MarkDiscovered(-1);
                ScanBestiary.MarkDiscovered(-9);
                Check(!ScanBestiary.IsKnown(0, all) && !ScanBestiary.IsKnown(ScanBestiary.Capacity - 1, all),
                    "K2-S1: negative and duplicate ids must be ignored, keeping every discovered id unknown.");
                ScanBestiary.MarkDiscovered(ScanBestiary.Capacity);
                Check(ScanBestiary.IsKnown(0, all), "K2-S1: a full set must drop the oldest discovered id, which then reads known.");
                Check(!ScanBestiary.IsKnown(1, all) && !ScanBestiary.IsKnown(ScanBestiary.Capacity, all),
                    "K2-S1: a full set must keep the others and the newest discovered id unknown.");
            }
            finally
            {
                ScanBestiary.Clear();
            }

            const string name = "Bracken";
            Check(ScanPrefabRules.ThreatHeader(name, true, true, false) == ScanPrefabRules.UnknownEntityHeader
                && ScanPrefabRules.UnknownEntityHeader == "UNKNOWN ENTITY",
                "K2-S1: an unknown enemy with threat tags on must read UNKNOWN ENTITY.");
            Check(ScanPrefabRules.ThreatHeader(name, true, true, true) == name, "K2-S1: a known enemy must read its name.");
            Check(ScanPrefabRules.ThreatHeader("Gold bar", true, false, false) == "Gold bar",
                "K2-S1: a node that is not an enemy must keep its header even when not known.");
            Check(ScanPrefabRules.ThreatHeader(null, true, true, false) == ScanPrefabRules.UnknownEntityHeader
                && ScanPrefabRules.ThreatHeader(null, true, true, true) == null,
                "K2-S1: a null header reads UNKNOWN ENTITY when unknown and stays null when known.");
        }

        // K2-S2: only a creature tag is a threat, and only with Threat Tags on.
        private static void ThreatOnlyOnEnemies()
        {
            Check(ScanPrefabRules.IsThreat(true, ScanLabelClass.Enemy), "K2-S2: an enemy tag with threat tags on must be a threat.");
            Check(!ScanPrefabRules.IsThreat(true, ScanLabelClass.Scrap) && !ScanPrefabRules.IsThreat(true, ScanLabelClass.Location),
                "K2-S2: scrap and location tags must never be threats.");
            Check(!ScanPrefabRules.IsThreat(false, ScanLabelClass.Enemy) && !ScanPrefabRules.IsThreat(false, ScanLabelClass.Scrap)
                && !ScanPrefabRules.IsThreat(false, ScanLabelClass.Location),
                "K2-S2: with threat tags off no tag may be a threat.");
            Check(ScanPrefabRules.IsThreat(true, ScanLabelClasses.FromNodeType(1)) && !ScanPrefabRules.IsThreat(true, ScanLabelClasses.FromNodeType(2))
                && !ScanPrefabRules.IsThreat(true, ScanLabelClasses.FromNodeType(0)),
                "K2-S2: through vanilla's node types only nodeType 1 (a creature) must be a threat.");
        }

        // K2-S3: the 1 Hz pulse stays within 0.7..1, peaks on the second and dips on the half second.
        private static void PulseClamps()
        {
            bool inRange = true;
            bool periodic = true;
            string first = null;
            for (int i = -300; i <= 300; i++)
            {
                float t = i * 0.01f;
                float pulse = ScanPrefabRules.ThreatPulse(t);
                if (!(pulse >= ScanPrefabRules.ThreatPulseMin && pulse <= ScanPrefabRules.ThreatPulseMax))
                {
                    inRange = false;
                    first = first ?? $"t={t}: {pulse}";
                }

                if (!Close(pulse, ScanPrefabRules.ThreatPulse(t + 1f), 1e-4f))
                    periodic = false;
            }

            Check(inRange, $"K2-S3: every sample in [-3, 3] must stay within [{ScanPrefabRules.ThreatPulseMin}, {ScanPrefabRules.ThreatPulseMax}], first outside {first}.");
            Check(Close(ScanPrefabRules.ThreatPulse(0f), 1f, 1e-5f), $"K2-S3: t = 0 must read 1, got {ScanPrefabRules.ThreatPulse(0f)}.");
            Check(Close(ScanPrefabRules.ThreatPulse(0.5f), 0.7f, 1e-5f), $"K2-S3: t = 0.5 must read 0.7, got {ScanPrefabRules.ThreatPulse(0.5f)}.");
            Check(periodic, "K2-S3: t and t + 1 must read the same pulse (1 Hz).");
            Check(ScanPrefabRules.ThreatPulse(float.NaN) == ScanPrefabRules.ThreatPulseMax
                && ScanPrefabRules.ThreatPulse(float.PositiveInfinity) == ScanPrefabRules.ThreatPulseMax
                && ScanPrefabRules.ThreatPulse(float.NegativeInfinity) == ScanPrefabRules.ThreatPulseMax,
                "K2-S3: a time that is not finite must read the full alpha.");
        }

        // K2-S4: holding 0.5 s after a ping pins once; letting go first, or no ping, pins nothing.
        private static void HoldPinsOncePerHold()
        {
            var hold = new ScanPinHold();
            Check(!hold.Armed && !hold.Tick(true, true, 100f), "K2-S4: a hold with no accepted ping must never pin.");

            hold.Arm(10f);
            Check(hold.Armed, "K2-S4: an accepted ping must arm the hold.");
            Check(!hold.Tick(true, true, 10.49f), "K2-S4: 0.49 s of hold must not pin yet.");
            Check(hold.Tick(true, true, 10.5f), "K2-S4: 0.5 s of hold must pin.");
            Check(!hold.Tick(true, true, 10.6f) && !hold.Tick(true, true, 15f) && !hold.Armed,
                "K2-S4: one hold must pin once, however long it lasts.");

            int fired = 0;
            float firedAt = -1f;
            hold.Arm(20f);
            for (int k = 0; k <= 120; k++)
            {
                float now = 20f + k * Frame;
                if (hold.Tick(true, true, now))
                {
                    fired++;
                    firedAt = now;
                }
            }
            Check(fired == 1 && firedAt >= 20f + ScanPinHold.PinHoldSeconds && firedAt - Frame < 20f + ScanPinHold.PinHoldSeconds,
                $"K2-S4: a held key over 2 s of 1/60 s frames must pin once, on the first frame at or past 0.5 s (fired {fired} at {firedAt}).");

            hold.Arm(30f);
            Check(!hold.Tick(true, true, 30.2f), "K2-S4: 0.2 s of hold must not pin.");
            Check(!hold.Tick(true, false, 30.3f) && !hold.Armed, "K2-S4: letting go before 0.5 s must cancel the hold.");
            Check(!hold.Tick(true, true, 30.6f) && !hold.Tick(true, true, 31f), "K2-S4: pressing again without a new ping must not pin.");

            hold.Arm(40f);
            hold.Arm(40.4f);
            Check(!hold.Tick(true, true, 40.5f) && hold.Tick(true, true, 41f), "K2-S4: a second ping must restart the hold's clock.");

            hold.Arm(50f);
            hold.Cancel();
            Check(!hold.Armed && !hold.Tick(true, true, 51f), "K2-S4: Cancel must disarm the hold.");
        }

        // K2-S5: the pick is the most valuable visible scrap nobody holds; ties keep the first offer.
        private static void PickMostValuableVisibleScrap()
        {
            var pick = default(ScanPinPick);
            Check(pick.Best == -1, "K2-S5: a default pick must read no slot (-1).");

            pick.Offer(0, true, ScanLabelClass.Scrap, 30, false);
            pick.Offer(1, false, ScanLabelClass.Scrap, 500, false);
            pick.Offer(2, true, ScanLabelClass.Enemy, 900, false);
            pick.Offer(3, true, ScanLabelClass.Scrap, 400, true);
            pick.Offer(4, true, ScanLabelClass.Scrap, 80, false);
            pick.Offer(5, true, ScanLabelClass.Location, 1000, false);
            pick.Offer(6, true, ScanLabelClass.Scrap, 80, false);
            pick.Offer(7, true, ScanLabelClass.Scrap, 12, false);
            Check(pick.Best == 4 && pick.BestValue == 80,
                $"K2-S5: the pick must be slot 4 ($80): an invisible, an enemy, a held and a location node are skipped and a tie keeps the first; got {pick.Best} (${pick.BestValue}).");

            pick.Reset();
            Check(pick.Best == -1, "K2-S5: Reset must forget the pick.");
            pick.Offer(0, false, ScanLabelClass.Scrap, 50, false);
            pick.Offer(1, true, ScanLabelClass.Enemy, 50, false);
            pick.Offer(2, true, ScanLabelClass.Scrap, 50, true);
            Check(pick.Best == -1, "K2-S5: with no visible unheld scrap the pick must read -1.");
            pick.Offer(3, true, ScanLabelClass.Scrap, 0, false);
            Check(pick.Best == 3 && pick.BestValue == 0, "K2-S5: the only visible unheld scrap must be picked even at $0.");
        }

        // K2-S6: a pin lasts 20 s and fades over its last 2 s.
        private static void PinExpiryAndFade()
        {
            var pins = new ScanPins<object>();
            var node = new object();
            Check(pins.Add(null, 0f) == -1, "K2-S6: pinning nothing must return -1.");
            int slot = pins.Add(node, 0f);
            Check(slot >= 0 && pins.Active(slot) && ReferenceEquals(pins.Node(slot), node) && pins.IndexOf(node) == slot && !pins.Released(slot),
                "K2-S6: a pinned node must hold an active slot that names it.");
            Check(pins.Live(slot, 19.999f) && !pins.Live(slot, 20f), "K2-S6: a pin added at 0 must show at 19.999 s and not at 20 s.");
            Check(Close(pins.Alpha(slot, 0f), 1f, 1e-5f) && Close(pins.Alpha(slot, 18f), 1f, 1e-5f),
                "K2-S6: a pin must be fully opaque until its last 2 s.");
            Check(Close(pins.Alpha(slot, 19f), 0.5f, 1e-5f), $"K2-S6: a pin must read 0.5 at 19 s, got {pins.Alpha(slot, 19f)}.");
            Check(pins.Alpha(slot, 20f) == 0f && pins.Alpha(slot, 25f) == 0f, "K2-S6: a pin must read 0 at and after 20 s.");

            bool falling = true;
            float previous = 1f;
            for (int k = 0; k <= 240; k++)
            {
                float alpha = pins.Alpha(slot, 17f + k * Frame);
                if (alpha > previous)
                    falling = false;
                previous = alpha;
            }
            Check(falling, "K2-S6: a pin's alpha must never rise as it fades.");

            Check(pins.Active(slot), "K2-S6: an ended pin must stay in its slot until removed.");
            pins.Remove(slot);
            Check(!pins.Active(slot) && pins.Node(slot) == null && pins.IndexOf(node) == -1 && pins.Alpha(slot, 1f) == 0f && !pins.Live(slot, 1f),
                "K2-S6: a removed slot must be free, name no node and read alpha 0.");
            Check(!pins.Active(-1) && !pins.Active(ScanPins<object>.Capacity) && pins.Node(ScanPins<object>.Capacity) == null,
                "K2-S6: a slot out of range must read inactive.");
        }

        // K2-S7: four pins fill the slots; a fifth replaces a released pin first, else the oldest; re-pinning refreshes in place.
        private static void PinCapacity()
        {
            var pins = new ScanPins<object>();
            var nodes = new object[6];
            for (int i = 0; i < nodes.Length; i++)
                nodes[i] = new object();

            var used = new HashSet<int>();
            for (int i = 0; i < ScanPins<object>.Capacity; i++)
                used.Add(pins.Add(nodes[i], 1f + i));
            Check(ScanPins<object>.Capacity == 4 && used.Count == 4 && !used.Contains(-1),
                "K2-S7: four pins must fill four distinct slots.");

            int oldestSlot = pins.IndexOf(nodes[0]);
            int fifth = pins.Add(nodes[4], 5f);
            Check(fifth == oldestSlot && pins.IndexOf(nodes[0]) == -1 && ReferenceEquals(pins.Node(fifth), nodes[4]),
                "K2-S7: a fifth pin must replace the one pinned longest ago.");

            int secondSlot = pins.IndexOf(nodes[1]);
            int again = pins.Add(nodes[1], 6f);
            Check(again == secondSlot && pins.Live(again, 25.9f) && !pins.Live(again, 26f),
                "K2-S7: re-pinning a pinned node must refresh its own slot for a full 20 s.");
            int nextOldest = pins.IndexOf(nodes[2]);
            int sixth = pins.Add(nodes[5], 7f);
            Check(sixth == nextOldest && pins.IndexOf(nodes[1]) == secondSlot && pins.IndexOf(nodes[2]) == -1,
                "K2-S7: a refreshed pin must count as the newest, so the next replacement takes the next oldest.");

            // A released pin only fades out (Core already let it go): it is replaced before an older live pin, and of two
            // released pins the one pinned longer ago goes first.
            var mixed = new ScanPins<object>();
            for (int i = 0; i < ScanPins<object>.Capacity; i++)
                mixed.Add(nodes[i], 1f + i);
            int releasedSlot = mixed.IndexOf(nodes[2]);
            mixed.Release(releasedSlot, 5f);
            int replaced = mixed.Add(nodes[4], 6f);
            Check(replaced == releasedSlot && mixed.IndexOf(nodes[2]) == -1 && mixed.IndexOf(nodes[0]) >= 0 && !mixed.Released(replaced),
                $"K2-S7: with no free slot a new pin must replace the released pin (slot {releasedSlot}) before the older live one, got slot {replaced}.");
            int olderReleased = mixed.IndexOf(nodes[1]);
            mixed.Release(mixed.IndexOf(nodes[3]), 7f);
            mixed.Release(olderReleased, 7f);
            int next = mixed.Add(nodes[5], 8f);
            Check(next == olderReleased && mixed.IndexOf(nodes[1]) == -1 && mixed.IndexOf(nodes[3]) >= 0 && mixed.IndexOf(nodes[0]) >= 0,
                $"K2-S7: of two released pins the one pinned longer ago must be replaced first (slot {olderReleased}), got slot {next}.");
        }

        // K2-S8: picking the node up fades the pin out over 0.25 s from the alpha it had.
        private static void PickupReleases()
        {
            var pins = new ScanPins<object>();
            var node = new object();
            int slot = pins.Add(node, 0f);
            float before = pins.Alpha(slot, 5f);
            pins.Release(slot, 5f);
            Check(pins.Released(slot) && Close(pins.Alpha(slot, 5f), before, 1e-5f),
                $"K2-S8: a release must keep the alpha it had ({before}), got {pins.Alpha(slot, 5f)}.");
            Check(Close(pins.Alpha(slot, 5.125f), 0.5f, 1e-4f), $"K2-S8: half way through the release fade the alpha must read 0.5, got {pins.Alpha(slot, 5.125f)}.");
            Check(pins.Live(slot, 5.2f) && pins.Alpha(slot, 5.25f) == 0f && !pins.Live(slot, 5.25f),
                "K2-S8: a released pin must be gone by 0.25 s after the release.");

            float late = pins.Alpha(slot, 5.1f);
            pins.Release(slot, 5.1f);
            Check(pins.Released(slot) && Close(pins.Alpha(slot, 5.1f), late, 1e-5f) && !pins.Live(slot, 5.25f) && pins.Live(slot, 5.2f),
                "K2-S8: a second release must change nothing.");

            int refreshed = pins.Add(node, 30f);
            Check(refreshed == slot && !pins.Released(slot) && Close(pins.Alpha(slot, 30f), 1f, 1e-5f) && pins.Live(slot, 49.9f),
                "K2-S8: re-pinning a released node must make it a full pin again.");

            var fading = new ScanPins<object>();
            int tail = fading.Add(node, 0f);
            float tailBefore = fading.Alpha(tail, 19f);
            fading.Release(tail, 19f);
            float end = 19f + ScanPins<object>.PinReleaseFadeSeconds * tailBefore;
            Check(Close(tailBefore, 0.5f, 1e-5f) && Close(fading.Alpha(tail, 19f), tailBefore, 1e-5f),
                "K2-S8: a release in the last 2 s must keep the fading alpha (0.5 at 19 s).");
            Check(fading.Live(tail, end - 0.01f) && !fading.Live(tail, end) && fading.Alpha(tail, end) == 0f,
                $"K2-S8: a release in the last 2 s must end within 0.25 s x its alpha (at {end}).");

            fading.Release(-1, 0f);
            fading.Release(ScanPins<object>.Capacity, 0f);
            int free = (tail + 1) % ScanPins<object>.Capacity;
            fading.Release(free, 0f);
            Check(!fading.Active(free) && !fading.Released(free), "K2-S8: releasing a free or out-of-range slot must change nothing.");
        }

        // K2-S9: off screen, the arrow sits where the direction from the centre crosses the inset edge.
        private static void EdgeArrowPlacement()
        {
            ExpectEdge(new Vector3(1.5f, 0.5f, 1f), ScanEdge.Right, 1f - InsetX, 0.5f, "right of the screen");
            ExpectEdge(new Vector3(-0.5f, 0.5f, 1f), ScanEdge.Left, InsetX, 0.5f, "left of the screen");
            ExpectEdge(new Vector3(0.5f, 1.5f, 1f), ScanEdge.Top, 0.5f, 1f - InsetY, "above the screen");
            ExpectEdge(new Vector3(0.5f, -0.5f, 1f), ScanEdge.Bottom, 0.5f, InsetY, "below the screen");
            ExpectEdge(new Vector3(0.8f, 0.5f, -1f), ScanEdge.Left, InsetX, 0.5f, "behind the camera, right of centre (mirrored)");
            ExpectEdge(new Vector3(0.5f, 0.5f, -1f), ScanEdge.Bottom, 0.5f, InsetY, "dead behind (no direction)");
            ExpectEdge(new Vector3(float.NaN, 0.5f, 1f), ScanEdge.Bottom, 0.5f, InsetY, "not a number");

            bool onScreen = ScanPrefabRules.PinPlacement(new Vector3(0.3f, 0.6f, 5f), InsetX, InsetY, out Vector2 placed, out ScanEdge edge);
            Check(onScreen && edge == ScanEdge.None && placed.x == 0.3f && placed.y == 0.6f,
                $"K2-S9: a node on screen must keep its point with no edge, got {edge} ({placed.x}, {placed.y}).");
            Check(ScanPrefabRules.PinPlacement(new Vector3(0f, 0f, 1f), InsetX, InsetY, out placed, out edge) && edge == ScanEdge.None
                && ScanPrefabRules.PinPlacement(new Vector3(1f, 1f, 1f), InsetX, InsetY, out placed, out edge) && edge == ScanEdge.None,
                "K2-S9: the viewport's own corners must count as on screen.");
            Check(!ScanPrefabRules.PinPlacement(new Vector3(0.5f, 0.5f, 0f), InsetX, InsetY, out placed, out edge) && edge != ScanEdge.None,
                "K2-S9: a node on the camera plane (z = 0) must take an edge arrow.");

            // A diagonal direction: the point lies on the inset rectangle, along the direction from the centre.
            bool diagonal = ScanPrefabRules.PinPlacement(new Vector3(2f, 3f, 1f), InsetX, InsetY, out placed, out edge);
            float cross = (placed.x - 0.5f) * 2.5f - (placed.y - 0.5f) * 1.5f;
            Check(!diagonal && edge == ScanEdge.Top && Close(placed.y, 1f - InsetY, 1e-5f)
                && placed.x >= InsetX && placed.x <= 1f - InsetX && Close(cross, 0f, 1e-5f),
                $"K2-S9: an up-right node must cross the top inset edge along its direction, got {edge} ({placed.x}, {placed.y}).");

            ScanPrefabRules.PinPlacement(new Vector3(1.5f, 0.5f, 1f), 0.7f, -0.2f, out placed, out edge);
            Check(edge == ScanEdge.Right && Close(placed.x, 0.51f, 1e-5f),
                $"K2-S9: an inset past 0.49 must clamp to 0.49, got x {placed.x}.");
            ScanPrefabRules.PinPlacement(new Vector3(0.5f, 1.5f, 1f), 0.7f, -0.2f, out placed, out edge);
            Check(edge == ScanEdge.Top && Close(placed.y, 1f, 1e-5f), $"K2-S9: a negative inset must clamp to 0, got y {placed.y}.");
        }

        private static void ExpectEdge(Vector3 viewport, ScanEdge expected, float x, float y, string where)
        {
            bool onScreen = ScanPrefabRules.PinPlacement(viewport, InsetX, InsetY, out Vector2 placed, out ScanEdge edge);
            Check(!onScreen && edge == expected && Close(placed.x, x, 1e-5f) && Close(placed.y, y, 1e-5f),
                $"K2-S9: a node {where} must sit on the {expected} inset edge at ({x}, {y}), got {edge} ({placed.x}, {placed.y}).");
        }

        // K2-S10: a tag its marker stood in for stays hidden 0.3 s past the last pin-only frame, then returns once.
        private static void TagReturnGrace()
        {
            var gate = new ScanPinTagGate(4);
            Check(!gate.Suppressed(0, false, 0.5f) && !gate.TakeReturn(0, true),
                "K2-S10: a node no marker stood in for must be neither suppressed nor returning.");

            Check(gate.Suppressed(0, true, 1f), "K2-S10: a pin-only node must suppress its tag.");
            Check(gate.Suppressed(0, false, 1.29f),
                "K2-S10: once its pin no longer stands in, the tag must stay hidden until 0.3 s after the last pin-only frame (hidden at 1.29 s).");
            Check(!gate.Suppressed(0, false, 1.3f),
                $"K2-S10: the tag must be free again {ScanPinTagGate.PinReturnSeconds} s after the last pin-only frame (at 1.3 s).");
            Check(!gate.TakeReturn(0, false), "K2-S10: a tag that is not visible must not take its return.");
            Check(gate.TakeReturn(0, true) && !gate.TakeReturn(0, true),
                "K2-S10: the first visible frame after the grace must return the tag once, and only once.");

            gate.Suppressed(0, true, 1f);
            Check(gate.Suppressed(0, true, 1.2f) && gate.Suppressed(0, false, 1.3f) && gate.Suppressed(0, false, 1.49f),
                "K2-S10: a pin-only refresh at 1.2 s must extend the grace to 1.5 s.");
            Check(!gate.Suppressed(0, false, 1.5f), "K2-S10: a grace extended to 1.5 s must end at 1.5 s.");

            gate.Suppressed(0, true, 2f);
            gate.Reset(0);
            Check(!gate.Suppressed(0, false, 2.1f) && !gate.TakeReturn(0, true),
                "K2-S10: Reset (the slot got a new node) must forget the marker and the return.");

            gate.Suppressed(1, true, 3f);
            Check(gate.Suppressed(1, false, 3.1f) && !gate.Suppressed(2, false, 3.1f) && !gate.TakeReturn(2, true),
                "K2-S10: suppressing one node must leave the others alone.");
            gate.Reset(2);
            Check(gate.Suppressed(1, false, 3.1f) && gate.TakeReturn(1, true),
                "K2-S10: resetting one node must leave another's marker alone.");

            gate.Suppressed(1, true, 4f);
            gate.Suppressed(3, true, 4f);
            gate.Clear();
            Check(!gate.Suppressed(1, false, 4.1f) && !gate.Suppressed(3, false, 4.1f) && !gate.TakeReturn(1, true) && !gate.TakeReturn(3, true),
                "K2-S10: Clear must forget every node's marker.");
            Check(!gate.Suppressed(-1, true, 5f) && !gate.Suppressed(4, true, 5f) && !gate.TakeReturn(4, true),
                "K2-S10: a node out of range must never read suppressed or returning.");
        }

        // K2-S11: a shown tag hides when its node goes or its marker takes over, unless the sweep still holds it.
        private static void TagHideEdge()
        {
            Check(ScanPinTagGate.HidesTag(true, false, true, false, false), "K2-S11: a shown tag whose node went (unassigned) must hide.");
            Check(ScanPinTagGate.HidesTag(true, false, true, false, true), "K2-S11: a shown tag whose node went must hide even while the sweep holds the slot.");
            Check(ScanPinTagGate.HidesTag(true, false, false, true, false), "K2-S11: a shown tag its marker takes over must hide.");
            Check(!ScanPinTagGate.HidesTag(true, false, false, true, true),
                "K2-S11: a suppressed tag the sweep still holds must not hide (it never appeared).");
            Check(!ScanPinTagGate.HidesTag(true, true, true, true, false), "K2-S11: a dropped (held, never appeared) tag must not hide.");
            Check(!ScanPinTagGate.HidesTag(false, false, true, true, false), "K2-S11: a tag not shown last frame must not hide again.");
            Check(!ScanPinTagGate.HidesTag(true, false, false, false, false) && !ScanPinTagGate.HidesTag(true, false, false, false, true),
                "K2-S11: an assigned tag no marker stands in for must not hide (it is only parked off screen).");
        }

        // K2-S12: the sweep reports a slot held from a Schedule that holds it until TakeDue, Cancel or Clear.
        private static void SweepHoldsSlots()
        {
            var sweep = new ScanSweep(4);
            Check(!sweep.Holds(0) && !sweep.Holds(-1) && !sweep.Holds(4), "K2-S12: before any Schedule no slot (nor one out of range) may read held.");

            sweep.Arm(10f);
            bool held = !sweep.Schedule(0, ScanPrefabRules.SweepRange, false, 0, 10f);
            Check(held && sweep.Holds(0) && !sweep.Holds(1), "K2-S12: a Schedule that holds must read held for its slot only.");
            Check(sweep.Schedule(1, -1f, false, 0, 10f) && !sweep.Holds(1), "K2-S12: a node that appears at once must not read held.");

            bool held2 = !sweep.Schedule(2, ScanPrefabRules.SweepRange, true, 30, 10.1f);
            bool held3 = !sweep.Schedule(3, ScanPrefabRules.SweepRange, false, 0, 10.2f);
            Check(held2 && held3 && sweep.Holds(2) && sweep.Holds(3), "K2-S12: nodes arriving while the ring runs must read held.");
            Check(!sweep.TakeDue(0, 10.3f) && sweep.Holds(0), "K2-S12: a node not yet due must still read held.");
            Check(sweep.TakeDue(0, 10.7f) && !sweep.Holds(0), "K2-S12: once TakeDue fires the node must no longer read held.");
            Check(sweep.Cancel(2) && !sweep.Holds(2) && sweep.Holds(3), "K2-S12: Cancel must stop that slot reading held, and only that slot.");

            sweep.Stop();
            Check(sweep.Holds(3), "K2-S12: Stop keeps a held tag pending (due at once), so it must still read held until TakeDue.");
            sweep.Clear();
            Check(!sweep.Holds(3), "K2-S12: Clear must forget every held slot.");
        }

        // K2-O1: with Threat Tags and Pin On Hold off the scan reads as wave 5 / K1.
        private static void SettingsOffReadToday()
        {
            Check(!ScanPrefabRules.IsThreat(false, ScanLabelClass.Enemy),
                "K2-O1: with threat tags off an enemy tag must draw no brackets or pulse.");
            Check(ScanPrefabRules.ThreatHeader("Bracken", false, true, false) == "Bracken",
                "K2-O1: with threat tags off an unknown enemy must read vanilla's header.");

            var hold = new ScanPinHold();
            hold.Arm(10f);
            Check(!hold.Tick(false, true, 10.6f) && !hold.Armed,
                "K2-O1: with pin on hold off a scan key held past 0.5 s must not pin, and the hold must disarm.");
            Check(!hold.Tick(true, true, 10.7f),
                "K2-O1: turning pin on hold back on must not pin with the hold it disarmed (only the next ping arms it).");
        }
    }
}
