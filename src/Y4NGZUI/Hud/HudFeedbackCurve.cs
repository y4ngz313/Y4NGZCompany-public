using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>What a pulse does to the graphic's color (see <see cref="HudFeedbackCurve.ColorStep"/>).</summary>
    internal enum PulseColorStep
    {
        None,
        Write,
        RetireToBase,
    }

    /// <summary>
    /// #1614 (S5): the numbers and curves behind the pickup and scan feedback, engine-free (Color and Vector3
    /// values only) so GlobalUiToggleRegression runs them for real. The drivers in <see cref="HudFeedback"/>
    /// only read the clock, the config and the stock objects, and write what these return.
    /// </summary>
    internal static class HudFeedbackCurve
    {
        /// <summary>Unscaled seconds between two weight-counter pulses.</summary>
        internal const float WeightCooldown = 0.18f;
        internal const float WeightBump = 0.08f;
        internal const float WeightDuration = 0.22f;

        /// <summary>A scrap worth this much or more gets the larger pulse and the accent flash.</summary>
        internal const int HighValueScrap = 80;
        internal const float HighValueBump = 0.10f;
        internal const float LowValueBump = 0.06f;
        internal const float ScrapValueDuration = 0.26f;
        /// <summary>The box container pulses this fraction of the value text's bump.</summary>
        internal const float ContainerBumpFactor = 0.45f;
        internal const float ContainerDuration = 0.24f;

        /// <summary>Unscaled seconds a scan marker takes to fade in.</summary>
        internal const float ScanFadeDuration = 0.18f;

        /// <summary>How far the color moves toward the flash color at the peak of a pulse.</summary>
        internal const float FlashStrength = 0.35f;

        /// <summary>True once a weight pulse may start again; <paramref name="last"/> is the previous start.</summary>
        internal static bool CooldownElapsed(float now, float last) => now - last >= WeightCooldown;

        /// <summary>
        /// #1882 C2 (B8): whether a pulse may write the flash into <c>Graphic.color</c>: the theme allows color
        /// flashes and the text does not carry our vertex ink. An inked text (the weight counter under a tint
        /// preset) draws the Animator's colors through the ink, so a write there shows as a brief off-role flash
        /// whenever the Animator skips a frame; the scale pulse stays either way.
        /// </summary>
        internal static bool WritesFlashColor(bool themeAllowsFlash, bool carriesVertexInk) =>
            themeAllowsFlash && !carriesVertexInk;

        /// <summary>
        /// #1882 C2 (B8): what a pulse does to <c>Graphic.color</c>. Nothing at all on a text that carries our vertex ink
        /// (<see cref="PulseColorStep.None"/>, not even putting a flash back): the ink's attach takes a flash off before the
        /// text counts as hooked (<see cref="StockRoleInk.HookAfterFlashRetire{TText,TInk}"/>), so ink and a color write
        /// never meet. Otherwise <see cref="PulseColorStep.Write"/> where <see cref="WritesFlashColor"/> admits it; where
        /// the theme withdrew color flashes, a pulse holding a written flash (<paramref name="colorWritten"/>) takes it off
        /// once with <see cref="PulseColorStep.RetireToBase"/> (<see cref="HudPulseState.RetireColor"/>), and one holding
        /// none gets <see cref="PulseColorStep.None"/>. The ink's attach asks with <paramref name="themeAllowsFlash"/>
        /// false: the ink about to come withdraws the flash as such a theme does.
        /// </summary>
        internal static PulseColorStep ColorStep(bool themeAllowsFlash, bool carriesVertexInk, bool colorWritten) =>
            carriesVertexInk ? PulseColorStep.None
            : themeAllowsFlash ? PulseColorStep.Write
            : colorWritten ? PulseColorStep.RetireToBase
            : PulseColorStep.None;

        internal static float Progress(float elapsed, float duration) =>
            duration <= 0f ? 1f : Math.Min(Math.Max(elapsed / duration, 0f), 1f);

        /// <summary>0 at both ends of a pulse, 1 at its middle.</summary>
        internal static float Wave(float progress) => MathF.Sin(MathF.PI * progress);

        internal static float ScrapBump(int scrapValue) =>
            scrapValue >= HighValueScrap ? HighValueBump : LowValueBump;

        /// <summary>The flash color for a scrap of this value: accent from the threshold up, white below it.</summary>
        internal static Color ScrapFlash(int scrapValue, Color accent, Color white) =>
            scrapValue >= HighValueScrap ? accent : white;

        /// <summary>
        /// The scan marker's alpha <paramref name="elapsed"/> seconds after it appeared: SmoothStep from 0 to the
        /// marker's own <paramref name="baseAlpha"/> over <see cref="ScanFadeDuration"/>; always the base while the
        /// feedback is off, so the vanilla look is never changed.
        /// </summary>
        internal static float ScanAlpha(bool enabled, float elapsed, float baseAlpha)
        {
            if (!enabled)
                return baseAlpha;
            float t = Progress(elapsed, ScanFadeDuration);
            return baseAlpha * (t * t * (3f - 2f * t));
        }

        /// <summary>
        /// Whether a <c>DisplayNewScrapFound</c> call wrote a box: vanilla advances <c>nextBoxIndex</c> only when it
        /// does, and returns early (nothing queued, or no prefab to show) with it unchanged.
        /// </summary>
        internal static bool ScrapBoxWritten(int nextBoxIndexBefore, int nextBoxIndexAfter) =>
            nextBoxIndexBefore != nextBoxIndexAfter;

        internal static Color LerpColor(Color from, Color to, float t) => new Color(
            from.r + (to.r - from.r) * t,
            from.g + (to.g - from.g) * t,
            from.b + (to.b - from.b) * t,
            from.a + (to.a - from.a) * t);
    }

    /// <summary>
    /// One scan marker's fade lifecycle, engine-free. The marker's group is zeroed when a fade starts, so every way a
    /// fade can end (it finishes, the marker is deactivated, the feature turns off, teardown) must put the captured
    /// base alpha back: a marker never keeps a fade alpha. Each method returns true when <c>alpha</c> is to be written.
    /// </summary>
    internal struct ScanFadeState
    {
        private float _start;

        internal bool Fading { get; private set; }

        /// <summary>The marker was activated: a fade starts at alpha 0, or a fade still marked in flight is undone.</summary>
        internal bool Enable(bool mayFade, float now, float baseAlpha, out float alpha)
        {
            _start = now;
            if (mayFade)
            {
                Fading = true;
                alpha = 0f;
                return true;
            }

            return End(baseAlpha, out alpha);
        }

        /// <summary>The frame's fade value while fading; ends on the base (feature off, or the duration over).</summary>
        internal bool Tick(bool mayFade, float now, float baseAlpha, out float alpha)
        {
            if (!Fading)
            {
                alpha = baseAlpha;
                return false;
            }

            float elapsed = now - _start;
            alpha = HudFeedbackCurve.ScanAlpha(mayFade, elapsed, baseAlpha);
            if (!mayFade || elapsed >= HudFeedbackCurve.ScanFadeDuration)
                Fading = false;
            return true;
        }

        /// <summary>The marker was deactivated, or teardown: a fade in flight lands on the base.</summary>
        internal bool End(float baseAlpha, out float alpha)
        {
            alpha = baseAlpha;
            if (!Fading)
                return false;
            Fading = false;
            return true;
        }
    }

    /// <summary>
    /// One scale-and-color pulse on one stock object, on unscaled time. The base is what the object had when
    /// the pulse began; if another writer then changes the scale or the color (the preset recolor, an
    /// animator), that value becomes the base and is what the pulse ends on. A pulse restarted while running
    /// keeps its base, so back-to-back pickups never inflate it. A flash the driver may no longer write comes
    /// off to that same base (<see cref="RetireColor"/>), never to an earlier pulse's.
    /// </summary>
    internal struct HudPulseState
    {
        private Vector3 _baseScale;
        private Color _baseColor;
        private Vector3 _lastScale;
        private Color _lastColor;
        private Color _flash;
        private float _bump;
        private float _duration;
        private float _start;
        private bool _active;

        internal bool Active => _active;

        /// <summary>Starts (or restarts) a pulse over the object's current scale and color.</summary>
        internal void Begin(Vector3 scale, Color color, float bump, float duration, Color flash, float now)
        {
            if (_active)
                Adopt(scale, color);
            else
            {
                _baseScale = _lastScale = scale;
                _baseColor = _lastColor = color;
            }

            _bump = bump;
            _duration = duration;
            _flash = flash;
            _start = now;
            _active = true;
        }

        /// <summary>
        /// The scale and color to write at <paramref name="now"/> given what the object holds now. True while the
        /// pulse runs; false once it has ended, with the base returned exactly.
        /// </summary>
        internal bool Step(Vector3 scale, Color color, float now, out Vector3 outScale, out Color outColor)
        {
            if (!_active)
            {
                outScale = scale;
                outColor = color;
                return false;
            }

            Adopt(scale, color);
            float t = HudFeedbackCurve.Progress(now - _start, _duration);
            if (t >= 1f)
            {
                _active = false;
                outScale = _lastScale = _baseScale;
                outColor = _lastColor = _baseColor;
                return false;
            }

            float wave = HudFeedbackCurve.Wave(t);
            outScale = _lastScale = _baseScale * (1f + wave * _bump);
            outColor = _lastColor = HudFeedbackCurve.LerpColor(_baseColor, _flash, wave * HudFeedbackCurve.FlashStrength);
            return true;
        }

        /// <summary>Ends a running pulse at once and returns the base to write back. False when none ran.</summary>
        internal bool Cancel(Vector3 scale, Color color, out Vector3 outScale, out Color outColor)
        {
            if (!_active)
            {
                outScale = scale;
                outColor = color;
                return false;
            }

            Adopt(scale, color);
            _active = false;
            outScale = _lastScale = _baseScale;
            outColor = _lastColor = _baseColor;
            return true;
        }

        /// <summary>
        /// #1882 C2 (B8): takes the flash off the color now, for a flash the theme or an ink about to be hooked no longer
        /// admits, and lets the scale pulse run on. <paramref name="color"/> is what the object holds now: the flash this
        /// pulse last wrote, unless another writer (the weight text's Animator) replaced it since, and that color then
        /// becomes the base. <paramref name="outColor"/> is the base: what the object would hold now without the flash,
        /// taken when this pulse began and following every other write since, never an earlier pulse's. True when it is
        /// to be written; false when the object already holds it (another writer's color, or a flash still on its base).
        /// </summary>
        internal bool RetireColor(Color color, out Color outColor)
        {
            Adopt(_lastScale, color);
            _lastColor = _baseColor;
            outColor = _baseColor;
            return color != _baseColor;
        }

        private void Adopt(Vector3 scale, Color color)
        {
            if (scale != _lastScale)
                _baseScale = _lastScale = scale;
            if (color != _lastColor)
                _baseColor = _lastColor = color;
        }
    }
}
