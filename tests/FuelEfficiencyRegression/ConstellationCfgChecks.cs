using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using Y4NGZCore.Moons;
using static Checks;

// The LethalConstellations cfg as each Ship Systems reader parses it. The fuel map keeps one entry
// per segment, a repeated name included, keyed by ShipFuelConfig.NormalizeKey; the Moons page keeps
// one listing per MoonCatalogueGrouping.NormalizeKey key, a later one in the earlier one's place.
internal static class ConstellationCfgChecks
{
    private static readonly string[] Fixture =
    {
        "[Constellations]",
        "",
        "## Setting type: String",
        "  ManualSetupListing =   Alpha :  Experimentation ,  ASSURANCE ;; BETA:Titan;  alpha: Rend ,, ; Sol / Prime : Embrion; NoColon; Empty: , ;",
        "\tmanualSETUPlisting\t=\tbeta : Offense;Al-pha:\tMarch\t",
        "# ManualSetupListing = Commented: Dine",
        "ManualSetupListing without equals",
    };

    internal static void DuplicatesAndKeysPerCaller()
    {
        string path = Path.Combine(Path.GetTempPath(), "y4ngz-constellations-" + Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            File.WriteAllLines(path, Fixture);
            string[] lines = File.ReadAllLines(path);

            Expect(FuelMapEntries(lines), "fuel map", new[]
            {
                ("alpha", "Alpha", new[] { "Experimentation", "ASSURANCE" }),
                ("beta", "BETA", new[] { "Titan" }),
                ("alpha", "alpha", new[] { "Rend" }),
                ("solprime", "Sol / Prime", new[] { "Embrion" }),
                ("beta", "beta", new[] { "Offense" }),
                ("alpha", "Al-pha", new[] { "March" }),
            });
            Expect(MoonsPageListings(lines), "Moons page", new[]
            {
                ("alpha", "Al-pha", new[] { "March" }),
                ("beta", "beta", new[] { "Offense" }),
                ("sol/prime", "Sol / Prime", new[] { "Embrion" }),
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The parse ShipFuelConstellationMap caches.
    private static List<ConstellationListing> FuelMapEntries(string[] lines)
    {
        return ConstellationListing.ParseManualSetupSegments(lines, ShipFuelConfig.NormalizeKey);
    }

    // The parse ConstellationMoonMap caches.
    private static List<ConstellationListing> MoonsPageListings(string[] lines)
    {
        return ConstellationListing.ParseManualSetupListing(lines, MoonCatalogueGrouping.NormalizeKey);
    }

    private static void Expect(List<ConstellationListing> actual, string reader, (string Key, string DisplayName, string[] Moons)[] expected)
    {
        Check(actual.Count == expected.Length, $"{reader}: {expected.Length} listings expected, got {actual.Count}");
        for (int i = 0; i < expected.Length; i++)
        {
            ConstellationListing listing = actual[i];
            string at = $"{reader} listing {i}";
            Check(listing.Key == expected[i].Key, $"{at}: key '{expected[i].Key}' expected, got '{listing.Key}'");
            Check(listing.DisplayName == expected[i].DisplayName, $"{at}: name '{expected[i].DisplayName}' expected, got '{listing.DisplayName}'");
            string moons = string.Join("|", listing.Moons);
            string expectedMoons = string.Join("|", expected[i].Moons);
            Check(moons == expectedMoons, $"{at}: moons '{expectedMoons}' expected, got '{moons}'");
        }
    }
}
