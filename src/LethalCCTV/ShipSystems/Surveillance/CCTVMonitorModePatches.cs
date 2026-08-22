using HarmonyLib;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    /// <summary>
    /// The vanilla monitor power toggle is removed entirely (2026-07-02 spec):
    /// the red bezel button is the CCTV entry point and there is no reason to
    /// ever power the map monitor off. The button's serialized onInteract call
    /// is disabled by CCTVVanillaMonitorButtons; this prefix is defense in
    /// depth for anything else that invokes SwitchScreenButton on the map
    /// screen (other mods, the window before the takeover probe runs).
    /// SwitchScreenOn(true) is untouched, so vanilla code paths that force the
    /// screen back on (radar target switch) keep working.
    /// </summary>
    [HarmonyPatch(typeof(ManualCameraRenderer), nameof(ManualCameraRenderer.SwitchScreenButton))]
    internal static class CCTVMonitorModeButtonPatch
    {
        private static bool Prefix(ManualCameraRenderer __instance)
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null || __instance != sor.mapScreen)
                return true;

            return false; // power toggle removed
        }
    }

    /// <summary>
    /// Leaving the moon resets the shared feed state: monitor returns to the
    /// vanilla display, the operator claim clears, and any active CCTV session
    /// closes. These StartOfRound hooks run on every client, so the reset is
    /// deterministic without a network broadcast.
    /// </summary>
    [HarmonyPatch]
    internal static class CCTVMonitorModeShipLeavePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ShipLeave))]
        private static void OnShipLeave()
        {
            ResetForOrbit("ship-leave");
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ShipLeaveAutomatically))]
        private static void OnShipLeaveAutomatically()
        {
            ResetForOrbit("ship-leave-auto");
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameNetworkManager), nameof(GameNetworkManager.Disconnect))]
        private static void OnDisconnect()
        {
            ResetForOrbit("disconnect");
        }

        private static void ResetForOrbit(string reason)
        {
            // Exit first so the focus cleanup (input locks, controller swap,
            // ChairExited) runs while the session state is still coherent.
            MonitorFocus.ForceExit(reason);
            CCTVMonitorFeedSync.ResetForOrbit(reason);
        }
    }

    [HarmonyPatch(typeof(ManualCameraRenderer), "Update")]
    internal static class CCTVMonitorOwnershipManualCameraRendererUpdatePatch
    {
        private static bool Prefix(ManualCameraRenderer __instance)
        {
            if (!CCTVVanillaMonitorDisplay.ShouldSuppressVanillaMonitorRendererUpdate(__instance))
                return true;

            CCTVVanillaMonitorDisplay.ReassertCctvScreenOwnershipAfterVanilla();
            return false;
        }

        private static void Postfix()
        {
            CCTVVanillaMonitorDisplay.ReassertCctvScreenOwnershipAfterVanilla();
        }
    }

    [HarmonyPatch(typeof(StartOfRound), "LateUpdate")]
    internal static class CCTVMonitorOwnershipStartOfRoundLateUpdatePatch
    {
        private static void Postfix()
        {
            CCTVVanillaMonitorDisplay.ReassertCctvScreenOwnershipAfterVanilla();
        }
    }
}
