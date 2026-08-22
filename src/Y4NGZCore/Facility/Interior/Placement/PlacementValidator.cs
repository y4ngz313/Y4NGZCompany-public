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

        private static bool DetailedLogging => CoreDiagnostics.DetailedPlacementRejectLogging;

        internal static bool ValidateCheap(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            Vector3 interactionPoint,
            IReadOnlyList<Vector3> entrances,
            float provisionalEntranceDistance,
            out PlacementValidationResult result)
        {
            var list = new Checklist(DetailedLogging ? new List<string>(14) : null);

            if (request == null)
                return Reject(ref list, PlacementCheck.Request, "request=null", out result);

            if (tile == null)
                return Reject(ref list, PlacementCheck.Tile, "tile=null", out result);

            Bounds bounds = tile.Bounds;
            bool forcedPreferred = request.ForcePreferredTile
                && request.PreferredTile != null
                && ReferenceEquals(tile, request.PreferredTile);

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

            if (BlocksDoorway(tile, position))
                return Reject(ref list, PlacementCheck.DoorwayBlocking, "doorway-blocking-fail", out result);
            list.Pass(PlacementCheck.DoorwayBlocking, "doorway-blocking-ok");

            if (!forcedPreferred && !request.AllowEntranceRoom && IsEntranceTile(tile, entrances))
                return Reject(ref list, PlacementCheck.EntranceRoom, "entrance-room-fail", out result);
            list.Pass(PlacementCheck.EntranceRoom, "entrance-room-ok");

            if (!forcedPreferred && provisionalEntranceDistance < request.MinEntranceDistance)
            {
                return Reject(
                    ref list,
                    PlacementCheck.EntranceDistance,
                    list.WantsDetail
                        ? $"entrance-distance-provisional-fail {provisionalEntranceDistance:0.0}<{request.MinEntranceDistance:0.0}"
                        : null,
                    out result);
            }
            list.Pass(
                PlacementCheck.EntranceDistance,
                list.WantsDetail ? $"entrance-distance-provisional-ok {provisionalEntranceDistance:0.0}" : null);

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

            if (request.RequireWallContact)
            {
                if (wallNormal.sqrMagnitude < 0.25f)
                    return Reject(ref list, PlacementCheck.WallContact, "wall-contact-fail no-normal", out result);

                if (!HasBackWallContact(request, position, rotation, wallNormal, list.WantsDetail, out string wallReason))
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
            }

            if (!HasFrontClearance(request, position, rotation, forward))
                return Reject(ref list, PlacementCheck.FrontClearance, "front-clearance-fail", out result);
            list.Pass(PlacementCheck.FrontClearance, "front-clearance-ok");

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
                if (!HasStableFloorSupport(request, position, rotation, list.WantsDetail, out float floorRayDelta, out string floorDetail))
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

            // Reachability is a promotion-stage check (ValidateExpensive); the
            // cheap pass only records that it was deferred.
            list.Skip(
                PlacementCheck.Reachability,
                request.RequireReachableInteractionPoint ? "reachability-deferred" : "reachability-skipped");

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
            out PlacementValidationResult result)
        {
            var list = new Checklist(DetailedLogging ? new List<string>(4) : null);
            entranceDistance = 0f;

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
            entranceDistance = InteriorAnchorService.EstimateNearestPathDistance(entrances, position);
            if (!forcedPreferred && entranceDistance < request.MinEntranceDistance)
            {
                return Reject(
                    ref list,
                    PlacementCheck.EntranceDistance,
                    list.WantsDetail
                        ? $"entrance-distance-fail {entranceDistance:0.0}<{request.MinEntranceDistance:0.0}"
                        : null,
                    out result);
            }
            list.Pass(
                PlacementCheck.EntranceDistance,
                list.WantsDetail ? $"entrance-distance-ok {entranceDistance:0.0}" : null);

            if (request.RequireReachableInteractionPoint)
            {
                if (!Reachable(position, interactionPoint))
                    return Reject(ref list, PlacementCheck.Reachability, "reachability-fail", out result);
                list.Pass(PlacementCheck.Reachability, "reachability-ok");
            }
            else
            {
                list.Skip(PlacementCheck.Reachability, "reachability-skipped");
            }

            result = list.Build();
            return true;
        }

        // The authored profile deliberately evaluates every check even after a
        // failure: it runs a handful of times per round, and the complete
        // reason list is what AUTHORED_RELAXED_REJECT reports.
        internal static bool ValidateAuthoredRelaxed(
            InteriorPlacementRequest request,
            Tile tile,
            Vector3 position,
            Quaternion rotation,
            out Vector3 snappedPosition,
            out PlacementValidationResult result)
        {
            snappedPosition = position;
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
                   || request.Role == InteriorPlacementRole.LargeFloorFixtureBackToWall;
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

        private static bool HasBackWallContact(
            InteriorPlacementRequest request,
            Vector3 position,
            Quaternion rotation,
            Vector3 wallNormal,
            bool wantDetail,
            out string reason)
        {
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
            if (!Physics.Raycast(origin, -forward, out RaycastHit hit, castDistance, mask, QueryTriggerInteraction.Ignore))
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
