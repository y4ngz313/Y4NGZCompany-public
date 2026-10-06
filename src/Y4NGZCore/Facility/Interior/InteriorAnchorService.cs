using System;
using System.Collections.Generic;
using System.Linq;
using DunGen;
using DunGen.Graph;
// #612 task 1.4 item (b): this is NOT a Core -> Company dependency, despite how it reads.
// Y4NGZCompany.* is a namespace, not an assembly. Y4NGZCore.csproj sets AssemblyName/RootNamespace
// to Y4NGZCore (lines 5-6) but its sources declare Y4NGZCompany.* namespaces anyway — this very
// file does it, declaring `namespace Y4NGZCompany.Facility.Interior` below while living in Core.
// Every symbol this using resolves (AuthoredInteriorPlacementRecord/Pose/Store/Kinds) is compiled
// into Y4NGZCore from src/Y4NGZCore/Facility/Interior/Placement/Authored/, and Y4NGZCore.csproj has
// no ProjectReference at all — the dependency runs Company -> Core only
// (Y4NGZCompany.csproj:129). The two Company-side files in that same namespace
// (AuthoredInteriorPlacementDebugApi, AuthoredPlacementReadinessPolicy) are not referenced here and,
// being internal to Y4NGZCompany, are not even visible from this assembly.
//
// Nothing to fix, so nothing was changed. If an architecture check flagged this, the check is
// matching on namespace text where it must match on assembly identity — namespace prefix is
// precisely the signal that misleads in this repository.
using Y4NGZCompany.Facility.Interior.Placement;
using Y4NGZCompany.Facility.Interior.Placement.Authored;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior
{
    internal readonly struct InteriorTileSelection
    {
        internal readonly Tile Tile;
        internal readonly Vector3 FloorPosition;
        internal readonly Quaternion Rotation;
        internal readonly float Score;
        internal readonly float PathDistance;
        internal readonly float HorizontalDistance;
        internal readonly float NormalizedDepth;
        internal readonly float NormalizedBranchDepth;
        internal readonly float Area;
        internal readonly int DoorwayCount;
        internal readonly bool IsOnMainPath;

        internal InteriorTileSelection(
            Tile tile,
            Vector3 floorPosition,
            Quaternion rotation,
            float score,
            float pathDistance,
            float horizontalDistance,
            float normalizedDepth,
            float normalizedBranchDepth,
            float area,
            int doorwayCount,
            bool isOnMainPath)
        {
            Tile = tile;
            FloorPosition = floorPosition;
            Rotation = rotation;
            Score = score;
            PathDistance = pathDistance;
            HorizontalDistance = horizontalDistance;
            NormalizedDepth = normalizedDepth;
            NormalizedBranchDepth = normalizedBranchDepth;
            Area = area;
            DoorwayCount = doorwayCount;
            IsOnMainPath = isOnMainPath;
        }

        internal string TileName => Tile != null ? Tile.name : "<null>";
        internal Bounds Bounds => Tile != null ? Tile.Bounds : default;
    }

    internal static class InteriorAnchorService
    {
        private static readonly Dictionary<InteriorSelectionProfile, CachedSelection> CachedSelections =
            new Dictionary<InteriorSelectionProfile, CachedSelection>();
        private static readonly Dictionary<Tile, float> CachedTileEntrancePathDistances = new Dictionary<Tile, float>();

        /// <summary>
        /// Per-tile verdict on whether a complete NavMesh path exists from any facility entrance
        /// to the tile centre. A sealed DunGen tile carries its own NavMesh island, so every
        /// SamplePosition probe inside it succeeds and the euclidean path fallback reports a
        /// large, legitimate-looking distance — the only thing that separates it from a real
        /// room is path completeness. Populated alongside
        /// <see cref="CachedTileEntrancePathDistances"/> from the same CalculatePath calls, except
        /// for the tiles in <see cref="CachedEntranceAnchorTiles"/>, which are true by definition.
        /// </summary>
        private static readonly Dictionary<Tile, bool> CachedTileEntranceReachable = new Dictionary<Tile, bool>();

        /// <summary>
        /// Tiles an entrance anchor stands in (<see cref="InteriorEntranceAnchorPolicy.HoldsEntranceAnchor"/>).
        /// Their verdict is recorded in the caches above without a probe, and
        /// <see cref="GetEntranceReachabilityTally"/> leaves them out: a definition is not
        /// evidence about the gate.
        /// </summary>
        private static readonly HashSet<Tile> CachedEntranceAnchorTiles = new HashSet<Tile>();

        /// <summary>Per-tile <see cref="InteriorTileExclusionPolicy"/> verdict for the current dungeon.</summary>
        private static readonly Dictionary<Tile, bool> CachedTileExcluded = new Dictionary<Tile, bool>();
        private static List<Vector3> CachedEntrancePositions;
        private static int CachedDungeonHash;

        /// <summary>
        /// True while the last entrance resolution had to fall back to points it could not
        /// validate. Such a set is never cached, so the next query re-resolves — a custom moon
        /// can position its interior-side entrance teleports after the first placement pass
        /// asks for them, and caching the pre-positioned surface-level points would pin every
        /// reachability verdict of the round to anchors hundreds of metres above the dungeon.
        /// </summary>
        private static bool LastEntranceResolutionWasProvisional;

        /// <summary>
        /// Set for the rest of the round once the reachability gate has been judged broken for
        /// this dungeon (see <see cref="InteriorEntranceAnchorPolicy.ShouldFailOpen"/>). While
        /// set, <see cref="IsTileReachableFromEntrance"/> answers true for every tile so the
        /// placement scans run unvetoed rather than losing every candidate for the round.
        /// </summary>
        private static bool ReachabilityVetoSuppressed;

        /// <summary>
        /// True once the recovery path has spent its one forced anchor re-resolution for this
        /// dungeon. Refreshing precedes suppressing, and this is what stops the pair from
        /// alternating forever across the round's many placement scans. Cleared whenever a
        /// validated set arrives, because that is a genuinely new state to recover from.
        /// </summary>
        private static bool AnchorRefreshAttempted;

        /// <summary>Rate limiter for the anchor-rejection warning; one report per dungeon.</summary>
        private static bool AnchorRejectionWarningLogged;

        /// <summary>
        /// Last unvalidated anchor set and the frame it was derived on. Held only for
        /// <see cref="ProvisionalEntranceReresolveFrames"/> so the retry stays a retry rather
        /// than a per-query full re-derivation.
        /// </summary>
        private static List<Vector3> ProvisionalEntrancePositions;
        private static int ProvisionalEntranceFrame;
        private const int ProvisionalEntranceReresolveFrames = 30;

        /// <summary>Squared tolerance two anchor points are treated as the same point within
        /// (1 cm), absorbing the float noise of re-deriving a position rather than any real
        /// movement.</summary>
        private const float PointSetMatchSqrEpsilon = 0.0001f;

        internal static int NavMeshPathCalculationCount { get; private set; }
        internal static int PhysicsQueryCount { get; private set; }

        internal static void ResetRunState()
        {
            CachedSelections.Clear();
            TileRoomClassifierRuntime.ResetRunState();
            CachedTileEntrancePathDistances.Clear();
            CachedTileEntranceReachable.Clear();
            CachedEntranceAnchorTiles.Clear();
            CachedTileExcluded.Clear();
            CachedEntrancePositions = null;
            CachedDungeonHash = 0;
            LastEntranceResolutionWasProvisional = false;
            ReachabilityVetoSuppressed = false;
            AnchorRefreshAttempted = false;
            AnchorRejectionWarningLogged = false;
            ProvisionalEntrancePositions = null;
            ProvisionalEntranceFrame = 0;
            NavMeshPathCalculationCount = 0;
            PhysicsQueryCount = 0;
        }

        internal static void RecordNavMeshPathCalculation()
        {
            NavMeshPathCalculationCount++;
        }

        internal static void RecordPhysicsQuery(int count = 1)
        {
            if (count > 0)
                PhysicsQueryCount += count;
        }

        internal static bool TryGetPrimaryInteriorTile(out InteriorTileSelection selection)
        {
            return TryGetInteriorTile(InteriorSelectionProfile.Generic, out selection);
        }

        internal static bool TryGetInteriorTile(InteriorSelectionProfile profile, out InteriorTileSelection selection)
        {
            EnsureDungeonCacheFresh();
            if (CachedSelections.TryGetValue(profile, out CachedSelection cached) && cached.HasSelection)
            {
                selection = cached.Selection;
                return true;
            }

            bool hasSelection = TrySelectInteriorTile(profile, out selection);
            if (hasSelection)
                CachedSelections[profile] = new CachedSelection(selection, true);
            return hasSelection;
        }

        /// <summary>
        /// Interior-side facility entrance points, validated before they are trusted for a whole
        /// round. Every reachability verdict in the placement layer is pathed from this set, so a
        /// set that is not actually inside the dungeon turns the gate into a blanket veto rather
        /// than a filter. Only a validated set is cached; an unvalidated one is returned for this
        /// query alone and re-resolved on the next.
        /// </summary>
        internal static List<Vector3> GetInteriorEntrancePositions()
        {
            EnsureDungeonCacheFresh();
            if (CachedEntrancePositions != null)
                return new List<Vector3>(CachedEntrancePositions);

            // A provisional set is held for a short window instead of being re-derived on every
            // query. Roughly fifteen call sites ask for entrances, some three times per
            // invocation, and each miss costs a FindObjectsOfType, a raycast per teleport, an
            // AllTiles walk and a NavMesh sample per point. The window keeps the retry — the
            // anchors are still re-resolved, just not tens of times inside one frame.
            if (ProvisionalEntrancePositions != null
                && Time.frameCount - ProvisionalEntranceFrame < ProvisionalEntranceReresolveFrames)
            {
                return new List<Vector3>(ProvisionalEntrancePositions);
            }

            var points = new List<Vector3>();
            foreach (EntranceTeleport entrance in UnityEngine.Object.FindObjectsOfType<EntranceTeleport>())
            {
                if (entrance == null || entrance.isEntranceToBuilding)
                    continue;

                Transform point = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
                points.Add(ResolveFloorPosition(point.position));
            }

            if (points.Count == 0)
                points.Add(RoundManager.FindMainEntrancePosition());

            List<Vector3> validated = FilterValidEntrancePositions(points);
            if (validated.Count == 0)
            {
                // Not promoted to the round cache: the points may simply not have been positioned
                // yet. Returning them anyway keeps the distance sort keys populated.
                LastEntranceResolutionWasProvisional = true;
                ProvisionalEntrancePositions = points;
                ProvisionalEntranceFrame = Time.frameCount;
                return new List<Vector3>(points);
            }

            // A provisional set already seeded per-tile verdicts pathed from anchors we have now
            // rejected. Those verdicts are cached for the round, so they have to go with them —
            // and so does any fail-open latched on the strength of them, or the round would keep
            // running unvetoed on anchors that have since been proven good.
            if (LastEntranceResolutionWasProvisional)
            {
                CachedTileEntrancePathDistances.Clear();
                CachedTileEntranceReachable.Clear();
                CachedEntranceAnchorTiles.Clear();
                LastEntranceResolutionWasProvisional = false;
                if (ReachabilityVetoSuppressed)
                {
                    ReachabilityVetoSuppressed = false;
                    AnchorRefreshAttempted = false;
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZ.InteriorAnchor] REACHABILITY_FAIL_OPEN_END reason=validated-anchors-resolved anchors={validated.Count}. Restoring the entrance-reachability veto and recomputing every tile verdict from the validated anchors.");
                }
            }

            ProvisionalEntrancePositions = null;
            ProvisionalEntranceFrame = 0;
            AnchorRejectionWarningLogged = false;
            CachedEntrancePositions = validated;
            return new List<Vector3>(CachedEntrancePositions);
        }

        /// <summary>
        /// True when the anchor set the round is currently pathing from passed validation.
        /// Entrance-distance and entrance-room rules are only meaningful against a validated
        /// set: an unvalidated one produces euclidean fallback distances large enough that every
        /// minimum-distance rule passes and no tile looks like the entrance room.
        /// </summary>
        internal static bool AreEntranceAnchorsValidated => CachedEntrancePositions != null;

        /// <summary>
        /// Drops the cached anchor set so the next query re-enumerates the entrance teleports,
        /// bypassing the provisional re-resolve window. Only the recovery path should need this;
        /// ordinary callers must not force a re-derivation per query.
        /// </summary>
        private static void InvalidateEntranceCache()
        {
            CachedEntrancePositions = null;
            ProvisionalEntrancePositions = null;
            ProvisionalEntranceFrame = 0;
        }

        /// <summary>
        /// Keeps only the anchors that sit inside the dungeon's own tile elevation band and snap
        /// onto the NavMesh. Both misses describe the same failure from opposite sides: a point
        /// that pathing cannot start from, which every caller would otherwise read as "nothing
        /// is reachable".
        /// </summary>
        private static List<Vector3> FilterValidEntrancePositions(List<Vector3> points)
        {
            var accepted = new List<Vector3>(points.Count);
            bool hasBand = TryGetDungeonElevationBand(out float bandMinY, out float bandMaxY);
            if (!hasBand)
            {
                bandMinY = 1f;
                bandMaxY = 0f;
            }

            int offBand = 0;
            int offNavMesh = 0;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 candidate = points[i];
                bool hasNavMesh = NavMesh.SamplePosition(
                    candidate,
                    out NavMeshHit hit,
                    InteriorEntranceAnchorPolicy.NavMeshSampleRadiusMeters,
                    NavMesh.AllAreas);
                EntranceAnchorVerdict verdict = InteriorEntranceAnchorPolicy.Evaluate(
                    candidate.y,
                    hasNavMesh,
                    bandMinY,
                    bandMaxY,
                    InteriorEntranceAnchorPolicy.ElevationBandToleranceMeters);
                if (verdict.Accepted)
                {
                    // The sample is a yes/no probe. Adopting its hit wholesale would move an
                    // anchor by up to the sample radius, and entrance-room attribution
                    // discriminates far below that, so only a trivial correction is taken.
                    float snapDistance = Vector3.Distance(candidate, hit.position);
                    accepted.Add(
                        InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(snapDistance)
                            ? hit.position
                            : candidate);
                    continue;
                }

                if (verdict.OffElevationBand)
                    offBand++;
                if (verdict.OffNavMesh)
                    offNavMesh++;
            }

            // Once per dungeon: an unresolvable set is re-derived on a frame window, and the
            // rejection reads identically every time. The warning is reset when a validated set
            // finally lands, so a genuine change of state still gets reported.
            if (accepted.Count < points.Count && !AnchorRejectionWarningLogged)
            {
                AnchorRejectionWarningLogged = true;
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.InteriorAnchor] Rejected {points.Count - accepted.Count} of {points.Count} facility entrance anchor(s): offElevationBand={offBand}, offNavMesh={offNavMesh}, band={bandMinY:0.0}..{bandMaxY:0.0} (+/-{InteriorEntranceAnchorPolicy.ElevationBandToleranceMeters:0.0}). {(accepted.Count == 0 ? "No usable anchor this query; not caching, will re-resolve." : "Keeping the validated anchors.")}");
            }

            return accepted;
        }

        private static bool TryGetDungeonElevationBand(out float bandMinY, out float bandMaxY)
        {
            bandMinY = 1f;
            bandMaxY = 0f;
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return false;

            var minima = new List<float>(dungeon.AllTiles.Count);
            var maxima = new List<float>(dungeon.AllTiles.Count);
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                minima.Add(bounds.min.y);
                maxima.Add(bounds.max.y);
            }

            return InteriorEntranceAnchorPolicy.TryBuildElevationBand(minima, maxima, out bandMinY, out bandMaxY);
        }

        internal static Vector3 ResolveFloorPosition(Vector3 origin)
        {
            return TryResolveFloorPosition(origin, out Vector3 floor) ? floor : origin;
        }

        /// <summary>
        /// Same probe as <see cref="ResolveFloorPosition"/>, but reports the miss instead of
        /// returning the origin unchanged. A miss means there is no floor under the origin at
        /// all — the point is over a void or outside the interior mesh — which callers that
        /// derive a mount height from the floor must treat as a rejected candidate rather than
        /// as "the floor is exactly here".
        /// </summary>
        internal static bool TryResolveFloorPosition(Vector3 origin, out Vector3 floor)
        {
            floor = origin;
            var start = StartOfRound.Instance;
            if (start == null)
                return false;

            RecordPhysicsQuery();
            if (!Physics.Raycast(
                    origin + Vector3.up * 5f,
                    Vector3.down,
                    out RaycastHit hit,
                    12f,
                    start.collidersAndRoomMaskAndDefault,
                    QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            floor = hit.point;
            return true;
        }

        internal static float EstimatePathDistance(Vector3 from, Vector3 to)
        {
            TryEstimatePathDistance(from, to, out float distance);
            return distance;
        }

        /// <summary>
        /// Walks the NavMesh from <paramref name="from"/> to <paramref name="to"/> and reports
        /// whether the agent could actually get there. Returning false still fills
        /// <paramref name="distance"/> with the euclidean fallback, because most callers only
        /// want a sort key — but a caller that treats the distance as proof of reachability is
        /// reading a number that a sealed tile can produce just as easily as a reachable one.
        /// </summary>
        private static bool TryEstimatePathDistance(Vector3 from, Vector3 to, out float distance)
        {
            if (NavMesh.SamplePosition(from, out NavMeshHit fromHit, 12f, NavMesh.AllAreas)
                && NavMesh.SamplePosition(to, out NavMeshHit toHit, 12f, NavMesh.AllAreas))
            {
                var path = new NavMeshPath();
                RecordNavMeshPathCalculation();
                if (NavMesh.CalculatePath(fromHit.position, toHit.position, NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete
                    && path.corners != null
                    && path.corners.Length > 1)
                {
                    float total = 0f;
                    for (int i = 1; i < path.corners.Length; i++)
                        total += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    distance = total;
                    return true;
                }
            }

            distance = Vector3.Distance(from, to);
            return false;
        }

        internal static float EstimateNearestPathDistance(IReadOnlyList<Vector3> fromPoints, Vector3 to)
        {
            TryEstimateNearestPathDistance(fromPoints, to, out float nearest, out _);
            return nearest;
        }

        /// <summary>
        /// One pass over <paramref name="fromPoints"/> that yields both the sort key
        /// (<paramref name="nearestDistance"/>, unchanged from
        /// <see cref="EstimateNearestPathDistance"/>, euclidean fallbacks included) and the
        /// nearest distance along a genuinely complete path. Returns true when any point
        /// reached <paramref name="to"/>.
        /// </summary>
        private static bool TryEstimateNearestPathDistance(
            IReadOnlyList<Vector3> fromPoints,
            Vector3 to,
            out float nearestDistance,
            out float nearestCompleteDistance)
        {
            nearestDistance = 0f;
            nearestCompleteDistance = 0f;
            if (fromPoints == null || fromPoints.Count == 0)
                return false;

            float best = float.MaxValue;
            float bestComplete = float.MaxValue;
            for (int i = 0; i < fromPoints.Count; i++)
            {
                bool complete = TryEstimatePathDistance(fromPoints[i], to, out float distance);
                best = Mathf.Min(best, distance);
                if (complete)
                    bestComplete = Mathf.Min(bestComplete, distance);
            }

            nearestDistance = best == float.MaxValue ? 0f : best;
            if (bestComplete == float.MaxValue)
                return false;

            nearestCompleteDistance = bestComplete;
            return true;
        }

        /// <summary>
        /// True when a complete NavMesh path exists from at least one facility entrance to
        /// <paramref name="to"/>, and — while the round's reachability veto is suppressed —
        /// unconditionally. On false <paramref name="distance"/> still carries the nearest
        /// estimate and the point is not reachable; under suppression a true return may carry
        /// that same incomplete euclidean estimate rather than a walked path length, so callers
        /// must treat the distance as a sort key and never as proof of a route.
        /// Invariant: this answers with the same authority as
        /// <see cref="IsTileReachableFromEntrance"/>. Both are the same question asked at
        /// different granularities, so a round in which the gate has been judged broken must not
        /// have one of them still vetoing — a caller that used only this one would silently
        /// degrade to its last-resort tier while the tile-level scans placed normally.
        /// </summary>
        internal static bool TryGetEntrancePathDistance(Vector3 to, out float distance, IReadOnlyList<Vector3> fromPoints = null)
        {
            IReadOnlyList<Vector3> entrances = fromPoints ?? GetInteriorEntrancePositions();
            bool reachable = TryEstimateNearestPathDistance(entrances, to, out float nearest, out float nearestComplete);
            distance = reachable ? nearestComplete : nearest;
            return ReachabilityVetoSuppressed || reachable;
        }

        internal static float EstimateTileEntrancePathDistance(Tile tile, IReadOnlyList<Vector3> fromPoints = null)
        {
            EnsureDungeonCacheFresh();
            if (tile == null)
                return 0f;

            EnsureTileEntranceCache(tile, fromPoints);
            return CachedTileEntrancePathDistances[tile];
        }

        /// <summary>
        /// Whether the crew can walk from a facility entrance to this tile at all. Placement
        /// scans must gate on this at tile level — never per cell — because the verdict costs
        /// the same pathfinds the tile's entrance distance already pays for, and is cached for
        /// the rest of the round.
        /// </summary>
        internal static bool IsTileReachableFromEntrance(Tile tile, IReadOnlyList<Vector3> fromPoints = null)
        {
            EnsureDungeonCacheFresh();
            if (tile == null)
                return false;

            EnsureTileEntranceCache(tile, fromPoints);
            return ReachabilityVetoSuppressed || CachedTileEntranceReachable[tile];
        }

        /// <summary>
        /// Whether the current interior forbids every Y4NGZ placement in this tile (the Rubber
        /// Rooms padded cells). Candidate enumeration in both placement services filters on it.
        /// </summary>
        internal static bool IsTileExcludedFromPlacement(Tile tile)
        {
            EnsureDungeonCacheFresh();
            if (tile == null)
                return false;

            if (!CachedTileExcluded.TryGetValue(tile, out bool excluded))
            {
                excluded = InteriorTileExclusionPolicy.IsExcluded(ResolveCurrentFlowName(), tile.name);
                CachedTileExcluded[tile] = excluded;
            }
            return excluded;
        }

        /// <summary>
        /// Whether a candidate floor sits far enough outside the elevation band of the validated
        /// facility entrance anchors that <see cref="IsTileReachableFromEntrance"/> is no longer
        /// evidence enough to place on it. That verdict paths to the tile centre, and a cave tile
        /// tens of metres tall can answer it from a NavMesh island the fixture's own interaction
        /// point is not on — which is how the Shadow Raid mainframe landed 50 m below the
        /// mineshaft's entrance storey and 13 m below the elevator's bottom landing on a tile the
        /// centre probe called reachable (2026-09-20 round 4, PLAN_OK 70813). An off-band
        /// candidate has to show a complete route from an entrance to the point the player stands
        /// on; an in-band one — every pose in a facility interior, and every mineshaft storey that
        /// carries its own fire exit — costs one comparison per anchor and no pathfinding.
        /// The band is only evidence while the anchor set is validated: an unvalidated set can
        /// still be sitting at surface level, and measuring the interior against that one would
        /// call the whole dungeon off-band. The proof itself is
        /// <see cref="TryGetEntrancePathDistance"/>, which passes unconditionally while the
        /// round's reachability veto is suppressed, so this term cannot become a second veto the
        /// recovery ladder does not know how to retire.
        /// </summary>
        internal static bool NeedsEntranceRouteProof(Vector3 floorPosition, IReadOnlyList<Vector3> fromPoints = null)
        {
            if (!AreEntranceAnchorsValidated)
                return false;

            IReadOnlyList<Vector3> anchors = fromPoints ?? CachedEntrancePositions;
            if (anchors == null || anchors.Count == 0)
                return false;

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < anchors.Count; i++)
            {
                float y = anchors[i].y;
                if (y < minY)
                    minY = y;
                if (y > maxY)
                    maxY = y;
            }

            return !InteriorEntranceAnchorPolicy.IsWithinElevationBand(
                floorPosition.y,
                minY,
                maxY,
                InteriorEntranceAnchorPolicy.ElevationBandToleranceMeters);
        }

        /// <summary>
        /// Verdicts recorded so far this round. The counters are what a caller weighs against
        /// <see cref="InteriorEntranceAnchorPolicy.ShouldFailOpen"/>; they only cover tiles a
        /// scan actually asked about and the gate probed, which is the population it has
        /// evidence for. Tiles in <see cref="CachedEntranceAnchorTiles"/> are left out.
        /// </summary>
        internal static void GetEntranceReachabilityTally(out int tilesEvaluated, out int tilesReachable)
        {
            tilesEvaluated = 0;
            tilesReachable = 0;
            foreach (KeyValuePair<Tile, bool> entry in CachedTileEntranceReachable)
            {
                if (CachedEntranceAnchorTiles.Contains(entry.Key))
                    continue;

                tilesEvaluated++;
                if (entry.Value)
                    tilesReachable++;
            }
        }

        /// <summary>
        /// Restores the veto when the round has proved it works after all. Suppression is a
        /// round-wide latch, but the verdict cache keeps recording real answers underneath it,
        /// so a scan that finds any reachable tile is the evidence that retires the latch.
        /// Cheap enough to call once per plan build; it walks the verdict cache and nothing else.
        /// </summary>
        internal static void ReevaluateReachabilitySuppression()
        {
            if (!ReachabilityVetoSuppressed)
                return;

            GetEntranceReachabilityTally(out int tilesEvaluated, out int tilesReachable);
            if (!InteriorEntranceAnchorPolicy.ShouldRestoreVeto(tilesEvaluated, tilesReachable))
                return;

            ReachabilityVetoSuppressed = false;
            AnchorRefreshAttempted = false;
            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.InteriorAnchor] REACHABILITY_FAIL_OPEN_END reason=reachable-tiles-observed tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable}. The entrance-reachability veto is back on for the rest of the round.");
        }

        /// <summary>
        /// What a placement scan that found nothing should do about the reachability gate, and
        /// the doing of it. The order is the whole point: a stale anchor set is re-resolved and
        /// re-scanned with the gate still on before the gate is ever disabled, because
        /// suppression is a round-wide latch and latching it first would leave a subsequently
        /// good anchor set unable to restore the gate its own verdicts have earned back.
        /// Suppression is never reached on the same failure that only observed stable, validated
        /// anchors: that refresh consumes the rung but returns
        /// <see cref="InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None"/>, so the scan runs
        /// vetoed and only a second, independent qualifying failure can disable the gate.
        /// <paramref name="entrances"/> carries the refreshed set when one was resolved.
        /// </summary>
        internal static InteriorEntranceAnchorPolicy.EntranceRecoveryStep TryRecoverEntranceReachability(
            string context,
            out List<Vector3> entrances)
        {
            entrances = null;
            GetEntranceReachabilityTally(out int tilesEvaluated, out int tilesReachable);
            InteriorEntranceAnchorPolicy.EntranceRecoveryStep step =
                InteriorEntranceAnchorPolicy.DecideRecoveryStep(
                    ReachabilityVetoSuppressed,
                    AnchorRefreshAttempted,
                    tilesEvaluated,
                    tilesReachable,
                    InteriorEntranceAnchorPolicy.MinTilesForFailOpen);
            if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None)
                return step;

            if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors)
            {
                AnchorRefreshAttempted = true;
                List<Vector3> previous = CachedEntrancePositions;
                InvalidateEntranceCache();
                List<Vector3> refreshed = GetInteriorEntrancePositions();
                InteriorEntranceAnchorPolicy.EntranceRefreshOutcome outcome =
                    InteriorEntranceAnchorPolicy.ClassifyRefresh(
                        validated: !LastEntranceResolutionWasProvisional,
                        differsFromPrevious: !AreSamePointSets(previous, refreshed));
                step = InteriorEntranceAnchorPolicy.DecideStepAfterRefresh(outcome);
                entrances = refreshed;

                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.RefreshAnchors)
                {
                    // The tile verdicts were pathed from the anchors just replaced.
                    CachedTileEntrancePathDistances.Clear();
                    CachedTileEntranceReachable.Clear();
                    CachedEntranceAnchorTiles.Clear();
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZ.InteriorAnchor] REACHABILITY_ANCHOR_REFRESH context={context} anchors={refreshed.Count} tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable}. Re-resolved the facility entrances and dropped every tile verdict pathed from the old set; re-scanning with the reachability veto still on.");
                    return step;
                }

                if (step == InteriorEntranceAnchorPolicy.EntranceRecoveryStep.None)
                {
                    // Stable validated anchors. This failure says nothing about the gate, so the
                    // caller must accept it; the consumed rung is what lets a later one act.
                    CoreDiagnostics.Log?.LogInfo(
                        $"[Y4NGZ.InteriorAnchor] REACHABILITY_ANCHOR_REFRESH context={context} outcome=unchanged anchors={refreshed.Count} tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable}. The validated facility entrances re-resolved to themselves, so the reachability veto stays on for this scan.");
                    return step;
                }
            }

            ReachabilityVetoSuppressed = true;
            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.InteriorAnchor] REACHABILITY_FAIL_OPEN context={context} tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable} entranceAnchors={(entrances != null ? entrances.Count : (CachedEntrancePositions != null ? CachedEntrancePositions.Count : 0))} anchorsValidated={AreEntranceAnchorsValidated}. No tile in this dungeon is reachable from the resolved facility entrances and re-resolving them did not help, which is evidence against the anchors rather than the dungeon; running interior placement without the reachability veto until a validated anchor set or a reachable tile restores it.");
            return InteriorEntranceAnchorPolicy.EntranceRecoveryStep.SuppressVeto;
        }

        /// <summary>
        /// Order-insensitive set equality. Both sides come from separate
        /// <c>FindObjectsOfType</c> enumerations, which guarantee no ordering, so an index-wise
        /// comparison would call a reordered identical set "changed" and hand the recovery ladder
        /// a different rung from one round to the next. Entrance counts are single digits, so the
        /// quadratic unordered match is cheaper than sorting.
        /// </summary>
        private static bool AreSamePointSets(List<Vector3> a, List<Vector3> b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            if (a.Count != b.Count)
                return false;

            var matched = new bool[b.Count];
            for (int i = 0; i < a.Count; i++)
            {
                bool found = false;
                for (int j = 0; j < b.Count && !found; j++)
                {
                    if (matched[j] || Vector3.SqrMagnitude(a[i] - b[j]) > PointSetMatchSqrEpsilon)
                        continue;

                    matched[j] = true;
                    found = true;
                }

                if (!found)
                    return false;
            }

            return true;
        }

        private static void EnsureTileEntranceCache(Tile tile, IReadOnlyList<Vector3> fromPoints)
        {
            if (CachedTileEntranceReachable.ContainsKey(tile))
                return;

            IReadOnlyList<Vector3> entrances = fromPoints ?? GetInteriorEntrancePositions();
            Bounds bounds = tile.Bounds;
            // The crew arrives in the tile an entrance anchor stands in, so it is reachable by
            // definition; probing it could only produce a false negative.
            if (TileHoldsEntranceAnchor(bounds, entrances))
            {
                CachedTileEntrancePathDistances[tile] = 0f;
                CachedTileEntranceReachable[tile] = true;
                CachedEntranceAnchorTiles.Add(tile);
                return;
            }

            Vector3 probePoint = ResolveTileProbe(bounds.center, bounds);
            bool reachable = TryEstimateNearestPathDistance(entrances, probePoint, out float path, out _);
            int probesTried = 1;

            // The verdict is cached for the whole round, so a false negative silently deletes a
            // perfectly good room from every placement scan. One centre probe is not enough
            // evidence: the centre of a tall or L-shaped tile can land inside geometry, over a
            // stairwell void, or on a disconnected NavMesh scrap. Only on the failure path, and
            // at most twice, retry from opposite half-extent offsets snapped onto the mesh.
            if (!reachable)
            {
                Vector3 offset = new Vector3(bounds.extents.x * 0.5f, 0f, bounds.extents.z * 0.5f);
                Vector3[] retries = { bounds.center + offset, bounds.center - offset };
                for (int i = 0; i < retries.Length && !reachable; i++)
                {
                    Vector3 retry = ResolveTileProbe(retries[i], bounds);
                    probesTried++;
                    probePoint = retry;
                    if (TryEstimateNearestPathDistance(entrances, retry, out float retryPath, out _))
                    {
                        reachable = true;
                        path = retryPath;
                        continue;
                    }

                    path = Mathf.Min(path, retryPath);
                }
            }

            CachedTileEntrancePathDistances[tile] = path;
            CachedTileEntranceReachable[tile] = reachable;

            // Logged once per tile per round (the cache is the rate limiter). Field logs need to
            // tell a genuinely sealed tile apart from a tile centre that sampled onto no floor.
            if (!reachable)
            {
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.InteriorAnchor] Tile '{tile.name}' is unreachable from the facility entrance: no complete NavMesh path from any of {probesTried} probe point(s) inside it, last tried {FormatVector(probePoint)} (nearest estimate {path:0.0}). Excluding it from interior placement.");
            }
        }

        /// <summary>
        /// Whether any of <paramref name="entrances"/> stands inside <paramref name="bounds"/>;
        /// see <see cref="InteriorEntranceAnchorPolicy.HoldsEntranceAnchor"/>.
        /// </summary>
        private static bool TileHoldsEntranceAnchor(Bounds bounds, IReadOnlyList<Vector3> entrances)
        {
            if (entrances == null)
                return false;

            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            for (int i = 0; i < entrances.Count; i++)
            {
                Vector3 anchor = entrances[i];
                if (InteriorEntranceAnchorPolicy.HoldsEntranceAnchor(
                        anchor.x, anchor.y, anchor.z, min.x, min.y, min.z, max.x, max.y, max.z))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// A reachability probe at <paramref name="point"/> inside a tile: the surface under it,
        /// snapped onto the NavMesh. The ray starts 5 m above the probe, as
        /// <see cref="TryResolveFloorPosition"/> does, so a walkway just above the probe in a pit
        /// tile still wins, and runs down to half a metre under the tile's bounds instead of the
        /// fixed 12 m, which misses a floor more than 7 m below the centre of a tall tile; a probe
        /// left metres above the floor finds no complete path.
        /// </summary>
        private static Vector3 ResolveTileProbe(Vector3 point, Bounds bounds)
        {
            Vector3 floor = point;
            var start = StartOfRound.Instance;
            if (start != null)
            {
                Vector3 origin = point + Vector3.up * 5f;
                RecordPhysicsQuery();
                if (Physics.Raycast(
                        origin,
                        Vector3.down,
                        out RaycastHit hit,
                        origin.y - (bounds.min.y - 0.5f),
                        start.collidersAndRoomMaskAndDefault,
                        QueryTriggerInteraction.Ignore))
                {
                    floor = hit.point;
                }
            }

            return NavMesh.SamplePosition(floor + Vector3.up * 0.05f, out NavMeshHit navHit, 5f, NavMesh.AllAreas)
                ? navHit.position
                : floor;
        }

        internal static float EstimateNearestHorizontalDistance(IReadOnlyList<Vector3> fromPoints, Vector3 to)
        {
            if (fromPoints == null || fromPoints.Count == 0)
                return 0f;

            float best = float.MaxValue;
            for (int i = 0; i < fromPoints.Count; i++)
                best = Mathf.Min(best, HorizontalDistance(fromPoints[i], to));

            return best == float.MaxValue ? 0f : best;
        }

        internal static Vector3 GetNearestEntrancePoint(IReadOnlyList<Vector3> fromPoints, Vector3 to)
        {
            if (fromPoints == null || fromPoints.Count == 0)
                return RoundManager.FindMainEntrancePosition();

            Vector3 bestPoint = fromPoints[0];
            float best = float.MaxValue;
            for (int i = 0; i < fromPoints.Count; i++)
            {
                float distance = HorizontalDistance(fromPoints[i], to);
                if (distance >= best)
                    continue;

                best = distance;
                bestPoint = fromPoints[i];
            }

            return bestPoint;
        }

        internal static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        internal static float GetTileDepth(Tile tile)
        {
            if (tile == null)
                return 0f;

            try
            {
                return tile.Placement.NormalizedPathDepth;
            }
            catch
            {
                return 0f;
            }
        }

        internal static float GetTileArea(Tile tile)
        {
            if (tile == null)
                return 0f;

            Bounds bounds = tile.Bounds;
            return Mathf.Max(0f, bounds.size.x) * Mathf.Max(0f, bounds.size.z);
        }

        private static bool TrySelectInteriorTile(InteriorSelectionProfile profile, out InteriorTileSelection selection)
        {
            selection = default;

            var dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return false;

            if (profile == InteriorSelectionProfile.ShadowRaid)
            {
                if (TrySelectAuthoredBlacksiteTile(out selection))
                    return true;

                // #874: a record on an excluded tile can never resolve, so it must not veto the
                // heuristic room below either.
                string flowName = ResolveCurrentFlowName();
                IReadOnlyList<AuthoredInteriorPlacementRecord> configuredRecords =
                    AuthoredInteriorPlacementStore.GetRecordsForFlow(
                        AuthoredInteriorPlacementKinds.BlacksiteContainer,
                        flowName);
                if (configuredRecords.Any(record => !InteriorTileExclusionPolicy.IsExcluded(flowName, record?.tileName)))
                {
                    CoreDiagnostics.Log?.LogWarning(
                        "[MoonContracts.ShadowRaid] Authored Shadow Raid placements exist, but none matched the loaded interior. Skipping heuristic Shadow Raid room fallback so this contract only runs in authored interiors.");
                    return false;
                }
            }

            List<Vector3> entrances = GetInteriorEntrancePositions();
            bool verbose = profile == InteriorSelectionProfile.ShadowRaid;
            InteriorCandidateRules rules = InteriorCandidateRules.Create(profile);
            var candidates = dungeon.AllTiles
                .Where(tile => tile != null && !IsTileExcludedFromPlacement(tile))
                .Select(tile => BuildCandidate(profile, tile, entrances, rules))
                .ToList();

            if (verbose)
            {
                foreach (Candidate candidate in candidates)
                {
                    CoreDiagnostics.Log?.LogInfo(
                        $"[MoonContracts.ShadowRaid] Candidate '{candidate.Tile.name}' {candidate.Verdict.Tier}: {candidate.Verdict.Reason} | kind={candidate.Metrics.RoomVerdict}, depth={candidate.NormalizedDepth:0.00}, branch={candidate.NormalizedBranchDepth:0.00}, path={candidate.PathDistance:0.0}, horizontal={candidate.HorizontalDistance:0.0}, area={candidate.Area:0.0}, doorways={candidate.DoorwayCount}, mainPath={candidate.IsOnMainPath}, score={candidate.Score:0.0}, rank={candidate.Verdict.RankScore:0.0}.");
                }
            }

            // #686: ranked ladder instead of hard gates. Rooms that pass every gate first; rooms
            // that miss a depth/distance/doorway gate next, closest-to-passing first; corridor,
            // junction, stair, catwalk, and connector tiles only when the interior has no room
            // that can host the fixture at all (the mineshaft, or a sealed-off layout).
            List<Candidate> validCandidates = candidates
                .Where(candidate => candidate.Verdict.Selectable)
                .ToList();
            validCandidates.Sort(CompareCandidates);

            if (validCandidates.Count == 0)
            {
                CoreDiagnostics.Log?.LogWarning($"[MoonContracts] Interior injection could not find a valid {profile} room candidate.");
                return false;
            }

            var best = validCandidates[0];
            int roomCount = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Metrics.RoomVerdict.IsRoom)
                    roomCount++;
            }

            if (best.Verdict.Tier >= InteriorCandidateTier.TransitStrict)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[MoonContracts] Interior injection for {profile} fell back to a transit tile '{best.Tile.name}' ({best.Metrics.RoomVerdict}): {roomCount} room tile(s) in the dungeon, none passed the hard gates.");
            }
            else if (best.Verdict.Tier == InteriorCandidateTier.RoomRelaxed)
            {
                CoreDiagnostics.Log?.LogInfo(
                    $"[MoonContracts] Interior injection for {profile} ranked room '{best.Tile.name}' past a missed gate ({best.Verdict.Reason}); no room passed every gate.");
            }
            Vector3 away = best.FloorPosition - GetNearestEntrancePoint(entrances, best.FloorPosition);
            away.y = 0f;
            Quaternion rotation = away.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(away.normalized, Vector3.up)
                : Quaternion.identity;

            selection = new InteriorTileSelection(
                best.Tile,
                best.FloorPosition,
                rotation,
                best.Score,
                best.PathDistance,
                best.HorizontalDistance,
                best.NormalizedDepth,
                best.NormalizedBranchDepth,
                best.Area,
                best.DoorwayCount,
                best.IsOnMainPath);

            string logPrefix = profile == InteriorSelectionProfile.ShadowRaid
                ? "[MoonContracts.ShadowRaid]"
                : "[MoonContracts]";
            CoreDiagnostics.Log?.LogInfo(
                $"{logPrefix} Interior injection selected tile '{selection.TileName}' tier={best.Verdict.Tier} kind={best.Metrics.RoomVerdict} center={FormatVector(selection.FloorPosition)}, depth={selection.NormalizedDepth:0.00}, branch={selection.NormalizedBranchDepth:0.00}, path={selection.PathDistance:0.0}, horizontal={selection.HorizontalDistance:0.0}, area={selection.Area:0.0}, doorways={selection.DoorwayCount}, mainPath={selection.IsOnMainPath}, score={selection.Score:0.0}.");
            return true;
        }

        private static int CompareCandidates(Candidate a, Candidate b)
        {
            return InteriorCandidateGates.Compare(
                a.Verdict, a.Metrics, a.Tile != null ? a.Tile.name : string.Empty,
                b.Verdict, b.Metrics, b.Tile != null ? b.Tile.name : string.Empty);
        }

        private static bool TrySelectAuthoredBlacksiteTile(out InteriorTileSelection selection)
        {
            selection = default;
            if (!AuthoredInteriorPlacementStore.TryResolvePoses(
                    AuthoredInteriorPlacementKinds.BlacksiteContainer,
                    out List<AuthoredInteriorPlacementPose> poses) ||
                poses == null)
            {
                return false;
            }

            for (int i = 0; i < poses.Count; i++)
            {
                AuthoredInteriorPlacementPose pose = poses[i];
                Tile tile = pose.Tile;
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                Vector3 floorPosition = ResolveFloorPosition(bounds.center);
                float area = Mathf.Max(0f, bounds.size.x) * Mathf.Max(0f, bounds.size.z);
                int doorwayCount = CountConnectedDoorways(tile);
                float normalizedDepth = 0f;
                float normalizedBranchDepth = 0f;
                bool isOnMainPath = true;
                try
                {
                    normalizedDepth = tile.Placement.NormalizedPathDepth;
                    normalizedBranchDepth = tile.Placement.NormalizedBranchDepth;
                    isOnMainPath = tile.Placement.IsOnMainPath;
                }
                catch
                {
                }

                List<Vector3> entrances = GetInteriorEntrancePositions();
                float pathDistance = EstimateNearestPathDistance(entrances, floorPosition);
                float horizontalDistance = EstimateNearestHorizontalDistance(entrances, floorPosition);
                Quaternion rotation = TryNormalizeRotation(pose.WorldRotation, out Quaternion authoredRotation)
                    ? authoredRotation
                    : BuildAwayFromEntranceRotation(entrances, floorPosition);

                selection = new InteriorTileSelection(
                    tile,
                    floorPosition,
                    rotation,
                    20000f,
                    pathDistance,
                    horizontalDistance,
                    normalizedDepth,
                    normalizedBranchDepth,
                    area,
                    doorwayCount,
                    isOnMainPath);

                CoreDiagnostics.Log?.LogInfo(
                    $"[MoonContracts.ShadowRaid] Authored placement selected tile '{selection.TileName}' from {pose.Source} id='{pose.Record?.objectId}' at {FormatVector(pose.WorldPosition)}.");
                return true;
            }

            return false;
        }

        private static bool TryNormalizeRotation(Quaternion rotation, out Quaternion normalized)
        {
            normalized = Quaternion.identity;
            float magnitudeSquared =
                rotation.x * rotation.x +
                rotation.y * rotation.y +
                rotation.z * rotation.z +
                rotation.w * rotation.w;
            if (float.IsNaN(magnitudeSquared) || float.IsInfinity(magnitudeSquared) || magnitudeSquared < 0.0001f)
                return false;

            float inverseMagnitude = 1f / Mathf.Sqrt(magnitudeSquared);
            normalized = new Quaternion(
                rotation.x * inverseMagnitude,
                rotation.y * inverseMagnitude,
                rotation.z * inverseMagnitude,
                rotation.w * inverseMagnitude);
            return true;
        }

        private static Quaternion BuildAwayFromEntranceRotation(IReadOnlyList<Vector3> entrances, Vector3 floorPosition)
        {
            Vector3 away = floorPosition - GetNearestEntrancePoint(entrances, floorPosition);
            away.y = 0f;
            return away.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(away.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private static Candidate BuildCandidate(InteriorSelectionProfile profile, Tile tile, IReadOnlyList<Vector3> entrances, InteriorCandidateRules rules)
        {
            Bounds bounds = tile.Bounds;
            float area = GetTileArea(tile);
            // #686: identity first. The old AABB rule (minSpan < 3.1 or aspect > 4.5 under 84 m²)
            // passed every square corridor junction in vanilla Level1Flow.
            TileRoomVerdict roomVerdict = TileRoomClassifierRuntime.Classify(tile, strictShape: true);
            int doorwayCount = CountConnectedDoorways(tile);

            Vector3 floorPosition = ResolveFloorPosition(bounds.center);
            bool hasNavMesh = NavMesh.SamplePosition(floorPosition + Vector3.up * 0.05f, out NavMeshHit navHit, 5f, NavMesh.AllAreas);
            if (hasNavMesh)
                floorPosition = navHit.position;

            float normalizedDepth = 0f;
            float normalizedBranchDepth = 0f;
            bool isOnMainPath = true;
            try
            {
                normalizedDepth = tile.Placement.NormalizedPathDepth;
                normalizedBranchDepth = tile.Placement.NormalizedBranchDepth;
                isOnMainPath = tile.Placement.IsOnMainPath;
            }
            catch
            {
            }

            float pathDistance = EstimateTileEntrancePathDistance(tile, entrances);
            bool reachable = IsTileReachableFromEntrance(tile, entrances);
            float horizontalDistance = EstimateNearestHorizontalDistance(entrances, floorPosition);

            var metrics = new InteriorCandidateMetrics(
                area,
                roomVerdict,
                hasNavMesh,
                reachable,
                normalizedDepth,
                normalizedBranchDepth,
                pathDistance,
                horizontalDistance,
                doorwayCount,
                isOnMainPath);
            InteriorCandidateVerdict verdict = InteriorCandidateGates.Evaluate(profile, rules, metrics);
            return new Candidate(tile, floorPosition, metrics, verdict);
        }

        private static void EnsureDungeonCacheFresh()
        {
            int hash = GetCurrentDungeonHash();
            if (CachedDungeonHash == hash)
                return;

            CachedDungeonHash = hash;
            CachedSelections.Clear();
            TileRoomClassifierRuntime.ResetRunState();
            CachedTileEntrancePathDistances.Clear();
            CachedTileEntranceReachable.Clear();
            CachedEntranceAnchorTiles.Clear();
            CachedTileExcluded.Clear();
            CachedEntrancePositions = null;
            LastEntranceResolutionWasProvisional = false;
            ReachabilityVetoSuppressed = false;
            AnchorRefreshAttempted = false;
            AnchorRejectionWarningLogged = false;
            ProvisionalEntrancePositions = null;
            ProvisionalEntranceFrame = 0;
        }

        private static int GetCurrentDungeonHash()
        {
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return 0;

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < dungeon.AllTiles.Count; i++)
                {
                    Tile tile = dungeon.AllTiles[i];
                    hash = hash * 31 + (tile != null ? tile.GetInstanceID() : 0);
                }
                return hash;
            }
        }

        private static int CountConnectedDoorways(Tile tile)
        {
            if (tile?.UsedDoorways == null)
                return 0;

            int count = 0;
            for (int i = 0; i < tile.UsedDoorways.Count; i++)
            {
                Doorway doorway = tile.UsedDoorways[i];
                if (doorway != null && doorway.ConnectedDoorway != null)
                    count++;
            }

            return count;
        }

        private static string FormatVector(Vector3 value)
        {
            return $"{value.x:0.0},{value.y:0.0},{value.z:0.0}";
        }

        private static string ResolveCurrentFlowName()
        {
            try
            {
                DungeonFlow flow = RoundManager.Instance?.dungeonGenerator?.Generator?.DungeonFlow;
                return flow != null && !string.IsNullOrEmpty(flow.name) ? flow.name : "unknown-flow";
            }
            catch
            {
                return "unknown-flow";
            }
        }

        private readonly struct Candidate
        {
            internal readonly Tile Tile;
            internal readonly Vector3 FloorPosition;
            internal readonly InteriorCandidateMetrics Metrics;
            internal readonly InteriorCandidateVerdict Verdict;

            internal Candidate(Tile tile, Vector3 floorPosition, InteriorCandidateMetrics metrics, InteriorCandidateVerdict verdict)
            {
                Tile = tile;
                FloorPosition = floorPosition;
                Metrics = metrics;
                Verdict = verdict;
            }

            internal float Score => Verdict.Score;
            internal float PathDistance => Metrics.PathDistance;
            internal float HorizontalDistance => Metrics.HorizontalDistance;
            internal float NormalizedDepth => Metrics.NormalizedDepth;
            internal float NormalizedBranchDepth => Metrics.NormalizedBranchDepth;
            internal float Area => Metrics.Area;
            internal int DoorwayCount => Metrics.DoorwayCount;
            internal bool IsOnMainPath => Metrics.IsOnMainPath;
        }

        private readonly struct CachedSelection
        {
            internal readonly InteriorTileSelection Selection;
            internal readonly bool HasSelection;

            internal CachedSelection(InteriorTileSelection selection, bool hasSelection)
            {
                Selection = selection;
                HasSelection = hasSelection;
            }
        }
    }
}
