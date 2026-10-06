using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Y4NGZUI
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

        // IsVisible is read five to seven times per frame across ~21 call sites, and each read used
        // to allocate a scene-name string and run both probes. The result cannot change within a
        // single frame — every path that can change it (terminal signal, pause-menu patches, scene
        // load) routes through PublishCurrentState, which recomputes and refreshes this cache — so
        // one computation per frame is equivalent and the extra reads become a field compare.
        private static int _cachedVisibilityFrame = int.MinValue;
        private static bool _cachedVisibility;

        // #823. The same gate without the pause-menu term, for a surface that lives on the
        // vanilla HUD canvas beneath QuickMenu (Contracted's card). An overlay canvas has to hide
        // when the menu opens because nothing else can put the menu over it; a child of the HUD
        // container is under the menu by construction and must keep drawing so it dims with the
        // clock instead of popping out and back. Cached per frame like the overlay answer.
        private static readonly Y4NGZ.Compatibility.OptionalUnderPauseMenuSignal CoreUnderPauseMenu =
            new Y4NGZ.Compatibility.OptionalUnderPauseMenuSignal(
                typeof(Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal), message => UiPlugin.Log?.LogWarning(message));
        private static bool _lastPublishedUnderPauseMenu;
        private static int _cachedUnderPauseMenuFrame = int.MinValue;
        private static bool _cachedUnderPauseMenu;

        // Scene.name is a native call returning a fresh string. The active gameplay scene's handle
        // is stable for its whole lifetime, so the name compare runs once per loaded scene instead
        // of once per read. Reset on every scene load so a recycled handle can never match stale.
        private static int _gameplaySceneHandle;
        private static bool _gameplaySceneHandleValid;

        // E1. HUDManager.HideHUD(bool) writes the private `hudHidden` field for cutscenes, the
        // death transition and the fired sequence. Vanilla exposes no reader, so the state is
        // read through one cached field ref shared by every gameplay surface instead of a patch
        // per consumer. Resolved lazily on the first read and never re-attempted; a failed
        // resolve degrades to "not hidden", which is exactly the pre-E1 behaviour.
        private static AccessTools.FieldRef<HUDManager, bool> _hudHiddenRef;
        private static bool _hudHiddenRefResolved;

        public static event Action<bool> VisibilityChanged;

        /// <summary>
        /// #823. Raised when <see cref="IsVisibleUnderPauseMenu"/> changes. Opening or closing the
        /// pause menu never raises it; every other transition that raises
        /// <see cref="VisibilityChanged"/> does.
        /// </summary>
        public static event Action<bool> UnderPauseMenuVisibilityChanged;

        /// <summary>
        /// Optional probe answering "does a round-end presentation own the screen right now?".
        /// Contracted installs a probe reading <c>ContractPerformanceReportUi</c>; with no
        /// probe installed nothing claims the screen and the HUD stays governed by the scene,
        /// pause-menu and terminal checks alone. Y4NGZUI must not reference contract code —
        /// the dependency now points the other way (#660).
        /// </summary>
        public static Func<bool> RoundEndPresentationActiveProbe;

        /// <summary>
        /// Optional probe answering "does a foreign mod's modal own the screen right now?" (#704).
        /// The mod-compat layer installs it; true hides the gameplay HUD for as long as the modal
        /// is up. With no probe installed nothing claims the screen, which is the pre-#704 result.
        /// Y4NGZUI must not reference any competing mod - detection stays behind this delegate.
        /// </summary>
        internal static Func<bool> ExternalModalActiveProbe { get; set; }

        /// <summary>
        /// True only while the gameplay scene is active, vanilla is not hiding its own HUD,
        /// the native pause menu is closed, the ship terminal is not in use, and no round-end
        /// presentation owns the screen.
        /// This property is computed live so manually-managed menus cannot leave overlays stale.
        /// </summary>
        public static bool IsVisible => GetVisibilityThisFrame();

        /// <summary>
        /// #823. <see cref="IsVisible"/> with the pause-menu term removed: true only while the
        /// gameplay scene is active, vanilla is not hiding its own HUD, the ship terminal is not
        /// in use, no foreign modal owns the screen and no round-end presentation owns the
        /// screen. For a surface parented beneath the vanilla pause menu on the game's HUD
        /// canvas; an overlay canvas must keep following <see cref="IsVisible"/>.
        /// </summary>
        public static bool IsVisibleUnderPauseMenu => GetUnderPauseMenuVisibilityThisFrame();

        /// <summary>
        /// Driven by the terminal patches. The terminal screen is read at close range, and
        /// overlays sitting on top of it make it unreadable, so the whole gameplay HUD
        /// stands down while it is open.
        ///
        /// <para>#613 task 2.1: those patches moved to Y4NGZShipSystems.dll and no longer call
        /// this directly. They publish <see cref="Y4NGZCore.Modules.Hud.TerminalUseSignal"/>
        /// instead, and <see cref="Initialize"/> subscribes this method to it — same method,
        /// same values, same order, one indirection. On a profile with no Ship Systems installed
        /// nothing publishes and the flag simply stays false, which is correct: there are no
        /// custom terminal patches, so nothing opens a terminal session over the HUD.</para>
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

            // #613 task 2.1: the terminal patches that used to call SetTerminalInUse directly now
            // live in another assembly and publish a Core signal. Subscribed before the first
            // visibility snapshot below, and unsubscribed in Shutdown, so the subscription has
            // exactly this type's lifetime — the same lifetime the direct call had.
            Y4NGZCore.Modules.Hud.TerminalUseSignal.Changed += SetTerminalInUse;
            // Seed from whatever was already published: on a Contracted that initialises after
            // Ship Systems, the terminal could in principle already be open.
            _terminalInUse = Y4NGZCore.Modules.Hud.TerminalUseSignal.IsTerminalInUse;

            _lastPublishedVisibility = ComputeVisibility(respectPauseMenu: true);
            _lastPublishedUnderPauseMenu = ComputeVisibility(respectPauseMenu: false);

            // #731: the neutral read side for assemblies that may not reference this one
            // (Contracted's contract card). The live probe keeps a read between two publishes as
            // exact as reading IsVisible here; the seed makes the published value agree with it.
            // #823: the under-pause-menu channel is published the same way.
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.InstallLiveProbe(GetVisibilityThisFrame);
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.Set(_lastPublishedVisibility);
            CoreUnderPauseMenu.InstallLiveProbe(GetUnderPauseMenuVisibilityThisFrame);
            CoreUnderPauseMenu.Publish(_lastPublishedUnderPauseMenu);
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            Y4NGZCore.Modules.Hud.TerminalUseSignal.Changed -= SetTerminalInUse;
            _initialized = false;
            _gameplaySceneHandleValid = false;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            VisibilityChanged = null;
            UnderPauseMenuVisibilityChanged = null;
            // #731: this owner's teardown, not the readers': the signal keeps their subscriptions
            // and returns to its unpublished "visible" so nothing is left hidden by a dead gate.
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.Reset();
        }

        /// <summary>
        /// G1. Session teardown. Every cached identity here describes the session being left — the
        /// gameplay scene handle, this frame's answer, the terminal flag a disconnected terminal
        /// can no longer clear — so all of them are dropped and the gate is republished.
        /// </summary>
        internal static void ResetForSession()
        {
            _gameplaySceneHandleValid = false;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            _terminalInUse = false;
            PublishCurrentState(force: true);
        }

        private static bool GetVisibilityThisFrame()
        {
            int frame = Time.frameCount;
            if (_cachedVisibilityFrame == frame)
                return _cachedVisibility;

            _cachedVisibility = ComputeVisibility(respectPauseMenu: true);
            _cachedVisibilityFrame = frame;
            return _cachedVisibility;
        }

        private static bool GetUnderPauseMenuVisibilityThisFrame()
        {
            int frame = Time.frameCount;
            if (_cachedUnderPauseMenuFrame == frame)
                return _cachedUnderPauseMenu;

            _cachedUnderPauseMenu = ComputeVisibility(respectPauseMenu: false);
            _cachedUnderPauseMenuFrame = frame;
            return _cachedUnderPauseMenu;
        }

        internal static void PublishCurrentState(bool force = false)
        {
            // Always recomputed, never read from the frame cache: a publish is exactly the moment
            // the gate may have flipped, and the fresh value seeds the cache for the same frame.
            int frame = Time.frameCount;
            bool visible = ComputeVisibility(respectPauseMenu: true);
            _cachedVisibility = visible;
            _cachedVisibilityFrame = frame;
            bool underPauseMenu = ComputeVisibility(respectPauseMenu: false);
            _cachedUnderPauseMenu = underPauseMenu;
            _cachedUnderPauseMenuFrame = frame;

            // #823: the two channels publish independently, each only when it actually changed
            // (or on a forced publish), so a pause-menu toggle raises the overlay channel and
            // leaves the under-menu channel silent.
            if (force || underPauseMenu != _lastPublishedUnderPauseMenu)
            {
                _lastPublishedUnderPauseMenu = underPauseMenu;
                CoreUnderPauseMenu.Publish(underPauseMenu);
                RaiseListeners(UnderPauseMenuVisibilityChanged, underPauseMenu);
            }

            if (!force && visible == _lastPublishedVisibility)
                return;

            _lastPublishedVisibility = visible;

            // #731: republish to Y4NGZCore before this assembly's own listeners run, the same
            // order UiTheme uses for UiThemeState — so the Core-visible value is already correct
            // for anything a local listener reads while it repaints.
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.Set(visible);
            RaiseListeners(VisibilityChanged, visible);
        }

        private static void RaiseListeners(Action<bool> handlers, bool visible)
        {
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
                    Debug.LogWarning($"[Y4NGZUI] Gameplay UI visibility listener failed: {e.Message}");
                }
            }
        }

        /// <summary>
        /// The gate. <paramref name="respectPauseMenu"/> false skips only the pause-menu term
        /// (#823); every other term is evaluated identically for both channels.
        /// </summary>
        private static bool ComputeVisibility(bool respectPauseMenu)
        {
            if (_terminalInUse)
                return false;

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
                return false;
            if (!_gameplaySceneHandleValid || _gameplaySceneHandle != scene.handle)
            {
                if (scene.name != GameplaySceneName)
                    return false;

                _gameplaySceneHandle = scene.handle;
                _gameplaySceneHandleValid = true;
            }

            // E1. Every Y4NGZ gameplay surface is a HUD surface, so all of them stand down while
            // vanilla hides its own HUD. Read once per frame with the rest of this computation.
            if (IsVanillaHudHidden())
                return false;

            if (respectPauseMenu)
            {
                PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                    ?? StartOfRound.Instance?.localPlayerController;
                bool pauseMenuClosed = player == null
                    || player.quickMenuManager == null
                    || !player.quickMenuManager.isMenuOpen;
                if (!pauseMenuClosed)
                    return false;
            }

            // Read live, never cached: a modal that opens and closes between publishes must still
            // be reflected by the next IsVisible read.
            Func<bool> modalProbe = ExternalModalActiveProbe;
            try
            {
                if (modalProbe != null && modalProbe())
                    return false;
            }
            catch
            {
                // A throwing probe reads as "no modal" and never gates the HUD off.
            }

            // #731: Contracted installs its probe through Y4NGZCore's seams now, since it no
            // longer references this assembly. The field above stays for a direct writer.
            Func<bool> roundEndProbe = RoundEndPresentationActiveProbe
                ?? Y4NGZCore.Modules.Hud.UiPresentationSeams.RoundEndPresentationActiveProbe;
            try
            {
                return roundEndProbe == null || !roundEndProbe();
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// E1. True while vanilla is hiding its own HUD (<c>HUDManager.HideHUD(true)</c>).
        /// Public so a surface that must survive a vanilla hide can consult it directly; nothing
        /// does today, and every current consumer goes through <see cref="IsVisible"/>.
        /// </summary>
        public static bool IsVanillaHudHidden()
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return false;

            if (!_hudHiddenRefResolved)
            {
                _hudHiddenRefResolved = true;
                try
                {
                    _hudHiddenRef = AccessTools.FieldRefAccess<HUDManager, bool>("hudHidden");
                }
                catch (Exception e)
                {
                    _hudHiddenRef = null;
                    Debug.LogWarning(
                        "[Y4NGZUI] HUDManager.hudHidden is unavailable; gameplay overlays will not "
                        + "follow vanilla HUD hides: " + e.Message);
                }
            }

            if (_hudHiddenRef == null)
                return false;

            try
            {
                return _hudHiddenRef(hud);
            }
            catch
            {
                // A destroyed HUDManager between the null check and the read reads as "not hidden".
                return false;
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // A newly loaded scene can reuse the handle of an unloaded one, so the cached identity
            // is dropped and re-established by name on the next computation.
            _gameplaySceneHandleValid = false;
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
