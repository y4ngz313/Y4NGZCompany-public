namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The per-frame tick order, as one table.
    ///
    /// <para><b>Why an explicit table.</b> Several per-frame systems have ordering requirements
    /// (the Bundy forced-critical backstop must run on a host that outlives every Bundy
    /// instance). Independent plugin hosts each running their own <c>LateUpdate</c> would
    /// order those systems by Unity's script execution order — which is the plugin load order,
    /// which is the user's mod folder. Writing the order down and having features register into
    /// it keeps the guarantee across any number of hosts.</para>
    ///
    /// <para><b>Gaps of 100 are deliberate.</b> A feature that later needs to sit between two
    /// existing entries gets a slot without renumbering the table, so no unrelated entry's
    /// number ever changes and a diff stays readable.</para>
    ///
    /// <para><b>The values are relative only.</b> Nothing outside this file may depend on the
    /// absolute numbers; the guarantee is the ordering between them, which is what
    /// <c>ModuleTickRegistryChecks</c> pins.</para>
    /// </summary>
    public static class ModuleTickOrder
    {
        /// <summary>
        /// The cross-plugin module handshake. <b>First</b>, and deliberately
        /// before every feature: it is the pump that keeps the handshake's named-message handlers
        /// bound to the live <c>CustomMessagingManager</c>, and a client's announce has to be
        /// answered — or the connection refused — before the features below start exchanging
        /// state with a peer that may be misreading it.
        ///
        /// <para>Owned by <see cref="ModuleHarmonyIds.Core"/> rather than by a feature, so no
        /// feature plugin's teardown can sweep it out. See that constant.</para>
        /// </summary>
        public const int ModuleHandshake = 50;

        /// <summary>
        /// Quota progression: milestone evaluation and the save-identity change that resets the
        /// rollover latch. First of the <em>features</em> (only the handshake above it runs
        /// earlier, and that one exchanges no feature state) because everything downstream this
        /// frame reads quota state, and because its save-change branch clears Monitor Takeover's
        /// rollover publish latch.
        ///
        /// <para>Note for anyone reasoning about that reset: the tick hard-returns before it
        /// whenever the NetworkManager is null, not listening, or has no
        /// <c>CustomMessagingManager</c>. The reset happens in a live session and nowhere else,
        /// so it is not a fallback for a non-networked process.</para>
        /// </summary>
        public const int QuotaProgression = 100;

        /// <summary>Ship Systems: fuel, power/battery and ship refits.</summary>
        public const int ShipSystems = 300;

        /// <summary>
        /// The gameplay-UI visibility publish. After ship systems, because what it publishes is
        /// a summary of state those systems may have changed this frame.
        /// </summary>
        public const int GameplayUiVisibility = 400;

        /// <summary>
        /// Bundy's forced-critical finisher backstop. Windows normally expire from the owning
        /// Bundy's own Update; this runs on a host that outlives every Bundy instance, so it is
        /// what frees a player whose Bundy died or despawned mid-window.
        /// </summary>
        public const int BundyForcedCriticalBackstop = 500;
    }
}
