using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The immersive theme's ink: the frame's and warning colours and the numbers of its ink, edge and text.</summary>
    internal static class ImmersiveStyle
    {
        internal static readonly Color32 Frame = new Color32(190, 229, 251, 255); // #BEE5FB
        internal static readonly Color32 Warning = new Color32(255, 194, 26, 255); // #FFC21A
        internal static readonly Color32 Accent = new Color32(130, 198, 255, 255); // #82C6FF: the player menu's values, headers and selected item
        internal static readonly Color32 Plate = new Color32(6, 17, 25, 255); // #061119: the player menu's dark plate and popup card

        internal const float InkAlphaMax = 0.95f, GlowBlurPx = 3.5f, GlowGain = 0.55f, GlowMix = 0.6f;

        // The dark edge under the frame's strokes, labels and icons (VisorFrameEdge): a stroke's black band reaches EdgePx
        // past its ink at EdgeAlpha, full from EdgeFullLevel up and weaker in proportion below; a label's outline is EdgePx
        // wide, at most TextEdgeCapShare of its cap height (a tenth of its font size, the font size being the cap height over
        // the font's 0.698 em cap), and with a heavy label's extra glyph edge at most TextEdgePaddingShare of the font's atlas
        // padding (0.96, just over the 0.956 that Plex Mono's light labels reach, so they never change); an icon's eight
        // copies sit IconEdgePx out at IconEdgeAlpha each.
        internal const float EdgePx = 2.2f, EdgeAlpha = 0.72f, EdgeFullLevel = 0.35f, TextEdgeCapShare = 0.1f / 0.698f;
        internal const float TextEdgePaddingShare = 0.96f;
        internal const float IconEdgePx = 2.2f, IconEdgeAlpha = 0.72f;

        /// <summary>The sheet's supersampling: the sheet's text strokes are whole numbers of these px.</summary>
        internal const int Supersample = 3;

        /// <summary>How far a heavy label's glyph edges sit outside a light one's, frame px: one supersampled px (the sheet's treated text stroke is 2, the frame's 1).</summary>
        internal const float HeavyEdgePx = 1f / Supersample;

        /// <summary>
        /// How far the drawn single-glyph ellipsis reaches past its glyph's cell, in caps: the game draws its dots about 0.27, 0.73 and 1.19 cap
        /// from the cell's start and the last dot's right edge ends about 0.42 cap past the cell's end (measured on stills of the drawn card).
        /// A cut text ending in it gets a glyph limit from the room less this overhang, so its ink stays within its right limit. The
        /// <c>"..."</c> fallback is three ordinary cells and has none.
        /// </summary>
        internal const float EllipsisOverhangPerCap = 0.42f;

        /// <summary>The frame font's advance over its cap height until a renderer's measure arrives.</summary>
        internal const float DefaultAdvancePerCap = 0.86f;
    }
}
