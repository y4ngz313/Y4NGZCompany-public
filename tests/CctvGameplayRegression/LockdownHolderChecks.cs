using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Checks;

// The lockdown gates are shared by the CCTV security alarm, the lockdown drill and the Containment
// Breach contract, and Core's LockdownGates only closes and opens them. Who may open them is
// decided by the real MainframeProtocolDirector, compiled here unchanged against recording stubs of
// everything it calls (Unity time, config, the alarm, the contract bridge, the light pulse and Core's
// gates, which follow Core's rules: Begin is a no-op while active, the slam plays once per lockdown,
// End always opens).
internal static class LockdownHolderChecks
{
    internal static void Run()
    {
        var trees = new List<SyntaxTree> { CSharpSyntaxTree.ParseText(Stubs, path: "LockdownHolderStubs") };
        foreach (string resource in typeof(LockdownHolderChecks).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("LockdownHolderFixture/", StringComparison.Ordinal)))
        {
            using Stream stream = typeof(LockdownHolderChecks).Assembly.GetManifestResourceStream(resource);
            using var reader = new StreamReader(stream);
            trees.Add(CSharpSyntaxTree.ParseText(reader.ReadToEnd(), path: resource));
        }
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("LockdownHolderFixture", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
            throw new InvalidOperationException("Lockdown holder fixture compile failure (not behavioral red):\n" +
                string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        var context = new AssemblyLoadContext("Lockdown holders", isCollectible: true);
        try
        {
            var rig = new Rig(context.LoadFromStream(image).GetType("Harness", true));
            AlarmRisingEdgeClosesOnce(rig);
            AlarmFallingEdgeOpens(rig);
            AlarmEndWhileBreachHoldsKeeps(rig);
            GatesOpenedMidAlarmReclose(rig);
            DrillEndWhileAlarmEngagedKeeps(rig);
            DrillEndWhileBreachHoldsKeeps(rig);
            SecurityDisableOpensUnlessBreachHolds(rig);
            ResetRoundEnds(rig);
            AlarmEndDuringDrillKeeps(rig);
            DrillStartWhileAlarmEngaged(rig);
            SecurityDisableEndsDrillEvent(rig);
            AlarmOptionOffClosesNothing(rig);
        }
        finally { context.Unload(); }
    }

    private static void Pass(string row) => Console.WriteLine("PASS lockdown holder: " + row);

    private static void AlarmRisingEdgeClosesOnce(Rig rig)
    {
        const string row = "alarm rising edge closes the gates once";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        Check(rig.Calls == "Prepare,Begin,PlaySlam",
            $"{row}: the alarm's first tick must prepare, close and slam, in that order, got: {rig.Calls}");
        Check(rig.GatesActive && rig.LogCount("ALARM_LOCKDOWN engaged") == 1 && rig.LogCount("re-engaged") == 0,
            $"{row}: the gates must be closed and one 'ALARM_LOCKDOWN engaged' line logged, got: {rig.Log}");

        rig.Tick();
        Check(rig.Calls == "Prepare,Begin,PlaySlam" && rig.LogCount("ALARM_LOCKDOWN") == 1,
            $"{row}: a second tick with the alarm still on must record nothing more, got calls: {rig.Calls}, log: {rig.Log}");
        Pass(row);
    }

    private static void AlarmFallingEdgeOpens(Rig rig)
    {
        const string row = "alarm falling edge opens the gates when no other holder is live";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: the end of the alarm must open the gates once, got: {rig.Calls} (active={rig.GatesActive})");
        Check(rig.LogCount("ALARM_LOCKDOWN released") == 1, $"{row}: the release must be logged once, got: {rig.Log}");

        rig.Tick();
        Check(rig.Calls == "End", $"{row}: a tick after the release must record nothing more, got: {rig.Calls}");
        Pass(row);
    }

    private static void AlarmEndWhileBreachHoldsKeeps(Rig rig)
    {
        const string row = "alarm end keeps the gates while a Containment Breach holds them";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        rig.SetBreachHeld(true);
        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "" && rig.GatesActive,
            $"{row}: the alarm ending during a breach hold must not open the gates, got: {rig.Calls} (active={rig.GatesActive})");
        Check(rig.LogCount("released") == 0, $"{row}: no release may be logged while the breach holds, got: {rig.Log}");

        rig.Tick();
        Check(rig.Calls == "" && rig.GatesActive,
            $"{row}: a later tick must not open them either, got: {rig.Calls} (active={rig.GatesActive})");
        Pass(row);
    }

