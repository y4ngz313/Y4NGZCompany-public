using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The light's breathing and rolling band: the pure model (VF-LIGHT-BREATH, VF-LIGHT-BAND), what one overlay vertex
    /// delivers through the real vertex builder with the same modelled blend as the rest of VF-LIGHT-DELIVER, the outline
    /// rows (a black outline stays black while the band is on a resting stroke), the scan look an overlay carries
    /// (VF-LIGHT-LOOK) and the rule for which regions rebuild a frame (VF-LIGHT-REBUILD).
    /// </summary>
    internal static partial class VisorHudLightDeliveryRows
    {
        private const float FrameHeight = VisorFrameRim.FrameHeight;

        private static void RunMotion(Action<bool, string> assert)
        {
            BreathKeepsItsDesign(assert);
            BreathDeliversItsDip(assert);
            BandKeepsItsDesign(assert);
            BandHasSoftEdges(assert);
            BandDeliversItsLift(assert);
            BandKeepsOutlinesBlack(assert);
            RegionsRebuildOnlyWhereTheMotionIs(assert);
            OverlayScanLookIsItsOwn(assert);
        }

        // One vertex of an overlay as VisorHudLightRegion composes it: the scan weight's dimming, the shimmer times the breath,
        // the band's lift combined with the pulse's. Returns the display brightness it
        // delivers over the frame ink as a share of the clean ink's, through the modelled blend; `white` is the vertex's white.
        private static double Delivered(float strength, float scanWeight, float shimmer, float breath, float band, float lift,
            out byte white)
        {
            double[] ink = Ink(1.0);
            double clean = SrgbCurve.Display(Luma(ink[0], ink[1], ink[2]));
            VisorHudLightPlan.Vertex(VisorHudScanLook.Default.Dimming(strength), scanWeight, shimmer * breath,
                VisorHudLightModel.Lifted(band, lift), out white, out byte alphaByte);
            double a = alphaByte / 255.0;
            double w = white / 255.0;
            return SrgbCurve.Display(Luma(a * w + (1 - a) * ink[0], a * w + (1 - a) * ink[1], a * w + (1 - a) * ink[2])) / clean;
        }

        // The breath's swing 8 % times the strength either side of its mean over a 4 s period, every surface a little out of
        // step, exactly 1 at strength 0.
        private static void BreathKeepsItsDesign(Action<bool, string> assert)
        {
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                float phase = VisorHudLightModel.BreathPhase(5);
                double low = double.MaxValue, high = double.MinValue, sum = 0;
                const int Samples = 4000;
                for (int i = 0; i < Samples; i++)
                {
                    double v = VisorHudLightModel.Breath(i / 1000f, phase, s);
                    low = Math.Min(low, v);
                    high = Math.Max(high, v);
                    sum += v;
                }

                double mean = sum / Samples;
                ok &= Math.Abs(low - (1 - 0.16 * s)) <= 1e-3 && Math.Abs(high - 1) <= 1e-3 && Math.Abs(mean - (1 - 0.08 * s)) <= 1e-3;

                // Upward crossings of the mean, from 1 ms samples over 20 s.
                var crossings = new List<double>();
                double previous = VisorHudLightModel.Breath(0f, phase, s) - mean;
                for (int i = 1; i <= 20000; i++)
                {
                    double current = VisorHudLightModel.Breath(i / 1000f, phase, s) - mean;
                    if (previous < 0 && current >= 0)
                        crossings.Add((i - 1 + -previous / (current - previous)) / 1000.0);
                    previous = current;
                }

                double shortest = double.MaxValue, longest = 0;
                for (int i = 1; i < crossings.Count; i++)
                {
                    shortest = Math.Min(shortest, crossings[i] - crossings[i - 1]);
                    longest = Math.Max(longest, crossings[i] - crossings[i - 1]);
                }

                ok &= crossings.Count >= 4 && shortest >= 3.5 && longest <= 4.5;
                numbers.Append($" s={s} min {low:0.0000} (design {1 - 0.16 * s:0.0000}) max {high:0.0000} mean {mean:0.0000} (design {1 - 0.08 * s:0.0000}) period {shortest:0.000}..{longest:0.000} s;");
            }

            var phases = new float[16];
            bool distinct = true, inRange = true;
            for (int slot = 0; slot < phases.Length; slot++)
            {
                phases[slot] = VisorHudLightModel.BreathPhase(slot);
                inRange &= phases[slot] >= 0f && phases[slot] < 0.25f;
                for (int other = 0; other < slot; other++)
                    distinct &= Math.Abs(phases[slot] - phases[other]) > 1e-4f;
            }

            bool off = true;
            foreach (float strength in new[] { 0f, -1f, float.NaN })
            {
                for (int slot = 0; slot < phases.Length; slot++)
                    off &= VisorHudLightModel.Breath(12.34f, phases[slot], strength) == 1f && VisorHudLightModel.Breath(0f, phases[slot], strength) == 1f;
            }

            Console.WriteLine($"VF-LIGHT-BREATH:{numbers}");
            assert(ok && distinct && inRange && off,
                $"VF-LIGHT-BREATH: at strength 0.5, 1 and 2 the breath must swing 8 % times the strength either side of its mean (min 1 - 0.16 s, max 1, mean 1 - 0.08 s, each within 0.001), with a period between 3.5 and 4.5 s measured from samples; the phases of slots 0 to 15 must be distinct and in [0, 0.25); at strength 0 it must be exactly 1 (got swing and mean {ok}, distinct {distinct}, in range {inRange}, off {off};{numbers}).");
        }

        // The overlay's vertex at a breath trough against its peak: a dim of 16 % times the strength on the display, within 10 %.
        private static void BreathDeliversItsDip(Action<bool, string> assert)
        {
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                float phase = VisorHudLightModel.BreathPhase(7);
                float trough = 2f, peak = 0f;
                for (int i = 0; i < 4000; i++)
                {
                    float v = VisorHudLightModel.Breath(i / 1000f, phase, s);
                    trough = Math.Min(trough, v);
                    peak = Math.Max(peak, v);
                }

                // Between scan lines (weight 0), no shimmer, no lift: only the breath dims.
                double atPeak = Delivered(s, 0f, 1f, peak, 0f, 0f, out _);
                double atTrough = Delivered(s, 0f, 1f, trough, 0f, 0f, out _);
                double dip = 1 - atTrough / atPeak;
                double design = 0.16 * s;
                ok &= Math.Abs(dip - design) <= Within * design;
                numbers.Append($" s={s} trough/peak dip {dip:0.0000} (design {design:0.0000});");
            }

            Console.WriteLine($"VF-LIGHT-DELIVER-BREATH:{numbers}");
            assert(ok,
                $"VF-LIGHT-DELIVER-BREATH: at strength 0.5, 1 and 2 an overlay vertex at the breath's trough must show 16 % times the strength less than at its peak within 10 % (modelled blend, not the game){numbers}.");
        }

        // The band: 6 s period, nothing from 2.5 s to 6 s, crossing evenly from -0.04 to 1.04 of the frame's height in 2.5 s,
        // the same lift for the same true y whatever the region, nothing at strength 0.
        private static void BandKeepsItsDesign(Action<bool, string> assert)
        {
            bool periodic = true;
            for (int i = 0; i < 6000; i++)
            {
                float t = i * 0.01f + 0.00137f; // off the 2.5 s and 6 s edges, where float rounding could land either side
                float a = VisorHudLightModel.BandCentre(t);
                float b = VisorHudLightModel.BandCentre(t + 6f);
                periodic &= float.IsNaN(a) == float.IsNaN(b) && (float.IsNaN(a) || Math.Abs(a - b) <= 1e-4f);
            }

            bool pause = true;
            bool crossing = true;
            for (int period = 0; period < 4; period++)
            {
                for (int i = 0; i < 350; i++)
                    pause &= float.IsNaN(VisorHudLightModel.BandCentre(6f * period + 2.5f + i * 0.01f));

                float previous = float.NegativeInfinity;
                for (int i = 0; i < 500; i++)
                {
                    float c = VisorHudLightModel.BandCentre(6f * period + i * 0.005f);
                    crossing &= !float.IsNaN(c) && c > previous && c >= -0.04f - 1e-6f && c <= 1.04f;
                    previous = c;
                }

                crossing &= Math.Abs(VisorHudLightModel.BandCentre(6f * period) + 0.04f) <= 1e-6f
                    && VisorHudLightModel.BandCentre(6f * period + 2.4999f) > 1.0399f;
            }

            // Two regions of different bounds: the same true y and time give the same vertex bytes.
            bool sameLift = true;
            int compared = 0;
            float shift = 3.25f;
            var upper = new VisorHudLightGrid(1200f, 1300f, VisorHudScanLook.Default);
            var lower = new VisorHudLightGrid(1250f, 1450f, VisorHudScanLook.Default);
            foreach (float time in new[] { 2.0f, 2.1f, 2.2f, 14.1f })
            {
                float centre = VisorHudLightModel.BandCentre(time);
                for (int r = 0; r < upper.Rows; r++)
                {
                    upper.Row(r, out float y, out float weight);
                    for (int q = 0; q < lower.Rows; q++)
                    {
                        lower.Row(q, out float yOther, out float weightOther);
                        if (yOther != y)
                            continue;

                        float liftA = VisorHudLightModel.Band((y + shift) / FrameHeight, centre, 1f);
                        float liftB = VisorHudLightModel.Band((yOther + shift) / FrameHeight, centre, 1f);
                        VisorHudLightPlan.Vertex(0.2f, weight, 0.94f, liftA, out byte whiteA, out byte alphaA);
                        VisorHudLightPlan.Vertex(0.2f, weightOther, 0.94f, liftB, out byte whiteB, out byte alphaB);
                        sameLift &= whiteA == whiteB && alphaA == alphaB && liftA == liftB;
                        compared++;
                    }
                }
            }

            bool none = true;
            for (int i = 0; i <= 100; i++)
                none &= VisorHudLightModel.Band(i / 100f, i / 200f, 0f) == 0f && VisorHudLightModel.Band(i / 100f, float.NaN, 1f) == 0f
                    && VisorHudLightModel.Band(i / 100f, i / 100f, -1f) == 0f;

            bool lifted = Math.Abs(VisorHudLightModel.Lifted(0.15f, 0.1f) - 0.265f) < 1e-6f && VisorHudLightModel.Lifted(0f, 0f) == 0f
                && Math.Abs(VisorHudLightModel.Lifted(0.15f, 0f) - 0.15f) < 1e-6f && Math.Abs(VisorHudLightModel.Lifted(0f, 0.1f) - 0.1f) < 1e-6f;

            bool over = VisorHudLightModel.BandOver(0.5f, 0.45f, 0.5f) && VisorHudLightModel.BandOver(0.5f, 0.539f, 0.6f)
                && !VisorHudLightModel.BandOver(0.5f, 0.541f, 0.6f) && VisorHudLightModel.BandOver(0.5f, 0.4f, 0.461f)
                && !VisorHudLightModel.BandOver(0.5f, 0.4f, 0.459f) && !VisorHudLightModel.BandOver(float.NaN, 0f, 1f);

            Console.WriteLine($"VF-LIGHT-BAND: periodic {periodic}, pause {pause}, crossing {crossing}, {compared} vertices compared across two regions.");
            assert(periodic && pause && crossing && sameLift && compared > 40 && none && lifted && over,
                $"VF-LIGHT-BAND: the band's centre must repeat every 6 s, be NaN from 2.5 to 6 s and cross evenly from -0.04 to 1.04 in 2.5 s; two regions of different bounds must give the same lift at the same true y and time; nothing at strength 0 or NaN; lifts multiply as (1 + band)(1 + lift) - 1; the band overlaps a span within half its height (got periodic {periodic}, pause {pause}, crossing {crossing}, same {sameLift} over {compared}, none {none}, lifted {lifted}, over {over}).");
        }

        // The band's edges: nothing at half its height either side of the centre, half the peak at a quarter of it, no step.
        private static void BandHasSoftEdges(Action<bool, string> assert)
        {
            const float H = VisorHudLightModel.BandHeight;
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                float peak = VisorHudLightModel.BandLift * s;
                float centre = 0.4f;
                ok &= VisorHudLightModel.Band(centre - H / 2, centre, s) < 1e-6f && VisorHudLightModel.Band(centre + H / 2, centre, s) < 1e-6f
                    && Math.Abs(VisorHudLightModel.Band(centre, centre, s) - peak) < 1e-6f
                    && Math.Abs(VisorHudLightModel.Band(centre - H / 4, centre, s) - peak / 2) < 1e-5f
                    && Math.Abs(VisorHudLightModel.Band(centre + H / 4, centre, s) - peak / 2) < 1e-5f;

                float largestStep = 0f;
                float before = 0f;
                for (int i = -2000; i <= 2000; i++)
                {
                    float v = VisorHudLightModel.Band(centre + i * (H / 4000f), centre, s);
                    largestStep = Math.Max(largestStep, Math.Abs(v - before));
                    before = v;
                }

                ok &= largestStep < peak * 0.01f;
                numbers.Append($" s={s} peak {peak:0.000} largest 1/4000 step {largestStep:0.00000};");
            }

            Console.WriteLine($"VF-LIGHT-BAND-EDGE:{numbers}");
            assert(ok,
                $"VF-LIGHT-BAND-EDGE: the band must lift 15 % times the strength at its centre, half of that a quarter of its height off it and nothing at half its height either side, with no step between samples (got{numbers}).");
        }

        // A resting vertex between scan lines (shimmer and breath at their means): the band's centre against the same vertex
        // outside it, on the display, 15 % times the strength brighter within 10 %.
        private static void BandDeliversItsLift(Action<bool, string> assert)
        {
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                float shimmer = 1f - VisorHudLightModel.ShimmerDepth * s / 2f;
                float breath = 1f - VisorHudLightModel.BreathDepth * s;
                double outside = Delivered(s, 0f, shimmer, breath, 0f, 0f, out _);
                double centre = Delivered(s, 0f, shimmer, breath, VisorHudLightModel.Band(0.5f, 0.5f, s), 0f, out byte white);
                double lift = centre / outside - 1;
                double design = VisorHudLightModel.BandLift * s;
                ok &= Math.Abs(lift - design) <= Within * design;
                numbers.Append($" s={s} band centre {lift:0.0000} brighter (design {design:0.0000}, white {white});");
            }

            Console.WriteLine($"VF-LIGHT-DELIVER-BAND:{numbers}");
            assert(ok,
                $"VF-LIGHT-DELIVER-BAND: at strength 0.5, 1 and 2 the band's centre must show 15 % times the strength brighter than the same resting vertex outside the band within 10 % (modelled blend, not the game){numbers}.");
        }

        // Black outlines stay black only on the dim branch (white 0). At strength 1 the band's centre on a resting stroke
        // (the scan line, shimmer and breath at their means) must stay on it. What the vertex does at the breath's peak between
        // scan lines is printed.
        private static void BandKeepsOutlinesBlack(Action<bool, string> assert)
        {
            float shimmer = 1f - VisorHudLightModel.ShimmerDepth / 2f;
            float breath = 1f - VisorHudLightModel.BreathDepth;
            float band = VisorHudLightModel.Band(0.5f, 0.5f, 1f);
            Delivered(1f, 1f, shimmer, breath, band, 0f, out byte onLine);
            Delivered(1f, 0f, shimmer, breath, band, 0f, out byte between);
            Delivered(1f, 0f, shimmer, 1f, band, 0f, out byte peakBetween);
            Delivered(1f, 1f, shimmer, 1f, band, 0f, out byte peakOnLine);
            VisorHudLightPlan.Vertex(VisorHudScanLook.Default.Dimming(1f), 0f, shimmer, VisorHudLightModel.Lifted(band, 0f), out _, out byte peakAlpha);
            Console.WriteLine($"VF-LIGHT-BAND-OUTLINE: strength 1, band centre, shimmer and breath at their means: on a scan line white {onLine} "
                + $"(dim branch: {onLine == 0}), between scan lines white {between}; at the breath's peak: between scan lines white {peakBetween} "
                + $"({(peakBetween == 0 ? "dim branch" : "white branch, alpha " + peakAlpha)}), on a scan line white {peakOnLine} ({(peakOnLine == 0 ? "dim branch" : "white branch")}).");
            assert(onLine == 0,
                $"VF-LIGHT-BAND-OUTLINE: at strength 1 the band's centre on a resting stroke on a scan line must stay on the dim branch (white 0) so a black outline stays black (got white {onLine}).");
        }

        // The rebuild rule frame by frame at 60 frames a second over 12 s with no shimmer due: a region the band overlaps
        // rebuilds while it does, and once more after it has left; one it does not touch rebuilds never.
        private static void RegionsRebuildOnlyWhereTheMotionIs(Action<bool, string> assert)
        {
            (float Top, float Bottom)[] spans = { (1200f, 1300f), (0f, 100f), (600f, 700f) };
            var rebuilt = new List<int>[spans.Length];
            bool exact = true;
            for (int i = 0; i < spans.Length; i++)
            {
                rebuilt[i] = RebuildFrames(spans[i].Top, spans[i].Bottom);
                var expected = new List<int>();
                var grid = new VisorHudLightGrid(spans[i].Top, spans[i].Bottom, VisorHudScanLook.Default);
                for (int f = 0; f < Frames; f++)
                {
                    if (Overlaps(grid, f) || f > 0 && Overlaps(grid, f - 1))
                        expected.Add(f);
                }

                exact &= rebuilt[i].Count == expected.Count && expected.Count > 0;
                for (int k = 0; exact && k < expected.Count; k++)
                    exact &= rebuilt[i][k] == expected[k];
            }

            bool apart = true;
            for (int i = 0; i < spans.Length; i++)
            {
                for (int other = 0; other < i; other++)
                {
                    foreach (int frame in rebuilt[i])
                        apart &= !rebuilt[other].Contains(frame);
                }
            }

            bool sparse = true;
            foreach (List<int> frames in rebuilt)
                sparse &= frames.Count < Frames / 5;

            bool decisions = VisorHudLightSlots.Rebuilds(true, VisorHudLifts.None, VisorHudLifts.None)
                && !VisorHudLightSlots.Rebuilds(false, VisorHudLifts.None, VisorHudLifts.None)
                && VisorHudLightSlots.Rebuilds(false, VisorHudLifts.Band, VisorHudLifts.None)
                && VisorHudLightSlots.Rebuilds(false, VisorHudLifts.None, VisorHudLifts.Band)
                && VisorHudLightSlots.Rebuilds(false, VisorHudLifts.Pulse, VisorHudLifts.None)
                && VisorHudLightSlots.Rebuilds(false, VisorHudLifts.None, VisorHudLifts.Pulse);

            Console.WriteLine($"VF-LIGHT-REBUILD: rebuilds in 12 s with no shimmer due: region 1200..1300 {rebuilt[0].Count}, 0..100 {rebuilt[1].Count}, 600..700 {rebuilt[2].Count} (of {Frames} frames).");
            assert(exact && apart && sparse && decisions,
                $"VF-LIGHT-REBUILD: between shimmer ticks a region the band overlaps (half its height either side, against the region's true vertical span) must rebuild on every frame it does and once more after it has left, and a region it does not touch must not rebuild (got exact {exact}, apart {apart}, sparse {sparse}, decisions {decisions}).");
        }

        private const int Frames = 720;

        // The frames on which a visor region over (top, bottom) rebuilds, shimmer never due; each rebuild carries the lifts of
        // that frame as the region records them.
        private static List<int> RebuildFrames(float top, float bottom)
        {
            var grid = new VisorHudLightGrid(top, bottom, VisorHudScanLook.Default);
            var frames = new List<int>();
            VisorHudLifts built = VisorHudLifts.None;
            for (int f = 0; f < Frames; f++)
            {
                float t = f / 60f;
                float shift = VisorHudLightSlots.DriftShift(VisorHudLightModel.ScanPhase(t) * VisorHudLightModel.ScanPitch);
                bool band = VisorHudLightModel.BandOver(VisorHudLightModel.BandCentre(t),
                    (grid.Start + shift) / FrameHeight, (grid.End + shift) / FrameHeight);
                VisorHudLifts now = VisorHudLightSlots.Lifts(false, false, band);
                if (!VisorHudLightSlots.Rebuilds(false, now, built))
                    continue;

                frames.Add(f);
                built = now;
            }

            return frames;
        }

        // Whether the band, half its height either side of its centre, reaches the grid's true vertical span on frame f, by
        // the plain overlap of two intervals.
        private static bool Overlaps(VisorHudLightGrid grid, int f)
        {
            float t = f / 60f;
            float shift = VisorHudLightSlots.DriftShift(VisorHudLightModel.ScanPhase(t) * VisorHudLightModel.ScanPitch);
            float centre = VisorHudLightModel.BandCentre(t);
            return !float.IsNaN(centre)
                && centre - VisorHudLightModel.BandHeight / 2 < (grid.End + shift) / FrameHeight
                && centre + VisorHudLightModel.BandHeight / 2 > (grid.Start + shift) / FrameHeight;
        }

        // An overlay's scan look is its own: the band and the ramps set the rows' offsets and the dim scales the dimming, while
        // the pitch stays the light's. Above strength 1 the dimming runs on to the look's own number at the most: the default
        // look stays exactly linear, the top line's reaches 0.375 at Light 2, not 0.5.
        private static void OverlayScanLookIsItsOwn(Action<bool, string> assert)
        {
            var look = new VisorHudScanLook(0.4f, 1.2f, 0.6f, 0.8f);
            var grid = new VisorHudLightGrid(100f, 200f, look);
            float[] offsets = { -1.2f, -0.6f, 0.6f, 1.2f };
            float[] weights = { 0f, 1f, 1f, 0f };
            bool rows = grid.Rows > 0 && grid.Rows % VisorHudLightGrid.RowsPerLine == 0;
            float previous = 0f;
            for (int r = 0; r < grid.Rows; r++)
            {
                grid.Row(r, out float y, out float weight);
                grid.Row(r - r % VisorHudLightGrid.RowsPerLine + 1, out float inner, out _);
                float centre = inner + 0.6f;
                rows &= (r == 0 || y > previous) && Math.Abs(y - centre - offsets[r % 4]) < 1e-4f && weight == weights[r % 4]
                    && Math.Abs(centre / VisorHudLightModel.ScanPitch - Math.Round(centre / VisorHudLightModel.ScanPitch)) < 1e-4;
                previous = y;
            }

            bool dims = Math.Abs(look.Dimming(1f) - 0.4f) < 1e-6f && Math.Abs(look.Dimming(2f) - 0.8f) < 1e-6f
                && look.Dimming(3f) == look.Dimming(2f) && look.Dimming(0f) == 0f;
            VisorHudScanLook standard = VisorHudScanLook.Default;
            bool standardLook = standard.Dim == VisorHudLightModel.ScanDim && standard.Band == VisorHudLightModel.ScanBand
                && standard.Edge == VisorHudLightModel.ScanEdge;
            foreach (float s in new[] { 0.25f, 1f, 1.37f, 2f })
                standardLook &= standard.Dimming(s) == VisorHudLightModel.ScanDim * s;
            VisorHudScanLook top = VisorHudScanLook.TopLine;
            bool topLook = top.Band == 0.3f && top.Edge == 0.9f && Math.Abs(top.Dimming(0.5f) - 0.125f) < 1e-6f
                && Math.Abs(top.Dimming(1f) - 0.25f) < 1e-6f && Math.Abs(top.Dimming(1.5f) - 0.3125f) < 1e-6f
                && Math.Abs(top.Dimming(2f) - 0.375f) < 1e-6f && top.Dimming(0f) == 0f && !top.Same(standard) && top.Same(VisorHudScanLook.TopLine);
            assert(rows && dims && standardLook && topLook,
                $"VF-LIGHT-LOOK: an overlay's scan look must set its rows' offsets in order (a 0.4 look with a 1.2 px band and 0.6 px ramps stands at -1.2, -0.6, +0.6, +1.2 px) and its dimming (0.4 times the clamped strength), the default look must be the model's scan numbers and exactly linear, and the top line's must dim 0.125, 0.25, 0.3125 and 0.375 at strengths 0.5, 1, 1.5 and 2 over a 0.3 px band with 0.9 px ramps (got rows {rows}, dims {dims}, default {standardLook}, top {topLook}).");
        }
    }
}
