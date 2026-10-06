using System;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The quota-rollover handoff: a rollover is detected in one place and a presentation is
    /// owed somewhere else, later, on the same peer.
    ///
    /// <para><b>Why this is in Core (#612 task 1.4).</b> These three flags lived as
    /// <c>internal static</c> fields on <c>TakeoverBootstrap</c>, a type scheduled to land in
    /// the Monitor Takeover DLL. <c>internal</c> does not survive an assembly boundary, so any
    /// consumer outside that DLL stops compiling the moment the split lands. Holding the state
    /// in Core makes the handoff nameable from every assembly and — the part that actually
    /// matters — nameable <em>without</em> naming the takeover: a feature can ask "is a
    /// takeover owed?" with no compile-time edge to the feature that answers.</para>
    ///
    /// <para><b>Verified scope note, so the next reader is not misled.</b> A dependency scan of
    /// the tree at the time of writing found every consumer of these three flags inside
    /// <c>src/Y4NGZCompany/ShipSystems/Takeover/</c> — which is Monitor Takeover's own future
    /// assembly, despite the <c>ShipSystems/</c> directory name. The plan's claim that Ship
    /// Systems reads them today is an artefact of directory position, not of code: no file
    /// under <c>ShipSystems/</c> outside <c>Takeover/</c> touches them. The move is still
    /// correct — it is what lets the state be read from outside without an
    /// <c>InternalsVisibleTo</c> — but it is not repairing a live cross-feature read, and
    /// nobody should go looking for the bug it supposedly fixed.</para>
    ///
    /// <para><b>Three independent flags, deliberately.</b> The obvious tidy-up is one enum,
    /// since the writers keep these mutually exclusive by hand. It is not done here, because
    /// the clears are not all symmetric: <c>EndingManager</c> writes
    /// <c>FinalEndingPending = false</c> at two points where another flag may legitimately be
    /// set, and an enum's "clear" would wipe that other flag too. Three bools reproduce the
    /// pre-split behaviour exactly; an enum would reproduce it almost exactly, which is the
    /// wrong trade for a move whose entire value is that it changes nothing.</para>
    ///
    /// <para><b>What deliberately did NOT move, and why (#612 task 1.4).</b> The literal
    /// acceptance criterion names four things to relocate: the three flags above and
    /// <c>MaskManAudioClip</c>. The audio clip stayed on <c>TakeoverBootstrap</c>. It is an
    /// <c>AudioClip</c> handle loaded out of <c>monitortakeover.bundle</c> by the takeover's own
    /// bootstrap, and every one of its nine code references is in a Monitor Takeover file
    /// (<c>TakeoverManager.cs</c> ×8, <c>EndingManager.cs:551</c>) — it is not cross-feature
    /// state at all, it is one feature's asset. Moving it here would put a <c>UnityEngine</c> asset
    /// reference, whose lifetime is a bundle load this assembly knows nothing about, into a
    /// neutral contract layer that is otherwise plain data; Core would then hold a dangling
    /// handle whenever the bundle failed to load, and the off-engine harness could no longer
    /// link this file. The criterion's purpose — that no other assembly reads the takeover's
    /// statics — is met without it. Deviation recorded here rather than argued again later.</para>
    ///
    /// <para><b>Per-peer, not networked.</b> This mirrors the pre-split semantics exactly: the
    /// state is local to whichever peer's rollover hook ran. On the host that is the
    /// <c>TimeOfDay.SetNewProfitQuota</c> path; on every peer including the host's loopback it
    /// is the <c>SyncNewProfitQuotaClientRpc</c> path, which is the <b>only</b> thing that
    /// gives a non-host client any of this state. Nothing here broadcasts, and nothing here
    /// should start to without also solving the ordering against
    /// <c>AllPlayersHaveRevivedClientRpc</c> that the RPC path currently gets for free from
    /// reliable-RPC FIFO.</para>
    /// </summary>
    public static class QuotaTakeoverHandoff
    {
        /// <summary>
        /// A quota was fulfilled and the regular Y4NGZ orbit takeover is owed. Set by the
        /// rollover hook, suppressed by the Mask Man and final-ending branches, consumed at
        /// <c>SetShipReadyToLand</c>.
        /// </summary>
        public static bool QuotaJustCompleted
        {
            get => _quotaJustCompleted;
            set => Assign(ref _quotaJustCompleted, value);
        }

        /// <summary>
        /// The Mask Man one-shot variant is owed: quota 3 completed on a save whose
        /// <c>Y4NGZ_MaskManFired</c> flag is not yet set. See
        /// <see cref="QuotaSaveKeys.MaskManFired"/>.
        /// </summary>
        public static bool MaskManPending
        {
            get => _maskManPending;
            set => Assign(ref _maskManPending, value);
        }

        /// <summary>
        /// The final-quota ending is owed: forced route, speech, then the survival timer.
        /// Also persisted per-save by <c>EndingManager</c>, so it can re-arm across sessions
        /// independently of this flag.
        /// </summary>
        public static bool FinalEndingPending
        {
            get => _finalEndingPending;
            set => Assign(ref _finalEndingPending, value);
        }

        /// <summary>True when any of the three is set. The "is anything owed?" question.</summary>
        public static bool AnyPending => _quotaJustCompleted || _maskManPending || _finalEndingPending;

        /// <summary>
        /// Raised on every transition of any of the three, after the write. Lets a consumer
        /// react to the handoff without polling and without naming the takeover.
        /// </summary>
        public static event Action Changed;

        private static bool _quotaJustCompleted;
        private static bool _maskManPending;
        private static bool _finalEndingPending;

        /// <summary>
        /// Clear all three. Only for the callers that already wrote all three false in one
        /// block — a disconnect, a save reset, or the debug controller's reset.
        /// </summary>
        public static void ClearAll()
        {
            if (!AnyPending)
                return;

            _quotaJustCompleted = false;
            _maskManPending = false;
            _finalEndingPending = false;
            Raise();
        }

        private static void Assign(ref bool field, bool value)
        {
            if (field == value)
                return;

            field = value;
            Raise();
        }

        private static void Raise()
        {
            Action handler = Changed;
            if (handler == null)
                return;

            try
            {
                handler();
            }
            catch
            {
                // A handoff notification must never be able to abort the rollover that raised it.
            }
        }

        /// <summary>Test hook: clear the state and every subscriber.</summary>
        public static void ResetForTests()
        {
            _quotaJustCompleted = false;
            _maskManPending = false;
            _finalEndingPending = false;
            Changed = null;
        }
    }
}
