using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using static Checks;

// #1741 rows D: the host side of the mainframe password game, driven through the linked
// MainframeSupport.Actions.cs server RPCs with explicit sender ids. The harness has no NGO
// transport, so each ClientRpc runs in place and its event is what every peer would hear.
internal static class MainframeActionChecks
{
    private const ulong Owner = 1UL;
    private const ulong Stranger = 2UL;
    private const ulong OwnerPlayerIndex = 4UL;
    private const ulong UnknownSender = 9UL;

    private static readonly MainframeAction[] SecondTierActions =
    {
        MainframeAction.OpenStashes, MainframeAction.SecurityOff, MainframeAction.ScrapScan,
        MainframeAction.EntranceBeacon, MainframeAction.SpawnSuppress,
    };

    internal static void Run()
    {
        try
        {
            CheckWrongWord();
            CheckStaleToken();
            CheckForeignToken();
            CheckCorrectWord();
            CheckFailureLockout();
            CheckRefusals();
            CheckBeginOutOfRange();
            CheckOwnerLeavesTerminal();
            CheckOwnerLeavesWithoutInput();
            CheckLegacyHackDuringSession();
            CheckLegacyHackDuringLockout();
        }
        finally
        {
            SecurityTestRig.Reset(isServer: false);
        }
    }

    private static void CheckWrongWord()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        var log = new ActionLog(mainframe);

        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D1");
        Check(began.Difficulty == MainframeActionDifficulty.Easy,
            $"D1 Login must default to Easy: difficulty={began.Difficulty}.");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
        string wrong = WrongWords(board, 1)[0];
        Submit(mainframe, MainframeAction.Login, began.Token, wrong, Owner);

