using System;

namespace Y4NGZUI
{
    /// <summary>One frame's samples of the camera and the body, as the rig reads them.</summary>
    internal struct HelmetMotionInput
    {
        internal float YawDegrees; // the camera's yaw, right positive
        internal float PitchDegrees; // the camera's pitch, up positive
        internal float Dt; // the frame's length, seconds
        internal float FovDegrees; // the live vertical field of view
        internal float Aspect; // the camera's aspect
        internal float Sway; // Helmet Sway
        internal float GroundSpeed; // the body's horizontal speed, m/s
        internal bool Grounded; // the body stands on the ground
        internal bool Calm; // the pause menu or the terminal is open: the helmet eases to rest
    }

    /// <summary>The motion between frames. <c>default</c> is the state after a settle: no camera sample, the helmet at rest, no calm.</summary>
    internal struct HelmetMotionState
    {
        internal HelmetLookState Look; // the trail of a turn, Helmet Sway applied, and its camera samples
        // The springs a hit pushes, at sway 1: degrees, deg/s and the fading push (deg/s²); yaw right, pitch up, roll
        // counter-clockwise.
        internal float Yaw;
        internal float YawVelocity;
        internal float YawPush;
        internal float Pitch;
        internal float PitchVelocity;
        internal float PitchPush;
        internal float Roll;
        internal float RollVelocity;
        internal float RollPush;
        // The step bob: its level (1 at a walk) and its stride phase, radians (one cycle per two steps).
        internal float BobLevel;
        internal float BobPhase;
        // The breath's and the drift's phases, radians, and the landing dip, degrees (up positive) and deg/s.
        internal float BreathPhase;
        internal float DriftPhase;
        internal double Dip;
        internal double DipVelocity;
        internal float Calm; // 0 none to 1 at rest: the pose is scaled by 1 - Calm
    }

    /// <summary>One frame's turn of the helmet about the eye, degrees, Helmet Sway applied; yaw right, pitch up, roll counter-clockwise.</summary>
    internal struct HelmetMotionPose
    {
        internal float YawDegrees;
        internal float PitchDegrees;
        internal float RollDegrees;
        // The share of the turn the stride and the breath give.
        internal float BobYawDegrees;
        internal float BobPitchDegrees;
        internal float BobRollDegrees;
        // The stride bob's envelope: frame heights across and up, and degrees of roll.
        internal float StrideAcrossHeights;
        internal float StrideHeights;
        internal float StrideRollDegrees;
    }

