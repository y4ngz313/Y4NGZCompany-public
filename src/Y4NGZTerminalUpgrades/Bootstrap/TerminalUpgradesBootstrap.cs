using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.MonitorRow;

namespace Y4NGZCompany.Bootstrap
{
    /// <summary>
    /// The command bootstrap (#666): ship upgrades and requisition votes, layout/refits, and
    /// the monitor row. Split out of <c>ShipSystemsBootstrap</c>, whose fuel/power half stayed
    /// in Y4NGZShipSystems; the section names, keys and defaults below are byte-identical to
    /// the ones that bootstrap used to bind, so an existing profile keeps its values through
    /// the one-time import in <c>TerminalUpgradesConfigMigration</c>.
    /// </summary>
    internal static class TerminalUpgradesBootstrap
    {
        internal const string PluginGuid = Y4NGZCore.Lifecycle.ModuleHarmonyIds.TerminalUpgrades;
        internal const string PluginName = "Y4NGZ Terminal + Upgrades";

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
        internal static ConfigEntry<bool> MonitorRowEnabled;
        internal static ConfigEntry<MonitorRowScrollDirection> MonitorRowScrollDirection;
        internal static ConfigEntry<float> MonitorRowMaxFrameBudgetMs;
        internal static ConfigEntry<float> MonitorRowDegradeReArmSeconds;
        internal static ConfigEntry<int> WiderShipUpgradeCost;
        internal static ConfigEntry<int> TwoStoryShipUpgradeCost;
        private static Harmony _harmony;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony)
        {
            Log = Logger;

            // Registered before BindConfig and before the enable check, mirroring the
            // fuel/power bootstrap: Tick() self-guards on Enabled.
            Y4NGZCore.Lifecycle.ModuleTickRegistry.RegisterTick(
                Y4NGZCore.Lifecycle.ModuleHarmonyIds.TerminalUpgrades,
                Y4NGZCore.Lifecycle.ModuleTickOrder.TerminalUpgrades,
                "TerminalUpgradesBootstrap",
                Tick);

            BindConfig(Config);

            if (!Enabled.Value)
            {
                Log.LogInfo($"{PluginName} disabled by config.");
                return;
            }

            // #610: publish the claim predicate for this plugin's monitor materials before
            // anything can scan the wall.
            ShipSystemsMonitorClaims.EnsureProbeRegistered();

            _harmony = harmony ?? new Harmony(PluginGuid);

            // #610: the ship-layout fan-out is a publication; this assembly's layout
            // consumers subscribe before the first refit can publish.
            ShipLayoutRefresh.EnsureSubscriptions();

            _harmony.PatchAll(typeof(CommandPatches));

            // #429: only after our own PatchAll, so Wider Ship Mod / 2 Story Ship's soft
            // dependency ordering never races us for the ship-layout patch sites.
            ShipLayoutModIntegration.NeutralizeInstalledShipModPatches();
            ShipLayoutModIntegration.InstallCustomPostersLayoutBridge(_harmony);

            ShipCommandController.EnsureInstance();

            TerminalUpgradesModuleProviders.EnsureRegistered();

            Log.LogInfo($"{PluginName} loaded.");
        }

        internal static void Shutdown()
        {
            ShipCommandController.Instance?.Shutdown();
        }

        internal static void Tick()
        {
            if (Enabled != null && !Enabled.Value)
                return;

            ShipCommandController.EnsureInstance();
            ShipCommandController.Instance?.Tick();
        }

        private static void BindConfig(ConfigFile Config)
        {
            const string SharedSection = "77 - Terminal Upgrades - Shared";
            const string PriceSection = "77 - Ship Upgrades - Prices";
            const string RequisitionSection = "77 - Ship Upgrades - Requisition";
            const string MonitorRowSection = "78 - Ship Systems - Monitor Row";

            Enabled = Config.Bind(SharedSection, "Enabled", true, "Master toggle for the terminal + upgrades plugin's upgrade, layout and monitor-row systems.");
            VerboseLogging = Config.Bind(SharedSection, "Verbose Logging", false, "Log detailed upgrade, layout and vote state changes.");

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

            MonitorRowEnabled = Config.Bind(
                MonitorRowSection,
                "Enabled",
                true,
                "Show the travelling LANDING / TAKING OFF ribbon on the top ship monitors " +
                "during descent and ascent. Since #659 this is the only monitor content " +
                "this plugin draws.");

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
        }
    }
}
