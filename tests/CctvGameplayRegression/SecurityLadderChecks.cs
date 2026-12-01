using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.Facility.Security.Drone;
using Y4NGZCore.Modules.Security;
using static Checks;

// #1741 rows A (landing lottery), B (heat) and C (trip ladder), run against the linked
// SecurityLottery, CctvSecurityConfig, SecurityHeatModel, SecurityResponseLadder and SecurityTripDirector;
// the #1760 S6 rows also run the MOONS publisher through Core's directory facade.
internal static class SecurityLadderChecks
{
    private static readonly float[] LotteryChances = { 25f, 40f, 55f, 70f, 85f, 50f };

    internal static void Run()
    {
        try
        {
            CheckLotteryDeterminism();
            CheckLotteryBounds();
            CheckTierChance();
            CheckMoonSecurity();
            MoonSecurityPublisherChecks.Run();
            CheckCapTier();
            CheckFirstTrip();
            CheckGraceWindow();
            CheckTripFromPartialHeat();
            CheckCapClamp();
            CheckDecayTiming();
            CheckZeroAndReset();
            CheckDefaultLadder();
            CheckShortLadderRepeatsLastRung();
            CheckComboCaseAndSpaces();
            CheckUnknownKinds();
            CheckEmptyLadder();
            CheckTripFiresRung();
            CheckDroneAlertPerFleetResult();
            CheckRungWithoutDroneLocksPlain();
            CheckNoDroneResponderLocksPlain();
            CheckPlainReLockClearsAlert();
            CheckGraceTripKeepsLock();
        }
        finally
        {
            SecurityTestRig.Reset(isServer: false);
        }
    }

    private static void CheckLotteryDeterminism()
    {
        foreach (float chance in LotteryChances)
        {
            for (int seed = 1; seed <= 500; seed++)
            {
                bool first = SecurityLottery.RollActive(seed, chance);
                bool second = SecurityLottery.RollActive(seed, chance);
                Check(first == second, $"A1 RollActive must repeat for one seed: seed={seed} chance={chance} first={first} second={second}.");
            }
        }
        Pass("A1", "RollActive repeats per seed and chance");
    }

    private static void CheckLotteryBounds()
    {
        for (int seed = 1; seed <= 500; seed++)
        {
            Check(!SecurityLottery.RollActive(seed, 0f), $"A2 chance 0 must never be active: seed={seed}.");
            Check(SecurityLottery.RollActive(seed, 100f), $"A2 chance 100 must always be active: seed={seed}.");
        }
        Pass("A2", "chance 0 never active, 100 always active");
    }

