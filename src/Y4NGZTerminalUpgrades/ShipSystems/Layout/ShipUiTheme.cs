using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// Ship-side view of the monitor palette plus the theme-following members.
    ///
    /// <para>The fixed monitor colours moved to <see cref="MonitorPalette"/> in Y4NGZCore in
    /// #611 task 1.3, because the quota reward ceremony paints the same screens from what will
    /// be a different assembly and was reaching in here for them. This type stays as the ship's
    /// own accessor — every existing call site is unchanged — and forwards rather than holding
    /// a second copy of each colour.</para>
    /// </summary>
    internal static class ShipUiTheme
    {
        internal static UiColorTheme CurrentTheme => UiThemeState.CurrentTheme;
        internal static bool BlueMode => UiThemeState.BlueMode;
        internal static bool GreenMode => UiThemeState.GreenMode;

        internal static Color UiAccent => MonitorPalette.UiAccent;

        internal static Color UiAccentDim => MonitorPalette.UiAccentDim;

        internal static Color UiAccentFaint => MonitorPalette.UiAccentFaint;

        internal static Color MonitorLabel => MonitorPalette.MonitorLabel;

        internal static Color MonitorScanline => MonitorPalette.MonitorScanline;

        internal static Color MonitorScanBeam => MonitorPalette.MonitorScanBeam;

        internal static Color MonitorBackground => MonitorPalette.MonitorBackground;

        internal static Color MonitorBackplate => MonitorPalette.MonitorBackplate;

        internal static Color TerminalAccent => UiAccent;

        internal static Color TerminalAccentDim => UiPalette.WithAlpha(UiAccentDim, 0.86f);

        internal static string TerminalAccentHex => "#" + ColorUtility.ToHtmlStringRGBA(TerminalAccent);
        internal static string TerminalDimHex => "#" + ColorUtility.ToHtmlStringRGBA(TerminalAccentDim);
        internal static string WhiteHex => "#FFFFFFFF";
    }
}
