using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Focused -Check ReportUnfilled, and part of All. Contracted's real MoonContractRoundEndState settles a round-end
// outcome whose performance report never filled in: SettleReportLeftPending (the ship is ready to land again),
// SettleUnfilledReport, DiscardStaleRoundEndState and the report retry's give-up path run unchanged on a hand-built
// pending outcome, and every Warning and Info is read from the ManualLogSource Contracted logs through. One row
// runs Core's real ShipReadyToLand round event (with the LogGate.ClearRound subscriber CorePlugin registers) before
// the backstop, with no gate re-arm between rounds; another seeds a StartOfRound whose level has no day clock.
// The other rows re-arm the Core round log gate and null the report retry fields before each row. When the rows end,
// every static they change is back: the pending outcome and its serial, the report retry fields, the
// unsent round-end payload, its retry clock and the side-objective snapshot, the staged report, the StartOfRound
// singleton, the Core round event subscribers and Contracted's own log source. No row publishes a report or opens the
// report window or the HUD hold, so the report-UI statics those calls reach keep the values they had.
public static class UnfilledReportChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";
    private const string Prefix = "[MoonContracts.Report] Performance report not filled in for";
    private const string InfoPrefix = "[MoonContracts.Report] ";
    private const string NoDayClock = "this moon shows no end-of-round report";
    private const string Discarded = "Discarding an unrendered round-end outcome";
    private const string ScreenClosed = "the end-of-round screen closed before the report was filled in";
    private const string CoreOwner = "com.y4ngz.core";
    private const string ClearRoundLabel = "LogGate.ClearRound";

    private static readonly List<string> Warnings = new List<string>();
    private static readonly List<string> Infos = new List<string>();
    private static readonly List<string> Failed = new List<string>();

    private static Type state;
    private static Type outcomeType;
    private static Type gateType;
    private static Assembly core;

    private static void OnLog(object sender, LogEventArgs args)
    {
        string text = args.Data == null ? "" : args.Data.ToString();
        if (args.Level == LogLevel.Warning) Warnings.Add(text);
        else if (args.Level == LogLevel.Info) Infos.Add(text);
    }

    // One row on its own clean state (Begin, then the row's own pending outcome). A false result or a throw logs
    // FAIL with what the log source heard and the run goes on; Run throws once, naming every failed row, at the end.
    private static void Row(string row, Func<bool> body)
    {
        Begin();
        string failure = null;
        try
        {
            if (!body()) failure = "assertion false";
        }
        catch (Exception ex)
        {
            failure = "threw " + ex;
        }
        if (failure == null) { Debug.Log("PASS ReportUnfilled " + row); return; }
        Failed.Add(row);
        Debug.Log("FAIL ReportUnfilled " + row + ": " + failure + " | warnings: [" + string.Join(" || ", Warnings)
            + "] | infos: [" + string.Join(" || ", Infos) + "] | hasPending=" + HasPending);
    }

    private const float ProbeClipSeconds = 2f;

    private static string F1(float value) => value.ToString("F1", CultureInfo.InvariantCulture);
    private static string F4(float value) => value.ToString("F4", CultureInfo.InvariantCulture);

    // One Report Speed clip-probe row on a fresh probe Animator (BuildClipProbe): body steps it, appends what it reads to
    // the line and throws on a failed assertion. It needs no round state, so it runs outside Row, and a failure joins
    // Failed, printing the line so far, without hiding any other row.
    private static void ClipProbeRow(string row, Action<Animator, AnimationClip, StringBuilder> body)
    {
        var clip = new AnimationClip { name = "S6ProbeClip" };
        var controller = new UnityEditor.Animations.AnimatorController { name = "S6ProbeController" };
        var host = new GameObject("S6ProbeAnimator");
        var line = new StringBuilder();
        string failure = null;
        try
        {
            body(BuildClipProbe(clip, controller, host), clip, line);
        }
        catch (Exception ex)
        {
            failure = "threw " + ex;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(controller);
            UnityEngine.Object.DestroyImmediate(clip);
        }
        if (failure == null) { Debug.Log("PASS ReportUnfilled " + row + ": " + line); return; }
        Failed.Add(row);
        Debug.Log("FAIL ReportUnfilled " + row + ": " + failure + " | partial: " + line);
    }

    // A one-state controller (state S6Probe, speed 1) over a 2 s linear clip, on a new Animator on host.
    private static Animator BuildClipProbe(AnimationClip clip, UnityEditor.Animations.AnimatorController controller, GameObject host)
    {
        clip.legacy = false;
        UnityEditor.AnimationUtility.SetEditorCurve(clip, UnityEditor.EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalPosition.x"),
            AnimationCurve.Linear(0f, 0f, ProbeClipSeconds, 1f));
        if (Mathf.Abs(clip.length - ProbeClipSeconds) > 1e-4f) throw new Exception("clip.length " + clip.length + " is not " + ProbeClipSeconds);
        controller.AddLayer("Base Layer");
        UnityEditor.Animations.AnimatorState probe = controller.layers[0].stateMachine.AddState("S6Probe");
        probe.speed = 1f;
        probe.motion = clip;
        controller.layers[0].stateMachine.defaultState = probe;
        var animator = host.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.Rebind();
        return animator;
    }

    // The Report Speed clip-clock measurement (regression row for AnimatorStateInfo.length under Animator.speed): the
    // probe is stepped by hand one real second at speeds 1, 0.8, 0.5 and 0, and the row prints what Unity reports
    // (length, normalizedTime, their product, the clip's own length product, state speed and speedMultiplier). It
    // asserts that the state is the probe and that normalizedTime scaled with the speed, and at 1, 0.8 and 0.5 that
    // length is the clip's length over the speed and normalizedTime times length the real second stepped. At speed 0
    // the row asserts the state name and normalizedTime (0) and only prints length (Infinity) and their product. After
    // the speed-1 second it also prints the length read once the speed is set to 0.8, before any Update.
    private static void RunS6n1() => ClipProbeRow("S6n1", (animator, clip, line) =>
    {
        float baseNormalized = 0f;
        line.Append("L=").Append(F4(clip.length));
        foreach (float speed in new[] { 1f, 0.8f, 0.5f, 0f })
        {
            animator.speed = speed;
            animator.Play("S6Probe", 0, 0f);
            animator.Update(0f);
            for (int step = 0; step < 4; step++) animator.Update(0.25f);
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            float stepped = info.normalizedTime * info.length;
            line.Append(" | speed=").Append(F1(speed))
                .Append(": length=").Append(F4(info.length)).Append(", nt=").Append(F4(info.normalizedTime))
                .Append(", nt*length=").Append(F4(stepped))
                .Append(", nt*clipLength=").Append(F4(info.normalizedTime * clip.length))
                .Append(", state.speed=").Append(F4(info.speed)).Append(", speedMultiplier=").Append(F4(info.speedMultiplier));
            if (!info.IsName("S6Probe")) throw new Exception("speed " + speed + ": the current state is not S6Probe");
            if (speed == 1f) baseNormalized = info.normalizedTime;
            if (!(Mathf.Abs(info.normalizedTime - speed * baseNormalized) <= 1e-3f))
                throw new Exception("speed " + speed + ": normalizedTime " + info.normalizedTime + " is not " + speed + " * " + baseNormalized);
            if (speed == 0f)
                continue;
            if (!(Mathf.Abs(info.length - clip.length / speed) <= 1e-3f))
                throw new Exception("speed " + speed + ": length " + info.length + " is not clip.length / speed " + clip.length / speed);
            if (!(Mathf.Abs(stepped - 1f) <= 1e-3f))
                throw new Exception("speed " + speed + ": normalizedTime * length " + stepped + " is not the 1 s stepped");
            if (speed == 1f)
            {
                animator.speed = 0.8f;
                line.Append(", speedChangeNoUpdate length=").Append(F4(animator.GetCurrentAnimatorStateInfo(0).length));
            }
        }
    });

    // The report clock's reading of the endgame animator, ContractPerformanceReportUi.TryStockClipSeconds, on the probe:
    // at speeds 1 and 0.8 it is read after Play and Update(0), then after each of four Update(0.25) steps. Each step must
    // add 0.25 * speed clip seconds and the real second must end at speed clip seconds, and at 1 every reading must be
    // normalizedTime * length bit for bit. At speed 0 (length Infinity) it must return false.
    private static void RunS6n2(Assembly assembly) => ClipProbeRow("S6n2", (animator, clip, line) =>
    {
        MethodInfo stockClip = assembly.GetType(Shared + "ContractPerformanceReportUi", true)
            .GetMethod("TryStockClipSeconds", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException("ContractPerformanceReportUi", "TryStockClipSeconds");
        bool Read(out float seconds, out float product)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            object[] args = { info.normalizedTime, info.length, animator.speed, 0f };
            bool readable = (bool)stockClip.Invoke(null, args);
            seconds = (float)args[3];
            product = (float)(info.normalizedTime * info.length);
            return readable;
        }
        foreach (float speed in new[] { 1f, 0.8f })
        {
            animator.speed = speed;
            animator.Play("S6Probe", 0, 0f);
            animator.Update(0f);
            var seconds = new float[5];
            bool readable = true, exact = true, steady = true;
            for (int step = 0; step <= 4; step++)
            {
                if (step > 0) animator.Update(0.25f);
                readable &= Read(out seconds[step], out float product);
                exact &= seconds[step] == product;
            }
            var advances = new string[4];
            for (int step = 0; step < 4; step++)
            {
                float advance = seconds[step + 1] - seconds[step];
                advances[step] = F4(advance);
                steady &= Mathf.Abs(advance - 0.25f * speed) <= 1e-3f;
            }
            if (line.Length > 0) line.Append(" | ");
            line.Append("speed=").Append(F1(speed)).Append(": clip after 1.0 s=").Append(F4(seconds[4]))
                .Append(", per 0.25 s=").Append(string.Join("/", advances));
            if (!readable) throw new Exception("speed " + speed + ": TryStockClipSeconds returned false");
            if (!steady) throw new Exception("speed " + speed + ": a 0.25 s step did not add " + 0.25f * speed + " clip s");
            if (!(Mathf.Abs(seconds[4] - speed) <= 1e-3f))
                throw new Exception("speed " + speed + ": one real second read " + seconds[4] + " clip s, not " + speed);
            if (speed == 1f && !exact) throw new Exception("speed 1: a reading is not normalizedTime * length bit for bit");
        }
        animator.speed = 0f;
        animator.Play("S6Probe", 0, 0f);
        animator.Update(0f);
        for (int step = 0; step < 4; step++) animator.Update(0.25f);
        bool readableAtZero = Read(out _, out _);
        line.Append(" | speed=0: readable=").Append(readableAtZero);
        if (readableAtZero) throw new Exception("speed 0: TryStockClipSeconds returned true");
    });

    private static object Call(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
    private static bool HasPending => (bool)AccessTools.Field(state, "_hasPending").GetValue(null);
    private static object Pending => AccessTools.Field(state, "_pending").GetValue(null);
    private static object Field(object boxed, string name) => AccessTools.Field(outcomeType, name).GetValue(boxed);

    // Every static of MoonContractRoundEndState a row changes, besides the serial (Run saves it on its own, for a build
    // that lacks it): the pending outcome, the report retry, the unsent round-end payload and its retry clock, the
    // side-objective snapshot DiscardStaleRoundEndState clears, and the staged report AbandonPerformanceReport clears.
    private static readonly string[] RestoredStatics =
    {
        "_pending", "_hasPending", "_performanceReportApplyCoroutine", "_performanceReportApplyHost",
        "_roundEndReportPayload", "_hasRoundEndReportPayload", "_nextRoundEndBroadcastRetryAt", "_roundEndBroadcastGiveUpAt",
        "_hasSideObjectiveSnapshot", "_sideObjectivesAvailable", "_sideObjectivesCompleted", "_stagedReport",
    };

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    // A new round: the gate's Round keys are spent again, nothing is recorded, and no report retry runs.
    private static void Begin()
    {
        AccessTools.Method(gateType, "ClearRound").Invoke(null, null);
        AccessTools.Field(state, "_performanceReportApplyCoroutine").SetValue(null, null);
        AccessTools.Field(state, "_performanceReportApplyHost").SetValue(null, null);
        Warnings.Clear();
        Infos.Clear();
    }

    private static void SetPending(bool hasContract, string displayName, int quotaBefore, int revisedQuota)
    {
        object outcome = Activator.CreateInstance(outcomeType);
        AccessTools.Field(outcomeType, "HasContract").SetValue(outcome, hasContract);
        if (hasContract)
            AccessTools.Field(outcomeType, "Type").SetValue(outcome,
                Enum.Parse(AccessTools.Field(outcomeType, "Type").FieldType, "WasteDisposal"));
        AccessTools.Field(outcomeType, "DisplayName").SetValue(outcome, displayName);
        AccessTools.Field(outcomeType, "QuotaBeforeModifiers").SetValue(outcome, quotaBefore);
        AccessTools.Field(outcomeType, "RevisedQuota").SetValue(outcome, revisedQuota);
        // A real capture bumps the outcome's serial; the setter does the same when it exists.
        MethodInfo capture = AccessTools.Method(state, "SetPendingOutcome", new[] { outcomeType });
        if (capture != null)
        {
            capture.Invoke(null, new[] { outcome });
            return;
        }
        AccessTools.Field(state, "_pending").SetValue(null, outcome);
        AccessTools.Field(state, "_hasPending").SetValue(null, true);
    }

    private static int UnfilledWarnings() => Warnings.Count(line => line.StartsWith(Prefix, StringComparison.Ordinal));
    private static List<string> UnfilledLines() => Warnings.Where(line => line.StartsWith(Prefix, StringComparison.Ordinal)).ToList();
    private static int NoDayClockInfos() =>
        Infos.Count(line => line.StartsWith(InfoPrefix, StringComparison.Ordinal) && line.Contains(NoDayClock));

    // True when Core's round log gate hands out a key it had not spent this round.
    private static bool GateOnce() => (bool)AccessTools.Method(gateType, "Once")
        .Invoke(null, new object[] { "UnfilledReportChecks.probe", Enum.ToObject(core.GetType("Y4NGZCore.Diagnostics.LogScope", true), 0) });

    // Core's ShipReadyToLand round event, as the game raises it from StartOfRound.SetShipReadyToLand's postfix, with
    // the LogGate.ClearRound subscriber CorePlugin registers. A subscriber this method added is removed again.
    private static void RaiseCoreShipReadyToLand()
    {
        Type events = core.GetType("Y4NGZCore.Lifecycle.RoundEvents", true);
        Type moment = core.GetType("Y4NGZCore.Lifecycle.RoundEvent", true);
        object shipReadyToLand = Enum.Parse(moment, "ShipReadyToLand");
        FieldInfo latch = AccessTools.Field(events, "_endOfGameRaised");
        object latchBefore = latch.GetValue(null);
        var clearRound = (Action)Delegate.CreateDelegate(typeof(Action), AccessTools.Method(gateType, "ClearRound"));
        bool registered = (bool)AccessTools.Method(events, "Subscribe")
            .Invoke(null, new object[] { shipReadyToLand, CoreOwner, int.MinValue, ClearRoundLabel, clearRound });
        try
        {
            GateOnce();
            AccessTools.Method(events, "Raise").Invoke(null, new[] { shipReadyToLand });
            if (!GateOnce())
                throw new Exception("ReportUnfilled Core's ShipReadyToLand event did not re-arm the round log gate");
        }
        finally
        {
            if (registered)
            {
                var subscribers = (IList)AccessTools.Field(events, "_subscribers").GetValue(null);
                for (int i = subscribers.Count - 1; i >= 0; i--)
                {
                    object subscriber = subscribers[i];
                    Type subscriberType = subscriber.GetType();
                    if (Equals(AccessTools.Field(subscriberType, "Moment").GetValue(subscriber), shipReadyToLand)
                        && (string)AccessTools.Field(subscriberType, "Owner").GetValue(subscriber) == CoreOwner
                        && (string)AccessTools.Field(subscriberType, "Label").GetValue(subscriber) == ClearRoundLabel)
                    {
                        subscribers.RemoveAt(i);
                        break;
                    }
                }
            }
            latch.SetValue(null, latchBefore);
        }
    }

    // The real report retry on a HUD that is gone: hud is null, so its first frame ends the loop and its finally
    // settles the outcome, as it does when the end-of-round screen closes under it.
    private static void RunRetryOnClosedScreen()
    {
        var retry = (IEnumerator)Call("ApplyToPerformanceReportWhenReady", new object[] { null });
        int moves = 0;
        try
        {
            while (retry.MoveNext())
                if (++moves > 4) throw new Exception("the retry kept yielding on a null HUD");
        }
        catch (Exception ex)
        {
            throw new Exception("ReportUnfilled retry give-up threw at MoveNext #" + (moves + 1) + ": " + ex);
        }
    }

    public static void Run(Assembly assembly)
    {
        state = assembly.GetType(Shared + "MoonContractRoundEndState", true);
        outcomeType = state.GetNestedType("Outcome", BindingFlags.NonPublic);
        core = Assembly.Load("Y4NGZCore");
        gateType = core.GetType("Y4NGZCore.Diagnostics.LogGate", true);
        Type bootstrap = assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true);
        FieldInfo logField = AccessTools.Field(bootstrap, "Log");
        FieldInfo[] restoredFields = RestoredStatics
            .Select(name => AccessTools.Field(state, name) ?? throw new MissingFieldException(state.Name, name)).ToArray();
        object[] savedStatics = restoredFields.Select(field => field.GetValue(null)).ToArray();
        var saved = (ManualLogSource)logField.GetValue(null);
        // A field and a setter a capture-aware build has; the start head has neither.
        FieldInfo serialField = AccessTools.Field(state, "_outcomeSerial");
        object savedSerial = serialField?.GetValue(null);
        var source = new ManualLogSource("UnfilledReportChecks");
        source.LogEvent += OnLog;
        logField.SetValue(null, source);
        Failed.Clear();
        RunS6n1();
        RunS6n2(assembly);
        try
        {
            Row("ContractOutcomeLeftPendingIsClearedWhenNoReportRetryRuns", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                Call("SettleReportLeftPending");
                return !HasPending && Pending.Equals(Activator.CreateInstance(outcomeType));
            });
            Row("ClearedContractOutcomeWarnsOnceNamingTheMissingReportRequest", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                Call("SettleReportLeftPending");
                return UnfilledWarnings() == 1 && Warnings[0].Contains("the game never asked for the report")
                    && Warnings[0].Contains("Waste Disposal");
            });
            Row("RoundStartDiscardsNothingAfterTheOutcomeWasCleared", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                Call("SettleReportLeftPending");
                Warnings.Clear();
                Call("DiscardStaleRoundEndState", "round start");
                return !Warnings.Any(line => line.Contains(Discarded));
            });
            Row("SecondSettleOfOneOutcomeLogsNoSecondWarning", () =>
            {
                SetPending(false, null, 500, 450);
                object outcome = Pending;
                Call("SettleUnfilledReport", "x");
                bool cleared = !HasPending;
                // The same outcome pending again with no new capture keeps its serial, so only its gate key can hold the second Warning back.
                AccessTools.Field(state, "_pending").SetValue(null, outcome);
                AccessTools.Field(state, "_hasPending").SetValue(null, true);
                Call("SettleUnfilledReport", "x");
                return cleared && UnfilledWarnings() == 1 && Warnings.Count == 1 && !HasPending;
            });
            // Core re-arms the round gate in its own SetShipReadyToLand postfix before Contracted's postfix settles
            // the outcome, so nothing here clears the gate between the backstop and the next round's retry.
            Row("WarningOfOneRoundNeverSpendsTheNextRoundsGateKey", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                RaiseCoreShipReadyToLand();
                Call("SettleReportLeftPending");
                bool backstopWarned = UnfilledWarnings() == 1 && !HasPending && Warnings[0].Contains("Waste Disposal");
                SetPending(true, "Shadow Raid", 600, 540);
                RunRetryOnClosedScreen();
                List<string> lines = UnfilledLines();
                return backstopWarned && lines.Count == 2 && lines[1].Contains("Shadow Raid") && lines[1].Contains(ScreenClosed)
                    && !HasPending;
            });
            // A moon whose level has no day clock never opens the end-of-round screen: an Info, not a Warning.
            Row("MoonWithoutDayClockLogsOneInfoAndNoWarningAndNoSecondInfoInTheRound", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                object outcome = Pending;
                StartOfRound savedRound = StartOfRound.Instance;
                var roundHost = new GameObject("UnfilledReportNoClockRound");
                roundHost.SetActive(false);
                var level = ScriptableObject.CreateInstance<SelectableLevel>();
                try
                {
                    var round = roundHost.AddComponent<FixtureRound>();
                    level.PlanetName = "Fixture Moon";
                    level.planetHasTime = false;
                    round.currentLevel = level;
                    Singleton(typeof(StartOfRound), round);
                    Call("SettleReportLeftPending");
                    bool firstOk = Warnings.Count == 0 && NoDayClockInfos() == 1 && !HasPending
                        && Pending.Equals(Activator.CreateInstance(outcomeType));
                    // The same outcome pending again with no new capture keeps its serial, so only its gate key can hold the second Info back.
                    AccessTools.Field(state, "_pending").SetValue(null, outcome);
                    AccessTools.Field(state, "_hasPending").SetValue(null, true);
                    Call("SettleReportLeftPending");
                    return firstOk && Warnings.Count == 0 && NoDayClockInfos() == 1 && !HasPending;
                }
                finally
                {
                    Singleton(typeof(StartOfRound), savedRound);
                    UnityEngine.Object.DestroyImmediate(roundHost);
                    UnityEngine.Object.DestroyImmediate(level);
                }
            });
            Row("UnchangedQuotaWithoutContractIsLeftPendingAndSilent", () =>
            {
                SetPending(false, null, 500, 500);
                Call("SettleReportLeftPending");
                object untouched = Pending;
                return HasPending && Warnings.Count == 0 && (int)Field(untouched, "QuotaBeforeModifiers") == 500
                    && (int)Field(untouched, "RevisedQuota") == 500;
            });
            Row("UnchangedQuotaWithoutContractReachesTheQuotaRuleAndStaysSilent", () =>
            {
                SetPending(false, null, 500, 500);
                Call("SettleUnfilledReport", "x");
                return !HasPending && Warnings.Count == 0 && Infos.Count == 0;
            });
            Row("ChangedQuotaWithoutContractWarnsOnceAcrossTheRoundAndTheNextRoundStart", () =>
            {
                SetPending(false, null, 500, 450);
                Call("SettleUnfilledReport", "x");
                bool settled = UnfilledWarnings() == 1 && Warnings[0].Contains("a round without a contract") && !HasPending;
                Call("DiscardStaleRoundEndState", "round start");
                return settled && Warnings.Count == 1 && !HasPending;
            });
            Row("RetryGivingUpOnAClosedScreenWarnsOnceAndClearsTheOutcome", () =>
            {
                SetPending(true, "Waste Disposal", 500, 450);
                RunRetryOnClosedScreen();
                return UnfilledWarnings() == 1 && Warnings.Count == 1 && Warnings[0].Contains(ScreenClosed)
                    && Warnings[0].Contains("Waste Disposal") && !HasPending;
            });
            UnfilledNoContractChecks.Run(state, outcomeType, Row, RunRetryOnClosedScreen);
            if (Failed.Count > 0)
                throw new Exception("ReportUnfilled " + Failed.Count + " row(s) failed: " + string.Join(", ", Failed));
        }
        finally
        {
            for (int i = 0; i < restoredFields.Length; i++)
                restoredFields[i].SetValue(null, savedStatics[i]);
            serialField?.SetValue(null, savedSerial);
            AccessTools.Method(gateType, "ClearRound").Invoke(null, null);
            source.LogEvent -= OnLog;
            logField.SetValue(null, saved);
            source.Dispose();
            Warnings.Clear();
            Infos.Clear();
        }
    }
}
