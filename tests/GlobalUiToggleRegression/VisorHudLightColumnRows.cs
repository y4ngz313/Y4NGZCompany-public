using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The HUD light's mesh columns (<see cref="VisorHudLightColumns"/>: even steps of at most 160 px from a region's left
    /// edge to its right edge, whatever its width, with the buffers growing to fit; VF-LIGHT-COLS1 to 4) and its book of
    /// regions (<see cref="VisorHudLightSlots"/>: a cover with the same bounds changes nothing, a region let go is reused,
    /// the shimmer of regions under the glass is spread over frames, such a region does no pulse work, the scan lines'
    /// drift moves the child ten times a second; VF-LIGHT-SLOT1 to 5). Each failure message starts with its row id.
    /// </summary>
    internal static class VisorHudLightColumnRows
    {
        // The scan's region is 1760 px high (-160..1600): 590 scan lines, 2360 mesh rows (four a line), so 19 even columns.
        private static readonly int ScanRows = new VisorHudLightGrid(-160f, 1600f, VisorHudScanLook.Default).Rows;
        private const int Breaks = 8;

        internal static void Run(Action<bool, string> assert)
        {
            ScanRegionAt32To9(assert);
            ScanRegionAt48To9(assert);
            Guarded(assert, "VF-LIGHT-COLS3", OlderRegionsKeepTheirColumns);
            Guarded(assert, "VF-LIGHT-COLS4", BreaksAndTheVertexBudget);
            CoverCostsNothingUnlessBoundsChange(assert);
            ParkedRegionsAreReused(assert);
            ShimmerRebuildsAreSpread(assert);
            UnderRegionsDoNoPulseWork(assert);
            DriftMovesTenTimesASecond(assert);
        }

        // A row whose columns throw fails with the exception instead of ending the run.
        private static void Guarded(Action<bool, string> assert, string row, Action<Action<bool, string>> body)
        {
            try
            {
                body(assert);
            }
            catch (Exception e)
            {
                assert(false, $"{row}: the columns must not throw (got {e.GetType().Name} at {e.StackTrace?.Split('\n')[0].Trim()}).");
            }
        }

        // 5120 x 1440 or 3840 x 1080: the region runs -160..5280, which 160 px steps would take 35 columns for; the 2360 rows'
        // vertex budget gives 19 columns, spaced evenly (302.2 px).
        private static void ScanRegionAt32To9(Action<bool, string> assert) =>
            EvenFrom(assert, "VF-LIGHT-COLS1", "32:9 scan region", -160f, 5280f, 19);

        // 7680 x 1440: the region runs -160..7840, which 160 px steps would take 51 columns for; the 2360 rows' vertex budget
        // gives 19 columns, spaced evenly (444.4 px).
        private static void ScanRegionAt48To9(Action<bool, string> assert) =>
            EvenFrom(assert, "VF-LIGHT-COLS2", "48:9 scan region", -160f, 7840f, 19);

        // A fresh region's columns, filled as the light fills them for the scan's mesh, then the same buffers filled again.
        private static void EvenFrom(Action<bool, string> assert, string row, string what, float left, float right, int expected)
        {
            var columns = new VisorHudLightColumns();
            string error = null;
            try
            {
                columns.Fill(left, right, VisorHudLightColumns.EvenLimit(ScanRows, Breaks));
            }
            catch (Exception e)
            {
                error = e.GetType().Name;
            }

            bool shape = error == null && columns.Count == expected && columns.X.Length >= expected
                && columns.ShimmerTop.Length >= expected && columns.ShimmerBottom.Length >= expected
                && columns.X[0] == left && columns.X[expected - 1] == right;
            float step = (right - left) / (expected - 1);
            bool spaced = shape;
            for (int i = 1; spaced && i < expected; i++)
                spaced = Math.Abs(columns.X[i] - columns.X[i - 1] - step) < 0.01f;
            assert(shape && spaced,
                $"{row}: the {what} ({left}..{right}) must rebuild without throwing ({error ?? "no exception"}) into {expected} columns {step:0.0} px apart, the first at {left} and the last at {right} (got {columns.Count}, first {(shape || error != null ? columns.X[0] : float.NaN)}).");
        }

        // The regions of before the scan's: 16:9 at rest (-160..2720), a small one and a few narrow ones, their columns as the
        // fixed 32-column code made them; the scan's own 16:9 (-288..2848) and 21:9 (-160..3584) regions at the budget's 19.
        private static void OlderRegionsKeepTheirColumns(Action<bool, string> assert)
        {
            var columns = new VisorHudLightColumns();
            int limit = VisorHudLightColumns.EvenLimit(ScanRows, Breaks);

            columns.Fill(-160f, 2720f, limit);
            bool rest = columns.Count == 19;
            for (int i = 0; rest && i < 19; i++)
                rest = columns.X[i] == -160f + 160f * i;

            columns.Fill(100f, 180f, limit);
            bool small = columns.Count == 2 && columns.X[0] == 100f && columns.X[1] == 180f;

            columns.Fill(0f, 320f, limit);
            bool exact = columns.Count == 3 && columns.X[0] == 0f && columns.X[1] == 160f && columns.X[2] == 320f;

            columns.Fill(0f, 161f, limit);
            bool uneven = columns.Count == 3 && columns.X[0] == 0f && columns.X[1] == 80.5f && columns.X[2] == 161f;

            columns.Fill(-288f, 2848f, limit);
            bool wide169 = columns.Count == 19 && columns.X[0] == -288f && columns.X[18] == 2848f
                && Math.Abs(columns.X[1] - columns.X[0] - 3136f / 18f) < 1e-3;

            columns.Fill(-160f, 3584f, limit);
            bool wide219 = columns.Count == 19 && columns.X[0] == -160f && columns.X[18] == 3584f
                && Math.Abs(columns.X[1] - columns.X[0] - 208f) < 1e-3;

            assert(rest && small && exact && uneven && wide169 && wide219,
                $"VF-LIGHT-COLS3: -160..2720 must keep its 19 columns -160, 0, ... 2720; 100..180 its 2; 0..320 its 3 (0, 160, 320); 0..161 its 3 (0, 80.5, 161); -288..2848 and -160..3584 take the budget's 19 columns, 174.2 and 208 px apart (got rest {rest}, small {small}, exact {exact}, uneven {uneven}, 16:9 {wide169}, 21:9 {wide219}).");
        }

        // A running pulse's edges and ramp ends join a region wider than the first buffers hold (the buffers grow and keep the
        // columns already made; the limit here is above the region's 35 columns), and a region so wide that the mesh would pass
        // its vertex budget keeps its edges and takes the limit's columns evenly instead of throwing.
        private static void BreaksAndTheVertexBudget(Action<bool, string> assert)
        {
            var columns = new VisorHudLightColumns();
            columns.Fill(-160f, 5280f, 64);
            columns.Break(1000f);
            columns.Break(1000.005f);
            columns.Break(-160f);
            columns.Break(5280f);
            bool grown = columns.Count == 36 && columns.X[0] == -160f && columns.X[35] == 5280f;
            bool inOrder = true;
            for (int i = 1; i < columns.Count; i++)
                inOrder &= columns.X[i] > columns.X[i - 1];
            bool placed = false;
            for (int i = 0; i < columns.Count; i++)
                placed |= columns.X[i] == 1000f;

            int limit = VisorHudLightColumns.EvenLimit(ScanRows, Breaks);
            columns.Fill(0f, 100000f, limit);
            bool capped = columns.Count == limit && columns.X[0] == 0f && columns.X[limit - 1] == 100000f
                && (long)columns.Count * ScanRows <= VisorHudLightColumns.MaxVertices;
            columns.Fill(0f, 100000f, 0);
            bool floor = columns.Count == 2 && columns.X[0] == 0f && columns.X[1] == 100000f;

            assert(grown && inOrder && placed && capped && floor,
                $"VF-LIGHT-COLS4: a break inside a 35-column region must add one column in order and a duplicate or an edge none (grown {grown}, ascending {inOrder}, placed {placed}); a 100000 px region must take the vertex budget's {limit} columns edge to edge (got {capped}), never fewer than 2 ({floor}).");
        }

        // VF-LIGHT-SLOT1: bounds a region already holds cost nothing; other bounds, or the other kind, rebuild it; and an
        // unchanged cover leaves the region's shimmer due where it was.
        private static void CoverCostsNothingUnlessBoundsChange(Action<bool, string> assert)
        {
            var slots = new VisorHudLightSlots();
            var owner = new object();
            int made = slots.Cover(owner, 0f, 32f, 320f, 160f, true, 0f, out VisorHudLightCover first);
            int same = slots.Cover(owner, 0f, 32f, 320f, 160f, true, 0.2f, out VisorHudLightCover again);
            int moved = slots.Cover(owner, 0f, 32f, 352f, 160f, true, 0.21f, out VisorHudLightCover wider);
            slots.Cover(owner, 0f, 32f, 352f, 160f, false, 0.22f, out VisorHudLightCover kind);
            bool outcomes = first == VisorHudLightCover.Created && again == VisorHudLightCover.Unchanged
                && wider == VisorHudLightCover.Moved && kind == VisorHudLightCover.Moved;
            bool one = made == 0 && same == 0 && moved == 0 && slots.Count == 1 && slots.Find(owner) == 0;

            var held = new VisorHudLightSlots();
            held.Cover(owner, 0f, 32f, 320f, 160f, true, 0f, out _);
            held.Cover(owner, 0f, 32f, 320f, 160f, true, 0.24f, out _);
            bool notPostponed = held.TakeShimmerDue(VisorHudLightSlots.ShimmerSeconds) == 1;

            assert(outcomes && one && notPostponed,
                $"VF-LIGHT-SLOT1: a cover with the bounds the owner's region holds must change nothing, other bounds or the other kind must move it, and an unchanged cover must not postpone its shimmer (got outcomes {outcomes}, one slot {one}, shimmer kept {notPostponed}).");
        }

        // VF-LIGHT-SLOT2: a region an owner lets go is handed to the next owner (of its kind first), so owners coming and
        // going after the most at once was reached make no slot.
        private static void ParkedRegionsAreReused(Action<bool, string> assert)
        {
            var slots = new VisorHudLightSlots();
            var first = new object[13];
            var second = new object[13];
            int created = 0, reused = 0;
            for (int i = 0; i < first.Length; i++)
            {
                first[i] = new object();
                second[i] = new object();
                slots.Cover(first[i], i * 32f, 0f, i * 32f + 320f, 160f, true, 0f, out VisorHudLightCover o);
                created += o == VisorHudLightCover.Created ? 1 : 0;
            }

            bool gone = true;
            for (int i = 0; i < first.Length; i++)
                gone &= slots.Uncover(first[i]) == i && slots.Find(first[i]) < 0;
            gone &= slots.Uncover(new object()) < 0;

            bool inRange = true;
            for (int i = 0; i < second.Length; i++)
            {
                int at = slots.Cover(second[i], i * 32f, 0f, i * 32f + 320f, 160f, true, 1f, out VisorHudLightCover o);
                reused += o == VisorHudLightCover.Reused ? 1 : 0;
                inRange &= at >= 0 && at < 13;
            }

            // One parked region of each kind: an owner of a kind gets the parked region of that kind.
            var kinds = new VisorHudLightSlots();
            var plain = new object();
            var under = new object();
            int plainAt = kinds.Cover(plain, 0f, 0f, 10f, 10f, false, 0f, out _);
            int underAt = kinds.Cover(under, 0f, 0f, 10f, 10f, true, 0f, out _);
            kinds.Uncover(plain);
            kinds.Uncover(under);
            int newUnder = kinds.Cover(new object(), 1f, 1f, 11f, 11f, true, 1f, out _);
            int newPlain = kinds.Cover(new object(), 1f, 1f, 11f, 11f, false, 1f, out _);

            assert(created == 13 && slots.Count == 13 && gone && reused == 13 && inRange && newUnder == underAt && newPlain == plainAt,
                $"VF-LIGHT-SLOT2: 13 owners must make 13 regions, and 13 later owners must reuse them without making one, each kind taking its own kind first (got made {created}, reused {reused}, slots {slots.Count}, let go {gone}, kinds {newUnder == underAt && newPlain == plainAt}).");
        }

        // VF-LIGHT-SLOT3: 13 regions under the glass made on one frame rebuild their shimmer a few a frame (two at most),
        // each about every quarter second, at 30, 60 and 144 frames a second.
        private static void ShimmerRebuildsAreSpread(Action<bool, string> assert)
        {
            string detail = string.Empty;
            bool ok = true;
            foreach (int fps in new[] { 30, 60, 144 })
            {
                var slots = new VisorHudLightSlots();
                for (int i = 0; i < 13; i++)
                    slots.Cover(new object(), i * 32f, 0f, i * 32f + 320f, 160f, true, 0f, out _);

                var counts = new int[13];
                int worst = 0;
                for (int f = 1; f <= fps * 3; f++)
                {
                    int due = slots.TakeShimmerDue(f / (float)fps);
                    worst = Math.Max(worst, due);
                    for (int d = 0; d < due; d++)
                        counts[slots.Due(d)]++;
                }

                int low = int.MaxValue, high = 0;
                foreach (int count in counts)
                {
                    low = Math.Min(low, count);
                    high = Math.Max(high, count);
                }

                ok &= worst >= 1 && worst <= 2 && low >= 9 && high <= 12;
                detail += $" {fps} fps: at most {worst} a frame, {low}..{high} a region in 3 s;";
            }

            assert(ok, $"VF-LIGHT-SLOT3: 13 regions' shimmer rebuilds must come at most 2 a frame and each region 9 to 12 times in 3 s (got{detail}).");
        }

        // VF-LIGHT-SLOT4: a region under the glass carries no lift (pulse, band) even while each runs; a visor region carries
        // exactly the ones that run.
        private static void UnderRegionsDoNoPulseWork(Action<bool, string> assert)
        {
            bool under = true;
            for (int bits = 0; bits < 4; bits++)
                under &= VisorHudLightSlots.Lifts(true, (bits & 1) != 0, (bits & 2) != 0) == VisorHudLifts.None;

            assert(under && VisorHudLightSlots.Lifts(false, true, false) == VisorHudLifts.Pulse
                    && VisorHudLightSlots.Lifts(false, false, true) == VisorHudLifts.Band
                    && VisorHudLightSlots.Lifts(false, true, true) == (VisorHudLifts.Pulse | VisorHudLifts.Band)
                    && VisorHudLightSlots.Lifts(false, false, false) == VisorHudLifts.None,
                "VF-LIGHT-SLOT4: a region under the glass must never carry a pulse or band lift; a visor region only the ones that run.");
        }

        // VF-LIGHT-SLOT5: the scan lines' drift moves the light's child about 10 times a second (not every frame) and stays
        // within a quarter px of the true drift.
        private static void DriftMovesTenTimesASecond(Action<bool, string> assert)
        {
            float last = float.NaN;
            int changes = 0;
            bool within = true;
            for (int f = 0; f <= 240; f++)
            {
                float raw = VisorHudLightModel.ScanPhase(10f + f / 60f) * VisorHudLightModel.ScanPitch;
                float shift = VisorHudLightSlots.DriftShift(raw);
                within &= shift >= 0f && shift < VisorHudLightModel.ScanPitch && shift <= raw + 1e-4f && raw - shift < 0.25f + 1e-4f;
                if (shift != last)
                    changes++;
                last = shift;
            }

            assert(within && changes >= 36 && changes <= 44,
                $"VF-LIGHT-SLOT5: over 4 s at 60 frames a second the drift must move about 10 times a second (36 to 44 times) within a quarter px of the true drift (got {changes} moves, within {within}).");
        }
    }
}
