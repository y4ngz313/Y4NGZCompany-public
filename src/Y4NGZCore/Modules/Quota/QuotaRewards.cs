using System;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The stable reward-kind IDs that cross an assembly boundary.
    ///
    /// A reward kind names *what is being paid out*, never who pays it. It is lower-case
    /// snake_case, it is embedded in persisted ledger action IDs (see
    /// <see cref="QuotaRewardGrant.ActionId"/>), and it derives the capability a provider
    /// registers under via <see cref="ModuleCapabilities.ForRewardKind"/>. Because the ID
    /// reaches a save file, renaming one orphans every ledger entry that already used it: add a
    /// new kind instead.
    ///
    /// The set is open. A feature assembly may define and provide its own kind without any
    /// Y4NGZCore change. Five are defined here: <see cref="Credits"/>, <see cref="Tokens"/> and
    /// <see cref="ShipFuel"/> are the kinds the shipped quota milestone configuration pays, and
    /// <see cref="ShipUpgrade"/> and <see cref="NextLandingItem"/> are the two broker-delivered
    /// contract-effect kinds (#1702). Those two name <em>which</em> upgrade or item through
    /// <see cref="QuotaRewardGrant.TargetId"/>; the first three carry no target.
    /// </summary>
    public static class QuotaRewardKinds
    {
        /// <summary>
        /// Group credits added to the terminal purse. Amount is a whole number of credits.
        /// </summary>
        public const string Credits = "credits";

        /// <summary>
        /// Per-player upgrade tokens, granted once per eligible player by the separately
        /// shipped Y4NGZUpgrades mod. Amount is tokens <em>per player</em>, not a crew total —
        /// the provider fans it out and de-duplicates per player save.
        /// </summary>
        public const string Tokens = "tokens";

        /// <summary>
        /// Ship fuel added to the tank. Amount is fractional. Kept as <c>ship_fuel</c> rather
        /// than <c>fuel</c> so a future facility-generator fuel never collides with it.
        /// </summary>
        public const string ShipFuel = "ship_fuel";

        /// <summary>
        /// One ship upgrade, granted through the ship's own refit path without charging credits.
        /// Amount is the number of levels to grant (normally 1).
        /// <see cref="QuotaRewardGrant.TargetId"/> is the upgrade's stable enum name, matched
        /// case-insensitively by the provider; a blank target cannot be paid.
        /// </summary>
        public const string ShipUpgrade = "ship_upgrade";

        /// <summary>
        /// Items delivered with the next landing. Amount is the quantity.
        /// <see cref="QuotaRewardGrant.TargetId"/> is the item id; a blank target cannot be paid.
        /// </summary>
        public const string NextLandingItem = "next_landing_item";
    }

    /// <summary>
    /// What a provider did with one offered reward.
    ///
    /// <para><b>Exactly one outcome consumes the ledger action:
    /// <see cref="Granted"/>.</b> Both other outcomes leave the action owed and retry-eligible.
    /// They differ only in the cause they report, which is a diagnostic distinction, never a
    /// ledger one — a consumer that branches its ledger write on
    /// <see cref="NoHeadroom"/> versus <see cref="Deferred"/> is wrong.</para>
    ///
    /// <para>That rule is the whole point of the contract. "The provider answered, so the
    /// milestone is spent even though nothing was paid" is the exact bug this layer exists to
    /// make unrepresentable: a fuel milestone that landed on a full tank used to be recorded as
    /// consumed and the fuel was never granted at all.</para>
    /// </summary>
    public enum QuotaRewardResult
    {
        /// <summary>
        /// A provider exists and paid the full amount. <b>Ledger: consumed.</b> The only
        /// outcome that consumes. The action is never offered again for this save.
        /// </summary>
        Granted = 0,

        /// <summary>
        /// A provider exists and answered, but the target could take none of the amount — a full
        /// fuel tank, a capped purse. Nothing was paid, so <b>nothing is owed any less</b>.
        ///
        /// <b>Ledger: recorded UNCONSUMED, exactly as <see cref="Deferred"/>.</b> The action
        /// stays pending and is retried until it comes back <see cref="Granted"/> — when the
        /// crew burns fuel, when the purse is spent down, on the next retry pass. Recording it
        /// as consumed would silently delete a reward the crew earned and never received.
        ///
        /// <para>It is a separate value from <see cref="Deferred"/> only so a log line can say
        /// <em>why</em> the action is still owed: the system is present and working, the target
        /// is simply full. Treat the two identically everywhere else.</para>
        /// </summary>
        NoHeadroom = 1,

        /// <summary>
        /// Nobody answered. Either no provider is registered for the kind (the feature assembly
        /// or companion mod is not installed, or has not booted yet), or the registered provider
        /// declined to answer right now — a fuel provider whose fuel system is switched off is
        /// the shipped example.
        ///
        /// <b>Ledger: recorded UNCONSUMED, in the deferred state.</b> The action stays pending
        /// and is re-offered when a provider for its kind registers
        /// (<see cref="QuotaRewardBroker.RewardProviderAvailable"/>), so enabling the system
        /// later still pays out the milestones already passed.
        /// </summary>
        Deferred = 2
    }

    /// <summary>
    /// One reward offered to a provider. Neutral by construction: no milestone type, no config
    /// entry, no feature enum — a stable kind ID, a stable action ID, a number, and for the
    /// targeted kinds (<see cref="QuotaRewardKinds.ShipUpgrade"/>,
    /// <see cref="QuotaRewardKinds.NextLandingItem"/>) a target ID string.
    /// </summary>
    public readonly struct QuotaRewardGrant
    {
        private readonly string _rewardKind;
        private readonly string _actionId;
        private readonly string _targetId;

        /// <summary>
        /// Stable reward kind, e.g. <see cref="QuotaRewardKinds.Credits"/>. Normalized on
        /// construction (trimmed, lower-cased) so a config-sourced kind cannot miss by case.
        /// </summary>
        public string RewardKind => _rewardKind ?? string.Empty;

        /// <summary>
        /// Stable, save-persisted identity of this exact payout, unique per save. The shipped
        /// shape is <c>q{quota}:{kind}</c> — for example <c>q3:tokens</c>. Providers must treat
        /// a repeated action ID as idempotent: the offering ledger re-offers deferred actions,
        /// and replays them for late joiners. The action ID alone is the identity:
        /// <see cref="TargetId"/> and <see cref="Amount"/> describe what it pays, never which
        /// payout it is.
        /// </summary>
        public string ActionId => _actionId ?? string.Empty;

        /// <summary>
        /// What a targeted kind pays: the upgrade's enum name for
        /// <see cref="QuotaRewardKinds.ShipUpgrade"/>, the item id for
        /// <see cref="QuotaRewardKinds.NextLandingItem"/>. Never null; trimmed on construction,
        /// original case kept (the provider decides how to match it). Empty for the untargeted
        /// kinds and for every grant built with the four- or five-argument constructor.
        /// <see cref="IsPayable"/> does not inspect it: a provider for a targeted kind answers a
        /// blank or unknown target itself.
        /// </summary>
        public string TargetId => _targetId ?? string.Empty;

        /// <summary>The completed-quota count that earned this reward. Informational.</summary>
        public readonly int Quota;

        /// <summary>
        /// How much to pay. Fractional so one struct serves whole-number kinds (credits,
        /// tokens) and fractional ones (ship fuel) without a second DTO. A provider for a
        /// whole-number kind rounds toward zero.
        /// </summary>
        public readonly double Amount;

        /// <summary>
        /// True when this offer re-delivers something the ledger has already recorded — a
        /// deferred action being retried, or a milestone replayed for a player who joined after
        /// it landed. Providers must make replays idempotent; older providers that ignore the
        /// field simply pay again, which is why the field is advisory and de-duplication is the
        /// provider's own responsibility.
        /// </summary>
        public readonly bool IsReplay;

        public QuotaRewardGrant(string rewardKind, string actionId, int quota, double amount)
            : this(rewardKind, actionId, quota, amount, false)
        {
        }

        public QuotaRewardGrant(string rewardKind, string actionId, int quota, double amount, bool isReplay)
            : this(rewardKind, actionId, quota, amount, isReplay, string.Empty)
        {
        }

        public QuotaRewardGrant(
            string rewardKind,
            string actionId,
            int quota,
            double amount,
            bool isReplay,
            string targetId)
        {
            _rewardKind = ModuleCapabilityRegistry.Normalize(rewardKind);
            _actionId = (actionId ?? string.Empty).Trim();
            _targetId = (targetId ?? string.Empty).Trim();
            Quota = quota;
            Amount = amount;
            IsReplay = isReplay;
        }

        /// <summary>
        /// False for an offer that can never be honoured — a blank kind, a blank action ID, or a
        /// non-positive amount. <see cref="QuotaRewardBroker.Offer"/> rejects these outright
        /// rather than deferring them forever.
        /// </summary>
        public bool IsPayable =>
            RewardKind.Length > 0 && ActionId.Length > 0 && Amount > 0d && !double.IsNaN(Amount);

        /// <summary>
        /// This offer with <see cref="IsReplay"/> set, for a deferred retry. Every other field,
        /// <see cref="TargetId"/> included, is kept.
        /// </summary>
        public QuotaRewardGrant AsReplay() =>
            new QuotaRewardGrant(RewardKind, ActionId, Quota, Amount, true, TargetId);
    }

    /// <summary>
    /// The one place the ledger rule is written as code rather than prose.
    ///
    /// The offering ledger must decide "consumed or still owed?" from a
    /// <see cref="QuotaRewardResult"/>, and getting that wrong in either direction loses a
    /// reward or pays one twice. Call <see cref="Consumes"/> instead of comparing the enum, so
    /// a future outcome value cannot quietly default to the wrong side of the rule at one call
    /// site out of five.
    /// </summary>
    public static class QuotaRewardOutcome
    {
        /// <summary>
        /// True only for <see cref="QuotaRewardResult.Granted"/> — the sole outcome that
        /// consumes a ledger action.
        /// </summary>
        public static bool Consumes(QuotaRewardResult result) => result == QuotaRewardResult.Granted;

        /// <summary>
        /// True when the action is still owed and must be retried:
        /// <see cref="QuotaRewardResult.NoHeadroom"/> and
        /// <see cref="QuotaRewardResult.Deferred"/> alike. Exactly the inverse of
        /// <see cref="Consumes"/>, stated positively because that is how the ledger reads it.
        /// </summary>
        public static bool IsRetryEligible(QuotaRewardResult result) => !Consumes(result);
    }

    /// <summary>
    /// Implemented by whichever assembly can actually pay one reward kind, and registered under
    /// <see cref="ModuleCapabilities.ForRewardKind"/>. The offering side never names the
    /// implementer.
    ///
    /// <para><b>Absent provider:</b> <see cref="QuotaRewardBroker.Offer"/> returns
    /// <see cref="QuotaRewardResult.Deferred"/>, the offering ledger keeps the action pending,
    /// and the grant is retried when a provider for the kind registers. Nothing is lost and
    /// nothing is paid twice.</para>
    /// </summary>
    public interface IQuotaRewardProvider
    {
        /// <summary>
        /// The single kind this provider pays, e.g. <see cref="QuotaRewardKinds.ShipFuel"/>.
        /// A provider that could pay two kinds registers twice.
        /// </summary>
        string RewardKind { get; }

        /// <summary>
        /// Pays <paramref name="grant"/>.
        ///
        /// <para>Return <see cref="QuotaRewardResult.Granted"/> <b>only when the amount actually
        /// landed</b> — that return, and only that return, tells the offering ledger it may
        /// stop owing this action.</para>
        ///
        /// <para>Return <see cref="QuotaRewardResult.NoHeadroom"/> when this provider is the
        /// right owner but the target could take none of it (a full tank, a capped purse), and
        /// <see cref="QuotaRewardResult.Deferred"/> when the provider exists but is not in a
        /// position to answer at all — its system is disabled, or the runtime object it pays
        /// into does not exist yet. <b>Both leave the action owed and both will be offered
        /// again</b>, so a provider must never return either as a way of dismissing a grant it
        /// does not want to honour: the offer will simply come back.</para>
        ///
        /// <para>Implementations must be idempotent per
        /// <see cref="QuotaRewardGrant.ActionId"/>. Retries are the normal path, not the
        /// exceptional one. The key is the action ID alone; a re-offer of a paid action with a
        /// different <see cref="QuotaRewardGrant.TargetId"/> or amount is still the same payout.
        /// A provider with no save of its own (credits, ship upgrades) de-duplicates per host
        /// session — it remembers the action IDs it answered Granted, and forgets them on a new
        /// host session and on a run reset — because the offering feature's persisted ledger is
        /// what stops a consumed action being offered again in a later session.</para>
        ///
        /// <para>A throwing provider is treated as <see cref="QuotaRewardResult.Deferred"/> by
        /// <see cref="QuotaRewardBroker.Offer"/>, so an exception can never silently burn a
        /// milestone payout.</para>
        /// </summary>
        QuotaRewardResult TryGrant(QuotaRewardGrant grant);
    }

    /// <summary>
    /// The offering side of the reward contract: a thin, feature-neutral facade over
    /// <see cref="ModuleCapabilityRegistry"/> that turns a <see cref="QuotaRewardGrant"/> into a
    /// <see cref="QuotaRewardResult"/> without the caller knowing whether any provider exists.
    ///
    /// <para>The broker holds <b>no ledger</b> — deciding which actions have been consumed,
    /// persisting them, and replaying the owed ones is the offering feature's job, because that
    /// is where the save file and the milestone configuration live. All the broker owns is the
    /// lookup and the "a provider just appeared" signal.</para>
    ///
    /// <para>The ledger rule the offering feature must apply is
    /// <see cref="QuotaRewardOutcome.Consumes"/>: consume on
    /// <see cref="QuotaRewardResult.Granted"/> and on nothing else.</para>
    /// </summary>
    public static class QuotaRewardBroker
    {
        /// <summary>
        /// Raised with a reward kind when a provider for it registers. The offering ledger
        /// subscribes and re-offers every action it is holding in the deferred state for that
        /// kind (as a replay). Handlers are isolated by
        /// <see cref="ModuleCapabilityRegistry"/>'s own event dispatch.
        /// </summary>
        public static event Action<string> RewardProviderAvailable;

        /// <summary>
        /// Attaching the registry bridge in the static constructor is what lets
        /// <see cref="RewardProviderAvailable"/> stay a plain field-like event: merely touching
        /// this class — including subscribing to that event — runs this, so there is no
        /// initialization order in which a subscriber can attach before the bridge does.
        /// </summary>
        static QuotaRewardBroker()
        {
            EnsureBridged();
        }

        /// <summary>
        /// Publishes <paramref name="provider"/> under
        /// <see cref="ModuleCapabilities.ForRewardKind"/> for its own
        /// <see cref="IQuotaRewardProvider.RewardKind"/>. Returns false for a null provider or a
        /// blank kind.
        /// </summary>
        public static bool RegisterProvider(IQuotaRewardProvider provider)
        {
            if (provider == null)
                return false;

            EnsureBridged();
            return ModuleCapabilityRegistry.Register(
                ModuleCapabilities.ForRewardKind(provider.RewardKind), provider);
        }

        /// <summary>
        /// Removes <paramref name="provider"/>, and only that instance. Returns false when a
        /// different provider has since replaced it.
        /// </summary>
        public static bool UnregisterProvider(IQuotaRewardProvider provider)
        {
            if (provider == null)
                return false;

            return ModuleCapabilityRegistry.Unregister(
                ModuleCapabilities.ForRewardKind(provider.RewardKind), provider);
        }

        /// <summary>True when a provider is registered for <paramref name="rewardKind"/>.</summary>
        public static bool IsProviderAvailable(string rewardKind) =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.ForRewardKind(rewardKind));

        /// <summary>
        /// Offers <paramref name="grant"/> to the provider for its kind.
        ///
        /// <para>Returns <see cref="QuotaRewardResult.Deferred"/> when no provider is registered,
        /// when the provider declines, and when the provider throws. Returns
        /// <see cref="QuotaRewardResult.Deferred"/> for an unpayable grant as well — a blank
        /// kind or action ID, or a non-positive amount — because an offer nobody could ever
        /// honour must not be recorded as consumed either.</para>
        ///
        /// <para><b>The caller consumes the ledger action only when this returns
        /// <see cref="QuotaRewardResult.Granted"/>.</b> Every other return, including
        /// <see cref="QuotaRewardResult.NoHeadroom"/>, leaves the action owed and retry-eligible
        /// — test it with <see cref="QuotaRewardOutcome.Consumes"/> rather than comparing the
        /// enum at the call site.</para>
        /// </summary>
        public static QuotaRewardResult Offer(QuotaRewardGrant grant)
        {
            if (!grant.IsPayable)
                return QuotaRewardResult.Deferred;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ForRewardKind(grant.RewardKind),
                    out IQuotaRewardProvider provider))
            {
                return QuotaRewardResult.Deferred;
            }

            try
            {
                return provider.TryGrant(grant);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.Warn(
                    $"[QuotaRewards] Provider for '{grant.RewardKind}' threw on action " +
                    $"'{grant.ActionId}': {ex.GetType().Name}: {ex.Message}. Treating the grant " +
                    "as deferred so it stays pending.");
                return QuotaRewardResult.Deferred;
            }
        }

        /// <summary>
        /// Attaches the bridge from <see cref="ModuleCapabilityRegistry.CapabilityRegistered"/>
        /// to <see cref="RewardProviderAvailable"/>, filtering out everything that is not a
        /// reward capability.
        ///
        /// <para>Detach-then-attach rather than a boolean latch: that is idempotent from
        /// <em>any</em> starting state, including after
        /// <see cref="ModuleCapabilityRegistry.ResetForTests"/> has cleared the registry's
        /// events out from under it. A latch would believe it was still attached and the bridge
        /// would stay silently broken for the rest of the run — the same class of bug as the
        /// stale named-message latch. Removing a delegate that is not subscribed is a documented
        /// no-op, so this is safe to call as often as we like.</para>
        /// </summary>
        private static void EnsureBridged()
        {
            ModuleCapabilityRegistry.CapabilityRegistered -= OnCapabilityRegistered;
            ModuleCapabilityRegistry.CapabilityRegistered += OnCapabilityRegistered;
        }

        /// <summary>
        /// Detaches every <see cref="RewardProviderAvailable"/> subscriber and re-attaches the
        /// registry bridge. For off-engine regression harnesses; safe to call before or after
        /// <see cref="ModuleCapabilityRegistry.ResetForTests"/>, because
        /// <see cref="EnsureBridged"/> is idempotent from any state.
        /// </summary>
        public static void ResetForTests()
        {
            RewardProviderAvailable = null;
            EnsureBridged();
        }

        private static void OnCapabilityRegistered(string capability)
        {
            string kind = ModuleCapabilities.RewardKindOf(capability);
            if (kind.Length == 0)
                return;

            Action<string> handlers = RewardProviderAvailable;
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<string>)handler)(kind);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        $"[QuotaRewards] Deferred-replay handler for '{kind}' failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
