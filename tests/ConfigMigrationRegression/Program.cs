using System;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.ShipSystems.Takeover;
using Y4NGZCompany.Core;
using Y4NGZCore.Diagnostics;
using Y4NGZUI;
using static Checks;

namespace Y4NGZCompany
{
    internal static partial class Program
    {
        private static int Main(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "Y4NGZCompany-MigrationTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                TestSchema16ProfileKeepsLivePlainSections(Path.Combine(root, "schema16-plain-profile"));
                TestRepeatRunIsStable(Path.Combine(root, "schema16-plain-profile"));
                TestSchema17RetiresDecisionCore(Path.Combine(root, "schema17-decision-core"));
                TestSchema17ProfileDropsOnlyRetiredKeys(Path.Combine(root, "schema17-retired-keys"));
                TestSchema18ProfileDropsWhistleblowerModelToggle(Path.Combine(root, "schema18-whistleblower-model"));
                TestCurrentSchemaProfileIsLeftUntouched(Path.Combine(root, "current-schema-untouched"));
                TestSchema20EffectSettings(Path.Combine(root, "schema20-effects"));
                TestSchema20ProfileDropsTheFiveRetiredKeys(Path.Combine(root, "schema20-retired-keys"));
                TestCurrentSchemaRepeatRunIsStable(Path.Combine(root, "schema20-retired-keys"));
                TestCurrentSchemaEffectStringsAreByteStable(Path.Combine(root, "current-schema-effect-strings"));
                TestSchema21ProfileDropsTheReportHudKey(Path.Combine(root, "schema21-report-hud"));
                TestCurrentSchemaRepeatRunIsStable(Path.Combine(root, "schema21-report-hud"));
                TestBelowFloorProfileResetsContractedSections(Path.Combine(root, "below-floor"));
                TestBelowFloorProfileLosesCompanyStashLoot(Path.Combine(root, "below-floor-stash-loot"));
                TestFreshInstallGetsStampOnly(Path.Combine(root, "fresh-install"));
                TestSchema22EscalationsAtOldDefaultsTakeTheNewOnes(Path.Combine(root, "escalations-old-defaults"));
                TestSchema22EscalationsWithAChangedWeightKeepEveryWeight(Path.Combine(root, "escalations-changed-weight"));
                TestSchema22EscalationsMissingWeightsAreNotWritten(Path.Combine(root, "escalations-missing-weights"));
                TestCurrentSchemaEscalationsAreLeftUntouched(Path.Combine(root, "escalations-current"));
                TestFreshConfigGetsStampOnlyAndTheNewDefaultsHold(Path.Combine(root, "escalations-fresh"));
                TestSchema23PayloadSpeedsAtOldDefaultsTakeTheNewOnes(Path.Combine(root, "payload-speeds-old-defaults"));
                TestSchema23CustomisedPayloadSpeedsAreKept(Path.Combine(root, "payload-speeds-customised"));
                TestSchema23MissingPayloadSpeedsAreNotWritten(Path.Combine(root, "payload-speeds-missing"));
                TestCurrentSchemaPayloadSpeedsAreLeftUntouched(Path.Combine(root, "payload-speeds-current"));
                TestFreshConfigGetsThePayloadSpeedDefaults(Path.Combine(root, "payload-speeds-fresh"));
                TestReloadFailureCannotEscape(Path.Combine(root, "failure"));
                TestTakeoverPublishedConfigLosesOnlyTheRetiredKeys(Path.Combine(root, "takeover-published"));
                TestTakeoverUnstampedNumberedFileKeepsItsOrphans(Path.Combine(root, "takeover-numbered"));
                TestTakeoverSchema1StampsAFreshConfig(Path.Combine(root, "714-takeover-fresh"));
                TestTakeoverSchema2RenamesPlainKeys(Path.Combine(root, "861-takeover-v2"));
                TestTakeoverSchema2LeavesCurrentNamesAlone(Path.Combine(root, "861-takeover-current"));
                TestTakeoverSchema3PrunesBothRetiredKeys(Path.Combine(root, "takeover-v2-both"));
                TestTakeoverSchema3StampsAV2FileWithoutRetiredKeys(Path.Combine(root, "takeover-v2-neither"));
                TestTakeoverSchema1DumpKeyGoesAfterTheRenames(Path.Combine(root, "takeover-v1-dump"));
                TestTakeoverSchema3RepeatRunIsStable(Path.Combine(root, "takeover-v2-both"));
                TestTakeoverFreshInstallGetsStampOnly(Path.Combine(root, "takeover-fresh-install"));
                TestTakeoverSchemaV4_EnableTrueTakeoverTrue_BecomesTakeoverAndRewards(Path.Combine(root, "takeover-v4-tt"));
                TestTakeoverSchemaV4_EnableTrueTakeoverFalse_BecomesRewardsOnly(Path.Combine(root, "takeover-v4-tf"));
                TestTakeoverSchemaV4_EnableFalseTakeoverTrue_BecomesTakeoverOnly(Path.Combine(root, "takeover-v4-ft"));
                TestTakeoverSchemaV4_EnableFalseTakeoverFalse_BecomesTakeoverOnly(Path.Combine(root, "takeover-v4-ff"));
                TestTakeoverSchemaV4_MissingOrUnparseableSwitchCountsAsTrue(Path.Combine(root, "takeover-v4-fallback"));
                TestTakeoverSchemaV4_ExistingModeIsKeptAndOldKeysGo(Path.Combine(root, "takeover-v4-mode-kept"));
                TestTakeoverSchemaV4_OldRewardDefaultsBecomeTheNewOnes(Path.Combine(root, "takeover-v4-rewards-old"));
                TestTakeoverSchemaV4_CustomCreditsKeepTheOldTokenDefault(Path.Combine(root, "takeover-v4-rewards-credits"));
                TestTakeoverSchemaV4_ZeroTokensZeroCreditsStayAsWritten(Path.Combine(root, "takeover-v4-rewards-zero"));
                TestTakeoverSchemaV4_LoneTokensKeyIsNotChanged(Path.Combine(root, "takeover-v4-rewards-lone"));
                TestTakeoverSchemaV4_Released100File_ReachesTheCurrentLayout(Path.Combine(root, "takeover-v4-released-100"));
                TestTakeoverSchemaV4_Released101File_ReachesTheCurrentLayout(Path.Combine(root, "takeover-v4-released-101"));
                TestTakeoverSchemaV4_Released110File_ReachesTheCurrentLayout(Path.Combine(root, "takeover-v4-released-110"));
                TestTakeoverSchemaV4_EnableFalseBlanksDialogue(Path.Combine(root, "takeover-v4-blank-dialogue"));
                TestTakeoverSchemaV4_EnableFalseBlanksDialogueFile(Path.Combine(root, "takeover-v4-blank-dialoguefile"));
                TestTakeoverSchemaV4_EnableFalseBlanksMedia(Path.Combine(root, "takeover-v4-blank-media"));
                TestTakeoverSchemaV4_ExistingModeKeepsDialogueAndMedia(Path.Combine(root, "takeover-v4-mode-keeps-presentation"));
                TestConfigValuesFileReadsTheTakeoverParserShape(Path.Combine(root, "values-file-read"));
                TestConfigValuesFileStampsAndReplacesWithABackup(Path.Combine(root, "values-file-write"));
                TestCompanyMigrationTreatsASemicolonLineAsAComment(Path.Combine(root, "d6-semicolon"));
                AssertCompanyMigrationDropsTheKeysUnderAnIncompleteHeader(Path.Combine(root, "d6-header-equals"), "[x=y");
                AssertCompanyMigrationDropsTheKeysUnderAnIncompleteHeader(Path.Combine(root, "d6-header-note"), "[Survey] # note");
                AssertCompanyMigrationDropsTheKeysUnderAnIncompleteHeader(Path.Combine(root, "d6-header-unclosed"), "[Survey");
                TestCompanyMigrationKeepsAnEmptySectionName(Path.Combine(root, "d6-empty-section"));
                TestCompanyMigrationReadsTheSchemaNumberInInvariantCulture(Path.Combine(root, "d6-schema-culture"));
                TestCompanyMigrationStampsTheBackupInInvariantCulture(Path.Combine(root, "d6-backup-culture"));
                TestCompanyMigrationWritesAConfigPathWithNoFolder(Path.Combine(root, "d6-no-folder"));
                TestBloodFX118DefaultFileMovesEverySetting(Path.Combine(root, "bloodfx-118-defaults"));
                TestBloodFXGoreDeathsFollowsTheOldGibValues(Path.Combine(root, "bloodfx-gore-deaths"));
                TestBloodFXImportsTheCompanySectionOnce(Path.Combine(root, "bloodfx-company-import"));
                TestBloodFXFreshInstallGetsStampOnly(Path.Combine(root, "bloodfx-fresh"));
                TestBloodFXNewNameAndGoreDeathsWin(Path.Combine(root, "bloodfx-new-wins"));
                TestBloodFXUnknownKeysGoOnceAndV1IsLeftAlone(Path.Combine(root, "bloodfx-unknown"));
                TestBloodFXMigrateSafelyNeverThrows(Path.Combine(root, "bloodfx-failure"));
                TestHudThemeMigrationTrueMapsToVanilla(Path.Combine(root, "1523-hud-theme-true"));
                TestHudThemeMigrationFalseMapsToVanilla(Path.Combine(root, "1523-hud-theme-false"));
                TestHudThemeMigrationFalseKeepsTheColourPreset(Path.Combine(root, "1523-hud-theme-false-preset"));
                TestHudThemeMigrationKeepsAnExistingHudTheme(Path.Combine(root, "1523-hud-theme-both"));
                TestHudThemeMigrationLeavesAFileWithoutTheOldKeyAlone(Path.Combine(root, "1523-hud-theme-none"));
                TestHudThemeMigrationIsIdempotent(Path.Combine(root, "1523-hud-theme-twice"));
                TestHudThemeMigrationMapsAnUnparseableValueToVanilla(Path.Combine(root, "1523-hud-theme-junk"));
                TestHudThemeMigrationIgnoresTheRetiredDeveloperKey(Path.Combine(root, "1523-hud-theme-developer"));
                TestSavedHudThemesWithoutAnOldKeyAreUntouched(Path.Combine(root, "v1-m3"));
                TestRetiredHudThemeNamesAreNotRewritten(Path.Combine(root, "r2-retired-themes"));
                TestHudThemeMigrationIgnoresAMissingFileAndAMissingSection(Path.Combine(root, "1523-hud-theme-missing"));
                TestHudThemeMigrationUsesTheLastDuplicateOldKey(Path.Combine(root, "1523-hud-theme-duplicate"));
                TestHudThemeMigrationRetiresDefaultPreset(Path.Combine(root, "1523-preset-default"));
                TestHudThemeMigrationMapsLegacyRecoloringOffToVanilla(Path.Combine(root, "1523-preset-off"));
                TestV2ColorThemeMigrationTable(Path.Combine(root, "1523-v2-table"));
                TestHudThemeMigrationUsesLastDuplicatePresetEntries(Path.Combine(root, "1523-preset-duplicates"));
                TestS1OrangePresetMigratesToVanilla(Path.Combine(root, "1523-s1-orange"));
                TestStationHudCctvSavedFalseCarriesOver();
                TestStationHudCctvSavedTrueCarriesNothing();
                TestStationHudMissingCctvKeyAppliesTheDefault(Path.Combine(root, "1523-station-missing"));
                TestStationHudLegacyVisibilitySectionIsLeftAlone();
                TestStationHudExistingChoiceWins();
                TestStationHudMigrationIsIdempotent();
                TestStationHudMigrationKeepsOtherEntriesAndLineEndings();
                TestStationHudMigrateSafelyNeverWritesTheCctvCfg(Path.Combine(root, "1523-station-readonly"));
                TestStationHudMigrateSafelyReloadsOnceAndLeavesTheCarriedFalse(Path.Combine(root, "1523-station-reload"));
                TestStationHudNoUiCfgYetStillCarries(Path.Combine(root, "1523-station-nocfg"));
                TestStationHudMigrateSafelyNeverThrows(Path.Combine(root, "1523-station-throws"));
                TestCctvOrphanLineIsRemovedByItsOwnMigration(Path.Combine(root, "1523-station-cctv-orphan"));
                TestUiSectionFullChainCarriesEveryValue(Path.Combine(root, "1523-s3-chain"));
                TestUiSectionOrangeWithRecolorOffBecomesVanillaTheme();
                TestUiSectionDestinationValueWins();
                TestUiSectionSignalAndMintPassTheChainUntouched();
                TestUiSectionLastDuplicateWinsAndCommentsTravel();
                TestUiSectionPlayerHudKeepsOnlyPlanetInformation();
                TestUiSectionRewriteIsIdempotentAndKeepsCrlf();
                TestUiSectionMissingOrEmptyConfigWritesNothing(Path.Combine(root, "1523-s3-missing"));
                TestUiSectionMigrateSafelyReloadsOnceAndNeverThrows(Path.Combine(root, "1523-s3-safely"));
                TestUiSectionMigratedFileBindsEveryCarriedValue(Path.Combine(root, "1523-s3-bind"));
                TestUiSectionSeedGuard();
                TestRetiredUiKeysGoWithTheirCommentBlocks();
                TestRetiredUiKeysMigrateSafelyAndTheMergedKeyBindsTrue(Path.Combine(root, "1954-s2-retired-safely"));
                TestSplitAssemblyDiagnostics();
                if (args.Length > 0)
                    TestProfileCopy(Path.Combine(root, "profile-copy"), args[0]);
                Console.WriteLine("Config migration regression tests passed.");
                return 0;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        /// <summary>
        /// A v16 profile already uses plain sections, so unrelated live values survive
        /// retirement filters unchanged. v20 converts only the old reward/penalty table to
        /// effect lists. [Defuse] must go while [Defusal] (LGU's contract) stays, and no other
        /// settings may appear beyond the schema stamp and converted effect keys.
        /// </summary>
        private static void TestSchema16ProfileKeepsLivePlainSections(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 16\nLegacySourceFingerprint = prior\n\n" +
                "[Contracts]\n" +
                "Moon Contract Weights = Titan:Payload=8\n" +
                "No Contract Weight = 4\n" +
                "Reward And Penalty Percent By Risk = D=10,C=15,B=20,A=25,S=30\n\n" +
                "[Shadow Raid]\n" +
                "Selection Weight = 2\n" +
                "Moon Allow List = Titan, Artifice\n\n" +
                "[Diagnostics]\n" +
                "Defuse Debug Logging = true\n" +
                "Path LOS Caller Capture Seconds = 30\n" +
                "Blacksite Detail Capture Seconds = 12\n" +
                "Performance Timing Logging = true\n\n" +
                "[Escalations]\n" +
                "Blacksite Decision Core = Brain\n" +
                "Blacksite Retrieval Soldier Count = 9\n" +
                "Stranger Enabled = false\n\n" +
                "[Survey]\n" +
                "Held Position Offset (tuning) = 0.1, 0.2, 0.3\n" +
                "Held Rotation Offset (tuning) = 0, 90, 0\n" +
                "Selection Weight = 3\n" +
                "Moon Deny List = Titan\n\n" +
                "[Defuse]\n" +
                "Prefer LGU Defuse = false\n" +
                "Selection Weight = 7\n" +
                "Explosion Radius Meters = 6\n\n" +
                "[Defusal]\n" +
                "Selection Weight = 5\n\n" +
                "[06 - UI Theme]\n" +
                "Color Theme = Blue\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "Moon Contract Weights", "Titan:Payload=8"),
                ("Contracts", "No Contract Weight", "4"),
                ("Contracts", "Reward Effects By Risk", "D=quota_percent:10;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:30"),
                ("Contracts", "Penalty Effects By Risk", "D=quota_percent:10;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:30"),
                ("Shadow Raid", "Selection Weight", "2"),
                ("Shadow Raid", "Moon Allow List", "Titan, Artifice"),
                ("Diagnostics", "Performance Timing Logging", "true"),
                ("Escalations", "Blacksite Retrieval Soldier Count", "9"),
                ("Escalations", "Stranger Enabled", "false"),
                ("Survey", "Selection Weight", "3"),
                ("Survey", "Moon Deny List", "Titan"),
                ("Defusal", "Selection Weight", "5"),
                ("06 - UI Theme", "Color Theme", "Blue"));
            Assert(log.Warnings.Count == 0, "A v16 profile is at the floor and must not warn.");
            Assert(log.Errors.Count == 0, "Schema-v16 migration emitted an error.");
            Assert(config.ReloadCount == 1, "Successful migration should reload exactly once.");
            Assert(BackupCount(root) == 1, "Schema-v16 migration did not write exactly one backup.");
        }

