using UnityEngine;

namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// Routes end-of-contract feedback through the existing contract card. This keeps a single
    /// visual language and avoids creating a second full-screen notification canvas.
    /// </summary>
    internal static class ContractResultNotification
    {
        internal static void ShowCompleted(MonoBehaviour host, string contractName, int rewardAmount, int newQuota)
        {
            string body = rewardAmount > 0
                ? $"QUOTA REDUCED \u00B7 ${rewardAmount}\nNEW QUOTA \u00B7 ${newQuota}"
                : "OBLIGATION DISCHARGED";

            ShowCompanyReport(
                host,
                $"{contractName.ToUpperInvariant()} FULFILLED",
                body,
                isWarning: false);
        }

        internal static void ShowFailed(MonoBehaviour host, string contractName)
        {
            ShowCompanyReport(
                host,
                $"{contractName.ToUpperInvariant()} VOIDED",
                "Contract voided. Salvage what remains.",
                isWarning: true);
        }

        internal static void ShowCompanyReport(MonoBehaviour host, string title, string body, bool isWarning)
        {
            if (HUDManager.Instance == null)
                return;

            PlaySound(isWarning);
            ContractHUDManager.EnsureInstance();
            ContractHUDManager.Instance?.ShowResult(title, body, isWarning);
        }

        private static void PlaySound(bool isWarning)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null || hud.UIAudio == null)
                return;

            AudioClip[] clips = isWarning ? hud.warningSFX : hud.tipsSFX;
            if (clips != null && clips.Length > 0 && clips[0] != null)
            {
                hud.UIAudio.PlayOneShot(clips[0], 0.85f);
                return;
            }

            if (hud.finishAddingToTotalSFX != null)
                hud.UIAudio.PlayOneShot(hud.finishAddingToTotalSFX, 0.75f);
        }
    }
}