    private static void GatesOpenedMidAlarmReclose(Rig rig)
    {
        const string row = "gates opened mid-alarm by another holder close again";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.OpenElsewhere();
        rig.ClearCalls();
        rig.Tick();
        Check(rig.Calls == "Prepare,Begin,PlaySlam" && rig.GatesActive && rig.Slams == 2,
            $"{row}: the next tick must prepare, close and slam again, got: {rig.Calls} (active={rig.GatesActive}, slams={rig.Slams})");
        Check(rig.LogCount("ALARM_LOCKDOWN re-engaged") == 1, $"{row}: the log must say 're-engaged', got: {rig.Log}");
        Pass(row);
    }

    private static void DrillEndWhileAlarmEngagedKeeps(Rig rig)
    {
        const string row = "drill end keeps the gates while the alarm is engaged";
        rig.Reset();
        Check(rig.BeginDrill(), $"{row}: the drill must begin.");
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        Check(rig.EndDrill(), $"{row}: the drill must end.");
        Check(rig.Calls == "" && rig.GatesActive,
            $"{row}: the drill ending under an engaged alarm must not open the gates, got: {rig.Calls} (active={rig.GatesActive})");

        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: the alarm ending after the drill must open the gates, got: {rig.Calls} (active={rig.GatesActive})");
        Pass(row);
    }

    private static void DrillEndWhileBreachHoldsKeeps(Rig rig)
    {
        const string row = "drill end keeps the gates while a Containment Breach holds them";
        rig.Reset();
        rig.BeginDrill();
        rig.SetBreachHeld(true);
        rig.ClearCalls();
        Check(rig.EndDrill(), $"{row}: the drill must end.");
        Check(rig.Calls == "" && rig.GatesActive,
            $"{row}: the drill ending during a breach hold must not open the gates, got: {rig.Calls} (active={rig.GatesActive})");

        rig.Reset();
        rig.BeginDrill();
        rig.ClearCalls();
        rig.EndDrill();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: with no other holder the drill's end must open the gates, got: {rig.Calls} (active={rig.GatesActive})");
        Pass(row);
    }