        private static void TestRepeatRunIsStable(string root)
        {
            Paths.ConfigPath = root;
            string before = Sha256(Target(root));
            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
            string after = Sha256(Target(root));
            Assert(before == after, "Second run rewrote a completed schema.");
            Assert(config.ReloadCount == 0, "Second run should not reload an unchanged config.");
            Assert(BackupCount(root) == 1, "Second run wrote another backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, "Second run logged a warning or an error.");
        }

        /// <summary>
        /// Schema v17: the Blacksite decision core key is RETIRED.
        ///
        /// The key was added additively inside v16, so every profile that has ever seen it is
        /// already at v16 and MigrateConfig's early return at
        /// `previousSchemaVersion >= CurrentSchemaVersion` would never look at it again. The v17
        /// step is what drops it, and this test proves the step drops THAT key and nothing else
        /// in [Escalations]. The same run also applies the v18 filter, which retires nothing in
        /// this profile.
        /// </summary>
        private static void TestSchema17RetiresDecisionCore(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 16\nLegacySourceFingerprint = prior\n\n" +
                "[Escalations]\n" +
                "Blacksite Decision Core = Brain\n" +
                "Blacksite Retrieval Soldier Count = 9\n" +
                "Stranger Enabled = false\n\n" +
                "[Quota]\nStarting Quota = 321\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));

            // The profile is re-stamped at the current schema, which is the whole reason a v16
            // profile is looked at again at all.
            AssertContains(result, CurrentSchemaLine);

            // The one key this schema retires, gone by key AND by its persisted value - a profile
            // that had selected the Brain path must not keep a line naming a core that is now the
            // only one, and a profile that had Legacy must not keep a line naming a path that no
            // longer exists.
            AssertDoesNotContain(result, "Blacksite Decision Core");
            AssertDoesNotContain(result, "Decision Core");

            // And nothing else in the section moved: the section itself, a Blacksite value beside
            // the retired one, and an unrelated escalation all survive with their values.
            AssertContains(result, "[Escalations]");
            AssertContains(result, "Blacksite Retrieval Soldier Count = 9");
            AssertContains(result, "Stranger Enabled = false");
            AssertContains(result, "[Quota]");
            AssertContains(result, "Starting Quota = 321");

            // One .bak, written by the one migration the bump forces.
            Assert(Directory.GetFiles(root,
                $"com.y4ngz.company.cfg.pre-schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion}-*.bak").Length == 1,
                "Schema-v17 migration did not write exactly one backup.");

            // Idempotent: the second run is the early return, byte-identical and no reload.
            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v17 decision-core retirement was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v17 repeat should not reload config.");
        }
        private static void TestReloadFailureCannotEscape(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Path.Combine(root, "com.lawson.lethalcctv.cfg"),
                "[Phase 1.8 Room-Aware Placement]\nGate A Diagnostic Only = true\n");
            var config = new ConfigFile { ThrowOnReload = true };
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
            Assert(log.Errors.Count == 1, "Reload failure was not contained and logged.");
        }

