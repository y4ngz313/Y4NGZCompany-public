using System;
using Y4NGZCompany.Escalations.Congregation;

// #1336 S3: the Seraphim's per-frame throttles, culling switches and the 10 s frame-cost sampler.
internal static class SeraphimFrameBudgetChecks
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    internal static void Run()
    {
        // Aura and light ticks: due once the interval has elapsed, never a frame early; a fresh
        // instance (never ticked) updates on its first frame.
        const float aura = SeraphimFrameBudget.AuraUpdateIntervalSeconds;
        Require(SeraphimFrameBudget.IsTickDue(0.05f, 0f, aura), "Aura tick was not due 0.05 s after the last one");
        Require(!SeraphimFrameBudget.IsTickDue(0.049f, 0f, aura), "Aura tick ran before 0.05 s had elapsed");
        Require(SeraphimFrameBudget.IsTickDue(0f, float.NegativeInfinity, aura), "A never-ticked aura skipped its first update");
        Require(!SeraphimFrameBudget.IsTickDue(1.03f, 1f, SeraphimFrameBudget.LightPulseIntervalSeconds),
            "Light pulse was written faster than its interval");

        // Aura hysteresis: hide only beyond 120 m, show again only inside 110 m, hold in between.
        Require(SeraphimFrameBudget.ResolveAuraVisible(Sqr(120f), true), "Aura hid at exactly the 120 m hide distance");
        Require(!SeraphimFrameBudget.ResolveAuraVisible(Sqr(120.5f), true), "Aura stayed visible beyond 120 m");
        Require(SeraphimFrameBudget.ResolveAuraVisible(Sqr(115f), true), "Visible aura hid between 110 and 120 m");
        Require(!SeraphimFrameBudget.ResolveAuraVisible(Sqr(115f), false), "Hidden aura reappeared between 110 and 120 m");
        Require(!SeraphimFrameBudget.ResolveAuraVisible(Sqr(110f), false), "Hidden aura reappeared at exactly 110 m");
        Require(SeraphimFrameBudget.ResolveAuraVisible(Sqr(109.5f), false), "Hidden aura did not reappear inside 110 m");
        Require(SeraphimFrameBudget.ResolveAuraVisible(0f, false), "Hidden aura did not reappear at the camera");

        // Renderer bounds: the authored extents double; a degenerate or broken box is rejected.
        Require(SeraphimFrameBudget.ExpandExtent(1.2f) == 2.4f && SeraphimFrameBudget.ExpandExtent(0.01f) == 0.02f,
            "Bounds margin did not double the authored extents");
        Require(SeraphimFrameBudget.IsBoundsExtentUsable(1.19f, 1.18f, 0.97f), "A real authored box was rejected");
        Require(SeraphimFrameBudget.IsBoundsExtentUsable(0.01f, 1f, 1f), "An extent at the 0.01 limit was rejected");
        Require(!SeraphimFrameBudget.IsBoundsExtentUsable(1f, 0.009f, 1f), "An extent under 0.01 was accepted");
        Require(!SeraphimFrameBudget.IsBoundsExtentUsable(1f, 1f, 0f), "A flat box was accepted");
        Require(!SeraphimFrameBudget.IsBoundsExtentUsable(float.NaN, 1f, 1f)
            && !SeraphimFrameBudget.IsBoundsExtentUsable(1f, float.PositiveInfinity, 1f), "A NaN or infinite box was accepted");

        // Off-screen skinning turns off only after the rise and the Root correction release, once.
        Require(!SeraphimFrameBudget.ShouldTightenRendererBounds(rising: true, rootCorrectionActive: false, alreadyTightened: false),
            "Bounds tightened during the rise");
        Require(!SeraphimFrameBudget.ShouldTightenRendererBounds(rising: false, rootCorrectionActive: true, alreadyTightened: false),
            "Bounds tightened while the Root correction still moved the pose");
        Require(SeraphimFrameBudget.ShouldTightenRendererBounds(rising: false, rootCorrectionActive: false, alreadyTightened: false),
            "Bounds never tightened after the rise");
        Require(!SeraphimFrameBudget.ShouldTightenRendererBounds(rising: false, rootCorrectionActive: false, alreadyTightened: true),
            "Bounds tightened twice");

        // Agent: only a living Seraphim's enable is skipped; disables and the dead body run vanilla.
        Require(SeraphimFrameBudget.ShouldSuppressAgentEnable(enable: true, isEnemyDead: false), "A living Seraphim's agent enable ran");
        Require(!SeraphimFrameBudget.ShouldSuppressAgentEnable(enable: false, isEnemyDead: false), "An agent disable was suppressed");
        Require(!SeraphimFrameBudget.ShouldSuppressAgentEnable(enable: true, isEnemyDead: true), "A dead Seraphim's agent enable was suppressed");
        Require(!SeraphimFrameBudget.ShouldSuppressAgentEnable(enable: false, isEnemyDead: true), "A dead Seraphim's agent disable was suppressed");

        CheckFrameCostWindow();

        Console.WriteLine("SeraphimFrameBudgetChecks: aura and light ticks, aura hysteresis, bounds margin and degenerate boxes, "
            + "post-rise bounds switch, agent suppression and the 10 s frame-cost window passed.");
    }

    static void CheckFrameCostWindow()
    {
        // One tick = 1 µs, so the synthetic frames read directly in milliseconds.
        var window = new SeraphimFrameCostWindow(1_000_000);
        window.AddFrame(totalTicks: 3000, baseTicks: 1000, visualTicks: 1500, serverTicks: 500);
        Require(!window.IsDue(100.0), "The window was due on its first frame");
        window.AddFrame(totalTicks: 5000, baseTicks: 2000, visualTicks: 2000, serverTicks: 1000);
        window.AddLateUpdate(200);
        window.AddLateUpdate(400);
        window.AddAuraUpdate(288);
        window.AddAuraUpdate(288);
        window.AddAuraCulledFrame();
        window.AddAuraCulledFrame();
        window.AddAuraCulledFrame();
        window.AddAgentToggle();
        Require(!window.IsDue(109.999), "The window flushed before 10 s");
        Require(window.IsDue(110.0), "The window was not due exactly 10 s after its first frame");

        string report = window.BuildReport("host", lights: 3, enabledLights: 2, shadowedLights: 0);
        Require(report.StartsWith("[MoonContracts.Timing] Seraphim frame cost 10.0s 2f role=host ", StringComparison.Ordinal),
            "Report header is not the window length, frame count and role: " + report);
        Require(report.Contains("update avg 4.000ms max 5.000ms (base 1.500 visuals 1.750 server 0.750 late 0.300)"),
            "Report average/max or block split is wrong: " + report);
        Require(report.Contains("lights 3 enabled 2 shadowed 0 aura updates 2 segments 576 culledFrames 3 agentToggles 1"),
            "Report counts are wrong: " + report);

        // The next window starts at the flush and carries nothing over.
        Require(!window.IsFinalFlushDue(), "A just-flushed window was due for a final flush");
        window.AddFrame(totalTicks: 1000, baseTicks: 1000, visualTicks: 0, serverTicks: 0);
        Require(!window.IsDue(110.9) && !window.IsFinalFlushDue(), "A despawn flushed a window shorter than 1 s");
        Require(!window.IsDue(111.0) && window.IsFinalFlushDue(), "A despawn skipped a window of 1 s");
        Require(!window.IsDue(119.999) && window.IsDue(120.0), "The second window was not 10 s from the flush");
        string next = window.BuildReport("client", lights: 2, enabledLights: 1, shadowedLights: 0);
        Require(next.Contains(" 1f role=client update avg 1.000ms max 1.000ms (base 1.000 visuals 0.000 server 0.000 late 0.000)")
            && next.Contains("aura updates 0 segments 0 culledFrames 0 agentToggles 0"),
            "The window did not reset after its report: " + next);
    }

    static float Sqr(float meters) => meters * meters;
}
