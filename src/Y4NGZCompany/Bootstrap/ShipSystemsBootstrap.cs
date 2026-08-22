using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.Bootstrap
{
    internal static class ShipSystemsBootstrap
    {
        internal const string PluginGuid = Y4NGZCompany.Plugin.Guid;
        internal const string PluginName = "Y4NGZ Ship Systems";
        internal const string PluginVersion = "0.1.9";

        internal static object Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> VerboseLogging;
        internal static ConfigEntry<int> ShipUpgradeCost;
        internal static ConfigEntry<int> TurretUpgradeCost;
        internal static ConfigEntry<bool> EnableRequisitionVotes;
        internal static ConfigEntry<float> RequisitionPopupDelay;
        internal static ConfigEntry<float> OrbitFallbackDelay;
        internal static ConfigEntry<float> RequisitionVoteSeconds;
        internal static ConfigEntry<int> RequisitionOptionCount;
        internal static ConfigEntry<float> BasePowerCapacity;
        internal static ConfigEntry<float> FloodlightPassiveDrainPerMinute;
        internal static ConfigEntry<float> TerminalBootPowerCost;
        internal static ConfigEntry<float> HangarDoorPowerCost;
        internal static ConfigEntry<float> TurretShotPowerCostPercent;
        internal static ConfigEntry<float> PowerRegenerationPercentPerTwoSeconds;
        internal static ConfigEntry<bool> EnablePowerMonitorDisplay;
        internal static ConfigEntry<bool> FuelSystemEnabled;
        internal static ConfigEntry<float> FuelTankSize;
        internal static ConfigEntry<string> MoonFuelCostByTier;
        internal static ConfigEntry<float> DefaultConstellationEntryFuelCost;
        internal static ConfigEntry<string> ConstellationEntryFuelCostByName;
        internal static ConfigEntry<string> EmergencyMoonNameContains;
        internal static ConfigEntry<float> EmergencyMoonFuelCost;
        internal static ConfigEntry<float> FuelSourceChancePercent;
        internal static ConfigEntry<int> FuelSourceFillCount;
        internal static ConfigEntry<float> FuelPumpFillSeconds;
        internal static ConfigEntry<float> FuelPumpStallChancePercent;
        internal static ConfigEntry<float> FuelPumpFuelAmount;
        internal static ConfigEntry<int> FuelPumpPrice;
        internal static ConfigEntry<string> FuelLootFuelValues;
        internal static ConfigEntry<string> FuelLootScrapValues;
        internal static ConfigEntry<bool> EnableFuelLootSpawnInjection;
        internal static ConfigEntry<bool> EnableFuelMonitorDisplay;
        internal static ConfigEntry<bool> MonitorRowEnabled;
        internal static ConfigEntry<float> MonitorRowPageDwellSeconds;
        internal static ConfigEntry<MonitorRowScrollDirection> MonitorRowScrollDirection;
        internal static ConfigEntry<MonitorRowOrbitContent> MonitorRowOrbitContent;
        internal static ConfigEntry<MonitorRowLandedContent> MonitorRowLandedContent;
        internal static ConfigEntry<MonitorRowBelts> MonitorRowBelts;
        internal static ConfigEntry<string> MonitorRowPaAnnouncements;
        internal static ConfigEntry<float> MonitorRowMaxFrameBudgetMs;
        internal static ConfigEntry<float> MonitorRowDegradeReArmSeconds;
        internal static ConfigEntry<string> CeremonyRibbonTopText;
        internal static ConfigEntry<string> CeremonyRibbonMiddleText;
        internal static ConfigEntry<float> CeremonyRibbonPixelsPerSecond;
        internal static ConfigEntry<int> WiderShipUpgradeCost;
        internal static ConfigEntry<int> TwoStoryShipUpgradeCost;
        internal static ConfigEntry<int> BatteryHitsToBreak;
        internal static ConfigEntry<int> BatteryHitsToBreakWithPlating;
        internal static ConfigEntry<float> BatteryHitIntervalSeconds;
        internal static ConfigEntry<float> BatterySabotageRadius;
        internal static ConfigEntry<float> BatteryRestoreHoldSeconds;
        internal static ConfigEntry<float> TechnicianRepairHoldSeconds;
        internal static ConfigEntry<float> BatteryDoorClosedTargetChanceMultiplier;
        internal static ConfigEntry<float> BatteryDoorClosedRetargetChancePercent;
        internal static ConfigEntry<float> BatterySabotageTargetChancePercent;
        internal static ConfigEntry<float> BatterySabotageInterruptRange;
        internal static ConfigEntry<float> BatterySabotageReleaseDistance;
        private static Harmony _harmony;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony)
        {
            Instance = Y4NGZCompany.Plugin.Instance;
            Log = Logger;
            BindConfig(Config);

            if (!Enabled.Value)
            {
                Log.LogInfo($"{PluginName} disabled by config.");
                return;
            }

            _harmony = harmony ?? new Harmony(PluginGuid);
            EnsureFuelRuntimePrefabsRegistered();

            _harmony.PatchAll(typeof(Y4NGZCompany.ShipSystems.Layout.Patches));
            _harmony.PatchAll(typeof(BatterySabotagePatches));

            // #429: only after our own PatchAll, so Wider Ship Mod / 2 Story Ship's soft
            // dependency ordering never races us for the ship-layout patch sites.
            ShipLayoutModIntegration.NeutralizeInstalledShipModPatches();
            ShipLayoutModIntegration.InstallCustomPostersLayoutBridge(_harmony);

            ShipSystemsController.EnsureInstance();
            Log.LogInfo($"{PluginName} v{PluginVersion} loaded.");
        }

        internal static void Shutdown()
        {
            ShipSystemsController.Instance?.Shutdown();
        }

        internal static void Tick()
        {
            if (Enabled != null && !Enabled.Value)
                return;

            ShipSystemsController.EnsureInstance();
            ShipSystemsController.Instance?.Tick();
        }

        internal static void EnsureFuelRuntimePrefabsRegistered()
        {
            SpareBatteryItemRegistry.EnsureRegistered();
            FuelPumpRegistry.EnsureRegistered();
            FuelLootRegistry.EnsureRegistered();
            FuelSourceSpawner.EnsureRegistered();
            FuelChuteFurnitureRegistry.EnsureRegistered();
        }

        private static void BindConfig(ConfigFile Config)
        {
            const string SharedSection = "78 - Ship Systems - Shared";
            const string PriceSection = "77 - Ship Upgrades - Prices";
            const string RequisitionSection = "77 - Ship Upgrades - Requisition";
            const string PowerSection = "78 - Ship Systems - Power";
            const string FuelSection = "78 - Ship Systems - Fuel";
            const string FuelSourceSection = "78 - Ship Systems - Fuel Sources";
            const string FuelLootSection = "78 - Ship Systems - Fuel Loot";
            const string BatterySection = "78 - Ship Systems - Battery";
            const string MonitorRowSection = "78 - Ship Systems - Monitor Row";
            const string MonitorRowContentSection = "78 - Ship Systems - Monitor Row Content";

            Enabled = Config.Bind(SharedSection, "Enabled", true, "Master toggle for the ship systems plugin.");
            VerboseLogging = Config.Bind(SharedSection, "Verbose Logging", false, "Log detailed ship-system state changes.");

            ShipUpgradeCost = Config.Bind(
                PriceSection,
                "Ship Upgrade Cost",
                300,
                new ConfigDescription("Credit cost for each ship upgrade purchase.", new AcceptableValueRange<int>(0, 5000)));

            TurretUpgradeCost = Config.Bind(
                PriceSection,
                "Turret Upgrade Cost",
                300,
                new ConfigDescription("Credit cost for the roof turret ship upgrade.", new AcceptableValueRange<int>(0, 5000)));

            EnableRequisitionVotes = Config.Bind(
                RequisitionSection,
                "Enable Quota Vote UI",
                false,
                "Legacy quota-completion pop-up. Disabled by default because ship upgrades are now purchased from the terminal home menu.");

            RequisitionPopupDelay = Config.Bind(
                RequisitionSection,
                "Popup Delay Seconds",
                0.1f,
                new ConfigDescription("Seconds after the Company reward display before the requisition vote appears.", new AcceptableValueRange<float>(0f, 12f)));

            OrbitFallbackDelay = Config.Bind(
                RequisitionSection,
                "Orbit Fallback Delay Seconds",
                18f,
                new ConfigDescription("Backup delay after returning to orbit if the Company acceptance hook was missed. Allows monitor/constellation popups to finish first.", new AcceptableValueRange<float>(2f, 60f)));

            RequisitionVoteSeconds = Config.Bind(
                RequisitionSection,
                "Vote Seconds",
                35f,
                new ConfigDescription("Seconds before the requisition vote auto-resolves.", new AcceptableValueRange<float>(8f, 120f)));

            RequisitionOptionCount = Config.Bind(
                RequisitionSection,
                "Option Count",
                3,
                new ConfigDescription("How many upgrade options the Company presents.", new AcceptableValueRange<int>(2, 4)));

            BasePowerCapacity = Config.Bind(
                PowerSection,
                "Base Capacity",
                100f,
                new ConfigDescription("Base ship power capacity.", new AcceptableValueRange<float>(25f, 300f)));

            FloodlightPassiveDrainPerMinute = Config.Bind(
                PowerSection,
                "Floodlight Drain Per Minute",
                0.75f,
                new ConfigDescription("Passive ship power drain while the floodlight is active.", new AcceptableValueRange<float>(0f, 20f)));

            TerminalBootPowerCost = Config.Bind(
                PowerSection,
                "Terminal Boot Cost",
                0.75f,
                new ConfigDescription("Power spent when a crew member boots up the ship terminal.", new AcceptableValueRange<float>(0f, 20f)));

            HangarDoorPowerCost = Config.Bind(
                PowerSection,
                "Hangar Door Toggle Cost",
                1.5f,
                new ConfigDescription("Power spent each time the hangar doors are opened or closed while landed.", new AcceptableValueRange<float>(0f, 25f)));

            TurretShotPowerCostPercent = Config.Bind(
                PowerSection,
                "Turret Shot Cost Percent",
                10f,
                new ConfigDescription("Percent of current ship battery capacity spent by one turret shot.", new AcceptableValueRange<float>(0f, 100f)));

            PowerRegenerationPercentPerTwoSeconds = Config.Bind(
                PowerSection,
                "Regeneration Percent Per 2 Seconds",
                1f,
                new ConfigDescription("Percent of current ship battery capacity regenerated every two seconds while ship power is online.", new AcceptableValueRange<float>(0f, 25f)));

            EnablePowerMonitorDisplay = Config.Bind(
                PowerSection,
                "Enable Power Monitor Display",
                true,
                "Draw the LGU power readout onto a ship monitor.");

            FuelSystemEnabled = Config.Bind(
                FuelSection,
                "Fuel System Enabled",
                true,
                "Master toggle for ship fuel. When the host disables it, routes are never fuel-denied, no fuel loot, pumps, refineries or chute appear, and every fuel readout is hidden. Clients follow the host's setting.");

            FuelTankSize = Config.Bind(
                FuelSection,
                "Tank Size",
                100f,
                new ConfigDescription("Maximum ship fuel in the first fuel-system pass.", new AcceptableValueRange<float>(25f, 300f)));

            MoonFuelCostByTier = Config.Bind(
                FuelSection,
                "Moon Fuel Cost By Tier",
                "Company=0,Emergency=0,D=6,C=10,B=18,A=26,S=34,Unknown=12",
                "Fuel cost by moon risk tier. Keys: Company, Emergency, D, C, B, A, S, Unknown.");

            DefaultConstellationEntryFuelCost = Config.Bind(
                FuelSection,
                "Default Constellation Entry Fuel Cost",
                14f,
                new ConfigDescription("Fuel paid once when switching into a constellation without a configured override.", new AcceptableValueRange<float>(0f, 100f)));

            ConstellationEntryFuelCostByName = Config.Bind(
                FuelSection,
                "Constellation Entry Fuel Cost By Name",
                "",
                "Optional constellation entry overrides, such as \"Orion=12,Atlas=22\".");

            EmergencyMoonNameContains = Config.Bind(
                FuelSection,
                "Emergency Moon Name Contains",
                "Experimentation,Assurance,Vow",
                "Comma-separated moon-name fragments eligible for emergency fuel pricing.");

            EmergencyMoonFuelCost = Config.Bind(
                FuelSection,
                "Emergency Moon Fuel Cost",
                0f,
                new ConfigDescription("Fuel cost for emergency-route moons when fuel is empty.", new AcceptableValueRange<float>(0f, 20f)));

            FuelSourceChancePercent = Config.Bind(
                FuelSourceSection,
                "Fuel Source Chance Percent",
                50f,
                new ConfigDescription("Chance that each constellation marks one moon as a fuel source for the current generation.", new AcceptableValueRange<float>(0f, 100f)));

            FuelSourceFillCount = Config.Bind(
                FuelSourceSection,
                "Source Fill Count",
                3,
                new ConfigDescription("How many pumps one exterior fuel source can fill.", new AcceptableValueRange<int>(1, 6)));

            FuelPumpFillSeconds = Config.Bind(
                FuelSourceSection,
                "Pump Fill Seconds",
                240f,
                new ConfigDescription("Seconds one pump takes to fill at an exterior source.", new AcceptableValueRange<float>(30f, 900f)));

            FuelPumpStallChancePercent = Config.Bind(
                FuelSourceSection,
                "Pump Stall Chance Percent",
                18f,
                new ConfigDescription("Percent chance per minute that a filling pump stalls and needs a restart interaction.", new AcceptableValueRange<float>(0f, 100f)));

            FuelPumpFuelAmount = Config.Bind(
                FuelSourceSection,
                "Filled Pump Fuel Amount",
                30f,
                new ConfigDescription("Fuel added by depositing one filled pump into the chute.", new AcceptableValueRange<float>(1f, 100f)));

            FuelPumpPrice = Config.Bind(
                FuelSourceSection,
                "Pump Price",
                80,
                new ConfigDescription("Store price for one empty fuel pump.", new AcceptableValueRange<int>(0, 1000)));

            FuelLootFuelValues = Config.Bind(
                FuelLootSection,
                "Fuel Values",
                "Small=4,Medium=7,Large=12",
                "Fuel added by each fuel-loot size.");

            FuelLootScrapValues = Config.Bind(
                FuelLootSection,
                "Scrap Values",
                "Small=18,Medium=32,Large=55",
                "Scrap value for each fuel-loot size.");

            EnableFuelLootSpawnInjection = Config.Bind(
                FuelLootSection,
                "Enable Spawn Injection",
                true,
                "Inject fuel loot into level scrap lists at round start.");

            EnableFuelMonitorDisplay = Config.Bind(
                FuelSection,
                "Enable Fuel Monitor Display",
                true,
                "Draw the LGU fuel readout onto the ship monitor. Disabled, that monitor keeps " +
                "the wall's framing as an empty panel and still joins ship-wide broadcasts; " +
                "only the readout itself is gone.");

            MonitorRowEnabled = Config.Bind(
                MonitorRowSection,
                "Enabled",
                true,
                "Use the otherwise-unclaimed top ship monitors as one aligned information board.");

            MonitorRowPageDwellSeconds = Config.Bind(
                MonitorRowSection,
                "PageDwellSeconds",
                6f,
                new ConfigDescription(
                    "Seconds a page is held aligned on the monitor row before the next one sweeps in.",
                    new AcceptableValueRange<float>(1.5f, 60f)));

            MonitorRowScrollDirection = Config.Bind(
                MonitorRowSection,
                "ScrollDirection",
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowScrollDirection.LeftToRight,
                "Direction a page sweeps across the physical monitor row.");

            MonitorRowMaxFrameBudgetMs = Config.Bind(
                MonitorRowSection,
                "MaxFrameBudgetMs",
                0.5f,
                new ConfigDescription(
                    "Slow-tick budget before the row self-limits to a static board.",
                    new AcceptableValueRange<float>(0.01f, 10f)));

            MonitorRowDegradeReArmSeconds = Config.Bind(
                MonitorRowSection,
                "DegradeReArmSeconds",
                60f,
                new ConfigDescription(
                    "Seconds a self-limited monitor row stays a static board before it tries " +
                    "running again. Each further degrade in the same session doubles the wait, " +
                    "up to 480 seconds. A flight-phase change, a new run, or the wall being " +
                    "rebound recovers the row immediately regardless of this interval.",
                    new AcceptableValueRange<float>(5f, 480f)));

            CeremonyRibbonTopText = Config.Bind(
                MonitorRowSection,
                "CeremonyRibbonTopText",
                "REWARDS ★ REWARDS",
                "Ticker-row marquee text while the quota rewards ceremony holds the wall. " +
                "Characters the monitor font cannot draw degrade to plain equivalents or are dropped.");

            CeremonyRibbonMiddleText = Config.Bind(
                MonitorRowSection,
                "CeremonyRibbonMiddleText",
                "AUTHORIZED · QUOTA MET",
                "Middle-row marquee text during the quota rewards ceremony. " +
                "Travels opposite the ticker row; the same glyph rules apply.");

            CeremonyRibbonPixelsPerSecond = Config.Bind(
                MonitorRowSection,
                "CeremonyRibbonPixelsPerSecond",
                110f,
                new ConfigDescription(
                    "Rewards ceremony marquee travel speed, in strip pixels per second.",
                    new AcceptableValueRange<float>(10f, 400f)));

            MonitorRowOrbitContent = Config.Bind(
                MonitorRowContentSection,
                "OrbitContent",
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowOrbitContent.Save |
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowOrbitContent.Crew,
                "Comma-separated flags selecting orbit pages: Save, Crew.");

            MonitorRowLandedContent = Config.Bind(
                MonitorRowContentSection,
                "LandedContent",
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowLandedContent.Crew,
                "Comma-separated flags selecting surface pages: Crew.");

            MonitorRowBelts = Config.Bind(
                MonitorRowContentSection,
                "Belts",
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowBelts.Objective |
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowBelts.Danger |
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowBelts.Escalation |
                Y4NGZCompany.ShipSystems.MonitorRow.MonitorRowBelts.Seraphim,
                "Comma-separated flags selecting which alert belts may take the row: Objective, Danger, Escalation, Seraphim.");

            MonitorRowPaAnnouncements = Config.Bind(
                MonitorRowContentSection,
                "PaAnnouncements",
                string.Empty,
                "Optional Company PA lines separated by |. Each line is split across the row. Empty disables PA pages.");

            WiderShipUpgradeCost = Config.Bind(
                PriceSection,
                "Wider Ship Upgrade Cost",
                500,
                new ConfigDescription("Credit cost for the Wider Ship layout upgrade.", new AcceptableValueRange<int>(0, 5000)));

            TwoStoryShipUpgradeCost = Config.Bind(
                PriceSection,
                "Two-Story Ship Upgrade Cost",
                600,
                new ConfigDescription("Credit cost for the Two-Story Ship layout upgrade.", new AcceptableValueRange<int>(0, 5000)));

            BatteryHitsToBreak = Config.Bind(
                BatterySection,
                "Hits To Break",
                6,
                new ConfigDescription("Physical hits Bundy or masked enemies must land on the battery to break it.", new AcceptableValueRange<int>(1, 30)));

            BatteryHitsToBreakWithPlating = Config.Bind(
                BatterySection,
                "Hits To Break With Plating",
                9,
                new ConfigDescription("Hits required after Battery Plating has been requisitioned.", new AcceptableValueRange<int>(1, 45)));

            BatteryHitIntervalSeconds = Config.Bind(
                BatterySection,
                "Hit Interval Seconds",
                1.6f,
                new ConfigDescription("Seconds between battery hit swings while a saboteur is in contact range.", new AcceptableValueRange<float>(0.8f, 6f)));

            BatterySabotageRadius = Config.Bind(
                BatterySection,
                "Sabotage Radius",
                4.2f,
                new ConfigDescription("How close a Bundy or masked enemy must be to the exterior battery to sabotage it.", new AcceptableValueRange<float>(1f, 12f)));

            BatteryRestoreHoldSeconds = Config.Bind(
                BatterySection,
                "Dock Hold Seconds",
                2f,
                new ConfigDescription("Hold time to dock the apparatus or spare battery into the ship battery socket.", new AcceptableValueRange<float>(0.5f, 12f)));

            BatteryDoorClosedTargetChanceMultiplier = Config.Bind(
                BatterySection,
                "Door Closed Target Chance Multiplier",
                2f,
                new ConfigDescription("Multiplier applied to the sabotage target chance while a player hides in the ship with the hangar door closed.", new AcceptableValueRange<float>(1f, 6f)));

            BatteryDoorClosedRetargetChancePercent = Config.Bind(
                BatterySection,
                "Door Closed Retarget Chance Percent",
                0.35f,
                new ConfigDescription("Percent chance per ambient roll (~1.5s) that a saboteur that ignored the battery reconsiders while players hide in the ship with the door closed.", new AcceptableValueRange<float>(0f, 10f)));

            TechnicianRepairHoldSeconds = Config.Bind(
                BatterySection,
                "Technician Repair Hold Seconds",
                6f,
                new ConfigDescription("Hold time for a Field Mechanic (Technician tree) to repair the broken battery on the ground.", new AcceptableValueRange<float>(1f, 30f)));

            BatterySabotageTargetChancePercent = Config.Bind(
                BatterySection,
                "Sabotage Target Chance Percent",
                25f,
                new ConfigDescription("Chance that a newly spawned Bundy or masked enemy targets the ship battery instead of players.", new AcceptableValueRange<float>(0f, 100f)));

            BatterySabotageInterruptRange = Config.Bind(
                BatterySection,
                "Sabotage Interrupt Range",
                5f,
                new ConfigDescription("A ship-targeting Bundy or masked enemy diverts to a non-ship player this close only if it has line of sight. Bundy is hard-capped at 5m.", new AcceptableValueRange<float>(1f, 30f)));

            BatterySabotageReleaseDistance = Config.Bind(
                BatterySection,
                "Sabotage Release Distance",
                15f,
                new ConfigDescription("After being interrupted, a ship-targeting Bundy or masked enemy returns to the battery when its target reaches this distance or becomes untargetable.", new AcceptableValueRange<float>(2f, 60f)));
        }

    }
}


