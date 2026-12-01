using System.Collections.Generic;
using DunGen;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCore;
namespace Y4NGZCompany.Facility.Interior.Placement
{
    // Validation reports into a PlacementCheck flags result, never into text.
    // Checks run cheapest-first (pure arithmetic, then one-query physics, then
    // multi-ray/NavMesh work) and the pass returns at the first failure, so a
    // candidate that fails an early gate costs no physics at all.
    //
    // Descriptive reason strings are built only when the caller wants them:
    // per-candidate procedural validation builds them under
    // InteriorPlacementDetailedRejectLogging, while the authored-relaxed
    // profile always builds them and always evaluates every check — it runs a
    // handful of times per round and its full reason list is the primary
    // authored-placement diagnostic (AUTHORED_RELAXED_REJECT).
    internal static class PlacementValidator
    {
        private const float AuthoredFloorSnapToleranceM = 0.85f;
        private const float AuthoredFloorProbeHeightM = 0.25f;

        internal const float DoorwayApproachInwardMeters = 1f;
        internal const float DoorwayApproachSampleRadiusMeters = 1.5f;

        /// <summary>
        /// How far the NavMesh may lie from a fixture's front spot (<see cref="FrontSpot"/>), vertical
        /// included, for the doorway approach and the player route to end there. A player route also
        /// starts no further than this from its origin.
        /// </summary>
        internal const float FrontSpotToleranceMeters = 0.5f;

        private static bool DetailedLogging => CoreDiagnostics.DetailedPlacementRejectLogging;

        /// <summary>The detailed text's name for a floor-judged entrance measure; empty for the shared estimates (null).</summary>
        private static string EntranceMeasureText(string entranceMeasure)
        {
            return entranceMeasure != null ? " measure=" + entranceMeasure : string.Empty;
        }

