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
    /// #702: Y4NGZUI's coverage of the vanilla compass, gated on <see cref="UiCoverageArbiter.IsActive"/>
    /// for <see cref="UiCoverageElement.Compass"/>: the strip's visibility follows the configured mode,
    /// and #1523 (H1) a theme renderer bound to the element draws it. #1523 (T1): this module paints
    /// no color of its own; unthemed the strip keeps vanilla's colors and the preset tint.
    ///
    /// <para>The element is never rebuilt. <c>HUDManager.compassImage.uvRect</c> is scrolled with
    /// player yaw by vanilla every frame and the strip stays vanilla geometry, so coverage owns
    /// <c>targetAlpha</c> and nothing else.</para>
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

        private static bool _initialized;

        private static HUDManager _hud;
        private static HUDElement _element;
        private static CanvasGroup _group;
        private static RawImage _strip;

        private static Graphic[] _graphics;
        private static Color[] _originalColors;

        private static CompassCoverageTicker _ticker;

        private static bool _engaged;
        private static bool _suppressing;
        private static bool _targetOverridden;
        private static float _originalTargetAlpha;

        // #1523 (H1): a theme renderer that draws the compass binds to its element while the compass
        // is ours; the visibility mode keeps running underneath.
        private static readonly HudSurfaceSlot ThemeSlot = new HudSurfaceSlot(HudSurface.Compass);

        // #1523 (S3): whether Hairline's compass claim let go while the compass stays covered.
        private static readonly HideOnlyReleaseEdge ClaimEdge = new HideOnlyReleaseEdge();

        /// <summary>
        /// #1523 (H1): true for the strip this module bound while a theme draws the compass. The theme
        /// owns the strip's color then, so the Color Theme recolor neither paints it nor writes its
        /// pre-theme snapshot back; after the theme lets go the strip is ordinary stock again.
        /// #1523 (T1): the same holds for any graphic the attached theme added under the element (its
        /// chrome: Hairline's caret), whichever package it is;
        /// the element's other stock graphics, captured at attach, stay ordinary stock.
        /// #1523 (S3): a hide-only claim whose carrier (Hairline's Clock prefab) is not drawing leaves the
        /// strip ordinary stock too.
        /// </summary>
        internal static bool IsThemedStrip(Graphic graphic)
        {
            if (graphic == null || !ThemeSlot.IsThemed || HudHideOnlyRenderer.Yields(ThemeSlot.Attachment))
                return false;
            if (graphic == _strip)
                return true;
            Transform root = ThemeSlot.Root;
            return root != null && graphic.transform.IsChildOf(root) && !IsStockGraphic(graphic);
        }

        private static bool IsStockGraphic(Graphic graphic)
        {
            if (_graphics == null)
                return false;
            for (int i = 0; i < _graphics.Length; i++)
            {
                if (_graphics[i] == graphic)
                    return true;
            }
            return false;
        }

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiCoverageSettings.SettingsChanged += OnSettingsChanged;
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiCoverageSettings.SettingsChanged -= OnSettingsChanged;
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
                _initialized = false;
            }

            Detach();

            // Belt and braces: a claim on a group whose element was already destroyed can no
            // longer be released by handle.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        internal static void ResetForSession() => Detach();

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
            // #1882 (R2b): kept without HUD opacity, as the Always pin keeps it (CompassAlwaysTarget).
            _originalTargetAlpha = HudOpacity.Remove(element, element.targetAlpha);

            // Defensive: the element root is whatever the scene hands us. Everything drawable
            // under it is captured so the restore is complete even if a pack mod added a child.
            // #1523 (D2): through the recolor's pre-tint snapshot, because its HUD pass walks every
            // HUD graphic and may already have tinted part of the strip for a non-Default preset.
            _graphics = group.GetComponentsInChildren<Graphic>(true);
            _originalColors = new Color[_graphics.Length];
            for (int i = 0; i < _graphics.Length; i++)
                _originalColors[i] = _graphics[i] != null ? VanillaUiThemePolish.StockColorOf(_graphics[i]) : Color.white;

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
                if (_hud == null)
                    Detach();
                return;
            }

            // Both sides of a coverage handover run in this call. The explicit Hidden choice
            // has an unthemed holder too; no frame between releasing one and taking the other.
            CompassHidden.Apply(_element);

            if (!UiCoverageArbiter.IsActive(UiCoverageElement.Compass))
            {
                Disengage();
                return;
            }

            _engaged = true;
            SyncThemeSlot();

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

            // #1523 (S3): after the policy writers, so their target is the one re-hidden. A theme claim on
            // the stock compass (Hairline's hide-only renderer: its Clock prefab draws the tape) must be
            // re-asserted every frame, because a scan ping raises the target to 0.8 and it settles at 0.12;
            // the same Refresh hands the compass back while the Clock prefab is not drawing.
            // Only a claim: a drawing attachment's Refresh re-lays it out, so those keep their own cadence.
            if (ThemeSlot.Attachment is HudPrefabAttachment)
                ThemeSlot.Refresh();

            // #1523 (S3): the recolor skips the strip while that claim hides it, so a claim that let go
            // while the compass stays covered (the Clock prefab yielded or disengaged, or the theme left
            // Hairline) hands the strip back as Disengage does: stock colors, then the current preset over
            // the compass graphics alone. Edge-triggered: once per release, nothing on other frames.
            if (ClaimEdge.Released(ThemeSlot))
                StockHudHandback.HandBack(_graphics, RestoreStockColors);
        }

        /// <summary>
        /// #1523 (H1): keeps the theme slot on the compass element. The renderer is re-read here
        /// because an ownership change reaches this before <see cref="HudThemePackages.Changed"/>, with
        /// the new theme's renderers already resolved.
        /// </summary>
        private static void SyncThemeSlot()
        {
            Transform root = _group.transform;
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(HudSurface.Compass);
            ThemeSlot.Bind(root);
            if (!ReferenceEquals(ThemeSlot.Renderer, renderer))
                ThemeSlot.Sync();
            else
                ThemeSlot.SyncIfChanged();
        }

        /// <summary>
        /// Holds the element at a steady readable target. Continuous, because vanilla writes the
        /// target constantly: a scan ping raises it to 0.8 and it settles back to 0.12.
        ///
        /// <para>Two gates outrank this. The registry covers the round-end report and LethalCCTV's
        /// mainframe session (holder LethalCCTV.Mainframe), which holds the group without zeroing
        /// its target. The zero-target check covers vanilla's own HUD hide and other direct writers;
        /// normal compass fades never settle at exactly zero. Enforcement resumes once the hold is
        /// released and the target is non-zero. #1882 (R2b): the steady target carries HUD opacity
        /// (<see cref="CompassAlwaysTarget"/>).</para>
        /// </summary>
        private static void EnforceAlways()
        {
            HudIdleMode idle = HudIdleFadeSettings.Compass?.Value ?? HudIdleMode.Follow;
            if (IdleOwnsCompass(idle))
            {
                _targetOverridden = false;
                return;
            }

            if (HudSuppressionRegistry.IsSuppressed(_group))
                return;

            CompassAlwaysTarget.Enforce(_element, AlwaysAlpha, ref _targetOverridden, ref _originalTargetAlpha);
        }

        // #1882 (R2): the idle fade owns the compass's target only while the master is on and the mode is Fade or Hide.
        private static bool IdleOwnsCompass(HudIdleMode idle) =>
            idle != HudIdleMode.Minimal && HudIdleFadeSettings.IdleDrives(idle);

        private static CompassVisibilityMode ResolveMode()
        {
            string value = UiCoverageSettings.CompassVisibility?.Value;
            if (string.Equals(value, "Always", StringComparison.OrdinalIgnoreCase))
                return CompassVisibilityMode.Always;
            if (string.Equals(value, "Hidden", StringComparison.OrdinalIgnoreCase))
                return CompassVisibilityMode.Hidden;
            return CompassVisibilityMode.Vanilla;
        }

        private static void RestoreStockColors()
        {
            if (_graphics == null || _originalColors == null)
                return;

            for (int i = 0; i < _graphics.Length; i++)
                VanillaUiThemePolish.RestoreStockColor(_graphics[i], _originalColors[i]);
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
            HudIdleMode idle = HudIdleFadeSettings.Compass?.Value ?? HudIdleMode.Follow;
            if (_element != null && !IdleOwnsCompass(idle))
                CompassAlwaysTarget.Release(_element, _originalTargetAlpha);
        }

        /// <summary>Hands the vanilla element back while staying bound to it.</summary>
        private static void Disengage()
        {
            // #1523 (H1): the theme lets go first and restores the stock view; the hand-back follows.
            ThemeSlot.Unbind();
            ClaimEdge.Reset();
            ReleaseSuppression();
            ReleaseTargetOverride();
            if (!_engaged)
                return;

            _engaged = false;
            // #1523 (D2): stock first, then the current Color Theme preset over the strip's own
            // graphics alone (a Graphic[] is the object[] the hand-back scopes to, no copy).
            StockHudHandback.HandBack(_graphics, RestoreStockColors);
        }

        /// <summary>Hands the vanilla element back and drops every reference to it.</summary>
        private static void Detach()
        {
            Disengage();
            CompassHidden.ResetForSession();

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

        private static void OnSettingsChanged()
        {
            // Coverage and the mode are both re-read here rather than cached, so a config edit
            // that turns coverage off restores vanilla on the spot rather than at the next HUD.
            Evaluate();
        }

        // #1523: a HUD theme switch or a re-resolve that moves the Compass owner restores vanilla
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
