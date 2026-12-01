using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): renames this plugin's numbered cfg section as a raw-text rewrite before anything binds, so every saved
    /// value follows its key to the new section. <c>[06 - UI Theme]</c> splits three ways: <c>Player HUD Show Planet
    /// Information</c> moves to <c>[Elements]</c> as <c>Show Planet Information</c> (the one player HUD setting that survives
    /// the player HUD's removal), the other <c>Player HUD ...</c> keys and the three retired keys (the recoloring bool and the
    /// two runtime sweep keys, which nothing reads) are dropped, and every other key (<c>HUD Theme</c>, <c>Color Theme</c>)
    /// moves to <c>[Theme]</c>. No <c>[Player HUD]</c> section is ever written. (<c>[07 - UI Coverage]</c>, which only
    /// unpublished Y4NGZUI builds held, is not migrated: R2 renamed the sections the page shows.)
    ///
    /// <para><b>Why text-level.</b> The same reason as <see cref="HudThemeConfigMigration"/>: BepInEx keeps a key nobody binds
    /// as an orphan and writes it back on every save, and a key bound under a new section would start at its default while
    /// the saved value sat in the old one.</para>
    ///
    /// <para><b>Rules.</b> An entry moves with its value (the last duplicate wins) and its contiguous <c>#</c> comment block.
    /// When the destination section already holds that key the destination value wins and the old entry is dropped. Moved
    /// entries are appended to a destination section that exists; otherwise the new section is written where the old one
    /// stood. The old headers go; every other section stays byte-identical. A second run finds no old header and writes
    /// nothing.</para>
    ///
    /// <para><b>Order.</b> Runs after <see cref="HudThemeConfigMigration"/>, which reads the retired recoloring bool under the
    /// old header to decide whether a saved Green or Blue survives.</para>
    ///
    /// <para>Engine-free on purpose (BCL plus BepInEx's <see cref="ConfigFile"/> and <see cref="ManualLogSource"/>), so
    /// <c>tests/ConfigMigrationRegression</c> can link it.</para>
    /// </summary>
    internal static class UiConfigSectionMigration
    {
        internal const string LegacyThemeSection = "06 - UI Theme";
        internal const string ThemeSection = "Theme";
        internal const string LegacyPlayerHudSection = "Player HUD";
        internal const string ElementsSection = "Elements";
        internal const string ShowPlanetInformationKey = "Show Planet Information";
        internal const string PlayerHudKeyPrefix = "Player HUD ";
        internal const string RuntimeSweepsKey = "Runtime Theme Sweeps Enabled";
        internal const string RuntimeSweepIntervalKey = "Runtime Theme Sweep Interval Seconds";

        // Destination order: the order new sections are written in.
        private static readonly string[] Destinations = { ThemeSection, ElementsSection };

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
                log?.LogWarning($"Could not rename the UI config section [{LegacyThemeSection}]: {e.Message}");
            }

            return wrote;
        }

        /// <summary>
        /// True when this plugin's cfg text already holds the UI theme block under the old header or a new one
        /// (<c>[Theme]</c>, or the <c>[Player HUD]</c> an earlier build wrote). <c>UiPlugin</c> seeds the block from Contracted's old cfg only while this is
        /// false: the old header alone is not enough, because this migration removes it, and the seed would bring it back
        /// on every launch.
        /// </summary>
        internal static bool HoldsUiThemeBlock(string cfgText)
        {
            if (string.IsNullOrEmpty(cfgText))
                return false;

            foreach (string line in cfgText.Split('\n'))
            {
                string trimmed = line.Trim();
                if (!IsSectionHeader(trimmed))
                    continue;

                string name = trimmed.Substring(1, trimmed.Length - 2);
                if (string.Equals(name, LegacyThemeSection, StringComparison.Ordinal)
                    || string.Equals(name, ThemeSection, StringComparison.Ordinal)
                    || string.Equals(name, LegacyPlayerHudSection, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Rewrites the cfg text by the rules above. Returns null when no old header is present, so an unchanged config is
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

            var sections = new List<Section>();
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (!IsSectionHeader(trimmed))
                    continue;

                if (sections.Count != 0)
                    sections[sections.Count - 1].End = i;
                sections.Add(new Section(trimmed.Substring(1, trimmed.Length - 2), i, lines.Length));
            }

            var existingKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var lastSection = new Dictionary<string, Section>(StringComparer.Ordinal);
            var moved = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
            var firstLegacyStart = new Dictionary<string, int>(StringComparer.Ordinal);
            var retired = new HashSet<string>(StringComparer.Ordinal);
            var remove = new bool[lines.Length];
            bool anyLegacy = false;
            foreach (string destination in Destinations)
            {
                existingKeys[destination] = new HashSet<string>(StringComparer.Ordinal);
                moved[destination] = new List<Entry>();
            }

            foreach (Section section in sections)
            {
                if (existingKeys.TryGetValue(section.Name, out HashSet<string> keys))
                {
                    lastSection[section.Name] = section;
                    for (int i = section.Start + 1; i < section.End; i++)
                        if (TryReadKey(lines[i], out string key))
                            keys.Add(key);
                    continue;
                }

                if (!string.Equals(section.Name, LegacyThemeSection, StringComparison.Ordinal))
                    continue;

                anyLegacy = true;
                if (!firstLegacyStart.ContainsKey(section.Name))
                    firstLegacyStart[section.Name] = section.Start;
                for (int i = section.Start; i < section.End; i++)
                    remove[i] = true;

                for (int i = section.Start + 1; i < section.End; i++)
                {
                    if (!TryReadKey(lines[i], out string key))
                        continue;

                    if (IsRetiredKey(key))
                    {
                        retired.Add(key);
                        continue;
                    }

                    string destination = ThemeSection;
                    string destinationKey = key;
                    if (key.StartsWith(PlayerHudKeyPrefix, StringComparison.Ordinal))
                    {
                        // Only the planet information toggle survives the player HUD's removal; it moves to [Elements].
                        if (!string.Equals(key, PlayerHudKeyPrefix + ShowPlanetInformationKey, StringComparison.Ordinal))
                        {
                            retired.Add(key);
                            continue;
                        }

                        destination = ElementsSection;
                        destinationKey = ShowPlanetInformationKey;
                    }

                    int blockStart = i;
                    while (blockStart - 1 > section.Start && lines[blockStart - 1].TrimStart().StartsWith("#", StringComparison.Ordinal))
                        blockStart--;

                    var entry = new Entry(destinationKey, blockStart, i);
                    List<Entry> list = moved[destination];
                    int index = list.FindIndex(e => string.Equals(e.Key, destinationKey, StringComparison.Ordinal));
                    if (index >= 0)
                        list[index] = entry;
                    else
                        list.Add(entry);
                }
            }

            if (!anyLegacy)
                return null;

            var insertAfter = new Dictionary<int, List<string>>();
            var emitBefore = new Dictionary<int, List<string>>();
            int movedCount = 0;
            int destinationWins = 0;
            foreach (string destination in Destinations)
            {
                var block = new List<string>();
                foreach (Entry entry in moved[destination])
                {
                    if (existingKeys[destination].Contains(entry.Key))
                    {
                        destinationWins++;
                        continue;
                    }

                    movedCount++;
                    if (lastSection.ContainsKey(destination))
                        block.Add(string.Empty);
                    for (int i = entry.BlockStart; i <= entry.KeyLine; i++)
                    {
                        // The one renamed key keeps its value and spacing: only the name before '=' changes.
                        if (i == entry.KeyLine && TryReadKey(lines[i], out string written)
                            && !string.Equals(written, entry.Key, StringComparison.Ordinal))
                            block.Add(entry.Key + " " + lines[i].Substring(lines[i].IndexOf('=')));
                        else
                            block.Add(lines[i]);
                    }
                    if (!lastSection.ContainsKey(destination))
                        block.Add(string.Empty);
                }

                if (block.Count == 0)
                    continue;

                if (lastSection.TryGetValue(destination, out Section target))
                {
                    int at = target.Start;
                    for (int i = target.Start; i < target.End; i++)
                        if (lines[i].Trim().Length != 0)
                            at = i;
                    AddTo(insertAfter, at, block);
                    continue;
                }

                // No such section yet: it is written where the old one stood.
                string legacyName = LegacyThemeSection;
                var section = new List<string> { "[" + destination + "]", string.Empty };
                section.AddRange(block);
                AddTo(emitBefore, firstLegacyStart[legacyName], section);
            }

            var output = new List<string>(lines.Length + 8);
            for (int i = 0; i < lines.Length; i++)
            {
                if (emitBefore.TryGetValue(i, out List<string> emitted))
                    output.AddRange(emitted);
                if (!remove[i])
                    output.Add(lines[i]);
                if (insertAfter.TryGetValue(i, out List<string> inserted))
                    output.AddRange(inserted);
            }

            // A file that ended in a newline still does, even when its last section was one of the old ones.
            if (lines[lines.Length - 1].Length == 0 && (output.Count == 0 || output[output.Count - 1].Length != 0))
                output.Add(string.Empty);

            summary = $"Moved {movedCount} saved UI settings from [{LegacyThemeSection}] into "
                + $"[{ThemeSection}] and [{ElementsSection}]; dropped {retired.Count} retired setting(s)"
                + (destinationWins != 0 ? $" and {destinationWins} old value(s) the new sections already had." : ".");
            return string.Join(newline, output);
        }

        private static bool IsRetiredKey(string key) =>
            string.Equals(key, HudThemeConfigMigration.RecoloringKey, StringComparison.Ordinal)
            || string.Equals(key, RuntimeSweepsKey, StringComparison.Ordinal)
            || string.Equals(key, RuntimeSweepIntervalKey, StringComparison.Ordinal);

        private static void AddTo(Dictionary<int, List<string>> map, int line, List<string> block)
        {
            if (map.TryGetValue(line, out List<string> existing))
                existing.AddRange(block);
            else
                map[line] = block;
        }

        // The same header test BepInEx's own reader applies.
        internal static bool IsSectionHeader(string trimmed) =>
            trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal);

        // A "Key = Value" line, split on the first '=' as BepInEx does. Comments never qualify.
        internal static bool TryReadKey(string line, out string key)
        {
            key = null;
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal))
                return false;

            int separator = trimmed.IndexOf('=');
            if (separator <= 0)
                return false;

            key = trimmed.Substring(0, separator).Trim();
            return true;
        }

        private sealed class Section
        {
            internal readonly string Name;
            internal readonly int Start;
            internal int End;

            internal Section(string name, int start, int end)
            {
                Name = name;
                Start = start;
                End = end;
            }
        }

        private readonly struct Entry
        {
            internal readonly string Key;
            internal readonly int BlockStart;
            internal readonly int KeyLine;

            internal Entry(string key, int blockStart, int keyLine)
            {
                Key = key;
                BlockStart = blockStart;
                KeyLine = keyLine;
            }
        }
    }
}
