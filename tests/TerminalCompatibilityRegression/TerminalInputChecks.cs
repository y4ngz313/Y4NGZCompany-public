using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class TerminalInputChecks
    {
        internal static void Run()
        {
            TabOnlyEntersTyped();
            EnterInTypedSubmitsTextUnchanged();
            EscapeQuitsAtRootAndBacksOutElsewhere();
            ArrowsNeverType();
            KeywordsClassifyLguIntoOtherNotVerbNounPair();
            DisabledSwitchLeavesEveryHookInert();
            HandoffReturnsToMenuWhenExternalAppCloses();
            EscapeCancelOrQuitNeverSubmits();
            ExternalAppOpenedAfterSubmitHandsOffAndReturns();
            FocusLossNeverSubmits();
            ArmedPageSubmitIsTheOnlyNonEnterPath();
        }

        private static void TabOnlyEntersTyped()
        {
            const string row = "[S3-R1 TabOnlyEntersTyped]";
            var machine = new TerminalInputMachine();
            Equal(TerminalInputCommand.ShowMenu, machine.Begin(true), row + " Enabled begin must show the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " Enabled begin must own menu input");
            Equal(TerminalInputCommand.ShowBar, machine.Key(TerminalKey.Tab, true), row + " Tab must open the bar");
            Equal(TerminalInputState.Typed, machine.State, row + " Tab must enter typing");
            Equal(TerminalTypedBackdrop.Menu, machine.Backdrop, row + " Tab must retain the menu backdrop");
            Equal(string.Empty, machine.BarText, row + " Tab must start an empty bar");

            foreach (char starter in new[] { 'h', '7' })
            {
                machine = new TerminalInputMachine();
                machine.Begin(true);
                Equal(TerminalInputCommand.None, machine.TypeChar(starter), row + " A letter or digit must not open the bar");
                Equal(TerminalInputState.Menu, machine.State, row + " A letter or digit must leave menu ownership intact");
                Equal(string.Empty, machine.BarText, row + " A letter or digit must not create bar text from the menu");
            }

            machine = new TerminalInputMachine();
            machine.Begin(true);
            foreach (char whitespace in new[] { ' ', '\t' })
            {
                Equal(TerminalInputCommand.None, machine.TypeChar(whitespace), row + " Whitespace must not start typing");
                Equal(TerminalInputState.Menu, machine.State, row + " Whitespace must leave menu ownership intact");
                Equal(string.Empty, machine.BarText, row + " Whitespace must not create bar text from the menu");
            }
        }

        private static void EnterInTypedSubmitsTextUnchanged()
        {
            const string row = "[S3-R2 EnterInTypedSubmitsTextUnchanged]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            const string text = "Buy Shovel 2";
            Equal(TerminalInputCommand.ShowBar, machine.Key(TerminalKey.Tab, true), row + " Tab must open the bar for the command");
            foreach (char c in text)
                Equal(TerminalInputCommand.ShowBar, machine.TypeChar(c), row + " Each command character must enter the bar");

            Equal(TerminalInputCommand.SubmitToVanilla, machine.Key(TerminalKey.Enter, true), row + " Enter must submit typed text");
            Assert(string.Equals(text, machine.SubmitText, StringComparison.Ordinal), row + " Submission must preserve exact case and spaces");
            Assert(machine.SubmitPending, row + " The typed submission must await vanilla's result");
            Equal(TerminalInputState.Typed, machine.State, row + " Enter must retain typing until vanilla resolves");
            Equal(TerminalInputCommand.ShowVanillaPage, machine.Resolve(TerminalSubmitOutcome.VanillaPage), row + " A vanilla result page must remain visible");
            Equal(TerminalInputState.Typed, machine.State, row + " A vanilla page must retain typed input");
            Equal(TerminalTypedBackdrop.VanillaPage, machine.Backdrop, row + " The bar must overlay vanilla's page");
            Equal(string.Empty, machine.BarText, row + " Resolving a page must clear the submitted bar");
            Assert(!machine.SubmitPending, row + " Resolving a page must finish the pending submission");
            Equal(string.Empty, machine.SubmitText, row + " Resolved text must not remain pending");

            machine.Begin(true);
            machine.Key(TerminalKey.Tab, true);
            foreach (char c in "help") machine.TypeChar(c);
            Equal(TerminalInputCommand.ShowBar, machine.Erase(1), row + " Erasure must redraw the bar");
            Equal("hel", machine.BarText, row + " Erasure must remove exactly one trailing character");

            machine.Begin(true);
            machine.Key(TerminalKey.Tab, true);
            Equal(TerminalInputCommand.None, machine.Key(TerminalKey.Enter, true), row + " An empty bar must not submit");
            Assert(!machine.SubmitPending, row + " An empty bar must not create a pending submission");

            machine.Begin(true);
            Equal(TerminalInputCommand.SubmitToVanilla, machine.RunKeyword("lategame store"), row + " A menu command must submit to vanilla");
            Assert(string.Equals("lategame store", machine.SubmitText, StringComparison.Ordinal), row + " Menu command text must remain exact");
            Assert(machine.SubmitPending, row + " A menu command must await vanilla's result");
        }

        private static void EscapeQuitsAtRootAndBacksOutElsewhere()
        {
            const string row = "[S3-R3 EscapeQuitsAtRootAndBacksOutElsewhere]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            Equal(TerminalInputCommand.Quit, machine.Key(TerminalKey.Escape, true), row + " Escape at the menu root must quit");
            Equal(TerminalInputCommand.Back, machine.Key(TerminalKey.Escape, false), row + " Escape in a submenu must go back");
            Equal(TerminalInputCommand.Back, machine.Key(TerminalKey.Backspace, false), row + " Backspace in a submenu must go back");
            Equal(TerminalInputCommand.None, machine.Key(TerminalKey.Backspace, true), row + " Backspace at the root must never quit");

            machine.Key(TerminalKey.Tab, true);
            machine.TypeChar('a');
            machine.TypeChar('b');
            Equal(TerminalInputCommand.ShowMenu, machine.Key(TerminalKey.Escape, true), row + " Escape while typing must return to the menu, not quit");
            Equal(TerminalInputState.Menu, machine.State, row + " Escape must restore menu input");
            Equal(string.Empty, machine.BarText, row + " Escape must discard the typed bar");

            machine.RunKeyword("help");
            machine.Resolve(TerminalSubmitOutcome.VanillaPage);
            Equal(TerminalInputCommand.ShowMenu, machine.Key(TerminalKey.Escape, true), row + " Escape from a vanilla backdrop must show the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " Escape from a vanilla page must restore menu input");
            Equal(TerminalTypedBackdrop.Menu, machine.Backdrop, row + " Escape must discard the vanilla backdrop");

            machine.Key(TerminalKey.Tab, true);
            Equal(TerminalInputCommand.ShowMenu, machine.Key(TerminalKey.Tab, true), row + " Tab must leave an empty typed bar");
            Equal(TerminalInputState.Menu, machine.State, row + " Tab from an empty bar must restore menu input");
            machine.Key(TerminalKey.Tab, true);
            machine.TypeChar('x');
            Equal(TerminalInputCommand.None, machine.Key(TerminalKey.Tab, true), row + " Tab must not discard nonempty typed input");
            Equal(TerminalInputState.Typed, machine.State, row + " Tab with text must retain typing");
            Equal("x", machine.BarText, row + " Tab with text must preserve the bar");
        }

        private static void ArrowsNeverType()
        {
            const string row = "[S3-R4 ArrowsNeverType]";
            TerminalKey[] arrows = { TerminalKey.Up, TerminalKey.Down, TerminalKey.Left, TerminalKey.Right };
            TerminalInputCommand[] commands =
            {
                TerminalInputCommand.MoveUp, TerminalInputCommand.MoveDown,
                TerminalInputCommand.PageLeft, TerminalInputCommand.PageRight,
            };
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            for (int i = 0; i < arrows.Length; i++)
            {
                Equal(commands[i], machine.Key(arrows[i], true), row + " Menu arrow command changed: " + arrows[i]);
                Equal(TerminalInputState.Menu, machine.State, row + " Arrows must not leave menu navigation");
                Equal(string.Empty, machine.BarText, row + " Menu arrows must not add typed characters");
            }

            machine.Key(TerminalKey.Tab, true);
            machine.TypeChar('a');
            machine.TypeChar('b');
            foreach (TerminalKey arrow in arrows)
            {
                Equal(TerminalInputCommand.None, machine.Key(arrow, true), row + " Typed arrows must not navigate the menu: " + arrow);
                Equal("ab", machine.BarText, row + " Typed arrows must not alter the bar");
                Equal(TerminalInputState.Typed, machine.State, row + " Typed arrows must retain typing");
            }
        }

        private static void KeywordsClassifyLguIntoOtherNotVerbNounPair()
        {
            const string row = "[S3-R5 KeywordsClassifyLguIntoOtherNotVerbNounPair]";
            TerminalKeywordInfo[] keywords =
            {
                new TerminalKeywordInfo("moons", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
                new TerminalKeywordInfo("store", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
                new TerminalKeywordInfo("help", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
                new TerminalKeywordInfo("buy", isVerb: true, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("shovel", isVerb: false, hasDefaultVerb: true,
                    isCompatibleNoun: true, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("deploy", isVerb: true, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("drone", isVerb: false, hasDefaultVerb: true,
                    isCompatibleNoun: true, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("turret", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: true, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("relic", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("view", isVerb: true, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("monitor", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: true, hasResult: false, accessesTerminalObject: false),
                new TerminalKeywordInfo("a1", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: true),
                new TerminalKeywordInfo("lategame", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
            };
            TerminalKeywordCatalog catalog = TerminalKeywordClassifier.Classify(keywords, new[] { "lgu", "LateGame" }, false);
            foreach (string word in catalog.Other)
            {
                Assert(!string.Equals(word, "deploy", StringComparison.OrdinalIgnoreCase),
                    row + " OTHER must not offer the modded deploy verb as a standalone command");
                Assert(!string.Equals(word, "drone", StringComparison.OrdinalIgnoreCase),
                    row + " OTHER must not offer the modded drone noun with a default verb");
                Assert(!string.Equals(word, "turret", StringComparison.OrdinalIgnoreCase),
                    row + " OTHER must not offer the modded turret noun without its own result");
                Assert(!string.Equals(word, "relic", StringComparison.OrdinalIgnoreCase),
                    row + " OTHER must not offer a result-less noun that vanilla cannot run alone");
            }
            EqualSequence(new[] { "lategame", "lgu" }, catalog.Other,
                row + " OTHER must contain only de-duplicated LGU commands, not buy/shovel/deploy/drone/turret/view/monitor/help/a1");
            Assert(catalog.Has(TerminalMenuPage.Moons), row + " The moons keyword must expose Moons");
            Assert(catalog.Has(TerminalMenuPage.Store), row + " The store keyword must expose Store");
            Assert(catalog.Has(TerminalMenuPage.ViewMonitor), row + " The view verb and monitor noun must expose View Monitor");
            Assert(catalog.Has(TerminalMenuPage.ShipUpgrades), row + " Our Ship Upgrades page must always be available");
            Assert(catalog.Has(TerminalMenuPage.Other), row + " Foreign commands must expose Other");
            Assert(!catalog.Has(TerminalMenuPage.Bestiary), row + " A missing bestiary keyword must not expose Bestiary");
            Assert(!catalog.Has(TerminalMenuPage.Contracts), row + " An unpublished contracts provider must not expose Contracts");
            Equal("view monitor", catalog.SubmitWord(TerminalMenuPage.ViewMonitor), row + " View Monitor must submit the combined verb and noun");

            TerminalKeywordInfo[] contractKeyword =
            {
                new TerminalKeywordInfo("contractlist", isVerb: false, hasDefaultVerb: false,
                    isCompatibleNoun: false, hasResult: true, accessesTerminalObject: false),
            };
            catalog = TerminalKeywordClassifier.Classify(contractKeyword, Array.Empty<string>(), true);
            Assert(catalog.Has(TerminalMenuPage.Contracts), row + " A published provider and contractlist must expose Contracts");
            Equal("contractlist", catalog.SubmitWord(TerminalMenuPage.Contracts), row + " Contracts must use the renderer-independent command");
            EqualSequence(Array.Empty<string>(), catalog.Other, row + " The Contracts page word must not also appear in OTHER");
            catalog = TerminalKeywordClassifier.Classify(contractKeyword, Array.Empty<string>(), false);
            Assert(!catalog.Has(TerminalMenuPage.Contracts), row + " The keyword alone must not expose Contracts without its provider");
            EqualSequence(Array.Empty<string>(), catalog.Other, row + " An unpublished Contracts page word must stay out of OTHER");
        }

        private static void DisabledSwitchLeavesEveryHookInert()
        {
            const string row = "[S3-R6 DisabledSwitchLeavesEveryHookInert]";
            foreach (TerminalHook hook in Enum.GetValues(typeof(TerminalHook)))
            {
                Assert(!TerminalInputMachine.Acts(hook, false, TerminalInputState.Inactive, TerminalHandoffReason.None),
                    row + " A disabled inactive session must not act on " + hook);
                Assert(!TerminalInputMachine.Acts(hook, false, TerminalInputState.Handoff, TerminalHandoffReason.Disabled),
                    row + " A disabled handoff must not act on " + hook);
            }

            var machine = new TerminalInputMachine();
            Equal(TerminalInputCommand.None, machine.Begin(false), row + " A disabled begin must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " A disabled begin must remain inactive");
            foreach (TerminalKey key in Enum.GetValues(typeof(TerminalKey)))
            {
                Equal(TerminalInputCommand.None, machine.Key(key, true), row + " Inactive keys must do nothing: " + key);
                Equal(TerminalInputState.Inactive, machine.State, row + " Keys must not re-arm an inactive session");
            }
            Equal(TerminalInputCommand.None, machine.TypeChar('h'), row + " Inactive text entry must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " Text must not re-arm an inactive session");
            Equal(TerminalInputCommand.None, machine.Erase(1), row + " Inactive erasure must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " Erasure must not re-arm an inactive session");
            Equal(TerminalInputCommand.None, machine.RunKeyword("help"), row + " Inactive menu commands must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " Commands must not re-arm an inactive session");
            Equal(TerminalInputCommand.None, machine.Resolve(TerminalSubmitOutcome.VanillaPage), row + " An inactive result must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " Results must not re-arm an inactive session");
            Equal(TerminalInputCommand.None, machine.PollExternalApp(true, false), row + " An inactive external-app poll must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " App polling must not re-arm an inactive session");
            Equal(TerminalInputCommand.None, machine.Tick(false), row + " An inactive disabled tick must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " A disabled tick must not re-arm an inactive session");

            machine.Begin(true);
            Equal(TerminalInputCommand.HandOff, machine.Tick(false), row + " Switching off during a session must release input");
            Equal(TerminalInputState.Handoff, machine.State, row + " Switching off must enter handoff");
            Equal(TerminalHandoffReason.Disabled, machine.HandoffReason, row + " Switching off must make the handoff permanent for this session");
            foreach (TerminalHook hook in Enum.GetValues(typeof(TerminalHook)))
                Assert(!machine.Acts(hook, false), row + " The instance gate must stay inert after disabling: " + hook);

            for (int i = 0; i < 200; i++)
            {
                Equal(TerminalInputCommand.None, machine.Resolve(TerminalSubmitOutcome.VanillaPage), row + " A late result must not re-arm a disabled session");
                Equal(TerminalInputCommand.None, machine.PollExternalApp(false, false), row + " App-close polling must not re-arm a disabled session");
                Equal(TerminalInputState.Handoff, machine.State, row + " Disabled ownership must remain handed off");
                Equal(TerminalHandoffReason.Disabled, machine.HandoffReason, row + " Disabled handoff must not become recoverable");
            }

            foreach (TerminalHook hook in new[] { TerminalHook.PressEsc, TerminalHook.TextChanged, TerminalHook.OnSubmit })
                Assert(TerminalInputMachine.Acts(hook, true, TerminalInputState.Menu, TerminalHandoffReason.None),
                    row + " Enabled menu ownership must still allow " + hook);
        }

        private static void HandoffReturnsToMenuWhenExternalAppCloses()
        {
            const string row = "[S3-R7 HandoffReturnsToMenuWhenExternalAppCloses]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            machine.RunKeyword("lategame");
            Equal(TerminalInputCommand.HandOff, machine.Resolve(TerminalSubmitOutcome.ExternalApp), row + " External apps must receive input ownership");
            Equal(TerminalInputState.Handoff, machine.State, row + " An external app must put the session in handoff");
            Equal(TerminalHandoffReason.ExternalApp, machine.HandoffReason, row + " An external app handoff must remain recoverable");
            Equal(TerminalInputCommand.None, machine.PollExternalApp(true, false), row + " An open external app must retain input");
            Equal(TerminalInputCommand.ShowMenu, machine.PollExternalApp(false, false), row + " Closing a seen-open app must return immediately to the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " Closing the external app must restore menu ownership");

            machine = new TerminalInputMachine();
            machine.Begin(true);
            machine.RunKeyword("lategame");
            machine.Resolve(TerminalSubmitOutcome.ExternalApp);
            for (int poll = 1; poll <= 119; poll++)
            {
                Equal(TerminalInputCommand.None, machine.PollExternalApp(false, false), row + " A never-opened app must get its full opening window, poll " + poll);
                Equal(TerminalInputState.Handoff, machine.State, row + " The opening window must retain handoff ownership");
            }
            Equal(TerminalInputCommand.ShowMenu, machine.PollExternalApp(false, false), row + " The 120th closed poll must recover from an app that never opened");
            Equal(TerminalInputState.Menu, machine.State, row + " Opening timeout must restore menu ownership");

            machine.Begin(true);
            machine.Key(TerminalKey.Tab, true);
            machine.TypeChar('y');
            machine.Key(TerminalKey.Enter, true);
            Equal(TerminalInputCommand.HandOff, machine.Resolve(TerminalSubmitOutcome.InputOwningNode), row + " Vanilla confirmation nodes must receive input ownership");
            Equal(TerminalInputState.Handoff, machine.State, row + " A confirmation node must put the session in handoff");
            Equal(TerminalHandoffReason.InputOwningNode, machine.HandoffReason, row + " A confirmation handoff must accept later vanilla outcomes");
            Equal(TerminalInputCommand.ShowMenu, machine.Resolve(TerminalSubmitOutcome.ShortResponse), row + " Ending vanilla's confirmation chain must restore the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " A completed confirmation chain must restore menu ownership");
        }

        private static void EscapeCancelOrQuitNeverSubmits()
        {
            const string row = "[S3-R8 EscapeCancelOrQuitNeverSubmits]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            Equal(TerminalInputCommand.None, machine.EndEdit(canceled: true, terminalInUse: true, atRoot: true, submitKeyPressed: true),
                row + " Escape cancellation must not open the selected menu row");
            Equal(TerminalInputState.Menu, machine.State, row + " Escape cancellation must retain menu ownership");
            Equal(TerminalInputCommand.None, machine.EndEdit(false, false, true, true),
                row + " Quitting must not open the selected menu row");
            Equal(TerminalInputState.Menu, machine.State, row + " Quitting must not change menu ownership");
            Equal(TerminalInputCommand.OpenSelected, machine.EndEdit(false, true, true, true),
                row + " Enter must still open the selected menu row");

            machine.Key(TerminalKey.Tab, true);
            foreach (char c in "help") machine.TypeChar(c);
            Equal(TerminalInputCommand.None, machine.EndEdit(true, true, false, true),
                row + " Escape cancellation must not submit typed text");
            Equal(TerminalInputState.Typed, machine.State, row + " Escape cancellation must retain typed ownership");
            Equal("help", machine.BarText, row + " Escape cancellation must preserve the typed bar");
            Assert(!machine.SubmitPending, row + " Escape cancellation must not create a pending submission");
            Equal(string.Empty, machine.SubmitText, row + " Escape cancellation must leave no text awaiting submission");
            Equal(TerminalInputCommand.SubmitToVanilla, machine.EndEdit(false, true, false, true),
                row + " Enter must still submit typed text");
            Equal("help", machine.SubmitText, row + " Enter must submit the unchanged typed text");
        }

        private static void FocusLossNeverSubmits()
        {
            const string row = "[S5-R8 FocusLossNeverSubmits]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            Equal(TerminalInputCommand.None, machine.EndEdit(canceled: false, terminalInUse: true, atRoot: true, submitKeyPressed: false),
                row + " Focus loss must not open the selected menu row");
            Equal(TerminalInputState.Menu, machine.State, row + " Focus loss must retain menu ownership");
            Assert(!machine.SubmitPending, row + " Focus loss in the menu must not create a pending submission");
            Equal(string.Empty, machine.SubmitText, row + " Focus loss in the menu must leave no text awaiting submission");

            machine.Key(TerminalKey.Tab, true);
            foreach (char c in "help") machine.TypeChar(c);
            Equal(TerminalInputCommand.None, machine.EndEdit(false, true, false, false),
                row + " Focus loss must not submit the typed bar");
            Equal(TerminalInputState.Typed, machine.State, row + " Focus loss must retain typed ownership");
            Equal("help", machine.BarText, row + " Focus loss must preserve the typed bar");
            Assert(!machine.SubmitPending, row + " Focus loss while typing must not create a pending submission");
            Equal(string.Empty, machine.SubmitText, row + " Focus loss while typing must leave no text awaiting submission");

            machine.Begin(true);
            Equal(TerminalInputCommand.OpenSelected, machine.EndEdit(false, true, true, true),
                row + " The submit key must still open the selected menu row");
            machine.Key(TerminalKey.Tab, true);
            foreach (char c in "help") machine.TypeChar(c);
            Equal(TerminalInputCommand.SubmitToVanilla, machine.EndEdit(false, true, false, true),
                row + " The submit key must still submit the typed bar");
            Equal("help", machine.SubmitText, row + " The submit key must submit the unchanged typed text");
        }

        private static void ArmedPageSubmitIsTheOnlyNonEnterPath()
        {
            const string row = "[S5-R8b ArmedPageSubmitIsTheOnlyNonEnterPath]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            Assert(machine.ArmPageSubmit("deny"), row + " The menu must arm a page submit");
            Equal(TerminalInputCommand.SubmitToVanilla, machine.EndEdit(false, true, false, false),
                row + " An armed page submit must reach vanilla without the submit key");
            Equal("deny", machine.SubmitText, row + " The page submit must reach vanilla unchanged");
            Assert(machine.SubmitPending, row + " The page submit must await vanilla's result");
            Equal(TerminalInputCommand.None, machine.EndEdit(false, true, false, false),
                row + " A page submit is single use: the next plain end-edit must not submit");
            Assert(!machine.DisarmPageSubmit(), row + " The end-edit must have taken the page submit");
            Equal(TerminalInputCommand.ShowMenu, machine.Resolve(TerminalSubmitOutcome.RenderedPage),
                row + " The page's result must return to the menu");
            Equal(TerminalInputCommand.None, machine.EndEdit(false, true, false, false),
                row + " After the page submit resolves, focus loss must still not submit");
            Assert(!machine.SubmitPending, row + " A used page submit must leave nothing pending");

            // Back on Escape: the driver submits in the frame whose Escape cancelled the edit.
            machine.Begin(true);
            machine.ArmPageSubmit("deny");
            Equal(TerminalInputCommand.SubmitToVanilla, machine.EndEdit(true, true, false, false),
                row + " Escape's cancel in the same frame must not block the armed page submit");
            Equal("deny", machine.SubmitText, row + " The page submit after Escape must reach vanilla unchanged");

            machine.Begin(true);
            machine.ArmPageSubmit("deny");
            Equal(TerminalInputCommand.None, machine.EndEdit(false, false, false, false),
                row + " Quitting must not submit an armed page submit");
            Equal(TerminalInputCommand.None, machine.EndEdit(false, true, false, false),
                row + " Quitting must use up the page submit");
            Assert(!machine.SubmitPending, row + " A page submit dropped by quitting must leave nothing pending");
        }

        private static void ExternalAppOpenedAfterSubmitHandsOffAndReturns()
        {
            const string row = "[S3-R9 ExternalAppOpenedAfterSubmitHandsOffAndReturns]";
            var machine = new TerminalInputMachine();
            machine.Begin(true);
            Equal(TerminalInputCommand.HandOff, machine.ExternalAppDetected(), row + " An app found open over the menu must receive input ownership");
            Equal(TerminalInputState.Handoff, machine.State, row + " An app found open over the menu must put the session in handoff");
            Equal(TerminalHandoffReason.ExternalApp, machine.HandoffReason, row + " An app found open must be a recoverable external-app handoff");
            Equal(TerminalInputCommand.None, machine.PollExternalApp(true, false), row + " The open app must retain input");
            Equal(TerminalInputCommand.ShowMenu, machine.PollExternalApp(false, false), row + " Closing the app must return to the menu without the opening timeout");
            Equal(TerminalInputState.Menu, machine.State, row + " Closing the app must restore menu ownership");

            machine.Begin(true);
            machine.Key(TerminalKey.Tab, true);
            foreach (char c in "abc") machine.TypeChar(c);
            Equal(TerminalInputCommand.HandOff, machine.ExternalAppDetected(), row + " An app found open over the typed bar must receive input ownership");
            Equal(string.Empty, machine.BarText, row + " Handing the typed bar to an app must clear the bar");
            Equal(TerminalInputCommand.ShowMenu, machine.PollExternalApp(false, false), row + " An app found open counts as seen open, so its first closed poll must return to the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " The first closed poll must restore menu ownership");

            machine.Begin(true);
            machine.Key(TerminalKey.Tab, true);
            machine.TypeChar('y');
            machine.Key(TerminalKey.Enter, true);
            machine.Resolve(TerminalSubmitOutcome.InputOwningNode);
            Equal(TerminalInputCommand.None, machine.ExternalAppDetected(), row + " An app found during a vanilla prompt must not take input from it");
            Equal(TerminalHandoffReason.InputOwningNode, machine.HandoffReason, row + " An app found during a vanilla prompt must leave the handoff reason unchanged");

            machine = new TerminalInputMachine();
            Equal(TerminalInputCommand.None, machine.ExternalAppDetected(), row + " An app found without a session must do nothing");
            Equal(TerminalInputState.Inactive, machine.State, row + " An app found without a session must not arm one");

            machine.Begin(true);
            machine.ExternalAppDetected();
            Equal(TerminalInputCommand.None, machine.PollExternalApp(false, true), row + " A confirmation the app left must not bring the menu back");
            Equal(TerminalInputState.Handoff, machine.State, row + " A confirmation the app left must keep the handoff");
            Equal(TerminalHandoffReason.InputOwningNode, machine.HandoffReason, row + " A confirmation the app left must belong to vanilla's input chain");
            Equal(TerminalInputCommand.ShowMenu, machine.Resolve(TerminalSubmitOutcome.ShortResponse), row + " Answering the confirmation must return to the menu");
            Equal(TerminalInputState.Menu, machine.State, row + " Answering the confirmation must restore menu ownership");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + "\nExpected: " + expected + "\nActual: " + actual);
        }

        private static void EqualSequence(IReadOnlyList<string> expected, IReadOnlyList<string> actual, string message)
        {
            Equal(expected.Count, actual.Count, message + " (command count)");
            for (int i = 0; i < expected.Count; i++)
                Equal(expected[i], actual[i], message + " (command " + i + ")");
        }
    }
}
