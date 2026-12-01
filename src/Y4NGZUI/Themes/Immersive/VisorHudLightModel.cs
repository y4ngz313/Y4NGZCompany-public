using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The numbers of the frame's projected-light treatment: scan lines fixed to the glass drifting down, a slow uneven
    /// shimmer, a slow breathing of every surface a little out of step, a soft band rolling down the frame and a short
    /// brightening when an element changes. One strength scales them all: 0 is off (no overlay at all), 1 the tuned look,
    /// 2 strong. Dimmings and lifts are shares of the ink's display brightness (<see cref="VisorHudLightPlan.Overlay"/>).
    /// </summary>
    internal static class VisorHudLightModel
    {
        internal const float MaxStrength = 2f;
        internal const float ScanPitch = 3f; // frame px from one scan line to the next
        internal const float ScanDim = 0.1f; // display brightness a line takes away at strength 1
        internal const float ScanBand = 0.9f; // frame px a scan line dims in full, centred on it
        internal const float ScanEdge = 0.3f; // frame px each side of the band over which the dimming ramps to nothing
        internal const float ScanDrift = 2.5f / ScanPitch; // pitches a second the lines move down: 2.5 frame px a second
        internal const float ShimmerDepth = 0.12f; // deepest shimmer dimming at strength 1
        internal const float BreathDepth = 0.08f; // the breathing's swing either side of its mean at strength 1: 100 % to 84 %
        internal const float BreathSeconds = 4f; // one breath
        internal const float BreathSpread = 0.25f; // the most of a breath one surface runs out of step with another
        internal const float BandLift = 0.15f; // how much brighter the ink reads at the rolling band's centre, strength 1
        internal const float BandHeight = 0.08f; // the band's height edge to edge, share of the frame's height
        internal const float BandCrossSeconds = 2.5f; // from wholly above the frame to wholly below it
        internal const float BandPeriodSeconds = 6f; // one band starts every this many seconds
        internal const float PulseLift = 0.08f; // a pulse's added brightness at its start, strength 1
        internal const float PulseSeconds = 0.4f; // a pulse's length
        internal const float PulseGap = 1f / 3f; // shortest time between two pulses of one element

        // The top line's look: the vitals, the compass with the clock and the contract card.
        internal const float TopLineScanDim = 0.25f; // display brightness a top-line scan line takes away at strength 1
        internal const float TopLineScanDimAtMax = 0.375f; // the same at MaxStrength: Light 2, a proposal Lawson has not judged
        internal const float TopLineScanBand = 0.3f; // frame px a top-line scan line dims in full
        internal const float TopLineScanEdge = 0.9f; // frame px each side of that band over which its dimming ramps
        internal const float GlowGain = 0.71f; // the top line's glow: its ink blurred, times this at strength 1
        internal const float GlowGainAtMax = 0.97f; // the same at MaxStrength (proposal)
        internal const float GlowCap = 0.22f; // the most a glow alpha shows before the scan's mean
        internal const float GlowSigma = 3.5f; // frame px, the blur's Gaussian
        internal const int GlowEndSigmas = 3; // sigmas a top-line glow runs past an open end: its last row under 1/255 at any strength
        internal const float TextCoverage = 0.19f; // share of a top-line label's cells (advance by cap) the 3270 face inks: its glow band's level

        private const double GoldenShare = 0.6180339887498949;

        private const double Tau = 2.0 * Math.PI;

        /// <summary>The strength clamped to 0..<see cref="MaxStrength"/>; NaN reads as 0.</summary>
        internal static float ClampStrength(float strength) =>
            !(strength > 0f) ? 0f : strength > MaxStrength ? MaxStrength : strength;

        /// <summary>Whether the treatment exists at all: the clamped strength is above 0.</summary>
        internal static bool Enabled(float strength) => ClampStrength(strength) > 0f;

        /// <summary>
        /// The scan lines' phase at <paramref name="seconds"/>, 0..1: the lines sit at y = (n + phase) *
        /// <see cref="ScanPitch"/> frame px, so they drift down <see cref="ScanDrift"/> pitches a second.
        /// </summary>
        internal static float ScanPhase(float seconds)
        {
            double travelled = seconds * (double)ScanDrift;
            return (float)(travelled - Math.Floor(travelled));
        }

        /// <summary>
        /// The shimmer's brightness factor at (<paramref name="u"/>, <paramref name="v"/>), 0..1 across the frame, and
        /// <paramref name="seconds"/>: 1 minus up to <see cref="ShimmerDepth"/> times the clamped strength. Three
        /// travelling waves of 0.17, 0.26 and 0.37 Hz, none shorter than 0.45 of the view in u or 0.67 in v, so the
        /// dimming drifts in broad patches. Exactly 1 at strength 0.
        /// </summary>
        internal static float Shimmer(float u, float v, float seconds, float strength)
        {
            float s = ClampStrength(strength);
            if (s == 0f)
                return 1f;

            double wave = 0.45 * Math.Sin(Tau * (1.3 * u + 0.6 * v + 0.17 * seconds))
                + 0.35 * Math.Sin(Tau * (-0.8 * u + 1.5 * v + 0.26 * seconds) + 1.9)
                + 0.20 * Math.Sin(Tau * (2.2 * u - 0.9 * v + 0.37 * seconds) + 4.3);
            return (float)(1.0 - ShimmerDepth * s * (0.5 + 0.5 * wave));
        }

        /// <summary>
        /// A change pulse's added brightness <paramref name="sinceStart"/> seconds after it started:
        /// <see cref="PulseLift"/> times the clamped strength at the start, easing to 0 by <see cref="PulseSeconds"/>
        /// along (1 - t / PulseSeconds)^2, which meets 0 with no step and no kink. 0 before the start, from
        /// <see cref="PulseSeconds"/> on, and at NaN.
        /// </summary>
        internal static float Pulse(float sinceStart, float strength)
        {
            if (!(sinceStart >= 0f) || sinceStart >= PulseSeconds)
                return 0f;

            double rest = 1.0 - sinceStart / (double)PulseSeconds;
            return (float)(PulseLift * ClampStrength(strength) * rest * rest);
        }

        /// <summary>
        /// The breathing's brightness factor <paramref name="seconds"/> in for a surface <paramref name="phase"/> of a
        /// breath out of step (<see cref="BreathPhase"/>): 1 - <see cref="BreathDepth"/> × s × (1 - cos), so it runs
        /// smoothly between 1 and 1 - 2 × <see cref="BreathDepth"/> × s once every <see cref="BreathSeconds"/> about a
        /// mean of 1 - <see cref="BreathDepth"/> × s, with s the clamped strength. Exactly 1 at strength 0.
        /// </summary>
        internal static float Breath(float seconds, float phase, float strength)
        {
            float s = ClampStrength(strength);
            if (s == 0f)
                return 1f;

            double turn = seconds / (double)BreathSeconds + phase;
            return (float)(1.0 - BreathDepth * s * (1.0 - Math.Cos(Tau * turn)));
        }

        /// <summary>
        /// How far out of step the surface in slot <paramref name="slot"/> breathes, a share of a breath in
        /// [0, <see cref="BreathSpread"/>): the golden-ratio sequence, so no two of the first slots share a phase.
        /// </summary>
        internal static float BreathPhase(int slot)
        {
            double turn = (slot < 0 ? 0 : slot) * GoldenShare;
            return (float)(BreathSpread * (turn - Math.Floor(turn)));
        }

        /// <summary>
        /// The rolling band's centre <paramref name="seconds"/> in, a share of the frame's height from its top: each
        /// <see cref="BandPeriodSeconds"/> a band crosses at an even speed in <see cref="BandCrossSeconds"/>, from half its
        /// height above the frame to half its height below it. NaN while none crosses and for NaN.
        /// </summary>
        internal static float BandCentre(float seconds)
        {
            double t = seconds - Math.Floor(seconds / (double)BandPeriodSeconds) * BandPeriodSeconds;
            if (!(t < BandCrossSeconds))
                return float.NaN;
            return (float)(-BandHeight / 2.0 + (1.0 + BandHeight) * t / BandCrossSeconds);
        }

        /// <summary>
        /// The band's lift at <paramref name="v"/>, a share of the frame's height from its top, with its centre at
        /// <paramref name="centre"/> (<see cref="BandCentre"/>): <see cref="BandLift"/> × the clamped strength at the centre,
        /// a raised cosine falling to 0 at <see cref="BandHeight"/> / 2 either side, so the band has no hard edge. 0
        /// outside it, while none crosses (NaN centre) and at strength 0.
        /// </summary>
        internal static float Band(float v, float centre, float strength)
        {
            float d = v - centre;
            if (!(d > -BandHeight / 2f && d < BandHeight / 2f))
                return 0f;
            return (float)(BandLift * ClampStrength(strength) * 0.5 * (1.0 + Math.Cos(Tau * d / BandHeight)));
        }

        /// <summary>
        /// Whether a band centred at <paramref name="centre"/> (<see cref="BandCentre"/>), half its height either side,
        /// overlaps the span <paramref name="top"/>..<paramref name="bottom"/> (shares of the frame's height from its top).
        /// False for a NaN centre.
        /// </summary>
        internal static bool BandOver(float centre, float top, float bottom) =>
            centre + BandHeight / 2f > top && centre - BandHeight / 2f < bottom;

        /// <summary>
        /// The lift of a vertex under both a band lift <paramref name="band"/> and another lift <paramref name="lift"/> (a
        /// pulse): (1 + band)(1 + lift) - 1, so the two multiply as the overlay's net factor does.
        /// </summary>
        internal static float Lifted(float band, float lift) => (1f + band) * (1f + lift) - 1f;

        /// <summary>
        /// The mean display brightness factor the light leaves on a resting stroke at <paramref name="strength"/>: the
        /// scan lines' share of a pitch (a full band and half of each ramp), the shimmer's mean and the breathing's mean.
        /// 1 at strength 0.
        /// </summary>
        internal static float RestFactor(float strength)
        {
            float s = ClampStrength(strength);
            float scan = ScanDim * s * (ScanBand + ScanEdge) / ScanPitch;
            return (1f - scan) * (1f - ShimmerDepth * s / 2f) * (1f - BreathDepth * s);
        }

        /// <summary>
        /// The top line's glow gain (the vitals, the compass with the clock and the contract card) at
        /// <paramref name="strength"/>: 0 at 0, <see cref="GlowGain"/> at 1 and <see cref="GlowGainAtMax"/> at
        /// <see cref="MaxStrength"/>, linear between.
        /// </summary>
        internal static float GlowGainAt(float strength)
        {
            float s = ClampStrength(strength);
            return s <= 1f ? GlowGain * s : GlowGain + (GlowGainAtMax - GlowGain) * (s - 1f) / (MaxStrength - 1f);
        }

        /// <summary>
        /// The mean display brightness the top line's scan lines (<see cref="VisorHudScanLook.TopLine"/>) leave at
        /// <paramref name="strength"/>: a full band and half of each ramp in every pitch. The glow cannot follow the
        /// drifting lines, so it takes this flat factor instead.
        /// </summary>
        internal static float GlowScan(float strength) =>
            1f - VisorHudScanLook.TopLine.Dimming(strength) * (TopLineScanBand + TopLineScanEdge) / ScanPitch;

        /// <summary>
        /// The factor on an authored glow alpha at <paramref name="strength"/>, before <see cref="GlowCapAt"/>: the
        /// authored bytes are the look at strength 1 (gain <see cref="GlowGain"/>, capped at <see cref="GlowCap"/>, times
        /// <see cref="GlowScan"/> at 1), so it is 1 there and 0 at strength 0.
        /// </summary>
        internal static float GlowFactor(float strength) =>
            GlowGainAt(strength) * GlowScan(strength) / (GlowGain * GlowScan(1f));

        /// <summary>The most a glow alpha shows at <paramref name="strength"/>: <see cref="GlowCap"/> times <see cref="GlowScan"/>.</summary>
        internal static float GlowCapAt(float strength) => GlowCap * GlowScan(strength);
    }

    /// <summary>
    /// One element's pulse rate limit: a start within <see cref="VisorHudLightModel.PulseGap"/> of the last accepted one
    /// is refused, so no four starts fall inside one second. <c>default</c> accepts its first start.
    /// </summary>
    internal struct VisorHudPulseGate
    {
        private bool _started;
        private float _last; // the last accepted start, seconds

        /// <summary>True, and recorded, when a pulse may start at <paramref name="now"/>; NaN is refused.</summary>
        internal bool TryStart(float now)
        {
            if (float.IsNaN(now) || _started && now - _last < VisorHudLightModel.PulseGap)
                return false;

            _started = true;
            _last = now;
            return true;
        }
    }
}