        internal static bool ValidateCheap(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            Vector3 interactionPoint,
            IReadOnlyList<Vector3> entrances,
            float provisionalEntranceDistance,
            string entranceMeasure,
            out PlacementValidationResult result,
            out Collider wallCollider)
        {
            wallCollider = null;
            var list = new Checklist(DetailedLogging ? new List<string>(14) : null);

            if (request == null)
                return Reject(ref list, PlacementCheck.Request, "request=null", out result);

            if (tile == null)
                return Reject(ref list, PlacementCheck.Tile, "tile=null", out result);

            Bounds bounds = tile.Bounds;
            bool forcedPreferred = request.ForcePreferredTile
                && request.PreferredTile != null
                && ReferenceEquals(tile, request.PreferredTile);
            bool freeStanding = request.Role == InteriorPlacementRole.FreeStandingFloorProp;

            // ---- arithmetic only -------------------------------------------
            if (request.MustDifferFromTile != null && ReferenceEquals(tile, request.MustDifferFromTile))
                return Reject(ref list, PlacementCheck.DifferentRoom, "different-room-fail", out result);
            list.Pass(PlacementCheck.DifferentRoom, "different-room-ok");

            if (!ContainsXZ(bounds, position, 0.18f))
                return Reject(ref list, PlacementCheck.RoomBounds, "room-bounds-fail", out result);
            list.Pass(PlacementCheck.RoomBounds, "room-bounds-ok");

            Vector3 forward = GetFixtureForward(request, rotation);
            if (forward.sqrMagnitude < 1e-6f)
                return Reject(ref list, PlacementCheck.Facing, "facing-fail zero-forward", out result);

            if (freeStanding)
            {
                // A free-standing prop sits on (or a nudge away from) the very centre this test
                // measures against and faces a doorway, so "faces into the room" means nothing.
                list.Skip(PlacementCheck.Facing, "facing-skipped free-standing");
            }
            else
            {
                Vector3 toCenter = bounds.center - position;
                toCenter.y = 0f;
                float dotCenter = toCenter.sqrMagnitude > 1e-6f ? Vector3.Dot(forward, toCenter.normalized) : 0f;
                if (dotCenter < -0.35f)
                {
                    return Reject(
                        ref list,
                        PlacementCheck.Facing,
                        list.WantsDetail ? $"facing-fail away-from-room dot={dotCenter:0.00}" : null,
                        out result);
                }
                list.Pass(PlacementCheck.Facing, list.WantsDetail ? $"facing-ok dot={dotCenter:0.00}" : null);
            }

            if (BlocksDoorway(tile, position))
                return Reject(ref list, PlacementCheck.DoorwayBlocking, "doorway-blocking-fail", out result);
            list.Pass(PlacementCheck.DoorwayBlocking, "doorway-blocking-ok");

            // A floor-judged free-standing request applied the main-entrance rule in its tile gate.
            if (!forcedPreferred
                && FreeStandingTileRules.AppliesEveryEntranceRule(InteriorPlacementService.JudgesByFloor(request), request.AllowEntranceRoom)
                && IsEntranceTile(tile, entrances))
                return Reject(ref list, PlacementCheck.EntranceRoom, "entrance-room-fail", out result);
            list.Pass(PlacementCheck.EntranceRoom, "entrance-room-ok");

            if (!forcedPreferred && provisionalEntranceDistance < request.MinEntranceDistance)
            {
                return Reject(
                    ref list,
                    PlacementCheck.EntranceDistance,
                    list.WantsDetail
                        ? $"entrance-distance-provisional-fail {provisionalEntranceDistance:0.0}<{request.MinEntranceDistance:0.0}{EntranceMeasureText(entranceMeasure)}"
                        : null,
                    out result);
            }
            list.Pass(
                PlacementCheck.EntranceDistance,
                list.WantsDetail ? $"entrance-distance-provisional-ok {provisionalEntranceDistance:0.0}{EntranceMeasureText(entranceMeasure)}" : null);

            if (FixtureReservationRegistry.TryGetConflict(
                    request.Footprint,
                    position,
                    rotation,
                    out FixtureReservationConflict reservationConflict))
            {
                return Reject(
                    ref list,
                    PlacementCheck.ReservationConflict,
                    list.WantsDetail ? FormatReservationConflict(reservationConflict) : null,
                    out result);
            }
            list.Pass(PlacementCheck.ReservationConflict, "reservation-conflict-ok");

            // ---- one physics query per check -------------------------------
            bool floorRole = RequiresFloorSupport(request);
            if (floorRole)
            {
                Vector3 floor = InteriorAnchorService.ResolveFloorPosition(position + Vector3.up * 0.75f);
                float floorDelta = Mathf.Abs(floor.y - position.y);
                if (floorDelta > 0.35f)
                {
                    return Reject(
                        ref list,
                        PlacementCheck.FloorContact,
                        list.WantsDetail ? $"floor-contact-fail delta={floorDelta:0.00}" : null,
                        out result);
                }

                // #766: the ray above agrees with itself on a car roof. The tile's voted floor
                // plane does not, and it is cached, so this is the cheapest place to reject a
                // candidate that is standing on scenery.
                if (TileFloorPlane.TryResolve(tile, out float planeY)
                    && TileFloorPlaneMath.IsAboveFloorPlane(floor.y, planeY, TileFloorPlaneMath.AboveFloorToleranceMeters))
                {
                    float aboveFloor = floor.y - planeY;
                    return Reject(
                        ref list,
                        PlacementCheck.FloorContact,
                        list.WantsDetail ? $"floor-contact-fail above-tile-floor plane={planeY:0.00} delta={aboveFloor:0.00}" : null,
                        out result);
                }
                list.Pass(
                    PlacementCheck.FloorContact,
                    list.WantsDetail ? $"floor-contact-ok delta={floorDelta:0.00}" : null);
            }
            else
            {
                // The old validator raycast here for every candidate and then
                // only consulted the result for floor roles.
                list.Skip(PlacementCheck.FloorContact, "floor-contact-skipped");
            }

            if (!HasInteractionPointSanity(bounds, position, interactionPoint, list.WantsDetail, out string interactionReason))
            {
                return Reject(
                    ref list,
                    PlacementCheck.InteractionBounds,
                    list.WantsDetail ? $"interaction-bounds-fail {interactionReason}" : null,
                    out result);
            }
            list.Pass(
                PlacementCheck.InteractionBounds,
                list.WantsDetail ? $"interaction-bounds-ok {interactionReason}" : null);

            if (request.RequireWallContact || request.RequireStructuralWallPatch)
            {
                if (wallNormal.sqrMagnitude < 0.25f)
                    return Reject(ref list, PlacementCheck.WallContact, "wall-contact-fail no-normal", out result);

                if (!HasBackWallContact(request, position, rotation, wallNormal, list.WantsDetail, out string wallReason, out RaycastHit wallHit))
                {
                    return Reject(
                        ref list,
                        PlacementCheck.WallContact,
                        list.WantsDetail ? $"wall-contact-fail {wallReason}" : null,
                        out result);
                }
                list.Pass(
                    PlacementCheck.WallContact,
                    list.WantsDetail ? $"wall-contact-ok {wallReason}" : null);
                wallCollider = wallHit.collider;
                if (request.RequireStructuralWallPatch)
                {
                    Vector2 halfExtents = new Vector2(request.Footprint.Size.x * 0.5f + 0.1f, 0.5f);
                    if (!IsStructuralPatch(in wallHit, halfExtents, ResolveStaticMask(), out string patchReason))
                        return Reject(ref list, PlacementCheck.StructuralWallPatch,
                            list.WantsDetail ? $"structural-wall-patch-fail {patchReason}" : null, out result);
                    list.Pass(PlacementCheck.StructuralWallPatch, "structural-wall-patch-ok");
                }
            }

            if (freeStanding)
            {
                // No front and no back wall: one box, the footprint grown by the clearance ring,
                // stands in for the front and body checks (the service turns body clearance off).
                if (!HasFreeStandingClearance(request, position, rotation))
                {
                    return Reject(
                        ref list,
                        PlacementCheck.FreeStandingClearance,
                        list.WantsDetail ? $"free-standing-clearance-fail ring={request.FreeStandingClearanceRadiusMeters:0.00}" : null,
                        out result);
                }
                list.Pass(
                    PlacementCheck.FreeStandingClearance,
                    list.WantsDetail ? $"free-standing-clearance-ok ring={request.FreeStandingClearanceRadiusMeters:0.00}" : null);
                list.Skip(PlacementCheck.FrontClearance, "front-clearance-skipped");
            }
            else
            {
                if (!HasFrontClearance(request, position, rotation, forward))
                    return Reject(ref list, PlacementCheck.FrontClearance, "front-clearance-fail", out result);
                list.Pass(PlacementCheck.FrontClearance, "front-clearance-ok");
            }

            if (request.RequireBodyClearance)
            {
                if (!HasBodyClearance(request, bounds, position, rotation, forward, list.WantsDetail, out string bodyReason))
                {
                    return Reject(
                        ref list,
                        PlacementCheck.BodyClearance,
                        list.WantsDetail ? $"body-clearance-fail {bodyReason}" : null,
                        out result);
                }
                list.Pass(
                    PlacementCheck.BodyClearance,
                    list.WantsDetail ? $"body-clearance-ok {bodyReason}" : null);
            }
            else
            {
                list.Skip(PlacementCheck.BodyClearance, "body-clearance-skipped");
            }

            if (request.RequireCctvLineOfSight && request.PreferredTarget.HasValue)
            {
                if (!HasLineOfSight(position, request.PreferredTarget.Value))
                    return Reject(ref list, PlacementCheck.CctvLineOfSight, "cctv-los-fail", out result);
                list.Pass(PlacementCheck.CctvLineOfSight, "cctv-los-ok");
            }

            // ---- multi-ray / NavMesh work ----------------------------------
            if (floorRole)
            {
                if (!HasStableFloorSupport(request, tile, position, rotation, list.WantsDetail, out float floorRayDelta, out string floorDetail))
                {
                    return Reject(
                        ref list,
                        PlacementCheck.FloorSupport,
                        list.WantsDetail ? $"floor-support-fail {floorDetail} delta={floorRayDelta:0.00}" : null,
                        out result);
                }
                list.Pass(
                    PlacementCheck.FloorSupport,
                    list.WantsDetail ? $"floor-support-ok {floorDetail} delta={floorRayDelta:0.00}" : null);
            }
            else
            {
                list.Skip(PlacementCheck.FloorSupport, "floor-support-skipped");
            }

            // Reachability is a promotion-stage check (ValidateExpensive). A role that defers it
            // leaves the bit unevaluated: recording it as skipped made the compact reason list
            // render "reachability-skipped" for exactly the roles that do check it, and #1156 was
            // diagnosed off that token in a PLAN_OK line whose expensive segment ended
            // "reachability-ok". The promotion pass reports the only verdict there is.
            if (!request.RequireReachableInteractionPoint)
                list.Skip(PlacementCheck.Reachability, "reachability-skipped");

            result = list.Build();
            return true;
        }

