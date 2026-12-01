using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame hotbar's readout of the ammo provider, engine-free: an empty bar's number, HANDS FULL's step down under a
    /// crowding bar or prompt, a cell's spare rounds, the chainsaw's pull prompt and its fit, a bound key's picture and the
    /// throwable slot past the right tail. Lengths are frame px; measured widths are stand-ins of the frame font.
    /// </summary>
    internal static class VisorHotbarReadoutRows
    {
        private const float Digit = 10.75f; // a measured digit at the bars' cap
        private const float Word = 4f * Digit + 3f * VisorFrameHotbarBars.PullSpacing; // PULL as measured
        private const float HandsWidth = 179f; // HANDS FULL as measured

        // The shipped utility outline's ink extent, part px with y down; the throwable slot draws it at the mirrored place.
        private const float InkLeft = -61.238f, InkTop = -57.376f, InkRight = 0.5f, InkBottom = 0.5f;

        internal static void Run(Action<bool, string> assert)
        {
            EmptyNumberWarns(assert);
            HandsFullStepsDownOnlyWhenCrowded(assert);
            SpareSitsInItsCorner(assert);
            SpareLevelsAndChanges(assert);
            PullLeavesNoTrace(assert);
            PullPromptStandsOnTheLine(assert);
            PullPromptGrowsTheCover(assert);
            PullPromptFitsItsRoom(assert);
            KeyPictureReadsItsLabel(assert);
            ThrowableMirrorsTheUtilitySlot(assert);
            PocketLitFlashlightReadsAtRest(assert);
            PocketLitFlashlightGoesWithItsLight(assert);
            PocketLitFlashlightCost(assert);
            ReadoutAllocatesNothing(assert);
        }

        private static void EmptyNumberWarns(Action<bool, string> assert)
        {
            var bars = new VisorFrameHotbarBars();
            bars.Set(0, VisorHotbarGauge.OfCharge(0f));
            bars.Set(1, VisorHotbarGauge.OfAmmo(0, 30));
            bars.Set(2, VisorHotbarGauge.OfAmmo(0, 2));
            bars.Set(3, VisorHotbarGauge.OfAmmo(1, 30));
            bars.Set(4, VisorHotbarGauge.OfCharge(0.004f));
            bars.Set(5, VisorHotbarGauge.OfPull(0, 4));
            bars.Set(7, VisorHotbarGauge.OfCharge(0.2f));
            bool warns = bars.NumberWarns(0) && bars.NumberWarns(1) && bars.NumberWarns(2) && bars.NumberWarns(4) && bars.ChargeLow(4);
            bool quiet = !bars.NumberWarns(3) && !bars.NumberWarns(5) && !bars.NumberWarns(6) && !bars.NumberWarns(7);
            bool lit = bars.Lit(0) == 0 && bars.Lit(1) == 0 && bars.Lit(3) == 1 && bars.Number(4) == 1 && bars.Lit(4) == 1;
            assert(VisorFrameHotbarBars.EmptyNumberWarns && warns && quiet && lit,
                $"VF-BAR-EMPTY: an empty charge's or gun's 0 draws in the warning colour over all-unlit ticks; 1 of 30 rounds lights one tick and reads 1 without warning, a charge of 0.004 lights one tick, reads 1 and warns as a low charge; a charge of 20 %, a prompt's 0 pulls landed or a slot with no gauge never warn (got warns {warns}, quiet {quiet}, lit {lit}).");
        }

        private static void HandsFullStepsDownOnlyWhenCrowded(Action<bool, string> assert)
        {
            VisorHotbarGauge[] gauges =
            {
                VisorHotbarGauge.OfCharge(1f), VisorHotbarGauge.OfAmmo(1, 2), VisorHotbarGauge.OfAmmo(100, 100), VisorHotbarGauge.OfPull(1, 4),
                VisorHotbarGauge.OfCharge(0.05f),
            };
            float[] widths = { 3f * Digit, Digit, 3f * Digit, 3f * Digit, Digit };
            float firstStep = float.NaN;
            bool same = true, holds = true;
            int crowded = 0, clear = 0;
            float worstAfter = float.MaxValue, worstCell = float.MaxValue;
            string steps = string.Empty;
            float half = HandsWidth / 2f;
            float from = VisorFrameLayout.CentreX - half, to = VisorFrameLayout.CentreX + half;
            for (int count = 1; count <= VisorFrameHotbarModel.MaxSlots; count++)
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, true);
                row.SetHandsWidth(HandsWidth);
                float step = VisorFrameHotbarBars.HandsStep(row);
                firstStep = count == 1 ? step : firstStep;
                same &= Math.Abs(step - firstStep) <= 1e-3f;
                float top = VisorFrameHotbarBars.HandsTopInk(row);
                holds &= new VisorFrameHotbarBars().HandsShift(row) == 0f;
                for (int slot = 0; slot < count; slot++)
                {
                    // The slot measured is the held one: only it shows its bar, a low charge's mark too.
                    VisorFrameHotbarModel held = VisorHotbarBarRows.Row(count, slot, true);
                    held.SetHandsWidth(HandsWidth);
                    for (int g = 0; g < gauges.Length; g++)
                    {
                        var bars = new VisorFrameHotbarBars();
                        bars.SetMarkDrawn(true);
                        VisorHotbarBarRows.Feed(bars, held, At(slot, gauges[g]));
                        bars.SetNumberWidth(slot, widths[g]);
                        bars.SetPromptWidths(slot, Word, 28.2f, 28.2f, widths[g]);
                        holds &= bars.Place(held, slot, out VisorHotbarBarPlace place);
                        float lowest = bars.LowestInk(slot, place, from, to);
                        float shift = bars.HandsShift(held);
                        if (lowest + VisorFrameHotbarBars.ClearGlass > top)
                        {
                            crowded++;
                            holds &= shift == step;
                            worstAfter = Math.Min(worstAfter, top + shift - lowest);
                        }
                        else
                        {
                            clear++;
                            holds &= shift == 0f;
                        }
                    }
                }

                // The shifted text's bottom ink stays clear of the highest cell's selected line and its edge.
                float highest = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    row.CellTop(i, out float left, out float right);
                    highest = Math.Min(highest, Math.Min(left, right));
                }

                float textBottom = row.HandsFullBaseline() + step + VisorFrameEdge.TextWidth(VisorFrameHotbarModel.HandsFullCap);
                worstCell = Math.Min(worstCell, highest - VisorFrameEdge.HalfWidth(VisorFrameLayout.SelectedLine) - textBottom);
                steps += $" {count}: {step:0.00};";
            }

            Console.WriteLine($"VF-BAR-HANDS values, HANDS FULL's step down per slot count:{steps} crowded {crowded}, clear {clear}, least clearance over a bar or prompt {worstAfter:0.00}, under the cells {worstCell:0.00}.");
            assert(same && holds && crowded > 0 && clear > 0 && worstAfter >= VisorFrameHotbarBars.ClearGlass - 1e-3f
                    && worstCell >= VisorFrameHotbarBars.ClearGlass,
                $"VF-BAR-HANDS: HANDS FULL ({HandsWidth} px wide) steps down {firstStep:0.00} px, the same at every count ({same}), only while the held slot's bar's (a low charge's mark included) or a prompt's ink over it comes within {VisorFrameHotbarBars.ClearGlass} px of its top ink, else not at all ({holds}; crowded {crowded}, clear {clear}); stepped, it keeps {worstAfter:0.00} px from the lowest such ink and {worstCell:0.00} px above the highest cell's selected line and edge, both at least {VisorFrameHotbarBars.ClearGlass}.");
        }

        private static void SpareSitsInItsCorner(Action<bool, string> assert)
        {
            bool placed = true, near = true, covered = true;
            string got = string.Empty;
            foreach ((int count, float l, float r, float t, float b) in new[] { (4, 1083f, 1106f, 1217f, 1236f), (8, 855f, 876f, 1284f, 1305f) })
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, 0, false);
                row.SetHandsWidth(HandsWidth);
                var bars = new VisorFrameHotbarBars();
                bars.SetSpare(0, 96);
                placed &= bars.PlaceSpare(row, 0, out float right, out float baseline, out float slope);
                VisorFrameCell cell = row.Cell(0);
                row.CellTop(0, out _, out float topRight);
                placed &= right == cell.Right - VisorFrameHotbarBars.SpareInset && slope == cell.Slope
                    && Math.Abs(baseline - VisorFrameHotbarBars.NumberCap - (topRight + slope * (right - cell.Right)) - VisorFrameHotbarBars.SpareDrop) <= 1e-3f;
                float left = right - 2f * Digit;
                float leftBaseline = baseline + slope * (left - right);
                float top = Math.Min(baseline, leftBaseline) - VisorFrameHotbarBars.NumberCap;
                float bottom = Math.Max(baseline, leftBaseline);
                near &= Math.Abs(left - l) <= 3f && Math.Abs(right - r) <= 3f && Math.Abs(top - t) <= 3f && Math.Abs(bottom - b) <= 3f;
                row.Bounds(bars, 8f, out float coverLeft, out float coverTop, out float coverRight, out float coverBottom);
                covered &= left >= coverLeft && right <= coverRight && top >= coverTop && bottom <= coverBottom;
                got += $" {count} slots: {left:0.0}..{right:0.0} x {top:0.0}..{bottom:0.0} (picture {l}..{r} x {t}..{b});";
            }

            var four = VisorHotbarBarRows.Row(4, 1, false);
            var hidden = new VisorFrameHotbarBars();
            bool none = !hidden.SpareShows(four, 0) && !hidden.PlaceSpare(four, 0, out _, out _, out _);
            hidden.SetSpare(5, 3);
            hidden.SetSpare(1, 0);
            bool past = !hidden.SpareShows(four, 5);
            bool gaugeless = hidden.SpareShows(four, 1) && hidden.Kind(1) == VisorHotbarGaugeKind.None;
            assert(placed && near && covered && none && past && gaugeless,
                $"VF-SPARE-PLACE: a spare draws right-aligned {VisorFrameHotbarBars.SpareInset} px in from its cell's right side, its cap top {VisorFrameHotbarBars.SpareDrop} px under the cell's top edge, leaning with it, at any fit ({placed}); \"96\" lands within 3 px of the picture at 4 and 8 slots ({near};{got}) and inside the hotbar's light cover ({covered}); none shows without a spare, past the row's count, and one shows over the held slot with no gauge (got none {none}, past {past}, no gauge {gaugeless}).");
        }

        private static void SpareLevelsAndChanges(Action<bool, string> assert)
        {
            var bars = new VisorFrameHotbarBars();
            bool first = bars.SetSpare(0, 0);
            bool again = bars.SetSpare(0, 0);
            bool changed = bars.SetSpare(1, 12);
            bool outside = bars.SetSpare(8, 3) || bars.SetSpare(-1, 3);
            bool levels = bars.SpareWarns(0) && bars.SpareLevel(0, 0f, 1f) == 1f && bars.SpareLevel(0, 1f, 1f) == 1f && bars.SpareLevel(0, 0.5f, 1f) == 1f
                && bars.SpareLevel(0, 0f, 0f) == 0f && VisorSlotFadeRows.Near(bars.SpareLevel(0, 0f, 0.5f), 0.5f)
                && !bars.SpareWarns(1) && bars.SpareLevel(1, 0f, 1f) == VisorFrameLayout.CellLevel
                && bars.SpareLevel(1, 1f, 1f) == VisorFrameHotbarBars.SpareHeldLevel
                && VisorSlotFadeRows.Near(bars.SpareLevel(1, 0.5f, 1f), (VisorFrameLayout.CellLevel + VisorFrameHotbarBars.SpareHeldLevel) / 2f)
                && bars.SpareLevel(1, 0f, 0f) == 0f && bars.SpareLevel(1, 1f, 0f) == 0f
                && VisorSlotFadeRows.Near(bars.SpareLevel(1, 0f, 0.5f), VisorFrameLayout.CellLevel / 2f);
            VisorHotbarGauge rifle = VisorHotbarGauge.OfAmmo(20, 30);
            bars.Set(2, rifle);
            bool barKeeps = !bars.Set(2, rifle.WithSpare(90)) && bars.Spare(2) == -1;
            VisorHotbarGauge spared = rifle.WithSpare(90);
            bool gauges = VisorHotbarGauge.None.Spare == -1 && rifle.Spare == -1 && VisorHotbarGauge.OfCharge(0.5f).Spare == -1
                && VisorHotbarGauge.OfPull(1, 4).Spare == -1 && rifle.WithSpare(-5).Spare == -1
                && rifle.WithSpare(5000).Spare == VisorHotbarGauge.MaxRounds
                && spared.Spare == 90 && spared.Rounds == 20 && spared.Capacity == 30 && spared.Kind == VisorHotbarGaugeKind.Ammo;
            assert(first && !again && changed && !outside && levels && barKeeps && gauges,
                $"VF-SPARE-LEVEL: over the held slot a spare of 0 draws in the warning colour at full level, any other at the cells' level, {VisorFrameHotbarBars.SpareHeldLevel} at the throwable's full held weight and half way between at half; each at 0 at rest and half way at half the slot's weight ({levels}); a spare reports a change only when it changes and outside 0..7 never (got first {first}, again {again}, changed {changed}, outside {outside}); a gauge's spare is -1 unless given, under 0 none, cut to {VisorHotbarGauge.MaxRounds}, the rest kept ({gauges}); a new spare alone redraws no bar ({barKeeps}).");
        }

        private static void PullLeavesNoTrace(Action<bool, string> assert)
        {
            VisorHotbarGauge pull = VisorHotbarGauge.OfPull(1, 4);
            bool clamps = pull.Kind == VisorHotbarGaugeKind.Pull && pull.Rounds == 1 && pull.Capacity == 4
                && VisorHotbarGauge.OfPull(9, 4).Rounds == 3 && VisorHotbarGauge.OfPull(-1, 0).Capacity == 1
                && VisorHotbarGauge.OfPull(-1, 0).Rounds == 0 && VisorHotbarGauge.OfPull(2, 5000).Capacity == VisorHotbarGauge.MaxRounds;
            var row = VisorHotbarBarRows.Row(4, 0, false);
            var bars = new VisorFrameHotbarBars();
            bool first = bars.Set(0, pull);
            bars.SetPromptWidths(0, Word, 28.2f, 28.2f, 3f * Digit);
            bool state = bars.PullText(0) == "1/4" && bars.Number(0) == 1 && bars.Capacity(0) == 4 && !bars.Ticked(0)
                && bars.Lit(0) == 0 && bars.Rounds(0) == 0 && !bars.NumberWarns(0) && bars.Shows(row, 0)
                && !bars.PlaceOverUtility(row, 0, InkLeft, InkTop, InkRight, out _);
            bool same = !bars.Set(0, pull);
            bool landed = bars.Set(0, VisorHotbarGauge.OfPull(2, 4)) && bars.PullText(0) == "2/4";

            bars.Set(0, VisorHotbarGauge.OfAmmo(100, 100));
            bars.SetNumberWidth(0, 3f * Digit);
            var fresh = new VisorFrameHotbarBars();
            fresh.Set(0, VisorHotbarGauge.OfAmmo(100, 100));
            fresh.SetNumberWidth(0, 3f * Digit);
            bars.Place(row, 0, out VisorHotbarBarPlace back);
            fresh.Place(row, 0, out VisorHotbarBarPlace clean);
            bool trace = bars.PullText(0) == null && bars.Ticked(0) && bars.Lit(0) == 10 && fresh.Lit(0) == 10
                && VisorHotbarBarRows.Same(back, clean) && back.Fit == clean.Fit;
            assert(clamps && first && state && same && landed && trace,
                $"VF-PULL-STATE: a pull prompt keeps its pulls needed in 1..{VisorHotbarGauge.MaxRounds} and landed below them ({clamps}); it reads landed/needed, lights no tick, never warns and never draws over the utility slot ({state}); the same pulls report no change, a new pull does ({same}, {landed}); a slot moving from a prompt to 100 of 100 rounds draws ten lit ticks placed as a fresh slot's ({trace}).");
        }

        private static void PullPromptStandsOnTheLine(Action<bool, string> assert)
        {
            bool holds = true, near = true;
            string got = string.Empty;
            float text = VisorFrameEdge.TextWidth(VisorFrameHotbarBars.NumberCap);
            foreach ((int count, float l, float r, float t, float b) in new[] { (4, 1000f, 1126f, 1139f, 1178f), (8, 775f, 901f, 1202f, 1241f) })
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, false);
                var bars = new VisorFrameHotbarBars();
                bars.Set(0, VisorHotbarGauge.OfPull(1, 4));
                bars.SetPromptWidths(0, Word, 28.2f, 28.2f, 3f * Digit);
                bars.Place(row, 0, out VisorHotbarBarPlace p);
                float footX = p.OriginX + 28.2f / 2f;
                float foot = p.OriginY + VisorFrameHotbarBars.KeyBelow + p.Shear * (footX - p.OriginX);
                float chord = (VisorFrameHotbarBars.Line(row, p.Right) - VisorFrameHotbarBars.Line(row, p.Left)) / (p.Right - p.Left);
                holds &= p.Fit == VisorPullFit.Whole
                    && Math.Abs((p.Left + p.Right) / 2f - row.Cell(0).CentreX) <= 1e-3f
                    && Math.Abs(p.OriginX - p.Left - Word - VisorFrameHotbarBars.NumberGap) <= 1e-3f
                    && Math.Abs(p.InkRight - p.OriginX - 28.2f) <= 1e-3f
                    && Math.Abs(p.NumberX - p.InkRight - VisorFrameHotbarBars.NumberGap) <= 1e-3f
                    && Math.Abs(p.Right - p.NumberX - 3f * Digit) <= 1e-3f
                    && Math.Abs(foot - VisorFrameHotbarBars.Line(row, footX)) <= 1e-3f
                    && Math.Abs(p.Shear - chord) <= 1e-4f
                    && Math.Abs(p.Baseline - (p.OriginY + p.Shear * (p.NumberX - p.OriginX))) <= 1e-3f;
                float bottom = Math.Max(foot, foot + p.Shear * 28.2f) + VisorFrameHotbarBars.KeyEdgeDown;
                near &= Math.Abs(p.Left - text - l) <= 3f && Math.Abs(p.Right + text - r) <= 3f;
                got += $" {count} slots: {p.Left - text:0.0}..{p.Right + text:0.0} x {p.Top:0.0}..{bottom:0.0} (picture {l}..{r} x {t}..{b});";
            }

            assert(holds && near,
                $"VF-PULL-PLACE: PULL, the reload key and 1/4 draw {VisorFrameHotbarBars.NumberGap:0.00} px apart in one box centred on the cell, the key's foot on the bars' line at its middle and the texts' baseline {VisorFrameHotbarBars.KeyBelow:0.00} px above it, leaning along the line's chord under the box ({holds}); its box, dark edges in, lands within 3 px of the picture across at 4 and 8 slots, the y as the rule gives it ({near};{got}).");
        }

        private static void PullPromptGrowsTheCover(Action<bool, string> assert)
        {
            bool grows = true, plainShort = true;
            string got = string.Empty;
            float text = VisorFrameEdge.TextWidth(VisorFrameHotbarBars.NumberCap);
            foreach (int count in new[] { 4, 8 })
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, false);
                row.SetHandsWidth(HandsWidth);
                int slot = count / 2; // the cell right of the centre, where the line stands highest
                var bars = new VisorFrameHotbarBars();
                VisorHotbarBarRows.Feed(bars, row, At(slot, VisorHotbarGauge.OfPull(1, 4)));
                bars.SetPromptWidths(slot, Word, 28.2f, 28.2f, 3f * Digit);
                grows &= bars.Place(row, slot, out VisorHotbarBarPlace p);
                // The prompt's ink with its dark edges: the texts' ends, the key cap's top and its foot.
                float left = p.Left - text, right = p.Right + text, top = p.Top - VisorFrameHotbarBars.KeyEdgeDown;
                float foot = p.OriginY + VisorFrameHotbarBars.KeyBelow;
                float bottom = Math.Max(foot, foot + p.Shear * (p.InkRight - p.OriginX)) + VisorFrameHotbarBars.KeyEdgeDown;
                row.Bounds(bars, 8f, out float coverLeft, out float coverTop, out float coverRight, out float coverBottom);
                grows &= p.Fit == VisorPullFit.Whole && coverLeft <= left && coverRight >= right && coverTop <= top && coverBottom >= bottom;

                // The same slot's charge bar shows only while held.
                VisorFrameHotbarModel held = VisorHotbarBarRows.Row(count, slot, false);
                held.SetHandsWidth(HandsWidth);
                var plain = new VisorFrameHotbarBars();
                VisorHotbarBarRows.Feed(plain, held, At(slot, VisorHotbarGauge.OfCharge(0.68f)));
                plain.SetNumberWidth(slot, 2f * Digit);
                held.Bounds(plain, 8f, out _, out float plainTop, out _, out _);
                plainShort &= plain.Shows(held, slot) && plainTop > top;
                got += $" {count} slots, cell {slot}: prompt {left:0.0}..{right:0.0} x {top:0.0}..{bottom:0.0}, cover {coverLeft:0.0}..{coverRight:0.0} x {coverTop:0.0}..{coverBottom:0.0}, a charge bar's cover top {plainTop:0.0};";
            }

            assert(grows && plainShort,
                $"VF-PULL-COVER: a resting slot's pull prompt grows the row's extent and light cover over its texts and its key cap, dark edges in, at 4 and 8 slots ({grows}); a charge bar in the same slot, held, leaves the cover's top below the key cap's ({plainShort}) (got{got}).");
        }

        private static void PullPromptFitsItsRoom(Action<bool, string> assert)
        {
            float text = VisorFrameEdge.TextWidth(VisorFrameHotbarBars.NumberCap);
            string[] labels = { "R", "NUM5", "MIDDLEBUTTON" };
            bool holds = true;
            string got = string.Empty;
            foreach ((int count, VisorPullFit r, VisorPullFit num5, VisorPullFit middle) in new[]
            {
                (4, VisorPullFit.Whole, VisorPullFit.Whole, VisorPullFit.Cut),
                (8, VisorPullFit.Whole, VisorPullFit.NoWord, VisorPullFit.Cut),
            })
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, false);
                float room = VisorFrameHotbarBars.PromptRoom(row);
                got += $" {count} slots, room {room:0.00}:";
                for (int i = 0; i < labels.Length; i++)
                {
                    VisorPullFit expected = i == 0 ? r : i == 1 ? num5 : middle;
                    var key = new VisorKeyPicture();
                    key.SetLabel(labels[i], false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
                    var bars = new VisorFrameHotbarBars();
                    bars.Set(0, VisorHotbarGauge.OfPull(1, 4));
                    bars.SetPromptWidths(0, Word, key.Width, key.MinWidth, 3f * Digit);
                    bars.Place(row, 0, out VisorHotbarBarPlace p);
                    // The prompt draws a key not cut at its own width, the place's two x only within a float's rounding of it.
                    float placed = p.InkRight - p.OriginX;
                    float keyWidth = p.Fit == VisorPullFit.Cut ? placed : key.Width;
                    float boxLeft = p.Fit == VisorPullFit.Whole ? p.Left - text : p.OriginX - VisorFrameHotbarBars.KeyEdgeAcross;
                    float box = p.Right + text - boxLeft;
                    key.Lay(p.OriginX, keyWidth, p.OriginX, p.OriginY, p.Shear, VisorTipRows.Mono, VisorTipRows.Ellipsis);
                    string shown = key.Text.Text;
                    bool drawn = p.Fit == VisorPullFit.Cut
                        ? shown != null && shown.EndsWith(VisorTipRows.Ellipsis, StringComparison.Ordinal)
                            && VisorTipRows.Mono(shown, key.Style()) <= keyWidth - VisorTipSheet.Padding(key.Cell) + 1e-3f
                            && keyWidth < key.Width && keyWidth >= key.MinWidth
                        : shown == labels[i] && Math.Abs(placed - key.Width) <= 1e-3f;
                    holds &= p.Fit == expected && box <= room + 1e-3f && drawn;
                    got += $" {labels[i]} {p.Fit} box {box:0.00} key {keyWidth:0.00} \"{shown}\";";
                }
            }

            Console.WriteLine($"VF-PULL-FIT values:{got}");
            assert(holds,
                $"VF-PULL-FIT: a prompt takes the first step that fits the room its neighbours' two-digit bars leave it, dark edges in and {VisorFrameHotbarBars.ClearGlass} px clear: whole, then without PULL, then its key's text cut with an ellipsis to the width left; R stays whole at 4 and 8 slots, NUM5 drops PULL at 8, MIDDLEBUTTON is cut at both, and no box passes its room (got{got}).");
        }

        private static void KeyPictureReadsItsLabel(Action<bool, string> assert)
        {
            var key = new VisorKeyPicture();
            string label = "r";
            bool read = key.SetLabel(label, false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bool byReference = key.SetLabel(label, false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bool byValue = key.SetLabel(new string('r', 1), false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            float width = VisorTipSheet.PictureWidth(VisorTipCell.Keycap, VisorTipRows.Mono("R", VisorTipSheet.TextStyle(VisorTipCell.Keycap)));
            bool cap = key.Shown && key.Cell == VisorTipCell.Keycap && key.Width == width;
            key.Lay(100f, key.Width, 100f, 500f, 0.1f, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            float centre = 100f + width / 2f;
            bool laid = key.QuadCount > 0 && key.Text.Text == "R" && key.Text.X == centre
                && Math.Abs(key.Text.Y - (500f + 0.1f * (centre - 100f))) <= 1e-3f && key.Text.Slope == 0.1f;
            bool padRead = key.SetLabel(label, true, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);

            var plain = new VisorKeyPicture();
            plain.SetLabel("e", false, false, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            plain.Lay(0f, plain.Width, 0f, 0f, 0f, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bool noSheet = plain.Shown && plain.QuadCount == 0 && plain.Text.Text == "E"
                && plain.Width == VisorTipRows.Mono("E", VisorTipsTable.Key);

            var empty = new VisorKeyPicture();
            empty.SetLabel(string.Empty, false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            empty.Lay(0f, 40f, 0f, 0f, 0f, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bool none = !empty.Shown && empty.Width == 0f && empty.QuadCount == 0 && empty.Text.Text == null;
            assert(read && !byReference && !byValue && cap && laid && padRead && noSheet && none,
                $"VF-KEY-PICTURE: a bound key's label reads as a control tip's key cap, its text in capitals centred on the box and leaning with the line ({cap}, {laid}); the same label by reference or value is not read again, a controller flip is ({read}, {byReference}, {byValue}, {padRead}); without the sheet it is the label alone in capitals ({noSheet}); an empty label draws nothing ({none}).");
        }

        private static void ThrowableMirrorsTheUtilitySlot(Action<bool, string> assert)
        {
            float keyWidth = VisorTipSheet.PictureWidth(VisorTipCell.Keycap, VisorTipRows.Mono("G", VisorTipSheet.TextStyle(VisorTipCell.Keycap)));
            bool placed = true, near = true;
            string got = string.Empty;
            foreach ((int count, float l, float r, float t, float b) in new[] { (4, 1671f, 1773f, 1305f, 1385f), (8, 1884f, 1986f, 1346f, 1426f) })
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, false);
                row.ThrowableAnchor(out float x, out float y, out float shear);
                VisorFrameLayout.TailPoint(row.RightCap, 1f, out float tailX, out _, out _);
                placed &= VisorFrameThrowableModel.Place(row, InkLeft, InkTop, InkRight, InkBottom, out VisorThrowablePlace p)
                    && Math.Abs(x - tailX - VisorFrameHotbarModel.UtilityGap) <= 1e-3f
                    && Math.Abs(y - (VisorFrameRim.ChinY(x) - VisorFrameLayout.HotbarGap)) <= 1e-3f
                    && shear == -VisorFrameHotbarModel.UtilityLean && p.Shear == shear
                    && Math.Abs(p.InkLeft - (x - InkRight)) <= 1e-3f && Math.Abs(p.InkRight - (x - InkLeft)) <= 1e-3f
                    && Math.Abs(p.IconX - (p.InkLeft + p.InkRight) / 2f) <= 1e-3f
                    && Math.Abs(p.IconBox - VisorFrameThrowableModel.IconBox * (InkBottom - InkTop)) <= 1e-3f
                    && Math.Abs(p.TextX - p.InkRight - VisorFrameThrowableModel.TextGap) <= 1e-3f;
                float along = shear * (p.TextX - p.OriginX);
                placed &= Math.Abs(p.CountBaseline - (p.OriginY + InkTop + along) - VisorFrameThrowableModel.CountDrop) <= 1e-3f
                    && Math.Abs(p.OriginY + InkBottom + along - p.KeyBaseline - VisorFrameThrowableModel.KeyRise) <= 1e-3f;
                float right = p.TextX + keyWidth;
                float top = Math.Min(p.OriginY + InkTop + shear * (p.InkLeft - p.OriginX), p.CountBaseline - VisorFrameThrowableModel.CountCap);
                float bottom = Math.Max(p.OriginY + InkBottom + shear * (p.InkRight - p.OriginX),
                    p.KeyBaseline + VisorFrameHotbarBars.KeyBelow + shear * keyWidth);
                near &= Math.Abs(p.InkLeft - l) <= 3f && Math.Abs(right - r) <= 3f;
                got += $" {count} slots: {p.InkLeft:0.0}..{right:0.0} x {top:0.0}..{bottom:0.0} (picture {l}..{r} x {t}..{b}, y {top - t:+0.0;-0.0} / {bottom - b:+0.0;-0.0});";
            }

            var model = new VisorFrameThrowableModel();
            bool first = model.Set(true, 3, false);
            int version = model.Version;
            bool same = !model.Set(true, 3, false) && model.Version == version;
            bool rest = model.IconLevelNow == VisorFrameThrowableModel.IconLevel && model.CountLevelAt(0f) == VisorFrameThrowableModel.CountLevel
                && VisorFrameThrowableModel.KeyLevelAt(0f) == VisorFrameThrowableModel.KeyLevel && !model.CountWarns;
            bool half = VisorSlotFadeRows.Near(model.CountLevelAt(0.5f), (VisorFrameThrowableModel.CountLevel + 1f) / 2f)
                && VisorSlotFadeRows.Near(VisorFrameThrowableModel.KeyLevelAt(0.5f), (VisorFrameThrowableModel.KeyLevel + 1f) / 2f);
            bool held = model.Set(true, 3, true) && model.Held && model.CountLevelAt(1f) == 1f
                && VisorFrameThrowableModel.KeyLevelAt(1f) == 1f && model.IconLevelNow == VisorFrameThrowableModel.IconLevel;
            model.Set(true, -4, false);
            bool empty = model.Count == 0 && model.CountWarns && model.CountLevelAt(0f) == 1f && model.CountLevelAt(0.5f) == 1f
                && model.IconLevelNow == VisorFrameThrowableModel.EmptyIconLevel;
            bool clamp = model.Set(true, 5000, false) && model.Count == VisorFrameThrowableModel.MaxCount;
            bool noCells = !VisorFrameThrowableModel.Place(new VisorFrameHotbarModel(), InkLeft, InkTop, InkRight, InkBottom, out _);
            assert(placed && near && first && same && rest && half && held && empty && clamp && noCells,
                $"VF-THROW: the throwable slot draws the utility outline at full size {VisorFrameHotbarModel.UtilityGap} px right of the right tail's end and {VisorFrameLayout.HotbarGap} px above the chin there, its ink rising rightward from that point at the utility slot's lean mirrored, the icon centred, the count's and key's left edge {VisorFrameThrowableModel.TextGap:0.00} px right of the ink, the count's baseline under its top line and the key's foot on its bottom line ({placed}); within 3 px of the picture across, the y as the rule gives it ({near};{got}); at rest (held weight 0) the icon, count and key are {VisorFrameThrowableModel.IconLevel}, {VisorFrameThrowableModel.CountLevel} and {VisorFrameThrowableModel.KeyLevel}, held (1) the count and key full, half way through the held fade half way between, the icon at any weight as at rest, at 0 the count warns at full over a {VisorFrameThrowableModel.EmptyIconLevel} icon (got rest {rest}, half {half}, held {held}, empty {empty}); the count is cut to 0..{VisorFrameThrowableModel.MaxCount} and only a change moves the version ({first}, {same}, {clamp}); a row without cells places none ({noCells}).");
        }

        private static void ReadoutAllocatesNothing(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(8, 1, true);
            row.SetHandsWidth(HandsWidth);
            var fades = new VisorSlotFades();
            var bars = new VisorFrameHotbarBars();
            var utility = new VisorFrameHotbarBars();
            utility.SetMarkDrawn(true);
            var key = new VisorKeyPicture();
            var model = new VisorFrameThrowableModel();
            const string label = "R";
            VisorHotbarGauge pull = VisorHotbarGauge.OfPull(1, 4);
            VisorHotbarGauge rifle = VisorHotbarGauge.OfAmmo(20, 30).WithSpare(90);
            VisorHotbarGauge low = VisorHotbarGauge.OfCharge(0.05f);
            float sink = 0f;
            for (int i = 0; i < 100; i++)
                sink += Paint(row, fades, bars, utility, key, model, label, pull, rifle, low);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                sink += Paint(row, fades, bars, utility, key, model, label, pull, rifle, low);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0 && sink != 0f,
                $"VF-READOUT-COST: after warm-up 1000 paints of a resting prompt, the held rifle and its spare, a resting low charge, a low charge's mark over the utility slot, the key and the throwable, each fed as its slot shows it, set, placed and laid, with HANDS FULL's step, allocate nothing ({allocated} bytes).");
        }

        private static void PocketLitFlashlightReadsAtRest(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, 1, false);
            var fades = new VisorSlotFades();
            var bars = new VisorFrameHotbarBars();
            fades.Step(row.Count, row.Selected, 0f);
            VisorHotbarGauge flashlight = VisorHotbarGauge.OfCharge(0.8f);
            VisorHotbarGauge battery = VisorHotbarGauge.OfCharge(0.4f);

            // Cell 0: the lit pocketed flashlight; cell 1: the held battery item; cell 2: a second, unlit flashlight.
            FeedCell(fades, bars, 0, flashlight, true);
            FeedCell(fades, bars, 1, battery, false);
            FeedCell(fades, bars, 2, flashlight, false);
            bool pocket = bars.Shows(row, 0) && bars.Kind(0) == VisorHotbarGaugeKind.Charge && bars.Number(0) == 80 && bars.Lit(0) == 8
                && fades.Lit(0) == 0f && VisorSlotFade.IconLevel(fades.Lit(0)) == VisorFrameLayout.IconLevel;
            bool held = bars.Shows(row, 1) && bars.Kind(1) == VisorHotbarGaugeKind.Charge && bars.Number(1) == 40 && bars.Lit(1) == 4;
            bool atHeldLevels = bars.TickLevel(fades.BarLit(0), 0, 0) > 0f
                && bars.TickLevel(fades.BarLit(0), 0, 0) == bars.TickLevel(fades.BarLit(1), 1, 0)
                && bars.TickLevel(fades.BarLit(0), 0, 9) > 0f
                && bars.TickLevel(fades.BarLit(0), 0, 9) == bars.TickLevel(fades.BarLit(1), 1, 9)
                && bars.NumberLevel(fades.BarLit(0), 0) > 0f && bars.NumberLevel(fades.BarLit(0), 0) == bars.NumberLevel(fades.BarLit(1), 1);
            bool other = !bars.Shows(row, 2) && bars.Kind(2) == VisorHotbarGaugeKind.None && bars.Number(2) == 0 && fades.BarLit(2) == 0f;
            assert(pocket && held && atHeldLevels && other,
                $"VF-POCKET-LIT: with a battery item held (80 and 40 %), the lit flashlight in the pocket shows its ten ticks and 80 % over its resting cell at the held cell's tick and number levels, the cell's own weight and icon staying at rest ({pocket}, {atHeldLevels}); the held cell shows its 40 % as before ({held}); a second, unlit flashlight in another cell shows nothing ({other}).");

            fades.Step(row.Count, 0, 0f);
            fades.Step(row.Count, 1, 1f);
            fades.Step(row.Count, 1, 2f);
            bool leaves = fades.Lit(0) == 0f && fades.BarLit(0) == 1f && fades.Shows(0)
                && bars.TickLevel(fades.BarLit(0), 0, 0) == bars.TickLevel(fades.BarLit(1), 1, 0);
            assert(leaves,
                $"VF-POCKET-REST: a lit pocketed flashlight's cell that was selected and is selected no more keeps its bar at the held weight while its own weight eases to rest ({leaves}).");
        }

        private static void PocketLitFlashlightGoesWithItsLight(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, 1, false);
            var fades = new VisorSlotFades();
            var bars = new VisorFrameHotbarBars();
            fades.Step(row.Count, row.Selected, 0f);
            VisorHotbarGauge flashlight = VisorHotbarGauge.OfCharge(0.8f);
            bool on = fades.SetPocketLit(0, true) && !fades.SetPocketLit(0, true);
            FeedCell(fades, bars, 0, flashlight, true);
            bool shows = bars.Shows(row, 0);

            bool off = fades.SetPocketLit(0, false);
            VisorHotbarGauge unlit = flashlight.Readout(fades.Shows(0));
            bool changed = bars.Set(0, unlit);
            bool gone = off && changed && !bars.Shows(row, 0) && fades.BarLit(0) == 0f && !fades.Shows(0) && unlit.Kind == VisorHotbarGaugeKind.None;

            // The same flashlight in the pocket with its light off never showed; the held flashlight shows as it always did.
            var rest = new VisorSlotFades();
            var plain = new VisorFrameHotbarBars();
            rest.Step(row.Count, row.Selected, 0f);
            FeedCell(rest, plain, 0, flashlight, false);
            FeedCell(rest, plain, 1, flashlight, false);
            bool plainRows = !plain.Shows(row, 0) && plain.Shows(row, 1) && plain.Number(1) == 80 && plain.Lit(1) == 8
                && rest.BarLit(0) == rest.Lit(0) && rest.BarLit(1) == rest.Lit(1) && rest.BarLit(1) == 1f;

            // The item leaving the pocket: its cell reads nothing, the pin gone with it.
            fades.SetPocketLit(0, true);
            FeedCell(fades, bars, 0, flashlight, true);
            FeedCell(fades, bars, 0, VisorHotbarGauge.None, false);
            bool left = !bars.Shows(row, 0) && !fades.Shows(0);
            assert(on && shows && gone && plainRows && left,
                $"VF-POCKET-OFF: the lit pocketed flashlight shows while pinned and the pin reports a change once ({on}, {shows}); with its light off or its item gone its cell shows nothing and its bar weight is its own ({gone}, {left}); an unpinned flashlight in a resting cell shows nothing and a held one shows its 80 % at its cell's weight, as without the pin ({plainRows}).");

            var low = new VisorFrameHotbarBars();
            var lowFades = new VisorSlotFades();
            lowFades.Step(row.Count, row.Selected, 0f);
            FeedCell(lowFades, low, 0, VisorHotbarGauge.OfCharge(0.1f), true);
            bool warns = low.ChargeLow(0) && low.NumberWarns(0) && low.TickWarns(0, 0) && low.Lit(0) == 1
                && low.TickLevel(lowFades.BarLit(0), 0, 0) == 1f && low.NumberLevel(lowFades.BarLit(0), 0) == 1f && lowFades.Lit(0) == 0f;
            assert(warns,
                $"VF-POCKET-LOW: a lit pocketed flashlight at 10 % lights one tick and reads 10 in the warning colour at full level, as a held low charge does, over a resting cell ({warns}).");
        }

        private static void PocketLitFlashlightCost(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, 1, false);
            var fades = new VisorSlotFades();
            var bars = new VisorFrameHotbarBars();
            VisorHotbarGauge flashlight = VisorHotbarGauge.OfCharge(0.8f);
            VisorHotbarGauge battery = VisorHotbarGauge.OfCharge(0.4f);
            float sink = 0f;
            for (int i = 0; i < 100; i++)
                sink += PocketPaint(row, fades, bars, flashlight, battery);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                sink += PocketPaint(row, fades, bars, flashlight, battery);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0 && sink != 0f,
                $"VF-POCKET-COST: after warm-up 1000 paints of a lit pocketed flashlight beside a held battery item, set and read at their levels, allocate nothing ({allocated} bytes).");
        }

        private static float PocketPaint(VisorFrameHotbarModel row, VisorSlotFades fades, VisorFrameHotbarBars bars, VisorHotbarGauge flashlight,
            VisorHotbarGauge battery)
        {
            fades.Step(row.Count, row.Selected, 0f);
            FeedCell(fades, bars, 0, flashlight, true);
            FeedCell(fades, bars, 1, battery, false);
            return bars.TickLevel(fades.BarLit(0), 0, 0) + bars.NumberLevel(fades.BarLit(0), 0) + bars.Lit(0) + bars.Lit(1);
        }

        // One slot fed as the frame hotbar feeds it: its pin, then only what it shows (VisorSlotFades.Shows, VisorHotbarGauge.Readout).
        private static void FeedCell(VisorSlotFades fades, VisorFrameHotbarBars bars, int slot, VisorHotbarGauge gauge, bool pocketLit)
        {
            fades.SetPocketLit(slot, pocketLit);
            VisorHotbarGauge shown = gauge.Readout(fades.Shows(slot));
            bars.Set(slot, shown);
            bars.SetSpare(slot, shown.Spare);
        }

        // One paint: each slot fed only what it shows (VisorHotbarGauge.Readout), as the frame hotbar does.
        private static float Paint(VisorFrameHotbarModel row, VisorSlotFades fades, VisorFrameHotbarBars bars, VisorFrameHotbarBars utility,
            VisorKeyPicture key, VisorFrameThrowableModel model, string label, VisorHotbarGauge pull, VisorHotbarGauge rifle, VisorHotbarGauge low)
        {
            fades.Step(row.Count, row.Selected, 0f);
            VisorHotbarGauge prompt = pull.Readout(fades.Shows(0));
            bars.Set(0, prompt);
            bars.SetSpare(0, prompt.Spare);
            key.SetLabel(label, false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bars.SetPromptWidths(0, Word, key.Width, key.MinWidth, 3f * Digit);
            VisorHotbarGauge held = rifle.Readout(fades.Shows(1));
            bars.Set(1, held);
            bars.SetSpare(1, held.Spare);
            bars.SetNumberWidth(1, 2f * Digit);
            VisorHotbarGauge resting = low.Readout(fades.Shows(2));
            bars.Set(2, resting);
            bars.SetSpare(2, resting.Spare);
            utility.Set(0, low.Readout(true));
            utility.SetNumberWidth(0, Digit);
            model.Set(true, 3, false);
            bars.Place(row, 0, out VisorHotbarBarPlace place);
            float keyWidth = place.Fit == VisorPullFit.Cut ? place.InkRight - place.OriginX : key.Width;
            key.Lay(place.OriginX, keyWidth, place.OriginX, place.OriginY, place.Shear, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            bars.PlaceSpare(row, 1, out float right, out _, out _);
            utility.PlaceOverUtility(row, 0, InkLeft, InkTop, InkRight, out VisorHotbarBarPlace mark);
            VisorFrameThrowableModel.Place(row, InkLeft, InkTop, InkRight, InkBottom, out VisorThrowablePlace throwable);
            return place.Left + right + throwable.TextX + bars.HandsShift(row) + mark.MarkX;
        }

        // Slot `slot` carrying the gauge, every slot before it none.
        private static VisorHotbarGauge[] At(int slot, VisorHotbarGauge gauge)
        {
            VisorHotbarGauge[] gauges = VisorHotbarBarRows.Every(slot + 1, VisorHotbarGauge.None);
            gauges[slot] = gauge;
            return gauges;
        }
    }
}