        /// <summary>
        /// Schema v18 on a v17 profile: the v18 table drops exactly the keys whose code was
        /// deleted. [Defuse] goes as a whole section while [Defusal], LGU's different contract whose
        /// name shares the prefix, stays; the retired keys go from [Diagnostics] and [Survey] while
        /// their neighbours stay; and a v17 profile is above the floor, so nothing warns.
        /// </summary>
        private static void TestSchema17ProfileDropsOnlyRetiredKeys(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 17\nLegacySourceFingerprint = prior\n\n" +
                "[Defuse]\nEnabled = false\nPrefer LGU Defuse = true\nInteract Distance Meters = 3\n\n" +
                "[Defusal]\nEnabled = false\nSelection Weight = 6\n\n" +
                "[Diagnostics]\n" +
                "Defuse Debug Logging = true\n" +
                "Path LOS Caller Capture Seconds = 5\n" +
                "Blacksite Detail Capture Seconds = 8\n" +
                "Performance Timing Logging = true\n\n" +
                "[Survey]\n" +
                "Held Position Offset (tuning) = 1, 2, 3\n" +
                "Held Rotation Offset (tuning) = 4, 5, 6\n" +
                "Unlock After Completed Quotas = 2\n\n" +
                "[Contracts]\nSuppress LGU Contract Shop = false\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Defusal", "Enabled", "false"),
                ("Defusal", "Selection Weight", "6"),
                ("Diagnostics", "Performance Timing Logging", "true"),
                ("Survey", "Unlock After Completed Quotas", "2"),
                ("Contracts", "Suppress LGU Contract Shop", "false"));
            Assert(log.Warnings.Count == 0, "A v17 profile is above the floor and must not warn.");
            Assert(log.Errors.Count == 0, "Schema-v17 migration emitted an error.");
            Assert(config.ReloadCount == 1, "Successful migration should reload exactly once.");
            Assert(BackupCount(root) == 1, "Schema-v17 migration did not write exactly one backup.");
        }

        /// <summary>
        /// Schema v19 on a v18 profile: schema 18 shipped to playtest profiles, so the
        /// Whistleblower model toggle is retired by the v19 table. The toggle goes by key while its
        /// [Whistleblower] neighbour keeps its saved value, and a v18 profile is above the floor, so
        /// nothing warns.
        /// </summary>
        private static void TestSchema18ProfileDropsWhistleblowerModelToggle(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 18\n\n" +
                "[Whistleblower]\nUse Vanilla-Friendly Model = false\nFlee Distance Tiles = 9\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Whistleblower", "Flee Distance Tiles", "9"));
            Assert(log.Warnings.Count == 0, "A v18 profile is above the floor and must not warn.");
            Assert(log.Errors.Count == 0, "Schema-v19 migration emitted an error.");
            Assert(config.ReloadCount == 1, "Successful migration should reload exactly once.");
            Assert(BackupCount(root) == 1, "Schema-v19 migration did not write exactly one backup.");
        }

        /// <summary>
        /// A profile already at the current schema never runs a filter again: even a retired key a
        /// player re-added by hand stays, with no backup, no reload and the same bytes.
        /// </summary>
        private static void TestCurrentSchemaProfileIsLeftUntouched(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = " + CurrentSchemaValue + "\n\n" +
                "[Contracts]\nReward And Penalty Percent By Risk = D=99\nReward Effects By Risk = none\n\n" +
                "[Company Stash Loot]\nExtra Loot Rolls = 5\n\n" +
                "[HUD]\nHide HUD During Performance Report = false\n\n" +
                "[Whistleblower]\nUse Vanilla-Friendly Model = false\nFlee Distance Tiles = 9\nReward Percent Override = 90\n");
            string before = Sha256(Target(root));

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            const string row = "[1702-S2b-A-migration-current] The current schema is byte-stable even with manually reintroduced retired keys";
            Assert(before == Sha256(Target(root)), row + ": the profile was rewritten.");
            Assert(config.ReloadCount == 0, row + ": the profile must not reload.");
            Assert(BackupCount(root) == 0, row + ": the profile must not write a backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the profile logged a problem.");
        }

        /// <summary>
        /// The v22 table drops [HUD] Hide HUD During Performance Report from a schema-21 profile, a saved false
        /// included: the report follows Y4NGZUI's merged Hide HUD key, which is not seeded from it. Every other
        /// [HUD] key keeps its value.
        /// </summary>
        private static void TestSchema21ProfileDropsTheReportHudKey(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 21\n\n" +
                "[Contracts]\nReward Effects By Risk = D=quota_percent:10\n\n" +
                "[HUD]\nHide HUD During Performance Report = false\nContract Card = Never\nReport Speed = 0.8\n";
            File.WriteAllText(Target(root), original);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            const string row = "[1954-S2-migration-v22] a schema-21 profile loses the report HUD key and keeps every other value";
            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "Reward Effects By Risk", "D=quota_percent:10"),
                ("HUD", "Contract Card", "Never"),
                ("HUD", "Report Speed", "0.8"));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the migration warned or failed.");
            Assert(config.ReloadCount == 1, row + ": the migration must reload exactly once.");
            string[] backups = Directory.GetFiles(root, BackupPattern);
            Assert(backups.Length == 1 && File.ReadAllText(backups[0]) == original,
                row + ": the migration must write one byte-exact backup.");
        }

        /// <summary>
        /// The v21 table drops exactly five keys from a schema-20 profile: both [Company Stash Loot]
        /// entries, the Blacksite soldier model toggle, the input watchdog switch and the dungeon
        /// size cap. Every live key in the same sections keeps its value, and [Company Stash Loot],
        /// left with no entry, is not written back: the rewritten file has no such header.
        /// </summary>
        private static void TestSchema20ProfileDropsTheFiveRetiredKeys(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            const string original =
                "[00 - Migration]\nConfigSchemaVersion = 20\n\n" +
                "[Contracts]\nMoon Contract Weights = Titan:Payload=8\nReward Effects By Risk = D=quota_percent:10\n\n" +
                "[Company Stash Loot]\nExtra Loot Rolls = 5\nLoot Items = Shotgun:3,Kitchen knife:2\n\n" +
                "[Escalations]\n" +
                "Blacksite Retrieval Use Vanilla-Friendly Model = false\n" +
                "Blacksite Retrieval Soldier Count = 9\n" +
                "Stranger Enabled = false\n\n" +
                "[Diagnostics]\n" +
                "Local Input State Watchdog Enabled = false\n" +
                "Dungeon Size Soft Cap = 2\n" +
                "Performance Timing Logging = true\n\n" +
                "[Whistleblower]\nUse Vanilla-Friendly Model = false\n";
            File.WriteAllText(Target(root), original);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("Contracts", "Moon Contract Weights", "Titan:Payload=8"),
                ("Contracts", "Reward Effects By Risk", "D=quota_percent:10"),
                ("Escalations", "Blacksite Retrieval Soldier Count", "9"),
                ("Escalations", "Stranger Enabled", "false"),
                ("Diagnostics", "Performance Timing Logging", "true"),
                ("Whistleblower", "Use Vanilla-Friendly Model", "false"));
            string result = File.ReadAllText(Target(root));
            AssertDoesNotContain(result, "Company Stash Loot");
            Assert(log.Warnings.Count == 0, "A v20 profile is above the floor and must not warn.");
            Assert(log.Errors.Count == 0, "Schema-v21 migration emitted an error.");
            Assert(config.ReloadCount == 1, "Successful migration should reload exactly once.");
            string[] backups = Directory.GetFiles(root, BackupPattern);
            Assert(backups.Length == 1 && File.ReadAllText(backups[0]) == original,
                "Schema-v21 migration did not write one byte-exact backup.");
        }

        private static void TestCurrentSchemaRepeatRunIsStable(string root)
        {
            Paths.ConfigPath = root;
            string before = Sha256(Target(root));
            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
            Assert(before == Sha256(Target(root)), "Second run rewrote a migrated current-schema profile.");
            Assert(config.ReloadCount == 0, "Second run should not reload a migrated current-schema profile.");
            Assert(BackupCount(root) == 1, "Second run wrote another backup.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, "Second run logged a warning or an error.");
        }

        private static void TestSchema20EffectSettings(string root)
        {
            CheckEffectMigration(Path.Combine(root, "shared"),
                "[1702-S2b-A-migration-shared] Legacy table order, separators, tier recognition and clamping survive",
                "[Contracts]\nReward And Penalty Percent By Risk = D=0,C=15;B=20,A=25,s=130,D=-2,tier b=21,X=8,bad\n",
                ("Contracts", "Reward Effects By Risk", "D=none;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:100;D=none;B=quota_percent:21"),
                ("Contracts", "Penalty Effects By Risk", "D=none;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:100;D=none;B=quota_percent:21"));

            CheckEffectMigration(Path.Combine(root, "garbage"),
                "[1702-S2b-A-migration-garbage] A present legacy table with no valid pair retains the 25 percent fallback",
                "[Contracts]\nReward And Penalty Percent By Risk = nonsense,X=9,D=lots\n",
                ("Contracts", "Reward Effects By Risk", "quota_percent:25"),
                ("Contracts", "Penalty Effects By Risk", "quota_percent:25"));

            CheckEffectMigration(Path.Combine(root, "absent"),
                "[1702-S2b-A-migration-absent] A missing legacy table does not manufacture new effect settings",
                "[Contracts]\nNo Contract Weight = 4\n\n[Foreign]\nUnrelated = keep\n",
                ("Contracts", "No Contract Weight", "4"), ("Foreign", "Unrelated", "keep"));

            CheckEffectMigration(Path.Combine(root, "overrides"),
                "[1702-S2b-A-migration-overrides] Positive, zero and inherited overrides migrate across sections",
                "[Survey]\nReward Percent Override = 33\nFailure Penalty Percent Override = 0\nSelection Weight = 4\n\n" +
                "[Payload]\nReward Percent Override = -1\nFailure Penalty Percent Override = nonsense\n\n" +
                "[Foreign]\nReward Percent Override = 140\nFailure Penalty Percent Override = -20\nUnrelated = keep\n",
                ("Survey", "Reward Effects Override", "quota_percent:33"),
                ("Survey", "Penalty Effects Override", "none"), ("Survey", "Selection Weight", "4"),
                ("Foreign", "Reward Effects Override", "quota_percent:100"), ("Foreign", "Unrelated", "keep"));

            CheckEffectMigration(Path.Combine(root, "existing"),
                "[1702-S2b-A-migration-existing] Explicit new effect settings always win over retired percentages",
                "[Contracts]\nReward And Penalty Percent By Risk = D=90\nReward Effects By Risk = none\nPenalty Effects By Risk = credits:12\n\n" +
                "[Survey]\nReward Percent Override = 80\nFailure Penalty Percent Override = 70\nReward Effects Override = credits:9\nPenalty Effects Override = \n",
                ("Contracts", "Reward Effects By Risk", "none"), ("Contracts", "Penalty Effects By Risk", "credits:12"),
                ("Survey", "Reward Effects Override", "credits:9"), ("Survey", "Penalty Effects Override", ""));

            CheckEffectMigration(Path.Combine(root, "one-existing"),
                "[1702-S2b-A-migration-partial] Existing reward settings do not prevent migration of missing penalty settings",
                "[Contracts]\nReward And Penalty Percent By Risk = D=10\nReward Effects By Risk = credits:9\n",
                ("Contracts", "Reward Effects By Risk", "credits:9"), ("Contracts", "Penalty Effects By Risk", "D=quota_percent:10"));
        }

        private static void CheckEffectMigration(string root, string row, string settings,
            params (string Section, string Key, string Value)[] expected)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string original = "[00 - Migration]\nConfigSchemaVersion = 19\n\n" + settings;
            File.WriteAllText(Target(root), original);
            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            var actual = ReadEntries(Target(root));
            Assert(actual.TryGetValue(("00 - Migration", "ConfigSchemaVersion"), out string schema) && schema == CurrentSchemaValue,
                row + $": the migrated profile must be stamped schema {CurrentSchemaValue}.");
            actual.Remove(("00 - Migration", "ConfigSchemaVersion"));
            foreach ((string section, string key, string value) in expected)
            {
                Assert(actual.TryGetValue((section, key), out string found) && found == value,
                    row + $": [{section}] {key} was not preserved or converted correctly.");
                actual.Remove((section, key));
            }
            Assert(actual.Count == 0, row + ": obsolete keys survived or unexpected settings were added.");
            Assert(log.Errors.Count == 0 && log.Warnings.Count == 0, row + ": migration logged a problem.");
            Assert(config.ReloadCount == 1, row + ": migration must reload exactly once.");
            string[] backups = Directory.GetFiles(root, BackupPattern);
            Assert(backups.Length == 1 && File.ReadAllText(backups[0]) == original,
                row + ": one byte-exact pre-migration backup is required.");

            string migrated = Sha256(Target(root));
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
            Assert(Sha256(Target(root)) == migrated && config.ReloadCount == 1 && BackupCount(root) == 1,
                "[1702-S2b-A-migration-repeat] A migrated effect profile must not be rewritten, reloaded or backed up again.");
        }

        /// <summary>
        /// v16 is the floor. An older profile is not migrated: every entry in a section Contracted
        /// binds goes, bound or not, so those settings come back at their defaults, with exactly
        /// one warning that names a backup of the original. Every other entry stays
        /// byte-for-value, because the sibling plugins import their settings from this file once
        /// and gate that on their own files, not on this schema. Runs on a v10 profile and on an
        /// unversioned (v0) one, the two shapes an old profile can have.
        /// </summary>
        private static void TestBelowFloorProfileResetsContractedSections(string root)
        {
            var variants = new (string Name, string Header, int Schema)[]
            {
                ("schema10", "[00 - Migration]\nConfigSchemaVersion = 10\nLegacySourceFingerprint = prior\n\n", 10),
                ("unversioned", string.Empty, 0),
            };
            foreach ((string name, string header, int schema) in variants)
            {
                string dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                Paths.ConfigPath = dir;
                string original = header +
                    // Contracted's: sections the current build binds.
                    "[Contracts]\nDefaultContractWeights = None=4,Payload=6\n\n" +
                    "[Escalations]\nBlacksite Retrieval Soldier Count = 9\n\n" +
                    "[Diagnostics]\nInterior Injection Verbose = 1\n" +
                    // A key Contracted does not bind, inside a section it does: it goes with it.
                    "Verbose Logging = true\n\n" +
                    // The sibling importers' sources: BloodFX, Y4NGZUI and LethalCCTV (a numbered
                    // and a plain spelling), then the monolith's [Settings], which Contracted does not bind.
                    "[08 - Blood FX]\nEnabled = false\n\n" +
                    "[06 - UI Theme]\nColor Theme = Blue\n\n" +
                    "[81 - CCTV - Camera Selection]\nCamera Budget Cap = 24\n\n" +
                    "[StashLoot]\nExtra Ammo Rolls = 4\n\n" +
                    "[Settings]\nTakeover Duration = 37\n";
                File.WriteAllText(Target(dir), original);

                var config = new ConfigFile();
                var log = new ManualLogSource();
                Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

                AssertEntries(Target(dir),
                    ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                    ("08 - Blood FX", "Enabled", "false"),
                    ("06 - UI Theme", "Color Theme", "Blue"),
                    ("81 - CCTV - Camera Selection", "Camera Budget Cap", "24"),
                    ("StashLoot", "Extra Ammo Rolls", "4"),
                    ("Settings", "Takeover Duration", "37"));

                string[] backups = Directory.GetFiles(dir, BackupPattern);
                Assert(backups.Length == 1, name + ": expected exactly one backup.");
                Assert(File.ReadAllText(backups[0]) == original, name + ": the backup is not the original file.");
                Assert(log.Warnings.Count == 1, $"{name}: expected exactly one warning, got {log.Warnings.Count}.");
                AssertContains(log.Warnings[0], $"schema v{schema} is older than v16");
                AssertContains(log.Warnings[0], "Backup: " + backups[0]);
                Assert(log.Errors.Count == 0, name + ": below-floor reset emitted an error.");
                Assert(config.ReloadCount == 1, name + ": below-floor reset should reload exactly once.");

                // Stamped, so the next launch is a byte-identical no-op that does not warn again.
                string before = Sha256(Target(dir));
                var repeatConfig = new ConfigFile();
                var repeatLog = new ManualLogSource();
                Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, repeatLog);
                Assert(before == Sha256(Target(dir)), name + ": second run rewrote a reset profile.");
                Assert(repeatConfig.ReloadCount == 0, name + ": second run should not reload.");
                Assert(repeatLog.Warnings.Count == 0, name + ": second run warned again.");
            }
        }

        /// <summary>
        /// A profile below the floor loses every [Company Stash Loot] entry, bound or not, while the
        /// sibling importer's [StashLoot] section beside it stays.
        /// </summary>
        private static void TestBelowFloorProfileLosesCompanyStashLoot(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 10\n\n" +
                "[Company Stash Loot]\nExtra Loot Rolls = 5\nLoot Items = Shotgun:3\nUnbound Entry = x\n\n" +
                "[StashLoot]\nExtra Ammo Rolls = 4\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root),
                ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue),
                ("StashLoot", "Extra Ammo Rolls", "4"));
            AssertDoesNotContain(File.ReadAllText(Target(root)), "Company Stash Loot");
            Assert(log.Warnings.Count == 1, "A below-floor profile must warn exactly once.");
            Assert(log.Errors.Count == 0, "Below-floor stash-loot reset emitted an error.");
        }

        /// <summary>
        /// A fresh install has no file. It gets the schema stamp and nothing else: no warning (there
        /// are no settings to reset), no backup, and no values from a pre-fold plugin's config left
        /// beside it.
        /// </summary>
        private static void TestFreshInstallGetsStampOnly(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Path.Combine(root, "com.lawson.lethalcctv.cfg"),
                "[Phase 1.8 Room-Aware Placement]\nCamera Budget Cap = 24\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            AssertEntries(Target(root), ("00 - Migration", "ConfigSchemaVersion", CurrentSchemaValue));
            Assert(log.Warnings.Count == 0, "A fresh install must not warn.");
            Assert(log.Errors.Count == 0, "Fresh-install stamp emitted an error.");
            Assert(config.ReloadCount == 1, "Fresh-install stamp should reload exactly once.");
            Assert(BackupCount(root) == 0, "A fresh install has no file to back up.");
        }

        /// <summary>
        /// A config the published build wrote: schema v2 plus the import stamp an older build left.
        /// Only the retired key goes, and its emptied section is not written; every other entry
        /// keeps its value and the stamp moves to the current schema.
        /// </summary>
        private static void TestTakeoverPublishedConfigLosesOnlyTheRetiredKeys(string root)
        {
            const string original =
                "[General]\n" +
                "Takeover Duration = 91\n\n" +
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 2\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("General", "Takeover Duration", "91"));
            AssertTakeoverMigratedOnce("takeover-published", root, original, config, log, moved: 0, dropped: 1);
        }

        /// <summary>
        /// An unstamped file from a build that wrote numbered sections. Nothing reads a numbered
        /// section, so each passes through with its values, an old key name included; the plain
        /// sections take the schema v2 renames (the per-monitor toggle was on, so its pool becomes
        /// <c>MediaPerMonitor</c>) and the import stamp goes.
        /// </summary>
        private static void TestTakeoverUnstampedNumberedFileKeepsItsOrphans(string root)
        {
            const string original =
                "## Y4NGZ Monitor Takeover configuration\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n\n" +
                "[70 - Quota Progression - Quota 01]\n" +
                "GrantGroupCredits = 111\n\n" +
                "[71 - Monitor Takeover - Shared]\n" +
                "Takeover Duration = 37\n" +
                "DefaultMediaFile = intro.mp4\n\n" +
                "[Audio]\n" +
                "SoundtrackSource = theme.mp3\n" +
                "SoundtrackMode = Replace\n\n" +
                "[Media]\n" +
                "RandomPerMonitorMedia = true\n" +
                "PerMonitorMediaPool = a.mp4;https://youtu.be/x\n" +
                "MaxConcurrentMediaPlayers = 4\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("70 - Quota Progression - Quota 01", "GrantGroupCredits", "111"),
                ("71 - Monitor Takeover - Shared", "Takeover Duration", "37"),
                ("71 - Monitor Takeover - Shared", "DefaultMediaFile", "intro.mp4"),
                ("Audio", "Soundtrack", "theme.mp3"),
                ("Audio", "SoundtrackMode", "Replace"),
                ("Media", "MediaPerMonitor", "a.mp4;https://youtu.be/x"),
                ("Media", "MaxVideosAtOnce", "4"));
            AssertTakeoverMigratedOnce("takeover-numbered", root, original, config, log, moved: 3, dropped: 2);
        }

        /// <summary>
        /// A v1 plain-section file. Every customized value crosses to its new name and the
        /// old names vanish; per-quota MediaFile becomes Media with an existing Media winning; the
        /// per-monitor toggle that was OFF leaves MediaPerMonitor blank rather than switching the
        /// feature on; the retired Mask Man key is dropped; the second launch is byte-identical.
        /// </summary>
        private static void TestTakeoverSchema2RenamesPlainKeys(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName);
            File.WriteAllText(destination,
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 1\n\n" +
                "[Audio]\n" +
                "AlarmAudioFile = klaxon.ogg\n" +
                "Mumble Volume = 0.3\n" +
                "MumbleAudioFiles = a.wav,b.wav\n" +
                "SoundtrackMode = Mix\n" +
                "SoundtrackSource = theme.mp3\n" +
                "SoundtrackVolume = 0.4\n\n" +
                "[Media]\n" +
                "DefaultMediaFile = intro.mp4\n" +
                "EnableMediaAudio = true\n" +
                "LoopMedia = false\n" +
                "MaxConcurrentMediaPlayers = 5\n" +
                "PerMonitorMediaPool = a.mp4;b.mp4\n" +
                "RandomPerMonitorMedia = false\n" +
                "UseMediaLengthAsDuration = true\n\n" +
                "[Presentation]\n" +
                "Mask Man Tail Buffer = 2\n" +
                "Typewriter Speed = 0.05\n\n" +
                "[Quota 2]\n" +
                "MediaFile = two.png\n" +
                "Media = wins.png\n\n" +
                "[Quota 5]\n" +
                "MediaFile = five.mp4\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(config, log);

            string result = File.ReadAllText(destination);
            Assert(log.Errors.Count == 0, "The takeover schema v2 migration emitted an error.");
            AssertContains(result, TakeoverSchemaLine);

            AssertContains(result, "AlarmFile = klaxon.ogg");
            AssertContains(result, "VoiceVolume = 0.3");
            AssertContains(result, "VoiceFiles = a.wav,b.wav");
            AssertContains(result, "Soundtrack = theme.mp3");
            AssertContains(result, "SoundtrackMode = Mix");
            AssertContains(result, "SoundtrackVolume = 0.4");

            AssertContains(result, "MediaForAllQuotas = intro.mp4");
            AssertContains(result, "PlayVideoSound = true");
            AssertContains(result, "LoopVideo = false");
            AssertContains(result, "MaxVideosAtOnce = 5");
            AssertContains(result, "HoldForWholeVideo = true");
            // The toggle was off: renaming the pool must not turn the feature on.
            AssertContains(result, "MediaPerMonitor = ");
            Assert(!result.Contains("MediaPerMonitor = a.mp4"),
                "A v1 pool behind an OFF toggle was carried into MediaPerMonitor, which would switch per-monitor media on.");
            Assert(log.Infos.Exists(line => line.Contains("MediaPerMonitor is left blank", StringComparison.Ordinal)),
                "Leaving MediaPerMonitor blank must be logged so the author knows where the pool went.");

            AssertContains(result, "Typewriter Speed = 0.05");
            Assert(!result.Contains("Mask Man Tail Buffer"), "The retired Mask Man Tail Buffer key survived schema v2.");

            AssertContains(result, "[Quota 2]");
            AssertContains(result, "Media = wins.png");
            Assert(!result.Contains("two.png"), "An old MediaFile value overwrote an existing Media value.");
            AssertContains(result, "[Quota 5]");
            AssertContains(result, "Media = five.mp4");

            foreach (string retired in new[]
            {
                "AlarmAudioFile", "Mumble Volume", "MumbleAudioFiles", "SoundtrackSource", "DefaultMediaFile",
                "EnableMediaAudio", "LoopMedia", "MaxConcurrentMediaPlayers", "PerMonitorMediaPool",
                "RandomPerMonitorMedia", "UseMediaLengthAsDuration", "MediaFile",
            })
            {
                Assert(!result.Contains(retired + " ="), $"Retired key '{retired}' survived the schema v2 rename.");
            }

            string before = Sha256(destination);
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(destination), "The schema v2 migration was not stable on its second run.");
        }

        /// <summary>
        /// A file already written under the v2 names but not yet stamped (a build that bound
        /// the new names before this migration existed, or a hand-edited file) is stamped and
        /// nothing else: no value moves, nothing is dropped.
        /// </summary>
        private static void TestTakeoverSchema2LeavesCurrentNamesAlone(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName);
            File.WriteAllText(destination,
                "[Audio]\n" +
                "VoiceFiles = x.wav\n" +
                "Soundtrack = s.mp3\n\n" +
                "[Media]\n" +
                "MediaPerMonitor = a.mp4;b.mp4\n" +
                "MediaForAllQuotas = d.mp4\n\n" +
                "[Quota 3]\n" +
                "Media = three.png\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(config, log);

            string result = File.ReadAllText(destination);
            Assert(log.Errors.Count == 0, "Stamping a v2-named takeover config emitted an error.");
            AssertContains(result, TakeoverSchemaLine);
            AssertContains(result, "VoiceFiles = x.wav");
            AssertContains(result, "Soundtrack = s.mp3");
            AssertContains(result, "MediaPerMonitor = a.mp4;b.mp4");
            AssertContains(result, "MediaForAllQuotas = d.mp4");
            AssertContains(result, "Media = three.png");
            Assert(log.Infos.Exists(line => line.Contains("moved=0", StringComparison.Ordinal)
                    && line.Contains("dropped=0", StringComparison.Ordinal)),
                "A file already under the v2 names should have been stamped without moving or dropping anything.");
        }

        /// <summary>
        /// A config already in the plain layout, from a build that predates the schema stamp, gets
        /// the stamp and keeps every value where it is; only the import stamp goes.
        /// </summary>
        private static void TestTakeoverSchema1StampsAFreshConfig(string root)
        {
            const string original =
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n\n" +
                "[General]\n" +
                "Takeover Duration = 21\n\n" +
                "[Quota 4]\n" +
                "GrantGroupCredits = 500\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("General", "Takeover Duration", "21"),
                ("Quota 4", "GrantGroupCredits", "500"));
            AssertTakeoverMigratedOnce("takeover-plain-unstamped", root, original, config, log, moved: 0, dropped: 1);
        }

        /// <summary>
        /// A schema v2 file shaped as BepInEx writes it, with both retired keys. Both go; every other
        /// key keeps its value, including an empty one and one whose value holds '='. BepInEx's
        /// comments are not carried: it writes them back on its next save.
        /// </summary>
        private static void TestTakeoverSchema3PrunesBothRetiredKeys(string root)
        {
            const string original =
                "## Settings file was created by plugin Monitor Takeover v1.0.0\n" +
                "## Plugin GUID: com.y4ngz.company.monitortakeover\n\n" +
                "[00 - Migration]\n\n" +
                "ConfigSchemaVersion = 2\n\n" +
                "[00 - Split Migration]\n\n" +
                "LegacyConfigImportVersion = 1\n\n" +
                "[Audio]\n\n" +
                "## Volume of the mumbled voice lines that play under the typed dialogue (0 = silent, 1 = full).\n" +
                "# Setting type: Single\n" +
                "# Default value: 0.6\n" +
                "# Acceptable value range: From 0 to 1\n" +
                "VoiceVolume = 0.25\n\n" +
                "[Diagnostics]\n\n" +
                "## Writes the full MonitorWall hierarchy to the BepInEx log whenever the ship reaches orbit.\n" +
                "# Setting type: Boolean\n" +
                "# Default value: false\n" +
                "Dump Monitor Hierarchy On Orbit = true\n\n" +
                "## Log detailed bundle asset names during startup. Leave false for normal play.\n" +
                "# Setting type: Boolean\n" +
                "# Default value: false\n" +
                "Verbose Logging = true\n\n" +
                "[General]\n\n" +
                "Takeover Duration = 30\n\n" +
                "[Media]\n\n" +
                "LoopVideo = false\n" +
                "MediaForAllQuotas = \n" +
                "MediaPerMonitor = a.mp4;https://youtu.be/x?t=1\n\n" +
                "[Quota 3]\n\n" +
                "Media = three.png\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Audio", "VoiceVolume", "0.25"),
                ("Diagnostics", "Verbose Logging", "true"),
                ("General", "Takeover Duration", "30"),
                ("Media", "LoopVideo", "false"),
                ("Media", "MediaForAllQuotas", ""),
                ("Media", "MediaPerMonitor", "a.mp4;https://youtu.be/x?t=1"),
                ("Quota 3", "Media", "three.png"));
            AssertTakeoverMigratedOnce("takeover-v2-both", root, original, config, log, moved: 0, dropped: 2);
        }

        /// <summary>
        /// A schema v2 file with neither retired key still gets the current stamp, and nothing else
        /// changes.
        /// </summary>
        private static void TestTakeoverSchema3StampsAV2FileWithoutRetiredKeys(string root)
        {
            const string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 2\n\n" +
                "[Diagnostics]\n" +
                "Verbose Logging = false\n\n" +
                "[General]\n" +
                "Enabled = true\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Diagnostics", "Verbose Logging", "false"),
                ("General", "Enabled", "true"));
            AssertTakeoverMigratedOnce("takeover-v2-neither", root, original, config, log, moved: 0, dropped: 0);
        }

        /// <summary>
        /// A schema v1 file with the dump key takes the schema v2 renames and loses the dump key on
        /// the same launch, with one backup and one reload.
        /// </summary>
        private static void TestTakeoverSchema1DumpKeyGoesAfterTheRenames(string root)
        {
            const string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 1\n\n" +
                "[Audio]\n" +
                "MumbleAudioFiles = a.wav,b.wav\n\n" +
                "[Diagnostics]\n" +
                "Dump Monitor Hierarchy On Orbit = true\n" +
                "Verbose Logging = true\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Audio", "VoiceFiles", "a.wav,b.wav"),
                ("Diagnostics", "Verbose Logging", "true"));
            AssertTakeoverMigratedOnce("takeover-v1-dump", root, original, config, log, moved: 1, dropped: 1);
        }

        /// <summary>
        /// The file <see cref="TestTakeoverSchema3PrunesBothRetiredKeys"/> left is at the current
        /// schema, so the next launch leaves it byte-identical: no reload, no second backup, no log
        /// line.
        /// </summary>
        private static void TestTakeoverSchema3RepeatRunIsStable(string root)
        {
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName);
            string before = Sha256(destination);
            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(config, log);

            Assert(Sha256(destination) == before, "takeover-repeat: a file at the current schema was rewritten.");
            Assert(config.ReloadCount == 0, $"takeover-repeat: expected no reload, got {config.ReloadCount}.");
            Assert(TakeoverBackupCount(root) == 1, $"takeover-repeat: expected the one earlier backup, got {TakeoverBackupCount(root)}.");
            Assert(log.Infos.Count == 0 && log.Warnings.Count == 0 && log.Errors.Count == 0,
                "takeover-repeat: a file at the current schema logged.");
        }

        /// <summary>
        /// A fresh install has no takeover file. The migration writes one holding only its header and
        /// the current stamp, with no backup (there was nothing to replace), one reload and one Info line.
        /// </summary>
        private static void TestTakeoverFreshInstallGetsStampOnly(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(config, log);

            string written = File.ReadAllText(Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName));
            string expected =
                "## Y4NGZ Monitor Takeover configuration. Renamed settings are carried over and retired ones removed automatically.\r\n" +
                "\r\n" +
                "[00 - Migration]\r\n" +
                "ConfigSchemaVersion = " + TakeoverSchemaValue + "\r\n";
            Assert(written == expected, $"takeover-fresh-install: expected only the header and the stamp, got '{written}'.");
            Assert(Directory.GetFiles(root).Length == 1, "takeover-fresh-install: a new file must leave no backup or temp file.");
            AssertTakeoverMigratedOnce("takeover-fresh-install", root, null, config, log, moved: 0, dropped: 0);
        }

        /// <summary>
        /// A schema 3 file with one old <c>Enable</c> / <c>TakeoverEnabled</c> pair in <c>[Quota 1]</c>.
        /// Both keys go and <c>Mode</c> takes the value the pair maps to. The sibling <c>Media</c>
        /// is kept, or emptied (and counted as blanked) when <c>Enable</c> is false.
        /// </summary>
        private static void AssertTakeoverModeRow(string root, string enable, string takeover, string expected)
        {
            string row = "takeover-v4-" + enable + "-" + takeover;
            string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "Enable = " + enable + "\n" +
                "TakeoverEnabled = " + takeover + "\n" +
                "Media = one.png\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);
            bool disabled = enable == "false";

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "Mode", expected),
                ("Quota 1", "Media", disabled ? "" : "one.png"));
            AssertTakeoverMigratedTwice(row, root, destination, original, config, log, moved: 1, dropped: 0, blanked: disabled ? 1 : 0);
        }

        private static void TestTakeoverSchemaV4_EnableTrueTakeoverTrue_BecomesTakeoverAndRewards(string root) =>
            AssertTakeoverModeRow(root, "true", "true", "TakeoverAndRewards");

        private static void TestTakeoverSchemaV4_EnableTrueTakeoverFalse_BecomesRewardsOnly(string root) =>
            AssertTakeoverModeRow(root, "true", "false", "RewardsOnly");

        private static void TestTakeoverSchemaV4_EnableFalseTakeoverTrue_BecomesTakeoverOnly(string root) =>
            AssertTakeoverModeRow(root, "false", "true", "TakeoverOnly");

        private static void TestTakeoverSchemaV4_EnableFalseTakeoverFalse_BecomesTakeoverOnly(string root) =>
            AssertTakeoverModeRow(root, "false", "false", "TakeoverOnly");

        /// <summary>
        /// A missing or unparseable switch counts as true, the old default: a lone
        /// <c>TakeoverEnabled = false</c> keeps the rewards, and an unparseable <c>Enable</c> with
        /// <c>TakeoverEnabled</c> missing keeps both. A section holding neither key gets no Mode.
        /// </summary>
        private static void TestTakeoverSchemaV4_MissingOrUnparseableSwitchCountsAsTrue(string root)
        {
            const string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "TakeoverEnabled = false\n\n" +
                "[Quota 2]\n" +
                "Enable = maybe\n\n" +
                "[Quota 3]\n" +
                "Media = three.png\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "Mode", "RewardsOnly"),
                ("Quota 2", "Mode", "TakeoverAndRewards"),
                ("Quota 3", "Media", "three.png"));
            AssertTakeoverMigratedTwice("takeover-v4-switch-fallback", root, destination, original, config, log, moved: 2, dropped: 0);
        }

        /// <summary>
        /// A <c>Mode</c> already in the section wins: the value stays and the old keys still go,
        /// each counted as dropped.
        /// </summary>
        private static void TestTakeoverSchemaV4_ExistingModeIsKeptAndOldKeysGo(string root)
        {
            const string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "Enable = false\n" +
                "Mode = Nothing\n\n" +
                "[Quota 2]\n" +
                "Enable = true\n" +
                "TakeoverEnabled = false\n" +
                "Mode = TakeoverOnly\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "Mode", "Nothing"),
                ("Quota 2", "Mode", "TakeoverOnly"));
            AssertTakeoverMigratedTwice("takeover-v4-mode-kept", root, destination, original, config, log, moved: 0, dropped: 3);
        }

        /// <summary>
        /// An <c>Enable = false</c> section becomes <c>TakeoverOnly</c> with <paramref name="key"/>
        /// set to empty (the key stays), so it keeps the built-in presentation it played; the
        /// <c>Enable = true</c> section in the same file keeps its value.
        /// </summary>
        private static void AssertTakeoverDisabledPresentationRow(string root, string key, string value)
        {
            string row = "takeover-v4-blank-" + key;
            string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "Enable = false\n" +
                key + " = " + value + "\n\n" +
                "[Quota 2]\n" +
                "Enable = true\n" +
                key + " = " + value + "\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "Mode", "TakeoverOnly"),
                ("Quota 1", key, ""),
                ("Quota 2", "Mode", "TakeoverAndRewards"),
                ("Quota 2", key, value));
            AssertTakeoverMigratedTwice(row, root, destination, original, config, log, moved: 2, dropped: 0, blanked: 1);
        }

        private static void TestTakeoverSchemaV4_EnableFalseBlanksDialogue(string root) =>
            AssertTakeoverDisabledPresentationRow(root, "Dialogue", "Quota met. Stand by.");

        private static void TestTakeoverSchemaV4_EnableFalseBlanksDialogueFile(string root) =>
            AssertTakeoverDisabledPresentationRow(root, "DialogueFile", "quota.txt");

        private static void TestTakeoverSchemaV4_EnableFalseBlanksMedia(string root) =>
            AssertTakeoverDisabledPresentationRow(root, "Media", "quota.mp4");

        /// <summary>
        /// A section that already has a <c>Mode</c> keeps its dialogue and media even with
        /// <c>Enable = false</c>: only a converted section is blanked.
        /// </summary>
        private static void TestTakeoverSchemaV4_ExistingModeKeepsDialogueAndMedia(string root)
        {
            const string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "Enable = false\n" +
                "Mode = TakeoverOnly\n" +
                "Dialogue = Quota met.\n" +
                "DialogueFile = quota.txt\n" +
                "Media = quota.mp4\n";
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            AssertEntries(destination,
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "Mode", "TakeoverOnly"),
                ("Quota 1", "Dialogue", "Quota met."),
                ("Quota 1", "DialogueFile", "quota.txt"),
                ("Quota 1", "Media", "quota.mp4"));
            AssertTakeoverMigratedTwice("takeover-v4-mode-keeps-presentation", root, destination, original, config, log, moved: 0, dropped: 1);
        }

        /// <summary>
        /// A <c>[Quota 1]</c> reward pair (credits null: the key is absent) on a schema 3 file.
        /// Only the old default pair, 3 tokens and 0 credits, moves to 0 and 100.
        /// </summary>
        private static void AssertTakeoverRewardRow(
            string root, string row, string tokens, string credits, string expectedTokens, string expectedCredits, int moved)
        {
            string original =
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = 3\n\n" +
                "[Quota 1]\n" +
                "GrantTokensPerPlayer = " + tokens + "\n" +
                (credits == null ? string.Empty : "GrantGroupCredits = " + credits + "\n");
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            var expected = new System.Collections.Generic.List<(string Section, string Key, string Value)>
            {
                ("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue),
                ("Quota 1", "GrantTokensPerPlayer", expectedTokens),
            };
            if (credits != null)
                expected.Add(("Quota 1", "GrantGroupCredits", expectedCredits));
            AssertEntries(destination, expected.ToArray());
            AssertTakeoverMigratedTwice(row, root, destination, original, config, log, moved, dropped: 0);
        }

        private static void TestTakeoverSchemaV4_OldRewardDefaultsBecomeTheNewOnes(string root) =>
            AssertTakeoverRewardRow(root, "takeover-v4-rewards-old-defaults", "3", "0", "0", "100", moved: 1);

        private static void TestTakeoverSchemaV4_CustomCreditsKeepTheOldTokenDefault(string root) =>
            AssertTakeoverRewardRow(root, "takeover-v4-rewards-custom-credits", "3", "50", "3", "50", moved: 0);

        private static void TestTakeoverSchemaV4_ZeroTokensZeroCreditsStayAsWritten(string root) =>
            AssertTakeoverRewardRow(root, "takeover-v4-rewards-zero-zero", "0", "0", "0", "0", moved: 0);

        private static void TestTakeoverSchemaV4_LoneTokensKeyIsNotChanged(string root) =>
            AssertTakeoverRewardRow(root, "takeover-v4-rewards-lone-tokens", "3", null, "3", null, moved: 0);

        // The quota sections a published build writes, as (section, key, value) entries. Quota 2 is
        // switched off (the 1.0.0 file gives it two.mp4), Quota 3 holds 5 tokens, Quota 4 holds a media
        // file. migrated: true gives the entries the schema v4 migration leaves, where Quota 2's media
        // is empty; stamp 1 is 1.0.0 (MediaFile, no UnlockMoons), stamp 2
        // is 1.0.1 and 1.1.0 (Media, UnlockMoons).
        private static System.Collections.Generic.List<(string Section, string Key, string Value)> ReleasedTakeoverEntries(
            int stamp, bool migrated)
        {
            var entries = new System.Collections.Generic.List<(string Section, string Key, string Value)>
            {
                ("General", "Takeover Duration", "30"),
            };
            for (int quota = 1; quota <= 9; quota++)
            {
                string section = MonitorTakeoverConfigSchemaMigration.QuotaSection(quota);
                bool disabled = quota == 2;
                bool customTokens = quota == 3;
                if (migrated)
                    entries.Add((section, "Mode", disabled ? "TakeoverOnly" : "TakeoverAndRewards"));
                else
                    entries.Add((section, "Enable", disabled ? "false" : "true"));
                entries.Add((section, "Dialogue", ""));
                entries.Add((section, "DialogueFile", ""));
                string media = quota == 4 ? "four.mp4" : stamp == 1 && !migrated && disabled ? "two.mp4" : "";
                entries.Add((section, stamp == 1 && !migrated ? "MediaFile" : "Media", media));
                entries.Add((section, "UnlockContracts", "false"));
                entries.Add((section, "UnlockShipUpgradePurchases", "false"));
                entries.Add((section, "UnlockConstellations", "false"));
                entries.Add((section, "UnlockSuits", "false"));
                entries.Add((section, "UnlockStoreItems", "false"));
                if (stamp >= 2)
                    entries.Add((section, "UnlockMoons", "false"));
                entries.Add((section, "GrantTokensPerPlayer", customTokens ? "5" : migrated ? "0" : "3"));
                entries.Add((section, "GrantGroupCredits", customTokens ? "0" : migrated ? "100" : "0"));
                entries.Add((section, "GrantShipFuel", "0"));
            }
            return entries;
        }

        private static string RenderTakeoverFile(
            int stamp, System.Collections.Generic.List<(string Section, string Key, string Value)> entries)
        {
            var text = new System.Text.StringBuilder();
            text.Append("## Settings file was created by plugin Monitor Takeover\n\n");
            text.Append("[00 - Migration]\n\nConfigSchemaVersion = ")
                .Append(stamp.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            string section = null;
            foreach ((string entrySection, string key, string value) in entries)
            {
                if (entrySection != section)
                {
                    text.Append("\n[").Append(entrySection).Append("]\n\n");
                    section = entrySection;
                }
                text.Append(key).Append(" = ").Append(value).Append('\n');
            }
            return text.ToString();
        }

        // A full file as a published build writes it reaches schema 4 in one pass: every section gets
        // a Mode (Quota 2, switched off, is TakeoverOnly), no Enable survives, the untouched reward
        // pairs move to 0 tokens and 100 credits, Quota 3's custom 5 tokens stay with its 0 credits,
        // and 1.0.0's MediaFile becomes Media. The switched-off Quota 2's renamed media is emptied
        // and counted in blanked. AssertEntries fails on any other difference.
        private static void AssertTakeoverReleasedFile(string root, string row, int stamp, int moved, int blanked = 0)
        {
            string original = RenderTakeoverFile(stamp, ReleasedTakeoverEntries(stamp, migrated: false));
            var config = new ConfigFile();
            var log = new ManualLogSource();
            string destination = MigrateTakeoverFile(root, original, config, log);

            var expected = ReleasedTakeoverEntries(stamp, migrated: true);
            expected.Add(("00 - Migration", "ConfigSchemaVersion", TakeoverSchemaValue));
            AssertEntries(destination, expected.ToArray());
            AssertTakeoverMigratedTwice(row, root, destination, original, config, log, moved, dropped: 0, blanked);
        }

        // 9 Modes, 9 MediaFile renames and 8 reward pairs (Quota 3 keeps its own). The switched-off
        // Quota 2 holds two.mp4 under MediaFile: the rename carries it to Media and the v4 step then
        // empties it (blanked: 1), which fails if the rename is missing or the v4 step runs first.
        private static void TestTakeoverSchemaV4_Released100File_ReachesTheCurrentLayout(string root) =>
            AssertTakeoverReleasedFile(root, "takeover-v4-released-1.0.0", stamp: 1, moved: 26, blanked: 1);

        // 9 Modes and 8 reward pairs.
        private static void TestTakeoverSchemaV4_Released101File_ReachesTheCurrentLayout(string root) =>
            AssertTakeoverReleasedFile(root, "takeover-v4-released-1.0.1", stamp: 2, moved: 17);

        private static void TestTakeoverSchemaV4_Released110File_ReachesTheCurrentLayout(string root) =>
            AssertTakeoverReleasedFile(root, "takeover-v4-released-1.1.0", stamp: 2, moved: 17);

        // AssertTakeoverMigratedOnce, then the second launch: the file is byte-identical, with no
        // reload, no new backup and no log line.
        private static void AssertTakeoverMigratedTwice(
            string row, string root, string destination, string original, ConfigFile config, ManualLogSource log, int moved, int dropped,
            int blanked = 0)
        {
            AssertTakeoverMigratedOnce(row, root, original, config, log, moved, dropped, blanked);
            string before = Sha256(destination);
            var secondConfig = new ConfigFile();
            var secondLog = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(secondConfig, secondLog);
            Assert(Sha256(destination) == before, row + ": the second launch rewrote the file.");
            Assert(secondConfig.ReloadCount == 0, $"{row}: the second launch reloaded {secondConfig.ReloadCount} time(s).");
            Assert(TakeoverBackupCount(root) == 1, $"{row}: the second launch made a backup, got {TakeoverBackupCount(root)}.");
            Assert(secondLog.Infos.Count == 0 && secondLog.Warnings.Count == 0 && secondLog.Errors.Count == 0,
                row + ": the second launch logged.");
        }

        private static int CountOccurrences(string value, string needle)
        {
            int count = 0;
            int index = value.IndexOf(needle, StringComparison.Ordinal);
            while (index >= 0)
            {
                count++;
                index = value.IndexOf(needle, index + needle.Length, StringComparison.Ordinal);
            }
            return count;
        }

        private static void TestSplitAssemblyDiagnostics()
        {
            SplitAssemblyInspection inspection = SplitAssemblyDiagnostics.Inspect(
                new[]
                {
                    new SplitAssemblyRecord("Y4NGZCore"),
                    new SplitAssemblyRecord("Y4NGZCompany", containsMovedShipSystemsType: true),
                    new SplitAssemblyRecord("Y4NGZShipSystems"),
                    new SplitAssemblyRecord("Y4NGZShipSystems"),
                    new SplitAssemblyRecord("Bundy"),
                    new SplitAssemblyRecord("LGUContractHUD"),
                    new SplitAssemblyRecord("LGUShipSystems"),
                    new SplitAssemblyRecord("LGUTerminal"),
                    new SplitAssemblyRecord("LGUShop"),
                    new SplitAssemblyRecord("LGUMonitorTakeover")
                },
                new[]
                {
                    "Y4NGZCore.dll",
                    "Y4NGZCompany.dll",
                    "Y4NGZCompany.dll",
                    "Y4NGZShipSystems.dll",
                    "Y4NGZShipSystems.dll",
                    "unrelated.dll"
                });

            Assert(inspection.PreSplitMonolithLoaded,
                "Moved implementation types must identify a stale pre-split monolith.");
            Assert(inspection.LegacyAssemblyNames.Length == 1
                && inspection.LegacyAssemblyNames[0] == "Bundy",
                "A loaded Bundy assembly must be the only legacy DLL reported; LGU* assemblies are not legacy names.");
            Assert(inspection.DuplicateCanonicalDlls.Length == 2,
                "Both duplicate canonical DLL filenames must be reported.");
            Assert(inspection.DuplicateLoadedAssemblies.Length == 1
                && inspection.DuplicateLoadedAssemblies[0] == "Y4NGZShipSystems x2",
                "Duplicate loaded canonical identities must be reported without paths.");
        }

        private static void TestProfileCopy(string root, string sourceConfigDirectory)
        {
            Directory.CreateDirectory(root);
            foreach (string source in Directory.GetFiles(sourceConfigDirectory, "*.cfg"))
                File.Copy(source, Path.Combine(root, Path.GetFileName(source)), true);

            Paths.ConfigPath = root;
            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);
            Assert(log.Errors.Count == 0, "Exact profile-copy migration emitted an error.");
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            // Whatever schema the real profile started at, nothing the v17 and v18
            // tables retire survives the run.
            AssertDoesNotContain(result, "[Defuse]");
            AssertDoesNotContain(result, "Blacksite Decision Core");
            AssertDoesNotContain(result, "Defuse Debug Logging");
            AssertDoesNotContain(result, "Path LOS Caller Capture Seconds");
            AssertDoesNotContain(result, "Blacksite Detail Capture Seconds");
            AssertDoesNotContain(result, "Held Position Offset (tuning)");
            AssertDoesNotContain(result, "Held Rotation Offset (tuning)");
            AssertDoesNotContain(result, "LegacySourceFingerprint");

            Console.WriteLine(
                $"Exact profile schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion} preview: sections={CountConfigSections(result)}, " +
                $"keys={CountConfigKeys(result)}, warnings={log.Warnings.Count}.");
            string previewOut = Environment.GetEnvironmentVariable("Y4NGZ_MIGRATION_PREVIEW_OUT");
            if (!string.IsNullOrEmpty(previewOut))
                File.Copy(Target(root), previewOut, true);

            string before = Sha256(Target(root));
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Exact profile-copy second run was not stable.");

            TestTakeoverProfileCopy(root);
        }

        /// <summary>
        /// The same exact-profile run for the Monitor Takeover file, on the copy the caller
        /// above already made. A real profile's takeover config is the one input this suite cannot
        /// invent: whatever schema it is at, it reaches the current one with no error, keeps its
        /// plain sections and loses the retired keys.
        /// </summary>
        private static void TestTakeoverProfileCopy(string root)
        {
            string destination = Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName);
            if (!File.Exists(destination))
                return;

            var log = new ManualLogSource();
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(new ConfigFile(), log);
            Assert(log.Errors.Count == 0, "Exact profile-copy takeover migration emitted an error.");

            string result = File.ReadAllText(destination);
            AssertContains(result, TakeoverSchemaLine);
            System.Collections.Generic.Dictionary<(string, string), string> entries = ReadEntries(destination);
            Assert(!entries.ContainsKey(("Diagnostics", "Dump Monitor Hierarchy On Orbit")),
                "Exact profile-copy takeover migration kept the retired dump key.");
            Assert(!entries.ContainsKey(("00 - Split Migration", "LegacyConfigImportVersion")),
                "Exact profile-copy takeover migration kept the retired import stamp.");
            AssertContains(result, "[General]");
            AssertContains(result, "[Presentation]");
            AssertContains(result, "[Diagnostics]");

            Console.WriteLine(
                $"Exact profile takeover schema-v{MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion} "
                + $"preview: sections={CountConfigSections(result)}, keys={CountConfigKeys(result)}.");

            string before = Sha256(destination);
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(destination), "Exact profile-copy takeover second run was not stable.");
        }

        private static int CountConfigSections(string content)
        {
            int count = 0;
            foreach (string raw in content.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length >= 2 && line[0] == '[' && line[line.Length - 1] == ']')
                    count++;
            }
            return count;
        }

        private static int CountConfigKeys(string content)
        {
            int count = 0;
            foreach (string raw in content.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#' && line[0] != '[' && line.IndexOf('=') > 0)
                    count++;
            }
            return count;
        }

        private static string TakeoverSchemaLine =>
            $"ConfigSchemaVersion = {MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion}";

        private static string TakeoverSchemaValue =>
            MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static int TakeoverBackupCount(string root) =>
            Directory.GetFiles(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName + ".pre-schema-v*.bak").Length;

        // Writes the takeover file under root and runs the takeover migration once.
        private static string MigrateTakeoverFile(string root, string original, ConfigFile config, ManualLogSource log)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigSchemaMigration.DestinationFileName);
            File.WriteAllText(destination, original);
            MonitorTakeoverConfigSchemaMigration.MigrateSafely(config, log);
            return destination;
        }

        // One takeover migration: one reload, the one migration Info line with these counts, no Warning
        // or Error; with an original file, exactly one backup, named for the current schema and holding
        // it; with none (original null), no backup.
        private static void AssertTakeoverMigratedOnce(
            string row, string root, string original, ConfigFile config, ManualLogSource log, int moved, int dropped,
            int blanked = 0)
        {
            string[] backups = Directory.GetFiles(root,
                MonitorTakeoverConfigSchemaMigration.DestinationFileName + ".pre-schema-v" + TakeoverSchemaValue + "-*.bak");
            int expectedBackups = original == null ? 0 : 1;
            Assert(backups.Length == expectedBackups && TakeoverBackupCount(root) == expectedBackups,
                $"{row}: expected {expectedBackups} backup(s) named for schema v{TakeoverSchemaValue}, got {TakeoverBackupCount(root)}.");
            Assert(original == null || File.ReadAllText(backups[0]) == original, row + ": the backup is not the original file.");
            Assert(config.ReloadCount == 1, $"{row}: expected one reload, got {config.ReloadCount}.");
            string expectedInfo = $"Monitor Takeover config schema v{TakeoverSchemaValue} migration: "
                + $"moved={moved}, dropped={dropped}, blanked={blanked}. Values already in the new sections were kept.";
            Assert(log.Infos.Count == 1 && log.Infos[0] == expectedInfo,
                $"{row}: expected the one Info line '{expectedInfo}', got '{string.Join(" | ", log.Infos)}'.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the takeover migration warned or failed.");
        }

        private static string CurrentSchemaLine =>
            $"ConfigSchemaVersion = {Y4NGZCompanyConfigMigration.CurrentSchemaVersion}";

        private static string CurrentSchemaValue =>
            Y4NGZCompanyConfigMigration.CurrentSchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string BackupPattern =>
            $"com.y4ngz.company.cfg.pre-schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion}-*.bak";

        private static int BackupCount(string root) => Directory.GetFiles(root, BackupPattern).Length;

        // The whole file as exact (section, key) = value entries, so a row states everything that
        // survives: a changed value, a dropped key and an added key each fail it.
        private static void AssertEntries(string path, params (string Section, string Key, string Value)[] expected)
        {
            System.Collections.Generic.Dictionary<(string, string), string> actual = ReadEntries(path);
            foreach ((string section, string key, string value) in expected)
            {
                Assert(actual.TryGetValue((section, key), out string found), $"Missing [{section}] {key}.");
                Assert(found == value, $"[{section}] {key} = '{found}', expected '{value}'.");
                actual.Remove((section, key));
            }

            foreach ((string section, string key) in actual.Keys)
                throw new InvalidOperationException($"Unexpected entry [{section}] {key} = '{actual[(section, key)]}'.");
        }

        private static System.Collections.Generic.Dictionary<(string, string), string> ReadEntries(string path)
        {
            var entries = new System.Collections.Generic.Dictionary<(string, string), string>();
            string section = null;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2);
                    continue;
                }

                int equals = line.IndexOf('=');
                Assert(section != null && equals > 0, $"Unparseable config line '{line}'.");
                entries[(section, line.Substring(0, equals).Trim())] = line.Substring(equals + 1).Trim();
            }
            return entries;
        }

        // HudThemeConfigMigration retires "Enable Global UI Overhaul" in favour of the
        // hot-switchable "HUD Theme". The file is linked straight from Y4NGZUI; it compiles against
        // this suite's BepInEx stubs because it uses only the BCL, ConfigFile and ManualLogSource.
        private const string HudThemeCfgName = "com.y4ngz.ui.cfg";

        private static string HudThemeFile(string uiThemeEntries) =>
            "[01 - General]\n\n" +
            "## Master plugin toggle.\n# Setting type: Boolean\n# Default value: true\nEnabled = true\n\n" +
            "[06 - UI Theme]\n\n" +
            uiThemeEntries +
            "[07 - Player HUD]\n\n" +
            "## Scale of the replacement HUD.\n# Setting type: Single\n# Default value: 1\nPlayer HUD Scale = 1.25\n\n" +
            "[08 - Coverage]\n\n" +
            "Chat Coverage = Auto\n";

        private static string ColorThemeBlock(string value) =>
            "## Universal client-side UI palette.\n# Setting type: String\n# Default value: Vanilla\n" +
            "# Acceptable values: Vanilla, Orange, Green, Blue\nColor Theme = " + value + "\n\n";

        private static string RecoloringBlock(string value) =>
            "## Legacy backing value for the native HUD COLOR setting.\n# Setting type: Boolean\n" +
            "# Default value: false\nVanilla UI Recoloring Enabled = " + value + "\n\n";

        private static string LegacyMasterSwitchBlock(string value) =>
            "## Master switch for the global UI overhaul. Startup only; restart required.\n" +
            "# Setting type: Boolean\n# Default value: true\nEnable Global UI Overhaul = " + value + "\n\n";

        private static string DocumentedHudThemeBlock(string value) =>
            "## Client-local HUD theme.\n# Setting type: HudTheme\n# Default value: Vanilla\n" +
            "HUD Theme = " + value + "\n\n";

        // What the migration writes where the retired entry (comment block and key) sat.
        private static string MigratedHudThemeLine(string value) => "HUD Theme = " + value + "\n\n";

        private static ConfigFile WriteHudThemeConfig(string root, string content, out string path)
        {
            Directory.CreateDirectory(root);
            path = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(path, content);
            return new ConfigFile { ConfigFilePath = path };
        }

        private static string ConfigSectionText(string content, string header)
        {
            var section = new System.Collections.Generic.List<string>();
            bool inSection = false;
            foreach (string raw in content.Replace("\r\n", "\n").Split('\n'))
            {
                if (raw.StartsWith("[", StringComparison.Ordinal))
                    inSection = raw.Trim() == header;
                if (inSection)
                    section.Add(raw);
            }
            return string.Join("\n", section);
        }

        private static void AssertOtherHudThemeSectionsUntouched(string before, string after)
        {
            foreach (string header in new[] { "[01 - General]", "[07 - Player HUD]", "[08 - Coverage]" })
            {
                string expected = ConfigSectionText(before, header);
                Assert(expected.Length > 0, "Fixture is missing section " + header);
                Assert(expected == ConfigSectionText(after, header),
                    "The HUD Theme migration changed section " + header + ".");
            }
        }

        private static void TestHudThemeMigrationTrueMapsToVanilla(string root)
        {
            // CRLF on purpose: BepInEx writes the file with the platform newline.
            string before = HudThemeFile(
                ColorThemeBlock("Blue") + LegacyMasterSwitchBlock("true") + RecoloringBlock("true"))
                .Replace("\n", "\r\n");
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);
            var log = new ManualLogSource();

            bool wrote = HudThemeConfigMigration.MigrateSafely(config, log);

            string result = File.ReadAllText(path);
            Assert(wrote, "Migrating a file that held the old key must report that it wrote.");
            AssertContains(result, "HUD Theme = Vanilla\r\n");
            AssertDoesNotContain(result, "VanillaPlus");
            AssertDoesNotContain(result, "Enable Global UI Overhaul");
            AssertDoesNotContain(result, "Master switch for the global UI overhaul");
            AssertContains(result, "Color Theme = Blue\r\n");
            AssertContains(result, "Vanilla UI Recoloring Enabled = true\r\n");
            string expected = HudThemeFile(
                ColorThemeBlock("Blue") + MigratedHudThemeLine("Vanilla") + RecoloringBlock("true"))
                .Replace("\n", "\r\n");
            Assert(result == expected,
                "Old key true must be replaced in place by 'HUD Theme = Vanilla', everything else byte-identical.");
            AssertOtherHudThemeSectionsUntouched(before, result);
            AssertDoesNotContain(result.Replace("\r\n", string.Empty), "\n");
            Assert(config.ReloadCount == 1, "The migration must reload the config exactly once after writing.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, "The HUD Theme migration logged a problem.");

            string hash = Sha256(path);
            HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());
            Assert(hash == Sha256(path), "A second HUD Theme migration run changed the file.");
            Assert(config.ReloadCount == 1, "A second HUD Theme migration run reloaded the config again.");
        }

        private static void TestHudThemeMigrationFalseMapsToVanilla(string root)
        {
            string before = HudThemeFile(
                ColorThemeBlock("Green") + LegacyMasterSwitchBlock("false") + RecoloringBlock("false"));
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);

            bool wrote = HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

            string result = File.ReadAllText(path);
            Assert(wrote, "Migrating the old key = false must report that it wrote.");
            AssertContains(result, "HUD Theme = Vanilla\n");
            AssertDoesNotContain(result, "VanillaPlus");
            AssertDoesNotContain(result, "Enable Global UI Overhaul");
            Assert(result == HudThemeFile(
                       ColorThemeBlock("Vanilla") + MigratedHudThemeLine("Vanilla") + RecoloringBlock("true")),
                "Old key false selects Vanilla, and retired recolouring-off selects the Vanilla (stock-colour) preset.");
            AssertOtherHudThemeSectionsUntouched(before, result);
            Assert(config.ReloadCount == 1, "The migration must reload the config exactly once after writing.");
        }

        private static void TestHudThemeMigrationUsesTheLastDuplicateOldKey(string root)
        {
            string[] variants =
            {
                LegacyMasterSwitchBlock("true") + LegacyMasterSwitchBlock("false"),
                LegacyMasterSwitchBlock("false") + LegacyMasterSwitchBlock("true"),
            };
            for (int i = 0; i < variants.Length; i++)
            {
                string before = HudThemeFile(
                    ColorThemeBlock("Green") + variants[i] + RecoloringBlock("true"));
                ConfigFile config = WriteHudThemeConfig(Path.Combine(root, "order-" + i), before, out string path);

                HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

                string result = File.ReadAllText(path);
                string theme = "Vanilla";
                string expected = HudThemeFile(
                    ColorThemeBlock("Green") + MigratedHudThemeLine(theme) + RecoloringBlock("true"));
                Assert(result == expected,
                    "Duplicate old keys must map from the last value, as BepInEx reads it.");
                AssertContains(result, "HUD Theme = " + theme + "\n");
                AssertDoesNotContain(result, "Enable Global UI Overhaul");
                AssertDoesNotContain(result, "Master switch for the global UI overhaul");
                AssertContains(result, "Color Theme = Green\n");
                AssertContains(result, "Vanilla UI Recoloring Enabled = true\n");
            }
        }

        private static void TestHudThemeMigrationFalseKeepsTheColourPreset(string root)
        {
            // The stock HUD keeps the colour preset, so mapping the old
            // 'false' to Vanilla must not touch the preset keys even when a preset is active.
            string before = HudThemeFile(
                ColorThemeBlock("Green") + RecoloringBlock("true") + LegacyMasterSwitchBlock("false"));
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);

            HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

            string result = File.ReadAllText(path);
            AssertContains(result, "HUD Theme = Vanilla\n");
            AssertDoesNotContain(result, "VanillaPlus");
            AssertContains(result, "Color Theme = Green\n");
            AssertContains(result, "Vanilla UI Recoloring Enabled = true\n");
            AssertDoesNotContain(result, "Enable Global UI Overhaul");
            Assert(result == HudThemeFile(
                       ColorThemeBlock("Green") + RecoloringBlock("true") + MigratedHudThemeLine("Vanilla")),
                "Old key false with an active preset must become 'HUD Theme = Vanilla' and leave both preset entries untouched.");
            AssertOtherHudThemeSectionsUntouched(before, result);
        }

        private static void TestHudThemeMigrationKeepsAnExistingHudTheme(string root)
        {
            // The new key always wins, whichever order the two sit in, and only the old one goes.
            string[] variants =
            {
                ColorThemeBlock("Blue") + LegacyMasterSwitchBlock("false") + DocumentedHudThemeBlock("Hairline")
                    + RecoloringBlock("true"),
                ColorThemeBlock("Blue") + DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true")
                    + LegacyMasterSwitchBlock("false"),
            };
            for (int i = 0; i < variants.Length; i++)
            {
                string variantRoot = Path.Combine(root, "order-" + i);
                string before = HudThemeFile(variants[i]);
                ConfigFile config = WriteHudThemeConfig(variantRoot, before, out string path);

                bool wrote = HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

                string result = File.ReadAllText(path);
                Assert(wrote, "Removing the old key next to an existing HUD Theme must report that it wrote.");
                AssertContains(result, "HUD Theme = Hairline\n");
                AssertDoesNotContain(result, "HUD Theme = Vanilla");
                AssertDoesNotContain(result, "Enable Global UI Overhaul");
                AssertDoesNotContain(result, "Master switch for the global UI overhaul");
                Assert(result == HudThemeFile(
                           ColorThemeBlock("Blue") + DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true")),
                    "With both keys present only the old key and its comment block may go; HUD Theme = Hairline stays (order "
                    + i + ").");
                AssertOtherHudThemeSectionsUntouched(before, result);
                Assert(config.ReloadCount == 1, "The migration must reload the config exactly once after writing.");
            }
        }

        private static void TestHudThemeMigrationLeavesAFileWithoutTheOldKeyAlone(string root)
        {
            string before = HudThemeFile(
                ColorThemeBlock("Blue") + DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true"));
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);
            string hash = Sha256(path);
            var log = new ManualLogSource();

            bool wrote = HudThemeConfigMigration.MigrateSafely(config, log);

            Assert(!wrote, "A file without the old key must not report a write.");
            Assert(hash == Sha256(path), "A file without the old key must stay byte-identical.");
            Assert(File.ReadAllText(path) == before, "A file without the old key must keep its exact text.");
            Assert(config.ReloadCount == 0, "A file without the old key must not reload the config.");
            Assert(log.Infos.Count == 0 && log.Warnings.Count == 0 && log.Errors.Count == 0,
                "A file without the old key must log nothing.");
        }

        // The retired [Developer] Expose unfinished themes key is never read or removed. A cfg
        // that still holds it loads, the HUD Theme migration runs as it would without it, nothing is
        // logged, the saved HUD Theme stays, and the stale section is left byte-identical.
        private static void TestHudThemeMigrationIgnoresTheRetiredDeveloperKey(string root)
        {
            const string developer = "\n[Developer]\n\n" +
                "## Registers unfinished theme packages, which are still being built. Pilot and development only.\n" +
                "# Setting type: Boolean\n# Default value: false\nExpose unfinished themes = true\n";
            string[] variants =
            {
                ColorThemeBlock("Blue") + LegacyMasterSwitchBlock("false") + DocumentedHudThemeBlock("Hairline")
                    + RecoloringBlock("true"),
                ColorThemeBlock("Blue") + DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true"),
            };
            for (int i = 0; i < variants.Length; i++)
            {
                string variantRoot = Path.Combine(root, "variant-" + i);
                string before = HudThemeFile(variants[i]) + developer;
                ConfigFile config = WriteHudThemeConfig(variantRoot, before, out string path);
                var log = new ManualLogSource();

                bool wrote = HudThemeConfigMigration.MigrateSafely(config, log);

                string result = File.ReadAllText(path);
                Assert(wrote == (i == 0), "Only a file that still holds the retired master switch may be written (variant "
                    + i + ").");
                Assert(result == HudThemeFile(
                           ColorThemeBlock("Blue") + DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true")) + developer,
                    "The stale [Developer] section must be left byte-identical and the saved HUD Theme = Hairline kept (variant "
                    + i + ").");
                AssertContains(result, "HUD Theme = Hairline\n");
                AssertContains(result, "Expose unfinished themes = true\n");
                Assert(log.Warnings.Count == 0 && log.Errors.Count == 0,
                    "A cfg holding the retired [Developer] key must log no warning or error (variant " + i + ").");
                Assert(config.ReloadCount == (i == 0 ? 1 : 0),
                    "Only the master-switch removal may reload the config (variant " + i + ").");
            }
        }

        private static void TestHudThemeMigrationIsIdempotent(string root)
        {
            ConfigFile config = WriteHudThemeConfig(root, HudThemeFile(
                ColorThemeBlock("Green") + LegacyMasterSwitchBlock("false") + RecoloringBlock("true")), out string path);
            var log = new ManualLogSource();

            Assert(HudThemeConfigMigration.MigrateSafely(config, log), "The first run must migrate the old key.");
            string firstText = File.ReadAllText(path);
            string firstHash = Sha256(path);
            Assert(config.ReloadCount == 1, "The first run must reload exactly once.");

            bool wroteAgain = HudThemeConfigMigration.MigrateSafely(config, log);

            Assert(!wroteAgain, "The second run must not report a write.");
            Assert(firstHash == Sha256(path) && firstText == File.ReadAllText(path),
                "Running the HUD Theme migration twice must yield identical bytes.");
            Assert(config.ReloadCount == 1, "The second run must not reload the config again.");
            Assert(log.Infos.Count == 1 && log.Warnings.Count == 0,
                "Only the first run may log, and it must log once.");
        }

        private static void TestHudThemeMigrationMapsAnUnparseableValueToVanilla(string root)
        {
            string before = HudThemeFile(
                ColorThemeBlock("Green") + LegacyMasterSwitchBlock("banana") + RecoloringBlock("false"));
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);

            HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

            string result = File.ReadAllText(path);
            AssertContains(result, "HUD Theme = Vanilla\n");
            AssertDoesNotContain(result, "banana");
            AssertDoesNotContain(result, "VanillaPlus");
            AssertDoesNotContain(result, "Enable Global UI Overhaul");
            Assert(result == HudThemeFile(
                       ColorThemeBlock("Vanilla") + MigratedHudThemeLine("Vanilla") + RecoloringBlock("true")),
                "An unparseable old value maps to Vanilla; retired recolouring-off meant stock colours, so the preset is Vanilla.");
            AssertOtherHudThemeSectionsUntouched(before, result);
        }

        private static string V1HudThemeEntries(params string[] values)
        {
            string entries = string.Empty;
            foreach (string value in values)
                entries += "HUD Theme = " + value + "\n\n";
            return entries;
        }

        // VanillaPlus and Vintage are not rewritten: an unknown enum value already falls back to the
        // default. A saved one is left as it is.
        private static void TestRetiredHudThemeNamesAreNotRewritten(string root)
        {
            foreach (string saved in new[] { "VanillaPlus", "Vintage", "vintage" })
            {
                string before = HudThemeFile(DocumentedHudThemeBlock(saved));
                ConfigFile config = WriteHudThemeConfig(Path.Combine(root, saved), before, out string path);
                string hash = Sha256(path);

                bool wrote = HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

                Assert(!wrote && hash == Sha256(path) && config.ReloadCount == 0,
                    "A saved HUD Theme = " + saved + " must no longer be rewritten, written or reloaded.");
            }

            Assert(HudThemeConfigMigration.Rewrite(HudThemeFile(V1HudThemeEntries("VanillaPlus", "Hairline", "Vintage")), out _) == null,
                "Retired theme names among other HUD Theme entries must leave the text untouched.");
        }

        private static void TestSavedHudThemesWithoutAnOldKeyAreUntouched(string root)
        {
            foreach (string theme in new[] { "Hairline", "Vanilla" })
            {
                string before = HudThemeFile(DocumentedHudThemeBlock(theme));
                ConfigFile config = WriteHudThemeConfig(Path.Combine(root, theme), before, out string path);
                string hash = Sha256(path);

                bool wrote = HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource());

                Assert(!wrote && hash == Sha256(path) && config.ReloadCount == 0,
                    "A saved HUD Theme = " + theme + " with no old key must not be rewritten, written or reloaded.");
            }
        }

        private static void TestHudThemeMigrationIgnoresAMissingFileAndAMissingSection(string root)
        {
            Directory.CreateDirectory(root);

            // Missing file: a fresh install. Nothing is created and nothing is thrown.
            string absent = Path.Combine(root, "absent", HudThemeCfgName);
            var absentConfig = new ConfigFile { ConfigFilePath = absent };
            var absentLog = new ManualLogSource();
            Assert(!HudThemeConfigMigration.MigrateSafely(absentConfig, absentLog),
                "A missing config file must not report a write.");
            Assert(!File.Exists(absent) && !Directory.Exists(Path.GetDirectoryName(absent)),
                "A missing config file must not be created by the migration.");
            Assert(absentConfig.ReloadCount == 0, "A missing config file must not reload the config.");
            Assert(absentLog.Warnings.Count == 0 && absentLog.Errors.Count == 0,
                "A missing config file is normal on a fresh install and must not warn.");

            // Missing section: the old key under some other section is not ours to touch.
            string noSection =
                "[01 - General]\n\n" +
                "Enabled = true\n\n" +
                "[Legacy Elsewhere]\n\n" +
                "Enable Global UI Overhaul = false\n";
            ConfigFile config = WriteHudThemeConfig(Path.Combine(root, "no-section"), noSection, out string path);
            string hash = Sha256(path);
            var log = new ManualLogSource();

            Assert(!HudThemeConfigMigration.MigrateSafely(config, log),
                "A file without the 06 - UI Theme section must not report a write.");
            Assert(hash == Sha256(path) && File.ReadAllText(path) == noSection,
                "A file without the 06 - UI Theme section must stay byte-identical.");
            Assert(config.ReloadCount == 0, "A file without the 06 - UI Theme section must not reload the config.");
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0,
                "A file without the 06 - UI Theme section must not warn.");

            // No config at all: the plugin still gets to bind its defaults.
            Assert(!HudThemeConfigMigration.MigrateSafely(null, new ManualLogSource()),
                "A null ConfigFile must be a quiet no-op.");
        }

        private static void TestHudThemeMigrationRetiresDefaultPreset(string root)
        {
            string before = HudThemeFile(ColorThemeBlock("Default") +
                DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true"));
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);

            Assert(HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()),
                "A persisted Default color must migrate without requiring the retired master key.");
            string after = File.ReadAllText(path);
            Assert(after == HudThemeFile(ColorThemeBlock("Vanilla") +
                DocumentedHudThemeBlock("Hairline") + RecoloringBlock("true")),
                "Default (the old stock-colour state) must become Vanilla while an existing Hairline HUD choice stays unchanged.");
            AssertOtherHudThemeSectionsUntouched(before, after);
            Assert(config.ReloadCount == 1, "Default migration must reload once.");
            Assert(!HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()) &&
                File.ReadAllText(path) == after && config.ReloadCount == 1,
                "The canonicalized Default preset must not write or reload again.");
        }

        private static void TestHudThemeMigrationMapsLegacyRecoloringOffToVanilla(string root)
        {
            string[] variants = { RecoloringBlock("false"), "" };
            for (int i = 0; i < variants.Length; i++)
            {
                string before = HudThemeFile(ColorThemeBlock("Green") + variants[i]);
                ConfigFile config = WriteHudThemeConfig(Path.Combine(root, "variant-" + i), before, out string path);

                Assert(HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()),
                    "A previously disabled preset must migrate without the retired master key.");
                string after = File.ReadAllText(path);
                Assert(after == HudThemeFile(ColorThemeBlock("Vanilla") +
                    (i == 0 ? RecoloringBlock("true") : "")),
                    "Explicitly or implicitly disabled recolouring meant stock colours: Vanilla, not stale Green.");
                AssertOtherHudThemeSectionsUntouched(before, after);
                Assert(config.ReloadCount == 1, "The previously disabled preset must reload exactly once.");
                Assert(!HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()) &&
                    File.ReadAllText(path) == after && config.ReloadCount == 1,
                    "Migration of recolouring-off must be idempotent.");
            }
        }

        private static void TestHudThemeMigrationUsesLastDuplicatePresetEntries(string root)
        {
            string[] variants =
            {
                ColorThemeBlock("Green") + RecoloringBlock("true") +
                    ColorThemeBlock("Blue") + RecoloringBlock("false"),
                ColorThemeBlock("Green") + RecoloringBlock("false") +
                    ColorThemeBlock("Blue") + RecoloringBlock("true"),
            };
            for (int i = 0; i < variants.Length; i++)
            {
                string before = HudThemeFile(variants[i]);
                ConfigFile config = WriteHudThemeConfig(Path.Combine(root, "order-" + i), before, out string path);

                Assert(HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()),
                    "Conflicting preset duplicates must be resolved by migration.");
                string after = File.ReadAllText(path);
                string color = i == 0 ? "Vanilla" : "Blue";
                Assert(CountOccurrences(after, "Color Theme = " + color + "\n") == 2 &&
                    CountOccurrences(after, "Vanilla UI Recoloring Enabled = true\n") == 2,
                    "The last persisted choice must win (Blue with recolouring off is Vanilla) and every duplicate must match it.");
                AssertDoesNotContain(after, "Color Theme = Green\n");
                AssertOtherHudThemeSectionsUntouched(before, after);
                Assert(config.ReloadCount == 1, "Canonicalizing duplicate preset keys must reload once.");
                Assert(!HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()) &&
                    File.ReadAllText(path) == after && config.ReloadCount == 1,
                    "Canonicalized duplicates must not write or reload again.");
            }
        }

        // The Orange colour preset is retired. A saved Orange, in any case, with the retired recolouring
        // bool true, false or absent, becomes Vanilla on the first load, including in a file whose only UI Theme
        // entry is that preset; the HUD Theme and every other section stay as they were, the config reloads once
        // and a second run writes nothing.
        private static void TestS1OrangePresetMigratesToVanilla(string root)
        {
            const string row = "[1523-S1-ORANGE]";
            string[] spellings = { "Orange", "orange", "ORANGE" };
            string[] recolors = { "true", "false", null };
            int variant = 0;
            foreach (string spelling in spellings)
            {
                foreach (string recolor in recolors)
                {
                    string label = $"Color Theme = {spelling}, recolouring {recolor ?? "absent"}";
                    string recolorBefore = recolor != null ? RecoloringBlock(recolor) : "";
                    string recolorAfter = recolor != null ? RecoloringBlock("true") : "";
                    string before = HudThemeFile(
                        ColorThemeBlock(spelling) + DocumentedHudThemeBlock("Hairline") + recolorBefore);
                    string expected = HudThemeFile(
                        ColorThemeBlock("Vanilla") + DocumentedHudThemeBlock("Hairline") + recolorAfter);
                    AssertOrangeMigrates(Path.Combine(root, "variant-" + variant++), before, expected, row + " " + label);
                }
            }

            // A file whose only UI Theme entry is the retired preset: no retired key, no HUD Theme, no bool.
            AssertOrangeMigrates(Path.Combine(root, "only-color-theme"),
                HudThemeFile(ColorThemeBlock("Orange")), HudThemeFile(ColorThemeBlock("Vanilla")),
                row + " a file holding only Color Theme = Orange");
        }

        private static void AssertOrangeMigrates(string root, string before, string expected, string label)
        {
            ConfigFile config = WriteHudThemeConfig(root, before, out string path);
            Assert(HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource()),
                label + ": the retired Orange preset must migrate on the first load.");
            string after = File.ReadAllText(path);
            Assert(after == expected,
                label + ": must become Color Theme = Vanilla with the HUD Theme untouched and the bool true if present.");
            AssertOtherHudThemeSectionsUntouched(before, after);
            Assert(config.ReloadCount == 1, label + ": the migration must reload the config exactly once.");
            Assert(!HudThemeConfigMigration.MigrateSafely(config, new ManualLogSource())
                && File.ReadAllText(path) == after && config.ReloadCount == 1,
                label + ": a second run must neither write nor reload.");
        }

        // The whole persisted Color Theme decision table of HudThemeConfigMigration.Rewrite, one
        // row per (Color Theme, Vanilla UI Recoloring Enabled) pair. Green or Blue survives only with the bool true;
        // Default (the old stock-colour "off" state), the retired Orange and everything unrecognised
        // become Vanilla; a second run over the result never writes.
        private static void TestV2ColorThemeMigrationTable(string root)
        {
            // bool: null = the key is absent from the file.
            var table = new (string Color, string Recolor, string Expected)[]
            {
                ("Vanilla", "true", "Vanilla"),
                ("Vanilla", "false", "Vanilla"),
                ("Vanilla", null, "Vanilla"),
                ("vanilla", "true", "Vanilla"),
                ("Default", "true", "Vanilla"),
                ("Default", "false", "Vanilla"),
                ("default", null, "Vanilla"),
                ("Orange", "true", "Vanilla"),
                ("orange", "true", "Vanilla"),
                ("ORANGE", null, "Vanilla"),
                ("Green", "true", "Green"),
                ("Blue", "true", "Blue"),
                ("GREEN", "true", "Green"),
                ("blue", "True", "Blue"),
                ("Orange", "false", "Vanilla"),
                ("Green", "false", "Vanilla"),
                ("Blue", "false", "Vanilla"),
                ("Green", null, "Vanilla"),
                ("Green", "banana", "Vanilla"),
                ("Purple", "true", "Vanilla"),
                ("", "true", "Vanilla"),
            };
            foreach (var row in table)
            {
                string label = $"Color Theme = '{row.Color}', recolouring {(row.Recolor ?? "absent")}";
                string before = HudThemeFile(
                    ColorThemeBlock(row.Color) + (row.Recolor != null ? RecoloringBlock(row.Recolor) : ""));
                string expected = HudThemeFile(
                    ColorThemeBlock(row.Expected) + (row.Recolor != null ? RecoloringBlock("true") : ""));

                string result = HudThemeConfigMigration.Rewrite(before, out string summary);
                if (before == expected)
                {
                    Assert(result == null && summary == null, "V2: " + label + " is already canonical and must not write.");
                    continue;
                }

                Assert(result == expected, $"V2: {label} must become Color Theme = {row.Expected} (bool true if present).");
                Assert(HudThemeConfigMigration.Rewrite(result, out string again) == null && again == null,
                    "V2: a second run over the migrated " + label + " must not write.");
            }

            // No Color Theme key: nothing is written for it (the bind writes the Vanilla default); a stray
            // recolouring bool alone is still folded to true.
            Assert(HudThemeConfigMigration.Rewrite(HudThemeFile(""), out _) == null,
                "V2: a file with no Color Theme and no recolouring key must not write.");
            Assert(HudThemeConfigMigration.Rewrite(HudThemeFile(RecoloringBlock("true")), out _) == null,
                "V2: a missing Color Theme key must not be written by the migration.");
            string aloneFalse = HudThemeConfigMigration.Rewrite(HudThemeFile(RecoloringBlock("false")), out _);
            Assert(aloneFalse == HudThemeFile(RecoloringBlock("true")) && !aloneFalse.Contains("Color Theme"),
                "V2: with no Color Theme key only the retired bool is rewritten, and no Color Theme line appears.");
        }

        // StationHudConfigMigration carries LethalCCTV's [HUD] Hide HUD On CCTV Focus = false into
        // [Hide HUD] At Stations. That key defaulted to true, so an explicit false there was a player's choice and
        // carries over. A saved At Stations is the player's choice and always wins. The migration only reads LethalCCTV's
        // cfg; LethalCCTV drops its own line (CctvConfigSurfaceMigration). A [Visibility] Hide HUD On Terminal entry is
        // not read or rewritten. The fixtures freeze the entries literally, as BepInEx wrote them.
        private static string StationUiFile(string visibilityEntries) =>
            "[01 - General]\n\n" +
            "## Master plugin toggle.\n# Setting type: Boolean\n# Default value: true\nEnabled = true\n\n" +
            "[Hide HUD]\n\n" +
            visibilityEntries +
            "[07 - Player HUD]\n\n" +
            "## Scale of the replacement HUD.\n# Setting type: Single\n# Default value: 1\nPlayer HUD Scale = 1.25\n\n" +
            "[08 - Coverage]\n\n" +
            "Chat Coverage = Auto\n";

        private static string RetiredTerminalBlock(string value) =>
            "## Hide the HUD, control tips aside, while you use the ship terminal.\n# Setting type: Boolean\n" +
            "# Default value: false\nHide HUD On Terminal = " + value + "\n\n";

        private static string StationsBlock(string value) =>
            "## Hide the HUD while you use the ship terminal, the CCTV station, the ship turret, the facility mainframe " +
            "or the upgrades menu. Control tips stay.\n# Setting type: Boolean\n# Default value: true\n" +
            "At Stations = " + value + "\n\n";

        // What the migration writes for a carried value: the bare key line, no generated comment block.
        private static string CarriedStationsLine(string value) => "At Stations = " + value + "\n\n";

        private static string ShipTransitBlock(string value) =>
            "## Hide the HUD while the ship lands and takes off.\n# Setting type: Boolean\n" +
            "# Default value: false\nDuring Landing And Takeoff = " + value + "\n\n";

        private static string RetiredCctvFocusBlock(string value) =>
            "## Hide the HUD while you use the CCTV station.\n# Setting type: Boolean\n# Default value: true\n" +
            "Hide HUD On CCTV Focus = " + value + "\n\n";

        private static string CctvStationFile(string hudEntries) =>
            "[Ship Monitor]\n\n## Seconds each feed shows.\n# Setting type: Single\n# Default value: 8\n" +
            "[HUD]\n\n" +
            hudEntries +
            "[Diagnostics]\n\nLow Light Revision = 1\nMachine Vision Revision = 1\nFeed Quality Revision = 1\n";

        private static void AssertStationSectionsUntouched(string before, string after, string row)
        {
            foreach (string header in new[] { "[01 - General]", "[07 - Player HUD]", "[08 - Coverage]" })
            {
                string expected = ConfigSectionText(before, header);
                Assert(expected.Length > 0, "Fixture is missing section " + header);
                Assert(expected == ConfigSectionText(after, header), row + ": changed section " + header + ".");
            }
        }

        private static void AssertRewrites(string ui, string cctv, string expected, string row)
        {
            string result = StationHudConfigMigration.Rewrite(ui, cctv, out string summary);
            Assert(result == expected && summary != null, row + ": rewrote to\n" + result + "\nexpected\n" + expected);
            string again = StationHudConfigMigration.Rewrite(result, cctv, out string againSummary);
            Assert(again == null && againSummary == null, row + ": a second run over the result must not write.");
        }

        private static void AssertNoRewrite(string ui, string cctv, string row)
        {
            string result = StationHudConfigMigration.Rewrite(ui, cctv, out string summary);
            Assert(result == null && summary == null, row + ": nothing may be written, got\n" + result);
        }

        private static void TestStationHudCctvSavedFalseCarriesOver()
        {
            const string row = "CCTV saved false carries to [Hide HUD] At Stations = false (old CCTV default was true, so false was a player choice)";
            foreach (string saved in new[] { "false", "False", "FALSE" })
            {
                string cctv = CctvStationFile(RetiredCctvFocusBlock(saved));

                // The carried line goes right under [Hide HUD].
                string plain = StationUiFile(ShipTransitBlock("true"));
                AssertRewrites(plain, cctv,
                    plain.Replace("[Hide HUD]\n\n", "[Hide HUD]\n" + CarriedStationsLine("false")), row + " (" + saved + ")");
            }

            // No [Hide HUD] section at all: one is appended after a blank line.
            AssertRewrites("[01 - General]\n\nEnabled = true\n", CctvStationFile(RetiredCctvFocusBlock("false")),
                "[01 - General]\n\nEnabled = true\n\n[Hide HUD]\nAt Stations = false\n", row + " without a [Hide HUD] section");

            // An At Stations under another section is not this key.
            string elsewhere = StationUiFile(ShipTransitBlock("true")) + "\n[Other Mod]\n\nAt Stations = true\n";
            string carried = StationHudConfigMigration.Rewrite(elsewhere, CctvStationFile(RetiredCctvFocusBlock("false")), out _);
            Assert(carried == elsewhere.Replace("[Hide HUD]\n\n", "[Hide HUD]\n" + CarriedStationsLine("false")),
                row + ": an At Stations under another section must not count as the saved choice.");
        }

        private static void TestStationHudCctvSavedTrueCarriesNothing()
        {
            const string row = "CCTV saved true carries nothing: the new default (on) applies";
            string cctvTrue = CctvStationFile(RetiredCctvFocusBlock("true"));
            AssertNoRewrite(StationUiFile(ShipTransitBlock("true")), cctvTrue, row);

            // BepInEx keeps the last duplicate, so only a final false is a choice; a value that is no bool reads as the default.
            AssertNoRewrite(StationUiFile(ShipTransitBlock("true")),
                CctvStationFile(RetiredCctvFocusBlock("false") + RetiredCctvFocusBlock("true")), row + " (false then true)");
            AssertNoRewrite(StationUiFile(ShipTransitBlock("true")),
                CctvStationFile(RetiredCctvFocusBlock("banana")), row + " (not a bool)");
            Assert(StationHudConfigMigration.Rewrite(StationUiFile(ShipTransitBlock("true")),
                       CctvStationFile(RetiredCctvFocusBlock("true") + RetiredCctvFocusBlock("false")), out _) != null,
                row + ": true then false is a saved false and must carry.");
        }

        private static void TestStationHudMissingCctvKeyAppliesTheDefault(string root)
        {
            const string row = "CCTV key or LethalCCTV cfg missing: the new default (on) applies";
            string ui = StationUiFile(ShipTransitBlock("true"));
            AssertNoRewrite(ui, null, row + " (no LethalCCTV cfg)");
            AssertNoRewrite(ui, string.Empty, row + " (empty LethalCCTV cfg)");
            AssertNoRewrite(ui, CctvStationFile(string.Empty), row + " (no key in LethalCCTV [HUD])");
            AssertNoRewrite(ui, "[Other Mod]\n\nHide HUD On CCTV Focus = false\n", row + " (key under another section)");

            // Through the file path: with no LethalCCTV cfg beside it, a cfg that needs nothing stays byte-identical.
            ConfigFile config = WriteHudThemeConfig(root, ui, out string path);
            string hash = Sha256(path);
            Assert(!StationHudConfigMigration.MigrateSafely(config, new ManualLogSource())
                   && hash == Sha256(path) && config.ReloadCount == 0 && !File.Exists(Path.Combine(root, StationHudConfigMigration.CctvConfigFileName)),
                row + ": MigrateSafely must neither write nor reload, nor create the LethalCCTV cfg.");
        }

        // A [Visibility] section and its Hide HUD On Terminal are not read, removed or
        // rewritten, whatever LethalCCTV holds. A carried false still lands under [Hide HUD] beside it.
        private static void TestStationHudLegacyVisibilitySectionIsLeftAlone()
        {
            const string row = "the retired [Visibility] Hide HUD On Terminal is no longer ours";
            foreach (string saved in new[] { "false", "true" })
            {
                string legacy = "[Visibility]\n\n" + RetiredTerminalBlock(saved);
                string ui = StationUiFile(ShipTransitBlock("true")) + "\n" + legacy;

                foreach (string cctv in new[] { null, CctvStationFile(RetiredCctvFocusBlock("true")), CctvStationFile(string.Empty) })
                    AssertNoRewrite(ui, cctv, row + " (terminal " + saved + ")");

                string carried = StationHudConfigMigration.Rewrite(ui, CctvStationFile(RetiredCctvFocusBlock("false")), out _);
                Assert(carried == ui.Replace("[Hide HUD]\n\n", "[Hide HUD]\n" + CarriedStationsLine("false")),
                    row + ": a carried false must land under [Hide HUD] and leave [Visibility] byte-identical (terminal " + saved + ").");
            }
        }

        private static void TestStationHudExistingChoiceWins()
        {
            const string row = "existing [Hide HUD] At Stations kept: the player's choice wins";
            string cctvFalse = CctvStationFile(RetiredCctvFocusBlock("false"));
            string cctvTrue = CctvStationFile(RetiredCctvFocusBlock("true"));
            string transit = ShipTransitBlock("true");

            // A saved choice is not flipped by a CCTV false, and a saved false stays false next to a CCTV true.
            AssertNoRewrite(StationUiFile(StationsBlock("false") + transit), cctvFalse, row + " (saved false, CCTV false)");
            AssertNoRewrite(StationUiFile(StationsBlock("true") + transit), cctvFalse, row + " (saved true, CCTV false)");
            AssertNoRewrite(StationUiFile(StationsBlock("false") + transit), cctvTrue, row + " (saved false, CCTV true)");
            AssertNoRewrite(StationUiFile(transit + StationsBlock("true")), cctvFalse, row + " (saved true after the transit key)");
        }

        private static void TestStationHudMigrationIsIdempotent()
        {
            const string row = "idempotent: a second run changes nothing";
            string cctvFalse = CctvStationFile(RetiredCctvFocusBlock("false"));
            string transit = ShipTransitBlock("false");
            string[] uiInputs =
            {
                StationUiFile(transit),
                "[01 - General]\n\nEnabled = true\n",
                string.Empty,
            };
            foreach (string cctv in new[] { cctvFalse, null })
            {
                foreach (string ui in uiInputs)
                {
                    string first = StationHudConfigMigration.Rewrite(ui, cctv, out _);
                    if (first == null)
                        continue;
                    Assert(StationHudConfigMigration.Rewrite(first, cctv, out string summary) == null && summary == null,
                        row + ": a second run over\n" + first + "\nwrote again (LethalCCTV cfg " + (cctv == null ? "absent" : "still holds false") + ").");
                }
            }
        }

        private static void TestStationHudMigrationKeepsOtherEntriesAndLineEndings()
        {
            const string row = "surrounding sections and the ship-transit key untouched; CRLF kept";
            string ui = StationUiFile(ShipTransitBlock("true")).Replace("\n", "\r\n");
            string cctv = CctvStationFile(RetiredCctvFocusBlock("false")).Replace("\n", "\r\n");

            string result = StationHudConfigMigration.Rewrite(ui, cctv, out string summary);

            Assert(result != null && summary != null, row + ": the CRLF file must migrate.");
            Assert(result == StationUiFile(ShipTransitBlock("true")).Replace("[Hide HUD]\n\n", "[Hide HUD]\n" + CarriedStationsLine("false")).Replace("\n", "\r\n"),
                row + ": expected the carried false under [Hide HUD] and everything else byte-identical, got\n" + result);
            AssertContains(result, "During Landing And Takeoff = true\r\n");
            AssertStationSectionsUntouched(ui, result, row);
            AssertDoesNotContain(result.Replace("\r\n", string.Empty), "\n");
            Assert(result.EndsWith("\r\n", StringComparison.Ordinal), row + ": the file must still end in a newline.");

            // The appended [Hide HUD] section uses the file's own (CRLF) line endings too.
            string lf = "[01 - General]\n\nEnabled = true\n";
            string appended = StationHudConfigMigration.Rewrite(lf.Replace("\n", "\r\n"), cctv, out _);
            Assert(appended == "[01 - General]\r\n\r\nEnabled = true\r\n\r\n[Hide HUD]\r\nAt Stations = false\r\n",
                row + ": an appended [Hide HUD] section must use the file's own line endings.");
        }

        private static void TestStationHudMigrateSafelyNeverWritesTheCctvCfg(string root)
        {
            const string row = "MigrateSafely never writes the LethalCCTV cfg";
            Directory.CreateDirectory(root);
            string uiPath = Path.Combine(root, HudThemeCfgName);
            string cctvPath = Path.Combine(root, StationHudConfigMigration.CctvConfigFileName);
            File.WriteAllText(uiPath, StationUiFile(ShipTransitBlock("true")).Replace("\n", "\r\n"));
            File.WriteAllText(cctvPath, CctvStationFile(RetiredCctvFocusBlock("false")).Replace("\n", "\r\n"));
            string cctvHash = Sha256(cctvPath);
            byte[] cctvBytes = File.ReadAllBytes(cctvPath);
            var config = new ConfigFile { ConfigFilePath = uiPath };
            var log = new ManualLogSource();

            bool wrote = StationHudConfigMigration.MigrateSafely(config, log);

            Assert(wrote, row + ": the Y4NGZUI cfg needed a rewrite.");
            Assert(cctvHash == Sha256(cctvPath) && cctvBytes.AsSpan().SequenceEqual(File.ReadAllBytes(cctvPath)),
                row + ": the LethalCCTV cfg changed; LethalCCTV drops its own retired line.");
            Assert(Directory.GetFiles(root).Length == 2, row + ": the migration must create no backup or other file beside the two cfgs.");
            AssertEntries(uiPath,
                ("01 - General", "Enabled", "true"),
                ("Hide HUD", "At Stations", "false"),
                ("Hide HUD", "During Landing And Takeoff", "true"),
                ("07 - Player HUD", "Player HUD Scale", "1.25"),
                ("08 - Coverage", "Chat Coverage", "Auto"));
            Assert(log.Warnings.Count == 0 && log.Errors.Count == 0, row + ": the migration logged a problem.");

            // Nothing to migrate: both cfgs stay byte-identical.
            string uiHash = Sha256(uiPath);
            Assert(!StationHudConfigMigration.MigrateSafely(config, new ManualLogSource())
                   && uiHash == Sha256(uiPath) && cctvHash == Sha256(cctvPath),
                row + ": a second run must write neither cfg.");
        }

        private static void TestStationHudMigrateSafelyReloadsOnceAndLeavesTheCarriedFalse(string root)
        {
            const string row = "MigrateSafely reloads once; the rewritten cfg holds the carried false that Bind then reads";
            Directory.CreateDirectory(root);
            string uiPath = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(uiPath, StationUiFile(ShipTransitBlock("true")));
            File.WriteAllText(Path.Combine(root, StationHudConfigMigration.CctvConfigFileName),
                CctvStationFile(RetiredCctvFocusBlock("false")));
            var config = new ConfigFile { ConfigFilePath = uiPath };
            var log = new ManualLogSource();

            Assert(StationHudConfigMigration.MigrateSafely(config, log), row + ": the first run must write.");
            Assert(config.ReloadCount == 1, row + ": the first run must reload exactly once, after writing (reloads: " + config.ReloadCount + ").");
            Assert(ReadEntries(uiPath)[("Hide HUD", "At Stations")] == "false",
                row + ": the file the reload reads must hold At Stations = false.");
            Assert(log.Infos.Count == 1 && log.Warnings.Count == 0 && log.Errors.Count == 0,
                row + ": expected one info line and no warning or error.");

            Assert(!StationHudConfigMigration.MigrateSafely(config, log) && config.ReloadCount == 1,
                row + ": a second run, with the LethalCCTV false still there, must not write or reload.");
            Assert(ReadEntries(uiPath)[("Hide HUD", "At Stations")] == "false",
                row + ": a second run must keep the carried false.");
        }

        private static void TestStationHudNoUiCfgYetStillCarries(string root)
        {
            const string row = "no Y4NGZUI cfg yet: a CCTV false still carries, written on the first run";
            Directory.CreateDirectory(root);
            string uiPath = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(Path.Combine(root, StationHudConfigMigration.CctvConfigFileName),
                CctvStationFile(RetiredCctvFocusBlock("false")));
            var config = new ConfigFile { ConfigFilePath = uiPath };

            Assert(StationHudConfigMigration.MigrateSafely(config, new ManualLogSource()) && config.ReloadCount == 1,
                row + ": the first run must create the cfg and reload once.");
            AssertEntries(uiPath, ("Hide HUD", "At Stations", "false"));

            // No cfg and nothing to carry: no file appears.
            string emptyRoot = root + "-nothing";
            Directory.CreateDirectory(emptyRoot);
            string emptyPath = Path.Combine(emptyRoot, HudThemeCfgName);
            var untouched = new ConfigFile { ConfigFilePath = emptyPath };
            Assert(!StationHudConfigMigration.MigrateSafely(untouched, new ManualLogSource()) && !File.Exists(emptyPath)
                   && untouched.ReloadCount == 0,
                row + ": with nothing to carry no cfg may be created.");
        }

        private static void TestStationHudMigrateSafelyNeverThrows(string root)
        {
            const string row = "MigrateSafely never throws: a failed reload is one warning, a missing config is a no-op";
            Directory.CreateDirectory(root);
            string uiPath = Path.Combine(root, HudThemeCfgName);
            File.WriteAllText(uiPath, StationUiFile(ShipTransitBlock("true")));
            File.WriteAllText(Path.Combine(root, StationHudConfigMigration.CctvConfigFileName),
                CctvStationFile(RetiredCctvFocusBlock("false")));
            var config = new ConfigFile { ConfigFilePath = uiPath, ThrowOnReload = true };
            var log = new ManualLogSource();

            StationHudConfigMigration.MigrateSafely(config, log);

            Assert(log.Warnings.Count == 1 && log.Errors.Count == 0, row + ": a reload failure must be exactly one warning.");
            Assert(!StationHudConfigMigration.MigrateSafely(null, log), row + ": a null ConfigFile must be a quiet no-op.");
            Assert(!StationHudConfigMigration.MigrateSafely(new ConfigFile(), log) && log.Warnings.Count == 1,
                row + ": a ConfigFile with no path must be a quiet no-op.");
        }

        private static void TestCctvOrphanLineIsRemovedByItsOwnMigration(string root)
        {
            const string row = "CCTV orphan Hide HUD On CCTV Focus line and its comment block removed; other [HUD]/sections untouched; idempotent";
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, StationHudConfigMigration.CctvConfigFileName);
            string before = CctvStationFile(RetiredCctvFocusBlock("false") + "Some Future Key = 3\n\n");
            File.WriteAllText(path, before);
            byte[] original = File.ReadAllBytes(path);
            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();

            Bootstrap.CctvConfigSurfaceMigration.Migrate(config, log);

            // LethalCCTV's rewrite re-emits every entry and drops all generated comments, so the proof is the exact
            // entry set (the unknown [HUD] key and the [Diagnostics] markers survive) and that the retired block is gone.
            string result = File.ReadAllText(path);
            AssertEntries(path,
                ("HUD", "Some Future Key", "3"),
                ("Diagnostics", "Low Light Revision", "1"),
                ("Diagnostics", "Machine Vision Revision", "1"),
                ("Diagnostics", "Feed Quality Revision", "1"));
            AssertDoesNotContain(result, "Hide HUD On CCTV Focus");
            AssertDoesNotContain(result, "Hide the HUD while you use the CCTV station");
            Assert(config.ReloadCount == 1 && log.Warnings.Count == 0 && log.Errors.Count == 0,
                row + ": expected one reload and no warning or error (reloads: " + config.ReloadCount + ").");
            Assert(original.AsSpan().SequenceEqual(File.ReadAllBytes(path + ".pre-station-hud.bak")),
                row + ": the backup must hold the file as it was.");

            string hash = Sha256(path);
            Bootstrap.CctvConfigSurfaceMigration.Migrate(config, new ManualLogSource());
            Assert(hash == Sha256(path) && config.ReloadCount == 1, row + ": a second run must not write or reload.");

            // A cfg that never held the key is left alone, backup and all.
            string cleanRoot = root + "-clean";
            Directory.CreateDirectory(cleanRoot);
            string cleanPath = Path.Combine(cleanRoot, StationHudConfigMigration.CctvConfigFileName);
            File.WriteAllText(cleanPath, CctvStationFile("Some Future Key = 3\n\n"));
            string cleanHash = Sha256(cleanPath);
            var cleanConfig = new ConfigFile { ConfigFilePath = cleanPath };
            Bootstrap.CctvConfigSurfaceMigration.Migrate(cleanConfig, new ManualLogSource());
            Assert(cleanHash == Sha256(cleanPath) && cleanConfig.ReloadCount == 0 && Directory.GetFiles(cleanRoot).Length == 1,
                row + ": a cfg without the retired key must stay byte-identical with no backup.");
        }

        private static string Target(string root) => Path.Combine(root, "com.y4ngz.company.cfg");

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return Convert.ToHexString(sha.ComputeHash(stream));
        }

        private static void AssertContains(string value, string expected) =>
            Assert(value.Contains(expected, StringComparison.Ordinal), "Missing expected text: " + expected);

        private static void AssertDoesNotContain(string value, string unexpected) =>
            Assert(!value.Contains(unexpected, StringComparison.Ordinal), "Unexpected text remained: " + unexpected);
    }
}
