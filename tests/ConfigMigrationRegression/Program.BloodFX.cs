using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Experience.BloodFX;
using static Checks;

namespace Y4NGZCompany
{
    // BloodVFX config schema 1: every setting leaves [08 - Blood FX] for one of nine sections under a plain name, 'Gore
    // Deaths' is set once from the old gore values, the removed and retired keys go, and a file without that section first
    // takes it from com.y4ngz.company.cfg, which is never written. These rows run BloodFXConfigMigration for real against
    // this suite's BepInEx stubs and read the result back as exact entries.
    internal static partial class Program
    {
        private const string BloodFXCfgName = "com.y4ngz.bloodfx.cfg";
        private const string BloodFXBackupPattern = "com.y4ngz.bloodfx.cfg.pre-schema-v1-*.bak";

        // A BloodVFX 1.1.8 file at its defaults as BepInEx wrote it, in [08 - Blood FX]: the 54 settings, then the four
        // retired killer keys BepInEx keeps in a file once written. Section and NewKey are where schema 1 puts each value;
        // null for the removed and retired keys, which go.
        private static readonly (string OldKey, string Value, string Section, string NewKey)[] BloodFX118Entries =
        {
            ("Enabled", "true", "1 - General", "Blood Effects Enabled"),
            ("Intensity Multiplier", "1", "1 - General", "Blood Amount"),
            ("Suppress Vanilla Blood Pools", "true", "1 - General", "Replace Vanilla Blood"),
            ("Gib Deaths Enabled", "true", null, null),
            ("Gib Death Causes", "Blast", "2 - Gore Deaths", "Deaths That Burst The Body"),
            ("Gib Death Chance", "100", "2 - Gore Deaths", "Burst Chance"),
            ("Gib Partial Causes", "", "2 - Gore Deaths", "Limb Loss Deaths"),
            ("Gib Partial Chance", "0", "2 - Gore Deaths", "Limb Loss Chance"),
            ("Gib Partial Limbs", "head,arm,leg", "2 - Gore Deaths", "Limbs That Can Come Off"),
            ("Gib Impact Velocity", "14", "2 - Gore Deaths", "Hard Hit Limb Tear Speed"),
            ("Gib Impact Window Seconds", "2", "9 - Advanced", "Limb Tear Window"),
            ("Gib Impact Max Limbs", "2", "2 - Gore Deaths", "Max Limbs Torn"),
            ("Gib Piece Lifetime Seconds", "60", "2 - Gore Deaths", "Body Piece Lifetime"),
            ("Gib Survivor Pieces", "6", "2 - Gore Deaths", "Big Pieces Left"),
            ("Gib Chunk Pieces", "14", "2 - Gore Deaths", "Small Chunks Left"),
            ("Gib Audio Volume", "1", "2 - Gore Deaths", "Burst Sound Volume"),
            ("Gib Blood Plume", "true", "2 - Gore Deaths", "Burst Blood Cloud"),
            ("Gib Source Jester", "Full", "3 - Gore By Killer", "Jester Death Effect"),
            ("Gib Source Jester Chance", "100", "3 - Gore By Killer", "Jester Death Chance"),
            ("Gib Source Ghost Girl", "Full", "3 - Gore By Killer", "Ghost Girl Death Effect"),
            ("Gib Source Ghost Girl Chance", "100", "3 - Gore By Killer", "Ghost Girl Death Chance"),
            ("Gib Source Eyeless Dog", "Tear", "3 - Gore By Killer", "Eyeless Dog Death Effect"),
            ("Gib Source Eyeless Dog Chance", "100", "3 - Gore By Killer", "Eyeless Dog Death Chance"),
            ("Gib Source Forest Giant", "Spill", "3 - Gore By Killer", "Forest Giant Death Effect"),
            ("Gib Source Forest Giant Chance", "100", "3 - Gore By Killer", "Forest Giant Death Chance"),
            ("Gib Source Cadaver Bloom", "Spill", "3 - Gore By Killer", "Cadaver Bloom Death Effect"),
            ("Gib Source Cadaver Bloom Chance", "100", "3 - Gore By Killer", "Cadaver Bloom Death Chance"),
            ("Gib Source Creature Mod", "Full", "3 - Gore By Killer", "Modded Creature Death Effect"),
            ("Gib Source Creature Mod Chance", "100", "3 - Gore By Killer", "Modded Creature Death Chance"),
            ("Gib Source Stranger Chainsaw", "Variant", "3 - Gore By Killer", "Stranger Chainsaw Effect"),
            ("Gib Source Stranger Chainsaw Chance", "100", "3 - Gore By Killer", "Stranger Chainsaw Chance"),
            ("Gib Full Velocity", "30", "9 - Advanced", "Burst Speed"),
            ("Gib Partial Velocity", "12", "9 - Advanced", "Limb Loss Speed"),
            ("World Decal Cap", "48", "4 - Blood On Walls And Floors", "Max Wall And Floor Blood"),
            ("Decal Fade Seconds", "1.2", "4 - Blood On Walls And Floors", "Old Blood Fade Time"),
            ("Body Decal Cap Per Player", "8", "5 - Blood On Bodies", "Max Blood On Each Player"),
            ("Creature Body Decal Cap", "10", "5 - Blood On Bodies", "Max Blood On Each Creature"),
            ("Finisher Body Decal Cap", "6", null, null),
            ("Enable Bundy Damage Blood", "true", "5 - Blood On Bodies", "Blood On Bundy"),
            ("Isolate Body Decals On Decal Layer", "false", null, null),
            ("Bloody Footprints Enabled", "true", "6 - Footprints", "Bloody Footprints Enabled"),
            ("Footprint Lifetime Seconds", "45", "6 - Footprints", "Footprint Fade Time"),
            ("Footprint Budget", "64", "6 - Footprints", "Max Footprints"),
            ("Footprint Steps From Wound", "8", "6 - Footprints", "Steps After A Wound"),
            ("Footprint Steps From Pool", "14", "6 - Footprints", "Steps After A Blood Pool"),
            ("Creature Streams Enabled", "true", "7 - Creature Blood", "Creature Streams Enabled"),
            ("Creature Streams Per Creature", "6", "7 - Creature Blood", "Max Streams Per Creature"),
            ("Creature Streams Max", "12", "7 - Creature Blood", "Max Streams Total"),
            ("Creature Stream Decal Streams", "6", "7 - Creature Blood", "Streams That Splash Walls"),
            ("Creature Stream Emission Multiplier", "4", "7 - Creature Blood", "Stream Thickness"),
            ("Max Blood Events Per Second", "2", "8 - Performance", "Max Blood Bursts Per Second"),
            ("Max Viewer Distance", "100", "8 - Performance", "Hide Blood Farther Than"),
            ("Enable Decals On Room Materials", "true", "9 - Advanced", "Show Blood On Facility Walls"),
            ("Debug Logging", "false", "9 - Advanced", "Debug Logging"),
            ("Gib Source Spike Trap", "Full", null, null),
            ("Gib Source Spike Trap Chance", "100", null, null),
            ("Gib Source Barber", "Split", null, null),
            ("Gib Source Barber Chance", "100", null, null)
        };

