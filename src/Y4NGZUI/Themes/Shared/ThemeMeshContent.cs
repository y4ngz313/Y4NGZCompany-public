using System;
using System.Collections.Generic;
using System.Globalization;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// The content rule a theme mesh part meets before the frame draws it: readable, one colour and one UV channel 1
    /// (<c>uv2</c>) value per vertex, and every <c>uv2.y</c> a band the frame draws (0 dark edge, 1 ink, 2 halo, 3 glow).
    /// Engine-free, so the theme bundle builder, the runtime gate and the regression rows run the same rule.
    /// </summary>
    internal static class ThemeMeshContent
    {
        /// <summary>
        /// Null when the part passes, otherwise why it fails. <paramref name="colourCount"/> and <paramref name="uv2"/>
        /// count only when <paramref name="readable"/>, so an unreadable part may pass 0 and null for them;
        /// <paramref name="band"/> reads <c>uv2.y</c> from one element.
        /// </summary>
        internal static string Failure<TUv>(bool readable, int vertexCount, int colourCount, IReadOnlyList<TUv> uv2, Func<TUv, float> band)
        {
            if (!readable)
                return "not readable";
            if (colourCount != vertexCount)
                return $"{colourCount} colours for {vertexCount} vertices";

            int uvCount = uv2?.Count ?? 0;
            if (uvCount != vertexCount)
                return $"{uvCount} UV channel 1 values for {vertexCount} vertices";

            for (int i = 0; i < uvCount; i++)
            {
                float y = band(uv2[i]);
                if (y != 0f && y != 1f && y != 2f && y != 3f)
                    return $"vertex {i} has UV channel 1 y {y.ToString("R", CultureInfo.InvariantCulture)}, not a band 0, 1, 2 or 3";
            }

            return null;
        }
    }
}
