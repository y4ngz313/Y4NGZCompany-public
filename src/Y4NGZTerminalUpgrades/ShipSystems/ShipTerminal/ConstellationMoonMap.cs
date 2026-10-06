using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class ConstellationMoonMap
    {
        private static Dictionary<string, List<string>> _cached;
        private static Dictionary<string, string> _cachedDisplayNames;
        private static DateTime _cachedWriteTimeUtc;

        internal static Dictionary<string, List<string>> Load()
        {
            string path = Path.Combine(Paths.ConfigPath, "com.github.darmuh.LethalConstellations.cfg");
            DateTime writeTime = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (_cached != null && writeTime == _cachedWriteTimeUtc)
                return _cached;

            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(path))
                {
                    foreach (string rawLine in File.ReadAllLines(path))
                    {
                        string line = rawLine.Trim();
                        if (!line.StartsWith("ManualSetupListing", StringComparison.OrdinalIgnoreCase))
                            continue;

                        int equals = line.IndexOf('=');
                        if (equals < 0)
                            continue;

                        string value = line.Substring(equals + 1).Trim();
                        foreach (string segment in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int colon = segment.IndexOf(':');
                            if (colon < 0)
                                continue;

                            string constellation = segment.Substring(0, colon).Trim();
                            var moons = segment.Substring(colon + 1)
                                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(moon => moon.Trim())
                                .Where(moon => !string.IsNullOrWhiteSpace(moon))
                                .ToList();

                            if (!string.IsNullOrWhiteSpace(constellation) && moons.Count > 0)
                            {
                                string key = TerminalText.NormalizeKey(constellation);
                                result[key] = moons;
                                displayNames[key] = constellation;
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Moons] Failed to read constellation moon map: {e.Message}");
            }

            _cached = result;
            _cachedDisplayNames = displayNames;
            _cachedWriteTimeUtc = writeTime;
            return result;
        }

        internal static string GetDisplayName(string normalizedKey)
        {
            if (string.IsNullOrWhiteSpace(normalizedKey))
                return null;

            Load();
            return _cachedDisplayNames != null && _cachedDisplayNames.TryGetValue(normalizedKey, out string name)
                ? name
                : null;
        }
    }
}
