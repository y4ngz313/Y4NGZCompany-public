using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1405 S15: the level each focus, spawn and round timing line is emitted at.
/// CctvDiagnosticLogPolicy.cs is the Unity-free rule the production emitters call
/// (MonitorFocus entry/exit probes, the persistent-monitor and station spawn receipts,
/// the camera-spawn and support-spawn round receipts), compiled directly into this suite.
/// </summary>
internal static class DiagnosticLogPolicyChecks
{
    private const double Limit = 20.0;
    private const double JustAbove = 20.0001;
    // The support-spawn Warning tier thresholds, as InteriorSupportSpawner passes them.
    private const double StepWarning = 12.0;
    private const double CpuWarning = 50.0;

    internal static void Run()
    {
        // FOCUS_PROBE_WARNS_ONLY_ABOVE_20MS: exactly 20 ms is not a hitch; just above is,
        // whatever the Performance Timing Logging switch says.
        CctvLogTier atLimitOff = CctvDiagnosticLogPolicy.FocusProbe(Limit, timing: false);
        CctvLogTier atLimitOn = CctvDiagnosticLogPolicy.FocusProbe(Limit, timing: true);
        CctvLogTier aboveOff = CctvDiagnosticLogPolicy.FocusProbe(JustAbove, timing: false);
        CctvLogTier aboveOn = CctvDiagnosticLogPolicy.FocusProbe(JustAbove, timing: true);
        Check(atLimitOff != CctvLogTier.Warning && atLimitOn != CctvLogTier.Warning
                && aboveOff == CctvLogTier.Warning && aboveOn == CctvLogTier.Warning,
            "FOCUS_PROBE_WARNS_ONLY_ABOVE_20MS: a focus probe must warn strictly above 20 ms with the switch on or off " +
            $"(20.0 off={atLimitOff} on={atLimitOn}; 20.0001 off={aboveOff} on={aboveOn})");

        // FOCUS_PROBE_QUIET_WITHOUT_TIMING: a healthy entry (<= 20 ms) prints nothing unless the
        // switch is on, and then at Info.
        CctvLogTier healthyOff = CctvDiagnosticLogPolicy.FocusProbe(4.2, timing: false);
        CctvLogTier healthyOn = CctvDiagnosticLogPolicy.FocusProbe(4.2, timing: true);
        CctvLogTier boundaryOff = CctvDiagnosticLogPolicy.FocusProbe(Limit, timing: false);
        CctvLogTier boundaryOn = CctvDiagnosticLogPolicy.FocusProbe(Limit, timing: true);
        Check(healthyOff == CctvLogTier.None && healthyOn == CctvLogTier.Info
                && boundaryOff == CctvLogTier.None && boundaryOn == CctvLogTier.Info,
            "FOCUS_PROBE_QUIET_WITHOUT_TIMING: a probe at or below 20 ms must be None with the switch off and Info with it on " +
            $"(4.2 off={healthyOff} on={healthyOn}; 20.0 off={boundaryOff} on={boundaryOn})");

        // SPAWN_RECEIPT_DEBUG_UNTIL_ABOVE_20MS: the persistent-monitor and station split receipts
        // are Debug through 20 ms and Warning only above it; they are never silent.
        CctvLogTier spawnHealthy = CctvDiagnosticLogPolicy.SpawnReceipt(3.5);
        CctvLogTier spawnAtLimit = CctvDiagnosticLogPolicy.SpawnReceipt(Limit);
        CctvLogTier spawnAbove = CctvDiagnosticLogPolicy.SpawnReceipt(JustAbove);
        CctvLogTier spawnHitch = CctvDiagnosticLogPolicy.SpawnReceipt(180.0);
        Check(spawnHealthy == CctvLogTier.Debug && spawnAtLimit == CctvLogTier.Debug
                && spawnAbove == CctvLogTier.Warning && spawnHitch == CctvLogTier.Warning,
            "SPAWN_RECEIPT_DEBUG_UNTIL_ABOVE_20MS: a spawn receipt must be Debug at or below 20 ms and Warning above " +
            $"(3.5={spawnHealthy} 20.0={spawnAtLimit} 20.0001={spawnAbove} 180={spawnHitch})");

        // ROUND_RECEIPT_INFO_ONLY_ABOVE_20MS: the once-per-round camera-spawn total is Debug
        // through 20 ms and Info above it.
        CctvLogTier roundHealthy = CctvDiagnosticLogPolicy.RoundReceipt(6.0);
        CctvLogTier roundAtLimit = CctvDiagnosticLogPolicy.RoundReceipt(Limit);
        CctvLogTier roundAbove = CctvDiagnosticLogPolicy.RoundReceipt(JustAbove);
        CctvLogTier roundSlow = CctvDiagnosticLogPolicy.RoundReceipt(250.0);
        Check(roundHealthy == CctvLogTier.Debug && roundAtLimit == CctvLogTier.Debug
                && roundAbove == CctvLogTier.Info && roundSlow == CctvLogTier.Info,
            "ROUND_RECEIPT_INFO_ONLY_ABOVE_20MS: a round receipt must be Debug at or below 20 ms and Info above " +
            $"(6={roundHealthy} 20.0={roundAtLimit} 20.0001={roundAbove} 250={roundSlow})");

        // SUPPORT_SPAWN_KEEPS_WARNING_TIER: the diagnostics Warning (timing on and a startup step
        // above 12 ms or startup CPU above 50 ms) is unchanged; anything else follows the round rule.
        CctvLogTier stepWarn = Support(total: 15.0, timing: true, slowestStep: 12.5, cpu: 10.0);
        CctvLogTier cpuWarn = Support(total: 15.0, timing: true, slowestStep: 2.0, cpu: 50.5);
        CctvLogTier stepAtLimit = Support(total: 15.0, timing: true, slowestStep: StepWarning, cpu: CpuWarning);
        CctvLogTier timingOffSlow = Support(total: 15.0, timing: false, slowestStep: 40.0, cpu: 90.0);
        CctvLogTier timingOffLong = Support(total: 25.0, timing: false, slowestStep: 40.0, cpu: 90.0);
        Check(stepWarn == CctvLogTier.Warning && cpuWarn == CctvLogTier.Warning
                && stepAtLimit == CctvLogTier.Debug
                && timingOffSlow == CctvLogTier.Debug && timingOffLong == CctvLogTier.Info,
            "SUPPORT_SPAWN_KEEPS_WARNING_TIER: the support-spawn Warning needs the switch on and a step > 12 ms or CPU > 50 ms; " +
            "otherwise Debug through 20 ms and Info above " +
            $"(stepWarn={stepWarn} cpuWarn={cpuWarn} atLimit={stepAtLimit} offSlow={timingOffSlow} offLong={timingOffLong})");

        Console.WriteLine("Diagnostic log policy checks passed.");
    }

    private static CctvLogTier Support(double total, bool timing, double slowestStep, double cpu)
        => CctvDiagnosticLogPolicy.SupportSpawnReceipt(total, timing, slowestStep, cpu, StepWarning, CpuWarning);
}
