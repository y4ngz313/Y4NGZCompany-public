using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Monitor;
using static Checks;

namespace PerformanceReportRegression
{
    // The days-left popup's replay gate, stepped at 60 Hz against the real monitor arbiter, the way the
    // DisplayDaysLeft prefix, the ship-ready patches and the replay coroutine call it. Report gates are the
    // caller's bool; leases are real arbiter leases on fake surfaces.
    internal static partial class DaysLeftPopupRows
    {
        private const int Hz = 60;
        private const float Frame = 1f / Hz;
        private const string TakeoverOwner = "Test:Takeover";
        private const string RewardOwner = "Test:Reward";
        private const string BatteryOwner = "Test:Battery";
        private const string LeaseWaitLine = "now waits on the takeover/reward screen";
        private const string BoundLine = "on monitor leases since the report cleared";

        internal static void Run()
        {
            HoldsThePopupWhileATakeoverOwnsTheWall();
            HoldsThePopupWhileARewardScreenOwnsTheAnnouncementScreens();
            ReplaysTheLatestValueOnceASettleAfterTheTakeoverEnds();
            KeepsHoldingThroughALeverPullDuringATakeover();
            BridgesTheClientGapBetweenTheTakeoverAndTheRewardScreen();
            BoundsABatteryWarningButNeverATakeover();
            ReplaysAfterTheReportBufferWithoutALease();
            SendsThePopupBackToWaitingForALeaseTakenInsideTheBuffer();
            DropsACancelledPopupAndStartsTheNextQueueFresh();
            RunShipReady();
        }

        private static void HoldsThePopupWhileATakeoverOwnsTheWall()
        {
            FreshMonitors();
            Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline();
            bool queued = t.Queue(3, out bool startRun);
            Check(queued && startRun,
                "[1955-S6-popup-a] with every report gate clear, a takeover lease on the wall queues the popup and starts one run");

            t.StepTo(30f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-a] no replay while the takeover holds the wall, got {t.ReplayTimes.Count} by 30 s");
            Pass("a", $"takeover (QuotaTakeover on {MonitorSurfaces.MonitorWall}), report clear: queued={queued}, startRun={startRun}, " +
                $"replays=0 over {t.Frames} frames ({t.Now:0.000} s at {Hz} Hz)");
        }

        private static void HoldsThePopupWhileARewardScreenOwnsTheAnnouncementScreens()
        {
            FreshMonitors();
            Take(RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            var t = new Timeline();
            bool queued = t.Queue(3, out bool startRun);
            Check(queued && startRun,
                "[1955-S6-popup-b] with every report gate clear, a reward-screen lease on the announcement screens queues the popup and starts one run");

            t.StepTo(30f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-b] no replay while the reward screen holds its surface, got {t.ReplayTimes.Count} by 30 s");
            Pass("b", $"reward (QuotaAnnouncement on {MonitorSurfaces.AnnouncementScreens}), report clear: queued={queued}, startRun={startRun}, " +
                $"replays=0 over {t.Frames} frames ({t.Now:0.000} s at {Hz} Hz)");
        }

        private static void ReplaysTheLatestValueOnceASettleAfterTheTakeoverEnds()
        {
            FreshMonitors();
            MonitorLease takeover = Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline();
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-c] the takeover queues the popup");

            t.StepTo(5f);
            float requeuedAt = t.Now;
            bool requeued = t.Queue(2, out bool restarted);
            Check(requeued && !restarted,
                "[1955-S6-popup-c] a second DisplayDaysLeft while queued replaces the value and starts no second run");

            t.StepTo(12f);
            Check(t.ReplayTimes.Count == 0, "[1955-S6-popup-c] no replay while the takeover holds");
            MonitorArbiter.Release(takeover);
            float releasedAt = t.Now;
            t.StepTo(30f);

            ExpectOneReplay(t, releasedAt + DaysLeftPopupReplayGate.LeaseSettleSeconds, 2, false, "[1955-S6-popup-c]");
            Pass("c", $"takeover released at {releasedAt:0.000} s, replay at {t.ReplayTimes[0]:0.000} s " +
                $"(release + {t.ReplayTimes[0] - releasedAt:0.000} s), daysLeft={t.ReplayValues[0]} (queued 3, replaced by 2 at {requeuedAt:0.000} s), " +
                $"chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count} by {t.Now:0.000} s");
        }

        private static void KeepsHoldingThroughALeverPullDuringATakeover()
        {
            FreshMonitors();
            MonitorLease takeover = Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline { ReportHeld = true };
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-d] the report and the takeover queue the popup");

