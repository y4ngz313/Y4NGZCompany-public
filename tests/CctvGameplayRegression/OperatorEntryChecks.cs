using System;
using Y4NGZCompany.ShipSystems.Surveillance;

// The monitor-fit pullback is bounded and implausible screen frames are rejected.
// The fit bounds are compiled from production (see the csproj).
internal static class OperatorEntryChecks
{
    internal static void Run()
    {
        CheckFitPolicy();
    }

    private static void CheckFitPolicy()
    {
        Check(CctvMonitorFitPolicy.ClampPullback(-1f) == 0f, "Negative pullback must clamp to zero");
        Check(CctvMonitorFitPolicy.ClampPullback(0.09f) == 0.09f, "A clean 0.09 m pullback must pass unchanged");
        Check(CctvMonitorFitPolicy.ClampPullback(5f) == 0.35f, "A runaway pullback must clamp to 0.35 m");

        Check(CctvMonitorFitPolicy.IsPlausibleScreenFrame(1.94f, 0.45f, 0.30f),
            "The measured clean main-monitor frame (1.94 m, 0.45 x 0.30 half extents) must be accepted");
        Check(!CctvMonitorFitPolicy.IsPlausibleScreenFrame(3.5f, 0.45f, 0.30f),
            "A frame centre 3.5 m from the eye must be rejected");
        Check(!CctvMonitorFitPolicy.IsPlausibleScreenFrame(1.94f, 2f, 0.30f),
            "A 4 m wide frame must be rejected");
        Check(!CctvMonitorFitPolicy.IsPlausibleScreenFrame(1.94f, 0f, 0.30f),
            "A zero-width frame must be rejected");
        Check(CctvMonitorFitPolicy.IsPlausibleScreenFrame(2.9f, 0.45f, 0.30f), "A frame just inside the 3 m limit must be accepted");
        Check(!CctvMonitorFitPolicy.IsPlausibleScreenFrame(3.1f, 0.45f, 0.30f), "A frame just outside the 3 m limit must be rejected");
        Pass("monitor fit pullback clamp and screen-frame plausibility");
    }

    private static void Check(bool condition, string message) =>
        Checks.Check(condition, "Operator entry (#1418): " + message);

    private static void Pass(string row) => Console.WriteLine("PASS operator entry: " + row);
}
