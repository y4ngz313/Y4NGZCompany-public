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
        public const string PLUGIN_GUID = Y4NGZCompany.Plugin.Guid;
        public const string PLUGIN_NAME = "Y4NGZCompany Shop";
        public const string PLUGIN_VERSION = "1.0.0";

        internal static ManualLogSource Log;
        internal static object Instance;
        internal static ShopConfig ShopCfg;

        internal static ConfigEntry<string> ShopKeywords;
        internal static ConfigEntry<bool> InterceptVanillaStore;

        internal static void Initialize(ConfigFile Config, ManualLogSource Logger, Harmony harmony, bool terminalOwned)
        {
            Instance = Y4NGZCompany.Plugin.Instance;
            Log = Logger;

            ShopKeywords = Config.Bind(
                "75 - Shop - Shared", "ShopKeywords", "shop",
                "Comma-separated keywords that open the shop. Type any of these in the terminal " +
                "to launch the interactive shop UI. Default: 'shop'. " +
                "Note: do NOT add 'store' here unless you have disabled TerminalStuff's StorePlus, " +
                "or both will conflict.");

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
                if (terminalOwned || Chainloader.PluginInfos.ContainsKey("com.y4ngz.lguterminal"))
                {
                    Log.LogInfo("Y4NGZ terminal detected; skipping shop keyword registration so the unified terminal owns store routing.");
                    Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded.");
                    return;
                }

                var keywords = ShopKeywords.Value
                    .Split(',')
                    .Select(s => s.Trim())
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToList();

                if (InterceptVanillaStore.Value && !keywords.Contains("store"))
                    keywords.Add("store");

                if (keywords.Count == 0)
                {
                    Log.LogWarning("No shop keywords configured; shop will not be reachable.");
                }
                else if (keywords.Count == 1)
                {
                    InteractiveTerminalManager.RegisterApplication<LGUShopApplication>(keywords[0]);
                    Log.LogInfo($"Registered shop on keyword '{keywords[0]}'.");
                }
                else
                {
                    InteractiveTerminalManager.RegisterApplication<LGUShopApplication>(keywords.ToArray());
                    Log.LogInfo($"Registered shop on keywords: {string.Join(", ", keywords)}");
                }
            }
            catch (Exception ex)
            {
                Log.LogError($"Failed to register shop application: {ex}");
            }

            Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded.");
        }
    }
}