            t.StepTo(3f);
            // The lever pull's HUD restore clears every report gate; the takeover keeps its lease.
            t.ReportHeld = false;
            float leverAt = t.Now;
            t.StepTo(20f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-d] no replay between the report gates clearing at {leverAt:0.000} s and the takeover's end, got {t.ReplayTimes.Count}");

            MonitorArbiter.Release(takeover);
            float releasedAt = t.Now;
            t.StepTo(30f);

            ExpectOneReplay(t, releasedAt + DaysLeftPopupReplayGate.LeaseSettleSeconds, 3, false, "[1955-S6-popup-d]");
            Pass("d", $"report gates cleared at {leverAt:0.000} s under the takeover (report-only replay would be {leverAt + DaysLeftPopupReplayGate.ReportBufferSeconds:0.000} s), " +
                $"takeover released at {releasedAt:0.000} s, replay at {t.ReplayTimes[0]:0.000} s, chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count}");
        }

        private static void BridgesTheClientGapBetweenTheTakeoverAndTheRewardScreen()
        {
            FreshMonitors();
            MonitorLease takeover = Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline();
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-e] the takeover queues the popup");

            t.StepTo(10f);
            MonitorArbiter.Release(takeover);
            float wallReleasedAt = t.Now;
            t.StepTo(10.4f);
            MonitorLease reward = Take(RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            float rewardAt = t.Now;
            t.StepTo(20f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-e] no replay in the {rewardAt - wallReleasedAt:0.000} s gap before the reward screen's lease or while it holds, got {t.ReplayTimes.Count}");

            MonitorArbiter.Release(reward);
            float rewardReleasedAt = t.Now;
            t.StepTo(30f);

            ExpectOneReplay(t, rewardReleasedAt + DaysLeftPopupReplayGate.LeaseSettleSeconds, 3, false, "[1955-S6-popup-e]");
            Pass("e", $"wall released at {wallReleasedAt:0.000} s, reward lease at {rewardAt:0.000} s (gap {rewardAt - wallReleasedAt:0.000} s), " +
                $"reward released at {rewardReleasedAt:0.000} s, replay at {t.ReplayTimes[0]:0.000} s, chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count}");
        }

        private static void BoundsABatteryWarningButNeverATakeover()
        {
            FreshMonitors();
            foreach (string surface in MonitorSurfaces.All)
                Take(BatteryOwner, surface, MonitorPriority.Safety);
            var battery = new Timeline();
            Check(battery.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-f] a battery warning queues the popup");

            battery.StepTo(120f);
            float boundReplayAt = DaysLeftPopupReplayGate.LeaseBoundSeconds + DaysLeftPopupReplayGate.ReportBufferSeconds;
            ExpectOneReplay(battery, boundReplayAt, 3, false, "[1955-S6-popup-f] battery warning held 120 s");
            Check(battery.LogLinesWith(BoundLine) == 1, "[1955-S6-popup-f] the bound narrowing the battery warning's hold logs once");

            FreshMonitors();
            MonitorLease takeover = Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline();
            Check(t.Queue(3, out startRun) && startRun, "[1955-S6-popup-f] the takeover queues the popup");

            t.StepTo(120f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-f] a takeover still owning the wall past the bound keeps holding, got {t.ReplayTimes.Count} replays by 120 s");
            Check(t.LogLinesWith(BoundLine) == 1, "[1955-S6-popup-f] the bound narrowing the takeover's hold logs once");

            MonitorArbiter.Release(takeover);
            float releasedAt = t.Now;
            t.StepTo(130f);

            ExpectOneReplay(t, releasedAt + DaysLeftPopupReplayGate.LeaseSettleSeconds, 3, false, "[1955-S6-popup-f] takeover held 120 s");
            Pass("f", $"battery (Safety on all {MonitorSurfaces.All.Length} surfaces) held 120 s: one replay at {battery.ReplayTimes[0]:0.000} s " +
                $"(bound {DaysLeftPopupReplayGate.LeaseBoundSeconds:0} s + buffer {DaysLeftPopupReplayGate.ReportBufferSeconds:0.00} s), chromeHold={battery.ReplayChromeHolds[0]} (the battery held past the report); " +
                $"takeover held 120 s: replays=0 at {releasedAt:0.000} s, one replay at {t.ReplayTimes[0]:0.000} s (release + {t.ReplayTimes[0] - releasedAt:0.000} s), chromeHold={t.ReplayChromeHolds[0]}");
        }

        private static void ReplaysAfterTheReportBufferWithoutALease()
        {
            FreshMonitors();
            var t = new Timeline();
            bool queuedWithNothing = t.Queue(3, out bool startedWithNothing);
            Check(!queuedWithNothing && !startedWithNothing,
                "[1955-S6-popup-g] with no report gate and no lease, DisplayDaysLeft runs at once");

            t.ReportHeld = true;
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-g] the report queues the popup");
            t.StepTo(2f);
            t.ReportHeld = false;
            float clearedAt = t.Now;
            t.StepTo(10f);

