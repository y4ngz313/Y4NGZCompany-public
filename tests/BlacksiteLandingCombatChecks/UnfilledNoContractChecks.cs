using System;
using System.Reflection;
using HarmonyLib;

// Part of -Check ReportUnfilled and All, run from UnfilledReportChecks.Run through its Row (clean state, its log source,
// PASS/FAIL lines). A client's no-contract outcome, still awaiting the host's verdict, whose report retry gives up on a
// closed end-of-round screen leaves nothing pending, so IsPerformanceReportPendingOrApplying reads false (Y4NGZUpgrades
// writes the local player's XP lines then); the host's round-end report arriving afterwards pends nothing again. The
// host-report statics the row sets are put back when it ends; UnfilledReportChecks puts back the rest.
public static class UnfilledNoContractChecks
{
    private const string Shared = "Y4NGZCompany.Contracts._Shared.";

    internal static void Run(Type state, Type outcomeType, Action<string, Func<bool>> row, Action runRetryOnClosedScreen)
    {
        Assembly assembly = state.Assembly;
        FieldInfo hasPending = AccessTools.Field(state, "_hasPending");
        PropertyInfo pendingOrApplying = AccessTools.Property(state, "IsPerformanceReportPendingOrApplying");
        FieldInfo serverReport = AccessTools.Field(state, "_serverReport");
        FieldInfo hasServerReport = AccessTools.Field(state, "_hasServerReport");
        object savedReport = serverReport.GetValue(null);
        object savedHasReport = hasServerReport.GetValue(null);
        bool Idle() => !(bool)pendingOrApplying.GetValue(null) && !(bool)hasPending.GetValue(null);
        try
        {
            row("NoContractClientOutcomeIsNotPendingAfterTheRetryGivesUpOrTheHostReportArrives", () =>
            {
                hasServerReport.SetValue(null, false);
                object outcome = Activator.CreateInstance(outcomeType);
                AccessTools.Field(outcomeType, "HasContract").SetValue(outcome, false);
                AccessTools.Field(outcomeType, "DisplayName").SetValue(outcome, "Salvage");
                AccessTools.Field(outcomeType, "QuotaBeforeModifiers").SetValue(outcome, 500);
                AccessTools.Field(outcomeType, "RevisedQuota").SetValue(outcome, 500);
                AccessTools.Field(outcomeType, "Ownership").SetValue(outcome,
                    AccessTools.Field(assembly.GetType(Shared + "QuotaMathOwnership", true), "AwaitingHost").GetValue(null));
                AccessTools.Method(state, "SetPendingOutcome", new[] { outcomeType }).Invoke(null, new[] { outcome });
                bool pendingBefore = (bool)pendingOrApplying.GetValue(null);
                runRetryOnClosedScreen();
                bool settled = Idle();

                // A yielding host's report: the client writes no quota, so no TimeOfDay is needed.
                Type reportType = assembly.GetType(Shared + "QuotaRoundEndReport", true);
                object report = Activator.CreateInstance(reportType);
                AccessTools.Field(reportType, "Ownership").SetValue(report,
                    AccessTools.Constructor(assembly.GetType(Shared + "QuotaOwnership", true), new[] { typeof(bool), typeof(bool) })
                        .Invoke(new object[] { false, true }));
                AccessTools.Field(reportType, "QuotaBeforeModifiers").SetValue(report, 500);
                AccessTools.Field(reportType, "RevisedQuota").SetValue(report, 500);
                AccessTools.Method(state, "ApplyServerRoundEndReport").Invoke(null, new[] { report });
                return pendingBefore && settled && (bool)hasServerReport.GetValue(null) && Idle();
            });
        }
        finally
        {
            serverReport.SetValue(null, savedReport);
            hasServerReport.SetValue(null, savedHasReport);
        }
    }
}
