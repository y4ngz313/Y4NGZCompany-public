namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The shutdown order, as one table.
    ///
    /// <para><b>What this replaces.</b> A single ordered block inside one try/catch behind one
    /// static latch on the host, tearing down seven systems that belong to three different
    /// future DLLs. After the split each DLL tears down its own systems, and the ordering that
    /// still matters between them has to be written down somewhere both can read — here.</para>
    ///
    /// <para><b>The one deliberate behaviour change.</b> The pre-split block shared a single
    /// try/catch, so the <em>first</em> shutdown that threw skipped every one after it —
    /// including the input watchdog's, which unhooks the Harmony postfixes it applied. That is
    /// tolerable inside one assembly and not tolerable across three: one plugin's faulty
    /// shutdown would silently strand another plugin's. <see cref="ModuleTickRegistry"/>
    /// isolates each subscriber instead, so a throwing shutdown is warned once and the rest
    /// still run. Ordering is otherwise identical to the pre-split sequence.</para>
    ///
    /// <para>Gaps of 100, same as <see cref="ModuleTickOrder"/>, so an inserted entry never
    /// renumbers an existing one.</para>
    /// </summary>
    public static class ModuleTeardownOrder
    {
        /// <summary>Ship systems: power, fuel and the battery (post-#666 scope).</summary>
        public const int ShipSystems = 100;

        /// <summary>
        /// Terminal + Upgrades (#666): the command controller — vote UI, layout/refit
        /// state, and the monitor row with its face map. Between <see cref="ShipSystems"/>
        /// and <see cref="StorePurchaseNetwork"/>, preserving the pre-split shape: the row
        /// and vote UI were dismantled by the same shutdown that ran at 100, before the
        /// store detached and the terminal came apart.
        /// </summary>
        public const int TerminalUpgrades = 120;

        /// <summary>
        /// The store's purchase network (#613 task 2.2). Between ship systems and the terminal.
        ///
        /// <para><b>Not a mirror of its tick position, and the difference is deliberate.</b> In
        /// <see cref="ModuleTickOrder"/> the store pumps at 200 and ship systems at 300 — store
        /// first. Here ship systems tears down at 100 and the store at 150 — store second. That
        /// inversion is the normal shape of a shutdown: the tick order runs producers before
        /// consumers, and teardown unwinds the same stack from the top. What this slot has to
        /// satisfy is that the store stops listening <em>before</em> the terminal (200) dismantles
        /// the UI whose callbacks its pending orders hold, and <em>after</em> ship systems has
        /// finished with the credit-bearing state those orders write.</para>
        ///
        /// <para>Detaching the handlers is the point. Without it a plugin teardown leaves two
        /// named-message handlers on a still-live <c>CustomMessagingManager</c>, pointing at a
        /// static whose collaborators have been shut down.</para>
        /// </summary>
        public const int StorePurchaseNetwork = 150;

        /// <summary>The custom terminal presentation.</summary>
        public const int Terminal = 200;

        /// <summary>
        /// The terminal theme bridge. After the terminal itself, because it restyles what the
        /// terminal owns and has nothing left to restyle once that is gone.
        /// </summary>
        public const int TerminalThemeBridge = 300;

        /// <summary>Vanilla UI theme polish.</summary>
        public const int VanillaUiThemePolish = 400;

        /// <summary>
        /// Y4NGZUI-owned prompt, danger and reticle surfaces. They unsubscribe and restore vanilla
        /// cursor/prompt state before the motion and visibility publishers they consume shut down.
        /// </summary>
        public const int GameplayHudSurfaces = 450;

        /// <summary>Gameplay HUD motion.</summary>
        public const int GameplayHudMotion = 500;

        /// <summary>
        /// The gameplay-UI visibility publish. After the theme systems, matching the pre-split
        /// order: they are the things whose visibility it reports on.
        /// </summary>
        public const int GameplayUiVisibility = 600;

        /// <summary>
        /// The local input-state watchdog. Last, mirroring its last-in-tick position: it is the
        /// observer, and an observer that stops before the things it observes cannot report on
        /// their shutdown.
        /// </summary>
        public const int LocalInputStateWatchdog = 700;
    }
}
