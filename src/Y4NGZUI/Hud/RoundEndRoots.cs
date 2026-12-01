using TMPro;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H3): the vanilla round-end page roots a theme attaches to, read from HUDManager's own
    /// fields, never by a scene search. Each returns null when the HUD or its field is missing, and
    /// the caller then leaves that page alone.
    /// </summary>
    internal static class RoundEndRoots
    {
        private const string PenaltyName = "Penalty";

        /// <summary>The performance report page, <c>EndgameStats</c>.</summary>
        internal static Transform Report(HUDManager hud)
        {
            return hud != null && hud.endgameStatsAnimator != null ? hud.endgameStatsAnimator.transform : null;
        }

        /// <summary>The XP/rank box, <c>EndgameStats/LevelUp</c>.</summary>
        internal static Transform LevelUp(HUDManager hud)
        {
            return hud != null && hud.playerLevelBoxAnimator != null ? hud.playerLevelBoxAnimator.transform : null;
        }

        /// <summary>
        /// The fines panel, <c>EndgameStats/Penalty</c>. HUDManager has no field for it: it is the
        /// ancestor of the fines total whose parent is the report page, else the report page's child
        /// named Penalty.
        /// </summary>
        internal static Transform Penalty(HUDManager hud)
        {
            Transform report = Report(hud);
            if (report == null)
                return null;

            TMP_Text total = hud.statsUIElements != null ? hud.statsUIElements.penaltyTotal : null;
            Transform cursor = total != null ? total.transform : null;
            while (cursor != null)
            {
                Transform parent = cursor.parent;
                if (ReferenceEquals(parent, report))
                    return cursor;
                cursor = parent;
            }
            return report.Find(PenaltyName);
        }

        /// <summary>The days-left and new-quota banners, <c>SpecialGraphics/ProfitQuotaMet</c>.</summary>
        internal static Transform ProfitQuota(HUDManager hud)
        {
            return hud != null && hud.reachedProfitQuotaAnimator != null ? hud.reachedProfitQuotaAnimator.transform : null;
        }

        /// <summary>The fired screen, <c>GameOverScreen</c>.</summary>
        internal static Transform GameOver(HUDManager hud)
        {
            return hud != null && hud.playersFiredAnimator != null ? hud.playersFiredAnimator.transform : null;
        }
    }
}
