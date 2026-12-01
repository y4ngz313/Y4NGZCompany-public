using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Contracts.ObjectiveHints;
using Core = Y4NGZCompany.ShipSystems.Rendering.Outlines.OutlineHaloStyle;

namespace OutlineHaloStyleRegression
{
    /// <summary>
    /// The stepped halo's style table lives in Y4NGZCore's Unity-free <c>OutlineHaloStyle</c>; LethalCCTV, the turret and
    /// Contracted's objective hints all draw through it. This suite pins every constant, palette byte, band radius,
    /// curve key and envelope function against the numbers in <c>docs/CCTV_OPERATIONS.md</c> ("Outline effect"),
    /// pins that Contracted's hints draw on Core's Blue channel (<c>docs/ui-presentation/03-layout-and-motion.md</c>),
    /// and pins the visibility tolerance Core's effect hands the mask shader, per consumer, through the shader's own
    /// test (the turret's in <c>docs/SHIP_TURRET.md</c>). Which pixels the shader draws, and in which colour, needs
    /// a running game.
    /// </summary>
    internal static class Program
    {
        private const float Epsilon = 1e-4f;
        // The turret's ViewDistanceMetres: its camera's far clip and its outline reach.
        private const float TurretReachMetres = 260f;
        // The largest gap an offline HDRP 14.0.8 probe measured between the mask's depth and the display's depth.
        private const float DisplayDepthMismatchMetres = 0.0036f;
        private static readonly List<string> Failures = new List<string>();
        private static int _checks;

        private static int Main()
        {
            CheckConstants();
            CheckPalette();
            CheckBandRadii();
            CheckCurves();
            CheckInversePopIn();
            CheckOpacity();
            CheckFadeFinished();
            CheckCoreChannelMapping();
            CheckCoreDepthTolerance();
            CheckContractedHintMapping();

            if (Failures.Count > 0)
            {
                foreach (string failure in Failures)
                    Console.Error.WriteLine("FAIL: " + failure);
                Console.Error.WriteLine($"OUTLINE HALO STYLE CHECKS FAILED: {Failures.Count} of {_checks}");
                return 1;
            }

            Console.WriteLine("OUTLINE HALO STYLE CHECKS PASSED");
            return 0;
        }

        private static void Check(bool ok, string message)
        {
            _checks++;
            if (!ok)
                Failures.Add(message);
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < Epsilon;
        }

        private static bool Same<T>(IReadOnlyList<T> a, params T[] b) where T : IEquatable<T>
        {
            return a.Count == b.Length && a.Zip(b, (x, y) => x.Equals(y)).All(equal => equal);
        }

        private static bool SameFloats(IReadOnlyList<float> actual, params float[] expected)
        {
            return actual.Count == expected.Length && actual.Zip(expected, Near).All(equal => equal);
        }

        // The style table.
        private static void CheckConstants()
        {
            Check(Core.ReferenceTargetHeight == 520, "Core: bands are authored at a 520 px target");
            Check(Core.NearBandPixels == 2 && Core.FarBandPixels == 4, "Core: reference bands are 2 / 4 px");
            Check(Core.MaxNearBandPixels == 4 && Core.MaxFarBandPixels == 8, "Core: band caps are 4 / 8 px");
            Check(Core.NearAlpha == 0.45f && Core.FarAlpha == 0.18f, "Core: band alphas are 0.45 near, 0.18 far");
            Check(Core.HiddenAlphaFactor == 0.40f, "Core: a hidden part draws at 0.40 of its band alpha");
            Check(Core.HiddenDepthToleranceFraction == 0.02f && Core.HiddenDepthToleranceMetres == 0.05f,
                "Core: a fragment is visible up to 2% of the scene's depth plus 0.05 m behind it");
            Check(Core.OccupancyBlockPixels == 8, "Core: the occupancy grid is 8 px blocks");
            Check(Core.PopInSeconds == 0.45f && Core.FadeOutSeconds == 0.2333f,
                "Core: pop-in lasts 0.45 s and fade-out 0.2333 s (the vanilla scan-node clips)");
            Check(SameFloats(Core.PopInKeyTimes, 0f, 0.0667f, 0.25f, 0.45f)
                && SameFloats(Core.PopInKeyValues, 0f, 0.3f, 0.8425f, 1f),
                "Core: pop-in keys are (0,0) (0.0667,0.3) (0.25,0.8425) (0.45,1)");
            Check(SameFloats(Core.FadeKeyTimes, 0f, 0.0333f, 0.1167f, 0.2333f)
                && SameFloats(Core.FadeKeyValues, 1f, 1f, 0.3f, 0f),
                "Core: fade keys are (0,1) (0.0333,1) (0.1167,0.3) (0.2333,0)");
            Check(Core.PopInKeyTimes[Core.PopInKeyTimes.Count - 1] == Core.PopInSeconds
                && Core.FadeKeyTimes[Core.FadeKeyTimes.Count - 1] == Core.FadeOutSeconds,
                "Core: the curves end exactly at PopInSeconds and FadeOutSeconds");
        }

