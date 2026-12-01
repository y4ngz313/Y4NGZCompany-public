using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany
{
    // Schema v23: [Escalations] Congregation Enabled goes false once, and the four selection weights move to the
    // new defaults only while every weight the file holds is still the old default.
    internal static partial class Program
    {
        private const string EscalationsRow = "[2128-C1-migration-v23]";

        private static void MigrateEscalationsProfile(string root, string original, out ConfigFile config, out ManualLogSource log)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root), original);
            config = new ConfigFile();
            log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
        }

        private static void AssertEscalationsMigrated(string root, string original, ConfigFile config, ManualLogSource log,
            int converted, string row)
        {
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the migration warned or failed.");
            Assert(config.ReloadCount == 1, row + ": the migration must reload exactly once.");
            string[] backups = Directory.GetFiles(root, BackupPattern);
            Assert(backups.Length == 1 && File.ReadAllText(backups[0]) == original,
                row + ": the migration must write one byte-exact backup.");
            AssertContains(log.Infos[0], $"converted={converted}, removed=0.");
        }

        private static void TestSchema22EscalationsAtOldDefaultsTakeTheNewOnes(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 22\n\n" +
                "[Escalations]\nEnabled = true\nNo Escalation Weight = 0.55\nStranger Enabled = false\nStranger Chance = 0.15\n" +
                "Blacksite Retrieval Chance = 0.15\nCongregation Enabled = true\nCongregation Chance = 0.15\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = EscalationsRow + " a schema-22 profile at the old odds takes the new odds and Congregation off";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Escalations", "Enabled", "true"),
                ("Escalations", "No Escalation Weight", "0.9"),
                ("Escalations", "Stranger Enabled", "false"),
                ("Escalations", "Stranger Chance", "0.05"),
                ("Escalations", "Blacksite Retrieval Chance", "0.05"),
                ("Escalations", "Congregation Enabled", "false"),
                ("Escalations", "Congregation Chance", "0.05"));
            AssertEscalationsMigrated(root, original, config, log, 5, row);
        }

        private static void TestSchema22EscalationsWithAChangedWeightKeepEveryWeight(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 22\n\n" +
                "[Escalations]\nNo Escalation Weight = 0.55\nStranger Chance = 0.3\n" +
                "Blacksite Retrieval Chance = 0.15\nCongregation Enabled = true\nCongregation Chance = 0.15\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = EscalationsRow + " one changed weight keeps all four weights and still turns Congregation off";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Escalations", "No Escalation Weight", "0.55"),
                ("Escalations", "Stranger Chance", "0.3"),
                ("Escalations", "Blacksite Retrieval Chance", "0.15"),
                ("Escalations", "Congregation Enabled", "false"),
                ("Escalations", "Congregation Chance", "0.15"));
            AssertEscalationsMigrated(root, original, config, log, 1, row);
        }

        // A missing weight binds the new default already: only the weights the file holds are compared and moved.
        private static void TestSchema22EscalationsMissingWeightsAreNotWritten(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 22\n\n" +
                "[Escalations]\nNo Escalation Weight = 0.550\nCongregation Chance = 0.15\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = EscalationsRow + " a profile holding only some old-default weights moves those and writes no other key";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Escalations", "No Escalation Weight", "0.9"),
                ("Escalations", "Congregation Chance", "0.05"));
            AssertEscalationsMigrated(root, original, config, log, 2, row);
        }

        private static void TestCurrentSchemaEscalationsAreLeftUntouched(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                $"[00 - Migration]\nConfigSchemaVersion = {CurrentSchemaValue}\n\n" +
                "[Escalations]\nNo Escalation Weight = 0.55\nStranger Chance = 0.15\n" +
                "Blacksite Retrieval Chance = 0.15\nCongregation Enabled = true\nCongregation Chance = 0.15\n");
            string before = Sha256(Target(root));

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            const string row = EscalationsRow + " a current-schema profile keeps Congregation on and the old odds";
            Assert(before == Sha256(Target(root)), row + ": the profile was rewritten.");
            Assert(config.ReloadCount == 0, row + ": the profile must not reload.");
            Assert(BackupCount(root) == 0, row + ": the profile must not write a backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the profile logged a problem.");
        }

        // The harness cannot run the bootstrap, so the defaults the bootstrap binds are pinned through the one
        // table both read, and a fresh config gets the stamp alone.
        private static void TestFreshConfigGetsStampOnlyAndTheNewDefaultsHold(string root)
        {
            const string row = EscalationsRow + " a fresh config gets the stamp alone and the code defaults are the new odds";
            Assert(EscalationConfigDefaults.NoneWeight == 0.90f && EscalationConfigDefaults.StrangerChance == 0.05f
                && EscalationConfigDefaults.BlacksiteRetrievalChance == 0.05f && EscalationConfigDefaults.CongregationChance == 0.05f
                && !EscalationConfigDefaults.CongregationEnabled,
                row + ": the escalation defaults are not 0.90 / 0.05 / 0.05 / 0.05 with Congregation off.");

            MigrateEscalationsProfile(root, string.Empty, out ConfigFile config, out ManualLogSource log);
            AssertEntries(Target(root), ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the stamp warned or failed.");
            Assert(config.ReloadCount == 1, row + ": the stamp must reload exactly once.");
            AssertContains(log.Infos[0], "converted=0, removed=0.");
        }
    }
}
