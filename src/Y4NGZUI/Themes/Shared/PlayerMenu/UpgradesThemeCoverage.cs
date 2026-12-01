using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 H5: the consumer roots a theme's Upgrades attachments draw (the player menu
    /// <c>Y4NGZMenu</c>, the Command Net minimap, BetterArmory's ammo host, the XP token strip and,
    /// since #701, the perk status row <c>Y4NGZPerkStatus</c>), so the color-preset polish
    /// (<c>VanillaUiThemePolish</c>) neither paints nor restores anything under them: Hairline sets
    /// those colors from its own inks, and an ink such as the low-ammo count's Accent #FC7200 reads
    /// to the polish as a preset-family color it would repaint. Each attachment registers its root
    /// while it draws it (the ammo row's only while its compact display is active) and unregisters it
    /// by reference, so a root the consumer destroyed first still unregisters. With no attachment
    /// live nothing is owned and the polish recolors these surfaces as it does any stock UI.
    /// </summary>
    internal static class UpgradesThemeCoverage
    {
        // One entry per live attachment: at most one per surface.
        private static readonly List<Transform> Roots = new List<Transform>(5);

        /// <summary>Marks <paramref name="root"/> and everything under it as drawn by the theme; a null root is ignored.</summary>
        internal static void Register(Transform root)
        {
            if ((object)root != null)
                Roots.Add(root);
        }

        /// <summary>Drops one registration of <paramref name="root"/>, matched by reference (a destroyed root still matches).</summary>
        internal static void Unregister(Transform root)
        {
            for (int i = Roots.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(Roots[i], root))
                {
                    Roots.RemoveAt(i);
                    return;
                }
            }
        }

        /// <summary>
        /// True while a theme draws an Upgrades surface and <paramref name="target"/> is its root or under
        /// it (the preset walks skip it). One count check when nothing is registered; allocation-free.
        /// </summary>
        internal static bool ThemeOwnsTransform(Transform target)
        {
            if (Roots.Count == 0 || target == null)
                return false;

            for (int i = 0; i < Roots.Count; i++)
            {
                // A destroyed root owns nothing (and IsChildOf refuses one).
                Transform root = Roots[i];
                if (root != null && target.IsChildOf(root))
                    return true;
            }
            return false;
        }
    }
}
