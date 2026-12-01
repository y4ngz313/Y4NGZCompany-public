using System;
using System.Globalization;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame hotbar's slot fade (<see cref="VisorSlotFade"/>, <see cref="VisorSlotFades"/>), engine-free: the weights
    /// and every level mapped from them stay in range, a step eases out over <see cref="VisorSlotFade.Duration"/>, a
    /// reversal continues from where it is, a fast scroll settles, the frame rate does not change the curve, and when a
    /// step shows the target at once.
    /// </summary>
    internal static class VisorSlotFadeRows
    {
        private const int Slots = VisorFrameHotbarModel.MaxSlots;
        private const float Duration = VisorSlotFade.Duration;

        internal static void Run(Action<bool, string> assert)
        {
            WeightsAndLevelsStayInRange(assert);
            StepEasesOut(assert);
            ReversalContinuesFromTheWeight(assert);
            FastScrollSettles(assert);
            FrameRateKeepsTheCurve(assert);
            SnapShowsTheTarget(assert);
        }

        internal static bool Near(float a, float b) => Math.Abs(a - b) <= 1e-6f;

        private static void WeightsAndLevelsStayInRange(Action<bool, string> assert)
        {
            // Every slot carries a charge of 0.5: ticks 0 to 4 lit, 5 to 9 unlit.
            var bars = new VisorFrameHotbarBars();
            for (int i = 0; i < Slots; i++)
                bars.Set(i, VisorHotbarGauge.OfCharge(0.5f));

            bool holds = true;
            var fades = new VisorSlotFades();
            int moving = 0;
            string first = string.Empty;
            for (int frame = 0; frame < 120; frame++)
            {
                fades.Step(Slots, Scripted(frame), 10f + frame / 60f);
                for (int i = 0; i < Slots; i++)
                {
                    float w = fades.Lit(i);
                    if (w > 0f && w < 1f)
                        moving++;
                    bool inRange = w >= 0f && w <= 1f
                        && Within(VisorSlotFade.CellLevel(w), VisorFrameLayout.CellLevel, VisorFrameLayout.SelectedLevel)
                        && Within(VisorSlotFade.LineWidth(w), VisorFrameLayout.LineWidth, VisorFrameLayout.SelectedLine)
                        && VisorSlotFade.FillAlpha(w) <= VisorFrameLayout.FrameFillAlpha
                        && Within(VisorSlotFade.IconLevel(w), VisorFrameLayout.IconLevel, VisorFrameLayout.SelectedIconLevel)
                        && Within(bars.TickLevel(w, i, 0), 0f, VisorFrameLayout.SelectedLevel)
                        && Within(bars.TickLevel(w, i, 9), 0f, VisorFrameLayout.SelectedBarUnlitLevel)
                        && Within(bars.NumberLevel(w, i), 0f, VisorFrameLayout.SelectedBarNumberLevel);
                    if (!inRange && first.Length == 0)
                        first = $", first out at frame {frame} slot {i} weight {w.ToString("R", CultureInfo.InvariantCulture)}";
                    holds &= inRange;
                }
            }

            holds &= moving > 0;
            assert(holds,
                $"VF-FADE-RANGE: across a scripted run at 60 fps (single steps, a selection moving mid-fade, a reversal, a fast scroll across the row and back, none selected and back) every weight stays within 0..1 and every level drawn from it within its resting..selected range: cell level, line width, dark fill, icon level, and from nothing to held a lit and an unlit tick and the number; the run does fade (got {moving} slot-frames between 0 and 1{first}).");
        }

        // The scripted run's selection at 60 fps: a step, a move mid-fade, a reversal, a scroll across and back, none and back.
        private static int Scripted(int frame)
        {
            if (frame < 20)
                return 0;
            if (frame < 30)
                return 3;
            if (frame < 32)
                return 4;
            if (frame < 50)
                return 3;
            if (frame < 58)
                return frame - 50; // 0 to 7, one a frame
            if (frame < 65)
                return 64 - frame; // 6 back to 0
            if (frame < 80)
                return -1;
            if (frame < 82)
                return 5;
            if (frame < 84)
                return -1;
            return 2;
        }

        private static void StepEasesOut(Action<bool, string> assert)
        {
            const int Samples = 1000;
            var fade = new VisorSlotFade();
            fade.Set(true, 0f);
            bool monotone = true;
            float previous = fade.Weight(0f);
            for (int k = 1; k <= Samples; k++)
            {
                float w = fade.Weight(Duration * k / Samples);
                monotone &= w >= previous;
                previous = w;
            }

            float before = fade.Weight(-1f);
            float start = fade.Weight(0f);
            float half = fade.Weight(Duration / 2f);
            float end = fade.Weight(Duration);
            float after = fade.Weight(2f * Duration);
            bool holds = monotone && before == 0f && start == 0f && half > 0.5f && end == 1f && after == 1f;

            assert(holds,
                $"VF-FADE-EASE: a step from 0 to 1 rises monotonically and eases out, past half at half the duration (0.75 for the quadratic), exactly 0 at its start and before, exactly 1 at the duration and after (got monotone {monotone}, before {before}, start {start}, half way {half:0.0000}, end {end}, after {after}).");
        }

        private static void ReversalContinuesFromTheWeight(Action<bool, string> assert)
        {
            const float Start = 3f;
            bool holds = true;
            string got = string.Empty;
            foreach (float share in new[] { 0.25f, 0.5f, 0.75f })
            {
                var fade = new VisorSlotFade();
                fade.Set(true, Start);
                float reversal = Start + share * Duration;
                float before = fade.Weight(reversal);
                fade.Set(false, reversal);
                float after = fade.Weight(reversal);
                float early = fade.Weight(reversal + 0.99f * Duration);
                float settled = fade.Weight(reversal + Duration);
                bool holdsHere = before > 0f && before < 1f && Math.Abs(after - before) <= 1e-6f && early > 0f && settled == 0f;
                holds &= holdsHere;
                if (!holdsHere)
                    got += $" reversed at {share} of it: {before} then {after}, {early} just before the duration, {settled} at it;";
            }

            assert(holds,
                $"VF-FADE-REVERSE: a fade reversed at a quarter, half or three quarters of its way continues from the weight it had (no jump over 1e-6) and reaches the new target exactly one duration after the reversal, not before (got{(got.Length == 0 ? " every reversal so" : got)}).");
        }

        private static void FastScrollSettles(Action<bool, string> assert)
        {
            const float Frame = 0.016f;
            const float Start = 20f;
            var fades = new VisorSlotFades();
            fades.Step(Slots, 0, Start);
            int steps = 2 * (Slots - 1);
            float last = Start;
            for (int step = 1; step <= steps; step++)
            {
                last = Start + step * Frame;
                fades.Step(Slots, step < Slots ? step : steps - step, last); // 1 to 7, then 6 back to 0
            }

            int fading = 0;
            for (int i = 0; i < Slots; i++)
                fading += fades.Lit(i) > 0f && fades.Lit(i) < 1f ? 1 : 0;
            fades.Step(Slots, 0, last + Duration);
            bool holds = fading > 0 && Only(fades, 0);

            assert(holds,
                $"VF-FADE-SCROLL: a scroll across all 8 slots and back to the first, a step every 16 ms, leaves slots fading after its last step and, one duration later, the selected slot exactly 1 and every other exactly 0 (got {fading} fading after the last step, then {Weights(fades)}).");
        }

        private static void FrameRateKeepsTheCurve(Action<bool, string> assert)
        {
            const float Reverse = 0.08f;
            bool holds = true;
            string got = string.Empty;
            foreach (int fps in new[] { 30, 60, 144 })
            {
                // Slot 0 selected at frame 0, slot 1 from frame 1 on: both weights follow the curve of the time since frame 1.
                var fades = new VisorSlotFades();
                fades.Step(Slots, 0, 0f);
                float seen = 1f / fps;
                float worst = 0f;
                for (int frame = 1; frame / (float)fps <= seen + Duration + 0.05f; frame++)
                {
                    float now = frame / (float)fps;
                    fades.Step(Slots, 1, now);
                    float expected = (float)Ease((now - seen) / (double)Duration);
                    worst = Math.Max(worst, Math.Max(Math.Abs(fades.Lit(1) - expected), Math.Abs(fades.Lit(0) - (1f - expected))));
                }

                // The same step reversed back to slot 0 at 0.08 s, seen at the first frame at or after it.
                var reversed = new VisorSlotFades();
                reversed.Step(Slots, 0, 0f);
                float reversedAt = float.NaN;
                bool inRange = true, reached = true;
                int settledFrames = 0;
                for (int frame = 1; settledFrames < 3; frame++)
                {
                    float now = frame / (float)fps;
                    if (float.IsNaN(reversedAt) && now >= Reverse)
                        reversedAt = now;
                    reversed.Step(Slots, float.IsNaN(reversedAt) ? 1 : 0, now);
                    for (int i = 0; i < Slots; i++)
                        inRange &= reversed.Lit(i) >= 0f && reversed.Lit(i) <= 1f;
                    if (float.IsNaN(reversedAt) || now < reversedAt + Duration)
                        continue;
                    settledFrames++;
                    reached &= Only(reversed, 0);
                }

                holds &= worst <= 1e-4f && inRange && reached;
                got += $" {fps} fps: worst {worst:0.0000000}, reversal seen at {reversedAt:0.0000}, in range {inRange}, reached {reached};";
            }

            assert(holds,
                $"VF-FADE-RATE: stepped at 30, 60 and 144 fps, a selection's weights follow one curve of the time since the change was seen (within 1e-4), and a reversal at 0.08 s, seen at the first frame at or after it, reaches its target by the seen time plus the duration at every rate, no frame's weight leaving 0..1 (got{got}).");
        }

        private static double Ease(double t) => t <= 0d ? 0d : t >= 1d ? 1d : 1d - (1d - t) * (1d - t);

        private static void SnapShowsTheTarget(Action<bool, string> assert)
        {
            // The first step after construction: a new frame, or a theme switch, builds a new attachment.
            var fades = new VisorSlotFades();
            bool first = fades.Step(Slots, 3, 5f) && Only(fades, 3);

            // Snap (the row hidden and shown again) in the middle of a fade.
            fades.Step(Slots, 6, 5.01f);
            fades.Step(Slots, 6, 5.02f);
            bool partial = fades.Lit(6) > 0f && fades.Lit(6) < 1f;
            fades.Snap();
            bool snapped = fades.Step(Slots, 6, 5.03f) && Only(fades, 6);

            // A count change in the middle of a fade: the slots past it are 0.
            fades.Step(Slots, 1, 5.04f);
            fades.Step(Slots, 1, 5.05f);
            bool counted = fades.Lit(1) < 1f && fades.Step(6, 1, 5.06f) && Only(fades, 1);

            // A step after a gap of the duration shows the target the step before it began fading to.
            fades.Step(6, 4, 5.07f);
            bool fadingBefore = fades.Lit(4) < 1f;
            bool gap = fades.Step(6, 4, 5.07f + Duration) && Only(fades, 4);

            bool holds = first && partial && snapped && counted && fadingBefore && gap;
            assert(holds,
                $"VF-FADE-SNAP: the first step after construction shows the target at once, so does the first after Snap (the row hidden and shown again) and a step with a new slot count, the slots past it at 0; a step a duration after a change shows its target (got first {first}, partial {partial}, snapped {snapped}, count {counted}, gap {fadingBefore}/{gap}; {Weights(fades)}).");
        }

        // Exactly 1 for `selected` (-1: none) and exactly 0 for every other slot.
        private static bool Only(VisorSlotFades fades, int selected)
        {
            for (int i = 0; i < Slots; i++)
            {
                if (fades.Lit(i) != (i == selected ? 1f : 0f))
                    return false;
            }

            return true;
        }

        private static bool Within(float value, float rest, float selected) =>
            value >= Math.Min(rest, selected) && value <= Math.Max(rest, selected);

        private static string Weights(VisorSlotFades fades)
        {
            string weights = string.Empty;
            for (int i = 0; i < Slots; i++)
                weights += (i > 0 ? " " : string.Empty) + fades.Lit(i).ToString("0.####", CultureInfo.InvariantCulture);
            return weights;
        }
    }
}
