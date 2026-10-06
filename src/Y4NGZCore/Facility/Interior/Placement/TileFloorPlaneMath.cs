using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Pure arithmetic behind <see cref="TileFloorPlane"/>. A tile's floor height cannot be
    /// read from one downward ray: the ray reports the nearest collider below, and on the mansion
    /// garage that is the car roof, on a storage room a crate lid. The car has no rigidbody, no
    /// grabbable and no interact trigger, so the component-based prop filter also calls it room
    /// structure and the mainframe was planned on top of it (y4ngz313/Y4NGZCompany#766).
    /// A majority vote over floor hits sampled across the tile is immune to any single prop:
    /// the real floor covers most of the tile, so it wins the vote, and everything more than
    /// a tolerance above it is "on something", whatever that something is made of.
    /// </summary>
    internal static class TileFloorPlaneMath
    {
        /// <summary>
        /// Bucket width for the vote and the tolerance band around the winning plane. Matches
        /// <c>TileClearanceGridSettings.FloorPlaneToleranceMeters</c> so the two systems agree
        /// on what "the tile floor" means.
        /// </summary>
        internal const float PlaneToleranceMeters = 0.25f;

        /// <summary>
        /// A support hit this far above the dominant floor plane is standing on a prop. Wider
        /// than the vote bucket so a slightly raised floor slab (a step, a rug mesh, a drain
        /// grate) inside the same room is still floor.
        /// </summary>
        internal const float AboveFloorToleranceMeters = 0.35f;

        /// <summary>
        /// Minimum hits for a vote to mean anything. Below this a tile is mostly void or the
        /// sampler missed, and the caller falls back to its single-ray answer.
        /// </summary>
        internal const int MinimumVotes = 3;

        /// <summary>
        /// Picks the dominant floor height from sampled floor hits. Hits are bucketed by
        /// <paramref name="tolerance"/>; the fullest bucket wins and ties go to the lowest bucket,
        /// because a tie between "floor" and "top of the big thing on the floor" must resolve to
        /// the floor. The returned height is the mean of the hits inside the winning band, so a
        /// floor at -212.34 does not get rounded to a bucket edge.
        /// </summary>
        internal static bool TryResolveDominantFloorY(
            IReadOnlyList<float> hitHeights,
            float tolerance,
            int minimumVotes,
            out float dominantFloorY)
        {
            dominantFloorY = 0f;
            if (hitHeights == null || hitHeights.Count < Math.Max(1, minimumVotes) || tolerance <= 0f)
                return false;

            var votes = new Dictionary<int, int>();
            for (int i = 0; i < hitHeights.Count; i++)
            {
                float y = hitHeights[i];
                if (float.IsNaN(y) || float.IsInfinity(y))
                    continue;

                int bucket = (int)Math.Round(y / tolerance, MidpointRounding.AwayFromZero);
                votes.TryGetValue(bucket, out int count);
                votes[bucket] = count + 1;
            }

            if (votes.Count == 0)
                return false;

            int bestBucket = 0;
            int bestVotes = -1;
            foreach (KeyValuePair<int, int> vote in votes)
            {
                if (vote.Value < bestVotes)
                    continue;
                if (vote.Value == bestVotes && vote.Key >= bestBucket)
                    continue;

                bestVotes = vote.Value;
                bestBucket = vote.Key;
            }

            if (bestVotes < Math.Max(1, minimumVotes))
                return false;

            float bucketCenter = bestBucket * tolerance;
            double sum = 0d;
            int members = 0;
            for (int i = 0; i < hitHeights.Count; i++)
            {
                float y = hitHeights[i];
                if (float.IsNaN(y) || float.IsInfinity(y))
                    continue;
                if (Math.Abs(y - bucketCenter) > tolerance)
                    continue;

                sum += y;
                members++;
            }

            dominantFloorY = members > 0 ? (float)(sum / members) : bucketCenter;
            return true;
        }

        /// <summary>
        /// True when a support hit sits on something above the tile floor rather than on the
        /// floor itself. Hits below the plane (a sunken pit, a stairwell) are not "on a prop"
        /// and are left to the existing edge and gap checks.
        /// </summary>
        internal static bool IsAboveFloorPlane(float hitY, float dominantFloorY, float tolerance)
        {
            return hitY - dominantFloorY > tolerance;
        }
    }
}
