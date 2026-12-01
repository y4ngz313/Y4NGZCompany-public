using System;
using Y4NGZCompany.Facility.Cameras.Placement;
using Y4NGZCompany.Facility.Interior.Placement;
using UnityEngine;
using static Checks;

namespace InteriorPlacementReservationChecks
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("clearly separated boxes", ClearlySeparatedBoxes);
            Run("padded touching boxes", PaddedTouchingBoxes);
            Run("45-degree rotated overlap", FortyFiveDegreeRotatedOverlap);
            Run("90-degree rotated overlap", NinetyDegreeRotatedOverlap);
            Run("vertical separation", VerticalSeparation);
            Run("bottom offset shifts OBB", BottomOffsetShiftsObb);
            Run("argument-order symmetry", ArgumentOrderSymmetry);
            Run("release handle then reserve", ReleaseHandleThenReserve);
            Run("release label then reserve", ReleaseLabelThenReserve);
            Run("reset clears reservations", ResetClearsReservations);
            Run("compound reservation is atomic", CompoundReservationIsAtomic);
            Run("compound release clears every member", CompoundReleaseClearsEveryMember);
            Run("compound members may overlap each other", CompoundMembersMayOverlap);
            Run("pest compound blocks late facility claims", PestCompoundBlocksLateFacilityClaims);
            Run("nearest distance is infinite with no reservations", NearestDistanceInfiniteWithNoReservations);
            Run("nearest distance keeps a co-located claim distinct from empty", NearestDistanceAtClaimIsZero);
            Run("nearest distance is horizontal only", NearestDistanceIsHorizontalOnly);
            Run("nearest distance picks the closest claim", NearestDistancePicksClosestClaim);
            Run("nearest distance straddles the separation threshold", NearestDistanceStraddlesSeparationThreshold);
            Run("nearest distance tracks release", NearestDistanceTracksRelease);
            Run("doorway overload keeps the bounds hallway verdict", DoorwayOverloadKeepsBoundsHallwayVerdict);
            Run("doorway overload flags a square junction", DoorwayOverloadFlagsSquareJunction);
            Run("doorway overload spares a large three-door room", DoorwayOverloadSparesLargeThreeDoorRoom);
            Run("rubber rooms padded cells never become candidates", RubberRoomsPaddedCellsNeverCandidates);
            Run("rubber tile names stay eligible under another flow", RubberTileNamesEligibleUnderOtherFlow);
            Run("authored record on a padded cell is skipped", AuthoredRecordOnPaddedCellSkipped);
            Run("foreign prop claim rejects an overlapping pest square", ForeignPropClaimRejectsOverlappingPestSquare);
            Run("obstacle claim blocks overlap but not separation", ObstacleClaimBlocksOverlapButNotSeparation);

            if (_failed == 0)
            {
                Console.WriteLine($"Interior placement reservation checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Interior placement reservation checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void ClearlySeparatedBoxes()
        {
            FixtureReservationObb a = Obb(Vector3.zero, Quaternion.identity);
            FixtureReservationObb b = Obb(new Vector3(2f, 0f, 0f), Quaternion.identity);
            Assert(!FixtureReservationRegistry.Overlaps(a, b), "Separated boxes overlapped.");
        }

        private static void PaddedTouchingBoxes()
        {
            FixtureReservationObb a = Obb(Vector3.zero, Quaternion.identity);
            FixtureReservationObb b = Obb(new Vector3(1.2f, 0f, 0f), Quaternion.identity);
            Assert(FixtureReservationRegistry.Overlaps(a, b), "Boxes touching at their padded faces did not overlap.");
        }

        private static void FortyFiveDegreeRotatedOverlap()
        {
            FixtureReservationObb a = Obb(Vector3.zero, Quaternion.identity);
            FixtureReservationObb b = Obb(new Vector3(0.85f, 0f, 0f), Quaternion.Euler(0f, 45f, 0f));
            Assert(FixtureReservationRegistry.Overlaps(a, b), "45-degree boxes should overlap.");
        }

        private static void NinetyDegreeRotatedOverlap()
        {
            FixtureFootprint rectangle = Box(new Vector3(2f, 1f, 0.5f));
            FixtureReservationObb a = FixtureReservationRegistry.CreateObb(rectangle, Vector3.zero, Quaternion.identity);
            FixtureReservationObb b = FixtureReservationRegistry.CreateObb(
                rectangle,
                new Vector3(0.55f, 0f, 0f),
                Quaternion.Euler(0f, 90f, 0f));
            Assert(FixtureReservationRegistry.Overlaps(a, b), "90-degree rectangles should overlap.");
        }

        private static void VerticalSeparation()
        {
            FixtureReservationObb lower = Obb(Vector3.zero, Quaternion.identity);
            FixtureReservationObb upper = Obb(new Vector3(0f, 1.2f, 0f), Quaternion.identity);
            Assert(!FixtureReservationRegistry.Overlaps(lower, upper), "Vertically separated boxes overlapped.");
        }

        private static void BottomOffsetShiftsObb()
        {
            FixtureReservationObb obb = FixtureReservationRegistry.CreateObb(
                Box(Vector3.one, bottomOffset: 1.5f),
                Vector3.zero,
                Quaternion.identity);
            Assert(Math.Abs(obb.Center.y - 2f) < 0.0001f, "BottomOffset was not included in the OBB center.");
        }

        private static void ArgumentOrderSymmetry()
        {
            FixtureReservationObb a = Obb(Vector3.zero, Quaternion.Euler(0f, 45f, 0f));
            FixtureReservationObb b = Obb(new Vector3(0.9f, 0f, 0.2f), Quaternion.Euler(0f, 90f, 0f));
            FixtureReservationObb c = Obb(new Vector3(4f, 0f, 0f), Quaternion.identity);
            Assert(
                FixtureReservationRegistry.Overlaps(a, b) == FixtureReservationRegistry.Overlaps(b, a),
                "Overlap result changed when overlapping arguments were reversed.");
            Assert(
                FixtureReservationRegistry.Overlaps(a, c) == FixtureReservationRegistry.Overlaps(c, a),
                "Overlap result changed when separated arguments were reversed.");
        }

        private static void ReleaseHandleThenReserve()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "fixture-a",
                    "source-a",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out FixtureReservationHandle handle,
                    out _),
                "Initial handle reservation failed.");
            Assert(
                !FixtureReservationRegistry.TryReserve(
                    "fixture-b",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out FixtureReservationConflict conflict),
                "Overlapping reservation unexpectedly succeeded.");
            Assert(conflict.ExistingLabel == "fixture-a", "Conflict did not identify the existing label.");
            Assert(conflict.ExistingSource == "source-a", "Conflict did not identify the existing source.");
            Assert(FixtureReservationRegistry.Release(handle), "Release by handle failed.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "fixture-b",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out _),
                "Reservation did not succeed after handle release.");
        }

        private static void ReleaseLabelThenReserve()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "fixture-by-label",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out _),
                "Initial label reservation failed.");
            Assert(FixtureReservationRegistry.Release("fixture-by-label"), "Release by label failed.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "replacement",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out _),
                "Reservation did not succeed after label release.");
        }

        private static void CompoundReservationIsAtomic()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "blocker", footprint, new Vector3(3f, 0f, 0f), Quaternion.identity, out _),
                "Blocker reservation failed.");

            var requests = new[]
            {
                new FixtureReservationRequest("group-a", "compound", footprint, Vector3.zero, Quaternion.identity),
                new FixtureReservationRequest("group-b", "compound", footprint, new Vector3(3f, 0f, 0f), Quaternion.identity)
            };
            Assert(
                !FixtureReservationRegistry.TryReserveGroup(requests, out _, out FixtureReservationConflict conflict),
                "Compound reservation unexpectedly succeeded through a blocker.");
            Assert(conflict.ExistingLabel == "blocker", "Compound conflict did not identify the blocker.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "replacement-at-first-member", footprint, Vector3.zero, Quaternion.identity, out _),
                "Rejected compound reservation leaked its first member.");
        }

        private static void CompoundReleaseClearsEveryMember()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            var requests = new[]
            {
                new FixtureReservationRequest("group-a", "compound", footprint, Vector3.zero, Quaternion.identity),
                new FixtureReservationRequest("group-b", "compound", footprint, new Vector3(3f, 0f, 0f), Quaternion.identity)
            };

            Assert(
                FixtureReservationRegistry.TryReserveGroup(
                    requests,
                    out FixtureReservationGroup group,
                    out _),
                "Compound reservation failed.");
            Assert(group.IsValid && group.Count == 2, "Compound handle did not contain both claims.");
            Assert(FixtureReservationRegistry.Release(group), "Compound release reported no removed claims.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "replacement-a", footprint, Vector3.zero, Quaternion.identity, out _),
                "Compound release left the first member behind.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "replacement-b", footprint, new Vector3(3f, 0f, 0f), Quaternion.identity, out _),
                "Compound release left the second member behind.");
        }

        private static void CompoundMembersMayOverlap()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            var requests = new[]
            {
                new FixtureReservationRequest("cage", "compound", footprint, Vector3.zero, Quaternion.identity),
                new FixtureReservationRequest("accessory", "compound", footprint, new Vector3(0.25f, 0f, 0f), Quaternion.identity)
            };

            Assert(
                FixtureReservationRegistry.TryReserveGroup(requests, out FixtureReservationGroup group, out _),
                "Overlapping members of one compound reservation rejected each other.");
            Assert(group.IsValid && group.Count == 2, "Overlapping compound did not retain both handles.");
            Assert(
                !FixtureReservationRegistry.TryReserve(
                    "outsider", footprint, Vector3.zero, Quaternion.identity, out _),
                "An external fixture ignored an overlapping compound member.");
            Assert(FixtureReservationRegistry.Release(group), "Overlapping compound release failed.");
        }

        private static void PestCompoundBlocksLateFacilityClaims()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint cage = Box(new Vector3(3.5f, 4.5f, 3.5f));
            FixtureFootprint accessory = Box(new Vector3(0.8f, 1f, 0.8f));
            var trapRequests = new[]
            {
                new FixtureReservationRequest(
                    "Pest Control trap:cage",
                    "procedural-open-area",
                    cage,
                    Vector3.zero,
                    Quaternion.identity),
                new FixtureReservationRequest(
                    "Pest Control trap:lever",
                    "procedural-open-area",
                    accessory,
                    new Vector3(0f, 0f, 2.2f),
                    Quaternion.identity)
            };

            Assert(
                FixtureReservationRegistry.TryReserveGroup(trapRequests, out FixtureReservationGroup trapGroup, out _),
                "Pest trap compound reservation failed.");

            string[] lateFixtureLabels = { "CCTV camera 7", "Mainframe", "Stash" };
            for (int i = 0; i < lateFixtureLabels.Length; i++)
            {
                Assert(
                    !FixtureReservationRegistry.TryReserve(
                        lateFixtureLabels[i],
                        "late-facility-pass",
                        accessory,
                        new Vector3(0.25f, 0f, 0.25f),
                        Quaternion.identity,
                        out _,
                        out FixtureReservationConflict conflict),
                    lateFixtureLabels[i] + " overlapped the already reserved Pest trap.");
                Assert(
                    conflict.ExistingLabel == "Pest Control trap:cage",
                    lateFixtureLabels[i] + " did not report the trap claim as its blocker.");
            }

            Assert(FixtureReservationRegistry.Release(trapGroup), "Pest trap compound release failed.");
        }

        private static void NearestDistanceInfiniteWithNoReservations()
        {
            FixtureReservationRegistry.ResetRunState();
            Assert(
                float.IsPositiveInfinity(FixtureReservationRegistry.GetNearestReservationCenterDistance(new Vector3(10f, 0f, 10f))),
                "Empty registry did not report an infinite nearest distance.");
        }

        private static void NearestDistanceAtClaimIsZero()
        {
            FixtureReservationRegistry.ResetRunState();
            Assert(FixtureReservationRegistry.TryReserve("at-origin", Box(Vector3.one), Vector3.zero, Quaternion.identity, out _), "Reservation failed.");
            Assert(FixtureReservationRegistry.GetNearestReservationCenterDistance(new Vector3(0f, 10f, 0f)) == 0f,
                "A fixture above/below the query was confused with an empty registry.");
        }

        private static void NearestDistanceIsHorizontalOnly()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "tall-claim", footprint, new Vector3(0f, 12f, 0f), Quaternion.identity, out _),
                "Elevated reservation failed.");

            // 3-4-5 triangle in XZ; the 12 m vertical offset (plus the OBB's half-height climb)
            // must not contribute.
            float distance = FixtureReservationRegistry.GetNearestReservationCenterDistance(new Vector3(3f, 0f, 4f));
            Assert(Math.Abs(distance - 5f) < 0.0001f, $"Horizontal distance was {distance}, expected 5.");
        }

        private static void NearestDistancePicksClosestClaim()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "far-claim", footprint, new Vector3(40f, 0f, 0f), Quaternion.identity, out _),
                "Far reservation failed.");
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "near-claim", footprint, new Vector3(7f, 0f, 0f), Quaternion.identity, out _),
                "Near reservation failed.");

            float distance = FixtureReservationRegistry.GetNearestReservationCenterDistance(Vector3.zero);
            Assert(Math.Abs(distance - 7f) < 0.0001f, $"Nearest distance was {distance}, expected 7.");
        }

        private static void NearestDistanceStraddlesSeparationThreshold()
        {
            // Mirrors InteriorPlacementRequest.DefaultMinSeparationFromOtherFixturesMeters,
            // which cannot compile into this harness because the request type references DunGen.
            const float defaultSeparation = 25f;

            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "spread-anchor", footprint, Vector3.zero, Quaternion.identity, out _),
                "Anchor reservation failed.");

            float inside = FixtureReservationRegistry.GetNearestReservationCenterDistance(new Vector3(24f, 0f, 0f));
            float outside = FixtureReservationRegistry.GetNearestReservationCenterDistance(new Vector3(26f, 0f, 0f));
            Assert(inside > 0f && inside < defaultSeparation, "A candidate 24 m out did not read as inside the separation radius.");
            Assert(outside >= defaultSeparation, "A candidate 26 m out did not read as outside the separation radius.");
        }

        private static void NearestDistanceTracksRelease()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "released-claim",
                    "source",
                    footprint,
                    new Vector3(6f, 0f, 0f),
                    Quaternion.identity,
                    out FixtureReservationHandle handle,
                    out _),
                "Reservation before release failed.");
            Assert(
                FixtureReservationRegistry.GetNearestReservationCenterDistance(Vector3.zero) > 0f,
                "Live reservation was invisible to the nearest-distance query.");
            Assert(FixtureReservationRegistry.Release(handle), "Release failed.");
            Assert(
                float.IsPositiveInfinity(FixtureReservationRegistry.GetNearestReservationCenterDistance(Vector3.zero)),
                "Released reservation still contributed to the nearest distance.");
        }

        private static void DoorwayOverloadKeepsBoundsHallwayVerdict()
        {
            // A 20 x 4 corridor fails the bounds rule in both overloads regardless of doorways.
            var corridor = new Bounds(Vector3.zero, new Vector3(20f, 4f, 4f));
            Assert(
                TileShapeClassifier.LooksHallwayLike(corridor, 80f, true),
                "Bounds rule stopped flagging a long thin corridor.");
            Assert(
                TileShapeClassifier.LooksHallwayLike(corridor, 80f, true, 2),
                "Doorway overload lost the bounds hallway verdict.");
        }

        private static void DoorwayOverloadFlagsSquareJunction()
        {
            // 8 x 8 AABB, 64 m2: a room to the bounds rule at any doorway count. Three used
            // doorways under 70 m2 is the corridor-junction signature the overload adds.
            var junction = new Bounds(Vector3.zero, new Vector3(8f, 4f, 8f));
            Assert(
                !TileShapeClassifier.LooksHallwayLike(junction, 64f, true),
                "Bounds rule started flagging a square tile.");
            Assert(
                !TileShapeClassifier.LooksHallwayLike(junction, 64f, true, 2),
                "Two-door square tile read as a junction.");
            Assert(
                TileShapeClassifier.LooksHallwayLike(junction, 64f, true, 3),
                "Three-door 64 m2 tile did not read as a junction.");
            Assert(
                TileShapeClassifier.LooksHallwayLike(junction, 64f, false, 4),
                "Junction verdict did not survive the relaxed tier.");
        }

        private static void DoorwayOverloadSparesLargeThreeDoorRoom()
        {
            // 10 x 10 AABB, 100 m2: genuine rooms with three doors are usually this large, so
            // the junction rule must not fire above its 70 m2 cap.
            var room = new Bounds(Vector3.zero, new Vector3(10f, 4f, 10f));
            Assert(
                !TileShapeClassifier.LooksHallwayLike(room, 100f, true, 3),
                "Large three-door room read as a junction.");
        }

        private static readonly string[] RubberRoomsTileSet =
        {
            "RubberRoomLarge(Clone)",
            "RubberTiniestRoom(Clone)",
            "MorgueRoom(Clone)",
            "HallwayTile(Clone)",
        };

        private static void RubberRoomsPaddedCellsNeverCandidates()
        {
            string[] eligible = EligibleTiles("RubberRoomsFlow", RubberRoomsTileSet);
            Assert(Array.IndexOf(eligible, "RubberRoomLarge(Clone)") < 0, "RubberRoomLarge stayed a candidate in RubberRoomsFlow.");
            Assert(Array.IndexOf(eligible, "RubberTiniestRoom(Clone)") < 0, "RubberTiniestRoom stayed a candidate in RubberRoomsFlow.");
            Assert(eligible.Length == 2, "An ordinary Rubber Rooms tile was excluded along with the padded cells.");
        }

        private static void RubberTileNamesEligibleUnderOtherFlow()
        {
            string[] eligible = EligibleTiles("Level2Flow", RubberRoomsTileSet);
            Assert(eligible.Length == RubberRoomsTileSet.Length, "A Rubber-named tile was excluded outside RubberRoomsFlow.");
        }

        private static string[] EligibleTiles(string flowName, string[] tileNames)
        {
            return Array.FindAll(tileNames, name => !InteriorTileExclusionPolicy.IsExcluded(flowName, name));
        }

        private static void AuthoredRecordOnPaddedCellSkipped()
        {
            // Flow and tile names exactly as the authoring tool persists them in a record.
            Assert(
                InteriorTileExclusionPolicy.IsExcluded("RubberRoomsFlow", "RubberRoomLargeTransition(Clone)"),
                "An authored record on a padded cell would still resolve.");
            Assert(
                !InteriorTileExclusionPolicy.IsExcluded("RubberRoomsFlow", "MorgueTile(Clone)"),
                "An authored record on an ordinary Rubber Rooms tile was skipped.");
            Assert(
                !InteriorTileExclusionPolicy.IsExcluded(null, "RubberRoomLarge(Clone)"),
                "An authored record with no flow was treated as a padded cell.");
        }

        private static void ForeignPropClaimRejectsOverlappingPestSquare()
        {
            FixtureReservationRegistry.ResetRunState();
            // A Wesley trial prop as WesleyPropReservations claims it: an obstacle claim over its bounds.
            Assert(
                FixtureReservationRegistry.TryReserveObstacle(
                    "wesley-trial:HangingCross#1",
                    "wesley-trial",
                    Box(new Vector3(1.2f, 2.5f, 1.2f)),
                    new Vector3(1f, 0f, 1f),
                    Quaternion.identity,
                    out _,
                    out _),
                "The prop claim was rejected on an empty registry.");

            // Same shape as PestControlTrapPlacer.CreateTrapFootprint: a 6 m square,
            // TrapVolumeHeightMeters (3.5) tall, bottom-anchored, 0.5 m / 1.0 m padding.
            var trap = new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(6f, 3.5f, 6f),
                0f,
                0f,
                0.5f,
                1.0f);
            Assert(
                FixtureReservationRegistry.TryGetConflict(trap, Vector3.zero, Quaternion.identity, out FixtureReservationConflict conflict),
                "A pest square over the prop was not rejected.");
            Assert(conflict.ExistingSource == "wesley-trial", "The conflict did not name the prop's source.");
            Assert(
                !FixtureReservationRegistry.TryGetConflict(trap, new Vector3(12f, 0f, 0f), Quaternion.identity, out _),
                "A pest square 12 m away was rejected.");
        }

        private static void ObstacleClaimBlocksOverlapButNotSeparation()
        {
            FixtureReservationRegistry.ResetRunState();
            Assert(
                FixtureReservationRegistry.TryReserve("fixture", Box(Vector3.one), new Vector3(40f, 0f, 0f), Quaternion.identity, out _),
                "The fixture reservation failed.");
            Assert(
                FixtureReservationRegistry.TryReserveObstacle(
                    "wesley-trial:HangingCross#1",
                    "wesley-trial",
                    Box(new Vector3(1.2f, 2.5f, 1.2f)),
                    new Vector3(3f, 0f, 0f),
                    Quaternion.identity,
                    out FixtureReservationHandle obstacle,
                    out _),
                "The obstacle claim was rejected away from the fixture.");

            float nearest = FixtureReservationRegistry.GetNearestReservationCenterDistance(Vector3.zero);
            Assert(Math.Abs(nearest - 40f) < 0.0001f, $"Nearest distance was {nearest}, expected 40: the obstacle counted toward separation.");
            Assert(
                FixtureReservationRegistry.TryGetConflict(Box(Vector3.one), new Vector3(3f, 0f, 0f), Quaternion.identity, out FixtureReservationConflict conflict),
                "A box over the obstacle was not rejected.");
            Assert(conflict.ExistingSource == "wesley-trial", "The conflict did not name the obstacle's source.");

            Assert(FixtureReservationRegistry.Release(obstacle), "Releasing the obstacle failed.");
            Assert(
                !FixtureReservationRegistry.TryGetConflict(Box(Vector3.one), new Vector3(3f, 0f, 0f), Quaternion.identity, out _),
                "The released obstacle still blocked overlap.");

            FixtureReservationRegistry.ResetRunState();
            Assert(
                FixtureReservationRegistry.TryReserveObstacle(
                    "wesley-trial:HangingCross#1",
                    "wesley-trial",
                    Box(new Vector3(1.2f, 2.5f, 1.2f)),
                    new Vector3(3f, 0f, 0f),
                    Quaternion.identity,
                    out _,
                    out _),
                "The obstacle claim was rejected on an empty registry.");
            Assert(
                float.IsPositiveInfinity(FixtureReservationRegistry.GetNearestReservationCenterDistance(Vector3.zero)),
                "With only an obstacle live, the nearest distance was not infinite.");
        }

        private static void ResetClearsReservations()
        {
            FixtureReservationRegistry.ResetRunState();
            FixtureFootprint footprint = Box(Vector3.one);
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "before-reset",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out _),
                "Reservation before reset failed.");
            FixtureReservationRegistry.ResetRunState();
            Assert(
                FixtureReservationRegistry.TryReserve(
                    "after-reset",
                    footprint,
                    Vector3.zero,
                    Quaternion.identity,
                    out _),
                "Reset left a stale reservation behind.");
        }

        private static FixtureReservationObb Obb(Vector3 position, Quaternion rotation)
        {
            return FixtureReservationRegistry.CreateObb(Box(Vector3.one), position, rotation);
        }

        private static FixtureFootprint Box(Vector3 size, float bottomOffset = 0f)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                size,
                0f,
                bottomOffset,
                0.35f,
                0.2f);
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"PASS: {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
            }
        }
    }
}
