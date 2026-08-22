using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class Patches
    {
        [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota))]
        [HarmonyPrefix]
        private static void OnSetNewProfitQuotaPrefix(out bool __state)
        {
            __state = ShipSystemsController.Instance != null &&
                      ShipSystemsController.Instance.ShouldArmOrbitFallbackFromQuotaRollover();
        }

        [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota))]
        [HarmonyPostfix]
        private static void OnSetNewProfitQuota(bool __state)
        {
            ShipSystemsController.Instance?.OnProfitQuotaRolledOver(__state);
        }

        [HarmonyPatch(typeof(DepositItemsDesk), "SellAndDisplayItemProfits")]
        [HarmonyPrefix]
        private static void OnSellAndDisplayItemProfitsPrefix(out int __state)
        {
            __state = TimeOfDay.Instance != null ? TimeOfDay.Instance.quotaFulfilled : 0;
        }

        [HarmonyPatch(typeof(DepositItemsDesk), "SellAndDisplayItemProfits")]
        [HarmonyPostfix]
        private static void OnSellAndDisplayItemProfitsPostfix(int profit, int __state)
        {
            ShipSystemsController.Instance?.OnCompanySaleProcessed(profit, __state);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayCreditsEarning))]
        [HarmonyPostfix]
        private static void OnDisplayCreditsEarning(int creditsEarned)
        {
            ShipSystemsController.Instance?.OnCompanyCreditsAccepted(creditsEarned);
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        private static void OnSetShipReadyToLand()
        {
            ShipSystemsController.Instance?.OnShipReadyToLand();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ChangeLevelServerRpc), new[] { typeof(int), typeof(int) })]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static bool OnChangeLevelServerRpcPrefix(int levelID)
        {
            ShipSystemsController controller = GetController();
            if (controller == null || controller.TryAuthorizeRouteChangeFromServer(levelID, out string denialText))
                return true;

            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ChangeLevelServerRpc), new[] { typeof(int), typeof(int) })]
        [HarmonyPostfix]
        private static void OnChangeLevelServerRpcPostfix(int levelID, bool __runOriginal)
        {
            GetController()?.CompleteAuthorizedRouteChangeFromServer(levelID, __runOriginal);
        }

        [HarmonyPatch(typeof(StartOfRound), "Awake")]
        [HarmonyPostfix]
        private static void OnStartOfRoundAwake(StartOfRound __instance)
        {
            ShipSystemsController.Instance?.ApplyPendingLayoutAtAwake(__instance);
        }

        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void OnStartOfRoundStart(StartOfRound __instance)
        {
            FuelPumpRegistry.EnsureRegistered();
            FuelLootRegistry.EnsureRegistered();
            FuelChuteFurnitureRegistry.EnsureRegistered();
            ShipSystemsController.Instance?.ApplyPendingLayoutAtStart(__instance);
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGameServerRpc))]
        [HarmonyPrefix]
        private static bool OnStartGameServerRpc()
        {
            // On a client this prefix runs on the RPC *send* path. Vetoing there would
            // swallow the lever pull locally and let the host proceed without it, so a
            // client only reports the replicated hold and always forwards the request;
            // the host arbitrates in its own StartGameServerRpc/StartGame prefix.
            if (!ShipSystemsController.IsServerRuntime())
            {
                ReportReplicatedShipStartHold();
                return true;
            }

            return !ShouldBlockShipStart();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPrefix]
        private static bool OnStartGame()
        {
            if (!ShipSystemsController.IsServerRuntime())
                return true;

            return !ShouldBlockShipStart();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.EndGameServerRpc))]
        [HarmonyPrefix]
        private static bool OnEndGameServerRpc()
        {
            return !ShouldBlockShipDeparture();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ShipLeaveAutomatically))]
        [HarmonyPrefix]
        private static bool OnShipLeaveAutomatically()
        {
            // Autopilot still leaves at end of day even with the battery
            // destroyed; only the lever departure is power-gated.
            ShipSystemsController controller = GetController();
            return controller == null || !controller.ShouldBlockAutomaticShipDeparture();
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        private static void OnShipLeave()
        {
            ShipSystemsController.Instance?.OnShipLeaving();
        }

        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        [HarmonyPostfix]
        private static void OnDisconnect()
        {
            ShipSystemsController.Instance?.OnDisconnected();
        }

        [HarmonyPatch(typeof(GameNetworkManager), "Start")]
        [HarmonyPostfix]
        private static void OnGameNetworkManagerStart()
        {
            SpareBatteryItemRegistry.EnsureRegistered();
            FuelPumpRegistry.EnsureRegistered();
            FuelLootRegistry.EnsureRegistered();
            FuelSourceSpawner.EnsureRegistered();
            FuelChuteFurnitureRegistry.EnsureRegistered();
        }

        [HarmonyPatch(typeof(Terminal), nameof(Terminal.BeginUsingTerminal))]
        [HarmonyPrefix]
        private static bool OnBeginUsingTerminal(Terminal __instance)
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller == null)
                return true;

            if (controller.ShouldBlockShipInteraction(__instance != null ? __instance.transform : null))
            {
                controller.NotifyBlockedShipInteraction();
                return false;
            }

            if (!controller.TrySpendTerminalBootPower())
            {
                HUDManager.Instance?.DisplayTip("SHIP POWER LOW", "Terminal boot denied until ship power is restored.", isWarning: true);
                return false;
            }

            FuelPumpRegistry.InjectIntoTerminal(__instance);
            return true;
        }

        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPostfix]
        private static void OnTerminalStart(Terminal __instance)
        {
            FuelPumpRegistry.InjectIntoTerminal(__instance);
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnScrapInLevel))]
        [HarmonyPrefix]
        private static void OnSpawnScrapInLevelPrefix()
        {
            FuelLootRegistry.InjectIntoCurrentLevelScrap();
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.OnShipLandedMiscEvents))]
        [HarmonyPostfix]
        private static void OnShipLandedMiscEventsPostfix()
        {
            FuelSourceSpawner.TrySpawnCurrentLevelSource();
            ShipSystemsController.Instance?.OnShipLanded();
            ShipSystemsController.Instance?.EnsureInteriorSpareBatteryForRound();
        }

        [HarmonyPatch(typeof(Terminal), "LoadNewNodeIfAffordable")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static bool OnTerminalLoadNewNodeIfAffordable(Terminal __instance, TerminalNode node)
        {
            if (node == null)
                return true;

            // The pump stays registered so buy indexes match across peers; the purchase
            // itself is what the fuel toggle withholds.
            if (!ShipSystemsController.IsFuelSystemEnabled() && FuelPumpRegistry.IsPumpBuyNode(node))
            {
                if (__instance != null)
                    __instance.useCreditsCooldown = false;
                HUDManager.Instance?.DisplayTip(
                    "ITEM UNAVAILABLE",
                    "The Company is not supplying fuel pumps on this contract.",
                    isWarning: true);
                return false;
            }

            if (node.buyRerouteToMoon < 0 || node.buyRerouteToMoon == -2)
                return true;

            ShipSystemsController controller = GetController();
            if (controller == null)
                return true;

            ShipFuelQuote quote = controller.GetServerRouteQuote(node.buyRerouteToMoon);
            if (!quote.FuelSystemAvailable || quote.IsAffordable)
                return true;

            if (__instance != null)
                __instance.useCreditsCooldown = false;
            HUDManager.Instance?.DisplayTip(
                "SHIP FUEL LOW",
                string.IsNullOrWhiteSpace(quote.DenialText) ? "Insufficient ship fuel for that route." : quote.DenialText,
                isWarning: true);
            return false;
        }

        [HarmonyPatch(typeof(Terminal), "TextPostProcess")]
        [HarmonyPostfix]
        private static void OnTerminalTextPostProcess(ref string __result, TerminalNode node)
        {
            if (node == null || string.IsNullOrWhiteSpace(__result))
                return;

            ShipSystemsController controller = GetController();
            if (controller == null)
                return;

            if (node.displayPlanetInfo >= 0)
            {
                ShipFuelQuote quote = controller.GetServerRouteQuote(node.displayPlanetInfo);
                if (quote.FuelSystemAvailable)
                    __result = BuildPlanetInfoFuelText(__result, quote);
                return;
            }

            if (node.buyRerouteToMoon >= 0 && node.buyRerouteToMoon != -2)
            {
                ShipFuelQuote quote = controller.GetServerRouteQuote(node.buyRerouteToMoon);
                if (quote.FuelSystemAvailable)
                    __result = AppendRoutingFuelText(__result, quote);
            }
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.SetShipDoorsClosed))]
        [HarmonyPrefix]
        private static void OnSetShipDoorsClosedPrefix(bool closed, out bool __state)
        {
            __state = StartOfRound.Instance != null && StartOfRound.Instance.hangarDoorsClosed;
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.SetShipDoorsClosed))]
        [HarmonyPostfix]
        private static void OnSetShipDoorsClosedPostfix(bool closed, bool __state)
        {
            ShipSystemsController.Instance?.OnShipDoorsToggled(closed, __state);
        }

        [HarmonyPatch(typeof(InteractTrigger), "Interact")]
        [HarmonyPrefix]
        private static bool OnInteractTriggerInteract(InteractTrigger __instance)
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller == null)
                return true;

            if (!controller.ShouldBlockShipInteraction(__instance != null ? __instance.transform : null))
                return true;

            controller.NotifyBlockedShipInteraction();
            return false;
        }

        [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger")]
        [HarmonyPostfix]
        private static void OnSetHoverTipAndCurrentInteractTrigger(PlayerControllerB __instance)
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller == null || __instance == null || __instance != GameNetworkManager.Instance?.localPlayerController)
                return;

            InteractTrigger trigger = __instance.hoveringOverTrigger;
            if (trigger == null || !controller.ShouldBlockShipInteraction(trigger.transform))
                return;

            if (__instance.cursorIcon != null)
                __instance.cursorIcon.enabled = false;

            TextMeshProUGUI cursorTip = __instance.cursorTip;
            if (cursorTip != null)
                cursorTip.text = "Emergency protocol active";
        }

        [HarmonyPatch(typeof(ShipLights), nameof(ShipLights.SetShipLightsClientRpc))]
        [HarmonyPatch(typeof(ShipLights), nameof(ShipLights.ToggleShipLightsOnLocalClientOnly))]
        [HarmonyPostfix]
        private static void OnShipLightsToggled(ref bool ___areLightsOn)
        {
            // Toggle copied wider-ship lamps alongside vanilla lamps.
            // Adapted from WiderShipMod LightPatches.cs.
            Transform lightsRoot = GameObject.Find("Environment/HangarShip/ShipElectricLights")?.transform;
            if (lightsRoot == null) return;

            Material[] mats = ShipLayoutManager.CachedLampMaterials;
            Material onMat = ShipLayoutManager.CachedBulbOnMat;
            Material offMat = ShipLayoutManager.CachedBulbOffMat;

            if (mats != null && mats.Length > 0 && onMat != null && offMat != null)
            {
                mats[0] = ___areLightsOn ? onMat : offMat;
                if (mats.Length > 3) mats[3] = ___areLightsOn ? onMat : offMat;
            }

            foreach (Transform child in lightsRoot)
            {
                // Skip lights that were intentionally disabled by the layout fixer
                // — wider-ship side copies, 2Story cloned lights, and hidden-by-position lights.
                string goName = child.name;
                if (goName.EndsWith("_left") || goName.EndsWith("_right") ||
                    child.position.y > 500f)
                {
                    continue;
                }

                Light light = child.GetComponent<Light>();
                if (light != null)
                {
                    light.enabled = ___areLightsOn;
                    continue;
                }

                MeshRenderer mr = child.GetComponent<MeshRenderer>();
                if (mr != null && mats != null)
                {
                    mr.materials = mats;
                }
            }
        }

        private static bool ShouldBlockShipStart()
        {
            ShipSystemsController controller = GetController();
            if (controller == null || !controller.ShouldBlockShipStart())
                return false;

            string reason = controller.GetShipLockReason();
            string title = reason.IndexOf("refit", System.StringComparison.OrdinalIgnoreCase) >= 0
                ? "SHIP REFIT"
                : "COMPANY LOCK";
            HUDManager.Instance?.DisplayTip(title, reason, isWarning: true);
            return true;
        }

        private static void ReportReplicatedShipStartHold()
        {
            ShipSystemsController controller = GetController();
            if (controller == null || !controller.HasReplicatedShipStartHold())
                return;

            string reason = controller.GetShipLockReason();
            string title = reason.IndexOf("refit", System.StringComparison.OrdinalIgnoreCase) >= 0
                ? "SHIP REFIT"
                : "COMPANY LOCK";
            HUDManager.Instance?.DisplayTip(title, reason, isWarning: true);
        }

        private static bool ShouldBlockShipDeparture()
        {
            ShipSystemsController controller = GetController();
            if (controller == null || !controller.ShouldBlockShipDeparture())
                return false;

            HUDManager.Instance?.DisplayTip("SHIP LOCKED", controller.GetShipLockReason(), isWarning: true);
            return true;
        }

        private static string BuildPlanetInfoFuelText(string text, ShipFuelQuote quote)
        {
            const int width = 30;
            const int maxLines = 13;
            List<string> source = SplitTerminalLines(text);
            List<string> output = new List<string>();

            AddWrapped(output, FirstNonEmpty(source) ?? "ORBITING:", width, maxLines);
            AddWrapped(output, "CONSTELLATION: " + FormatConstellationLabel(quote), width, maxLines);
            AddWrapped(output, "FUEL: CONST " + FormatFuelPart(quote.EntryFuelCost, quote.IsCurrentConstellation), width, maxLines);
            AddWrapped(output, "      MOON " + FormatFuelAmount(quote.MoonFuelCost), width, maxLines);
            AddWrapped(output, "TOTAL: " + FormatFuelAmount(quote.TotalFuelCost)
                + "  AFTER: " + FormatFuelAmount(Mathf.Max(0f, quote.FuelAfterRoute)) + "/" + FormatFuelAmount(quote.FuelCapacity), width, maxLines);

            if (output.Count < maxLines)
                output.Add(string.Empty);

            string contractLine = FirstLineContaining(source, "contract:");
            if (!string.IsNullOrWhiteSpace(contractLine))
                AddWrapped(output, contractLine.Trim(), width, maxLines);

            for (int i = 1; i < source.Count && output.Count < maxLines; i++)
            {
                string line = source[i];
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                if (line.IndexOf("fuel", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (line.IndexOf("contract:", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                AddWrapped(output, line.Trim(), width, maxLines);
            }

            return string.Join("\n", output.ToArray()) + "\n";
        }

        private static string AppendRoutingFuelText(string text, ShipFuelQuote quote)
        {
            if (text.IndexOf("Fuel spend:", StringComparison.OrdinalIgnoreCase) >= 0)
                return text;

            string fuelLine = "Fuel spend: CONST " + FormatFuelPart(quote.EntryFuelCost, quote.IsCurrentConstellation)
                + " + MOON " + FormatFuelAmount(quote.MoonFuelCost)
                + " = " + FormatFuelAmount(quote.TotalFuelCost);
            return text.TrimEnd()
                   + "\n\nConstellation: " + FormatConstellationLabel(quote)
                   + "\n" + fuelLine
                   + "\nAfter route: " + FormatFuelAmount(Mathf.Max(0f, quote.FuelAfterRoute))
                   + "/" + FormatFuelAmount(quote.FuelCapacity)
                   + "\n";
        }

        private static List<string> SplitTerminalLines(string text)
        {
            string[] raw = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            List<string> lines = new List<string>(raw.Length);
            foreach (string line in raw)
            {
                string trimmed = line.TrimEnd();
                if (trimmed.Length > 0)
                    lines.Add(trimmed);
            }

            return lines;
        }

        private static string FirstNonEmpty(List<string> lines)
        {
            if (lines == null)
                return null;

            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    return line.Trim();
            }

            return null;
        }

        private static string FirstLineContaining(List<string> lines, string token)
        {
            if (lines == null || string.IsNullOrWhiteSpace(token))
                return null;

            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line)
                    && line.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return line;
                }
            }

            return null;
        }

        private static void AddWrapped(List<string> output, string text, int width, int maxLines)
        {
            if (output.Count >= maxLines || string.IsNullOrWhiteSpace(text))
                return;

            string remaining = text.Trim();
            while (remaining.Length > 0 && output.Count < maxLines)
            {
                if (remaining.Length <= width)
                {
                    output.Add(remaining);
                    return;
                }

                int breakAt = remaining.LastIndexOf(' ', Math.Min(width, remaining.Length - 1));
                if (breakAt <= 0)
                    breakAt = width;

                output.Add(remaining.Substring(0, breakAt).TrimEnd());
                remaining = remaining.Substring(breakAt).TrimStart();
            }
        }

        private static string FormatConstellationLabel(ShipFuelQuote quote)
        {
            string value = !string.IsNullOrWhiteSpace(quote.ConstellationName)
                ? quote.ConstellationName
                : quote.ConstellationKey;
            if (string.IsNullOrWhiteSpace(value))
                value = "UNKNOWN";
            return Trim(value.ToUpperInvariant(), 18);
        }

        private static string FormatFuelPart(float fuel, bool isCurrentConstellation)
        {
            return isCurrentConstellation ? "IN ORBIT" : FormatFuelAmount(fuel);
        }

        private static string FormatFuelAmount(float fuel)
        {
            return Mathf.CeilToInt(Mathf.Max(0f, fuel)).ToString();
        }

        private static string Trim(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
                return value ?? string.Empty;
            return value.Substring(0, Math.Max(0, maxLength - 1)) + ".";
        }

        private static ShipSystemsController GetController()
        {
            if (ShipSystemsBootstrap.Enabled != null && !ShipSystemsBootstrap.Enabled.Value)
                return null;

            ShipSystemsController.EnsureInstance();
            return ShipSystemsController.Instance;
        }
    }
}