        private static void CheckPalette()
        {
            Check(Same<byte>(Core.Red, 255, 10, 0), "Core: Red is sRGB 255,10,0");
            Check(Same<byte>(Core.Blue, 0, 178, 255), "Core: Blue is sRGB 0,178,255");
            Check(Same<byte>(Core.Green, 88, 255, 0), "Core: Green is sRGB 88,255,0");
        }

        private static void CheckBandRadii()
        {
            (int height, int near, int far)[] table =
            {
                (520, 2, 4), (576, 2, 4), (384, 1, 3), (1080, 4, 8), (260, 1, 2), (128, 1, 2), (2160, 4, 8),
            };
            foreach ((int height, int near, int far) in table)
            {
                Core.BandRadii(height, out int actualNear, out int actualFar);
                Check(actualNear == near && actualFar == far,
                    $"Core: a {height} px target gets bands {near}/{far}, got {actualNear}/{actualFar}");
            }

            bool ordered = true;
            for (int height = -10; height <= 4400; height++)
            {
                Core.BandRadii(height, out int near, out int far);
                ordered &= near >= 1 && near <= Core.MaxNearBandPixels && far > near && far <= Core.MaxFarBandPixels;
            }
            Check(ordered, "Core: every target height keeps 1 <= near <= 4, near < far <= 8");

            // Rounding: near = floor(2 * h / 520 + 0.5) reaches 3 at h = 650 (2 * 1.25 + 0.5 = 3).
            Core.BandRadii(649, out int nearBelow, out _);
            Core.BandRadii(650, out int nearAt, out _);
            Check(nearBelow == 2 && nearAt == 3, "Core: the near band steps 2 -> 3 between 649 and 650 px");
        }

        private static void CheckCurves()
        {
            (float t, float value)[] popIn =
            {
                (-1f, 0f), (0f, 0f), (0.0667f, 0.3f), (0.25f, 0.8425f), (0.45f, 1f), (5f, 1f),
                (0.03335f, 0.15f), (0.15835f, 0.57125f), (0.35f, 0.92125f),
                (float.NaN, 0f),
            };
            foreach ((float t, float value) in popIn)
                Check(Near(Core.PopIn(t), value), $"Core: PopIn({t}) is {value}, got {Core.PopIn(t)}");

            (float t, float value)[] fade =
            {
                (-1f, 1f), (0f, 1f), (0.0333f, 1f), (0.1167f, 0.3f), (0.2333f, 0f), (5f, 0f),
                (0.075f, 0.65f), (0.175f, 0.15f),
            };
            foreach ((float t, float value) in fade)
                Check(Near(Core.Fade(t), value), $"Core: Fade({t}) is {value}, got {Core.Fade(t)}");
            Check(Near(Core.Fade(float.NaN), 0f), $"Core: Fade(NaN) is 0, got {Core.Fade(float.NaN)}");

            bool popInRises = true, fadeFalls = true;
            for (float t = -0.05f; t < 0.6f; t += 0.0013f)
            {
                popInRises &= Core.PopIn(t + 0.0013f) >= Core.PopIn(t) - 1e-6f;
                fadeFalls &= Core.Fade(t + 0.0013f) <= Core.Fade(t) + 1e-6f;
            }
            Check(popInRises, "Core: PopIn never falls");
            Check(fadeFalls, "Core: Fade never rises");
        }

