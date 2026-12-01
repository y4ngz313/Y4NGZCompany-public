using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The dark edge the frame draws under what it generates: a black band around each stroke, a black TMP outline
    /// around each label's glyphs and eight black copies around each icon (<see cref="ImmersiveStyle.EdgePx"/> and its
    /// kin). Engine-free.
    /// </summary>
    internal static class VisorFrameEdge
    {
        /// <summary>The black copies an icon's edge draws before the icon itself (<see cref="IconCopy"/>).</summary>
        internal const int IconCopies = 8;

        private const float Feather = 0.5f; // half a band's edge fade, px

        internal static readonly Color32 Black = new Color32(0, 0, 0, 255);

        /// <summary>
        /// A label's outline colour: black at <see cref="ImmersiveStyle.EdgeAlpha"/> over <see cref="ImmersiveStyle.InkAlphaMax"/>,
        /// so a level-1 label's alpha brings it to <see cref="ImmersiveStyle.EdgeAlpha"/>.
        /// </summary>
        internal static Color OutlineColour => new Color(0f, 0f, 0f, ImmersiveStyle.EdgeAlpha / ImmersiveStyle.InkAlphaMax);

        /// <summary>
        /// A band of <paramref name="halfWidth"/> at the midpoint of a 1 px feather: solid out to <paramref name="inner"/>,
        /// clear at <paramref name="outer"/>, both from the band's centre line.
        /// </summary>
        internal static void Band(float halfWidth, out float inner, out float outer)
        {
            inner = Math.Max(halfWidth - Feather, 0f);
            outer = halfWidth + Feather;
        }

        /// <summary>The half-width of a stroke's edge band: the stroke's own half-width and <see cref="ImmersiveStyle.EdgePx"/>.</summary>
        internal static float HalfWidth(float strokeWidth) => strokeWidth * 0.5f + ImmersiveStyle.EdgePx;

        /// <summary>The edge's strength at a stroke level: level over <see cref="ImmersiveStyle.EdgeFullLevel"/>, 0..1.</summary>
        internal static float Strength(float level)
        {
            float strength = level / ImmersiveStyle.EdgeFullLevel;
            return !(strength > 0f) ? 0f : strength > 1f ? 1f : strength;
        }

        /// <summary>The edge band's solid alpha at a stroke level: <see cref="ImmersiveStyle.EdgeAlpha"/> times its strength.</summary>
        internal static float Alpha(float level) => ImmersiveStyle.EdgeAlpha * Strength(level);

        /// <summary>
        /// A tick edge vertex at a tick's <paramref name="level"/>: black, its <paramref name="weight"/> (its alpha at level 1,
        /// 0..255) times the edge's strength, so it stays full down to <see cref="ImmersiveStyle.EdgeFullLevel"/>.
        /// </summary>
        internal static Color32 TickColour(float weight, float level) =>
            new Color32(0, 0, 0, (byte)(Strength(level) * weight + 0.5f));

        /// <summary>A label's edge width, frame px: <see cref="ImmersiveStyle.EdgePx"/>, at most <see cref="ImmersiveStyle.TextEdgeCapShare"/> of its cap height.</summary>
        internal static float TextWidth(float cap) => Math.Min(ImmersiveStyle.EdgePx, ImmersiveStyle.TextEdgeCapShare * cap);

        /// <summary>
        /// A label's edge width in a font whose atlas padding is <paramref name="padding"/> frame px, with its glyph edge
        /// <paramref name="heavy"/> frame px further out: <see cref="TextWidth"/>, cut so that the heavy step and the width
        /// together stay within <see cref="ImmersiveStyle.TextEdgePaddingShare"/> of the padding, beyond which the font's
        /// distance field has nothing to draw the edge from, and, when <paramref name="clear"/> is above 0, at least
        /// <paramref name="clear"/> frame px inside the padding. Never below 0.
        /// </summary>
        internal static float TextFit(float cap, float heavy, float padding, float clear = 0f) =>
            Math.Max(0f, Math.Min(TextWidth(cap), Math.Min(ImmersiveStyle.TextEdgePaddingShare * padding, padding - clear) - heavy));

        /// <summary>
        /// TMP's <c>_OutlineWidth</c> for a label edge <paramref name="width"/> wide (<see cref="TextFit"/>) whose glyph edge
        /// moves <paramref name="edgePerDilate"/> frame px per unit of <c>_FaceDilate</c>. TMP centres an outline of w on the
        /// dilated edge, w times that factor each side; raising the dilate by the same w puts the whole band outside the
        /// face, <paramref name="width"/> wide.
        /// </summary>
        internal static float Outline(float width, float edgePerDilate) => width / (2f * edgePerDilate);

        /// <summary>
        /// Copy <paramref name="copy"/> of an icon's quad, drawn in this order: copies 0 to 7 black at
        /// <see cref="ImmersiveStyle.IconEdgeAlpha"/>, moved 45 degrees apart round a circle of <see cref="ImmersiveStyle.IconEdgePx"/>;
        /// copy 8 the icon itself, unmoved in its <paramref name="tint"/>.
        /// </summary>
        internal static void IconCopy(int copy, Color32 tint, out float x, out float y, out Color32 colour)
        {
            if (copy >= IconCopies)
            {
                x = y = 0f;
                colour = tint;
                return;
            }

            double angle = copy * (Math.PI / 4.0);
            x = (float)(ImmersiveStyle.IconEdgePx * Math.Cos(angle));
            y = (float)(ImmersiveStyle.IconEdgePx * Math.Sin(angle));
            colour = new Color32(0, 0, 0, (byte)(ImmersiveStyle.IconEdgeAlpha * 255f + 0.5f));
        }
    }
}
