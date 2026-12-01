using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W5-A): world gravity projected onto the view plane as a unit (x, y) in screen axes (+x right, +y up),
    /// the "down" the visor post-process stages run drops and drips along: the stages' one gravity projection,
    /// engine-free so the regression rows can link it without Unity.
    /// <para>
    /// Inputs are the dot products of world down with the camera's right and up vectors. Looking level gives
    /// (0, -1). Where gravity barely crosses the glass (looking nearly straight up or down, projected length below
    /// <see cref="BlendBelow"/>) the direction is blended toward (0, -1) by <c>length / BlendBelow</c> and
    /// renormalised, so a tiny head roll there does not swing drops sideways. A zero-length or NaN projection gives
    /// (0, -1).
    /// </para>
    /// </summary>
    internal static class VisorGravityModel
    {
        /// <summary>Below this projected length gravity blends toward screen-down.</summary>
        internal const float BlendBelow = 0.3f;

        private const float MinLength = 1e-5f;
        private const float MinBlendedLength = 1e-4f;

        /// <summary>
        /// The screen-space down for <paramref name="downDotRight"/> = dot(world down, view right) and
        /// <paramref name="downDotUp"/> = dot(world down, view up): a unit vector, (0, -1) when degenerate.
        /// </summary>
        internal static void Project(float downDotRight, float downDotUp, out float x, out float y)
        {
            x = 0f;
            y = -1f;
            float length = MathF.Sqrt(downDotRight * downDotRight + downDotUp * downDotUp);
            if (!(length > MinLength))
                return;

            float px = downDotRight / length;
            float py = downDotUp / length;
            if (length < BlendBelow)
            {
                float weight = length / BlendBelow;
                px = Lerp(0f, px, weight);
                py = Lerp(-1f, py, weight);
                float blended = MathF.Sqrt(px * px + py * py);
                if (!(blended > MinBlendedLength))
                    return;

                px /= blended;
                py /= blended;
            }

            x = px;
            y = py;
        }

        private static float Lerp(float from, float to, float t) => from + (to - from) * t;
    }
}
