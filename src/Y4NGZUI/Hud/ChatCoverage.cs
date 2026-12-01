using System;
using GameNetcodeStuff;
using TMPro;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI
{
    /// <summary>
    /// #701: Y4NGZUI's coverage of the vanilla chat. Two independent halves, both gated on
    /// <see cref="UiCoverageArbiter.IsActive"/> for <see cref="UiCoverageElement.Chat"/>: the log,
    /// typing indicator and input field are restyled in place into the player-HUD token
    /// vocabulary, and the element's idle opacity follows the "Chat Idle Opacity" key.
    ///
    /// <para>The element is restyled, never rebuilt. Message composition, the chat RPCs,
    /// <c>AddChatMessage</c> and the control tip lines are vanilla's and are not touched here —
    /// log lines carry their own rich-text color tags and only the default face color moves.</para>
    ///
    /// <para>#1523 C1, the Minimal chat (<c>[Idle Fade] Chat = Minimal</c>, <see cref="ChatMinimal"/>): whenever a
    /// known chat mod does not own the chat, covered or not, only the log draws while the player is not composing (no
    /// plate, rule, hint or input line), and composing looks as it always does. The chat shows at full alpha on a
    /// message received or sent and on the input closing, for the whole time the player composes, and hides 8 s
    /// after the last of those. Activity is vanilla's own chat ping (a start alpha of 1 through the targetAlpha writer
    /// patch), the log text changing (the fallback when that patch is degraded), and composing ending. The target
    /// ignores vanilla's on purpose, lifting the idle cap: vanilla's AddChatMessage ping drops it to 0.2 after 4 s
    /// and Minimal holds for 8. The shared Delay Seconds and Chat Idle Opacity do not apply to it.</para>
    ///
    /// <para>Every path here restores what it found: dropping coverage at runtime, changing a
    /// key, and teardown all hand the vanilla element back untouched.</para>
    /// </summary>
    internal static class ChatCoverage
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-chat";

        private const string TickerObjectName = "Y4NGZUI_ChatCoverage";

        // A 0.35-alpha accent tint for the chat selection, so a drag-select stays readable.
        private const float SelectionAlpha = 0.35f;

        private static bool _initialized;

        private static HUDManager _hud;
        private static HUDElement _element;
        private static CanvasGroup _group;

        private static TMP_Text _log;
        private static TMP_Text _typingIndicator;
        private static TMP_InputField _field;
        private static TMP_Text _fieldText;

        private static Color _originalLogColor;
        private static Color _originalTypingColor;
        private static Color _originalFieldTextColor;
        private static Color _originalCaretColor;
        private static Color _originalSelectionColor;
        private static Color _appliedLogColor;
        // #1523 (D2): the stock texts a disengage hands back, and the only ones its tint touches.
        private static object[] _handedBack;

        private static ChatCoverageTicker _ticker;

        private static bool _engaged;
        private static ChatIdleOpacityOverride _idleOpacity;
        private static bool _tinted;

        // #1523 (H1): a theme renderer that draws the chat binds to its element while the chat is
        // ours, and replaces the color-preset tint; the idle opacity keeps
        // running underneath.
        private static readonly HudSurfaceSlot ThemeSlot = new HudSurfaceSlot(HudSurface.Chat);
        // The presence a chat view other than Hairline's prefab takes (the frame chat); a new attachment starts it afresh.
        // It advances once a frame: a second Evaluate in the same frame steps it by 0.
        private static ChatFramePresence _framePresence;
        private static int _framePresenceFrame = -1;

        // The log's name color: vanilla writes <color=#FF0000> around a typed message's author
        // (HUDManager.AddChatMessage); Hairline's accent replaces it. The log is recolored once per change.
        private const string VanillaNameTag = "<color=#FF0000>";
        private static readonly string HairlineNameTag = "<color=#" + ColorUtility.ToHtmlStringRGB(HairlineStyle.Accent) + ">";
        // #1523 C2: the compose line leads with the local player's name in that color; after HairlineNameTag, which it reads.
        private static readonly ChatComposeLine ComposeLine = new ChatComposeLine(HairlineNameTag);
        private static TMP_Text _placeholder;
        private static string _logSource;
        private static string _logRecolored = string.Empty;

        // #1523 C1: the Minimal chat's clock, its target owner and its stock half, and the log text last seen.
        private static ChatMinimalClock _minimalClock;
        private static ChatMinimalAlpha _minimalAlpha;
        private static readonly ChatStockMinimal StockMinimal = new ChatStockMinimal();
        private static string _minimalLogSeen;

        // #1882 (R4): the stock log's recoloured tags (Vanilla theme, non-default preset); see ApplyStockChatTags.
        private static readonly StockChatTags StockTags = new StockChatTags();
        private static HudColorPreset _stockTagsPreset;
        private static string _stockNameTag;
        private static string _stockMessageTag;
        private static string _stockSystemTag;

        // #1523 (N1): the chat lift. The minimap root its attachment registered, the chat layer the lift last wrote and
        // what it left there (the y written, our share of it, whether anything of ours is applied), the tween, whether the
        // minimap was active last frame, and the cached gap in the layer's parent-local units.
        private static RectTransform _minimapObstacle;
        private static RectTransform _liftLayer;
        private static float _liftLastWrittenY;
        private static float _liftApplied;
        private static bool _liftHasWritten;
        private static bool _liftMinimapWasActive;
        private static float _liftGap;
        private static bool _liftGapValid;
        // #1882 (R2b): the gap is a 1080p length in the scaled prefab layer's units, so a HUD scale write re-measures it.
        private static HudScaleWatch _liftGapScale;
        private static int _liftSteppedFrame = -1;
        private static readonly ChatLiftTween LiftTween = new ChatLiftTween();
        private static readonly Vector3[] LiftCorners = new Vector3[4];

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiTheme.ThemeChanged += OnThemeChanged;
            UiCoverageSettings.SettingsChanged += OnSettingsChanged;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
            HudIdleFadeSettings.SettingsChanged += OnIdleFadeSettingsChanged;
            GameplayHudMotion.LayoutChanged += OnHudLayoutChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                GameplayHudMotion.LayoutChanged -= OnHudLayoutChanged;
                UiCoverageSettings.SettingsChanged -= OnSettingsChanged;
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
                HudIdleFadeSettings.SettingsChanged -= OnIdleFadeSettingsChanged;
                _initialized = false;
            }

            Detach();

            // Belt and braces: this module never suppresses through the registry, but a stale
            // claim under this holder must not survive a teardown either way.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        /// <summary>Binds to a freshly started HUD. Idempotent for the same instance.</summary>
        internal static void Attach(HUDManager hud)
        {
            if (hud == null)
                return;

            if (_hud == hud && _ticker != null)
            {
                Evaluate();
                return;
            }

            Detach();

            HUDElement element = hud.Chat;
            CanvasGroup group = element != null ? element.canvasGroup : null;
            if (group == null)
                return;

            _hud = hud;
            _element = element;
            _group = group;
            _log = hud.chatText;
            _typingIndicator = hud.typingIndicator;
            _field = hud.chatTextField;
            _fieldText = _field != null ? _field.textComponent : null;
            _placeholder = _field != null ? _field.placeholder as TMP_Text : null;
            // #1523 C1: attaching is not a message; the chat starts hidden under Minimal until one lands.
            _minimalLogSeen = _log != null ? _log.text : null;
            _minimalClock.Reset();
            ChatMinimal.TakeActivity();

            // #1523 (D2): the texts' stock colors come through the recolor's pre-tint snapshot,
            // because its HUDManager.Start postfix may already have tinted them for a non-Default
            // preset. It never tints this field's caret or selection, so those are stock as read.
            _originalLogColor = _log != null ? VanillaUiThemePolish.StockColorOf(_log) : Color.white;
            _originalTypingColor = _typingIndicator != null ? VanillaUiThemePolish.StockColorOf(_typingIndicator) : Color.white;
            _originalFieldTextColor = _fieldText != null ? VanillaUiThemePolish.StockColorOf(_fieldText) : Color.white;
            _originalCaretColor = _field != null ? _field.caretColor : Color.white;
            _originalSelectionColor = _field != null ? _field.selectionColor : Color.white;
            _handedBack = new object[] { _log, _typingIndicator, _fieldText };

            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : group.transform;
            var tickerObject = new GameObject(TickerObjectName);
            tickerObject.transform.SetParent(tickerParent, false);
            _ticker = tickerObject.AddComponent<ChatCoverageTicker>();

            Evaluate();
        }

        /// <summary>
        /// One frame of policy, driven from <see cref="ChatCoverageTicker"/>'s LateUpdate so it
        /// lands after HUDManager.Update has already lerped the group and written its own target
        /// for this frame.
        /// </summary>
        internal static void Evaluate()
        {
            if (_element == null || _group == null)
            {
                if (_hud == null && (_engaged || StockMinimal.Captured || _minimalAlpha.Owned))
                    Detach();
                return;
            }

            // #1882 (R4): before anything reads the log this frame.
            ApplyStockChatTags(!UiCoverageArbiter.IsActive(UiCoverageElement.Chat));

            // Read once: the themed chat and the Minimal clock both take this frame's answer.
            bool composing = IsComposing();
            bool shown = MinimalShown(composing);
            bool minimal = ChatMinimal.Applies();

            if (!UiCoverageArbiter.IsActive(UiCoverageElement.Chat))
            {
                Disengage();
                // #1523 C1: the stock chat takes Minimal too; a third-party owner never does, and gets it all back.
                MaintainStockMinimal(minimal, composing);
                MaintainMinimalAlpha(minimal, shown);
                return;
            }

            _engaged = true;
            bool themed = SyncThemeSlot();
            if (!themed && !_tinted)
                ApplyTint();

            _idleOpacity.Enforce(_element);
            MaintainMinimalAlpha(minimal, shown);
            if (themed)
            {
                // The theme hides the stock chat (Core's claim for Hairline's prefab, VisorChatStock for the frame chat);
                // the theme's own chrome takes Minimal.
                StockMinimal.Release();
                // Re-asserts the hidden stock every frame (vanilla raises the input field's visuals and the typing
                // indicator when it opens).
                ThemeSlot.Refresh();
                if (ThemeSlot.Attachment is IHudChatView view)
                    ApplyThemedChat(view, minimal, shown, composing);
                // #1523 (N1): every frame, composing or fading, so the chat clears the minimap; off for any other chat view.
                ApplyMinimapLift(ChatMinimapLift.Engages(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat), ThemeSlot.Attachment));
            }
            else
            {
                MaintainStockMinimal(minimal, composing);
                ReleaseMinimapLift();
                MaintainTint();
            }
        }

        /// <summary>
        /// #1523 C1: feeds the Minimal clock, every frame with a bound element whether or not Minimal applies, and
        /// reports whether the chat shows. A vanilla ping is a message; so is a new log text, the fallback while the
        /// writer patch is degraded (the reference compare is the steady frame, the content compare only follows a
        /// write). One timestamp compare, no allocation.
        /// </summary>
        private static bool MinimalShown(bool composing)
        {
            float now = Time.unscaledTime;
            bool activity = ChatMinimal.TakeActivity();
            string log = _log != null ? _log.text : null;
            if (!ReferenceEquals(log, _minimalLogSeen))
            {
                if (!string.Equals(log, _minimalLogSeen, StringComparison.Ordinal))
                    activity = true;
                _minimalLogSeen = log;
            }
            if (activity)
                _minimalClock.Restart(now);
            return _minimalClock.Visible(now, composing);
        }

        /// <summary>#1523 C1: the stock plates and input field's visuals hide while Minimal and not composing.</summary>
        private static void MaintainStockMinimal(bool minimal, bool composing)
        {
            if (minimal)
                StockMinimal.Apply(_group.transform, _log, _field, !composing);
            else
                StockMinimal.Release();
        }

        /// <summary>#1523 C1: Minimal owns the chat's target while it applies, and hands it back once when it stops.</summary>
        private static void MaintainMinimalAlpha(bool minimal, bool shown)
        {
            if (minimal)
                _minimalAlpha.Apply(_element, shown);
            else
                ReleaseMinimalAlpha();
        }

        // Vanilla's latest target through the idle fade, else the one the chat had when Minimal took it, either with
        // today's HUD opacity (#1882 R2b).
        private static void ReleaseMinimalAlpha()
        {
            if (_minimalAlpha.Owned)
                _minimalAlpha.Release(_element, VanillaHudElementAlpha.Shown(_element, _minimalAlpha.Found));
        }

        /// <summary>
        /// #1523 (H1): keeps the theme slot on the chat element and reports whether a theme draws it.
        /// Before a theme attaches, the preset tint comes off and the Minimal stock half
        /// (#1523 C1) lets go, so the theme captures the stock look. The renderer is re-read here because an
        /// ownership change reaches this before <see cref="HudThemePackages.Changed"/>, with the new theme's
        /// renderers already resolved.
        /// </summary>
        private static bool SyncThemeSlot()
        {
            Transform root = _group.transform;
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(HudSurface.Chat);
            HudSurfaceAttachment before = ThemeSlot.Attachment;
            bool attachDue = !ReferenceEquals(ThemeSlot.Root, root) || !ReferenceEquals(ThemeSlot.Renderer, renderer);
            if (attachDue && renderer != null && before == null)
            {
                StockMinimal.Release();
                if (_tinted)
                {
                    RestoreTint();
                    _tinted = false;
                }
            }
            ThemeSlot.Bind(root);
            if (!ReferenceEquals(ThemeSlot.Renderer, renderer))
                ThemeSlot.Sync();
            else
                ThemeSlot.SyncIfChanged();
            if (!ReferenceEquals(before, ThemeSlot.Attachment))
                _framePresence.Reset();
            return ThemeSlot.IsThemed;
        }

        /// <summary>
        /// #1523 wave 1 (H1): the one call site of every Chat view setter. The view draws what vanilla keeps writing:
        /// the log, the placeholder as the hint while the field is not composing, the compose line while it is, and its
        /// alpha (0 while the element is down with the HUD). Hairline's prefab takes the log with the name color turned
        /// to its accent and the stock chat group's alpha (<see cref="ThemedChatAlpha"/>); any other view takes
        /// vanilla's log and its presence (<see cref="ChatFramePresence"/>): as hidden as the more hiding of the host
        /// root's alpha (<see cref="RootAlpha"/>) and a hold of the stock chat, eased over the HUD transition time.
        /// #1523 C1: under Minimal the plate, the rule and the hint stay off unless the player is composing
        /// (<see cref="ChatMinimal.PushThemed"/>). #1523 C2: the compose line leads with the local player's name in the
        /// log's name color, then the typed text, both printed literally (<see cref="ChatComposeLine"/>); vanilla's field
        /// text is read, never written. The setters skip unchanged values, and a fresh attachment takes everything at
        /// once. Vanilla keeps focus, caret and submit.
        /// </summary>
        private static void ApplyThemedChat(IHudChatView view, bool minimal, bool shown, bool composing)
        {
            bool prefab = view is HudChatPrefabAttachment;
            bool active = _group.gameObject.activeInHierarchy;
            string log = _log != null ? _log.text : null;
            ChatMinimal.PushThemed(view, minimal, composing,
                prefab ? RecoloredLog(log) : log,
                _placeholder != null ? _placeholder.text : string.Empty,
                ComposeLine.Present(LocalPlayerName(), _field, composing),
                prefab ? (active ? ThemedChatAlpha() : 0f) : FramePresence(active, minimal, shown, composing));
        }

        // The frame chat's presence (ChatFramePresence). Typing keeps Hide's idle clock awake (vanilla pings only on
        // opening, sending and cancelling), so the chat never rests while the player types. The root is read only while a
        // hold of the stock chat is or was in play; otherwise the hold's weight is 0 and the root's alpha changes nothing.
        private static float FramePresence(bool active, bool minimal, bool shown, bool composing)
        {
            bool hide = ChatFramePresence.Hides(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat));
            if (hide && composing)
                HudIdleFade.Ping(_element);
            bool held = HudIdleFade.HeldToHide(_group);
            float root = held || _framePresence.Hiding ? RootAlpha() : 1f;
            float dt = Time.frameCount != _framePresenceFrame ? Time.unscaledDeltaTime : 0f;
            _framePresenceFrame = Time.frameCount;
            return _framePresence.Step(_element, active, held, root, minimal, shown, hide, dt,
                HudIdleFadeSettings.TransitionSeconds);
        }

        /// <summary>
        /// The gameplay HUD host's root group alpha, under which the frame chat's glass draws: it carries the root's gate,
        /// its turret dim and a holder of the root group itself (Monitor Takeover). 1 without a host.
        /// </summary>
        private static float RootAlpha()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            CanvasGroup group = host != null ? host.GetComponent<CanvasGroup>() : null;
            return group != null ? group.alpha : 1f;
        }

        /// <summary>
        /// #1523 C2: the local player's name as vanilla sends it with a message
        /// (<c>PlayerControllerB.playerUsername</c>); null before there is a local player.
        /// </summary>
        private static string LocalPlayerName()
        {
            StartOfRound round = StartOfRound.Instance;
            return round != null && round.localPlayerController != null
                ? round.localPlayerController.playerUsername
                : null;
        }

        // #1560 (U2): the theme's chat sits under the host root, whose turret dim already covers it. While the turret alone
        // holds the chat it takes what the hold hands back, which Minimal's own target, the idle override and vanilla's
        // writes all reach through the held snapshot.
        private static float ThemedChatAlpha() => HudHideHolds.MirroredStockAlpha(_element);

        /// <summary>
        /// #1882 (R2b): the Chat prefab's root group while <see cref="Evaluate"/> mirrors the stock chat group's alpha (HUD
        /// opacity included) into it, that is while engaged with the Chat prefab bound, for HUD opacity's rescale of the group
        /// and of what a holder saved for it; null otherwise.
        /// </summary>
        internal static CanvasGroup MirroredGroup
        {
            get
            {
                if (!_engaged || !(ThemeSlot.Attachment is HudChatPrefabAttachment))
                    return null;
                Transform instance = GameplayHudHost.PrefabInstance(HudSurface.Chat);
                return instance != null ? instance.GetComponent<CanvasGroup>() : null;
            }
        }

        /// <summary>
        /// Vanilla's log with its player-name color (<c>HUDManager.AddChatMessage</c> wraps the name in
        /// <c>#FF0000</c>) turned to Hairline's accent; message and system colors stay vanilla's. Rebuilt only
        /// when vanilla's text changes, so a steady log allocates nothing.
        /// </summary>
        private static string RecoloredLog(string source)
        {
            if (ReferenceEquals(source, _logSource) || string.Equals(source, _logSource, StringComparison.Ordinal))
                return _logRecolored;

            _logSource = source;
            _logRecolored = string.IsNullOrEmpty(source)
                ? string.Empty
                : source.Replace(VanillaNameTag, HairlineNameTag);
            return _logRecolored;
        }

        /// <summary>
        /// #1882 (R4): under the Vanilla HUD theme with a non-default colour preset the stock log is displayed with
        /// vanilla's name, message and system tag colours turned to the preset's Secondary, Ink and Accent
        /// (<see cref="StockChatTags"/>); the game's stored history is never written. Every other case (Default
        /// preset, a covered chat, Hairline, a third-party owner, teardown) puts vanilla's exact text back. Runs from
        /// <see cref="Evaluate"/> before the Minimal clock reads the log, from the preset change and from Detach; the
        /// steady frame is a preset read and reference compares, allocation-free, and the tag strings are rebuilt
        /// only when the preset changes. A text this writes is also what the Minimal clock last saw, so recolouring
        /// is never counted as a new message; vanilla's own write still is.
        /// </summary>
        private static void ApplyStockChatTags(bool stockChat)
        {
            if (_log == null)
                return;

            HudColorPreset preset = UiTheme.CurrentPreset;
            // #1882 C2: nor while a loaded chat mod draws the chat or LethalHUD has the preset tint off.
            bool recolor = stockChat && StockTintPolicy.Tints(preset) && HudKnownOwnerRegistration.MayPresetTint(StockPart.Chat);
            if (recolor && (_stockNameTag == null || preset != _stockTagsPreset))
            {
                _stockTagsPreset = preset;
                _stockNameTag = ColorTag(UiTheme.Secondary);
                _stockMessageTag = ColorTag(UiTheme.Ink);
                _stockSystemTag = ColorTag(UiTheme.Accent);
            }

            string shown = _log.text;
            string next = StockTags.Resolve(shown, recolor, _stockNameTag, _stockMessageTag, _stockSystemTag);
            if (ReferenceEquals(next, shown))
                return;

            bool seenCurrent = ReferenceEquals(_minimalLogSeen, shown);
            _log.text = next;
            if (seenCurrent)
                _minimalLogSeen = _log.text;
        }

        private static string ColorTag(Color color) => "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">";
        private static void ApplyTint()
        {
            if (UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiTheme.CurrentPreset == HudColorPreset.Default)
            {
                if (_tinted)
                    RestoreTint();
                _tinted = false;
                return;
            }

            if (_log != null)
            {
                // The default face color only. Vanilla's log lines carry their own rich-text
                // color tags and keep them.
                _log.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.White, _originalLogColor.a);
                _appliedLogColor = _log.color;
            }

            if (_typingIndicator != null)
                _typingIndicator.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Accent, _originalTypingColor.a);

            if (_field != null)
            {
                if (_fieldText != null)
                    _fieldText.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.White, _originalFieldTextColor.a);

                _field.caretColor = Y4ngzUiStyle.Accent;
                _field.selectionColor = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Accent, SelectionAlpha);
            }

            _tinted = true;
        }

        /// <summary>
        /// Re-asserts the tint after another pass repaints the log. VanillaUiThemePolish walks
        /// every known HUD text field on a frame budget and paints <c>chatText</c> itself, so its
        /// coroutine can land after this module's first apply; comparing one color per frame is
        /// cheaper than ordering the two passes.
        /// </summary>
        private static void MaintainTint()
        {
            if (!_tinted || _log == null || _log.color == _appliedLogColor)
                return;

            ApplyTint();
        }

        private static void RestoreTint()
        {
            VanillaUiThemePolish.RestoreStockColor(_log, _originalLogColor);
            VanillaUiThemePolish.RestoreStockColor(_typingIndicator, _originalTypingColor);
            VanillaUiThemePolish.RestoreStockColor(_fieldText, _originalFieldTextColor);
            if (_field != null)
            {
                _field.caretColor = _originalCaretColor;
                _field.selectionColor = _originalSelectionColor;
            }
        }

        /// <summary>
        /// True while the local player is composing a message: the input field has focus, or vanilla's flag is up
        /// while the EventSystem still has the field selected (vanilla's open selects it at once; focus follows a frame
        /// later). The selection moving elsewhere without a submit or cancel ends it.
        /// </summary>
        private static bool IsComposing()
        {
            if (_field == null || !_field.gameObject.activeInHierarchy)
                return false;
            if (_field.isFocused)
                return true;

            StartOfRound round = StartOfRound.Instance;
            PlayerControllerB player = round != null ? round.localPlayerController : null;
            EventSystem events = EventSystem.current;
            return player != null && player.isTypingChat && events != null
                && events.currentSelectedGameObject == _field.gameObject;
        }

        /// <summary>
        /// #1523 (N1): the Command Net minimap's root, handed in by the Hairline minimap attachment while it holds the
        /// map. The chat lifts above it while it is active (<see cref="ApplyMinimapLift"/>).
        /// </summary>
        internal static void SetMinimapObstacle(RectTransform root)
        {
            _minimapObstacle = root;
            _liftGapValid = false;
        }

        /// <summary>#1523 (N1): lets go of <paramref name="root"/> if it is the stored minimap root; any other root is left.</summary>
        internal static void ClearMinimapObstacle(RectTransform root)
        {
            if (ReferenceEquals(_minimapObstacle, root))
                _minimapObstacle = null;
        }

        /// <summary>
        /// #1523 (N1): one frame of the chat lift. While Hairline's chat prefab is up and the minimap is active, the
        /// chat's layer (<c>GameplayHudHost.PrefabParent(Chat)</c>) rises, by a tween, until the chat's bottom clears the
        /// minimap's top by <see cref="ChatMinimapLift.ChatLiftGapPx"/>; with the map hidden, gone or detached it drops
        /// back the same way. The map's top is read without its boot squash (<c>localScale.y</c>, which only the y
        /// carries), so the chat does not follow the boot. Everything is in the layer's parent-local units, which keeps an
        /// ultrawide canvas and the HUD scale right. The offset is only ever our own share of the layer's y
        /// (<see cref="ChatMinimapLift.Baseline"/>): another writer's offset stays, and nothing writes the layer while
        /// the lift is 0. The tween steps once per frame even when an event re-runs Evaluate. No allocation: the corners
        /// go through a shared buffer.
        /// </summary>
        private static void ApplyMinimapLift(bool engaged)
        {
            RectTransform layer = engaged ? GameplayHudHost.PrefabParent(HudSurface.Chat) as RectTransform : null;
            RectTransform parent = layer != null ? layer.parent as RectTransform : null;
            if (parent == null)
            {
                ReleaseMinimapLift();
                return;
            }

            if (!ReferenceEquals(layer, _liftLayer))
            {
                ReleaseMinimapLift();
                _liftLayer = layer;
                _liftGapValid = false;
            }

            float currentY = layer.anchoredPosition.y;
            float baseline = ChatMinimapLift.Baseline(currentY, _liftLastWrittenY, _liftApplied, _liftHasWritten);
            float ourShare = currentY - baseline;

            RectTransform obstacle = _minimapObstacle;
            bool attached = obstacle != null;
            bool active = attached && obstacle.gameObject.activeInHierarchy;
            if (active && !_liftMinimapWasActive)
                _liftGapValid = false;
            _liftMinimapWasActive = active;

            float minimapTop = 0f;
            float chatBottomRest = 0f;
            bool measured = active && MeasureMinimapLift(layer, parent, obstacle, ourShare, out minimapTop, out chatBottomRest);
            if (measured && (!_liftGapValid || _liftGapScale.Stale))
            {
                _liftGap = ChatMinimapLift.ChatLiftGapPx * HairlineChrome.LocalPer1080Px(parent);
                _liftGapValid = true;
                _liftGapScale.Measured();
            }

            LiftTween.Retarget(ChatMinimapLift.Target(engaged, attached, measured, minimapTop, _liftGap, chatBottomRest));
            float dt = Time.frameCount != _liftSteppedFrame ? Time.unscaledDeltaTime : 0f;
            _liftSteppedFrame = Time.frameCount;
            float lift = LiftTween.Step(dt);

            float newY = baseline + lift;
            bool wrote = Mathf.Abs(newY - currentY) > ChatMinimapLift.WriteEpsilon;
            if (wrote)
            {
                layer.anchoredPosition = new Vector2(layer.anchoredPosition.x, newY);
                currentY = newY;
                ourShare = lift;
            }

            _liftLastWrittenY = currentY;
            _liftApplied = ourShare;
            _liftHasWritten = wrote || ourShare != 0f;
        }

        /// <summary>
        /// #1523 (N1): the two measures the lift needs, in <paramref name="parent"/>'s local space. The chat's bottom is
        /// the lowest world corner of the layer's newest child, less our share of the layer's y (where it rests without
        /// the lift). The minimap's top is its two top corners with only the x scale applied to both axes, the same
        /// place its final size puts them. False when either rect is missing.
        /// </summary>
        private static bool MeasureMinimapLift(
            RectTransform layer, RectTransform parent, RectTransform obstacle, float ourShare,
            out float minimapTop, out float chatBottomRest)
        {
            minimapTop = 0f;
            chatBottomRest = 0f;
            Transform obstacleParent = obstacle.parent;
            RectTransform chat = layer.childCount > 0 ? layer.GetChild(layer.childCount - 1) as RectTransform : null;
            if (obstacleParent == null || chat == null)
                return false;

            chat.GetWorldCorners(LiftCorners);
            float bottom = float.MaxValue;
            for (int i = 0; i < LiftCorners.Length; i++)
                bottom = Mathf.Min(bottom, parent.InverseTransformPoint(LiftCorners[i]).y);
            chatBottomRest = bottom - ourShare;

            Rect rect = obstacle.rect;
            Vector3 scale = obstacle.localScale;
            var finalScale = new Vector3(scale.x, scale.x, scale.z);
            Vector3 position = obstacle.localPosition;
            Quaternion rotation = obstacle.localRotation;
            float top = float.MinValue;
            for (int i = 0; i < 2; i++)
            {
                var corner = new Vector3(i == 0 ? rect.xMin : rect.xMax, rect.yMax, 0f);
                Vector3 inParent = position + rotation * Vector3.Scale(corner, finalScale);
                top = Mathf.Max(top, parent.InverseTransformPoint(obstacleParent.TransformPoint(inParent)).y);
            }
            minimapTop = top;
            return true;
        }

        /// <summary>
        /// #1523 (N1): snaps the chat layer back by our share alone (an offset another writer made stays) and forgets
        /// the lift. Nothing to do, and no write, while no layer is held. A layer that is gone is only forgotten.
        /// </summary>
        private static void ReleaseMinimapLift()
        {
            RectTransform layer = _liftLayer;
            if (ReferenceEquals(layer, null))
                return;

            if (layer != null && _liftHasWritten)
            {
                Vector2 position = layer.anchoredPosition;
                float baseline = ChatMinimapLift.Baseline(position.y, _liftLastWrittenY, _liftApplied, true);
                if (baseline != position.y)
                    layer.anchoredPosition = new Vector2(position.x, baseline);
            }

            _liftLayer = null;
            _liftLastWrittenY = 0f;
            _liftApplied = 0f;
            _liftHasWritten = false;
            _liftMinimapWasActive = false;
            _liftGapValid = false;
            LiftTween.Reset();
        }

        /// <summary>Hands the vanilla element back while staying bound to it.</summary>
        private static void Disengage()
        {
            // #1523 (H1): the theme lets go first and restores the stock look; the hand-back follows.
            ThemeSlot.Unbind();
            // #1523 (N1): the chat layer drops its lift with the theme; Detach comes through here.
            ReleaseMinimapLift();
            _idleOpacity.Release(_element);

            if (!_engaged)
                return;

            _engaged = false;
            _tinted = false;
            // #1523 (D2): stock first, then the current Color Theme preset over these texts alone.
            StockHudHandback.HandBack(_handedBack, RestoreTint);
        }

        /// <summary>Hands the vanilla element back and drops every reference to it.</summary>
        private static void Detach()
        {
            // #1882 (R4): the stock log gets vanilla's tags back before the references go.
            ApplyStockChatTags(false);
            StockTags.Reset();
            Disengage();
            // #1523 C1: Minimal hands the chat back before the references go.
            StockMinimal.Release();
            ReleaseMinimalAlpha();
            _minimalClock.Reset();
            _minimalLogSeen = null;

            if (_ticker != null)
                UnityEngine.Object.Destroy(_ticker.gameObject);

            _ticker = null;
            _hud = null;
            _element = null;
            _group = null;
            _log = null;
            _typingIndicator = null;
            _field = null;
            _fieldText = null;
            _placeholder = null;
            _logSource = null;
            _logRecolored = string.Empty;
            _handedBack = null;
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            if (_engaged && !ThemeSlot.IsThemed)
            {
                ApplyTint();
            }

            // #1882 (R4): a preset change recolours (or restores) the stock log at once, not a frame later.
            ApplyStockChatTags(!UiCoverageArbiter.IsActive(UiCoverageElement.Chat));
        }

        private static void OnSettingsChanged()
        {
            // Coverage and the idle opacity are both re-read here rather
            // than cached, so a config edit that turns coverage off restores vanilla on the spot
            // rather than at the next HUD.
            Evaluate();
        }

        // #1523: a HUD theme switch or a re-resolve that moves the Chat owner restores vanilla
        // (or re-engages) on the spot, the same way a coverage key edit does.
        private static void OnOwnershipChanged()
        {
            Evaluate();
        }

        // #1523 (H1): a theme registering, leaving or turning available re-resolves the renderer.
        private static void OnThemePackagesChanged()
        {
            Evaluate();
        }

        // #1523 C1: a Chat mode change takes Minimal on or hands the chat back on the spot.
        private static void OnIdleFadeSettingsChanged()
        {
            Evaluate();
        }

        // #1523 (N1): the lift's gap is in the layer's local units, which a canvas or safe-area change moves.
        private static void OnHudLayoutChanged()
        {
            _liftGapValid = false;
        }
    }

    /// <summary>
    /// The module's per-frame driver. LateUpdate, so the target written here is the last word for
    /// the frame. Deliberately no OnDestroy (#670): this object dies with the HUD it was parented
    /// to, and tearing the module down from that would unbind it on every scene change.
    /// </summary>
    internal sealed class ChatCoverageTicker : MonoBehaviour
    {
        private void LateUpdate()
        {
            ChatCoverage.Evaluate();
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class ChatCoverageHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            ChatCoverage.Attach(__instance);
        }
    }
}
