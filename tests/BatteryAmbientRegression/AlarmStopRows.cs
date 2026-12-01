using UnityEngine;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using static Checks;

internal static class AlarmStopRows
{
    internal static void Run()
    {
        QuietStopsAndRearms();
        ContinuousHitsRefreshQuietDeadline();
        PendingClipExpires();
        DepartureStopsAndRejectsDelayedHits();
        NonTerminalStopKeepsOutageLatch();
        HostStopReachesClient();
        TrackedAttackerSurvivesLongSwingGaps();
        ClientBackstopUsesThirtySeconds();
    }

    private static ExternalBatteryStation NewStation(bool server = true)
    {
        StartOfRound.Instance = new() { shipHasLanded = true };
        Time.unscaledTime = 0f;
        ShipSystemsController.Server = server;
        var station = new ExternalBatteryStation();
        station._controller.Server = server;
        return station;
    }

    private static void Hit(ExternalBatteryStation station, float time)
    {
        Time.unscaledTime = time;
        ShipSystemsController.Server = station._controller.Server;
        station.StartSabotageAlarm("player-hit");
    }

    private static void Tick(ExternalBatteryStation station, float time)
    {
        Time.unscaledTime = time;
        ShipSystemsController.Server = station._controller.Server;
        station.Tick();
    }

    private static void End(ExternalBatteryStation station, string reason)
    {
        ShipSystemsController.Server = station._controller.Server;
        station.EndSabotageAlarm(reason);
    }

    private static void QuietStopsAndRearms()
    {
        var station = NewStation();
        Hit(station, 0f);
        Tick(station, 4.9f);
        bool beforeDeadline = station.Alarm?.isPlaying == true && station.Alarm.playCount == 1;
        Tick(station, 5f);
        bool stopped = station.Alarm?.isPlaying == false;
        Hit(station, 5.1f);
        Check(beforeDeadline && stopped && station.Alarm?.isPlaying == true && station.Alarm.playCount == 2,
            "[1560-B2-R9] Host quiet stops at five seconds, not before, and the next hit starts a new alarm");
    }

    private static void ContinuousHitsRefreshQuietDeadline()
    {
        var station = NewStation();
        Hit(station, 0f);
        bool continuous = true;
        for (int tenth = 1; tenth <= 200; tenth++)
        {
            float time = tenth / 10f;
            if (tenth % 16 == 0) Hit(station, time);
            Tick(station, time);
            continuous &= station.Alarm?.isPlaying == true && station.Alarm.playCount == 1;
        }
        Check(continuous && station._controller.AlarmStopBroadcasts == 0,
            "[1560-B2-R10] Hits every 1.6 seconds keep one alarm playing continuously for twenty seconds");
    }

    private static void PendingClipExpires()
    {
        var station = NewStation();
        station._controller.BatteryAlarmClip = null;
        Hit(station, 0f);
        Tick(station, 4.9f);
        bool pending = station.Alarm == null && station._controller.AlarmStopBroadcasts == 0;
        Tick(station, 5f);
        station._controller.BatteryAlarmClip = new();
        Tick(station, 5.1f);
        Check(pending && station.Alarm == null && station._controller.AlarmStopBroadcasts == 1,
            "[1560-B2-R11] Host quiet expiry cancels a pending clip so late loading cannot start the alarm");
    }

    private static void DepartureStopsAndRejectsDelayedHits()
    {
        foreach (string departure in new[] { "airborne", "leaving", "orbit" })
        {
            var station = NewStation();
            Hit(station, 0f);
            bool started = station.Alarm?.isPlaying == true;
            if (departure == "airborne") StartOfRound.Instance.shipHasLanded = false;
            else if (departure == "leaving") StartOfRound.Instance.shipIsLeaving = true;
            else StartOfRound.Instance.inShipPhase = true;
            Tick(station, .1f);
            bool stopped = station.Alarm?.isPlaying == false;
            Hit(station, .2f);
            Tick(station, .2f);
            bool delayedRejected = station.Alarm?.isPlaying == false && station.Alarm.playCount == 1;
            StartOfRound.Instance.shipHasLanded = true;
            StartOfRound.Instance.shipIsLeaving = false;
            StartOfRound.Instance.inShipPhase = false;
            Hit(station, .3f);
            Check(started && stopped && delayedRejected && station.Alarm?.isPlaying == true && station.Alarm.playCount == 2,
                $"[1560-B2-R12] {departure} stops immediately, rejects delayed hits, and permits a new landed hit");
        }
    }

