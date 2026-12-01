// Embedded alongside PowerContractRuntime: all decisions below call source-selected production.
using System;
using UnityEngine;
using Unity.Netcode;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Cameras;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.ShipSystems;

public static class PowerContractRows
{
    public static void RemoteAllowedWithShipSystems()
    {
        Reset();
        Check(CCTVShipSystemsBridge.IsAvailable, "Ship Systems is chainloaded, so the bridge must read it as installed");
        Check(CCTVShipSystemsBridge.IsShipPowerOnline(), "a powered controller must read online through the registered provider");
        var door = Device(isDoor: true);
        Equal("DOOR OPEN", CctvDeviceCommands.ExecuteFixture(door.Request), "online door command at zero retired power");
        Check(door.Target.isDoorOpen && door.Target.Commands == 1, "online command must actually open the device");
        Equal("ALREADY OPEN", CctvDeviceCommands.ExecuteFixture(door.Request), "device state still guards repeated open");
        Equal(1, door.Target.Commands, "already-open device must not receive another action");

        var turret = Device(isDoor: false);
        Equal("TURRET TEMPORARILY DISABLED", CctvDeviceCommands.ExecuteFixture(turret.Request), "online turret disable at zero retired power");
        Check(!turret.Target.GetComponent<Turret>().turretActive && turret.Target.inCooldown, "disable must reach the vanilla turret action");
        Equal("DEVICE IN COOLDOWN", CctvDeviceCommands.ExecuteFixture(turret.Request), "turret device cooldown remains enforced");
        Equal(1, turret.Target.Commands, "cooldown must not issue another device action");

        var mine = new Landmine();
        Check(MonitorFocus.ExecuteMine(mine, "disable", out string status), "online mine disable refused: " + status);
        Check(!mine.Enabled && mine.ToggleCalls == 1, "online mine disable must reach ToggleMine");
        Check(MonitorFocus.ExecuteMine(mine, "enable", out status), "online mine enable refused: " + status);
        Check(mine.Enabled && mine.ToggleCalls == 2, "online mine enable must reach ToggleMine");
        Equal(0f, ShipSystemsController.Instance.Power, "remote actions must not debit retired power currency");

        door = Device(isDoor: true);
        door.Target.isPoweredOn = false;
        Equal("DOOR UNPOWERED", CctvDeviceCommands.ExecuteFixture(door.Request), "local device power gate remains enforced");
        Equal(0, door.Target.Commands, "unpowered door must not receive an action");
        SurveillanceBootstrap.Config.AllowTargetScanning.Value = false;
        Equal("TARGET COMMANDS DISABLED BY HOST", CctvDeviceCommands.ExecuteFixture(door.Request), "host command setting remains authoritative");

        Reset(provider: false);
        ShipSystemsController.Instance._shipPowerOnline = false;
        Check(CCTVShipSystemsBridge.IsShipPowerOnline(), "with no power provider registered CCTV must read the ship as powered, whatever the controller holds");
        door = Device(isDoor: true);
        Equal("DOOR OPEN", CctvDeviceCommands.ExecuteFixture(door.Request), "CCTV-only install must allow remote doors");
        mine = new Landmine();
        Check(MonitorFocus.ExecuteMine(mine, "off", out status) && !mine.Enabled, "CCTV-only install must allow mine disable: " + status);
        Check(MonitorFocus.ExecuteMine(mine, "on", out status) && mine.Enabled, "CCTV-only install must allow mine enable: " + status);
    }

    public static void RemoteOutageUsesElectricity()
    {
        foreach (bool brokenBattery in new[] { false, true })
        {
            Reset();
            ShipSystemsController.Instance._shipPowerOnline = brokenBattery;
            ShipSystemsController.Instance._batteryBroken = brokenBattery;
            var door = Device(isDoor: true);
            Equal("NO SHIP POWER", CctvDeviceCommands.ExecuteFixture(door.Request), "outage reason must be electricity, not a missing remote-ops API");
            Check(!door.Target.isDoorOpen && door.Target.Commands == 0, "outage must not mutate the door");
            var turret = Device(isDoor: false);
            Equal("NO SHIP POWER", CctvDeviceCommands.ExecuteFixture(turret.Request), "outage must refuse turret device disable");
            Check(turret.Target.GetComponent<Turret>().turretActive && turret.Target.Commands == 0, "outage must not mutate the turret device");
            foreach (string command in new[] { "disable", "enable" })
            {
                var mine = new Landmine { Enabled = command == "disable" };
                bool before = mine.Enabled;
                Check(!MonitorFocus.ExecuteMine(mine, command, out string status), "outage must refuse mine " + command);
                Equal("NO SHIP POWER", status, "mine outage reason");
                Check(mine.Enabled == before && mine.ToggleCalls == 0, "mine outage must not invoke ToggleMine");
            }
            ShipSystemsController.Instance._shipPowerOnline = true;
            ShipSystemsController.Instance._batteryBroken = false;
            Advance(1);
            CctvSquadPing.Target = door.Target.GetComponent<Collider>();
            NetworkManager.Singleton.SpawnManager.SpawnedObjects[door.Target.NetworkObject.NetworkObjectId] = door.Target.NetworkObject;
            Equal("DOOR OPEN", CctvDeviceCommands.ExecuteFixture(door.Request), "restored electricity must allow the same request after cache expiry");
            var recoveredMine = new Landmine();
            Check(MonitorFocus.ExecuteMine(recoveredMine, "disable", out string recoveredStatus) && !recoveredMine.Enabled,
                "restored electricity must allow mine actions: " + recoveredStatus);
        }
    }

