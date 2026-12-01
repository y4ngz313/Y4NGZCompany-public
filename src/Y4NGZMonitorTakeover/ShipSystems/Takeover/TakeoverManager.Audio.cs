using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Video;

using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal partial class TakeoverManager : MonoBehaviour
    {
        // The takeover's alarm, in this order: the AlarmFile clip this takeover's audio decision
        // captured (quota takeover only; a file still loading at that deadline falls back rather
        // than delaying the sequence), the game's own alarm, and the built-in klaxon when the
        // game has none. One line says which plays.
        private void PlayAlarm()
        {
            // Replace: this layer of the built-in bed is suppressed. It is the takeover's
            // opening, so a Replace that fails later never starts it late.
            if (SoundtrackSilencesBed) return;

            StartOfRound sor = StartOfRound.Instance;
            AudioClip alarmClip;
            if (_useQuotaProgressionPayload && _audio.Alarm != null)
            {
                alarmClip = _audio.Alarm;
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Alarm source: {alarmClip.name} (from AlarmFile)");
            }
            else if (sor != null && sor.alarmSFX != null)
            {
                alarmClip = sor.alarmSFX;
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Alarm source: {alarmClip.name} (from StartOfRound.alarmSFX)");
            }
            else
            {
                alarmClip = CreateKlaxonClip();
                if (LogGate.Once("MonitorTakeover.Alarm.noGameClip"))
                {
                    TakeoverBootstrap.Log.LogWarning(
                        $"[TakeoverManager] Alarm source: {alarmClip.name} (from the built-in klaxon: StartOfRound.alarmSFX is missing)");
                }
            }

            Vector3 pos = sor != null && sor.speakerAudioSource != null
                ? sor.speakerAudioSource.transform.position
                : (sor != null ? sor.transform.position : Vector3.zero);

            var alarmGO = new GameObject("Y4NGZ_Alarm");
            DontDestroyOnLoad(alarmGO);
            _alarmSource = alarmGO.AddComponent<AudioSource>();
            _alarmSource.transform.position = pos;
            _alarmSource.spatialBlend       = 0f;   // 2D — heard ship-wide
            _alarmSource.volume             = 0.9f;
            _alarmSource.clip               = alarmClip;
            _alarmSource.loop               = true;   // sustained ejection-style klaxon for the whole sequence
            _alarmSource.Play();
            // Cleaned up in RestoreAll — no auto-destroy
        }

        // Square-wave klaxon with an octave harmonic for bite: the alarm when the game has none.
        private static AudioClip CreateKlaxonClip()
        {
            int   sampleRate   = 44100;
            float cycleSecs    = 0.5f;     // faster sweep = more urgent
            int   cycleSamples = (int)(sampleRate * cycleSecs);
            int   cycles       = 5;
            int   totalSamples = cycleSamples * cycles;

            float[] data   = new float[totalSamples];
            float   phase1 = 0f, phase2 = 0f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)(i % cycleSamples) / cycleSamples;

                // Frequency sweeps 400 → 800 Hz
                float freq = (t < 0.5f)
                    ? Mathf.Lerp(400f, 800f, t * 2f)
                    : Mathf.Lerp(800f, 400f, (t - 0.5f) * 2f);

                phase1 += freq / sampleRate;
                phase2 += (freq * 2f) / sampleRate;  // octave harmonic

                // Square wave (harsh) + sine overtone for body
                float square = Mathf.Sin(phase1 * 2f * Mathf.PI) > 0f ? 1f : -1f;
                float sine   = Mathf.Sin(phase2 * 2f * Mathf.PI);
                float wave   = square * 0.6f + sine * 0.25f;

                // Brief fade-in to avoid click
                float env = (i < sampleRate * 0.01f)
                    ? (float)i / (sampleRate * 0.01f)
                    : 1f;

                data[i] = wave * env * 0.8f;
            }

            var clip = AudioClip.Create("Y4NGZ_Klaxon", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 1b — Atmosphere Audio
        // ─────────────────────────────────────────────────────────────────────

        // Electrical-fault burst — noise through a low-pass with a sub-bass thump.
        // No pitched tones; purely static + rumble so it reads as "something broke"
        // rather than "someone's blowing a whistle".
        private void PlayPowerDownWhine()
        {
            // Replace: this layer of the built-in bed is suppressed. It is the
            // takeover's opening, so a Replace that fails later never starts it late.
            if (SoundtrackSilencesBed) return;
            int   sampleRate = 44100;
            float duration   = 1.4f;
            int   samples    = (int)(sampleRate * duration);
            float[] data     = new float[samples];

            // One-pole low-pass ~400 Hz cutoff to darken the noise.
            const float lpCoef = 0.057f;
            float lpState = 0f;
            float thumpPhase = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;

                // Filtered noise — the "fault" crackle.
                float white = UnityEngine.Random.value * 2f - 1f;
                lpState += lpCoef * (white - lpState);
                float noise = lpState * 1.8f;

                // Sub-bass thump at start (~45 Hz, quick decay) — the "clunk" of
                // a breaker tripping. Short, so no sweep impression.
                thumpPhase += 45f / sampleRate;
                float thumpEnv = Mathf.Exp(-t * 6f);
                float thump = Mathf.Sin(thumpPhase * 2f * Mathf.PI) * thumpEnv * 0.6f;

                // Overall fade out across the full duration.
                float env = Mathf.Clamp01(1f - t * t);
                data[i] = (noise * 0.4f + thump) * env * 0.45f;
            }

            var clip = AudioClip.Create("Y4NGZ_PowerDown", samples, 1, sampleRate, false);
            clip.SetData(data, 0);

            var go  = new GameObject("Y4NGZ_PowerDown");
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume       = 0.55f;
            src.PlayOneShot(clip);
            Destroy(go, duration + 0.5f);
        }

        // Low ominous bass drone — sustained A1 (55 Hz) + E2 (82.5 Hz) fifth
        // with slow amplitude pulsing, layered with a filtered mid-band hiss so
        // there's audible atmosphere even on speakers/headphones that can't
        // reproduce the sub-bass fundamentals. Runs for the full takeover
        // duration. Pure-tone bass alone is inaudible on small
        // laptop speakers — the mid-band hiss (one-pole LP around 500 Hz with
        // slow modulation) gives the sequence a felt "dead air" presence.
        private void StartDrone()
        {
            // Replace: this layer of the built-in bed is suppressed. Remembered, so a
            // Replace that fails later starts the drone once for the rest of the takeover.
            if (SoundtrackSilencesBed)
            {
                _droneSuppressed = true;
                return;
            }
            int   sampleRate = 44100;
            float duration   = TakeoverBootstrap.CfgTakeoverDuration.Value + 4f; // outlast the sequence
            int   samples    = (int)(sampleRate * duration);
            float[] data     = new float[samples];
            float phase1 = 0f, phase2 = 0f;

            // One-pole low-pass for the hiss layer: y += a * (x - y).
            // coef ≈ 2π * fc / fs; for fc ≈ 500 Hz at 44100: 0.0712.
            float lpState = 0f;
            const float lpCoef = 0.0712f;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                phase1 += 55f  / sampleRate;   // A1 — deep bass
                phase2 += 82.5f / sampleRate;  // E2 — ominous fifth

                float bass = Mathf.Sin(phase1 * 2f * Mathf.PI) * 0.5f
                           + Mathf.Sin(phase2 * 2f * Mathf.PI) * 0.3f;

                // Mid-band filtered noise — "dead ship" wind/hiss.
                float white = UnityEngine.Random.value * 2f - 1f;
                lpState += lpCoef * (white - lpState);
                // Slow 0.4 Hz amplitude wobble on the hiss so it breathes.
                float hissAmp = 0.35f + 0.25f * Mathf.Sin(t * duration * 2f * Mathf.PI * 0.4f);
                float hiss    = lpState * hissAmp;

                float wave  = bass + hiss;

                // Slow amplitude pulse on the whole bed (~1.5 Hz)
                float pulse = 0.7f + 0.3f * Mathf.Sin(t * duration * 2f * Mathf.PI * 1.5f);

                // Fade in 0.5s, fade out 1.5s
                float env = 1f;
                if (i < sampleRate * 0.5f)
                    env = (float)i / (sampleRate * 0.5f);
                if (i > samples - (int)(sampleRate * 1.5f))
                    env = (float)(samples - i) / (sampleRate * 1.5f);

                data[i] = wave * pulse * env * 0.5f;
            }

            var clip = AudioClip.Create("Y4NGZ_Drone", samples, 1, sampleRate, false);
            clip.SetData(data, 0);

            var droneGO = new GameObject("Y4NGZ_Drone");
            DontDestroyOnLoad(droneGO);
            _droneSource = droneGO.AddComponent<AudioSource>();
            if (_droneSource == null)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] StartDrone: AddComponent<AudioSource> returned null.");
                return;
            }
            _droneSource.spatialBlend = 0f;   // 2D — must be 0 or orbit has no 3D listener
            _droneSource.volume       = 0.7f;
            _droneSource.clip         = clip;
            _droneSource.loop         = false;
            if (_droneSource.clip == null)
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] StartDrone: clip not assigned to source.");
            _droneSource.Play();
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] StartDrone: playing '{clip.name}' len={clip.length:F2}s " +
                $"spatial={_droneSource.spatialBlend:F2} vol={_droneSource.volume:F2} isPlaying={_droneSource.isPlaying}");
        }

        // ── Takeover soundtrack ───────────────────────────────────────────────
        //
        // Started immediately after SetupVideo and before any bed layer, so a
        // Replace never briefly plays what it is about to silence. It loops for
        // the whole takeover and deliberately does NOT influence the hold length:
        // HoldForWholeVideo keys off the picture player only.
        //
        // The plan is a promise, not playback. A local clip must actually be playing
        // when it is started (checked before the whine and the alarm, so a clip that will not
        // play costs nothing); a VideoPlayer source has SoundtrackStartupSeconds to prepare
        // with an enabled audio track routed to our source. Whatever fails, then or later,
        // goes through FailSoundtrack: the soundtrack is stopped and muted, Replace ends, and
        // the drone and voices it held back start once.

        private void StartSoundtrack()
        {
            _soundtrackStartedAt = Time.time;
            switch (_soundtrackPlan.Kind)
            {
                case TakeoverSoundtrackKind.None:
                    return;

                case TakeoverSoundtrackKind.LocalClip:
                {
                    AudioClip clip = _soundtrackPlan.Clip;
                    if (clip == null)
                    {
                        FailSoundtrack("its decoded clip was destroyed before it could start");
                        return;
                    }
                    AudioSource source = EnsureSoundtrackSource();
                    if (source == null)
                    {
                        FailSoundtrack("no audio source could be created for it");
                        return;
                    }
                    source.clip = clip;
                    source.loop = true;
                    source.Play();
                    if (!source.isPlaying)
                    {
                        FailSoundtrack($"'{clip.name}' did not start playing");
                        return;
                    }
                    _soundtrackConfirmed = true;
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager] StartSoundtrack: playing '{clip.name}' ({clip.length:F2}s) "
                        + $"mode={_soundtrackPlan.Mode} vol={_soundtrackPlan.Volume:F2}.");
                    _soundtrackCoroutine = StartCoroutine(WatchSoundtrack());
                    return;
                }

                case TakeoverSoundtrackKind.ReuseVideoTrack:
                {
                    // SetupVideoForUrl bound the picture player's track to our source. If the
                    // media never became a configured URL source (a cache miss handing the
                    // screen to the default video), nothing bound it and there is no soundtrack.
                    if (!_usingConfiguredVideoSource)
                    {
                        FailSoundtrack("the takeover video it shares is not playing, so there is no track to reuse");
                        return;
                    }
                    TakeoverBootstrap.Log.LogInfo(
                        $"[TakeoverManager] StartSoundtrack: reusing the takeover video's own audio track "
                        + $"(mode={_soundtrackPlan.Mode} vol={_soundtrackPlan.Volume:F2}); waiting for it to prepare.");
                    _soundtrackCoroutine = StartCoroutine(WatchSoundtrack());
                    return;
                }

                case TakeoverSoundtrackKind.YoutubeCached:
                {
                    AudioSource source = EnsureSoundtrackSource();
                    if (source == null)
                    {
                        FailSoundtrack("no audio source could be created for it");
                        return;
                    }
                    try
                    {
                        // 4x4: the picture is never shown, but a RenderTexture render mode is
                        // the only one that does not need a camera or a material.
                        _soundtrackDummyRT = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32);
                        _soundtrackDummyRT.Create();

                        _soundtrackPlayer = gameObject.AddComponent<VideoPlayer>();
                        _soundtrackPlayer.playOnAwake = false;
                        _soundtrackPlayer.source = VideoSource.Url;
                        _soundtrackPlayer.url = new Uri(_soundtrackPlan.ResolvedPath).AbsoluteUri;
                        _soundtrackPlayer.renderMode = VideoRenderMode.RenderTexture;
                        _soundtrackPlayer.targetTexture = _soundtrackDummyRT;
                        _soundtrackPlayer.isLooping = true;
                        _soundtrackPlayer.skipOnDrop = true;
                        _soundtrackPlayer.waitForFirstFrame = false;
                        _soundtrackPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                        _soundtrackPlayer.controlledAudioTrackCount = 1;
                        _soundtrackPlayer.EnableAudioTrack(0, true);
                        _soundtrackPlayer.SetTargetAudioSource(0, source);
                        // Deliberately NOT HardenAndPrepare: that helper zeroes audio tracks
                        // when the mode is None and re-subscribes the PICTURE player's error and
                        // prepare handlers, both of which are wrong for this player.
                        _soundtrackPlayer.errorReceived -= OnSoundtrackErrorReceived;
                        _soundtrackPlayer.errorReceived += OnSoundtrackErrorReceived;
                        _soundtrackPlayer.Prepare();
                        _soundtrackPlayer.Play();
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager] StartSoundtrack: driving the cached soundtrack video's audio track "
                            + $"(mode={_soundtrackPlan.Mode} vol={_soundtrackPlan.Volume:F2}); waiting for it to prepare.");
                    }
                    catch (Exception ex)
                    {
                        FailSoundtrack($"the hidden soundtrack player failed to start ({ex.GetType().Name}: {ex.Message})");
                        return;
                    }
                    _soundtrackCoroutine = StartCoroutine(WatchSoundtrack());
                    return;
                }
            }
        }

        /// <summary>
        /// Confirms a VideoPlayer-driven soundtrack within
        /// <see cref="Y4NGZCompany.Core.TakeoverAudioPolicy.SoundtrackStartupSeconds"/>, then keeps
        /// a local clip playing for the rest of the takeover. Never logs per tick, never retries a
        /// failure: anything it cannot fix goes to <see cref="FailSoundtrack"/> once. A takeover
        /// held open by <c>HoldForWholeVideo</c> can outlast a short track, which is why a stopped
        /// local source is restarted.
        /// </summary>
        private IEnumerator WatchSoundtrack()
        {
            while (_takeoverActive && _audioBedOpen && _soundtrackPlan.Active)
            {
                if (!_soundtrackConfirmed)
                {
                    string failure = CheckSoundtrackStartup(out bool confirmed);
                    if (failure != null)
                    {
                        FailSoundtrack(failure);
                        yield break;
                    }
                    if (confirmed)
                    {
                        _soundtrackConfirmed = true;
                        TakeoverBootstrap.Log.LogInfo(
                            $"[TakeoverManager] Soundtrack confirmed after {Time.time - _soundtrackStartedAt:F1}s: "
                            + $"the {(_soundtrackPlan.Kind == TakeoverSoundtrackKind.ReuseVideoTrack ? "takeover video's" : "cached soundtrack video's")} "
                            + "audio track is prepared and routed.");
                    }
                    else if (Time.time - _soundtrackStartedAt >= Y4NGZCompany.Core.TakeoverAudioPolicy.SoundtrackStartupSeconds)
                    {
                        FailSoundtrack(
                            $"its video did not prepare an audio track within {Y4NGZCompany.Core.TakeoverAudioPolicy.SoundtrackStartupSeconds:F0}s");
                        yield break;
                    }
                    yield return SoundtrackStartupPoll;
                    continue;
                }

                if (_soundtrackPlan.Kind == TakeoverSoundtrackKind.LocalClip
                    && _soundtrackSource != null
                    && !_soundtrackSource.isPlaying)
                {
                    _soundtrackSource.Play();
                    if (!_soundtrackSource.isPlaying)
                    {
                        FailSoundtrack("the local soundtrack stopped and would not restart");
                        yield break;
                    }
                }
                yield return SoundtrackPlayingPoll;
            }
        }

        /// <summary>
        /// Null while the source is still starting or once it is confirmed; otherwise why it
        /// can never play. "Confirmed" for a VideoPlayer means prepared, with an audio track,
        /// that track enabled and routed to the soundtrack source. A volume of 0 still confirms.
        /// </summary>
        private string CheckSoundtrackStartup(out bool confirmed)
        {
            confirmed = false;
            switch (_soundtrackPlan.Kind)
            {
                case TakeoverSoundtrackKind.LocalClip:
                    if (_soundtrackSource == null) return "its audio source is gone";
                    confirmed = _soundtrackSource.isPlaying;
                    return null;
                case TakeoverSoundtrackKind.YoutubeCached:
                    return CheckSoundtrackPlayer(_soundtrackPlayer, out confirmed);
                case TakeoverSoundtrackKind.ReuseVideoTrack:
                    if (!_usingConfiguredVideoSource)
                        return "the takeover video it shares fell back to the default video";
                    return CheckSoundtrackPlayer(_videoPlayer, out confirmed);
                default:
                    return null;
            }
        }

        private string CheckSoundtrackPlayer(VideoPlayer player, out bool confirmed)
        {
            confirmed = false;
            if (player == null) return "its video player is gone";
            if (!player.isPrepared) return null;
            if (player.audioTrackCount == 0) return "its video has no audio track";
            if (!player.IsAudioTrackEnabled(0)) return "its video's audio track is disabled";
            if (player.audioOutputMode != VideoAudioOutputMode.AudioSource
                || _soundtrackSource == null
                || player.GetTargetAudioSource(0) != _soundtrackSource)
                return "its video's audio is not routed to the soundtrack";
            confirmed = true;
            return null;
        }

        /// <summary>
        /// The one way out of a soundtrack that does not play. Idempotent: the first call
        /// drops the plan, so a second error, a timeout and a fallback swap arriving together
        /// recover once. The source is stopped and muted (a VideoPlayer that prepares late can
        /// no longer be heard), the hidden player is disposed, and — only while the takeover's
        /// audio is still open — the drone and the voices that Replace held back start now.
        /// The whine and the alarm are never started late.
        /// </summary>
        private void FailSoundtrack(string reason)
        {
            if (!_soundtrackPlan.Active) return;
            bool wasReplacing = _soundtrackPlan.Silences;
            TakeoverBootstrap.Log.LogWarning(
                $"[TakeoverManager] Soundtrack failed: {reason}. "
                + (wasReplacing
                    ? "Leaving Replace: the drone and voice lines play for the rest of this takeover."
                    : "The takeover audio continues without it."));

            StopSoundtrack(null);
            if (_soundtrackSource != null) _soundtrackSource.mute = true;
            DisposeSoundtrackPlayer();
            _soundtrackPlan = default;
            _soundtrackConfirmed = false;

            if (!_takeoverActive || !_audioBedOpen) return;
            if (_droneSuppressed)
            {
                _droneSuppressed = false;
                if (_droneSource == null) StartDrone();
            }
            if (_mumbleSuppressed)
            {
                _mumbleSuppressed = false;
                StartMumble();
            }
        }

        /// <summary>
        /// Stops playback only. Destruction is RestoreAll's, so the CRT transition can silence
        /// the soundtrack the same way it silences the alarm and the drone without racing the
        /// teardown that follows it.
        /// </summary>
        private void StopSoundtrack(string reason)
        {
            if (_soundtrackCoroutine != null) { StopCoroutine(_soundtrackCoroutine); _soundtrackCoroutine = null; }
            if (_soundtrackPlayer != null) { try { _soundtrackPlayer.Stop(); } catch { /* harmless: FailSoundtrack disposes it, RestoreAll destroys it */ } }
            if (_soundtrackSource != null) { try { _soundtrackSource.Stop(); } catch { /* harmless: FailSoundtrack mutes it, RestoreAll destroys it */ } }
            if (!string.IsNullOrEmpty(reason) && _soundtrackPlan.Active)
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] StopSoundtrack: {reason}.");
        }

        /// <summary>
        /// The hidden soundtrack VideoPlayer and its dummy RenderTexture. Order matters: the
        /// player must let go of the RT before the RT is released.
        /// </summary>
        private void DisposeSoundtrackPlayer()
        {
            if (_soundtrackPlayer != null)
            {
                try { _soundtrackPlayer.Stop(); } catch { /* harmless: the player is destroyed below */ }
                _soundtrackPlayer.errorReceived -= OnSoundtrackErrorReceived;
                Destroy(_soundtrackPlayer);
                _soundtrackPlayer = null;
            }
            if (_soundtrackDummyRT != null)
            {
                _soundtrackDummyRT.Release();
                Destroy(_soundtrackDummyRT);
                _soundtrackDummyRT = null;
            }
        }

        private AudioSource EnsureSoundtrackSource()
        {
            if (_soundtrackSource != null) return _soundtrackSource;

            var go = new GameObject("Y4NGZ_Soundtrack");
            DontDestroyOnLoad(go);
            _soundtrackSource = go.AddComponent<AudioSource>();
            if (_soundtrackSource == null)
            {
                TakeoverBootstrap.Log.LogWarning(
                    "[TakeoverManager] EnsureSoundtrackSource: AddComponent<AudioSource> returned null.");
                Destroy(go);
                return null;
            }

            // 2D and unfiltered on purpose: the soundtrack is the score, not a diegetic sound,
            // and the mumble filter chain would ruin it.
            _soundtrackSource.spatialBlend = 0f;
            _soundtrackSource.volume = _soundtrackPlan.Volume;
            _soundtrackSource.loop = true;
            _soundtrackSource.playOnAwake = false;
            return _soundtrackSource;
        }

        /// <summary>
        /// Mandatory, not defensive: an N-edition or Media Foundation-less profile cannot open
        /// the cached mp4 at all, and without this the soundtrack would simply be absent with
        /// no explanation. An error from a player this takeover no longer owns is
        /// ignored; one from the current player fails the soundtrack, which under Replace
        /// brings the drone and voices back rather than leaving the takeover silent.
        /// </summary>
        private void OnSoundtrackErrorReceived(VideoPlayer source, string message)
        {
            if (source == null || source != _soundtrackPlayer) return;
            FailSoundtrack($"the soundtrack video reported an error: {message}");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 4 — Mumble Audio
        // ─────────────────────────────────────────────────────────────────────

        // Starts the voice loop at most once per takeover. RestoreAll clears the handle.
        private void StartMumble()
        {
            if (_mumbleCoroutine != null || _mumbleSource != null) return;
            _mumbleCoroutine = StartCoroutine(PlayMumbleSequence());
        }

        private IEnumerator PlayMumbleSequence()
        {
            // Pool is chosen once per takeover: an override that finishes
            // decoding mid-sequence waits for the next takeover rather than
            // swapping voices halfway through this one.
            AudioClip[] mumbleClips = TakeoverBootstrap.MumbleClips;
            string mumbleSource = "bundle";
            // The voices this takeover's audio decision captured. A partial pool plays
            // only its ready files; the bundled voices play only when none was ready.
            if (_useQuotaProgressionPayload && _audio.Voices.Length > 0)
            {
                mumbleClips = _audio.Voices;
                mumbleSource = "config";
            }

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] PlayMumbleSequence: entered. MumbleClips.Length={mumbleClips.Length} (source={mumbleSource})");
            if (mumbleClips.Length == 0)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: no mumble clips loaded — yielding break.");
                yield break;
            }

            var sor = StartOfRound.Instance;
            if (sor == null)
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: StartOfRound.Instance is null — position will default.");

            // Dedicated AudioSource — separate from speakerAudioSource to avoid
            // competing with the game's orbital PA announcements.
            var mumbleGO = new GameObject("Y4NGZ_MumbleAudio");
            DontDestroyOnLoad(mumbleGO);
            _mumbleSource = mumbleGO.AddComponent<AudioSource>();
            if (_mumbleSource == null)
            {
                TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: AddComponent<AudioSource> returned null — abort.");
                yield break;
            }

            // Position at the ship speaker mount so it radiates from the ceiling.
            if (sor?.speakerAudioSource != null)
                mumbleGO.transform.position = sor.speakerAudioSource.transform.position;
            else if (sor != null)
                mumbleGO.transform.position = sor.transform.position;

            _mumbleSource.spatialBlend = 0f;    // 2D — heard equally throughout ship
            // Boost volume to compensate for the filtering that follows.
            _mumbleSource.volume       = Mathf.Min(TakeoverBootstrap.CfgMumbleVolume.Value * 1.6f, 1f);
            _mumbleSource.loop         = false;
            _mumbleSource.playOnAwake  = false;

            // ── Degraded-speaker filter chain ─────────────────────────────────
            // Together these recreate the sound of audio pushed through a cheap,
            // damaged ship intercom: narrow frequency band + light overdrive.

            // 1. High-pass at 300 Hz — old/small speakers can't reproduce deep bass.
            //    Removes the low-end weight that makes audio sound "clean".
            var hpf = mumbleGO.AddComponent<AudioHighPassFilter>();
            hpf.cutoffFrequency     = 300f;
            hpf.highpassResonanceQ  = 1.0f;

            // 2. Low-pass at 2200 Hz — cuts the top end down to telephone/intercom range.
            //    3500 Hz would be AM radio quality; 2200 Hz is more degraded.
            var lpf = mumbleGO.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency    = 2200f;
            lpf.lowpassResonanceQ  = 1.5f;  // slight resonance peak adds "buzz"

            // 3. Distortion at 0.3 — light overdrive gives speaker crackle.
            //    Keep this low (< 0.4) or the voice becomes unintelligible.
            var dist = mumbleGO.AddComponent<AudioDistortionFilter>();
            dist.distortionLevel   = 0.3f;

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] PlayMumbleSequence: source ready. spatial={_mumbleSource.spatialBlend:F2} " +
                $"vol={_mumbleSource.volume:F2} clips={mumbleClips.Length} (source={mumbleSource}). Entering loop.");

            // Keep playing random clips until the takeover sequence ends.
            // Short random gaps between clips simulate natural speech cadence.
            while (_takeoverActive && _mumbleSource != null && mumbleClips.Length > 0)
            {
                var clip = mumbleClips[UnityEngine.Random.Range(0, mumbleClips.Length)];
                if (clip == null)
                {
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] PlayMumbleSequence: picked null clip — skipping frame.");
                    yield return null;
                    continue;
                }

                _mumbleSource.clip = clip;
                _mumbleSource.Play();
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] PlayMumbleSequence: playing '{clip.name}' ({clip.length:F2}s) isPlaying={_mumbleSource.isPlaying}");

                // Wait for the clip to finish (bail early if sequence ended)
                float elapsed = 0f;
                while (elapsed < clip.length && _takeoverActive)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                if (!_takeoverActive || _mumbleSource == null) break;

                // Brief pause between clips (0.4–1.2 s)
                float gap = UnityEngine.Random.Range(0.4f, 1.2f);
                float gapElapsed = 0f;
                while (gapElapsed < gap && _takeoverActive)
                {
                    gapElapsed += Time.deltaTime;
                    yield return null;
                }
            }
        }

        // Short white-noise burst — the crackle of a TV between channels.
        private void PlayStaticBurst()
        {
            var clip = CRTStatic.CreateBurstClip();

            var go  = new GameObject("Y4NGZ_StaticBurst");
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume       = 0.5f;
            src.PlayOneShot(clip);
            Destroy(go, 1.5f);
        }
    }
}
