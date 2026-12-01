using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The vitals' oxygen row (<c>VisorFrameOxygenRow</c>) over its own bars, engine-free: its place left of the utility
    /// slot (<see cref="VisorFrameHotbarBars.PlaceBesideUtility"/>), its ticks, number and levels, its low cue under
    /// <see cref="VisorFrameLayout.OxygenLow"/>, a place that reads the hotbar's layout alone, its clearances from the
    /// utility slot, the utility slot's bar and mark, the chin, the hotbar's left tail and the chat at every count, and the
    /// box its light and ink take. Lengths are frame px with y down.
    /// </summary>
    internal static class VisorOxygenRowRows
    {
        private const float ChatClear = 8f; // the least the row keeps from the chat's ink
        private const float UnderlineRows = -7f / VisorChatModel.RowPitch; // the typing underline, 7 design px below the bottom slot
        private const float UnderlineBelow = 4f; // a bound on the underline's stroke and dark edge below its line
        private const float Step = 0.5f; // the x step the clearances are sampled at

        // A bound on the chat's text ink below its baseline: descenders of 0.35 cap and the dark edge.
        private static readonly float TextBelow = 0.35f * VisorChatModel.TextCap + VisorFrameEdge.TextWidth(VisorChatModel.TextCap);

        // The chat's furthest right ink at home: the longest typed row's underline end (log rows, typed text and caret end left of it).
        private const float ChatRight = VisorChatModel.TextStart + VisorChatModel.RowLimit + VisorChatModel.UnderlineReach;

        private static readonly float Label = VisorFrameHotbarBars.OxygenLabelWidth;
        private static readonly float Half = VisorVitalsTexts.TriangleInkHalfWidth;
        private static readonly float TextEdge = VisorFrameEdge.TextWidth(VisorFrameHotbarBars.NumberCap);

        internal static void Run(Action<bool, string> assert)
        {
            RowSitsLeftOfTheUtilitySlot(assert);
            LowOxygenWarnsAndMarksTheRow(assert);
            PlaceFollowsTheHotbarLayoutAlone(assert);
            RowKeepsClearOfItsNeighbours(assert);
            BoxHoldsEveryInk(assert);
        }

        private static void RowSitsLeftOfTheUtilitySlot(Action<bool, string> assert)
        {
            // Oxygen's fill reads as a charge: 100, 80, 25 and 0 % light 10, 8, 2 and 0 ticks.
            VisorFrameHotbarBars bars = Bars();
            bool reads = true;
            string got = string.Empty;
            foreach ((float fill, int percent, int lit) in new[] { (1f, 100, 10), (0.8f, 80, 8), (0.25f, 25, 2), (0f, 0, 0) })
            {
                bars.Set(0, VisorHotbarGauge.OfCharge(fill));
                reads &= bars.Number(0) == percent && bars.Lit(0) == lit && VisorFrameHotbarBars.Percent(fill) == percent
                    && VisorFrameHotbarBars.LitTicks(percent) == lit;
                got += $" {percent}: {bars.Number(0)}, {bars.Lit(0)} lit;";
            }

            // Its own levels at lit weight 1: lit ticks, unlit ticks and the number; 0 at rest.
            bars.Set(0, VisorHotbarGauge.OfCharge(0.8f));
            bool levels = Near(bars.TickLevel(1f, 0, 7), VisorFrameLayout.OxygenLitLevel)
                && Near(bars.TickLevel(1f, 0, 8), VisorFrameLayout.OxygenUnlitLevel)
                && Near(bars.NumberLevel(1f, 0), VisorFrameLayout.OxygenNumberLevel)
                && bars.TickLevel(0f, 0, 0) == 0f && bars.NumberLevel(0f, 0) == 0f;

            // At 4 slots with "100": the reach with the widest number RowClear left of the slot's ink, the ticks at full fit
            // with the number and the label NumberGap either side, every part on the slot's bottom line raised RowRaise.
            bars.Set(0, VisorHotbarGauge.OfCharge(1f));
            bars.SetNumberWidth(0, VisorHotbarBarRows.ThreeDigits);
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, -1, false);
            row.UtilityAnchor(out float x, out float y, out float shear);
            bool placed = bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace p);
            float inkLeft = x + row.Scale * VisorHotbarBarRows.UtilityInkLeft;
            float tickLeft = p.OriginX - VisorFrameHotbarBars.TickWidth / 2f;
            float lineY = y - VisorFrameHotbarBars.RowRaise;
            placed &= Near(inkLeft - VisorFrameHotbarBars.RowClear, p.NumberX + VisorFrameHotbarBars.ThreeDigits)
                && inkLeft - p.Right >= VisorFrameHotbarBars.RowClear
                && Near(p.InkRight - tickLeft, VisorFrameHotbarBars.InkSpan(true, 1f))
                && Near(p.NumberX - p.InkRight, VisorFrameHotbarBars.NumberGap)
                && Near(tickLeft - (p.Left + Label), VisorFrameHotbarBars.NumberGap)
                && shear == VisorFrameHotbarModel.UtilityLean && p.Shear == shear
                && Near(p.OriginY, lineY + shear * (p.OriginX - x))
                && Near(p.Baseline, lineY + shear * ((p.NumberX + p.Right) / 2f - x))
                && Near(VisorFrameHotbarBars.LabelBaseline(p, Label), lineY + shear * (p.Left + Label / 2f - x))
                && !p.Marked;
            bool label = VisorFrameLayout.OxygenLabel == "O2"
                && Near(Label, 2f * ImmersiveStyle.DefaultAdvancePerCap * VisorFrameHotbarBars.NumberCap);

            string at4 = Describe(row, 0.8f) + Describe(row, 0.2f);
            Console.WriteLine($"VF-O2-PLACE at 4 slots (frame px): utility anchor {x:0.0}, {y:0.0}, fit {row.Scale:0.000}, slot ink left {inkLeft:0.0};{at4}");
            assert(reads && levels && placed && label,
                $"VF-O2-PLACE: Oxygen's fill reads as a charge (got{got}); at lit weight 1 its lit ticks draw at {VisorFrameLayout.OxygenLitLevel}, its unlit ones at {VisorFrameLayout.OxygenUnlitLevel} and its number at {VisorFrameLayout.OxygenNumberLevel}, 0 at rest ({levels}); at 4 slots the label \"{VisorFrameLayout.OxygenLabel}\", the ten ticks at full fit and the number stand on the utility slot's bottom line raised {VisorFrameHotbarBars.RowRaise} px at its lean, the label and the number {VisorFrameHotbarBars.NumberGap:0.00} px from the ticks and the reach with the widest number {VisorFrameHotbarBars.RowClear} px left of the slot's ink ({placed}, label {label}).{at4}");
        }

        private static void LowOxygenWarnsAndMarksTheRow(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, -1, false);
            VisorFrameHotbarBars bars = Bars();
            bars.SetMarkDrawn(true);
            bars.SetNumberWidth(0, VisorHotbarBarRows.TwoDigits);

            // 24 %: its two lit ticks and its number at the warning's 1.0, the unlit ticks at their level, and the small
            // warning triangle on the line before the label, its ink's right edge NumberGap left of the label.
            bars.Set(0, VisorHotbarGauge.OfCharge(0.24f));
            bool placed = bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace low);
            bool warns = placed && bars.ChargeLow(0) && bars.NumberWarns(0) && bars.Lit(0) == 2 && VisorHotbarBarRows.TicksWarn(bars, 0, 2)
                && bars.TickLevel(1f, 0, 1) == 1f && Near(bars.TickLevel(1f, 0, 2), VisorFrameLayout.OxygenUnlitLevel)
                && bars.NumberLevel(1f, 0) == 1f;
            bool marked = low.Marked && Near(low.MarkX + Half, low.Left - VisorFrameHotbarBars.NumberGap)
                && Near(low.MarkY, low.OriginY + low.Shear * (low.MarkX - low.OriginX));

            // 25 %: no cue, its own levels, and the row's place as at 24.
            bars.Set(0, VisorHotbarGauge.OfCharge(0.25f));
            bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace at25);
            bool quiet = !bars.ChargeLow(0) && !bars.NumberWarns(0) && !at25.Marked && VisorHotbarBarRows.TicksWarn(bars, 0, 0)
                && Near(bars.TickLevel(1f, 0, 1), VisorFrameLayout.OxygenLitLevel)
                && Near(bars.NumberLevel(1f, 0), VisorFrameLayout.OxygenNumberLevel);
            bool still = VisorHotbarBarRows.Same(low, at25);

            // 0 %: the warning number and the mark, no tick lit.
            bars.Set(0, VisorHotbarGauge.OfCharge(0f));
            bars.SetNumberWidth(0, VisorHotbarBarRows.OneDigit);
            bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace zero);
            bool empty = bars.ChargeLow(0) && bars.NumberWarns(0) && bars.Lit(0) == 0 && zero.Marked && bars.NumberLevel(1f, 0) == 1f
                && Near(zero.MarkX + Half, zero.Left - VisorFrameHotbarBars.NumberGap) && zero.Left == low.Left;

            // Without the triangle part the colours still warn and nothing is marked.
            bars.SetMarkDrawn(false);
            bars.Set(0, VisorHotbarGauge.OfCharge(0.24f));
            bars.SetNumberWidth(0, VisorHotbarBarRows.TwoDigits);
            bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace bare);
            bool unmarked = !bare.Marked && bars.ChargeLow(0) && VisorHotbarBarRows.TicksWarn(bars, 0, 2) && bars.NumberLevel(1f, 0) == 1f
                && VisorHotbarBarRows.Same(bare, low);

            // At 8 slots, where the row is lifted clear of the chin, the mark, the mark part and the reading move nothing.
            VisorFrameHotbarModel eight = VisorHotbarBarRows.Row(8, -1, false);
            bars.PlaceBesideUtility(eight, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace bare8);
            bars.SetMarkDrawn(true);
            bars.PlaceBesideUtility(eight, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace low8);
            bars.Set(0, VisorHotbarGauge.OfCharge(0.25f));
            bars.PlaceBesideUtility(eight, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace quiet8);
            bool lifted = low8.Marked && !quiet8.Marked && !bare8.Marked && VisorHotbarBarRows.Same(low8, quiet8)
                && VisorHotbarBarRows.Same(low8, bare8);

            // At 4 and 8 slots, one, two and three digits (5 and 24 marked, 100): the label, the ticks, the number's left edge
            // and the mark stand at the same place; only the number's baseline follows its own middle.
            bool digits = true;
            foreach (VisorFrameHotbarModel at in new[] { row, eight })
            {
                Reading(0.05f, VisorHotbarBarRows.OneDigit, true).PlaceBesideUtility(at, 0, VisorHotbarBarRows.UtilityInkLeft, Label,
                    out VisorHotbarBarPlace one);
                Reading(0.24f, VisorHotbarBarRows.TwoDigits, true).PlaceBesideUtility(at, 0, VisorHotbarBarRows.UtilityInkLeft, Label,
                    out VisorHotbarBarPlace two);
                Reading(1f, VisorHotbarBarRows.ThreeDigits, true).PlaceBesideUtility(at, 0, VisorHotbarBarRows.UtilityInkLeft, Label,
                    out VisorHotbarBarPlace three);
                digits &= one.Marked && two.Marked && !three.Marked && one.MarkX == two.MarkX && one.MarkY == two.MarkY;
                foreach (VisorHotbarBarPlace p in new[] { two, three })
                {
                    digits &= p.Left == one.Left && p.OriginX == one.OriginX && p.OriginY == one.OriginY && p.Shear == one.Shear
                        && p.InkRight == one.InkRight && p.NumberX == one.NumberX
                        && VisorFrameHotbarBars.LabelBaseline(p, Label) == VisorFrameHotbarBars.LabelBaseline(one, Label);
                }
            }

            assert(warns && marked && quiet && still && empty && unmarked && lifted && digits,
                $"VF-O2-LOW: oxygen under {VisorFrameLayout.OxygenLow} % is low: at 24 its lit ticks and its number draw in the warning colour at 1.0 ({warns}) and the small warning triangle stands on the row's line before the label, its ink's right edge NumberGap left of it ({marked}); at 25 no cue and the row's own levels ({quiet}), its place as at 24 ({still}); 0 warns and is marked with no tick lit ({empty}); without the triangle part the colours still warn and nothing is marked ({unmarked}); at 8 slots, lifted clear of the chin, the place is the same marked, unmarked and without the triangle part ({lifted}); at 4 and 8 slots one, two and three digits leave the label, the ticks, the number's left edge and the mark where they are ({digits}).");
        }

        private static void PlaceFollowsTheHotbarLayoutAlone(Action<bool, string> assert)
        {
            VisorFrameHotbarBars bars = Bars();
            bars.SetNumberWidth(0, VisorHotbarBarRows.TwoDigits);
            bars.Set(0, VisorHotbarGauge.OfCharge(0.8f));
            bool resting = bars.PlaceBesideUtility(VisorHotbarBarRows.Row(4, -1, false), 0, VisorHotbarBarRows.UtilityInkLeft, Label,
                out VisorHotbarBarPlace rest);

            // The selection and HANDS FULL leave it where it is.
            bool same = resting;
            foreach ((int selected, bool handsFull) in new[] { (0, false), (3, false), (2, true), (-1, true) })
            {
                same &= bars.PlaceBesideUtility(VisorHotbarBarRows.Row(4, selected, handsFull), 0, VisorHotbarBarRows.UtilityInkLeft,
                    Label, out VisorHotbarBarPlace held) && VisorHotbarBarRows.Same(rest, held);
            }

            // Another count moves it with the slot.
            VisorFrameHotbarModel eight = VisorHotbarBarRows.Row(8, -1, false);
            eight.UtilityAnchor(out float x8, out _, out _);
            bool moves = bars.PlaceBesideUtility(eight, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace at8)
                && !VisorHotbarBarRows.Same(rest, at8)
                && Near(x8 + eight.Scale * VisorHotbarBarRows.UtilityInkLeft - VisorFrameHotbarBars.RowClear,
                    at8.NumberX + VisorFrameHotbarBars.ThreeDigits);

            // No cells, no reading or a gauge that is not a charge: no place.
            bool none = !bars.PlaceBesideUtility(new VisorFrameHotbarModel(), 0, VisorHotbarBarRows.UtilityInkLeft, Label, out _)
                && !bars.PlaceBesideUtility(VisorHotbarBarRows.Row(0, -1, false), 0, VisorHotbarBarRows.UtilityInkLeft, Label, out _);
            bars.Set(0, VisorHotbarGauge.None);
            none &= !bars.PlaceBesideUtility(VisorHotbarBarRows.Row(4, -1, false), 0, VisorHotbarBarRows.UtilityInkLeft, Label, out _);
            bars.Set(0, VisorHotbarGauge.OfAmmo(3, 30));
            none &= !bars.PlaceBesideUtility(VisorHotbarBarRows.Row(4, -1, false), 0, VisorHotbarBarRows.UtilityInkLeft, Label, out _);
            assert(same && moves && none,
                $"VF-O2-LAYOUT: the row's place reads the hotbar's layout alone: the selection and HANDS FULL leave it where it is ({same}), another count moves it with the utility slot ({moves}), and a row without cells, no reading or a gauge that is not a charge places none ({none}).");
        }

        // The row's lift above the slot's raised line and its least gap to the utility slot's bar or its mark at 1 to 8
        // slots, frame px, as measured: the slot's line runs too low for the chin from 6 slots.
        private static readonly float[] PinnedLift = { 0f, 0f, 0f, 0f, 0f, 1.7f, 9.9f, 10.3f };
        private static readonly float[] PinnedUtility = { 17.5f, 17.5f, 17.5f, 17.5f, 17.5f, 15.8f, 7.6f, 1.6f };
        private const float PinTolerance = 0.15f;

        // At every count, with "100", a marked low of two digits and a low of one digit marked and without the mark part, the
        // row keeps RowClear from the utility slot's ink, stays below the utility slot's bar ("100" and a marked low) and its
        // mark, at least RowChinFloor above the chin, left of the hotbar's left tail and at least ChatClear below the chat's
        // lowest ink at home (its longest rows and the typing underline); its lift and its gap to the utility slot's bar are
        // the pinned ones, and every reading stands at the same place.
        private static void RowKeepsClearOfItsNeighbours(Action<bool, string> assert)
        {
            // "100", a marked 24, a marked 5 and a 5 without the mark part.
            VisorFrameHotbarBars[] readings =
            {
                Reading(1f, VisorHotbarBarRows.ThreeDigits, true), Reading(0.24f, VisorHotbarBarRows.TwoDigits, true),
                Reading(0.05f, VisorHotbarBarRows.OneDigit, true), Reading(0.05f, VisorHotbarBarRows.OneDigit, false),
            };
            VisorFrameHotbarBars utilityFull = new VisorFrameHotbarBars();
            utilityFull.Set(0, VisorHotbarGauge.OfCharge(1f));
            utilityFull.SetNumberWidth(0, VisorHotbarBarRows.ThreeDigits);
            VisorFrameHotbarBars utilityLow = new VisorFrameHotbarBars();
            utilityLow.SetMarkDrawn(true);
            utilityLow.Set(0, VisorHotbarGauge.OfCharge(0.19f));
            utilityLow.SetNumberWidth(0, VisorHotbarBarRows.TwoDigits);

            bool placed = true;
            float worstSlot = float.MaxValue, worstUtility = float.MaxValue, worstChin = float.MaxValue;
            float worstTail = float.MaxValue, worstChat = float.MaxValue;
            bool pinned = true;
            string clearances = string.Empty;
            var places = new VisorHotbarBarPlace[readings.Length];
            for (int count = 1; count <= VisorFrameHotbarModel.MaxSlots; count++)
            {
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(count, -1, false);
                row.UtilityAnchor(out float x, out float y, out float shear);
                placed &= utilityFull.PlaceOverUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, VisorHotbarBarRows.UtilityInkTop,
                    VisorHotbarBarRows.UtilityInkRight, out VisorHotbarBarPlace barFull);
                placed &= utilityLow.PlaceOverUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, VisorHotbarBarRows.UtilityInkTop,
                    VisorHotbarBarRows.UtilityInkRight, out VisorHotbarBarPlace barLow);
                placed &= barLow.Marked;

                float utility = float.MaxValue, chin = float.MaxValue, chat = float.MaxValue;
                string chins = string.Empty;
                for (int i = 0; i < readings.Length; i++)
                {
                    placed &= readings[i].PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out places[i]);
                    VisorHotbarBarPlace p = places[i];
                    placed &= p.Marked == (i == 1 || i == 2);
                    pinned &= p.Left == places[0].Left && p.OriginX == places[0].OriginX && p.OriginY == places[0].OriginY
                        && p.Shear == places[0].Shear && p.NumberX == places[0].NumberX;
                    utility = Math.Min(utility, Math.Min(Gap(p, at => utilityFull.LowestInk(0, barFull, at, at)),
                        Gap(p, at => utilityLow.LowestInk(0, barLow, at, at))));
                    float readingChin = Chin(p);
                    chin = Math.Min(chin, readingChin);
                    chat = Math.Min(chat, Gap(p, ChatLowest));
                    chins += $"{(i > 0 ? "/" : string.Empty)}{readingChin:0.0}";
                }

                VisorFrameHotbarBars.RowBox(places[0], Label, out _, out _, out float right, out _);
                float slot = x + row.Scale * VisorHotbarBarRows.UtilityInkLeft - right;
                VisorFrameLayout.TailPoint(row.LeftCap, 1f, out float tailX, out _, out _);
                float tail = tailX - right;
                float lift = y - VisorFrameHotbarBars.RowRaise + shear * (places[0].OriginX - x) - places[0].OriginY;
                pinned &= Math.Abs(lift - PinnedLift[count - 1]) <= PinTolerance && Math.Abs(utility - PinnedUtility[count - 1]) <= PinTolerance;
                worstSlot = Math.Min(worstSlot, slot);
                worstUtility = Math.Min(worstUtility, utility);
                worstChin = Math.Min(worstChin, chin);
                worstTail = Math.Min(worstTail, tail);
                worstChat = Math.Min(worstChat, chat);
                clearances += $" {count} slots: lift {lift:0.0}, slot ink {slot:0.0} right, utility bar and mark {utility:0.0} above, chin {chins} below, left tail {tail:0.0} right, chat {(chat == float.MaxValue ? "none" : chat.ToString("0.0"))} above;";
            }

            Console.WriteLine($"VF-O2-CLEAR clearances (frame px; chin for 100/24 marked/5 marked/5 unmarked):{clearances}");
            assert(placed && pinned && worstSlot >= VisorFrameHotbarBars.RowClear && worstUtility > 0f
                && worstChin >= VisorFrameHotbarBars.RowChinFloor - 0.01f && worstTail > 0f && worstChat >= ChatClear,
                $"VF-O2-CLEAR: at 1 to {VisorFrameHotbarModel.MaxSlots} slots the row, reading \"100\", a marked 24 and a 5 marked and without the mark part, keeps at least {VisorFrameHotbarBars.RowClear} px from the utility slot's ink ({worstSlot:0.0}), stays below the utility slot's bar and its mark ({worstUtility:0.0}), at least {VisorFrameHotbarBars.RowChinFloor} px above the chin at every reading ({worstChin:0.0}), left of the hotbar's left tail ({worstTail:0.0}) and at least {ChatClear} px below the chat's lowest ink at home ({worstChat:0.0}), its lift and its gap to the utility slot's bar within {PinTolerance} px of [{string.Join(", ", PinnedLift)}] and [{string.Join(", ", PinnedUtility)}], every reading at the same place (placed {placed}, pinned {pinned}).{clearances}");
        }

        // The box its light covers and its ink reports holds every ink it draws: Grow's left, top and right, the label's cap
        // top, and as its bottom the lowest of the label's and the number's baselines, the ticks' feet and the mark's foot.
        private static void BoxHoldsEveryInk(Action<bool, string> assert)
        {
            VisorFrameHotbarModel row = VisorHotbarBarRows.Row(4, -1, false);
            VisorFrameHotbarBars bars = Bars();
            bars.SetMarkDrawn(true);
            bool holds = true;
            string got = string.Empty;
            foreach ((float fill, float width) in new[] { (1f, VisorHotbarBarRows.ThreeDigits), (0.24f, VisorHotbarBarRows.TwoDigits) })
            {
                bars.Set(0, VisorHotbarGauge.OfCharge(fill));
                bars.SetNumberWidth(0, width);
                holds &= bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace p);
                VisorFrameHotbarBars.RowBox(p, Label, out float left, out float top, out float right, out float bottom);
                float growLeft = float.MaxValue, growTop = float.MaxValue, growRight = float.MinValue;
                VisorFrameHotbarBars.Grow(p, ref growLeft, ref growTop, ref growRight);
                float label = VisorFrameHotbarBars.LabelBaseline(p, Label);
                float tickLeft = p.OriginX - VisorFrameHotbarBars.TickWidth / 2f;
                float lowest = Math.Max(Math.Max(label, p.Baseline) + TextEdge,
                    p.OriginY + ImmersiveStyle.EdgePx + p.Shear * (tickLeft - p.OriginX));
                if (p.Marked)
                    lowest = Math.Max(lowest, p.MarkY + ImmersiveStyle.EdgePx - p.Shear * Half);
                holds &= left == growLeft && right == growRight && Near(top, Math.Min(growTop, label - VisorFrameHotbarBars.NumberCap))
                    && left <= p.Left && top <= p.Top && Near(bottom, lowest)
                    && (!p.Marked || (Near(left, p.MarkX - Half) && top <= p.MarkY - VisorFrameHotbarBars.MarkHeight))
                    && p.Marked == (fill < 0.25f);
                got += $" {bars.Number(0)}: {left:0.0}..{right:0.0} x {top:0.0}..{bottom:0.0};";
            }

            assert(holds,
                $"VF-O2-BOX: the row's box holds the label, the ticks, the number and the mark while marked: Grow's left, top and right with the label's cap top, and the lowest of the label's and the number's baselines, the ticks' feet and the mark's foot, dark edges in (got{got}).");
        }

        private static VisorFrameHotbarBars Bars() => new VisorFrameHotbarBars(VisorFrameLayout.OxygenLitLevel,
            VisorFrameLayout.OxygenUnlitLevel, VisorFrameLayout.OxygenNumberLevel, VisorFrameLayout.OxygenLow);

        // The row's bars reading `fill` with its number `width` wide, the triangle part present while `markDrawn`.
        private static VisorFrameHotbarBars Reading(float fill, float width, bool markDrawn)
        {
            VisorFrameHotbarBars bars = Bars();
            bars.SetMarkDrawn(markDrawn);
            bars.Set(0, VisorHotbarGauge.OfCharge(fill));
            bars.SetNumberWidth(0, width);
            return bars;
        }

        // The row at 4 slots reading `fill` with a two-digit number, the triangle part present.
        private static string Describe(VisorFrameHotbarModel row, float fill)
        {
            VisorFrameHotbarBars bars = Bars();
            bars.SetMarkDrawn(true);
            bars.SetNumberWidth(0, VisorHotbarBarRows.TwoDigits);
            bars.Set(0, VisorHotbarGauge.OfCharge(fill));
            bars.PlaceBesideUtility(row, 0, VisorHotbarBarRows.UtilityInkLeft, Label, out VisorHotbarBarPlace p);
            VisorFrameHotbarBars.RowBox(p, Label, out float left, out float top, out float right, out float bottom);
            string mark = p.Marked ? $"mark at {p.MarkX:0.0}, {p.MarkY:0.0}" : "no mark";
            return $" {bars.Number(0)}: label {p.Left:0.0} on {VisorFrameHotbarBars.LabelBaseline(p, Label):0.0}, ticks {p.OriginX - VisorFrameHotbarBars.TickWidth / 2f:0.0}..{p.InkRight:0.0} from {p.OriginY:0.0}, number {p.NumberX:0.0}..{p.Right:0.0} on {p.Baseline:0.0}, {mark}, box {left:0.0}..{right:0.0} x {top:0.0}..{bottom:0.0};";
        }

        // The row's highest ink at x, dark edges in: the label's and the number's cap tops, the ticks' tops on the leaning
        // line and the mark's apex height across its ink; float.MaxValue with none there.
        private static float TopInk(VisorHotbarBarPlace p, float x)
        {
            float top = float.MaxValue;
            if (x >= p.Left && x <= p.Left + Label)
                top = Math.Min(top, VisorFrameHotbarBars.LabelBaseline(p, Label) - VisorFrameHotbarBars.NumberCap - TextEdge);
            if (x >= p.OriginX - VisorFrameHotbarBars.TickWidth / 2f && x <= p.InkRight)
                top = Math.Min(top, p.OriginY + p.Shear * (x - p.OriginX) - VisorFrameHotbarBars.TickHeight - ImmersiveStyle.EdgePx);
            if (x >= p.NumberX && x <= p.Right)
                top = Math.Min(top, p.Baseline - VisorFrameHotbarBars.NumberCap - TextEdge);
            if (p.Marked && Math.Abs(x - p.MarkX) <= Half)
                top = Math.Min(top, p.MarkY - VisorFrameHotbarBars.MarkHeight - ImmersiveStyle.EdgePx);
            return top;
        }

        // The least vertical gap from `lowest`'s ink above (float.MinValue where it has none) to the row's top ink, sampled
        // every Step across the row's box; float.MaxValue where they share no x.
        private static float Gap(VisorHotbarBarPlace p, Func<float, float> lowest)
        {
            VisorFrameHotbarBars.RowBox(p, Label, out float left, out _, out float right, out _);
            float gap = float.MaxValue;
            for (float x = left; ; x = Math.Min(x + Step, right))
            {
                float top = TopInk(p, x), low = lowest(x);
                if (top != float.MaxValue && low != float.MinValue)
                    gap = Math.Min(gap, top - low);
                if (x >= right)
                    return gap;
            }
        }

        // The row's lowest ink at x, dark edges in: the label's and the number's baselines, the ticks' feet on the leaning line
        // and the mark's foot on it; float.MinValue with none there.
        private static float BottomInk(VisorHotbarBarPlace p, float x)
        {
            float bottom = float.MinValue;
            if (x >= p.Left && x <= p.Left + Label)
                bottom = Math.Max(bottom, VisorFrameHotbarBars.LabelBaseline(p, Label) + TextEdge);
            if (x >= p.OriginX - VisorFrameHotbarBars.TickWidth / 2f && x <= p.InkRight)
                bottom = Math.Max(bottom, p.OriginY + p.Shear * (x - p.OriginX) + ImmersiveStyle.EdgePx);
            if (x >= p.NumberX && x <= p.Right)
                bottom = Math.Max(bottom, p.Baseline + TextEdge);
            if (p.Marked && Math.Abs(x - p.MarkX) <= Half)
                bottom = Math.Max(bottom, p.MarkY + p.Shear * (x - p.MarkX) + ImmersiveStyle.EdgePx);
            return bottom;
        }

        // The least vertical gap from the row's lowest ink to the chin under it, sampled every Step across the row's box.
        private static float Chin(VisorHotbarBarPlace p)
        {
            VisorFrameHotbarBars.RowBox(p, Label, out float left, out _, out float right, out _);
            float gap = float.MaxValue;
            for (float x = left; ; x = Math.Min(x + Step, right))
            {
                float bottom = BottomInk(p, x);
                if (bottom != float.MinValue)
                    gap = Math.Min(gap, VisorFrameRim.ChinY(x) - bottom);
                if (x >= right)
                    return gap;
            }
        }

        // The chat's lowest ink at x at home: the bottom slot's text and the typing underline under it.
        private static float ChatLowest(float x) => x > ChatRight ? float.MinValue
            : Math.Max(VisorChatModel.BaselineY(0f, x) + TextBelow, VisorChatModel.BaselineY(UnderlineRows, x) + UnderlineBelow);

        private static bool Near(float a, float b) => Math.Abs(a - b) <= 1e-3f;
    }
}
