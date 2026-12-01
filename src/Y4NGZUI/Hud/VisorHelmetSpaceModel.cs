using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-F): where the helmet sits on screen, as plain float math, engine-free so the regression rows run it.
    /// The host tracks one point fixed on the helmet and passes its viewport offset from the frame centre and the
    /// field-of-view scale; the fog stage reads its maps, grain and breath rect in the helmet UV they give. A feature
    /// fixed on the helmet at helmet UV h shows on screen at 0.5 + offset + (h - 0.5) * scale, one axis at a time; at
    /// rest (offset 0, scale 1) helmet UV is screen UV. Inputs are sanitised: NaN reads as 0 unless stated and inputs
    /// clamp.
    /// </summary>
    internal static class VisorHelmetSpaceModel
    {
        internal const float RestFieldOfView = 66f; // vanilla's default gameplay field of view, degrees: the pose the maps are authored for
        internal const float GlassDepth = 0.3f; // metres in front of the camera of the reference point tracked on the helmet
        internal const float MaxOffset = 0.1f; // largest helmet offset from the frame centre, UV; beyond it the offset clamps
        internal const float MinScale = 0.5f; // smallest helmet scale on screen, relative to rest
        internal const float MaxScale = 2f; // largest helmet scale on screen, relative to rest

        private const double RadiansPerHalfDegree = Math.PI / 360.0; // radians in half a degree: a field of view's half angle

        /// <summary>
        /// The helmet's on-screen scale for a field of view in degrees: tan(<see cref="RestFieldOfView"/> / 2) /
        /// tan(fov / 2), clamped to [<see cref="MinScale"/>, <see cref="MaxScale"/>]. NaN, 0 or less, and 180 or more
        /// read as 1.
        /// </summary>
        internal static float Scale(float fieldOfViewDegrees)
        {
            if (!(fieldOfViewDegrees > 0f) || fieldOfViewDegrees >= 180f)
                return 1f;

            double scale = Math.Tan(RestFieldOfView * RadiansPerHalfDegree) / Math.Tan(fieldOfViewDegrees * RadiansPerHalfDegree);
            return ClampScale((float)scale);
        }

        /// <summary>The helmet's offset on one axis: the tracked point's viewport coordinate minus 0.5, clamped to ±<see cref="MaxOffset"/>. NaN reads as 0.</summary>
        internal static float Offset(float viewportCoordinate) =>
            float.IsNaN(viewportCoordinate) ? 0f : ClampOffset(viewportCoordinate - 0.5f);

        /// <summary>
        /// Screen UV to helmet UV on one axis: (screen - 0.5 - offset) / scale + 0.5. The offset clamps to
        /// ±<see cref="MaxOffset"/> (NaN as 0) and the scale to [<see cref="MinScale"/>, <see cref="MaxScale"/>] (NaN as 1).
        /// </summary>
        internal static float HelmetCoordinate(float screen, float offset, float scale) =>
            (ZeroIfNaN(screen) - 0.5f - ClampOffset(offset)) / ClampScale(scale) + 0.5f;

        /// <summary>Helmet UV to screen UV on one axis, the inverse of <see cref="HelmetCoordinate"/>: 0.5 + offset + (helmet - 0.5) * scale, sanitised alike.</summary>
        internal static float ScreenCoordinate(float helmet, float offset, float scale) =>
            0.5f + ClampOffset(offset) + (ZeroIfNaN(helmet) - 0.5f) * ClampScale(scale);

        /// <summary>A helmet offset clamped to ±<see cref="MaxOffset"/>; NaN reads as 0.</summary>
        internal static float ClampOffset(float offset)
        {
            if (float.IsNaN(offset))
                return 0f;
            return offset < -MaxOffset ? -MaxOffset : offset > MaxOffset ? MaxOffset : offset;
        }

        /// <summary>A helmet scale clamped to [<see cref="MinScale"/>, <see cref="MaxScale"/>]; NaN reads as 1.</summary>
        internal static float ClampScale(float scale)
        {
            if (float.IsNaN(scale))
                return 1f;
            return scale < MinScale ? MinScale : scale > MaxScale ? MaxScale : scale;
        }

        private static float ZeroIfNaN(float value) => float.IsNaN(value) ? 0f : value;
    }
}
