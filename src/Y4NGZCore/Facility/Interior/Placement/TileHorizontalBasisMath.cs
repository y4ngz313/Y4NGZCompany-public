using System;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Pure arithmetic behind <see cref="TileClearanceGrid"/>'s horizontal basis. A tile's
    /// transform is not guaranteed to be yaw-only: mineshaft cave tiles carry pitch or roll, so
    /// one of the tile's local X/Z axes can point straight up. A clearance grid laid along a
    /// vertical axis is meaningless, and a placement rotation built from it
    /// (<c>Quaternion.LookRotation(axis, up)</c>) pitches the fixture onto its face
    /// (y4ngz313/Y4NGZCompany#750). This class projects the tile axes onto the floor plane and
    /// picks a stable horizontal forward, with no engine dependency so it can be checked headlessly.
    /// </summary>
    internal static class TileHorizontalBasisMath
    {
        /// <summary>
        /// Below this horizontal magnitude an axis is treated as vertical and the next candidate
        /// is used. Tile pitch would have to exceed ~75 degrees before forward is abandoned.
        /// </summary>
        internal const float MinimumHorizontalMagnitude = 0.25f;

        /// <summary>
        /// Chooses the horizontal forward direction for a tile from its rotated local axes. The
        /// tile's forward is used whenever it has a usable horizontal component; a pitched tile
        /// falls back to its up axis (which, for a pure pitch, projects onto the same floor line
        /// forward did), and a rolled tile whose forward and up are both vertical is impossible,
        /// but the right axis closes the set regardless.
        /// </summary>
        /// <returns>False only when every axis is vertical, which no rotation can produce.</returns>
        internal static bool TryResolveHorizontalForward(
            float forwardX, float forwardY, float forwardZ,
            float upX, float upY, float upZ,
            float rightX, float rightY, float rightZ,
            out float horizontalForwardX,
            out float horizontalForwardZ)
        {
            if (TryNormalizeHorizontal(forwardX, forwardZ, out horizontalForwardX, out horizontalForwardZ))
                return true;

            if (TryNormalizeHorizontal(upX, upZ, out horizontalForwardX, out horizontalForwardZ))
                return true;

            // Forward = Cross(right, worldUp) in Unity's left-handed convention:
            // (rx, 0, rz) x (0, 1, 0) = (-rz, 0, rx).
            if (TryNormalizeHorizontal(-rightZ, rightX, out horizontalForwardX, out horizontalForwardZ))
                return true;

            horizontalForwardX = 0f;
            horizontalForwardZ = 1f;
            return false;
        }

        /// <summary>Yaw in degrees, [0, 360), of a horizontal forward direction (Unity convention: +Z is 0, +X is 90).</summary>
        internal static float YawDegrees(float horizontalForwardX, float horizontalForwardZ)
        {
            float yaw = (float)(Math.Atan2(horizontalForwardX, horizontalForwardZ) * (180.0 / Math.PI));
            if (yaw < 0f)
                yaw += 360f;
            if (yaw >= 360f)
                yaw -= 360f;
            return yaw;
        }

        private static bool TryNormalizeHorizontal(float x, float z, out float outX, out float outZ)
        {
            float magnitude = (float)Math.Sqrt(x * x + z * z);
            if (magnitude < MinimumHorizontalMagnitude)
            {
                outX = 0f;
                outZ = 0f;
                return false;
            }

            outX = x / magnitude;
            outZ = z / magnitude;
            return true;
        }
    }
}
