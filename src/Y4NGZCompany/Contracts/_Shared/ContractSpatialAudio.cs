using UnityEngine;
using UnityEngine.Audio;

namespace Y4NGZCompany.Contracts._Shared
{
    // Shared spatial-audio routing for contract props, lifted from the model proven on
    // Bundy (BundyAIBase.Setup.cs:250-259 — "Task E").
    //
    // A bare AudioSource with outputAudioMixerGroup = none bypasses Lethal Company's
    // diagetic mixer entirely: no occlusion low-pass through walls, no room reverb, no
    // volume slider, no deafness ducking. Combined with the default Linear rolloff that
    // is "a speaker playing clips" which dies one room away. Routing through the group a
    // vanilla enemy uses, adding vanilla's OccludeAudio, and replacing Linear with a
    // carry curve is what lets a prop be heard facility-wide while still reading as
    // distant rather than as quiet-and-next-to-your-ear.
    internal static class ContractSpatialAudio
    {
        private static AudioMixerGroup _mixerGroup;

        // Prefer the group a live vanilla enemy voice sits on: that is the group whose
        // occlusion and reverb behaviour we are explicitly trying to match. Fall back to
        // the diagetic mixer's own SFX/Master group when no enemy has spawned yet, and to
        // vanilla's ambience source last.
        internal static AudioMixerGroup ResolveMixerGroup()
        {
            if (_mixerGroup != null)
                return _mixerGroup;

            var enemies = RoundManager.Instance?.SpawnedEnemies;
            if (enemies != null)
            {
                for (int i = 0; i < enemies.Count; i++)
                {
                    EnemyAI enemy = enemies[i];
                    if (enemy != null && enemy.creatureVoice != null && enemy.creatureVoice.outputAudioMixerGroup != null)
                    {
                        _mixerGroup = enemy.creatureVoice.outputAudioMixerGroup;
                        return _mixerGroup;
                    }
                }
            }

            SoundManager sound = SoundManager.Instance;
            if (sound == null)
                return null;

            if (sound.diageticMixer != null)
            {
                AudioMixerGroup[] groups = sound.diageticMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    _mixerGroup = groups[0];
                    return _mixerGroup;
                }

                groups = sound.diageticMixer.FindMatchingGroups("Master");
                if (groups != null && groups.Length > 0)
                {
                    _mixerGroup = groups[0];
                    return _mixerGroup;
                }
            }

            if (sound.ambienceAudio != null && sound.ambienceAudio.outputAudioMixerGroup != null)
                _mixerGroup = sound.ambienceAudio.outputAudioMixerGroup;

            return _mixerGroup;
        }

        internal static void ResetRunState()
        {
            // The mixer group belongs to a scene object; a cached reference from a previous
            // round is a destroyed Unity object by the time the next one lands.
            _mixerGroup = null;
        }

        /// <summary>
        /// Route <paramref name="source"/> through the diagetic mixer, give it vanilla's
        /// OccludeAudio (reverb send included) and a carry rolloff over
        /// <paramref name="maxDistance"/>. Returns the per-source propagation driver, which
        /// the caller must Tick() each frame for air absorption and occlusion.
        /// </summary>
        internal static ContractAudioPropagation ApplyFacilityCarryProfile(
            AudioSource source,
            float maxDistance,
            float minDistance = 2f,
            float spread = 25f,
            int priority = 110)
        {
            if (source == null)
                return null;

            AudioMixerGroup group = ResolveMixerGroup();
            if (group != null)
                source.outputAudioMixerGroup = group;

            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.spread = spread;
            source.priority = priority;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, BuildCarryFalloffCurve());

            OccludeAudio occlude = source.GetComponent<OccludeAudio>();
            if (occlude == null)
            {
                occlude = source.gameObject.AddComponent<OccludeAudio>();
                occlude.useReverb = true;
            }

