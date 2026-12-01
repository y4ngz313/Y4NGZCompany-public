using System;
using System.IO;
using UnityEngine;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// Regression checks for First Person View stand-down posture rules, container-level
/// camera stabilizer math, and bounded camera trace persistence across round boundaries.
/// Compiled directly from production source.
/// </summary>
internal static class FpvAndStabilizerChecks
{
    private const float Tolerance = 0.0001f;

    internal static void Run()
    {
        SamePostureSeatPreservesShiftState();
        CrouchedEntryForcedStandAllowsShiftReset();
        ExitFramePostureChangeTriggersOneExitReset();
        RepeatedSeatsDoNotLeakPostureState();
        ResetClearsMidSeatStateOnDisconnect();
        ContainerHoldKeepsChildLocalPositionPristine();
        CrouchedEntryContainerHoldAvoidsNegativeHeightBake();
        CameraTracePreservesMoonRoundAcrossShipLeaveAndRotatesOnNewSession();
        Console.WriteLine("FPV stand-down, camera stabilizer and trace writer checks passed.");
    }

    private static void SamePostureSeatPreservesShiftState()
    {
        var policy = new FirstPersonViewStandDownPolicy();

        // Unseated normal gameplay never blocks FPV resets.
        Check(policy.ShouldAllowShiftReset(owned: false, currentCrouching: false, seatReportedEntryCrouching: null),
            "Unseated gameplay must allow FPV ShiftState.Reset().");

        // Enter standing, stay standing, exit standing.
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: false,
            out bool transitioned, out bool needsExitReset);
        Check(transitioned && policy.StandDownActive && !needsExitReset,
            "Entering a standing seat must activate stand-down without an exit reset.");

        Check(!policy.ShouldAllowShiftReset(owned: true, currentCrouching: false, seatReportedEntryCrouching: false),
            "Same-posture standing seat must skip FPV ShiftState.Reset() to preserve pre-seat shift.");

