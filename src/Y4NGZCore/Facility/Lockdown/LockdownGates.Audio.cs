using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using Y4NGZCompany.Facility.Interior;
using Y4NGZCore.Diagnostics;
namespace Y4NGZCompany.Facility.Lockdown
{
    internal sealed partial class LockdownGates
    {
        private static AudioClip _slideClip;
        // The vanilla slam, played while the owner has no slam clip loaded.
        private static AudioClip _vanillaSlamClip;
        private bool _lockdownSlamPlayed;
        private Coroutine _lockdownSlamRetry;
        private const float SlamVolume = 0.62f;
        private const float SlideVolume = 0.5f;

        internal static IEnumerable<Vector3> DistinctPositions(IEnumerable<Vector3> positions, float minDistance)
        {
            var accepted = new List<Vector3>();
            foreach (Vector3 position in positions)
            {
                bool tooClose = false;
                for (int i = 0; i < accepted.Count; i++)
                {
                    if (Vector3.Distance(position, accepted[i]) < minDistance)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (!tooClose)
                {
                    accepted.Add(position);
                    yield return position;
                }
            }
        }

        private void PlayLockdownSlamLocal()
        {
            if (_lockdownSlamPlayed)
                return;

            if (TryPlaySlamSound())
            {
                _lockdownSlamPlayed = true;
                return;
            }

            if (_lockdownSlamRetry == null)
                _lockdownSlamRetry = StartCoroutine(PlaySlamWhenAvailable());
        }

        private IEnumerator PlaySlamWhenAvailable()
        {
            float until = Time.time + 3f;
            while (!_lockdownSlamPlayed && Time.time < until)
            {
                yield return new WaitForSeconds(0.15f);
                if (TryPlaySlamSound())
                    _lockdownSlamPlayed = true;
            }

            _lockdownSlamRetry = null;
            if (!_lockdownSlamPlayed)
                Log?.LogWarning($"[{Tag}] Containment lockdown slam could not play; no clip or playback position was available.");
        }

        private void StopSlamRetry()
        {
            if (_lockdownSlamRetry == null)
                return;

            StopCoroutine(_lockdownSlamRetry);
            _lockdownSlamRetry = null;
        }

        private bool TryPlaySlamSound()
        {
            AudioClip clip = ResolveSlamClip();
            if (clip == null)
                return false;

            var positions = FindLockdownAudioPositions();
            if (positions.Count == 0)
                return false;

            // The slide layer fires WITH the slam, not after it. The panels only travel for a
            // fraction of a second, and a delayed impact would read as the sound arriving late.
            AudioClip slideClip = ResolveGateSlideClip();
            foreach (Vector3 position in positions.Take(6))
            {
                PlayClipAt(clip, position, SlamVolume, 55f, paFilters: false);
                if (slideClip != null)
                    PlayClipAt(slideClip, position, SlideVolume, 45f, paFilters: false);
            }

            Log?.LogInfo(
                $"[{Tag}] Containment lockdown slam played at {positions.Count} point(s)" +
                (slideClip != null
                    ? $", layered with sliding-door travel '{slideClip.name}'."
                    : "; no vanilla slide clip was available to layer."));
            return true;
        }

        /// <summary>
        /// The travel sound for the sliding halves, taken from vanilla so no new audio ships.
        /// The ship's hangar door is the only heavy sliding-metal-door clip the game exposes as a
        /// plain field; the metal door creak is the backstop.
        /// </summary>
        private static AudioClip ResolveGateSlideClip()
        {
            if (_slideClip != null)
                return _slideClip;

            StartOfRound instance = StartOfRound.Instance;
            if (instance == null)
                return null;

            _slideClip = instance.openingHangarDoorAudio;
            if (_slideClip == null && instance.creakOpenDoorMetal != null)
                _slideClip = instance.creakOpenDoorMetal.FirstOrDefault(candidate => candidate != null);

            return _slideClip;
        }

        private List<Vector3> FindLockdownAudioPositions()
        {
            var positions = new List<Vector3>();
            foreach (GameObject panel in _lockdownPanels)
            {
                if (panel != null)
                    positions.Add(panel.transform.position + Vector3.up * 0.2f);
            }

            if (positions.Count == 0)
            {
                foreach (EntranceTeleport entrance in FindInteriorEntrances())
                    positions.Add(GetEntrancePosition(entrance) + Vector3.up * 1.2f);
            }

            if (positions.Count == 0)
            {
                foreach (EntranceTeleport entrance in FindInteriorEntrances())
                {
                    Transform point = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
                    if (point != null)
                        positions.Add(point.position + Vector3.up * 1.2f);
                }
            }

            if (positions.Count == 0)
            {
                foreach (Vector3 position in GetInteriorEntranceFallbackPositions())
                    positions.Add(position + Vector3.up * 1.6f);
            }

            if (positions.Count == 0)
            {
                var player = GameNetworkManager.Instance?.localPlayerController;
                if (player != null)
                    positions.Add(player.transform.position + Vector3.up * 1.5f);
            }

            return DistinctPositions(positions, 3f)
                .Take(6)
                .ToList();
        }

        private static AudioClip ResolveSlamClip()
        {
            AudioClip ownerClip = _assets?.SlamClip?.Invoke();
            if (ownerClip != null)
                return ownerClip;

            if (_vanillaSlamClip != null)
                return _vanillaSlamClip;

            if (StartOfRound.Instance?.shutDoorMetal != null && StartOfRound.Instance.shutDoorMetal.Length > 0)
                _vanillaSlamClip = StartOfRound.Instance.shutDoorMetal.FirstOrDefault(clip => clip != null);

            return _vanillaSlamClip;
        }

        internal static void PlayClipAt(AudioClip clip, Vector3 position, float volume, float maxDistance, bool paFilters)
        {
            if (clip == null)
                return;

            var go = new GameObject("LGU_ContainmentOneShotAudio");
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.spatialBlend = paFilters ? 0.72f : 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = paFilters ? 14f : 4f;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            if (paFilters)
            {
                var lowPass = go.AddComponent<AudioLowPassFilter>();
                lowPass.cutoffFrequency = 5200f;
                var highPass = go.AddComponent<AudioHighPassFilter>();
                highPass.cutoffFrequency = 260f;
            }
            source.Play();
            Destroy(go, clip.length + 0.35f);
        }

        /// <summary>
        /// Interior entrance positions from the interior anchor service; empty when the lookup throws,
        /// so the slam falls back to the local player.
        /// </summary>
        private static List<Vector3> GetInteriorEntranceFallbackPositions()
        {
            try
            {
                return InteriorAnchorService.GetInteriorEntrancePositions()
                    .Where(position => position != Vector3.zero)
                    .ToList();
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.Containment.entranceFallbackFailed"))
                {
                    Log?.LogWarning(
                        $"[{Tag}] Containment lockdown entrance fallback failed: {e.Message}; " +
                        "the lockdown sounds play at the local player instead of the entrances this round; check the interior entrance teleports.");
                }
                return new List<Vector3>();
            }
        }
    }
}
