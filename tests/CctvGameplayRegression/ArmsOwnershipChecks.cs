using System;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1614 P7: which arms phase MonitorFocus's flags map to, whether the local operator
/// session may write the first-person arms in it, how far the shoulders sit between the
/// standing camera relation and the station pin, and when the exit hand retract runs.
/// MonitorFocus/OperatorAnimSession read the Unity state; the rules are
/// CctvOperatorArmsOwnership, compiled directly into this suite.
/// </summary>
internal static class ArmsOwnershipChecks
{
    private const float GlideSeconds = 0.60f;
    private const float RetractSeconds = 0.30f;
    private const float Tolerance = 0.0001f;

    internal static void Run()
    {
        CheckPhaseResolution();
        CheckGlideRawProgress();
        CheckLocalArmsWriter();
        CheckShoulderBlendOwner();
        CheckSeatedWeight();
        CheckExitHandRetract();
        Console.WriteLine("CCTV operator arms ownership checks passed.");
    }

    private static void CheckPhaseResolution()
    {
        Check(Phase(settle: true) == CctvOperatorArmsPhase.EntrySettle,
            "The entry settle must resolve to EntrySettle");
        Check(Phase(settle: true, focused: true, exiting: true, animating: true, exitPending: true,
                enterPath: true, sessionActive: true, windingDown: true) == CctvOperatorArmsPhase.EntrySettle,
            "The entry settle must win over every focus, camera and session flag");
        Check(Phase(focused: true, animating: true, enterPath: true, sessionActive: true) == CctvOperatorArmsPhase.EnterPath,
            "A focused enter camera path must resolve to EnterPath so the shoulders blend from the standing relation");
        Check(Phase(focused: true, animating: true, sessionActive: true) == CctvOperatorArmsPhase.Seated,
            "A focus-view animation with no enter path and no exit must keep the seated station pin");
        Check(Phase(focused: true, sessionActive: true) == CctvOperatorArmsPhase.Seated,
            "Focused with no camera animation must resolve to Seated");
        Check(Phase(focused: true, animating: true, exitPending: true, windingDown: true) == CctvOperatorArmsPhase.ExitGlide,
            "The exit glide (its hand-release delay included) must resolve to ExitGlide while the session winds down");
        Check(Phase(focused: true, animating: true, exitPending: true, enterPath: true, sessionActive: true) == CctvOperatorArmsPhase.ExitGlide,
            "A pending exit must win over a leftover enter path");
        Check(Phase(focused: true, exitPending: true, windingDown: true) == CctvOperatorArmsPhase.HandedBack,
            "Once the exit glide has finished the arms must be handed back, not seated, even before cleanup clears focus");
        Check(Phase(focused: true, exiting: true, sessionActive: true) == CctvOperatorArmsPhase.HandedBack,
            "While the exit cleanup runs the arms must be handed back even though focus is still set");
        Check(Phase(sessionActive: true) == CctvOperatorArmsPhase.HandedBack,
            "Focus over while the session is still active must resolve to HandedBack");
        Check(Phase(windingDown: true) == CctvOperatorArmsPhase.HandedBack,
            "Focus over while the session still winds down must resolve to HandedBack");
        Check(Phase() == CctvOperatorArmsPhase.Idle,
            "No settle, focus or session must resolve to Idle");
    }

