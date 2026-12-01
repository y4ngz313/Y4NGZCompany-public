using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The camera picture as Under shows it, engine-free: its centre in frame px, the px of a 1440-high screen one frame px
    /// covers across and down, and the screen's width over its height. The scan's ring and the crosshair centre on it and
    /// carry their screen px to frame px through it (a length over the gain).
    /// </summary>
    internal readonly struct VisorPictureView
    {
        internal readonly float CentreX;
        internal readonly float CentreY;
        internal readonly float GainX;
        internal readonly float GainY;
        internal readonly float Aspect;

        internal VisorPictureView(float centreX, float centreY, float gainX, float gainY, float aspect)
        {
            CentreX = centreX;
            CentreY = centreY;
            GainX = gainX;
            GainY = gainY;
            Aspect = aspect;
        }

        /// <summary>
        /// The view from the picture's corners in frame px (<paramref name="frame"/>, y down) and in screen px
        /// (<paramref name="screen"/>, y up), both in <c>GetWorldCorners</c> order (bottom-left, top-left, top-right,
        /// bottom-right). False for a picture with no area; the view is still the one the corners give.
        /// </summary>
        internal static bool Of(Vector2[] frame, Vector2[] screen, out VisorPictureView view)
        {
            const float height = 2f * VisorScanTable.ScreenHalfHeight;
            float frameWidth = frame[3].x - frame[0].x;
            float frameHeight = frame[0].y - frame[1].y;
            float aspect = (screen[3].x - screen[0].x) / (screen[1].y - screen[0].y);
            view = new VisorPictureView((frame[0].x + frame[2].x) / 2f, (frame[0].y + frame[2].y) / 2f,
                height * aspect / frameWidth, height / frameHeight, aspect);
            return frameWidth > 0f && frameHeight > 0f && aspect > 0f && !float.IsInfinity(aspect);
        }
    }
}
