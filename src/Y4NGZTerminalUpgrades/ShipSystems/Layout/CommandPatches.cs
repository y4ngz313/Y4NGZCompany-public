using System;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Layout
{
    /// <summary>
    /// The command half of the pre-split ship-systems patches (#666): requisition-vote
    /// arming from quota events, layout applies and the wider-ship lamp copies, and the
    /// start-lever blocking for votes and queued refits. The fuel/power half (route
    /// authorization, terminal boot power, fuel text, battery interaction lockout) stayed
    /// in Y4NGZShipSystems' <c>Patches</c> under its own Harmony owner; the two plugins
    /// patch the same vanilla methods independently.
    /// </summary>
    internal static class CommandPatches
    {
        [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota))]
        [HarmonyPrefix]
        private static void OnSetNewProfitQuotaPrefix(out bool __state)
        {
            __state = ShipCommandController.Instance != null &&
                      ShipCommandController.Instance.ShouldArmOrbitFallbackFromQuotaRollover();
        }

        // Priority.First, matching the pre-split postfix this arming rode in: it must land
        // before the quota milestone grants (Priority.Normal, Takeover/Patches.cs) and the
        // quota-overhaul rewrite (Priority.Last, MoonContractPatches.cs). The fuel refill
        // that shared the original postfix runs from Y4NGZShipSystems' own Priority.First
        // postfix; the two do not read each other's state.
        [HarmonyPatch(typeof(TimeOfDay), nameof(TimeOfDay.SetNewProfitQuota))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.First)]
        private static void OnSetNewProfitQuota(bool __state)
        {
            ShipCommandController.Instance?.OnProfitQuotaRolledOver(__state);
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
            ShipCommandController.Instance?.OnCompanySaleProcessed(profit, __state);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayCreditsEarning))]
        [HarmonyPostfix]
        private static void OnDisplayCreditsEarning(int creditsEarned)
        {
            ShipCommandController.Instance?.OnCompanyCreditsAccepted(creditsEarned);
        }

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        private static void OnSetShipReadyToLand()
        {
            ShipCommandController.Instance?.OnShipReadyToLand();
        }

        [HarmonyPatch(typeof(StartOfRound), "Awake")]
        [HarmonyPostfix]
        private static void OnStartOfRoundAwake(StartOfRound __instance)
        {
            ShipCommandController.Instance?.ApplyPendingLayoutAtAwake(__instance);
        }

        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void OnStartOfRoundStart(StartOfRound __instance)
        {
            ShipCommandController.Instance?.ApplyPendingLayoutAtStart(__instance);
        }

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGameServerRpc))]
        [HarmonyPrefix]
        private static bool OnStartGameServerRpc()
        {
            // On a client this prefix runs on the RPC *send* path. Vetoing there would
            // swallow the lever pull locally and let the host proceed without it, so a
            // client only reports the replicated hold and always forwards the request;
            // the host arbitrates in its own StartGameServerRpc/StartGame prefix.
            if (!ShipCommandController.IsServerRuntime())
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
            if (!ShipCommandController.IsServerRuntime())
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
            // Autopilot still leaves at end of day; only requisition votes hold the ship.
            ShipCommandController controller = GetController();
            return controller == null || !controller.ShouldBlockAutomaticShipDeparture();
        }

        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        [HarmonyPostfix]
        private static void OnDisconnect()
        {
            // The neutral MonitorArbiter lease sweep stays with Y4NGZShipSystems' own
            // Disconnect patch; this side clears only its vote/layout session state.
            ShipCommandController.Instance?.OnDisconnected();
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
            ShipCommandController controller = GetController();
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
            ShipCommandController controller = GetController();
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
            ShipCommandController controller = GetController();
            if (controller == null || !controller.ShouldBlockShipDeparture())
                return false;

            HUDManager.Instance?.DisplayTip("SHIP LOCKED", controller.GetShipLockReason(), isWarning: true);
            return true;
        }

        private static ShipCommandController GetController()
        {
            if (TerminalUpgradesBootstrap.Enabled != null && !TerminalUpgradesBootstrap.Enabled.Value)
                return null;

            ShipCommandController.EnsureInstance();
            return ShipCommandController.Instance;
        }
    }
}