        internal static bool ValidateExpensive(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            Vector3 interactionPoint,
            IReadOnlyList<Vector3> entrances,
            out float entranceDistance,
            out PlacementValidationResult result,
            ApproachScratch scratch,
            out DoorwayApproachResult approach,
            out PlayerRouteResult route)
        {
            var list = new Checklist(DetailedLogging ? new List<string>(4) : null);
            entranceDistance = 0f;
            approach = new DoorwayApproachResult(null, NavMeshPathStatus.PathInvalid, 0f);
            route = default;

            if (request == null)
                return Reject(ref list, PlacementCheck.Request, "request=null", out result);

            if (tile == null)
                return Reject(ref list, PlacementCheck.Tile, "tile=null", out result);

            // Cheapest first here too: a reservation conflict costs a registry
            // lookup, the two gates below cost NavMesh path solves.
            if (FixtureReservationRegistry.TryGetConflict(
                    request.Footprint,
                    position,
                    rotation,
                    out FixtureReservationConflict reservationConflict))
            {
                return Reject(
                    ref list,
                    PlacementCheck.ReservationConflict,
                    list.WantsDetail ? FormatReservationConflict(reservationConflict) : null,
                    out result);
            }
            list.Pass(PlacementCheck.ReservationConflict, "reservation-conflict-ok");

            bool forcedPreferred = request.ForcePreferredTile
                && request.PreferredTile != null
                && ReferenceEquals(tile, request.PreferredTile);
            // A floor-judged free-standing request measures from its validated main entrance alone
            // and never through the shared estimates or their cache.
            string entranceMeasure = null;
            if (FreeStandingTileRules.UsesSharedEntranceDistance(InteriorPlacementService.JudgesByFloor(request)))
            {
                entranceDistance = InteriorAnchorService.EstimateNearestPathDistance(entrances, position);
            }
            else
            {
                entranceDistance = InteriorAnchorService.MainEntranceDistance(request.MainEntranceAnchor, position, out bool pathComplete);
                entranceMeasure = FreeStandingTileRules.EntranceMeasure(pathComplete);
            }

            if (!forcedPreferred && entranceDistance < request.MinEntranceDistance)
            {
                return Reject(
                    ref list,
                    PlacementCheck.EntranceDistance,
                    list.WantsDetail
                        ? $"entrance-distance-fail {entranceDistance:0.0}<{request.MinEntranceDistance:0.0}{EntranceMeasureText(entranceMeasure)}"
                        : null,
                    out result);
            }
            list.Pass(
                PlacementCheck.EntranceDistance,
                list.WantsDetail ? $"entrance-distance-ok {entranceDistance:0.0}{EntranceMeasureText(entranceMeasure)}" : null);

            // The tile-level gate pathed to the tile centre, which a tile tens of metres tall can
            // answer from a NavMesh island the fixture's interaction point is not on. A pose
            // outside the elevation band of the validated entrance anchors is the case that verdict
            // cannot carry, so it must show a complete route to the point the player stands on,
            // from a facility entrance or, unless the request is entrance-only, from a usable
            // mineshaft lift landing (HasEntranceRoute). In-band poses early out on the band
            // comparison and pay no extra pathfinding, which is every pose in a facility interior.
            // A request that requires a player route proves that walk instead, at every elevation,
            // as its last check.
            InteriorEntranceAnchorPolicy.RouteProof routeProof = InteriorEntranceAnchorPolicy.DecideRouteProof(
                request.RequirePlayerRoute,
                !InteriorAnchorService.NeedsEntranceRouteProof(position, entrances));
            bool needsEntranceRoute = routeProof == InteriorEntranceAnchorPolicy.RouteProof.EntranceRoute;
            if (routeProof == InteriorEntranceAnchorPolicy.RouteProof.PlayerRoute)
            {
                list.Skip(PlacementCheck.Reachability, "reachability-skipped player-route");
            }
            else if (request.RequireReachableInteractionPoint || needsEntranceRoute)
            {
                if (!Reachable(position, interactionPoint))
                    return Reject(ref list, PlacementCheck.Reachability, "reachability-fail", out result);

                if (needsEntranceRoute
                    && !HasEntranceRoute(request, interactionPoint, entrances, out float routeDistance))
                {
                    return Reject(
                        ref list,
                        PlacementCheck.Reachability,
                        list.WantsDetail
                            ? $"reachability-fail off-entrance-band floor={position.y:0.00} nearest={routeDistance:0.0}"
                            : null,
                        out result);
                }

                list.Pass(
                    PlacementCheck.Reachability,
                    needsEntranceRoute ? "reachability-ok entrance-route" : "reachability-ok");
            }
            else
            {
                list.Skip(PlacementCheck.Reachability, "reachability-skipped");
            }

            if (request.RequireDoorwayApproachPath)
            {
                if (!HasDoorwayApproachPath(request, tile, position, rotation, scratch, out approach, out string approachReason))
                    return Reject(ref list, PlacementCheck.DoorwayApproachPath,
                        list.WantsDetail ? $"doorway-approach-path-fail {approachReason}" : null, out result);
                list.Pass(PlacementCheck.DoorwayApproachPath, "doorway-approach-path-ok");
            }

            if (request.RequirePlayerRoute)
            {
                Vector3 frontSpot = FrontSpot(request, position, GetFixtureForward(request, rotation));
                if (!InteriorAnchorService.TryProvePlayerRoute(frontSpot, out route))
                {
                    return Reject(ref list, PlacementCheck.PlayerRoute,
                        list.WantsDetail ? $"no-player-route {route.Describe()}" : null, out result);
                }
                list.Pass(PlacementCheck.PlayerRoute, list.WantsDetail ? $"player-route-ok {route.Describe()}" : null);
            }

            result = list.Build();
            return true;
        }

        /// <summary>
        /// The off-band route proof in <paramref name="request"/>'s scope
        /// (<see cref="InteriorEntranceAnchorPolicy.OriginsFor"/>): an entrance-only request walks
        /// from the entrances alone, any other may also start at a usable mineshaft lift landing.
        /// </summary>
        private static bool HasEntranceRoute(
            InteriorPlacementRequest request,
            Vector3 interactionPoint,
            IReadOnlyList<Vector3> entrances,
            out float routeDistance)
        {
            return InteriorEntranceAnchorPolicy.OriginsFor(request.EntranceReachabilityOnly)
                == InteriorEntranceAnchorPolicy.ReachabilityOrigins.EntrancesOnly
                    ? InteriorAnchorService.TryGetEntrancePathDistance(interactionPoint, out routeDistance, entrances)
                    : InteriorAnchorService.HasEntranceOrLiftRoute(interactionPoint, entrances, out routeDistance);
        }

