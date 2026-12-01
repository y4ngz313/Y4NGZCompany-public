using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>What <c>DisplayNewScrapFound</c>'s prefix captures for its postfix.</summary>
    internal readonly struct ScrapPopupState
    {
        internal ScrapPopupState(int value, int nextBoxIndex)
        {
            Value = value;
            NextBoxIndex = nextBoxIndex;
        }

        /// <summary>The first queued item's scrap value; negative when nothing was queued.</summary>
        internal int Value { get; }

        internal int NextBoxIndex { get; }
    }

    /// <summary>
    /// #1614 (S5): the vanilla-HUD feedback that used to live in Upgrades, now Y4NGZUI's own and behind
    /// <c>[Elements] Pickup And Scan Feedback</c>: the weight counter and the new-scrap box pulse on a pickup, and
    /// each stock scan marker fades in when it appears. The numbers and curves are <see cref="HudFeedbackCurve"/>
    /// and <see cref="HudPulseState"/>; this class owns the stock objects, the drivers and the cleanup.
    ///
    /// <para><b>Under a themed HUD.</b> The theme draws the vitals and the scrap cards, and the stock vitals are
    /// then hidden, so the weight counter's pulse is invisible and the vitals prefab's own weight readout is
    /// not pulsed (a pulse there is not a clean text or rect to write).
    /// The scrap frame a theme draws follows the stock container's world rect, so the container's scale pulse
    /// carries to it. The scan fade runs only on the stock markers while the stock scan is what is on screen: not
    /// while Y4NGZUI's scan renderer conceals them (it draws its own label, and a CanvasGroup write under the
    /// concealing Canvas would be invisible), and not while a third-party scan mod owns the surface.</para>
    /// </summary>
    internal static class HudFeedback
    {
        private static readonly List<HudPulseDriver> PulseDrivers = new List<HudPulseDriver>(4);
        private static float _lastWeightPulse = -999f;

        // The scanElements array the fade drivers were attached for, and the element each slot's driver sits on.
        private static RectTransform[] _fadeArray;
        private static RectTransform[] _fadeAttached = new RectTransform[0];

        // Default is also effective under custom themes; only Vanilla opts stock objects out of color writes.
        // #1882 C2: so does LethalHUD's preset tint off, which leaves the Vanilla theme as on the Vanilla preset.
        internal static bool MayFlashColor =>
            UiThemeState.CurrentHudTheme != HudTheme.Vanilla
            || (UiTheme.CurrentPreset != HudColorPreset.Default && !HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud);

        internal static void PulseWeightCounter(HUDManager hud)
        {
            // #1882 C2: a loaded mod that draws the weight counter keeps it: no scale and no flash.
            if (!HudFeedbackSettings.Enabled || hud == null || hud.weightCounter == null
                || HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight))
                return;

            float now = Time.unscaledTime;
            if (!HudFeedbackCurve.CooldownElapsed(now, _lastWeightPulse))
                return;

            _lastWeightPulse = now;
            HudPulseDriver.Play(hud.weightCounter.gameObject, HudFeedbackCurve.WeightBump,
                HudFeedbackCurve.WeightDuration, UiTheme.Accent);
        }

        /// <param name="state">The popup's scrap value and vanilla's <c>nextBoxIndex</c>, both read before the call.</param>
        /// <param name="nextBoxIndexAfter">Vanilla's <c>nextBoxIndex</c> after the call.</param>
        /// <param name="bottomBoxIndex">Vanilla's <c>bottomBoxIndex</c> after the call: the box it wrote.</param>
        internal static void PulseScrapDisplay(HUDManager hud, ScrapPopupState state, int nextBoxIndexAfter, int bottomBoxIndex)
        {
            if (!HudFeedbackSettings.Enabled || hud == null || state.Value < 0 || hud.ScrapItemBoxes == null)
                return;

            // Vanilla can return early without writing a box; the previous box must not pulse then.
            if (!HudFeedbackCurve.ScrapBoxWritten(state.NextBoxIndex, nextBoxIndexAfter))
                return;

            if (bottomBoxIndex < 0 || bottomBoxIndex >= hud.ScrapItemBoxes.Length)
                return;

            ScrapItemHUDDisplay box = hud.ScrapItemBoxes[bottomBoxIndex];
            if (box == null)
                return;

            float bump = HudFeedbackCurve.ScrapBump(state.Value);
            Color flash = HudFeedbackCurve.ScrapFlash(state.Value, UiTheme.Accent, UiTheme.White);
            if (box.valueText != null)
                HudPulseDriver.Play(box.valueText.gameObject, bump, HudFeedbackCurve.ScrapValueDuration, flash);
            if (box.UIContainer != null)
                HudPulseDriver.Play(box.UIContainer.gameObject, bump * HudFeedbackCurve.ContainerBumpFactor,
                    HudFeedbackCurve.ContainerDuration, flash);
        }

        /// <summary>
        /// Puts a fade driver on every pooled scan element. Re-attaches when the <c>scanElements</c> array is
        /// replaced (new reference or length) or an element in it is replaced, and allocates only then.
        /// </summary>
        internal static void EnsureScanFadeDrivers(HUDManager hud)
        {
            if (!HudFeedbackSettings.Enabled || hud == null)
                return;

            RectTransform[] elements = hud.scanElements;
            if (elements == null)
                return;

            if (!ReferenceEquals(elements, _fadeArray) || elements.Length != _fadeAttached.Length)
            {
                _fadeArray = elements;
                _fadeAttached = new RectTransform[elements.Length];
            }

            for (int i = 0; i < elements.Length; i++)
            {
                RectTransform element = elements[i];
                if (element == null)
                {
                    _fadeAttached[i] = null;
                    continue;
                }

                if (ReferenceEquals(_fadeAttached[i], element))
                    continue;

                if (element.GetComponent<ScanNodeFadeDriver>() == null)
                    ScanNodeFadeDriver.Attach(element.gameObject);
                _fadeAttached[i] = element;
            }
        }

        internal static void Register(HudPulseDriver driver)
        {
            if (PulseDrivers.Count == 0)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                UiThemeState.SkinChanged += OnSkinChanged;
            }
            PulseDrivers.Add(driver);
        }

        private static void OnThemeChanged(HudColorPreset preset) => RestoreColorFlashes();

        // A custom theme -> Vanilla switch can keep the effective preset at Default, with no preset event.
        private static void OnSkinChanged(HudTheme theme) => RestoreColorFlashes();

        // #1882 C2 (B8): runs on every theme event; a driver retires only a flash the current theme now withdraws. An
        // ink takes the flash off in its own hook (RetireFlashBeforeInk), whichever of the two handlers runs first.
        private static void RestoreColorFlashes()
        {
            for (int i = 0; i < PulseDrivers.Count; i++)
            {
                HudPulseDriver driver = PulseDrivers[i];
                if (driver != null)
                    driver.RetireColorIfBlocked();
            }
        }

        /// <summary>
        /// #1882 C2 (B8): <c>StockRoleTextInk.Hook</c> calls this before <paramref name="graphic"/> counts as hooked
        /// (<see cref="StockRoleInk.HookAfterFlashRetire{TText,TInk}"/>): a pulse holding a flash on it takes it off while
        /// the write is still admitted, so no flash is left under the ink and nothing writes the text's color once it is
        /// hooked. A walk over the few drivers, at hook time only.
        /// </summary>
        internal static void RetireFlashBeforeInk(Graphic graphic)
        {
            for (int i = 0; i < PulseDrivers.Count; i++)
            {
                HudPulseDriver driver = PulseDrivers[i];
                if (driver != null)
                    driver.RetireFlashBeforeInk(graphic);
            }
        }

        /// <summary>
        /// Teardown: every running pulse lands on its base, every driver is destroyed and a scan marker the fade
        /// had zeroed goes back to full alpha.
        /// </summary>
        internal static void Shutdown()
        {
            UiTheme.ThemeChanged -= OnThemeChanged;
            UiThemeState.SkinChanged -= OnSkinChanged;
            for (int i = 0; i < PulseDrivers.Count; i++)
            {
                HudPulseDriver driver = PulseDrivers[i];
                if (driver == null)
                    continue;
                driver.Stop();
                Object.Destroy(driver);
            }

            PulseDrivers.Clear();
            for (int i = 0; i < _fadeAttached.Length; i++)
            {
                RectTransform element = _fadeAttached[i];
                if (element == null)
                    continue;
                ScanNodeFadeDriver driver = element.GetComponent<ScanNodeFadeDriver>();
                if (driver == null)
                    continue;
                driver.Stop();
                Object.Destroy(driver);
            }

            _fadeArray = null;
            _fadeAttached = new RectTransform[0];
            _lastWeightPulse = -999f;
        }
    }

    /// <summary>
    /// Pulses one stock object's scale and color (see <see cref="HudPulseState"/>), on unscaled time. One per
    /// target, added on its first pulse; it idles disabled between pulses.
    /// </summary>
    internal sealed class HudPulseDriver : MonoBehaviour
    {
        // #1882 C2: true only inside Play's AddComponent (the ScanStockConcealer pattern), so Awake can tell an
        // original from an Instantiate copy another mod made of a pulsed object (GeneralImprovements' weight-counter
        // clone, the scrap box's copies).
        private static bool _attaching;

        // Private and not serialized on purpose: false on every copy (StockInkCopyGuard).
        private bool _original;
        private RectTransform _rect;
        private Graphic _graphic;
        // True while Graphic.color holds a flash this pulse wrote: the state's last color, so its retire can tell it
        // from another writer's.
        private bool _colorWritten;
        private HudPulseState _state;

        internal static void Play(GameObject target, float scaleBump, float duration, Color flashColor)
        {
            if (target == null)
                return;

            HudPulseDriver driver = target.GetComponent<HudPulseDriver>();
            if (driver == null)
            {
                _attaching = true;
                try
                {
                    driver = target.AddComponent<HudPulseDriver>();
                }
                finally
                {
                    _attaching = false;
                }

                driver._original = true;
                HudFeedback.Register(driver);
            }

            driver.Restart(scaleBump, duration, flashColor);
        }

        // A copy changed nothing, so it restores nothing: it only removes itself. Until then (an inactive clone
        // whose Awake has not run) every entry point below does nothing.
        private void Awake()
        {
            if (!Acts)
                Destroy(this);
        }

        private bool Acts => StockInkCopyGuard.Acts(_attaching, _original);

        private void Resolve()
        {
            // Awake has not run on a target that was inactive when the driver was added.
            if (_rect == null)
                _rect = GetComponent<RectTransform>();
            if (_graphic == null)
                _graphic = GetComponent<Graphic>();
        }

        private void Restart(float scaleBump, float duration, Color flashColor)
        {
            if (!Acts)
                return;

            Resolve();
            _state.Begin(Scale, Color, scaleBump, duration, flashColor, Time.unscaledTime);
            enabled = true;
        }

        /// <summary>Ends a running pulse on its base; used by teardown and when the feedback is turned off.</summary>
        internal void Stop()
        {
            if (!Acts)
                return;

            Resolve();
            // #1882 C2 (B8): a flash the theme or an ink blocks comes off first; Cancel then adopts what that left.
            RetireFlash(HudFeedback.MayFlashColor);
            if (_state.Cancel(Scale, Color, out Vector3 scale, out Color color))
                Write(scale, color);
            enabled = false;
        }

        /// <summary>
        /// The theme event's path: a written flash the theme no longer admits comes off now, so it does not wait for
        /// the pulse's next frame. Cheap: a bool test and, for a driver holding a flash, one hook lookup.
        /// </summary>
        internal void RetireColorIfBlocked()
        {
            if (Acts)
                RetireFlash(HudFeedback.MayFlashColor);
        }

        /// <summary>
        /// #1882 C2 (B8): the ink's hook, before <paramref name="graphic"/> counts as hooked: this pulse's flash on it
        /// comes off now, as when the theme withdraws color flashes, while the write is still admitted.
        /// </summary>
        internal void RetireFlashBeforeInk(Graphic graphic)
        {
            if (Acts && ReferenceEquals(_graphic, graphic))
                RetireFlash(false);
        }

        // #1882 C2 (B8): a written flash HudFeedbackCurve.ColorStep no longer admits goes back to HudPulseState.RetireColor's
        // base: the color the graphic would hold now without it (this pulse's base, following every Animator write since
        // it began), and nothing is written when another writer has already replaced it. A text that already carries the
        // ink is never written: the claim is dropped, and a flash an ink hooked without this retire would leave stays in
        // Graphic.color until the Animator's next write.
        private void RetireFlash(bool themeAllowsFlash)
        {
            if (!_colorWritten || _graphic == null)
                return;

            switch (HudFeedbackCurve.ColorStep(themeAllowsFlash, StockRoleTextInk.IsHooked(_graphic), true))
            {
                case PulseColorStep.RetireToBase:
                    _colorWritten = false;
                    if (_state.RetireColor(_graphic.color, out Color color))
                        _graphic.color = color;
                    break;
                case PulseColorStep.None:
                    _colorWritten = false;
                    break;
            }
        }

        private Vector3 Scale => _rect != null ? _rect.localScale : transform.localScale;

        // Without a Graphic there is no color to carry; white keeps the state's color half constant.
        private Color Color => _graphic != null ? _graphic.color : Color.white;

        private void Update()
        {
            if (!Acts)
                return;

            if (!_state.Active)
            {
                enabled = false;
                return;
            }

            if (!HudFeedbackSettings.Enabled)
            {
                Stop();
                return;
            }

            // #1882 C2 (B8): before the step reads the color, so it adopts what the retire left, never the flash.
            RetireFlash(HudFeedback.MayFlashColor);
            if (!_state.Step(Scale, Color, Time.unscaledTime, out Vector3 scale, out Color color))
                enabled = false;
            Write(scale, color);
        }

        private void Write(Vector3 scale, Color color)
        {
            if (_rect != null)
                _rect.localScale = scale;
            else
                transform.localScale = scale;
            if (_graphic == null)
                return;

            // #1882 C2 (B8): never the flash on a text that carries our vertex ink (the weight counter under a tint
            // preset); its color is the Animator's, and a frame it skips would show a brief amber on a light load. A
            // flash written before the ink came was taken off by the ink's hook, one the theme withdrew by RetireFlash.
            if (!HudFeedbackCurve.WritesFlashColor(HudFeedback.MayFlashColor, StockRoleTextInk.IsHooked(_graphic)))
                return;
            _graphic.color = color;
            _colorWritten = _state.Active;
        }
    }

    /// <summary>
    /// Fades one stock scan marker in each time vanilla activates it: alpha 0, then SmoothStep to the group's own
    /// alpha (captured at attach; 1 when the group was added here, or when it held no visible alpha then) over
    /// <see cref="HudFeedbackCurve.ScanFadeDuration"/> on unscaled time, then it stops writing. It starts no fade
    /// while the feedback is off, while Y4NGZUI's scan renderer conceals the stock markers, or while a third-party
    /// scan mod owns the surface (that mod fades its own); a fade those interrupt lands once on the captured base
    /// alpha on the next tick (or Stop) and then stops, so there are no fade writes while concealed.
    /// </summary>
    internal sealed class ScanNodeFadeDriver : MonoBehaviour
    {
        // #1882 C2: true only inside Attach's AddComponent (the ScanStockConcealer pattern): ScanTweaks clones
        // scanElements[0] with this driver on it, and a copy must neither fade nor leave a CanvasGroup behind.
        private static bool _attaching;

        // Private and not serialized on purpose: false on every copy (StockInkCopyGuard).
        private bool _original;
        private CanvasGroup _group;
        // The marker's own alpha, captured when this driver attached (1 for a group it had to add): the fade
        // ends on it and every restore returns to it, so the vanilla look is never brightened.
        private float _baseAlpha = 1f;
        private ScanFadeState _fade;

        internal static void Attach(GameObject element)
        {
            ScanNodeFadeDriver driver;
            _attaching = true;
            try
            {
                driver = element.AddComponent<ScanNodeFadeDriver>();
            }
            finally
            {
                _attaching = false;
            }

            driver._original = true;
        }

        private bool Acts => StockInkCopyGuard.Acts(_attaching, _original);

        // A copy changed nothing, so it restores nothing: it only removes itself, before it touches the group.
        private void Awake()
        {
            if (!Acts)
            {
                Destroy(this);
                return;
            }

            _group = GetComponent<CanvasGroup>();
            if (_group == null)
                _group = gameObject.AddComponent<CanvasGroup>();
            else if (_group.alpha > 0.001f)
                _baseAlpha = _group.alpha;
        }

        private void OnEnable()
        {
            if (Acts && _group != null && _fade.Enable(MayFade(), Time.unscaledTime, _baseAlpha, out float alpha))
                _group.alpha = alpha;
        }

        // Vanilla deactivates the marker when the scan ends; a fade cut short must not leave its alpha behind.
        private void OnDisable() => Stop();

        private void LateUpdate()
        {
            // The group is written in LateUpdate so an Animator on the marker cannot overwrite the frame's value.
            if (Acts && _group != null && _fade.Tick(MayFade(), Time.unscaledTime, _baseAlpha, out float alpha))
                _group.alpha = alpha;
        }

        /// <summary>Puts a fade in flight back to the marker's own alpha; used by deactivation and teardown.</summary>
        internal void Stop()
        {
            if (Acts && _group != null && _fade.End(_baseAlpha, out float alpha))
                _group.alpha = alpha;
        }

        private static bool MayFade()
        {
            // #1882 C2: StockScanTintGate.MayFade also steps aside for a mod that draws the markers (LethalHUD).
            if (!HudFeedbackSettings.Enabled || !StockScanTintGate.MayFade)
                return false;
            return !ScanStockConcealer.Conceals(HUDManager.Instance);
        }
    }

    [HarmonyPatch]
    internal static class HudFeedbackPatches
    {
        [HarmonyPatch(typeof(HUDManager), "UpdateWeightCounter")]
        [HarmonyPostfix]
        private static void UpdateWeightCounterPostfix(HUDManager __instance)
        {
            HudFeedback.PulseWeightCounter(__instance);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayNewScrapFound))]
        [HarmonyPrefix]
        private static void DisplayNewScrapFoundPrefix(HUDManager __instance, int ___nextBoxIndex, out ScrapPopupState __state)
        {
            // Vanilla takes the first queued item and advances nextBoxIndex inside the call, so both are read before it.
            List<GrabbableObject> queue = __instance != null ? __instance.itemsToBeDisplayed : null;
            GrabbableObject item = queue != null && queue.Count > 0 ? queue[0] : null;
            __state = new ScrapPopupState(item != null ? item.scrapValue : -1, ___nextBoxIndex);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayNewScrapFound))]
        [HarmonyPostfix]
        private static void DisplayNewScrapFoundPostfix(
            HUDManager __instance, ScrapPopupState __state, int ___nextBoxIndex, int ___bottomBoxIndex)
        {
            HudFeedback.PulseScrapDisplay(__instance, __state, ___nextBoxIndex, ___bottomBoxIndex);
        }

        // Default priority: the scan renderer's Last postfix reads the stock elements after this one.
        [HarmonyPatch(typeof(HUDManager), "UpdateScanNodes")]
        [HarmonyPostfix]
        private static void UpdateScanNodesPostfix(HUDManager __instance)
        {
            HudFeedback.EnsureScanFadeDrivers(__instance);
        }
    }
}
