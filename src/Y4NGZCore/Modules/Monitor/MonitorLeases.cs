using System;

namespace Y4NGZCore.Modules.Monitor
{
    /// <summary>What <see cref="MonitorArbiter.Acquire"/> did with a request.</summary>
    public enum MonitorLeaseOutcome
    {
        /// <summary>
        /// The lease is held <em>and</em> is the winner: its content is on the surface now.
        /// </summary>
        Granted = 0,

        /// <summary>
        /// The lease is held but something stronger owns the surface. Nothing changed on screen.
        /// The lease stays alive and becomes the winner the moment the stronger holder releases,
        /// which is how a suppressed banner resumes rather than being cancelled.
        ///
        /// <para>A caller that would rather not wait sets
        /// <see cref="MonitorLeaseRequest.RejectIfNotWinner"/> and gets
        /// <see cref="Rejected"/> instead.</para>
        /// </summary>
        Deferred = 1,

        /// <summary>
        /// Nothing was leased. Either the request was malformed, or the caller asked to be
        /// rejected rather than deferred and a stronger holder owns the surface. The returned
        /// lease is inert and need not be released (releasing it is a harmless no-op).
        /// </summary>
        Rejected = 2,

        /// <summary>
        /// No surface is registered under that ID right now — the hardware has not spawned, or
        /// the feature that owns it is not installed in this profile.
        ///
        /// <b>This is the documented default for an absent surface and is never an error.</b>
        /// Callers carry on without the presentation.
        /// </summary>
        NoSurface = 3
    }

