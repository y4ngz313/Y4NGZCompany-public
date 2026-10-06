using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Globalization;

// Only external game/config APIs are substituted. The adapter, formatter, the #1219 H2
// 'contracts' takeover, the LGU shop suppression predicate and Harmony detours run
// unchanged. This is not a Unity rendering or multiplayer simulation.
public class SelectableLevel
{
    public int levelID;
    public string PlanetName;
    public UnityEngine.Object videoReel;
}

public class TerminalNode : UnityEngine.ScriptableObject
{
    public UnityEngine.Object displayVideo;
    public string displayText;
    public bool clearPreviousText;
}

public class Terminal
{
    /// <summary>What vanilla returns for a word no keyword matches; this fixture has no keywords.</summary>
    public static readonly TerminalNode UnknownWordNode = new();

    public static Terminal Current;
    public InputField screenText = new();
    public Image terminalImage = new();
    public int textAdded;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private TerminalNode ParsePlayerSentence() => UnknownWordNode;
}

public class InputField { public TestText textComponent = new(); public string text = string.Empty; }
public class Image { public UnityEngine.RectTransform rectTransform = new(); }
public class TestText
{
    public UnityEngine.Vector3 margin;
    public UnityEngine.RectTransform rectTransform = new();
    public UnityEngine.Vector3 GetPreferredValues(string text, float width, float height)
        => new() { x = Measure(text) + Math.Max(0, margin.x) + Math.Max(0, margin.z) };

    public static float Measure(string text)
    {
        float size = 1, line = 0, max = 0;
        foreach (Match token in Regex.Matches(text ?? "", @"<(?:color=[^>]*|/color|size=[^>]*|/size|link=[^>]*|/link)>|[\s\S]"))
        {
            string value = token.Value;
            if (value.StartsWith("<size=")) size = float.Parse(value.Substring(6).TrimEnd('%', '>'), CultureInfo.InvariantCulture) / 100;
            else if (value == "</size>") size = 1;
            else if (value == "\n") { max = Math.Max(max, line); line = 0; }
            else if (value.Length == 1) line += size;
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
    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }
    public struct Vector3 { public float x, y, z; }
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
    public static class Mathf
    {
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
    }
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T> { public T Value { get; set; } }
}

namespace Y4NGZCompany.Bootstrap
{
    internal static class ContractsBootstrap
    {
        internal static TestLog Log = new();
        internal static BepInEx.Configuration.ConfigEntry<bool> SuppressLguContractShop = new() { Value = true };
    }
    internal class TestLog
    {
        public readonly List<string> Warnings = new();
        public readonly List<string> Infos = new();
        public void LogInfo(string text) => Infos.Add(text);
        public void LogWarning(string text) => Warnings.Add(text);
        public void LogDebug(string text) { }
    }
}

namespace Y4NGZCompany.Core.Compatibility
{
    /// <summary>Stands in for the netcode session the real bridge reads from
    /// NetworkManager.Singleton. The LGU entry points are absent, so nothing is patched.</summary>
    internal static class LategameUpgradesCompat
    {
        internal static bool IsLoaded => false;
        internal static bool IsInSession { get; set; }
        internal static bool IsServerPeer { get; set; }
        internal static MethodInfo TryGetContractMethod => null;
        internal static MethodInfo PurchaseRandomMoonContractMethod => null;
        internal static MethodInfo PurchaseSpecifiedMoonContractMethod => null;
    }
}

namespace Y4NGZCompany.Contracts._Shared
{
    internal static class MoonContractState
    {
        internal static readonly Dictionary<SelectableLevel, (string Title, string Compact)> Assignments = new();
        internal static void RefreshAssignments(string reason) { }
        internal static string GetDisplayNameForLevel(SelectableLevel level) => Assignments[level].Title;
        internal static string GetShortNameForLevel(SelectableLevel level) => Assignments[level].Compact;
    }

    /// <summary>Stands in for the contractlist command, whose own rows (keyword, HELP, page
    /// text) are in TerminalCompatibilityRegression: one page per terminal.</summary>
    internal static class MoonContractsTerminalCommand
    {
        internal const string Word = "contractlist";
        private static readonly ConditionalWeakTable<Terminal, TerminalNode> Pages = new();

        internal static bool TryGetPage(Terminal terminal, out TerminalNode page)
        {
            page = terminal == null ? null : Pages.GetValue(terminal, _ => new TerminalNode());
            return page != null;
        }
    }
}
