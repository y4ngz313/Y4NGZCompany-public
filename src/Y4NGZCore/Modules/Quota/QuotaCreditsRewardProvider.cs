using System;
using System.Collections.Generic;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The group-credits purse a <see cref="QuotaCreditsRewardProvider"/> pays into, reduced to
    /// what the provider's decisions need so those decisions run off-engine. The shipped
    /// implementation reads and writes the host's terminal; a regression harness supplies a
    /// fake.
    ///
    /// <para>Every member is called on the main thread, from inside one
    /// <see cref="IQuotaRewardProvider.TryGrant"/> call.</para>
    /// </summary>
    internal interface IQuotaCreditPurse
    {
        /// <summary>
        /// Changes whenever the provider must forget which actions it has paid: a new host
        /// session starts, or the run resets. Any change counts; the value itself means
        /// nothing.
        /// </summary>
        int SessionGeneration { get; }

        /// <summary>
        /// The current balance. False, with nothing to read, when this machine cannot pay:
        /// not the host, no live session, or no spawned purse object.
        /// </summary>
        bool TryGetBalance(out int credits);

        /// <summary>
        /// Writes <paramref name="credits"/> as the new balance and replicates it to every
        /// client. False when it could not, and then the balance is left as it was.
        /// </summary>
        bool TrySetBalance(int credits);
    }

    /// <summary>
    /// Pays the <see cref="QuotaRewardKinds.Credits"/> reward kind (#1702), registered by Core
    /// itself because the purse is a vanilla object every profile has.
    ///
    /// <para><b>Answers.</b> <see cref="QuotaRewardResult.Granted"/> only after the purse took
    /// the write. <see cref="QuotaRewardResult.Deferred"/>, with nothing written, for an amount
    /// below one whole credit (amounts round toward zero, and a zero payment is never reported
    /// as paid), for a purse this machine cannot pay into (a client, no session, no terminal)
    /// and for a write the purse refused. <see cref="QuotaRewardResult.NoHeadroom"/> when the
    /// balance is already <see cref="int.MaxValue"/>; a smaller balance is clamped there rather
    /// than overflowing.</para>
    ///
    /// <para><b>Idempotency.</b> The offering ledger re-offers and replays actions, so an
    /// action this provider already paid answers Granted again without a second payment. The
    /// paid set is session-scoped: it is cleared whenever
    /// <see cref="IQuotaCreditPurse.SessionGeneration"/> changes (a new host session, a run
    /// reset), so <c>q1:credits</c> of the next run is paid. Across sessions the offering
    /// feature's own persisted ledger is what stops a consumed action coming back.</para>
    /// </summary>
    internal sealed class QuotaCreditsRewardProvider : IQuotaRewardProvider
    {
        private readonly IQuotaCreditPurse _purse;
        private readonly HashSet<string> _paidActions = new HashSet<string>(StringComparer.Ordinal);
        private bool _hasSession;
        private int _sessionGeneration;

        internal QuotaCreditsRewardProvider(IQuotaCreditPurse purse)
        {
            _purse = purse ?? throw new ArgumentNullException(nameof(purse));
        }

        public string RewardKind => QuotaRewardKinds.Credits;

        public QuotaRewardResult TryGrant(QuotaRewardGrant grant)
        {
            if (!grant.IsPayable)
                return QuotaRewardResult.Deferred;

            double whole = Math.Truncate(grant.Amount);
            if (!(whole >= 1d))
                return QuotaRewardResult.Deferred;

            ForgetPaidActionsOnNewSession();
            if (_paidActions.Contains(grant.ActionId))
                return QuotaRewardResult.Granted;

            if (!_purse.TryGetBalance(out int balance))
                return QuotaRewardResult.Deferred;

            long credits = whole >= int.MaxValue ? int.MaxValue : (long)whole;
            long total = balance + credits;
            int next = total >= int.MaxValue ? int.MaxValue : (int)total;
            if (next <= balance)
                return QuotaRewardResult.NoHeadroom;

            if (!_purse.TrySetBalance(next))
                return QuotaRewardResult.Deferred;

            _paidActions.Add(grant.ActionId);
            return QuotaRewardResult.Granted;
        }

        private void ForgetPaidActionsOnNewSession()
        {
            int generation = _purse.SessionGeneration;
            if (_hasSession && generation == _sessionGeneration)
                return;

            _paidActions.Clear();
            _sessionGeneration = generation;
            _hasSession = true;
        }
    }
}
