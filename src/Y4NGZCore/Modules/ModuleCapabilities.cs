using System;

namespace Y4NGZCore.Modules
{
    /// <summary>
    /// The stable string IDs under which a feature assembly publishes a service into
    /// <see cref="ModuleCapabilityRegistry"/>.
    ///
    /// These are *wire-stable identifiers*, not display names. They are compared
    /// case-insensitively after trimming (see <see cref="ModuleCapabilityRegistry.Normalize"/>),
    /// they appear in logs and diagnostics, and companion repositories may hold copies of the
    /// literal strings. Renaming one is a compatibility break: add a new ID instead.
    ///
    /// A capability being *declared* here says nothing about whether it is *registered* at
    /// runtime — Y4NGZCore ships without knowing which feature assemblies are installed, and
    /// every consumer must handle the absent case. The documented default for each capability
    /// is repeated on the interface that capability vends.
    /// </summary>
    public static class ModuleCapabilities
    {
        /// <summary>
        /// Replicated facility security (LethalCCTV). Vends <see cref="Security.IFacilitySecurityStatus"/>.
        /// <b>Absent:</b> unknown; no security line is shown.
        /// </summary>
        public const string FacilitySecurity = "y4ngz.facility.security";

        /// <summary>
        /// Per-moon facility security from the publisher's local settings (LethalCCTV).
        /// Vends <see cref="Security.IMoonSecurityDirectory"/>.
        /// <b>Absent:</b> nothing is known; no MOONS security line is shown, never read as NONE.
        /// </summary>
        public const string MoonSecurityDirectory = "y4ngz.facility.security_directory";

        /// <summary>
        /// Per-moon objective assignments as the terminal presents them (Contracted /
        /// <c>Y4NGZCompany.dll</c>). Vends
        /// <see cref="Objectives.IMoonAssignmentDirectory"/>.
        /// <b>Absent:</b> no moon has an assignment; the terminal shows each moon's vanilla
        /// presentation.
        /// </summary>
        public const string MoonAssignments = "y4ngz.objectives.assignments";

        /// <summary>
        /// Quota-milestone unlock gating (Monitor Takeover / <c>Y4NGZMonitorTakeover.dll</c>).
        /// Vends <see cref="Quota.IQuotaUnlockGate"/>.
        /// <b>Absent: everything is unlocked</b> — a profile with no progression system must not
        /// hide content nobody can earn. See the interface.
        /// </summary>
        public const string QuotaUnlocks = "y4ngz.quota.unlocks";

        /// <summary>
        /// Whether the quota reward screen is presented as a typed ceremony (Monitor Takeover /
        /// <c>Y4NGZMonitorTakeover.dll</c>). Vends
        /// <see cref="Quota.IQuotaPresentationPolicy"/>.
        /// <b>Absent:</b> false — no milestone owner, no ceremony.
        /// </summary>
        public const string QuotaPresentationPolicy = "y4ngz.quota.presentation_policy";

        /// <summary>
        /// Unlocks that land on a quota but come from outside the milestone configuration —
        /// the terminal's own constellation rules (Ship Systems /
        /// <c>Y4NGZShipSystems.dll</c>). Vends
        /// <see cref="Quota.IExternalQuotaUnlockSource"/>.
        /// <b>Absent:</b> an empty list; the reward screen shows the milestone unlocks alone.
        /// </summary>
        public const string ExternalQuotaUnlocks = "y4ngz.quota.external_unlocks";

        /// <summary>
        /// The ship's power-emergency state (Ship Systems / <c>Y4NGZShipSystems.dll</c>). Vends
        /// <see cref="ShipSystems.IShipPowerStatusProvider"/>.
        /// <b>Absent:</b> no emergency — every flag false, the recovery text empty.
        /// </summary>
        public const string ShipPowerStatus = "y4ngz.shipsystems.power";

        /// <summary>
        /// Direction of an escalation AI toward the ship battery (Ship Systems /
        /// <c>Y4NGZShipSystems.dll</c>). Vends
        /// <see cref="ShipSystems.IBatterySabotageCoordinator"/>.
        /// <b>Absent:</b> no target exists, and a held interrupt is released.
        /// </summary>
        public const string BatterySabotage = "y4ngz.shipsystems.battery_sabotage";

        /// <summary>
        /// The receiving end of a full-wall monitor takeover. Core's own scope holder
        /// (<see cref="ShipSystems.ShipPresentationScopes"/>) coordinates shared presentation
        /// state independently of Ship Systems' optional visuals. Vends
        /// <see cref="ShipSystems.IExternalMonitorTakeoverSink"/>.
        /// <b>Absent:</b> every call is a silent no-op; the takeover paints the vanilla screens
        /// directly.
        /// </summary>
        public const string ExternalMonitorTakeover = "y4ngz.shipsystems.monitor_takeover";

