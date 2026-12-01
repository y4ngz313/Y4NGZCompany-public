using System;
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
    /// Binds the Clock theme slot to vanilla's readers. Prefab themes replace the whole Clock group
    /// and receive its data; other themes keep their existing plate attachment and vanilla motion.
    /// Vanilla remains the only time, quota, visibility and departure writer.
    /// </summary>
    internal static class ClockRenderer
    {
        private static HUDManager _hud;
        private static CanvasGroup _group;
        private static TMP_Text _number;
        private static Image _icon;
        private static Image _stockFrame;
        private static Color _numberStock, _iconStock, _frameStock;
        private static bool _frameEnabled;
        private static object[] _handback;
        private static ClockRendererTicker _ticker;
        private static bool _initialized, _engaged;
        // Non-prefab themes keep the plate and SetClockVisible rise-edge cue.
        private static readonly HudSurfaceSlot ThemeSlot = new HudSurfaceSlot(HudSurface.Clock);
        private static HudCueEdge _introEdge;
        private static IHudClockView _prefabView;
        private static GameObject _prefabCompass;
        // #1882 (R2b): the attachment's instance root group, which ApplyPrefabState's SetAlpha and SetCompassAlpha write
        // with HUD opacity.
        private static CanvasGroup _prefabGroup;
        private static bool _quotaVisible, _prefabWasVisible;
        private static float _intendedAlpha, _heading;
        private static string _timeSource, _timeText;
        private static bool _shipLeaving;

        // Include the live HUD before Attach and after ResetForSession: the palette's Start pass
        // can run before the clock patch, and another plugin can own the next clock already.
        // #1523 (T1): while a theme draws the clock it owns every color under it; unthemed the
        // preset passes tint the stock clock as they do under the Vanilla theme. #1882 C2: a loaded third-party
        // clock owner keeps its colors in every theme.
        internal static bool ProtectsStockTransform(Transform target)
        {
            if (target == null || (!ThemeSlot.IsThemed
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Clock).Kind != HudSurfaceOwnerKind.ThirdParty))
                return false;

            HUDManager live = HUDManager.Instance;
            HUDManager hud = live != null ? live : _hud;
            CanvasGroup group = hud != null && hud.Clock != null
                ? hud.Clock.canvasGroup : _group;
            return (group != null && target.IsChildOf(group.transform))
                || (_stockFrame != null && target == _stockFrame.transform)
                || (hud != null && hud.shipLeavingEarlyIcon != null
                    && target == hud.shipLeavingEarlyIcon.transform);
        }

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            HudSurfaceOwnership.OwnershipChanged += OnChanged;
            UiCoverageSettings.SettingsChanged += OnChanged;
            HudThemePackages.Changed += OnChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                HudSurfaceOwnership.OwnershipChanged -= OnChanged;
                UiCoverageSettings.SettingsChanged -= OnChanged;
                HudThemePackages.Changed -= OnChanged;
                _initialized = false;
            }
            Detach();
            VanillaHudElementAlpha.Reset();
        }

        internal static void ResetForSession()
        {
            Detach();
            VanillaHudElementAlpha.Reset();
        }

        internal static void Attach(HUDManager hud)
        {
            if (hud == null) return;
            if (_hud == hud && _ticker != null) { Evaluate(); return; }
            Detach();
            if (hud.Clock == null || hud.Clock.canvasGroup == null || hud.clockNumber == null || hud.clockIcon == null)
                return;

            _hud = hud;
            _group = hud.Clock.canvasGroup;
            _number = hud.clockNumber;
            _icon = hud.clockIcon;
            // Borrow only vanilla's sliced Box, not a parent icon or another mod's Image.
            Transform cursor = _number.transform.parent;
            Transform boundary = hud.HUDContainer != null ? hud.HUDContainer.transform : _group.transform.parent;
            while (cursor != null && cursor != boundary)
            {
                Image candidate = cursor.GetComponent<Image>();
                if (candidate != null && candidate.sprite != null
                    && candidate.sprite.name == "DialogueBoxSimple" && candidate.type == Image.Type.Sliced)
                {
                    _stockFrame = candidate;
                    break;
                }
                cursor = cursor.parent;
            }
            _numberStock = VanillaUiThemePolish.StockColorOf(_number);
            _iconStock = VanillaUiThemePolish.StockColorOf(_icon);
            _frameStock = _stockFrame != null ? VanillaUiThemePolish.StockColorOf(_stockFrame) : Color.white;
            _frameEnabled = _stockFrame != null && _stockFrame.enabled;
            _handback = new object[] { _number, _icon, _stockFrame };
            // #1882 (R2b): the live target carries HUD opacity and the intent does not, so the fallback takes it off.
            _intendedAlpha = VanillaHudElementAlpha.Intended(hud.Clock, HudOpacity.Remove(hud.Clock, hud.Clock.targetAlpha));

            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : _group.transform;
            GameObject ticker = new GameObject("Y4NGZUI_ClockTicker");
            ticker.transform.SetParent(tickerParent, false);
            _ticker = ticker.AddComponent<ClockRendererTicker>();
            Evaluate();
        }

        internal static void Evaluate()
        {
            if (_hud == null || _group == null) { if (_engaged) Detach(); return; }
            if (!StatusTextCoverageGate.ClockChromeActive) { Disengage(); return; }
            if (!_engaged)
            {
                _engaged = true;
                // Primed with the live visibility, so a mid-day engage is not the clock's intro.
                _introEdge = default;
                _introEdge.Step(_hud.Clock.targetAlpha > 0f);
            }
            // The prefab path suppresses stock; the plate path still leaves vanilla's fade alone.
            SyncThemeSlot();
            if (_prefabView != null)
            {
                ReadPrefabState();
                ThemeSlot.Refresh();
                ApplyPrefabState();
            }
        }

        /// <summary>
        /// Only plate themes use SetClockVisible's rise as an Intro cue; the prefab follows
        /// quotaAnimator's separate landing writer. The shared alpha tracker captures the actual
        /// targetAlpha store before this postfix and before prefab suppression clears the field.
        /// </summary>
        internal static void OnClockVisibleSet(HUDManager hud, bool visible)
        {
            if (hud != _hud) return;
            Evaluate();
            if (_engaged && _introEdge.Step(visible) > 0 && _prefabView == null)
                ThemeSlot.PlayCue(HudMotionCue.Intro);
        }

        internal static void OnClockAlphaSet(HUDManager hud, float alpha)
        {
            if (hud != _hud) return;
            _intendedAlpha = alpha;
            if (_prefabView == null) return;
            ThemeSlot.Refresh();
            ApplyPrefabState();
        }

        internal static void OnQuotaVisibleSet(HUDManager hud, bool visible)
        {
            if (hud != _hud) return;
            _quotaVisible = visible;
            if (visible) _prefabWasVisible = true;
            ApplyPrefabState();
        }

        /// <summary>
        /// Prefab renderers and the Immersive frame's clock bind the entire vanilla Clock group, never its animated
        /// plate. Their parent is supplied by the theme package outside that stock hierarchy. Other renderers
        /// retain the plate root. A new attachment receives the current bool, not an Intro cue.
        /// </summary>
        private static void SyncThemeSlot()
        {
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(HudSurface.Clock);
            bool prefab = renderer is HudClockPrefabRenderer || renderer is VisorFrameRenderer;
            Transform root = prefab ? _group.transform
                : _stockFrame != null ? _stockFrame.transform
                : _number != null ? _number.transform.parent : null;
            bool attachDue = !ReferenceEquals(ThemeSlot.Root, root) || !ReferenceEquals(ThemeSlot.Renderer, renderer);
            // Read before Attach suppresses Clock.targetAlpha; when replacing a prefab, keep the
            // latest writer capture instead of reading its suppressed stock value.
            if (attachDue && prefab && _prefabView == null)
                _intendedAlpha = VanillaHudElementAlpha.Intended(_hud.Clock, HudOpacity.Remove(_hud.Clock, _hud.Clock.targetAlpha));
            if (attachDue && renderer != null && !ThemeSlot.IsThemed)
                RestoreStock();
            ThemeSlot.Bind(root);
            if (!ReferenceEquals(ThemeSlot.Renderer, renderer))
                ThemeSlot.Sync();
            else
                ThemeSlot.SyncIfChanged();

            IHudClockView view = ThemeSlot.Attachment as IHudClockView;
            if (ReferenceEquals(view, _prefabView)) return;
            _prefabView = view;
            _prefabCompass = null;
            _prefabGroup = null;
            if (view == null) return;
            if (view is VisorFrameClockAttachment frame)
            {
                // The frame draws on the glass with its own group, and its strip in place of the Compass subtree.
                _prefabGroup = frame.Group;
            }
            else
            {
                // As with ScanOverlay's prefab frame, the fresh instance is the last child of
                // its dedicated gameplay layer. Cache only this attachment's Compass subtree.
                Transform layer = GameplayHudHost.PrefabParent(HudSurface.Clock);
                Transform instance = layer != null && layer.childCount > 0 ? layer.GetChild(layer.childCount - 1) : null;
                Transform compass = instance != null ? instance.Find(HudPrefabContract.ClockPath.Compass) : null;
                _prefabCompass = compass != null ? compass.gameObject : null;
                _prefabGroup = instance != null ? instance.GetComponent<CanvasGroup>() : null;
            }

            // One read per fresh attachment. Visible is the prefab's default state, so replaying
            // true never starts QuotaAppear. Replaying false must hide its initial fade entirely.
            _quotaVisible = _hud.quotaAnimator != null && _hud.quotaAnimator.GetBool("visible");
            _prefabWasVisible = _quotaVisible;
        }

        private static void ReadPrefabState()
        {
            string source = _number != null ? _number.text : null;
            if (!string.Equals(source, _timeSource, StringComparison.Ordinal))
            {
                _timeSource = source;
                _timeText = HairlineClockFormat.OneLine(source);
            }

            // #1523 (S3): degraded only. Without both quota writer hooks, read the bool they report.
            if (!ClockQuotaVisibleWriterPatch.Installed)
            {
                Animator quota = _hud.quotaAnimator;
                if (quota != null && quota.isActiveAndEnabled)
                {
                    _quotaVisible = quota.GetBool("visible");
                    if (_quotaVisible) _prefabWasVisible = true;
                }
            }

            _shipLeaving = _hud.shipLeavingEarlyIcon != null && _hud.shipLeavingEarlyIcon.enabled;
            GameNetworkManager network = GameNetworkManager.Instance;
            if (network != null && network.localPlayerController != null)
                _heading = network.localPlayerController.transform.eulerAngles.y / 360f;
        }

        private static void ApplyPrefabState()
        {
            IHudClockView view = ThemeSlot.Attachment as IHudClockView;
            if (view == null) return;
            VisorFrameClockAttachment frame = view as VisorFrameClockAttachment;
            // Hold a fresh, hidden attachment at zero through its initial Hide fade. Once vanilla
            // has shown it, preserve the authored end-of-round Hide fade behind the intended alpha.
            // #1882 (R2b): the clock and its compass take HUD opacity here, once; _intendedAlpha stays without it.
            // The compass takes the Compass element's idle fade, never the clock's: the frame's strip from full alpha (it
            // shows by its own landed rule), the prefab's tape and caret from vanilla's own clock target, so they show
            // wherever the clock does.
            float compass = frame != null ? 1f : _prefabWasVisible ? VanillaClockTarget() : 0f;
            view.SetCompassAlpha(HudIdleFade.CarriedCompass(_hud, compass));
            view.SetAlpha(_prefabWasVisible ? HudOpacity.Apply(_intendedAlpha) : 0f);
            view.SetVisible(_quotaVisible);
            view.SetTime(_timeText ?? string.Empty);
            view.SetShipLeaving(_shipLeaving);
            view.SetHeading(_heading);
            bool showCompass = !UiCoverageSettings.HidesCompass;
            if (_prefabCompass != null && _prefabCompass.activeSelf != showCompass)
                _prefabCompass.SetActive(showCompass);
            frame?.SetCompassShown(VisorFrameCompassModel.StripShown(Landed(), !showCompass));
        }

        // Vanilla's last clock target, before any idle fade; the clock's intent while none is recorded.
        private static float VanillaClockTarget() =>
            VanillaHudElementAlpha.RecordedTargets.TryGetValue(_hud.Clock, out float target) ? target : _intendedAlpha;

        // The ship has landed on this client (VisorFrameCompassModel.Landed); false without a round.
        private static bool Landed()
        {
            StartOfRound round = StartOfRound.Instance;
            return round != null && VisorFrameCompassModel.Landed(round.shipDoorsEnabled, round.shipIsLeaving, round.inShipPhase);
        }

        private static void RestoreStock()
        {
            VanillaUiThemePolish.RestoreStockColor(_number, _numberStock);
            VanillaUiThemePolish.RestoreStockColor(_icon, _iconStock);
            VanillaUiThemePolish.RestoreStockColor(_stockFrame, _frameStock);
            if (_stockFrame != null) _stockFrame.enabled = _frameEnabled;
        }

        /// <summary>
        /// #1882 (R2b): the Clock prefab's root group while this renderer drives its alpha with HUD opacity
        /// (<see cref="ApplyPrefabState"/>, while a prefab view is bound), for HUD opacity's rescale of the group and of
        /// what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup OpacityGroup => _prefabView != null ? _prefabGroup : null;

        private static void Disengage()
        {
            // #1523 (H1): the theme lets go first and restores vanilla's view; the hand-back follows.
            ThemeSlot.Unbind();
            _prefabView = null;
            _prefabCompass = null;
            _prefabGroup = null;
            _prefabWasVisible = false;
            if (!_engaged) return;
            _engaged = false;
            StockHudHandback.HandBack(_handback, RestoreStock);
        }

        private static void Detach()
        {
            Disengage();
            if (_ticker != null) UnityEngine.Object.Destroy(_ticker.gameObject);
            _ticker = null;
            _hud = null;
            _group = null;
            _number = null;
            _icon = null;
            _stockFrame = null;
            _handback = null;
            _quotaVisible = false;
            _intendedAlpha = _heading = 0f;
            _timeSource = _timeText = null;
            _shipLeaving = false;
        }

        private static void OnChanged() => Evaluate();
    }

    internal sealed class ClockRendererTicker : MonoBehaviour
    {
        private void LateUpdate() => ClockRenderer.Evaluate();
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class ClockRendererHudStartPatch
    {
        [HarmonyPrefix]
        private static void Prefix(HUDManager __instance) => VanillaHudElementAlpha.CaptureInitial(__instance);

        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance) => ClockRenderer.Attach(__instance);
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.SetClock))]
    internal static class ClockRendererSetClockPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            // First: ClockRenderer.Evaluate and the idle fade read the text this leaves.
            ClockFormatRewriter.Apply(__instance);
            ClockRenderer.Evaluate();
            HudIdleFade.ObserveClock(__instance);
        }
    }

    /// <summary>
    /// #1631 (SB1): the live side of <c>[Elements] Clock Format</c>. Vanilla's <c>SetClock</c> is still the only
    /// source of the time; this rewrites the text it just assigned, and only when the rewrite differs.
    /// </summary>
    internal static class ClockFormatRewriter
    {
        private static readonly ClockTextRewrite Rewrite = new ClockTextRewrite();

        internal static void Apply(HUDManager hud)
        {
            ClockFormat format = ClockFormatSettings.Effective;
            // 12 h with nothing of ours on the text: no read, no write.
            if (format == ClockFormat.TwelveHour && !Rewrite.Pending)
                return;
            TMP_Text number = hud != null ? hud.clockNumber : null;
            if (number == null)
                return;

            string current = number.text;
            string next = Rewrite.Next(current, format);
            if (next != null && !string.Equals(next, current, StringComparison.Ordinal))
                number.text = next;
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.SetClockVisible))]
    internal static class ClockRendererSetClockVisiblePatch
    {
        [HarmonyPrefix]
        private static void Prefix(ref bool visible)
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            visible = ClockVisibilitySettings.Resolve(visible, network != null ? network.localPlayerController : null);
        }

        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance, bool visible) =>
            ClockRenderer.OnClockVisibleSet(__instance, visible);
    }
}
