using HarmonyLib;
using Y4NGZCore.Modules.Presentation;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Refreshes only the local terminal presentation when the local palette changes.</summary>
    internal static class TerminalThemeBridge
    {
        private static bool _initialized;

        internal static void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;
            UiTheme.ThemeChanged += OnThemeChanged;
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;
            UiTheme.ThemeChanged -= OnThemeChanged;
            _initialized = false;
        }

        internal static void ApplyFocusTheme(Terminal terminal)
        {
            VanillaUiThemePolish.ApplyTerminalNow(terminal);
            // Scoped to this exact terminal, as it always was. The neutral contract carries the
            // scoped read as well as the unscoped one precisely so this does not have to widen
            // to "is any session on screen" — that answer coincides today, and stops coinciding
            // the moment a mod adds a second terminal.
            if (PresentationBroker.IsTerminalSessionActiveFor(terminal))
                PresentationBroker.RefreshActiveTerminalSession();
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            // The session's OWN terminal, not whichever one a scene search happens to return
            // first. Null means no session is on screen, which is the same early-out the direct
            // read gave.
            Terminal terminal = PresentationBroker.ActiveTerminalSessionTerminal as Terminal;
            if (terminal == null)
                return;

            VanillaUiThemePolish.ApplyTerminalNow(terminal);
            PresentationBroker.RefreshActiveTerminalSession();
        }
    }

    [HarmonyPatch(typeof(Terminal), nameof(Terminal.BeginUsingTerminal))]
    internal static class TerminalThemeFocusPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            TerminalThemeBridge.ApplyFocusTheme(__instance);
        }
    }
}
