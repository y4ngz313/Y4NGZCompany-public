namespace Y4NGZCore.Modules.Security
{
    /// <summary>
    /// What facility security could do on one moon if the crew landed there, as the
    /// publisher's local settings answer it (#1760). A route-level possibility, not the landed
    /// round's status: that is <see cref="IFacilitySecurityStatus"/>.
    ///
    /// <para>Every member reads safely on <c>default</c>: a struct's default value skips the
    /// constructor, so <see cref="RiskTier"/> reads <see cref="string.Empty"/>, the tier reads
    /// off and the chance reads zero.</para>
    /// </summary>
    public readonly struct MoonSecurity
    {
        private readonly string _riskTier;
        private readonly bool _enabledForTier;
        private readonly int _activationChancePercent;

        /// <summary>
        /// A moon's security answer. A null tier reads as empty; the chance is clamped to
        /// 0..100 and reads 0 when <paramref name="enabledForTier"/> is false.
        /// </summary>
        public MoonSecurity(string riskTier, bool enabledForTier, int activationChancePercent)
        {
            _riskTier = riskTier ?? string.Empty;
            _enabledForTier = enabledForTier;
            _activationChancePercent = !enabledForTier || activationChancePercent < 0
                ? 0
                : activationChancePercent > 100 ? 100 : activationChancePercent;
        }

        /// <summary>
        /// The moon's risk tier: <c>"D"</c>, <c>"C"</c>, <c>"B"</c>, <c>"A"</c> or <c>"S"</c>,
        /// or <c>"?"</c> when the publisher could not resolve a tier and its unknown-risk
        /// settings apply. Never null; empty on <c>default</c>.
        /// </summary>
        public string RiskTier => _riskTier ?? string.Empty;

        /// <summary>
        /// True when facility security can activate on this moon: the publisher's master switch
        /// and this tier's switch are both on.
        /// </summary>
        public bool EnabledForTier => _enabledForTier;

        /// <summary>
        /// The activation chance the landing roll uses for this tier, in whole percent (0..100).
        /// 0 when <see cref="EnabledForTier"/> is false.
        /// </summary>
        public int ActivationChancePercent => _activationChancePercent;
    }
}
