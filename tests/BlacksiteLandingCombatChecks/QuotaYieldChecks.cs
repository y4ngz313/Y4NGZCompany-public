using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Contracted's real quota rules and round-end state with the QuotaOverhaul mod loaded: a fake BepInEx plugin entry under
// QuotaOverhaul's GUID in Chainloader.PluginInfos, which Core's plugin probe reads as it does in game. Runs at the end of
// WasteDisposalChecks.RunSettlement on its fixtures and patches: IsServerRuntime answers WasteDisposalChecks.server, the
// moon's plan is one quota_percent:10 (two rows lift that patch to read the real rolled list and put it back),
// TimeOfDay.UpdateProfitQuotaCurrentTime is skipped. Host and client are emulated by flipping that server flag; this is
// not a connected-peer test. Every static a row changes is put back afterwards, and only the patches added here are removed.
public static class QuotaYieldChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const string QuotaOverhaulGuid = "luciusoflegend.lethalcompany.quotaoverhaul";
    private const string YieldNotice = "is loaded: Contracted's quota rules are off";
    private const string SaveName = "S19Check";
    private const string Reason = "quota yield check";
    private static readonly string[] RoundEndStatics =
    {
        "_pending", "_hasPending", "_outcomeSerial", "_serverReport", "_hasServerReport",
        "_roundEndReportBroadcast", "_outcomeStaged", "_roundEndReportPayload", "_hasRoundEndReportPayload",
        "_nextRoundEndBroadcastRetryAt", "_roundEndBroadcastGiveUpAt", "_hasRoundStartContractSnapshot",
        "_roundStartContractType", "_roundStartContractDisplayName", "_stagedReport",
    };
    private static readonly string[] QuotaRuleStatics =
        { "_baseQuota", "_hasBaseQuota", "_recordPlayersThisQuota", "_recordPlayersThisMoon", "_pendingRolloverQuota" };
    private static readonly List<(string Key, string File)> Deleted = new List<(string Key, string File)>();
    private static int noticeLines, begins, cancels, restores;
    private static string noticeText;

    private static bool CurrentSaveName(ref string __result) { __result = SaveName; return false; }
    private static bool KeyExists(ref bool __result) { __result = true; return false; }
    private static bool RecordDelete(string __0, string __1) { Deleted.Add((__0, __1)); return false; }
    private static bool NoContractLevel(ref bool __result) { __result = true; return false; }
    private static bool CountBegin() { begins++; return false; }
    private static bool CountCancel() { cancels++; return false; }
    private static bool CountRestore() { restores++; return false; }
    private static void OnLog(object sender, LogEventArgs args)
    {
        string text = args.Data?.ToString();
        if (args.Level != LogLevel.Info || text == null || !text.Contains(YieldNotice))
            return;
        noticeLines++;
        noticeText = text;
    }

    private static object Get(object o, string name) => AccessTools.Field(o.GetType(), name).GetValue(o);
    private static void Set(object o, string name, object value) => AccessTools.Field(o.GetType(), name).SetValue(o, value);
    private static object Call(Type type, string name, params object[] args) => AccessTools.Method(type, name).Invoke(null, args);
    private static bool Flag(object ownership, string name) => (bool)AccessTools.Property(ownership.GetType(), name).GetValue(ownership);
    private static FieldInfo Static(Type type, string name) =>
        AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
    private static void Check(bool good, string row)
    { if (!good) throw new Exception("Waste " + row); Debug.Log("PASS Waste " + row); }

    internal static void Run(Assembly assembly, Harmony harmony)
    {
        Type state = assembly.GetType(Shared + "MoonContractRoundEndState", true);
        Type rules = assembly.GetType(Shared + "QuotaOverhaulRules", true);
        Type ownershipType = assembly.GetType(Shared + "QuotaOwnership", true);
        Type reportType = assembly.GetType(Shared + "QuotaRoundEndReport", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        Type outcomeType = state.GetNestedType("Outcome", BindingFlags.NonPublic);
        Assembly core = Assembly.Load("Y4NGZCore");
        Type presence = core.GetType("Y4NGZCore.Interop.PluginPresence", true);
        Type logGate = core.GetType("Y4NGZCore.Diagnostics.LogGate", true);
        Type es3 = AccessTools.TypeByName("ES3") ?? throw new TypeLoadException("ES3 is not loaded in the fixture.");
        object awaitingHost = AccessTools.Field(assembly.GetType(Shared + "QuotaMathOwnership", true), "AwaitingHost").GetValue(null);
        ConstructorInfo ownershipCtor = AccessTools.Constructor(ownershipType, new[] { typeof(bool), typeof(bool) });
        object Ownership(bool mathOn, bool reportOn) => ownershipCtor.Invoke(new object[] { mathOn, reportOn });

        FieldInfo pending = Static(state, "_pending");
        FieldInfo hasPending = Static(state, "_hasPending");
        FieldInfo[] stateFields = RoundEndStatics.Select(name => Static(state, name)).ToArray();
        FieldInfo[] ruleFields = QuotaRuleStatics.Select(name => Static(rules, name)).ToArray();
        object[] savedState = stateFields.Select(field => field.GetValue(null)).ToArray();
        object[] savedRules = ruleFields.Select(field => field.GetValue(null)).ToArray();
        FieldInfo logField = Static(bootstrap, "Log");
        FieldInfo enabledField = Static(bootstrap, "QuotaOverhaulEnabled");
        object savedLog = logField.GetValue(null);
        var savedEntry = (ConfigEntry<bool>)enabledField.GetValue(null);
        bool savedEnabled = savedEntry != null && savedEntry.Value;
        bool savedServer = WasteDisposalChecks.server;
        TimeOfDay time = TimeOfDay.Instance;
        StartOfRound start = StartOfRound.Instance;
        int savedQuota = time.profitQuota;
        bool hadPlugin = Chainloader.PluginInfos.TryGetValue(QuotaOverhaulGuid, out PluginInfo savedPlugin);
        var patched = new List<(MethodBase Original, MethodInfo Prefix)>();
        void Patch(MethodBase original, string prefix)
        {
            if (original == null)
                throw new MissingMethodException("QuotaYieldChecks cannot find the target of " + prefix + ".");
            MethodInfo method = AccessTools.Method(typeof(QuotaYieldChecks), prefix);
            harmony.Patch(original, prefix: new HarmonyMethod(method));
            patched.Add((original, method));
        }
        object Report(bool mathOn, bool reportOn, int revisedQuota)
        {
            object report = Activator.CreateInstance(reportType);
            Set(report, "Ownership", Ownership(mathOn, reportOn));
            Set(report, "QuotaBeforeModifiers", 500); Set(report, "NewQuota", revisedQuota); Set(report, "RevisedQuota", revisedQuota);
            Set(report, "CrewLossCaptured", true); Set(report, "CrewLossPlayersDead", 2); Set(report, "CrewLossPlayerCount", 4);
            return report;
        }
        // The client's own round-end capture: no round-start snapshot, the fixture's moon has no contract, two crew dead.
        void CaptureOnClient()
        {
            Call(state, "ClearServerRoundEndReport", Reason);
            hasPending.SetValue(null, false);
            Static(state, "_hasRoundStartContractSnapshot").SetValue(null, false);
            Call(state, "CaptureCrewLosses", 2, 0, 4, Reason);
        }
        void HostReportArrives(object report)
        {
            Static(state, "_serverReport").SetValue(null, report);
            Static(state, "_hasServerReport").SetValue(null, true);
            Call(state, "MergeServerRoundEndReportIntoPending", Reason);
        }

        var source = new ManualLogSource("QuotaYield fixture");
        source.LogEvent += OnLog;
        GameObject hudRoot = null;
        try
        {
            var fake = (PluginInfo)Activator.CreateInstance(typeof(PluginInfo), true);
            AccessTools.Property(typeof(PluginInfo), "Metadata").SetValue(fake, new BepInPlugin(QuotaOverhaulGuid, "QuotaOverhaul", "2.0.0"));
            Chainloader.PluginInfos[QuotaOverhaulGuid] = fake;
            Call(presence, "ResetForTests");
            Call(logGate, "ResetForTests");
            logField.SetValue(null, source);

            // The host captures with QuotaOverhaul loaded and [Quota] Enabled on: math off, report on. The quota moves
            // from 500 to 650 between the capture and the settlement, as QuotaOverhaul's own rollover would move it.
            WasteDisposalChecks.server = true;
            time.profitQuota = 500;
            Call(state, "ClearServerRoundEndReport", Reason);
            object ownership = AccessTools.Property(rules, "Ownership").GetValue(null);
            if (Flag(ownership, "MathOn") || !Flag(ownership, "ReportOn"))
                throw new Exception("Waste QuotaYieldLeavesTheHostQuotaAlone: the probe missed the fake QuotaOverhaul (" + ownership + ").");
            object outcome = Activator.CreateInstance(outcomeType);
            Set(outcome, "HasContract", true); Set(outcome, "Completed", true);
            Set(outcome, "Type", Enum.Parse(AccessTools.Field(outcomeType, "Type").FieldType, "WasteDisposal"));
            Set(outcome, "CrewLossCaptured", true); Set(outcome, "CrewLossPlayersDead", 2); Set(outcome, "CrewLossPlayerCount", 4);
            Set(outcome, "QuotaBeforeModifiers", 500); Set(outcome, "Ownership", ownership);
            pending.SetValue(null, outcome); hasPending.SetValue(null, true);
            time.profitQuota = 650;
            Call(state, "ApplyEndOfRoundEffects", false);
            Call(state, "ApplyEndOfRoundEffects", false);
            outcome = pending.GetValue(null);
            var receipts = (Array)Get(outcome, "Receipts");
            bool settledNothing = time.profitQuota == 650 && (int)Get(outcome, "RewardAmount") == 0
                && receipts != null && receipts.Length == 1 && Get(receipts.GetValue(0), "Status").ToString() == "Suppressed"
                && !(bool)Get(outcome, "HazardPayApplied") && (int)Get(outcome, "CrewLossPenaltyAmount") == 0;
            Call(rules, "InitializeNewRun", start, Reason);
            AccessTools.Method(rules, "RecordCurrentPlayerCountForFirstQuota", new[] { typeof(int), typeof(string) })
                .Invoke(null, new object[] { 6, Reason });
            Check(settledNothing && time.profitQuota == 650, "QuotaYieldLeavesTheHostQuotaAlone");
            Check((int)Get(outcome, "QuotaBeforeModifiers") == 500 && (int)Get(outcome, "RevisedQuota") == 500,
                "QuotaYieldFeedsTheQuotaCellOneRead");
            Check(noticeLines == 1 && noticeText.Contains("QuotaOverhaul 2.0.0"), "QuotaYieldLogsOnce");

            // The card and terminal summary and the host's settlement read one list: a Waste Disposal contract on a
            // risk-B fixture moon pays the QuotaOverhaul key's B tier (credits:80) in place of its quota reward.
            Type contractState = assembly.GetType(Shared + "MoonContractState", true);
            Type directionType = core.GetType("Y4NGZCore.Modules.Quota.ContractEffectDirection", true);
            FieldInfo fallbackField = Static(bootstrap, "QuotaOverhaulRewardEffectsByTier");
            object savedFallback = fallbackField.GetValue(null);
            var locked = (IDictionary)Static(contractState, "LockedAssignments").GetValue(null);
            var assigned = (IDictionary)Static(contractState, "Assignments").GetValue(null);
            MethodBase planRead = AccessTools.Method(contractState, "GetContractEffectPlanForCurrentMoon", new[] { directionType, typeof(bool) });
            MethodInfo fixedPlan = AccessTools.Method(typeof(WasteDisposalChecks), "RewardPlan");
            object waste = Enum.Parse(AccessTools.Field(outcomeType, "Type").FieldType, "WasteDisposal");
            SelectableLevel savedLevel = start.currentLevel;
            var level = ScriptableObject.CreateInstance<SelectableLevel>();
            level.levelID = 9001; level.riskLevel = "B"; level.PlanetName = "Fixture Moon";
            harmony.Unpatch(planRead, fixedPlan);
            try
            {
                var scratch = new ConfigFile(Path.Combine(Application.temporaryCachePath, "quota-yield-fallback-native.cfg"), false)
                    { SaveOnConfigSet = false };
                fallbackField.SetValue(null, scratch.Bind("Contracts", "QuotaOverhaul Reward Effects By Risk",
                    "D=credits:60;C=credits:60;B=credits:80;A=credits:100;S=credits:120", "The fixture's QuotaOverhaul reward list."));
                locked[level.levelID] = waste;
                assigned[level.levelID] = waste;
                start.currentLevel = level;
                var summary = (string)AccessTools.Method(contractState, "GetContractEffectSummaryForLevel", new[] { typeof(SelectableLevel), directionType })
                    .Invoke(null, new[] { level, Enum.Parse(directionType, "Reward") });
                Call(state, "ClearServerRoundEndReport", Reason);
                object swapOutcome = Activator.CreateInstance(outcomeType);
                Set(swapOutcome, "HasContract", true); Set(swapOutcome, "Completed", true); Set(swapOutcome, "Type", waste);
                Set(swapOutcome, "Ownership", Ownership(false, true));
                pending.SetValue(null, swapOutcome); hasPending.SetValue(null, true);
                Call(state, "ApplyEndOfRoundEffects", false);
                var paid = (Array)Get(pending.GetValue(null), "Receipts");
                object planned = paid != null && paid.Length == 1 ? Get(paid.GetValue(0), "Planned") : null;
                Check(summary == "+$80 CREDITS" && planned != null && Get(planned, "Kind").ToString() == "Credits"
                    && (double)Get(planned, "Amount") == 80d, "QuotaYieldSummaryAndSettlementReadOneSwappedList");
            }
            finally
            {
                start.currentLevel = savedLevel;
                locked.Remove(level.levelID);
                assigned.Remove(level.levelID);
                ((IDictionary)Static(contractState, "EffectRolls").GetValue(null)).Remove(level.levelID);
                fallbackField.SetValue(null, savedFallback);
                harmony.Patch(planRead, prefix: new HarmonyMethod(fixedPlan));
                UnityEngine.Object.DestroyImmediate(level);
            }

            // The package a contract shows is the package it pays: a reward list of two packages weighted 1 and 1000 shows the
            // second on the fixture moon (a seed that rolls the first fails the row), and the settlement pays that one.
            FieldInfo rewardField = Static(bootstrap, "ContractRewardEffectsByTier");
            object savedReward = rewardField.GetValue(null);
            var packageLevel = ScriptableObject.CreateInstance<SelectableLevel>();
            packageLevel.levelID = 9001; packageLevel.riskLevel = "B"; packageLevel.PlanetName = "Fixture Moon";
            harmony.Unpatch(planRead, fixedPlan);
            try
            {
                var packageScratch = new ConfigFile(Path.Combine(Application.temporaryCachePath, "quota-yield-package-native.cfg"), false)
                    { SaveOnConfigSet = false };
                rewardField.SetValue(null, packageScratch.Bind("Contracts", "Reward Effects By Risk",
                    "B=1@credits:11|1000@credits:22", "The fixture's reward list."));
                locked[packageLevel.levelID] = waste;
                assigned[packageLevel.levelID] = waste;
                start.currentLevel = packageLevel;
                var shown = (string)AccessTools.Method(contractState, "GetContractEffectSummaryForLevel", new[] { typeof(SelectableLevel), directionType })
                    .Invoke(null, new[] { packageLevel, Enum.Parse(directionType, "Reward") });
                if (shown != "+$22 CREDITS")
                    throw new Exception("Waste PaidPackageIsTheShownPackage: the card shows '" + shown + "', not the weight-1000 package '+$22 CREDITS'; "
                        + "the roll took the weight-1 package, so this row cannot tell the shown package from the paid one.");
                Call(state, "ClearServerRoundEndReport", Reason);
                object packageOutcome = Activator.CreateInstance(outcomeType);
                Set(packageOutcome, "HasContract", true); Set(packageOutcome, "Completed", true); Set(packageOutcome, "Type", waste);
                Set(packageOutcome, "Ownership", Ownership(false, true));
                pending.SetValue(null, packageOutcome); hasPending.SetValue(null, true);
                Call(state, "ApplyEndOfRoundEffects", false);
                var packagePaid = (Array)Get(pending.GetValue(null), "Receipts");
                object packagePlanned = packagePaid != null && packagePaid.Length == 1 ? Get(packagePaid.GetValue(0), "Planned") : null;
                Check(packagePlanned != null && Get(packagePlanned, "Kind").ToString() == "Credits"
                    && (double)Get(packagePlanned, "Amount") == 22d, "PaidPackageIsTheShownPackage");
            }
            finally
            {
                start.currentLevel = savedLevel;
                locked.Remove(packageLevel.levelID);
                assigned.Remove(packageLevel.levelID);
                ((IDictionary)Static(contractState, "EffectRolls").GetValue(null)).Remove(packageLevel.levelID);
                rewardField.SetValue(null, savedReward);
                harmony.Patch(planRead, prefix: new HarmonyMethod(fixedPlan));
                UnityEngine.Object.DestroyImmediate(packageLevel);
            }

            // A save that still holds Contracted's base quota forgets it once QuotaOverhaul owns the quota; with
            // [Quota] Enabled off and QuotaOverhaul gone the same load deletes nothing.
            Patch(AccessTools.Method(rules, "GetSaveName"), nameof(CurrentSaveName));
            Patch(AccessTools.Method(es3, "KeyExists", new[] { typeof(string), typeof(string) }), nameof(KeyExists));
            Patch(AccessTools.Method(es3, "DeleteKey", new[] { typeof(string), typeof(string) }), nameof(RecordDelete));
            Deleted.Clear();
            Call(rules, "EnsureSaveStateLoaded", start);
            bool forgot = Deleted.Count == 1 && Deleted[0] == ("Y4NGZ_QuotaOverhaulBaseQuota", SaveName);
            Chainloader.PluginInfos.Remove(QuotaOverhaulGuid);
            Call(presence, "ResetForTests");
            ConfigEntry<bool> enabled = savedEntry;
            if (enabled == null)
            {
                var scratch = new ConfigFile(Path.Combine(Application.temporaryCachePath, "quota-yield-native.cfg"), false)
                    { SaveOnConfigSet = false };
                enabled = scratch.Bind("Quota", "Enabled", true, "The fixture's [Quota] Enabled.");
                enabledField.SetValue(null, enabled);
            }
            enabled.Value = false;
            Call(rules, "EnsureSaveStateLoaded", start);
            Check(forgot && Deleted.Count == 1, "QuotaYieldForgetsTheSavedBaseQuota");

            // [Quota] Enabled off, QuotaOverhaul absent (the fake entry is removed above): the math and the report are both
            // off, and the quota moves from 500 to 650 between the capture and the settlement, as vanilla's rollover moves it.
            // The QUOTA cell's end reads the live quota, not the one captured.
            WasteDisposalChecks.server = true;
            Call(state, "ClearServerRoundEndReport", Reason);
            object offOwnership = AccessTools.Property(rules, "Ownership").GetValue(null);
            if (Flag(offOwnership, "MathOn") || Flag(offOwnership, "ReportOn") || Flag(offOwnership, "Yielded"))
                throw new Exception("Waste QuotaConfigOffFeedsTheQuotaCellTheLiveQuota: [Quota] Enabled off did not stand both parts down (" + offOwnership + ").");
            time.profitQuota = 500;
            object offOutcome = Activator.CreateInstance(outcomeType);
            Set(offOutcome, "HasContract", false);
            Set(offOutcome, "QuotaBeforeModifiers", 500); Set(offOutcome, "Ownership", offOwnership);
            pending.SetValue(null, offOutcome); hasPending.SetValue(null, true);
            time.profitQuota = 650;
            Call(state, "ApplyEndOfRoundEffects", false);
            Call(state, "ApplyEndOfRoundEffects", false);
            offOutcome = pending.GetValue(null);
            Check((int)Get(offOutcome, "QuotaBeforeModifiers") == 500 && (int)Get(offOutcome, "RevisedQuota") == 650 && time.profitQuota == 650,
                "QuotaConfigOffFeedsTheQuotaCellTheLiveQuota");

            // A client writes the host's revised quota only when the host ran the quota math.
            WasteDisposalChecks.server = false;
            hasPending.SetValue(null, false);
            time.profitQuota = 650;
            Call(state, "ApplyServerRoundEndReport", Report(false, true, 777));
            bool yieldLeftQuota = time.profitQuota == 650;
            Call(state, "ApplyServerRoundEndReport", Report(true, true, 777));
            Check(yieldLeftQuota && time.profitQuota == 777, "ClientWritesOnlyAMathOnHostQuota");

            // The client's report hold on a "-" moon with two dead and no penalty: held while it waits for the host,
            // still held under a yielding host (deaths alone render), released when a math-on host charged nothing.
            Patch(AccessTools.Method(assembly.GetType(Shared + "MoonContractState", true), "IsNoContractLevel", new[] { typeof(SelectableLevel) }),
                nameof(NoContractLevel));
            Type ui = assembly.GetType(Shared + "ContractPerformanceReportUi", true);
            Patch(AccessTools.Method(ui, "BeginPerformanceReportDelay", new[] { typeof(HUDManager), typeof(string), typeof(string) }), nameof(CountBegin));
            Patch(AccessTools.Method(ui, "CancelPerformanceReportDelay", new[] { typeof(HUDManager), typeof(string) }), nameof(CountCancel));
            Patch(AccessTools.Method(ui, "Restore", new[] { typeof(HUDManager) }), nameof(CountRestore));
            hudRoot = new GameObject("QuotaYield HUD");
            hudRoot.SetActive(false);
            HUDManager hud = hudRoot.AddComponent<FixtureHud>();
            if (hud == null)
                throw new Exception("Waste ClientHoldFollowsTheHostVerdict: the fixture HUD could not be attached.");

            begins = cancels = restores = 0;
            CaptureOnClient();
            object captured = pending.GetValue(null);
            bool awaited = (bool)hasPending.GetValue(null) && Equals(Get(captured, "Ownership"), awaitingHost)
                && !(bool)Get(captured, "HasContract") && (string)Get(captured, "DisplayName") == "-";
            Call(state, "BeginPerformanceReportDelayIfNeeded", hud, Reason);
            bool heldWhileWaiting = begins == 1;
            HostReportArrives(Report(false, true, 500));
            Call(state, "BeginPerformanceReportDelayIfNeeded", hud, Reason);
            Check(awaited && heldWhileWaiting && begins == 2 && Equals(Get(pending.GetValue(null), "Ownership"), Ownership(false, true)),
                "ClientHoldFollowsTheHostVerdict");

            begins = cancels = restores = 0;
            CaptureOnClient();
            Call(state, "BeginPerformanceReportDelayIfNeeded", hud, Reason);
            heldWhileWaiting = begins == 1;
            HostReportArrives(Report(true, true, 500));
            Call(state, "BeginPerformanceReportDelayIfNeeded", hud, Reason);
            bool notHeldAgain = begins == 1;
            AccessTools.Method(state, "TryApplyToPerformanceReport").Invoke(null, new object[] { hud, null });
            Check(heldWhileWaiting && notHeldAgain && cancels == 1 && restores == 1 && !(bool)hasPending.GetValue(null),
                "ClientHoldIsReleasedWhenAMathOnHostSkipsTheReport");
        }
        finally
        {
            if (hadPlugin)
                Chainloader.PluginInfos[QuotaOverhaulGuid] = savedPlugin;
            else
                Chainloader.PluginInfos.Remove(QuotaOverhaulGuid);
            Call(presence, "ResetForTests");
            Call(logGate, "ResetForTests");
            source.LogEvent -= OnLog;
            logField.SetValue(null, savedLog);
            if (savedEntry != null)
                savedEntry.Value = savedEnabled;
            enabledField.SetValue(null, savedEntry);
            for (int i = 0; i < stateFields.Length; i++)
                stateFields[i].SetValue(null, savedState[i]);
            for (int i = 0; i < ruleFields.Length; i++)
                ruleFields[i].SetValue(null, savedRules[i]);
            WasteDisposalChecks.server = savedServer;
            time.profitQuota = savedQuota;
            if (hudRoot != null)
                UnityEngine.Object.DestroyImmediate(hudRoot);
            foreach (var (original, prefix) in patched)
                harmony.Unpatch(original, prefix);
        }
    }
}
