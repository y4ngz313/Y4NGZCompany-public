using System;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>One color the vanilla scan wave draws with (#1523 S10), as <see cref="ScanWaveTint"/> reads and writes it.</summary>
    internal interface IScanWaveColor
    {
        /// <summary>False once the object behind the color is gone (a scene unload); a gone color is skipped.</summary>
        bool Alive { get; }

        /// <summary>#1523 (S11): the bloom strength HDRP scales by this color (<c>Bloom.intensity</c> for <c>Bloom.tint</c>); null for any other color.</summary>
        IScanWaveValue BloomIntensity { get; }

        /// <summary>#1523 (S11): the lens dirt strength the same bloom scales (<c>Bloom.dirtIntensity</c>); null when there is none.</summary>
        IScanWaveValue BloomDirt { get; }

        /// <summary>The live color.</summary>
        Color Read();

        /// <summary>Writes the live color.</summary>
        void Write(Color color);
    }

    /// <summary>One strength the vanilla scan wave's bloom draws with (#1523 S11), as <see cref="ScanWaveTint"/> reads and writes it.</summary>
    internal interface IScanWaveValue
    {
        /// <summary>False once the object behind the value is gone (a scene unload); a gone value is skipped.</summary>
        bool Alive { get; }

        /// <summary>The live value: after a write, what the parameter kept (HDRP clamps <c>Bloom.intensity</c> to 0..1).</summary>
        float Read();

        /// <summary>Writes the live value.</summary>
        void Write(float value);
    }

    /// <summary>
    /// Hairline and the Immersive frame draw no scan wave of their own. The wave is vanilla's (the <c>ScanSphere</c> decal mesh
    /// and its <c>ScanVolume</c> post-processing, played by vanilla's ping), retinted while a theme attachment draws the scan
    /// (<see cref="InkFor"/>): <see cref="HairlineInk"/> under the Scan prefab, <see cref="VisorInk"/> under the Immersive
    /// frame's model view; each color takes the ink's RGB and keeps its own alpha. No clip writes these colors (the wave's clip
    /// animates the sphere's scale, its renderer's enabled flag and the volume's weight), so the tint is written once per
    /// change and never per frame. A pale ink loses the gain HDRP gives a saturated bloom tint, so the tint's bloom intensity
    /// rises to match the original's peak channel and its lens dirt takes what the intensity's clamp leaves short. The
    /// originals are read once, at the first tint, and written back exactly by <see cref="Follow"/>(null) or
    /// <see cref="Retarget"/>; following the same ink again writes nothing, another ink is written over the same originals,
    /// and restoring twice or without a tint writes nothing. Engine-light, so ScanRendererRegression drives it with stub
    /// colors; <see cref="ScanWaveTargets"/> resolves the real ones.
    /// </summary>
    internal sealed class ScanWaveTint
    {
        private static readonly IScanWaveColor[] NoTargets = new IScanWaveColor[0];

        /// <summary>Hairline's ink: white.</summary>
        internal static readonly Color HairlineInk = Color.white;

        /// <summary>The Immersive frame's ink, the color its scan markers and labels draw in.</summary>
        internal static readonly Color VisorInk = ImmersiveStyle.Frame;

        private IScanWaveColor[] _targets = NoTargets;
        private Original[] _originals = new Original[0];
        private bool _tinted;
        private Color _ink;

        /// <summary>True while the targets carry an ink.</summary>
        internal bool Tinted => _tinted;

        /// <summary>
        /// The wave's ink while <paramref name="attachment"/> draws the scan: Hairline's under a Scan prefab view
        /// (<paramref name="prefabView"/>), the visor's under a model view (<see cref="IScanModelView"/>, the Immersive frame),
        /// none (vanilla's colors) under any other attachment or none.
        /// </summary>
        internal static Color? InkFor(object attachment, bool prefabView) =>
            prefabView ? HairlineInk : attachment is IScanModelView ? VisorInk : (Color?)null;

        /// <summary><paramref name="ink"/> over <paramref name="original"/>: the ink's RGB with the original alpha.</summary>
        internal static Color Ink(Color ink, Color original) => new Color(ink.r, ink.g, ink.b, original.a);

        // HDRP's bloom (HDRenderPipeline.PrepareUberBloomParameters, game build): strength 2^intensity - 1, times
        // the tint's linear color over its luminance (ColorUtils.Luminance), and the lens dirt times the same
        // strength. A saturated tint carries a large gain in its peak channel; white carries 1.

        /// <summary>The bloom strength HDRP derives from <paramref name="intensity"/>.</summary>
        internal static float BloomStrength(float intensity) => MathF.Pow(2f, intensity) - 1f;

        /// <summary>The largest channel of <paramref name="tint"/> as HDRP normalises it; 1 for white, and for black (HDRP draws white).</summary>
        internal static float BloomPeakGain(Color tint)
        {
            float r = (float)SrgbCurve.Linear(tint.r);
            float g = (float)SrgbCurve.Linear(tint.g);
            float b = (float)SrgbCurve.Linear(tint.b);
            float luminance = r * 0.2126729f + g * 0.7151522f + b * 0.072175f;
            return luminance > 0f ? MathF.Max(r, MathF.Max(g, b)) / luminance : 1f;
        }

        /// <summary>The intensity at which a bloom tinted <paramref name="ink"/> peaks as high as <paramref name="tint"/>'s peak channel at <paramref name="intensity"/>.</summary>
        internal static float InkBloomIntensity(float intensity, Color tint, Color ink) =>
            MathF.Log(1f + BloomStrength(intensity) * BloomPeakGain(tint) / BloomPeakGain(ink), 2f);

        /// <summary>
        /// The lens dirt that makes up what <paramref name="storedIntensity"/> (the inked bloom's intensity after the
        /// parameter's clamp) falls short of: <paramref name="dirt"/> times the original peak strength over the inked one.
        /// Unchanged when the inked bloom has no strength.
        /// </summary>
        internal static float InkBloomDirt(float dirt, float intensity, Color tint, Color ink, float storedIntensity)
        {
            float achieved = BloomStrength(storedIntensity) * BloomPeakGain(ink);
            return achieved > 0f ? dirt * (BloomStrength(intensity) * BloomPeakGain(tint) / achieved) : dirt;
        }

        /// <summary>Restores the current targets, then points the tint at <paramref name="targets"/> (a new HUD's wave) untinted.</summary>
        internal void Retarget(IScanWaveColor[] targets)
        {
            Restore();
            _targets = targets ?? NoTargets;
            if (_originals.Length < _targets.Length)
                _originals = new Original[_targets.Length];
        }

        /// <summary>
        /// Tints the targets in <paramref name="ink"/> while it has a value, restores them while it has none. The same ink
        /// again writes nothing; another ink is written over the originals the first tint read.
        /// </summary>
        internal void Follow(Color? ink)
        {
            if (!ink.HasValue)
            {
                Restore();
                return;
            }

            Color next = ink.Value;
            if (_tinted && next == _ink)
                return;

            if (!_tinted)
                Capture();
            _tinted = true;
            _ink = next;
            Write(next);
        }

        // Reads each live target's color and, behind a bloom tint, the bloom's two strengths.
        private void Capture()
        {
            for (int i = 0; i < _targets.Length; i++)
            {
                IScanWaveColor target = _targets[i];
                _originals[i] = default;
                if (target == null || !target.Alive)
                    continue;

                _originals[i].HasColor = true;
                _originals[i].Color = target.Read();
                IScanWaveValue intensity = target.BloomIntensity;
                if (intensity == null || !intensity.Alive)
                    continue;

                _originals[i].HasIntensity = true;
                _originals[i].Intensity = intensity.Read();
                IScanWaveValue dirt = target.BloomDirt;
                if (dirt == null || !dirt.Alive)
                    continue;

                _originals[i].HasDirt = true;
                _originals[i].Dirt = dirt.Read();
            }
        }

        // Writes the ink over each captured target and raises the bloom behind a bloom tint; the dirt follows the
        // intensity the parameter actually kept.
        private void Write(Color ink)
        {
            for (int i = 0; i < _targets.Length; i++)
            {
                Original original = _originals[i];
                if (!original.HasColor)
                    continue;

                IScanWaveColor target = _targets[i];
                if (target.Alive)
                    target.Write(Ink(ink, original.Color));
                if (!original.HasIntensity || !target.BloomIntensity.Alive)
                    continue;

                IScanWaveValue intensity = target.BloomIntensity;
                intensity.Write(InkBloomIntensity(original.Intensity, original.Color, ink));
                if (original.HasDirt && target.BloomDirt.Alive)
                    target.BloomDirt.Write(InkBloomDirt(original.Dirt, original.Intensity, original.Color, ink, intensity.Read()));
            }
        }

        private void Restore()
        {
            if (!_tinted)
                return;

            _tinted = false;
            for (int i = 0; i < _targets.Length; i++)
            {
                IScanWaveColor target = _targets[i];
                Original original = _originals[i];
                _originals[i] = default;
                if (!original.HasColor)
                    continue;

                if (target.Alive)
                    target.Write(original.Color);
                if (original.HasIntensity && target.BloomIntensity.Alive)
                    target.BloomIntensity.Write(original.Intensity);
                if (original.HasDirt && target.BloomDirt.Alive)
                    target.BloomDirt.Write(original.Dirt);
            }
        }

        // What one target held before the tint: its color and, behind a bloom tint, the bloom's two strengths.
        private struct Original
        {
            internal bool HasColor;
            internal Color Color;
            internal bool HasIntensity;
            internal float Intensity;
            internal bool HasDirt;
            internal float Dirt;
        }
    }
}