    /// <summary>
    /// The helmet's motion as plain maths, engine-free: one frame's samples (<see cref="HelmetMotionInput"/>) in, the
    /// helmet's turn about the eye that frame out (<see cref="HelmetMotionPose"/>), exactly for any frame length. The 3D
    /// helmet, the rim, the glass marks and the HUD marks take it as one rigid block. It is the sum of:
    /// <list type="bullet">
    /// <item>The trail of a turn (<see cref="HelmetLookModel"/>), in proportion from the slowest turn, by yaw and pitch
    /// only.</item>
    /// <item>A breath (<see cref="BreathHz"/>, <see cref="BreathHeights"/>) with a slower sideways drift
    /// (<see cref="DriftHz"/>, <see cref="DriftHeights"/>), standing too.</item>
    /// <item>The step bob on the ground: up and down twice a stride cycle, sideways and a roll once; its level the square
    /// root of the ground speed against a walk's, eased, and its stride longer by the same root when faster.</item>
    /// <item>The landing dip (<see cref="Land"/>) on its own underdamped spring, by the fall speed.</item>
    /// <item>A hit (<see cref="Kick"/>): an underdamped spring per axis in head-relative degrees; every push reaches it as a
    /// force fading over <see cref="DriveSeconds"/>, and it settles with one soft overshoot. A bank dips it by a share of
    /// its size; each axis eases toward its limit past its knee.</item>
    /// </list>
    /// Every term times Helmet Sway, and the whole pose times one less the calm (<see cref="HelmetMotionInput.Calm"/>,
    /// <see cref="Calmed"/>). The rig's measure reads the helmet's edges at the flanks here too
    /// (<see cref="EdgeHeights"/>, <see cref="EdgeRise"/>), from which the roll's reach comes.
    /// </summary>
    internal static class HelmetMotionModel
    {
        // The springs, per axis, and how a push reaches them; only a hit pushes them.
        private const float NaturalFrequency = 16f; // rad/s
        private const float DampingRatio = 0.7f; // no overshoot easing out, one soft one (about 4 %) after a stop
        private const float DriveSeconds = 0.045f; // a push is a force fading over this long, so the helmet never jumps
        private const float SubStepSeconds = 1f / 600f; // the force is stepped this finely, so any frame rate agrees
        // The springs' reach at sway 1: PitchReachHeights of frame height at the brow and chin, a bank until the chin's
        // flank edges travel RollReachHeights (RollReachDegrees) and a turn of YawReachHeights at the frame centre; a bank
        // dips the brow and chin DipHeightsPerDegree per degree of it.
        private const float PitchReachHeights = 0.01f;
        private const float RollReachHeights = 0.01f;
        private const float YawReachHeights = 0.002f;
        private const float DipHeightsPerDegree = 0.00165f;
        // A pitch moves the brow and chin this much further than the frame centre: 1 + tan² of their elevation at the
        // centre (28.5° and 28.0°, VisorGlassEdgeModel).
        private const float BandTravel = 1.29f;
        private const float ReachProbeRadians = 0.01f; // the roll the chin flanks' reach is read at

        // A breath of BreathHeights (frame heights, pitch) at BreathHz and a sideways drift of DriftHeights at DriftHz.
        private const float BreathHz = 0.24f;
        private const float BreathHeights = 1.6f / 1440f;
        private const float DriftHz = 0.089f;
        private const float DriftHeights = 0.7f / 1440f;
        // The step bob's level is the square root of the ground speed over WalkSpeed, nothing at or under BobMinSpeed and
        // at most MaxBobLevel, eased over BobEaseSeconds; one stride cycle (two steps) per StrideMeters at a walk, longer
        // by the level when faster (sprinting, 4.8 m). Per level, BobHeights (frame heights) up and down twice a stride
        // cycle, SwayHeights sideways and BobRollDegrees of roll once.
        private const float WalkSpeed = 4.6f;
        private const float BobMinSpeed = 0.5f;
        private const float MaxBobLevel = 1.6f;
        private const float BobEaseSeconds = 0.15f;
        private const float StrideMeters = 3.2f;
        private const float BobHeights = 2.2f / 1440f;
        private const float SwayHeights = 1.3f / 1440f;
        private const float BobRollDegrees = 0.03f;
        // A landing faster than LandingMinSpeed (m/s down) dips the helmet LandingDegrees at LandingSpeed (a normal
        // jump's), in proportion to its speed up to LandingCap times that, on its own spring at LandFrequency and
        // LandDamping.
        private const float LandingSpeed = 13f;
        private const float LandingMinSpeed = 3f;
        private const float LandingDegrees = 0.55f;
        private const float LandingCap = 1.5f;
        private const double LandFrequency = 11.0; // rad/s
        private const double LandDamping = 0.42;
        // The calm eases toward its aim with this time constant, and the helmet settles once it passes CalmDone.
        private const float CalmSeconds = 0.12f;
        private const float CalmDone = 0.999f;

        private const float Pi = (float)Math.PI;
        private const float Deg2Rad = Pi * 2f / 360f;
        private const float Rad2Deg = 1f / Deg2Rad;

        /// <summary>
        /// The flanks the rig's measure reads and the roll's reach is read at: frame heights either side of the centre at
        /// the rest field of view (the chin's on its sloped sides), and the step to the edge points beside each.
        /// </summary>
        internal const float BrowFlankHeights = 0.35f;
        internal const float ChinFlankHeights = 0.30f;
        internal const float EdgeStepHeights = 0.02f;

