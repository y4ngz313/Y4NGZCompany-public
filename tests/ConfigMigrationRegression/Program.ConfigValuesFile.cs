using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using Y4NGZCore.Configuration;
using static Checks;

namespace Y4NGZCompany
{
    // Core's ConfigValuesFile reads, stamps and atomically rewrites a whole config file for a schema migration; Monitor
    // Takeover's schema migration writes through it. The fixture holds every line shape the reader skips: '#' and ';'
    // comments, a key before any header, an unclosed '[' header and the key under it, a line with nothing before '='
    // and a line without '='.
    internal static partial class Program
    {
        private const string ValuesFileFixture =
            "## Settings file was created by plugin Monitor Takeover\n" +
            "Stray = before any section\n" +
            "[00 - Migration]\n" +
            "ConfigSchemaVersion = 1\n" +
            "\n" +
            "[General]\n" +
            "## Master toggle.\n" +
            "# Setting type: Boolean\n" +
            "; Enabled = false\n" +
            "Enabled = true\n" +
            "Takeover Duration = 30\n" +
            "Takeover Duration = 45\n" +
            "  Orbit Delay   =   2.5  \n" +
            "\n" +
            "[Presentation\n" +
            "Typewriter Speed = 0.5\n" +
            "\n" +
            "[ Media ]\n" +
            "MediaForAllQuotas = caf\u00e9.mp4\n" +
            "MediaPerMonitor = a.mp4;https://youtu.be/x?t=1\n" +
            "=orphan value\n" +
            "no equals sign here\n";

        private const string ValuesFileHeader =
            "## Y4NGZ Monitor Takeover configuration. Legacy section names were normalized automatically.";

        // The fixture stamped at schema 2 and written under Monitor Takeover's header: UTF-8 without BOM, CRLF, sections
        // and keys in ordinal order.
        private const string ValuesFileExpected =
            ValuesFileHeader + "\r\n" +
            "\r\n" +
            "[00 - Migration]\r\n" +
            "ConfigSchemaVersion = 2\r\n" +
            "\r\n" +
            "[General]\r\n" +
            "Enabled = true\r\n" +
            "Orbit Delay = 2.5\r\n" +
            "Takeover Duration = 45\r\n" +
            "\r\n" +
            "[Media]\r\n" +
            "MediaForAllQuotas = caf\u00e9.mp4\r\n" +
            "MediaPerMonitor = a.mp4;https://youtu.be/x?t=1\r\n";

        private const string ValuesFileExpectedSha256 = "E87D666185A7D787747AB13DD6E3FE766EF7A01F7839075C6421AF6DF7860621";

        private static void TestConfigValuesFileReadsTheTakeoverParserShape(string root)
        {
            const string row = "ConfigValuesFile.Read";
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "values.cfg");
            File.WriteAllText(path, ValuesFileFixture);

            Dictionary<ConfigDefinition, string> values = ConfigValuesFile.Read(path);

            // The ';' line is a comment, not a key "; Enabled". "[Presentation" has no closing ']', so the key under it
            // belongs to no section and is dropped instead of joining [General].
            AssertReadValues(row, values,
                ("00 - Migration", "ConfigSchemaVersion", "1"),
                ("General", "Enabled", "true"),
                ("General", "Takeover Duration", "45"),
                ("General", "Orbit Delay", "2.5"),
                ("Media", "MediaForAllQuotas", "caf\u00e9.mp4"),
                ("Media", "MediaPerMonitor", "a.mp4;https://youtu.be/x?t=1"));
            Assert(ConfigValuesFile.ReadSchemaVersion(values, "00 - Migration", "ConfigSchemaVersion") == 1,
                row + ": the stamp in the file must read as 1.");
            Assert(ConfigValuesFile.ReadSchemaVersion(values, "00 - Split Migration", "LegacyConfigImportVersion") == 0,
                row + ": an absent stamp must read as 0.");
            Assert(ConfigValuesFile.ReadSchemaVersion(values, "General", "Enabled") == 0,
                row + ": a stamp that is not an integer must read as 0.");
            Assert(ConfigValuesFile.Read(Path.Combine(root, "missing.cfg")).Count == 0,
                row + ": a missing file must read as empty.");
        }