    private static void CheckGlideRawProgress()
    {
        Near(CctvOperatorArmsOwnership.GlideRawProgress(1.0f, 1.2f, 0f, GlideSeconds), 0f,
            "Before the hand-release delay ends the camera animation must hold raw progress 0");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(1.0f, 1.2f, 0.45f, GlideSeconds), 0f,
            "Before the delay ends raw progress must stay 0 whatever elapsed time is recorded");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(1.2f, 1.2f, 0.30f, GlideSeconds), 0.5f,
            "From the instant the delay ends raw progress must be elapsed / duration");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(10f, 0f, 0.15f, GlideSeconds), 0.25f,
            "With no delay raw progress must be elapsed / duration");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(10f, 0f, 0.90f, GlideSeconds), 1f,
            "Raw progress must clamp at 1 once elapsed passes the duration");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(10f, 0f, 0f, 0f), 0f,
            "A zero-length animation with no elapsed time must read 0, not NaN");
        Near(CctvOperatorArmsOwnership.GlideRawProgress(10f, 0f, 0.016f, 0f), 1f,
            "A zero-length animation must complete on its first advanced frame, not divide by zero");
    }

    private static void CheckLocalArmsWriter()
    {
        foreach (CctvOperatorArmsPhase phase in new[] { CctvOperatorArmsPhase.HandedBack, CctvOperatorArmsPhase.Idle })
        {
            Check(!CctvOperatorArmsOwnership.SessionMayWriteLocalArms(phase, vanillaArmsGlueActive: true),
                $"{phase}: while vanilla's arms glue runs the session must not pin the root, write hand targets or solve IK");
            Check(CctvOperatorArmsOwnership.SessionMayWriteLocalArms(phase, vanillaArmsGlueActive: false),
                $"{phase}: while vanilla's arms glue is off (special-interact animation) the session must stay the writer so no frame has none");
        }

        foreach (CctvOperatorArmsPhase phase in new[]
            { CctvOperatorArmsPhase.EnterPath, CctvOperatorArmsPhase.Seated, CctvOperatorArmsPhase.ExitGlide })
        {
            Check(CctvOperatorArmsOwnership.SessionMayWriteLocalArms(phase, vanillaArmsGlueActive: true),
                $"{phase}: the session must keep writing the arms even if vanilla's glue runs");
            Check(CctvOperatorArmsOwnership.SessionMayWriteLocalArms(phase, vanillaArmsGlueActive: false),
                $"{phase}: the session must keep writing the arms");
        }

        // The case the guard exists for: ChairExited did not end the session, which still
        // winds down its exit clip after the handback restored inSpecialInteractAnimation.
        Check(!CctvOperatorArmsOwnership.SessionMayWriteLocalArms(Phase(windingDown: true), vanillaArmsGlueActive: true),
            "A session still winding down after the handback must leave the arms to vanilla instead of pinning them to the seat");
    }

    private static void CheckShoulderBlendOwner()
    {
        // OperatorAnimSession runs the standing-camera shoulder blend only for SessionBlend.
        Check(CctvOperatorArmsOwnership.Resolve(CctvOperatorArmsPhase.EnterPath) == CctvOperatorArmsOwner.SessionBlend,
            "On the enter camera path the session must blend from the standing camera relation, not pin to the seat");
        Check(CctvOperatorArmsOwnership.Resolve(CctvOperatorArmsPhase.ExitGlide) == CctvOperatorArmsOwner.SessionBlend,
            "On the exit glide the session must blend back to the standing camera relation, not stay at the seat");
    }

    private static void CheckSeatedWeight()
    {
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.EnterPath, 0f), 0f,
            "The enter path must start with the shoulders on the standing camera relation");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.EnterPath, 0.5f), 0.5f,
            "Mid enter path the shoulders must follow the camera's eased progress toward the seat");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.EnterPath, 1f), 1f,
            "The enter path must arrive exactly on the station pin so the seated frame does not pop");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.Seated, 0.3f), 1f,
            "Seated must stay fully on the station pin whatever progress is passed");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.ExitGlide, 0f), 1f,
            "The exit glide (and its hand-release delay) must start on the station pin so standing up does not pop");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.ExitGlide, 1f), 0f,
            "The exit glide must end on the standing camera relation so the handback frame does not pop");
        Near(CctvOperatorArmsOwnership.SeatedWeight(CctvOperatorArmsPhase.HandedBack, 1f), 0f,
            "After handback the session must apply no station weight");
    }

    private static void CheckExitHandRetract()
    {
        Near(Retract(0f), 0f,
            "The exit hand retract must not start at the beginning of the glide");
        Near(Retract(0.5f), 0f,
            "The exit hand retract must hold until the last retract window of the glide (0.30 of 0.60 s)");
        Near(Retract(1f), 1f,
            "The hands must reach their rest exactly when the glide and the camera handback complete");

        float previous = Retract(0f);
        for (int step = 1; step <= 100; step++)
        {
            float value = Retract(step / 100f);
            Check(value >= previous - Tolerance,
                $"The exit hand retract must never move back toward the station (rawT={step / 100f:0.00})");
            previous = value;
        }

        // A retract longer than the glide clamps to the glide: it starts at rawT = 0, never
        // before the glide, and still lands at rawT = 1.
        Near(CctvOperatorArmsOwnership.ExitHandRetractBlend(0f, GlideSeconds, 1.0f), 0f,
            "A retract longer than the glide must clamp to the glide and start at rest weight 0");
        Near(CctvOperatorArmsOwnership.ExitHandRetractBlend(0.5f, GlideSeconds, 1.0f), 0.5f,
            "A retract longer than the glide must clamp to the glide length (smoothstep midpoint at rawT 0.5)");
        Near(CctvOperatorArmsOwnership.ExitHandRetractBlend(1f, GlideSeconds, 1.0f), 1f,
            "A retract longer than the glide must still land on the rest at the handback");
    }

    private static CctvOperatorArmsPhase Phase(
        bool settle = false,
        bool focused = false,
        bool exiting = false,
        bool animating = false,
        bool exitPending = false,
        bool enterPath = false,
        bool sessionActive = false,
        bool windingDown = false)
        => CctvOperatorArmsOwnership.ResolvePhase(
            settle, focused, exiting, animating, exitPending, enterPath, sessionActive, windingDown);

    private static float Retract(float rawT)
        => CctvOperatorArmsOwnership.ExitHandRetractBlend(rawT, GlideSeconds, RetractSeconds);

    private static void Near(float actual, float expected, string message)
        => Check(Math.Abs(actual - expected) <= Tolerance, $"{message} (expected {expected:0.####}, got {actual:0.####})");
}
