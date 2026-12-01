using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;

namespace Y4NGZCore.Configuration
{
    /// <summary>
    /// A whole BepInEx config file as (section, key) to value text, for a schema migration that
    /// rewrites the file before its first <c>Bind</c>: read every value, read and stamp the schema
    /// version, then write the file back in one atomic replace that keeps the old file as a backup.
    /// Comments and blank lines are not carried into the rewritten file.
    /// </summary>
    internal static class ConfigValuesFile
    {
        /// <summary>
        /// Every value under a section header; a missing file reads as empty. Lines starting with
        /// <c>#</c> or <c>;</c> are comments. A <c>[</c> line without its closing <c>]</c> ends the
        /// current section, so the lines after it are skipped until the next complete header, as
        /// are lines before the first header and lines with nothing before their first <c>=</c>.
        /// Keys and values are trimmed; a repeated key keeps its last value.
        /// </summary>
        internal static Dictionary<ConfigDefinition, string> Read(string path)
        {
            var values = new Dictionary<ConfigDefinition, string>();
            if (!File.Exists(path))
                return values;

            string section = null;
            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    continue;

                if (line[0] == '[')
                {
                    section = line[line.Length - 1] == ']'
                        ? line.Substring(1, line.Length - 2).Trim()
                        : null;
                    continue;
                }

                if (section == null)
                    continue;

                int equalsIndex = line.IndexOf('=');
                if (equalsIndex <= 0)
                    continue;

                string key = line.Substring(0, equalsIndex).Trim();
                if (key.Length == 0)
                    continue;

                values[new ConfigDefinition(section, key)] = line.Substring(equalsIndex + 1).Trim();
            }

            return values;
        }

        /// <summary>
        /// The integer stored at <paramref name="section"/> <paramref name="key"/>, or 0 when it is
        /// absent or not an invariant-culture integer.
        /// </summary>
        internal static int ReadSchemaVersion(Dictionary<ConfigDefinition, string> values, string section, string key)
        {
            return values.TryGetValue(new ConfigDefinition(section, key), out string raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int version)
                    ? version
                    : 0;
        }

        /// <summary>Stores <paramref name="version"/> at <paramref name="section"/> <paramref name="key"/> in invariant digits.</summary>
        internal static void StampSchemaVersion(Dictionary<ConfigDefinition, string> values, string section, string key, int version)
        {
            values[new ConfigDefinition(section, key)] = version.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Writes <paramref name="header"/>, then every section and key in ordinal order as
        /// <c>Key = Value</c> lines (UTF-8 without BOM, <see cref="Environment.NewLine"/> endings),
        /// to a temp file beside <paramref name="path"/> that then replaces the old file in one
        /// move. The replaced file is kept as
        /// <c>&lt;path&gt;.pre-schema-v&lt;schemaVersion&gt;-&lt;UTC yyyyMMdd-HHmmss&gt;.bak</c>.
        /// Returns that backup path, or null when there was no file to replace. Throws on an IO
        /// failure.
        /// </summary>
        internal static string WriteAtomic(
            string path,
            Dictionary<ConfigDefinition, string> values,
            string header,
            int schemaVersion)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backupPath = path
                + ".pre-schema-v" + schemaVersion.ToString(CultureInfo.InvariantCulture) + "-"
                + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                + ".bak";
            try
            {
                WriteValues(tempPath, values, header);
                if (!File.Exists(path))
                {
                    File.Move(tempPath, path);
                    return null;
                }

                try
                {
                    File.Replace(tempPath, path, backupPath, true);
                }
                catch (PlatformNotSupportedException)
                {
                    ReplaceWithRollback(tempPath, path, backupPath);
                }
                catch (IOException)
                {
                    ReplaceWithRollback(tempPath, path, backupPath);
                }

                return backupPath;
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        private static void ReplaceWithRollback(string tempPath, string path, string backupPath)
        {
            File.Copy(path, backupPath, false);
            string rollbackPath = path + ".rollback-" + Guid.NewGuid().ToString("N");
            File.Move(path, rollbackPath);
            try
            {
                File.Move(tempPath, path);
                File.Delete(rollbackPath);
            }
            catch
            {
                if (File.Exists(path)) File.Delete(path);
                File.Move(rollbackPath, path);
                throw;
            }
        }

        private static void WriteValues(string path, Dictionary<ConfigDefinition, string> values, string header)
        {
            var sections = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
            foreach (KeyValuePair<ConfigDefinition, string> pair in values)
            {
                string section = pair.Key.Section ?? string.Empty;
                if (!sections.TryGetValue(section, out SortedDictionary<string, string> entries))
                {
                    entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
                    sections[section] = entries;
                }
                entries[pair.Key.Key] = pair.Value;
            }

            using (var writer = new StreamWriter(path, false))
            {
                writer.WriteLine(header);
                foreach (KeyValuePair<string, SortedDictionary<string, string>> section in sections)
                {
                    writer.WriteLine();
                    writer.Write('[');
                    writer.Write(section.Key);
                    writer.WriteLine(']');
                    foreach (KeyValuePair<string, string> entry in section.Value)
                    {
                        writer.Write(entry.Key);
                        writer.Write(" = ");
                        writer.WriteLine(entry.Value);
                    }
                }
            }
        }
    }
}
