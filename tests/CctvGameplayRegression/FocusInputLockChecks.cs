using System;
using Y4NGZCompany.ShipSystems.Surveillance;

/// <summary>
/// #1082: the focus input-lock stash/restore and self-heal decision. The
/// PlayerControllerB reads live in MonitorFocus.Lifecycle; the decision itself is
/// CctvFocusInputLockPolicy, compiled directly into this suite.
/// </summary>
internal static class FocusInputLockChecks
{
    internal static void Run()
    {
        // (a) Captured true, owner released during the session -> cleared.
        // This is the 141 s disableMoveInput leak from the 2026-09-16 playtest.
        Check(!CctvFocusInputLockPolicy.ShouldRestorePriorLock(priorValue: true, assertingContextLive: false),
            "A captured input lock whose owner has released must not be replayed at focus exit");

        // (b) Captured true, owner still live (ladder / vehicle / enemy grab /
        // terminal) -> restored, so we stay out of the other owner's way.
        Check(CctvFocusInputLockPolicy.ShouldRestorePriorLock(priorValue: true, assertingContextLive: true),
            "A captured input lock with a live owner must still be replayed at focus exit");

        // The normal case is unchanged: nothing was captured, nothing is replayed.
        Check(!CctvFocusInputLockPolicy.ShouldRestorePriorLock(priorValue: false, assertingContextLive: false),
            "A captured false must release the lock on a normal enter/leave");
        Check(!CctvFocusInputLockPolicy.ShouldRestorePriorLock(priorValue: false, assertingContextLive: true),
            "A captured false must release the lock even while another owner is live");

        // (c) One-flag stale lock with no explanation -> the self-heal clears it.
        Check(Stale(look: false, move: true, interact: false),
            "A lone leaked disableMoveInput must be recoverable by the self-heal");
        Check(Stale(look: true, move: false, interact: false),
            "A lone leaked disableLookInput must be recoverable by the self-heal");
        Check(Stale(look: false, move: false, interact: true),
            "A lone leaked disableInteract must be recoverable by the self-heal");
        Check(Stale(look: true, move: true, interact: false),
            "A two-flag leak must be recoverable by the self-heal");

        // The original #452 full lock still fires unconditionally, including while a
        // residual CCTV seated animation is still set (that branch is what clears it).
        Check(Stale(look: true, move: true, interact: true),
            "The all-three-flag focus lock must stay recoverable");
        Check(Stale(look: true, move: true, interact: true, otherOwner: true),
            "The all-three-flag focus lock must stay recoverable while a special animation is set");

        // Nothing asserted is never stale.
        Check(!Stale(look: false, move: false, interact: false),
            "A clean player must never be treated as a stale lock");

        // A live owner keeps the relaxed branch off legitimate state: a ladder climb
        // or teleporter beam holds move+look without our lock.
        Check(!Stale(look: true, move: true, interact: false, otherOwner: true),
            "A ladder/vehicle/enemy special animation must not be cleared by the relaxed branch");
        Check(!Stale(look: false, move: true, interact: false, otherOwner: true),
            "A single flag owned by a live non-focus owner must be left alone");

        // Terminal / quick menu / chat always win, for both branches.
        Check(!Stale(look: true, move: true, interact: true, blockingUi: true),
            "Terminal/menu/chat context must suppress the full-lock recovery");
        Check(!Stale(look: false, move: true, interact: false, blockingUi: true),
            "Terminal/menu/chat context must suppress the relaxed recovery");

        Console.WriteLine("CCTV focus input-lock checks passed.");
    }

    private static bool Stale(bool look, bool move, bool interact, bool blockingUi = false, bool otherOwner = false)
        => CctvFocusInputLockPolicy.LooksLikeStaleLock(look, move, interact, blockingUi, otherOwner);

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
