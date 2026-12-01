using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Part of -Check SecondLobby. Contracted's contract table across a lobby change, inside ContractTableChecks' fixture on its
// default config and first seed tuple. A row fills the table by a host read or by a host snapshot reaching a client, ends
// the lobby the way GameNetworkManager.Disconnect's postfix ends it for the table (MoonContractRunGate.NoteDisconnect, then
// MoonContractState.ResetRunState(), then ClearForcedContracts(-1, lobbyEnd: true)), reads the table through
// MoonContractState.GetContractForLevel as a peer that is not a listening client, and starts the next lobby: a new
// FixtureRound's GameObject is activated, so StartOfRound.Awake runs with every StartOfRound.Awake prefix StartOfRoundPatches
// declares (none on a build without one) and with vanilla's Awake, OnEnable, OnDisable and OnDestroy skipped after them. A
// listening client is a NetworkManager on an inactive GameObject made listening and the singleton, never a server. Three rows
// call GameNetworkManager.Disconnect's postfix itself, found by its Harmony attributes on StartOfRoundPatches, and read what
// ContractsBootstrap.Log printed meanwhile; one row calls RoundManager.Update's contract runtime postfix the same way, with
// every step it runs patched by a prefix that counts and skips it. Every Contracted member is reached by name. When a row ends
// NetworkManager.Singleton, the fixture round's level and seed and every static field of the classes below are back (the
// SecondLobbyChecks snapshot); a class those resets reach further down only gets the reset values it already holds in the
// fixture.
public static class LobbyTableChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const string Escalations = "Y4NGZCompany.Escalations.";
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // The table's classes, the lobby end's, every class ResetRunState resets directly, and what the disconnect postfix's other
    // steps write: the round stats with the two XP stores and the note contributions they clear, the round-end report state,
    // the catch reporter's reported sites, the two Blacksite monster ledgers and the capability table's log-once latch, the
    // runtime pass's landed-edge state and the contract card manager's instance.
    private static readonly string[] CompanyTouched =
    {
        Shared + "MoonContractState", Shared + "MoonContractRunGate", Shared + "QuotaSyncNetwork", Shared + "MoonContractShipMonitor",
        Shared + "ContractMessageDrops", Shared + "ContractSpatialAudio", Shared + "SideObjectiveState",
        "Y4NGZCompany.Contracts.ObjectiveHints.ObjectiveHintRuntime", "Y4NGZCompany.Contracts.BlackoutAudit.BlackoutBreakerActorLatch",
        "Y4NGZCompany.Contracts.Payload.PayloadContract", "Y4NGZCompany.Contracts.WasteDisposal.WasteDisposalContract",
        "Y4NGZCompany.Contracts.PestControl.PestControlContract", "Y4NGZCompany.Contracts.ContainmentBreach.ContainmentWaveHunter",
        "Y4NGZCompany.Contracts.ContainmentBreach.ContainmentBreachDirector", "Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidContract",
        "Y4NGZCompany.Contracts.Lgu.LguContractRuntime", "Y4NGZCompany.Escalations._Shared.MoonEscalationState",
        "Y4NGZCompany.Escalations._Shared.CodeRebirthCrashedShipObjectiveState",
        "Y4NGZCompany.Escalations._Shared.ShipPowerEscalationObjectiveState",
        "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteAudioPolicy", "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteRuntimePrewarm",
        Shared + "MoonContractRoundStats", Shared + "PerformanceReportXpAmounts", Shared + "PerformanceReportXpLedger",
        Shared + "PerformanceReportNoteContributions", Shared + "MoonContractRoundEndState", Shared + "MoonContractCatchReporter",
        "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteVanillaMonsters",
        "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteMonsterCombatAdapterRegistry",
        "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteMonsterCapabilities",
        Shared + "MoonContractRuntimePatch", Shared + "ContractHUDManager",
    };
    private static readonly string[] CoreTouched =
    {
        "Y4NGZCompany.Facility.Interior.InteriorAnchorService",
        "Y4NGZCompany.Facility.Interior.Placement.Authored.AuthoredInteriorTileInjectionService",
        "Y4NGZCompany.Facility.Interior.Placement.Authored.AuthoredPlacementRoundReport",
        "Y4NGZCore.Modules.Quota.QuotaRolloverOutcomeStaging",
        "Y4NGZCompany.Facility.Lockdown.LockdownGates",
    };

    private static readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
    private static List<string> failed;
    private static string currentRow;
    private static Type[] touched;
    private static Type contractType;
    private static MethodInfo getContract, lockContract, setForced, clearForced, resetRunState, applySnapshot, isResolved;
    private static MethodInfo noteDisconnect, noteRunStarted, shouldRunPass, onDisconnect, abandonReport;
    private static PropertyInfo disconnecting;
    private static FieldInfo assignments, locked, cycleKey, seed, forced, lastRuntimeContract, playerStats, monstersKilled;
    private static Type playerStatsType;
    private static List<MethodInfo> awakeHooks;
    private static ManualLogSource log;
    private static MethodInfo targetingReset, hideCard, runtimePostfix, tickPendingApply;
    private static MethodInfo[] runtimeSteps;
    private static FieldInfo reportedSites, shipWasLanded, landedDeferFrames;
    private static Type hudType;
    private static PropertyInfo hudInstance;
    private static readonly Dictionary<string, int> StepCalls = new Dictionary<string, int>();

    private const string InjectedFailure = "SecondLobby: the step this row makes fail";

    private static SelectableLevel[] Levels => ContractTableChecks.round.levels;

    internal static void Run(Assembly assembly, List<string> failures)
    {
        failed = failures;
        Assembly core = Assembly.Load("Y4NGZCore");
        touched = CompanyTouched.Select(name => assembly.GetType(name, true))
            .Concat(CoreTouched.Select(name => core.GetType(name, true))).ToArray();
        Bind(assembly, core);
        ContractTableChecks.InFixture(assembly, "SecondLobby table", touched, source =>
        {
            log = source;
            ContractTableChecks.Configure(ContractTableChecks.DefaultConfig());
            Row("HostTableEndsWithTheLobby", HostTableEndsWithTheLobby);
            Row("ClientTableEndsWithTheLobby", ClientTableEndsWithTheLobby);
            Row("LatchedResetKeepsTheNextLobbyTable", LatchedResetKeepsTheNextLobbyTable);
            Row("DisconnectLatchEndsWithTheLobby", DisconnectLatchEndsWithTheLobby);
            Row("RoundResetGuardEndsWithTheLobby", RoundResetGuardEndsWithTheLobby);
            Row("FailingDisconnectStepKeepsTheLaterSteps", FailingDisconnectStepKeepsTheLaterSteps);
            Row("EveryFailingDisconnectStepKeepsTheLaterSteps", EveryFailingDisconnectStepKeepsTheLaterSteps);
            Row("RoundStatsEndWithTheLobby", RoundStatsEndWithTheLobby);
            Row("FailingRuntimeStepKeepsTheLaterSteps", FailingRuntimeStepKeepsTheLaterSteps);
            EffectRollChecks.Run(assembly, failed, touched, StartNextLobby);
        });
    }

    private static void Bind(Assembly assembly, Assembly core)
    {
        Type state = assembly.GetType(Shared + "MoonContractState", true);
        Type gate = assembly.GetType(Shared + "MoonContractRunGate", true);
        contractType = assembly.GetType(Shared + "MoonContractType", true);
        getContract = ContractTableChecks.Method(state, "GetContractForLevel", typeof(SelectableLevel));
        lockContract = ContractTableChecks.Method(state, "LockContractForLevel", typeof(int), typeof(string));
        setForced = ContractTableChecks.Method(state, "SetForcedContract", typeof(int), contractType, typeof(bool));
        clearForced = ContractTableChecks.Method(state, "ClearForcedContracts", typeof(int), typeof(bool));
        resetRunState = ContractTableChecks.Method(state, "ResetRunState", typeof(bool));
        applySnapshot = ContractTableChecks.Method(state, "OnAssignmentSnapshot", typeof(ulong), typeof(FastBufferReader));
        isResolved = ContractTableChecks.Method(state, "IsCurrentContractResolved");
        noteDisconnect = ContractTableChecks.Method(gate, "NoteDisconnect");
        noteRunStarted = ContractTableChecks.Method(gate, "NoteRunStarted");
        shouldRunPass = ContractTableChecks.Method(gate, "ShouldRunRuntimePass", typeof(bool), typeof(bool));
        disconnecting = AccessTools.Property(gate, "Disconnecting") ?? throw new MissingMemberException(gate.FullName, "Disconnecting");
        assignments = ContractTableChecks.Field(state, "Assignments");
        locked = ContractTableChecks.Field(state, "LockedAssignments");
        cycleKey = ContractTableChecks.Field(state, "_assignmentCycleKey");
        seed = ContractTableChecks.Field(state, "_assignmentSeed");
        forced = ContractTableChecks.Field(state, "ForcedContracts");
        lastRuntimeContract = ContractTableChecks.Field(state, "_lastRuntimeContract");
        Type patches = assembly.GetType(Shared + "StartOfRoundPatches", true);
        awakeHooks = Declared(patches, typeof(HarmonyPrefix), typeof(StartOfRound), "Awake");
        List<MethodInfo> disconnectHooks = Declared(patches, typeof(HarmonyPostfix), typeof(GameNetworkManager), "Disconnect");
        onDisconnect = disconnectHooks.Count == 1 ? disconnectHooks[0]
            : throw new MissingMethodException(patches.FullName, "one GameNetworkManager.Disconnect postfix (found " + disconnectHooks.Count + ")");
        abandonReport = ContractTableChecks.Method(assembly.GetType(Shared + "MoonContractRoundEndState", true), "AbandonPerformanceReport",
            typeof(string), typeof(bool), typeof(bool));
        Type stats = assembly.GetType(Shared + "MoonContractRoundStats", true);
        playerStats = ContractTableChecks.Field(stats, "PlayerStatsByClientId");
        playerStatsType = stats.GetNestedType("PlayerRoundStats", BindingFlags.NonPublic)
            ?? throw new MissingMemberException(stats.FullName, "PlayerRoundStats");
        monstersKilled = ContractTableChecks.Field(playerStatsType, "MonstersKilled");
        targetingReset = ContractTableChecks.Method(assembly.GetType(Escalations + "BlacksiteRetrieval.BlacksiteMonsterTargeting", true), "Reset");
        hudType = assembly.GetType(Shared + "ContractHUDManager", true);
        hudInstance = AccessTools.Property(hudType, "Instance") ?? throw new MissingMemberException(hudType.FullName, "Instance");
        hideCard = ContractTableChecks.Method(hudType, "Hide", typeof(bool));
        reportedSites = ContractTableChecks.Field(assembly.GetType(Shared + "MoonContractCatchReporter", true), "ReportedSites");
        Type runtime = assembly.GetType(Shared + "MoonContractRuntimePatch", true);
        runtimePostfix = ContractTableChecks.Method(runtime, "Postfix");
        shipWasLanded = ContractTableChecks.Field(runtime, "_shipWasLanded");
        landedDeferFrames = ContractTableChecks.Field(runtime, "_landedDeferFramesRemaining");
        tickPendingApply = ContractTableChecks.Method(assembly.GetType(Shared + "MoonContractLguBridge", true), "TickPendingApply");
        // The ten steps of the runtime postfix, in the order it runs them.
        runtimeSteps = new[]
        {
            ContractTableChecks.Method(state, "UpdateActiveContractMechanics"),
            ContractTableChecks.Method(assembly.GetType(Escalations + "_Shared.MoonEscalationState", true), "UpdateRuntime"),
            ContractTableChecks.Method(assembly.GetType(Escalations + "_Shared.CodeRebirthCrashedShipObjectiveState", true), "UpdateRuntime"),
            ContractTableChecks.Method(assembly.GetType(Escalations + "_Shared.ShipPowerEscalationObjectiveState", true), "UpdateRuntime"),
            ContractTableChecks.Method(assembly.GetType(Escalations + "BlacksiteRetrieval.BlacksiteMonsterTargeting", true), "UpdateRuntime"),
            ContractTableChecks.Method(assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidContract", true), "UpdateRuntime"),
            ContractTableChecks.Method(stats, "UpdateRuntime"),
            ContractTableChecks.Method(core.GetType("Y4NGZCompany.Facility.Interior.Placement.Authored.AuthoredPlacementRoundReport", true), "FlushHostIfReady"),
            ContractTableChecks.Method(assembly.GetType(Shared + "SideObjectiveRuntime", true), "UpdateRuntime"),
            ContractTableChecks.Method(assembly.GetType("Y4NGZCompany.Contracts.ObjectiveHints.ObjectiveHintRuntime", true), "UpdateRuntime"),
        };
    }

    // The methods StartOfRoundPatches declares as a Harmony prefix or postfix (kind) on target's method.
    private static List<MethodInfo> Declared(Type patches, Type kind, Type target, string method)
        => patches.GetMethods(AnyStatic)
            .Where(candidate => candidate.GetCustomAttributes(kind, false).Length > 0
                && candidate.GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>()
                    .Any(patch => patch.info.declaringType == target && patch.info.methodName == method))
            .ToList();

    // A failure is logged and kept and the next row runs; SecondLobbyChecks throws once, with every kept failure's text.
    private static void Row(string row, Func<string> body)
    {
        currentRow = row;
        NetworkManager savedSingleton = NetworkManager.Singleton;
        SelectableLevel savedLevel = ContractTableChecks.round.currentLevel;
        int savedSeed = ContractTableChecks.round.randomMapSeed;
        Action restoreStatics = SecondLobbyChecks.SnapshotStatics(touched, out int recorded);
        try
        {
            Debug.Log("PASS SecondLobby " + row + ": " + body());
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException invoked && invoked.InnerException != null ? invoked.InnerException : ex;
            string failure = "SecondLobby " + row + ": " + (cause.GetType() == typeof(Exception) ? cause.Message : cause.ToString());
            failed.Add(failure);
            Debug.Log("FAIL " + failure);
        }
        finally
        {
            SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { savedSingleton });
            ContractTableChecks.round.currentLevel = savedLevel;
            ContractTableChecks.round.randomMapSeed = savedSeed;
            restoreStatics();
            foreach (UnityEngine.Object item in Owned)
                if (item != null)
                    UnityEngine.Object.DestroyImmediate(item);
            Owned.Clear();
            Debug.Log("SecondLobby " + row + ": restored NetworkManager.Singleton, the fixture round's level and seed and " + recorded
                + " static fields of " + string.Join(", ", touched.Select(type => type.Name)));
        }
    }

    // A host's lobby: the first read rolls the table, a route lock and a forced contract go on it, and after the lobby's
    // end the next lobby's StartOfRound.Awake leaves no entry, no lock and no roll key (O1); that lobby's first read rolls a
    // fresh table that holds none of the last lobby's locks (O4).
    private static string HostTableEndsWithTheLobby()
    {
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { null });
        Inputs();
        ClearTable();
        string first = Read(ContractTableChecks.Lumen, out bool rolled);
        if (!rolled)
            throw new Exception("the read on an empty table rolled nothing, so this row would show nothing: " + first);
        Note("the read on an empty table rolls one: " + first);
        if (!(bool)Invoke(lockContract, ContractTableChecks.Offset, "SecondLobby route"))
            throw new Exception("LockContractForLevel(Offset) locked nothing");
        Invoke(setForced, ContractTableChecks.Murk, Contract("Payload"), true);
        string lastLobby = Table();
        EndLobby();
        int forces = ((IDictionary)forced.GetValue(null)).Count;
        if (forces > 0)
            throw new Exception("O2: " + forces + " forced contract(s) outlived the lobby's end");
        string teardown = Read(ContractTableChecks.Lumen, out _);
        Note("the last lobby's table (" + lastLobby + ") read after its end: " + teardown);
        int hooks = StartNextLobby();
        AssertLobbyStartedEmpty("host", hooks);
        string next = Read(ContractTableChecks.Lumen, out rolled);
        if (!rolled || Count(locked) > 0)
            throw new Exception("O4: the next lobby's first read did not roll a table free of the last lobby's locks: " + next);
        return "the last lobby's table (" + lastLobby + ") was gone after the next lobby's StartOfRound.Awake (" + Hooks(hooks)
            + "), and that lobby's first read rolled a fresh one: " + next;
    }

    // A client's lobby: the host's snapshot fills the table, and after the lobby's end the next lobby's StartOfRound.Awake
    // leaves no entry, no lock and no roll key (O1); before any host snapshot or ChangeLevel lock, a listening client then
    // reads None on every moon and an unresolved current contract (O5).
    private static string ClientTableEndsWithTheLobby()
    {
        NetworkManager client = ListeningClient();
        Inputs();
        ClearTable();
        ContractTableChecks.round.currentLevel = Levels[ContractTableChecks.Lumen];
        ApplyHostSnapshot();
        string lastLobby = Table();
        EndLobby();
        SecondLobbyChecks.SetListening.Invoke(client, new object[] { false });
        string teardown = Read(ContractTableChecks.Lumen, out _);
        Note("the client's table from the host (" + lastLobby + ") read after the lobby's end, no longer listening: " + teardown);
        int hooks = StartNextLobby();
        AssertLobbyStartedEmpty("client", hooks);
        SecondLobbyChecks.SetListening.Invoke(client, new object[] { true });
        string[] assigned = Levels.Select((level, index) => (index, contract: Invoke(getContract, level).ToString()))
            .Where(read => read.contract != "None").Select(read => read.index + "=" + read.contract).ToArray();
        if (assigned.Length > 0)
            throw new Exception("O5: before the host's first snapshot of the next lobby the client reads " + string.Join(", ", assigned));
        if ((bool)Invoke(isResolved))
            throw new Exception("O5: before the host's first snapshot of the next lobby the client's current contract is resolved");
        return "the client's table from the host (" + lastLobby + ") was gone after the next lobby's StartOfRound.Awake ("
            + Hooks(hooks) + "); with no host snapshot and no ChangeLevel lock yet, every moon then read None and the current "
            + "contract was unresolved";
    }

    // The next lobby's table, filled by the host's snapshot, is untouched by a ResetRunState with the disconnect latch set
    // (O3).
    private static string LatchedResetKeepsTheNextLobbyTable()
    {
        ListeningClient();
        Inputs();
        ClearTable();
        ContractTableChecks.round.currentLevel = Levels[ContractTableChecks.Lumen];
        EndLobby();
        int hooks = StartNextLobby();
        ApplyHostSnapshot();
        Invoke(noteDisconnect);
        string filled = Entries();
        ContractTableChecks.round.randomMapSeed = ContractTableChecks.MapSeeds[1];
        Invoke(resetRunState, false);
        string after = Entries();
        if (after != filled)
            throw new Exception("O3: ResetRunState with the disconnect latch set changed the next lobby's table from " + filled + " to " + after);
        return "after the next lobby's StartOfRound.Awake (" + Hooks(hooks) + ") the host's snapshot filled " + filled
            + ", and ResetRunState with the disconnect latch set left it as it was";
    }

    // The disconnect latch is set by the lobby's end and released by the next lobby's StartOfRound.Awake, so a listening
    // peer's runtime pass runs again before that lobby's first round.
    private static string DisconnectLatchEndsWithTheLobby()
    {
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { null });
        Inputs();
        Invoke(noteRunStarted);
        EndLobby();
        if (!(bool)disconnecting.GetValue(null))
            throw new Exception("the lobby's end left the disconnect latch released");
        int hooks = StartNextLobby();
        bool latch = (bool)disconnecting.GetValue(null);
        bool runs = (bool)Invoke(shouldRunPass, true, latch);
        if (latch || !runs)
            throw new Exception("after the next lobby's StartOfRound.Awake (" + Hooks(hooks) + ") the disconnect latch is still set: "
                + "ShouldRunRuntimePass(listening: true, disconnecting: " + latch + ") is " + runs);
        return "the lobby's end set the disconnect latch and the next lobby's StartOfRound.Awake (" + Hooks(hooks)
            + ") released it: ShouldRunRuntimePass(listening: true, disconnecting: False) is True";
    }

    // A client whose next lobby's first round has the last round's seed and level (a weekly challenge moon) still resets
    // that round at its end: the next lobby's StartOfRound.Awake releases ResetRunState's per-round guard.
    private static string RoundResetGuardEndsWithTheLobby()
    {
        ListeningClient();
        Inputs();
        ContractTableChecks.round.currentLevel = Levels[ContractTableChecks.Lumen];
        Invoke(resetRunState, false);
        EndLobby();
        int hooks = StartNextLobby();
        lastRuntimeContract.SetValue(null, Contract("Survey"));
        Invoke(resetRunState, true);
        string left = lastRuntimeContract.GetValue(null).ToString();
        if (left != "None")
            throw new Exception("after the next lobby's StartOfRound.Awake (" + Hooks(hooks) + ") its first round end on the last round's "
                + "seed and level skipped ResetRunState as a duplicate: the round's contract is still " + left);
        return "after the next lobby's StartOfRound.Awake (" + Hooks(hooks) + ") its first round end on the last round's seed and level "
            + "reset the round (its contract went from Survey to None)";
    }

    // GameNetworkManager.Disconnect's postfix on the host with its performance report abandon throwing (a Harmony prefix the
    // row adds and removes): the run reset before that step has taken effect, the steps after it still run, so the forced
    // contract restore leaves no force, and the failure is one Warning carrying the exception.
    private static string FailingDisconnectStepKeepsTheLaterSteps()
    {
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { null });
        Inputs();
        ClearTable();
        Read(ContractTableChecks.Lumen, out _);
        Invoke(setForced, ContractTableChecks.Murk, Contract("Payload"), true);
        lastRuntimeContract.SetValue(null, Contract("Survey"));
        var reported = new List<string>();
        EventHandler<LogEventArgs> onLog = (sender, args) =>
        {
            string text = args.Data?.ToString() ?? string.Empty;
            if (args.Level == BepInEx.Logging.LogLevel.Warning && text.Contains(InjectedFailure))
                reported.Add(text);
        };
        var harmony = new Harmony("y4ngz.native.second-lobby.disconnect-step");
        string escaped = null;
        log.LogEvent += onLog;
        try
        {
            harmony.Patch(abandonReport, prefix: new HarmonyMethod(typeof(LobbyTableChecks), nameof(FailStep)));
            Invoke(onDisconnect);
        }
        catch (TargetInvocationException thrown) when (thrown.InnerException?.Message == InjectedFailure)
        {
            escaped = thrown.InnerException.GetType().Name;
        }
        finally
        {
            log.LogEvent -= onLog;
            harmony.UnpatchSelf();
        }
        int forces = ((IDictionary)forced.GetValue(null)).Count;
        if (escaped != null)
            throw new Exception("GameNetworkManager.Disconnect's postfix let the performance report abandon's " + escaped
                + " out, so the steps after it never ran: " + forces + " forced contract(s) outlived the lobby's end");
        string contract = lastRuntimeContract.GetValue(null).ToString();
        if (contract != "None")
            throw new Exception("the run reset before the failing step left the round's contract at " + contract);
        if (forces > 0)
            throw new Exception("with the performance report abandon failing, " + forces + " forced contract(s) outlived the lobby's end");
        if (reported.Count != 1)
            throw new Exception("the failing step was reported in " + reported.Count + " Warning(s) carrying its exception, not one");
        return "with the performance report abandon throwing, the postfix returned; the run reset before it took effect (the round's "
            + "contract went from Survey to None), the forced contract restore after it left no force, and one Warning reported it: "
            + reported[0].Split('\n')[0].TrimEnd('\r');
    }

    // GameNetworkManager.Disconnect's postfix on the host with each step it wraps failing in turn: a Harmony prefix the row
    // adds and removes makes that step's target throw, and every other target's prefix counts and skips it. The postfix
    // returns, every step ran once, and the failure is one Warning carrying the exception and naming its step. The contract
    // card's step runs only with a card manager, so the row gives it a ContractHUDManager that never woke (a component added
    // to an inactive GameObject runs no Awake) as the instance, and patches its Hide like the other targets.
    private static string EveryFailingDisconnectStepKeepsTheLaterSteps()
    {
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { null });
        Inputs();
        var card = new GameObject("SecondLobby.ContractCard");
        card.SetActive(false);
        Owned.Add(card);
        hudInstance.SetValue(null, card.AddComponent(hudType));
        ForgetReportedSites("Disconnect.", "RoundSetup.");
        var steps = new[]
        {
            (target: resetRunState, warning: "Resetting the contract runtime at disconnect failed"),
            (target: abandonReport, warning: "Abandoning the performance report at disconnect failed"),
            (target: targetingReset, warning: "Resetting Blacksite monster targeting at disconnect failed"),
            (target: hideCard, warning: "Hiding the contract card at disconnect failed"),
            (target: clearForced, warning: "Restoring the rolled contracts at lobby end failed"),
        };
        MethodInfo[] targets = steps.Select(step => step.target).ToArray();
        var covered = new List<string>();
        foreach (var failing in steps)
        {
            string name = StepKey(failing.target);
            List<string> reported = RunSteps("y4ngz.native.second-lobby.disconnect-steps", targets, failing.target,
                () => Invoke(onDisconnect), out string escaped);
            string notRun = NotRunOnce(targets);
            if (escaped != null || notRun.Length > 0)
                throw new Exception("with " + name + " throwing, GameNetworkManager.Disconnect's postfix "
                    + (escaped != null ? "let its " + escaped + " out" : "returned") + " and these steps did not run once: "
                    + (notRun.Length > 0 ? notRun : "none"));
            if (reported.Count != 1 || !reported[0].Contains(failing.warning))
                throw new Exception("with " + name + " throwing, " + reported.Count + " Warning(s) carried its exception"
                    + (reported.Count > 0 ? ", the first being: " + reported[0].Split('\n')[0].TrimEnd('\r') : string.Empty)
                    + "; expected exactly one containing '" + failing.warning + "'");
            covered.Add(name);
        }
        return "with each of " + string.Join(", ", covered) + " throwing in turn, the postfix returned, all " + steps.Length
            + " steps ran once and one Warning named the failing step";
    }

    // A client's round stats end with the lobby: a crewmate the last lobby's stats hold is gone after
    // GameNetworkManager.Disconnect's postfix, so the next lobby's first report cannot carry them.
    private static string RoundStatsEndWithTheLobby()
    {
        ListeningClient();
        Inputs();
        var stats = (IDictionary)playerStats.GetValue(null);
        object crewmate = Activator.CreateInstance(playerStatsType, nonPublic: true);
        monstersKilled.SetValue(crewmate, 2);
        stats[7UL] = crewmate;
        string lastLobby = Crew(stats);
        Invoke(onDisconnect);
        if (stats.Count > 0)
            throw new Exception("after GameNetworkManager.Disconnect's postfix the round stats still hold the last lobby's " + Crew(stats));
        return "the client's round stats of the last lobby (" + lastLobby + ") were empty after GameNetworkManager.Disconnect's postfix";
    }

    // The contract runtime's RoundManager.Update postfix on a listening client whose first step throws (a Harmony prefix the
    // row adds and removes); the other nine steps and the lgu bridge's retry tick are patched with a prefix that counts and
    // skips them, so no game state is needed. The postfix returns, every later step ran once, and the failure is one Warning
    // carrying the exception and naming the step that threw.
    private static string FailingRuntimeStepKeepsTheLaterSteps()
    {
        ListeningClient();
        Inputs();
        Invoke(noteRunStarted);
        bool latch = (bool)disconnecting.GetValue(null);
        if (latch || !(bool)Invoke(shouldRunPass, true, latch))
            throw new Exception("the runtime pass is gated off on a listening client (disconnect latch " + latch + "), so no step would run");
        if (StartOfRound.Instance != null && StartOfRound.Instance.shipHasLanded)
            throw new Exception("the fixture round has landed, so the pass would defer its first step");
        shipWasLanded.SetValue(null, false);
        landedDeferFrames.SetValue(null, 0);
        ForgetReportedSites("runtime-update");
        MethodInfo failing = runtimeSteps[0];
        string name = StepKey(failing);
        List<string> reported = RunSteps("y4ngz.native.second-lobby.runtime-step", runtimeSteps.Concat(new[] { tickPendingApply }).ToArray(),
            failing, () => Invoke(runtimePostfix), out string escaped);
        string notRun = NotRunOnce(runtimeSteps);
        if (escaped != null || notRun.Length > 0)
            throw new Exception("with " + name + " throwing, the runtime postfix " + (escaped != null ? "let its " + escaped + " out" : "returned")
                + " and these steps did not run once: " + (notRun.Length > 0 ? notRun : "none"));
        if (reported.Count != 1 || !reported[0].Contains("Runtime contract update failed in " + name))
            throw new Exception("with " + name + " throwing, " + reported.Count + " Warning(s) carried its exception"
                + (reported.Count > 0 ? ", the first being: " + reported[0].Split('\n')[0].TrimEnd('\r') : string.Empty)
                + "; expected exactly one naming 'Runtime contract update failed in " + name + "'");
        return "with " + name + " throwing, the runtime postfix returned, the " + (runtimeSteps.Length - 1) + " later steps ("
            + string.Join(", ", runtimeSteps.Skip(1).Select(step => StepKey(step))) + ") each ran once, and one Warning named the failing step: "
            + reported[0].Split('\n')[0].TrimEnd('\r');
    }

    // The lobby's end as GameNetworkManager.Disconnect's postfix runs it for the table.
    private static void EndLobby()
    {
        Invoke(noteDisconnect);
        Invoke(resetRunState, false);
        Invoke(clearForced, -1, true);
    }

    // The next lobby's StartOfRound waking before anything of that lobby reads the table. Throws on an error or exception
    // Unity logged meanwhile; returns how many StartOfRoundPatches prefixes ran.
    private static int StartNextLobby()
    {
        var harmony = new Harmony("y4ngz.native.second-lobby.next-lobby");
        var host = new GameObject("SecondLobby.NextLobbyRound");
        host.SetActive(false);
        host.AddComponent<FixtureRound>();
        var errors = new List<string>();
        Application.LogCallback onLog = (condition, stackTrace, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception)
                errors.Add(type + ": " + condition);
        };
        Application.logMessageReceived += onLog;
        try
        {
            MethodInfo awake = AccessTools.Method(typeof(StartOfRound), "Awake");
            foreach (MethodInfo hook in awakeHooks)
                harmony.Patch(awake, prefix: new HarmonyMethod(hook));
            var skip = new HarmonyMethod(typeof(LobbyTableChecks), nameof(SkipVanilla)) { priority = Priority.Last };
            foreach (string vanilla in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                harmony.Patch(AccessTools.Method(typeof(StartOfRound), vanilla), prefix: skip);
            host.SetActive(true);
            UnityEngine.Object.DestroyImmediate(host);
        }
        finally
        {
            Application.logMessageReceived -= onLog;
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            harmony.UnpatchSelf();
        }
        if (errors.Count > 0)
            throw new Exception("the next lobby's StartOfRound.Awake logged " + string.Join("; ", errors));
        return awakeHooks.Count;
    }

    private static bool SkipVanilla() => false;

    private static void FailStep() => throw new InvalidOperationException(InjectedFailure);

    // Runs, with every target patched by a prefix that counts and skips it (the failing one counts and throws instead), and
    // returns the Warnings that carry the injected exception. escaped names the exception type when run let it out.
    private static List<string> RunSteps(string harmonyId, MethodInfo[] patched, MethodInfo failing, Action run, out string escaped)
    {
        StepCalls.Clear();
        var reported = new List<string>();
        EventHandler<LogEventArgs> onLog = (sender, args) =>
        {
            string text = args.Data?.ToString() ?? string.Empty;
            if (args.Level == BepInEx.Logging.LogLevel.Warning && text.Contains(InjectedFailure))
                reported.Add(text);
        };
        var harmony = new Harmony(harmonyId);
        string thrown = null;
        log.LogEvent += onLog;
        try
        {
            foreach (MethodInfo target in patched)
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(LobbyTableChecks), target == failing ? nameof(CountAndFailStep) : nameof(CountAndSkipStep)));
            run();
        }
        catch (TargetInvocationException invoked) when (invoked.InnerException?.Message == InjectedFailure)
        {
            thrown = invoked.InnerException.GetType().Name;
        }
        finally
        {
            log.LogEvent -= onLog;
            harmony.UnpatchSelf();
        }
        escaped = thrown;
        return reported;
    }

    private static bool CountAndSkipStep(MethodBase __originalMethod)
    {
        StepCalls[StepKey(__originalMethod)] = Calls(__originalMethod) + 1;
        return false;
    }

    private static void CountAndFailStep(MethodBase __originalMethod)
    {
        StepCalls[StepKey(__originalMethod)] = Calls(__originalMethod) + 1;
        throw new InvalidOperationException(InjectedFailure);
    }

    private static string StepKey(MethodBase step) => step.DeclaringType.Name + "." + step.Name;

    private static int Calls(MethodBase step) => StepCalls.TryGetValue(StepKey(step), out int calls) ? calls : 0;

    // The steps that did not run exactly once, with how often each ran.
    private static string NotRunOnce(IEnumerable<MethodInfo> steps)
        => string.Join(", ", steps.Where(step => Calls(step) != 1).Select(step => StepKey(step) + " (" + Calls(step) + " call(s))"));

    // The catch reporter warns once per site, so a site an earlier group in this process reported would log at Debug here.
    private static void ForgetReportedSites(params string[] prefixes)
        => ((HashSet<string>)reportedSites.GetValue(null)).RemoveWhere(site => prefixes.Any(prefix => site.StartsWith(prefix, StringComparison.Ordinal)));

    // The host's ContractAssignments snapshot as a client receives it: the entry count, then per level its index, contract
    // and flags (bit 0 locked), then 0 for no LGU trailer. Lumen Survey, Offset Payload locked, Murk Whistleblower.
    private static void ApplyHostSnapshot()
    {
        var rows = new[]
        {
            (ContractTableChecks.Lumen, "Survey", false), (ContractTableChecks.Offset, "Payload", true),
            (ContractTableChecks.Murk, "Whistleblower", false),
        };
        using (var writer = new FastBufferWriter(64, Allocator.Temp))
        {
            writer.WriteValueSafe(rows.Length);
            foreach (var (index, contract, isLocked) in rows)
            {
                writer.WriteValueSafe(index);
                writer.WriteValueSafe(Convert.ToInt32(Contract(contract)));
                writer.WriteValueSafe((byte)(isLocked ? 1 : 0));
            }
            writer.WriteValueSafe((byte)0);
            using (var reader = new FastBufferReader(writer, Allocator.Temp))
                Invoke(applySnapshot, NetworkManager.ServerClientId, reader);
        }
        if (Count(assignments) == 0 || Count(locked) == 0)
            throw new Exception("the host's snapshot filled no entry or no lock: " + Table());
    }

    private static NetworkManager ListeningClient()
    {
        var host = new GameObject("SecondLobby.Client");
        host.SetActive(false);
        Owned.Add(host);
        var network = host.AddComponent<NetworkManager>();
        SecondLobbyChecks.SetListening.Invoke(network, new object[] { true });
        SecondLobbyChecks.SetSingleton.Invoke(null, new object[] { network });
        if (network.IsServer || !network.IsListening)
            throw new Exception("the fixture NetworkManager is not a listening non-server");
        return network;
    }

    private static void Inputs()
        => ContractTableChecks.SetInputs(ContractTableChecks.QuotaStates[0], ContractTableChecks.MapSeeds[0], ContractTableChecks.SaveNames[0]);

    // The table a game process starts with.
    private static void ClearTable()
    {
        ((IDictionary)assignments.GetValue(null)).Clear();
        ((IDictionary)locked.GetValue(null)).Clear();
        cycleKey.SetValue(null, int.MinValue);
        seed.SetValue(null, int.MinValue);
    }

    // O1: the next lobby starts with no entry, no lock and neither roll key of the last one.
    private static void AssertLobbyStartedEmpty(string peer, int hooks)
    {
        if (Count(assignments) > 0 || Count(locked) > 0 || (int)cycleKey.GetValue(null) != int.MinValue || (int)seed.GetValue(null) != int.MinValue)
            throw new Exception("O1: after the next lobby's StartOfRound.Awake (" + Hooks(hooks) + ") the " + peer
                + "'s table of the last lobby is still there: " + Table() + " (" + Entries() + ")");
    }

    // GetContractForLevel, the read every contract reader goes through: what it returned and whether it changed the table.
    private static string Read(int moon, out bool rolled)
    {
        string before = Table();
        object contract = Invoke(getContract, Levels[moon]);
        string after = Table();
        rolled = after != before;
        return Levels[moon].PlanetName + " read " + contract + (rolled ? ", the read rolled: " + before + " -> " + after : " from " + after);
    }

    private static string Hooks(int hooks)
        => hooks == 0 ? "StartOfRoundPatches has no StartOfRound.Awake prefix" : hooks + " StartOfRoundPatches prefix(es) ran";

    private static string Table() => Count(assignments) + " entries, " + Count(locked) + " locks, cycle key " + Key(cycleKey) + ", seed " + Key(seed);

    // Every entry and lock in key order.
    private static string Entries() => Pairs(assignments) + " | locked " + Pairs(locked);

    private static string Pairs(FieldInfo field)
    {
        var table = (IDictionary)field.GetValue(null);
        return string.Join(" ", table.Keys.Cast<int>().OrderBy(key => key).Select(key => key + "=" + table[key]));
    }

    private static int Count(FieldInfo field) => ((IDictionary)field.GetValue(null)).Count;

    // Every crewmate the round stats hold, by client id, with the kills recorded for them.
    private static string Crew(IDictionary stats)
        => stats.Count + " crewmate(s): " + string.Join(", ", stats.Keys.Cast<ulong>().OrderBy(id => id)
            .Select(id => "client " + id + " with " + monstersKilled.GetValue(stats[id]) + " kill(s)"));

    private static string Key(FieldInfo field)
    {
        int value = (int)field.GetValue(null);
        return value == int.MinValue ? "unset" : value.ToString();
    }

    private static object Contract(string name) => Enum.Parse(contractType, name);

    private static object Invoke(MethodInfo method, params object[] arguments) => method.Invoke(null, arguments);

    private static void Note(string text) => Debug.Log("SecondLobby " + currentRow + ": " + text);
}
