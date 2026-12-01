using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.Fonts;

// #1523 W8-A. The face a card text draws: the Vanilla card styles take Core's vanilla HUD text face (the distance-field
// 3270 with its own plain material, VanillaHudFace.Choose) through ContractHudTextFace, and so does the alert belt label
// while no theme holds the belt; a theme's card and a belt a theme holds keep the distance-field face with the clock's
// underlay that ContractHUDManager clones, so Hairline looks as before (D6). The stub text's font setter keeps
// the material, so a write that skips the face's material shows here.
internal static class TextFaceChecks
{
    // The two shader settings the recipe must leave off: TMP's UNDERLAY_ON keyword and _OutlineWidth.
    private sealed class ShaderMaterial : Material
    {
        internal bool Underlay;
        internal float OutlineWidth;
    }

    private static bool Plain(Material material) =>
        material is ShaderMaterial shader && !shader.Underlay && shader.OutlineWidth == 0f;

    internal static void Run(Action<bool, string> check)
    {
        var sdf = new TMP_FontAsset { material = new ShaderMaterial() };
        var weight = new TextMeshProUGUI { font = new TMP_FontAsset { material = new ShaderMaterial() } };
        weight.fontSharedMaterial = new ShaderMaterial();
        VanillaHudFace stock = VanillaHudFace.Choose(sdf, weight);

        // A card text as a theme's card leaves it: the distance-field font and a clone carrying the clock's underlay.
        var underlayClone = new ShaderMaterial { Underlay = true, OutlineWidth = 0f };
        TextMeshProUGUI stack = ThemeFaced(sdf, underlayClone);
        bool applied = ContractHudTextFace.TryApplyStock(stack, stackStyled: true, in stock);
        check(applied && ReferenceEquals(stack.font, sdf) && ReferenceEquals(stack.fontSharedMaterial, sdf.material)
                && Plain(stack.fontSharedMaterial),
            "W8A-CARD3: under the Vanilla card styles a card text must take Core's face, the distance-field 3270 and that "
            + "font's own material, no underlay and outline 0, replacing the theme face's underlay clone "
            + $"(applied {applied}, plain material {Plain(stack.fontSharedMaterial)}).");

        TextMeshProUGUI themed = ThemeFaced(sdf, underlayClone);
        bool themedApplied = ContractHudTextFace.TryApplyStock(themed, stackStyled: false, in stock);
        TextMeshProUGUI early = ThemeFaced(sdf, underlayClone);
        bool earlyApplied = ContractHudTextFace.TryApplyStock(early, stackStyled: true, default(VanillaHudFace));
        check(!themedApplied && ReferenceEquals(themed.fontSharedMaterial, underlayClone)
                && !earlyApplied && ReferenceEquals(early.fontSharedMaterial, underlayClone),
            "W8A-CARD4: a theme's card (Themed presentation) must keep the distance-field face with the clock's underlay, "
            + "as Hairline drew it before (D6), and a Vanilla-styled card with no face yet (no distance-field "
            + $"font, no weight counter) must keep its own until one exists (themed applied {themedApplied}, "
            + $"faceless applied {earlyApplied}).");

        // The alert belt label beside the card: the stock belt takes Core's face under a Vanilla card style; a belt a
        // theme holds keeps its underlay clone whatever the card draws, and so does the belt beside a theme's card.
        TextMeshProUGUI stockBelt = ThemeFaced(sdf, underlayClone);
        bool stockBeltApplied = ContractHudTextFace.TryApplyBeltStock(stockBelt, cardStackStyled: true, beltThemed: false, in stock);
        TextMeshProUGUI heldBelt = ThemeFaced(sdf, underlayClone);
        bool heldBeltApplied = ContractHudTextFace.TryApplyBeltStock(heldBelt, cardStackStyled: true, beltThemed: true, in stock);
        TextMeshProUGUI themedCardBelt = ThemeFaced(sdf, underlayClone);
        bool themedCardBeltApplied = ContractHudTextFace.TryApplyBeltStock(themedCardBelt, cardStackStyled: false,
            beltThemed: false, in stock);
        check(stockBeltApplied && ReferenceEquals(stockBelt.font, sdf) && ReferenceEquals(stockBelt.fontSharedMaterial, sdf.material)
                && Plain(stockBelt.fontSharedMaterial)
                && !heldBeltApplied && ReferenceEquals(heldBelt.fontSharedMaterial, underlayClone)
                && !themedCardBeltApplied && ReferenceEquals(themedCardBelt.fontSharedMaterial, underlayClone),
            "W8A-CARD5: under a Vanilla card style the stock alert belt label must take Core's face, the distance-field 3270 "
            + "and that font's own material, no underlay and outline 0, while a belt a theme holds (Hairline) and "
            + "the belt beside a theme's card keep the distance-field face with the clock's underlay (D6) (stock belt "
            + $"applied {stockBeltApplied}, plain {Plain(stockBelt.fontSharedMaterial)}, themed belt applied {heldBeltApplied}, "
            + $"themed card's belt applied {themedCardBeltApplied}).");
    }

    private static TextMeshProUGUI ThemeFaced(TMP_FontAsset font, Material clone)
    {
        var text = new TextMeshProUGUI { font = font };
        text.fontSharedMaterial = clone;
        return text;
    }
}
