using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using System.Linq;
using HarmonyLib;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace Y4NGZCompany.Bootstrap
{
    internal static class TerminalBootstrap
    {
        // #612 task 1.4: the terminal ships in Ship Systems, so its Harmony owner id is
        // Ship Systems' — not the shared com.y4ngz.company every alias used to resolve to.
        public const string PluginGuid = Y4NGZCore.Lifecycle.ModuleHarmonyIds.TerminalUpgrades;
        public const string PluginName = "Y4NGZCompany Terminal";
        public const string PluginVersion = "0.1.1";

        internal static ManualLogSource Log { get; private set; }

        internal static ConfigEntry<bool> EnableCustomTerminal;
        internal static bool CustomPresentationEnabled => EnableCustomTerminal?.Value != false;
        internal static ConfigEntry<string> MenuTitle;
        internal static ConfigEntry<int> VisibleRows;

        private static Harmony _harmony;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony)
        {
            Log = Logger;

            EnableCustomTerminal = Config.Bind(
                "74 - Terminal - Shared",
                "Enable Custom Terminal",
                true,
                "Local presentation setting. When false, vanilla and other mods keep control " +
                "of terminal pages and typed commands while Contracted gameplay systems and " +
                "moon contract labels remain active. Restart the game after changing this setting.");

            MenuTitle = Config.Bind(
                "74 - Terminal - Shared",
                "Menu Title",
                "FORTUNE-93 // MAIN TERMINAL",
                "Title shown on the terminal home menu.");

            VisibleRows = Config.Bind(
                "74 - Terminal - Shared",
                "Visible Rows",
                14,
                new ConfigDescription(
                    "Maximum selectable rows shown before the terminal menu scrolls.",
                    new AcceptableValueRange<int>(8, 24)));

            _harmony = harmony ?? new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(BeginUsingTerminalPatch));
            _harmony.PatchAll(typeof(QuitTerminalPatch));
            _harmony.PatchAll(typeof(TerminalUpdatePatch));
            _harmony.PatchAll(typeof(TerminalSubmitPatch));
            _harmony.PatchAll(typeof(TerminalTextChangedPatch));

            // Sales-table safety is registered by Core, independently of this optional UI.
            TerminalSessionCoordinator.EnsureRegistered();

            // #613 task 2.1: the third thing another assembly asks of the terminal — enumerate
            // the moon catalogue — is published the same way, so the Y4NGZCompany-side
            // Y4NGZCompany.Core.RouteFeatureApi facade that Y4NGZUpgrades' Lucky-8 resolves can
            // reach this implementation without either assembly referencing the other. The
            // implementation is deliberately named differently from that facade; see
            // RouteCatalogPublisher for why the split plan forbids sharing the name. Registered
            // here rather than from the plugin because the catalogue is the custom terminal's,
            // and a terminal that returned early above has no catalogue to offer.
            Y4NGZCompany.ShipSystems.ShipTerminal.RouteCatalogPublisher.EnsureRegistered();

            LogCompatibilitySummary();
            Log.LogInfo($"{PluginName} v{PluginVersion} loaded; custom presentation="
                        + (CustomPresentationEnabled ? "enabled" : "disabled") + ".");
        }

        private static void LogCompatibilitySummary()
        {
            string[] compatibilityAssemblies =
            {
                "darmuhsTerminalStuff",
                "TerminalUtils",
                "TerminalFormatter",
                "GeneralImprovements",
                "LethalMoonUnlocks",
                "InteractiveTerminalAPI",
            };

            string detected = string.Join(", ", compatibilityAssemblies.Where(candidate =>
                AppDomain.CurrentDomain.GetAssemblies().Any(assembly => string.Equals(
                    assembly.GetName().Name, candidate, StringComparison.OrdinalIgnoreCase))));
            Log.LogInfo("[Terminal.Compat] detected=" + (detected.Length > 0 ? detected : "none") + ".");
        }

        internal static void Shutdown()
        {
            try
            {
            }
            catch (Exception e)
            {
                Log?.LogWarning($"Failed to shut down Y4NGZCompany terminal module: {e.Message}");
            }
        }
    }
}


