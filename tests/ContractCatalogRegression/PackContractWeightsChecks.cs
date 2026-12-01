using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Moons;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The shipped pack's contract weight strings run through Contracted's own parser and name
    /// matching: no entry is skipped, and every chart moon resolves to exactly its chart tier.
    /// </summary>
    internal static class PackContractWeightsChecks
    {
        private const string ConfigValuesPath = "release/modpack/config-values.tsv";
        private const string ChartPath = "release/modpack/moons/chart.tsv";

        internal static void Run(Action<bool, string> assert)
        {
            string root = RepoRoot.Find();
            List<string[]> rows = ReadTsv(Path.Combine(root, ConfigValuesPath));

            string constellationWeights = FindValue(rows, "com.y4ngz.company.cfg", "Contracts", "Constellation Contract Weights");
            assert(constellationWeights != null,
                ConfigValuesPath + " has no com.y4ngz.company.cfg / Contracts / Constellation Contract Weights row.");
            string moonWeights = FindValue(rows, "com.y4ngz.company.cfg", "Contracts", "Moon Contract Weights");

            if (constellationWeights == null)
                return;

            CheckNoSkippedEntry(assert, "Constellation Contract Weights", constellationWeights);
            if (moonWeights != null)
                CheckNoSkippedEntry(assert, "Moon Contract Weights", moonWeights);

            string listingValue = FindValue(rows, "com.github.darmuh.LethalConstellations.cfg", "Setup", "ManualSetupListing");
            assert(listingValue != null,
                ConfigValuesPath + " has no com.github.darmuh.LethalConstellations.cfg / Setup / ManualSetupListing row.");
            if (listingValue == null)
                return;

            List<ConstellationListing> listings = ConstellationListing.ParseManualSetupListing(
                new[] { "ManualSetupListing = " + listingValue }, ContractConfigRules.NormalizeLookupKey);
            Dictionary<string, Dictionary<MoonContractType, int>> constellationScopes =
                ContractConfigRules.ParseScopedContractWeights(constellationWeights);
            Dictionary<string, Dictionary<MoonContractType, int>> moonScopes =
                ContractConfigRules.ParseScopedContractWeights(moonWeights);

            List<string[]> chart = ReadTsv(Path.Combine(root, ChartPath));
            string[] header = chart[0];
            int tierColumn = Array.IndexOf(header, "tier");
            int planetColumn = Array.IndexOf(header, "planet_name");
            assert(tierColumn >= 0 && planetColumn >= 0, ChartPath + " has no tier or planet_name column.");
            if (tierColumn < 0 || planetColumn < 0)
                return;

            var matchedScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedMoonScopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] row in chart.Skip(1))
            {
                string tier = row[tierColumn];
                string planet = row[planetColumn];
                string tierKey = ContractConfigRules.NormalizeLookupKey(tier);

                // Mirrors GetConstellationKeysForLevel: a constellation owns a level when one of its moons matches the planet name.
                List<string> keys = listings
                    .Where(listing => listing.Moons.Any(moon => ContractConfigRules.NameMatches(planet, moon)))
                    .Select(listing => listing.Key)
                    .ToList();
                assert(keys.Count == 1 && keys[0] == tierKey,
                    "Moon '" + planet + "' (chart tier " + tier + ") matches constellation listings ["
                    + string.Join(", ", keys) + "], expected exactly " + tier + ".");

                // Mirrors ApplyConstellationWeightOverrides: every weight scope that matches a constellation key applies.
                var scopes = new List<string>();
                foreach (string key in keys)
                {
                    foreach (string scope in constellationScopes.Keys)
                    {
                        if (ContractConfigRules.NameMatches(key, scope))
                        {
                            scopes.Add(scope);
                            matchedScopes.Add(scope);
                        }
                    }
                }

                assert(scopes.Count == 1 && scopes[0] == tierKey,
                    "Moon '" + planet + "' (chart tier " + tier + ") matches constellation weight scopes ["
                    + string.Join(", ", scopes) + "], expected exactly " + tier + ".");

                foreach (string scope in moonScopes.Keys)
                {
                    if (ContractConfigRules.NameMatches(planet, scope))
                        matchedMoonScopes.Add(scope);
                }
            }

            foreach (string scope in constellationScopes.Keys)
            {
                assert(matchedScopes.Contains(scope),
                    "Constellation weight scope '" + scope + "' matches no chart moon.");
            }

            foreach (string scope in moonScopes.Keys)
            {
                assert(matchedMoonScopes.Contains(scope),
                    "Moon weight scope '" + scope + "' matches no chart moon.");
            }
        }

        private static void CheckNoSkippedEntry(Action<bool, string> assert, string setting, string value)
        {
            string[] segments = value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => segment.Trim())
                .Where(segment => segment.Length > 0)
                .ToArray();
            Dictionary<string, Dictionary<MoonContractType, int>> scopes = ContractConfigRules.ParseScopedContractWeights(value);
            assert(scopes.Count == segments.Length,
                setting + " has " + segments.Length + " scope segments but the parser kept " + scopes.Count + ".");

            foreach (string segment in segments)
            {
                int colon = segment.IndexOf(':');
                string scope = colon > 0 ? segment.Substring(0, colon).Trim() : segment;
                assert(colon > 0, setting + " scope segment '" + segment + "' has no ':'.");
                if (colon <= 0)
                    continue;

                string[] entries = segment.Substring(colon + 1)
                    .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(entry => entry.Trim())
                    .Where(entry => entry.Length > 0)
                    .ToArray();
                Dictionary<MoonContractType, int> parsed = ContractConfigRules.ParseContractWeights(segment.Substring(colon + 1));
                assert(parsed.Count == entries.Length,
                    setting + " scope '" + scope + "' has " + entries.Length + " entries but the parser kept " + parsed.Count
                    + " (a skipped or duplicate entry).");

                foreach (string entry in entries)
                {
                    int equals = entry.IndexOf('=');
                    string key = equals > 0 ? entry.Substring(0, equals).Trim() : entry;
                    assert(ContractConfigRules.TryParseContract(key, out _),
                        setting + " scope '" + scope + "' entry '" + entry + "' does not name a contract.");
                }
            }
        }

        private static string FindValue(List<string[]> rows, string file, string section, string key)
        {
            string[] row = rows.FirstOrDefault(r => r.Length >= 4 && r[0] == file && r[1] == section && r[2] == key);
            return row?[3];
        }

        private static List<string[]> ReadTsv(string path)
        {
            return File.ReadAllLines(path)
                .Where(line => line.Length > 0)
                .Select(line => line.TrimEnd('\r').Split('\t'))
                .ToList();
        }
    }
}
