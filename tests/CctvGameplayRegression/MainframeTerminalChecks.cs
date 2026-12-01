using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1741 J: the physical mainframe terminal. The page state machine, command parser, page text and
/// board are compiled in from src unchanged; a fake port stands in for MainframeSupport, so every
/// row sees exactly what the terminal asks of the server and what it shows in reply. The last row
/// reads the built LethalCCTV.dll and proves the cloned ship-terminal screen never writes to the
/// ship's Terminal.
/// </summary>
internal static class MainframeTerminalChecks
{
    private static readonly Regex Markup = new Regex("</?(link|mark|color|noparse|size)[^>]*>", RegexOptions.Compiled);

    internal static void Run(string root)
    {
        PageTransitionsFollowTheServer();
        CorrectGuessStillWaitsForTheServer();
        StaleEventsAreIgnored();
        ObserverCannotPlay();
        PendingRequestCannotClaimAnotherPlayersGame();
        RefusedOrSilentBeginFreesThePrompt();
        LeavingCancelsOnlyOwnGame();
        LeavingBeforeBeginCancelsLateOwnedGame();
        EnterOnlySubmitsOncePerFrame();
        IntercomSourcesReleaseIndependently();
        IntercomPageRejectsEveryCharacter();
        IntercomStatusLineReplacesTalkText();
        MainframeTerminalInputChecks.Run(root);
        MenuRowsAndLabels();
        CommandParsing();
        BoardIsDeterministicAndPrintsExactly();
        GamePageShape();
        PagesNeverWriteShipTerminal(root);
        Console.WriteLine("Mainframe terminal checks passed.");
    }

    // Locked -> game -> OS menu -> action game -> result -> lockout -> menu: each step only on a server event.
    private static void PageTransitionsFollowTheServer()
    {
        var port = new FakePort();
        var flow = new MainframeTerminalFlow(port);
        flow.BeginSession(0f, hacked: false, lockedOut: false);
        Check(flow.Page == MainframeTerminalPage.Boot, "A new session must open on the boot banner");
        flow.Tick(MainframeTerminalFlow.BootSeconds + 0.1f, false, false);
        Check(flow.Page == MainframeTerminalPage.Locked, "The boot banner must give way to the locked status page when not logged in");

        flow.Submit("login", 2f);
        Check(port.Begins.SequenceEqual(new[] { MainframeAction.Login }), "LOGIN must ask the server to begin the login game");
        Check(flow.Page == MainframeTerminalPage.Locked, "The terminal must not open a board before the server sends one");
        flow.Submit("login", 2.1f);
        Check(port.Begins.Count == 1, "A second LOGIN while the first is pending must not send another request");

        MainframePasswordBoard login = MainframePasswordBoard.Generate(11, MainframeActionDifficulty.Easy);
        flow.OnActionBegan(MainframeAction.Login, 7, login, MainframeActionDifficulty.Easy, isLocalSession: true);
        Check(flow.Page == MainframeTerminalPage.Game && flow.Game.Owned, "The requested board must open as this peer's game");
        Check(flow.Game.AttemptsLeft == MainframeTerminalFlow.StartingAttempts, "A new game must show four attempts");

        string dud = login.Words.First(w => w != login.Answer);
        flow.Submit(dud.ToLowerInvariant(), 3f);
        Check(port.Words.Count == 1 && port.Words[0] == (MainframeAction.Login, 7u, dud),
            "A typed board word must go to the server with the game's token, upper-cased");
        int likeness = MainframePasswordBoard.Likeness(dud, login.Answer);
        flow.OnActionAttempt(MainframeAction.Login, 7, 3, likeness, dud);
        Check(flow.Game.AttemptsLeft == 3, "The server's attempt count must replace the shown one");
        Check(flow.Game.Log.Contains(">" + likeness + "/5 correct."), "The likeness line must print what the server reported");

        MainframeTerminalTarget bracket = flow.Game.Layout.Targets.FirstOrDefault(t => t.IsBracket);
        Check(bracket.LinkId != null, "The seed-11 easy board must print a bracket pair for this row");
        flow.Submit(login.RowAddresses[bracket.Row].ToLowerInvariant(), 3.5f);
        Check(port.Brackets.Count == 1 && port.Brackets[0] == (MainframeAction.Login, 7u, bracket.Index),
            "Typing a row address must use the first bracket pair printed on that row");
        flow.OnBracketUsed(MainframeAction.Login, 7, bracket.Index, login.Brackets[bracket.Index].Effect, 4);
        Check(!flow.Game.IsBracketLive(bracket.Index), "A used bracket pair must stop being offered");

        flow.OnActionCompleted(MainframeAction.Login, 7, true, null, 5f);
        Check(flow.Page == MainframeTerminalPage.Menu && flow.Hacked, "A server-confirmed login must open the OS menu");

        flow.Submit("2", 6f);
        Check(port.Begins.Last() == MainframeAction.SecurityOff, "Menu row 2 must ask the server for SECURITY OFF");
        MainframePasswordBoard hard = MainframePasswordBoard.Generate(12, MainframeActionDifficulty.Hard);
        flow.OnActionBegan(MainframeAction.SecurityOff, 8, hard, MainframeActionDifficulty.Hard, isLocalSession: true);
        Check(flow.Page == MainframeTerminalPage.Game, "The action's own password board must open");

        flow.OnActionCompleted(MainframeAction.SecurityOff, 8, false, "Trace detected", 7f);
        Check(flow.Page == MainframeTerminalPage.Result && !flow.ResultSuccess, "A failed action must show its result page");
        flow.OnLockoutChanged(60f);
        Check(flow.Page == MainframeTerminalPage.Lockout, "The server's lockout must replace the result page");
        string lockout = Visible(MainframeTerminalScreens.Build(flow, new MainframeTerminalSnapshot { LockoutSeconds = 59.2f }));
        Check(lockout.Contains("RETRY IN 60s"), "The lockout page must count down the server's remaining seconds, rounded up");
        Check(lockout.Contains("TRACE DETECTED"), "The lockout page must say why the terminal locked");

        int begins = port.Begins.Count;
        flow.Submit("1", 8f);
        Check(port.Begins.Count == begins && flow.Page == MainframeTerminalPage.Lockout, "Nothing may start while locked out");
        flow.Tick(30f, hacked: true, lockedOut: true);
        Check(flow.Page == MainframeTerminalPage.Lockout, "The lockout page must hold while the server says locked");
        flow.OnLockoutChanged(0f);
        Check(flow.Page == MainframeTerminalPage.Menu, "When the lockout ends a logged-in terminal must return to the menu");
        Check(!Visible(MainframeTerminalScreens.Build(flow, default)).Contains("TRACE DETECTED"),
            "The lockout reason must not outlive the lockout");
    }