        /// <summary>
        /// Ship upgrade levels and the computed layout name (Ship Systems /
        /// <c>Y4NGZShipSystems.dll</c>). Vends
        /// <see cref="ShipSystems.IShipUpgradeStateProvider"/>.
        /// <b>Absent:</b> every level reads 0 and the layout is <c>"Vanilla"</c> — nothing was
        /// ever purchased.
        /// </summary>
        public const string ShipUpgradeState = "y4ngz.shipsystems.upgrade_state";

        /// <summary>
        /// What the ship's own monitor content is doing, and the flags a partial presentation
        /// sets on it (Ship Systems / <c>Y4NGZShipSystems.dll</c>). Vends
        /// <see cref="ShipSystems.IShipPresentationCoordinator"/>.
        /// <b>Absent:</b> nothing is running and nothing needs suppressing — every read is
        /// false and every setter a no-op.
        /// </summary>
        public const string ShipPresentation = "y4ngz.shipsystems.presentation";

        /// <summary>
        /// Ownership of the ship's authored layout — props, monitor wall, added rooms
        /// (Ship Systems / <c>Y4NGZShipSystems.dll</c>). The owner publishes through
        /// <see cref="Layout.ShipLayoutNotifications"/> rather than vending an interface, so this
        /// ID exists for presence checks and diagnostics.
        /// <b>Absent:</b> the ship layout is vanilla and never changes, so no notification is
        /// ever raised and consumers keep whatever binding they resolved at spawn.
        /// </summary>
        public const string ShipLayout = "y4ngz.shipsystems.layout";

        /// <summary>
        /// Sizing of the terminal's per-item sale-percentage table (Core /
        /// <c>Y4NGZCore.dll</c>). Vends <see cref="Sales.ISalesCapacityService"/>.
        /// <b>Absent:</b> every call is a no-op returning false; callers that appended a shop
        /// item log degraded delivery and carry on. See
        /// <see cref="Sales.ISalesCapacityService"/> for why absence does not forbid the append.
        /// </summary>
        public const string SalesCapacity = "y4ngz.sales.capacity";

        /// <summary>
        /// The shared "something audible happened here" bus that escalation AI listens to
        /// (Contracted owns the listener; LethalCCTV publishes). Vends
        /// <see cref="Environment.IEnvironmentalNoiseService"/>.
        /// <b>Absent:</b> emitting a noise is a silent no-op — nothing observes it and no
        /// caller has to guard the call.
        /// </summary>
        public const string EnvironmentalNoise = "y4ngz.environment.noise";

        /// <summary>
        /// The final-quota ending's authority over which moons the crew may see and route to
        /// (Monitor Takeover owns the ending). Vends <see cref="Routes.IFinaleRoutePolicy"/>.
        /// <b>Absent:</b> nothing is hidden and nothing is blocked — see
        /// <see cref="Routes.FinaleRoutes"/> for why that is the correct answer rather than
        /// merely the safe one.
        /// </summary>
        public const string FinaleRoutePolicy = "y4ngz.quota.finale_routes";

        /// <summary>
        /// Prefix for the per-reward-kind capabilities a
        /// <see cref="Quota.IQuotaRewardProvider"/> registers under. Derived rather than
        /// enumerated so a new reward kind needs no Y4NGZCore change; use
        /// <see cref="ForRewardKind"/> instead of concatenating by hand.
        /// </summary>
        public const string RewardCapabilityPrefix = "y4ngz.reward.";

        /// <summary>
        /// The capability ID a provider for <paramref name="rewardKind"/> registers under —
        /// for example <c>"credits"</c> becomes <c>"y4ngz.reward.credits"</c>. Returns an empty
        /// string for a blank kind, which <see cref="ModuleCapabilityRegistry"/> then refuses.
        /// </summary>
        public static string ForRewardKind(string rewardKind)
        {
            string kind = ModuleCapabilityRegistry.Normalize(rewardKind);
            return kind.Length == 0 ? string.Empty : RewardCapabilityPrefix + kind;
        }

        /// <summary>
        /// Inverse of <see cref="ForRewardKind"/>: the reward kind a reward capability ID names,
        /// or an empty string when <paramref name="capability"/> is not a reward capability.
        /// Used by the deferred-grant flow to turn a registration notification back into the
        /// kind whose pending actions may now be replayed.
        /// </summary>
        public static string RewardKindOf(string capability)
        {
            string key = ModuleCapabilityRegistry.Normalize(capability);
            return key.StartsWith(RewardCapabilityPrefix, StringComparison.Ordinal)
                ? key.Substring(RewardCapabilityPrefix.Length)
                : string.Empty;
        }
    }
}
