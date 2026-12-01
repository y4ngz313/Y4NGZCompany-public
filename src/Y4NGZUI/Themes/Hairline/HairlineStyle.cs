using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H1): Hairline's fixed design tokens, read off the v6 sheet. Hairline colors never follow
    /// the color preset. Fonts and sprites come from the theme bundle, with the caller's fallback.
    /// </summary>
    internal static class HairlineStyle
    {
        /// <summary>Primary ink, #FCFCFC.</summary>
        internal static readonly Color Ink = new Color32(0xFC, 0xFC, 0xFC, 0xFF);

        /// <summary><see cref="Ink"/> at 0.55 alpha: secondary text and idle strokes.</summary>
        internal static readonly Color InkDim = new Color(Ink.r, Ink.g, Ink.b, 0.55f);

        /// <summary><see cref="Ink"/>'s alpha in a header's first run: a drop-off row's <c>[ACQUIRED]</c>.</summary>
        internal const float HeadAlpha = 0.85f;

        /// <summary>Selection and emphasis, #FC7200.</summary>
        internal static readonly Color Accent = new Color32(0xFC, 0x72, 0x00, 0xFF);

        /// <summary>Damage and critical states, #DE0206.</summary>
        internal static readonly Color Danger = new Color32(0xDE, 0x02, 0x06, 0xFF);

        /// <summary>The procedural hairline stroke in 1080p pixels; scale with <see cref="HairlineChrome.LocalPer1080Px"/>.</summary>
        internal const float StrokePx = 1.5f;

        /// <summary>
        /// <see cref="UnityEngine.UI.Image.pixelsPerUnitMultiplier"/> for every bundle sprite (coordinator
        /// ruling): sheet stroke weight on the vanilla HUD canvas.
        /// </summary>
        internal const float SpritePixelsPerUnitMultiplier = 2f;

        /// <summary>Card / plate: four bracket corners, no fill (9-sliced).</summary>
        internal const string FramePanel = "frame-panel";

        /// <summary>Label strip: a rule under the label (9-sliced).</summary>
        internal const string FrameStrip = "frame-strip";

        /// <summary>Hotbar slot: short bracket corners (9-sliced).</summary>
        internal const string FrameSlot = "frame-slot";

        /// <summary>Selected hotbar slot: brackets plus a bar below (9-sliced).</summary>
        internal const string FrameSlotSelected = "frame-slot-selected";

        /// <summary>One top-left corner; rotate for the others (9-sliced).</summary>
        internal const string BracketCorner = "bracket-corner";

        /// <summary>Meter outline (9-sliced).</summary>
        internal const string MeterTrack = "meter-track";

        /// <summary>Meter fill, inset in the track (9-sliced).</summary>
        internal const string MeterFill = "meter-fill";

        /// <summary>The bundle's Hairline font, or <paramref name="fallback"/> (the consumer's vanilla font) when it is missing.</summary>
        internal static TMP_FontAsset Font(TMP_FontAsset fallback)
        {
            return UiThemeBundle.TryGetFont(HudTheme.Hairline, out TMP_FontAsset font) && font != null ? font : fallback;
        }

        /// <summary>The bundle's Hairline sprite <paramref name="name"/>, or null; draw a procedural stroke then.</summary>
        internal static UnityEngine.Sprite Sprite(string name)
        {
            return UiThemeBundle.TryGetSprite(HudTheme.Hairline, name, out UnityEngine.Sprite sprite) && sprite != null
                ? sprite
                : null;
        }
    }
}
