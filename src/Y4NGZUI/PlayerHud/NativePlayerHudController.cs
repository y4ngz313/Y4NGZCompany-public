using System;
using System.Globalization;
using System.Reflection;
using BepInEx.Bootstrap;
using Dissonance;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// The Vitals driver. It exists only while Y4NGZUI owns Vitals and draws nothing itself.
    /// <para>#1523 (S3): a Vitals prefab draws the vitals on the theme canvas and claims the stock player-info group
    /// itself. The controller binds that group to the Vitals slot (<see cref="VitalsLookState"/>), reads vanilla
    /// every frame and replays it through <see cref="IHudVitalsView"/>; vanilla's own triggers reach the prefab
    /// from <see cref="VitalsHealthCuePatch"/> and <see cref="VitalsGetItemCuePatch"/>.</para>
    /// <para>Y4NGZUI owns Vitals under Hairline, and under Immersive while the theme hands out the frame's vitals; never
    /// under Vanilla or while a HUD mod owns the vitals. The controller holds the planet info card
    /// (<see cref="PlanetCardMount"/>) when <see cref="PlanetCardPresenter.Holds"/> says so: always under Hairline, under
    /// Immersive only while the theme hands out the frame's moon card. While it holds the card it ticks its
    /// <see cref="PlanetCardPresenter"/>. Under Hairline <c>[Elements] Show Planet Information</c> turns the card off;
    /// under Immersive the card always shows (<see cref="PlanetCardPresenter.Shows"/>). Under the Immersive frame it also
    /// feeds the frame's vitals and utility slot.</para>
    /// </summary>
    internal sealed class NativePlayerHudController : MonoBehaviour, IVitalsLookSink
    {
        private const string EladsGuid = "me.eladnlg.customhud";
        // #1523 (S3): HUDManager.Update's HUDElement lerp rate and where the mirrored fade lands; vanilla's
        // battery meter scale (fill = charge / 1.3) and the fill it blinks below.
        private const float VanillaFadeRate = 10f;
        private const float FadeSnapEpsilon = 0.001f;
        private const float VanillaBatteryScale = 1.3f;
        private const float VanillaBlinkFill = 0.2f;

        private static NativePlayerHudController _instance;
        private static bool _conflictWarningShown;
        private static bool _ownershipSubscribed;

        private HUDManager _hud;
        // #1882 (C4): the host this controller was built under (it sits in that host's PlayerInfoLayer); Ensure rebinds the
        // Vitals driver once the current host is another one (VitalsHostRebind).
        private GameplayHudHost _host;
        private PlayerControllerB _player;

        private CanvasGroup _originalPlayerInfoGroup;
        private Transform _cinematicGraphics;
        private PlanetCardMount _planetCard;
        // The theme's PlanetCard view over the held card; null while the mount holds none.
        private PlanetCardPresenter _planetCardPresenter;
        private bool _presentationRestored;

        // #1523 (S3): the Vitals slot, bound to the stock player-info group a Vitals prefab claims.
        private VitalsLookState _lookState;
        // #1882 (C4): Oxygen's and InsanityDisplay's bars on this host's Vitals prefab instance; built in Initialize.
        private HairlineModMeters _modMeters;

        // #1523 (S3): the Vitals prefab, while one draws the vitals, and the last vanilla reading it mirrors,
        // so a replay needs no vanilla event. Strings change only with their source.
        private IHudVitalsView _prefabView;
        private int _prefabHealth;
        private float _prefabSprint;
        private float _prefabDamage;
        private bool _prefabMic;
        private string _prefabWeight;
        private bool _prefabBatteryShown;
        private float _prefabBatteryCharge;
        private int _prefabBatteryPercent = int.MinValue;
        private string _prefabBatteryText;
        private bool _prefabBlink;
        private int _prefabBlinkPlayed = -1;
        private bool _prefabUtilityShown;
        private Sprite _prefabUtilityIcon;
        private float _prefabAlpha = float.NaN;
        // #1882 (R2b): the HUD opacity _prefabAlpha carries (HudOpacity.Carry).
        private float _prefabFactor = HudOpacity.Max;
        // The frame's vitals' own reading (IVisorVitalsView), read and replayed with the rest while a frame view draws.
        private bool _visorUtilitySelected;
        private VisorHotbarGauge _visorUtilityGauge;
        private int _visorPounds;
        private VisorHotbarGauge _visorOxygen;
        private readonly HotbarGaugeReader _utilityGauge = new HotbarGaugeReader(HotbarAmmoProvider.UtilityFeed);
        // A reading exists, so a view a theme change attaches can take it at once.
        private bool _hasReading;

        /// <summary>
        /// #1523: subscribes the hot switch. Called once from the plugin's Awake; subscribing
        /// resolves nothing, so ownership is still first queried at HUDManager.Start.
        /// </summary>
        internal static void Initialize()
        {
            if (_ownershipSubscribed)
                return;
            _ownershipSubscribed = true;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
        }

        internal static void Shutdown()
        {
            if (!_ownershipSubscribed)
                return;
            _ownershipSubscribed = false;
            HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
        }

        /// <summary>
        /// #1523: the hot switch, driven by events and never by LateUpdate. Vitals lost: the live
        /// controller restores the stock presentation at once and destroys itself. Vitals gained:
        /// the ordinary <see cref="Ensure"/> path builds a fresh controller, which captures the
        /// (by then restored) stock presentation exactly as it does at HUDManager.Start.
        /// </summary>
        private static void OnOwnershipChanged()
        {
            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals))
            {
                if (_instance != null)
                    _instance.StandDown();
                return;
            }

            HUDManager hud = HUDManager.Instance;
            if (hud != null)
                Ensure(hud);
        }

        internal static void Ensure(HUDManager hud)
        {
            // #615 task 4.1: the shared coordination layer is built FIRST, unconditionally, and
            // Vitals ownership (#1523; the HUD theme is one of its inputs) gates only the
            // Vitals driver below it.
            //
            // The order matters and it is not the obvious one. GameplayHudHost paints nothing of
            // its own: Ensure builds a RectTransform + CanvasGroup root and BuildLayers adds
            // bare RectTransform layers - there is no Graphic,
            // Image or Text anywhere in that type. What it provides is the shared anchor space and
            // the GameplayUiVisibility-driven fade that other systems parent into, INCLUDING one
            // outside this assembly: LethalCCTV's spotting-alert arcs resolve
            // GameplayHudHostBridge.SourceCanvas / EdgeAlertLayer by name
            // (LethalCCTV/Facility/Cameras/CctvSpottingAlertHud.cs:105,132). Gating the host would
            // silently push those arcs onto vanilla's canvas root - a cross-mod presentation change
            // the HUD theme never promised, on a mod that has no way to know why.
            //
            // So: host first, gate second. Nothing of the Vitals driver is constructed while
            // Vitals is not Y4NGZUI's - no controller object, and CaptureVanillaPresentation never
            // runs, which is what leaves the vanilla player-info presentation untouched rather
            // than captured-and-restored.
            GameplayHudHost host = GameplayHudHost.Ensure(hud);

            if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals))
                return;

            // #1882 (C4): a duplicate HUDManager's Awake only defers the old manager's Destroy, so this Start may have just
            // built a new host while the controller under the old one lives on: it stands down now (its slot, listeners and
            // the stock presentation go back at once) and a new one is built under the new host. Only HUDManager.Instance
            // stands it down or builds one; a stale manager's call stops here, after the host Ensure above.
            NativePlayerHudController current = _instance;
            VitalsHostRebind.Step step = VitalsHostRebind.Decide(
                hud, HUDManager.Instance, host, current, current != null ? current._host : null);
            if (step == VitalsHostRebind.Step.Skip || step == VitalsHostRebind.Step.Keep)
                return;
            if (step == VitalsHostRebind.Step.Replace)
                current.StandDown();

            if (HasExternalEladsHud())
            {
                WarnConflictOnce(hud);
                return;
            }

            var go = new GameObject("Y4NGZ_NativePlayerHudController");
            go.transform.SetParent(host.PlayerInfoLayer, false);
            _instance = go.AddComponent<NativePlayerHudController>();
            _instance.Initialize(hud, host);
        }

        private void Initialize(HUDManager hud, GameplayHudHost host)
        {
            _hud = hud;
            _host = host;
            _lookState = new VitalsLookState(this);
            // #1882 (C4): the mod meters' bars, and InsanityDisplay's "Meter enabled" read once for this HUD session.
            _modMeters = new HairlineModMeters(OxygenMeterReader.Shared, InsanityMeterReader.Shared);
            InsanityMeterReader.Shared?.Refresh();
            CaptureVanillaPresentation();
            // The planet card leaves PlayerInfo before a Vitals prefab claims that group.
            SyncPlanetCard();
            HudThemePackages.Changed += OnThemePackagesChanged;
            PlayerHudSettings.SettingsChanged += OnSettingsChanged;
            // #1523 (S3): bound once the stock player-info group is captured; a Vitals prefab attaches here.
            _lookState.Bind();
            // A Vitals prefab may have just attached: what docks beside it (the perk status row) re-lays out now.
            GameplayHudHost.RequestLayout();
        }

        private void OnDestroy()
        {
            _lookState.ReleaseTheme();
            ReleaseModMeters();
            Unsubscribe();
            RestoreVanillaPresentation();
            if (_instance == this)
                _instance = null;
        }

        private void Unsubscribe()
        {
            HudThemePackages.Changed -= OnThemePackagesChanged;
            PlayerHudSettings.SettingsChanged -= OnSettingsChanged;
        }

        /// <summary>
        /// #1523: Vitals was lost. Everything happens now, not at the deferred Destroy: the theme
        /// lets go of the stock group first; the slot is released so a Vitals-gained in the same frame
        /// builds a fresh controller; the listeners go before the restore so no theme or settings
        /// event can re-apply anything to the stock HUD this object is handing back; and the
        /// component is disabled so its LateUpdate cannot run again before Unity destroys it.
        /// </summary>
        private void StandDown()
        {
            _lookState.ReleaseTheme();
            ReleaseModMeters();
            if (_instance == this)
                _instance = null;
            Unsubscribe();
            RestoreVanillaPresentation();
            enabled = false;
            UnityEngine.Object.Destroy(gameObject);
        }

        // #1882 (C4): the bars' references and the insanity reader's player go with the driver; the bars stay on their
        // instance and go with it.
        private void ReleaseModMeters()
        {
            _modMeters.Release();
            InsanityMeterReader.Shared?.SetPlayer(null);
        }

        private void LateUpdate()
        {
            // #1523 G3d: before any player gate, so the landing intro card follows vanilla's animator on every frame.
            _planetCardPresenter?.Tick(PlanetInformationShown);
            if (!ResolvePlayer())
                return;

            DrivePrefab();
        }

        private bool ResolvePlayer()
        {
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            if (player == null)
                return false;
            _player = player;
            return true;
        }

        private void CaptureVanillaPresentation()
        {
            _originalPlayerInfoGroup = _hud?.PlayerInfo?.canvasGroup;
        }

        // The planet info card is held, and drawn through the theme's PlanetCard view, unless the Immersive frame draws the
        // vitals without its moon card; then the card stays vanilla's. A package change that keeps the card held (Hairline
        // and the frame with its moon card) re-applies Show Planet Information, which counts under Hairline only.
        private void SyncPlanetCard()
        {
            bool hold = PlanetCardPresenter.Holds(
                HudThemePackages.RendererFor(HudSurface.Vitals), HudThemePackages.RendererFor(HudSurface.PlanetCard));
            if (hold == (_planetCard != null))
            {
                ApplyPlanetInformation();
                return;
            }
            if (!hold)
            {
                ReleasePlanetCard();
                return;
            }

            Transform card = _originalPlayerInfoGroup != null
                ? FindDescendant(_originalPlayerInfoGroup.transform, "CinematicGraphics")
                : null;
            GameplayHudHost host = GameplayHudHost.Instance;
            PlanetCardMount mount = host?.PlanetCard;
            if (card == null || mount == null || !mount.Capture(card))
                return;
            _cinematicGraphics = card;
            _planetCard = mount;
            _planetCardPresenter = new PlanetCardPresenter(mount, _hud, host.PlanetCardLayer.GetComponent<CanvasGroup>());
            ApplyPlanetInformation();
        }

        // The planet info card back to PlayerInfo, exactly: parent, sibling, pose and active state. The theme's PlanetCard
        // view goes first and unparks the card.
        private void ReleasePlanetCard()
        {
            _planetCardPresenter?.Release();
            _planetCardPresenter = null;
            _planetCard?.Restore();
            _planetCard = null;
            _cinematicGraphics = null;
        }

        // Idempotent (#1523): a stand-down restores immediately, and the OnDestroy that follows it
        // must not restore a second time over a controller that may already have replaced this one.
        private void RestoreVanillaPresentation()
        {
            if (_presentationRestored)
                return;
            _presentationRestored = true;

            // The planet info card goes back on every path (stand-down, theme release, OnDestroy). "Show Planet
            // Information" toggles its active state only while this controller holds it.
            ReleasePlanetCard();
            ResetPrefabFade();
        }

        // [Elements] Show Planet Information under Hairline: off deactivates the held card, so neither it nor the theme's
        // PlanetCard view draws. Under Immersive the held card stays active whatever the key holds.
        private void ApplyPlanetInformation()
        {
            if (_cinematicGraphics != null)
                _cinematicGraphics.gameObject.SetActive(PlanetInformationShown);
        }

        private static bool PlanetInformationShown =>
            PlanetCardPresenter.Shows(PlayerHudSettings.ShowPlanetInformation?.Value ?? true);

        // #1523 (S3): a prefab renderer, or the Immersive frame's, draws the vitals elsewhere and claims the stock
        // player-info group (TopLeftCorner) itself, so the slot binds that group.
        Transform IVitalsLookSink.OutsideRoot(HudSurfaceRenderer renderer) =>
            (renderer is HudPrefabRenderer || renderer is VisorFrameRenderer) && _originalPlayerInfoGroup != null
                ? _originalPlayerInfoGroup.transform
                : null;

        /// <summary>
        /// #1523 (S3): a vanilla vitals trigger as it fires (<see cref="VitalsHealthCuePatch"/>,
        /// <see cref="VitalsGetItemCuePatch"/>), played on the Vitals prefab while one draws the vitals.
        /// </summary>
        internal static void ForwardVanillaCue(HudMotionCue cue)
        {
            NativePlayerHudController controller = _instance;
            if (controller != null)
                controller.ForwardPrefabCue(cue);
        }

        /// <summary>
        /// #1882 (R2b): the Vitals prefab sub-layer while this controller eases it with HUD opacity
        /// (<see cref="FadePrefabVitals"/>, until <see cref="ResetPrefabFade"/>), for HUD opacity's rescale of the layer and
        /// of what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup OpacityLayer
        {
            get
            {
                NativePlayerHudController controller = _instance;
                return controller != null && !float.IsNaN(controller._prefabAlpha)
                    ? GameplayHudHost.PrefabLayerGroup(HudSurface.Vitals)
                    : null;
            }
        }

        private void ForwardPrefabCue(HudMotionCue cue)
        {
            IHudVitalsView view = _lookState != null ? _lookState.Attachment as IHudVitalsView : null;
            if (view != null)
                view.Play(cue);
        }

        // #1523 (S3): one frame of the Vitals prefab: read vanilla, re-hide the stock group it claims, then
        // replay. Nothing while no prefab draws the vitals.
        private void DrivePrefab()
        {
            IHudVitalsView view = _lookState.Attachment as IHudVitalsView;
            if (!ReferenceEquals(view, _prefabView))
            {
                _prefabView = view;
                _prefabBlinkPlayed = -1;
                if (view == null)
                    ResetPrefabFade();
            }
            if (view == null)
            {
                // #1882 (C4): no instance, so no bars: they went with it.
                _modMeters.Release();
                // Nothing read while no view draws: a view a later theme change attaches waits for this drive's reading.
                _hasReading = false;
                return;
            }

            ReadPrefabVitals();
            // Vanilla's pings raise the claimed group's target again; the claim re-hides it before this frame
            // renders, and the whole state is replayed after it.
            _lookState.Refresh();
            ApplyPrefabVitals(view);
            IVisorVitalsView visor = view as IVisorVitalsView;
            if (visor == null)
            {
                // #1882 (C4): Oxygen's and InsanityDisplay's bars beside the battery, only on this controller's own host's
                // instance: a controller whose host was replaced draws none on the new host's.
                InsanityMeterReader.Shared?.SetPlayer(_player);
                _modMeters.Tick(VitalsHostRebind.OwnInstance(GameplayHudHost.PrefabInstance(HudSurface.Vitals), _host));
            }
            else
            {
                ReadVisorVitals();
                ApplyVisorVitals(visor);
            }
            FadePrefabVitals(visor);
        }

        private void ReadPrefabVitals()
        {
            _hasReading = true;
            _prefabHealth = Mathf.Clamp(_player.health, 0, 100);
            _prefabSprint = Mathf.Clamp01(_player.sprintMeter);
            HUDManager hud = _hud;
            if (hud == null)
                return;

            // Missing health, 0 at full: the prefab's silhouette fills as the player is hurt. The stock red
            // group only fades a hit, so it is not read.
            _prefabDamage = 1f - _prefabHealth / 100f;
            _prefabMic = ReadMic();
            TextMeshProUGUI weight = hud.weightCounter;
            _prefabWeight = weight != null ? weight.text : null;

            // Vanilla fills the meter with charge / 1.3 and blinks it below 0.2 of that fill
            // (PlayerControllerB.LateUpdate); the prefab takes the charge itself.
            Image meter = hud.batteryMeter;
            Image batteryIcon = hud.batteryIcon;
            float fill = meter != null ? meter.fillAmount : 0f;
            _prefabBatteryShown = meter != null && meter.gameObject.activeSelf && batteryIcon != null && batteryIcon.enabled;
            _prefabBatteryCharge = Mathf.Clamp01(fill * VanillaBatteryScale);
            _prefabBlink = _prefabBatteryShown && fill > 0f && fill < VanillaBlinkFill;
            int percent = Mathf.RoundToInt(_prefabBatteryCharge * 100f);
            if (percent != _prefabBatteryPercent)
            {
                _prefabBatteryPercent = percent;
                _prefabBatteryText = percent.ToString(CultureInfo.InvariantCulture) + "%";
            }

            Image frame = hud.itemOnlySlotIconFrame;
            _prefabUtilityShown = frame != null && frame.isActiveAndEnabled;
            Image slotIcon = hud.itemOnlySlotIcon;
            _prefabUtilityIcon = slotIcon != null && slotIcon.enabled ? slotIcon.sprite : null;
        }

        // The local player's voice is going out (HudMicLight). Reads vanilla's comms state, not its push-to-talk icon,
        // which stays dark in voice activation. The local voice state is looked up only where speech decides: a
        // dictionary lookup on a string field, no allocation.
        private bool ReadMic()
        {
            StartOfRound round = StartOfRound.Instance;
            DissonanceComms comms = round != null ? round.voiceChatModule : null;
            IngamePlayerSettings settingsHolder = IngamePlayerSettings.Instance;
            if (comms == null || !comms.enabled || settingsHolder == null)
                return false;

            IngamePlayerSettings.Settings settings = settingsHolder.settings;
            bool walkie = _player.speakingToWalkieTalkie;
            bool speaking = false;
            float amplitude = 0f;
            string localName = comms.LocalPlayerName;
            if (!settings.pushToTalk && !walkie && !string.IsNullOrEmpty(localName))
            {
                VoicePlayerState state = comms.FindPlayer(localName);
                if (state != null)
                {
                    speaking = state.IsSpeaking;
                    amplitude = state.Amplitude;
                }
            }
            return HudMicLight.Lit(settings.micEnabled, comms.IsMuted, settings.pushToTalk, walkie, speaking, amplitude);
        }

        // The frame's vitals' reading beyond the prefab's: whether the utility slot is held, its item's gauge, the carried
        // weight in pounds and the Oxygen mod's level, none while its reader does not answer.
        private void ReadVisorVitals()
        {
            _visorUtilitySelected = _player.currentItemSlot == HotbarViewModel<Sprite>.UtilitySlotIndex;
            _visorUtilityGauge = _utilityGauge.Read(0, _player.ItemOnlySlot, readout: false);
            _visorPounds = VitalsWake.Pounds(_player.carryWeight);
            OxygenMeterReader oxygen = OxygenMeterReader.Shared;
            _visorOxygen = oxygen != null && oxygen.TryRead(out float fill) ? VisorHotbarGauge.OfCharge(fill) : VisorHotbarGauge.None;
        }

        private void ApplyVisorVitals(IVisorVitalsView visor)
        {
            visor.SetUtilitySelected(_visorUtilitySelected);
            visor.SetUtilityGauge(_visorUtilityGauge);
            visor.SetLoad(_visorPounds);
            visor.SetOxygen(_visorOxygen);
        }

        // #1523 (S3): the one call site of every Vitals prefab setter. It replays the whole last reading each
        // frame: the setters skip unchanged values, and a fresh attachment takes everything at once.
        private void ApplyPrefabVitals(IHudVitalsView view)
        {
            view.SetHealth(_prefabHealth);
            view.SetSprint(_prefabSprint);
            view.SetDamage(_prefabDamage);
            view.SetMic(_prefabMic);
            view.SetWeight(_prefabWeight);
            view.SetBattery(_prefabBatteryShown, _prefabBatteryCharge, _prefabBatteryText);
            view.SetUtility(_prefabUtilityShown, _prefabUtilityIcon);
            // Vanilla's blink is a bool it sets every frame: forwarded once per flip, and again on a new attachment.
            int blink = _prefabBlink ? 1 : 0;
            if (blink != _prefabBlinkPlayed)
            {
                _prefabBlinkPlayed = blink;
                ForwardPrefabCue(_prefabBlink ? HudMotionCue.BlinkOn : HudMotionCue.BlinkOff);
            }
        }

        // #1523 (S3): vanilla fades the PlayerInfo element toward its target at 10 per second, but the claim
        // zeroes the stock target, so the intended one comes from VanillaHudElementAlpha and the same lerp
        // runs on the prefab's own layer. A frame view draws on the glass, not under the layer: it takes the layer's
        // alpha as eased and held.
        private void FadePrefabVitals(IVisorVitalsView visor)
        {
            // #1882 (R2b): the layer (vitals, weight, utility box) takes HUD opacity here, once; a change of it takes at
            // once, so the ease never runs from a value that carries the old one. Nothing eased yet: this tick starts the
            // drive, and the layer's alpha and what a hold saved for it while no writer drove it take m from here.
            if (float.IsNaN(_prefabAlpha))
                HudOpacity.BeginCarrying(GameplayHudHost.PrefabLayerGroup(HudSurface.Vitals));
            _prefabAlpha = HudOpacity.Carry(_prefabAlpha, ref _prefabFactor);
            float target = HudOpacity.Apply(VanillaHudElementAlpha.Intended(_hud != null ? _hud.PlayerInfo : null, 1f));
            float alpha = float.IsNaN(_prefabAlpha)
                ? target
                : Mathf.Lerp(_prefabAlpha, target, VanillaFadeRate * Time.deltaTime);
            if (Mathf.Abs(alpha - target) < FadeSnapEpsilon)
                alpha = target;
            _prefabAlpha = alpha;
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Vitals, alpha);
            visor?.SetAlpha(VitalsAlpha());
        }

        // The Vitals sub-layer's alpha (the ease, or what a holder holds it at), else the ease itself.
        private float VitalsAlpha()
        {
            CanvasGroup layer = GameplayHudHost.PrefabLayerGroup(HudSurface.Vitals);
            return layer != null ? layer.alpha : _prefabAlpha;
        }

        // Once no prefab draws the vitals the layer goes back to opaque, so a later prefab starts clean.
        private void ResetPrefabFade()
        {
            if (float.IsNaN(_prefabAlpha))
                return;
            // #1882 (C4): the layer statics below resolve the current host. Once this controller's own host was replaced
            // (Ensure's Replace stands it down after the new host became current) or destroyed, the ease ends here and
            // nothing is written: the current host's layer belongs to the controller built under it, and this one's goes
            // with its host, whose Destroy GameplayHudHost.Ensure already called.
            if (VitalsHostRebind.HostReplaced(_host, GameplayHudHost.Instance))
            {
                _prefabAlpha = float.NaN;
                return;
            }
            // #1882 (R2b): the drive ends; the layer's alpha and what a hold saved for it let go of HUD opacity with it.
            HudOpacity.EndCarrying(GameplayHudHost.PrefabLayerGroup(HudSurface.Vitals));
            _prefabAlpha = float.NaN;
            GameplayHudHost.SetPrefabLayerAlpha(HudSurface.Vitals, 1f);
        }

        private void OnSettingsChanged() => ApplyPlanetInformation();

        /// <summary>
        /// #1523 (H1): a package or theme change may attach, swap or drop the Vitals renderer
        /// (<see cref="VitalsLookState.SyncTheme"/>). A view it attached takes the last reading in this call, so the
        /// frame of the swap never draws an empty group.
        /// </summary>
        private void OnThemePackagesChanged()
        {
            SyncPlanetCard();
            _lookState.SyncTheme();
            IHudVitalsView view = _lookState.Attachment as IHudVitalsView;
            if (view == null || ReferenceEquals(view, _prefabView) || !_hasReading)
                return;

            _prefabView = view;
            _prefabBlinkPlayed = -1;
            ApplyPrefabVitals(view);
            if (view is IVisorVitalsView visor)
            {
                ReadVisorVitals();
                ApplyVisorVitals(visor);
                if (!float.IsNaN(_prefabAlpha))
                    visor.SetAlpha(VitalsAlpha());
            }
        }

        private static bool HasExternalEladsHud()
        {
            foreach (var pair in Chainloader.PluginInfos)
            {
                if (string.Equals(pair.Key, EladsGuid, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pair.Value?.Metadata?.GUID, EladsGuid, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (string.Equals(name, "EladsHUD", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "FixEladsHUD", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void WarnConflictOnce(HUDManager hud)
        {
            if (_conflictWarningShown)
                return;
            _conflictWarningShown = true;
            const string message = "Remove both EladsHUD and FixEladsHUD to use the Hairline theme's vitals. Other Company systems remain active.";
            UiPlugin.Log?.LogWarning(message);
            try { hud?.DisplayTip("Y4NGZ HUD DISABLED", message, true, false, "Y4NGZ_EladsHudConflict"); }
            catch (Exception e) { UiPlugin.Log?.LogDebug($"Could not show EladsHUD conflict tip: {e.Message}"); }
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null)
                return null;
            if (string.Equals(root.name, name, StringComparison.OrdinalIgnoreCase))
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class NativePlayerHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            // #1523: HUD session start. Re-resolve surface ownership before anything reads it for
            // this HUD: this postfix is applied before the three coverage HUDManager.Start
            // postfixes (UiPlugin.Awake), so they and the Ensure below all see this answer. A
            // change raised here may already build the controller from OnOwnershipChanged; the
            // Ensure below is then a no-op.
            HudSurfaceOwnership.Resolve();
            NativePlayerHudController.Ensure(__instance);
        }
    }
}
