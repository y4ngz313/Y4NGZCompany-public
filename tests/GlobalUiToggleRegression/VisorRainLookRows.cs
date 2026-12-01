using System;
using Y4NGZUI;
using Look = Y4NGZUI.VisorRainLookModel;
using Rgb = Y4NGZUI.VisorRainLookModel.Rgb;
using Uniforms = Y4NGZUI.VisorRainLookModel.Uniforms;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 (R6-R): the rows of the engine-free twin of the rain shaders (<see cref="VisorRainLookModel"/>): fine beads
    /// (<c>VR2-TILE-*</c>), the look of a pixel (<c>VR2-LOOK-*</c>) and helmet space (<c>VR2-HELMET</c>).
    /// </summary>
    internal static class VisorRainLookRows
    {
        private const float HalfPi = 1.5707964f;
        private static readonly float[] Thresholds = { 0.05f, 0.15f, 0.25f, 0.35f, 0.45f, 0.55f, 0.65f, 0.75f, 0.85f, 0.95f };
        // The key light the twin is lit by in these rows: normalize(-0.45, 0.65, 0.62), the light their numbers were taken under.
        private static readonly float KeyLength = MathF.Sqrt(0.45f * 0.45f + 0.65f * 0.65f + 0.62f * 0.62f);
        private static readonly float KeyX = -0.45f / KeyLength;
        private static readonly float KeyY = 0.65f / KeyLength;
        private static readonly float KeyZ = 0.62f / KeyLength;

        internal static void Run(Action<bool, string> assert)
        {
            TileBeadsAppearInThresholdOrder(assert);
            TileBeadsLeaveInThresholdOrder(assert);
            TileAndPatchAreFixedOnTheHelmet(assert);
            TileLayerOffNeverReadsTheTile(assert);
            TileWaterWipesTheBead(assert);
            LookIdentityWithoutWater(assert);
            LookBendFollowsSlopeAndHeight(assert);
            LookTurnNeverReadsTheHelmet(assert);
            LookRingDarkensTheSideAwayFromTheKey(assert);
            LookGlintFollowsTheKeyLight(assert);
            LookRimKeepsTheFrame(assert);
            LookClampKeepsBentReadsOnTheFrame(assert);
            LookFlatWhereTheHeightIsZero(assert);
            LookReadBudget(assert);
            LookDomeOfOneDrop(assert);
            LookLevels(assert);
            HelmetSpaceMovesWhatIsFixedOnTheHelmet(assert);
        }

        // Fine beads.

        private static void TileBeadsAppearInThresholdOrder(Action<bool, string> assert)
        {
            float[] first = new float[Thresholds.Length];
            float[] previous = new float[Thresholds.Length];
            for (int i = 0; i < first.Length; i++)
                first[i] = -1f;

            bool noneAtZero = true;
            bool steady = true;
            for (int step = 0; step <= 270; step++)
            {
                float wetness = step * 0.005f; // 0 .. 1.35
                float local = Look.LocalWetness(wetness, 0.5f); // patch 0.5: factor 1
                for (int i = 0; i < Thresholds.Length; i++)
                {
                    float there = Look.There(Thresholds[i], local, 0f, 0f);
                    if (step == 0 && there > 0f)
                        noneAtZero = false;
                    if (there > 0f && first[i] < 0f)
                        first[i] = wetness;
                    if (there < previous[i] - 1e-6f)
                        steady = false;
                    previous[i] = there;
                }
            }

            assert(noneAtZero, "VR2-TILE-IN: no bead may show at wetness 0.");
            assert(steady, "VR2-TILE-IN: a bead must not fade again while the wetness only rises.");
            bool allSeen = true;
            bool ascending = true;
            for (int i = 0; i < first.Length; i++)
            {
                if (first[i] < 0f)
                    allSeen = false;
                if (i > 0 && !(first[i] > first[i - 1]))
                    ascending = false;
            }

            assert(allSeen, "VR2-TILE-IN: every threshold from 0.05 to 0.95 must appear by wetness 1.35.");
            assert(ascending, "VR2-TILE-IN: beads must appear in ascending threshold order as the wetness rises.");

            float dryPatch = FirstWetnessSeen(0.5f, Look.LocalWetness(1f, 0f), 0f);
            float wetPatch = FirstWetnessSeen(0.5f, Look.LocalWetness(1f, 1f), 0f);
            assert(wetPatch < dryPatch,
                "VR2-TILE-IN: a bead must show sooner on a wetter patch of the glass (local wetness = wetness x (0.65 + 0.7 patch)).");
        }

        private static float FirstWetnessSeen(float threshold, float factor, float dryness)
        {
            for (int step = 0; step <= 2700; step++)
            {
                float wetness = step * 0.0005f;
                if (Look.There(threshold, wetness * factor, dryness, 0f) > 0f)
                    return wetness;
            }

            return float.MaxValue;
        }

        private static void TileBeadsLeaveInThresholdOrder(Action<bool, string> assert)
        {
            float local = Look.LocalWetness(1f, 1f); // the wettest glass: 1.35
            float[] gone = new float[Thresholds.Length];
            bool presentAtZero = true;
            bool steady = true;
            float[] previous = new float[Thresholds.Length];
            for (int i = 0; i < gone.Length; i++)
            {
                gone[i] = -1f;
                previous[i] = float.MaxValue;
            }

            for (int step = 0; step <= 200; step++)
            {
                float dryness = step * 0.005f; // 0 .. 1
                for (int i = 0; i < Thresholds.Length; i++)
                {
                    float there = Look.There(Thresholds[i], local, dryness, 0f);
                    if (step == 0 && !(there > 0f))
                        presentAtZero = false;
                    if (!(there > 0f) && gone[i] < 0f)
                        gone[i] = dryness;
                    if (there > previous[i] + 1e-6f)
                        steady = false;
                    previous[i] = there;
                }
            }

            assert(presentAtZero, "VR2-TILE-OUT: every threshold from 0.05 to 0.95 must show on the wettest glass at dryness 0.");
            assert(steady, "VR2-TILE-OUT: a bead must not return while the drying only rises.");
            bool allGone = true;
            bool ascending = true;
            for (int i = 0; i < gone.Length; i++)
            {
                if (gone[i] < 0f)
                    allGone = false;
                if (i > 0 && !(gone[i] > gone[i - 1]))
                    ascending = false;
                if (Look.There(Thresholds[i], local, 1f, 0f) != 0f)
                    allGone = false;
            }

            assert(allGone, "VR2-TILE-OUT: every bead must be gone at dryness 1.");
            assert(ascending, "VR2-TILE-OUT: beads must leave in ascending threshold order as the glass dries.");

            bool cut = true;
            foreach (float threshold in new[] { 0.985f, 0.99f, 1f })
                for (int step = 0; step <= 270; step++)
                    if (Look.There(threshold, step * 0.005f, 0f, 0f) != 0f)
                        cut = false;
            assert(cut, "VR2-TILE-OUT: a threshold of 0.985 or more must never show, whatever the wetness.");
            assert(Look.There(0.984f, local, 0f, 0f) > 0.99f, "VR2-TILE-OUT: a threshold just under the cut must show on the wettest glass.");
        }

        private static void TileAndPatchAreFixedOnTheHelmet(Action<bool, string> assert)
        {
            // The rule: the tile uv and the patch are functions of the helmet position (and the aspect) only. No time, gravity or
            // wind input exists to pass them, so the fine beads sit still on the glass and move only when the helmet does.

            // (a) Hand-computed numbers. TileUv = helmet position x (aspect, 1) / 0.55:
            //   (0.5, 0.5) at aspect 1.6  -> (0.8 / 0.55, 0.5 / 0.55)   = (1.4545455, 0.9090909)
            //   (0.25, 0.8) at aspect 1.78 -> (0.445 / 0.55, 0.8 / 0.55) = (0.8090909, 1.4545455)
            //   (1, 1) at aspect 1.6      -> (1.6 / 0.55, 1 / 0.55)     = (2.9090909, 1.8181818)
            // Patch = 0.5 + (sin(kx1 x + ky1 y + 0.7) + sin(kx2 x + ky2 y + 2.9) + sin(kx3 x + ky3 y + 4.4)) / 6, (x, y) = (hu aspect, hv),
            // k = 20 (cos, sin) of 15, 75, 135 degrees. At (0, 0): 0.5 + (sin 0.7 + sin 2.9 + sin 4.4) / 6
            //   = 0.5 + (0.6442177 + 0.2392493 - 0.9516021) / 6 = 0.4886442. The others were evaluated the same way in double precision:
            //   (0.5, 0.5) at 1.6 -> 0.3688366; (0.25, 0.8) at 1.78 -> 0.7902369; (1, 1) at 1.6 -> 0.3709397.
            float[] ahu = { 0.5f, 0.25f, 1f };
            float[] ahv = { 0.5f, 0.8f, 1f };
            float[] aaspect = { 1.6f, 1.78f, 1.6f };
            float[] wantTu = { 1.4545455f, 0.8090909f, 2.9090909f };
            float[] wantTv = { 0.9090909f, 1.4545455f, 1.8181818f };
            bool numbers = true;
            for (int i = 0; i < ahu.Length; i++)
            {
                Look.TileUv(ahu[i], ahv[i], aaspect[i], out float tu, out float tv);
                if (!Near(tu, wantTu[i], 1e-5f) || !Near(tv, wantTv[i], 1e-5f))
                    numbers = false;
            }

            float[] wantPatch = { 0.3688366f, 0.7902369f, 0.3709397f };
            for (int i = 0; i < wantPatch.Length; i++)
                if (!Near(Look.Patch(ahu[i], ahv[i], aaspect[i]), wantPatch[i], 1e-5f))
                    numbers = false;
            if (!Near(Look.Patch(0f, 0f, 1f), 0.4886442f, 1e-5f))
                numbers = false;
            assert(numbers, "VR2-TILE-FIXED: TileUv must be helmet position x (aspect, 1) / 0.55 and Patch the three sines, as computed by hand.");

            // (b) Fixed on the helmet: a bead put at helmet uv p (the tile holds it only around TileUv(p)) is drawn at screen p at rest,
            // at the screen uv that maps to p when the helmet is shifted and scaled, and no longer at the screen uv it had at rest.
            const float offU = 0.04f;
            const float offV = -0.03f;
            const float scale = 1.25f;
            const float aspect = 1.6f;
            float[] hus = { 0.6f, 0.3f, 0.75f, 0.45f };
            float[] hvs = { 0.4f, 0.3f, 0.55f, 0.2f }; // none near the fixed point of the shift (0.34, 0.62), where the bead would barely move
            bool atRest = true;
            bool followsHelmet = true;
            bool leftRest = true;
            Rgb ground = new Rgb(0.6f, 0.5f, 0.4f);
            Probe beadProbe = new Probe();
            beadProbe.FrameFn = (u, v) => ground;
            Uniforms rest = MakeUniforms(true, 1f, 0f, 1f / 256f);
            Uniforms shifted = rest;
            shifted.HelmetOffsetU = offU;
            shifted.HelmetOffsetV = offV;
            shifted.HelmetScale = scale;
            shifted.TileLod = Look.TileLod(shifted.StageHeight, shifted.HelmetScale);
            for (int i = 0; i < hus.Length; i++)
            {
                Look.TileUv(hus[i], hvs[i], aspect, out float bu, out float bv);
                beadProbe.TileFn = (tu, tv, lod) =>
                    (tu - bu) * (tu - bu) + (tv - bv) * (tv - bv) < 0.05f * 0.05f
                        ? new Rgb(1f, 0.7f, 0.5f) // a bead with a slope
                        : new Rgb(Look.TileFlat, Look.TileFlat, 1f); // dry
                float su = VisorHelmetSpaceModel.ScreenCoordinate(hus[i], offU, scale);
                float sv = VisorHelmetSpaceModel.ScreenCoordinate(hvs[i], offV, scale);

                if (!Differs(beadProbe.Run(rest, hus[i], hvs[i], out _), ground))
                    atRest = false;
                if (!Differs(beadProbe.Run(shifted, su, sv, out _), ground))
                    followsHelmet = false;
                if (Differs(beadProbe.Run(shifted, hus[i], hvs[i], out _), ground))
                    leftRest = false;
                if (Differs(beadProbe.Run(rest, su, sv, out _), ground))
                    leftRest = false;
            }

            assert(atRest, "VR2-TILE-FIXED: at rest a bead at helmet uv p must be drawn at screen uv p.");
            assert(followsHelmet, "VR2-TILE-FIXED: with the helmet shifted and scaled a bead at helmet uv p must be drawn at the screen uv that maps to p.");
            assert(leftRest, "VR2-TILE-FIXED: with the helmet shifted and scaled the screen pixel that showed the bead at rest must no longer show it.");

            Look.TileUv(0.55f, 0.55f, 1f, out float oneU, out float oneV);
            assert(Near(oneU, 1f, 1e-6f) && Near(oneV, 1f, 1e-6f),
                "VR2-TILE-FIXED: the tile must span 0.55 frame heights (helmet 0.55 at aspect 1 is tile uv 1).");

            // TileLod = max(0, log2(512 / (0.55 x stage height x helmet scale))): at 520 high 512 / 286 = 1.790 -> 0.8401287; at 260 high
            // 512 / 143 -> 1.8401287; at 1080 high or at scale 2 the tile is minified less than 1:1 -> 0; at scale 0.5, 512 / 143 -> 1.8401287.
            assert(Near(Look.TileLod(520f, 1f), 0.8401287f, 1e-5f) && Near(Look.TileLod(260f, 1f), 1.8401287f, 1e-5f)
                && Look.TileLod(1080f, 1f) == 0f && Look.TileLod(520f, 2f) == 0f && Near(Look.TileLod(520f, 0.5f), 1.8401287f, 1e-5f),
                "VR2-TILE-FIXED: the tile mip must be max(0, log2(512 / (0.55 x stage height x helmet scale))).");

            // The patch: no read, inside 0..1, mean near 0.5, patches about 0.2 across.
            float min = 1f;
            float max = 0f;
            double sum = 0.0;
            int count = 0;
            for (int ix = 0; ix < 400; ix++)
                for (int iy = 0; iy < 400; iy++)
                {
                    float p = Look.Patch(ix * 0.01f, iy * 0.01f, 1f);
                    if (p < min) min = p;
                    if (p > max) max = p;
                    sum += p;
                    count++;
                }

            assert(min >= 0f && max <= 1f, "VR2-TILE-FIXED: the patch must lie inside 0..1.");
            assert(min < 0.2f && max > 0.8f, "VR2-TILE-FIXED: the patch must use most of 0..1 (min " + min + ", max " + max + ").");
            assert(Math.Abs(sum / count - 0.5) < 0.02, "VR2-TILE-FIXED: the patch mean must be near 0.5 (got " + sum / count + ").");

            double spacingX = PatchCrossingSpacing(true);
            double spacingY = PatchCrossingSpacing(false);
            assert(spacingX > 0.12 && spacingX < 0.30 && spacingY > 0.12 && spacingY < 0.30,
                "VR2-TILE-FIXED: patches must be about 0.2 frame heights across (mean spacing along x " + spacingX + ", along y " + spacingY + ").");
        }

        private static double PatchCrossingSpacing(bool alongX)
        {
            int crossings = 0;
            float previous = 0f;
            const int steps = 4000; // 4 frame heights, 0.001 apart
            for (int i = 0; i < steps; i++)
            {
                float t = i * 0.001f;
                float p = alongX ? Look.Patch(t, 0.37f, 1f) : Look.Patch(0.37f, t, 1f);
                float sign = p - 0.5f;
                if (i > 0 && (sign > 0f) != (previous > 0f))
                    crossings++;
                previous = sign;
            }

            return crossings == 0 ? double.MaxValue : steps * 0.001 / crossings;
        }

        private static void TileLayerOffNeverReadsTheTile(Action<bool, string> assert)
        {
            assert(!Look.BeadLayerOn(0f, 0f) && !Look.BeadLayerOn(0f, 0.5f) && !Look.BeadLayerOn(0.5f, 1f) && !Look.BeadLayerOn(1f, 1f),
                "VR2-TILE-OFF: the layer must be off with no wetness and from full dryness.");
            assert(Look.BeadLayerOn(0.01f, 0f) && Look.BeadLayerOn(1f, 0.99f), "VR2-TILE-OFF: the layer must be on while wet and not yet dry.");

            Probe probe = new Probe();
            probe.TileFn = (tu, tv, lod) => new Rgb(1f, 1f, 0.5f); // a bead everywhere, were the tile read
            bool exact = true;
            bool twoReads = true;
            float[] wetnesses = { 0f, 0f, 0.5f, 1f };
            float[] drynesses = { 0f, 0.5f, 1f, 1f };
            for (int c = 0; c < wetnesses.Length; c++)
            {
                Uniforms f = MakeUniforms(Look.BeadLayerOn(wetnesses[c], drynesses[c]), wetnesses[c], drynesses[c], 1f / 256f);
                for (int i = 0; i < 20; i++)
                {
                    float u = 0.03f + i * 0.047f;
                    float v = 0.9f - i * 0.041f;
                    Rgb got = probe.Run(f, u, v, out int reads);
                    if (!f.LayerOn)
                    {
                        if (got.R != u || got.G != v || got.B != 0.5f)
                            exact = false;
                        if (reads != 2 || probe.Total != 2)
                            twoReads = false;
                    }
                }
            }

            assert(exact, "VR2-TILE-OFF: with the layer off and no water, the composite must return the frame bit for bit.");
            assert(twoReads, "VR2-TILE-OFF: with the layer off a dry pixel must cost 2 reads.");
            assert(probe.TileReads == 0, "VR2-TILE-OFF: with the layer off the composite must never call the tile read.");

            // The Rain row off: wetness 0 and dryness 0 give BeadLayerOn false, so the tile is never called, whatever it holds.
            Probe rowOff = new Probe();
            Rgb[] contents = { new Rgb(1f, 1f, 0.5f), new Rgb(0f, 0f, 0.1f), new Rgb(Look.TileFlat, Look.TileFlat, 1f), new Rgb(float.NaN, float.NaN, float.NaN) };
            bool offExact = true;
            bool offTwo = true;
            foreach (Rgb content in contents)
            {
                Rgb held = content;
                rowOff.TileFn = (tu, tv, lod) => held;
                Uniforms off = MakeUniforms(Look.BeadLayerOn(0f, 0f), 0f, 0f, 1f / 256f);
                for (int i = 0; i < 10; i++)
                {
                    float u = 0.05f + i * 0.09f;
                    float v = 0.95f - i * 0.083f;
                    Rgb got = rowOff.Run(off, u, v, out int reads);
                    if (got.R != u || got.G != v || got.B != 0.5f)
                        offExact = false;
                    if (reads != 2 || rowOff.Total != 2)
                        offTwo = false;
                }
            }

            assert(!Look.BeadLayerOn(0f, 0f), "VR2-TILE-OFF: wetness 0 and dryness 0 (the Rain row off) must switch the bead layer off.");
            assert(rowOff.TileReads == 0, "VR2-TILE-OFF: with the Rain row off the tile read must never be called, whatever the tile holds.");
            assert(offExact && offTwo, "VR2-TILE-OFF: with the Rain row off the composite must return the frame bit for bit with 2 reads.");
        }

        private static void TileWaterWipesTheBead(Action<bool, string> assert)
        {
            float local = Look.LocalWetness(1f, 1f);
            float wipe = 1f / 14f;
            assert(Look.There(0.5f, local, 0f, 0f) > 0.99f, "VR2-TILE-WIPE: a bead on dry-height glass must show.");
            assert(Look.There(0.5f, local, 0f, wipe * 1.001f) == 0f, "VR2-TILE-WIPE: water 1/14 high must remove the bead.");
            assert(Look.There(0.5f, local, 0f, 0.5f) == 0f && Look.There(0.5f, local, 0f, 1f) == 0f,
                "VR2-TILE-WIPE: higher water must keep the bead removed.");
            float low = Look.There(0.5f, local, 0f, wipe * 0.5f);
            assert(low > 0.4f && low < 0.6f, "VR2-TILE-WIPE: water half of 1/14 high must take about half of the bead (got " + low + ").");
            bool falling = true;
            float previous = 2f;
            for (int i = 0; i <= 100; i++)
            {
                float there = Look.There(0.5f, local, 0f, i * 0.001f);
                if (there > previous)
                    falling = false;
                previous = there;
            }

            assert(falling, "VR2-TILE-WIPE: a bead must fade as the water over it rises.");
        }

        // The look of a pixel.

        private static void LookIdentityWithoutWater(Action<bool, string> assert)
        {
            Probe probe = new Probe(); // frame (u, v, 0.5), no rim, height 0
            bool exact = true;
            bool threeReads = true;
            Rgb[] tiles = { new Rgb(Look.TileFlat, Look.TileFlat, 1f), new Rgb(0.8f, 0.2f, 0.5f), new Rgb(0.8f, 0.2f, 0.984f) };
            float[] wetnesses = { 1f, 0f, 0.01f }; // a dry texel; a bead texel with no wetness; a bead whose wetness is below its threshold
            for (int c = 0; c < tiles.Length; c++)
            {
                Rgb tile = tiles[c];
                probe.TileFn = (tu, tv, lod) => tile;
                Uniforms f = MakeUniforms(true, wetnesses[c], 0f, 1f / 256f);
                for (int i = 0; i < 20; i++)
                {
                    float u = 0.02f + i * 0.049f;
                    float v = 0.97f - i * 0.043f;
                    Rgb got = probe.Run(f, u, v, out int reads);
                    if (got.R != u || got.G != v || got.B != 0.5f)
                        exact = false;
                    if (reads != 3 || probe.Total != 3)
                        threeReads = false;
                }
            }

            assert(exact, "VR2-LOOK-IDENTITY: with no water and the layer on, the composite must return the frame bit for bit.");
            assert(threeReads, "VR2-LOOK-IDENTITY: a pixel between beads must cost 3 reads.");
        }

        private static void LookBendFollowsSlopeAndHeight(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            const float slopeU = 1f;
            const float slopeV = 0.5f;
            Uniforms f = MakeUniforms(true, 0.5f, 0f, texel);
            Probe probe = new Probe();
            float[] shift = new float[2];
            float[] levels = { 0.6f, 0.15f };
            for (int c = 0; c < levels.Length; c++)
            {
                float level = levels[c];
                probe.HeightFn = (hu, hv) => level + slopeU * (hu - 0.5f) + slopeV * (hv - 0.5f);
                Rgb got = probe.Run(f, 0.5f, 0.5f, out int reads);

                double gx = slopeU * texel;
                double gy = slopeV * texel;
                double nx = -gx * 3.0;
                double ny = -gy * 3.0;
                double inv = 1.0 / Math.Sqrt(nx * nx + ny * ny + 1.0);
                nx *= inv;
                ny *= inv;
                double grip = Math.Min(1.0, level / 0.6);
                double expectU = 0.5 - nx * grip * 0.2 / f.Aspect;
                double expectV = 0.5 - ny * grip * 0.2;
                assert(reads == 10 && probe.Total == 10, "VR2-LOOK-BEND: a sloped drop must cost 10 reads (got " + reads + ").");
                assert(Math.Abs(probe.FrameU[1] - expectU) < 1e-4 && Math.Abs(probe.FrameV[1] - expectV) < 1e-4,
                    "VR2-LOOK-BEND: the bent read at level " + level + " must be uv - bend x 0.2 (expected " + expectU + ", " + expectV
                    + "; got " + probe.FrameU[1] + ", " + probe.FrameV[1] + ").");
                shift[c] = (float)Math.Sqrt((probe.FrameU[1] - 0.5) * (probe.FrameU[1] - 0.5) * f.Aspect * f.Aspect
                    + (probe.FrameV[1] - 0.5) * (probe.FrameV[1] - 0.5));

                bool neighbours = Near(probe.HeightU[1], probe.HeightU[0] + texel, 1e-6f) && Near(probe.HeightV[1], probe.HeightV[0], 1e-6f)
                    && Near(probe.HeightU[2], probe.HeightU[0] - texel, 1e-6f) && Near(probe.HeightV[2], probe.HeightV[0], 1e-6f)
                    && Near(probe.HeightU[3], probe.HeightU[0], 1e-6f) && Near(probe.HeightV[3], probe.HeightV[0] + texel, 1e-6f)
                    && Near(probe.HeightU[4], probe.HeightU[0], 1e-6f) && Near(probe.HeightV[4], probe.HeightV[0] - texel, 1e-6f);
                assert(neighbours, "VR2-LOOK-BEND: the slope must read the four height neighbours one height texel apart in helmet uv.");
                assert(got.R != 0.5f || got.G != 0.5f, "VR2-LOOK-BEND: a drop must change the pixel.");
            }

            assert(shift[1] < shift[0] * 0.3f && shift[1] > 0f,
                "VR2-LOOK-BEND: low water must bend less than high water of the same slope (low " + shift[1] + ", high " + shift[0] + ").");
        }

        private static void LookTurnNeverReadsTheHelmet(Action<bool, string> assert)
        {
            // Helmet on the right (u > 0.5), scene on the left. The slope pushes the bent read toward the helmet.
            const float texel = 0.125f;
            const float slope = 16f / 3f; // raw n.x = -slope x texel x 3 = -2
            Uniforms f = MakeUniforms(true, 0.5f, 0f, texel);
            Rgb helmet = new Rgb(1f, 0f, 1f);
            Probe probe = new Probe();
            probe.RimFn = (u, v) => u > 0.5f ? 1f : 0f;
            probe.FrameFn = (u, v) => u > 0.5f ? helmet : new Rgb(u, 0.5f, 0.5f);
            probe.HeightFn = (hu, hv) => 0.6f + slope * (hu - 0.45f);

            int turned = 0;
            bool neverHelmet = true;
            bool rightSide = true;
            bool colour = true;
            for (int i = 0; i < 20; i++)
            {
                float u = 0.40f + i * 0.005f; // 0.40 .. 0.495
                Rgb got = probe.Run(f, u, 0.5f, out int reads);
                double h = 0.6 + slope * (u - 0.45);
                double nx = -2.0 / Math.Sqrt(5.0); // the height rises with u, so n.x is negative: raw n = (-2, 0) over its length
                double offset = nx * Math.Min(1.0, h / 0.6) * 0.2 / f.Aspect; // negative: the unturned read lands at u - offset > u
                bool wouldHitHelmet = u - offset > 0.5;
                double expect = wouldHitHelmet ? u + offset : u - offset;
                if (wouldHitHelmet)
                    turned++;
                if (probe.FrameU[1] >= 0.5f)
                    neverHelmet = false;
                if (Math.Abs(probe.FrameU[1] - expect) > 1e-4)
                    rightSide = false;
                if (got.G < 0.2f)
                    colour = false;
                if (reads != 10)
                    rightSide = false;
            }

            assert(turned >= 5, "VR2-LOOK-TURN: the fixture must push at least 5 pixels' bent reads onto the helmet (got " + turned + ").");
            assert(neverHelmet, "VR2-LOOK-TURN: the bent read must never land on the helmet.");
            assert(rightSide, "VR2-LOOK-TURN: where the bent read would land on the rim it must come from the other side (u + offset), elsewhere from u - offset.");
            assert(colour, "VR2-LOOK-TURN: the output must never contain the helmet colour.");
        }

        private static void LookRingDarkensTheSideAwayFromTheKey(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            Uniforms f = MakeUniforms(true, 0.5f, 0f, texel);
            Rgb ground = new Rgb(0.8f, 0.8f, 0.8f);
            Probe probe = new Probe();
            probe.FrameFn = (u, v) => ground;

            // Flat water: no slope, no ring: the frame exactly.
            probe.HeightFn = (hu, hv) => 0.6f;
            Rgb flat = probe.Run(f, 0.5f, 0.5f, out _);
            assert(flat.R == 0.8f && flat.G == 0.8f && flat.B == 0.8f, "VR2-LOOK-RING: flat water must leave no ring.");

            // The key light's direction across the screen. A large drop's slope of steepness g leans its lit normal along
            // (dirX, dirY): the height falls that way, so the four-neighbour slope is g x texel x 3 along it.
            double keyAcross = Math.Sqrt((double)KeyX * KeyX + (double)KeyY * KeyY);
            double towardX = KeyX / keyAcross;
            double towardY = KeyY / keyAcross;
            Look.ScalarRead Slope(double g, double dirX, double dirY) =>
                (hu, hv) => (float)(0.6 - g * ((hu - 0.5) * dirX + (hv - 0.5) * dirY));

            // A slope facing straight away from the key, steepening: no glint, no rim light, the dark ring in full:
            // out = ground x (1 - 0.35 x smoothstep(0.62, 0.97, |lit|)).
            double previousRing = -1.0;
            bool rising = true;
            bool matches = true;
            for (int i = 0; i <= 30; i++)
            {
                probe.HeightFn = Slope(i * 0.2, -towardX, -towardY);
                Rgb got = probe.Run(f, 0.5f, 0.5f, out _);
                double nx = i * 0.2 * texel * 3.0;
                nx /= Math.Sqrt(nx * nx + 1.0);
                double steep = Math.Min(nx * 2.5, 0.999);
                double ring = 0.35 * Smooth(0.62, 0.97, steep);
                double ringSeen = 1.0 - got.R / 0.8;
                if (Math.Abs(ringSeen - ring) > 1e-4)
                    matches = false;
                if (ringSeen < previousRing - 1e-6)
                    rising = false;
                previousRing = ringSeen;
            }

            assert(matches, "VR2-LOOK-RING: on the side away from the key the ring must be smoothstep(0.62, 0.97, |lit|) x 0.35 of the bent colour, with no light.");
            assert(rising, "VR2-LOOK-RING: the ring must not lighten as the slope steepens.");
            assert(Math.Abs(previousRing - 0.35) < 1e-4, "VR2-LOOK-RING: the ring must reach 0.35 on a steep slope facing away from the key (got " + previousRing + ").");

            // The same steep slope (|lit| capped at 0.999, so smoothstep 1) facing sideways: 0.3 of the ring and no rim
            // light; facing the key: 0.3 of the ring, and the rim light brightens the bent colour by 0.5, plus the glint.
            const double steepest = 0.999;
            double litZ = Math.Sqrt(1.0 - steepest * steepest);
            double glintToward = Math.Pow(steepest * keyAcross + litZ * KeyZ, 48.0) * (0.12 + 1.0);
            probe.HeightFn = Slope(6.0, -towardY, towardX);
            Rgb sideways = probe.Run(f, 0.5f, 0.5f, out _);
            probe.HeightFn = Slope(6.0, towardX, towardY);
            Rgb toward = probe.Run(f, 0.5f, 0.5f, out _);
            probe.HeightFn = Slope(6.0, -towardX, -towardY);
            Rgb away = probe.Run(f, 0.5f, 0.5f, out _);
            assert(Math.Abs(sideways.R - 0.8 * (1.0 - 0.35 * 0.3)) < 1e-4,
                "VR2-LOOK-RING: a steep slope facing across the key must keep only 0.3 of the ring and get no rim light (got " + sideways.R + ", want " + 0.8 * (1.0 - 0.35 * 0.3) + ").");
            assert(Math.Abs(toward.R - (0.8 * (1.0 - 0.35 * 0.3) + 0.8 * 0.5 + glintToward)) < 1e-4,
                "VR2-LOOK-RING: a steep slope facing the key must keep 0.3 of the ring and show the bent colour 0.5 brighter, plus its glint (got " + toward.R + ").");

            // A large drop is a lens lit from one side, never a uniform dark ring: steep, it is brighter than what is behind
            // it on the side facing the key and darkest on the side away from it, and the light is a modest step.
            assert(toward.R > 0.8f && away.R < sideways.R && sideways.R < 0.8f && toward.R - glintToward <= 0.8 * 1.5 + 1e-4,
                "VR2-LOOK-RING: a steep large drop must be lit above the ground on the side facing the key (at most 1.5 x it), and dark only away from it (toward " + toward.R + ", sideways " + sideways.R + ", away " + away.R + ").");

            // In the dark the rim light still shows its floor: over black, the side facing the key is 0.08 x 0.5 bright.
            probe.FrameFn = (u, v) => new Rgb(0f, 0f, 0f);
            probe.HeightFn = Slope(6.0, towardX, towardY);
            Rgb dark = probe.Run(f, 0.5f, 0.5f, out _);
            double glintDark = Math.Pow(steepest * keyAcross + litZ * KeyZ, 48.0) * 0.12;
            assert(Math.Abs(dark.R - (0.08 * 0.5 + glintDark)) < 1e-4,
                "VR2-LOOK-RING: over black a steep slope facing the key must show the rim light's floor, 0.08 x 0.5, plus its glint (got " + dark.R + ").");
            probe.FrameFn = (u, v) => ground;

            // A fine bead alone, facing straight away from the key: its ring is 0.85 of a large drop's.
            probe.HeightFn = (hu, hv) => 0f;
            float awayR = (float)(Look.TileFlat - 0.5 * 0.996 * towardX);
            float awayG = (float)(Look.TileFlat - 0.5 * 0.996 * towardY);
            probe.TileFn = (tu, tv, lod) => new Rgb(awayR, awayG, 0.5f);
            Rgb bead = probe.Run(MakeUniforms(true, 1f, 0f, texel), 0.5f, 0.5f, out int beadReads);
            double beadRing = 1.0 - bead.R / 0.8;
            assert(beadReads == 6, "VR2-LOOK-RING: a fine bead alone must cost 6 reads.");
            assert(Math.Abs(beadRing - 0.35 * 0.85) < 1e-4, "VR2-LOOK-RING: a fine bead's ring must be 0.85 of a large drop's (got " + beadRing + ").");
        }

        private static void LookGlintFollowsTheKeyLight(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            const float m = 0.9f; // lit slope length from the tile
            Uniforms bead = MakeUniforms(true, 1f, 0f, texel);
            Probe probe = new Probe();
            probe.HeightFn = (hu, hv) => 0f;
            double kx = KeyX;
            double ky = KeyY;
            double kz = KeyZ;
            double keyAcross = Math.Sqrt(kx * kx + ky * ky);
            double shape = Smooth(0.62, 0.97, m) * (1.0 - 0.15); // a fine bead's share of the ring and the rim light at |lit| m

            // Around the circle at a fixed steepness on black ground: the glint (its floor 0.12) and the rim light (its
            // floor 0.08 x 0.5, by how much the slope faces the key) both peak toward the key light's x-y direction.
            probe.FrameFn = (u, v) => new Rgb(0f, 0f, 0f);
            double best = -1.0;
            double bestAngle = 0.0;
            bool matches = true;
            for (int i = 0; i < 720; i++)
            {
                double angle = i * 0.5 * Math.PI / 180.0;
                float tr = (float)(Look.TileFlat + 0.5 * m * Math.Cos(angle));
                float tg = (float)(Look.TileFlat + 0.5 * m * Math.Sin(angle));
                probe.TileFn = (tu, tv, lod) => new Rgb(tr, tg, 0.5f);
                Rgb got = probe.Run(bead, 0.5f, 0.5f, out _);
                double lx = Look.TileSlope(tr);
                double ly = Look.TileSlope(tg);
                double steep = Math.Sqrt(lx * lx + ly * ly);
                double dot = Math.Max(0.0, Math.Min(1.0, lx * kx + ly * ky + Math.Sqrt(1.0 - steep * steep) * kz));
                double side = (lx * kx + ly * ky) / (steep * keyAcross);
                double expect = Math.Pow(dot, 48.0) * 0.12 * Math.Min(1.0, steep * 6.0) + 0.08 * 0.5 * shape * Math.Max(0.0, side);
                if (Math.Abs(got.R - expect) > 1e-4)
                    matches = false;
                if (got.R > best)
                {
                    best = got.R;
                    bestAngle = i * 0.5;
                }
            }

            double keyAngle = Math.Atan2(ky, kx) * 180.0 / Math.PI;
            assert(Math.Abs(bestAngle - keyAngle) <= 1.5, "VR2-LOOK-GLINT: the glint and the rim light must be highest toward the key light (at " + bestAngle + " deg, key at " + keyAngle + ").");
            assert(matches, "VR2-LOOK-GLINT: on black ground a bead must show dot(lit, key)^48 x 0.12 x saturate(|lit| x 6) plus the rim light's floor 0.08 x 0.5 x its ring share x saturate(how much it faces the key).");
            assert(best > 0.0 && best < 0.12 + 0.04 * shape, "VR2-LOOK-GLINT: the floors (0.12 for the glint, 0.08 x 0.5 for the rim light) must bound a bead on black ground (peak " + best + ").");

            // The glint scales with the bent luminance: at the key's direction, grey 0.1 against grey 0.25, less what the
            // ring keeps (0.3 of it, facing the key) and the rim light (the grey 0.5 brighter by its ring share).
            float peakR = (float)(Look.TileFlat + 0.5 * m * Math.Cos(keyAngle * Math.PI / 180.0));
            float peakG = (float)(Look.TileFlat + 0.5 * m * Math.Sin(keyAngle * Math.PI / 180.0));
            probe.TileFn = (tu, tv, lod) => new Rgb(peakR, peakG, 0.5f);
            double ringAt = 0.35 * shape * 0.3;
            double[] glint = new double[2];
            float[] greys = { 0.1f, 0.25f };
            for (int c = 0; c < 2; c++)
            {
                float grey = greys[c];
                probe.FrameFn = (u, v) => new Rgb(grey, grey, grey);
                Rgb got = probe.Run(bead, 0.5f, 0.5f, out _);
                glint[c] = got.R - grey * (1.0 - ringAt) - Math.Max(grey, 0.08) * 0.5 * shape;
            }

            double wantRatio = (0.12 + 0.75) / (0.12 + 0.3);
            assert(Math.Abs(glint[1] / glint[0] - wantRatio) < 0.01 * wantRatio,
                "VR2-LOOK-GLINT: the glint must scale with (0.12 + saturate(3 x luminance)) of the bent colour (ratio " + glint[1] / glint[0] + ", want " + wantRatio + ").");

            // Flat water: no glint at all, whatever the ground.
            Uniforms drop = MakeUniforms(true, 0.5f, 0f, texel);
            probe.HeightFn = (hu, hv) => 0.6f;
            bool flat = true;
            foreach (float grey in new[] { 0f, 0.3f, 1f })
            {
                float g = grey;
                probe.FrameFn = (u, v) => new Rgb(g, g, g);
                Rgb got = probe.Run(drop, 0.5f, 0.5f, out _);
                if (got.R != g || got.G != g || got.B != g)
                    flat = false;
            }

            assert(flat, "VR2-LOOK-GLINT: flat water must show no glint.");
        }

        private static void LookRimKeepsTheFrame(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            Probe probe = new Probe();
            probe.RimFn = (u, v) => 1f;
            bool exact = true;

            probe.HeightFn = (hu, hv) => 0.6f + 2f * (hu - 0.5f) + 1f * (hv - 0.5f); // a sloped drop
            Rgb drop = probe.Run(MakeUniforms(true, 0.5f, 0f, texel), 0.37f, 0.61f, out int dropReads);
            if (drop.R != 0.37f || drop.G != 0.61f || drop.B != 0.5f)
                exact = false;

            probe.HeightFn = (hu, hv) => 0f;
            probe.TileFn = (tu, tv, lod) => new Rgb(1f, 0.2f, 0.5f);
            Rgb bead = probe.Run(MakeUniforms(true, 1f, 0f, texel), 0.42f, 0.13f, out int beadReads);
            if (bead.R != 0.42f || bead.G != 0.13f || bead.B != 0.5f)
                exact = false;

            assert(dropReads == 10 && beadReads == 6, "VR2-LOOK-RIM: under a full rim the composite must still make its reads (drop 10, bead 6; got " + dropReads + ", " + beadReads + ").");
            assert(exact, "VR2-LOOK-RIM: with the rim at 1 the output must be the frame exactly, on a drop and on a bead.");
        }

        private static void LookClampKeepsBentReadsOnTheFrame(Action<bool, string> assert)
        {
            // A frame 100 x 100 texels: the first and last texel centres are 0.005 and 0.995.
            Uniforms f = MakeUniforms(true, 1f, 0f, 0.125f);
            f.FrameTexelU = 0.01f;
            f.FrameTexelV = 0.01f;
            Probe probe = new Probe();
            probe.HeightFn = (hu, hv) => 0f;
            // A bead whose tile slope is +/-1 in one axis (about +/-0.18 bend, 0.02 uv of offset).
            Rgb[] tiles = { new Rgb(0f, Look.TileFlat, 0.5f), new Rgb(1f, Look.TileFlat, 0.5f), new Rgb(Look.TileFlat, 0f, 0.5f), new Rgb(Look.TileFlat, 1f, 0.5f) };
            // Edge pixels (texel centres) whose bend points off the frame: right, left, top, bottom.
            float[] us = { 0.995f, 0.005f, 0.5f, 0.5f };
            float[] vs = { 0.5f, 0.5f, 0.995f, 0.005f };
            float[] wantU = { 0.995f, 0.005f, 0.5f, 0.5f };
            float[] wantV = { 0.5f, 0.5f, 0.995f, 0.005f };
            bool clamped = true;
            bool inside = true;
            for (int i = 0; i < 4; i++)
            {
                Rgb tile = tiles[i];
                probe.TileFn = (tu, tv, lod) => tile;
                probe.Run(f, us[i], vs[i], out int reads);
                const float lo = 0.005f - 1e-6f;
                const float hi = 0.995f + 1e-6f;
                bool within = probe.RimU >= lo && probe.RimU <= hi && probe.RimV >= lo && probe.RimV <= hi
                    && probe.FrameU[1] >= lo && probe.FrameU[1] <= hi && probe.FrameV[1] >= lo && probe.FrameV[1] <= hi;
                if (!within || reads != 6)
                    inside = false;
                if (!Near(probe.FrameU[1], wantU[i], 1e-6f) || !Near(probe.FrameV[1], wantV[i], 1e-6f)
                    || !Near(probe.RimU, wantU[i], 1e-6f) || !Near(probe.RimV, wantV[i], 1e-6f))
                    clamped = false;
            }

            assert(inside, "VR2-LOOK-CLAMP: a bent read must never leave the frame's texel centres (0.5 texel .. 1 - 0.5 texel) and a bead must cost 6 reads.");
            assert(clamped, "VR2-LOOK-CLAMP: a bead at the frame edge whose bend points off the frame must read the edge texel centre with both the rim and the frame read.");

            // An inside bead is not moved by the clamp: the read is the plain uv - offset.
            probe.TileFn = (tu, tv, lod) => tiles[1];
            probe.Run(f, 0.5f, 0.5f, out _);
            assert(probe.FrameU[1] < 0.5f - 0.01f && Near(probe.FrameV[1], 0.5f, 1e-6f), "VR2-LOOK-CLAMP: a read that stays on the frame must not be moved.");
        }

        private static void LookFlatWhereTheHeightIsZero(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            Uniforms f = MakeUniforms(true, 1f, 0f, texel);
            Probe probe = new Probe();
            probe.TileFn = (tu, tv, lod) => new Rgb(0.8f, 0.3f, 0.5f); // a bead with a slope
            probe.HeightFn = (hu, hv) => 0f;
            Rgb alone = probe.Run(f, 0.5f, 0.5f, out int aloneReads);

            // Water on every neighbour texel but none at the pixel itself: the rule says the height normal is 0.
            probe.HeightFn = (hu, hv) => Math.Abs(hu - 0.5f) < 1e-4f && Math.Abs(hv - 0.5f) < 1e-4f ? 0f : 0.6f;
            Rgb beside = probe.Run(f, 0.5f, 0.5f, out int besideReads);
            bool same = beside.R == alone.R && beside.G == alone.G && beside.B == alone.B;
            assert(besideReads == 6 && probe.HeightReads == 1 && aloneReads == 6,
                "VR2-LOOK-FLAT: a fine-bead pixel with no water at the pixel must cost 6 reads and read the height once, even beside a drop (got "
                + besideReads + " reads, " + probe.HeightReads + " height reads).");
            assert(same, "VR2-LOOK-FLAT: where the height at the pixel is 0 the height normal must be 0: a bead beside a drop's edge is lit and bent by the tile alone.");

            // The same pixel with water at it does read the neighbours.
            probe.HeightFn = (hu, hv) => 0.6f;
            probe.Run(f, 0.5f, 0.5f, out int wet);
            assert(wet == 10 && probe.HeightReads == 5, "VR2-LOOK-FLAT: with water at the pixel the four neighbours must be read (10 reads).");
        }

        private static void LookReadBudget(Action<bool, string> assert)
        {
            const float texel = 0.125f;
            Probe probe = new Probe();
            Rgb dryTexel = new Rgb(Look.TileFlat, Look.TileFlat, 1f);
            int[] counts = new int[6];
            int[] seen = new int[6];

            probe.TileFn = (tu, tv, lod) => dryTexel;
            probe.Run(MakeUniforms(false, 0f, 0f, texel), 0.5f, 0.5f, out counts[0]);
            seen[0] = probe.Total;

            probe.Run(MakeUniforms(true, 0.5f, 0f, texel), 0.5f, 0.5f, out counts[1]);
            seen[1] = probe.Total;

            probe.TileFn = (tu, tv, lod) => new Rgb(0.7f, 0.3f, 0.5f);
            probe.Run(MakeUniforms(true, 1f, 0f, texel), 0.5f, 0.5f, out counts[2]);
            seen[2] = probe.Total;

            probe.HeightFn = (hu, hv) => 0.6f + 1f * (hu - 0.5f);
            probe.Run(MakeUniforms(true, 1f, 0f, texel), 0.5f, 0.5f, out counts[3]);
            seen[3] = probe.Total;

            probe.Run(MakeUniforms(false, 0f, 0f, texel), 0.5f, 0.5f, out counts[4]);
            seen[4] = probe.Total;

            // The Rain row off: wetness 0 and dryness 0, so the layer is off by BeadLayerOn and the tile holds beads that are never read.
            probe.HeightFn = (hu, hv) => 0f;
            probe.Run(MakeUniforms(Look.BeadLayerOn(0f, 0f), 0f, 0f, texel), 0.5f, 0.5f, out counts[5]);
            seen[5] = probe.Total;

            assert(counts[0] == 2 && seen[0] == 2, "VR2-LOOK-READS: dry glass with the layer off must cost 2 reads (got " + counts[0] + ").");
            assert(counts[1] == 3 && seen[1] == 3, "VR2-LOOK-READS: a pixel between beads must cost 3 reads (got " + counts[1] + ").");
            assert(counts[2] == 6 && seen[2] == 6, "VR2-LOOK-READS: a fine bead without a drop must cost 6 reads (got " + counts[2] + ").");
            assert(counts[3] == 10 && seen[3] == 10, "VR2-LOOK-READS: a drop must cost 10 reads (got " + counts[3] + ").");
            assert(counts[4] == 9 && seen[4] == 9 && probe.TileReads == 3,
                "VR2-LOOK-READS: a drop with the layer off must cost 9 reads and never read the tile (got " + counts[4] + ", tile reads " + probe.TileReads + " of the 3 layer-on cases).");
            assert(counts[5] == 2 && seen[5] == 2 && probe.TileReads == 3,
                "VR2-LOOK-READS: with the Rain row off (wetness 0, dryness 0) a pixel must cost 2 reads and never read the tile, whatever it holds (got "
                + counts[5] + ", tile reads " + probe.TileReads + ").");
        }

        private static void LookDomeOfOneDrop(Action<bool, string> assert)
        {
            const float radius = 0.02f;
            const float height = 0.8f;
            float[] seeds = { 0.3f, 17.7f, 55.5f, 99.9f };
            float[] angles = { -HalfPi, 0.7f, 2.5f, -2.9f };
            float[] stretches = { 1f, 2.2f };
            float[] sags = { 0f, 0.07f };

            bool peak = true;
            bool outside = true;
            bool bounded = true;
            bool trigFree = true;
            bool mock = true;
            float worstTrig = 0f;
            foreach (float seed in seeds)
            {
                Look.SeedTerms(seed, out float s1, out float c1, out float s2, out float c2);
                foreach (float angle in angles)
                {
                    float dirX = MathF.Cos(angle);
                    float dirY = MathF.Sin(angle);
                    foreach (float stretch in stretches)
                    foreach (float sag in sags)
                    {
                        if (Look.DropHeight(0f, 0f, radius, height, angle, stretch, seed, sag) != height
                            || Look.DropHeightTrigFree(0f, 0f, radius, height, dirX, dirY, stretch, sag, s1, c1, s2, c2) != height)
                            peak = false;

                        for (int ring = 1; ring <= 40; ring++)
                            for (int k = 0; k < 24; k++)
                            {
                                float phi = k * (2f * MathF.PI / 24f) + 0.05f;
                                float dist = ring * 0.05f * radius * (stretch > 1.5f ? 1.5f : 1f);
                                float dx = dist * MathF.Cos(phi);
                                float dy = dist * MathF.Sin(phi);
                                float atan2Form = Look.DropHeight(dx, dy, radius, height, angle, stretch, seed, sag);
                                float free = Look.DropHeightTrigFree(dx, dy, radius, height, dirX, dirY, stretch, sag, s1, c1, s2, c2);
                                if (atan2Form < 0f || atan2Form > height)
                                    bounded = false;
                                if (atan2Form > 0.1f * height)
                                {
                                    worstTrig = MathF.Max(worstTrig, MathF.Abs(atan2Form - free));
                                    if (MathF.Abs(atan2Form - free) > 1e-5f)
                                        trigFree = false;
                                    double want = MockDome(dx, dy, radius, height, dirX, dirY, stretch, seed, sag);
                                    if (Math.Abs(want - atan2Form) > 3e-5)
                                        mock = false;
                                }
                            }

                        // 1.25 radii out in every direction (1.25 x stretch for the part behind a run): beyond the widest outline.
                        for (int k = 0; k < 24; k++)
                        {
                            float phi = k * (2f * MathF.PI / 24f) + 0.1f;
                            float dist = 1.25f * radius * stretch;
                            if (Look.DropHeight(dist * MathF.Cos(phi), dist * MathF.Sin(phi), radius, height, angle, stretch, seed, sag) != 0f
                                || Look.DropHeightTrigFree(dist * MathF.Cos(phi), dist * MathF.Sin(phi), radius, height, dirX, dirY, stretch, sag, s1, c1, s2, c2) != 0f)
                                outside = false;
                        }
                    }
                }
            }

            assert(peak, "VR2-LOOK-DOME: the peak at the centre must equal Height.");
            assert(bounded, "VR2-LOOK-DOME: the dome must stay within 0..Height.");
            assert(outside, "VR2-LOOK-DOME: the dome must be 0 outside its outline.");
            assert(trigFree, "VR2-LOOK-DOME: the trig-free form must equal the atan2 form within 1e-5 (worst " + worstTrig + ").");
            assert(mock, "VR2-LOOK-DOME: the dome must match the mock's pixel-space rule (y down) at the same drop.");

            // Resting sag: the fuller half is the lower half on screen (a drop at rest points straight down).
            bool lowerFuller = true;
            bool upperLeaner = true;
            foreach (float seed in seeds)
            {
                for (int k = -2; k <= 2; k++)
                {
                    float spread = k * 0.5f; // 0, +-0.5, +-1 rad from straight down
                    float below = Look.DropHeight(0.7f * radius * MathF.Sin(spread), -0.7f * radius * MathF.Cos(spread), radius, height, -HalfPi, 1f, seed, 0.07f);
                    float belowNo = Look.DropHeight(0.7f * radius * MathF.Sin(spread), -0.7f * radius * MathF.Cos(spread), radius, height, -HalfPi, 1f, seed, 0f);
                    float above = Look.DropHeight(0.7f * radius * MathF.Sin(spread), 0.7f * radius * MathF.Cos(spread), radius, height, -HalfPi, 1f, seed, 0.07f);
                    float aboveNo = Look.DropHeight(0.7f * radius * MathF.Sin(spread), 0.7f * radius * MathF.Cos(spread), radius, height, -HalfPi, 1f, seed, 0f);
                    if (!(below > belowNo))
                        lowerFuller = false;
                    if (!(above < aboveNo))
                        upperLeaner = false;
                }
            }

            assert(lowerFuller, "VR2-LOOK-DOME: a resting drop's sag must make the LOWER half on screen fuller.");
            assert(upperLeaner, "VR2-LOOK-DOME: a resting drop's sag must make the UPPER half on screen leaner.");

            // A run pointing down, tail 2: drawn out behind (above), not ahead (below).
            bool ahead = true;
            bool behind = true;
            bool behindReach = true;
            foreach (float seed in seeds)
            {
                float straight = Look.DropHeight(0f, -0.7f * radius, radius, height, -HalfPi, 1f, seed, 0f);
                float tailed = Look.DropHeight(0f, -0.7f * radius, radius, height, -HalfPi, 2f, seed, 0f);
                if (straight != tailed)
                    ahead = false;
                if (!(Look.DropHeight(0f, 0.7f * radius, radius, height, -HalfPi, 2f, seed, 0f)
                    > Look.DropHeight(0f, 0.7f * radius, radius, height, -HalfPi, 1f, seed, 0f)))
                    behind = false;
                if (!(Look.DropHeight(0f, 1.25f * radius, radius, height, -HalfPi, 2f, seed, 0f) > 0f)
                    || Look.DropHeight(0f, -1.25f * radius, radius, height, -HalfPi, 2f, seed, 0f) != 0f
                    || Look.DropHeight(0f, 2.5f * radius, radius, height, -HalfPi, 2f, seed, 0f) != 0f)
                    behindReach = false;
            }

            assert(ahead, "VR2-LOOK-DOME: a run's dome ahead of it must be the same as without the tail.");
            assert(behind, "VR2-LOOK-DOME: a run's dome behind it must be drawn out by its stretch.");
            assert(behindReach, "VR2-LOOK-DOME: a run must reach past 1.25 radii behind (up to its stretch) and not ahead.");

            // The trail capsule.
            float mid = Look.TrailHeight(0.05f, 0.005f, 0f, 0f, 0.1f, 0f, 0.01f, 0.4f);
            float end = Look.TrailHeight(-0.005f, 0f, 0f, 0f, 0.1f, 0f, 0.01f, 0.4f);
            assert(Near(Look.TrailHeight(0.05f, 0f, 0f, 0f, 0.1f, 0f, 0.01f, 0.4f), 0.4f, 1e-6f)
                && Near(mid, 0.4f * MathF.Sqrt(0.75f), 1e-6f) && Near(end, 0.4f * MathF.Sqrt(0.75f), 1e-6f)
                && Look.TrailHeight(0.05f, 0.011f, 0f, 0f, 0.1f, 0f, 0.01f, 0.4f) == 0f,
                "VR2-LOOK-DOME: the trail capsule must be height x sqrt(1 - d^2) with d the distance to the segment in radii.");
        }

        private static double MockDome(double dx, double dy, double r, double height, double dirX, double dirY, double tail, double seed, double sag)
        {
            // pv Rain.height in pixel space (y down): the pointing is (dirX, -dirY) and the offset (dx, -dy).
            double px = dx, py = -dy, ax = dirX, ay = -dirY;
            double along = px * ax + py * ay, across = -px * ay + py * ax;
            if (along < 0.0)
                along /= tail;
            double angle = Math.Atan2(across, along);
            double rr = r * (1.0 + 0.10 * Math.Cos(2.0 * angle + seed) + 0.06 * Math.Cos(3.0 * angle + seed * 1.7) + sag * Math.Cos(angle));
            double q = Math.Min(1.0, Math.Max(0.0, 1.0 - (along * along + across * across) / (rr * rr)));
            return height * Math.Sqrt(q);
        }

        private static void LookLevels(Action<bool, string> assert)
        {
            assert(Look.Levels(Look.LevelsInBlack) == 0f && Look.Levels(0f) == 0f && Look.Levels(-1f) == 0f && Look.Levels(0.05f) == 0f,
                "VR2-LOOK-LEVELS: at or below the in-black (0.10) the level must be exactly 0.");
            float just = Look.Levels(0.1001f);
            assert(just >= 6f / 255f && just < 6f / 255f + 0.001f, "VR2-LOOK-LEVELS: just above the in-black the level must be just above the out-black 6/255 (got " + just + ").");
            assert(Near(Look.Levels(1f), 220f / 255f, 1e-6f) && Near(Look.Levels(5f), 220f / 255f, 1e-6f),
                "VR2-LOOK-LEVELS: at 1 and above the level must be the out-white 220/255.");
            assert(Near(Look.Levels(0.55f), 6f / 255f + 0.5f * (220f - 6f) / 255f, 1e-6f), "VR2-LOOK-LEVELS: the level must rise linearly between the in-black and the in-white.");
            bool rising = true;
            float previous = 0f;
            for (int i = 0; i <= 1200; i++)
            {
                float level = Look.Levels(i * 0.001f);
                if (level < previous)
                    rising = false;
                previous = level;
            }

            assert(rising, "VR2-LOOK-LEVELS: the level must not fall as the height rises.");
            assert(Look.BlurSigma == 1f && Look.LevelsInWhite == 1f, "VR2-LOOK-LEVELS: the blur sigma is 1.0 and the in-white 1.");

            // The edge ring: the outermost texel of a 64 x 32 target (texel centres), and off with a texel of 0.
            const int w = 64;
            const int h = 32;
            bool ring = true;
            int ringCount = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool expected = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    bool got = Look.LevelsEdge((x + 0.5f) / w, (y + 0.5f) / h, 1f / w, 1f / h);
                    if (got != expected)
                        ring = false;
                    if (got)
                        ringCount++;
                }

            assert(ring && ringCount == 2 * w + 2 * h - 4, "VR2-LOOK-LEVELS: the edge must be exactly the outermost texel ring (got " + ringCount + " texels).");
            assert(!Look.LevelsEdge(0f, 0f, 0f, 0f) && !Look.LevelsEdge(1f, 1f, 0f, 0f) && !Look.LevelsEdge(0.5f, 0.5f, 0f, 0f),
                "VR2-LOOK-LEVELS: a texel size of 0 must switch the edge off.");
        }

        // Helmet space.

        private static void HelmetSpaceMovesWhatIsFixedOnTheHelmet(Action<bool, string> assert)
        {
            bool identity = true;
            for (int i = 0; i <= 20; i++)
                for (int j = 0; j <= 20; j++)
                {
                    float u = i * 0.05f;
                    float v = j * 0.05f;
                    Look.HelmetUv(u, v, 0f, 0f, 1f, out float hu, out float hv);
                    if (!Near(hu, u, 1e-6f) || !Near(hv, v, 1e-6f))
                        identity = false;
                }

            assert(identity, "VR2-HELMET: at rest (offset 0, scale 1) the helmet uv must be the screen uv.");

            const float offU = 0.06f;
            const float offV = -0.04f;
            Probe probe = new Probe();
            float[] helmetX = { 0.5f, 0.6f };
            float[] scales = { 1f, 2f };
            for (int c = 0; c < 2; c++)
            {
                float cx = helmetX[c];
                float scale = scales[c];
                probe.HeightFn = (hu, hv) => Look.DropHeight((hu - cx) * 1.6f, hv - 0.5f, 0.05f, 1f, -HalfPi, 1f, 3.3f, 0.07f);
                Uniforms f = MakeUniforms(false, 0f, 0f, 1f / 256f);
                f.HelmetOffsetU = offU;
                f.HelmetOffsetV = offV;
                f.HelmetScale = scale;
                float bestU = 0f;
                float bestV = 0f;
                float best = -1f;
                for (int iu = 0; iu <= 200; iu++)
                    for (int iv = 0; iv <= 200; iv++)
                    {
                        probe.Run(f, iu * 0.005f, iv * 0.005f, out _);
                        if (probe.FirstHeight > best)
                        {
                            best = probe.FirstHeight;
                            bestU = iu * 0.005f;
                            bestV = iv * 0.005f;
                        }
                    }

                float wantU = 0.5f + offU + (cx - 0.5f) * scale;
                float wantV = 0.5f + offV;
                assert(Math.Abs(bestU - wantU) < 0.006f && Math.Abs(bestV - wantV) < 0.006f,
                    "VR2-HELMET: a drop at helmet (" + cx + ", 0.5) at scale " + scale + " must be drawn at screen (" + wantU + ", " + wantV
                    + "), not (" + bestU + ", " + bestV + ").");
                if (c == 1)
                    assert(Math.Abs((bestU - (0.5f + offU)) - 2f * (cx - 0.5f)) < 0.006f,
                        "VR2-HELMET: scale 2 must double the drop's distance from the helmet centre.");
            }

            // An out-of-range scale and offset (3 and 0.3) clamp to 2 and 0.1 for the helmet uv and the bend alike.
            Probe clampProbe = new Probe();
            clampProbe.HeightFn = (hu, hv) => 0.6f + 1f * (hu - 0.5f) + 0.5f * (hv - 0.5f);
            Uniforms clamped = MakeUniforms(true, 0.5f, 0f, 0.125f);
            clamped.HelmetOffsetU = VisorHelmetSpaceModel.MaxOffset;
            clamped.HelmetOffsetV = VisorHelmetSpaceModel.MaxOffset;
            clamped.HelmetScale = VisorHelmetSpaceModel.MaxScale;
            Rgb atLimit = clampProbe.Run(clamped, 0.5f, 0.5f, out _);
            float limitU = clampProbe.FrameU[1];
            float limitV = clampProbe.FrameV[1];
            float limitHeightU = clampProbe.HeightU[0];
            Uniforms outOfRange = clamped;
            outOfRange.HelmetOffsetU = 0.3f;
            outOfRange.HelmetOffsetV = 0.3f;
            outOfRange.HelmetScale = 3f;
            Rgb beyond = clampProbe.Run(outOfRange, 0.5f, 0.5f, out _);
            assert(clampProbe.FrameU[1] == limitU && clampProbe.FrameV[1] == limitV && clampProbe.HeightU[0] == limitHeightU
                && beyond.R == atLimit.R && beyond.G == atLimit.G && beyond.B == atLimit.B,
                "VR2-HELMET: an out-of-range scale (3) and offset (0.3) must act as the clamped ones (2, 0.1) in the helmet uv and in the bent read, exactly.");
            clamped.HelmetScale = 1f;
            clampProbe.Run(clamped, 0.5f, 0.5f, out _);
            assert(clampProbe.FrameU[1] != limitU || clampProbe.FrameV[1] != limitV,
                "VR2-HELMET: the helmet scale must scale the bend (scale 1 and scale 2 must read different bent positions).");

            // The patch and the tile move with the helmet: the same helmet spot gives the same pixel through a shifted helmet.
            probe = new Probe();
            probe.HeightFn = (hu, hv) => 0f;
            probe.FrameFn = (u, v) => new Rgb(0.6f, 0.5f, 0.4f);
            probe.TileFn = (tu, tv, lod) => new Rgb(
                Look.TileFlat + 0.4f * MathF.Sin(3f * tu + tv), Look.TileFlat + 0.4f * MathF.Cos(2f * tu - 3f * tv), 0.5f + 0.35f * MathF.Sin(5f * tu) * MathF.Cos(4f * tv));
            Uniforms rest = MakeUniforms(true, 0.9f, 0f, 1f / 256f);
            Uniforms moved = rest;
            moved.HelmetOffsetU = 0.04f;
            moved.HelmetOffsetV = -0.03f;
            moved.HelmetScale = 1.25f;
            moved.TileLod = Look.TileLod(moved.StageHeight, moved.HelmetScale);
            float[] hx = { 0.2f, 0.35f, 0.5f, 0.62f, 0.8f, 0.45f, 0.7f, 0.3f };
            float[] hy = { 0.3f, 0.6f, 0.5f, 0.25f, 0.7f, 0.85f, 0.45f, 0.15f };
            bool tileFollows = true;
            bool lookFollows = true;
            int showing = 0;
            for (int i = 0; i < hx.Length; i++)
            {
                Rgb atRest = probe.Run(rest, hx[i], hy[i], out _);
                float restTileU = probe.TileU;
                float restTileV = probe.TileV;
                float su = VisorHelmetSpaceModel.ScreenCoordinate(hx[i], moved.HelmetOffsetU, moved.HelmetScale);
                float sv = VisorHelmetSpaceModel.ScreenCoordinate(hy[i], moved.HelmetOffsetV, moved.HelmetScale);
                Rgb shifted = probe.Run(moved, su, sv, out _);
                if (!Near(probe.TileU, restTileU, 1e-4f) || !Near(probe.TileV, restTileV, 1e-4f))
                    tileFollows = false;
                if (Math.Abs(shifted.R - atRest.R) > 3e-3f || Math.Abs(shifted.G - atRest.G) > 3e-3f || Math.Abs(shifted.B - atRest.B) > 3e-3f)
                    lookFollows = false;
                if (Math.Abs(atRest.R - 0.6f) > 1e-3f || Math.Abs(atRest.G - 0.5f) > 1e-3f)
                    showing++;
            }

            assert(tileFollows, "VR2-HELMET: the tile uv at a helmet spot must stay the same when the helmet moves and scales.");
            assert(showing >= 3 && lookFollows, "VR2-HELMET: fine beads (the patch and the tile) must move with the helmet: the same helmet spot must look the same ("
                + showing + " of " + hx.Length + " spots showed a bead).");
        }

        // Fixtures.

        private static Uniforms MakeUniforms(bool layerOn, float wetness, float dryness, float heightTexel) =>
            new Uniforms
            {
                Aspect = 1.6f,
                StageHeight = 520f,
                HeightTexelU = heightTexel,
                HeightTexelV = heightTexel,
                HelmetOffsetU = 0f,
                HelmetOffsetV = 0f,
                HelmetScale = 1f,
                Wetness = wetness,
                Dryness = dryness,
                LayerOn = layerOn,
                TileLod = Look.TileLod(520f, 1f),
                FrameTexelU = 1f / 832f,
                FrameTexelV = 1f / 520f,
            };

        private static bool Near(float actual, float expected, float tolerance) => Math.Abs(actual - expected) <= tolerance;

        private static bool Differs(Rgb a, Rgb b) => Math.Abs(a.R - b.R) > 1e-4f || Math.Abs(a.G - b.G) > 1e-4f || Math.Abs(a.B - b.B) > 1e-4f;

        private static double Smooth(double e0, double e1, double x)
        {
            double t = Math.Min(1.0, Math.Max(0.0, (x - e0) / (e1 - e0)));
            return t * t * (3.0 - 2.0 * t);
        }

        /// <summary>The four textures as delegates that count and record the reads one composite makes.</summary>
        private sealed class Probe
        {
            public Look.ColorRead FrameFn = (u, v) => new Rgb(u, v, 0.5f);
            public Look.ScalarRead RimFn = (u, v) => 0f;
            public Look.ScalarRead HeightFn = (u, v) => 0f;
            public Look.TileRead TileFn = (u, v, lod) => new Rgb(Look.TileFlat, Look.TileFlat, 1f);

            public int FrameReads;
            public int RimReads;
            public int HeightReads;
            public int TileReads; // never reset: the total over the probe's life
            private int _tileReadsThisRun;
            public readonly float[] FrameU = new float[2];
            public readonly float[] FrameV = new float[2];
            public readonly float[] HeightU = new float[5];
            public readonly float[] HeightV = new float[5];
            public float RimU; // the first rim read of a run: the bent position
            public float RimV;
            public float FirstHeight;
            public float TileU;
            public float TileV;
            public readonly Look.Sources Sources;

            public Probe()
            {
                Sources = new Look.Sources(Frame, Rim, Height, Tile);
            }

            public int Total => FrameReads + RimReads + HeightReads + _tileReadsThisRun;

            public Rgb Run(in Uniforms f, float u, float v, out int reads)
            {
                FrameReads = 0;
                RimReads = 0;
                HeightReads = 0;
                _tileReadsThisRun = 0;
                return Look.Composite(f, Sources, u, v, KeyX, KeyY, KeyZ, out reads);
            }

            private Rgb Frame(float u, float v)
            {
                if (FrameReads < 2)
                {
                    FrameU[FrameReads] = u;
                    FrameV[FrameReads] = v;
                }

                FrameReads++;
                return FrameFn(u, v);
            }

            private float Rim(float u, float v)
            {
                if (RimReads == 0)
                {
                    RimU = u;
                    RimV = v;
                }

                RimReads++;
                return RimFn(u, v);
            }

            private float Height(float u, float v)
            {
                if (HeightReads < 5)
                {
                    HeightU[HeightReads] = u;
                    HeightV[HeightReads] = v;
                }

                float h = HeightFn(u, v);
                if (HeightReads == 0)
                    FirstHeight = h;
                HeightReads++;
                return h;
            }

            private Rgb Tile(float u, float v, float lod)
            {
                TileReads++;
                _tileReadsThisRun++;
                TileU = u;
                TileV = v;
                return TileFn(u, v, lod);
            }
        }
    }
}
