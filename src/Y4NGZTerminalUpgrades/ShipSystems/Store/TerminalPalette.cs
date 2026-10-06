using Y4NGZCompany.Experience.UITheme;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Store
{
    internal static class TerminalPalette
    {
        internal static string Accent => UiThemeState.AccentHex;
        internal static string Dim => UiThemeState.DimHex;
        internal static string White => UiThemeState.WhiteHex;

        internal static string AccentText(string text) => Colorize(text, Accent);
        internal static string DimText(string text) => Colorize(text, Dim);
        internal static string WhiteText(string text) => Colorize(text, White);

        internal static string Colorize(string text, string color)
        {
            return text;
        }
    }
}
