using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCore.Modules.Layout;

namespace Y4NGZCore.Modules.Monitor
{
    /// <summary>
    /// The one owner of ship display surfaces. Features register surfaces, request leases and
    /// query ownership; the arbiter decides who wins, snapshots what was there first, and puts
    /// it back exactly when the last holder leaves.
    ///
    /// <para><b>What it knows.</b> Surfaces, leases, priorities and snapshots. It knows nothing
    /// about contracts, takeovers, quotas or fuel — a feature registers and requests, and Core
    /// decides. Anything in here that named a feature would have to be duplicated per assembly
    /// after the split, which is the failure this class exists to prevent.</para>
    ///
    /// <para><b>Determinism.</b> The winner of a surface is the held lease with the strongest
    /// <see cref="MonitorPriority"/>; ties go to the earlier
    /// <see cref="MonitorLease.Sequence"/>, i.e. first come. Two simultaneous requests therefore
    /// resolve the same way on every machine, independent of plugin load order — which plain
    /// subscription order is not.</para>
    ///
    /// <para><b>Losers are suspended, not cancelled.</b> A held lease that loses keeps its place
    /// and resumes the instant the winner releases. Releasing out of acquisition order is
    /// therefore ordinary: dropping a suspended lease changes nothing on screen, and dropping
    /// the winner promotes the next-strongest survivor. Only the last release restores the
    /// snapshot.</para>
    ///
    /// <para><b>Absent surface:</b> every request returns
    /// <see cref="MonitorLeaseOutcome.NoSurface"/> and every query reads false. Callers carry on
    /// without the presentation and never write the absence check themselves.</para>
    ///
    /// <para><b>Locking.</b> Arbitration state is decided under a private lock and the binding
    /// calls that follow from a decision are made <em>outside</em> it, so a binding is free to
    /// call back into the arbiter without mutating the decision being acted on. See
    /// <see cref="IMonitorSurfaceBinding"/> for which members are called where.</para>
    ///
    /// <para>Client-local presentation state. Nothing here replicates.</para>
    /// </summary>
    public static class MonitorArbiter
    {
        /// <summary>
        /// Where the arbiter's ship-layout handler sits in the
        /// <see cref="ShipLayoutNotifications"/> fan-out — see
        /// <see cref="ShipLayoutOrders.MonitorArbitration"/> for why it is between the owners
        /// and the bounds.
        /// </summary>
        public const int LayoutSubscriptionOrder = ShipLayoutOrders.MonitorArbitration;

        private const int MaxRememberedRefusals = 16;

        private static readonly object Gate = new object();

        private static readonly Dictionary<string, SurfaceState> Surfaces =
            new Dictionary<string, SurfaceState>(StringComparer.Ordinal);

        private static readonly List<MonitorLeaseRefusal> Refusals =
            new List<MonitorLeaseRefusal>();

        private static float _clock;
        private static bool _layoutSubscribed;

        private sealed class SurfaceState
        {
            internal IMonitorSurfaceBinding Binding;
            internal readonly List<MonitorLease> Holders = new List<MonitorLease>();
            internal MonitorLease Winner;
            internal object Snapshot;
            internal bool SnapshotTaken;

            /// <summary>
            /// Why the surface was last handed back to its captured state. Purely for
            /// <see cref="DescribeOwnership"/>: an unowned surface that looks wrong on screen is
            /// far easier to diagnose when the log says which release restored it.
            /// </summary>
            internal string LastRestoreReason;

            /// <summary>
            /// True while a plan for this surface is being executed outside the lock. A
            /// re-entrant call arriving in that window records
            /// <see cref="ReconcilePending"/> instead of planning a second, overlapping set of
            /// binding calls.
            /// </summary>
            internal bool Reconciling;

            internal bool ReconcilePending;
            internal string PendingReason;
            internal bool PendingForceApply;

            /// <summary>
            /// A holder that lost the surface while a plan was already executing, whose
            /// <see cref="MonitorLeaseRequest.Displaced"/> callback the owed pass still has to
            /// raise (#614 task 3.1).
            ///
            /// <para>Recorded rather than raised on the spot for the same reason the binding
            /// calls are deferred: a stand-down is an owner touching the hardware, and two sets
            /// of hardware calls must not interleave. Dropping it instead would leave the
            /// displaced owner's pixels on a surface a stronger claimant is about to snapshot —
            /// the exact failure the callback exists to prevent, reachable through the one path
            /// nobody exercises.</para>
            /// </summary>
            internal MonitorLease PendingDisplaced;
        }

        /// <summary>
        /// The binding calls one arbitration decision implies, decided under the lock and made
        /// outside it. At most one of <see cref="Restore"/> and <see cref="ApplyLease"/> is ever
        /// set: a surface is either being handed back or being painted, never both.
        /// </summary>
        private sealed class ReconcilePlan
        {
            internal string SurfaceId;
            internal SurfaceState State;
            internal IMonitorSurfaceBinding Binding;
            internal bool Capture;
            internal MonitorLease ApplyLease;
            internal bool Restore;
            internal object RestoreSnapshot;

            /// <summary>
            /// The holder that just stopped being the winner but is still held, if it asked to be
            /// told. Raised FIRST in <see cref="ExecutePlan"/>, before any capture, restore or
            /// apply — see <see cref="MonitorLeaseRequest.Displaced"/> for why the order is the
            /// whole point.
            /// </summary>
            internal MonitorLease Displaced;
        }

