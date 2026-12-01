using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Y4NGZCompany.Contracts.Payload;
using Y4NGZCore.Configuration;

namespace Y4NGZCompany.Core
{
    /// <summary>
    /// Contracted's schema migration for <c>com.y4ngz.company.cfg</c>.
    ///
    /// <para><b>v16 is the floor.</b> v16 is the plain-section schema. An older
    /// profile is not migrated: its entries in the sections Contracted binds are dropped, so those
    /// settings come back at their defaults, and one warning names the backup. Every other entry
    /// stays, because LethalCCTV, BloodFX and Y4NGZUI read this file once as the import source for
    /// the settings they took with them, and they gate that import on their own files, not on this
    /// schema.</para>
    ///
    /// <para>v17-v19 retire obsolete settings. v20 rewrites the legacy reward/penalty percentages
    /// into ordered effect lists before retiring the old keys. v21 retires the two unused
    /// [Company Stash Loot] settings, the Blacksite soldier model toggle and two diagnostics
    /// settings whose code is gone. v22 retires [HUD] Hide HUD During Performance Report: the report
    /// follows Y4NGZUI's one Hide HUD setting for landing, takeoff and the report. v23 turns
    /// [Escalations] Congregation Enabled off once and, when all four selection weights still hold the
    /// old defaults, moves them to the new ones. v24 moves each [Payload] speed setting that still holds
    /// its old default to the new one. Every other retained value stays unchanged.</para>
    /// </summary>
    internal static class Y4NGZCompanyConfigMigration
    {
        internal const int CurrentSchemaVersion = 24;
        private const int OldestMigratedSchemaVersion = 16;
        private const string MigrationSection = "00 - Migration";
        private const string MigrationVersionKey = "ConfigSchemaVersion";
        private const string ConfigHeader =
            "## Y4NGZCompany configuration. Legacy section names were normalized automatically.";

        // Retirement tables: a null key retires a whole section; a null section matches every section.
        // Literals, not ContractedConfigSections constants: a row has to keep naming its section
        // after the constant for it is gone.

        // v17: the soldier has one decision core, so the key selects nothing.
        private static readonly (string Section, string Key)[] RetiredInSchema17 =
        {
            ("Escalations", "Blacksite Decision Core"),
        };

        // v18: settings whose code is deleted. Schema 18 reached playtest profiles, so this
        // table is closed: a further retirement needs a later table.
        private static readonly (string Section, string Key)[] RetiredInSchema18 =
        {
            // Native Defuse is deleted. LGU Defusal is a different contract in [Defusal] and stays.
            ("Defuse", null),
            ("Diagnostics", "Defuse Debug Logging"),
            ("Diagnostics", "Path LOS Caller Capture Seconds"),
            ("Diagnostics", "Blacksite Detail Capture Seconds"),
            ("Survey", "Held Position Offset (tuning)"),
            ("Survey", "Held Rotation Offset (tuning)"),
            // Fingerprint of the removed pre-fold config import.
            (MigrationSection, "LegacySourceFingerprint"),
        };

        // v19: the Whistleblower always uses the vanilla player rig, so the model toggle selects nothing.
        // Playtest builds stamp profiles with schema 19, so this table is closed.
        private static readonly (string Section, string Key)[] RetiredInSchema19 =
        {
            ("Whistleblower", "Use Vanilla-Friendly Model"),
        };

        // v20: percentages migrate into effect lists before their keys are retired.
        private static readonly (string Section, string Key)[] RetiredInSchema20 =
        {
            ("Contracts", "Reward And Penalty Percent By Risk"),
            (null, "Reward Percent Override"),
            (null, "Failure Penalty Percent Override"),
        };

        // v21: settings whose code is removed, so the keys select nothing. Nothing reads the stash
        // loot keys; the Blacksite soldier always uses the vanilla-friendly model; the input
        // watchdog and the dungeon size cap do not exist.
        private static readonly (string Section, string Key)[] RetiredInSchema21 =
        {
            ("Company Stash Loot", "Extra Loot Rolls"),
            ("Company Stash Loot", "Loot Items"),
            ("Escalations", "Blacksite Retrieval Use Vanilla-Friendly Model"),
            ("Diagnostics", "Local Input State Watchdog Enabled"),
            ("Diagnostics", "Dungeon Size Soft Cap"),
        };

        // v22: the report's HUD hide follows Y4NGZUI's [Hide HUD] During Landing, Takeoff And Report,
        // read through Core, so the key selects nothing; its saved value is not carried over.
        private static readonly (string Section, string Key)[] RetiredInSchema22 =
        {
            ("HUD", "Hide HUD During Performance Report"),
        };

