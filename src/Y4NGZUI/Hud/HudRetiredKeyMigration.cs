using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace Y4NGZUI
{
    /// <summary>
    /// Drops keys this plugin no longer reads from its cfg as a raw-text rewrite before anything binds:
    /// <c>[Hide HUD] During Landing And Takeoff</c>, which <c>[Hide HUD] During Landing, Takeoff And Report</c> replaces at
    /// its default (the old value is not carried over), and <c>[Idle Fade] Clock</c>.
    ///
    /// <para><b>Why text-level.</b> The same reason as <see cref="HudThemeConfigMigration"/>: BepInEx keeps a key nobody
    /// binds as an orphan and writes it back on every save.</para>
    ///
    /// <para><b>Rule.</b> Every line of a retired key in its own section, duplicates included, goes with its contiguous
    /// <c>#</c> comment block and the one blank line after it; a file that ended in a newline still does. Every other line
    /// stays byte-identical. A second run finds nothing and writes nothing.</para>
    ///
    /// <para><b>Order.</b> Runs after <see cref="UiConfigSectionMigration"/>, before every bind.</para>
    ///
    /// <para>Engine-free on purpose (BCL plus BepInEx's <see cref="ConfigFile"/> and <see cref="ManualLogSource"/>), so
    /// <c>tests/ConfigMigrationRegression</c> can link it.</para>
    /// </summary>
    internal static class HudRetiredKeyMigration
    {
        private static readonly (string Section, string Key)[] Retired =
        {
            ("Hide HUD", "During Landing And Takeoff"),
            ("Idle Fade", "Clock"),
        };

        /// <summary>
        /// Migrates the file behind <paramref name="config"/> and reloads it only when it wrote. Returns whether it wrote.
        /// A missing file is left missing. Never throws: a failure is one warning and the plugin binds whatever the file holds.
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
                log?.LogWarning($"Could not drop the retired UI settings: {e.Message}");
            }

            return wrote;
        }

        /// <summary>
        /// Rewrites the cfg text by the rule above. Returns null when no retired key is present, so an unchanged config is
        /// neither written nor reloaded; otherwise the new text in the input's line endings and a one-line
        /// <paramref name="summary"/>.
        /// </summary>
        internal static string Rewrite(string text, out string summary)
        {
            summary = null;
            if (string.IsNullOrEmpty(text))
                return null;

            string newline = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            var remove = new bool[lines.Length];
            var dropped = new List<string>();
            string section = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (UiConfigSectionMigration.IsSectionHeader(trimmed))
                {
                    section = trimmed.Substring(1, trimmed.Length - 2);
                    continue;
                }

                if (!UiConfigSectionMigration.TryReadKey(lines[i], out string key) || !IsRetired(section, key))
                    continue;

                string name = $"[{section}] {key}";
                if (!dropped.Contains(name))
                    dropped.Add(name);
                int blockStart = i;
                while (blockStart > 0 && lines[blockStart - 1].TrimStart().StartsWith("#", StringComparison.Ordinal))
                    blockStart--;
                for (int line = blockStart; line <= i; line++)
                    remove[line] = true;
                if (i + 1 < lines.Length - 1 && lines[i + 1].Trim().Length == 0)
                    remove[i + 1] = true;
            }

            if (dropped.Count == 0)
                return null;

            var output = new List<string>(lines.Length);
            for (int i = 0; i < lines.Length; i++)
                if (!remove[i])
                    output.Add(lines[i]);

            summary = "Dropped retired UI settings: " + string.Join(", ", dropped) + ".";
            return string.Join(newline, output);
        }

        private static bool IsRetired(string section, string key)
        {
            foreach ((string retiredSection, string retiredKey) in Retired)
                if (string.Equals(section, retiredSection, StringComparison.Ordinal)
                    && string.Equals(key, retiredKey, StringComparison.Ordinal))
                    return true;
            return false;
        }
    }
}
