using System;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 S7a2 R20-R30: the local focus state machine (claim, operate, every way out).
    internal static class FocusChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-S7a2-R20", "ClaimThenOperate", ClaimThenOperate),
            ("1560-S7a2-R21", "IntermediateNoneIgnored", IntermediateNoneIgnored),
            ("1560-S7a2-R22", "RefusalUnfocuses", RefusalUnfocuses),
            ("1560-S7a2-R23", "ClaimSendFailureNoRelease", ClaimSendFailureNoRelease),
            ("1560-S7a2-R24", "HostReleaseWhileOperating", HostReleaseWhileOperating),
            ("1560-S7a2-R25", "AbortsReleaseFromClaimingAndOperating", AbortsRelease),
            ("1560-S7a2-R26", "ClaimTimeout", ClaimTimeout),
            ("1560-S7a2-R27", "InteractQuitGuard", InteractQuitGuard),
            ("1560-S7a2-R28", "QuickMenuGuard", QuickMenuGuard),
            ("1560-S7a2-R30", "BeginWhileBusyRefused", BeginWhileBusyRefused),
        };

        private static TurretConsoleFocusMachine Claiming(float now)
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(machine.TryBeginFocus(now), "setup: an Idle machine begins focus");
            Check.That(machine.ClaimSent(true, now).Exit == TurretConsoleExit.None, "setup: a sent claim changes nothing");
            return machine;
        }

        private static TurretConsoleFocusMachine Operating(float now)
        {
            TurretConsoleFocusMachine machine = Claiming(now);
            Check.That(machine.Tick(now + 0.1f, true, true).StartedOperating, "setup: the view arriving starts operating");
            return machine;
        }

        private static void AssertLeft(TurretConsoleStep step, TurretConsoleExit exit, bool release, string label)
        {
            Check.Equal(exit, step.Exit, "exit reason: " + label);
            Check.Equal(release, step.CallRelease, "CallRelease: " + label);
            Check.That(step.Unfocus, "Unfocus is set on every exit: " + label);
            Check.That(!step.StartedOperating, "an exit never starts operating: " + label);
        }

        private static void AssertNothing(TurretConsoleStep step, string label)
        {
            Check.That(!step.StartedOperating && !step.CallRelease && !step.Unfocus && step.Exit == TurretConsoleExit.None,
                "no action expected: " + label);
        }

        private static void ClaimThenOperate()
        {
            var machine = new TurretConsoleFocusMachine();
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "a new machine is Idle");
            Check.That(float.IsNegativeInfinity(machine.LastExitAt), "a new machine has never exited (LastExitAt is -infinity)");

            Check.That(machine.TryBeginFocus(10f), "begin focus from Idle succeeds");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "begin focus enters Claiming");
            Check.Near(10f, machine.FocusStartedAt, 0f, "begin focus records the start time");

            AssertNothing(machine.ClaimSent(true, 10f), "a sent claim");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "a sent claim stays Claiming until the host confirms");

            AssertNothing(machine.Tick(10.05f, false, true), "claiming with no view yet");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "still Claiming without the view");

            TurretConsoleStep step = machine.Tick(10.1f, true, true);
            Check.That(step.StartedOperating, "the view arriving reports StartedOperating exactly once");
            Check.That(!step.Unfocus && !step.CallRelease, "starting to operate neither unfocuses nor releases");
            Check.Equal(TurretConsoleFocusState.Operating, machine.State, "the view arriving enters Operating");

            AssertNothing(machine.Tick(10.2f, true, true), "operating with the view held");
            Check.Equal(TurretConsoleFocusState.Operating, machine.State, "Operating persists while the view holds");

            AssertLeft(machine.Quit(12f), TurretConsoleExit.Quit, true, "Quit releases the claim");
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "Quit returns to Idle");
            Check.Near(12f, machine.LastExitAt, 0f, "Quit records LastExitAt");
        }

        private static void IntermediateNoneIgnored()
        {
            // A quick re-claim drops the view while the newer claim is still pending: not a refusal.
            TurretConsoleFocusMachine machine = Claiming(5f);
            TurretConsoleStep step = machine.Tick(5.05f, false, true);
            AssertNothing(step, "an intermediate 'no operator' during a quick re-claim");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "an intermediate none stays Claiming while the claim intent is active");
        }

        private static void RefusalUnfocuses()
        {
            TurretConsoleFocusMachine machine = Claiming(5f);
            AssertLeft(machine.Tick(5.1f, false, false), TurretConsoleExit.Refused, true, "claim intent dropped without a view means the host refused");
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "refusal returns to Idle");
            Check.Near(5.1f, machine.LastExitAt, 0f, "refusal records LastExitAt");

            // A view that arrived in the same frame as the intent dropping still wins: the claim was accepted.
            machine = Claiming(5f);
            Check.That(machine.Tick(5.1f, true, false).StartedOperating, "view present beats a dropped intent: the claim was accepted");
        }

        private static void ClaimSendFailureNoRelease()
        {
            var machine = new TurretConsoleFocusMachine();
            machine.TryBeginFocus(3f);
            AssertLeft(machine.ClaimSent(false, 3f), TurretConsoleExit.ClaimFailed, false, "TryClaimOperator returned false, so nothing was claimed to release");
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "a failed send returns to Idle");
            Check.Near(3f, machine.LastExitAt, 0f, "a failed send records LastExitAt");

            // ClaimSent outside Claiming is inert.
            AssertNothing(machine.ClaimSent(false, 4f), "ClaimSent(false) while Idle");
            Check.Near(3f, machine.LastExitAt, 0f, "ClaimSent while Idle does not touch LastExitAt");
        }

        private static void HostReleaseWhileOperating()
        {
            TurretConsoleFocusMachine machine = Operating(1f);
            AssertLeft(machine.Tick(20f, false, false), TurretConsoleExit.HostReleased, true, "the view vanishing while Operating");
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "a host release returns to Idle");
            Check.Near(20f, machine.LastExitAt, 0f, "a host release records LastExitAt");

            // The claim intent flag is irrelevant once Operating: the view is the truth.
            machine = Operating(1f);
            AssertNothing(machine.Tick(2f, true, false), "operating with the view held ignores the claim intent");
            AssertLeft(machine.Tick(3f, false, true), TurretConsoleExit.HostReleased, true, "the view vanishing wins over an active intent");
        }

        private static void AbortsRelease()
        {
            TurretConsoleExit[] reasons =
            {
                TurretConsoleExit.Died,
                TurretConsoleExit.ShipLeaving,
                TurretConsoleExit.RoundReset,
                TurretConsoleExit.Despawned,
                TurretConsoleExit.Cancelled,
            };

            foreach (TurretConsoleExit reason in reasons)
            {
                TurretConsoleFocusMachine machine = Claiming(1f);
                AssertLeft(machine.Abort(reason, 2f), reason, true, "Abort from Claiming (" + reason + ")");
                Check.Equal(TurretConsoleFocusState.Idle, machine.State, "Abort from Claiming returns to Idle (" + reason + ")");
                Check.Near(2f, machine.LastExitAt, 0f, "Abort from Claiming records LastExitAt (" + reason + ")");

                machine = Operating(1f);
                AssertLeft(machine.Abort(reason, 3f), reason, true, "Abort from Operating (" + reason + ")");
                Check.Equal(TurretConsoleFocusState.Idle, machine.State, "Abort from Operating returns to Idle (" + reason + ")");
                Check.Near(3f, machine.LastExitAt, 0f, "Abort from Operating records LastExitAt (" + reason + ")");

                // Idempotent: a second abort (e.g. OnDisable after the death handler) must not release twice.
                AssertNothing(machine.Abort(reason, 4f), "Abort while Idle (" + reason + ")");
                Check.Near(3f, machine.LastExitAt, 0f, "Abort while Idle leaves LastExitAt (" + reason + ")");
            }

            var idle = new TurretConsoleFocusMachine();
            AssertNothing(idle.Abort(TurretConsoleExit.Despawned, 1f), "Abort on a fresh machine");
            AssertNothing(idle.Quit(1f), "Quit on a fresh machine");
            Check.That(float.IsNegativeInfinity(idle.LastExitAt), "a no-op abort does not start the quick-menu guard");
        }

        private static void ClaimTimeout()
        {
            TurretConsoleFocusMachine machine = Claiming(100f);
            AssertNothing(machine.Tick(104.9f, false, true), "just under the 5 s claim timeout");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "stays Claiming just under 5 s");

            AssertLeft(machine.Tick(105.1f, false, true), TurretConsoleExit.ClaimTimedOut, true, "just over the 5 s claim timeout");
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "a timed-out claim returns to Idle");
            Check.Near(105.1f, machine.LastExitAt, 0f, "a timed-out claim records LastExitAt");

            // The view arriving at the very end of the window still wins.
            machine = Claiming(100f);
            Check.That(machine.Tick(105.5f, true, true).StartedOperating, "a view that arrives past the window still starts operating");
        }

        private static void InteractQuitGuard()
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(!machine.InteractShouldQuit(0f), "Interact never quits while Idle");

            machine.TryBeginFocus(0f);
            Check.That(!machine.InteractShouldQuit(0f), "the press that focused does not quit (+0 s)");
            Check.That(!machine.InteractShouldQuit(0.1f), "Interact does not quit at +0.1 s");
            Check.That(!machine.InteractShouldQuit(0.29f), "Interact does not quit just under 0.3 s");
            Check.That(machine.InteractShouldQuit(0.3f), "Interact quits at +0.3 s");
            Check.That(machine.InteractShouldQuit(5f), "Interact quits well after the guard");

            machine.Tick(0.4f, true, true);
            Check.That(machine.InteractShouldQuit(0.5f), "Interact quits while Operating");

            machine.Quit(1f);
            Check.That(!machine.InteractShouldQuit(9f), "Interact never quits once Idle again");
        }

        private static void QuickMenuGuard()
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(!machine.SuppressQuickMenu(0f), "the quick menu is free before any focus");

            machine.TryBeginFocus(10f);
            Check.That(machine.SuppressQuickMenu(10.0f), "the quick menu is suppressed while Claiming");
            machine.Tick(10.1f, true, true);
            Check.That(machine.SuppressQuickMenu(50f), "the quick menu is suppressed for as long as Operating");

            machine.Quit(60f);
            Check.That(machine.SuppressQuickMenu(60f), "the quick menu is still suppressed the instant the console is left");
            Check.That(machine.SuppressQuickMenu(60.2f), "the quick menu is suppressed 0.2 s after the exit (the quit's own press)");
            Check.That(!machine.SuppressQuickMenu(60.3f), "the quick menu is free 0.3 s after the exit");

            // Every kind of exit starts the guard, not just Quit.
            machine.TryBeginFocus(70f);
            machine.ClaimSent(false, 70f);
            Check.That(machine.SuppressQuickMenu(70.2f), "a failed claim also starts the guard");
            Check.That(!machine.SuppressQuickMenu(70.3f), "the guard after a failed claim ends by 0.3 s");
        }

        private static void BeginWhileBusyRefused()
        {
            TurretConsoleFocusMachine machine = Claiming(5f);
            Check.That(!machine.TryBeginFocus(6f), "begin focus while Claiming is refused");
            Check.Equal(TurretConsoleFocusState.Claiming, machine.State, "a refused begin leaves Claiming");
            Check.Near(5f, machine.FocusStartedAt, 0f, "a refused begin does not restart the claim timeout");

            machine = Operating(5f);
            Check.That(!machine.TryBeginFocus(7f), "begin focus while Operating is refused");
            Check.Equal(TurretConsoleFocusState.Operating, machine.State, "a refused begin leaves Operating");
            Check.Near(5f, machine.FocusStartedAt, 0f, "a refused begin does not restart the Interact quit guard");

            machine.Quit(8f);
            Check.That(machine.TryBeginFocus(9f), "begin focus works again once Idle");
            Check.Near(9f, machine.FocusStartedAt, 0f, "a fresh focus records its own start time");
        }
    }
}
