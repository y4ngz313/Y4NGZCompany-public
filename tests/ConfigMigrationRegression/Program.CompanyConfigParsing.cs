using System;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany
{
    // The Company migration reads and rewrites its file through Core's ConfigValuesFile. These rows pin the migration's
    // result on the inputs where Core's reader and writer differ from the copy the migration carried before: a ';' line,
    // a '[' line that is no complete header, the culture of the schema number and of the backup time stamp, an empty
    // section name and a config path with no folder.
    internal static partial class Program
    {
        private const string CompanyParsingProfileHead =
            "[00 - Migration]\nConfigSchemaVersion = 20\n\n" +
            "[Contracts]\nNo Contract Weight = 4\n";

        private const string CompanyParsingProfileTail =
            "\n[Shadow Raid]\nSelection Weight = 2\n";

        // A ';' line is a comment: "; No Contract Weight = 9" is no key of [Contracts].
        private static void TestCompanyMigrationTreatsASemicolonLineAsAComment(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                CompanyParsingProfileHead + "; Moon Contract Weights = Titan:Payload=8\n" + CompanyParsingProfileTail);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "No Contract Weight", "4"),
                ("Shadow Raid", "Selection Weight", "2"));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, "A ';' comment line must not warn or fail the migration.");
            Assert(config.ReloadCount == 1 && BackupCount(root) == 1, "A ';' comment line profile must migrate once with one backup.");
        }

        // A '[' line that is not a complete header ends the section: the keys under it belong to no section and are
        // dropped until the next complete header, instead of joining the section above it.
        private static void AssertCompanyMigrationDropsTheKeysUnderAnIncompleteHeader(string root, string headerLine)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                CompanyParsingProfileHead + headerLine + "\nMoon Contract Weights = Titan:Payload=8\n" + CompanyParsingProfileTail);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            string row = "Company migration on the line '" + headerLine + "'";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "No Contract Weight", "4"),
                ("Shadow Raid", "Selection Weight", "2"));
            AssertDoesNotContain(File.ReadAllText(Target(root)), "Moon Contract Weights");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + " must not warn or fail the migration.");
            Assert(config.ReloadCount == 1 && BackupCount(root) == 1, row + " must migrate once with one backup.");
        }

        // "[]" names a section with an empty name; it is no unnamed section, and the keys under it stay in it.
        private static void TestCompanyMigrationKeepsAnEmptySectionName(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                CompanyParsingProfileHead + "\n[]\nOrphan Key = 1\n" + CompanyParsingProfileTail);

            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "No Contract Weight", "4"),
                ("", "Orphan Key", "1"),
                ("Shadow Raid", "Selection Weight", "2"));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, "An empty section name must not warn or fail the migration.");
        }

        // The schema number reads in invariant digits whatever the machine's culture: under a culture whose minus sign is
        // '~', the stamp "~5" is no number, so the profile reads as schema 0 and not as schema -5.
        private static void TestCompanyMigrationReadsTheSchemaNumberInInvariantCulture(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = ~5\n\n" +
                "[Contracts]\nNo Contract Weight = 4\n\n" +
                "[StashLoot]\nExtra Ammo Rolls = 4\n");

            CultureInfo machine = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            machine.NumberFormat.NegativeSign = "~";
            CultureInfo previous = CultureInfo.CurrentCulture;
            var log = new ManualLogSource();
            try
            {
                CultureInfo.CurrentCulture = machine;
                Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), log);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("StashLoot", "Extra Ammo Rolls", "4"));
            Assert(log.Errors.Count == 0, "A stamp read under another culture must not fail the migration.");
            Assert(log.Warnings.Count == 1 && log.Warnings[0].Contains("schema v0 is older than v16"),
                "The unreadable stamp must read as schema 0 under any culture, got: " + string.Join(" | ", log.Warnings));
        }

        // The backup name carries the Gregorian UTC time stamp whatever the machine's calendar: under the Thai Buddhist
        // calendar the current culture would write the year 2569.
        private static void TestCompanyMigrationStampsTheBackupInInvariantCulture(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root), CompanyParsingProfileHead + CompanyParsingProfileTail);

            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("th-TH");
                Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }

            string[] backups = Directory.GetFiles(root, BackupPattern);
            Assert(backups.Length == 1, "The migration must write exactly one backup, found " + backups.Length + ".");
            string name = Path.GetFileName(backups[0]);
            string prefix = $"com.y4ngz.company.cfg.pre-schema-v{CurrentSchemaValue}-";
            const string stampFormat = "yyyyMMdd-HHmmss";
            Assert(name.Length == prefix.Length + stampFormat.Length + ".bak".Length
                && DateTime.TryParseExact(name.Substring(prefix.Length, stampFormat.Length), stampFormat,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime stamp)
                && Math.Abs((stamp - DateTime.UtcNow).TotalMinutes) < 10,
                "The backup must be stamped with the Gregorian UTC time, got " + name);
        }

        // A config path with no folder (the config folder is empty) writes the file beside the working directory; the
        // migration does not try to create a folder named "".
        private static void TestCompanyMigrationWritesAConfigPathWithNoFolder(string root)
        {
            Directory.CreateDirectory(root);
            string workingDirectory = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = root;
                Paths.ConfigPath = string.Empty;
                File.WriteAllText(Path.GetFileName(Target(root)), CompanyParsingProfileHead + CompanyParsingProfileTail);

                var config = new ConfigFile();
                var log = new ManualLogSource();
                Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

                AssertEntries(Target(root),
                    ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                    ("Contracts", "No Contract Weight", "4"),
                    ("Shadow Raid", "Selection Weight", "2"));
                Assert(log.Errors.Count == 0 && log.Warnings.Count == 0, "A path with no folder must not fail the migration.");
                Assert(config.ReloadCount == 1 && BackupCount(root) == 1, "A path with no folder must migrate once with one backup.");
                Assert(Directory.GetFiles(root).Length == 2, "Only the file and its backup may remain, no temp file.");
            }
            finally
            {
                Environment.CurrentDirectory = workingDirectory;
                Paths.ConfigPath = root;
            }
        }
    }
}