    // #1560 S7 R24: LethalCCTV <= 1.3.1 spawns its own client-trusted ship turret when this probe
    // answers true for "Turret". The real refit now exists, so the probe must stay false for it.
    public static void StaleTurretProbeHearsFalse()
    {
        Reset();
        ShipUpgradeState.Owned.Clear();
        try
        {
            ShipUpgradeState.Owned.Add("Turret");
            ShipUpgradeState.Owned.Add("Beacon");
            Check(ShipSystemsApi.HasUpgrade("Beacon"), "[1560-S7-R24] another owned refit must still read true through HasUpgrade");
            Check(!ShipSystemsApi.HasUpgrade("Turret"), "[1560-S7-R24] HasUpgrade(\"Turret\") must be false even when TURRET is owned");
            Check(!ShipSystemsApi.HasUpgrade(" turret "), "[1560-S7-R24] HasUpgrade(\" turret \") must be false: the guard trims and ignores case");
        }
        finally
        {
            ShipUpgradeState.Owned.Clear();
        }
    }

    // Ship Systems' provider answers power from its controller through ShipSystemsApi; the rows
    // drive the controller and CCTV reads power only through Core's facade.
    private sealed class PowerStatus : IShipPowerStatusProvider
    {
        public bool IsShipPowerOnline => ShipSystemsApi.IsShipPowerOnline();
        public bool IsBatteryBroken => ShipSystemsApi.IsBatteryBroken();
        public bool IsRestoreObjectiveActive => false;
        public bool IsRestoreRecoveryActionableInOrbit => false;
        public string RestoreRecoveryObjectiveText => string.Empty;
        public bool IsAnyPlayerHoldingRestoreItem => false;
    }

    private static void Reset(bool provider = true)
    {
        Advance(100);
        ModuleCapabilityRegistry.ResetForTests();
        if (provider)
            ModuleCapabilityRegistry.Register(ModuleCapabilities.ShipPowerStatus, new PowerStatus());
        ShipSystemsController.Instance = new ShipSystemsController();
        SurveillanceBootstrap.Config = new FixtureConfig();
        NetworkManager.Singleton = new NetworkManager();
        StartOfRound.Instance = new StartOfRound();
        CCTVMonitorFeedSync.OperatorId = 0;
        CCTVMonitorFeedSync.IsFeedCctv = true;
        CCTVOperatorStation.OperatorPoseAnchor = new Transform();
        QuadCameraAssignment.AllAssignedCameras = new[] { new CCTVCamera() };
    }

    private static (TerminalAccessibleObject Target, CctvDeviceCommandMessage Request) Device(bool isDoor)
    {
        var target = new TerminalAccessibleObject { isBigDoor = isDoor };
        var collider = new Collider();
        target.gameObject.Attach(target);
        target.gameObject.Attach(collider);
        if (!isDoor) target.gameObject.Attach(new Turret());
        CctvSquadPing.Target = collider;
        NetworkManager.Singleton.SpawnManager.SpawnedObjects[target.NetworkObject.NetworkObjectId] = target.NetworkObject;
        CCTVCamera camera = QuadCameraAssignment.AllAssignedCameras[0];
        return (target, new CctvDeviceCommandMessage
        {
            TargetId = target.NetworkObject.NetworkObjectId, CameraIndex = camera.CameraIndex,
            MapSeed = StartOfRound.Instance.randomMapSeed, CameraPosition = camera.Cam.transform.position,
            Direction = camera.Cam.transform.forward, Code = target.objectCode, Command = isDoor ? "unlock" : "disable"
        });
    }

    private static void Advance(float seconds) { Time.unscaledTime += seconds; Time.realtimeSinceStartup += seconds; }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Equal<T>(T expected, T actual, string message)
    {
        if (!Equals(expected, actual)) throw new InvalidOperationException(message + ": expected '" + expected + "', got '" + actual + "'");
    }
}
