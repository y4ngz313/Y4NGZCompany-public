using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// Focused -Check ContractTable, not part of All. The host's contract assignment table on fixed inputs: for every config
// and seed tuple below the group sets the inputs, calls Contracted's real MoonContractState.RefreshAssignments(reason,
// force: true, clearLocks: true) and writes one table line from Assignments, LockedAssignments and IsNoContractLevel of
// every moon. NetworkManager.Singleton is null, so the roll takes the host path and sends nothing. The table goes to
// contract-table.txt beside results.txt. With the environment variable Y4NGZ_CONTRACT_TABLE_DUMP=1 the group only writes
// it; otherwise SameTable compares it with ContractTableExpected.Table, RewrittenConstellationFileIsRead checks the
// two rolls around each constellation file rewrite and four Blackout rows each check one moon's blackout-only pick.
// The fixture is a StartOfRound holding the moons below, a TimeOfDay,
// a RoundManager with three DunGen interiors, a GameNetworkManager, a ContractSelectionConfig on a fresh ConfigFile per
// config with every profile value set, Core's Special Moons list "-Zeroed" and the tags PoweredLight and
// IndirectLightSource. Every Contracted and Core member is reached by name. When the group ends the four singletons,
// NetworkManager.Singleton, the tags it added, the constellation file and every static field of the classes the roll
// writes are back. A row that asks about one moon builds on Configure, SetInputs, Roll and PickOn inside the fixture;
// InFixture lends the same fixture to SecondLobby's contract table rows (LobbyTableChecks).
public static class ContractTableChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const string DumpVariable = "Y4NGZ_CONTRACT_TABLE_DUMP";
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] FixtureTags = { "PoweredLight", "IndirectLightSource" };
    private static readonly MethodInfo SetNetworkSingleton = AccessTools.PropertySetter(typeof(NetworkManager), "Singleton");

    // The moons, in StartOfRound.levels order. The interiors are RoundManager.dungeonFlowTypes: 0 is Blackout-capable
    // through a Light under a PoweredLight child, 1 is not (lights, but its PoweredLight child's only light is an
    // IndirectLightSource), 2 is capable through an Animator under a PoweredLight child.
    internal const int Lumen = 0, Offset = 1, Murk = 2, Mixed = 3, Dormant = 4, Zeroed = 5, Bare = 6, Hollow = 7,
        Gordion = 8, Quiet = 9, TwinAlpha = 10, TwinBeta = 11, Vega = 12;
    private static readonly MoonSpec[] Moons =
    {
        new MoonSpec("Lumen", 0, true, 0, 100),
        // No level sits at index 40, so the roll also puts this moon's pick under key 40.
        new MoonSpec("Offset", 40, true, 2, 100),
        new MoonSpec("Murk", 2, true, 1, 100),
        new MoonSpec("Mixed", 3, true, 0, 50, 1, 50),
        new MoonSpec("Dormant", 4, true, 0, 0, 1, 100),
        // Every rarity is 0, so Core's special-moon rule calls it a moon without an interior; the Special Moons entry
        // "-Zeroed" keeps it in the roll.
        new MoonSpec("Zeroed", 5, true, 0, 0, 1, 0),
        new MoonSpec("Bare", 6, true, null),
        new MoonSpec("Hollow", 7, true),
        new MoonSpec("71 Gordion", 8, true, 0, 100),
        new MoonSpec("Quiet", 9, false, 0, 100),
        new MoonSpec("Twin Alpha", 10, true, 1, 60, 2, 40),
        new MoonSpec("Twin Beta", 11, true, 1, 60, 2, 40),
        // The one moon the constellation configs list.
        new MoonSpec("Vega", 12, true, 0, 70, 1, 30),
    };

    // timesFulfilledQuota / daysUntilDeadline / profitQuota.
    internal static readonly int[][] QuotaStates = { new[] { 0, 3, 130 }, new[] { 1, 2, 236 }, new[] { 3, 0, 600 } };
    // (float)new System.Random(seed).NextDouble() is 0.115, 0.400, 0.574 and 0.854 for these, so on a 50/50 moon a
    // pick from that draw lands on the first interior for the first two seeds and on the second for the last two.
    internal static readonly int[] MapSeeds = { 2024, 77777, 20261114, 4242 };
    internal static readonly string[] SaveNames = { "LCSaveFile1", "LCSaveFile2" };

    private static readonly string[] ContractNames =
    {
        "None", "Whistleblower", "BlackoutAudit", "ShadowRaid", "ContainmentBreach", "Survey", "Payload", "PestControl",
        "WasteDisposal", "LguDataRetrieval", "LguExtermination", "LguExtraction", "LguExorcism", "LguDefusal",
    };
    private static readonly DateTime FirstFileTime = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RewrittenFileTime = new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly List<string> Failed = new List<string>();
    private static readonly SortedDictionary<string, int> LogCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
    private static readonly List<string> Problems = new List<string>();
    private static int rolls;

    private static Type state, bootstrap, selectionType, contractType;
    private static MethodInfo refreshAssignments, lockContract, isNoContract, getProfile, configureSpecialMoons;
    private static FieldInfo assignmentsField, lockedField, mapField, mapTimeField, validatedField;
    private static FieldInfo logField, selectionField, moonWeightsField, constellationWeightsField, selectableField;
    internal static FixtureRound round;
    private static FixtureTimeOfDay time;
    private static FixtureRoundManager manager;
    private static FixtureGameNetwork network;

    private static string ConstellationPath => Path.Combine(Paths.ConfigPath, "com.github.darmuh.LethalConstellations.cfg");

    private sealed class MoonSpec
    {
        internal readonly string Name;
        internal readonly int LevelId;
        internal readonly bool Spawns;
        // id, rarity pairs; null leaves dungeonFlowTypes null.
        internal readonly int[] Flows;

        internal MoonSpec(string name, int levelId, bool spawns, params int[] flows)
        {
            Name = name;
            LevelId = levelId;
            Spawns = spawns;
            Flows = flows;
        }
    }

    // Every value the roll reads from one contract's selection profile.
    internal sealed class ContractSettings
    {
        internal bool Enabled = true;
        internal int Weight;
        internal int UnlockAfterQuotas;
        internal string MoonAllow = "", MoonDeny = "", ConstellationAllow = "", ConstellationDeny = "", InteriorAllow = "", InteriorDeny = "";
    }

    internal sealed class TableConfig
    {
        internal readonly string Name;
        internal readonly Dictionary<string, ContractSettings> Contracts = new Dictionary<string, ContractSettings>();
        internal string MoonWeights = "";
        internal string ConstellationWeights = "";
        // The LethalConstellations ManualSetupListing value; null writes no file.
        internal string Constellations;

        // The default weights written out: No Contract Weight 2, every Selection Weight 1, every contract enabled from
        // quota 0, every list and both weight strings empty.
        internal TableConfig(string name)
        {
            Name = name;
            foreach (string contract in ContractNames)
                Contracts[contract] = new ContractSettings { Weight = contract == "None" ? 2 : 1 };
        }

        internal ContractSettings this[string contract] => Contracts[contract];
    }

    internal static TableConfig DefaultConfig() => new TableConfig("default");

    // Only Blackout Audit has weight, so a moon shows BlackoutAudit exactly where Blackout is assignable.
    internal static TableConfig BlackoutOnlyConfig()
    {
        var config = new TableConfig("blackout-only");
        foreach (ContractSettings settings in config.Contracts.Values)
            settings.Weight = 0;
        config["BlackoutAudit"].Weight = 1;
        return config;
    }

    internal static TableConfig MoonWeightsConfig() => new TableConfig("moon-weights")
    {
        MoonWeights = "Lumen: Survey=6, None=0; Twin Beta: Payload=5, Whistleblower=0",
    };

    internal static TableConfig ConstellationConfig()
    {
        var config = new TableConfig("constellation")
        {
            Constellations = "Lyra: Vega; Orion: Lumen, Twin Beta",
            ConstellationWeights = "Lyra: Survey=6; Orion: None=0, ShadowRaid=4",
        };
        config["Survey"].ConstellationAllow = "Lyra";
        return config;
    }

    internal static TableConfig MoonListsConfig()
    {
        var config = new TableConfig("moon-lists");
        config["Whistleblower"].Weight = 4;
        config["Whistleblower"].MoonAllow = "Lumen, Mixed, Twin Alpha";
        config["Payload"].Weight = 4;
        config["Payload"].MoonDeny = "Murk, Vega";
        return config;
    }

    // Shadow Raid unlocks after two completed quotas: the quota states 0 and 1 are below that, 3 is above.
    internal static TableConfig UnlockConfig()
    {
        var config = new TableConfig("unlock");
        config["ShadowRaid"].Weight = 4;
        config["ShadowRaid"].UnlockAfterQuotas = 2;
        return config;
    }

    internal static TableConfig BlackoutDisabledConfig()
    {
        var config = new TableConfig("blackout-disabled");
        config["BlackoutAudit"].Enabled = false;
        return config;
    }

    // Survey rolls only inside Lyra; the steps write Lyra as Vega, then as Lumen and Mixed.
    internal static TableConfig ConstellationRewriteConfig()
    {
        var config = new TableConfig("constellation-rewrite") { ConstellationWeights = "Lyra: Survey=6, None=0" };
        config["Survey"].ConstellationAllow = "Lyra";
        return config;
    }

    private const string FirstLyra = "Lyra: Vega";
    private const string RewrittenLyra = "Lyra: Lumen, Mixed";

    private sealed class RollRecord
    {
        internal string Step;
        internal Dictionary<int, string> Picks;
    }

    public static void Run(Assembly assembly)
    {
        Failed.Clear();
        LogCounts.Clear();
        Problems.Clear();
        rolls = 0;
        InFixture(assembly, "ContractTable", Type.EmptyTypes, source =>
        {
            source.LogEvent += OnLog;
            try
            {
                var records = new List<RollRecord>();
                string table;
                Application.logMessageReceived += OnUnityLog;
                try
                {
                    table = BuildTable(records);
                }
                finally
                {
                    Application.logMessageReceived -= OnUnityLog;
                }
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../contract-table.txt"));
                File.WriteAllText(path, table);
                ReportLog();
                if (Environment.GetEnvironmentVariable(DumpVariable) == "1")
                {
                    Debug.Log("PASS ContractTable dump written: " + path);
                }
                else
                {
                    Row("SameTable", () => SameTable(table, records.Count));
                    Row("RewrittenConstellationFileIsRead", () => RewrittenConstellationFileIsRead(records));
                    Row("BlackoutOnMixedMoonWhereGuessMissed", () => BlackoutPick(Mixed, assignable: true));
                    Row("NoBlackoutOnNonCapableOnlyMoon", () => BlackoutPick(Murk, assignable: false));
                    Row("NoBlackoutWhenCapableInteriorHasRarityZero", () => BlackoutPick(Dormant, assignable: false));
                    Row("BlackoutOnEmptyInteriorListWithCapableInteriorZero", () => BlackoutPick(Hollow, assignable: true));
                }
            }
            finally
            {
                source.LogEvent -= OnLog;
            }
        });
        if (Failed.Count > 0)
            throw new Exception(string.Join(" | ", Failed));
    }

    // Runs body inside the fixture with ContractsBootstrap.Log on a fresh source named label, then puts back everything the
    // header names and every static field of alsoTouched.
    internal static void InFixture(Assembly assembly, string label, Type[] alsoTouched, Action<ManualLogSource> body)
    {
        Bind(assembly);
        Assembly core = Assembly.Load("Y4NGZCore");
        Type specialMoons = core.GetType("Y4NGZCompany.Core.SpecialMoonRule", true);
        configureSpecialMoons = Method(specialMoons, "Configure", typeof(string));
        Type[] touched = new[]
        {
            state, bootstrap, assembly.GetType(Shared + "QuotaSyncNetwork", true), assembly.GetType(Shared + "MoonContractShipMonitor", true),
            assembly.GetType(Shared + "ContractConfigWarnings", true), specialMoons, core.GetType("Y4NGZCore.Diagnostics.LogGate", true),
        }.Concat(alsoTouched).Distinct().ToArray();
        Action restoreStatics = SecondLobbyChecks.SnapshotStatics(touched, out int recorded);
        StartOfRound savedRound = StartOfRound.Instance;
        TimeOfDay savedTime = TimeOfDay.Instance;
        RoundManager savedManager = RoundManager.Instance;
        GameNetworkManager savedNetwork = GameNetworkManager.Instance;
        NetworkManager savedSingleton = NetworkManager.Singleton;
        byte[] savedConstellations = File.Exists(ConstellationPath) ? File.ReadAllBytes(ConstellationPath) : null;
        var owned = new List<UnityEngine.Object>();
        List<string> addedTags = null;
        var source = new ManualLogSource(label);
        try
        {
            addedTags = AddTags();
            BuildFixture(owned);
            SetNetworkSingleton.Invoke(null, new object[] { null });
            logField.SetValue(null, source);
            configureSpecialMoons.Invoke(null, new object[] { "-" + Moons[Zeroed].Name });
            body(source);
        }
        finally
        {
            if (File.Exists(ConstellationPath))
                File.Delete(ConstellationPath);
            if (savedConstellations != null)
                File.WriteAllBytes(ConstellationPath, savedConstellations);
            Instance(typeof(StartOfRound), savedRound);
            Instance(typeof(TimeOfDay), savedTime);
            Instance(typeof(RoundManager), savedManager);
            Instance(typeof(GameNetworkManager), savedNetwork);
            SetNetworkSingleton.Invoke(null, new object[] { savedSingleton });
            restoreStatics();
            source.Dispose();
            foreach (UnityEngine.Object item in owned)
                if (item != null)
                    UnityEngine.Object.DestroyImmediate(item);
            RemoveTags(addedTags);
            Debug.Log(label + ": restored the four singletons, NetworkManager.Singleton, the constellation file, "
                + (addedTags?.Count ?? 0) + " added tag(s) and " + recorded + " static fields of "
                + string.Join(", ", touched.Select(type => type.Name)));
        }
    }

    // A failure is logged and kept and the next row runs; Run throws once, with every kept failure's text.
    private static void Row(string row, Func<string> body)
    {
        try
        {
            Debug.Log("PASS ContractTable " + row + ": " + body());
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invoked && invoked.InnerException != null ? invoked.InnerException : ex;
            string failure = "ContractTable " + row + ": " + (cause.GetType() == typeof(Exception) ? cause.Message : cause.ToString());
            Failed.Add(failure);
            Debug.Log("FAIL " + failure);
        }
    }

    private static void Bind(Assembly assembly)
    {
        state = assembly.GetType(Shared + "MoonContractState", true);
        bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        selectionType = assembly.GetType(Shared + "ContractSelectionConfig", true);
        contractType = assembly.GetType(Shared + "MoonContractType", true);
        refreshAssignments = Method(state, "RefreshAssignments", typeof(string), typeof(bool), typeof(bool));
        lockContract = Method(state, "LockContractForLevel", typeof(int), typeof(string));
        isNoContract = Method(state, "IsNoContractLevel", typeof(SelectableLevel));
        assignmentsField = Field(state, "Assignments");
        lockedField = Field(state, "LockedAssignments");
        mapField = Field(state, "_constellationMoonMap");
        mapTimeField = Field(state, "_constellationMoonMapWriteTimeUtc");
        validatedField = Field(state, "ValidatedContractLists");
        logField = Field(bootstrap, "Log");
        selectionField = Field(bootstrap, "ContractSelection");
        moonWeightsField = Field(bootstrap, "ContractMoonWeights");
        constellationWeightsField = Field(bootstrap, "ContractConstellationWeights");
        selectableField = Field(selectionType, "SelectableContracts");
        getProfile = Method(selectionType, "Get", contractType);
    }

    internal static MethodInfo Method(Type type, string name, params Type[] parameters)
        => AccessTools.Method(type, name, parameters) ?? throw new MissingMethodException(type.FullName, name);

    internal static FieldInfo Field(Type type, string name)
        => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);

    private static void Instance(Type type, object value) => AccessTools.Property(type, "Instance").SetValue(null, value);

    // Every config's rolls over every seed tuple, config by config, in the order the table lists them.
    private static string BuildTable(List<RollRecord> records)
    {
        var table = new StringBuilder();
        for (int i = 0; i < round.levels.Length; i++)
            table.Append("moon ").Append(i).Append(" id=").Append(round.levels[i].levelID).Append(' ').Append(round.levels[i].PlanetName).Append('\n');
        foreach (TableConfig config in new[]
        {
            DefaultConfig(), BlackoutOnlyConfig(), MoonWeightsConfig(), ConstellationConfig(), MoonListsConfig(), UnlockConfig(),
            BlackoutDisabledConfig(),
        })
        {
            Configure(config);
            foreach (var (quota, mapSeed, save) in Tuples())
            {
                SetInputs(QuotaStates[quota], mapSeed, save);
                Roll(config.Name, clearLocks: true);
                Append(table, records, config.Name, QuotaStates[quota], mapSeed, save);
            }
        }

        // Roll, lock Offset, move to the next quota state (a new cycle key) and roll again keeping the lock. The line is
        // the second roll under the first roll's seed tuple.
        TableConfig locked = new TableConfig("locked");
        Configure(locked);
        foreach (var (quota, mapSeed, save) in Tuples())
        {
            SetInputs(QuotaStates[quota], mapSeed, save);
            Roll(locked.Name, clearLocks: true);
            if (!(bool)lockContract.Invoke(null, new object[] { Offset, "ContractTable locked" }))
                throw new Exception("MoonContractState.LockContractForLevel(" + Offset + ") locked nothing");
            SetInputs(QuotaStates[(quota + 1) % QuotaStates.Length], mapSeed, save);
            Roll(locked.Name + " reroll", clearLocks: false);
            Append(table, records, locked.Name + "-reroll", QuotaStates[quota], mapSeed, save);
        }

        // Each tuple rolls on the first file, then on the rewritten one with its own write time.
        TableConfig rewrite = ConstellationRewriteConfig();
        Configure(rewrite);
        foreach (var (quota, mapSeed, save) in Tuples())
        {
            SetInputs(QuotaStates[quota], mapSeed, save);
            WriteConstellations(FirstLyra, FirstFileTime);
            Roll(rewrite.Name + " fileA", clearLocks: true);
            Append(table, records, rewrite.Name + "-fileA", QuotaStates[quota], mapSeed, save);
            WriteConstellations(RewrittenLyra, RewrittenFileTime);
            Roll(rewrite.Name + " fileB", clearLocks: true);
            Append(table, records, rewrite.Name + "-fileB", QuotaStates[quota], mapSeed, save);
        }
        return table.ToString();
    }

    private static IEnumerable<(int Quota, int MapSeed, string Save)> Tuples()
    {
        for (int quota = 0; quota < QuotaStates.Length; quota++)
            foreach (int mapSeed in MapSeeds)
                foreach (string save in SaveNames)
                    yield return (quota, mapSeed, save);
    }

    // One roll on one config and seed tuple: the contract the roll put under the moon's index.
    internal static string PickOn(TableConfig config, int moon, int[] quota, int mapSeed, string save)
    {
        Configure(config);
        SetInputs(quota, mapSeed, save);
        Roll(config.Name + " " + Moons[moon].Name, clearLocks: true);
        return ((IDictionary)assignmentsField.GetValue(null))[moon]?.ToString();
    }

    // A fresh ConfigFile under the fixture's BepInEx config folder (never saved), a ContractSelectionConfig bound on it
    // with every profile value the config names, the two weight strings bound on it, and the config's constellation file.
    internal static void Configure(TableConfig config)
    {
        if (File.Exists(ConstellationPath))
            File.Delete(ConstellationPath);
        mapField.SetValue(null, null);
        mapTimeField.SetValue(null, DateTime.MinValue);
        ((IDictionary)validatedField.GetValue(null)).Clear();

        var file = new ConfigFile(Path.Combine(Paths.ConfigPath, "ContractTable", config.Name + ".cfg"), false) { SaveOnConfigSet = false };
        object selection = Activator.CreateInstance(selectionType, AnyInstance, null, new object[] { file }, null);
        string contractsSection = null;
        foreach (object contract in (Array)selectableField.GetValue(null))
        {
            string name = contract.ToString();
            if (!config.Contracts.TryGetValue(name, out ContractSettings settings))
                throw new Exception("the fixture config sets no value for the selectable contract " + name);
            object profile = getProfile.Invoke(selection, new[] { contract }) ?? throw new Exception("ContractSelectionConfig has no profile for " + name);
            ConfigEntry<int> weight = Entry<int>(profile, "Weight");
            weight.Value = settings.Weight;
            // None binds only No Contract Weight, in the shared Contracts section.
            if (name == "None")
            {
                contractsSection = weight.Definition.Section;
                continue;
            }
            Entry<bool>(profile, "Enabled").Value = settings.Enabled;
            Entry<int>(profile, "UnlockAtCompletedQuota").Value = settings.UnlockAfterQuotas;
            Entry<string>(profile, "MoonAllowList").Value = settings.MoonAllow;
            Entry<string>(profile, "MoonDenyList").Value = settings.MoonDeny;
            Entry<string>(profile, "ConstellationAllowList").Value = settings.ConstellationAllow;
            Entry<string>(profile, "ConstellationDenyList").Value = settings.ConstellationDeny;
            Entry<string>(profile, "InteriorAllowList").Value = settings.InteriorAllow;
            Entry<string>(profile, "InteriorDenyList").Value = settings.InteriorDeny;
        }
        if (contractsSection == null)
            throw new Exception("ContractSelectionConfig.SelectableContracts holds no None");
        ConfigEntry<string> moonWeights = file.Bind(contractsSection, "Moon Contract Weights", string.Empty);
        moonWeights.Value = config.MoonWeights;
        ConfigEntry<string> constellationWeights = file.Bind(contractsSection, "Constellation Contract Weights", string.Empty);
        constellationWeights.Value = config.ConstellationWeights;
        moonWeightsField.SetValue(null, moonWeights);
        constellationWeightsField.SetValue(null, constellationWeights);
        selectionField.SetValue(null, selection);
        if (config.Constellations != null)
            WriteConstellations(config.Constellations, FirstFileTime);
    }

    private static ConfigEntry<T> Entry<T>(object profile, string name)
        => (ConfigEntry<T>)Field(profile.GetType(), name).GetValue(profile);

    internal static void SetInputs(int[] quota, int mapSeed, string save)
    {
        time.timesFulfilledQuota = quota[0];
        time.daysUntilDeadline = quota[1];
        time.profitQuota = quota[2];
        round.randomMapSeed = mapSeed;
        network.currentSaveFileName = save;
    }

    internal static void Roll(string reason, bool clearLocks)
    {
        try
        {
            refreshAssignments.Invoke(null, new object[] { "ContractTable " + reason, true, clearLocks });
            rolls++;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new Exception("MoonContractState.RefreshAssignments threw " + ex.InnerException, ex.InnerException);
        }
    }

    private static void WriteConstellations(string listing, DateTime writeTimeUtc)
    {
        File.WriteAllText(ConstellationPath, "[General]\nManualSetupListing = " + listing + "\n");
        File.SetLastWriteTimeUtc(ConstellationPath, writeTimeUtc);
    }

    // <step> q=<quota>/<days>/<target> map=<seed> save=<name> | <key>=<contract> ... | locked=<keys> | noContract=<indices>
    private static void Append(StringBuilder table, List<RollRecord> records, string step, int[] quota, int mapSeed, string save)
    {
        var picks = new SortedDictionary<int, string>();
        foreach (DictionaryEntry entry in (IDictionary)assignmentsField.GetValue(null))
            picks[(int)entry.Key] = entry.Value.ToString();
        int[] locked = ((IDictionary)lockedField.GetValue(null)).Keys.Cast<int>().OrderBy(key => key).ToArray();
        var noContract = new List<int>();
        for (int i = 0; i < round.levels.Length; i++)
            if ((bool)isNoContract.Invoke(null, new object[] { round.levels[i] }))
                noContract.Add(i);
        table.Append(step).Append(" q=").Append(quota[0]).Append('/').Append(quota[1]).Append('/').Append(quota[2])
            .Append(" map=").Append(mapSeed).Append(" save=").Append(save).Append(" |");
        foreach (var pick in picks)
            table.Append(' ').Append(pick.Key).Append('=').Append(pick.Value);
        table.Append(" | locked=").Append(locked.Length == 0 ? "-" : string.Join(",", locked))
            .Append(" | noContract=").Append(noContract.Count == 0 ? "-" : string.Join(",", noContract)).Append('\n');
        records.Add(new RollRecord { Step = step, Picks = new Dictionary<int, string>(picks) });
    }

    private static string SameTable(string table, int rollLines)
    {
        string[] expected = Lines(ContractTableExpected.Table);
        string[] actual = Lines(table);
        if (expected.Length == 0)
            throw new Exception("ContractTableExpected.Table is empty: run -Check ContractTable with " + DumpVariable
                + "=1 and paste contract-table.txt into it");
        var differences = new List<string>();
        int differing = 0;
        int count = Math.Max(expected.Length, actual.Length);
        for (int i = 0; i < count; i++)
        {
            string wanted = i < expected.Length ? expected[i] : null;
            string got = i < actual.Length ? actual[i] : null;
            if (wanted == got)
                continue;
            differing++;
            if (differences.Count < 10)
                differences.Add(Describe(i + 1, wanted, got));
        }
        if (differing > 0)
            throw new Exception(differing + " of " + count + " lines differ from ContractTableExpected.Table (expected " + expected.Length
                + " lines, got " + actual.Length + "); first: " + string.Join("; ", differences));
        return rollLines + " rolls match the expected table";
    }

    private static string[] Lines(string text)
    {
        string trimmed = (text ?? string.Empty).Replace("\r", string.Empty).Trim('\n');
        return trimmed.Length == 0 ? new string[0] : trimmed.Split('\n');
    }

    // A changed pick shows as its key=contract token, expected -> actual.
    private static string Describe(int number, string expected, string actual)
    {
        if (expected == null)
            return "line " + number + " not expected: '" + actual + "'";
        if (actual == null)
            return "line " + number + " missing: '" + expected + "'";
        string[] wanted = expected.Split(' ');
        string[] got = actual.Split(' ');
        if (wanted.Length != got.Length)
            return "line " + number + ": expected '" + expected + "', got '" + actual + "'";
        int bar = actual.IndexOf(" |", StringComparison.Ordinal);
        return "line " + number + " (" + (bar > 0 ? actual.Substring(0, bar) : actual) + "): "
            + string.Join(", ", Enumerable.Range(0, wanted.Length).Where(i => wanted[i] != got[i]).Select(i => wanted[i] + " -> " + got[i]));
    }

    // Survey rolls only inside Lyra. The first file lists Vega in Lyra and the rewritten one Lumen and Mixed, so a roll
    // that read the other file puts Survey where its own file allows none.
    private static string RewrittenConstellationFileIsRead(List<RollRecord> records)
    {
        List<RollRecord> first = records.Where(record => record.Step == "constellation-rewrite-fileA").ToList();
        List<RollRecord> rewritten = records.Where(record => record.Step == "constellation-rewrite-fileB").ToList();
        bool OnRewrittenLyra(RollRecord record) => record.Picks[Lumen] == "Survey" || record.Picks[Mixed] == "Survey";
        int stale = first.Count(OnRewrittenLyra) + rewritten.Count(record => record.Picks[Vega] == "Survey");
        if (stale > 0)
            throw new Exception(stale + " of " + (first.Count + rewritten.Count) + " rolls put Survey on a moon only the other constellation file lists in Lyra");
        if (!rewritten.Any(OnRewrittenLyra) || !first.Any(record => record.Picks[Vega] == "Survey"))
            throw new Exception("no roll put Survey inside Lyra on one of the two files, so the rows show nothing about the rewrite");
        return rewritten.Count + " rolls after the rewrite put Survey only on Lumen and Mixed, " + first.Count
            + " rolls on the first file only on Vega";
    }

    // One blackout-only roll on the first quota state and save with map seed 20261114, for which a pick from that seed's
    // draw on Mixed lands on its non-capable interior 1: the moon shows BlackoutAudit exactly when Blackout is assignable.
    private static string BlackoutPick(int moon, bool assignable)
    {
        int mapSeed = MapSeeds[2];
        string pick = PickOn(BlackoutOnlyConfig(), moon, QuotaStates[0], mapSeed, SaveNames[0]);
        string result = Moons[moon].Name + " on map seed " + mapSeed + " picked " + (pick ?? "nothing");
        if ((pick == "BlackoutAudit") != assignable)
            throw new Exception(result + ", expected " + (assignable ? "BlackoutAudit" : "anything but BlackoutAudit"));
        return result;
    }

    private static void OnLog(object sender, LogEventArgs args)
    {
        string level = args.Level.ToString();
        LogCounts[level] = LogCounts.TryGetValue(level, out int count) ? count + 1 : 1;
        if ((args.Level & (BepInEx.Logging.LogLevel.Warning | BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) != 0)
            Problems.Add(level + ": " + args.Data);
    }

    private static void OnUnityLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Log)
            Problems.Add("Unity " + type + ": " + condition);
    }

    // Every ContractsBootstrap.Log level's line count over the rolls, then each Warning or Error once with its count.
    private static void ReportLog()
    {
        Debug.Log("ContractTable log over " + rolls + " rolls: "
            + (LogCounts.Count == 0 ? "no lines" : string.Join(", ", LogCounts.Select(pair => pair.Key + " " + pair.Value))));
        foreach (var problem in Problems.GroupBy(line => line))
            Debug.Log("ContractTable logged x" + problem.Count() + " " + problem.Key);
    }

    private static List<string> AddTags()
    {
        var tagManager = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        UnityEditor.SerializedProperty tags = tagManager.FindProperty("tags");
        var added = new List<string>();
        foreach (string tag in FixtureTags)
        {
            if (Enumerable.Range(0, tags.arraySize).Any(i => tags.GetArrayElementAtIndex(i).stringValue == tag))
                continue;
            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            added.Add(tag);
        }
        tagManager.ApplyModifiedPropertiesWithoutUndo();
        return added;
    }

    private static void RemoveTags(List<string> added)
    {
        if (added == null || added.Count == 0)
            return;
        var tagManager = new UnityEditor.SerializedObject(UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        UnityEditor.SerializedProperty tags = tagManager.FindProperty("tags");
        for (int i = tags.arraySize - 1; i >= 0; i--)
            if (added.Contains(tags.GetArrayElementAtIndex(i).stringValue))
                tags.DeleteArrayElementAtIndex(i);
        tagManager.ApplyModifiedPropertiesWithoutUndo();
    }

    // The singletons on inactive GameObjects (no Awake runs), the three interiors with one tile prefab each, and the moons.
    private static void BuildFixture(List<UnityEngine.Object> owned)
    {
        GameObject Host(string name)
        {
            var host = new GameObject("ContractTable." + name);
            host.SetActive(false);
            owned.Add(host);
            return host;
        }

        round = Host("Round").AddComponent<FixtureRound>();
        time = Host("TimeOfDay").AddComponent<FixtureTimeOfDay>();
        manager = Host("RoundManager").AddComponent<FixtureRoundManager>();
        network = Host("GameNetworkManager").AddComponent<FixtureGameNetwork>();

        GameObject lit = Host("LitTile");
        Child(lit, "PoweredLightFixture", "PoweredLight").AddComponent<Light>();
        GameObject dim = Host("DimTile");
        Child(dim, "Lamp", null).AddComponent<Light>();
        Child(Child(dim, "IndirectFixture", "PoweredLight"), "IndirectBulb", "IndirectLightSource").AddComponent<Light>();
        GameObject animated = Host("AnimatedTile");
        Child(animated, "AnimatedFixture", "PoweredLight").AddComponent<Animator>();
        manager.dungeonFlowTypes = new[]
        {
            new IndoorMapType(Flow("ContractTableLit", lit, owned), 1f, null),
            new IndoorMapType(Flow("ContractTableDim", dim, owned), 1f, null),
            new IndoorMapType(Flow("ContractTableAnimated", animated, owned), 1f, null),
        };

        round.levels = Moons.Select(moon =>
        {
            var level = ScriptableObject.CreateInstance<SelectableLevel>();
            owned.Add(level);
            level.name = moon.Name;
            level.PlanetName = moon.Name;
            level.levelID = moon.LevelId;
            level.spawnEnemiesAndScrap = moon.Spawns;
            level.dungeonFlowTypes = moon.Flows == null ? null : Enumerable.Range(0, moon.Flows.Length / 2)
                .Select(pair => new IntWithRarity(moon.Flows[pair * 2], moon.Flows[pair * 2 + 1], null)).ToArray();
            return level;
        }).ToArray();
        round.inShipPhase = true;
        round.currentLevel = null;

        Instance(typeof(StartOfRound), round);
        Instance(typeof(TimeOfDay), time);
        Instance(typeof(RoundManager), manager);
        Instance(typeof(GameNetworkManager), network);
    }

    private static GameObject Child(GameObject parent, string name, string tag)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        if (tag != null)
        {
            child.tag = tag;
            if (!child.CompareTag(tag))
                throw new Exception("the fixture tag " + tag + " does not hold on " + name);
        }
        return child;
    }

    // A DungeonFlow whose one line's one archetype holds one tile set with the tile prefab.
    private static DunGen.Graph.DungeonFlow Flow(string name, GameObject tile, List<UnityEngine.Object> owned)
    {
        var tiles = ScriptableObject.CreateInstance<DunGen.TileSet>();
        tiles.name = name + "Tiles";
        tiles.TileWeights = new DunGen.GameObjectChanceTable { Weights = new List<DunGen.GameObjectChance> { new DunGen.GameObjectChance(tile) } };
        var archetype = ScriptableObject.CreateInstance<DunGen.DungeonArchetype>();
        archetype.name = name + "Archetype";
        archetype.TileSets = new List<DunGen.TileSet> { tiles };
        archetype.BranchStartTileSets = new List<DunGen.TileSet>();
        archetype.BranchCapTileSets = new List<DunGen.TileSet>();
        var flow = ScriptableObject.CreateInstance<DunGen.Graph.DungeonFlow>();
        flow.name = name;
        flow.Lines = new List<DunGen.Graph.GraphLine> { new DunGen.Graph.GraphLine(flow) { DungeonArchetypes = new List<DunGen.DungeonArchetype> { archetype } } };
        flow.TileInjectionRules = new List<DunGen.TileInjectionRule>();
        owned.Add(tiles);
        owned.Add(archetype);
        owned.Add(flow);
        return flow;
    }
}
