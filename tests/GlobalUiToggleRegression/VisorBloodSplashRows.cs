using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1789 (W4-F): which BloodVFX gore bursts splash the visor (own torso, reach, behind or off the view, spray
    /// direction), how often splashes land, and the on-by-default Visor Blood Splash row.
    /// #1863 D3: a gib burst splashes on distance alone, within 5 m, whichever way it sprays or you face.
    /// </summary>
    internal static class VisorBloodSplashRows
    {
        private const float Tolerance = 0.00001f;

        // The camera at the origin looks down +z; a burst "ahead" sits on the view centre at its distance.
        private static readonly Vector3 CameraAt = new Vector3(0f, 0f, 0f);
        private static readonly Vector3 Toward = new Vector3(0f, 0f, -1f);
        private static readonly Vector3 Away = new Vector3(0f, 0f, 1f);
        private static readonly Vector3 NoDirection = new Vector3(0f, 0f, 0f);
        // A body position far from every burst the other rows use, so the own-body rule never decides them.
        private static readonly Vector3 BodyFar = new Vector3(100f, -1.6f, 100f);

        internal static void Run(Action<bool, string> assert)
        {
            OwnTorsoNeverSplashes(assert);
            OwnBodyNeverSplashes(assert);
            ReachGrowsWithWeight(assert);
            BehindOrOffTheViewNeverSplashes(assert);
            OnlySprayTowardTheCameraSplashes(assert);
            NoDirectionKeepsTheFullReach(assert);
            EveryDistanceWithinReachSplashes(assert);
            GibSplashesWhicheverWayYouFace(assert);
            GibReachIsFiveMetresAtAnyWeight(assert);
            GibNeverSplashesTheOwnBody(assert);
            GibReportsItsDistance(assert);
            RateGateKeepsTheEarlierSplashes(assert);
            TheKeyIsOnInAFreshConfig(assert);
        }

        private static void OwnTorsoNeverSplashes(Action<bool, string> assert)
        {
            assert(!Ahead(0.5f, 1f, Toward).Hit,
                "VBS-TORSO: gore 0.5 m from the camera is the local player's own body and must not splash the visor.");
            assert(!Ahead(0.5f, 1f, NoDirection).Hit,
                "VBS-TORSO: gore with no direction 0.5 m from the camera must not splash the visor either.");
            assert(Ahead(0.7f, 1f, Toward).Hit,
                "VBS-TORSO: gore 0.7 m in front of the camera, spraying at it, must splash the visor.");
        }

        // The feet are 1.6 m under the camera at (0, 0, 0). Every origin below sits 0.85 to 0.95 m from the camera (past the torso
        // rule), in view, in range, and sprays at the camera, so only the own-body rule can decide it.
        private static void OwnBodyNeverSplashes(Action<bool, string> assert)
        {
            Vector3 feet = new Vector3(0f, -1.6f, 0f);
            assert(!BodyBurst(feet, new Vector3(0.3f, -0.8f, 0f)).Hit,
                "VBS-BODY: gore 0.3 m sideways from the player's feet and below the camera is the player's own wound and must not splash the visor.");
            assert(BodyBurst(feet, new Vector3(0.5f, -0.8f, 0f)).Hit,
                "VBS-BODY: gore 0.5 m sideways from the player's feet, past the body radius, must splash the visor.");
            assert(BodyBurst(feet, new Vector3(0.3f, 0.8f, 0f)).Hit,
                "VBS-BODY: gore 0.3 m sideways from the player's feet but above the camera must splash the visor.");
        }

        private static void ReachGrowsWithWeight(Action<bool, string> assert)
        {
            assert(Ahead(3.375f, 0.35f, Toward).Hit,
                "VBS-RANGE: a weight-0.35 burst must reach 3.375 m (2.5 m + 2.5 m x weight).");
            assert(!Ahead(3.5f, 0.35f, Toward).Hit,
                "VBS-RANGE: a weight-0.35 burst must not reach 3.5 m.");
            assert(Ahead(4.9f, 1f, Toward).Hit,
                "VBS-RANGE: a weight-1 burst must reach 4.9 m.");
            assert(!Ahead(5.1f, 1f, Toward).Hit,
                "VBS-RANGE: a weight-1 burst must not reach 5.1 m.");
            assert(!Ahead(5.1f, 2f, Toward).Hit && Ahead(4.9f, 2f, Toward).Hit,
                "VBS-RANGE: a weight above 1 must reach as far as weight 1 and no farther.");
        }

        private static void BehindOrOffTheViewNeverSplashes(Action<bool, string> assert)
        {
            Vector3 behind = new Vector3(0f, 0f, -2f);
            assert(!VisorBloodSplashModel.Evaluate(CameraAt, BodyFar, new Vector3(0.5f, 0.5f, -2f), behind, Away, 1f).Hit,
                "VBS-BEHIND: gore behind the camera (viewport depth below 0) must not splash the visor.");
            assert(!VisorBloodSplashModel.Evaluate(CameraAt, BodyFar, new Vector3(0.5f, 0.5f, 0f), behind, Away, 1f).Hit,
                "VBS-BEHIND: gore at viewport depth 0 must not splash the visor.");

            VisorBloodSplash edge = AtView(-0.05f, 0.5f);
            assert(edge.Hit && edge.Viewport.x == 0f && Math.Abs(edge.Viewport.y - 0.5f) < Tolerance,
                $"VBS-BEHIND: gore 0.05 of the view past the left edge is inside the margin and must splash at the edge (hit {edge.Hit}, x {edge.Viewport.x}).");
            assert(!AtView(-0.2f, 0.5f).Hit,
                "VBS-BEHIND: gore 0.2 of the view past the left edge must not splash the visor.");
            VisorBloodSplash top = AtView(0.5f, 1.05f);
            assert(top.Hit && top.Viewport.y == 1f,
                $"VBS-BEHIND: gore 0.05 of the view above the top edge must splash at the edge (hit {top.Hit}, y {top.Viewport.y}).");
            assert(!AtView(0.5f, 1.2f).Hit && !AtView(1.2f, 0.5f).Hit,
                "VBS-BEHIND: gore 0.2 of the view past the top or right edge must not splash the visor.");
        }

        private static void OnlySprayTowardTheCameraSplashes(Action<bool, string> assert)
        {
            assert(!Ahead(2f, 1f, Away).Hit,
                "VBS-SPRAY: gore spraying away from the camera must not splash the visor.");
            assert(!Ahead(2f, 1f, new Vector3(1f, 0f, 0f)).Hit,
                "VBS-SPRAY: gore spraying across the view must not splash the visor.");
            assert(!Ahead(2f, 1f, new Vector3((float)Math.Sqrt(0.99), 0f, -0.1f)).Hit,
                "VBS-SPRAY: gore spraying only 0.1 toward the camera (cosine) must not splash the visor.");

            assert(Ahead(2f, 1f, new Vector3(0f, 0f, -5f)).Hit && Ahead(2f, 1f, new Vector3(0f, 0f, -0.05f)).Hit,
                "VBS-SPRAY: gore spraying at the camera must splash whatever the direction's length (5 or 0.05).");
            assert(Ahead(2f, 1f, new Vector3((float)Math.Sqrt(0.91), 0f, -0.3f)).Hit,
                "VBS-SPRAY: gore spraying 0.3 toward the camera (cosine), above the 0.2 minimum, must splash the visor.");
        }

        private static void NoDirectionKeepsTheFullReach(Action<bool, string> assert)
        {
            assert(Ahead(2.5f, 1f, new Vector3(0.005f, 0f, 0f)).Hit,
                "VBS-OMNI: a direction shorter than 0.01 is no direction, so it must splash rather than be rejected as spraying across the view.");
            assert(Ahead(4.9f, 1f, NoDirection).Hit,
                "VBS-OMNI: gore with no direction must keep the reach of its full weight (4.9 m at weight 1).");
        }

        // Every distance from the torso radius to just inside the reach splashes, at every weight, with or without a
        // direction, and the hit reports that distance.
        private static void EveryDistanceWithinReachSplashes(Action<bool, string> assert)
        {
            assert(!Ahead(2f, 0f, Toward).Hit && !Ahead(2f, -1f, Toward).Hit && !Ahead(2f, float.NaN, Toward).Hit,
                "VBS-RANGE: a burst with no, negative or NaN weight must not splash the visor.");

            foreach (Vector3 direction in new[] { Toward, NoDirection })
            {
                for (int step = 1; step <= 20; step++)
                {
                    float weight = step * 0.05f;
                    float range = 2.5f + 2.5f * weight;
                    for (float distance = 0.6f; distance <= range - 0.01f; distance += 0.1f)
                    {
                        VisorBloodSplash splash = Ahead(distance, weight, direction);
                        assert(splash.Hit && Math.Abs(splash.Distance - distance) < Tolerance,
                            $"VBS-RANGE: weight {weight} at {distance:0.0} m, inside its reach, must splash and report its distance (hit {splash.Hit}, distance {splash.Distance}).");
                    }
                }
            }
        }

        private static void GibSplashesWhicheverWayYouFace(Action<bool, string> assert)
        {
            // Behind the camera WorldToViewportPoint mirrors the point (z below 0); "away" sprays away from the camera.
            Vector3 behindAway = new Vector3(0f, 0f, -1f);
            VisorBloodSplash behind = Gib(new Vector3(0.5f, 0.5f, -4f), new Vector3(0f, 0f, -4f), behindAway, 1f);
            assert(behind.Hit && behind.Viewport.x >= 0f && behind.Viewport.x <= 1f && behind.Viewport.y >= 0f && behind.Viewport.y <= 1f,
                $"VBS-GIB: a gib 4 m straight behind the camera, spraying away, must splash the visor on the view (hit {behind.Hit}, at {behind.Viewport.x}, {behind.Viewport.y}).");
            assert(!Gib(new Vector3(0.5f, 0.5f, -4f), new Vector3(0f, 0f, -4f), behindAway, 1f, false).Hit,
                "VBS-GIB: the same burst behind the camera that is not a gib must still not splash the visor.");

            // Behind and to the left: the projection mirrors it to the right of the view centre.
            VisorBloodSplash behindLeft = Gib(new Vector3(0.8f, 0.5f, -3f), new Vector3(-1f, 0f, -3f), NoDirection, 1f);
            assert(behindLeft.Hit && behindLeft.Viewport.x == 0f && Math.Abs(behindLeft.Viewport.y - 0.5f) < Tolerance,
                $"VBS-GIB: a gib behind and to the left of the camera must splash at the left edge, not the mirrored right (hit {behindLeft.Hit}, at {behindLeft.Viewport.x}, {behindLeft.Viewport.y}).");

            VisorBloodSplash offRight = Gib(new Vector3(1.6f, 0.5f, 2f), new Vector3(3f, 0f, 2f), new Vector3(1f, 0f, 0f), 1f);
            assert(offRight.Hit && offRight.Viewport.x == 1f && Math.Abs(offRight.Viewport.y - 0.5f) < Tolerance,
                $"VBS-GIB: a gib in front but far off the right of the view must splash at the right edge (hit {offRight.Hit}, at {offRight.Viewport.x}, {offRight.Viewport.y}).");

            VisorBloodSplash away = GibAhead(2f, 1f, Away);
            assert(away.Hit && Math.Abs(away.Viewport.x - 0.5f) < Tolerance && Math.Abs(away.Viewport.y - 0.5f) < Tolerance,
                $"VBS-GIB: a gib on the view spraying away from the camera must splash where it shows (hit {away.Hit}, at {away.Viewport.x}, {away.Viewport.y}).");
        }

        private static void GibReachIsFiveMetresAtAnyWeight(Action<bool, string> assert)
        {
            assert(GibAhead(4.9f, 0.35f, Away).Hit,
                "VBS-GIB: a weight-0.35 gib 4.9 m away must splash the visor; weight does not shrink a gib's reach.");
            assert(GibAhead(5f, 1f, Away).Hit,
                "VBS-GIB: a gib exactly 5 m away must splash the visor.");
            assert(!GibAhead(5.1f, 1f, Toward).Hit,
                "VBS-GIB: a gib 5.1 m away must not splash the visor.");
            assert(!GibAhead(6f, 1f, Toward).Hit,
                "VBS-GIB: a gib 6 m away, on the view and spraying straight at the camera, must not splash the visor.");
        }

        private static void GibNeverSplashesTheOwnBody(Action<bool, string> assert)
        {
            assert(!GibAhead(VisorBloodSplashModel.OwnTorsoMetres - 0.1f, 1f, Toward).Hit,
                "VBS-GIB: a gib nearer the camera than the torso radius is the local player's own body and must not splash the visor.");

            Vector3 feet = new Vector3(0f, -1.6f, 0f);
            assert(!VisorBloodSplashModel.Evaluate(CameraAt, feet, new Vector3(0.5f, 0.5f, 2f), new Vector3(0.3f, -0.8f, 0f), NoDirection, 1f, true).Hit,
                "VBS-GIB: a gib 0.3 m sideways from the player's feet and below the camera is the player's own body and must not splash the visor.");
            assert(VisorBloodSplashModel.Evaluate(CameraAt, feet, new Vector3(0.5f, 0.5f, 2f), new Vector3(0.5f, -0.8f, 0f), NoDirection, 1f, true).Hit,
                "VBS-GIB: a gib 0.5 m sideways from the player's feet, past the body radius, must splash the visor.");
        }

        private static void GibReportsItsDistance(Action<bool, string> assert)
        {
            VisorBloodSplash far = GibAhead(4f, 1f, Away);
            assert(Math.Abs(far.Distance - 4f) < Tolerance && Math.Abs(Ahead(2f, 1f, Toward).Distance - 2f) < Tolerance,
                $"VBS-GIB: a hit must report its distance from the camera, gib or not (gib {far.Distance}, expected 4).");
        }

        private static void RateGateKeepsTheEarlierSplashes(Action<bool, string> assert)
        {
            var gate = new VisorBloodSplashRateGate();
            assert(gate.TryAccept(10f) && gate.TryAccept(10.25f) && gate.TryAccept(10.5f),
                "VBS-RATE: three splashes 0.25 s apart must all land.");
            assert(!gate.TryAccept(10.75f) && !gate.TryAccept(10.875f),
                "VBS-RATE: a fourth splash within one second of the first of three must be dropped.");
            assert(gate.TryAccept(11.0625f),
                "VBS-RATE: once the oldest of three is over a second old a splash must land again, and dropped splashes must not count.");
            assert(!gate.TryAccept(11.125f),
                "VBS-RATE: a splash 0.0625 s after the last one that landed must be dropped.");

            var gap = new VisorBloodSplashRateGate();
            assert(gap.TryAccept(20f) && !gap.TryAccept(20.1f),
                "VBS-RATE: a splash 0.1 s after the previous one must be dropped.");
            assert(gap.TryAccept(20.2f),
                "VBS-RATE: a dropped splash must not reset the gap, so one 0.2 s after the last landed splash lands.");
            gap.Reset();
            assert(gap.TryAccept(20.25f),
                "VBS-RATE: after a reset the next splash must land at once.");
        }

        private static void TheKeyIsOnInAFreshConfig(Action<bool, string> assert)
        {
            string directory = Path.Combine(
                Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath(),
                "GlobalUiToggleRegression-visor-blood-splash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                bool alreadyBound = VisorBloodSplashSettings.VisorBloodSplash != null;
                if (!alreadyBound)
                    assert(!VisorBloodSplashSettings.Enabled, "VBS-ROW: the splash must stay disabled before config binding.");
                var config = new ConfigFile(Path.Combine(directory, "Y4NGZUI.cfg"), false);
                VisorBloodSplashSettings.BindConfig(config);
                ConfigEntry<bool> entry = VisorBloodSplashSettings.VisorBloodSplash;
                if (!alreadyBound)
                    assert(entry != null && entry.Value && VisorBloodSplashSettings.Enabled,
                        "VBS-ROW: a fresh config must leave both the Visor Blood Splash key and its effective setting on.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        // A burst on the view centre, straight ahead of the camera.
        private static VisorBloodSplash Ahead(float distance, float weight, Vector3 direction) =>
            VisorBloodSplashModel.Evaluate(CameraAt, BodyFar, new Vector3(0.5f, 0.5f, distance), new Vector3(0f, 0f, distance), direction, weight);

        // A weight-1 burst 2 m ahead, spraying at the camera, whose viewport point is (x, y).
        private static VisorBloodSplash AtView(float x, float y) =>
            VisorBloodSplashModel.Evaluate(CameraAt, BodyFar, new Vector3(x, y, 2f), new Vector3(0f, 0f, 2f), Toward, 1f);

        // A weight-1 burst at the origin, in view, spraying at the camera, with the local player's feet at the given position.
        private static VisorBloodSplash BodyBurst(Vector3 feet, Vector3 origin) =>
            VisorBloodSplashModel.Evaluate(CameraAt, feet, new Vector3(0.5f, 0.5f, 2f), origin, CameraAt - origin, 1f);

        // A gib burst at the origin, seen at the viewport point; gib false evaluates the same burst by the ordinary rule.
        private static VisorBloodSplash Gib(Vector3 viewport, Vector3 origin, Vector3 direction, float weight, bool gib = true) =>
            VisorBloodSplashModel.Evaluate(CameraAt, BodyFar, viewport, origin, direction, weight, gib);

        // A gib burst on the view centre, straight ahead of the camera.
        private static VisorBloodSplash GibAhead(float distance, float weight, Vector3 direction) =>
            Gib(new Vector3(0.5f, 0.5f, distance), new Vector3(0f, 0f, distance), direction, weight);
    }
}
