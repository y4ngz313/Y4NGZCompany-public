using System.Collections;
using System.Collections.Generic;
using DunGen;
using UnityEngine;
using UnityEngine.AI;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Why a single clearance cell was not usable. Ordered cheapest-test-first so a
    /// consumer's tally reads as "where the grid died".
    /// </summary>
    internal enum TileClearanceCellState : byte
    {
        Clear = 0,
        OutsideTile,
        NoFloor,
        FloorPlane,
        Ceiling,
        Clutter,
        NavMesh
    }

    /// <summary>Per-consumer knobs for the clearance sampling. Defaults mirror the Pest Control probe.</summary>
    internal sealed class TileClearanceGridSettings
    {
        /// <summary>Cells whose measured floor-to-ceiling height falls below this are rejected.</summary>
        internal float MinCeilingMeters = 3.5f;

        /// <summary>How far up the ceiling ray reaches. Anything beyond is treated as this height.</summary>
        internal float CeilingProbeMeters = 9.0f;

        /// <summary>Clutter box reaches from the floor to roughly this height — anything in there blocks the cell.</summary>
        internal float ClutterProbeHeightMeters = 2.0f;

        /// <summary>A cell whose floor sits further than this from the tile's dominant floor plane is not the same surface.</summary>
        internal float FloorPlaneToleranceMeters = 0.25f;

        internal float NavSampleRadiusMeters = 0.5f;

        /// <summary>Per-frame physics budget when the build runs as a budgeted coroutine.</summary>
        internal double FrameBudgetMilliseconds = 3.0;
    }

    /// <summary>
    /// Cell-grid open-area sampling over one DunGen tile, extracted from the Pest Control
    /// trap probe so any interior fixture can ask "which half-metre cells of this tile are
    /// genuinely open floor". The grid is laid in the tile's own local axes (so consumers'
    /// final yaws sit square to the room) and every cell is classified with the cheapest
    /// test first: inside the tile bounds, floor present and on the tile's dominant floor
    /// plane, measured ceiling clearance, clutter overlap, and NavMesh reachability.
    ///
    /// It is allocation-conscious (flat arrays sized once per tile, one shared overlap
    /// buffer) and physics-budget-friendly: when <c>budgeted</c> the build yields whenever
    /// the caller's stopwatch crosses the frame budget, exactly like the original probe.
    /// </summary>
    internal sealed class TileClearanceGrid
    {
        internal const float CellSizeMeters = 0.5f;

        /// <summary>Caps a single tile's grid so a pathological interior cannot fire 10k raycasts.</summary>
        internal const int MaxCellsPerAxis = 64;

        private static readonly Collider[] OverlapBuffer = new Collider[16];

        internal Tile Tile;
        internal int CellsX;
        internal int CellsZ;

        /// <summary>World-space corner of cell (0,0); cells advance along <see cref="Right"/> and <see cref="Forward"/>.</summary>
        internal Vector3 Pivot;

        internal Vector3 Right;
        internal Vector3 Forward;
        internal Quaternion TileRotation;

        /// <summary>Tile yaw in degrees; consumers align their footprints to it.</summary>
        internal float Yaw;

        /// <summary>Y of the tile's dominant floor plane (majority vote over sampled cells).</summary>
        internal float DominantFloorY;

        /// <summary>False when no cell produced a floor hit; the grid is unusable then.</summary>
        internal bool HasFloorPlane;

        internal TileClearanceCellState[] States;

        /// <summary>Per-cell floor point (NavMesh-snapped Y for clear cells); probe position for cells with no floor.</summary>
        internal Vector3[] FloorPoints;

        /// <summary>Measured floor-to-ceiling height per cell; only meaningful on cells that passed the ceiling gate.</summary>
        internal float[] Ceilings;

        internal int CellCount => CellsX * CellsZ;

        /// <summary>World point at fractional grid coordinates (cell units; whole numbers are cell corners).</summary>
        internal Vector3 GridPoint(float i, float j)
        {
            return Pivot + Right * (i * CellSizeMeters) + Forward * (j * CellSizeMeters);
        }

        internal Vector3 CellCenter(int i, int j)
        {
            return GridPoint(i + 0.5f, j + 0.5f);
        }

        internal bool IsClear(int i, int j)
        {
            if (i < 0 || j < 0 || i >= CellsX || j >= CellsZ)
                return false;
            return States[j * CellsX + i] == TileClearanceCellState.Clear;
        }

        /// <summary>
        /// Yaw-only basis for a tile whose transform may carry pitch or roll. The returned
        /// rotation, <paramref name="right"/> and <paramref name="forward"/> are always horizontal,
        /// so every consumer that aligns a footprint to the grid inherits an upright fixture.
        /// </summary>
        internal static Quaternion ResolveHorizontalBasis(Quaternion tileRotation, out Vector3 right, out Vector3 forward, out float yaw)
        {
            Vector3 tileForward = tileRotation * Vector3.forward;
            Vector3 tileUp = tileRotation * Vector3.up;
            Vector3 tileRight = tileRotation * Vector3.right;
            TileHorizontalBasisMath.TryResolveHorizontalForward(
                tileForward.x, tileForward.y, tileForward.z,
                tileUp.x, tileUp.y, tileUp.z,
                tileRight.x, tileRight.y, tileRight.z,
                out float forwardX,
                out float forwardZ);

            forward = new Vector3(forwardX, 0f, forwardZ);
            right = Vector3.Cross(Vector3.up, forward);
            yaw = TileHorizontalBasisMath.YawDegrees(forwardX, forwardZ);
            return Quaternion.LookRotation(forward, Vector3.up);
        }

        /// <summary>
        /// Samples <paramref name="tile"/> into <paramref name="result"/>. Runs as an enumerator so a
        /// budgeted caller can time-slice the physics; an immediate caller simply drains it. When the
        /// tile produces no cells or no floor plane the grid is left with <see cref="CellCount"/> zero
        /// or <see cref="HasFloorPlane"/> false respectively.
        /// </summary>
        internal static IEnumerator Build(
            Tile tile,
            TileClearanceGridSettings settings,
            bool budgeted,
            Stopwatch frame,
            TileClearanceGrid result)
        {
            Bounds bounds = tile.Bounds;
            // Tile transforms are not guaranteed yaw-only (mineshaft cave tiles carry pitch or
            // roll, #750), and a grid axis pointing up would lay the cells along a vertical line
            // and hand consumers a placement rotation that pitches their fixture onto its face.
            // The grid therefore always works in a yaw-only basis derived from the tile.
            Quaternion tileRotation = ResolveHorizontalBasis(tile.transform.rotation, out Vector3 right, out Vector3 forward, out float yaw);

            result.Tile = tile;
            result.TileRotation = tileRotation;
            result.Right = right;
            result.Forward = forward;
            result.Yaw = yaw;

            // The DunGen tile bounds are a world AABB. Projecting that AABB back onto the
            // horizontal tile axes is exact for the 90-degree-multiple yaws DunGen actually
            // produces and merely conservative (slightly oversized) otherwise; oversized
            // cells simply fail the floor probe.
            Vector3 size = bounds.size;
            float halfLocalX = 0.5f * (Mathf.Abs(right.x) * size.x + Mathf.Abs(right.y) * size.y + Mathf.Abs(right.z) * size.z);
            float halfLocalZ = 0.5f * (Mathf.Abs(forward.x) * size.x + Mathf.Abs(forward.y) * size.y + Mathf.Abs(forward.z) * size.z);

            int cellsX = Mathf.Clamp(Mathf.FloorToInt(halfLocalX * 2f / CellSizeMeters), 0, MaxCellsPerAxis);
            int cellsZ = Mathf.Clamp(Mathf.FloorToInt(halfLocalZ * 2f / CellSizeMeters), 0, MaxCellsPerAxis);
            result.CellsX = cellsX;
            result.CellsZ = cellsZ;
            if (cellsX <= 0 || cellsZ <= 0)
                yield break;

            Vector3 seedFloor = InteriorAnchorService.ResolveFloorPosition(bounds.center);
            Vector3 pivot = new Vector3(bounds.center.x, seedFloor.y, bounds.center.z)
                            - right * (cellsX * CellSizeMeters * 0.5f)
                            - forward * (cellsZ * CellSizeMeters * 0.5f);
            result.Pivot = pivot;

            int cellCount = cellsX * cellsZ;
            var states = new TileClearanceCellState[cellCount];
            var floorPoints = new Vector3[cellCount];
            var floorColliders = new Collider[cellCount];
            var ceilings = new float[cellCount];
            result.States = states;
            result.FloorPoints = floorPoints;
            result.Ceilings = ceilings;

            StartOfRound start = StartOfRound.Instance;
            int mask = start != null ? start.collidersAndRoomMaskAndDefault : ~0;

            // Pass A — floor discovery. Also feeds the dominant-floor-plane vote, so the
            // plane test in pass B costs no extra physics.
            var planeVotes = new Dictionary<int, int>();
            for (int j = 0; j < cellsZ; j++)
            {
                for (int i = 0; i < cellsX; i++)
                {
                    int index = j * cellsX + i;
                    Vector3 probe = pivot
                                    + right * ((i + 0.5f) * CellSizeMeters)
                                    + forward * ((j + 0.5f) * CellSizeMeters);
                    floorPoints[index] = probe;

                    if (probe.x < bounds.min.x || probe.x > bounds.max.x || probe.z < bounds.min.z || probe.z > bounds.max.z)
                    {
                        states[index] = TileClearanceCellState.OutsideTile;
                        continue;
                    }

                    InteriorAnchorService.RecordPhysicsQuery();
                    if (!Physics.Raycast(probe + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 12f, mask, QueryTriggerInteraction.Ignore))
                    {
                        states[index] = TileClearanceCellState.NoFloor;
                        continue;
                    }

                    floorPoints[index] = hit.point;
                    floorColliders[index] = hit.collider;

                    int bucket = Mathf.RoundToInt(hit.point.y / settings.FloorPlaneToleranceMeters);
                    planeVotes.TryGetValue(bucket, out int votes);
                    planeVotes[bucket] = votes + 1;
                }

                if (budgeted && frame.Elapsed.TotalMilliseconds >= settings.FrameBudgetMilliseconds)
                {
                    frame.Restart();
                    yield return null;
                }
            }

            if (planeVotes.Count == 0)
                yield break;

            int bestBucket = 0;
            int bestVotes = -1;
            foreach (KeyValuePair<int, int> vote in planeVotes)
            {
                if (vote.Value <= bestVotes)
                    continue;

                bestVotes = vote.Value;
                bestBucket = vote.Key;
            }

            float dominantFloorY = bestBucket * settings.FloorPlaneToleranceMeters;
            result.DominantFloorY = dominantFloorY;
            result.HasFloorPlane = true;

            // Pass B — clearance, cheapest test first.
            for (int j = 0; j < cellsZ; j++)
            {
                for (int i = 0; i < cellsX; i++)
                {
                    int index = j * cellsX + i;
                    if (states[index] != TileClearanceCellState.Clear)
                        continue;

                    Vector3 floor = floorPoints[index];
                    if (Mathf.Abs(floor.y - dominantFloorY) > settings.FloorPlaneToleranceMeters)
                    {
                        states[index] = TileClearanceCellState.FloorPlane;
                        continue;
                    }

                    // Measure rather than merely gate: consumers adapt to the room height, so the
                    // ray reaches past the minimum and the distance is kept.
                    InteriorAnchorService.RecordPhysicsQuery();
                    float clearance = settings.CeilingProbeMeters;
                    if (Physics.Raycast(floor + Vector3.up * 0.1f, Vector3.up, out RaycastHit ceilingHit, settings.CeilingProbeMeters, mask, QueryTriggerInteraction.Ignore))
                        clearance = ceilingHit.distance + 0.1f;

                    if (clearance < settings.MinCeilingMeters)
                    {
                        states[index] = TileClearanceCellState.Ceiling;
                        continue;
                    }

                    ceilings[index] = clearance;

                    if (HasClutter(floor, tileRotation, floorColliders[index], mask, settings.ClutterProbeHeightMeters))
                    {
                        states[index] = TileClearanceCellState.Clutter;
                        continue;
                    }

                    // A creature or player that cannot path onto the cell cannot use it.
                    if (!NavMesh.SamplePosition(floor + Vector3.up * 0.1f, out NavMeshHit navHit, settings.NavSampleRadiusMeters, NavMesh.AllAreas))
                    {
                        states[index] = TileClearanceCellState.NavMesh;
                        continue;
                    }

                    floorPoints[index] = new Vector3(floor.x, navHit.position.y, floor.z);
                }

                if (budgeted && frame.Elapsed.TotalMilliseconds >= settings.FrameBudgetMilliseconds)
                {
                    frame.Restart();
                    yield return null;
                }
            }
        }

        private static bool HasClutter(Vector3 floor, Quaternion tileRotation, Collider floorCollider, int mask, float probeHeightMeters)
        {
            Vector3 center = floor + Vector3.up * (probeHeightMeters * 0.5f + 0.05f);
            var halfExtents = new Vector3(CellSizeMeters * 0.45f, probeHeightMeters * 0.5f, CellSizeMeters * 0.45f);
            InteriorAnchorService.RecordPhysicsQuery();
            int hits = Physics.OverlapBoxNonAlloc(center, halfExtents, OverlapBuffer, tileRotation, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider hit = OverlapBuffer[i];
                if (hit == null || ReferenceEquals(hit, floorCollider))
                    continue;

                return true;
            }

            return false;
        }
    }
}
