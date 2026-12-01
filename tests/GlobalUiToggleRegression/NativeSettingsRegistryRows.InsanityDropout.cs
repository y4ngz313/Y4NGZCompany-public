using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string DropoutId = "y4ngz.ui.insanity-hud-dropout";

        // Insanity HUD Dropout: a [Theme] key defaulting on, read live, with a toggle that ends the Visor and damage section
        // under every theme, top level, directly under Low-health threshold, and sits in no other section. The dropout acts
        // in every theme, so neither the staged theme nor anything that keeps Immersive's frame off hides the row. One key
        // backs the row under every theme. The toggle writes the key through the page's stage and Save, and Reset to
        // defaults puts it back on.
        private static void InsanityHudDropoutRow(Fixture fixture, Action<bool, string> assert)
        {
            bool bound = fixture.Config.TryGetEntry("Theme", "Insanity HUD Dropout", out ConfigEntry<bool> entry)
                && ReferenceEquals(HudDropoutSettings.Enabled, entry);
            bool live = false;
            if (bound)
            {
                entry.Value = false;
                live = !HudDropoutSettings.On;
                entry.Value = true;
                live &= HudDropoutSettings.On;
            }
            assert(bound && (bool)entry.DefaultValue && live,
                "IMM-D1: [Theme] Insanity HUD Dropout defaults to true and the dropout reads it live.");
            if (!bound)
                return;

            const string section = NativeSettingsPageOrder.VisorAndDamage;
            HudTheme[] themes = { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive };
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using (new SettingsAvailabilityScope(false))
            {
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    var row = Find(registry, DropoutId) as HudSettingsToggle;
                    int thresholdRank = NativeSettingsPageOrder.RowRank(section, ThresholdId);
                    assert(row != null && SectionOf(registry, DropoutId) == section
                            && row.Label == "Insanity HUD dropout" && row.DefaultValue && row.Description.Length < 140
                            && registry.ParentId(DropoutId) == null && thresholdRank >= 0
                            && NativeSettingsPageOrder.RowRank(section, DropoutId) == thresholdRank + 1
                            && NativeSettingsPageOrder.RowRank(NativeSettingsPageOrder.Theme, DropoutId) == -1,
                        "IMM-D2: Visor and damage has an Insanity HUD dropout toggle (id y4ngz.ui.insanity-hud-dropout, default on, top "
                        + "level, a help line under 140 characters, listed right after Low-health threshold in the page order), and the "
                        + "Theme section does not list it.");
                    foreach (HudTheme theme in themes)
                    {
                        registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(theme));
                        bool placed = EndsVisorAndDamageUnderTheThreshold(registry, out string visorAndDamage, out string theming);
                        assert(placed,
                            $"IMM-D2 ({theme}): staged {theme}, the Insanity HUD dropout row shows, takes edits and ends the Visor and "
                            + $"damage section directly under Low-health threshold, and the Theme section does not show it (Visor and "
                            + $"damage: {visorAndDamage}; Theme: {theming}).");
                    }
                }
                finally { registry.Shutdown(); }
            }

            foreach (var c in FramePrerequisiteCases())
            {
                MastersAtDefaults();
                c.Apply();
                using var availability = new SettingsAvailabilityScope(false, c.Loaded) { VisorStackCannotRun = c.StackDown };
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                    bool placed = EndsVisorAndDamageUnderTheThreshold(registry, out string visorAndDamage, out string theming);
                    bool edits = registry.SetToggle(DropoutId, false) && !registry.GetToggle(DropoutId);
                    assert(placed && edits,
                        $"IMM-D2 (Immersive, {c.Name}): under a staged Immersive the Insanity HUD dropout row shows, takes an edit and "
                        + $"ends the Visor and damage section directly under Low-health threshold (Visor and damage: {visorAndDamage}; "
                        + $"Theme: {theming}).");
                }
                finally { registry.Shutdown(); }
            }

            MastersAtDefaults();
            using (new SettingsAvailabilityScope(false))
            {
                foreach (HudTheme saver in themes)
                {
                    fixture.Configure(saver, HudColorPreset.Default);
                    entry.Value = true;
                    NativeSettingsRegistry registry = Builtins();
                    bool saved;
                    try
                    {
                        saved = registry.IsVisible(DropoutId) && registry.SetToggle(DropoutId, false) && entry.Value;
                        registry.Save();
                        saved &= !entry.Value && !HudDropoutSettings.On;
                    }
                    finally { registry.Shutdown(); }

                    var misread = new List<string>();
                    foreach (HudTheme reader in themes)
                    {
                        NativeSettingsRegistry reopened = Builtins();
                        try
                        {
                            reopened.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(reader));
                            var row = (HudSettingsToggle)Find(reopened, DropoutId);
                            bool reads = reopened.IsVisible(DropoutId) && !reopened.GetToggle(DropoutId) && !row.Read();
                            entry.Value = true;
                            reads &= row.Read();
                            entry.Value = false;
                            if (!reads)
                                misread.Add(reader.ToString());
                        }
                        finally { reopened.Shutdown(); }
                    }
                    assert(saved && misread.Count == 0,
                        $"IMM-D3 ({saver}): with {saver} saved, the Insanity HUD dropout row shows and an edit to off saves [Theme] Insanity HUD "
                        + "Dropout = false; reopened with Vanilla, Hairline or Immersive staged the row shows off, and the key written "
                        + $"straight reaches the row under each (saved {saved}; misread under: {string.Join(", ", misread)}).");
                }
            }
            entry.Value = true;
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);

            MastersAtDefaults();
            using (new SettingsAvailabilityScope(false))
            {
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    var row = (HudSettingsToggle)Find(registry, DropoutId);
                    row.Commit(false);
                    bool direct = !entry.Value && !HudDropoutSettings.On && !row.Read();
                    row.Commit(true);
                    direct &= entry.Value && HudDropoutSettings.On && row.Read();

                    string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
                    bool staged = registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive))
                        && registry.SetToggle(DropoutId, false)
                        && entry.Value && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore;
                    registry.Save();
                    bool saved = !entry.Value && !HudDropoutSettings.On
                        && Persisted(fixture, "Theme", HudDropoutSettings.Key) == "false" && !Builtins().GetToggle(DropoutId);
                    assert(direct && staged && saved,
                        "IMM-D4: the Insanity HUD dropout row's commit writes [Theme] Insanity HUD Dropout and the dropout reads it at once; "
                        + "on the page an edit stages without writing, Save writes false to the file and reopening reads it back "
                        + $"(got commit {direct}, staged {staged}, saved {saved}).");

                    registry.ResetToDefaultsAndSave();
                    assert(entry.Value && HudDropoutSettings.On && Persisted(fixture, "Theme", HudDropoutSettings.Key) == "true"
                            && registry.GetToggle(DropoutId),
                        "IMM-D5: Reset to defaults puts [Theme] Insanity HUD Dropout back on, in the file and on the page.");
                }
                finally { registry.Shutdown(); }
            }
        }

        // Whether the dropout row shows, takes edits and is the last of the Visor and damage section's shown rows, directly
        // under Low-health threshold, and is absent from the Theme section, as the page arranges them under the registry's
        // staged theme.
        private static bool EndsVisorAndDamageUnderTheThreshold(NativeSettingsRegistry registry, out string visorAndDamage,
            out string theme)
        {
            var page = SettingsPage.Arrange(registry);
            List<string> ids = page.Where(column => column.Rows.Any(row => row.Id == SettingsPage.ShowVisorId))
                .SelectMany(column => column.Rows).Select(row => row.Id).ToList();
            List<string> themeIds = page.Where(column => column.Rows.Any(row => row.Id == NativeSettingsRegistry.ThemeId))
                .SelectMany(column => column.Rows).Select(row => row.Id).ToList();
            visorAndDamage = string.Join(", ", ids);
            theme = string.Join(", ", themeIds);
            int at = ids.IndexOf(DropoutId);
            return registry.IsVisible(DropoutId) && registry.IsActive(DropoutId)
                && at > 0 && at == ids.Count - 1 && ids[at - 1] == ThresholdId && !themeIds.Contains(DropoutId);
        }
    }
}
