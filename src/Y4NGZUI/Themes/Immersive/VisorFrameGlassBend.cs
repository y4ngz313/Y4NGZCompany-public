using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The glass's "between" rule (<see cref="VisorGlassBend"/>) for the frame's drawing kit: a label placed at a flat
    /// frame point and a rule drawn along a flat row both land bent onto the visor. Also the gate of the surfaces that
    /// escape the gameplay HUD's root gate (the round-end page and the quota banners): their group ignores the root, so
    /// the gate reaches them only as <see cref="GateAlpha"/>, which they multiply into their alpha each frame they show.
    /// </summary>
    internal static class VisorFrameGlassBend
    {
        /// <summary>
        /// Anchors <paramref name="label"/>'s baseline at flat frame (<paramref name="x"/>, <paramref name="y"/>), bent with
        /// the rule: the anchor lands at <see cref="VisorGlassBend.Y"/> and the text leans and bends with the row about it.
        /// </summary>
        internal static void Place(VisorFrameLabel label, float x, float y) =>
            label.Place(x, VisorGlassBend.Y(x, y), VisorGlassBend.Slope(x, y), 0f, VisorGlassBend.Curve(x, y));

        /// <summary>
        /// One rule along the flat row <paramref name="y"/> from <paramref name="x0"/> to <paramref name="x1"/>, bent with
        /// the rule: a point at each end and at every rim sample between, where the bent row turns, so the strip follows it
        /// exactly.
        /// </summary>
        internal static void Rule(VisorFrameStrokes strokes, float x0, float x1, float y, float level, float width, Color32 colour)
        {
            strokes.Begin();
            strokes.Point(x0, VisorGlassBend.Y(x0, y), level);
            int first = (int)Mathf.Floor(x0 / VisorGlassBend.Step - 0.5f) + 1;
            for (int i = first; ; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (!(x < x1))
                    break;
                if (x > x0)
                    strokes.Point(x, VisorGlassBend.Y(x, y), level);
            }

            strokes.Point(x1, VisorGlassBend.Y(x1, y), level);
            strokes.End(width, false, colour);
        }

        /// <summary>
        /// Frees <paramref name="group"/> from the gameplay HUD root's gate (as the moon card's group is), so vanilla's
        /// HideHUD and a round-end hide of the root do not fade it; <see cref="GateAlpha"/> is its gate instead.
        /// </summary>
        internal static void FreeOfRootGate(CanvasGroup group)
        {
            if (group != null && !group.ignoreParentGroups)
                group.ignoreParentGroups = true;
        }

        /// <summary>
        /// The round-end glass's gate as an alpha (<see cref="GameplayHudHost.RoundEndGlassAlpha"/>): 0 under a
        /// non-gameplay scene, the pause menu, a competing modal or the Hide HUD key, faded both ways; 1 with no host.
        /// Read once a frame by each surface that shows.
        /// </summary>
        internal static float GateAlpha => GameplayHudHost.RoundEndGlassAlpha;
    }
}
