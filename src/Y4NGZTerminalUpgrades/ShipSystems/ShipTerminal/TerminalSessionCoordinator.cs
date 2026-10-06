// TerminalSessionCoordinator.cs — #611 task 1.3.
//
// The terminal's side of Y4NGZCore's ITerminalSessionCoordinator.
//
// The UI-theme bridge has to re-render the terminal when the palette changes, and it used to do
// that by naming TerminalSession directly — a compile-time reach into the terminal's assembly
// for two facts: "is a session on screen?" and "draw it again". Both are now questions asked of
// Y4NGZCore, and with no terminal owner installed both have a correct answer (no, and nothing
// to do) rather than a missing type.

using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Presentation;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    /// <summary>
    /// Publishes terminal-session liveness and re-render under
    /// <see cref="ModuleCapabilities.TerminalSession"/>.
    /// </summary>
    internal sealed class TerminalSessionCoordinator : ITerminalSessionCoordinator
    {
        private static TerminalSessionCoordinator _registered;

        /// <summary>Idempotent; called from <c>TerminalBootstrap.Initialize</c>.</summary>
        internal static void EnsureRegistered()
        {
            if (_registered != null)
                return;

            _registered = new TerminalSessionCoordinator();
            ModuleCapabilityRegistry.Register(ModuleCapabilities.TerminalSession, _registered);
        }

        /// <summary>
        /// True while a Y4NGZ-authored session is on screen on this machine.
        ///
        /// <para>Scoped to "any session" rather than a particular <c>Terminal</c>, as the
        /// contract requires: a profile has one terminal, so "any" and "this one" coincide, and
        /// the contract layer holds no engine types to name an instance with.</para>
        /// </summary>
        public bool IsAnySessionActive => TerminalSession.ActiveTerminal != null;

        /// <summary>
        /// Whether the session on screen belongs to <paramref name="terminal"/>. A non-Terminal
        /// argument is not this session's terminal, so it reads false rather than throwing —
        /// the contract's rule.
        /// </summary>
        public bool IsSessionActiveFor(object terminal) =>
            terminal is Terminal typed && TerminalSession.IsActiveFor(typed);

        /// <summary>The terminal the on-screen session belongs to, or null when none is.</summary>
        public object ActiveSessionTerminal => TerminalSession.ActiveTerminal;

        /// <summary>
        /// Re-renders whatever session is on screen. A no-op — never a throw — when none is,
        /// so a caller may skip the liveness check.
        /// </summary>
        public void RefreshActiveSession()
        {
            TerminalSession.Active?.RestoreText();
        }
    }
}
