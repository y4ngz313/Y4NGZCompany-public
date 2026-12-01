using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Monitor;
using static Checks;

namespace PerformanceReportRegression
{
    // The ship-ready hold: the days-left popup waits for the ship to be ready to land. t = 0 is the end-game
    // stats trigger; the ship-ready hold is set then (HoldUntilShipReady), vanilla's DisplayDaysLeft arrives at
    // 12.0 s (16.0 s with a death) and the ship is ready 1.7 s later (ReleaseShipReadyHold). Every row calls
    // the gate exactly as the patches do.
    internal static partial class DaysLeftPopupRows
    {
        private const float Settle = DaysLeftPopupReplayGate.LeaseSettleSeconds;
        private const float Buffer = DaysLeftPopupReplayGate.ReportBufferSeconds;
        private const float Bound = DaysLeftPopupReplayGate.LeaseBoundSeconds;
        private const string ShipNotReadyLine = "The ship was not ready to land";

        private static void RunShipReady()
        {
            ShipReadyTable();
            ShipReadyClock();
            ClientRewardGap();
            NoReport();
            FiredDrop();
            ChallengeFile();
            Disconnect();
            AutomaticLeaveInWindow();
            HoldFromLastLobby();
            NewLobby();
            ShipLeave();
            Landing();
            LateJoiner();
            Bound60();
            BatteryDuringReport();
            ChromeMapping();
        }

        private static void ShipReadyTable()
        {
            foreach (float speed in new[] { 1f, 0.97f, 0.8f, 0.7f })
            {
                foreach (bool death in new[] { false, true })
                {
                    foreach (string kind in new[] { "neither", "rewards", "takeover" })
                        ShipReadyCase(speed, death, kind);
                }
            }
        }