        private static void CheckInversePopIn()
        {
            (float opacity, float t)[] inverse =
            {
                (-0.5f, 0f), (0f, 0f), (0.3f, 0.0667f), (0.57125f, 0.15835f), (0.8425f, 0.25f), (1f, 0.45f), (2f, 0.45f),
                (float.NaN, 0f),
            };
            foreach ((float opacity, float t) in inverse)
                Check(Near(Core.InversePopIn(opacity), t), $"Core: InversePopIn({opacity}) is {t}, got {Core.InversePopIn(opacity)}");

            bool roundTrips = true;
            foreach (float opacity in new[] { 0.05f, 0.1f, 0.3f, 0.5f, 0.8425f, 0.9f, 0.99f })
                roundTrips &= Near(Core.PopIn(Core.InversePopIn(opacity)), opacity);
            for (float t = 0f; t <= 0.45f; t += 0.01f)
                roundTrips &= Near(Core.InversePopIn(Core.PopIn(t)), t);
            Check(roundTrips, "Core: PopIn and InversePopIn round-trip");
        }

        private static void CheckOpacity()
        {
            // Hold: the pop-in clock from shownAt, never restarted by a longer hold.
            Check(Near(Core.Opacity(10f, 10f, 12f), 0f), "Core: opacity is 0 the moment a target appears");
            Check(Near(Core.Opacity(9f, 10f, 12f), 0f), "Core: opacity is 0 before the target appears");
            Check(Near(Core.Opacity(10.0667f, 10f, 12f), 0.3f) && Near(Core.Opacity(10.25f, 10f, 12f), 0.8425f),
                "Core: the pop-in is on the vanilla curve while the hold lasts");
            Check(Near(Core.Opacity(10.45f, 10f, 12f), 1f) && Near(Core.Opacity(11.5f, 10f, 12f), 1f)
                && Near(Core.Opacity(12f, 10f, 12f), 1f),
                "Core: opacity holds at 1 from the end of the pop-in through the end of the hold");
            Check(Near(Core.Opacity(10.25f, 10f, 12f), Core.Opacity(10.25f, 10f, 30f)),
                "Core: a longer hold does not restart or slow the pop-in");

            // Fade from a full pop-in.
            Check(Near(Core.Opacity(12.0333f, 10f, 12f), 1f) && Near(Core.Opacity(12.075f, 10f, 12f), 0.65f)
                && Near(Core.Opacity(12.1167f, 10f, 12f), 0.3f) && Near(Core.Opacity(12.2333f, 10f, 12f), 0f),
                "Core: a held target fades on the vanilla fade curve and is dark after 0.2333 s");

            // Fade from a partial level: the fade scales the level the pop-in had reached.
            Check(Near(Core.Opacity(0.0667f + 0.075f, 0f, 0.0667f), 0.3f * 0.65f)
                && Near(Core.Opacity(0.0667f + 0.1167f, 0f, 0.0667f), 0.3f * 0.3f)
                && Near(Core.Opacity(0.0667f + 0.0333f, 0f, 0.0667f), 0.3f),
                "Core: a target released at opacity 0.3 fades from 0.3, not from 1");
            Check(Near(Core.Opacity(0.25f + 0.075f, 0f, 0.25f), 0.8425f * 0.65f),
                "Core: a target released at opacity 0.8425 fades from 0.8425");

            // Resume without a jump: a request during the fade restarts the pop-in at the level the fade left.
            (float shownAt, float holdUntil, float now)[] resumes =
            {
                (0f, 0.0667f, 0.0667f + 0.075f),
                (0f, 0.25f, 0.25f + 0.1f),
                (0f, 2f, 2.1f),
                (0f, 2f, 2.2f),
                (3f, 3.1f, 3.1f + 0.05f),
            };
            foreach ((float shownAt, float holdUntil, float now) in resumes)
            {
                float level = Core.Opacity(now, shownAt, holdUntil);
                float resumedShownAt = now - Core.InversePopIn(level);
                float newHold = now + 5f;
                float resumed = Core.Opacity(now, resumedShownAt, newHold);
                bool rises = true;
                float last = resumed;
                for (float t = now + 0.01f; t <= now + 0.5f; t += 0.01f)
                {
                    float value = Core.Opacity(t, resumedShownAt, newHold);
                    rises &= value >= last - 1e-6f;
                    last = value;
                }
                Check(Near(resumed, level),
                    $"Core: a request mid-fade (shown {shownAt}, hold {holdUntil}, now {now}) resumes at {level}, got {resumed}");
                Check(rises && Near(last, 1f),
                    $"Core: after resuming mid-fade (now {now}) the opacity only rises, and reaches 1 within the pop-in");
            }

            bool bounded = true;
            for (float now = -1f; now < 6f; now += 0.017f)
            {
                float value = Core.Opacity(now, 0.5f, 3f);
                bounded &= value >= -1e-6f && value <= 1f + 1e-6f;
            }
            Check(bounded, "Core: opacity stays in 0-1");

            float nan = float.NaN;
            Check(Near(Core.Opacity(nan, 10f, 12f), 0f) && Near(Core.Opacity(11f, nan, 12f), 0f)
                && Near(Core.Opacity(11f, 10f, nan), 0f) && Near(Core.Opacity(nan, nan, nan), 0f),
                "Core: a NaN clock, shownAt or holdUntil draws nothing");
        }

