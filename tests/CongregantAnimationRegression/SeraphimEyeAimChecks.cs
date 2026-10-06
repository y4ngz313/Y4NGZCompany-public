using System;
using Y4NGZCompany.Escalations.Congregation;

// #1336 S6: the Seraphim's central eye - rate-limited gaze, the attack-start snap, half turns,
// the cone about the body's facing, Travel/Idle hysteresis, the travel-velocity filter and the
// post-rise blend-in.
internal static class SeraphimEyeAimChecks
{
    const float Frame = 1f / 60f;

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    internal static void Run()
    {
        CheckClampedTurnTracksMovingTarget();
        CheckSnapOnlyIntoTarget();
        CheckHalfTurn();
        CheckDegenerateDesired();
        CheckGazeStaysInCone();
        CheckModeHysteresis();
        CheckVelocityFilter();
        CheckBlendWeight();

        Console.WriteLine("SeraphimEyeAimChecks: clamped turn on an orbiting climbing target and settled pitch, snap only into Target, "
            + "finite clamped half turns, zero desired, the gaze cone (backing away, a target behind, a fast body turn), "
            + "Travel/Idle speed and heading hysteresis, teleport reset and the post-rise blend-in passed.");
    }

    // The eye at the origin follows a target orbiting it at 270 deg/s (faster than the clamp) while
    // climbing; every frame's turn stays within MaxTurnDegreesPerSecond, and once the target stops
    // the gaze settles on it, pitch included.
    static void CheckClampedTurnTracksMovingTarget()
    {
        const float radius = 12f;
        const float orbitDegreesPerSecond = 270f;
        const float climbSpeed = 4f;
        const float startHeight = -6f;
        const float moveSeconds = 3f;
        float maxTurn = SeraphimEyeAim.MaxTurnDegreesPerSecond * Frame;

        var gaze = new SeraphimEyeVector(0f, 0f, 1f);
        int clampedFrames = 0;
        int frames = (int)Math.Round(moveSeconds / Frame);
        SeraphimEyeVector target = default;
        for (int i = 1; i <= frames; i++)
        {
            float t = i * Frame;
            double orbit = orbitDegreesPerSecond * t * Math.PI / 180.0;
            target = new SeraphimEyeVector((float)(radius * Math.Cos(orbit)), startHeight + climbSpeed * t, (float)(radius * Math.Sin(orbit)));
            SeraphimEyeVector next = SeraphimEyeAim.StepGaze(gaze, target, Frame, snap: false);
            double turn = AngleDegrees(gaze, next);
            Require(turn <= maxTurn + 1e-3,
                $"Eye turned {turn:0.0000} deg in one 1/60 s frame; MaxTurnDegreesPerSecond allows {maxTurn:0.0000} deg");
            Require(IsUnit(next), $"Eye gaze lost unit length while tracking (frame {i})");
            if (turn >= maxTurn - 1e-3)
                clampedFrames++;
            gaze = next;
        }

        Require(clampedFrames > frames / 4, $"The orbiting target exercised the turn clamp on only {clampedFrames} of {frames} frames");

        for (int i = 0; i < 90; i++)
            gaze = SeraphimEyeAim.StepGaze(gaze, target, Frame, snap: false);

        double error = AngleDegrees(gaze, target);
        Require(error <= 0.5, $"Eye settled {error:0.000} deg off a stopped target");
        double expectedPitch = Math.Atan2(target.Y, radius) * 180.0 / Math.PI;
        double pitch = Math.Asin(Math.Max(-1.0, Math.Min(1.0, gaze.Y))) * 180.0 / Math.PI;
        Require(Math.Abs(pitch - expectedPitch) <= 0.5 && expectedPitch > 20.0,
            $"Eye settled at pitch {pitch:0.00} deg; the climbed target sits at {expectedPitch:0.00} deg");
    }

