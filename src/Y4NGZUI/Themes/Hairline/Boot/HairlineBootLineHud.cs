using System;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 B1: the game side of Hairline's boot line (<see cref="HairlineBootLinePresenter"/>). A
    /// <c>HUDManager.Start</c> postfix finds vanilla's <c>SystemsOnline</c> object and binds it; the theme edge
    /// (<see cref="HudThemePackages.Changed"/>) styles or hands it back. Client-local, sends nothing, and runs
    /// nothing per frame: vanilla's <c>SpawnUI</c> clip keeps toggling and fading the object.
    ///
    /// <para><b>Preset polish.</b> <see cref="UiTheme.ThemeChanged"/> (the preset recolor) is raised before
    /// <see cref="HudThemePackages.Changed"/>, so on a switch from Hairline to a tinted Vanilla preset the polish
    /// pass can reach the text while Hairline's ink is still on it; <see cref="ThemeOwnsTransform"/> keeps it off, so
    /// it never captures that ink as the stock color. The next HUD pass tints the restored text.</para>
    /// </summary>
    internal static class HairlineBootLineHud
    {
        /// <summary>
        /// The boot banner under <c>HUDManager.HUDContainer</c> (<c>IngamePlayerHUD</c>, which also carries
        /// <c>HUDAnimator</c>). Another <c>BottomMiddle</c> sits under <c>IngamePlayerHUD/HUD</c> (PlayersTooFarText),
        /// so the path starts at the container, not at a name search.
        /// </summary>
        internal const string SystemsOnlinePath = "BottomMiddle/SystemsOnline";

        private static readonly HairlineBootLinePresenter Presenter = new HairlineBootLinePresenter(
            () => UiThemeState.CurrentHudTheme == HudTheme.Hairline,
            () => HairlineStyle.Font(null),
            UiPlugin.Version);

        private static readonly Action ThemeChangedHandler = OnThemeChanged;
        private static bool _installed;
        private static bool _missingLogged;
        private static bool _failureLogged;
        private static bool _faultLogged;

        /// <summary>Called once from <c>UiPlugin.Awake</c>.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "HairlineBootLine",
                Uninstall);
            HudThemePackages.Changed += ThemeChangedHandler;
            if (harmony == null)
                return;

            try
            {
                harmony.PatchAll(typeof(HairlineBootLineHudStartPatch));
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(HairlineBootLineHudStartPatch)} was not applied "
                    + $"({e.GetType().Name}: {e.Message}); the boot line keeps vanilla's text.");
            }
        }

        /// <summary>True while Hairline draws the boot line and <paramref name="target"/> is its text or rule (the preset walks skip it).</summary>
        internal static bool ThemeOwnsTransform(Transform target) => Presenter.Owns(target);

        internal static void OnHudStart(HUDManager hud)
        {
            try
            {
                Transform container = hud != null && hud.HUDContainer != null ? hud.HUDContainer.transform : null;
                Transform systemsOnline = container != null ? container.Find(SystemsOnlinePath) : null;
                if (systemsOnline == null)
                {
                    Presenter.Bind(null);
                    if (!_missingLogged)
                    {
                        _missingLogged = true;
                        UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline boot line: HUDContainer/{SystemsOnlinePath} was not found; "
                            + "vanilla's boot line is left as it is.");
                    }
                    return;
                }

                Presenter.Bind(systemsOnline);
                Presenter.ThemeChanged();
                ReportLedgerFailures();
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HudThemePackages.Changed -= ThemeChangedHandler;
            try
            {
                Presenter.Release();
                ReportLedgerFailures();
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void OnThemeChanged()
        {
            try
            {
                Presenter.ThemeChanged();
                ReportLedgerFailures();
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void ReportLedgerFailures()
        {
            if (_failureLogged || Presenter.LedgerFailures == 0)
                return;

            _failureLogged = true;
            UiPlugin.Log?.LogWarning("[Y4NGZUI] Hairline boot line could not apply or restore a stock property; further failures are not logged.");
        }

        private static void LogFault(Exception error)
        {
            if (_faultLogged)
                return;

            _faultLogged = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Hairline boot line failed ({error.GetType().Name}: {error.Message}); further failures are not logged.");
        }
    }

    /// <summary><c>private void HUDManager.Start()</c>: the HUD's objects exist, so the boot line binds here.</summary>
    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class HairlineBootLineHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance) => HairlineBootLineHud.OnHudStart(__instance);
    }
}
