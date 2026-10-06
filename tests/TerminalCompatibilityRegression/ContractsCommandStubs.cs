using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

// #1219 H3/H2. Only external game/API surfaces are substituted; MoonContractsTerminalCommand,
// MoonContractCatalogueFormatter, MoonContractLguTerminalTakeover and
// LategameUpgradesShopSuppression run unchanged under real Harmony. No Unity rendering or
// networking: the netcode session is LategameUpgradesCompat below.
namespace UnityEngine
{
    public class Object { public string name; }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }
}

public class TerminalNode : UnityEngine.ScriptableObject
{
    public string displayText;
    public bool clearPreviousText;
    public int maxCharactersToType;
}

public class TerminalKeyword : UnityEngine.ScriptableObject
{
    public string word;
    public bool isVerb;
    public TerminalNode specialKeywordResult;
}

public class TerminalNodesList { public TerminalKeyword[] allKeywords; }

namespace TMPro
{
    public class TMP_InputField { public string text = string.Empty; }
}

public class Terminal
{
    /// <summary>What vanilla returns for a word no keyword matches.</summary>
    public static readonly TerminalNode UnknownWordNode = new TerminalNode { displayText = "[There was no action supplied with the word.]" };

    public TerminalNodesList terminalNodes;
    public TMPro.TMP_InputField screenText = new TMPro.TMP_InputField();
    public int textAdded;

    /// <summary>Vanilla's parse, reduced to the part these rows rely on: the typed suffix
    /// (the last <see cref="textAdded"/> characters) matched as one noun keyword.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private TerminalNode ParsePlayerSentence()
    {
        string typed = screenText.text.Substring(screenText.text.Length - textAdded).Trim();
        foreach (TerminalKeyword keyword in terminalNodes?.allKeywords ?? Array.Empty<TerminalKeyword>())
        {
            if (keyword != null && !keyword.isVerb && string.Equals(keyword.word, typed, StringComparison.OrdinalIgnoreCase))
                return keyword.specialKeywordResult;
        }

        return UnknownWordNode;
    }
}

public class SelectableLevel
{
    public int levelID;
    public string PlanetName;
    // DawnLib injects IDawnObject.DawnInfo into SelectableLevel at runtime.
    public Dawn.DawnMoonInfo DawnInfo;
}

public class StartOfRound
{
    public static StartOfRound Instance;
    public SelectableLevel[] levels;
}

// Mirrors DawnLib 0.9.25's public members the command calls.
namespace Dawn
{
    public static class SelectableLevelExtensions
    {
        public static DawnMoonInfo GetDawnInfo(this SelectableLevel selectableLevel) => selectableLevel.DawnInfo;
    }

    public class DawnMoonInfo
    {
        public TerminalNode RouteNode { get; set; }
        public DawnPurchaseInfo DawnPurchaseInfo { get; set; }
    }

    public class DawnPurchaseInfo
    {
        public ITerminalPurchasePredicate PurchasePredicate { get; set; }
    }

    public interface ITerminalPurchasePredicate
    {
        TerminalPurchaseResult CanPurchase();
    }

    public sealed class ConstantTerminalPredicate : ITerminalPurchasePredicate
    {
        private readonly TerminalPurchaseResult _result;
        public ConstantTerminalPredicate(TerminalPurchaseResult result) => _result = result;
        public TerminalPurchaseResult CanPurchase() => _result;
    }

    public abstract class TerminalPurchaseResult
    {
        public class SuccessPurchaseResult : TerminalPurchaseResult { }
        public class FailedPurchaseResult : TerminalPurchaseResult { }

        public class HiddenPurchaseResult : TerminalPurchaseResult
        {
            public bool IsFailure { get; set; } = true;
        }
    }
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T> { public T Value { get; set; } }
}

// Mirrors LethalLevelLoader 1.7.12's public members the command binds to. LLL declares
// ContentType in the global namespace.
public enum ContentType { Vanilla, Custom, Any, External }

namespace LethalLevelLoader
{
    public class ExtendedContent
    {
        public ContentType ContentType { get; set; } = ContentType.Custom;
    }

    public class ExtendedLevel : ExtendedContent
    {
        public bool IsRouteHidden { get; set; }
        public bool IsRouteLocked { get; set; }
        public bool IsRouteRemoved { get; set; }
    }

    public static class LevelManager
    {
        public static readonly Dictionary<SelectableLevel, ExtendedLevel> Levels = new();

        public static ExtendedLevel GetExtendedLevel(SelectableLevel selectableLevel)
            => Levels.TryGetValue(selectableLevel, out ExtendedLevel extendedLevel) ? extendedLevel : null;
    }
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
    /// <summary>Stands in for the replicated assignment snapshot.</summary>
    internal static class MoonContractState
    {
        internal static readonly Dictionary<SelectableLevel, string> Titles = new();

        internal static void RefreshAssignments(string reason, bool force = false, bool clearLocks = false) { }

        internal static string GetDisplayNameForLevel(SelectableLevel level)
            => Titles.TryGetValue(level, out string title) ? title : "Salvage";
    }
}