    // Nothing decides success locally: even the answer only goes to the server.
    private static void CorrectGuessStillWaitsForTheServer()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = OwnedLoginGame(port, 21, 4, out MainframePasswordBoard board);
        flow.Submit(board.Answer, 3f);
        Check(port.Words.Count == 1 && port.Words[0].Word == board.Answer, "The answer must be sent to the server like any other word");
        Check(flow.Page == MainframeTerminalPage.Game && !flow.Hacked, "The terminal must not log in on its own when the answer is typed");

        flow.Submit(board.Words.First(w => w != board.Answer), 3.1f);
        Check(port.Words.Count == 1, "A second word while the server has not answered must not be sent");
    }

    private static void StaleEventsAreIgnored()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = OwnedLoginGame(port, 31, 4, out _);
        flow.OnActionCompleted(MainframeAction.Login, 99, true, null, 4f);
        Check(flow.Page == MainframeTerminalPage.Game && !flow.Hacked, "A completion for another token must not end this game");
        flow.OnActionAttempt(MainframeAction.Login, 99, 1, 0, "WRONG");
        Check(flow.Game.AttemptsLeft == MainframeTerminalFlow.StartingAttempts, "An attempt for another token must not change this game");
        flow.OnActionCompleted(MainframeAction.ScrapScan, 4, true, null, 4f);
        Check(flow.Page == MainframeTerminalPage.Game, "A completion for another action must not end this game");
    }

    private static void ObserverCannotPlay()
    {
        var port = new FakePort();
        var flow = new MainframeTerminalFlow(port);
        MainframePasswordBoard board = MainframePasswordBoard.Generate(41, MainframeActionDifficulty.Easy);
        flow.OnActionBegan(MainframeAction.Login, 5, board, MainframeActionDifficulty.Easy, isLocalSession: false);
        Check(flow.Page == MainframeTerminalPage.Game && !flow.Game.Owned, "Another player's game must show on the idle screen, not owned");

        flow.BeginSession(1f, hacked: false, lockedOut: false);
        Check(flow.Page == MainframeTerminalPage.Game && flow.Notice == "TERMINAL IN USE",
            "Sitting down during another player's game must show that game, marked in use");
        flow.Submit(board.Answer, 2f);
        flow.Submit("", 2.1f);
        Check(port.Words.Count == 0 && port.Brackets.Count == 0, "An observer must not be able to guess or use brackets");
        flow.EndSession();
        Check(port.Cancels.Count == 0, "Leaving must not cancel a game this peer does not own");
    }

    private static void PendingRequestCannotClaimAnotherPlayersGame()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = LockedSession(port);
        flow.Submit("login", 2f);
        MainframePasswordBoard board = MainframePasswordBoard.Generate(41, MainframeActionDifficulty.Easy);
        flow.OnActionBegan(MainframeAction.Login, 5, board, MainframeActionDifficulty.Easy, isLocalSession: false);
        Check(!flow.Game.Owned && flow.Notice == "TERMINAL IN USE",
            "A pending LOGIN must not claim another player's broadcast board");
        flow.Submit(board.Answer, 3f);
        MainframeTerminalTarget bracket = flow.Game.Layout.Targets.First(t => t.IsBracket);
        flow.ActivateLink(bracket.LinkId, 3.1f);
        flow.OnActionCompleted(MainframeAction.Login, 0, false, "IN USE", 3.2f);
        Check(!flow.PendingBegin && flow.Game != null && !flow.Game.Owned,
            "A contention refusal must retire our pending request without hiding the observer board");
        flow.EndSession();
        Check(port.Words.Count == 0 && port.Brackets.Count == 0 && port.Cancels.Count == 0,
            "A competing requester must not guess, use a bracket or cancel another player's game");
        flow.OnActionCompleted(MainframeAction.Login, 5, false, "CANCELLED", 3.3f);
        flow.BeginSession(4f, false, false);
        flow.Tick(6f, false, false);
        flow.Submit("login", 6.1f);
        flow.OnActionBegan(MainframeAction.Login, 6, board, MainframeActionDifficulty.Easy, isLocalSession: true);
        Check(flow.Game != null && flow.Game.Owned && port.Cancels.Count == 0,
            "A refused competing request must not cancel the next owned game after re-entry");
        flow.Submit(board.Answer, 6.2f);
        Check(port.Words.Count == 1, "The new owned game after contention must accept a guess");
    }

    private static void RefusedOrSilentBeginFreesThePrompt()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = LockedSession(port);
        flow.Submit("", 2f);
        Check(port.Begins.SequenceEqual(new[] { MainframeAction.Login }), "Enter on the locked page must start the login");
        flow.OnActionCompleted(MainframeAction.Login, 0, false, "OUT OF RANGE", 2.5f);
        Check(!flow.PendingBegin && flow.Page == MainframeTerminalPage.Result && !flow.ResultSuccess
              && flow.ResultAction == MainframeAction.Login && flow.ResultText == "OUT OF RANGE" && flow.LockoutText == null,
            "A refused begin must free the prompt and show the server's reason as a failed result, not a lockout");
        flow.Tick(2.5f + MainframeTerminalFlow.ObserverResultSeconds + 1f, false, false);
        Check(flow.Page == MainframeTerminalPage.Result, "The operator's own refusal stays up until they continue");
        flow.Submit("", 10f);
        Check(flow.Page == MainframeTerminalPage.Locked, "Continuing from a refusal must return to the home page");

        flow.Submit("login", 11f);
        Check(port.Begins.Count == 2, "After a refusal the next LOGIN must be sent");
        flow.Tick(11f + MainframeTerminalFlow.BeginTimeoutSeconds + 0.5f, false, false);
        Check(!flow.PendingBegin && flow.Notice == "NO RESPONSE FROM MAINFRAME", "A begin the server never answers must time out");
        flow.Submit("login", 30f);
        Check(port.Begins.Count == 3, "After a timeout the next LOGIN must be sent");
    }

    private static void LeavingCancelsOnlyOwnGame()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = OwnedLoginGame(port, 51, 9, out _);
        flow.EndSession();
        Check(port.Cancels.SequenceEqual(new[] { (MainframeAction.Login, 9u) }), "Leaving mid-game must cancel this peer's game on the server");
        Check(flow.Page == MainframeTerminalPage.Locked && !flow.SessionActive, "After leaving, the screen must show the locked page");

        port = new FakePort();
        flow = OwnedLoginGame(port, 52, 10, out _);
        flow.Submit("back", 4f);
        Check(port.Cancels.SequenceEqual(new[] { (MainframeAction.Login, 10u) }) && flow.Page == MainframeTerminalPage.Locked,
            "BACK in a game must cancel it and return home");

        port = new FakePort();
        flow = LockedSession(port);
        flow.Submit("logout", 3f);
        Check(port.Exits.SequenceEqual(new[] { "logout" }), "LOGOUT must end the session");
    }

    private static void LeavingBeforeBeginCancelsLateOwnedGame()
    {
        foreach (bool reenterBeforeReply in new[] { false, true })
        {
            var port = new FakePort();
            MainframeTerminalFlow flow = LockedSession(port);
            flow.Submit("login", 2f);
            flow.EndSession();
            if (reenterBeforeReply)
                flow.BeginSession(3f, hacked: false, lockedOut: false);

            MainframePasswordBoard board = MainframePasswordBoard.Generate(51, MainframeActionDifficulty.Easy);
            flow.OnActionBegan(MainframeAction.Login, 19, board, MainframeActionDifficulty.Easy, isLocalSession: true);
            Check(port.Cancels.SequenceEqual(new[] { (MainframeAction.Login, 19u) }) && flow.Game == null,
                "A begin arriving after Escape must cancel the owned server token, not strand it as an observer game");

            if (!reenterBeforeReply)
                flow.BeginSession(3f, hacked: false, lockedOut: false);
            flow.Tick(5f, hacked: false, lockedOut: false);
            flow.Submit("login", 6f);
            flow.OnActionCompleted(MainframeAction.Login, 19, false, "CANCELLED", 6.1f);
            Check(flow.PendingBegin && flow.Page == MainframeTerminalPage.Locked,
                "The old cancellation acknowledgement must not refuse the fresh pending request");
            flow.OnActionBegan(MainframeAction.Login, 20, board, MainframeActionDifficulty.Easy, isLocalSession: true);
            Check(flow.Game != null && flow.Game.Owned && flow.Game.Token == 20 && port.Cancels.Count == 1,
                "Re-entry must allow a fresh owned game after the abandoned begin is cancelled");
            flow.Submit(board.Answer, 7f);
            Check(port.Words.SequenceEqual(new[] { (MainframeAction.Login, 20u, board.Answer) }),
                "The fresh game must accept guesses instead of showing TERMINAL IN USE");
        }

        var refusedPort = new FakePort();
        MainframeTerminalFlow refused = LockedSession(refusedPort);
        refused.Submit("login", 2f);
        refused.EndSession();
        refused.OnActionCompleted(MainframeAction.Login, 0, false, "OUT OF RANGE", 3f);
        refused.BeginSession(4f, hacked: false, lockedOut: false);
        refused.Tick(6f, hacked: false, lockedOut: false);
        refused.Submit("login", 7f);
        refused.OnActionBegan(MainframeAction.Login, 21,
            MainframePasswordBoard.Generate(51, MainframeActionDifficulty.Easy), MainframeActionDifficulty.Easy, isLocalSession: true);
        Check(refused.Game != null && refused.Game.Owned && refusedPort.Cancels.Count == 0,
            "A refused abandoned begin must not cancel the next successful session");
    }

    private static void EnterOnlySubmitsOncePerFrame()
    {
        foreach ((string command, MainframeTerminalPage page) in new[]
                 { ("help", MainframeTerminalPage.Help), ("codes", MainframeTerminalPage.Codes), ("intercom", MainframeTerminalPage.Intercom) })
        {
            MainframeTerminalFlow flow = MenuSession(new FakePort());
            var input = new MainframeTerminalInputState();
            // Both the TMP end-edit callback and fallback reader observe frame 100.
            if (input.TryConsumeEnter(100))
                flow.Submit(command, 3f);
            if (input.TryConsumeEnter(100))
                flow.Submit("", 3f);
            Check(flow.Page == page, "One Enter must leave " + command + " open, not activate its BACK action");
            if (input.TryConsumeEnter(101))
                flow.Submit("", 4f);
            Check(flow.Page == MainframeTerminalPage.Menu, "A later Enter must still activate BACK from " + command);
        }
    }

    private static void IntercomSourcesReleaseIndependently()
    {
        var input = new MainframeTerminalInputState();
        Check(input.ShouldPollPointer(moved: false, pressed: true, held: true), "A stationary press must hit-test the TALK link");
        input.PointerTalk = true; // The hit-test found TALK.
        Check(input.IsSpeaking(true, false), "Pressing TALK must start transmission");
        Check(input.ShouldPollPointer(false, false, true) && input.IsSpeaking(true, false),
            "Holding TALK without pointer movement must keep transmitting");
        input.ShouldPollPointer(false, false, false);
        Check(!input.IsSpeaking(true, false), "A stationary release must stop transmission");

        input.PointerTalk = true;
        Check(input.IsSpeaking(true, true), "Both push-to-talk sources may be held together");
        input.ShouldPollPointer(false, false, false);
        Check(input.IsSpeaking(true, true), "Releasing the pointer must preserve a held keyboard source");
        Check(!input.IsSpeaking(true, false), "Releasing the last keyboard source must stop transmission");
        input.PointerTalk = true;
        Check(input.IsSpeaking(true, true) && input.IsSpeaking(true, false),
            "Releasing the keyboard must preserve a held pointer source");
        Check(!input.IsSpeaking(false, true) && !input.IsSpeaking(true, false),
            "Leaving INTERCOM must stop transmission and clear the pointer hold before re-entry");
    }

    // V is the PA key: the INTERCOM prompt takes no character at all, every other page is unchanged.
    private static void IntercomPageRejectsEveryCharacter()
    {
        foreach (char c in new[] { 'a', 'V', 'v', 'Z', '1', ' ', '/' })
            Check(!MainframeTerminalCommands.IsAllowed(MainframeTerminalPage.Intercom, char.ToUpperInvariant(c)),
                "INTERCOM must reject '" + c + "' so the prompt stays empty");
        foreach (MainframeTerminalPage page in new[]
                 { MainframeTerminalPage.Menu, MainframeTerminalPage.Game, MainframeTerminalPage.Codes, MainframeTerminalPage.Help })
        {
            for (char c = 'A'; c <= 'Z'; c++)
                Check(MainframeTerminalCommands.IsAllowed(page, c), "Page " + page + " must still accept " + c);
            Check(MainframeTerminalCommands.IsAllowed(page, '1') && MainframeTerminalCommands.IsAllowed(page, ' '),
                "Page " + page + " must still accept digits and space");
            Check(!MainframeTerminalCommands.IsAllowed(page, '/'), "Page " + page + " must still reject '/'");
        }

        // Enter (an empty submit) and Escape-style control characters never travel through the rule.
        Check(!MainframeTerminalCommands.IsAllowed(MainframeTerminalPage.Menu, '\n')
              && !MainframeTerminalCommands.IsAllowed(MainframeTerminalPage.Menu, '\u001b'),
            "Enter and Escape characters stay rejected on every page");
        MainframeTerminalFlow flow = MenuSession(new FakePort());
        flow.Submit("intercom", 4f);
        Check(flow.Page == MainframeTerminalPage.Intercom, "The intercom command must open INTERCOM");
        flow.Submit("", 5f);
        Check(flow.Page == MainframeTerminalPage.Menu, "Enter on INTERCOM must still return to the menu");
    }

    private static void IntercomStatusLineReplacesTalkText()
    {
        var flow = MenuSession(new FakePort());
        flow.Submit("intercom", 4f);
        string idle = MainframeTerminalScreens.Build(flow, new MainframeTerminalSnapshot { PaLive = false, PaSpeakers = 12 });
        string idleText = Visible(idle);
        Check(idleText.Contains("PA: IDLE  12 SPEAKERS"), "INTERCOM must show PA: IDLE and the speaker count");
        Check(!idleText.Contains("HOLD") && !idleText.Contains("[ TALK ]") && !idleText.Contains("TRANSMITTING"),
            "The old HOLD [V] / [ TALK ] text must be gone");
        Check(idle.Contains("<link=\"" + MainframeTerminalFlow.TalkLinkId + "\">PA: IDLE  12 SPEAKERS</link>"),
            "The status line itself must be the pointer-held talk link");

        string live = MainframeTerminalScreens.Build(flow, new MainframeTerminalSnapshot { PaLive = true, PaSpeakers = 1 });
        Check(Visible(live).Contains("PA: LIVE  1 SPEAKER") && !Visible(live).Contains("1 SPEAKERS"),
            "A live PA must read LIVE and one speaker must be singular");
        Check(live.Contains("<link=\"" + MainframeTerminalFlow.TalkLinkId + "\"><mark="), "A live status link must be highlighted");
        Check(Visible(MainframeTerminalScreens.Build(flow, default)).Contains("PA: IDLE  0 SPEAKERS"), "No speakers must read 0 SPEAKERS");
    }

    private static void MenuRowsAndLabels()
    {
        var snapshot = new MainframeTerminalSnapshot
        {
            Actions = new[]
            {
                new MainframeActionState(MainframeActionAvailability.Used, 0f, null),
                new MainframeActionState(MainframeActionAvailability.Available, 0f, null),
                new MainframeActionState(MainframeActionAvailability.Used, 0f, null),
                new MainframeActionState(MainframeActionAvailability.Cooldown, 41.2f, null),
                new MainframeActionState(MainframeActionAvailability.LoginRequired, 0f, null),
                new MainframeActionState(MainframeActionAvailability.LockedOut, 0f, null)
            },
            Difficulties = new MainframeActionDifficulty[6]
        };
        Check(MainframeTerminalScreens.MenuLine(1, snapshot).Contains("AVAILABLE"), "An available action must read AVAILABLE");
        Check(MainframeTerminalScreens.MenuLine(2, snapshot).Contains("USED"), "A used action must read USED");
        Check(MainframeTerminalScreens.MenuLine(3, snapshot).Contains("COOLDOWN 42s"), "A cooling action must show whole seconds, rounded up");
        Check(MainframeTerminalScreens.MenuLine(4, snapshot).Contains("LOCKED"), "An action that needs a login must read LOCKED");
        Check(MainframeTerminalScreens.MenuLine(5, snapshot).Contains("LOCKED"), "An action during lockout must read LOCKED");
        Check(MainframeTerminalScreens.MenuLine(8, snapshot).StartsWith("8  INTERCOM", StringComparison.Ordinal), "Row 8 must be INTERCOM");

        var port = new FakePort();
        port.States[MainframeAction.ScrapScan] = new MainframeActionState(MainframeActionAvailability.Cooldown, 41.2f, null);
        MainframeTerminalFlow flow = MenuSession(port);
        flow.Submit("scan", 3f);
        Check(port.Begins.Count == 0 && flow.Notice.Contains("COOLING DOWN, 42s"), "A cooling action must not be requested; the reason must print");

        flow.Submit("8", 4f);
        Check(flow.Page == MainframeTerminalPage.Intercom && port.Begins.Count == 0, "Row 8 must open the INTERCOM page without a server action");
        flow.Submit("", 5f);
        Check(flow.Page == MainframeTerminalPage.Menu, "Enter on INTERCOM must return to the menu");
        flow.Submit("codes", 6f);
        Check(flow.Page == MainframeTerminalPage.Codes, "LOCKER CODES must open the codes page");
        flow.Submit("7", 7f);
        Check(port.Exits.SequenceEqual(new[] { "logout" }), "Row 7 must log out");

        flow = MenuSession(new FakePort());
        flow.MoveSelection(-1);
        Check(flow.MenuRow == MainframeTerminalMenu.RowCount, "Up from the first row must wrap to INTERCOM");
        Check(flow.SelectLink("r5") && flow.MenuRow == 5, "Pointing at a row must select it");
    }

    private static void CommandParsing()
    {
        Check(Parse(" log in ", MainframeTerminalPage.Locked).Kind == MainframeTerminalCommandKind.Login, "LOG IN must parse as login");
        Check(Parse("", MainframeTerminalPage.Locked).Kind == MainframeTerminalCommandKind.Activate, "An empty line must act on the selection");
        Check(Parse("exit", MainframeTerminalPage.Menu, rows: true).Kind == MainframeTerminalCommandKind.Logout, "EXIT must log out");
        Check(Parse("log out", MainframeTerminalPage.Menu, rows: true).Kind == MainframeTerminalCommandKind.Logout, "LOG OUT must log out");
        Check(Parse("help", MainframeTerminalPage.Game).Kind == MainframeTerminalCommandKind.Help, "HELP must work on every page");

        MainframeTerminalCommand row = Parse("2", MainframeTerminalPage.Menu, rows: true);
        Check(row.Kind == MainframeTerminalCommandKind.Row && row.Row == 2, "A row number must select that row");
        Check(Parse("2", MainframeTerminalPage.Locked).Kind == MainframeTerminalCommandKind.Unknown, "Row numbers must do nothing before login");
        Check(Parse("9", MainframeTerminalPage.Menu, rows: true).Kind == MainframeTerminalCommandKind.Unknown, "A number past the last row must not match");
        Check(Parse("sec", MainframeTerminalPage.Menu, rows: true).Row == 2, "A three-letter prefix must match its row");
        Check(Parse("se", MainframeTerminalPage.Menu, rows: true).Kind == MainframeTerminalCommandKind.Unknown, "A two-letter prefix must not match");
        Check(Parse("intercom", MainframeTerminalPage.Menu, rows: true).Row == MainframeTerminalMenu.IntercomRow, "INTERCOM must match row 8");

        string[] words = { "LOGIN", "TRACE", "BRAVE" };
        MainframeTerminalCommand word = Parse("login", MainframeTerminalPage.Game, words: words);
        Check(word.Kind == MainframeTerminalCommandKind.Word && word.Text == "LOGIN", "A board word must win over a command of the same spelling");
        Check(Parse("Brave", MainframeTerminalPage.Game, words: words).Text == "BRAVE", "Board words must match case-insensitively");

        MainframeTerminalCommand address = Parse("0xf4a0", MainframeTerminalPage.Game, words: words);
        Check(address.Kind == MainframeTerminalCommandKind.Address && address.Text == "0xF4A0", "A typed row address must parse, with or without 0x");
        Check(Parse("F4A0", MainframeTerminalPage.Game, words: words).Text == "0xF4A0", "An address without 0x must parse the same");
        Check(Parse("0xF4A", MainframeTerminalPage.Game, words: words).Kind == MainframeTerminalCommandKind.Unknown, "A three-digit address must not parse");

        Check(MainframeTerminalCommands.Normalize("<color=red>x</color>") == "COLORREDXCOLOR", "Typed markup must be stripped of its brackets");
        Check(MainframeTerminalCommands.Normalize("  open   lockers ") == "OPEN LOCKERS", "Spaces must be trimmed and collapsed");
    }

    private static void BoardIsDeterministicAndPrintsExactly()
    {
        var expected = new Dictionary<MainframeActionDifficulty, (int Count, int MinLength, int MaxLength)>
        {
            [MainframeActionDifficulty.Easy] = (8, 5, 5),
            [MainframeActionDifficulty.Medium] = (10, 6, 6),
            [MainframeActionDifficulty.Hard] = (12, 7, 8)
        };

        int nested = 0;
        foreach (KeyValuePair<MainframeActionDifficulty, (int Count, int MinLength, int MaxLength)> entry in expected)
        {
            for (int seed = 0; seed < 200; seed++)
            {
                MainframePasswordBoard a = MainframePasswordBoard.Generate(seed, entry.Key);
                MainframePasswordBoard b = MainframePasswordBoard.Generate(seed, entry.Key);
                string tag = entry.Key + " seed " + seed;
                Check(a.Answer == b.Answer && a.Rows.SequenceEqual(b.Rows) && a.Words.SequenceEqual(b.Words)
                      && a.RowAddresses.SequenceEqual(b.RowAddresses) && SameBrackets(a, b),
                    "Every peer must build the same board from the same seed (" + tag + ")");
                Check(a.Words.Count == entry.Value.Count && a.Words.Contains(a.Answer)
                      && a.WordLength >= entry.Value.MinLength && a.WordLength <= entry.Value.MaxLength,
                    "The board must hold the difficulty's word count and length (" + tag + ")");
                Check(a.Rows.Count == 34 && a.Rows.All(r => r.Length == MainframePasswordBoard.RowWidth),
                    "The board must be 2 x 17 rows of 12 symbols (" + tag + ")");

                var game = new MainframeTerminalGame(MainframeAction.Login, 1, a, entry.Key, owned: false, attempts: 4);
                nested += a.Brackets.Count - game.Layout.Targets.Count(t => t.IsBracket);
                for (int row = 0; row < a.Rows.Count; row++)
                {
                    var sb = new StringBuilder();
                    MainframeTerminalScreens.AppendBoardRow(sb, game, row, default);
                    Check(Visible(sb.ToString()) == a.RowAddresses[row] + " " + a.Rows[row],
                        "A printed row must be its address and exactly its twelve symbols (" + tag + ", row " + row + ")");
                }
            }
        }

        Check(nested > 0, "The sweep must include a board with a bracket pair inside another, or the overlap rule is untested");
        Check(!MainframePasswordBoard.Generate(1, MainframeActionDifficulty.Easy).Rows
                .SequenceEqual(MainframePasswordBoard.Generate(2, MainframeActionDifficulty.Easy).Rows),
            "Different seeds must give different boards");
    }

    private static void GamePageShape()
    {
        var port = new FakePort();
        MainframeTerminalFlow flow = OwnedLoginGame(port, 61, 3, out MainframePasswordBoard board);
        flow.OnActionAttempt(MainframeAction.Login, 3, 2, 1, board.Words.First(w => w != board.Answer));
        string page = MainframeTerminalScreens.Build(flow, default);
        string[] lines = Visible(page).Split('\n');
        Check(lines.Count(l => Regex.Matches(l, "0x[0-9A-F]{4} ").Count == 2) == MainframePasswordBoard.RowsPerColumn,
            "The game page must print 17 lines of two addressed columns");
        Check(lines.Any(l => l.Contains("2 ATTEMPT(S) LEFT: \u2588 \u2588") && !l.Contains("\u2588 \u2588 \u2588")),
            "Attempts must print as one block per attempt left");
        Check(page.Contains("<link=\"w"), "Board words must be clickable links");
        Check(Regex.Matches(page, "<noparse>").Count == flow.Game.Layout.Targets.Count(t => t.IsBracket),
            "Every printed bracket pair must be wrapped in noparse, since <> is rich-text syntax");
    }

    // The clone reads three Terminal fields and writes nothing on Terminal or the player.
    private static void PagesNeverWriteShipTerminal(string root)
    {
        string dllPath = Path.Combine(root, "src", "LethalCCTV", "bin", "Debug", "LethalCCTV.dll");
        Check(File.Exists(dllPath), "The built LethalCCTV.dll is missing at " + dllPath + " (the project reference builds it)");

        using FileStream stream = File.OpenRead(dllPath);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();
        TypeDefinitionHandle pages = reader.TypeDefinitions.FirstOrDefault(h =>
        {
            TypeDefinition type = reader.GetTypeDefinition(h);
            return reader.GetString(type.Namespace) == "Y4NGZCompany.ShipSystems.Surveillance"
                   && reader.GetString(type.Name) == "MainframeTerminalPages";
        });
        Check(!pages.IsNil, "MainframeTerminalPages is missing from " + dllPath);

        var reads = new SortedSet<string>(StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (MethodDefinitionHandle handle in MethodsOf(reader, pages))
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0)
                continue;

            string where = reader.GetString(method.Name);
            BlobReader il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
            while (il.RemainingBytes > 0)
            {
                OpCode op = ReadOpCode(ref il);
                if (op.OperandType != OperandType.InlineField && op.OperandType != OperandType.InlineMethod)
                {
                    SkipOperand(ref il, op);
                    continue;
                }

                (string owner, string member) = ResolveMember(reader, MetadataTokens.EntityHandle(il.ReadInt32()));
                if (owner != "Terminal" && owner != "GameNetcodeStuff.PlayerControllerB")
                    continue;

                if (op == OpCodes.Ldfld && owner == "Terminal")
                    reads.Add(member);
                else if (op != OpCodes.Ldfld)
                    violations.Add(where + ": " + op.Name + " " + owner + "::" + member);
            }
        }

        Check(violations.Count == 0, "The mainframe terminal must not write to or call into the ship Terminal or the player: "
                                     + string.Join("; ", violations));
        Check(reads.SetEquals(new[] { "screenText", "scrollBarVertical", "terminalUIScreen" }),
            "The clone must read exactly Terminal.terminalUIScreen, screenText and scrollBarVertical; read: " + string.Join(", ", reads));
    }

    private static IEnumerable<MethodDefinitionHandle> MethodsOf(MetadataReader reader, TypeDefinitionHandle type)
    {
        TypeDefinition definition = reader.GetTypeDefinition(type);
        foreach (MethodDefinitionHandle method in definition.GetMethods())
            yield return method;
        foreach (TypeDefinitionHandle nested in definition.GetNestedTypes())
        {
            foreach (MethodDefinitionHandle method in MethodsOf(reader, nested))
                yield return method;
        }
    }

    private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null))
        .ToDictionary(op => op.Value);

    private static OpCode ReadOpCode(ref BlobReader il)
    {
        byte first = il.ReadByte();
        short value = first == 0xFE ? unchecked((short)(0xFE00 | il.ReadByte())) : first;
        return OpCodeTable[value];
    }

    private static void SkipOperand(ref BlobReader il, OpCode op)
    {
        switch (op.OperandType)
        {
            case OperandType.InlineNone:
                return;
            case OperandType.ShortInlineBrTarget:
            case OperandType.ShortInlineI:
            case OperandType.ShortInlineVar:
                il.Offset += 1;
                return;
            case OperandType.InlineVar:
                il.Offset += 2;
                return;
            case OperandType.InlineI8:
            case OperandType.InlineR:
                il.Offset += 8;
                return;
            case OperandType.InlineSwitch:
                int count = il.ReadInt32();
                il.Offset += count * 4;
                return;
            default:
                il.Offset += 4;
                return;
        }
    }

    private static (string Owner, string Member) ResolveMember(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MemberReference:
                MemberReference reference = reader.GetMemberReference((MemberReferenceHandle)handle);
                return (TypeName(reader, reference.Parent), reader.GetString(reference.Name));
            case HandleKind.MethodSpecification:
                return ResolveMember(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
            default:
                return (null, null);
        }
    }

    private static string TypeName(MetadataReader reader, EntityHandle parent)
    {
        if (parent.Kind != HandleKind.TypeReference)
            return null;

        TypeReference type = reader.GetTypeReference((TypeReferenceHandle)parent);
        string ns = reader.GetString(type.Namespace);
        string name = reader.GetString(type.Name);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    private static bool SameBrackets(MainframePasswordBoard a, MainframePasswordBoard b)
    {
        if (a.Brackets.Count != b.Brackets.Count)
            return false;
        for (int i = 0; i < a.Brackets.Count; i++)
        {
            BracketPair x = a.Brackets[i];
            BracketPair y = b.Brackets[i];
            if (x.Start != y.Start || x.End != y.End || x.Row != y.Row || x.Effect != y.Effect || x.DudIndex != y.DudIndex)
                return false;
        }
        return true;
    }

    private static MainframeTerminalFlow LockedSession(FakePort port)
    {
        var flow = new MainframeTerminalFlow(port);
        flow.BeginSession(0f, hacked: false, lockedOut: false);
        flow.Tick(MainframeTerminalFlow.BootSeconds + 0.1f, false, false);
        return flow;
    }

    private static MainframeTerminalFlow MenuSession(FakePort port)
    {
        var flow = new MainframeTerminalFlow(port);
        flow.BeginSession(0f, hacked: true, lockedOut: false);
        flow.Tick(MainframeTerminalFlow.BootSeconds + 0.1f, true, false);
        Check(flow.Page == MainframeTerminalPage.Menu, "A logged-in terminal must boot to the OS menu");
        return flow;
    }

    private static MainframeTerminalFlow OwnedLoginGame(FakePort port, int seed, uint token, out MainframePasswordBoard board)
    {
        MainframeTerminalFlow flow = LockedSession(port);
        flow.Submit("login", 2f);
        board = MainframePasswordBoard.Generate(seed, MainframeActionDifficulty.Easy);
        flow.OnActionBegan(MainframeAction.Login, token, board, MainframeActionDifficulty.Easy, isLocalSession: true);
        return flow;
    }

    private static MainframeTerminalCommand Parse(string raw, MainframeTerminalPage page, bool rows = false, string[] words = null) =>
        MainframeTerminalCommands.Parse(raw, page, rows, words);

    private static string Visible(string page) => Markup.Replace(page, string.Empty);

    private sealed class FakePort : IMainframeTerminalPort
    {
        internal readonly Dictionary<MainframeAction, MainframeActionState> States = new Dictionary<MainframeAction, MainframeActionState>();
        internal readonly List<MainframeAction> Begins = new List<MainframeAction>();
        internal readonly List<(MainframeAction Kind, uint Token, string Word)> Words = new List<(MainframeAction, uint, string)>();
        internal readonly List<(MainframeAction Kind, uint Token, int Index)> Brackets = new List<(MainframeAction, uint, int)>();
        internal readonly List<(MainframeAction Kind, uint Token)> Cancels = new List<(MainframeAction, uint)>();
        internal readonly List<string> Exits = new List<string>();

        public MainframeActionState GetActionState(MainframeAction kind) =>
            States.TryGetValue(kind, out MainframeActionState state)
                ? state
                : new MainframeActionState(MainframeActionAvailability.Available, 0f, null);

        public void RequestBeginAction(MainframeAction kind) => Begins.Add(kind);
        public void SubmitActionWord(MainframeAction kind, uint token, string word) => Words.Add((kind, token, word));
        public void UseBracket(MainframeAction kind, uint token, int bracketIndex) => Brackets.Add((kind, token, bracketIndex));
        public void CancelAction(MainframeAction kind, uint token) => Cancels.Add((kind, token));
        public void ExitSession(string reason) => Exits.Add(reason);
    }
}
