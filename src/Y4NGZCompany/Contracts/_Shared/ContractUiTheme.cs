using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZCompany.Contracts._Shared
{
    internal static class ContractUiTheme
    {
        internal static UiColorTheme CurrentTheme => UiTheme.CurrentTheme;
        internal static bool BlueMode => UiTheme.BlueMode;
        internal static bool GreenMode => UiTheme.GreenMode;

        internal static Color Accent => UiTheme.Palette.Accent;

        internal static Color AccentDim => UiTheme.Palette.Dim;

        internal static Color Border => UiTheme.Palette.Border;

        internal static Color PanelBackground => UiTheme.Palette.Panel;

        internal static Color White => UiTheme.Palette.White;

        internal static Color Muted => UiTheme.Palette.Muted;

        internal static Color Warning => UiTheme.Palette.Warning;

        internal static Color Danger => UiTheme.Palette.Danger;

        internal static string AccentHex => UiTheme.Palette.AccentHex;
        internal static string DimHex => UiTheme.Palette.DimHex;
        internal static string WhiteHex => UiTheme.Palette.WhiteHex;
        internal static string WarningHex => UiTheme.Palette.WarningHex;
        internal static string DangerHex => UiTheme.Palette.DangerHex;
    }
}