        /// <summary>
        /// A 1.1.8 file at its defaults: all 51 surviving values reach their new section and key, 'Gore Deaths' becomes
        /// Standard, the three removed and four retired keys go, the original is the one backup, one info line gives the
        /// counts, and the next launch neither writes nor reloads.
        /// </summary>
        private static void TestBloodFX118DefaultFileMovesEverySetting(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            string path = Path.Combine(root, BloodFXCfgName);
            string original = BloodFX118File();
            File.WriteAllText(path, original);

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            Assert(BloodFX118Entries.Length == 58, $"The 1.1.8 table has {BloodFX118Entries.Length} entries, expected 54 settings and 4 retired keys.");
            AssertEntries(path, BloodFXMigratedEntries("Standard"));
            string[] backups = Directory.GetFiles(root, BloodFXBackupPattern);
            Assert(backups.Length == 1 && File.ReadAllText(backups[0]) == original, "[bloodfx-118] The original file is not the one backup.");
            Assert(log.Infos.Count == 1 && log.Warnings.Count == 0 && log.Errors.Count == 0,
                $"[bloodfx-118] Expected one info line and nothing else, got {log.Infos.Count}/{log.Warnings.Count}/{log.Errors.Count}.");
            AssertContains(log.Infos[0],
                "Config schema v1 migration: moved=51, removed=7, goreDeaths=Standard, importedFromCompanyConfig=False, backup=" + backups[0] + ".");
            Assert(config.ReloadCount == 1 && config.SaveOnConfigSet, "[bloodfx-118] The migration must reload exactly once and keep saving on.");

            AssertBloodFXRepeatIsANoOp(root, path, "bloodfx-118", 1);
        }

