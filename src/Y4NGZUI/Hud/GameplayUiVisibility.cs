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
        private static bool _terminalInUse;
        private static bool _shipTransit;
        // #1882 (R2b): the Hide HUD key's hold (HudManualHideHold), a hide term in both channels.
        private static bool _manualHide;
        // The insanity HUD dropout's gone phase (HudDropout), a hide term in both channels.
        private static bool _insanityDropout;
        // #1560 (U2): the turret console's focus, the gameplay layers' dim. Never a hide term. #1523 (S2): only while
        // [Hide HUD] At Stations is on, and then a full hide (alpha 0) of the layers, still outside the gate.
        private static bool _turretHidesHud;
        // #1631: why the layers following IsVisible last went invisible: the first term that hid them, recorded each
        // time the gate is found closed, so it names the term still holding them while hidden and keeps that answer
        // once they are visible again.
        private static GameplayUiHideReason _lastHideReason;

        /// <summary>
        /// #1631 (SB1): the overlay channel's publish rule and the gameplay HUD host's transition feed: every flip,
        /// every forced publish and, while hidden, every change of the term hiding the layers.
        /// </summary>
        internal static readonly GameplayUiOverlayChannel Overlay = new GameplayUiOverlayChannel();

        /// <summary>
        /// #1523 (P4): <see cref="Overlay"/> without the landing/takeoff term, for the host's planet info card layer,
        /// which vanilla plays inside that window. It publishes beside the overlay channel from the same call.
        /// </summary>
        internal static readonly GameplayUiCardChannel CardOverlay = new GameplayUiCardChannel();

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
        /// #1560 (U2): raised when <see cref="IsTurretHidingHud"/> changes, with the new value and the unscaled seconds the
        /// change takes (0 switches at once). The gameplay HUD host and the combat reticle fade on it; nothing here hides a
        /// layer through the gate, so <see cref="IsVisible"/>, the prompt overlay (the console's Fire turret / Quit turret
        /// tips) and every surface gated on it are untouched.
        /// </summary>
        internal static event Action<bool, float> TurretHudHideChanged;

        /// <summary>
        /// #1560 (U2): true while the local player pilots the ship turret from its console
        /// (<see cref="Y4NGZCore.Modules.Hud.TurretFocusSignal"/>). #1523 (S2): and only while
        /// <see cref="Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations"/> is on: the gameplay layers fade to 0
        /// then; with the setting off they stay as they are.
        /// </summary>
        internal static bool IsTurretHidingHud => _turretHidesHud;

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
        /// the native pause menu is closed, the ship terminal is not in use, no round-end
        /// presentation owns the screen, the Hide HUD key holds nothing (#1882), the insanity HUD dropout's HUD is not
        /// gone and no landing/takeoff window hides the HUD (#1631, off by default).
        /// This property is computed live so manually-managed menus cannot leave overlays stale.
        /// </summary>
        public static bool IsVisible => GetVisibilityThisFrame();

        /// <summary>
        /// #1523 (P4): <see cref="IsVisible"/> with only the landing/takeoff term removed, for the host's planet info
        /// card layer (<see cref="GameplayUiCardChannel"/>): every other term, the pause menu and vanilla's HideHUD
        /// included, still hides it. Read live and uncached; the host asks once, when it builds the layer.
        /// </summary>
        internal static bool IsVisibleIgnoringShipTransit
        {
            get
            {
                GameplayUiHideReason reason = ComputeHideReason(respectPauseMenu: true);
                return reason == GameplayUiHideReason.None || reason == GameplayUiHideReason.ShipTransit;
            }
        }

        /// <summary>
        /// A gate term other than the insanity HUD dropout's holds the layers hidden: <see cref="IsVisible"/> is false and
        /// the first term hiding them is not <see cref="GameplayUiHideReason.InsanityDropout"/>. A term checked after the
        /// dropout's (the landing/takeoff window) does not count while the dropout's holds.
        /// </summary>
        internal static bool OtherTermHides => !IsVisible && _lastHideReason != GameplayUiHideReason.InsanityDropout;

        /// <summary>
        /// The round-end glass's gate (the Immersive frame's round-end page and quota banners,
        /// <see cref="GameplayHudHost.RoundEndGlassAlpha"/>): false only for a non-gameplay scene, the pause menu, a
        /// competing modal or the Hide HUD key. Vanilla's HideHUD, the round-end presentation, the landing/takeoff window
        /// and the terminal do not close it: the stock report and banners show through all four (the terminal pings only
        /// the inventory, vitals, chat and tooltips). Read live and uncached.
        /// </summary>
        internal static bool IsVisibleForRoundEndGlass
        {
            get
            {
                Scene scene = SceneManager.GetActiveScene();
                if (!scene.IsValid() || !scene.isLoaded)
                    return false;
                if ((!_gameplaySceneHandleValid || _gameplaySceneHandle != scene.handle) && scene.name != GameplaySceneName)
                    return false;

                PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                    ?? StartOfRound.Instance?.localPlayerController;
                if (player != null && player.quickMenuManager != null && player.quickMenuManager.isMenuOpen)
                    return false;

                Func<bool> modalProbe = ExternalModalActiveProbe;
                try
                {
                    if (modalProbe != null && modalProbe())
                        return false;
                }
                catch
                {
                    // A throwing probe reads as "no modal", as for the root's gate.
                }

                return !_manualHide;
            }
        }

        /// <summary>
        /// The gate as the Immersive loading text reads it (<see cref="LoadingScreenPresenter.Hides"/> decides what hides
        /// it): every term, with the terminal checked after the round-end presentation, so a term the text keeps (a
        /// non-gameplay scene, vanilla's HideHUD, the pause menu, a competing modal, the round-end presentation) is named
        /// whenever one holds, and a term the text stays through (the terminal, the Hide HUD key, the insanity HUD dropout,
        /// the landing/takeoff window) only when none does. None while open. Read live and uncached.
        /// </summary>
        internal static GameplayUiHideReason LoadingTextGate => ComputeHideReason(respectPauseMenu: true, hideHudTermsLast: true);

        /// <summary>
        /// #823. <see cref="IsVisible"/> with the pause-menu term removed: true only while the
        /// gameplay scene is active, vanilla is not hiding its own HUD, the ship terminal is not
        /// in use, no foreign modal owns the screen, no round-end presentation owns the screen and
        /// no landing/takeoff window hides the HUD. For a surface parented beneath the vanilla pause
        /// menu on the game's HUD canvas; an overlay canvas must keep following <see cref="IsVisible"/>.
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

        /// <summary>
        /// #1631 (SB1): driven by <see cref="HudHideHolds"/> for the landing and takeoff of <c>[Hide HUD] During Landing,
        /// Takeoff And Report</c>, so the layers hide for the same window as the stock HUD (<see cref="GameplayUiHideReason.ShipTransit"/>).
        /// <paramref name="publish"/> false only drops this frame's cached answer: the caller knows something
        /// else publishes in the same frame (the orbit hand-over to vanilla's HideHUD, a reset), and the
        /// per-frame publish settles it at the latest.
        /// </summary>
        internal static void SetShipTransit(bool active, bool publish)
        {
            if (_shipTransit == active)
                return;

            _shipTransit = active;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            if (publish)
                PublishCurrentState();
        }

        /// <summary>
        /// #1882 (R2b): driven by <see cref="HudHideHolds"/> for the Hide HUD key, so the layers hide with the stock HUD
        /// (<see cref="GameplayUiHideReason.ManualHide"/>, in both channels). <paramref name="immediate"/> is every release
        /// but the key's own: the key's term is forgotten, so the layers come back at once rather than over its fade.
        /// <paramref name="publish"/> false only drops this frame's cached answer, as for <see cref="SetShipTransit"/>.
        /// </summary>
        internal static void SetManualHide(bool active, bool immediate, bool publish)
        {
            if (_manualHide == active)
                return;

            _manualHide = active;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            if (!active && immediate && _lastHideReason == GameplayUiHideReason.ManualHide)
                _lastHideReason = GameplayUiHideReason.None;
            if (publish)
                PublishCurrentState();
        }

        /// <summary>
        /// Driven by <c>HudDropout</c> for the insanity HUD dropout's gone phase, so the layers hide with the stock HUD
        /// (<see cref="GameplayUiHideReason.InsanityDropout"/>, in both channels, switching at once both ways).
        /// <paramref name="publish"/> false only drops this frame's cached answer, as for <see cref="SetShipTransit"/>.
        /// </summary>
        internal static void SetInsanityDropout(bool active, bool publish)
        {
            if (_insanityDropout == active)
                return;

            _insanityDropout = active;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            if (publish)
                PublishCurrentState();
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
            // #1560 (U2): the turret focus beside it, for the same lifetime; seeded the same way. #1523 (S2): with the
            // station setting beside it, so a change while seated applies at once.
            Y4NGZCore.Modules.Hud.TurretFocusSignal.Changed += OnTurretFocusChanged;
            Y4NGZCore.Modules.Hud.StationHudHideSignal.Changed += OnStationHudHideChanged;
            _turretHidesHud = Y4NGZCore.Modules.Hud.TurretFocusSignal.IsFocused
                && Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations;

            bool visible = ComputeVisibility(respectPauseMenu: true);
            Overlay.Seed(visible, _lastHideReason);
            CardOverlay.Seed(visible, _lastHideReason);
            _lastPublishedUnderPauseMenu = ComputeVisibility(respectPauseMenu: false);

            // #731: the neutral read side for assemblies that may not reference this one
            // (Contracted's contract card). The live probe keeps a read between two publishes as
            // exact as reading IsVisible here; the seed makes the published value agree with it.
            // #823: the under-pause-menu channel is published the same way.
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.InstallLiveProbe(GetVisibilityThisFrame);
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.Set(visible);
            CoreUnderPauseMenu.InstallLiveProbe(GetUnderPauseMenuVisibilityThisFrame);
            CoreUnderPauseMenu.Publish(_lastPublishedUnderPauseMenu);
        }

        internal static void Shutdown()
        {
            if (!_initialized)
                return;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            Y4NGZCore.Modules.Hud.TerminalUseSignal.Changed -= SetTerminalInUse;
            Y4NGZCore.Modules.Hud.TurretFocusSignal.Changed -= OnTurretFocusChanged;
            Y4NGZCore.Modules.Hud.StationHudHideSignal.Changed -= OnStationHudHideChanged;
            _initialized = false;
            _gameplaySceneHandleValid = false;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            _lastHideReason = GameplayUiHideReason.None;
            _shipTransit = false;
            _manualHide = false;
            _insanityDropout = false;
            VisibilityChanged = null;
            UnderPauseMenuVisibilityChanged = null;
            TurretHudHideChanged = null;
            Overlay.DropListeners();
            CardOverlay.DropListeners();
            // #731: this owner's teardown, not the readers': the signal keeps their subscriptions
            // and returns to its unpublished "visible" so nothing is left hidden by a dead gate.
            Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal.Reset();
        }

        /// <summary>
        /// G1. Session teardown. Every cached identity here describes the session being left — the
        /// gameplay scene handle, this frame's answer, the terminal flag a disconnected terminal
        /// can no longer clear, #1560 (U2) the turret focus a destroyed console can no longer clear —
        /// so all of them are dropped and the gate is republished. On the disconnect path, the one caller,
        /// <c>TurretFocusSignal.Reset</c> has already run (<c>GameplayUiSessionPatches.ResetSessionState</c>) and its
        /// Changed(false) started the layers' return over <c>TurretFocusSignal.HudFadeSeconds</c>, so the focus is already
        /// clear here and the instant clear below changes nothing; it would let go at once only of a focus still set.
        /// </summary>
        internal static void ResetForSession()
        {
            _gameplaySceneHandleValid = false;
            _cachedVisibilityFrame = int.MinValue;
            _cachedUnderPauseMenuFrame = int.MinValue;
            _terminalInUse = false;
            _shipTransit = false;
            _manualHide = false;
            _insanityDropout = false;
            ApplyTurretHide(false, 0f);
            PublishCurrentState(force: true);
        }

        // #1560 (U2): the turret signal's subscriber. Every focus edge hides or shows over the shared fade time; #1523
        // (S2) only while the station setting is on.
        private static void OnTurretFocusChanged(bool focused) =>
            ApplyTurretHide(focused && Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations,
                Y4NGZCore.Modules.Hud.TurretFocusSignal.HudFadeSeconds);

        // #1523 (S2): [Hide HUD] At Stations changed: a piloted turret hides or shows the layers over the same fade time.
        private static void OnStationHudHideChanged(bool hide) =>
            ApplyTurretHide(hide && Y4NGZCore.Modules.Hud.TurretFocusSignal.IsFocused,
                Y4NGZCore.Modules.Hud.TurretFocusSignal.HudFadeSeconds);

        private static void ApplyTurretHide(bool hides, float seconds)
        {
            if (_turretHidesHud == hides)
                return;

            _turretHidesHud = hides;
            Action<bool, float> handlers = TurretHudHideChanged;
            if (handlers == null)
                return;

            try
            {
                handlers(hides, seconds);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Y4NGZUI] Turret HUD hide listener failed: {e.Message}");
            }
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

            // #1631 (SB1): a flip or a forced publish goes out below. While the layers stay hidden, a change of the
            // term hiding them reaches the gameplay HUD host alone (Overlay.Changed), so a fade the new term
            // switches at once snaps (GameplayUiOverlayChannel).
            float transitionSeconds = HudIdleFadeSettings.TransitionSeconds;
            // #1523 (P4): the planet card layer follows the same publication without the landing/takeoff term.
            CardOverlay.Publish(visible, _lastHideReason, transitionSeconds, force);
            if (!Overlay.Publish(visible, _lastHideReason, transitionSeconds, force))
                return;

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

        private static bool ComputeVisibility(bool respectPauseMenu)
        {
            GameplayUiHideReason reason = ComputeHideReason(respectPauseMenu);
            // #1631: only the overlay channel's term is kept; _lastHideReason describes IsVisible.
            if (respectPauseMenu && reason != GameplayUiHideReason.None)
                _lastHideReason = reason;
            return reason == GameplayUiHideReason.None;
        }

        /// <summary>
        /// The gate, as the first term that closes it (None while open). <paramref name="respectPauseMenu"/>
        /// false skips only the pause-menu term (#823); every other term is evaluated identically for
        /// both channels. <paramref name="hideHudTermsLast"/> checks the terminal after the round-end term, just before
        /// the Hide HUD key and the landing/takeoff window, so those three Hide HUD terms are named only when no other
        /// term holds.
        /// </summary>
        private static GameplayUiHideReason ComputeHideReason(bool respectPauseMenu, bool hideHudTermsLast = false)
        {
            if (_terminalInUse && !hideHudTermsLast)
                return GameplayUiHideReason.Terminal;

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
                return GameplayUiHideReason.Scene;
            if (!_gameplaySceneHandleValid || _gameplaySceneHandle != scene.handle)
            {
                if (scene.name != GameplaySceneName)
                    return GameplayUiHideReason.Scene;

                _gameplaySceneHandle = scene.handle;
                _gameplaySceneHandleValid = true;
            }

            // E1. Every Y4NGZ gameplay surface is a HUD surface, so all of them stand down while
            // vanilla hides its own HUD. Read once per frame with the rest of this computation.
            if (IsVanillaHudHidden())
                return GameplayUiHideReason.HideHud;

            if (respectPauseMenu)
            {
                PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                    ?? StartOfRound.Instance?.localPlayerController;
                bool pauseMenuClosed = player == null
                    || player.quickMenuManager == null
                    || !player.quickMenuManager.isMenuOpen;
                if (!pauseMenuClosed)
                    return GameplayUiHideReason.Pause;
            }

            // Read live, never cached: a modal that opens and closes between publishes must still
            // be reflected by the next IsVisible read.
            Func<bool> modalProbe = ExternalModalActiveProbe;
            try
            {
                if (modalProbe != null && modalProbe())
                    return GameplayUiHideReason.CompetingModal;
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
                if (roundEndProbe != null && roundEndProbe())
                    return GameplayUiHideReason.RoundEnd;
            }
            catch
            {
                // A throwing probe reads as "no round-end presentation".
            }

            // The loading text's read (LoadingTextGate) names the terminal here, after every term it keeps.
            if (_terminalInUse)
                return GameplayUiHideReason.Terminal;

            // #1631 (SB1): last, so it names the hide only while nothing above holds the layers. #1882 (R2b): the Hide HUD
            // key just before it, so the planet card layer, which shows through that window, hides under the key; the
            // insanity HUD dropout between the two.
            return HudManualHide.GateReason(_manualHide, _shipTransit, _insanityDropout);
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
