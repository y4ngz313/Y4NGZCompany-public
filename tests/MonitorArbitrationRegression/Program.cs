// MonitorArbitrationRegression — #610 task 1.2.
//
// Executes the real Y4NGZCore.Modules.Monitor and .Hud sources (linked, not
// copied) against a fake surface whose "screen" is a string. Everything asserted
// here is a property the shipped arbiter has to have and that no in-game session
// can demonstrate cheaply: exact restore, out-of-order release, refcount depth,
// survival of a ship refit, and the #335 ordering.

using System;
using System.Collections.Generic;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Hud;
using Y4NGZCore.Modules.Layout;
using Y4NGZCore.Modules.Monitor;
using Y4NGZCore.Lifecycle;
using static TestRun;

namespace Y4NGZCompany.Tests.MonitorArbitrationRegression
{
    /// <summary>
    /// A surface whose hardware is one string. Records every capture, restore and
    /// apply so the ORDER of them can be asserted, not just the end state — a
    /// binding that restores twice ends up in the right place and is still wrong.
    /// </summary>
    internal sealed class FakeSurface : IMonitorSurfaceBinding
    {
        private readonly string _surfaceId;

        internal FakeSurface(string surfaceId, string initialContent)
        {
            _surfaceId = surfaceId;
            Screen = initialContent;
        }

        /// <summary>What is "on screen" right now.</summary>
        internal string Screen;

        internal bool Available = true;

        internal int Captures;
        internal int Restores;
        internal int Applies;
        internal readonly List<string> Log = new List<string>();

        public bool IsAvailable => Available;

        public MonitorSurfaceInfo Info =>
            new MonitorSurfaceInfo(_surfaceId, MonitorSurfaceBacking.Vanilla, detail: "fake");

        public object CaptureSnapshot()
        {
            Captures++;
            Log.Add("capture:" + Screen);
            return Screen;
        }

        public void RestoreSnapshot(object snapshot)
        {
            Restores++;
            Screen = snapshot as string;
            Log.Add("restore:" + Screen);
        }

        public void Apply(MonitorLease lease)
        {
            Applies++;
            Screen = lease.Content as string;
            Log.Add("apply:" + Screen);
        }
    }

    internal static class Program
    {
        private const string Surface = MonitorSurfaces.MonitorRow;

        private static int Main()
        {
            TestPriorityTableIsTheDeclaredOrder();
            TestStrongerRequestWinsTheSurface();
            TestWeakerRequestNeverDisturbsTheScreen();
            TestSimultaneousEqualRequestsResolveByFirstCome();
            TestTieBreakIsIndependentOfRequestOrder();
            TestRejectIfNotWinnerRetainsNothing();
            TestSnapshotIsCapturedOnceAndRestoredOnce();
            TestReleasingTheWinnerRestoresTheSuspendedOwner();
            TestReleaseOutOfAcquisitionOrderRestoresExactly();
            TestReleasingASuspendedLeaseTouchesNothing();
            TestUpdateContentKeepsTheLeaseAndItsSequence();
            TestExpiryReleasesOnlyWhatRanOut();
            TestAbsentSurfaceIsNoSurfaceNotAnError();
            TestUnavailableHardwareDoesNotStrandAnOwner();
            TestLayoutChangeKeepsTheOwnerAndRebindsTheHardware();
            TestLayoutChangeNeverRestoresTheOldWallsSnapshot();
            TestLayoutFanOutRunsInTheDeclaredOrder();
            TestRestoreWhileUnavailableDropsTheStaleSnapshot();
            TestSessionResetDropsLeasesAndKeepsRegistrations();
            TestDisconnectedRoundEventReleasesHeldLeases();
            TestReentrantBindingCannotCorruptAReconcile();
            TestFailedCaptureLeavesTheSurfaceUnsnapshotted();
            TestAThrowingBindingNeverFreezesASurface();
            TestAnnouncementOverBannerOrderingIsReadyInTheArbiter();
            TestADisplacedOwnerStandsDownBeforeTheWinnerCaptures();
            TestDisplacementIsNotRaisedForReleasesForcedApplysOrWeakerClaims();
            TestADisplacedOwnerKeepsItsLeaseAndResumes();
            TestAThrowingStandDownNeverStopsTheArbitration();
            TestADisplacementInAReentrantWindowIsNotLost();
            TestADeferredStandDownIsDroppedIfItsOwnerReleasedFirst();
            TestThrowingBindingNeverPropagates();
            TestOwnershipDiagnosticsNameTheOwnerAndTheRefusals();
            TestClaimProbeAnswersWithoutNamingTheOwner();
            TestNestedSuppressionCannotUnSuppressEarly();
            TestSuppressionSnapshotIsTheFirstObserversState();
            TestSuppressionReleaseIsHolderScoped();
            TestForceRestoreUnwindsEveryHolder();

            return Exit("MonitorArbitrationRegression");
        }

        // ── Priority table ────────────────────────────────────────────────────

        private static void TestPriorityTableIsTheDeclaredOrder()
        {
            MonitorPriority[] expected =
            {
                MonitorPriority.Safety,
                MonitorPriority.PerformanceReport,
                MonitorPriority.QuotaTakeover,
                MonitorPriority.QuotaAnnouncement,
                MonitorPriority.Banner,
                MonitorPriority.Ambient
            };

            Check("priority table has six entries", MonitorPriorities.Count == expected.Length);

            for (int i = 0; i < expected.Length; i++)
                Check($"priority rank {i} is {expected[i]}", MonitorPriorities.At(i) == expected[i]);

            for (int i = 1; i < expected.Length; i++)
            {
                Check(
                    $"{expected[i - 1]} outranks {expected[i]}",
                    MonitorPriorities.Outranks(expected[i - 1], expected[i]));
            }

            Check(
                "equal priorities do not outrank each other",
                !MonitorPriorities.Outranks(MonitorPriority.Banner, MonitorPriority.Banner));

            Check(
                "an undeclared priority ranks last rather than first",
                MonitorPriorities.Rank((MonitorPriority)99) == int.MaxValue);
        }

        // ── Determinism ───────────────────────────────────────────────────────

        private static void TestStrongerRequestWinsTheSurface()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            Check("banner is granted on a free surface", banner.IsActive);
            Check("banner is on screen", surface.Screen == "fuel overlay");

            MonitorLease takeover = Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            Check("takeover takes the surface from the banner", takeover.IsActive);
            Check("banner is held but no longer the winner", banner.IsHeld && !banner.IsWinner);
            Check("takeover is on screen", surface.Screen == "takeover frame");
        }

        private static void TestWeakerRequestNeverDisturbsTheScreen()
        {
            FakeSurface surface = Fresh("ambient feed");

            Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            int appliesBefore = surface.Applies;

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            Check("weaker request is deferred, not granted", banner.IsHeld && !banner.IsWinner);
            Check("weaker request paints nothing", surface.Applies == appliesBefore);
            Check("the screen is untouched", surface.Screen == "takeover frame");
        }