    /// <summary>One request for one surface.</summary>
    public readonly struct MonitorLeaseRequest
    {
        private readonly string _ownerId;
        private readonly string _surfaceId;
        private readonly string _reason;

        /// <summary>
        /// Stable ID of the requesting owner, unique per concurrent claim — a plugin GUID plus
        /// a role, e.g. <c>"Y4NGZCompany:Takeover"</c>. It is what ownership diagnostics print,
        /// so make it readable and keep it stable.
        /// </summary>
        public string OwnerId => _ownerId ?? string.Empty;

        /// <summary>A <see cref="MonitorSurfaces"/> ID.</summary>
        public string SurfaceId => _surfaceId ?? string.Empty;

        /// <summary>Where this owner sits in the one precedence order.</summary>
        public readonly MonitorPriority Priority;

        /// <summary>
        /// Seconds to hold before the arbiter expires the lease on its own. Zero or less means
        /// "hold until released", which obliges the owner to call
        /// <see cref="MonitorArbiter.Release"/>.
        ///
        /// <para>Expiry is driven by <see cref="MonitorArbiter.Tick"/>, not by a timer: the
        /// arbiter is engine-free and has no clock of its own.</para>
        /// </summary>
        public readonly float DurationSeconds;

        /// <summary>
        /// Opaque content handed back to <see cref="IMonitorSurfaceBinding.Apply"/> when this
        /// lease wins. Typed as <see cref="object"/> so the arbiter stays engine-free; a
        /// <c>UnityEngine.Texture</c> is the motivating case.
        /// </summary>
        public readonly object Content;

        /// <summary>
        /// When true, a request that would only be <see cref="MonitorLeaseOutcome.Deferred"/> is
        /// <see cref="MonitorLeaseOutcome.Rejected"/> instead and nothing is retained. For
        /// owners with no meaningful "later" — a one-shot flash that would be stale by the time
        /// the surface freed up.
        /// </summary>
        public readonly bool RejectIfNotWinner;

        /// <summary>
        /// Short human-readable cause for the ownership log, e.g. <c>"quota 3 unlocked"</c>.
        /// </summary>
        public string Reason => _reason ?? string.Empty;

        /// <summary>
        /// Called when this lease is still held but has stopped being the winner — a stronger
        /// claimant has taken the surface. Optional; null means "this owner polls
        /// <see cref="MonitorLease.IsWinner"/> and stands down in its own time".
        ///
        /// <para><b>Why this exists, and why polling is not enough (#614 task 3.1).</b> An owner
        /// that paints the hardware itself, rather than through
        /// <see cref="IMonitorSurfaceBinding.Apply"/>, keeps its own record of what was on the
        /// slot before it painted. Two such owners on one surface is the duelling-snapshot
        /// arrangement: if the displaced owner has not handed its pixels back by the time the new
        /// winner takes ITS snapshot, the new winner records the loser's content as "the
        /// original" and writes that back on release — permanently, with nothing in the log.</para>
        ///
        /// <para>The concrete case this closes: Ship Systems' ceremony ribbon
        /// (<c>CeremonyCameraMonitorBinding</c>, <see cref="MonitorPriority.Banner"/>) and Monitor
        /// Takeover's quota announcement (<c>QuotaUnlockAnnouncement</c>,
        /// <see cref="MonitorPriority.QuotaAnnouncement"/>) both paint material slots on the same
        /// physical screen. The ribbon only noticed it had lost on its next slow tick — up to
        /// <c>1.5f</c> seconds later — and the announcement's <c>BindSlot</c> runs immediately
        /// after <c>ClaimAnnouncementScreens</c> returns. In that window the announcement clones
        /// the ribbon's clone.</para>
        ///
        /// <para><b>Timing guarantee.</b> The arbiter invokes this from the same
        /// <c>Acquire</c>/<c>Release</c>/<c>Tick</c> call that displaced the lease, outside its
        /// lock, and <em>before</em> it captures a snapshot, restores one, or calls
        /// <see cref="IMonitorSurfaceBinding.Apply"/> for the new winner. So a displaced owner has
        /// handed back before <c>Acquire</c> returns to the winner that displaced it.</para>
        ///
        /// <para><b>It must not throw and must not release its own lease.</b> The arbiter catches
        /// and reports a throw, but the point of the callback is to stand down and keep the lease
        /// so the arbiter can hand the surface back later; releasing here would turn a suspension
        /// into a cancellation. Re-entrant arbiter calls are permitted on the same terms as the
        /// binding members.</para>
        /// </summary>
        public readonly Action Displaced;

        public MonitorLeaseRequest(
            string ownerId,
            string surfaceId,
            MonitorPriority priority,
            object content = null,
            float durationSeconds = 0f,
            bool rejectIfNotWinner = false,
            string reason = null,
            Action displaced = null)
        {
            _ownerId = (ownerId ?? string.Empty).Trim();
            _surfaceId = MonitorSurfaces.Normalize(surfaceId);
            Priority = priority;
            Content = content;
            DurationSeconds = durationSeconds;
            RejectIfNotWinner = rejectIfNotWinner;
            _reason = string.IsNullOrWhiteSpace(reason) ? string.Empty : reason.Trim();
            Displaced = displaced;
        }

        /// <summary>
        /// False when the request could never be honoured or attributed — a blank owner ID or a
        /// blank surface ID. Content may legitimately be null: an owner that paints through its
        /// own binding still wants the arbitration.
        /// </summary>
        public bool IsValid => OwnerId.Length > 0 && SurfaceId.Length > 0;
    }

    /// <summary>
    /// A live claim on one surface. Returned by <see cref="MonitorArbiter.Acquire"/> and handed
    /// back to <see cref="MonitorArbiter.Release"/>.
    ///
    /// <para>A lease is a handle, not a lock: holding one does not stop a stronger owner from
    /// taking the screen. It guarantees only that when the stronger owner leaves, this owner's
    /// content comes back — and that the surface's original state comes back when the last
    /// holder leaves.</para>
    /// </summary>
    public sealed class MonitorLease
    {
        private static readonly object SequenceGate = new object();
        private static long _nextSequence;

        internal MonitorLease(MonitorLeaseRequest request)
        {
            OwnerId = request.OwnerId;
            SurfaceId = request.SurfaceId;
            Priority = request.Priority;
            Reason = request.Reason;
            Content = request.Content;
            DurationSeconds = request.DurationSeconds;
            Displaced = request.Displaced;

            lock (SequenceGate)
                Sequence = _nextSequence++;
        }

