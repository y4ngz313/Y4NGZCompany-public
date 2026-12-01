using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// #1523 (K1) rows K1-S1 to K1-S6 (the sweep's timing and hold/release state), K1-T1 to K1-T3 (the live tally and
    /// the quota bar's fraction), K1-D1 (distance on the tag) and K1-O1 (the Sweep Reveal and Show Distance settings
    /// off read today's output). They run the real <see cref="ScanPrefabRules"/> and <see cref="ScanSweep"/> with an
    /// explicit clock, no engine. Each failure message starts with its row id.
    /// </summary>
    internal static class SweepScanRows
    {
        private const float Frame = 1f / 60f;
        private const int Slots = 16;
        private const string Dot = "\u00B7";

        internal static void Run()
        {
            Program.Row("K1-S1", SweepDelayCurve);
            Program.Row("K1-S2", StaggerOrder);
            Program.Row("K1-S3", FirstArrivalStartsTheClock);
            Program.Row("K1-S4", LateNodeAppearsAtOnce);
            Program.Row("K1-S5", EmptyScanStillSweeps);
            Program.Row("K1-S6", CancelAndStop);
            Program.Row("K1-T1", TallyTexts);
            Program.Row("K1-T2", TallyTicksToVanilla);
            Program.Row("K1-T3", QuotaFractions);
            Program.Row("K1-D1", DistanceTexts);
            Program.Row("K1-O1", SettingsOffReadToday);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static bool Close(float value, float expected, float tolerance) => Math.Abs(value - expected) <= tolerance;

        // K1-S1: nearer nodes wait less, an unknown distance waits none, and nothing waits past the sweep's length.
        private static void SweepDelayCurve()
        {
            Check(ScanPrefabRules.SweepDelay(-1f) == 0f && ScanPrefabRules.SweepDelay(-0.001f) == 0f
                && ScanPrefabRules.SweepDelay(float.NegativeInfinity) == 0f,
                "K1-S1: a negative distance (unknown) must appear at once (delay 0).");
            Check(ScanPrefabRules.SweepDelay(float.NaN) == 0f, "K1-S1: a NaN distance must appear at once (delay 0).");
            Check(ScanPrefabRules.SweepDelay(0f) == 0f, "K1-S1: a node at the eye must wait 0.");
            float half = ScanPrefabRules.SweepDelay(ScanPrefabRules.SweepRange / 2f);
            Check(Close(half, ScanPrefabRules.SweepSeconds / 2f, 1e-5f),
                $"K1-S1: half the range must wait half the sweep, got {half}.");
            Check(Close(ScanPrefabRules.SweepDelay(ScanPrefabRules.SweepRange), ScanPrefabRules.SweepSeconds, 1e-5f)
                && Close(ScanPrefabRules.SweepDelay(ScanPrefabRules.SweepRange * 3f), ScanPrefabRules.SweepSeconds, 1e-5f)
                && Close(ScanPrefabRules.SweepDelay(float.PositiveInfinity), ScanPrefabRules.SweepSeconds, 1e-5f),
                "K1-S1: at or past the range a node must wait exactly the sweep's length, never more.");

            float previous = 0f;
            bool nonDecreasing = true;
            for (float distance = 0f; distance <= ScanPrefabRules.SweepRange * 2f; distance += 0.25f)
            {
                float delay = ScanPrefabRules.SweepDelay(distance);
                if (delay < previous)
                    nonDecreasing = false;
                previous = delay;
            }
            Check(nonDecreasing, "K1-S1: the delay must never shrink as the distance grows.");
        }

        // K1-S2: nodes that arrive in one frame appear nearest first, each on the first frame at or past its due time.
        private static void StaggerOrder()
        {
            var sweep = new ScanSweep(Slots);
            const float armedAt = 8f;
            float start = armedAt + 0.2f;
            sweep.Arm(armedAt);

            // Slots 0, 1, 2 hold 18 m, 3 m and 10 m: the arrival order is not the distance order.
            float[] distances = { 18f, 3f, 10f };
            bool allHeld = true;
            for (int slot = 0; slot < distances.Length; slot++)
                allHeld &= !sweep.Schedule(slot, distances[slot], false, 0, start);
            Check(allHeld && sweep.PendingCount == 3,
                "K1-S2: three nodes arriving as the sweep starts must all be held, none appearing at once.");

            int[] firedAt = { -1, -1, -1 };
            bool doubleTake = false;
            for (int k = 0; k <= 60; k++)
            {
                float now = start + k * Frame;
                for (int slot = 0; slot < distances.Length; slot++)
                {
                    if (!sweep.TakeDue(slot, now))
                        continue;
                    if (firedAt[slot] >= 0)
                        doubleTake = true;
                    firedAt[slot] = k;
                }
            }

            Check(firedAt[0] > firedAt[2] && firedAt[2] > firedAt[1] && firedAt[1] > 0,
                $"K1-S2: the 3 m node must fire before the 10 m one and the 10 m one before the 18 m one, after the first frame; fired at frames 3 m={firedAt[1]}, 10 m={firedAt[2]}, 18 m={firedAt[0]}.");
            Check(!doubleTake && sweep.PendingCount == 0, "K1-S2: a node must fire once and leave nothing held.");

            bool onFirstFrame = true;
            for (int slot = 0; slot < distances.Length; slot++)
            {
                float due = start + ScanPrefabRules.SweepDelay(distances[slot]);
                int k = firedAt[slot];
                bool atOrPast = k >= 0 && start + k * Frame >= due;
                bool previousBefore = k > 0 && start + (k - 1) * Frame < due;
                onFirstFrame &= atOrPast && previousBefore;
            }
            Check(onFirstFrame, "K1-S2: each node must fire on the first frame at or past start + SweepDelay, not earlier or later.");
        }

        // K1-S3: the ring waits for the first arrival, then runs SweepSeconds.
        private static void FirstArrivalStartsTheClock()
        {
            var sweep = new ScanSweep(Slots);
            const float armedAt = 4f;
            sweep.Arm(armedAt);
            Check(sweep.Armed && sweep.Active, "K1-S3: an accepted ping must arm the sweep.");

            bool idleBeforeArrival = true;
            for (int k = 0; k < 12; k++)
            {
                float now = armedAt + k * Frame;
                sweep.Advance(now);
                idleBeforeArrival &= sweep.Progress(now) == -1f;
            }
            Check(idleBeforeArrival && sweep.Armed,
                "K1-S3: every frame between the ping and the first arrival must read progress -1 (no ring yet).");

            float arrival = armedAt + 0.2f;
            bool held = !sweep.Schedule(0, ScanPrefabRules.SweepRange, false, 0, arrival);
            Check(held, "K1-S3: a node at the far end of the range arriving as the sweep starts must be held.");
            Check(sweep.Progress(arrival) == 0f && !sweep.Armed,
                $"K1-S3: the ring must read progress 0 on the arrival frame, got {sweep.Progress(arrival)}.");
            float middle = sweep.Progress(arrival + 0.3f);
            Check(Close(middle, 0.5f, 0.01f), $"K1-S3: the ring must read about 0.5 at +0.3 s, got {middle}.");
            Check(sweep.Progress(arrival + ScanPrefabRules.SweepSeconds + 0.01f) == -1f,
                "K1-S3: the ring must read -1 once SweepSeconds have passed.");
        }

        // K1-S4: a node that arrives when its slot in the sweep has gone appears with no wait and no ring.
        private static void LateNodeAppearsAtOnce()
        {
            var sweep = new ScanSweep(Slots);
            const float armedAt = 3f;
            sweep.Arm(armedAt);
            bool firstHeld = !sweep.Schedule(0, ScanPrefabRules.SweepRange, true, 40, armedAt);
            float start = armedAt;

            float lateNow = start + 0.2f;
            bool lateNear = sweep.Schedule(1, 3f, true, 25, lateNow);
            Check(firstHeld && lateNear, "K1-S4: a 3 m node arriving 0.2 s into the sweep (due at 0.09 s) must appear at once.");
            Check(sweep.PendingCount == 1 && sweep.PendingScrapCount == 1 && sweep.PendingScrapValue == 40,
                "K1-S4: a node that appears at once must not be held or count into the pending scrap.");

            float after = start + ScanPrefabRules.SweepSeconds + 0.1f;
            Check(sweep.Schedule(2, ScanPrefabRules.SweepRange, true, 70, after) && sweep.PendingCount == 1 && sweep.PendingScrapValue == 40,
                "K1-S4: a node arriving after the sweep ended must appear at once and stay out of the pending scrap.");

            var never = new ScanSweep(Slots);
            bool appearsNow = never.Schedule(0, 10f, true, 30, 1f);
            Check(appearsNow && never.PendingCount == 0 && never.PendingScrapValue == 0 && never.Progress(1f) == -1f && !never.Active,
                "K1-S4: with no ping armed (Sweep Reveal off) a node must appear at once, hold nothing and show no ring.");
        }

        // K1-S5: a ping that finds nothing still plays the ring, once vanilla's assign window has passed.
        private static void EmptyScanStillSweeps()
        {
            var sweep = new ScanSweep(Slots);
            const float armedAt = 2f;
            sweep.Arm(armedAt);

            float beforeWindow = armedAt + ScanSweep.ArmWindowSeconds - 0.01f;
            sweep.Advance(beforeWindow);
            Check(sweep.Progress(beforeWindow) == -1f && sweep.Armed,
                "K1-S5: just inside the arm window, with no node, the ring must not start yet.");

            float pastWindow = armedAt + ScanSweep.ArmWindowSeconds + 0.01f;
            sweep.Advance(pastWindow);
            Check(sweep.Progress(pastWindow) == 0f && !sweep.Armed,
                $"K1-S5: the first frame past the window must start the ring at progress 0, got {sweep.Progress(pastWindow)}.");
            Check(Close(sweep.Progress(pastWindow + 0.3f), 0.5f, 0.01f) && sweep.Progress(pastWindow + ScanPrefabRules.SweepSeconds + 0.01f) == -1f,
                "K1-S5: the ring must then run the full sweep, 0.5 at +0.3 s and gone after SweepSeconds.");

            var idle = new ScanSweep(Slots);
            idle.Advance(100f);
            Check(idle.Progress(100f) == -1f && !idle.Active, "K1-S5: a frame with no ping armed must never start a ring.");
        }

        // K1-S6: a cancelled node never appears and leaves the tally; Stop lets everything out at once.
        private static void CancelAndStop()
        {
            var sweep = new ScanSweep(Slots);
            const float armedAt = 6f;
            sweep.Arm(armedAt);
            sweep.Schedule(0, ScanPrefabRules.SweepRange, true, 40, armedAt);
            sweep.Schedule(1, 15f, true, 25, armedAt);
            sweep.Schedule(2, ScanPrefabRules.SweepRange, false, 0, armedAt);
            Check(sweep.PendingCount == 3 && sweep.PendingScrapCount == 2 && sweep.PendingScrapValue == 65,
                "K1-S6: two scrap and one other node must be held with 65 pending scrap value.");

            Check(sweep.Cancel(0) && !sweep.Cancel(0), "K1-S6: cancelling a held node must succeed once and report nothing the second time.");
            Check(!sweep.TakeDue(0, armedAt + 100f), "K1-S6: a cancelled node must never become due.");
            Check(sweep.PendingCount == 2 && sweep.PendingScrapCount == 1 && sweep.PendingScrapValue == 25,
                "K1-S6: a cancelled scrap node must leave the pending scrap value and count.");

            Check(sweep.Progress(armedAt + 0.1f) > 0f, "K1-S6: the ring must be running before the stop.");
            sweep.Stop();
            Check(sweep.Progress(armedAt + 0.1f) == -1f && !sweep.Armed, "K1-S6: Stop must hide the ring and disarm.");
            Check(sweep.TakeDue(1, armedAt) && sweep.TakeDue(2, armedAt) && sweep.PendingCount == 0,
                "K1-S6: Stop must release every held node at once, before its due time.");

            var armed = new ScanSweep(Slots);
            armed.Arm(10f);
            armed.Stop();
            armed.Advance(11f);
            Check(armed.Progress(11f) == -1f && !armed.Armed, "K1-S6: a stopped sweep must not start from its old arm.");
        }

        // K1-T1: the tally's text, with the plural.
        private static void TallyTexts()
        {
            Check(ScanPrefabRules.TallyText(412, 6) == "TOTAL $412 " + Dot + " 6 ITEMS", $"K1-T1: (412, 6) must read TOTAL $412 {Dot} 6 ITEMS, got '{ScanPrefabRules.TallyText(412, 6)}'.");
            Check(ScanPrefabRules.TallyText(17, 1) == "TOTAL $17 " + Dot + " 1 ITEM", $"K1-T1: (17, 1) must read the singular, got '{ScanPrefabRules.TallyText(17, 1)}'.");
            Check(ScanPrefabRules.TallyText(0, 0) == "TOTAL $0 " + Dot + " 0 ITEMS", $"K1-T1: (0, 0) must read TOTAL $0 {Dot} 0 ITEMS, got '{ScanPrefabRules.TallyText(0, 0)}'.");
        }

        // K1-T2: with three scrap tags held, the total counts 0, 30, 80, 150 as they appear nearest first and ends on vanilla's total.
        private static void TallyTicksToVanilla()
        {
            const int vanillaTarget = 150;
            var sweep = new ScanSweep(Slots);
            const float armedAt = 5f;
            sweep.Arm(armedAt);
            float start = armedAt + 0.1f;

            // Slot, distance, value: the nearest is not the first slot.
            sweep.Schedule(1, 10f, true, 50, start);
            sweep.Schedule(9, 16f, true, 70, start);
            sweep.Schedule(5, 4f, true, 30, start);
            Check(sweep.TallyValue(vanillaTarget) == 0 && sweep.TallyItems(3) == 0,
                "K1-T2: with every scrap node held the total must read 0 and 0 items.");

            var values = new List<int> { sweep.TallyValue(vanillaTarget) };
            var items = new List<int> { sweep.TallyItems(3) };
            bool overshoot = false;
            int[] slots = { 1, 9, 5 };
            for (int k = 0; k <= 60; k++)
            {
                float now = start + k * Frame;
                for (int i = 0; i < slots.Length; i++)
                    sweep.TakeDue(slots[i], now);

                int value = sweep.TallyValue(vanillaTarget);
                int count = sweep.TallyItems(3);
                if (value > vanillaTarget)
                    overshoot = true;
                if (value != values[values.Count - 1])
                    values.Add(value);
                if (count != items[items.Count - 1])
                    items.Add(count);
            }

            Check(string.Join(",", values) == "0,30,80,150", $"K1-T2: the total must tick 0, 30, 80, 150 as the tags appear; got {string.Join(",", values)}.");
            Check(string.Join(",", items) == "0,1,2,3", $"K1-T2: the item count must tick 0, 1, 2, 3; got {string.Join(",", items)}.");
            Check(!overshoot, "K1-T2: the total must never exceed vanilla's total.");
            Check(sweep.TallyValue(vanillaTarget) == vanillaTarget && sweep.TallyItems(3) == 3,
                "K1-T2: with nothing held the total must equal vanilla's total and the count the scrap nodes.");
        }

        // K1-T3: the quota bar's fill.
        private static void QuotaFractions()
        {
            Check(ScanPrefabRules.QuotaFraction(300, 0, 0) == 0f && ScanPrefabRules.QuotaFraction(0, 0, 0) == 0f
                && ScanPrefabRules.QuotaFraction(300, -5, 0) == 0f,
                "K1-T3: with no quota the bar must read 0 whatever the total.");
            Check(Close(ScanPrefabRules.QuotaFraction(206, 412, 0), 0.5f, 1e-5f), "K1-T3: half the quota must read 0.5.");
            Check(ScanPrefabRules.QuotaFraction(500, 412, 0) == 1f, "K1-T3: a total past the quota must clamp to 1.");
            Check(ScanPrefabRules.QuotaFraction(50, 412, 500) == 1f, "K1-T3: a quota already met must read a full bar.");
            Check(ScanPrefabRules.QuotaFraction(0, 412, 0) == 0f, "K1-T3: a zero total against a quota must read 0.");
        }

        // K1-D1: the distance on the tag's second line.
        private static void DistanceTexts()
        {
            string scrap = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 48, "Value: $48", 12, true, out _, out _);
            Check(scrap == "$48 " + Dot + " 12 m", $"K1-D1: scrap must read $48 {Dot} 12 m, got '{scrap}'.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, "Value: $48", 12, true, out _, out _) == "12 m",
                "K1-D1: a distance-only tag must read just 12 m.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "Main entrance", 38, true, out _, out _) == "Main entrance " + Dot + " 38 m",
                $"K1-D1: a point of interest must read its subtext then {Dot} 38 m.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, string.Empty, 7, true, out _, out _) == "7 m",
                "K1-D1: an empty subtext must read just 7 m, no leading separator.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, null, 7, true, out _, out _) == "7 m",
                "K1-D1: a null subtext must read just 7 m.");
        }

        // K1-O1: with Show Distance off the second line carries no distance (the no-ping timing is K1-S4).
        private static void SettingsOffReadToday()
        {
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 48, "Value: $48", 12, false, out _, out _) == "$48",
                "K1-O1: with the distance off, scrap must read $48 alone.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, "Main entrance", 12, false, out _, out _) == "Main entrance",
                "K1-O1: with the distance off, a point of interest's subtext must stay as it is.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, null, 12, false, out _, out _) == string.Empty
                && ScanPrefabRules.SecondLine(ScanLabelClass.Location, 0, string.Empty, 12, false, out _, out _) == string.Empty
                && ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, null, 12, false, out _, out _) == string.Empty,
                "K1-O1: with the distance off, an empty or null subtext must read empty.");
            Check(ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 48, "Value: $48", -1, true, out _, out _) == "$48"
                && ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, null, -1, true, out _, out _) == string.Empty,
                "K1-O1: an unknown distance must add no suffix, even on a distance-only tag.");
            Check(ScanPrefabRules.TotalText("$412") == "TOTAL $412", "K1-O1: with the sweep reveal off the total must read TOTAL $412 as before.");
        }
    }
}