            ExpectOneReplay(t, clearedAt + DaysLeftPopupReplayGate.ReportBufferSeconds, 3, true, "[1955-S6-popup-g]");
            Pass("g", $"no lease, report gates cleared at {clearedAt:0.000} s, replay at {t.ReplayTimes[0]:0.000} s " +
                $"(clear + {t.ReplayTimes[0] - clearedAt:0.000} s), chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count}");
        }

        private static void SendsThePopupBackToWaitingForALeaseTakenInsideTheBuffer()
        {
            FreshMonitors();
            var t = new Timeline { ReportHeld = true };
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-g2] the report queues the popup");

            t.StepTo(2f);
            t.ReportHeld = false;
            float clearedAt = t.Now;
            t.StepTo(2.1f);
            MonitorLease reward = Take(RewardOwner, MonitorSurfaces.AnnouncementScreens, MonitorPriority.QuotaAnnouncement);
            float rewardAt = t.Now;
            t.StepTo(6f);
            Check(t.ReplayTimes.Count == 0,
                $"[1955-S6-popup-g2] a reward lease taken {rewardAt - clearedAt:0.000} s into the {DaysLeftPopupReplayGate.ReportBufferSeconds:0.00} s buffer holds the popup, got {t.ReplayTimes.Count}");
            Check(t.LogLinesWith(LeaseWaitLine) == 1, "[1955-S6-popup-g2] the popup starting to wait on a lease logs once");

            MonitorArbiter.Release(reward);
            float releasedAt = t.Now;
            t.StepTo(10f);

            ExpectOneReplay(t, releasedAt + DaysLeftPopupReplayGate.LeaseSettleSeconds, 3, false, "[1955-S6-popup-g2]");
            Pass("g2", $"report cleared at {clearedAt:0.000} s, reward lease at {rewardAt:0.000} s (inside the buffer), released at {releasedAt:0.000} s, " +
                $"replay at {t.ReplayTimes[0]:0.000} s, chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count}");
        }

        private static void DropsACancelledPopupAndStartsTheNextQueueFresh()
        {
            FreshMonitors();
            MonitorLease takeover = Take(TakeoverOwner, MonitorSurfaces.MonitorWall, MonitorPriority.QuotaTakeover);
            var t = new Timeline();
            Check(t.Queue(3, out bool startRun) && startRun, "[1955-S6-popup-h] the takeover queues the popup");

            t.StepTo(2f);
            t.Gate.Reset();
            MonitorArbiter.Release(takeover);
            t.StepTo(10f);
            Check(t.ReplayTimes.Count == 0, $"[1955-S6-popup-h] a cancelled popup never replays, got {t.ReplayTimes.Count}");

            t.ReportHeld = true;
            Check(t.Queue(4, out bool restarted) && restarted,
                "[1955-S6-popup-h] the next DisplayDaysLeft opens a fresh queue and starts a run");
            t.StepTo(11f);
            t.ReportHeld = false;
            float clearedAt = t.Now;
            t.StepTo(15f);

            // The report buffer, not the lease settle: the cancelled queue's lease is forgotten.
            ExpectOneReplay(t, clearedAt + DaysLeftPopupReplayGate.ReportBufferSeconds, 4, true, "[1955-S6-popup-h]");
            Pass("h", $"cancelled at 2.000 s, replays=0 by 10.000 s; fresh queue (daysLeft=4) cleared at {clearedAt:0.000} s, " +
                $"replay at {t.ReplayTimes[0]:0.000} s (clear + {t.ReplayTimes[0] - clearedAt:0.000} s), chromeHold={t.ReplayChromeHolds[0]}, replays={t.ReplayTimes.Count}");
        }

        // The chrome hold is the driver's round-end HUD hold on the replay: set only when no takeover or reward screen
        // was seen and nothing but the report held the popup once the report had cleared. The replay is the first
        // frame the gate's clock allows, so never early; a clear that falls between frames is seen up to a frame late
        // and the buffer's float compare can add one more, hence `frames`.
        private static void ExpectOneReplay(Timeline t, float expectedAt, int expectedDaysLeft, bool expectedChromeHold, string row, int frames = 1)
        {
            Check(t.ReplayTimes.Count == 1, $"{row} replays exactly once, got {t.ReplayTimes.Count}");
            Check(t.ReplayTimes[0] >= expectedAt - 1e-3f && t.ReplayTimes[0] - expectedAt <= frames * Frame + 1e-3f,
                $"{row} replays at {expectedAt:0.000} s within {frames} frame(s), got {t.ReplayTimes[0]:0.000} s");
            Check(t.ReplayValues[0] == expectedDaysLeft,
                $"{row} replays daysLeft={expectedDaysLeft}, got {t.ReplayValues[0]}");
            Check(t.ReplayChromeHolds[0] == expectedChromeHold,
                $"{row} replay reports chromeHold={expectedChromeHold}, got {t.ReplayChromeHolds[0]}");
        }

        private static void Pass(string row, string detail) =>
            Console.WriteLine($"PASS [1955-S6-popup-{row}] {detail}");

        private static void FreshMonitors()
        {
            MonitorArbiter.ResetForTests();
            foreach (string surface in MonitorSurfaces.All)
                MonitorArbiter.RegisterSurface(surface, new FakeScreen(surface));
        }

        private static MonitorLease Take(string owner, string surface, MonitorPriority priority)
        {
            MonitorLease lease = MonitorArbiter.Acquire(new MonitorLeaseRequest(owner, surface, priority, reason: owner));
            Check(lease.IsActive, $"setup: {owner} wins {surface} at {priority}");
            return lease;
        }

        /// <summary>
        /// The gate driven one frame per 1/60 s, recording each replay's time and value. Scheduled events
        /// (a report window, a lease, a patch call) run before the first frame at or after their time.
        /// </summary>
        private sealed class Timeline
        {
            private sealed class ScheduledEvent
            {
                internal float At;
                internal Action Act;
            }

            internal readonly List<string> Log = new List<string>();
            internal readonly List<float> ReplayTimes = new List<float>();
            internal readonly List<int> ReplayValues = new List<int>();
            internal readonly List<bool> ReplayChromeHolds = new List<bool>();
            internal readonly DaysLeftPopupReplayGate Gate;
            private readonly List<ScheduledEvent> _events = new List<ScheduledEvent>();
            private bool _reportHeldByRow;
            private int _reportWindows;
            private int _frame;

            internal Timeline() => Gate = new DaysLeftPopupReplayGate(Log.Add);

            /// <summary>Whether a report gate holds now: the row's own flag or any open <see cref="HoldReport"/> window.</summary>
            internal bool ReportHeld
            {
                get => _reportHeldByRow || _reportWindows > 0;
                set => _reportHeldByRow = value;
            }

            internal int Frames => _frame;

            internal float Now => _frame / (float)Hz;

            internal bool Queue(int daysLeft, out bool startRun) => Gate.TryQueue(daysLeft, ReportHeld, out startRun);

            internal void At(float seconds, Action act) => _events.Add(new ScheduledEvent { At = seconds, Act = act });

            internal void HoldReport(float from, float to)
            {
                At(from, () => _reportWindows++);
                At(to, () => _reportWindows--);
            }

            internal void Lease(float from, float to, string owner, string surface, MonitorPriority priority)
            {
                MonitorLease lease = null;
                At(from, () => lease = Take(owner, surface, priority));
                At(to, () => MonitorArbiter.Release(lease));
            }

            /// <summary>Steps every frame before <paramref name="seconds"/>; the next frame is at that time.</summary>
            internal void StepTo(float seconds)
            {
                int end = (int)Math.Round(seconds * Hz);
                for (; _frame < end; _frame++)
                {
                    RunDueEvents();
                    if (Gate.Step(Now, ReportHeld, out int daysLeft, out bool holdChrome))
                    {
                        ReplayTimes.Add(Now);
                        ReplayValues.Add(daysLeft);
                        ReplayChromeHolds.Add(holdChrome);
                    }
                }
            }

            private void RunDueEvents()
            {
                for (int i = 0; i < _events.Count;)
                {
                    if (_events[i].At > Now + 1e-4f)
                    {
                        i++;
                        continue;
                    }

                    Action act = _events[i].Act;
                    _events.RemoveAt(i);
                    act();
                }
            }

            internal int LogLinesWith(string text)
            {
                int count = 0;
                foreach (string line in Log)
                {
                    if (line.Contains(text))
                        count++;
                }

                return count;
            }
        }

        private sealed class FakeScreen : IMonitorSurfaceBinding
        {
            private readonly string _surfaceId;

            internal FakeScreen(string surfaceId) => _surfaceId = surfaceId;

            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info => new MonitorSurfaceInfo(_surfaceId, MonitorSurfaceBacking.Vanilla, detail: "fake");

            public object CaptureSnapshot() => null;

            public void RestoreSnapshot(object snapshot)
            {
            }

            public void Apply(MonitorLease lease)
            {
            }
        }
    }
}
