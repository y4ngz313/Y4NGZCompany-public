using System;
using Y4NGZCompany.Facility.Interior.Placement;
using UnityEngine;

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

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
