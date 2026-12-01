namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The authored palette table a <see cref="HudColorPreset"/> draws (<see cref="UiPalette.For"/>).</summary>
    public enum UiColorTheme
    {
        // 0 was Orange (retired #1523 S1; it reads as Vanilla). Never reuse.

        Green = 1,
        Blue = 2,

        /// <summary>The stock HUD's inks (#1523 D3): colour preset Vanilla. Appended so the other values keep their numbers.</summary>
        Vanilla = 3,

        /// <summary>The Signal table (#1882). Appended so the other values keep their numbers.</summary>
        Signal = 4,

        /// <summary>The Mint table (#1882). Appended so the other values keep their numbers.</summary>
        Mint = 5
    }
}
