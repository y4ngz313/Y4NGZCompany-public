using System;
using GameNetcodeStuff;
using HarmonyLib;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.UpdateWeightCounter))]
    internal static partial class WeightUnitReadout
    {
        private static bool _installed;
        private static Cache _cache;
        private static ReadyRefresh _readyRefresh;

        internal static void Install(Harmony harmony)
        {
            if (_installed || harmony == null)
                return;

            try
            {
                harmony.PatchAll(typeof(WeightUnitReadout));
            }
            catch (Exception exception)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Weight unit patch was not applied ({exception.Message}); the game's weight text is unchanged.");
                return;
            }

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(ModuleHarmonyIds.Ui, ModuleTeardownOrder.GameplayHudSurfaces,
                nameof(WeightUnitReadout), Uninstall);
            PlayerHudSettings.WeightUnitEntry.SettingChanged += OnUnitChanged;
            ModuleTickRegistry.RegisterTick(ModuleHarmonyIds.Ui, ModuleTickOrder.GameplayUiVisibility,
                nameof(WeightUnitReadout), RefreshWhenReady);
            RefreshWhenReady();
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            PlayerHudSettings.WeightUnitEntry.SettingChanged -= OnUnitChanged;
            _cache = default;
            // The prefix now passes through; restore the game's text before UiRuntimeHost unpatches us.
            if (PlayerHudSettings.WeightUnitEntry.Value != WeightUnit.Auto)
                RefreshWeight();
            _readyRefresh = default;
        }

        private static void RefreshWhenReady()
        {
            if (!_installed)
                return;

            WeightUnit unit = PlayerHudSettings.WeightUnitEntry.Value;
            if (unit == WeightUnit.Auto)
                return;

            if (!TryGetReadyHud(out HUDManager hud, out PlayerControllerB player))
            {
                _readyRefresh = default;
                return;
            }

            // A saved forced unit must replace the authored "0 lb" even before the first weight event.
            if (_readyRefresh.ShouldRefresh(unit, hud, player))
                hud.UpdateWeightCounter();
        }

        private static void OnUnitChanged(object sender, EventArgs args) => RefreshWeight();

        private static void RefreshWeight()
        {
            if (!TryGetReadyHud(out HUDManager hud, out PlayerControllerB player))
            {
                _readyRefresh = default;
                return;
            }

            _readyRefresh.ShouldRefresh(PlayerHudSettings.WeightUnitEntry.Value, hud, player);
            // Vanilla subscribes this writer to ChangedCarryWeight, not a frame tick. Reuse it for live settings,
            // including forced -> Auto, so vanilla and other mods still get their ordinary write path.
            hud.UpdateWeightCounter();
        }

        private static bool TryGetReadyHud(out HUDManager hud, out PlayerControllerB player)
        {
            hud = HUDManager.Instance;
            GameNetworkManager network = GameNetworkManager.Instance;
            player = network != null ? network.localPlayerController : null;
            return hud != null && hud.weightCounter != null && hud.weightCounterAnimator != null && player != null;
        }

        private static bool Prefix(HUDManager __instance)
        {
            if (!_installed)
                return true;

            WeightUnit unit = PlayerHudSettings.WeightUnitEntry.Value;
            if (unit == WeightUnit.Auto)
                return true;

            GameNetworkManager network = GameNetworkManager.Instance;
            if (network == null || network.localPlayerController == null
                || __instance == null || __instance.weightCounter == null)
                return true;

            if (!_cache.TryFormat(unit, network.localPlayerController.carryWeight, out int pounds, out string text))
                return true;

            if (__instance.weightCounter.text != text)
                __instance.weightCounter.text = text;
            __instance.weightCounterAnimator.SetFloat("weight", pounds / 130f);
            return false;
        }
    }
}
