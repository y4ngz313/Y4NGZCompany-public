using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    // Public only for the PerformanceReportApplicator hook Contracted installs (#660);
    // everything else on this type stays internal to Y4NGZUI.
    public sealed class VanillaUiThemePolish : MonoBehaviour
    {
        private static VanillaUiThemePolish _instance;
        private static bool _initialized;
        private static readonly Dictionary<int, GraphicColorState> OriginalGraphicColors = new Dictionary<int, GraphicColorState>();
        // Per-scan-element component lists, rebuilt on hierarchy change or after this lifetime.
        private const float ScanElementCacheLifetimeSeconds = 5f;
        private static readonly Dictionary<int, ScanElementComponents> ScanElementComponentCache =
            new Dictionary<int, ScanElementComponents>();
        private static readonly Dictionary<int, OutlineColorState> OriginalOutlineColors = new Dictionary<int, OutlineColorState>();
        private static readonly Dictionary<int, InputFieldColorState> OriginalInputFieldColors = new Dictionary<int, InputFieldColorState>();
        private static readonly Dictionary<int, LineRendererColorState> OriginalLineRendererColors = new Dictionary<int, LineRendererColorState>();
        // GetTransformPath allocates a list plus a joined string per call, and the
        // exclusion checks below run once or twice for every Graphic in a full HUD
        // walk (700+ ApplyGraphic calls per pass, profiled 2026-08-06). HUD elements
        // never reparent at runtime, so path-derived answers are cached per transform.
        private static readonly Dictionary<int, bool> EladsPathCache = new Dictionary<int, bool>();
        private static readonly Dictionary<int, bool> OverlayPathCache = new Dictionary<int, bool>();
        private const int PathCacheLimit = 4096;

        private sealed class GraphicColorState
        {
            internal Graphic Graphic;
            internal Color Color;
        }

        private sealed class OutlineColorState
        {
            internal Outline Outline;
            internal Color Color;
        }

        private sealed class InputFieldColorState
        {
            internal TMP_InputField Field;
            internal Color CaretColor;
            internal Color SelectionColor;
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
            // #1160: Contracted re-runs the report restyle from the retry that finally applies
            // its report. Installed beside the theme subscription so the seam's lifetime is this
            // type's; Contracted reads null and does nothing when Y4NGZUI is absent.
            Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle = ApplyPerformanceReportNow;
            OnThemeChanged(UiTheme.CurrentPreset);
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle = null;
                _initialized = false;
            }

            RestoreAllCapturedColors();
            DestroyInstance();
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            // #615 task 4.1: with the master switch off this listener takes the same branch it
            // takes for the Default preset - restore every captured color, refresh the hotbar
            // animators and drop the instance. It stays SUBSCRIBED, because the palette itself is
            // exempt from the switch and a later theme change must still find a well-defined
            // (fully restored) state here.
            if (!UiTheme.GlobalUiOverhaulEnabled || preset == HudColorPreset.Default)
            {
                RestoreAllCapturedColors();
                RefreshHotbarAnimators();
                DestroyInstance();
                return;
            }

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
                return;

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

            ApplyText(hud.tipsPanelHeader, UiTheme.Accent);
            ApplyText(hud.tipsPanelBody, UiTheme.BlueMode ? UiTheme.White : UiTheme.Dim);
            ApplyPanelRoot(hud.tipsPanelAnimator != null ? hud.tipsPanelAnimator.transform : null);
        }

        // UpdateScanNodes runs every frame while any scan ping is on screen; retinting
        // 13+ elements (4x GetComponentsInChildren each) per frame measured ~8ms/frame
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

        internal static void ApplyTerminalNow(Terminal terminal)
        {
            if (!RecoloringEnabled())
                return;

            ApplyTerminal(terminal);
        }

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
            // and nothing in the log able to say why. This is the only place the report restyle
            // runs, and it is reached only from the FillEndGameStats postfix and from Contracted's
            // one successful report apply - never from Update - so one Info line per pass adds no
            // per-frame work. The gate's two inputs are reported as data, not re-tested, so
            // RecoloringEnabled() remains the only place they are judged.
            HUDManager reportHud = hud != null ? hud : HUDManager.Instance;
            bool statsPanelFound = reportHud != null && reportHud.statsUIElements != null;
            UiPlugin.Log?.LogInfo(
                "[Y4NGZUI] Performance report restyle "
                + (recoloring && statsPanelFound ? "applied" : "skipped")
                + $": statsPanel={(statsPanelFound ? "found" : "missing")}"
                + $", overhaul={UiTheme.GlobalUiOverhaulEnabled}, preset={UiTheme.CurrentPreset}"
                + $", contractSeam={(reportApplicator != null ? "installed" : "absent")}.");
        }

        private void ApplyAllLiveUi()
        {
            ApplyHud(HUDManager.Instance);
            ApplyTerminal(UnityEngine.Object.FindObjectOfType<Terminal>());
            ApplyThemedCanvases();
        }

        // #615 task 4.1: the one choke point for every general-UI recolor this type performs -
        // the HUD sweep, the hotbar, the tips panel, the scan pings, the themed canvases and the
        // general terminal recolor. The master switch is ANDed in here rather than at each apply
        // entry point so a future apply site cannot be added past the gate by accident.
        // GlobalUiToggleRegression enumerates this type's apply-shaped members by pattern and
        // requires every one of them to consult this predicate, so adding one that does not is a
        // red suite rather than a silent leak.
        //
        // ApplyPerformanceReportNow is deliberately NOT covered by this: it calls
        // PerformanceReportThemeApplicator.Apply before consulting this predicate, because the
        // performance report is contract UI and is exempt from the master switch. It has always
        // run at HudColorPreset.Default too, for the same reason.
        private static bool RecoloringEnabled()
        {
            return UiTheme.GlobalUiOverhaulEnabled && UiTheme.CurrentPreset != HudColorPreset.Default;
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
            ApplyHotbar(hud);
            ApplyStatsUi(hud.statsUIElements);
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
                        budget.Restart();
                    }
                }
            }

            if (hud == null)
            {
                _heavyApplyRoutine = null;
                yield break;
            }

            Transform[] panelRoots =
            {
                hud.tipsPanelAnimator != null ? hud.tipsPanelAnimator.transform : null,
                hud.globalNotificationAnimator != null ? hud.globalNotificationAnimator.transform : null,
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
            Color dim = UiTheme.BlueMode ? UiTheme.White : UiTheme.Dim;

            ApplyText(hud.weightCounter, accent);
            ApplyText(hud.utilitySlotKeyText, dim);
            ApplyText(hud.batteryInventoryNumber, dim);
            ApplyText(hud.holdingTwoHandedItem, dim);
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
            ApplyText(hud.signalTranslatorText, accent);
            ApplyText(hud.deviceChangeText, accent);
            ApplyText(hud.statusEffectText, accent);
            ApplyText(hud.moneyRewardsTotalText, accent);
            ApplyText(hud.moneyRewardsListText, dim);
            ApplyText(hud.tipsPanelHeader, accent);
            ApplyText(hud.tipsPanelBody, dim);
            ApplyText(hud.globalNotificationText, accent);
            ApplyText(hud.dialogeBoxHeaderText, accent);
            ApplyText(hud.dialogeBoxText, dim);
            ApplyText(hud.advertTopText, accent);
            ApplyText(hud.advertBottomText, dim);
            ApplyText(hud.spectatingPlayerText, accent);
            ApplyText(hud.spectatorTipText, dim);
            ApplyText(hud.holdButtonToEndGameEarlyText, accent);
            ApplyText(hud.holdButtonToEndGameEarlyVotesText, dim);
            ApplyText(hud.clockNumber, accent);
            ApplyText(hud.playerLevelText, accent);
            ApplyText(hud.playerLevelXPCounter, dim);
            ApplyText(hud.newProfitQuotaText, accent);
            ApplyText(hud.reachedProfitQuotaBonusText, dim);
            ApplyText(hud.profitQuotaDaysLeftText, accent);
            ApplyText(hud.profitQuotaDaysLeftText2, dim);
            ApplyText(hud.EndOfRunStatsText, dim);
            ApplyText(hud.buildModeControlTip, accent);

            if (hud.controlTipLines == null)
                return;

            foreach (TextMeshProUGUI line in hud.controlTipLines)
                ApplyText(line, accent, singleLine: true);
        }

        private static void ApplyKnownGraphics(HUDManager hud)
        {
            Color accent = UiTheme.Accent;
            Color dim = UiTheme.Dim;

            ApplyGraphic(hud.batteryIcon, dim);
            ApplyGraphic(hud.batteryMeter, accent);
            ApplyGraphic(hud.PTTIcon, dim);
            ApplyGraphic(hud.holdInteractionFillAmount, accent);
            ApplyGraphic(hud.shipLeavingEarlyIcon, dim);
            ApplyGraphic(hud.holdButtonToEndGameEarlyMeter, accent);
            ApplyGraphic(hud.clockIcon, dim);
            ApplyGraphic(hud.playerLevelMeter, accent);

            if (hud.rewardsScrollbar != null)
                ApplyPanelRoot(hud.rewardsScrollbar.transform);
        }

        private void ApplyHotbar(HUDManager hud)
        {
            if (hud == null || hud.itemSlotIconFrames == null)
                return;

            for (int i = 0; i < hud.itemSlotIconFrames.Length; i++)
            {
                Graphic frame = hud.itemSlotIconFrames[i];
                HotbarThemeMeshEffect.Ensure(frame, i);
            }

            HotbarThemeMeshEffect.Ensure(hud.itemOnlySlotIconFrame, -1);
            HotbarThemeMeshEffect.Ensure(hud.itemOnlySlotIcon, -1);
        }

        private static void ApplyStatsUi(EndOfGameStatUIElements stats)
        {
            if (stats == null)
                return;

            Color accent = UiTheme.Accent;
            Color dim = UiTheme.BlueMode ? UiTheme.White : UiTheme.Dim;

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
            if (hud == null || hud.scanElements == null)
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

            Graphic[] graphics = components.Graphics;
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic != null && !(graphic is TMP_Text))
                    ApplyGraphic(graphic, accent);
            }

            TMP_Text[] texts = components.Texts;
            for (int i = 0; i < texts.Length; i++)
                ApplyText(texts[i], UiTheme.White, singleLine: true);

            Outline[] outlines = components.Outlines;
            for (int i = 0; i < outlines.Length; i++)
                ApplyOutline(outlines[i], accent);

            LineRenderer[] lines = components.Lines;
            for (int i = 0; i < lines.Length; i++)
                ApplyLineRenderer(lines[i], accent);
        }

        /// <summary>
        /// Scan elements are a fixed pool reused for the whole session, so their component sets are
        /// resolved once instead of four <c>GetComponentsInChildren</c> walks per element per pass.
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
                Texts = root.GetComponentsInChildren<TMP_Text>(true),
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
            internal TMP_Text[] Texts;
            internal Outline[] Outlines;
            internal LineRenderer[] Lines;
        }

        private static void ApplyPanelRoot(Transform root)
        {
            if (root == null)
                return;
            if (IsEladsHudTransform(root))
                return;

            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic == null)
                    continue;
                if (IsEladsHudTransform(graphic.transform))
                    continue;

                if (graphic is TMP_Text text)
                {
                    ApplyText(text, UiTheme.BlueMode ? UiTheme.White : UiTheme.Accent);
                    continue;
                }

                if (IsLikelyPanelGraphic(graphic))
                    ApplyGraphic(graphic, UiTheme.Panel);
                else if (IsThemeFamily(graphic.color))
                    ApplyGraphic(graphic, UiTheme.Accent);
            }

            foreach (Outline outline in root.GetComponentsInChildren<Outline>(true))
                ApplyOutline(outline, UiTheme.Accent);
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

            if (graphic is TMP_Text text)
            {
                if (IsThemeFamily(text.color))
                    ApplyText(text, UiTheme.Accent);
                return;
            }

            if (IsThemeFamily(graphic.color))
                ApplyGraphic(graphic, UiTheme.Accent);
        }

        private static void ApplyTerminal(Terminal terminal)
        {
            if (terminal == null)
                return;

            ApplyInputField(terminal.screenText);
            ApplyText(terminal.inputFieldText, UiTheme.Accent);
            ApplyText(terminal.topRightText, UiTheme.Dim);
        }

        private static void ApplyInputField(TMP_InputField field)
        {
            if (field == null)
                return;

            int id = field.GetInstanceID();
            if (!OriginalInputFieldColors.TryGetValue(id, out InputFieldColorState existing)
                || existing.Field != field)
            {
                OriginalInputFieldColors[id] = new InputFieldColorState
                {
                    Field = field,
                    CaretColor = field.caretColor,
                    SelectionColor = field.selectionColor
                };
            }

            ApplyText(field.textComponent, UiTheme.Accent);
            ApplyText(field.placeholder as TMP_Text, UiTheme.Dim);
            field.caretColor = UiTheme.BlueMode ? UiTheme.White : UiTheme.Accent;
            field.selectionColor = new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.35f);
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
                    || value.Contains("Terminal")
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
            foreach (GraphicColorState state in OriginalGraphicColors.Values)
            {
                if (state.Graphic != null)
                    state.Graphic.color = state.Color;
            }

            foreach (OutlineColorState state in OriginalOutlineColors.Values)
            {
                if (state.Outline != null)
                    state.Outline.effectColor = state.Color;
            }

            foreach (InputFieldColorState state in OriginalInputFieldColors.Values)
            {
                if (state.Field == null)
                    continue;

                state.Field.caretColor = state.CaretColor;
                state.Field.selectionColor = state.SelectionColor;
            }

            foreach (LineRendererColorState state in OriginalLineRendererColors.Values)
            {
                if (state.Renderer == null)
                    continue;

                state.Renderer.startColor = state.StartColor;
                state.Renderer.endColor = state.EndColor;
            }

            OriginalGraphicColors.Clear();
            OriginalOutlineColors.Clear();
            OriginalInputFieldColors.Clear();
            OriginalLineRendererColors.Clear();
            EladsPathCache.Clear();
            OverlayPathCache.Clear();
            ScanElementComponentCache.Clear();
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

        private static void ApplyText(TMP_Text text, Color color, bool singleLine = false)
        {
            if (text == null)
                return;
            if (IsEladsHudTransform(text.transform))
                return;

            ApplyGraphic(text, color);
        }

        private static void ApplyGraphic(Graphic graphic, Color color)
        {
            if (graphic == null)
                return;
            if (IsEladsHudTransform(graphic.transform))
                return;
            if (graphic.GetComponent<HotbarThemeMeshEffect>() != null)
                return;
            if (IsFullscreenOverlayGraphic(graphic))
                return;

            CaptureGraphic(graphic);
            Color current = graphic.color;
            color.a = current.a;
            if (current != color)
                graphic.color = color;
        }

        private static void CaptureGraphic(Graphic graphic)
        {
            int id = graphic.GetInstanceID();
            if (OriginalGraphicColors.TryGetValue(id, out GraphicColorState existing)
                && existing.Graphic == graphic)
            {
                return;
            }

            OriginalGraphicColors[id] = new GraphicColorState
            {
                Graphic = graphic,
                Color = graphic.color
            };
        }

        private static void ApplyOutline(Outline outline, Color color)
        {
            if (outline == null || IsEladsHudTransform(outline.transform))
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
            if (line == null)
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

        private static bool IsThemeFamily(Color color)
        {
            return IsBlueFamily(color)
                || IsOrangeFamily(color)
                || IsGreenFamily(color)
                || IsPurpleFamily(color)
                || IsRedFamily(color);
        }

        private static bool IsBlueFamily(Color color)
        {
            return color.a > 0.04f
                && color.b > 0.32f
                && color.b > color.r * 1.25f
                && color.b >= color.g * 0.85f;
        }

        private static bool IsOrangeFamily(Color color)
        {
            return color.a > 0.04f
                && color.r > 0.45f
                && color.g > 0.12f
                && color.g < 0.72f
                && color.b < 0.28f;
        }

        private static bool IsGreenFamily(Color color)
        {
            return color.a > 0.04f
                && color.g > 0.35f
                && color.g > color.r * 1.2f
                && color.g > color.b * 1.05f;
        }

        private static bool IsPurpleFamily(Color color)
        {
            return color.a > 0.04f
                && color.b > 0.24f
                && color.r > 0.08f
                && color.b > color.g * 1.35f;
        }

        private static bool IsRedFamily(Color color)
        {
            return color.a > 0.04f
                && color.r > 0.42f
                && color.g < 0.28f
                && color.b < 0.28f;
        }

        private static bool IsLikelyPanelGraphic(Graphic graphic)
        {
            if (graphic == null || graphic.color.a <= 0.04f || graphic is TMP_Text)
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

            Color color = graphic.color;
            float max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
            return max < 0.55f && max - min > 0.02f;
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

    [HarmonyPatch(typeof(HUDManager), "UpdateScanNodes")]
    internal static class VanillaUiThemeScanPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            VanillaUiThemePolish.ApplyScanNow(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayTip))]
    internal static class VanillaUiThemeDisplayTipPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            VanillaUiThemePolish.ApplyTipsNow(__instance);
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

    [HarmonyPatch(typeof(PlayerControllerB), "SwitchToItemSlot", new Type[] { typeof(int), typeof(GrabbableObject) })]
    internal static class VanillaUiThemeHotbarSlotPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            VanillaUiThemePolish.ApplyHotbarAfterSlotChange();
        }
    }

    [HarmonyPatch(typeof(Terminal), "Start")]
    internal static class VanillaUiThemeTerminalStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            VanillaUiThemePolish.ApplyTerminalNow(__instance);
        }
    }

    [HarmonyPatch(typeof(Terminal), nameof(Terminal.LoadNewNode))]
    internal static class VanillaUiThemeTerminalLoadNodePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Terminal __instance)
        {
            VanillaUiThemePolish.ApplyTerminalNow(__instance);
        }
    }
}
