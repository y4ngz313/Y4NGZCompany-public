using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class ShipUiTheme
    {
        private static readonly Color VanillaGreen = new Color(0.0f, 1.0f, 0.05f, 1f);
        private static readonly Color VanillaGreenDim = new Color(0.0f, 0.92f, 0.04f, 0.94f);
        private static readonly Color VanillaGreenFaint = new Color(0.0f, 0.44f, 0.05f, 0.34f);
        private static readonly Color VanillaCyan = new Color(0.0f, 0.84f, 0.90f, 1f);
        private static readonly Color VanillaScanline = new Color(0.0f, 0.0f, 0.0f, 0.16f);
        private static readonly Color VanillaScanBeam = new Color(0.0f, 1.0f, 0.18f, 0.075f);
        private static readonly Color VanillaMonitorBackground = new Color(0.015f, 0.13f, 0.055f, 1f);
        private static readonly Color VanillaMonitorBackplate = new Color(0.01f, 0.18f, 0.055f, 0.92f);

        internal static UiColorTheme CurrentTheme => UiTheme.CurrentTheme;
        internal static bool BlueMode => UiTheme.BlueMode;
        internal static bool GreenMode => UiTheme.GreenMode;

        internal static Color UiAccent => VanillaGreen;

        internal static Color UiAccentDim => VanillaGreenDim;

        internal static Color UiAccentFaint => VanillaGreenFaint;

        internal static Color MonitorLabel => VanillaCyan;

        internal static Color MonitorScanline => VanillaScanline;

        internal static Color MonitorScanBeam => VanillaScanBeam;

        internal static Color MonitorBackground => VanillaMonitorBackground;

        internal static Color MonitorBackplate => VanillaMonitorBackplate;

        internal static Color TerminalAccent => UiAccent;

        internal static Color TerminalAccentDim => UiPalette.WithAlpha(UiAccentDim, 0.86f);

        internal static string TerminalAccentHex => "#" + ColorUtility.ToHtmlStringRGBA(TerminalAccent);
        internal static string TerminalDimHex => "#" + ColorUtility.ToHtmlStringRGBA(TerminalAccentDim);
        internal static string WhiteHex => "#FFFFFFFF";
    }
}
