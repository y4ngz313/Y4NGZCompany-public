using System;
using BepInEx.Logging;
using Y4NGZCore.Lifecycle;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal sealed partial class HudThemeFallbackNotice
    {
        private static HudThemeFallbackNotice _installed;

        /// <summary>
        /// Observes the resolution once, then after every registry change and HUD Theme edit. Called from
        /// <c>UiPlugin.Awake</c> after the theme packages registered: earlier, a registered-later package
        /// would read as a fallback. Its teardown runs before the packages unregister, so the shutdown's
        /// return to Vanilla is never reported.
        /// </summary>
        internal static void Install(ManualLogSource log)
        {
            if (_installed != null)
                return;

            var notice = new HudThemeFallbackNotice(message => log?.LogWarning(message));
            _installed = notice;
            HudThemePackages.Changed += notice.Observe;
            if (UiTheme.HudThemeSetting != null)
                UiTheme.HudThemeSetting.SettingChanged += notice.OnHudThemeSettingChanged;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.ThemeObservers,
                "HudThemeFallbackNotice",
                Uninstall);
            notice.Observe();
        }

        /// <summary>For a publish that raised no event (the pilot's config reload).</summary>
        internal static void ObserveInstalled() => _installed?.Observe();

        private static void Uninstall()
        {
            HudThemeFallbackNotice notice = _installed;
            if (notice == null)
                return;

            _installed = null;
            HudThemePackages.Changed -= notice.Observe;
            if (UiTheme.HudThemeSetting != null)
                UiTheme.HudThemeSetting.SettingChanged -= notice.OnHudThemeSettingChanged;
        }

        // UiTheme subscribed first (BindConfig), so the edit is already published when this runs.
        private void OnHudThemeSettingChanged(object sender, EventArgs args) => Observe();
    }
}
