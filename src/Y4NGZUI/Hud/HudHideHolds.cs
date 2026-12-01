using System;
using System.Globalization;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Hud;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): the game side of the ship terminal's claim and of <c>[Hide HUD] During Landing, Takeoff And Report</c>
    /// for the landing and the takeoff.
    /// Vanilla's events go into <see cref="HudTerminalHold"/> and <see cref="HudShipTransitWindow"/>, which do every
    /// hold and release; this class only reads the game, times them with <see cref="HudIdleFadeSettings.TransitionSeconds"/>
    /// and tells <see cref="GameplayUiVisibility"/> when the landing/takeoff window opens or closes. #1560 (U2): the
    /// turret console's claim (<see cref="HudTurretFocusHold"/>) follows <see cref="TurretFocusSignal"/> with the signal's
    /// own time and leaves every group under the gameplay HUD host's root to the root's own dim;
    /// <see cref="MirroredStockAlpha(HUDElement)"/> keeps a surface under that root that mirrors a held stock group from
    /// taking it twice. #1523 (S2): both station claims, the terminal's and the turret's (a full hide, no floor), are
    /// gated on <see cref="StationHudHideSignal.HideAtStations"/> (<c>[Hide HUD] At Stations</c>, default on)
    /// and follow its changes at once while seated. #1882 (R2b): the Hide HUD key's hold (<see cref="HudManualHideHold"/>)
    /// is polled first every frame (<see cref="HudManualHide.Step"/>) and ends at once on the local player's death, at
    /// orbit, on a round or session reset and with the HUD or the round. Client-local: it reads vanilla state, the local
    /// signals and RPC deliveries every peer already receives and sends nothing. With the station setting and the
    /// landing, takeoff and report setting off, nothing held and the Hide HUD key set to None, the tick returns before
    /// any game read; with a key set it reads the local player's menu state every frame (allocation-free) for the
    /// previous-tick guard.
    /// </summary>
    internal static class HudHideHolds
    {
        internal static readonly HudTerminalHold TerminalHold = new HudTerminalHold();
        internal static readonly HudShipTransitWindow TransitWindow = new HudShipTransitWindow();
        internal static readonly HudTurretFocusHold TurretHold = new HudTurretFocusHold();
        internal static readonly HudManualHideHold ManualHold = new HudManualHideHold();

        // #1882 (R2b): the stock HUD's non-element roots ManualHold claims, filled on each turn-on and cleared after it:
        // ObjectScanner, PlayerCursor, IngamePlayerHUD/SpecialHUDGraphics.
        private static readonly Transform[] ManualRoots = new Transform[3];
        // #1882 (R2b): the theme's quota banner group and the host it was read from.
        private static GameplayHudHost _quotaHost;
        private static CanvasGroup _quotaGroup;
        // #1882 (R2b): HudManualHide.Busy on the previous tick.
        private static bool _manualBusy;

        private const string RpcStageFieldName = "__rpc_exec_stage";
        private const string RpcExecuteMemberName = "Execute";

        private static bool _installed;
        // False until every window hook applied: a window that could start and never end is never started.
        private static bool _transitHooked;

        private static AccessTools.FieldRef<NetworkBehaviour, int> _rpcStage;
        private static int _rpcExecute;
        private static bool _rpcStageResolved;

        private static float Seconds => HudIdleFadeSettings.TransitionSeconds;

        /// <summary>Called once from <c>UiPlugin.Awake</c>, before the visibility publish's tick registers.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                "HudHideHolds",
                Uninstall);
            // #1523 (S2): a change of [Hide HUD] At Stations re-observes both station claims in the publisher's call.
            StationHudHideSignal.Changed += OnStationHudHideChanged;
            if (HudVisibilitySettings.HideHudDuringTransitAndReport != null)
                HudVisibilitySettings.HideHudDuringTransitAndReport.SettingChanged += OnTransitSettingChanged;
            // #1560 (U2): the exit edge releases in the publisher's own call, as a quit does for the terminal.
            TurretFocusSignal.Changed += OnTurretFocusChanged;

            if (harmony != null)
            {
                // The tick alone drives the terminal hold; these only make a quit or a death release in its own call.
                TryPatch(harmony, typeof(HudTerminalHoldPatches),
                    "the terminal hold releases on the next frame after a quit or a death, and so does the Hide HUD key's");
                _transitHooked = TryPatch(harmony, typeof(HudShipTransitPatches),
                    "[Hide HUD] During Landing, Takeoff And Report hides nothing for the landing or the takeoff and the theme's loading cover never arms");
                // The tick's shipHasLanded read is the same fallback; this adds a sequence that ends without landing.
                TryPatch(harmony, typeof(HudLandingSequencePatch),
                    "a landing hold on a moon without a clock ends when the ship has landed");
                TryPatch(harmony, typeof(HudDropoutAudioPatch),
                    "the HUD's sounds keep playing while the insanity HUD dropout hides the HUD");
            }

            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                "HudHideHolds",
                Tick);
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            StationHudHideSignal.Changed -= OnStationHudHideChanged;
            if (HudVisibilitySettings.HideHudDuringTransitAndReport != null)
                HudVisibilitySettings.HideHudDuringTransitAndReport.SettingChanged -= OnTransitSettingChanged;
            HudVisibilitySettings.UnbindHotkey();
            TurretFocusSignal.Changed -= OnTurretFocusChanged;
            ResetForSession();
            ManualHold.Teardown();
        }

        private static void Tick()
        {
            TickManualHide();

            bool transit = TransitWindow.HidesGameplayLayers;
            bool hideAtStations = StationHudHideSignal.HideAtStations;
            bool turret = (hideAtStations && TurretFocusSignal.IsFocused) || TurretHold.Held || TurretHold.FadingIn;
            if (!transit && !turret && !TerminalHold.Held && !hideAtStations)
                return;

            // HUDManager or StartOfRound gone with their scene: whatever is held belongs to the session left.
            StartOfRound round = StartOfRound.Instance;
            if (HUDManager.Instance == null || round == null)
            {
                if (transit || TerminalHold.Held || TurretHold.Held || TurretHold.FadingIn)
                    ResetForSession();
                return;
            }

            ObserveTerminal();
            if (turret)
                ObserveTurret();
            if (!transit)
                return;

            // The landing's fallback end, polled too: StartOfRound.cs:2921 sets it on the sequence's last step.
            if (TransitWindow.LandingStep(round.shipHasLanded, false, Seconds))
                GameplayUiVisibility.SetShipTransit(false, publish: true);
            else
                TransitWindow.Reassert(Seconds);
        }

        /// <summary>
        /// The terminal hold's one state source: the local player's inTerminalMenu (Terminal.cs:1582, 1665). #1523 (S2):
        /// enabled by <see cref="StationHudHideSignal.HideAtStations"/>. A player still seated while the ship leaves keeps
        /// the claim, being still at the station, and lets go on the way out.
        /// </summary>
        private static void ObserveTerminal()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB player = network != null ? network.localPlayerController : null;
            TerminalHold.Observe(HUDManager.Instance, player != null && player.inTerminalMenu,
                StationHudHideSignal.HideAtStations, Seconds);
        }

        /// <summary>QuitTerminal or KillPlayer just ran: a hold whose terminal state dropped releases in this call.</summary>
        internal static void OnTerminalMaybeLeft()
        {
            if (TerminalHold.Held)
                ObserveTerminal();
        }

        /// <summary>
        /// #1882 (R2b): the Hide HUD key, polled every frame before anything else in the tick may return. With no key set
        /// and nothing held it only removes a group the hold added once its fade back has landed; otherwise
        /// <see cref="HudManualHide.Step"/> decides from this frame's game and the previous tick's menu state, and this
        /// applies it. A HUD or its container destroyed or replaced under the hold
        /// (<see cref="HudManualHideHold.Replaced"/>) releases it as a missing HUD does: a new HUD's Awake swaps
        /// <c>HUDManager.Instance</c> with no frame between that has none.
        /// </summary>
        private static void TickManualHide()
        {
            UnityEngine.InputSystem.Key key = HudVisibilitySettings.HideHudKey;
            if (key == UnityEngine.InputSystem.Key.None && !ManualHold.On)
            {
                _manualBusy = false;
                ManualHold.Pump();
                return;
            }

            HudManualHideInput input = HudManualHideKey.Read(key, _manualBusy);
            input.HudReplaced = ManualHold.Replaced(HUDManager.Instance);
            _manualBusy = HudManualHide.Busy(input);
            switch (HudManualHide.Step(ManualHold.On, input))
            {
                case HudManualHideStep.TurnOn:
                    TurnManualHideOn();
                    break;
                case HudManualHideStep.TurnOff:
                    ManualHold.Release(GameplayUiTransitionFade.ManualHideSeconds);
                    GameplayUiVisibility.SetManualHide(false, immediate: false, publish: true);
                    break;
                case HudManualHideStep.Release:
                    ReleaseManualHide(publish: true);
                    break;
                case HudManualHideStep.Keep:
                    ManualHold.Reassert(QuotaGroup(), GameplayUiTransitionFade.ManualHideSeconds);
                    break;
            }

            ManualHold.Pump();
        }

        // #1882 (R2b): the key's hold on over its own fade, then its gate term.
        private static void TurnManualHideOn()
        {
            TurnOn(ManualHold, GameplayUiTransitionFade.ManualHideSeconds);
            GameplayUiVisibility.SetManualHide(true, immediate: false, publish: true);
        }

        /// <summary>
        /// Turns <paramref name="hold"/> on over <c>HUDManager.Instance</c> (which must exist) and the quota banner, fading
        /// out over <paramref name="fadeSeconds"/>. The roots are read once per turn-on; the game view (playerScreenTexture)
        /// and the animated IngamePlayerHUD container are passed so no root that is, or holds, either is ever claimed.
        /// </summary>
        internal static void TurnOn(HudManualHideHold hold, float fadeSeconds)
        {
            HUDManager hud = HUDManager.Instance;
            Transform gameView = hud.playerScreenTexture != null ? hud.playerScreenTexture.transform : null;
            Transform hudRoot = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            // The scan nodes' parent; Contracted's survey marks share it.
            RectTransform[] nodes = hud.scanElements;
            ManualRoots[0] = nodes != null && nodes.Length > 0 && nodes[0] != null ? nodes[0].parent : null;
            // The cursor icon's parent, which also holds the hover tip (cursorTip).
            PlayerControllerB player = HudManualHideKey.LocalPlayer();
            ManualRoots[1] = player != null && player.cursorIcon != null ? player.cursorIcon.transform.parent : null;
            // Tips, global notifications and vanilla's other special graphics; not the container's own animated group.
            ManualRoots[2] = hudRoot != null ? hudRoot.Find("SpecialHUDGraphics") : null;
            hold.TurnOn(hud, QuotaGroup(), ManualRoots, gameView, hudRoot, fadeSeconds);
            Array.Clear(ManualRoots, 0, ManualRoots.Length);
        }

        /// <summary>
        /// #1882 (R2b): the theme's quota banner group, which ignores the host root's gate; read again only for a new host,
        /// and only while a host exists.
        /// </summary>
        internal static CanvasGroup QuotaGroup()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            if (host == null)
            {
                _quotaHost = null;
                _quotaGroup = null;
                return null;
            }

            if (!ReferenceEquals(host, _quotaHost))
            {
                Transform layer = GameplayHudHost.PrefabParent(HudSurface.Quota);
                _quotaGroup = layer != null ? layer.GetComponent<CanvasGroup>() : null;
                _quotaHost = GameplayHudHost.Instance;
            }

            return _quotaGroup;
        }

        /// <summary>
        /// #1882 (R2b): <c>KillPlayer</c> just ran for <paramref name="player"/>. The local player's death ends the Hide
        /// HUD key's hold and the insanity HUD dropout in this call; another player's changes nothing. The tick's
        /// isPlayerDead read is the backstop for each.
        /// </summary>
        internal static void OnPlayerKilled(PlayerControllerB player)
        {
            bool localDead = player != null && ReferenceEquals(player, HudManualHideKey.LocalPlayer()) && player.isPlayerDead;
            if (HudManualHide.KillReleases(ManualHold.On, localDead, localDead))
                ReleaseManualHide(publish: true);
            if (localDead)
                HudDropout.End();
        }

        /// <summary>
        /// #1882 (R2b): every way out of the Hide HUD key's hold but the key itself: at once, this holder only, the toggle
        /// off. <paramref name="publish"/> false where something else publishes the gate in the same frame.
        /// </summary>
        private static void ReleaseManualHide(bool publish)
        {
            if (ManualHold.On)
                ManualHold.Release(0f);
            GameplayUiVisibility.SetManualHide(false, immediate: true, publish);
        }

        /// <summary>
        /// #1560 (U2): the turret hold's one state source, the published focus, released over the shared fade time
        /// (<see cref="TurretFocusSignal.HudFadeSeconds"/>). #1523 (S2): held at 0, a full hide, only while
        /// <see cref="StationHudHideSignal.HideAtStations"/> is on, which the hold takes as its enabled flag; off takes
        /// no claim at all. A group under the gameplay HUD host's root is left to the root's own hide of the same time.
        /// </summary>
        private static void ObserveTurret()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            TurretHold.Observe(HUDManager.Instance, TurretFocusSignal.IsFocused, StationHudHideSignal.HideAtStations,
                TurretFocusSignal.HudFadeSeconds, host != null ? host.transform : null);
        }

        // #1560 (U2): a focus edge, observed in the publisher's call; the tick keeps the hold re-asserted.
        private static void OnTurretFocusChanged(bool focused) => ObserveTurret();

        /// <summary>
        /// #1560 (U2): the alpha a Y4NGZUI surface drawn under the gameplay HUD host's root mirrors from
        /// <paramref name="element"/>'s group. The root's turret hide already covers that surface, so while the turret hold
        /// alone drives the group (<see cref="HudTurretFocusHold.Drives"/>: held, or carried back by its
        /// release's fade-in) the mirror reads what that hold hands back (<see cref="HudSuppressionRegistry.TryGetHandBackAlpha"/>:
        /// the element's latest target, whoever wrote it, which the fade-in lands the group on, so the hand-over to the live
        /// alpha has no jump) instead of the group's. Otherwise the live alpha, so a hiding holder (the terminal, the
        /// landing/takeoff window) still hides the surface. 1 without an element or a group.
        /// </summary>
        internal static float MirroredStockAlpha(HUDElement element)
        {
            if (!DrivenByTurret(element, out CanvasGroup group))
                return group != null ? group.alpha : 1f;

            // #1882 (R2b): the mirrored alpha carries HUD opacity, so its fallback does too.
            return HudSuppressionRegistry.TryGetHandBackAlpha(group, out float handBack)
                ? handBack
                : VanillaHudElementAlpha.Shown(element, 1f);
        }

        // The element's group (null without one), and whether the turret hold alone drives it. No registry read unless
        // the turret hold holds or fades back in.
        private static bool DrivenByTurret(HUDElement element, out CanvasGroup group)
        {
            group = element != null ? element.canvasGroup : null;
            return (TurretHold.Held || TurretHold.FadingIn) && TurretHold.Drives(group);
        }

        internal static void OnLandingCommitted()
        {
            if (_transitHooked
                && TransitWindow.BeginLanding(HUDManager.Instance, HudVisibilitySettings.HidesHudDuringTransitAndReport, Seconds))
                GameplayUiVisibility.SetShipTransit(true, publish: true);
        }

        internal static void OnTakeoff()
        {
            if (_transitHooked
                && TransitWindow.BeginTakeoff(HUDManager.Instance, HudVisibilitySettings.HidesHudDuringTransitAndReport, Seconds))
                GameplayUiVisibility.SetShipTransit(true, publish: true);
        }

        /// <summary>From <see cref="ClockQuotaVisibleWriterPatch"/>: the clock intro releases the landing in this call.</summary>
        internal static void OnQuotaVisibleSet(bool visible)
        {
            if (TransitWindow.QuotaVisibleSet(visible, Seconds))
                GameplayUiVisibility.SetShipTransit(false, publish: true);
        }

        internal static void OnLandingSequenceStep(bool ended)
        {
            if (TransitWindow.Phase != HudShipTransitPhase.Landing)
                return;

            StartOfRound round = StartOfRound.Instance;
            if (TransitWindow.LandingStep(round != null && round.shipHasLanded, ended, Seconds))
                GameplayUiVisibility.SetShipTransit(false, publish: true);
        }

        /// <summary>
        /// The start of EndOfGame. Unpublished on purpose: the coroutine's first step runs inside the same
        /// StartCoroutine call (StartOfRound.cs:3104) and reaches vanilla's HideHUD(true) (:3222) with no yield,
        /// whose postfix (GameplayUiSessionPatches.PostHideHUD) publishes the gate closed for HideHud, so the
        /// layers never read as shown in between; the per-frame publish settles any other case.
        /// </summary>
        internal static void OnOrbit()
        {
            // #1882 (R2b): the round is over, and so is the Hide HUD key's hold.
            ReleaseManualHide(publish: false);
            if (TransitWindow.Orbit(Seconds))
                GameplayUiVisibility.SetShipTransit(false, publish: false);
        }

        /// <summary>
        /// A round reset: the window's hold goes at once, holder-wide, never through ForceRestoreAll. #1882 (R2b): so does
        /// the Hide HUD key's, here and on every session reset.
        /// </summary>
        internal static void ResetTransit()
        {
            TransitWindow.Reset();
            GameplayUiVisibility.SetShipTransit(false, publish: false);
            ReleaseManualHide(publish: false);
        }

        /// <summary>
        /// A session reset (disconnect, the HUD or StartOfRound destroyed, teardown): every hold goes at once.
        /// </summary>
        internal static void ResetForSession()
        {
            TerminalHold.Reset();
            TurretHold.Reset();
            ResetTransit();
        }

        // #1523 (S2): [Hide HUD] At Stations changed: a seated player's terminal and turret claims follow in this call.
        private static void OnStationHudHideChanged(bool hide)
        {
            if (HUDManager.Instance != null)
                ObserveTerminal();
            if (TurretFocusSignal.IsFocused || TurretHold.Held)
                ObserveTurret();
        }

        private static void OnTransitSettingChanged(object sender, EventArgs args)
        {
            if (!HudVisibilitySettings.HidesHudDuringTransitAndReport && TransitWindow.Disable(Seconds))
                GameplayUiVisibility.SetShipTransit(false, publish: true);
        }

        /// <summary>
        /// True when <paramref name="behaviour"/>'s RPC body runs as a delivered call (NGO enters a ClientRpc in
        /// the send stage on the server too). Fails open when the stage field cannot be bound: the non-server
        /// guard alone already matches every vanilla delivery (StartOfRound.cs:2787, 5309).
        /// </summary>
        internal static bool IsRpcExecuting(NetworkBehaviour behaviour)
        {
            if (!_rpcStageResolved)
                ResolveRpcStage();

            return _rpcStage == null || behaviour == null || _rpcStage(behaviour) == _rpcExecute;
        }

        // Bound by name, as Y4NGZBloodFX's BloodFXRpcStage: NGO renumbered the enum between releases.
        private static void ResolveRpcStage()
        {
            _rpcStageResolved = true;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(NetworkBehaviour), RpcStageFieldName);
                Type stageType = field != null ? field.FieldType : null;
                if (stageType == null
                    || !stageType.IsEnum
                    || Enum.GetUnderlyingType(stageType) != typeof(int)
                    || !Enum.IsDefined(stageType, RpcExecuteMemberName))
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] NetworkBehaviour.{RpcStageFieldName} not found; "
                        + "the landing hold starts on every non-host landing call.");
                    return;
                }

                _rpcExecute = Convert.ToInt32(Enum.Parse(stageType, RpcExecuteMemberName), CultureInfo.InvariantCulture);
                _rpcStage = AccessTools.FieldRefAccess<NetworkBehaviour, int>(field);
            }
            catch (Exception e)
            {
                _rpcStage = null;
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Could not bind NetworkBehaviour.{RpcStageFieldName}; "
                    + $"the landing hold starts on every non-host landing call. {e.Message}");
            }
        }

        private static bool TryPatch(Harmony harmony, Type patch, string degraded)
        {
            try
            {
                harmony.PatchAll(patch);
                return true;
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] {patch.Name} was not applied ({e.GetType().Name}: {e.Message}); "
                    + degraded + ".");
                return false;
            }
        }
    }

    /// <summary>#1631 (SB1): the terminal hold's ways out that clear inTerminalMenu, released in their own call.</summary>
    [HarmonyPatch]
    internal static class HudTerminalHoldPatches
    {
        // Terminal.cs:1659-1665.
        [HarmonyPatch(typeof(Terminal), nameof(Terminal.QuitTerminal))]
        [HarmonyPostfix]
        private static void PostQuitTerminal() => HudHideHolds.OnTerminalMaybeLeft();

        // PlayerControllerB.cs:6754-6775: a death clears inTerminalMenu without QuitTerminal. #1882 (R2b): the local
        // player's death also ends the Hide HUD key's hold.
        [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer))]
        [HarmonyPostfix]
        private static void PostKillPlayer(PlayerControllerB __instance)
        {
            HudHideHolds.OnTerminalMaybeLeft();
            HudHideHolds.OnPlayerKilled(__instance);
        }
    }

    /// <summary>
    /// #1631 (SB1): the landing and takeoff window's vanilla edges, every one reached on every peer. #1523 G3d: the
    /// loading cover (<see cref="LoadingScreenHud"/>) arms on the landing edge and resets on the others, whatever the
    /// [Hide HUD] rows say.
    /// </summary>
    [HarmonyPatch]
    internal static class HudShipTransitPatches
    {
        // StartOfRound.cs:2772-2806: the host commits the landing only as the server in ship phase.
        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPrefix]
        private static void PreStartGame(StartOfRound __instance, out bool __state) =>
            __state = __instance != null && __instance.IsServer && __instance.inShipPhase;

        [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.StartGame))]
        [HarmonyPostfix]
        private static void PostStartGame(bool __state)
        {
            if (!__state)
                return;
            LoadingScreenHud.Arm();
            HudHideHolds.OnLandingCommitted();
        }

        // StartOfRound.cs:736-768: a non-host peer's landing branch runs only for a delivered call (:750) off the
        // server (:755). Read in the prefix: the body resets the stage (:754).
        [HarmonyPatch(typeof(StartOfRound), "ResetPlayersLoadedValueClientRpc")]
        [HarmonyPrefix]
        private static void PreResetPlayersLoadedValue(StartOfRound __instance, bool landingShip)
        {
            if (!landingShip || __instance == null || __instance.IsServer || !HudHideHolds.IsRpcExecuting(__instance))
                return;
            LoadingScreenHud.Arm();
            HudHideHolds.OnLandingCommitted();
        }

        // StartOfRound.cs:3015-3023, from EndGameClientRpc (:3010) and every auto-leave (gameOverAnimation, :2723).
        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        private static void PostShipLeave()
        {
            LoadingScreenHud.Reset();
            HudHideHolds.OnTakeoff();
        }

        // StartOfRound.cs:3104: EndOfGameClientRpc creates and starts the per-client EndOfGame coroutine.
        [HarmonyPatch(typeof(StartOfRound), "EndOfGame")]
        [HarmonyPostfix]
        private static void PostEndOfGame()
        {
            LoadingScreenHud.Reset();
            HudHideHolds.OnOrbit();
        }

        // StartOfRound.cs:3840: the round's reset into the next ship phase.
        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        private static void PostShipReadyToLand()
        {
            LoadingScreenHud.Reset();
            HudHideHolds.ResetTransit();
        }
    }

    /// <summary>
    /// #1631 (SB1): each step of openingDoorsSequence (StartOfRound.cs:2828-2925), as the landing's fallback end:
    /// a step after which the ship has landed (:2921) or the sequence has ended, normally or by an exception. A
    /// void finalizer observes and rethrows; it never swallows the exception. #1523 G3d: every step also ends the
    /// loading cover's load, since vanilla starts the sequence only after clearing the loading text (RoundManager.cs:1562-1565).
    /// </summary>
    [HarmonyPatch]
    internal static class HudLandingSequencePatch
    {
        private static MethodBase TargetMethod()
        {
            MethodInfo opening = AccessTools.Method(typeof(StartOfRound), "openingDoorsSequence");
            return opening != null ? AccessTools.EnumeratorMoveNext(opening) : null;
        }

        [HarmonyFinalizer]
        private static void Finalizer(bool __result, Exception __exception)
        {
            LoadingScreenHud.LoadEnded();
            HudHideHolds.OnLandingSequenceStep(__exception != null || !__result);
        }
    }
}
