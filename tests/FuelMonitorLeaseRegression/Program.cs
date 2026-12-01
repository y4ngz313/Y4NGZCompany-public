// FuelMonitorLeaseRegression — #1433.
//
// Runs the real FuelMonitorLease against the real MonitorArbiter (both linked, not copied).
// The bug this guards: after the first battery warning the fuel readout re-acquired
// monitor.power every frame, each lease joined the surface's holder list for good, and the
// arbiter's per-frame winner scan grew with the length of the session.

using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Layout;
using Y4NGZCore.Modules.Monitor;
using static TestRun;

namespace Y4NGZCompany.Tests.FuelMonitorLeaseRegression
{
    internal static class Program
    {
        private const int FramesPerSecond = 60;
        private const int RoundFrames = 8 * 60 * FramesPerSecond;
        private const int FirstWarningFrame = 20 * FramesPerSecond;
        private const int WarningPeriodFrames = 40 * FramesPerSecond;
        private const int WarningHoldFrames = 90;

        private static int Main()
        {
            HolderCountStaysBoundedAcrossLongRoundWithBatteryWarnings();
            DeferredClaimDuringWarningIsKeptAndResumes();
            ReleaseAllLeavesNoFuelHolder();
            SessionResetReacquires();

            return Exit("FuelMonitorLeaseRegression");
        }

        /// <summary>
        /// Eight minutes at 60 fps with a battery warning every 40 s, driven in the order
        /// ShipSystemsController.Tick runs them: the warning's own Tick (which stops it), the
        /// station (whose sabotage hit pulses it), then the fuel monitor.
        /// </summary>
        private static void HolderCountStaysBoundedAcrossLongRoundWithBatteryWarnings()
        {
            const string Row = "A1 HolderCountStaysBoundedAcrossLongRoundWithBatteryWarnings";
            Fresh();

            int displaced = 0;
            var fuel = new FuelMonitorLease(() => displaced++);
            var warning = new BatteryWarningMirror();

            int maxHolders = 0, firstOverTwo = -1, firstNotOneOutsideWarning = -1;
            int firstOutrankWrong = -1, firstNotActiveAfterWarning = -1, firstReacquired = -1;
            int warningsRun = 0, warningEndsAt = -1, nextWarningAt = FirstWarningFrame;
            MonitorLease leaseBeforeWarning = null;

            for (int frame = 0; frame < RoundFrames; frame++)
            {
                bool warningJustEnded = false;
                if (warning.Showing && frame >= warningEndsAt)
                {
                    warning.Stop();
                    warningJustEnded = true;
                }

                if (frame == nextWarningAt)
                {
                    leaseBeforeWarning = fuel.Lease;
                    warning.Pulse();
                    warningEndsAt = frame + WarningHoldFrames;
                    nextWarningAt += WarningPeriodFrames;
                    warningsRun++;
                }

                fuel.Ensure();

                int holders = MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor);
                if (holders > maxHolders) maxHolders = holders;
                if (holders > 2 && firstOverTwo < 0) firstOverTwo = frame;
                if (!warning.Showing && holders != 1 && firstNotOneOutsideWarning < 0)
                    firstNotOneOutsideWarning = frame;
                if (fuel.OutrankedByStrongerClaimant != warning.Showing && firstOutrankWrong < 0)
                    firstOutrankWrong = frame;

                if (!warningJustEnded) continue;
                if ((fuel.Lease == null || !fuel.Lease.IsActive) && firstNotActiveAfterWarning < 0)
                    firstNotActiveAfterWarning = frame;
                if (!ReferenceEquals(fuel.Lease, leaseBeforeWarning) && firstReacquired < 0)
                    firstReacquired = frame;
            }

            int expectedWarnings = (RoundFrames - FirstWarningFrame + WarningPeriodFrames - 1) / WarningPeriodFrames;
            Check($"{Row}: the simulation ran {expectedWarnings} warnings (ran {warningsRun})",
                warningsRun == expectedWarnings);
            Check($"{Row}: monitor.power never holds more than 2 leases (max {maxHolders}, first frame over 2: {firstOverTwo})",
                firstOverTwo < 0);
            Check($"{Row}: monitor.power holds exactly the fuel lease on every frame without a warning (first bad frame {firstNotOneOutsideWarning})",
                firstNotOneOutsideWarning < 0);
            Check($"{Row}: the fuel lease is active again on the first frame after each warning (first bad frame {firstNotActiveAfterWarning})",
                firstNotActiveAfterWarning < 0);
            Check($"{Row}: OutrankedByStrongerClaimant is true during every warning frame and on no other (first bad frame {firstOutrankWrong})",
                firstOutrankWrong < 0);
            Check($"{Row}: the same fuel lease object survives every warning, no re-acquire (first bad frame {firstReacquired})",
                firstReacquired < 0);
            Check($"{Row}: the readout is told to stand down once per warning ({displaced} for {warningsRun})",
                displaced == warningsRun);
        }

