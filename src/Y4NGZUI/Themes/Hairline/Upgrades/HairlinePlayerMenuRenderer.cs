using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: Hairline's presentation of Y4NGZUpgrades' player menu (<see cref="HudSurface.PlayerMenu"/>).</summary>
    internal sealed class HairlinePlayerMenuRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform menu))
                throw new ArgumentException("The player menu root must be a RectTransform.", nameof(root));
            return HairlinePlayerMenuAttachment.Attach(menu);
        }
    }
}