        private static void CheckFadeFinished()
        {
            Check(Core.FadeFinished(5f + 0.2335f, 5f) && Core.FadeFinished(8f, 5f),
                "Core: the fade has finished 0.2333 s after the hold");
            Check(!Core.FadeFinished(5f + 0.2330f, 5f) && !Core.FadeFinished(5f, 5f) && !Core.FadeFinished(4f, 5f),
                "Core: the fade has not finished before 0.2333 s, at the hold's end or before it");
            Check(Core.FadeFinished(Core.FadeOutSeconds, 0f), "Core: the fade finishes exactly at FadeOutSeconds");
            Check(Core.FadeFinished(float.NaN, 5f) && Core.FadeFinished(5f, float.NaN) && Core.FadeFinished(float.NaN, float.NaN),
                "Core: a NaN clock or hold ends the fade, so the target comes down");
        }

        // Core palette per channel 0 Red, 1 Green, 2 Blue (docs/CCTV_OPERATIONS.md, "Outline effect").
        private static void CheckCoreChannelMapping()
        {
            Check(Same<byte>(Core.ChannelColor(0), 255, 10, 0) && Same<byte>(Core.ChannelColor(1), 88, 255, 0)
                && Same<byte>(Core.ChannelColor(2), 0, 178, 255),
                "Core: channel 0 is Red (hostile), 1 Green (item), 2 Blue (player)");
            Check(Same<byte>(Core.ChannelColor(-1), 255, 10, 0) && Same<byte>(Core.ChannelColor(3), 255, 10, 0)
                && Same<byte>(Core.ChannelColor(99), 255, 10, 0),
                "Core: an unknown channel draws as channel 0, Red");
        }

