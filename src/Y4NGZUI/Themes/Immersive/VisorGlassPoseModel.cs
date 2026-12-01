using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>A point or offset in camera space: x right, y up, z forward, metres.</summary>
    internal readonly struct GlassVector
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Z;

        internal GlassVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>A rotation in camera space as Unity stores it: x, y, z, w of a unit quaternion, left-handed.</summary>
    internal readonly struct GlassQuaternion
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Z;
        internal readonly float W;

        internal GlassQuaternion(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }
    }

    /// <summary>
    /// The numbers of the three nested transforms that carry content fixed on the helmet's glass through the game
    /// camera onto the HUD canvas: <c>Eye</c> &gt; <c>Pose</c> &gt; <c>Plane</c>.
    /// <list type="bullet">
    /// <item><c>Eye</c> sits at the UI camera's eye moved in the canvas plane to the camera picture's centre,
    /// <c>eyeDistance</c> canvas units in front of the canvas plane, scaled by <see cref="EyeScale"/> so that a
    /// camera-space point (x, y, z) lands on the canvas at the picture's centre plus
    /// (x / z * pictureWidth / (cameraAspect * t), y / z * pictureHeight / t), t = 2 tan(fov / 2): where the game camera
    /// draws it inside the picture rectangle, the camera picture stretched over pictureWidth x pictureHeight canvas
    /// units.</item>
    /// <item><c>Pose</c> carries the helmet's motion from rest (<see cref="Motion"/>): localRotation the turn,
    /// localPosition the shift, localScale the helmet's size against vanilla's.</item>
    /// <item><c>Plane</c> sits at local (0, 0, glassDepth) with <see cref="PlaneScale"/> times the fit factor
    /// (<see cref="VisorFrameFit"/>, 1 wherever the screen shows the whole frame); content on it is laid out in frame px
    /// (<see cref="VisorFrameRim"/>) at <see cref="FramePoint"/>.</item>
    /// </list>
    /// Frame px are fixed in camera space at the rest field of view the rim was measured at
    /// (<see cref="VisorHelmetSpaceModel.RestFieldOfView"/>), like the helmet model: at rest and that field of view they
    /// land on the canvas where they sit on a 2560 x 1440 screen showing the stock camera picture. They keep their place
    /// on the helmet when the picture's shape or the live field of view changes: a wider live view draws the helmet and
    /// the frame smaller about the picture's centre by tan(rest / 2) / tan(live / 2), unless a mod scales the helmet to
    /// make up for it, which the scale carries. The frame is authored about vanilla's rest place
    /// (<see cref="VanillaRestPosition"/>): a helmet scaled about the eye (its target point moved with it) takes no shift, a
    /// helmet scaled about its own origin at vanilla's place shifts, and only a shift makes the depth matter.
    /// </summary>
    internal static class VisorGlassPoseModel
    {
        // The stock 16:9 reading of the camera picture's rectangle against the canvas, from the scene and two stills:
        // its size and its centre's offset as shares of the canvas width and height, x right, y up.
        internal const float RestPictureWidthShare = 901.3f / 900f;
        internal const float RestPictureHeightShare = 523.15f / 506.25f;
        internal const float RestPictureCentreX = -0.6f / 900f;
        internal const float RestPictureCentreY = -0.6f / 506.25f;

        /// <summary>
        /// The frame px of the stock picture's centre, <see cref="FramePoint"/>'s origin: <c>Plane</c>'s fit factor
        /// (<see cref="VisorFrameFit"/>) draws the frame smaller about it.
        /// </summary>
        internal const float OriginX = VisorFrameRim.FrameWidth * (0.5f + RestPictureCentreX);

        internal const float OriginY = VisorFrameRim.FrameHeight * (0.5f - RestPictureCentreY);

        private const double RadiansPerHalfDegree = Math.PI / 360.0;

        /// <summary>
        /// Vanilla's <c>localVisorTargetPoint</c> (<c>HUDHelmetPosition</c>) from the eye on the gameplay camera's axes, metres:
        /// local (0.01, -0.048, -0.053) under the camera, whose world scale is the player model's 2 times its rig's 0.5608136.
        /// The place the frame is authored about.
        /// </summary>
        internal static readonly GlassVector VanillaRestPosition =
            new GlassVector(0.01f * CameraScale, -0.048f * CameraScale, -0.053f * CameraScale);

        private const float CameraScale = 2f * 0.5608136f;

        // A live rest this close to a known place (0.2 mm, squared, metres) is that place: inside these bands world-position rounding
        // far from the origin never reaches the fit; outside them (a target moved some other way) the rest carries it as the live pose does.
        private const double RestPlaceToleranceSquared = 0.0002 * 0.0002;

        /// <summary>
        /// <c>Eye</c>'s local scale: (pictureWidth / (cameraAspect * t * glassDepth), pictureHeight / (t * glassDepth),
        /// eyeDistance / glassDepth), t = 2 tan(fov / 2). A point at depth glassDepth lies on the canvas plane. Every input
        /// is read live: the picture rectangle in canvas units, the game camera's aspect and live vertical field of view
        /// in degrees, and the UI eye's distance from the canvas plane in canvas units.
        /// </summary>
        internal static void EyeScale(float pictureWidth, float pictureHeight, float cameraAspect, float fovDegrees, float eyeDistance,
            float glassDepth, out float x, out float y, out float z)
        {
            double span = Span(fovDegrees) * glassDepth;
            x = (float)(pictureWidth / (cameraAspect * span));
            y = (float)(pictureHeight / span);
            z = eyeDistance / glassDepth;
        }

        /// <summary>
        /// <c>Plane</c>'s local x and y scale, metres per <see cref="FramePoint"/> unit:
        /// x = StockAspect * t * glassDepth / (2560 * <see cref="RestPictureWidthShare"/>),
        /// y = t * glassDepth / (1440 * <see cref="RestPictureHeightShare"/>), t = 2 tan(rest / 2), with StockAspect the
        /// stock picture's 860:520 and rest <see cref="VisorHelmetSpaceModel.RestFieldOfView"/>, the field of view the
        /// frame px were measured at. Helmet-space constants: neither the live canvas nor the live field of view enters,
        /// so frame px keep their place on the helmet. Its z scale stays 1.
        /// </summary>
        internal static void PlaneScale(float glassDepth, out float x, out float y)
        {
            double span = Span(VisorHelmetSpaceModel.RestFieldOfView) * glassDepth;
            x = (float)(VisorGlassEdgeModel.StockAspect * span / (VisorFrameRim.FrameWidth * (double)RestPictureWidthShare));
            y = (float)(span / (VisorFrameRim.FrameHeight * (double)RestPictureHeightShare));
        }

        /// <summary>
        /// <c>Plane</c>-local position, before <see cref="PlaneScale"/>, of frame px (<paramref name="frameX"/>,
        /// <paramref name="frameY"/>): measured from the stock picture's centre (<see cref="OriginX"/>, <see cref="OriginY"/>),
        /// y up. The one conversion from frame px.
        /// </summary>
        internal static void FramePoint(float frameX, float frameY, out float x, out float y)
        {
            x = frameX - OriginX;
            y = OriginY - frameY;
        }

        /// <summary>
        /// The helmet's motion in camera space from its rest pose to its live pose, both relative to the camera, with its
        /// size against vanilla's along the camera's axes (<paramref name="scale"/>, Pose's localScale):
        /// <paramref name="turn"/> = liveRotation * inverse(restRotation) and <paramref name="shift"/> = livePosition -
        /// turn * (scale ⊙ authoredRest), so a point p fixed to a helmet of vanilla's size at the authored rest place is at
        /// turn * (scale ⊙ p) + shift on the live helmet. The authored rest is vanilla's place
        /// (<see cref="VanillaRestPosition"/>), read from <paramref name="restPosition"/> when that sits within 0.2 mm of
        /// it (a helmet scaled about its own origin) or of that place scaled (a helmet scaled about the eye, no shift at
        /// rest), else vanilla's place itself.
        /// </summary>
        internal static void Motion(GlassVector restPosition, GlassQuaternion restRotation, GlassVector livePosition,
            GlassQuaternion liveRotation, GlassVector scale, out GlassQuaternion turn, out GlassVector shift)
        {
            // The rest rotation's inverse: its conjugate over its squared length.
            double norm = (double)restRotation.X * restRotation.X + (double)restRotation.Y * restRotation.Y
                + (double)restRotation.Z * restRotation.Z + (double)restRotation.W * restRotation.W;
            double ix = -restRotation.X / norm;
            double iy = -restRotation.Y / norm;
            double iz = -restRotation.Z / norm;
            double iw = restRotation.W / norm;

            double lx = liveRotation.X;
            double ly = liveRotation.Y;
            double lz = liveRotation.Z;
            double lw = liveRotation.W;
            double tx = lw * ix + lx * iw + ly * iz - lz * iy;
            double ty = lw * iy + ly * iw + lz * ix - lx * iz;
            double tz = lw * iz + lz * iw + lx * iy - ly * ix;
            double tw = lw * iw - lx * ix - ly * iy - lz * iz;
            turn = new GlassQuaternion((float)tx, (float)ty, (float)tz, (float)tw);

            // turn * (scale ⊙ authoredRest): v + 2w (q x v) + 2 q x (q x v), q the turn's vector part.
            AuthoredRest(restPosition, scale, out double ax, out double ay, out double az);
            double vx = ax * scale.X;
            double vy = ay * scale.Y;
            double vz = az * scale.Z;
            double cx = ty * vz - tz * vy;
            double cy = tz * vx - tx * vz;
            double cz = tx * vy - ty * vx;
            double rx = vx + 2.0 * (tw * cx + ty * cz - tz * cy);
            double ry = vy + 2.0 * (tw * cy + tz * cx - tx * cz);
            double rz = vz + 2.0 * (tw * cz + tx * cy - ty * cx);
            shift = new GlassVector((float)(livePosition.X - rx), (float)(livePosition.Y - ry), (float)(livePosition.Z - rz));
        }

        /// <summary>
        /// The shift of the helmet at its rest pose against the authored rest place (<see cref="Motion"/> with no turn):
        /// <paramref name="restPosition"/> - <paramref name="scale"/> ⊙ authoredRest. Zero for a helmet of vanilla's size at vanilla's
        /// place and for a helmet scaled about the eye; a target moved some other way leaves the difference as the shift.
        /// <paramref name="atPlace"/> is whether the rest sat at vanilla's place or at that place scaled.
        /// </summary>
        internal static GlassVector RestShift(GlassVector restPosition, GlassVector scale, out bool atPlace)
        {
            atPlace = AuthoredRest(restPosition, scale, out double ax, out double ay, out double az);
            return new GlassVector((float)(restPosition.X - ax * scale.X), (float)(restPosition.Y - ay * scale.Y),
                (float)(restPosition.Z - az * scale.Z));
        }

        // The rest place the frame is authored about, as the live rest gives it: the live rest itself when it sits at vanilla's
        // place, the live rest over the scale when it sits at vanilla's place scaled (so scale ⊙ authored is the live rest
        // whatever the rounding), else vanilla's place. Double, so that product stays exact. False on the last branch: the live
        // rest sat at neither place.
        private static bool AuthoredRest(GlassVector rest, GlassVector scale, out double x, out double y, out double z)
        {
            GlassVector vanilla = VanillaRestPosition;
            if (DistanceSquared(rest, vanilla.X, vanilla.Y, vanilla.Z) <= RestPlaceToleranceSquared)
            {
                x = rest.X;
                y = rest.Y;
                z = rest.Z;
                return true;
            }
            if (DistanceSquared(rest, (double)vanilla.X * scale.X, (double)vanilla.Y * scale.Y, (double)vanilla.Z * scale.Z)
                <= RestPlaceToleranceSquared)
            {
                x = (double)rest.X / scale.X;
                y = (double)rest.Y / scale.Y;
                z = (double)rest.Z / scale.Z;
                return true;
            }
            x = vanilla.X;
            y = vanilla.Y;
            z = vanilla.Z;
            return false;
        }

        private static double DistanceSquared(GlassVector a, double x, double y, double z)
        {
            double dx = a.X - x;
            double dy = a.Y - y;
            double dz = a.Z - z;
            return dx * dx + dy * dy + dz * dz;
        }

        /// <summary>
        /// Frame px (<paramref name="frameX"/>, <paramref name="frameY"/>) to canvas units through <c>Eye</c> &gt; <c>Pose</c> &gt;
        /// <c>Plane</c>, as the live transforms compose: <see cref="FramePoint"/> and <see cref="PlaneScale"/> times the fit factor
        /// <paramref name="fit"/> (<see cref="VisorFrameFit"/>, 1 for the frame at its full size) on the plane at
        /// <paramref name="glassDepth"/>, Pose's scale, <paramref name="turn"/> and <paramref name="shift"/> (<see cref="Motion"/>),
        /// then <see cref="EyeScale"/> moved to the picture's centre (<paramref name="pictureCentreX"/>,
        /// <paramref name="pictureCentreY"/>, canvas units from the UI camera, y up) and projected by the UI eye
        /// <paramref name="eyeDistance"/> canvas units from the canvas plane. The result is in canvas units from the point under
        /// the UI camera.
        /// </summary>
        internal static void CanvasPoint(float pictureWidth, float pictureHeight, float pictureCentreX, float pictureCentreY,
            float cameraAspect, float fovDegrees, float eyeDistance, float glassDepth, GlassQuaternion turn, GlassVector shift,
            GlassVector scale, float fit, float frameX, float frameY, out double canvasX, out double canvasY)
        {
            FramePoint(frameX, frameY, out float localX, out float localY);
            PlaneScale(glassDepth, out float planeX, out float planeY);
            double x = localX * (double)planeX * fit * scale.X;
            double y = localY * (double)planeY * fit * scale.Y;
            double z = glassDepth * (double)scale.Z;

            double qx = turn.X, qy = turn.Y, qz = turn.Z, qw = turn.W;
            double rx = (1 - 2 * (qy * qy + qz * qz)) * x + 2 * (qx * qy - qw * qz) * y + 2 * (qx * qz + qw * qy) * z;
            double ry = 2 * (qx * qy + qw * qz) * x + (1 - 2 * (qx * qx + qz * qz)) * y + 2 * (qy * qz - qw * qx) * z;
            double rz = 2 * (qx * qz - qw * qy) * x + 2 * (qy * qz + qw * qx) * y + (1 - 2 * (qx * qx + qy * qy)) * z;

            EyeScale(pictureWidth, pictureHeight, cameraAspect, fovDegrees, eyeDistance, glassDepth, out float eyeX, out float eyeY,
                out float eyeZ);
            double toPlane = eyeDistance / ((rz + shift.Z) * eyeZ);
            canvasX = (pictureCentreX + (rx + shift.X) * eyeX) * toPlane;
            canvasY = (pictureCentreY + (ry + shift.Y) * eyeY) * toPlane;
        }

        /// <summary>
        /// The frame px a canvas rectangle shows of the frame at its full size and the helmet's rest pose: no turn, the helmet's
        /// <paramref name="scale"/> and the <paramref name="shift"/> that scale gives at rest. The rectangle is
        /// <paramref name="canvasLeft"/>..<paramref name="canvasRight"/> across and <paramref name="canvasBottom"/>..<paramref name="canvasTop"/>
        /// up, canvas units from the UI camera as <see cref="CanvasPoint"/> takes them; the result is frame x from
        /// <paramref name="left"/> to <paramref name="right"/> and frame y (down) from <paramref name="top"/> to
        /// <paramref name="bottom"/>. Without a turn the composition is linear in frame x and in frame y, so two points on each
        /// axis invert it.
        /// </summary>
        internal static void VisibleSpan(float pictureWidth, float pictureHeight, float pictureCentreX, float pictureCentreY,
            float cameraAspect, float fovDegrees, float eyeDistance, float glassDepth, GlassVector shift, GlassVector scale,
            double canvasLeft, double canvasRight, double canvasBottom, double canvasTop,
            out float left, out float right, out float top, out float bottom)
        {
            var level = new GlassQuaternion(0f, 0f, 0f, 1f);
            const float width = VisorFrameRim.FrameWidth;
            const float height = VisorFrameRim.FrameHeight;
            CanvasPoint(pictureWidth, pictureHeight, pictureCentreX, pictureCentreY, cameraAspect, fovDegrees, eyeDistance, glassDepth,
                level, shift, scale, 1f, 0f, OriginY, out double x0, out _);
            CanvasPoint(pictureWidth, pictureHeight, pictureCentreX, pictureCentreY, cameraAspect, fovDegrees, eyeDistance, glassDepth,
                level, shift, scale, 1f, width, OriginY, out double x1, out _);
            CanvasPoint(pictureWidth, pictureHeight, pictureCentreX, pictureCentreY, cameraAspect, fovDegrees, eyeDistance, glassDepth,
                level, shift, scale, 1f, OriginX, 0f, out _, out double y0);
            CanvasPoint(pictureWidth, pictureHeight, pictureCentreX, pictureCentreY, cameraAspect, fovDegrees, eyeDistance, glassDepth,
                level, shift, scale, 1f, OriginX, height, out _, out double y1);
            left = (float)(width * (canvasLeft - x0) / (x1 - x0));
            right = (float)(width * (canvasRight - x0) / (x1 - x0));
            top = (float)(height * (canvasTop - y0) / (y1 - y0));
            bottom = (float)(height * (canvasBottom - y0) / (y1 - y0));
        }

        // t = 2 tan(fov / 2) for a field of view in degrees.
        private static double Span(float fovDegrees) => 2.0 * Math.Tan(fovDegrees * RadiansPerHalfDegree);
    }
}
