using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.Defuse;
namespace Y4NGZCompany.Contracts._Shared
{
    internal enum ContractRiskLevel
    {
        C,
        B,
        A,
        S
    }

    internal static class ContractRisk
    {
        internal static ContractRiskLevel Current
        {
            get
            {
                string value = StartOfRound.Instance?.currentLevel?.riskLevel;
                return Parse(value);
            }
        }

        internal static ContractRiskLevel Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return ContractRiskLevel.C;

            switch (char.ToUpperInvariant(value.Trim()[0]))
            {
                case 'S': return ContractRiskLevel.S;
                case 'A': return ContractRiskLevel.A;
                case 'B': return ContractRiskLevel.B;
                default: return ContractRiskLevel.C;
            }
        }
    }

    internal readonly struct DefuseEffectiveSettings
    {
        internal readonly ContractRiskLevel Risk;
        internal readonly float DeadlineNormalizedTime;
        internal readonly float ExplosionRadiusMeters;
        internal readonly int MinCorrectWireInputs;
        internal readonly int MaxCorrectWireInputs;
        internal readonly float InteractDistanceMeters;
        internal readonly bool UseFacilityMeltdownOnFailure;

        internal DefuseEffectiveSettings(
            ContractRiskLevel risk,
            float deadlineNormalizedTime,
            float explosionRadiusMeters,
            int minCorrectWireInputs,
            int maxCorrectWireInputs,
            float interactDistanceMeters,
            bool useFacilityMeltdownOnFailure)
        {
            Risk = risk;
            DeadlineNormalizedTime = Mathf.Clamp(deadlineNormalizedTime, 0.1f, 0.95f);
            ExplosionRadiusMeters = Mathf.Clamp(explosionRadiusMeters, 1f, 30f);
            MinCorrectWireInputs = Mathf.Clamp(minCorrectWireInputs, 1, DefuseRules.MaxWireSlots);
            MaxCorrectWireInputs = Mathf.Clamp(
                maxCorrectWireInputs,
                MinCorrectWireInputs,
                DefuseRules.MaxWireSlots);
            InteractDistanceMeters = Mathf.Clamp(interactDistanceMeters, 1f, 6f);
            UseFacilityMeltdownOnFailure = useFacilityMeltdownOnFailure;
        }
    }

    internal sealed class DefuseBalanceConfig
    {
        internal const string BombPrefabName = "P_DeadDrop_BombPreview";
        internal const float BombScale = 1f;
        internal const float BombVerticalOffsetMeters = 0.05f;

        // Elevated procedural tier (#548): the bomb may rest on a stable prop top whose
        // surface sits inside this band above the room's floor plane.
        internal const float ElevatedMinHeightMeters = 0.65f;
        internal const float ElevatedMaxHeightMeters = 1.30f;

        private readonly ConfigEntry<float> _interactDistance;
        private readonly ConfigEntry<bool> _elevatedPlacement;
        private readonly ConfigEntry<bool> _useFacilityMeltdown;
        private readonly ConfigEntry<bool> _forceAllMoons;
        private readonly ConfigEntry<bool> _debugLogging;
        private readonly RiskEntries _riskC;
        private readonly RiskEntries _riskB;
        private readonly RiskEntries _riskA;
        private readonly RiskEntries _riskS;

        internal DefuseBalanceConfig(ConfigFile config)
        {
            Dictionary<ConfigDefinition, string> rawValues = ReadRawValues(config.ConfigFilePath);
            _interactDistance = config.Bind(
                "30 - Defuse - Shared",
                "InteractDistanceMeters",
                2.8f,
                new ConfigDescription(
                    "Maximum distance in meters for wire and keypad interaction.",
                    new AcceptableValueRange<float>(1f, 6f)));

            _elevatedPlacement = config.Bind(
                "30 - Defuse - Shared",
                "ElevatedBombPlacement",
                true,
                "Allow the procedural bomb placement to rest the bomb on stable prop tops " +
                $"({ElevatedMinHeightMeters:0.00}-{ElevatedMaxHeightMeters:0.00} m above the floor) before falling back to the floor.");

            // #220: INERT. A failed Defuse now always starts the FacilityMeltdown sequence
            // when the mod is installed, and the blast happens alongside it rather than
            // instead of it, so there is nothing left for this to gate. The key stays bound
            // so existing config files and the migration table keep validating; removing it
            // is a config-schema change and belongs in its own pass.
            _useFacilityMeltdown = config.Bind(
                "30 - Defuse - Shared",
                "UseFacilityMeltdownOnFailure",
                false,
                "UNUSED as of #220: a failed Defuse always triggers FacilityMeltdown when it is installed.");

            _riskC = new RiskEntries(config, "31 - Defuse - Risk C");
            _riskB = new RiskEntries(config, "32 - Defuse - Risk B");
            _riskA = new RiskEntries(config, "33 - Defuse - Risk A");
            _riskS = new RiskEntries(config, "34 - Defuse - Risk S");

            _forceAllMoons = config.Bind(
                "99 - Diagnostics",
                "DefuseForceAllMoons",
                false,
                "Force Defuse onto every contract-valid moon for testing.");
            _debugLogging = config.Bind(
                "99 - Diagnostics",
                "DefuseDebugLogging",
                false,
                "Enable detailed Defuse diagnostic logging.");

            ImportLegacyValues(rawValues);
        }

        internal bool ForceAllMoons => _forceAllMoons.Value;
        internal bool DebugLogging => _debugLogging.Value;
        internal bool ElevatedBombPlacement => _elevatedPlacement.Value;

        internal DefuseEffectiveSettings GetEffective()
        {
            ContractRiskLevel risk = ContractRisk.Current;
            RiskEntries entries = GetRiskEntries(risk);
            return new DefuseEffectiveSettings(
                risk,
                entries.DeadlineNormalizedTime.Value,
                entries.ExplosionRadiusMeters.Value,
                entries.MinCorrectWireInputs.Value,
                entries.MaxCorrectWireInputs.Value,
                _interactDistance.Value,
                _useFacilityMeltdown.Value);
        }

        internal string BuildAuditLine()
        {
            DefuseEffectiveSettings value = GetEffective();
            return $"risk={value.Risk} deadline={value.DeadlineNormalizedTime:0.###} " +
                   $"blast={value.ExplosionRadiusMeters:0.##}m wires={value.MinCorrectWireInputs}-{value.MaxCorrectWireInputs} " +
                   $"interact={value.InteractDistanceMeters:0.##}m meltdown={value.UseFacilityMeltdownOnFailure}";
        }

        private RiskEntries GetRiskEntries(ContractRiskLevel risk)
        {
            switch (risk)
            {
                case ContractRiskLevel.S: return _riskS;
                case ContractRiskLevel.A: return _riskA;
                case ContractRiskLevel.B: return _riskB;
                default: return _riskC;
            }
        }

        private void ImportLegacyValues(Dictionary<ConfigDefinition, string> rawValues)
        {
            int imported = 0;
            imported += ImportFloat(
                rawValues,
                new ConfigDefinition("Defuse", "InteractDistance"),
                new ConfigDefinition("30 - Defuse - Shared", "InteractDistanceMeters"),
                _interactDistance);
            imported += ImportBool(
                rawValues,
                new ConfigDefinition("Defuse", "UseFacilityMeltdownOnFailure"),
                new ConfigDefinition("30 - Defuse - Shared", "UseFacilityMeltdownOnFailure"),
                _useFacilityMeltdown);
            imported += ImportBool(
                rawValues,
                new ConfigDefinition("Defuse", "ForceAllMoonsContract"),
                new ConfigDefinition("99 - Diagnostics", "DefuseForceAllMoons"),
                _forceAllMoons);

            var oldExplosion = new ConfigDefinition("Defuse", "ExplosionRadius");
            imported += ImportFloat(rawValues, oldExplosion, new ConfigDefinition("31 - Defuse - Risk C", "ExplosionRadiusMeters"), _riskC.ExplosionRadiusMeters);
            imported += ImportFloat(rawValues, oldExplosion, new ConfigDefinition("32 - Defuse - Risk B", "ExplosionRadiusMeters"), _riskB.ExplosionRadiusMeters);
            imported += ImportFloat(rawValues, oldExplosion, new ConfigDefinition("33 - Defuse - Risk A", "ExplosionRadiusMeters"), _riskA.ExplosionRadiusMeters);
            imported += ImportFloat(rawValues, oldExplosion, new ConfigDefinition("34 - Defuse - Risk S", "ExplosionRadiusMeters"), _riskS.ExplosionRadiusMeters);

            if (imported > 0)
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Defuse] Imported {imported} legacy value(s) into the typed risk schema.");
        }

        private static int ImportFloat(
            Dictionary<ConfigDefinition, string> values,
            ConfigDefinition oldDefinition,
            ConfigDefinition newDefinition,
            ConfigEntry<float> target)
        {
            if (values.ContainsKey(newDefinition)
                || !values.TryGetValue(oldDefinition, out string raw)
                || !float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                return 0;
            }

            target.Value = parsed;
            return 1;
        }

        private static int ImportBool(
            Dictionary<ConfigDefinition, string> values,
            ConfigDefinition oldDefinition,
            ConfigDefinition newDefinition,
            ConfigEntry<bool> target)
        {
            if (values.ContainsKey(newDefinition)
                || !values.TryGetValue(oldDefinition, out string raw)
                || !bool.TryParse(raw, out bool parsed))
            {
                return 0;
            }

            target.Value = parsed;
            return 1;
        }

        private static Dictionary<ConfigDefinition, string> ReadRawValues(string path)
        {
            var result = new Dictionary<ConfigDefinition, string>();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return result;

            string section = null;
            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                if (string.IsNullOrWhiteSpace(section))
                    continue;
                int separator = line.IndexOf('=');
                if (separator <= 0)
                    continue;
                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                result[new ConfigDefinition(section, key)] = value;
            }

            return result;
        }

        private sealed class RiskEntries
        {
            internal readonly ConfigEntry<float> DeadlineNormalizedTime;
            internal readonly ConfigEntry<float> ExplosionRadiusMeters;
            internal readonly ConfigEntry<int> MinCorrectWireInputs;
            internal readonly ConfigEntry<int> MaxCorrectWireInputs;

            internal RiskEntries(ConfigFile config, string section)
            {
                DeadlineNormalizedTime = config.Bind(
                    section,
                    "DeadlineNormalizedTime",
                    0.5625f,
                    new ConfigDescription(
                        "Normalized day time when Defuse fails (0.5625 matches 5:00 PM).",
                        new AcceptableValueRange<float>(0.1f, 0.95f)));
                ExplosionRadiusMeters = config.Bind(
                    section,
                    "ExplosionRadiusMeters",
                    8f,
                    new ConfigDescription(
                        "Local failure blast radius in meters when FacilityMeltdown is not used.",
                        new AcceptableValueRange<float>(1f, 30f)));
                MinCorrectWireInputs = config.Bind(
                    section,
                    "MinCorrectWireInputs",
                    1,
                    new ConfigDescription(
                        "Minimum correct wire inputs allowed in a generated Defuse procedure.",
                        new AcceptableValueRange<int>(1, DefuseRules.MaxWireSlots)));
                MaxCorrectWireInputs = config.Bind(
                    section,
                    "MaxCorrectWireInputs",
                    DefuseRules.MaxWireSlots,
                    new ConfigDescription(
                        "Maximum correct wire inputs allowed in a generated Defuse procedure.",
                        new AcceptableValueRange<int>(1, DefuseRules.MaxWireSlots)));
            }
        }
    }
}