        policy.Observe(owned: false, currentCrouching: false, seatReportedEntryCrouching: null,
            out transitioned, out needsExitReset);
        Check(transitioned && !policy.StandDownActive && !needsExitReset,
            "Leaving a same-posture standing seat must not force a ShiftState.Reset().");
    }

    private static void CrouchedEntryForcedStandAllowsShiftReset()
    {
        var policy = new FirstPersonViewStandDownPolicy();

        // Player enters Mainframe crouched (entryCrouching=true), then Crouch(false) stands them up (currentCrouching=false).
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: true,
            out bool transitioned, out bool needsExitReset);
        Check(transitioned && policy.EntryCrouching && !needsExitReset,
            "Stand-down begin must record pre-seat crouched posture.");

        Check(policy.ShouldAllowShiftReset(owned: true, currentCrouching: false, seatReportedEntryCrouching: true),
            "Posture change from crouched to standing must allow FPV ShiftState.Reset() while seated.");

        // Exit standing: ShiftState.Reset() already ran while seated, so no duplicate exit invoke is needed.
        policy.Observe(owned: false, currentCrouching: false, seatReportedEntryCrouching: null,
            out transitioned, out needsExitReset);
        Check(transitioned && !policy.StandDownActive && !needsExitReset,
            "Exit after an already-reset posture change must not trigger a duplicate exit reset.");
    }

    private static void ExitFramePostureChangeTriggersOneExitReset()
    {
        var policy = new FirstPersonViewStandDownPolicy();

        // Enter standing, stay standing while seated (all resets skipped).
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: false,
            out _, out _);
        Check(!policy.ShouldAllowShiftReset(owned: true, currentCrouching: false, seatReportedEntryCrouching: false),
            "Standing seat with unchanged posture must skip ShiftState.Reset().");

        // Posture differs right as stand-down ends.
        policy.Observe(owned: false, currentCrouching: true, seatReportedEntryCrouching: null,
            out bool transitioned, out bool needsExitReset);
        Check(transitioned && needsExitReset,
            "Stand-down end with changed crouch posture and no prior reset must request one exit ShiftState.Reset().");

        // Next unseated frame does not re-trigger exit reset.
        policy.Observe(owned: false, currentCrouching: true, seatReportedEntryCrouching: null,
            out transitioned, out needsExitReset);
        Check(!transitioned && !needsExitReset,
            "Subsequent unseated frames must not re-trigger the one-shot exit reset.");
    }

    private static void RepeatedSeatsDoNotLeakPostureState()
    {
        var policy = new FirstPersonViewStandDownPolicy();

        // Seat 1: crouched -> standing.
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: true, out _, out _);
        Check(policy.ShouldAllowShiftReset(owned: true, currentCrouching: false, seatReportedEntryCrouching: true),
            "Seat 1 posture change must allow ShiftState.Reset().");
        policy.Observe(owned: false, currentCrouching: false, seatReportedEntryCrouching: null, out _, out _);

        // Seat 2: standing -> standing must skip reset cleanly again.
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: false, out _, out _);
        Check(!policy.ShouldAllowShiftReset(owned: true, currentCrouching: false, seatReportedEntryCrouching: false),
            "Seat 2 same-posture standing seat must skip ShiftState.Reset() with no leaked state from Seat 1.");
    }

    private static void ResetClearsMidSeatStateOnDisconnect()
    {
        var policy = new FirstPersonViewStandDownPolicy();

        // Disconnect while seated crouched -> standing.
        policy.Observe(owned: true, currentCrouching: false, seatReportedEntryCrouching: true, out _, out _);
        Check(policy.StandDownActive && policy.EntryCrouching,
            "Policy must track active crouched seat before disconnect.");

        policy.Reset();
        Check(!policy.StandDownActive && !policy.EntryCrouching,
            "Reset() on disconnect/round-reset must clear active stand-down and entry crouch state.");

        // Next lobby starts clean with no spurious exit reset.
        policy.Observe(owned: false, currentCrouching: false, seatReportedEntryCrouching: null,
            out bool transitioned, out bool needsExitReset);
        Check(!transitioned && !needsExitReset,
            "Post-reset unseated frames in the next lobby must not report a stale transition or exit reset.");
    }

    private static void ContainerHoldKeepsChildLocalPositionPristine()
    {
        Vector3 currentContainer = new Vector3(10.0f, 3.78f, -12.5f);
        Vector3 targetContainer = new Vector3(10.12f, 3.80f, -12.45f);
        Vector3 pristineChildLocal = Vector3.zero;

        Vector3 newContainer = CctvCameraStabilizerMath.ApplyContainerHold(
            currentContainer,
            targetContainer,
            pristineChildLocal,
            out Vector3 resultingChildLocal);

        Check(Vector3.Distance(newContainer, targetContainer) < Tolerance,
            $"Container hold must land container at target {targetContainer}, got {newContainer}.");
        Check(Vector3.Distance(resultingChildLocal, Vector3.zero) < Tolerance,
            $"Container hold must keep pristine gameplayCamera.localPosition at zero, got {resultingChildLocal}.");

        // Non-zero child localPosition (e.g. FPV forward shift) must also pass through untouched.
        Vector3 fpvShift = new Vector3(0f, -0.02f, 0.14f);
        CctvCameraStabilizerMath.ApplyContainerHold(
            currentContainer,
            targetContainer,
            fpvShift,
            out Vector3 preservedShift);
        Check(Vector3.Distance(preservedShift, fpvShift) < Tolerance,
            $"Container hold must never alter child localPosition {fpvShift}, got {preservedShift}.");
    }

    private static void CrouchedEntryContainerHoldAvoidsNegativeHeightBake()
    {
        // Standing container is 1.78m above player root; crouched baseline is 0.60m (-1.18m delta).
        Vector3 standingContainerWorld = new Vector3(2.0f, 1.78f, -4.0f);
        Vector3 crouchedTargetWorld = new Vector3(2.0f, 0.60f, -4.0f);

        Vector3 delta = CctvCameraStabilizerMath.ComputeContainerWorldDelta(
            standingContainerWorld,
            crouchedTargetWorld);
        Check(Math.Abs(delta.y - -1.18f) < Tolerance,
            $"Container delta for crouched entry must be -1.18m on Y, got {delta.y}.");

        Vector3 movedContainer = CctvCameraStabilizerMath.ApplyContainerHold(
            standingContainerWorld,
            crouchedTargetWorld,
            Vector3.zero,
            out Vector3 resultingCameraLocal);

        Check(Math.Abs(movedContainer.y - 0.60f) < Tolerance,
            $"Container must move to crouched world Y 0.60m, got {movedContainer.y}.");
        Check(Math.Abs(resultingCameraLocal.y) < Tolerance,
            $"gameplayCamera.localPosition.y must stay 0 (never bake -1.18m), got {resultingCameraLocal.y}.");
    }

    private static void CameraTracePreservesMoonRoundAcrossShipLeaveAndRotatesOnNewSession()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "cctv-trace-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string tracePath = Path.Combine(tempDir, "cctv-camera-trace.csv");
            var writer = new CctvCameraTraceWriter(tracePath, "frame,tag", maxRowsPerRound: 3, maxRowsPerFile: 5);

            // Round 1 on moon: fill per-round cap of 3 rows; 4th row must be rejected until round ends.
            Check(writer.TryBufferRow("1,moon1-a"), "Round 1 row 1 must buffer.");
            Check(writer.TryBufferRow("2,moon1-b"), "Round 1 row 2 must buffer.");
            Check(writer.TryBufferRow("3,moon1-c"), "Round 1 row 3 must buffer.");
            Check(!writer.TryBufferRow("4,moon1-overflow"), "Round 1 row above cap must be rejected.");
            Check(writer.Flush(out bool startedNew) && startedNew, "First flush must create the session CSV.");

            // Leaving the moon (EndRound) followed by orbit rows must APPEND and NEVER wipe Round 1's rows.
            writer.EndRound();
            Check(writer.TryBufferRow("5,orbit-a"), "Post-leave orbit row must be accepted after EndRound().");
            Check(writer.Flush(out startedNew) && !startedNew, "Orbit flush after EndRound() must append, not overwrite.");

            string[] afterOrbit = File.ReadAllLines(tracePath);
            Check(afterOrbit.Length == 5
                && afterOrbit[0] == "frame,tag"
                && afterOrbit[1] == "1,moon1-a"
                && afterOrbit[3] == "3,moon1-c"
                && afterOrbit[4] == "5,orbit-a",
                $"EndRound() must preserve moon rows when orbit rows follow, got {afterOrbit.Length} lines.");

            // Disconnect (EndSession) must leave the completed session file intact on disk until a new session writes.
            writer.EndSession();
            Check(File.Exists(tracePath) && !File.Exists(writer.PrevFilePath),
                "EndSession() must leave the session trace intact without premature rotation.");

            // A new lobby session writing rows rotates the previous session to .prev.csv and starts a clean file.
            Check(writer.TryBufferRow("10,session2-a"), "New session row must buffer.");
            Check(writer.Flush(out startedNew) && startedNew, "New session first flush must rotate and start a fresh CSV.");
            Check(File.Exists(writer.PrevFilePath), "Previous session trace must be preserved in .prev.csv.");

            string[] prevLines = File.ReadAllLines(writer.PrevFilePath);
            string[] newLines = File.ReadAllLines(tracePath);
            Check(prevLines.Length == 5 && prevLines[1] == "1,moon1-a",
                "Rotated .prev.csv must still hold the previous session's moon trace.");
            Check(newLines.Length == 2 && newLines[0] == "frame,tag" && newLines[1] == "10,session2-a",
                "Fresh session CSV must contain header and new session row.");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
