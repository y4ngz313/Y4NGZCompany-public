using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1614 (S2): the rules of the stock control-tip column's clearance under Contracted's card, shared by
    /// <see cref="PromptStockColumnOffset"/> and its off-engine rows. Every length is in 1080-reference units
    /// downward from the screen's top (Contracted's reservation), or in the line parent's local units.
    /// </summary>
    internal static class PromptStockColumnPolicy
    {
        private const float ReferenceHeight = 1080f;

        /// <summary>
        /// The offset applies while the stock HUD owns ControlTips and its tilted lines show: the effective
        /// <c>[Elements] Control Tip Style</c> is Vanilla or Straightened. Minimal hides the lines and draws its own labels,
        /// already below the reservation; Y4ngzUi and third-party owners draw their own column.
        /// </summary>
        internal static bool Applies(HudSurfaceOwner owner, VanillaTooltipType chosen, HudTheme theme) =>
            owner.Kind == HudSurfaceOwnerKind.Stock
            && VanillaTooltipPolicy.Effective(chosen, theme, owner) != VanillaTooltipType.Minimal;

        /// <summary>
        /// How far down (line-parent local units) the column moves so its top clears
        /// <paramref name="reservedTop1080"/>: nothing while there is no reservation or the column already sits
        /// below it. The reservation carries the card's own clearance, so none is added. 0 for any non-finite or
        /// negative input.
        /// </summary>
        internal static float LocalShift(float reservedTop1080, float columnTop1080, float localUnitsPer1080)
        {
            if (!IsUsable(reservedTop1080) || !IsUsable(columnTop1080) || !IsUsable(localUnitsPer1080)
                || reservedTop1080 <= 0f)
                return 0f;
            float shift = Math.Max(0f, reservedTop1080 - columnTop1080) * localUnitsPer1080;
            return IsUsable(shift) ? shift : 0f;
        }

        /// <summary>
        /// The column's top in 1080-reference units from a screen-pixel y (origin bottom-left); NaN, which
        /// <see cref="LocalShift"/> treats as no shift, without a usable screen.
        /// </summary>
        internal static float ColumnTop1080(float topScreenY, float screenHeight) =>
            IsUsable(screenHeight) && screenHeight > 0f && !float.IsNaN(topScreenY) && !float.IsInfinity(topScreenY)
                ? (screenHeight - topScreenY) * ReferenceHeight / screenHeight
                : float.NaN;

        /// <summary>
        /// Line-parent local units per 1080-reference unit, from the screen pixels one parent-local unit spans
        /// upward; 0 (no shift) for a degenerate or flipped projection.
        /// </summary>
        internal static float LocalUnitsPer1080(float screenHeight, float screenDyPerLocalUnit) =>
            IsUsable(screenHeight) && screenHeight > 0f && IsUsable(screenDyPerLocalUnit) && screenDyPerLocalUnit > 1e-4f
                ? screenHeight / (ReferenceHeight * screenDyPerLocalUnit)
                : 0f;

        private static bool IsUsable(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
    }
}