        private static readonly float Damped = NaturalFrequency * (float)Math.Sqrt(1f - DampingRatio * DampingRatio);
        private static readonly SpringStep FullStep = SpringStep.For(SubStepSeconds);

        /// <summary>A push of v deg/s from rest peaks at v * PeakPerVelocity degrees.</summary>
        internal static readonly float PeakPerVelocity = DrivenPeak();

        /// <summary>How far a roll moves the chin's flank edges, frame heights per radian at the rest field of view (their mean).</summary>
        internal static readonly float ChinReach = ChinRollReach();

        /// <summary>The springs' pitch reach at sway 1, degrees.</summary>
        internal static readonly float PitchReachDegrees = BandDegrees(PitchReachHeights);

        /// <summary>The springs' roll reach at sway 1, degrees.</summary>
        internal static readonly float RollReachDegrees = RollReachHeights / ChinReach * Rad2Deg;

        /// <summary>The springs' yaw reach at sway 1, degrees.</summary>
        internal static readonly float YawReachDegrees = CentreDegrees(YawReachHeights);

        // Each axis passes unchanged up to twice its reach and eases toward three times it (degrees at sway 1); the yaw up
        // to its reach and toward twice it.
        private static readonly float PitchKneeDegrees = 2f * PitchReachDegrees;
        private static readonly float PitchLimitDegrees = 3f * PitchReachDegrees;
        private static readonly float RollKneeDegrees = 2f * RollReachDegrees;
        private static readonly float RollLimitDegrees = 3f * RollReachDegrees;
        private static readonly float YawKneeDegrees = YawReachDegrees;
        private static readonly float YawLimitDegrees = 2f * YawReachDegrees;
        private static readonly float DipPerRoll = BandDegrees(DipHeightsPerDegree); // pitch down per degree of bank
        // A landing's dip peaks at LandPeakPerVelocity degrees per deg/s: the underdamped impulse response's peak,
        // exp(-ζ acos ζ / √(1 - ζ²)) / ω.
        private static readonly double LandPeakPerVelocity =
            Math.Exp(-LandDamping * Math.Acos(LandDamping) / Math.Sqrt(1.0 - LandDamping * LandDamping)) / LandFrequency;

        /// <summary>The focal length, frame heights, at a vertical field of view in degrees: 0.5 / tan(fov / 2).</summary>
        internal static float Focal(float fovDegrees) => 0.5f / (float)Math.Tan(fovDegrees * 0.5f * Deg2Rad);

        /// <summary>
        /// One frame: the trail, the springs over the frame (at most <see cref="HelmetLookModel.MaxStepSeconds"/>), the
        /// body and the calm into <paramref name="pose"/>.
        /// </summary>
        internal static void Step(ref HelmetMotionState state, in HelmetMotionInput input, out HelmetMotionPose pose)
        {
            float dt = input.Dt;
            float step = dt < HelmetLookModel.MaxStepSeconds ? dt : HelmetLookModel.MaxStepSeconds;
            HelmetLookModel.Step(ref state.Look, input.YawDegrees, input.PitchDegrees, dt, input.FovDegrees, input.Aspect, input.Sway);
            if (step > 0f)
                Integrate(ref state, step);
            float focal = Focal(input.FovDegrees);
            float speed = input.Grounded ? input.GroundSpeed : 0f;
            float sway = input.Sway;
            pose = default;
            Body(ref state, speed, step, focal, sway, ref pose, out float yaw, out float pitch, out float roll);
            Compose(ref state, sway, yaw, pitch, roll, ref pose);
            CalmDown(ref state, input.Calm, step, ref pose);
        }

        /// <summary>
        /// True once the calm has all but stilled the helmet (past <see cref="CalmDone"/>): the caller settles the state
        /// to <c>default</c> and holds the helmet at rest, without stepping, until the calm ends.
        /// </summary>
        internal static bool Calmed(in HelmetMotionState state) => state.Calm > CalmDone;