        private static void TestConfigValuesFileStampsAndReplacesWithABackup(string root)
        {
            const string row = "ConfigValuesFile stamp and atomic write";
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "values.cfg");
            File.WriteAllText(path, ValuesFileFixture);
            byte[] original = File.ReadAllBytes(path);
            Dictionary<ConfigDefinition, string> values = ConfigValuesFile.Read(path);

            ConfigValuesFile.StampSchemaVersion(values, "00 - Migration", "ConfigSchemaVersion", 2);
            Assert(values[new ConfigDefinition("00 - Migration", "ConfigSchemaVersion")] == "2",
                row + ": the stamp must replace the old version.");

            string backup = ConfigValuesFile.WriteAtomic(path, values, ValuesFileHeader, 2);

            AssertValuesFileBytes(row, path);
            const string stampFormat = "yyyyMMdd-HHmmss";
            string backupPrefix = path + ".pre-schema-v2-";
            Assert(backup != null
                && backup.StartsWith(backupPrefix, StringComparison.Ordinal)
                && backup.Length == backupPrefix.Length + stampFormat.Length + ".bak".Length
                && backup.EndsWith(".bak", StringComparison.Ordinal)
                && DateTime.TryParseExact(backup.Substring(backupPrefix.Length, stampFormat.Length), stampFormat,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                row + ": expected the backup at <file>.pre-schema-v2-<yyyyMMdd-HHmmss>.bak, got " + backup);
            Assert(File.Exists(backup), row + ": the returned backup path must exist.");
            Assert(File.ReadAllBytes(backup).AsSpan().SequenceEqual(original), row + ": the backup must hold the original bytes.");
            Assert(Directory.GetFiles(root).Length == 2, row + ": only the file and its backup may remain, no temp file.");
            Assert(ConfigValuesFile.ReadSchemaVersion(ConfigValuesFile.Read(path), "00 - Migration", "ConfigSchemaVersion") == 2,
                row + ": the written stamp must read back as 2.");

            // With no file to replace, the folder is created, the same bytes land and there is no backup.
            string freshFolder = Path.Combine(root, "fresh");
            string fresh = Path.Combine(freshFolder, "values.cfg");
            Assert(ConfigValuesFile.WriteAtomic(fresh, values, ValuesFileHeader, 2) == null,
                row + ": a write with no file to replace must return no backup.");
            AssertValuesFileBytes(row + " (new file)", fresh);
            Assert(Directory.GetFiles(freshFolder).Length == 1, row + ": a new file must leave no backup or temp file.");
        }

        private static void AssertReadValues(
            string row,
            Dictionary<ConfigDefinition, string> values,
            params (string Section, string Key, string Value)[] expected)
        {
            Assert(values.Count == expected.Length, $"{row}: read {values.Count} values, expected {expected.Length}.");
            foreach ((string section, string key, string value) in expected)
            {
                Assert(values.TryGetValue(new ConfigDefinition(section, key), out string found) && found == value,
                    $"{row}: [{section}] {key} read as '{found}', expected '{value}'.");
            }
        }

        private static void AssertValuesFileBytes(string row, string path)
        {
            byte[] written = File.ReadAllBytes(path);
            Assert(written.AsSpan().SequenceEqual(new UTF8Encoding(false).GetBytes(ValuesFileExpected)),
                row + ": the written bytes differ from the pinned file, got " + Convert.ToHexString(written));
            Assert(Convert.ToHexString(SHA256.HashData(written)) == ValuesFileExpectedSha256,
                row + ": the written file's SHA-256 differs from the pinned hash.");
        }
    }
}
