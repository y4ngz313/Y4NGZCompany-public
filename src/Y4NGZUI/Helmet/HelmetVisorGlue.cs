using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// Where vanilla left the visor after the local player's <c>LateUpdate</c> of frame <see cref="Frame"/>, and whether
    /// that was on its target point. <c>default</c> matches no frame.
    /// </summary>
    internal struct VisorSnap
    {
        internal int Frame;
        internal bool Placed; // the visor sat on its target point
        internal Vector3 At; // where it sat
    }

    /// <summary>
    /// When the helmet rig may write the visor, and the pose it writes, as plain maths on Unity's value types. Vanilla
    /// snaps the visor onto its target point (a child of the gameplay camera) in <c>LateUpdate</c>; a camera mod that turns
    /// the camera after that moves the point and not the visor. The rig writes when the visor is on its point now (within
    /// 1 mm) or is exactly where vanilla put it on its point this frame, and leaves the visor anywhere else alone.
    /// </summary>
    internal static class HelmetVisorGlue
    {
        internal const float GluedSqrMeters = 1e-6f; // two points are the same place within 1 mm

        /// <summary>Whether two world positions are the same place.</summary>
        internal static bool Glued(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= GluedSqrMeters;

        /// <summary>Notes where vanilla left the visor in <paramref name="frame"/>, against its target point.</summary>
        internal static void Note(ref VisorSnap snap, int frame, Vector3 visor, Vector3 point)
        {
            snap.Frame = frame;
            snap.Placed = Glued(visor, point);
            snap.At = visor;
        }

        /// <summary>
        /// Whether the rig writes the visor in <paramref name="frame"/>: it is on its target point now (within 1 mm), or
        /// exactly where vanilla put it on its point this frame (a camera turned after vanilla's snap moves only the
        /// point). A transform nobody wrote reads back the same position bit for bit, so the second arm compares exactly.
        /// Anywhere else (more than 1 mm off its point and not exactly where vanilla put it) stands the rig down.
        /// </summary>
        internal static bool Writes(in VisorSnap snap, int frame, Vector3 visor, Vector3 point) =>
            Glued(visor, point) || (snap.Frame == frame && snap.Placed && visor.Equals(snap.At));

        /// <summary>
        /// The visor's pose: exactly the target pose with no turn, else the target pose turned about <paramref name="eye"/>
        /// by the offsets (degrees: yaw right, pitch up, roll counter-clockwise) in the space of <paramref name="look"/>,
        /// the camera's rotation.
        /// </summary>
        internal static void Place(Vector3 eye, Quaternion look, float yawDegrees, float pitchDegrees, float rollDegrees,
            Vector3 point, Quaternion pointRotation, out Vector3 position, out Quaternion rotation)
        {
            if (yawDegrees == 0f && pitchDegrees == 0f && rollDegrees == 0f)
            {
                position = point;
                rotation = pointRotation;
                return;
            }

            Quaternion turn = look * Quaternion.Euler(-pitchDegrees, yawDegrees, rollDegrees) * Quaternion.Inverse(look);
            position = eye + turn * (point - eye);
            rotation = turn * pointRotation;
        }
    }
}
