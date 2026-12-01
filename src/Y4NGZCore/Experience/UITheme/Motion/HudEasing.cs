namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The easing curves theme motion shares.</summary>
    internal enum HudEase
    {
        /// <summary>Constant speed.</summary>
        Linear = 0,

        /// <summary>Hermite ease in and out (3t^2 - 2t^3).</summary>
        SmoothStep = 1,

        /// <summary>Fast start, cubic settle.</summary>
        OutCubic = 2,

        /// <summary>Cubic ease in, then cubic ease out.</summary>
        InOutCubic = 3,

        /// <summary>Overshoots past 1 and settles back; the value leaves 0..1 mid-curve.</summary>
        OutBack = 4
    }

    /// <summary>
    /// Evaluates a <see cref="HudEase"/>. Engine-free (no <c>UnityEngine</c>), so
    /// off-engine harnesses link this file and run the real curves.
    /// </summary>
    internal static class HudEasing
    {
        // The common "back" overshoot (about 10 %).
        private const float BackOvershoot = 1.70158f;

        /// <summary>
        /// The eased value of <paramref name="t"/> clamped to 0..1 (NaN counts as 0): exactly 0 at
        /// the start and 1 at the end for every curve. An undefined ease is <see cref="HudEase.Linear"/>.
        /// </summary>
        internal static float Evaluate(HudEase ease, float t)
        {
            if (!(t > 0f))
                return 0f;
            if (t >= 1f)
                return 1f;

            switch (ease)
            {
                case HudEase.SmoothStep:
                    return t * t * (3f - 2f * t);
                case HudEase.OutCubic:
                {
                    float u = 1f - t;
                    return 1f - u * u * u;
                }
                case HudEase.InOutCubic:
                {
                    if (t < 0.5f)
                        return 4f * t * t * t;
                    float u = 2f - 2f * t;
                    return 1f - u * u * u * 0.5f;
                }
                case HudEase.OutBack:
                {
                    float u = t - 1f;
                    return 1f + (BackOvershoot + 1f) * u * u * u + BackOvershoot * u * u;
                }
                default:
                    return t;
            }
        }
    }
}