        // v23: each [Escalations] selection weight with the default it is compared against and the one it moves to.
        private static readonly (string Key, float OldDefault, float NewDefault)[] EscalationWeights =
        {
            ("No Escalation Weight", 0.55f, EscalationConfigDefaults.NoneWeight),
            ("Stranger Chance", 0.15f, EscalationConfigDefaults.StrangerChance),
            ("Blacksite Retrieval Chance", 0.15f, EscalationConfigDefaults.BlacksiteRetrievalChance),
            ("Congregation Chance", 0.15f, EscalationConfigDefaults.CongregationChance),
        };

        // v24: each [Payload] speed setting with the default it is compared against and the one it moves to.
        private static readonly (string Key, float OldDefault, float NewDefault)[] PayloadSpeeds =
        {
            ("Push Speed Multiplier", 0.45f, PayloadCartMotionMath.DefaultPushSpeedMultiplier),
            ("Reverse Input Multiplier", 0.6f, PayloadCartMotionMath.DefaultReverseInputMultiplier),
            ("Uphill Minimum Speed Multiplier", 0.55f, PayloadCartMotionMath.DefaultUphillMinimumSpeedMultiplier),
        };

        internal static void MigrateConfigSafely(ConfigFile config, ManualLogSource log)
        {
            try
            {
                MigrateConfig(config, log);
            }
            catch (Exception ex)
            {
                log.LogError($"Config migration failed; continuing startup with the current config: {ex}");
                try { config.Reload(); }
                catch (Exception reloadEx) { log.LogWarning($"Config reload after migration failure also failed: {reloadEx.Message}"); }
            }
        }

