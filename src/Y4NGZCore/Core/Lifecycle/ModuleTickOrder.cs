namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The per-frame tick order, as one table.
    ///
    /// <para><b>Why an explicit table (#612 task 1.4).</b> Before the split, one
    /// <c>Y4NGZCompanyHost.LateUpdate</c> called six systems in a hand-written order and the
    /// order was load-bearing — the comments at the old call site say so for two of them:
    /// the Bundy forced-critical backstop must run on a host that outlives every Bundy
    /// instance, and the input watchdog must run <em>last</em> so it samples the local
    /// player's flags "after every system above has had its say this frame". Three
    /// independent plugin hosts each running their own <c>LateUpdate</c> would order those
    /// six by Unity's script execution order — which is the plugin load order, which is the
    /// user's mod folder. Writing the order down and having features register into it keeps
    /// the guarantee across any number of hosts.</para>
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
        /// The cross-plugin module handshake (#613 task 2.2). <b>First</b>, and deliberately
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
        /// frame reads quota state, and because its save-change branch owns
        /// <c>QuotaRolloverNotifications.ResetRunState()</c>.
        ///
        /// <para>Note for anyone reasoning about that reset: the tick hard-returns before it
        /// whenever the NetworkManager is null, not listening, or has no
        /// <c>CustomMessagingManager</c>. The reset happens in a live session and nowhere else,
        /// so it is not a fallback for a non-networked process.</para>
        /// </summary>
        public const int QuotaProgression = 100;

        /// <summary>
        /// The store's purchase network pump. Keeps the host listening for client store orders
        /// even when nobody on the host machine ever opens the store UI (#420).
        /// </summary>
        public const int StorePurchaseNetwork = 200;

        /// <summary>Ship systems: power, fuel and the battery (post-#666 scope).</summary>
        public const int ShipSystems = 300;

        /// <summary>
        /// Terminal + Upgrades (#666): the command controller's tick — requisition votes,
        /// layout/refit convergence, and the monitor row. After <see cref="ShipSystems"/>
        /// because the row renders a summary of the power/fuel state that tick produced
        /// this frame, and before <see cref="GameplayUiVisibility"/> for the same reason
        /// that entry sits after ship systems.
        /// </summary>
        public const int TerminalUpgrades = 350;

        /// <summary>
        /// The gameplay-UI visibility publish. After ship systems, because what it publishes is
        /// a summary of state those systems may have changed this frame.
        /// </summary>
        public const int GameplayUiVisibility = 400;

        /// <summary>
        /// Bundy's forced-critical finisher backstop. Windows normally expire from the owning
        /// Bundy's own Update; this runs on a host that outlives every Bundy instance, so it is
        /// what frees a player whose Bundy died or despawned mid-window (#374).
        /// </summary>
        public const int BundyForcedCriticalBackstop = 500;

        /// <summary>
        /// The local input-state watchdog. <b>Last, and the one entry whose position is a
        /// documented guarantee rather than a preference</b> (#453): it samples the local
        /// player's interact-gating flags, and a sample taken before another system's write
        /// this frame reports a flag state that no longer exists by the time the frame ends —
        /// which is a false positive in the exact report the watchdog exists to produce.
        /// </summary>
        public const int LocalInputStateWatchdog = 1000;
    }
}
