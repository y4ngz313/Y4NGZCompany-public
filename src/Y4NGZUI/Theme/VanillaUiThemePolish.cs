using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;
using GraphicColorState = Y4NGZUI.StockRoleInk.StockSnapshots<UnityEngine.UI.Graphic>.Snapshot;

namespace Y4NGZUI
{
    // Public only for the PerformanceReportApplicator hook Contracted installs (#660);
    // everything else on this type stays internal to Y4NGZUI.
    public sealed class VanillaUiThemePolish : MonoBehaviour
    {
        private static VanillaUiThemePolish _instance;
        private static bool _initialized;
        private static readonly StockRoleInk.StockSnapshots<Graphic> OriginalGraphicColors = new StockRoleInk.StockSnapshots<Graphic>();
        // Per-scan-element component lists, rebuilt on hierarchy change or after this lifetime.
        private const float ScanElementCacheLifetimeSeconds = 5f;
        private static readonly Dictionary<int, ScanElementComponents> ScanElementComponentCache =
            new Dictionary<int, ScanElementComponents>();
        private static readonly Dictionary<int, OutlineColorState> OriginalOutlineColors = new Dictionary<int, OutlineColorState>();
        private static readonly Dictionary<int, LineRendererColorState> OriginalLineRendererColors = new Dictionary<int, LineRendererColorState>();
        // #1523 (H3): the snapshots the Default preset's restore held for round-end pages a theme
        // was drawing (kept in the dictionaries above, so StockColorOf still finds them), released
        // by ReleaseHeldRoundEndColors once no theme draws the page.
        private static readonly List<int> HeldGraphicIds = new List<int>();
        private static readonly List<int> HeldOutlineIds = new List<int>();
        private static readonly List<GraphicColorState> HeldGraphicStates = new List<GraphicColorState>();
        private static readonly List<OutlineColorState> HeldOutlineStates = new List<OutlineColorState>();
        // GetTransformPath allocates a list plus a joined string per call, and the
        // exclusion checks below run once or twice for every Graphic in a full HUD
        // walk (700+ ApplyGraphic calls per pass, profiled 2026-08-06). HUD elements
        // never reparent at runtime, so path-derived answers are cached per transform.
        private static readonly Dictionary<int, bool> EladsPathCache = new Dictionary<int, bool>();
        private static readonly Dictionary<int, bool> OverlayPathCache = new Dictionary<int, bool>();
        private const int PathCacheLimit = 4096;
        // #1882 C2: whether a transform belongs to a stock part a loaded mod draws (IsForeignStockPart), by
        // instance id; HUD elements never reparent, so the answer holds until the Default preset's restore.
        private static readonly Dictionary<int, bool> ForeignPartCache = new Dictionary<int, bool>();
        // #1882 (R4): the stock elements tinted in a named role (ApplyRole), by instance id. The palette-family
        // walks skip them: a Secondary, Ink or Danger role ink can itself read as a theme-family color, which
        // the walks would repaint Accent. Cleared with the snapshots by the Default preset's restore; a HUD
        // torn down with its scene leaves its entries behind, swept as new ones come.
        private static readonly Dictionary<int, Graphic> NamedRoleGraphics = new Dictionary<int, Graphic>();
        private static readonly List<int> GoneNamedRoleIds = new List<int>();

        private sealed class OutlineColorState
        {
            internal Outline Outline;
            internal Color Color;
            // #1523 (H3): as GraphicColorState.Held and SeenAtHold, for the outline's effect color.
            internal bool Held;
            internal Color SeenAtHold;
        }

        private sealed class LineRendererColorState
        {
            internal LineRenderer Renderer;
            internal Color StartColor;
            internal Color EndColor;
        }

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiTheme.ThemeChanged += OnThemeChanged;
            HudThemePackages.Changed += OnThemePackagesChanged;
            // #1160: Contracted re-runs the report restyle from the retry that finally applies
            // its report. Installed beside the theme subscription so the seam's lifetime is this
            // type's; Contracted reads null and does nothing when Y4NGZUI is absent.
            Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle = ApplyPerformanceReportNow;
            // #1523 (D2): the second step of every stock hand-back (StockHudHandback), installed
            // for this type's lifetime like the seam above.
            StockHudHandback.PresetTint = TintHandedBack;
            OnThemeChanged(UiTheme.CurrentPreset);
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                HudThemePackages.Changed -= OnThemePackagesChanged;
                Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle = null;
                StockHudHandback.PresetTint = null;
                _initialized = false;
            }

            RestoreAllCapturedColors();
            // #1882 (R4): every vertex ink comes off with the recolor.
            StockRoleTextInk.UnhookAll();
            StockRoleMeshEffect.StripAll();
            DestroyInstance();
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            // #1523 (D2): the recolor follows the effective preset, so the Default preset is the only
            // branch that restores every captured color, refreshes the hotbar animators and drops the
            // instance. Default is effective under every active HUD theme but Vanilla, Immersive included, and under
            // Vanilla while the Color preset is Vanilla, so a switch to either lands here
            // and a switch back to any preset but Default re-applies the preset. #1882 C2: while LethalHUD is
            // loaded every preset takes this branch, so the stock HUD looks as on the Vanilla preset.
            if (!StockTintPolicy.Tints(preset) || HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud)
            {
                RestoreAllCapturedColors();
                // #1882 (R4): every stock role ink comes off: the text inks unhook and the mesh inks are stripped,
                // each queuing one rebuild that draws vanilla's colors. The next tinting preset's HUD pass lays
                // them again (RestoreAllCapturedColors has dropped the scan sets and their inked marks). The
                // hotbar frames' ink stays attached, inert, and redraws stock on its own ThemeChanged subscription.
                StockRoleTextInk.UnhookAll();
                StockRoleMeshEffect.StripAll();
                RefreshHotbarAnimators();
                DestroyInstance();
                // The signal translator text's Immersive ink is not a preset tint: the restore above took it off, so it is laid again.
                ApplySignalTranslatorInk(HUDManager.Instance);
                return;
            }