        /// <summary>
        /// 'Gore Deaths' from the old values: Off when 'Gib Deaths Enabled' reads false (any case); otherwise Custom when
        /// any setting only Custom reads differs from its old default (text without whitespace ignoring case, numbers as
        /// invariant doubles, text that is no number differs); otherwise Standard, whatever the settings every mode reads
        /// hold. The edited values move with the rest.
        /// </summary>
        private static void TestBloodFXGoreDeathsFollowsTheOldGibValues(string root)
        {
            var variants = new (string Name, (string Key, string Value)[] Edits, string GoreDeaths)[]
            {
                ("custom-causes-and-killer", new[] { ("Gib Death Causes", "Blast, Gunshots"), ("Gib Source Jester", "Off") }, "Custom"),
                ("custom-chainsaw-chance", new[] { ("Gib Source Stranger Chainsaw Chance", "50") }, "Custom"),
                ("custom-impact-window", new[] { ("Gib Impact Window Seconds", "0") }, "Custom"),
                ("custom-unparseable-number", new[] { ("Gib Partial Chance", "lots") }, "Custom"),
                ("off", new[] { ("Gib Deaths Enabled", "False"), ("Gib Death Chance", "50") }, "Off"),
                ("standard-spelling",
                    new[] { ("Gib Death Causes", " blast "), ("Gib Partial Limbs", "Head, Arm, Leg"), ("Gib Death Chance", "100.0"), ("Gib Deaths Enabled", "TRUE") },
                    "Standard"),
                ("standard-every-mode-keys", new[] { ("World Decal Cap", "96"), ("Gib Piece Lifetime Seconds", "120"), ("Gib Survivor Pieces", "3") }, "Standard"),
                ("standard-unparseable-switch", new[] { ("Gib Deaths Enabled", "maybe") }, "Standard")
            };
            foreach (var (name, edits, goreDeaths) in variants)
            {
                string dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                Paths.ConfigPath = dir;
                string path = Path.Combine(dir, BloodFXCfgName);
                File.WriteAllText(path, BloodFX118File(edits));

                var config = new ConfigFile { ConfigFilePath = path };
                var log = new ManualLogSource();
                BloodFXConfigMigration.MigrateSafely(config, log);

                AssertEntries(path, BloodFXMigratedEntries(goreDeaths, edits));
                Assert(log.Infos.Count == 1 && log.Errors.Count == 0, $"[bloodfx-{name}] Expected one info line and no error.");
                AssertContains(log.Infos[0], "moved=51, removed=7, goreDeaths=" + goreDeaths + ",");
            }
        }

        /// <summary>
        /// No BloodVFX file yet: the [08 - Blood FX] values of com.y4ngz.company.cfg are imported and moved, the removed
        /// keys among them go, the Company file is neither written nor backed up, the new file has no backup (there was
        /// nothing to replace), and the next launch leaves it as it is.
        /// </summary>
        private static void TestBloodFXImportsTheCompanySectionOnce(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root),
                "[00 - Migration]\nConfigSchemaVersion = " + CurrentSchemaValue + "\n\n" +
                "[08 - Blood FX]\nEnabled = false\nWorld Decal Cap = 96\nGib Deaths Enabled = true\nIsolate Body Decals On Decal Layer = true\n\n" +
                "[Escalations]\nStranger Enabled = false\n");
            string companyHash = Sha256(Target(root));
            string path = Path.Combine(root, BloodFXCfgName);

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            AssertEntries(path,
                ("00 - Migration", "ConfigSchemaVersion", "1"),
                ("1 - General", "Blood Effects Enabled", "false"),
                ("2 - Gore Deaths", "Gore Deaths", "Standard"),
                ("4 - Blood On Walls And Floors", "Max Wall And Floor Blood", "96"));
            Assert(Sha256(Target(root)) == companyHash, "[bloodfx-import] The Company file was written.");
            Assert(Directory.GetFiles(root, "*.bak").Length == 0, "[bloodfx-import] A backup was made with no BloodVFX file to replace.");
            Assert(log.Infos.Count == 1 && log.Errors.Count == 0 && config.ReloadCount == 1,
                "[bloodfx-import] Expected one info line, no error and one reload.");
            AssertContains(log.Infos[0], "moved=2, removed=2, goreDeaths=Standard, importedFromCompanyConfig=True, backup=none.");

