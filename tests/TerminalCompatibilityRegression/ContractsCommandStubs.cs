using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Y4NGZCore.Modules.Quota;

// #1219 H3/H2. Only external game/API surfaces are substituted; MoonContractsTerminalCommand,
// MoonContractCatalogueFormatter, MoonContractLguTerminalTakeover and
// LategameUpgradesShopSuppression run unchanged under real Harmony. No Unity rendering or
// networking: the netcode session is LategameUpgradesCompat below.
namespace UnityEngine
{
    public class Object
    {
        private string _name;

        // Set by Destroy (Resources.UnloadUnusedAssets does the same to an asset
        // only managed code holds): the native object is gone, the managed wrapper and its fields stay.
        internal bool Destroyed;

        /// <summary>Unity's native GetName/SetName: a NullReferenceException on a destroyed object.</summary>
        public string name
        {
            get => Destroyed ? throw new NullReferenceException() : _name;
            set
            {
                if (Destroyed)
                    throw new NullReferenceException();
                _name = value;
            }
        }

        /// <summary>Stub scene search: the fixtures place nothing, so nothing is found.</summary>
        public static T FindObjectOfType<T>() where T : Object => null;

        public static void Destroy(Object obj)
        {
            if (!ReferenceEquals(obj, null))
                obj.Destroyed = true;
        }

        // Unity's null semantics: a destroyed object compares equal to null; a live one by reference.
        public static bool operator ==(Object x, Object y) => CompareBaseObjects(x, y);
        public static bool operator !=(Object x, Object y) => !CompareBaseObjects(x, y);
        public static implicit operator bool(Object exists) => !CompareBaseObjects(exists, null);

        public override bool Equals(object other) => (other is null || other is Object) && CompareBaseObjects(this, other as Object);
        public override int GetHashCode() => base.GetHashCode();

        private static bool CompareBaseObjects(Object x, Object y)
        {
            bool xNull = ReferenceEquals(x, null) || x.Destroyed;
            bool yNull = ReferenceEquals(y, null) || y.Destroyed;
            if (xNull || yNull)
                return xNull && yNull;
            return ReferenceEquals(x, y);
        }
    }

    public class Transform : Object
    {
        public Transform parent;
        internal Object Component;
        public T GetComponent<T>() where T : Object => Component as T;
    }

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
    public int shipUnlockableID = -1;
    public int buyItemIndex = -1;
    public int buyVehicleIndex = -1;
    public int buyRerouteToMoon = -1;
    public int itemCost;
    public bool isConfirmationNode;
    public bool buyUnlockable;
    public bool overrideOptions;
    public CompatibleNoun[] terminalOptions;
}

public class TerminalKeyword : UnityEngine.ScriptableObject
{
    public string word;
    public bool isVerb;
    public TerminalKeyword defaultVerb;
    public bool accessTerminalObjects;
    public TerminalNode specialKeywordResult;
    public CompatibleNoun[] compatibleNouns;
}

public class CompatibleNoun
{
    public TerminalKeyword noun;
    public TerminalNode result;

    public CompatibleNoun()
    {
    }

    public CompatibleNoun(TerminalKeyword newNoun, TerminalNode newResult)
    {
        noun = newNoun;
        result = newResult;
    }
}

public class TerminalNodesList { public TerminalKeyword[] allKeywords; }

namespace UnityEngine.UI
{
    public class Graphic : UnityEngine.Object
    {
        public bool enabled = true;
        public readonly UnityEngine.Transform transform;

        public Graphic()
        {
            transform = new UnityEngine.Transform { Component = this };
        }
    }
}

namespace TMPro
{
    public class TMP_InputField { public string text = string.Empty; }
    public class TMP_Text : UnityEngine.UI.Graphic { }
}

public class Terminal
{
    /// <summary>What vanilla returns for a word no keyword matches.</summary>
    public static readonly TerminalNode UnknownWordNode = new TerminalNode { displayText = "[There was no action supplied with the word.]" };

