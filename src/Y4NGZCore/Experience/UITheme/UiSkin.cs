using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>How a skin presents authored label text.</summary>
    public enum UiLabelCasing
    {
        /// <summary>Preserve the authored casing.</summary>
        AsAuthored = 0,

        /// <summary>Display labels in upper case.</summary>
        Upper = 1
    }

    /// <summary>The selection indicator used by a skin.</summary>
    public enum UiSelectionStyle
    {
        /// <summary>Frame the selected element.</summary>
        Frame = 0,

        /// <summary>Underline the selected element.</summary>
        Underline = 1
    }

    /// <summary>The framing treatment used by a skin.</summary>
    public enum UiFrameStyle
    {
        /// <summary>Do not draw a frame.</summary>
        None = 0,

        /// <summary>Draw a complete box.</summary>
        Box = 1,

        /// <summary>Draw only the frame's corner ticks.</summary>
        CornerTicks = 2
    }

    /// <summary>
    /// Transitional v2 chrome table (#1523 v3), one immutable row per HUD theme and colour preset.
    /// </summary>
    /// <remarks>
    /// <para>Read only by Y4NGZUI's v2 renderers, each deleted by its theme's slice, and by
    /// Y4NGZUpgrades 3900c51, which reads <c>UiThemeState.Skin</c> and every property from
    /// <see cref="FollowsColorPreset"/> through <see cref="FrameStyle"/> by reflection; keep those
    /// thirteen names and types, and keep <c>Skin</c> non-null. Removed once the Upgrades slice and the
    /// last v2 reader land.</para>
    /// <para>Not a theme identity source: the theme is <see cref="UiThemeState.CurrentHudTheme"/>, and a
    /// non-Vanilla theme's look lives in its <see cref="HudThemePackage"/>. Add no new readers.</para>
    /// <para>Only Vanilla has a row: Hairline's and Immersive's looks live entirely in their packages, and
    /// <see cref="For"/> returns the Vanilla row for both.</para>
    /// <para>Instances are cached per theme and colour preset; reading a skin does not allocate after
    /// initialization.</para>
    /// </remarks>
    public sealed class UiSkin
    {
        // Indexed by preset value: Default 0, retired 1, Green 2, Blue 3, Signal 4, Mint 5. Slot 1 (the retired
        // Orange) stays empty and For never reads it, since it normalizes the preset first.
        private const int PresetCount = HudColorPresets.SlotCount;
        private static readonly UiSkin[] Skins = CreateSkins();

        /// <summary>True only for Vanilla, whose accent follows the colour preset.</summary>
        public bool FollowsColorPreset { get; }

        /// <summary>The skin's accent colour.</summary>
        public Color Accent { get; }

        /// <summary>The skin's primary text colour.</summary>
        public Color Text { get; }

        /// <summary>The skin's outline colour.</summary>
        public Color Stroke { get; }

        /// <summary>Outline width in pixels at the 1080-unit reference height.</summary>
        public float StrokeWidth { get; }

        /// <summary>Corner radius in pixels at the 1080-unit reference height.</summary>
        public float CornerRadius { get; }

        /// <summary>Overall content opacity from zero to one.</summary>
        public float Opacity { get; }

        /// <summary>Panel fill colour; zero alpha means no fill.</summary>
        public Color PanelFill { get; }

        /// <summary>Label-strip colour; zero alpha means no strip.</summary>
        public Color LabelStrip { get; }

        /// <summary>Text size relative to vanilla, where one is unchanged.</summary>
        public float TextScale { get; }

        /// <summary>The casing applied to labels.</summary>
        public UiLabelCasing LabelCasing { get; }

        /// <summary>The treatment used to identify a selected element.</summary>
        public UiSelectionStyle SelectionStyle { get; }

        /// <summary>The treatment used for frames.</summary>
        public UiFrameStyle FrameStyle { get; }

        /// <summary>Whether control-tip glyphs are drawn as key caps.</summary>
        public bool KeyCapGlyphs { get; }

        private UiSkin(bool followsColorPreset, Color accent, Color text, Color stroke,
            float strokeWidth, float cornerRadius, float opacity, Color panelFill, Color labelStrip,
            float textScale, UiLabelCasing labelCasing, UiSelectionStyle selectionStyle,
            UiFrameStyle frameStyle, bool keyCapGlyphs)
        {
            FollowsColorPreset = followsColorPreset;
            Accent = accent;
            Text = text;
            Stroke = stroke;
            StrokeWidth = strokeWidth;
            CornerRadius = cornerRadius;
            Opacity = opacity;
            PanelFill = panelFill;
            LabelStrip = labelStrip;
            TextScale = textScale;
            LabelCasing = labelCasing;
            SelectionStyle = selectionStyle;
            FrameStyle = frameStyle;
            KeyCapGlyphs = keyCapGlyphs;
        }

        /// <summary>
        /// Returns the cached skin for a theme and preset. Hairline and Immersive have no row of their own and read the
        /// <see cref="HudTheme.Vanilla"/> row, as do undefined themes (including the retired values 1 and 3); undefined
        /// presets (including the retired 1, Orange) read as <see cref="HudColorPreset.Default"/>.
        /// </summary>
        public static UiSkin For(HudTheme theme, HudColorPreset preset)
        {
            theme = HudThemes.Normalize(theme);
            preset = HudColorPresets.Normalize(preset);

            // A theme without a v2 row (Hairline, Immersive: their looks live entirely in their packages)
            // draws the Vanilla row for the preset; the result is never null.
            return Skins[(int)theme * PresetCount + (int)preset] ?? Skins[(int)HudTheme.Vanilla * PresetCount + (int)preset];
        }

        private static UiSkin[] CreateSkins()
        {
            // Indexed by theme value; only Vanilla has rows. Every other slot stays empty (the retired
            // slots 1 and 3, Hairline, Immersive) and For falls back to the Vanilla row.
            var skins = new UiSkin[HudThemes.SlotCount * PresetCount];
            for (int preset = 0; preset < PresetCount; preset++)
            {
                if (!HudColorPresets.IsDefined((HudColorPreset)preset))
                    continue;

                UiPalette palette = UiPalette.For(UiThemeState.ThemeForPreset((HudColorPreset)preset));
                skins[(int)HudTheme.Vanilla * PresetCount + preset] = new UiSkin(
                    true, palette.Accent, Color.white, palette.Accent,
                    2f, 0f, 1f, Color.clear, Color.clear, 1f,
                    UiLabelCasing.AsAuthored, UiSelectionStyle.Frame, UiFrameStyle.Box, false);
            }
            return skins;
        }
    }
}
