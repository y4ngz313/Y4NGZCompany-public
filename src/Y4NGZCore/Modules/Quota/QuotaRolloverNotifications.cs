using System;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The finalized result of one quota rollover, published once per rollover by the host.
    ///
    /// Everything here is a plain number captured at a defined moment; nothing in it names a
    /// contract, a milestone or a config entry. The field pairs exist because two different
    /// consumers need two different sides of the same rollover: a report renderer needs the
    /// before/after quota values, and a milestone evaluator needs only
    /// <see cref="CompletedQuotaCount"/>.
    /// </summary>
    public readonly struct QuotaRolloverFinalized
    {
        /// <summary>
        /// Quotas fulfilled <em>after</em> the game applied the rollover — vanilla's
        /// <c>TimeOfDay.timesFulfilledQuota</c>. This is the value a milestone evaluator keys
        /// on, and the value that de-duplicates the publish (see
        /// <see cref="QuotaRolloverNotifications.PublishQuotaRolloverFinalized"/>).
        /// </summary>
        public readonly int CompletedQuotaCount;

        /// <summary>
        /// The quota target that was just met, captured <em>before</em> the game applied the
        /// rollover.
        /// </summary>
        public readonly int ProfitQuotaBefore;

        /// <summary>
        /// Value credited toward <see cref="ProfitQuotaBefore"/>, captured before rollover. This
        /// is the figure the rollover check was made against, so it already includes the
        /// contract outcome delta whenever
        /// <see cref="OutcomeCountedTowardQuota"/> is true.
        /// </summary>
        public readonly int QuotaFulfilledBefore;

        /// <summary>The new quota target the game set during the rollover.</summary>
        public readonly int ProfitQuotaAfter;

        /// <summary>Days left on the new deadline, read after the rollover.</summary>
        public readonly int DaysUntilDeadlineAfter;

        /// <summary>
        /// Net credit delta the objective-owning feature finalized for this quota before the
        /// game's rollover check ran — payout minus penalty. Zero when nothing was running, and
        /// zero on a machine that is not the host.
        /// </summary>
        public readonly int ObjectiveOutcomeDelta;

        /// <summary>
        /// The <b>payout-before-rollover-check leg</b>. True when
        /// <see cref="ObjectiveOutcomeDelta"/> was applied early enough that the game's rollover
        /// check saw it — that is, the delta is already inside
        /// <see cref="QuotaFulfilledBefore"/> and could have been what carried the crew over the
        /// line.
        ///
        /// <para>False means the delta landed after the check and is banked against the
        /// <em>next</em> quota instead. A consumer that attributes "this objective met the
        /// quota" must test this flag; without it the same delta reads as decisive in both
        /// orderings and the attribution is wrong exactly half the time.</para>
        /// </summary>
        public readonly bool OutcomeCountedTowardQuota;

        public QuotaRolloverFinalized(
            int completedQuotaCount,
            int profitQuotaBefore,
            int quotaFulfilledBefore,
            int profitQuotaAfter,
            int daysUntilDeadlineAfter,
            int objectiveOutcomeDelta,
            bool outcomeCountedTowardQuota)
        {
            CompletedQuotaCount = completedQuotaCount;
            ProfitQuotaBefore = profitQuotaBefore;
            QuotaFulfilledBefore = quotaFulfilledBefore;
            ProfitQuotaAfter = profitQuotaAfter;
            DaysUntilDeadlineAfter = daysUntilDeadlineAfter;
            ObjectiveOutcomeDelta = objectiveOutcomeDelta;
            OutcomeCountedTowardQuota = outcomeCountedTowardQuota;
        }
    }

    /// <summary>
    /// The single host-authoritative quota-rollover event, and the only ordering guarantee the
    /// feature assemblies share.
    ///
    /// <para><b>The settled order of one rollover:</b></para>
    /// <list type="number">
    /// <item><description>quota inputs are captured (before/after values that end up in
    /// <see cref="QuotaRolloverFinalized"/>);</description></item>
    /// <item><description>the objective-owning feature finalizes its outcome delta — this is the
    /// leg <see cref="QuotaRolloverFinalized.OutcomeCountedTowardQuota"/>
    /// describes;</description></item>
    /// <item><description>the game applies the rollover;</description></item>
    /// <item><description>Y4NGZCore publishes <see cref="QuotaRolloverFinalized"/>
    /// <b>once</b>;</description></item>
    /// <item><description>subscribers — milestone evaluation, reward offering, presentation —
    /// each run once, off that single event.</description></item>
    /// </list>
    ///
    /// <para>Publishing after step 3 is what makes the payload internally consistent: a
    /// subscriber reading <c>timesFulfilledQuota</c> itself would race the rollover, which is
    /// how the same milestone used to be evaluated twice. Subscribers must therefore read the
    /// payload and not the live game state.</para>
    ///
    /// <para><b>Single publish:</b> the publisher latches
    /// <see cref="QuotaRolloverFinalized.CompletedQuotaCount"/>. Re-publishing the same or a
    /// lower count is refused and returns false, so a retry loop, a duplicate patch, or a second
    /// caller cannot fan the same rollover out twice. <see cref="ResetRunState"/> clears the
    /// latch when a new save or lobby begins.</para>
    ///
    /// <para><b>No subscribers</b> is not an error: the publish still latches and still returns
    /// true, so a profile without Monitor Takeover installed behaves identically minus the
    /// presentation.</para>
    /// </summary>
    public static class QuotaRolloverNotifications
    {
        private static readonly object Gate = new object();
        private static int _lastPublishedQuotaCount = int.MinValue;
        private static bool _hasPublished;
        private static QuotaRolloverFinalized _lastPublished;

        /// <summary>
        /// Raised once per rollover, on the host, after the game has applied it. Each handler is
        /// isolated: a subscriber that throws is logged and the remaining subscribers still run,
        /// because a broken presentation must not cost the crew its milestone rewards.
        /// </summary>
        public static event Action<QuotaRolloverFinalized> QuotaRolloverFinalized;

        /// <summary>True once a rollover has been published in this run.</summary>
        public static bool HasPublished
        {
            get { lock (Gate) return _hasPublished; }
        }

        /// <summary>
        /// The most recently published payload. Meaningful only when
        /// <see cref="HasPublished"/> is true; a late subscriber may use it to catch up rather
        /// than re-deriving state from the game.
        /// </summary>
        public static QuotaRolloverFinalized LastPublished
        {
            get { lock (Gate) return _lastPublished; }
        }

        /// <summary>
        /// Publishes <paramref name="payload"/> to every subscriber, exactly once per
        /// <see cref="Quota.QuotaRolloverFinalized.CompletedQuotaCount"/>.
        ///
        /// <para>Returns true when this call is the one that published, and false when it was
        /// suppressed as a duplicate — the count is not greater than the last published one. The
        /// caller may use the false to skip its own follow-up work; it is not an error.</para>
        ///
        /// <para>Callers must invoke this only on the host, and only at step 4 of the order
        /// documented on this class. Y4NGZCore has no way to check either — it holds no netcode
        /// and no game state — so both remain caller obligations.</para>
        /// </summary>
        public static bool PublishQuotaRolloverFinalized(QuotaRolloverFinalized payload)
        {
            lock (Gate)
            {
                if (_hasPublished && payload.CompletedQuotaCount <= _lastPublishedQuotaCount)
                    return false;

                _hasPublished = true;
                _lastPublishedQuotaCount = payload.CompletedQuotaCount;
                _lastPublished = payload;
            }

            Action<QuotaRolloverFinalized> handlers = QuotaRolloverFinalized;
            if (handlers == null)
                return true;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<QuotaRolloverFinalized>)handler)(payload);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        "[QuotaRollover] Subscriber failed for completed quota " +
                        $"{payload.CompletedQuotaCount}: {ex.GetType().Name}: {ex.Message}");
                }
            }

            return true;
        }

        /// <summary>
        /// Clears the single-publish latch, so quota 1 of the next run is not suppressed by
        /// quota 9 of the last. Subscribers are left attached, because they belong to the plugin
        /// lifetime, not the run.
        ///
        /// <para><b>Who calls this, exactly.</b> The save-identity check that already exists in
        /// <c>Y4NGZCompany.Core.QuotaProgressionRegistry.Tick</c> — the block that compares
        /// <c>GameNetworkManager.currentSaveFileName</c> against <c>_activeSaveName</c> and
        /// flushes the cached payload, unlock snapshot and ledger when they differ (around
        /// lines 303-317 on <c>main</c> at the time of writing). That hook is the one place that
        /// already knows a run's identity changed, and adding this call there is task 1.3's job,
        /// not a second detector's.</para>
        ///
        /// <para>Post-split that responsibility travels with the rollover publisher: whichever
        /// assembly ends up owning <see cref="PublishQuotaRolloverFinalized"/> owns calling this
        /// too. Splitting them — one assembly publishing, another resetting — reintroduces
        /// exactly the ordering race the single-publish latch exists to remove.</para>
        ///
        /// <para>Y4NGZCore cannot do it itself: it holds no save state, no netcode and no tick,
        /// which is why this is a documented caller obligation rather than an automatic one.</para>
        /// </summary>
        public static void ResetRunState()
        {
            lock (Gate)
            {
                _hasPublished = false;
                _lastPublishedQuotaCount = int.MinValue;
                _lastPublished = default;
            }

            // A staged outcome belongs to the run that staged it. Leaving it behind would let
            // save B's first rollover publish save A's payout delta — the same class of
            // cross-save bleed the publish latch itself exists to stop, one field over.
            QuotaRolloverOutcomeStaging.ResetRunState();
        }

        /// <summary>
        /// <see cref="ResetRunState"/> plus detaching every subscriber. For off-engine
        /// regression harnesses that need a clean bus between cases; the shipped runtime never
        /// calls it.
        /// </summary>
        public static void ResetForTests()
        {
            QuotaRolloverFinalized = null;
            ResetRunState();
        }
    }

    /// <summary>
    /// The one-way drop box the objective-owning feature uses to hand its finalized outcome to
    /// the rollover publisher, without either side naming the other.
    ///
    /// <para><b>Why a staging slot and not a parameter.</b> The two halves happen in different
    /// assemblies at different moments of the same frame: Contracted finalizes its payout inside
    /// the end-of-round patch, and the publisher runs later, in the quota patch layer, after the
    /// game has applied the rollover. There is no call from one to the other to carry the
    /// number, and a publisher that re-derived the delta from game state would be re-deriving
    /// exactly the thing the payout already decided.</para>
    ///
    /// <para><b>Consume-once, by design.</b> <see cref="Consume"/> clears the slot, so a second
    /// rollover cannot inherit the first one's delta if — for any reason — no payout ran for it.
    /// A stale delta is worse than a zero one: it makes
    /// <see cref="QuotaRolloverFinalized.OutcomeCountedTowardQuota"/> claim an objective carried
    /// a quota it had nothing to do with.</para>
    ///
    /// <para>Host-only, like the publish it feeds. Y4NGZCore cannot check that — it holds no
    /// netcode — so it stays a caller obligation.</para>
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
        /// <see cref="QuotaRolloverFinalized.ObjectiveOutcomeDelta"/>.
        ///
        /// <para><paramref name="countedTowardQuota"/> is the leg
        /// <see cref="QuotaRolloverFinalized.OutcomeCountedTowardQuota"/> documents: true only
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
        /// rounds later <see cref="QuotaRolloverFinalized.ObjectiveOutcomeDelta"/> would be the
        /// total since the last rollover rather than the delta that actually moved this
        /// quota.</para>
        ///
        /// <para><see cref="QuotaRolloverFinalized.OutcomeCountedTowardQuota"/> is what makes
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
        /// Discards anything staged. Called wherever
        /// <see cref="QuotaRolloverNotifications.ResetRunState"/> is — a new save or lobby must
        /// not inherit the last one's pending outcome. Identical to <see cref="Discard"/>; both
        /// names exist because the two call sites mean different things by it, and a reader
        /// tracing either should not have to work out that the other one applies.
        /// </summary>
        public static void ResetRunState()
        {
            Discard();
        }
    }
}
