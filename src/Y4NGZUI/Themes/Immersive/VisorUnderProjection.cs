using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Points carried through the UI camera onto <see cref="ImmersiveFrame.Under"/>'s plane, in frame px (x right, y down).
    /// Under sits nearer the eye than the canvas, so a point goes by a ray through the camera, not by
    /// <c>InverseTransformPoint</c>. The scan and the crosshair read the camera picture and the glass plane through it.
    /// </summary>
    internal static class VisorUnderProjection
    {
        private static readonly Vector3[] ViewWorld = new Vector3[4];
        private static readonly Vector2[] ViewScreen = new Vector2[4];
        private static readonly Vector2[] ViewCorners = new Vector2[4];

        /// <summary>The UI camera the HUD canvas draws through; null without the gameplay HUD host or its canvas.</summary>
        internal static Camera UiCamera()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            Canvas canvas = host != null ? host.SourceCanvas : null;
            return canvas != null ? canvas.worldCamera : null;
        }

        /// <summary>The camera picture's view on Under (<see cref="VisorPictureView.Of"/> over <see cref="Picture"/>); false without one.</summary>
        internal static bool View(Camera ui, out VisorPictureView view)
        {
            HUDManager hud = HUDManager.Instance;
            if (Picture(hud != null ? hud.playerScreenRectTransform : null, ui, ViewWorld, ViewScreen, ViewCorners))
                return VisorPictureView.Of(ViewCorners, ViewScreen, out view);

            view = default;
            return false;
        }

        /// <summary>
        /// <paramref name="world"/> through <paramref name="ui"/> onto <paramref name="under"/>: its screen point and its
        /// frame px there; false when the ray misses the plane (the frame px are then not meaningful).
        /// </summary>
        internal static bool Point(RectTransform under, Camera ui, Vector3 world, out Vector2 screen, out float x, out float y)
        {
            screen = RectTransformUtility.WorldToScreenPoint(ui, world);
            bool hit = RectTransformUtility.ScreenPointToLocalPointInRectangle(under, screen, ui, out Vector2 local);
            VisorGlassPoseModel.FramePoint(0f, 0f, out float originX, out float originY);
            x = local.x - originX;
            y = originY - local.y;
            return hit;
        }

        /// <summary>
        /// The picture's corners in <c>GetWorldCorners</c> order (bottom-left, top-left, top-right, bottom-right): in frame px
        /// on Under into <paramref name="corners"/> and in screen px into <paramref name="screen"/>, through
        /// <paramref name="world"/>; false without the picture, the camera or Under, or when a corner misses Under.
        /// </summary>
        internal static bool Picture(RectTransform picture, Camera ui, Vector3[] world, Vector2[] screen, Vector2[] corners)
        {
            RectTransform under = ImmersiveFrame.Under;
            if (under == null || picture == null || ui == null)
                return false;

            picture.GetWorldCorners(world);
            for (int c = 0; c < 4; c++)
            {
                if (!Point(under, ui, world[c], out Vector2 point, out float x, out float y))
                    return false;
                screen[c] = point;
                corners[c] = new Vector2(x, y);
            }

            return true;
        }

        /// <summary>
        /// The glass plane's frame px onto Under's through <paramref name="ui"/>, from where the frame's four corners land;
        /// false without the plane or Under, or when a corner misses Under.
        /// </summary>
        internal static bool Glass(Camera ui, out VisorPlaneMap toUnder)
        {
            toUnder = VisorPlaneMap.Identity;
            RectTransform plane = ImmersiveFrame.Plane;
            RectTransform under = ImmersiveFrame.Under;
            if (plane == null || under == null)
                return false;

            const float width = VisorFrameRim.FrameWidth;
            const float height = VisorFrameRim.FrameHeight;
            if (!GlassPoint(plane, under, ui, 0f, 0f, out float x0, out float y0)
                || !GlassPoint(plane, under, ui, width, 0f, out float x1, out float y1)
                || !GlassPoint(plane, under, ui, width, height, out float x2, out float y2)
                || !GlassPoint(plane, under, ui, 0f, height, out float x3, out float y3))
                return false;

            toUnder = VisorPlaneMap.Fit(width, height, x0, y0, x1, y1, x2, y2, x3, y3);
            return true;
        }

        private static bool GlassPoint(RectTransform plane, RectTransform under, Camera ui, float frameX, float frameY,
            out float x, out float y)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float localX, out float localY);
            return Point(under, ui, plane.TransformPoint(new Vector3(localX, localY, 0f)), out _, out x, out y);
        }
    }
}
