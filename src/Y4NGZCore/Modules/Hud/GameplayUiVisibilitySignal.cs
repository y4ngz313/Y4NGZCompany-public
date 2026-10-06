using System;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// "May client-side gameplay overlays draw right now?" — published by whoever owns the
    /// gameplay HUD gate, read by whoever draws a gameplay surface.
    ///
    /// <para><b>Why this exists (#731).</b> Y4NGZUI owns the gate
    /// (<c>Y4NGZUI.GameplayUiVisibility</c>) and Contracted's contract card follows it. Y4NGZUI
    /// is an optional companion of every Y4NGZ package, Contracted included, so Contracted may
    /// not compile against it. This is the neutral read side, in the assembly both of them
    /// already reference — the same shape as <see cref="TerminalUseSignal"/>, in the other
    /// direction.</para>
    ///
    /// <para><b>Two channels (#823).</b> <see cref="IsVisible"/> is the overlay gate: it is
    /// false while the native pause menu is open, because an overlay canvas can only be kept
    /// out of the menu by hiding it. <see cref="IsVisibleUnderPauseMenu"/> is the same gate with
    /// the pause-menu term removed, for a surface that lives on the game's own HUD canvas
    /// beneath the menu and therefore sits under it exactly as the vanilla clock does. Every
    /// other term — scene, terminal, vanilla HUD hide, round-end presentation, foreign modal —
    /// is shared by both.</para>
    ///
    /// <para><b>Two reads, one answer.</b> Each channel prefers the publisher's live probe when
    /// one is installed, because the gate is computed per frame from scene, pause-menu and
    /// terminal state and a manually-managed menu must never leave an overlay stale. Between
    /// installs it answers the last value published.</para>
    ///
    /// <para><b>No publisher:</b> both channels are <c>true</c> and nothing is raised. With no
    /// gameplay HUD gate installed nothing ever stands the overlays down, which is the truth
    /// about that profile rather than a fallback. <b>No subscriber:</b> publishing is a cheap
    /// no-op.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class GameplayUiVisibilitySignal
    {
        private static bool _lastPublished = true;
        private static Func<bool> _liveProbe;
        private static bool _lastPublishedUnderPauseMenu = true;
        private static Func<bool> _liveUnderPauseMenuProbe;

        /// <summary>
        /// Raised when the published overlay visibility changes, with the new value. The
        /// publisher decides what counts as a change; <see cref="Set"/> raises for every call
        /// whose value differs from the last one it stored.
        /// </summary>
        public static event Action<bool> Changed;

        /// <summary>
        /// Raised when the published under-pause-menu visibility changes, with the new value.
        /// Same contract as <see cref="Changed"/>, for <see cref="SetUnderPauseMenu"/>.
        /// </summary>
        public static event Action<bool> UnderPauseMenuChanged;

        /// <summary>
        /// True while client-side gameplay overlays may draw. Live when a publisher has installed
        /// its probe through <see cref="InstallLiveProbe"/>; otherwise the last published value,
        /// which is <c>true</c> until anything publishes.
        /// </summary>
        public static bool IsVisible => Read(_liveProbe, _lastPublished);

        /// <summary>
        /// True while a gameplay surface that sits on the vanilla HUD canvas, beneath the pause
        /// menu, may draw. Identical to <see cref="IsVisible"/> except that an open pause menu
        /// does not clear it. Live when a publisher has installed its probe through
        /// <see cref="InstallUnderPauseMenuLiveProbe"/>; otherwise the last value published
        /// through <see cref="SetUnderPauseMenu"/>, which is <c>true</c> until anything publishes.
        /// </summary>
        public static bool IsVisibleUnderPauseMenu => Read(_liveUnderPauseMenuProbe, _lastPublishedUnderPauseMenu);

        private static bool Read(Func<bool> probe, bool lastPublished)
        {
            if (probe == null)
                return lastPublished;

            try
            {
                return probe();
            }
            catch
            {
                return lastPublished;
            }
        }

        /// <summary>
        /// The publisher installs the per-frame computation here so a read between two publishes
        /// is still exact. Pass <c>null</c> to uninstall; the last published value then answers.
        /// </summary>
        public static void InstallLiveProbe(Func<bool> probe)
        {
            _liveProbe = probe;
        }

        /// <summary>
        /// The publisher's per-frame computation for <see cref="IsVisibleUnderPauseMenu"/>. Same
        /// contract as <see cref="InstallLiveProbe"/>.
        /// </summary>
        public static void InstallUnderPauseMenuLiveProbe(Func<bool> probe)
        {
            _liveUnderPauseMenuProbe = probe;
        }

        /// <summary>
        /// Publishes the overlay gate's state. Idempotent for an unchanged value. A throwing
        /// subscriber is contained so one listener cannot strand the flag for another.
        /// </summary>
        public static void Set(bool visible)
        {
            if (_lastPublished == visible)
                return;

            _lastPublished = visible;
            Raise(Changed, visible);
        }

        /// <summary>
        /// Publishes the under-pause-menu gate's state. Same contract as <see cref="Set"/>.
        /// </summary>
        public static void SetUnderPauseMenu(bool visible)
        {
            if (_lastPublishedUnderPauseMenu == visible)
                return;

            _lastPublishedUnderPauseMenu = visible;
            Raise(UnderPauseMenuChanged, visible);
        }

        private static void Raise(Action<bool> handlers, bool visible)
        {
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)callback)(visible);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.gameplayUiVisibilitySignal",
                        $"[GameplayUiVisibilitySignal] A subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Publisher teardown. Drops both live probes and returns both published values to their
        /// unpublished <c>true</c>, raising where that is a change, so a surface that outlives
        /// the gate is not left hidden. Subscribers are kept: they belong to the reading plugins,
        /// not to the publisher.
        /// </summary>
        public static void Reset()
        {
            _liveProbe = null;
            _liveUnderPauseMenuProbe = null;
            Set(true);
            SetUnderPauseMenu(true);
        }

        /// <summary>
        /// Forgets the probes, the values and every subscriber. For off-engine regression
        /// harnesses; the shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            _liveProbe = null;
            _liveUnderPauseMenuProbe = null;
            _lastPublished = true;
            _lastPublishedUnderPauseMenu = true;
            Changed = null;
            UnderPauseMenuChanged = null;
        }
    }
}
