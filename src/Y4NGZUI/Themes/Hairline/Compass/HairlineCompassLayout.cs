using System;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523: vanilla compass-art alignment for a runtime-drawn compass.
    /// Hairline's compass geometry is authored in its clock prefab.
    /// </summary>
    internal static class HairlineCompassLayout
    {
        /// <summary>
        /// Where north sits in vanilla's <c>compassUI</c> art, as a fraction of its width: the least-squares
        /// fit over its four letters (N 0.2244, E 0.4755, S 0.7261, W 0.9773, a quarter turn apart).
        /// </summary>
        internal const float ArtNorthU = 0.2258f;

        /// <summary>
        /// Turns from the strip's centre to the letter of the heading being faced, in [-0.5, 0.5).
        /// Vanilla scrolls the strip to <c>uvRect.x = yaw / 360 + compassOffset</c> (<c>HUDManager.cs:1764</c>),
        /// which puts <c>yaw / 360 + compassOffset + 0.5</c> at the strip's centre; the art's letters sit
        /// elsewhere (-0.037 turn with the scene's <c>compassOffset</c> -0.237), so the strip moves by
        /// minus this to bring the facing letter under the centred caret.
        /// </summary>
        internal static float ReadingShiftTurns(float compassOffset)
        {
            if (float.IsNaN(compassOffset) || float.IsInfinity(compassOffset))
                return 0f;
            float turns = ArtNorthU - (compassOffset + 0.5f);
            return turns - (float)Math.Floor(turns + 0.5f);
        }
    }
}
