using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): the colors of vanilla's scan wave, found under <c>HUDManager.scanEffectAnimator</c>
    /// (<c>Systems/Rendering/ScanSphere</c>), for <see cref="ScanWaveTint"/>. v81 (level3, offline read,
    /// <c>artifacts/Y4NGZCompany/1523-S10-group2-bindings/scan-sphere-properties.txt</c>): the sphere's
    /// <c>MeshRenderer</c> draws the shared material <c>ScanSphere</c> (<c>HDRP/Decal</c>,
    /// <c>_BaseColor</c> 0, 0.05, 1, 0.263, no <c>_BaseColorMap</c>, so the decal's blue is that color alone) and its child
    /// <c>ScanVolume</c>'s profile overrides two colors
    /// on active components, <c>Bloom.tint</c> (0.10, 0, 1) and <c>Vignette.color</c> (0, 0.59, 0.30); the
    /// <c>ScanAnimation</c> clip animates only the sphere's scale, the renderer's enabled flag and the
    /// volume's weight, so no clip fights the tint. The vignette is multiplicative, so white is neutral and the visor ink a
    /// pale cyan cast; the bloom normalises its tint by luminance, so a pale ink loses the blue tint's peak gain: <c>Bloom.tint</c>
    /// carries the overridden <c>Bloom.intensity</c> (a 0..1 <c>ClampedFloatParameter</c>, 0.431) and
    /// <c>Bloom.dirtIntensity</c> (352.08) for <see cref="ScanWaveTint"/> to raise. The material and the
    /// profile are shared assets written in place, values only (a parameter is chosen only when already
    /// overridden, so its override state is never written); <see cref="ScanWaveTint"/> writes back the exact
    /// originals. Resolved once per HUD; the choice and the values it writes are logged once per session.
    /// </summary>
    internal static class ScanWaveTargets
    {
        // The sphere's tint, first match wins: HDRP's decal and lit color, then the legacy names.
        private static readonly string[] SphereColors = { "_BaseColor", "_Color", "_TintColor" };
        private static readonly IScanWaveColor[] None = new IScanWaveColor[0];

        private static bool _logged;

        /// <summary>The wave colors of <paramref name="hud"/>'s scan sphere; empty when it has none.</summary>
        internal static IScanWaveColor[] Resolve(HUDManager hud)
        {
            Animator wave = hud != null ? hud.scanEffectAnimator : null;
            if (wave == null)
                return None;

            var targets = new List<IScanWaveColor>(4);
            var chosen = new List<string>(4);
            string missing = AddSphere(wave.GetComponent<Renderer>(), targets, chosen);
            AddVolume(wave.GetComponentInChildren<Volume>(true), targets, chosen);
            LogOnce(chosen, missing);
            return targets.Count == 0 ? None : targets.ToArray();
        }

        // The sphere material's known color, if any; otherwise a note naming the properties it has, and the
        // sphere stays untouched.
        private static string AddSphere(Renderer renderer, List<IScanWaveColor> targets, List<string> chosen)
        {
            Material material = renderer != null ? renderer.sharedMaterial : null;
            if (material == null)
                return "the ScanSphere renderer has no material";

            for (int i = 0; i < SphereColors.Length; i++)
            {
                if (!material.HasProperty(SphereColors[i]))
                    continue;

                targets.Add(new MaterialColor(material, Shader.PropertyToID(SphereColors[i])));
                chosen.Add($"ScanSphere material '{material.name}' ({ShaderName(material)}) {SphereColors[i]}");
                return null;
            }

            return $"ScanSphere material '{material.name}' ({ShaderName(material)}) has none of {string.Join(", ", SphereColors)}; "
                + $"left untouched. Its properties: {PropertyNames(material.shader)}";
        }

        // Every color parameter the scan volume's profile overrides on an active component.
        private static void AddVolume(Volume volume, List<IScanWaveColor> targets, List<string> chosen)
        {
            VolumeProfile profile = volume != null ? volume.profileRef : null;
            if (profile == null || profile.components == null)
                return;

            for (int i = 0; i < profile.components.Count; i++)
            {
                VolumeComponent component = profile.components[i];
                if (component == null || !component.active)
                    continue;

                FieldInfo[] fields = component.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
                for (int f = 0; f < fields.Length; f++)
                {
                    if (!typeof(ColorParameter).IsAssignableFrom(fields[f].FieldType))
                        continue;
                    if (!(fields[f].GetValue(component) is ColorParameter parameter) || !parameter.overrideState)
                        continue;

                    VolumeValue intensity = null;
                    VolumeValue dirt = null;
                    string bloomNote = component is Bloom bloom && ReferenceEquals(parameter, bloom.tint)
                        ? AddBloom(bloom, parameter.value, out intensity, out dirt)
                        : string.Empty;
                    targets.Add(new VolumeColor(component, parameter, intensity, dirt));
                    chosen.Add($"{volume.name} {component.GetType().Name}.{fields[f].Name}{bloomNote}");
                }
            }
        }

        // Bloom.tint's own strengths, each only when the profile overrides it (as the colors are chosen), and a note of what
        // each ink writes through each parameter's setter: intensity clamps to its range, dirt to its minimum. The first
        // resolve, the only one logged, runs before any tint, so the note reads the originals.
        private static string AddBloom(Bloom bloom, Color tint, out VolumeValue intensity, out VolumeValue dirt)
        {
            intensity = null;
            dirt = null;
            ClampedFloatParameter strength = bloom.intensity;
            if (strength == null || !strength.overrideState)
                return " (bloom intensity not overridden, left as it is)";

            intensity = new VolumeValue(bloom, strength);
            MinFloatParameter lens = bloom.dirtIntensity;
            if (lens != null && lens.overrideState)
                dirt = new VolumeValue(bloom, lens);
            else
                lens = null;
            return $" (peak gain {ScanWaveTint.BloomPeakGain(tint):0.##}, intensity {strength.value:0.###}"
                + (lens != null ? $", dirtIntensity {lens.value:0.##}" : ", dirtIntensity not overridden")
                + "; Hairline ink " + BloomWrites(strength, lens, tint, ScanWaveTint.HairlineInk)
                + "; visor ink " + BloomWrites(strength, lens, tint, ScanWaveTint.VisorInk) + ")";
        }

        // What one ink writes into the bloom's strengths: the stored value and the one asked.
        private static string BloomWrites(ClampedFloatParameter strength, MinFloatParameter lens, Color tint, Color ink)
        {
            float asked = ScanWaveTint.InkBloomIntensity(strength.value, tint, ink);
            float stored = Mathf.Clamp(asked, strength.min, strength.max);
            string note = $"intensity -> {stored:0.###} asked {asked:0.###}";
            if (lens == null)
                return note;

            float askedDirt = ScanWaveTint.InkBloomDirt(lens.value, strength.value, tint, ink, stored);
            return note + $", dirtIntensity -> {Mathf.Max(askedDirt, lens.min):0.##} asked {askedDirt:0.##}";
        }

        private static void LogOnce(List<string> chosen, string missing)
        {
            if (_logged)
                return;

            _logged = true;
            if (missing != null)
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Scan wave retint: {missing}");
            UiPlugin.Log?.LogInfo(chosen.Count > 0
                ? $"[Y4NGZUI] Scan wave retint (Hairline and visor ink) writes: {string.Join("; ", chosen)}."
                : "[Y4NGZUI] Scan wave retint: no known color on the scan wave; it keeps its vanilla colors.");
        }

        private static string ShaderName(Material material)
        {
            return material.shader != null ? material.shader.name : "no shader";
        }

        private static string PropertyNames(Shader shader)
        {
            if (shader == null)
                return "none (no shader)";

            int count = shader.GetPropertyCount();
            var names = new string[count];
            for (int i = 0; i < count; i++)
                names[i] = shader.GetPropertyName(i);
            return count > 0 ? string.Join(", ", names) : "none";
        }

        /// <summary>A color property of a shared material, written in place.</summary>
        private sealed class MaterialColor : IScanWaveColor
        {
            private readonly Material _material;
            private readonly int _property;

            internal MaterialColor(Material material, int property)
            {
                _material = material;
                _property = property;
            }

            public bool Alive => _material != null;

            public IScanWaveValue BloomIntensity => null;

            public IScanWaveValue BloomDirt => null;

            public Color Read() => _material.GetColor(_property);

            public void Write(Color color) => _material.SetColor(_property, color);
        }

        /// <summary>A color parameter of a shared volume profile's component, written in place.</summary>
        private sealed class VolumeColor : IScanWaveColor
        {
            private readonly VolumeComponent _component;
            private readonly ColorParameter _parameter;

            internal VolumeColor(VolumeComponent component, ColorParameter parameter, IScanWaveValue bloomIntensity, IScanWaveValue bloomDirt)
            {
                _component = component;
                _parameter = parameter;
                BloomIntensity = bloomIntensity;
                BloomDirt = bloomDirt;
            }

            public bool Alive => _component != null;

            public IScanWaveValue BloomIntensity { get; }

            public IScanWaveValue BloomDirt { get; }

            public Color Read() => _parameter.value;

            public void Write(Color color) => _parameter.value = color;
        }

        /// <summary>A float parameter of a shared volume profile's component, written in place through its own (clamping) setter.</summary>
        private sealed class VolumeValue : IScanWaveValue
        {
            private readonly VolumeComponent _component;
            private readonly FloatParameter _parameter;

            internal VolumeValue(VolumeComponent component, FloatParameter parameter)
            {
                _component = component;
                _parameter = parameter;
            }

            public bool Alive => _component != null;

            public float Read() => _parameter.value;

            public void Write(float value) => _parameter.value = value;
        }
    }
}
