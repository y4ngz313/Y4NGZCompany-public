using System;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static class VisorFogRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            SteamIntensityFallsSmoothlyToZero(assert);
            FoggyHazeRequiresAnEnabledOutdoorRow(assert);
            TheWeatherGateReadsTheFlagOrTheLevelWeather(assert);
            TargetUsesTheStrongerSourceForALivingControlledPlayer(assert);
            HazeRisesFastAndFallsSlowlyWithoutOvershoot(assert);
            ShipAndSprintScaleOnlyTheFall(assert);
            TheFogClockStaysMonotonicAndPrecise(assert);
            TheNoiseThinsTheFogWithinItsDepth(assert);
            TheGrainSitsStillAndOnlyItsThicknessChanges(assert);
            FoggyWeatherBlursTheRimAndKeepsTheCentreReadable(assert);
            TheRimThickensBlursAndShadesTheFog(assert);
            TheGlassEdgeCountsAsNearTheRim(assert);
            TheBlurReadsTheCoverBeforeTheGrain(assert);
            TheFogArrivesAlongItsOrderBehindARaggedFront(assert);
            TheRimFogsFirstAndDriesLast(assert);
            TheSourceAndSideLatchOnlyWhileTheGlassIsClear(assert);
            TheFogClearsFromItsPeakAlongTheClearOrder(assert);
            BeadsFormInDenseFogWhereItHasArrived(assert);
            TheSteamBloomPlaysOncePerDenseArrival(assert);
            TheWetEdgeRidesTheFrontAndSparesTheHelmet(assert);
            TheFogFollowsTheHelmetOnScreen(assert);
            FrostBuildsAfterALongExposureAndMelts(assert);
            TheFrostFrontGrowsWithTheFrost(assert);
            TheMeltLookTurnsWithTheFrostAndNeverFlickers(assert);
            NoFrostClearsTheMeltInTheSameStep(assert);
            BreathAppearsOnlyWhileStillIndoorsAndQuickensWhenWinded(assert);
            TheBreathFogsFromTheMouthAndNeverPastThePatch(assert);
            StrengthScalesTheFogFromOffToDouble(assert);
            TheStageIsActiveOnlyWithSomethingToDraw(assert);
            TheFogFlipLineLogsOncePerContext(assert);
            TheKeyDefaultsOffAndFogStrengthRowIsRegistered(assert);
        }

        private static void SteamIntensityFallsSmoothlyToZero(Action<bool, string> assert)
        {
            assert(VisorFogModel.SteamIntensity(10f) == 0f && VisorFogModel.SteamIntensity(0f) == 1f,
                "VF-STEAM: steam reaches full intensity at the valve and zero at 10 m.");
            assert(Math.Abs(VisorFogModel.SteamIntensity(5f) - 0.5f) < 0.0001f,
                "VF-STEAM: steam at 5 m has half intensity.");
            assert(Math.Abs(VisorFogModel.SteamIntensity(2.5f) - 0.84375f) < 0.0001f
                && Math.Abs(VisorFogModel.SteamIntensity(7.5f) - 0.15625f) < 0.0001f,
                "VF-STEAM: steam eases smoothly rather than linearly between the valve and 10 m.");
            foreach (float distance in new[] { 15f, 100f, float.PositiveInfinity, float.NaN })
                assert(VisorFogModel.SteamIntensity(distance) == 0f,
                    $"VF-STEAM: an out-of-range or invalid distance ({distance}) produces no steam haze.");
            foreach (float distance in new[] { -1f, float.NegativeInfinity })
                assert(VisorFogModel.SteamIntensity(distance) == 1f,
                    $"VF-STEAM: negative distance ({distance}) clamps to full intensity.");

            float previous = VisorFogModel.SteamIntensity(0f);
            for (int sample = 0; sample <= 100; sample++)
            {
                float distance = sample / 10f;
                float intensity = VisorFogModel.SteamIntensity(distance);
                assert(intensity >= 0f && intensity <= 1f && intensity <= previous,
                    $"VF-STEAM: intensity at {distance} m must stay in [0,1] and never rise with distance.");
                if (sample > 1 && sample < 100)
                    assert(intensity < previous,
                        $"VF-STEAM: consecutive samples inside (0,10) must strictly decrease at {distance} m.");
                previous = intensity;
            }
        }

        private static void FoggyHazeRequiresAnEnabledOutdoorRow(Action<bool, string> assert)
        {
            for (int inputs = 0; inputs < 8; inputs++)
            {
                bool rowOn = (inputs & 1) != 0;
                bool foggy = (inputs & 2) != 0;
                bool inside = (inputs & 4) != 0;
                assert(VisorFogModel.FoggyHaze(rowOn, foggy, inside) == (inputs == 3),
                    $"VF-FOGGY: row={rowOn}, foggy={foggy}, inside={inside}; only an enabled outdoor row in Foggy weather gets ambient haze.");
            }
        }

        private static void TheWeatherGateReadsTheFlagOrTheLevelWeather(Action<bool, string> assert)
        {
            assert(VisorFogModel.IsFoggyWeather(true, 0) && VisorFogModel.IsFoggyWeather(false, 3)
                && VisorFogModel.IsFoggyWeather(true, 3) && !VisorFogModel.IsFoggyWeather(false, 0),
                "VF-WEATHER: Foggy weather is the Foggy effect flag or the Foggy level weather (3); neither is not Foggy.");
            foreach (int level in new[] { -1, 0, 1, 2, 4, 5, 6 })
                assert(!VisorFogModel.IsFoggyWeather(false, level) && VisorFogModel.IsFoggyWeather(true, level),
                    $"VF-WEATHER: level weather {level} is not Foggy by itself; the Foggy flag still is.");

            for (int inputs = 0; inputs < 8; inputs++)
            {
                bool rainy = (inputs & 1) != 0;
                bool stormy = (inputs & 2) != 0;
                bool inside = (inputs & 4) != 0;
                for (int level = -1; level <= 5; level++)
                {
                    bool rainRule = VisorRainModel.IsRainWeather(rainy, VisorRainModel.IsStormWeather(stormy, level), level);
                    assert(VisorFogModel.RainingOutdoors(rainy, stormy, level, inside) == (!inside && rainRule),
                        $"VF-WEATHER: rainyFx={rainy}, stormyFx={stormy}, level={level}, inside={inside}; the fog's rain follows the rain stage's weather rule outdoors and is off indoors.");
                }
            }

            assert(VisorFogModel.RainingOutdoors(false, false, 4, false)
                && VisorFogModel.RainingOutdoors(false, false, 1, false)
                && VisorFogModel.RainingOutdoors(false, false, 2, false)
                && VisorFogModel.RainingOutdoors(true, false, 0, false)
                && VisorFogModel.RainingOutdoors(false, true, 0, false),
                "VF-WEATHER: Flooded (4), Rainy (1) or Stormy (2) level weather alone, or either rain flag alone, rains outdoors.");
            assert(!VisorFogModel.RainingOutdoors(false, false, 0, false)
                && !VisorFogModel.RainingOutdoors(false, false, -1, false)
                && !VisorFogModel.RainingOutdoors(false, false, 3, false),
                "VF-WEATHER: clear, unknown or Foggy level weather without a rain flag does not rain.");
            assert(!VisorFogModel.RainingOutdoors(true, true, 4, true)
                && !VisorFogModel.RainingOutdoors(true, false, 1, true)
                && !VisorFogModel.RainingOutdoors(false, true, 2, true),
                "VF-WEATHER: no weather rains on the visor under inside lighting.");
        }

        private static void TargetUsesTheStrongerSourceForALivingControlledPlayer(Action<bool, string> assert)
        {
            assert(VisorFogModel.TargetIntensity(true, true, true, 0f, true) == VisorFogModel.FoggyIntensity,
                "VF-TARGET: Foggy weather alone uses its constant haze intensity.");
            assert(VisorFogModel.TargetIntensity(true, true, true, 1f, true) == 1f,
                "VF-TARGET: full steam wins over Foggy haze without exceeding one.");
            assert(VisorFogModel.TargetIntensity(true, true, true, 0f, false) == 0f,
                "VF-TARGET: no steam and no Foggy haze leave the visor clear.");
            assert(VisorFogModel.TargetIntensity(true, true, true, 0.2f, true) == VisorFogModel.FoggyIntensity,
                "VF-TARGET: Foggy haze wins over weak steam; the sources take their maximum, not their sum.");

            foreach (float steam in new[] { -1f, float.NegativeInfinity, float.NaN })
                assert(VisorFogModel.TargetIntensity(true, true, true, steam, false) == 0f
                    && VisorFogModel.TargetIntensity(true, true, true, steam, true) == VisorFogModel.FoggyIntensity,
                    $"VF-TARGET: negative or invalid steam ({steam}) clamps to zero without removing Foggy haze.");
            foreach (float steam in new[] { 2f, float.PositiveInfinity })
                assert(VisorFogModel.TargetIntensity(true, true, true, steam, false) == 1f,
                    $"VF-TARGET: excessive steam ({steam}) clamps to one.");

            for (int inputs = 0; inputs < 8; inputs++)
            {
                bool alive = (inputs & 1) != 0;
                bool controlled = (inputs & 2) != 0;
                bool foggy = (inputs & 4) != 0;
                if (alive && controlled)
                    continue;

                foreach (float steam in new[] { 0f, 0.2f, 0.5f, 1f, -1f, 2f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
                    assert(VisorFogModel.TargetIntensity(true, alive, controlled, steam, foggy) == 0f,
                        $"VF-TARGET: alive={alive}, controlled={controlled}, steam={steam}, foggy={foggy}; a dead or uncontrolled player gets no haze.");
            }

            for (int inputs = 0; inputs < 8; inputs++)
            {
                bool alive = (inputs & 1) != 0;
                bool controlled = (inputs & 2) != 0;
                bool foggy = (inputs & 4) != 0;
                foreach (float steam in new[] { 0f, 0.5f, 1f })
                    assert(VisorFogModel.TargetIntensity(false, alive, controlled, steam, foggy) == 0f,
                        $"VF-TARGET: row off targets no haze for alive={alive}, controlled={controlled}, steam={steam}, foggy={foggy}.");
            }
        }

        private static int StepsUntil(float start, Func<float, float> step, Func<float, bool> done, int cap)
        {
            float value = start;
            int steps = 0;
            while (!done(value) && steps < cap)
            {
                value = step(value);
                steps++;
            }

            return steps;
        }

        private static bool WithinOneStep(int steps, float expectedSeconds)
        {
            // One step of tolerance, plus half a step for float accumulation over hundreds of additions.
            return Math.Abs(steps * FrameDelta - expectedSeconds) <= FrameDelta * 1.5f;
        }

        private const float FrameDelta = 1f / 60f;

        private static void HazeRisesFastAndFallsSlowlyWithoutOvershoot(Action<bool, string> assert)
        {
            int rise = StepsUntil(0f, c => VisorFogModel.StepIntensity(c, 1f, FrameDelta, false, false), c => c >= 1f, 5000);
            assert(WithinOneStep(rise, 2.5f) && rise * FrameDelta >= 2.5f - 2f * FrameDelta,
                $"VF-RATE: haze rises from 0 to 1 in 2.5 s (took {rise} steps of 1/60 s).");
            int fall = StepsUntil(1f, c => VisorFogModel.StepIntensity(c, 0f, FrameDelta, false, false), c => c <= 0f, 5000);
            assert(WithinOneStep(fall, 12f) && fall * FrameDelta >= 12f - 2f * FrameDelta,
                $"VF-RATE: haze falls from 1 to 0 in 12 s (took {fall} steps of 1/60 s).");
            assert(rise < fall,
                "VF-RATE: haze rises faster than it falls.");
            assert(1f - VisorFogModel.StepIntensity(1f, 0f, 0.1f, false, false) < VisorFogModel.StepIntensity(0f, 1f, 0.1f, false, false),
                "VF-RATE: over the same step the rise gains more than the fall loses.");

            foreach (float current in new[] { 0f, 0.3f, 1f })
            foreach (float target in new[] { 0f, 0.5f, 1f })
            foreach (float delta in new[] { FrameDelta, 0.5f, 1f, 100f })
            {
                float next = VisorFogModel.StepIntensity(current, target, delta, false, false);
                assert(next >= Math.Min(current, target) && next <= Math.Max(current, target),
                    $"VF-RATE: stepping {current} toward {target} by {delta} s must not overshoot (got {next}).");
            }

            assert(VisorFogModel.StepIntensity(0.9f, 1f, 100f, false, false) == 1f
                && VisorFogModel.StepIntensity(0.5f, 0.35f, 100f, false, false) == 0.35f,
                "VF-RATE: a long step reaches the target without overshooting in either direction.");
            assert(VisorFogModel.StepIntensity(0f, 2f, 100f, false, false) == 1f
                && VisorFogModel.StepIntensity(0.5f, -1f, 100f, false, false) == 0f
                && VisorFogModel.StepIntensity(0.5f, float.NaN, 100f, false, false) == 0f,
                "VF-RATE: the target clamps to [0,1], with NaN treated as zero.");
            assert(VisorFogModel.StepIntensity(float.NaN, 1f, 0.1f, false, false) == VisorFogModel.StepIntensity(0f, 1f, 0.1f, false, false)
                && VisorFogModel.StepIntensity(-1f, 1f, 0.1f, false, false) == VisorFogModel.StepIntensity(0f, 1f, 0.1f, false, false)
                && VisorFogModel.StepIntensity(2f, 0f, 0.1f, false, false) == VisorFogModel.StepIntensity(1f, 0f, 0.1f, false, false),
                "VF-RATE: the current haze clamps to [0,1] (NaN as zero) before the next step.");

            foreach (float invalidDelta in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            foreach (float target in new[] { 0f, 1f })
                assert(VisorFogModel.StepIntensity(0.4f, target, invalidDelta, false, false) == 0.4f
                    && VisorFogModel.StepIntensity(-1f, target, invalidDelta, false, false) == 0f
                    && VisorFogModel.StepIntensity(2f, target, invalidDelta, false, false) == 1f
                    && VisorFogModel.StepIntensity(float.NaN, target, invalidDelta, false, false) == 0f,
                    $"VF-RATE: delta {invalidDelta} toward {target} must preserve the clamped current haze.");
        }

        private static void ShipAndSprintScaleOnlyTheFall(Action<bool, string> assert)
        {
            foreach (bool inShip in new[] { false, true })
            foreach (bool sprinting in new[] { false, true })
            {
                float expectedFall = 12f / ((inShip ? 2f : 1f) * (sprinting ? 0.6f : 1f));
                int fall = StepsUntil(1f, c => VisorFogModel.StepIntensity(c, 0f, FrameDelta, inShip, sprinting), c => c <= 0f, 5000);
                assert(WithinOneStep(fall, expectedFall),
                    $"VF-RATE-MULT: inShip={inShip}, sprinting={sprinting}; haze falls from 1 to 0 in {expectedFall} s (took {fall} steps of 1/60 s).");
                int rise = StepsUntil(0f, c => VisorFogModel.StepIntensity(c, 1f, FrameDelta, inShip, sprinting), c => c >= 1f, 5000);
                assert(WithinOneStep(rise, 2.5f),
                    $"VF-RATE-MULT: inShip={inShip}, sprinting={sprinting}; the rise takes 2.5 s regardless (took {rise} steps of 1/60 s).");
            }
        }

        private static void TheFogClockStaysMonotonicAndPrecise(Action<bool, string> assert)
        {
            double clock = 0.0;
            bool monotonic = true;
            for (int frame = 0; frame < 6000; frame++)
            {
                double next = VisorFogModel.StepFogTime(clock, FrameDelta);
                monotonic &= next > clock;
                clock = next;
            }

            assert(monotonic && Math.Abs(clock - 100.0) < 0.01,
                "VF-CLOCK: the fog clock advances monotonically by each step (100 s after 6000 steps of 1/60 s).");
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                assert(VisorFogModel.StepFogTime(12.5, invalid) == 12.5,
                    $"VF-CLOCK: a step of {invalid} leaves the clock unchanged.");
            foreach (double broken in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.0, -1e-9 })
                assert(VisorFogModel.StepFogTime(broken, FrameDelta) == 0.0,
                    $"VF-CLOCK: a non-finite or negative clock ({broken}) restarts at 0.");

            assert(Math.Abs(VisorFogModel.NoiseHiWeight + VisorFogModel.NoiseMidWeight + VisorFogModel.NoiseLoWeight - 1f) < 0.000001f,
                "VF-CLOCK: the three noise layer weights sum to 1.");
        }

        private static readonly float[] Noises = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        private static bool Near(float actual, float expected, float tolerance = 0.000001f) =>
            Math.Abs(actual - expected) <= tolerance;

        private static void TheNoiseThinsTheFogWithinItsDepth(Action<bool, string> assert)
        {
            float low = 1f - VisorFogModel.NoiseDepth;
            float previous = low;
            for (int step = 0; step <= 100; step++)
            {
                float factor = VisorFogModel.NoiseFactor(step / 100f);
                assert(factor >= low - 0.000001f && factor <= 1f && factor >= previous - 0.000001f,
                    $"VF-NOISE: noise factor at noise {step / 100f} must lie in [{low}, 1] and never fall as the noise brightens (got {factor}).");
                previous = factor;
            }

            float expectedMid = 1f - VisorFogModel.NoiseDepth * 0.5f;
            assert(Near(VisorFogModel.NoiseFactor(0.5f), expectedMid) && Near(VisorFogModel.NoiseFactor(float.NaN), expectedMid),
                $"VF-NOISE: mid noise (and NaN) thins the fog by half the depth (expected {expectedMid}).");
            assert(Near(VisorFogModel.NoiseFactor(0f), low) && VisorFogModel.NoiseFactor(1f) == 1f,
                "VF-NOISE: dark noise thins the fog by the full depth and bright noise not at all.");
        }

        private static void TheGrainSitsStillAndOnlyItsThicknessChanges(Action<bool, string> assert)
        {
            float thinnest = 1f - VisorFogModel.ThicknessDepth;
            bool bounded = true;
            foreach (float noise in new[] { 0f, 0.1f, 0.25f, 0.5f, 0.75f, 1f, -1f, 2f, float.NaN, float.PositiveInfinity })
            {
                for (int step = 0; step <= 100; step++)
                {
                    float thickness = VisorFogModel.Thickness(step / 100f, noise);
                    bounded &= thickness >= thinnest - 0.000001f && thickness <= 1f;
                }

                foreach (float phase in new[] { -0.25f, 1.5f, 1e6f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    float thickness = VisorFogModel.Thickness(phase, noise);
                    bounded &= thickness >= thinnest - 0.000001f && thickness <= 1f;
                }
            }

            assert(bounded,
                "VF-GRAIN: the thickness stays within [1 - ThicknessDepth, 1] for any phase and noise, NaN and infinities included.");
            assert(VisorFogModel.Thickness(0f, 0f) == 1f && Near(VisorFogModel.Thickness(0.5f, 0f), thinnest),
                "VF-GRAIN: over a cycle a pixel's thickness spans the whole range, from full to thinned by ThicknessDepth.");

            const double period = VisorFogModel.ThicknessPeriodSeconds;
            foreach (double time in new[] { 0.0, 1.3, 4.5, 100.25, 5.0 * 3600.0 + 0.7, 1e6 })
            {
                bool repeats = true;
                foreach (float noise in Noises)
                    repeats &= Near(VisorFogModel.Thickness(VisorFogModel.ThicknessPhase(time), noise),
                        VisorFogModel.Thickness(VisorFogModel.ThicknessPhase(time + period), noise), 0.00001f);
                assert(repeats,
                    $"VF-GRAIN: one ThicknessPeriodSeconds later every pixel is back at the same thickness (t={time}).");
            }

            bool inPlace = true;
            for (int step = 0; step < 100; step++)
            {
                float phase = step / 100f;
                float a = VisorFogModel.Thickness(phase, 0f);
                float b = VisorFogModel.Thickness(phase, 0.25f);
                float c = VisorFogModel.Thickness(phase, 0.5f);
                inPlace &= !(a == b && b == c);
            }

            assert(inPlace,
                "VF-GRAIN: at every moment pixels of different noise sit at different thicknesses, so the fog changes in place rather than pulsing as one.");

            double clock = 0.0;
            float previous = VisorFogModel.Thickness(VisorFogModel.ThicknessPhase(clock), 0.3f);
            float largestStep = 0f;
            float slowest = (float)(VisorFogModel.ThicknessDepth * Math.PI * FrameDelta / VisorFogModel.ThicknessPeriodSeconds) + 0.00001f;
            for (int frame = 0; frame < 60 * 30; frame++)
            {
                clock = VisorFogModel.StepFogTime(clock, FrameDelta);
                float thickness = VisorFogModel.Thickness(VisorFogModel.ThicknessPhase(clock), 0.3f);
                largestStep = Math.Max(largestStep, Math.Abs(thickness - previous));
                previous = thickness;
            }

            assert(largestStep <= slowest,
                $"VF-GRAIN: the thickness changes slowly and never jumps, not even where its phase wraps (largest step in a frame {largestStep}).");

            foreach (double time in new[] { 0.0, 0.016, 8.99, 9.0, 12345.678, 1e6, 1e6 + 1.0 / 60.0, 3.6e7, -1.0, -0.25 })
            {
                float phase = VisorFogModel.ThicknessPhase(time);
                assert(phase >= 0f && phase < 1f, $"VF-GRAIN: the thickness phase at t={time} lies in [0,1) (got {phase}).");
            }

            assert(VisorFogModel.ThicknessPhase(0.0) == 0f && VisorFogModel.ThicknessPhase(period * 0.5) == 0.5f
                && VisorFogModel.ThicknessPhase(period) == 0f && VisorFogModel.ThicknessPhase(period * 2.25) == 0.25f,
                "VF-GRAIN: the thickness phase runs one cycle per ThicknessPeriodSeconds and wraps to 0.");
            assert(VisorFogModel.ThicknessPhase(double.NaN) == 0f && VisorFogModel.ThicknessPhase(double.PositiveInfinity) == 0f
                && VisorFogModel.ThicknessPhase(double.NegativeInfinity) == 0f,
                "VF-GRAIN: a non-finite clock reads as thickness phase 0.");
            double error = VisorFogModel.ThicknessPhase(1e6 + 1.0 / 60.0) - VisorFogModel.ThicknessPhase(1e6) - 1.0 / 60.0 / period;
            error -= Math.Round(error);
            assert(Math.Abs(error) < 0.0001,
                $"VF-GRAIN: at a million seconds a frame still moves the thickness phase by 1/60 s of its cycle (error {error}).");

            foreach (float strength in new[] { 0f, 0.5f, 1f, 2f, float.NaN })
                assert(VisorFogModel.Scatter(0f, strength) == 0f && VisorFogModel.Scatter(-1f, strength) == 0f
                    && VisorFogModel.Scatter(float.NaN, strength) == 0f,
                    $"VF-GRAIN: with no cover the droplet grain scatters nothing (strength {strength}; negative or NaN cover as 0).");
            float fullScatter = VisorFogModel.Scatter(1f, 1f);
            float previousScatter = 0f;
            bool scatterRises = true;
            bool strengthZero = true;
            bool strengthScales = true;
            for (int step = 0; step <= 100; step++)
            {
                float cover = step / 100f;
                float scatter = VisorFogModel.Scatter(cover, 1f);
                scatterRises &= scatter >= previousScatter && scatter <= fullScatter;
                previousScatter = scatter;
                strengthZero &= VisorFogModel.Scatter(cover, 0f) == 0f && VisorFogModel.Scatter(cover, -1f) == 0f;
                strengthScales &= VisorFogModel.Scatter(cover, 2f) == scatter && VisorFogModel.Scatter(cover, float.NaN) == scatter
                    && Near(VisorFogModel.Scatter(cover, 0.5f), 0.5f * scatter);
            }

            assert(scatterRises && fullScatter > 0f && VisorFogModel.Scatter(2f, 1f) == fullScatter,
                "VF-GRAIN: the scatter grows with the cover, from none at cover 0 to its most at full cover; the cover clamps at 1.");
            assert(strengthZero, "VF-GRAIN: at strength 0 (or below) the droplet grain scatters nothing at any cover.");
            assert(strengthScales,
                "VF-GRAIN: strength below 1 thins the scatter, strength 2 never raises it past the tuned look, and a NaN strength is the default.");
        }

        // The live weather fog at a pixel without bloom or breath, term for term as the shader composes it: the density,
        // and the cover before the grain and the thickness change thin it, which the blur reads.
        private static float WeatherDensity(float arriveFront, float clearFront, float rimNear, float map, float noise, float thickness,
            out float cover)
        {
            float share = VisorFogFrontModel.RimShare(true);
            float amount = VisorFogFrontModel.Amount(arriveFront, clearFront,
                VisorFogFrontModel.ArriveOrder(rimNear, map, share), VisorFogFrontModel.ClearOrder(rimNear, map, share), noise);
            cover = VisorFogModel.Cover(amount, 0f, 0f, VisorFogModel.StrengthDefault);
            return VisorFogModel.Density(amount, thickness, VisorFogModel.RimThickness(rimNear, VisorFogModel.CentreThickness),
                noise, 0f, 0f, VisorFogModel.StrengthDefault);
        }

        private static void FoggyWeatherBlursTheRimAndKeepsTheCentreReadable(Action<bool, string> assert)
        {
            bool foggyHaze = VisorFogModel.FoggyHaze(true, VisorFogModel.IsFoggyWeather(false, 3), false);
            float target = VisorFogModel.TargetIntensity(true, true, true, 0f, foggyHaze);
            float haze = 0f;
            float peak = 0f;
            for (int frame = 0; frame < 600; frame++)
            {
                haze = VisorFogModel.StepIntensity(haze, target, FrameDelta, false, false);
                peak = VisorFogFrontModel.StepPeak(peak, haze);
            }

            float clearProgress = VisorFogFrontModel.ClearProgress(peak, haze);
            assert(haze == VisorFogModel.FoggyIntensity && peak == VisorFogModel.FoggyIntensity && clearProgress == 0f,
                $"VF-RIM: ten seconds outdoors on a Foggy level settle haze and peak at FoggyIntensity with nothing cleared (haze {haze}, peak {peak}, clear {clearProgress}).");

            const float helmetEdge = 1f; // rimNear at the helmet edge
            const float glassCentre = 0f; // rimNear at the centre of the glass
            float arriveFront = VisorFogFrontModel.ArriveFront(peak);
            float clearFront = VisorFogFrontModel.ClearFront(clearProgress);
            float shade = VisorFogModel.RimShadowDarkness(haze, VisorFogModel.StrengthDefault);
            foreach (float map in new[] { 0.4f, 0.5f, 0.6f })
            foreach (float noise in Noises)
            {
                bool rimFogged = true;
                bool centreReadable = true;
                for (int phaseStep = 0; phaseStep < 8; phaseStep++)
                {
                    float thickness = VisorFogModel.Thickness(phaseStep / 8f, noise);
                    float rim = WeatherDensity(arriveFront, clearFront, helmetEdge, map, noise, thickness, out float rimCover);
                    rimFogged &= rim > 0f && VisorFogModel.BlurWeight(VisorFogModel.BlurCover(rimCover, helmetEdge)) > 0f
                        && VisorFogModel.RimShadow(helmetEdge) * shade * rim > 0f;
                    float centre = WeatherDensity(arriveFront, clearFront, glassCentre, map, noise, thickness, out float centreCover);
                    centreReadable &= centre <= 0.05f && VisorFogModel.BlurWeight(VisorFogModel.BlurCover(centreCover, glassCentre)) == 0f
                        && VisorFogModel.RimShadow(glassCentre) * shade * centre == 0f;
                }

                assert(rimFogged,
                    $"VF-RIM: Foggy weather fogs, blurs and shades the glass at the helmet edge at every thickness (mid-grey map {map}, noise {noise}).");
                assert(centreReadable,
                    $"VF-RIM: Foggy weather keeps the glass centre readable at every thickness: at most 0.05 density, sharp and unshaded (mid-grey map {map}, noise {noise}).");
            }

            assert(VisorFogModel.BlurWeight(0f) == 0f && VisorFogModel.BlurWeight(VisorFogModel.FrostedDensity) == 0f
                && VisorFogModel.BlurWeight(VisorFogModel.FrostedDensityFull) == 1f && VisorFogModel.BlurWeight(1f) == 1f,
                "VF-RIM: the view stays sharp up to FrostedDensity and the near blur is full from FrostedDensityFull.");
            float previousBlur = 0f;
            bool blurRises = true;
            for (int step = 0; step <= 100; step++)
            {
                float blur = VisorFogModel.BlurWeight(step / 100f);
                blurRises &= blur >= previousBlur && blur <= 1f;
                previousBlur = blur;
            }

            assert(blurRises && VisorFogModel.BlurWeight(float.NaN) == 0f,
                "VF-RIM: the blur never falls as the cover thickens, stays in [0,1], and a NaN cover stays sharp.");
        }

        private static void TheBlurReadsTheCoverBeforeTheGrain(Action<bool, string> assert)
        {
            const float nearFull = VisorFogModel.FrostedDensityFull;
            assert(VisorFogModel.WideBlurWeight(0f) == 0f && VisorFogModel.WideBlurWeight(nearFull) == 0f
                && VisorFogModel.WideBlurWeight(VisorFogModel.WideBlurFull) == 1f && VisorFogModel.WideBlurWeight(1f) == 1f
                && VisorFogModel.WideBlurWeight(float.NaN) == 0f,
                "VF-BLUR: the wide blur is off up to FrostedDensityFull and full from WideBlurFull; a NaN cover stays sharp.");
            float previousWide = 0f;
            bool wideFollows = true;
            for (int step = 0; step <= 100; step++)
            {
                float blurCover = step / 100f;
                float wide = VisorFogModel.WideBlurWeight(blurCover);
                wideFollows &= wide >= previousWide && wide <= 1f && (wide == 0f || VisorFogModel.BlurWeight(blurCover) == 1f);
                previousWide = wide;
            }

            assert(wideFollows,
                "VF-BLUR: the wide blur never falls as the cover thickens, stays in [0,1] and only moves once the near blur is full.");

            bool coverHoldsLayers = true;
            bool densityUnderCover = true;
            foreach (float strength in new[] { 0.5f, 1f, 2f })
            foreach (float layer in new[] { 0f, 0.3f, 1f })
            for (int amountStep = 0; amountStep <= 10; amountStep++)
            {
                float amount = amountStep / 10f;
                float cover = VisorFogModel.Cover(amount, layer, layer * 0.5f, strength);
                coverHoldsLayers &= cover >= VisorFogModel.LiveCover(amount, strength) - 0.000001f && cover >= layer - 0.000001f && cover <= 1f;
                foreach (float noise in Noises)
                foreach (float thickness in new[] { 1f - VisorFogModel.ThicknessDepth, 1f })
                foreach (float rimThickness in new[] { VisorFogModel.CentreThickness, 1f })
                    densityUnderCover &= VisorFogModel.Density(amount, thickness, rimThickness, noise, layer, layer * 0.5f, strength)
                        <= cover + 0.000001f;
            }

            assert(coverHoldsLayers, "VF-BLUR: the cover holds the live fog, the bloom and the breath each in full, and never passes 1.");
            assert(densityUnderCover,
                "VF-BLUR: the grain, the thickness change and the rim thickness only thin the fog: its density never passes its cover.");

            bool layersAgree = true;
            foreach (float bloom in new[] { 0f, 0.4f, 0.9f })
            foreach (float breath in new[] { 0f, 0.5f, 0.8f })
            foreach (float noise in Noises)
                layersAgree &= VisorFogModel.Cover(0f, bloom, breath, 1f) == VisorFogModel.Density(0f, 1f, 1f, noise, bloom, breath, 1f);
            assert(layersAgree, "VF-BLUR: the bloom and the breath join the cover exactly as they join the density; the grain does not thin them.");

            float fullCover = VisorFogModel.Cover(1f, 0f, 0f, 1f);
            float thinnestDensity = VisorFogModel.Density(1f, 1f - VisorFogModel.ThicknessDepth, VisorFogModel.CentreThickness, 0f, 0f, 0f, 1f);
            assert(VisorFogModel.WideBlurWeight(VisorFogModel.BlurCover(fullCover, 0f)) == 1f
                && VisorFogModel.WideBlurWeight(VisorFogModel.BlurCover(thinnestDensity, 0f)) < 1f,
                $"VF-BLUR: full fog blurs the view fully even where the grain and the thickness thin its density (thinnest density {thinnestDensity}).");

            bool strengthFollows = true;
            for (int step = 0; step <= 10; step++)
            {
                float amount = step / 10f;
                float tuned = VisorFogModel.Cover(amount, 0f, 0f, 1f);
                strengthFollows &= VisorFogModel.Cover(amount, 0f, 0f, 0f) == 0f && Near(VisorFogModel.Cover(amount, 0f, 0f, 0.5f), 0.5f * tuned)
                    && Near(VisorFogModel.Cover(amount, 0f, 0f, 2f), Math.Min(1f, 2f * tuned)) && VisorFogModel.Cover(amount, 0f, 0f, float.NaN) == tuned;
            }

            assert(strengthFollows && VisorFogModel.Cover(float.NaN, float.NaN, float.NaN, 1f) == 0f,
                "VF-BLUR: the cover follows the strength as the fog does (none at 0, half at half, doubled until full at 2, NaN as the default); NaN layers read as none.");
        }

        private static void TheRimThickensBlursAndShadesTheFog(Action<bool, string> assert)
        {
            assert(VisorFogFrontModel.RimNear(0f) == 0f && VisorFogFrontModel.RimNear(1f) == 1f && VisorFogFrontModel.RimNear(2f) == 1f,
                "VF-RIM: rimNear is 0 far from the helmet and 1 where the spread soft rim is full (the glass touching the silhouette and the helmet itself).");
            float previousNear = 0f;
            bool nearRises = true;
            for (int step = 0; step <= 100; step++)
            {
                float near = VisorFogFrontModel.RimNear(step / 100f);
                nearRises &= near >= previousNear && near <= 1f;
                previousNear = near;
            }

            assert(nearRises && VisorFogFrontModel.RimNear(-1f) == 0f && VisorFogFrontModel.RimNear(float.NaN) == 0f
                && VisorFogFrontModel.RimNear(float.PositiveInfinity) == 1f,
                "VF-RIM: rimNear never falls toward the helmet and stays in [0,1]; a negative or NaN soft rim reads as 0.");

            const float centre = VisorFogModel.CentreThickness;
            assert(VisorFogModel.RimThickness(0f, centre) == centre && Near(VisorFogModel.RimThickness(1f, centre), 1f)
                && VisorFogModel.RimThickness(0f, centre) < VisorFogModel.RimThickness(1f, centre),
                "VF-RIM: the fog is thicker at the helmet edge (full) than at the glass centre (CentreThickness).");
            float previousThickness = 0f;
            bool thickens = true;
            bool evenWithoutRim = true;
            for (int step = 0; step <= 100; step++)
            {
                float rimNear = step / 100f;
                float thickness = VisorFogModel.RimThickness(rimNear, centre);
                thickens &= thickness >= previousThickness && thickness >= centre && thickness <= 1f + 0.000001f;
                previousThickness = thickness;
                evenWithoutRim &= VisorFogModel.RimThickness(rimNear, 1f) == 1f;
            }

            assert(thickens, "VF-RIM: the fog never thins toward the helmet and its thickness stays within [CentreThickness, 1].");
            assert(evenWithoutRim, "VF-RIM: with a centre thickness of 1 (no rim source) the fog is equally thick everywhere.");
            bool thicknessSanitised = VisorFogModel.RimThickness(float.NaN, centre) == centre
                && VisorFogModel.RimThickness(2f, centre) == VisorFogModel.RimThickness(1f, centre);
            foreach (float rimNear in new[] { 0f, 0.3f, 1f })
                thicknessSanitised &= VisorFogModel.RimThickness(rimNear, 2f) == VisorFogModel.RimThickness(rimNear, 1f)
                    && VisorFogModel.RimThickness(rimNear, -1f) == VisorFogModel.RimThickness(rimNear, 0f)
                    && VisorFogModel.RimThickness(rimNear, float.NaN) == VisorFogModel.RimThickness(rimNear, 0f);
            assert(thicknessSanitised, "VF-RIM: rimNear and the centre thickness clamp to [0,1], NaN as 0.");

            bool blurOrder = VisorFogModel.BlurCover(0.5f, 1f) > VisorFogModel.BlurCover(0.5f, 0f);
            for (int coverStep = 0; coverStep <= 20; coverStep++)
            {
                float cover = coverStep / 20f;
                float previous = 0f;
                blurOrder &= VisorFogModel.BlurCover(cover, 0f) == cover;
                for (int rimStep = 0; rimStep <= 20; rimStep++)
                {
                    float blurCover = VisorFogModel.BlurCover(cover, rimStep / 20f);
                    blurOrder &= blurCover >= cover && blurCover >= previous && blurCover <= 1f;
                    previous = blurCover;
                }
            }

            assert(blurOrder,
                "VF-RIM: the blur reads the cover itself at the glass centre and more of it toward the helmet edge, never past 1.");
            assert(VisorFogModel.BlurCover(0f, 1f) == 0f && VisorFogModel.BlurCover(float.NaN, 1f) == 0f
                && VisorFogModel.BlurCover(0.5f, float.NaN) == 0.5f && VisorFogModel.BlurCover(1f, 1f) == 1f,
                "VF-RIM: no cover blurs nothing even at the helmet edge, full cover stays full, and NaN reads as 0.");

            assert(VisorFogModel.RimShadow(0f) == 0f && VisorFogModel.RimShadow(VisorFogModel.RimShadowStart) == 0f
                && VisorFogModel.RimShadow(VisorFogModel.RimShadowFull) == 1f && VisorFogModel.RimShadow(1f) == 1f,
                "VF-RIM: the rim shades nothing up to RimShadowStart and fully from RimShadowFull to the helmet edge.");
            float previousShadow = 0f;
            bool shadowRises = true;
            for (int step = 0; step <= 100; step++)
            {
                float shadow = VisorFogModel.RimShadow(step / 100f);
                shadowRises &= shadow >= previousShadow && shadow <= 1f;
                previousShadow = shadow;
            }

            assert(shadowRises && VisorFogModel.RimShadow(float.NaN) == 0f,
                "VF-RIM: the rim's shade never lightens toward the helmet and a NaN rimNear reads as the open glass.");

            const float floor = VisorFogModel.RimShadowFloor;
            const float darkest = VisorFogModel.RimShadowFloor + VisorFogModel.RimShadowGain;
            assert(VisorFogModel.RimShadowDarkness(0f, 1f) == floor && Near(VisorFogModel.RimShadowDarkness(1f, 1f), darkest),
                "VF-RIM: the rim shadow is at its floor with no haze and darkest at full haze.");
            bool inBand = true;
            bool fadesWithStrength = true;
            foreach (float haze in new[] { 0f, 0.35f, 1f, 2f, float.PositiveInfinity, float.NaN, -1f, float.NegativeInfinity })
            {
                float darkness = VisorFogModel.RimShadowDarkness(haze, 1f);
                inBand &= darkness >= floor && darkness <= darkest + 0.000001f
                    && VisorFogModel.RimShadowDarkness(haze, 2f) == darkness && VisorFogModel.RimShadowDarkness(haze, float.NaN) == darkness;
                fadesWithStrength &= VisorFogModel.RimShadowDarkness(haze, 0f) == 0f
                    && Near(VisorFogModel.RimShadowDarkness(haze, 0.5f), 0.5f * darkness);
            }

            assert(inBand,
                "VF-RIM: any haze (NaN as 0) keeps the rim shadow within [RimShadowFloor, RimShadowFloor + RimShadowGain], and a strength over 1 (or NaN, the default) never darkens it further.");
            assert(fadesWithStrength, "VF-RIM: below strength 1 the rim shadow fades with the fog and is gone at 0.");
            float previousDarkness = 0f;
            bool darkens = true;
            for (int step = 0; step <= 100; step++)
            {
                float darkness = VisorFogModel.RimShadowDarkness(step / 100f, 1f);
                darkens &= darkness >= previousDarkness;
                previousDarkness = darkness;
            }

            assert(darkens, "VF-RIM: the rim shadow never lightens as the haze thickens.");
        }

        private static void TheGlassEdgeCountsAsNearTheRim(Action<bool, string> assert)
        {
            const float aspect = VisorFogBeadModel.RestAspect;
            assert(VisorFogFrontModel.GlassEdgeNear(0.5f, 0.5f, aspect) == 0f,
                "VF-RIM: the glass edge does not reach the centre of the view.");
            bool edgesNear = true;
            for (int step = 0; step <= 10; step++)
            {
                float along = step / 10f;
                edgesNear &= VisorFogFrontModel.GlassEdgeNear(0f, along, aspect) > 0f && VisorFogFrontModel.GlassEdgeNear(1f, along, aspect) > 0f
                    && VisorFogFrontModel.GlassEdgeNear(along, 0f, aspect) > 0f && VisorFogFrontModel.GlassEdgeNear(along, 1f, aspect) > 0f;
            }

            assert(edgesNear, "VF-RIM: every point on the frame's edges, the left and right sides and the corners included, counts as near the rim.");

            float previousLeft = 0f;
            float previousRight = 0f;
            float previousDown = 0f;
            float previousUp = 0f;
            bool grows = true;
            for (int step = 0; step <= 50; step++)
            {
                float away = step / 100f;
                float left = VisorFogFrontModel.GlassEdgeNear(0.5f - away, 0.5f, aspect);
                float right = VisorFogFrontModel.GlassEdgeNear(0.5f + away, 0.5f, aspect);
                float down = VisorFogFrontModel.GlassEdgeNear(0.5f, 0.5f - away, aspect);
                float up = VisorFogFrontModel.GlassEdgeNear(0.5f, 0.5f + away, aspect);
                grows &= left >= previousLeft && right >= previousRight && down >= previousDown && up >= previousUp
                    && left <= 1f && right <= 1f && down <= 1f && up <= 1f;
                previousLeft = left;
                previousRight = right;
                previousDown = down;
                previousUp = up;
            }

            assert(grows, "VF-RIM: from the centre of the view the glass edge only grows toward each edge of the frame and stays in [0,1].");
            bool mirrored = true;
            for (int uStep = 0; uStep <= 10; uStep++)
            for (int vStep = 0; vStep <= 10; vStep++)
                mirrored &= Near(VisorFogFrontModel.GlassEdgeNear(uStep / 10f, vStep / 10f, aspect),
                    VisorFogFrontModel.GlassEdgeNear(1f - uStep / 10f, vStep / 10f, aspect), 0.00001f);
            assert(mirrored, "VF-RIM: the glass edge is the same on the left and the right.");
            assert(VisorFogFrontModel.GlassEdgeNear(0.1f, 0.5f, 21f / 9f) < VisorFogFrontModel.GlassEdgeNear(0.1f, 0.5f, 4f / 3f),
                "VF-RIM: the glass edge reaches a set distance in frame heights, so on a wider frame it covers less of the width.");

            // Worked by hand from d = min(min(u, 1 - u) * aspect + 0.10, v + 0.06, 1 - v + 0.03) and
            // edgeNear = (1 - saturate(d / 0.40))^2 at aspect 860 / 520 = 1.6538; a linear fall-off would read 1 - saturate(d / 0.40).
            float[][] handWorked =
            {
                new[] { 0f, 0.5f, 0.5625f }, // middle of the left edge: d = min(0 + 0.10, 0.56, 0.53) = 0.10; (1 - 0.25)^2 = 0.5625 (linear 0.75)
                new[] { 1f, 0.5f, 0.5625f }, // middle of the right edge: as the left, d = 0.10; 0.5625 (linear 0.75)
                new[] { 52f / 860f, 0.5f, 0.25f }, // part-way in from the left: d = (52 / 860) * (860 / 520) + 0.10 = 0.20; (1 - 0.5)^2 = 0.25 (linear 0.5)
                new[] { 0.5f, 1f, 0.855625f }, // middle of the top edge: d = min(0.5 * 1.6538 + 0.10, 1.06, 0 + 0.03) = 0.03; (1 - 0.075)^2 = 0.855625 (linear 0.925)
                new[] { 0.5f, 0.87f, 0.36f }, // part-way down from the top: d = min(0.9269, 0.93, 0.13 + 0.03) = 0.16; (1 - 0.4)^2 = 0.36 (linear 0.6)
                new[] { 0.5f, 0f, 0.7225f }, // middle of the bottom edge: d = min(0.9269, 0 + 0.06, 1.03) = 0.06; (1 - 0.15)^2 = 0.7225 (linear 0.85)
                new[] { 0f, 0f, 0.7225f }, // bottom-left corner: d = min(0.10, 0.06, 1.03) = 0.06; 0.7225 (linear 0.85)
                new[] { 0.5f, 0.5f, 0f }, // frame centre: d = min(0.9269, 0.56, 0.53) = 0.53, past the 0.40 reach; 0
            };
            foreach (float[] point in handWorked)
            {
                float got = VisorFogFrontModel.GlassEdgeNear(point[0], point[1], 860f / 520f);
                assert(Near(got, point[2], 0.0005f),
                    $"VF-RIM: the glass edge falls off squared from the glass edge past the frame to GlassEdgeReach (u {point[0]}, v {point[1]}: expected {point[2]}, got {got}).");
            }

            bool sanitised = VisorFogFrontModel.GlassEdgeNear(float.NaN, 0.5f, aspect) == VisorFogFrontModel.GlassEdgeNear(0f, 0.5f, aspect)
                && VisorFogFrontModel.GlassEdgeNear(0.5f, float.NaN, aspect) == VisorFogFrontModel.GlassEdgeNear(0.5f, 0f, aspect);
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                sanitised &= VisorFogFrontModel.GlassEdgeNear(0.3f, 0.4f, invalid) == VisorFogFrontModel.GlassEdgeNear(0.3f, 0.4f, 1f);
            float[] wild = { -1f, 2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            foreach (float u in wild)
            foreach (float v in wild)
            {
                float near = VisorFogFrontModel.GlassEdgeNear(u, v, aspect);
                sanitised &= near >= 0f && near <= 1f;
            }

            assert(sanitised, "VF-RIM: the glass edge stays in [0,1] for any position; NaN reads as 0 and an invalid aspect as 1.");

            bool joined = true;
            foreach (float softRim in new[] { 0f, 0.2f, 0.5f, 0.8f, 1f })
            foreach (float u in new[] { 0f, 0.1f, 0.3f, 0.5f })
            foreach (float v in new[] { 0f, 0.5f, 0.9f, 1f })
            {
                float soft = VisorFogFrontModel.RimNear(softRim);
                float edge = VisorFogFrontModel.GlassEdgeNear(u, v, aspect);
                float rim = VisorFogFrontModel.RimNear(softRim, u, v, aspect);
                joined &= rim >= soft && rim >= edge && (rim == soft || rim == edge);
            }

            assert(joined, "VF-RIM: with a rim source the soft rim and the glass edge join without undercutting or adding to each other.");
            assert(VisorFogFrontModel.RimNear(0f, 0.5f, 0.5f, aspect) == 0f
                && VisorFogFrontModel.RimNear(0f, 0f, 0.5f, aspect) > VisorFogFrontModel.RimNear(0f),
                "VF-RIM: with no soft rim the centre of the view stays far from the rim while its sides count as near; rim source None reads the soft rim alone.");
        }

        private static void TheFogArrivesAlongItsOrderBehindARaggedFront(Action<bool, string> assert)
        {
            float noArrival = VisorFogFrontModel.ArriveFront(0f);
            float fullArrival = VisorFogFrontModel.ArriveFront(1f);
            float nothingCleared = VisorFogFrontModel.ClearFront(0f);
            foreach (float noise in Noises)
            for (int step = 0; step <= 20; step++)
            foreach (float clearOrder in new[] { 0f, 0.5f, 1f })
            {
                float order = step / 20f;
                assert(VisorFogFrontModel.Amount(noArrival, nothingCleared, order, clearOrder, noise) == 0f,
                    $"VF-ARRIVE: with no peak the glass is clear (arrive order {order}, clear order {clearOrder}, noise {noise}).");
                assert(Near(VisorFogFrontModel.Amount(fullArrival, nothingCleared, order, clearOrder, noise), 1f),
                    $"VF-ARRIVE: at full peak with nothing cleared the fog is full (arrive order {order}, clear order {clearOrder}, noise {noise}).");
            }

            foreach (float noise in Noises)
            for (int orderStep = 0; orderStep <= 20; orderStep++)
            {
                float order = orderStep / 20f;
                float previous = 0f;
                bool thickens = true;
                for (int peakStep = 0; peakStep <= 100; peakStep++)
                {
                    float amount = VisorFogFrontModel.Amount(
                        VisorFogFrontModel.ArriveFront(peakStep / 100f), nothingCleared, order, 0f, noise);
                    thickens &= amount >= previous - 0.000001f;
                    previous = amount;
                }

                assert(thickens, $"VF-ARRIVE: at arrive order {order}, noise {noise} the fog never thins as the peak grows.");
            }

            foreach (float noise in Noises)
            for (int peakStep = 0; peakStep <= 20; peakStep++)
            {
                float front = VisorFogFrontModel.ArriveFront(peakStep / 20f);
                float previous = 1f;
                bool ordered = true;
                for (int orderStep = 0; orderStep <= 100; orderStep++)
                {
                    float amount = VisorFogFrontModel.Amount(front, nothingCleared, orderStep / 100f, 0f, noise);
                    ordered &= amount <= previous + 0.000001f;
                    previous = amount;
                }

                assert(ordered, $"VF-ARRIVE: at peak {peakStep / 20f}, noise {noise} a lower arrive order is never less fogged.");
            }

            float partway = VisorFogFrontModel.ArriveFront(0.4f);
            assert(VisorFogFrontModel.Amount(partway, nothingCleared, 0f, 0f, 0.5f) > 0.9f
                && VisorFogFrontModel.Amount(partway, nothingCleared, 1f, 0f, 0.5f) == 0f,
                "VF-ARRIVE: part-way in, the first arrive orders are fogged and the last still clear: the fog arrives from a place.");
            float darkAtFront = VisorFogFrontModel.Amount(partway, nothingCleared, 0.6f, 0f, 0f);
            float brightAtFront = VisorFogFrontModel.Amount(partway, nothingCleared, 0.6f, 0f, 1f);
            assert(darkAtFront > 0f && brightAtFront == 0f,
                $"VF-ARRIVE: at the front the noise decides: dark noise has fogged the glass and bright noise not yet (dark {darkAtFront}, bright {brightAtFront}).");

            bool raggedBounded = true;
            for (int step = 0; step <= 20; step++)
            foreach (float noise in new[] { -1f, 0f, 0.5f, 1f, 2f, float.NaN })
            {
                float ragged = VisorFogFrontModel.RaggedOrder(step / 10f - 0.5f, noise);
                raggedBounded &= ragged >= 0f && ragged <= 1f;
            }

            assert(raggedBounded, "VF-ARRIVE: a ragged order stays in [0,1] for any order and noise.");
            assert(VisorFogFrontModel.Amount(float.NaN, nothingCleared, 0f, 0f, 0.5f) == 0f
                && VisorFogFrontModel.Amount(fullArrival, nothingCleared, float.NaN, float.NaN, float.NaN) == 1f,
                "VF-ARRIVE: a NaN front reads as no fog; NaN orders and noise read as 0.");
        }

        private static void TheRimFogsFirstAndDriesLast(Action<bool, string> assert)
        {
            float share = VisorFogFrontModel.RimShare(true);
            assert(share > 0f && share < 1f && VisorFogFrontModel.RimShare(false) == 0f,
                "VF-ORDER: with a rim source the live rim and the authored map share the orders; without one the rim has no share.");

            foreach (float map in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
            {
                float previousArrive = float.PositiveInfinity;
                float previousClear = float.NegativeInfinity;
                bool arriveFalls = true;
                bool clearRises = true;
                bool bounded = true;
                for (int step = 0; step <= 100; step++)
                {
                    float rimNear = step / 100f;
                    float arrive = VisorFogFrontModel.ArriveOrder(rimNear, map, share);
                    float clear = VisorFogFrontModel.ClearOrder(rimNear, map, share);
                    arriveFalls &= arrive <= previousArrive;
                    clearRises &= clear >= previousClear;
                    bounded &= arrive >= 0f && arrive <= 1f && clear >= 0f && clear <= 1f;
                    previousArrive = arrive;
                    previousClear = clear;
                }

                assert(arriveFalls && VisorFogFrontModel.ArriveOrder(1f, map, share) < VisorFogFrontModel.ArriveOrder(0f, map, share),
                    $"VF-ORDER: map {map}: the arrive order falls toward the helmet edge, so the rim fogs first.");
                assert(clearRises && VisorFogFrontModel.ClearOrder(1f, map, share) > VisorFogFrontModel.ClearOrder(0f, map, share),
                    $"VF-ORDER: map {map}: the clear order rises toward the helmet edge, so the rim dries last.");
                assert(bounded, $"VF-ORDER: map {map}: both orders stay in [0,1].");
            }

            assert(VisorFogFrontModel.ArriveOrder(0.5f, 0.2f, share) < VisorFogFrontModel.ArriveOrder(0.5f, 0.8f, share)
                && VisorFogFrontModel.ClearOrder(0.5f, 0.2f, share) < VisorFogFrontModel.ClearOrder(0.5f, 0.8f, share),
                "VF-ORDER: at the same distance from the rim the authored map still orders the glass: its character survives the mix.");

            bool fallback = true;
            for (int rimStep = 0; rimStep <= 10; rimStep++)
            for (int mapStep = 0; mapStep <= 10; mapStep++)
            {
                float rimNear = rimStep / 10f;
                float map = mapStep / 10f;
                fallback &= VisorFogFrontModel.ArriveOrder(rimNear, map, VisorFogFrontModel.RimShare(false)) == map
                    && VisorFogFrontModel.ClearOrder(rimNear, map, VisorFogFrontModel.RimShare(false)) == map;
            }

            assert(fallback,
                "VF-ORDER: without a rim source both orders are the authored map, wherever the rim mask says the helmet is.");

            bool sanitised = VisorFogFrontModel.ArriveOrder(float.NaN, 0.5f, share) == VisorFogFrontModel.ArriveOrder(0f, 0.5f, share)
                && VisorFogFrontModel.ClearOrder(float.NaN, 0.5f, share) == VisorFogFrontModel.ClearOrder(0f, 0.5f, share);
            float[] wild = { -1f, 2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            foreach (float rimNear in wild)
            foreach (float map in wild)
            foreach (float rimShare in new[] { share, -1f, 2f, float.NaN })
            {
                float arrive = VisorFogFrontModel.ArriveOrder(rimNear, map, rimShare);
                float clear = VisorFogFrontModel.ClearOrder(rimNear, map, rimShare);
                sanitised &= arrive >= 0f && arrive <= 1f && clear >= 0f && clear <= 1f;
            }

            assert(sanitised,
                "VF-ORDER: out-of-range or NaN rim, map and share keep both orders in [0,1]; a NaN rimNear reads as the glass centre.");

            const float grey = 0.5f;
            float rimIn = VisorFogFrontModel.ArriveOrder(1f, grey, share);
            float rimOut = VisorFogFrontModel.ClearOrder(1f, grey, share);
            float centreIn = VisorFogFrontModel.ArriveOrder(0f, grey, share);
            float centreOut = VisorFogFrontModel.ClearOrder(0f, grey, share);
            float partway = VisorFogFrontModel.ArriveFront(0.4f);
            float nothingCleared = VisorFogFrontModel.ClearFront(0f);
            float full = VisorFogFrontModel.ArriveFront(1f);
            float halfCleared = VisorFogFrontModel.ClearFront(0.5f);
            assert(VisorFogFrontModel.Amount(partway, nothingCleared, rimIn, rimOut, 0.5f) > 0f
                && VisorFogFrontModel.Amount(partway, nothingCleared, centreIn, centreOut, 0.5f) == 0f,
                "VF-ORDER: part-way in on a mid-grey map the glass at the helmet edge is fogged and the centre still clear: weather fog creeps in from the rim.");
            assert(Near(VisorFogFrontModel.Amount(full, halfCleared, rimIn, rimOut, 0.5f), 1f)
                && VisorFogFrontModel.Amount(full, halfCleared, centreIn, centreOut, 0.5f) == 0f,
                "VF-ORDER: half-way through the clearing on a mid-grey map the centre is clear and the helmet edge still fully fogged: the fog dries back toward the rim.");
            foreach (float noise in Noises)
                assert(VisorFogFrontModel.Amount(partway, nothingCleared, rimIn, rimOut, noise)
                    > VisorFogFrontModel.Amount(partway, nothingCleared, centreIn, centreOut, noise)
                    && VisorFogFrontModel.Amount(full, halfCleared, rimIn, rimOut, noise)
                    > VisorFogFrontModel.Amount(full, halfCleared, centreIn, centreOut, noise),
                    $"VF-ORDER: at noise {noise} the helmet edge holds more fog than the centre both arriving and clearing.");
        }

        private sealed class FogTicker
        {
            internal bool SteamSource;
            internal bool Mirror;
            internal float Haze;
            internal float Peak;

            // The stage's tick order for the latches, the haze and the peak.
            internal void Run(float steam, bool foggyHaze, float rightDot, int frames)
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    SteamSource = VisorFogFrontModel.LatchSteamSource(SteamSource, Peak, steam, foggyHaze);
                    Mirror = VisorFogFrontModel.LatchMirror(Mirror, Peak, VisorFogFrontModel.ValveOnRight(rightDot));
                    Haze = VisorFogModel.StepIntensity(Haze,
                        VisorFogModel.TargetIntensity(true, true, true, steam, foggyHaze), FrameDelta, false, false);
                    Peak = VisorFogFrontModel.StepPeak(Peak, Haze);
                }
            }
        }

        private static void TheSourceAndSideLatchOnlyWhileTheGlassIsClear(Action<bool, string> assert)
        {
            assert(VisorFogFrontModel.SteamLeads(0.01f, false) && VisorFogFrontModel.SteamLeads(1f, false)
                && !VisorFogFrontModel.SteamLeads(0f, false) && !VisorFogFrontModel.SteamLeads(-1f, false)
                && !VisorFogFrontModel.SteamLeads(float.NaN, false),
                "VF-SOURCE: without Foggy haze any steam leads the arrival.");
            assert(VisorFogFrontModel.SteamLeads(0.5f, true) && VisorFogFrontModel.SteamLeads(1f, true)
                && !VisorFogFrontModel.SteamLeads(VisorFogModel.FoggyIntensity, true) && !VisorFogFrontModel.SteamLeads(0.2f, true),
                "VF-SOURCE: with Foggy haze steam leads only when it is denser than the Foggy haze.");

            foreach (bool current in new[] { false, true })
            {
                foreach (float clearPeak in new[] { 0f, VisorFogModel.ActiveEpsilon, -1f, float.NaN })
                    assert(VisorFogFrontModel.LatchSteamSource(current, clearPeak, 1f, false)
                        && !VisorFogFrontModel.LatchSteamSource(current, clearPeak, 0f, true)
                        && VisorFogFrontModel.LatchMirror(current, clearPeak, true)
                        && !VisorFogFrontModel.LatchMirror(current, clearPeak, false),
                        $"VF-SOURCE: on clear glass (peak {clearPeak}) the source and side follow this tick's steam and valve, whatever was latched ({current}).");
                foreach (float fogPeak in new[] { 0.01f, 0.4f, 1f, float.PositiveInfinity })
                    assert(VisorFogFrontModel.LatchSteamSource(current, fogPeak, 1f, false) == current
                        && VisorFogFrontModel.LatchSteamSource(current, fogPeak, 0f, true) == current
                        && VisorFogFrontModel.LatchMirror(current, fogPeak, true) == current
                        && VisorFogFrontModel.LatchMirror(current, fogPeak, false) == current,
                        $"VF-SOURCE: with fog on the glass (peak {fogPeak}) the latched source and side ({current}) hold.");
            }

            var fog = new FogTicker();
            fog.Run(0f, true, 1f, 300);
            assert(!fog.SteamSource && fog.Peak == VisorFogModel.FoggyIntensity,
                "VF-SOURCE: Foggy weather alone arrives along the rim map.");
            fog.Run(1f, true, -1f, 180);
            assert(!fog.SteamSource && fog.Mirror && fog.Peak == 1f,
                "VF-SOURCE: steam joining fog already on the glass keeps the rim map and the latched side and pushes the same front further.");
            fog.Run(0f, false, -1f, 1200);
            assert(fog.Haze == 0f && fog.Peak == 0f,
                "VF-SOURCE: twenty seconds out of the fog clear the glass and reset the peak.");
            fog.Run(1f, false, -1f, 1);
            assert(fog.SteamSource && !fog.Mirror && fog.Peak > 0f,
                "VF-SOURCE: the next arrival on clear glass latches the steam side map, unmirrored for a valve on the left.");
            fog.Run(1f, false, 1f, 120);
            assert(fog.SteamSource && !fog.Mirror,
                "VF-SOURCE: turning so the valve is on the right does not move steam already on the glass.");

            assert(VisorFogFrontModel.ValveOnRight(0.5f) && VisorFogFrontModel.ValveOnRight(float.PositiveInfinity)
                && !VisorFogFrontModel.ValveOnRight(-0.5f) && !VisorFogFrontModel.ValveOnRight(0f)
                && !VisorFogFrontModel.ValveOnRight(float.NaN) && !VisorFogFrontModel.ValveOnRight(float.NegativeInfinity),
                "VF-SOURCE: the valve is on the right only for a positive dot with the camera's right; level and NaN read as the left.");
            for (int step = 0; step <= 20; step++)
            {
                float u = step / 20f;
                assert(VisorFogFrontModel.SideU(u, false) == u && Near(VisorFogFrontModel.SideU(u, true), 1f - u),
                    $"VF-SOURCE: the side map reads u as is for a valve on the left and mirrored for one on the right (u {u}).");
            }

            assert(VisorFogFrontModel.SideU(-1f, false) == 0f && VisorFogFrontModel.SideU(2f, false) == 1f
                && VisorFogFrontModel.SideU(float.NaN, false) == 0f && VisorFogFrontModel.SideU(2f, true) == 0f,
                "VF-SOURCE: the side map's u clamps to [0,1], NaN as 0.");
        }

        private static void TheFogClearsFromItsPeakAlongTheClearOrder(Action<bool, string> assert)
        {
            assert(VisorFogFrontModel.StepPeak(0f, 0.5f) == 0.5f && VisorFogFrontModel.StepPeak(0.5f, 0.8f) == 0.8f,
                "VF-LEAVE: the peak follows the haze up.");
            assert(VisorFogFrontModel.StepPeak(0.8f, 0.5f) == 0.8f && VisorFogFrontModel.StepPeak(0.8f, 0.002f) == 0.8f,
                "VF-LEAVE: the peak holds while the haze falls.");
            assert(VisorFogFrontModel.StepPeak(0.8f, VisorFogModel.ActiveEpsilon) == 0f && VisorFogFrontModel.StepPeak(0.8f, 0f) == 0f
                && VisorFogFrontModel.StepPeak(0.8f, -1f) == 0f && VisorFogFrontModel.StepPeak(0.8f, float.NaN) == 0f,
                "VF-LEAVE: the peak resets once the haze is at or under ActiveEpsilon (NaN as 0), so the next arrival starts fresh.");
            assert(VisorFogFrontModel.StepPeak(float.NaN, 0.5f) == 0.5f && VisorFogFrontModel.StepPeak(2f, 0.5f) == 1f
                && VisorFogFrontModel.StepPeak(0.2f, 2f) == 1f,
                "VF-LEAVE: the peak and the haze clamp to [0,1], NaN as 0.");

            float haze = 1f;
            float peak = 1f;
            float previousProgress = 0f;
            bool held = true;
            bool clearing = true;
            int frames = 0;
            while (peak > 0f && frames < 5000)
            {
                haze = VisorFogModel.StepIntensity(haze, 0f, FrameDelta, false, false);
                peak = VisorFogFrontModel.StepPeak(peak, haze);
                frames++;
                if (peak <= 0f)
                    break;

                float progress = VisorFogFrontModel.ClearProgress(peak, haze);
                held &= peak == 1f;
                clearing &= progress >= previousProgress && progress <= 1f;
                previousProgress = progress;
            }

            assert(held && clearing && WithinOneStep(frames, VisorFogModel.FogOutSeconds),
                $"VF-LEAVE: as the haze falls the peak holds and the clear progress only grows, until the glass is clear after FogOutSeconds (took {frames} steps).");

            foreach (float top in new[] { 0.01f, 0.4f, 1f })
            {
                assert(VisorFogFrontModel.ClearProgress(top, top) == 0f && VisorFogFrontModel.ClearProgress(top, 0f) == 1f,
                    $"VF-LEAVE: at peak {top} nothing is cleared at the peak and everything is with no haze left.");
                float previous = 0f;
                bool rises = true;
                for (int step = 0; step <= 100; step++)
                {
                    float progress = VisorFogFrontModel.ClearProgress(top, top * (1f - step / 100f));
                    rises &= progress >= previous;
                    previous = progress;
                }

                assert(rises, $"VF-LEAVE: at peak {top} the clear progress never falls as the haze falls.");
            }

            assert(VisorFogFrontModel.ClearProgress(0f, 0.5f) == 0f && VisorFogFrontModel.ClearProgress(VisorFogModel.ActiveEpsilon, 0f) == 0f
                && VisorFogFrontModel.ClearProgress(float.NaN, 0f) == 0f && VisorFogFrontModel.ClearProgress(0.5f, 0.8f) == 0f,
                "VF-LEAVE: without a peak, or with haze above it, nothing is cleared.");

            float full = VisorFogFrontModel.ArriveFront(1f);
            foreach (float noise in Noises)
            {
                for (int progressStep = 0; progressStep <= 20; progressStep++)
                {
                    float clearFront = VisorFogFrontModel.ClearFront(progressStep / 20f);
                    float previous = 0f;
                    bool ordered = true;
                    for (int orderStep = 0; orderStep <= 100; orderStep++)
                    {
                        float amount = VisorFogFrontModel.Amount(full, clearFront, 0f, orderStep / 100f, noise);
                        ordered &= amount >= previous - 0.000001f;
                        previous = amount;
                    }

                    assert(ordered, $"VF-LEAVE: at clear progress {progressStep / 20f}, noise {noise} a lower clear order is never less cleared.");
                }

                for (int orderStep = 0; orderStep <= 20; orderStep++)
                {
                    float order = orderStep / 20f;
                    float previous = 1f;
                    bool thins = true;
                    for (int progressStep = 0; progressStep <= 100; progressStep++)
                    {
                        float amount = VisorFogFrontModel.Amount(full, VisorFogFrontModel.ClearFront(progressStep / 100f), 0f, order, noise);
                        thins &= amount <= previous + 0.000001f;
                        previous = amount;
                    }

                    assert(thins, $"VF-LEAVE: at clear order {order}, noise {noise} the fog never thickens as the clearing goes on.");
                }
            }

            float allCleared = VisorFogFrontModel.ClearFront(1f);
            foreach (float noise in Noises)
            foreach (float top in new[] { 0.1f, 0.4f, 1f })
            for (int step = 0; step <= 10; step++)
            foreach (float clearOrder in new[] { 0f, 0.5f, 1f })
                assert(VisorFogFrontModel.Amount(VisorFogFrontModel.ArriveFront(top), allCleared, step / 10f, clearOrder, noise) == 0f,
                    $"VF-LEAVE: fully cleared, no fog is left (peak {top}, arrive order {step / 10f}, clear order {clearOrder}, noise {noise}).");

            float centreCleared = VisorFogFrontModel.ClearFront(0.4f);
            assert(VisorFogFrontModel.Amount(full, centreCleared, 0f, 0f, 0.5f) == 0f
                && VisorFogFrontModel.Amount(full, centreCleared, 0f, 1f, 0.5f) == 1f,
                "VF-LEAVE: part-way through the clearing the first clear orders (the warm centre) are clear and the last still fogged.");
            float islands = VisorFogFrontModel.ClearFront(0.5f);
            float denseIsland = VisorFogFrontModel.Amount(full, islands, 0f, 0.6f, 0f);
            float thinWisp = VisorFogFrontModel.Amount(full, islands, 0f, 0.6f, 1f);
            assert(denseIsland > thinWisp,
                $"VF-LEAVE: at the clear front dense noise holds on while thin noise clears (dense {denseIsland}, thin {thinWisp}).");

            float nearlyClear = VisorFogFrontModel.ClearFront(VisorFogFrontModel.ClearProgress(1f, VisorFogModel.ActiveEpsilon * 1.5f));
            foreach (float noise in Noises)
            for (int step = 0; step <= 10; step++)
            {
                float left = VisorFogFrontModel.Amount(full, nearlyClear, 0f, step / 10f, noise);
                assert(left <= 0.001f,
                    $"VF-LEAVE: just before the peak resets almost no fog is left, so the reset never pops (clear order {step / 10f}, noise {noise}, left {left}).");
            }

            foreach (float noise in Noises)
            foreach (float top in new[] { 0.3f, 0.7f, 1f })
            for (int step = 0; step <= 10; step++)
            {
                float front = VisorFogFrontModel.ArriveFront(top);
                float order = step / 10f;
                assert(VisorFogFrontModel.Amount(front, VisorFogFrontModel.ClearFront(0f), order, 1f - order, noise)
                    == VisorFogFrontModel.Arrived(front, VisorFogFrontModel.RaggedOrder(order, noise)),
                    $"VF-LEAVE: with the haze back at its peak the amount is the arrival alone (peak {top}, arrive order {order}, noise {noise}).");
            }

            foreach (float noise in Noises)
            for (int step = 0; step <= 10; step++)
            {
                float arriveOrder = step / 10f;
                float clearOrder = 1f - arriveOrder;
                float sweepPeak = 0.6f;
                float previous = -1f;
                float largestJump = 0f;
                for (int hazeStep = 200; hazeStep <= 1000; hazeStep++)
                {
                    float sweepHaze = hazeStep / 1000f;
                    sweepPeak = VisorFogFrontModel.StepPeak(sweepPeak, sweepHaze);
                    float amount = VisorFogFrontModel.Amount(VisorFogFrontModel.ArriveFront(sweepPeak),
                        VisorFogFrontModel.ClearFront(VisorFogFrontModel.ClearProgress(sweepPeak, sweepHaze)), arriveOrder, clearOrder, noise);
                    if (previous >= 0f)
                        largestJump = Math.Max(largestJump, Math.Abs(amount - previous));
                    previous = amount;
                }

                assert(largestJump <= 0.05f,
                    $"VF-LEAVE: haze climbing from 0.2 back past its 0.6 peak never jumps the fog (arrive order {arriveOrder}, noise {noise}, largest step {largestJump}).");
            }
        }

        private static void BeadsFormInDenseFogWhereItHasArrived(Action<bool, string> assert)
        {
            const float fullRate = VisorFogBeadModel.BeadsPerSecond;
            assert(VisorFogBeadModel.Rate(0f, 1f) == 0f && VisorFogBeadModel.Rate(0.2f, 1f) == 0f
                && VisorFogBeadModel.Rate(VisorFogBeadModel.BeadStartHaze, 1f) == 0f
                && VisorFogBeadModel.Rate(float.NaN, 1f) == 0f && VisorFogBeadModel.Rate(-1f, 1f) == 0f,
                "VF-BEAD: no beads form at or under BeadStartHaze (NaN haze as 0).");
            assert(VisorFogBeadModel.Rate(VisorFogBeadModel.BeadFullHaze, 1f) == fullRate && VisorFogBeadModel.Rate(1f, 1f) == fullRate
                && VisorFogBeadModel.Rate(2f, 1f) == fullRate,
                "VF-BEAD: beads form at BeadsPerSecond at and over BeadFullHaze.");
            float previousRate = 0f;
            for (int step = 0; step <= 100; step++)
            {
                float haze = step / 100f;
                float rate = VisorFogBeadModel.Rate(haze, 1f);
                assert(rate >= previousRate && rate <= fullRate,
                    $"VF-BEAD: the bead rate never falls as the haze grows (haze {haze}, rate {rate}).");
                previousRate = rate;
                assert(VisorFogBeadModel.Rate(haze, 0f) == 0f && VisorFogBeadModel.Rate(haze, -1f) == 0f,
                    $"VF-BEAD: strength 0 forms no beads (haze {haze}).");
                assert(VisorFogBeadModel.Rate(haze, 2f) == rate && VisorFogBeadModel.Rate(haze, float.NaN) == rate
                    && Near(VisorFogBeadModel.Rate(haze, 0.5f), 0.5f * rate, 0.00001f),
                    $"VF-BEAD: strength below 1 thins the beads and strength 2 never raises them past the full rate (haze {haze}).");
            }

            float partialRate = VisorFogBeadModel.Rate(0.55f, 1f);
            assert(partialRate > 0f && partialRate < fullRate,
                $"VF-BEAD: between the start and the full haze beads form at a partial rate (got {partialRate}).");

            assert(VisorFogBeadModel.Wipe(0f) == 0f && VisorFogBeadModel.Wipe(-1f) == 0f && VisorFogBeadModel.Wipe(float.NaN) == 0f,
                "VF-BEAD: dry glass wipes no fog.");
            assert(VisorFogBeadModel.Wipe(1f / VisorFogBeadModel.BeadClearGain) == VisorFogBeadModel.BeadClear
                && VisorFogBeadModel.Wipe(1f) == VisorFogBeadModel.BeadClear
                && VisorFogBeadModel.Wipe(float.PositiveInfinity) == VisorFogBeadModel.BeadClear,
                "VF-BEAD: from a quarter of full rain height a bead or its trail wipes BeadClear of the fog, and never more.");
            float previousWipe = 0f;
            bool wipeRises = true;
            for (int step = 0; step <= 100; step++)
            {
                float wipe = VisorFogBeadModel.Wipe(step / 100f);
                wipeRises &= wipe >= previousWipe && wipe <= VisorFogBeadModel.BeadClear;
                previousWipe = wipe;
            }

            float film = VisorFogBeadModel.Wipe(0.1f);
            assert(wipeRises && film > 0f && film < VisorFogBeadModel.BeadClear,
                "VF-BEAD: a thicker rain height never wipes less, and a thin film wipes part of the fog.");

            assert(VisorFogBeadModel.ApproxRimNear(0.5f, 1f) == 1f && VisorFogBeadModel.ApproxRimNear(0.5f, 0f) == 1f,
                "VF-BEAD: the guessed rim is full on the helmet's top band and chin piece at rest.");
            float previousNear = 1f;
            bool fadesFromTop = true;
            bool guessBounded = true;
            for (int step = 0; step <= 50; step++)
            {
                float near = VisorFogBeadModel.ApproxRimNear(0.5f, 1f - step / 100f);
                fadesFromTop &= near <= previousNear;
                previousNear = near;
            }

            assert(fadesFromTop && VisorFogBeadModel.ApproxRimNear(0.5f, 0.5f) == 0f,
                "VF-BEAD: down the middle from the top band the guessed rim only fades, and it is gone at the frame centre.");
            bool sidesFollowTheGlass = true;
            for (int step = 0; step <= 10; step++)
            {
                float v = 0.3f + 0.4f * step / 10f;
                float edge = VisorFogFrontModel.GlassEdgeNear(0f, v, VisorFogBeadModel.RestAspect);
                sidesFollowTheGlass &= edge > 0f && VisorFogBeadModel.ApproxRimNear(0f, v) == edge
                    && VisorFogBeadModel.ApproxRimNear(1f, v) == VisorFogFrontModel.GlassEdgeNear(1f, v, VisorFogBeadModel.RestAspect);
            }

            assert(sidesFollowTheGlass,
                "VF-BEAD: away from the helmet the guessed rim at the left and right edges is the glass edge, so beads follow the fog in from the sides.");
            bool oneProfile = true;
            for (int step = 0; step <= 30; step++)
            {
                float gap = step / 100f;
                oneProfile &= Near(VisorFogBeadModel.ApproxSoftRim(0.5f, 1f - VisorFogBeadModel.TopBandCentreHeight - gap),
                    VisorFogBeadModel.ApproxSoftRim(0.5f, VisorFogBeadModel.ChinHeight + gap), 0.0001f);
            }

            assert(oneProfile,
                "VF-BEAD: the guessed soft rim has one profile along the helmet edge: as far under the top band as over the chin piece, it reads the same.");
            foreach (float u in new[] { -1f, 0f, 0.25f, 0.5f, 0.75f, 1f, 2f, float.NaN })
            foreach (float v in new[] { -1f, 0f, 0.1f, 0.5f, 0.9f, 1f, 2f, float.NaN })
            {
                float near = VisorFogBeadModel.ApproxRimNear(u, v);
                guessBounded &= near >= 0f && near <= 1f;
            }

            assert(guessBounded, "VF-BEAD: the guessed rim stays in [0,1] for any position, NaN and out-of-frame included.");

            const float underTopBandV = 0.88f; // just under the helmet's top band at the frame centre
            const float aboveChinV = 0.13f; // just above the helmet's chin piece
            float foggy = VisorFogFrontModel.ArriveFront(VisorFogModel.FoggyIntensity);
            float underTopBand = VisorFogBeadModel.SpawnWeight(0.5f, underTopBandV, foggy, 0f, false, false);
            float aboveChin = VisorFogBeadModel.SpawnWeight(0.5f, aboveChinV, foggy, 0f, false, false);
            float centre = VisorFogBeadModel.SpawnWeight(0.5f, 0.5f, foggy, 0f, false, false);
            float sides = Math.Max(VisorFogBeadModel.SpawnWeight(0.02f, 0.5f, foggy, 0f, false, false),
                VisorFogBeadModel.SpawnWeight(0.98f, 0.5f, foggy, 0f, false, false));
            assert(underTopBand > sides && aboveChin > sides && sides > centre,
                $"VF-BEAD: at Foggy steady state the glass under the top band and above the chin outweighs the mid-left and mid-right edges, which outweigh the centre (band {underTopBand}, chin {aboveChin}, sides {sides}, centre {centre}).");
            assert(centre == 0f,
                "VF-BEAD: at Foggy steady state the guessed fog at the centre is 0, so no beads form on that clear glass.");

            float early = VisorFogFrontModel.ArriveFront(0.1f);
            assert(VisorFogBeadModel.SpawnWeight(0.02f, 0.5f, early, 0f, true, false) > 0f
                && VisorFogBeadModel.SpawnWeight(0.98f, 0.5f, early, 0f, true, false) == 0f
                && VisorFogBeadModel.SpawnWeight(0.98f, 0.5f, early, 0f, true, true) > 0f
                && VisorFogBeadModel.SpawnWeight(0.02f, 0.5f, early, 0f, true, true) == 0f,
                "VF-BEAD: steam forms beads on the valve's side it has reached, mirrored for a valve on the right.");
            float fullArrival = VisorFogFrontModel.ArriveFront(1f);
            float halfCleared = VisorFogFrontModel.ClearFront(0.5f);
            float clearingCentre = VisorFogBeadModel.SpawnWeight(0.5f, 0.5f, fullArrival, halfCleared, false, false);
            float clearingSide = VisorFogBeadModel.SpawnWeight(0.02f, 0.5f, fullArrival, halfCleared, false, false);
            float clearingBand = VisorFogBeadModel.SpawnWeight(0.5f, underTopBandV, fullArrival, halfCleared, false, false);
            float clearingChin = VisorFogBeadModel.SpawnWeight(0.5f, aboveChinV, fullArrival, halfCleared, false, false);
            assert(clearingCentre == 0f && clearingBand > clearingSide && clearingChin > clearingSide,
                $"VF-BEAD: as the fog dries back toward the helmet and the glass edge, beads stop forming at the centre first and keep forming longest by the top band and the chin (side {clearingSide}, band {clearingBand}, chin {clearingChin}).");
            float allCleared = VisorFogFrontModel.ClearFront(1f);
            for (int step = 0; step <= 10; step++)
            foreach (bool steamSource in new[] { false, true })
                assert(VisorFogBeadModel.SpawnWeight(step / 10f, 1f - step / 10f, fullArrival, allCleared, steamSource, false) == 0f
                    && VisorFogBeadModel.SpawnWeight(step / 10f, 0.5f, 0f, 0f, steamSource, true) == 0f,
                    $"VF-BEAD: no beads form on cleared glass or before any fog arrived (u {step / 10f}, steam {steamSource}).");

            try
            {
                VisorFogBeadLink.Clear();
                assert(!VisorFogBeadLink.Live && VisorFogBeadLink.Rate == 0f && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) == 0f,
                    "VF-BEAD: a cleared link is not live, asks for no beads and places none.");
                float front = VisorFogFrontModel.ArriveFront(0.5f);
                VisorFogBeadLink.Publish(true, 3f, front, 0f, false, false);
                assert(VisorFogBeadLink.Live && VisorFogBeadLink.Rate == 3f
                    && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) == VisorFogBeadModel.SpawnWeight(0.5f, underTopBandV, front, 0f, false, false)
                    && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) > 0f && VisorFogBeadLink.SpawnWeight(0.5f, 0.5f) == 0f,
                    "VF-BEAD: a live publication hands its rate and its fronts' bead placement to the rain stage.");
                VisorFogBeadLink.Publish(false, 3f, front, 0f, false, false);
                assert(!VisorFogBeadLink.Live && VisorFogBeadLink.Rate == 0f && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) == 0f,
                    "VF-BEAD: a publication that is not live reads as no beads anywhere, whatever rate it carried.");
                VisorFogBeadLink.Publish(true, float.NaN, float.NaN, float.NaN, false, false);
                assert(VisorFogBeadLink.Live && VisorFogBeadLink.Rate == 0f && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) == 0f,
                    "VF-BEAD: a NaN rate and NaN fronts read as 0.");
                VisorFogBeadLink.Publish(true, 100f, 100f, 0f, true, true);
                assert(VisorFogBeadLink.Rate == VisorFogBeadModel.BeadsPerSecond && VisorFogBeadLink.SpawnWeight(0f, 0f) == 1f,
                    "VF-BEAD: the published rate and arrive front clamp to their full values.");
                VisorFogBeadLink.Clear();
                assert(!VisorFogBeadLink.Live && VisorFogBeadLink.Rate == 0f && VisorFogBeadLink.SpawnWeight(0.5f, underTopBandV) == 0f,
                    "VF-BEAD: Clear after a live publication leaves the link not live, asking for no beads and placing none.");
            }
            finally
            {
                VisorFogBeadLink.Clear();
            }
        }

        private static void TheSteamBloomPlaysOncePerDenseArrival(Action<bool, string> assert)
        {
            const float rise = VisorFogFrontModel.BloomRiseSeconds;
            const float total = VisorFogFrontModel.BloomSeconds;
            const float reach = VisorFogFrontModel.BloomReach;
            assert(VisorFogFrontModel.BloomFront(0f) == 0f && VisorFogFrontModel.BloomFront(total) == 0f,
                "VF-BLOOM: the bloom front starts at 0 and is back at 0 when the bloom ends.");
            assert(VisorFogFrontModel.BloomFront(rise) == reach,
                "VF-BLOOM: the bloom front reaches BloomReach once it has crossed the glass, at BloomRiseSeconds.");
            float previous = 0f;
            bool rises = true;
            for (int step = 0; step <= 300; step++)
            {
                float front = VisorFogFrontModel.BloomFront(step == 300 ? rise : rise * step / 300f);
                rises &= front >= previous && front <= reach;
                previous = front;
            }

            bool falls = true;
            for (int step = 0; step <= 1000; step++)
            {
                float front = VisorFogFrontModel.BloomFront(step == 0 ? rise : rise + (total - rise) * step / 1000f);
                falls &= front <= previous && front >= 0f;
                previous = front;
            }

            assert(rises && falls,
                "VF-BLOOM: the bloom front only rises until BloomRiseSeconds and only falls after, within [0, BloomReach].");
            foreach (float idle in new[] { -1f, -0.001f, total, 10f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                assert(!VisorFogFrontModel.BloomPlaying(idle) && VisorFogFrontModel.BloomFront(idle) == 0f,
                    $"VF-BLOOM: a bloom that is not playing ({idle} s) has no front.");

            float[] orders = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 0.95f };
            var driedAt = new float[orders.Length];
            bool thinEdgeFirst = true;
            for (int index = 0; index < orders.Length; index++)
            {
                thinEdgeFirst &= VisorFogFrontModel.Arrived(VisorFogFrontModel.BloomFront(rise), orders[index]) > 0f;
                driedAt[index] = total;
                for (int step = 0; step <= 2800; step++)
                {
                    float sample = rise + (total - rise) * step / 2800f;
                    if (VisorFogFrontModel.Arrived(VisorFogFrontModel.BloomFront(sample), orders[index]) == 0f)
                    {
                        driedAt[index] = sample;
                        break;
                    }
                }
            }

            for (int index = 1; index < orders.Length; index++)
                thinEdgeFirst &= driedAt[index] <= driedAt[index - 1];
            assert(thinEdgeFirst && driedAt[orders.Length - 1] < driedAt[0],
                "VF-BLOOM: every order fogged at the peak dries back, the far, thin edge (higher order) no later than the orders nearer the valve.");

            bool armed = true;
            float seconds = -1f;
            int triggers = 0;
            for (int frame = 0; frame < 60; frame++)
                triggers += VisorFogFrontModel.StepBloom(ref armed, ref seconds, 0f, FrameDelta) ? 1 : 0;
            assert(triggers == 0 && armed && !VisorFogFrontModel.BloomPlaying(seconds),
                "VF-BLOOM: without steam the bloom waits armed and does not play.");

            int firstTrigger = -1;
            int playing = 0;
            for (int frame = 0; frame < 300; frame++)
            {
                if (VisorFogFrontModel.StepBloom(ref armed, ref seconds, 1f, FrameDelta))
                {
                    triggers++;
                    if (firstTrigger < 0)
                        firstTrigger = frame;
                }

                if (VisorFogFrontModel.BloomPlaying(seconds))
                    playing++;
            }

            assert(triggers == 1 && firstTrigger == 0,
                $"VF-BLOOM: dense steam triggers the bloom exactly once, on its first step (triggers {triggers}, first at {firstTrigger}).");
            assert(WithinOneStep(playing, VisorFogFrontModel.BloomSeconds) && !armed && !VisorFogFrontModel.BloomPlaying(seconds),
                $"VF-BLOOM: the bloom plays for BloomSeconds and stays disarmed while the steam stays dense ({playing} steps).");

            for (int frame = 0; frame < 300; frame++)
                triggers += VisorFogFrontModel.StepBloom(ref armed, ref seconds, 0.45f, FrameDelta) ? 1 : 0;
            for (int frame = 0; frame < 300; frame++)
                triggers += VisorFogFrontModel.StepBloom(ref armed, ref seconds, frame % 2 == 0 ? 0.45f : 0.8f, FrameDelta) ? 1 : 0;
            assert(triggers == 1 && !armed,
                "VF-BLOOM: steam hovering between the re-arm level and dense, or returning to dense from there, neither re-arms nor retriggers the bloom.");

            bool triggered = VisorFogFrontModel.StepBloom(ref armed, ref seconds, VisorFogFrontModel.BloomRearmIntensity, FrameDelta);
            assert(!triggered && armed && !VisorFogFrontModel.BloomPlaying(seconds),
                "VF-BLOOM: once the bloom has finished, steam at the re-arm level re-arms it without playing it.");
            triggered = VisorFogFrontModel.StepBloom(ref armed, ref seconds, VisorFogModel.DenseSteamIntensity, FrameDelta);
            assert(triggered && !armed && seconds == 0f && VisorFogFrontModel.BloomPlaying(seconds),
                "VF-BLOOM: re-armed, the next dense steam triggers the bloom again from its start.");

            int finishedAt = -1;
            int rearmedAt = -1;
            for (int frame = 0; frame < 300; frame++)
            {
                VisorFogFrontModel.StepBloom(ref armed, ref seconds, 0f, FrameDelta);
                if (finishedAt < 0 && !VisorFogFrontModel.BloomPlaying(seconds))
                    finishedAt = frame;
                if (rearmedAt < 0 && armed)
                    rearmedAt = frame;
            }

            assert(finishedAt > 0 && rearmedAt >= finishedAt,
                $"VF-BLOOM: steam gone mid-bloom re-arms it only once the bloom has finished (finished at step {finishedAt}, re-armed at {rearmedAt}).");

            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                bool idleArmed = true;
                float idleSeconds = -1f;
                bool fired = VisorFogFrontModel.StepBloom(ref idleArmed, ref idleSeconds, 1f, invalid);
                assert(!fired && idleArmed && idleSeconds == -1f,
                    $"VF-BLOOM: a step of {invalid} does not trigger the bloom.");
                bool playingArmed = false;
                float playingSeconds = 1f;
                fired = VisorFogFrontModel.StepBloom(ref playingArmed, ref playingSeconds, 0f, invalid);
                assert(!fired && !playingArmed && playingSeconds == 1f,
                    $"VF-BLOOM: a step of {invalid} neither advances nor re-arms a playing bloom.");
            }

            bool nanArmed = true;
            float nanSeconds = -1f;
            assert(!VisorFogFrontModel.StepBloom(ref nanArmed, ref nanSeconds, float.NaN, FrameDelta) && nanArmed,
                "VF-BLOOM: NaN steam reads as none and does not trigger the bloom.");

            float fullBloom = VisorFogFrontModel.BloomLayer(VisorFogFrontModel.BloomReach, 0f, 0f, 1f);
            assert(fullBloom > 0f && fullBloom <= VisorFogFrontModel.BloomOpacity
                && VisorFogFrontModel.BloomLayer(0f, 0.5f, 0.5f, 1f) == 0f
                && VisorFogFrontModel.BloomLayer(VisorFogFrontModel.BloomReach, 0f, 0f, 0f) == 0f,
                "VF-BLOOM: the bloom lays at most BloomOpacity at strength 1 where its front has arrived, nothing ahead of its front and nothing at strength 0.");
        }

        private static void TheWetEdgeRidesTheFrontAndSparesTheHelmet(Action<bool, string> assert)
        {
            const float peak = VisorFogFrontModel.EdgePeakCover;
            const float end = VisorFogFrontModel.EdgeEndCover;
            assert(VisorFogFrontModel.WetEdge(0f, 1f) == 0f && VisorFogFrontModel.WetEdge(-1f, 1f) == 0f
                && VisorFogFrontModel.WetEdge(float.NaN, 1f) == 0f,
                "VF-EDGE: there is no wet band where there is no fog (negative or NaN cover as 0).");
            foreach (float cover in new[] { end, 0.7f, 0.85f, 1f, 2f, float.PositiveInfinity })
                assert(VisorFogFrontModel.WetEdge(cover, 1f) == 0f,
                    $"VF-EDGE: fog of cover {cover}, at or above EdgeEndCover, has no band: only the thin front is wet.");
            assert(VisorFogFrontModel.WetEdge(peak, 1f) == 1f,
                "VF-EDGE: the band is strongest, in full, at EdgePeakCover.");

            float previous = 0f;
            bool rises = true;
            for (int step = 0; step <= 100; step++)
            {
                float band = VisorFogFrontModel.WetEdge(step == 100 ? peak : peak * step / 100f, 1f);
                rises &= band >= previous && band <= 1f;
                previous = band;
            }

            bool falls = true;
            for (int step = 0; step <= 100; step++)
            {
                float band = VisorFogFrontModel.WetEdge(step == 0 ? peak : peak + (end - peak) * step / 100f, 1f);
                falls &= band <= previous && band >= 0f;
                previous = band;
            }

            bool present = true;
            for (int step = 1; step < 100; step++)
                present &= VisorFogFrontModel.WetEdge(end * step / 100f, 1f) > 0f;
            assert(rises && falls && present,
                "VF-EDGE: the band rises from no fog to its peak at EdgePeakCover and falls to nothing at EdgeEndCover, present everywhere between.");

            bool strengthZero = true;
            bool strengthScales = true;
            for (int step = 0; step <= 100; step++)
            {
                float cover = step / 100f;
                float band = VisorFogFrontModel.WetEdge(cover, 1f);
                strengthZero &= VisorFogFrontModel.WetEdge(cover, 0f) == 0f && VisorFogFrontModel.WetEdge(cover, -1f) == 0f;
                strengthScales &= VisorFogFrontModel.WetEdge(cover, 2f) == band && VisorFogFrontModel.WetEdge(cover, float.NaN) == band
                    && Near(VisorFogFrontModel.WetEdge(cover, 0.5f), 0.5f * band);
            }

            assert(strengthZero, "VF-EDGE: at strength 0 (or below) there is no wet band at any cover.");
            assert(strengthScales,
                "VF-EDGE: strength below 1 thins the band, strength 2 never raises it past the tuned look, and a NaN strength is the default.");

            float fullCover = VisorFogModel.Cover(1f, 0f, 0f, 1f);
            float thinnedDensity = VisorFogModel.Density(1f, 1f - VisorFogModel.ThicknessDepth, VisorFogModel.CentreThickness, 0f, 0f, 0f, 1f);
            assert(VisorFogFrontModel.WetEdge(fullCover, 1f) == 0f && VisorFogFrontModel.WetEdge(thinnedDensity, 1f) > 0f,
                $"VF-EDGE: the band reads the cover before the grain, so full fog that the grain and the thickness thin into the band's range stays unbanded (thinned density {thinnedDensity}).");

            assert(VisorFogFrontModel.EdgeBendLength(0f) == 0f && VisorFogFrontModel.EdgeBendLength(-1f) == 0f
                && VisorFogFrontModel.EdgeBendLength(float.NaN) == 0f,
                "VF-EDGE: a flat cover bends nothing (a negative or NaN slope as flat).");
            float previousLength = 0f;
            bool bendGrows = true;
            for (int step = 0; step <= 200; step++)
            {
                float length = VisorFogFrontModel.EdgeBendLength(step / 10f);
                bendGrows &= length >= previousLength && length <= VisorFogFrontModel.EdgeBendMax;
                previousLength = length;
            }

            assert(bendGrows && VisorFogFrontModel.EdgeBendLength(1f) > 0f
                && VisorFogFrontModel.EdgeBendLength(1000f) == VisorFogFrontModel.EdgeBendMax
                && VisorFogFrontModel.EdgeBendLength(float.PositiveInfinity) == VisorFogFrontModel.EdgeBendMax,
                "VF-EDGE: the bend grows with the cover's slope and never passes EdgeBendMax, which a steep front reaches.");

            VisorFogFrontModel.EdgeBend(0f, 0f, 1f, 1f, out float flatX, out float flatY);
            VisorFogFrontModel.EdgeBend(4f, 0f, 0f, 1f, out float offBandX, out float offBandY);
            VisorFogFrontModel.EdgeBend(4f, 0f, 1f, 0f, out float byHelmetX, out float byHelmetY);
            VisorFogFrontModel.EdgeBend(float.NaN, float.PositiveInfinity, 1f, 1f, out float wildX, out float wildY);
            assert(flatX == 0f && flatY == 0f && offBandX == 0f && offBandY == 0f && byHelmetX == 0f && byHelmetY == 0f
                && wildX == 0f && wildY == 0f,
                "VF-EDGE: there is no bend where the cover is flat, off the band, where the rim fade has turned it off, or for a non-finite gradient.");
            VisorFogFrontModel.EdgeBend(3f, -4f, 0.5f, 1f, out float bendX, out float bendY);
            float bendLength = (float)Math.Sqrt(bendX * bendX + bendY * bendY);
            assert(bendX > 0f && bendY < 0f && Near(bendX * -4f, bendY * 3f, 0.000000001f)
                && Near(bendLength, 0.5f * VisorFogFrontModel.EdgeBendLength(5f), 0.0000001f),
                $"VF-EDGE: the bend points along the cover's gradient, as long as the slope's bend times the band (got {bendX}, {bendY}).");

            assert(VisorFogFrontModel.EdgeLight(0f, 1f, 1f, 1f) == 0f && VisorFogFrontModel.EdgeLight(1f, 0f, 1f, 1f) == 0f
                && VisorFogFrontModel.EdgeLight(1f, 1f, 0f, 0f) == 0f && VisorFogFrontModel.EdgeLight(1f, 1f, -1f, float.NaN) == 0f,
                "VF-EDGE: the band catches no light off the band, where the rim fade has turned it off, or over a black scene with no glow (negative or NaN as none).");
            bool lightGrows = VisorFogFrontModel.EdgeLight(1f, 1f, 0f, 0.5f) > 0f;
            float previousLight = 0f;
            for (int step = 0; step <= 20; step++)
            {
                float light = VisorFogFrontModel.EdgeLight(step / 20f, 1f, step / 20f, 0.2f);
                lightGrows &= light >= previousLight;
                previousLight = light;
            }

            assert(lightGrows, "VF-EDGE: the band's light grows with the band and the scene behind it, and the glow alone lights it over a black scene.");

            assert(VisorFogFrontModel.EdgeRimFade(0f) == 1f && VisorFogFrontModel.EdgeRimFade(VisorFogFrontModel.EdgeRimFadeStart) == 1f
                && VisorFogFrontModel.EdgeRimFade(VisorFogFrontModel.EdgeRimFadeEnd) == 0f && VisorFogFrontModel.EdgeRimFade(1f) == 0f,
                "VF-EDGE: the wet edge works in full on the open glass up to EdgeRimFadeStart and is gone from EdgeRimFadeEnd to the helmet edge.");
            float previousFade = 1f;
            bool fades = true;
            for (int step = 0; step <= 100; step++)
            {
                float fade = VisorFogFrontModel.EdgeRimFade(step / 100f);
                fades &= fade <= previousFade && fade >= 0f;
                previousFade = fade;
            }

            assert(fades && VisorFogFrontModel.EdgeRimFade(float.NaN) == 1f,
                "VF-EDGE: the fade never grows toward the helmet and stays in [0,1]; a NaN rimNear reads as the open glass.");
            bool resolvedBandUnbent = true;
            for (int step = 0; step <= 100; step++)
            {
                float underBand = 1f - VisorFogBeadModel.TopBandCentreHeight - VisorFogFrontModel.EdgeBendMax + 0.1f * step / 100f;
                float overChin = VisorFogBeadModel.ChinHeight + VisorFogFrontModel.EdgeBendMax - 0.09f * step / 100f;
                float topNear = VisorFogBeadModel.ApproxRimNear(0.5f, underBand);
                float chinNear = VisorFogBeadModel.ApproxRimNear(0.5f, overChin);
                VisorFogFrontModel.EdgeBend(1000f, -1000f, 1f, VisorFogFrontModel.EdgeRimFade(topNear), out float topX, out float topY);
                VisorFogFrontModel.EdgeBend(1000f, 1000f, 1f, VisorFogFrontModel.EdgeRimFade(chinNear), out float chinX, out float chinY);
                resolvedBandUnbent &= topNear >= VisorFogFrontModel.EdgeRimFadeEnd && chinNear >= VisorFogFrontModel.EdgeRimFadeEnd
                    && topX == 0f && topY == 0f && chinX == 0f && chinY == 0f;
            }

            assert(resolvedBandUnbent,
                "VF-EDGE: along the middle of the rest silhouette's top band and chin piece, where the soft rim is resolved, rimNear is at or above EdgeRimFadeEnd from within the bend's reach of the silhouette onto the helmet, so a full band on a steep front bends nothing there.");

            bool bentUnderFadeEnd = true;
            bool bendCapped = true;
            foreach (float rimNear in new[] { 0f, 0.5f, 0.7f, 0.84f })
            foreach (float slope in new[] { 1f, 12.5f, 50f, 1000f, 1000000f })
            {
                VisorFogFrontModel.EdgeBend(slope * 0.6f, slope * 0.8f, 1f, VisorFogFrontModel.EdgeRimFade(rimNear), out float limitX, out float limitY);
                float limitLength = (float)Math.Sqrt(limitX * limitX + limitY * limitY);
                bentUnderFadeEnd &= limitLength > 0f;
                bendCapped &= limitLength <= VisorFogFrontModel.EdgeBendMax + 0.0000001f;
            }

            assert(bentUnderFadeEnd && bendCapped,
                "VF-EDGE: at a pixel touching the silhouette whose rimNear is under EdgeRimFadeEnd (a thin end of the band) a full band does bend the scene read, but never longer than EdgeBendMax however steep the front.");

            foreach (float strength in new[] { 0f, 0.5f, 1f, 2f, float.NaN })
            {
                float band = VisorFogFrontModel.WetEdge(VisorFogModel.Cover(0f, 0f, 0f, strength), strength);
                VisorFogFrontModel.EdgeBend(10f, 10f, band, 1f, out float clearX, out float clearY);
                assert(clearX == 0f && clearY == 0f && VisorFogFrontModel.EdgeLight(band, 1f, 1f, 1f) == 0f && VisorFogModel.Scatter(0f, strength) == 0f,
                    $"VF-EDGE: with no fog and no frost neither the wet band nor the grain moves or lights the scene, so clear glass shows the scene in place (strength {strength}).");
            }
        }

        private static void TheFogFollowsTheHelmetOnScreen(Action<bool, string> assert)
        {
            assert(VisorHelmetSpaceModel.Scale(VisorHelmetSpaceModel.RestFieldOfView) == 1f && VisorHelmetSpaceModel.Offset(0.5f) == 0f,
                "VF-HELMET: at rest (the tracked point at the frame centre, the default field of view) the helmet has no offset and scale 1.");
            bool identity = true;
            for (int step = 0; step <= 100; step++)
            {
                float uv = step / 100f;
                identity &= Near(VisorHelmetSpaceModel.HelmetCoordinate(uv, 0f, 1f), uv)
                    && Near(VisorHelmetSpaceModel.ScreenCoordinate(uv, 0f, 1f), uv);
            }

            assert(identity, "VF-HELMET: at rest helmet UV is screen UV.");

            assert(Near(VisorHelmetSpaceModel.Offset(0.55f), 0.05f) && Near(VisorHelmetSpaceModel.Offset(0.47f), -0.03f),
                "VF-HELMET: the offset is how far the tracked point sits from the frame centre, either way.");
            foreach (float offset in new[] { -0.1f, -0.04f, 0.03f, 0.1f })
            {
                bool shifts = true;
                for (int step = 0; step <= 20; step++)
                {
                    float helmet = step / 20f;
                    shifts &= Near(VisorHelmetSpaceModel.ScreenCoordinate(helmet, offset, 1f) - helmet, offset, 0.00001f);
                }

                assert(shifts && Near(VisorHelmetSpaceModel.HelmetCoordinate(0.5f + offset, offset, 1f), 0.5f, 0.00001f),
                    $"VF-HELMET: an offset of {offset} moves every helmet feature by that much on screen, so the fog's centre shows where the helmet's is.");
            }

            float previousScale = float.PositiveInfinity;
            bool narrowsWithFov = true;
            for (int fov = 1; fov < 180; fov++)
            {
                float scale = VisorHelmetSpaceModel.Scale(fov);
                narrowsWithFov &= scale <= previousScale && scale >= VisorHelmetSpaceModel.MinScale && scale <= VisorHelmetSpaceModel.MaxScale;
                previousScale = scale;
            }

            assert(narrowsWithFov && VisorHelmetSpaceModel.Scale(40f) > 1f && VisorHelmetSpaceModel.Scale(100f) < 1f
                && VisorHelmetSpaceModel.Scale(50f) > VisorHelmetSpaceModel.Scale(80f),
                "VF-HELMET: a wider field of view shows the helmet smaller and a narrower one larger, within [MinScale, MaxScale].");
            foreach (float scale in new[] { 0.5f, 0.8f, 1.25f, 2f })
            {
                bool spreads = true;
                for (int step = 0; step <= 20; step++)
                {
                    float helmet = step / 20f;
                    spreads &= Near(VisorHelmetSpaceModel.ScreenCoordinate(helmet, 0f, scale) - 0.5f, (helmet - 0.5f) * scale, 0.00001f);
                }

                assert(spreads && VisorHelmetSpaceModel.ScreenCoordinate(0.5f, 0f, scale) == 0.5f,
                    $"VF-HELMET: a scale of {scale} spreads every helmet feature from the frame centre by that factor and leaves the centre in place.");
            }

            bool roundTrip = true;
            foreach (float offset in new[] { -0.1f, -0.02f, 0f, 0.07f, 0.1f })
            foreach (float scale in new[] { 0.5f, 0.9f, 1f, 1.3f, 2f })
            for (int step = 0; step <= 20; step++)
            {
                float uv = step / 20f;
                roundTrip &= Near(VisorHelmetSpaceModel.ScreenCoordinate(VisorHelmetSpaceModel.HelmetCoordinate(uv, offset, scale), offset, scale), uv, 0.00001f)
                    && Near(VisorHelmetSpaceModel.HelmetCoordinate(VisorHelmetSpaceModel.ScreenCoordinate(uv, offset, scale), offset, scale), uv, 0.00001f);
            }

            assert(roundTrip,
                "VF-HELMET: screen to helmet and back, and helmet to screen and back, return the same UV for every offset and scale in range.");

            assert(VisorHelmetSpaceModel.Offset(float.NaN) == 0f && VisorHelmetSpaceModel.Offset(2f) == VisorHelmetSpaceModel.MaxOffset
                && VisorHelmetSpaceModel.Offset(-2f) == -VisorHelmetSpaceModel.MaxOffset
                && VisorHelmetSpaceModel.Offset(float.PositiveInfinity) == VisorHelmetSpaceModel.MaxOffset
                && VisorHelmetSpaceModel.Offset(float.NegativeInfinity) == -VisorHelmetSpaceModel.MaxOffset,
                "VF-HELMET: the offset clamps to plus or minus MaxOffset, NaN as 0.");
            assert(VisorHelmetSpaceModel.Scale(float.NaN) == 1f && VisorHelmetSpaceModel.Scale(0f) == 1f && VisorHelmetSpaceModel.Scale(-30f) == 1f
                && VisorHelmetSpaceModel.Scale(180f) == 1f && VisorHelmetSpaceModel.Scale(500f) == 1f
                && VisorHelmetSpaceModel.Scale(float.PositiveInfinity) == 1f,
                "VF-HELMET: a NaN, non-positive, or 180-degree-or-wider field of view reads as scale 1.");
            assert(VisorHelmetSpaceModel.Scale(0.001f) == VisorHelmetSpaceModel.MaxScale && VisorHelmetSpaceModel.Scale(179.9f) == VisorHelmetSpaceModel.MinScale,
                "VF-HELMET: an extreme field of view clamps the scale to [MinScale, MaxScale].");
            bool sanitised = VisorHelmetSpaceModel.HelmetCoordinate(float.NaN, 0f, 1f) == VisorHelmetSpaceModel.HelmetCoordinate(0f, 0f, 1f)
                && VisorHelmetSpaceModel.ScreenCoordinate(float.NaN, 0f, 1f) == VisorHelmetSpaceModel.ScreenCoordinate(0f, 0f, 1f);
            for (int step = 0; step <= 10; step++)
            {
                float uv = step / 10f;
                sanitised &= VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, float.NaN) == VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, 1f)
                    && VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, 0f) == VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, VisorHelmetSpaceModel.MinScale)
                    && VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, 10f) == VisorHelmetSpaceModel.HelmetCoordinate(uv, 0.03f, VisorHelmetSpaceModel.MaxScale)
                    && VisorHelmetSpaceModel.HelmetCoordinate(uv, float.NaN, 1.2f) == VisorHelmetSpaceModel.HelmetCoordinate(uv, 0f, 1.2f)
                    && VisorHelmetSpaceModel.HelmetCoordinate(uv, 1f, 1.2f) == VisorHelmetSpaceModel.HelmetCoordinate(uv, VisorHelmetSpaceModel.MaxOffset, 1.2f)
                    && VisorHelmetSpaceModel.ScreenCoordinate(uv, float.NaN, float.NaN) == VisorHelmetSpaceModel.ScreenCoordinate(uv, 0f, 1f)
                    && VisorHelmetSpaceModel.ScreenCoordinate(uv, -1f, 0f)
                    == VisorHelmetSpaceModel.ScreenCoordinate(uv, -VisorHelmetSpaceModel.MaxOffset, VisorHelmetSpaceModel.MinScale);
            }

            assert(sanitised,
                "VF-HELMET: an unknown (NaN) helmet is the identity, a zero scale reads as MinScale rather than collapsing the fog, and offsets and scales out of range clamp.");
        }

        private static void FrostBuildsAfterALongExposureAndMelts(Action<bool, string> assert)
        {
            const float delay = VisorFogModel.FrostDelaySeconds;
            float exposure = 0f;
            float frost = 0f;
            int firstFrost = -1;
            int fullFrost = -1;
            bool bounded = true;
            bool delayHeld = true;
            for (int frame = 1; frame <= 3000 && fullFrost < 0; frame++)
            {
                exposure = VisorFogModel.StepExposure(exposure, true, FrameDelta);
                frost = VisorFogModel.StepFrost(frost, exposure, true, false, FrameDelta);
                bounded &= frost >= 0f && frost <= VisorFogModel.FrostMax;
                delayHeld &= exposure >= delay || frost == 0f;
                if (firstFrost < 0 && frost > 0f)
                    firstFrost = frame;
                if (frost >= VisorFogModel.FrostMax)
                    fullFrost = frame;
            }

            assert(bounded && delayHeld,
                "VF-FROST: frost stays at 0 until the exposure reaches the delay and never exceeds FrostMax.");
            assert(firstFrost > 0 && firstFrost * FrameDelta >= delay - FrameDelta * 0.5f
                && firstFrost * FrameDelta <= delay + FrameDelta * 1.5f,
                $"VF-FROST: frost starts after {delay} s of exposure (first frost at step {firstFrost}).");
            assert(fullFrost > 0 && WithinOneStep(fullFrost, VisorFogModel.FrostDelaySeconds + VisorFogModel.FrostBuildSeconds),
                $"VF-FROST: frost reaches FrostMax after the delay plus the build time (step {fullFrost}).");

            int dry = StepsUntil(VisorFogModel.FrostMax,
                f => VisorFogModel.StepFrost(f, 0f, false, false, FrameDelta), f => f <= 0f, 5000);
            int rain = StepsUntil(VisorFogModel.FrostMax,
                f => VisorFogModel.StepFrost(f, 0f, false, true, FrameDelta), f => f <= 0f, 5000);
            assert(WithinOneStep(dry, VisorFogModel.FrostDecaySeconds),
                $"VF-FROST: frost melts from FrostMax to 0 in {VisorFogModel.FrostDecaySeconds} s when dry (took {dry} steps).");
            assert(WithinOneStep(rain, VisorFogModel.FrostRainDecaySeconds),
                $"VF-FROST: frost melts from FrostMax to 0 in {VisorFogModel.FrostRainDecaySeconds} s outdoors in rain (took {rain} steps).");

            assert(VisorFogModel.FrostExposed(true, 0f) && VisorFogModel.FrostExposed(true, float.NaN)
                && VisorFogModel.FrostExposed(false, VisorFogModel.DenseSteamIntensity)
                && VisorFogModel.FrostExposed(false, 1f)
                && !VisorFogModel.FrostExposed(false, VisorFogModel.DenseSteamIntensity - 0.01f)
                && !VisorFogModel.FrostExposed(false, 0f) && !VisorFogModel.FrostExposed(false, float.NaN),
                "VF-FROST: the glass is exposed for Foggy haze or steam at DenseSteamIntensity and above, and only then.");

            assert(VisorFogModel.StepExposure(0f, true, 1f) == 1f
                && VisorFogModel.StepExposure(1f, true, 0.5f) == 1.5f,
                "VF-FROST: exposure accumulates while exposed.");
            assert(VisorFogModel.StepExposure(1f, false, 0.25f) == 0.5f
                && VisorFogModel.StepExposure(0.1f, false, 10f) == 0f,
                "VF-FROST: exposure falls at ExposureFallPerSecond while not exposed and never goes negative.");
            assert(VisorFogModel.StepExposure(float.NaN, true, 1f) == 1f
                && VisorFogModel.StepExposure(float.NaN, false, 1f) == 0f
                && VisorFogModel.StepExposure(-5f, true, 1f) == 1f
                && VisorFogModel.StepExposure(3f, true, float.NaN) == 3f,
                "VF-FROST: NaN or negative exposure reads as 0 and an invalid step keeps the exposure.");

            assert(VisorFogModel.StepFrost(0.3f, 100f, false, false, 1f) < 0.3f
                && VisorFogModel.StepFrost(0.3f, delay - 1f, true, false, 1f) < 0.3f
                && VisorFogModel.StepFrost(0f, 100f, false, false, 1f) == 0f,
                "VF-FROST: frost melts, not builds, when not exposed (however long the exposure was) or before the delay.");
            assert(VisorFogModel.StepFrost(float.NaN, 100f, true, false, 1f) == VisorFogModel.StepFrost(0f, 100f, true, false, 1f)
                && VisorFogModel.StepFrost(5f, 0f, false, false, float.NaN) == VisorFogModel.FrostMax
                && VisorFogModel.StepFrost(-1f, 0f, false, false, 0f) == 0f,
                "VF-FROST: frost clamps to [0, FrostMax] (NaN as 0) and an invalid step keeps the clamped frost.");
        }

        private static void TheFrostFrontGrowsWithTheFrost(Action<bool, string> assert)
        {
            const float max = VisorFogModel.FrostMax;
            assert(VisorFogModel.FrostFront(0f) == 0f && Near(VisorFogModel.FrostFront(max / 2f), 0.5f)
                && VisorFogModel.FrostFront(max) == 1f,
                "VF-FROST-FRONT: the frost front is 0 with no frost, half at half of FrostMax and 1 at FrostMax.");
            assert(VisorFogModel.FrostFront(2f * max) == 1f && VisorFogModel.FrostFront(float.PositiveInfinity) == 1f,
                "VF-FROST-FRONT: frost above FrostMax clamps the front at 1.");
            foreach (float frost in new[] { float.NaN, -0.001f, -max, -1f, float.NegativeInfinity })
                assert(VisorFogModel.FrostFront(frost) == 0f,
                    $"VF-FROST-FRONT: a NaN or negative frost ({frost}) gives front 0.");

            float previous = 0f;
            bool rises = true;
            for (int step = 0; step <= 100; step++)
            {
                float front = VisorFogModel.FrostFront(max * step / 100f);
                rises &= front >= previous && front >= 0f && front <= 1f;
                previous = front;
            }

            assert(rises, "VF-FROST-FRONT: from no frost to FrostMax the front never falls and stays in [0,1].");
            assert(VisorFogModel.FrostOpacity == 0.92f,
                "VF-FROST-FRONT: the thickest ice hides 0.92 of the view at strength 1 (FrostOpacity).");
        }

        // A melt state part-way through the look: frost falling dry from FrostMax, stepped by the real model until the
        // flag is on and the melt is at least half; frost is the last frost stepped.
        private static VisorFrostMelt MidMelt(out float frost)
        {
            var melt = new VisorFrostMelt();
            frost = VisorFogModel.FrostMax;
            melt.Step(frost, FrameDelta);
            for (int frame = 0; frame < 600 && !(melt.Falling && melt.Melt >= 0.5f); frame++)
            {
                frost = VisorFogModel.StepFrost(frost, 0f, false, false, FrameDelta);
                melt.Step(frost, FrameDelta);
            }

            return melt;
        }

        private static void TheMeltLookTurnsWithTheFrostAndNeverFlickers(Action<bool, string> assert)
        {
            const float max = VisorFogModel.FrostMax;
            const float threshold = VisorFogModel.FrostMeltThreshold;
            const float meltSeconds = VisorFogModel.FrostMeltSeconds;
            bool bounded = true;

            // A fall from FrostMax at the dry decay rate.
            var fall = new VisorFrostMelt();
            float frost = max;
            fall.Step(frost, FrameDelta);
            assert(!fall.Falling && fall.Mark == max && fall.Melt == 0f,
                "VF-FROST-MELT: frost at FrostMax that has not fallen marks its peak and shows no melt.");
            int fallOn = -1;
            int meltFull = -1;
            bool heldUntilTurn = true;
            bool turnMarked = false;
            for (int frame = 1; frame <= 600 && meltFull < 0; frame++)
            {
                frost = VisorFogModel.StepFrost(frost, 0f, false, false, FrameDelta);
                bool wasFalling = fall.Falling;
                fall.Step(frost, FrameDelta);
                bounded &= fall.Melt >= 0f && fall.Melt <= 1f;
                if (!wasFalling && fall.Falling)
                {
                    fallOn = frame;
                    turnMarked = fall.Mark == frost && frost < max - threshold;
                }

                if (fallOn < 0)
                    heldUntilTurn &= fall.Melt == 0f && fall.Mark == max && frost >= max - threshold;
                else if (fall.Melt >= 1f)
                    meltFull = frame;
            }

            float fallSeconds = threshold / (max / VisorFogModel.FrostDecaySeconds);
            assert(heldUntilTurn,
                "VF-FROST-MELT: until the frost is FrostMeltThreshold below its peak the mark holds the peak and the melt stays 0.");
            assert(fallOn > 0 && turnMarked && WithinOneStep(fallOn, fallSeconds),
                $"VF-FROST-MELT: falling dry from FrostMax the melt look turns on once the frost is FrostMeltThreshold below its peak, after about {fallSeconds:F2} s (took {fallOn} steps), and marks the frost there.");
            assert(meltFull > 0 && WithinOneStep(meltFull - fallOn + 1, meltSeconds),
                $"VF-FROST-MELT: once on, the melt reaches 1 in FrostMeltSeconds (took {meltFull - fallOn + 1} steps).");

            // A rise mid-melt at the build rate.
            VisorFrostMelt rise = MidMelt(out frost);
            float low = frost;
            bool midMelt = rise.Falling && rise.Melt >= 0.5f && rise.Melt < 1f && rise.Mark == low;
            int riseOff = -1;
            int meltGone = -1;
            float meltAtTurn = -1f;
            bool heldThroughTurn = true;
            for (int frame = 1; frame <= 600 && meltGone < 0; frame++)
            {
                frost = VisorFogModel.StepFrost(frost, 100f, true, false, FrameDelta);
                bool wasFalling = rise.Falling;
                float before = rise.Melt;
                rise.Step(frost, FrameDelta);
                bounded &= rise.Melt >= 0f && rise.Melt <= 1f;
                if (wasFalling && !rise.Falling)
                {
                    riseOff = frame;
                    meltAtTurn = before;
                    heldThroughTurn &= rise.Mark == frost && frost > low + threshold;
                }

                if (riseOff < 0)
                    heldThroughTurn &= rise.Falling && rise.Mark == low && rise.Melt >= before;
                else if (rise.Melt <= 0f)
                    meltGone = frame;
            }

            float riseSeconds = threshold / (max / VisorFogModel.FrostBuildSeconds);
            assert(midMelt && heldThroughTurn,
                "VF-FROST-MELT: when the frost turns to build mid-melt the melt look holds and keeps easing on, the mark at the frost's low, until the frost is FrostMeltThreshold above that low.");
            assert(riseOff > 0 && WithinOneStep(riseOff, riseSeconds),
                $"VF-FROST-MELT: building again, the melt look turns off once the frost is FrostMeltThreshold above its low, after about {riseSeconds:F2} s (took {riseOff} steps).");
            assert(meltAtTurn == 1f && meltGone > 0 && WithinOneStep(meltGone - riseOff + 1, meltSeconds),
                $"VF-FROST-MELT: once off, the full melt returns to 0 in FrostMeltSeconds (took {meltGone - riseOff + 1} steps from melt {meltAtTurn}).");

            // Steam at its threshold: exposed one frame, not the next, so the frost turns every frame while drifting down.
            foreach (float deltaTime in new[] { FrameDelta, 1f / 30f })
            foreach (bool raining in new[] { false, true })
            {
                var flicker = new VisorFrostMelt();
                float turning = max;
                int flips = 0;
                float largestMove = 0f;
                int frames = (int)Math.Round(4f / deltaTime);
                for (int frame = 0; frame < frames; frame++)
                {
                    float next = VisorFogModel.StepFrost(turning, 100f, frame % 2 == 0, raining, deltaTime);
                    largestMove = Math.Max(largestMove, Math.Abs(next - turning));
                    turning = next;
                    bool wasFalling = flicker.Falling;
                    flicker.Step(turning, deltaTime);
                    bounded &= flicker.Melt >= 0f && flicker.Melt <= 1f;
                    if (flicker.Falling != wasFalling)
                        flips++;
                }

                assert(flips == 1 && flicker.Falling && turning > 0f && largestMove < threshold,
                    $"VF-FROST-MELT: frost turning every frame by under FrostMeltThreshold (largest {largestMove}) while drifting down turns the melt look on once and keeps it on (dt {deltaTime}, rain {raining}, flips {flips}).");
            }

            VisorFrostMelt nan = MidMelt(out frost);
            nan.Step(float.NaN, FrameDelta);
            assert(!nan.Falling && nan.Mark == 0f && nan.Melt == 0f,
                "VF-FROST-MELT: a NaN frost reads as none and clears the flag, the mark and the melt.");

            foreach (float invalid in new[] { 0f, -FrameDelta, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                VisorFrostMelt held = MidMelt(out frost);
                VisorFrostMelt before = held;
                held.Step(frost, invalid);
                assert(held.Falling == before.Falling && held.Mark == before.Mark && held.Melt == before.Melt,
                    $"VF-FROST-MELT: a step of {invalid} moves nothing (melt {before.Melt}).");
            }

            VisorFrostMelt longOn = MidMelt(out frost);
            longOn.Step(frost, 100f);
            VisorFrostMelt hugeOn = MidMelt(out frost);
            hugeOn.Step(frost, float.MaxValue);
            var longOff = new VisorFrostMelt { Falling = false, Mark = 0.3f, Melt = 1f };
            longOff.Step(0.3f, 100f);
            var hugeOff = new VisorFrostMelt { Falling = false, Mark = 0.3f, Melt = 1f };
            hugeOff.Step(0.3f, float.MaxValue);
            assert(longOn.Melt == 1f && hugeOn.Melt == 1f && longOff.Melt == 0f && hugeOff.Melt == 0f,
                "VF-FROST-MELT: a long step (100 s or the largest float) moves the melt the whole way toward the flag and no further.");

            foreach (float stored in new[] { float.NaN, -1f, 5f, float.PositiveInfinity })
            {
                var broken = new VisorFrostMelt { Falling = true, Mark = 0.3f, Melt = stored };
                broken.Step(0.3f, FrameDelta);
                bounded &= broken.Melt >= 0f && broken.Melt <= 1f;
            }

            float[] steps = { FrameDelta, 1f / 30f, 0f, -FrameDelta, float.NaN, float.PositiveInfinity, 100f, float.MaxValue, 0.25f };
            var wild = new VisorFrostMelt();
            uint seed = 1882u;
            for (int i = 0; i < 4000; i++)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                float value = (seed >> 8) / 16777216f * 0.6f - 0.1f;
                wild.Step(i % 97 == 0 ? float.NaN : value, steps[i % steps.Length]);
                bounded &= wild.Melt >= 0f && wild.Melt <= 1f;
            }

            assert(bounded,
                "VF-FROST-MELT: the melt stays within [0,1] (never NaN) through every fall, rise, turn, invalid step, long step, stored out-of-range melt and scrambled frost.");
        }

        private static void NoFrostClearsTheMeltInTheSameStep(Action<bool, string> assert)
        {
            VisorFrostMelt stepped = MidMelt(out float frost);
            stepped.Step(0f, FrameDelta);
            assert(frost > 0f && !stepped.Falling && stepped.Mark == 0f && stepped.Melt == 0f,
                "VF-FROST-CLEAR: mid-melt, a step with frost 0 clears the flag, the mark and the melt in that same step.");

            foreach (float none in new[] { -0f, -1f, float.NegativeInfinity })
            {
                VisorFrostMelt valid = MidMelt(out frost);
                valid.Step(none, FrameDelta);
                VisorFrostMelt invalid = MidMelt(out frost);
                invalid.Step(none, float.NaN);
                assert(!valid.Falling && valid.Mark == 0f && valid.Melt == 0f
                    && !invalid.Falling && invalid.Mark == 0f && invalid.Melt == 0f,
                    $"VF-FROST-CLEAR: mid-melt, frost {none} clears the flag, the mark and the melt at once, with a valid or an invalid step.");
            }

            VisorFrostMelt cleared = MidMelt(out frost);
            cleared.Clear();
            assert(!cleared.Falling && cleared.Mark == 0f && cleared.Melt == 0f,
                "VF-FROST-CLEAR: Clear (the stage's ClearSimulation, so Reset and every tick off) zeroes the flag, the mark and the melt at once: no melt carries over.");

            var melting = new VisorFrostMelt();
            frost = VisorFogModel.FrostMax;
            melting.Step(frost, FrameDelta);
            bool fullBeforeEnd = false;
            int frames = 0;
            while (frost > 0f && frames < 5000)
            {
                fullBeforeEnd = melting.Falling && melting.Melt == 1f;
                frost = VisorFogModel.StepFrost(frost, 0f, false, false, FrameDelta);
                melting.Step(frost, FrameDelta);
                frames++;
            }

            assert(fullBeforeEnd && frost == 0f && !melting.Falling && melting.Mark == 0f && melting.Melt == 0f
                && WithinOneStep(frames, VisorFogModel.FrostDecaySeconds),
                $"VF-FROST-CLEAR: frost melting dry from FrostMax shows the full melt to its last frame and none in the step it reaches 0 (took {frames} steps).");
            assert(VisorFogModel.FrostFront(frost) == 0f && melting.Melt == 0f,
                "VF-FROST-CLEAR: frost 0 sends front 0 and melt 0, the composite's identity inputs.");

            melting.Step(0.01f, FrameDelta);
            assert(!melting.Falling && melting.Mark == 0.01f && melting.Melt == 0f,
                "VF-FROST-CLEAR: the next frost starts fresh: not falling, its mark at the frost and no melt.");
        }

        private static void BreathAppearsOnlyWhileStillIndoorsAndQuickensWhenWinded(Action<bool, string> assert)
        {
            for (int inputs = 0; inputs < 4; inputs++)
            {
                bool still = (inputs & 1) != 0;
                bool indoors = (inputs & 2) != 0;
                bool active = still && indoors;
                assert(VisorFogModel.BreathActive(still, indoors) == active,
                    $"VF-BREATH: still={still}, indoors={indoors}; breath shows only for a still player indoors.");
                assert(VisorFogModel.StepBreathEnvelope(0f, still, indoors, 10f) == (active ? 1f : 0f)
                    && VisorFogModel.StepBreathEnvelope(1f, still, indoors, 10f) == (active ? 1f : 0f),
                    $"VF-BREATH: still={still}, indoors={indoors}; a long step settles the envelope at {(active ? 1 : 0)}.");
            }

            int rise = StepsUntil(0f, e => VisorFogModel.StepBreathEnvelope(e, true, true, FrameDelta), e => e >= 1f, 1000);
            assert(WithinOneStep(rise, 1f),
                $"VF-BREATH: the envelope rises at 1 per second while still indoors (took {rise} steps).");
            int fall = StepsUntil(1f, e => VisorFogModel.StepBreathEnvelope(e, false, true, FrameDelta), e => e <= 0f, 1000);
            assert(fall * FrameDelta <= 0.5f + FrameDelta,
                $"VF-BREATH: the envelope is gone within 0.5 s of moving (took {fall} steps).");
            assert(VisorFogModel.StepBreathEnvelope(float.NaN, true, true, 0f) == 0f
                && VisorFogModel.StepBreathEnvelope(0.4f, true, true, float.NaN) == 0.4f
                && VisorFogModel.StepBreathEnvelope(2f, false, true, -1f) == 1f,
                "VF-BREATH: a NaN envelope reads as zero and an invalid step keeps the clamped envelope.");

            assert(VisorFogModel.BreathPeriod(false) == 3.2f && VisorFogModel.BreathPeriod(true) == 1.6f,
                "VF-BREATH: a rested breath takes 3.2 s and a winded one 1.6 s.");
            assert(VisorFogModel.IsWinded(true, 1f) && VisorFogModel.IsWinded(true, float.NaN)
                && VisorFogModel.IsWinded(false, 0f)
                && VisorFogModel.IsWinded(false, VisorFogModel.WindedSprintMeter - 0.01f)
                && !VisorFogModel.IsWinded(false, 1f)
                && !VisorFogModel.IsWinded(false, VisorFogModel.WindedSprintMeter)
                && !VisorFogModel.IsWinded(false, float.NaN),
                "VF-BREATH: winded means sprinting or a sprint meter below WindedSprintMeter; a full meter or NaN is not winded.");

            assert(VisorFogModel.StepBreathPhase(0.5f, 0f, FrameDelta, false) == 0f
                && VisorFogModel.StepBreathPhase(0.5f, -1f, FrameDelta, false) == 0f
                && VisorFogModel.StepBreathPhase(0.5f, float.NaN, FrameDelta, false) == 0f
                && VisorFogModel.StepBreathPhase(float.NaN, 1f, FrameDelta, false) == 0f,
                "VF-BREATH: with no envelope (or a broken phase) the phase returns to 0, so the next still spell starts on an inhale.");
            float wrapped = VisorFogModel.StepBreathPhase(0.99f, 1f, 0.1f, false);
            assert(wrapped >= 0f && wrapped < 1f && Math.Abs(wrapped - (0.99f + 0.1f / 3.2f - 1f)) < 0.0001f,
                $"VF-BREATH: the phase wraps into [0,1) (got {wrapped}).");
            assert(VisorFogModel.StepBreathPhase(0.4f, 1f, 0f, false) == 0.4f
                && VisorFogModel.StepBreathPhase(0.4f, 1f, float.NaN, true) == 0.4f,
                "VF-BREATH: an invalid step keeps the phase.");

            foreach (bool winded in new[] { false, true })
            {
                float phase = 0f;
                int steps = (int)Math.Round(VisorFogModel.BreathPeriod(winded) / FrameDelta);
                bool inRange = true;
                for (int frame = 0; frame < steps; frame++)
                {
                    phase = VisorFogModel.StepBreathPhase(phase, 1f, FrameDelta, winded);
                    inRange &= phase >= 0f && phase < 1f;
                }

                assert(inRange && Math.Min(phase, 1f - phase) < 0.01f,
                    $"VF-BREATH: winded={winded}; one period of steps brings the phase back to 0 (ended at {phase}).");
            }

            float continuous = 0.3f;
            bool noJump = true;
            for (int frame = 0; frame < 400; frame++)
            {
                bool winded = (frame / 7) % 2 == 0;
                float next = VisorFogModel.StepBreathPhase(continuous, 1f, FrameDelta, winded);
                float advance = next - continuous;
                if (advance < 0f)
                    advance += 1f;
                noJump &= advance >= 0f && advance <= FrameDelta / VisorFogModel.BreathWindedPeriodSeconds + 0.000001f;
                continuous = next;
            }

            assert(noJump,
                "VF-BREATH: switching between winded and rested mid-breath moves the phase by one step's increment at most.");
        }

        private static void TheBreathFogsFromTheMouthAndNeverPastThePatch(Action<bool, string> assert)
        {
            const float exhale = VisorFogModel.BreathExhaleEnd;
            const float clearAt = VisorFogModel.BreathClearAt;
            const float reach = VisorFogFrontModel.BreathReach;
            assert(VisorFogFrontModel.BreathFront(0f) == 0f && VisorFogFrontModel.BreathFront(exhale) == reach,
                "VF-BREATH: each breath starts with no front at phase 0 and reaches BreathReach at the exhale's peak.");
            float previous = 0f;
            bool rises = true;
            for (int step = 0; step <= 200; step++)
            {
                float front = VisorFogFrontModel.BreathFront(step == 200 ? exhale : exhale * step / 200f);
                rises &= front >= previous && front <= reach;
                previous = front;
            }

            bool falls = true;
            for (int step = 0; step <= 1000; step++)
            {
                float front = VisorFogFrontModel.BreathFront(step == 0 ? exhale : exhale + (clearAt - exhale) * step / 1000f);
                falls &= front <= previous && front >= 0f;
                previous = front;
            }

            assert(rises && falls,
                "VF-BREATH: the breath front only rises until BreathExhaleEnd and only falls after, within [0, BreathReach].");
            bool dry = true;
            for (int step = 0; step <= 100; step++)
                dry &= VisorFogFrontModel.BreathFront(clearAt + (1f - clearAt) * step / 100f) == 0f;
            assert(dry, "VF-BREATH: from BreathClearAt to the end of the breath the patch is dry.");
            assert(VisorFogFrontModel.BreathFront(float.NaN) == 0f && VisorFogFrontModel.BreathFront(-1f) == 0f
                && VisorFogFrontModel.BreathFront(2f) == 0f,
                "VF-BREATH: a NaN or negative phase reads as 0 and a phase past the cycle as its end.");

            bool edgeDry = VisorFogFrontModel.Arrived(VisorFogFrontModel.BreathFront(exhale), 1f) == 0f;
            for (int step = 0; step <= 1000; step++)
                edgeDry &= VisorFogFrontModel.Arrived(VisorFogFrontModel.BreathFront(step / 1000f), 1f) == 0f;
            assert(edgeDry, "VF-BREATH: breath order 1 (the patch edge and everything outside it) never fogs, at any phase.");

            float[] orders = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 0.95f };
            var fogsAt = new float[orders.Length];
            var driesAt = new float[orders.Length];
            bool mouthFirst = true;
            for (int index = 0; index < orders.Length; index++)
            {
                mouthFirst &= VisorFogFrontModel.Arrived(reach, orders[index]) > 0f;
                fogsAt[index] = exhale;
                for (int step = 0; step <= 800; step++)
                {
                    float phase = exhale * step / 800f;
                    if (VisorFogFrontModel.Arrived(VisorFogFrontModel.BreathFront(phase), orders[index]) > 0f)
                    {
                        fogsAt[index] = phase;
                        break;
                    }
                }

                driesAt[index] = clearAt;
                for (int step = 0; step <= 2000; step++)
                {
                    float phase = exhale + (clearAt - exhale) * step / 2000f;
                    if (VisorFogFrontModel.Arrived(VisorFogFrontModel.BreathFront(phase), orders[index]) == 0f)
                    {
                        driesAt[index] = phase;
                        break;
                    }
                }
            }

            for (int index = 1; index < orders.Length; index++)
                mouthFirst &= fogsAt[index] >= fogsAt[index - 1] && driesAt[index] <= driesAt[index - 1];
            assert(mouthFirst && fogsAt[orders.Length - 1] > fogsAt[0] && driesAt[orders.Length - 1] < driesAt[0],
                "VF-BREATH: each order fogs no earlier and dries no later than the orders nearer the mouth: the patch spreads from the mouth and dries edge first.");

            float fullWeight = VisorFogFrontModel.BreathWeight(1f);
            bool weightFollows = fullWeight > 0f && VisorFogFrontModel.BreathWeight(2f) == fullWeight;
            for (int step = 0; step <= 100; step++)
            {
                float envelope = step / 100f;
                float weight = VisorFogFrontModel.BreathWeight(envelope);
                weightFollows &= Near(weight, envelope * fullWeight) && weight <= fullWeight;
            }

            assert(weightFollows, "VF-BREATH: the patch's density follows the envelope, from none to full, and never past it.");
            assert(VisorFogFrontModel.BreathWeight(0f) == 0f && VisorFogFrontModel.BreathWeight(-1f) == 0f
                && VisorFogFrontModel.BreathWeight(float.NaN) == 0f,
                "VF-BREATH: no envelope (0, negative or NaN) draws no patch.");

            VisorFogFrontModel.BreathRect(1f, out float squareU0, out float squareV0, out float squareWidth, out float squareHeight);
            foreach (float aspect in new[] { 1f, 4f / 3f, 860f / 520f, 16f / 9f, 21f / 9f })
            {
                VisorFogFrontModel.BreathRect(aspect, out float u0, out float v0, out float width, out float height);
                assert(Near(width * aspect, squareWidth, 0.00001f) && height == squareHeight,
                    $"VF-BREATH: the patch keeps its size on screen in frame heights whatever the aspect ({aspect}).");
                assert(Near(u0 + width / 2f, squareU0 + squareWidth / 2f) && Near(v0 + height / 2f, squareV0 + squareHeight / 2f),
                    $"VF-BREATH: the patch stays centred on the same helmet point whatever the aspect ({aspect}).");
                assert(u0 >= 0f && u0 + width <= 1f && v0 >= 0f && v0 + height <= 1f
                    && Near(u0 + width / 2f, 0.5f) && v0 + height / 2f < 0.5f,
                    $"VF-BREATH: the patch lies on the glass, centred across it in its lower half where the mouth is (aspect {aspect}).");
            }

            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                VisorFogFrontModel.BreathRect(invalid, out float invalidU0, out float invalidV0, out float invalidWidth, out float invalidHeight);
                assert(invalidU0 == squareU0 && invalidV0 == squareV0 && invalidWidth == squareWidth && invalidHeight == squareHeight,
                    $"VF-BREATH: an invalid aspect ({invalid}) reads as 1.");
            }

            const float restAspect = VisorFogBeadModel.RestAspect;
            VisorFogFrontModel.BreathRect(restAspect, out float restU0, out float restV0, out float restWidth, out float restHeight);
            assert(restV0 < VisorFogBeadModel.ChinHeight && restV0 + restHeight > VisorFogBeadModel.ChinHeight,
                "VF-BREATH: at rest the patch's lower part sits under the chin piece, so the breath comes out from behind it.");

            float fullBreath = VisorFogFrontModel.BreathWeight(1f);
            float mouthU = restU0 + restWidth / 2f;
            float mouthV = restV0 + restHeight / 2f;
            assert(VisorFogFrontModel.BreathLayer(mouthU, mouthV, restAspect, 0f, reach, fullBreath, 1f) > 0f
                && VisorFogFrontModel.BreathLayer(mouthU, mouthV, restAspect, 0f, reach, fullBreath, 0f) == 0f,
                "VF-BREATH: an exhale fogs the patch where the breath order is at the mouth, and nothing at strength 0.");
            bool outsideDry = true;
            foreach (float u in new[] { restU0 - 0.01f, restU0 + restWidth + 0.01f })
                outsideDry &= VisorFogFrontModel.BreathLayer(u, mouthV, restAspect, 0f, reach, fullBreath, 2f) == 0f;
            foreach (float v in new[] { restV0 - 0.01f, restV0 + restHeight + 0.01f, 0.9f })
                outsideDry &= VisorFogFrontModel.BreathLayer(mouthU, v, restAspect, 0f, reach, fullBreath, 2f) == 0f;
            assert(outsideDry, "VF-BREATH: outside its rect the breath lays no fog, whatever the order map reads there.");
        }

        private static void StrengthScalesTheFogFromOffToDouble(Action<bool, string> assert)
        {
            assert(VisorFogModel.Strength(float.NaN) == VisorFogModel.StrengthDefault,
                "VF-STRENGTH: a NaN Fog Strength reads as the default.");
            assert(VisorFogModel.Strength(-1f) == 0f && VisorFogModel.Strength(float.NegativeInfinity) == 0f
                && VisorFogModel.Strength(5f) == 2f && VisorFogModel.Strength(float.PositiveInfinity) == 2f
                && VisorFogModel.Strength(0f) == 0f && VisorFogModel.Strength(0.7f) == 0.7f && VisorFogModel.Strength(2f) == 2f,
                "VF-STRENGTH: Fog Strength clamps to [0, 2] and passes values inside unchanged.");

            for (int step = 0; step <= 10; step++)
            foreach (float noise in Noises)
            {
                float amount = step / 10f;
                float tuned = VisorFogModel.Opacity(amount, noise, VisorFogModel.StrengthDefault);
                assert(Near(tuned, VisorFogModel.MaxOpacity * amount * VisorFogModel.NoiseFactor(noise)),
                    $"VF-STRENGTH: the default strength reproduces the tuned look (amount {amount}, noise {noise}).");
                assert(Near(VisorFogModel.Opacity(amount, noise, 0.5f), 0.5f * tuned),
                    $"VF-STRENGTH: half strength halves the fog (amount {amount}, noise {noise}).");
                float doubled = VisorFogModel.Opacity(amount, noise, 2f);
                assert(doubled <= 1f && Near(doubled, Math.Min(1f, 2f * tuned), 0.00001f),
                    $"VF-STRENGTH: strength 2 doubles the fog until it covers fully (amount {amount}, noise {noise}, got {doubled}).");
                assert(VisorFogModel.Opacity(amount, noise, 0f) == 0f,
                    $"VF-STRENGTH: strength 0 draws no fog (amount {amount}, noise {noise}).");
            }

            assert(VisorFogModel.Opacity(1f, 1f, 2f) == 1f && VisorFogModel.Opacity(1f, 1f, 5f) == 1f,
                "VF-STRENGTH: at full amount strength 2 saturates the cover.");
            assert(VisorFogModel.Opacity(float.NaN, 1f, 1f) == 0f && VisorFogModel.Opacity(2f, 1f, 1f) == VisorFogModel.MaxOpacity
                && VisorFogModel.Opacity(0.5f, 0.5f, -1f) == 0f,
                "VF-STRENGTH: the amount clamps to [0,1] (NaN as 0) and a negative strength draws nothing.");
            assert(!VisorFogModel.AnyFog(1f, VisorFogModel.FrostMax, 1f, true, 0f),
                "VF-STRENGTH: at strength 0 the stage has nothing to draw, whatever fog it holds.");
        }

        private static void TheStageIsActiveOnlyWithSomethingToDraw(Action<bool, string> assert)
        {
            const float epsilon = VisorFogModel.ActiveEpsilon;
            const float strength = VisorFogModel.StrengthDefault;
            assert(!VisorFogModel.AnyFog(0f, 0f, 0f, false, strength),
                "VF-ACTIVE: no haze, frost, breath or steam bloom leaves the stage off.");
            assert(!VisorFogModel.AnyFog(epsilon, 0f, 0f, false, strength) && !VisorFogModel.AnyFog(0f, epsilon, 0f, false, strength)
                && !VisorFogModel.AnyFog(0f, 0f, epsilon, false, strength),
                "VF-ACTIVE: exactly ActiveEpsilon still counts as off.");
            assert(VisorFogModel.AnyFog(0.01f, 0f, 0f, false, strength) && VisorFogModel.AnyFog(0f, 0.01f, 0f, false, strength)
                && VisorFogModel.AnyFog(0f, 0f, 0.01f, false, strength) && VisorFogModel.AnyFog(0f, 0f, 0f, true, strength),
                "VF-ACTIVE: any one of haze, frost or breath at 0.01, or a playing steam bloom alone, turns the stage on.");
            assert(!VisorFogModel.AnyFog(float.NaN, float.NaN, float.NaN, false, strength)
                && VisorFogModel.AnyFog(float.NaN, 0.01f, float.NaN, false, strength),
                "VF-ACTIVE: NaN counts as 0.");
            assert(!VisorFogModel.AnyFog(1f, 1f, 1f, true, 0f) && !VisorFogModel.AnyFog(1f, 1f, 1f, true, -1f)
                && VisorFogModel.AnyFog(0.01f, 0f, 0f, false, float.NaN) && VisorFogModel.AnyFog(0.01f, 0f, 0f, false, 2f),
                "VF-ACTIVE: strength 0 (or below) leaves the stage off whatever it holds; a NaN strength reads as the default.");
        }

        private static void TheFogFlipLineLogsOncePerContext(Action<bool, string> assert)
        {
            var gate = new VisorFogFlipLog();
            assert(gate.ShouldLog(true, true, true, false, out int skipped) && skipped == 0
                && gate.ShouldLog(false, true, true, false, out skipped) && skipped == 0,
                "VF-FLIPLOG: a fresh gate logs the first on-flip and the first off-flip indoors.");
            bool anyLogged = false;
            for (int i = 0; i < 100; i++)
                anyLogged |= gate.ShouldLog(i % 2 == 0, true, true, false, out skipped);
            assert(!anyLogged, "VF-FLIPLOG: 100 further alternating flips in the same context log nothing.");
            assert(gate.ShouldLog(true, false, false, true, out skipped) && skipped == 100,
                "VF-FLIPLOG: the next flip after a context change logs and reports the 100 held back.");
            assert(gate.ShouldLog(true, true, true, false, out skipped) && skipped == 0,
                "VF-FLIPLOG: going back indoors, the first on-flip logs again because its context changed.");
        }

        private static void TheKeyDefaultsOffAndFogStrengthRowIsRegistered(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-visor-fog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                bool alreadyBound = VisorFogSettings.VisorFog != null;
                if (!alreadyBound)
                    assert(!VisorFogSettings.Enabled, "VF-ROW: visor fog must remain disabled before config binding.");
                bool strengthBound = VisorFogSettings.FogStrength != null;
                if (!strengthBound)
                    assert(VisorFogSettings.Strength == VisorFogModel.StrengthDefault,
                        "VF-ROW: Fog Strength reads its default before config binding.");
                var config = new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false);
                VisorFogSettings.BindConfig(config);
                ConfigEntry<bool> entry = VisorFogSettings.VisorFog;
                if (!alreadyBound)
                    assert(entry != null && !entry.Value && !VisorFogSettings.Enabled,
                        "VF-ROW: a fresh config must leave both the Visor Fog key and its effective setting off.");

                ConfigEntry<float> strength = VisorFogSettings.FogStrength;
                assert(strength != null && strength.Definition.Section == "Visor FX" && strength.Definition.Key == "Fog Strength",
                    "VF-ROW: the Fog Strength key must be bound under Visor FX.");
                var strengthRange = strength?.Description.AcceptableValues as AcceptableValueRange<float>;
                assert(strength != null && (float)strength.DefaultValue == 1f && strengthRange != null
                    && strengthRange.MinValue == 0f && strengthRange.MaxValue == 2f,
                    "VF-ROW: Fog Strength must default to 1 (the tuned look) within an acceptable range of 0 to 2.");
                if (!strengthBound && strength != null)
                {
                    bool fresh = strength.Value == 1f && VisorFogSettings.Strength == 1f;
                    strength.Value = 0.5f;
                    bool follows = VisorFogSettings.Strength == 0.5f;
                    strength.Value = 5f;
                    bool clamps = strength.Value == 2f && VisorFogSettings.Strength == 2f;
                    strength.Value = VisorFogModel.StrengthDefault;
                    assert(fresh && follows && clamps,
                        "VF-ROW: a fresh config reads Fog Strength 1, the effective strength follows the key, and the key clamps at 2.");
                }

                var registry = new NativeSettingsRegistry();
                NativeHudSettingsBuiltins.Register(registry);
                HudSettingsSlider strengthRow = null;
                for (int index = 0; index < registry.Count; index++)
                    if (registry.ControlAt(index).Id == VisorFogSettings.StrengthRowId)
                        strengthRow = registry.ControlAt(index) as HudSettingsSlider;
                assert(strengthRow != null && strengthRow.Label == "Fog strength" && strengthRow.Min == 0f && strengthRow.Max == 2f
                    && strengthRow.DefaultValue == 1f && registry.ParentId(VisorFogSettings.StrengthRowId) == VisorSettings.ShowVisorRowId,
                    $"VF-ROW: the registered Fog strength slider must be labeled Fog strength, span 0 to 2, default 1 and hang under Show visor (got '{strengthRow?.Label}').");
                if (strengthRow != null)
                {
                    strengthRow.Commit(0.5f);
                    bool written = VisorFogSettings.Strength == 0.5f && strengthRow.Read() == 0.5f;
                    strength.Value = VisorFogModel.StrengthDefault;
                    assert(written && VisorFogSettings.Strength == VisorFogModel.StrengthDefault,
                        "VF-ROW: writing through the Fog strength row changes the effective strength, and the default restores it.");
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
