using System;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// "Is a crew member standing at the ship terminal right now?" — one bit, published by
    /// whoever patches the terminal, read by whoever draws over it.
    ///
    /// <para><b>Why this exists (#613 task 2.1).</b> Ship Systems owns the terminal patches
    /// (<c>Terminal.BeginUsingTerminal</c> / <c>QuitTerminal</c>). Contracted owns the gameplay
    /// HUD gate that has to stand down while the terminal is open, because the terminal screen is
    /// read at close range and an overlay on top of it makes it unreadable. Before the split
    /// those two were the same assembly and the patch called
    /// <c>GameplayUiVisibility.SetTerminalInUse</c> directly. They are not the same assembly any
    /// more, and Ship Systems must load on a profile with no Contracted installed.</para>
    ///
    /// <para><b>Why a signal and not a capability provider.</b> The capability pattern models
    /// "one owner answers a question on demand". This is the opposite shape: a fact that changes
    /// twice per terminal visit and that consumers must be told about, from a publisher that does
    /// not know or care whether anyone is listening. A provider interface here would make the
    /// HUD gate the thing being resolved, and a missing HUD would then have to be handled at the
    /// patch site — which is exactly the coupling being removed.</para>
    ///
    /// <para><b>No publisher:</b> <see cref="IsTerminalInUse"/> is false and nothing is raised —
    /// no terminal patches installed means nobody is at a terminal, which is the truth about that
    /// profile rather than a fallback. <b>No subscriber:</b> publishing is a cheap no-op.</para>
    ///
    /// <para>Client-local. Nothing here replicates: whether <em>this</em> player has the terminal
    /// open is a local fact, and the pre-split call it replaces was local too.</para>
    /// </summary>
    public static class TerminalUseSignal
    {
        private static bool _inUse;

        /// <summary>
        /// Raised when <see cref="IsTerminalInUse"/> changes, with the new value. Not raised for
        /// a repeated set of the same value, matching the pre-split
        /// <c>GameplayUiVisibility.SetTerminalInUse</c>, which returned early on an unchanged
        /// flag rather than re-publishing.
        /// </summary>
        public static event Action<bool> Changed;

        /// <summary>True while the local player has the ship terminal open.</summary>
        public static bool IsTerminalInUse => _inUse;

        /// <summary>
        /// Publishes the terminal's open/closed state. Idempotent for an unchanged value.
        /// A throwing subscriber is contained so one listener cannot strand the flag for another.
        /// </summary>
        public static void Set(bool inUse)
        {
            if (_inUse == inUse)
                return;

            _inUse = inUse;

            Action<bool> handlers = Changed;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)callback)(inUse);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.terminalUseSignal",
                        $"[TerminalUseSignal] A subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Session teardown (G1). The terminal patches publish <c>true</c> on
        /// <c>BeginUsingTerminal</c> and <c>false</c> on <c>QuitTerminal</c>; disconnecting with the
        /// terminal open destroys the terminal without either, so the flag stayed latched
        /// <c>true</c>. <see cref="Set"/> is idempotent and returns early on an unchanged value, so
        /// the next lobby's <c>BeginUsingTerminal</c> would publish nothing and its
        /// <c>QuitTerminal</c> would be the first change — leaving the gameplay HUD drawn over the
        /// terminal screen for that whole first visit, and off for the round before it.
        ///
        /// <para>Subscribers are kept, unlike <see cref="ResetForTests"/>: they belong to the
        /// plugins, not to the session. Nothing is raised when the flag was already false.</para>
        /// </summary>
        public static void Reset()
        {
            if (!_inUse)
                return;

            Set(false);
        }

        /// <summary>
        /// Forgets the flag and every subscriber. For off-engine regression harnesses; the
        /// shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            _inUse = false;
            Changed = null;
        }
    }
}
