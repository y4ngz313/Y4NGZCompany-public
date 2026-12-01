using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany
{
    internal static partial class Program
    {
        /// <summary>
        /// A current-schema profile keeps every reward and penalty effect string, package grammar
        /// included, byte for byte: no rewrite, no reload, no backup and no log problem.
        /// </summary>
        private static void TestCurrentSchemaEffectStringsAreByteStable(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = " + CurrentSchemaValue + "\n\n" +
                "[Contracts]\n" +
                "Reward Effects By Risk = D=quota_percent:15;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:30\n" +
                "Penalty Effects By Risk = D=none;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:100;D=none;B=quota_percent:21\n" +
                "QuotaOverhaul Reward Effects By Risk = D=credits:60;C=credits:60;B=credits:80;A=credits:100;S=credits:120\n" +
                "QuotaOverhaul Penalty Effects By Risk = D=60@credits:60|40@credits:90;S=none\n\n" +
                "[Survey]\n" +
                "Reward Effects Override = D=60@quota_percent:15|30@credits:50,next_landing_item:Shovel:2;S=ship_upgrade:WiderShip\n" +
                "Penalty Effects Override = quota_percent:25\n\n" +
                "[Payload]\n" +
                "Reward Effects Override = credits:9\n" +
                "Penalty Effects Override = none\n");
            string before = Sha256(Target(root));

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            const string row = "[S8-migration-effects] The current schema keeps every effect string, package grammar included, byte for byte";
            Assert(before == Sha256(Target(root)), row + ": the profile was rewritten.");
            Assert(config.ReloadCount == 0, row + ": the profile must not reload.");
            Assert(BackupCount(root) == 0, row + ": the profile must not write a backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the profile logged a problem.");
        }
    }
}
