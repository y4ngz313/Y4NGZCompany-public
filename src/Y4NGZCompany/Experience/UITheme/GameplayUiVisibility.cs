using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Shared presentation gate for client-side gameplay overlays. It follows scene and
    /// pause-menu transitions without polling or rebuilding any UI hierarchy.
    /// </summary>
    public static class GameplayUiVisibility
    {
        private const string GameplaySceneName = "SampleSceneRelay";

        private static bool _initialized;
        private static bool _lastPublishedVisibility;
        private static bool _terminalInUse;

        public static event Action<bool> VisibilityChanged;

        /// <summary>
        /// True only while the gameplay scene is active, the native pause menu is closed,
        /// the ship terminal is not in use, and no round-end presentation owns the screen.
        /// This property is computed live so manually-managed menus cannot leave overlays stale.
        /// </summary>
        public static bool IsVisible => ComputeVisibility();

        /// <summary>
        /// Set by the terminal patches. The terminal screen is read at close range, and
        /// overlays sitting on top of it make it unreadable, so the whole gameplay HUD
        /// stands down while it is open.
        /// </summary>
        internal static void SetTerminalInUse(bool inUse)
        {
            if (_terminalInUse == inUse)
                return;

            _terminalInUse = inUse;
            PublishCurrentState(force: true);
        }

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _lastPublishedVisibility = ComputeVisibility();
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            _initialized = false;
            VisibilityChanged = null;
        }

        internal static void PublishCurrentState(bool force = false)
        {
            bool visible = ComputeVisibility();
            if (!force && visible == _lastPublishedVisibility)
                return;

            _lastPublishedVisibility = visible;
            Action<bool> handlers = VisibilityChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)callback)(visible);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Y4NGZCompany] Gameplay UI visibility listener failed: {e.Message}");
                }
            }
        }

        private static bool ComputeVisibility()
        {
            if (_terminalInUse)
                return false;

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || scene.name != GameplaySceneName)
                return false;

            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            bool pauseMenuClosed = player == null
                || player.quickMenuManager == null
                || !player.quickMenuManager.isMenuOpen;
            return pauseMenuClosed && !ContractPerformanceReportUi.IsRoundEndPresentationActive;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            PublishCurrentState(force: true);
        }
    }

    [HarmonyPatch(typeof(QuickMenuManager), nameof(QuickMenuManager.OpenQuickMenu))]
    internal static class GameplayUiPauseOpenPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            GameplayUiVisibility.PublishCurrentState(force: true);
        }
    }

    [HarmonyPatch(typeof(QuickMenuManager), nameof(QuickMenuManager.CloseQuickMenu))]
    internal static class GameplayUiPauseClosePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            GameplayUiVisibility.PublishCurrentState(force: true);
        }
    }
}
