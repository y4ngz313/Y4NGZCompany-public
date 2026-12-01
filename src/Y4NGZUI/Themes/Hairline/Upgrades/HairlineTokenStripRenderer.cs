using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: Hairline's presentation of Y4NGZUpgrades' XP token strip (<see cref="HudSurface.TokenStrip"/>).</summary>
    internal sealed class HairlineTokenStripRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform strip)
                || HairlineUpgradesHudLook.ClassifyRoot(root.name) != HairlineUpgradesHudRoot.TokenStrip)
            {
                throw new ArgumentException(
                    $"The token strip root must be the RectTransform {HairlineUpgradesHudLook.TokenStripRoot}.", nameof(root));
            }

            return HairlineTokenStripAttachment.Attach(strip);
        }
    }
}
