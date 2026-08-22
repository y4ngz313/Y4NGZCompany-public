using System;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Core;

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
                TestReloadFailureCannotEscape(Path.Combine(root, "failure"));
                TestLocalDataDirectoryMigration(Path.Combine(root, "local-data-dirs"));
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
            AssertContains(result, "BreakerCount = 9");
            AssertContains(result, "Payload.Weight = 9");
            AssertContains(result, "None.Weight = 4");
            AssertDoesNotContain(result, "None.MoonAllowList");
            AssertContains(result, "ShadowRaid.Weight = 2");
            AssertContains(result, "Payload.MoonAllowList = Titan,Artifice");
            AssertContains(result, "ShadowRaid.MoonAllowList = Rend");
            AssertContains(result, "Defuse.InteriorDenyList = FacilityFlow");
            AssertContains(result, "[02 - Contract Selection - Scoped Weights]");
            AssertContains(result, "MoonContractWeights = Titan:Payload=8");
            AssertContains(result, "[03 - Contract Rewards]");
            AssertContains(result, "RewardPenaltyPercentByTier = D=10,C=15,B=20,A=25,S=30");
            AssertContains(result, "ExplosionRadiusMeters = 6");
            AssertContains(result, "InteractDistanceMeters = 4");
            AssertContains(result, "DrillDurationSeconds = 77");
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
            AssertContains(result, "[Spawning]");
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
            AssertDoesNotContain(result, "[Defuse]");
            AssertDoesNotContain(result, "[Dead Drop]");
            AssertDoesNotContain(result, "[Blacksite]");
            AssertDoesNotContain(result, "GatePrefabName");
            AssertDoesNotContain(result, "[Contracts]");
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
            AssertContains(result, "None.Weight = 2");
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
            AssertContains(result, "WaveCount = 7");
            AssertContains(result, "WaveDurationSeconds = 47");
            AssertContains(result, "EnemiesPerWave = 3");
            AssertContains(result, "WaveCount = 6");
            AssertContains(result, "WaveDurationSeconds = 61");
            AssertContains(result, "EnemiesPerWave = 4");
            AssertContains(result, "WaveCount = 5");
            AssertContains(result, "WaveDurationSeconds = 79");
            AssertContains(result, "EnemiesPerWave = 5");
            AssertContains(result, "WaveCount = 4");
            AssertContains(result, "WaveDurationSeconds = 93");
            AssertContains(result, "EnemiesPerWave = 6");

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
            // Customized siblings in the same section survive with their values intact.
            AssertContains(result, "KnockdownImmunitySeconds = 45");
            AssertContains(result, "StaggerKnockdownImpactSlowdown = 0.8");
            AssertContains(result, "BasicAttackRange = 3.5");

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
            AssertContains(result, "FixtureWidthMeters = 2.7");
            AssertContains(result, "RepairHoldSeconds = 5");
            AssertContains(result, "MalfunctionIntervalMinSeconds = 30");

            string before = Sha256(Target(root));
            var repeatConfig = new ConfigFile();
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(repeatConfig, new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Schema-v15 Waste Disposal migration was not stable on repeat.");
            Assert(repeatConfig.ReloadCount == 0, "Stable schema-v15 repeat should not reload config.");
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
            AssertDoesNotContain(result, "[Defuse]");
            AssertDoesNotContain(result, "[Blacksite]");
            AssertDoesNotContain(result, "[Contracts]");
            AssertDoesNotContain(result, "[Contract Balance]");
            AssertDoesNotContain(result, "[Quota Overhaul]");
            AssertDoesNotContain(result, "[Escalations.The Stranger]");
            AssertDoesNotContain(result, "[CCTV Security]");
            AssertDoesNotContain(result, "[Terminal]");
            AssertDoesNotContain(result, "[Fuel]");
            AssertContains(result, "[04 - Quota Overhaul]");
            AssertContains(result, "[74 - Terminal - Shared]");
            AssertContains(result, "[78 - Ship Systems - Fuel]");
            AssertContains(result, "[91 - Escalations - Stranger]");
            AssertContains(result, "[96 - CCTV Security - Shared]");

            Console.WriteLine(
                $"Exact profile schema-v{Y4NGZCompanyConfigMigration.CurrentSchemaVersion} preview: sections={CountConfigSections(result)}, keys={CountConfigKeys(result)}.");

            string before = Sha256(Target(root));
            Y4NGZCompanyConfigMigration.MigrateConfigSafely(new ConfigFile(), new ManualLogSource());
            Assert(before == Sha256(Target(root)), "Exact profile-copy second run was not stable.");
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