        // ── Surface registration ──────────────────────────────────────────────

        /// <summary>
        /// Publishes <paramref name="binding"/> as the hardware behind
        /// <paramref name="surfaceId"/>.
        ///
        /// <para>Re-registering an ID replaces the binding and keeps every existing lease: that
        /// is what a hot-swap of the hardware underneath a live owner looks like, and dropping
        /// the leases would strand the owners. The previous binding's snapshot is discarded
        /// unread — it describes objects the replacement does not own — and the new binding is
        /// snapshotted and re-painted with the current winner instead.</para>
        ///
        /// <para>Returns false for a blank ID or a null binding.</para>
        /// </summary>
        public static bool RegisterSurface(string surfaceId, IMonitorSurfaceBinding binding)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            if (id.Length == 0 || binding == null)
                return false;

            ReconcilePlan plan;
            lock (Gate)
            {
                if (!Surfaces.TryGetValue(id, out SurfaceState state))
                {
                    state = new SurfaceState();
                    Surfaces[id] = state;
                }

                bool replaced = state.Binding != null && !ReferenceEquals(state.Binding, binding);
                state.Binding = binding;

                if (replaced)
                {
                    // The old snapshot names the old hardware. Forget it rather than restore it
                    // onto the replacement, which would write one screen's saved state over a
                    // different screen.
                    state.Snapshot = null;
                    state.SnapshotTaken = false;
                }

                // forceApply: registering hardware means the surface is new to the arbiter or
                // has changed underneath it — a wall that just spawned, or one that came back
                // available. The winner has not changed, so nothing else would repaint it, and
                // an owner whose screen was replaced would silently stop being visible.
                plan = PlanReconcile(id, state, "surface registered", forceApply: true);
            }

            RunPlan(plan);
            return true;
        }

        /// <summary>
        /// Withdraws <paramref name="surfaceId"/>'s hardware — the screens are being destroyed.
        ///
        /// <para>Leases are kept and their owners are <em>not</em> notified: an owner whose
        /// surface disappears mid-sequence gets it back when the hardware re-registers, which is
        /// exactly what a ship refit needs. The snapshot is dropped without restoring, because
        /// restoring onto a destroyed renderer is at best a no-op and at worst a null
        /// dereference in somebody else's code.</para>
        /// </summary>
        public static void UnregisterSurface(string surfaceId)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            if (id.Length == 0)
                return;

