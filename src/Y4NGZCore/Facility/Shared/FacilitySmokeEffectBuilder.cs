using UnityEngine;
using UnityEngine.Rendering;

namespace Y4NGZCompany.Facility.Shared
{
    /// <summary>
    /// Shared code-built smoke used by damaged facility hardware.
    /// </summary>
    internal static class FacilitySmokeEffectBuilder
    {
        private static Material _smokeMaterial;
        private static Texture2D _softCircleTexture;

        internal static ParticleSystem BuildSmoke(Transform parent, string objectName, float scale = 1f)
        {
            float effectScale = Mathf.Clamp(scale, 0.1f, 2f);
            var smokeObject = new GameObject(string.IsNullOrWhiteSpace(objectName) ? "Smoke" : objectName);
            smokeObject.transform.SetParent(parent, false);
            ParticleSystem smoke = smokeObject.AddComponent<ParticleSystem>();

            var main = smoke.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f * effectScale, 0.4f * effectScale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.2f, 0.2f, 0.22f, 0.35f),
                new Color(0.32f, 0.32f, 0.34f, 0.28f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.015f);
            main.maxParticles = Mathf.CeilToInt(90f * effectScale);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = smoke.emission;
            emission.rateOverTime = 9f * effectScale;

            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = 0.06f * effectScale;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.42f, 0.15f),
                    new GradientAlphaKey(0.26f, 0.6f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = smoke.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));

            var renderer = smokeObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.minParticleSize = 0.004f;
            renderer.maxParticleSize = 0.28f * effectScale;
            renderer.sharedMaterial = GetOrCreateSmokeMaterial();
            return smoke;
        }

        internal static Material CreateParticleMaterial(string name, Color color, bool additive)
        {
            Shader shader = Shader.Find("HDRP/Unlit")
                            ?? Shader.Find("Sprites/Default")
                            ?? Shader.Find("Unlit/Transparent")
                            ?? Shader.Find("Unlit/Color")
                            ?? Shader.Find("Standard");
            var material = new Material(shader)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = 3100
            };

            Texture2D texture = GetOrCreateSoftCircleTexture();
            SetTextureIfPresent(material, "_BaseColorMap", texture);
            SetTextureIfPresent(material, "_MainTex", texture);
            SetTextureIfPresent(material, "_UnlitColorMap", texture);

            material.color = color;
            SetColorIfPresent(material, "_Color", color);
            SetColorIfPresent(material, "_BaseColor", color);
            SetColorIfPresent(material, "_UnlitColor", color);
            SetColorIfPresent(material, "_TintColor", color);
            if (additive)
            {
                SetColorIfPresent(material, "_EmissionColor", color * 6f);
                SetColorIfPresent(material, "_EmissiveColor", color * 6f);
            }

            BlendMode dstBlend = additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha;
            SetFloatIfPresent(material, "_SurfaceType", 1f);
            SetFloatIfPresent(material, "_BlendMode", additive ? 1f : 0f);
            SetFloatIfPresent(material, "_AlphaCutoffEnable", 0f);
            SetFloatIfPresent(material, "_ZWrite", 0f);
            SetFloatIfPresent(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetFloatIfPresent(material, "_DstBlend", (float)dstBlend);
            SetFloatIfPresent(material, "_AlphaSrcBlend", (float)BlendMode.SrcAlpha);
            SetFloatIfPresent(material, "_AlphaDstBlend", (float)dstBlend);
            SetFloatIfPresent(material, "_CullMode", 0f);
            SetFloatIfPresent(material, "_TransparentCullMode", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive)
            {
                material.EnableKeyword("_BLENDMODE_ADD");
                material.DisableKeyword("_BLENDMODE_ALPHA");
            }
            else
            {
                material.EnableKeyword("_BLENDMODE_ALPHA");
                material.DisableKeyword("_BLENDMODE_ADD");
            }
            material.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            return material;
        }

        private static Material GetOrCreateSmokeMaterial()
        {
            if (_smokeMaterial == null)
            {
                _smokeMaterial = CreateParticleMaterial(
                    "Y4NGZ_BlackoutBreakerSmoke",
                    new Color(0.5f, 0.5f, 0.52f, 1f),
                    additive: false);
            }
            return _smokeMaterial;
        }

        private static Texture2D GetOrCreateSoftCircleTexture()
        {
            if (_softCircleTexture != null)
                return _softCircleTexture;

            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Y4NGZ_BlackoutDistressTexture",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float alpha = Mathf.Clamp01(1f - distance);
                    alpha *= alpha;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply(false, true);
            _softCircleTexture = texture;
            return texture;
        }

        private static void SetTextureIfPresent(Material material, string property, Texture texture)
        {
            if (texture != null && material.HasProperty(property))
                material.SetTexture(property, texture);
        }

        private static void SetColorIfPresent(Material material, string property, Color color)
        {
            if (material.HasProperty(property))
                material.SetColor(property, color);
        }

        private static void SetFloatIfPresent(Material material, string property, float value)
        {
            if (material.HasProperty(property))
                material.SetFloat(property, value);
        }
    }
}