    private static void NonTerminalStopKeepsOutageLatch()
    {
        var station = NewStation();
        Hit(station, 0f);
        bool started = station.Alarm?.isPlaying == true;
        station.Break();
        Tick(station, .1f);
        bool brokenStopped = station.Alarm?.isPlaying == false;
        End(station, "host-stop");
        // A stale healthy snapshot must not bypass the terminal stop even after a host stop arrives.
        station.Repair();
        Hit(station, .2f);
        Tick(station, .2f);
        Check(started && brokenStopped && station.Alarm?.isPlaying == false && station.Alarm.playCount == 1,
            "[1560-B2-R13] A non-terminal host stop cannot unblock the terminal outage latch");
    }

    private static void HostStopReachesClient()
    {
        var host = NewStation();
        var client = NewStation(server: false);
        Hit(host, 0f);
        Hit(client, 0f);
        Tick(host, 4.9f);
        Tick(client, 4.9f);
        bool bothPlaying = host.Alarm?.isPlaying == true && client.Alarm?.isPlaying == true;
        Tick(host, 5f);
        Tick(client, 5f);
        bool hostQuietOnly = host.Alarm?.isPlaying == false && host._controller.AlarmStopBroadcasts == 1 &&
            client.Alarm?.isPlaying == true;
        End(client, "host-stop");
        bool delivered = client.Alarm?.isPlaying == false;
        End(host, "quiet");
        End(client, "host-stop");
        Hit(client, 5.1f);
        StartOfRound.Instance.shipIsLeaving = true;
        Tick(client, 5.2f);
        Check(bothPlaying && hostQuietOnly && delivered && host._controller.AlarmStopBroadcasts == 1 &&
            client.Alarm?.isPlaying == false && client._controller.AlarmStopBroadcasts == 0,
            "[1560-B2-R14] Host quiet broadcasts one stop; delivery and local departure stop the client without rebroadcast");
    }

    private static void TrackedAttackerSurvivesLongSwingGaps()
    {
        var station = NewStation();
        station.HasTrackedAttackers = true;
        Hit(station, 0f);
        bool continuous = true;
        for (int second = 1; second <= 40; second++)
        {
            if (second % 8 == 0) Hit(station, second);
            Tick(station, second);
            continuous &= station.Alarm?.isPlaying == true && station.Alarm.playCount == 1 &&
                station._controller.AlarmStopBroadcasts == 0;
        }
        station.HasTrackedAttackers = false;
        Tick(station, 44.9f);
        bool beforeDeadline = station.Alarm?.isPlaying == true;
        Tick(station, 45f);
        Check(continuous && beforeDeadline && station.Alarm?.isPlaying == false &&
            station._controller.AlarmStopBroadcasts == 1,
            "[1560-B2-R16] Tracked attackers keep one alarm across eight-second swing gaps for forty seconds; untracked quiet still expires");
    }

    private static void ClientBackstopUsesThirtySeconds()
    {
        var station = NewStation(server: false);
        Hit(station, 0f);
        Tick(station, 5f);
        bool noHostQuiet = station.Alarm?.isPlaying == true && station.Alarm.playCount == 1;
        Tick(station, 29.9f);
        bool beforeDeadline = station.Alarm?.isPlaying == true;
        Tick(station, 30f);
        Check(noHostQuiet && beforeDeadline && station.Alarm?.isPlaying == false &&
            station._controller.AlarmStopBroadcasts == 0,
            "[1560-B2-R17] Without host delivery the client stays audible at five and 29.9 seconds, then stops at thirty without broadcasting");
    }
}
