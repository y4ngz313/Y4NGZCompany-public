using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// What one reward or penalty effect of a contract risk tier does (#1702 D1).
    ///
    /// <para>The numeric values exist for the switch statements only and are never persisted:
    /// the stable identity, in config and anywhere else that outlives the process, is the
    /// string from <see cref="ContractEffectKinds.ToId"/>. An extra quota day is deliberately
    /// not a kind (deferred by D1).</para>
    /// </summary>
    public enum ContractEffectKind
    {
        /// <summary>
        /// A percentage of the current quota target. A reward lowers the target, a penalty
        /// raises it. Applied by the offering feature, never through the broker.
        /// </summary>
        QuotaPercent = 0,

        /// <summary>
        /// A flat number of credits off (reward) or onto (penalty) the quota target. Applied by
        /// the offering feature, never through the broker.
        /// </summary>
        QuotaFlat = 1,

        /// <summary>Group credits. Broker kind <see cref="QuotaRewardKinds.Credits"/>.</summary>
        Credits = 2,

        /// <summary>
        /// Items delivered with the next landing; needs a target item id. Broker kind
        /// <see cref="QuotaRewardKinds.NextLandingItem"/>.
        /// </summary>
        NextLandingItem = 3,

        /// <summary>
        /// A ship upgrade; needs a target upgrade name. Broker kind
        /// <see cref="QuotaRewardKinds.ShipUpgrade"/>.
        /// </summary>
        ShipUpgrade = 4,

        /// <summary>
        /// XP for every player, paid through Y4NGZUpgrades by the offering feature, never through
        /// the broker. A reward only.
        /// </summary>
        Xp = 5
    }

    /// <summary>
    /// The stable string ids of <see cref="ContractEffectKind"/> and the rules that hang off a
    /// kind.
    ///
    /// <para>The three broker-delivered ids are the <see cref="QuotaRewardKinds"/> ids
    /// themselves, so an effect id, a reward kind and the capability its provider registers
    /// under can never drift apart. Like every reward kind these ids reach config and save
    /// files: add a kind, never rename one.</para>
    /// </summary>
    public static class ContractEffectKinds
    {
        /// <summary>Id of <see cref="ContractEffectKind.QuotaPercent"/>.</summary>
        public const string QuotaPercent = "quota_percent";

        /// <summary>Id of <see cref="ContractEffectKind.QuotaFlat"/>.</summary>
        public const string QuotaFlat = "quota_flat";

        /// <summary>Id of <see cref="ContractEffectKind.Credits"/>; the broker's credits kind.</summary>
        public const string Credits = QuotaRewardKinds.Credits;

        /// <summary>
        /// Id of <see cref="ContractEffectKind.NextLandingItem"/>; the broker's next-landing-item
        /// kind.
        /// </summary>
        public const string NextLandingItem = QuotaRewardKinds.NextLandingItem;

        /// <summary>Id of <see cref="ContractEffectKind.ShipUpgrade"/>; the broker's ship-upgrade kind.</summary>
        public const string ShipUpgrade = QuotaRewardKinds.ShipUpgrade;

        /// <summary>Id of <see cref="ContractEffectKind.Xp"/>.</summary>
        public const string Xp = "xp";

        /// <summary>The stable id of <paramref name="kind"/>; empty for an undefined value.</summary>
        public static string ToId(ContractEffectKind kind)
        {
            switch (kind)
            {
                case ContractEffectKind.QuotaPercent: return QuotaPercent;
                case ContractEffectKind.QuotaFlat: return QuotaFlat;
                case ContractEffectKind.Credits: return Credits;
                case ContractEffectKind.NextLandingItem: return NextLandingItem;
                case ContractEffectKind.ShipUpgrade: return ShipUpgrade;
                case ContractEffectKind.Xp: return Xp;
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Parses a stable id, trimmed and case-insensitively. Only the six ids are accepted,
        /// never the enum member names or numbers. <paramref name="kind"/> is unspecified when
        /// this returns false.
        /// </summary>
        public static bool TryParse(string id, out ContractEffectKind kind)
        {
            string trimmed = id == null ? string.Empty : id.Trim();
            for (int value = (int)ContractEffectKind.QuotaPercent; value <= (int)ContractEffectKind.Xp; value++)
            {
                if (string.Equals(trimmed, ToId((ContractEffectKind)value), StringComparison.OrdinalIgnoreCase))
                {
                    kind = (ContractEffectKind)value;
                    return true;
                }
            }

            kind = default;
            return false;
        }

        /// <summary>
        /// True for <see cref="ContractEffectKind.QuotaPercent"/> and
        /// <see cref="ContractEffectKind.QuotaFlat"/>.
        ///
        /// <para>A quota effect changes the quota target, so the feature that offered the
        /// contract applies it to the target itself; it never goes through
        /// <see cref="QuotaRewardBroker"/> (see <see cref="TryGetRewardKind"/>). Per D2,
        /// Contracted's <c>[Quota] Enabled=false</c> suppresses exactly these two kinds and
        /// nothing else: credits, items, upgrades and XP are still paid. Honouring that gate is the
        /// applying feature's obligation (#1702 S2b), recorded with
        /// <see cref="ContractEffectReceipt.Suppressed"/>.</para>
        /// </summary>
        public static bool IsQuotaEffect(ContractEffectKind kind) =>
            kind == ContractEffectKind.QuotaPercent || kind == ContractEffectKind.QuotaFlat;

        /// <summary>
        /// Whether a penalty list may hold <paramref name="kind"/>: quota_percent, quota_flat and
        /// credits only, because nothing takes an item, an upgrade or XP away. Any other value, an
        /// undefined one included, is refused.
        /// </summary>
        internal static bool PenaltyAccepts(ContractEffectKind kind) =>
            kind == ContractEffectKind.QuotaPercent
            || kind == ContractEffectKind.QuotaFlat
            || kind == ContractEffectKind.Credits;

        /// <summary>
        /// The <see cref="QuotaRewardKinds"/> id a broker-delivered kind is offered under:
        /// credits, next-landing items and ship upgrades. False, with an empty
        /// <paramref name="rewardKind"/>, for the quota kinds, xp and an undefined value.
        /// </summary>
        public static bool TryGetRewardKind(ContractEffectKind kind, out string rewardKind)
        {
            switch (kind)
            {
                case ContractEffectKind.Credits:
                    rewardKind = QuotaRewardKinds.Credits;
                    return true;
                case ContractEffectKind.NextLandingItem:
                    rewardKind = QuotaRewardKinds.NextLandingItem;
                    return true;
                case ContractEffectKind.ShipUpgrade:
                    rewardKind = QuotaRewardKinds.ShipUpgrade;
                    return true;
                default:
                    rewardKind = string.Empty;
                    return false;
            }
        }

        /// <summary>
        /// True when an effect of <paramref name="kind"/> is meaningless without a target id:
        /// <see cref="ContractEffectKind.NextLandingItem"/> (which item) and
        /// <see cref="ContractEffectKind.ShipUpgrade"/> (which upgrade).
        /// </summary>
        public static bool RequiresTarget(ContractEffectKind kind) =>
            kind == ContractEffectKind.NextLandingItem || kind == ContractEffectKind.ShipUpgrade;
    }

    /// <summary>Whether a plan or receipt is a contract's reward or its penalty.</summary>
    public enum ContractEffectDirection
    {
        /// <summary>Paid when the contract succeeds.</summary>
        Reward = 0,

        /// <summary>Applied when the contract fails.</summary>
        Penalty = 1
    }

    /// <summary>
    /// One effect of a risk tier: a kind, a magnitude, and for the targeted kinds what it
    /// targets. Every string member is non-null, including on <c>default</c>.
    /// </summary>
    public readonly struct ContractEffect
    {
        private readonly string _targetId;
        private readonly string _targetLabel;

        /// <summary>What the effect does.</summary>
        public readonly ContractEffectKind Kind;

        /// <summary>
        /// Magnitude, in the kind's unit: percent, credits, item count, upgrade levels or XP. Never
        /// signed by intent — the sign comes from the <see cref="ContractEffectDirection"/> of
        /// the plan or receipt that carries the effect, and text renders the absolute value. A
        /// negative, zero or non-finite amount is kept as given and reads as
        /// <see cref="IsValid"/> false rather than being flipped or clamped.
        /// </summary>
        public readonly double Amount;

        /// <summary>
        /// The item id or upgrade name for a targeted kind; empty otherwise. Trimmed, original
        /// case kept.
        /// </summary>
        public string TargetId => _targetId ?? string.Empty;

        /// <summary>
        /// Display name of the target, falling back to <see cref="TargetId"/> when none was
        /// given. Never null.
        /// </summary>
        public string TargetLabel => string.IsNullOrEmpty(_targetLabel) ? TargetId : _targetLabel;

        /// <summary>An untargeted effect (quota, credits).</summary>
        public ContractEffect(ContractEffectKind kind, double amount)
            : this(kind, amount, string.Empty, string.Empty)
        {
        }

        /// <summary>
        /// An effect with a target. <paramref name="targetLabel"/> may be null or blank, in
        /// which case <see cref="TargetLabel"/> reads <see cref="TargetId"/>.
        /// </summary>
        public ContractEffect(ContractEffectKind kind, double amount, string targetId, string targetLabel)
        {
            Kind = kind;
            Amount = amount;
            _targetId = (targetId ?? string.Empty).Trim();
            _targetLabel = (targetLabel ?? string.Empty).Trim();
        }

        /// <summary>
        /// True when the effect can be applied: a defined kind, a finite amount above zero, and
        /// a non-blank <see cref="TargetId"/> when <see cref="ContractEffectKinds.RequiresTarget"/>.
        /// </summary>
        public bool IsValid =>
            ContractEffectKinds.ToId(Kind).Length > 0
            && !double.IsNaN(Amount)
            && !double.IsInfinity(Amount)
            && Amount > 0d
            && (!ContractEffectKinds.RequiresTarget(Kind) || TargetId.Length > 0);
    }

    /// <summary>
    /// Everything one risk tier does in one direction: an <b>ordered, stacking</b> list of
    /// effects (#1702 D1). Every effect applies, in list order; two effects of the same kind
    /// are both kept and both apply (two credit lines pay twice). Nothing is merged, sorted or
    /// de-duplicated.
    ///
    /// <para>The plan is a value the offering feature builds; Core holds no parser and no
    /// config. A per-contract override is not a separate shape: it is just another
    /// <see cref="ContractEffectPlan"/> the offering feature builds for that contract
    /// (#1702 S2b) and uses in place of the tier's.</para>
    ///
    /// <para>Effects are stored exactly as given. Validation is per effect
    /// (<see cref="ContractEffect.IsValid"/>) and is the applier's call, so an invalid entry
    /// can still be reported rather than vanishing.</para>
    /// </summary>
    public sealed class ContractEffectPlan
    {
        private static readonly ContractEffect[] NoEffects = new ContractEffect[0];

        private readonly ReadOnlyCollection<ContractEffect> _effects;

        /// <summary>
        /// A plan of <paramref name="effects"/> in the given order. The sequence is copied, so
        /// later changes to the caller's collection never reach the plan. Null reads as empty.
        /// </summary>
        public ContractEffectPlan(ContractEffectDirection direction, IEnumerable<ContractEffect> effects)
        {
            Direction = direction;
            ContractEffect[] copy = effects == null ? NoEffects : new List<ContractEffect>(effects).ToArray();
            _effects = Array.AsReadOnly(copy);
        }

        /// <summary>Convenience overload of the sequence constructor.</summary>
        public ContractEffectPlan(ContractEffectDirection direction, params ContractEffect[] effects)
            : this(direction, (IEnumerable<ContractEffect>)effects)
        {
        }

        /// <summary>Reward or penalty; signs every effect in <see cref="Effects"/>.</summary>
        public ContractEffectDirection Direction { get; }

        /// <summary>The effects in application order. Read-only.</summary>
        public IReadOnlyList<ContractEffect> Effects => _effects;

        /// <summary>True when the plan has no effects at all.</summary>
        public bool IsEmpty => _effects.Count == 0;

        /// <summary>A plan with no effects in <paramref name="direction"/>.</summary>
        public static ContractEffectPlan Empty(ContractEffectDirection direction) =>
            new ContractEffectPlan(direction, (IEnumerable<ContractEffect>)NoEffects);
    }

    /// <summary>What happened to one planned effect.</summary>
    public enum ContractEffectStatus
    {
        /// <summary>The effect landed; <see cref="ContractEffectReceipt.AppliedAmount"/> says how much.</summary>
        Applied = 0,

        /// <summary>
        /// Not paid, and <b>still owed</b> (#1702 D3): the broker answered
        /// <see cref="QuotaRewardResult.Deferred"/> or <see cref="QuotaRewardResult.NoHeadroom"/>,
        /// or the applier could not reach its target yet. The offering feature keeps it in its
        /// ledger and retries; it is never a final answer.
        /// </summary>
        Owed = 1,

        /// <summary>
        /// Deliberately not applied because a switch turned the kind off — Contracted's
        /// <c>[Quota] Enabled=false</c> for a quota effect (D2). Final, nothing owed.
        /// </summary>
        Suppressed = 2,

        /// <summary>
        /// Refused as unapplicable — an invalid effect, an unknown target. Final, nothing owed.
        /// </summary>
        Rejected = 3
    }

    /// <summary>
    /// The outcome of applying one <see cref="ContractEffect"/>.
    ///
    /// <para>Build it with the factories. <c>default</c> is not a receipt any factory returns:
    /// its status is <see cref="ContractEffectStatus.Applied"/> (the enum's zero) with a zero
    /// amount of a default effect.</para>
    /// </summary>
    public readonly struct ContractEffectReceipt
    {
        /// <summary>The effect as planned, whatever happened to it.</summary>
        public readonly ContractEffect Planned;

        /// <summary>The direction of the plan the effect came from.</summary>
        public readonly ContractEffectDirection Direction;

        /// <summary>What happened.</summary>
        public readonly ContractEffectStatus Status;

        /// <summary>How much landed; zero unless <see cref="Status"/> is Applied.</summary>
        public readonly double AppliedAmount;

        private ContractEffectReceipt(
            ContractEffect planned,
            ContractEffectDirection direction,
            ContractEffectStatus status,
            double appliedAmount)
        {
            Planned = planned;
            Direction = direction;
            Status = status;
            AppliedAmount = status == ContractEffectStatus.Applied ? appliedAmount : 0d;
        }

        /// <summary>True when <see cref="Status"/> is <see cref="ContractEffectStatus.Applied"/>.</summary>
        public bool IsApplied => Status == ContractEffectStatus.Applied;

        /// <summary>
        /// The effect landed, <paramref name="appliedAmount"/> of it (which may differ from the
        /// planned amount, e.g. a percentage applied as a rounded credit figure).
        /// </summary>
        public static ContractEffectReceipt Applied(
            ContractEffect effect, ContractEffectDirection direction, double appliedAmount) =>
            new ContractEffectReceipt(effect, direction, ContractEffectStatus.Applied, appliedAmount);

        /// <summary>Not paid and still owed. See <see cref="ContractEffectStatus.Owed"/>.</summary>
        public static ContractEffectReceipt Owed(ContractEffect effect, ContractEffectDirection direction) =>
            new ContractEffectReceipt(effect, direction, ContractEffectStatus.Owed, 0d);

        /// <summary>Switched off. See <see cref="ContractEffectStatus.Suppressed"/>.</summary>
        public static ContractEffectReceipt Suppressed(ContractEffect effect, ContractEffectDirection direction) =>
            new ContractEffectReceipt(effect, direction, ContractEffectStatus.Suppressed, 0d);

        /// <summary>Refused. See <see cref="ContractEffectStatus.Rejected"/>.</summary>
        public static ContractEffectReceipt Rejected(ContractEffect effect, ContractEffectDirection direction) =>
            new ContractEffectReceipt(effect, direction, ContractEffectStatus.Rejected, 0d);

        /// <summary>
        /// The receipt for a broker offer of <paramref name="effect"/>: Applied with the full
        /// planned amount when the offer consumed the action
        /// (<see cref="QuotaRewardOutcome.Consumes"/>, i.e. <see cref="QuotaRewardResult.Granted"/>),
        /// otherwise Owed — <see cref="QuotaRewardResult.Deferred"/> and
        /// <see cref="QuotaRewardResult.NoHeadroom"/> alike, and any future outcome the ledger
        /// rule does not consume.
        /// </summary>
        public static ContractEffectReceipt FromBrokerResult(
            ContractEffect effect, ContractEffectDirection direction, QuotaRewardResult result) =>
            QuotaRewardOutcome.Consumes(result)
                ? Applied(effect, direction, effect.Amount)
                : Owed(effect, direction);
    }

    /// <summary>
    /// The one deterministic text form of effects, plans and receipts, for the terminal and
    /// round-end summaries.
    ///
    /// <para>Culture-invariant (a German client renders <c>12.5</c>, never <c>12,5</c>), plain
    /// upper-case text with no colour or rich-text tags, and no feature enums: an upgrade or
    /// item is named by its label, or its id upper-cased, or <c>UPGRADE</c>/<c>ITEM</c> when
    /// both are blank. Amounts render as their absolute value — whole numbers without decimals,
    /// otherwise up to two (<c>0.##</c>) — and the direction supplies the sign.</para>
    /// </summary>
    public static class ContractEffectText
    {
        private const string Separator = ", ";

        /// <summary>
        /// One effect in <paramref name="direction"/>. Reward / penalty:
        /// <c>QUOTA -{n}%</c> / <c>QUOTA +{n}%</c>; <c>QUOTA -${n}</c> / <c>QUOTA +${n}</c>;
        /// <c>+${n} CREDITS</c> / <c>-${n} CREDITS</c>; <c>{n}x {LABEL} ON NEXT LANDING</c> /
        /// <c>LOSE {n}x {LABEL}</c>; <c>SHIP UPGRADE: {LABEL}</c> (with <c> x{n}</c> above one
        /// level) / <c>LOSE SHIP UPGRADE: {LABEL}</c>; <c>+{n} XP</c> / <c>-{n} XP</c>. Empty for an
        /// undefined kind.
        /// </summary>
        public static string Format(ContractEffect effect, ContractEffectDirection direction)
        {
            bool penalty = direction == ContractEffectDirection.Penalty;
            string n = FormatAmount(effect.Amount);
            switch (effect.Kind)
            {
                case ContractEffectKind.QuotaPercent:
                    return (penalty ? "QUOTA +" : "QUOTA -") + n + "%";
                case ContractEffectKind.QuotaFlat:
                    return (penalty ? "QUOTA +$" : "QUOTA -$") + n;
                case ContractEffectKind.Credits:
                    return (penalty ? "-$" : "+$") + n + " CREDITS";
                case ContractEffectKind.NextLandingItem:
                {
                    string label = Label(effect, "ITEM");
                    return penalty ? "LOSE " + n + "x " + label : n + "x " + label + " ON NEXT LANDING";
                }
                case ContractEffectKind.ShipUpgrade:
                {
                    string label = Label(effect, "UPGRADE");
                    if (penalty)
                        return "LOSE SHIP UPGRADE: " + label;

                    return Math.Abs(effect.Amount) > 1d
                        ? "SHIP UPGRADE: " + label + " x" + n
                        : "SHIP UPGRADE: " + label;
                }
                case ContractEffectKind.Xp:
                    return (penalty ? "-" : "+") + n + " XP";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Every effect of <paramref name="plan"/> in order, joined with <c>", "</c>. Empty for a
        /// null or empty plan; an effect of an undefined kind contributes nothing.
        /// </summary>
        public static string Format(ContractEffectPlan plan)
        {
            if (plan == null || plan.IsEmpty)
                return string.Empty;

            var text = new StringBuilder();
            IReadOnlyList<ContractEffect> effects = plan.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                string line = Format(effects[i], plan.Direction);
                if (line.Length == 0)
                    continue;

                if (text.Length > 0)
                    text.Append(Separator);
                text.Append(line);
            }

            return text.ToString();
        }

        /// <summary>
        /// One receipt: Applied renders the effect at <see cref="ContractEffectReceipt.AppliedAmount"/>;
        /// Owed, Suppressed and Rejected render the planned effect followed by <c> (OWED)</c>,
        /// <c> (DISABLED)</c> or <c> (REFUSED)</c>.
        /// </summary>
        public static string Format(ContractEffectReceipt receipt)
        {
            ContractEffect planned = receipt.Planned;
            if (receipt.Status == ContractEffectStatus.Applied)
            {
                var applied = new ContractEffect(
                    planned.Kind, receipt.AppliedAmount, planned.TargetId, planned.TargetLabel);
                return Format(applied, receipt.Direction);
            }

            string text = Format(planned, receipt.Direction);
            if (text.Length == 0)
                return string.Empty;

            switch (receipt.Status)
            {
                case ContractEffectStatus.Owed: return text + " (OWED)";
                case ContractEffectStatus.Suppressed: return text + " (DISABLED)";
                case ContractEffectStatus.Rejected: return text + " (REFUSED)";
                default: return text;
            }
        }

        private static string FormatAmount(double amount) =>
            Math.Abs(amount).ToString("0.##", CultureInfo.InvariantCulture);

        private static string Label(ContractEffect effect, string fallback)
        {
            string label = effect.TargetLabel;
            return label.Length == 0 ? fallback : label.ToUpperInvariant();
        }
    }
}
