using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// Silences the HUD's sounds while the insanity HUD dropout's HUD is gone (<see cref="HudDropoutCues"/>): a prefix on
    /// both <c>AudioSource.PlayOneShot</c> overloads (the one-argument one calls the two-argument one, so a call through it
    /// is decided once and, let through, again with the same answer). Applied once with the plugin's other patches
    /// (<c>HudHideHolds.Install</c>) and never patched or unpatched at runtime. While nothing is silent the prefix reads
    /// one static bool and lets the call through.
    /// </summary>
    [HarmonyPatch]
    internal static class HudDropoutAudioPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip) });
            yield return AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot),
                new[] { typeof(AudioClip), typeof(float) });
        }

        [HarmonyPrefix]
        private static bool Prefix(AudioSource __instance, AudioClip clip) =>
            !HudDropoutCues.Silent || HudDropoutCues.Plays(__instance, clip);

        /// <summary>
        /// Silences <paramref name="hud"/>'s dialogue source and its HUD cues on its UI source: the scan, scrap tally,
        /// notification, tip and warning, collected-scrap, radiation and meteor warning, quota and signal translator cues,
        /// and the ship's oxygen alert. Read once when the HUD goes; nothing without a HUD.
        /// </summary>
        internal static void Silence(HUDManager hud)
        {
            if (hud == null)
                return;

            HudDropoutCues.Begin(hud.UIAudio, hud.dialogueBoxSFX);
            HudDropoutCues.Add(hud.scanSFX);
            HudDropoutCues.Add(hud.addToScrapTotalSFX);
            HudDropoutCues.Add(hud.finishAddingToTotalSFX);
            HudDropoutCues.Add(hud.globalNotificationSFX);
            HudDropoutCues.Add(hud.tipsSFX);
            HudDropoutCues.Add(hud.warningSFX);
            HudDropoutCues.Add(hud.displayCollectedScrapSFX);
            HudDropoutCues.Add(hud.displayCollectedScrapSFXSmall);
            HudDropoutCues.Add(hud.radiationWarningAudio);
            HudDropoutCues.Add(hud.meteorShowerWarningAudio);
            HudDropoutCues.Add(hud.reachedQuotaSFX);
            HudDropoutCues.Add(hud.newProfitQuotaSFX);
            HudDropoutCues.Add(hud.OneDayToMeetQuotaSFX);
            HudDropoutCues.Add(hud.profitQuotaDaysLeftCalmSFX);
            StartOfRound round = StartOfRound.Instance;
            if (round != null)
                HudDropoutCues.Add(round.HUDSystemAlertSFX);
            // Vanilla finds the translator the same way when a message arrives (HUDManager.UseSignalTranslatorClientRpc).
            SignalTranslator translator = Object.FindObjectOfType<SignalTranslator>();
            if (translator != null)
            {
                HudDropoutCues.Add(translator.startTransmissionSFX);
                HudDropoutCues.Add(translator.typeTextClips);
                HudDropoutCues.Add(translator.finishTypingSFX);
            }
        }
    }
}
