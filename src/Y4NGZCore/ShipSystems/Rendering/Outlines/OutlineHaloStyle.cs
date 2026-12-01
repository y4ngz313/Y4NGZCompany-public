using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    /// <summary>
    /// The stepped halo's numbers (band radii and alphas, hidden-part factor, visibility
    /// tolerances, palette, and the vanilla scan node's pop-in and fade curves); <c>docs/CCTV_OPERATIONS.md</c>
    /// ("Outline effect") describes the halo. Y4NGZUpgrades keeps its own copy with the same numbers, except the
    /// display-depth tolerance, which only Core's effect uses. No UnityEngine reference, so
    /// Unity-free checks link this file.
    /// </summary>
    public static class OutlineHaloStyle
    {
        /// <summary>The target height, in pixels, the base band widths are authored for (vanilla's 860 x 520 view).</summary>
        public const int ReferenceTargetHeight = 520;

        /// <summary>The near band's radius at <see cref="ReferenceTargetHeight"/>, in pixels.</summary>
        public const int NearBandPixels = 2;

        /// <summary>The far band's radius at <see cref="ReferenceTargetHeight"/>, in pixels.</summary>
        public const int FarBandPixels = 4;

        /// <summary>The largest near band radius any target height gets.</summary>
        public const int MaxNearBandPixels = 4;

        /// <summary>The largest far band radius any target height gets; it bounds the halo's per-pixel loop.</summary>
        public const int MaxFarBandPixels = 8;

        /// <summary>The near band's alpha over the scene.</summary>
        public const float NearAlpha = 0.45f;

        /// <summary>The far band's alpha over the scene.</summary>
        public const float FarAlpha = 0.18f;

        /// <summary>The alpha factor of the halo around a part the camera cannot see.</summary>
        public const float HiddenAlphaFactor = 0.40f;

        /// <summary>A surface counts as visible up to this fraction of the scene's eye depth behind it.</summary>
        public const float HiddenDepthToleranceFraction = 0.02f;

        /// <summary>A surface counts as visible up to this many metres behind the scene, on top of the fraction.</summary>
        public const float HiddenDepthToleranceMetres = 0.05f;

        /// <summary>
        /// With <c>OutlineEffect.DepthTestAgainstDisplay</c> (the turret feed) a surface counts as visible up to this
        /// many metres behind the display's depth, with no distance fraction. The mask redraws a target with absolute
        /// matrices where HDRP drew it camera-relative; an offline HDRP 14.0.8 probe (D3D11, reversed Z, world offsets
        /// up to 400 m, view depths up to 250 m) measured the two depths at most 3.6 mm apart.
        /// </summary>
        public const float DisplayDepthToleranceMetres = 0.005f;

        /// <summary>The side of one occupancy block, in pixels.</summary>
        public const int OccupancyBlockPixels = 8;

        /// <summary>The pop-in curve's length: <see cref="PopIn"/> reaches 1 here.</summary>
        public const float PopInSeconds = 0.45f;

        /// <summary>The fade curve's length: <see cref="Fade"/> reaches 0 here.</summary>
        public const float FadeOutSeconds = 0.2333f;

        private static readonly byte[] RedBytes = { 255, 10, 0 };
        private static readonly byte[] BlueBytes = { 0, 178, 255 };
        private static readonly byte[] GreenBytes = { 88, 255, 0 };

        // ObjectScannerUIAppear.anim and ObjectScannerUIDisappear.anim, the Circle CanvasGroup alpha.
        private static readonly float[] PopInTimes = { 0f, 0.0667f, 0.25f, 0.45f };
        private static readonly float[] PopInValues = { 0f, 0.3f, 0.8425f, 1f };
        private static readonly float[] FadeTimes = { 0f, 0.0333f, 0.1167f, 0.2333f };
        private static readonly float[] FadeValues = { 1f, 1f, 0.3f, 0f };

        /// <summary>Red, sRGB 0-255: Core's channel 0 (hostile).</summary>
        public static IReadOnlyList<byte> Red => RedBytes;

        /// <summary>Blue, sRGB 0-255: Core's channel 2 (player).</summary>
        public static IReadOnlyList<byte> Blue => BlueBytes;

        /// <summary>Green, sRGB 0-255: Core's channel 1 (item).</summary>
        public static IReadOnlyList<byte> Green => GreenBytes;

        /// <summary>The pop-in curve's key times, in seconds.</summary>
        public static IReadOnlyList<float> PopInKeyTimes => PopInTimes;

        /// <summary>The pop-in curve's key values (opacity).</summary>
        public static IReadOnlyList<float> PopInKeyValues => PopInValues;

        /// <summary>The fade curve's key times, in seconds.</summary>
        public static IReadOnlyList<float> FadeKeyTimes => FadeTimes;

        /// <summary>The fade curve's key values (opacity factor).</summary>
        public static IReadOnlyList<float> FadeKeyValues => FadeValues;

        /// <summary>
        /// Core's palette per outline channel: 0 Red, 1 Green, 2 Blue. Any other channel draws as channel 0, the
        /// way the effect has always treated it.
        /// </summary>
        public static IReadOnlyList<byte> ChannelColor(int channel)
        {
            switch (channel)
            {
                case 1: return GreenBytes;
                case 2: return BlueBytes;
                default: return RedBytes;
            }
        }

        /// <summary>
        /// The near and far band radii, in pixels, for a target <paramref name="targetHeight"/> pixels tall:
        /// the reference radii scaled by height / <see cref="ReferenceTargetHeight"/> and rounded, near in
        /// [1, <see cref="MaxNearBandPixels"/>] and far in [near + 1, <see cref="MaxFarBandPixels"/>].
        /// </summary>
        public static void BandRadii(int targetHeight, out int near, out int far)
        {
            double scale = targetHeight / (double)ReferenceTargetHeight;
            near = Clamp((int)Math.Floor(NearBandPixels * scale + 0.5), 1, MaxNearBandPixels);
            far = Clamp((int)Math.Floor(FarBandPixels * scale + 0.5), near + 1, MaxFarBandPixels);
        }

        /// <summary>
        /// The visibility tolerance the mask shader gets (<c>_Y4NGZHaloDepthParams</c> z = <paramref name="fraction"/>,
        /// w = <paramref name="metres"/>). With <paramref name="depthTestAgainstDisplay"/>: no fraction and
        /// <see cref="DisplayDepthToleranceMetres"/>, so a part more than 5 mm behind the display's depth counts as
        /// hidden at every distance. Otherwise <see cref="HiddenDepthToleranceFraction"/> and
        /// <see cref="HiddenDepthToleranceMetres"/>.
        /// </summary>
        public static void DepthTolerance(bool depthTestAgainstDisplay, out float fraction, out float metres)
        {
            if (depthTestAgainstDisplay)
            {
                fraction = 0f;
                metres = DisplayDepthToleranceMetres;
                return;
            }

            fraction = HiddenDepthToleranceFraction;
            metres = HiddenDepthToleranceMetres;
        }

        /// <summary>The pop-in opacity <paramref name="t"/> seconds after a target appeared: 0 at 0, 1 from <see cref="PopInSeconds"/>.</summary>
        public static float PopIn(float t)
        {
            return float.IsNaN(t) ? 0f : Evaluate(PopInTimes, PopInValues, t);
        }

        /// <summary>The fade factor <paramref name="t"/> seconds after a target's hold ended: 1 at 0, 0 from <see cref="FadeOutSeconds"/>.</summary>
        public static float Fade(float t)
        {
            return float.IsNaN(t) ? 0f : Evaluate(FadeTimes, FadeValues, t);
        }

        /// <summary>
        /// The pop-in time at which <see cref="PopIn"/> reaches <paramref name="opacity"/>: 0 at or below 0 (and for
        /// NaN), <see cref="PopInSeconds"/> at or above 1. A request during a fade resumes the pop-in from here.
        /// </summary>
        public static float InversePopIn(float opacity)
        {
            if (!(opacity > PopInValues[0]))
                return PopInTimes[0];

            int last = PopInValues.Length - 1;
            if (opacity >= PopInValues[last])
                return PopInTimes[last];

            for (int i = 1; i <= last; i++)
            {
                if (opacity > PopInValues[i])
                    continue;

                float span = PopInValues[i] - PopInValues[i - 1];
                float k = span > 0f ? (opacity - PopInValues[i - 1]) / span : 0f;
                return PopInTimes[i - 1] + (PopInTimes[i] - PopInTimes[i - 1]) * k;
            }

            return PopInTimes[last];
        }

        /// <summary>
        /// One target's opacity at <paramref name="now"/>: <see cref="PopIn"/> since <paramref name="shownAt"/> while
        /// the hold lasts, then the opacity the hold ended at times <see cref="Fade"/> since <paramref name="holdUntil"/>.
        /// </summary>
        public static float Opacity(float now, float shownAt, float holdUntil)
        {
            if (now <= holdUntil)
                return PopIn(now - shownAt);

            return PopIn(holdUntil - shownAt) * Fade(now - holdUntil);
        }

        /// <summary>True once the fade after <paramref name="holdUntil"/> has run its full <see cref="FadeOutSeconds"/>.</summary>
        public static bool FadeFinished(float now, float holdUntil)
        {
            float t = now - holdUntil;
            return float.IsNaN(t) || t >= FadeOutSeconds;
        }

        // Piecewise linear through the keys; held at the first value before the first key and at
        // the last value after the last key. PopIn and Fade return 0 for NaN before calling this.
        private static float Evaluate(float[] times, float[] values, float t)
        {
            if (!(t > times[0]))
                return values[0];

            int last = times.Length - 1;
            if (t >= times[last])
                return values[last];

            for (int i = 1; i <= last; i++)
            {
                if (t > times[i])
                    continue;

                float k = (t - times[i - 1]) / (times[i] - times[i - 1]);
                return values[i - 1] + (values[i] - values[i - 1]) * k;
            }

            return values[last];
        }

        private static int Clamp(int value, int min, int max)
        {
            return value < min ? min : value > max ? max : value;
        }
    }
}
