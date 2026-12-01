using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523: retires the startup-latched master-switch bool (<see cref="LegacyMasterSwitchKey"/>)
    /// in favour of the hot-switchable <see cref="HudThemeKey"/> enum, both under the old
    /// <c>[06 - UI Theme]</c> section of this plugin's cfg. That section is renamed to <c>[Theme]</c> by
    /// <c>UiConfigSectionMigration</c>, which runs after this one: this migration reads the retired recoloring bool
    /// to decide whether a saved Green or Blue survives, so it must see the old header, and it changes nothing once
    /// that section is gone.
    ///
    /// <para><b>Why text-level, before the first Bind.</b> BepInEx keeps a key nobody binds as an
    /// orphan and writes it back on every save, so a retired key that is merely no longer bound
    /// would sit in the file forever, and the player's choice would never reach the new key.</para>
    ///
    /// <para><b>Mapping.</b> The retired master switch maps to <c>Vanilla</c> for any value
    /// (VanillaPlus is gone), unless an existing <c>HUD Theme</c> already wins. A <c>HUD Theme</c> value the enum no
    /// longer has is not rewritten: an unknown value already falls back to the default. <c>Color Theme</c> keeps
    /// <c>Vanilla</c> (the stock colors, any case) as is, and the old <c>Default</c> (the pre-migration
    /// stock-color "off" state) becomes <c>Vanilla</c>. The retired <c>Orange</c> preset (#1523 S1, any case)
    /// becomes <c>Vanilla</c> whatever the recoloring bool says, so a file whose only legacy content is
    /// <c>Color Theme = Orange</c> is rewritten too. Green and Blue are kept, with canonical casing, only while
    /// <c>Vanilla UI Recoloring Enabled</c> is true; with it false, unparseable or absent recoloring was off,
    /// so they become <c>Vanilla</c> too, and any other value becomes <c>Vanilla</c>.
    /// A config with no <c>Color Theme</c> key gets nothing written (the bind writes <c>Vanilla</c>). The
    /// recoloring bool is rewritten to <c>true</c>; the plugin never reads it for a tint decision. The last duplicate value
    /// wins and every duplicate is rewritten consistently; a second run does not write.</para>
    ///
    /// <para>Engine-free on purpose (BCL plus BepInEx's <see cref="ConfigFile"/> and
    /// <see cref="ManualLogSource"/>), so <c>tests/ConfigMigrationRegression</c> can link it.</para>
    /// </summary>
    internal static class HudThemeConfigMigration
    {
        internal const string SectionName = "06 - UI Theme";
        internal const string LegacyMasterSwitchKey = "Enable Global UI Overhaul";
        internal const string HudThemeKey = "HUD Theme";
        internal const string ColorThemeKey = "Color Theme";
        internal const string RecoloringKey = "Vanilla UI Recoloring Enabled";
        internal const string VanillaThemeValue = "Vanilla";

        private const string SectionHeader = "[" + SectionName + "]";

        /// <summary>
        /// Migrates the file behind <paramref name="config"/> and reloads it only when it wrote.
        /// Returns whether it wrote. Never throws: a failure is one warning and the plugin binds
        /// whatever the file holds.
        /// </summary>
        internal static bool MigrateSafely(ConfigFile config, ManualLogSource log)
        {
            bool wrote = false;
            try
            {
                string path = config?.ConfigFilePath;
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return false;

                string migrated = Rewrite(File.ReadAllText(path), out string summary);
                if (migrated == null)
                    return false;

                File.WriteAllText(path, migrated);
                wrote = true;
                config.Reload();
                log?.LogInfo(summary);
            }
            catch (Exception e)
            {
                log?.LogWarning($"Could not migrate UI theme settings in {SectionHeader}: {e.Message}");
            }

            return wrote;
        }

        /// <summary>Rewrites retired keys and canonicalizes the preset before the first Bind.
        /// Returns null when the file is already canonical, so no unchanged config is reloaded.</summary>
        internal static string Rewrite(string text, out string summary)
        {
            summary = null;
            if (string.IsNullOrEmpty(text))
                return null;

            string newline = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');

            var legacyLines = new List<int>();
            var colorLines = new List<int>();
            var recolorLines = new List<int>();
            string colorValue = null;
            string recolorValue = null;
            bool hasHudTheme = false;
            bool inSection = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (IsSectionHeader(trimmed))
                {
                    inSection = string.Equals(trimmed, SectionHeader, StringComparison.Ordinal);
                    continue;
                }

                if (!inSection || !TryReadEntry(trimmed, out string key, out string value))
                    continue;

                if (string.Equals(key, HudThemeKey, StringComparison.Ordinal))
                {
                    hasHudTheme = true;
                }
                else if (string.Equals(key, LegacyMasterSwitchKey, StringComparison.Ordinal))
                {
                    legacyLines.Add(i);
                }
                else if (string.Equals(key, ColorThemeKey, StringComparison.Ordinal))
                {
                    colorValue = value;
                    colorLines.Add(i);
                }
                else if (string.Equals(key, RecoloringKey, StringComparison.Ordinal))
                {
                    recolorValue = value;
                    recolorLines.Add(i);
                }
            }

            bool recolorEnabled = recolorLines.Count != 0
                && bool.TryParse(recolorValue, out bool enabled) && enabled;
            string color = CanonicalColor(colorValue, recolorEnabled);
            bool changed = legacyLines.Count != 0;
            foreach (int line in colorLines)
            {
                string canonical = ColorThemeKey + " = " + color;
                if (!string.Equals(lines[line].Trim(), canonical, StringComparison.Ordinal))
                {
                    lines[line] = canonical;
                    changed = true;
                }
            }
            foreach (int line in recolorLines)
            {
                const string canonical = RecoloringKey + " = true";
                if (!string.Equals(lines[line].Trim(), canonical, StringComparison.Ordinal))
                {
                    lines[line] = canonical;
                    changed = true;
                }
            }
            if (!changed)
                return null;

            // The first retired entry is replaced in place when the file has no new key.
            // Other retired entries and their generated comment blocks are removed.
            var remove = new bool[lines.Length];
            int replaceAt = -1;
            for (int n = 0; n < legacyLines.Count; n++)
            {
                int keyLine = legacyLines[n];
                int blockStart = keyLine;
                while (blockStart > 0 && lines[blockStart - 1].TrimStart().StartsWith("#", StringComparison.Ordinal))
                    blockStart--;

                for (int i = blockStart; i <= keyLine; i++)
                    remove[i] = true;

                if (n == 0 && !hasHudTheme)
                    replaceAt = blockStart;
                else if (keyLine + 1 < lines.Length - 1 && lines[keyLine + 1].Trim().Length == 0)
                    remove[keyLine + 1] = true;
            }

            var output = new List<string>(lines.Length);
            // The retired master switch maps to the stock theme for any value.
            string theme = VanillaThemeValue;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i == replaceAt)
                    output.Add(HudThemeKey + " = " + theme);
                if (!remove[i])
                    output.Add(lines[i]);
            }

            summary = $"Migrated UI theme settings in {SectionHeader}: retired keys folded into the color preset, the retired Orange color preset rewritten to {VanillaThemeValue}.";
            return string.Join(newline, output);
        }

        // #1523 V2: the persisted preset is canonicalized to Vanilla (stock colors), Green or Blue.
        // A tint name survives only while the retired recoloring bool still says true; Default (the old
        // "off" state), the retired Orange (#1523 S1) and anything unrecognised become Vanilla.
        private static string CanonicalColor(string value, bool recolorEnabled)
        {
            if (recolorEnabled)
            {
                if (string.Equals(value, "Green", StringComparison.OrdinalIgnoreCase))
                    return "Green";
                if (string.Equals(value, "Blue", StringComparison.OrdinalIgnoreCase))
                    return "Blue";
            }

            return VanillaThemeValue;
        }

        // The same header test BepInEx's own reader applies.
        private static bool IsSectionHeader(string trimmed) =>
            trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal);

        // A "Key = Value" line, split on the first '=' as BepInEx does. Comments never qualify.
        private static bool TryReadEntry(string trimmed, out string key, out string value)
        {
            key = null;
            value = null;
            if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal))
                return false;

            int separator = trimmed.IndexOf('=');
            if (separator <= 0)
                return false;

            key = trimmed.Substring(0, separator).Trim();
            value = trimmed.Substring(separator + 1).Trim();
            return true;
        }
    }
}
