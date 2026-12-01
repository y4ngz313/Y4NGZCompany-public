using System;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.Facility.Security.Drone;
using Y4NGZCompany.Facility.Stash;
using static SecurityTestRig;
using static Checks;

internal static class SecurityPassiveChecks
{
    internal static void Run()
    {
        try
        {
            CheckCountTable();
            CheckPositiveMinimumAndIndependentSwitches();
            CheckImmediateSwitchAndReset(isServer: true);
            CheckImmediateSwitchAndReset(isServer: false);
            CheckCameraAlarmOwnership();
            CheckHiddenMainframeAlarmOwner();
            CheckStashCodeAuthority();
            SecurityLadderChecks.Run();
            MainframePasswordBoardChecks.Run();
            MainframeActionChecks.Run();
            SecurityOffChecks.Run();
            RoundSetupSecurityChecks.Run();
            SecurityLegacyHackChecks.Run();
            CheckPassiveSabotageDoesNotTrip();
            CheckContainmentBreachSabotageDoesNotTrip();
            CheckDroneBayWarning();
            Console.WriteLine("CCTV passive camera and fixture-enable behavior checks passed.");
        }
        finally
        {
            Reset(isServer: false);
        }
    }

    private static void CheckCountTable()
    {
        Reset(isServer: true);
        char[] tiers = { 'D', 'C', 'B', 'A', 'S', '?' };
        int[] eligibleCounts = { 1, 5, 24 };
        // Exact pre-switch count contract: known tiers ignore the unknown-tier max of 4.
        int[,] baseline = { { 1, 1, 3 }, { 1, 1, 4 }, { 1, 2, 6 },
                            { 1, 2, 6 }, { 1, 2, 9 }, { 1, 1, 4 } };
        Console.WriteLine("PASSIVE_COUNT tier eligible baseline passiveFalse passiveTrue");
        for (int tierIndex = 0; tierIndex < tiers.Length; tierIndex++)
        {
            SecurityTestContracts.RiskTier = tiers[tierIndex];
            for (int countIndex = 0; countIndex < eligibleCounts.Length; countIndex++)
            {
                int eligible = eligibleCounts[countIndex];
                SetPassive(false);
                int active = CctvSecurityDirector.CalculateActiveCameraCount(eligible, CctvSecurityConfig.Current);
                SetPassive(true);
                int passive = CctvSecurityDirector.CalculateActiveCameraCount(eligible, CctvSecurityConfig.Current);
                int expected = baseline[tierIndex, countIndex];
                Check(active == expected,
                    $"Passive=false changed baseline count: tier={tiers[tierIndex]} eligible={eligible} expected={expected} actual={active}");
                Check(passive == 0,
                    $"Passive=true must override ratio/min: tier={tiers[tierIndex]} eligible={eligible} actual={passive}");
                Console.WriteLine($"PASSIVE_COUNT {tiers[tierIndex]} {eligible} {expected} {active} {passive}");
            }
        }
    }

    private static void CheckPositiveMinimumAndIndependentSwitches()
    {
        Reset(isServer: true);
        SecurityTestContracts.RiskTier = 'D';
        CctvModuleConfig.CctvSecurityActiveCameraMin = new SecurityTestSetting<int>(4);
        CctvModuleConfig.MainframeEnabled = new SecurityTestSetting<bool>(false);
        CctvModuleConfig.CompanyStashesEnabled = new SecurityTestSetting<bool>(false);
        Check(CctvSecurityDirector.CalculateActiveCameraCount(5, CctvSecurityConfig.Current) == 4,
            "Disabling fixtures must not change camera minimum or active security.");
        SetPassive(true);
        CctvSecurityConfig config = CctvSecurityConfig.Current;
        Check(config.Enabled,
            "Passive cameras must not disable security configuration.");
        Check(CctvSecurityDirector.CalculateActiveCameraCount(5, config) == 0,
            "Passive cameras must override a positive minimum of four.");
        Check(CctvSecurityDirector.CalculateActiveCameraCount(0, config) == 0,
            "An empty pool must remain empty while passive.");
        SetPassive(false);
        CctvModuleConfig.CctvSecurityEnabledRiskD = new SecurityTestSetting<bool>(false);
        Check(CctvSecurityDirector.CalculateActiveCameraCount(5, CctvSecurityConfig.Current) == 0,
            "Passive=false must still honor a disabled risk tier.");
        CctvModuleConfig.CctvSecurityEnabledRiskD.Value = true;
        CctvModuleConfig.CctvSecurityEnabled = new SecurityTestSetting<bool>(false);
        Check(CctvSecurityDirector.CalculateActiveCameraCount(5, CctvSecurityConfig.Current) == 0,
            "Passive=false must still honor the master security switch.");
    }

