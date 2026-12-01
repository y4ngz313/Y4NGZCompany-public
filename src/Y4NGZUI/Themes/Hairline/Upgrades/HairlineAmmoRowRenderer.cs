using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: Hairline's presentation of BetterArmory's ammo and throwable rows (<see cref="HudSurface.AmmoRow"/>).</summary>
    internal sealed class HairlineAmmoRowRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform host)
                || HairlineUpgradesHudLook.ClassifyRoot(root.name) != HairlineUpgradesHudRoot.AmmoRow)
            {
                throw new ArgumentException(
                    $"The ammo row root must be the RectTransform {HairlineUpgradesHudLook.AmmoRowRoot}.", nameof(root));
            }

            return HairlineAmmoRowAttachment.Attach(host);
        }
    }
}
