using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// One colour family's UI inks: the accent (the primary role) and its dim, faint, panel, backplate and
    /// border variants, then the neutral, semantic and role slots. Every slot is a stored value.
    ///
    /// <para><b>Authored tables (#1523 D1, #1882).</b> <see cref="Vanilla"/>, <see cref="Green"/>,
    /// <see cref="Blue"/>, <see cref="Signal"/> and <see cref="Mint"/> are hand-authored, one hex per slot,
    /// and <see cref="For"/> returns them. No authored slot is computed from another slot or from a hue. The
    /// Orange preset was retired in #1523 S1. The <see cref="Vanilla"/> table is sourced from the stock HUD's
    /// own inks (D3). The values and their sources are the table in
    /// <c>docs/ui-presentation/11-color-themes-and-performance.md</c>; change both together.</para>
    ///
    /// <para><b>Roles (#1882).</b> <see cref="Accent"/> is the primary role, <see cref="Secondary"/> the
    /// second role and <see cref="Ink"/> the text tone. <see cref="Warning"/> and <see cref="Danger"/> keep
    /// their meanings in every table, and Danger is the same red in all five.</para>
    ///
    /// <para><b>Hue palettes.</b> <see cref="ForHue"/> builds every slot from one hue, for a surface
    /// whose colour is not a preset: the ship terminal follows its own screen colour with it.</para>
    /// </summary>
    public readonly struct UiPalette
    {
        // #1523 (D1): RGBA hex, slot for slot the doc table.

        /// <summary>The stock HUD's inks (D3); Colour preset Vanilla (<see cref="HudColorPreset.Default"/>).</summary>
        public static readonly UiPalette Vanilla = Authored(
            accent: 0xFF7600FF, dim: 0xF36400E0, faint: 0x8A40003D,
            panel: 0x2A0A00E0, backplate: 0x2A0A00D1, border: 0xFF760099,
            white: 0xFFFFFFFF, muted: 0x959595D9, warning: 0xFFD000FF, danger: 0xDB211AFF,
            secondary: 0xFF7600FF, ink: 0xFFFFFFFF);

        /// <summary>The Green preset's table (reworked in #1882).</summary>
        public static readonly UiPalette Green = Authored(
            accent: 0x38E86AFF, dim: 0x27A24AE0, faint: 0x1E7D393D,
            panel: 0x06170BE0, backplate: 0x06170BD1, border: 0x38E86A99,
            white: 0xFFFFFFFF, muted: 0x8A9F90D9, warning: 0xFFC21AFF, danger: 0xDB211AFF,
            secondary: 0xB6FFD8FF, ink: 0xAFF6C3FF);

        /// <summary>The Blue preset's table (reworked in #1882).</summary>
        public static readonly UiPalette Blue = Authored(
            accent: 0x3AA8FFFF, dim: 0x2976B2E0, faint: 0x1F5B8A3D,
            panel: 0x061119E0, backplate: 0x061119D1, border: 0x3AA8FF99,
            white: 0xFFFFFFFF, muted: 0x8A97A2D9, warning: 0xFFC21AFF, danger: 0xDB211AFF,
            secondary: 0xB5EEFFFF, ink: 0xB0DCFFFF);

        /// <summary>The Signal preset's table (#1882).</summary>
        public static readonly UiPalette Signal = Authored(
            accent: 0xECEDE6FF, dim: 0xA5A6A1E0, faint: 0x7F807C3D,
            panel: 0x181817E0, backplate: 0x181817D1, border: 0xECEDE699,
            white: 0xFFFFFFFF, muted: 0x9FA09FD9, warning: 0xFFD21AFF, danger: 0xDB211AFF,
            secondary: 0xFF7A1AFF, ink: 0xF7F8F5FF);

        /// <summary>The Mint preset's table (#1882).</summary>
        public static readonly UiPalette Mint = Authored(
            accent: 0x4DF0C0FF, dim: 0x36A886E0, faint: 0x2A82683D,
            panel: 0x081813E0, backplate: 0x081813D1, border: 0x4DF0C099,
            white: 0xFFFFFFFF, muted: 0x8CA09AD9, warning: 0xFFC21AFF, danger: 0xDB211AFF,
            secondary: 0xC79BFFFF, ink: 0xB8F9E6FF);

        public readonly Color Accent;
        public readonly Color Dim;
        public readonly Color Faint;
        public readonly Color Panel;

        /// <summary>
        /// The palette's hue. A <see cref="ForHue"/> palette derives every slot from it; on an
        /// authored table it is only the accent's hue (<see cref="Color.RGBToHSV"/>), for readers
        /// that rotate from the accent, and no authored slot is derived from it.
        /// </summary>
        public readonly float Hue;

        private readonly Color _backplate;
        private readonly Color _border;
        private readonly Color _white;
        private readonly Color _muted;
        private readonly Color _warning;
        private readonly Color _danger;
        private readonly Color _secondary;
        private readonly Color _ink;

        private UiPalette(Color accent, Color dim, Color faint, Color panel, Color backplate, Color border,
            Color white, Color muted, Color warning, Color danger, Color secondary, Color ink, float hue)
        {
            Accent = accent;
            Dim = dim;
            Faint = faint;
            Panel = panel;
            _backplate = backplate;
            _border = border;
            _white = white;
            _muted = muted;
            _warning = warning;
            _danger = danger;
            _secondary = secondary;
            _ink = ink;
            Hue = hue;
        }

        public Color Backplate => _backplate;
        public Color Border => _border;
        public Color White => _white;

        /// <summary>
        /// Disabled / unavailable. Locked entries and unreachable options are not
        /// errors, so they read as a receded palette color rather than as danger.
        /// It recedes by losing saturation, not by going dark, so it stays legible
        /// as body text on the dark panel.
        /// </summary>
        public Color Muted => _muted;

        /// <summary>
        /// Actionable caution: can't afford, running low, contract failed. Never the accent and
        /// never <see cref="Danger"/>, so it always reads as an alert.
        /// </summary>
        public Color Warning => _warning;

        /// <summary>
        /// Destructive or fatal. Red across every theme on purpose — this is the one
        /// meaning a recolor must not take away.
        /// </summary>
        public Color Danger => _danger;

        /// <summary>
        /// The second role ink (#1882), beside the primary <see cref="Accent"/>, for the HUD's secondary
        /// elements. The Vanilla table's is its accent.
        /// </summary>
        public Color Secondary => _secondary;

        /// <summary>
        /// The text tone (#1882): the ink for the HUD's neutral text, a near-white leaning toward the
        /// preset. The Vanilla table's is pure white.
        /// </summary>
        public Color Ink => _ink;

        public string AccentHex => "#" + ColorUtility.ToHtmlStringRGBA(Accent);
        public string DimHex => "#" + ColorUtility.ToHtmlStringRGBA(Dim);
        public string FaintHex => "#" + ColorUtility.ToHtmlStringRGBA(Faint);
        public string PanelHex => "#" + ColorUtility.ToHtmlStringRGBA(Panel);
        public string WhiteHex => "#" + ColorUtility.ToHtmlStringRGBA(White);
        public string WarningHex => "#" + ColorUtility.ToHtmlStringRGBA(Warning);
        public string DangerHex => "#" + ColorUtility.ToHtmlStringRGBA(Danger);
        public string SecondaryHex => "#" + ColorUtility.ToHtmlStringRGBA(Secondary);
        public string InkHex => "#" + ColorUtility.ToHtmlStringRGBA(Ink);

        /// <summary>
        /// The authored table for <paramref name="theme"/>; <see cref="Vanilla"/> for Vanilla and any other
        /// value, including the retired 0 (Orange).
        /// </summary>
        public static UiPalette For(UiColorTheme theme)
        {
            switch (theme)
            {
                case UiColorTheme.Green:
                    return Green;
                case UiColorTheme.Blue:
                    return Blue;
                case UiColorTheme.Signal:
                    return Signal;
                case UiColorTheme.Mint:
                    return Mint;
                default:
                    return Vanilla;
            }
        }

        /// <summary>
        /// Builds every slot from <paramref name="hue"/>, for a colour no preset names, such as the
        /// terminal's own screen colour. Not an authored table: this is the pre-#1523 formula, kept
        /// exactly so the terminal draws as before. <see cref="Secondary"/> is its accent and
        /// <see cref="Ink"/> white (#1882), so a reader of either role draws what it drew before.
        /// </summary>
        public static UiPalette ForHue(float hue)
        {
            hue = Mathf.Repeat(hue, 1f);
            const float saturation = 0.94f;
            Color accent = FromHsv(hue, saturation, 1f, 1f);
            Color dim = FromHsv(hue, Mathf.Max(0.38f, saturation - 0.22f), 0.86f, 0.88f);
            Color faint = FromHsv(hue, Mathf.Max(0.42f, saturation - 0.14f), 0.54f, 0.24f);
            Color panel = FromHsv(hue, Mathf.Max(0.56f, saturation - 0.10f), 0.10f, 0.88f);
            // Muted recedes by losing saturation; Warning is pulled toward the warm end of the wheel.
            Color muted = FromHsv(hue, 0.28f, 0.62f, 0.85f);
            Color warning = FromHsv(Mathf.Repeat(hue * 0.30f, 1f), 0.94f, 1f, 1f);
            // ForHue-only legacy red: the pre-#1523 float, not the tables' authored #DB211AFF (the same hex, a
            // different float), so the terminal's palette stays float-identical to what it always drew.
            Color danger = new Color(0.86f, 0.13f, 0.10f, 1f);
            return new UiPalette(accent, dim, faint, panel, WithAlpha(panel, 0.82f), WithAlpha(accent, 0.6f),
                Color.white, muted, warning, danger, accent, Color.white, hue);
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static UiPalette Authored(uint accent, uint dim, uint faint, uint panel, uint backplate, uint border,
            uint white, uint muted, uint warning, uint danger, uint secondary, uint ink)
        {
            Color accentInk = Rgba(accent);
            Color.RGBToHSV(accentInk, out float hue, out _, out _);
            return new UiPalette(accentInk, Rgba(dim), Rgba(faint), Rgba(panel), Rgba(backplate), Rgba(border),
                Rgba(white), Rgba(muted), Rgba(warning), Rgba(danger), Rgba(secondary), Rgba(ink), hue);
        }

        // 0xRRGGBBAA to a colour, so the source carries the doc table's hex verbatim.
        private static Color Rgba(uint rgba) => new Color(
            ((rgba >> 24) & 0xFF) / 255f,
            ((rgba >> 16) & 0xFF) / 255f,
            ((rgba >> 8) & 0xFF) / 255f,
            (rgba & 0xFF) / 255f);

        private static Color FromHsv(float hue, float saturation, float value, float alpha)
        {
            Color color = Color.HSVToRGB(hue, saturation, value);
            color.a = alpha;
            return color;
        }
    }
}
