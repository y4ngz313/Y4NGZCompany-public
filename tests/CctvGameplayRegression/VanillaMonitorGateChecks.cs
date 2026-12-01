using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1433 S6: the vanilla ship-monitor render gate. VanillaMonitorRenderGatePolicy is the
/// Unity-free decision behind VanillaMonitorRenderGate, compiled directly into this suite:
/// surface visibility (frustum + distance), the render decision with its consumers and
/// fail-open paths, and the mirror of ManualCameraRenderer's render cadence.
/// </summary>
internal static class VanillaMonitorGateChecks
{
    private const float NearMeters = 2f;
    // Interiors sit about 200 m below the moon surface.
    private const float FacilityDepthMeters = 200f;
    private const int CadenceFrames = 60;
    private const float CadenceDeltaTime = 1f / 60f;

    internal static void Run()
    {
        float max = VanillaMonitorRenderGatePolicy.MaxViewDistanceMeters;

        // NEAR_IN_FRUSTUM_ALLOWS: a screen in view 2 m away keeps its camera rendering.
        bool nearViewed = VanillaMonitorRenderGatePolicy.IsSurfaceViewed(true, NearMeters * NearMeters);
        bool nearAllowed = AllowsWithSurface(nearViewed);
        Check(nearViewed && nearAllowed,
            $"NEAR_IN_FRUSTUM_ALLOWS: a surface in frustum at {NearMeters} m must be viewed and render " +
            $"(viewed={nearViewed} allowed={nearAllowed})");

        // OUT_OF_FRUSTUM_SKIPS: the same screen behind the player is not viewed.
        bool behindViewed = VanillaMonitorRenderGatePolicy.IsSurfaceViewed(false, NearMeters * NearMeters);
        bool behindAllowed = AllowsWithSurface(behindViewed);
        Check(!behindViewed && !behindAllowed,
            $"OUT_OF_FRUSTUM_SKIPS: a surface outside the frustum at {NearMeters} m must not be viewed or render " +
            $"(viewed={behindViewed} allowed={behindAllowed})");

        // FAR_IN_FRUSTUM_SKIPS: beyond the view distance (open moon, facility below) the screen is not viewed.
        float beyond = max + 1f;
        bool beyondViewed = VanillaMonitorRenderGatePolicy.IsSurfaceViewed(true, beyond * beyond);
        bool beyondAllowed = AllowsWithSurface(beyondViewed);
        bool facilityViewed = VanillaMonitorRenderGatePolicy.IsSurfaceViewed(true, FacilityDepthMeters * FacilityDepthMeters);
        bool facilityAllowed = AllowsWithSurface(facilityViewed);
        Check(!beyondViewed && !beyondAllowed && !facilityViewed && !facilityAllowed,
            $"FAR_IN_FRUSTUM_SKIPS: a surface in frustum beyond {max} m must not be viewed or render " +
            $"({beyond} m viewed={beyondViewed} allowed={beyondAllowed}; " +
            $"{FacilityDepthMeters} m viewed={facilityViewed} allowed={facilityAllowed})");

        // DISTANCE_BOUNDARY_INCLUSIVE: exactly the view distance still counts as viewed.
        bool boundaryViewed = VanillaMonitorRenderGatePolicy.IsSurfaceViewed(true, max * max);
        Check(boundaryViewed,
            $"DISTANCE_BOUNDARY_INCLUSIVE: a surface in frustum at exactly {max} m must be viewed " +
            $"(viewed={boundaryViewed})");

        // TERMINAL_CONSUMER_ALLOWS: the terminal shows the radar map even with no surface in view.
        bool terminal = VanillaMonitorRenderGatePolicy.AllowsRender(
            gateEnabled: true, viewKnown: true, inTerminalMenu: true, operatorSeatFocused: false, anySurfaceViewed: false);
        Check(terminal,
            $"TERMINAL_CONSUMER_ALLOWS: a player in the terminal menu must keep the cameras rendering (allowed={terminal})");

        // OPERATOR_SEAT_CONSUMER_ALLOWS: CCTV seat focus (which also hosts the OpenBodyCams
        // bodycam slot) consumes the cameras with no surface in view.
        bool seat = VanillaMonitorRenderGatePolicy.AllowsRender(
            gateEnabled: true, viewKnown: true, inTerminalMenu: false, operatorSeatFocused: true, anySurfaceViewed: false);
        Check(seat,
            $"OPERATOR_SEAT_CONSUMER_ALLOWS: CCTV seat focus must keep the cameras rendering (allowed={seat})");

        // CONFIG_OFF_ALLOWS: with the gate off, vanilla behaviour is unchanged.
        bool configOff = VanillaMonitorRenderGatePolicy.AllowsRender(
            gateEnabled: false, viewKnown: true, inTerminalMenu: false, operatorSeatFocused: false, anySurfaceViewed: false);
        Check(configOff,
            $"CONFIG_OFF_ALLOWS: the gate turned off must never skip a render (allowed={configOff})");

        // NO_VIEW_FAILS_OPEN: no view camera or no usable surface leaves rendering on.
        bool noView = VanillaMonitorRenderGatePolicy.AllowsRender(
            gateEnabled: true, viewKnown: false, inTerminalMenu: false, operatorSeatFocused: false, anySurfaceViewed: false);
        Check(noView,
            $"NO_VIEW_FAILS_OPEN: an unknown view must fail open and render (allowed={noView})");

        // CADENCE_MATCHES_VANILLA: full rate fires every frame; 15 fps at 60 fps fires about every
        // fourth or fifth frame (vanilla resets elapsed to 0, so it quantises to whole frames);
        // fps 0 never fires (1/0 = +inf).
        int fullRate = CountCadence(renderAtLowerFramerate: false, fps: 15f);
        int lowRate = CountCadence(renderAtLowerFramerate: true, fps: 15f);
        int zeroFps = CountCadence(renderAtLowerFramerate: true, fps: 0f);
        Check(fullRate == CadenceFrames && lowRate >= 11 && lowRate <= 15 && zeroFps == 0,
            $"CADENCE_MATCHES_VANILLA: over {CadenceFrames} frames at 60 fps the cadence must fire every frame at full rate, " +
            $"11-15 times at 15 fps and never at 0 fps (full={fullRate} fps15={lowRate} fps0={zeroFps})");

        Console.WriteLine("Vanilla monitor render gate checks passed.");
    }

    private static bool AllowsWithSurface(bool anySurfaceViewed)
        => VanillaMonitorRenderGatePolicy.AllowsRender(
            gateEnabled: true, viewKnown: true, inTerminalMenu: false, operatorSeatFocused: false, anySurfaceViewed: anySurfaceViewed);

    private static int CountCadence(bool renderAtLowerFramerate, float fps)
    {
        float elapsed = 0f;
        int fired = 0;
        for (int frame = 0; frame < CadenceFrames; frame++)
        {
            if (VanillaMonitorRenderGatePolicy.AdvanceVanillaCadence(ref elapsed, CadenceDeltaTime, renderAtLowerFramerate, fps))
                fired++;
        }
        return fired;
    }
}
