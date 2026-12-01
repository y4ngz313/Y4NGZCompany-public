using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S4): vanilla owns tip acceptance; this front door pairs each DisplayTip with its own
    /// observed CanTipDisplay answer. A DisplayTip nested in another one's postfix (another mod
    /// reacting to a tip) runs its CanTipDisplay and postfix inside the outer call's, so the answers
    /// are a LIFO stack. Ownership loss and session reset discard transient cards rather than
    /// replaying old notifications.
    /// </summary>
    internal sealed class NotificationIntake<T> where T : class
    {
        // Deeper than any real nesting; on overflow the oldest answer goes, so the outermost call
        // falls back to unobserved instead of being paired with a nested call's answer.
        private const int TipPolicyCapacity = 8;

        private readonly NotificationStockClaims<T> _claims;
        private readonly bool[] _tipPolicies = new bool[TipPolicyCapacity];
        private int _tipDepth;
        private bool _tipLaneLive = true;

        public NotificationIntake(NotificationQueue queue, NotificationStockClaims<T> claims)
        {
            Queue = queue ?? throw new ArgumentNullException(nameof(queue));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
        }

        public NotificationQueue Queue { get; }
        public bool Owned { get; private set; }

        /// <summary>
        /// Original DisplayTip calls that found no observed CanTipDisplay answer to consume. Only
        /// grows: a rise means the observer is not in vanilla's call path, so the caller hands tips
        /// back to the stock panel.
        /// </summary>
        public int UnobservedTipCount { get; private set; }

        /// <summary>
        /// False while tips stay on the stock panel: OnTip queues nothing, and switching off drops
        /// the tip cards already queued so a tip never shows on both.
        /// </summary>
        public bool TipLaneLive
        {
            get => _tipLaneLive;
            set
            {
                _tipLaneLive = value;
                if (!value)
                    Queue.ClearLane(NotificationLane.Tip);
            }
        }

        public void SetOwnership(bool owned, T tipPanel, T globalPanel, T statusPanel)
        {
            bool lostOwnership = Owned && !owned;
            Owned = owned;
            _claims.Sync(owned, tipPanel, globalPanel, statusPanel);
            // Pending tip answers stay: each belongs to a DisplayTip still running, whose own
            // postfix consumes it (and, unowned, queues nothing).
            if (lostOwnership)
                Queue.Clear();
        }

        public void ObserveTipPolicy(bool accepted)
        {
            if (_tipDepth == TipPolicyCapacity)
            {
                Array.Copy(_tipPolicies, 1, _tipPolicies, 0, TipPolicyCapacity - 1);
                _tipDepth--;
            }
            _tipPolicies[_tipDepth++] = accepted;
        }

        public bool OnTip(string header, string body, bool isWarning, bool originalRan)
        {
            // A skipped original never reached CanTipDisplay: the answer on top, if any, belongs to
            // the DisplayTip this call is nested in.
            if (!originalRan)
                return false;
            if (_tipDepth == 0)
            {
                UnobservedTipCount++;
                return false;
            }

            bool accepted = _tipPolicies[--_tipDepth];
            if (!Owned || !TipLaneLive || !accepted)
                return false;

            Queue.Post(NotificationLane.Tip, isWarning ? NotificationTier.Warning : NotificationTier.Info, header, body);
            return true;
        }

        public bool OnGlobal(string text)
        {
            if (!Owned)
                return false;
            Queue.Post(NotificationLane.Global, NotificationTier.Global, null, text);
            return true;
        }

        public bool OnStatus(string text)
        {
            if (!Owned)
                return false;
            Queue.PostStatus(text);
            return true;
        }

        public void ResetSession()
        {
            Queue.Clear();
            _tipDepth = 0;
        }

        public void Shutdown()
        {
            Owned = false;
            _claims.ReleaseAll();
            ResetSession();
        }
    }
}