            // #1882 (R4): between two tinting presets every vertex ink redraws in the new palette.
            StockRoleTextInk.RefreshAll();
            StockRoleMeshEffect.RefreshAll();
            EnsureInstance();
            if (_instance != null)
                _instance.ApplyAllLiveUi();
        }

        internal static void EnsureInstance()
        {
            if (!RecoloringEnabled())
            {
                DestroyInstance();
                return;
            }

            if (_instance != null)
                return;

            var go = new GameObject("Y4NGZ_VanillaUiThemePolish");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VanillaUiThemePolish>();
        }

        internal static void ApplyNow(HUDManager hud = null)
        {
            if (!RecoloringEnabled())
            {
                // Under Immersive the signal translator text takes the frame's ink whatever the preset.
                ApplySignalTranslatorInk(hud != null ? hud : HUDManager.Instance);
                return;
            }

            EnsureInstance();
            if (_instance == null)
                return;

            _instance.ApplyHud(hud != null ? hud : HUDManager.Instance);
        }

        internal static void ApplyHotbarNow(HUDManager hud = null)
        {
            if (!RecoloringEnabled())
                return;

            EnsureInstance();
            if (_instance != null)
                _instance.ApplyHotbar(hud != null ? hud : HUDManager.Instance);
        }

        internal static void ApplyHotbarAfterSlotChange()
        {
            if (!RecoloringEnabled())
                return;

            EnsureInstance();
            if (_instance == null)
                return;

            _instance.ApplyHotbar(HUDManager.Instance);
        }

        internal static void ApplyTipsNow(HUDManager hud)
        {
            if (!RecoloringEnabled() || hud == null)
                return;

            EnsureInstance();
            if (_instance == null)
                return;

            // #1523 (S4): a stock tip panel another renderer replaces is never preset-tinted.
            if (!NotificationTintGate.MayTintNotifications)
                return;

            ApplyText(hud.tipsPanelHeader, UiTheme.Accent);
            ApplyText(hud.tipsPanelBody, UiTheme.Dim);
            ApplyPanelRoot(hud.tipsPanelAnimator != null ? hud.tipsPanelAnimator.transform : null);
        }

        // #1523 S3: ScanRenderer's UpdateScanNodes postfix calls this every frame while the stock
        // HUD owns Scan. UpdateScanNodes runs every frame while any scan ping is on screen;
        // retinting 13+ elements (4x GetComponentsInChildren each) per frame measured ~8ms/frame
        // of UI rebuild time. Scan pings live for seconds — a 0.25s cadence is invisible.
        private const float ScanApplyIntervalSeconds = 0.25f;
        private static float _nextScanApplyAt;

        internal static void ApplyScanNow(HUDManager hud)
        {
            if (!RecoloringEnabled())
                return;

            float now = Time.unscaledTime;
            if (now < _nextScanApplyAt)
                return;
            _nextScanApplyAt = now + ScanApplyIntervalSeconds;

            EnsureInstance();
            if (_instance == null)
                return;

            _instance.ApplyScanElements(hud);
        }

        /// <summary>
        /// #1523 S3: the Scan renderer's hand-back. Its stock elements reappear on the next
        /// <c>UpdateScanNodes</c>, so the tint runs there rather than up to one cadence late.
        /// </summary>
        internal static void RequestScanTint()
        {
            _nextScanApplyAt = 0f;
        }

        /// <summary>
        /// #1523 (D2): the stock color of a vanilla graphic a Y4NGZUI surface is about to restyle.
        /// Surfaces capture their baseline through here rather than from the live color: once this
        /// type has tinted the graphic for a non-Default preset (its HUDManager.Start postfix, or a
        /// Vanilla period, leaves the tint on), its pre-tint snapshot is the stock color and the
        /// live one is the tint.
        /// </summary>
        internal static Color StockColorOf(Graphic graphic)
        {
            if (graphic == null)
                return Color.white;

            bool snapshotted = OriginalGraphicColors.TryGet(graphic.GetInstanceID(), graphic, out GraphicColorState state);
            return StockHudHandback.Baseline(snapshotted, snapshotted ? state.Stock : default, graphic.color);
        }

        /// <summary>
        /// #1523 (D2): writes a surface's stock baseline back onto a vanilla graphic it restyled. A
        /// snapshot this type took while that surface had the graphic restyled is corrected to the
        /// same stock color, so the Default preset's restore and every later tint start from stock
        /// rather than from the Y4NGZUI restyle.
        /// </summary>
        internal static void RestoreStockColor(Graphic graphic, Color stock)
        {
            if (graphic == null || GameplayHudHost.OwnsTransform(graphic.transform))
                return;

            graphic.color = stock;
            if (OriginalGraphicColors.TryGet(graphic.GetInstanceID(), graphic, out GraphicColorState state))
                state.Stock = stock;
        }

        /// <summary>
        /// #1523 (H3): <see cref="RestoreStockColor"/> for a round-end graphic, whose color is RGB-owned
        /// (<see cref="RoundEndColorOwnership"/>): writes <paramref name="stock"/>'s RGB with the
        /// graphic's live alpha, which a consumer may be fading, and corrects a snapshot this type took
        /// to the same RGB while keeping the snapshot's own alpha, so the Default preset's restore never
        /// rewinds the alpha to the moment of the hand-back.
        /// </summary>
        internal static void RestoreStockRgb(Graphic graphic, Color stock)
        {
            if (graphic == null || GameplayHudHost.OwnsTransform(graphic.transform))
                return;

            graphic.color = RoundEndColorOwnership.Released(stock, graphic.color);
            if (OriginalGraphicColors.TryGet(graphic.GetInstanceID(), graphic, out GraphicColorState state))
                state.Stock = RoundEndColorOwnership.AtAlpha(stock, state.Stock.a);
        }

        // #1523 (D2): StockHudHandback's tint step: the HUD pass's own rules - the known fields,
        // then the HUDContainer palette-family walk - over the handed-back objects only. Inside a
        // hand-back ApplyGraphic paints nothing StockHudHandback.MayTint does not admit, so a
        // surface Y4NGZUI still owns keeps the color its owner set. Synchronous, behind the same
        // preset gate as the HUD pass, and it restarts no HUD-wide coroutine.
        // #1523 (H3): a handed-back round-end page sits beside HUDContainer under the HUD canvas,
        // where the HUD pass's last word is the panel rule (its report, fired and stats-ancestor
        // panel walks), so its objects take that rule instead of the palette-family walk.
        private static void TintHandedBack(object[] handedBack)
        {
            if (!RecoloringEnabled())
                return;

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return;

            ApplyKnownTextFields(hud);
            // #1882 (R4): the vitals' named roles and vertex inks, over the handed-back objects only.
            ApplyVitalsRoles(hud);
            EnsureRoleInks(hud);
            if (PromptPresentationPolicy.ShouldTintStockHold(
                HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.ControlTips), hud.holdInteractionFillAmount))
                ApplyGraphic(hud.holdInteractionFillAmount, UiTheme.Accent);

            Transform report = RoundEndRoots.Report(hud);
            Transform quota = RoundEndRoots.ProfitQuota(hud);
            Transform fired = RoundEndRoots.GameOver(hud);
            for (int i = 0; i < handedBack.Length; i++)
            {
                Graphic graphic = handedBack[i] as Graphic;
                if (graphic != null && IsUnderRoundEndPage(graphic.transform, report, quota, fired))
                    ApplyPanelGraphic(graphic);
            }

            Transform container = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            if (container == null || IsEladsHudTransform(container))
                return;

            for (int i = 0; i < handedBack.Length; i++)
            {
                Graphic graphic = handedBack[i] as Graphic;
                if (graphic != null && graphic.transform.IsChildOf(container))
                    ApplyPaletteFamilyGraphic(graphic);
            }
        }

        // #1523 (H3): whether a transform is on a round-end page (report, quota banners, fired screen).
        private static bool IsUnderRoundEndPage(Transform target, Transform report, Transform quota, Transform fired) =>
            (report != null && target.IsChildOf(report))
            || (quota != null && target.IsChildOf(quota))
            || (fired != null && target.IsChildOf(fired));

        /// <summary>
        /// Contract UI is exempt from the general-UI gate but its themed report effect lives
        /// with the contract code, not here (#660). Contracted installs an applicator that
        /// runs PerformanceReportThemeApplicator; with no Contracted installed there is no
        /// report theming to do and only the gated general sweep remains.
        /// </summary>
        public static Action<HUDManager> PerformanceReportApplicator;

        internal static void ApplyPerformanceReportNow(HUDManager hud)
        {
            // #731: Contracted installs its applicator through Y4NGZCore's seams now, since it no
            // longer references this assembly. The field above stays for a direct writer.
            Action<HUDManager> reportApplicator = PerformanceReportApplicator
                ?? Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportApplicator;
            if (reportApplicator != null)
            {
                try { reportApplicator(hud); }
                catch (Exception e) { UiPlugin.Log?.LogWarning($"Performance report applicator failed: {e.Message}"); }
            }
            bool recoloring = RecoloringEnabled();
            if (recoloring)
                ApplyNow(hud);

            // #1160: playtest round 2 (2026-09-20) ended with the vanilla player grid un-themed
            // and nothing in the log able to say why. This is the only place the stock report's colour-preset
            // recolour runs, and it is reached only from the FillEndGameStats postfix and from Contracted's
            // one successful report apply - never from Update - so one Info line per pass adds no
            // per-frame work. The gate's one input is reported as data, not re-tested, so
            // RecoloringEnabled() remains the only place it is judged; the saved and followed HUD themes are
            // logged beside it for context and are not part of the gate.
            HUDManager reportHud = hud != null ? hud : HUDManager.Instance;
            bool statsPanelFound = reportHud != null && reportHud.statsUIElements != null;
            UiPlugin.Log?.LogInfo(
                "[Y4NGZUI] Stock performance report colour-preset recolour "
                + (recoloring && statsPanelFound ? "applied" : "skipped")
                + $": statsPanel={(statsPanelFound ? "found" : "missing")}"
                + $", preset={UiTheme.CurrentPreset}, savedTheme={UiThemeState.RequestedHudTheme}"
                + $", followedTheme={UiThemeState.CurrentHudTheme}"
                + $", contractSeam={(reportApplicator != null ? "installed" : "absent")}"
                + (UiThemeState.RequestedHudTheme == HudTheme.Immersive ? " (the Immersive round-end page draws on its own path)." : "."));
        }

        private void ApplyAllLiveUi()
        {
            ApplyHud(HUDManager.Instance);
            ApplyThemedCanvases();
        }

        // #615 task 4.1: the one choke point for every general-UI recolor this type performs -
        // the HUD sweep, the hotbar, the tips panel, the scan pings and the themed canvases.
        // Gated here rather than at each apply entry point so a future apply site cannot be added
        // past the gate by accident. GlobalUiToggleRegression enumerates this type's apply-shaped
        // members by pattern and requires every one of them to consult this predicate, so adding
        // one that does not is a red suite rather than a silent leak.
        //
        // #1523 (D2): the effective preset alone decides; the HUD theme is not consulted here. It
        // reaches this predicate only through UiTheme.CurrentPreset, which is Default under every
        // active theme but Vanilla, Immersive included, and under Vanilla while the player's Color preset is Vanilla
        // (#1523 V2: the stock colors, nothing tinted), so the stock objects are tinted only for the
        // presets other than Default (Vanilla). #1882 C2: and never while LethalHUD is loaded; it draws
        // the stock HUD's colors itself, and the saved preset is left as it is.
        //
        // ApplyPerformanceReportNow is deliberately NOT covered by this: it calls
        // PerformanceReportThemeApplicator.Apply before consulting this predicate, because the
        // performance report is contract UI and is exempt from the gate. It has always
        // run at HudColorPreset.Default too, for the same reason.
        private static bool RecoloringEnabled()
        {
            return StockTintPolicy.Tints(UiTheme.CurrentPreset) && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud;
        }

        private static void DestroyInstance()
        {
            if (_instance == null)
                return;

            var obj = _instance.gameObject;
            _instance = null;
            if (obj != null)
                UnityEngine.Object.Destroy(obj);
        }

        // A full ApplyHud walk touches 700+ Graphics and 250+ TMP texts and measured
        // 141-170ms single-frame spikes (ExtremeStep, profiled 2026-08-06). The cheap
        // known-field passes stay synchronous so the visible HUD retints instantly;
        // the deep tree walks below are spread across frames under a per-frame time
        // budget. ApplyGraphic/ApplyOutline already check-before-set, so a sliced
        // pass dirties no canvas for elements that are already themed.
        private const double HeavyApplyFrameBudgetMs = 3.0;
        private Coroutine _heavyApplyRoutine;

        private void ApplyHud(HUDManager hud)
        {
            if (hud == null)
                return;

            ApplyKnownTextFields(hud);
            ApplyKnownGraphics(hud);
            ApplyVitalsRoles(hud);
            EnsureRoleInks(hud);
            ApplyHotbar(hud);
            ApplyStatsUi(hud.statsUIElements);
            // #1523: a third-party Scan owner's objects, and the stock objects the Scan renderer
            // conceals, are never preset-tinted.
            if (ScanStockConcealer.MayPresetTint(hud))
                ApplyScanElements(hud);

            if (_heavyApplyRoutine != null)
                StopCoroutine(_heavyApplyRoutine);
            _heavyApplyRoutine = StartCoroutine(ApplyHudHeavyRoutine(hud));
        }

        private System.Collections.IEnumerator ApplyHudHeavyRoutine(HUDManager hud)
        {
            var budget = System.Diagnostics.Stopwatch.StartNew();

            Transform container = hud != null && hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            if (container != null && !IsEladsHudTransform(container))
            {
                Graphic[] graphics = container.GetComponentsInChildren<Graphic>(true);
                for (int i = 0; i < graphics.Length; i++)
                {
                    ApplyPaletteFamilyGraphic(graphics[i]);
                    if (budget.Elapsed.TotalMilliseconds >= HeavyApplyFrameBudgetMs)
                    {
                        yield return null;
                        // #1523 (V2): a switch to the Default preset in a frame this pass was suspended
                        // has already restored the stock colors; the pass must not tint over them.
                        if (!RecoloringEnabled())
                        {
                            _heavyApplyRoutine = null;
                            yield break;
                        }
                        budget.Restart();
                    }
                }
            }

            if (hud == null)
            {
                _heavyApplyRoutine = null;
                yield break;
            }

            // #1523 (S4): the tip and announcement panels another renderer replaces stay untinted.
            bool notifications = NotificationTintGate.MayTintNotifications;
            Transform[] panelRoots =
            {
                notifications && hud.tipsPanelAnimator != null ? hud.tipsPanelAnimator.transform : null,
                notifications && hud.globalNotificationAnimator != null ? hud.globalNotificationAnimator.transform : null,
                hud.dialogueBoxAnimator != null ? hud.dialogueBoxAnimator.transform : null,
                hud.scanEffectAnimator != null ? hud.scanEffectAnimator.transform : null,
                hud.endgameStatsAnimator != null ? hud.endgameStatsAnimator.transform : null,
                hud.playersFiredAnimator != null ? hud.playersFiredAnimator.transform : null
            };
            for (int i = 0; i < panelRoots.Length; i++)
            {
                ApplyPanelRoot(panelRoots[i]);
                if (budget.Elapsed.TotalMilliseconds >= HeavyApplyFrameBudgetMs)
                {
                    yield return null;
                    if (!RecoloringEnabled())
                    {
                        _heavyApplyRoutine = null;
                        yield break;
                    }
                    budget.Restart();
                }
            }

            if (hud != null)
                ApplyStatsAncestors(hud.statsUIElements);
            _heavyApplyRoutine = null;
        }

        private static void ApplyKnownTextFields(HUDManager hud)
        {
            Color accent = UiTheme.Accent;
            Color dim = UiTheme.Dim;

            ApplyText(hud.utilitySlotKeyText, dim);
            ApplyText(hud.batteryInventoryNumber, dim);
            ApplyText(hud.holdingTwoHandedItem, dim);
            // #1523: a third-party Scan owner's total-value text, and the stock one the Scan
            // renderer conceals, are never preset-tinted.
            if (ScanStockConcealer.MayPresetTint(hud))
                ApplyText(hud.totalValueText, accent);
            ApplyText(hud.debugText, dim);
            ApplyText(hud.errorLogText, dim);
            ApplyText(hud.HUDQuotaNumerator, accent);
            ApplyText(hud.HUDQuotaDenominator, dim);
            ApplyText(hud.loadingText, accent);
            ApplyText(hud.planetInfoHeaderText, accent);
            ApplyText(hud.planetInfoSummaryText, dim);
            ApplyText(hud.planetRiskLevelText, accent);
            ApplyText(hud.chatText, dim);
            ApplyText(hud.typingIndicator, accent);
            ApplyText(hud.instabilityCounterNumber, accent);
            ApplyText(hud.instabilityCounterText, dim);
            ApplySignalTranslatorInk(hud);
            ApplyText(hud.deviceChangeText, accent);
            // #1523 (S4): a stock copy another renderer replaces is never preset-tinted.
            bool notifications = NotificationTintGate.MayTintNotifications;
            if (notifications)
                ApplyRole(hud.statusEffectText, StockRoleInk.Element.StatusEffectText);
            if (NotificationTintGate.MayTintDeskSale)
            {
                ApplyText(hud.moneyRewardsTotalText, accent);
                ApplyText(hud.moneyRewardsListText, dim);
            }
            if (notifications)
            {
                ApplyText(hud.tipsPanelHeader, accent);
                ApplyText(hud.tipsPanelBody, dim);
                ApplyText(hud.globalNotificationText, accent);
            }
            ApplyText(hud.dialogeBoxHeaderText, accent);
            ApplyText(hud.dialogeBoxText, dim);
            ApplyText(hud.advertTopText, accent);
            ApplyText(hud.advertBottomText, dim);
            ApplyText(hud.spectatingPlayerText, accent);
            ApplyText(hud.spectatorTipText, dim);
            ApplyText(hud.holdButtonToEndGameEarlyText, accent);
            ApplyText(hud.holdButtonToEndGameEarlyVotesText, dim);
            if (HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.Clock).Kind == HudSurfaceOwnerKind.Stock)
                ApplyRole(hud.clockNumber, StockRoleInk.Element.ClockNumber);
            ApplyText(hud.playerLevelText, accent);
            ApplyText(hud.playerLevelXPCounter, dim);
            ApplyText(hud.newProfitQuotaText, accent);
            ApplyText(hud.reachedProfitQuotaBonusText, dim);
            ApplyText(hud.profitQuotaDaysLeftText, accent);
            ApplyText(hud.profitQuotaDaysLeftText2, dim);
            ApplyText(hud.EndOfRunStatsText, dim);
            ApplyText(hud.buildModeControlTip, accent);

            if (HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.ControlTips).Kind != HudSurfaceOwnerKind.Stock
                || hud.controlTipLines == null)
                return;

            foreach (TextMeshProUGUI line in hud.controlTipLines)
                ApplyRole(line, StockRoleInk.Element.ControlTipLine);
        }

        private static void ApplyKnownGraphics(HUDManager hud)
        {
            Color accent = UiTheme.Accent;
            Color dim = UiTheme.Dim;

            // #1882 (R4): the battery icon and meter are the vitals' (ApplyVitalsRoles, EnsureRoleInks).
            ApplyRole(hud.PTTIcon, StockRoleInk.Element.PushToTalkIcon);
            if (HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Stock)
                ApplyGraphic(hud.holdInteractionFillAmount, accent);
            if (HudKnownOwnerRegistration.PresetTintOwnerOf(HudSurface.Clock).Kind == HudSurfaceOwnerKind.Stock)
            {
                ApplyGraphic(hud.shipLeavingEarlyIcon, dim);
                ApplyRole(hud.clockIcon, StockRoleInk.Element.ClockIcon);
            }
            ApplyGraphic(hud.holdButtonToEndGameEarlyMeter, accent);
            ApplyGraphic(hud.playerLevelMeter, accent);

            if (hud.rewardsScrollbar != null)
                ApplyPanelRoot(hud.rewardsScrollbar.transform);
        }

        // #1882 (R4): the vitals' named roles, which no HUDManager field reaches for Self and the critical
        // injury caption. Color writes only: SelfRed's fade and the caption's show and hide stay vanilla's
        // (their CanvasGroup alpha, the parent's enabled), and each write keeps the element's live alpha.
        private static void ApplyVitalsRoles(HUDManager hud)
        {
            if (!RecoloringEnabled() || hud == null)
                return;

            Transform corner = TopLeftCornerOf(hud);
            ApplyRole(SprintMeterOf(corner), StockRoleInk.Element.SprintMeter);
            ApplyRole(FindGraphic(corner, "Self"), StockRoleInk.Element.Self);
            Graphic selfRed = hud.selfRedCanvasGroup != null ? hud.selfRedCanvasGroup.GetComponent<Graphic>() : null;
            ApplyRole(selfRed != null ? selfRed : FindGraphic(corner, "SelfRed"), StockRoleInk.Element.SelfRed);
            ApplyRole(hud.batteryMeter, StockRoleInk.Element.BatteryMeter);
            Transform container = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            ApplyRole(FindGraphic(container, "SpecialHUDGraphics/CriticalInjury/TipLeft1"),
                StockRoleInk.Element.CriticalInjuryText);
        }

        // The vitals' TopLeftCorner: the canvas group of HUDManager.PlayerInfo, else the stock path.
        private static Transform TopLeftCornerOf(HUDManager hud)
        {
            CanvasGroup group = hud.PlayerInfo != null ? hud.PlayerInfo.canvasGroup : null;
            if (group != null)
                return group.transform;
            return hud.HUDContainer != null ? hud.HUDContainer.transform.Find("TopLeftCorner") : null;
        }

        // The sprint meter vanilla fills (PlayerControllerB.sprintMeterUI), else the stock path before the
        // local player exists.
        private static Graphic SprintMeterOf(Transform corner)
        {
            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            if (player == null && StartOfRound.Instance != null)
                player = StartOfRound.Instance.localPlayerController;
            if (player != null && player.sprintMeterUI != null)
                return player.sprintMeterUI;
            return FindGraphic(corner, "SprintMeter");
        }

        private static Graphic FindGraphic(Transform parent, string path)
        {
            Transform child = parent != null ? parent.Find(path) : null;
            return child != null ? child.GetComponent<Graphic>() : null;
        }

        // #1882 (R4): the stock objects a vanilla Animator recolors every frame take a vertex ink rather than a
        // color write, so the ink lands after the Animator: the weight text's ramp, the battery icon's role.
        private static void EnsureRoleInks(HUDManager hud)
        {
            if (!RecoloringEnabled() || hud == null)
                return;

            EnsureTextInk(hud.weightCounter, StockRoleTextInk.Target.Weight);
            EnsureMeshInk(hud.batteryIcon, StockRoleMeshEffect.Target.BatteryIcon, hud.batteryMeter);
        }

        // #1882 (R4): lays a mesh ink, or releases one from a graphic another owner now draws, as
        // StockRoleInk.AttachStep decides. Inside a stock hand-back only the objects it hands back change; the
        // rest keep their ink. True when the graphic carries the ink afterwards.
        private static bool EnsureMeshInk(Graphic graphic, StockRoleMeshEffect.Target target, Image batteryMeter)
        {
            if (graphic == null)
                return false;

            StockRoleInk.InkStep step = StockRoleInk.AttachStep(
                RecoloringEnabled(), StockHudHandback.MayTint(graphic), PresetExcludes(graphic));
            if (step == StockRoleInk.InkStep.Release)
                StockRoleMeshEffect.Strip(graphic);
            else if (step == StockRoleInk.InkStep.Attach)
                StockRoleMeshEffect.Ensure(graphic, target, batteryMeter);
            return step == StockRoleInk.InkStep.Attach;
        }

        // #1882 (R4): as EnsureMeshInk, for a TMP text.
        private static bool EnsureTextInk(TMP_Text text, StockRoleTextInk.Target target)
        {
            if (text == null)
                return false;

            StockRoleInk.InkStep step = StockRoleInk.AttachStep(
                RecoloringEnabled(), StockHudHandback.MayTint(text), PresetExcludes(text));
            if (step == StockRoleInk.InkStep.Release)
                StockRoleTextInk.Unhook(text);
            else if (step == StockRoleInk.InkStep.Attach)
                StockRoleTextInk.Hook(text, target);
            return step == StockRoleInk.InkStep.Attach;
        }

        private void ApplyHotbar(HUDManager hud)
        {
            if (hud == null)
                return;

            // #1523 (D6): the slot frames take the frame ink; the item artwork in them never does,
            // and an ink an earlier pass left on it is stripped.
            HotbarThemeTargets.Apply<Graphic>(
                hud.itemSlotIconFrames, hud.itemSlotIcons, hud.itemOnlySlotIconFrame, hud.itemOnlySlotIcon,
                AttachHotbarFrame, HotbarThemeMeshEffect.Strip);
        }

        // #1882 (R4): a slot frame another owner draws gives the frame ink back; inside a stock hand-back only
        // the frames it hands back change.
        private static void AttachHotbarFrame(Graphic frame, int slotIndex)
        {
            if (frame == null || !StockHudHandback.MayTint(frame))
                return;

            if (PresetExcludes(frame))
                HotbarThemeMeshEffect.Strip(frame);
            else
                HotbarThemeMeshEffect.Attach(frame, slotIndex);
        }

        private static void ApplyStatsUi(EndOfGameStatUIElements stats)
        {
            if (stats == null)
                return;

            Color accent = UiTheme.Accent;
            Color dim = UiTheme.Dim;

            ApplyText(stats.quotaNumerator, accent);
            ApplyText(stats.quotaDenominator, dim);
            ApplyTextArray(stats.playerNamesText, accent);
            ApplyTextArray(stats.playerNotesText, dim);
            ApplyText(stats.gradeLetter, accent);
            ApplyText(stats.penaltyAddition, accent);
            ApplyText(stats.penaltyTotal, dim);
            ApplyText(stats.challengeCollectedText, dim);
            ApplyText(stats.challengeRankText, accent);
            ApplyGraphicArray(stats.playerStates, dim);
                // Full-screen fades/overlays must keep their original color/alpha or they can hide the whole game.
        }

        private void ApplyScanElements(HUDManager hud)
        {
            // #1882 C2: the Scan renderer's per-frame call answers Stock under the Vanilla theme even with a scan mod
            // loaded; that mod's elements are never preset-tinted (StockScanTintGate), as in ApplyHud.
            if (hud == null || hud.scanElements == null || !ScanStockConcealer.MayPresetTint(hud))
                return;

            foreach (RectTransform scanElement in hud.scanElements)
            {
                if (scanElement != null)
                    ApplyScanElement(scanElement);
            }
        }

        private static void ApplyScanElement(Transform root)
        {
            Color accent = UiTheme.Accent;
            ScanElementComponents components = ResolveScanElementComponents(root);
            if (components == null)
                return;

            // #1882 (R4): the rings, boxes and texts the ScanObject Animator recolors every frame take a
            // vertex ink by the node's class (StockRoleInk.Scan) instead of one Accent and White color
            // write. A set is marked inked only once every graphic in it carries its ink, so one another
            // owner drew is tried again on the next pass.
            if (!components.Inked)
            {
                bool inked = true;
                Graphic[] graphics = components.Graphics;
                for (int i = 0; i < graphics.Length; i++)
                {
                    Graphic graphic = graphics[i];
                    if (graphic is TMP_Text text)
                        inked &= EnsureTextInk(text, StockRoleTextInk.Target.ScanText);
                    else if (graphic != null)
                        inked &= EnsureMeshInk(graphic, ScanMeshTargetOf(graphic), null);
                }

                components.Inked = inked;
            }

            Outline[] outlines = components.Outlines;
            for (int i = 0; i < outlines.Length; i++)
                ApplyOutline(outlines[i], accent);

            LineRenderer[] lines = components.Lines;
            for (int i = 0; i < lines.Length; i++)
                ApplyLineRenderer(lines[i], accent);
        }

        // A scan node's Text/HeaderTextBox and Text/SubTextBox are its boxes; the other images are rings.
        private static StockRoleMeshEffect.Target ScanMeshTargetOf(Graphic graphic) =>
            graphic.gameObject.name.IndexOf("Box", StringComparison.Ordinal) >= 0
                ? StockRoleMeshEffect.Target.ScanBox
                : StockRoleMeshEffect.Target.ScanRing;

        /// <summary>
        /// Scan elements are a fixed pool reused for the whole session, so their component sets are
        /// resolved once instead of three <c>GetComponentsInChildren</c> walks per element per pass.
        /// The entry is rebuilt when the element's direct child count changes or the short lifetime
        /// expires, which covers any node that populates its contents lazily.
        /// </summary>
        private static ScanElementComponents ResolveScanElementComponents(Transform root)
        {
            if (root == null)
                return null;

            int id = root.GetInstanceID();
            float now = Time.unscaledTime;
            if (ScanElementComponentCache.TryGetValue(id, out ScanElementComponents cached)
                && cached.Root == root
                && cached.ChildCount == root.childCount
                && now < cached.RefreshAt)
            {
                return cached;
            }

            if (ScanElementComponentCache.Count >= PathCacheLimit)
                ScanElementComponentCache.Clear();

            var components = new ScanElementComponents
            {
                Root = root,
                ChildCount = root.childCount,
                RefreshAt = now + ScanElementCacheLifetimeSeconds,
                Graphics = root.GetComponentsInChildren<Graphic>(true),
                Outlines = root.GetComponentsInChildren<Outline>(true),
                Lines = root.GetComponentsInChildren<LineRenderer>(true),
            };
            ScanElementComponentCache[id] = components;
            return components;
        }

        private sealed class ScanElementComponents
        {
            internal Transform Root;
            internal int ChildCount;
            internal float RefreshAt;
            internal Graphic[] Graphics;
            internal Outline[] Outlines;
            // #1882 (R4): set once the set's graphics carry their scan inks.
            internal bool Inked;
            internal LineRenderer[] Lines;
        }

        private static void ApplyPanelRoot(Transform root)
        {
            if (root == null)
                return;
            if (IsEladsHudTransform(root))
                return;

            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
                ApplyPanelGraphic(graphic);

            foreach (Outline outline in root.GetComponentsInChildren<Outline>(true))
                ApplyOutline(outline, UiTheme.Accent);
        }

        // The panel walk's rule for one graphic: a text takes the accent, a panel-like image the
        // panel color, any other palette-family graphic the accent.
        private static void ApplyPanelGraphic(Graphic graphic)
        {
            if (graphic == null)
                return;
            if (IsEladsHudTransform(graphic.transform))
                return;
            // #1882 (R4): a named role keeps its role ink.
            if (NamedRoleGraphics.ContainsKey(graphic.GetInstanceID()))
                return;

            if (graphic is TMP_Text text)
            {
                ApplyText(text, UiTheme.Accent);
                return;
            }

            Color judged = WalkColorOf(graphic);
            if (IsLikelyPanelGraphic(graphic, judged))
                ApplyGraphic(graphic, UiTheme.Panel);
            else if (StockRoleInk.IsThemeFamily(judged))
                ApplyGraphic(graphic, UiTheme.Accent);
        }

        private static void ApplyPaletteFamiliesUnder(Transform root)
        {
            if (root == null)
                return;
            if (IsEladsHudTransform(root))
                return;

            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
                ApplyPaletteFamilyGraphic(graphic);
        }

        private static void ApplyPaletteFamilyGraphic(Graphic graphic)
        {
            if (graphic == null)
                return;
            if (IsEladsHudTransform(graphic.transform))
                return;
            // #1882 (R4): a named role keeps its role ink.
            if (NamedRoleGraphics.ContainsKey(graphic.GetInstanceID()))
                return;

            if (graphic is TMP_Text text)
            {
                if (StockRoleInk.IsThemeFamily(WalkColorOf(text)))
                    ApplyText(text, UiTheme.Accent);
                return;
            }

            if (StockRoleInk.IsThemeFamily(WalkColorOf(graphic)))
                ApplyGraphic(graphic, UiTheme.Accent);
        }

        private static void ApplyThemedCanvases()
        {
            Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            foreach (Canvas canvas in canvases)
            {
                if (canvas == null || !ShouldThemeCanvas(canvas))
                    continue;

                ApplyPanelRoot(canvas.transform);
                ApplyPaletteFamiliesUnder(canvas.transform);
            }
        }

        private static bool ShouldThemeCanvas(Canvas canvas)
        {
            string name = canvas.name;
            string rootName = canvas.transform.root != null ? canvas.transform.root.name : string.Empty;

            if (IsEladsHudTransform(canvas.transform))
                return false;

            return ContainsUiOwner(name)
                || ContainsUiOwner(rootName)
                || name.Contains("Emote")
                || rootName.Contains("Emote");
        }

        private static bool ContainsUiOwner(string value)
        {
            return !string.IsNullOrEmpty(value)
                && (value.Contains("Y4NGZ")
                    || value.Contains("HUD")
                    || value.Contains("Endgame")
                    || value.Contains("PlayersFired"));
        }

        private static void ApplyStatsAncestors(EndOfGameStatUIElements stats)
        {
            if (stats == null)
                return;

            ApplyAncestorPanels(stats.penaltyAddition != null ? stats.penaltyAddition.transform : null);
            ApplyAncestorPanels(stats.penaltyTotal != null ? stats.penaltyTotal.transform : null);
            ApplyAncestorPanels(stats.gradeLetter != null ? stats.gradeLetter.transform : null);
        }

        private static void ApplyAncestorPanels(Transform transform)
        {
            for (int i = 0; transform != null && i < 5; i++, transform = transform.parent)
                ApplyPanelRoot(transform);
        }

        private static void RestoreAllCapturedColors()
        {
            HeldGraphicStates.Clear();
            HeldOutlineStates.Clear();
            // #1523 (H3): a round-end graphic's color is RGB-owned (RoundEndColorOwnership): its stock
            // RGB goes back with its live alpha, which a consumer may be fading; everything else as ever.
            HUDManager hud = HUDManager.Instance;
            Transform report = RoundEndRoots.Report(hud);
            Transform quota = RoundEndRoots.ProfitQuota(hud);
            Transform fired = RoundEndRoots.GameOver(hud);
            foreach (GraphicColorState state in OriginalGraphicColors.All)
            {
                if (state.Target == null || GameplayHudHost.OwnsTransform(state.Target.transform))
                    continue;
                // #1523 (H3): a round-end page a theme draws keeps the theme's colors, and its stock
                // snapshot is held rather than dropped, so the page still goes back to stock later.
                if (RoundEndThemeCoverage.Protects(state.Target.transform))
                {
                    state.Hold(state.Target.color);
                    HeldGraphicStates.Add(state);
                    continue;
                }
                if (!ClockRenderer.ProtectsStockTransform(state.Target.transform)
                    && !CompassCoverage.IsThemedStrip(state.Target)
                    && !ScrapCollectedHud.ThemeOwnsTransform(state.Target.transform)
                    && !DeskSaleHud.ThemeOwnsTransform(state.Target.transform)
                    && !ScanOverlay.ThemeOwnsTransform(state.Target.transform)
                    // #1523 (H5): nor the Upgrades surfaces while a theme draws them.
                    && !UpgradesThemeCoverage.ThemeOwnsTransform(state.Target.transform))
                {
                    if (IsUnderRoundEndPage(state.Target.transform, report, quota, fired))
                        state.Target.color = RoundEndColorOwnership.Released(state.Stock, state.Target.color);
                    else
                        state.Target.color = state.Stock;
                }
            }

            foreach (OutlineColorState state in OriginalOutlineColors.Values)
            {
                if (state.Outline == null || GameplayHudHost.OwnsTransform(state.Outline.transform))
                    continue;
                if (RoundEndThemeCoverage.Protects(state.Outline.transform))
                {
                    if (!state.Held)
                    {
                        state.Held = true;
                        state.SeenAtHold = state.Outline.effectColor;
                    }
                    HeldOutlineStates.Add(state);
                    continue;
                }
                if (!ClockRenderer.ProtectsStockTransform(state.Outline.transform)
                    // #1523 (H5): nor the Upgrades surfaces while a theme draws them.
                    && !UpgradesThemeCoverage.ThemeOwnsTransform(state.Outline.transform))
                {
                    if (IsUnderRoundEndPage(state.Outline.transform, report, quota, fired))
                        state.Outline.effectColor = RoundEndColorOwnership.Released(state.Color, state.Outline.effectColor);
                    else
                        state.Outline.effectColor = state.Color;
                }
            }

            foreach (LineRendererColorState state in OriginalLineRendererColors.Values)
            {
                if (state.Renderer == null || GameplayHudHost.OwnsTransform(state.Renderer.transform))
                    continue;

                state.Renderer.startColor = state.StartColor;
                state.Renderer.endColor = state.EndColor;
            }

            OriginalGraphicColors.Clear();
            OriginalOutlineColors.Clear();
            OriginalLineRendererColors.Clear();
            EladsPathCache.Clear();
            OverlayPathCache.Clear();
            ForeignPartCache.Clear();
            ScanElementComponentCache.Clear();
            NamedRoleGraphics.Clear();

            // #1523 (H3): the held snapshots stay, for StockColorOf and ReleaseHeldRoundEndColors.
            HeldGraphicIds.Clear();
            for (int i = 0; i < HeldGraphicStates.Count; i++)
            {
                GraphicColorState state = HeldGraphicStates[i];
                int id = state.Target.GetInstanceID();
                OriginalGraphicColors.Put(id, state);
                HeldGraphicIds.Add(id);
            }
            HeldGraphicStates.Clear();

            HeldOutlineIds.Clear();
            for (int i = 0; i < HeldOutlineStates.Count; i++)
            {
                OutlineColorState state = HeldOutlineStates[i];
                int id = state.Outline.GetInstanceID();
                OriginalOutlineColors[id] = state;
                HeldOutlineIds.Add(id);
            }
            HeldOutlineStates.Clear();
        }

        /// <summary>
        /// #1523 (H3): at the Default preset, writes back each stock color
        /// <see cref="RestoreAllCapturedColors"/> held for a round-end page a theme was drawing, once
        /// no theme draws that page, and drops the snapshot as the Default restore does. Ownership-aware
        /// (<see cref="RoundEndColorOwnership"/>): it writes only while the graphic's RGB is still the
        /// one seen at the hold (a color the theme handed back or a consumer wrote since is kept) and
        /// then keeps the live alpha (a consumer may be fading it). Run after every theme-package
        /// change, when the theme's own attachments have handed their pages back. Under any other
        /// preset a held snapshot whose page no theme draws turns ordinary (this type's next pass tints
        /// over it, and a later hold sees that tint afresh); with nothing held it does nothing.
        /// </summary>
        internal static void ReleaseHeldRoundEndColors()
        {
            bool recoloring = RecoloringEnabled();
            for (int i = HeldGraphicIds.Count - 1; i >= 0; i--)
            {
                int id = HeldGraphicIds[i];
                bool known = OriginalGraphicColors.TryGet(id, out GraphicColorState state);
                if (known && state.Target != null && !GameplayHudHost.OwnsTransform(state.Target.transform))
                {
                    if (RoundEndThemeCoverage.Protects(state.Target.transform))
                        continue;
                    Color current = state.Target.color;
                    // #1523 (H5): a graphic the Hairline token-strip attachment still owns is not written
                    // here; the attachment restores its own snapshot when it disposes.
                    if (!recoloring && !UpgradesThemeCoverage.ThemeOwnsTransform(state.Target.transform) && RoundEndColorOwnership.ShouldRestoreHeld(current, state.SeenAtHold))
                        state.Target.color = RoundEndColorOwnership.Released(state.Stock, current);
                }
                if (known)
                    state.Held = false;
                if (!recoloring)
                    OriginalGraphicColors.Remove(id);
                HeldGraphicIds.RemoveAt(i);
            }

            for (int i = HeldOutlineIds.Count - 1; i >= 0; i--)
            {
                int id = HeldOutlineIds[i];
                bool known = OriginalOutlineColors.TryGetValue(id, out OutlineColorState state);
                if (known && state.Outline != null && !GameplayHudHost.OwnsTransform(state.Outline.transform))
                {
                    if (RoundEndThemeCoverage.Protects(state.Outline.transform))
                        continue;
                    Color current = state.Outline.effectColor;
                    // #1523 (H5): same ownership rule for outlines the H5 attachment still owns.
                    if (!recoloring && !UpgradesThemeCoverage.ThemeOwnsTransform(state.Outline.transform) && RoundEndColorOwnership.ShouldRestoreHeld(current, state.SeenAtHold))
                        state.Outline.effectColor = RoundEndColorOwnership.Released(state.Color, current);
                }
                if (known)
                    state.Held = false;
                if (!recoloring)
                    OriginalOutlineColors.Remove(id);
                HeldOutlineIds.RemoveAt(i);
            }
        }

        private static void RefreshHotbarAnimators()
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return;

            if (hud.itemSlotIconFrames != null)
            {
                for (int i = 0; i < hud.itemSlotIconFrames.Length; i++)
                {
                    Graphic frame = hud.itemSlotIconFrames[i];
                    Animator animator = frame != null ? frame.GetComponent<Animator>() : null;
                    if (animator != null && animator.isActiveAndEnabled)
                        animator.Update(0f);
                }
            }

            if (hud.itemOnlySlotIconFrame != null)
            {
                Animator animator = hud.itemOnlySlotIconFrame.GetComponent<Animator>();
                if (animator != null && animator.isActiveAndEnabled)
                    animator.Update(0f);
            }
        }

        private static void ApplyTextArray(TextMeshProUGUI[] texts, Color color)
        {
            if (texts == null)
                return;

            foreach (TextMeshProUGUI text in texts)
                ApplyText(text, color);
        }

        private static void ApplyGraphicArray(Graphic[] graphics, Color color)
        {
            if (graphics == null)
                return;

            foreach (Graphic graphic in graphics)
                ApplyGraphic(graphic, color);
        }

        private static void ApplyText(TMP_Text text, Color color)
        {
            if (text == null || GameplayHudHost.OwnsTransform(text.transform))
                return;
            if (IsEladsHudTransform(text.transform))
                return;

            ApplyGraphic(text, color);
        }

        private static void ApplyGraphic(Graphic graphic, Color color)
        {
            if (graphic == null || PresetExcludes(graphic))
                return;
            // #1523 (D2): inside a stock hand-back, only the objects it hands back.
            if (!StockHudHandback.MayTint(graphic))
                return;
            // #1882 (R4): a graphic a vertex ink draws takes no color write; the ink maps the color its
            // Animator writes, which a write here would be captured over.
            if (CarriesVertexInk(graphic))
                return;

            Color current = graphic.color;
            Color tinted = OriginalGraphicColors.Tint(graphic.GetInstanceID(), graphic, current, color, out GraphicColorState state);
            if (current != tinted)
                graphic.color = tinted;
            // The exact color the graphic shows now (Color's == is approximate, so a near-equal tint is never
            // written), which the walks' exact compare (StockRoleInk.WalkColor) knows as this type's own.
            state.Written = graphic.color;
        }

        // Every rule that keeps a preset tint off a graphic, a color write or a vertex ink alike: another
        // owner draws it, or it is item artwork or a fullscreen overlay.
        private static bool PresetExcludes(Graphic graphic)
        {
            if (GameplayHudHost.OwnsTransform(graphic.transform))
                return true;
            // #1523 (H1): nor the compass strip while a theme draws the compass; the theme owns its color.
            if (CompassCoverage.IsThemedStrip(graphic))
                return true;
            // #1523 (H2): nor the scrap cards or the desk-sale receipt while a theme draws them.
            if (ScrapCollectedHud.ThemeOwnsTransform(graphic.transform)
                || DeskSaleHud.ThemeOwnsTransform(graphic.transform))
                return true;
            // #1523 (H2): nor the scan labels and wave while a theme draws the scan.
            if (ScanOverlay.ThemeOwnsTransform(graphic.transform))
                return true;
            // #1523 (H5): nor the Upgrades surfaces (player menu, Command Net minimap, ammo and
            // throwable row, XP token strip) while a theme draws them.
            if (UpgradesThemeCoverage.ThemeOwnsTransform(graphic.transform))
                return true;
            // #1523 (B1): nor the boot line while Hairline draws it, so a preset recolor that reaches it before
            // the theme edge hands it back never captures Hairline's ink as the stock color.
            if (HairlineBootLineHud.ThemeOwnsTransform(graphic.transform))
                return true;
            if (Y4ngzPromptOverlay.BlocksPresetTint(graphic))
                return true;
            // #1523 (D6): item artwork is never painted, whichever pass reaches it.
            if (IsHotbarItemArtwork(graphic))
                return true;
            // #1523 (D2): a theme draws the hotbar renderer's chrome and the renderer copies item
            // icons verbatim, so no polish pass may recolor its subtree.
            if (HotbarRenderer.OwnsTransform(graphic.transform))
                return true;
            // #1523 (S4): nor the notification cards; they paint their own texts and a theme their chrome.
            if (NotificationRenderer.OwnsTransform(graphic.transform))
                return true;
            if (ClockRenderer.ProtectsStockTransform(graphic.transform))
                return true;
            // #1882 C2: nor a stock part a loaded mod draws (the weight text, sprint meter, chat, its meters).
            if (IsForeignStockPart(graphic.transform))
                return true;
            // #1523 (H3): nor a round-end page while a theme draws it; the theme owns its colors.
            if (RoundEndThemeCoverage.Protects(graphic.transform))
                return true;
            if (IsEladsHudTransform(graphic.transform))
                return true;
            return IsFullscreenOverlayGraphic(graphic);
        }

        // #1882 (R4): the hotbar frames, the battery icon, the weight text and the scan rings, boxes and texts.
        private static bool CarriesVertexInk(Graphic graphic) =>
            StockRoleMeshEffect.Carries(graphic)
            || StockRoleTextInk.IsHooked(graphic)
            || graphic.GetComponent<HotbarThemeMeshEffect>() != null;

        // #1882 (R4): one named stock element's role ink (StockRoleInk's table) as a one-shot tint that
        // keeps the element's live alpha, captured for the Default preset's restore like every tint. The
        // element is recorded first, so the palette-family walks never repaint its role ink Accent.
        private static void ApplyRole(Graphic graphic, StockRoleInk.Element element)
        {
            if (!RecoloringEnabled() || graphic == null)
                return;

            RecordNamedRole(graphic);
            ApplyGraphic(graphic, StockRoleInk.NamedInk(element, UiTheme.Palette));
        }

        // The registry the palette-family walks consult: a graphic recorded here keeps the ink it was given.
        private static void RecordNamedRole(Graphic graphic)
        {
            int id = graphic.GetInstanceID();
            if (NamedRoleGraphics.ContainsKey(id))
                return;

            SweepNamedRoles();
            NamedRoleGraphics[id] = graphic;
        }

        // The signal translator text's ink under the active theme (StockRoleInk.TrySignalTranslatorInk), a named role so the
        // palette-family walks never repaint it. With no ink the text gets its stock color back and its snapshot is dropped:
        // a switch away from Immersive under the Vanilla preset leaves nothing of ours, and under a tinting preset the next
        // write tints again from the same stock capture.
        private static void ApplySignalTranslatorInk(HUDManager hud)
        {
            TMP_Text text = hud != null ? hud.signalTranslatorText : null;
            if (text == null)
                return;

            HudTheme active = HudThemePackages.Active?.Theme ?? HudTheme.Vanilla;
            if (StockRoleInk.TrySignalTranslatorInk(RecoloringEnabled(), active, UiTheme.Palette, out Color ink))
            {
                RecordNamedRole(text);
                ApplyText(text, ink);
                return;
            }

            int id = text.GetInstanceID();
            NamedRoleGraphics.Remove(id);
            if (OriginalGraphicColors.TryGet(id, text, out GraphicColorState state))
            {
                text.color = state.Stock;
                OriginalGraphicColors.Remove(id);
            }
        }

        // A switch between Vanilla and Immersive moves the effective preset only under a tinting Color preset and never
        // moves the followed theme, so under the Vanilla preset it reaches this type only here.
        private static void OnThemePackagesChanged() => ApplySignalTranslatorInk(HUDManager.Instance);

        private static void SweepNamedRoles()
        {
            GoneNamedRoleIds.Clear();
            foreach (KeyValuePair<int, Graphic> entry in NamedRoleGraphics)
            {
                if (entry.Value == null)
                    GoneNamedRoleIds.Add(entry.Key);
            }

            for (int i = 0; i < GoneNamedRoleIds.Count; i++)
                NamedRoleGraphics.Remove(GoneNamedRoleIds[i]);
            GoneNamedRoleIds.Clear();
        }

        // #1882 (R4): the color the family and panel walks judge a graphic by: its stock snapshot while it
        // still shows this type's last tint, else its live color (StockRoleInk.WalkColor).
        private static Color WalkColorOf(Graphic graphic) =>
            OriginalGraphicColors.WalkColor(graphic.GetInstanceID(), graphic, graphic.color);

        private static bool IsHotbarItemArtwork(Graphic graphic)
        {
            HUDManager hud = HUDManager.Instance;
            return (object)hud != null
                && HotbarThemeTargets.IsItemArtwork<Graphic>(graphic, hud.itemSlotIcons, hud.itemOnlySlotIcon);
        }

        private static void ApplyOutline(Outline outline, Color color)
        {
            if (outline == null || GameplayHudHost.OwnsTransform(outline.transform) || IsEladsHudTransform(outline.transform))
                return;
            // #1523 (D6): nor the outline drawn around item artwork.
            if (IsHotbarItemArtwork(outline.GetComponent<Graphic>()))
                return;
            // #1523 (D2): nor anything the hotbar renderer draws; it paints its own subtree.
            if (HotbarRenderer.OwnsTransform(outline.transform))
                return;
            // #1523 (S4): nor the notification cards; they paint their own texts and a theme their chrome.
            if (NotificationRenderer.OwnsTransform(outline.transform))
                return;
            if (ClockRenderer.ProtectsStockTransform(outline.transform))
                return;
            // #1882 C2: nor an outline on a stock part a loaded mod draws.
            if (IsForeignStockPart(outline.transform))
                return;
            // #1523 (H3): nor a round-end page while a theme draws it.
            if (RoundEndThemeCoverage.Protects(outline.transform))
                return;
            // #1523 (H5): nor an outline on the Upgrades surfaces while a theme draws them.
            if (UpgradesThemeCoverage.ThemeOwnsTransform(outline.transform))
                return;

            int id = outline.GetInstanceID();
            if (!OriginalOutlineColors.TryGetValue(id, out OutlineColorState existing)
                || existing.Outline != outline)
            {
                OriginalOutlineColors[id] = new OutlineColorState
                {
                    Outline = outline,
                    Color = outline.effectColor
                };
            }

            color.a = outline.effectColor.a;
            if (outline.effectColor != color)
                outline.effectColor = color;
        }

        private static void ApplyLineRenderer(LineRenderer line, Color color)
        {
            if (line == null || GameplayHudHost.OwnsTransform(line.transform))
                return;

            int id = line.GetInstanceID();
            if (!OriginalLineRendererColors.TryGetValue(id, out LineRendererColorState existing)
                || existing.Renderer != line)
            {
                OriginalLineRendererColors[id] = new LineRendererColorState
                {
                    Renderer = line,
                    StartColor = line.startColor,
                    EndColor = line.endColor
                };
            }

            Color start = color;
            start.a = line.startColor.a;
            Color end = color;
            end.a = line.endColor.a;
            line.startColor = start;
            line.endColor = end;
        }

        // The panel rule judges by the walk color (WalkColorOf), so a graphic still showing an earlier
        // preset's tint is judged by its stock color.
        private static bool IsLikelyPanelGraphic(Graphic graphic, Color judged)
        {
            if (graphic == null || judged.a <= 0.04f || graphic is TMP_Text)
                return false;
            if (IsFullscreenOverlayGraphic(graphic))
                return false;

            string name = graphic.name;
            if (!string.IsNullOrEmpty(name)
                && (name.Contains("Panel")
                    || name.Contains("Background")
                    || name.Contains("Back")
                    || name.Contains("BG")
                    || name.Contains("Overlay")
                    || name.Contains("Scrim")
                    || name.Contains("Box")))
            {
                return true;
            }

            RectTransform rect = graphic.rectTransform;
            if (rect == null)
                return false;

            Rect r = rect.rect;
            if (r.width < 180f || r.height < 70f)
                return false;

            return StockRoleInk.IsPanelInk(judged);
        }

        private static bool IsFullscreenOverlayGraphic(Graphic graphic)
        {
            if (graphic == null || graphic is TMP_Text)
                return false;

            RectTransform rect = graphic.rectTransform;
            if (rect == null)
                return false;

            if (HasFullscreenOverlayPathToken(graphic.transform))
                return true;

            Rect r = rect.rect;
            float width = Mathf.Abs(r.width);
            float height = Mathf.Abs(r.height);
            if (Screen.width > 0 && Screen.height > 0
                && width >= Screen.width * 0.65f
                && height >= Screen.height * 0.65f)
            {
                return true;
            }

            Vector2 min = rect.anchorMin;
            Vector2 max = rect.anchorMax;
            bool fillsParent = min.x <= 0.02f && min.y <= 0.02f && max.x >= 0.98f && max.y >= 0.98f;
            if (!fillsParent)
                return false;

            string name = graphic.name;
            return name.IndexOf("Overlay", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Fade", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Vignette", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Screen", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetTransformPath(Transform transform)
        {
            if (transform == null)
                return string.Empty;

            var parts = new List<string>();
            for (Transform current = transform; current != null; current = current.parent)
                parts.Add(current.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static bool HasFullscreenOverlayPathToken(Transform transform)
        {
            if (transform == null)
                return false;

            int id = transform.GetInstanceID();
            if (OverlayPathCache.TryGetValue(id, out bool cached))
                return cached;

            string path = GetTransformPath(transform);
            bool result = path.IndexOf("allPlayersDeadOverlay", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("Fade", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("Vignette", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("ScreenTexture", StringComparison.OrdinalIgnoreCase) >= 0;

            if (OverlayPathCache.Count >= PathCacheLimit)
                OverlayPathCache.Clear();
            OverlayPathCache[id] = result;
            return result;
        }

        private static bool IsEladsHudTransform(Transform transform)
        {
            if (transform == null)
                return false;

            int id = transform.GetInstanceID();
            if (EladsPathCache.TryGetValue(id, out bool cached))
                return cached;

            string path = GetTransformPath(transform);
            bool result = path.IndexOf("Elad", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("CustomHUD", StringComparison.OrdinalIgnoreCase) >= 0;

            if (EladsPathCache.Count >= PathCacheLimit)
                EladsPathCache.Clear();
            EladsPathCache[id] = result;
            return result;
        }

        // #1882 C2: whether target belongs to a stock part a loaded mod draws (HudKnownOwnerRegistration.StockPartRules),
        // so no preset pass captures, tints or inks it and the Default preset's restore has nothing to undo there.
        // Without one of those mods this is a cached bool read.
        private static bool IsForeignStockPart(Transform target)
        {
            if (target == null || !HudKnownOwnerRegistration.AnyStockPartForeign)
                return false;

            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return false;

            int id = target.GetInstanceID();
            if (ForeignPartCache.TryGetValue(id, out bool cached))
                return cached;

            bool result = BelongsToForeignPart(target, hud);
            if (ForeignPartCache.Count >= PathCacheLimit)
                ForeignPartCache.Clear();
            ForeignPartCache[id] = result;
            return result;
        }

        private static bool BelongsToForeignPart(Transform target, HUDManager hud)
        {
            if (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Chat)
                && (IsUnder(target, hud.Chat != null ? hud.Chat.canvasGroup : null) || IsUnder(target, hud.chatText)
                    || IsUnder(target, hud.typingIndicator) || IsUnder(target, hud.chatTextField)))
                return true;
            if (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight) && IsUnder(target, hud.weightCounter))
                return true;

            Transform corner = TopLeftCornerOf(hud);
            if (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.SprintMeter)
                && (IsUnder(target, SprintMeterOf(corner)) || IsUnder(target, FindGraphic(corner, "SprintMeter"))))
                return true;
            if (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.SelfRed)
                && (IsUnder(target, hud.selfRedCanvasGroup) || IsUnder(target, FindGraphic(corner, "SelfRed"))))
                return true;
            return (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.InsanityMeter)
                    && HasAncestorNamed(target, "InsanityMeter"))
                || (HudKnownOwnerRegistration.IsStockPartForeign(StockPart.OxygenMeter)
                    && HasAncestorNamed(target, "OxygenMeter"));
        }

        private static bool IsUnder(Transform target, Component root) =>
            root != null && target.IsChildOf(root.transform);

        // The meters InsanityDisplay and Oxygen clone from the sprint meter carry their own names.
        private static bool HasAncestorNamed(Transform target, string name)
        {
            for (Transform current = target; current != null; current = current.parent)
            {
                if (current.name.StartsWith(name, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class VanillaUiThemeHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            VanillaUiThemePolish.ApplyNow(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.FillEndGameStats))]
    internal static class VanillaUiThemePerformanceReportPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            VanillaUiThemePolish.ApplyPerformanceReportNow(__instance);
        }
    }
}
