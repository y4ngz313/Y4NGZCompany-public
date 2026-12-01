using System;
using Y4NGZCompany.Contracts._Shared;

internal static class ArrivalChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(ContractHudArrival.WipeSeconds == .30f && ContractHudArrival.HoldSeconds == .65f
            && ContractHudArrival.FlightSeconds == 1.2f,
            "arrival wipe, reading hold and unified flight retain their approved durations");
        // The live HUD stores this value: Begin precedes the vanilla wait, wipe,
        // hold and flight. Its docking transition alone opens the live body.
        ContractHudArrivalState arrival = default;
        arrival = arrival.Begin();
        bool faultActive = false;
        var side = new ContractHudSideSection();
        var belt = new ContractHudAlertContent();
        bool unavailableHidden = !ContractHudArrival.ContentVisible(arrival.IsSettled, faultActive)
            && !ContractHudArrival.ContentVisible(arrival.IsSettled, side.Reserved)
            && !ContractHudArrival.ContentVisible(arrival.IsSettled, belt.HasContent);

        // Row (b) comes before the general gate check. A fault starts, an
        // already-seen OPTIONAL row revises and an alert source appears in flight.
        faultActive = true;
        var sideRow = new MoonContractObjective("Find the trial cache", 0, 1, key: "trial.cache");
        side.Observe(SideObjectivePhase.Progress, ContractHudSideKind.Optional, "TRIAL", sideRow, 0f);
        belt.Set(new[] { new ContractHudAlertSegment { Text = "SHIP INBOUND", Key = "ship" } }, "#FFCC00", "#FF2020");
        bool flightHidden = !ContractHudArrival.ContentVisible(arrival.IsSettled, faultActive)
            && !ContractHudArrival.ContentVisible(arrival.IsSettled, side.Reserved)
            && !ContractHudArrival.ContentVisible(arrival.IsSettled, belt.HasContent);
        arrival = arrival.Dock();
        check(unavailableHidden && flightHidden
            && ContractHudArrival.ContentVisible(arrival.IsSettled, faultActive)
            && ContractHudArrival.ContentVisible(arrival.IsSettled, side.Reserved)
            && ContractHudArrival.ContentVisible(arrival.IsSettled, belt.HasContent),
            "arrival row (b): midflight fault and OPTIONAL revision wait for docking; belt starts there");

        // A genuinely new host reveal stays deferred until the main arrival
        // coroutine releases the section; a previously revealed row need not wait.
        var reveal = new ContractHudSideRevealPolicy();
        var unseen = new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial,
            "trial", "cache", 0, 1, completed: false, rewardClaimed: false, revealed: false);
        reveal.Observe(unseen, SideObjectivePhase.Hidden);
        bool revealPending = reveal.Observe(unseen.WithRevealed(true), SideObjectivePhase.Progress);
        check(revealPending && !ContractHudArrival.ContentVisible(arrival.IsSettled, side.Reserved && !revealPending)
            && ContractHudArrival.ContentVisible(arrival.IsSettled, side.Reserved),
            "arrival newly revealed OPTIONAL waits for its deferred S3 opening");

        // ShowContract, Hide and the intro all call this production Begin transition.
        // Its input here was settled just as a live or sections-only card is.
        arrival = arrival.Begin();
        check(!arrival.IsSettled && !ContractHudArrival.ContentVisible(arrival.IsSettled, faultActive),
            "arrival second show resets settled content before the next wipe");
        arrival = arrival.Dock();
        check(arrival.IsSettled && ContractHudArrival.ContentVisible(arrival.IsSettled),
            "arrival body becomes eligible at docking; settled cards stay visible");
        var completed = new MoonContractObjective("Collect", 1, 1, key: "done");
        var pending = new MoonContractObjective("Recover the long objective", 0, 1, key: "pending");
        var selected = ContractHudObjectivePresentation.Select(new[] { completed, pending });
        check(selected.HasValue && selected.Value.SignatureKey == "pending",
            "arrival measures the first pending action rather than a completed row");

        // Represent the live TMP measurement at the docked width less 2*20 units of body width. The
        // production height policy is the very same one used by ResizeLiveCard and arrival.
        const float measuredBodyHeight = 221f;
        float dockedHeight = ContractHudArrival.DockedHeight(measuredBodyHeight, 112f,
            16f, 40f, 12f, 14f, 68f);
        check(dockedHeight == 371f && dockedHeight > ContractHudArrival.IntroHeight,
            "arrival docked first-objective height must follow measured TMP content (not 190)");
        float shortHeight = ContractHudArrival.DockedHeight(12f, 112f,
            16f, 40f, 12f, 14f, 0f);
        check(shortHeight == 112f && dockedHeight > shortHeight,
            "short objectives keep compact minimum while long rows expand the docked card");

        // The first objective's 303-unit base is measured once. Power can arrive and clear
        // between flight frames; the landing target must follow current sections, not the
        // empty TMP body or a snapshot taken before the wipe.
        float measuredBase = ContractHudArrival.DockedHeight(measuredBodyHeight, 112f,
            16f, 40f, 12f, 14f, 0f);
        float powerArrived = ContractHudArrival.ArrivalDestinationHeight(measuredBase, 68f);
        float powerCleared = ContractHudArrival.ArrivalDestinationHeight(measuredBase, 0f);
        check(measuredBase == 303f && powerArrived == 371f && powerCleared == 303f,
            "arrival power row must add and remove 68 without losing the measured first objective");
        float sideRevealed = ContractHudArrival.ArrivalDestinationHeight(measuredBase, 48f);
        check(sideRevealed == 351f && sideRevealed - 48f - 82f == measuredBodyHeight,
            "arrival section changes must preserve first-objective clearance when SIDE becomes visible");

        // The flight lands on the width rule's answer for the first pending row, not a fixed 500. The row is
        // measured as CardWidthChecks does, 13.2 units per character at its size 22 (TMP's preferred width stands in
        // there), behind its 32-unit marker indent, with the 20-unit side padding the heights above use.
        float rowExtent = ContractHudCardStackComposer.LineExtent(ContractHudStackLine.Main,
            "Recover the long objective".Length * 13.2f);
        float dockedWidth = ContractHudCardWidth.Compute(rowExtent,
            ContractHudCardMetrics.For(ContractCardPresentation.Framed).SidePadding, 0f, rebound: true);
        check(dockedWidth == 440f && dockedWidth != ContractHudArrival.IntroWidth,
            "#1684 arrival docks at the measured row's content-fit width (32 + 26 x 13.2 + 2 x 20 -> 440), not the intro's");
        var start = new ContractHudArrivalGeometry(-900f, -520f, ContractHudArrival.IntroScale,
            ContractHudArrival.IntroWidth, ContractHudArrival.IntroHeight, 1f);
        var end = new ContractHudArrivalGeometry(-24f, -73f, .75f, dockedWidth, dockedHeight, 0f);
        foreach (float seconds in new[] { 0f, .3f, .6f, .9f, 1.2f, 2f })
        {
            float u = Math.Max(0f, Math.Min(1f, seconds / 1.2f));
            float t = u * u * (3f - 2f * u);
            ContractHudArrivalGeometry frame = ContractHudArrival.Flight(in start, in end, seconds);
            bool allChannels = Close(frame.X, start.X + (end.X - start.X) * t)
                && Close(frame.Y, start.Y + (end.Y - start.Y) * t)
                && Close(frame.Scale, start.Scale + (end.Scale - start.Scale) * t)
                && Close(frame.Width, start.Width + (end.Width - start.Width) * t)
                && Close(frame.Height, start.Height + (dockedHeight - start.Height) * t)
                && Close(frame.HeaderPose, 1f - t);
            check(allChannels, "arrival flight must use one smoothstep t for position, scale, width, measured height and header pose at " + seconds + "s");
        }
        var beforePower = new ContractHudArrivalGeometry(-24f, -73f, .75f, dockedWidth, measuredBase, 0f);
        var withPower = new ContractHudArrivalGeometry(-24f, -73f, .75f, dockedWidth, powerArrived, 0f);
        var powerGone = new ContractHudArrivalGeometry(-24f, -73f, .75f, dockedWidth, powerCleared, 0f);
        ContractHudArrivalGeometry earlier = ContractHudArrival.Flight(in start, in beforePower, .3f);
        ContractHudArrivalGeometry changed = ContractHudArrival.Flight(in start, in withPower, .6f);
        ContractHudArrivalGeometry landed = ContractHudArrival.Flight(in start, in powerGone, 1.2f);
        check(Close(earlier.Height, 207.65625f) && Close(changed.Height, 280.5f),
            "arrival flight follows current power-row height from the same measured objective base");
        check(Close(landed.Height, 303f) && Close(landed.Height - 82f, measuredBodyHeight),
            "arrival landing after power clears must not retain a stale section height or clip the objective");
        ContractHudArrivalGeometry docked = ContractHudArrival.Flight(in start, in end, 1.2f);
        check(Close(docked.Width, dockedWidth) && Close(docked.Height, 371f) && Close(docked.HeaderPose, 0f),
            "arrival endpoint must be the computed docked width, measured first-objective height and compact header");
    }

    private static bool Close(float actual, float expected) => Math.Abs(actual - expected) < .0001f;
}
