using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class TerminalPalette
    {
        internal static string Accent => Hex(UiThemeState.Accent);
        internal static string Grey => Hex(UiThemeState.Muted);
        internal static string Warning => Hex(UiThemeState.Warning);
        internal static string White => Hex(UiThemeState.White);
        internal static string Dim => Hex(UiThemeState.Dim);
        internal static string Danger => Hex(UiThemeState.Danger);
        // The palette's Faint is a near-transparent *fill* colour (alpha 0.24). Lifting
        // its alpha was still not enough on the Blue theme, where the chrome washed out
        // against the CRT backdrop. Terminal chrome is therefore fully opaque and derived
        // from the theme's Dim, pulled part-way toward a neutral shadow so it recedes
        // behind body text by luminance instead of by transparency.
        private static readonly Color ChromeShadow = new Color(0.16f, 0.16f, 0.18f, 1f);
        private const float ChromeShadowMix = 0.42f;
        internal static string Chrome => Hex(OpaqueChrome());

        // Background tint for the highlighted route row. Accent-derived and kept at a low
        // alpha so the row reads as lit rather than as a solid block; <mark> is the only
        // place in the terminal where a translucent colour is correct.
        internal static string SelectionMark => Hex(UiPalette.WithAlpha(UiThemeState.Accent, 0.19f));

        /// <summary>
        /// Risk tier colour, always a rotation of the active accent hue so the ladder
        /// reads the same in every theme. S and A stay on the warm side of the wheel.
        /// </summary>
        internal static string RiskTier(string risk)
        {
            UiPalette palette = UiThemeState.Palette;
            switch (NormalizeRiskTier(risk))
            {
                case 'S':
                    return Hex(FromHue(Mathf.Repeat(palette.Hue * 0.30f - 0.045f, 1f)));
                case 'A':
                    return Hex(palette.Warning);
                case 'B':
                    return Hex(palette.Accent);
                case 'C':
                    return Hex(palette.Dim);
                default:
                    return Hex(palette.Muted);
            }
        }

        internal static string AccentText(string text) => Colorize(text, Accent);
        internal static string DimText(string text) => Colorize(text, Dim);
        internal static string WhiteText(string text) => Colorize(text, White);
        internal static string GreyText(string text) => Colorize(text, Grey);
        internal static string ChromeText(string text) => Colorize(text, Chrome);
        internal static string WarningText(string text) => Colorize(text, Warning);
        internal static string DangerText(string text) => Colorize(text, Danger);

        internal static string Colorize(string text, string color)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            if (string.IsNullOrWhiteSpace(color))
                return text;

            return $"<color={color}>{text}</color>";
        }

        private static char NormalizeRiskTier(string risk)
        {
            // Only a bare tier token is a tier: "Safe" and "Unknown" must not be read
            // as S-tier just because of their first letter.
            string trimmed = (risk ?? string.Empty).Trim();
            return trimmed.Length > 0 && trimmed.Length <= 2 ? char.ToUpperInvariant(trimmed[0]) : '?';
        }

        private static Color OpaqueChrome()
        {
            Color chrome = Color.Lerp(UiThemeState.Dim, ChromeShadow, ChromeShadowMix);
            chrome.a = 1f;
            return chrome;
        }

        private static Color FromHue(float hue)
        {
            Color color = Color.HSVToRGB(hue, 0.94f, 1f);
            color.a = 1f;
            return color;
        }

        private static string Hex(Color color) => "#" + ColorUtility.ToHtmlStringRGBA(color);
    }
}
