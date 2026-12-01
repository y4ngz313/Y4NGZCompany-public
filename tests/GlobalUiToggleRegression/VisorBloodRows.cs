using System;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1789, #1882 (R6-B): which hits leave visor blood and how strong, the events and the maps and runs they place, the
    /// arrival front, the stamp cap, the wear, the age step, rain, the creature colour and its share, the CPU twins of the
    /// paint and composite passes, when the blood is active, the wipe, and the visor blood row's default.
    /// </summary>
    internal static class VisorBloodRows
    {
        private static readonly CauseOfDeath[] BloodCauses =
        {
            CauseOfDeath.Mauling,
            CauseOfDeath.Stabbing,
            CauseOfDeath.Scratching,
            CauseOfDeath.Bludgeoning,
            CauseOfDeath.Gunshots,
            CauseOfDeath.Snipping,
        };

        private const float Frame = 1f / 60f;
        private const float Aspect = 860f / 520f; // the game's stock visor frame
        private const float TwoPi = 2f * (float)Math.PI;
        private const float HalfPi = (float)Math.PI / 2f;
        private const float Tolerance = 0.0001f;

        // Fixture: the key light the composite rows were worked out under (pv:1061), unit, screen space (x right, y up,
        // z toward the eye).
        private const float KeyX = -0.4472136f;
        private const float KeyY = 0.5366563f;
        private const float KeyZ = 0.7155418f;

        internal static void Run(Action<bool, string> assert)
        {
            OnlyMeleeAndGunshotCausesLeaveBlood(assert);
            SplatStrengthScalesWithPositiveDamageAndCaps(assert);
            RowOffLeavesEveryQualifyingHitUnchanged(assert);
            TheFrontArrivesAndTheMapIsHeld(assert);
            TheGlassLetsLightThroughByThickness(assert);
            OwnHitsPlaceOneMapByStrength(assert);
            RunsStartFromTheMapAndFallToRest(assert);
            BloodWearsAwayAsPvStepsIt(assert);
            TheAgeStepKeepsTimeAtAnyRate(assert);
            NeverMoreThanTwelveStamps(assert);
            NothingIsReadFromOutsideTheCanvas(assert);
            RainWashesAndCarriesBlood(assert);
            GorePlacesMapsByNearness(assert);
            TintsBecomeCreatureOptics(assert);
            TheCreatureShareFollowsTheBlood(assert);
            StampsLandWhereTheHelmetIs(assert);
            ActiveWhileBloodCanShow(assert);
            WipeEmptiesEverythingAndAsksForAClear(assert);
            StaleGapIsOnlyAboveTheLimit(assert);
            TheKeyIsOnInAFreshConfig(assert);
        }

        private static void OnlyMeleeAndGunshotCausesLeaveBlood(Action<bool, string> assert)
        {
            foreach (CauseOfDeath cause in Enum.GetValues(typeof(CauseOfDeath)))
                assert(VisorBloodModel.IsBloodCause(cause) == (Array.IndexOf(BloodCauses, cause) >= 0),
                    $"VB-CAUSE: {cause} qualifies only for Mauling, Stabbing, Scratching, Bludgeoning, Gunshots or Snipping.");

            assert(!VisorBloodModel.IsQualifyingHit(true, 40, CauseOfDeath.Gravity),
                "VB-CAUSE: falling must not put blood on a clear visor.");
            assert(!VisorBloodModel.IsQualifyingHit(true, 40, CauseOfDeath.Drowning),
                "VB-CAUSE: drowning must not put blood on a clear visor.");
            assert(!VisorBloodModel.IsQualifyingHit(true, 40, CauseOfDeath.Blast),
                "VB-CAUSE: a blast must not put blood on a clear visor.");
            foreach (CauseOfDeath cause in BloodCauses)
            {
                assert(VisorBloodModel.IsQualifyingHit(true, 40, cause),
                    $"VB-CAUSE: a qualifying {cause} hit must put blood on a clear visor.");
                assert(!VisorBloodModel.IsQualifyingHit(true, 0, cause) && !VisorBloodModel.IsQualifyingHit(true, -5, cause),
                    $"VB-CAUSE: a {cause} hit that does no damage must leave no blood.");
            }
        }

        private static void SplatStrengthScalesWithPositiveDamageAndCaps(Action<bool, string> assert)
        {
            assert(VisorBloodModel.SplatStrength(0) == 0f && VisorBloodModel.SplatStrength(-40) == 0f,
                "VB-STRENGTH: zero or negative damage must add no blood.");
            assert(VisorBloodModel.SplatStrength(1) >= VisorBloodModel.MinStrength,
                "VB-STRENGTH: even one point of qualifying damage must leave the minimum visible splat.");
            assert(Math.Abs(VisorBloodModel.SplatStrength(25) - 0.675f) < 0.000001f,
                "VB-STRENGTH: damage below the full-strength threshold must scale the splat rather than jump to full blood.");

            float previous = 0f;
            for (int damage = 1; damage <= 200; damage++)
            {
                float strength = VisorBloodModel.SplatStrength(damage);
                assert(strength >= previous && strength <= 1f,
                    $"VB-STRENGTH: damage {damage} must not weaken the splat or exceed full strength.");
                if (damage >= VisorBloodModel.FullStrengthDamage)
                    assert(strength == 1f,
                        $"VB-STRENGTH: damage {damage} at or above the full-strength threshold must reach exactly one.");
                previous = strength;
            }
        }

        private static void RowOffLeavesEveryQualifyingHitUnchanged(Action<bool, string> assert)
        {
            int[] damages = { 1, 40, 200 };
            foreach (CauseOfDeath cause in BloodCauses)
            foreach (int damage in damages)
                assert(!VisorBloodModel.IsQualifyingHit(false, damage, cause),
                    $"VB-ROWOFF: row off must leave no blood for {damage} damage from {cause}.");
        }

        private static void TheFrontArrivesAndTheMapIsHeld(Action<bool, string> assert)
        {
            const float spread = 0.33f;
            assert(VisorBloodModel.Front(0f, spread) == 0f && VisorBloodModel.Front(-1f, spread) == 0f
                && VisorBloodModel.Front(float.NaN, spread) == 0f,
                "VB3-ARRIVE: the front must be 0 until the map sets off (age 0, negative or NaN).");
            assert(Math.Abs(VisorBloodModel.Front(spread, spread) - 1.14f) < Tolerance && Math.Abs(VisorBloodModel.Front(5f, spread) - 1.14f) < Tolerance,
                "VB3-ARRIVE: the front must reach 1.14 (order 1 plus the 0.14 soft width) at the spread time and stay there.");
            foreach (float t in new[] { 0.1f, 0.25f, 0.5f, 0.9f })
            {
                float expected = 1.14f * (float)Math.Pow(t, 0.85);
                float front = VisorBloodModel.Front(t * spread, spread);
                assert(Math.Abs(front - expected) < Tolerance,
                    $"VB3-ARRIVE: at {t} of the spread time the front must be 1.14 t^0.85 = {expected}, got {front}.");
            }

            float previous = 0f;
            for (int ms = 1; ms <= 500; ms++)
            {
                float front = VisorBloodModel.Front(ms / 1000f, spread);
                assert(ms <= 330 ? front > previous : front == previous,
                    $"VB3-ARRIVE: the front must rise every millisecond up to the spread time and hold after it ({ms} ms: {previous} to {front}).");
                previous = front;
            }

            assert(VisorBloodModel.Front(0.001f, 0f) == VisorBloodModel.FrontEnd,
                "VB3-ARRIVE: a map with no spread time must arrive at once.");

            assert(VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 0.5f, 1f) == 0f && VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 0.4f, 1f) == 0f,
                "VB3-ARRIVE: a texel must hold no blood until the front reaches its order.");
            assert(Math.Abs(VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 0.57f, 1f) - 0.36f) < Tolerance
                && Math.Abs(VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 0.64f, 1f) - 0.72f) < Tolerance
                && Math.Abs(VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 1.14f, 1f) - 0.72f) < Tolerance,
                "VB3-ARRIVE: a texel must fill to thickness x strength over 0.14 of order past the front, half way at 0.07.");
            assert(VisorBloodModel.MapAmount(0.8f, 0.5f, 0.9f, 1.14f, 0f) == 0f,
                "VB3-ARRIVE: a texel off the map must get nothing from it.");
            assert(Math.Abs(VisorBloodModel.MapAmount(1f, 1f, 1f, VisorBloodModel.Front(spread, spread), 1f) - 1f) < Tolerance,
                "VB3-ARRIVE: the last texel to fill (order 1) must be full at the spread time.");

            assert(VisorBloodModel.MapHeld(0.34f, 0.35f, spread) && !VisorBloodModel.MapHeld(0.36f, 0.37f, spread),
                "VB3-ARRIVE: a map must be painted until 1/30 s past its spread time and no longer.");
            assert(VisorBloodModel.MapHeld(0.3f, 0.4f, spread),
                "VB3-ARRIVE: a slow frame that crosses the spread time must still paint the full front.");

            foreach (int fps in new[] { 10, 30, 60 })
            {
                var sim = new VisorBloodSimModel(7);
                sim.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, VisorBloodModel.MinStrength, 0f));
                float dt = 1f / fps;
                int stamped = 0;
                int full = 0;
                float lastFront = 0f;
                for (int frame = 0; frame < fps; frame++)
                {
                    sim.Step(dt, 0f, Aspect, 0f, 0f, 1f);
                    for (int i = 0; i < sim.StampCount; i++)
                    {
                        VisorBloodStamp stamp = sim.GetStamp(i);
                        if (stamp.Kind != VisorBloodStamp.KindMap)
                            continue;
                        stamped++;
                        lastFront = stamp.Bw;
                        if (stamp.Bw >= VisorBloodModel.FrontEnd)
                            full++;
                    }
                }

                assert(stamped > 0 && lastFront == VisorBloodModel.FrontEnd,
                    $"VB3-ARRIVE: at {fps} frames a second the map's last stamp must carry the full front, got {lastFront} after {stamped} stamps.");
                if (fps == 60)
                    assert(stamped == 21 && full == 2,
                        $"VB3-ARRIVE: at 60 a second a 0.33 s map must be painted on 21 frames, the last two at the full front, as pv's two steps (got {stamped} and {full}).");
            }
        }

        private static void TheGlassLetsLightThroughByThickness(Action<bool, string> assert)
        {
            VisorBloodOptics human = VisorBloodColourModel.Human;
            var clear = VisorBloodTexel.Cleared;
            VisorBloodModel.Composite(in clear, 0.3f, -0.2f, 0f, 0.25f, 0.5f, 0.75f, in human, KeyX, KeyY, KeyZ, out float r0, out float g0, out float b0);
            assert(r0 == 0.25f && g0 == 0.5f && b0 == 0.75f,
                "VB3-GLASS: glass with no blood must return the frame exactly.");

            var thin = new VisorBloodTexel(0.05f, 0f, 0f, 0f);
            var thick = new VisorBloodTexel(1f, 0f, 0f, 0f);
            float thinRed = Passed(thin, 0);
            float thinGreen = Passed(thin, 1);
            float thickRed = Passed(thick, 0);
            assert(thinRed > 0.8f && thinGreen < thinRed,
                $"VB3-GLASS: thin blood (0.05) must let more than 80 % of red through and less of green (red {thinRed}, green {thinGreen}).");
            assert(thickRed < 0.15f,
                $"VB3-GLASS: thick blood (1.0) must let less than 15 % of red through, got {thickRed}: opacity follows thickness, no fixed tint.");

            VisorBloodModel.Composite(in thick, 0f, 0f, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out float thickR, out float thickG, out _);
            VisorBloodModel.Composite(in thin, 0f, 0f, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out float thinR, out _, out _);
            assert(thickR > 0.02f && thickR > 10f * thickG && thinR < thickR,
                $"VB3-GLASS: over black, thick blood must show its own dark red body and thin blood less of it (thick {thickR}/{thickG}, thin {thinR}).");

            var dry = new VisorBloodTexel(1f, VisorBloodModel.AgeCap, 0f, 0f);
            VisorBloodModel.Composite(in dry, 0f, 0f, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out float dryR, out float dryG, out _);
            assert(dryR < thickR && dryG / dryR > thickG / thickR,
                $"VB3-GLASS: over black, dry blood must be darker and browner than fresh blood (dry {dryR}/{dryG}, fresh {thickR}/{thickG}).");

            // A slope whose highlight normal points along the halfway vector: the brightest glint.
            VisorBloodModel.Halfway(KeyX, KeyY, KeyZ, out float hx, out float hy, out float hz);
            float gx = -hx / (VisorBloodModel.NormalGain * hz);
            float gy = -hy / (VisorBloodModel.NormalGain * hz);
            VisorBloodModel.Composite(in thick, gx, gy, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out float litR, out float litG, out float litB);
            VisorBloodModel.Composite(in thick, 0f, 0f, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out _, out _, out float flatB);
            assert(litR - thickR > 0.1f && litG - thickG > 0.1f && litB - flatB > 0.1f,
                $"VB3-GLASS: wet blood sloped toward the key light must glint ({litR - thickR}, {litG - thickG}, {litB - flatB}).");
            VisorBloodModel.Composite(in dry, gx, gy, 0f, 0f, 0f, 0f, in human, KeyX, KeyY, KeyZ, out float dryLitR, out _, out _);
            assert(Math.Abs(dryLitR - dryR) < 0.000001f,
                $"VB3-GLASS: dry blood must not glint ({dryLitR} against {dryR}).");

            float apart = Passed(new VisorBloodTexel(0.3f, 0f, 0f, 0f), 0);
            float shared = Passed(new VisorBloodTexel(0.3f, 0f, 0f, 0.5f), 0);
            float creature = Passed(new VisorBloodTexel(0.3f, 0f, 0f, 1f), 0);
            assert(shared < apart && Math.Abs(creature - apart) < 0.000001f,
                $"VB3-GLASS: where two colours share a pixel half and half the blood must be darker than either alone (shared {shared}, apart {apart}, creature {creature}).");

            VisorBloodModel.Composite(in thick, 0.02f, 0.01f, 1f, 0.3f, 0.6f, 0.9f, in human, KeyX, KeyY, KeyZ, out float rimR, out float rimG, out float rimB);
            assert(rimR == 0.3f && rimG == 0.6f && rimB == 0.9f,
                "VB3-GLASS: under a full rim the frame must show exactly.");
            VisorBloodModel.Composite(in thick, 0.02f, 0.01f, 0f, 0.3f, 0.6f, 0.9f, in human, KeyX, KeyY, KeyZ, out float openR, out _, out _);
            VisorBloodModel.Composite(in thick, 0.02f, 0.01f, 0.5f, 0.3f, 0.6f, 0.9f, in human, KeyX, KeyY, KeyZ, out float halfR, out _, out _);
            assert(Math.Abs(halfR - (0.3f + openR) * 0.5f) < 0.000001f,
                "VB3-GLASS: under half the rim the pixel must be half way between the frame and the blood.");

            VisorBloodModel.BendOffset(0.5f, -0.2f, 1f, 1f, out float ox, out float oy);
            assert(Math.Abs(ox - 0.0175f) < 0.000001f && Math.Abs(oy + 0.007f) < 0.000001f,
                $"VB3-GLASS: wet blood must bend the frame by 0.035 x its slope, got ({ox}, {oy}).");
            VisorBloodModel.BendOffset(10f, -10f, 1f, 1f, out ox, out oy);
            assert(ox == VisorBloodModel.Distortion && oy == -VisorBloodModel.Distortion,
                "VB3-GLASS: the bend must never pass 0.035 frame heights on either axis.");
            VisorBloodModel.BendOffset(0.5f, -0.2f, 1f, 0f, out ox, out oy);
            VisorBloodModel.BendOffset(0.5f, -0.2f, 0f, 1f, out float dx, out float dy);
            assert(ox == 0f && oy == 0f && dx == 0f && dy == 0f,
                "VB3-GLASS: under a full rim, or on dry blood, the frame must not bend.");

            VisorBloodModel.Slope(0.2f, 0.6f, 0.1f, 0.3f, VisorBloodModel.SlopeGain(520f), out float sx, out float sy);
            VisorBloodModel.Slope(0.2f, 0.6f, 0.1f, 0.3f, VisorBloodModel.SlopeGain(1040f), out float sx2, out float sy2);
            assert(Math.Abs(sx - 0.4f) < Tolerance && Math.Abs(sy - 0.2f) < Tolerance && Math.Abs(sx2 - 0.8f) < Tolerance && Math.Abs(sy2 - 0.4f) < Tolerance,
                $"VB3-GLASS: the slope must point right and up toward thicker blood and scale with the frame height over 520 ({sx}, {sy}; {sx2}, {sy2}).");

            // How wet and how dry blood looks follows its age past its own thickness's share (pv:1242-1243): wet through
            // 0.4 s + 2.5 s per unit thickness and matte 1.6 s later; dry from 0.8 s + 3 s per unit thickness, fully 2 s later.
            foreach (float thickness in new[] { 0.2f, 0.6f, 1f })
            {
                float hold = VisorBloodModel.WetHoldSeconds + VisorBloodModel.WetPerThicknessSeconds * thickness;
                float wetFresh = VisorBloodModel.Wetness(new VisorBloodTexel(thickness, 0f, 0f, 0f));
                float wetHeld = VisorBloodModel.Wetness(new VisorBloodTexel(thickness, hold - 0.01f, 0f, 0f));
                float wetHalf = VisorBloodModel.Wetness(new VisorBloodTexel(thickness, hold + 0.8f, 0f, 0f));
                float wetGone = VisorBloodModel.Wetness(new VisorBloodTexel(thickness, hold + 1.61f, 0f, 0f));
                assert(wetFresh == 1f && wetHeld == 1f && Math.Abs(wetHalf - 0.5f) < Tolerance && wetGone == 0f,
                    $"VB3-GLASS: blood {thickness} thick must stay fully wet through {hold} s (0.4 s + 2.5 s per unit thickness), be half wet 0.8 s later and matte 1.6 s later (got {wetFresh}, {wetHeld}, {wetHalf}, {wetGone}).");
                bool wetFalls = true;
                float wetBefore = 1f;
                for (int ms = 0; ms <= (int)((hold + 2f) * 1000f); ms += 10)
                {
                    float value = VisorBloodModel.Wetness(new VisorBloodTexel(thickness, ms / 1000f, 0f, 0f));
                    wetFalls &= value <= wetBefore && value >= 0f;
                    wetBefore = value;
                }

                assert(wetFalls,
                    $"VB3-GLASS: blood {thickness} thick must only lose wetness as it ages, never below 0.");

                float start = VisorBloodModel.DryStartSeconds + VisorBloodModel.DryPerThicknessSeconds * thickness;
                float dryFresh = VisorBloodModel.Dryness(new VisorBloodTexel(thickness, 0f, 0f, 0f));
                float dryBefore = VisorBloodModel.Dryness(new VisorBloodTexel(thickness, start - 0.01f, 0f, 0f));
                float dryHalf = VisorBloodModel.Dryness(new VisorBloodTexel(thickness, start + 1f, 0f, 0f));
                float dryFull = VisorBloodModel.Dryness(new VisorBloodTexel(thickness, start + 2.01f, 0f, 0f));
                assert(dryFresh == 0f && dryBefore == 0f && Math.Abs(dryHalf - 0.5f) < Tolerance && dryFull == 1f,
                    $"VB3-GLASS: blood {thickness} thick must not dry at all before {start} s (0.8 s + 3 s per unit thickness), be half dry 1 s later and fully dry 2 s later (got {dryFresh}, {dryBefore}, {dryHalf}, {dryFull}).");
                bool dryRises = true;
                float dryLast = 0f;
                for (int ms = 0; ms <= (int)((start + 2.5f) * 1000f); ms += 10)
                {
                    float value = VisorBloodModel.Dryness(new VisorBloodTexel(thickness, ms / 1000f, 0f, 0f));
                    dryRises &= value >= dryLast && value <= 1f;
                    dryLast = value;
                }

                assert(dryRises,
                    $"VB3-GLASS: blood {thickness} thick must only grow drier as it ages, never past fully dry.");
            }

            bool beadWet = true;
            foreach (float age in new[] { 0f, 3f, 10f, VisorBloodModel.AgeCap })
            foreach (float thickness in new[] { 0f, 0.5f, 1f })
            {
                var beaded = new VisorBloodTexel(thickness, age, 0.01f, 0f);
                beadWet &= VisorBloodModel.Wetness(beaded) == 1f && VisorBloodModel.Dryness(beaded) == 0f;
            }

            var notLive = new VisorBloodTexel(0.5f, VisorBloodModel.AgeCap, VisorBloodModel.LiveFloor, 0f);
            assert(beadWet && VisorBloodModel.Wetness(notLive) == 0f && VisorBloodModel.Dryness(notLive) == 1f,
                "VB3-GLASS: a texel with a live bead (above 0.001) must be fully wet and not dry at all, whatever its age or thickness; a bead of 0.001 is not live.");

            // Two pixels worked by hand from the mock's composite (preview-visor.py:1239-1270): human blood over mid-grey
            // (0.5, 0.5, 0.5), no rim. The grey's luminance is 0.5, so the body is lit by 0.30 + 0.30 x 0.5 = 0.45.
            // Thin film, thickness 0.1 at age 0, slope (0.2, 0): wet 1 and dry 0; edge 1 + 0.2 x saturate(0.2 x 2) = 1.08;
            // depth 0.1 x 4.2 x 1.08 = 0.4536; through exp(-0.4536 x (0.55, 2.6, 2.9)) = (0.7792059, 0.3074755, 0.2683562);
            // shown (1 - exp(-0.1 x 2.2)) x (1 - 0.55 x smoothstep(0.45, 1, 0.1)) = 0.1974812 x (1 - 0) = 0.1974812; the glint,
            // n.h 0.8256134 to the 220th, is 1.1e-19. Out = 0.5 x through + (0.30, 0.012, 0.010) x 0.45 x 0.1974812
            // = (0.4162629, 0.1548041, 0.1350668).
            VisorBloodModel.Composite(new VisorBloodTexel(0.1f, 0f, 0f, 0f), 0.2f, 0f, 0f, 0.5f, 0.5f, 0.5f, in human, KeyX, KeyY, KeyZ,
                out float filmR, out float filmG, out float filmB);
            assert(Math.Abs(filmR - 0.4162629f) < 0.00001f && Math.Abs(filmG - 0.1548041f) < 0.00001f && Math.Abs(filmB - 0.1350668f) < 0.00001f,
                $"VB3-GLASS: a fresh film 0.1 thick on a slope of 0.2 over mid-grey must composite to the mock's (0.4162629, 0.1548041, 0.1350668), got ({filmR}, {filmG}, {filmB}).");

            // Deep pool, thickness 0.8 at age 4.2, slope (0.15, 0.2): 4.2 - 2.5 x 0.8 = 2.2 is past 0.4 + 1.6, so wet 0 and no
            // glint; dry smoothstep(0.8, 2.8, 4.2 - 3 x 0.8 = 1.8) = 0.5; slope 0.25, so edge 1 + 0.2 x saturate(0.5) = 1.1;
            // depth 0.8 x 4.2 x (1 + 0.9 x 0.5) x 1.1 = 5.3592; through exp(-5.3592 x (0.55, 2.6, 2.9))
            // = (0.0524676, 8.9e-7, 1.8e-7); smoothstep(0.45, 1, 0.8) = 0.6994741, so shown (1 - exp(-0.8 x 2.2))
            // x (1 - 0.55 x 0.6994741) = 0.8279551 x 0.6152892 = 0.5094319; body (0.30, 0.012, 0.010) x (1 + ((1.0, 1.9, 1.3) x 0.45 - 1) x 0.5)
            // = (0.2175, 0.01113, 0.007925). Out = 0.5 x through + body x 0.45 x 0.5094319 = (0.0760944, 0.0025519, 0.0018169).
            VisorBloodModel.Composite(new VisorBloodTexel(0.8f, 4.2f, 0f, 0f), 0.15f, 0.2f, 0f, 0.5f, 0.5f, 0.5f, in human, KeyX, KeyY, KeyZ,
                out float poolR, out float poolG, out float poolB);
            assert(Math.Abs(poolR - 0.0760944f) < 0.00001f && Math.Abs(poolG - 0.0025519f) < 0.00001f && Math.Abs(poolB - 0.0018169f) < 0.00001f,
                $"VB3-GLASS: a half-dry pool 0.8 thick on a slope of 0.25 over mid-grey must composite to the mock's (0.0760944, 0.0025519, 0.0018169), got ({poolR}, {poolG}, {poolB}).");
        }

        // The share of one channel's light the blood lets through: two flat frames of equal luminance that differ only in
        // that channel, so the body colour and the highlight (both lit by the frame's luminance) cancel.
        private static float Passed(VisorBloodTexel texel, int channel)
        {
            VisorBloodOptics human = VisorBloodColourModel.Human;
            float r = 0.5f;
            float g = 0.5f;
            float b = 0.5f;
            if (channel == 0)
            {
                r = 0f;
                g = 0.5f + 0.5f * 0.2126f / 0.7152f;
            }
            else
            {
                g = 0f;
                r = 0.5f + 0.5f * 0.7152f / 0.2126f;
            }

            VisorBloodModel.Composite(in texel, 0f, 0f, 0f, 0.5f, 0.5f, 0.5f, in human, KeyX, KeyY, KeyZ, out float withR, out float withG, out _);
            VisorBloodModel.Composite(in texel, 0f, 0f, 0f, r, g, b, in human, KeyX, KeyY, KeyZ, out float withoutR, out float withoutG, out _);
            return channel == 0 ? (withR - withoutR) / 0.5f : (withG - withoutG) / 0.5f;
        }

        private static void OwnHitsPlaceOneMapByStrength(Action<bool, string> assert)
        {
            var into = new VisorBloodMapRequest[VisorBloodModel.MaxEventMaps];
            float[] strengths = { 0.35f, 0.6f, 0.9f, 1f };
            float[] sizes = { 0.26f, 0.398462f, 0.564615f, 0.62f };
            float[] mapStrengths = { 0.75f, 0.846154f, 0.961538f, 1f };
            int[] runs = { 0, 1, 4, 5 };
            float[] runStrengths = { 0.35f, 0.638462f, 0.984615f, 1.1f };
            for (int i = 0; i < strengths.Length; i++)
            {
                float s = strengths[i];
                bool heavy = s >= 0.9f;
                int count = VisorBloodModel.OwnHit(s, 0.2f, 0.5f, into);
                VisorBloodMapRequest map = into[0];
                assert(count == 1 && map.Map == (heavy ? VisorBloodMaps.ImpactHeavy : VisorBloodMaps.Impact1),
                    $"VB3-EVENTS: an own hit of strength {s} must place one map, {(heavy ? "the heavy impact" : "impact 1 at a low roll")}, got {count} with map {map.Map}.");
                assert(Math.Abs(map.Size - sizes[i]) < Tolerance && Math.Abs(map.Strength - mapStrengths[i]) < Tolerance
                    && map.SpreadSeconds == 0.33f && map.DelaySeconds == 0f && map.OffsetX == 0f && map.OffsetY == 0f,
                    $"VB3-EVENTS: an own hit of strength {s} must land at its point at once, size {sizes[i]}, strength {mapStrengths[i]}, over 0.33 s (got {map.Size}, {map.Strength}, {map.SpreadSeconds}).");
                assert(map.Runs == runs[i] && Math.Abs(map.RunStrength - runStrengths[i]) < Tolerance
                    && map.RunDelayMin == 0.1f && map.RunDelayMax == 2.6f,
                    $"VB3-EVENTS: an own hit of strength {s} must start {runs[i]} runs of mass scale {runStrengths[i]}, 0.1 to 2.6 s after the spread (got {map.Runs}, {map.RunStrength}).");

                VisorBloodModel.OwnHit(s, 0.7f, 0.5f, into);
                assert(into[0].Map == (heavy ? VisorBloodMaps.ImpactHeavy : VisorBloodMaps.Impact2),
                    $"VB3-EVENTS: an own hit of strength {s} at a high map roll must place {(heavy ? "the heavy impact" : "impact 2")}, got {into[0].Map}.");
            }

            VisorBloodModel.OwnHit(1f, 0.5f, 0f, into);
            float low = into[0].Rotation;
            VisorBloodModel.OwnHit(1f, 0.5f, 1f, into);
            float high = into[0].Rotation;
            VisorBloodModel.OwnHit(1f, 0.5f, 0.5f, into);
            assert(Math.Abs(low + 0.17f) < Tolerance && Math.Abs(high - 0.17f) < Tolerance && Math.Abs(into[0].Rotation) < Tolerance,
                $"VB3-EVENTS: the heavy impact must turn at most 0.17 rad either way so its runs hang down (got {low} to {high}).");
            VisorBloodModel.OwnHit(0.5f, 0.5f, 0.5f, into);
            float half = into[0].Rotation;
            VisorBloodModel.OwnHit(0.5f, 0.5f, 0.25f, into);
            assert(Math.Abs(half - (float)Math.PI) < Tolerance && Math.Abs(into[0].Rotation - HalfPi) < Tolerance,
                $"VB3-EVENTS: a light impact must turn the whole circle by its roll (half a turn at 0.5, got {half}).");

            int[] damages = { 10, 20, 50 };
            int[] damageRuns = { 0, 1, 5 };
            for (int i = 0; i < damages.Length; i++)
            {
                int count = VisorBloodModel.RunCount(VisorBloodModel.StrengthAboveMin(VisorBloodModel.SplatStrength(damages[i])));
                assert(count == damageRuns[i],
                    $"VB3-EVENTS: an own hit of {damages[i]} damage must start {damageRuns[i]} runs, got {count}.");
            }

            int previous = 0;
            for (int percent = 0; percent <= 100; percent++)
            {
                int count = VisorBloodModel.RunCount(percent / 100f);
                assert(count >= previous && count <= 5,
                    $"VB3-EVENTS: a stronger own hit must start no fewer runs, and never more than five ({percent} %: {count}).");
                previous = count;
            }

            assert(VisorBloodModel.OwnHit(1f, 0.5f, 0.5f, new VisorBloodMapRequest[1]) == 0 && VisorBloodModel.OwnHit(1f, 0.5f, 0.5f, null) == 0,
                "VB3-EVENTS: an event array too short for the largest event must get nothing.");

            VisorBloodModel.OwnHit(0.89f, 0.2f, 0.5f, into);
            int below = into[0].Map;
            VisorBloodModel.OwnHit(0.9f, 0.2f, 0.5f, into);
            assert(below == VisorBloodMaps.Impact1 && into[0].Map == VisorBloodMaps.ImpactHeavy,
                $"VB3-EVENTS: an own hit of strength 0.89 must take a light impact and one of 0.9 the heavy impact (got {below} and {into[0].Map}).");

            var refused = new VisorBloodSimModel(1);
            assert(!refused.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, -0.5f, 0f)) && !refused.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, float.NaN, 0f))
                && refused.QueuedCount == 0,
                "VB3-EVENTS: an own hit of negative or NaN strength must not be queued.");

            var clamped = new VisorBloodMapRequest[VisorBloodModel.MaxEventMaps];
            float[][] rollPairs = { new[] { float.NaN, 0f }, new[] { -4f, 0f }, new[] { 9f, 1f } };
            foreach (float s in new[] { 0.5f, 1f })
            {
                bool same = true;
                foreach (float[] pair in rollPairs)
                {
                    VisorBloodModel.OwnHit(s, pair[0], pair[0], into);
                    VisorBloodModel.OwnHit(s, pair[1], pair[1], clamped);
                    same &= SameRequest(into[0], clamped[0]);
                }

                assert(same,
                    $"VB3-EVENTS: an own hit of strength {s} with NaN or out-of-range rolls must place the same map as with the roll clamped to 0..1.");
            }

            assert(VisorBloodModel.RunCount(-1f) == VisorBloodModel.RunCount(0f) && VisorBloodModel.RunCount(2f) == VisorBloodModel.RunCount(1f)
                && VisorBloodModel.RunCount(float.NaN) == VisorBloodModel.RunCount(0f) && VisorBloodModel.RunCount(0f) == 0 && VisorBloodModel.RunCount(1f) == 5,
                "VB3-EVENTS: a run count's k below 0, above 1 or NaN must read as k clamped to 0..1, so the count stays within 0..5.");
        }

        private static bool SameRequest(in VisorBloodMapRequest a, in VisorBloodMapRequest b) =>
            a.Map == b.Map && a.OffsetX == b.OffsetX && a.OffsetY == b.OffsetY && a.Size == b.Size && a.Rotation == b.Rotation
            && a.Strength == b.Strength && a.SpreadSeconds == b.SpreadSeconds && a.DelaySeconds == b.DelaySeconds && a.Runs == b.Runs
            && a.RunStrength == b.RunStrength && a.RunDelayMin == b.RunDelayMin && a.RunDelayMax == b.RunDelayMax;

        private static void RunsStartFromTheMapAndFallToRest(Action<bool, string> assert)
        {
            int[] counts = { 2, 2, 7, 0, 1, 8 };
            float[][] heaviest =
            {
                new[] { 0.445f, 0.391f, 0.84f },
                new[] { 0.429f, 0.425f, 0.83f },
                new[] { 0.573f, 0.258f, 0.98f },
                null,
                new[] { 0.419f, 0.223f, 1.00f },
                new[] { 0.192f, 0.477f, 1.00f },
            };
            for (int map = 0; map < VisorBloodMaps.Count; map++)
            {
                int count = VisorBloodMaps.StartCount(map);
                assert(count == counts[map],
                    $"VB3-RUNS: map {map} must have {counts[map]} run start points, got {count}.");
                if (count == 0)
                    continue;

                VisorBloodMaps.Start(map, VisorBloodMaps.StartByWeight(map, 0), out float u, out float v, out float w);
                assert(Math.Abs(u - heaviest[map][0]) < Tolerance && Math.Abs(v - heaviest[map][1]) < Tolerance && Math.Abs(w - heaviest[map][2]) < Tolerance,
                    $"VB3-RUNS: map {map}'s heaviest start must be ({heaviest[map][0]}, {heaviest[map][1]}, {heaviest[map][2]}), got ({u}, {v}, {w}).");

                bool[] seen = new bool[count];
                float last = float.MaxValue;
                bool ordered = true;
                for (int rank = 0; rank < count; rank++)
                {
                    int index = VisorBloodMaps.StartByWeight(map, rank);
                    VisorBloodMaps.Start(map, index, out _, out _, out float weight);
                    ordered &= index >= 0 && index < count && !seen[index] && weight <= last;
                    if (index >= 0 && index < count)
                        seen[index] = true;
                    last = weight;
                }

                assert(ordered,
                    $"VB3-RUNS: map {map}'s starts must be taken heaviest first, each once.");
            }

            VisorBloodMaps.StartPosition(VisorBloodMaps.Impact1, 0, 1f, 0.5f, 0.5f, 0f, out float x0, out float y0, out _);
            VisorBloodMaps.StartPosition(VisorBloodMaps.Impact1, 0, 1f, 0.5f, 0.5f, HalfPi, out float x1, out float y1, out _);
            assert(Math.Abs(x0 - 0.9725f) < Tolerance && Math.Abs(y0 - 0.4455f) < Tolerance
                && Math.Abs(x1 - 1.0545f) < Tolerance && Math.Abs(y1 - 0.4725f) < Tolerance,
                $"VB3-RUNS: a start point must sit on the map as placed, turned counter-clockwise (got ({x0}, {y0}) and ({x1}, {y1})).");
            VisorBloodMaps.StartPosition(VisorBloodMaps.SprayHeavy, 3, 1f, 0.5f, 0.8f, 1.1f, out float sx, out float sy, out _);
            VisorBloodMaps.Start(VisorBloodMaps.SprayHeavy, 3, out float su, out float sv, out _);
            float inside = VisorBloodModel.MapLocalUv(sx, sy, 1f, 0.5f, 0.8f, 1.1f, out float lu, out float lv);
            assert(inside == 1f && Math.Abs(lu - su) < Tolerance && Math.Abs(lv - sv) < Tolerance,
                $"VB3-RUNS: a start point must read back as its own map UV through the stamp's placement (got ({lu}, {lv}) for ({su}, {sv})).");

            // A full own hit starts five runs from the heavy impact's five heaviest starts; the first carries the most.
            var sim = new VisorBloodSimModel(21);
            sim.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.6f, 1f, 0f));
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            VisorBloodStamp placed = sim.GetStamp(0);
            assert(sim.StampCount == 1 && placed.Kind == VisorBloodStamp.KindMap && (int)placed.By == VisorBloodMaps.ImpactHeavy && sim.RunCount == 5,
                $"VB3-RUNS: a full own hit must place the heavy impact and five runs (stamps {sim.StampCount}, runs {sim.RunCount}).");
            for (int n = 0; n < sim.RunCount; n++)
            {
                VisorBloodRun run = sim.GetRun(n);
                VisorBloodMaps.StartPosition(VisorBloodMaps.ImpactHeavy, VisorBloodMaps.StartByWeight(VisorBloodMaps.ImpactHeavy, n),
                    placed.Ax, placed.Ay, placed.Az, placed.Aw, out float ex, out float ey, out _);
                assert(Math.Abs(run.StartX - ex) < 0.00001f && Math.Abs(run.StartY - ey) < 0.00001f && !run.Started,
                    $"VB3-RUNS: run {n} must wait at the map's {n}-th heaviest start ({ex}, {ey}), got ({run.StartX}, {run.StartY}).");
                if (n == 0)
                {
                    assert(run.Delay >= 0.33f + 0.03f - Frame - Tolerance && run.Delay <= 0.33f + 0.78f - Frame + Tolerance,
                        $"VB3-RUNS: the first run must set off 0.03 to 0.78 s after the spread, sooner than the others can be late, got {run.Delay + Frame}.");
                    continue;
                }

                assert(run.Mass < sim.GetRun(0).Mass,
                    $"VB3-RUNS: run {n} must carry less than the first run ({run.Mass} against {sim.GetRun(0).Mass}).");
                assert(run.Delay >= 0.33f + 0.1f - Frame - Tolerance && run.Delay <= 0.33f + 2.6f - Frame + Tolerance,
                    $"VB3-RUNS: run {n} must set off 0.1 to 2.6 s after the spread, got {run.Delay + Frame}.");
            }

            // Free fall where there is no chin: straight down within the wobble, thinning, ending in a rest stamp.
            var fall = new VisorBloodSimModel(1);
            fall.AddRun(0.2f, 0.6f, 1f, 0f, 0f, 3f);
            float lastY = 0.6f;
            float lastThickness = float.MaxValue;
            bool straight = true;
            bool down = true;
            bool thinning = true;
            bool oneStamp = true;
            VisorBloodStamp end = default;
            for (int frame = 0; frame < 1200 && fall.RunCount > 0; frame++)
            {
                fall.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                if (fall.StampCount != 1)
                {
                    oneStamp = false;
                    break;
                }

                end = fall.GetStamp(0);
                straight &= Math.Abs(end.Az - 0.2f) <= VisorBloodSimModel.Wobble + 0.00001f;
                down &= end.Aw <= lastY;
                thinning &= end.Bz <= lastThickness;
                lastY = end.Aw;
                lastThickness = end.Bz;
            }

            assert(oneStamp && straight && down && thinning,
                $"VB3-RUNS: a falling run must leave one stamp a frame, keep within the wobble of its lane, only go down and only thin (stamp {oneStamp}, lane {straight}, down {down}, thinning {thinning}).");
            assert(fall.RunCount == 0 && end.Kind == VisorBloodStamp.KindRest && end.Bw > 0f && end.Aw > 0f,
                $"VB3-RUNS: a run that runs out of blood on the glass must end in a rest stamp that keeps its bead (runs left {fall.RunCount}, kind {end.Kind}, bead {end.Bw}, y {end.Aw}).");

            // A run that reaches the chin pools there, creeps down along the edge leaving a line, and comes to rest.
            var chin = new VisorBloodSimModel(1);
            chin.AddRun(0.95f, 0.3f, 1f, 0f, 0f, 3f);
            bool pooled = false;
            bool poolIsRest = false;
            bool crept = false;
            bool onEdge = true;
            float contactX = float.NaN;
            float lastX = float.NaN;
            VisorBloodStamp chinEnd = default;
            for (int frame = 0; frame < 1200 && chin.RunCount > 0; frame++)
            {
                chin.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                if (chin.StampCount > 0)
                    chinEnd = chin.GetStamp(0);
                if (chin.RunCount == 0)
                    break;

                VisorBloodRun run = chin.GetRun(0);
                if (!run.OnChin)
                    continue;
                lastX = run.X;
                if (!pooled)
                {
                    pooled = true;
                    contactX = run.X;
                    poolIsRest = chin.StampCount == 1 && chinEnd.Kind == VisorBloodStamp.KindRest;
                    continue;
                }

                crept |= chinEnd.Kind == VisorBloodStamp.KindRun && chinEnd.By == VisorBloodSimModel.EdgeHalf;
                onEdge &= Math.Abs(run.Y - (VisorGlassEdgeModel.ChinAt(run.X, Aspect) + VisorBloodSimModel.ChinContact * VisorBloodSimModel.BeadRadius(run.Mass))) < Tolerance;
            }

            assert(pooled && poolIsRest,
                "VB3-RUNS: a run reaching the chin edge must stop on it and leave a pool (a rest stamp) on that frame.");
            assert(crept && onEdge && lastX > contactX,
                $"VB3-RUNS: a run on the chin must creep down along the edge, leaving a line on it (crept {crept}, on the edge {onEdge}, x {contactX} to {lastX}).");
            assert(chin.RunCount == 0 && chinEnd.Kind == VisorBloodStamp.KindRest,
                "VB3-RUNS: a run on the chin must come to rest within 20 seconds and leave its pool.");

            // Three runs meeting in one step: each is taken up once, by the lowest; a run taken up earlier in the step is skipped.
            var merge = new VisorBloodSimModel(1);
            merge.AddRun(0.2f, 0.5f, 0.1f, 0f, 0f, 1f);
            merge.AddRun(0.2f, 0.497f, 0.1f, 0f, 0f, 2f);
            merge.AddRun(0.2f, 0.494f, 0.1f, 0f, 0f, 3f);
            merge.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(merge.RunCount == 1 && Math.Abs(merge.GetRun(0).Mass - 0.3f) < 0.01f && Math.Abs(merge.GetRun(0).StartY - 0.494f) < Tolerance,
                $"VB3-RUNS: three runs meeting must merge into the lowest with their three masses, not count one twice (runs {merge.RunCount}, mass {(merge.RunCount > 0 ? merge.GetRun(0).Mass : 0f)}).");

            var gone = new VisorBloodSimModel(1);
            gone.AddRun(0.2f, -0.02999f, 0.5f, 0f, 0f, 1f);
            gone.AddRun(0.2f, -0.024f, 0.5f, 0f, 0f, 2f);
            gone.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(gone.RunCount == 1 && Math.Abs(gone.GetRun(0).Mass - 0.5f) < 0.01f,
                $"VB3-RUNS: a run that leaves the glass in a step must not take up a run beside it (runs {gone.RunCount}).");

            // Travel after 3 s agrees at any frame rate: runs move in steps of at most 1/60 s.
            float[] rates = { 30f, 60f, 144f };
            float[] travel = new float[rates.Length];
            for (int i = 0; i < rates.Length; i++)
            {
                var timed = new VisorBloodSimModel(1);
                timed.AddRun(0.2f, 0.9f, 1f, 0f, 0f, 5f);
                float dt = 1f / rates[i];
                int frames = (int)Math.Round(3f * rates[i]);
                for (int frame = 0; frame < frames; frame++)
                    timed.Step(dt, 0f, Aspect, 0f, 0f, 1f);
                travel[i] = timed.RunCount == 1 ? 0.9f - timed.GetRun(0).Y : float.NaN;
            }

            assert(travel[1] > 0.1f && Math.Abs(travel[0] - travel[1]) < 0.005f && Math.Abs(travel[2] - travel[1]) < 0.005f,
                $"VB3-RUNS: a run must travel as far in 3 s at 30, 60 and 144 frames a second ({travel[0]}, {travel[1]}, {travel[2]}).");

            // A waiting run stays exactly at its start and hands out no stamp until its delay has passed, then sets off.
            const float waitSeconds = 0.5f;
            var waiting = new VisorBloodSimModel(1);
            waiting.AddRun(0.2f, 0.8f, 1f, waitSeconds, 0f, 3f);
            bool stayed = true;
            float setOffBefore = float.NaN;
            int setOffStamps = 0;
            for (int frame = 1; frame <= 60 && float.IsNaN(setOffBefore); frame++)
            {
                float before = (frame - 1) * Frame;
                waiting.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                VisorBloodRun run = waiting.GetRun(0);
                if (run.Started)
                {
                    setOffBefore = before;
                    setOffStamps = waiting.StampCount;
                    continue;
                }

                stayed &= run.X == run.StartX && run.Y == run.StartY && waiting.StampCount == 0;
            }

            assert(stayed && !float.IsNaN(setOffBefore),
                "VB3-RUNS: a waiting run must stay exactly at its start and hand out no stamp until its delay has passed.");
            assert(setOffBefore >= waitSeconds - Tolerance && setOffBefore <= waitSeconds + Frame + Tolerance && setOffStamps == 1,
                $"VB3-RUNS: a run must set off, with its first stamp, on the first frame after its {waitSeconds} s delay has passed (set off on the frame from {setOffBefore} s, stamps {setOffStamps}).");

            // Every run of a full own hit has set off by the frame after the latest delay, the spread plus 2.6 s.
            int latestFrames = (int)Math.Ceiling((VisorBloodModel.OwnSpreadSeconds + VisorBloodModel.OwnRunDelayMax) / Frame) + 1;
            for (int seed = 1; seed <= 20; seed++)
            {
                var hit = new VisorBloodSimModel(seed);
                hit.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.6f, 1f, 0f));
                hit.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                int placedRuns = hit.RunCount;
                for (int frame = 2; frame <= latestFrames; frame++)
                    hit.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                int waitingRuns = 0;
                for (int n = 0; n < hit.RunCount; n++)
                {
                    if (!hit.GetRun(n).Started)
                        waitingRuns++;
                }

                assert(placedRuns == 5 && waitingRuns == 0,
                    $"VB3-RUNS: every run of a full own hit must have set off by the frame after the spread plus 2.6 s (seed {seed}: {placedRuns} placed, {waitingRuns} still waiting).");
            }

            float heavyTravel = RunTravel(1f);
            float lightTravel = RunTravel(0.3f);
            assert(lightTravel > 0f && heavyTravel > lightTravel,
                $"VB3-RUNS: a run of mass 1 must travel farther than one of mass 0.3 from the same start on the same lane (mass 1 {heavyTravel}, mass 0.3 {lightTravel}).");
        }

        // How far down a lone run of the given mass travels from (0.2, 0.9), where there is no chin, on lane seed 7 before
        // it stops: the lowest end of its stamps, frame heights.
        private static float RunTravel(float mass)
        {
            var sim = new VisorBloodSimModel(1);
            sim.AddRun(0.2f, 0.9f, mass, 0f, 0f, 7f);
            float travel = 0f;
            for (int frame = 0; frame < 60 * 30 && sim.RunCount > 0; frame++)
            {
                sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                for (int i = 0; i < sim.StampCount; i++)
                    travel = Math.Max(travel, 0.9f - sim.GetStamp(i).Aw);
            }

            return travel;
        }

        private static void BloodWearsAwayAsPvStepsIt(Action<bool, string> assert)
        {
            // pv's rule (pv:1207-1231, :1282-1286) stepped as pv steps it, 60 a second, from a cleared texel at age 99
            // through a 0.33 s map stamp at order 0.5 and strength 1: map thickness 1.0 is gone 10.6333 s after the event,
            // 0.25 at 5.6000 s and 0.1 at 4.4167 s. The game ages a texel after its wear (pv before) and in whole 1/64 s,
            // and its frames end the hold and the texel on frame boundaries: hence 1/60 + 2 frames + 1/64 either way.
            float[] thicknesses = { 1f, 0.25f, 0.1f };
            float[] pvGone = { 10.6333f, 5.6f, 4.4167f };
            foreach (int fps in new[] { 30, 60, 144 })
            {
                float tolerance = 1f / 60f + 2f / fps + VisorBloodModel.AgeQuantum;
                float previous = float.MaxValue;
                for (int i = 0; i < thicknesses.Length; i++)
                {
                    float gone = WearGoneSeconds(thicknesses[i], fps);
                    assert(Math.Abs(gone - pvGone[i]) <= tolerance,
                        $"VB3-WEAR: at {fps} frames a second a texel of map thickness {thicknesses[i]} must be gone {pvGone[i]} s after the event, as pv, within {tolerance:0.0000} s; got {gone}.");
                    assert(gone < previous,
                        $"VB3-WEAR: thinner blood must go sooner ({fps} a second, thickness {thicknesses[i]}).");
                    previous = gone;
                }
            }

            assert(VisorBloodModel.WearAmount(0.5f, 5.4f, 1f) == 0f && VisorBloodModel.WearAmount(0.5f, 1f, 1f) == 0f
                && VisorBloodModel.WearAmount(0.5f, 5.5f, 1f) > 0f,
                "VB3-WEAR: blood must start to wear at 3.2 s plus 4.5 s per unit thickness, not before.");
            assert(Math.Abs(VisorBloodModel.WearAmount(0.5f, 5.95f, 1f) - 0.225f) < Tolerance
                && Math.Abs(VisorBloodModel.WearAmount(0.5f, 6.45f, 1f) - 0.45f) < Tolerance
                && Math.Abs(VisorBloodModel.WearAmount(0.5f, 50f, 0.5f) - 0.225f) < Tolerance,
                "VB3-WEAR: the wear must ease in over 1 s and then take 0.45 a second.");
            assert(VisorBloodModel.WearAmount(0.5f, 50f, 0f) == 0f && VisorBloodModel.WearAmount(0.5f, 50f, -1f) == 0f,
                "VB3-WEAR: no time must wear nothing.");

            // The order of wear and age: the wear uses the age the paint pass read, then the age step is added (pv adds
            // the step first). Blood 0.005 s short of its wear onset with a 1/64 s step: worn on the stepped age, it would
            // already thin this step.
            const float orderThickness = 0.5f;
            float onset = VisorBloodModel.GoneStartSeconds + VisorBloodModel.GonePerThicknessSeconds * orderThickness;
            float readAge = onset - 0.005f;
            float ageStep = VisorBloodModel.AgeQuantum;
            assert(VisorBloodModel.WearAmount(orderThickness, readAge + ageStep, Frame) > 0f,
                "VB3-WEAR: wear on the stepped age must thin this texel, or the order case below proves nothing (row setup).");
            VisorBloodTexel first = VisorBloodModel.PaintBase(new VisorBloodTexel(orderThickness, readAge, 0f, 0f), 0.5f, 0f, Frame, ageStep);
            assert(first.Thickness == orderThickness && first.Age == readAge + ageStep,
                $"VB3-WEAR: the wear uses the age the paint pass read and only then adds the age step, so blood just short of its wear onset keeps all its thickness this step and its age advances by exactly the step (thickness {first.Thickness}, age {first.Age}).");
            VisorBloodTexel second = VisorBloodModel.PaintBase(first, 0.5f, 0f, Frame, ageStep);
            assert(second.Thickness < orderThickness,
                $"VB3-WEAR: once the age read has passed the wear onset, the next step must thin the blood (thickness {second.Thickness}).");
        }

        // The paint twin stepped at fps from a cleared texel through a 0.33 s map stamp: the seconds after the event
        // at which the texel's thickness is 0 again.
        private static float WearGoneSeconds(float thickness, int fps)
        {
            float dt = 1f / fps;
            float p = VisorBloodModel.StepPower(dt);
            var clock = new VisorBloodSimModel(1);
            VisorBloodTexel texel = VisorBloodTexel.Cleared;
            float mapAge = 0f;
            bool held = true;
            bool seen = false;
            for (int n = 1; n < fps * 30; n++)
            {
                clock.Step(dt, 0f, Aspect, 0f, 0f, 1f);
                float front = -1f;
                if (held)
                {
                    float before = mapAge;
                    mapAge += dt;
                    held = VisorBloodModel.MapHeld(before, mapAge, 0.33f);
                    if (held)
                        front = VisorBloodModel.Front(mapAge, 0.33f);
                }

                texel = VisorBloodModel.PaintBase(texel, 0.5f, 0f, dt, clock.AgeStep);
                if (front >= 0f)
                    VisorBloodModel.Commit(ref texel, VisorBloodModel.MapAmount(thickness, 0.5f, 1f, front, 1f), 0f, 0f, p);
                if (texel.Thickness > 0f)
                    seen = true;
                else if (seen)
                    return n * dt;
            }

            return float.NaN;
        }

        private static void TheAgeStepKeepsTimeAtAnyRate(Action<bool, string> assert)
        {
            foreach (int fps in new[] { 30, 60, 144, 240 })
            {
                var sim = new VisorBloodSimModel(1);
                float dt = 1f / fps;
                double elapsed = 0.0;
                double aged = 0.0;
                bool whole = true;
                bool ahead = false;
                for (int frame = 0; frame < fps * 10; frame++)
                {
                    sim.Step(dt, 0f, Aspect, 0f, 0f, 1f);
                    elapsed += dt;
                    aged += sim.AgeStep;
                    double quanta = sim.AgeStep * 64.0;
                    whole &= quanta == Math.Floor(quanta);
                    ahead |= aged > elapsed + 0.0001;
                }

                assert(whole,
                    $"VB3-AGE: every age step at {fps} frames a second must be a whole number of 1/64 s.");
                assert(!ahead && Math.Abs(aged - elapsed) <= VisorBloodModel.AgeQuantum + 0.0001,
                    $"VB3-AGE: the age handed out over 10 s at {fps} frames a second must equal the time within 1/64 s and never run ahead (got {aged}, {elapsed}).");
            }

            // Mixed frame rates: alternating 1/240 s and 1/30 s frames for 10 s.
            var mixed = new VisorBloodSimModel(1);
            double mixedElapsed = 0.0;
            double mixedAged = 0.0;
            bool mixedWhole = true;
            bool mixedAhead = false;
            for (int frame = 0; mixedElapsed < 10.0; frame++)
            {
                float step = frame % 2 == 0 ? 1f / 240f : 1f / 30f;
                mixed.Step(step, 0f, Aspect, 0f, 0f, 1f);
                mixedElapsed += step;
                mixedAged += mixed.AgeStep;
                double quanta = mixed.AgeStep * 64.0;
                mixedWhole &= quanta == Math.Floor(quanta);
                mixedAhead |= mixedAged > mixedElapsed + 0.0001;
            }

            assert(mixedWhole,
                "VB3-AGE: every age step over alternating 1/240 s and 1/30 s frames must be a whole number of 1/64 s.");
            assert(!mixedAhead && Math.Abs(mixedAged - mixedElapsed) <= VisorBloodModel.AgeQuantum + 0.0001,
                $"VB3-AGE: the age handed out over 10 s of alternating 1/240 s and 1/30 s frames must equal the time within 1/64 s and never run ahead (got {mixedAged}, {mixedElapsed}).");

            var idle = new VisorBloodSimModel(1);
            idle.Step(-1f, 0f, Aspect, 0f, 0f, 1f);
            bool negative = idle.AgeStep == 0f && idle.StepSeconds == 0f && idle.StepPower == 0f;
            idle.Step(float.NaN, 0f, Aspect, 0f, 0f, 1f);
            assert(negative && idle.AgeStep == 0f && idle.StepSeconds == 0f && idle.StepPower == 0f,
                "VB3-AGE: a negative or NaN frame must not age the blood.");
            idle.Step(5f, 0f, Aspect, 0f, 0f, 1f);
            assert(idle.StepSeconds == VisorBloodSimModel.MaxFrameSeconds && idle.AgeStep <= VisorBloodSimModel.MaxFrameSeconds && idle.AgeStep > 0f,
                $"VB3-AGE: a hitch must age the blood by at most 0.1 s, got {idle.AgeStep}.");

            assert(Math.Abs(VisorBloodModel.StepPower(1f / 60f) - 1f) < 0.00001f && Math.Abs(VisorBloodModel.StepPower(1f / 30f) - 2f) < 0.00001f
                && VisorBloodModel.StepPower(0f) == 0f && VisorBloodModel.StepPower(-1f) == 0f && VisorBloodModel.StepPower(float.NaN) == 0f,
                "VB3-AGE: p must be 1 for a 1/60 s frame, 2 for 1/30 s and 0 for none.");

            var once = new VisorBloodTexel(0f, 5f, 0f, 0f);
            VisorBloodModel.Commit(ref once, 0.1f, 0f, 0f, 2f);
            var twice = new VisorBloodTexel(0f, 5f, 0f, 0f);
            VisorBloodModel.Commit(ref twice, 0.1f, 0f, 0f, 1f);
            VisorBloodModel.Commit(ref twice, 0.1f, 0f, 0f, 1f);
            assert(Math.Abs(once.Age - twice.Age) < 0.00001f && once.Age < 5f,
                $"VB3-AGE: fresh blood must reset the age as much in one 1/30 s frame as in two 1/60 s frames ({once.Age}, {twice.Age}).");
            var under = new VisorBloodTexel(1f, 5f, 0f, 0f);
            VisorBloodModel.Commit(ref under, 0.5f, 0f, 0f, 1f);
            assert(under.Age == 5f && under.Thickness == 1f,
                "VB3-AGE: a stamp thinner than 0.6 of the blood under it must leave its age.");
            var still = new VisorBloodTexel(0.2f, 5f, 0f, 0.3f);
            VisorBloodModel.Commit(ref still, 0.5f, 0.5f, 1f, 0f);
            assert(still.Age == 5f && still.Share == 0.3f && still.Thickness == 0.5f && still.Bead == 0.5f,
                "VB3-AGE: with no time (p 0) a stamp must only add its blood, not move the age or the share.");
            assert(VisorBloodModel.GuardedPow(0f, 0f) == 1f && VisorBloodModel.GuardedPow(0f, 2f) == 0f && VisorBloodModel.GuardedPow(-1f, 1f) == 0f
                && VisorBloodModel.GuardedPow(0.5f, float.NaN) == 1f && Math.Abs(VisorBloodModel.GuardedPow(0.25f, 0.5f) - 0.5f) < 0.000001f,
                "VB3-AGE: the restated powers must never give NaN: no time is 1, no base is 0.");
        }

        private static void NeverMoreThanTwelveStamps(Action<bool, string> assert)
        {
            // Twelve runs moving: a thirteenth due run waits.
            var sim = new VisorBloodSimModel(1);
            for (int i = 0; i < 12; i++)
                sim.AddRun(0.05f + 0.04f * i, 0.9f, i == 5 ? 0.5f : 1f, 0f, 0f, i + 1f);
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(sim.StampCount == VisorBloodSimModel.MaxStamps && sim.RunCount == 12,
                $"VB3-CAP: twelve due runs must all move (stamps {sim.StampCount}).");
            sim.AddRun(0.53f, 0.9f, 1f, 0f, 0f, 13f);
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(sim.StampCount == VisorBloodSimModel.MaxStamps && sim.RunCount == 13 && !sim.GetRun(12).Started,
                $"VB3-CAP: with twelve runs moving a due run must wait (stamps {sim.StampCount}).");

            // A due map ends the lightest moving run, whose stamp is a rest stamp where it was.
            VisorBloodRun light = sim.GetRun(5);
            sim.AddMap(VisorBloodMaps.Impact1, 0.8f, 0.5f, 0.3f, 0f, 1f, 0.33f, 0f, 0f);
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            int rests = 0;
            int maps = 0;
            bool restWhereItWas = false;
            for (int i = 0; i < sim.StampCount; i++)
            {
                VisorBloodStamp stamp = sim.GetStamp(i);
                if (stamp.Kind == VisorBloodStamp.KindMap)
                    maps++;
                if (stamp.Kind != VisorBloodStamp.KindRest)
                    continue;
                rests++;
                restWhereItWas = stamp.Ax == light.X && stamp.Ay == light.Y && stamp.Az == light.X && stamp.Aw == light.Y && stamp.By == 0f && stamp.Bw > 0f;
            }

            assert(sim.StampCount == VisorBloodSimModel.MaxStamps && rests == 1 && restWhereItWas && maps == 0 && sim.RunCount == 12,
                $"VB3-CAP: a due map with no slot must end the lightest moving run with a rest stamp where it was, and wait (stamps {sim.StampCount}, rests {rests}, maps {maps}).");
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            maps = 0;
            for (int i = 0; i < sim.StampCount; i++)
                if (sim.GetStamp(i).Kind == VisorBloodStamp.KindMap)
                    maps++;
            assert(maps == 1 && sim.StampCount <= VisorBloodSimModel.MaxStamps && !sim.GetRun(11).Started,
                $"VB3-CAP: the freed slot must go to the map on the next frame, before the waiting run (maps {maps}).");

            // Twelve maps arriving: the thirteenth waits until they are done.
            var maps13 = new VisorBloodSimModel(1);
            for (int i = 0; i < 12; i++)
                maps13.AddMap(VisorBloodMaps.Impact1, 0.1f * i, 0.5f, 0.3f, 0f, 1f, 0.33f, 0f, 0f);
            maps13.AddMap(VisorBloodMaps.Impact2, 9f, 0.5f, 0.3f, 0f, 1f, 0.33f, 0f, 0f);
            maps13.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(maps13.StampCount == VisorBloodSimModel.MaxStamps && maps13.MapCount == 13,
                $"VB3-CAP: twelve maps arriving must take all the slots and the thirteenth wait (stamps {maps13.StampCount}, maps {maps13.MapCount}).");
            bool overlapped = false;
            bool thirteenth = false;
            for (int frame = 0; frame < 120; frame++)
            {
                maps13.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                int others = 0;
                bool late = false;
                for (int i = 0; i < maps13.StampCount; i++)
                {
                    if (maps13.GetStamp(i).Ax == 9f)
                        late = true;
                    else
                        others++;
                }

                overlapped |= late && others > 0;
                thirteenth |= late;
            }

            assert(thirteenth && !overlapped,
                $"VB3-CAP: the thirteenth map must arrive only after the twelve are done (arrived {thirteenth}, overlapped {overlapped}).");

            // A storm of events never asks for more than twelve stamps.
            var storm = new VisorBloodSimModel(9);
            int most = 0;
            for (int frame = 0; frame < 600; frame++)
            {
                float now = frame * Frame;
                if (frame % 15 == 0)
                {
                    storm.Enqueue(VisorBloodRequest.Splash(0.3f + 0.01f * (frame % 40), 0.5f, 1f, true, true, 0.3f, 0.32f, 0.44f, 0.06f, 1f, now));
                    storm.Enqueue(VisorBloodRequest.OwnHit(0.6f, 0.4f, 1f, now));
                }

                storm.Step(Frame, now, Aspect, 0f, 0f, 1f);
                most = Math.Max(most, storm.StampCount);
            }

            assert(most == VisorBloodSimModel.MaxStamps,
                $"VB3-CAP: under a storm of gibs and hits the stamps must reach twelve and never pass it, got at most {most}.");

            // The map pool holds 16: a 17th map is refused, and the 16 earlier ones all still arrive as placed.
            var mapPool = new VisorBloodSimModel(1);
            bool mapsTaken = true;
            for (int i = 0; i < VisorBloodSimModel.MaxMaps; i++)
                mapsTaken &= mapPool.AddMap(VisorBloodMaps.Impact1, 0.1f * i, 0.5f, 0.3f, 0f, 1f, 0.33f, 0f, 0f);
            bool extraMapTaken = mapPool.AddMap(VisorBloodMaps.Impact2, 9f, 0.5f, 0.3f, 0f, 1f, 0.33f, 0f, 0f);
            assert(mapsTaken && !extraMapTaken && mapPool.MapCount == VisorBloodSimModel.MaxMaps,
                $"VB3-CAP: the map pool must take 16 maps and refuse a 17th, AddMap returning false (maps {mapPool.MapCount}).");
            bool[] arrived = new bool[VisorBloodSimModel.MaxMaps];
            bool extraArrived = false;
            for (int frame = 0; frame < 240 && mapPool.MapCount > 0; frame++)
            {
                mapPool.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                for (int i = 0; i < mapPool.StampCount; i++)
                {
                    VisorBloodStamp stamp = mapPool.GetStamp(i);
                    int index = (int)Math.Round(stamp.Ax / 0.1f);
                    if (stamp.Ax == 9f)
                        extraArrived = true;
                    else if (index >= 0 && index < arrived.Length && stamp.Ax == 0.1f * index && stamp.Ay == 0.5f && (int)stamp.By == VisorBloodMaps.Impact1)
                        arrived[index] = true;
                }
            }

            bool allArrived = mapPool.MapCount == 0;
            foreach (bool one in arrived)
                allArrived &= one;
            assert(allArrived && !extraArrived,
                "VB3-CAP: with the map pool full the newest map must be dropped and the 16 earlier ones must all still arrive as placed.");

            // The run pool holds 32: a 33rd run is refused, and the 32 earlier ones are left as they were.
            var runPool = new VisorBloodSimModel(1);
            bool runsTaken = true;
            for (int i = 0; i < VisorBloodSimModel.MaxRuns; i++)
                runsTaken &= runPool.AddRun(0.01f * i, 0.5f, 0.1f + 0.01f * i, 100f, 0f, i);
            bool extraRunTaken = runPool.AddRun(1.5f, 0.9f, 1f, 0f, 0f, 99f);
            assert(runsTaken && !extraRunTaken && runPool.RunCount == VisorBloodSimModel.MaxRuns,
                $"VB3-CAP: the run pool must take 32 runs and refuse a 33rd, AddRun returning false (runs {runPool.RunCount}).");
            bool untouched = true;
            for (int i = 0; i < runPool.RunCount; i++)
            {
                VisorBloodRun run = runPool.GetRun(i);
                untouched &= run.StartX == 0.01f * i && run.StartY == 0.5f && run.X == run.StartX && run.Y == run.StartY
                    && run.Mass == 0.1f + 0.01f * i && run.Delay == 100f && run.Seed == i && !run.Started;
            }

            assert(untouched,
                "VB3-CAP: with the run pool full the newest run must be dropped and the 32 earlier ones left as they were.");
        }

        private static void NothingIsReadFromOutsideTheCanvas(Action<bool, string> assert)
        {
            assert(VisorBloodModel.CanvasCoverage(0f, 0f) == 1f && VisorBloodModel.CanvasCoverage(1f, 1f) == 1f && VisorBloodModel.CanvasCoverage(0.5f, 0.5f) == 1f,
                "VB3-BOUNDS: the canvas must cover helmet UV 0..1 both ways, edges included.");
            assert(VisorBloodModel.CanvasCoverage(-0.001f, 0.5f) == 0f && VisorBloodModel.CanvasCoverage(1.001f, 0.5f) == 0f
                && VisorBloodModel.CanvasCoverage(0.5f, -0.001f) == 0f && VisorBloodModel.CanvasCoverage(0.5f, 1.001f) == 0f
                && VisorBloodModel.CanvasCoverage(float.NaN, 0.5f) == 0f,
                "VB3-BOUNDS: outside the canvas (or NaN) must read as no blood.");

            var read = new VisorBloodTexel(0.7f, 5f, 0.4f, 0.6f);
            VisorBloodTexel above = VisorBloodModel.PaintBase(read, 1.01f, 0f, Frame, 0.015625f);
            assert(above.Thickness == 0f && above.Share == 0f && above.Bead == 0f && above.Age == 0.015625f,
                $"VB3-BOUNDS: a read above the top row must be zero in every channel (got {above.Thickness}, {above.Age}, {above.Bead}, {above.Share}).");
            VisorBloodTexel inside = VisorBloodModel.PaintBase(read, 0.99f, 0f, Frame, 0.015625f);
            assert(inside.Thickness == 0.7f && inside.Share == 0.6f && inside.Bead == 0f && inside.Age == 5.015625f,
                "VB3-BOUNDS: a read inside the canvas must keep the blood and its share, age it, and start the live bead at 0.");
            assert(VisorBloodModel.ReadKeep(1f) == 1f && VisorBloodModel.ReadKeep(float.NaN) == 0f,
                "VB3-BOUNDS: the top row itself must be read, and a NaN read must be no blood.");
            VisorBloodTexel cleared = VisorBloodModel.PaintBase(VisorBloodTexel.Cleared, 0.5f, 0f, Frame, 0.015625f);
            assert(cleared.Thickness == 0f && cleared.Age == VisorBloodModel.AgeCap && cleared.Bead == 0f && cleared.Share == 0f,
                "VB3-BOUNDS: a cleared texel must stay cleared, its age held at 99.");

            float covered = VisorBloodModel.MapLocalUv(0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, out _, out _);
            float edge = VisorBloodModel.MapLocalUv(0.65f, 0.5f, 0.5f, 0.5f, 0.3f, 0f, out float eu, out _);
            float past = VisorBloodModel.MapLocalUv(0.651f, 0.5f, 0.5f, 0.5f, 0.3f, 0f, out _, out _);
            assert(covered == 0f && edge == 1f && Math.Abs(eu - 1f) < Tolerance && past == 0f,
                "VB3-BOUNDS: a map must cover its square, edges included, and a map of no size nothing.");
        }

        private static void RainWashesAndCarriesBlood(Action<bool, string> assert)
        {
            assert(VisorBloodModel.RainLevel(0f) == 0f && VisorBloodModel.RainLevel(0.08f) == 0f && VisorBloodModel.RainLevel(float.NaN) == 0f,
                "VB3-RAIN: dry glass (rain height at or below 0.08, or NaN) must leave blood alone.");
            assert(Math.Abs(VisorBloodModel.RainLevel(0.34f) - 0.5f) < Tolerance && Math.Abs(VisorBloodModel.RainLevel(0.6f) - 1f) < 0.000001f && VisorBloodModel.RainLevel(5f) == 1f,
                "VB3-RAIN: the rain level must rise linearly from height 0.08 to full at 0.6.");
            assert(VisorBloodModel.RainShift(0f, 0f, 1f) == 0f,
                "VB3-RAIN: dry glass must not carry blood down.");
            assert(Math.Abs(VisorBloodModel.RainShift(1f, 0f, 0.5f) - 0.11f) < 0.000001f && Math.Abs(VisorBloodModel.RainShift(0f, 0.65f, 1f) - 0.0078f) < 0.000001f
                && Math.Abs(VisorBloodModel.RainShift(2f, 2f, 1f) - 0.232f) < 0.000001f && VisorBloodModel.RainShift(1f, 1f, -1f) == 0f,
                "VB3-RAIN: blood must be carried down 0.22 frame heights a second under full rain plus 0.012 on wet glass.");

            var blood = new VisorBloodTexel(0.5f, 0f, 0f, 0f);
            assert(VisorBloodModel.PaintBase(blood, 0.5f, 0f, 0.1f, 0f).Thickness == 0.5f,
                "VB3-RAIN: dry glass must erase nothing.");
            assert(Math.Abs(VisorBloodModel.PaintBase(blood, 0.5f, 1f, 0.1f, 0f).Thickness - 0.465f) < 0.000001f
                && Math.Abs(VisorBloodModel.PaintBase(blood, 0.5f, 0.5f, 0.1f, 0f).Thickness - 0.4825f) < 0.000001f,
                "VB3-RAIN: rain must wash 0.35 of thickness a second off at full level, in proportion below.");
            assert(VisorBloodModel.PaintBase(new VisorBloodTexel(0.01f, 0f, 0f, 0f), 0.5f, 1f, 0.1f, 0f).Thickness == 0f,
                "VB3-RAIN: rain must never leave less than no blood.");

            float washTenth = 0.5f - VisorBloodModel.PaintBase(blood, 0.5f, 0.6f, 0.1f, 0f).Thickness;
            float washTwentieth = 0.5f - VisorBloodModel.PaintBase(blood, 0.5f, 0.6f, 0.05f, 0f).Thickness;
            assert(washTenth > 0f && Math.Abs(washTenth - 2f * washTwentieth) < 0.000001f,
                $"VB3-RAIN: the rain's wash must be proportional to the frame time: 0.1 s at one level washes off twice what 0.05 s does ({washTenth}, {washTwentieth}).");
            assert(VisorBloodModel.PaintBase(blood, 0.5f, 1f, 0f, 0f).Thickness == 0.5f && VisorBloodModel.PaintBase(blood, 0.5f, 1f, -1f, 0f).Thickness == 0.5f,
                "VB3-RAIN: full rain over no time, or over a negative frame time, must wash nothing off and add nothing.");
            foreach (float thickness in new[] { 0f, 0.01f, 0.5f, 1f })
            foreach (float level in new[] { 0f, 0.3f, 1f, 5f, float.NaN })
            foreach (float dt in new[] { -1f, 0f, Frame, 0.5f, 100f })
            {
                float left = VisorBloodModel.PaintBase(new VisorBloodTexel(thickness, 0f, 0f, 0f), 0.5f, level, dt, 0f).Thickness;
                assert(left >= 0f && left <= thickness,
                    $"VB3-RAIN: rain at level {level} for {dt} s on blood {thickness} thick must leave between none and what was there, got {left}.");
            }

            VisorBloodModel.RainHeightCoordinate(0.3f, 0.7f, 0f, 0f, 1f, out float ru, out float rv);
            assert(ru == 0.3f && rv == 0.7f,
                "VB3-RAIN: with the helmet at rest the rain height must be read at the same UV.");
            VisorBloodModel.RainHeightCoordinate(0.3f, 0.7f, 0.05f, -0.02f, 1.2f, out ru, out rv);
            assert(ru == 0.3f && rv == 0.7f,
                $"VB3-RAIN: the rain height is in helmet space, so with the helmet shifted and scaled it must still be read at the helmet UV ({ru}, {rv}).");
        }

        private static void GorePlacesMapsByNearness(Action<bool, string> assert)
        {
            float arm = VisorBloodSplashModel.OwnTorsoMetres;
            float range = VisorBloodSplashModel.GibRangeMetres;
            assert(VisorBloodModel.Near(arm, arm, range) == 1f && VisorBloodModel.Near(0.2f, arm, range) == 1f
                && Math.Abs(VisorBloodModel.Near(2.8f, arm, range) - 0.5f) < Tolerance && VisorBloodModel.Near(range, arm, range) == 0f
                && VisorBloodModel.Near(20f, arm, range) == 0f && VisorBloodModel.Near(float.NaN, arm, range) == 0f,
                "VB3-GIB: near must be 1 at arm's length, 0 at the gib range, linear between, and NaN far.");
            assert(VisorBloodModel.Near(1f, 2f, 2f) == 1f && VisorBloodModel.Near(3f, 2f, 2f) == 0f,
                "VB3-GIB: a gib range not past the arm must still give near or far.");

            var into = new VisorBloodMapRequest[VisorBloodModel.MaxEventMaps];
            var middleRolls = new VisorBloodGoreRolls { Turn = 0.5f, MixedDrift = 0.5f, MixedTurn = 0.5f, FineDrift = 0.5f, FineTurn = 0.5f };

            int count = VisorBloodModel.Gore(false, 1f, 1f, in middleRolls, into);
            assert(count == 1 && into[0].Map == VisorBloodMaps.SprayFine && Math.Abs(into[0].Size - 0.62f) < Tolerance
                && into[0].SpreadSeconds == 0.12f && into[0].Strength == 0.8f && into[0].Runs == 0 && Math.Abs(into[0].Rotation - 1f) < Tolerance,
                "VB3-GIB: a burst that is not a gib must place the fine spray along its travel, 0.62 across at arm's length, over 0.12 s, with no runs.");
            VisorBloodModel.Gore(false, 0f, 1f, in middleRolls, into);
            assert(Math.Abs(into[0].Size - 0.42f) < Tolerance,
                "VB3-GIB: a far burst's fine spray must be 0.42 across.");

            count = VisorBloodModel.Gore(true, 1f, 0f, in middleRolls, into);
            assert(count == 3 && into[0].Map == VisorBloodMaps.SprayHeavy && Math.Abs(into[0].Size - 0.95f) < Tolerance && into[0].SpreadSeconds == 0.2f
                && into[0].DelaySeconds == 0f && into[0].Runs == 7 && Math.Abs(into[0].RunStrength - 1.1f) < Tolerance
                && into[0].RunDelayMin == 0.25f && into[0].RunDelayMax == 1.8f,
                $"VB3-GIB: a gib at arm's length must throw the heavy spray, 0.95 across over 0.2 s, with seven runs (got {count} maps).");
            assert(into[1].Map == VisorBloodMaps.SprayMixed && Math.Abs(into[1].OffsetX - 0.42f) < Tolerance && Math.Abs(into[1].OffsetY) < Tolerance
                && into[1].DelaySeconds == 0.05f && into[1].Size == 0.8f && into[1].Runs == 0
                && into[2].Map == VisorBloodMaps.SprayFine && Math.Abs(into[2].OffsetX - 0.8f) < Tolerance && into[2].DelaySeconds == 0.1f && into[2].Size == 0.85f,
                "VB3-GIB: a gib at arm's length must follow with the mixed spray 0.42 along its travel 0.05 s later and the fine spray 0.80 along 0.10 s later.");

            var edgeRolls = new VisorBloodGoreRolls { Turn = 0f, MixedDrift = 0f, MixedTurn = 1f, FineDrift = 1f, FineTurn = 0f };
            VisorBloodModel.Gore(true, 1f, HalfPi, in edgeRolls, into);
            assert(Math.Abs(into[0].Rotation - (HalfPi - 0.1f)) < Tolerance && Math.Abs(into[1].OffsetX) < Tolerance
                && Math.Abs(into[1].OffsetY - (0.42f - 0.08f)) < Tolerance && Math.Abs(into[2].OffsetY - (0.8f + 0.08f)) < Tolerance
                && Math.Abs(into[1].Rotation - (HalfPi + 0.3f)) < Tolerance && Math.Abs(into[2].Rotation - (HalfPi - 0.3f)) < Tolerance,
                "VB3-GIB: the follow-ups must lie along the travel, drift up to 0.08 in y and turn up to 0.3 about it; the heavy spray up to 0.1.");

            // The turn about the travel at rolls 0 and 1: 0.17 either way for a burst that is not a gib, 0.15 for a middle or far gib.
            var lowTurn = new VisorBloodGoreRolls { Turn = 0f, MixedDrift = 0.5f, MixedTurn = 0.5f, FineDrift = 0.5f, FineTurn = 0.5f };
            var highTurn = new VisorBloodGoreRolls { Turn = 1f, MixedDrift = 0.5f, MixedTurn = 0.5f, FineDrift = 0.5f, FineTurn = 0.5f };
            VisorBloodModel.Gore(false, 1f, 1f, in lowTurn, into);
            float sprayLow = into[0].Rotation;
            VisorBloodModel.Gore(false, 1f, 1f, in highTurn, into);
            assert(Math.Abs(sprayLow - 0.83f) < Tolerance && Math.Abs(into[0].Rotation - 1.17f) < Tolerance,
                $"VB3-GIB: a burst that is not a gib must turn its spray 0.17 rad either way about its travel, back at roll 0 and on at roll 1 (got {sprayLow - 1f}, {into[0].Rotation - 1f}).");
            VisorBloodModel.Gore(true, 0.5f, 1f, in lowTurn, into);
            float middleLow = into[0].Rotation;
            VisorBloodModel.Gore(true, 0.5f, 1f, in highTurn, into);
            assert(Math.Abs(middleLow - 0.85f) < Tolerance && Math.Abs(into[0].Rotation - 1.15f) < Tolerance,
                $"VB3-GIB: a gib at middle nearness must turn its mixed spray 0.15 rad either way about its travel, back at roll 0 and on at roll 1 (got {middleLow - 1f}, {into[0].Rotation - 1f}).");
            VisorBloodModel.Gore(true, 0.1f, 1f, in lowTurn, into);
            float farLow = into[0].Rotation;
            VisorBloodModel.Gore(true, 0.1f, 1f, in highTurn, into);
            assert(Math.Abs(farLow - 0.85f) < Tolerance && Math.Abs(into[0].Rotation - 1.15f) < Tolerance,
                $"VB3-GIB: a far gib must turn its fine spray 0.15 rad either way about its travel, back at roll 0 and on at roll 1 (got {farLow - 1f}, {into[0].Rotation - 1f}).");

            count = VisorBloodModel.Gore(true, 0.66f, 0f, in middleRolls, into);
            assert(count == 1 && into[0].Map == VisorBloodMaps.SprayMixed && Math.Abs(into[0].Size - 1.03f) < Tolerance && into[0].Runs == 3
                && into[0].RunStrength == 0.6f && into[0].RunDelayMin == 0.3f && into[0].RunDelayMax == 1.6f && into[0].SpreadSeconds == 0.17f,
                "VB3-GIB: a gib at near 0.66 (not past it) must throw the mixed spray with three runs.");
            count = VisorBloodModel.Gore(true, 0.33f, 0f, in middleRolls, into);
            assert(count == 1 && into[0].Map == VisorBloodMaps.SprayFine && Math.Abs(into[0].Size - 0.752f) < Tolerance && into[0].Runs == 0
                && into[0].SpreadSeconds == 0.14f && into[0].Strength == 0.9f,
                "VB3-GIB: a gib at near 0.33 or farther must throw the fine spray.");
            assert(VisorBloodModel.Gore(true, 1f, 0f, in middleRolls, new VisorBloodMapRequest[2]) == 0,
                "VB3-GIB: an event array too short for a near gib must get nothing.");

            // In the sim: maps and runs by nearness; runs never more than the map's start points.
            float[] nears = { 1f, 0.5f, 0.1f };
            int[] mapCounts = { 3, 1, 1 };
            int[] runCounts = { 7, 1, 0 };
            for (int i = 0; i < nears.Length; i++)
            {
                var sim = new VisorBloodSimModel(5);
                sim.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, nears[i], true, true, 0f, 0f, 0f, 0f, 0f, 0f));
                sim.Step(0f, 0f, Aspect, 0f, 0f, 1f);
                assert(sim.MapCount == mapCounts[i] && sim.RunCount == runCounts[i],
                    $"VB3-GIB: a gib at near {nears[i]} must place {mapCounts[i]} maps and {runCounts[i]} runs, got {sim.MapCount} and {sim.RunCount}.");
            }

            var spray = new VisorBloodSimModel(5);
            spray.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 1f, false, false, 0f, 0f, 0f, 0f, 0f, 0f));
            spray.Step(0f, 0f, Aspect, 0f, 0f, 1f);
            assert(spray.MapCount == 1 && spray.RunCount == 0,
                "VB3-GIB: a burst that is not a gib must place one map and no runs.");

            var timed = new VisorBloodSimModel(5);
            timed.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 1f, true, true, 0f, 0f, 0f, 0f, 0f, 0f));
            int heavyFirst = -1;
            int mixedFirst = -1;
            int fineFirst = -1;
            for (int frame = 0; frame < 30; frame++)
            {
                timed.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                for (int i = 0; i < timed.StampCount; i++)
                {
                    VisorBloodStamp stamp = timed.GetStamp(i);
                    if (stamp.Kind != VisorBloodStamp.KindMap)
                        continue;
                    int map = (int)stamp.By;
                    if (map == VisorBloodMaps.SprayHeavy && heavyFirst < 0)
                        heavyFirst = frame;
                    if (map == VisorBloodMaps.SprayMixed && mixedFirst < 0)
                        mixedFirst = frame;
                    if (map == VisorBloodMaps.SprayFine && fineFirst < 0)
                        fineFirst = frame;
                }
            }

            assert(heavyFirst == 0 && mixedFirst > heavyFirst && fineFirst > mixedFirst,
                $"VB3-GIB: a near gib's heavy spray must land first, then the mixed, then the fine (frames {heavyFirst}, {mixedFirst}, {fineFirst}).");

            float angle;
            assert(!VisorBloodModel.TryScreenAngle(0f, 0f, out angle) && !VisorBloodModel.TryScreenAngle(0.1f, 0.2f, out angle)
                && !VisorBloodModel.TryScreenAngle(float.NaN, 0.5f, out angle),
                "VB3-GIB: a spray moving less than the minimum lateral across the view (or NaN) must not travel along the glass.");
            assert(VisorBloodModel.TryScreenAngle(VisorBloodModel.MinLateral, 0f, out angle),
                "VB3-GIB: a spray moving exactly the minimum lateral across the view must travel along the glass.");
            float[][] quadrants =
            {
                new[] { 1f, 0f, 0f },
                new[] { 0f, 1f, HalfPi },
                new[] { -1f, 0f, (float)Math.PI },
                new[] { 0f, -1f, -HalfPi },
                new[] { 0.6f, 0.6f, (float)Math.PI / 4f },
            };
            foreach (float[] q in quadrants)
            {
                bool travels = VisorBloodModel.TryScreenAngle(q[0], q[1], out angle);
                assert(travels && Math.Abs(angle - q[2]) < Tolerance,
                    $"VB3-GIB: a spray moving ({q[0]}, {q[1]}) across the view must travel at atan2(y, x) = {q[2]} (got {angle}).");
            }
        }

        private static void TintsBecomeCreatureOptics(Action<bool, string> assert)
        {
            // pv's creature_optics (pv:1185-1196) of BloodVFX's drawn Bracken colour (0.152, 0.186, 0.076), the colour the
            // approved look was rendered with. The glass gets absorption +0.69 %, -1.20 %, -0.06 % and body colour -1.05 %,
            // 0 %, -4.4 % per channel from it; against each vector's largest channel every difference is under 0.8 %.
            float[] pvSigma = { 1.3772041f, 0.5889435f, 4.0838524f };
            float[] pvBody = { 0.1767720f, 0.24f, 0.0354389f };
            bool tinted = VisorBloodColourModel.TryCreature(0.32f, 0.44f, 0.06f, 1f, out VisorBloodOptics bracken);
            float sigmaSlack = 0.01f * 4.0838524f;
            float bodySlack = 0.01f * 0.24f;
            assert(tinted && Math.Abs(bracken.SigmaR - pvSigma[0]) <= sigmaSlack && Math.Abs(bracken.SigmaG - pvSigma[1]) <= sigmaSlack
                && Math.Abs(bracken.SigmaB - pvSigma[2]) <= sigmaSlack,
                $"VB3-COLOUR: the Bracken tint's absorption must differ from pv's for BloodVFX's drawn Bracken colour by at most 1 % of the largest channel, 0.041 (measured 0.23 %, 0.17 %, 0.06 % of it); got ({bracken.SigmaR}, {bracken.SigmaG}, {bracken.SigmaB}).");
            assert(Math.Abs(bracken.BodyR - pvBody[0]) <= bodySlack && Math.Abs(bracken.BodyG - pvBody[1]) <= bodySlack
                && Math.Abs(bracken.BodyB - pvBody[2]) <= bodySlack,
                $"VB3-COLOUR: the Bracken tint's body colour must differ from pv's for BloodVFX's drawn Bracken colour by at most 1 % of the largest channel, 0.0024 (measured 0.78 %, 0 %, 0.65 % of it; blue alone is 4.4 % below its own value); got ({bracken.BodyR}, {bracken.BodyG}, {bracken.BodyB}).");

            VisorBloodOptics human = VisorBloodColourModel.Human;
            foreach (float alpha in new[] { 0f, -1f, float.NaN })
            {
                bool creature = VisorBloodColourModel.TryCreature(0.32f, 0.44f, 0.06f, alpha, out VisorBloodOptics optics);
                assert(!creature && SameOptics(optics, human),
                    $"VB3-COLOUR: a tint of alpha {alpha} must be the authored red, human blood.");
            }

            VisorBloodColourModel.TryCreature(float.NaN, 0.44f, float.NaN, 1f, out VisorBloodOptics nan);
            VisorBloodColourModel.TryCreature(0f, 0f, 0f, 1f, out VisorBloodOptics black);
            assert(Finite(nan) && Finite(black) && black.SigmaR == black.SigmaG && black.SigmaG == black.SigmaB && black.BodyR == 0f,
                "VB3-COLOUR: NaN channels and a black tint must give finite optics; black a neutral dark liquid.");
            VisorBloodColourModel.TryCreature(1f, 1f, 1f, 1f, out VisorBloodOptics white);
            assert(Math.Abs(white.SigmaR - white.SigmaG) < 0.000001f && Math.Abs(white.SigmaG - white.SigmaB) < 0.000001f,
                "VB3-COLOUR: a white tint must absorb the three channels equally.");
            bool red = VisorBloodColourModel.TryCreature(1f, 0f, 0f, 1f, out VisorBloodOptics redOptics);
            assert(red && redOptics.SigmaR < redOptics.SigmaG && redOptics.SigmaR < redOptics.SigmaB && redOptics.BodyR > redOptics.BodyG,
                "VB3-COLOUR: a red tint with alpha must take the creature path and absorb red least.");

            var sim = new VisorBloodSimModel(3);
            assert(SameOptics(sim.Creature, human),
                "VB3-COLOUR: before any tinted splash the creature colour must be human blood.");
            sim.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 0.1f, false, false, 0f, 0.32f, 0.44f, 0.06f, 1f, 0f));
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            bool brackenMix = sim.StampCount == 1 && sim.GetStamp(0).Cx == 1f;
            assert(SameOptics(sim.Creature, bracken) && brackenMix,
                "VB3-COLOUR: a tinted splash must set the creature colour and its blood take it (mix 1).");
            sim.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 0.1f, false, false, 0f, 1f, 0f, 0f, 1f, 0f));
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(SameOptics(sim.Creature, redOptics),
                "VB3-COLOUR: the latest tinted splash must replace the earlier creature colour.");
            sim.Wipe();
            sim.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 0.1f, false, false, 0f, 0.32f, 0.44f, 0.06f, 0f, 0f));
            sim.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, VisorBloodModel.MinStrength, 0f));
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            bool red0 = sim.StampCount == 2 && sim.GetStamp(0).Cx == 0f && sim.GetStamp(1).Cx == 0f;
            assert(red0 && SameOptics(sim.Creature, human),
                "VB3-COLOUR: an untinted splash and an own hit must be human red (mix 0) and leave the creature colour.");
        }

        private static bool SameOptics(VisorBloodOptics a, VisorBloodOptics b) =>
            a.SigmaR == b.SigmaR && a.SigmaG == b.SigmaG && a.SigmaB == b.SigmaB && a.BodyR == b.BodyR && a.BodyG == b.BodyG && a.BodyB == b.BodyB;

        private static bool Finite(VisorBloodOptics o) =>
            !float.IsNaN(o.SigmaR + o.SigmaG + o.SigmaB + o.BodyR + o.BodyG + o.BodyB)
            && !float.IsInfinity(o.SigmaR + o.SigmaG + o.SigmaB + o.BodyR + o.BodyG + o.BodyB);

        private static void TheCreatureShareFollowsTheBlood(Action<bool, string> assert)
        {
            var redOverCreature = new VisorBloodTexel(0.5f, 2f, 0f, 1f);
            VisorBloodModel.Commit(ref redOverCreature, 0.5f, 0f, 0f, 1f);
            var creatureOverRed = new VisorBloodTexel(0.5f, 2f, 0f, 0f);
            VisorBloodModel.Commit(ref creatureOverRed, 0.5f, 0f, 1f, 1f);
            assert(Math.Abs(redOverCreature.Share - 0.5f) < Tolerance && Math.Abs(creatureOverRed.Share - 0.5f) < Tolerance,
                $"VB3-SHARE: equal blood over equal blood must share the pixel half and half ({redOverCreature.Share}, {creatureOverRed.Share}).");
            var thickRed = new VisorBloodTexel(0.1f, 2f, 0f, 1f);
            VisorBloodModel.Commit(ref thickRed, 1f, 0f, 0f, 1f);
            assert(thickRed.Share > 0f && thickRed.Share < 0.1f,
                $"VB3-SHARE: thick red over thin creature blood must be mostly red, got {thickRed.Share}.");
            var onGlass = new VisorBloodTexel(0f, 99f, 0f, 0f);
            VisorBloodModel.Commit(ref onGlass, 0.3f, 0f, 1f, 1f);
            assert(onGlass.Share == 1f,
                "VB3-SHARE: blood on clear glass must take its own colour.");
            var faint = new VisorBloodTexel(0.5f, 2f, 0f, 0f);
            VisorBloodModel.Commit(ref faint, 0.00005f, 0f, 1f, 1f);
            assert(faint.Share == 0f,
                "VB3-SHARE: a stamp thinner than 0.0001 must leave the share.");

            var bead = new VisorBloodTexel(0f, 99f, 0f, 0f);
            VisorBloodModel.Commit(ref bead, 0f, 0.1f, 1f, 1f);
            var full = new VisorBloodTexel(0f, 99f, 0f, 0f);
            VisorBloodModel.Commit(ref full, 0f, 0.95f, 1f, 1f);
            assert(Math.Abs(bead.Share - 0.4f) < Tolerance && full.Share == 1f && full.Bead == 0.95f,
                $"VB3-SHARE: a live bead must move the share by saturate(4 x bead) a 1/60 s step ({bead.Share}, {full.Share}).");

            float[] shares = new float[3];
            int[] rates = { 30, 60, 144 };
            for (int i = 0; i < rates.Length; i++)
            {
                float dt = 1f / rates[i];
                float p = VisorBloodModel.StepPower(dt);
                var texel = new VisorBloodTexel(0f, 99f, 0f, 0f);
                int frames = (int)Math.Round(0.5f * rates[i]);
                for (int frame = 0; frame < frames; frame++)
                {
                    texel = VisorBloodModel.PaintBase(texel, 0.5f, 0f, dt, 0f);
                    VisorBloodModel.Commit(ref texel, 0f, 0.01f, 1f, p);
                }

                shares[i] = texel.Share;
            }

            assert(Math.Abs(shares[0] - shares[1]) < Tolerance && Math.Abs(shares[2] - shares[1]) < Tolerance && shares[1] > 0.5f && shares[1] < 0.9f,
                $"VB3-SHARE: a bead held for 0.5 s must give the same share at 30, 60 and 144 frames a second ({shares[0]}, {shares[1]}, {shares[2]}).");
        }

        private static void StampsLandWhereTheHelmetIs(Action<bool, string> assert)
        {
            float[] offsets = { 0f, 0.05f, -0.1f };
            float[] scales = { 0.8f, 1f, 1.5f };
            bool roundTrip = true;
            foreach (float offset in offsets)
            foreach (float scale in scales)
            foreach (float h in new[] { 0f, 0.3f, 1f })
                roundTrip &= Math.Abs(VisorHelmetSpaceModel.HelmetCoordinate(VisorHelmetSpaceModel.ScreenCoordinate(h, offset, scale), offset, scale) - h) < 0.00001f;
            assert(roundTrip,
                "VB3-HELMET: helmet to screen and back must return the helmet coordinate.");
            assert(Math.Abs(VisorHelmetSpaceModel.HelmetCoordinate(0.37f, 0f, 1f) - 0.37f) < 0.000001f
                && Math.Abs(VisorHelmetSpaceModel.ScreenCoordinate(0.37f, 0f, 1f) - 0.37f) < 0.000001f,
                "VB3-HELMET: with the helmet at rest screen and helmet space must be the same.");

            var rest = new VisorBloodSimModel(2);
            rest.Enqueue(VisorBloodRequest.OwnHit(0.6f, 0.4f, VisorBloodModel.MinStrength, 0f));
            rest.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            VisorBloodStamp still = rest.GetStamp(0);
            assert(Math.Abs(still.Ax - 0.6f * Aspect) < 0.00001f && Math.Abs(still.Ay - 0.4f) < 0.00001f,
                $"VB3-HELMET: with the helmet at rest a hit must land at its screen point ({still.Ax}, {still.Ay}).");

            var moved = new VisorBloodSimModel(2);
            moved.Enqueue(VisorBloodRequest.OwnHit(0.6f, 0.4f, VisorBloodModel.MinStrength, 0f));
            moved.Step(Frame, 0f, Aspect, 0.05f, -0.03f, 1.2f);
            VisorBloodStamp shifted = moved.GetStamp(0);
            float expectedX = ((0.6f - 0.5f - 0.05f) / 1.2f + 0.5f) * Aspect;
            float expectedY = (0.4f - 0.5f + 0.03f) / 1.2f + 0.5f;
            assert(Math.Abs(shifted.Ax - expectedX) < 0.00001f && Math.Abs(shifted.Ay - expectedY) < 0.00001f,
                $"VB3-HELMET: with the helmet moved a hit must land on the helmet where the screen point is ({shifted.Ax}, {shifted.Ay}; expected {expectedX}, {expectedY}).");

            // The rig swayed and rolled: the composite shows the canvas at a screen point's rest pose (VisorRigHelmetUv), so
            // the stamp, taken back to the screen as the composite places it (VisorRigScreenUv: rolled about the frame
            // centre, then the sway added), must be at the hit's screen point, and away from where the rig at rest puts it.
            const float rigX = 0.02f;
            const float rigY = -0.015f;
            const float roll = 0.04f;
            var swayed = new VisorBloodSimModel(2);
            swayed.Enqueue(VisorBloodRequest.OwnHit(0.6f, 0.4f, VisorBloodModel.MinStrength, 0f));
            swayed.Step(Frame, 0f, Aspect, 0.05f, -0.03f, 1.2f, rigX, rigY, roll);
            VisorBloodStamp turned = swayed.GetStamp(0);
            float restX = (VisorHelmetSpaceModel.ScreenCoordinate(turned.Ax / Aspect, 0.05f, 1.2f) - 0.5f) * Aspect;
            float restY = VisorHelmetSpaceModel.ScreenCoordinate(turned.Ay, -0.03f, 1.2f) - 0.5f;
            float c = (float)Math.Cos(roll);
            float s = (float)Math.Sin(roll);
            float shownU = 0.5f + (c * restX - s * restY + rigX) / Aspect;
            float shownV = 0.5f + s * restX + c * restY + rigY;
            assert(Math.Abs(shownU - 0.6f) < 0.00001f && Math.Abs(shownV - 0.4f) < 0.00001f
                && Math.Abs(turned.Ax - shifted.Ax) + Math.Abs(turned.Ay - shifted.Ay) > 0.01f,
                $"VB3-HELMET: with the helmet rig swayed and rolled a hit must show at its screen point (shows at {shownU}, {shownV}; stamp {turned.Ax}, {turned.Ay}, at rest {shifted.Ax}, {shifted.Ay}).");
        }

        private static void ActiveWhileBloodCanShow(Action<bool, string> assert)
        {
            var sim = new VisorBloodSimModel(3);
            assert(!sim.HasContent && sim.ClearPending,
                "VB3-ACTIVE: a new sim must be dormant and ask for a canvas clear.");
            sim.AcknowledgeClear();
            sim.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.6f, 1f, 0f));
            assert(sim.HasContent,
                "VB3-ACTIVE: a queued request must make the blood active.");

            int lastStamp = -1;
            int dormant = -1;
            bool activeWhilePending = true;
            bool clearedEarly = false;
            bool clearedAtDormancy = false;
            for (int frame = 1; frame <= 60 * 30; frame++)
            {
                sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                if (sim.StampCount > 0)
                    lastStamp = frame;
                if ((sim.MapCount > 0 || sim.RunCount > 0) && !sim.HasContent)
                    activeWhilePending = false;
                if (!sim.HasContent)
                {
                    dormant = frame;
                    clearedAtDormancy = sim.ClearPending;
                    break;
                }

                clearedEarly |= sim.ClearPending;
            }

            float quiet = (dormant - lastStamp) * Frame;
            assert(activeWhilePending,
                "VB3-ACTIVE: the blood must stay active while a map or a run is waiting or moving.");
            assert(dormant > 0 && quiet >= VisorBloodModel.ContentSeconds - 0.001f && quiet <= VisorBloodModel.ContentSeconds + Frame + 0.001f,
                $"VB3-ACTIVE: the blood must go dormant {VisorBloodModel.ContentSeconds} s after the last stamp, give or take a frame (got {quiet} s).");
            assert(clearedAtDormancy && !clearedEarly,
                "VB3-ACTIVE: going dormant must ask for a canvas clear, and not before.");

            var clock = new VisorBloodSimModel(1);
            var texel = new VisorBloodTexel(VisorBloodModel.MaxThickness, 0f, 0f, 0f);
            float goneAt = float.NaN;
            for (int frame = 1; frame <= 60 * 20; frame++)
            {
                clock.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
                texel = VisorBloodModel.PaintBase(texel, 0.5f, 0f, Frame, clock.AgeStep);
                if (texel.Thickness <= 0f)
                {
                    goneAt = frame * Frame;
                    break;
                }
            }

            assert(goneAt < VisorBloodModel.ContentSeconds,
                $"VB3-ACTIVE: the thickest fresh blood must be worn to nothing before the blood goes dormant ({goneAt} s against {VisorBloodModel.ContentSeconds} s).");

            var ring = new VisorBloodSimModel(2);
            bool accepted = true;
            for (int i = 0; i < 9; i++)
                accepted &= ring.Enqueue(VisorBloodRequest.OwnHit(0.1f + 0.05f * i, 0.5f, VisorBloodModel.MinStrength, 0f));
            assert(accepted && ring.QueuedCount == VisorBloodSimModel.MaxQueued,
                $"VB3-ACTIVE: a ninth request must be taken and the ring hold {VisorBloodSimModel.MaxQueued}, got {ring.QueuedCount}.");
            ring.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            bool oldestDropped = ring.StampCount == 8;
            for (int i = 0; i < ring.StampCount; i++)
                oldestDropped &= Math.Abs(ring.GetStamp(i).Ax - (0.15f + 0.05f * i) * Aspect) < 0.00001f;
            assert(oldestDropped && ring.QueuedCount == 0,
                "VB3-ACTIVE: a full ring must drop the oldest request and land the rest in order.");

            var aged = new VisorBloodSimModel(2);
            aged.Enqueue(VisorBloodRequest.OwnHit(0.25f, 0.5f, VisorBloodModel.MinStrength, 0f));
            aged.Enqueue(VisorBloodRequest.OwnHit(0.75f, 0.5f, VisorBloodModel.MinStrength, 0.15f));
            aged.Step(Frame, 0.6f, Aspect, 0f, 0f, 1f);
            assert(aged.MapCount == 1 && aged.StampCount == 1 && Math.Abs(aged.GetStamp(0).Ax - 0.75f * Aspect) < 0.00001f,
                $"VB3-ACTIVE: a request older than {VisorBloodSimModel.MaxRequestAgeSeconds} s when it lands must be dropped and a fresh one kept.");

            var refused = new VisorBloodSimModel(2);
            assert(!refused.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, 0f, 0f)) && !refused.Enqueue(VisorBloodRequest.OwnHit(float.NaN, 0.5f, 1f, 0f))
                && !refused.Enqueue(VisorBloodRequest.OwnHit(0.5f, float.NaN, 1f, 0f))
                && !refused.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, float.NaN, true, false, 0f, 0f, 0f, 0f, 0f, 0f))
                && refused.QueuedCount == 0,
                "VB3-ACTIVE: an own hit with no strength, a NaN place or gore with a NaN nearness must not be queued.");
            assert(refused.Enqueue(VisorBloodRequest.Splash(0.5f, 0.5f, 0f, false, false, 0f, 0f, 0f, 0f, 0f, 0f)),
                "VB3-ACTIVE: gore at the edge of its range (near 0) must be queued.");
        }

        private static void WipeEmptiesEverythingAndAsksForAClear(Action<bool, string> assert)
        {
            var sim = new VisorBloodSimModel(4);
            sim.AcknowledgeClear();
            sim.Enqueue(VisorBloodRequest.Splash(0.4f, 0.6f, 1f, true, true, 0f, 0.32f, 0.44f, 0.06f, 1f, 0f));
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            sim.Enqueue(VisorBloodRequest.OwnHit(0.5f, 0.5f, 1f, 0f));
            assert(sim.QueuedCount == 1 && sim.MapCount > 0 && sim.RunCount > 0 && sim.StampCount > 0 && sim.AgeStep > 0f && sim.HasContent
                && !SameOptics(sim.Creature, VisorBloodColourModel.Human),
                "VB3-OFF: the sim must hold a request, maps, runs, stamps, an age step and a creature colour before the wipe (row setup).");

            sim.Wipe();
            assert(sim.QueuedCount == 0 && sim.MapCount == 0 && sim.RunCount == 0 && sim.StampCount == 0 && sim.AgeStep == 0f && !sim.HasContent
                && SameOptics(sim.Creature, VisorBloodColourModel.Human),
                "VB3-OFF: a wipe must empty the queue, the maps and the runs, end the content and return to human blood.");
            assert(sim.ClearPending,
                "VB3-OFF: a wipe must ask for a canvas clear.");
            sim.Step(Frame, 0f, Aspect, 0f, 0f, 1f);
            assert(sim.StampCount == 0 && !sim.HasContent,
                "VB3-OFF: a wiped sim must hand out nothing when it steps.");
            sim.AcknowledgeClear();
            assert(!sim.ClearPending,
                "VB3-OFF: acknowledging the clear must clear the pending flag.");
        }

        private static void StaleGapIsOnlyAboveTheLimit(Action<bool, string> assert)
        {
            float limit = VisorBloodSimModel.MaxTickGapSeconds;
            assert(!VisorBloodSimModel.IsStaleGap(5f, 5f) && !VisorBloodSimModel.IsStaleGap(5f, 5f + 0.5f * limit)
                && !VisorBloodSimModel.IsStaleGap(5f, 5f + limit),
                "VB2-GAP: a gap up to the limit between two stage reads must not wipe the blood.");
            assert(VisorBloodSimModel.IsStaleGap(5f, 5f + limit + 0.01f) && VisorBloodSimModel.IsStaleGap(5f, 500f),
                "VB2-GAP: a gap above the limit must wipe the blood.");
            assert(!VisorBloodSimModel.IsStaleGap(-1f, 500f) && !VisorBloodSimModel.IsStaleGap(-0.001f, 0.5f),
                "VB2-GAP: with no earlier read (a negative last tick) there is no gap to wipe for.");
            assert(VisorBloodSimModel.IsStaleGap(0f, limit + 0.01f),
                "VB2-GAP: a last read at time 0 is a real read and must count.");
            assert(!VisorBloodSimModel.IsStaleGap(float.NaN, 5f) && !VisorBloodSimModel.IsStaleGap(5f, float.NaN),
                "VB2-GAP: a NaN time must not read as a gap.");
        }

        private static void TheKeyIsOnInAFreshConfig(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-visor-blood-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                bool alreadyBound = VisorBloodSettings.VisorBlood != null;
                if (!alreadyBound)
                    assert(!VisorBloodSettings.Enabled, "VB-DEFAULT: visor blood must remain disabled before config binding.");
                var config = new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false);
                VisorBloodSettings.BindConfig(config);
                ConfigEntry<bool> entry = VisorBloodSettings.VisorBlood;
                if (!alreadyBound)
                    assert(entry != null && entry.Value && VisorBloodSettings.Enabled,
                        "VB-DEFAULT: a fresh config must leave both the Visor Blood key and its effective setting on.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
