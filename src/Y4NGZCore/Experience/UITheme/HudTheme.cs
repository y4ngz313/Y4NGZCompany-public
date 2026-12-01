namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The local player's HUD presentation, independent of the colour preset. Every theme except
    /// <see cref="Vanilla"/> is drawn by a <see cref="HudThemePackage"/> registered with
    /// <see cref="HudThemePackages"/>; a theme with no available package resolves to Vanilla.
    /// </summary>
    public enum HudTheme
    {
        /// <summary>Stock HUD drawn with the colour preset; always available and needs no package.</summary>
        Vanilla = 0,

        // 1 was VanillaPlus (retired #1523 v3; a persisted value migrates to Vanilla). Never reuse.

        /// <summary>Fine-line HUD presentation with its own palette.</summary>
        Hairline = 2,

        // 3 was Vintage (retired #1523; a persisted value migrates to Vanilla). Never reuse.

        /// <summary>
        /// The visor theme. Y4NGZUI's package draws the clock with the compass, the hotbar, control tips, chat, the
        /// health and stamina lines with the utility slot, the pickup and warning lines, the landing's moon card and the
        /// contract card on the helmet's glass while it can, and leaves every other surface, and those while it cannot,
        /// to the stock HUD in the game's colours: the colour preset recolours only under <see cref="Vanilla"/>.
        /// <see cref="UiThemeState.CurrentHudTheme"/> reads Vanilla for it.
        /// </summary>
        Immersive = 4
    }

    /// <summary>The one definition of a valid <see cref="HudTheme"/> that every Core normalization shares.</summary>
    internal static class HudThemes
    {
        /// <summary>The number of slots a table indexed by theme value needs; slots 1 and 3 stay unused.</summary>
        internal const int SlotCount = (int)HudTheme.Immersive + 1;

        /// <summary>True for Vanilla, Hairline and Immersive; false for the retired 1 and 3 and every other value.</summary>
        internal static bool IsDefined(HudTheme theme) =>
            theme == HudTheme.Vanilla || theme == HudTheme.Hairline || theme == HudTheme.Immersive;

        /// <summary>Returns <paramref name="theme"/> when it is defined, otherwise Vanilla.</summary>
        internal static HudTheme Normalize(HudTheme theme) => IsDefined(theme) ? theme : HudTheme.Vanilla;

        /// <summary>
        /// The theme consumers follow while <paramref name="active"/> draws: Vanilla for Immersive, which leaves every
        /// surface it does not draw to Vanilla, otherwise <paramref name="active"/>.
        /// </summary>
        internal static HudTheme Followed(HudTheme active) => active == HudTheme.Immersive ? HudTheme.Vanilla : active;
    }
}
