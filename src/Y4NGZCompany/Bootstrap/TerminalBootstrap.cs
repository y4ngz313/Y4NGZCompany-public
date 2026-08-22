using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace Y4NGZCompany.Bootstrap
{
    internal static class TerminalBootstrap
    {
        public const string PluginGuid = Y4NGZCompany.Plugin.Guid;
        public const string PluginName = "Y4NGZCompany Terminal";
        public const string PluginVersion = "0.1.1";

        internal static object Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }

        internal static ConfigEntry<string> MenuTitle;
        internal static ConfigEntry<int> VisibleRows;

        private static Harmony _harmony;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony)
        {
            Instance = Y4NGZCompany.Plugin.Instance;
            Log = Logger;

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
            _harmony.PatchAll(typeof(TerminalSetItemSalesCapacityPatch));

            Log.LogInfo($"{PluginName} v{PluginVersion} loaded.");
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


