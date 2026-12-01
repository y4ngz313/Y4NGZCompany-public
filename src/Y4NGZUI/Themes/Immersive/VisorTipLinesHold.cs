using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's control tips' hold on the <c>Lines</c> node of Hairline's ControlTips prefab, under
    /// <see cref="Holder"/>. The start of a round force-restores every hold but the prefab theme's, so the tips call
    /// <see cref="Keep"/> once a frame: it takes the hold again when it is gone and writes nothing while it stands.
    /// </summary>
    internal static class VisorTipLinesHold
    {
        internal const string Holder = "Y4NGZUI.ImmersiveControlTips";

        /// <summary>
        /// Holds <paramref name="lines"/> under <see cref="Holder"/> when it does not already; true when it took the hold,
        /// false (nothing written) while the hold stands or without a group.
        /// </summary>
        internal static bool Keep(CanvasGroup lines)
        {
            if (lines == null || HudSuppressionRegistry.IsHeldBy(lines, Holder))
                return false;

            HudSuppressionRegistry.Suppress(lines, Holder);
            return true;
        }
    }
}
