using System;
using System.Collections.Generic;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>Places an owed item in the ship; false carries the reason through <paramref name="reason"/>.</summary>
    internal delegate bool SpawnInShipHandler(string name, int count, out string reason);

    /// <summary>
    /// Keeps item rewards owed until the host can deliver them on a landing.
    /// Runtime probes are injected; paid action IDs belong to one host session.
    /// </summary>
    internal sealed class NextLandingItemRewardProvider : IQuotaRewardProvider
    {
        private readonly Func<bool> _isHost;
        private readonly Func<bool> _isShipLanded;
        private readonly Func<string, bool> _itemExists;
        private readonly SpawnInShipHandler _spawnInShip;
        private readonly Func<int> _sessionGeneration;
        private readonly Action<string> _warn;
        private readonly HashSet<string> _grantedActions = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _invalidActions = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _missingItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _generation;

        internal NextLandingItemRewardProvider(
            Func<bool> isHost,
            Func<bool> isShipLanded,
            Func<string, bool> itemExists,
            SpawnInShipHandler spawnInShip,
            Func<int> sessionGeneration,
            Action<string> warn)
        {
            _isHost = isHost ?? throw new ArgumentNullException(nameof(isHost));
            _isShipLanded = isShipLanded ?? throw new ArgumentNullException(nameof(isShipLanded));
            _itemExists = itemExists ?? throw new ArgumentNullException(nameof(itemExists));
            _spawnInShip = spawnInShip ?? throw new ArgumentNullException(nameof(spawnInShip));
            _sessionGeneration = sessionGeneration ?? throw new ArgumentNullException(nameof(sessionGeneration));
            _warn = warn ?? throw new ArgumentNullException(nameof(warn));
        }

        public string RewardKind => QuotaRewardKinds.NextLandingItem;

        public QuotaRewardResult TryGrant(QuotaRewardGrant grant)
        {
            try
            {
                if (!grant.IsPayable || string.IsNullOrWhiteSpace(grant.TargetId))
                {
                    if (_invalidActions.Add(grant.ActionId))
                        Warn($"next_landing_item: action '{grant.ActionId}' is not payable or names no item; the reward stays owed");
                    return QuotaRewardResult.Deferred;
                }

                int count = (int)Math.Truncate(grant.Amount);
                if (count < 1)
                    return QuotaRewardResult.Deferred;
                if (!_isHost())
                    return QuotaRewardResult.Deferred;

                int generation = _sessionGeneration();
                if (generation != _generation)
                {
                    _grantedActions.Clear();
                    _generation = generation;
                }
                if (_grantedActions.Contains(grant.ActionId))
                    return QuotaRewardResult.Granted;

                if (!_itemExists(grant.TargetId))
                {
                    if (_missingItems.Add(grant.TargetId))
                        Warn($"next_landing_item: no item named '{grant.TargetId}' in the item list; the reward stays owed");
                    return QuotaRewardResult.Deferred;
                }
                if (!_isShipLanded())
                    return QuotaRewardResult.Deferred;

                if (_spawnInShip(grant.TargetId, count, out string reason))
                {
                    _grantedActions.Add(grant.ActionId);
                    return QuotaRewardResult.Granted;
                }
                reason = reason ?? "no reason reported";
                // The text before ": " is a bounded code; an exception message after it can differ per retry.
                int detail = reason.IndexOf(": ", StringComparison.Ordinal);
                string reasonCode = detail < 0 ? reason : reason.Substring(0, detail);
                if (LogGate.Once("Y4NGZCore.Rewards.spawn." + grant.ActionId + "." + reasonCode))
                    Warn($"next_landing_item: could not spawn '{grant.TargetId}' for action '{grant.ActionId}': {reason}; the reward stays owed and is retried while the ship is landed; check the ship's floor and the item's spawn setup");
            }
            catch (Exception ex)
            {
                Warn($"next_landing_item: action '{grant.ActionId}' failed: {ex.GetType().Name}: {ex.Message}; the reward stays owed");
            }
            return QuotaRewardResult.Deferred;
        }

        private void Warn(string message)
        {
            try
            {
                _warn(message);
            }
            catch (Exception)
            {
                // #1741: A diagnostic sink cannot turn an owed reward into a throwing provider.
            }
        }
    }
}