        // The authored profile deliberately evaluates every check even after a
        // failure: it runs a handful of times per round, and the complete
        // reason list is what AUTHORED_RELAXED_REJECT reports. The player route,
        // the costliest check, runs only on a pose every other check passed.
        internal static bool ValidateAuthoredRelaxed(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            out Vector3 snappedPosition,
            out PlacementValidationResult result,
            out PlayerRouteResult route)
        {
            snappedPosition = position;
            route = default;
            var list = new Checklist(new List<string>(6));

            if (request == null)
                return Reject(ref list, PlacementCheck.Request, "request=null", out result);

            if (tile == null)
                return Reject(ref list, PlacementCheck.Tile, "tile=null", out result);

            if (TrySnapAuthoredPoseToFloor(position, out Vector3 floorPosition, out float floorDelta, out string floorDetail))
            {
                snappedPosition.y = floorPosition.y;
                list.Pass(
                    PlacementCheck.AuthoredFloorSnap,
                    $"authored-floor-snap-ok delta={floorDelta:0.00} adjustment={snappedPosition.y - position.y:0.00} {floorDetail}");
            }
            else
            {
                // A pose with no verified floor under it stays a rejection.
                list.Fail(PlacementCheck.AuthoredFloorSnap, $"authored-floor-snap-fail delta={floorDelta:0.00} {floorDetail}");
            }

            if (!ContainsXZ(tile.Bounds, snappedPosition, -0.35f))
                list.Fail(PlacementCheck.AuthoredRoomBounds, "authored-room-bounds-fail");
            else
                list.Pass(PlacementCheck.AuthoredRoomBounds, "authored-room-bounds-ok");

            Vector3 forward = GetFixtureForward(request, rotation);
            if (!HasAuthoredBodyClearance(request, snappedPosition, rotation, forward, out string bodyReason))
                list.Fail(PlacementCheck.AuthoredBodyClearance, $"authored-body-clearance-fail {bodyReason}");
            else
                list.Pass(PlacementCheck.AuthoredBodyClearance, $"authored-body-clearance-ok {bodyReason}");

            if (BlocksDoorway(tile, snappedPosition))
                list.Fail(PlacementCheck.DoorwayBlocking, "doorway-blocking-fail");
            else
                list.Pass(PlacementCheck.DoorwayBlocking, "doorway-blocking-ok");

            if (request.MustDifferFromTile != null && ReferenceEquals(tile, request.MustDifferFromTile))
                list.Fail(PlacementCheck.DifferentRoom, "different-room-fail");
            else
                list.Pass(PlacementCheck.DifferentRoom, "different-room-ok");

            if (FixtureReservationRegistry.TryGetConflict(
                    request.Footprint,
                    snappedPosition,
                    rotation,
                    out FixtureReservationConflict authoredConflict))
            {
                list.Fail(PlacementCheck.ReservationConflict, FormatReservationConflict(authoredConflict));
            }
            else
            {
                list.Pass(PlacementCheck.ReservationConflict, "reservation-conflict-ok");
            }

            if (request.RequirePlayerRoute)
            {
                if (list.HasFailure)
                    list.Skip(PlacementCheck.PlayerRoute, "player-route-skipped");
                else if (!InteriorAnchorService.TryProvePlayerRoute(FrontSpot(request, snappedPosition, forward), out route))
                    list.Fail(PlacementCheck.PlayerRoute, $"no-player-route {route.Describe()}");
                else
                    list.Pass(PlacementCheck.PlayerRoute, $"player-route-ok {route.Describe()}");
            }

            result = list.Build();
            return result.Passed;
        }

        private static bool Reject(
            ref Checklist list,
            PlacementCheck check,
            string reason,
            out PlacementValidationResult result)
        {
            list.Fail(check, reason);
            result = list.Build();
            return false;
        }

        private static bool RequiresFloorSupport(InteriorPlacementRequest request)
        {
            return request.RequireFloorContact
                   || request.Role == InteriorPlacementRole.MainframeStandingBackToWall
                   || request.Role == InteriorPlacementRole.VaultWallOrFloorSafe
                   || request.Role == InteriorPlacementRole.BreachRoomProp
                   || request.Role == InteriorPlacementRole.LargeFloorFixtureBackToWall
                   || request.Role == InteriorPlacementRole.FreeStandingFloorProp;
        }

        private static string FormatReservationConflict(FixtureReservationConflict conflict)
        {
            return $"reservation-conflict-fail existing-label='{conflict.ExistingLabel}' existing-source='{conflict.ExistingSource}'";
        }

        internal static bool IsEntranceTile(Tile tile, IReadOnlyList<Vector3> entrances)
        {
            if (tile == null) return false;
            string name = tile.name ?? string.Empty;
            if (Contains(name, "StartRoom") || Contains(name, "Entrance") || Contains(name, "EntryRoom"))
                return true;
            if (entrances == null) return false;
            for (int i = 0; i < entrances.Count; i++)
            {
                if (ContainsXZ(tile.Bounds, entrances[i], 0.5f))
                    return true;
                if (InteriorAnchorService.HorizontalDistance(tile.Bounds.center, entrances[i]) < 4.0f)
                    return true;
            }
            return false;
        }

        private static Vector3 GetFixtureForward(InteriorPlacementRequest request, Quaternion rotation)
        {
            Vector3 fallback = rotation * Vector3.forward;
            Vector3 forward = rotation * request.Footprint.LocalFront;
            forward.y = 0f;
            if (forward.sqrMagnitude >= 1e-6f) return forward.normalized;

            fallback.y = 0f;
            if (fallback.sqrMagnitude >= 1e-6f) return fallback.normalized;

            return Vector3.forward;
        }

        /// <summary>Where a player stands to use a fixture backed to a wall, <paramref name="front"/> being its facing.</summary>
        private static Vector3 FrontSpot(InteriorPlacementRequest request, Vector3 position, Vector3 front)
        {
            return position + front * (request.Footprint.FrontClearance * 0.55f);
        }

        private static bool Reachable(Vector3 position, Vector3 interactionPoint)
        {
            if (!NavMesh.SamplePosition(interactionPoint, out NavMeshHit hit, 2.0f, NavMesh.AllAreas))
                return false;
            if (!NavMesh.SamplePosition(position, out NavMeshHit target, 2.5f, NavMesh.AllAreas))
                return true;
            var path = new NavMeshPath();
            InteriorAnchorService.RecordNavMeshPathCalculation();
            return NavMesh.CalculatePath(hit.position, target.position, NavMesh.AllAreas, path)
                   && path.status == NavMeshPathStatus.PathComplete;
        }

        private static bool HasInteractionPointSanity(
            Bounds roomBounds,
            Vector3 position,
            Vector3 interactionPoint,
            bool wantDetail,
            out string reason)
        {
            const float xzAllowance = 0.35f;
            if (!ContainsXZ(roomBounds, interactionPoint, -xzAllowance))
            {
                reason = wantDetail ? $"xz-outside point=({interactionPoint.x:0.00},{interactionPoint.z:0.00})" : null;
                return false;
            }

            float heightFromPosition = interactionPoint.y - position.y;
            if (heightFromPosition < 0.05f || heightFromPosition > 2.85f)
            {
                reason = wantDetail ? $"height-from-position={heightFromPosition:0.00}" : null;
                return false;
            }

            Vector3 floor = InteriorAnchorService.ResolveFloorPosition(interactionPoint + Vector3.up * 0.35f);
            float floorGap = Mathf.Abs(interactionPoint.y - floor.y);
            if (floorGap > 3.1f)
            {
                reason = wantDetail ? $"floor-gap={floorGap:0.00}" : null;
                return false;
            }

            reason = wantDetail ? $"height={heightFromPosition:0.00} floor-gap={floorGap:0.00}" : null;
            return true;
        }

