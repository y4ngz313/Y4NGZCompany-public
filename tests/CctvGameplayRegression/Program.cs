using System;
using System.IO;

internal static class Program
{
    private static int Main()
    {
        string root = FindRepositoryRoot();
        PresentationChecks.Run();
        ExposureChecks.Run();
        FocusInputLockChecks.Run();
        SecurityPassiveChecks.Run();

        string bootstrap = Read(root, "src/LethalCCTV/Bootstrap/SurveillanceBootstrap.cs");
        string betterArmory = Read(root, "src/LethalCCTV/Facility/Cameras/BetterArmoryCameraDamagePatch.cs");
        string breakable = Read(root, "src/LethalCCTV/Facility/Cameras/CctvBreakableCamera.cs");
        AssertContains(bootstrap, "TryPatch(typeof(Y4NGZCompany.Facility.Cameras.BetterArmoryCameraDamagePatch))");
        AssertContains(betterArmory, "Y4NGZUpgrades.Weapons.Y4NGZWeaponBallistics");
        AssertContains(betterArmory, "QueryTriggerInteraction.Ignore");
        AssertContains(betterArmory, "TryRaycastNearest");
        AssertContains(breakable, "internal static bool TryRaycastNearest");

        string camera = Read(root, "src/LethalCCTV/Facility/Cameras/CCTVCamera.cs");
        AssertContains(camera, "CameraScanNodeMaxRange = 8");
        AssertContains(camera, "_cameraScanNode.headerText = \"CCTV Camera\"");
        AssertContains(camera, "_cameraScanNode.requiresLineOfSight = true");

        string stash = Read(root, "src/LethalCCTV/Facility/Stash/CompanyStashController.cs");
        AssertContains(stash, "RemoveKeypadScanNodes()");
        AssertContains(stash, "FindChildByExactName(transform, \"CompanyStashKeypadScanNode\")");
        AssertDoesNotContain(stash, "EnsureScanNode(keypadRoot");

        // #1082: the focus lifecycle must route both the exit-time stash replay and
        // the self-heal through the pure policy, never re-assert a captured flag
        // unconditionally, and keep the relaxed branch gated on a live owner.
        string focusLifecycle = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/MonitorFocus.Lifecycle.cs");
        AssertContains(focusLifecycle, "CctvFocusInputLockPolicy.ShouldRestorePriorLock(_priorDisableMove");
        AssertContains(focusLifecycle, "CctvFocusInputLockPolicy.LooksLikeStaleLock(");
        AssertContains(focusLifecycle, "private static bool HasOtherInputLockOwner(PlayerControllerB player)");
        AssertDoesNotContain(focusLifecycle, "stashedPlayer.disableMoveInput = _priorDisableMove;");

        string facilityRadar = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/FacilityRadarMarkerProvider.cs");
        AssertContains(facilityRadar, "MarkerKind.Mainframe");
        AssertContains(facilityRadar, "MarkerKind.CompanyStash");
        string radarOverlay = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/RadarOverlay.cs");
        AssertContains(radarOverlay, "DrawTinyText(p.x + 13, p.y - 3, \"MF\"");
        AssertContains(radarOverlay, "DrawTinyText(p.x + 13, p.y - 3, \"ST\"");
        string vanillaRadar = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/VanillaRadarFeed.cs");
        AssertContains(vanillaRadar, "CreateMainframeMesh()");
        AssertContains(vanillaRadar, "CreateStashMesh()");
        AssertContains(vanillaRadar, "UpdateFacilityMarkers(target");

        string surface = Read(root, "src/LethalCCTV/Facility/Cameras/Placement/SurfaceMount.cs");
        AssertContains(surface, "fixture-support");
        // #645 flush-mount guard: clutter in front of the structural wall must
        // re-target (never mount on a pipe face).
        AssertContains(surface, "SURFACE_CLUTTER_RETARGET");
        AssertContains(surface, "TryRetargetClutterHitToStructuralWall");
        AssertContains(surface, "MountDepthLogic.IsNarrowProtrusion");
        string visuals = Read(root, "src/LethalCCTV/Facility/Cameras/CCTVCameraVisual.FallbackPrimitives.cs");
        AssertOrder(visuals, "stored-normal-raycast", "BuildProbeDirections(holder, t)");
        // #645: the visual snap must fail rather than fabricate a mid-air
        // surface point when no probe finds a coherent mount surface.
        AssertDoesNotContain(visuals, "camera-forward-fallback");
        AssertDoesNotContain(visuals, "\"stored-normal\"");
        RunMountDepthLogicChecks();
        RunAlarmSocketTopChecks();
        StructuralMountChecks.Run();

        string pipeline = Read(root, "src/LethalCCTV/Facility/Cameras/DungeonCameraSpawner.Pipeline.cs");
        AssertOrder(pipeline, "ApplyEntrancePromotion", "ApplyApparatusPromotion");
        AssertOrder(pipeline, "ApplyApparatusPromotion", "ApplyMainframePromotion");
        AssertContains(pipeline, "_apparatusWorldPosition + Vector3.up * 0.8f");
        string promotions = Read(root, "src/LethalCCTV/Facility/Cameras/DungeonCameraSpawner.Promotions.cs");
        AssertContains(promotions, "CameraPickReason.ApparatusPromotion");

        string targets = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/CctvTargetCache.cs");
        AssertContains(targets, "ShowMainEntranceTrackingBox()");
        AssertContains(targets, "ShowFireExitTrackingBoxes()");
        AssertContains(targets, "if (isApparatus && !ShowApparatusTrackingBox())");
        AssertContains(targets, "\"APPARATUS\"");

        string securityConfig = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/LethalCCTVConfig.Security.cs");
        AssertContains(securityConfig, "Breakable Cameras");
        AssertContains(securityConfig, "Camera Health");
        AssertContains(securityConfig, "Close Lockdown Gates During Alarms");
        AssertContains(securityConfig, "Show Apparatus Tracking Box");

        string gates = Read(root, "src/LethalCCTV/Facility/Security/CctvLockdownGateService.cs");
        string director = Read(root, "src/LethalCCTV/Facility/Security/MainframeProtocolDirector.cs");
        string contracts = Read(root, "src/LethalCCTV/Core/Compat/ContractsBridge.cs");
        string project = Read(root, "src/LethalCCTV/LethalCCTV.csproj");
        AssertContains(gates, "ContainmentLockdownDoors");
        AssertContains(gates, "CctvAlarmLockdownTeleportPatch");

        // #735: a camera in the main-entrance tile is never security-active.
        string entranceRule = Read(root, "src/LethalCCTV/Facility/Security/CctvMainEntranceTileRule.cs");
        string cameraState = Read(root, "src/LethalCCTV/Facility/Security/CctvSecurityCameraState.cs");
        string securityDirector = Read(root, "src/LethalCCTV/Facility/Security/CctvSecurityDirector.cs");
        AssertContains(entranceRule, "ExclusionReason = \"main-entrance-tile\"");
        AssertContains(entranceRule, "et.entranceId != 0");
        AssertContains(entranceRule, "state.SecurityExclusionReason = ExclusionReason");
        AssertContains(cameraState, "string.IsNullOrEmpty(SecurityExclusionReason)");
        AssertContains(securityDirector, "CctvMainEntranceTileRule.Apply(Cameras);");
        AssertContains(securityDirector, "CctvMainEntranceTileRule.ResetRound();");
        AssertContains(gates, "generated-fallback");
        AssertContains(gates, "ContractsBridge.HasLockdownGateApi");
        AssertContains(contracts, "return _lockdownActive != null");
        AssertContains(director, "CctvLockdownGateService.BeginLockdown()");
        AssertContains(director, "AlarmLockdownGates");
        AssertContains(project, "freesound_community-metallic-door-shut-98740.mp3");

        // #1159: the debug mob-ignore used to reach the Blacksite soldier only, so the
        // cameras kept tracking an ignored player. IsValidPlayer is the one per-player gate
        // the whole detection sweep passes through - alarm, tracker and spotting alert all
        // sit behind it - so the check belongs there and nowhere else.
        string detectionProbe = Read(root, "src/LethalCCTV/Facility/Security/CctvDetectionProbe.cs");
        AssertContains(detectionProbe, "using Y4NGZCompany.Core.Compat;");
        string validPlayer = Between(detectionProbe, "private static bool IsValidPlayer", "}");
        AssertContains(validPlayer, "!MobIgnoreBridge.IsIgnored(player.actualClientId)");

        // #698: monitor-focus HUD dimming binds to the prompt overlay by canvas
        // name across a soft dependency, so the name the overlay creates must be
        // one of the tokens the dimmer scans for (the rename that broke this was
        // invisible to the compiler).
        string promptOverlay = Read(root, "src/Y4NGZUI/Prompt/Y4ngzPromptOverlay.cs");
        string hudDimming = Read(root, "src/LethalCCTV/ShipSystems/Surveillance/MonitorFocus.HudDimming.cs");
        string overlayCanvasName = Between(
            promptOverlay.Substring(promptOverlay.IndexOf("_promptCanvasObject = new GameObject(\"", StringComparison.Ordinal)
                + "_promptCanvasObject = new GameObject(\"".Length),
            string.Empty, "\"");
        Assert(overlayCanvasName.Contains("PromptOverlayCanvas", StringComparison.Ordinal),
            "Prompt overlay canvas name literal not found where expected.");
        string dimTokenBlock = Between(hudDimming, "PromptOverlayCanvasNameTokens", "};");
        AssertContains(dimTokenBlock, "\"" + overlayCanvasName + "\"");

        Console.WriteLine("LethalCCTV gameplay regression tests passed.");
        return 0;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "src", "LethalCCTV")))
                return current.FullName;
            current = current.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }

    private static string Read(string root, string relativePath) =>
        File.ReadAllText(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private static string Between(string value, string start, string end)
    {
        int first = value.IndexOf(start, StringComparison.Ordinal);
        Assert(first >= 0, "Missing block start: " + start);
        int last = value.IndexOf(end, first, StringComparison.Ordinal);
        Assert(last >= 0, "Missing block end after: " + start);
        return value.Substring(first, last - first);
    }

    private static void AssertOrder(string value, string first, string second)
    {
        int firstIndex = value.IndexOf(first, StringComparison.Ordinal);
        int secondIndex = value.IndexOf(second, StringComparison.Ordinal);
        Assert(firstIndex >= 0, "Missing: " + first);
        Assert(secondIndex > firstIndex, second + " must appear after " + first);
    }

    // Deterministic checks against the production depth-vote logic
    // (compiled into this harness from src, see the csproj) that decides
    // clutter re-targeting (#645). Scenarios encode the issue's failure
    // geometry: a pipe 0.25m proud of the wall.
    private static void RunMountDepthLogicChecks()
    {
        const float voteTol = 0.1f;     // ClutterDepthVoteToleranceM

        // Narrow pipe in front of the wall: all four lateral rays pass the
        // pipe and answer at the wall's depth — majority votes "second",
        // authorizing re-target onto the structural wall.
        float[] e1 = { 2.00f, 2.00f, 2.00f, 2.00f }; // pipe plane
        float[] e2 = { 2.25f, 2.25f, 2.25f, 2.25f }; // wall plane
        float[] narrow = { 2.25f, 2.26f, 2.24f, 2.25f };
        Assert(Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(narrow, e1, e2, voteTol),
            "Narrow protrusion must be detected when lateral rays reach the wall.");

        // Wide structural face (column/alcove): lateral rays answer at the
        // first surface's own depth — no majority, no re-target.
        float[] wide = { 2.00f, 2.01f, 1.99f, 2.00f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(wide, e1, e2, voteTol),
            "Wide structural surface must never be re-targeted.");

        // Split vote (2 of 4 at the wall) is NOT a majority: the first
        // surface is a partial ledge, keep the original hit.
        float[] split = { 2.00f, 2.25f, 2.00f, 2.25f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(split, e1, e2, voteTol),
            "A split lateral vote must keep the original hit.");

        // Lateral misses vote for nothing; 3 of 4 at the wall is a majority.
        float[] mostlyWall = { 2.25f, 2.25f, -1f, 2.25f };
        Assert(Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(mostlyWall, e1, e2, voteTol),
            "Three of four wall votes must classify the first hit as clutter.");

        // Depths matching neither plane (angled clutter between the two)
        // vote for nothing.
        float[] neither = { 2.12f, 2.12f, 2.12f, 2.12f };
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(neither, e1, e2, voteTol),
            "Depths matching neither plane must not authorize a re-target.");

        // Mismatched array lengths are a programming error and must fail
        // closed (no re-target).
        Assert(!Y4NGZCompany.Facility.Cameras.Placement.MountDepthLogic.IsNarrowProtrusion(narrow, new float[3], e2, voteTol),
            "Mismatched expectation arrays must fail closed.");
    }

    private static void RunAlarmSocketTopChecks()
    {
        // Vary both elevation and socket height so a fixed lintel offset
        // cannot stand in for the production socket-height rule.
        float[] socketY = { -3.5f, 0f, 8.25f };
        float[] socketHeight = { 1.8f, 3.2f, 0.75f };
        float[] expectedTop = { -1.7f, 3.2f, 9f };
        for (int i = 0; i < socketY.Length; i++)
            Assert(Math.Abs(Y4NGZCompany.Facility.Security.AlarmPose.TopFromSocket(socketY[i], socketHeight[i]) - expectedTop[i]) <= 0.0001f,
                $"AlarmSocketTopUsesSocketHeight failed: socketY={socketY[i]} socketHeight={socketHeight[i]} expectedTop={expectedTop[i]} (socket-height regression).");
    }

    private static void AssertContains(string value, string expected) =>
        Assert(value.Contains(expected, StringComparison.Ordinal), "Missing: " + expected);

    private static void AssertDoesNotContain(string value, string expected) =>
        Assert(!value.Contains(expected, StringComparison.Ordinal), "Unexpected: " + expected);

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
