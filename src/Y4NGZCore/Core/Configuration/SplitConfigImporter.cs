using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace Y4NGZCore.Configuration
{
    /// <summary>One mapped destination in a split plugin's config file.</summary>
    internal sealed class SplitConfigTarget
    {
        internal SplitConfigTarget(string section, string key)
        {
            Section = section;
            Key = key;
        }

        internal string Section { get; }
        internal string Key { get; }
    }

    /// <summary>One read-only legacy source and its feature-specific mapping rules.</summary>
    internal sealed class SplitConfigImportSource
    {
        internal SplitConfigImportSource(
            string fileName,
            Func<string, string, SplitConfigTarget> map,
            Func<string, bool> potentiallyOwnedSection)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                throw new ArgumentException("A legacy config file name is required.", nameof(fileName));

            FileName = fileName;
            Map = map ?? throw new ArgumentNullException(nameof(map));
            PotentiallyOwnedSection = potentiallyOwnedSection
                ?? throw new ArgumentNullException(nameof(potentiallyOwnedSection));
        }

        internal string FileName { get; }
        internal Func<string, string, SplitConfigTarget> Map { get; }
        internal Func<string, bool> PotentiallyOwnedSection { get; }
    }

    /// <summary>
    /// Imports values into a newly split BepInEx config exactly once.
    ///
    /// Destination entries win at key granularity. Sources are considered in the supplied order,
    /// so the first source wins a collision not already claimed by the destination. Source files
    /// are read only and are never moved, rewritten, or deleted.
    /// </summary>
    internal static class SplitConfigImporter
    {
        internal const int CurrentImportVersion = 1;
        internal const string MigrationSection = "00 - Split Migration";
        internal const string MigrationVersionKey = "LegacyConfigImportVersion";

        internal static void ImportOnceSafely(
            ConfigFile config,
            ManualLogSource log,
            string owner,
            string destinationFileName,
            params SplitConfigImportSource[] sources)
        {
            try
            {
                ImportOnce(config, log, owner, destinationFileName, sources);
            }
            catch (Exception ex)
            {
                // System.IO exception messages commonly contain the user's absolute profile
                // path. The type is sufficient here and keeps machine-local details out of logs.
                log?.LogError(
                    $"{owner} legacy config import did not finish ({ex.GetType().Name}); "
                    + "startup will continue and every legacy source file remains untouched.");
            }
        }

        private static void ImportOnce(
            ConfigFile config,
            ManualLogSource log,
            string owner,
            string destinationFileName,
            IReadOnlyList<SplitConfigImportSource> sources)
        {
            if (string.IsNullOrWhiteSpace(destinationFileName)
                || !string.Equals(destinationFileName, Path.GetFileName(destinationFileName), StringComparison.Ordinal))
            {
                throw new ArgumentException("The destination must be a config file name.", nameof(destinationFileName));
            }

            string destinationPath = Path.Combine(Paths.ConfigPath, destinationFileName);
            string destinationText = File.Exists(destinationPath)
                ? File.ReadAllText(destinationPath)
                : string.Empty;

            Dictionary<ConfigKey, string> destinationValues = ReadDestinationValues(destinationText);
            var marker = new ConfigKey(MigrationSection, MigrationVersionKey);
            if (destinationValues.TryGetValue(marker, out string markerValue)
                && int.TryParse(markerValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int version)
                && version >= CurrentImportVersion)
            {
                return;
            }

            var claimed = new HashSet<ConfigKey>(destinationValues.Keys);
            var imported = new List<ImportedValue>();
            int sourcesRead = 0;
            int skipped = 0;
            int ignored = 0;
            int invalid = 0;

            // Read every source before touching the destination. A read failure therefore leaves
            // the destination byte-for-byte unchanged.
            foreach (SplitConfigImportSource source in sources ?? Array.Empty<SplitConfigImportSource>())
            {
                string sourcePath = Path.Combine(Paths.ConfigPath, source.FileName);
                if (!File.Exists(sourcePath))
                    continue;

                string sourceText = File.ReadAllText(sourcePath);
                sourcesRead++;
                ReadSourceValues(
                    sourceText,
                    source,
                    claimed,
                    imported,
                    ref skipped,
                    ref ignored,
                    ref invalid);
            }

            string updated = AppendImportedValuesAndMarker(destinationText, imported);
            WriteAtomic(destinationPath, updated);
            config?.Reload();

            log?.LogInfo(
                $"{owner} legacy config import v{CurrentImportVersion}: "
                + $"sourcesRead={sourcesRead}, imported={imported.Count}, skipped={skipped}, "
                + $"ignored={ignored}, invalid={invalid}. "
                + "Destination values won and legacy source files were left unchanged.");
        }

        private static Dictionary<ConfigKey, string> ReadDestinationValues(string text)
        {
            var values = new Dictionary<ConfigKey, string>();
            string section = string.Empty;

            foreach (string rawLine in SplitLines(text))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    continue;

                if (TryReadSection(line, out string nextSection))
                {
                    section = nextSection;
                    continue;
                }

                // A malformed section header must not become a key in the previous section when
                // it happens to contain '='. Clear the section so following lines cannot inherit
                // stale ownership either.
                if (line[0] == '[')
                {
                    section = string.Empty;
                    continue;
                }

                if (TryReadValue(line, out string key, out string value))
                    values[new ConfigKey(section, key)] = value;
            }

            return values;
        }

        private static void ReadSourceValues(
            string text,
            SplitConfigImportSource source,
            HashSet<ConfigKey> claimed,
            List<ImportedValue> imported,
            ref int skipped,
            ref int ignored,
            ref int invalid)
        {
            string section = string.Empty;

            foreach (string rawLine in SplitLines(text))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    continue;

                if (TryReadSection(line, out string nextSection))
                {
                    section = nextSection;
                    continue;
                }

                if (line[0] == '[')
                {
                    invalid++;
                    section = string.Empty;
                    continue;
                }

                if (!TryReadValue(line, out string key, out string value))
                {
                    if (source.PotentiallyOwnedSection(section))
                        invalid++;
                    continue;
                }

                SplitConfigTarget target = source.Map(section, key);
                if (target == null)
                {
                    ignored++;
                    continue;
                }

                var targetKey = new ConfigKey(target.Section, target.Key);
                if (!claimed.Add(targetKey))
                {
                    skipped++;
                    continue;
                }

                imported.Add(new ImportedValue(targetKey, value));
            }
        }

        private static string AppendImportedValuesAndMarker(
            string destinationText,
            IReadOnlyList<ImportedValue> imported)
        {
            string newline = destinationText.IndexOf("\r\n", StringComparison.Ordinal) >= 0
                ? "\r\n"
                : Environment.NewLine;
            var builder = new StringBuilder(destinationText ?? string.Empty);
            EnsureBlockBoundary(builder, newline);

            var sectionOrder = new List<string>();
            var valuesBySection = new Dictionary<string, List<ImportedValue>>(StringComparer.Ordinal);
            foreach (ImportedValue value in imported)
            {
                if (!valuesBySection.TryGetValue(value.Key.Section, out List<ImportedValue> sectionValues))
                {
                    sectionValues = new List<ImportedValue>();
                    valuesBySection[value.Key.Section] = sectionValues;
                    sectionOrder.Add(value.Key.Section);
                }
                sectionValues.Add(value);
            }

            foreach (string section in sectionOrder)
            {
                builder.Append('[').Append(section).Append(']').Append(newline);
                foreach (ImportedValue value in valuesBySection[section])
                {
                    builder.Append(value.Key.Key)
                        .Append(" = ")
                        .Append(value.Value)
                        .Append(newline);
                }
                builder.Append(newline);
            }

            builder.Append('[').Append(MigrationSection).Append(']').Append(newline);
            builder.Append(MigrationVersionKey)
                .Append(" = ")
                .Append(CurrentImportVersion.ToString(CultureInfo.InvariantCulture))
                .Append(newline);
            return builder.ToString();
        }

        private static void EnsureBlockBoundary(StringBuilder builder, string newline)
        {
            if (builder.Length == 0)
                return;

            char last = builder[builder.Length - 1];
            if (last != '\r' && last != '\n')
                builder.Append(newline);
            builder.Append(newline);
        }

        private static void WriteAtomic(string destinationPath, string text)
        {
            string directory = Path.GetDirectoryName(destinationPath);
            Directory.CreateDirectory(directory);
            string tempPath = Path.Combine(
                directory,
                Path.GetFileName(destinationPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                File.WriteAllText(tempPath, text, new UTF8Encoding(false));
                if (File.Exists(destinationPath))
                    File.Replace(tempPath, destinationPath, null);
                else
                    File.Move(tempPath, destinationPath);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        private static bool TryReadSection(string line, out string section)
        {
            if (line.Length >= 2 && line[0] == '[' && line[line.Length - 1] == ']')
            {
                section = line.Substring(1, line.Length - 2).Trim();
                return section.Length > 0;
            }

            section = null;
            return false;
        }

        private static bool TryReadValue(string line, out string key, out string value)
        {
            int separator = line.IndexOf('=');
            if (separator > 0)
            {
                key = line.Substring(0, separator).Trim();
                value = line.Substring(separator + 1).Trim();
                return key.Length > 0;
            }

            key = null;
            value = null;
            return false;
        }

        private static IEnumerable<string> SplitLines(string text)
        {
            return (text ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
        }

        private sealed class ImportedValue
        {
            internal ImportedValue(ConfigKey key, string value)
            {
                Key = key;
                Value = value;
            }

            internal ConfigKey Key { get; }
            internal string Value { get; }
        }

        private sealed class ConfigKey : IEquatable<ConfigKey>
        {
            internal ConfigKey(string section, string key)
            {
                Section = section ?? string.Empty;
                Key = key ?? string.Empty;
            }

            internal string Section { get; }
            internal string Key { get; }

            public bool Equals(ConfigKey other)
            {
                return other != null
                    && string.Equals(Section, other.Section, StringComparison.Ordinal)
                    && string.Equals(Key, other.Key, StringComparison.Ordinal);
            }

            public override bool Equals(object obj) => Equals(obj as ConfigKey);

            public override int GetHashCode()
            {
                unchecked
                {
                    return (StringComparer.Ordinal.GetHashCode(Section) * 397)
                        ^ StringComparer.Ordinal.GetHashCode(Key);
                }
            }
        }
    }
}
