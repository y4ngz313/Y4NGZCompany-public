using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

internal static class UnmannedPerfChecks
{
    internal static void Run()
    {
        // 1. 30 s driver-registry safety scan stays quiet while the monitor wall is unobserved
        //    (outdoors or inside the facility) and arms only once the wall is observable.
        Assert(!CctvUnmannedPerfPolicy.ShouldScheduleDriverSafetyScan(
            driverScanPending: false, observable: false, now: 120f, safetyScanAt: 30f),
            "Unobserved frames must never schedule the 30 s driver-registry scene scan.");
        Assert(CctvUnmannedPerfPolicy.ShouldScheduleDriverSafetyScan(
            driverScanPending: false, observable: true, now: 30f, safetyScanAt: 30f),
            "Observable frames at or past safetyScanAt must schedule the safety scan.");
        Assert(!CctvUnmannedPerfPolicy.ShouldScheduleDriverSafetyScan(
            driverScanPending: true, observable: true, now: 120f, safetyScanAt: 30f),
            "Already-pending driver scan must not re-schedule.");
        Assert(!CctvUnmannedPerfPolicy.ShouldScheduleDriverSafetyScan(
            driverScanPending: false, observable: true, now: 29.9f, safetyScanAt: 30f),
            "Safety scan before its deadline must not schedule.");

        // 2. A pending driver scan never executes while unobserved or on the first observable frame.
        Assert(!CctvUnmannedPerfPolicy.ShouldRunPendingDriverScan(
            driverScanPending: true, observable: false, firstObservable: false, frameCount: 500, notBeforeFrame: 10),
            "Pending driver scan must wait while the monitor wall is unobserved.");
        Assert(!CctvUnmannedPerfPolicy.ShouldRunPendingDriverScan(
            driverScanPending: true, observable: true, firstObservable: true, frameCount: 500, notBeforeFrame: 10),
            "Pending driver scan must never hitch the first observable frame.");
        Assert(!CctvUnmannedPerfPolicy.ShouldRunPendingDriverScan(
            driverScanPending: true, observable: true, firstObservable: false, frameCount: 9, notBeforeFrame: 10),
            "Pending driver scan must honor notBeforeFrame.");
        Assert(CctvUnmannedPerfPolicy.ShouldRunPendingDriverScan(
            driverScanPending: true, observable: true, firstObservable: false, frameCount: 10, notBeforeFrame: 10),
            "Pending driver scan must run on a steady observable frame at or past notBeforeFrame.");

        // 3. Radar camera cadence tracks full 4 Hz while focused, half of Unmanned Idle Render Hz
        //    while unmanned (matching right-compositor cadence), and 0 when unmanned is frozen.
        Assert(Math.Abs(CctvUnmannedPerfPolicy.ResolveRadarCameraFps(focused: true, focusedFps: 4f, unmannedIdleHz: 3f) - 4f) < 0.001f,
            "Focused operator radar must keep full 4 Hz.");
        Assert(Math.Abs(CctvUnmannedPerfPolicy.ResolveRadarCameraFps(focused: false, focusedFps: 4f, unmannedIdleHz: 3f) - 1.5f) < 0.001f,
            "Unmanned radar at 3 Hz idle must throttle to 1.5 Hz.");
        Assert(Math.Abs(CctvUnmannedPerfPolicy.ResolveRadarCameraFps(focused: false, focusedFps: 4f, unmannedIdleHz: 0.5f) - 0.5f) < 0.001f,
            "Low positive unmanned idle Hz must clamp to MinPositiveUnmannedRadarFps.");
        Assert(Math.Abs(CctvUnmannedPerfPolicy.ResolveRadarCameraFps(focused: false, focusedFps: 4f, unmannedIdleHz: 12f) - 4f) < 0.001f,
            "High unmanned idle Hz must never exceed focusedFps.");
        Assert(CctvUnmannedPerfPolicy.ResolveRadarCameraFps(focused: false, focusedFps: 4f, unmannedIdleHz: 0f) == 0f,
            "Zero unmanned idle Hz must freeze the unmanned radar camera.");

        // 3b. Unmanned Idle Render Hz = 0 must NOT freeze before the radar camera actually
        //     completes at least one render pass on the current level.
        int armedFrame = -1;
        bool hasRendered = false;
        CctvUnmannedPerfPolicy.StepUnmannedRadarRenderLatch(false, currentFrame: 10, ref armedFrame, ref hasRendered);
        Assert(!hasRendered && armedFrame == -1,
            "Disabled radar camera must not arm or complete the live-frame latch.");
        Assert(!CctvUnmannedPerfPolicy.ShouldFreezeUnmannedRadar(0f, hasRendered),
            "Zero targetFps must not freeze before any frame has rendered.");

        CctvUnmannedPerfPolicy.StepUnmannedRadarRenderLatch(true, currentFrame: 15, ref armedFrame, ref hasRendered);
        Assert(!hasRendered && armedFrame == 15,
            "Same LateUpdate where _mapCamera.enabled flips true must arm without freezing before render.");
        Assert(!CctvUnmannedPerfPolicy.ShouldFreezeUnmannedRadar(0f, hasRendered),
            "Zero targetFps must keep camera active during the armed render frame.");

        CctvUnmannedPerfPolicy.StepUnmannedRadarRenderLatch(false, currentFrame: 16, ref armedFrame, ref hasRendered);
        Assert(hasRendered && armedFrame == -1,
            "Next frame after armed render must promote hasRenderedLiveFrame.");
        Assert(CctvUnmannedPerfPolicy.ShouldFreezeUnmannedRadar(0f, hasRendered),
            "Zero targetFps must freeze once a live radar frame has completed.");
        Assert(!CctvUnmannedPerfPolicy.ShouldFreezeUnmannedRadar(1.5f, hasRendered),
            "Positive targetFps must never freeze.");

        // 4. Event-driven post-vanilla ownership reassert skips unobserved frames, coalesces
        //    duplicates within the same phase, and keeps Update vs LateUpdate independent.
        Assert(!CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: true, monitorVisible: false, focused: false, currentFrame: 100, lastPhaseReassertFrame: 99),
            "Unobserved frames must skip the per-frame post-vanilla ownership reassert.");
        int updateFrame = -1;
        int lateUpdateFrame = -1;
        Assert(CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: true, monitorVisible: true, focused: false, currentFrame: 100, lastPhaseReassertFrame: updateFrame),
            "Observable frame must run Update-phase post-vanilla reassert once.");
        updateFrame = 100;
        Assert(!CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: true, monitorVisible: true, focused: false, currentFrame: 100, lastPhaseReassertFrame: updateFrame),
            "Same-frame duplicate Update-phase hook must coalesce.");
        Assert(CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: true, monitorVisible: true, focused: false, currentFrame: 100, lastPhaseReassertFrame: lateUpdateFrame),
            "LateUpdate-phase backstop on the same frame must still run after an Update-phase reassert.");
        lateUpdateFrame = 100;
        Assert(!CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: true, monitorVisible: true, focused: false, currentFrame: 100, lastPhaseReassertFrame: lateUpdateFrame),
            "Same-frame duplicate LateUpdate-phase hook must coalesce.");
        Assert(!CctvUnmannedPerfPolicy.ShouldRunAfterVanillaOwnershipReassert(
            cctvModeActive: true, hasRenderTexture: false, monitorVisible: true, focused: true, currentFrame: 101, lastPhaseReassertFrame: lateUpdateFrame),
            "Missing render textures must suppress ownership reassert.");

        // 5. Periodic 1 s reassert and lower-left owned graphic name filter.
        Assert(!CctvUnmannedPerfPolicy.ShouldRunPeriodicReassert(monitorVisible: false, focused: false, now: 10f, nextReassertAt: 1f),
            "Periodic 1 s reassert must skip unobserved frames.");
        Assert(CctvUnmannedPerfPolicy.ShouldRunPeriodicReassert(monitorVisible: true, focused: false, now: 10f, nextReassertAt: 10f),
            "Periodic 1 s reassert must run when observable and due.");
        Assert(CctvUnmannedPerfPolicy.IsOwnedLowerLeftGraphicName("LethalCCTV_LowerLeftOverlay"),
            "LethalCCTV_ prefix must be recognized as owned.");
        Assert(CctvUnmannedPerfPolicy.IsOwnedLowerLeftGraphicName("lethalcctv_label"),
            "LethalCCTV_ prefix match must be case-insensitive.");
        Assert(!CctvUnmannedPerfPolicy.IsOwnedLowerLeftGraphicName("MapScreenVideo"),
            "Vanilla map graphics must remain suppressible.");
        Assert(!CctvUnmannedPerfPolicy.IsOwnedLowerLeftGraphicName(null),
            "Null graphic name must not throw or match.");

        Console.WriteLine("CCTV unmanned perf checks passed.");
    }
}
