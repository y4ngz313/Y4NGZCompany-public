using GameNetcodeStuff;
using HarmonyLib;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (S1): the live side of <c>[Damage Feedback] Enabled</c>. On, every tick feeds the local player to the
    /// vignette. Turned off, both overlays are destroyed at once, so an arc mid-fade is cut rather than left for its
    /// 0.95 s and nothing of ours exists while the row is off; off and already off, a tick is one bool read.
    /// </summary>
    internal static class DangerFeedbackDriver
    {
        private static bool _installed;
        private static bool _wasEnabled;

        /// <summary>Called once from <c>UiPlugin.Awake</c>: the damage-source patches, then the tick.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            _wasEnabled = false;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "DangerFeedbackDriver",
                Uninstall);
            if (harmony != null)
                DamageSourcePatches.Apply(harmony);
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "DangerFeedbackDriver",
                Drive);
        }

        // The overlays themselves go with the plugin's gameplay surfaces (UiPlugin.ShutdownGameplayPresentationSurfaces).
        private static void Uninstall()
        {
            _installed = false;
            _wasEnabled = false;
        }

        private static void Drive()
        {
            if (!DangerHudSettings.Enabled)
            {
                if (_wasEnabled)
                {
                    _wasEnabled = false;
                    PlayerDangerHud.DestroyInstance();
                    DirectionalDamageHud.DestroyInstance();
                }
                return;
            }

            _wasEnabled = true;
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            if (local != null)
                PlayerDangerHud.UpdatePlayerState(local);
        }
    }
}
