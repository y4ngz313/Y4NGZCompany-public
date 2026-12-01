using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>#1343. Local-only one-shots on vanilla's UI source; never owns a source or RPC. #1684: the loose UI
    /// clips belong to ContractHudClipLibrary; this only resolves and plays them.</summary>
    internal static class ContractHudAudio
    {
        private static readonly ContractHudAudioCooldown Cooldown = new ContractHudAudioCooldown();
        private static readonly ContractHudClipAlternation Alternation = new ContractHudClipAlternation();

        internal static void Play(ContractHudAudioKind kind)
        {
            if (ContractsBootstrap.ContractHudAudioEnabled == null || !ContractsBootstrap.ContractHudAudioEnabled.Value
                || ContractsBootstrap.ContractHudAudioVolume == null || !ContractHUDManager.HudAudioVisible())
                return;

            HUDManager hud = HUDManager.Instance;
            if (hud == null || hud.UIAudio == null || !hud.UIAudio.isActiveAndEnabled)
                return;

            AudioClip clip = Resolve(hud, Alternation.Next(kind), out bool fallback);
            float volume = ContractHudAudioPolicy.EffectiveVolume(kind, ContractsBootstrap.ContractHudAudioVolume.Value, fallback);
            if (clip == null || !(volume > 0f) || !Cooldown.TryBegin(kind, Time.realtimeSinceStartupAsDouble, audible: true))
                return;

            // #1684: only a click that actually plays moves the step click's turn.
            Alternation.Played(kind);
            hud.UIAudio.PlayOneShot(clip, volume);
        }

        /// <summary>
        /// The one clip resolver. #1684: a loose slot's loaded clip, else the vanilla HUDManager clip it falls back to
        /// (<paramref name="fallback"/> set, so the cue keeps its pre-#1684 gain); a vanilla slot resolves directly.
        /// </summary>
        private static AudioClip Resolve(HUDManager hud, ContractHudAudioClip slot, out bool fallback)
        {
            AudioClip loose = ContractHudClipLibrary.Get(slot);
            fallback = loose == null && ContractHudAudioPolicy.FileName(slot) != null;
            if (loose != null)
                return loose;
            return ContractHudAudioPolicy.Fallback(slot) switch
            {
                ContractHudAudioClip.Scan => hud.scanSFX,
                ContractHudAudioClip.ScrapTally => hud.addToScrapTotalSFX,
                ContractHudAudioClip.ScrapFinish => hud.finishAddingToTotalSFX,
                ContractHudAudioClip.TipFirst => FirstClip(hud.tipsSFX),
                ContractHudAudioClip.WarningFirst => FirstClip(hud.warningSFX),
                ContractHudAudioClip.CollectedScrapSmall => hud.displayCollectedScrapSFXSmall,
                ContractHudAudioClip.DecreaseXp => hud.decreaseXPSFX,
                _ => null
            };
        }

        private static AudioClip FirstClip(AudioClip[] clips) => clips != null && clips.Length > 0 ? clips[0] : null;
    }
}
