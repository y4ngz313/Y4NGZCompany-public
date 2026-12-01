namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): Compass = Always's pin on the compass's stock target (<c>CompassCoverage</c>) with HUD opacity
    /// (<see cref="HudOpacity"/>). The pin is the steady alpha × m, and the target found when the pin began is kept
    /// without m, so a release after m changed hands back the new m × that target. At m == 1 both are the floats
    /// <c>CompassCoverage</c> wrote before. Engine-light, so HudCoreCompatibilityRegression runs it.
    /// </summary>
    internal static class CompassAlwaysTarget
    {
        /// <summary>
        /// Pins <paramref name="element"/>'s live target at <paramref name="always"/> × m, writing only on a change, and
        /// nothing while the target is 0 (a hide). The first pin keeps the target it found, without m, in
        /// <paramref name="found"/> and sets <paramref name="overridden"/>.
        /// </summary>
        internal static void Enforce(HUDElement element, float always, ref bool overridden, ref float found)
        {
            float target = element.targetAlpha;
            if (target == 0f)
                return;

            if (!overridden)
            {
                found = HudOpacity.Remove(element, target);
                overridden = true;
            }

            float pinned = HudOpacity.Apply(element, always);
            if (target != pinned)
                element.targetAlpha = pinned;
        }

        /// <summary>Hands <paramref name="element"/> back the target the pin found, with m as it is now.</summary>
        internal static void Release(HUDElement element, float found) =>
            element.targetAlpha = HudOpacity.Apply(element, found);
    }
}
