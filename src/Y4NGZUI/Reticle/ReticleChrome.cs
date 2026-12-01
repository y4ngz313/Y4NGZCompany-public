using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>Reticle chrome applied after provider geometry, without changing its shape or placement.</summary>
    internal readonly struct ReticleChrome
    {
        /// <summary>The stroke the provider geometry is authored at, in reticle units.</summary>
        internal const float ReferenceStroke = 2f;

        internal readonly Color SegmentColor;
        internal readonly Color HitMarkerColor;
        internal readonly Color MarkColor;
        internal readonly float StrokeScale;

        private ReticleChrome(Color segmentColor, Color hitMarkerColor, Color markColor, float strokeScale)
        {
            SegmentColor = segmentColor;
            HitMarkerColor = hitMarkerColor;
            MarkColor = markColor;
            StrokeScale = strokeScale;
        }

        /// <summary>
        /// The chrome while no theme is attached: white bars at the authored stroke, and the hit marker and the always-on
        /// centre mark in <paramref name="accent"/>, the Color Theme accent.
        /// </summary>
        internal static ReticleChrome Unthemed(Color accent) => new ReticleChrome(Color.white, accent, accent, 1f);

        /// <summary>
        /// A theme's own chrome, used instead of <see cref="Unthemed"/> while a theme is attached to the reticle; the
        /// centre mark takes <paramref name="segmentColor"/>. <paramref name="strokeWidth"/> is the reference bar's
        /// stroke in reticle units; a non-positive or NaN width keeps the authored stroke.
        /// </summary>
        internal static ReticleChrome Themed(Color segmentColor, Color hitMarkerColor, float strokeWidth)
        {
            float scale = strokeWidth > 0f ? strokeWidth / ReferenceStroke : 1f;
            return new ReticleChrome(segmentColor, hitMarkerColor, segmentColor, scale);
        }

        internal ReticleSegment ApplyStroke(ReticleSegment segment)
        {
            // Square centre pips are fills, not outlines. Bar length, centre and rotation belong
            // to the provider geometry; only the bar's minor dimension receives the chrome's stroke.
            if (StrokeScale == 1f || segment.Width == segment.Height)
                return segment;

            float width = segment.Width;
            float height = segment.Height;
            if (width < height)
                width *= StrokeScale;
            else
                height *= StrokeScale;

            return new ReticleSegment(
                segment.X, segment.Y, width, height, segment.RotationDegrees, segment.Opacity);
        }
    }
}
