using System;
using System.Collections.Generic;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame vitals' engine-free rules: where the utility slot sits beside the frame hotbar's row
    /// (<see cref="VisorFrameHotbarModel.UtilityAnchor"/>), the health number and the three top-left texts. The vitals'
    /// stock claim is ImmersiveVitalsStockRows' (HudCoreCompatibilityRegression).
    /// </summary>
    internal static class VisorVitalsRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            UtilitySitsBesideTheLeftTail(assert);
            UtilityMovesWithTheCountNotTheSelection(assert);
            NoRowNoUtility(assert);
            HealthNumberLeansWithTheBrow(assert);
            HundredClearsTheCross(assert);
            WeightSitsAtTheTracksRightEnd(assert);
            WeightColourStepsFollowThePounds(assert);
            WeightTextIsUpperCaseAsPrinted(assert);
            WeightRisesOnAChangeAndSettles(assert);
            PushToTalkSitsOnTheTracksLine(assert);
            CaptionSitsUnderTheTrack(assert);
            CaptionFlickersAndFades(assert);
            CaptionRunFollowsItsCues(assert);
            CaptionRunEndsAtTheHealthReading(assert);
            LightCoversTheThreeTexts(assert);
            TrackMeetsTheCompassLine(assert);
            TextEdgesClearTheAtlasPadding(assert);
        }

        private static void UtilitySitsBesideTheLeftTail(Action<bool, string> assert)
        {
            // The picture's lean: the design chin's wing slope 0.21, y falling to the right, over the stills' fit 0.9220 / 0.9846.
            const float pictureLean = -0.21f * 0.9220f / 0.9846f;
            for (int count = 1; count <= VisorFrameHotbarModel.MaxSlots; count++)
            {
                var model = new VisorFrameHotbarModel();
                model.SetSlotCount(count);
                bool anchored = model.UtilityAnchor(out float x, out float y, out float shear);
                VisorFrameLayout.TailPoint(model.LeftCap, 1f, out float endX, out float endY, out _);
                float s = model.Scale;
                float cellLine = VisorFrameRim.ChinY(x) - VisorFrameLayout.HotbarGap * s;
                assert(anchored && Near(x, endX - VisorFrameHotbarModel.UtilityGap * s) && Math.Abs(y - cellLine) <= 0.01f
                        && Near(shear, pictureLean) && x < model.LeftCap.X && x < VisorFrameLayout.CentreX,
                    $"VV-U1 {count} slots: the utility outline's bottom-right corner sits {VisorFrameHotbarModel.UtilityGap} times the fit {s:0.###} left of the left tail's end ({endX:0.##}, {endY:0.##}), on the cells' bottom line there (the chin {VisorFrameLayout.HotbarGap} times the fit higher, y {cellLine:0.##}, not near the tail's own y), left of the left cap's foot, leaning {pictureLean:0.####}; got ({x:0.##}, {y:0.##}) shear {shear:0.####}.");
            }
        }

        private static void UtilityMovesWithTheCountNotTheSelection(Action<bool, string> assert)
        {
            var model = new VisorFrameHotbarModel();
            model.SetSlotCount(4);
            model.UtilityAnchor(out float fourX, out float fourY, out float fourShear);
            int version = model.Version;
            model.SetSlot(2, true);
            model.UtilityAnchor(out float selectedX, out float selectedY, out float selectedShear);
            assert(model.Version != version && selectedX == fourX && selectedY == fourY && selectedShear == fourShear,
                $"VV-U2 selection: selecting a cell moves the row's version but never the utility slot; got ({fourX:0.##}, {fourY:0.##}) then ({selectedX:0.##}, {selectedY:0.##}).");

            model.SetSlotCount(5);
            model.UtilityAnchor(out float fiveX, out _, out _);
            assert(fiveX < fourX,
                $"VV-U2 count: a fifth slot widens the row, so the utility slot moves left with the left tail; got x {fourX:0.##} at 4 slots and {fiveX:0.##} at 5.");
        }

        private static void NoRowNoUtility(Action<bool, string> assert)
        {
            bool fresh = new VisorFrameHotbarModel().UtilityAnchor(out _, out _, out _);
            var emptied = new VisorFrameHotbarModel();
            emptied.SetSlotCount(4);
            emptied.SetSlotCount(0);
            bool empty = emptied.UtilityAnchor(out _, out _, out _);
            assert(!fresh && !empty,
                $"VV-U3: a row with no cells, before its first count or after a count of 0, has no utility slot beside it; got {fresh} and {empty}.");
        }

        // The number's lean is the brow line's slope at its right edge. The rim table alone holds flat left of its measured
        // samples, so its own slope there is 0; VisorLine runs the brow on with its wing's slope. Its baseline at its right
        // edge is the picture's 77.3 moved with the top line.
        private static void HealthNumberLeansWithTheBrow(Action<bool, string> assert)
        {
            const float width = 60f;
            float slope = VisorHealthNumber.Slope;
            float rightEnd = VisorHealthNumber.BaselineAt(VisorHealthNumber.Right);
            float leftEnd = VisorHealthNumber.BaselineAt(VisorHealthNumber.Right - width);
            float baseline = 77.3f + VisorFrameLayout.TopLineShift;
            assert(Near(slope, VisorLine.Brow(0f).Slope(VisorHealthNumber.Right)) && slope > 0.1f && Near(rightEnd, VisorHealthNumber.Baseline)
                    && Within(rightEnd, baseline, 0.01f) && leftEnd < rightEnd && Near(VisorHealthNumber.Top(width), leftEnd - VisorHealthNumber.Cap),
                $"VV-N1: the health number leans with the brow line at its right edge, above 0.1, so its left end stands higher on screen than its right and its box top rises with the lean, its baseline {baseline} at its right edge; got slope {slope:0.####}, ends {leftEnd:0.##} and {rightEnd:0.##}.");
        }

        // The cross, its dark edge, the bracket below the number and the track's first tick, as vitals.fbx authors them
        // (frame px): only the cross's ink sits left of the number and above its baseline.
        private static void HundredClearsTheCross(Action<bool, string> assert)
        {
            var corners = new List<(float X, float Y, int Band)>();
            void Box(float x0, float y0, float x1, float y1, int band)
            {
                corners.Add((x0, y0, band));
                corners.Add((x1, y0, band));
                corners.Add((x1, y1, band));
                corners.Add((x0, y1, band));
            }

            Box(60.13f, 54.27f, 78.48f, 60.61f, VisorMeshPart.InkBand);
            Box(67.18f, 48.54f, 71.43f, 66.33f, VisorMeshPart.InkBand);
            Box(57.93f, 51.78f, 80.68f, 63.10f, VisorMeshPart.EdgeBand);
            Box(48.63f, 41.25f, 89.98f, 73.63f, VisorMeshPart.HaloBand);
            Box(139.78f, 81.27f, 155.01f, 99.77f, VisorMeshPart.InkBand);
            Box(163.06f, 61.50f, 166.44f, 79.18f, VisorMeshPart.InkBand);
            var positions = new UnityEngine.Vector3[corners.Count];
            var channel = new UnityEngine.Vector2[corners.Count];
            for (int i = 0; i < corners.Count; i++)
            {
                positions[i] = new UnityEngine.Vector3(corners[i].X, -corners[i].Y, 0f);
                channel[i] = new UnityEngine.Vector2(0f, corners[i].Band);
            }

            float cross = VisorHealthNumber.CrossRight(new VisorMeshPart("vitals-static", positions, null, channel, null));
            float gap = VisorHealthNumber.Gap;
            float left = VisorHealthNumber.Right - 66f; // "100" at the cap, as measured it is about this wide
            float tight = VisorHealthNumber.Spacing(66f, cross);
            float clearLeft = cross + gap;
            assert(Near(cross, 78.48f) && Near(gap, 5.4f) && left < clearLeft && tight < 0f
                    && Near(VisorHealthNumber.Right - (66f + 2f * tight), clearLeft),
                $"VV-N2 overlap: a \"100\" that reaches into the cross's {gap:0.#} px clearance is tightened over its two gaps until its left ink edge stands {gap:0.#} px right of the cross's right ink edge {cross:0.##}; got spacing {tight:0.###}.");
            assert(VisorHealthNumber.Spacing(VisorHealthNumber.Right - clearLeft - 0.01f, cross) == 0f && VisorHealthNumber.Spacing(60f, cross) == 0f
                    && VisorHealthNumber.Spacing(45f, cross) == 0f && VisorHealthNumber.Spacing(66f, float.NegativeInfinity) == 0f,
                "VV-N2 clear: a number that already clears the cross, a two-digit one, or a part with no cross takes no spacing.");

            // The cross is read where the vitals draw it: ink just above the baseline there counts, ink just below does not.
            float authoredBaseline = VisorHealthNumber.Baseline - VisorFrameLayout.TopLineShift;
            var ink = new[] { new UnityEngine.Vector2(0f, VisorMeshPart.InkBand) };
            float above = VisorHealthNumber.CrossRight(new VisorMeshPart("vitals-static",
                new[] { new UnityEngine.Vector3(70f, -(authoredBaseline - 1f), 0f) }, null, ink, null));
            float below = VisorHealthNumber.CrossRight(new VisorMeshPart("vitals-static",
                new[] { new UnityEngine.Vector3(70f, -(authoredBaseline + 1f), 0f) }, null, ink, null));
            assert(Near(above, 70f) && float.IsNegativeInfinity(below),
                $"VV-N2 drawn: the cross is read at its authored y moved by the top line's shift {VisorFrameLayout.TopLineShift}, so ink 1 px above the baseline there counts and ink 1 px below does not; got {above} and {below}.");
        }

        // The picture's values (frame px, y down), measured from the approved stills and moved with the top line: the health
        // track's right end is the weight's right edge, its baseline sits 34.5 below the track's line, every item leans with the track's slope.
        private static void WeightSitsAtTheTracksRightEnd(Action<bool, string> assert)
        {
            float right = VisorVitalsTexts.WeightRight;
            float baseline = VisorVitalsTexts.WeightBaselineAt(543.4f);
            float baselineLeft = VisorVitalsTexts.WeightBaselineAt(469.6f);
            float lean = (baseline - baselineLeft) / (543.4f - 469.6f);
            float shift = VisorFrameLayout.TopLineShift;
            assert(Within(right, 544.4f, 0.5f),
                $"VV-W1 right edge: the weight's right edge is the health track's right end, 544.4 px; got {right}.");
            assert(Within(baseline, 152.0f + shift, 1f) && Within(baselineLeft, 142.8f + shift, 1f),
                $"VV-W1 baseline: the weight's baseline is {152.0f + shift} at x 543.4 and {142.8f + shift} at x 469.6; got {baseline} and {baselineLeft}.");
            assert(Within(lean, 0.1245f, 0.002f) && Within(VisorVitalsTexts.Lean, 0.1245f, 0.002f),
                $"VV-W1 lean: the weight leans with the health track, slope 0.1245; got {lean} between its two ink edges.");
            assert(Within(VisorVitalsTexts.WeightCap, 14.2f, 0.1f) && Within(VisorVitalsTexts.WeightGap, 0.54f, 0.02f),
                $"VV-W1 cap and gap: cap 14.2 px and a 0.54 px letter gap; got {VisorVitalsTexts.WeightCap} and {VisorVitalsTexts.WeightGap}.");

            // 118 LB: layout left edge 468.52, so the text is 544.36 - 468.52 wide.
            float x = VisorVitalsTexts.WeightTriangleX(544.36f - 468.52f);
            float y = VisorVitalsTexts.WeightBaselineAt(x);
            assert(Within(x, 455.5f, 0.5f) && Within(y, 141.1f + shift, 0.5f),
                $"VV-W1 triangle: beside a text whose layout left edge is 468.52 the triangle's origin is at (455.5, {141.1f + shift}) on the baseline; got ({x}, {y}).");
            float inkLeft = x - VisorVitalsTexts.TriangleInkHalfWidth;
            float inkRight = x + VisorVitalsTexts.TriangleInkHalfWidth;
            assert(Within(inkLeft, 446.5f, 1f) && Within(inkRight, 464.5f, 1f),
                $"VV-W1 triangle ink: the triangle's ink spans x 446.5 to 464.5 there; got {inkLeft} to {inkRight}.");
        }

        private static void WeightColourStepsFollowThePounds(Action<bool, string> assert)
        {
            // Whatever unit the text shows, the pounds carried decide: 29 KG is 64 lb, 45 KG is 100 lb.
            var cases = new (int Pounds, VisorWeightStep Step, string Why)[]
            {
                (0, VisorWeightStep.Ink, "0 lb"),
                (64, VisorWeightStep.Ink, "64 lb, or 29 KG"),
                (65, VisorWeightStep.Warning, "65 lb"),
                (99, VisorWeightStep.Warning, "99 lb: warning without the triangle"),
                (100, VisorWeightStep.WarningTriangle, "100 lb, or 45 KG"),
                (118, VisorWeightStep.WarningTriangle, "118 lb"),
            };
            foreach (var c in cases)
            {
                VisorWeightStep step = VisorVitalsTexts.Step(c.Pounds);
                assert(step == c.Step,
                    $"VV-W2 {c.Why}: the weight reads {c.Step} (ink below 65 lb, warning from 65, warning with the small triangle from 100); got {step}.");
            }
        }

        private static void WeightTextIsUpperCaseAsPrinted(Action<bool, string> assert)
        {
            string pounds = VisorVitalsTexts.WeightText("62 lb");
            string kilograms = VisorVitalsTexts.WeightText("28 kg");
            string again = VisorVitalsTexts.WeightText("28 kg");
            assert(pounds == "62 LB" && kilograms == "28 KG",
                $"VV-W3 text: '62 lb' prints '62 LB' and '28 kg' prints '28 KG'; got '{pounds}' and '{kilograms}'.");
            assert(ReferenceEquals(kilograms, again),
                "VV-W3 cache: the same stock text again returns the same string, so an unchanged text allocates nothing.");
            assert(VisorVitalsTexts.WeightText(null) == string.Empty && VisorVitalsTexts.WeightText(string.Empty) == string.Empty,
                "VV-W3 empty: no text and an empty text both give an empty string, which draws no weight and no triangle.");
        }

        private static void WeightRisesOnAChangeAndSettles(Action<bool, string> assert)
        {
            assert(Near(VisorVitalsTexts.WeightLevel(float.NaN), 0.85f) && Near(VisorVitalsTexts.WeightLevel(-1f), 0.85f)
                    && Near(VisorVitalsTexts.WeightLevel(5f), 0.85f),
                "VV-W4 rest: the weight's level is 0.85 before a change, after it has settled and at no time.");
            assert(Near(VisorVitalsTexts.WeightLevel(0f), 1f) && Near(VisorVitalsTexts.WeightLevel(0.4f), 0.85f),
                $"VV-W4 rise: the level is 1.0 at the change and back to 0.85 at 0.4 s; got {VisorVitalsTexts.WeightLevel(0f)} and {VisorVitalsTexts.WeightLevel(0.4f)}.");
            float previous = 1f;
            bool bounded = true;
            for (int step = 0; step <= 40; step++)
            {
                float level = VisorVitalsTexts.WeightLevel(step * 0.01f);
                bounded &= level >= 0.85f - 1e-4f && level <= 1f + 1e-4f && level <= previous + 1e-4f;
                previous = level;
            }

            assert(bounded, "VV-W4 settle: between the change and 0.4 s the level never rises, never above 1.0 and never below 0.85.");

            var pulse = new VisorWeightPulse();
            assert(!pulse.Running && Near(pulse.Advance(3f), 0.85f), "VV-W4 idle: with no pulse started the level stays 0.85.");
            assert(!pulse.Start(false, true, true, 1f) && !pulse.Running && Near(pulse.Advance(1f), 0.85f),
                "VV-W4 first reading: the first reading after attach starts no rise.");
            assert(!pulse.Start(true, false, true, 1f) && !pulse.Running && Near(pulse.Advance(1f), 0.85f),
                "VV-W4 setting off: with Pickup And Scan Feedback off a change starts no rise and the weight stays 0.85.");
            assert(!pulse.Start(true, true, false, 1f) && !pulse.Running,
                "VV-W4 not drawn: a weight the vitals do not draw starts no rise.");
            bool started = pulse.Start(true, true, true, 10f);
            float atStart = pulse.Advance(10f);
            float mid = pulse.Advance(10.2f);
            float settled = pulse.Advance(10.40625f); // 0.40625 s on, exact in float so the 0.4 s boundary is not rounded under
            assert(started && Near(atStart, 1f) && mid > 0.85f && mid < 1f && Near(settled, 0.85f) && !pulse.Running,
                $"VV-W4 pulse: a change after the first reading with the feedback on rises to 1.0, is between 0.85 and 1.0 at 0.2 s and has settled to 0.85 and stopped just after 0.4 s; got {atStart}, {mid}, {settled}.");
        }

        private static void PushToTalkSitsOnTheTracksLine(Action<bool, string> assert)
        {
            float x = VisorVitalsTexts.IconX;
            float y = VisorVitalsTexts.IconY;
            float shift = VisorFrameLayout.TopLineShift;
            assert(Within(x, 575.5f, 1f) && Within(y, 121.4f + shift, 1f),
                $"VV-P1 centre: the push-to-talk icon's centre is at (575.5, {121.4f + shift}); got ({x}, {y}).");
            float line = 0.12454f * x + 49.821f + shift;
            assert(Within(y, line, 1f) && Within(x - 544.36f, 31f, 1f),
                $"VV-P1 line: the icon sits on the health track's line extended (y {line:0.##} at its x), 31 px right of the track's end; got y {y}, {x - 544.36f} right.");
            float ink = VisorVitalsTexts.IconBox * 172f / 195.95f;
            assert(Within(ink, 22f / 0.9846f, 0.3f),
                $"VV-P1 size: the sprite's visible ink (172 of the rect's 195.95 texels) is 22 design px, {22f / 0.9846f:0.##} frame px, tall; got {ink} from a box of {VisorVitalsTexts.IconBox}.");
            assert(Near(VisorVitalsTexts.IconLevel, 0.8f), $"VV-P1 level: the icon's level is 0.8; got {VisorVitalsTexts.IconLevel}.");
        }

        private static void CaptionSitsUnderTheTrack(Action<bool, string> assert)
        {
            float start = VisorVitalsTexts.CaptionX;
            float atInk = VisorVitalsTexts.CaptionBaselineAt(170.3f);
            float atEnd = VisorVitalsTexts.CaptionBaselineAt(375.0f);
            float shift = VisorFrameLayout.TopLineShift;
            assert(VisorVitalsTexts.CaptionText == "CRITICAL INJURY" && Within(start, 169.1f, 0.5f),
                $"VV-C1 start: 'CRITICAL INJURY' starts at x 169.1 (ink 170.5); got '{VisorVitalsTexts.CaptionText}' at {start}.");
            assert(Within(atInk, 122.8f + shift, 1f) && Within(atEnd, 148.3f + shift, 1f),
                $"VV-C1 baseline: the caption's baseline is {122.8f + shift} at x 170.3 and {148.3f + shift} at x 375.0; got {atInk} and {atEnd}.");
            assert(Within(VisorVitalsTexts.CaptionCap, 14.2f, 0.1f) && Within(VisorVitalsTexts.CaptionGap, 1.63f, 0.02f),
                $"VV-C1 cap and gap: cap 14.2 px and a 1.63 px letter gap; got {VisorVitalsTexts.CaptionCap} and {VisorVitalsTexts.CaptionGap}.");
            float x = VisorVitalsTexts.CaptionTriangleX;
            float y = VisorVitalsTexts.CaptionBaselineAt(x);
            float inkLeft = x - VisorVitalsTexts.TriangleInkHalfWidth;
            assert(Within(x, 155.0f, 0.5f) && Within(y, 120.9f + shift, 0.5f) && Within(inkLeft, 146.0f, 1f),
                $"VV-C1 triangle: the caption's triangle origin is at (155.0, {120.9f + shift}) on the baseline and its ink starts at x 146.0; got ({x}, {y}) and {inkLeft}.");
        }

        private static void CaptionFlickersAndFades(Action<bool, string> assert)
        {
            float[] expected = { 1f, 0.45f, 1f, 0.45f, 1f };
            bool samples = true;
            for (int i = 0; i < expected.Length; i++)
                samples &= Near(VisorVitalsTexts.CaptionLevel(0.1f + 0.2f * i), expected[i]);
            assert(samples,
                "VV-C2 flicker: at 0.1, 0.3, 0.5, 0.7 and 0.9 s the caption is at 1.0, 0.45, 1.0, 0.45 and 1.0.");

            bool onlyTwo = true;
            int changes = 0;
            float last = VisorVitalsTexts.CaptionLevel(0.005f);
            for (int k = 1; k < 100; k++)
            {
                float level = VisorVitalsTexts.CaptionLevel(0.005f + 0.01f * k);
                onlyTwo &= Near(level, 1f) || Near(level, 0.45f);
                if (!Near(level, last))
                    changes++;
                last = level;
            }

            assert(onlyTwo && changes == 4,
                $"VV-C2 levels: through the first second only 1.0 and 0.45 show, switching 4 times (2.5 cycles a second); got {changes} switches.");

            float half = VisorVitalsTexts.CaptionLevel(1.5f);
            assert(Within(half, 0.45f * 0.5f, 1e-3f) && VisorVitalsTexts.CaptionLevel(1.99f) > 0f,
                $"VV-C3 fade: the level at 1.5 s is half of its unfaded 0.45 (0.225) and still shows at 1.99 s; got {half}.");
            assert(!VisorVitalsTexts.CaptionShown(2f) && VisorVitalsTexts.CaptionLevel(2f) == 0f && VisorVitalsTexts.CaptionLevel(7f) == 0f
                    && VisorVitalsTexts.CaptionShown(1.99f),
                "VV-C3 time: the caption shows for 2.0 s and is not drawn at 2.0 s or later.");
            assert(!VisorVitalsTexts.CaptionShown(-0.1f) && !VisorVitalsTexts.CaptionShown(float.NaN)
                    && VisorVitalsTexts.CaptionLevel(-0.1f) == 0f,
                "VV-C3 before: before its trigger the caption is not drawn.");
        }

        private static void CaptionRunFollowsItsCues(Action<bool, string> assert)
        {
            var run = new VisorCaptionRun();
            assert(!run.Running && run.Advance(0.5f) == 0f, "VV-C4 untriggered: before any trigger the caption is not drawn.");
            run.Trigger(10f);
            float first = run.Advance(10f);
            float fading = run.Advance(11.5f);
            assert(Near(first, 1f) && Within(fading, 0.225f, 1e-3f) && run.Running,
                $"VV-C4 trigger: a trigger shows the caption at 1.0 and it is at 0.225 at 1.5 s; got {first} and {fading}.");
            run.Trigger(11.5f);
            float restarted = run.Advance(11.5f);
            float later = run.Advance(13.0f);
            assert(Near(restarted, 1f) && later > 0f && run.Running,
                $"VV-C4 restart: a second trigger at 1.5 s restarts it at full and it still shows 1.5 s after; got {restarted} and {later}.");
            float over = run.Advance(13.5f);
            assert(over == 0f && !run.Running, "VV-C4 end: 2.0 s after the last trigger the caption is not drawn and the run has stopped.");
            run.Trigger(20f);
            run.Heal();
            assert(!run.Running && run.Advance(20.1f) == 0f, "VV-C4 heal: a heal hides the caption at once.");
        }

        // A heal vanilla's trigger never reports (a set-health command) still ends the show: the health reading does.
        private static void CaptionRunEndsAtTheHealthReading(Action<bool, string> assert)
        {
            var run = new VisorCaptionRun();
            run.Trigger(10f);
            run.Health(19);
            bool low = run.Running && run.Advance(10.1f) > 0f;
            run.Health(100);
            bool healed = !run.Running && run.Advance(10.7f) == 0f;
            run.Trigger(30f);
            run.Health(18);
            bool hit = run.Running && Near(run.Advance(30f), 1f);
            run.Trigger(40f);
            run.Health(20);
            bool atTwenty = !run.Running;
            assert(low && healed && hit && atTwenty,
                $"VV-C5: a health reading of 19 or less leaves the caption showing, a reading of 100 or of exactly 20 ends it at once, and a hit to 18 after a heal starts it again at full; got low {low}, healed {healed}, hit {hit}, atTwenty {atTwenty}.");
        }

        // The light covers the picture's boxes with their dark edges (frame px, moved with the top line): the weight with its
        // triangle, the icon, and the caption with its triangle.
        private static void LightCoversTheThreeTexts(Action<bool, string> assert)
        {
            float left = VisorVitalsTexts.CoverLeft;
            float top = VisorVitalsTexts.CoverTop;
            float right = VisorVitalsTexts.CoverRight;
            float bottom = VisorVitalsTexts.CoverBottom;
            float shift = VisorFrameLayout.TopLineShift;
            assert(left <= 144.5f && top <= 105.1f + shift && right >= 591.4f && bottom >= 152.5f + shift,
                $"VV-L1: the light's cover holds the caption box 144.5..377.3 x {105.1f + shift}..{149.8f + shift}, the icon box 561.0..591.4 x {109.2f + shift}..{134.9f + shift} and the weight box 445.3..543.6 x {126.8f + shift}..{152.5f + shift}; got x {left:0.##}..{right:0.##}, y {top:0.##}..{bottom:0.##}.");
        }

        // The health track and the compass baseline are one line: the track's line, run on to the strip's left end, meets the
        // baseline there.
        private static void TrackMeetsTheCompassLine(Action<bool, string> assert)
        {
            float x = VisorFrameLayout.StripLeft;
            float track = VisorVitalsTexts.TrackY(x);
            float compass = VisorFrameLayout.CompassBaseY(x);
            assert(Within(track, compass, 1.5f),
                $"VV-J1: the health track's line run on to the compass strip's left end x {x} meets the compass baseline within 1.5 px; got track y {track:0.##}, compass y {compass:0.##}, gap {compass - track:0.##}.");
        }

        // The weight's and the caption's edge ends EdgeClearPx inside the font's atlas padding (9 atlas px at sampling 86 in
        // Plex Mono, 1 / 0.698 font size per cap px), so the glyph quad's rim carries no alpha; with no clearance it is the
        // cap's own edge, which ends 0.09 px short of the padding and fails the clearance.
        private static void TextEdgesClearTheAtlasPadding(Action<bool, string> assert)
        {
            const double plexPadding = 9.0 / 86.0 / 0.698;
            bool clear = VisorVitalsTexts.EdgeClearPx >= 1.05f;
            bool opted = true;
            string rows = string.Empty;
            foreach (float cap in new[] { VisorVitalsTexts.WeightCap, VisorVitalsTexts.CaptionCap })
            {
                float padding = (float)(plexPadding * cap);
                float edge = VisorFrameEdge.TextFit(cap, 0f, padding, VisorVitalsTexts.EdgeClearPx);
                float today = VisorFrameEdge.TextFit(cap, 0f, padding);
                clear &= edge > 0f && padding - edge >= 1.05f - 1e-4f;
                opted &= edge < today && Near(VisorFrameEdge.TextFit(cap, 0f, padding, 0f), today);
                rows += $" cap {cap}: edge {edge:0.###} of padding {padding:0.###}, today {today:0.###};";
            }

            assert(clear && opted,
                $"VV-E1: the weight's and the caption's edge ends at least 1.05 px inside the font's padding and is above 0, narrower than the cap's own edge, and with no clearance is that edge (clear {clear}, opted {opted};{rows}).");
        }

        private static bool Within(float value, float target, float tolerance) => Math.Abs(value - target) <= tolerance;

        private static bool Near(float a, float b) => Math.Abs(a - b) <= 1e-4f;
    }
}