    private static void CheckImmediateSwitchAndReset(bool isServer)
    {
        // The host rolls an active profile and publishes its rotation; a client shows that published set.
        Reset(isServer: true);
        SecurityTestContracts.RiskTier = 'D';
        MainframeSupport carrier = SpawnMainframe(isPhysical: true, isServer: true);
        ArmActiveProfile();
        if (!isServer)
        {
            CctvSecurityDirector.OnCamerasRegistered(CreateCameras(5));
            CctvSecurityDirector.ResetRound();
            NetworkManager.Singleton.IsServer = false;
            carrier.IsServer = false;
            SecurityTripDirector.Tick();
        }
        CctvDetectionProbe.VisiblePlayer = new GameNetcodeStuff.PlayerControllerB();
        CctvSecurityCameraState[] cameras = CreateCameras(5);
        CctvSecurityDirector.OnCamerasRegistered(cameras);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 1, "Baseline registration must activate one of five D cameras.");
        Check(AnySuspicion(cameras), "Visible player must start suspicion before the passive switch.");
        Check(!CctvSecurityDirector.IsDetectionSuppressed, "Baseline detection must be live.");

        // Same frame and time: the previous rotation deadline is still 90 seconds away.
        SetPassive(true);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 0 && !AnySuspicion(cameras),
            $"Effective passive switch must clear active cameras and suspicion immediately (server={isServer}).");
        Check(CctvSecurityDirector.IsDetectionSuppressed,
            "Effective passive switch must invalidate same-frame detection presentation.");
        SetPassive(false);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 1 && !CctvSecurityDirector.IsDetectionSuppressed,
            $"Effective passive release must rotate immediately without waiting 90 seconds (server={isServer}).");

        SetPassive(true);
        CctvSecurityDirector.ResetRound();
        Time.unscaledTime = 1f;
        Time.frameCount++;
        cameras = CreateCameras(5);
        CctvSecurityDirector.OnCamerasRegistered(cameras);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 0 && !AnySuspicion(cameras),
            "A new round must use the current effective passive flag, not prior rotation state.");
        SetPassive(false);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 1, "Round reset must not wedge passive-switch tracking.");
        CheckNoProtocolCancel($"passive switch and round reset (server={isServer})");
    }

    private static void CheckCameraAlarmOwnership()
    {
        Reset(isServer: true);
        SpawnMainframe(isPhysical: true, isServer: true);
        ArmActiveProfile();
        CctvSecurityDirector.RefreshAlarmTimer(null, "SECURITY CAMERA");
        Check(MainframeSupport.Active.IsAlarmOn && CctvSecurityDirector.IsTimedAlarmActive,
            "An active camera alarm must engage before testing its passive transition.");
        SetPassive(true);
        CctvSecurityDirector.Tick();
        Check(!MainframeSupport.Active.IsAlarmOn && !CctvSecurityDirector.IsTimedAlarmActive,
            "Passive transition must clear its own camera alarm.");

        // The manual alarm owner (the mainframe's SetAlarm toggle) keeps ownership of the mainframe alarm.
        MainframeSupport.Active.SetAlarmServerSide(true);
        CctvSecurityDirector.ReleaseMainframeAlarmOwnership();
        CctvSecurityDirector.Tick();
        CctvSecurityDirector.RefreshAlarmTimer(null, "SECURITY CAMERA");
        Check(MainframeSupport.Active.IsAlarmOn && !CctvSecurityDirector.IsTimedAlarmActive,
            "Passive cameras must leave externally-owned mainframe alarms on and reject camera alarms.");
        CheckNoProtocolCancel("host passive transition");

        Reset(isServer: true);
        MainframeSupport clientMainframe = SpawnMainframe(isPhysical: true, isServer: true);
        ArmActiveProfile();
        clientMainframe.SetAlarmServerSide(true);
        clientMainframe.SetSecurityAlarmServerSide(40f, "SECURITY CAMERA");
        NetworkManager.Singleton.IsServer = false;
        clientMainframe.IsServer = false;
        SetPassive(true);
        CctvSecurityDirector.Tick();
        CctvSecurityDirector.RefreshAlarmTimer(null, "SECURITY CAMERA");
        Check(MainframeSupport.Active.IsAlarmOn && MainframeSupport.Active.SecurityAlarmRemaining == 30f,
            "A client must not write authoritative mainframe alarm state when passive changes.");
        CheckNoProtocolCancel("client passive transition");
    }

    // D-A2 makes breaking an active camera a trip. A sabotage callback can run before the next Tick
    // clears a stale active bit, and a passive camera must not charge the player inside one.
    private static void CheckPassiveSabotageDoesNotTrip()
    {
        Reset(isServer: true);
        SpawnMainframe(isPhysical: true, isServer: true);
        ArmActiveProfile();
        AddPlayer(actualClientId: 1, playerClientId: 1, new Vector3(1f, 0f, 1f));
        SetPassive(true);
        CctvSecurityDirector.Tick();
        CctvSecurityCameraState camera = CreateCameras(1)[0];
        camera.IsSecurityActive = true;
        CctvSecurityDirector.OnCameraBroken(camera);
        SecurityProfile profile = CctvSecurityState.Current;
        Check(camera.IsBroken && !CctvSecurityDirector.IsTimedAlarmActive && profile.Trips == 0 && profile.Heat == 0f,
            $"Breaking a stale active camera while passive must not trip: broken={camera.IsBroken} " +
            $"siren={CctvSecurityDirector.IsTimedAlarmActive} trips={profile.Trips} heat={profile.Heat}.");
        CheckNoProtocolCancel("passive sabotage");
    }

    // Containment Breach keeps the rotation running but suppresses hostile security: breaking an
    // active camera is not a trip, while a Mainframe-origin trip (a failed login) still counts.
    private static void CheckContainmentBreachSabotageDoesNotTrip()
    {
        Reset(isServer: true);
        SecurityTestContracts.RiskTier = 'D';
        SpawnMainframe(isPhysical: true, isServer: true);
        ArmActiveProfile();
        AddPlayer(actualClientId: 1, playerClientId: 1, new Vector3(1f, 0f, 1f));
        SecurityTestContracts.ContainmentBreach = true;
        CctvSecurityCameraState[] cameras = CreateCameras(5);
        CctvSecurityDirector.OnCamerasRegistered(cameras);
        CctvSecurityDirector.Tick();
        Check(ActiveCount(cameras) == 1, $"Containment Breach must keep the active rotation: active={ActiveCount(cameras)}.");
        CctvSecurityCameraState active = Array.Find(cameras, camera => camera.IsSecurityActive);
        CctvSecurityDirector.OnCameraBroken(active);
        SecurityProfile profile = CctvSecurityState.Current;
        Check(active.IsBroken && profile.Trips == 0 && profile.Heat == 0f,
            $"Breaking an active camera during Containment Breach must not trip: broken={active.IsBroken} " +
            $"trips={profile.Trips} heat={profile.Heat}.");

        bool counted = SecurityTripDirector.ReportTripServer(1UL, MainframeSupport.Active.transform.position, SecurityTripOrigin.Mainframe);
        profile = CctvSecurityState.Current;
        Check(counted && profile.Trips == 1,
            $"A Mainframe-origin trip must still count during Containment Breach: counted={counted} trips={profile.Trips}.");
        CheckNoProtocolCancel("Containment Breach sabotage");
    }

    private static void CheckHiddenMainframeAlarmOwner()
    {
        Reset(isServer: true);
        CctvModuleConfig.MainframeEnabled = new SecurityTestSetting<bool>(false);
        MainframeSupport owner = SpawnMainframe(isPhysical: false, isServer: true);
        Check(MainframeSupport.Active == owner,
            "An owner-only mainframe must retain alarm ownership.");

        CctvSecurityDirector.RefreshAlarmTimer(null, "SECURITY CAMERA");
        float duration = CctvSecurityConfig.Current.AlarmDurationSeconds;
        Check(owner.IsAlarmOn && owner.IsSecurityAlarmActive &&
              owner.SecurityAlarmRemaining == duration && owner.SecurityAlarmReason == "SECURITY CAMERA",
            "Physical mainframe disabled must still publish camera alarms to the real network-variable owner.");
        owner.MarkHackedServerRpc();
        owner.SilenceSecurityAlarmServerRpc();
        owner.SetAlarmServerRpc(false);
        Check(!owner.IsHacked && !owner.IsLockedOut && owner.IsAlarmOn && owner.IsSecurityAlarmActive,
            "An owner-only mainframe must reject every player hack/control entry point without muting cameras.");

        // Peer-local config cannot change host-selected prefab identity or own alarm writes.
        NetworkManager.Singleton.IsServer = false;
        owner.IsServer = false;
        CctvModuleConfig.MainframeEnabled.Value = true;
        owner.SetAlarmServerSide(false);
        owner.ClearSecurityAlarmServerSide();
        Check(!owner.IsPhysicalMainframe && owner.IsAlarmOn && CctvSecurityDirector.IsTimedAlarmActive,
            "A client must retain the selected hidden owner and cannot clear its authoritative alarm.");
        Time.unscaledTime += duration + 1f;
        Check(!owner.IsSecurityAlarmActive && !CctvSecurityDirector.IsTimedAlarmActive,
            "The owner-only camera timer must expire using the normal alarm clock.");

        Reset(isServer: true);
        CctvModuleConfig.MainframeEnabled = new SecurityTestSetting<bool>(false);
        MainframeSupport physical = SpawnMainframe(isPhysical: true, isServer: false);
        Check(physical.IsPhysicalMainframe &&
              !physical.IsAlarmOn && !physical.IsSecurityAlarmActive && !physical.IsHacked,
            "A fresh physical prefab keeps its identity despite peer-local false and inherits no prior-round alarm.");
        Reset(isServer: true);
        owner = SpawnMainframe(isPhysical: false, isServer: true);
        Check(!owner.IsAlarmOn && !owner.IsSecurityAlarmActive && !owner.IsHacked,
            "A fresh hidden owner must inherit no prior-round alarm or hacked state.");
    }

    private static void CheckStashCodeAuthority()
    {
        Reset(isServer: true);
        CctvModuleConfig.CompanyStashesEnabled = new SecurityTestSetting<bool>(false);
        CctvSupportState.ConfigureStashCodesForRound(3, 1234);
        CheckNoStashCodes("disabled explicit configuration");
        CctvSupportState.FinalizeStashCodesForSpawnedCount(5);
        CheckNoStashCodes("disabled finalization");
        CctvSupportState.RegisterRuntimeStash(new CompanyStashController());
        CheckNoStashCodes("disabled runtime registration");

        CctvModuleConfig.CompanyStashesEnabled.Value = true;
        CctvSupportState.ConfigureStashCodesForRound(2, 1234);
        Check(CctvSupportState.HiddenStashCodes.Length == 3 && CctvSupportState.TryGetAssignedStashCode(1, out _),
            "Enabled stashes must retain assigned codes and decoys.");
        CctvModuleConfig.CompanyStashesEnabled.Value = false;
        CheckNoStashCodes("host disables previously configured stashes");

        Reset(isServer: false);
        CctvModuleConfig.CompanyStashesEnabled = new SecurityTestSetting<bool>(false);
        CompanyStashController stash = new CompanyStashController();
        CctvSupportState.RegisterRuntimeStash(stash);
        Check(CctvSupportState.HiddenStashCodes.Length == 2 && CctvSupportState.TryGetAssignedStashCode(0, out _),
            "Client-local disabled config must not veto a host-spawned runtime stash.");
        CctvSupportState.RegisterRuntimeStash(stash);
        Check(!CctvSupportState.TryGetAssignedStashCode(1, out _),
            "Duplicate registration must not add a stash code.");
        CctvSupportState.FinalizeStashCodesForSpawnedCount(2);
        Check(CctvSupportState.TryGetAssignedStashCode(1, out _),
            "Client-local disabled config must not veto code finalization.");
        CctvSupportState.ResetRunState();
        CheckNoStashCodes("round reset");
    }

    private static void CheckNoStashCodes(string scenario)
    {
        Check(CctvSupportState.HiddenStashCodes.Length == 0 && !CctvSupportState.TryGetAssignedStashCode(0, out _),
            "Stash codes must be zero: " + scenario);
    }

    // #1741 X2: an empty bay pass warns only when the Security Drone is enabled and this round's security is active
    // (a drone rung then launches from a vent), and its summary names every counter so the log says which gate emptied it.
    private static void CheckDroneBayWarning()
    {
        Check(SecurityDroneBayPlacementRules.ShouldWarnNoBays(true, true, 0),
            "Drone bays: no bay with the drone enabled and security active must warn.");
        Check(!SecurityDroneBayPlacementRules.ShouldWarnNoBays(false, true, 0),
            "Drone bays: no bay with the drone disabled must not warn.");
        Check(!SecurityDroneBayPlacementRules.ShouldWarnNoBays(true, false, 0),
            "Drone bays: no bay with security inactive must not warn.");
        Check(!SecurityDroneBayPlacementRules.ShouldWarnNoBays(true, true, 1),
            "Drone bays: a placed bay must not warn.");

        var stats = new DroneBayPassStats
        {
            Requested = 2,
            Placed = 0,
            Candidates = 11,
            SkippedExcluded = 12,
            SkippedEntrance = 13,
            SkippedUnreachable = 14,
            NoFloorSample = 15,
            NoWallHit = 16,
            WallTooNear = 17,
            SameTileSpacing = 18,
            RejectedHeight = 19,
            RejectedStructural = 20,
            RejectedSupportDistance = 21,
            RejectedClearance = 22,
            RejectedNavMesh = 23,
        };
        string summary = SecurityDroneBayPlacementRules.FormatPassSummary(stats);
        string[] expected =
        {
            "Placed 0/2", "candidates 11", "excluded 12", "entrance 13", "unreachable 14", "no-floor-sample 15",
            "no-wall-hit 16", "wall-too-near 17", "same-tile-spacing 18", "height 19", "structural 20",
            "support-distance 21", "clearance 22", "navmesh 23",
        };
        for (int i = 0; i < expected.Length; i++)
            Check(summary.Contains(expected[i]), $"Drone bay summary must contain '{expected[i]}': {summary}");
        Check(!summary.Contains("prefab"), "Drone bay summary must not report a missing prefab when it was found: " + summary);

        stats.PrefabMissing = true;
        string missing = SecurityDroneBayPlacementRules.FormatPassSummary(stats);
        Check(missing.Contains("no bay prefab") && missing.Contains("Placed 0/2"),
            "Drone bay summary must say the bay prefab is missing: " + missing);
    }

    // Passive cameras, sabotage and Containment Breach leave detection allowed, so the director's
    // SECURITY OFF edge must not cancel a lockdown drill (row F1 shows the edge firing).
    private static void CheckNoProtocolCancel(string scenario)
    {
        Check(MainframeProtocolDirector.SecurityDisableCancels == 0,
            $"Passive camera policy must not cancel protocols ({scenario}): cancels={MainframeProtocolDirector.SecurityDisableCancels}.");
    }

    private static CctvSecurityCameraState[] CreateCameras(int count)
    {
        var cameras = new CctvSecurityCameraState[count];
        for (int i = 0; i < count; i++)
        {
            var component = new Component();
            cameras[i] = new CctvSecurityCameraState(i, component, component.transform, "CAM_" + i)
            { HasAlarmFixture = true };
        }
        return cameras;
    }

    private static int ActiveCount(CctvSecurityCameraState[] cameras)
    {
        int count = 0;
        foreach (CctvSecurityCameraState camera in cameras)
            if (camera.IsSecurityActive) count++;
        return count;
    }

    private static bool AnySuspicion(CctvSecurityCameraState[] cameras)
    {
        foreach (CctvSecurityCameraState camera in cameras)
            if (camera.IsSuspiciousForPresentation || camera.DetectionProgressSeconds > 0f) return true;
        return false;
    }

    private static void SetPassive(bool value) => SurveillanceBootstrap.Config.AllCamerasPassive.Value = value;
}
