using System;
using GameNetcodeStuff;
using HarmonyLib;

namespace Y4NGZUI
{
    /// <summary>
    /// The death screen's and the death cue's edge: <c>KillPlayer</c> on the local player's owner. The prefix
    /// (Priority.Last) runs after every prefix of higher priority, though one of equal priority may still run after it, arms
    /// the cue and stages the held items for the screen; the postfix plays the cue and starts the screen only when the
    /// player is dead after the call, and otherwise (another prefix or vanilla refused the death) drops the staging at once.
    /// When the call throws, the postfix is skipped and the finalizer drops the staging instead, leaving the throw as it
    /// was. No body throws into the game.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer))]
    internal static class DeathScreenPatches
    {
        private static bool _finalizerWarned;

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(PlayerControllerB __instance, CauseOfDeath causeOfDeath, out DeathScreenArm __state)
        {
            __state = DeathScreenArm.None;
            try
            {
                __state = DeathScreenHud.Arm(__instance, (int)causeOfDeath);
            }
            catch (Exception e)
            {
                DeathScreenHud.Fault(e);
            }
        }

        [HarmonyPostfix]
        private static void Postfix(PlayerControllerB __instance, DeathScreenArm __state)
        {
            try
            {
                bool dead = __instance.isPlayerDead;
                DeathScreenHud.Cue(__state, dead);
                bool screen = __state == DeathScreenArm.CueAndScreen;
                if (DeathScreenTrigger.Plays(screen, dead))
                    DeathScreenHud.Died(__instance);
                else if (screen)
                    DeathScreenHud.Unconfirmed();
            }
            catch (Exception e)
            {
                DeathScreenHud.Fault(e);
            }
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception, DeathScreenArm __state)
        {
            try
            {
                if (__state == DeathScreenArm.CueAndScreen && __exception != null)
                    DeathScreenHud.Unconfirmed();
            }
            catch (Exception e)
            {
                if (!_finalizerWarned)
                {
                    _finalizerWarned = true;
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] Death screen could not drop the staging after a failed KillPlayer: {e.Message}");
                }
            }
            return __exception;
        }
    }
}
