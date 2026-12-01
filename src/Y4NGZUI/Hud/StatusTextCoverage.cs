using TMPro;
using HarmonyLib;
using UnityEngine;

using GameNetcodeStuff;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Routes the persistent hands-full notice into the prompt stack while Notifications is
    /// owned and Hotbar is not. Clock chrome has a separate owner and lifecycle.
    /// </summary>
    internal static class StatusTextCoverage
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-statustext";

        /// <summary>Stable prompt-stack key for the hands-full notice. One line, one key.</summary>
        internal const string HandsFullPromptKey = "hands-full";

        private const string HandsFullPromptText = "Hands full";

        private const string TickerObjectName = "Y4NGZUI_StatusTextCoverage";
        private const string PromptCanvasObjectName = "Y4NGZUI_PromptOverlayCanvas";

        private static bool _initialized;

        private static HUDManager _hud;
        private static TMP_Text _handsFullNotice;
        private static StatusTextCoverageTicker _ticker;

        private static bool _engaged;

        // True while this module owns the notice: the persistent prompt is registered and the
        // vanilla TMP is held disabled. Never set unless registration actually succeeded.
        private static bool _promptRegistered;

        private static GameObject _promptCanvas;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiCoverageSettings.SettingsChanged += OnSettingsChanged;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiCoverageSettings.SettingsChanged -= OnSettingsChanged;
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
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

            _hud = hud;
            _handsFullNotice = hud.holdingTwoHandedItem;
            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            if (tickerParent == null && hud.Clock != null && hud.Clock.canvasGroup != null)
                tickerParent = hud.Clock.canvasGroup.transform;
            if (tickerParent == null)
            {
                _hud = null;
                return;
            }

            var tickerObject = new GameObject(TickerObjectName);
            tickerObject.transform.SetParent(tickerParent, false);
            _ticker = tickerObject.AddComponent<StatusTextCoverageTicker>();

            Evaluate();
        }

        /// <summary>
        /// One frame of policy, driven from <see cref="StatusTextCoverageTicker"/>'s LateUpdate so
        /// it lands after HUDManager.Update and PlayerControllerB.Update have already written the
        /// vanilla notice state for this frame.
        /// </summary>
        internal static void Evaluate()
        {
            if (_hud == null)
            {
                if (_engaged)
                    Detach();
                return;
            }

            bool noticeActive = StatusTextCoverageGate.HandsFullNoticeActive;
            _engaged = noticeActive;
            if (noticeActive)
                MaintainHandsFullNotice();
            else
                ReleaseHandsFullPrompt();
        }

        /// <summary>
        /// Routes the persistent hands-full notice into the prompt stack.
        ///
        /// <para>Three states, and the transitions between them are the only times the overlay is
        /// written: not showing; showing through the prompt stack (vanilla TMP held disabled); and
        /// showing through vanilla because the prompt stack was not available to take it. The
        /// vanilla TMP is only ever disabled once <see cref="Y4ngzPromptOverlay"/> has actually
        /// accepted the line, so a hidden or not-yet-built overlay loses the player nothing.</para>
        ///
        /// <para>Whether the notice should show is read from the local player's two-handed flag
        /// rather than from the TMP alone: once this module disables the TMP, vanilla's own writes
        /// are no longer a reliable falling edge to watch.</para>
        /// </summary>
        private static void MaintainHandsFullNotice()
        {
            if (_handsFullNotice == null)
                return;

            bool wanted = _handsFullNotice.enabled || (_promptRegistered && IsCarryingTwoHanded());

            if (!wanted)
            {
                ReleaseHandsFullPrompt();
                return;
            }

            if (!_promptRegistered)
            {
                if (!IsPromptStackAvailable())
                    return;

                Y4ngzPromptOverlay.SetPersistentPrompt(HandsFullPromptKey, HandsFullPromptText);
                _promptRegistered = true;
            }
            else if (!IsPromptStackAvailable())
            {
                // The overlay went away mid-notice. Hand the information back to vanilla rather
                // than silently dropping it, and re-take it when the overlay returns.
                ReleaseHandsFullPrompt();
                return;
            }

            // Re-asserted every frame: vanilla re-enables the notice while the item is carried.
            if (_handsFullNotice.enabled)
                _handsFullNotice.enabled = false;
        }

        /// <summary>
        /// #1523: hands the notice back with its current vanilla intent, not its attach-time
        /// value, so a Hotbar takeover cannot hide a carried-item notice or revive a dropped one.
        /// </summary>
        private static void ReleaseHandsFullPrompt()
        {
            if (!_promptRegistered)
                return;

            bool wanted = _handsFullNotice != null &&
                (_handsFullNotice.enabled || (_promptRegistered && IsCarryingTwoHanded()));
            _promptRegistered = false;
            Y4ngzPromptOverlay.ClearPersistentPrompt(HandsFullPromptKey);

            if (_handsFullNotice != null)
                _handsFullNotice.enabled = wanted;
        }

        private static bool IsCarryingTwoHanded()
        {
            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            return player != null && player.twoHanded;
        }

        /// <summary>
        /// True while the prompt overlay is present and presenting. The canvas is located by name
        /// and cached, because the overlay exposes no readiness surface and this module must not
        /// reach into its internals.
        /// </summary>
        private static bool IsPromptStackAvailable()
        {
            if (!GameplayUiVisibility.IsVisible)
                return false;

            if (_promptCanvas == null)
                _promptCanvas = GameObject.Find(PromptCanvasObjectName);

            return _promptCanvas != null && _promptCanvas.activeInHierarchy;
        }

        /// <summary>Hands the vanilla surfaces back while staying bound to them.</summary>
        private static void Disengage()
        {
            ReleaseHandsFullPrompt();

            // #1523 (D2): the notice's color is deliberately not written back. This module only
            // toggles its enabled state and never writes the color, while the recolor owns its
            // tint in every theme, so restoring a color read at attach would paint a stale preset
            // (or none) over the current Color Theme preset.
            _engaged = false;
        }

        /// <summary>Hands the vanilla surfaces back and drops every reference to them.</summary>
        private static void Detach()
        {
            Disengage();

            if (_ticker != null)
                UnityEngine.Object.Destroy(_ticker.gameObject);

            _ticker = null;
            _hud = null;
            _handsFullNotice = null;
            _promptCanvas = null;
        }

        private static void OnSettingsChanged()
        {
            // Coverage changes hand the notice back immediately.
            Evaluate();
        }

        // #1523: a HUD theme switch or a re-resolve of either surface restores that feature's
        // vanilla presentation (or re-engages it) without disturbing the other surface.
        private static void OnOwnershipChanged()
        {
            Evaluate();
        }

    }

    /// <summary>
    /// The module's per-frame driver. LateUpdate, so what is written here is the last word for the
    /// frame. Deliberately no OnDestroy (#670): this object dies with the HUD it was parented to,
    /// and tearing the module down from that would unbind it on every scene change.
    /// </summary>
    internal sealed class StatusTextCoverageTicker : MonoBehaviour
    {
        private void LateUpdate()
        {
            StatusTextCoverage.Evaluate();
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class StatusTextCoverageHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            StatusTextCoverage.Attach(__instance);
        }
    }
}
