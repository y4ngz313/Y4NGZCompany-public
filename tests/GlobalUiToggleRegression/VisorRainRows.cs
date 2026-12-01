using System;
using System.IO;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static class VisorRainRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            LookWeightFallsSmoothlyToItsFloor(assert);
            DropRateTracksLookWeightAndWeather(assert);
            TheEffectiveSettingFollowsTheKey(assert);
            SimCoverGateStopsLandingsAndDries(assert);
            SimHeightPublicationFollowsTheDrawnFrames(assert);
            SimHeightPublicationCarriesTheWetness(assert);
            SimSameSeedGivesTheSameDrops(assert);
            LandingSizesFollowThePowerLaw(assert);
            LandingMergesIntoATouchedDrop(assert);
            DropPastItsCritHoldsThenRuns(assert);
            RunSticksAndSlips(assert);
            RunStraysAlongItsLane(assert);
            RunTakesUpWhatItTouches(assert);
            RunLeavesResidue(assert);
            RunEndsOnTheChinOutOfViewOrThinned(assert);
            SameStepGuardSkipsTakenAndNewDrops(assert);
            CapsHoldTheSlots(assert);
            SeedStaysWithTheDrop(assert);
            SprintStartShedsTheGlass(assert);
            BrowBeadsGatherAndLetGo(assert);
            RunSitsOnTheChinEdge(assert);
            ChinEdgeDropSlidesOffItsLowerEnd(assert);
            ChinEdgePoolsSpreadAndDrain(assert);
            EdgeTablesGiveTheHelmetEdges(assert);
            WindTurnsTheRuns(assert);
            StormLandingsStreakAlongTheWind(assert);
            TrailKeepsEveryRunStamp(assert);
            GlassWetsToItsTarget(assert);
            GlassDriesInEightSeconds(assert);
            ResetsClearTheGlass(assert);
            RoofDriesAndOpenSkyRewets(assert);
            SimStepAllocatesNothing(assert);
            GpuDropLayoutAndValues(assert);
            FogBeadsLeaveRainWeatherUnchanged(assert);
            FogBeadsFormAtTheAskedRate(assert);
            FogBeadsFormOnlyWhereTheWeightAccepts(assert);
            FogBeadsHoldWhileCondensingAndDryAfter(assert);
            FogBeadsMergeOnContact(assert);
            FogBeadsHoldThenRunOncePastTheirCrit(assert);
            FogBeadsFollowTheLiveFog(assert);
            FogBeadStepAllocatesNothing(assert);
            FogBeadsTurnRowOffIntoDrying(assert);
            CondensationSuppressionFollowsTheDrawnFrames(assert);
            CondensationSpriteHidesWhileAStageDraws(assert);
            CondensationSpriteHidesOnTheFirstDrawnFrame(assert);
            CondensationPlanWithoutADrawHidesOneFrame(assert);
            CondensationPlanResetsWithTheStages(assert);
            CondensationRoundResetClearsThePlan(assert);
            CondensationSessionResetClearsThePlan(assert);
        }

        private static void LookWeightFallsSmoothlyToItsFloor(Action<bool, string> assert)
        {
            float floor = VisorRainModel.LookWeightFloor;
            assert(floor > 0f && floor < 1f,
                "VR-LOOK: looking ahead must retain some rain, but less than looking straight up.");
            assert(VisorRainModel.LookWeight(0f) == 1f && VisorRainModel.LookWeight(-10f) == 1f,
                "VR-LOOK: looking straight up has full weight, and negative angles clamp to straight up.");
            assert(VisorRainModel.LookWeight(90f) == floor && VisorRainModel.LookWeight(180f) == floor,
                "VR-LOOK: looking ahead or down must keep the exact nonzero floor.");
            assert(VisorRainModel.LookWeight(float.NaN) == floor,
                "VR-LOOK: an invalid look angle must use the floor.");
            assert(Math.Abs(VisorRainModel.LookWeight(30f) - (1f - (1f - floor) * 7f / 27f)) < 0.000001f,
                "VR-LOOK: the look response must ease smoothly rather than linearly between up and ahead.");

            float previous = VisorRainModel.LookWeight(0f);
            for (int angle = 1; angle <= 180; angle++)
            {
                float weight = VisorRainModel.LookWeight(angle);
                assert(weight <= previous && weight >= floor,
                    $"VR-LOOK: look weight must not rise or fall below its floor at {angle} degrees from up.");
                previous = weight;
            }
        }

        private static void DropRateTracksLookWeightAndWeather(Action<bool, string> assert)
        {
            assert(VisorRainModel.Light.DropsPerSecond == 8f && VisorRainModel.Storm.DropsPerSecond == 14f,
                "VR-DROPS: light rain lands 8 and a storm 14 drops per second looking level.");
            assert(VisorRainModel.DropsPerSecond(1f, true) > VisorRainModel.DropsPerSecond(1f, false),
                "VR-DROPS: a storm must produce more drops than rain at full look weight.");
            foreach (bool stormy in new[] { false, true })
            {
                float table = VisorRainModel.Weather(stormy).DropsPerSecond;
                assert(VisorRainModel.DropsPerSecond(VisorRainModel.LookWeightFloor, stormy) == table
                    && Math.Abs(VisorRainModel.DropsPerSecond(1f, stormy) - table / VisorRainModel.LookWeightFloor) < 1e-4f,
                    $"VR-DROPS: stormy={stormy}: looking level must land the table's {table} per second and looking up {table} / {VisorRainModel.LookWeightFloor}.");
                assert(VisorRainModel.DropsPerSecond(0f, stormy) == 0f
                    && VisorRainModel.DropsPerSecond(-1f, stormy) == 0f
                    && VisorRainModel.DropsPerSecond(float.NaN, stormy) == 0f,
                    $"VR-DROPS: stormy={stormy} must emit no drops for zero, negative or invalid look weight.");
                assert(VisorRainModel.DropsPerSecond(2f, stormy) == VisorRainModel.DropsPerSecond(1f, stormy),
                    $"VR-DROPS: stormy={stormy} must cap look weight at one.");
                float previous = 0f;
                for (int percent = 1; percent <= 100; percent++)
                {
                    float rate = VisorRainModel.DropsPerSecond(percent / 100f, stormy);
                    assert(rate >= previous,
                        $"VR-DROPS: stormy={stormy} drop rate must not decrease at {percent}% look weight.");
                    previous = rate;
                }
            }

            // The simulation lands that rate behind its 0.5 s ramp, looking up and looking level.
            foreach (float lookUpDot in new[] { 1f, LookLevel })
            {
                var sim = new VisorRainSimModel(21);
                VisorRainSimInput rain = SimInput(true, false, lookUpDot);
                Steps(sim, in rain, 1800);
                float lookWeight = lookUpDot > 0.5f ? 1f : VisorRainModel.LookWeightFloor;
                int owed = sim.LandedTotal + sim.RefusedLandings;
                int expected = OwedLandings(VisorRainModel.DropsPerSecond(lookWeight, false), 1800);
                assert(Math.Abs(owed - expected) <= 1,
                    $"VR-DROPS: 30 s of light rain looking {(lookUpDot > 0.5f ? "up" : "level")} must land {expected} drops behind the ramp, skipped ones included (got {owed}).");
            }
        }

        private static void TheEffectiveSettingFollowsTheKey(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-visor-rain-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                // An earlier fixture (the settings registry rows) binds every visor key and the key has no reset, so
                // what the settings report before binding cannot be reached here and is not checked.
                var config = new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false);
                VisorRainSettings.BindConfig(config);
                ConfigEntry<bool> entry = VisorRainSettings.VisorRain;
                if (entry != null)
                {
                    // Flip the key without writing the binding fixture's file, then put both back.
                    ConfigFile settings = entry.ConfigFile;
                    bool save = settings.SaveOnConfigSet;
                    bool value = entry.Value;
                    settings.SaveOnConfigSet = false;
                    bool follows;
                    try
                    {
                        entry.Value = false;
                        follows = !VisorRainSettings.Enabled;
                        entry.Value = true;
                        follows &= VisorRainSettings.Enabled;
                    }
                    finally
                    {
                        entry.Value = value;
                        settings.SaveOnConfigSet = save;
                    }

                    assert(follows, "VR-A4: the effective setting must follow the Visor Rain key, off and on.");
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // ---- Rain stage simulation (#1789 W5-R; R6-R #1882: the mock's drop rule) ----

        private const float SimDelta = 1f / 60f;
        private const float SimAspect = 1.65f;
        private const float LookLevel = 0f; // dot(view, up) looking level: the look weight's floor
        private const VisorRainDropState Rest = VisorRainDropState.Rest;
        private const VisorRainDropState Hang = VisorRainDropState.Hang;
        private const VisorRainDropState Running = VisorRainDropState.Run;
        private const int Slots = VisorRainSimModel.GpuCapacity;

        private static VisorRainSimInput SimInput(bool landing, bool stormy = false, float lookUpDot = 1f,
            bool sprinting = false, float moveInputSqr = 0f) =>
            new VisorRainSimInput
            {
                DeltaTime = SimDelta,
                Landing = landing,
                Stormy = stormy,
                LookUpDot = lookUpDot,
                GravityX = 0f,
                GravityY = -1f,
                Aspect = SimAspect,
                Sprinting = sprinting,
                MoveInputSqr = moveInputSqr,
            };

        // Every draw is Value: a row fixes the random stream, and may change it between steps.
        private sealed class FixedRandom : Random
        {
            internal double Value;

            internal FixedRandom(double value)
            {
                Value = value;
            }

            public override double NextDouble() => Value;
        }

        // A seeded stream that counts its draws.
        private sealed class CountingRandom : Random
        {
            internal int Draws;

            internal CountingRandom(int seed)
                : base(seed)
            {
            }

            public override double NextDouble()
            {
                Draws++;
                return base.NextDouble();
            }
        }

        // No landings of its own (the glass still counts as in the rain while landing): rows place their drops.
        private static VisorRainSimModel QuietSim(int seed = 1) => new VisorRainSimModel(seed) { TestLandingScale = 0f };

        private static void Steps(VisorRainSimModel sim, in VisorRainSimInput input, int count)
        {
            for (int step = 0; step < count; step++)
                sim.Step(in input);
        }

        // A run that leaves no residue, so a row sees its own path.
        private static int PlaceRun(VisorRainSimModel sim, float x, float y, float radius, float seed = 0f)
        {
            int slot = sim.PlaceDrop(Running, x, y, radius, seed);
            if (slot >= 0)
                sim.Slot(slot).NextResidue = 100f;
            return slot;
        }

        // The counters agree with the slots.
        private static bool CountsMatch(VisorRainSimModel sim)
        {
            int resting = 0;
            int running = 0;
            for (int i = 0; i < Slots; i++)
            {
                ref VisorRainSimModel.Drop drop = ref sim.Slot(i);
                if (!drop.Alive)
                    continue;
                if (drop.State == Running)
                    running++;
                else
                    resting++;
            }

            return resting == sim.RestingCount && running == sim.RunnerCount && resting + running == sim.LiveCount;
        }

        // Nothing on or behind the glass and nothing counted.
        private static bool IsClear(VisorRainSimModel sim, VisorRainGpuDrop[] drops, VisorRainGpuTrail[] stamps) =>
            sim.LiveCount == 0 && sim.RestingCount == 0 && sim.RunnerCount == 0 && sim.Wetness == 0f && sim.Dryness == 0f
            && sim.Wind == 0f && sim.TrailLevel == 0f && sim.WriteDrops(drops) == 0 && sim.WriteTrailStamps(stamps) == 0
            && sim.LandedTotal == 0 && sim.RefusedLandings == 0 && sim.CondensedTotal == 0 && sim.BrowTotal == 0
            && !sim.HasCondensation && !sim.IsActive && !sim.Drying && !sim.BeadLayerOn && sim.GlassWetness == 0f;

        // Landings owed after `steps` steps from a standing start: the rate behind the landing ramp.
        private static int OwedLandings(float rate, int steps)
        {
            double owed = 0.0;
            for (int step = 1; step <= steps; step++)
                owed += rate * Math.Min(1.0, VisorRainModel.LandingRampPerSecond * step * (double)SimDelta) * SimDelta;
            return (int)Math.Floor(owed);
        }

        // Test tables standing in for the helmet's edges: helmet U in, the edge's V out, negative where there is no piece.
        private static float TestBrow(float u) => u > 0.05f && u < 0.95f ? 0.93f : -1f;

        private static float TestChin(float u) => u > 0.33f && u < 0.67f ? 0.12f : -1f;

        // RestingCapacity small resting drops in the left third of the glass, out of every row's way.
        private static void FillResting(VisorRainSimModel sim)
        {
            for (int i = 0; i < VisorRainSimModel.RestingCapacity; i++)
                sim.PlaceDrop(Rest, 0.01f + (i % 16) * 0.0187f, 0.02f + (i / 16) * 0.04f, 0.01f);
        }

        // Two models write the same drops, field by field.
        private static bool SameDrops(VisorRainSimModel a, VisorRainSimModel b, VisorRainGpuDrop[] dropsA, VisorRainGpuDrop[] dropsB)
        {
            int count = a.WriteDrops(dropsA);
            if (count != b.WriteDrops(dropsB))
                return false;
            for (int i = 0; i < count; i++)
            {
                VisorRainGpuDrop x = dropsA[i];
                VisorRainGpuDrop y = dropsB[i];
                if (x.X != y.X || x.Y != y.Y || x.Radius != y.Radius || x.Height != y.Height || x.Angle != y.Angle
                    || x.Stretch != y.Stretch || x.Seed != y.Seed || x.Sag != y.Sag)
                    return false;
            }

            return true;
        }

        private static void LandingSizesFollowThePowerLaw(Action<bool, string> assert)
        {
            float min = VisorRainModel.DropMinRadius;
            float max = VisorRainModel.DropMaxRadius;
            float storm = VisorRainModel.Storm.Size;
            assert(min == 0.0075f && max == 0.024f && VisorRainModel.DropRadiusShape == 2.6f && storm == 1.25f
                && VisorRainModel.Light.Size == 1f,
                "VR2-SIZE: landings run from 0.0075 to 0.024 frame heights on a 2.6 power law, 1.25 times larger in a storm.");
            assert(VisorRainModel.LandingRadius(0f, false) == min && VisorRainModel.LandingRadius(0f, true) == min * storm,
                "VR2-SIZE: the smallest draw lands the smallest drop, 1.25 times larger in a storm.");

            float previous = 0f;
            bool rising = true;
            bool inside = true;
            for (int i = 0; i < 1000; i++)
            {
                float u = i / 1000f;
                float light = VisorRainModel.LandingRadius(u, false);
                rising &= light >= previous;
                inside &= light >= min && light <= max && VisorRainModel.LandingRadius(u, true) == light * storm;
                previous = light;
            }

            assert(rising && inside,
                "VR2-SIZE: the landing radius never falls as the draw rises, stays in [0.0075, 0.024] and is 1.25 times larger in a storm.");
            assert(VisorRainModel.LandingRadius(0.99f, false) == max && VisorRainModel.LandingRadius(0.99f, true) == max * storm
                && VisorRainModel.LandingRadius(1f, false) == max && VisorRainModel.LandingRadius(float.NaN, false) == min,
                "VR2-SIZE: the largest draws land at the 0.024 cap (1.25 times it in a storm), and a NaN draw lands the smallest drop.");
            double median = min * Math.Pow(2.0, 1.0 / VisorRainModel.DropRadiusShape);
            assert(Math.Abs(VisorRainModel.LandingRadius(0.5f, false) - median) < 1e-6,
                $"VR2-SIZE: the median landing must be 0.0075 x 2^(1/2.6) = {median:0.00000} (got {VisorRainModel.LandingRadius(0.5f, false):0.00000}).");
            float largeShare = (float)Math.Pow(0.012 / min, -VisorRainModel.DropRadiusShape);
            assert(VisorRainModel.LandingRadius(1f - largeShare - 0.005f, false) < 0.012f
                && VisorRainModel.LandingRadius(1f - largeShare + 0.005f, false) > 0.012f,
                $"VR2-SIZE: many small drops and few large: only (0.012 / 0.0075)^-2.6 = {largeShare:P1} of landings exceed 0.012.");

            foreach (bool stormy in new[] { false, true })
            {
                var sim = new VisorRainSimModel(new FixedRandom(0.5)) { TestLandingScale = stormy ? 60f : 100f };
                VisorRainSimInput rain = SimInput(true, stormy);
                sim.Step(in rain);
                float expected = VisorRainModel.LandingRadius(0.5f, stormy) - VisorRainModel.EvaporationWet * SimDelta;
                assert(sim.LandedTotal == 1 && sim.LiveCount == 1 && Math.Abs(sim.Slot(0).Radius - expected) < 1e-7f,
                    $"VR2-SIZE: stormy={stormy}: the simulation must land the radius of its draw ({sim.LandedTotal} landed, radius {sim.Slot(0).Radius}, expected {expected}).");
            }
        }

        private static void LandingMergesIntoATouchedDrop(Action<bool, string> assert)
        {
            float a = 0.01f;
            float b = 0.014f;
            float reach = (a + b) * VisorRainModel.MergeReach;
            assert(VisorRainModel.MergeReach == 0.85f && VisorRainModel.MergedRadiusCap == 0.034f,
                "VR2-LAND-MERGE: drops touch within 0.85 of their summed radii and merge up to a 0.034 radius.");
            assert(VisorRainModel.Touches(reach * 0.999f, 0f, a, b) && VisorRainModel.Touches(0f, -reach * 0.999f, a, b),
                "VR2-LAND-MERGE: drops just inside the reach touch, across or along the glass.");
            assert(!VisorRainModel.Touches(reach * 1.001f, 0f, a, b) && !VisorRainModel.Touches(0f, reach * 1.001f, a, b),
                "VR2-LAND-MERGE: drops just outside the reach stay apart.");
            assert(VisorRainModel.Touches(reach * 0.7f, reach * 0.7f, a, b) && !VisorRainModel.Touches(reach * 0.72f, reach * 0.72f, a, b),
                "VR2-LAND-MERGE: the touch test uses the true centre distance, not a per-axis box.");
            assert(VisorRainModel.Touches(0.01f, -0.005f, a, b) == VisorRainModel.Touches(-0.01f, 0.005f, b, a)
                && !VisorRainModel.Touches(float.NaN, 0f, a, b) && !VisorRainModel.Touches(0f, 0f, float.NaN, b)
                && !VisorRainModel.Touches(0f, 0f, 0f, 0f),
                "VR2-LAND-MERGE: the touch test does not depend on which drop is first, and NaN or two empty drops never touch.");

            float cap = VisorRainModel.MergedRadiusCap;
            double capVolume = (double)cap * cap * cap;
            bool merges = true;
            for (float r1 = VisorRainModel.DropGoneRadius; r1 <= cap; r1 += 0.001f)
            {
                for (float r2 = VisorRainModel.DropGoneRadius; r2 <= cap; r2 += 0.001f)
                {
                    float merged = VisorRainModel.MergedRadius(r1, r2);
                    double volume = (double)r1 * r1 * r1 + (double)r2 * r2 * r2;
                    merges &= merged == VisorRainModel.MergedRadius(r2, r1) && merged <= cap
                        && merged >= Math.Min(Math.Max(r1, r2), cap);
                    if (volume < capVolume * 0.999)
                        merges &= Math.Abs((double)merged * merged * merged - volume) < 1e-9;
                    else if (volume > capVolume * 1.001)
                        merges &= merged == cap;
                }
            }

            assert(merges && VisorRainModel.MergedRadius(a, 0f) == a && VisorRainModel.MergedRadius(a, float.NaN) == a,
                "VR2-LAND-MERGE: a merge keeps the summed volume cbrt(r1^3 + r2^3) in either order, never shrinks the larger drop, stops at the cap, and an empty or invalid drop adds nothing.");

            VisorRainSimInput rain = SimInput(true);
            float landing = VisorRainModel.LandingRadius(0.5f, false);
            foreach (float start in new[] { 0.02f, cap })
            {
                var sim = new VisorRainSimModel(new FixedRandom(0.5)) { TestLandingScale = 100f };
                int slot = sim.PlaceDrop(Rest, 0.5f, 0.5f, start, 33f);
                sim.Step(in rain);
                VisorRainSimModel.Drop drop = sim.Slot(slot);
                float expected = VisorRainModel.MergedRadius(start, landing) - VisorRainModel.EvaporationWet * SimDelta;
                assert(sim.LandedTotal == 1 && sim.LiveCount == 1 && drop.Alive && Math.Abs(drop.Radius - expected) < 1e-7f,
                    $"VR2-LAND-MERGE: a drop landing on a resting drop of {start} must merge into it (cbrt of the summed cubes, capped at {cap}), leaving one drop (live {sim.LiveCount}, radius {drop.Radius}, expected {expected}).");
                assert(drop.Seed == 33f && Math.Abs(drop.Age - (VisorRainModel.LandingRepopAge + SimDelta)) < 1e-6f,
                    $"VR2-LAND-MERGE: the merged drop keeps its own seed and pops again from half the landing pop, not from 0 (seed {drop.Seed}, age {drop.Age}).");
            }

            // A landing that touches a run does not merge into it: it rests beside it as a new drop.
            var beside = new VisorRainSimModel(new FixedRandom(0.5)) { TestLandingScale = 100f };
            PlaceRun(beside, 0.5f, 0.5f - 0.017f, 0.011f);
            bool wouldTouch = VisorRainModel.Touches(0f, 0.017f, 0.011f, landing);
            beside.Step(in rain);
            VisorRainSimModel.Drop landed = beside.Slot(1);
            assert(wouldTouch && beside.LandedTotal == 1 && beside.LiveCount == 2 && beside.RunnerCount == 1 && landed.Alive
                && landed.State == Rest && landed.X == 0.5f && landed.Y == 0.5f && CountsMatch(beside),
                $"VR2-LAND-MERGE: a drop landing on a run must rest beside it as a new drop (live {beside.LiveCount}, runs {beside.RunnerCount}).");
        }

        private static void DropPastItsCritHoldsThenRuns(Action<bool, string> assert)
        {
            VisorRainSimInput rain = SimInput(true);
            var sim = QuietSim();
            int slot = sim.PlaceDrop(Rest, 0.5f, 0.5f, 0.02f, 9f);
            sim.Slot(slot).Crit = 0.018f;
            sim.Slot(slot).Hold = 0.5f;
            int ranAt = -1;
            for (int step = 1; step <= 120 && ranAt < 0; step++)
            {
                sim.Step(in rain);
                if (sim.Slot(slot).State == Running)
                    ranAt = step;
            }

            assert(ranAt >= 30 && ranAt <= 31 && sim.Slot(slot).Alive && sim.Slot(slot).Speed == VisorRainModel.RunMinSpeed
                && sim.RunnerCount == 1 && sim.RestingCount == 0 && CountsMatch(sim),
                $"VR2-HOLD-RUN: a resting drop past its Crit must hold its 0.5 s Hold, then run from {VisorRainModel.RunMinSpeed} in its own slot (ran on step {ranAt}).");

            foreach (float crit in new[] { 0.018f, VisorRainModel.NeverRuns })
            {
                var still = QuietSim();
                int drop = still.PlaceDrop(Rest, 0.5f, 0.5f, crit < 1f ? 0.017f : 0.03f);
                still.Slot(drop).Crit = crit;
                Steps(still, in rain, 120);
                assert(still.Slot(drop).State == Rest && still.RunnerCount == 0,
                    $"VR2-HOLD-RUN: a drop at or under its Crit ({crit}) must never run.");
            }

            // With RunnerCapacity runs a drop due to run waits, and runs in the step a run slot frees.
            var full = QuietSim();
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(full, (i + 0.5f) / VisorRainSimModel.RunnerCapacity, i == 0 ? -0.045f : 0.95f, 0.03f);
            int waiting = full.PlaceDrop(Rest, 0.5f, 0.3f, 0.02f);
            full.Slot(waiting).Crit = 0.018f;
            int leftAt = -1;
            int startedAt = -1;
            bool waited = true;
            for (int step = 1; step <= 120 && startedAt < 0; step++)
            {
                full.Step(in rain);
                if (leftAt < 0 && !full.Slot(0).Alive)
                    leftAt = step;
                if (full.Slot(waiting).State == Running)
                    startedAt = step;
                else
                    waited &= full.RunnerCount == VisorRainSimModel.RunnerCapacity;
            }

            assert(waited && leftAt > 0 && startedAt == leftAt && full.RunnerCount == VisorRainSimModel.RunnerCapacity && CountsMatch(full),
                $"VR2-HOLD-RUN: a drop due to run while {VisorRainSimModel.RunnerCapacity} run must wait, and run in the step a run leaves (left {leftAt}, ran {startedAt}).");
        }

        private static void RunSticksAndSlips(Action<bool, string> assert)
        {
            bool noiseInRange = true;
            bool gripInRange = true;
            bool smooth = true;
            for (int s = 0; s <= 270; s++)
            {
                float seed = s * 0.37f;
                for (int a = 0; a < 300; a++)
                {
                    float along = a * 0.013f;
                    float noise = VisorRainModel.LaneNoise(seed, along);
                    noiseInRange &= noise >= -1f && noise <= 1f;
                    smooth &= Math.Abs(VisorRainModel.LaneNoise(seed, along + 1e-4f) - noise) < 0.02f;
                    float grip = VisorRainModel.Grip(seed, along);
                    gripInRange &= grip >= VisorRainModel.GripFloor && grip <= 1f;
                }
            }

            assert(noiseInRange && smooth,
                "VR2-GRIP: the lane noise stays in [-1, 1] for every seed (its hash's fraction is x - floor(x), never negative) and changes smoothly along the lane.");
            float low = 1f;
            float high = 0f;
            for (int i = 0; i <= 200; i++)
            {
                float grip = VisorRainModel.Grip(42f, i * 0.01f);
                low = Math.Min(low, grip);
                high = Math.Max(high, grip);
            }

            assert(gripInRange && VisorRainModel.GripFloor == 0.35f && high - low > 0.2f,
                $"VR2-GRIP: the grip sticks and slips in [0.35, 1] along a run's lane (grip {low:0.00}..{high:0.00} over 2 frame heights).");
            assert(VisorRainModel.RunTargetSpeed(0.012f, 0.85f, 1f) == 0.2f
                && VisorRainModel.RunTargetSpeed(0.005f, 0.85f, 1f) == VisorRainModel.RunMinSpeed
                && VisorRainModel.RunTargetSpeed(0.06f, 0.85f, 1f) == 0.85f
                && Math.Abs(VisorRainModel.RunTargetSpeed(0.012f, 0.85f, 0.5f) - 0.1f) < 1e-7f,
                "VR2-GRIP: a run aims at 0.20 + 22 x (radius - 0.012), at least 0.10 and at most the top speed, times its grip.");

            float response = Math.Min(1f, SimDelta * VisorRainModel.RunResponse);
            var sim = QuietSim();
            int slot = PlaceRun(sim, 0.5f, 0.9f, 0.02f, 42f);
            VisorRainSimInput roof = SimInput(false);
            bool follows = true;
            for (int step = 0; step < 40; step++)
            {
                VisorRainSimModel.Drop before = sim.Slot(slot);
                sim.Step(in roof);
                float target = VisorRainModel.RunTargetSpeed(before.Radius, VisorRainModel.Light.TopSpeed,
                    VisorRainModel.Grip(before.Seed, before.Gone));
                float expected = before.Speed + (target - before.Speed) * response;
                follows &= sim.Slot(slot).State == Running && Math.Abs(sim.Slot(slot).Speed - expected) < 1e-6f;
            }

            assert(follows, "VR2-GRIP: a run's speed moves 5 per second toward its target at the grip of the distance it has run.");

            // Top speed: the weather's while drops land, light rain's 0.85 under a roof whatever the last weather was.
            foreach (bool landing in new[] { true, false })
            foreach (bool stormy in new[] { false, true })
            {
                var big = QuietSim();
                int run = PlaceRun(big, 0.5f, 0.9f, 0.06f, 42f);
                VisorRainSimModel.Drop before = big.Slot(run);
                VisorRainSimInput input = SimInput(landing, stormy);
                big.Step(in input);
                float top = landing ? VisorRainModel.Weather(stormy).TopSpeed : VisorRainModel.Light.TopSpeed;
                float target = VisorRainModel.RunTargetSpeed(before.Radius, top, VisorRainModel.Grip(before.Seed, before.Gone));
                float expected = before.Speed + (target - before.Speed) * response;
                assert(Math.Abs(big.Slot(run).Speed - expected) < 1e-6f,
                    $"VR2-GRIP: landing={landing}, stormy={stormy}: a large run must aim at top speed {top} (speed {big.Slot(run).Speed}, expected {expected}).");
            }
        }

        private static void RunStraysAlongItsLane(Action<bool, string> assert)
        {
            bool bounded = true;
            for (int s = 0; s <= 100; s++)
            {
                for (int a = 0; a < 200; a++)
                {
                    float seed = s * 0.97f;
                    float gone = a * 0.021f;
                    float stray = VisorRainModel.Stray(seed, gone);
                    bounded &= Math.Abs(stray) <= 0.25f && stray == 0.25f * VisorRainModel.LaneNoise(seed + 5f, gone * 0.5f);
                }
            }

            assert(bounded && VisorRainModel.RunStray == 0.25f,
                "VR2-STRAY: a run strays sideways at most 0.25 of its speed, by the lane noise at its seed + 5 and half the distance run.");

            VisorRainSimInput roof = SimInput(false);
            float[] Path(float seed, ref bool ok)
            {
                var sim = QuietSim();
                int slot = PlaceRun(sim, 0.5f, 0.95f, 0.02f, seed);
                var xs = new float[40];
                for (int step = 0; step < xs.Length; step++)
                {
                    VisorRainSimModel.Drop before = sim.Slot(slot);
                    sim.Step(in roof);
                    VisorRainSimModel.Drop after = sim.Slot(slot);
                    float dx = (after.X - before.X) * SimAspect;
                    float dy = after.Y - before.Y;
                    float stray = VisorRainModel.Stray(before.Seed, before.Gone);
                    ok &= after.State == Running && dy < 0f && Math.Abs(dx / -dy - stray) < 1e-3f;
                    xs[step] = after.X;
                }

                return xs;
            }

            bool sideways = true;
            float[] first = Path(42f, ref sideways);
            float[] again = Path(42f, ref sideways);
            float[] other = Path(57f, ref sideways);
            bool same = true;
            bool differs = false;
            for (int i = 0; i < first.Length; i++)
            {
                same &= first[i] == again[i];
                differs |= first[i] != other[i];
            }

            assert(sideways, "VR2-STRAY: under gravity straight down a run moves sideways by its stray share of its downward move.");
            assert(same && differs, "VR2-STRAY: the same seed runs the same crooked lane; another seed runs another.");
        }

        private static void RunTakesUpWhatItTouches(Action<bool, string> assert)
        {
            VisorRainSimInput roof = SimInput(false);
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];

            var sim = QuietSim();
            int run = PlaceRun(sim, 0.5f, 0.8f, 0.02f, 42f);
            int rest = sim.PlaceDrop(Rest, 0.505f, 0.79f, 0.015f);
            sim.Step(in roof);
            int count = sim.WriteTrailStamps(stamps);
            VisorRainSimModel.Drop taker = sim.Slot(run);
            float thinned = 0.02f - VisorRainModel.RunThinning * taker.Gone;
            float moved = stamps[0].X1;
            double takenVolume = (double)0.015f * 0.015f * 0.015f;
            double ownVolume = (double)thinned * thinned * thinned;
            float expectedX = moved + (0.505f - moved) * (float)(takenVolume / (takenVolume + ownVolume));
            float expectedRadius = VisorRainModel.MergedRadius(0.015f, thinned);
            assert(count == 1 && !sim.Slot(rest).Alive && taker.Alive && sim.LiveCount == 1 && sim.RunnerCount == 1
                && sim.RestingCount == 0 && CountsMatch(sim),
                $"VR2-ABSORB: a run must take up a resting drop it touches, leaving one drop (live {sim.LiveCount}).");
            assert(Math.Abs(taker.Radius - expectedRadius) < 1e-7f && Math.Abs(taker.X - expectedX) < 1e-7f,
                $"VR2-ABSORB: the run takes the merged radius and shifts in x toward the other drop by its share of the water (radius {taker.Radius} vs {expectedRadius}, x {taker.X} vs {expectedX}).");

            var capped = QuietSim();
            int big = PlaceRun(capped, 0.5f, 0.8f, 0.03f);
            capped.PlaceDrop(Rest, 0.505f, 0.79f, 0.03f);
            capped.Step(in roof);
            assert(capped.Slot(big).Radius == VisorRainModel.MergedRadiusCap && capped.LiveCount == 1,
                $"VR2-ABSORB: a take-up past the cap must give exactly the {VisorRainModel.MergedRadiusCap} cap (got {capped.Slot(big).Radius}).");

            var chain = QuietSim();
            PlaceRun(chain, 0.5f, 0.8f, 0.02f);
            chain.PlaceDrop(Rest, 0.5f, 0.79f, 0.012f);
            chain.PlaceDrop(Rest, 0.51f, 0.79f, 0.012f);
            chain.Step(in roof);
            assert(chain.LiveCount == 1 && chain.RunnerCount == 1 && CountsMatch(chain),
                $"VR2-ABSORB: a run must take up every drop it touches in one step, one after another (live {chain.LiveCount}).");

            var pair = QuietSim();
            PlaceRun(pair, 0.5f, 0.8f, 0.02f);
            PlaceRun(pair, 0.5f, 0.79f, 0.02f);
            pair.Step(in roof);
            assert(pair.LiveCount == 2 && pair.RunnerCount == 2,
                "VR2-ABSORB: a run must never take up another run.");
        }

        private static void RunLeavesResidue(Action<bool, string> assert)
        {
            float clearSpeed = VisorRainModel.MergeReach * (0.02f + 0.007f) / VisorRainModel.ResidueClearSeconds;
            assert(VisorRainModel.ResidueClearSeconds == 2f / 30f
                && VisorRainModel.ResidueClears(clearSpeed * 1.001f, 0.02f, 0.007f)
                && !VisorRainModel.ResidueClears(clearSpeed * 0.999f, 0.02f, 0.007f)
                && !VisorRainModel.ResidueClears(float.NaN, 0.02f, 0.007f),
                "VR2-RESIDUE: a run clears its residue when it moves 0.85 of their summed radii in two 30 Hz steps (2/30 s), the mock's take-back; NaN never clears.");

            VisorRainSimInput roof = SimInput(false);
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            const float draw = 0.1f; // under the 0.6 chance: every chance passes
            var sim = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 0f };
            int run = sim.PlaceDrop(Running, 0.5f, 0.9f, 0.02f, 42f);
            sim.Slot(run).Speed = 1f; // fast enough to clear what it leaves
            bool firstGap = sim.Slot(run).NextResidue == VisorRainModel.ResidueFirstGap;
            int bornAt = -1;
            float goneBefore = 0f;
            for (int step = 1; step <= 200 && bornAt < 0; step++)
            {
                goneBefore = sim.Slot(run).Gone;
                sim.Step(in roof);
                if (sim.LiveCount > 1)
                    bornAt = step;
            }

            sim.WriteTrailStamps(stamps);
            VisorRainSimModel.Drop runner = sim.Slot(run);
            VisorRainSimModel.Drop left = sim.Slot(1);
            float offset = -VisorRainModel.ResidueSpread + (VisorRainModel.ResidueSpread - -VisorRainModel.ResidueSpread) * draw;
            float expectedX = stamps[0].X0 + offset * runner.Radius / SimAspect;
            float expectedRadius = VisorRainModel.ResidueMinRadius + (VisorRainModel.ResidueMaxRadius - VisorRainModel.ResidueMinRadius) * draw;
            float expectedGap = VisorRainModel.ResidueMinGap + (VisorRainModel.ResidueMaxGap - VisorRainModel.ResidueMinGap) * draw;
            float expectedSeed = 0f + (VisorRainModel.SeedRange - 0f) * draw;
            assert(firstGap && bornAt > 0 && goneBefore < VisorRainModel.ResidueFirstGap + 1e-6f && runner.Gone >= VisorRainModel.ResidueFirstGap - 1e-6f,
                $"VR2-RESIDUE: a run's first residue chance must come after it has run 0.03 frame heights (born on step {bornAt}, run {goneBefore}..{runner.Gone}).");
            assert(left.Alive && left.State == Rest && left.Crit == VisorRainModel.NeverRuns && left.Age == VisorRainModel.LandSeconds
                && !left.Born && left.Radius == expectedRadius && left.Seed == expectedSeed && left.Y == stamps[0].Y0
                && Math.Abs(left.X - expectedX) < 1e-7f && runner.NextResidue == expectedGap && left.Parent == run
                && runner.State == Running && VisorRainModel.ResidueClears(runner.Speed, runner.Radius, left.Radius),
                $"VR2-RESIDUE: a residue a run clears must rest where the run was, up to 0.3 of its radius across its lane, 0.0055..0.0085 across, landed, never running, its run's own, and the next chance must come 0.020..0.050 later (x {left.X} vs {expectedX}, radius {left.Radius}, gap {runner.NextResidue}, parent {left.Parent}).");

            // Too slow to clear it: the mock's run takes it back two 30 Hz steps later, so none is made and the run keeps
            // the water, larger by the residue's volume.
            var slow = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 0f };
            int creep = slow.PlaceDrop(Running, 0.5f, 0.9f, 0.02f, 42f);
            int chanceAt = -1;
            for (int step = 1; step <= 300 && chanceAt < 0; step++)
            {
                slow.Step(in roof);
                if (slow.Slot(creep).NextResidue == expectedGap && slow.Slot(creep).Gone >= VisorRainModel.ResidueFirstGap - 1e-6f)
                    chanceAt = step;
            }

            VisorRainSimModel.Drop crept = slow.Slot(creep);
            float thinnedCreep = 0.02f - VisorRainModel.RunThinning * crept.Gone;
            float grownCreep = VisorRainModel.MergedRadius(expectedRadius, thinnedCreep);
            assert(chanceAt > 0 && slow.LiveCount == 1 && !VisorRainModel.ResidueClears(crept.Speed, thinnedCreep, expectedRadius)
                && Math.Abs(crept.Radius - grownCreep) < 1e-6f,
                $"VR2-RESIDUE: a run too slow to clear its residue (speed {crept.Speed}) must leave none and keep its water, its radius cbrt(r^3 + residue^3) (radius {crept.Radius} vs {grownCreep}, live {slow.LiveCount}).");

            var miss = new VisorRainSimModel(new FixedRandom(0.7)) { TestLandingScale = 0f };
            int lone = miss.PlaceDrop(Running, 0.5f, 0.9f, 0.02f);
            miss.Slot(lone).Speed = 1f;
            bool none = true;
            for (int step = 0; step < 100; step++)
            {
                miss.Step(in roof);
                none &= miss.LiveCount == 1;
            }

            assert(none && miss.Slot(lone).Gone > VisorRainModel.ResidueFirstGap + VisorRainModel.ResidueMaxGap
                && Math.Abs(miss.Slot(lone).Radius - (0.02f - VisorRainModel.RunThinning * miss.Slot(lone).Gone)) < 1e-6f,
                "VR2-RESIDUE: a chance drawn at or over 0.6 must leave nothing and add nothing to the run.");

            var full = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 0f };
            FillResting(full);
            int capped = full.PlaceDrop(Running, 0.6f, 0.9f, 0.02f);
            full.Slot(capped).Speed = 1f; // it would clear its residue: only the cap stops it
            full.Slot(capped).NextResidue = 1e-6f;
            full.Step(in roof);
            assert(full.LiveCount == VisorRainSimModel.RestingCapacity + 1 && full.Slot(capped).NextResidue == expectedGap
                && Math.Abs(full.Slot(capped).Radius - (0.02f - VisorRainModel.RunThinning * full.Slot(capped).Gone)) < 1e-6f,
                "VR2-RESIDUE: with 384 drops resting a residue chance must leave nothing and add nothing to the run.");

            // A run never takes up its own residue; another run takes it up as any resting drop.
            foreach (bool own in new[] { true, false })
            {
                var pair = QuietSim();
                int parent = PlaceRun(pair, own ? 0.5f : 0.2f, 0.8f, 0.02f);
                int residue = pair.PlaceDrop(Rest, 0.5f, 0.79f, 0.007f);
                pair.Slot(residue).Parent = parent;
                if (!own)
                    PlaceRun(pair, 0.5f, 0.8f, 0.02f);
                pair.Step(in roof);
                assert(own ? pair.Slot(residue).Alive && pair.Slot(residue).Parent == parent : !pair.Slot(residue).Alive,
                    own
                        ? "VR2-RESIDUE: a run must pass over its own residue without taking it up."
                        : "VR2-RESIDUE: a run must take up another run's residue it touches.");
            }

            var release = QuietSim();
            int stopping = PlaceRun(release, 0.3f, 0.5f, 0.0106f);
            int orphanA = release.PlaceDrop(Rest, 0.7f, 0.5f, 0.007f);
            release.Slot(orphanA).Parent = stopping;
            int leaving = PlaceRun(release, 0.5f, -0.045f, 0.03f);
            int orphanB = release.PlaceDrop(Rest, 0.8f, 0.5f, 0.007f);
            release.Slot(orphanB).Parent = leaving;
            Steps(release, in roof, 30);
            assert(release.Slot(stopping).State == Rest && !release.Slot(leaving).Alive && release.Slot(orphanA).Alive
                && release.Slot(orphanB).Alive && release.Slot(orphanA).Parent == -1 && release.Slot(orphanB).Parent == -1,
                "VR2-RESIDUE: once its run stops or leaves the glass a residue is any run's to take up (a later run in that slot's too).");

            // The same run at 30, 60 and 144 Hz over the same distance: the residues it leaves must not follow the frame
            // rate. The fast run takes the lane with the most grip among 200 seeds, the slow one the least.
            const float fastDistance = 0.8f;
            const float slowDistance = 0.15f;
            float fastSeed = 0f;
            float slowSeed = 0f;
            float most = 0f;
            float least = 2f;
            for (int s = 0; s < 200; s++)
            {
                float fastGrip = MeanGrip(s, fastDistance);
                float slowGrip = MeanGrip(s, slowDistance);
                if (fastGrip > most)
                {
                    most = fastGrip;
                    fastSeed = s;
                }

                if (slowGrip < least)
                {
                    least = slowGrip;
                    slowSeed = s;
                }
            }

            float[] stepSeconds = { 1f / 30f, 1f / 60f, 1f / 144f };
            var made = new int[stepSeconds.Length];
            bool slowNone = true;
            bool slowLarger = true;
            for (int k = 0; k < stepSeconds.Length; k++)
            {
                VisorRainSimInput input = roof;
                input.DeltaTime = stepSeconds[k];
                var fast = new VisorRainSimModel(17) { TestLandingScale = 0f };
                int fastRun = fast.PlaceDrop(Running, 0.5f, 0.95f, VisorRainModel.MergedRadiusCap, fastSeed);
                made[k] = ResiduesOver(fast, fastRun, in input, fastDistance);

                var creeping = new VisorRainSimModel(17) { TestLandingScale = 0f };
                int slowRun = creeping.PlaceDrop(Running, 0.5f, 0.95f, 0.013f, slowSeed);
                slowNone &= ResiduesOver(creeping, slowRun, in input, slowDistance) == 0;
                var plain = QuietSim(17);
                int plainRun = PlaceRun(plain, 0.5f, 0.95f, 0.013f, slowSeed);
                ResiduesOver(plain, plainRun, in input, slowDistance);
                slowLarger &= creeping.Slot(slowRun).Radius > plain.Slot(plainRun).Radius;
            }

            int reference = made[1];
            int tolerance = Math.Max(1, (int)Math.Ceiling(0.25 * reference));
            bool agree = true;
            for (int k = 0; k < made.Length; k++)
                agree &= made[k] >= 1 && Math.Abs(made[k] - reference) <= tolerance;
            assert(agree,
                $"VR2-RESIDUE: a fast run (0.034, mean grip {most:0.00}) over {fastDistance} frame heights must leave at least one residue and about as many at 30, 60 and 144 Hz, within 25 % or 1 (made {made[0]}, {made[1]}, {made[2]}).");
            assert(slowNone && slowLarger,
                $"VR2-RESIDUE: a slow run (0.013, mean grip {least:0.00}) must leave no residue at 30, 60 or 144 Hz and end larger than the same run with no residue chances (none {slowNone}, larger {slowLarger}).");
        }

        // The mean grip of a lane over its first `distance` frame heights.
        private static float MeanGrip(float seed, float distance)
        {
            float sum = 0f;
            int count = 0;
            for (int i = 0; i * 0.005f <= distance; i++)
            {
                sum += VisorRainModel.Grip(seed, i * 0.005f);
                count++;
            }

            return sum / count;
        }

        // The residues a run leaves until it has run `distance` frame heights (or ends), counted as they are made.
        private static int ResiduesOver(VisorRainSimModel sim, int run, in VisorRainSimInput input, float distance)
        {
            var alive = new bool[Slots];
            for (int i = 0; i < Slots; i++)
                alive[i] = sim.Slot(i).Alive;
            int made = 0;
            for (int step = 0; step < 5000 && sim.Slot(run).Alive && sim.Slot(run).State == Running && sim.Slot(run).Gone < distance; step++)
            {
                sim.Step(in input);
                for (int i = 0; i < Slots; i++)
                {
                    bool now = sim.Slot(i).Alive;
                    if (now && !alive[i])
                        made++;
                    alive[i] = now;
                }
            }

            return made;
        }

        private static void RunEndsOnTheChinOutOfViewOrThinned(Action<bool, string> assert)
        {
            VisorRainSimInput roof = SimInput(false);
            float margin = VisorRainModel.ViewMargin;
            // Gravity x, gravity y, start x, start y: out of the bottom, the right and the left.
            float[,] exits = { { 0f, -1f, 0.5f, -0.04f }, { 1f, 0f, 1f + 0.04f / SimAspect, 0.5f }, { -1f, 0f, -0.04f / SimAspect, 0.5f } };
            for (int e = 0; e < 3; e++)
            {
                VisorRainSimInput input = roof;
                input.GravityX = exits[e, 0];
                input.GravityY = exits[e, 1];
                var sim = QuietSim();
                int slot = PlaceRun(sim, exits[e, 2], exits[e, 3], 0.03f);
                VisorRainSimModel.Drop last = sim.Slot(slot);
                int steps = 0;
                while (sim.Slot(slot).Alive && steps++ < 120)
                {
                    last = sim.Slot(slot);
                    sim.Step(in input);
                }

                VisorRainSimModel.Drop gone = sim.Slot(slot);
                bool lastInside = last.Y >= -margin && last.X >= -margin / SimAspect && last.X <= 1f + margin / SimAspect;
                bool goneOutside = gone.Y < -margin || gone.X < -margin / SimAspect || gone.X > 1f + margin / SimAspect;
                assert(!gone.Alive && lastInside && goneOutside && sim.LiveCount == 0 && CountsMatch(sim),
                    $"VR2-RUN-END: a run must be removed exactly when it is {margin} frame heights past the view's edge (gravity {exits[e, 0]}, {exits[e, 1]}).");
            }

            VisorRainSimInput rain = SimInput(true);
            var thin = QuietSim();
            int thinning = PlaceRun(thin, 0.5f, 0.5f, 0.0106f, 5f);
            int stoppedAt = -1;
            for (int step = 1; step <= 60 && stoppedAt < 0; step++)
            {
                thin.Step(in rain);
                if (thin.Slot(thinning).State != Running)
                    stoppedAt = step;
            }

            VisorRainSimModel.Drop stopped = thin.Slot(thinning);
            assert(stoppedAt > 0 && stopped.Alive && stopped.State == Rest && stopped.Crit == VisorRainModel.NeverRuns
                && stopped.Speed == 0f && stopped.Radius < VisorRainModel.RunStopRadius && !stopped.OnEdge && thin.RunnerCount == 0,
                $"VR2-RUN-END: a run thinned under {VisorRainModel.RunStopRadius} must stop and rest (stopped on step {stoppedAt}).");
            bool stays = true;
            for (int step = 0; step < 120; step++)
            {
                thin.Step(in rain);
                stays &= thin.Slot(thinning).State == Rest;
            }

            assert(stays && thin.Slot(thinning).Alive, "VR2-RUN-END: a stopped run must never run again.");

            var sit = QuietSim();
            sit.ChinEdge = at => 0.3f;
            int sitter = PlaceRun(sit, 0.5f, 0.35f, 0.02f);
            Steps(sit, in roof, 120);
            VisorRainSimModel.Drop seated = sit.Slot(sitter);
            assert(seated.Alive && seated.State == Rest && seated.OnEdge && seated.Crit == VisorRainModel.NeverRuns && seated.Speed == 0f,
                "VR2-RUN-END: a run that meets the chin piece must rest on its edge for good.");
        }

        private static void SameStepGuardSkipsTakenAndNewDrops(Action<bool, string> assert)
        {
            VisorRainSimInput roof = SimInput(false);
            var alone = QuietSim();
            int due = alone.PlaceDrop(Rest, 0.5f, 0.49f, 0.02f);
            alone.Slot(due).Crit = 0.01f;
            alone.Slot(due).Hold = 0.001f;
            alone.Step(in roof);
            bool dueToRun = alone.Slot(due).State == Running && alone.RunnerCount == 1;

            var sim = QuietSim();
            int run = PlaceRun(sim, 0.5f, 0.5f, 0.02f);
            int later = sim.PlaceDrop(Rest, 0.5f, 0.49f, 0.02f);
            sim.Slot(later).Crit = 0.01f;
            sim.Slot(later).Hold = 0.001f;
            sim.Step(in roof);
            VisorRainSimModel.Drop taken = sim.Slot(later);
            float thinned = 0.02f - VisorRainModel.RunThinning * sim.Slot(run).Gone;
            assert(dueToRun && run < later && !taken.Alive && taken.State == Rest && sim.RunnerCount == 1 && sim.RestingCount == 0
                && sim.LiveCount == 1 && CountsMatch(sim) && sim.Slot(run).Radius == VisorRainModel.MergedRadius(0.02f, thinned),
                $"VR2-SAME-STEP: a drop due to run that an earlier run takes up in the same step must not run, and is taken up and counted once (live {sim.LiveCount}, runs {sim.RunnerCount}, resting {sim.RestingCount}).");

            var residueSim = new VisorRainSimModel(new FixedRandom(0.5)) { TestLandingScale = 0f };
            int runner = residueSim.PlaceDrop(Running, 0.5f, 0.5f, 0.02f);
            residueSim.Slot(runner).Speed = 1f; // fast enough to clear what it leaves
            residueSim.Slot(runner).NextResidue = 1e-6f;
            residueSim.Step(in roof);
            VisorRainSimModel.Drop born = residueSim.Slot(1);
            float bornRadius = VisorRainModel.ResidueMinRadius + (VisorRainModel.ResidueMaxRadius - VisorRainModel.ResidueMinRadius) * 0.5f;
            assert(runner == 0 && born.Alive && born.Crit == VisorRainModel.NeverRuns && born.Radius == bornRadius
                && born.Age == VisorRainModel.LandSeconds && !born.Born && residueSim.LiveCount == 2 && CountsMatch(residueSim),
                $"VR2-SAME-STEP: a residue made into a slot the loop has not reached yet must not be stepped that step, no evaporation and no age (radius {born.Radius}, age {born.Age}).");
        }

        private static void CapsHoldTheSlots(Action<bool, string> assert)
        {
            assert(VisorRainSimModel.RestingCapacity == 384 && VisorRainSimModel.RunnerCapacity == 16
                && VisorRainSimModel.GpuCapacity == 400 && VisorRainSimModel.TrailCapacity == 24
                && VisorRainModel.MaxLandingCarry == 8f && VisorRainModel.MaxSpawnCarry == 3f,
                "VR2-CAPS: 384 resting and 16 running drops in 400 slots, 24 trail stamps, 8 landings and 3 fog beads owed at most.");

            var counting = new CountingRandom(3);
            var sim = new VisorRainSimModel(counting) { TestLandingScale = 1000f };
            FillResting(sim);
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            VisorRainSimInput storm = SimInput(true, true);
            sim.Step(in storm);
            assert(sim.RefusedLandings == 8 && sim.LandedTotal == 0 && sim.RestingCount == VisorRainSimModel.RestingCapacity
                && sim.WriteTrailStamps(stamps) == 0 && counting.Draws == 0,
                $"VR2-CAPS: at 384 resting drops each owed landing must be skipped before any draw and make no streak ({sim.RefusedLandings} skipped, {counting.Draws} draws).");
            assert(sim.PlaceDrop(Rest, 0.9f, 0.9f, 0.01f) == -1, "VR2-CAPS: no 385th resting drop may be placed.");

            var runs = QuietSim();
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(runs, (i + 0.5f) / VisorRainSimModel.RunnerCapacity, 0.9f, 0.02f);
            assert(runs.PlaceDrop(Running, 0.5f, 0.5f, 0.02f) == -1 && runs.RunnerCount == VisorRainSimModel.RunnerCapacity,
                "VR2-CAPS: no 17th run may be placed.");

            var fog = new VisorRainSimModel(4);
            FillResting(fog);
            VisorRainSimInput beads = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            Steps(fog, in beads, 60);
            assert(fog.CondensedTotal == 0 && fog.RestingCount == VisorRainSimModel.RestingCapacity,
                "VR2-CAPS: at 384 resting drops no fog bead may form.");

            // A storm looking up at four times the landing rate fills the glass. Between two steps the drops that do not
            // run may only go past 384 (or past where they already were) by runs that stopped in that step: landings,
            // brow beads and residue are made only below 384. A slot whose run left and that a residue took again counts
            // as a stop too, which only widens the bound.
            var steady = new VisorRainSimModel(7) { BrowEdge = TestBrow, ChinEdge = TestChin, TestLandingScale = 4f };
            var drops = new VisorRainGpuDrop[Slots];
            var ranBefore = new bool[Slots];
            VisorRainSimInput stormUp = SimInput(true, true, 1f);
            bool capHeld = true;
            bool runsHeld = true;
            bool written = true;
            int mostResting = 0;
            int mostRunning = 0;
            for (int step = 1; step <= 3600; step++)
            {
                int restingBefore = steady.RestingCount;
                for (int i = 0; i < Slots; i++)
                    ranBefore[i] = steady.Slot(i).Alive && steady.Slot(i).State == Running;
                steady.Step(in stormUp);
                int stopped = 0;
                for (int i = 0; i < Slots; i++)
                {
                    if (ranBefore[i] && steady.Slot(i).Alive && steady.Slot(i).State != Running)
                        stopped++;
                }

                capHeld &= steady.RestingCount <= Math.Max(restingBefore, VisorRainSimModel.RestingCapacity) + stopped;
                runsHeld &= steady.RunnerCount <= VisorRainSimModel.RunnerCapacity;
                mostResting = Math.Max(mostResting, steady.RestingCount);
                mostRunning = Math.Max(mostRunning, steady.RunnerCount);
                if (step % 60 == 0)
                    written &= steady.WriteDrops(drops) == steady.LiveCount && CountsMatch(steady);
            }

            assert(capHeld && mostResting >= VisorRainSimModel.RestingCapacity && steady.RefusedLandings > 0,
                $"VR2-CAPS: in a minute of storm looking up, landings, brow beads and residue must never take the drops that do not run past 384; only runs that stop may (most {mostResting}, {steady.RefusedLandings} landings skipped).");
            assert(runsHeld && mostRunning == VisorRainSimModel.RunnerCapacity,
                $"VR2-CAPS: in a minute of storm looking up a 17th run must never start while 16 run (most {mostRunning}).");
            assert(written, "VR2-CAPS: in a minute of storm WriteDrops must write every live drop and the counters must agree with the slots.");

            // The one way past 384, as in the mock: runs that stop (or sit on the chin) while 384 rest. At most 16 run,
            // so the 400 slots still hold; with all 400 taken nothing lands, beads or streaks.
            var over = new VisorRainSimModel(9) { BrowEdge = TestBrow, TestLandingScale = 1000f };
            FillResting(over);
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(over, 0.4f + i * 0.035f, 0.6f, 0.0106f);
            VisorRainSimInput roofOver = SimInput(false);
            int stoppedAt = -1;
            for (int step = 1; step <= 60 && stoppedAt < 0; step++)
            {
                over.Step(in roofOver);
                if (over.RunnerCount == 0)
                    stoppedAt = step;
            }

            bool filled = stoppedAt > 0 && over.RestingCount == Slots && over.LiveCount == Slots && over.WriteDrops(drops) == Slots;
            var overStamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            VisorRainSimInput stormOver = SimInput(true, true);
            Steps(over, in stormOver, 90);
            assert(filled && over.LiveCount == Slots && over.RestingCount == Slots && over.LandedTotal == 0 && over.BrowTotal == 0
                && over.RefusedLandings > 0 && over.WriteDrops(drops) == Slots && over.WriteTrailStamps(overStamps) == 0 && CountsMatch(over),
                $"VR2-CAPS: 16 runs that stop while 384 rest take the drops that do not run to 400 and no further; then nothing lands, beads or streaks (stopped on step {stoppedAt}, resting {over.RestingCount}, live {over.LiveCount}, landed {over.LandedTotal}).");
        }

        private static void SeedStaysWithTheDrop(Action<bool, string> assert)
        {
            var random = new FixedRandom(0.5);
            var sim = new VisorRainSimModel(random) { TestLandingScale = 100f };
            var drops = new VisorRainGpuDrop[Slots];
            VisorRainSimInput rain = SimInput(true);
            int dying = sim.PlaceDrop(Rest, 0.1f, 0.1f, 0.0046f, 3f); // evaporates within a quarter second
            sim.Step(in rain); // one landing at (0.5, 0.5) into slot 1, seed 50
            const int tracked = 1;
            bool landed = sim.LandedTotal == 1 && sim.Slot(tracked).Alive && sim.Slot(tracked).Seed == 50f;
            sim.TestLandingScale = 0f;
            random.Value = 0.9; // a seed drawn from here on would be 90
            sim.Slot(tracked).Radius = 0.02f; // past its run radius: it holds, then runs
            int taken = sim.PlaceDrop(Rest, 0.5f, 0.45f, 0.012f, 7f); // in its path
            sim.ChinEdge = at => 0.3f;
            bool kept = true;
            bool ran = false;
            bool tookUp = false;
            bool shifted = false;
            for (int step = 0; step < 600 && !sim.Slot(tracked).OnEdge; step++)
            {
                sim.Step(in rain);
                VisorRainSimModel.Drop drop = sim.Slot(tracked);
                ran |= drop.State == Running;
                tookUp |= !sim.Slot(taken).Alive;
                shifted |= !sim.Slot(dying).Alive;
                int index = sim.Slot(dying).Alive ? 1 : 0;
                int count = sim.WriteDrops(drops);
                kept &= drop.Alive && drop.Seed == 50f && count > index && drops[index].Seed == 50f
                    && drops[index].X == drop.X && drops[index].Y == drop.Y;
            }

            assert(landed && ran && tookUp && shifted && sim.Slot(tracked).OnEdge && kept,
                $"VR2-SEED: a drop must keep the seed drawn when it landed through its hold, its run, taking up another drop, a drop before it going and sitting on the chin edge, and WriteDrops must carry it at every buffer index (landed {landed}, ran {ran}, took up {tookUp}, shifted {shifted}, on edge {sim.Slot(tracked).OnEdge}).");

            var stopper = QuietSim();
            int stop = PlaceRun(stopper, 0.5f, 0.5f, 0.0106f, 61f);
            VisorRainSimInput roof = SimInput(false);
            Steps(stopper, in roof, 30);
            assert(stopper.Slot(stop).State == Rest && stopper.Slot(stop).Seed == 61f,
                "VR2-SEED: a run that thins to a stop must keep its seed.");
        }

        private static void SprintStartShedsTheGlass(Action<bool, string> assert)
        {
            assert(VisorRainModel.ShedMinRadius == VisorRainModel.RunStopRadius
                && VisorRainModel.ShedDooms(VisorRainModel.ShedMinRadius * 0.99f) && !VisorRainModel.ShedDooms(VisorRainModel.ShedMinRadius)
                && !VisorRainModel.ShedDooms(0.03f) && VisorRainModel.ShedDooms(float.NaN),
                "VR2-SHED: a sprint start dooms drops under 0.0105 (the size a run stops at) and NaN, and no larger one.");
            assert(VisorRainModel.ShedSpeed == 0.685f && VisorRainModel.ShedDieSeconds == 0.3f && VisorRainModel.ShedCooldown == 1.5f
                && VisorRainModel.ShedKick == 0.006f && VisorRainModel.ShedJitter == 0.02f && VisorRainModel.ShedMoveInputSqr == 0.01f,
                "VR2-SHED: the shed adds 0.685 speed, dooms in 0.3 s, cools down 1.5 s, kicks 0.006 and jitters 0.02.");

            const float dt = 1f / 60f;
            var state = default(VisorRainModel.ShedState);
            assert(!VisorRainModel.StepShed(ref state, true, 0f, dt) && !VisorRainModel.StepShed(ref state, false, 1f, dt),
                "VR2-SHED: sprinting in place or walking must not shed.");
            assert(VisorRainModel.StepShed(ref state, true, 1f, dt),
                "VR2-SHED: starting to sprint while moving must shed.");
            bool held = false;
            for (int frame = 0; frame < 200; frame++)
                held |= VisorRainModel.StepShed(ref state, true, 1f, dt);
            assert(!held, "VR2-SHED: holding the sprint must shed only once.");

            state = default;
            VisorRainModel.StepShed(ref state, true, 1f, dt);
            VisorRainModel.StepShed(ref state, false, 1f, dt);
            assert(!VisorRainModel.StepShed(ref state, true, 1f, dt),
                "VR2-SHED: a sprint restarted inside the cooldown must not shed.");
            VisorRainModel.StepShed(ref state, false, 1f, dt);
            int frames = (int)Math.Ceiling(VisorRainModel.ShedCooldown / dt) + 1;
            for (int frame = 0; frame < frames; frame++)
                VisorRainModel.StepShed(ref state, false, 1f, dt);
            assert(VisorRainModel.StepShed(ref state, true, 1f, dt),
                "VR2-SHED: a sprint started after the cooldown must shed again.");

            state = default;
            VisorRainModel.StepShed(ref state, true, 1f, dt);
            VisorRainModel.StepShed(ref state, true, 1f, float.NaN);
            VisorRainModel.StepShed(ref state, false, 1f, -1f);
            assert(!VisorRainModel.StepShed(ref state, true, 1f, 0f),
                "VR2-SHED: an invalid or zero step must not run the cooldown down.");

            VisorRainSimInput idle = SimInput(true);
            VisorRainSimInput sprint = SimInput(true, false, 1f, true, 1f);
            var drops = new VisorRainGpuDrop[Slots];
            var sim = QuietSim();
            int small = sim.PlaceDrop(Rest, 0.3f, 0.5f, 0.008f);
            int large = sim.PlaceDrop(Rest, 0.7f, 0.6f, 0.015f, 42f);
            int run = PlaceRun(sim, 0.1f, 0.9f, 0.02f, 7f);
            sim.Step(in idle);
            assert(sim.Slot(small).Doom == 0f && sim.Slot(large).State == Rest && sim.RunnerCount == 1,
                "VR2-SHED: nothing may shed before a sprint starts.");
            VisorRainSimModel.Drop smallBefore = sim.Slot(small);
            VisorRainSimModel.Drop largeBefore = sim.Slot(large);
            VisorRainSimModel.Drop runBefore = sim.Slot(run);
            sim.Step(in sprint);
            float response = Math.Min(1f, SimDelta * VisorRainModel.RunResponse);
            VisorRainSimModel.Drop doomed = sim.Slot(small);
            assert(Math.Abs(doomed.Doom - (VisorRainModel.ShedDieSeconds - SimDelta)) < 1e-6f && doomed.X == smallBefore.X
                && Math.Abs(doomed.Y - (smallBefore.Y - VisorRainModel.ShedKick * SimAspect)) < 1e-6f,
                $"VR2-SHED: a sprint start must doom a drop under 0.0105 to go within 0.3 s and kick it along gravity without a nudge (doom {doomed.Doom}, y {smallBefore.Y} -> {doomed.Y}).");
            float largeTarget = VisorRainModel.RunTargetSpeed(largeBefore.Radius, VisorRainModel.Light.TopSpeed,
                VisorRainModel.Grip(largeBefore.Seed, largeBefore.Gone));
            float largeSpeed = VisorRainModel.ShedSpeed + (largeTarget - VisorRainModel.ShedSpeed) * response;
            assert(sim.Slot(large).State == Running && Math.Abs(sim.Slot(large).Speed - largeSpeed) < 1e-6f && largeSpeed > largeTarget,
                $"VR2-SHED: a resting drop of 0.0105 or more must start to run at once with the shed speed {VisorRainModel.ShedSpeed} (speed {sim.Slot(large).Speed}, expected {largeSpeed}).");
            float boosted = runBefore.Speed + VisorRainModel.ShedSpeed;
            float runTarget = VisorRainModel.RunTargetSpeed(runBefore.Radius, VisorRainModel.Light.TopSpeed,
                VisorRainModel.Grip(runBefore.Seed, runBefore.Gone));
            float runSpeed = boosted + (runTarget - boosted) * response;
            assert(Math.Abs(sim.Slot(run).Speed - runSpeed) < 1e-6f,
                $"VR2-SHED: a run must gain the shed speed (speed {sim.Slot(run).Speed}, expected {runSpeed}).");
            int count = sim.WriteDrops(drops);
            float share = doomed.Doom / VisorRainModel.ShedDieSeconds;
            assert(count == 3 && Math.Abs(drops[0].Radius - doomed.Radius * share) < 1e-7f
                && Math.Abs(drops[0].Height - VisorRainModel.Peak(doomed.Radius, 1f) * share) < 1e-7f,
                "VR2-SHED: a doomed drop's GPU radius and height must shrink with the doom left over 0.3 s.");
            int goneAfter = 0;
            while (sim.Slot(small).Alive && goneAfter < 60)
            {
                sim.Step(in sprint);
                goneAfter++;
            }

            assert(!sim.Slot(small).Alive && goneAfter <= (int)Math.Ceiling(VisorRainModel.ShedDieSeconds / SimDelta),
                $"VR2-SHED: a doomed drop must be gone within 0.3 s ({goneAfter + 1} steps).");

            var full = QuietSim();
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(full, (i + 0.5f) / VisorRainSimModel.RunnerCapacity, 0.95f, 0.03f);
            int stays = full.PlaceDrop(Rest, 0.5f, 0.3f, 0.015f);
            full.Step(in idle);
            full.Step(in sprint);
            assert(full.Slot(stays).State == Rest && full.Slot(stays).Doom == 0f && full.RunnerCount == VisorRainSimModel.RunnerCapacity,
                "VR2-SHED: with every run slot taken a large drop must stay where it is.");

            var still = QuietSim();
            int quiet = still.PlaceDrop(Rest, 0.3f, 0.5f, 0.008f);
            VisorRainSimInput inPlace = SimInput(true, false, 1f, true, 0f);
            still.Step(in idle);
            still.Step(in inPlace);
            assert(still.Slot(quiet).Doom == 0f, "VR2-SHED: sprinting without move input must not shed.");

            var again = QuietSim();
            again.Step(in sprint);
            again.Step(in idle);
            int early = again.PlaceDrop(Rest, 0.3f, 0.5f, 0.008f);
            again.Step(in sprint);
            bool cooled = again.Slot(early).Doom == 0f;
            Steps(again, in idle, 100);
            int late = again.PlaceDrop(Rest, 0.6f, 0.5f, 0.008f);
            again.Step(in sprint);
            assert(cooled && again.Slot(late).Doom > 0f,
                "VR2-SHED: a sprint restarted inside the 1.5 s cooldown must not shed; one after it must.");

            var calm = QuietSim();
            var shaken = QuietSim();
            Steps(calm, in idle, 30);
            Steps(shaken, in idle, 30);
            calm.Step(in idle);
            shaken.Step(in sprint);
            assert(calm.Wetness == shaken.Wetness && calm.Dryness == shaken.Dryness && shaken.Wetness > 0f,
                "VR2-SHED: the glass's wetness and dryness must not react to a shed.");
        }

        private static void BrowBeadsGatherAndLetGo(Action<bool, string> assert)
        {
            VisorRainSimInput rain = SimInput(true);
            Func<float, float> leftBrow = at => at < 0.5f ? 0.9f : -1f;
            const float draw = 0.3f;
            var sim = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 0f, BrowEdge = leftBrow };
            int formedAt = -1;
            for (int step = 1; step <= 90 && formedAt < 0; step++)
            {
                sim.Step(in rain);
                if (sim.BrowTotal > 0)
                    formedAt = step;
            }

            VisorRainSimModel.Drop bead = sim.Slot(0);
            float browU = VisorRainModel.BrowMinU + (VisorRainModel.BrowMaxU - VisorRainModel.BrowMinU) * draw;
            float start = VisorRainModel.HangMinStartRadius + (VisorRainModel.HangMaxStartRadius - VisorRainModel.HangMinStartRadius) * draw;
            float grown = start + VisorRainModel.HangGrowth * SimDelta;
            float letGo = VisorRainModel.HangMinLetGo + (VisorRainModel.HangMaxLetGo - VisorRainModel.HangMinLetGo) * draw;
            assert(formedAt >= 59 && formedAt <= 61 && sim.BrowTotal == 1 && bead.Alive && bead.State == Hang && bead.X == browU,
                $"VR2-BROW: the first brow bead must form after 1 s of rain at a U in 0.12..0.88 where the brow has an edge (step {formedAt}, x {bead.X}, expected {browU}).");
            assert(Math.Abs(bead.Radius - grown) < 1e-7f && Math.Abs(bead.Y - (0.9f - bead.Radius * VisorRainModel.HangSit)) < 1e-6f
                && bead.LetGo == letGo && bead.Seed == 0f + (VisorRainModel.SeedRange - 0f) * draw,
                $"VR2-BROW: a brow bead must start at a radius in 0.008..0.011, hang 0.8 of its radius under the edge and let go at 0.012..0.015 (radius {bead.Radius}, expected {grown}, y {bead.Y}, let go {bead.LetGo}).");

            bool grows = true;
            float previous = bead.Radius;
            int letGoAt = -1;
            for (int step = 1; step <= 3000 && letGoAt < 0; step++)
            {
                sim.Step(in rain);
                VisorRainSimModel.Drop hanging = sim.Slot(0);
                if (hanging.State == Running)
                {
                    letGoAt = step;
                    break;
                }

                grows &= hanging.Radius > previous && Math.Abs(hanging.Y - (0.9f - hanging.Radius * VisorRainModel.HangSit)) < 1e-6f;
                previous = hanging.Radius;
            }

            float expectedSteps = (letGo - grown) / (VisorRainModel.HangGrowth * SimDelta);
            assert(grows && letGoAt > 0 && Math.Abs(letGoAt - expectedSteps) <= 2f && sim.Slot(0).Radius >= letGo
                && sim.Slot(0).Speed == VisorRainModel.RunMinSpeed,
                $"VR2-BROW: a brow bead must grow 0.0003 per second in the rain and run from {VisorRainModel.RunMinSpeed} once it reaches its let-go radius (after {letGoAt} steps, expected {expectedSteps:0.0}).");

            foreach (Func<float, float> none in new Func<float, float>[] { null, at => -1f })
            {
                var bare = new VisorRainSimModel(11) { TestLandingScale = 0f, BrowEdge = none };
                Steps(bare, in rain, 600);
                assert(bare.BrowTotal == 0 && bare.LiveCount == 0, "VR2-BROW: no brow bead may form where the brow has no edge.");
            }

            var elsewhere = new VisorRainSimModel(new FixedRandom(0.7)) { TestLandingScale = 0f, BrowEdge = leftBrow };
            Steps(elsewhere, in rain, 600);
            assert(elsewhere.BrowTotal == 0,
                "VR2-BROW: a bead tried at a U where this brow has no edge (0.652; the edge ends at 0.5) must not form.");

            var roofSim = QuietSim();
            roofSim.BrowEdge = leftBrow;
            int hang = roofSim.PlaceDrop(Hang, 0.3f, 0.88f, 0.008f);
            VisorRainSimInput roof = SimInput(false);
            Steps(roofSim, in roof, 30);
            float shrunk = 0.008f - VisorRainModel.EvaporationDry * 30 * SimDelta;
            // The bead hangs by its radius before this step's evaporation.
            float hungBy = roofSim.Slot(hang).Radius + VisorRainModel.EvaporationDry * SimDelta;
            bool shrinks = roofSim.Slot(hang).State == Hang && Math.Abs(roofSim.Slot(hang).Radius - shrunk) < 1e-6f
                && Math.Abs(roofSim.Slot(hang).Y - (0.9f - hungBy * VisorRainModel.HangSit)) < 1e-6f;
            Steps(roofSim, in roof, 600);
            assert(shrinks && !roofSim.Slot(hang).Alive && roofSim.BrowTotal == 0,
                "VR2-BROW: under a roof a brow bead must not grow but evaporate 0.0035 per second until it is gone, and no new bead may form.");

            var crowded = QuietSim();
            crowded.BrowEdge = leftBrow;
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(crowded, (i + 0.5f) / VisorRainSimModel.RunnerCapacity, 0.5f, 0.03f);
            int waiting = crowded.PlaceDrop(Hang, 0.3f, 0.88f, 0.01795f);
            crowded.Slot(waiting).LetGo = 0.018f;
            Steps(crowded, in rain, 20);
            assert(crowded.Slot(waiting).State == Hang && crowded.Slot(waiting).Radius == 0.018f
                && crowded.RunnerCount == VisorRainSimModel.RunnerCapacity,
                "VR2-BROW: a brow bead at its let-go radius must wait there while 16 runs are going.");

            // A drop landing on the brow piece or within 0.02 under its edge runs to the edge and hangs there as a bead of
            // its own size (not one of the brow's own), and the next drop landing there joins it; a drop landing farther
            // down rests where it lands. Every draw is 0.6: drops of radius about 0.0107 at u 0.6, v 0.6, under the 0.0138
            // these beads let go at, two of them too.
            float landed = VisorRainModel.LandingRadius(0.6f, false);
            var caught = new VisorRainSimModel(new FixedRandom(0.6)) { BrowEdge = at => 0.61f };
            for (int step = 0; step < 59 && caught.LandedTotal < 1; step++)
                caught.Step(in rain);
            VisorRainSimModel.Drop hung = caught.Slot(0);
            for (int step = 0; step < 59 && caught.LandedTotal < 2; step++)
                caught.Step(in rain);
            VisorRainSimModel.Drop joined = caught.Slot(0);
            assert(hung.Alive && hung.State == Hang && hung.X == 0.6f
                && Math.Abs(hung.Radius - (landed + VisorRainModel.HangGrowth * SimDelta)) < 1e-7f
                && Math.Abs(hung.Y - (0.61f - hung.Radius * VisorRainModel.HangSit)) < 1e-6f
                && caught.LandedTotal == 2 && caught.LiveCount == 1 && caught.BrowTotal == 0
                && joined.State == Hang && joined.Radius > VisorRainModel.MergedRadius(landed, landed),
                $"VR2-BROW: a drop landing within 0.02 under the brow's edge must hang there as a bead of its own size and the next one join it (radius {hung.Radius}, then {joined.Radius} in {caught.LiveCount} drops; {caught.BrowTotal} of the brow's own).");

            var below = new VisorRainSimModel(new FixedRandom(0.6)) { BrowEdge = at => 0.64f };
            for (int step = 0; step < 59 && below.LandedTotal < 1; step++)
                below.Step(in rain);
            assert(below.LandedTotal == 1 && below.Slot(0).Alive && below.Slot(0).State == Rest && below.Slot(0).Y == 0.6f,
                "VR2-BROW: a drop landing more than 0.02 under the brow's edge must rest where it lands.");

            // Steady rain along a brow across the glass, the brow's own water only: after a minute 6 to 10 beads hang at
            // once, about every 0.12 to 0.2 frame heights along it, and over the next two minutes one lets go every 1 to
            // 2.5 s. The bounds are modelled (a Monte Carlo of this rule over 30 seeds gave 7.3 to 8.9 beads, 0.14 to 0.17
            // apart, a drip every 1.45 to 1.9 s), not measured in the game.
            foreach (bool stormy in new[] { false, true })
            {
                var row = new VisorRainSimModel(13) { TestLandingScale = 0f, BrowEdge = at => 0.9f };
                VisorRainSimInput weather = SimInput(true, stormy);
                Steps(row, in weather, 3600);
                var wasHanging = new bool[Slots];
                int drips = 0;
                int samples = 0;
                double gaps = 0.0;
                double beads = 0.0;
                for (int step = 1; step <= 7200; step++)
                {
                    for (int i = 0; i < Slots; i++)
                        wasHanging[i] = row.Slot(i).Alive && row.Slot(i).State == Hang;
                    row.Step(in weather);
                    int hanging = 0;
                    float lowest = 1f;
                    float highest = 0f;
                    for (int i = 0; i < Slots; i++)
                    {
                        ref VisorRainSimModel.Drop drop = ref row.Slot(i);
                        if (wasHanging[i] && drop.Alive && drop.State == Running)
                            drips++;
                        if (!drop.Alive || drop.State != Hang)
                            continue;
                        hanging++;
                        lowest = Math.Min(lowest, drop.X);
                        highest = Math.Max(highest, drop.X);
                    }

                    beads += hanging;
                    if (step % 60 == 0 && hanging > 1)
                    {
                        gaps += (highest - lowest) * SimAspect / (hanging - 1);
                        samples++;
                    }
                }

                double gap = samples > 0 ? gaps / samples : 0.0;
                double every = drips > 0 ? 120.0 / drips : double.PositiveInfinity;
                double count = beads / 7200.0;
                assert(samples == 120 && count >= 6.0 && count <= 10.0 && gap >= 0.12 && gap <= 0.2 && every >= 1.0 && every <= 2.5,
                    $"VR2-BROW: stormy={stormy}: in steady rain 6 to 10 brow beads must hang at once, 0.12 to 0.2 frame heights apart, and one let go every 1 to 2.5 s ({count:0.0} beads, gap {gap:0.000} over {samples} samples, a drip every {every:0.00} s).");
            }
        }

        private static void RunSitsOnTheChinEdge(Action<bool, string> assert)
        {
            VisorRainSimInput roof = SimInput(false);
            const float chinV = 0.2f;
            var sim = QuietSim();
            sim.ChinEdge = at => at < 0.6f ? chinV : -1f;
            int over = PlaceRun(sim, 0.3f, 0.3f, 0.02f, 4f);
            int past = PlaceRun(sim, 0.8f, 0.3f, 0.02f, 4f);
            bool above = true;
            int satAt = -1;
            for (int step = 1; step <= 600 && satAt < 0; step++)
            {
                sim.Step(in roof);
                VisorRainSimModel.Drop drop = sim.Slot(over);
                if (drop.State != Running)
                    satAt = step;
                else
                    above &= drop.Y - drop.Radius * VisorRainModel.ChinSit > chinV;
            }

            VisorRainSimModel.Drop sat = sim.Slot(over);
            assert(satAt > 0 && above && sat.Alive && sat.State == Rest && sat.OnEdge && sat.Crit == VisorRainModel.NeverRuns
                && sat.Speed == 0f && Math.Abs(sat.Y - (chinV + sat.Radius * VisorRainModel.ChinSit)) < 1e-6f,
                $"VR2-CHIN-SIT: a run meeting the chin piece must rest on its edge, 0.75 of its radius above it, for good (sat on step {satAt}, y {sat.Y}).");

            bool pastSat = false;
            for (int step = 0; step < 600 && sim.Slot(past).Alive; step++)
            {
                sim.Step(in roof);
                pastSat |= sim.Slot(past).OnEdge;
            }

            assert(!sim.Slot(past).Alive && !pastSat,
                "VR2-CHIN-SIT: a run where the chin piece has no edge (a negative V) must run past it and out of view.");
            Steps(sim, in roof, 60);
            assert(sim.Slot(over).State == Rest && sim.Slot(over).X == sat.X,
                "VR2-CHIN-SIT: a drop sitting on the chin edge must stay (it is under the slide size).");
        }

        private static void ChinEdgeDropSlidesOffItsLowerEnd(Action<bool, string> assert)
        {
            VisorRainSimInput rain = SimInput(true);
            Func<float, float> risingRight = at => at >= 0.2f && at <= 0.8f ? 0.1f + 0.2f * at : -1f;
            Func<float, float> risingLeft = at => at >= 0.2f && at <= 0.8f ? 0.3f - 0.2f * at : -1f;
            foreach (bool lowerLeft in new[] { true, false })
            {
                Func<float, float> chin = lowerLeft ? risingRight : risingLeft;
                var sim = QuietSim();
                sim.ChinEdge = chin;
                int slot = sim.PlaceDrop(Rest, 0.5f, chin(0.5f) + 0.03f * VisorRainModel.ChinSit, 0.03f);
                sim.Slot(slot).OnEdge = true;
                float toward = lowerLeft ? -1f : 1f;
                float x = 0.5f;
                bool slides = true;
                int goneAt = -1;
                for (int step = 1; step <= 400 && goneAt < 0; step++)
                {
                    sim.Step(in rain);
                    VisorRainSimModel.Drop drop = sim.Slot(slot);
                    if (!drop.Alive)
                    {
                        goneAt = step;
                        break;
                    }

                    float expectedX = x + toward * VisorRainModel.EdgeSlideSpeed * SimDelta / SimAspect;
                    slides &= Math.Abs(drop.X - expectedX) < 1e-6f
                        && Math.Abs(drop.Y - (chin(drop.X) + drop.Radius * VisorRainModel.ChinSit)) < 1e-6f;
                    x = drop.X;
                }

                float seconds = ((0.5f - 0.2f) * SimAspect - VisorRainModel.EdgeProbe) / VisorRainModel.EdgeSlideSpeed;
                assert(slides && goneAt > 0 && Math.Abs(goneAt * SimDelta - seconds) <= 3f * SimDelta,
                    $"VR2-CHIN-SLIDE: a drop over 0.024 on the chin edge must slide 0.12 per second toward its lower side ({(lowerLeft ? "left" : "right")}), sitting on the edge as it goes, and fall off the end ({goneAt * SimDelta:0.00} s, expected {seconds:0.00} s).");
            }

            var small = QuietSim();
            small.ChinEdge = risingRight;
            int still = small.PlaceDrop(Rest, 0.5f, risingRight(0.5f) + 0.02f * VisorRainModel.ChinSit, 0.02f);
            small.Slot(still).OnEdge = true;
            Steps(small, in rain, 60);
            assert(small.Slot(still).Alive && small.Slot(still).X == 0.5f,
                "VR2-CHIN-SLIDE: a drop of 0.024 or less on the chin edge must stay put.");
        }

        private static void ChinEdgePoolsSpreadAndDrain(Action<bool, string> assert)
        {
            VisorRainSimInput rain = SimInput(true);

            // Every draw is 0.6: drops of radius about 0.0107 landing at u 0.6, v 0.6. Within 0.1 above the chin's edge one
            // runs down and pools on the edge, losing no water while drops land, and the next joins that pool; farther up,
            // or on the chin piece itself, one rests where it lands.
            float landed = VisorRainModel.LandingRadius(0.6f, false);
            var caught = new VisorRainSimModel(new FixedRandom(0.6)) { ChinEdge = at => 0.58f };
            for (int step = 0; step < 59 && caught.LandedTotal < 1; step++)
                caught.Step(in rain);
            VisorRainSimModel.Drop pool = caught.Slot(0);
            for (int step = 0; step < 59 && caught.LandedTotal < 2; step++)
                caught.Step(in rain);
            VisorRainSimModel.Drop fed = caught.Slot(0);
            assert(pool.Alive && pool.State == Rest && pool.OnEdge && pool.Crit == VisorRainModel.NeverRuns && pool.X == 0.6f
                && pool.Radius == landed
                && Math.Abs(pool.Y - (0.58f + landed * VisorRainModel.ChinSit)) < 1e-6f
                && caught.LandedTotal == 2 && caught.LiveCount == 1 && fed.OnEdge && fed.Radius > pool.Radius,
                $"VR2-CHIN-POOL: a drop landing within 0.1 above the chin's edge must pool on the edge, 0.75 of its radius above it, with no evaporation while drops land, and the next one join that pool (radius {pool.Radius}, expected {landed}, y {pool.Y}, then {fed.Radius} in {caught.LiveCount} drops).");

            foreach (float chin in new[] { 0.48f, 0.62f })
            {
                var away = new VisorRainSimModel(new FixedRandom(0.6)) { ChinEdge = at => chin };
                for (int step = 0; step < 59 && away.LandedTotal < 1; step++)
                    away.Step(in rain);
                assert(away.LandedTotal == 1 && away.Slot(0).Alive && !away.Slot(0).OnEdge && away.Slot(0).Y == 0.6f,
                    $"VR2-CHIN-POOL: a drop landing more than 0.1 above the chin's edge, or on the chin piece, must rest where it lands (edge {chin}).");
            }

            // A pool points along the edge toward its lower side, spreads back along it to 6 radii over 3 s, keeps its size
            // while drops land for 20 s, then drains 0.003 a second until it is gone.
            Func<float, float> risingRight = at => 0.1f + 0.2f * at;
            var sim = QuietSim();
            sim.ChinEdge = risingRight;
            int slot = sim.PlaceDrop(Rest, 0.5f, risingRight(0.5f) + 0.015f * VisorRainModel.ChinSit, 0.015f);
            sim.Slot(slot).OnEdge = true;
            var drops = new VisorRainGpuDrop[Slots];
            float probe = VisorRainModel.EdgeProbe / SimAspect;
            float along = MathF.Atan2(-(risingRight(0.5f + probe) - risingRight(0.5f - probe)), -2f * VisorRainModel.EdgeProbe);
            bool spreads = true;
            for (int step = 1; step <= 290; step++)
            {
                sim.Step(in rain);
                sim.WriteDrops(drops);
                spreads &= sim.Slot(slot).X == 0.5f && Math.Abs(drops[0].Angle - along) < 1e-4f
                    && Math.Abs(drops[0].Stretch - VisorRainModel.PoolStretch(step * SimDelta)) < 1e-4f;
            }

            for (int step = 291; step <= 1190; step++)
                sim.Step(in rain);
            bool held = sim.Slot(slot).Alive && sim.Slot(slot).Radius == 0.015f;
            sim.WriteDrops(drops);
            held &= drops[0].Stretch == VisorRainModel.ChinSpreadStretch;
            int goneAt = -1;
            for (int step = 1191; step <= 1800 && goneAt < 0; step++)
            {
                sim.Step(in rain);
                if (!sim.Slot(slot).Alive)
                    goneAt = step;
            }

            float expectedGone = (VisorRainModel.ChinDrainAfter
                + (0.015f - VisorRainModel.DropGoneRadius) / VisorRainModel.ChinDrainRate) / SimDelta;
            assert(spreads && held && goneAt > 0 && Math.Abs(goneAt - expectedGone) <= 3f,
                $"VR2-CHIN-POOL: a pool must point along the chin edge toward its lower side, spread back along it to 6 radii over 3 s, keep its size while drops land for 20 s, then drain 0.003 a second until it is gone (spreads {spreads}, held {held}, gone on step {goneAt}, expected {expectedGone:0.0}).");
        }

        private static void EdgeTablesGiveTheHelmetEdges(Action<bool, string> assert)
        {
            int samples = VisorGlassEdgeModel.Samples;
            assert(samples == 64 && TableLength(VisorGlassEdgeModel.BrowSample) == 64 && TableLength(VisorGlassEdgeModel.ChinSample) == 64,
                "VR2-EDGE-TABLE: the brow and the chin tables must hold 64 heights each.");

            int first = -1;
            int last = -1;
            float peak = 0f;
            for (int i = 0; i < samples; i++)
            {
                float depth = VisorGlassEdgeModel.BrowSample(i);
                if (depth > 0f)
                {
                    if (first < 0)
                        first = i;
                    last = i;
                }

                peak = Math.Max(peak, depth);
            }

            int peakFrom = -1;
            int peakTo = -1;
            for (int i = 0; i < samples; i++)
            {
                if (VisorGlassEdgeModel.BrowSample(i) != peak)
                    continue;
                if (peakFrom < 0)
                    peakFrom = i;
                peakTo = i;
            }

            assert(first == 5 && last == 58 && peak == 0.0815f && peakFrom == 31 && peakTo == 36,
                $"VR2-EDGE-TABLE: the brow must run from sample 5 to sample 58 and peak at 0.0815 over samples 31 to 36 (got {first} to {last}, {peak} over {peakFrom} to {peakTo}).");

            // On the stock frame helmet u is the tables' u: sample i sits at u = (i + 0.5) / 64.
            float stock = VisorGlassEdgeModel.StockAspect;
            float browPeak = VisorGlassEdgeModel.BrowEdgeV(31.5f / 64f, stock);
            float chinPeak = VisorGlassEdgeModel.ChinEdgeV(30.5f / 64f, stock);
            assert(Math.Abs(browPeak - (1f - 0.0815f)) < 1e-5f && Math.Abs(chinPeak - 0.0908f) < 1e-5f,
                $"VR2-EDGE-TABLE: at the peak's column the brow edge must sit at v 1 - 0.0815 (top down) and the chin edge at v 0.0908 (bottom up) (got {browPeak}, {chinPeak}).");
            assert(VisorGlassEdgeModel.BrowEdgeV(2.5f / 64f, stock) < 0f && VisorGlassEdgeModel.BrowEdgeV(61.5f / 64f, stock) < 0f
                && VisorGlassEdgeModel.ChinEdgeV(8.5f / 64f, stock) < 0f && VisorGlassEdgeModel.ChinEdgeV(55.5f / 64f, stock) < 0f
                && VisorGlassEdgeModel.BrowEdgeV(-0.01f, stock) < 0f && VisorGlassEdgeModel.ChinEdgeV(float.NaN, stock) < 0f,
                "VR2-EDGE-TABLE: where a table reads 0, outside the frame or at NaN the edge must be negative (no piece).");

            // Half way between two samples the edge is linear: chin 20 to 21 (0.0278, 0.0372) gives 0.0325 at u = 21 / 64;
            // brow 47 to 48 (0.0472, 0.0323) gives 0.03975 at u = 48 / 64, v 0.96025.
            float chinBetween = VisorGlassEdgeModel.ChinEdgeV(21f / 64f, stock);
            float browBetween = VisorGlassEdgeModel.BrowEdgeV(48f / 64f, stock);
            assert(Math.Abs(chinBetween - 0.0325f) < 1e-5f && Math.Abs(browBetween - 0.96025f) < 1e-5f,
                $"VR2-EDGE-TABLE: between two samples the edges must be linear (chin {chinBetween}, expected 0.0325; brow {browBetween}, expected 0.96025).");

            // Under half a pixel at 520 high (0.001) is no piece: a quarter of the way from brow 4 (0) to 5 (0.0028) the table
            // reads 0.0007, three quarters of the way from chin 16 (0) to 17 (0.0021) it reads 0.001575.
            float faint = 4.75f / 64f;
            assert(VisorGlassEdgeModel.BrowAt(faint * stock, stock) > 0f && VisorGlassEdgeModel.BrowEdgeV(faint, stock) == -1f
                && Math.Abs(VisorGlassEdgeModel.ChinEdgeV(17.25f / 64f, stock) - 0.001575f) < 1e-5f,
                "VR2-EDGE-TABLE: a table height under 0.001 must be no piece (-1), one at or over it an edge.");

            // The converters the stage wires in are the pieces' tables read at the frame x of the helmet u (x = u x aspect): the
            // chin edge is ChinAt, the brow edge 1 - BrowAt, each -1 where there is no piece or it is under PieceFloor.
            const int sweepSteps = 128;
            foreach (float sweepAspect in new[] { stock, 21f / 9f, 4f / 3f })
            {
                int chinPieces = 0;
                int browPieces = 0;
                int chinNone = 0;
                int browNone = 0;
                string mismatch = null;
                for (int k = 0; k <= sweepSteps; k++)
                {
                    float sweepU = (float)k / sweepSteps;
                    float chinHeight = VisorGlassEdgeModel.ChinAt(sweepU * sweepAspect, sweepAspect);
                    float browDepth = VisorGlassEdgeModel.BrowAt(sweepU * sweepAspect, sweepAspect);
                    float chinWant = chinHeight >= VisorGlassEdgeModel.PieceFloor ? chinHeight : -1f;
                    float browWant = browDepth >= VisorGlassEdgeModel.PieceFloor ? 1f - browDepth : -1f;
                    float chinGot = VisorGlassEdgeModel.ChinEdgeV(sweepU, sweepAspect);
                    float browGot = VisorGlassEdgeModel.BrowEdgeV(sweepU, sweepAspect);
                    if (chinGot != chinWant || browGot != browWant)
                        mismatch ??= $"u {sweepU}: chin {chinGot} (ChinAt {chinHeight}), brow {browGot} (1 - BrowAt {browDepth})";
                    if (chinWant < 0f) chinNone++; else chinPieces++;
                    if (browWant < 0f) browNone++; else browPieces++;
                }

                assert(mismatch == null,
                    $"VR2-EDGE-TABLE: at aspect {sweepAspect} ChinEdgeV(u) must be ChinAt(u x aspect) and BrowEdgeV(u) 1 - BrowAt(u x aspect) where there is a piece, -1 under PieceFloor or outside the table ({mismatch}).");
                // A frame narrower than the stock one lies inside the tables, so its brow has no gap; every other sweep meets both.
                assert(chinPieces > 0 && browPieces > 0 && chinNone > 0 && (browNone > 0 || sweepAspect < stock),
                    $"VR2-EDGE-TABLE: the sweep at aspect {sweepAspect} must meet a piece and no piece on the chin edge, a piece on the brow edge, and a gap in the brow unless the frame is narrower than the stock one (chin {chinPieces} / {chinNone}, brow {browPieces} / {browNone}).");
            }

            // An aspect that is not above 0, NaN or infinite reads as the stock one in both converters.
            bool badAspectIsStock = true;
            string badAspectAt = null;
            foreach (float badAspect in new[] { 0f, float.NaN, float.PositiveInfinity })
            {
                for (int k = 0; k <= sweepSteps; k++)
                {
                    float sweepU = (float)k / sweepSteps;
                    if (VisorGlassEdgeModel.ChinEdgeV(sweepU, badAspect) != VisorGlassEdgeModel.ChinEdgeV(sweepU, stock)
                        || VisorGlassEdgeModel.BrowEdgeV(sweepU, badAspect) != VisorGlassEdgeModel.BrowEdgeV(sweepU, stock))
                    {
                        badAspectIsStock = false;
                        badAspectAt ??= $"aspect {badAspect} at u {sweepU}";
                    }
                }
            }

            assert(badAspectIsStock,
                $"VR2-EDGE-TABLE: an aspect of 0, NaN or +Infinity must give exactly the stock frame's chin and brow edges ({badAspectAt}).");

            // A 21:9 frame (aspect 7 / 3) holds the stock frame (1.653846 frame heights) in its middle: x = u x 7 / 3, stock
            // u = 0.5 + (x - 7 / 6) / 1.653846, so helmet u 0.145604 to 0.854396 spans it.
            //   u 0.1: stock u -0.064341, outside: no brow, no chin (on the stock frame u 0.1 has a brow, 0.00613 at sample 5.9).
            //   u 0.3: x 0.7, stock u 0.217829, sample 13.441085: brow 0.0324 + 0.0037 x 0.441085 = 0.034032 (v 0.965968);
            //          chin 0, none (on the stock frame u 0.3 has chin 0.01559).
            //   u 0.6: x 1.4, stock u 0.641085, sample 40.529457: chin 0.0510 - 0.0074 x 0.529457 = 0.047082 (stock frame 0.06445).
            //   u 0.5: the middle of every frame, sample 31.5: brow 0.0815 (v 0.9185), chin (0.0908 + 0.0898) / 2 = 0.0903.
            float wide = 21f / 9f;
            assert(VisorGlassEdgeModel.BrowEdgeV(0.1f, wide) < 0f && VisorGlassEdgeModel.ChinEdgeV(0.1f, wide) < 0f
                && VisorGlassEdgeModel.BrowEdgeV(0.1f, stock) > 0f
                && Math.Abs(VisorGlassEdgeModel.BrowEdgeV(0.3f, wide) - 0.965968f) < 1e-5f && VisorGlassEdgeModel.ChinEdgeV(0.3f, wide) < 0f
                && VisorGlassEdgeModel.ChinEdgeV(0.3f, stock) > 0f
                && Math.Abs(VisorGlassEdgeModel.ChinEdgeV(0.6f, wide) - 0.047082f) < 1e-5f
                && Math.Abs(VisorGlassEdgeModel.BrowEdgeV(0.5f, wide) - 0.9185f) < 1e-5f && Math.Abs(VisorGlassEdgeModel.ChinEdgeV(0.5f, wide) - 0.0903f) < 1e-5f,
                $"VR2-EDGE-TABLE: on a 21:9 frame the stock frame's edges must sit in the middle, as ChinAt places them (u 0.3: brow {VisorGlassEdgeModel.BrowEdgeV(0.3f, wide)}, expected 0.965968; u 0.6: chin {VisorGlassEdgeModel.ChinEdgeV(0.6f, wide)}, expected 0.047082).");

            // The real tables on the simulation, on the 21:9 frame: the brow tries beads at u 0.12 to 0.88, but the brow only
            // spans u 0.1994 to 0.8006 there (depth 0.001 at stock u 0.0759 and 0.9241).
            Func<float, float> brow = at => VisorGlassEdgeModel.BrowEdgeV(at, wide);
            Func<float, float> chin = at => VisorGlassEdgeModel.ChinEdgeV(at, wide);
            VisorRainSimInput storm = SimInput(true, true);
            storm.Aspect = wide;
            var drips = new VisorRainSimModel(17) { TestLandingScale = 0f, BrowEdge = brow, ChinEdge = chin };
            bool underBrow = true;
            float lowest = 1f;
            float highest = 0f;
            for (int step = 0; step < 6000; step++)
            {
                drips.Step(in storm);
                for (int i = 0; i < Slots; i++)
                {
                    ref VisorRainSimModel.Drop bead = ref drips.Slot(i);
                    if (!bead.Alive || bead.State != Hang)
                        continue;
                    underBrow &= brow(bead.X) > 0f;
                    lowest = Math.Min(lowest, bead.X);
                    highest = Math.Max(highest, bead.X);
                }
            }

            assert(underBrow && drips.BrowTotal >= 40 && lowest < 0.3f && highest > 0.7f,
                $"VR2-EDGE-TABLE: in a storm on a 21:9 frame brow beads must form only where the brow table has a brow, across all of it ({drips.BrowTotal} beads at u {lowest} to {highest}).");

            // A bead tried at u 0.1352 (draw 0.02): no brow there on the 21:9 frame, a brow on the stock one.
            foreach (bool onWide in new[] { true, false })
            {
                float aspect = onWide ? wide : SimAspect;
                VisorRainSimInput input = storm;
                input.Aspect = aspect;
                var fixedDrips = new VisorRainSimModel(new FixedRandom(0.02))
                {
                    TestLandingScale = 0f,
                    BrowEdge = at => VisorGlassEdgeModel.BrowEdgeV(at, aspect),
                };
                Steps(fixedDrips, in input, 600);
                assert(onWide ? fixedDrips.BrowTotal == 0 : fixedDrips.BrowTotal > 0,
                    $"VR2-EDGE-TABLE: a bead tried at u 0.1352 must form {(onWide ? "no bead on a 21:9 frame (no brow there)" : "a bead on the stock frame (a brow there)")} (got {fixedDrips.BrowTotal}).");
            }

            // A run meeting the real chin sits on it, 0.75 of its radius above the edge.
            VisorRainSimInput roof = SimInput(false);
            roof.Aspect = wide;
            var sim = QuietSim();
            sim.ChinEdge = chin;
            int run = PlaceRun(sim, 0.5f, 0.2f, 0.02f, 4f);
            int satAt = -1;
            for (int step = 1; step <= 600 && satAt < 0; step++)
            {
                sim.Step(in roof);
                if (sim.Slot(run).State != Running)
                    satAt = step;
            }

            VisorRainSimModel.Drop sat = sim.Slot(run);
            float edge = VisorGlassEdgeModel.ChinEdgeV(sat.X, wide);
            assert(satAt > 0 && sat.Alive && sat.State == Rest && sat.OnEdge && edge > 0f
                && Math.Abs(sat.Y - (edge + sat.Radius * VisorRainModel.ChinSit)) < 1e-6f,
                $"VR2-EDGE-TABLE: a run reaching the chin table's edge must sit at ChinEdgeV + 0.75 r (sat on step {satAt} at u {sat.X}, y {sat.Y}, edge {edge}).");
        }

        // Entries a table holds: its reads by index until one is past its end.
        private static int TableLength(Func<int, float> sample)
        {
            int count = 0;
            try
            {
                while (count < 1000)
                {
                    sample(count);
                    count++;
                }
            }
            catch (IndexOutOfRangeException)
            {
            }

            return count;
        }

        private static void WindTurnsTheRuns(Action<bool, string> assert)
        {
            assert(VisorRainModel.Light.WindTilt == 0.04f && VisorRainModel.Light.WindGust == 0.03f
                && VisorRainModel.Storm.WindTilt == 0.30f && VisorRainModel.Storm.WindGust == 0.12f,
                "VR2-WIND: light rain leans 0.04 rad and gusts 0.03, a storm leans 0.30 and gusts 0.12.");
            foreach (bool stormy in new[] { false, true })
            {
                VisorRainWeather weather = VisorRainModel.Weather(stormy);
                float low = float.MaxValue;
                float high = float.MinValue;
                for (int i = 0; i <= 12000; i++)
                {
                    float angle = VisorRainModel.WindAngle(i * 0.05, stormy);
                    low = Math.Min(low, angle);
                    high = Math.Max(high, angle);
                }

                assert(VisorRainModel.WindAngle(0.0, stormy) == weather.WindTilt && low >= weather.WindTilt - weather.WindGust - 1e-6f
                    && high <= weather.WindTilt + weather.WindGust + 1e-6f && high - low > weather.WindGust,
                    $"VR2-WIND: stormy={stormy}: the wind must swing within its gust around its lean (range {low:0.000}..{high:0.000}).");
            }

            var sim = QuietSim();
            VisorRainSimInput storm = SimInput(true, true);
            double time = 0.0;
            bool follows = true;
            for (int step = 0; step < 120; step++)
            {
                sim.Step(in storm);
                time += SimDelta;
                follows &= sim.Wind == VisorRainModel.WindAngle(time, true);
            }

            float kept = sim.Wind;
            VisorRainSimInput stormRoof = SimInput(false, true);
            Steps(sim, in stormRoof, 120);
            assert(follows && sim.Wind == kept,
                "VR2-WIND: while drops land the wind must follow its clock; under a roof it keeps its last angle.");

            foreach (float tilt in new[] { 0f, 0.3f })
            {
                var runs = QuietSim();
                VisorRainSimInput input = SimInput(true, true);
                input.GravityX = MathF.Sin(tilt);
                input.GravityY = -MathF.Cos(tilt);
                int slot = PlaceRun(runs, 0.5f, 0.9f, 0.02f, 42f);
                bool along = true;
                for (int step = 0; step < 30; step++)
                {
                    VisorRainSimModel.Drop before = runs.Slot(slot);
                    runs.Step(in input);
                    VisorRainSimModel.Drop after = runs.Slot(slot);
                    float cos = MathF.Cos(runs.Wind);
                    float sin = MathF.Sin(runs.Wind);
                    float runX = input.GravityX * cos - input.GravityY * sin;
                    float runY = input.GravityX * sin + input.GravityY * cos;
                    float stray = VisorRainModel.Stray(before.Seed, before.Gone);
                    float wantX = runX - runY * stray;
                    float wantY = runY + runX * stray;
                    float want = MathF.Sqrt(wantX * wantX + wantY * wantY);
                    float movedX = (after.X - before.X) * SimAspect;
                    float movedY = after.Y - before.Y;
                    float moved = MathF.Sqrt(movedX * movedX + movedY * movedY);
                    along &= after.State == Running && moved > 0f
                        && Math.Abs(movedX / moved - wantX / want) < 1e-3f && Math.Abs(movedY / moved - wantY / want) < 1e-3f
                        && Math.Abs(after.DirX - wantX / want) < 1e-4f && Math.Abs(after.DirY - wantY / want) < 1e-4f;
                }

                assert(along, $"VR2-WIND: a run must go along gravity (head tilt {tilt} rad) turned by the wind, plus its stray across.");
            }
        }

        private static void StormLandingsStreakAlongTheWind(Action<bool, string> assert)
        {
            assert(VisorRainModel.Storm.Streak == 1f && VisorRainModel.Light.Streak == 0f
                && VisorRainModel.LandingRadius(0f, true) > VisorRainModel.StreakMinRadius,
                "VR2-STREAK: every storm landing is larger than 0.009 and streaks; light rain never streaks.");
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            const float draw = 0.5f;
            foreach (bool onto in new[] { false, true })
            {
                var sim = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 60f };
                if (onto)
                    sim.PlaceDrop(Rest, draw, draw, 0.02f);
                VisorRainSimInput storm = SimInput(true, true);
                sim.Step(in storm);
                int count = sim.WriteTrailStamps(stamps);
                float radius = VisorRainModel.LandingRadius(draw, true);
                float length = (VisorRainModel.StreakMinLength + (VisorRainModel.StreakMaxLength - VisorRainModel.StreakMinLength) * draw)
                    * VisorRainModel.Storm.Streak;
                float runX = MathF.Sin(sim.Wind);
                float runY = -MathF.Cos(sim.Wind);
                VisorRainGpuTrail streak = stamps[0];
                assert(count == 1 && sim.LandedTotal == 1 && sim.LiveCount == 1 && streak.X1 == draw && streak.Y1 == draw
                    && Math.Abs(streak.X0 - (draw - runX * length / SimAspect)) < 1e-6f && Math.Abs(streak.Y0 - (draw - runY * length)) < 1e-6f
                    && streak.Radius == VisorRainModel.TrailShare * radius && streak.Height == VisorRainModel.StreakHeight && sim.TrailLevel == 1f,
                    $"VR2-STREAK: a storm landing{(onto ? " that merges" : "")} must leave one 0.02..0.06 streak along the wind ending where it lands, 0.55 of its radius wide at height 0.16 ({count} stamps).");
            }

            var light = new VisorRainSimModel(new FixedRandom(draw)) { TestLandingScale = 100f };
            VisorRainSimInput rain = SimInput(true);
            light.Step(in rain);
            assert(light.LandedTotal == 1 && light.WriteTrailStamps(stamps) == 0,
                "VR2-STREAK: a light-rain landing must leave no streak.");
        }

        private static void TrailKeepsEveryRunStamp(Action<bool, string> assert)
        {
            assert(VisorRainSimModel.TrailCapacity == VisorRainSimModel.RunnerCapacity + (int)VisorRainModel.MaxLandingCarry,
                "VR2-TRAIL-24: the trail buffer holds one stamp per run plus one streak per landing a step can make (16 + 8).");
            var sim = new VisorRainSimModel(5) { TestLandingScale = 1000f };
            for (int i = 0; i < VisorRainSimModel.RunnerCapacity; i++)
                PlaceRun(sim, (i + 0.5f) / VisorRainSimModel.RunnerCapacity, 0.95f, 0.02f, i);
            VisorRainSimInput storm = SimInput(true, true);
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            int streaks = (int)VisorRainModel.MaxLandingCarry;
            for (int round = 0; round < 2; round++)
            {
                sim.Step(in storm);
                int count = sim.WriteTrailStamps(stamps);
                bool streaksFirst = count == VisorRainSimModel.TrailCapacity;
                for (int k = 0; streaksFirst && k < streaks; k++)
                    streaksFirst &= stamps[k].Height == VisorRainModel.StreakHeight;
                bool everyRun = streaksFirst;
                for (int i = 0; everyRun && i < VisorRainSimModel.RunnerCapacity; i++)
                {
                    VisorRainSimModel.Drop run = sim.Slot(i);
                    VisorRainGpuTrail stamp = stamps[streaks + i];
                    everyRun &= run.State == Running && stamp.Height == VisorRainModel.TrailStampHeight
                        && stamp.X0 == run.PrevX && stamp.Y0 == run.PrevY;
                }

                assert(streaksFirst && everyRun,
                    $"VR2-TRAIL-24: a storm step with 16 runs and 8 landings must write 24 stamps, the 8 streaks then every run's own by slot (round {round}, {count} stamps).");
            }

            var lone = QuietSim();
            int last = PlaceRun(lone, 0.5f, -0.045f, 0.03f);
            VisorRainSimInput roof = SimInput(false);
            int guard = 0;
            while (lone.Slot(last).Alive && guard++ < 60)
                lone.Step(in roof);
            bool full = !lone.Slot(last).Alive && lone.TrailLevel == 1f;
            Steps(lone, in roof, 72);
            float expected = MathF.Exp(-1f);
            assert(full && Math.Abs(lone.TrailLevel - expected) <= expected * 0.02f,
                $"VR2-TRAIL-24: the trail level must be 1 on the step of a stamp and e^-1 1.2 s later (got {lone.TrailLevel}).");

            foreach (float dt in new[] { 1f / 60f, 1f / 144f, 0.033f })
            foreach (int n in new[] { 10, 90 })
            {
                float composed = 1f;
                for (int i = 0; i < n; i++)
                    composed *= VisorRainSimModel.TrailKeep(dt);
                assert(Math.Abs(composed - VisorRainSimModel.TrailKeep(n * dt)) < 1e-4f,
                    $"VR2-TRAIL-24: {n} steps of {dt} s of TrailKeep must equal one TrailKeep of the sum (the GPU decay is frame-rate independent).");
            }

            assert(VisorRainSimModel.TrailKeep(0f) == 1f && VisorRainSimModel.TrailKeep(-1f) == 1f
                && VisorRainSimModel.TrailKeep(float.NaN) == 1f,
                "VR2-TRAIL-24: a zero, negative or invalid step must not decay the trail.");
            assert(Math.Abs(VisorRainModel.TrailVisibleFloor - 0.10f / 0.42f) < 1e-6f && VisorRainModel.TrailDecaySeconds == 1.2f,
                "VR2-TRAIL-24: the trail decays over 1.2 s and counts as gone under 0.10 / 0.42 of a stamp (the levels' in-black over a run stamp's height).");
        }

        private static void GlassWetsToItsTarget(Action<bool, string> assert)
        {
            float floor = VisorRainModel.LookWeightFloor;
            assert(Math.Abs(VisorRainModel.WetTarget(floor, false) - 0.52f) < 1e-6f && Math.Abs(VisorRainModel.WetTarget(1f, false) - 0.65f) < 1e-6f
                && Math.Abs(VisorRainModel.WetTarget(floor, true) - 0.80f) < 1e-6f && Math.Abs(VisorRainModel.WetTarget(1f, true) - 1f) < 1e-6f,
                "VR2-WET-TARGET: the glass wets to 0.52 looking level and 0.65 looking up in light rain, 0.80 and 1.00 in a storm.");
            foreach (bool stormy in new[] { false, true })
            foreach (float lookUpDot in new[] { LookLevel, 1f })
            {
                var sim = QuietSim();
                VisorRainSimInput rain = SimInput(true, stormy, lookUpDot);
                Steps(sim, in rain, 1500);
                float expected = VisorRainModel.WetTarget(lookUpDot > 0.5f ? 1f : floor, stormy);
                assert(Math.Abs(sim.Wetness - expected) < 1e-5f && sim.Dryness == 0f && sim.BeadLayerOn && sim.GlassWetness == sim.Wetness,
                    $"VR2-WET-TARGET: stormy={stormy}, look {lookUpDot}: wetness must settle at its target {expected} (got {sim.Wetness}).");
            }

            foreach (bool stormy in new[] { false, true })
            {
                var sim = QuietSim();
                VisorRainSimInput level = SimInput(true, stormy, LookLevel);
                float rise = VisorRainModel.Weather(stormy).WetRise;
                float target = VisorRainModel.WetTarget(floor, stormy);
                float afterOne = 0f;
                float previous = 0f;
                bool climbs = true;
                int reachedAt = -1;
                for (int step = 1; step <= 600; step++)
                {
                    sim.Step(in level);
                    if (step == 60)
                        afterOne = sim.Wetness;
                    climbs &= sim.Wetness >= previous && sim.Wetness <= target + 1e-5f;
                    previous = sim.Wetness;
                    if (reachedAt < 0 && sim.Wetness >= target - 1e-5f)
                        reachedAt = step;
                }

                float seconds = target / rise;
                assert(Math.Abs(afterOne - rise) < 1e-4f && climbs && Math.Abs(reachedAt * SimDelta - seconds) <= 2f * SimDelta,
                    $"VR2-WET-RISE: stormy={stormy}: from dry the glass must wet {rise} per second and reach {target} looking level in {seconds:0.0} s (1 s: {afterOne}, reached at {reachedAt * SimDelta:0.00} s).");
            }

            var falling = QuietSim();
            VisorRainSimInput up = SimInput(true);
            Steps(falling, in up, 600);
            float high = falling.Wetness;
            VisorRainSimInput levelLight = SimInput(true, false, LookLevel);
            Steps(falling, in levelLight, 60);
            float afterFall = falling.Wetness;
            float lowest = afterFall;
            for (int step = 0; step < 600; step++)
            {
                falling.Step(in levelLight);
                lowest = Math.Min(lowest, falling.Wetness);
            }

            float levelTarget = VisorRainModel.WetTarget(floor, false);
            assert(Math.Abs(high - 0.65f) < 1e-5f && Math.Abs(afterFall - (high - VisorRainModel.WetFallPerSecond)) < 1e-4f
                && Math.Abs(falling.Wetness - levelTarget) < 1e-5f && lowest >= levelTarget - 1e-5f,
                $"VR2-WET-FALL: looking level after looking up, wetness above its target must fall 0.02 per second to 0.52 and no further ({high} -> {afterFall} -> {falling.Wetness}).");
        }

        private static void GlassDriesInEightSeconds(Action<bool, string> assert)
        {
            VisorRainSimInput rainUp = SimInput(true);
            VisorRainSimInput roof = SimInput(false);
            var dry = QuietSim();
            Steps(dry, in roof, 120);
            assert(dry.Wetness == 0f && dry.Dryness == 0f && !dry.BeadLayerOn && !dry.IsActive,
                "VR2-DRY-8: glass that was never wet must hold its dryness at 0.");

            var sim = QuietSim();
            for (int phase = 0; phase < 2; phase++)
            {
                string id = phase == 0 ? "VR2-DRY-8" : "VR2-REDRY";
                Steps(sim, in rainUp, phase == 0 ? 360 : 180);
                float wet = sim.Wetness;
                float expectedWet = VisorRainModel.Light.WetRise * (phase == 0 ? 6f : 3f);
                bool wetFromZero = Math.Abs(wet - expectedWet) < 1e-3f && sim.Dryness == 0f;
                int big = sim.PlaceDrop(Rest, 0.5f, 0.5f, VisorRainModel.MergedRadiusCap); // evaporation alone leaves it past 8 s
                float atFour = -1f;
                bool aliveLate = false;
                bool kept = true;
                int clearedAt = -1;
                for (int step = 1; step <= 600 && clearedAt < 0; step++)
                {
                    sim.Step(in roof);
                    if (step == 240)
                        atFour = sim.Dryness;
                    if (step == 470)
                        aliveLate = sim.Slot(big).Alive;
                    if (sim.Wetness == 0f)
                        clearedAt = step;
                    else
                        kept &= sim.Wetness == wet && sim.BeadLayerOn
                            && Math.Abs(sim.GlassWetness - wet * (1f - step * SimDelta / 8f)) < 1e-3f;
                }

                assert(wetFromZero && Math.Abs(atFour - 0.5f) < 1e-3f && kept,
                    $"{id}: the glass must wet from 0 ({wet}), and once drops stop landing dry 1/8 per second (4 s: {atFour}) with its wetness kept and the bead layer reading wetness x (1 - seconds / 8).");
                assert(clearedAt >= 479 && clearedAt <= 481 && sim.Dryness == 0f && !sim.BeadLayerOn && aliveLate
                    && !sim.Slot(big).Alive && sim.RestingCount == 0,
                    $"{id}: 8 s after drops stop landing the glass must be dry, wetness and dryness 0, and every drop that does not run gone (dry on step {clearedAt}).");
            }
        }

        private static void ResetsClearTheGlass(Action<bool, string> assert)
        {
            var drops = new VisorRainGpuDrop[Slots];
            var dropsB = new VisorRainGpuDrop[Slots];
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            VisorRainSimInput stormUp = SimInput(true, true);
            VisorRainSimInput lightUp = SimInput(true);
            VisorRainSimInput sprintStorm = SimInput(true, true, 1f, true, 1f);

            // Everything at once: storm drops, runs, brow beads, a shed, drying, a fog bead.
            VisorRainSimModel WetGlass(int seed)
            {
                var wet = new VisorRainSimModel(seed) { BrowEdge = TestBrow, ChinEdge = TestChin, CondensationWeight = (u, v) => 1f };
                Steps(wet, in stormUp, 360);
                Steps(wet, in sprintStorm, 30);
                VisorRainSimInput roof = SimInput(false, true, 1f, true, 1f);
                Steps(wet, in roof, 60);
                VisorRainSimInput fog = BeadInput(2.5f, false, true, 1f, true, 1f);
                Steps(wet, in fog, 40);
                return wet;
            }

            var round = WetGlass(3);
            bool wasWet = round.LiveCount > 0 && round.Wetness > 0f && round.Dryness > 0f && round.Wind != 0f
                && round.LandedTotal > 0 && round.CondensedTotal > 0 && round.BrowTotal > 0 && round.HasCondensation;
            round.Reset();
            assert(wasWet && IsClear(round, drops, stamps),
                "VR2-RESET-ROUND: Reset (round start or end, disconnect) must leave no drop, trail, wetness, dryness, wind, total or condensation, and the stage inactive.");

            var fresh = new VisorRainSimModel(99);
            bool startsOver = true;
            for (int step = 0; step < 30; step++)
            {
                round.Step(in stormUp);
                fresh.Step(in stormUp);
                startsOver &= round.Wind == fresh.Wind && round.Wetness == fresh.Wetness
                    && round.LandedTotal + round.RefusedLandings == fresh.LandedTotal + fresh.RefusedLandings;
            }

            round.Reset();
            int small = round.PlaceDrop(Rest, 0.3f, 0.5f, 0.008f);
            round.Step(in sprintStorm);
            bool sheds = round.Slot(small).Doom > 0f;
            round.Reset();
            // The brow tries again until a try finds no bead caught from the rain near it: two seconds give it several tries.
            int browEarly = -1;
            for (int step = 1; step <= 120; step++)
            {
                round.Step(in stormUp);
                if (step == 57)
                    browEarly = round.BrowTotal;
            }

            assert(startsOver && sheds && browEarly == 0 && round.BrowTotal >= 1,
                $"VR2-RESET-ROUND: after Reset the wind clock, landing ramp, carries and wetness must start over like a fresh model's, a sprint must shed at once, and the first brow bead must wait its 1 s again (start over {startsOver}, shed {sheds}, brow {browEarly} then {round.BrowTotal}).");

            assert(VisorRainModel.ClearsAtOnce(VisorRainGateReason.Dead) && VisorRainModel.ClearsAtOnce(VisorRainGateReason.NotControlled)
                && VisorRainModel.ClearsAtOnce(VisorRainModel.WithFogBeads(VisorRainGateReason.Dead, true)),
                "VR2-RESET-DEAD: death and loss of control must clear the glass at once, fog beads or not.");
            var dead = WetGlass(4);
            dead.Reset();
            assert(IsClear(dead, drops, stamps),
                "VR2-RESET-DEAD: the clear-at-once path (Reset) must leave a dead player's glass with nothing on it.");

            bool revivedClear = dead.LiveCount == 0 && dead.Wetness == 0f;
            Steps(dead, in lightUp, 30);
            int owed = dead.LandedTotal + dead.RefusedLandings;
            int expectedOwed = OwedLandings(VisorRainModel.DropsPerSecond(1f, false), 30);
            assert(revivedClear && Math.Abs(owed - expectedOwed) <= 1
                && Math.Abs(dead.Wetness - VisorRainModel.Light.WetRise * 30 * SimDelta) < 1e-4f,
                $"VR2-RESET-REVIVE: revived into rain the glass must start clear, land behind the 0.5 s ramp and wet from 0 ({owed} landings owed, expected {expectedOwed}; wetness {dead.Wetness}).");

            assert(VisorRainModel.ClearsAtOnce(VisorRainGateReason.RowOff)
                && !VisorRainModel.ClearsAtOnce(VisorRainModel.WithFogBeads(VisorRainGateReason.RowOff, true)),
                "VR2-RESET-ROWOFF: the Rain row off must clear the glass at once, unless the fog asks for beads.");
            var off = WetGlass(5);
            off.Reset();
            bool offClear = IsClear(off, drops, stamps);
            VisorRainSimInput beads = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            beads.DryGlass = true;
            Steps(off, in beads, 300);
            assert(offClear && off.LiveCount > 0 && off.CondensedTotal > 0 && off.Wetness == 0f && !off.BeadLayerOn,
                "VR2-RESET-ROWOFF: with the row off the glass must be cleared; with fog beads asked the drops stay for the fog and the glass never wets, as nothing lands.");

            var storm = new VisorRainSimModel(6) { CondensationWeight = (u, v) => 1f };
            var control = new VisorRainSimModel(6) { CondensationWeight = (u, v) => 1f };
            Steps(storm, in stormUp, 240);
            Steps(control, in stormUp, 240);
            float wetBefore = storm.Wetness;
            VisorRainSimInput fogOn = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            VisorRainSimInput rowOffFog = fogOn;
            rowOffFog.DryGlass = true;
            storm.Step(in rowOffFog);
            control.Step(in fogOn);
            bool atOnce = storm.Wetness == 0f && storm.Dryness == 0f && !storm.BeadLayerOn;
            int condensed = storm.CondensedTotal;
            bool held = true;
            bool untouched = SameDrops(storm, control, drops, dropsB);
            for (int step = 0; step < 300; step++)
            {
                storm.Step(in rowOffFog);
                control.Step(in fogOn);
                held &= storm.Wetness == 0f && storm.Dryness == 0f && !storm.BeadLayerOn;
                untouched &= SameDrops(storm, control, drops, dropsB);
            }

            VisorRainSimInput rowOffRain = stormUp;
            rowOffRain.DryGlass = true;
            Steps(storm, in rowOffRain, 60);
            assert(wetBefore > 0.5f && atOnce && held && storm.CondensedTotal > condensed && untouched
                && storm.Wetness == 0f && storm.Dryness == 0f,
                $"VR2-RESET-ROWOFF-FOG: the Rain row turned off mid-storm while the fog condenses must zero wetness and dryness on the very next step and hold them at 0 (whatever lands), while fog beads keep forming and the drops go on exactly as without it (wet before {wetBefore}, next step {atOnce}, held {held}, drops untouched {untouched}).");

            var on = WetGlass(7);
            on.Reset();
            bool onClear = IsClear(on, drops, stamps);
            on.Step(in lightUp);
            bool wetsFromZero = Math.Abs(on.Wetness - VisorRainModel.Light.WetRise * SimDelta) < 1e-7f;
            Steps(on, in lightUp, 29);
            int first = on.LandedTotal + on.RefusedLandings;
            Steps(on, in lightUp, 30);
            int both = on.LandedTotal + on.RefusedLandings;
            float rate = VisorRainModel.DropsPerSecond(1f, false);
            assert(onClear && wetsFromZero && Math.Abs(first - OwedLandings(rate, 30)) <= 1 && Math.Abs(both - OwedLandings(rate, 60)) <= 1
                && both - first > first,
                $"VR2-RESET-ROWON: the row turned back on in rain must start clear, wet from 0 and land behind the 0.5 s ramp ({first} then {both - first} landings in the first two half seconds).");
        }

        private static void RoofDriesAndOpenSkyRewets(Action<bool, string> assert)
        {
            VisorRainSimInput rainUp = SimInput(true);
            VisorRainSimInput roof = SimInput(false);
            var sim = QuietSim();
            Steps(sim, in rainUp, 360);
            sim.TestLandingScale = 1f; // drops would land again if the roof let them
            int landed = sim.LandedTotal;
            int rest = sim.PlaceDrop(Rest, 0.3f, 0.6f, VisorRainModel.MergedRadiusCap);
            int run = PlaceRun(sim, 0.7f, 0.95f, 0.03f, 8f);
            sim.BrowEdge = at => 0.9f;
            int hang = sim.PlaceDrop(Hang, 0.5f, 0.88f, 0.012f);
            Steps(sim, in roof, 60);
            VisorRainSimModel.Drop shrunk = sim.Slot(rest);
            VisorRainSimModel.Drop hanging = sim.Slot(hang);
            VisorRainSimModel.Drop running = sim.Slot(run);
            assert(Math.Abs(shrunk.Radius - (VisorRainModel.MergedRadiusCap - VisorRainModel.EvaporationDry)) < 1e-5f
                && hanging.State == Hang && Math.Abs(hanging.Radius - (0.012f - VisorRainModel.EvaporationDry)) < 1e-5f,
                "VR2-ROOF-IN: under a roof resting drops and brow beads must shrink 0.0035 per second, and a brow bead stops growing.");
            assert(running.Alive && running.State == Running && running.Y < 0.9f,
                "VR2-ROOF-IN: under a roof a run must keep running.");
            int runEndedAt = -1;
            int clearedAt = -1;
            for (int step = 61; step <= 600 && clearedAt < 0; step++)
            {
                sim.Step(in roof);
                if (runEndedAt < 0 && !(sim.Slot(run).Alive && sim.Slot(run).State == Running))
                    runEndedAt = step;
                if (sim.Wetness == 0f)
                    clearedAt = step;
            }

            assert(sim.LandedTotal == landed && sim.BrowTotal == 0 && runEndedAt > 0 && runEndedAt < clearedAt
                && clearedAt >= 479 && clearedAt <= 481 && sim.RestingCount == 0 && sim.Dryness == 0f && !sim.BeadLayerOn,
                $"VR2-ROOF-IN: under a roof nothing may land, the run finishes on its own (step {runEndedAt}), and at 8 s (step {clearedAt}) the glass is dry with no resting drop.");

            foreach (bool stormy in new[] { false, true })
            {
                var dried = QuietSim();
                Steps(dried, in rainUp, 360);
                Steps(dried, in roof, 490);
                bool fromDry = dried.Wetness == 0f && dried.Dryness == 0f;
                VisorRainSimInput level = SimInput(true, stormy, LookLevel);
                float target = VisorRainModel.WetTarget(VisorRainModel.LookWeightFloor, stormy);
                int reachedAt = -1;
                for (int step = 1; step <= 600 && reachedAt < 0; step++)
                {
                    dried.Step(in level);
                    if (dried.Wetness >= target - 1e-5f)
                        reachedAt = step;
                }

                float expected = target / VisorRainModel.Weather(stormy).WetRise;
                assert(fromDry && Math.Abs(reachedAt * SimDelta - expected) <= 2f * SimDelta && dried.Dryness == 0f && dried.BeadLayerOn,
                    $"VR2-ROOF-OUT: stormy={stormy}: out from under a roof the fine-bead layer must be fully back looking level in {expected:0.0} s (reached at {reachedAt * SimDelta:0.00} s).");
            }

            var rewet = new VisorRainSimModel(15);
            Steps(rewet, in rainUp, 120);
            Steps(rewet, in roof, 120);
            int before = rewet.LandedTotal + rewet.RefusedLandings;
            Steps(rewet, in rainUp, 30);
            int owed = rewet.LandedTotal + rewet.RefusedLandings - before;
            int expectedOwed = OwedLandings(VisorRainModel.DropsPerSecond(1f, false), 30);
            assert(Math.Abs(owed - expectedOwed) <= 1,
                $"VR2-ROOF-OUT: out from under a roof landings must ramp up over 0.5 s again ({owed} in the first half second, expected {expectedOwed}).");

            foreach (bool stormy in new[] { false, true })
            {
                var partly = QuietSim();
                VisorRainSimInput weather = SimInput(true, stormy);
                Steps(partly, in weather, 600);
                Steps(partly, in roof, 240);
                float half = partly.Dryness;
                float wet = partly.Wetness;
                Steps(partly, in weather, 60);
                float rise = VisorRainModel.Weather(stormy).WetRise;
                assert(Math.Abs(half - 0.5f) < 1e-3f && Math.Abs(partly.Dryness - Math.Max(0f, half - rise)) < 1e-4f
                    && partly.Wetness >= wet - 1e-6f,
                    $"VR2-ROOF-PARTLY: stormy={stormy}: out again from half-dry glass the dryness must fall at the wetting rate {rise} per second ({half} -> {partly.Dryness}).");
            }
        }

        private static void SimStepAllocatesNothing(Action<bool, string> assert)
        {
            var sim = new VisorRainSimModel(77)
            {
                BrowEdge = TestBrow,
                ChinEdge = TestChin,
                CondensationWeight = (u, v) => u < 0.7f ? 1f : 0.1f,
            };
            var drops = new VisorRainGpuDrop[Slots];
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            VisorRainSimInput storm = SimInput(true, true, 1f);
            VisorRainSimInput sprinting = SimInput(true, true, 1f, true, 1f);
            VisorRainSimInput roof = SimInput(false, true, 1f);
            VisorRainSimInput fog = BeadInput(VisorFogBeadModel.BeadsPerSecond, false, true, 1f);

            void Cycle(int steps)
            {
                for (int step = 0; step < steps; step++)
                {
                    int phase = step % 240;
                    if (phase < 120)
                        sim.Step(in storm);
                    else if (phase < 130)
                        sim.Step(in sprinting);
                    else if (phase < 170)
                        sim.Step(in storm);
                    else if (phase < 200)
                        sim.Step(in roof);
                    else
                        sim.Step(in fog);
                    sim.WriteDrops(drops);
                    sim.WriteTrailStamps(stamps);
                }
            }

            Cycle(1200);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Cycle(1000);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0,
                $"VR2-ALLOC: 1000 storm, shed, roof and fog steps with brow and chin edges, WriteDrops and WriteTrailStamps must allocate nothing after warm-up ({allocated} bytes).");
        }

        private static void GpuDropLayoutAndValues(Action<bool, string> assert)
        {
            assert(Marshal.SizeOf<VisorRainGpuDrop>() == 32 && Marshal.SizeOf<VisorRainGpuTrail>() == 32,
                "VR2-GPU-LAYOUT: a GPU drop and a GPU trail stamp must be 32 bytes each.");
            var probe = new[] { new VisorRainGpuDrop { X = 1f, Y = 2f, Radius = 3f, Height = 4f, Angle = 5f, Stretch = 6f, Seed = 7f, Sag = 8f } };
            Span<float> fields = MemoryMarshal.Cast<VisorRainGpuDrop, float>(probe.AsSpan());
            bool ordered = fields.Length == 8;
            for (int i = 0; ordered && i < 8; i++)
                ordered &= fields[i] == i + 1;
            var trailProbe = new[] { new VisorRainGpuTrail { X0 = 1f, Y0 = 2f, X1 = 3f, Y1 = 4f, Radius = 5f, Height = 6f, Pad0 = 7f, Pad1 = 8f } };
            Span<float> trailFields = MemoryMarshal.Cast<VisorRainGpuTrail, float>(trailProbe.AsSpan());
            bool trailOrdered = trailFields.Length == 8;
            for (int i = 0; trailOrdered && i < 8; i++)
                trailOrdered &= trailFields[i] == i + 1;
            assert(ordered && trailOrdered,
                "VR2-GPU-LAYOUT: a drop's floats must be X, Y, Radius, Height, Angle, Stretch, Seed, Sag in that order, and a trail stamp's X0, Y0, X1, Y1, Radius, Height, Pad0, Pad1.");

            var sim = QuietSim();
            var drops = new VisorRainGpuDrop[Slots];
            int rest = sim.PlaceDrop(Rest, 0.25f, 0.5f, 0.014f, 12.5f);
            int run = sim.PlaceDrop(Running, 0.5f, 0.5f, 0.02f, 33f);
            int hang = sim.PlaceDrop(Hang, 0.75f, 0.9f, 0.008f, 44f);
            sim.Slot(run).Speed = 0.5f;
            sim.Slot(run).DirX = 0.6f;
            sim.Slot(run).DirY = -0.8f;
            int count = sim.WriteDrops(drops);
            VisorRainGpuDrop resting = drops[rest];
            VisorRainGpuDrop running = drops[run];
            VisorRainGpuDrop hanging = drops[hang];
            float down = MathF.Atan2(-1f, 0f);
            float peak = MathF.Pow(0.014f / VisorRainModel.PeakRadius, VisorRainModel.PeakShape);
            assert(count == 3 && resting.X == 0.25f && resting.Y == 0.5f && resting.Radius == 0.014f && Math.Abs(resting.Height - peak) < 1e-6f
                && Math.Abs(resting.Angle - down) < 1e-6f && resting.Stretch == 1f && resting.Seed == 12.5f && resting.Sag == VisorRainModel.RestSag,
                "VR2-GPU-LAYOUT: a landed resting drop must be written at its radius, peak (radius / 0.028)^0.3, pointing straight down, unstretched, with its seed and the 0.07 sag.");
            assert(Math.Abs(running.Stretch - (1f + VisorRainModel.StretchPerSpeed * 0.5f)) < 1e-6f && running.Sag == 0f
                && Math.Abs(running.Angle - MathF.Atan2(-0.8f, 0.6f)) < 1e-6f && running.Seed == 33f && running.Radius == 0.02f
                && Math.Abs(running.Height - MathF.Pow(0.02f / VisorRainModel.PeakRadius, VisorRainModel.PeakShape)) < 1e-6f,
                "VR2-GPU-LAYOUT: a run must be drawn out behind by 1 + 1.4 x speed, point the way it runs, have no sag and keep its seed.");
            assert(Math.Abs(hanging.Angle - down) < 1e-6f && hanging.Sag == VisorRainModel.RestSag && hanging.Stretch == 1f && hanging.Seed == 44f,
                "VR2-GPU-LAYOUT: a brow bead must point straight down with the rest sag.");

            float[] ages = { 0f, VisorRainModel.LandSeconds * 0.5f, VisorRainModel.LandSeconds };
            float[] widen = { 1.5f, 1.25f, 1f };
            float[] lift = { 0.5f, 0.75f, 1f };
            bool pops = true;
            for (int i = 0; i < ages.Length; i++)
            {
                sim.Slot(rest).Age = ages[i];
                sim.WriteDrops(drops);
                pops &= Math.Abs(drops[rest].Radius - 0.014f * widen[i]) < 1e-7f && Math.Abs(drops[rest].Height - peak * lift[i]) < 1e-6f;
            }

            sim.Slot(rest).Radius = 0.04f;
            sim.WriteDrops(drops);
            bool full = drops[rest].Height == 1f;
            sim.Slot(rest).Radius = 0.014f;
            sim.Slot(rest).Doom = VisorRainModel.ShedDieSeconds * 0.5f;
            sim.WriteDrops(drops);
            bool doomed = Math.Abs(drops[rest].Radius - 0.007f) < 1e-7f && Math.Abs(drops[rest].Height - peak * 0.5f) < 1e-6f;
            assert(pops && full && doomed,
                "VR2-GPU-LAYOUT: a drop landing must be drawn 1.5 times wider at half height, easing to its size over 0.09 s; a drop of 0.028 or more is full height; a doomed drop shrinks with its doom left.");
        }

        private static void SimCoverGateStopsLandingsAndDries(Action<bool, string> assert)
        {
            VisorRainGateReason covered = VisorRainModel.Gate(true, true, true, false, true, true);
            assert(covered == VisorRainGateReason.Covered && !VisorRainModel.Lands(covered) && !VisorRainModel.ClearsAtOnce(covered),
                "VR-SIM-COVER: under cover drops must stop landing and dry off, not clear at once.");
            VisorRainGateReason raining = VisorRainModel.Gate(true, true, true, false, true, false);
            assert(raining == VisorRainGateReason.Raining && VisorRainModel.Lands(raining) && !VisorRainModel.ClearsAtOnce(raining),
                "VR-SIM-COVER: an alive, controlled, outdoor, uncovered player in rain weather with the row on must be raining on.");

            for (int inputs = 0; inputs < 64; inputs++)
            {
                bool rowOn = (inputs & 1) != 0;
                bool alive = (inputs & 2) != 0;
                bool controlled = (inputs & 4) != 0;
                bool inside = (inputs & 8) != 0;
                bool rain = (inputs & 16) != 0;
                bool cover = (inputs & 32) != 0;
                // The first failing condition wins; written as later checks overwriting earlier ones.
                VisorRainGateReason expected = VisorRainGateReason.Raining;
                if (cover) expected = VisorRainGateReason.Covered;
                if (!rain) expected = VisorRainGateReason.NoRainWeather;
                if (inside) expected = VisorRainGateReason.Indoors;
                if (!controlled) expected = VisorRainGateReason.NotControlled;
                if (!alive) expected = VisorRainGateReason.Dead;
                if (!rowOn) expected = VisorRainGateReason.RowOff;
                assert(VisorRainModel.Gate(rowOn, alive, controlled, inside, rain, cover) == expected,
                    $"VR-SIM-COVER: row={rowOn}, alive={alive}, controlled={controlled}, inside={inside}, rain={rain}, covered={cover}; the gate must report the first failing condition in the order row off, dead, not controlled, indoors, no rain weather, covered.");
            }

            foreach (VisorRainGateReason reason in new[] { VisorRainGateReason.RowOff, VisorRainGateReason.Dead, VisorRainGateReason.NotControlled })
                assert(VisorRainModel.ClearsAtOnce(reason) && !VisorRainModel.Lands(reason),
                    $"VR-SIM-COVER: {reason} must clear the glass at once.");
            foreach (VisorRainGateReason reason in new[] { VisorRainGateReason.Indoors, VisorRainGateReason.NoRainWeather, VisorRainGateReason.Covered })
                assert(!VisorRainModel.ClearsAtOnce(reason) && !VisorRainModel.Lands(reason),
                    $"VR-SIM-COVER: {reason} must dry the glass, not clear it at once.");

            assert(VisorRainModel.VisorShown(true, 0.04f) && !VisorRainModel.VisorShown(false, 0.04f)
                && !VisorRainModel.VisorShown(true, VisorRainModel.MaxVisorGapSqr) && !VisorRainModel.VisorShown(true, 9f)
                && !VisorRainModel.VisorShown(true, float.NaN),
                "VR-SIM-COVER: the visor is shown only while its helmet renderer is enabled and the helmet is under 1 m from the eye (a parked or moved-away visor, or NaN, is hidden).");

            assert(VisorRainModel.IsRainWeather(false, false, VisorRainModel.FloodedWeather)
                && VisorRainModel.IsRainWeather(true, false, 0) && VisorRainModel.IsRainWeather(false, true, 0)
                && VisorRainModel.IsRainWeather(false, false, 1) && VisorRainModel.IsRainWeather(false, false, 2)
                && !VisorRainModel.IsRainWeather(false, false, 0) && !VisorRainModel.IsRainWeather(false, false, 3)
                && !VisorRainModel.IsRainWeather(false, false, 5)
                && VisorRainModel.IsStormWeather(false, 2) && !VisorRainModel.IsStormWeather(false, 1)
                && !VisorRainModel.IsStormWeather(false, VisorRainModel.FloodedWeather)
                && !VisorRainModel.IsRainWeather(false, false, -1) && VisorRainModel.IsStormWeather(true, 0),
                "VR-SIM-COVER: rainy or stormy weather effects, Rainy/Stormy/Flooded level weather count as rain; clear weather does not.");

            var sim = new VisorRainSimModel(9);
            VisorRainSimInput covered10 = SimInput(false, true, 1f);
            for (int step = 0; step < 600; step++)
                sim.Step(in covered10);
            assert(sim.LandedTotal == 0 && sim.LiveCount == 0 && !sim.IsActive,
                "VR-SIM-COVER: with landing off the simulation must make no landings.");
        }

        private static void SimHeightPublicationFollowsTheDrawnFrames(Action<bool, string> assert)
        {
            var publication = default(VisorRainHeightPublication);
            assert(publication.Clear() == VisorRainPublishChange.None && !publication.Published,
                "VR-SIM-PUBLISH: clearing with nothing published must change nothing.");
            assert(publication.Step(false, 0f) == VisorRainPublishChange.None,
                "VR-SIM-PUBLISH: a frame that draws nothing before any publish must change nothing.");
            assert(publication.Step(true, 0f) == VisorRainPublishChange.Publish && publication.Published,
                "VR-SIM-PUBLISH: the first drawn frame must publish the height.");
            assert(publication.Step(true, 0f) == VisorRainPublishChange.None && publication.Step(true, 0f) == VisorRainPublishChange.None,
                "VR-SIM-PUBLISH: further drawn frames must leave the publication alone.");
            assert(publication.Step(false, 0f) == VisorRainPublishChange.Unpublish && !publication.Published,
                "VR-SIM-PUBLISH: the first frame that does not draw after a publish must unpublish.");
            assert(publication.Step(false, 0f) == VisorRainPublishChange.None,
                "VR-SIM-PUBLISH: unpublishing happens once.");
            publication.Step(true, 0f);
            assert(publication.Clear() == VisorRainPublishChange.Unpublish && publication.Clear() == VisorRainPublishChange.None,
                "VR-SIM-PUBLISH: clearing a published height must unpublish it once.");
            assert(publication.Step(true, 0f) == VisorRainPublishChange.Publish,
                "VR-SIM-PUBLISH: drawing again after a clear must publish again.");
        }

        // #1882 R6-R: the glass wetness the rain stage forwards to the host is the publication's, and it is only ever
        // non-zero while the height is published.
        private static void SimHeightPublicationCarriesTheWetness(Action<bool, string> assert)
        {
            var publication = default(VisorRainHeightPublication);
            assert(publication.Wetness == 0f,
                "VR2-PUBLISH-WET: a publication that never published must hold no wetness.");
            assert(publication.Step(false, 0.7f) == VisorRainPublishChange.None && publication.Wetness == 0f,
                "VR2-PUBLISH-WET: a frame that draws nothing before any publish must hold no wetness, whatever the simulation's.");
            assert(publication.Clear() == VisorRainPublishChange.None && publication.Wetness == 0f,
                "VR2-PUBLISH-WET: clearing with nothing published must hold no wetness.");

            assert(publication.Step(true, 0.25f) == VisorRainPublishChange.Publish && publication.Wetness == 0.25f,
                "VR2-PUBLISH-WET: the first drawn frame must publish the glass wetness with the height.");
            assert(publication.Step(true, 0.5f) == VisorRainPublishChange.None && publication.Wetness == 0.5f
                && publication.Step(true, 0f) == VisorRainPublishChange.None && publication.Wetness == 0f
                && publication.Step(true, 1f) == VisorRainPublishChange.None && publication.Wetness == 1f && publication.Published,
                "VR2-PUBLISH-WET: while the height stays published the wetness must follow the glass every frame, 0 and 1 included.");

            assert(publication.Step(false, 0.7f) == VisorRainPublishChange.Unpublish && publication.Wetness == 0f && !publication.Published,
                "VR2-PUBLISH-WET: the frame that unpublishes the height must set the wetness to 0, whatever the simulation's.");
            publication.Step(true, 0.6f);
            assert(publication.Clear() == VisorRainPublishChange.Unpublish && publication.Wetness == 0f,
                "VR2-PUBLISH-WET: clearing a published height (reset, teardown, inactive) must set the wetness to 0.");
            assert(publication.Step(false, 0.9f) == VisorRainPublishChange.None && publication.Wetness == 0f,
                "VR2-PUBLISH-WET: after a clear a frame that draws nothing must keep the wetness 0, whatever the simulation's.");
            assert(publication.Step(true, 0.4f) == VisorRainPublishChange.Publish && publication.Wetness == 0.4f,
                "VR2-PUBLISH-WET: drawing again after a clear must publish the glass wetness again.");

            // Out of range or not a number: a finite value in 0..1 (the simulation's own wetness never leaves 0..1).
            foreach (var (given, wanted) in new[]
            {
                (float.NaN, 0f), (-0.5f, 0f), (-0f, 0f), (float.NegativeInfinity, 0f),
                (1.5f, 1f), (float.PositiveInfinity, 1f), (0.3f, 0.3f),
            })
            {
                var odd = default(VisorRainHeightPublication);
                odd.Step(true, given);
                bool first = odd.Wetness == wanted && !float.IsNaN(odd.Wetness);
                odd.Step(true, given);
                assert(first && odd.Wetness == wanted,
                    $"VR2-PUBLISH-WET: a drawn frame with glass wetness {given} must publish {wanted} (got {odd.Wetness}).");
            }

            // Fed by a real simulation: the publication holds the glass wetness of every drawn frame, so it rises with the rain,
            // falls as the glass dries, and is 0 for every frame the height is not drawn.
            var sim = new VisorRainSimModel(21);
            VisorRainSimInput rain = SimInput(true, false, 1f);
            VisorRainSimInput dry = SimInput(false, false, 1f);
            var fed = default(VisorRainHeightPublication);
            bool follows = true;
            float topWet = 0f;
            for (int step = 0; step < 900; step++)
            {
                VisorRainSimInput input = step < 600 ? rain : dry;
                sim.Step(in input);
                fed.Step(step % 50 != 49, sim.GlassWetness);
                float expected = step % 50 != 49 ? sim.GlassWetness : 0f;
                follows &= fed.Wetness == expected && sim.GlassWetness >= 0f && sim.GlassWetness <= 1f;
                topWet = Math.Max(topWet, fed.Wetness);
            }

            assert(follows && topWet > 0f,
                $"VR2-PUBLISH-WET: fed by a simulation the wetness must equal its glass wetness on every drawn frame and 0 on every undrawn one (follows {follows}, most {topWet}).");
        }

        private static void SimSameSeedGivesTheSameDrops(Action<bool, string> assert)
        {
            VisorRainSimModel Edged(int seed) => new VisorRainSimModel(seed) { BrowEdge = TestBrow, ChinEdge = TestChin };
            var first = Edged(1234);
            var second = Edged(1234);
            var other = Edged(4321);
            var bufferA = new VisorRainGpuDrop[Slots];
            var bufferB = new VisorRainGpuDrop[Slots];
            var bufferC = new VisorRainGpuDrop[Slots];
            var stampsA = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            var stampsB = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            bool identical = true;
            bool otherDiffers = false;
            for (int step = 0; step < 1800; step++)
            {
                bool sprinting = (step / 180) % 2 == 1;
                VisorRainSimInput input = SimInput(step < 1500, step % 600 > 300, 0.5f, sprinting, sprinting ? 1f : 0f);
                first.Step(in input);
                second.Step(in input);
                other.Step(in input);
                if (step % 30 != 0)
                    continue;

                identical &= SameGlass(first, second, bufferA, bufferB, stampsA, stampsB);
                int count = first.WriteDrops(bufferA);
                int otherCount = other.WriteDrops(bufferC);
                otherDiffers |= otherCount != count
                    || (count > 0 && (bufferC[0].X != bufferA[0].X || bufferC[0].Seed != bufferA[0].Seed));
            }

            assert(identical, "VR-SIM-SEED: the same seed and inputs must give identical drops (every GPU field, the seed included), trail stamps and counters.");
            assert(otherDiffers, "VR-SIM-SEED: a different seed must give different drops (the seed must drive the simulation).");
        }

        // ---- Fog beads through the rain simulation (#1882 R6-F) ----

        private static VisorRainSimInput BeadInput(float rate, bool landing = false, bool stormy = false,
            float lookUpDot = 1f, bool sprinting = false, float moveInputSqr = 0f)
        {
            VisorRainSimInput input = SimInput(landing, stormy, lookUpDot, sprinting, moveInputSqr);
            input.CondensationRate = rate;
            return input;
        }

        // Every observable of two simulations: the written drops and trail stamps field by field, and every counter.
        private static bool SameGlass(VisorRainSimModel a, VisorRainSimModel b, VisorRainGpuDrop[] dropsA,
            VisorRainGpuDrop[] dropsB, VisorRainGpuTrail[] stampsA, VisorRainGpuTrail[] stampsB)
        {
            if (!SameDrops(a, b, dropsA, dropsB))
                return false;

            int stamps = a.WriteTrailStamps(stampsA);
            if (stamps != b.WriteTrailStamps(stampsB))
                return false;
            for (int i = 0; i < stamps; i++)
            {
                VisorRainGpuTrail x = stampsA[i];
                VisorRainGpuTrail y = stampsB[i];
                if (x.X0 != y.X0 || x.Y0 != y.Y0 || x.X1 != y.X1 || x.Y1 != y.Y1 || x.Radius != y.Radius || x.Height != y.Height)
                    return false;
            }

            return a.LandedTotal == b.LandedTotal && a.RefusedLandings == b.RefusedLandings && a.LiveCount == b.LiveCount
                && a.RunnerCount == b.RunnerCount && a.RestingCount == b.RestingCount && a.TrailLevel == b.TrailLevel
                && a.IsActive == b.IsActive && a.Drying == b.Drying && a.CondensedTotal == b.CondensedTotal
                && a.HasCondensation == b.HasCondensation && a.BrowTotal == b.BrowTotal && a.Wetness == b.Wetness
                && a.Dryness == b.Dryness && a.Wind == b.Wind;
        }

        private static void FogBeadsLeaveRainWeatherUnchanged(Action<bool, string> assert)
        {
            var plain = new VisorRainSimModel(4242);
            var asked = new VisorRainSimModel(4242) { CondensationWeight = (u, v) => u < 0.5f ? 1f : 0.25f };
            var dropsA = new VisorRainGpuDrop[Slots];
            var dropsB = new VisorRainGpuDrop[Slots];
            var stampsA = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            var stampsB = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];

            bool wetSame = true;
            for (int step = 0; step < 900; step++)
            {
                bool sprinting = (step / 150) % 2 == 1;
                VisorRainSimInput rain = BeadInput(0f, true, step % 400 > 200, 0.5f, sprinting, sprinting ? 1f : 0f);
                VisorRainSimInput rainAndFog = rain;
                rainAndFog.CondensationRate = 1000f;
                plain.Step(in rain);
                asked.Step(in rainAndFog);
                wetSame &= SameGlass(plain, asked, dropsA, dropsB, stampsA, stampsB);
            }

            assert(wetSame && plain.LandedTotal > 0 && asked.CondensedTotal == 0 && !asked.HasCondensation,
                "VR-BEAD-RAIN: while rain lands, a bead request of any size and a spawn weight must leave every drop, trail stamp and counter identical to a simulation without them, step for step.");

            bool drySame = true;
            for (int step = 0; step < 1200; step++)
            {
                bool sprinting = (step / 150) % 2 == 1;
                VisorRainSimInput dry = BeadInput(0f, false, true, 0.5f, sprinting, sprinting ? 1f : 0f);
                plain.Step(in dry);
                asked.Step(in dry);
                drySame &= SameGlass(plain, asked, dropsA, dropsB, stampsA, stampsB);
            }

            assert(drySame && plain.LiveCount == 0 && !plain.IsActive,
                "VR-BEAD-RAIN-DRY: drying with no bead request after that wet phase must match the simulation that never had one, step for step, until the glass is dry.");
        }

        private static void FogBeadsFormAtTheAskedRate(Action<bool, string> assert)
        {
            const float rate = 4f;
            const int steps = 1200;
            float expected = rate * steps * SimDelta;
            var sim = new VisorRainSimModel(31);
            VisorRainSimInput fog = BeadInput(rate);
            var alive = new bool[Slots];
            float smallest = VisorRainModel.FogBeadMinRadius - VisorRainModel.FogBeadEvaporation * SimDelta - 1e-7f;
            bool sized = true;
            int apart = 0;
            for (int step = 0; step < steps; step++)
            {
                sim.Step(in fog);
                for (int i = 0; i < Slots; i++)
                {
                    ref VisorRainSimModel.Drop drop = ref sim.Slot(i);
                    bool isNew = drop.Alive && !alive[i];
                    alive[i] = drop.Alive;
                    if (!isNew || drop.Crit >= VisorRainModel.NeverRuns)
                        continue; // not new, or a residue

                    apart++;
                    sized &= drop.State == Rest && drop.Radius >= smallest && drop.Radius <= VisorRainModel.FogBeadMaxRadius;
                }
            }

            assert(Math.Abs(sim.CondensedTotal - expected) <= expected * 0.1f && sim.HasCondensation && sim.LandedTotal == 0,
                $"VR-BEAD-RATE: {rate} beads per second asked for {steps * SimDelta:0} s with no rain must form {expected:0} beads within 10 % (formed {sim.CondensedTotal}) and report HasCondensation, landing no rain.");
            assert(sized && apart > 0,
                $"VR-BEAD-SIZE: every fog bead that rests as a new drop must form at 0.010 to 0.018 ({apart} formed apart).");

            var none = new VisorRainSimModel(31);
            VisorRainSimInput quiet = BeadInput(0f);
            for (int step = 0; step < 600; step++)
                none.Step(in quiet);
            assert(none.CondensedTotal == 0 && none.LiveCount == 0 && !none.HasCondensation && !none.IsActive,
                "VR-BEAD-NONE: with no rain and a bead rate of 0 no bead may form and the glass stays inactive.");

            foreach (float refused in new[] { 0f, -1f, float.NaN })
            {
                var blocked = new VisorRainSimModel(31) { CondensationWeight = (u, v) => refused };
                for (int step = 0; step < 600; step++)
                    blocked.Step(in fog);
                assert(blocked.CondensedTotal == 0 && blocked.LiveCount == 0 && !blocked.HasCondensation,
                    $"VR-BEAD-NONE: a spawn weight of {refused} everywhere must refuse every bead at a positive rate.");
            }
        }

        private static void FogBeadsFormOnlyWhereTheWeightAccepts(Action<bool, string> assert)
        {
            // Stage UV is sim UV: u = X (left to right), v = Y (bottom to top).
            var left = new VisorRainSimModel(12) { CondensationWeight = (u, v) => u < 0.5f ? 1f : 0f };
            var top = new VisorRainSimModel(12) { CondensationWeight = (u, v) => v > 0.5f ? 1f : 0f };
            VisorRainSimInput fog = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            bool leftOnly = true;
            bool topOnly = true;
            for (int step = 0; step < 600; step++)
            {
                left.Step(in fog);
                top.Step(in fog);
                for (int i = 0; i < Slots; i++)
                {
                    // A bead that never ran rests where it formed; residue and stopped runs never run again.
                    ref VisorRainSimModel.Drop a = ref left.Slot(i);
                    if (a.Alive && a.State == Rest && a.Crit < VisorRainModel.NeverRuns)
                        leftOnly &= a.X < 0.5f;
                    ref VisorRainSimModel.Drop b = ref top.Slot(i);
                    if (b.Alive && b.State == Rest && b.Crit < VisorRainModel.NeverRuns)
                        topOnly &= b.Y > 0.5f;
                }
            }

            assert(leftOnly && left.CondensedTotal > 0,
                $"VR-BEAD-WHERE: a spawn weight that accepts only the left half (stage u < 0.5) must put every bead there ({left.CondensedTotal} formed).");
            assert(topOnly && top.CondensedTotal > 0,
                $"VR-BEAD-WHERE: a spawn weight that accepts only the top half (stage v > 0.5, v up) must put every bead there ({top.CondensedTotal} formed).");
        }

        private static void FogBeadsHoldWhileCondensingAndDryAfter(Action<bool, string> assert)
        {
            // Beads form on the right only; a drop on the left is out of every run's way, so only evaporation shrinks it.
            Func<float, float, float> right = (u, v) => u > 0.5f ? 1f : 0f;
            var sim = new VisorRainSimModel(8) { CondensationWeight = right };
            const float heldRadius = 0.03f;
            int held = sim.PlaceDrop(Rest, 0.15f, 0.85f, heldRadius);
            VisorRainSimInput fog = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            const int condenseSteps = 720;
            Steps(sim, in fog, condenseSteps);
            float expectedHeld = heldRadius - VisorRainModel.FogBeadEvaporation * SimDelta * condenseSteps;
            assert(sim.Slot(held).Alive && Math.Abs(sim.Slot(held).Radius - expectedHeld) < 1e-5f && sim.LiveCount > 1
                && sim.HasCondensation && sim.IsActive && !sim.Drying && sim.Wetness == 0f && !sim.BeadLayerOn,
                $"VR-BEAD-HOLD: 12 s of condensing (longer than the {VisorRainModel.DrySeconds} s dry time) must clear nothing: the drop already on the glass only evaporates 0.0009 per second ({sim.Slot(held).Radius} vs {expectedHeld}), the beads stay, and fog never wets the glass.");

            // Rain, then fog: the glass dries while the fog condenses, but reaching dry clears no drop.
            var wet = new VisorRainSimModel(9) { TestLandingScale = 0f, CondensationWeight = right };
            int kept = wet.PlaceDrop(Rest, 0.15f, 0.85f, heldRadius);
            VisorRainSimInput rain = SimInput(true);
            Steps(wet, in rain, 180);
            float wetness = wet.Wetness;
            float dryingAtFour = -1f;
            for (int step = 1; step <= 600; step++)
            {
                wet.Step(in fog);
                if (step == 240)
                    dryingAtFour = wet.Dryness;
            }

            float expectedKept = heldRadius - VisorRainModel.EvaporationWet * SimDelta * 180 - VisorRainModel.FogBeadEvaporation * SimDelta * 600;
            assert(Math.Abs(wetness - 0.3f) < 1e-3f && Math.Abs(dryingAtFour - 0.5f) < 1e-3f && wet.Wetness == 0f && wet.Dryness == 0f
                && wet.Slot(kept).Alive && Math.Abs(wet.Slot(kept).Radius - expectedKept) < 1e-5f,
                $"VR-BEAD-HOLD: wet glass must dry over 8 s while the fog condenses, and reaching dry must clear no drop (dryness at 4 s {dryingAtFour}, radius {wet.Slot(kept).Radius} vs {expectedKept}).");

            bool AnyBead(VisorRainSimModel model)
            {
                for (int i = 0; i < Slots; i++)
                {
                    ref VisorRainSimModel.Drop drop = ref model.Slot(i);
                    if (drop.Alive && drop.State != Running && drop.Crit < VisorRainModel.NeverRuns)
                        return true;
                }

                return false;
            }

            VisorRainSimInput stopped = BeadInput(0f);
            float time = 0f;
            float beadsGoneAt = -1f;
            float liveGoneAt = -1f;
            float inactiveAt = -1f;
            bool flagTracksWater = true;
            for (int step = 0; step < 1200; step++)
            {
                sim.Step(in stopped);
                time += SimDelta;
                bool water = sim.LiveCount > 0 || sim.TrailLevel > VisorRainModel.TrailVisibleFloor || sim.BeadLayerOn;
                flagTracksWater &= sim.HasCondensation == water;
                if (beadsGoneAt < 0f && !AnyBead(sim))
                    beadsGoneAt = time;
                if (liveGoneAt < 0f && sim.LiveCount == 0)
                    liveGoneAt = time;
                if (inactiveAt < 0f && !sim.IsActive)
                    inactiveAt = time;
            }

            assert(beadsGoneAt > 0f && beadsGoneAt <= VisorRainModel.DrySeconds + SimDelta * 2f,
                $"VR-BEAD-DRY: once the bead rate drops to 0 every bead still resting must be gone within {VisorRainModel.DrySeconds} s, though fog never wets the glass (gone at {beadsGoneAt}).");
            assert(liveGoneAt > 0f && inactiveAt >= liveGoneAt && flagTracksWater && !sim.HasCondensation && !sim.IsActive,
                $"VR-BEAD-DRY: the glass must then dry completely, and HasCondensation must hold exactly while drops, a visible trail or the bead layer remain (dry at {liveGoneAt}, inactive at {inactiveAt}).");

            var reset = new VisorRainSimModel(8);
            for (int step = 0; step < 60; step++)
                reset.Step(in fog);
            bool had = reset.HasCondensation;
            reset.Reset();
            assert(had && !reset.HasCondensation && reset.CondensedTotal == 0 && reset.LiveCount == 0 && !reset.IsActive,
                "VR-BEAD-RESET: Reset must clear the beads, HasCondensation and the bead count.");
        }

        private static void FogBeadsMergeOnContact(Action<bool, string> assert)
        {
            var random = new FixedRandom(0.5);
            var sim = new VisorRainSimModel(random);
            int drop = sim.PlaceDrop(Rest, 0.5f, 0.5f, 0.012f, 7f);
            VisorRainSimInput one = BeadInput(60f); // one bead a step
            sim.Step(in one);
            float bead = VisorRainModel.FogBeadMinRadius + (VisorRainModel.FogBeadMaxRadius - VisorRainModel.FogBeadMinRadius) * 0.5f * 0.5f;
            VisorRainSimModel.Drop merged = sim.Slot(drop);
            float expected = VisorRainModel.MergedRadius(0.012f, bead) - VisorRainModel.FogBeadEvaporation * SimDelta;
            assert(sim.CondensedTotal == 1 && sim.LiveCount == 1 && Math.Abs(merged.Radius - expected) < 1e-7f && merged.Seed == 7f
                && merged.Age < VisorRainModel.LandSeconds,
                $"VR-BEAD-MERGE: a fog bead forming on a drop must merge into it as a landing does: one drop, the summed volume, its seed kept, popping again (live {sim.LiveCount}, radius {merged.Radius} vs {expected}).");

            const float draw = 0.2f;
            random.Value = draw;
            sim.Step(in one);
            VisorRainSimModel.Drop apart = sim.Slot(1);
            assert(sim.CondensedTotal == 2 && sim.LiveCount == 2 && apart.Alive && apart.State == Rest
                && apart.Seed == 0f + (VisorRainModel.SeedRange - 0f) * draw
                && apart.Crit == VisorRainModel.CritRadius * (VisorRainModel.CritMinScale + (VisorRainModel.CritMaxScale - VisorRainModel.CritMinScale) * draw)
                && apart.Hold == VisorRainModel.MinHoldSeconds + (VisorRainModel.MaxHoldSeconds - VisorRainModel.MinHoldSeconds) * draw,
                "VR-BEAD-MERGE: a fog bead touching nothing must rest as a new drop with its own seed, run radius and hold, as a landing does.");
        }

        private static void FogBeadsHoldThenRunOncePastTheirCrit(Action<bool, string> assert)
        {
            const float draw = 0.5f; // every bead forms at (0.5, 0.5): they merge into one drop
            var sim = new VisorRainSimModel(new FixedRandom(draw));
            VisorRainSimInput fog = BeadInput(VisorFogBeadModel.BeadsPerSecond);
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            int pastAt = -1;
            int ranAt = -1;
            float crit = 0f;
            bool seen = false;
            bool trailDown = false;
            for (int step = 1; step <= 600 && !trailDown; step++)
            {
                sim.Step(in fog);
                VisorRainSimModel.Drop bead = sim.Slot(0);
                if (!bead.Alive)
                {
                    if (seen)
                        break;
                    continue;
                }

                seen = true;
                if (ranAt < 0)
                {
                    if (bead.State == Running)
                        ranAt = step;
                    else if (pastAt < 0 && bead.Radius > bead.Crit)
                        pastAt = step;
                    crit = bead.Crit;
                    continue;
                }

                int count = sim.WriteTrailStamps(stamps);
                for (int k = 0; k < count; k++)
                    trailDown |= stamps[k].Height == VisorRainModel.TrailStampHeight && stamps[k].Y1 < stamps[k].Y0;
            }

            float hold = VisorRainModel.MinHoldSeconds + (VisorRainModel.MaxHoldSeconds - VisorRainModel.MinHoldSeconds) * draw;
            float expectedCrit = VisorRainModel.CritRadius * (VisorRainModel.CritMinScale + (VisorRainModel.CritMaxScale - VisorRainModel.CritMinScale) * draw);
            float heldFor = (ranAt - pastAt + 1) * SimDelta;
            assert(pastAt > 0 && ranAt > pastAt && crit == expectedCrit && Math.Abs(heldFor - hold) <= 2f * SimDelta,
                $"VR-BEAD-RUN: fog beads merging on one spot must grow past the drop's run radius {expectedCrit}, hold its {hold} s, then run (past it on step {pastAt}, ran on step {ranAt}).");
            assert(trailDown, "VR-BEAD-RUN: a bead that runs must leave a trail down the glass.");
        }

        private static void FogBeadsFollowTheLiveFog(Action<bool, string> assert)
        {
            try
            {
                // The glass fully fogged: the arrive front past every spot, nothing cleared.
                VisorFogBeadLink.Publish(true, VisorFogBeadModel.BeadsPerSecond, VisorFogFrontModel.ArriveFront(1f),
                    VisorFogFrontModel.ClearFront(0f), false, false);
                var sim = new VisorRainSimModel(23) { CondensationWeight = VisorFogBeadLink.SpawnWeight };
                for (int step = 0; step < 300; step++)
                {
                    VisorRainSimInput live = BeadInput(VisorFogBeadLink.Live ? VisorFogBeadLink.Rate : 0f);
                    sim.Step(in live);
                }

                int formed = sim.CondensedTotal;
                VisorFogBeadLink.Clear();
                VisorRainSimInput stale = BeadInput(VisorFogBeadModel.BeadsPerSecond);
                for (int step = 0; step < 300; step++)
                    sim.Step(in stale);
                assert(formed > 0 && sim.CondensedTotal == formed,
                    $"VR-BEAD-LINK: through the fog link's spawn weight beads must form while the fog is live on the glass ({formed}) and none once the link is cleared, even at a stale rate.");
            }
            finally
            {
                VisorFogBeadLink.Clear();
            }
        }

        private static void FogBeadStepAllocatesNothing(Action<bool, string> assert)
        {
            var sim = new VisorRainSimModel(78) { CondensationWeight = (u, v) => u < 0.7f ? 1f : 0.1f };
            var drops = new VisorRainGpuDrop[VisorRainSimModel.GpuCapacity];
            var stamps = new VisorRainGpuTrail[VisorRainSimModel.TrailCapacity];
            float rate = VisorFogBeadModel.BeadsPerSecond * 4f;
            VisorRainSimInput condensing = BeadInput(rate);
            VisorRainSimInput sprinting = BeadInput(rate, false, false, 1f, true, 1f);
            VisorRainSimInput drying = BeadInput(0f);

            void Run(int steps)
            {
                for (int step = 0; step < steps; step++)
                {
                    if (step % 240 < 120)
                        sim.Step(in condensing);
                    else if (step % 240 < 130)
                        sim.Step(in sprinting);
                    else if (step % 240 < 190)
                        sim.Step(in condensing);
                    else
                        sim.Step(in drying);
                    sim.WriteDrops(drops);
                    sim.WriteTrailStamps(stamps);
                }
            }

            Run(1200);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Run(1000);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0,
                $"VR-BEAD-ALLOC: 1000 condensing, shedding and drying steps with a spawn weight must allocate nothing after warm-up ({allocated} bytes).");
        }

        private static void FogBeadsTurnRowOffIntoDrying(Action<bool, string> assert)
        {
            foreach (VisorRainGateReason reason in (VisorRainGateReason[])Enum.GetValues(typeof(VisorRainGateReason)))
            {
                assert(VisorRainModel.WithFogBeads(reason, false) == reason,
                    $"VR-BEAD-GATE: without fog beads {reason} must stay {reason}.");
                VisorRainGateReason expected = reason == VisorRainGateReason.RowOff ? VisorRainGateReason.NoRainWeather : reason;
                assert(VisorRainModel.WithFogBeads(reason, true) == expected,
                    $"VR-BEAD-GATE: with fog beads {reason} must read as {expected}.");
            }

            VisorRainGateReason rowOff = VisorRainModel.WithFogBeads(VisorRainGateReason.RowOff, true);
            assert(!VisorRainModel.ClearsAtOnce(rowOff) && !VisorRainModel.Lands(rowOff),
                "VR-BEAD-GATE: with the rain row off, fog beads must keep the stage running and drying without landing rain.");
            assert(VisorRainModel.ClearsAtOnce(VisorRainModel.WithFogBeads(VisorRainGateReason.Dead, true))
                && VisorRainModel.ClearsAtOnce(VisorRainModel.WithFogBeads(VisorRainGateReason.NotControlled, true))
                && VisorRainModel.Lands(VisorRainModel.WithFogBeads(VisorRainGateReason.Raining, true)),
                "VR-BEAD-GATE: fog beads must never keep a dead or uncontrolled player's glass, and rain must still land under them.");
        }

        // ---- Vanilla condensation suppression (#1882 R6-F) ----

        private static void CondensationSuppressionFollowsTheDrawnFrames(Action<bool, string> assert)
        {
            try
            {
                VisorCondensationSuppression.Reset();
                bool none = true;
                foreach (int frame in new[] { int.MinValue, -1, 0, 1, 100, int.MaxValue })
                    none &= !VisorCondensationSuppression.ShouldSuppress(frame);
                assert(none, "VCS-NONE: with nothing marked no frame may suppress vanilla's condensation, frame 0 and the int extremes included.");

                foreach (bool fog in new[] { true, false })
                {
                    VisorCondensationSuppression.Reset();
                    if (fog)
                        VisorCondensationSuppression.MarkFogDrawn(100);
                    else
                        VisorCondensationSuppression.MarkRainDrawn(100);
                    string stage = fog ? "fog" : "rain";
                    assert(VisorCondensationSuppression.ShouldSuppress(100) && VisorCondensationSuppression.ShouldSuppress(101),
                        $"VCS-MARK: the {stage} stage drawing on frame 100 must suppress on frames 100 and 101.");
                    assert(!VisorCondensationSuppression.ShouldSuppress(102) && !VisorCondensationSuppression.ShouldSuppress(99)
                        && !VisorCondensationSuppression.ShouldSuppress(1000),
                        $"VCS-MARK: the {stage} stage drawing on frame 100 must not suppress two frames later, before it drew, or long after.");
                }

                VisorCondensationSuppression.Reset();
                VisorCondensationSuppression.MarkFogDrawn(10);
                VisorCondensationSuppression.MarkRainDrawn(20);
                assert(VisorCondensationSuppression.ShouldSuppress(10) && VisorCondensationSuppression.ShouldSuppress(11)
                    && VisorCondensationSuppression.ShouldSuppress(20) && VisorCondensationSuppression.ShouldSuppress(21)
                    && !VisorCondensationSuppression.ShouldSuppress(12) && !VisorCondensationSuppression.ShouldSuppress(19)
                    && !VisorCondensationSuppression.ShouldSuppress(22),
                    "VCS-MARK: each stage's stamp must suppress on its own frame and the next, independently of the other's.");

                VisorCondensationSuppression.MarkFogDrawn(5);
                VisorCondensationSuppression.MarkRainDrawn(5);
                VisorCondensationSuppression.Reset();
                assert(!VisorCondensationSuppression.ShouldSuppress(5) && !VisorCondensationSuppression.ShouldSuppress(6),
                    "VCS-RESET: Reset must unset both stamps, so vanilla's condensation is left alone on the frames they covered.");

                VisorCondensationSuppression.MarkRainDrawn(int.MaxValue);
                bool top = VisorCondensationSuppression.ShouldSuppress(int.MaxValue)
                    && !VisorCondensationSuppression.ShouldSuppress(int.MinValue)
                    && !VisorCondensationSuppression.ShouldSuppress(int.MinValue + 1);
                VisorCondensationSuppression.Reset();
                VisorCondensationSuppression.MarkFogDrawn(int.MinValue);
                bool bottom = VisorCondensationSuppression.ShouldSuppress(int.MinValue)
                    && VisorCondensationSuppression.ShouldSuppress(int.MinValue + 1)
                    && !VisorCondensationSuppression.ShouldSuppress(int.MaxValue);
                assert(top && bottom,
                    "VCS-EDGE: stamps at int.MaxValue and int.MinValue must match their own frame and the next without wrapping around.");
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private const float CondensationCap = 0.27f; // vanilla's clamp on the condensation sprite's alpha
        private const float CondensationDt = 1f / 60f;

        private static void CondensationSpriteHidesWhileAStageDraws(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    VisorCondensationSuppression.Reset();
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;

                    // Vanilla is asked on every update; the stage first draws on frame 60 (N), after that frame's update.
                    const int first = 60;
                    for (int frame = 1; frame <= first; frame++)
                        PatchedCondensationUpdate(frame, ref increase, ref alpha, ref writes);
                    assert(alpha == CondensationCap && writes == 0,
                        $"VCS-HIDE: before the {stage} stage draws, 60 requested updates must raise vanilla's sprite to its 0.27 cap untouched by us (alpha {alpha}, {writes} writes).");
                    MarkCondensationStageDrawn(fog, first);

                    bool firstConsumed = PatchedCondensationUpdate(first + 1, ref increase, ref alpha, ref writes);
                    float vanillaFade = CondensationClamp(CondensationCap - CondensationDt / 2f);
                    assert(!firstConsumed && alpha == 0f && vanillaFade > 0f,
                        $"VCS-HIDE: the first update after the {stage} stage draws must leave the sprite at exactly 0, not vanilla's fade step {vanillaFade} (alpha {alpha}).");
                    MarkCondensationStageDrawn(fog, first + 1);

                    // The stage keeps drawing through frame N + 30 (M) while the requester still asks every update.
                    const int last = first + 30;
                    bool held = true;
                    for (int frame = first + 2; frame <= last; frame++)
                    {
                        held &= !PatchedCondensationUpdate(frame, ref increase, ref alpha, ref writes) && alpha == 0f;
                        MarkCondensationStageDrawn(fog, frame);
                    }
                    assert(held && writes == 1,
                        $"VCS-HIDE: while the {stage} stage keeps drawing for 30 frames the sprite must stay at exactly 0 with one write of ours ({writes} writes).");

                    bool tailSuppressed = VisorCondensationSuppression.ShouldSuppress(last + 1);
                    bool tailConsumed = PatchedCondensationUpdate(last + 1, ref increase, ref alpha, ref writes);
                    assert(tailSuppressed && !tailConsumed && alpha == 0f && !VisorCondensationSuppression.ShouldSuppress(last + 2),
                        $"VCS-TAIL: the update after the {stage} stage's last draw must still be suppressed (the request unconsumed, alpha 0), and only that one (alpha {alpha}).");

                    bool returnConsumed = PatchedCondensationUpdate(last + 2, ref increase, ref alpha, ref writes);
                    assert(returnConsumed && alpha == CondensationDt / 2f,
                        $"VCS-RETURN: two updates after the {stage} stage's last draw vanilla's request must flow again and raise the sprite by its own step {CondensationDt / 2f} (alpha {alpha}).");

                    bool ours = false;
                    bool rising = true;
                    int capFrame = -1;
                    float previous = alpha;
                    for (int frame = last + 3; frame <= last + 2 + 60; frame++)
                    {
                        ours |= VisorCondensationSuppression.ShouldSuppress(frame);
                        rising &= PatchedCondensationUpdate(frame, ref increase, ref alpha, ref writes) && alpha >= previous;
                        if (capFrame < 0 && alpha == CondensationCap)
                            capFrame = frame;
                        rising &= capFrame < 0 || alpha == CondensationCap;
                        previous = alpha;
                    }
                    assert(!ours && writes == 1,
                        $"VCS-RETURN: after the {stage} stage's tail no update may be suppressed and nothing of ours may write ({writes} writes).");
                    assert(rising && capFrame > last + 2 && capFrame <= last + 2 + 32,
                        $"VCS-RETURN: after the {stage} stage stops vanilla's own rise must reach the 0.27 cap within 33 updates of frame M + 2 and hold there (cap on frame {capFrame}).");
                }

                VisorCondensationSuppression.Reset();
                assert(VisorCondensationSuppression.Request(false, true) && !VisorCondensationSuppression.Request(false, false)
                    && !VisorCondensationSuppression.Request(true, true) && !VisorCondensationSuppression.Request(true, false),
                    "VCS-RULES: vanilla may consume a request only while not suppressing.");
                bool sprite = true;
                foreach (float value in new[] { 0f, 0.1f, CondensationCap })
                    sprite &= VisorCondensationSuppression.SpriteAlpha(false, value) == value
                        && VisorCondensationSuppression.SpriteAlpha(true, value) == 0f;
                assert(sprite, "VCS-RULES: the sprite keeps vanilla's alpha while not suppressing and is exactly 0 while suppressing.");

                VisorCondensationSuppression.Reset();
                bool plans = VisorCondensationSuppression.PlanDraw(10) && VisorCondensationSuppression.PlanDraw(10)
                    && !VisorCondensationSuppression.ShouldSuppress(10) && !VisorCondensationSuppression.ShouldSuppress(11)
                    && !VisorCondensationSuppression.PlanDraw(11) && !VisorCondensationSuppression.PlanDraw(11);
                VisorCondensationSuppression.Reset();
                assert(plans && VisorCondensationSuppression.PlanDraw(12),
                    "VCS-RULES: a plan repeated on its frame keeps its answer and is no stamp, a plan no draw followed turns the next one down on every call, and Reset re-arms it.");
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private static void CondensationSpriteHidesOnTheFirstDrawnFrame(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    VisorCondensationSuppression.Reset();
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;

                    // Vanilla is asked on every update and rises to its cap; the stage is due and first draws on frame 60 (N).
                    const int first = 60;
                    for (int frame = 1; frame < first; frame++)
                        CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
                    float shown = CondensationFrame(fog, first, true, true, ref increase, ref alpha, ref writes, out float updated);
                    assert(updated == CondensationCap && shown == 0f && writes == 1,
                        $"VCS-FIRST: on the frame the {stage} stage first draws, that frame's update must leave vanilla's 0.27 (no stamp yet) and the frame must render the sprite at exactly 0 after one write of ours (update {updated}, rendered {shown}, {writes} writes).");

                    bool held = true;
                    for (int frame = first + 1; frame <= first + 30; frame++)
                        held &= CondensationFrame(fog, frame, true, true, ref increase, ref alpha, ref writes, out _) == 0f;
                    assert(held && writes == 1,
                        $"VCS-FIRST: while the {stage} stage keeps drawing for 30 more frames each must render the sprite at exactly 0 with no further write of ours ({writes} writes).");
                }
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private static void CondensationPlanWithoutADrawHidesOneFrame(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    VisorCondensationSuppression.Reset();
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;

                    // Vanilla rises to its cap; from frame 60 (N) the stage is due every frame and does not draw.
                    const int first = 60;
                    for (int frame = 1; frame < first; frame++)
                        CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
                    float planned = CondensationFrame(fog, first, true, false, ref increase, ref alpha, ref writes, out _);
                    assert(planned == 0f && writes == 1,
                        $"VCS-PLAN: the frame the {stage} stage is first due to draw must render the sprite at exactly 0 though it does not draw (rendered {planned}, {writes} writes).");

                    // Still due, still no draw: the plan is broken, nothing hides, vanilla's own rise brings the sprite back.
                    const int last = first + 40;
                    float expected = 0f;
                    bool vanilla = true;
                    int capFrame = -1;
                    for (int frame = first + 1; frame <= last; frame++)
                    {
                        expected = CondensationClamp(expected + CondensationDt / 2f);
                        float shown = CondensationFrame(fog, frame, true, false, ref increase, ref alpha, ref writes, out _);
                        vanilla &= shown == expected;
                        if (capFrame < 0 && shown == CondensationCap)
                            capFrame = frame;
                    }
                    assert(vanilla && writes == 1 && alpha == CondensationCap && capFrame > first && capFrame <= first + 33,
                        $"VCS-PLAN: while the {stage} stage stays due without drawing no later frame may be hidden: the sprite must rise by vanilla's step back to 0.27 within 33 frames with our write count at one (cap on frame {capFrame}, {writes} writes).");

                    // A real draw, not hidden ahead after the broken plan; the update after it is hidden by the stamp.
                    int draw = last + 1;
                    float drawn = CondensationFrame(fog, draw, true, true, ref increase, ref alpha, ref writes, out _);
                    float tail = CondensationFrame(fog, draw + 1, false, false, ref increase, ref alpha, ref writes, out float tailUpdated);
                    assert(drawn == CondensationCap && tail == 0f && tailUpdated == 0f && writes == 2,
                        $"VCS-PLAN: after the broken plan the {stage} stage's next draw is not hidden ahead, and the update after it must hide the sprite by the stamp (draw {drawn}, next {tail}, {writes} writes).");

                    // The stage stops and vanilla's rise brings the sprite back; the plan is re-armed for a new first draw.
                    int again = draw + 42;
                    for (int frame = draw + 2; frame < again; frame++)
                        CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
                    float rearmed = CondensationFrame(fog, again, true, true, ref increase, ref alpha, ref writes, out float againUpdated);
                    assert(againUpdated == CondensationCap && rearmed == 0f && writes == 3,
                        $"VCS-PLAN: once a stage has drawn, the {stage} stage's next first draw from vanilla's 0.27 must render the sprite at exactly 0 on its own frame again (update {againUpdated}, rendered {rearmed}, {writes} writes).");

                    // From scratch up to vanilla's cap with a requester, frames 1 to N - 1 not selected.
                    void RaiseToCap()
                    {
                        VisorCondensationSuppression.Reset();
                        increase = true;
                        alpha = 0f;
                        writes = 0;
                        for (int frame = 1; frame < first; frame++)
                            CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
                    }

                    // The tail and a kept plan back to back: N draws, N + 1 is not selected (the stamp's tail), N + 2 is
                    // selected and does not draw (the plan of N was kept), N + 3 likewise (that plan is broken now).
                    RaiseToCap();
                    float gapDrawn = CondensationFrame(fog, first, true, true, ref increase, ref alpha, ref writes, out _);
                    bool gapTailSuppressed = VisorCondensationSuppression.ShouldSuppress(first + 1);
                    bool gapTailCleared = gapTailSuppressed && !VisorCondensationSuppression.Request(gapTailSuppressed, true);
                    float gapTail = CondensationFrame(fog, first + 1, false, false, ref increase, ref alpha, ref writes, out _);
                    float gapPlan = CondensationFrame(fog, first + 2, true, false, ref increase, ref alpha, ref writes, out float gapPlanUpdated);
                    assert(gapDrawn == 0f && gapTailCleared && gapTail == 0f && gapPlanUpdated > 0f && gapPlan == 0f && writes == 2,
                        $"VCS-PLAN: when the {stage} stage draws on N, is not selected on N + 1 and is selected without drawing on N + 2, N + 1 must render 0 by the stamp's tail with the request cleared and N + 2 render 0 by the kept plan over vanilla's step (N {gapDrawn}, N + 1 {gapTail}, N + 2 update {gapPlanUpdated} rendered {gapPlan}, {writes} writes).");

                    float gapOpen = CondensationFrame(fog, first + 3, true, false, ref increase, ref alpha, ref writes, out _);
                    assert(gapOpen == CondensationDt / 2f && writes == 2,
                        $"VCS-PLAN: two hidden updates without a draw are the most: N + 3, the {stage} stage selected and not drawing again, must render vanilla's rising step {CondensationDt / 2f} (rendered {gapOpen}, {writes} writes).");

                    float rise = gapOpen;
                    bool rising = true;
                    for (int frame = first + 4; frame <= first + 40; frame++)
                    {
                        rise = CondensationClamp(rise + CondensationDt / 2f);
                        rising &= CondensationFrame(fog, frame, true, false, ref increase, ref alpha, ref writes, out _) == rise;
                    }
                    assert(rising && alpha == CondensationCap && writes == 2,
                        $"VCS-PLAN: after N + 3, with the {stage} stage still selected and not drawing, vanilla's rise must continue to 0.27 with no further write of ours (alpha {alpha}, {writes} writes).");

                    // The healthy gap: N draws, N + 1 is not selected, N + 2 is selected and draws. The tail is over by
                    // N + 2's update, so vanilla raises the sprite there; the plan is what keeps that frame at 0.
                    RaiseToCap();
                    CondensationFrame(fog, first, true, true, ref increase, ref alpha, ref writes, out _);
                    CondensationFrame(fog, first + 1, false, false, ref increase, ref alpha, ref writes, out _);
                    float healthy = CondensationFrame(fog, first + 2, true, true, ref increase, ref alpha, ref writes, out float healthyUpdated);
                    assert(healthyUpdated > 0f && healthy == 0f && writes == 2,
                        $"VCS-PLAN: when the {stage} stage draws on N, is not selected on N + 1 and draws again on N + 2, N + 2 must render exactly 0 though vanilla raised the sprite on its update (update {healthyUpdated}, rendered {healthy}, {writes} writes).");
                }
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private static void CondensationPlanResetsWithTheStages(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;
                    const int first = 60;

                    // From scratch up to vanilla's cap with a requester, frames 1 to N - 1 not selected.
                    void RaiseToCap()
                    {
                        VisorCondensationSuppression.Reset();
                        increase = true;
                        alpha = 0f;
                        writes = 0;
                        for (int frame = 1; frame < first; frame++)
                            CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
                    }

                    // A broken plan: due on N without drawing (hidden once), due on N + 1 without drawing (not hidden).
                    RaiseToCap();
                    float planned = CondensationFrame(fog, first, true, false, ref increase, ref alpha, ref writes, out _);
                    float broken = CondensationFrame(fog, first + 1, true, false, ref increase, ref alpha, ref writes, out _);
                    assert(planned == 0f && broken > 0f && broken == CondensationDt / 2f && writes == 1,
                        $"VCS-RESET: before the reset the {stage} stage's plan must be broken: due on N without drawing it renders 0, due on N + 1 without drawing it renders vanilla's step (N {planned}, N + 1 {broken}, {writes} writes).");

                    // Still due without drawing while vanilla's rise brings the sprite back to its cap; then what a round or
                    // session reset does to the plan (ResetPlan, called here directly) and the stage's first draw on frame M.
                    for (int frame = first + 2; frame <= first + 40; frame++)
                        CondensationFrame(fog, frame, true, false, ref increase, ref alpha, ref writes, out _);
                    float before = alpha;
                    VisorCondensationSuppression.ResetPlan();
                    float shown = CondensationFrame(fog, first + 41, true, true, ref increase, ref alpha, ref writes, out float updated);
                    assert(before == CondensationCap && updated == CondensationCap && shown == 0f && writes == 2,
                        $"VCS-RESET: after a broken plan and a round or session reset the {stage} stage's first draw must render the sprite at exactly 0 on its own frame (before the reset {before}, update {updated}, rendered {shown}, {writes} writes).");

                    // The reset keeps the stamps: draw on N, reset, and the update of N + 1 (not selected) is still the tail.
                    RaiseToCap();
                    float drawn = CondensationFrame(fog, first, true, true, ref increase, ref alpha, ref writes, out _);
                    VisorCondensationSuppression.ResetPlan();
                    bool tailSuppressed = VisorCondensationSuppression.ShouldSuppress(first + 1);
                    bool tailCleared = tailSuppressed && !VisorCondensationSuppression.Request(tailSuppressed, true);
                    float tail = CondensationFrame(fog, first + 1, false, false, ref increase, ref alpha, ref writes, out _);
                    assert(drawn == 0f && tailCleared && tail == 0f && writes == 1,
                        $"VCS-RESET: a round or session reset must keep the {stage} stage's stamp: the update after its draw on N must still be suppressed with the request cleared and render 0 (suppressed {tailSuppressed}, rendered {tail}, {writes} writes).");
                }
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private static void CondensationRoundResetClearsThePlan(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;
                    const int first = 60;

                    // A broken plan, then the round reset with three stages, the second one throwing; the first draw on M.
                    BreakCondensationPlan(fog, first, ref increase, ref alpha, ref writes, out float planned, out float broken);
                    float before = alpha;
                    var thrown = new InvalidOperationException("VCS-ROUND-RESET: stage 1 reset");
                    string order = string.Empty;
                    int failures = 0;
                    int failedIndex = -1;
                    Exception failedWith = null;
                    VisorStageResets.Round(
                        3,
                        i =>
                        {
                            order += i;
                            if (i == 1)
                                throw thrown;
                        },
                        (i, e) =>
                        {
                            failures++;
                            failedIndex = i;
                            failedWith = e;
                        });
                    float shown = CondensationFrame(fog, first + 41, true, true, ref increase, ref alpha, ref writes, out float updated);
                    assert(planned == 0f && broken > 0f && broken == CondensationDt / 2f && before == CondensationCap
                        && updated == CondensationCap && shown == 0f && writes == 2,
                        $"VCS-ROUND-RESET: after a broken plan the round reset (revive, ship leave) must clear the plan so the {stage} stage's first draw renders the sprite at exactly 0 on its own frame (N {planned}, N + 1 {broken}, before the reset {before}, update {updated}, rendered {shown}, {writes} writes).");
                    assert(order == "012",
                        $"VCS-ROUND-RESET: the round reset must reset every stage once, in order, past a stage reset that throws ({stage} pass, order {order}).");
                    assert(failures == 1 && failedIndex == 1 && ReferenceEquals(failedWith, thrown),
                        $"VCS-ROUND-RESET: the stage reset that throws must be reported once, with its own index and exception ({stage} pass, {failures} reports, index {failedIndex}).");

                    // The plan first: stage 0 throws and its failure escapes the reset, so nothing after the first stage
                    // reset runs; the plan must already be clear.
                    BreakCondensationPlan(fog, first, ref increase, ref alpha, ref writes, out _, out _);
                    var escaping = new InvalidOperationException("VCS-ROUND-RESET: stage 0 reset");
                    string escapedOrder = string.Empty;
                    Exception escaped = null;
                    try
                    {
                        VisorStageResets.Round(
                            3,
                            i =>
                            {
                                escapedOrder += i;
                                if (i == 0)
                                    throw escaping;
                            },
                            (i, e) => throw e);
                    }
                    catch (InvalidOperationException e)
                    {
                        escaped = e;
                    }

                    float firstShown = CondensationFrame(fog, first + 41, true, true, ref increase, ref alpha, ref writes, out float firstUpdated);
                    assert(ReferenceEquals(escaped, escaping) && escapedOrder == "0" && firstUpdated == CondensationCap && firstShown == 0f && writes == 2,
                        $"VCS-ROUND-RESET: the round reset must clear the plan before the first stage resets: with stage 0 throwing and its failure escaping, the {stage} stage's first draw must still render the sprite at exactly 0 (escaped {escaped != null}, order {escapedOrder}, update {firstUpdated}, rendered {firstShown}, {writes} writes).");
                }
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        private static void CondensationSessionResetClearsThePlan(Action<bool, string> assert)
        {
            try
            {
                foreach (bool fog in new[] { true, false })
                {
                    string stage = fog ? "fog" : "rain";
                    bool increase = true;
                    float alpha = 0f;
                    int writes = 0;
                    const int first = 60;

                    // A broken plan, then the session reset with three stages and a release; the first draw on M.
                    BreakCondensationPlan(fog, first, ref increase, ref alpha, ref writes, out float planned, out float broken);
                    float before = alpha;
                    string order = string.Empty;
                    string atRelease = null;
                    int releases = 0;
                    int failures = 0;
                    VisorStageResets.Session(
                        3,
                        i => order += i,
                        (i, e) => failures++,
                        () =>
                        {
                            releases++;
                            atRelease = order;
                        });
                    float shown = CondensationFrame(fog, first + 41, true, true, ref increase, ref alpha, ref writes, out float updated);
                    assert(planned == 0f && broken > 0f && broken == CondensationDt / 2f && before == CondensationCap
                        && updated == CondensationCap && shown == 0f && writes == 2,
                        $"VCS-SESSION-RESET: after a broken plan the session reset (disconnect) must clear the plan so the {stage} stage's first draw renders the sprite at exactly 0 on its own frame (N {planned}, N + 1 {broken}, before the reset {before}, update {updated}, rendered {shown}, {writes} writes).");
                    assert(order == "012" && atRelease == "012" && releases == 1 && failures == 0,
                        $"VCS-SESSION-RESET: the session reset must reset every stage once, in order, before it releases the session, and release it once ({stage} pass, order {order}, at release {atRelease ?? "never"}, {releases} releases, {failures} failures).");
                }
            }
            finally
            {
                VisorCondensationSuppression.Reset();
            }
        }

        // The stage's composite on frame, after that frame's update.
        private static void MarkCondensationStageDrawn(bool fog, int frame)
        {
            if (fog)
                VisorCondensationSuppression.MarkFogDrawn(frame);
            else
                VisorCondensationSuppression.MarkRainDrawn(frame);
        }

        // One frame in production order: the HUD update (PatchedCondensationUpdate; updated is the alpha it left), the
        // host's tick, which on a frame the stage is due to draw asks PlanDraw and hides the sprite before the frame
        // renders (a write only on a change), the alpha the frame renders with (returned), then the stage's stamp when
        // it draws.
        private static float CondensationFrame(
            bool fog, int frame, bool due, bool draws, ref bool increase, ref float alpha, ref int writes, out float updated)
        {
            PatchedCondensationUpdate(frame, ref increase, ref alpha, ref writes);
            updated = alpha;
            if (due && VisorCondensationSuppression.PlanDraw(frame))
            {
                float hidden = VisorCondensationSuppression.SpriteAlpha(true, alpha);
                if (hidden != alpha)
                {
                    alpha = hidden;
                    writes++;
                }
            }

            float rendered = alpha;
            if (draws)
                MarkCondensationStageDrawn(fog, frame);
            return rendered;
        }

        // From scratch: vanilla raised to its cap with a requester (frames 1 to N - 1 not selected), then a broken plan
        // (due on N without drawing, planned is what N rendered; due on N + 1 without drawing, broken is what it
        // rendered), then still due without drawing through N + 40 while vanilla's rise brings the sprite back to its cap.
        private static void BreakCondensationPlan(
            bool fog, int first, ref bool increase, ref float alpha, ref int writes, out float planned, out float broken)
        {
            VisorCondensationSuppression.Reset();
            increase = true;
            alpha = 0f;
            writes = 0;
            for (int frame = 1; frame < first; frame++)
                CondensationFrame(fog, frame, false, false, ref increase, ref alpha, ref writes, out _);
            planned = CondensationFrame(fog, first, true, false, ref increase, ref alpha, ref writes, out _);
            broken = CondensationFrame(fog, first + 1, true, false, ref increase, ref alpha, ref writes, out _);
            for (int frame = first + 2; frame <= first + 40; frame++)
                CondensationFrame(fog, frame, true, false, ref increase, ref alpha, ref writes, out _);
        }

        // One HUD update the way VisorCondensationPatch runs it: the prefix's request, vanilla's step, the postfix's
        // alpha (a write only on a change), then the requester (a valve, the look-up rule) asking for the next update.
        // Returns whether vanilla consumed a request this update.
        private static bool PatchedCondensationUpdate(int frame, ref bool increase, ref float alpha, ref int writes)
        {
            bool suppress = VisorCondensationSuppression.ShouldSuppress(frame);
            if (suppress)
                increase = VisorCondensationSuppression.Request(true, increase);
            bool consumed = VanillaCondensationStep(ref increase, ref alpha, CondensationDt);
            float shown = VisorCondensationSuppression.SpriteAlpha(suppress, alpha);
            if (shown != alpha)
            {
                alpha = shown;
                writes++;
            }

            increase = true;
            return consumed;
        }

        // Vanilla's HUDManager.HelmetCondensationDrops without its look-up rule, which the caller models by setting the
        // flag afterwards. Returns whether the rise branch consumed the request.
        private static bool VanillaCondensationStep(ref bool increase, ref float alpha, float deltaTime)
        {
            if (!increase)
            {
                if (alpha > 0f)
                    alpha = CondensationClamp(alpha - deltaTime / 2f);
                return false;
            }

            if (alpha < 1f)
                alpha = CondensationClamp(alpha + deltaTime / 2f);
            increase = false;
            return true;
        }

        // Mathf.Clamp(value, 0f, 0.27f).
        private static float CondensationClamp(float value) =>
            value < 0f ? 0f : value > CondensationCap ? CondensationCap : value;
    }
}
