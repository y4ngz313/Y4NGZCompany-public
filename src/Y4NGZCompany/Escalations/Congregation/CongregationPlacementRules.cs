using UnityEngine;

namespace Y4NGZCompany.Escalations.Congregation
{
    internal enum RitualSpotVerdict
    {
        Accepted,
        TooFarFromIdeal,
        TooFarFromSiteHeight
    }

    /// <summary>
    /// Pure acceptance rules for ritual spots (#1702 D2). Only <see cref="Vector3"/> is used so the
    /// headless suite can link this file against a Vector3 stub.
    /// </summary>
    internal static class CongregationPlacementRules
    {
        /// <summary>Metres, 3D distance from the ideal point to the NavMesh-snapped point, inclusive.</summary>
        internal const float MaxSpotOffsetFromIdeal = 1.5f;

        /// <summary>Metres, vertical distance from the snapped point to the site height, inclusive.</summary>
        internal const float MaxSpotHeightFromSite = 1.2f;

        /// <summary>The offset is checked first, then the height.</summary>
        internal static RitualSpotVerdict EvaluateSpot(Vector3 ideal, Vector3 snapped, float siteHeight)
        {
            float dx = snapped.x - ideal.x;
            float dy = snapped.y - ideal.y;
            float dz = snapped.z - ideal.z;
            if (dx * dx + dy * dy + dz * dz > MaxSpotOffsetFromIdeal * MaxSpotOffsetFromIdeal)
                return RitualSpotVerdict.TooFarFromIdeal;

            float heightDelta = snapped.y - siteHeight;
            if (heightDelta < 0f)
                heightDelta = -heightDelta;
            return heightDelta > MaxSpotHeightFromSite
                ? RitualSpotVerdict.TooFarFromSiteHeight
                : RitualSpotVerdict.Accepted;
        }
    }
}
