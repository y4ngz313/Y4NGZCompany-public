using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    // One bit per placement check. Declared in evaluation order: the validator
    // runs checks cheapest-first and returns at the first failure, so a
    // rejected candidate carries exactly one Failed bit and the flags also
    // record how far validation got before it stopped.
    [Flags]
    internal enum PlacementCheck
    {
        None = 0,
        Tile = 1 << 0,
        Request = 1 << 1,
        DifferentRoom = 1 << 2,
        RoomBounds = 1 << 3,
        Facing = 1 << 4,
        DoorwayBlocking = 1 << 5,
        EntranceRoom = 1 << 6,
        EntranceDistance = 1 << 7,
        ReservationConflict = 1 << 8,
        FloorContact = 1 << 9,
        InteractionBounds = 1 << 10,
        WallContact = 1 << 11,
        FrontClearance = 1 << 12,
        BodyClearance = 1 << 13,
        CctvLineOfSight = 1 << 14,
        FloorSupport = 1 << 15,
        Reachability = 1 << 16,
        AuthoredFloorSnap = 1 << 17,
        AuthoredRoomBounds = 1 << 18,
        AuthoredBodyClearance = 1 << 19,
        StructuralWallPatch = 1 << 20,
        DoorwayApproachPath = 1 << 21,
        FreeStandingClearance = 1 << 22,
        PlayerRoute = 1 << 23,
    }

    // Outcome of one validator pass. Pass/fail is read from the flags, never
    // from the reason text. Full descriptive reasons are carried only when the
    // caller asked for them (detailed reject logging, or the authored-relaxed
    // profile); otherwise the reason list is rendered on demand from the flags
    // so the common path allocates nothing.
    internal readonly struct PlacementValidationResult
    {
        // Rendering/attribution order. Keep in sync with the validator.
        private static readonly PlacementCheck[] Order =
        {
            PlacementCheck.Tile,
            PlacementCheck.Request,
            PlacementCheck.DifferentRoom,
            PlacementCheck.RoomBounds,
            PlacementCheck.Facing,
            PlacementCheck.DoorwayBlocking,
            PlacementCheck.EntranceRoom,
            PlacementCheck.EntranceDistance,
            PlacementCheck.ReservationConflict,
            PlacementCheck.FloorContact,
            PlacementCheck.InteractionBounds,
            PlacementCheck.WallContact,
            PlacementCheck.StructuralWallPatch,
            PlacementCheck.FrontClearance,
            PlacementCheck.BodyClearance,
            PlacementCheck.FreeStandingClearance,
            PlacementCheck.CctvLineOfSight,
            PlacementCheck.FloorSupport,
            PlacementCheck.Reachability,
            PlacementCheck.DoorwayApproachPath,
            PlacementCheck.AuthoredFloorSnap,
            PlacementCheck.AuthoredRoomBounds,
            PlacementCheck.AuthoredBodyClearance,
            PlacementCheck.PlayerRoute,
        };

        // Preformatted so reject attribution never builds a string. The token
        // before the first space is what RejectSummary buckets on, so these
        // match the prefixes the descriptive reasons use.
        private static readonly string[] FailNames =
        {
            "tile=null",
            "request=null",
            "different-room-fail",
            "room-bounds-fail",
            "facing-fail",
            "doorway-blocking-fail",
            "entrance-room-fail",
            "entrance-distance-provisional-fail",
            "reservation-conflict-fail",
            "floor-contact-fail",
            "interaction-bounds-fail",
            "wall-contact-fail",
            "structural-wall-patch-fail",
            "front-clearance-fail",
            "body-clearance-fail",
            "free-standing-clearance-fail",
            "cctv-los-fail",
            "floor-support-fail",
            "reachability-fail",
            "doorway-approach-path-fail",
            "authored-floor-snap-fail",
            "authored-room-bounds-fail",
            "authored-body-clearance-fail",
            "no-player-route",
        };

        private static readonly string[] OkNames =
        {
            "tile-ok",
            "request-ok",
            "different-room-ok",
            "room-bounds-ok",
            "facing-ok",
            "doorway-blocking-ok",
            "entrance-room-ok",
            "entrance-distance-provisional-ok",
            "reservation-conflict-ok",
            "floor-contact-ok",
            "interaction-bounds-ok",
            "wall-contact-ok",
            "structural-wall-patch-ok",
            "front-clearance-ok",
            "body-clearance-ok",
            "free-standing-clearance-ok",
            "cctv-los-ok",
            "floor-support-ok",
            "reachability-ok",
            "doorway-approach-path-ok",
            "authored-floor-snap-ok",
            "authored-room-bounds-ok",
            "authored-body-clearance-ok",
            "player-route-ok",
        };

        private static readonly string[] SkippedNames =
        {
            "tile-skipped",
            "request-skipped",
            "different-room-skipped",
            "room-bounds-skipped",
            "facing-skipped",
            "doorway-blocking-skipped",
            "entrance-room-skipped",
            "entrance-distance-provisional-skipped",
            "reservation-conflict-skipped",
            "floor-contact-skipped",
            "interaction-bounds-skipped",
            "wall-contact-skipped",
            "structural-wall-patch-skipped",
            "front-clearance-skipped",
            "body-clearance-skipped",
            "free-standing-clearance-skipped",
            "cctv-los-skipped",
            "floor-support-skipped",
            "reachability-skipped",
            "doorway-approach-path-skipped",
            "authored-floor-snap-skipped",
            "authored-room-bounds-skipped",
            "authored-body-clearance-skipped",
            "player-route-skipped",
        };

        internal readonly PlacementCheck Evaluated;
        internal readonly PlacementCheck Failed;
        internal readonly PlacementCheck Skipped;
        private readonly List<string> _detailReasons;

        internal PlacementValidationResult(
            PlacementCheck evaluated,
            PlacementCheck failed,
            PlacementCheck skipped,
            List<string> detailReasons)
        {
            Evaluated = evaluated;
            Failed = failed;
            Skipped = skipped;
            _detailReasons = detailReasons;
        }

        internal bool Passed => Failed == PlacementCheck.None;

        // Descriptive strings when the validator built them, otherwise a
        // compact flag rendering. Only materialize this for a placement that
        // is actually logged — never once per candidate.
        internal IReadOnlyList<string> Reasons => _detailReasons ?? BuildCompactReasons();

        // Allocation-free reject attribution. Early-out guarantees this is the
        // check that actually stopped validation.
        internal string PrimaryFailureName()
        {
            if (Failed == PlacementCheck.None)
                return "none";

            for (int i = 0; i < Order.Length; i++)
            {
                if ((Failed & Order[i]) != 0)
                    return FailNames[i];
            }
            return "unknown";
        }

        private IReadOnlyList<string> BuildCompactReasons()
        {
            var compact = new List<string>(12);
            for (int i = 0; i < Order.Length; i++)
            {
                PlacementCheck check = Order[i];
                if ((Failed & check) != 0)
                    compact.Add(FailNames[i]);
                else if ((Evaluated & check) != 0)
                    compact.Add(OkNames[i]);
                else if ((Skipped & check) != 0)
                    compact.Add(SkippedNames[i]);
            }
            return compact;
        }
    }
}