            return new ContractAudioPropagation(source, occlude);
        }

        // The saw's Job 4 carry shape (BuildSawCarryFalloffCurve): full presence up close,
        // fast early fade, then a tail that HOLDS across the mid/far band instead of decaying
        // to zero a third of the way out. The held tail is what makes a sound trackable from
        // across the facility; the air-absorption low-pass below is what stops it floating,
        // because distance then reads spectrally rather than only as low volume.
        internal static AnimationCurve BuildCarryFalloffCurve()
        {
            return new AnimationCurve(
                new Keyframe(0f, 1f, 0f, -5.0f),
                new Keyframe(0.1f, 0.5f, -2.6f, -2.6f),
                new Keyframe(0.25f, 0.30f, -0.9f, -0.9f),
                new Keyframe(0.42f, 0.15f, -0.35f, -0.35f),
                new Keyframe(0.75f, 0.13f, -0.03f, -0.03f),
                new Keyframe(1f, 0f, -0.65f, 0f));
        }
    }

    // Per-source distance realism. Neither stock Lethal Company nor Unity models air
    // absorption, but OccludeAudio exposes overridingLowPass/lowPassOverride, so the filter
    // is driven per frame with an exponential high-frequency loss model (plus vanilla's own
    // occluded formula whenever a wall blocks the path).
    internal sealed class ContractAudioPropagation
    {
        // Broadband profile: these are impacts and machine beeps, not speech, so they want
        // the saw's gentle 8 m halving onto a 4.5 kHz floor rather than the steeper
        // intelligibility-driven pair used for voice.
        private const float BaseCutoffHz = 20000f;
        private const float HalvingMeters = 8f;
        private const float MinCutoffHz = 4500f;
        private const float OccludedFloorHz = 900f;
        private const float OccludedCeilingHz = 4000f;
        private const float OcclusionRecheckSeconds = 0.25f;

        // 256 = vanilla's occlusion mask; OccludeAudio.Start/Update use the same.
        private const int OcclusionMask = 256;

        private readonly AudioSource _source;
        private readonly OccludeAudio _occlude;
        private float _nextOcclusionCheckAt;
        private bool _pathOccluded;

        internal ContractAudioPropagation(AudioSource source, OccludeAudio occlude)
        {
            _source = source;
            _occlude = occlude;
        }

        internal void Tick()
        {
            if (_source == null || _occlude == null)
                return;

            // Routing usually runs before any vanilla enemy exists, so the group can still be
            // null from the initial ApplyFacilityCarryProfile call. Adopt it once it resolves
            // rather than leaving this source permanently off the diagetic mixer.
            if (_source.outputAudioMixerGroup == null)
            {
                AudioMixerGroup group = ContractSpatialAudio.ResolveMixerGroup();
                if (group != null)
                    _source.outputAudioMixerGroup = group;
            }

            Transform listener = StartOfRound.Instance?.audioListener != null
                ? StartOfRound.Instance.audioListener.transform
                : null;
            if (listener == null)
                return;

            Vector3 sourcePosition = _source.transform.position;
            float distance = Vector3.Distance(listener.position, sourcePosition);

            if (Time.time >= _nextOcclusionCheckAt)
            {
                _nextOcclusionCheckAt = Time.time + OcclusionRecheckSeconds;
                _pathOccluded = Physics.Linecast(sourcePosition, listener.position, OcclusionMask, QueryTriggerInteraction.Ignore);
            }

            float cutoff;
            if (_pathOccluded)
            {
                // Vanilla's occluded shape, with the divisor taken from this source's OWN
                // range (maxDistance/2). Muffled through a wall is the goal; inaudible is not.
                float occludedHalfMax = Mathf.Max(1f, _source.maxDistance * 0.5f);
                cutoff = Mathf.Clamp(
                    2500f / Mathf.Max(0.1f, distance / occludedHalfMax),
                    OccludedFloorHz,
                    OccludedCeilingHz);
            }
            else
            {
                cutoff = Mathf.Clamp(
                    BaseCutoffHz * Mathf.Pow(0.5f, Mathf.Max(0f, distance - 2f) / HalvingMeters),
                    MinCutoffHz,
                    BaseCutoffHz);
            }

            _occlude.overridingLowPass = true;
            _occlude.lowPassOverride = cutoff;
        }
    }
}
