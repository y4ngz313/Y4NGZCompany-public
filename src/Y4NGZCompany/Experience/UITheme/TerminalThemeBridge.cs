using HarmonyLib;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace Y4NGZCompany.Experience.UITheme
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
            if (TerminalSession.IsActiveFor(terminal))
                TerminalSession.Active?.RestoreText();
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            Terminal terminal = TerminalSession.ActiveTerminal;
            if (terminal == null)
                return;
            VanillaUiThemePolish.ApplyTerminalNow(terminal);
            TerminalSession.Active?.RestoreText();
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