    private static void CheckTierChance()
    {
        SecurityTestRig.Reset(isServer: true);
        char[] tiers = { 'D', 'C', 'B', 'A', 'S', '?' };
        for (int i = 0; i < tiers.Length; i++)
        {
            float chance = CctvSecurityConfig.ResolveActiveChanceForTier(tiers[i]);
            Check(chance == LotteryChances[i],
                $"A3 unbound tier {tiers[i]} must resolve the bound default {LotteryChances[i]}: actual={chance}.");
        }

        // Each tier reads its own key.
        CctvModuleConfig.CctvSecurityActiveChanceRiskD = new SecurityTestSetting<float>(11f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskC = new SecurityTestSetting<float>(12f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskB = new SecurityTestSetting<float>(13f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskA = new SecurityTestSetting<float>(14f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskS = new SecurityTestSetting<float>(15f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskUnknown = new SecurityTestSetting<float>(16f);
        for (int i = 0; i < tiers.Length; i++)
        {
            float chance = CctvSecurityConfig.ResolveActiveChanceForTier(tiers[i]);
            Check(chance == 11f + i, $"A3 tier {tiers[i]} must read its own chance key: expected={11f + i} actual={chance}.");
        }

        double low = ActiveShare(25f), high = ActiveShare(85f);
        Check(low >= 0.22 && low <= 0.28, $"A3 chance 25 must be active on 22-28% of seeds 1-4000: share={low:0.0000}.");
        Check(high >= 0.82 && high <= 0.88, $"A3 chance 85 must be active on 82-88% of seeds 1-4000: share={high:0.0000}.");
        Pass("A3", $"tier chances D25 C40 B55 A70 S85 ?50; share at 25={low:0.000}, at 85={high:0.000}");
    }

    private static double ActiveShare(float chance)
    {
        int active = 0;
        for (int seed = 1; seed <= 4000; seed++)
            if (SecurityLottery.RollActive(seed, chance)) active++;
        return active / 4000.0;
    }

    // #1760 S6: the MOONS page figure is the landing roll's enabled switch and chance, rounded.
    private static void CheckMoonSecurity()
    {
        char[] tiers = { 'D', 'C', 'B', 'A', 'S' };
        string[] letters = { "D", "C", "B", "A", "S" };

        SecurityTestRig.Reset(isServer: false);
        int[] defaults = { 25, 40, 55, 70, 85 };
        for (int i = 0; i < tiers.Length; i++)
            CheckMoon("#1760 S6 default", tiers[i], letters[i], true, defaults[i]);
        Pass("#1760 S6 default", "unbound tiers D25 C40 B55 A70 S85, each enabled");

        CctvModuleConfig.CctvSecurityActiveChanceRiskD = new SecurityTestSetting<float>(11f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskC = new SecurityTestSetting<float>(12f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskB = new SecurityTestSetting<float>(13f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskA = new SecurityTestSetting<float>(14f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskS = new SecurityTestSetting<float>(15f);
        CctvModuleConfig.CctvSecurityActiveChanceRiskUnknown = new SecurityTestSetting<float>(16f);
        for (int i = 0; i < tiers.Length; i++)
            CheckMoon("#1760 S6 own key", tiers[i], letters[i], true, 11 + i);
        CheckMoon("#1760 S6 own key", '?', "?", true, 16);
        Pass("#1760 S6 own key", "each tier reports its own chance key D11 C12 B13 A14 S15 ?16");

        SecurityTestRig.Reset(isServer: false);
        CctvModuleConfig.CctvSecurityEnabledRiskB = new SecurityTestSetting<bool>(false);
        CheckMoon("#1760 S6 tier off", 'B', "B", false, 0);
        CheckMoon("#1760 S6 tier off", 'C', "C", true, 40);
        Pass("#1760 S6 tier off", "Risk B off reports B NONE 0 while C stays enabled at 40");

        SecurityTestRig.Reset(isServer: false);
        CctvModuleConfig.CctvSecurityEnabled = new SecurityTestSetting<bool>(false);
        for (int i = 0; i < tiers.Length; i++)
            CheckMoon("#1760 S6 master off", tiers[i], letters[i], false, 0);
        CheckMoon("#1760 S6 master off", '?', "?", false, 0);
        Pass("#1760 S6 master off", "Security Enabled off reports every tier disabled at 0");

        SecurityTestRig.Reset(isServer: false);
        CheckMoon("#1760 S6 unknown", '?', "?", true, 50);
        Pass("#1760 S6 unknown", "an unresolved tier reports ? with the unknown-risk chance 50");

        CctvModuleConfig.CctvSecurityActiveChanceRiskC = new SecurityTestSetting<float>(37.5f);
        CheckMoon("#1760 S6 rounding", 'C', "C", true, 38);
        Pass("#1760 S6 rounding", "a 37.5 chance reports 38");
    }

    private static void CheckMoon(string row, char tier, string letter, bool enabled, int percent)
    {
        MoonSecurity info = CctvSecurityConfig.ResolveMoonSecurity(tier);
        Check(info.RiskTier == letter && info.EnabledForTier == enabled && info.ActivationChancePercent == percent,
            $"{row} tier '{tier}' must report {letter} enabled={enabled} {percent}%: " +
            $"actual={info.RiskTier} enabled={info.EnabledForTier} {info.ActivationChancePercent}%.");
    }

    private static void CheckCapTier()
    {
        (int stashes, bool enabled, int expected)[] cases =
            { (0, true, 2), (1, true, 2), (2, true, 3), (3, true, 4), (12, true, 4), (3, false, 2) };
        foreach ((int stashes, bool enabled, int expected) in cases)
        {
            int cap = SecurityLottery.CapTierForStashCount(stashes, enabled);
            Check(cap == expected, $"A4 cap for stashes={stashes} enabled={enabled} must be {expected}: actual={cap}.");
        }
        Pass("A4", "cap 2/2/3/4/4 by stash count, 2 with stashes off");
    }

    private static SecurityHeatModel NewHeat() => new SecurityHeatModel(10f, 60f, 0.5f);

    private static void CheckFirstTrip()
    {
        SecurityHeatModel heat = NewHeat();
        bool counted = heat.TryTrip(0f, 4, out int tier);
        Check(counted && heat.Heat == 25f && tier == 1 && heat.HeatTier == 1 && heat.Trips == 1,
            $"B1 first trip must count to heat 25 tier 1: counted={counted} heat={heat.Heat} tier={tier} trips={heat.Trips}.");
        Pass("B1", "first trip counts: heat 25, tier 1, trips 1");
    }

    private static void CheckGraceWindow()
    {
        SecurityHeatModel heat = NewHeat();
        heat.TryTrip(0f, 4, out _);
        bool inGrace = heat.InGrace(9.99f);
        bool counted = heat.TryTrip(9.99f, 4, out int tier);
        Check(inGrace && !counted && heat.Heat == 25f && tier == 1 && heat.Trips == 1,
            $"B2 a trip inside the 10 s grace must not count: inGrace={inGrace} counted={counted} heat={heat.Heat} trips={heat.Trips}.");
        Check(!heat.InGrace(10f), "B2 the grace window must end at exactly 10 s.");
        counted = heat.TryTrip(10f, 4, out tier);
        Check(counted && heat.Heat == 50f && tier == 2 && heat.Trips == 2,
            $"B2 a trip at the end of grace must count: counted={counted} heat={heat.Heat} tier={tier} trips={heat.Trips}.");
        Pass("B2", "grace ignores 9.99 s, counts at 10 s");
    }

    private static void CheckTripFromPartialHeat()
    {
        SecurityHeatModel heat = NewHeat();
        heat.TryTrip(0f, 4, out _);
        heat.TryTrip(10f, 4, out _);
        heat.Tick(96f);
        Check(heat.Heat == 37f, $"B3 heat 50 must decay to 37 at t=96 (delay 60 from t=10, 0.5/s): heat={heat.Heat}.");
        bool counted = heat.TryTrip(96f, 4, out int tier);
        Check(counted && heat.Heat == 50f && tier == 2 && heat.Trips == 3,
            $"B3 a trip from heat 37 must rise to floor(37/25)*25+25=50: counted={counted} heat={heat.Heat} tier={tier}.");
        Pass("B3", "trip from partial heat 37 rises to 50");
    }

    private static void CheckCapClamp()
    {
        SecurityHeatModel heat = NewHeat();
        var heats = new float[3];
        var counted = new bool[3];
        for (int i = 0; i < 3; i++)
        {
            counted[i] = heat.TryTrip(i * 10f, 2, out _);
            heats[i] = heat.Heat;
        }
        Check(counted[0] && counted[1] && counted[2] && heats[0] == 25f && heats[1] == 50f && heats[2] == 50f &&
              heat.HeatTier == 2 && heat.Trips == 3,
            $"B4 cap 2 must clamp heat at 50: heats={heats[0]},{heats[1]},{heats[2]} tier={heat.HeatTier} trips={heat.Trips}.");
        Pass("B4", "cap 2 clamps three trips to 25, 50, 50");
    }

    private static void CheckDecayTiming()
    {
        SecurityHeatModel heat = NewHeat();
        heat.TryTrip(0f, 4, out _);
        heat.Tick(59.9f);
        float at599 = heat.Heat;
        heat.Tick(60f);
        float at60 = heat.Heat;
        heat.Tick(70f);
        float at70 = heat.Heat;
        Check(at599 == 25f && at60 == 25f && at70 == 20f,
            $"B5 decay must start after 60 quiet seconds at 0.5/s: t59.9={at599} t60={at60} t70={at70}.");

        // A counted trip restarts the quiet clock: heat 5 at t=100 rises to 25 and holds to t=160.
        heat.TryTrip(100f, 4, out _);
        heat.Tick(159f);
        float at159 = heat.Heat;
        heat.Tick(161f);
        float at161 = heat.Heat;
        Check(at159 == 25f && at161 == 24.5f,
            $"B5 a trip at t=100 must restart the quiet clock: t159={at159} (expected 25) t161={at161} (expected 24.5).");

        SecurityHeatModel floor = NewHeat();
        floor.TryTrip(0f, 4, out _);
        floor.Tick(200f);
        float at200 = floor.Heat;
        floor.Tick(100000f);
        Check(at200 == 0f && floor.Heat == 0f, $"B5 decay must floor at 0: t200={at200} t100000={floor.Heat}.");
        Pass("B5", "decay holds 60 s, falls 0.5/s, floors at 0, restarts on a trip");
    }

    private static void CheckZeroAndReset()
    {
        SecurityHeatModel heat = NewHeat();
        heat.TryTrip(0f, 4, out _);
        heat.TryTrip(10f, 4, out _);
        heat.Zero();
        heat.Tick(20f);
        Check(heat.Heat == 0f && heat.HeatTier == 0 && heat.Trips == 2,
            $"B6 Zero must drop heat for good and keep trips: heat={heat.Heat} tier={heat.HeatTier} trips={heat.Trips}.");
        heat.Reset();
        Check(heat.Heat == 0f && heat.Trips == 0 && !heat.InGrace(10.5f),
            $"B6 Reset must clear heat, trips and grace: heat={heat.Heat} trips={heat.Trips} inGrace={heat.InGrace(10.5f)}.");
        Pass("B6", "Zero keeps trips; Reset clears heat, trips and grace");
    }

    private static void CheckDefaultLadder()
    {
        Check(CctvSecurityConfig.DefaultTripResponses == "drone,drone+mark,drone+siren,shutdown",
            $"C1 default trip ladder text changed: '{CctvSecurityConfig.DefaultTripResponses}'.");
        SecurityResponseLadder ladder = SecurityResponseLadder.Parse(CctvSecurityConfig.DefaultTripResponses);
        Check(ladder.Count == 4 && ladder.UnknownKinds.Count == 0, $"C1 default ladder must have 4 rungs: count={ladder.Count}.");
        CheckRung("C1", ladder, 1, SecurityResponseKind.Drone);
        CheckRung("C1", ladder, 2, SecurityResponseKind.Drone, SecurityResponseKind.Mark);
        CheckRung("C1", ladder, 3, SecurityResponseKind.Drone, SecurityResponseKind.Siren);
        CheckRung("C1", ladder, 4, SecurityResponseKind.Shutdown);
        CheckRung("C1", ladder, 5, SecurityResponseKind.Shutdown);
        Pass("C1", "default ladder: rung 2 drone+mark, rung 3 drone+siren, rung 4 shutdown, past it shutdown repeats");
    }

    private static void CheckShortLadderRepeatsLastRung()
    {
        SecurityResponseLadder ladder = SecurityResponseLadder.Parse("drone,mark");
        Check(ladder.Count == 2, $"C2 'drone,mark' must have 2 rungs: count={ladder.Count}.");
        CheckRung("C2", ladder, 3, SecurityResponseKind.Mark);
        CheckRung("C2", ladder, 4, SecurityResponseKind.Mark);
        Pass("C2", "tiers past the last rung repeat it");
    }

    private static void CheckComboCaseAndSpaces()
    {
        SecurityResponseLadder ladder = SecurityResponseLadder.Parse(" Mark + SIREN , drone");
        Check(ladder.Count == 2 && ladder.UnknownKinds.Count == 0, $"C3 must parse 2 known rungs: count={ladder.Count} unknown={ladder.UnknownKinds.Count}.");
        CheckRung("C3", ladder, 1, SecurityResponseKind.Mark, SecurityResponseKind.Siren);
        CheckRung("C3", ladder, 2, SecurityResponseKind.Drone);
        Pass("C3", "'+' combos parse case-insensitively with spaces");
    }

    private static void CheckUnknownKinds()
    {
        SecurityResponseLadder ladder = SecurityResponseLadder.Parse("drone,laser+siren,,shutdown");
        Check(ladder.Count == 4, $"C4 must keep the empty rung's position: count={ladder.Count}.");
        CheckRung("C4", ladder, 2, SecurityResponseKind.Siren);
        CheckRung("C4", ladder, 3);
        CheckRung("C4", ladder, 4, SecurityResponseKind.Shutdown);
        Check(ladder.UnknownKinds.Count == 1 && ladder.UnknownKinds[0] == "laser",
            $"C4 unknown kinds must be [laser]: actual=[{string.Join(",", ladder.UnknownKinds)}].");
        Pass("C4", "unknown kinds are skipped and listed; an empty rung has no kinds");
    }

    private static void CheckEmptyLadder()
    {
        foreach (string text in new[] { string.Empty, null, "   " })
        {
            SecurityResponseLadder ladder = SecurityResponseLadder.Parse(text);
            Check(ladder.Count == 0 && ladder.RungKinds(1).Count == 0,
                $"C5 blank text '{text}' must have no rungs: count={ladder.Count} rung1={ladder.RungKinds(1).Count}.");
        }
        Pass("C5", "blank ladder text has no rungs");
    }

    // The ladder the host rolled picks each counted trip's responses: rung 1 marks, rung 2 sounds the siren.
    private static void CheckTripFiresRung()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport carrier = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.ArmActiveProfile(ladder: "mark,siren");
        PlayerControllerB player = SecurityTestRig.AddPlayer(actualClientId: 1, playerClientId: 3, new Vector3(2f, 0f, 2f));
        var camera = new Component();

        SecurityTripDirector.ReportCameraDetectionServer(camera, player);
        Check(SecurityMarkService.Marks.Count == 1 && SecurityMarkService.Marks[0] == (3UL, 1) &&
              !CctvSecurityDirector.IsTimedAlarmActive && CctvSecurityState.Current.Trips == 1,
            $"C6 trip 1 on 'mark,siren' must fire only the mark rung for player 3 at tier 1: marks={DescribeMarks()} " +
            $"siren={CctvSecurityDirector.IsTimedAlarmActive} trips={CctvSecurityState.Current.Trips}.");

        Time.unscaledTime += 10f;
        SecurityTripDirector.ReportCameraDetectionServer(camera, player);
        Check(SecurityMarkService.Marks.Count == 1 && CctvSecurityDirector.IsTimedAlarmActive &&
              carrier.SecurityAlarmReason == "SECURITY CAMERA" && CctvSecurityState.Current.Trips == 2,
            $"C6 trip 2 must fire only the siren rung: marks={DescribeMarks()} siren={CctvSecurityDirector.IsTimedAlarmActive} " +
            $"reason='{carrier.SecurityAlarmReason}' trips={CctvSecurityState.Current.Trips}.");
        Pass("C6", "a rolled 'mark,siren' ladder marks on trip 1 and sounds the siren on trip 2");
    }

    // A counted camera trip's lock carries the drone alert exactly when its drone response sends a drone: a launch
    // from the bay or a vent, a redirected drone or a queued one. A fleet that does nothing leaves a plain lock.
    private static void CheckDroneAlertPerFleetResult()
    {
        (DroneFleetActionKind kind, bool alert)[] cases =
        {
            (DroneFleetActionKind.Launch, true),
            (DroneFleetActionKind.LaunchFromVent, true),
            (DroneFleetActionKind.Retarget, true),
            (DroneFleetActionKind.Queued, true),
            (DroneFleetActionKind.None, false),
        };
        foreach ((DroneFleetActionKind kind, bool alert) in cases)
        {
            var drone = new SecurityTestDroneResponder(kind);
            SecurityResponders.Register(SecurityResponseKind.Drone, drone);
            try
            {
                CctvSecurityCameraState camera = BeginCameraHost("drone", out MainframeSupport carrier, out PlayerControllerB player);
                SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
                Check(drone.Dispatches == 1 && CctvSecurityState.Current.Trips == 1,
                    $"C7 a counted trip on 'drone' must dispatch once ({kind}): dispatches={drone.Dispatches} trips={CctvSecurityState.Current.Trips}.");
                CheckLock("C7", $"a trip whose fleet answers {kind}", camera, carrier, alert);
            }
            finally
            {
                SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
            }
        }
        Pass("C7", "Launch, LaunchFromVent, Retarget and Queued lock the camera with the drone alert; None locks it plainly");
    }

    private static void CheckRungWithoutDroneLocksPlain()
    {
        var drone = new SecurityTestDroneResponder(DroneFleetActionKind.Launch);
        SecurityResponders.Register(SecurityResponseKind.Drone, drone);
        try
        {
            CctvSecurityCameraState camera = BeginCameraHost("mark,siren", out MainframeSupport carrier, out PlayerControllerB player);
            SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
            Check(drone.Dispatches == 0 && SecurityMarkService.Marks.Count == 1,
                $"C8 trip 1 on 'mark,siren' must mark and leave the drone responder alone: dispatches={drone.Dispatches} marks={DescribeMarks()}.");
            CheckLock("C8", "trip 1 on 'mark,siren'", camera, carrier, alert: false);
        }
        finally
        {
            SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
        }
        Pass("C8", "a rung without drone locks the camera plainly and never calls the drone responder");
    }

    private static void CheckNoDroneResponderLocksPlain()
    {
        CctvSecurityCameraState camera = BeginCameraHost("drone", out MainframeSupport carrier, out PlayerControllerB player);
        Check(!SecurityResponders.TryGet(SecurityResponseKind.Drone, out _), "C9 rig: no drone responder may be registered.");
        SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
        Check(CctvSecurityState.Current.Trips == 1, $"C9 the trip must count: trips={CctvSecurityState.Current.Trips}.");
        CheckLock("C9", "a 'drone' trip with no drone responder", camera, carrier, alert: false);
        Pass("C9", "a drone rung with no drone responder registered locks the camera plainly");
    }

    private static void CheckPlainReLockClearsAlert()
    {
        var drone = new SecurityTestDroneResponder(DroneFleetActionKind.Launch);
        SecurityResponders.Register(SecurityResponseKind.Drone, drone);
        try
        {
            CctvSecurityCameraState camera = BeginCameraHost("drone,mark", out MainframeSupport carrier, out PlayerControllerB player);
            SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
            CheckLock("C10", "trip 1 on 'drone,mark'", camera, carrier, alert: true);
            float firstLock = camera.SightingLockUntil;

            Time.unscaledTime += 10f;
            SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
            Check(CctvSecurityState.Current.Trips == 2 && drone.Dispatches == 1 && SecurityMarkService.Marks.Count == 1 &&
                  camera.SightingLockUntil > firstLock,
                $"C10 trip 2 after the grace must fire only the mark rung and lock again: trips={CctvSecurityState.Current.Trips} " +
                $"dispatches={drone.Dispatches} marks={DescribeMarks()} lock {firstLock} -> {camera.SightingLockUntil}.");
            CheckLock("C10", "trip 2 on 'drone,mark'", camera, carrier, alert: false);
        }
        finally
        {
            SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
        }
        Pass("C10", "a plain lock after an alert lock on the same camera carries no drone alert");
    }

    private static void CheckGraceTripKeepsLock()
    {
        var drone = new SecurityTestDroneResponder(DroneFleetActionKind.None);
        SecurityResponders.Register(SecurityResponseKind.Drone, drone);
        try
        {
            CctvSecurityCameraState camera = BeginCameraHost("drone", out MainframeSupport carrier, out PlayerControllerB player);
            SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
            CheckLock("C11", "the counted trip", camera, carrier, alert: false);
            float lockUntil = camera.SightingLockUntil;
            int writes = SecurityPresentationChecks.Writes(carrier);

            // Inside the grace a fleet that would launch must not be asked, so nothing marks the lock.
            drone.Kind = DroneFleetActionKind.Launch;
            Time.unscaledTime += 5f;
            SecurityTripDirector.ReportCameraDetectionServer(camera.CameraComponent, player);
            Check(CctvSecurityState.Current.Trips == 1 && drone.Dispatches == 1,
                $"C11 a trip in the grace must not count or dispatch: trips={CctvSecurityState.Current.Trips} dispatches={drone.Dispatches}.");
            Check(camera.SightingLockUntil == lockUntil && !camera.SightingDroneAlert && SecurityPresentationChecks.Writes(carrier) == writes,
                $"C11 a trip in the grace must write nothing: lock {lockUntil} -> {camera.SightingLockUntil} alert={camera.SightingDroneAlert} " +
                $"writes {writes} -> {SecurityPresentationChecks.Writes(carrier)}.");
            CheckLock("C11", "a trip in the grace", camera, carrier, alert: false);
        }
        finally
        {
            SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
        }
        Pass("C11", "a drone trip inside the grace is not counted, sends nothing and leaves the lock and its entry unwritten");
    }

    // A host on the rolled ladder with player 3 and one registered camera, which only a counted detection trip locks.
    private static CctvSecurityCameraState BeginCameraHost(string ladder, out MainframeSupport carrier, out PlayerControllerB player)
    {
        SecurityTestRig.Reset(isServer: true);
        carrier = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.ArmActiveProfile(ladder: ladder);
        player = SecurityTestRig.AddPlayer(actualClientId: 1, playerClientId: 3, new Vector3(2f, 0f, 2f));
        var component = new Component();
        var camera = new CctvSecurityCameraState(0, component, component.transform, "CAM_0") { HasAlarmFixture = true };
        CctvSecurityDirector.OnCamerasRegistered(new[] { camera });
        Check(camera.SightingLockUntil == 0f && !camera.SightingDroneAlert && carrier.SightingCount == 0,
            $"rig: a registered camera must start with no sighting: lock={camera.SightingLockUntil} alert={camera.SightingDroneAlert} " +
            $"entries={carrier.SightingCount}.");
        return camera;
    }

    // The camera's lock after a counted trip, on the host state and the replicated entry, with the expected drone alert.
    private static void CheckLock(string row, string when, CctvSecurityCameraState camera, MainframeSupport carrier, bool alert)
    {
        float now = MainframeSupport.ServerTimeNow();
        Check(camera.SightingLockUntil > now && camera.SightingOnsetAt == 0f && camera.SightingDroneAlert == alert,
            $"{row} {when} must lock the camera with alert={alert}: lock={camera.SightingLockUntil} now={now} " +
            $"onset={camera.SightingOnsetAt} alert={camera.SightingDroneAlert}.");
        Check(carrier.TryGetSighting(camera.CameraIndex, out CctvSightingEntry entry) && entry.LockUntil == camera.SightingLockUntil &&
              entry.DroneAlert == alert,
            $"{row} {when}: the replicated entry must carry the lock with alert={alert}: lock={entry.LockUntil} alert={entry.DroneAlert}.");
    }

    private static string DescribeMarks()
    {
        var parts = new List<string>();
        foreach ((ulong player, int tier) in SecurityMarkService.Marks)
            parts.Add($"{player}@{tier}");
        return "[" + string.Join(",", parts) + "]";
    }

    private static void CheckRung(string row, SecurityResponseLadder ladder, int tier, params SecurityResponseKind[] expected)
    {
        IReadOnlyList<SecurityResponseKind> actual = ladder.RungKinds(tier);
        bool same = actual.Count == expected.Length;
        for (int i = 0; same && i < expected.Length; i++)
            same = actual[i] == expected[i];
        Check(same, $"{row} rung {tier} must be [{string.Join(",", expected)}]: actual=[{string.Join(",", actual)}].");
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
