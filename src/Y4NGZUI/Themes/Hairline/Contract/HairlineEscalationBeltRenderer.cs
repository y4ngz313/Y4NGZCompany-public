using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H4: Hairline's presentation of Contracted's escalation belt (<see cref="HudSurface.EscalationBelt"/>).</summary>
    internal sealed class HairlineEscalationBeltRenderer : HudSurfaceRenderer
    {
        public override HudSurfaceAttachment Attach(Transform root)
        {
            if (!(root is RectTransform belt))
                throw new ArgumentException("The escalation belt root must be a RectTransform.", nameof(root));
            return HairlineEscalationBeltAttachment.Attach(belt);
        }
    }
}
