namespace Y4NGZUI
{
    internal readonly struct HoldRingSample
    {
        internal readonly float Fill;
        internal readonly float Alpha;
        internal bool Visible => Alpha > 0f;

        internal HoldRingSample(float fill, float alpha)
        {
            Fill = fill;
            Alpha = alpha;
        }
    }

    /// <summary>Reads presentation only: completion clears holdFillAmount before image fill fades.</summary>
    internal static class HoldRingPolicy
    {
        internal static HoldRingSample Sample(bool owned, bool visible, bool sourceEnabled,
            float holdFillAmount, float imageFill, float sourceAlpha)
        {
            float fill = Clamp01(imageFill);
            float alpha = Clamp01(sourceAlpha);
            // A stale completed Image keeps fill=1 indefinitely. It is not a new hold; only
            // vanilla's live hold or its still-visible fade may show that cached fill.
            if (!owned || !visible || !sourceEnabled || fill <= 0f
                || (holdFillAmount <= 0f && alpha <= 0.001f))
                alpha = 0f;
            return new HoldRingSample(fill, alpha);
        }

        private static float Clamp01(float value) => value > 0f ? (value < 1f ? value : 1f) : 0f;
    }
}
