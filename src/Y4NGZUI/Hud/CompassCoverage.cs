using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Fade policy for the covered compass strip, from the "Compass Visibility" key.</summary>
    internal enum CompassVisibilityMode { Vanilla, Always, Hidden }

    /// <summary>
    /// #702: Y4NGZUI's coverage of the vanilla compass. Two independent halves, both gated on
    /// <see cref="UiCoverageArbiter.IsActive"/> for <see cref="UiCoverageElement.Compass"/>:
    /// the strip is restyled in place into the player-HUD token vocabulary (the vanilla texture
    /// is preserved — only graphic colors move), and its visibility follows the configured mode.
    ///
    /// <para>The element is restyled, never rebuilt. <c>HUDManager.compassImage.uvRect</c> is
    /// scrolled with player yaw by vanilla every frame and the strip stays vanilla geometry, so
    /// coverage owns colors and <c>targetAlpha</c> and nothing else.</para>
    ///
    /// <para>Every path here restores what it found: dropping coverage at runtime, changing the
    /// mode, and teardown all hand the vanilla element back untouched.</para>
    /// </summary>
    internal static class CompassCoverage
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-compass";

        private const string TickerObjectName = "Y4NGZUI_CompassCoverage";

        // Steady readable alpha for Always. Below the 1.0 a ping would reach, so the strip still
        // reads as ambient chrome rather than as an alert.
        private const float AlwaysAlpha = 0.85f;

        // The strip carries a texture, so it is tinted well under full opacity: dim enough to sit
        // behind the player HUD's meters, opaque enough for the cardinal marks to stay legible.
        private const float StripTintAlpha = 0.72f;

        private static bool _initialized;

        private static HUDManager _hud;
        private static HUDElement _element;
        private static CanvasGroup _group;
        private static RawImage _strip;

        private static Graphic[] _graphics;
        private static Color[] _originalColors;
        private static Color _appliedStripColor;

        private static CompassCoverageTicker _ticker;

        private static bool _engaged;
        private static bool _suppressing;
        private static bool _targetOverridden;
        private static float _originalTargetAlpha;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiTheme.ThemeChanged += OnThemeChanged;
            UiCoverageSettings.SettingsChanged += OnSettingsChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                UiCoverageSettings.SettingsChanged -= OnSettingsChanged;
                _initialized = false;
            }

            Detach();

            // Belt and braces: a claim on a group whose element was already destroyed can no
            // longer be released by handle.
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

            HUDElement element = hud.Compass;
            CanvasGroup group = element != null ? element.canvasGroup : null;
            if (group == null)
                return;

            _hud = hud;
            _element = element;
            _group = group;
            _strip = hud.compassImage;
            _originalTargetAlpha = element.targetAlpha;

            // Defensive: the element root is whatever the scene hands us. Everything drawable
            // under it is captured so the restore is complete even if a pack mod added a child.
            _graphics = group.GetComponentsInChildren<Graphic>(true);
            _originalColors = new Color[_graphics.Length];
            for (int i = 0; i < _graphics.Length; i++)
                _originalColors[i] = _graphics[i] != null ? _graphics[i].color : Color.white;

            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : group.transform;
            var tickerObject = new GameObject(TickerObjectName);
            tickerObject.transform.SetParent(tickerParent, false);
            _ticker = tickerObject.AddComponent<CompassCoverageTicker>();

            Evaluate();
        }

        /// <summary>
        /// One frame of policy, driven from <see cref="CompassCoverageTicker"/>'s LateUpdate so
        /// it lands after HUDManager.Update has already lerped the group and written its own
        /// targets for this frame.
        /// </summary>
        internal static void Evaluate()
        {
            if (_element == null || _group == null)
            {
                if (_hud == null && (_engaged || _suppressing))
                    Detach();
                return;
            }

            if (!UiCoverageArbiter.IsActive(UiCoverageElement.Compass))
            {
                Disengage();
                return;
            }

            if (!_engaged)
            {
                _engaged = true;
                ApplyTint();
            }

            switch (ResolveMode())
            {
                case CompassVisibilityMode.Hidden:
                    // Hand our own override back before the registry snapshots the target, or
                    // the value it restores would be ours rather than vanilla's.
                    ReleaseTargetOverride();
                    // Idempotent by contract, and re-asserted every frame because a scan ping
                    // raises the element's target again while it is hidden.
                    _suppressing = true;
                    HudSuppressionRegistry.Suppress(_group, SuppressionHolder, _element);
                    break;

                case CompassVisibilityMode.Always:
                    ReleaseSuppression();
                    EnforceAlways();
                    break;

                default:
                    ReleaseSuppression();
                    ReleaseTargetOverride();
                    break;
            }

            MaintainTint();
        }

        /// <summary>
        /// Holds the element at a steady readable target. Continuous, because vanilla writes the
        /// target constantly: a scan ping raises it to 0.8 and it settles back to 0.12.
        ///
        /// <para>Two owners outrank this and both are yielded to. The registry answers for the
        /// holders that go through it (the round-end performance report). A zeroed target answers
        /// for everything else that hides the element by driving it directly — LethalCCTV's
        /// mainframe session, and vanilla's own HUD hide — because nothing in the vanilla compass
        /// vocabulary ever settles at exactly zero. Whoever zeroed it restores a non-zero target
        /// when it is done, and enforcement resumes on that frame.</para>
        /// </summary>
        private static void EnforceAlways()
        {
            if (HudSuppressionRegistry.IsSuppressed(_group))
                return;

            float target = _element.targetAlpha;
            if (target == 0f)
                return;

            if (!_targetOverridden)
            {
                _originalTargetAlpha = target;
                _targetOverridden = true;
            }

            if (target != AlwaysAlpha)
                _element.targetAlpha = AlwaysAlpha;
        }

        private static CompassVisibilityMode ResolveMode()
        {
            string value = UiCoverageSettings.CompassVisibility?.Value;
            if (string.Equals(value, "Always", StringComparison.OrdinalIgnoreCase))
                return CompassVisibilityMode.Always;
            if (string.Equals(value, "Hidden", StringComparison.OrdinalIgnoreCase))
                return CompassVisibilityMode.Hidden;
            return CompassVisibilityMode.Vanilla;
        }

        private static void ApplyTint()
        {
            if (_graphics == null)
                return;

            for (int i = 0; i < _graphics.Length; i++)
            {
                Graphic graphic = _graphics[i];
                if (graphic == null)
                    continue;

                if (graphic is RawImage)
                {
                    // The scrolling strip itself: the dim member of the palette, so it reads as
                    // the same family as the player HUD's backplates.
                    graphic.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Dim, StripTintAlpha);
                }
                else
                {
                    // Marks and needles keep their own opacity and take the accent, which is the
                    // only thing on the strip that should draw the eye.
                    graphic.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Accent, _originalColors[i].a);
                }
            }

            _appliedStripColor = _strip != null ? _strip.color : default;
        }

        /// <summary>
        /// Re-asserts the tint after another pass repaints the strip. VanillaUiThemePolish walks
        /// every HUD graphic on a frame budget, so its coroutine can land after this module's
        /// first apply; comparing one color per frame is cheaper than ordering the two passes.
        /// </summary>
        private static void MaintainTint()
        {
            if (_strip == null || _strip.color == _appliedStripColor)
                return;

            ApplyTint();
        }

        private static void RestoreTint()
        {
            if (_graphics == null || _originalColors == null)
                return;

            for (int i = 0; i < _graphics.Length; i++)
                if (_graphics[i] != null)
                    _graphics[i].color = _originalColors[i];
        }

        private static void ReleaseSuppression()
        {
            if (!_suppressing)
                return;

            _suppressing = false;
            HudSuppressionRegistry.Release(_group, SuppressionHolder);
        }

        private static void ReleaseTargetOverride()
        {
            if (!_targetOverridden)
                return;

            _targetOverridden = false;
            if (_element != null)
                _element.targetAlpha = _originalTargetAlpha;
        }

        /// <summary>Hands the vanilla element back while staying bound to it.</summary>
        private static void Disengage()
        {
            ReleaseSuppression();
            ReleaseTargetOverride();
            if (!_engaged)
                return;

            _engaged = false;
            RestoreTint();
        }

        /// <summary>Hands the vanilla element back and drops every reference to it.</summary>
        private static void Detach()
        {
            Disengage();

            if (_ticker != null)
                UnityEngine.Object.Destroy(_ticker.gameObject);

            _ticker = null;
            _hud = null;
            _element = null;
            _group = null;
            _strip = null;
            _graphics = null;
            _originalColors = null;
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            if (_engaged)
                ApplyTint();
        }

        private static void OnSettingsChanged()
        {
            // Coverage and the mode are both re-read here rather than cached, so a config edit
            // that turns coverage off restores vanilla on the spot rather than at the next HUD.
            Evaluate();
        }
    }

    /// <summary>
    /// The module's per-frame driver. LateUpdate, so the target written here is the last word for
    /// the frame. Deliberately no OnDestroy (#670): this object dies with the HUD it was parented
    /// to, and tearing the module down from that would unbind it on every scene change.
    /// </summary>
    internal sealed class CompassCoverageTicker : MonoBehaviour
    {
        private void LateUpdate()
        {
            CompassCoverage.Evaluate();
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class CompassCoverageHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            CompassCoverage.Attach(__instance);
        }
    }
}
