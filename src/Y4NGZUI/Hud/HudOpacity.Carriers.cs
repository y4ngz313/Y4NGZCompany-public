using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    // #1882 (R2b): HUD opacity on the groups outside the seven stock elements whose alpha carries it: those a Y4NGZUI
    // writer multiplies by m itself (the Hairline prefab layers and lines) and those that mirror a stock group's live
    // alpha, which carries that element's factor (the themed chat, the plate hotbar row and status lane). Each is named
    // only while that writer drives it. When the factor changes, each one's displayed alpha and what a hold saved for it
    // (or what its running fade-in heads for) are rescaled by f_new / f_old in the same step, the rule the stock elements
    // follow (Rescale): a hold taken before the writer's next tick saves a value that carries the new factor, a fade in
    // flight runs between values that both carry it, and the hand-back lands on the value the writer goes on writing
    // (its writes are refused while the group is held). A writer that eases a value carrying m brings it to the new m on
    // its next tick (HudOpacity.Carry), by the same ratio. Walked only on a change.
    //
    // The factor a group's values carry also changes when its writer starts or stops driving it, which the writer
    // reports here (BeginCarrying, EndCarrying, BeginMirroring). Every transition that changes a group's factor, those and
    // the walk and the stock elements' Rescale, goes through one step, ScaleGroup: the displayed alpha and what a hold
    // saved for the group (or its running fade-in heads for) by the same ratio. The displayed alpha has to move with
    // them: the writer's guarded write is refused while the group is held or restoring, so a fade would otherwise run
    // from a value without the new factor toward one with it. On a free group the writer's own write follows in the same
    // call and lands where it always did. Start, stop and the walk use one condition, the writer's own test of whether it
    // drives the group, so a start and a change of m in the same frame rescale once: before the start the walk does not
    // name the group, after it the walk rescales from the factor the start set. Engine-light, so
    // HudCoreCompatibilityRegression links it; HudOpacity.Install.cs names the groups.
    internal static partial class HudOpacity
    {
        // More than the plugin ever names at once: the Vitals and Hotbar layers, the Clock instance's root, the
        // Notifications instance's Statuses lane and the ControlTips prefab's twelve lines.
        private const int CarrierCapacity = 32;

        private static readonly CanvasGroup[] CarrierBuffer = new CanvasGroup[CarrierCapacity];

        /// <summary>
        /// Fills the buffer with the groups outside the stock elements whose alpha carries HUD opacity because their
        /// writer drives them now, and returns how many: for null, those a Y4NGZUI writer multiplies by m itself; for a
        /// stock element, those that mirror its group's live alpha. Set by HudOpacity.Install.cs; null in the test
        /// projects until a row names its own groups.
        /// </summary>
        internal static Func<HUDElement, CanvasGroup[], int> Carriers;

        /// <summary>
        /// Counts the groups rescaled (<see cref="ScaleGroup"/>: a stock element's group, a carrier on the walk, a writer
        /// starting or stopping); none is ever rescaled by 1, so at m == 1 this never moves.
        /// </summary>
        internal static int GroupScales { get; private set; }

        /// <summary>
        /// A writer that multiplies <paramref name="group"/> by m starts driving it (a Hairline layer's first eased value,
        /// a ControlTips instance's first replay): its displayed alpha and what a hold saved for it, or its running
        /// fade-in heads for, carried no HUD opacity (the value of a layer no writer drives, a fresh instance's authored
        /// alpha) and carry m from now on, once. The walk names the group from now on.
        /// </summary>
        internal static void BeginCarrying(CanvasGroup group) => ScaleGroup(group, _multiplier);

        /// <summary>
        /// A Hairline layer's writer lets go of <paramref name="group"/> (its eased value about to be cleared, the layer
        /// back at 1): its displayed alpha and what a hold saved for it carry today's m, which
        /// <see cref="BeginCarrying"/> set and each change of m since moved (the walk names the layer exactly while its
        /// writer drives it), and carry none from now on. Today's m rather than the factor the writer's eased value
        /// carries, which waits for the writer's next tick.
        /// </summary>
        internal static void EndCarrying(CanvasGroup group) => ScaleGroup(group, Max / _multiplier);

        /// <summary>
        /// A writer that mirrors <paramref name="element"/>'s live group alpha into <paramref name="group"/> starts driving
        /// it again (a plate row shown, the plate status lane back from a prefab): its displayed alpha and what a hold
        /// saved for it carried <paramref name="carried"/> (1 before the writer's first write, else the element's factor
        /// when it last let go, see <see cref="EndMirroring"/>) and carry the element's factor now, once;
        /// <paramref name="carried"/> becomes it. The walk names the group from now on.
        /// </summary>
        internal static void BeginMirroring(CanvasGroup group, HUDElement element, ref float carried)
        {
            float factor = Apply(element, Max);
            ScaleGroup(group, factor / carried);
            carried = factor;
        }

        /// <summary>
        /// The mirror's writer stops driving its group, which keeps its last value: that value and what a hold saved for
        /// the group carry the element's factor now (the walk kept them there) and go on carrying it until the writer
        /// starts again, so nothing is rescaled (a ratio of 1); only the factor is remembered.
        /// </summary>
        internal static void EndMirroring(HUDElement element, ref float carried) => carried = Apply(element, Max);

        // Each carrier of source's factor (m for null), rescaled by ScaleGroup.
        private static void ScaleCarriers(HUDElement source, float ratio)
        {
            Func<HUDElement, CanvasGroup[], int> carriers = Carriers;
            if (carriers == null)
                return;

            int count = Math.Min(carriers(source, CarrierBuffer), CarrierCapacity);
            for (int i = 0; i < count; i++)
            {
                CanvasGroup group = CarrierBuffer[i];
                CarrierBuffer[i] = null;
                ScaleGroup(group, ratio);
            }
        }

        // The one step every change of a group's factor takes: its displayed alpha (written only on a change; a hidden
        // group shows 0, which stays 0) and what a hold saved for it or its running fade-in heads for, times ratio inside
        // 0..1. Nothing at all for a ratio of 1 or a missing group.
        private static void ScaleGroup(CanvasGroup group, float ratio)
        {
            if (ratio == Max || group == null)
                return;
            GroupScales++;
            float alpha = group.alpha;
            float shown = Mathf.Clamp01(alpha * ratio);
            if (shown != alpha)
                group.alpha = shown;
            HudSuppressionRegistry.ScaleHeld(group, ratio);
        }
    }
}
