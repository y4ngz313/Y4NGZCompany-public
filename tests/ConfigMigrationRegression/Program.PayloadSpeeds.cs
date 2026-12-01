using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Contracts.Payload;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany
{
    // Schema v24: each [Payload] speed setting that still holds its old default (0.45 / 0.6 / 0.55) moves to the
    // new one (0.65 / 0.8 / 0.75); a changed, unparseable or missing setting is left alone.
    internal static partial class Program
    {
        private const string PayloadSpeedsRow = "[2159-S4-migration-v24]";

        private static void TestSchema23PayloadSpeedsAtOldDefaultsTakeTheNewOnes(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 23\n\n" +
                "[Payload]\nRunaway Cart Enabled = true\nCargo Value = 400\nPush Speed Multiplier = 0.45\n" +
                "Reverse Input Multiplier = 0.6\nUphill Minimum Speed Multiplier = 0.55\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = PayloadSpeedsRow + " a schema-23 profile at the old cart speeds takes the new ones";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Payload", "Runaway Cart Enabled", "true"),
                ("Payload", "Cargo Value", "400"),
                ("Payload", "Push Speed Multiplier", "0.65"),
                ("Payload", "Reverse Input Multiplier", "0.8"),
                ("Payload", "Uphill Minimum Speed Multiplier", "0.75"));
            AssertEscalationsMigrated(root, original, config, log, 3, row);
        }

        // Each setting is compared on its own: a changed or unparseable one stays, the old defaults beside it still move.
        private static void TestSchema23CustomisedPayloadSpeedsAreKept(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 23\n\n" +
                "[Payload]\nPush Speed Multiplier = 0.5\nReverse Input Multiplier = 0.600\nUphill Minimum Speed Multiplier = steep\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = PayloadSpeedsRow + " a customised cart speed is kept while an old default beside it moves";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Payload", "Push Speed Multiplier", "0.5"),
                ("Payload", "Reverse Input Multiplier", "0.8"),
                ("Payload", "Uphill Minimum Speed Multiplier", "steep"));
            AssertEscalationsMigrated(root, original, config, log, 1, row);
        }

        // A missing setting binds the new default already, so the migration writes no key the file did not hold.
        private static void TestSchema23MissingPayloadSpeedsAreNotWritten(string root)
        {
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 23\n\n" +
                "[Payload]\nCargo Value = 400\n";
            MigrateEscalationsProfile(root, original, out ConfigFile config, out ManualLogSource log);

            const string row = PayloadSpeedsRow + " a profile without the cart speed settings gets no new keys";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Payload", "Cargo Value", "400"));
            AssertEscalationsMigrated(root, original, config, log, 0, row);
        }

        private static void TestCurrentSchemaPayloadSpeedsAreLeftUntouched(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                $"[00 - Migration]\nConfigSchemaVersion = {CurrentSchemaValue}\n\n" +
                "[Payload]\nPush Speed Multiplier = 0.45\nReverse Input Multiplier = 0.6\nUphill Minimum Speed Multiplier = 0.55\n");
            string before = Sha256(Target(root));

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            const string row = PayloadSpeedsRow + " a current-schema profile keeps the old cart speeds it chose";
            Assert(before == Sha256(Target(root)), row + ": the profile was rewritten.");
            Assert(config.ReloadCount == 0, row + ": the profile must not reload.");
            Assert(BackupCount(root) == 0, row + ": the profile must not write a backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the profile logged a problem.");
        }

        // The harness cannot run the bootstrap, so the defaults it binds are pinned through the constants both the
        // binding and the migration read, and a fresh config gets the stamp alone.
        private static void TestFreshConfigGetsThePayloadSpeedDefaults(string root)
        {
            const string row = PayloadSpeedsRow + " a fresh config gets the stamp alone and the code defaults are the new cart speeds";
            Assert(PayloadCartMotionMath.DefaultPushSpeedMultiplier == 0.65f
                && PayloadCartMotionMath.DefaultReverseInputMultiplier == 0.8f
                && PayloadCartMotionMath.DefaultUphillMinimumSpeedMultiplier == 0.75f,
                row + ": the cart speed defaults are not 0.65 / 0.8 / 0.75.");

            MigrateEscalationsProfile(root, string.Empty, out ConfigFile config, out ManualLogSource log);
            AssertEntries(Target(root), ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the stamp warned or failed.");
            Assert(config.ReloadCount == 1, row + ": the stamp must reload exactly once.");
            AssertContains(log.Infos[0], "converted=0, removed=0.");
        }
    }
}