        // Coplanarity tolerance and probe footprint for the multi-ray floor
        // check. A fixture standing on a crate/table/prop passes a single
        // center ray (the prop top IS right under it) — the corner rays fall
        // off the prop edge and expose the real floor far below, and the
        // support surface itself is vetted against prop/mover components.
        private const float FloorSupportEdgeToleranceM = 0.30f;
        private const float FloorSupportCornerScale = 0.42f;

        // Callers gate this on RequiresFloorSupport; it is the most expensive
        // check in the pass (five raycasts) and runs last.
        private static bool HasStableFloorSupport(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            bool wantDetail,
            out float delta,
            out string detail)
        {
            delta = 0f;
            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Vector3 origin = position + Vector3.up * 0.65f;
            InteriorAnchorService.RecordPhysicsQuery();
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 2.25f, mask, QueryTriggerInteraction.Ignore))
            {
                delta = 99f;
                detail = "no-hit";
                return false;
            }

            delta = Mathf.Abs(hit.point.y - position.y);
            if (delta > 0.38f)
            {
                detail = "center-gap";
                return false;
            }

            if (Vector3.Dot(hit.normal, Vector3.up) <= 0.45f)
            {
                detail = "sloped";
                return false;
            }

            // #766: IsPropSupportSurface below only knows props by their components. A static
            // scenery car, table or crate has none of them and reads as room structure, so the
            // geometric test comes first: a support surface above the tile's voted floor plane
            // is a prop top whatever it is made of.
            if (TileFloorPlane.TryResolve(tile, out float planeY)
                && TileFloorPlaneMath.IsAboveFloorPlane(hit.point.y, planeY, TileFloorPlaneMath.AboveFloorToleranceMeters))
            {
                delta = hit.point.y - planeY;
                detail = wantDetail
                    ? $"above-tile-floor plane={planeY:0.00} hit={hit.collider?.name ?? "<null>"}"
                    : "above-tile-floor";
                return false;
            }

            if (IsPropSupportSurface(hit.collider))
            {
                detail = wantDetail ? $"prop-surface hit={hit.collider?.name ?? "<null>"}" : "prop-surface";
                return false;
            }