        /// <summary>Who holds it. See <see cref="MonitorLeaseRequest.OwnerId"/>.</summary>
        public string OwnerId { get; }

        /// <summary>Which surface. See <see cref="MonitorLeaseRequest.SurfaceId"/>.</summary>
        public string SurfaceId { get; }

        /// <summary>Where the owner sits in the precedence order.</summary>
        public MonitorPriority Priority { get; }

        /// <summary>Why it was taken. Diagnostics only.</summary>
        public string Reason { get; }

        /// <summary>
        /// Process-wide monotonic acquisition sequence. The arbiter's tie-break for two holders
        /// at the same priority: the earlier sequence keeps the surface, so two simultaneous
        /// requests resolve the same way every time regardless of thread or plugin load order.
        /// </summary>
        public long Sequence { get; }

        /// <summary>
        /// What to draw. Mutable through <see cref="MonitorArbiter.UpdateContent"/> so an owner
        /// can animate without re-acquiring — re-acquiring would take a new sequence number and
        /// lose a tie it currently wins.
        /// </summary>
        public object Content { get; internal set; }

        /// <summary>See <see cref="MonitorLeaseRequest.DurationSeconds"/>.</summary>
        public float DurationSeconds { get; }

        /// <summary>
        /// See <see cref="MonitorLeaseRequest.Displaced"/>. Internal because only the arbiter may
        /// raise it — an owner calling another owner's stand-down would be exactly the reach-in
        /// the arbiter exists to replace.
        /// </summary>
        internal Action Displaced { get; }

        /// <summary>
        /// Arbiter clock reading at which this lease expires, or <c>float.MaxValue</c> when it
        /// is held until released. Set from the <see cref="MonitorArbiter.Tick"/> clock at
        /// acquisition.
        /// </summary>
        internal float ExpiresAt { get; set; } = float.MaxValue;

        /// <summary>True while the arbiter still holds this lease.</summary>
        public bool IsHeld { get; internal set; }

        /// <summary>
        /// True while this lease is the one winner on its surface — its content is what is on
        /// screen. False for a held-but-outranked lease.
        /// </summary>
        public bool IsWinner { get; internal set; }

        /// <summary>
        /// Convenience for the common "am I still showing?" check. Equivalent to
        /// <see cref="IsHeld"/> and <see cref="IsWinner"/>.
        /// </summary>
        public bool IsActive => IsHeld && IsWinner;

        /// <summary>Releases this lease. Idempotent; safe on an inert rejected lease.</summary>
        public void Cancel() => MonitorArbiter.Release(this);

        /// <inheritdoc />
        public override string ToString() =>
            $"{OwnerId}@{SurfaceId} p={MonitorPriorities.Describe(Priority)} seq={Sequence}" +
            (Reason.Length > 0 ? $" ({Reason})" : string.Empty);
    }

