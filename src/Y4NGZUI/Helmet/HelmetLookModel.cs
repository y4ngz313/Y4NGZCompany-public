using System;

namespace Y4NGZUI
{
    /// <summary>The trail of a turn between frames. <c>default</c> is the state after a reset: no camera sample, the helmet at rest.</summary>
    internal struct HelmetLookState
    {
        internal bool Sampled; // LastYaw and LastPitch hold the last frame's camera
        internal float LastYaw; // degrees, right positive
        internal float LastPitch; // degrees, up positive
        internal double Yaw; // the helmet's turn about the eye, degrees, right positive
        internal double YawVelocity; // deg/s
        internal double Pitch; // degrees, up positive
        internal double PitchVelocity; // deg/s
    }

    /// <summary>
    /// The trail of a turn as plain maths, engine-free: how far a turn of the camera turns the helmet about the eye
    /// against the turn, by yaw and pitch only (never a roll), exactly for any frame length. The camera's turn rate on
    /// screen is its yaw rate times the cosine of its pitch and its pitch rate. The helmet aims at the turn, opposite the
    /// camera's on screen, that moves the worst of the four screen corners (<see cref="CornerHeights"/>, at the live field
    /// of view and aspect) <see cref="TrailHeights"/> times tanh(rate / <see cref="TrailKneeRate"/>) times Helmet Sway,
    /// from the slowest turn on: 30, 150 and 450 deg/s hold 1.4, 6.5 and 12.7 px of a 1440 px tall screen, and no turn
    /// reaches 14 px. An underdamped follower at <see cref="TrailFrequency"/> and <see cref="TrailDamping"/> eases it
    /// onto that aim and back with a small swing past rest. A hitch (a frame longer than <see cref="MaxStepSeconds"/>) or a
    /// jump (a turn past <see cref="CutDegrees"/> in one frame, a teleport or a respawn) reads as no turn.
    /// </summary>
    internal static class HelmetLookModel
    {
        internal const float MaxStepSeconds = 0.1f; // a longer frame is a hitch
        internal const float CutDegrees = 40f; // a camera turning further in one frame jumped

        private const double TrailHeights = 14.0 / 1440.0; // screen heights the aim tends to and never reaches
        private const double TrailKneeRate = 300.0; // deg/s on screen: the aim's size is tanh of the rate over this
        private const double TrailFrequency = 14.0; // rad/s
        private const double TrailDamping = 0.55;

        private const double RadiansPerHalfDegree = Math.PI / 360.0;
        private const double DegreesPerRadian = 180.0 / Math.PI;

        /// <summary>
        /// One frame: the camera's yaw and pitch now (degrees, right and up positive), the frame's length in seconds, the
        /// live vertical field of view in degrees, the camera's aspect and Helmet Sway. Leaves the helmet's turn in
        /// <see cref="HelmetLookState.Yaw"/> and <see cref="HelmetLookState.Pitch"/>, Helmet Sway applied.
        /// </summary>
        internal static void Step(ref HelmetLookState state, float yawDegrees, float pitchDegrees, float dt, float fovDegrees,
            float aspect, float sway)
        {
            double yawRate = 0.0;
            double pitchRate = 0.0;
            if (state.Sampled && dt > 0f && dt <= MaxStepSeconds)
            {
                double turnYaw = DeltaAngle(state.LastYaw, yawDegrees);
                double turnPitch = (double)pitchDegrees - state.LastPitch;
                if (Math.Abs(turnYaw) <= CutDegrees && Math.Abs(turnPitch) <= CutDegrees)
                {
                    yawRate = turnYaw / dt * Math.Cos(pitchDegrees / DegreesPerRadian);
                    pitchRate = turnPitch / dt;
                }
            }
            state.Sampled = true;
            state.LastYaw = yawDegrees;
            state.LastPitch = pitchDegrees;

            double speed = Hypot(yawRate, pitchRate);
            double heights = TrailHeights * Math.Tanh(speed / TrailKneeRate);
            Target(yawRate, pitchRate, speed, heights, fovDegrees, aspect, out double yaw, out double pitch);
            double step = Math.Min(dt, MaxStepSeconds);
            if (!(step > 0.0))
                return;
            Oscillate(ref state.Yaw, ref state.YawVelocity, yaw * sway, step, TrailFrequency, TrailDamping);
            Oscillate(ref state.Pitch, ref state.PitchVelocity, pitch * sway, step, TrailFrequency, TrailDamping);
        }

        /// <summary>
        /// One step of the underdamped oscillator at <paramref name="frequency"/> (rad/s) and
        /// <paramref name="damping"/> (under 1) toward a target held over it, exact for any step length.
        /// </summary>
        internal static void Oscillate(ref double x, ref double v, double target, double dt, double frequency, double damping)
        {
            double zeta = damping * frequency;
            double damped = frequency * Math.Sqrt(1.0 - damping * damping);
            double decay = Math.Exp(-zeta * dt);
            double cos = Math.Cos(damped * dt);
            double sin = Math.Sin(damped * dt);
            double x0 = x - target;
            double v0 = v;
            x = target + decay * (x0 * cos + (v0 + zeta * x0) / damped * sin);
            v = decay * (v0 * cos - (zeta * v0 + frequency * frequency * x0) / damped * sin);
        }

        /// <summary>
        /// How far a small turn of the helmet about the eye (radians, yaw right and pitch up) moves the worst of the four
        /// screen corners, screen heights, at the vertical field of view and aspect: a point at tangent (u, v) moves by
        /// (yaw (1 + u²) + pitch uv, yaw uv + pitch (1 + v²)). 0 for a field of view outside (0, 180) or an aspect not
        /// above 0.
        /// </summary>
        internal static double CornerHeights(double yaw, double pitch, float fovDegrees, float aspect)
        {
            if (!(fovDegrees > 0f && fovDegrees < 180f && aspect > 0f))
                return 0.0;

            double tangent = Math.Tan(fovDegrees * RadiansPerHalfDegree);
            double uu = aspect * (double)aspect * tangent * tangent;
            double vv = tangent * tangent;
            double uv = aspect * tangent * tangent;
            // Opposite corners move alike; the two diagonals differ in the sign of uv.
            double rising = Hypot(yaw * (1.0 + uu) + pitch * uv, yaw * uv + pitch * (1.0 + vv));
            double falling = Hypot(yaw * (1.0 + uu) - pitch * uv, pitch * (1.0 + vv) - yaw * uv);
            return Math.Max(rising, falling) / (2.0 * tangent);
        }

        // The helmet's aim (degrees, Helmet Sway not applied) for the camera's turn rates on screen (deg/s) at speed, their
        // length: the turn against them that moves the worst corner heights screen heights; none for a size not above 0.
        private static void Target(double yawRate, double pitchRate, double speed, double heights, float fovDegrees, float aspect,
            out double yaw, out double pitch)
        {
            yaw = 0.0;
            pitch = 0.0;
            if (!(heights > 0.0))
                return;

            double across = -yawRate / speed;
            double up = -pitchRate / speed;
            double reach = CornerHeights(across, up, fovDegrees, aspect);
            if (!(reach > 0.0))
                return;
            double degrees = heights / reach * DegreesPerRadian;
            yaw = across * degrees;
            pitch = up * degrees;
        }

        // to - from wrapped into (-180, 180], degrees.
        private static double DeltaAngle(double from, double to)
        {
            double delta = (to - from) % 360.0;
            if (delta > 180.0)
                return delta - 360.0;
            return delta <= -180.0 ? delta + 360.0 : delta;
        }

        private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
    }
}
