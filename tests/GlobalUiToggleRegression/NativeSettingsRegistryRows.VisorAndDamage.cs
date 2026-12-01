using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The page's Visor and damage section: its seven rows and their order, the eight effect keys that left the page and
    /// keep their cfg entries, the file values those keys read and survive a reset with, how the rows grey on their
    /// masters and on Visor Fog, and the registry's generic editable rule.
    /// </summary>
    internal static partial class NativeSettingsRegistryRows
    {
        private const string VisorAndDamageSection = "Visor and damage";
        private const string FogStrengthId = "y4ngz.ui.visor-fog-strength";

        // Literal ids, so renaming one in source turns the section row red.
        private static readonly string[] VisorAndDamageIds =
        {
            "y4ngz.ui.show-visor", "y4ngz.ui.helmet-immersion", "y4ngz.ui.glass-depth", FogStrengthId,
            "y4ngz.ui.danger-feedback", "y4ngz.ui.low-health-threshold", "y4ngz.ui.insanity-hud-dropout",
        };

        private static readonly string[] RemovedVisorAndDamageIds =
        {
            "y4ngz.ui.show-visor-cracks", "y4ngz.ui.visor-rain", "y4ngz.ui.visor-fog", "y4ngz.ui.visor-blood",
            "y4ngz.ui.visor-blood-splash", "y4ngz.ui.hit-direction", "y4ngz.ui.low-health-vignette", "y4ngz.ui.heartbeat",
        };

        // The eight keys with no page row: cfg section, key, type and default as a player's cfg file spells them, as literals.
        private static readonly (string Section, string Key, Type Type, bool Default)[] VisorAndDamageKeys =
        {
            ("Visor FX", "Visor Cracks", typeof(bool), true),
            ("Visor FX", "Visor Rain", typeof(bool), true),
            ("Visor FX", "Visor Fog", typeof(bool), false),
            ("Visor FX", "Visor Blood", typeof(bool), true),
            ("Visor FX", "Visor Blood Splash", typeof(bool), true),
            ("Damage Feedback", "Hit Direction", typeof(bool), true),
            ("Damage Feedback", "Low Health Vignette", typeof(bool), true),
            ("Damage Feedback", "Heartbeat", typeof(bool), false),
        };

        // Index-aligned with VisorAndDamageKeys: the entries the plugin binds, then what the effect code reads.
        private static ConfigEntry<bool>[] VisorAndDamageEntries() => new[]
        {
            VisorSettings.ShowVisorCracks, VisorRainSettings.VisorRain, VisorFogSettings.VisorFog,
            VisorBloodSettings.VisorBlood, VisorBloodSplashSettings.VisorBloodSplash,
            DangerHudSettings.DirectionalDamageEntry, DangerHudSettings.LowHealthEntry, DangerHudSettings.HeartbeatEntry,
        };

        private static Func<bool>[] VisorAndDamageEffects() => new Func<bool>[]
        {
            () => !VisorSettings.HidesCracks, () => VisorRainSettings.Enabled, () => VisorFogSettings.Enabled,
            () => VisorBloodSettings.Enabled, () => VisorBloodSplashSettings.Enabled,
            () => DangerHudSettings.DirectionalDamageEnabled, () => DangerHudSettings.LowHealthEnabled,
            () => DangerHudSettings.HeartbeatEnabled,
        };

        // A real player's cfg file (the [Damage Feedback] and [Visor FX] sections as written, Visor Fog on).
        private const string LawsonCfg = @"[Damage Feedback]

## Master switch for the damage feedback. Off: no low-health vignette, hit flash, hit-direction arc or heartbeat, whatever their own settings say.
# Setting type: Boolean
# Default value: false
Enabled = true

## Show a short screen-space arc pointing toward the most likely damage source. Needs Enabled.
# Setting type: Boolean
# Default value: true
Hit Direction = true

## Show a pulsing red vignette while the local player's health is below the threshold. Needs Enabled.
# Setting type: Boolean
# Default value: true
Low Health Vignette = true

## Play the synthesized heartbeat while your health is far below the threshold, whether or not the low-health vignette is on. Needs Enabled.
# Setting type: Boolean
# Default value: false
Heartbeat = false

## Health value below which the low-health vignette and the heartbeat begin.
# Setting type: Int32
# Default value: 35
# Acceptable value range: From 1 to 99
Low Health Threshold = 35
[Visor FX]

## Show the helmet visor around your view. Off hides its renderers and the visor cracks, whatever Visor Cracks says.
# Setting type: Boolean
# Default value: true
Show Visor = true

## Show the cracks on the visor while hurt, when Show Visor is on. Off hides them without changing when the game shows them.
# Setting type: Boolean
# Default value: true
Visor Cracks = true

## Rain lands and runs on the visor outdoors in rain or storms: it draws its own moving droplets on the glass instead of asking for the stock helmet condensation. Hidden with Show Visor.
# Setting type: Boolean
# Default value: true
Visor Rain = true

## Steam from a burst valve nearby and fog outdoors on foggy moons fog the visor; lights glow through and it clears from the centre; long exposure frosts the edges; standing still indoors fogs the lower glass with your breath. Hidden with Show Visor.
# Setting type: Boolean
# Default value: false
Visor Fog = true

## Scales the visor fog, steam, breath and frost. 1 is the tuned look, 0 turns them off, 2 doubles them. Needs Steam and fog.
# Setting type: Single
# Default value: 1
# Acceptable value range: From 0 to 2
Fog Strength = 1

## Blood splashes on the visor when you are cut, bitten, struck or shot, and fades over a few seconds. Hidden with Show Visor.
# Setting type: Boolean
# Default value: true
Visor Blood = true

## Blood from gore near you splashes the visor: a creature or player hit or killed near you when it sprays your way, and any body gibbed within 5 m whichever way you face. Needs BloodVFX installed and works only while Visor Blood is on.
# Setting type: Boolean
# Default value: true
Visor Blood Splash = true

";

        // Each of the eight keys' value in LawsonCfg, index-aligned with VisorAndDamageKeys.
        private static readonly bool[] LawsonValues = { true, true, true, true, true, true, true, false };

        // VD-SECTION: the page's grouping puts the seven rows in one section, in the Contract order.
        private static void VisorAndDamageIsOneSectionOfSevenRows(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry registry = Builtins();

            var sections = new string[registry.Count];
            var ids = new string[registry.Count];
            for (int index = 0; index < registry.Count; index++)
            {
                sections[index] = registry.SectionAt(index);
                ids[index] = registry.ControlAt(index).Id;
            }
            List<string> grouped = null;
            foreach (List<int> group in NativeSettingsLayout.GroupBySection(sections, ids))
            {
                if (string.Equals(sections[group[0]], VisorAndDamageSection, StringComparison.OrdinalIgnoreCase))
                    grouped = group.Select(index => ids[index]).ToList();
            }
            assert(grouped != null && grouped.SequenceEqual(VisorAndDamageIds),
                $"VD-SECTION: the page's '{VisorAndDamageSection}' section must hold exactly Show visor, Helmet immersion, Glass depth, "
                + $"Fog strength, Show danger effects, Low-health threshold and Insanity HUD dropout in that order (got: {(grouped == null ? "no such section" : string.Join(", ", grouped))}).");
            assert(VisorAndDamageIds.All(registry.IsVisible),
                "VD-SECTION: with every availability probe open (no ImmersiveVisor, Vanilla) all seven rows show.");

            string[] oldSections = { "Visor FX", "Damage Feedback" };
            string[] inOldSections = sections.Where(section => oldSections.Contains(section, StringComparer.OrdinalIgnoreCase))
                .Distinct().ToArray();
            assert(inOldSections.Length == 0
                    && oldSections.All(section => NativeSettingsPageOrder.SectionRank(section) == -1)
                    && NativeSettingsPageOrder.SectionRank(VisorAndDamageSection) >= 0,
                "VD-SECTION: no registered row may sit in a section named Visor FX or Damage Feedback, and the page order must list "
                + $"'{VisorAndDamageSection}' but neither old name (rows in old sections: {string.Join(", ", inOldSections)}).");

            assert(registry.ParentId("y4ngz.ui.helmet-immersion") == "y4ngz.ui.show-visor"
                    && registry.ParentId("y4ngz.ui.glass-depth") == "y4ngz.ui.helmet-immersion"
                    && registry.ParentId(FogStrengthId) == "y4ngz.ui.show-visor"
                    && registry.ParentId("y4ngz.ui.low-health-threshold") == "y4ngz.ui.danger-feedback"
                    && registry.ParentId("y4ngz.ui.show-visor") == null && registry.ParentId("y4ngz.ui.danger-feedback") == null
                    && registry.ParentId("y4ngz.ui.insanity-hud-dropout") == null,
                "VD-SECTION: Helmet immersion and Fog strength must hang under Show visor, Glass depth under Helmet immersion, "
                + "the threshold under Show danger effects, and the two masters and Insanity HUD dropout stay top level.");

            string[] stillThere = RemovedVisorAndDamageIds.Where(id => Find(registry, id) != null).ToArray();
            assert(stillThere.Length == 0,
                "VD-SECTION: the eight effect rows left the page; still registered: " + string.Join(", ", stillThere) + ".");
        }

        // VD-KEYS: the eight keys keep their cfg section, key, type and default, and carry no acceptable-value limit.
        private static void VisorAndDamageKeysAreUnchanged(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<bool>[] entries = VisorAndDamageEntries();
            var problems = new List<string>();
            for (int index = 0; index < VisorAndDamageKeys.Length; index++)
            {
                (string section, string key, Type type, bool expectedDefault) = VisorAndDamageKeys[index];
                ConfigEntry<bool> entry = entries[index];
                if (entry == null)
                {
                    problems.Add($"[{section}] {key} is not bound");
                    continue;
                }
                if (entry.Definition.Section != section || entry.Definition.Key != key)
                    problems.Add($"[{section}] {key} is bound as [{entry.Definition.Section}] {entry.Definition.Key}");
                if (entry.SettingType != type)
                    problems.Add($"[{section}] {key} has type {entry.SettingType.Name}, not {type.Name}");
                if (!Equals(entry.DefaultValue, expectedDefault))
                    problems.Add($"[{section}] {key} defaults to {entry.DefaultValue}, not {expectedDefault}");
                if (entry.Description.AcceptableValues != null)
                    problems.Add($"[{section}] {key} gained an acceptable-value limit");
            }
            assert(problems.Count == 0,
                "VD-KEYS: the eight visor and damage keys that left the page must keep section, key, type, default and no value limit ("
                + string.Join("; ", problems) + ").");
        }

        // VD-FILE: a player's file values reach the eight entries and the effect accessors, and a reset leaves them alone.
        private static void VisorAndDamageFileValuesStandThroughAReset(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            using var availability = new SettingsAvailabilityScope(true);
            ConfigEntry<bool>[] entries = VisorAndDamageEntries();
            Func<bool>[] effects = VisorAndDamageEffects();
            string path = fixture.Config.ConfigFilePath;
            string originalText = File.ReadAllText(path);
            bool saveOnSet = fixture.Config.SaveOnConfigSet;
            fixture.Config.SaveOnConfigSet = false;
            try
            {
                // (a) The cfg blocks as written: each entry starts on the opposite value and reads the file's.
                for (int index = 0; index < entries.Length; index++)
                    entries[index].Value = !LawsonValues[index];
                File.WriteAllText(path, LawsonCfg);
                fixture.Config.Reload();
                string[] wrong = Mismatches(entries, effects, LawsonValues);
                assert(wrong.Length == 0 && VisorFogSettings.VisorFog.Value,
                    "VD-FILE: after the plugin's binds, a player's cfg blocks must reach all eight entries, Visor Fog = true included (differs: "
                    + string.Join(", ", wrong) + ").");

                // (b) Each key set opposite to its default.
                bool[] opposite = VisorAndDamageKeys.Select(key => !key.Default).ToArray();
                for (int index = 0; index < entries.Length; index++)
                    entries[index].Value = VisorAndDamageKeys[index].Default;
                File.WriteAllText(path, WithValues(LawsonCfg, opposite));
                fixture.Config.Reload();
                wrong = Mismatches(entries, effects, opposite);
                assert(wrong.Length == 0,
                    "VD-FILE: with every key set opposite to its default in the file, each entry and its effect accessor must read the file value (differs: "
                    + string.Join(", ", wrong) + ").");

                // (c) Reset to defaults resets registered rows only.
                NativeSettingsRegistry registry = Builtins();
                registry.ResetToDefaultsAndSave();
                wrong = Mismatches(entries, effects, opposite);
                fixture.Config.Save();
                string[] unwritten = VisorAndDamageKeys.Where((key, index) =>
                    Persisted(fixture, key.Section, key.Key) != (opposite[index] ? "true" : "false")).Select(key => key.Key).ToArray();
                assert(wrong.Length == 0 && unwritten.Length == 0,
                    "VD-FILE: Reset to defaults must leave the eight file-only keys at their file values (changed: "
                    + string.Join(", ", wrong) + "; file lost: " + string.Join(", ", unwritten) + ").");
            }
            finally
            {
                File.WriteAllText(path, originalText);
                fixture.Config.SaveOnConfigSet = saveOnSet;
            }
        }

        // The keys whose entry or effect accessor does not read the expected value.
        private static string[] Mismatches(ConfigEntry<bool>[] entries, Func<bool>[] effects, bool[] expected)
        {
            var wrong = new List<string>();
            for (int index = 0; index < entries.Length; index++)
            {
                if (entries[index].Value != expected[index])
                    wrong.Add(VisorAndDamageKeys[index].Key + " entry");
                if (effects[index]() != expected[index])
                    wrong.Add(VisorAndDamageKeys[index].Key + " accessor");
            }
            return wrong.ToArray();
        }

        // The cfg text with each of the eight keys set to its value.
        private static string WithValues(string cfg, bool[] values)
        {
            for (int index = 0; index < VisorAndDamageKeys.Length; index++)
            {
                string key = VisorAndDamageKeys[index].Key;
                cfg = Regex.Replace(cfg, "(?m)^" + Regex.Escape(key) + " = [^\r\n]*", key + " = " + (values[index] ? "true" : "false"));
            }
            return cfg;
        }

        // VD-GREY: the rows under Show visor grey on the master and, for Fog strength, on Visor Fog in the file.
        private static void VisorAndDamageRowsGreyOnMastersAndVisorFog(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry registry = Builtins();
            ConfigEntry<bool> fog = VisorFogSettings.VisorFog;
            string[] rows = { HelmetSettings.ImmersionRowId, HelmetSettings.GlassDepthRowId, FogStrengthId };

            assert(registry.SetToggle(SettingsPage.ShowVisorId, false) && rows.All(id => registry.IsVisible(id) && !registry.IsActive(id)),
                "VD-GREY: with Show visor staged off, Helmet immersion, Glass depth and Fog strength must show and be inactive.");
            registry.Discard();

            fog.Value = true;
            assert(rows.All(registry.IsActive),
                "VD-GREY: with Show visor on and Visor Fog true, Helmet immersion, Glass depth and Fog strength must be active (flipped on the open registry).");

            fog.Value = false;
            assert(registry.IsActive(HelmetSettings.ImmersionRowId) && registry.IsActive(HelmetSettings.GlassDepthRowId)
                    && registry.IsVisible(FogStrengthId) && !registry.IsActive(FogStrengthId),
                "VD-GREY: with Show visor on and Visor Fog false, Fog strength must be inactive while Helmet immersion and Glass depth stay active.");

            fog.Value = true;
            assert(registry.IsActive(FogStrengthId),
                "VD-GREY: flipping Visor Fog back to true on the open registry must make Fog strength active again without registering it again.");
            assert(registry.SetToggle(SettingsPage.ShowVisorId, false) && !registry.IsActive(FogStrengthId)
                    && !registry.IsActive(HelmetSettings.ImmersionRowId) && !registry.IsActive(HelmetSettings.GlassDepthRowId),
                "VD-GREY: with Show visor staged off and Visor Fog true, Fog strength must stay inactive, as must Helmet immersion and Glass depth.");
            registry.Discard();

            assert(registry.SetSlider(FogStrengthId, 1.5f) && Near(registry.GetSlider(FogStrengthId), 1.5f),
                "VD-GREY: with Visor Fog true, Fog strength must take a slider edit.");
            fog.Value = false;
            assert(!registry.IsActive(FogStrengthId) && !registry.SetSlider(FogStrengthId, 0.5f)
                    && Near(registry.GetSlider(FogStrengthId), 1.5f),
                "VD-GREY: with Visor Fog false, Fog strength must refuse a slider edit and keep its staged 1.5.");
            registry.Discard();

            string threshold = "y4ngz.ui.low-health-threshold";
            assert(registry.IsVisible(threshold) && !registry.IsActive(threshold),
                "VD-GREY: with Show danger effects off, the Low-health threshold must show and be inactive.");
            assert(registry.SetToggle(SettingsPage.DangerId, true) && registry.IsActive(threshold)
                    && registry.SetToggle(SettingsPage.DangerId, false) && !registry.IsActive(threshold),
                "VD-GREY: staging Show danger effects on must make the Low-health threshold active, and off must grey it again.");

            string hint = Find(registry, FogStrengthId).Description;
            assert(hint.Contains("[Visor FX] Visor Fog") && hint.Contains("config file"),
                "VD-GREY: the Fog strength hint must name '[Visor FX] Visor Fog' and the config file (got: " + hint + ").");
        }

        // VD-EDITABLE: the registry's generic editable rule, on synthetic toggles.
        private static void RegistryEditableRuleAsksAfterTheMasters(Fixture fixture, Action<bool, string> assert)
        {
            bool allowed = false;
            int asked = 0;
            var registry = new NativeSettingsRegistry();
            registry.Open();
            registry.Register("Fixture", new HudSettingsToggle("fixture.master", "Master", "", true, () => true, _ => { }));
            registry.Register("Fixture", new HudSettingsToggle("fixture.gated", "Gated", "", true, () => true, _ => { }),
                "fixture.master", null, editable: () => { asked++; return allowed; });
            registry.Register("Fixture", new HudSettingsToggle("fixture.plain", "Plain", "", true, () => true, _ => { }),
                "fixture.master", null);

            assert(registry.IsVisible("fixture.gated") && !registry.IsActive("fixture.gated") && !registry.SetToggle("fixture.gated", false)
                    && registry.GetToggle("fixture.gated"),
                "VD-EDITABLE: a row whose editable rule says false, under a master that is on, must show, be inactive and refuse an edit.");

            allowed = true;
            assert(registry.IsActive("fixture.gated") && registry.SetToggle("fixture.gated", false) && !registry.GetToggle("fixture.gated"),
                "VD-EDITABLE: the same row must take an edit as soon as its editable rule says true, without registering again.");

            int before = asked;
            registry.IsActive("fixture.gated");
            registry.IsActive("fixture.gated");
            assert(asked == before + 2,
                $"VD-EDITABLE: the editable rule must be asked on every IsActive call, never cached (asked {asked - before} times in 2 calls).");

            assert(registry.SetToggle("fixture.master", false) && !registry.IsActive("fixture.gated"),
                "VD-EDITABLE: with the master off the row must be inactive though its editable rule says true.");
            allowed = false;
            assert(!registry.IsActive("fixture.gated"),
                "VD-EDITABLE: with the master off the row must be inactive whatever its editable rule says.");

            assert(!registry.IsActive("fixture.plain") && registry.SetToggle("fixture.master", true) && registry.IsActive("fixture.plain")
                    && registry.SetToggle("fixture.plain", false),
                "VD-EDITABLE: a row with no editable rule must follow its master alone: inactive with it off, active and editable with it on.");
        }
    }
}