        /// <summary>
        /// A readout that first claims while the warning is up (a late joiner, or the monitor
        /// enabling mid-warning) is Deferred. That lease is the one that must resume.
        /// </summary>
        private static void DeferredClaimDuringWarningIsKeptAndResumes()
        {
            const string Row = "DeferredClaimDuringWarningIsKeptAndResumes";
            Fresh();

            var fuel = new FuelMonitorLease(null);
            var warning = new BatteryWarningMirror();
            warning.Pulse();
            fuel.Ensure();
            MonitorLease first = fuel.Lease;
            Check($"{Row}: a claim made under the warning is held and outranked",
                first != null && first.IsHeld && !first.IsWinner && fuel.OutrankedByStrongerClaimant);

            for (int frame = 0; frame < WarningHoldFrames; frame++)
                fuel.Ensure();
            Check($"{Row}: calling Ensure every frame of the warning adds no holder and keeps the lease",
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 2 && ReferenceEquals(fuel.Lease, first));

            warning.Stop();
            fuel.Ensure();
            Check($"{Row}: the deferred lease itself wins when the warning ends",
                ReferenceEquals(fuel.Lease, first) && first.IsActive &&
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 1);
        }

        private static void ReleaseAllLeavesNoFuelHolder()
        {
            const string Row = "ReleaseAllLeavesNoFuelHolder";
            Fresh();

            var fuel = new FuelMonitorLease(null);
            fuel.Ensure();
            // A second claim under the same owner, the shape every leaked pre-fix lease had.
            MonitorArbiter.Acquire(new MonitorLeaseRequest(
                FuelMonitorLease.OwnerId, MonitorSurfaces.PowerMonitor, MonitorPriority.Ambient, reason: "orphan"));
            Check($"{Row}: precondition, two fuel-monitor holders",
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 2);

            fuel.ReleaseAll();
            Check($"{Row}: no fuel-monitor lease survives ReleaseAll, orphans included",
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 0 &&
                !MonitorArbiter.HoldsAnyLease(FuelMonitorLease.OwnerId));

            fuel.Ensure();
            Check($"{Row}: Ensure after ReleaseAll acquires a fresh active lease",
                fuel.Lease != null && fuel.Lease.IsActive &&
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 1);
        }

        /// <summary>
        /// The disconnect / new-lobby path: Core's Disconnected round event releases every lease
        /// through MonitorArbiter.ReleaseAllLeases.
        /// </summary>
        private static void SessionResetReacquires()
        {
            const string Row = "SessionResetReacquires";
            Fresh();

            var fuel = new FuelMonitorLease(null);
            fuel.Ensure();
            MonitorLease before = fuel.Lease;
            MonitorArbiter.ReleaseAllLeases("session reset");
            Check($"{Row}: precondition, the session reset dropped the lease",
                before != null && !before.IsHeld);

            fuel.Ensure();
            Check($"{Row}: the next Ensure acquires a new active lease and monitor.power holds only it",
                fuel.Lease != null && !ReferenceEquals(fuel.Lease, before) && fuel.Lease.IsActive &&
                MonitorArbiter.HolderCount(MonitorSurfaces.PowerMonitor) == 1);
        }

        // ── Harness ───────────────────────────────────────────────────────────

        /// <summary>
        /// BatteryWarningDisplay.Pulse / Stop as far as the arbiter sees them: one Safety lease
        /// per MonitorSurfaces.All surface, taken once per warning and all released at the end.
        /// </summary>
        private sealed class BatteryWarningMirror
        {
            private const string Owner = "Y4NGZShipSystems:BatteryWarning";
            private readonly List<MonitorLease> _leases = new List<MonitorLease>();

            internal bool Showing => _leases.Count > 0;

            internal void Pulse()
            {
                if (_leases.Count != 0) return;
                foreach (string surface in MonitorSurfaces.All)
                {
                    if (!MonitorArbiter.IsSurfaceRegistered(surface))
                        MonitorArbiter.RegisterSurface(surface, new InertSurface(surface));
                    MonitorLease lease = MonitorArbiter.Acquire(
                        new MonitorLeaseRequest(Owner, surface, MonitorPriority.Safety,
                            reason: "battery attack warning", displaced: ReleaseScreens),
                        out _);
                    if (lease != null) _leases.Add(lease);
                }
            }

            internal void Stop()
            {
                foreach (MonitorLease lease in _leases) MonitorArbiter.Release(lease);
                _leases.Clear();
            }

            private static void ReleaseScreens() { }
        }

        /// <summary>The shape of FuelMonitorDisplay.SurfaceBinding: arbitration only, no hardware.</summary>
        private sealed class InertSurface : IMonitorSurfaceBinding
        {
            private readonly string _surfaceId;

            internal InertSurface(string surfaceId) { _surfaceId = surfaceId; }

            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info => new MonitorSurfaceInfo(_surfaceId, MonitorSurfaceBacking.Vanilla);

            public object CaptureSnapshot() => null;

            public void RestoreSnapshot(object snapshot) { }

            public void Apply(MonitorLease lease) { }
        }

        private static void Fresh()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            foreach (string surface in MonitorSurfaces.All)
                MonitorArbiter.RegisterSurface(surface, new InertSurface(surface));
        }

        private static void Check(string what, bool condition) => Assert(condition, what);
    }
}
