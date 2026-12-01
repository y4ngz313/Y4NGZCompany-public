using System;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string HudScaleId = "y4ngz.ui.hud-scale";

        // #1882 (R2b): [Theme] HUD Scale and the HUD scale row over it: the real registry, the real built-in row and
        // BepInEx persistence.
        private static void HudScaleSettingRows(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<float> entry = HudScaleSettings.Scale;
            var range = entry?.Description.AcceptableValues as AcceptableValueRange<float>;
            assert(entry != null && entry.Definition.Section == "Theme" && entry.Definition.Key == "HUD Scale"
                && (float)entry.DefaultValue == 1f && range != null && range.MinValue == 0.7f && range.MaxValue == 1f
                && fixture.Config.TryGetEntry("Theme", "HUD Scale", out ConfigEntry<float> found) && ReferenceEquals(found, entry),
                "R2b-SC-S1: [Theme] HUD Scale is a float defaulting to 1.0, limited to 0.7..1.0, in the plugin's own config.");
            if (entry == null)
                return;

            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            NativeSettingsRegistry registry = Builtins();
            var row = Find(registry, HudScaleId) as HudSettingsSlider;
            assert(row != null && row.Label == "HUD scale" && row.Min == 0.7f && row.Max == 1f && Near(row.Step, 0.05f)
                && row.DefaultValue == 1f && Near(registry.GetSlider(HudScaleId), 1f),
                "R2b-SC-S2: the HUD scale row is a 0.7..1.0 slider in 0.05 steps, defaulting to and showing 1.0.");
            if (row == null)
                return;

            bool vanilla = registry.IsVisible(HudScaleId);
            bool staged = registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
            assert(vanilla && staged && registry.IsVisible(HudScaleId),
                "R2b-SC-S3: the HUD scale row shows under Vanilla and under Hairline.");
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));

            bool refused = !registry.SetSlider(HudScaleId, 0.65f) & !registry.SetSlider(HudScaleId, 1.05f);
            assert(refused && Near(registry.GetSlider(HudScaleId), 1f),
                "R2b-SC-S4: the row refuses a value outside 0.7..1.0 and keeps its staged value.");
            entry.Value = 0.5f;
            bool low = entry.Value == 0.7f;
            entry.Value = 1.3f;
            assert(low && entry.Value == 1f,
                "R2b-SC-S4: the entry clamps 0.5 to 0.7 and 1.3 to 1.0.");

            assert(registry.SetSlider(HudScaleId, 0.85f) && Near(entry.Value, 1f),
                "R2b-SC-S5: a staged 0.85 changes nothing before Save.");
            registry.Save();
            assert(Near(entry.Value, 0.85f) && Persisted(fixture, "Theme", "HUD Scale") == entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                && Near(Builtins().GetSlider(HudScaleId), 0.85f),
                "R2b-SC-S5: Save writes [Theme] HUD Scale and reopening the page shows it.");

            registry.ResetToDefaultsAndSave();
            assert(entry.Value == 1f && Persisted(fixture, "Theme", "HUD Scale") == "1" && Near(registry.GetSlider(HudScaleId), 1f),
                "R2b-SC-S6: Reset to defaults returns [Theme] HUD Scale to 1.0 and saves it.");
        }

        // #1882 (R2b): Contracted's card is a child of the stock HUD box, so the HUD scale shrinks it about the box's centre.
        // Both prompt columns map its reservation through that scale: the prefab column keeps its place in the scaled
        // box, and the stock column clears the card where the card now is. 1.0 gives the numbers from before the scale.
        private static void HudScaleReservedOffsetRows(Fixture fixture, Action<bool, string> assert)
        {
            // The prefab column, 1080p 16:9: a 900 x 506.25 canvas whose box is the whole canvas, 0.46875 canvas units
            // per reference unit, the box's top 253.125 box units above its centre pivot, and a card bottom at 404.
            const float unitsPerReference = 506.25f / 1080f;
            const float topAbovePivot = 253.125f;
            const float reserved = 404f;
            foreach (float layoutInset in new[] { 0f, 28.125f })
            {
                float before = PromptPrefabReplay.ColumnTop(reserved, unitsPerReference, layoutInset);
                float atOne = PromptPrefabReplay.ColumnTop(reserved, unitsPerReference,
                    HudScaleGeometry.LayoutTopInset(layoutInset, topAbovePivot, 1f));
                assert(atOne == before,
                    $"R2b-SC-COL1: at 1.0 (box inset {layoutInset}) the prefab column top is exactly the one from before the HUD scale.");

                const float s = 0.7f;
                float measured = layoutInset + (1f - s) * topAbovePivot;
                float column = PromptPrefabReplay.ColumnTop(reserved, unitsPerReference,
                    HudScaleGeometry.LayoutTopInset(measured, topAbovePivot, s));
                float columnOnCanvas = measured + s * column;
                float cardOnCanvas = measured + s * (reserved * unitsPerReference - layoutInset);
                float uncorrected = measured + s * PromptPrefabReplay.ColumnTop(reserved, unitsPerReference, measured);
                assert(Math.Abs(column - before) < 0.001f && columnOnCanvas >= cardOnCanvas - 0.001f && uncorrected < cardOnCanvas - 1f,
                    $"R2b-SC-COL2: at 0.7 (box inset {layoutInset}) the prefab column keeps its 1.0 place in the scaled box "
                    + $"({column} vs {before}), so it starts at the shrunk card's bottom ({columnOnCanvas} vs {cardOnCanvas}); "
                    + $"read through the scaled box alone it would start inside the card ({uncorrected}).");
                assert(PromptPrefabReplay.ColumnTop(0f, unitsPerReference, HudScaleGeometry.LayoutTopInset(measured, topAbovePivot, s))
                    == PromptPrefabReplay.LinesTop,
                    $"R2b-SC-COL3: at 0.7 (box inset {layoutInset}) without a card the prefab column keeps its authored top.");
            }

            // The stock column, in 1080-reference units down from the screen's top: the box centred at 540, the column's
            // authored top at 147 and 0.5 line-parent units per reference unit at 1.0, a card bottom at 300.
            const float centre = 540f;
            const float columnTop = 147f;
            const float units = 0.5f;
            const float card = 300f;
            float edgeAtOne = HudScaleGeometry.ReservedEdge(card, centre, 1f);
            assert(edgeAtOne == card
                && PromptStockColumnPolicy.LocalShift(edgeAtOne, columnTop, units) == PromptStockColumnPolicy.LocalShift(card, columnTop, units)
                && Math.Abs(PromptStockColumnPolicy.LocalShift(HudScaleGeometry.ReservedEdge(400f, centre, 1f), columnTop, units) - 126.5f) < 0.0001f,
                "R2b-SC-COL4: at 1.0 the stock column's shift is exactly the one from before the HUD scale (400 over 147 still moves it 126.5).");

            const float scale = 0.7f;
            float shrunkTop = HudScaleGeometry.About(columnTop, centre, scale);
            float shrunkUnits = units / scale;
            float cardBottom = HudScaleGeometry.About(card, centre, scale);
            float shift = PromptStockColumnPolicy.LocalShift(HudScaleGeometry.ReservedEdge(card, centre, scale), shrunkTop, shrunkUnits);
            float placed = shrunkTop + shift / shrunkUnits;
            float unmapped = shrunkTop + PromptStockColumnPolicy.LocalShift(card, shrunkTop, shrunkUnits) / shrunkUnits;
            assert(placed >= cardBottom - 0.001f && Math.Abs(placed - cardBottom) < 0.01f && unmapped < cardBottom - 1f,
                $"R2b-SC-COL5: at 0.7 the stock column moves down to the shrunk card's bottom ({placed} vs {cardBottom}); "
                + $"the reservation left unmapped would leave it inside the card ({unmapped}).");
            assert(HudScaleGeometry.ReservedEdge(0f, centre, scale) == 0f
                && PromptStockColumnPolicy.LocalShift(HudScaleGeometry.ReservedEdge(0f, centre, scale), shrunkTop, shrunkUnits) == 0f
                && HudScaleGeometry.ReservedEdge(card, float.NaN, scale) == card,
                "R2b-SC-COL6: at 0.7 no card still means no shift, and an unmeasured box leaves the reservation as it is.");

            // The overlay's own stack and Minimal's labels sit on an unscaled host, in the same reference units: the card's
            // edge moves with the box, so they start below the shrunk card at 0.7 and exactly where they did at 1.0.
            const float edge = 404f;
            float stackAtOne = PromptPresentationPolicy.StackTop(PromptPresentationPolicy.BaseTop, HudScaleGeometry.ReservedEdge(edge, centre, 1f));
            float minimalAtOne = VanillaTooltipPolicy.MinimalTop(HudScaleGeometry.ReservedEdge(edge, centre, 1f), 0f);
            float shrunkEdge = HudScaleGeometry.About(edge, centre, scale);
            float stack = PromptPresentationPolicy.StackTop(PromptPresentationPolicy.BaseTop, HudScaleGeometry.ReservedEdge(edge, centre, scale));
            float minimal = VanillaTooltipPolicy.MinimalTop(HudScaleGeometry.ReservedEdge(edge, centre, scale), 0f);
            assert(stackAtOne == PromptPresentationPolicy.StackTop(PromptPresentationPolicy.BaseTop, edge)
                && minimalAtOne == VanillaTooltipPolicy.MinimalTop(edge, 0f)
                && stack >= shrunkEdge - 0.001f && minimal >= shrunkEdge - 0.001f
                && PromptPresentationPolicy.StackTop(PromptPresentationPolicy.BaseTop, edge) < shrunkEdge - 1f,
                $"R2b-SC-COL7: the overlay's stack and Minimal's labels start where they did at 1.0, and at 0.7 below the shrunk "
                + $"card ({stack}, {minimal} vs {shrunkEdge}), where the unmapped edge would leave them inside it.");
        }
    }
}
