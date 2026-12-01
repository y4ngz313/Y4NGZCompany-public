using System;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private static void WeightUnitFormatterRows(Fixture fixture, Action<bool, string> assert)
        {
            var weights = new[]
            {
                (Carry: -3f, Pounds: 0, PoundsText: "0 lb", KilogramsText: "0 kg"),
                (Carry: 1f, Pounds: 0, PoundsText: "0 lb", KilogramsText: "0 kg"),
                // Rounding to pounds first gives 0 kg here; converting the raw weight would give 1 kg.
                (Carry: 1.011f, Pounds: 1, PoundsText: "1 lb", KilogramsText: "0 kg"),
                (Carry: 1.2f, Pounds: 21, PoundsText: "21 lb", KilogramsText: "10 kg"),
                (Carry: 1.5f, Pounds: 52, PoundsText: "52 lb", KilogramsText: "24 kg"),
                (Carry: 2f, Pounds: 105, PoundsText: "105 lb", KilogramsText: "48 kg"),
                (Carry: 101f, Pounds: 10500, PoundsText: "10500 lb", KilogramsText: "4763 kg"),
                (Carry: 102f, Pounds: 10500, PoundsText: "10500 lb", KilogramsText: "4763 kg"),
            };
            foreach (var weight in weights)
            {
                assert(!WeightUnitReadout.TryFormat(WeightUnit.Auto, weight.Carry, out int autoPounds, out string autoText)
                    && autoPounds == 0 && autoText == null,
                    $"R2b-WU1: Auto supplies no replacement text at carry weight {weight.Carry}.");
                assert(WeightUnitReadout.TryFormat(WeightUnit.Pounds, weight.Carry, out int pounds, out string poundsText)
                    && pounds == weight.Pounds && poundsText == weight.PoundsText,
                    $"R2b-WU2: Pounds matches vanilla's rounded, clamped value at carry weight {weight.Carry}.");
                assert(WeightUnitReadout.TryFormat(WeightUnit.Kilograms, weight.Carry, out int kgPounds, out string kgText)
                    && kgPounds == weight.Pounds && kgText == weight.KilogramsText,
                    $"R2b-WU3: Kilograms converts the rounded pounds value at carry weight {weight.Carry}.");
            }

            var cache = new WeightUnitReadout.Cache();
            assert(cache.TryFormat(WeightUnit.Pounds, 2f, out int firstPounds, out string firstText)
                && firstPounds == 105 && firstText == "105 lb",
                "R2b-WU4: the cache formats the initial numeric weight.");
            assert(cache.TryFormat(WeightUnit.Pounds, 2.0001f, out int samePounds, out string sameText)
                && samePounds == firstPounds && ReferenceEquals(firstText, sameText),
                "R2b-WU4: unchanged unit and rounded pounds reuse the same string even when raw carry weight changes.");
            assert(!cache.TryFormat(WeightUnit.Auto, 3f, out _, out string autoCachedText) && autoCachedText == null,
                "R2b-WU4: Auto never leaks a previously cached forced string.");
            assert(cache.TryFormat(WeightUnit.Kilograms, 2f, out int changedUnitPounds, out string changedUnitText)
                && changedUnitPounds == 105 && changedUnitText == "48 kg",
                "R2b-WU4: changing only the unit replaces the cached text from pounds, not displayed text.");
            assert(cache.TryFormat(WeightUnit.Kilograms, 2.0001f, out _, out string sameKgText)
                && ReferenceEquals(changedUnitText, sameKgText),
                "R2b-WU4: the unchanged kilograms key also reuses the same string instance.");
            assert(cache.TryFormat(WeightUnit.Kilograms, 3f, out int changedPounds, out string changedWeightText)
                && changedPounds == 210 && changedWeightText == "95 kg",
                "R2b-WU4: changing only pounds refreshes the cached kilograms text.");

            WeightUnitReadyRefreshRows(assert);
        }

        private static void WeightUnitReadyRefreshRows(Action<bool, string> assert)
        {
            var ready = new WeightUnitReadout.ReadyRefresh();
            var hud = new object();
            var player = new object();
            assert(!ready.ShouldRefresh(WeightUnit.Kilograms, null, player)
                && !ready.ShouldRefresh(WeightUnit.Kilograms, hud, null),
                "R2b-WU8: a saved forced unit waits for both the HUD and its local player.");
            assert(ready.ShouldRefresh(WeightUnit.Kilograms, hud, player)
                && !ready.ShouldRefresh(WeightUnit.Kilograms, hud, player),
                "R2b-WU8: the first ready HUD refreshes once without needing a weight event.");

            var nextHud = new object();
            assert(ready.ShouldRefresh(WeightUnit.Kilograms, nextHud, player)
                && !ready.ShouldRefresh(WeightUnit.Kilograms, nextHud, player),
                "R2b-WU8: a replacement HUD gets one refresh even with the same local player.");
            var nextPlayer = new object();
            assert(ready.ShouldRefresh(WeightUnit.Pounds, nextHud, nextPlayer)
                && !ready.ShouldRefresh(WeightUnit.Pounds, nextHud, nextPlayer),
                "R2b-WU8: a replacement local player gets one refresh even with the same HUD.");
            assert(!ready.ShouldRefresh(WeightUnit.Pounds, nextHud, null)
                && ready.ShouldRefresh(WeightUnit.Pounds, nextHud, nextPlayer)
                && !ready.ShouldRefresh(WeightUnit.Pounds, nextHud, nextPlayer),
                "R2b-WU8: losing then regaining readiness rearms exactly one refresh.");
            assert(!ready.ShouldRefresh(WeightUnit.Auto, nextHud, nextPlayer)
                && !ready.ShouldRefresh(WeightUnit.Auto, hud, player)
                && ready.ShouldRefresh(WeightUnit.Kilograms, hud, player)
                && !ready.ShouldRefresh(WeightUnit.Kilograms, hud, player),
                "R2b-WU8: Auto never refreshes; forcing a unit afterwards can initialize the current HUD once.");
        }

        private static void WeightUnitSettingRows(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<WeightUnit> entry = PlayerHudSettings.WeightUnitEntry;
            assert(typeof(WeightUnit).IsPublic && (int)WeightUnit.Auto == 0 && (int)WeightUnit.Pounds == 1
                && (int)WeightUnit.Kilograms == 2 && entry.Definition.Section == "Elements"
                && entry.Definition.Key == "Weight Unit" && (WeightUnit)entry.DefaultValue == WeightUnit.Auto,
                "R2b-WU5: the public three-value unit setting binds [Elements] Weight Unit with Auto as its default.");

            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                fixture.Configure(theme, HudColorPreset.Default);
                entry.Value = WeightUnit.Auto;
                NativeSettingsRegistry registry = Builtins();
                var row = Find(registry, WeightUnitId) as HudSettingsDropdown;
                assert(row != null && row.Label == "Weight unit"
                    && row.Options.SequenceEqual(new[] { "Auto", "Pounds", "Kilograms" })
                    && row.DefaultIndex == (int)(WeightUnit)entry.DefaultValue,
                    $"R2b-WU5: {theme} offers the unit dropdown and derives its default from the entry.");
                assert(registry.IsVisible(WeightUnitId) && SectionOf(registry, WeightUnitId) == "Elements",
                    $"R2b-WU6: Weight unit is visible in Elements under {theme}.");

                foreach (WeightUnit unit in new[] { WeightUnit.Pounds, WeightUnit.Kilograms, WeightUnit.Auto })
                {
                    WeightUnit before = entry.Value;
                    assert(registry.SetDropdown(WeightUnitId, (int)unit) && entry.Value == before,
                        $"R2b-WU6: {theme} stages {unit} without changing the saved entry before Confirm.");
                    registry.Save();
                    assert(entry.Value == unit && registry.GetDropdown(WeightUnitId) == (int)unit,
                        $"R2b-WU6: {theme} commits {unit} to the weight entry.");
                    var fresh = new ConfigFile(fixture.Config.ConfigFilePath, false);
                    ConfigEntry<WeightUnit> reloaded = fresh.Bind("Elements", "Weight Unit", WeightUnit.Auto, "");
                    assert(reloaded.Value == unit,
                        $"R2b-WU6: {theme}'s saved {unit} round-trips through BepInEx.");
                }

                entry.Value = WeightUnit.Kilograms;
                registry.Open();
                assert(registry.GetDropdown(WeightUnitId) == (int)WeightUnit.Kilograms,
                    $"R2b-WU6: reopening {theme}'s page reads an external weight-entry change.");
            }
        }
    }
}
