using System;
using Y4NGZCompany.Escalations.Bundy;
using Y4NGZCompany.Escalations.Bundy.AI;
using static TestRun;

class Program
{
    static void Check(bool condition, string label) => Assert(condition, label);

    // A vanilla steel door as the shape test measures it: one leaf turning 99.9 degrees about a vertical hinge at
    // its edge with the lock on it; its renderer box is 1.513 m across, the pivot 0.007 m in from the hinge face
    // and inside the leaf's thickness.
    static BundyDoorLeafShape SteelDoor() => new BundyDoorLeafShape
    {
        HasDoorTrigger = true,
        LeafClipCount = 2,
        LockHasSolid = true,
        LockHasInteractTrigger = true,
        LockHasObstacle = true,
        OpenPoseCount = 1,
        MoverCount = 1,
        LockOnLeaf = true,
        RotationDegrees = 99.9f,
        LeafWidth = 1.513f,
        PivotToWidthFace = 0.007f,
        HingeThroughThickness = true,
    };

    static void CheckLeaf(BundyDoorLeafShape shape, BundyDoorLeafVerdict expected, string label)
    {
        Check(BundyDoorSawRules.ClassifyLeaf(shape) == expected, "shape: " + label + " reads " + expected);
    }

    static void CheckSwing(BundyDoorSawSurvey survey, BundyDoorSawReason expected, string label)
    {
        BundyDoorSawChoice choice = BundyDoorSawRules.Choose(survey);
        Check(choice.Kind == BundyDoorSawKind.Swing && choice.Reason == expected, label);
    }

    // The swing saw, the chainsaw's double swing: first blade contact 1.47 s in, done at 3.25 s.
    const float SawSeconds = 3.25f;
    const float ContactStartSeconds = 1.47f;
    // The hinge saw (Atk_DoorSaw_HingeJam, 5.50 s): the blade enters the hinges 0.50 s in.
    const float HingeContactStartSeconds = 0.50f;
    const float HingeClipSeconds = 5.50f;
    // The pull start's fallback length (BundyAIBase.PullStartFallbackSeconds), the longest it runs unretimed.
    const float PullStartSeconds = 3.25f;

