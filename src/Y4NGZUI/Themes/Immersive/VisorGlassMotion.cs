using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The helmet's motion for the Immersive frame, from world poses taken into the camera space of the camera pose they
    /// were read with, on Unity's types only (the glass math itself is <see cref="VisorGlassPoseModel"/>).
    /// </summary>
    internal static class VisorGlassMotion
    {
        /// <summary>
        /// The helmet's motion from rest in the space of the camera at <paramref name="cameraPosition"/> and
        /// <paramref name="cameraRotation"/>, which must be the camera pose the rest and live poses were read with, so poses
        /// read a frame earlier keep their place whatever the camera has done since:
        /// <paramref name="turn"/> and <paramref name="shift"/> (<see cref="VisorGlassPoseModel.Motion"/>) from the rest and
        /// live poses and the helmet's size against vanilla's (<paramref name="scale"/>), <paramref name="restShift"/> the
        /// shift at the rest pose against the authored rest place (<see cref="VisorGlassPoseModel.RestShift"/>) and
        /// <paramref name="restInCamera"/> the rest position in the camera's space. Returns whether the rest sat at vanilla's
        /// place or at that place scaled.
        /// </summary>
        internal static bool Compute(Vector3 cameraPosition, Quaternion cameraRotation, Vector3 restPosition, Quaternion restRotation,
            Vector3 livePosition, Quaternion liveRotation, Vector3 scale, out Quaternion turn, out Vector3 shift, out Vector3 restShift,
            out Vector3 restInCamera)
        {
            Quaternion toCamera = Quaternion.Inverse(cameraRotation);
            restInCamera = toCamera * (restPosition - cameraPosition);
            GlassVector glassRest = Glass(restInCamera);
            GlassVector glassRestShift = VisorGlassPoseModel.RestShift(glassRest, Glass(scale), out bool atPlace);
            restShift = new Vector3(glassRestShift.X, glassRestShift.Y, glassRestShift.Z);
            VisorGlassPoseModel.Motion(
                glassRest, Glass(toCamera * restRotation),
                Glass(toCamera * (livePosition - cameraPosition)), Glass(toCamera * liveRotation), Glass(scale),
                out GlassQuaternion glassTurn, out GlassVector glassShift);
            turn = new Quaternion(glassTurn.X, glassTurn.Y, glassTurn.Z, glassTurn.W);
            shift = new Vector3(glassShift.X, glassShift.Y, glassShift.Z);
            return atPlace;
        }

        internal static GlassVector Glass(Vector3 value) => new GlassVector(value.x, value.y, value.z);

        internal static GlassQuaternion Glass(Quaternion value) => new GlassQuaternion(value.x, value.y, value.z, value.w);
    }
}
