using System.Globalization;
using System.Text.RegularExpressions;

// Only game, config and Ship Systems runtime boundaries are substituted. The Moons Plus fuel
// adapter and formatter, Contracted's Moons Plus row adapter, the vanilla cost text and the
// Harmony detours run unchanged. This is not a Unity rendering or multiplayer simulation.
public class SelectableLevel
{
    public int levelID;
    public string PlanetName;
}

public class TerminalNode : UnityEngine.ScriptableObject
{
    public UnityEngine.Object displayVideo;
}

public class Terminal
{
    public static Terminal Current;
    public InputField screenText = new();
    public Image terminalImage = new();
}

public class InputField { public TestText textComponent = new(); }
public class Image { public UnityEngine.RectTransform rectTransform = new(); }
public class TestText
{
    public UnityEngine.Vector3 margin;
    public float fontSize = 10f;
    public UnityEngine.RectTransform rectTransform = new();
    public UnityEngine.Vector3 GetPreferredValues(string text, float width, float height)
        => new() { x = Measure(text) + Math.Max(0, margin.x) + Math.Max(0, margin.z) };

    /// <summary>A monospace stand-in for TMP: one unit per glyph, a sprite is one glyph,
    /// colour/link tags are zero width.</summary>
    public static float Measure(string text)
    {
        float line = 0, max = 0;
        foreach (Match token in Regex.Matches(text ?? "", @"<(?:color=[^>]*|/color|link=[^>]*|/link)>|<sprite[^>]*>|[\s\S]"))
        {
            string value = token.Value;
            if (value == "\n") { max = Math.Max(max, line); line = 0; }
            else if (value.Length == 1 || value.StartsWith("<sprite", StringComparison.Ordinal)) line += 1;
        }
        return Math.Max(max, line);
    }
}

namespace UnityEngine
{
    public class Object
    {
        public static T FindObjectOfType<T>() where T : class => Terminal.Current as T;
    }
    public class ScriptableObject : Object { }
    public struct Rect { public float width, xMin; }
    public class RectTransform
    {
        public Rect rect = new() { width = 100, xMin = -50 };
        public float LeftEdge;
        public void GetWorldCorners(Vector3[] corners)
        {
            for (int i = 0; i < corners.Length; i++) corners[i] = new Vector3 { x = LeftEdge };
        }
        public Vector3 InverseTransformPoint(Vector3 point) => point;
    }
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T> { public T Value { get; set; } }
}

namespace Y4NGZCompany.Bootstrap
{
    internal static class ShipSystemsBootstrap
    {
        internal static TestLog Log = new();
        internal static BepInEx.Configuration.ConfigEntry<bool> Enabled = new() { Value = true };
    }
    internal static class ContractsBootstrap
    {
        internal static TestLog Log = new();
    }
    internal class TestLog
    {
        public readonly List<string> Warnings = new();
        public readonly List<string> Infos = new();
        public void LogInfo(string text) => Infos.Add(text);
        public void LogWarning(string text) => Warnings.Add(text);
    }
}

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>The two fuel gates the vanilla catalogue tags also honor.</summary>
    internal static class Patches
    {
        internal static bool ShowFuelOnMoonScreens = true;
    }
    internal static class ShipSystemsController
    {
        // Effective host master/fuel policy; the policy implementation has its own linked-source fixture.
        internal static bool FuelEnabled = true;
        internal static bool IsFuelSystemEnabled() => FuelEnabled;
    }
}

namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class FuelPalette
    {
        internal const string GoldHex = "EFB939";
    }

    /// <summary>The real installer builds a TMP sprite asset; the icon markup it enables is the same.</summary>
    internal static class FuelTerminalSprite
    {
        internal static int Installs;
        internal static string Icon => Installs > 0 ? "<sprite name=\"ship_fuel\" tint=1>" : "FUEL";
        internal static void Install(TestText text) { if (text != null) Installs++; }
    }
}

namespace Y4NGZCompany.ShipSystems.Fuel.Economy
{
    /// <summary>The catalogue keys each moon by its level's planet name, as the real one does.</summary>
    internal sealed class MoonFuelCatalogueEntry
    {
        internal MoonFuelCatalogueEntry(string planetName, MoonFuelPrice price)
        {
            LookupKey = MoonFuelConfigKeys.NormalizeLookup(planetName);
            Price = price;
            IsCompanyMoon = price.Source == MoonFuelPriceSource.CompanyMoon;
        }
        internal string LookupKey { get; }
        internal MoonFuelPrice Price { get; set; }
        internal bool IsCompanyMoon { get; }
    }

    internal static class MoonFuelCatalogue
    {
        internal static readonly List<MoonFuelCatalogueEntry> Moons = new();
        /// <summary>Moons the next additive build will detect (registered after Terminal.Start).</summary>
        internal static readonly List<MoonFuelCatalogueEntry> Late = new();
        internal static int Builds;
        internal static IReadOnlyList<MoonFuelCatalogueEntry> DetectedMoons => Moons;
        internal static void EnsureBuilt(string reason) { Builds++; Moons.AddRange(Late); Late.Clear(); }
        internal static MoonFuelPrice ResolveCatalogueCost(MoonFuelCatalogueEntry entry) => entry.Price;
    }
}

namespace Y4NGZCompany.Contracts._Shared
{
    internal static class MoonContractState
    {
        internal static readonly Dictionary<SelectableLevel, (string Title, string Compact)> Assignments = new();
        internal static void RefreshAssignments(string reason) { }
        // #1760 W14-B: an unlisted level stands for a no-contract moon, which production shows as "-".
        internal static string GetDisplayNameForLevel(SelectableLevel level)
            => Assignments.TryGetValue(level, out var value) ? value.Title : "-";
        internal static string GetShortNameForLevel(SelectableLevel level)
            => Assignments.TryGetValue(level, out var value) ? value.Compact : "-";
        internal static bool PresentsNoContract(SelectableLevel level) => GetDisplayNameForLevel(level) == "-";
    }
}
