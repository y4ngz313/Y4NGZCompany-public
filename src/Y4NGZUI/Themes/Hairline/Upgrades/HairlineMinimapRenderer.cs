using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: Hairline's presentation of Y4NGZUpgrades' Command Net minimap (<see cref="HudSurface.Minimap"/>).</summary>
    internal sealed class HairlineMinimapRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform minimap)
                || HairlineUpgradesHudLook.ClassifyRoot(root.name) != HairlineUpgradesHudRoot.Minimap)
            {
                throw new ArgumentException(
                    $"The minimap root must be the RectTransform {HairlineUpgradesHudLook.MinimapRoot}.", nameof(root));
            }

            return HairlineMinimapAttachment.Attach(minimap);
        }
    }
}
