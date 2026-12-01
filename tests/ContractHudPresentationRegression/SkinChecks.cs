using System;
using Y4NGZCompany.Contracts._Shared;

// The contract card's look policy, linked into this headless fixture. The card
// always draws the Vanilla look; the Unity adapters (ContractUiTheme, ContractHudFrame) stay
// game-only.
internal static class SkinChecks
{
    // The prompt-stack clearance under the card.
    private const float Clearance = 18f;

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .0001f;

    private static bool StockRoles(in ContractHudCardLook look)
        => look.TextRole == ContractHudColorRole.HudAccent && look.DimRole == ContractHudColorRole.AccentDim
            && look.EmphasisRole == ContractHudColorRole.HudAccent && look.FrameRole == ContractHudColorRole.HudFrame
            && look.BeltFrameRole == ContractHudColorRole.HudFrame;

    internal static void Run(Action<bool, string> check)
    {
        ContractHudCardLook vanilla = ContractHudSkinPolicy.CardLook;

        check(StockRoles(vanilla),
            "SK1: Vanilla reads today's sources: HudAccent text and emphasis, AccentDim dim, HudFrame frame and belt edges");

        check(ContractHudSkinPolicy.RepaintPath(cardBuilt: false) == ContractHudSkinRepaint.None,
            "SK6: RepaintPath picks no repaint while no card is built");
        check(ContractHudSkinPolicy.RepaintPath(cardBuilt: true) == ContractHudSkinRepaint.Live,
            "SK6: RepaintPath picks the live repaint for a built card");

        check(ContractHudSkinPolicy.ReservedPromptTop(false, true, 1f, true, .75f, 200f, 0f, 24f, Clearance) == 0f
            && ContractHudSkinPolicy.ReservedPromptTop(true, false, 1f, true, .75f, 200f, 0f, 24f, Clearance) == 0f
            && ContractHudSkinPolicy.ReservedPromptTop(true, true, .001f, true, .75f, 200f, 0f, 24f, Clearance) == 0f,
            "SK7: a hidden card, a card under a hidden HUD or one at alpha .001 reserves nothing");
        check(Near(ContractHudSkinPolicy.ReservedPromptTop(true, true, .002f, true, .75f, 200f, 0f, 24f, Clearance), 24f + 200f * .75f + Clearance),
            "SK7: a settled card reserves settled top + height x scale + clearance");
        check(Near(ContractHudSkinPolicy.ReservedPromptTop(true, true, 1f, false, 1.35f, 190f, 160f, 24f, Clearance),
                24f + 160f * .75f + Clearance),
            "SK7: an arriving card reserves its docked height at the docked scale, not the intro size");
    }
}
