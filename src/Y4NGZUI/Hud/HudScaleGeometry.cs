namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): where a place inside a box lands once <see cref="HudScale"/> shrinks the box about its pivot, for the two
    /// prompt columns that clear Contracted's card. The card is a child of the stock HUD box (<c>HUDManager.HUDContainer</c>),
    /// so it shrinks with the HUD, and its reservation (<see cref="ContractHudLayoutBridge"/>) is a place in that box rather
    /// than on the screen. Scale 1 returns every input unchanged. Engine-free, so the settings suite runs the columns over it.
    /// </summary>
    internal static class HudScaleGeometry
    {
        /// <summary>
        /// <paramref name="value"/>, one axis as laid out at scale 1, once its box is scaled by <paramref name="scale"/> about
        /// <paramref name="pivot"/> on the same axis: pivot + scale x (value - pivot). Scale 1, a scale that is not a positive
        /// number, or a pivot that is not a finite number returns <paramref name="value"/> itself.
        /// </summary>
        internal static float About(float value, float pivot, float scale) =>
            scale == 1f || !(scale > 0f) || float.IsInfinity(scale) || !Finite(pivot)
                ? value
                : pivot + scale * (value - pivot);

        /// <summary>
        /// Contracted's reserved edge (1080-reference units down from the screen's top) on the screen once the stock HUD box,
        /// and the card in it, is scaled by <paramref name="boxScale"/> about its centre at <paramref name="boxCentre1080"/>.
        /// No reservation (0 or less, or not a number) stays as it is.
        /// </summary>
        internal static float ReservedEdge(float reservedTop1080, float boxCentre1080, float boxScale) =>
            reservedTop1080 > 0f ? About(reservedTop1080, boxCentre1080, boxScale) : reservedTop1080;

        /// <summary>
        /// The distance from the canvas's top down to the box's top as the box lays out at scale 1, from
        /// <paramref name="measuredInset"/> (read through the scaled box), the box's top above its pivot in box units and
        /// <paramref name="boxScale"/>, the canvas units one box unit spans: scaling about the pivot moves the top down by
        /// (1 - scale) x topAbovePivot. Scale 1, or an input that is not a usable number, returns the measured inset.
        /// </summary>
        internal static float LayoutTopInset(float measuredInset, float topAbovePivot, float boxScale) =>
            boxScale == 1f || !(boxScale > 0f) || float.IsInfinity(boxScale) || !Finite(topAbovePivot)
                ? measuredInset
                : measuredInset - (1f - boxScale) * topAbovePivot;

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
