using System;
using LethalCCTV.Api;

// #1525 S7b: the production ship hull feed decisions, without Unity: when a feed may join the station
// and the security registry, the order it leaves them in, the reserved camera index and caption location.
internal static class ShipCameraFeedChecks
{
    internal static void Run()
    {
        CheckAttach("[S7b-C1] UNPURCHASED_NEVER_REGISTERS",
            new ShipCameraFeedState(purchased: false, stationRound: true, gateOpen: true, inAssignment: false, inRegistry: false));

        CheckAttach("[S7b-C2] GATE_CLOSED_WAITS",
            new ShipCameraFeedState(purchased: true, stationRound: true, gateOpen: false, inAssignment: false, inRegistry: false));

        CheckAttach("[S7b-C3] NO_STATION_ROUND_WAITS",
            new ShipCameraFeedState(purchased: true, stationRound: false, gateOpen: true, inAssignment: false, inRegistry: false));

        CheckAttach("[S7b-C4] OPEN_REGISTERS_FEED_THEN_DETECTION",
            new ShipCameraFeedState(purchased: true, stationRound: true, gateOpen: true, inAssignment: false, inRegistry: false),
            ShipCameraFeedStep.RegisterFeed, ShipCameraFeedStep.RegisterDetection);

        CheckAttach("[S7b-C5] ALREADY_HELD_DOES_NOTHING",
            new ShipCameraFeedState(purchased: true, stationRound: true, gateOpen: true, inAssignment: true, inRegistry: true));

        CheckAttach("[S7b-C6] REGISTRY_REBUILT_REREGISTERS_DETECTION_ONLY",
            new ShipCameraFeedState(purchased: true, stationRound: true, gateOpen: true, inAssignment: true, inRegistry: false),
            ShipCameraFeedStep.RegisterDetection);

        CheckSteps("[S7b-C7] UNREGISTER_REMOVES_FEED_THEN_DETECTION_THEN_DESTROYS",
            ShipCameraFeedPolicy.Detach(inAssignment: true, inRegistry: true, holderAlive: true),
            ShipCameraFeedStep.RemoveFeed, ShipCameraFeedStep.RemoveDetection, ShipCameraFeedStep.DestroyHolder);

        CheckSteps("[S7b-C8] UNREGISTER_UNHELD_FEED_ONLY_DESTROYS",
            ShipCameraFeedPolicy.Detach(inAssignment: false, inRegistry: false, holderAlive: true),
            ShipCameraFeedStep.DestroyHolder);

        CheckSteps("[S7b-C9] PRUNED_DEAD_HOLDER_LEAVES_BOTH_LISTS",
            ShipCameraFeedPolicy.Detach(inAssignment: true, inRegistry: true, holderAlive: false),
            ShipCameraFeedStep.RemoveFeed, ShipCameraFeedStep.RemoveDetection);

        CheckReservedIndices("[S7b-C10] INDEX_IN_RESERVED_NEGATIVE_RANGE");
        CheckIndexProbe("[S7b-C11] DUPLICATE_LABEL_PROBES_A_FREE_INDEX");
        CheckCaptionLocation("[S7b-C12] HULL_CAPTION_IS_EXTERIOR");
        CheckDroneCaption("[S7b-C13] DRONE_CAPTION_SUFFIX_FOLLOWS_TILE");

        Console.WriteLine("Ship hull feed checks passed.");
    }

    private static void CheckAttach(string row, ShipCameraFeedState state, params ShipCameraFeedStep[] expected)
    {
        CheckSteps(row, ShipCameraFeedPolicy.Attach(in state), expected);
    }

    private static void CheckSteps(string row, ShipCameraFeedSteps actual, params ShipCameraFeedStep[] expected)
    {
        bool match = actual.Count == expected.Length;
        for (int i = 0; match && i < expected.Length; i++)
            match = actual[i] == expected[i];
        if (!match)
            throw new InvalidOperationException(
                $"Ship hull feeds (#1525) {row}: expected [{string.Join(", ", expected)}]; actual [{Describe(actual)}].");

        Console.WriteLine("PASS ship hull feeds: " + row);
    }

    private static void CheckReservedIndices(string row)
    {
        // Dungeon cameras take 0..N-1 and support/manual cameras max + 1, so any index at or above zero
        // could collide; the reserved range sits wholly below, clear of the spotting HUD's int.MinValue.
        string[] labels = { null, "", " ", "SHIP DOOR", "SHIP REAR", "SHIP LEFT", "SHIP RIGHT", new string('Z', 400) };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = ShipCameraFeedPolicy.CameraIndexFor(labels[i], null);
            if (index > ShipCameraFeedPolicy.ReservedIndexCeiling || index < ShipCameraFeedPolicy.ReservedIndexFloor
                || index >= 0 || index == int.MinValue)
                throw new InvalidOperationException(
                    $"Ship hull feeds (#1525) {row}: label '{labels[i] ?? "<null>"}' got index {index}, outside " +
                    $"[{ShipCameraFeedPolicy.ReservedIndexFloor}, {ShipCameraFeedPolicy.ReservedIndexCeiling}].");
        }

        Console.WriteLine("PASS ship hull feeds: " + row);
    }

    private static void CheckIndexProbe(string row)
    {
        // A second root registered under a label a live feed already holds must not take its index
        // (the registry refuses a duplicate index, and index-keyed shutdowns would hit both feeds).
        int first = ShipCameraFeedPolicy.CameraIndexFor("SHIP DOOR", null);
        int second = ShipCameraFeedPolicy.CameraIndexFor("SHIP DOOR", index => index == first);
        if (second == first || second > ShipCameraFeedPolicy.ReservedIndexCeiling || second < ShipCameraFeedPolicy.ReservedIndexFloor)
            throw new InvalidOperationException(
                $"Ship hull feeds (#1525) {row}: probe from {first} returned {second}.");

        Console.WriteLine("PASS ship hull feeds: " + row);
    }

    private static void CheckCaptionLocation(string row)
    {
        string facility = ShipCameraFeedPolicy.CaptionLocationSuffix(false, false, false);
        string hull = ShipCameraFeedPolicy.CaptionLocationSuffix(true, false, false);
        if (facility != " / INTERIOR" || hull != " / EXTERIOR")
            throw new InvalidOperationException(
                $"Ship hull feeds (#1525) {row}: expected facility ' / INTERIOR', hull ' / EXTERIOR'; " +
                $"actual facility '{facility}', hull '{hull}'.");

        Console.WriteLine("PASS ship hull feeds: " + row);
    }

    private static void CheckDroneCaption(string row)
    {
        string hullDynamic = ShipCameraFeedPolicy.CaptionLocationSuffix(true, true, true);
        string droneKnown = ShipCameraFeedPolicy.CaptionLocationSuffix(false, true, true);
        string droneUnknown = ShipCameraFeedPolicy.CaptionLocationSuffix(false, true, false);
        if (hullDynamic != " / EXTERIOR" || droneKnown != " / INTERIOR" || droneUnknown != string.Empty)
            throw new InvalidOperationException(
                $"Drone caption (#1741) {row}: expected hull+dynamic ' / EXTERIOR', tile known ' / INTERIOR', " +
                $"tile unknown ''; actual '{hullDynamic}', '{droneKnown}', '{droneUnknown}'.");

        Console.WriteLine("PASS ship hull feeds: " + row);
    }

    private static string Describe(ShipCameraFeedSteps steps)
    {
        var names = new string[steps.Count];
        for (int i = 0; i < steps.Count; i++)
            names[i] = steps[i].ToString();
        return string.Join(", ", names);
    }
}
