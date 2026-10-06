using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// Renderer-owned hooks. Weapon classification and hit detection remain provider concerns;
    /// interaction capture is available even when BetterArmory is not installed.
    /// </summary>
    [HarmonyPatch]
    internal static class CombatReticlePlayerPatch
    {
        private const float WeaponSampleInterval = 0.05f;
        private static float _nextWeaponSampleTime;

        [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate")]
        [HarmonyPostfix]
        private static void PostPlayerLateUpdate(PlayerControllerB __instance)
        {
            if (__instance == null
                || __instance != GameNetworkManager.Instance?.localPlayerController)
            {
                return;
            }

            CombatReticleHud.CaptureInteractionState(__instance);
            if (Time.unscaledTime < _nextWeaponSampleTime)
                return;

            _nextWeaponSampleTime = Time.unscaledTime + WeaponSampleInterval;
            CombatReticleHud.UpdateWeaponState(__instance);
        }

        [HarmonyPatch(typeof(StartOfRound), "EndOfGame")]
        [HarmonyPostfix]
        private static void PostEndOfGame()
        {
            Reset();
        }

        internal static void Reset()
        {
            _nextWeaponSampleTime = 0f;
            CombatReticleHud.DestroyInstance();
        }
    }
}