            AssertBloodFXRepeatIsANoOp(root, path, "bloodfx-import", 0);
            Assert(Sha256(Target(root)) == companyHash, "[bloodfx-import] The repeat run wrote the Company file.");
        }

        /// <summary>
        /// A fresh install (no BloodVFX file, a Company file without [08 - Blood FX]) gets the stamp alone: no 'Gore
        /// Deaths' entry, no backup, one reload.
        /// </summary>
        private static void TestBloodFXFreshInstallGetsStampOnly(string root)
        {
            Directory.CreateDirectory(root);
            Paths.ConfigPath = root;
            File.WriteAllText(Target(root), "[Escalations]\nStranger Enabled = false\n");
            string path = Path.Combine(root, BloodFXCfgName);

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            AssertEntries(path, ("00 - Migration", "ConfigSchemaVersion", "1"));
            Assert(Directory.GetFiles(root, "*.bak").Length == 0, "[bloodfx-fresh] A fresh install has no file to back up.");
            Assert(config.ReloadCount == 1 && log.Errors.Count == 0 && log.Warnings.Count == 0,
                "[bloodfx-fresh] Expected one reload and no warning or error.");
            AssertContains(log.Infos[0], "moved=0, removed=0, goreDeaths=default, importedFromCompanyConfig=False, backup=none.");
        }

        /// <summary>
        /// A value already under its new name wins over the old one, from the BloodVFX file or from the Company file, and
        /// a 'Gore Deaths' already set is kept even when the old values would give another choice.
        /// </summary>
        private static void TestBloodFXNewNameAndGoreDeathsWin(string root)
        {
            string own = Path.Combine(root, "own");
            Directory.CreateDirectory(own);
            Paths.ConfigPath = own;
            string path = Path.Combine(own, BloodFXCfgName);
            File.WriteAllText(path,
                "[08 - Blood FX]\nWorld Decal Cap = 96\nGib Death Chance = 50\n\n" +
                "[2 - Gore Deaths]\nGore Deaths = Explosions Only\n\n" +
                "[4 - Blood On Walls And Floors]\nMax Wall And Floor Blood = 20\n");

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            AssertEntries(path,
                ("00 - Migration", "ConfigSchemaVersion", "1"),
                ("2 - Gore Deaths", "Gore Deaths", "Explosions Only"),
                ("2 - Gore Deaths", "Burst Chance", "50"),
                ("4 - Blood On Walls And Floors", "Max Wall And Floor Blood", "20"));
            AssertContains(log.Infos[0], "moved=1, removed=1, goreDeaths=Explosions Only, importedFromCompanyConfig=False");

            string imported = Path.Combine(root, "imported");
            Directory.CreateDirectory(imported);
            Paths.ConfigPath = imported;
            File.WriteAllText(Target(imported), "[08 - Blood FX]\nEnabled = false\nWorld Decal Cap = 96\n");
            string importedPath = Path.Combine(imported, BloodFXCfgName);
            File.WriteAllText(importedPath, "[4 - Blood On Walls And Floors]\nMax Wall And Floor Blood = 20\n");

            var importedConfig = new ConfigFile { ConfigFilePath = importedPath };
            var importedLog = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(importedConfig, importedLog);

            AssertEntries(importedPath,
                ("00 - Migration", "ConfigSchemaVersion", "1"),
                ("1 - General", "Blood Effects Enabled", "false"),
                ("2 - Gore Deaths", "Gore Deaths", "Standard"),
                ("4 - Blood On Walls And Floors", "Max Wall And Floor Blood", "20"));
            Assert(Directory.GetFiles(imported, BloodFXBackupPattern).Length == 1, "[bloodfx-new-wins] The BloodVFX file that existed was not backed up.");
            AssertContains(importedLog.Infos[0], "moved=1, removed=1, goreDeaths=Standard, importedFromCompanyConfig=True");
        }

        /// <summary>
        /// An unknown key in [08 - Blood FX] goes with the section on the first run, while an unknown key in a new section
        /// stays. A file already at schema 1, unknown keys and a stray [08 - Blood FX] included, is never touched again
        /// and still binds its saved values; so is a file from a later schema.
        /// </summary>
        private static void TestBloodFXUnknownKeysGoOnceAndV1IsLeftAlone(string root)
        {
            string first = Path.Combine(root, "first");
            Directory.CreateDirectory(first);
            Paths.ConfigPath = first;
            string path = Path.Combine(first, BloodFXCfgName);
            File.WriteAllText(path, BloodFX118File() + "Some Future Key = 7\n\n[9 - Advanced]\nFuture Advanced Key = 3\n");

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            var expected = new List<(string Section, string Key, string Value)>(BloodFXMigratedEntries("Standard"))
            {
                ("9 - Advanced", "Future Advanced Key", "3")
            };
            AssertEntries(path, expected.ToArray());
            AssertContains(log.Infos[0], "moved=51, removed=8, goreDeaths=Standard,");

            foreach ((string name, string schema) in new[] { ("v1", "1"), ("v2", "2") })
            {
                string dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                Paths.ConfigPath = dir;
                string stamped = Path.Combine(dir, BloodFXCfgName);
                File.WriteAllText(stamped,
                    "[00 - Migration]\nConfigSchemaVersion = " + schema + "\n\n" +
                    "[08 - Blood FX]\nEnabled = false\n\n" +
                    "[9 - Advanced]\nBurst Speed = 45.5\nOdd Key = x\n");
                string hash = Sha256(stamped);

                var stampedConfig = new ConfigFile { ConfigFilePath = stamped };
                var stampedLog = new ManualLogSource();
                BloodFXConfigMigration.MigrateSafely(stampedConfig, stampedLog);

                Assert(Sha256(stamped) == hash && stampedConfig.ReloadCount == 0 && Directory.GetFiles(dir).Length == 1,
                    $"[bloodfx-{name}] A file at schema {schema} was rewritten, reloaded or backed up.");
                Assert(stampedLog.Infos.Count == 0 && stampedLog.Warnings.Count == 0 && stampedLog.Errors.Count == 0,
                    $"[bloodfx-{name}] A file at schema {schema} logged.");
                Assert(stampedConfig.Bind("9 - Advanced", "Burst Speed", 30f).Value == 45.5f
                       && stampedConfig.Bind("1 - General", "Blood Effects Enabled", true).Value,
                    $"[bloodfx-{name}] A file at schema {schema} did not bind its saved value, or bound the stray old one.");
            }
        }

        /// <summary>
        /// A failed migration never throws: it logs one error that says nothing is saved this session, turns saving off so
        /// the new keys are not written at their defaults (they would outrank the old values when it runs again next launch),
        /// leaves the file as it was, and reloads only a file that exists.
        /// </summary>
        private static void TestBloodFXMigrateSafelyNeverThrows(string root)
        {
            string noFile = Path.Combine(root, "no-file");
            Directory.CreateDirectory(noFile);
            Paths.ConfigPath = noFile;
            File.WriteAllText(Target(noFile), "[08 - Blood FX]\nEnabled = false\n");
            // A folder where the file should be: the read finds no file and the final move fails.
            string path = Path.Combine(noFile, BloodFXCfgName);
            Directory.CreateDirectory(path);

            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);

            Assert(log.Errors.Count == 1 && log.Infos.Count == 0 && log.Warnings.Count == 0,
                $"[bloodfx-failure] Expected one error and nothing else, got {log.Errors.Count}/{log.Infos.Count}/{log.Warnings.Count}.");
            AssertContains(log.Errors[0], "[Y4NGZCompany.BloodFX] Config migration failed; settings are not saved this session");
            Assert(!config.SaveOnConfigSet, "[bloodfx-failure] Saving stayed on after the migration failed.");
            Assert(config.ReloadCount == 0, "[bloodfx-failure] The failed migration reloaded a file that does not exist.");
            Assert(Directory.Exists(path) && Directory.GetFiles(noFile).Length == 1, "[bloodfx-failure] The failed migration left a file behind.");

            string existing = Path.Combine(root, "existing");
            Directory.CreateDirectory(existing);
            string existingPath = Path.Combine(existing, BloodFXCfgName);
            File.WriteAllText(existingPath, "[1 - General]\nBlood Effects Enabled = false\n");
            string hash = Sha256(existingPath);
            // No config folder: the Company file lookup throws before anything is written.
            Paths.ConfigPath = null;
            var existingConfig = new ConfigFile { ConfigFilePath = existingPath };
            var existingLog = new ManualLogSource();
            try
            {
                BloodFXConfigMigration.MigrateSafely(existingConfig, existingLog);
            }
            finally
            {
                Paths.ConfigPath = existing;
            }

            Assert(existingLog.Errors.Count == 1 && existingLog.Infos.Count == 0 && existingLog.Warnings.Count == 0,
                "[bloodfx-failure-existing] Expected one error and nothing else.");
            Assert(!existingConfig.SaveOnConfigSet, "[bloodfx-failure-existing] Saving stayed on after the migration failed.");
            Assert(existingConfig.ReloadCount == 1, "[bloodfx-failure-existing] The failed migration must reload the existing file once.");
            Assert(Sha256(existingPath) == hash && Directory.GetFiles(existing).Length == 1,
                "[bloodfx-failure-existing] The failed migration changed the file or left another behind.");
        }

        private static void AssertBloodFXRepeatIsANoOp(string root, string path, string row, int backups)
        {
            string hash = Sha256(path);
            var config = new ConfigFile { ConfigFilePath = path };
            var log = new ManualLogSource();
            BloodFXConfigMigration.MigrateSafely(config, log);
            Assert(Sha256(path) == hash && config.ReloadCount == 0 && log.Infos.Count == 0
                   && Directory.GetFiles(root, BloodFXBackupPattern).Length == backups,
                $"[{row}] The second run rewrote, reloaded, logged or backed up the migrated file.");
        }

        /// <summary>The 1.1.8 defaults file with <paramref name="edits"/> applied, comments and blank lines as BepInEx writes them.</summary>
        private static string BloodFX118File(params (string Key, string Value)[] edits)
        {
            var text = new StringBuilder("## Settings file was created by plugin BloodVFX v1.1.8\n\n[08 - Blood FX]\n\n");
            foreach (var (oldKey, value, _, _) in BloodFX118Entries)
            {
                text.Append("# Default value: ").Append(value).Append('\n');
                text.Append(oldKey).Append(" = ").Append(Edited(oldKey, value, edits)).Append("\n\n");
            }

            return text.ToString();
        }

        /// <summary>Every entry a migrated 1.1.8 file holds: the stamp, 'Gore Deaths' and each moved value, trimmed as read.</summary>
        private static (string Section, string Key, string Value)[] BloodFXMigratedEntries(string goreDeaths, params (string Key, string Value)[] edits)
        {
            var entries = new List<(string Section, string Key, string Value)>
            {
                ("00 - Migration", "ConfigSchemaVersion", "1"),
                ("2 - Gore Deaths", "Gore Deaths", goreDeaths)
            };
            foreach ((string oldKey, string value, string section, string newKey) in BloodFX118Entries)
            {
                if (newKey != null)
                    entries.Add((section, newKey, Edited(oldKey, value, edits).Trim()));
            }

            return entries.ToArray();
        }

        private static string Edited(string key, string value, (string Key, string Value)[] edits)
        {
            foreach ((string editKey, string editValue) in edits)
            {
                if (editKey == key)
                    value = editValue;
            }

            return value;
        }
    }
}