        private static void MigrateConfig(ConfigFile config, ManualLogSource log)
        {
            string path = Path.Combine(Paths.ConfigPath, Plugin.Guid + ".cfg");
            Dictionary<ConfigDefinition, string> values = ConfigValuesFile.Read(path);
            int previousSchemaVersion =
                ConfigValuesFile.ReadSchemaVersion(values, MigrationSection, MigrationVersionKey);
            if (previousSchemaVersion >= CurrentSchemaVersion)
                return;

            // A missing or empty file is a fresh install, not an old profile: it only gets the stamp.
            bool belowFloor = previousSchemaVersion < OldestMigratedSchemaVersion && HasSettings(values);
            int removed = 0;
            int converted = 0;
            if (belowFloor)
            {
                HashSet<string> contractedSections = ContractedSectionNames();
                removed += RemoveWhere(values, definition => contractedSections.Contains(definition.Section));
            }

            if (previousSchemaVersion < 17)
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema17, definition));
            if (previousSchemaVersion < 18)
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema18, definition));
            if (previousSchemaVersion < 19)
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema19, definition));
            if (previousSchemaVersion < 20)
            {
                converted = ConvertLegacyEffectSettings(values);
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema20, definition));
            }
            if (previousSchemaVersion < 21)
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema21, definition));
            if (previousSchemaVersion < 22)
                removed += RemoveWhere(values, definition => IsRetired(RetiredInSchema22, definition));
            if (previousSchemaVersion < 23)
                converted += RetuneEscalations(values);
            if (previousSchemaVersion < 24)
                converted += RetunePayloadSpeeds(values);

            ConfigValuesFile.StampSchemaVersion(values, MigrationSection, MigrationVersionKey, CurrentSchemaVersion);
            string backupPath = ConfigValuesFile.WriteAtomic(path, values, ConfigHeader, CurrentSchemaVersion);
            if (belowFloor)
            {
                log.LogWarning(
                    $"Contracted config schema v{previousSchemaVersion} is older than v{OldestMigratedSchemaVersion} " +
                    "and is not migrated; Contracted settings reset to defaults. " +
                    $"Backup: {backupPath}");
            }

            config.Reload();
            log.LogInfo(
                $"Completed config schema v{previousSchemaVersion} -> v{CurrentSchemaVersion} migration: converted={converted}, removed={removed}.");
        }

        private static int ConvertLegacyEffectSettings(Dictionary<ConfigDefinition, string> values)
        {
            var replacements = new Dictionary<ConfigDefinition, string>();
            foreach (KeyValuePair<ConfigDefinition, string> entry in values)
            {
                if (entry.Key.Section == "Contracts" && entry.Key.Key == "Reward And Penalty Percent By Risk")
                {
                    string effects = ConvertLegacyTierPercentages(entry.Value);
                    replacements[new ConfigDefinition("Contracts", "Reward Effects By Risk")] = effects;
                    replacements[new ConfigDefinition("Contracts", "Penalty Effects By Risk")] = effects;
                    continue;
                }

                string replacementKey;
                if (entry.Key.Key == "Reward Percent Override")
                    replacementKey = "Reward Effects Override";
                else if (entry.Key.Key == "Failure Penalty Percent Override")
                    replacementKey = "Penalty Effects Override";
                else
                    continue;

                if (int.TryParse(entry.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent)
                    && percent >= 0)
                    replacements[new ConfigDefinition(entry.Key.Section, replacementKey)] = FormatQuotaEffect(percent);
            }

            int converted = 0;
            foreach (KeyValuePair<ConfigDefinition, string> replacement in replacements)
            {
                if (values.ContainsKey(replacement.Key))
                    continue;
                values.Add(replacement.Key, replacement.Value);
                converted++;
            }
            return converted;
        }

        // Congregation Enabled goes false whatever it saved. The weights move to the new defaults only
        // when every weight the file holds is still the old default; a missing weight binds the new
        // default already, so it is neither compared nor written. A changed or unparseable weight
        // leaves all of them alone.
        private static int RetuneEscalations(Dictionary<ConfigDefinition, string> values)
        {
            int changed = 0;
            var congregation = new ConfigDefinition("Escalations", "Congregation Enabled");
            if (values.TryGetValue(congregation, out string enabled)
                && !string.Equals(enabled, bool.FalseString, StringComparison.OrdinalIgnoreCase))
            {
                values[congregation] = "false";
                changed++;
            }

            foreach ((string key, float oldDefault, _) in EscalationWeights)
            {
                if (values.TryGetValue(new ConfigDefinition("Escalations", key), out string text)
                    && !(float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float weight)
                        && weight == oldDefault))
                    return changed;
            }

            foreach ((string key, _, float newDefault) in EscalationWeights)
            {
                var definition = new ConfigDefinition("Escalations", key);
                if (!values.ContainsKey(definition))
                    continue;
                values[definition] = newDefault.ToString(CultureInfo.InvariantCulture);
                changed++;
            }
            return changed;
        }

        // Each [Payload] speed setting that still holds its old default moves to the new one, compared as
        // an invariant-culture number so "0.450" counts. A changed, unparseable or missing setting is left
        // alone; a missing one binds the new default already.
        private static int RetunePayloadSpeeds(Dictionary<ConfigDefinition, string> values)
        {
            int changed = 0;
            foreach ((string key, float oldDefault, float newDefault) in PayloadSpeeds)
            {
                var definition = new ConfigDefinition("Payload", key);
                if (!values.TryGetValue(definition, out string text)
                    || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || value != oldDefault)
                    continue;
                values[definition] = newDefault.ToString(CultureInfo.InvariantCulture);
                changed++;
            }
            return changed;
        }

        private static string ConvertLegacyTierPercentages(string text)
        {
            var tiers = new List<string>();
            foreach (string pair in (text ?? string.Empty).Split(new[] { ',', ';' }))
            {
                int separator = pair.IndexOf('=');
                if (separator < 0 || !int.TryParse(pair.Substring(separator + 1),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent))
                    continue;
                for (int i = 0; i < separator; i++)
                {
                    char tier = char.ToUpperInvariant(pair[i]);
                    if ("SABCD".IndexOf(tier) < 0)
                        continue;
                    tiers.Add(tier + "=" + FormatQuotaEffect(Math.Max(0, percent)));
                    break;
                }
            }
            return tiers.Count == 0 ? "quota_percent:25" : string.Join(";", tiers);
        }

        private static string FormatQuotaEffect(int percent)
        {
            return percent == 0 ? "none" : "quota_percent:" + Math.Min(100, percent).ToString(CultureInfo.InvariantCulture);
        }

        private static bool HasSettings(Dictionary<ConfigDefinition, string> values)
        {
            foreach (ConfigDefinition definition in values.Keys)
            {
                if (definition.Section != MigrationSection)
                    return true;
            }
            return false;
        }

        // Every section the current Contracted binds, read from the one table that names them, so
        // a section added there is reset here without a second list to keep in step. A section
        // that has no binding but that older profiles filled is named here as a literal.
        private static HashSet<string> ContractedSectionNames()
        {
            var sections = new HashSet<string>(StringComparer.Ordinal) { "Company Stash Loot" };
            foreach (FieldInfo field in typeof(ContractedConfigSections).GetFields(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (field.IsLiteral && field.FieldType == typeof(string))
                    sections.Add((string)field.GetRawConstantValue());
            }
            return sections;
        }

        private static bool IsRetired((string Section, string Key)[] table, ConfigDefinition definition)
        {
            foreach ((string section, string key) in table)
            {
                if ((section == null || definition.Section == section) && (key == null || definition.Key == key))
                    return true;
            }
            return false;
        }

        private static int RemoveWhere(
            Dictionary<ConfigDefinition, string> values,
            Func<ConfigDefinition, bool> remove)
        {
            var doomed = new List<ConfigDefinition>();
            foreach (ConfigDefinition definition in values.Keys)
            {
                if (remove(definition))
                    doomed.Add(definition);
            }

            foreach (ConfigDefinition definition in doomed)
                values.Remove(definition);
            return doomed.Count;
        }
    }
}