    /// <summary>
    /// The hardware side of one surface, implemented by whichever assembly owns the physical
    /// screens and registered with <see cref="MonitorArbiter.RegisterSurface"/>.
    ///
    /// <para>The arbiter never touches a renderer, a material or a texture. It decides who wins
    /// and then calls this interface — which is what keeps the arbiter engine-free and testable
    /// off-engine, and what keeps every feature out of the business of restoring somebody else's
    /// screen state.</para>
    ///
    /// <para><b>Every member must be safe to call at any time and must not throw.</b> The
    /// arbiter catches and reports, but a binding that throws during restore leaves a screen
    /// stuck, and no caller can recover that.</para>
    ///
    /// <para><b>Reentrancy.</b> <see cref="CaptureSnapshot"/>, <see cref="RestoreSnapshot"/> and
    /// <see cref="Apply"/> are always called with no arbiter lock held, so they may call back
    /// into <see cref="MonitorArbiter"/> — acquire, release, update, query. A call that changes
    /// the surface's ownership while its own plan is executing is not lost: the arbiter records
    /// that another pass is owed and runs it as soon as the current one finishes, rather than
    /// interleaving two sets of binding calls.</para>
    ///
    /// <para><see cref="IsAvailable"/> and <see cref="Info"/> are the exception: they are cheap
    /// reads that the arbiter may consult <em>while</em> deciding, so they must not call back
    /// into <see cref="MonitorArbiter"/>, must not block, and must not have side effects.</para>
    /// </summary>
    public interface IMonitorSurfaceBinding
    {
        /// <summary>
        /// Captures the surface's <em>current</em> state, exactly enough to put it back
        /// byte-for-byte later. Called once, when the first holder arrives — never again while
        /// any holder remains, because the second capture would record the first holder's
        /// content as the thing to restore. That dueling-snapshot bug is the whole reason this
        /// is the arbiter's job and not each feature's.
        ///
        /// <para>May return null when there is nothing to save; the arbiter round-trips whatever
        /// it is given without inspecting it.</para>
        /// </summary>
        object CaptureSnapshot();

        /// <summary>
        /// Puts back what <see cref="CaptureSnapshot"/> returned. Called exactly once, when the
        /// last holder releases. Must tolerate a null snapshot and a snapshot whose referents
        /// were destroyed since capture.
        /// </summary>
        void RestoreSnapshot(object snapshot);

        /// <summary>
        /// Draws <paramref name="lease"/>'s content. Called when the winner changes, when the
        /// winner's content is updated, and again after a ship-layout change has rebuilt the
        /// hardware underneath a surviving winner.
        /// </summary>
        void Apply(MonitorLease lease);

        /// <summary>
        /// True while the hardware exists and can be drawn on. A surface that reads false is
        /// still registered — its leases are still arbitrated and its ownership still queryable
        /// — but <see cref="Apply"/> and the snapshot calls are skipped, so a wall that has not
        /// spawned yet does not strand its owners.
        /// </summary>
        bool IsAvailable { get; }

        /// <summary>
        /// The binding's description of its surface: neutral hardware metadata, including
        /// whether its renderers are volatile. See <see cref="MonitorSurfaceInfo"/>. No Core
        /// code reads it today.
        /// </summary>
        MonitorSurfaceInfo Info { get; }
    }

    /// <summary>One rejected or deferred request, kept for the ownership diagnostics.</summary>
    public readonly struct MonitorLeaseRefusal
    {
        private readonly string _ownerId;
        private readonly string _surfaceId;
        private readonly string _incumbentOwnerId;
        private readonly string _reason;

        /// <summary>Who asked.</summary>
        public string OwnerId => _ownerId ?? string.Empty;

        /// <summary>Which surface they asked for.</summary>
        public string SurfaceId => _surfaceId ?? string.Empty;

        /// <summary>Who was holding it, or empty when the surface simply did not exist.</summary>
        public string IncumbentOwnerId => _incumbentOwnerId ?? string.Empty;

        /// <summary>What the arbiter decided.</summary>
        public readonly MonitorLeaseOutcome Outcome;

        /// <summary>The requester's stated reason, carried through for the log.</summary>
        public string Reason => _reason ?? string.Empty;

        internal MonitorLeaseRefusal(
            string ownerId,
            string surfaceId,
            string incumbentOwnerId,
            MonitorLeaseOutcome outcome,
            string reason)
        {
            _ownerId = ownerId ?? string.Empty;
            _surfaceId = surfaceId ?? string.Empty;
            _incumbentOwnerId = incumbentOwnerId ?? string.Empty;
            Outcome = outcome;
            _reason = reason ?? string.Empty;
        }

        /// <inheritdoc />
        public override string ToString() =>
            $"{Outcome}: {OwnerId} wanted {SurfaceId}" +
            (IncumbentOwnerId.Length > 0 ? $", held by {IncumbentOwnerId}" : ", no such surface") +
            (Reason.Length > 0 ? $" ({Reason})" : string.Empty);
    }
}
