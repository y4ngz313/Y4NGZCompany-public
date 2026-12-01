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
using Unity.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Experimental.AI;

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

    /// <summary>
    /// One player-route answer (<see cref="InteriorAnchorService.TryProvePlayerRoute"/>): the origin and
    /// corridor length of the walk that proved it, or the refusal of the walk that got furthest.
    /// </summary>
    internal readonly struct PlayerRouteResult
    {
        internal const string NoOrigin = "no-origin";
        internal const string FrontOffNavMesh = "front-off-navmesh";
        internal const string OriginOffNavMesh = "origin-off-navmesh";
        internal const string PathIncomplete = "path-incomplete";
        internal const string SearchCap = "search-cap";
        internal const string Link = "link";

        /// <summary>The <see cref="Origin"/> of a walk from the mineshaft lift landing.</summary>
        internal const int LiftOrigin = -1;

        internal readonly bool Proven;

        /// <summary>The walk's entrance anchor, as its index in the validated set, or <see cref="LiftOrigin"/>.</summary>
        internal readonly int Origin;

        /// <summary>The NavMesh polygons the walk's corridor runs through.</summary>
        internal readonly int Polygons;
        internal readonly string Refusal;

        private PlayerRouteResult(bool proven, int origin, int polygons, string refusal)
        {
            Proven = proven;
            Origin = origin;
            Polygons = polygons;
            Refusal = refusal;
        }

        internal static PlayerRouteResult Walked(int origin, int polygons)
            => new PlayerRouteResult(true, origin, polygons, null);

        internal static PlayerRouteResult Refused(string refusal) => new PlayerRouteResult(false, 0, 0, refusal);

        internal string Describe() => Proven
            ? $"routeOrigin={(Origin == LiftOrigin ? "lift" : "entrance:" + Origin)} routePolygons={Polygons}"
            : $"routeRefusal={Refusal ?? "not-walked"}";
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
        /// The mineshaft lift's answer lives apart in <see cref="CachedTileLiftReachable"/>, so
        /// nothing that counts these verdicts sees it.
        /// </summary>
        private static readonly Dictionary<Tile, bool> CachedTileEntranceReachable = new Dictionary<Tile, bool>();

        /// <summary>
        /// Tiles an entrance anchor stands in (<see cref="InteriorEntranceAnchorPolicy.HoldsEntranceAnchor"/>).
        /// Their verdict is recorded in the caches above without a probe, and
        /// <see cref="GetEntranceReachabilityTally"/> leaves them out: a definition is not
        /// evidence about the gate.
        /// </summary>
        private static readonly HashSet<Tile> CachedEntranceAnchorTiles = new HashSet<Tile>();

        /// <summary>
        /// For a tile no entrance reached, whether the usable mineshaft lift landing reaches it
        /// under the current lift decision (<see cref="DecideLiftReachabilityOrigin"/>). A key is
        /// present only once that tile was lift-probed under that decision.
        /// </summary>
        private static readonly Dictionary<Tile, bool> CachedTileLiftReachable = new Dictionary<Tile, bool>();

        /// <summary>
        /// The last lift-origin decision (<see cref="DecideLiftReachabilityOrigin"/>): the inputs it
        /// was made from (default for none), whether it made the landing usable, the landing and the
        /// floor-resolved top point. The player-route walk to that top point
        /// (<see cref="LiftTopHasPlayerRoute"/>) is walked once per decision.
        /// </summary>
        private static LiftOriginInputs LiftOriginDecidedInputs;
        private static bool LiftOriginUsable;
        private static Vector3 LiftOriginLanding;
        private static Vector3 LiftOriginTop;
        private static bool LiftTopWalkDecided;
        private static bool LiftTopWalked;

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
        /// fail-open ends, because the gate is then back on and in a genuinely new state.
        /// </summary>
        private static bool AnchorRefreshAttempted;

        /// <summary>Rate limiter for the anchor-rejection warning; one report per dungeon.</summary>
        private static bool AnchorRejectionWarningLogged;

        /// <summary>#1741 X2: rate limiter for REACHABILITY_RECOMPUTE_EMPTY; one report per round.</summary>
        private static bool ReachabilityRecomputeEmptyLogged;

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
            ForgetLiftOrigin();
            CachedTileExcluded.Clear();
            CachedEntrancePositions = null;
            CachedDungeonHash = 0;
            LastEntranceResolutionWasProvisional = false;
            ReachabilityVetoSuppressed = false;
            AnchorRefreshAttempted = false;
            AnchorRejectionWarningLogged = false;
            ReachabilityRecomputeEmptyLogged = false;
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
        /// round. Every reachability verdict in the placement layer paths from this set first, so a
        /// set that is not actually inside the dungeon turns the gate into a blanket veto rather
        /// than a filter. The list holds entrances only: a usable mineshaft lift landing is a
        /// separate reachability origin (<see cref="TryGetLiftReachabilityOrigin"/>) and never part
        /// of it. Only a validated set is cached; an unvalidated one is returned for this query
        /// alone and re-resolved on the next.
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

            if (LastEntranceResolutionWasProvisional)
                ReplaceProvisionalEntranceAnchors(validated);
            else
                InstallValidatedEntranceAnchors(validated);
            return new List<Vector3>(CachedEntrancePositions);
        }

        /// <summary>
        /// Re-derives a held unvalidated anchor set now rather than when its hold window ends
        /// (<see cref="ProvisionalEntranceReresolveFrames"/>). A player route never starts at an
        /// unvalidated anchor (<see cref="TryProvePlayerRoute"/>), so a selection that needs one calls
        /// this once before its first pose, and entrance teleports a moon positions late can validate
        /// in time for it. A set derived this frame is not derived again.
        /// </summary>
        internal static void ReresolveProvisionalEntranceAnchors()
        {
            EnsureDungeonCacheFresh();
            if (CachedEntrancePositions != null)
                return;

            if (ProvisionalEntranceFrame != Time.frameCount)
                ProvisionalEntrancePositions = null;
            GetInteriorEntrancePositions();
        }

        private static void InstallValidatedEntranceAnchors(List<Vector3> validated)
        {
            LastEntranceResolutionWasProvisional = false;
            ProvisionalEntrancePositions = null;
            ProvisionalEntranceFrame = 0;
            AnchorRejectionWarningLogged = false;
            CachedEntrancePositions = validated;
        }

        /// <summary>
        /// #1741 X2: the provisional -> validated transition. A provisional set already seeded
        /// per-tile verdicts pathed from anchors we have now rejected, and those are cached for the
        /// round, so they go. The fail-open latched on them used to go with them, before a single
        /// verdict pathed from the validated set existed; on Calist the validated anchors reached
        /// no tile either, and the restored veto excluded the whole dungeon, drone bays included.
        /// Validation proves an anchor sits on the NavMesh inside the band, not that a route
        /// leaves it, so the validated set re-paths the tiles the round had asked about and has to
        /// reach one before it may end the fail-open
        /// (<see cref="InteriorEntranceAnchorPolicy.DecideValidatedRecompute"/>).
        /// </summary>
        private static void ReplaceProvisionalEntranceAnchors(List<Vector3> validated)
        {
            bool wasSuppressed = ReachabilityVetoSuppressed;
            GetEntranceReachabilityTally(out _, out int provisionalReachable);
            // With no latch and no reachable verdict there is nothing provisional to keep, so this
            // is the plain swap and pays for no probe.
            bool recompute = wasSuppressed || provisionalReachable > 0;
            List<Tile> provisionalTiles = null;
            Dictionary<Tile, float> provisionalReachableDistances = null;
            if (recompute)
                SnapshotProvisionalVerdicts(out provisionalTiles, out provisionalReachableDistances);

            CachedTileEntrancePathDistances.Clear();
            CachedTileEntranceReachable.Clear();
            CachedEntranceAnchorTiles.Clear();
            ForgetLiftOrigin();
            // Installed before probing, so anything the verdict path asks for already answers
            // with the validated set.
            InstallValidatedEntranceAnchors(validated);
            if (!recompute)
                return;

            ProbeValidatedReachability(validated, provisionalTiles);
            GetEntranceReachabilityTally(out int tilesEvaluated, out int tilesReachable);
            InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome outcome =
                InteriorEntranceAnchorPolicy.DecideValidatedRecompute(
                    wasSuppressed,
                    provisionalReachable,
                    tilesEvaluated,
                    tilesReachable,
                    InteriorEntranceAnchorPolicy.MinTilesForFailOpen);
            if (outcome == InteriorEntranceAnchorPolicy.ValidatedRecomputeOutcome.AcceptValidated)
            {
                if (!wasSuppressed)
                    return;

                ReachabilityVetoSuppressed = false;
                AnchorRefreshAttempted = false;
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZ.InteriorAnchor] REACHABILITY_FAIL_OPEN_END reason=validated-anchors-proved anchors={validated.Count} tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable}. Restoring the entrance-reachability veto; tile verdicts are now pathed from the validated anchors.");
                return;
            }

            // The latch and the spent refresh rung were never touched, so they stand as the
            // provisional round left them. The validated verdicts stay (their distances come from
            // real anchors) and a later reachable tile still ends the latch through
            // ReevaluateReachabilitySuppression.
            //
            // Suppressed: the latch already allows every tile, so laying the provisional positives
            // back would add nothing and would be wrong, because Reevaluate reads the verdict cache
            // as current-anchor evidence and a restored positive would end the latch the validated
            // probe just failed to earn back.
            // Unsuppressed: the provisional positives go back so those tiles stay allowed. They
            // cannot act as restore evidence here: Reevaluate returns early while unsuppressed, and
            // with a reachable entry in the tally DecideRecoveryStep/ShouldFailOpen never latches.
            if (!wasSuppressed && provisionalReachableDistances != null)
            {
                foreach (KeyValuePair<Tile, float> entry in provisionalReachableDistances)
                {
                    if (entry.Key == null || CachedEntranceAnchorTiles.Contains(entry.Key))
                        continue;

                    CachedTileEntranceReachable[entry.Key] = true;
                    CachedTileEntrancePathDistances[entry.Key] = entry.Value;
                }
            }

            if (ReachabilityRecomputeEmptyLogged)
                return;

            ReachabilityRecomputeEmptyLogged = true;
            CoreDiagnostics.Log?.LogWarning(
                $"[Y4NGZ.InteriorAnchor] REACHABILITY_RECOMPUTE_EMPTY anchors={validated.Count} [{string.Join("; ", validated.Select(anchor => $"({FormatVector(anchor)})"))}] tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable} provisionalSuppressed={wasSuppressed} provisionalReachable={provisionalReachable}. The validated entrance anchors reach no tile either; keeping the provisional state ({(wasSuppressed ? "fail-open latch stays on" : "provisional reachable verdicts stay")}) instead of vetoing every tile.");
        }

        /// <summary>
        /// The non-anchor tiles the provisional set has verdicts for, and the distances of the
        /// reachable ones (null when there are none).
        /// </summary>
        private static void SnapshotProvisionalVerdicts(
            out List<Tile> evaluatedTiles,
            out Dictionary<Tile, float> reachableDistances)
        {
            evaluatedTiles = new List<Tile>(CachedTileEntranceReachable.Count);
            reachableDistances = null;
            foreach (KeyValuePair<Tile, bool> entry in CachedTileEntranceReachable)
            {
                if (CachedEntranceAnchorTiles.Contains(entry.Key))
                    continue;

                evaluatedTiles.Add(entry.Key);
                if (!entry.Value)
                    continue;

                if (reachableDistances == null)
                    reachableDistances = new Dictionary<Tile, float>();
                reachableDistances[entry.Key] =
                    CachedTileEntrancePathDistances.TryGetValue(entry.Key, out float distance) ? distance : 0f;
            }
        }

        /// <summary>
        /// #1741 X2: puts the validated anchors through the ordinary per-tile verdict path. The
        /// tiles the round already asked about go first, topped up in the dungeon's own tile order
        /// until the sample is big enough to count against the anchors
        /// (<see cref="InteriorEntranceAnchorPolicy.MinTilesForFailOpen"/>). The first reachable
        /// tile settles the question, so a healthy round pays for about one tile.
        /// </summary>
        private static void ProbeValidatedReachability(IReadOnlyList<Vector3> anchors, List<Tile> provisionalTiles)
        {
            int evaluated = 0;
            bool reached = false;
            for (int i = 0; i < provisionalTiles.Count && !reached; i++)
                reached = ProbeTileFromAnchors(provisionalTiles[i], anchors, ref evaluated);

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return;

            for (int i = 0;
                 i < dungeon.AllTiles.Count && !reached && evaluated < InteriorEntranceAnchorPolicy.MinTilesForFailOpen;
                 i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile != null && !IsTileExcludedFromPlacement(tile))
                    reached = ProbeTileFromAnchors(tile, anchors, ref evaluated);
            }
        }

        /// <summary>
        /// Records <paramref name="tile"/>'s verdict from <paramref name="anchors"/> if it has none
        /// yet. True when it is a reachable tile that holds no anchor; only such a tile is evidence.
        /// </summary>
        private static bool ProbeTileFromAnchors(Tile tile, IReadOnlyList<Vector3> anchors, ref int evaluated)
        {
            if (tile == null || CachedTileEntranceReachable.ContainsKey(tile))
                return false;

            EnsureTileEntranceCache(tile, anchors);
            if (CachedEntranceAnchorTiles.Contains(tile))
                return false;

            evaluated++;
            return CachedTileEntranceReachable[tile];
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
                EntranceAnchorVerdict verdict = EvaluateEntranceAnchor(points[i], bandMinY, bandMaxY, out Vector3 anchor);
                if (verdict.Accepted)
                {
                    accepted.Add(anchor);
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

        /// <summary>
        /// One entrance anchor, checked inside the elevation band (an unresolved band, min above
        /// max, accepts every height) and on the NavMesh. An accepted <paramref name="anchor"/> is
        /// <paramref name="candidate"/>, or its NavMesh snap when that is trivial.
        /// </summary>
        private static EntranceAnchorVerdict EvaluateEntranceAnchor(Vector3 candidate, float bandMinY, float bandMaxY, out Vector3 anchor)
        {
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

            // The sample is a yes/no probe. Adopting its hit wholesale would move an anchor by up
            // to the sample radius, and entrance-room attribution discriminates far below that, so
            // only a trivial correction is taken.
            anchor = verdict.Accepted
                && InteriorEntranceAnchorPolicy.ShouldAdoptNavMeshSnap(Vector3.Distance(candidate, hit.position))
                    ? hit.position
                    : candidate;
            return verdict;
        }

        /// <summary>
        /// The main interior entrance (id 0, inside the building) as one validated anchor: its
        /// entrance point on the floor, checked as every shared anchor is. False when no main
        /// interior teleport gives a valid anchor. Reads and writes none of the shared entrance
        /// caches.
        /// </summary>
        internal static bool TryGetMainInteriorEntrance(out Vector3 anchor)
        {
            if (!TryGetDungeonElevationBand(out float bandMinY, out float bandMaxY))
            {
                bandMinY = 1f;
                bandMaxY = 0f;
            }

            foreach (EntranceTeleport entrance in UnityEngine.Object.FindObjectsOfType<EntranceTeleport>())
            {
                if (entrance == null
                    || !FreeStandingTileRules.IsMainInteriorEntrance(entrance.entranceId, entrance.isEntranceToBuilding))
                    continue;

                Transform point = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
                if (EvaluateEntranceAnchor(ResolveFloorPosition(point.position), bandMinY, bandMaxY, out anchor).Accepted)
                    return true;
            }

            anchor = default;
            return false;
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

        /// <summary>
        /// How far one entrance-to-point path query got, ordered by progress so a tile's probes
        /// can report the attempt that came closest to a route. Only <see cref="Complete"/> is one.
        /// </summary>
        private enum PathQueryResult
        {
            /// <summary>No entrance to path from, so nothing was asked.</summary>
            NoQuery,
            OriginOffNavMesh,
            TargetOffNavMesh,
            PathInvalid,
            PathPartial,
            /// <summary>Complete, but with too few corners to measure.</summary>
            SingleCorner,
            Complete,
        }

        /// <summary>
        /// Walks the NavMesh from <paramref name="from"/> to <paramref name="to"/> and reports
        /// whether the agent could actually get there. Returning false still fills
        /// <paramref name="distance"/> with the euclidean fallback, because most callers only
        /// want a sort key — but a caller that treats the distance as proof of reachability is
        /// reading a number that a sealed tile can produce just as easily as a reachable one.
        /// <paramref name="result"/> says how far the query got.
        /// </summary>
        private static bool TryEstimatePathDistance(Vector3 from, Vector3 to, out float distance, out PathQueryResult result)
        {
            result = PathQueryResult.OriginOffNavMesh;
            if (NavMesh.SamplePosition(from, out NavMeshHit fromHit, 12f, NavMesh.AllAreas))
            {
                result = PathQueryResult.TargetOffNavMesh;
                if (NavMesh.SamplePosition(to, out NavMeshHit toHit, 12f, NavMesh.AllAreas))
                {
                    var path = new NavMeshPath();
                    RecordNavMeshPathCalculation();
                    bool found = NavMesh.CalculatePath(fromHit.position, toHit.position, NavMesh.AllAreas, path);
                    if (!found || path.status == NavMeshPathStatus.PathInvalid)
                    {
                        result = PathQueryResult.PathInvalid;
                    }
                    else if (path.status == NavMeshPathStatus.PathPartial)
                    {
                        result = PathQueryResult.PathPartial;
                    }
                    else
                    {
                        // corners copies the path into a new array on every read, so read it once.
                        Vector3[] corners = path.corners;
                        result = corners != null && corners.Length > 1
                            ? PathQueryResult.Complete
                            : PathQueryResult.SingleCorner;
                        if (result == PathQueryResult.Complete)
                        {
                            float total = 0f;
                            for (int i = 1; i < corners.Length; i++)
                                total += Vector3.Distance(corners[i - 1], corners[i]);
                            distance = total;
                            return true;
                        }
                    }
                }
            }

            distance = Vector3.Distance(from, to);
            return false;
        }

        /// <summary>
        /// The walk from the validated main entrance <paramref name="anchor"/> to
        /// <paramref name="to"/>: the NavMesh path length when the path is complete, otherwise the
        /// straight line from the same anchor. Reads and writes none of the shared entrance caches.
        /// </summary>
        internal static float MainEntranceDistance(Vector3 anchor, Vector3 to, out bool pathComplete)
        {
            pathComplete = TryEstimatePathDistance(anchor, to, out float pathLength, out _);
            return FreeStandingTileRules.EntranceDistance(pathComplete, pathLength, Vector3.Distance(anchor, to));
        }

        internal static float EstimateNearestPathDistance(IReadOnlyList<Vector3> fromPoints, Vector3 to)
        {
            TryEstimateNearestPathDistance(fromPoints, to, out float nearest, out _, out _);
            return nearest;
        }

        /// <summary>
        /// One pass over <paramref name="fromPoints"/> that yields both the sort key
        /// (<paramref name="nearestDistance"/>, unchanged from
        /// <see cref="EstimateNearestPathDistance"/>, euclidean fallbacks included) and the
        /// nearest distance along a genuinely complete path. Returns true when any point
        /// reached <paramref name="to"/>; <paramref name="bestResult"/> is the furthest any of
        /// the queries got.
        /// </summary>
        private static bool TryEstimateNearestPathDistance(
            IReadOnlyList<Vector3> fromPoints,
            Vector3 to,
            out float nearestDistance,
            out float nearestCompleteDistance,
            out PathQueryResult bestResult)
        {
            nearestDistance = 0f;
            nearestCompleteDistance = 0f;
            bestResult = PathQueryResult.NoQuery;
            if (fromPoints == null || fromPoints.Count == 0)
                return false;

            float best = float.MaxValue;
            float bestComplete = float.MaxValue;
            for (int i = 0; i < fromPoints.Count; i++)
            {
                bool complete = TryEstimatePathDistance(fromPoints[i], to, out float distance, out PathQueryResult result);
                if (result > bestResult)
                    bestResult = result;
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
        /// unconditionally. Entrance-only: a mineshaft lift landing is never an origin here, and
        /// <see cref="HasEntranceOrLiftRoute"/> is the lift-aware twin. On false
        /// <paramref name="distance"/> still carries the nearest estimate and the point is not
        /// reachable; under suppression a true return may carry that same incomplete euclidean
        /// estimate rather than a walked path length, so callers must treat the distance as a sort
        /// key and never as proof of a route.
        /// Invariant: this and its twin answer with the same authority as
        /// <see cref="IsTileReachableFromEntrance"/> under suppression. They are the same question
        /// asked at different granularities, so a round in which the gate has been judged broken
        /// must not have one of them still vetoing — a caller that used only a point answer would
        /// silently degrade to its last-resort tier while the tile-level scans placed normally.
        /// </summary>
        internal static bool TryGetEntrancePathDistance(Vector3 to, out float distance, IReadOnlyList<Vector3> fromPoints = null)
        {
            return TryGetPointRoute(to, fromPoints, InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesOnly, out distance);
        }

        /// <summary>
        /// <see cref="TryGetEntrancePathDistance"/>'s lift-aware twin: true when a complete NavMesh
        /// path reaches <paramref name="to"/> from one of <paramref name="fromPoints"/> (the facility
        /// entrances when null) or, failing that, from a usable mineshaft lift landing, and
        /// unconditionally while the round's reachability veto is suppressed.
        /// <paramref name="entranceDistance"/> is the entrance answer whichever origin reached the
        /// point, never a distance from the landing.
        /// </summary>
        internal static bool HasEntranceOrLiftRoute(Vector3 to, IReadOnlyList<Vector3> fromPoints, out float entranceDistance)
        {
            // A caller's own list skips the entrance resolve that notices a regenerated dungeon, and
            // the landing must not outlive its dungeon.
            EnsureDungeonCacheFresh();
            return TryGetPointRoute(to, fromPoints, InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift, out entranceDistance);
        }

        /// <summary>
        /// The point answer behind both entries: the nearest complete path from
        /// <paramref name="fromPoints"/> (the facility entrances when null) and, when
        /// <paramref name="origins"/> admits the lift and no entrance reached <paramref name="to"/>,
        /// one path from the usable lift landing.
        /// </summary>
        private static bool TryGetPointRoute(
            Vector3 to,
            IReadOnlyList<Vector3> fromPoints,
            InteriorEntranceAnchorPolicy.ReachabilityOrigins origins,
            out float distance)
        {
            IReadOnlyList<Vector3> entrances = fromPoints ?? GetInteriorEntrancePositions();
            bool reachable = TryEstimateNearestPathDistance(entrances, to, out float nearest, out float nearestComplete, out _);
            // An entrance-only answer never reads the lift, so it decides nothing about it.
            Vector3 landing = default;
            bool liftUsable = origins == InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift
                && TryGetLiftReachabilityOrigin(out landing);
            bool liftComplete = InteriorEntranceAnchorPolicy.ShouldTryLiftOrigin(origins, liftUsable, reachable)
                && TryEstimatePathDistance(landing, to, out _, out _);
            ReachabilityVerdict verdict = InteriorEntranceAnchorPolicy.DecideReachability(
                origins, reachable, reachable ? nearestComplete : nearest, liftComplete);
            distance = verdict.Distance;
            return ReachabilityVetoSuppressed || verdict.Reachable;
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
        /// Whether the crew can walk to this tile at all, from a facility entrance or, failing
        /// that, from a usable mineshaft lift landing. Placement scans must gate on this at tile
        /// level — never per cell — because the verdict costs the same pathfinds the tile's
        /// entrance distance already pays for, and is cached. <see cref="IsTileReachableWithoutLift"/>
        /// is the entrance-only twin.
        /// </summary>
        internal static bool IsTileReachableFromEntrance(Tile tile, IReadOnlyList<Vector3> fromPoints = null)
        {
            return IsTileReachable(tile, fromPoints, InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift);
        }

        /// <summary>
        /// <see cref="IsTileReachableFromEntrance"/> with a tile only the mineshaft lift landing
        /// reaches answering false. For callers whose later checks walk from a facility entrance,
        /// which a lift-only tile cannot pass.
        /// </summary>
        internal static bool IsTileReachableWithoutLift(Tile tile, IReadOnlyList<Vector3> fromPoints = null)
        {
            return IsTileReachable(tile, fromPoints, InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesOnly);
        }

        /// <summary>
        /// The tile answer behind both twins for scope <paramref name="origins"/>: the cached
        /// entrance verdict and, only for a lift-aware answer about a tile no entrance reached, the
        /// lift answer (<see cref="IsTileReachedFromLift"/>).
        /// </summary>
        private static bool IsTileReachable(Tile tile, IReadOnlyList<Vector3> fromPoints, InteriorEntranceAnchorPolicy.ReachabilityOrigins origins)
        {
            EnsureDungeonCacheFresh();
            if (tile == null)
                return false;

            EnsureTileEntranceCache(tile, fromPoints);
            if (ReachabilityVetoSuppressed)
                return true;

            bool entranceReachable = CachedTileEntranceReachable[tile];
            // Only a lift-aware answer about a tile no entrance reached reads the lift.
            Vector3 landing = default;
            bool liftUsable = origins == InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift
                && !entranceReachable
                && TryGetLiftReachabilityOrigin(out landing);
            bool liftComplete = InteriorEntranceAnchorPolicy.ShouldTryLiftOrigin(origins, liftUsable, entranceReachable)
                && IsTileReachedFromLift(tile, landing);
            return InteriorEntranceAnchorPolicy.DecideReachability(
                origins, entranceReachable, CachedTileEntrancePathDistances[tile], liftComplete).Reachable;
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
        /// candidate has to show a complete route from an entrance, or from a usable mineshaft lift
        /// landing, to the point the player stands on; an in-band one — every pose in a facility
        /// interior, and every mineshaft storey that carries its own fire exit — costs one
        /// comparison per anchor and no pathfinding. The band is measured from the entrance anchors
        /// only, never from the lift landing.
        /// The band is only evidence while the anchor set is validated: an unvalidated set can
        /// still be sitting at surface level, and measuring the interior against that one would
        /// call the whole dungeon off-band. The proof itself is
        /// <see cref="HasEntranceOrLiftRoute"/>, which passes unconditionally while the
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
        /// evidence for. Entrance verdicts only, tiles in <see cref="CachedEntranceAnchorTiles"/>
        /// left out (<see cref="InteriorEntranceAnchorPolicy.AddToReachabilityTally"/>).
        /// </summary>
        internal static void GetEntranceReachabilityTally(out int tilesEvaluated, out int tilesReachable)
        {
            tilesEvaluated = 0;
            tilesReachable = 0;
            foreach (KeyValuePair<Tile, bool> entry in CachedTileEntranceReachable)
            {
                InteriorEntranceAnchorPolicy.AddToReachabilityTally(
                    CachedEntranceAnchorTiles.Contains(entry.Key), entry.Value, ref tilesEvaluated, ref tilesReachable);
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
                // #1741 X2: when the set being replaced is provisional, the call below runs the
                // provisional -> validated transition. This rung is only reached unsuppressed with
                // no reachable verdict, which is that transition's no-probe branch, so the clear
                // further down drops nothing it proved. A round the transition kept suppressed
                // never gets here at all: DecideRecoveryStep answers None while suppressed.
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
                    // The tile verdicts and the lift origin's walk to the top point were pathed
                    // from the anchors just replaced.
                    CachedTileEntrancePathDistances.Clear();
                    CachedTileEntranceReachable.Clear();
                    CachedEntranceAnchorTiles.Clear();
                    ForgetLiftOrigin();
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
                $"[Y4NGZ.InteriorAnchor] REACHABILITY_FAIL_OPEN context={context} tilesEvaluated={tilesEvaluated} tilesReachable={tilesReachable} entranceAnchors={(entrances != null ? entrances.Count : (CachedEntrancePositions != null ? CachedEntrancePositions.Count : 0))} anchorsValidated={AreEntranceAnchorsValidated}. No tile in this dungeon is reachable from the resolved facility entrances and re-resolving them did not help, which is evidence against the anchors rather than the dungeon; running interior placement without the reachability veto until a reachable tile restores it.");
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
            bool reachable = TryEstimateNearestPathDistance(entrances, probePoint, out float path, out _, out PathQueryResult bestResult);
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
                    if (TryEstimateNearestPathDistance(entrances, retry, out float retryPath, out _, out PathQueryResult retryResult))
                    {
                        reachable = true;
                        path = retryPath;
                        continue;
                    }

                    path = Mathf.Min(path, retryPath);
                    if (retryResult > bestResult)
                        bestResult = retryResult;
                }
            }

            CachedTileEntrancePathDistances[tile] = path;
            CachedTileEntranceReachable[tile] = reachable;

            // Logged once per tile per round (the cache is the rate limiter). Field logs need to
            // tell a genuinely sealed tile apart from a tile centre that sampled onto no floor,
            // and (#1741 X2) which part of the path query the closest attempt failed at.
            if (!reachable)
            {
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.InteriorAnchor] Tile '{tile.name}' is unreachable from the facility entrance: no complete NavMesh path from any of {probesTried} probe point(s) inside it, last tried {FormatVector(probePoint)} (nearest estimate {path:0.0}) pathStatus={DescribePathQuery(bestResult)}. Excluding it from interior placement.");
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

        /// <summary>
        /// Where a tile's reachability probes start, before <see cref="ResolveTileProbe"/>: the
        /// centre, then the two opposite half-extent offsets the retries use.
        /// </summary>
        private static Vector3[] TileProbeStarts(Bounds bounds)
        {
            Vector3 offset = new Vector3(bounds.extents.x * 0.5f, 0f, bounds.extents.z * 0.5f);
            return new[] { bounds.center, bounds.center + offset, bounds.center - offset };
        }

        /// <summary>
        /// The mineshaft lift's bottom landing as one more origin of the reachability answers, and
        /// of nothing else: never a distance, never part of
        /// <see cref="GetInteriorEntrancePositions"/>, and never an entrance verdict the tally
        /// counts. Asked only by lift-aware reads of tiles no entrance reached
        /// (<see cref="IsTileReachable"/>), by lift-aware point routes
        /// (<see cref="TryGetPointRoute"/>) and by player routes (<see cref="TryProvePlayerRoute"/>).
        /// The decision (<see cref="DecideLiftReachabilityOrigin"/>)
        /// is made again when the lift controller or its top or bottom point appears, goes, is
        /// destroyed or is replaced (<see cref="InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin"/>),
        /// so an unchanged lift costs a null check on each of the three and three compares. While
        /// the entrance anchors are unvalidated the landing is neither used nor decided.
        /// </summary>
        private static bool TryGetLiftReachabilityOrigin(out Vector3 landing)
        {
            landing = default;
            if (!AreEntranceAnchorsValidated)
                return false;

            MineshaftElevatorController lift = RoundManager.Instance != null
                ? RoundManager.Instance.currentMineshaftElevator
                : null;
            // Unity's null checks: a destroyed object counts as absent.
            bool hasController = lift != null;
            Transform topPoint = hasController ? lift.elevatorTopPoint : null;
            Transform bottomPoint = hasController ? lift.elevatorBottomPoint : null;
            var current = new LiftOriginInputs(
                hasController ? lift.GetInstanceID() : 0,
                topPoint != null ? topPoint.GetInstanceID() : 0,
                bottomPoint != null ? bottomPoint.GetInstanceID() : 0);
            if (InteriorEntranceAnchorPolicy.ShouldRedecideLiftOrigin(LiftOriginDecidedInputs, current))
                DecideLiftReachabilityOrigin(current, topPoint, bottomPoint);

            landing = LiftOriginLanding;
            return LiftOriginUsable;
        }

        /// <summary>
        /// The lift-origin decision for the lift <paramref name="inputs"/> name, whose points are
        /// <paramref name="topPoint"/> and <paramref name="bottomPoint"/>
        /// (<see cref="InteriorEntranceAnchorPolicy.DecideLiftOrigin"/>). Each condition is evaluated
        /// only when the ones before it held, and a lift controller that exists gets one LIFT_ORIGIN
        /// line per decision. Every decision drops the lift answers of the one before, so a lift-only
        /// positive goes with a lost origin and a tile no entrance reached is lift-probed again under
        /// a new one, both on that tile's next lift-aware read.
        /// </summary>
        private static void DecideLiftReachabilityOrigin(LiftOriginInputs inputs, Transform topPoint, Transform bottomPoint)
        {
            bool hasLift = inputs.HasBothPoints;
            Vector3 top = topPoint != null ? ResolveFloorPosition(topPoint.position) : default;
            Vector3 bottom = bottomPoint != null ? ResolveFloorPosition(bottomPoint.position) : default;
            bool bottomValidated = false;
            bool topReached = false;
            bool reachesOtherTile = false;
            Tile bottomTile = null;
            int tilesProbed = 0;
            int pathQueries = 0;
            if (hasLift)
            {
                // A false return leaves the unresolved band, which accepts every height.
                TryGetDungeonElevationBand(out float bandMinY, out float bandMaxY);
                bottomValidated = EvaluateEntranceAnchor(bottom, bandMinY, bandMaxY, out bottom).Accepted;
                for (int i = 0; bottomValidated && !topReached && i < CachedEntrancePositions.Count; i++)
                {
                    pathQueries++;
                    topReached = TryEstimatePathDistance(CachedEntrancePositions[i], top, out _, out _);
                }

                if (topReached)
                    reachesOtherTile = LiftLandingReachesOtherTile(bottom, out bottomTile, out tilesProbed, ref pathQueries);
            }

            InteriorEntranceAnchorPolicy.LiftOriginOutcome outcome = InteriorEntranceAnchorPolicy.DecideLiftOrigin(
                hasLift, bottomValidated, topReached, reachesOtherTile);
            LiftOriginDecidedInputs = inputs;
            LiftOriginUsable = outcome == InteriorEntranceAnchorPolicy.LiftOriginOutcome.Accepted;
            LiftOriginLanding = LiftOriginUsable ? bottom : default;
            LiftOriginTop = LiftOriginUsable ? top : default;
            LiftTopWalkDecided = false;
            LiftTopWalked = false;
            CachedTileLiftReachable.Clear();

            if (inputs.ControllerId != 0)
            {
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.InteriorAnchor] LIFT_ORIGIN outcome={outcome} top=({(topPoint != null ? FormatVector(top) : "none")}) bottom=({(bottomPoint != null ? FormatVector(bottom) : "none")}) bottomTile='{(bottomTile != null ? bottomTile.name : "none")}' entranceAnchors={CachedEntrancePositions.Count} tilesProbed={tilesProbed} pathQueries={pathQueries}.");
            }
        }

        /// <summary>
        /// Whether a complete path leaves the lift <paramref name="landing"/> for one of the
        /// <see cref="InteriorEntranceAnchorPolicy.LiftOtherTileProbeLimit"/> tiles nearest it by
        /// bounds, tried at the probe points the tile verdict uses and stopping at the first. Every
        /// tile that holds the landing (<see cref="InteriorEntranceAnchorPolicy.HoldsLiftLanding"/>)
        /// is its own and is never tried; <paramref name="ownTile"/> is the first of them.
        /// </summary>
        private static bool LiftLandingReachesOtherTile(Vector3 landing, out Tile ownTile, out int tilesProbed, ref int pathQueries)
        {
            ownTile = null;
            tilesProbed = 0;
            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null)
                return false;

            var others = new List<KeyValuePair<float, Tile>>(dungeon.AllTiles.Count);
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                Vector3 min = bounds.min;
                Vector3 max = bounds.max;
                if (!InteriorEntranceAnchorPolicy.HoldsLiftLanding(
                        landing.x, landing.y, landing.z, min.x, min.y, min.z, max.x, max.y, max.z))
                    others.Add(new KeyValuePair<float, Tile>(bounds.SqrDistance(landing), tile));
                else if (ownTile == null)
                    ownTile = tile;
            }

            others.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < others.Count && i < InteriorEntranceAnchorPolicy.LiftOtherTileProbeLimit; i++)
            {
                tilesProbed++;
                Bounds bounds = others[i].Value.Bounds;
                Vector3[] probes = TileProbeStarts(bounds);
                for (int p = 0; p < probes.Length; p++)
                {
                    pathQueries++;
                    if (TryEstimatePathDistance(landing, ResolveTileProbe(probes[p], bounds), out _, out _))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the usable lift <paramref name="landing"/> reaches <paramref name="tile"/>, a tile
        /// no entrance reached: a complete path to one of its probe points
        /// (<see cref="TileProbeStarts"/>, each through <see cref="ResolveTileProbe"/>), stopping at
        /// the first. Cached in <see cref="CachedTileLiftReachable"/> until the next lift decision.
        /// </summary>
        private static bool IsTileReachedFromLift(Tile tile, Vector3 landing)
        {
            if (CachedTileLiftReachable.TryGetValue(tile, out bool reached))
                return reached;

            Bounds bounds = tile.Bounds;
            Vector3[] probes = TileProbeStarts(bounds);
            for (int i = 0; i < probes.Length && !reached; i++)
                reached = TryEstimatePathDistance(landing, ResolveTileProbe(probes[i], bounds), out _, out _);

            CachedTileLiftReachable[tile] = reached;
            // Logged once per tile per lift decision (the cache is the rate limiter).
            if (reached)
            {
                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZ.InteriorAnchor] Tile '{tile.name}' is reachable only from the mineshaft lift's bottom landing ({FormatVector(landing)}); nearest entrance estimate {CachedTileEntrancePathDistances[tile]:0.0}.");
            }

            return reached;
        }

        /// <summary>
        /// Forgets the lift-origin decision and the lift answers cached under it. Called wherever
        /// the tile verdicts are cleared, so a lift is decided again from the entrance anchors the
        /// next verdicts are pathed from.
        /// </summary>
        private static void ForgetLiftOrigin()
        {
            LiftOriginDecidedInputs = default;
            LiftOriginUsable = false;
            LiftOriginLanding = default;
            LiftOriginTop = default;
            LiftTopWalkDecided = false;
            LiftTopWalked = false;
            CachedTileLiftReachable.Clear();
        }

        // Unity's built-in Jump area, Lethal Company's EnemiesOnly area (index 13 of its NavMesh area
        // table) and PathfindingLib's area for the links only agents that do not smart-path take. A
        // walking player crosses none of them, so a player route is never planned through them.
        private const int JumpArea = 2;
        private const int EnemiesOnlyArea = 13;
        private const int NonSmartAgentLinkArea = 25;
        private const int PlayerRouteAreaMask =
            NavMesh.AllAreas & ~((1 << JumpArea) | (1 << EnemiesOnlyArea) | (1 << NonSmartAgentLinkArea));

        /// <summary>Lethal Company bakes every NavMesh for its one agent type, Humanoid.</summary>
        private const int HumanoidAgentTypeId = 0;

        /// <summary>
        /// The search nodes a player-route path search holds (Detour's ceiling) and may expand in its
        /// one update, and the longest polygon corridor it reads back. A search either cap stops is
        /// refused as <see cref="PlayerRouteResult.SearchCap"/>.
        /// </summary>
        private const int PlayerRouteSearchNodes = 65535;
        private const int PlayerRouteMaxPolygons = 4096;

        /// <summary>
        /// The player-route path search and its corridor buffer, made on first use
        /// (<see cref="TryMapPlayerRoutePoint"/>) and kept: every search reads the NavMesh as it stands.
        /// </summary>
        private static NavMeshQuery PlayerRouteSearch;
        private static NativeArray<PolygonId> PlayerRouteCorridor;

        /// <summary>How far one player-route walk got, worst first.</summary>
        private enum PlayerRouteStage
        {
            OriginOffNavMesh,
            PathIncomplete,
            SearchCap,
            Link,
            Walked,
        }

        /// <summary>
        /// Whether a player can walk to <paramref name="frontSpot"/>
        /// (<see cref="InteriorPlacementRequest.RequirePlayerRoute"/>): a link-free walk
        /// (<see cref="WalkPlayerRoute"/>) reaches it from a validated entrance anchor or from the
        /// lift landing (<see cref="InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins"/>). The
        /// anchors are resolved first when no validated set is cached. Origins are tried nearest
        /// first and the first walk ends the search; a refusal names the furthest any walk got. The
        /// reachability veto's suppression never makes this true.
        /// </summary>
        internal static bool TryProvePlayerRoute(Vector3 frontSpot, out PlayerRouteResult route)
        {
            EnsureDungeonCacheFresh();
            if (CachedEntrancePositions == null)
                GetInteriorEntrancePositions();
            bool liftAccepted = TryGetLiftReachabilityOrigin(out Vector3 landing);
            bool liftTopWalked = liftAccepted && LiftTopHasPlayerRoute();
            List<Vector3> entrances = CachedEntrancePositions;
            if (!InteriorEntranceAnchorPolicy.TryDecidePlayerRouteOrigins(
                    AreEntranceAnchorsValidated,
                    ReachabilityVetoSuppressed,
                    liftAccepted,
                    liftTopWalked,
                    out InteriorEntranceAnchorPolicy.ReachabilityOrigins origins)
                || entrances.Count == 0)
            {
                route = PlayerRouteResult.Refused(PlayerRouteResult.NoOrigin);
                return false;
            }

            if (!TryMapPlayerRoutePoint(frontSpot, out NavMeshLocation end))
            {
                route = PlayerRouteResult.Refused(PlayerRouteResult.FrontOffNavMesh);
                return false;
            }

            int originCount = entrances.Count
                + (origins == InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesAndLift ? 1 : 0);
            PlayerRouteStage furthest = PlayerRouteStage.OriginOffNavMesh;
            int previous = -1;
            float previousDistance = -1f;
            for (int tried = 0; tried < originCount; tried++)
            {
                // The nearest origin after the one just tried, ties in index order, without a sort.
                int next = -1;
                float nextDistance = float.MaxValue;
                for (int i = 0; i < originCount; i++)
                {
                    float distance = ((i < entrances.Count ? entrances[i] : landing) - frontSpot).sqrMagnitude;
                    bool after = distance > previousDistance || (distance == previousDistance && i > previous);
                    if (after && distance < nextDistance)
                    {
                        next = i;
                        nextDistance = distance;
                    }
                }

                previous = next;
                previousDistance = nextDistance;
                bool fromLift = next >= entrances.Count;
                PlayerRouteStage stage = WalkPlayerRoute(fromLift ? landing : entrances[next], end, out int polygons);
                if (stage == PlayerRouteStage.Walked)
                {
                    route = PlayerRouteResult.Walked(fromLift ? PlayerRouteResult.LiftOrigin : next, polygons);
                    return true;
                }

                if (stage > furthest)
                    furthest = stage;
            }

            route = PlayerRouteResult.Refused(
                furthest == PlayerRouteStage.Link ? PlayerRouteResult.Link
                : furthest == PlayerRouteStage.SearchCap ? PlayerRouteResult.SearchCap
                : furthest == PlayerRouteStage.PathIncomplete ? PlayerRouteResult.PathIncomplete
                : PlayerRouteResult.OriginOffNavMesh);
            return false;
        }

        /// <summary>
        /// Whether the accepted lift landing may start a player route: a link-free walk
        /// (<see cref="WalkPlayerRoute"/>) reaches the lift's top point from a validated entrance
        /// anchor. The lift decision proves that walk with a path that may cross a link, and the ride
        /// itself is taken as given. Walked once per lift decision.
        /// </summary>
        private static bool LiftTopHasPlayerRoute()
        {
            if (LiftTopWalkDecided)
                return LiftTopWalked;

            LiftTopWalkDecided = true;
            LiftTopWalked = false;
            int walks = 0;
            if (TryMapPlayerRoutePoint(LiftOriginTop, out NavMeshLocation top))
            {
                for (int i = 0; !LiftTopWalked && i < CachedEntrancePositions.Count; i++)
                {
                    walks++;
                    LiftTopWalked = WalkPlayerRoute(CachedEntrancePositions[i], top, out _)
                        == PlayerRouteStage.Walked;
                }
            }

            CoreDiagnostics.Log?.LogInfo(
                $"[Y4NGZ.InteriorAnchor] LIFT_PLAYER_ROUTE walked={(LiftTopWalked ? "true" : "false")} top=({FormatVector(LiftOriginTop)}) entranceAnchors={CachedEntrancePositions.Count} walks={walks}.");
            return LiftTopWalked;
        }

        /// <summary>
        /// One player-route walk from <paramref name="origin"/> to <paramref name="end"/>: the origin maps
        /// onto the NavMesh within <see cref="PlacementValidator.FrontSpotToleranceMeters"/>, one path
        /// search reaches <paramref name="end"/>'s polygon, and no node of the path's polygon corridor is
        /// an off-mesh connection. A connection is a node of every path that crosses it, so a link of any
        /// length, height or area the mask lets through is refused, and a corridor of ground polygons alone
        /// is a walk across shared polygon edges. One path search, of at most
        /// <see cref="PlayerRouteSearchNodes"/> nodes, and at most <see cref="PlayerRouteMaxPolygons"/>
        /// node-type reads.
        /// </summary>
        private static PlayerRouteStage WalkPlayerRoute(Vector3 origin, NavMeshLocation end, out int polygons)
        {
            polygons = 0;
            if (!TryMapPlayerRoutePoint(origin, out NavMeshLocation start))
                return PlayerRouteStage.OriginOffNavMesh;

            RecordNavMeshPathCalculation();
            PathQueryStatus status = PlayerRouteSearch.BeginFindPath(start, end, PlayerRouteAreaMask);
            if ((status & PathQueryStatus.InProgress) != 0)
                status = PlayerRouteSearch.UpdateFindPath(PlayerRouteSearchNodes, out _);
            if ((status & PathQueryStatus.InProgress) != 0)
                return PlayerRouteStage.SearchCap;
            if ((status & PathQueryStatus.Success) == 0)
                return PlayerRouteStage.PathIncomplete;

            status = PlayerRouteSearch.EndFindPath(out polygons);
            if ((status & PathQueryStatus.Success) == 0)
                return PlayerRouteStage.PathIncomplete;
            // A search that ran out of nodes short of the end has not shown that no path exists.
            if ((status & PathQueryStatus.PartialResult) != 0)
                return (status & PathQueryStatus.OutOfNodes) != 0 ? PlayerRouteStage.SearchCap : PlayerRouteStage.PathIncomplete;
            if (polygons > PlayerRouteMaxPolygons)
                return PlayerRouteStage.SearchCap;

            int count = PlayerRouteSearch.GetPathResult(PlayerRouteCorridor);
            for (int i = 0; i < count; i++)
            {
                if (PlayerRouteSearch.GetPolygonType(PlayerRouteCorridor[i]) == NavMeshPolyTypes.OffMeshConnection)
                    return PlayerRouteStage.Link;
            }

            return PlayerRouteStage.Walked;
        }

        /// <summary>
        /// The NavMesh location nearest <paramref name="point"/> when it lies within
        /// <see cref="PlacementValidator.FrontSpotToleranceMeters"/> of it, vertical included.
        /// </summary>
        private static bool TryMapPlayerRoutePoint(Vector3 point, out NavMeshLocation location)
        {
            if (!PlayerRouteCorridor.IsCreated)
            {
                PlayerRouteSearch = new NavMeshQuery(NavMeshWorld.GetDefaultWorld(), Allocator.Persistent, PlayerRouteSearchNodes);
                PlayerRouteCorridor = new NativeArray<PolygonId>(PlayerRouteMaxPolygons, Allocator.Persistent);
            }

            float tolerance = PlacementValidator.FrontSpotToleranceMeters;
            location = PlayerRouteSearch.MapLocation(
                point, new Vector3(tolerance, tolerance, tolerance), HumanoidAgentTypeId, PlayerRouteAreaMask);
            return PlayerRouteSearch.IsValid(location) && IsWithinPlayerRouteTolerance(location.position, point);
        }

        private static bool IsWithinPlayerRouteTolerance(Vector3 a, Vector3 b)
        {
            return (a - b).sqrMagnitude
                <= PlacementValidator.FrontSpotToleranceMeters * PlacementValidator.FrontSpotToleranceMeters;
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
            ForgetLiftOrigin();
            CachedTileExcluded.Clear();
            CachedEntrancePositions = null;
            LastEntranceResolutionWasProvisional = false;
            ReachabilityVetoSuppressed = false;
            AnchorRefreshAttempted = false;
            AnchorRejectionWarningLogged = false;
            ReachabilityRecomputeEmptyLogged = false;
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

        private static string DescribePathQuery(PathQueryResult result)
        {
            switch (result)
            {
                case PathQueryResult.OriginOffNavMesh:
                    return "origin-off-navmesh";
                case PathQueryResult.TargetOffNavMesh:
                    return "target-off-navmesh";
                case PathQueryResult.PathInvalid:
                    return "PathInvalid";
                case PathQueryResult.PathPartial:
                    return "PathPartial";
                case PathQueryResult.SingleCorner:
                    return "single-corner";
                case PathQueryResult.Complete:
                    return "PathComplete";
                default:
                    return "no-anchor";
            }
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