        // The visibility tolerance per consumer, as Core's DepthTolerance returns it (OutlineEffect.EyeDepthParams passes
        // that pair to the mask shader as _Y4NGZHaloDepthParams z, w), through the shader's own test. The turret
        // (DepthTestAgainstDisplay) gets 5 mm and no distance fraction, so a part behind an occluder counts hidden at
        // every distance in its reach; every other effect keeps 2% plus 0.05 m.
        private static void CheckCoreDepthTolerance()
        {
            Core.DepthTolerance(true, out float turretFraction, out float turretMetres);
            Check(turretFraction == 0f && turretMetres == 0.005f && turretMetres == Core.DisplayDepthToleranceMetres,
                $"Core turret: the display-depth tolerance is (0, 0.005): 5 mm with no distance fraction, got ({turretFraction}, {turretMetres})");

            Core.DepthTolerance(false, out float feedFraction, out float feedMetres);
            Check(feedFraction == 0.02f && feedMetres == 0.05f
                && feedFraction == Core.HiddenDepthToleranceFraction && feedMetres == Core.HiddenDepthToleranceMetres,
                $"Core feeds: LethalCCTV feeds, squad ping and beacon keep (0.02, 0.05): 2% plus 0.05 m, got ({feedFraction}, {feedMetres})");

            foreach (float range in new[] { 5f, 50f, 100f, TurretReachMetres })
            {
                Check(!CountsVisible(range, range - 0.25f, turretFraction, turretMetres),
                    $"Core turret: a target at {range} m with an occluder 0.25 m in front counts hidden");
                Check(CountsVisible(range + DisplayDepthMismatchMetres, range, turretFraction, turretMetres),
                    $"Core turret: a visible surface at {range} m with a 3.6 mm display-depth mismatch counts visible");
                Check(CountsVisible(range, range, turretFraction, turretMetres),
                    $"Core turret: a surface exactly at the display's depth at {range} m counts visible");
            }

            bool hiddenAtEveryRange = true, mismatchVisibleAtEveryRange = true;
            for (int step = 1; step <= 5200; step++)
            {
                float range = step * 0.05f;
                hiddenAtEveryRange &= !CountsVisible(range + 0.01f, range, turretFraction, turretMetres);
                mismatchVisibleAtEveryRange &= CountsVisible(range + DisplayDepthMismatchMetres, range, turretFraction, turretMetres);
            }
            Check(hiddenAtEveryRange, "Core turret: a part 1 cm behind the display's depth counts hidden at every range up to 260 m");
            Check(mismatchVisibleAtEveryRange, "Core turret: a 3.6 mm display-depth mismatch counts visible at every range up to 260 m");

            // The feed tolerance, unchanged: 0.25 m of occluder hides a target only while 2% of the scene's depth
            // plus 0.05 m is under 0.25 m (scene depth under 10 m), so it counts hidden at 5 m and visible beyond.
            (float range, bool visible)[] feedOccluded = { (5f, false), (50f, true), (100f, true), (TurretReachMetres, true) };
            foreach ((float range, bool visible) in feedOccluded)
            {
                Check(CountsVisible(range, range - 0.25f, feedFraction, feedMetres) == visible,
                    $"Core feeds: a target at {range} m with an occluder 0.25 m in front counts {(visible ? "visible" : "hidden")}");
                Check(CountsVisible(range + DisplayDepthMismatchMetres, range, feedFraction, feedMetres),
                    $"Core feeds: a visible surface at {range} m with a 3.6 mm display-depth mismatch counts visible");
                float edge = range * 1.02f + 0.05f;
                Check(CountsVisible(edge - 0.001f, range, feedFraction, feedMetres)
                    && !CountsVisible(edge + 0.001f, range, feedFraction, feedMetres),
                    $"Core feeds: at {range} m a fragment is visible up to {edge} m and hidden beyond");
            }

            Check(!CountsVisible(float.NaN, 5f, turretFraction, turretMetres)
                && !CountsVisible(5f, float.NaN, turretFraction, turretMetres)
                && !CountsVisible(float.NaN, 5f, feedFraction, feedMetres),
                "Core: a NaN depth counts hidden (an ordered comparison with NaN is false)");
        }

        // The mask shader's visibility test, Y4NGZOutlineHaloMaskShader.shader in the Upgrades repository
        // (runtime-assets/source/outline-halo/): a fragment at eye depth fragEye over a scene at eye depth sceneEye
        // is visible when fragEye <= sceneEye * (1 + _Y4NGZHaloDepthParams.z) + _Y4NGZHaloDepthParams.w, with z, w the
        // (fraction, metres) pair Core's DepthTolerance returns.
        private static bool CountsVisible(float fragEye, float sceneEye, float fraction, float metres)
        {
            return fragEye <= sceneEye * (1f + fraction) + metres;
        }

        // Contracted draws every objective hint on Core's channel 2, Blue (docs/ui-presentation/03-layout-and-motion.md).
        private static void CheckContractedHintMapping()
        {
            Check(ObjectiveOutlineOwners.HintChannel == 2, "Contracted: every objective hint draws on Core channel 2");
            Check(Same<byte>(Core.ChannelColor(ObjectiveOutlineOwners.HintChannel), 0, 178, 255),
                "Contracted: the hint channel is Blue, sRGB 0,178,255");
        }
    }
}
