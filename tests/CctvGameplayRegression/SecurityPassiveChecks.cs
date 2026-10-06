using System;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.Facility.Stash;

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
            ContractsBridge.RiskTier = tiers[tierIndex];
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
        ContractsBridge.RiskTier = 'D';
        CctvModuleConfig.CctvSecurityActiveCameraMin = new SecurityTestSetting<int>(4);
        CctvModuleConfig.CctvSecurityProtocolEventsEnabled = new SecurityTestSetting<bool>(true);
        CctvModuleConfig.MainframeEnabled = new SecurityTestSetting<bool>(false);
        CctvModuleConfig.CompanyStashesEnabled = new SecurityTestSetting<bool>(false);
        Check(CctvSecurityDirector.CalculateActiveCameraCount(5, CctvSecurityConfig.Current) == 4,
            "Disabling fixtures must not change camera minimum or active security.");
        SetPassive(true);
        CctvSecurityConfig config = CctvSecurityConfig.Current;
        Check(config.Enabled && config.ProtocolEventsEnabled,
            "Passive cameras must not disable security or protocol configuration.");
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
        Reset(isServer);
        ContractsBridge.RiskTier = 'D';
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
    }

    private static void CheckCameraAlarmOwnership()
    {
        Reset(isServer: true);
        SpawnMainframe(isPhysical: true, isServer: true);
        CctvSecurityDirector.RefreshAlarmTimer(null, "SECURITY CAMERA");
        Check(MainframeSupport.Active.IsAlarmOn && CctvSecurityDirector.IsTimedAlarmActive,
            "An active camera alarm must engage before testing its passive transition.");
        SetPassive(true);
        CctvSecurityDirector.Tick();
        Check(!MainframeSupport.Active.IsAlarmOn && !CctvSecurityDirector.IsTimedAlarmActive,
            "Passive transition must clear its own camera alarm.");

        // The lockout/manual alarm owner explicitly keeps ownership of the mainframe alarm.
        MainframeSupport.Active.SetAlarmServerSide(true);
        CctvSecurityDirector.ReleaseMainframeAlarmOwnership();
        CctvSecurityDirector.Tick();
        CctvSecurityDirector.RefreshAlarmTimer(null, "CAMERA SABOTAGE");
        Check(MainframeSupport.Active.IsAlarmOn && !CctvSecurityDirector.IsTimedAlarmActive,
            "Passive cameras must leave externally-owned mainframe alarms on and reject camera alarms.");

        // A sabotage callback can run before the next Tick clears a stale active bit.
        CctvSecurityCameraState camera = CreateCameras(1)[0];
        camera.IsSecurityActive = true;
        CctvSecurityDirector.OnCameraBroken(camera);
        Check(camera.IsBroken && !CctvSecurityDirector.IsTimedAlarmActive,
            "Breaking a stale active camera while passive must not raise a sabotage alarm.");

        Reset(isServer: false);
        MainframeSupport clientMainframe = SpawnMainframe(isPhysical: true, isServer: true);
        clientMainframe.SetAlarmServerSide(true);
        clientMainframe.SetSecurityAlarmServerSide(40f, "SECURITY CAMERA");
        clientMainframe.IsServer = false;
        SetPassive(true);
        CctvSecurityDirector.Tick();
        CctvSecurityDirector.RefreshAlarmTimer(null, "CAMERA SABOTAGE");
        Check(MainframeSupport.Active.IsAlarmOn && MainframeSupport.Active.SecurityAlarmRemaining == 30f,
            "A client must not write authoritative mainframe alarm state when passive changes.");
    }

    private static void CheckHiddenMainframeAlarmOwner()
    {
        Reset(isServer: true);
        CctvModuleConfig.MainframeEnabled = new SecurityTestSetting<bool>(false);
        MainframeSupport owner = SpawnMainframe(isPhysical: false, isServer: true);
        Check(MainframeSupport.Active == owner && !owner.IsCctvTargetAvailable &&
              !owner.ExecuteCctvCommand("hack").Success &&
              !CctvCommandTargetApi.GetActiveTargets().Exists(target => target.Target == owner),
            "An owner-only mainframe must retain alarm ownership without becoming a hack target.");

        CctvSecurityDirector.RefreshAlarmTimer(null, "CAMERA SABOTAGE");
        float duration = CctvSecurityConfig.Current.AlarmDurationSeconds;
        Check(owner.IsAlarmOn && owner.IsSecurityAlarmActive &&
              owner.SecurityAlarmRemaining == duration && owner.SecurityAlarmReason == "CAMERA SABOTAGE",
            "Physical mainframe disabled must still publish camera alarms to the real network-variable owner.");
        owner.MarkHackedServerRpc();
        owner.MarkLockoutServerRpc();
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
        Check(physical.IsPhysicalMainframe && physical.IsCctvTargetAvailable &&
              physical.ExecuteCctvCommand("hack").Success &&
              CctvCommandTargetApi.GetActiveTargets().Exists(target => target.Target == physical) &&
              !physical.IsAlarmOn && !physical.IsSecurityAlarmActive && !physical.IsHacked,
            "A fresh physical prefab must remain usable despite peer-local false and inherit no prior-round alarm.");
        Reset(isServer: true);
        owner = SpawnMainframe(isPhysical: false, isServer: true);
        Check(!owner.IsAlarmOn && !owner.IsSecurityAlarmActive && !owner.IsHacked,
            "A fresh hidden owner must inherit no prior-round alarm or hacked state.");
    }

    private static MainframeSupport SpawnMainframe(bool isPhysical, bool isServer)
    {
        var mainframe = new MainframeSupport { IsServer = isServer };
        if (!isPhysical)
            mainframe.ConfigureAsAlarmOwner();
        typeof(MainframeSupport).GetMethod("OnEnable",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(mainframe, null);
        mainframe.OnNetworkSpawn();
        return mainframe;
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

    private static void Reset(bool isServer)
    {
        NetworkManager.Singleton = new NetworkManager { IsServer = isServer };
        MainframeSupport oldMainframe = MainframeSupport.Active;
        if (oldMainframe != null)
        {
            oldMainframe.OnNetworkDespawn();
            oldMainframe.OnDestroy();
        }
        CctvSecurityDirector.ResetRound();
        CctvSupportState.ResetRunState();
        StartOfRound.Instance = null;
        RoundManager.Instance = null;
        Time.unscaledTime = 10f;
        Time.frameCount++;
        ContractsBridge.RiskTier = '?';
        ContractsBridge.ContainmentBreach = false;
        CctvDetectionProbe.VisiblePlayer = null;
        SurveillanceBootstrap.Config = new SecurityTestConfig();
        foreach (System.Reflection.FieldInfo field in typeof(CctvModuleConfig).GetFields())
            field.SetValue(null, null);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
