using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Records vanilla's round-end XP entry in <see cref="HudRoundEndRank"/> (#1523 G3i) from the HUD's level fields
    /// as they stand before vanilla applies the gain, resolving the rank after it the way vanilla does. Game types
    /// only, no Harmony, so the regression harness runs it over its stub HUDManager; <c>HudRoundEndRankPatches</c>
    /// calls it from the <c>SetPlayerLevel</c> patches. Main thread only.
    /// </summary>
    internal static class HudRoundEndVanillaRankCapture
    {
        /// <summary>
        /// Records the entry <paramref name="gain"/> (signed; 0 for vanilla's no-XP path) makes on
        /// <paramref name="hud"/>'s <c>localPlayerXP</c> and <c>localPlayerLevel</c>. A null HUD records nothing; a
        /// missing or empty rank table records the gain alone.
        /// </summary>
        internal static void Capture(HUDManager hud, int gain)
        {
            if (hud == null)
                return;

            PlayerLevel[] levels = hud.playerLevels;
            int count = levels != null ? levels.Length : 0;
            if (count == 0)
            {
                HudRoundEndRank.SetVanilla(gain, -1, null, -1, null, -1, false);
                return;
            }

            int before = Math.Min(Math.Max(hud.localPlayerLevel, 0), count - 1);
            string beforeName = levels[before]?.levelName;

            // The target XP (HUDManager.cs:2903). Vanilla's no-XP path keeps localPlayerLevel as it stands
            // (HUDManager.cs:2886-2892), so a zero gain stays on the rank before it even where the bands overlap
            // (Employee 75-225, Leader 175-500). A gain resolves the rank the way vanilla's level loop does once the XP
            // has animated in: the first rank whose band holds the target, else the last rank (HUDManager.cs:2957-2971).
            // A null entry is skipped here where vanilla would throw.
            int target = Math.Max(hud.localPlayerXP + gain, 0);
            int after = before;
            if (gain != 0)
            {
                after = count - 1;
                for (int i = 0; i < count; i++)
                {
                    PlayerLevel level = levels[i];
                    if (level != null && target >= level.XPMin && target < level.XPMax)
                    {
                        after = i;
                        break;
                    }
                }
            }

            string next = after + 1 < count ? levels[after + 1]?.levelName : null;
            if (string.IsNullOrWhiteSpace(next))
                next = null;
            PlayerLevel reached = levels[after];
            int remaining = next != null && reached != null ? Math.Max(reached.XPMax - target, 0) : -1;
            HudRoundEndRank.SetVanilla(gain, before, beforeName, after, next, remaining, after > before);
        }
    }
}