    // Snap only on the frame the mode changes into Target; Travel->Idle and every other change turn
    // at the clamp.
    static void CheckSnapOnlyIntoTarget()
    {
        Require(SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Idle, SeraphimEyeAimMode.Target), "Idle->Target did not snap");
        Require(SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Travel, SeraphimEyeAimMode.Target), "Travel->Target did not snap");
        Require(!SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Target, SeraphimEyeAimMode.Target), "A held target snapped again");
        Require(!SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Travel, SeraphimEyeAimMode.Idle), "Travel->Idle snapped");
        Require(!SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Idle, SeraphimEyeAimMode.Travel), "Idle->Travel snapped");
        Require(!SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Target, SeraphimEyeAimMode.Idle)
            && !SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Target, SeraphimEyeAimMode.Travel), "Leaving Target snapped");

        var current = new SeraphimEyeVector(0f, 0f, 1f);
        var desired = new SeraphimEyeVector(2f, -1f, -0.5f);
        SeraphimEyeVector snapped = SeraphimEyeAim.StepGaze(current, desired, Frame,
            SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Idle, SeraphimEyeAimMode.Target));
        Require(AngleDegrees(snapped, desired) <= 1e-3 && IsUnit(snapped), "Idle->Target did not land the gaze on the target");

        SeraphimEyeVector turned = SeraphimEyeAim.StepGaze(current, desired, Frame,
            SeraphimEyeAim.ShouldSnap(SeraphimEyeAimMode.Travel, SeraphimEyeAimMode.Idle));
        double turn = AngleDegrees(current, turned);
        Require(Math.Abs(turn - SeraphimEyeAim.MaxTurnDegreesPerSecond * Frame) <= 1e-3,
            $"Travel->Idle turned {turn:0.0000} deg in a frame instead of the clamped turn");
    }

    // Straight around: finite, unit and clamped, about world up for a level gaze; a vertical gaze
    // still turns; the half turn completes in 180 / MaxTurnDegreesPerSecond seconds.
    static void CheckHalfTurn()
    {
        float maxTurn = SeraphimEyeAim.MaxTurnDegreesPerSecond * Frame;
        var level = new SeraphimEyeVector(0f, 0f, 1f);
        var behind = new SeraphimEyeVector(0f, 0f, -1f);
        SeraphimEyeVector step = SeraphimEyeAim.StepGaze(level, behind, Frame, snap: false);
        Require(IsFinite(step) && IsUnit(step), "A level half turn produced a non-finite or non-unit gaze");
        Require(Math.Abs(AngleDegrees(level, step) - maxTurn) <= 1e-3, "A level half turn was not clamped to one frame's turn");
        Require(Math.Abs(step.Y) <= 1e-5f, "A level half turn tipped the gaze instead of turning about world up");

        var up = new SeraphimEyeVector(0f, 1f, 0f);
        var down = new SeraphimEyeVector(0f, -1f, 0f);
        SeraphimEyeVector vertical = SeraphimEyeAim.StepGaze(up, down, Frame, snap: false);
        Require(IsFinite(vertical) && IsUnit(vertical) && Math.Abs(AngleDegrees(up, vertical) - maxTurn) <= 1e-3,
            "A vertical half turn was non-finite or not clamped");

        SeraphimEyeVector gaze = level;
        int frames = (int)Math.Ceiling(180f / maxTurn) + 1;
        for (int i = 0; i < frames; i++)
            gaze = SeraphimEyeAim.StepGaze(gaze, behind, Frame, snap: false);
        Require(AngleDegrees(gaze, behind) <= 0.01, "A half turn did not complete in 180 / MaxTurnDegreesPerSecond seconds");
    }

    static void CheckDegenerateDesired()
    {
        var current = new SeraphimEyeVector(0f, 0f, 2f);
        SeraphimEyeVector kept = SeraphimEyeAim.StepGaze(current, default, Frame, snap: false);
        Require(kept.X == 0f && kept.Y == 0f && kept.Z == 1f, "A zero desired direction moved the gaze");
        SeraphimEyeVector nan = SeraphimEyeAim.StepGaze(current, new SeraphimEyeVector(float.NaN, 0f, 1f), Frame, snap: true);
        Require(nan.X == 0f && nan.Y == 0f && nan.Z == 1f, "A NaN desired direction moved the gaze");
        SeraphimEyeVector paused = SeraphimEyeAim.StepGaze(current, new SeraphimEyeVector(1f, 0f, 0f), 0f, snap: false);
        Require(paused.X == 0f && paused.Y == 0f && paused.Z == 1f, "The gaze turned on a frame without time");
    }

    // The gaze never leaves the cone about the body's level facing, through SeraphimEyeAim.Advance (the
    // AI's whole per-frame decision): backing away at chase speed looks straight ahead, the
    // attack-start snap on a victim straight behind lands on the cone's edge, and a body turning far
    // faster than the eye carries the eye with it.
    static void CheckGazeStaysInCone()
    {
        float cone = SeraphimEyeAim.MaxEyeDeflectionDegrees;
        var forward = new SeraphimEyeVector(0f, 0f, 1f);

        // Straight backward at 9.5 m/s for 1 s, from rest, the gaze straight ahead.
        var gaze = forward;
        SeraphimEyeAimMode mode = SeraphimEyeAimMode.Idle;
        SeraphimEyeVector velocity = default;
        var backward = new SeraphimEyeVector(0f, 0f, -9.5f * Frame);
        for (int i = 0; i < 60; i++)
        {
            velocity = SeraphimEyeAim.FilterVelocity(velocity, backward, Frame);
            gaze = SeraphimEyeAim.Advance(gaze, mode, false, default, velocity, forward, Frame, out mode);
            double deflection = AngleDegrees(gaze, forward);
            Require(deflection <= cone + 1e-3,
                $"Backing away at 9.5 m/s turned the gaze {deflection:0.000} deg off the facing at frame {i}; MaxEyeDeflectionDegrees allows {cone:0.0}");
        }
        Require(velocity.Magnitude >= SeraphimEyeAim.MovingEnterSpeed, "The backward travel never reached MovingEnterSpeed, so the row proves nothing");
        double ahead = AngleDegrees(gaze, forward);
        Require(mode == SeraphimEyeAimMode.Idle && ahead <= 1e-3,
            $"After 1 s backing away at 9.5 m/s the eye was in {mode}, {ahead:0.000} deg off the facing, instead of looking straight ahead");

        // An attack starting on a victim straight behind: the snap lands on the cone's edge, finite,
        // and the held target never pulls the gaze further round.
        gaze = forward;
        var behind = new SeraphimEyeVector(0f, 0f, -20f);
        gaze = SeraphimEyeAim.Advance(gaze, SeraphimEyeAimMode.Idle, true, behind, default, forward, Frame, out mode);
        double snapped = AngleDegrees(gaze, forward);
        Require(mode == SeraphimEyeAimMode.Target && IsFinite(gaze) && IsUnit(gaze) && Math.Abs(snapped - cone) <= 1e-3,
            $"The attack-start snap on a victim straight behind landed {snapped:0.000} deg off the facing; the cone's edge is {cone:0.0}");
        for (int i = 0; i < 60; i++)
        {
            gaze = SeraphimEyeAim.Advance(gaze, mode, true, behind, default, forward, Frame, out mode);
            double deflection = AngleDegrees(gaze, forward);
            Require(deflection <= cone + 1e-3, $"A held victim straight behind pulled the gaze {deflection:0.000} deg off the facing at frame {i}");
        }

        // The body yaws half round at 1000 deg/s (an attack-start FacePosition) while the eye turns
        // at 180 deg/s: every frame the gaze stays inside the cone about that frame's facing, then
        // settles straight ahead.
        gaze = forward;
        mode = SeraphimEyeAimMode.Idle;
        SeraphimEyeVector facing = forward;
        for (int i = 1; i <= 90; i++)
        {
            double yaw = Math.Min(180.0, 1000.0 * i * Frame) * Math.PI / 180.0;
            facing = new SeraphimEyeVector((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));
            gaze = SeraphimEyeAim.Advance(gaze, mode, false, default, default, facing, Frame, out mode);
            double deflection = AngleDegrees(gaze, facing);
            Require(deflection <= cone + 1e-3,
                $"A 1000 deg/s body turn left the gaze {deflection:0.000} deg off the facing at frame {i}; the eye looked through the body");
        }
        double settled = AngleDegrees(gaze, facing);
        Require(settled <= 0.5, $"After the body turned the gaze settled {settled:0.000} deg off the facing");

        Require(AngleDegrees(SeraphimEyeAim.ClampToCone(default, forward, cone), forward) <= 1e-6
            && AngleDegrees(SeraphimEyeAim.ClampToCone(new SeraphimEyeVector(float.NaN, 0f, 1f), forward, cone), forward) <= 1e-6,
            "A zero or NaN direction did not clamp to the facing");
    }

    static void CheckModeHysteresis()
    {
        const float enter = SeraphimEyeAim.MovingEnterSpeed;
        const float exit = SeraphimEyeAim.MovingExitSpeed;
        Require(exit < enter, "Travel/Idle has no hysteresis band");
        float between = (enter + exit) * 0.5f;
        Require(SeraphimEyeAim.SelectMode(false, enter - 0.01f, 0f, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Idle, "Idle entered Travel below MovingEnterSpeed");
        Require(SeraphimEyeAim.SelectMode(false, enter, 0f, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Travel, "Idle did not enter Travel at MovingEnterSpeed");
        Require(SeraphimEyeAim.SelectMode(false, between, 0f, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Idle, "Idle flipped to Travel inside the band");
        Require(SeraphimEyeAim.SelectMode(false, between, 0f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Travel, "Travel dropped to Idle inside the band");
        Require(SeraphimEyeAim.SelectMode(false, exit, 0f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Travel, "Travel dropped to Idle at MovingExitSpeed");
        Require(SeraphimEyeAim.SelectMode(false, exit - 0.01f, 0f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Idle, "Travel held below MovingExitSpeed");
        Require(SeraphimEyeAim.SelectMode(true, 0f, 0f, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Target
            && SeraphimEyeAim.SelectMode(true, 20f, 180f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Target, "A resolved target did not take the eye");
        Require(SeraphimEyeAim.SelectMode(false, between, 0f, SeraphimEyeAimMode.Target) == SeraphimEyeAimMode.Idle
            && SeraphimEyeAim.SelectMode(false, enter, 0f, SeraphimEyeAimMode.Target) == SeraphimEyeAimMode.Travel, "Leaving Target skipped the enter threshold");
        Require(SeraphimEyeAim.SelectMode(false, float.NaN, 0f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Idle, "A NaN speed held Travel");

        // The heading: Travel starts TravelConeHysteresisDegrees inside the cone and holds to its edge.
        const float cone = SeraphimEyeAim.MaxEyeDeflectionDegrees;
        const float enterAngle = cone - SeraphimEyeAim.TravelConeHysteresisDegrees;
        Require(SeraphimEyeAim.SelectMode(false, enter, enterAngle, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Travel, "Idle did not enter Travel heading at the cone's travel limit");
        Require(SeraphimEyeAim.SelectMode(false, enter, enterAngle + 0.01f, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Idle, "Idle entered Travel heading inside the band at the cone's edge");
        Require(SeraphimEyeAim.SelectMode(false, enter, cone, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Travel, "Travel dropped to Idle heading inside the cone");
        Require(SeraphimEyeAim.SelectMode(false, enter, cone + 0.01f, SeraphimEyeAimMode.Travel) == SeraphimEyeAimMode.Idle, "Travel held heading outside the cone");
        Require(SeraphimEyeAim.SelectMode(false, enter, float.NaN, SeraphimEyeAimMode.Idle) == SeraphimEyeAimMode.Idle, "A NaN heading entered Travel");
    }

    static void CheckVelocityFilter()
    {
        var previous = new SeraphimEyeVector(4.5f, 0f, 0f);
        float limit = SeraphimEyeAim.TeleportSpeed * Frame;
        SeraphimEyeVector teleported = SeraphimEyeAim.FilterVelocity(previous, new SeraphimEyeVector(0f, limit * 1.01f, 0f), Frame);
        Require(teleported.SqrMagnitude == 0f, "A jump faster than TeleportSpeed fed the travel filter instead of resetting it");
        SeraphimEyeVector fast = SeraphimEyeAim.FilterVelocity(previous, new SeraphimEyeVector(0f, limit * 0.99f, 0f), Frame);
        Require(fast.Y > 0f && fast.X < previous.X, "A displacement under TeleportSpeed was dropped");
        SeraphimEyeVector paused = SeraphimEyeAim.FilterVelocity(previous, new SeraphimEyeVector(3f, 0f, 0f), 0f);
        Require(paused.X == previous.X && paused.Y == 0f && paused.Z == 0f, "A frame without time changed the travel velocity");

        // From rest at a steady 4.5 m/s: 1 - 1/e of the way after VelocitySmoothingSeconds, settled
        // within 1% after five of them, never overshooting.
        SeraphimEyeVector filtered = default;
        var step = new SeraphimEyeVector(0f, 0f, 4.5f * Frame);
        int smoothingFrames = (int)Math.Round(SeraphimEyeAim.VelocitySmoothingSeconds / Frame);
        for (int i = 0; i < smoothingFrames; i++)
            filtered = SeraphimEyeAim.FilterVelocity(filtered, step, Frame);
        Require(Math.Abs(filtered.Z / 4.5f - (1f - Math.Exp(-1.0))) <= 0.01, $"Travel filter reached {filtered.Z:0.000} m/s after its smoothing time");
        for (int i = smoothingFrames; i < smoothingFrames * 5; i++)
        {
            filtered = SeraphimEyeAim.FilterVelocity(filtered, step, Frame);
            Require(filtered.Z <= 4.5f + 1e-4f, "Travel filter overshot a steady speed");
        }
        Require(filtered.Z >= 4.5f * 0.99f, $"Travel filter settled at {filtered.Z:0.000} m/s instead of 4.5");
    }

    // Zero through the rise and its hand-off, a monotonic ramp to 1 over BlendInSeconds, zero dead.
    static void CheckBlendWeight()
    {
        const double riseStart = 100.0;
        const float riseDuration = 4.5f;
        const float handoff = 0.3f;
        double rampStart = riseStart + riseDuration + handoff;
        double rampEnd = rampStart + SeraphimEyeAim.BlendInSeconds;
        float previous = 0f;
        for (double now = riseStart - 1.0; now <= rampEnd + 1.0; now += 0.005)
        {
            float weight = SeraphimEyeAim.BlendWeight(now, riseStart, riseDuration, handoff, dead: false);
            if (now <= rampStart)
                Require(weight == 0f, $"Eye blend was {weight:0.000} at {now - riseStart:0.000} s, inside the rise and hand-off");
            if (now >= rampEnd + 1e-6)
                Require(weight == 1f, $"Eye blend was {weight:0.000} {now - rampEnd:0.000} s after BlendInSeconds");
            Require(weight >= previous, "Eye blend went backwards");
            previous = weight;
        }

        float middle = SeraphimEyeAim.BlendWeight(rampStart + SeraphimEyeAim.BlendInSeconds * 0.5, riseStart, riseDuration, handoff, dead: false);
        Require(Math.Abs(middle - 0.5f) <= 1e-3f, "Eye blend was not halfway at the middle of BlendInSeconds");
        Require(SeraphimEyeAim.BlendWeight(rampEnd + 10.0, riseStart, riseDuration, handoff, dead: true) == 0f, "A dead Seraphim's eye kept its aim");
    }

    static double AngleDegrees(SeraphimEyeVector a, SeraphimEyeVector b)
    {
        double cross = SeraphimEyeVector.Cross(a, b).Magnitude;
        double dot = SeraphimEyeVector.Dot(a, b);
        return Math.Atan2(cross, dot) * 180.0 / Math.PI;
    }

    static bool IsUnit(SeraphimEyeVector value) => Math.Abs(value.Magnitude - 1f) <= 1e-4f;

    static bool IsFinite(SeraphimEyeVector value)
        => !float.IsNaN(value.X) && !float.IsNaN(value.Y) && !float.IsNaN(value.Z)
           && !float.IsInfinity(value.X) && !float.IsInfinity(value.Y) && !float.IsInfinity(value.Z);
}
