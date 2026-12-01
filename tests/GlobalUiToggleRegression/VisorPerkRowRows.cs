using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The visor perk row's engine-free rules (<see cref="VisorPerkRowModel"/>, placement P1): the boxes above the health
    /// track, the row following the track's top-line shift, the slots in Y4NGZUpgrades' own order, Upgrades' icon offset as
    /// one translation of the row, when the row draws and the stock row hides, and the alpha each hand-back owes the stock
    /// row. The expected numbers are P1's own.
    /// </summary>
    internal static class VisorPerkRowRows
    {
        private const float Tolerance = 1e-3f;

        internal static void Run(Action<bool, string> assert)
        {
            BoxesSitAboveTheTrack(assert);
            RowMovesWithTheTrack(assert);
            SlotsMirrorUpgradesOrder(assert);
            OffsetTranslatesTheRow(assert);
            DrawsOnlyBesideLiveVitals(assert);
            HandBackOwesUpgradesAlpha(assert);
        }

        // PR-G: one, two and six icons: 28.5 boxes 34.2 apart from x 171.25, each centre 16.25 above the track at its own x.
        private static void BoxesSitAboveTheTrack(Action<bool, string> assert)
        {
            assert(Near(VisorPerkRowModel.Box, 28.5f, Tolerance) && Near(VisorPerkRowModel.Pitch, 34.2f, Tolerance)
                && Near(VisorPerkRowModel.FirstLeft, 171.25f, Tolerance) && Near(VisorPerkRowModel.Above, 16.25f, Tolerance),
                $"PR-G the box is 28.5, the pitch 34.2, the first left edge x 171.25 and the centre 16.25 above the track (got {VisorPerkRowModel.Box}, {VisorPerkRowModel.Pitch}, {VisorPerkRowModel.FirstLeft}, {VisorPerkRowModel.Above})");

            foreach (int icons in new[] { 1, 2, 6 })
            {
                var shown = new bool[icons];
                var x = new float[icons];
                for (int i = 0; i < icons; i++)
                {
                    shown[i] = true;
                    x[i] = 28f * i;
                }

                bool all = true;
                for (int i = 0; i < icons; i++)
                {
                    int slot = VisorPerkRowModel.Slot(i, shown, x, icons);
                    VisorPerkRowModel.Place(slot, 0f, 0f, VisorFrameLayout.TopLineShift, out float cx, out float cy);
                    all &= slot == i && Near(cx - VisorPerkRowModel.Box / 2f, 171.25f + 34.2f * i, Tolerance)
                        && Near(cy, VisorVitalsTexts.TrackY(cx) - 16.25f, Tolerance);
                }

                assert(all, $"PR-G {icons} icon(s) take slots 0 to {icons - 1}, each box's left edge at 171.25 + 34.2 i and its centre 16.25 above the track at its x");
            }

            Box(0, out float left0, out float top0, out float right0, out float bottom0, out float y0);
            assert(Near(left0, 171.25f, 0.01f) && Near(right0, 199.75f, 0.01f) && Near(y0, 34.652f, 0.01f)
                && Near(top0, 20.40f, 0.01f) && Near(bottom0, 48.90f, 0.01f),
                $"PR-G slot 0's box is x 171.25 .. 199.75 (centre x 185.5), y 20.40 .. 48.90, centre y 34.652 (got x {left0} .. {right0}, y {top0} .. {bottom0}, centre {y0})");
            Box(1, out float left1, out float top1, out float right1, out float bottom1, out float y1);
            assert(Near(left1, 205.45f, 0.01f) && Near(right1, 233.95f, 0.01f) && Near(y1, 38.91f, 0.01f)
                && Near(top1, 24.66f, 0.01f) && Near(bottom1, 53.16f, 0.01f),
                $"PR-G slot 1's box is x 205.45 .. 233.95 (centre x 219.7), y 24.66 .. 53.16, centre y 38.91 (got x {left1} .. {right1}, y {top1} .. {bottom1}, centre {y1})");
            Box(5, out float left5, out _, out float right5, out _, out float y5);
            assert(Near(left5, 342.25f, 0.01f) && Near(right5, 370.75f, 0.01f) && Near(y5, 55.95f, 0.01f),
                $"PR-G slot 5's box is x 342.25 .. 370.75, centre y 55.95 (got x {left5} .. {right5}, centre {y5})");
        }

        // PR-A: the track is the row's only height: a top-line shift of +10 or -10 moves every box by exactly that and keeps
        // it 16.25 above the track's centre line at its x.
        private static void RowMovesWithTheTrack(Action<bool, string> assert)
        {
            bool all = true;
            foreach (float shift in new[] { 10f, -10f })
            {
                for (int slot = 0; slot < 6; slot++)
                {
                    VisorPerkRowModel.Place(slot, 0f, 0f, VisorFrameLayout.TopLineShift, out float x, out float y);
                    float moved = VisorFrameLayout.TopLineShift + shift;
                    VisorPerkRowModel.Place(slot, 0f, 0f, moved, out float shiftedX, out float shiftedY);
                    all &= Near(shiftedX, x, Tolerance) && Near(shiftedY - y, shift, Tolerance)
                        && Near(shiftedY, VisorVitalsTexts.TrackY(shiftedX, moved) - 16.25f, Tolerance);
                }
            }

            assert(all, "PR-A a top-line shift of +10 or -10 moves every perk box by exactly that and keeps it 16.25 above the track");
        }

        // PR-O: the slots follow Upgrades' row, never re-decided: x first, then sibling order, only shown icons counted.
        private static void SlotsMirrorUpgradesOrder(Action<bool, string> assert)
        {
            // Upgrades packs Lone Wolf (sibling 0) at x 0 and Buddy System (sibling 1) after it at x 28.
            assert(Slots(new[] { true, true }, new[] { 0f, 28f }, 0, 1),
                "PR-O with both perks shown, Lone Wolf takes slot 0 and Buddy System slot 1");
            assert(Slots(new[] { false, true }, new[] { 0f, 0f }, -1, 0) && Slots(new[] { false, true }, new[] { 0f, 28f }, -1, 0),
                "PR-O with Buddy System alone, it takes slot 0 and Lone Wolf none, whatever x Lone Wolf kept");
            assert(Slots(new[] { false, false }, new[] { 0f, 28f }, -1, -1), "PR-O with no perk shown, no icon takes a slot");
            assert(Slots(new[] { true, true, true }, new[] { 0f, 28f, 56f }, 0, 1, 2),
                "PR-O a third icon takes slot 2, continuing at the pitch");
            assert(Slots(new[] { true, true }, new[] { 28f, 0f }, 1, 0) && Slots(new[] { true, true }, new[] { 0f, 0f }, 0, 1),
                "PR-O Upgrades' x order beats sibling order, and sibling order breaks a tie");
        }

        // PR-F: Upgrades' offset is 1080p px, x right and y up: x 3 moves the row 4 frame px right, y 3 4 frame px up (a smaller
        // frame y), every box by the same amount and without following the track's lean.
        private static void OffsetTranslatesTheRow(Action<bool, string> assert)
        {
            assert(Near(VisorPerkRowModel.FramePer1080, 1440f / 1080f, 1e-6f),
                $"PR-F the offset's unit is 1080p px, 1440/1080 frame px each (got {VisorPerkRowModel.FramePer1080})");

            bool all = true;
            for (int slot = 0; slot < 6; slot++)
            {
                VisorPerkRowModel.Place(slot, 0f, 0f, VisorFrameLayout.TopLineShift, out float x, out float y);
                VisorPerkRowModel.Place(slot, 3f, 0f, VisorFrameLayout.TopLineShift, out float rightX, out float rightY);
                VisorPerkRowModel.Place(slot, 0f, 3f, VisorFrameLayout.TopLineShift, out float upX, out float upY);
                VisorPerkRowModel.Place(slot, -3f, -3.75f, VisorFrameLayout.TopLineShift, out float bothX, out float bothY);
                all &= Near(rightX - x, 4f, Tolerance) && Near(rightY, y, Tolerance)
                    && Near(upX, x, Tolerance) && Near(upY - y, -4f, Tolerance)
                    && Near(bothX - x, -4f, Tolerance) && Near(bothY - y, 5f, Tolerance);
            }

            assert(all, "PR-F offset x 3 moves every box 4 frame px right with no change of y, y 3 moves it 4 up, and (-3, -3.75) 4 left and 5 down");
        }

        // PR-V: nothing draws without Upgrades' root alive or without the frame's live vitals, and the stock row is hidden only
        // while those vitals live, so it is handed back without them.
        private static void DrawsOnlyBesideLiveVitals(Action<bool, string> assert)
        {
            assert(VisorPerkRowModel.Draws(true, true) && !VisorPerkRowModel.Draws(false, true) && !VisorPerkRowModel.Draws(true, false)
                && !VisorPerkRowModel.Draws(false, false),
                "PR-V the row draws only with Upgrades' root alive and the frame's vitals live");
            assert(VisorPerkRowModel.HidesStock(true) && !VisorPerkRowModel.HidesStock(false),
                "PR-V the stock row is hidden while the frame's vitals live and handed back without them");
        }

        // PR-H: the hand-back restores the alpha the claim found, so each end of a hide owes the stock row Upgrades' own alpha;
        // an owed one stays owed while another holder holds the row, and a hide again cancels it.
        private static void HandBackOwesUpgradesAlpha(Action<bool, string> assert)
        {
            assert(VisorPerkRowModel.OwesStockAlpha(false, true, false) && !VisorPerkRowModel.OwesStockAlpha(false, false, false),
                "PR-H a hide that ends owes the stock row Upgrades' alpha, and a row never hidden is owed nothing");
            assert(VisorPerkRowModel.OwesStockAlpha(true, false, false),
                "PR-H an owed alpha stays owed until it is written, as while another holder holds the row");
            assert(!VisorPerkRowModel.OwesStockAlpha(true, false, true) && !VisorPerkRowModel.OwesStockAlpha(false, true, true)
                && !VisorPerkRowModel.OwesStockAlpha(true, true, true),
                "PR-H a hide, again or still, owes nothing: the claim holds the row hidden");
        }

        // Slot slot's box with no offset where the vitals draw, frame px, and its centre's y.
        private static void Box(int slot, out float left, out float top, out float right, out float bottom, out float centreY)
        {
            VisorPerkRowModel.Place(slot, 0f, 0f, VisorFrameLayout.TopLineShift, out float centreX, out centreY);
            float half = VisorPerkRowModel.Box / 2f;
            left = centreX - half;
            right = centreX + half;
            top = centreY - half;
            bottom = centreY + half;
        }

        // True when each icon i of shown and x takes expected[i].
        private static bool Slots(bool[] shown, float[] x, params int[] expected)
        {
            for (int i = 0; i < expected.Length; i++)
            {
                if (VisorPerkRowModel.Slot(i, shown, x, shown.Length) != expected[i])
                    return false;
            }

            return true;
        }

        private static bool Near(float actual, float expected, float tolerance) => Math.Abs(actual - expected) <= tolerance;
    }
}
