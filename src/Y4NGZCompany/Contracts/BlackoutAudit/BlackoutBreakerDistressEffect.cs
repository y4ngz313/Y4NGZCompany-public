using UnityEngine;

using Y4NGZCompany.Facility.Shared;

namespace Y4NGZCompany.Contracts.BlackoutAudit
{
    /// <summary>
    /// Purely cosmetic, purely local: smoke, intermittent sparks, and a strained
    /// long-range hum on a breaker box whose zone has not been restored yet, so
    /// players can tell broken breakers from working ones and home in on them by
    /// ear. Driven from ApplyBlackoutZonePowerState off zone.Restored, which the
    /// host snapshot keeps consistent on every machine — no netcode here.
    /// </summary>
    internal sealed class BlackoutBreakerDistressEffect : MonoBehaviour
    {
        private const float LoopMaxDistance = 45f;
        private const float CrackleMaxDistance = 32f;

        private static Material _sparkMaterial;

        private ParticleSystem _smoke;
        private ParticleSystem _sparks;
        private AudioSource _loop;
        private AudioSource _crackle;
        private AudioClip _crackleClip;
        private BreakerBox _breaker;
        private bool _distressed;
        private float _nextBurstTime;

        internal static BlackoutBreakerDistressEffect Attach(BreakerBox breaker)
        {
            if (breaker == null || breaker.transform == null)
                return null;

            var root = new GameObject("BlackoutBreakerDistress");
            root.transform.SetParent(breaker.transform, worldPositionStays: false);
            // The breaker mesh is authored Z-up, so its local axes are unreliable;
            // place the emitter in world space just above the box face.
            root.transform.position = breaker.transform.position + Vector3.up * 0.3f;

            var effect = root.AddComponent<BlackoutBreakerDistressEffect>();
            effect.Build(breaker);
            return effect;
        }

        internal void SetDistressed(bool distressed)
        {
            if (_distressed == distressed)
                return;

            _distressed = distressed;
            if (distressed)
            {
                if (_smoke != null)
                    _smoke.Play();
                if (_sparks != null)
                    _sparks.Play();
                // The vanilla hum at normal pitch would mask the distress drone —
                // silence it while broken; restore hands it back below.
                if (_breaker != null && _breaker.breakerBoxHum != null && _breaker.breakerBoxHum.isPlaying)
                    _breaker.breakerBoxHum.Stop();
                if (_loop != null && _loop.clip != null && !_loop.isPlaying)
                    _loop.Play();
                _nextBurstTime = Time.time + Random.Range(0.4f, 1.5f);
            }
            else
            {
                // StopEmitting lets the last puffs dissipate instead of popping out.
                if (_smoke != null)
                    _smoke.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmitting);
                if (_sparks != null)
                    _sparks.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmitting);
                if (_loop != null)
                    _loop.Stop();
                if (_breaker != null && _breaker.breakerBoxHum != null
                    && (_breaker.isPowerOn || _breaker.leversSwitchedOff <= 0)
                    && !_breaker.breakerBoxHum.isPlaying)
                {
                    _breaker.breakerBoxHum.Play();
                }
            }
        }

        private void Update()
        {
            if (!_distressed)
                return;

            // A slow pitch wobble keeps the drone reading as "strained", clearly
            // apart from the steady healthy hum.
            if (_loop != null && _loop.isPlaying)
                _loop.pitch = 0.55f + Mathf.Sin(Time.time * 1.7f) * 0.045f;

            if (_sparks == null)
                return;

            float now = Time.time;
            if (now < _nextBurstTime)
                return;

            _nextBurstTime = now + Random.Range(0.7f, 3.2f);
            _sparks.Emit(Random.Range(6, 18));
            if (_crackle != null && _crackleClip != null)
            {
                _crackle.pitch = Random.Range(1.25f, 1.6f);
                _crackle.PlayOneShot(_crackleClip, Random.Range(0.3f, 0.45f));
            }
        }

        private void Build(BreakerBox breaker)
        {
            _breaker = breaker;
            BuildSmoke();
            BuildSparks();
            BuildAudio(breaker);
        }

        private void BuildSmoke()
        {
            _smoke = FacilitySmokeEffectBuilder.BuildSmoke(transform, "Smoke");
        }

        private void BuildSparks()
        {
            var sparksObject = new GameObject("Sparks");
            sparksObject.transform.SetParent(transform, false);
            _sparks = sparksObject.AddComponent<ParticleSystem>();

            var main = _sparks.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.05f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.98f, 0.72f, 1f),
                new Color(1f, 0.54f, 0.08f, 1f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(0.3f);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _sparks.emission;
            emission.rateOverTime = 0f;

            var shape = _sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.03f;

            var renderer = sparksObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.minParticleSize = 0.004f;
            renderer.maxParticleSize = 0.07f;
            renderer.sharedMaterial = GetOrCreateSparkMaterial();
            _sparks.Play();
        }

        private void BuildAudio(BreakerBox breaker)
        {
            AudioClip humClip = breaker != null && breaker.breakerBoxHum != null
                ? breaker.breakerBoxHum.clip
                : null;
            _crackleClip = breaker != null ? breaker.switchPowerSFX : null;

            // Route through the same mixer group as the breaker's own audio so the
            // distress sounds sit in the game's diegetic mix (and respect the
            // player's volume settings) instead of playing on the raw master bus.
            UnityEngine.Audio.AudioMixerGroup mixerGroup = null;
            if (breaker != null)
            {
                if (breaker.breakerBoxHum != null)
                    mixerGroup = breaker.breakerBoxHum.outputAudioMixerGroup;
                if (mixerGroup == null && breaker.thisAudioSource != null)
                    mixerGroup = breaker.thisAudioSource.outputAudioMixerGroup;
            }

            if (humClip != null)
            {
                // The healthy hum, pitched down into a strained drone and pushed far
                // past the vanilla hum's range so a broken breaker is audible from
                // corridors away and clearly distinct from a working one.
                var loopObject = new GameObject("DistressLoop");
                loopObject.transform.SetParent(transform, false);
                _loop = loopObject.AddComponent<AudioSource>();
                _loop.clip = humClip;
                _loop.outputAudioMixerGroup = mixerGroup;
                _loop.loop = true;
                _loop.playOnAwake = false;
                _loop.volume = 1f;
                _loop.pitch = 0.55f;
                _loop.spatialBlend = 1f;
                _loop.rolloffMode = AudioRolloffMode.Linear;
                _loop.minDistance = 2f;
                _loop.maxDistance = LoopMaxDistance;
                _loop.dopplerLevel = 0f;
            }

            if (_crackleClip != null)
            {
                var crackleObject = new GameObject("DistressCrackle");
                crackleObject.transform.SetParent(transform, false);
                _crackle = crackleObject.AddComponent<AudioSource>();
                _crackle.outputAudioMixerGroup = mixerGroup;
                _crackle.playOnAwake = false;
                _crackle.spatialBlend = 1f;
                _crackle.rolloffMode = AudioRolloffMode.Linear;
                _crackle.minDistance = 1f;
                _crackle.maxDistance = CrackleMaxDistance;
                _crackle.dopplerLevel = 0f;
            }
        }

        private static Material GetOrCreateSparkMaterial()
        {
            if (_sparkMaterial != null)
                return _sparkMaterial;

            _sparkMaterial = FacilitySmokeEffectBuilder.CreateParticleMaterial(
                "Y4NGZ_BlackoutBreakerSpark",
                new Color(1f, 0.74f, 0.22f, 1f),
                additive: true);
            return _sparkMaterial;
        }
    }
}
