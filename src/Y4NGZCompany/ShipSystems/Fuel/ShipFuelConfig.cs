using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class ShipFuelConfig
    {
        internal const string MoonFuelCostByTierConfigName = "Moon Fuel Cost By Tier";

        internal static float TankSize => Math.Max(1f, ShipSystemsBootstrap.FuelTankSize?.Value ?? 100f);
        internal static float DefaultEntryCost => Math.Max(0f, ShipSystemsBootstrap.DefaultConstellationEntryFuelCost?.Value ?? 14f);
        internal static float SourceChance01 => Math.Max(0f, Math.Min(1f, (ShipSystemsBootstrap.FuelSourceChancePercent?.Value ?? 50f) / 100f));
        internal static int SourceFillCount => Math.Max(1, ShipSystemsBootstrap.FuelSourceFillCount?.Value ?? 3);
        internal static float PumpFillSeconds => Math.Max(1f, ShipSystemsBootstrap.FuelPumpFillSeconds?.Value ?? 240f);
        internal static float PumpStallChance01 => Math.Max(0f, Math.Min(1f, (ShipSystemsBootstrap.FuelPumpStallChancePercent?.Value ?? 18f) / 100f));
        internal static float PumpFuelAmount => Math.Max(0f, ShipSystemsBootstrap.FuelPumpFuelAmount?.Value ?? 30f);
        internal static int PumpPrice => Math.Max(0, ShipSystemsBootstrap.FuelPumpPrice?.Value ?? 80);

        internal static float GetMoonFuelCost(string moonName, string riskTier, bool isCompanyMoon)
        {
            if (isCompanyMoon)
                return GetNamedFloat(ShipSystemsBootstrap.MoonFuelCostByTier?.Value, "Company", 0f);
            if (IsEmergencyMoon(moonName))
                return Math.Max(0f, ShipSystemsBootstrap.EmergencyMoonFuelCost?.Value ?? 0f);

            string tier = NormalizeRiskTier(riskTier);
            return GetNamedFloat(ShipSystemsBootstrap.MoonFuelCostByTier?.Value, tier, GetNamedFloat(ShipSystemsBootstrap.MoonFuelCostByTier?.Value, "Unknown", 12f));
        }

        internal static float GetMoonFuelCostForConstellation(string constellationName, bool isCompanyMoon)
        {
            if (isCompanyMoon)
                return 0f;

            return (float)Math.Ceiling(GetConstellationEntryFuelCost(constellationName) * 0.25f);
        }

        internal static float GetConstellationEntryFuelCost(string constellationName)
        {
            string key = NormalizeKey(constellationName);
            Dictionary<string, float> overrides = ParseFloatMap(ShipSystemsBootstrap.ConstellationEntryFuelCostByName?.Value);
            return overrides.TryGetValue(key, out float value) ? Math.Max(0f, value) : DefaultEntryCost;
        }

        internal static bool IsEmergencyMoon(string moonName)
        {
            string normalizedMoon = NormalizeKey(moonName);
            if (string.IsNullOrWhiteSpace(normalizedMoon))
                return false;

            string raw = ShipSystemsBootstrap.EmergencyMoonNameContains?.Value ?? string.Empty;
            foreach (string part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string key = NormalizeKey(part);
                if (key.Length > 0 && normalizedMoon.Contains(key))
                    return true;
            }

            return false;
        }

        internal static bool IsCompanyMoonName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            return name.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static Dictionary<string, float> ParseFloatMap(string raw)
        {
            var result = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw))
                return result;

            foreach (string segment in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = segment.IndexOf('=');
                if (equals <= 0)
                    continue;
                string key = NormalizeKey(segment.Substring(0, equals));
                string valueText = segment.Substring(equals + 1).Trim();
                if (key.Length > 0 && float.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                    result[key] = value;
            }

            return result;
        }

        internal static string NormalizeKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }

        private static float GetNamedFloat(string raw, string key, float fallback)
        {
            Dictionary<string, float> map = ParseFloatMap(raw);
            return map.TryGetValue(NormalizeKey(key), out float value) ? Math.Max(0f, value) : fallback;
        }

        private static string NormalizeRiskTier(string riskTier)
        {
            string normalized = NormalizeKey(riskTier);
            if (string.IsNullOrEmpty(normalized))
                return "Unknown";
            if (normalized.Contains("company") || normalized.Contains("safe"))
                return "Company";
            if (normalized.Contains("s"))
                return "S";
            if (normalized.Contains("a"))
                return "A";
            if (normalized.Contains("b"))
                return "B";
            if (normalized.Contains("c"))
                return "C";
            if (normalized.Contains("d"))
                return "D";
            return "Unknown";
        }
    }
}