    private static void SecurityDisableOpensUnlessBreachHolds(Rig rig)
    {
        const string row = "security disable during an alarm opens the gates unless a breach holds them";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        rig.CancelForSecurityDisable();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: with no breach hold the gates must open, got: {rig.Calls} (active={rig.GatesActive})");
        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "End", $"{row}: the cancelled alarm must not release again, got: {rig.Calls}");

        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.SetBreachHeld(true);
        rig.ClearCalls();
        rig.CancelForSecurityDisable();
        Check(rig.Calls == "" && rig.GatesActive,
            $"{row}: with a breach hold the gates must stay closed, got: {rig.Calls} (active={rig.GatesActive})");
        Pass(row);
    }

    private static void ResetRoundEnds(Rig rig)
    {
        const string row = "ResetRound ends the lockdown and forgets the alarm";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.BeginDrill();
        rig.ClearCalls();
        rig.ResetRound();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: the round reset must call LockdownGates.End, got: {rig.Calls} (active={rig.GatesActive})");
        Check(!rig.ProtocolAlarmVisualActive, $"{row}: the drill's alarm look must end with the round.");

        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "End", $"{row}: the alarm engaged before the reset must not release a second time, got: {rig.Calls}");
        Pass(row);
    }

    private static void AlarmEndDuringDrillKeeps(Rig rig)
    {
        const string row = "alarm end keeps the gates while the drill is running";
        rig.Reset();
        rig.BeginDrill();
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        rig.SetAlarm(false);
        rig.Tick();
        Check(rig.Calls == "" && rig.GatesActive && rig.LogCount("released") == 0,
            $"{row}: the alarm ending during a drill must leave the gates closed, got: {rig.Calls} (active={rig.GatesActive}, log={rig.Log})");

        rig.EndDrill();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: the drill's own end must then open them, got: {rig.Calls} (active={rig.GatesActive})");
        Pass(row);
    }

    private static void DrillStartWhileAlarmEngaged(Rig rig)
    {
        const string row = "a drill starting under an engaged alarm shares the closed gates";
        rig.Reset();
        rig.SetAlarm(true);
        rig.Tick();
        rig.ClearCalls();
        Check(rig.BeginDrill(), $"{row}: the drill must begin.");
        Check(rig.GatesActive && rig.Slams == 1 && !rig.Calls.Contains("End"),
            $"{row}: the gates must stay closed with the one slam and no opening, got: {rig.Calls} (active={rig.GatesActive}, slams={rig.Slams})");
        Pass(row);
    }

    private static void SecurityDisableEndsDrillEvent(Rig rig)
    {
        const string row = "security disable ends the drill's active event";
        rig.Reset();
        rig.SetTime(1f);
        rig.BeginDrill();
        Check(rig.ProtocolAlarmVisualActive, $"{row}: the drill must show the alarm look inside its window.");
        rig.ClearCalls();
        rig.CancelForSecurityDisable();
        Check(rig.Calls == "End" && !rig.GatesActive,
            $"{row}: the drill's gates must open, got: {rig.Calls} (active={rig.GatesActive})");
        Check(!rig.ProtocolAlarmVisualActive,
            $"{row}: the alarm look must end although the drill's window (10 s) has not elapsed.");
        Check(rig.PulseCalls.EndsWith("Restore", StringComparison.Ordinal),
            $"{row}: the light pulse must be restored, got: {rig.PulseCalls}");
        Check(!rig.EndDrill(), $"{row}: the drill must no longer be an active event to end.");
        Pass(row);
    }

    private static void AlarmOptionOffClosesNothing(Rig rig)
    {
        const string row = "alarm gate option off or security off records no gate call";
        rig.Reset();
        rig.SetGatesOption(false);
        rig.SetAlarm(true);
        rig.Tick();
        Check(rig.Calls == "" && !rig.GatesActive && rig.LogCount("ALARM_LOCKDOWN") == 0,
            $"{row}: with 'Close Lockdown Gates During Alarms' off the alarm must not touch the gates, got: {rig.Calls} (log={rig.Log})");

        rig.Reset();
        rig.SetSecurityEnabled(false);
        rig.SetAlarm(true);
        rig.Tick();
        Check(rig.Calls == "" && !rig.GatesActive,
            $"{row}: with security off the alarm must not touch the gates, got: {rig.Calls}");
        Pass(row);
    }

    // Reflection wrapper over the fixture's public Harness (the director and the stubs are internal).
    private sealed class Rig
    {
        private readonly Type _harness;

        internal Rig(Type harness) { _harness = harness; }

        private object Invoke(string name, params object[] args) => _harness.GetMethod(name).Invoke(null, args);

        internal void Reset() => Invoke("Reset");
        internal void ClearCalls() => Invoke("ClearCalls");
        internal void SetTime(float seconds) => Invoke("SetTime", seconds);
        internal void SetAlarm(bool on) => Invoke("SetAlarm", on);
        internal void SetBreachHeld(bool held) => Invoke("SetBreachHeld", held);
        internal void SetGatesOption(bool on) => Invoke("SetGatesOption", on);
        internal void SetSecurityEnabled(bool on) => Invoke("SetSecurityEnabled", on);
        internal void OpenElsewhere() => Invoke("OpenElsewhere");
        internal void Tick() => Invoke("Tick");
        internal void CancelForSecurityDisable() => Invoke("CancelForSecurityDisable");
        internal void ResetRound() => Invoke("ResetRound");
        internal bool BeginDrill() => (bool)Invoke("BeginDrill");
        internal bool EndDrill() => (bool)Invoke("EndDrill");
        internal bool ProtocolAlarmVisualActive => (bool)Invoke("ProtocolAlarmVisualActive");
        internal bool GatesActive => (bool)Invoke("GatesActive");
        internal int Slams => (int)Invoke("Slams");
        internal string Calls => (string)Invoke("Calls");
        internal string PulseCalls => (string)Invoke("PulseCalls");
        internal string Log => (string)Invoke("Log");
        internal int LogCount(string fragment) => (int)Invoke("LogCount", fragment);
    }

    private const string Stubs = """
using System;
using System.Collections.Generic;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Facility.Lockdown;
using Y4NGZCompany.Facility.Security;

namespace UnityEngine
{
    internal static class Time
    {
        internal static float unscaledTime { get; set; }
    }

    internal static class Mathf
    {
        internal static float Max(float a, float b) => a > b ? a : b;
    }
}

internal sealed class HUDManager
{
    internal static HUDManager Instance;
    internal void DisplayTip(string header, string body, bool warning, bool useSave, string prefsKey) { }
}

namespace Y4NGZCompany.Bootstrap
{
    internal sealed class FakeEntry { internal bool Value = true; }

    internal sealed class LethalCCTVConfig { internal FakeEntry AlarmLockdownGates = new FakeEntry(); }

    internal static class SurveillanceBootstrap
    {
        internal static LethalCCTVConfig Config = new LethalCCTVConfig();
    }

    internal sealed class LogSink
    {
        internal readonly List<string> Lines = new List<string>();
        internal void LogInfo(object message) => Lines.Add(message?.ToString());
    }

    internal static class CctvModuleConfig
    {
        internal static LogSink Log = new LogSink();
    }
}

namespace Y4NGZCompany.Core.Compat
{
    internal static class ContractsBridge
    {
        internal static bool ContainmentLockdownHeld { get; set; }
    }
}

namespace Y4NGZCompany.Facility.Security
{
    internal static class CctvSecurityDirector
    {
        internal static bool IsTimedAlarmActive { get; set; }
    }

    internal sealed class CctvSecurityConfig
    {
        internal bool Enabled = true;
        internal static CctvSecurityConfig Current = new CctvSecurityConfig();
    }

    internal static class CctvSecurityLightPulse
    {
        internal static readonly List<string> Calls = new List<string>();
        internal static void Tick() => Calls.Add("Tick");
        internal static void StartPulse(float seconds) => Calls.Add("StartPulse");
        internal static void Restore() => Calls.Add("Restore");
        internal static void ResetRound() => Calls.Add("ResetRound");
    }

    internal static class CctvTripTileReaction
    {
        internal static void ResetRound() { }
    }
}

namespace Y4NGZCompany.Facility.Lockdown
{
    // Core's rules: Begin is a no-op while active, the slam plays once per lockdown, End always opens.
    internal static class LockdownGates
    {
        internal static readonly List<string> Calls = new List<string>();
        internal static bool Active { get; private set; }
        internal static int Slams { get; private set; }
        private static bool _slamPlayed;

        internal static void Prepare() => Calls.Add("Prepare");

        internal static void Begin()
        {
            Calls.Add("Begin");
            Active = true;
        }

        internal static void PlaySlam()
        {
            Calls.Add("PlaySlam");
            if (_slamPlayed) return;
            _slamPlayed = true;
            Slams++;
        }

        internal static void End()
        {
            Calls.Add("End");
            OpenElsewhere();
        }

        // Another holder (the contract's completion) opens the gates without going through the director.
        internal static void OpenElsewhere()
        {
            Active = false;
            _slamPlayed = false;
        }

        internal static void Clear()
        {
            Calls.Clear();
            Slams = 0;
            Active = false;
            _slamPlayed = false;
        }
    }
}

public static class Harness
{
    public static void Reset()
    {
        MainframeProtocolDirector.ResetRound();
        LockdownGates.Clear();
        CctvSecurityLightPulse.Calls.Clear();
        UnityEngine.Time.unscaledTime = 0f;
        CctvSecurityDirector.IsTimedAlarmActive = false;
        ContractsBridge.ContainmentLockdownHeld = false;
        CctvSecurityConfig.Current = new CctvSecurityConfig();
        SurveillanceBootstrap.Config = new LethalCCTVConfig();
        CctvModuleConfig.Log = new LogSink();
    }

    public static void ClearCalls() => LockdownGates.Calls.Clear();
    public static void SetTime(float seconds) => UnityEngine.Time.unscaledTime = seconds;
    public static void SetAlarm(bool on) => CctvSecurityDirector.IsTimedAlarmActive = on;
    public static void SetBreachHeld(bool held) => ContractsBridge.ContainmentLockdownHeld = held;
    public static void SetGatesOption(bool on) => SurveillanceBootstrap.Config.AlarmLockdownGates.Value = on;
    public static void SetSecurityEnabled(bool on) => CctvSecurityConfig.Current = new CctvSecurityConfig { Enabled = on };
    public static void OpenElsewhere() => LockdownGates.OpenElsewhere();
    public static void Tick() => MainframeProtocolDirector.Tick();
    public static void CancelForSecurityDisable() => MainframeProtocolDirector.CancelForSecurityDisable();
    public static void ResetRound() => MainframeProtocolDirector.ResetRound();
    public static bool BeginDrill() => MainframeProtocolDirector.BeginManualEvent(MainframeProtocolEvent.LockdownDrill);
    public static bool EndDrill() => MainframeProtocolDirector.EndManualEvent(MainframeProtocolEvent.LockdownDrill);
    public static bool ProtocolAlarmVisualActive() => MainframeProtocolDirector.IsProtocolAlarmVisualActive;
    public static bool GatesActive() => LockdownGates.Active;
    public static int Slams() => LockdownGates.Slams;
    public static string Calls() => string.Join(",", LockdownGates.Calls);
    public static string PulseCalls() => string.Join(",", CctvSecurityLightPulse.Calls);
    public static string Log() => string.Join(" | ", CctvModuleConfig.Log.Lines);
    public static int LogCount(string fragment)
    {
        int count = 0;
        foreach (string line in CctvModuleConfig.Log.Lines)
            if (line.Contains(fragment)) count++;
        return count;
    }
}
""";
}
