using System;
using System.Collections.Generic;
using UnityEngine.UI;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1560 T1 (D33): the custom home is the idle screen while the custom terminal is on. The
    /// linked <see cref="TerminalIdleOwnership"/> decides on stub terminals; every row reads what a
    /// player would notice: whether the idle screen is drawn, released or left alone, and whether
    /// vanilla's top-right credits numeral and its backing are visible.
    /// </summary>
    internal static class IdleOwnershipRows
    {
        internal static void Run()
        {
            var failures = new List<string>();
            Check("[1560-T1-R4 IdleDrawnAfterStartAndQuit]", IdleDrawnAfterStartAndQuit, failures);
            Check("[1560-T1-R5 IdleCustomOff]", IdleCustomOff, failures);
            Check("[1560-T1-R6 IdleExternalAppHandoff]", IdleExternalAppHandoff, failures);
            Check("[1560-T1-R7 IdleRefreshOnChangeOnly]", IdleRefreshOnChangeOnly, failures);
            Check("[1560-T1-R8 IdleReadoutOwnership]", IdleReadoutOwnership, failures);
            if (failures.Count > 0)
                throw new Exception(string.Join(Environment.NewLine, failures));
        }

        // A failure line carries FAIL so a mutation proof can tell it from the PASS line of the same row.
        private static void Check(string row, Action test, List<string> failures)
        {
            try
            {
                TerminalCreditsReadout.Restore();
                test();
                Console.WriteLine(row + " PASS");
            }
            catch (Exception exception)
            {
                failures.Add(row + " FAIL: " + exception.GetBaseException().Message);
            }
            finally
            {
                TerminalCreditsReadout.Restore();
            }
        }

        private static void IdleDrawnAfterStartAndQuit()
        {
            var idle = new TerminalIdleOwnership();
            Terminal terminal = NewTerminal(out Graphic backing);

            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle()), "Terminal start with the switch on must draw the custom home.");
            Assert(idle.Owned && ReferenceEquals(idle.Terminal, terminal), "The started terminal's idle screen must be owned.");
            AssertHidden(terminal, backing, "The idle home must hide vanilla's credits numeral.");
            Equal(TerminalIdleAction.None, idle.Evaluate(terminal, Idle()), "An unchanged idle screen must not be drawn again.");

            Equal(TerminalIdleAction.Release, idle.Evaluate(terminal, InUse()), "Using the terminal must release the idle screen.");
            Assert(!idle.Owned && idle.Terminal == null, "A released idle screen must not stay owned.");
            AssertShown(terminal, backing, "The release must give vanilla's numeral back before the session decides on it.");
            Equal(TerminalIdleAction.None, idle.Evaluate(terminal, InUse(statusChanged: true, overwritten: true)),
                "A terminal in use must never get the idle home, whatever changes.");
            AssertShown(terminal, backing, "The idle owner must not hide the numeral while the terminal is in use.");

            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle(overwritten: true)), "Quitting must draw the custom home again.");
            Assert(idle.Owned, "The idle screen must be owned again after quit.");
            AssertHidden(terminal, backing, "The idle home after quit must hide vanilla's numeral again.");
        }

        private static void IdleCustomOff()
        {
            var idle = new TerminalIdleOwnership();
            Terminal terminal = NewTerminal(out Graphic backing);
            foreach (TerminalIdleInputs inputs in new[]
            {
                Off(), Off(statusChanged: true), Off(overwritten: true), Off(statusChanged: true, overwritten: true),
                Off(inUse: true), Off(appOwns: true),
            })
            {
                Equal(TerminalIdleAction.None, idle.Evaluate(terminal, inputs), "With the switch off the idle screen must be left to vanilla and other mods.");
                Assert(!idle.Owned, "With the switch off nothing may be owned.");
                AssertShown(terminal, backing, "With the switch off vanilla's numeral must never be hidden.");
            }

            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle()), "Turning the switch on must take the idle screen.");
            Equal(TerminalIdleAction.ReleaseToStartPage, idle.Evaluate(terminal, Off()),
                "Turning the switch off under the idle home must hand back vanilla's start page.");
            Assert(!idle.Owned, "The switch turned off must release the idle screen.");
            AssertShown(terminal, backing, "The switch turned off must show vanilla's numeral again.");
            foreach (TerminalIdleInputs inputs in new[] { Off(), Off(statusChanged: true), Off(overwritten: true) })
                Equal(TerminalIdleAction.None, idle.Evaluate(terminal, inputs), "The start page must be handed back exactly once.");
            AssertShown(terminal, backing, "Vanilla's numeral must stay visible while the switch stays off.");
        }

        private static void IdleExternalAppHandoff()
        {
            var idle = new TerminalIdleOwnership();
            Terminal terminal = NewTerminal(out Graphic backing);
            Equal(TerminalIdleAction.None, idle.Evaluate(terminal, App()), "An app that owns the screen must keep it from the idle home.");
            AssertShown(terminal, backing, "An app's screen must keep vanilla's numeral.");

            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle()), "The idle home must take a screen no app owns.");
            Equal(TerminalIdleAction.Release, idle.Evaluate(terminal, App()), "An app taking the screen must release the idle home.");
            Assert(!idle.Owned, "An app's screen must not stay owned.");
            AssertShown(terminal, backing, "Handing the screen to an app must show vanilla's numeral again.");
            foreach (TerminalIdleInputs inputs in new[]
            {
                App(statusChanged: true), App(overwritten: true), App(statusChanged: true, overwritten: true),
            })
            {
                Equal(TerminalIdleAction.None, idle.Evaluate(terminal, inputs), "The app's own writes and header changes must not bring the idle home back.");
                AssertShown(terminal, backing, "The idle owner must not hide the numeral while an app owns the screen.");
            }

            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle(overwritten: true)), "The app closing must bring the idle home back.");
            Assert(idle.Owned, "The idle screen must be owned again after the app closed.");
            AssertHidden(terminal, backing, "The idle home after the app must hide vanilla's numeral again.");
        }

        private static void IdleRefreshOnChangeOnly()
        {
            var idle = new TerminalIdleOwnership();
            Terminal terminal = NewTerminal(out Graphic backing);
            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle()), "The idle home must be drawn first.");
            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle(statusChanged: true)), "A credits or fuel change must redraw the idle header.");
            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle(overwritten: true)), "A foreign idle write must be replaced by the home.");
            Equal(TerminalIdleAction.Draw, idle.Evaluate(terminal, Idle(statusChanged: true, overwritten: true)), "Both changes at once must redraw once.");
            for (int tick = 0; tick < 1000; tick++)
                Equal(TerminalIdleAction.None, idle.Evaluate(terminal, Idle()), "An unchanged idle screen must never be rewritten (tick " + tick + ").");
            Assert(idle.Owned, "Unchanged ticks must keep the idle screen owned.");
            AssertHidden(terminal, backing, "Redraws and unchanged ticks must keep vanilla's numeral hidden.");
        }

        private static void IdleReadoutOwnership()
        {
            ReadoutUnits();

            var idle = new TerminalIdleOwnership();
            Terminal first = NewTerminal(out Graphic firstBacking);
            Terminal second = NewTerminal(out Graphic secondBacking);

            Equal(TerminalIdleAction.Draw, idle.Evaluate(first, Idle()), "The idle home must be drawn.");
            AssertHidden(first, firstBacking, "The idle home must hide vanilla's numeral.");
            Equal(TerminalIdleAction.Release, idle.Evaluate(first, InUse()), "Begin must release the idle screen first.");
            TerminalCreditsReadout.Hide(first); // the session's first frame
            Equal(TerminalIdleAction.None, idle.Evaluate(first, InUse(statusChanged: true, overwritten: true)), "In-use hooks must leave the session's screen alone.");
            AssertHidden(first, firstBacking, "The session's frame must keep vanilla's numeral hidden through the open sequence.");

            TerminalCreditsReadout.Restore(); // the session ends on quit
            Equal(TerminalIdleAction.Draw, idle.Evaluate(first, Idle(overwritten: true)), "Quit must draw the idle home.");
            AssertHidden(first, firstBacking, "The idle home after quit must hide vanilla's numeral.");

            Equal(TerminalIdleAction.Release, idle.Forget(), "Forgetting an owned idle screen must release it.");
            Assert(!idle.Owned, "A forgotten idle screen must not stay owned.");
            AssertShown(first, firstBacking, "Forgetting the idle screen must show vanilla's numeral again.");
            Equal(TerminalIdleAction.None, idle.Forget(), "Forgetting twice must do nothing.");

            Equal(TerminalIdleAction.Draw, idle.Evaluate(first, Idle()), "The first terminal's idle home must be drawn.");
            Equal(TerminalIdleAction.Draw, idle.Evaluate(second, Idle()), "A replacement terminal must get the idle home.");
            Assert(idle.Owned && ReferenceEquals(idle.Terminal, second), "The replacement terminal must own the idle screen.");
            AssertShown(first, firstBacking, "The replaced terminal must get vanilla's numeral back.");
            AssertHidden(second, secondBacking, "The replacement terminal's numeral must be hidden.");
            Equal(TerminalIdleAction.None, idle.Evaluate(first, InUse()), "Evaluating another terminal in use must release the owned idle screen and draw nothing.");
            Assert(!idle.Owned, "Moving to a terminal in use must leave nothing owned.");
            AssertShown(second, secondBacking, "Moving to a terminal in use must show the old terminal's numeral again.");

            Terminal hidden = NewTerminal(out Graphic hiddenBacking);
            hidden.topRightText.enabled = false;
            hiddenBacking.enabled = false;
            Equal(TerminalIdleAction.Draw, idle.Evaluate(hidden, Idle()), "A terminal whose numeral is already hidden still gets the idle home.");
            Equal(TerminalIdleAction.Release, idle.Forget(), "Forgetting must release it.");
            Assert(!hidden.topRightText.enabled && !hiddenBacking.enabled, "An originally hidden numeral and backing must stay hidden after the idle release.");
        }

        /// <summary>The readout's own contract, unchanged from #1523: one owner, original state restored.</summary>
        private static void ReadoutUnits()
        {
            var first = new Terminal { topRightText = new TMPro.TMP_Text() };
            var second = new Terminal { topRightText = new TMPro.TMP_Text { enabled = false } };
            var firstBacking = new Graphic();
            var secondBacking = new Graphic { enabled = false };
            first.topRightText.transform.parent = firstBacking.transform;
            second.topRightText.transform.parent = secondBacking.transform;
            var sibling = new TMPro.TMP_Text();
            sibling.transform.parent = firstBacking.transform;

            TerminalCreditsReadout.Hide(first);
            TerminalCreditsReadout.Hide(first);
            Assert(!first.topRightText.enabled, "A custom frame must hide vanilla's balance, including on redraw.");
            Assert(!firstBacking.enabled, "A custom frame must hide the balance backing, including on redraw.");
            Assert(sibling.enabled, "Hiding the backing must leave its other children enabled.");
            TerminalCreditsReadout.Restore();
            Assert(first.topRightText.enabled, "Two hides must still restore the originally enabled balance.");
            Assert(firstBacking.enabled, "Two hides must still restore the originally enabled backing.");
            first.topRightText.enabled = false;
            firstBacking.enabled = false;
            TerminalCreditsReadout.Restore();
            Assert(!first.topRightText.enabled, "Restore without ownership must not change another owner's visibility.");
            Assert(!firstBacking.enabled, "Restore without ownership must not change another owner's backing visibility.");

            TerminalCreditsReadout.Hide(second);
            TerminalCreditsReadout.Hide(second);
            TerminalCreditsReadout.Restore();
            Assert(!second.topRightText.enabled, "An originally disabled balance must stay disabled after restore.");
            Assert(!secondBacking.enabled, "An originally disabled backing must stay disabled after restore.");

            first.topRightText.enabled = true;
            firstBacking.enabled = true;
            secondBacking.enabled = true;
            TerminalCreditsReadout.Hide(first);
            TerminalCreditsReadout.Hide(second);
            Assert(first.topRightText.enabled && !second.topRightText.enabled,
                "Changing terminals must release the old balance before hiding the new one.");
            Assert(firstBacking.enabled && !secondBacking.enabled,
                "Changing terminals must release the old backing before hiding the new one.");
            TerminalCreditsReadout.Hide(null);
            Assert(!second.topRightText.enabled, "A missing terminal must release the previous balance to its original state.");
            Assert(secondBacking.enabled, "A missing terminal must restore the backing independently of the disabled balance.");

            foreach (var parent in new UnityEngine.Transform[] { null, new UnityEngine.Transform() })
            {
                first.topRightText.transform.parent = parent;
                TerminalCreditsReadout.Hide(first);
                Assert(!first.topRightText.enabled, "A missing parent or backing Graphic must not prevent hiding the balance.");
                TerminalCreditsReadout.Restore();
                Assert(first.topRightText.enabled, "A missing parent or backing Graphic must not prevent restoring the balance.");
            }
        }

        private static Terminal NewTerminal(out Graphic backing)
        {
            backing = new Graphic();
            var terminal = new Terminal { topRightText = new TMPro.TMP_Text() };
            terminal.topRightText.transform.parent = backing.transform;
            return terminal;
        }

        private static TerminalIdleInputs Idle(bool statusChanged = false, bool overwritten = false)
        {
            return new TerminalIdleInputs(true, false, false, statusChanged, overwritten);
        }

        private static TerminalIdleInputs InUse(bool statusChanged = false, bool overwritten = false)
        {
            return new TerminalIdleInputs(true, true, false, statusChanged, overwritten);
        }

        private static TerminalIdleInputs App(bool statusChanged = false, bool overwritten = false)
        {
            return new TerminalIdleInputs(true, false, true, statusChanged, overwritten);
        }

        private static TerminalIdleInputs Off(bool inUse = false, bool appOwns = false, bool statusChanged = false, bool overwritten = false)
        {
            return new TerminalIdleInputs(false, inUse, appOwns, statusChanged, overwritten);
        }

        private static void AssertHidden(Terminal terminal, Graphic backing, string message)
        {
            Assert(!terminal.topRightText.enabled && !backing.enabled,
                message + " (numeral enabled=" + terminal.topRightText.enabled + ", backing enabled=" + backing.enabled + ")");
        }

        private static void AssertShown(Terminal terminal, Graphic backing, string message)
        {
            Assert(terminal.topRightText.enabled && backing.enabled,
                message + " (numeral enabled=" + terminal.topRightText.enabled + ", backing enabled=" + backing.enabled + ")");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(message + " Expected " + expected + ", got " + actual + ".");
        }
    }
}
