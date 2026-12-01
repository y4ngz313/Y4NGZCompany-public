using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (W8-A): Y4NGZUI's Minimal control tips on Core's one vanilla HUD text recipe. The rows run the real writes
    /// (Core's <see cref="VanillaHudFace"/> choice and Minimal's <see cref="VanillaTooltipLabelStyle"/>) on stub texts
    /// whose font setter swaps in the font's own material as TMP does, so a font written after the face's material, or a
    /// mirrored stock font, ends on that font's material. Finding the distance-field font and the drawn look need the game.
    /// </summary>
    internal static class VanillaHudTextRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            TipsLabelTakesThePlainDistanceFieldFace(assert);
            TipsLabelFallsBackToTheWeightCounter(assert);
        }

        // W8A-TIPS1-3: a Minimal label takes the distance-field 3270 and its own plain material once; the per-frame
        // mirror carries only the stock ink.
        private static void TipsLabelTakesThePlainDistanceFieldFace(Action<bool, string> assert)
        {
            var sdf = new TMP_FontAsset { material = new Material() };
            VanillaHudFace face = VanillaHudFace.Choose(sdf, WeightCounter());
            var label = new TextMeshProUGUI { fontStyle = FontStyles.Bold, fontSize = 11f };
            VanillaTooltipLabelStyle.Style(label, in face);
            MirrorStockLine(label);

            assert(ReferenceEquals(label.font, sdf) && ReferenceEquals(label.fontSharedMaterial, sdf.material)
                    && Plain(label.fontSharedMaterial),
                "W8A-TIPS1: with the distance-field 3270 loaded, a Minimal control-tip label must end with that font and "
                + "that font's own material, no underlay and outline 0, after the per-frame mirror ran against a stock line "
                + "in the clock font; a material clone carrying the clock's underlay, or mirroring the stock font (TMP then "
                + "swaps in the clock font's material), breaks the plain vanilla look.");
            assert(label.fontSize == 24f && label.fontStyle == FontStyles.Normal,
                "W8A-TIPS2: a Minimal control-tip label must draw at Core's Large size, 24 px, in the regular weight "
                + $"(size {label.fontSize}, style {label.fontStyle}).");
            assert(label.color == Color.white,
                "W8A-TIPS3: a Minimal control-tip label must keep mirroring its stock line's ink, stock white (D1).");
        }

        // W8A-TIPS4: no distance-field 3270 loaded: the label draws exactly what the stock weight counter draws.
        private static void TipsLabelFallsBackToTheWeightCounter(Action<bool, string> assert)
        {
            TextMeshProUGUI weight = WeightCounter();
            VanillaHudFace face = VanillaHudFace.Choose(null, weight);
            var label = new TextMeshProUGUI();
            VanillaTooltipLabelStyle.Style(label, in face);
            MirrorStockLine(label);

            assert(ReferenceEquals(label.font, weight.font) && ReferenceEquals(label.fontSharedMaterial, weight.fontSharedMaterial),
                "W8A-TIPS4: without the distance-field 3270, a Minimal control-tip label must take the weight counter's font "
                + "and the material the weight counter draws with, not that font's own material or no face at all.");
        }

        // The stock weight counter: its font, and a shared material other than that font's own.
        private static TextMeshProUGUI WeightCounter()
        {
            var weight = new TextMeshProUGUI { font = new TMP_FontAsset { material = new Material() } };
            weight.fontSharedMaterial = new Material();
            return weight;
        }

        // Three frames of the mirror against a stock line in the clock font, whose material carries the underlay and outline.
        private static void MirrorStockLine(TextMeshProUGUI label)
        {
            var clockMaterial = new Material();
            clockMaterial.EnableKeyword("UNDERLAY_ON");
            clockMaterial.SetFloat("_OutlineWidth", 0.661f);
            var source = new TextMeshProUGUI { font = new TMP_FontAsset { material = clockMaterial }, color = Color.white };
            for (int frame = 0; frame < 3; frame++)
                VanillaTooltipLabelStyle.Mirror(label, source);
        }

        private static bool Plain(Material material) =>
            material != null && !material.IsKeywordEnabled("UNDERLAY_ON") && material.GetFloat("_OutlineWidth") == 0f;
    }
}
