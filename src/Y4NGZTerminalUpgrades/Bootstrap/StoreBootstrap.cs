using System;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using InteractiveTerminalAPI.UI;

using Y4NGZCompany.ShipSystems.Store;

namespace Y4NGZCompany.Bootstrap
{
    internal static class StoreBootstrap
    {
        // #612 task 1.4: the store ships in Ship Systems, so its Harmony owner id is
        // Ship Systems'.
        public const string PLUGIN_GUID = Y4NGZCore.Lifecycle.ModuleHarmonyIds.TerminalUpgrades;
        public const string PLUGIN_NAME = "Y4NGZCompany Shop";
        public const string PLUGIN_VERSION = "1.0.0";
        private const string CompatibilityShopKeyword = "contractedshop";

        internal static ManualLogSource Log;
        internal static ShopConfig ShopCfg;

        internal static ConfigEntry<string> ShopKeywords;
        internal static ConfigEntry<bool> InterceptVanillaStore;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony, bool terminalOwned)
        {
            Log = Logger;

            // #420 / #612 task 1.4: keeps the host listening for client store orders even when
            // nobody on the host machine ever opens the store UI. Registered as the first thing
            // this bootstrap does, matching the pre-split host's unconditional per-frame call.
            Y4NGZCore.Lifecycle.ModuleTickRegistry.RegisterTick(
                Y4NGZCore.Lifecycle.ModuleHarmonyIds.TerminalUpgrades,
                Y4NGZCore.Lifecycle.ModuleTickOrder.StorePurchaseNetwork,
                "StorePurchaseNetwork",
                Y4NGZCompany.ShipSystems.Store.StorePurchaseNetwork.Tick);

            ShopKeywords = Config.Bind(
                "75 - Shop - Shared", "ShopKeywords", "shop",
                "Comma-separated keywords that open the shop. Type any of these in the terminal " +
                "to launch the interactive shop UI when the custom terminal is disabled. " +
                "The collision-resistant 'contractedshop' command is always attempted first. " +
                "Avoid 'store' while TerminalStuff StorePlus owns that command.");

            InterceptVanillaStore = Config.Bind(
                "75 - Shop - Shared", "InterceptVanillaStore", false,
                "If true, ALSO intercept the vanilla 'store' keyword. Recommended only when " +
                "TerminalStuff's StorePlus (TerminalStorePlus = false) is disabled.");

            ShopCfg = new ShopConfig(Config);

            try
            {
                /* Shop has no standalone Harmony patches in the merged host. */
            }
            catch (Exception ex)
            {
                Log.LogError($"Harmony patch failed: {ex}");
            }

            try
            {
                if (terminalOwned)
                {
                    Log.LogInfo("Custom terminal presentation owns store routing; Interactive Terminal API aliases were not registered.");
                    Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded.");
                    return;
                }

                var keywords = new[] { CompatibilityShopKeyword }
                    .Concat(ShopKeywords.Value
                    .Split(',')
                    .Select(s => s.Trim().ToLowerInvariant()))
                    .Where(s => !string.IsNullOrEmpty(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (InterceptVanillaStore.Value && !keywords.Contains("store", StringComparer.OrdinalIgnoreCase))
                    keywords.Add("store");

                var registered = new System.Collections.Generic.List<string>();
                foreach (string keyword in keywords)
                {
                    if (InteractiveTerminalManager.ContainsApplication(keyword))
                    {
                        Log.LogWarning($"Shop keyword '{keyword}' is already owned by another Interactive Terminal API application; leaving it unchanged.");
                        continue;
                    }

                    InteractiveTerminalManager.RegisterApplication<LGUShopApplication>(keyword);
                    registered.Add(keyword);
                }

                Log.LogInfo(registered.Count > 0
                    ? $"Registered Interactive Terminal API shop aliases: {string.Join(", ", registered)}."
                    : "No Interactive Terminal API shop alias was available; every requested keyword was already registered.");
            }
            catch (Exception ex)
            {
                Log.LogError($"Failed to register shop application: {ex}");
            }

            Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded.");
        }
    }
}


