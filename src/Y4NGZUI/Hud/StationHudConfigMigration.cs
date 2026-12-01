using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S2): carries LethalCCTV's retired <c>[HUD] Hide HUD On CCTV Focus = false</c> into the one
    /// <c>[Hide HUD] At Stations</c> (<c>HudVisibilitySettings</c>), as a raw-text rewrite of this plugin's cfg before that
    /// key binds, the same way <c>HudThemeConfigMigration</c> retires its master switch.
    ///
    /// <para><b>Rule.</b> LethalCCTV's <c>[HUD] Hide HUD On CCTV Focus</c> defaulted to true, so an explicit false (any
    /// case) is a player's choice, and becomes <c>At Stations = false</c> when this cfg has no <c>At Stations</c> yet; a
    /// saved <c>At Stations</c> is never changed. Otherwise nothing is written and the bind writes the default, true.
    /// LethalCCTV's cfg is only read, never written: LethalCCTV drops its own orphan line in its own Awake, which runs
    /// after this one because it soft-depends on this plugin's GUID. A second run does not write.</para>
    ///
    /// <para>Engine-free on purpose (BCL plus BepInEx's <see cref="ConfigFile"/> and <see cref="ManualLogSource"/>), so
    /// <c>tests/ConfigMigrationRegression</c> can link it.</para>
    /// </summary>
    internal static class StationHudConfigMigration
    {
        internal const string SectionName = "Hide HUD";
        internal const string StationsKey = "At Stations";
        internal const string CctvSectionName = "HUD";
        internal const string CctvFocusKey = "Hide HUD On CCTV Focus";

        /// <summary>
        /// LethalCCTV's cfg, beside this plugin's. BepInEx names a plugin's <c>Config</c> after its GUID, and LethalCCTV binds
        /// <c>[HUD] Hide HUD On CCTV Focus</c> to that file (LethalCCTVPlugin.PluginGuid <c>com.y4ngz.company.lethalcctv</c>,
        /// whose Config SurveillanceBootstrap.Initialize hands to CctvModuleConfig.Bind). Held by name: Y4NGZUI references
        /// no LethalCCTV type.
        /// </summary>
        internal const string CctvConfigFileName = "com.y4ngz.company.lethalcctv.cfg";

        private const string SectionHeader = "[" + SectionName + "]";
        private const string CctvSectionHeader = "[" + CctvSectionName + "]";
        private const string CarriedStationsLine = StationsKey + " = false";

        /// <summary>
        /// Migrates the file behind <paramref name="config"/>, reading LethalCCTV's cfg beside it, and reloads it only
        /// when it wrote. A missing file of this plugin's reads as empty, so a LethalCCTV choice still carries over on
        /// the first run. Returns whether it wrote. Never throws: a failure is one warning and the plugin binds whatever
        /// the file holds.
        /// </summary>
        internal static bool MigrateSafely(ConfigFile config, ManualLogSource log)
        {
            bool wrote = false;
            try
            {
                string path = config?.ConfigFilePath;
                if (string.IsNullOrEmpty(path))
                    return false;

                string uiText = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                string cctvPath = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, CctvConfigFileName);
                string cctvText = File.Exists(cctvPath) ? File.ReadAllText(cctvPath) : null;
                string migrated = Rewrite(uiText, cctvText, out string summary);
                if (migrated == null)
                    return false;

                File.WriteAllText(path, migrated);
                wrote = true;
                config.Reload();
                log?.LogInfo(summary);
            }
            catch (Exception e)
            {
                log?.LogWarning($"Could not migrate {SectionHeader} {StationsKey}: {e.Message}");
            }

            return wrote;
        }

        /// <summary>
        /// Rewrites this plugin's cfg text (<paramref name="uiText"/>; null or empty for no file) by the rules above, given
        /// LethalCCTV's cfg text (<paramref name="cctvTextOrNull"/>; null for no file). Returns null when nothing changes,
        /// so an unchanged config is neither written nor reloaded; otherwise the new text, in the input's line endings,
        /// and a one-line <paramref name="summary"/> of what moved.
        /// </summary>
        internal static string Rewrite(string uiText, string cctvTextOrNull, out string summary)
        {
            summary = null;
            if (!CctvFocusHideIsOff(cctvTextOrNull))
                return null;

            string text = uiText ?? string.Empty;
            string newline = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');

            bool hasStations = false;
            int sectionHeaderLine = -1;
            bool inSection = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (IsSectionHeader(trimmed))
                {
                    inSection = string.Equals(trimmed, SectionHeader, StringComparison.Ordinal);
                    if (inSection && sectionHeaderLine < 0)
                        sectionHeaderLine = i;
                    continue;
                }

                if (inSection && TryReadEntry(trimmed, out string key, out _)
                    && string.Equals(key, StationsKey, StringComparison.Ordinal))
                    hasStations = true;
            }

            if (hasStations)
                return null;

            // The carried value goes right under the section's first header, or in a new section at the end.
            var output = new List<string>(lines.Length + 4);
            for (int i = 0; i < lines.Length; i++)
            {
                output.Add(lines[i]);
                if (i == sectionHeaderLine)
                    output.Add(CarriedStationsLine);
            }

            if (sectionHeaderLine < 0)
                AppendSection(output);

            summary = $"Migrated {SectionHeader} {StationsKey}: carried over LethalCCTV's {CctvSectionHeader} "
                + $"{CctvFocusKey} = false as {CarriedStationsLine}.";
            return string.Join(newline, output);
        }

        // No [Hide HUD] section yet: one is appended after a blank line, and the file still ends in a newline.
        private static void AppendSection(List<string> output)
        {
            int last = output.Count - 1;
            if (last >= 0 && output[last].Length == 0)
                output.RemoveAt(last);
            if (output.Count > 0 && output[output.Count - 1].Trim().Length != 0)
                output.Add(string.Empty);

            output.Add(SectionHeader);
            output.Add(CarriedStationsLine);
            output.Add(string.Empty);
        }

        // LethalCCTV's [HUD] Hide HUD On CCTV Focus read as BepInEx reads it, the last duplicate winning: true only for an
        // explicit false, any case. Its old default was true, so that is a player's choice; anything else carries nothing.
        private static bool CctvFocusHideIsOff(string cctvText)
        {
            if (string.IsNullOrEmpty(cctvText))
                return false;

            string value = null;
            bool inSection = false;
            string[] lines = cctvText.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (IsSectionHeader(trimmed))
                {
                    inSection = string.Equals(trimmed, CctvSectionHeader, StringComparison.Ordinal);
                    continue;
                }

                if (inSection && TryReadEntry(trimmed, out string key, out string entryValue)
                    && string.Equals(key, CctvFocusKey, StringComparison.Ordinal))
                    value = entryValue;
            }

            return string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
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
