using System;
using Y4NGZCompany.Contracts._Shared;

// #1523 W8-A. The card's text sizes on Core's vanilla HUD text table (VanillaHudText): the docked card is drawn at
// ContractHudSkinPolicy.SettledScale, so an authored size times that scale is the effective px at 1080p. The Vanilla
// card styles draw the title at 24 and the body, status line and section rows at 16; a theme's card keeps the body
// size Hairline was authored against. The TMP writes in ContractHUDManager stay game-only.
internal static class TextSizeChecks
{
    private static bool Near(float value, float expected) => Math.Abs(value - expected) < 0.001f;

    internal static void Run(Action<bool, string> check)
    {
        float scale = ContractHudSkinPolicy.SettledScale;
        float title = ContractHudSkinPolicy.TitleFontSize * scale;
        float body = ContractHudSkinPolicy.BodyFontSize(stackStyled: true) * scale;
        float small = ContractHudSkinPolicy.SmallFontSize * scale;
        check(Near(title, 24f) && Near(body, 16f) && Near(small, 16f),
            "W8A-CARD1: under the Vanilla card styles the docked card must draw its title at 24 px (VanillaHudText.Large) "
            + "and its objective body, status line and section rows at 16 px (VanillaHudText.Small), authored size "
            + $"x SettledScale (title {title}, body {body}, status and rows {small}).");

        float themed = ContractHudSkinPolicy.BodyFontSize(stackStyled: false);
        check(themed == 22f && ContractHudSkinPolicy.TitleFontSize == 32f,
            "W8A-CARD2: a theme's card (Themed presentation, Hairline) must keep the body at 22 units and the "
            + $"title at 32, the sizes those looks were authored against (D6) (body {themed}, title "
            + $"{ContractHudSkinPolicy.TitleFontSize}).");
    }
}
