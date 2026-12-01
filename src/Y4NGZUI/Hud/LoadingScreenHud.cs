using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 G3d: the game side of the loading cover (<see cref="LoadingScreenPresenter"/>). Its edges come from patches
    /// already applied for the landing and takeoff window (<see cref="HudShipTransitPatches"/>,
    /// <see cref="HudLandingSequencePatch"/>), called whatever <c>[Hide HUD] During Landing, Takeoff And Report</c> says, and from the
    /// disconnect reset (<see cref="GameplayUiSessionPatches"/>). The tick follows vanilla's loading text and keeps the
    /// cover's layer on top while it draws, hands the presenter the gate as the loading text reads it
    /// (<see cref="GameplayUiVisibility.LoadingTextGate"/>) while it is armed or bound under the Immersive theme, and logs
    /// the presenter's lines. Client-local: it reads this peer's HUD and the edges every peer reaches, and sends nothing.
    /// Idle while disarmed.
    /// </summary>
    internal static class LoadingScreenHud
    {
        private static readonly LoadingScreenPresenter Presenter = new LoadingScreenPresenter(Log);
        private static readonly Action ThemeChangedHandler = Presenter.ThemeChanged;
        private static bool _installed;
        private static bool _faultLogged;

        /// <summary>Called once from <c>UiPlugin.Awake</c>.</summary>
        internal static void Install()
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "LoadingScreen",
                Uninstall);
            // A theme switch drops a bound cover in its own call; so does Hairline unregistering at teardown.
            HudThemePackages.Changed += ThemeChangedHandler;
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "LoadingScreen",
                Tick);
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HudThemePackages.Changed -= ThemeChangedHandler;
            Presenter.Release();
        }

        /// <summary>True from the cover's Show until its Hide clip has run (<see cref="LoadingScreenPresenter.Drawing"/>).</summary>
        internal static bool Drawing => Presenter.Drawing;

        private static void Tick()
        {
            if (!_installed)
                return;

            Presenter.Tick(HUDManager.Instance, Time.deltaTime,
                Presenter.ReadsGate ? GameplayUiVisibility.LoadingTextGate : GameplayUiHideReason.None);
            if (Presenter.Drawing)
                GameplayHudHost.RaiseLoadingLayer();
        }

        // The presenter's lines: one per state change of the Immersive loading text.
        private static void Log(string line) => UiPlugin.Log?.LogInfo("[Y4NGZUI] " + line);

        /// <summary>The landing edge: the host's StartGame in ship phase (StartOfRound.cs:2772-2806), or the landing RPC delivered to a non-host (:736-768).</summary>
        internal static void Arm()
        {
            if (_installed)
                Presenter.Arm();
        }

        /// <summary>A step of openingDoorsSequence (StartOfRound.cs:2828-2925): the load is over on this peer.</summary>
        internal static void LoadEnded()
        {
            if (!_installed)
                return;

            // Inside vanilla's FinishGeneratingNewLevelClientRpc (RoundManager.cs:1565): a fault must not reach it.
            try
            {
                Presenter.LoadEnded();
            }
            catch (Exception e)
            {
                Presenter.Release();
                LogFault(e);
            }
        }

        /// <summary>ShipLeave, EndOfGame, SetShipReadyToLand, a disconnect: no cover, at once, and nothing armed.</summary>
        internal static void Reset() => Presenter.Release();

        private static void LogFault(Exception error)
        {
            if (_faultLogged)
                return;
            _faultLogged = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Loading cover stood down: {error.Message}");
        }
    }
}
