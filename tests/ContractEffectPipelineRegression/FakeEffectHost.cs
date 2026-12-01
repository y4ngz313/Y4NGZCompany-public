using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractEffectPipelineRegression
{
    /// <summary>
    /// A scripted <see cref="IContractEffectHost"/>: a quota target, a credit purse that may have
    /// no terminal, a reward broker answered by <see cref="OfferResult"/>, a store, a dropship and a
    /// reward XP payer answered by <see cref="RewardXpPayer"/>. Every call is recorded, and
    /// <see cref="Touches"/> counts all of them.
    /// </summary>
    internal sealed class FakeEffectHost : IContractEffectHost
    {
        internal int Quota = 1000;
        internal int Fulfilled = 2;
        internal int Credits = 100;
        internal bool HasTerminal = true;
        internal bool StoreReady = true;
        internal readonly HashSet<string> Providers =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { QuotaRewardKinds.Credits, QuotaRewardKinds.ShipUpgrade };
        internal Func<QuotaRewardGrant, QuotaRewardResult> OfferResult = _ => QuotaRewardResult.Granted;
        internal readonly Dictionary<string, KeyValuePair<int, string>> Store =
            new Dictionary<string, KeyValuePair<int, string>>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<int> QueueFailIndexes = new HashSet<int>();
        internal Func<string, int, bool> RewardXpPayer = (_, _) => true;

        internal readonly List<QuotaRewardGrant> Offers = new List<QuotaRewardGrant>();
        internal readonly List<int> QuotaSets = new List<int>();
        internal readonly List<int> Debits = new List<int>();
        internal readonly List<string> Lookups = new List<string>();
        internal readonly List<KeyValuePair<int, int>> Queued = new List<KeyValuePair<int, int>>();
        internal readonly List<KeyValuePair<string, int>> XpAwards = new List<KeyValuePair<string, int>>();
        internal int ProviderChecks;
        internal int Touches;

        public int QuotaTarget
        {
            get
            {
                Touches++;
                return Quota;
            }
        }

        public int QuotasFulfilled
        {
            get
            {
                Touches++;
                return Fulfilled;
            }
        }

        /// <summary>The shipped clamp: <c>QuotaOverhaulRules.ClampQuotaTarget</c> floors at 1, caps at 1e9.</summary>
        public int ClampQuotaTarget(int value, string reason)
        {
            Touches++;
            return Math.Min(1000000000, Math.Max(1, value));
        }

        public void SetQuotaTarget(int value)
        {
            Touches++;
            QuotaSets.Add(value);
            Quota = value;
        }

        public bool TryDebitCredits(int amount, out int taken)
        {
            Touches++;
            Debits.Add(amount);
            taken = 0;
            if (!HasTerminal)
                return false;

            taken = Math.Min(amount, Math.Max(0, Credits));
            Credits -= taken;
            return true;
        }

        public bool IsRewardProviderAvailable(string rewardKind)
        {
            Touches++;
            ProviderChecks++;
            return Providers.Contains(rewardKind);
        }

        public QuotaRewardResult OfferReward(QuotaRewardGrant grant)
        {
            Touches++;
            Offers.Add(grant);
            return OfferResult(grant);
        }

        public ContractItemLookup LookupItem(string targetId, out int itemIndex, out string label)
        {
            Touches++;
            Lookups.Add(targetId);
            itemIndex = -1;
            label = string.Empty;
            if (!StoreReady)
                return ContractItemLookup.NotReady;
            if (!Store.TryGetValue(targetId ?? string.Empty, out KeyValuePair<int, string> item))
                return ContractItemLookup.Unknown;

            itemIndex = item.Key;
            label = item.Value;
            return ContractItemLookup.Known;
        }

        public bool TryQueueDropshipItem(int itemIndex, int quantity)
        {
            Touches++;
            if (QueueFailIndexes.Contains(itemIndex))
                return false;

            Queued.Add(new KeyValuePair<int, int>(itemIndex, quantity));
            return true;
        }

        public bool AwardRewardXp(string actionId, int amount)
        {
            Touches++;
            if (!RewardXpPayer(actionId, amount))
                return false;

            XpAwards.Add(new KeyValuePair<string, int>(actionId, amount));
            return true;
        }

        internal int OffersFor(string actionId)
        {
            int count = 0;
            foreach (QuotaRewardGrant grant in Offers)
            {
                if (grant.ActionId == actionId)
                    count++;
            }

            return count;
        }
    }
}