        /// <summary>
        /// The body touching ground at <paramref name="fallSpeed"/> (m/s down): past <see cref="LandingMinSpeed"/>, a dip
        /// on its own spring by it. False for a landing too slow to dip.
        /// </summary>
        internal static bool Land(ref HelmetMotionState state, float fallSpeed)
        {
            if (!(fallSpeed > LandingMinSpeed))
                return false;

            state.DipVelocity -= LandingDegrees * Math.Min(fallSpeed / LandingSpeed, LandingCap) / LandPeakPerVelocity;
            return true;
        }

        /// <summary>
        /// A hit's changes of velocity (deg/s) of the springs' yaw (right), pitch (up) and roll (counter-clockwise), each
        /// delivered as a force fading over <see cref="DriveSeconds"/>.
        /// </summary>
        internal static void Kick(ref HelmetMotionState state, float yawVelocity, float pitchVelocity, float rollVelocity)
        {
            Push(ref state.YawPush, yawVelocity);
            Push(ref state.PitchPush, pitchVelocity);
            Push(ref state.RollPush, rollVelocity);
        }

        /// <summary>
        /// The brow's lower (or the chin's top) edge <paramref name="x"/> frame heights right of the frame centre, frame
        /// heights above the centre, in the stock frame at rest.
        /// </summary>
        internal static float EdgeHeights(float x, bool brow)
        {
            float aspect = VisorGlassEdgeModel.StockAspect;
            float across = x + 0.5f * aspect;
            return brow
                ? 0.5f - VisorGlassEdgeModel.BrowAt(across, aspect)
                : VisorGlassEdgeModel.ChinAt(across, aspect) - 0.5f;
        }

        /// <summary>
        /// How far an edge moved up where it crossed the screen at rest (frame heights): the edge through its three moved
        /// points (left, centre, right), read at its middle point's rest x. A sloped edge that a turn or a sideways move
        /// slides along itself reads that slide too.
        /// </summary>
        internal static float EdgeRise(float middleX, float middleY, float leftX, float leftY, float centreX, float centreY,
            float rightX, float rightY)
        {
            bool before = middleX < centreX;
            float fromX = before ? leftX : centreX;
            float fromY = before ? leftY : centreY;
            float toX = before ? centreX : rightX;
            float toY = before ? centreY : rightY;
            float y = toX != fromX ? fromY + (toY - fromY) * (middleX - fromX) / (toX - fromX) : centreY;
            return y - middleY;
        }

        // A change of velocity (deg/s), delivered as a force fading over DriveSeconds.
        private static void Push(ref float push, float velocity) => push += velocity / DriveSeconds;

        // The springs and their pushes over step seconds, in SubStepSeconds steps.
        private static void Integrate(ref HelmetMotionState state, float step)
        {
            float left = step;
            while (left > 0f)
            {
                SpringStep k = left >= SubStepSeconds ? FullStep : SpringStep.For(left);
                left -= SubStepSeconds;
                Spring(ref state.Yaw, ref state.YawVelocity, ref state.YawPush, k);
                Spring(ref state.Pitch, ref state.PitchVelocity, ref state.PitchPush, k);
                Spring(ref state.Roll, ref state.RollVelocity, ref state.RollPush, k);
            }
        }

        // One sub-step: the damped oscillator exactly, about the rest its push holds it at in the sub-step's middle.
        private static void Spring(ref float x, ref float v, ref float push, SpringStep k)
        {
            float rest = push * k.Middle / (NaturalFrequency * NaturalFrequency);
            float x0 = x - rest;
            float v0 = v;
            float zeta = DampingRatio * NaturalFrequency;
            x = rest + k.Decay * (x0 * k.Cos + (v0 + zeta * x0) / Damped * k.Sin);
            v = k.Decay * (v0 * k.Cos - (zeta * v0 + NaturalFrequency * NaturalFrequency * x0) / Damped * k.Sin);
            push *= k.Fade;
        }

