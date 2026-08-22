using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    public readonly struct UiPalette
    {
        public readonly Color Accent;
        public readonly Color Dim;
        public readonly Color Faint;
        public readonly Color Panel;

        /// <summary>Hue the whole palette is built from, so semantic colors can harmonize with it.</summary>
        public readonly float Hue;

        private UiPalette(Color accent, Color dim, Color faint, Color panel, float hue)
        {
            Accent = accent;
            Dim = dim;
            Faint = faint;
            Panel = panel;
            Hue = hue;
        }

        public Color Backplate => WithAlpha(Panel, 0.82f);
        public Color Border => WithAlpha(Accent, 0.6f);
        public Color White => Color.white;

        /// <summary>
        /// Disabled / unavailable. Locked entries and unreachable options are not
        /// errors, so they read as a receded palette color rather than as danger.
        /// It recedes by losing saturation, not by going dark, so it stays legible
        /// as body text on the dark panel.
        /// </summary>
        public Color Muted => FromHsv(Hue, 0.28f, 0.62f, 0.85f);

        /// <summary>
        /// Actionable caution: can't afford, running low, contract failed. Pulled
        /// toward the warm end of the wheel from the accent so it always reads as
        /// an alert, and never as leftover default-theme orange.
        /// </summary>
        public Color Warning => FromHsv(Mathf.Repeat(Hue * 0.30f, 1f), 0.94f, 1f, 1f);

        /// <summary>
        /// Destructive or fatal. Red across every theme on purpose — this is the one
        /// meaning a recolor must not take away.
        /// </summary>
        public Color Danger => new Color(0.86f, 0.13f, 0.10f, 1f);

        public string AccentHex => "#" + ColorUtility.ToHtmlStringRGBA(Accent);
        public string DimHex => "#" + ColorUtility.ToHtmlStringRGBA(Dim);
        public string FaintHex => "#" + ColorUtility.ToHtmlStringRGBA(Faint);
        public string PanelHex => "#" + ColorUtility.ToHtmlStringRGBA(Panel);
        public string WhiteHex => "#FFFFFFFF";
        public string WarningHex => "#" + ColorUtility.ToHtmlStringRGBA(Warning);
        public string DangerHex => "#" + ColorUtility.ToHtmlStringRGBA(Danger);

        public static UiPalette For(UiColorTheme theme)
        {
            switch (theme)
            {
                case UiColorTheme.Blue:
                    return BuildFromHue(0.55f, 0.82f, 0.11f, 0.94f);
                case UiColorTheme.Green:
                    return BuildFromHue(0.36f, 0.86f, 0.10f, 0.94f);
                default:
                    return BuildFromHue(0.065f, 0.88f, 0.10f, 0.94f);
            }
        }

        private static UiPalette BuildFromHue(float hue, float dimValue, float panelValue, float saturation)
        {
            Color accent = FromHsv(hue, saturation, 1f, 1f);
            Color dim = FromHsv(hue, Mathf.Max(0.38f, saturation - 0.22f), dimValue, 0.88f);
            Color faint = FromHsv(hue, Mathf.Max(0.42f, saturation - 0.14f), 0.54f, 0.24f);
            Color panel = FromHsv(hue, Mathf.Max(0.56f, saturation - 0.10f), panelValue, 0.88f);
            return new UiPalette(accent, dim, faint, panel, hue);
        }

        private static Color FromHsv(float hue, float saturation, float value, float alpha)
        {
            Color color = Color.HSVToRGB(hue, saturation, value);
            color.a = alpha;
            return color;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
