namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The one-way drop box the objective-owning feature uses to hand its finalized outcome to
    /// the rollover publisher, without either side naming the other.
    ///
    /// <para><b>Why a staging slot and not a parameter.</b> The two halves happen in different
    /// assemblies at different moments of the same frame: Contracted finalizes its payout inside
    /// the end-of-round patch, and Monitor Takeover's publisher runs later, in the quota patch
    /// layer, after the game has applied the rollover. There is no call from one to the other
    /// to carry the number, and a publisher that re-derived the delta from game state would be
    /// re-deriving exactly the thing the payout already decided.</para>
    ///
    /// <para><b>Consume-once, by design.</b> <see cref="Consume"/> clears the slot, so a second
    /// rollover cannot inherit the first one's delta if — for any reason — no payout ran for it.
    /// A stale delta is worse than a zero one: it makes
    /// <c>QuotaRolloverFinalized.OutcomeCountedTowardQuota</c> claim an objective carried
    /// a quota it had nothing to do with.</para>
    ///
    /// <para>Host-only, like the publish it feeds. This file is plain BCL so the off-engine
    /// harnesses can link it, so it cannot check that; it stays a caller obligation.</para>
    /// </summary>
    public static class QuotaRolloverOutcomeStaging
    {
        private static readonly object Gate = new object();
        private static int _delta;
        private static bool _countedTowardQuota;
        private static bool _hasStaged;

        /// <summary>True while a delta is staged and unconsumed. Diagnostics and tests.</summary>
        public static bool HasStagedOutcome
        {
            get { lock (Gate) return _hasStaged; }
        }

        /// <summary>
        /// Stages the net credit delta this feature finalized for the quota now rolling over —
        /// payout minus penalty, in the same units as
        /// <c>QuotaRolloverFinalized.ObjectiveOutcomeDelta</c>.
        ///
        /// <para><paramref name="countedTowardQuota"/> is the leg
        /// <c>QuotaRolloverFinalized.OutcomeCountedTowardQuota</c> documents: true only
        /// when the delta was applied early enough that the game's rollover check saw it. The
        /// caller knows which of its own call sites ran; nothing downstream can work it out
        /// afterwards, which is why it is reported rather than inferred.</para>
        ///
        /// <para>Repeated calls before a <see cref="Consume"/> <b>accumulate</b> the delta and
        /// OR the flag. A payout and a penalty are two applications of the same rollover's
        /// outcome, and a last-writer-wins slot would silently drop whichever ran first.</para>
        /// </summary>
        public static void ReportObjectiveOutcome(int delta, bool countedTowardQuota)
        {
            lock (Gate)
            {
                if (_hasStaged)
                {
                    _delta += delta;
                    _countedTowardQuota |= countedTowardQuota;
                    return;
                }

                _hasStaged = true;
                _delta = delta;
                _countedTowardQuota = countedTowardQuota;
            }
        }

        /// <summary>
        /// Takes the staged outcome and clears the slot. Returns zero and false when nothing was
        /// staged, which is the correct payload for a rollover no objective contributed to.
        /// </summary>
        public static void Consume(out int delta, out bool countedTowardQuota)
        {
            lock (Gate)
            {
                delta = _hasStaged ? _delta : 0;
                countedTowardQuota = _hasStaged && _countedTowardQuota;
                _hasStaged = false;
                _delta = 0;
                _countedTowardQuota = false;
            }
        }

        /// <summary>
        /// Throws away anything staged, without publishing it.
        ///
        /// <para><b>The staging slot is round-scoped, and this is what enforces that.</b> Most
        /// rounds do not end in a rollover: the crew hauls something, the quota is not met, and
        /// nothing ever consumes what the payout staged. <see cref="ReportObjectiveOutcome"/>
        /// accumulates by design — a payout and a penalty are two legs of one round's outcome —
        /// so a slot that survived the round would keep summing, and by the rollover three
        /// rounds later <c>QuotaRolloverFinalized.ObjectiveOutcomeDelta</c> would be the
        /// total since the last rollover rather than the delta that actually moved this
        /// quota.</para>
        ///
        /// <para><c>QuotaRolloverFinalized.OutcomeCountedTowardQuota</c> is what makes
        /// per-round scope the only defensible reading: the flag is OR'd across staged reports,
        /// and "some round since the last rollover had its payout land before the check" is not
        /// a fact any consumer can use. Attribution is about <em>this</em> rollover.</para>
        ///
        /// <para>Call this whenever a round's outcome is (re)captured or abandoned — and on
        /// disconnect, where the round simply stops and no rollover will ever consume it.</para>
        /// </summary>
        public static void Discard()
        {
            Consume(out _, out _);
        }

        /// <summary>
        /// Discards anything staged. Called from Monitor Takeover's
        /// <c>QuotaRolloverNotifications.ResetRunState</c> when the save changes or the crew is
        /// fired — the next run must not inherit the last one's pending outcome. Identical to
        /// <see cref="Discard"/>; both names exist because the two call sites mean different
        /// things by it, and a reader tracing either should not have to work out that the other
        /// one applies.
        /// </summary>
        public static void ResetRunState()
        {
            Discard();
        }
    }
}