        // The peak of a 1 deg/s push from rest.
        private static float DrivenPeak()
        {
            float x = 0f;
            float v = 0f;
            float push = 0f;
            float peak = 0f;
            Push(ref push, 1f);
            for (int i = 0; i < 600; i++)
            {
                Spring(ref x, ref v, ref push, FullStep);
                peak = Math.Max(peak, Math.Abs(x));
            }
            return peak;
        }

        // The breath and its drift, the step bob with its sway and the landing dip: yaw, pitch (the dip included) and roll
        // at sway 1 out; with Helmet Sway, the stride's and the breath's share of the turn and the stride's envelope into
        // pose.
        private static void Body(ref HelmetMotionState state, float speed, float step, float focal, float sway, ref HelmetMotionPose pose,
            out float yaw, out float pitch, out float roll)
        {
            state.BreathPhase = Repeat(state.BreathPhase + 2f * Pi * BreathHz * step, 2f * Pi);
            state.DriftPhase = Repeat(state.DriftPhase + 2f * Pi * DriftHz * step, 2f * Pi);
            float root = (float)Math.Sqrt(speed > BobMinSpeed ? speed / WalkSpeed : 0f);
            state.BobLevel += (Math.Min(root, MaxBobLevel) - state.BobLevel) * (1f - (float)Math.Exp(-step / BobEaseSeconds));
            state.BobPhase = Repeat(state.BobPhase + 2f * Pi * speed * step / (StrideMeters * Math.Max(1f, root)), 2f * Pi);
            if (step > 0f)
                HelmetLookModel.Oscillate(ref state.Dip, ref state.DipVelocity, 0.0, step, LandFrequency, LandDamping);

            float level = state.BobLevel;
            float side = (float)Math.Sin(state.BobPhase);
            yaw = Degrees(SwayHeights * level * side, focal) + Degrees(DriftHeights * (float)Math.Sin(state.DriftPhase), focal);
            float bob = Degrees(BobHeights * level * (float)Math.Sin(2f * state.BobPhase), focal)
                + Degrees(BreathHeights * (float)Math.Sin(state.BreathPhase), focal);
            roll = BobRollDegrees * level * side;
            pitch = bob + (float)state.Dip;
            level *= sway;
            pose.BobYawDegrees = yaw * sway;
            pose.BobPitchDegrees = bob * sway;
            pose.BobRollDegrees = roll * sway;
            pose.StrideAcrossHeights = SwayHeights * level;
            pose.StrideHeights = BobHeights * level;
            pose.StrideRollDegrees = BobRollDegrees * level;
        }

        // The trail (Helmet Sway applied already), the springs, each eased past its knee, and the body (yaw, pitch and roll
        // at sway 1) into the helmet's turn, Helmet Sway applied; the bank dips the helmet by its size.
        private static void Compose(ref HelmetMotionState state, float sway, float bodyYaw, float bodyPitch, float bodyRoll,
            ref HelmetMotionPose pose)
        {
            float roll = Eased(state.Roll, RollKneeDegrees, RollLimitDegrees);
            float pitch = Eased(state.Pitch, PitchKneeDegrees, PitchLimitDegrees) - DipPerRoll * Math.Abs(roll);
            float yaw = Eased(state.Yaw, YawKneeDegrees, YawLimitDegrees);
            pose.YawDegrees = (float)state.Look.Yaw + (yaw + bodyYaw) * sway;
            pose.PitchDegrees = (float)state.Look.Pitch + (pitch + bodyPitch) * sway;
            pose.RollDegrees = (roll + bodyRoll) * sway;
        }