    public TerminalNodesList terminalNodes;
    public TMPro.TMP_InputField screenText = new TMPro.TMP_InputField();
    public TMPro.TMP_Text topRightText;
    public int textAdded;
    public string currentText;
    // Private in vanilla; the game reference is publicized.
    public bool modifyingText;
    public TerminalNode currentNode;
    public int groupCredits;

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
    public bool spawnEnemiesAndScrap = true;
    public IntWithRarity[] dungeonFlowTypes;
    // DawnLib injects IDawnObject.DawnInfo into SelectableLevel at runtime.
    public Dawn.DawnMoonInfo DawnInfo;
}

public class StartOfRound
{
    public static StartOfRound Instance;
    public SelectableLevel[] levels;
    public UnlockablesList unlockablesList;
    public bool shipHasLanded;
    public SelectableLevel currentLevel;
    public GameStats gameStats;
}

public class GameStats
{
    public int daysSpent;
}

public class IntWithRarity
{
    public int id;
    public int rarity;
}

/// <summary>The scrap drop-off desk SpecialMoonRule looks for; the stub scene search finds none.</summary>
public class DepositItemsDesk : UnityEngine.Object { }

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

    public abstract class AcceptableValueBase { }

    public class AcceptableValueRange<T> : AcceptableValueBase
    {
        public AcceptableValueRange(T minValue, T maxValue) { }
    }

    public class ConfigDescription
    {
        public ConfigDescription(string description, AcceptableValueBase acceptableValues = null) { }
    }

    /// <summary>Just enough of ConfigFile.Bind for ContractSelectionProfile: each entry holds its default.</summary>
    public class ConfigFile
    {
        public ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, string description)
            => new ConfigEntry<T> { Value = defaultValue };

        public ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, ConfigDescription description)
            => new ConfigEntry<T> { Value = defaultValue };
    }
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
        public virtual bool IsRouteHidden { get; set; }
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

    // #1760 D2: MoonRouteVisibility logs its fail-open reasons here.
    internal static class TerminalBootstrap
    {
        internal static TestLog Log = new();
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
        internal static ContractEffectTable GetCachedContractEffectTable(
            BepInEx.Configuration.ConfigEntry<string> entry, ContractEffectDirection direction,
            bool quotaOverhaulFallback = false, bool withoutRewardXp = false)
        {
            if (entry == null)
                return null;
            ContractEffectTable table = quotaOverhaulFallback
                ? ContractEffectConfig.ParseQuotaOverhaulFallback(entry.Value ?? string.Empty, direction, new List<string>())
                : ContractEffectConfig.Parse(entry.Value ?? string.Empty, direction, new List<string>());
            return withoutRewardXp ? ContractEffectConfig.WithoutRewardXp(table, new List<string>()) : table;
        }

        internal static readonly Dictionary<SelectableLevel, string> Titles = new();
        /// <summary>#1760 W14-B: moons whose no-contract verdict (the host's, on a client) holds.</summary>
        internal static readonly HashSet<SelectableLevel> NoContractLevels = new();

        internal static void RefreshAssignments(string reason, bool force = false, bool clearLocks = false) { }

        // A titled level stands for a real host assignment; an untitled one for None.
        private static MoonContractType ContractOf(SelectableLevel level)
            => Titles.ContainsKey(level) ? MoonContractType.Survey : MoonContractType.None;

        internal static bool PresentsNoContract(SelectableLevel level)
            => MoonContractNoContractRule.Applies(ContractOf(level), NoContractLevels.Contains(level));

        internal static string GetDisplayNameForLevel(SelectableLevel level)
            => Titles.TryGetValue(level, out string title)
                ? title
                : MoonContractNoContractRule.Present(MoonContractType.None, NoContractLevels.Contains(level)).DisplayName;
    }
}
