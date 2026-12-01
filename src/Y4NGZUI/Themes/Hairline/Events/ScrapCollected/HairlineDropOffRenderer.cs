using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>Hairline's <see cref="HudSurface.ScrapCollected"/> renderer; see <see cref="HairlineDropOffAttachment"/>.</summary>
    internal sealed class HairlineDropOffRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root) =>
            new HairlineDropOffAttachment(
                ScrapCollectedHud.FindThemeHost(root) ?? throw new ArgumentException("Not the scrap cards view.", nameof(root)),
                root);
    }
}