        // The calm eased over step seconds toward 1 while calm and toward 0 otherwise, and the whole pose scaled by what
        // it leaves.
        private static void CalmDown(ref HelmetMotionState state, bool calm, float step, ref HelmetMotionPose pose)
        {
            state.Calm += ((calm ? 1f : 0f) - state.Calm) * (1f - (float)Math.Exp(-step / CalmSeconds));
            float keep = 1f - state.Calm;
            pose.YawDegrees *= keep;
            pose.PitchDegrees *= keep;
            pose.RollDegrees *= keep;
            pose.BobYawDegrees *= keep;
            pose.BobPitchDegrees *= keep;
            pose.BobRollDegrees *= keep;
            pose.StrideAcrossHeights *= keep;
            pose.StrideHeights *= keep;
            pose.StrideRollDegrees *= keep;
        }

        // The turn (degrees) that moves a point at the frame centre heights of frame height, focal frame heights away.
        private static float Degrees(float heights, float focal) => (float)Math.Atan(heights / focal) * Rad2Deg;

        // The turn (degrees) that moves a point at the frame centre heights of frame height, at the rest field of view.
        private static float CentreDegrees(float heights) =>
            (float)Math.Atan(heights * 2f * (float)Math.Tan(VisorHelmetSpaceModel.RestFieldOfView * 0.5f * Deg2Rad)) * Rad2Deg;

        // The pitch (degrees) that moves the brow and chin heights of frame height.
        private static float BandDegrees(float heights) => CentreDegrees(heights / BandTravel);

        private static float Eased(float value, float knee, float limit) =>
            (value >= 0f ? 1f : -1f) * Ease(Math.Abs(value), knee, limit);

        private static float Ease(float size, float knee, float limit) =>
            size <= knee ? size : knee + (limit - knee) * (float)Math.Tanh((size - knee) / (limit - knee));

        // t wrapped into [0, length].
        private static float Repeat(float t, float length)
        {
            float wrapped = t - (float)Math.Floor(t / length) * length;
            return wrapped < 0f ? 0f : wrapped > length ? length : wrapped;
        }

        // The mean rise of the chin's flank edges per radian of roll at the rest field of view (frame heights): more than
        // their x, as the sloped edge also slides along itself.
        private static float ChinRollReach()
        {
            float cos = (float)Math.Cos(ReachProbeRadians);
            float sin = (float)Math.Sin(ReachProbeRadians);
            float sum = 0f;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * ChinFlankHeights;
                float y = EdgeHeights(x, false);
                float leftX = x - EdgeStepHeights;
                float leftY = EdgeHeights(leftX, false);
                float rightX = x + EdgeStepHeights;
                float rightY = EdgeHeights(rightX, false);
                sum += Math.Abs(EdgeRise(x, y, cos * leftX - sin * leftY, sin * leftX + cos * leftY, cos * x - sin * y,
                    sin * x + cos * y, cos * rightX - sin * rightY, sin * rightX + cos * rightY));
            }
            return sum / (2f * ReachProbeRadians);
        }

        // One sub-step's oscillator coefficients and its push's fade.
        private readonly struct SpringStep
        {
            internal readonly float Decay;
            internal readonly float Cos;
            internal readonly float Sin;
            internal readonly float Fade; // the push after the sub-step
            internal readonly float Middle; // the push's share in the sub-step's middle

            private SpringStep(float decay, float cos, float sin, float fade, float middle)
            {
                Decay = decay;
                Cos = cos;
                Sin = sin;
                Fade = fade;
                Middle = middle;
            }

            internal static SpringStep For(float seconds)
            {
                float damped = NaturalFrequency * (float)Math.Sqrt(1f - DampingRatio * DampingRatio);
                return new SpringStep(
                    (float)Math.Exp(-DampingRatio * NaturalFrequency * seconds),
                    (float)Math.Cos(damped * seconds),
                    (float)Math.Sin(damped * seconds),
                    (float)Math.Exp(-seconds / DriveSeconds),
                    (float)Math.Exp(-seconds * 0.5f / DriveSeconds));
            }
        }
    }
}
