using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Where the drop-off rows may stand: the tip cards they keep above and the control tips they keep below. The rows'
    /// attachment measures both against its own <c>Rows</c> once per <see cref="HudMotionStep"/> step while a row holds
    /// an object or a post waits.
    /// </summary>
    internal interface IHudPickupLane
    {
        /// <summary>
        /// The floor (its top edge bounds the rows) and the ceiling (its bottom edge does), each null while missing or
        /// inactive. Allocation-free.
        /// </summary>
        void Read(out RectTransform floor, out RectTransform ceiling);
    }
}
