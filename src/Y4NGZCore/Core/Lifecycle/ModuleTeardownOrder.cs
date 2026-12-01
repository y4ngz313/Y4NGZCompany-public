namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// The shutdown order, as one table.
    ///
    /// <para><b>Why a table.</b> Each plugin DLL tears down its own systems, and the ordering
    /// that still matters between them has to be written down somewhere all can read — here.</para>
    ///
    /// <para><b>Each shutdown is isolated.</b> One shared try/catch would skip every shutdown
    /// after the first that threw. That is not tolerable across several plugins: one plugin's
    /// faulty shutdown would silently strand another plugin's. <see cref="ModuleTickRegistry"/>
    /// isolates each subscriber instead, so a throwing shutdown is warned once and the rest
    /// still run.</para>
    ///
    /// <para>Gaps of 100, same as <see cref="ModuleTickOrder"/>, so an inserted entry never
    /// renumbers an existing one.</para>
    /// </summary>
    public static class ModuleTeardownOrder
    {
        /// <summary>Ship Systems: fuel, power/battery and ship refits.</summary>
        public const int ShipSystems = 100;

        /// <summary>The custom terminal presentation.</summary>
        public const int Terminal = 200;

        /// <summary>
        /// Theme-change observers and the pilot config watcher. Stopped before the theme systems
        /// they observe, so nothing reacts to a theme change while those systems shut down.
        /// </summary>
        public const int ThemeObservers = 300;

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
        /// The gameplay-UI visibility publish. After the theme systems:
        /// they are the things whose visibility it reports on.
        /// </summary>
        public const int GameplayUiVisibility = 600;
    }
}
