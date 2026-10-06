using System;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.ShipSystems;
using Y4NGZCompany.ShipSystems.Takeover;
using Y4NGZCompany.Core;
using Y4NGZCore.Configuration;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "Y4NGZCompany-MigrationTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                TestShipPlayerSchema(Path.Combine(root,"ship-player-v2"));
                TestLegacyMigrationAndPrecedence(root);
                TestRepeatRunIsStable(root);
                TestExplicitConfigResetDoesNotReimportLegacy(root);
                TestSchema2ConfigDoesNotReimportLegacy(Path.Combine(root, "schema2"));
                TestSchema3PrunesFixedSurfaceBindings(Path.Combine(root, "schema3"));
                TestLegacyCompletionStampSurvivesConfigReset(Path.Combine(root, "legacy-stamp"));
                TestSchema8RetiresContainmentTracking(Path.Combine(root, "schema8-containment"));
                TestSchema10ImportsEladsHudSettings(Path.Combine(root, "schema10-elads-hud"));
                TestSchema12RetiresStaggerAccumulatorKeys(Path.Combine(root, "schema12-stagger-bar"));
                TestSchema13RenamesBedVolumeToGround(Path.Combine(root, "schema13-ground-atmos"));
                TestSchema13PrefersExistingGroundVolume(Path.Combine(root, "schema13-ground-wins"));
                TestSchema14RepointsMonitorRowContent(Path.Combine(root, "schema14-row-content"));
                TestSchema14KeepsDeliberateDeselection(Path.Combine(root, "schema14-row-deselected"));
                TestSchema14LeavesCurrentNamesAlone(Path.Combine(root, "schema14-row-current"));
                TestSchema15RetiresWasteDisposalBurnCurve(Path.Combine(root, "schema15-waste-burn"));
                TestSchema16PlainSections(Path.Combine(root, "schema16-plain-sections"));
                TestSchema17RetiresDecisionCore(Path.Combine(root, "schema17-decision-core"));
                TestReloadFailureCannotEscape(Path.Combine(root, "failure"));
                TestLocalDataDirectoryMigration(Path.Combine(root, "local-data-dirs"));
                TestShipSystemsLegacyValuesAreLeftForTheShipSystemsPlugin(
                    Path.Combine(root, "shipsystems-handoff"));
                TestMonitorTakeoverLegacyValuesAreLeftForTheTakeoverPlugin(
                    Path.Combine(root, "monitortakeover-handoff"));
                TestWasteDisposalSurvivesTheMonitorTakeoverRefusal(
                    Path.Combine(root, "waste-disposal-not-takeover"));
                TestShipSystemsSplitImport(Path.Combine(root, "split-ship"));
                TestMonitorTakeoverSplitImport(Path.Combine(root, "split-monitor"));
                TestSplitImportWithNoLegacySources(Path.Combine(root, "split-empty"));
                TestAlreadyMigratedSplitConfigIsUntouched(Path.Combine(root, "split-stamped"));
                TestTakeoverSchema1PlainSections(Path.Combine(root, "714-takeover-plain"));
                TestTakeoverSchema1StampsAFreshConfig(Path.Combine(root, "714-takeover-fresh"));
                TestTakeoverPreSplitProfileLandsInPlainSections(Path.Combine(root, "714-takeover-presplit"));
                TestTakeoverSchema2RenamesPlainKeys(Path.Combine(root, "861-takeover-v2"));
                TestTakeoverSchema2LeavesCurrentNamesAlone(Path.Combine(root, "861-takeover-current"));
                TestShipSystemsSectionRename(Path.Combine(root, "684-rename"));
                TestShipSystemsSectionRenameMergesOntoCurrentNames(Path.Combine(root, "684-merge"));
                TestShipSystemsCurrentSectionNamesAreLeftAlone(Path.Combine(root, "684-current"));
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

        private static void TestLegacyMigrationAndPrecedence(string root)
        {
            Paths.ConfigPath = root;
            File.WriteAllText(Path.Combine(root, "com.lawson.lethalcctv.cfg"),
                "[Phase 1.8 Room-Aware Placement]\n" +
                "Gate A Diagnostic Only = true\n" +
                "Camera Budget Cap = 24\n");
            File.WriteAllText(Path.Combine(root, "com.lawsonwww.bundy.cfg"),
                "[Spawning]\nEnabled = true\n");
            File.WriteAllText(Path.Combine(root, "com.y4ngz.upgrades.cfg"),
                "[Reactive Audio]\n" +
                "Volume = 0.5\n\n" +
                "[UI]\n" +
                "Color Theme = Green\n" +
                "Vanilla UI Recoloring Enabled = true\n" +
                "Runtime Theme Sweeps Enabled = false\n" +
                "Tooltip Overlay Scale = 2\n");
            File.WriteAllText(Path.Combine(root, "Y4NGZ_UITheme.cfg"),
                "[UI]\n" +
                "Color Theme = Blue\n" +
                "Runtime Theme Sweep Interval Seconds = 12\n");
            File.WriteAllText(Target(root),
                "[11 - Blackout Audit - Risk C]\n" +
                "BreakerCount = 9\n\n" +
                "[31 - Defuse - Risk C]\n" +
                "ExplosionRadiusMeters = 6\n\n" +
                "[01 - Contract Selection]\n" +
                "Payload.Weight = 9\n\n" +
                "[Contracts]\n" +
                "DefaultContractWeights = None=4,Blacksite=2,Payload=6\n" +
                "MoonWhitelistByContract = None=Titan;Payload=Titan,Artifice;Blacksite=Rend\n" +
                "InteriorBlacklistByContract = Defuse=FacilityFlow\n" +
                "MoonContractWeights = Titan:Payload=8\n" +
                "ConstellationContractWeights = Orion:Survey=5\n\n" +
                "[Contract Balance]\n" +
                "BlackoutBreakerCountByTier = D=1,C=1,B=2,A=3,S=3\n" +
                "RewardPenaltyPercentByTier = D=10,C=15,B=20,A=25,S=30\n\n" +
                "[Defuse]\n" +
                "ExplosionRadius = 12\n" +
                "InteractDistance = 4\n\n" +
                "[Dead Drop]\n" +
                "ExplosionRadius = 18\n\n" +
                "[Blacksite]\n" +
                "DrillDurationSeconds = 77\n" +
                "GatePrefabName = RetiredGate\n\n" +
                "[Battery]\n" +
                "Hits To Break = 12\n" +
                "Restore Hold Seconds = 9\n\n" +
                "[Fuel]\n" +
                "Tank Size = 222\n\n" +
                "[Terminal]\n" +
                "Menu Title = MIGRATED TERMINAL\n" +
                "Ship Upgrade Cost = 777\n" +
                "Ship Upgrades Keyword = retired\n\n" +
                "[Category.Tools]\n" +
                "Enabled = false\n\n" +
                "[State]\n" +
                "MaskManAlreadyTriggered = true\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(Target(root));
            AssertContains(result, "[00 - Migration]");
            AssertContains(result, CurrentSchemaLine);
            // #694 (schema v16): the numbered Contracted schema funnels on into plain
            // sections — per-contract sections, tier-table values, renamed keys.
            AssertContains(result, "[Blackout Audit]");
            AssertContains(result, "Breakers Required By Risk = C=9, B=2, A=3, S=3");
            AssertContains(result, "[Payload]");
            AssertContains(result, "Selection Weight = 9");
            AssertContains(result, "No Contract Weight = 4");
            AssertDoesNotContain(result, "None.MoonAllowList");
            AssertContains(result, "[Shadow Raid]");
            AssertContains(result, "Selection Weight = 2");
            AssertContains(result, "Moon Allow List = Titan,Artifice");
            AssertContains(result, "Moon Allow List = Rend");
            AssertContains(result, "Interior Deny List = FacilityFlow");
            AssertDoesNotContain(result, "[02 - Contract Selection - Scoped Weights]");
            AssertContains(result, "Moon Contract Weights = Titan:Payload=8");
            AssertContains(result, "Constellation Contract Weights = Orion:Survey=5");
            AssertDoesNotContain(result, "[03 - Contract Rewards]");
            AssertContains(result, "Reward And Penalty Percent By Risk = D=10,C=15,B=20,A=25,S=30");
            AssertContains(result, "Explosion Radius Meters = 6");
            AssertContains(result, "Interact Distance Meters = 4");
            AssertContains(result, "Drill Duration Seconds By Risk = C=77, B=77, A=77, S=77");
            AssertContains(result, "[78 - Ship Systems - Battery]");
            AssertContains(result, "Hits To Break = 12");
            AssertContains(result, "[78 - Ship Systems - Fuel]");
            AssertContains(result, "Tank Size = 222");
            AssertContains(result, "[74 - Terminal - Shared]");
            AssertContains(result, "Menu Title = MIGRATED TERMINAL");
            AssertContains(result, "[77 - Ship Upgrades - Prices]");
            AssertContains(result, "Ship Upgrade Cost = 777");
            AssertContains(result, "[76 - Shop - Category Tools]");
            AssertContains(result, "Enabled = false");
            AssertContains(result, "[81 - CCTV - Camera Selection]");
            AssertContains(result, "Camera Budget Cap = 24");
            // v16 retires the Bundy tuning sections outright.
            AssertDoesNotContain(result, "[Spawning]");
            AssertContains(result, "[05 - Audio]");
            AssertContains(result, "Volume = 0.5");
            AssertContains(result, "[06 - UI Theme]");
            AssertContains(result, "Color Theme = Green");
            AssertContains(result, "Vanilla UI Recoloring Enabled = true");
            AssertContains(result, "Runtime Theme Sweep Interval Seconds = 12");
            AssertDoesNotContain(result, "Tooltip Overlay Scale");
            Assert(!File.Exists(Path.Combine(root, "Y4NGZ_UITheme.cfg")),
                "Standalone UITheme config was not retired by the v6 migration.");
            Assert(File.Exists(Path.Combine(root, "Y4NGZ_UITheme.cfg.pre-schema-v6.bak")),
                "Standalone UITheme retirement backup is missing.");
            AssertDoesNotContain(result, "Gate A Diagnostic Only");
            AssertDoesNotContain(result, "[Phase 1.8 Room-Aware Placement]");
            // [Defuse] and [Contracts] are PRESENT again since v16 — as the plain
            // Contracted sections, not the legacy monolith ones. The legacy keys they
            // used to carry must still be gone in their old spellings.
            AssertContains(result, "[Defuse]");
            AssertContains(result, "[Contracts]");
            AssertDoesNotContain(result, "ExplosionRadius = ");
            AssertDoesNotContain(result, "DefaultContractWeights");
            AssertDoesNotContain(result, "[Dead Drop]");
            AssertDoesNotContain(result, "[Blacksite]");
            AssertDoesNotContain(result, "GatePrefabName");
            AssertDoesNotContain(result, "[Contract Balance]");
            AssertDoesNotContain(result, "Restore Hold Seconds");
            AssertDoesNotContain(result, "Ship Upgrades Keyword");
            AssertDoesNotContain(result, "[Category.Tools]");
            AssertDoesNotContain(result, "[State]");
            Assert(File.Exists(Path.Combine(root, "com.y4ngz.company.migration.complete")), "Migration stamp was not created.");
            Assert(Directory.GetFiles(
                root,
                $"com.y4ngz.company.cfg.pre-schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion}-*.bak").Length == 1, "Migration backup was not created.");
            Assert(config.ReloadCount == 1, "Successful migration should reload exactly once.");
            Assert(log.Errors.Count == 0, "Successful migration emitted an error.");
        }

        private static void TestRepeatRunIsStable(string root)
        {
            string before = Sha256(Target(root));
            var config = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, new ManualLogSource());
            string after = Sha256(Target(root));
            Assert(before == after, "Second run rewrote a completed schema.");
            Assert(config.ReloadCount == 0, "Second run should not reload an unchanged config.");
        }

        private static void TestExplicitConfigResetDoesNotReimportLegacy(string root)
        {
            File.Delete(Target(root));
            var config = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertDoesNotContain(result, "Gate A Diagnostic Only");
            AssertDoesNotContain(result, "Camera Budget Cap = 24");
            AssertDoesNotContain(result, "[Spawning]");
        }

        private static void TestSchema2ConfigDoesNotReimportLegacy(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Path.Combine(root, "com.lawson.lethalcctv.cfg"),
                "[Phase 1.8 Room-Aware Placement]\nCamera Budget Cap = 24\n");
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 2\nLegacySourceFingerprint = prior\n\n" +
                "[Battery]\nHits To Break = 14\nRestore Hold Seconds = 9\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertContains(result, "[78 - Ship Systems - Battery]");
            AssertContains(result, "Hits To Break = 14");
            AssertDoesNotContain(result, "Camera Budget Cap = 24");
            AssertDoesNotContain(result, "Restore Hold Seconds");
        }

        private static void TestSchema3PrunesFixedSurfaceBindings(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 3\nLegacySourceFingerprint = prior\n\n" +
                "[01 - Contract Selection]\n" +
                "None.Weight = 2\n" +
                "None.UnlockAtCompletedQuota = 5\n" +
                "None.MoonAllowList = Titan\n" +
                "None.MoonDenyList = Artifice\n" +
                "None.ConstellationAllowList = Orion\n" +
                "None.ConstellationDenyList = Atlas\n" +
                "None.InteriorAllowList = FacilityFlow\n" +
                "None.InteriorDenyList = MansionFlow\n\n" +
                "[70 - Quota Progression - Shared]\n" +
                "ConfiguredMilestones = 1,3,5\n" +
                "EnableQuotaProgression = true\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertContains(result, "No Contract Weight = 2");
            AssertContains(result, "EnableQuotaProgression = true");
            AssertDoesNotContain(result, "None.UnlockAtCompletedQuota");
            AssertDoesNotContain(result, "None.MoonAllowList");
            AssertDoesNotContain(result, "None.MoonDenyList");
            AssertDoesNotContain(result, "None.ConstellationAllowList");
            AssertDoesNotContain(result, "None.ConstellationDenyList");
            AssertDoesNotContain(result, "None.InteriorAllowList");
            AssertDoesNotContain(result, "None.InteriorDenyList");
            AssertDoesNotContain(result, "ConfiguredMilestones");
        }

        private static void TestLegacyCompletionStampSurvivesConfigReset(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Path.Combine(root, "com.lawson.lethalcctv.cfg"),
                "[Phase 1.8 Room-Aware Placement]\nCamera Budget Cap = 24\n");
            File.WriteAllText(Path.Combine(root, "com.y4ngz.company.migration-v2.complete"),
                "schema=2\nlegacyFingerprint=prior\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertDoesNotContain(result, "Camera Budget Cap = 24");
            Assert(File.Exists(Path.Combine(root, "com.y4ngz.company.migration.complete")),
                "Schema v6 completion stamp was not created after a reset protected by the v2 stamp.");
        }

        private static void TestSchema8RetiresContainmentTracking(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 8\nLegacySourceFingerprint = prior\n\n" +
                "[40 - Containment Breach - Shared]\nEnhancedTracking = false\n\n" +
                "[41 - Containment Breach - Risk C]\nWaveCount = 7\nWaveDurationSeconds = 47\nEnemiesPerWave = 3\nEnemyNames = Spider,Slime\n\n" +
                "[42 - Containment Breach - Risk B]\nWaveCount = 6\nWaveDurationSeconds = 61\nEnemiesPerWave = 4\nEnemyNames = Crawler\n\n" +
                "[43 - Containment Breach - Risk A]\nWaveCount = 5\nWaveDurationSeconds = 79\nEnemiesPerWave = 5\nEnemyNames = Jester\n\n" +
                "[44 - Containment Breach - Risk S]\nWaveCount = 4\nWaveDurationSeconds = 93\nEnemiesPerWave = 6\nEnemyNames = Coil-head\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertDoesNotContain(result, "EnhancedTracking");
            AssertDoesNotContain(result, "EnemyNames");
            // v16 folds the four per-risk sections into tier tables; Enemies Per Wave
            // takes the C tier as its single-value representative.
            AssertContains(result, "[Containment Breach]");
            AssertContains(result, "Waves By Risk = C=7, B=6, A=5, S=4");
            AssertContains(result, "Wave Duration Seconds By Risk = C=47, B=61, A=79, S=93");
            AssertContains(result, "Enemies Per Wave = 3");
            AssertDoesNotContain(result, "[41 - Containment Breach - Risk C]");
            AssertDoesNotContain(result, "EnemiesPerWave = 4");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v9 containment migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v9 repeat should not reload config.");
        }

        private static void TestSchema10ImportsEladsHudSettings(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 10\nLegacySourceFingerprint = prior\n\n" +
                "[06 - UI Theme]\nPlayer HUD Scale = 1.2\n");
            string eladsPath = Path.Combine(root, "me.eladnlg.customhud.cfg");
            File.WriteAllText(eladsPath,
                "[General]\n" +
                "HUDScale = 0.9\n" +
                "HideHealthbarAutomatically = false\n" +
                "HealthbarHideDelay = 6\n" +
                "FlashlightBattery = Separate\n" +
                "DetailedStamina = Full\n" +
                "DisplayTimeLeft = false\n" +
                "HidePlanetInfo = true\n" +
                "UnrelatedEladsKey = keep external only\n");
            string externalBefore = Sha256(eladsPath);

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertContains(result, "Player HUD Scale = 1.2");
            AssertContains(result, "Player HUD Auto Hide Health = false");
            AssertContains(result, "Player HUD Health Hide Delay = 6");
            AssertContains(result, "Player HUD Pocket Flashlight Mode = Separate");
            AssertContains(result, "Player HUD Stamina Detail = Full");
            AssertContains(result, "Player HUD Display Battery Time = false");
            AssertContains(result, "Player HUD Show Planet Information = False");
            AssertDoesNotContain(result, "UnrelatedEladsKey");
            Assert(File.Exists(eladsPath), "EladsHUD source config was removed during scoped import.");
            Assert(externalBefore == Sha256(eladsPath), "EladsHUD source config was modified during scoped import.");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v11 EladsHUD import was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v11 repeat should not reload config.");
        }

        // Schema v12 (#288): Bundy's rolling stagger-damage accumulator became a stagger bar. Both
        // accumulator keys describe a mechanism that no longer exists and are RETIRED rather than
        // remapped. The sibling [Combat] overrides in the same section must survive untouched —
        // that is the half a section-wide removal would quietly break.
        private static void TestSchema12RetiresStaggerAccumulatorKeys(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 11\nLegacySourceFingerprint = prior\n\n" +
                "[Combat]\n" +
                "StaggerKnockdownDamageThreshold = 6\n" +
                "StaggerDamageAccumWindowSeconds = 10\n" +
                "KnockdownImmunitySeconds = 45\n" +
                "StaggerKnockdownImpactSlowdown = 0.8\n" +
                "BasicAttackRange = 3.5\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertDoesNotContain(result, "StaggerKnockdownDamageThreshold");
            AssertDoesNotContain(result, "StaggerDamageAccumWindowSeconds");
            // v16: the curated survivor moves to The Stranger with its customized value;
            // the retired [Combat] micro-tuning siblings are gone with their section.
            AssertContains(result, "[The Stranger]");
            AssertContains(result, "Knockdown Immunity Seconds = 45");
            AssertDoesNotContain(result, "StaggerKnockdownImpactSlowdown");
            AssertDoesNotContain(result, "BasicAttackRange");
            AssertDoesNotContain(result, "[Combat]");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v12 stagger-bar migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v12 repeat should not reload config.");
        }

        private static void TestSchema13RenamesBedVolumeToGround(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 12\nLegacySourceFingerprint = prior\n\n" +
                "[05 - Audio]\n" +
                "Bed Volume = 0.42\n" +
                "Bed Crossfade Seconds = 8\n" +
                "Sting Spawn Max Seconds = 7\n" +
                "Sting Volume = 0.8\n" +
                "Spot Min Gap Seconds = 30\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            // The tuned value carries across the rename rather than resetting.
            AssertContains(result, "Ground Volume = 0.42");
            AssertDoesNotContain(result, "Bed Volume");
            // Unrelated audio keys keep their customized values.
            AssertContains(result, "Sting Volume = 0.8");
            AssertContains(result, "Spot Min Gap Seconds = 30");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v13 ground/atmos migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v13 repeat should not reload config.");
        }

        /// <summary>
        /// A player already running the new key must not have it clobbered by a stale
        /// "Bed Volume" left behind in the same file.
        /// </summary>
        private static void TestSchema13PrefersExistingGroundVolume(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 12\nLegacySourceFingerprint = prior\n\n" +
                "[05 - Audio]\n" +
                "Bed Volume = 0.42\n" +
                "Ground Volume = 0.77\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, "Ground Volume = 0.77");
            AssertDoesNotContain(result, "Bed Volume");
        }

        /// <summary>
        /// The shipped v13 defaults. This is the case that mattered: every
        /// install, fresh or migrated, carried `Clearance, Route, Crew`, and
        /// because neither retired name selected anything the orbit row could
        /// only ever show the crew page.
        /// </summary>
        private static void TestSchema14RepointsMonitorRowContent(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 13\nLegacySourceFingerprint = prior\n\n" +
                "[78 - Ship Systems - Monitor Row Content]\n" +
                "OrbitContent = Clearance, Route, Crew\n" +
                "LandedContent = Operations, BatteryAlert, Escalation, Crew\n" +
                "PaAnnouncements = WELCOME ABOARD\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            // Both retired orbit names collapse onto the one page that replaced
            // them, without becoming "Save, Save".
            AssertContains(result, "OrbitContent = Save, Crew");
            AssertContains(result, "LandedContent = Crew");
            AssertDoesNotContain(result, "Clearance");
            AssertDoesNotContain(result, "Route");
            AssertDoesNotContain(result, "Operations");
            AssertDoesNotContain(result, "BatteryAlert");
            // A neighbouring key in the same section keeps its customized value.
            AssertContains(result, "PaAnnouncements = WELCOME ABOARD");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v14 monitor row content migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v14 repeat should not reload config.");
        }

        /// <summary>
        /// A player who deselected the live page keeps it deselected. Rewriting
        /// an emptied list to the new default would turn a page back on that
        /// they had deliberately turned off.
        /// </summary>
        private static void TestSchema14KeepsDeliberateDeselection(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 13\nLegacySourceFingerprint = prior\n\n" +
                "[78 - Ship Systems - Monitor Row Content]\n" +
                "OrbitContent = Route\n" +
                "LandedContent = Operations, BatteryAlert\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            // Route had a successor, so it still selects a page.
            AssertContains(result, "OrbitContent = Save");
            // The retired surface pages did not; their content moved to the
            // belts, which have their own setting and are on by default.
            AssertContains(result, "LandedContent = None");
        }

        /// <summary>
        /// An install already on the new names is left exactly alone, including
        /// one that had turned everything off.
        /// </summary>
        private static void TestSchema14LeavesCurrentNamesAlone(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 13\nLegacySourceFingerprint = prior\n\n" +
                "[78 - Ship Systems - Monitor Row Content]\n" +
                "OrbitContent = Save\n" +
                "LandedContent = None\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, "OrbitContent = Save");
            AssertContains(result, "LandedContent = None");
        }

        private static void TestSchema15RetiresWasteDisposalBurnCurve(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 14\nLegacySourceFingerprint = prior\n\n" +
                "[70 - Waste Disposal - Shared]\n" +
                "FixtureWidthMeters = 2.7\n" +
                "BaseBurnDurationSeconds = 14\n" +
                "BurnSecondsPerScrapValue = 0.12\n" +
                "MaxBurnDurationSeconds = 90\n" +
                "RepairHoldSeconds = 5\n" +
                "MalfunctionIntervalMinSeconds = 30\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);
            AssertDoesNotContain(result, "BaseBurnDurationSeconds");
            AssertDoesNotContain(result, "BurnSecondsPerScrapValue");
            AssertDoesNotContain(result, "MaxBurnDurationSeconds");
            // v16: fixture geometry is a retired implementation constant; the two
            // player-facing keys move to the plain Waste Disposal section.
            AssertDoesNotContain(result, "FixtureWidthMeters");
            AssertContains(result, "[Waste Disposal]");
            AssertContains(result, "Repair Hold Seconds = 5");
            AssertContains(result, "Malfunction Interval Min Seconds = 30");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v15 Waste Disposal migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v15 repeat should not reload config.");
        }

        /// <summary>
        /// #694 (schema v16): the numbered schema itself retires. A customized v15
        /// profile must land on the plain-section schema with every surviving value
        /// intact — per-contract selection keys in their contract's section, per-risk
        /// sections folded into tier tables, the death-penalty boolean pair read back
        /// as a mode, the curated Stranger keys moved, the Contracted-owned numbered
        /// sections and the Bundy tuning surface purged, and the other plugins'
        /// orphaned sections (their importers' recovery inputs) left alone.
        /// </summary>
        private static void TestSchema16PlainSections(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = 15\nLegacySourceFingerprint = prior\n\n" +
                "[01 - Contract Selection]\n" +
                "None.Weight = 5\n" +
                "Survey.Weight = 3\n" +
                "Survey.UnlockAtCompletedQuota = 2\n" +
                "Survey.MoonDenyList = Titan\n\n" +
                "[03 - Contract Rewards]\n" +
                "RewardPenaltyPercentByTier = D=11,C=12,B=13,A=14,S=15\n\n" +
                "[04 - Quota Overhaul]\n" +
                "StartingQuota = 321\n" +
                "DeathPenaltyEnabled = true\n" +
                "DeathPenaltyDynamic = false\n" +
                "DeathPenaltyThreshold = 0.31\n\n" +
                "[21 - Survey - Risk C]\nDroneCount = 2\n\n" +
                "[22 - Survey - Risk B]\nDroneCount = 3\n\n" +
                "[23 - Survey - Risk A]\nDroneCount = 5\n\n" +
                "[24 - Survey - Risk S]\nDroneCount = 8\n\n" +
                "[91 - Escalations - Stranger]\nEnabled = false\nChance = 0.4\n\n" +
                "[92 - Escalations - Blacksite Retrieval]\nSoldierCount = 9\nCrateCount = 7\n\n" +
                "[93 - Escalations - Congregation]\nRedCultists = 6\nPhaseDurationSeconds = 99\n\n" +
                "[94 - Escalations - Congregation Seraphim]\nScale = 5\n\n" +
                "[99 - Diagnostics]\nDungeonSizeSoftCap = 1.8\nShadowRaidForceAllMoons = true\n\n" +
                "[StashLoot]\nExtra Ammo Rolls = 4\n\n" +
                "[Gameplay]\nChainsawWalkSpeed = 2.2\nChainsawSprintCooldownSeconds = 33\n\n" +
                "[Audio]\nBundyVoiceVolume = 0.5\nBundyVoiceMaxDistance = 55\n\n" +
                "[Debug]\nDebugLogs = true\n\n" +
                "[78 - Ship Systems - Fuel]\nTank Size = 500\n\n" +
                "[06 - UI Theme]\nColor Theme = Blue\n");

            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            string result = File.ReadAllText(Target(root));
            AssertContains(result, CurrentSchemaLine);

            // Selection keys land in their contract's plain section.
            AssertContains(result, "No Contract Weight = 5");
            AssertContains(result, "[Survey]");
            AssertContains(result, "Selection Weight = 3");
            AssertContains(result, "Unlock After Completed Quotas = 2");
            AssertContains(result, "Moon Deny List = Titan");
            AssertContains(result, "Drones Required By Risk = C=2, B=3, A=5, S=8");
            AssertContains(result, "Reward And Penalty Percent By Risk = D=11,C=12,B=13,A=14,S=15");

            // Quota: renames plus the boolean pair collapsing to Static; the ignored
            // threshold micro-tuning is retired.
            AssertContains(result, "[Quota]");
            AssertContains(result, "Starting Quota = 321");
            AssertContains(result, "Death Penalty Mode = Static");
            AssertDoesNotContain(result, "DeathPenaltyThreshold");

            // Escalations: one section, prefixed keys, retired keys gone.
            AssertContains(result, "[Escalations]");
            AssertContains(result, "Stranger Enabled = false");
            AssertContains(result, "Stranger Chance = 0.4");
            AssertContains(result, "Blacksite Retrieval Soldier Count = 9");
            AssertDoesNotContain(result, "CrateCount");
            AssertContains(result, "Congregation Red Cultists = 6");
            AssertDoesNotContain(result, "PhaseDurationSeconds");
            AssertDoesNotContain(result, "[94 - Escalations - Congregation Seraphim]");

            // Diagnostics keeps the supported keys and drops the retired toggles.
            AssertContains(result, "Dungeon Size Soft Cap = 1.8");
            AssertDoesNotContain(result, "ShadowRaidForceAllMoons");

            // Stash loot rename and the curated Stranger surface.
            AssertContains(result, "[Company Stash Loot]");
            AssertContains(result, "Extra Loot Rolls = 4");
            AssertContains(result, "[The Stranger]");
            AssertContains(result, "Walk Speed = 2.2");
            AssertContains(result, "Voice Volume = 0.5");
            AssertDoesNotContain(result, "ChainsawSprintCooldownSeconds");
            AssertDoesNotContain(result, "BundyVoiceMaxDistance");
            AssertDoesNotContain(result, "[Debug]");
            AssertDoesNotContain(result, "[Gameplay]");
            AssertDoesNotContain(result, "[Audio]");

            // Other plugins' orphans are recovery inputs for their importers: untouched.
            AssertContains(result, "[78 - Ship Systems - Fuel]");
            AssertContains(result, "Tank Size = 500");
            AssertContains(result, "[06 - UI Theme]");
            AssertContains(result, "Color Theme = Blue");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v16 plain-section migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v16 repeat should not reload config.");
        }

        /// <summary>
        /// Schema v17 (#1020 S6): the Blacksite decision core key is RETIRED.
        ///
        /// The key was added additively inside v16 - CONFIGURATION_SURFACE.md recorded "Schema
        /// stays 16" - so every profile that has ever seen it is already at v16 and MigrateConfig's
        /// early return at `previousSchemaVersion >= CurrentSchemaVersion` would never look at it
        /// again. The bump to 17 is what forces the one migration that drops it, and this test is
        /// what proves the migration drops THAT key and nothing else: the v16 profile below is a
        /// plain-section profile that has already been through v16, so MigrateV16PlainSections is
        /// skipped by its own `previousSchemaVersion < 16` guard and the retirement is the only
        /// thing that runs.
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

            // The profile is re-stamped at v17, which is the whole reason a v16 profile is looked
            // at again at all.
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

            // One .bak, written by the one migration the bump forces (H4).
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
        /// #613 task 2.1 (V1): Contracted's migration must not import pre-fold Ship Systems,
        /// shop or terminal values, and must not consume the files they live in.
        ///
        /// <para><b>Why importing them became wrong.</b> Ship Systems left this assembly and
        /// binds its own <c>com.y4ngz.company.shipsystems.cfg</c>. Writing a legacy fuel or store
        /// value into <c>com.y4ngz.company.cfg</c> now puts it somewhere nothing reads - and
        /// gives that one setting two provenances, because the legacy file it came from is still
        /// on disk. Task 4.2's importer would inherit the job of guessing which of two
        /// identical-looking sources is authoritative, from us.</para>
        ///
        /// <para>Three things are asserted, and each fails a different way:
        /// the ship values do NOT land in the Company file (the dead-destination bug);
        /// the legacy files are still on disk with their contents intact (the "migrated" =
        /// "consumed" bug, which would destroy the very input 4.2 needs); and non-ship legacy
        /// values from those same files still import normally (an over-broad skip predicate,
        /// which would silently drop Contracted's own settings).</para>
        /// </summary>
        private static void TestShipSystemsLegacyValuesAreLeftForTheShipSystemsPlugin(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            // A pre-fold profile: the three standalone ship-side plugins, each with values that
            // this migration used to sweep into the Company file.
            string shipSystemsLegacy = Path.Combine(root, "com.y4ngz.lgushipsystems.cfg");
            string shopLegacy = Path.Combine(root, "com.y4ngz.lgushop.cfg");
            string terminalLegacy = Path.Combine(root, "com.y4ngz.lguterminal.cfg");

            string shipSystemsBody =
                "[Fuel]\n" +
                "Tank Size = 231\n\n" +
                "[Battery]\n" +
                "Hits To Break = 11\n\n" +
                "[Power]\n" +
                "Base Capacity = 155\n\n" +
                "[Requisition]\n" +
                "Vote Seconds = 44\n";
            string shopBody =
                "[Main]\n" +
                "Enabled = false\n\n" +
                "[Categories]\n" +
                "Order = Tools,Decor\n\n" +
                "[Category.Tools]\n" +
                "Enabled = false\n";
            // Deliberately mixed: [Terminal]/Menu Title is Ship Systems' (74 - Terminal - Shared),
            // [Terminal]/Ship Upgrade Cost is Ship Systems' (77 - Ship Upgrades - Prices), and
            // [Quota Overhaul] is CONTRACTED's (04 - Quota Overhaul) and must still import.
            //
            // StartingQuota, not Enabled: the value has to be distinctive enough that finding it
            // in the output proves THIS import happened. "Enabled = true" would also match a
            // dozen unrelated defaults the migration writes, so asserting it would pass whether
            // or not the legacy value was read.
            string terminalBody =
                "[Terminal]\n" +
                "Menu Title = LEGACY TERMINAL\n" +
                "Ship Upgrade Cost = 616\n\n" +
                "[Quota Overhaul]\n" +
                "StartingQuota = 493\n";

            File.WriteAllText(shipSystemsLegacy, shipSystemsBody);
            File.WriteAllText(shopLegacy, shopBody);
            File.WriteAllText(terminalLegacy, terminalBody);

            // The Company file already HAS the [04 - Quota Overhaul] section, with a different
            // key. That is deliberate: it makes the section header worthless as evidence, so
            // assertion 3 below can only pass if the legacy StartingQuota was actually read out
            // of lguterminal.cfg and imported. Without this seed, "the header is present" would
            // be satisfied by the import creating it, and a value-level regression could hide
            // behind a header-level assertion.
            File.WriteAllText(Target(root),
                "[04 - Quota Overhaul]" + Environment.NewLine +
                "DeathPenaltyEnabled = true" + Environment.NewLine);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(Target(root));

            // 1. None of the ship-owned destinations may be written.
            AssertDoesNotContain(result, "[78 - Ship Systems - Fuel]");
            AssertDoesNotContain(result, "Tank Size = 231");
            AssertDoesNotContain(result, "[78 - Ship Systems - Battery]");
            AssertDoesNotContain(result, "Hits To Break = 11");
            AssertDoesNotContain(result, "[78 - Ship Systems - Power]");
            AssertDoesNotContain(result, "Base Capacity = 155");
            AssertDoesNotContain(result, "[77 - Ship Upgrades - Requisition]");
            AssertDoesNotContain(result, "Vote Seconds = 44");
            AssertDoesNotContain(result, "[75 - Shop - Shared]");
            AssertDoesNotContain(result, "[76 - Shop - Categories]");
            AssertDoesNotContain(result, "Order = Tools,Decor");
            AssertDoesNotContain(result, "[76 - Shop - Category Tools]");
            AssertDoesNotContain(result, "[74 - Terminal - Shared]");
            AssertDoesNotContain(result, "Menu Title = LEGACY TERMINAL");
            AssertDoesNotContain(result, "[77 - Ship Upgrades - Prices]");
            AssertDoesNotContain(result, "Ship Upgrade Cost = 616");

            // 2. The legacy files must still be there, byte for byte. "Migrated" must never have
            //    meant "consumed" - the standalone Ship Systems importer reads exactly these.
            Assert(File.Exists(shipSystemsLegacy),
                "The pre-fold ship systems config must survive Contracted's migration.");
            Assert(File.Exists(shopLegacy),
                "The pre-fold shop config must survive Contracted's migration.");
            Assert(File.Exists(terminalLegacy),
                "The pre-fold terminal config must survive Contracted's migration.");
            Assert(File.ReadAllText(shipSystemsLegacy) == shipSystemsBody,
                "The pre-fold ship systems config must be left byte-for-byte unmodified.");
            Assert(File.ReadAllText(shopLegacy) == shopBody,
                "The pre-fold shop config must be left byte-for-byte unmodified.");
            Assert(File.ReadAllText(terminalLegacy) == terminalBody,
                "The pre-fold terminal config must be left byte-for-byte unmodified.");

            // 3. The skip must be narrow. A Contracted value sharing a legacy file with ship
            //    values still imports, or this "fix" quietly broke the migration it lives in.
            //    The VALUE is what is asserted. The section header is seeded into the target
            //    file above precisely so it proves nothing on its own; only the imported value
            //    can distinguish "the legacy file was read" from "the section happens to exist".
            // Since v16 the imported quota values land in the plain [Quota] section and
            // the boolean pair reads back as one Death Penalty Mode.
            AssertContains(result, "[Quota]");
            AssertContains(result, "Death Penalty Mode = Dynamic");
            AssertContains(result, "Starting Quota = 493");
        }

        /// <summary>
        /// #614 task 3.1, the mirror of the Ship Systems handoff above. Monitor Takeover binds its
        /// own config file now, so Contracted must not sweep the pre-fold takeover plugin's values
        /// into its own — that would give the standalone importer two provenances for the same setting
        /// and no way to tell which one the player last edited.
        /// </summary>
        private static void TestMonitorTakeoverLegacyValuesAreLeftForTheTakeoverPlugin(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            string takeoverLegacy = Path.Combine(root, "com.y4ngz.lgumonitortakeover.cfg");

            // [Settings] splits by key across two destinations, [Ending] is a retired section
            // (#713) that must import nowhere, and
            // [Diagnostics] is the interesting one: two keys are the takeover's and every other
            // key in that shared section is NOT, which is why the refusal asks the mapping
            // function rather than pattern-matching the section name.
            //
            // "Interior Injection Verbose" is that third key, and it is the whole reason
            // com.y4ngz.lgumonitortakeover.cfg stays listed in LegacyConfigFiles rather than being
            // deleted from it. GetDefinitionMigration maps [Diagnostics] to
            // 79 - Monitor Takeover - Diagnostics for exactly two keys and returns None for every
            // other, so a key like this still imports into CONTRACTED's own [Diagnostics] — i.e.
            // not every value that file can supply is Takeover-bound, and dropping the file would
            // hand such a key to whichever legacy file sits after it in the list. Assertion 4
            // below pins that; without it the keep-the-file argument is a comment nothing checks.
            string takeoverBody =
                "[Settings]\n" +
                "Takeover Duration = 37\n" +
                "Typewriter Speed = 0.099\n\n" +
                "[Ending]\n" +
                "Survival Duration = 611\n\n" +
                "[Diagnostics]\n" +
                "Verbose Logging = true\n" +
                "Dump Monitor Hierarchy On Orbit = true\n" +
                "Interior Injection Verbose = 8317\n";

            // A Contracted-owned value sharing the pre-fold contract-HUD file, so assertion 3 can
            // prove the refusal is narrow rather than a blanket "stop importing legacy files".
            string contractHudLegacy = Path.Combine(root, "com.lguhud.contracthud.cfg");
            string contractHudBody =
                "[Quota Overhaul]\n" +
                "StartingQuota = 787\n";

            File.WriteAllText(takeoverLegacy, takeoverBody);
            File.WriteAllText(contractHudLegacy, contractHudBody);

            // Seeded for the same reason the Ship Systems test seeds it: the section header must
            // be worthless as evidence, so only the imported VALUE can prove the file was read.
            File.WriteAllText(Target(root),
                "[04 - Quota Overhaul]" + Environment.NewLine +
                "DeathPenaltyEnabled = true" + Environment.NewLine);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(Target(root));

            // 1. None of the takeover-owned destinations may be written. Values as well as
            //    headers: a header assertion alone would pass if the value landed under a
            //    different section.
            AssertDoesNotContain(result, "[71 - Monitor Takeover - Shared]");
            AssertDoesNotContain(result, "Takeover Duration = 37");
            AssertDoesNotContain(result, "[72 - Monitor Takeover - Presentation]");
            AssertDoesNotContain(result, "Typewriter Speed = 0.099");
            AssertDoesNotContain(result, "[73 - Monitor Takeover - Ending]");
            AssertDoesNotContain(result, "Survival Duration = 611");
            AssertDoesNotContain(result, "[79 - Monitor Takeover - Diagnostics]");

            // 2. The legacy file must survive byte for byte. "Migrated" must never mean
            //    "consumed" — the standalone Monitor Takeover importer reads exactly this file.
            Assert(File.Exists(takeoverLegacy),
                "The pre-fold monitor takeover config must survive Contracted's migration.");
            Assert(File.ReadAllText(takeoverLegacy) == takeoverBody,
                "The pre-fold monitor takeover config must be left byte-for-byte unmodified.");

            // 3. The skip must be narrow: a Contracted value in a different legacy file still
            //    imports, so this is a refusal of Takeover destinations and not of legacy import.
            AssertContains(result, "[Quota]");
            AssertContains(result, "Death Penalty Mode = Dynamic");
            AssertContains(result, "Starting Quota = 787");

            // 4. The narrowness that decides whether the legacy file may be dropped from
            //    LegacyConfigFiles at all. [Diagnostics] is a section name several pre-fold
            //    plugins used; only two of its keys are the takeover's. A key outside that pair
            //    must still import into Contracted's own [Diagnostics], from THIS file — which is
            //    what makes "not every mapping from this file is Takeover-bound" a fact rather
            //    than an assertion in a comment, and therefore what keeps the file listed.
            //
            //    It also pins the refusal predicate as key-level rather than section-level: a
            //    predicate that matched [Diagnostics] by name would refuse this value too and
            //    silently lose it, and assertions 1-3 would all still pass.
            AssertContains(result, "[Diagnostics]");
            AssertContains(result, "Interior Injection Verbose = 8317");
        }

        /// <summary>
        /// The half of the refusal that a numeric-prefix predicate would have got wrong.
        ///
        /// <para>Contracted binds <c>70 - Waste Disposal - Shared</c> and
        /// <c>71/72/73 - Waste Disposal - Risk C/B/A</c>. Monitor Takeover binds
        /// <c>70 - Quota Progression - *</c> and <c>71/72/73 - Monitor Takeover - *</c>. Four of
        /// the five numbers are double-booked, so a refusal keyed on <c>"71 - "</c> would silently
        /// drop the player's Waste Disposal tuning with nothing in the log to connect the loss to
        /// the predicate. This asserts the Contracted family still imports while the Takeover
        /// family is refused, from the same legacy file, in the same run.</para>
        /// </summary>
        private static void TestWasteDisposalSurvivesTheMonitorTakeoverRefusal(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            // Already in new-format section names, so nothing maps them: they are matched by the
            // predicate's own section test rather than through GetDefinitionMigration, which is
            // the arm that a prefix match would break.
            // The Waste Disposal keys are the ones that survive the v16 plain-section
            // overhaul (a retired key would import correctly and then be purged, proving
            // nothing), so the final file can still show the import happened.
            string legacy = Path.Combine(root, "com.lguhud.contracthud.cfg");
            string legacyBody =
                "[70 - Waste Disposal - Shared]\n" +
                "RepairHoldSeconds = 41\n\n" +
                "[71 - Waste Disposal - Risk C]\n" +
                "RequiredMoonScrapPercent = 42\n\n" +
                "[72 - Waste Disposal - Risk B]\n" +
                "RequiredMoonScrapPercent = 43\n\n" +
                "[73 - Waste Disposal - Risk A]\n" +
                "RequiredMoonScrapPercent = 44\n\n" +
                "[74 - Waste Disposal - Risk S]\n" +
                "RequiredMoonScrapPercent = 45\n\n" +
                "[70 - Quota Progression - Shared]\n" +
                "EnableQuotaProgression = false\n\n" +
                "[70 - Quota Progression - Quota 03]\n" +
                "GrantCredits = 4242\n\n" +
                "[71 - Monitor Takeover - Shared]\n" +
                "Orbit Delay = 39\n";

            File.WriteAllText(legacy, legacyBody);
            File.WriteAllText(Target(root), string.Empty);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(Target(root));

            // Contracted's, sharing four numeric prefixes with the refused family; v16
            // then moves and assembles them onto the plain Waste Disposal section.
            AssertContains(result, "Repair Hold Seconds = 41");
            AssertContains(result, "Required Moon Scrap Percent By Risk = C=42, B=43, A=44, S=45");

            // Monitor Takeover's, including the per-milestone section that cannot be enumerated
            // and is therefore the one case the predicate matches by prefix.
            AssertDoesNotContain(result, "EnableQuotaProgression = false");
            AssertDoesNotContain(result, "GrantCredits = 4242");
            AssertDoesNotContain(result, "Orbit Delay = 39");
        }

        private static void TestLocalDataDirectoryMigration(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            string cctv = Path.Combine(root, "LethalCCTV");
            string hud = Path.Combine(root, "LGUContractHUD");
            string ship = Path.Combine(root, "LGUShipSystems");
            string target = Path.Combine(root, "Y4NGZCompany");
            Directory.CreateDirectory(cctv);
            Directory.CreateDirectory(hud);
            Directory.CreateDirectory(ship);
            Directory.CreateDirectory(target);

            // Live-store files move when the target lacks them (backups ride along).
            File.WriteAllText(Path.Combine(cctv, "cctv-station-placements.local.json"), "{\"placements\":[1]}");
            File.WriteAllText(Path.Combine(cctv, "ship-turret-placements.local.json"), "{\"placements\":[2]}");
            File.WriteAllText(Path.Combine(cctv, "camera-placement-reviews.local.json"), "{\"reviews\":[3]}");
            File.WriteAllText(Path.Combine(cctv, "cctv-station-placements.local.json.backup-test"), "backup");
            // Store-owned import source: must NOT move — its name collides with
            // the canonical profile and AuthoredInteriorPlacementStore imports
            // it itself, with kind filters and one-shot stamps.
            File.WriteAllText(Path.Combine(cctv, "interior-authored-placements.local.json"), "{\"records\":[4]}");
            File.WriteAllText(Path.Combine(target, "interior-authored-placements.local.json"), "{\"records\":[\"canonical\"]}");
            // Name collision: target wins, the legacy copy stays put untouched.
            File.WriteAllText(Path.Combine(cctv, "colliding.json"), "legacy");
            File.WriteAllText(Path.Combine(target, "colliding.json"), "canonical");
            File.WriteAllText(Path.Combine(hud, "breach-authored-placements.local.json"), "{\"records\":[5]}");
            File.WriteAllText(Path.Combine(ship, "ship-battery-placements.local.json"), "{\"placements\":[6]}");

            var log = new ManualLogSource();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), log);

            Assert(File.ReadAllText(Path.Combine(target, "cctv-station-placements.local.json")) == "{\"placements\":[1]}",
                "CCTV station placements did not move intact.");
            Assert(File.Exists(Path.Combine(target, "ship-turret-placements.local.json")), "Turret placements did not move.");
            Assert(File.Exists(Path.Combine(target, "camera-placement-reviews.local.json")), "Camera reviews did not move.");
            Assert(File.Exists(Path.Combine(target, "cctv-station-placements.local.json.backup-test")), "Backup file did not ride along.");
            Assert(File.Exists(Path.Combine(target, "breach-authored-placements.local.json")), "Breach placements did not move.");
            Assert(File.Exists(Path.Combine(target, "ship-battery-placements.local.json")), "Battery placements did not move.");
            Assert(File.ReadAllText(Path.Combine(target, "interior-authored-placements.local.json")) == "{\"records\":[\"canonical\"]}",
                "Canonical interior profile was overwritten.");
            Assert(File.Exists(Path.Combine(cctv, "interior-authored-placements.local.json")),
                "Store-owned legacy interior profile was moved out of LethalCCTV.");
            Assert(File.ReadAllText(Path.Combine(target, "colliding.json")) == "canonical", "Colliding target file was overwritten.");
            Assert(File.Exists(Path.Combine(cctv, "colliding.json")), "Colliding legacy file was deleted.");
            Assert(Directory.Exists(cctv), "LethalCCTV was deleted while it still held files.");
            Assert(!Directory.Exists(hud), "Emptied LGUContractHUD was not deleted.");
            Assert(!Directory.Exists(ship), "Emptied LGUShipSystems was not deleted.");
            Assert(log.Errors.Count == 0, "Directory migration emitted an error.");

            // Second run is a no-op: nothing reappears, nothing else moves.
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(Directory.Exists(cctv), "Second run deleted a still-populated legacy dir.");
            Assert(!Directory.Exists(hud) && !Directory.Exists(ship), "Second run recreated a legacy dir.");
        }

        private static void TestShipSystemsSplitImport(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            string company = Target(root);
            string shipLegacy = Path.Combine(root, "com.y4ngz.lgushipsystems.cfg");
            string shopLegacy = Path.Combine(root, "com.y4ngz.lgushop.cfg");
            string terminalLegacy = Path.Combine(root, "com.y4ngz.lguterminal.cfg");
            string destination = Path.Combine(root, ShipSystemsConfigMigration.DestinationFileName);

            File.WriteAllText(company,
                "[78 - Ship Systems - Fuel]\n" +
                "Fuel Tank Size = 321\n\n" +
                "[75 - Shop - Shared]\n" +
                "ShopKeywords = monolith\n\n" +
                // A partially migrated monolith can still have pre-fold spellings when Ship
                // Systems awakens first. The importer must not depend on Contracted's Awake.
                "[Battery]\n" +
                "Hits To Break = 19\n" +
                "Restore Hold Seconds = 8\n\n" +
                "[Terminal]\n" +
                "Menu Title = MONOLITH LEGACY\n" +
                "Ship Upgrades Keyword = retired-monolith\n\n" +
                "[74 - Waste Disposal - Risk S]\n" +
                "BurnSeconds = 81\n");
            File.WriteAllText(shipLegacy,
                "[Fuel]\n" +
                "Fuel Tank Size = 111\n\n" +
                "[Power]\n" +
                "Base Power Capacity = 27\n" +
                "this is malformed\n\n" +
                "[Broken = header\n" +
                "ShouldNotImport = true\n\n" +
                "[Battery]\n" +
                "Hits To Break = 14\n" +
                "Restore Hold Seconds = 9\n");
            File.WriteAllText(shopLegacy,
                "[Main]\n" +
                "ShopKeywords = prefold\n\n" +
                "[Category.Tools]\n" +
                "Enabled = false\n");
            File.WriteAllText(terminalLegacy,
                "[Terminal]\n" +
                "Menu Title = MIGRATED TERMINAL\n" +
                "Ship Upgrade Cost = 777\n" +
                "Ship Upgrades Keyword = retired\n");
            File.WriteAllText(destination,
                "[78 - Ship Systems - Fuel]\n" +
                "Fuel Tank Size = 999\n");

            string companyHash = Sha256(company);
            string shipHash = Sha256(shipLegacy);
            string shopHash = Sha256(shopLegacy);
            string terminalHash = Sha256(terminalLegacy);
            var config = new ConfigFile();
            var log = new ManualLogSource();

            ShipSystemsConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            AssertContains(result, "Fuel Tank Size = 999");
            AssertDoesNotContain(result, "Fuel Tank Size = 321");
            AssertDoesNotContain(result, "Fuel Tank Size = 111");
            // #684: the destination's own [78 - Ship Systems - Fuel] header was renamed in place
            // before the import ran, so 999 defends the key under its CURRENT name.
            AssertContains(result, "[Fuel]");
            AssertDoesNotContain(result, "[78 - Ship Systems - ");
            AssertContains(result, "[Power]");
            AssertContains(result, "Base Power Capacity = 27");
            AssertContains(result, "[Battery]");
            AssertContains(result, "Hits To Break = 19");
            AssertDoesNotContain(result, "Hits To Break = 14");
            // #666: the shop, terminal and ship-upgrade sections belong to the Terminal +
            // Upgrades plugin's own migration now; Ship Systems must not claim them.
            AssertDoesNotContain(result, "[76 - Shop - Category Tools]");
            AssertDoesNotContain(result, "Menu Title = MONOLITH LEGACY");
            AssertDoesNotContain(result, "Ship Upgrade Cost = 777");
            AssertDoesNotContain(result, "ShopKeywords");
            AssertDoesNotContain(result, "BurnSeconds = 81");
            AssertDoesNotContain(result, "Restore Hold Seconds");
            AssertDoesNotContain(result, "Ship Upgrades Keyword");
            AssertDoesNotContain(result, "ShouldNotImport");
            AssertContains(result, "[00 - Split Migration]");
            AssertContains(result, "LegacyConfigImportVersion = 1");
            // #684: two reloads on this one upgrade launch — the in-place section rename, then the
            // one-time legacy import. Both wrote the file, so both must be seen by BepInEx.
            Assert(config.ReloadCount == 2,
                "Ship Systems must reload after the #684 rename and again after the import.");
            Assert(log.Errors.Count == 0, "Ship Systems split import emitted an error.");
            Assert(log.Infos.Exists(line => line.Contains("skipped=", StringComparison.Ordinal)
                && line.Contains("invalid=2", StringComparison.Ordinal)),
                "Ship Systems import did not report skipped and malformed values.");

            Assert(companyHash == Sha256(company), "The monolith config was modified by Ship Systems.");
            Assert(shipHash == Sha256(shipLegacy), "The old Ship Systems config was modified.");
            Assert(shopHash == Sha256(shopLegacy), "The old shop config was modified.");
            Assert(terminalHash == Sha256(terminalLegacy), "The old terminal config was modified.");

            string destinationHash = Sha256(destination);
            ShipSystemsConfigMigration.MigrateConfigSafely(config, new ManualLogSource());
            Assert(destinationHash == Sha256(destination), "Ship Systems second startup was not a no-op.");
            Assert(config.ReloadCount == 2, "A stamped Ship Systems config must not reload again.");

            // #666: the Terminal + Upgrades migration picks those sections up instead — from
            // the pre-#666 shipsystems file as well as the legacy per-feature files.
            string terminalUpgradesDestination = Path.Combine(
                root, TerminalUpgrades.TerminalUpgradesConfigMigration.DestinationFileName);
            File.WriteAllText(Path.Combine(root, "com.y4ngz.company.shipsystems.cfg"),
                "[77 - Ship Upgrades - Requisition]\n" +
                "Vote Seconds = 44\n\n" +
                "[78 - Ship Systems - Monitor Row]\n" +
                "Enabled = false\n\n" +
                "[78 - Ship Systems - Fuel]\n" +
                "Fuel Tank Size = 999\n");
            var terminalUpgradesConfig = new ConfigFile();
            var terminalUpgradesLog = new ManualLogSource();

            TerminalUpgrades.TerminalUpgradesConfigMigration.MigrateConfigSafely(terminalUpgradesConfig, terminalUpgradesLog);

            string terminalUpgradesResult = File.ReadAllText(terminalUpgradesDestination);
            AssertContains(terminalUpgradesResult, "[76 - Shop - Category Tools]");
            AssertContains(terminalUpgradesResult, "Enabled = false");
            AssertContains(terminalUpgradesResult, "[74 - Terminal - Shared]");
            AssertContains(terminalUpgradesResult, "Menu Title = MONOLITH LEGACY");
            AssertContains(terminalUpgradesResult, "[77 - Ship Upgrades - Prices]");
            AssertContains(terminalUpgradesResult, "Ship Upgrade Cost = 777");
            AssertContains(terminalUpgradesResult, "ShopKeywords = monolith");
            AssertContains(terminalUpgradesResult, "Vote Seconds = 44");
            AssertContains(terminalUpgradesResult, "[78 - Ship Systems - Monitor Row]");
            AssertDoesNotContain(terminalUpgradesResult, "Fuel Tank Size");
            AssertDoesNotContain(terminalUpgradesResult, "Ship Upgrades Keyword");
            AssertContains(terminalUpgradesResult, "[00 - Split Migration]");
            Assert(terminalUpgradesLog.Errors.Count == 0,
                "Terminal + Upgrades split import emitted an error.");
        }

        private static void TestMonitorTakeoverSplitImport(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;

            string company = Target(root);
            string contractHud = Path.Combine(root, "com.lguhud.contracthud.cfg");
            string takeoverLegacy = Path.Combine(root, "com.y4ngz.lgumonitortakeover.cfg");
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);

            File.WriteAllText(company,
                "[70 - Quota Progression - Shared]\n" +
                "EnableQuotaProgression = false\n\n" +
                "[70 - Quota Progression - Quota 03]\n" +
                "GrantGroupCredits = 250\n\n" +
                "[71 - Monitor Takeover - Shared]\n" +
                "RandomizeDialogue = true\n\n" +
                // Monitor has no dependency on Contracted, so its importer must also understand
                // pre-fold spellings that remain inside a partially migrated monolith.
                "[Settings]\n" +
                "Typewriter Speed = 0.055\n" +
                "Override Fifth Monitor = false\n\n" +
                "[Ending]\n" +
                "Survival Duration = 700\n\n" +
                "[71 - Waste Disposal - Risk C]\n" +
                "BurnSeconds = 44\n");
            File.WriteAllText(contractHud,
                "[70 - Quota Progression - Shared]\n" +
                "EnableQuotaProgression = true\n" +
                "RetryPendingOptionalRewards = false\n\n" +
                "[70 - Waste Disposal - Shared]\n" +
                "IncineratorCount = 17\n");
            File.WriteAllText(takeoverLegacy,
                "[Settings]\n" +
                "Takeover Duration = 37\n" +
                "Typewriter Speed = 0.099\n" +
                "Override Fifth Monitor = true\n" +
                "this is malformed\n\n" +
                "[Ending]\n" +
                "Survival Duration = 611\n\n" +
                "[Diagnostics]\n" +
                "Verbose Logging = true\n" +
                "Dump Monitor Hierarchy On Orbit = true\n" +
                "Interior Injection Verbose = 8317\n");
            // #714: the destination is in the plain layout this build binds. It is seeded with a
            // value a legacy source also carries so the "destination wins" rule is still exercised
            // against the section the importer now targets directly.
            File.WriteAllText(destination,
                "[General]\n" +
                "Takeover Duration = 44\n");

            string companyHash = Sha256(company);
            string contractHudHash = Sha256(contractHud);
            string takeoverHash = Sha256(takeoverLegacy);
            var config = new ConfigFile();
            var log = new ManualLogSource();

            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            AssertContains(result, "Takeover Duration = 44");
            AssertDoesNotContain(result, "Takeover Duration = 37");
            AssertContains(result, "EnableQuotaProgression = false");
            AssertDoesNotContain(result, "EnableQuotaProgression = true");
            AssertContains(result, "RetryPendingOptionalRewards = false");
            AssertContains(result, "[Quota 3]");
            AssertContains(result, "GrantGroupCredits = 250");
            AssertContains(result, "RandomizeDialogue = true");
            AssertContains(result, "[Presentation]");
            AssertContains(result, "Typewriter Speed = 0.055");
            AssertDoesNotContain(result, "Typewriter Speed = 0.099");
            AssertContains(result, "Override Additional Monitors = false");
            AssertDoesNotContain(result, "Override Additional Monitors = true");
            AssertDoesNotContain(result, "Override Fifth Monitor");
            // #713 removed the quota ending, so the legacy [Ending] section is no longer mapped
            // anywhere. Both legacy files above still carry one; the importer must tolerate them
            // (every other assertion here proves the same run still imported normally) and must
            // contribute no ending section and no ending value to the destination.
            AssertDoesNotContain(result, "Ending]");
            AssertDoesNotContain(result, "Survival Duration = 700");
            AssertDoesNotContain(result, "Survival Duration = 611");
            AssertContains(result, "[Diagnostics]");
            AssertContains(result, "Verbose Logging = true");
            AssertContains(result, "Dump Monitor Hierarchy On Orbit = true");
            AssertDoesNotContain(result, "Interior Injection Verbose");
            AssertDoesNotContain(result, "BurnSeconds = 44");
            AssertDoesNotContain(result, "IncineratorCount = 17");
            AssertContains(result, "LegacyConfigImportVersion = 1");
            // #714: a pre-split profile must land in the plain layout in one launch, with no
            // numbered section written and then migrated away.
            AssertDoesNotContain(result, "[70 - Quota Progression");
            AssertDoesNotContain(result, "[71 - Monitor Takeover");
            AssertDoesNotContain(result, "[72 - Monitor Takeover");
            AssertDoesNotContain(result, "[79 - Monitor Takeover");
            AssertContains(result, TakeoverSchemaLine);
            Assert(config.ReloadCount == 2,
                "Monitor Takeover must reload once for the import and once for the schema stamp.");
            Assert(log.Errors.Count == 0, "Monitor Takeover split import emitted an error.");
            Assert(log.Infos.Exists(line => line.Contains("skipped=", StringComparison.Ordinal)
                && line.Contains("invalid=1", StringComparison.Ordinal)),
                "Monitor Takeover import did not report skipped and malformed values.");

            Assert(companyHash == Sha256(company), "The monolith config was modified by Monitor Takeover.");
            Assert(contractHudHash == Sha256(contractHud), "The old contract HUD config was modified.");
            Assert(takeoverHash == Sha256(takeoverLegacy), "The old takeover config was modified.");

            string destinationHash = Sha256(destination);
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, new ManualLogSource());
            Assert(destinationHash == Sha256(destination), "Monitor Takeover second startup was not a no-op.");
            Assert(config.ReloadCount == 2, "A stamped Monitor Takeover config must not reload again.");
        }

        private static void TestSplitImportWithNoLegacySources(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, ShipSystemsConfigMigration.DestinationFileName);
            var config = new ConfigFile();
            var log = new ManualLogSource();

            ShipSystemsConfigMigration.MigrateConfigSafely(config, log);

            Assert(File.Exists(destination), "A no-source profile must still receive the one-time marker.");
            string result = File.ReadAllText(destination);
            AssertContains(result, "LegacyConfigImportVersion = 1");
            Assert(log.Infos.Exists(line => line.Contains("sourcesRead=0", StringComparison.Ordinal)
                && line.Contains("imported=0", StringComparison.Ordinal)),
                "The no-source import summary was not explicit.");
            string before = Sha256(destination);
            ShipSystemsConfigMigration.MigrateConfigSafely(config, new ManualLogSource());
            Assert(before == Sha256(destination), "No-source second startup changed the destination.");
            Assert(config.ReloadCount == 1, "No-source import must reload only on the first startup.");
        }

        private static void TestAlreadyMigratedSplitConfigIsUntouched(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
            // #714: both stamps present, so the split importer and the schema pass each see a file
            // already at their current version and must return without writing.
            File.WriteAllText(destination,
                "[General]\n" +
                "Takeover Duration = 91\n\n" +
                "[00 - Migration]\n" +
                "ConfigSchemaVersion = "
                    + MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion + "\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n");
            File.WriteAllText(Target(root),
                "[71 - Monitor Takeover - Shared]\n" +
                "Takeover Duration = 12\n");

            string before = Sha256(destination);
            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

            Assert(before == Sha256(destination), "An already-migrated config was rewritten.");
            Assert(config.ReloadCount == 0, "An already-migrated config must not reload.");
            Assert(log.Infos.Count == 0 && log.Errors.Count == 0,
                "An already-migrated config should produce no migration noise.");
        }

        /// <summary>
        /// #714 (takeover schema v1), cases (a) and (b): a destination written by an older split
        /// build carries the numbered sections. Every customized value has to arrive at its plain
        /// (section, key), the numbered sections have to be gone, a timestamped backup of the
        /// previous file has to sit beside it, and the second run has to be byte-identical.
        ///
        /// <para>The <c>73 - Monitor Takeover - Ending</c> section is seeded on purpose: #713
        /// removed the feature, so those keys map nowhere and must be dropped rather than carried
        /// into a plain section - case (e).</para>
        /// </summary>
        private static void TestTakeoverSchema1PlainSections(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);

            File.WriteAllText(destination,
                "## Y4NGZ Monitor Takeover configuration\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n\n" +
                "[70 - Quota Progression - Shared]\n" +
                "EnableQuotaProgression = false\n" +
                "RetryPendingOptionalRewards = false\n" +
                "ConfiguredMilestones = 1,3,5\n\n" +
                "[70 - Quota Progression - Quota 01]\n" +
                "Enable = false\n" +
                "GrantGroupCredits = 111\n\n" +
                "[70 - Quota Progression - Quota 09]\n" +
                "GrantShipFuel = 99\n" +
                "UnlockSuits = Green suit\n\n" +
                // #715: three keys born in the plain [Audio] section by a build that already
                // binds them. The migration must carry them through untouched - an unknown key
                // in a non-legacy section is a normal binding, not junk to be dropped.
                "[Audio]\n" +
                "SoundtrackSource = theme.mp3\n" +
                "SoundtrackMode = Replace\n" +
                "SoundtrackVolume = 0.65\n\n" +
                // #662: three keys born in the plain [Media] section by a build that already
                // binds them, carried through the same way the #715 [Audio] trio is.
                "[Media]\n" +
                "RandomPerMonitorMedia = true\n" +
                "PerMonitorMediaPool = a.mp4;https://youtu.be/x\n" +
                "MaxConcurrentMediaPlayers = 4\n\n" +
                "[71 - Monitor Takeover - Shared]\n" +
                "Enabled = false\n" +
                "Takeover Duration = 37\n" +
                "Orbit Delay = 9\n" +
                "DefaultMediaFile = intro.mp4\n" +
                "LoopMedia = false\n" +
                "EnableMediaAudio = true\n" +
                "UseMediaLengthAsDuration = true\n" +
                "MumbleAudioFiles = a.wav,b.wav\n" +
                "AlarmAudioFile = alarm.ogg\n" +
                "RandomizeDialogue = true\n" +
                "RandomizeWithoutReplacement = false\n" +
                "EnableUnlockAnnouncement = false\n" +
                "UnlockAnnouncementSeconds = 7.5\n" +
                "AnnounceOnBothMonitors = true\n" +
                "RewardsCeremonyEnabled = false\n" +
                "CeremonyMirrorBothMonitors = false\n" +
                "CeremonyTypewriterSecondsPerChar = 0.09\n" +
                "CeremonyLineConfirmSting = false\n" +
                "CeremonyRestoreStatic = false\n\n" +
                "[72 - Monitor Takeover - Presentation]\n" +
                "Mumble Volume = 0.25\n" +
                "Typewriter Speed = 0.055\n" +
                "Hide HUD = false\n" +
                "Dim Lights = false\n" +
                "Light Dim Intensity = 0.4\n" +
                "Override Additional Monitors = false\n" +
                "Additional Monitor Name Tokens = Side,Aux\n" +
                "Mask Man Tail Buffer = 3.5\n\n" +
                "[73 - Monitor Takeover - Ending]\n" +
                "Survival Duration = 700\n" +
                "Ending Enabled = true\n\n" +
                "[79 - Monitor Takeover - Diagnostics]\n" +
                "Verbose Logging = true\n" +
                "Dump Monitor Hierarchy On Orbit = true\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            Assert(log.Errors.Count == 0, "The takeover schema migration emitted an error.");
            AssertContains(result, TakeoverSchemaLine);

            // General: the two quota-progression toggles plus the three master toggles.
            AssertContains(result, "[General]");
            AssertContains(result, "EnableQuotaProgression = false");
            AssertContains(result, "RetryPendingOptionalRewards = false");
            AssertContains(result, "Enabled = false");
            AssertContains(result, "Takeover Duration = 37");
            AssertContains(result, "Orbit Delay = 9");

            // #861: the numbered keys are lifted AND renamed on the same launch.
            AssertContains(result, "[Media]");
            AssertContains(result, "MediaForAllQuotas = intro.mp4");
            AssertContains(result, "LoopVideo = false");
            AssertContains(result, "PlayVideoSound = true");
            AssertContains(result, "HoldForWholeVideo = true");
            // #662: exactly one copy of each new key, in the one [Media] section. The v1 toggle
            // was on, so the pool becomes the MediaPerMonitor list.
            Assert(CountOccurrences(result, "[Media]") == 1, "The plain Media section was written twice.");
            Assert(CountOccurrences(result, "MediaPerMonitor = a.mp4;https://youtu.be/x") == 1,
                "MediaPerMonitor did not survive the takeover schema migration exactly once.");
            Assert(!result.Contains("RandomPerMonitorMedia"), "The retired RandomPerMonitorMedia toggle was carried into schema v2.");
            Assert(!result.Contains("PerMonitorMediaPool"), "The retired PerMonitorMediaPool key was carried into schema v2.");
            Assert(CountOccurrences(result, "MaxVideosAtOnce = 4") == 1,
                "MaxVideosAtOnce did not survive the takeover schema migration exactly once.");

            AssertContains(result, "[Audio]");
            AssertContains(result, "VoiceFiles = a.wav,b.wav");
            AssertContains(result, "AlarmFile = alarm.ogg");
            AssertContains(result, "VoiceVolume = 0.25");
            // #715: exactly one copy of each new key, in the one [Audio] section.
            Assert(CountOccurrences(result, "[Audio]") == 1, "The plain Audio section was written twice.");
            Assert(CountOccurrences(result, "Soundtrack = theme.mp3") == 1,
                "Soundtrack did not survive the takeover schema migration exactly once.");
            Assert(CountOccurrences(result, "SoundtrackMode = Replace") == 1,
                "SoundtrackMode did not survive the takeover schema migration exactly once.");
            Assert(CountOccurrences(result, "SoundtrackVolume = 0.65") == 1,
                "SoundtrackVolume did not survive the takeover schema migration exactly once.");

            AssertContains(result, "[Presentation]");
            AssertContains(result, "RandomizeDialogue = true");
            AssertContains(result, "RandomizeWithoutReplacement = false");
            AssertContains(result, "Typewriter Speed = 0.055");
            AssertContains(result, "Hide HUD = false");
            AssertContains(result, "Dim Lights = false");
            AssertContains(result, "Light Dim Intensity = 0.4");
            AssertContains(result, "Override Additional Monitors = false");
            AssertContains(result, "Additional Monitor Name Tokens = Side,Aux");
            // #860: the Mask Man key is retired and must not be carried into the plain layout.
            Assert(!result.Contains("Mask Man Tail Buffer"), "The retired Mask Man Tail Buffer key was carried into the plain layout.");

            AssertContains(result, "[Rewards Ceremony]");
            AssertContains(result, "EnableUnlockAnnouncement = false");
            AssertContains(result, "UnlockAnnouncementSeconds = 7.5");
            AssertContains(result, "AnnounceOnBothMonitors = true");
            AssertContains(result, "RewardsCeremonyEnabled = false");
            AssertContains(result, "CeremonyMirrorBothMonitors = false");
            AssertContains(result, "CeremonyTypewriterSecondsPerChar = 0.09");
            AssertContains(result, "CeremonyLineConfirmSting = false");
            AssertContains(result, "CeremonyRestoreStatic = false");

            // Per-milestone sections lose the zero padding along with the prefix.
            AssertContains(result, "[Quota 1]");
            AssertContains(result, "GrantGroupCredits = 111");
            AssertContains(result, "[Quota 9]");
            AssertContains(result, "GrantShipFuel = 99");
            AssertContains(result, "UnlockSuits = Green suit");
            AssertDoesNotContain(result, "[Quota 01]");

            AssertContains(result, "[Diagnostics]");
            AssertContains(result, "Verbose Logging = true");
            AssertContains(result, "Dump Monitor Hierarchy On Orbit = true");

            // The importer's own stamp is not ours to remove: it still guards the one-time
            // pre-split import on this profile.
            AssertContains(result, "LegacyConfigImportVersion = 1");

            // Every numbered section is gone, the retired ending keys with them, and the runtime
            // bookkeeping key that was never a setting.
            AssertDoesNotContain(result, "[70 - Quota Progression");
            AssertDoesNotContain(result, "[71 - Monitor Takeover");
            AssertDoesNotContain(result, "[72 - Monitor Takeover");
            AssertDoesNotContain(result, "[73 - Monitor Takeover");
            AssertDoesNotContain(result, "[79 - Monitor Takeover");
            AssertDoesNotContain(result, "Survival Duration");
            AssertDoesNotContain(result, "Ending Enabled");
            AssertDoesNotContain(result, "ConfiguredMilestones");

            string[] backups = Directory.GetFiles(
                root,
                MonitorTakeoverConfigMigration.DestinationFileName
                    + ".pre-schema-v" + MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion + "-*.bak");
            Assert(backups.Length == 1, "The takeover schema migration did not leave exactly one backup.");
            AssertContains(File.ReadAllText(backups[0]), "[71 - Monitor Takeover - Shared]");

            string before = Sha256(destination);
            var repeatConfig = new ConfigFile();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(destination), "The takeover schema migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "A stable takeover repeat run must not reload.");
            Assert(
                Directory.GetFiles(root, MonitorTakeoverConfigMigration.DestinationFileName + ".pre-schema-v*.bak").Length == 1,
                "A stable takeover repeat run wrote a second backup.");
        }

        /// <summary>
        /// #714 case (c): a config already in the plain layout, from a build that predates the
        /// schema stamp, gets the stamp and keeps every value exactly where it is.
        /// </summary>
        /// <summary>
        /// #861: a v1 plain-section file. Every customized value crosses to its new name and the
        /// old names vanish; per-quota MediaFile becomes Media with an existing Media winning; the
        /// per-monitor toggle that was OFF leaves MediaPerMonitor blank rather than switching the
        /// feature on; the retired Mask Man key is dropped; the second launch is byte-identical.
        /// </summary>
        private static void TestTakeoverSchema2RenamesPlainKeys(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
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
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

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
            MonitorTakeoverConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(destination), "The schema v2 migration was not stable on its second run.");
        }

        /// <summary>
        /// #861: a file already written under the v2 names but not yet stamped (a build that bound
        /// the new names before this migration existed, or a hand-edited file) is stamped and
        /// nothing else: no value moves, nothing is dropped.
        /// </summary>
        private static void TestTakeoverSchema2LeavesCurrentNamesAlone(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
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
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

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

        private static void TestTakeoverSchema1StampsAFreshConfig(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
            File.WriteAllText(destination,
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n\n" +
                "[General]\n" +
                "Takeover Duration = 21\n\n" +
                "[Quota 4]\n" +
                "GrantGroupCredits = 500\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            Assert(log.Errors.Count == 0, "Stamping a plain-layout takeover config emitted an error.");
            AssertContains(result, TakeoverSchemaLine);
            AssertContains(result, "Takeover Duration = 21");
            AssertContains(result, "[Quota 4]");
            AssertContains(result, "GrantGroupCredits = 500");
            AssertContains(result, "LegacyConfigImportVersion = 1");
            Assert(log.Infos.Exists(line => line.Contains("moved=0", StringComparison.Ordinal)
                    && line.Contains("dropped=0", StringComparison.Ordinal)),
                "A plain-layout config should have been stamped without moving or dropping anything.");

            string before = Sha256(destination);
            MonitorTakeoverConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(destination), "Stamping a plain-layout takeover config was not stable.");
        }

        /// <summary>
        /// #714 case (d): the upgrade path that skips every intermediate build. The profile has the
        /// pre-split shared <c>com.y4ngz.company.cfg</c> and no takeover config at all, so the
        /// split importer and the schema pass run back to back on the same launch. The importer's
        /// map targets the plain sections directly, so the numbered names never appear in the
        /// destination even for one write.
        /// </summary>
        private static void TestTakeoverPreSplitProfileLandsInPlainSections(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
            File.WriteAllText(Target(root),
                "[70 - Quota Progression - Shared]\n" +
                "EnableQuotaProgression = false\n\n" +
                "[70 - Quota Progression - Quota 07]\n" +
                "GrantTokensPerPlayer = 8\n\n" +
                "[71 - Monitor Takeover - Shared]\n" +
                "AlarmAudioFile = klaxon.ogg\n" +
                "CeremonyRestoreStatic = false\n\n" +
                "[72 - Monitor Takeover - Presentation]\n" +
                "Mumble Volume = 0.1\n\n" +
                // The pre-fold flat spellings the monolith also carried.
                "[Settings]\n" +
                "Orbit Delay = 6\n" +
                "Override Fifth Monitor = false\n\n" +
                "[Ending]\n" +
                "Survival Duration = 700\n\n" +
                "[Diagnostics]\n" +
                "Verbose Logging = true\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            Assert(log.Errors.Count == 0, "The pre-split takeover upgrade emitted an error.");
            AssertContains(result, TakeoverSchemaLine);
            AssertContains(result, "LegacyConfigImportVersion = 1");
            AssertContains(result, "[General]");
            AssertContains(result, "EnableQuotaProgression = false");
            AssertContains(result, "Orbit Delay = 6");
            AssertContains(result, "[Quota 7]");
            AssertContains(result, "GrantTokensPerPlayer = 8");
            AssertContains(result, "[Audio]");
            // #861: the importer speaks the v1 names; the schema pass renames them on the way in.
            AssertContains(result, "AlarmFile = klaxon.ogg");
            AssertContains(result, "VoiceVolume = 0.1");
            AssertContains(result, "[Rewards Ceremony]");
            AssertContains(result, "CeremonyRestoreStatic = false");
            AssertContains(result, "[Presentation]");
            AssertContains(result, "Override Additional Monitors = false");
            AssertContains(result, "[Diagnostics]");
            AssertContains(result, "Verbose Logging = true");
            AssertDoesNotContain(result, "[70 - Quota Progression");
            AssertDoesNotContain(result, "[71 - Monitor Takeover");
            AssertDoesNotContain(result, "[72 - Monitor Takeover");
            AssertDoesNotContain(result, "Survival Duration");
            AssertDoesNotContain(result, "Override Fifth Monitor");

            string before = Sha256(destination);
            MonitorTakeoverConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(destination), "The pre-split takeover upgrade was not stable on repeat.");
        }

        /// <summary>
        /// #684: the "78 - Ship Systems - " prefix left every section in the config manager
        /// repeating the plugin header above it. Dropping it is a rename of live sections, so the
        /// migration has to move VALUES, not just headers.
        ///
        /// <para>The load-bearing case is the generated one. <c>Fuel Moon Prices</c> and
        /// <c>Fuel Constellations</c> get one key per installed moon/constellation, so their key
        /// names do not exist at compile time and a fixed key list could not carry them. The
        /// per-moon price asserted below is exactly the edit a key-by-key remap would drop on the
        /// floor while every fixed binding appeared to migrate fine.</para>
        ///
        /// <para>Y4NGZTerminalUpgrades' <c>78 - Ship Systems - Monitor Row</c> is seeded here too:
        /// it shares the prefix but belongs to another plugin, and renaming it would move a section
        /// out from under the migration that imports it by that exact name.</para>
        /// </summary>
        private static void TestShipSystemsSectionRename(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, ShipSystemsConfigMigration.DestinationFileName);

            File.WriteAllText(destination,
                "[78 - Ship Systems - Shared]\n" +
                "## A BepInEx description block that must survive the rename.\n" +
                "Enabled = true\n\n" +
                "[78 - Ship Systems - Fuel]\n" +
                "Fuel Tank Size = 321\n\n" +
                "[78 - Ship Systems - Fuel Moon Prices]\n" +
                "Titan = 41.5\n" +
                "41 Experimentation = 3\n\n" +
                "[78 - Ship Systems - Fuel Constellations]\n" +
                "Orion = 19\n\n" +
                "[78 - Ship Systems - Fuel Monitor]\n" +
                "GeneralImprovementsSlot = Screen4\n\n" +
                "[78 - Ship Systems - Battery]\n" +
                "Hits To Break = 19\n\n" +
                "[78 - Ship Systems - Monitor Row]\n" +
                "Enabled = false\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n");

            var config = new ConfigFile();
            var log = new ManualLogSource();
            ShipSystemsConfigMigration.MigrateConfigSafely(config, log);

            string result = File.ReadAllText(destination);
            AssertContains(result, "[Shared]");
            AssertContains(result, "[Fuel]");
            AssertContains(result, "[Fuel Moon Prices]");
            AssertContains(result, "[Fuel Constellations]");
            AssertContains(result, "[Fuel Monitor]");
            AssertContains(result, "[Battery]");

            // Every value moved with its section — the two generated per-moon keys and the
            // per-constellation key included, none of which the migration can name up front.
            AssertContains(result, "Enabled = true");
            AssertContains(result, "Fuel Tank Size = 321");
            AssertContains(result, "Titan = 41.5");
            AssertContains(result, "41 Experimentation = 3");
            AssertContains(result, "Orion = 19");
            AssertContains(result, "GeneralImprovementsSlot = Screen4");
            AssertContains(result, "Hits To Break = 19");
            AssertContains(result, "## A BepInEx description block that must survive the rename.");

            // No Ship Systems section keeps the prefix, and the import stamp is untouched.
            AssertDoesNotContain(result, "[78 - Ship Systems - Shared]");
            AssertDoesNotContain(result, "[78 - Ship Systems - Fuel]");
            AssertDoesNotContain(result, "[78 - Ship Systems - Fuel Moon Prices]");
            AssertDoesNotContain(result, "[78 - Ship Systems - Fuel Constellations]");
            AssertDoesNotContain(result, "[78 - Ship Systems - Fuel Monitor]");
            AssertDoesNotContain(result, "[78 - Ship Systems - Battery]");
            AssertContains(result, "LegacyConfigImportVersion = 1");

            // Another plugin's section keeps its legacy spelling, because another plugin's
            // migration still imports it by that name.
            AssertContains(result, "[78 - Ship Systems - Monitor Row]");

            // The rename wrote, so BepInEx must be told — otherwise its orphan set still holds the
            // old entries and writes them straight back out on the next Save().
            Assert(config.ReloadCount == 1, "The #684 rename must reload the config it rewrote.");
            Assert(log.Errors.Count == 0, "The #684 rename emitted an error.");

            // Idempotence: the old headers are gone from the file, so a second launch finds
            // nothing to rename and writes nothing at all. No stamp is involved.
            string before = Sha256(destination);
            var repeat = new ConfigFile();
            ShipSystemsConfigMigration.MigrateConfigSafely(repeat, new ManualLogSource());
            Assert(before == Sha256(destination), "A second run rewrote the already-renamed config.");
            Assert(repeat.ReloadCount == 0, "A second run reloaded a config it did not change.");
        }

        /// <summary>
        /// A profile that somehow holds BOTH spellings of one section — a config hand-merged from
        /// two installs, say. The live value must win and the stale duplicate must vanish rather
        /// than be appended, or every launch would resurrect an edit the player already replaced.
        /// </summary>
        private static void TestShipSystemsSectionRenameMergesOntoCurrentNames(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, ShipSystemsConfigMigration.DestinationFileName);

            // The legacy copy is FIRST in the file, so a naive "last one wins" merge would pick
            // the stale value. Precedence is by name, not by file order.
            File.WriteAllText(destination,
                "[78 - Ship Systems - Fuel]\n" +
                "Fuel Tank Size = 111\n" +
                "Moon Fuel Cost By Tier = D=6\n\n" +
                "[Fuel]\n" +
                "Fuel Tank Size = 999\n\n" +
                "[78 - Ship Systems - Fuel Moon Prices]\n" +
                "Titan = 41.5\n\n" +
                "[Fuel Moon Prices]\n" +
                "Titan = 88\n" +
                "Rend = 12\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n");

            var config = new ConfigFile();
            ShipSystemsConfigMigration.MigrateConfigSafely(config, new ManualLogSource());

            string result = File.ReadAllText(destination);
            AssertContains(result, "Fuel Tank Size = 999");
            AssertDoesNotContain(result, "Fuel Tank Size = 111");
            // A key only the legacy copy had still carries across.
            AssertContains(result, "Moon Fuel Cost By Tier = D=6");
            // Same rule for a generated key.
            AssertContains(result, "Titan = 88");
            AssertDoesNotContain(result, "Titan = 41.5");
            AssertContains(result, "Rend = 12");
            AssertDoesNotContain(result, "[78 - Ship Systems - ");
            // One [Fuel] header, not two: a duplicate header would let BepInEx re-read the stale
            // block on the next reload.
            Assert(CountOccurrences(result, "[Fuel]") == 1, "The merged section was written twice.");
            Assert(CountOccurrences(result, "[Fuel Moon Prices]") == 1,
                "The merged generated section was written twice.");

            string before = Sha256(destination);
            var repeat = new ConfigFile();
            ShipSystemsConfigMigration.MigrateConfigSafely(repeat, new ManualLogSource());
            Assert(before == Sha256(destination), "The merge was not stable on a second run.");
            Assert(repeat.ReloadCount == 0, "A stable merge must not reload.");
        }

        /// <summary>
        /// A fresh install, or any config already written by the post-#684 build: byte-for-byte
        /// untouched, with no reload. This is the assertion that keeps the rename from becoming a
        /// launch-time rewrite of every player's config forever.
        /// </summary>
        private static void TestShipSystemsCurrentSectionNamesAreLeftAlone(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string destination = Path.Combine(root, ShipSystemsConfigMigration.DestinationFileName);

            string body =
                "[Shared]\n" +
                "Enabled = true\n\n" +
                "[Fuel]\n" +
                "Fuel Tank Size = 321\n\n" +
                "[Fuel Moon Prices]\n" +
                "Titan = 41.5\n\n" +
                "[Battery]\n" +
                "Hits To Break = 19\n\n" +
                "[00 - Split Migration]\n" +
                "LegacyConfigImportVersion = 1\n";
            File.WriteAllText(destination, body);

            var config = new ConfigFile();
            var log = new ManualLogSource();
            ShipSystemsConfigMigration.MigrateConfigSafely(config, log);

            Assert(File.ReadAllText(destination) == body,
                "A config already on the #684 names was rewritten.");
            Assert(config.ReloadCount == 0, "A config with nothing to migrate must not reload.");
            Assert(log.Errors.Count == 0 && log.Infos.Count == 0,
                "A config with nothing to migrate should produce no migration noise.");
        }

        private static void TestShipPlayerSchema(string root)
        {
            Directory.CreateDirectory(root); Paths.ConfigPath=root;
            string path=Path.Combine(root,ShipSystemsConfigMigration.DestinationFileName);
            string original="[00 - Split Migration]\nLegacyConfigImportVersion = 1\n[Fuel]\nTank Size = 175\n[Battery]\nHits To Break = 11\n[74 - Terminal - Shared]\nEnabled = false\n";
            File.WriteAllText(path,original);
            File.WriteAllText(Path.Combine(root,"com.y4ngz.company.terminalupgrades.cfg"),"[00 - Split Migration]\nLegacyConfigImportVersion = 1\n");
            var config=new ConfigFile {ConfigFilePath=path}; var log=new ManualLogSource();
            ShipSystemsConfigMigration.MigrateConfigSafely(config,log);
            string result=File.ReadAllText(path);
            Assert(result.Contains("Tank Capacity = 175")&&result.Contains("Hits to Break = 11"),"Actual migration must preserve player values.");
            Assert(!result.Contains("[74 - Terminal - Shared]"),"Already imported terminal copies must be removed.");
            Assert(File.ReadAllText(path+".pre-player-config-v2.bak")==original,"Full original backup must be exact.");
            int reloads=config.ReloadCount;
            ShipSystemsConfigMigration.MigrateConfigSafely(config,log);
            Assert(File.ReadAllText(path)==result&&config.ReloadCount==reloads,"Repeat actual migration must be stable.");
            Assert(File.ReadAllText(path+".pre-player-config-v2.bak")==original,"Repeat migration cannot overwrite backup.");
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
                    new SplitAssemblyRecord("LGUShipSystems"),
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
            Assert(inspection.LegacyAssemblyNames.Length == 2
                && inspection.LegacyAssemblyNames[0] == "LGUMonitorTakeover"
                && inspection.LegacyAssemblyNames[1] == "LGUShipSystems",
                "Legacy assembly diagnostics were not distinct and deterministic.");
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
            AssertDoesNotContain(result, "Gate A Diagnostic Only");
            AssertDoesNotContain(result, "[Phase 0 Diagnostics]");
            AssertDoesNotContain(result, "[Phase 1.8 Room-Aware Placement]");
            AssertDoesNotContain(result, "[Dead Drop]");
            AssertDoesNotContain(result, "[Blacksite]");
            AssertDoesNotContain(result, "[Contract Balance]");
            AssertDoesNotContain(result, "[Quota Overhaul]");
            AssertDoesNotContain(result, "[Escalations.The Stranger]");
            AssertDoesNotContain(result, "[CCTV Security]");
            AssertDoesNotContain(result, "[Terminal]");
            AssertDoesNotContain(result, "[Fuel]");
            // v16: Contracted's own surface is plain sections now; the numbered
            // Contracted sections and the Bundy tuning sections are gone, while the
            // sibling plugins' orphaned import sources remain.
            AssertContains(result, "[Quota]");
            AssertContains(result, "[Contracts]");
            AssertContains(result, "[Escalations]");
            AssertDoesNotContain(result, "[04 - Quota Overhaul]");
            AssertDoesNotContain(result, "[91 - Escalations - Stranger]");
            AssertDoesNotContain(result, "[96 - CCTV Security - Shared]");
            AssertDoesNotContain(result, "[PairedAnimations]");
            AssertContains(result, "[74 - Terminal - Shared]");
            AssertContains(result, "[78 - Ship Systems - Fuel]");

            Console.WriteLine(
                $"Exact profile schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion} preview: sections={CountConfigSections(result)}, keys={CountConfigKeys(result)}.");
            string previewOut = Environment.GetEnvironmentVariable("Y4NGZ_MIGRATION_PREVIEW_OUT");
            if (!string.IsNullOrEmpty(previewOut))
                File.Copy(Target(root), previewOut, true);

            string before = Sha256(Target(root));
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Exact profile-copy second run was not stable.");

            TestTakeoverProfileCopy(root);
        }

        /// <summary>
        /// #714: the same exact-profile run for the Monitor Takeover file, on the copy the caller
        /// above already made. A real profile's takeover config is the one input this suite cannot
        /// invent: it carries whatever numbered sections the player's install history left behind,
        /// including the retired ending, and every key the player actually customized.
        /// </summary>
        private static void TestTakeoverProfileCopy(string root)
        {
            string destination = Path.Combine(root, MonitorTakeoverConfigMigration.DestinationFileName);
            if (!File.Exists(destination))
                return;

            var log = new ManualLogSource();
            MonitorTakeoverConfigMigration.MigrateConfigSafely(new ConfigFile(), log);
            Assert(log.Errors.Count == 0, "Exact profile-copy takeover migration emitted an error.");

            string result = File.ReadAllText(destination);
            AssertContains(result, TakeoverSchemaLine);
            AssertDoesNotContain(result, "[70 - Quota Progression");
            AssertDoesNotContain(result, "[71 - Monitor Takeover");
            AssertDoesNotContain(result, "[72 - Monitor Takeover");
            AssertDoesNotContain(result, "[73 - Monitor Takeover");
            AssertDoesNotContain(result, "[79 - Monitor Takeover");
            AssertContains(result, "[General]");
            AssertContains(result, "[Presentation]");
            AssertContains(result, "[Diagnostics]");

            Console.WriteLine(
                $"Exact profile takeover schema-v{MonitorTakeoverConfigSchemaMigration.CurrentSchemaVersion} "
                + $"preview: sections={CountConfigSections(result)}, keys={CountConfigKeys(result)}.");

            string before = Sha256(destination);
            MonitorTakeoverConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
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

        private static string CurrentSchemaLine =>
            $"ConfigSchemaVersion = {Y4NGZCompanyConfigMigration.CurrentSchemaVersion}";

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

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
