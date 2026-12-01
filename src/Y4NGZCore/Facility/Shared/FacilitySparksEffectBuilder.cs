using UnityEngine;
using UnityEngine.Rendering;

namespace Y4NGZCompany.Facility.Shared
{
    /// <summary>
    /// Shared reusable spark bursts used by damaged facility hardware.
    /// </summary>
    internal static class FacilitySparksEffectBuilder
    {
        private static Material _sparksMaterial;

        internal static ParticleSystem BuildSparks(Transform parent, string objectName, float scale = 1f)
        {
            float effectScale = Mathf.Clamp(scale, 0.1f, 2f);
            int burstCount = Mathf.CeilToInt(18f * effectScale);
            var sparksObject = new GameObject(string.IsNullOrWhiteSpace(objectName) ? "Sparks" : objectName);
            sparksObject.transform.SetParent(parent, false);
            sparksObject.transform.localPosition = Vector3.zero;

            // AddComponent starts the default system; stop it before changing its duration.
            ParticleSystem sparks = sparksObject.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f * effectScale, 3.6f * effectScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f * effectScale, 0.025f * effectScale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.6f, 0.2f, 1f),
                new Color(1f, 0.95f, 0.8f, 1f));
            main.gravityModifier = 1.2f;
            main.maxParticles = burstCount;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.None;

            var emission = sparks.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.035f * effectScale;

            var colorOverLifetime = sparks.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(1f, 0.45f, 0.08f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 0.25f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = sparks.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var renderer = sparksObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 2f;
            renderer.minParticleSize = 0f;
            renderer.maxParticleSize = 0.1f * effectScale;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = GetOrCreateSparksMaterial();
            return sparks;
        }

        private static Material GetOrCreateSparksMaterial()
        {
            if (_sparksMaterial == null)
            {
                _sparksMaterial = FacilitySmokeEffectBuilder.CreateParticleMaterial(
                    "Y4NGZ_FacilitySparks",
                    new Color(1f, 0.9f, 0.65f, 1f),
                    additive: true);
            }
            return _sparksMaterial;
        }
    }
}
