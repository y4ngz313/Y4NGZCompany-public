using System;
using HarmonyLib;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 S3: entry point of the Y4NGZUI Scan renderer. Registers the known third-party scan
    /// owners, wires the engine-light <see cref="ScanSurfaceController"/> to the Unity
    /// <see cref="ScanOverlay"/>, and patches the two vanilla mirror points. While the stock HUD
    /// owns Scan the same <c>UpdateScanNodes</c> postfix keeps the preset tint on the stock
    /// elements (<see cref="VanillaUiThemePolish.ApplyScanNow"/>); while a third party owns it,
    /// nothing here touches the scan. #1523 (H2): a read-only pair on <c>PingScan_performed</c>
    /// (<see cref="ScanPingPatches"/>) plays the theme's scan wave for each ping vanilla accepted. #1523 (K2): a
    /// read-only prefix on <c>AttemptScanNewCreature</c> (<see cref="ScanBestiaryPatches"/>) records the creatures a
    /// scan discovers, so Hairline's threat tags name them from the next ping on.
    /// </summary>
    internal static class ScanRenderer
    {
        private static ScanOverlay _overlay;
        private static ScanSurfaceController _controller;
        private static bool _warned;

        /// <summary>Called once from the plugin's Awake. Resolves no ownership.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_controller != null)
                return;

            ScanKnownOwnerRegistration.RegisterKnownOwners();

            _overlay = new ScanOverlay();
            _controller = new ScanSurfaceController(_overlay, VanillaUiThemePolish.RequestScanTint);
            _controller.Subscribe();
            harmony.PatchAll(typeof(ScanRendererPatches));
            // #1523 (H2): the wave is cosmetic; without the ping hook the scan keeps rendering.
            try
            {
                harmony.PatchAll(typeof(ScanPingPatches));
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Scan ping hook unavailable; the theme's scan wave will not play: {e.Message}");
            }
            // #1523 (K2): threat tags are cosmetic; without the bestiary hook they name a creature on the scan that
            // discovers it.
            try
            {
                harmony.PatchAll(typeof(ScanBestiaryPatches));
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Scan bestiary hook unavailable; Hairline threat tags name a creature on its first scan: {e.Message}");
            }
        }

        /// <summary>Hands the stock scan back and destroys the overlay. Safe to call twice.</summary>
        internal static void Shutdown()
        {
            ScanSurfaceController controller = _controller;
            if (controller == null)
                return;

            _controller = null;
            controller.Shutdown();
            _overlay = null;
        }

        internal static void OnNodeAssigned(HUDManager hud, ScanNodeProperties node)
        {
            ScanSurfaceController controller = _controller;
            if (controller == null)
                return;

            try
            {
                controller.OnNodeAssigned(hud, node);
            }
            catch (Exception e)
            {
                WarnOnce(e);
            }
        }

        internal static void OnUpdateScanNodes(HUDManager hud)
        {
            ScanSurfaceController controller = _controller;
            if (controller == null)
                return;

            // A presentation fault must not abort the rest of HUDManager.Update, which runs
            // after this method returns.
            try
            {
                if (controller.OnUpdateScanNodes(hud) == ScanSurfaceRole.Stock)
                    VanillaUiThemePolish.ApplyScanNow(hud);
            }
            catch (Exception e)
            {
                WarnOnce(e);
            }
        }

        /// <summary>#1523 (H2): the <c>PingScan_performed</c> postfix; reads the ping timer vanilla left.</summary>
        internal static void OnScanPinged(HUDManager hud, float? pingBefore)
        {
            ScanSurfaceController controller = _controller;
            if (controller == null || hud == null)
                return;

            // A presentation fault must not escape into the input system's callback.
            try
            {
                controller.OnScanPinged(hud, pingBefore, hud.playerPingingScan);
            }
            catch (Exception e)
            {
                WarnOnce(e);
            }
        }

        internal static void LateTick()
        {
            ScanSurfaceController controller = _controller;
            if (controller == null)
                return;

            try
            {
                controller.LateTick();
            }
            catch (Exception e)
            {
                WarnOnce(e);
            }
        }

        internal static void OnOverlayDestroyed(ScanOverlayDriver driver)
        {
            ScanOverlay overlay = _overlay;
            ScanSurfaceController controller = _controller;
            if (overlay != null && controller != null && overlay.OnDriverDestroyed(driver))
                controller.OnOverlayDestroyed();
        }

        private static void WarnOnce(Exception e)
        {
            if (_warned)
                return;
            _warned = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Scan renderer failed (further failures are not logged): {e}");
        }
    }

    [HarmonyPatch]
    internal static class ScanRendererPatches
    {
        // Last, so the node is in scanNodes and every other postfix has run.
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.AssignNodeToUIElement))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AssignNodeToUIElementPostfix(HUDManager __instance, ScanNodeProperties node)
        {
            ScanRenderer.OnNodeAssigned(__instance, node);
        }

        // Last, so the mirror reads what vanilla and every other scan postfix left on the stock
        // elements this frame.
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.UpdateScanNodes))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void UpdateScanNodesPostfix(HUDManager __instance)
        {
            ScanRenderer.OnUpdateScanNodes(__instance);
        }
    }

    /// <summary>
    /// #1523 (H2): the scan ping, read on both sides and never blocked or changed. The prefix runs first,
    /// so it reads the timer before any other prefix; the postfix runs last, after the original or after a
    /// prefix that skipped it (LethalCCTV's while a monitor is focused), and plays the theme's wave only
    /// for a ping vanilla accepted (<see cref="ScanPingGate"/>).
    /// </summary>
    [HarmonyPatch]
    internal static class ScanPingPatches
    {
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.PingScan_performed))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void PingScanPerformedPrefix(HUDManager __instance, out float? __state)
        {
            __state = __instance.playerPingingScan;
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.PingScan_performed))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void PingScanPerformedPostfix(HUDManager __instance, float? __state)
        {
            ScanRenderer.OnScanPinged(__instance, __state);
        }
    }

    /// <summary>
    /// #1523 (K2): vanilla's first-scan check, read and never blocked or changed. <c>UpdateScanNodes</c> calls
    /// <c>AttemptScanNewCreature</c> on the frame an element takes a creature's node, and it adds an id missing from
    /// <c>Terminal.scannedEnemyIDs</c> (through <c>ScanNewCreatureServerRpc</c>; on the host at once). The prefix runs
    /// first, before that, and records such an id as discovered by the current scan (<see cref="ScanBestiary"/>); the
    /// list is only read.
    /// </summary>
    [HarmonyPatch]
    internal static class ScanBestiaryPatches
    {
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.AttemptScanNewCreature))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void AttemptScanNewCreaturePrefix(int enemyID, Terminal ___terminalScript)
        {
            if (___terminalScript != null && ___terminalScript.scannedEnemyIDs != null
                && !___terminalScript.scannedEnemyIDs.Contains(enemyID))
                ScanBestiary.MarkDiscovered(enemyID);
        }
    }
}