        Check(log.Attempts.Count == 1 && log.Completed.Count == 0 && !mainframe.IsHacked,
            $"D1 a wrong word must cost one attempt and nothing else: attempts={log.Attempts.Count} completed={log.Completed.Count} hacked={mainframe.IsHacked}.");
        ActionLog.AttemptEvent attempt = log.Attempts[0];
        int expectedLikeness = MainframePasswordBoard.Likeness(wrong, board.Answer);
        Check(attempt.Kind == MainframeAction.Login && attempt.Token == began.Token && attempt.AttemptsLeft == 3 &&
              attempt.Likeness == expectedLikeness && attempt.Word == wrong,
            $"D1 wrong word '{wrong}' vs answer '{board.Answer}' must report 3 attempts left and likeness {expectedLikeness}: " +
            $"kind={attempt.Kind} token={attempt.Token}/{began.Token} attemptsLeft={attempt.AttemptsLeft} likeness={attempt.Likeness} word='{attempt.Word}'.");
        Pass("D1", "a wrong word costs one attempt and reports the board's likeness");
    }

    private static void CheckStaleToken()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        var log = new ActionLog(mainframe);

        // A cancelled session's token.
        ActionLog.BeganEvent first = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D2");
        Cancel(mainframe, MainframeAction.Login, first.Token, Owner);
        Check(log.Completed.Count == 1 && log.Completed[0].Token == first.Token && !log.Completed[0].Success &&
              log.Completed[0].Text == "CANCELLED" && !mainframe.IsLockedOut,
            $"D2 the owner's cancel must close the session without a lockout: completed={log.Completed.Count} lockedOut={mainframe.IsLockedOut}.");

        ActionLog.BeganEvent second = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D2");
        MainframePasswordBoard secondBoard = MainframePasswordBoard.Generate(second.Seed, second.Difficulty);
        Check(second.Token != first.Token, $"D2 a new session must get a new token: first={first.Token} second={second.Token}.");
        int completed = log.Completed.Count;
        Submit(mainframe, MainframeAction.Login, first.Token, secondBoard.Answer, Owner);
        Submit(mainframe, MainframeAction.Login, first.Token, WrongWords(secondBoard, 1)[0], Owner);
        Check(log.Attempts.Count == 0 && log.Completed.Count == completed && !mainframe.IsHacked,
            $"D2 the cancelled session's token must be ignored, even with the live answer: attempts={log.Attempts.Count} " +
            $"completed={log.Completed.Count - completed} hacked={mainframe.IsHacked}.");

        // A successful session's token.
        Submit(mainframe, MainframeAction.Login, second.Token, secondBoard.Answer, Owner);
        Check(mainframe.IsHacked && log.Completed.Count == completed + 1 && log.Completed[completed].Success,
            $"D2 the live session must still accept its answer: hacked={mainframe.IsHacked}.");
        ActionLog.BeganEvent third = BeginSession(mainframe, log, MainframeAction.ScrapScan, Owner, "D2");
        MainframePasswordBoard thirdBoard = MainframePasswordBoard.Generate(third.Seed, third.Difficulty);
        completed = log.Completed.Count;
        Submit(mainframe, MainframeAction.ScrapScan, second.Token, thirdBoard.Answer, Owner);
        Submit(mainframe, MainframeAction.Login, second.Token, thirdBoard.Answer, Owner);
        Check(log.Attempts.Count == 0 && log.Completed.Count == completed,
            $"D2 the finished session's token must be ignored: attempts={log.Attempts.Count} completed={log.Completed.Count - completed}.");

        Submit(mainframe, MainframeAction.ScrapScan, third.Token, WrongWords(thirdBoard, 1)[0], Owner);
        Check(log.Attempts.Count == 1 && log.Attempts[0].Token == third.Token && log.Attempts[0].AttemptsLeft == 3,
            $"D2 stale submits must not cost the live session attempts: attempts={log.Attempts.Count} " +
            $"attemptsLeft={(log.Attempts.Count > 0 ? log.Attempts[0].AttemptsLeft : -1)}.");
        Pass("D2", "tokens of cancelled and finished sessions are ignored");
    }

    private static void CheckForeignToken()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        SecurityTestRig.AddPlayer(Stranger, 5UL, new Vector3(0f, 0f, 1f));
        var log = new ActionLog(mainframe);

        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D3");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
        string wrong = WrongWords(board, 1)[0];
        Submit(mainframe, MainframeAction.Login, began.Token, board.Answer, Stranger);
        Submit(mainframe, MainframeAction.Login, began.Token, wrong, Stranger);
        Cancel(mainframe, MainframeAction.Login, began.Token, Stranger);
        Check(log.Attempts.Count == 0 && log.Completed.Count == 0 && !mainframe.IsHacked,
            $"D3 another client's submit or cancel with the live token must be ignored: attempts={log.Attempts.Count} " +
            $"completed={log.Completed.Count} hacked={mainframe.IsHacked}.");

        Begin(mainframe, MainframeAction.Login, Stranger);
        Check(log.Began.Count == 1 && log.Completed.Count == 1 && log.Completed[0].Token == 0u &&
              !log.Completed[0].Success && log.Completed[0].Text == "IN USE",
            $"D3 another client must not open a second session: began={log.Began.Count} completed={log.Completed.Count} " +
            $"text='{(log.Completed.Count > 0 ? log.Completed[0].Text : string.Empty)}'.");

        Submit(mainframe, MainframeAction.Login, began.Token, wrong, Owner);
        Check(log.Attempts.Count == 1 && log.Attempts[0].AttemptsLeft == 3,
            $"D3 the owner's session must be untouched: attempts={log.Attempts.Count} " +
            $"attemptsLeft={(log.Attempts.Count > 0 ? log.Attempts[0].AttemptsLeft : -1)}.");
        Pass("D3", "another client's use of the live token is ignored");
    }

    private static void CheckCorrectWord()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        SecurityTestRig.ArmActiveProfile();
        var log = new ActionLog(mainframe);

        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D4");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
        string typed = "  " + board.Answer.ToLowerInvariant() + " ";
        Submit(mainframe, MainframeAction.Login, began.Token, typed, Owner);

        Check(log.Completed.Count == 1 && log.Completed[0].Kind == MainframeAction.Login && log.Completed[0].Token == began.Token &&
              log.Completed[0].Success && log.Completed[0].Text == "ACCESS GRANTED" && log.Attempts.Count == 0,
            $"D4 the answer typed as '{typed}' must succeed: completed={log.Completed.Count} attempts={log.Attempts.Count} " +
            $"text='{(log.Completed.Count > 0 ? log.Completed[0].Text : string.Empty)}'.");
        MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
        Check(mainframe.IsHacked && !mainframe.IsLockedOut && login.Availability == MainframeActionAvailability.Used,
            $"D4 Login must set IsHacked: hacked={mainframe.IsHacked} lockedOut={mainframe.IsLockedOut} login={login.Availability}.");
        Check(SecurityTripDirector.DetectionAllowed && !CctvSecurityDirector.IsSecurityDisabled && CctvSecurityState.Current.Active,
            $"D4 Login must leave security on: detectionAllowed={SecurityTripDirector.DetectionAllowed} " +
            $"securityDisabled={CctvSecurityDirector.IsSecurityDisabled}.");
        Pass("D4", "the answer in any case logs in and leaves security on");
    }

    private static void CheckFailureLockout()
    {
        SecurityTestRig.Reset(isServer: true);
        NetworkManager.Singleton.IsListening = true;
        NetworkManager.Singleton.ServerTime = new NetworkTime { Time = 500.0 };
        MainframeSupport mainframe = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        mainframe.transform.position = new Vector3(3f, 0f, -4f);
        SecurityTestRig.AddPlayer(Owner, OwnerPlayerIndex, new Vector3(4f, 0f, -4f));
        SecurityTestRig.ArmActiveProfile();
        var drone = new RecordingResponder();
        SecurityResponders.Register(SecurityResponseKind.Drone, drone);
        try
        {
            var log = new ActionLog(mainframe);
            ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D5");
            MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
            string[] wrong = WrongWords(board, 4);
            foreach (string word in wrong)
                Submit(mainframe, MainframeAction.Login, began.Token, word, Owner);

            string left = string.Join(",", log.Attempts.ConvertAll(a => a.AttemptsLeft));
            Check(left == "3,2,1,0", $"D5 four wrong words must count attempts down to 0: attemptsLeft={left}.");
            Check(log.Completed.Count == 1 && log.Completed[0].Token == began.Token && !log.Completed[0].Success &&
                  log.Completed[0].Text == "LOCKED OUT" && !mainframe.IsHacked,
                $"D5 the fourth wrong word must fail the session: completed={log.Completed.Count} hacked={mainframe.IsHacked} " +
                $"text='{(log.Completed.Count > 0 ? log.Completed[0].Text : string.Empty)}'.");

            // Server time 500 with unscaledTime 10: a deadline on the local clock would read as expired.
            float remaining = mainframe.LockoutRemaining;
            Check(mainframe.IsLockedOut && remaining >= 59f && remaining <= 60f,
                $"D5 failure must lock out for 60 s of server time: lockedOut={mainframe.IsLockedOut} remaining={remaining}.");
            Time.unscaledTime += 120f;
            Check(mainframe.IsLockedOut, "D5 the lockout must run on server time, not the local clock.");

            Submit(mainframe, MainframeAction.Login, began.Token, board.Answer, Owner);
            MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
            Check(log.Completed.Count == 1 && !mainframe.IsHacked && login.Availability == MainframeActionAvailability.LockedOut,
                $"D5 the failed session must be closed: completed={log.Completed.Count} hacked={mainframe.IsHacked} login={login.Availability}.");

            SecurityProfile profile = CctvSecurityState.Current;
            Check(profile.Trips == 1 && profile.Heat == 25f,
                $"D5 failure must count one trip: trips={profile.Trips} heat={profile.Heat}.");
            Check(drone.Dispatched.Count == 1, $"D5 the trip must run rung 1 (drone) once: dispatched={drone.Dispatched.Count}.");
            SecurityTripContext trip = drone.Dispatched[0];
            Check(trip.Origin == SecurityTripOrigin.Mainframe && trip.PlayerClientId == OwnerPlayerIndex &&
                  SecurityTestRig.SamePosition(trip.Position, mainframe.transform.position) && trip.HeatTier == 1,
                $"D5 the trip must be a Mainframe trip at the mainframe for the failing player: origin={trip.Origin} " +
                $"player={trip.PlayerClientId} position=({trip.Position.x},{trip.Position.y},{trip.Position.z}) tier={trip.HeatTier}.");

            NetworkManager.Singleton.ServerTime = new NetworkTime { Time = 561.0 };
            Check(!mainframe.IsLockedOut, $"D5 the lockout must end after 60 s of server time: remaining={mainframe.LockoutRemaining}.");
            Pass("D5", "four wrong words lock out for 60 s of server time and trip at the mainframe");
        }
        finally
        {
            SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
        }
    }

    private static void CheckRefusals()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        var log = new ActionLog(mainframe);
        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D6");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
        foreach (string word in WrongWords(board, MainframeActionSessionTable.MaxAttempts))
            Submit(mainframe, MainframeAction.Login, began.Token, word, Owner);
        Check(mainframe.IsLockedOut, "D6 setup: four wrong words must lock the mainframe out.");

        int completed = log.Completed.Count;
        Begin(mainframe, MainframeAction.Login, Owner);
        MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
        Check(login.Availability == MainframeActionAvailability.LockedOut && log.Began.Count == 1 &&
              log.Completed.Count == completed + 1 && log.Completed[completed].Token == 0u &&
              !log.Completed[completed].Success && log.Completed[completed].Text == "LOCKED OUT",
            $"D6 Login must be refused while locked out: state={login.Availability} began={log.Began.Count} " +
            $"text='{(log.Completed.Count > completed ? log.Completed[completed].Text : string.Empty)}'.");

        SecurityTestRig.Reset(isServer: true);
        mainframe = SpawnWithOwnerAtTerminal();
        log = new ActionLog(mainframe);
        foreach (MainframeAction action in SecondTierActions)
        {
            completed = log.Completed.Count;
            MainframeActionState state = mainframe.GetActionState(action);
            Begin(mainframe, action, Owner);
            Check(state.Availability == MainframeActionAvailability.LoginRequired && log.Began.Count == 0 &&
                  log.Completed.Count == completed + 1 && log.Completed[completed].Kind == action &&
                  log.Completed[completed].Token == 0u && log.Completed[completed].Text == "LOGIN REQUIRED",
                $"D6 {action} must need a login first: state={state.Availability} began={log.Began.Count} " +
                $"text='{(log.Completed.Count > completed ? log.Completed[completed].Text : string.Empty)}'.");
        }
        Pass("D6", "BeginAction is refused while locked out and before login");
    }

    // D8: the host runs a session only for a living player at the terminal (within 5 m). A refused
    // begin opens nothing, so it neither locks the mainframe out nor trips.
    private static void CheckBeginOutOfRange()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.ArmActiveProfile();
        PlayerControllerB owner = SecurityTestRig.AddPlayer(Owner, OwnerPlayerIndex, new Vector3(5.5f, 0f, 0f));
        SecurityTestRig.AddPlayer(Stranger, 5UL, new Vector3(1f, 0f, 0f)).isPlayerDead = true;
        var log = new ActionLog(mainframe);

        (ulong sender, string who)[] senders =
            { (Owner, "a player 5.5 m away"), (Stranger, "a dead player 1 m away"), (UnknownSender, "a client with no player") };
        foreach ((ulong sender, string who) in senders)
        {
            int completed = log.Completed.Count;
            Begin(mainframe, MainframeAction.Login, sender);
            ActionLog.CompletedEvent refusal = log.Completed.Count > completed ? log.Completed[completed] : default;
            MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
            SecurityProfile profile = CctvSecurityState.Current;
            bool sessionLive = SessionLive(mainframe);
            Check(log.Completed.Count == completed + 1 && refusal.Kind == MainframeAction.Login && refusal.Token == 0u &&
                  !refusal.Success && refusal.Text == "OUT OF RANGE" && log.Began.Count == 0 && !sessionLive &&
                  login.Availability == MainframeActionAvailability.Available && !mainframe.IsLockedOut &&
                  !mainframe.IsHacked && profile.Trips == 0,
                $"D8 BeginAction(Login) from {who} must be refused OUT OF RANGE with no session, lockout or trip: " +
                $"refusals={log.Completed.Count - completed} token={refusal.Token} text='{refusal.Text}' began={log.Began.Count} " +
                $"sessionLive={sessionLive} login={login.Availability}/{login.Detail} lockedOut={mainframe.IsLockedOut} trips={profile.Trips}.");
        }

        // The edge of the range is still at the terminal.
        owner.transform.position = new Vector3(5f, 0f, 0f);
        BeginSession(mainframe, log, MainframeAction.Login, Owner, "D8");
        Pass("D8", "BeginAction from 5.5 m, a dead player or no player is refused OUT OF RANGE: no session, lockout or trip; 5 m opens one");
    }

    // D9: a session belongs to its owner at the terminal. When the owner walks away or dies, their
    // next word or bracket closes the session OUT OF RANGE without applying it. Observed: the close
    // is not a failure: no attempt is spent, no lockout starts and no trip is counted.
    private static void CheckOwnerLeavesTerminal()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        SecurityTestRig.ArmActiveProfile();
        PlayerControllerB owner = PlayerOf(Owner);
        var log = new ActionLog(mainframe);

        ActionLog.BeganEvent walked = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D9");
        MainframePasswordBoard walkedBoard = MainframePasswordBoard.Generate(walked.Seed, walked.Difficulty);
        owner.transform.position = new Vector3(6f, 0f, 0f);
        int completed = log.Completed.Count;
        Submit(mainframe, MainframeAction.Login, walked.Token, WrongWords(walkedBoard, 1)[0], Owner);
        CheckClosedOutOfRange(mainframe, log, completed, walked.Token, "walked 6 m away and sent a wrong word");

        owner.transform.position = new Vector3(1f, 0f, 0f);
        completed = log.Completed.Count;
        Submit(mainframe, MainframeAction.Login, walked.Token, walkedBoard.Answer, Owner);
        Check(log.Completed.Count == completed && !mainframe.IsHacked,
            $"D9 the closed session's token must stay dead back at the terminal: completed={log.Completed.Count - completed} hacked={mainframe.IsHacked}.");

        ActionLog.BeganEvent died = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D9");
        MainframePasswordBoard diedBoard = MainframePasswordBoard.Generate(died.Seed, died.Difficulty);
        owner.isPlayerDead = true;
        completed = log.Completed.Count;
        Submit(mainframe, MainframeAction.Login, died.Token, diedBoard.Answer, Owner);
        CheckClosedOutOfRange(mainframe, log, completed, died.Token, "died at the terminal and sent the answer");

        owner.isPlayerDead = false;
        ActionLog.BeganEvent bracket = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D9");
        owner.transform.position = new Vector3(6f, 0f, 0f);
        completed = log.Completed.Count;
        UseBracket(mainframe, MainframeAction.Login, bracket.Token, 0, Owner);
        CheckClosedOutOfRange(mainframe, log, completed, bracket.Token, "walked 6 m away and used a bracket");

        owner.transform.position = new Vector3(1f, 0f, 0f);
        BeginSession(mainframe, log, MainframeAction.Login, Owner, "D9");
        Pass("D9", "an owner who walks away or dies closes the session OUT OF RANGE: word/bracket not applied, no attempt spent, no lockout, no trip");
    }

    // D11: the host's Update also watches the live session's owner (4 times a second). An owner who
    // walks away or dies without sending anything closes the session OUT OF RANGE, as in D9, so the
    // other players do not read IN USE until the 120 s idle timeout.
    private static void CheckOwnerLeavesWithoutInput()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        SecurityTestRig.ArmActiveProfile();
        PlayerControllerB owner = PlayerOf(Owner);
        var log = new ActionLog(mainframe);

        ActionLog.BeganEvent walked = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D11");
        HostUpdate(mainframe);
        Time.unscaledTime += 0.3f;
        HostUpdate(mainframe);
        Check(SessionLive(mainframe) && log.Completed.Count == 0,
            $"D11 an owner who stays at the terminal must keep the session: sessionLive={SessionLive(mainframe)} completed={log.Completed.Count}.");

        owner.transform.position = new Vector3(6f, 0f, 0f);
        Time.unscaledTime += 0.3f;
        int completed = log.Completed.Count;
        HostUpdate(mainframe);
        CheckClosedOutOfRange(mainframe, log, completed, walked.Token, "walked 6 m away and sent nothing", "D11");

        owner.transform.position = new Vector3(1f, 0f, 0f);
        ActionLog.BeganEvent died = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D11");
        owner.isPlayerDead = true;
        Time.unscaledTime += 0.3f;
        completed = log.Completed.Count;
        HostUpdate(mainframe);
        CheckClosedOutOfRange(mainframe, log, completed, died.Token, "died at the terminal and sent nothing", "D11");
        Pass("D11", "the host closes a session OUT OF RANGE when its owner walks away or dies without input: no attempt, lockout or trip");
    }

    private static void CheckClosedOutOfRange(MainframeSupport mainframe, ActionLog log, int completedBefore, uint token, string what, string row = "D9")
    {
        ActionLog.CompletedEvent closed = log.Completed.Count > completedBefore ? log.Completed[completedBefore] : default;
        MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
        SecurityProfile profile = CctvSecurityState.Current;
        bool sessionLive = SessionLive(mainframe);
        Check(log.Completed.Count == completedBefore + 1 && closed.Kind == MainframeAction.Login && closed.Token == token &&
              !closed.Success && closed.Text == "OUT OF RANGE" && log.Attempts.Count == 0 && log.Brackets.Count == 0 &&
              !sessionLive && !mainframe.IsHacked && login.Availability == MainframeActionAvailability.Available &&
              !mainframe.IsLockedOut && profile.Trips == 0 && profile.Heat == 0f,
            $"{row} the owner {what}: the session must close OUT OF RANGE with no attempt, lockout or trip: " +
            $"closes={log.Completed.Count - completedBefore} token={closed.Token}/{token} text='{closed.Text}' " +
            $"attempts={log.Attempts.Count} brackets={log.Brackets.Count} sessionLive={sessionLive} hacked={mainframe.IsHacked} " +
            $"login={login.Availability}/{login.Detail} lockedOut={mainframe.IsLockedOut} trips={profile.Trips} heat={profile.Heat}.");
    }

    // The replicated flag every peer reads as IN USE.
    private static bool SessionLive(MainframeSupport mainframe)
    {
        FieldInfo field = typeof(MainframeSupport).GetField("_actionSessionLive", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MainframeSupport._actionSessionLive is missing.");
        return ((NetworkVariable<bool>)field.GetValue(mainframe)).Value;
    }

    // D10 (D-A4 during a session): the splice overlay's legacy hack from a second player at the
    // terminal cannot complete the Login session another player is playing.
    private static void CheckLegacyHackDuringSession()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        SecurityTestRig.AddPlayer(Stranger, 5UL, new Vector3(0f, 0f, 1f));
        SecurityTestRig.ArmActiveProfile();
        var log = new ActionLog(mainframe);
        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D10");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);

        mainframe.MarkHackedServerRpc(SecurityTestRig.From(Stranger));
        MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
        Check(!mainframe.IsHacked && !mainframe.IsLockedOut && log.Completed.Count == 0 && CctvSecurityState.Current.Trips == 0 &&
              login.Availability == MainframeActionAvailability.Unavailable && login.Detail == MainframeActionSessionTable.InUseDetail,
            $"D10 a legacy hack from a second player 1 m away must be ignored while a Login session is live: " +
            $"hacked={mainframe.IsHacked} lockedOut={mainframe.IsLockedOut} completed={log.Completed.Count} " +
            $"trips={CctvSecurityState.Current.Trips} login={login.Availability}/{login.Detail}.");

        Submit(mainframe, MainframeAction.Login, began.Token, WrongWords(board, 1)[0], Owner);
        Check(log.Attempts.Count == 1 && log.Attempts[0].Token == began.Token && log.Attempts[0].AttemptsLeft == 3,
            $"D10 the live session must be untouched: attempts={log.Attempts.Count} " +
            $"attemptsLeft={(log.Attempts.Count > 0 ? log.Attempts[0].AttemptsLeft : -1)}.");
        Submit(mainframe, MainframeAction.Login, began.Token, board.Answer, Owner);
        Check(mainframe.IsHacked && log.Completed.Count == 1 && log.Completed[0].Token == began.Token && log.Completed[0].Success,
            $"D10 the owner must still finish the session: hacked={mainframe.IsHacked} completed={log.Completed.Count}.");
        Pass("D10", "a legacy hack from a second player at the terminal is ignored while a Login session is live");
    }

    // D12 (D-A4 during a lockout): the splice overlay's legacy hack from the player at the terminal
    // cannot log in a mainframe a failed Login session just locked out.
    private static void CheckLegacyHackDuringLockout()
    {
        SecurityTestRig.Reset(isServer: true);
        MainframeSupport mainframe = SpawnWithOwnerAtTerminal();
        var log = new ActionLog(mainframe);
        ActionLog.BeganEvent began = BeginSession(mainframe, log, MainframeAction.Login, Owner, "D12");
        MainframePasswordBoard board = MainframePasswordBoard.Generate(began.Seed, began.Difficulty);
        foreach (string word in WrongWords(board, MainframeActionSessionTable.MaxAttempts))
            Submit(mainframe, MainframeAction.Login, began.Token, word, Owner);
        Check(mainframe.IsLockedOut && !mainframe.IsHacked, "D12 setup: four wrong words must lock the mainframe out without a login.");

        mainframe.MarkHackedServerRpc(SecurityTestRig.From(Owner));
        MainframeActionState login = mainframe.GetActionState(MainframeAction.Login);
        Check(!mainframe.IsHacked && mainframe.IsLockedOut && login.Availability == MainframeActionAvailability.LockedOut,
            $"D12 a legacy hack from the player at the terminal must be ignored while the mainframe is locked out: " +
            $"hacked={mainframe.IsHacked} lockedOut={mainframe.IsLockedOut} login={login.Availability}.");
        Pass("D12", "a legacy hack from the player at the terminal is ignored while the mainframe is locked out");
    }

    // A physical host mainframe at the origin with the owner's player 1 m away: the host only runs a
    // session for a living player at the terminal.
    private static MainframeSupport SpawnWithOwnerAtTerminal()
    {
        MainframeSupport mainframe = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.AddPlayer(Owner, OwnerPlayerIndex, new Vector3(1f, 0f, 0f));
        return mainframe;
    }

    private static PlayerControllerB PlayerOf(ulong clientId) =>
        Array.Find(StartOfRound.Instance.allPlayerScripts, player => player.actualClientId == clientId);

    private static ActionLog.BeganEvent BeginSession(MainframeSupport mainframe, ActionLog log, MainframeAction kind, ulong sender, string row)
    {
        int began = log.Began.Count;
        int completed = log.Completed.Count;
        Begin(mainframe, kind, sender);
        Check(log.Began.Count == began + 1 && log.Completed.Count == completed,
            $"{row} setup: BeginAction({kind}) from client {sender} must open a session: began={log.Began.Count - began} " +
            $"refused='{(log.Completed.Count > completed ? log.Completed[completed].Text : string.Empty)}'.");
        ActionLog.BeganEvent session = log.Began[began];
        Check(session.Kind == kind && session.Token != 0u, $"{row} setup: session must carry {kind} and a token: kind={session.Kind} token={session.Token}.");
        return session;
    }

    // Wrong words straight off the host's board, most similar first, so likeness is non-trivial.
    private static string[] WrongWords(MainframePasswordBoard board, int count)
    {
        var words = new List<string>();
        foreach (string word in board.Words)
            if (!string.Equals(word, board.Answer, StringComparison.Ordinal))
                words.Add(word);
        words.Sort((a, b) => MainframePasswordBoard.Likeness(b, board.Answer).CompareTo(MainframePasswordBoard.Likeness(a, board.Answer)));
        if (words.Count < count)
            throw new InvalidOperationException($"Board has {words.Count} wrong words; {count} needed.");
        return words.GetRange(0, count).ToArray();
    }

    internal static void Begin(MainframeSupport mainframe, MainframeAction kind, ulong sender) =>
        Rpc(mainframe, "BeginActionServerRpc", (int)kind, SecurityTestRig.From(sender));

    internal static void Submit(MainframeSupport mainframe, MainframeAction kind, uint token, string word, ulong sender) =>
        Rpc(mainframe, "SubmitActionWordServerRpc", (int)kind, token, word, SecurityTestRig.From(sender));

    private static void Cancel(MainframeSupport mainframe, MainframeAction kind, uint token, ulong sender) =>
        Rpc(mainframe, "CancelActionServerRpc", (int)kind, token, SecurityTestRig.From(sender));

    private static void UseBracket(MainframeSupport mainframe, MainframeAction kind, uint token, int bracketIndex, ulong sender) =>
        Rpc(mainframe, "UseBracketServerRpc", (int)kind, token, bracketIndex, SecurityTestRig.From(sender));

    // One frame of the host mainframe's Update (the idle and owner-range closes).
    private static void HostUpdate(MainframeSupport mainframe) => Rpc(mainframe, "Update");

    private static void Rpc(MainframeSupport mainframe, string name, params object[] args)
    {
        MethodInfo method = typeof(MainframeSupport).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MainframeSupport." + name + " is missing.");
        try
        {
            method.Invoke(mainframe, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    private sealed class ActionLog
    {
        internal readonly struct BeganEvent
        {
            internal readonly MainframeAction Kind;
            internal readonly uint Token;
            internal readonly int Seed;
            internal readonly MainframeActionDifficulty Difficulty;
            internal BeganEvent(MainframeAction kind, uint token, int seed, MainframeActionDifficulty difficulty)
            { Kind = kind; Token = token; Seed = seed; Difficulty = difficulty; }
        }

        internal readonly struct AttemptEvent
        {
            internal readonly MainframeAction Kind;
            internal readonly uint Token;
            internal readonly int AttemptsLeft;
            internal readonly int Likeness;
            internal readonly string Word;
            internal AttemptEvent(MainframeAction kind, uint token, int attemptsLeft, int likeness, string word)
            { Kind = kind; Token = token; AttemptsLeft = attemptsLeft; Likeness = likeness; Word = word; }
        }

        internal readonly struct CompletedEvent
        {
            internal readonly MainframeAction Kind;
            internal readonly uint Token;
            internal readonly bool Success;
            internal readonly string Text;
            internal CompletedEvent(MainframeAction kind, uint token, bool success, string text)
            { Kind = kind; Token = token; Success = success; Text = text; }
        }

        internal readonly List<BeganEvent> Began = new List<BeganEvent>();
        internal readonly List<AttemptEvent> Attempts = new List<AttemptEvent>();
        internal readonly List<CompletedEvent> Completed = new List<CompletedEvent>();
        internal readonly List<int> Brackets = new List<int>();

        internal ActionLog(MainframeSupport mainframe)
        {
            mainframe.ActionBegan += (kind, token, seed, difficulty) => Began.Add(new BeganEvent(kind, token, seed, difficulty));
            mainframe.ActionAttempt += (kind, token, left, likeness, word) => Attempts.Add(new AttemptEvent(kind, token, left, likeness, word));
            mainframe.ActionCompleted += (kind, token, success, text) => Completed.Add(new CompletedEvent(kind, token, success, text));
            mainframe.BracketUsed += (kind, token, index, effect, left) => Brackets.Add(index);
        }
    }

    private sealed class RecordingResponder : ISecurityResponder
    {
        internal readonly List<SecurityTripContext> Dispatched = new List<SecurityTripContext>();
        public bool Dispatch(in SecurityTripContext ctx)
        {
            Dispatched.Add(ctx);
            return true;
        }
        public void RecallAll() { }
        public void SetHoldDespawn(bool hold) { }
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