    static int Main()
    {
        BundyDoorSawMemory fresh = default;

        // A run starts only on the route gate's Unlock verdict.
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, fresh, bodyFree: true, now: 8f),
            "start: an Unlock verdict with a free body starts a saw");
        foreach (BundyLockedDoorVerdict verdict in Enum.GetValues(typeof(BundyLockedDoorVerdict)))
        {
            if (verdict == BundyLockedDoorVerdict.Unlock)
                continue;
            Check(!BundyDoorSawRules.MayStart(verdict, fresh, bodyFree: true, now: 8f),
                "start: a " + verdict + " verdict never starts a saw");
        }

        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, fresh, bodyFree: false, now: 8f),
            "start: a busy body never starts a saw");

        BundyDoorSawMemory failed = BundyDoorSawRules.AfterUnlockFailed(fresh);
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, failed, bodyFree: true, now: 8f),
            "start: a door whose unlock failed is never sawn");
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, failed, bodyFree: true, now: 100000f),
            "unlock failure: the door stays refused however much later");
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, BundyDoorSawRules.AfterInterrupt(failed, 8f, BundyDoorSawRules.RetryCooldownSeconds), bodyFree: true, now: 100000f),
            "unlock failure: a later interrupted run does not clear it");

        BundyDoorSawMemory waiting = new BundyDoorSawMemory { RetryAt = 10f };
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, waiting, bodyFree: true, now: 9.99f),
            "start: refused one tick before the retry time");
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, waiting, bodyFree: true, now: 10f),
            "start: allowed at the retry time");

        // The saw's length: a saw started at 8 s completes at 8 s + its length, not before.
        Check(BundyDoorSawRules.Saw(8f + SawSeconds * 0.5f, 8f, SawSeconds, actionRunning: true) == BundyDoorSawStep.Sawing,
            "length: halfway through, the saw is still sawing");
        Check(BundyDoorSawRules.Saw(8f + SawSeconds, 8f, SawSeconds, actionRunning: true) == BundyDoorSawStep.Complete,
            "length: at its length, the saw completes");
        Check(BundyDoorSawRules.Saw(8f + SawSeconds - 0.01f, 8f, SawSeconds, actionRunning: true) != BundyDoorSawStep.Complete,
            "length: one tick before its length, the saw is not complete");
        Check(BundyDoorSawRules.Saw(8f + 3f, 8f, SawSeconds, actionRunning: true) != BundyDoorSawStep.Complete,
            "the door opens only on completion: a running saw before its length never completes");

        // The door opens only on completion: a saw whose action no longer runs is interrupted, whatever its time.
        Check(BundyDoorSawRules.Saw(8f + 1f, 8f, SawSeconds, actionRunning: false) == BundyDoorSawStep.Interrupted,
            "the door opens only on completion: a saw replaced early is interrupted");
        Check(BundyDoorSawRules.Saw(8f + SawSeconds, 8f, SawSeconds, actionRunning: false) == BundyDoorSawStep.Interrupted,
            "the door opens only on completion: a saw replaced at its length is interrupted, not complete");
        Check(BundyDoorSawRules.Saw(8f + 10f, 8f, SawSeconds, actionRunning: false) == BundyDoorSawStep.Interrupted,
            "the door opens only on completion: a saw replaced long past its length is interrupted, not complete");

        // A cancelled run never marks the door failed; it may run again after the cooldown.
        Check(BundyDoorSawRules.RetrySeconds(approachTimedOut: false, reachedDoor: true) == BundyDoorSawRules.RetryCooldownSeconds &&
                BundyDoorSawRules.RetrySeconds(approachTimedOut: false, reachedDoor: false) == BundyDoorSawRules.RetryCooldownSeconds,
            "cancelled run: an interruption waits the short retry, whether or not he had reached the door");
        BundyDoorSawMemory interrupted = BundyDoorSawRules.AfterInterrupt(fresh, 8f, BundyDoorSawRules.RetrySeconds(approachTimedOut: false, reachedDoor: true));
        Check(!interrupted.UnlockFailed,
            "cancelled run: an interrupted saw does not mark the door failed");
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, interrupted, bodyFree: true, now: 8f + BundyDoorSawRules.RetryCooldownSeconds - 0.01f),
            "cancelled run: the door is refused one tick before the cooldown ends");
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, interrupted, bodyFree: true, now: 8f + BundyDoorSawRules.RetryCooldownSeconds),
            "cancelled run: the door may be sawn again once the cooldown ends");

        float approachStart = 8f;
        float timedOutAt = approachStart + BundyDoorSawRules.ApproachTimeoutSeconds;
        Check(BundyDoorSawRules.Approach(timedOutAt, approachStart, inReach: false, bodyFree: true) == BundyDoorSawStep.ApproachTimedOut,
            "cancelled run: the approach times out");

        // An approach that never had the door in reach waits out the blocked pursuit's roam before the door is tried again.
        float unreachableRetry = BundyDoorSawRules.RetrySeconds(approachTimedOut: true, reachedDoor: false);
        Check(unreachableRetry == BundyDoorSawRules.UnreachableRetrySeconds && unreachableRetry > BundyBlockedPursuitPolicy.RoamAfterSeconds,
            "unreachable door: a timed-out approach that never reached the door waits past the blocked pursuit's roam threshold");
        BundyDoorSawMemory unreachable = BundyDoorSawRules.AfterInterrupt(fresh, timedOutAt, unreachableRetry);
        Check(!unreachable.UnlockFailed,
            "unreachable door: a timed-out approach does not mark the door failed");
        Check(!BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, unreachable, bodyFree: true, now: timedOutAt + BundyBlockedPursuitPolicy.RoamAfterSeconds),
            "unreachable door: the door is still refused when the blocked pursuit's roam opens");
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, unreachable, bodyFree: true, now: timedOutAt + BundyDoorSawRules.UnreachableRetrySeconds),
            "unreachable door: the door may be sawn again once the long retry ends");

        // An approach that reached the door and then timed out waits the short retry, like an interruption.
        Check(BundyDoorSawRules.RetrySeconds(approachTimedOut: true, reachedDoor: true) == BundyDoorSawRules.RetryCooldownSeconds,
            "reached door: an approach that timed out after reaching the door waits the short retry");
        BundyDoorSawMemory reached = BundyDoorSawRules.AfterInterrupt(fresh, timedOutAt, BundyDoorSawRules.RetrySeconds(approachTimedOut: true, reachedDoor: true));
        Check(!reached.UnlockFailed,
            "reached door: a timed-out approach does not mark the door failed");
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, reached, bodyFree: true, now: timedOutAt + BundyDoorSawRules.RetryCooldownSeconds),
            "reached door: the door may be sawn again once the short retry ends");

        // A saw interrupted 3.0 s in and restarted counts its length from its own start.
        Check(BundyDoorSawRules.Saw(11f, 8f, SawSeconds, actionRunning: false) == BundyDoorSawStep.Interrupted,
            "restart: the first saw is interrupted 3.0 s in");
        BundyDoorSawMemory afterFirst = BundyDoorSawRules.AfterInterrupt(fresh, 11f, BundyDoorSawRules.RetrySeconds(approachTimedOut: false, reachedDoor: true));
        float restartAt = 11f + BundyDoorSawRules.RetryCooldownSeconds;
        Check(BundyDoorSawRules.MayStart(BundyLockedDoorVerdict.Unlock, afterFirst, bodyFree: true, now: restartAt),
            "restart: the second saw may start after the cooldown");
        Check(BundyDoorSawRules.Saw(restartAt + 0.5f, restartAt, SawSeconds, actionRunning: true) == BundyDoorSawStep.Sawing,
            "restart: 0.5 s into the second saw it is still sawing");

        // The route verdict is asked only with no run in flight.
        Check(BundyDoorSawRules.AsksVerdict(BundyDoorSawPhase.Idle), "verdict: asked while idle");
        Check(!BundyDoorSawRules.AsksVerdict(BundyDoorSawPhase.Approach), "verdict: never asked while approaching");
        Check(!BundyDoorSawRules.AsksVerdict(BundyDoorSawPhase.Sawing), "verdict: never asked while sawing");

        // The approach.
        Check(BundyDoorSawRules.Approach(approachStart + 1f, approachStart, inReach: true, bodyFree: true) == BundyDoorSawStep.StartSaw,
            "approach: in reach with a free body starts the saw");
        Check(BundyDoorSawRules.Approach(approachStart + 1f, approachStart, inReach: false, bodyFree: true) == BundyDoorSawStep.KeepApproaching,
            "approach: out of reach keeps approaching");
        Check(BundyDoorSawRules.Approach(approachStart + 1f, approachStart, inReach: true, bodyFree: false) == BundyDoorSawStep.KeepApproaching,
            "approach: in reach with a busy body keeps approaching");
        Check(BundyDoorSawRules.Approach(timedOutAt - 0.01f, approachStart, inReach: false, bodyFree: true) == BundyDoorSawStep.KeepApproaching,
            "approach: one tick before the timeout keeps approaching");
        Check(BundyDoorSawRules.Approach(timedOutAt, approachStart, inReach: true, bodyFree: false) == BundyDoorSawStep.KeepApproaching,
            "approach: in reach with a busy body at the timeout keeps waiting");
        float capAt = approachStart + BundyDoorSawRules.ApproachMaxSeconds;
        Check(BundyDoorSawRules.Approach(capAt - 0.01f, approachStart, inReach: true, bodyFree: false) == BundyDoorSawStep.KeepApproaching,
            "approach: in reach with a busy body one tick before the cap keeps waiting");
        Check(BundyDoorSawRules.Approach(capAt, approachStart, inReach: true, bodyFree: false) == BundyDoorSawStep.ApproachTimedOut,
            "approach: a body still busy at the cap gives up");
        Check(BundyDoorSawRules.Approach(timedOutAt, approachStart, inReach: false, bodyFree: false) == BundyDoorSawStep.ApproachTimedOut,
            "approach: out of reach at the timeout gives up, busy body or not");
        Check(BundyDoorSawRules.ApproachMaxSeconds >= BundyDoorSawRules.ApproachTimeoutSeconds + PullStartSeconds,
            "approach: a pull start begun as the door comes into reach at the timeout ends inside the cap");

        // The swing saw's contact runs from the first blade contact to its end.
        Check(!BundyDoorSawRules.ContactActive(8f + 1.46f, 8f, ContactStartSeconds, float.PositiveInfinity),
            "contact: off before the first blade contact");
        Check(BundyDoorSawRules.ContactActive(8f + ContactStartSeconds, 8f, ContactStartSeconds, float.PositiveInfinity),
            "contact: on at the first blade contact");
        Check(BundyDoorSawRules.ContactActive(8f + SawSeconds - 0.01f, 8f, ContactStartSeconds, float.PositiveInfinity),
            "contact: still on just before the saw ends");

        // The hinge saw's contact runs while the blade is in the hinges, and is over before the kick.
        float hingeContactEnd = BundyDoorSawRules.HingeSawContactEndSeconds;
        Check(!BundyDoorSawRules.ContactActive(HingeContactStartSeconds - 0.01f, 0f, HingeContactStartSeconds, hingeContactEnd),
            "hinge contact: off before the blade enters the hinges");
        Check(BundyDoorSawRules.ContactActive(HingeContactStartSeconds, 0f, HingeContactStartSeconds, hingeContactEnd),
            "hinge contact: on as the blade enters the hinges");
        Check(BundyDoorSawRules.ContactActive(hingeContactEnd - 0.01f, 0f, HingeContactStartSeconds, hingeContactEnd),
            "hinge contact: still on just before the blade leaves the hinges");
        Check(!BundyDoorSawRules.ContactActive(hingeContactEnd, 0f, HingeContactStartSeconds, hingeContactEnd),
            "hinge contact: off once the blade leaves the hinges");
        Check(!BundyDoorSawRules.ContactActive(BundyDoorSawRules.HingeSawReleaseSeconds, 0f, HingeContactStartSeconds, hingeContactEnd),
            "hinge contact: off at the kick");

        // The hinge saw's clock: the blade out of the hinges, then the kick, then the action's end at the clip's
        // exit time, all before the action's own fallback end and inside the clip.
        Check(BundyDoorSawRules.HingeSawContactEndSeconds < BundyDoorSawRules.HingeSawReleaseSeconds &&
                BundyDoorSawRules.HingeSawReleaseSeconds < BundyDoorSawRules.HingeSawActionEndSeconds &&
                BundyDoorSawRules.HingeSawActionEndSeconds < HingeClipSeconds,
            "hinge clock: contact end, kick and action end come in that order inside the clip");
        Check(Math.Abs(BundyDoorSawRules.HingeSawActionEndSeconds - 0.85f * HingeClipSeconds) < 0.001f,
            "hinge clock: the action ends at the clip's 0.85 exit time");

        // The hinge saw's steps.
        float kick = BundyDoorSawRules.HingeSawReleaseSeconds;
        float actionEnd = BundyDoorSawRules.HingeSawActionEndSeconds;
        Check(BundyDoorSawRules.HingeSaw(kick - 0.01f, 0f, actionRunning: true, released: false) == BundyDoorSawStep.Sawing,
            "hinge saw: one tick before the kick it is still sawing");
        Check(BundyDoorSawRules.HingeSaw(2f, 0f, actionRunning: false, released: false) == BundyDoorSawStep.Interrupted,
            "hinge saw: an action gone before the kick interrupts the run");
        Check(BundyDoorSawRules.HingeSaw(kick - 0.01f, 0f, actionRunning: false, released: false) == BundyDoorSawStep.Interrupted,
            "hinge saw: an action gone one tick before the kick interrupts the run");
        Check(BundyDoorSawRules.HingeSaw(kick, 0f, actionRunning: true, released: false) == BundyDoorSawStep.Release,
            "hinge saw: the kick releases the door");
        Check(BundyDoorSawRules.HingeSaw(kick + 0.2f, 0f, actionRunning: true, released: false) == BundyDoorSawStep.Release,
            "hinge saw: a first frame past the kick still releases the door");
        Check(BundyDoorSawRules.HingeSaw(kick + 0.1f, 0f, actionRunning: true, released: true) == BundyDoorSawStep.Sawing,
            "hinge saw: after the release the kick plays out");
        Check(BundyDoorSawRules.HingeSaw(kick + 0.1f, 0f, actionRunning: false, released: true) == BundyDoorSawStep.Complete,
            "hinge saw: an action gone after the release completes the run and never undoes it");
        Check(BundyDoorSawRules.HingeSaw(actionEnd, 0f, actionRunning: true, released: true) == BundyDoorSawStep.Complete,
            "hinge saw: the run completes at the action's end");
        Check(BundyDoorSawRules.HingeSaw(actionEnd + 1f, 0f, actionRunning: true, released: false) == BundyDoorSawStep.Release,
            "hinge saw: a run never released releases before it completes");

        // The retry waits: the short one after an interruption, the long one after an approach that never reached the door.
        Check(BundyDoorSawRules.RetryCooldownSeconds == 5.5f,
            "retry: an interrupted run waits 5.5 s");
        Check(BundyDoorSawRules.RetrySeconds(approachTimedOut: true, reachedDoor: false) == 15f,
            "retry: an approach that never reached the door waits 15 s");

        // The saw a run chooses: the first failing check, in order, names the swing saw's reason.
        BundyDoorSawSurvey all = new BundyDoorSawSurvey
        {
            Leaf = BundyDoorLeafVerdict.Hinged, PartsFound = true, StandOnNavMesh = true, BodyRoom = true, FlightRoom = true,
        };
        BundyDoorSawChoice hinged = BundyDoorSawRules.Choose(all);
        Check(hinged.Kind == BundyDoorSawKind.Hinge && hinged.Reason == BundyDoorSawReason.Hinged,
            "choice: a hinged leaf with its parts, stand point, body room and flight room gets the hinge saw");
        BundyDoorSawSurvey noFlight = all;
        noFlight.FlightRoom = false;
        CheckSwing(noFlight, BundyDoorSawReason.NoFlightRoom, "choice: no room for the leaf to fly");
        BundyDoorSawSurvey noBody = noFlight;
        noBody.BodyRoom = false;
        CheckSwing(noBody, BundyDoorSawReason.NoBodyRoom, "choice: no room for his body names the body before the flight");
        BundyDoorSawSurvey offNavMesh = noBody;
        offNavMesh.StandOnNavMesh = false;
        CheckSwing(offNavMesh, BundyDoorSawReason.StandOffNavMesh, "choice: a stand point off the NavMesh names it before the room");
        BundyDoorSawSurvey noParts = offNavMesh;
        noParts.PartsFound = false;
        CheckSwing(noParts, BundyDoorSawReason.PartsMissing, "choice: missing parts name them before the stand point");
        BundyDoorSawSurvey slides = noParts;
        slides.Leaf = BundyDoorLeafVerdict.Slides;
        CheckSwing(slides, BundyDoorSawReason.LeafNotHinged, "choice: a leaf that is not hinged names its shape first");
        Check(BundyDoorSawRules.Choose(slides).Leaf == BundyDoorLeafVerdict.Slides,
            "choice: a leaf that is not hinged carries its shape verdict");

        // The shape test on the measured doors.
        CheckLeaf(SteelDoor(), BundyDoorLeafVerdict.Hinged,
            "the steel, bunker, lounge, liminal, breakroom, janitor, fancy, dark wood and house doors are hinged");
        CheckLeaf(SteelDoor() with { RotationDegrees = 75.9f, TranslationMetres = 0.061f, LeafWidth = 1.782f, PivotToWidthFace = 0.011f },
            BundyDoorLeafVerdict.Hinged, "the mine doors are hinged, their small slide inside the limit");
        CheckLeaf(SteelDoor() with { RotationDegrees = 108.8f, TranslationMetres = 0.141f }, BundyDoorLeafVerdict.Hinged,
            "the scaled steel door is hinged, its slide inside the limit");
        CheckLeaf(SteelDoor() with { RotationDegrees = 90.8f }, BundyDoorLeafVerdict.Hinged,
            "each leaf of the wide steel door is hinged");
        CheckLeaf(SteelDoor() with { LeafWidth = 1.48f, PivotToWidthFace = 0f }, BundyDoorLeafVerdict.Hinged,
            "the small funhouse door is hinged");
        CheckLeaf(SteelDoor() with { HasDoorTriggerB = true, MoverCount = 2 }, BundyDoorLeafVerdict.SecondLeaf,
            "a double door's second trigger names a second leaf");
        CheckLeaf(SteelDoor() with { RotationDegrees = 0f, TranslationMetres = 1.707f }, BundyDoorLeafVerdict.Slides,
            "the shower door slides");
        CheckLeaf(SteelDoor() with { OpenPoseCount = 3 }, BundyDoorLeafVerdict.SeveralOpenPoses,
            "the fall-away trap door has several open poses");
        CheckLeaf(SteelDoor() with { LockHasSolid = false, MoverCount = 2 }, BundyDoorLeafVerdict.LockObjectIncomplete,
            "the shipping container's trigger-only lock is incomplete");

        // Each failing check of the shape test on its own.
        CheckLeaf(SteelDoor() with { HasTwinDoor = true }, BundyDoorLeafVerdict.SecondLeaf, "a twin door");
        CheckLeaf(SteelDoor() with { HasDoorTrigger = false }, BundyDoorLeafVerdict.SecondLeaf, "no door trigger");
        CheckLeaf(SteelDoor() with { LeafClipCount = 0 }, BundyDoorLeafVerdict.NoAnimatedLeaf, "no clips");
        CheckLeaf(SteelDoor() with { HasSecondAnimator = true }, BundyDoorLeafVerdict.SecondLeaf, "a second animator");
        CheckLeaf(SteelDoor() with { LockHasInteractTrigger = false }, BundyDoorLeafVerdict.LockObjectIncomplete, "a lock with no interact trigger");
        CheckLeaf(SteelDoor() with { LockHasObstacle = false }, BundyDoorLeafVerdict.LockObjectIncomplete, "a lock with no obstacle");
        CheckLeaf(SteelDoor() with { OpenPoseCount = 0 }, BundyDoorLeafVerdict.NoOpenPose, "no clip moving anything");
        CheckLeaf(SteelDoor() with { MoverCount = 2 }, BundyDoorLeafVerdict.SeveralMovers, "two leaves moving");
        CheckLeaf(SteelDoor() with { LockOnLeaf = false }, BundyDoorLeafVerdict.LockNotOnLeaf, "a lock off the leaf");
        CheckLeaf(SteelDoor() with { TranslationMetres = 0.26f }, BundyDoorLeafVerdict.Slides, "a slide past 0.25 m");
        CheckLeaf(SteelDoor() with { RotationDegrees = 19f }, BundyDoorLeafVerdict.NotRotating, "a turn under 20 degrees");
        CheckLeaf(SteelDoor() with { RotationDegrees = 181f }, BundyDoorLeafVerdict.NotRotating, "a turn past 180 degrees");
        CheckLeaf(SteelDoor() with { AxisTiltDegrees = 11f }, BundyDoorLeafVerdict.AxisNotVertical, "a hinge axis tilted past 10 degrees");
        CheckLeaf(SteelDoor() with { HingeThroughThickness = false }, BundyDoorLeafVerdict.PivotNotOnEdge, "a pivot off the leaf's thickness");
        CheckLeaf(SteelDoor() with { PivotToWidthFace = 0.11f }, BundyDoorLeafVerdict.PivotNotOnEdge, "a pivot 0.11 m from the width face");
        CheckLeaf(SteelDoor() with { LeafWidth = 0.5f, PivotToWidthFace = 0.06f }, BundyDoorLeafVerdict.PivotNotOnEdge,
            "a pivot past 10% of a narrow leaf's width");
        CheckLeaf(SteelDoor() with { LeafWidth = 0f, PivotToWidthFace = 0f, HingeThroughThickness = false }, BundyDoorLeafVerdict.PivotNotOnEdge,
            "no enabled renderer under the leaf");
        static string VerdictText(BundyDoorLeafVerdict verdict, BundyDoorLeafShape shape) =>
            BundyDoorSawRules.LeafVerdictText(new BundyDoorSawSurvey { Leaf = verdict, Shape = shape });
        Check(VerdictText(BundyDoorLeafVerdict.PivotNotOnEdge, SteelDoor() with { PivotToWidthFace = 0.12f, LeafWidth = 1.701f })
                == "PivotNotOnEdge: pivot 0.12 m from the nearer width face, width 1.70 m",
            "choice line: a pivot off the edge names its distance to the nearer width face and the leaf's width");
        Check(VerdictText(BundyDoorLeafVerdict.Slides, SteelDoor() with { TranslationMetres = 1.707f }) == "Slides: moves 1.71 m",
            "choice line: a sliding leaf names how far it moves");
        Check(VerdictText(BundyDoorLeafVerdict.SecondLeaf, SteelDoor()) == "SecondLeaf",
            "choice line: a verdict without numbers reads its name alone");

        // The door's material from its lower-case name chain.
        Check(BundyDoorSawRules.MaterialForDoor(" FancyDoor(Clone) Doorway ManorStartRoom(Clone)".ToLowerInvariant()) == BundySawContactMaterial.Wood,
            "material: the manor's fancy door cuts as wood");
        Check(BundyDoorSawRules.MaterialForDoor(" SteelDoorMapModel SteelDoor(Clone)".ToLowerInvariant()) == BundySawContactMaterial.Metal,
            "material: a steel door cuts as metal");
        Check(BundyDoorSawRules.MaterialForDoor(" DoorMesh SteelDoor".ToLowerInvariant()) == BundySawContactMaterial.Metal,
            "material: a door mesh with no wooden name cuts as metal");
        Check(BundyDoorSawRules.MaterialForDoor(" ClosetRedDoor Closet(Clone)".ToLowerInvariant()) == BundySawContactMaterial.Metal,
            "material: the red closet door cuts as metal");

        return Exit("Bundy door saw");
    }
}
