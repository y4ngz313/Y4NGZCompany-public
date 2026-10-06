using System.Collections.Generic;
using DunGen;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// The dominant floor height of a tile, voted from a grid of downward rays across its
    /// bounds and cached per tile for the life of the dungeon. Floor-supported fixtures derive
    /// their candidate height from this instead of one ray at the bounds centre, and the
    /// validator rejects any support surface that sits above it, which is what keeps the
    /// mainframe off the mansion garage car (y4ngz313/Y4NGZCompany#766). The vote itself is
    /// <see cref="TileFloorPlaneMath"/>; this class only owns the physics and the cache.
    /// </summary>
    internal static class TileFloorPlane
    {
        /// <summary>Rays per axis. 5x5 keeps the per-tile cost near the wall-cast pass.</summary>
        private const int SamplesPerAxis = 5;

        /// <summary>Fraction of each half-extent left unsampled so rays stay off the tile seams.</summary>
        private const float BoundsInsetFraction = 0.12f;

        private const float ProbeRiseMeters = 5f;
        private const float ProbeReachMeters = 12f;

        private static readonly Dictionary<Tile, float> CachedFloorY = new Dictionary<Tile, float>();
        private static readonly HashSet<Tile> CachedMisses = new HashSet<Tile>();
        private static readonly List<float> ScratchHits = new List<float>(SamplesPerAxis * SamplesPerAxis);
        private static Dungeon _cachedDungeon;

        /// <summary>
        /// Resolves the tile's dominant floor height. False when the tile is null, has no
        /// physics under it, or too few rays land for the vote to mean anything; callers then
        /// keep their single-ray answer.
        /// </summary>
        internal static bool TryResolve(Tile tile, out float floorY)
        {
            floorY = 0f;
            if (tile == null)
                return false;

            SyncCacheGeneration(tile);
            if (CachedFloorY.TryGetValue(tile, out floorY))
                return true;
            if (CachedMisses.Contains(tile))
                return false;

            if (!Sample(tile, out floorY))
            {
                CachedMisses.Add(tile);
                return false;
            }

            CachedFloorY[tile] = floorY;
            return true;
        }

        /// <summary>
        /// Height of the tile floor to use for a floor-supported candidate at
        /// <paramref name="point"/>: the voted plane when there is one, otherwise the single
        /// ray the older code used.
        /// </summary>
        internal static Vector3 ResolveFloorPoint(Tile tile, Vector3 point)
        {
            Vector3 single = InteriorAnchorService.ResolveFloorPosition(point);
            if (!TryResolve(tile, out float planeY))
                return single;

            // A ray that landed on a prop reports its lid; the plane says where the floor is.
            // A ray that landed below the plane (a pit, a stair well) is real geometry and stays.
            if (TileFloorPlaneMath.IsAboveFloorPlane(single.y, planeY, TileFloorPlaneMath.AboveFloorToleranceMeters))
                single.y = planeY;
            return single;
        }

        /// <summary>Drops every cached answer. Called when a dungeon is discarded.</summary>
        internal static void Clear()
        {
            CachedFloorY.Clear();
            CachedMisses.Clear();
            _cachedDungeon = null;
        }

        private static void SyncCacheGeneration(Tile tile)
        {
            Dungeon dungeon = tile.Dungeon;
            if (ReferenceEquals(dungeon, _cachedDungeon))
                return;

            CachedFloorY.Clear();
            CachedMisses.Clear();
            _cachedDungeon = dungeon;
        }

        private static bool Sample(Tile tile, out float floorY)
        {
            floorY = 0f;
            StartOfRound start = StartOfRound.Instance;
            if (start == null)
                return false;

            Bounds bounds = tile.Bounds;
            int mask = start.collidersAndRoomMaskAndDefault;
            float insetX = bounds.extents.x * BoundsInsetFraction;
            float insetZ = bounds.extents.z * BoundsInsetFraction;
            float minX = bounds.min.x + insetX;
            float maxX = bounds.max.x - insetX;
            float minZ = bounds.min.z + insetZ;
            float maxZ = bounds.max.z - insetZ;
            float originY = bounds.center.y + ProbeRiseMeters;

            ScratchHits.Clear();
            for (int j = 0; j < SamplesPerAxis; j++)
            {
                float tz = SamplesPerAxis == 1 ? 0.5f : j / (float)(SamplesPerAxis - 1);
                float z = Mathf.Lerp(minZ, maxZ, tz);
                for (int i = 0; i < SamplesPerAxis; i++)
                {
                    float tx = SamplesPerAxis == 1 ? 0.5f : i / (float)(SamplesPerAxis - 1);
                    float x = Mathf.Lerp(minX, maxX, tx);

                    InteriorAnchorService.RecordPhysicsQuery();
                    if (!Physics.Raycast(
                            new Vector3(x, originY, z),
                            Vector3.down,
                            out RaycastHit hit,
                            ProbeReachMeters,
                            mask,
                            QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    ScratchHits.Add(hit.point.y);
                }
            }

            return TileFloorPlaneMath.TryResolveDominantFloorY(
                ScratchHits,
                TileFloorPlaneMath.PlaneToleranceMeters,
                TileFloorPlaneMath.MinimumVotes,
                out floorY);
        }
    }
}
