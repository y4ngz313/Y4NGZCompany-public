namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    // Stands in for the Unity-bound palette while preserving its text markup.
    internal static class TerminalPalette
    {
        internal static string WhiteText(string text) => Colorize(text, "#WHITE");
        internal static string ChromeText(string text) => Colorize(text, "#CHROME");

        internal static string Colorize(string text, string color)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            if (string.IsNullOrWhiteSpace(color))
                return text;

            return $"<color={color}>{text}</color>";
        }
    }
}