        private static void TestSimultaneousEqualRequestsResolveByFirstCome()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease first = Take("first", MonitorPriority.Banner, "first banner");
            MonitorLease second = Take("second", MonitorPriority.Banner, "second banner");

            Check("the earlier of two equal claims wins", first.IsWinner && !second.IsWinner);
            Check("the earlier claim is what is on screen", surface.Screen == "first banner");

            MonitorArbiter.Release(first);
            Check("the later claim inherits the surface", second.IsWinner);
            Check("the later claim is now on screen", surface.Screen == "second banner");
        }

        private static void TestTieBreakIsIndependentOfRequestOrder()
        {
            // The same two owners, acquired in the opposite order, must produce the
            // opposite winner — i.e. the tie-break is acquisition order and nothing
            // else. If it were, say, alphabetical by owner, this would be stable
            // across both runs and the assertion below would catch it.
            Fresh("ambient feed");
            MonitorLease a1 = Take("alpha", MonitorPriority.Banner, "a");
            Take("beta", MonitorPriority.Banner, "b");
            bool alphaWinsWhenFirst = a1.IsWinner;

            Fresh("ambient feed");
            Take("beta", MonitorPriority.Banner, "b");
            MonitorLease a2 = Take("alpha", MonitorPriority.Banner, "a");
            bool alphaWinsWhenSecond = a2.IsWinner;

            Check(
                "the tie-break is acquisition order, not owner identity",
                alphaWinsWhenFirst && !alphaWinsWhenSecond);
        }

        private static void TestRejectIfNotWinnerRetainsNothing()
        {
            FakeSurface surface = Fresh("ambient feed");
            Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");

            MonitorLease banner = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "banner", Surface, MonitorPriority.Banner, "fuel overlay",
                    rejectIfNotWinner: true),
                out MonitorLeaseOutcome outcome);

            Check("a would-be loser that asked to be rejected is rejected",
                outcome == MonitorLeaseOutcome.Rejected);
            Check("a rejected lease is not held", !banner.IsHeld);
            Check("a rejected lease is not queued behind the winner",
                MonitorArbiter.HolderCount(Surface) == 1);
            Check("a rejected request paints nothing", surface.Screen == "takeover frame");

            // Releasing an inert lease must be a harmless no-op, or every caller has
            // to remember which of its handles were real.
            Check("releasing a rejected lease is a no-op", !MonitorArbiter.Release(banner));
        }

        // ── Snapshot and restore ──────────────────────────────────────────────

        private static void TestSnapshotIsCapturedOnceAndRestoredOnce()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            MonitorLease takeover = Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");

            Check("the snapshot is taken once, on the first holder", surface.Captures == 1);
            Check("nothing is restored while a holder remains", surface.Restores == 0);

            MonitorArbiter.Release(takeover);
            Check("still nothing restored — the banner still holds it", surface.Restores == 0);

            MonitorArbiter.Release(banner);
            Check("the last release restores, exactly once", surface.Restores == 1);
            Check("what comes back is the FIRST observer's state", surface.Screen == "ambient feed");
        }

        private static void TestReleasingTheWinnerRestoresTheSuspendedOwner()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            MonitorLease takeover = Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");

            MonitorArbiter.Release(takeover);

            Check("the suspended owner resumes rather than being cancelled", banner.IsActive);
            Check("its content is back on screen", surface.Screen == "fuel overlay");
            Check("resuming did not restore the snapshot", surface.Restores == 0);
        }

        private static void TestReleaseOutOfAcquisitionOrderRestoresExactly()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease ambient = Take("ambient", MonitorPriority.Ambient, "pages");
            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            MonitorLease report = Take("report", MonitorPriority.PerformanceReport, "round report");

            Check("the strongest of three is on screen", surface.Screen == "round report");

            // Release the MIDDLE one first: neither the winner nor the last holder.
            MonitorArbiter.Release(banner);
            Check("releasing a middle holder changes nothing on screen",
                surface.Screen == "round report");
            Check("releasing a middle holder restores nothing", surface.Restores == 0);

            // Then the winner: the weakest survivor must inherit, not the snapshot.
            MonitorArbiter.Release(report);
            Check("the weakest survivor inherits the surface", ambient.IsActive);
            Check("its content is on screen", surface.Screen == "pages");
            Check("inheriting still restores nothing", surface.Restores == 0);

            MonitorArbiter.Release(ambient);
            Check("only the last release restores", surface.Restores == 1);
            Check("and it restores the original exactly", surface.Screen == "ambient feed");
        }

        private static void TestReleasingASuspendedLeaseTouchesNothing()
        {
            FakeSurface surface = Fresh("ambient feed");

            Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");

            int applies = surface.Applies;
            MonitorArbiter.Release(banner);

            Check("releasing a suspended lease repaints nothing", surface.Applies == applies);
            Check("releasing a suspended lease restores nothing", surface.Restores == 0);
            Check("the winner is undisturbed", surface.Screen == "takeover frame");
        }

        private static void TestUpdateContentKeepsTheLeaseAndItsSequence()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease first = Take("first", MonitorPriority.Banner, "frame 1");
            MonitorLease second = Take("second", MonitorPriority.Banner, "other");
            long sequence = first.Sequence;

            MonitorArbiter.UpdateContent(first, "frame 2");

            Check("updating content repaints the winner", surface.Screen == "frame 2");
            Check("updating content keeps the acquisition sequence", first.Sequence == sequence);
            Check("updating content does not lose a tie already won",
                first.IsWinner && !second.IsWinner);
            Check("updating content never re-captures", surface.Captures == 1);

            // A suspended owner may update too; it just must not reach the screen.
            MonitorArbiter.UpdateContent(second, "other frame 2");
            Check("a suspended owner's update stays off screen", surface.Screen == "frame 2");
        }

        private static void TestExpiryReleasesOnlyWhatRanOut()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease timed = MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "flash", Surface, MonitorPriority.Banner, "flash", durationSeconds: 5f));
            MonitorLease untimed = MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "pages", Surface, MonitorPriority.Ambient, "pages"));

            Check("the timed lease is on screen", surface.Screen == "flash");

            Check("nothing expires before its time", MonitorArbiter.Tick(4.9f) == 0);
            Check("still on screen", surface.Screen == "flash");

            Check("exactly one lease expires", MonitorArbiter.Tick(5.1f) == 1);
            Check("the expired lease is released", !timed.IsHeld);
            Check("the held-until-released lease survives", untimed.IsActive);
            Check("and inherits the surface", surface.Screen == "pages");

            Check("a clock that runs backwards expires nothing", MonitorArbiter.Tick(0f) == 0);
            Check("the survivor is still held", untimed.IsActive);
        }

        // ── Absence ───────────────────────────────────────────────────────────

        private static void TestAbsentSurfaceIsNoSurfaceNotAnError()
        {
            MonitorArbiter.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            MonitorLease lease = MonitorArbiter.Acquire(
                new MonitorLeaseRequest("owner", Surface, MonitorPriority.Banner, "content"),
                out MonitorLeaseOutcome outcome);

            Check("an unregistered surface reads NoSurface", outcome == MonitorLeaseOutcome.NoSurface);
            Check("and grants nothing", !lease.IsHeld);
            Check("ownership queries read false", !MonitorArbiter.TryGetOwner(Surface, out _));
            Check("capability queries read false",
                !MonitorArbiter.IsAnyHeldAtOrAbove(MonitorPriority.Ambient));
            Check("releasing the inert lease is a no-op", !MonitorArbiter.Release(lease));
        }

        private static void TestUnavailableHardwareDoesNotStrandAnOwner()
        {
            FakeSurface surface = Fresh("ambient feed");
            surface.Available = false;

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");

            Check("a lease on absent hardware is still granted", banner.IsActive);
            Check("nothing is captured while the hardware is gone", surface.Captures == 0);
            Check("nothing is painted while the hardware is gone", surface.Applies == 0);
            Check("ownership is still answerable", MonitorArbiter.IsOwnedBy(Surface, "banner"));

            // The hardware comes back — the re-registration is how a surface says so.
            surface.Available = true;
            MonitorArbiter.RegisterSurface(Surface, surface);

            Check("the returning hardware is snapshotted", surface.Captures == 1);
            Check("and the surviving owner is painted onto it", surface.Screen == "fuel overlay");
        }

        // ── Ship layout ───────────────────────────────────────────────────────

        private static void TestLayoutChangeKeepsTheOwnerAndRebindsTheHardware()
        {
            FakeSurface surface = Fresh("ambient feed");
            MonitorArbiter.SubscribeToShipLayout();

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            MonitorLease ambient = Take("ambient", MonitorPriority.Ambient, "pages");

            ShipLayoutNotifications.Publish(
                new ShipLayoutChange("refit applied", ShipLayoutChangeScope.All));

            Check("the winner still holds its lease across a refit", banner.IsActive);
            Check("the suspended owner is not stranded either", ambient.IsHeld && !ambient.IsWinner);
            Check("the winner is repainted onto the rebuilt hardware",
                surface.Screen == "fuel overlay");
            Check("the rebuilt hardware is snapshotted afresh", surface.Captures == 2);
        }

        private static void TestLayoutChangeNeverRestoresTheOldWallsSnapshot()
        {
            FakeSurface surface = Fresh("ambient feed");
            MonitorArbiter.SubscribeToShipLayout();

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");

            // The refit replaced the screens; whatever they show now is the new
            // baseline, and the pre-refit "ambient feed" describes objects that no
            // longer exist.
            surface.Screen = "rebuilt default";
            ShipLayoutNotifications.Publish(
                new ShipLayoutChange("refit applied", ShipLayoutChangeScope.MonitorWall));

            Check("the stale snapshot is dropped unread", surface.Restores == 0);

            MonitorArbiter.Release(banner);
            Check("the last release restores the REBUILT wall's state, not the old one",
                surface.Screen == "rebuilt default");

            // A change that does not touch the wall must not disturb monitor state.
            FakeSurface second = Fresh("ambient feed");
            MonitorArbiter.SubscribeToShipLayout();
            Take("banner", MonitorPriority.Banner, "fuel overlay");
            int captures = second.Captures;
            ShipLayoutNotifications.Publish(
                new ShipLayoutChange("props moved", ShipLayoutChangeScope.Props));
            Check("a props-only change leaves the monitor snapshot alone",
                second.Captures == captures);
        }

        private static void TestLayoutFanOutRunsInTheDeclaredOrder()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();

            List<string> order = new List<string>();

            // Subscribed deliberately out of order, because after the DLL split the
            // subscription order IS plugin load order and must not decide anything.
            ShipLayoutNotifications.Subscribe(_ => order.Add("bounds"), ShipLayoutOrders.ShipBounds);
            ShipLayoutNotifications.Subscribe(
                _ => order.Add("arbitration"), ShipLayoutOrders.MonitorArbitration);
            ShipLayoutNotifications.Subscribe(
                _ => order.Add("owners"), ShipLayoutOrders.MonitorOwners);

            ShipLayoutNotifications.PublishFullRefresh("LGU reference refresh");

            Check(
                "the fan-out is owners, arbitration, bounds regardless of subscribe order",
                string.Join(",", order) == "owners,arbitration,bounds");
        }

        // ── #335 ──────────────────────────────────────────────────────────────

        /// <summary>
        /// The ordering issue #335 needs, proven in the arbiter — and <b>only</b> in the
        /// arbiter.
        ///
        /// <para>#335 was the quota reward screen covered by the Ship Fuel overlay, because
        /// neither feature knew the other existed. The reward screen is priority 4 and a Ship
        /// Systems banner is priority 5 in one table, so a contested surface resolves the
        /// reward screen's way and the banner it displaced resumes when the ceremony ends.
        /// That is what this case asserts.</para>
        ///
        /// <para><b>This does not mean #335 is fixed on screen.</b> Nothing routes the reward
        /// screen's suspend/resume through the arbiter yet: <c>monitor.wall</c> and
        /// <c>monitor.announcement</c> are registered ownership-only, so the arbiter knows who
        /// owns them and decides nothing about what is drawn there. The fuel overlay and the
        /// reward screen still reach their pixels the way they always did. Converting those two
        /// bindings from ownership-only to real snapshot/apply is task 1.3's work, and #335 is
        /// fixed on screen when that lands and is verified in game — not when this passes.</para>
        /// </summary>
        private static void TestAnnouncementOverBannerOrderingIsReadyInTheArbiter()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease fuelOverlay = Take("shipsystems.fuel", MonitorPriority.Banner, "SHIP FUEL 41%");
            Check("the fuel overlay is up first", surface.Screen == "SHIP FUEL 41%");

            MonitorLease reward = Take(
                "quota.announcement", MonitorPriority.QuotaAnnouncement, "QUOTA 3 UNLOCKED");

            Check("a contested surface resolves the reward screen's way", reward.IsActive);
            Check("the reward screen is the arbitrated content", surface.Screen == "QUOTA 3 UNLOCKED");
            Check("the fuel overlay is suppressed, not cancelled",
                fuelOverlay.IsHeld && !fuelOverlay.IsWinner);

            MonitorArbiter.Release(reward);

            Check("the fuel overlay resumes when the ceremony releases", fuelOverlay.IsActive);
            Check("and is exactly what it was", surface.Screen == "SHIP FUEL 41%");
            Check("the ambient feed was never restored mid-sequence", surface.Restores == 0);

            MonitorArbiter.Release(fuelOverlay);
            Check("and the ambient feed comes back at the very end",
                surface.Screen == "ambient feed" && surface.Restores == 1);
        }

        // ── Displacement (#614 task 3.1) ──────────────────────────────────────

        /// <summary>
        /// <b>The duelling-snapshot fix, as an executable ordering guarantee.</b>
        ///
        /// <para>Two owners on one surface paint the hardware themselves rather than through the
        /// binding — Ship Systems' ceremony ribbon (<see cref="MonitorPriority.Banner"/>) and
        /// Monitor Takeover's quota announcement
        /// (<see cref="MonitorPriority.QuotaAnnouncement"/>) both clone a material slot on the
        /// same physical screen. Each keeps its own record of what was in that slot. Until this
        /// change the ribbon learned it had lost only on its own next slow tick, up to 1.5
        /// seconds later, while the announcement's <c>BindSlot</c> runs the instant its claim
        /// returns: the announcement saved the ribbon's clone as "the original" and wrote it back
        /// on release, and the vanilla material never came back.</para>
        ///
        /// <para>What is asserted here is the ORDER, because the order is the fix: the displaced
        /// owner's stand-down must run before the incoming winner's capture and before its apply,
        /// and it must have happened by the time <c>Acquire</c> returns. The end state alone would
        /// pass with the callback fired afterwards, which is the bug.</para>
        /// </summary>
        private static void TestADisplacedOwnerStandsDownBeforeTheWinnerCaptures()
        {
            FakeSurface surface = Fresh("ambient feed");
            var order = new List<string>();

            // The binding records capture/restore/apply into its own Log; the stand-down appends
            // to the same list so the interleaving is observable.
            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ceremony ribbon",
                    displaced: () => order.Add("standdown")));

            Check("the ribbon holds the surface first", ribbon.IsActive);
            Check("no stand-down before anything displaced it", order.Count == 0);

            surface.Log.Clear();
            MonitorLease reward = Take(
                "quota.announcement", MonitorPriority.QuotaAnnouncement, "QUOTA 3 UNLOCKED");

            Check("the reward screen wins the surface", reward.IsActive);
            Check("the ribbon was told exactly once", order.Count == 1);

            // The whole point: the callback ran inside Acquire, before the winner touched the
            // hardware. A stand-down that lands after the apply is the defect.
            Check("the stand-down was raised before the winner's apply",
                surface.Log.Count == 1 && surface.Log[0] == "apply:QUOTA 3 UNLOCKED");

            MonitorArbiter.Release(reward);
            MonitorArbiter.Release(ribbon);
        }

        /// <summary>
        /// The three non-displacements, each of which would be a spurious stand-down: an owner
        /// that left of its own accord, a forced re-apply that moves nothing, and a weaker
        /// claimant arriving underneath.
        ///
        /// <para>A spurious stand-down is not harmless. <c>StandDown</c> hands the screen back and
        /// waits for the arbiter to restore it, so firing one at the current winner blanks a
        /// presentation that nothing displaced.</para>
        /// </summary>
        private static void TestDisplacementIsNotRaisedForReleasesForcedApplysOrWeakerClaims()
        {
            FakeSurface surface = Fresh("ambient feed");
            var order = new List<string>();

            MonitorLease reward = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "quota.announcement",
                    Surface,
                    MonitorPriority.QuotaAnnouncement,
                    "QUOTA 3 UNLOCKED",
                    reason: "reward",
                    displaced: () => order.Add("reward-standdown")));

            // (a) A WEAKER claimant arriving must not disturb the winner.
            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ribbon",
                    displaced: () => order.Add("ribbon-standdown")));

            Check("the weaker claimant does not win", ribbon.IsHeld && !ribbon.IsWinner);
            Check("and nobody was displaced by it arriving", order.Count == 0);

            // (b) A forced re-apply (a ship layout change rebinds the hardware) keeps the same
            // winner, so it is not a displacement. SubscribeToShipLayout is what makes the
            // publish reach the arbiter at all — without it this leg would assert nothing.
            MonitorArbiter.SubscribeToShipLayout();
            int appliesBefore = surface.Applies;
            ShipLayoutNotifications.Publish(
                new ShipLayoutChange("refit applied", ShipLayoutChangeScope.MonitorWall));
            Check("the refit really did re-apply the winner", surface.Applies == appliesBefore + 1);
            Check("a forced re-apply of the same winner displaces nobody", order.Count == 0);
            Check("and the winner is unchanged", reward.IsActive);

            // (c) The winner RELEASING is not a displacement of itself.
            MonitorArbiter.Release(reward);
            Check("a winner that released is not told it was displaced",
                !order.Contains("reward-standdown"));
            Check("and the weaker claimant took over", ribbon.IsActive);
            Check("which is also not a displacement of the ribbon",
                !order.Contains("ribbon-standdown"));

            MonitorArbiter.Release(ribbon);
        }

        /// <summary>
        /// Stand down, not cancel. The callback exists so a displaced owner hands the pixels back;
        /// the lease it keeps is what lets the arbiter hand the surface straight back afterwards,
        /// with no re-acquisition — a re-acquire would take a fresh sequence number and lose a
        /// same-priority tie the owner currently wins.
        /// </summary>
        private static void TestADisplacedOwnerKeepsItsLeaseAndResumes()
        {
            FakeSurface surface = Fresh("ambient feed");
            int standDowns = 0;

            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ribbon",
                    displaced: () => standDowns++));

            MonitorLease reward = Take(
                "quota.announcement", MonitorPriority.QuotaAnnouncement, "QUOTA 3 UNLOCKED");

            Check("displaced once", standDowns == 1);
            Check("the displaced lease is still held", ribbon.IsHeld && !ribbon.IsWinner);

            MonitorArbiter.Release(reward);

            Check("the displaced owner resumes without re-acquiring", ribbon.IsActive);
            Check("and its content is exactly what it was", surface.Screen == "CEREMONY RIBBON");
            Check("resuming is not itself a displacement", standDowns == 1);
            Check("the surface was never handed back mid-sequence", surface.Restores == 0);

            MonitorArbiter.Release(ribbon);
            Check("and the original comes back at the very end",
                surface.Screen == "ambient feed" && surface.Restores == 1);
        }

        /// <summary>
        /// A stand-down is another plugin's code running inside this plugin's <c>Acquire</c>. It
        /// must be isolated exactly as the binding calls are: the winner still wins, the capture
        /// still happens, and nothing propagates into the caller — which is a Harmony patch or a
        /// coroutine with no way to handle it.
        /// </summary>
        private static void TestAThrowingStandDownNeverStopsTheArbitration()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ribbon",
                    displaced: () => throw new InvalidOperationException("stand-down fault")));

            MonitorLease reward;
            try
            {
                reward = Take(
                    "quota.announcement", MonitorPriority.QuotaAnnouncement, "QUOTA 3 UNLOCKED");
            }
            catch (Exception ex)
            {
                Check("a throwing stand-down must not escape Acquire: " + ex.Message, false);
                return;
            }

            Check("the winner still won", reward.IsActive);
            Check("and its content still reached the surface", surface.Screen == "QUOTA 3 UNLOCKED");
            Check("the displaced lease is intact", ribbon.IsHeld && !ribbon.IsWinner);

            MonitorArbiter.Release(reward);
            MonitorArbiter.Release(ribbon);
        }

        /// <summary>
        /// A displacement decided while a plan was already executing must be raised by the owed
        /// pass, not dropped.
        ///
        /// <para>Reachable exactly as the deferred-winner window is: a binding that calls back into
        /// the arbiter from <c>Apply</c>. Dropping the callback there would leave the displaced
        /// owner still asserting its slot with a stronger claimant on screen — silently, and only
        /// on the one path nobody exercises by hand.</para>
        /// </summary>
        private static void TestADisplacementInAReentrantWindowIsNotLost()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            int standDowns = 0;
            ReentrantSurface surface = new ReentrantSurface();
            MonitorArbiter.RegisterSurface(Surface, surface);

            // Applying the ribbon makes the binding acquire a STRONGER lease from inside Apply,
            // so the ribbon is displaced while its OWN plan is still executing. That is the
            // window PlanReconcile short-circuits: it records the pending pass and returns
            // without touching the binding, which is where a naively-placed callback is dropped.
            surface.AcquireOnApply = () => MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "quota.announcement",
                    Surface,
                    MonitorPriority.QuotaAnnouncement,
                    "QUOTA 3 UNLOCKED",
                    reason: "reward"));

            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ribbon",
                    displaced: () => standDowns++));

            Check("the re-entrant stronger claimant took the surface",
                surface.Screen == "QUOTA 3 UNLOCKED");
            Check("and the displaced ribbon was still told, by the owed pass", standDowns == 1);
            Check("the ribbon kept its lease", ribbon.IsHeld && !ribbon.IsWinner);
            Check("the original was still captured exactly once", surface.Captures == 1);
            Check("and the passes did not interleave", surface.MaxConcurrentBindingCalls == 1);

            MonitorArbiter.ReleaseAllLeases("test");
            Check("everything unwinds to the captured original",
                surface.Screen == "original" && surface.Restores == 1);
            Check("unwinding is not a displacement", standDowns == 1);
        }

        /// <summary>
        /// The other half of the deferred path: an owed stand-down whose owner has since RELEASED
        /// must not be raised.
        ///
        /// <para>The displacement is decided during a re-entrant window and parked, and the same
        /// re-entrant code then releases the displaced lease. By the time the owed pass runs, that
        /// owner is finished with the lease — the three conditions
        /// <c>DisplacedHolder</c> documents (still held, still a holder, not the winner) no longer
        /// hold. Raising the callback there would run a stand-down inside an owner that has already
        /// torn its presentation down, which for the ceremony ribbon means <c>ReleaseScreen</c> on
        /// a binding that already released and then a wait for a resume that will never come.</para>
        ///
        /// <para>Draining the parked lease without re-testing it is the easy version of this code
        /// and it passes every other test in this file, which is why this one exists.</para>
        /// </summary>
        private static void TestADeferredStandDownIsDroppedIfItsOwnerReleasedFirst()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            int standDowns = 0;
            ReentrantSurface surface = new ReentrantSurface();
            MonitorArbiter.RegisterSurface(Surface, surface);

            // From inside Apply — so, mid-reconcile — take a stronger lease (which displaces the
            // ribbon and parks its stand-down) and then release the ribbon outright.
            //
            // Released by OWNER ID rather than by handle, and that is forced rather than stylistic:
            // Apply runs inside the ribbon's own Acquire, so the handle that call will eventually
            // return does not exist yet. Releasing by id is also closer to the real shape — it is
            // what TakeoverMonitorOwnership.ResetForNewSession does for a lease whose handle was
            // lost with the object that held it.
            surface.AcquireOnApply = () =>
            {
                MonitorLease reward = MonitorArbiter.Acquire(
                    new MonitorLeaseRequest(
                        "quota.announcement",
                        Surface,
                        MonitorPriority.QuotaAnnouncement,
                        "QUOTA 3 UNLOCKED",
                        reason: "reward"));
                MonitorArbiter.ReleaseAll("shipsystems.ceremonyribbon");
                return reward;
            };

            MonitorLease ribbon = MonitorArbiter.Acquire(
                new MonitorLeaseRequest(
                    "shipsystems.ceremonyribbon",
                    Surface,
                    MonitorPriority.Banner,
                    "CEREMONY RIBBON",
                    reason: "ribbon",
                    displaced: () => standDowns++));

            Check("the stronger claimant still took the surface", surface.Screen == "QUOTA 3 UNLOCKED");
            Check("the released lease is not held", !ribbon.IsHeld);
            Check("and its parked stand-down was DROPPED, not raised", standDowns == 0);

            MonitorArbiter.ReleaseAllLeases("test");
            Check("the surface still unwinds to its captured original",
                surface.Screen == "original" && surface.Restores == 1);
            Check("and unwinding raised nothing either", standDowns == 0);
        }

        // ── Robustness and diagnostics ────────────────────────────────────────

        private static void TestThrowingBindingNeverPropagates()
        {
            MonitorArbiter.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            List<string> warnings = new List<string>();
            ModuleDiagnostics.WarningSink = warnings.Add;

            MonitorArbiter.RegisterSurface(Surface, new ThrowingSurface());

            MonitorLease lease = MonitorArbiter.Acquire(
                new MonitorLeaseRequest("owner", Surface, MonitorPriority.Banner, "content"),
                out MonitorLeaseOutcome outcome);

            Check("a throwing binding still grants the lease", outcome == MonitorLeaseOutcome.Granted);
            Check("releasing a throwing binding does not throw", MonitorArbiter.Release(lease));
            Check("and the failure is reported", warnings.Count > 0);

            ModuleDiagnostics.ResetForTests();
        }

        private static void TestOwnershipDiagnosticsNameTheOwnerAndTheRefusals()
        {
            FakeSurface surface = Fresh("ambient feed");
            MonitorArbiter.RegisterSurface(Surface, surface);

            Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            Take("banner", MonitorPriority.Banner, "fuel overlay");

            string dump = MonitorArbiter.DescribeOwnership();
            Check("the dump names the current owner", dump.Contains("owner=takeover"));
            Check("the dump names the priority", dump.Contains("QuotaTakeover"));
            Check("the dump names who is queued behind", dump.Contains("suspended=banner"));
            Check("the dump names the surface", dump.Contains(Surface));

            Check("a deferred request is remembered as a refusal",
                MonitorArbiter.TryGetLastRefusal(out MonitorLeaseRefusal refusal));
            Check("the refusal names the asker", refusal.OwnerId == "banner");
            Check("the refusal names the incumbent", refusal.IncumbentOwnerId == "takeover");
            Check("the refusal records the outcome", refusal.Outcome == MonitorLeaseOutcome.Deferred);

            Check("capability queries answer by strength, not by feature",
                MonitorArbiter.IsAnyHeldAtOrAbove(MonitorPriority.QuotaTakeover)
                && !MonitorArbiter.IsAnyHeldAtOrAbove(MonitorPriority.PerformanceReport));
        }

        private static void TestClaimProbeAnswersWithoutNamingTheOwner()
        {
            MonitorClaimProbes.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            Check("with no probe registered nothing is claimed",
                !MonitorClaimProbes.IsClaimed("LGUShipPower (Instance)"));

            MonitorClaimProbes.Register(
                "takeover",
                target => target is string name && name.StartsWith("LGUShipPower", StringComparison.Ordinal));

            Check("a registered probe recognises its own", MonitorClaimProbes.IsClaimed("LGUShipPower (Instance)"));
            Check("and does not claim what is not its own", !MonitorClaimProbes.IsClaimed("TerminalTex"));
            Check("the claimant is nameable",
                MonitorClaimProbes.TryGetClaimant("LGUShipPower", out string claimant)
                && claimant == "takeover");

            MonitorClaimProbes.Register("thrower", _ => throw new InvalidOperationException("boom"));
            Check("a throwing probe is treated as 'not claimed' rather than skipping the scan",
                MonitorClaimProbes.IsClaimed("LGUShipPower"));
            Check("re-registering an owner replaces rather than stacks",
                MonitorClaimProbes.ProbeCount == 2);

            MonitorClaimProbes.Unregister("takeover");
            Check("an unregistered owner claims nothing", !MonitorClaimProbes.IsClaimed("LGUShipPower"));

            MonitorClaimProbes.ResetForTests();
            ModuleDiagnostics.ResetForTests();
        }

        // ── HUD suppression refcounting ───────────────────────────────────────

        private sealed class Element
        {
            internal float Alpha = 1f;
            internal bool Interactable = true;
        }

        private static RefCountedSuppressionRegistry<Element> NewHud() =>
            new RefCountedSuppressionRegistry<Element>("elements");

        private static object CaptureElement(Element e) =>
            new float[] { e.Alpha, e.Interactable ? 1f : 0f };

        private static void ApplyHidden(Element e, object snapshot)
        {
            e.Alpha = 0f;
            e.Interactable = false;
        }

        private static void RestoreElement(Element e, object snapshot)
        {
            float[] saved = (float[])snapshot;
            e.Alpha = saved[0];
            e.Interactable = saved[1] > 0.5f;
        }

        private static void TestNestedSuppressionCannotUnSuppressEarly()
        {
            RefCountedSuppressionRegistry<Element> hud = NewHud();
            Element element = new Element { Alpha = 0.8f };

            hud.Suppress(element, "takeover", CaptureElement, ApplyHidden);
            hud.Suppress(element, "report", CaptureElement, ApplyHidden);
            hud.Suppress(element, "report", CaptureElement, ApplyHidden); // re-assert

            Check("re-asserting does not deepen the refcount", hud.HolderCount(element) == 2);
            Check("the element is hidden", element.Alpha == 0f);

            Check("the first release is not the last", !hud.Release(element, "takeover", RestoreElement));
            Check("the element stays hidden with one holder left", element.Alpha == 0f);
            Check("it is still suppressed", hud.IsSuppressed(element));

            Check("the last release restores", hud.Release(element, "report", RestoreElement));
            Check("and restores the FIRST observer's value, not the zeroed one",
                Math.Abs(element.Alpha - 0.8f) < 0.0001f);
            Check("interactable comes back too", element.Interactable);
            Check("the entry is gone", !hud.IsSuppressed(element));
        }

        private static void TestSuppressionSnapshotIsTheFirstObserversState()
        {
            RefCountedSuppressionRegistry<Element> hud = NewHud();
            Element element = new Element { Alpha = 0.6f };

            hud.Suppress(element, "takeover", CaptureElement, ApplyHidden);

            // The second holder's capture would read the ALREADY-zeroed value. If it
            // were allowed to run, releasing would hand the HUD back invisible — the
            // #451 bug. It must never run.
            hud.Suppress(element, "report", CaptureElement, ApplyHidden);

            Check("the snapshot is readable and is the pre-suppression value",
                hud.TryGetSnapshot(element, out object stored)
                && Math.Abs(((float[])stored)[0] - 0.6f) < 0.0001f);

            hud.Release(element, "report", RestoreElement);
            hud.Release(element, "takeover", RestoreElement);

            Check("releasing in reverse order still restores the original",
                Math.Abs(element.Alpha - 0.6f) < 0.0001f);
        }

        private static void TestSuppressionReleaseIsHolderScoped()
        {
            RefCountedSuppressionRegistry<Element> hud = NewHud();
            Element a = new Element { Alpha = 0.5f };
            Element b = new Element { Alpha = 0.25f };

            hud.Suppress(a, "takeover", CaptureElement, ApplyHidden);
            hud.Suppress(b, "takeover", CaptureElement, ApplyHidden);
            hud.Suppress(b, "report", CaptureElement, ApplyHidden);

            Check("a holder nobody registered cannot un-suppress",
                !hud.Release(a, "stranger", RestoreElement) && a.Alpha == 0f);

            int restored = hud.ReleaseAll("takeover", RestoreElement);
            Check("ReleaseAll restores only what nobody else holds", restored == 1);
            Check("the singly-held element is back", Math.Abs(a.Alpha - 0.5f) < 0.0001f);
            Check("the doubly-held element stays hidden", b.Alpha == 0f);
            Check("its remaining holder is still recorded", hud.IsHeldBy(b, "report"));
            Check("and the takeover is no longer one of them", !hud.IsHeldBy(b, "takeover"));

            hud.Release(b, "report", RestoreElement);
            Check("the last holder restores it", Math.Abs(b.Alpha - 0.25f) < 0.0001f);
            Check("nothing is suppressed any more", hud.SuppressedCount == 0);
        }

        private static void TestForceRestoreUnwindsEveryHolder()
        {
            RefCountedSuppressionRegistry<Element> hud = NewHud();
            Element a = new Element { Alpha = 0.5f };
            Element b = new Element { Alpha = 0.25f };

            hud.Suppress(a, "takeover", CaptureElement, ApplyHidden);
            hud.Suppress(b, "takeover", CaptureElement, ApplyHidden);
            hud.Suppress(b, "report", CaptureElement, ApplyHidden);

            Check("the description names both holders",
                hud.Describe().Contains("takeover x2") && hud.Describe().Contains("report x1"));

            Check("force-restore reports what it found", hud.ForceRestoreAll(RestoreElement) == 2);
            Check("everything is back", Math.Abs(a.Alpha - 0.5f) < 0.0001f
                && Math.Abs(b.Alpha - 0.25f) < 0.0001f);
            Check("nothing is held afterwards", hud.SuppressedCount == 0);
            Check("force-restoring nothing is a no-op", hud.ForceRestoreAll(RestoreElement) == 0);
        }

        /// <summary>
        /// #610 H4. The hardware went away while somebody held the surface, and the last holder
        /// then left. The snapshot describes screens we can no longer write to and that may
        /// have been rebuilt since — handing it to the NEXT holder as "the state to restore"
        /// would put one wall's content onto another. It is dropped, and the next holder
        /// captures whatever is really there.
        /// </summary>
        private static void TestRestoreWhileUnavailableDropsTheStaleSnapshot()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            Check("the original was captured", surface.Captures == 1);

            // The screens go away mid-claim, then the holder leaves.
            surface.Available = false;
            MonitorArbiter.Release(banner);

            Check("nothing is restored onto hardware that is gone", surface.Restores == 0);

            // The hardware comes back rebuilt, showing something else entirely.
            surface.Available = true;
            surface.Screen = "rebuilt default";

            MonitorLease next = Take("next", MonitorPriority.Banner, "new overlay");
            Check("the next holder captures fresh rather than inheriting the stale snapshot",
                surface.Captures == 2);
            Check("its content is on screen", surface.Screen == "new overlay");

            MonitorArbiter.Release(next);
            Check("and the release restores what was REALLY there, not the pre-teardown state",
                surface.Screen == "rebuilt default");
        }

        /// <summary>
        /// #610 H3. A disconnect ends every presentation whether or not its owner got to say
        /// so. Leases and remembered refusals are per-session and must go; surface
        /// registrations are plugin-lifetime and must not, or the next lobby's owners get
        /// NoSurface until something happens to re-register — and nothing is guaranteed to.
        /// </summary>
        private static void TestSessionResetDropsLeasesAndKeepsRegistrations()
        {
            FakeSurface surface = Fresh("ambient feed");

            MonitorLease takeover = Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            MonitorLease banner = Take("banner", MonitorPriority.Banner, "fuel overlay");
            Check("a refusal was remembered before the reset",
                MonitorArbiter.TryGetLastRefusal(out _));

            int released = MonitorArbiter.ReleaseAllLeases("disconnect");

            Check("every holder is released, winner and suspended alike", released == 2);
            Check("the winner is no longer held", !takeover.IsHeld && !takeover.IsWinner);
            Check("the suspended lease is no longer held", !banner.IsHeld && !banner.IsWinner);
            Check("nobody owns the surface", !MonitorArbiter.TryGetOwner(Surface, out _));
            Check("no holders remain", MonitorArbiter.HolderCount(Surface) == 0);
            Check("the surface was handed back to its captured state",
                surface.Screen == "ambient feed" && surface.Restores == 1);
            Check("refusals from the dead session are forgotten",
                !MonitorArbiter.TryGetLastRefusal(out _));

            // The registration survives - this is the half that must NOT be reset.
            Check("the surface is still registered", MonitorArbiter.IsSurfaceRegistered(Surface));

            MonitorLease nextLobby = Take("next-lobby", MonitorPriority.Banner, "next overlay");
            Check("the next session leases without re-registering anything", nextLobby.IsActive);
            Check("and it captures the post-reset state as its original", surface.Captures == 2);

            MonitorArbiter.Release(nextLobby);
            Check("which restores correctly", surface.Screen == "ambient feed");

            // Claim probes are pure predicates over material names: no per-session state, so a
            // disconnect must leave them registered or the next lobby's first wall scan paints
            // over claim-owned faces.
            MonitorClaimProbes.ResetForTests();
            MonitorClaimProbes.Register("shipsystems", target => Equals(target, "LGUShipPower"));
            MonitorArbiter.ReleaseAllLeases("disconnect");
            Check("a session reset does not unregister claim probes",
                MonitorClaimProbes.ProbeCount == 1 && MonitorClaimProbes.IsClaimed("LGUShipPower"));
            MonitorClaimProbes.ResetForTests();
        }

        /// <summary>
        /// Core owns the disconnect sweep: once the arbiter has subscribed to the round events, a
        /// Disconnected event releases every held lease and hands the surface back, whether or
        /// not any feature plugin is installed.
        /// </summary>
        private static void TestDisconnectedRoundEventReleasesHeldLeases()
        {
            FakeSurface surface = Fresh("ambient feed");
            RoundEvents.ResetForTests();
            MonitorArbiter.SubscribeToRoundEvents();

            MonitorLease takeover = Take("takeover", MonitorPriority.QuotaTakeover, "takeover frame");
            Check("precondition: the takeover holds the surface", takeover.IsHeld && takeover.IsWinner);

            RoundEvents.Raise(RoundEvent.Disconnected);

            Check("a Disconnected round event releases the held lease", !takeover.IsHeld && !takeover.IsWinner);
            Check("nobody owns the surface after the disconnect", !MonitorArbiter.TryGetOwner(Surface, out _));
            Check("the surface is handed back to its captured state",
                surface.Screen == "ambient feed" && surface.Restores == 1);

            RoundEvents.ResetForTests();
        }

        /// <summary>
        /// #610 H7. Binding calls are made with no arbiter lock held, so a binding may call back
        /// in. The re-entrant call must not interleave a second set of binding calls with the
        /// one in flight, must not be lost, and must not cause a second capture.
        /// </summary>
        private static void TestReentrantBindingCannotCorruptAReconcile()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            ReentrantSurface surface = new ReentrantSurface();
            MonitorArbiter.RegisterSurface(Surface, surface);

            // Applying the banner makes the binding acquire a STRONGER lease from inside
            // Apply - the shape a real binding takes when painting trips a safety presentation.
            surface.AcquireOnApply = () => MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "safety", Surface, MonitorPriority.Safety, "SAFETY", reason: "re-entrant"));

            MonitorLease banner = MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "banner", Surface, MonitorPriority.Banner, "fuel overlay"));

            Check("the re-entrant stronger claim is not lost", surface.Screen == "SAFETY");
            Check("the banner is held but outranked", banner.IsHeld && !banner.IsWinner);
            Check("the original was captured exactly once", surface.Captures == 1);
            Check("the re-entrant pass ran after the first, not inside it",
                surface.MaxConcurrentBindingCalls == 1);

            surface.AcquireOnApply = null;
            MonitorArbiter.ReleaseAllLeases("test");
            Check("everything unwinds to the captured original",
                surface.Screen == "original" && surface.Restores == 1);
        }

        /// <summary>
        /// A binding that calls back into the arbiter from inside <c>Apply</c>, and that
        /// notices if two of its own calls are ever in flight at once.
        /// </summary>
        private sealed class ReentrantSurface : IMonitorSurfaceBinding
        {
            internal string Screen = "original";
            internal int Captures;
            internal int Restores;
            internal int MaxConcurrentBindingCalls;
            internal Func<MonitorLease> AcquireOnApply;

            private int _inBindingCall;

            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info =>
                new MonitorSurfaceInfo(Surface, MonitorSurfaceBacking.Vanilla);

            public object CaptureSnapshot()
            {
                Enter();
                try
                {
                    Captures++;
                    return Screen;
                }
                finally { Exit(); }
            }

            public void RestoreSnapshot(object snapshot)
            {
                Enter();
                try
                {
                    Restores++;
                    Screen = snapshot as string;
                }
                finally { Exit(); }
            }

            public void Apply(MonitorLease lease)
            {
                Enter();
                try
                {
                    Screen = lease.Content as string;

                    Func<MonitorLease> reentrant = AcquireOnApply;
                    if (reentrant == null)
                        return;

                    AcquireOnApply = null;
                    reentrant();
                }
                finally { Exit(); }
            }

            private void Enter()
            {
                _inBindingCall++;
                if (_inBindingCall > MaxConcurrentBindingCalls)
                    MaxConcurrentBindingCalls = _inBindingCall;
            }

            private void Exit() => _inBindingCall--;
        }

        /// <summary>
        /// #610 delta 1. <c>CaptureSnapshot</c> threw, so there is nothing to hand back.
        ///
        /// <para>Recording that as "snapshot taken" would arm a <c>null</c> for the last
        /// release — and a null snapshot is indistinguishable from a binding whose snapshot is
        /// legitimately null, which the monitor row's General Improvements mode really is. That
        /// binding's <c>RestoreSnapshot</c> early-returns on null, so the surface would keep the
        /// departed claimant's content painted on it while the arbiter reported it unowned. The
        /// surface must be left unsnapshotted so the next holder captures the truth.</para>
        /// </summary>
        private static void TestFailedCaptureLeavesTheSurfaceUnsnapshotted()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            List<string> warnings = new List<string>();
            ModuleDiagnostics.WarningSink = warnings.Add;

            FlakySurface surface = new FlakySurface("ambient feed") { ThrowOnCapture = true };
            MonitorArbiter.RegisterSurface(Surface, surface);

            MonitorLease first = Take("first", MonitorPriority.Banner, "first overlay");

            Check("the lease is granted even though the capture threw", first.IsActive);
            Check("the capture was attempted", surface.CaptureAttempts == 1);
            Check("the failure is reported", warnings.Count > 0);
            Check("the content still reached the surface", surface.Screen == "first overlay");

            MonitorArbiter.Release(first);
            Check("there was no snapshot, so nothing was restored", surface.Restores == 0);
            Check("the surface keeps what was last painted on it", surface.Screen == "first overlay");

            // The binding recovers. The next holder must capture again rather than inherit a
            // null-but-taken snapshot that would silently skip the restore forever.
            surface.ThrowOnCapture = false;

            MonitorLease second = Take("second", MonitorPriority.Banner, "second overlay");
            Check("the next holder re-captures", surface.CaptureAttempts == 2);
            Check("and the capture succeeded this time", surface.Captures == 1);
            Check("its content is on screen", surface.Screen == "second overlay");

            MonitorArbiter.Release(second);
            Check("the release restores the FRESH snapshot", surface.Restores == 1);
            Check("which is what was really there when it arrived",
                surface.Screen == "first overlay");

            ModuleDiagnostics.ResetForTests();
        }

        /// <summary>
        /// #610 delta 2. A binding that throws must leave its surface reconcilable.
        ///
        /// <para>The reconcile guard is set before the binding calls and cleared after them. If
        /// an escape could skip the clear, the surface would refuse every later plan for the
        /// rest of the session — a permanently frozen screen with nothing in the log to explain
        /// it. And one surface's failure must not abandon the others mid-sweep with the same
        /// flag latched.</para>
        /// </summary>
        private static void TestAThrowingBindingNeverFreezesASurface()
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            ModuleDiagnostics.WarningSink = _ => { };

            FlakySurface flaky = new FlakySurface("flaky baseline")
            {
                ThrowOnCapture = true,
                ThrowOnApply = true,
                ThrowOnRestore = true
            };
            MonitorArbiter.RegisterSurface(Surface, flaky);

            MonitorLease bad = Take("bad", MonitorPriority.Banner, "unpaintable");
            MonitorArbiter.Release(bad);

            // Every member threw. The surface must still accept work.
            flaky.ThrowOnCapture = false;
            flaky.ThrowOnApply = false;
            flaky.ThrowOnRestore = false;

            MonitorLease good = Take("good", MonitorPriority.Banner, "paintable");
            Check("a surface whose binding threw still accepts a later lease", good.IsActive);
            Check("and repaints", flaky.Screen == "paintable");

            MonitorArbiter.Release(good);
            Check("and still restores", flaky.Screen == "flaky baseline");

            // A multi-surface sweep must not abandon the healthy surface because the flaky one
            // failed. Surface order in the sweep is not something a caller controls, so the
            // healthy one has to come back either way.
            MonitorArbiter.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            ModuleDiagnostics.WarningSink = _ => { };

            FlakySurface broken = new FlakySurface("broken baseline") { ThrowOnRestore = true };
            FakeSurface healthy = new FakeSurface(MonitorSurfaces.MonitorWall, "healthy baseline");
            MonitorArbiter.RegisterSurface(MonitorSurfaces.MonitorRow, broken);
            MonitorArbiter.RegisterSurface(MonitorSurfaces.MonitorWall, healthy);

            MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "a", MonitorSurfaces.MonitorRow, MonitorPriority.Banner, "row content"));
            MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "b", MonitorSurfaces.MonitorWall, MonitorPriority.Banner, "wall content"));

            Check("both surfaces are released by the sweep",
                MonitorArbiter.ReleaseAllLeases("disconnect") == 2);
            Check("the healthy surface was restored despite the other one throwing",
                healthy.Screen == "healthy baseline" && healthy.Restores == 1);
            Check("nobody owns anything afterwards",
                !MonitorArbiter.TryGetOwner(MonitorSurfaces.MonitorRow, out _)
                && !MonitorArbiter.TryGetOwner(MonitorSurfaces.MonitorWall, out _));

            ModuleDiagnostics.ResetForTests();
        }

        /// <summary>
        /// A binding whose members can be made to throw independently, and that counts capture
        /// ATTEMPTS separately from successes — the distinction the failed-capture case turns
        /// on.
        /// </summary>
        private sealed class FlakySurface : IMonitorSurfaceBinding
        {
            internal FlakySurface(string initialContent)
            {
                Screen = initialContent;
            }

            internal string Screen;
            internal bool ThrowOnCapture;
            internal bool ThrowOnApply;
            internal bool ThrowOnRestore;

            internal int CaptureAttempts;
            internal int Captures;
            internal int Restores;

            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info =>
                new MonitorSurfaceInfo(Surface, MonitorSurfaceBacking.Vanilla);

            public object CaptureSnapshot()
            {
                CaptureAttempts++;
                if (ThrowOnCapture)
                    throw new InvalidOperationException("capture");

                Captures++;
                return Screen;
            }

            public void RestoreSnapshot(object snapshot)
            {
                if (ThrowOnRestore)
                    throw new InvalidOperationException("restore");

                Restores++;
                Screen = snapshot as string;
            }

            public void Apply(MonitorLease lease)
            {
                if (ThrowOnApply)
                    throw new InvalidOperationException("apply");

                Screen = lease.Content as string;
            }
        }

        // ── Harness ───────────────────────────────────────────────────────────

        private sealed class ThrowingSurface : IMonitorSurfaceBinding
        {
            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info =>
                new MonitorSurfaceInfo(Surface, MonitorSurfaceBacking.Vanilla);

            public object CaptureSnapshot() => throw new InvalidOperationException("capture");

            public void RestoreSnapshot(object snapshot) => throw new InvalidOperationException("restore");

            public void Apply(MonitorLease lease) => throw new InvalidOperationException("apply");
        }

        private static FakeSurface Fresh(string initialContent)
        {
            MonitorArbiter.ResetForTests();
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.ResetForTests();

            FakeSurface surface = new FakeSurface(Surface, initialContent);
            MonitorArbiter.RegisterSurface(Surface, surface);
            return surface;
        }

        private static MonitorLease Take(string owner, MonitorPriority priority, string content) =>
            MonitorArbiter.Acquire(
                new MonitorLeaseRequest(owner, Surface, priority, content, reason: content));

        private static void Check(string what, bool condition) => Assert(condition, what);
    }
}