        private static void ShipReadyCase(float speed, bool death, string kind)
        {
            string tag = $"[1955-S20-popup-ship-ready-table] speed={speed:0.00} death={death} case={kind}";
            FreshMonitors();
            var t = new Timeline();
            float e = 11.65f / speed;
            float r = death && e > 12f ? Math.Max(e + 1.5f, e + 4.267f) : e + 1.5f;
            float s = death ? 17.7f : 13.7f;
            ScheduleRound(t, tag, 0f, r, death ? 16f : 12f, s);

            float lastClear = r;
            float leaseEnd = 0f;
            if (kind != "neither")
            {
                t.HoldReport(s, s + 6f);
                lastClear = Math.Max(lastClear, s + 6f);
            }

            if (kind == "rewards")
            {
                leaseEnd = s + 7f;
                t.Lease(s, leaseEnd, RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            }
            else if (kind == "takeover")
            {
                leaseEnd = s + 24f;
                t.Lease(s, s + 17f, TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
                t.Lease(s + 17f, leaseEnd, RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            }

            lastClear = Math.Max(lastClear, leaseEnd);
            float expected = Math.Max(lastClear + (kind != "neither" ? Settle : Buffer), s + Settle);
            bool expectedChrome = kind == "neither" && r >= s + Settle;
            t.StepTo(80f);

            ExpectOneReplay(t, expected, 2, expectedChrome, tag, frames: 2);
            float at = t.ReplayTimes[0];
            Check(at >= s + Settle - 1e-3f, $"{tag} never replays before ship-ready + {Settle:0} s ({s + Settle:0.000} s), got {at:0.000} s");
            Check(at >= leaseEnd - 1e-3f, $"{tag} never replays while a lease is held until {leaseEnd:0.000} s, got {at:0.000} s");
            if (speed == 0.8f && kind == "neither")
                Check(Math.Abs(at - (death ? 19.70f : 16.21f)) <= 2 * Frame, $"{tag} replays at {(death ? 19.70f : 16.21f):0.00} s within two frames, got {at:0.000} s");

            PassShipReady("ship-ready-table",
                $"speed={speed:0.00} death={death} case={kind} R={r:0.000} S={s:0.000} replay={at:0.000} chrome={t.ReplayChromeHolds[0]}");
        }

        private static void ShipReadyClock()
        {
            const string tag = "[1955-S20-popup-ship-ready-clock]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 13.705f);
            t.StepTo(30f);

            float firstFrame = (float)Math.Ceiling(15.705f * Hz) / Hz;
            ExpectOneReplay(t, firstFrame, 2, false, tag);
            Check(t.ReplayTimes[0] >= 15.705f, $"{tag} replays no earlier than the release (13.705 s) plus 2 s, got {t.ReplayTimes[0]:0.000} s");
            PassShipReady("ship-ready-clock", $"released between frames at 13.705 s, replay at {t.ReplayTimes[0]:0.000} s (first frame at or after 15.705 s)");
        }

        private static void ClientRewardGap()
        {
            const string tag = "[1955-S20-popup-client-reward-gap]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 13.8f);
            t.Lease(14.1f, 21.1f, RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            t.StepTo(23.05f);
            Check(t.ReplayTimes.Count == 0, $"{tag} no replay before 23.1 s, got {t.ReplayTimes.Count} by {t.Now:0.000} s");
            t.StepTo(40f);

            ExpectOneReplay(t, 23.1f, 2, false, tag);
            PassShipReady("client-reward-gap", $"released 13.8 s, reward lease 14.1 to 21.1 s: replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        private static void NoReport()
        {
            const string tag = "[1955-S20-popup-no-report]";
            FreshMonitors();
            var plain = new Timeline();
            ScheduleRound(plain, tag + " no death", 0f, 0f, 12f, 13.7f);
            plain.StepTo(30f);
            ExpectOneReplay(plain, 15.7f, 2, false, tag + " no death");

            FreshMonitors();
            var death = new Timeline();
            ScheduleRound(death, tag + " death", 0f, 0f, 16f, 17.7f);
            death.StepTo(40f);
            ExpectOneReplay(death, 19.7f, 2, false, tag + " death");

            PassShipReady("no-report",
                $"no report gate: replay at {plain.ReplayTimes[0]:0.000} s (chrome={plain.ReplayChromeHolds[0]}); with a death {death.ReplayTimes[0]:0.000} s (chrome={death.ReplayChromeHolds[0]})");
        }

        private static void FiredDrop()
        {
            const string tag = "[1955-S20-popup-fired-drop]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 44.3f, daysLeft: 0);
            t.At(13.7f, t.Gate.Reset);
            t.StepTo(60f);
            Check(t.ReplayTimes.Count == 0, $"{tag} a popup dropped by the firing never replays, got {t.ReplayTimes.Count} by 60 s");

            bool queued = t.Queue(2, out bool startRun);
            Check(!queued && !startRun, $"{tag} after the release at 44.3 s the next call with nothing held runs at once");
            PassShipReady("fired-drop", $"Reset at 13.7 s, release at 44.3 s: replays=0 by {t.Now:0.000} s, later call runs at once");
        }

        private static void ChallengeFile()
        {
            const string tag = "[1955-S20-popup-challenge]";
            FreshMonitors();
            var t = new Timeline();
            t.At(0f, t.Gate.HoldUntilShipReady);
            t.At(15.7f, () => t.Gate.ReleaseShipReadyHold(15.7f));
            t.StepTo(20f);

            bool queued = t.Queue(2, out bool startRun);
            Check(!queued && !startRun, $"{tag} a hold released with nothing queued lets the next call run at once");
            Check(t.ReplayTimes.Count == 0, $"{tag} nothing was queued, so nothing replays, got {t.ReplayTimes.Count}");
            PassShipReady("challenge", "hold released at 15.7 s with no queue: the call at 20 s runs at once, replays=0");
        }

        private static void Disconnect()
        {
            const string tag = "[1955-S20-popup-disconnect]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 13.7f);
            t.At(13f, t.Gate.Reset);
            t.StepTo(30f);
            Check(t.ReplayTimes.Count == 0, $"{tag} a queue cleared by the disconnect never replays, got {t.ReplayTimes.Count} by 30 s");
            PassShipReady("disconnect", $"Reset at 13.0 s: replays=0 by {t.Now:0.000} s");
        }

        // The automatic leave with every player dead cancels the queue before the popup is called: the call
        // still queues behind the hold the stats fill set.
        private static void AutomaticLeaveInWindow()
        {
            const string tag = "[1955-S20-popup-automatic-leave-in-window]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 16f, 17.7f);
            t.At(5f, t.Gate.Reset);
            t.StepTo(30f);

            ExpectOneReplay(t, 19.7f, 2, false, tag);
            PassShipReady("automatic-leave-in-window", $"Reset at 5.0 s, popup call at 16.0 s, ship ready at 17.7 s: replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        // This peer's disconnect cancels the queue but keeps the hold; a new StartOfRound forgets it.
        private static void HoldFromLastLobby()
        {
            const string tag = "[1955-S20-popup-hold-from-last-lobby]";
            FreshMonitors();
            var forgotten = new Timeline();
            var kept = new Timeline();
            foreach (Timeline t in new[] { forgotten, kept })
            {
                ScheduleRound(t, tag, 0f, 13.15f, 12f, -1f);
                t.At(13f, t.Gate.Reset);
            }

            forgotten.At(90f, forgotten.Gate.ForgetShipReadyHold);
            forgotten.StepTo(100f);
            kept.StepTo(100f);

            bool forgottenQueued = forgotten.Queue(2, out bool forgottenRun);
            Check(!forgottenQueued && !forgottenRun, $"{tag} after the new session forgot the last lobby's hold, the call at 100 s runs at once");
            bool keptQueued = kept.Queue(2, out bool keptRun);
            Check(keptQueued && keptRun, $"{tag} without the forget, the last lobby's hold queues the call at 100 s");
            PassShipReady("hold-from-last-lobby", $"Reset at 13.0 s: with the forget at 90 s the call at 100 s runs at once, without it it queues");
        }

        private static void NewLobby()
        {
            const string tag = "[1955-S20-popup-new-lobby]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, -1f);
            t.Lease(13.2f, 13.5f, BatteryOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.Safety);
            t.At(13.6f, t.Gate.Reset);
            ScheduleRound(t, tag, 100f, 16.06f, 12f, 13.7f);
            t.StepTo(99f);
            Check(t.ReplayTimes.Count == 0, $"{tag} the first lobby's queue was reset and never replays, got {t.ReplayTimes.Count}");
            t.StepTo(140f);

            ExpectOneReplay(t, 100f + 16.06f + Buffer, 2, true, tag, frames: 2);
            PassShipReady("new-lobby", $"first lobby reset at 13.6 s: replays=0; second lobby replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        private static void ShipLeave()
        {
            const string tag = "[1955-S20-popup-ship-leave]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 13.7f);
            t.Lease(13.7f, 40f, TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            t.At(20f, t.Gate.Reset);
            ScheduleRound(t, tag, 110f, 16.06f, 12f, 13.7f);
            t.StepTo(100f);
            Check(t.ReplayTimes.Count == 0, $"{tag} a queue dropped behind a takeover by the ship leaving never replays, got {t.ReplayTimes.Count} by 100 s");
            t.StepTo(150f);

            ExpectOneReplay(t, 110f + 16.06f + Buffer, 2, true, tag, frames: 2);
            PassShipReady("ship-leave", $"takeover to 40 s, Reset at 20 s: replays=0 through 100 s; next round replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        private static void Landing()
        {
            const string tag = "[1955-S20-popup-landing]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, 14f);
            t.StepTo(30f);

            ExpectOneReplay(t, 16f, 2, false, tag);
            PassShipReady("landing", $"released by the landing at 14.0 s: replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        private static void LateJoiner()
        {
            const string tag = "[1955-S20-popup-late-joiner]";
            FreshMonitors();
            var t = new Timeline();
            bool queued = true;
            bool startRun = true;
            t.At(13.7f, () => t.Gate.ReleaseShipReadyHold(13.7f));
            t.At(14f, () => queued = t.Queue(2, out startRun));
            t.StepTo(20f);

            Check(!queued && !startRun, $"{tag} a joiner that never set the hold runs the call at once");
            Check(t.ReplayTimes.Count == 0, $"{tag} nothing was queued, so nothing replays, got {t.ReplayTimes.Count}");
            PassShipReady("late-joiner", "release without a hold at 13.7 s: the call at 14.0 s runs at once, replays=0");
        }

        private static void Bound60()
        {
            const string tag = "[1955-S20-popup-bound]";
            FreshMonitors();
            var t = new Timeline();
            ScheduleRound(t, tag, 0f, 13.15f, 12f, -1f);
            t.StepTo(120f);

            float boundFrom = (float)Math.Ceiling(13.15f * Hz - 1e-3f) / Hz;
            ExpectOneReplay(t, boundFrom + Bound + Buffer, 2, false, tag);
            Check(t.LogLinesWith(BoundLine) == 1, $"{tag} the bound line logs once, got {t.LogLinesWith(BoundLine)}");
            Check(t.LogLinesWith(ShipNotReadyLine) == 1, $"{tag} the ship-not-ready line logs once, got {t.LogLinesWith(ShipNotReadyLine)}");
            PassShipReady("bound", $"never released, report clear at {boundFrom:0.000} s: replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}");
        }

        private static void BatteryDuringReport()
        {
            const string tag = "[1955-S20-popup-battery-during-report]";
            FreshMonitors();
            var t = new Timeline();
            t.HoldReport(0f, 10f);
            QueueAt(t, tag, 2f, 2);
            foreach (string surface in MonitorSurfaces.All)
                t.Lease(3f, 4.5f, BatteryOwner, surface, MonitorPriority.Safety);
            t.StepTo(30f);

            ExpectOneReplay(t, 10f + Buffer, 2, true, tag, frames: 2);
            Check(t.LogLinesWith(LeaseWaitLine) == 0, $"{tag} a battery warning is never the takeover/reward wait, got {t.LogLinesWith(LeaseWaitLine)} lines");
            PassShipReady("battery-during-report", $"battery 3.0 to 4.5 s inside the report: replay at {t.ReplayTimes[0]:0.000} s, chrome={t.ReplayChromeHolds[0]}, lease-wait lines=0");
        }

        private static void ChromeMapping()
        {
            const string tag = "[1955-S20-popup-chrome-mapping]";

            FreshMonitors();
            var reportOnly = new Timeline();
            reportOnly.HoldReport(0f, 5f);
            QueueAt(reportOnly, tag, 2f, 2);
            bool reportOnlyChrome = ChromeAfterOneReplay(reportOnly, tag + " report only");

            FreshMonitors();
            var shipInReport = new Timeline();
            ScheduleRound(shipInReport, tag, 0f, 16.06f, 12f, 13.7f);
            bool shipInReportChrome = ChromeAfterOneReplay(shipInReport, tag + " ship-ready inside the report");

            FreshMonitors();
            var shipAfterReport = new Timeline();
            ScheduleRound(shipAfterReport, tag, 0f, 13.15f, 12f, 13.7f);
            bool shipAfterReportChrome = ChromeAfterOneReplay(shipAfterReport, tag + " ship-ready after the report");

            FreshMonitors();
            var takeover = new Timeline();
            ScheduleRound(takeover, tag, 0f, 13.15f, 12f, 13.7f);
            takeover.Lease(13.7f, 20f, TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            bool takeoverChrome = ChromeAfterOneReplay(takeover, tag + " takeover");

            FreshMonitors();
            var battery = new Timeline();
            battery.HoldReport(0f, 13.15f);
            QueueAt(battery, tag, 12f, 2);
            battery.Lease(13.2f, 14f, BatteryOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.Safety);
            bool batteryChrome = ChromeAfterOneReplay(battery, tag + " battery after the report");

            Check(reportOnlyChrome, $"{tag} the report alone keeps the chrome hold");
            Check(shipInReportChrome, $"{tag} a ship-ready hold inside the report keeps the chrome hold");
            Check(!shipAfterReportChrome, $"{tag} a ship-ready hold after the report drops the chrome hold");
            Check(!takeoverChrome, $"{tag} a takeover drops the chrome hold");
            Check(!batteryChrome, $"{tag} a battery warning after the report drops the chrome hold");
            PassShipReady("chrome-mapping",
                $"report only={reportOnlyChrome}, ship-ready inside report (0.8)={shipInReportChrome}, ship-ready after report (1.0)={shipAfterReportChrome}, " +
                $"takeover={takeoverChrome}, battery after report={batteryChrome}");
        }

        private static bool ChromeAfterOneReplay(Timeline t, string row)
        {
            t.StepTo(60f);
            Check(t.ReplayTimes.Count == 1, $"{row} replays exactly once, got {t.ReplayTimes.Count}");
            return t.ReplayChromeHolds[0];
        }

        // One round end as the patches drive it: the ship-ready hold set at t0 (the stats fill), a report gate held
        // for reportEnd seconds from t0, the vanilla popup call at t0 + queueAt and the ship ready at t0 + releaseAt
        // (a negative releaseAt never releases).
        private static void ScheduleRound(Timeline t, string tag, float t0, float reportEnd, float queueAt, float releaseAt, int daysLeft = 2)
        {
            t.At(t0, t.Gate.HoldUntilShipReady);
            if (reportEnd > 0f)
                t.HoldReport(t0, t0 + reportEnd);

            QueueAt(t, tag, t0 + queueAt, daysLeft);
            if (releaseAt >= 0f)
                t.At(t0 + releaseAt, () => t.Gate.ReleaseShipReadyHold(t0 + releaseAt));
        }

        private static void QueueAt(Timeline t, string tag, float at, int daysLeft) =>
            t.At(at, () =>
            {
                bool queued = t.Queue(daysLeft, out bool startRun);
                Check(queued && startRun, $"{tag} the popup call at {at:0.000} s queues the popup and starts one run");
            });

        private static void PassShipReady(string row, string detail) =>
            Console.WriteLine($"PASS [1955-S20-popup-{row}] {detail}");
    }
}
