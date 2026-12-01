using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What a menu graphic's masks leave of it (<see cref="VisorMenuClip"/>).</summary>
    internal enum VisorMenuClipKind
    {
        /// <summary>No mask above it, or not maskable: nothing is clipped.</summary>
        None,

        /// <summary>The part inside the rect is drawn and hit.</summary>
        Rect,

        /// <summary>Nothing is drawn or hit: the masks' rects do not overlap each other, or not the root canvas.</summary>
        Empty,
    }

    /// <summary>
    /// The flat clip a menu graphic takes while its <c>RectMask2D</c>s are off for the bend, in canvas px (<see cref="VisorMenuBendMap"/>):
    /// what uGUI's own clipping would give it. <see cref="Chain"/> intersects the masks' rects as <c>Clipping.FindCullAndClipWorldRect</c>
    /// does (an empty intersection is no valid rect) and, as <c>RectMask2D.PerformClipping</c> does, takes a rect that does not overlap the
    /// root canvas as no valid rect too; a graphic with no valid rect is culled, so its clip is <see cref="VisorMenuClipKind.Empty"/>. The
    /// cut (<see cref="VisorMenuBendCut"/>) and the glyph bend (<see cref="VisorMenuBendGlyph"/>) keep exactly the part inside it, before
    /// they bend, so the drawn clip edge is the bent flat edge; the raycaster drops a hit outside it (<see cref="VisorMenuBendHit.Keeps"/>).
    /// Engine-free; allocates nothing.
    /// </summary>
    internal readonly struct VisorMenuClip
    {
        internal readonly VisorMenuClipKind Kind;

        /// <summary>The rect's edges, canvas px; all 0 unless <see cref="Kind"/> is <see cref="VisorMenuClipKind.Rect"/>.</summary>
        internal readonly float XMin, YMin, XMax, YMax;

        private VisorMenuClip(VisorMenuClipKind kind, float xMin, float yMin, float xMax, float yMax)
        {
            Kind = kind;
            XMin = xMin;
            YMin = yMin;
            XMax = xMax;
            YMax = yMax;
        }

        /// <summary>No clip: the graphic is drawn and hit whole.</summary>
        internal static VisorMenuClip None => default;

        /// <summary>
        /// The clip under the masks <paramref name="masks"/>[0..<paramref name="count"/>), each its <c>RectMask2D</c>'s rect in canvas px
        /// inset by its padding, on a root canvas whose rect is <paramref name="root"/> (canvas px: 0, 0, width, height):
        /// <see cref="None"/> for no mask, <see cref="VisorMenuClipKind.Empty"/> when the intersection has no area or does not overlap the
        /// root by some area, else the intersection. A NaN or infinite edge throws (the caller's fault path).
        /// </summary>
        internal static VisorMenuClip Chain(Rect[] masks, int count, Rect root)
        {
            if (count <= 0)
                return default;

            float xMin = float.NegativeInfinity, yMin = float.NegativeInfinity, xMax = float.PositiveInfinity, yMax = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Rect mask = masks[i];
                if (!IsFinite(mask.xMin) || !IsFinite(mask.yMin) || !IsFinite(mask.xMax) || !IsFinite(mask.yMax))
                    throw new ArgumentException("menu bend: a mask rect is not finite");
                if (xMin < mask.xMin)
                    xMin = mask.xMin;
                if (yMin < mask.yMin)
                    yMin = mask.yMin;
                if (xMax > mask.xMax)
                    xMax = mask.xMax;
                if (yMax > mask.yMax)
                    yMax = mask.yMax;
            }

            if (!(xMax > xMin && yMax > yMin) || !(root.xMax > xMin && root.xMin < xMax && root.yMax > yMin && root.yMin < yMax))
                return new VisorMenuClip(VisorMenuClipKind.Empty, 0f, 0f, 0f, 0f);
            return new VisorMenuClip(VisorMenuClipKind.Rect, xMin, yMin, xMax, yMax);
        }

        /// <summary>
        /// True when the canvas point <paramref name="point"/> is kept: always with no clip, never when empty, and inside the rect as
        /// <c>Rect.Contains</c> counts it (the minimum edges in, the maximum edges out).
        /// </summary>
        internal bool Contains(Vector2 point) =>
            Kind == VisorMenuClipKind.None
            || Kind == VisorMenuClipKind.Rect && point.x >= XMin && point.x < XMax && point.y >= YMin && point.y < YMax;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
