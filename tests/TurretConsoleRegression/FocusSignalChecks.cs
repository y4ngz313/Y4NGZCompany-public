using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Turret;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Hud;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 U2 R1-R3: the HUD's turret-focus signal (Y4NGZCore TurretFocusSignal) and what the
    // console publishes into it. The focus rows drive the real focus machine the way
    // TurretConsole.Focus.cs does: SignalsFocus(state) right after a successful TryBeginFocus, and
    // again after every step that unfocuses (the first statement of ApplyFocusStep, guarded by step.Unfocus).
    internal static class FocusSignalChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-U2-R1", "SignalRaisesChangesOnlyAndSurvivesItsSubscribers", SignalRaisesChangesOnlyAndSurvivesItsSubscribers),
            ("1560-U2-R2", "FocusEntryPublishesFocusedOnceThroughOperating", FocusEntryPublishesFocusedOnceThroughOperating),
            ("1560-U2-R3", "EveryExitPublishesUnfocusedExactlyOnce", EveryExitPublishesUnfocusedExactlyOnce),
        };

        private const string WarnKey = "hud.turretFocusSignal";

        private static void SignalRaisesChangesOnlyAndSurvivesItsSubscribers()
        {
            TurretFocusSignal.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            try
            {
                var seen = new List<bool>();
                TurretFocusSignal.Changed += seen.Add;

                Check.That(!TurretFocusSignal.IsFocused, "signal: with nothing published the turret console reads as not focused");
                TurretFocusSignal.Set(false);
                Check.Equal(0, seen.Count, "signal: setting the value it already has raises nothing");

                TurretFocusSignal.Set(true);
                Check.Equal(1, seen.Count, "signal: a change raises Changed once");
                Check.That(seen[0] && TurretFocusSignal.IsFocused, "signal: Changed carries the new value (focused) and IsFocused reads it");
                TurretFocusSignal.Set(true);
                Check.Equal(1, seen.Count, "signal: setting focused again raises nothing");
                TurretFocusSignal.Set(false);
                Check.Equal(2, seen.Count, "signal: the change back raises Changed once more");
                Check.That(!seen[1] && !TurretFocusSignal.IsFocused, "signal: Changed carries the new value (not focused) and IsFocused reads it");

                TurretFocusSignal.ResetForTests();
                var warnings = new List<string>();
                ModuleDiagnostics.WarningSink = warnings.Add;
                var after = new List<bool>();
                TurretFocusSignal.Changed += _ => throw new InvalidOperationException("listener broke");
                TurretFocusSignal.Changed += after.Add;

                TurretFocusSignal.Set(true);
                Check.That(after.Count == 1 && after[0], "subscribers: a throwing subscriber does not stop the next one from hearing the focus");
                Check.That(TurretFocusSignal.IsFocused, "subscribers: a throwing subscriber does not stop the flag from changing");
                Check.That(ModuleDiagnostics.HasWarned(WarnKey) && warnings.Count == 1,
                    "subscribers: a throwing subscriber is reported once under " + WarnKey);
                TurretFocusSignal.Set(false);
                Check.That(after.Count == 2 && !after[1] && !TurretFocusSignal.IsFocused,
                    "subscribers: a throwing subscriber cannot strand the flag focused; the unfocus still lands");
                Check.Equal(1, warnings.Count, "subscribers: the same subscriber failing again is not reported again");

                TurretFocusSignal.ResetForTests();
                var reset = new List<bool>();
                TurretFocusSignal.Changed += reset.Add;
                TurretFocusSignal.Reset();
                Check.Equal(0, reset.Count, "reset: resetting a flag that is not focused raises nothing");
                TurretFocusSignal.Set(true);
                TurretFocusSignal.Reset();
                Check.That(reset.Count == 2 && !reset[1] && !TurretFocusSignal.IsFocused,
                    "reset: resetting a focused flag raises not focused once and clears it");
                TurretFocusSignal.Reset();
                Check.Equal(2, reset.Count, "reset: a second reset raises nothing");
                TurretFocusSignal.Set(true);
                Check.That(reset.Count == 3 && reset[2], "reset: subscribers are kept across a reset; the next focus still reaches them");
            }
            finally
            {
                TurretFocusSignal.ResetForTests();
                ModuleDiagnostics.ResetForTests();
            }
        }

        private static void FocusEntryPublishesFocusedOnceThroughOperating()
        {
            TurretFocusSignal.ResetForTests();
            try
            {
                var seen = new List<bool>();
                TurretFocusSignal.Changed += seen.Add;

                var machine = new TurretConsoleFocusMachine();
                Check.That(Begin(machine, 10f), "setup: an idle console begins focus");
                Check.That(seen.Count == 1 && seen[0],
                    "entry: beginning the focus publishes focused exactly once, while still Claiming, before the claim lands");
                Check.That(TurretFocusSignal.IsFocused, "entry: the HUD reads the console as focused from the interact on");

                Check.That(!Begin(machine, 10.05f), "setup: a second interact while focused begins nothing");
                Check.Equal(1, seen.Count, "entry: a repeated interact while focused publishes nothing more");

                Apply(machine, machine.ClaimSent(true, 10.1f));
                Check.Equal(1, seen.Count, "entry: sending the claim keeps the focus and publishes nothing more");
                Apply(machine, machine.Tick(10.15f, false, true));
                Check.Equal(1, seen.Count, "entry: a claim still pending publishes nothing more");

                TurretConsoleStep operating = Apply(machine, machine.Tick(10.2f, true, true));
                Check.That(operating.StartedOperating && machine.State == TurretConsoleFocusState.Operating,
                    "setup: the view arriving starts operating");
                Check.Equal(1, seen.Count, "entry: Claiming to Operating publishes nothing more; the HUD stays dimmed");
                Apply(machine, machine.Tick(11f, true, true));
                Check.Equal(1, seen.Count, "entry: a steady operating frame publishes nothing");
                Check.That(TurretFocusSignal.IsFocused, "entry: the HUD reads the console as focused for the whole time the player operates");

                Check.That(TurretConsoleFocusPolicy.SignalsFocus(TurretConsoleFocusState.Claiming)
                        && TurretConsoleFocusPolicy.SignalsFocus(TurretConsoleFocusState.Operating),
                    "rule: a console that is Claiming or Operating signals focus");
                Check.That(!TurretConsoleFocusPolicy.SignalsFocus(TurretConsoleFocusState.Idle), "rule: an idle console never signals focus");
            }
            finally
            {
                TurretFocusSignal.ResetForTests();
            }
        }

        private static void EveryExitPublishesUnfocusedExactlyOnce()
        {
            try
            {
                bool fromClaiming = false;
                bool fromOperating = false;
                foreach (TurretConsoleExit exit in Enum.GetValues(typeof(TurretConsoleExit)))
                {
                    if (exit == TurretConsoleExit.None)
                        continue;

                    bool covered = false;
                    for (int start = 0; start < 3; start++)
                    {
                        TurretFocusSignal.ResetForTests();
                        var seen = new List<bool>();
                        TurretFocusSignal.Changed += seen.Add;

                        string label = exit + " from " + FocusPolicyChecks.StartLabel(start);
                        TurretConsoleFocusMachine machine = Focused(start, 5f);
                        Check.That(seen.Count == 1 && seen[0], "setup: the focus published focused once: " + label);

                        TurretConsoleStep? produced = ProduceExit(machine, exit, start, 6f);
                        if (produced == null)
                            continue;

                        TurretConsoleStep step = Apply(machine, produced.Value);
                        Check.That(step.Unfocus && step.Exit == exit, "setup: the machine leaves the console: " + label);
                        covered = true;
                        fromClaiming |= start < 2;
                        fromOperating |= start == 2;

                        Check.That(seen.Count == 2 && !seen[1], "every exit publishes not focused exactly once: " + label);
                        Check.That(!TurretFocusSignal.IsFocused, "every exit leaves the HUD reading the console as not focused: " + label);

                        // Our own StopSpecialAnimation fires onCancelAnimation again after the exit.
                        Apply(machine, machine.Abort(TurretConsoleExit.Cancelled, 6.1f));
                        Check.Equal(2, seen.Count, "the re-entrant cancel after an exit publishes nothing more: " + label);
                    }

                    Check.That(covered, "every exit the focus machine knows is driven by this row from Claiming or Operating: " + exit);
                }

                Check.That(fromClaiming && fromOperating, "the exits are driven from both Claiming and Operating");
            }
            finally
            {
                TurretFocusSignal.ResetForTests();
            }
        }

        // TurretConsole.OnFocusInteractEarly: publishes right after a successful TryBeginFocus.
        private static bool Begin(TurretConsoleFocusMachine machine, float now)
        {
            if (!machine.TryBeginFocus(now))
                return false;
            TurretFocusSignal.Set(TurretConsoleFocusPolicy.SignalsFocus(machine.State));
            return true;
        }

        // TurretConsole.ApplyFocusStep: every step that unfocuses publishes first, before the
        // operator release and UnfocusLocal.
        private static TurretConsoleStep Apply(TurretConsoleFocusMachine machine, TurretConsoleStep step)
        {
            if (step.Unfocus)
                TurretFocusSignal.Set(TurretConsoleFocusPolicy.SignalsFocus(machine.State));
            return step;
        }

        // 0: Claiming before the claim was sent; 1: Claiming after; 2: Operating.
        private static TurretConsoleFocusMachine Focused(int start, float now)
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(Begin(machine, now), "setup: an Idle machine begins focus");
            if (start >= 1)
                Check.That(!Apply(machine, machine.ClaimSent(true, now)).Unfocus, "setup: a sent claim keeps the focus");
            if (start >= 2)
                Check.That(Apply(machine, machine.Tick(now + 0.1f, true, true)).StartedOperating, "setup: the view arriving starts operating");
            return machine;
        }

        // How TurretConsole.Focus.cs reaches each exit (TickFocus, ShutdownFocus), or null when that
        // exit cannot come from this start. Tick runs only once the claim was sent.
        private static TurretConsoleStep? ProduceExit(TurretConsoleFocusMachine machine, TurretConsoleExit exit, int start, float now)
        {
            switch (exit)
            {
                case TurretConsoleExit.Quit:
                    return machine.Quit(now);
                case TurretConsoleExit.Died:
                case TurretConsoleExit.ShipLeaving:
                case TurretConsoleExit.RoundReset:
                case TurretConsoleExit.Despawned:
                case TurretConsoleExit.Cancelled:
                    return machine.Abort(exit, now);
                case TurretConsoleExit.ClaimFailed:
                    return start == 0 ? machine.ClaimSent(false, now) : (TurretConsoleStep?)null;
                case TurretConsoleExit.Refused:
                    return start == 1 ? machine.Tick(now, false, false) : (TurretConsoleStep?)null;
                case TurretConsoleExit.ClaimTimedOut:
                    return start == 1
                        ? machine.Tick(machine.FocusStartedAt + TurretConsoleRules.ClaimTimeoutSeconds + 0.1f, false, true)
                        : (TurretConsoleStep?)null;
                case TurretConsoleExit.HostReleased:
                    return start == 2 ? machine.Tick(now, false, true) : (TurretConsoleStep?)null;
                default:
                    return null;
            }
        }
    }
}