            lock (Gate)
            {
                if (!Surfaces.TryGetValue(id, out SurfaceState state))
                    return;

                state.Binding = null;
                state.Snapshot = null;
                state.SnapshotTaken = false;
            }
        }

        /// <summary>True when a binding is registered for <paramref name="surfaceId"/>.</summary>
        public static bool IsSurfaceRegistered(string surfaceId)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            lock (Gate)
                return id.Length > 0 && Surfaces.TryGetValue(id, out SurfaceState s) && s.Binding != null;
        }

        /// <summary>
        /// Hardware metadata for <paramref name="surfaceId"/>. False when nothing is registered.
        /// </summary>
        public static bool TryGetSurfaceInfo(string surfaceId, out MonitorSurfaceInfo info)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            IMonitorSurfaceBinding binding;
            lock (Gate)
            {
                binding = id.Length > 0 && Surfaces.TryGetValue(id, out SurfaceState s)
                    ? s.Binding
                    : null;
            }

            if (binding == null)
            {
                info = default;
                return false;
            }

            try
            {
                info = binding.Info;
                return true;
            }
            catch (Exception ex)
            {
                WarnBinding(id, "Info", ex);
                info = default;
                return false;
            }
        }

        // ── Leasing ───────────────────────────────────────────────────────────

        /// <summary>
        /// Requests <paramref name="request"/>'s surface. Always returns a non-null lease so a
        /// caller may store it unconditionally; check <paramref name="outcome"/> — or
        /// <see cref="MonitorLease.IsActive"/> — for what actually happened. Releasing an inert
        /// lease is a no-op.
        /// </summary>
        public static MonitorLease Acquire(MonitorLeaseRequest request, out MonitorLeaseOutcome outcome)
        {
            MonitorLease lease = new MonitorLease(request);

            if (!request.IsValid)
            {
                outcome = MonitorLeaseOutcome.Rejected;
                RememberRefusal(new MonitorLeaseRefusal(
                    request.OwnerId, request.SurfaceId, string.Empty,
                    outcome, "malformed request"));
                return lease;
            }

            ReconcilePlan plan = null;
            MonitorLeaseRefusal? refusal = null;

            lock (Gate)
            {
                if (!Surfaces.TryGetValue(request.SurfaceId, out SurfaceState state) ||
                    state.Binding == null)
                {
                    outcome = MonitorLeaseOutcome.NoSurface;
                    refusal = new MonitorLeaseRefusal(
                        request.OwnerId, request.SurfaceId, string.Empty,
                        outcome, request.Reason);
                }
                else
                {
                    MonitorLease incumbent = state.Winner;
                    bool wouldWin = incumbent == null || Beats(lease, incumbent);

                    if (!wouldWin && request.RejectIfNotWinner)
                    {
                        outcome = MonitorLeaseOutcome.Rejected;
                        refusal = new MonitorLeaseRefusal(
                            request.OwnerId, request.SurfaceId, incumbent.OwnerId,
                            outcome, request.Reason);
                    }
                    else
                    {
                        lease.IsHeld = true;
                        lease.ExpiresAt = request.DurationSeconds > 0f
                            ? _clock + request.DurationSeconds
                            : float.MaxValue;
                        state.Holders.Add(lease);

                        plan = PlanReconcile(
                            request.SurfaceId, state, $"{request.OwnerId} acquired");

                        outcome = lease.IsWinner
                            ? MonitorLeaseOutcome.Granted
                            : MonitorLeaseOutcome.Deferred;

                        if (outcome == MonitorLeaseOutcome.Deferred)
                        {
                            refusal = new MonitorLeaseRefusal(
                                request.OwnerId, request.SurfaceId,
                                state.Winner != null ? state.Winner.OwnerId : string.Empty,
                                outcome, request.Reason);
                        }
                    }
                }
            }

            RunPlan(plan);

            if (refusal.HasValue)
                RememberRefusal(refusal.Value);

            return lease;
        }

        /// <summary>
        /// <see cref="Acquire(MonitorLeaseRequest, out MonitorLeaseOutcome)"/> when the caller
        /// only cares whether it is on screen.
        /// </summary>
        public static MonitorLease Acquire(MonitorLeaseRequest request) =>
            Acquire(request, out _);

        /// <summary>
        /// Drops <paramref name="lease"/>. Idempotent, null-safe, and safe for a lease that was
        /// never granted.
        ///
        /// <para>Releasing a suspended lease changes nothing on screen. Releasing the winner
        /// promotes the strongest survivor and re-paints it. Releasing the last holder restores
        /// the snapshot taken when the first holder arrived — which is the only place the
        /// snapshot is ever written back.</para>
        ///
        /// <para>Returns true when the lease was held and is now released.</para>
        /// </summary>
        public static bool Release(MonitorLease lease)
        {
            if (lease == null || !lease.IsHeld)
                return false;

            ReconcilePlan plan = null;

            lock (Gate)
            {
                if (!lease.IsHeld)
                    return false;

                if (!Surfaces.TryGetValue(lease.SurfaceId, out SurfaceState state))
                {
                    lease.IsHeld = false;
                    lease.IsWinner = false;
                    return true;
                }

                state.Holders.Remove(lease);
                lease.IsHeld = false;
                lease.IsWinner = false;

                plan = PlanReconcile(lease.SurfaceId, state, $"{lease.OwnerId} released");
            }

            RunPlan(plan);
            return true;
        }

        /// <summary>
        /// Drops every lease held by <paramref name="ownerId"/> across every surface. For a
        /// feature tearing down: one call instead of tracking each handle. Returns how many were
        /// released.
        /// </summary>
        public static int ReleaseAll(string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
                return 0;

            string owner = ownerId.Trim();
            int released = 0;
            List<ReconcilePlan> plans = new List<ReconcilePlan>();

            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    SurfaceState state = pair.Value;
                    bool changed = false;

                    for (int i = state.Holders.Count - 1; i >= 0; i--)
                    {
                        if (!string.Equals(state.Holders[i].OwnerId, owner, StringComparison.Ordinal))
                            continue;

                        state.Holders[i].IsHeld = false;
                        state.Holders[i].IsWinner = false;
                        state.Holders.RemoveAt(i);
                        released++;
                        changed = true;
                    }

                    if (changed)
                        plans.Add(PlanReconcile(pair.Key, state, $"{owner} released all"));
                }
            }

            ExecutePlans(plans);
            return released;
        }

        /// <summary>
        /// Drops <b>every</b> lease on every surface and hands each one back to its captured
        /// state. Surface registrations, claim probes and the layout subscription all survive.
        ///
        /// <para><b>Why the split.</b> A lease is per-session state: it describes a presentation
        /// that is running <em>now</em>, and a disconnect or a return to the menu ends every
        /// presentation whether or not its owner got to say so — a coroutine killed by a scene
        /// change never reaches its release. A surface registration is not per-session: the
        /// binding object is owned by a plugin-lifetime component and is still the right way to
        /// reach the hardware in the next lobby. Clearing registrations here would leave the
        /// next lobby's owners with <see cref="MonitorLeaseOutcome.NoSurface"/> until something
        /// happened to re-register, which nothing is guaranteed to do.</para>
        ///
        /// <para>Returns how many leases were released. Remembered refusals are cleared too:
        /// they describe contention in a session that is over.</para>
        /// </summary>
        public static int ReleaseAllLeases(string reason)
        {
            int released = 0;
            List<ReconcilePlan> plans = new List<ReconcilePlan>();

            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    SurfaceState state = pair.Value;
                    if (state.Holders.Count == 0)
                        continue;

                    for (int i = state.Holders.Count - 1; i >= 0; i--)
                    {
                        state.Holders[i].IsHeld = false;
                        state.Holders[i].IsWinner = false;
                        released++;
                    }

                    state.Holders.Clear();
                    plans.Add(PlanReconcile(
                        pair.Key, state, string.IsNullOrWhiteSpace(reason) ? "session reset" : reason));
                }

                Refusals.Clear();
            }

            ExecutePlans(plans);
            return released;
        }

        /// <summary>
        /// Replaces a held lease's content and re-paints if it is the winner. The lease keeps
        /// its <see cref="MonitorLease.Sequence"/>, so an owner animating frame by frame never
        /// loses a tie it currently wins — which re-acquiring would cost it.
        ///
        /// <para>A no-op for a lease that is not held.</para>
        /// </summary>
        public static void UpdateContent(MonitorLease lease, object content)
        {
            if (lease == null || !lease.IsHeld)
                return;

            ReconcilePlan plan = null;

            lock (Gate)
            {
                if (!lease.IsHeld)
                    return;

                lease.Content = content;
                if (!lease.IsWinner)
                    return;

                if (Surfaces.TryGetValue(lease.SurfaceId, out SurfaceState state))
                {
                    plan = PlanReconcile(
                        lease.SurfaceId, state, $"{lease.OwnerId} updated", forceApply: true);
                }
            }

            RunPlan(plan);
        }

        /// <summary>
        /// Advances the arbiter's clock to <paramref name="nowSeconds"/> and releases every
        /// lease whose duration has run out.
        ///
        /// <para>The arbiter has no clock of its own — it is engine-free — so a duration only
        /// means anything if something calls this. A profile that never ticks still works: every
        /// lease is then held until released, which is what a zero duration already means.</para>
        ///
        /// <para>Returns the number of leases expired. Monotonic: a clock that goes backwards is
        /// ignored rather than expiring everything.</para>
        /// </summary>
        public static int Tick(float nowSeconds)
        {
            int expired = 0;
            List<ReconcilePlan> plans = new List<ReconcilePlan>();

            lock (Gate)
            {
                if (nowSeconds > _clock)
                    _clock = nowSeconds;

                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    SurfaceState state = pair.Value;
                    bool changed = false;

                    for (int i = state.Holders.Count - 1; i >= 0; i--)
                    {
                        MonitorLease held = state.Holders[i];
                        if (held.ExpiresAt > _clock)
                            continue;

                        held.IsHeld = false;
                        held.IsWinner = false;
                        state.Holders.RemoveAt(i);
                        expired++;
                        changed = true;
                    }

                    if (changed)
                        plans.Add(PlanReconcile(pair.Key, state, "lease expired"));
                }
            }

            ExecutePlans(plans);
            return expired;
        }

        // ── Ownership queries ─────────────────────────────────────────────────

        /// <summary>
        /// The lease currently on screen for <paramref name="surfaceId"/>. False when the
        /// surface is unregistered or nobody holds it.
        /// </summary>
        public static bool TryGetOwner(string surfaceId, out MonitorLease owner)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            lock (Gate)
            {
                owner = id.Length > 0 && Surfaces.TryGetValue(id, out SurfaceState state)
                    ? state.Winner
                    : null;
            }

            return owner != null;
        }

        /// <summary>
        /// True when <paramref name="ownerId"/> is the one currently on screen for
        /// <paramref name="surfaceId"/>. The ownership question a consumer asks when it is about
        /// to paint and must not double-own a surface somebody else is already driving.
        /// </summary>
        public static bool IsOwnedBy(string surfaceId, string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
                return false;

            return TryGetOwner(surfaceId, out MonitorLease owner)
                && string.Equals(owner.OwnerId, ownerId.Trim(), StringComparison.Ordinal);
        }

        /// <summary>
        /// True when something at <paramref name="priority"/> or stronger is on screen on
        /// <paramref name="surfaceId"/>. The capability query that replaces
        /// "is that other feature's manager active right now" — the asker names a strength, not
        /// a feature, so it keeps working when the feature ships in a different DLL or not at
        /// all.
        /// </summary>
        public static bool IsHeldAtOrAbove(string surfaceId, MonitorPriority priority) =>
            TryGetOwner(surfaceId, out MonitorLease owner)
            && MonitorPriorities.Rank(owner.Priority) <= MonitorPriorities.Rank(priority);

        /// <summary>
        /// <see cref="IsHeldAtOrAbove"/> across every registered surface. For a caller that must
        /// stand down while <em>any</em> screen is showing something that strong.
        /// </summary>
        public static bool IsAnyHeldAtOrAbove(MonitorPriority priority)
        {
            int threshold = MonitorPriorities.Rank(priority);

            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    MonitorLease winner = pair.Value.Winner;
                    if (winner != null && MonitorPriorities.Rank(winner.Priority) <= threshold)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when <paramref name="ownerId"/> holds any lease anywhere, winning or suspended.
        /// </summary>
        public static bool HoldsAnyLease(string ownerId)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
                return false;

            string owner = ownerId.Trim();

            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    List<MonitorLease> holders = pair.Value.Holders;
                    for (int i = 0; i < holders.Count; i++)
                    {
                        if (string.Equals(holders[i].OwnerId, owner, StringComparison.Ordinal))
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>How many leases are held on <paramref name="surfaceId"/>, winner included.</summary>
        public static int HolderCount(string surfaceId)
        {
            string id = MonitorSurfaces.Normalize(surfaceId);
            lock (Gate)
                return id.Length > 0 && Surfaces.TryGetValue(id, out SurfaceState s) ? s.Holders.Count : 0;
        }

        // ── Diagnostics ───────────────────────────────────────────────────────

        /// <summary>
        /// One line per registered surface: who owns it, at what priority, and who is queued
        /// behind them. The answer to "why is that on my screen", printable from a log alone.
        /// </summary>
        public static string DescribeOwnership()
        {
            StringBuilder text = new StringBuilder();

            lock (Gate)
            {
                if (Surfaces.Count == 0)
                    return "[MonitorArbiter] no surfaces registered.";

                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    SurfaceState state = pair.Value;
                    text.Append("[MonitorArbiter] ").Append(pair.Key).Append(": ");

                    if (state.Binding == null)
                    {
                        text.Append("hardware absent");
                    }
                    else if (state.Winner == null)
                    {
                        text.Append("unowned");
                        if (!string.IsNullOrEmpty(state.LastRestoreReason))
                            text.Append(" (restored: ").Append(state.LastRestoreReason).Append(')');
                    }
                    else
                    {
                        text.Append("owner=").Append(state.Winner.OwnerId)
                            .Append(" p=").Append(MonitorPriorities.Describe(state.Winner.Priority));
                        if (state.Winner.Reason.Length > 0)
                            text.Append(" (").Append(state.Winner.Reason).Append(')');
                    }

                    int queued = state.Holders.Count - (state.Winner != null ? 1 : 0);
                    if (queued > 0)
                    {
                        text.Append(", suspended=");
                        bool first = true;
                        for (int i = 0; i < state.Holders.Count; i++)
                        {
                            MonitorLease held = state.Holders[i];
                            if (ReferenceEquals(held, state.Winner))
                                continue;
                            if (!first)
                                text.Append('/');
                            text.Append(held.OwnerId);
                            first = false;
                        }
                    }

                    if (state.SnapshotTaken)
                        text.Append(", snapshot held");

                    text.Append('\n');
                }
            }

            return text.ToString().TrimEnd('\n');
        }

        /// <summary>
        /// The most recent refusals — requests that were rejected outright or parked behind a
        /// stronger owner — newest last, capped so a per-frame requester cannot grow the list
        /// without bound.
        /// </summary>
        public static MonitorLeaseRefusal[] RecentRefusals()
        {
            lock (Gate)
                return Refusals.ToArray();
        }

        /// <summary>The last refusal, or false when there has not been one.</summary>
        public static bool TryGetLastRefusal(out MonitorLeaseRefusal refusal)
        {
            lock (Gate)
            {
                if (Refusals.Count == 0)
                {
                    refusal = default;
                    return false;
                }

                refusal = Refusals[Refusals.Count - 1];
                return true;
            }
        }

        // ── Ship layout ───────────────────────────────────────────────────────

        /// <summary>
        /// Subscribes the arbiter to <see cref="ShipLayoutNotifications"/> so a refit does not
        /// strand an owner. Idempotent; call it from plugin startup.
        ///
        /// <para>A refit destroys and rebuilds the wall. Without this the arbiter would keep a
        /// snapshot describing renderers that no longer exist and would never re-paint the
        /// winner onto the replacements, so whoever owned the wall across the refit would simply
        /// stop being on screen with no error anywhere. With it, the stale snapshot is dropped,
        /// the new hardware is snapshotted, and the surviving winner is re-applied — the owner
        /// keeps its lease straight through.</para>
        ///
        /// <para>The subscription is plugin-lifetime and deliberately survives a disconnect: it
        /// is not per-session state, and re-subscribing per lobby would fan out twice.</para>
        /// </summary>
        public static void SubscribeToShipLayout()
        {
            lock (Gate)
            {
                if (_layoutSubscribed)
                    return;
                _layoutSubscribed = true;
            }

            ShipLayoutNotifications.Subscribe(OnShipLayoutChanged, LayoutSubscriptionOrder);
        }

        /// <summary>
        /// Re-establishes every monitor surface after the wall was rebuilt: forget the snapshot
        /// of the old hardware, take one of the new, and put the surviving winner back on it.
        /// </summary>
        private static void OnShipLayoutChanged(ShipLayoutChange change)
        {
            if (!change.Affects(ShipLayoutChangeScope.MonitorWall))
                return;

            List<ReconcilePlan> plans = new List<ReconcilePlan>();

            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    SurfaceState state = pair.Value;

                    // The snapshot describes objects the refit destroyed. Restoring it would
                    // write one wall's saved state onto a different wall; keeping it would
                    // restore it later. Drop it unread and re-snapshot the replacement.
                    state.Snapshot = null;
                    state.SnapshotTaken = false;

                    plans.Add(PlanReconcile(
                        pair.Key, state, $"ship layout: {change.Reason}", forceApply: true));
                }
            }

            ExecutePlans(plans);
        }

        // ── Internals ─────────────────────────────────────────────────────────

        /// <summary>
        /// Strongest priority wins; equal priorities go to the earlier acquisition. The single
        /// place the tie-break lives.
        /// </summary>
        private static bool Beats(MonitorLease candidate, MonitorLease incumbent)
        {
            int byPriority = MonitorPriorities.Rank(candidate.Priority)
                .CompareTo(MonitorPriorities.Rank(incumbent.Priority));
            return byPriority != 0
                ? byPriority < 0
                : candidate.Sequence < incumbent.Sequence;
        }

        /// <summary>
        /// Picks the strongest holder, stamps <see cref="MonitorLease.IsWinner"/> across every
        /// holder, and stores the result in <see cref="SurfaceState.Winner"/>. Returns true when
        /// the winner actually changed.
        ///
        /// <para>Pure bookkeeping: no binding is touched, no snapshot is taken, nothing reaches
        /// the hardware. That is what makes it safe to run during a re-entrant call, when the
        /// binding half of a reconcile has to wait but the ownership answer must be correct
        /// immediately — a caller asking "did I win?" is asking about ownership, not about
        /// whether the paint has landed yet.</para>
        ///
        /// <para>Caller holds <see cref="Gate"/>.</para>
        /// </summary>
        private static bool RecomputeWinner(SurfaceState state)
        {
            MonitorLease previous = state.Winner;
            MonitorLease winner = null;

            for (int i = 0; i < state.Holders.Count; i++)
            {
                MonitorLease held = state.Holders[i];
                if (winner == null || Beats(held, winner))
                    winner = held;
            }

            for (int i = 0; i < state.Holders.Count; i++)
                state.Holders[i].IsWinner = ReferenceEquals(state.Holders[i], winner);

            state.Winner = winner;
            return !ReferenceEquals(previous, winner);
        }

        /// <summary>
        /// The lease that just stopped winning and wants to be told, or null.
        ///
        /// <para>Three conditions, all of them load-bearing (#614 task 3.1):</para>
        /// <list type="bullet">
        /// <item><description>It asked. A null <see cref="MonitorLeaseRequest.Displaced"/> means
        /// the owner polls <see cref="MonitorLease.IsWinner"/> instead, which is correct for an
        /// owner that paints through <see cref="IMonitorSurfaceBinding.Apply"/> and therefore has
        /// no private snapshot to hand back.</description></item>
        /// <item><description>It is STILL HELD. An owner that lost the surface by releasing is
        /// not being displaced; it left, and telling it to stand down would raise a callback on a
        /// lease its owner has already finished with.</description></item>
        /// <item><description>It is no longer the winner. Checked against the recomputed state
        /// rather than assumed from the identity compare, because a forced re-apply moves nothing
        /// and must not fire a stand-down.</description></item>
        /// </list>
        ///
        /// <para>Caller holds <see cref="Gate"/>. Raises nothing — <see cref="ExecutePlan"/>
        /// does, outside the lock.</para>
        /// </summary>
        private static MonitorLease DisplacedHolder(SurfaceState state, MonitorLease previous)
        {
            if (previous == null || previous.Displaced == null)
                return null;
            if (!previous.IsHeld || previous.IsWinner)
                return null;
            if (!state.Holders.Contains(previous))
                return null;

            return previous;
        }

        /// <summary>
        /// Recomputes the winner and decides what the hardware needs. The only path that plans a
        /// capture, an apply or a restore — so "snapshot once on the first holder, restore once
        /// on the last" is a property of one function rather than of every call site.
        ///
        /// <para>Returns null when the hardware needs nothing. Never calls
        /// <see cref="IMonitorSurfaceBinding.CaptureSnapshot"/>,
        /// <see cref="IMonitorSurfaceBinding.RestoreSnapshot"/> or
        /// <see cref="IMonitorSurfaceBinding.Apply"/> — <see cref="ExecutePlan"/> does that,
        /// outside the lock.</para>
        ///
        /// <para>Caller holds <see cref="Gate"/>.</para>
        /// </summary>
        private static ReconcilePlan PlanReconcile(
            string surfaceId,
            SurfaceState state,
            string reason,
            bool forceApply = false)
        {
            if (state.Reconciling)
            {
                // A binding called back into the arbiter while its own plan was executing.
                // Record that another pass is owed rather than interleaving a second set of
                // binding calls with the first — ExecutePlan picks this up when it finishes.
                state.ReconcilePending = true;
                state.PendingReason = reason;
                state.PendingForceApply |= forceApply;

                // #611 task 1.3: the winner is still recomputed here, and only the *binding
                // calls* are deferred.
                //
                // Returning without recomputing left the newly added holder with IsWinner
                // false, so Acquire reported Deferred and logged a refusal for a lease that
                // wins the moment the pending pass runs — a caller that acts on IsWinner (the
                // quota announcement's ClaimAnnouncementScreens returns exactly that) would
                // skip its own paint on a surface it had just won. The window is unreachable
                // while the wall and announcement bindings are no-ops, and becomes reachable
                // the moment either gets a real body, which is why it is closed now.
                //
                // Recomputing is safe: it touches no binding and takes no snapshot. It does
                // move state.Winner, which would make the pending pass see previous == winner
                // and skip its Apply, so the pass is forced.
                MonitorLease deferredPrevious = state.Winner;
                if (RecomputeWinner(state))
                {
                    state.PendingForceApply = true;

                    // #614 task 3.1: carry the displacement to the owed pass. The first one
                    // recorded wins — a second displacement in the same window means the surface
                    // changed hands twice before either stand-down ran, and the owner that has
                    // actually painted the hardware is the earlier one.
                    if (state.PendingDisplaced == null)
                        state.PendingDisplaced = DisplacedHolder(state, deferredPrevious);
                }

                return null;
            }

            MonitorLease previous = state.Winner;
            RecomputeWinner(state);
            MonitorLease winner = state.Winner;
            MonitorLease displaced = ReferenceEquals(previous, winner)
                ? null
                : DisplacedHolder(state, previous);

            if (state.PendingDisplaced != null)
            {
                // An owed stand-down from a re-entrant window, which must still be raised even if
                // this pass has no displacement of its own.
                //
                // RE-VALIDATED, not just drained. The pending holder was checked against the state
                // as it stood when the displacement was decided, and arbitrary owner code has run
                // since — the whole reason the callback was deferred is that a binding call was in
                // flight, and a binding may call back into the arbiter. If that re-entrant code
                // released this very lease, its owner is finished with it, and raising a
                // stand-down on it would break the conditions DisplacedHolder documents (still
                // held, still a holder, still not the winner) at the one moment nobody is looking.
                // Asking the same function again is what keeps the deferred path and the immediate
                // path honest about the same thing; a holder that no longer qualifies is dropped
                // silently, because "you were displaced and then you left" needs no announcement.
                MonitorLease owed = DisplacedHolder(state, state.PendingDisplaced);
                state.PendingDisplaced = null;
                displaced = displaced ?? owed;
            }

            bool available = state.Binding != null && BindingIsAvailable(surfaceId, state.Binding);

            if (!available)
            {
                // #610 H4: the hardware went away while somebody held the surface, and the last
                // holder has now left. The snapshot describes screens we can no longer write to
                // and, worse, screens that may have been rebuilt since — handing it to the NEXT
                // holder as "the state to restore" would put one wall's content onto another.
                // Drop it. The next holder captures whatever is really there when it arrives.
                if (winner == null && state.SnapshotTaken)
                {
                    state.Snapshot = null;
                    state.SnapshotTaken = false;
                    state.LastRestoreReason = $"{reason} (hardware unavailable; snapshot dropped)";
                }

                // #614 task 3.1: a displaced owner is still told, even with the hardware gone.
                // It is a stand-down instruction, not a paint, and an owner that keeps asserting
                // a slot on a wall it no longer wins is exactly what the callback prevents. A
                // plan whose only job is the callback carries no binding and needs none.
                if (displaced == null)
                    return null;

                state.Reconciling = true;
                return new ReconcilePlan
                {
                    SurfaceId = surfaceId,
                    State = state,
                    Binding = state.Binding,
                    Displaced = displaced
                };
            }

            ReconcilePlan plan = new ReconcilePlan
            {
                SurfaceId = surfaceId,
                State = state,
                Binding = state.Binding,
                Displaced = displaced
            };

            if (winner != null)
            {
                if (!state.SnapshotTaken)
                {
                    // First holder on this hardware. Whatever is on the surface right now is the
                    // thing to hand back, and it is captured exactly once: a second capture
                    // while a holder is live would record that holder's own content as the
                    // original, which is the dueling-snapshot bug in its monitor form.
                    //
                    // SnapshotTaken is set here, before the capture runs, so a re-entrant
                    // request arriving mid-capture cannot schedule a second one.
                    plan.Capture = true;
                    state.SnapshotTaken = true;
                }

                if (forceApply || !ReferenceEquals(previous, winner))
                    plan.ApplyLease = winner;

                if (!plan.Capture && plan.ApplyLease == null && plan.Displaced == null)
                    return null;
            }
            else
            {
                if (!state.SnapshotTaken)
                {
                    if (plan.Displaced == null)
                        return null;

                    state.Reconciling = true;
                    return plan;
                }

                plan.Restore = true;
                plan.RestoreSnapshot = state.Snapshot;
                state.Snapshot = null;
                state.SnapshotTaken = false;
                state.LastRestoreReason = reason;
            }

            state.Reconciling = true;
            return plan;
        }

        /// <summary>
        /// Runs several plans, isolating each one.
        ///
        /// <para>One surface's binding blowing up must not abandon the others: they would be
        /// left with <see cref="SurfaceState.Reconciling"/> latched and would never accept
        /// another plan again — a permanently frozen screen, from an exception on a different
        /// surface.</para>
        /// </summary>
        private static void ExecutePlans(List<ReconcilePlan> plans)
        {
            if (plans == null)
                return;

            for (int i = 0; i < plans.Count; i++)
                RunPlan(plans[i]);
        }

        /// <summary>
        /// <see cref="ExecutePlan"/> with a last-resort guard. Every individual binding call is
        /// already caught, so nothing is expected to escape; if something does, it must not
        /// propagate out of <see cref="Acquire"/> or <see cref="Release"/> into gameplay code
        /// that has no way to handle it.
        /// </summary>
        private static void RunPlan(ReconcilePlan plan)
        {
            if (plan == null)
                return;

            try
            {
                ExecutePlan(plan);
            }
            catch (Exception ex)
            {
                WarnBinding(plan.SurfaceId, "ExecutePlan", ex);
            }
        }

        /// <summary>
        /// Makes the binding calls one plan implies, <b>outside</b> <see cref="Gate"/>, then
        /// takes the lock again to store the capture and to pick up any pass a re-entrant caller
        /// asked for while this one was running.
        /// </summary>
        private static void ExecutePlan(ReconcilePlan plan)
        {
            ReconcilePlan current = plan;

            while (current != null)
            {
                object captured = null;
                bool captureSucceeded = false;

                try
                {
                    // #614 task 3.1 — FIRST, before any capture, restore or apply. A displaced
                    // owner that paints the hardware itself has to hand its pixels back before
                    // the incoming winner records what is on the slot, or the winner records the
                    // loser's content as the original. See MonitorLeaseRequest.Displaced.
                    if (current.Displaced != null)
                    {
                        try
                        {
                            current.Displaced.Displaced();
                        }
                        catch (Exception ex)
                        {
                            WarnBinding(current.SurfaceId, "Displaced", ex);
                        }
                    }

                    if (current.Capture)
                    {
                        try
                        {
                            captured = current.Binding.CaptureSnapshot();
                            captureSucceeded = true;
                        }
                        catch (Exception ex)
                        {
                            WarnBinding(current.SurfaceId, "CaptureSnapshot", ex);
                        }
                    }

                    if (current.Restore)
                    {
                        try
                        {
                            current.Binding.RestoreSnapshot(current.RestoreSnapshot);
                        }
                        catch (Exception ex)
                        {
                            WarnBinding(current.SurfaceId, "RestoreSnapshot", ex);
                        }
                    }

                    if (current.ApplyLease != null)
                    {
                        try
                        {
                            current.Binding.Apply(current.ApplyLease);
                        }
                        catch (Exception ex)
                        {
                            WarnBinding(current.SurfaceId, "Apply", ex);
                        }
                    }
                }
                finally
                {
                    // Whatever happened above, this surface must end up reconcilable. A latched
                    // Reconciling flag is a screen that never accepts another plan for the rest
                    // of the session, and nothing in the arbiter would ever say why.
                    lock (Gate)
                    {
                        SurfaceState state = current.State;

                        if (current.Capture)
                        {
                            // A capture that threw produced nothing to hand back. Recording it
                            // as "taken" would arm a null snapshot for the LAST release, and a
                            // null is indistinguishable from a binding whose snapshot is
                            // legitimately null (the monitor row's General Improvements mode is
                            // exactly that) — so the restore would be skipped and the departed
                            // claimant's content would stay painted on an unowned surface.
                            // Leave the surface unsnapshotted instead: the next holder captures
                            // whatever is really there, which is the truthful baseline.
                            state.Snapshot = captureSucceeded ? captured : null;
                            state.SnapshotTaken = captureSucceeded;
                        }

                        state.Reconciling = false;
                    }
                }

                // Deliberately not in the finally: an owed pass is only meaningful when this
                // one completed normally. On an unwind the flags stay set and the next
                // arbitration on this surface picks them up.
                ReconcilePlan next = null;
                lock (Gate)
                {
                    SurfaceState state = current.State;
                    if (state.ReconcilePending)
                    {
                        string reason = state.PendingReason;
                        bool forceApply = state.PendingForceApply;
                        state.ReconcilePending = false;
                        state.PendingReason = null;
                        state.PendingForceApply = false;

                        next = PlanReconcile(
                            current.SurfaceId, state, reason ?? "re-entrant pass", forceApply);
                    }
                }

                current = next;
            }
        }

        private static bool BindingIsAvailable(string surfaceId, IMonitorSurfaceBinding binding)
        {
            try
            {
                return binding.IsAvailable;
            }
            catch (Exception ex)
            {
                WarnBinding(surfaceId, "IsAvailable", ex);
                return false;
            }
        }

        private static void RememberRefusal(MonitorLeaseRefusal refusal)
        {
            lock (Gate)
            {
                Refusals.Add(refusal);
                if (Refusals.Count > MaxRememberedRefusals)
                    Refusals.RemoveAt(0);
            }

            // One line per distinct surface+outcome: a per-frame requester parked behind a
            // ceremony would otherwise emit sixty identical lines a second and bury the first.
            ModuleDiagnostics.WarnOnce(
                $"monitor.refusal.{refusal.SurfaceId}.{refusal.Outcome}",
                $"[MonitorArbiter] {refusal}");
        }

        private static void WarnBinding(string surfaceId, string member, Exception ex) =>
            ModuleDiagnostics.WarnOnce(
                $"monitor.binding.{surfaceId}.{member}",
                $"[MonitorArbiter] Surface '{surfaceId}' threw in {member}: " +
                $"{ex.GetType().Name}: {ex.Message}");

        /// <summary>
        /// Forgets every surface, lease and refusal and rewinds the clock. For off-engine
        /// regression harnesses that need each case to start from nothing; the shipped runtime
        /// never calls it — a runtime session reset is
        /// <see cref="ReleaseAllLeases"/>, which keeps the registrations.
        ///
        /// <para>Deliberately does <b>not</b> restore snapshots: a test that wants restore
        /// observed must release its leases, which is the behaviour under test.</para>
        /// </summary>
        public static void ResetForTests()
        {
            lock (Gate)
            {
                foreach (KeyValuePair<string, SurfaceState> pair in Surfaces)
                {
                    List<MonitorLease> holders = pair.Value.Holders;
                    for (int i = 0; i < holders.Count; i++)
                    {
                        holders[i].IsHeld = false;
                        holders[i].IsWinner = false;
                    }
                }

                Surfaces.Clear();
                Refusals.Clear();
                _clock = 0f;
                _layoutSubscribed = false;
            }
        }
    }
}