            // Corner rays across the fixture footprint must land on the same
            // plane as the center hit. On real floor all rays agree; on a
            // crate/table top the corner rays drop off the edge.
            Vector3 size = request.Footprint.Size;
            float dx = Mathf.Clamp(size.x * FloorSupportCornerScale, 0.22f, 0.8f);
            float dz = Mathf.Clamp(size.z * FloorSupportCornerScale, 0.22f, 0.8f);
            Vector3 right = rotation * Vector3.right;
            Vector3 forward = rotation * Vector3.forward;
            right.y = 0f;
            forward.y = 0f;
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right; else right.Normalize();
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward; else forward.Normalize();

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 cornerOrigin = origin + right * (dx * sx) + forward * (dz * sz);
                    InteriorAnchorService.RecordPhysicsQuery();
                    if (!Physics.Raycast(cornerOrigin, Vector3.down, out RaycastHit cornerHit, 2.25f, mask, QueryTriggerInteraction.Ignore))
                    {
                        detail = wantDetail ? $"corner-no-hit sx={sx} sz={sz}" : "corner-no-hit";
                        return false;
                    }
                    if (Mathf.Abs(cornerHit.point.y - hit.point.y) > FloorSupportEdgeToleranceM)
                    {
                        detail = wantDetail
                            ? $"corner-edge sx={sx} sz={sz} gap={Mathf.Abs(cornerHit.point.y - hit.point.y):0.00}"
                            : "corner-edge";
                        return false;
                    }
                    if (IsPropSupportSurface(cornerHit.collider))
                    {
                        detail = wantDetail ? $"corner-prop hit={cornerHit.collider?.name ?? "<null>"}" : "corner-prop";
                        return false;
                    }
                }
            }

            detail = "floor";
            return true;
        }

        private static bool TrySnapAuthoredPoseToFloor(
            Vector3 position,
            out Vector3 floorPosition,
            out float delta,
            out string detail)
        {
            floorPosition = position;
            delta = 99f;
            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Vector3 origin = position + Vector3.up * AuthoredFloorProbeHeightM;
            InteriorAnchorService.RecordPhysicsQuery();
            if (!Physics.Raycast(
                    origin,
                    Vector3.down,
                    out RaycastHit hit,
                    AuthoredFloorProbeHeightM + AuthoredFloorSnapToleranceM + 0.15f,
                    mask,
                    QueryTriggerInteraction.Ignore))
            {
                detail = "center-no-hit";
                return false;
            }

            floorPosition = hit.point;
            delta = Mathf.Abs(hit.point.y - position.y);
            if (delta > AuthoredFloorSnapToleranceM)
            {
                detail = $"outside-tolerance max={AuthoredFloorSnapToleranceM:0.00}";
                return false;
            }

            if (Vector3.Dot(hit.normal, Vector3.up) <= 0.45f)
            {
                detail = "center-sloped";
                return false;
            }

            if (IsPropSupportSurface(hit.collider))
            {
                detail = $"center-prop-surface hit={hit.collider?.name ?? "<null>"}";
                return false;
            }

            detail = $"center-floor hit={hit.collider?.name ?? "<null>"}";
            return true;
        }

        private static bool HasAuthoredBodyClearance(
            InteriorPlacementRequest request,
            Vector3 position,
            Quaternion rotation,
            Vector3 forward,
            out string reason)
        {
            if (!request.RequireBodyClearance)
            {
                reason = "skipped";
                return true;
            }

            if (forward.sqrMagnitude < 1e-6f)
            {
                reason = "zero-forward";
                return false;
            }

            // Authored poses are reviewed by a human, so test only the inner
            // fixture core. This still rejects a pose embedded in solid room
            // geometry without applying the procedural validator's full
            // clearance envelope around intentionally close walls/furniture.
            Vector3 size = request.Footprint.Size;
            float width = Mathf.Clamp(size.x * 0.30f, 0.22f, 0.90f);
            float height = Mathf.Clamp(size.y * 0.36f, 0.35f, 1.20f);
            float depth = Mathf.Clamp(size.z * 0.20f, 0.12f, 0.45f);
            float centerOffset = Mathf.Max(
                0.08f,
                depth - Mathf.Min(request.Footprint.BackPlaneOffset, depth * 0.75f));
            Vector3 center = position
                             + forward.normalized * centerOffset
                             + Vector3.up * Mathf.Max(height + 0.10f, request.Footprint.BottomOffset + height);

            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Quaternion clearanceRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            Vector3 halfExtents = new Vector3(width, height, depth);
            InteriorAnchorService.RecordPhysicsQuery();
            if (Physics.CheckBox(center, halfExtents, clearanceRotation, mask, QueryTriggerInteraction.Ignore))
            {
                reason = $"core-embedded center=({center.x:0.00},{center.y:0.00},{center.z:0.00})";
                return false;
            }

            reason = $"core-clear center=({center.x:0.00},{center.y:0.00},{center.z:0.00})";
            return true;
        }

        // A fixture may only stand on static room structure. Movers, props,
        // interactables, and terminal-driven objects all shift or despawn —
        // a mainframe on a crate reads as a bug the moment the crate moves.
        private static bool IsPropSupportSurface(Collider collider)
        {
            if (collider == null) return true;
            if (collider.attachedRigidbody != null) return true;
            if (collider.GetComponentInParent<GrabbableObject>() != null) return true;
            if (collider.GetComponentInParent<InteractTrigger>() != null) return true;
            if (collider.GetComponentInParent<DoorLock>() != null) return true;
            if (collider.GetComponentInParent<TerminalAccessibleObject>() != null) return true;
            return false;
        }

        // Deliberately mirrors LethalCCTV SurfaceMount.IsStructuralPatch (#1313 S1).
        // Core must not depend on CCTV, and this opt-in gate must not change ordinary
        // RequireWallContact callers. Coplanar modular neighbours are valid support.
        internal static bool IsStructuralPatch(in RaycastHit hit, Vector2 halfExtents, int mask, out string reason)
        {
            Collider collider = hit.collider;
            if (collider == null)
            {
                reason = "no-collider";
                return false;
            }
            Vector3 normal = hit.normal.normalized;
            if (Mathf.Abs(normal.y) >= 0.5f)
            {
                reason = "not-wall";
                return false;
            }
            Vector3 tangent = Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 vertical = Vector3.Cross(normal, tangent);
            Vector3 size = collider.bounds.size;
            float spanU = Mathf.Abs(tangent.x) * size.x + Mathf.Abs(tangent.y) * size.y + Mathf.Abs(tangent.z) * size.z;
            float spanV = Mathf.Abs(vertical.x) * size.x + Mathf.Abs(vertical.y) * size.y + Mathf.Abs(vertical.z) * size.z;
            if (spanU < 1f && spanV < 1f)
            {
                reason = "narrow-collider";
                return false;
            }

            int columns = StructuralPatchAxisCount(halfExtents.x);
            int rows = StructuralPatchAxisCount(halfExtents.y);
            bool plateInside = halfExtents.x >= 0.21f && halfExtents.y >= 0.15f
                && !(IsStructuralPatchGridValue(0.21f, columns, halfExtents.x)
                    && IsStructuralPatchGridValue(0.15f, rows, halfExtents.y));
            // S1 order: corners, border, interior, plate corners, centre. Generate
            // offsets directly rather than allocating S1's offset array per candidate.
            for (int pass = 0; pass < 4; pass++)
            {
                if (pass == 3 && plateInside)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        float u = (corner & 1) == 0 ? -0.21f : 0.21f;
                        float v = (corner & 2) == 0 ? -0.15f : 0.15f;
                        if (!ProbeStructuralPatch(in hit, normal, tangent, vertical, u, v, mask, out reason))
                            return false;
                    }
                }
                for (int row = 0; row < rows; row++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        bool borderU = column == 0 || column == columns - 1;
                        bool borderV = row == 0 || row == rows - 1;
                        int sampleClass = column == columns / 2 && row == rows / 2 ? 3
                            : borderU && borderV ? 0 : borderU || borderV ? 1 : 2;
                        if (sampleClass != pass) continue;
                        float u = StructuralPatchAxisValue(column, columns, halfExtents.x);
                        float v = StructuralPatchAxisValue(row, rows, halfExtents.y);
                        if (!ProbeStructuralPatch(in hit, normal, tangent, vertical, u, v, mask, out reason))
                            return false;
                    }
                }
            }
            reason = "pass";
            return true;
        }

        private static int StructuralPatchAxisCount(float half)
        {
            return half > 0f ? 2 * (int)System.Math.Ceiling(half / 0.3f - 1e-4f) + 1 : 1;
        }

        private static float StructuralPatchAxisValue(int index, int count, float half)
        {
            return count <= 1 ? 0f : -half + index * (2f * half / (count - 1));
        }

        private static bool IsStructuralPatchGridValue(float value, int count, float half)
        {
            for (int i = 0; i < count; i++)
                if (Mathf.Abs(StructuralPatchAxisValue(i, count, half) - value) < 1e-4f)
                    return true;
            return false;
        }

        private static bool ProbeStructuralPatch(in RaycastHit hit, Vector3 normal, Vector3 tangent,
            Vector3 vertical, float u, float v, int mask, out string reason)
        {
            Vector3 origin = hit.point + tangent * u + vertical * v + normal * 0.3f;
            InteriorAnchorService.RecordPhysicsQuery();
            if (!Physics.Raycast(origin, -normal, out RaycastHit sample, 0.4f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "sample-miss";
                return false;
            }
            if (Mathf.Abs(Vector3.Dot(sample.point - hit.point, normal)) > 0.08f)
            {
                reason = "off-plane";
                return false;
            }
            if (Vector3.Dot(sample.normal, normal) < 0.95f)
            {
                reason = "normal-tilt";
                return false;
            }
            reason = "pass";
            return true;
        }

        internal sealed class ApproachScratch
        {
            internal readonly NavMeshPath Path = new NavMeshPath();
            internal Vector3[] Corners = new Vector3[32];

            internal int ReadCorners()
            {
                int count = Path.GetCornersNonAlloc(Corners);
                while (count == Corners.Length)
                {
                    Corners = new Vector3[Corners.Length * 2];
                    count = Path.GetCornersNonAlloc(Corners);
                }
                return count;
            }
        }

        internal readonly struct DoorwayApproachResult
        {
            internal readonly Doorway Doorway;
            internal readonly NavMeshPathStatus Status;
            internal readonly float Length;
            internal readonly float StraightLineDistance;
            internal readonly Vector3 StartOnNavMesh;
            internal readonly Vector3 TargetOnNavMesh;
            internal readonly int CornerCount;

            internal DoorwayApproachResult(Doorway doorway, NavMeshPathStatus status, float length,
                Vector3 startOnNavMesh = default, Vector3 targetOnNavMesh = default,
                int cornerCount = 0, float straightLineDistance = 0f)
            {
                Doorway = doorway;
                Status = status;
                Length = length;
                StraightLineDistance = straightLineDistance;
                StartOnNavMesh = startOnNavMesh;
                TargetOnNavMesh = targetOnNavMesh;
                CornerCount = cornerCount;
            }
        }

        internal static bool HasDoorwayApproachPath(
            InteriorPlacementRequest request, Tile tile, Vector3 position, Quaternion rotation,
            ApproachScratch scratch, out DoorwayApproachResult approach, out string reason)
        {
            approach = new DoorwayApproachResult(null, NavMeshPathStatus.PathInvalid, 0f);
            reason = "no-used-doorway";
            if (tile == null || tile.UsedDoorways == null || tile.UsedDoorways.Count == 0)
                return false;

            int mask = ResolveStaticMask();
            Vector3 front = GetFixtureForward(request, rotation);
            // A free-standing prop is walked up to from any side, so its route ends at the prop
            // itself, and the NavMesh may be found anywhere inside its clear ring; every other
            // role is approached at its front.
            bool freeStanding = request.Role == InteriorPlacementRole.FreeStandingFloorProp;
            Vector3 target = freeStanding
                ? position
                : FrontSpot(request, position, front);
            float targetSampleRadius = freeStanding
                ? Mathf.Max(0.5f, request.FreeStandingClearanceRadiusMeters)
                : FrontSpotToleranceMeters;
            if (!TryGroundApproachPoint(target, mask, out target)
                || !NavMesh.SamplePosition(target, out NavMeshHit targetNav, targetSampleRadius, NavMesh.AllAreas))
            {
                reason = freeStanding ? "centre-off-navmesh" : "front-off-navmesh";
                return false;
            }

            float shortest = float.PositiveInfinity;
            for (int i = 0; i < tile.UsedDoorways.Count; i++)
            {
                Doorway doorway = tile.UsedDoorways[i];
                if (doorway == null) continue;
                // DunGen doorway forward points out of its owning tile.
                Vector3 intoTile = -doorway.transform.forward;
                intoTile.y = 0f;
                if (intoTile.sqrMagnitude < 0.001f) continue;
                intoTile.Normalize();
                Vector3 doorwayStart = doorway.transform.position + intoTile * DoorwayApproachInwardMeters;
                NavMeshPathStatus status = NavMeshPathStatus.PathInvalid;
                string rejected = "doorway-off-navmesh";
                float length = 0f;
                if (TryGroundApproachPoint(doorwayStart, mask, out Vector3 start)
                    && NavMesh.SamplePosition(start, out NavMeshHit startNav, DoorwayApproachSampleRadiusMeters, NavMesh.AllAreas))
                {
                    scratch.Path.ClearCorners();
                    InteriorAnchorService.RecordNavMeshPathCalculation();
                    bool calculated = NavMesh.CalculatePath(startNav.position, targetNav.position, NavMesh.AllAreas, scratch.Path);
                    status = scratch.Path.status;
                    rejected = "path-incomplete";
                    if (calculated && status == NavMeshPathStatus.PathComplete)
                    {
                        int count = scratch.ReadCorners();
                        rejected = "endpoint-blocked";
                        Vector3 previous = start;
                        for (int corner = 0; corner <= count; corner++)
                        {
                            Vector3 next = corner < count ? scratch.Corners[corner] : target;
                            length += Vector3.Distance(previous, next);
                            previous = next;
                        }
                        float straightLineDistance = Vector3.Distance(startNav.position, targetNav.position);
                        // A complete dungeon-spanning loop is not a direct doorway approach.
                        bool directEnough = length <= 3f * straightLineDistance + 6f;
                        if (!directEnough)
                            rejected = "path-too-indirect";
                        if (directEnough && count > 0 && IsApproachEndpointClear(target, -front, mask))
                        {
                            if (length < shortest)
                            {
                                shortest = length;
                                approach = new DoorwayApproachResult(doorway, status, length,
                                    startNav.position, targetNav.position, count, straightLineDistance);
                            }
                            continue;
                        }
                    }
                }
                if (float.IsPositiveInfinity(shortest))
                {
                    approach = new DoorwayApproachResult(doorway, status, length);
                    reason = rejected;
                }
                if (DetailedLogging)
                    CoreDiagnostics.Log?.LogDebug($"[Y4NGZ.InteriorPlacement] APPROACH_REJECT tile='{tile.name}' doorway='{doorway.name}' status={status} length={length:0.00} reason={rejected}");
            }
            if (float.IsPositiveInfinity(shortest))
                return false;
            reason = "pass";
            return true;
        }

        private static bool TryGroundApproachPoint(Vector3 point, int mask, out Vector3 ground)
        {
            InteriorAnchorService.RecordPhysicsQuery();
            if (Physics.Raycast(point + Vector3.up * 0.25f, Vector3.down, out RaycastHit floor, 2.5f, mask, QueryTriggerInteraction.Ignore)
                && floor.normal.y >= 0.5f)
            {
                ground = new Vector3(point.x, floor.point.y, point.z);
                return true;
            }
            ground = point;
            return false;
        }

        private static bool IsApproachEndpointClear(Vector3 point, Vector3 direction, int mask)
        {
            if (!TryGroundApproachPoint(point, mask, out point))
                return false;
            InteriorAnchorService.RecordPhysicsQuery();
            return !Physics.CheckBox(point + Vector3.up * 1.02f, new Vector3(0.5f, 1f, 0.5f),
                Quaternion.LookRotation(direction, Vector3.up), mask, QueryTriggerInteraction.Ignore);
        }

        private static int ResolveStaticMask()
        {
            StartOfRound sor = StartOfRound.Instance;
            return sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
        }

        private static bool HasBackWallContact(
            InteriorPlacementRequest request,
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            bool wantDetail,
            out string reason,
            out RaycastHit hit)
        {
            hit = default;
            Vector3 forward = GetFixtureForward(request, rotation);
            Vector3 normal = wallNormal;
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.25f)
            {
                reason = "no-normal";
                return false;
            }

            normal.Normalize();
            float align = forward.sqrMagnitude >= 1e-6f ? Vector3.Dot(forward, normal) : 0f;
            if (align < 0.45f)
            {
                reason = wantDetail ? $"normal-mismatch dot={align:0.00}" : "normal-mismatch";
                return false;
            }

            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            float castDistance = Mathf.Clamp(request.Footprint.BackPlaneOffset + 0.55f, 0.45f, 1.4f);
            Vector3 origin = position + forward * 0.18f + Vector3.up * Mathf.Clamp(request.Footprint.InteractionHeight, 0.55f, 1.45f);
            InteriorAnchorService.RecordPhysicsQuery();
            if (!Physics.Raycast(origin, -forward, out hit, castDistance, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "no-surface";
                return false;
            }

            Vector3 hitNormal = hit.normal;
            hitNormal.y = 0f;
            float hitAlign = hitNormal.sqrMagnitude >= 1e-6f ? Vector3.Dot(hitNormal.normalized, normal) : 0f;
            if (hitAlign < 0.35f)
            {
                reason = wantDetail ? $"surface-normal-mismatch dot={hitAlign:0.00}" : "surface-normal-mismatch";
                return false;
            }

            reason = wantDetail ? $"surface distance={hit.distance:0.00}" : "surface";
            return true;
        }

        private static bool HasFrontClearance(InteriorPlacementRequest request, Vector3 position, Quaternion rotation, Vector3 forward)
        {
            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Vector3 checkCenter = position + forward * (request.Footprint.FrontClearance * 0.55f) + Vector3.up * request.Footprint.InteractionHeight;
            Vector3 halfExtents = new Vector3(
                Mathf.Max(0.35f, request.Footprint.Size.x * 0.36f),
                0.62f,
                Mathf.Max(0.35f, request.Footprint.FrontClearance * 0.45f));
            Quaternion clearanceRotation = forward.sqrMagnitude >= 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : rotation;
            InteriorAnchorService.RecordPhysicsQuery();
            return !Physics.CheckBox(checkCenter, halfExtents, clearanceRotation, mask, QueryTriggerInteraction.Ignore);
        }

        // The free-standing prop's whole envelope: its footprint box grown by the requested ring
        // on every horizontal side. The pose height is the NavMesh surface, which may sit a few
        // centimetres under the floor collider, so the box starts 5 cm above whichever is higher,
        // the pose or the floor right under it; otherwise the floor itself would block the box.
        private static bool HasFreeStandingClearance(InteriorPlacementRequest request, Vector3 position, Quaternion rotation)
        {
            int mask = ResolveStaticMask();
            float baseY = position.y;
            InteriorAnchorService.RecordPhysicsQuery();
            if (Physics.Raycast(position + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 0.6f, mask, QueryTriggerInteraction.Ignore))
                baseY = Mathf.Max(baseY, floor.point.y);

            Vector3 size = request.Footprint.Size;
            float ring = Mathf.Max(0f, request.FreeStandingClearanceRadiusMeters);
            var center = new Vector3(position.x, baseY + size.y * 0.5f + 0.05f, position.z);
            var halfExtents = new Vector3(size.x * 0.5f + ring, size.y * 0.5f, size.z * 0.5f + ring);
            InteriorAnchorService.RecordPhysicsQuery();
            return !Physics.CheckBox(center, halfExtents, rotation, mask, QueryTriggerInteraction.Ignore);
        }

        private static bool HasBodyClearance(
            InteriorPlacementRequest request,
            Bounds roomBounds,
            Vector3 position,
            Quaternion rotation,
            Vector3 forward,
            bool wantDetail,
            out string reason)
        {
            if (forward.sqrMagnitude < 1e-6f)
            {
                reason = "zero-forward";
                return false;
            }

            Vector3 size = request.Footprint.Size;
            float width = Mathf.Clamp(size.x * 0.46f, 0.28f, 1.4f);
            float height = Mathf.Clamp(size.y * 0.46f, 0.45f, 1.8f);
            float depth = Mathf.Clamp(size.z * 0.34f, 0.18f, 0.75f);
            float centerOffset = Mathf.Max(0.08f, depth - Mathf.Min(request.Footprint.BackPlaneOffset, depth * 0.75f));
            Vector3 center = position
                             + forward.normalized * centerOffset
                             + Vector3.up * Mathf.Max(height + 0.05f, request.Footprint.BottomOffset + height);

            if (!ContainsXZ(roomBounds, center, 0.05f))
            {
                reason = "outside-room";
                return false;
            }

            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Quaternion clearanceRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            Vector3 halfExtents = new Vector3(width, height, depth);
            InteriorAnchorService.RecordPhysicsQuery();
            if (Physics.CheckBox(center, halfExtents, clearanceRotation, mask, QueryTriggerInteraction.Ignore))
            {
                reason = wantDetail ? $"blocked center=({center.x:0.00},{center.y:0.00},{center.z:0.00})" : "blocked";
                return false;
            }

            reason = wantDetail ? $"clear center=({center.x:0.00},{center.y:0.00},{center.z:0.00})" : "clear";
            return true;
        }

        private static bool BlocksDoorway(Tile tile, Vector3 position)
        {
            if (tile?.UsedDoorways == null) return false;
            for (int i = 0; i < tile.UsedDoorways.Count; i++)
            {
                Doorway doorway = tile.UsedDoorways[i];
                if (doorway == null) continue;
                Vector3 doorwayPos = doorway.transform.position;
                doorwayPos.y = position.y;
                if (Vector3.Distance(doorwayPos, position) < 1.85f)
                    return true;
            }
            return false;
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            StartOfRound sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Vector3 a = from + Vector3.up * 0.15f;
            Vector3 b = to + Vector3.up * 0.85f;
            InteriorAnchorService.RecordPhysicsQuery();
            return !Physics.Linecast(a, b, mask, QueryTriggerInteraction.Ignore);
        }

        private static bool ContainsXZ(Bounds bounds, Vector3 point, float inset)
        {
            return point.x >= bounds.min.x + inset &&
                   point.x <= bounds.max.x - inset &&
                   point.z >= bounds.min.z + inset &&
                   point.z <= bounds.max.z - inset;
        }

        private static bool Contains(string value, string token)
        {
            return value.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Accumulates flags plus, when the caller wants them, the descriptive
        // reason strings. Detail is null on the hot path, so every Add is a
        // null check rather than an allocation.
        private struct Checklist
        {
            private PlacementCheck _evaluated;
            private PlacementCheck _failed;
            private PlacementCheck _skipped;
            private readonly List<string> _detail;

            internal Checklist(List<string> detail)
            {
                _evaluated = PlacementCheck.None;
                _failed = PlacementCheck.None;
                _skipped = PlacementCheck.None;
                _detail = detail;
            }

            internal bool WantsDetail => _detail != null;

            internal bool HasFailure => _failed != PlacementCheck.None;

            internal void Pass(PlacementCheck check, string reason)
            {
                _evaluated |= check;
                if (_detail != null && reason != null)
                    _detail.Add(reason);
            }

            internal void Fail(PlacementCheck check, string reason)
            {
                _evaluated |= check;
                _failed |= check;
                if (_detail != null && reason != null)
                    _detail.Add(reason);
            }

            internal void Skip(PlacementCheck check, string reason)
            {
                _skipped |= check;
                if (_detail != null && reason != null)
                    _detail.Add(reason);
            }

            internal PlacementValidationResult Build()
            {
                return new PlacementValidationResult(_evaluated, _failed, _skipped, _detail);
            }
        }
    }
}
