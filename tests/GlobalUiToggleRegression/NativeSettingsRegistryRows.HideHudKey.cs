using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine.InputSystem;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string HideHudKeyId = "y4ngz.ui.hide-hud-key";

        private static readonly string[] HideHudKeyOptions =
        {
            "None", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "Insert", "Delete", "Home", "End", "Page Up", "Page Down", "Pause", "Scroll Lock",
        };

        // #1882 (R2b): [Hide HUD] Hotkey, the entry Debug Tools reads by section, key and type, and the Hide HUD key row
        // over it: the real registry, the real built-in row and BepInEx persistence.
        private static void HideHudKeySettingRows(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<Key> entry = HudVisibilitySettings.HideHudHotkey;
            assert(entry != null && entry.Definition.Section == "Hide HUD" && entry.Definition.Key == "Hotkey"
                && (Key)entry.DefaultValue == Key.F10 && entry.Description.AcceptableValues == null
                && fixture.Config.TryGetEntry("Hide HUD", "Hotkey", out ConfigEntry<Key> found) && ReferenceEquals(found, entry),
                "R2b-HK-S1: [Hide HUD] Hotkey is a Key defaulting to F10 with no acceptable-value list, found in the plugin's own "
                + "config as TryGetEntry<Key>(\"Hide HUD\", \"Hotkey\").");
            if (entry == null)
                return;

            int f10 = Array.IndexOf(HideHudKeyOptions, "F10");
            int f5 = Array.IndexOf(HideHudKeyOptions, "F5");
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                fixture.Configure(theme, HudColorPreset.Default);
                entry.Value = Key.F10;
                NativeSettingsRegistry registry = Builtins();
                var row = Find(registry, HideHudKeyId) as HudSettingsDropdown;
                assert(row != null && row.Label == "Hide HUD key" && row.Options.SequenceEqual(HideHudKeyOptions)
                    && row.DefaultIndex == f10 && registry.GetDropdown(HideHudKeyId) == f10,
                    $"R2b-HK-S2: {theme} offers None, F1 to F12, Insert, Delete, Home, End, Page Up, Page Down, Pause and Scroll "
                    + "Lock, defaulting to F10 and reading the saved F10.");
                assert(registry.IsVisible(HideHudKeyId) && SectionOf(registry, HideHudKeyId) == "Hide HUD",
                    $"R2b-HK-S2: the Hide HUD key row is visible in Hide HUD under {theme}.");
                if (row == null)
                    continue;

                assert(registry.SetDropdown(HideHudKeyId, f5) && entry.Value == Key.F10 && HudVisibilitySettings.HideHudKey == Key.F10,
                    $"R2b-HK-S3: {theme} stages F5 without changing the saved key or the key the tick reads.");
                registry.Save();
                assert(entry.Value == Key.F5 && HudVisibilitySettings.HideHudKey == Key.F5
                    && Persisted(fixture, "Hide HUD", "Hotkey") == "F5",
                    $"R2b-HK-S3: {theme}'s Save writes [Hide HUD] Hotkey = F5 and the key the tick reads follows at once.");

                assert(registry.SetDropdown(HideHudKeyId, 0), $"R2b-HK-S3: {theme} stages None.");
                registry.Save();
                assert(entry.Value == Key.None && HudVisibilitySettings.HideHudKey == Key.None
                    && Persisted(fixture, "Hide HUD", "Hotkey") == "None",
                    $"R2b-HK-S3: {theme}'s None writes [Hide HUD] Hotkey = None, which turns the key off.");

                registry.ResetToDefaultsAndSave();
                assert(entry.Value == Key.F10 && HudVisibilitySettings.HideHudKey == Key.F10
                    && registry.GetDropdown(HideHudKeyId) == f10 && Persisted(fixture, "Hide HUD", "Hotkey") == "F10",
                    $"R2b-HK-S4: Reset to defaults under {theme} returns the key to F10.");
            }

            // A cfg edited by hand to a key the list does not name: the row offers it as one last choice and reads it.
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            entry.Value = Key.K;
            NativeSettingsRegistry unlisted = Builtins();
            var extra = Find(unlisted, HideHudKeyId) as HudSettingsDropdown;
            int last = HideHudKeyOptions.Length;
            assert(extra != null && extra.Options.Count == last + 1
                && extra.Options.Take(last).SequenceEqual(HideHudKeyOptions) && extra.Options[last] == "K"
                && extra.DefaultIndex == f10 && unlisted.GetDropdown(HideHudKeyId) == last,
                "R2b-HK-S5: with K in the cfg the row lists K as one extra last choice and shows it; the default stays F10.");
            if (extra == null)
                return;

            unlisted.SetDropdown(HideHudKeyId, last);
            unlisted.Save();
            assert(entry.Value == Key.K && Persisted(fixture, "Hide HUD", "Hotkey") == "K"
                && unlisted.GetDropdown(HideHudKeyId) == last && extra.Options.Count == last + 1 && extra.Options[last] == "K",
                "R2b-HK-S5: committing the extra choice writes K, and the row still lists and shows K after the save.");

            unlisted.SetDropdown(HideHudKeyId, f10);
            unlisted.Save();
            assert(entry.Value == Key.F10 && unlisted.GetDropdown(HideHudKeyId) == f10
                && extra.Options.SequenceEqual(HideHudKeyOptions),
                "R2b-HK-S5: choosing F10 writes F10, and the reread after the save drops K from the choices.");

            // A key saved after the page was built that no choice offers: the next read lists it and shows it.
            entry.Value = Key.Numpad5;
            unlisted.Open();
            bool listsNew = extra.Options.Count == last + 1 && extra.Options.Take(last).SequenceEqual(HideHudKeyOptions)
                && extra.Options[last] == "Numpad5" && unlisted.GetDropdown(HideHudKeyId) == last;
            unlisted.Save();
            assert(listsNew && entry.Value == Key.Numpad5 && HudVisibilitySettings.HideHudKey == Key.Numpad5,
                "R2b-HK-S6: reopening after the cfg changed to Numpad5 lists Numpad5 as the last choice and shows it, and a "
                + "Save that did not touch the row keeps it.");

            entry.Value = Key.K;
            unlisted.Open();
            bool renamed = extra.Options.Count == last + 1 && extra.Options[last] == "K"
                && unlisted.GetDropdown(HideHudKeyId) == last;
            entry.Value = Key.Numpad5;
            unlisted.SetDropdown(HideHudKeyId, last);
            unlisted.Save();
            assert(renamed && entry.Value == Key.K && unlisted.GetDropdown(HideHudKeyId) == last && extra.Options[last] == "K",
                "R2b-HK-S6: a second off-list key (K) replaces the first as the one extra choice, and committing the shown "
                + "choice writes K, the key the row showed, not the one saved since.");

            unlisted.ResetToDefaultsAndSave();
            assert(entry.Value == Key.F10 && unlisted.GetDropdown(HideHudKeyId) == f10 && extra.Options.SequenceEqual(HideHudKeyOptions),
                "R2b-HK-S6: Reset to defaults from an off-list key writes F10 and leaves the exact list.");

            entry.Value = Key.F5;
            unlisted.Open();
            assert(unlisted.GetDropdown(HideHudKeyId) == f5 && extra.Options.SequenceEqual(HideHudKeyOptions),
                "R2b-HK-S6: a listed key saved since shows as its own choice with no extra one.");
        }
    }
}
