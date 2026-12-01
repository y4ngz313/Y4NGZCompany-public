using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#701: Hairline's presentation of Y4NGZUpgrades' perk status row (<see cref="HudSurface.PerkStatus"/>).</summary>
    internal sealed class HairlinePerkStatusRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform row)
                || HairlineUpgradesHudLook.ClassifyRoot(root.name) != HairlineUpgradesHudRoot.PerkStatus)
            {
                throw new ArgumentException(
                    $"The perk status root must be the RectTransform {HairlineUpgradesHudLook.PerkStatusRoot}.", nameof(root));
            }

            return HairlinePerkStatusAttachment.Attach(row);
        }
    }
}
