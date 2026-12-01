using UnityEngine;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 G3i: Hairline's color for each rank tier on the round-end XP panel's rank text, given to Core's
    /// <c>HudRoundEndPrefabRenderer.RankTierColor</c>. The tier is the index of the rank in vanilla's
    /// <c>playerLevels</c>; vanilla ships five ranks (Intern, Part-timer, Employee, Leader, Boss), and a provider such as
    /// Y4NGZUpgrades publishes its tier on the same 0..4 scale. An unknown tier keeps the prefab's authored blue.
    /// </summary>
    internal static class HairlineRankTierColors
    {
        // By vanilla rank: Intern grey #A0A0A0, Part-timer Ink, Employee the authored blue #00B2FF, Leader violet
        // #A35CFF, Boss Accent.
        private static readonly Color[] Tiers =
        {
            new Color32(0xA0, 0xA0, 0xA0, 0xFF),
            HairlineStyle.Ink,
            new Color32(0x00, 0xB2, 0xFF, 0xFF),
            new Color32(0xA3, 0x5C, 0xFF, 0xFF),
            HairlineStyle.Accent,
        };

        /// <summary>
        /// The color of <paramref name="tier"/>: null below 0 (unknown: the authored color), the Boss color past the
        /// last rank. Allocation-free.
        /// </summary>
        internal static Color? Of(int tier)
        {
            if (tier < 0)
                return null;
            return Tiers[tier < Tiers.Length ? tier : Tiers.Length - 1];
        }
    }
}
