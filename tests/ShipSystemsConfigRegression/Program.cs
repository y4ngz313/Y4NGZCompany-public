using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Unity.Collections;
using Unity.Netcode;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Upgrades.BatteryShield;
using Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf;
using Y4NGZCore.Configuration;
using static Checks;

internal static class Program
{
    private static void Main(string[] args)
    {
        bool terminalDefaultContract = args.Length == 1 && args[0] == "--terminal-default-contract";
        if (!terminalDefaultContract && args.Length != 0 && (args.Length != 2 || args[0] != "--emit-defaults"))
            throw new ArgumentException("Usage: ShipSystemsConfigRegression [--emit-defaults <cfg-path> | --terminal-default-contract]");
        string scratch = Path.Combine(Path.GetTempPath(), "ShipSystemsConfigRegression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            CheckTerminalDefaultContract(scratch);
            if (terminalDefaultContract)
            {
                Console.WriteLine($"PASS {Passed} custom-terminal bound-default and persisted-value checks");
                return;
            }
            CheckSpecialMoonsConfigPersistence(scratch);
            CheckRemovedSettingsPrune(scratch);
            var config = NewConfig(Path.Combine(scratch, "com.y4ngz.company.shipsystems.cfg"));
            ShipSystemsBootstrap.BindForFixture(config);
            CheckDefaults(config);
            config.Save();
            if (args.Length == 2)
            {
                string output = Path.GetFullPath(args[1]);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.Copy(config.ConfigFilePath, output, overwrite: true);
                Console.WriteLine($"Emitted {config.Count} fixed bindings through real BepInEx ConfigFile.Save: {output}");
                Console.WriteLine("Fuel Moon Prices / Fuel Constellations require real detected moons; no generated rows fabricated.");
            }
            CheckPersistedValues(config);
            CheckAuthority();
            CheckFuelOnlyTravelAuthority();
            CheckMasterDisableHandback(queryBeforeCleanup: true);
            CheckMasterDisableHandback(queryBeforeCleanup: false);
            CheckUnreachableNodeHandback();
            CheckSameRoundRestoreDoesNotRetarget();
            CheckStaleTargetAfterRestore();
            CheckClearTargetReleasesStandStop();
            CheckDeferredIndoorHandbackKeepsMovementGateOpen();
            CheckAttackersAndDoors();
            Console.WriteLine($"PASS {Passed} config-binding, host-policy, sabotage-handback, attacker and landing-door checks");
        }
        finally
        {
            NetworkManager.Singleton = null;
            ShipSystemsController.Instance = null;
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static ConfigFile NewConfig(string path) => new ConfigFile(path, false) { SaveOnConfigSet = false };

    private static void CheckTerminalDefaultContract(string scratch)
    {
        const string row = "[S1-R1 CustomTerminalBoundDefaultAndPersistedOff] ";
        string path = Path.Combine(scratch, "terminal-default-contract.cfg");
        File.WriteAllText(path, "[Terminal]\nEnable Custom Terminal = false\n");
        var config = NewConfig(path);
        ShipSystemsBootstrap.BindForFixture(config);
        ConfigEntry<bool> entry = ShipSystemsBootstrap.EnableCustomTerminal;
        Check(entry.DefaultValue is bool enabledByDefault && enabledByDefault,
            row + "custom terminal binds a true default");
        Check(!entry.Value, row + "existing explicit false overrides the custom-terminal default");
        config.Save();
        ShipSystemsBootstrap.BindForFixture(NewConfig(path));
        Check(!ShipSystemsBootstrap.EnableCustomTerminal.Value,
            row + "explicit false remains stored after save and rebind");
    }

    private static void CheckSpecialMoonsConfigPersistence(string scratch)
    {
        const string row = "[F5-D23-R1 SpecialMoonsConfigPersistence] ";
        const string configured = "Gordion, 41 Experimentation, -GALetry, -Oxyde";
        string path = Path.Combine(scratch, "terminal-special-moons.cfg");
        File.WriteAllText(path, "[Terminal]\nSpecial Moons = " + configured + "\n");
        var config = NewConfig(path);
        ShipSystemsBootstrap.BindForFixture(config);
        Check(ShipSystemsBootstrap.TerminalSpecialMoons.Value == configured,
            row + "saved additions and exclusions override the default without being rewritten");
        config.Save();
        config = NewConfig(path);
        ShipSystemsBootstrap.BindForFixture(config);
        Check(ShipSystemsBootstrap.TerminalSpecialMoons.Value == configured,
            row + "additions and exclusions survive save and rebind");
        ShipSystemsBootstrap.TerminalSpecialMoons.Value = string.Empty;
        config.Save();
        ShipSystemsBootstrap.BindForFixture(NewConfig(path));
        Check(ShipSystemsBootstrap.TerminalSpecialMoons.Value == string.Empty,
            row + "an explicitly empty list remains empty rather than restoring named defaults");
    }

    private const string RemovedSettingsFixture =
        "## Settings file was created by plugin ShipSystems v1.0.0\n" +
        "## Plugin GUID: com.y4ngz.company.shipsystems\n\n" +
        "[Compatibility]\n\n# Setting type: String\n# Default value: \n" +
        "Undetected Constellation Entry Fees = Titan=22,Sigurd=9\n\n" +
        "[Debug]\n\n# Setting type: Boolean\n# Default value: false\n" +
        "Battery Placement Dev Tool = true\n\n" +
        "[Fuel]\n\n# Setting type: Single\n# Default value: 100\n" +
        "Tank Capacity = 175\n\n" +
        "[Fuel Constellations]\n\n# Setting type: Single\n# Default value: 22\n" +
        "Titan = 30\n\n" +
        "[Fuel Pricing]\n\n" +
        "Moon Prices by Risk = Company=0,D=8,C=12,B=20,A=28,S=36,Unknown=14\n";

    // A profile that still holds the two settings Ship Systems no longer binds. The startup prune drops exactly
    // those keys, keeps every other value as written and the old file as a backup; a second launch writes nothing.
    private static void CheckRemovedSettingsPrune(string scratch)
    {
        const string row = "[1955-C24-R1 RemovedSettingsPrune] ";
        var entryFees = new ConfigDefinition("Compatibility", "Undetected Constellation Entry Fees");
        var devTool = new ConfigDefinition("Debug", "Battery Placement Dev Tool");
        var titan = new ConfigDefinition("Fuel Constellations", "Titan");
        var tank = new ConfigDefinition("Fuel", "Tank Capacity");
        string folder = Path.Combine(scratch, "removed-settings-prune");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "com.y4ngz.company.shipsystems.cfg");
        File.WriteAllText(path, RemovedSettingsFixture);
        byte[] original = File.ReadAllBytes(path);
        Dictionary<ConfigDefinition, string> before = ConfigValuesFile.Read(path);
        // BepInEx reads the file into unbound entries when it creates the plugin's ConfigFile, before Awake.
        var config = NewConfig(path);

        Check(ShipSystemsConfigPrune.Prune(path), row + "a file holding the removed settings is rewritten");
        Dictionary<ConfigDefinition, string> after = ConfigValuesFile.Read(path);
        Check(!after.ContainsKey(entryFees) && !after.ContainsKey(devTool), row + "both removed settings leave the file");
        Check(after.Count == before.Count - 2
              && after.All(pair => before.TryGetValue(pair.Key, out string value) && value == pair.Value),
            row + "every other entry stays with its value text unchanged");
        Check(after[titan] == "30" && after[tank] == "175"
              && after[new ConfigDefinition("Fuel Pricing", "Moon Prices by Risk")] == "Company=0,D=8,C=12,B=20,A=28,S=36,Unknown=14",
            row + "the generated constellation price and the changed Ship Systems values are kept");
        string[] backups = Directory.GetFiles(folder, "*.bak");
        Check(backups.Length == 1 && File.ReadAllBytes(backups[0]).SequenceEqual(original),
            row + "the old file is kept as one backup");

        byte[] pruned = File.ReadAllBytes(path);
        Check(!ShipSystemsConfigPrune.Prune(path), row + "a second launch finds nothing to remove");
        Check(File.ReadAllBytes(path).SequenceEqual(pruned) && Directory.GetFiles(folder).Length == 2,
            row + "a second launch writes nothing and adds no backup");

        config.Reload();
        ShipSystemsBootstrap.BindForFixture(config);
        config.Save();
        Dictionary<ConfigDefinition, string> saved = ConfigValuesFile.Read(path);
        Check(!saved.ContainsKey(entryFees) && !saved.ContainsKey(devTool) && saved[titan] == "30" && saved[tank] == "175",
            row + "after the reload, the first save writes neither removed setting back and keeps the other values");

        string missing = Path.Combine(folder, "missing.cfg");
        Check(!ShipSystemsConfigPrune.Prune(missing) && !File.Exists(missing), row + "a missing file is no error and is not created");
    }

    private static void CheckDefaults(ConfigFile config)
    {
        // This is the requested public config contract, not source-text or description wording pins.
        (string Section, string Key, object Default)[] expected =
        {
            ("General", "Enabled", true),
            ("General", "Verbose Logging", false),
            ("Terminal", "Enable Custom Terminal", true),
            ("Terminal", "Menu Title", "FORTUNE-93 // MAIN TERMINAL"),
            ("Terminal", "Visible Rows", 14),
            ("Terminal", "Special Moons", "Gordion, Galetry, Oxyde"),
            ("Terminal", "Show Fuel Costs", true),
            ("Terminal", "Upgrade Classification Overrides", ""),
            ("Ship Upgrades", "Wider Ship Enabled", true),
            ("Ship Upgrades", "Wider Ship Price", 500),
            ("Ship Upgrades", "Two-Story Ship Enabled", true),
            ("Ship Upgrades", "Two-Story Ship Price", 600),
            ("Ship Upgrades", "Paint Jobs Enabled", true),
            ("Ship Upgrades", "Paint Jobs Price", 250),
            ("Ship Upgrades", "Battery Shield Enabled", true),
            ("Ship Upgrades", "Battery Shield Price", 400),
            ("Ship Upgrades", "Surge Guard Enabled", true),
            ("Ship Upgrades", "Surge Guard Price", 500),
            ("Ship Upgrades", "Reserve Cell Enabled", true),
            ("Ship Upgrades", "Reserve Cell Price", 600),
            ("Ship Upgrades", "Fuel Efficiency Enabled", true),
            ("Ship Upgrades", "Fuel Efficiency Price", 400),
            ("Ship Upgrades", "Door Capacitor Enabled", true),
            ("Ship Upgrades", "Door Capacitor Price", 300),
            ("Ship Upgrades", "Ship Cameras Enabled", true),
            ("Ship Upgrades", "Ship Cameras Price", 300),
            ("Ship Upgrades", "Flashlight Shelf Enabled", true),
            ("Ship Upgrades", "Flashlight Shelf Price", 200),
            ("Ship Upgrades", "Beacon Enabled", true),
            ("Ship Upgrades", "Beacon Price", 250),
            ("Ship Upgrades", "Beacon Intensity Multiplier", 2f),
            ("Ship Upgrades", "Beacon Range Multiplier", 1.5f),
            ("Ship Upgrades", "Beacon Spin RPM", 12f),
            ("Ship Upgrades", "Turret Enabled", true),
            ("Ship Upgrades", "Turret Price", 900),
            ("Ship Upgrades", "Starting Upgrades", ""),
            ("Turret", "Shot Cooldown Seconds", 7f),
            ("Turret", "Console Reach Metres", 1.5f),
            ("Ship Upgrades: Battery Shield", "Damage Factor", .5f),
            ("Ship Upgrades: Battery Shield", "Attack Interval Factor", 1.5f),
            ("Ship Upgrades: Battery Shield", "Field Visible", true),
            ("Ship Upgrades: Battery Shield", "Hum Volume", .35f),
            ("Ship Upgrades: Flashlight Shelf", "Refill", true),
            ("Fuel", "Enabled", true),
            ("Fuel", "Tank Capacity", 100f),
            ("Fuel Pricing", "Default Constellation Entry Fee", 14f),
            ("Fuel Pricing", "Emergency Moons", "Experimentation,Assurance,Vow"),
            ("Fuel Pricing", "Emergency Moon Price", 0f),
            ("Fuel Pricing", "Free Travel Moons", ""),
            ("Fuel Pricing", "Fuel Only Travel", false),
            ("Fuel Pricing", "Moon Prices by Risk", "Company=0,D=6,C=10,B=18,A=26,S=34,Unknown=12"),
            ("Fuel Items", "Spawn Fuel Items", true),
            ("Fuel Items", "Light Fuel - Fuel Units", 4f),
            ("Fuel Items", "Dense Fuel - Fuel Units", 7f),
            ("Fuel Items", "Natural Fuel - Fuel Units", 12f),
            ("Fuel Items", "Light Fuel - Sell Value", 18),
            ("Fuel Items", "Dense Fuel - Sell Value", 32),
            ("Fuel Items", "Natural Fuel - Sell Value", 55),
            ("Fuel Items", "Light Fuel - Spawn Weight", 12),
            ("Fuel Items", "Dense Fuel - Spawn Weight", 7),
            ("Fuel Items", "Natural Fuel - Spawn Weight", 3),
            ("Fuel Display", "Monitor Enabled", true),
            ("Fuel Display", "Better Monitors Screen", "Screen9"),
            ("Fuel Display", "Vanilla Screen", 1),
            ("Fuel Display", "Countdown Sound Volume", .35f),
            ("Battery", "Hits to Break", 6),
            ("Battery", "Monster Hit Interval", 1.6f),
            ("Battery", "Apparatus Dock Time", 2f),
            ("Battery", "Technician Repair Time", 6f),
            ("Battery", "Max Placement Distance", 30f),
            ("Battery Sabotage", "Sabotage Chance Percent", 25f),
            ("Battery Sabotage", "Additional Nearby Attackers", ""),
            ("Battery Sabotage", "Closed Door Chance Multiplier", 2f),
            ("Battery Sabotage", "Closed Door Retry Chance Percent", .35f),
            ("Battery Sabotage", "Approach Radius", 4.2f),
            ("Battery Sabotage", "Player Distraction Range", 5f),
            ("Battery Sabotage", "Resume Sabotage Distance", 15f),
            ("Battery Sabotage", "Noise Hearing Range", 30f),
            ("Battery Sabotage", "Noise Trigger Cooldown", 20f),
        };
        Check(config.Count == expected.Length, "only the documented fixed bindings appear before moon discovery");
        foreach (var row in expected)
        {
            var definition = new ConfigDefinition(row.Section, row.Key);
            Check(config.ContainsKey(definition), $"bound {row.Section}/{row.Key}");
            ConfigEntryBase entry = config[definition];
            Check(entry.SettingType == row.Default.GetType() && Equals(entry.BoxedValue, row.Default),
                $"fresh type/default {row.Section}/{row.Key}");
        }
        Check(config.Keys.Select(key => key.Section).Distinct().OrderBy(s => s).SequenceEqual(
            new[] { "Battery", "Battery Sabotage", "Fuel", "Fuel Display", "Fuel Items", "Fuel Pricing", "General", "Ship Upgrades", "Ship Upgrades: Battery Shield", "Ship Upgrades: Flashlight Shelf", "Terminal", "Turret" }),
            "only final user-facing sections appear before moon discovery");
        CheckTurretRanges(config);
    }

    // #1560 S7: the host's turret settings are bounded; a cfg edit outside the range is clamped by BepInEx.
    private static void CheckTurretRanges(ConfigFile config)
    {
        const string row = "[1560-S7-R25] ";
        foreach ((string key, float min, float max) in new[]
        {
            ("Shot Cooldown Seconds", 1f, 30f),
            ("Console Reach Metres", 0.5f, 4f),
        })
        {
            ConfigEntryBase entry = config[new ConfigDefinition("Turret", key)];
            var range = entry.Description.AcceptableValues as AcceptableValueRange<float>;
            Check(range != null, row + "Turret/" + key + " must be bound with an AcceptableValueRange<float>");
            Check(range.MinValue == min && range.MaxValue == max,
                row + "Turret/" + key + " range must be " + min + ".." + max + ", got " + range.MinValue + ".." + range.MaxValue);
        }
    }

    private static void CheckPersistedValues(ConfigFile config)
    {
        ShipSystemsBootstrap.Enabled.Value = false;
        ShipSystemsBootstrap.FuelSystemEnabled.Value = false;
        ShipSystemsBootstrap.LightFuelWeight.Value = 0;
        ShipSystemsBootstrap.FuelTankSize.Value = 175f;
        ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.WiderShip).Value = false;
        ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.TwoStoryShip).Value = 0;
        ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.BatteryShield).Value = false;
        BatteryShieldConfig.DamageFactor.Value = .3f;
        BatteryShieldConfig.AttackIntervalFactor.Value = 2f;
        BatteryShieldConfig.FieldVisible.Value = false;
        BatteryShieldConfig.HumVolume.Value = 0f;
        ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.FuelEfficiency).Value = false;
        ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.FuelEfficiency).Value = 325;
        ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.FlashlightShelf).Value = false;
        ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.FlashlightShelf).Value = 125;
        config[new ConfigDefinition("Ship Upgrades: Flashlight Shelf", "Refill")].BoxedValue = false;
        config.Save();
        ShipSystemsBootstrap.BindForFixture(NewConfig(config.ConfigFilePath));
        Check(!ShipSystemsBootstrap.Enabled.Value && !ShipSystemsBootstrap.FuelSystemEnabled.Value,
            "persisted disabled host switches survive real rebind");
        Check(ShipSystemsBootstrap.LightFuelWeight.Value == 0 && ShipSystemsBootstrap.FuelTankSize.Value == 175f,
            "zero spawn weight and custom tank survive real rebind");
        Check(!ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.WiderShip).Value
              && ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.TwoStoryShip).Value == 0,
            "persisted refit availability and zero price survive real rebind");
        Check(!BatteryShieldSettings.Enabled() && BatteryShieldSettings.DamageFactor() == .3f
              && BatteryShieldSettings.AttackIntervalFactor() == 2f && !BatteryShieldSettings.FieldVisible()
              && BatteryShieldSettings.HumVolume() == 0f,
            "persisted shield disable, factors, hidden field and muted hum survive real rebind");
        Check(!ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.FuelEfficiency).Value
              && ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.FuelEfficiency).Value == 325,
            "persisted fuel efficiency availability and price survive real rebind");
        Check(!ShipSystemsBootstrap.GetRefitEnabledEntry(ShipUpgradeId.FlashlightShelf).Value
              && ShipSystemsBootstrap.GetRefitPriceEntry(ShipUpgradeId.FlashlightShelf).Value == 125
              && !FlashlightShelfConfig.HostRefillEnabled,
            "persisted shelf availability, price and refill policy survive real rebind");
        ShipSystemsBootstrap.FuelTankSize.Value = 1f;
        Check(ShipSystemsBootstrap.FuelTankSize.Value == 25f, "tank below supported minimum clamps");
        ShipSystemsBootstrap.LightFuelWeight.Value = -1;
        Check(ShipSystemsBootstrap.LightFuelWeight.Value == 0, "negative item weight clamps to disabled rather than spawning");
        ShipSystemsBootstrap.TerminalVisibleRows.Value = 100;
        Check(ShipSystemsBootstrap.TerminalVisibleRows.Value == 24, "terminal rows above supported maximum clamp");
        BatteryShieldConfig.DamageFactor.Value = 0f;
        Check(BatteryShieldSettings.DamageFactor() == .1f, "shield damage factor below minimum clamps");
        BatteryShieldConfig.DamageFactor.Value = 2f;
        Check(BatteryShieldSettings.DamageFactor() == 1f, "shield damage factor above maximum clamps");
        BatteryShieldConfig.AttackIntervalFactor.Value = .5f;
        Check(BatteryShieldSettings.AttackIntervalFactor() == 1f, "shield interval factor below minimum clamps");
        BatteryShieldConfig.AttackIntervalFactor.Value = 9f;
        Check(BatteryShieldSettings.AttackIntervalFactor() == 5f, "shield interval factor above maximum clamps");
        BatteryShieldConfig.HumVolume.Value = -1f;
        Check(BatteryShieldSettings.HumVolume() == 0f, "shield hum below minimum clamps to muted");
        BatteryShieldConfig.HumVolume.Value = 2f;
        Check(BatteryShieldSettings.HumVolume() == 1f, "shield hum above maximum clamps");
        ConfigEntryBase beaconIntensity = config[new ConfigDefinition("Ship Upgrades", "Beacon Intensity Multiplier")];
        beaconIntensity.BoxedValue = 0f;
        Check((float)beaconIntensity.BoxedValue == 1f, "beacon intensity multiplier below minimum clamps");
        beaconIntensity.BoxedValue = 9f;
        Check((float)beaconIntensity.BoxedValue == 8f, "beacon intensity multiplier above maximum clamps");
        ConfigEntryBase beaconRange = config[new ConfigDefinition("Ship Upgrades", "Beacon Range Multiplier")];
        beaconRange.BoxedValue = 0f;
        Check((float)beaconRange.BoxedValue == 1f, "beacon range multiplier below minimum clamps");
        beaconRange.BoxedValue = 5f;
        Check((float)beaconRange.BoxedValue == 4f, "beacon range multiplier above maximum clamps");
        ConfigEntryBase beaconSpin = config[new ConfigDefinition("Ship Upgrades", "Beacon Spin RPM")];
        beaconSpin.BoxedValue = -1f;
        Check((float)beaconSpin.BoxedValue == 0f, "beacon spin RPM below minimum clamps to still");
        beaconSpin.BoxedValue = 61f;
        Check((float)beaconSpin.BoxedValue == 60f, "beacon spin RPM above maximum clamps");
    }

    private static NetworkManager Peer(bool server) => new NetworkManager { IsListening = true, IsServer = server, IsClient = true };
    private static void Configure(bool general, bool fuel)
    {
        ShipSystemsBootstrap.Enabled.Value = general;
        ShipSystemsBootstrap.FuelSystemEnabled.Value = fuel;
    }

    private static void CheckAuthority()
    {
        NetworkManager.Singleton = null;
        Configure(true, true);
        Check(!ShipSystemsController.IsFuelSystemEnabled(), "no lobby cannot enable fuel from local config");
        var clientManager = Peer(false);
        NetworkManager.Singleton = clientManager;
        var client = new ShipSystemsController();
        ShipSystemsController.Instance = client;
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "unsynced client stays dormant despite enabled local switches");
        client.RequestSnapshot();
        Check(client.Messages.Single().Target == NetworkManager.ServerClientId, "joining client asks the host, not another client");

        var hostManager = Peer(true);
        var host = new ShipSystemsController();
        NetworkManager.Singleton = hostManager;
        Configure(true, true);
        Check(host.SystemsEnabled && host.FuelSystemEnabled, "host enables both systems");
        host.RespondToSnapshot(7);
        var enabledSnapshot = host.Messages.First();
        Check(enabledSnapshot.Target == 7, "late join response targets only the requesting peer");
        NetworkManager.Singleton = clientManager;
        Configure(false, false);
        client.Receive(42, enabledSnapshot.Payload);
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "another client cannot establish host policy");
        client.Receive(0, true, true);
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "truncated initial snapshot cannot activate gameplay");
        client.Receive(0, enabledSnapshot.Payload);
        Check(client.SystemsEnabled && client.FuelSystemEnabled && client.ReceivedFuel == 64f,
            "host enabled overrides locally disabled general and fuel, including late-join state");
        Configure(true, false);
        Check(client.SystemsEnabled && client.FuelSystemEnabled, "client config changes cannot alter received authority");

        NetworkManager.Singleton = hostManager;
        Configure(false, true);
        Check(!host.SystemsEnabled && !host.FuelSystemEnabled, "host master overrides fuel sub-switch");
        host.Messages.Clear();
        UnityEngine.Time.realtimeSinceStartup = 10f;
        host.Periodic();
        var disabledSnapshot = host.Messages.First();
        NetworkManager.Singleton = clientManager;
        Configure(true, true);
        client.Receive(0, disabledSnapshot.Payload);
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "periodic host disable overrides locally enabled client");
        client.Receive(0, true, true);
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "malformed update preserves last complete policy");

        NetworkManager.Singleton = hostManager;
        Configure(true, false);
        host.Messages.Clear();
        UnityEngine.Time.realtimeSinceStartup = 11f;
        host.Periodic();
        Check(host.Messages.Count == 0, "periodic repair respects the broadcast interval");
        UnityEngine.Time.realtimeSinceStartup = 12.5f;
        host.Periodic();
        var fuelOnlyDisabledSnapshot = host.Messages.First();
        Check(host.SystemsEnabled && !host.FuelSystemEnabled, "fuel-only disable leaves host battery policy active");
        host.Receive(0, disabledSnapshot.Payload);
        Check(host.SystemsEnabled && !host.FuelSystemEnabled, "host never accepts replicated policy over its own config");
        NetworkManager.Singleton = clientManager;
        Configure(false, true);
        client.Receive(0, fuelOnlyDisabledSnapshot.Payload);
        Check(client.SystemsEnabled && !client.FuelSystemEnabled, "missed initial response is repaired with host battery-only policy");

        client.ResetPolicy();
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "disconnect reset forgets policy even while manager still listens");
        client.Receive(0, enabledSnapshot.Payload);
        clientManager.IsListening = false;
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "stopped manager cannot retain host policy");
        clientManager.IsListening = true;
        clientManager.CustomMessagingManager = new CustomMessagingManager();
        Check(!client.SystemsEnabled && !client.FuelSystemEnabled, "new lobby messaging manager invalidates previous host policy");
        client.Receive(0, fuelOnlyDisabledSnapshot.Payload);
        Check(client.SystemsEnabled && !client.FuelSystemEnabled, "reconnect adopts the new host policy instead of prior lobby state");
        client.Messages.Clear();
        client.RespondToSnapshot(9);
        Check(client.Messages.Count == 0, "client cannot answer another peer's host-state request");
        NetworkManager.Singleton = hostManager;
        host.ResetPolicy();
        Check(host.SystemsEnabled == ShipSystemsBootstrap.Enabled.Value,
            "clearing replicated shadows does not replace host authority");
    }

    // #1904 D7: Fuel Only Travel is the host's alone. A client follows the value in the host's fuel
    // snapshot, never its own config, and only the host keeps its own credit total.
    private static void CheckFuelOnlyTravelAuthority()
    {
        const string row = "[1904-S1-F6 FuelOnlyTravelFollowsHostAuthority]";
        bool general = ShipSystemsBootstrap.Enabled.Value;
        bool fuel = ShipSystemsBootstrap.FuelSystemEnabled.Value;
        NetworkManager previousManager = NetworkManager.Singleton;
        ShipSystemsController previousInstance = ShipSystemsController.Instance;
        try
        {
            var hostManager = Peer(true);
            var host = new ShipSystemsController();
            NetworkManager.Singleton = hostManager;
            ShipSystemsController.Instance = host;
            Configure(true, true);
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            Check(!host.FuelOnlyTravelActive, row + ": routes keep their prices while the host setting is off");
            Check(ShipSystemsController.ServerAcceptedRouteCredits(300, 1000) == 300,
                row + ": a host with the setting off applies the total the peer charged");
            ShipSystemsBootstrap.FuelOnlyTravel.Value = true;
            Check(host.FuelOnlyTravelActive && ShipSystemsController.IsFuelOnlyTravelActive(), row + ": the host setting frees routes");
            Check(ShipSystemsController.ServerAcceptedRouteCredits(300, 1000) == 1000,
                row + ": an active host keeps its credits whatever total a peer sent");
            Configure(true, false);
            Check(!host.FuelOnlyTravelActive, row + ": with the fuel system off the setting does nothing");
            Configure(false, true);
            Check(!host.FuelOnlyTravelActive, row + ": with ship systems off the setting does nothing");
            ShipSystemsController.Instance = null;
            Configure(true, true);
            Check(ShipSystemsController.IsFuelOnlyTravelActive(), row + ": a host before its controller exists still reads its own setting");

            ShipSystemsController.Instance = host;
            host.RespondToSnapshot(7);
            var freeSnapshot = host.Messages.First();
            Configure(true, false);
            host.Messages.Clear();
            host.RespondToSnapshot(7);
            var fuelOffSnapshot = host.Messages.First();
            Configure(true, true);
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            host.Messages.Clear();
            host.RespondToSnapshot(7);
            var pricedSnapshot = host.Messages.First();

            var clientManager = Peer(false);
            NetworkManager.Singleton = clientManager;
            var client = new ShipSystemsController();
            ShipSystemsController.Instance = client;
            ShipSystemsBootstrap.FuelOnlyTravel.Value = true;
            Check(!client.FuelOnlyTravelActive && !ShipSystemsController.IsFuelOnlyTravelActive(),
                row + ": a client waiting for the host's snapshot cannot free routes with its own setting");
            client.Receive(0, pricedSnapshot.Payload);
            Check(!client.FuelOnlyTravelActive, row + ": a client's own setting cannot free routes the host prices");
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            client.Receive(0, freeSnapshot.Payload);
            Check(client.FuelOnlyTravelActive && ShipSystemsController.IsFuelOnlyTravelActive(),
                row + ": a client shows the host's free routes even with its own setting off");
            Check(ShipSystemsController.ServerAcceptedRouteCredits(300, 1000) == 300,
                row + ": a client never rewrites the credit total it sends");
            client.Receive(42, pricedSnapshot.Payload);
            Check(client.FuelOnlyTravelActive, row + ": another client cannot turn the host's setting off");
            client.Receive(0, fuelOffSnapshot.Payload);
            Check(!client.FuelOnlyTravelActive, row + ": a host with the fuel system off frees no route for its clients");
            client.Receive(0, freeSnapshot.Payload);
            client.Receive(0, freeSnapshot.Payload.Take(freeSnapshot.Payload.Length - 1).ToArray());
            Check(client.FuelSystemEnabled && !client.FuelOnlyTravelActive,
                row + ": a host built before the setting sends no value, and its routes keep their prices");
            client.Receive(0, freeSnapshot.Payload);
            client.ResetPolicy();
            Check(!client.FuelOnlyTravelActive, row + ": a disconnect forgets the host's setting");
            client.Receive(0, freeSnapshot.Payload);
            clientManager.CustomMessagingManager = new CustomMessagingManager();
            Check(!client.FuelOnlyTravelActive, row + ": a new lobby forgets the previous host's setting");
        }
        finally
        {
            ShipSystemsBootstrap.FuelOnlyTravel.Value = false;
            ShipSystemsController.Instance = previousInstance;
            NetworkManager.Singleton = previousManager;
            Configure(general, fuel);
        }
    }

    private static void CheckMasterDisableHandback(bool queryBeforeCleanup)
    {
        string row = queryBeforeCleanup
            ? "master-disable query-before-cleanup"
            : "master-disable cleanup-before-query";
        CheckWithStoppedMasked(row, (controller, masked, drive) =>
        {
            UnityEngine.Vector3 batteryStand = masked.destination;
            masked.stareAtTransform = new UnityEngine.Transform();

            Configure(false, true);
            // Availability is a controller/world boundary; SystemsEnabled itself is the real host policy.
            controller.BatteryAvailable = false;
            Check(!controller.SystemsEnabled && !controller.BatteryBroken, row + ": host disables healthy battery");
            if (queryBeforeCleanup)
                Check(!BatterySabotageDirector.IsBatteryTargetActive(masked), row + ": early query drops target");
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);
            Check(drive(masked), row + ": production prefix returns control to vanilla");
            Check(!masked.agent.isStopped, row + ": stopped Masked resumes vanilla movement");
            Check(masked.SearchStarts == 1 && masked.searchForPlayers.inProgress &&
                  (masked.SearchStart - RoundManager.Instance.outsideAINodes[0].transform.position).sqrMagnitude == 0f,
                row + ": vanilla search restarts away from battery");
            Check(masked.stareAtTransform == null && masked.StopLookingCalls == 1,
                row + ": hand-back left the stare on a player or did not stop looking exactly once");
            Check((masked.destination - batteryStand).sqrMagnitude > .01f,
                row + ": hand-back retained the battery stand destination");
            Check(!BatterySabotageDirector.IsBatteryTargetActive(masked) &&
                  !BatterySabotageDirector.TryHandBackMaskedToVanilla(masked),
                row + ": handback is consumed without reacquiring battery");
        });
    }

    private static void CheckUnreachableNodeHandback()
    {
        string row = "hand-back no reachable outside node";
        CheckWithStoppedMasked(row, (controller, masked, drive) =>
        {
            UnityEngine.Vector3 batteryStand = masked.destination;
            // Displacement after the stand stop distinguishes the current position from the stale destination.
            masked.transform.position = batteryStand + new UnityEngine.Vector3(2f, 0f, 0f);
            masked.stareAtTransform = new UnityEngine.Transform();
            masked.CheckedPathsUnreachable = true;
            Configure(false, true);
            controller.BatteryAvailable = false;
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);

            Check(drive(masked), row + ": unreachable outside nodes kept the battery driver active");
            Check(!masked.agent.isStopped, row + ": unreachable outside nodes left the stand stop applied");
            Check(masked.SearchStarts == 1 && masked.searchForPlayers.inProgress &&
                  (masked.SearchStart - masked.transform.position).sqrMagnitude == 0f,
                row + ": unreachable outside nodes did not start exactly one local vanilla search");
            Check((masked.destination - masked.transform.position).sqrMagnitude == 0f &&
                  (masked.destination - batteryStand).sqrMagnitude > .01f,
                row + ": unreachable-node hand-back kept the battery stand instead of the current position");
            Check(masked.moveTowardsDestination,
                row + ": unreachable-node hand-back closed vanilla's movement gate; a chase acquired before the search picks a node would never move");
            Check(masked.stareAtTransform == null && masked.StopLookingCalls == 1,
                row + ": unreachable-node hand-back left the stare on a player or did not stop looking exactly once");
        });
    }

    private static void CheckSameRoundRestoreDoesNotRetarget()
    {
        string row = "same-round restore no re-target";
        CheckWithStoppedMasked(row, (controller, masked, drive) =>
        {
            controller.BatteryBroken = true;
            controller.BatteryAvailable = false;
            controller.BatteryBreakSpentThisRound = true;
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);
            Check(drive(masked), row + ": battery break kept the battery driver active");
            Check(!masked.agent.isStopped, row + ": battery break left the stand stop applied");
            Check(masked.SearchStarts == 1 && masked.searchForPlayers.inProgress &&
                  (masked.SearchStart - RoundManager.Instance.outsideAINodes[0].transform.position).sqrMagnitude == 0f,
                row + ": battery break did not start exactly one outside vanilla search");

            controller.BatteryBroken = false;
            controller.BatteryAvailable = true;
            controller.BatteryBreakSpentThisRound = true;
            Configure(true, true);
            Check(!BatterySabotageDirector.TryForceBatteryTarget(masked),
                row + ": force reacquired the battery after a same-round restore");
            Check(!BatterySabotageDirector.TryRollBatteryTarget(masked),
                row + ": roll reacquired the battery after a same-round restore");
            Check(!BatterySabotageDirector.IsBatteryTargetActive(masked),
                row + ": restored battery retained an active target");
            Check(drive(masked), row + ": restored battery resumed the battery driver");
            Check(!masked.agent.isStopped, row + ": restored battery left the stand stop applied");
            Check(masked.SearchStarts == 1 && masked.searchForPlayers.inProgress,
                row + ": restore forced a second vanilla search restart");
        });
    }

    private static void CheckStaleTargetAfterRestore()
    {
        string row = "same-round restore stale target";
        CheckWithStoppedMasked(row, (controller, masked, drive) =>
        {
            UnityEngine.Vector3 batteryStand = masked.destination;
            controller.BatteryAvailable = true;
            controller.BatteryBroken = false;
            controller.BatteryBreakSpentThisRound = true;
            // Deliberately omit ClearAllBatteryTargets: the prefix must drop the surviving target itself.
            Check(drive(masked), row + ": stale battery target kept driving after a same-round restore");
            Check(!BatterySabotageDirector.IsBatteryTargetActive(masked),
                row + ": same-round restore retained the stale battery target");
            Check(!masked.agent.isStopped, row + ": stale target hand-back left the stand stop applied");
            Check((masked.destination - batteryStand).sqrMagnitude > .01f,
                row + ": stale target hand-back retained the battery stand destination");
            Check(masked.SearchStarts == 1 && masked.searchForPlayers.inProgress &&
                  (masked.SearchStart - RoundManager.Instance.outsideAINodes[0].transform.position).sqrMagnitude == 0f,
                row + ": stale target after restore did not start an outside vanilla search");
        });
    }

    private static void CheckClearTargetReleasesStandStop()
    {
        string row = "clear-target without hand-back";
        CheckWithStoppedMasked(row, (controller, masked, drive) =>
        {
            BatterySabotageDirector.ClearBatteryTarget(masked);
            Check(drive(masked), row + ": ClearBatteryTarget kept the battery driver active");
            Check(!masked.agent.isStopped, row + ": ClearBatteryTarget left the stand stop applied");
            Check(masked.moveTowardsDestination,
                row + ": release closed vanilla's movement gate; a chase acquired next would never move");
        });
    }

    private static void CheckDeferredIndoorHandbackKeepsMovementGateOpen()
    {
        string row = "deferred indoor hand-back keeps vanilla's movement gate open";
        CheckWithMaskedBatteryTarget(row, (controller, masked, drive) =>
        {
            UnityEngine.Vector3 batteryStand = UnityEngine.Vector3.zero;
            masked.transform.position = batteryStand + new UnityEngine.Vector3(10f, 0f, 0f);
            Check(!drive(masked) && !masked.agent.isStopped &&
                  (masked.destination - batteryStand).sqrMagnitude < .01f,
                row + ": approach did not submit the battery stand destination without stopping");
            int searchStarts = masked.SearchStarts;
            BatterySabotageDirector.ClearAllBatteryTargets(handBackToVanilla: true);
            masked.isOutside = false;

            Check(drive(masked), row + ": deferred indoor hand-back kept the battery driver active");
            Check(masked.SearchStarts == searchStarts,
                row + ": deferred indoor hand-back started a vanilla search before returning outside");
            Check((masked.destination - masked.transform.position).sqrMagnitude < .01f &&
                  (masked.destination - batteryStand).sqrMagnitude > .01f,
                row + ": deferred indoor hand-back retained the battery stand destination instead of the current position");
            Check(masked.moveTowardsDestination,
                row + ": deferred indoor hand-back closed vanilla's movement gate; a chase acquired next would never move");
        });
    }

    private static void CheckWithStoppedMasked(string row,
        Action<ShipSystemsController, MaskedPlayerEnemy, Func<MaskedPlayerEnemy, bool>> check)
    {
        CheckWithMaskedBatteryTarget(row, (controller, masked, drive) =>
        {
            Check(!drive(masked) && masked.agent.isStopped && !masked.searchForPlayers.inProgress,
                row + ": production driver did not stop Masked on battery stand");
            check(controller, masked, drive);
        });
    }

    private static void CheckWithMaskedBatteryTarget(string row,
        Action<ShipSystemsController, MaskedPlayerEnemy, Func<MaskedPlayerEnemy, bool>> check)
    {
        bool general = ShipSystemsBootstrap.Enabled.Value;
        bool fuel = ShipSystemsBootstrap.FuelSystemEnabled.Value;
        var masked = new MaskedPlayerEnemy();
        try
        {
            Configure(true, true);
            NetworkManager.Singleton = new NetworkManager { IsListening = true, IsServer = true };
            var controller = new ShipSystemsController { BatteryAvailable = true };
            ShipSystemsController.Instance = controller;
            StartOfRound.Instance = new StartOfRound();
            var roamingNode = new UnityEngine.GameObject();
            roamingNode.transform.position = new UnityEngine.Vector3(40f, 0f, 0f);
            RoundManager.Instance = new RoundManager { outsideAINodes = new[] { roamingNode } };
            RoundManager.Instance.SpawnedEnemies.Add(masked);
            var drive = (Func<MaskedPlayerEnemy, bool>)Delegate.CreateDelegate(
                typeof(Func<MaskedPlayerEnemy, bool>),
                HarmonyLib.AccessTools.Method(typeof(BatterySabotagePatches), "DriveMaskedBatteryTarget"));
            Check(BatterySabotageDirector.TryForceBatteryTarget(masked),
                row + ": could not acquire a battery target");
            check(controller, masked, drive);
        }
        finally
        {
            masked.isEnemyDead = true;
            BatterySabotageDirector.CleanupDeadEnemies();
            ShipSystemsController.Instance = null;
            StartOfRound.Instance = null;
            RoundManager.Instance = null;
            NetworkManager.Singleton = null;
            Configure(general, fuel);
        }
    }

    private static void CheckAttackersAndDoors()
    {
        Check(BatteryAttackerNames.Matches(" Nutcracker, JesterAI ", "nutcracker", "OtherAI"), "name match");
        Check(BatteryAttackerNames.Matches(" Nutcracker, JesterAI ", "Jack", "JesterAI"), "class match");
        Check(!BatteryAttackerNames.Matches("Nut", "Nutcracker", "OtherAI"), "no substring match");
        Check(!BatteryAttackerNames.Matches("", "Nutcracker", "OtherAI"), "cache clear");
        var native = new Doors();
        int fired = 0;
        var observed = FuelLandingDoorSequence.Observe(native, () => native.Closed, () => fired++);
        Check(observed.MoveNext() && ReferenceEquals(observed.Current, native.First) && fired == 0, "preserve pre-open yield");
        Check(observed.MoveNext() && ReferenceEquals(observed.Current, native.AfterOpen) && fired == 1, "notify at doors before native wait");
        Check(observed.MoveNext() && fired == 1, "no duplicate callback");
        Check(!observed.MoveNext() && native.Disposed, "dispose native");
        native = new Doors();
        observed = FuelLandingDoorSequence.Observe(native, () => native.Closed, () => { });
        observed.MoveNext();
        ((IDisposable)observed).Dispose();
        Check(native.Disposed, "cancel disposes native");
    }

    private sealed class Doors : IEnumerator, IDisposable
    {
        private int _step;
        internal bool Closed = true, Disposed;
        internal readonly object First = new object(), AfterOpen = new object();
        public object Current { get; private set; }
        public bool MoveNext()
        {
            _step++;
            if (_step == 1) { Current = First; return true; }
            if (_step == 2) { Closed = false; Current = AfterOpen; return true; }
            return _step == 3;
        }
        public void Reset() => throw new NotSupportedException();
        public void Dispose() => Disposed = true;
    }
}
