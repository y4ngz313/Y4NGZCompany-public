using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Immersive's presentation of Y4NGZUpgrades' player menu (<see cref="HudSurface.PlayerMenu"/>): the live menu restyled flat in
    /// place (<see cref="VisorPlayerMenuAttachment"/>). <see cref="ImmersiveThemePackage"/> hands it out only while the frame draws.
    /// </summary>
    internal sealed class VisorPlayerMenuRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform menu))
                throw new ArgumentException("The player menu root must be a RectTransform.", nameof(root));
            return VisorPlayerMenuAttachment.Attach(menu);
        }
    }
}
