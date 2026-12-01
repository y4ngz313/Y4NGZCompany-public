using System;
using System.Collections;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal partial class TakeoverManager : MonoBehaviour
    {
        // ─────────────────────────────────────────────────────────────────────
        // Public API
        // ─────────────────────────────────────────────────────────────────────

        internal void BeginTakeover(bool skipOrbitDelay = false)
        {
            if (_takeoverActive) return;
            _useQuotaProgressionPayload = true;
            Y4NGZCompany.Core.QuotaProgressionRegistry.PrepareHostTakeoverPayload(DialoguePool);
            // The selection normally started decoding when the host built it or this
            // client received it. This covers a client that never received one and restarts any
            // load that was interrupted; it re-verifies nothing already prepared.
            Y4NGZCompany.Core.QuotaProgressionRegistry.EnsureTakeoverAudioPrepared(DialoguePool, this);
            _activeDialoguePool = DialoguePool;
            _onTakeoverFinished = null;
            if (_takeoverCoroutine != null) StopCoroutine(_takeoverCoroutine);
            _takeoverCoroutine = StartCoroutine(TakeoverSequence(
                skipOrbitDelay ? 0f : TakeoverBootstrap.CfgOrbitDelay.Value));
        }

        internal void ForceRestore(string reason)
        {
            if (!_takeoverActive)
            {
                RestoreHUD(immediate: true);
                return;
            }
            QuotaUnlockAnnouncement.ClearDebugReplay();
            TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] ForceRestore: {reason}");
            if (_takeoverCoroutine != null) { StopCoroutine(_takeoverCoroutine); _takeoverCoroutine = null; }
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }
            _onTakeoverFinished = null;
            _activeDialoguePool = DialoguePool;
            RestoreAll(immediate: true);

            // The coroutines whose tails clear this flag were just stopped, so nothing else
            // will. A stuck flag is a monitor-wall lease the arbiter reports as held forever,
            // and every later claimant queues behind a takeover that ended. Clearing it through
            // the property is what releases the wall, and this is the LAST abandonment path —
            // OnDestroy, disconnect and ShipLeave all arrive here.
            _takeoverActive = false;

            // A quota takeover stopped here never reaches OnTakeoverEnded, but the host
            // still owes its ceremony point, once - except at application quit, where the session
            // is ending and the point's effects would run against a game being torn down.
            if (!_applicationQuitting)
                Patches.OnTakeoverAbandoned();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Master Sequence
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator TakeoverSequence(float orbitDelay)
        {
            _takeoverActive = true;
            _mediaLengthPending = false;
            _mediaLengthSeconds = 0d;
            _soundtrackPlan = default;
            _soundtrackConfirmed = false;
            _audio = TakeoverAudioSnapshot.Empty;
            _audioBedOpen = false;
            _droneSuppressed = false;
            _mumbleSuppressed = false;

            // The common audio preparation window. Every quota takeover waits at least
            // TakeoverAudioPolicy.PreparationWindowSeconds before its first step, on every peer
            // and whatever is or is not loaded, and decides its audio once at that deadline. The
            // default Orbit Delay already covers it; a shorter one, or the debug skip-delay path,
            // is raised to it. It never extends the takeover itself.
            float preSequenceDelay = Y4NGZCompany.Core.TakeoverAudioPolicy.PreSequenceDelaySeconds(orbitDelay);
            if (preSequenceDelay > orbitDelay)
            {
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] Orbit Delay {Mathf.Max(0f, orbitDelay):F1}s is shorter than the "
                    + $"{preSequenceDelay:F1}s audio preparation window; starting after the window.");
            }

            if (preSequenceDelay > 0f)
                yield return new WaitForSeconds(preSequenceDelay);

            if (StartOfRound.Instance == null || !StartOfRound.Instance.inShipPhase)
            {
                _takeoverActive = false;
                // This exit never reaches OnTakeoverEnded either, so the host's ceremony
                // point is owed here exactly as on ForceRestore.
                TakeoverBootstrap.Log.LogInfo(
                    "[TakeoverManager] Takeover abandoned: the ship left orbit before it started.");
                Patches.OnTakeoverAbandoned();
                yield break;
            }

            // Mute the ship's speakerAudioSource so the game's orbital PA
            // announcement ("route the ship back to the company") doesn't talk
            // over our takeover. We restore its volume at the end.
            var sor = StartOfRound.Instance;
            if (sor.speakerAudioSource != null)
            {
                _savedSpeakerVolume = sor.speakerAudioSource.volume;
                sor.speakerAudioSource.volume = 0f;
                _speakerVolumeSaved = true;
            }

            float duration = TakeoverBootstrap.CfgTakeoverDuration.Value;
            float elapsed  = 0f;

            // The one audio decision. Whatever finished loading in the preparation window
            // is used and pinned; anything still loading or failed falls back for this takeover,
            // with one line saying which file and why, and keeps loading for the next. Nothing
            // decoded after this point changes this takeover.
            if (_useQuotaProgressionPayload)
                _audio = TakeoverAudioOverrides.Capture();

            // Start decoding here rather than at the monitor handoff.
            // Everything between this point and step 3 — the whine, the 1.5s
            // dim-lights ramp, the drone, the HUD hide — is free headroom for
            // the decoder, and none of it depends on video. Deliberately
            // AFTER the audio decision above, so a client whose media
            // selection landed late reads the same state that decision read.
            // OpenBodyCams is suppressed first for the reason step 3 gave: its
            // UpdateScreenMaterial must be off before any surface we are about
            // to drive is touched.
            // The soundtrack plan is resolved BEFORE SetupVideo because SetupVideoForUrl has to
            // know whether the picture player's own audio track IS the soundtrack, is muted by
            // one, or is unaffected. Quota takeovers only.
            _soundtrackPlan = _useQuotaProgressionPayload
                ? TakeoverSoundtrack.ResolvePlan(
                    Y4NGZCompany.Core.QuotaProgressionRegistry.GetSoundtrackPlan(),
                    Y4NGZCompany.Core.QuotaProgressionRegistry.GetCurrentPayload(DialoguePool).MediaFile,
                    _audio.Soundtrack)
                : default;
            _audioBedOpen = true;
            OpenBodyCamsCompat.Suppress();
            SetupVideo();
            StartSoundtrack();
            // Resolved AFTER SetupVideo, because the primary player and its RenderTexture
            // are what an extra player mirrors when its own source never decodes. Inactive
            // whenever MediaPerMonitor is blank, the host published nothing, or this peer resolved
            // fewer than two sources - in every one of those cases nothing below this line runs
            // and the takeover has a single source.
            _mediaPlan = _useQuotaProgressionPayload ? TakeoverMediaPlan.Resolve() : default;
            if (_mediaPlan.Active)
                SetupAdditionalMediaPlayers(
                    _mediaPlan, looping: Y4NGZCompany.Core.QuotaProgressionRegistry.LoopVideo);

            // Atmosphere: power-down whine as ship systems go dark
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: calling PlayPowerDownWhine.");
            PlayPowerDownWhine();

            // Step 1 — Dim lights + alarm with the red lamps + emergency flash. The lamps are found
            // before DimLights captures the ship lights and before PlayAlarm.
            FindAlarmLamps();
            if (TakeoverBootstrap.CfgDimLights.Value)
            {
                yield return StartCoroutine(DimLights());
                _flashCoroutine = StartCoroutine(FlashLightsLoop());
            }
            else
                PlayAlarm();

            // Atmosphere: ominous bass drone throughout sequence
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: calling StartDrone.");
            StartDrone();
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Seq: StartDrone returned. _droneSource={(_droneSource != null ? "OK" : "NULL")} " +
                $"clip={(_droneSource != null && _droneSource.clip != null ? _droneSource.clip.name : "<none>")} " +
                $"isPlaying={(_droneSource != null && _droneSource.isPlaying)}");

            // Step 2 — Hide HUD (no SetActive — avoids HUDAnimator blur)
            if (TakeoverBootstrap.CfgHideHUD.Value)
                HideHUD();

            // Step 3 — Take the monitors. The video was set up at the head of
            // the sequence (OpenBodyCams was suppressed there too, before its
            // UpdateScreenMaterial could replace material slot 2 on Cube.001
            // with its own HDRP/Unlit material and orphan our _BaseColorMap
            // write); all that is left here is a short courtesy wait.
            yield return StartCoroutine(PrimeVideoForDisplay());
            // Configured-video length can replace the fixed hold. It is
            // decided alongside the sequence, never in front of it: PrimeVideoForDisplay
            // hands over whether or not the decoder is ready, and VideoPlayer.length
            // only carries a real value once isPrepared is true.
            if (_useQuotaProgressionPayload
                && Y4NGZCompany.Core.QuotaProgressionRegistry.HoldForWholeVideo
                && _usingConfiguredVideoSource)
            {
                StartCoroutine(AdoptConfiguredMediaLength());
            }
            // Handed off immediately before the override: BeginExternalMonitorTakeover tells the
            // ship-systems monitors to stand down and hands them the takeover texture, so anything
            // but a same-frame handoff leaves their quota/deadline content on the wall (video prep
            // alone can take ~4.5s).
            ShipSystemsTakeoverBridge.BeginExternalMonitorTakeover(_renderTexture);
            OverrideMonitors();

            // Step 4 — Mumble audio through dedicated speaker AudioSource
            TakeoverBootstrap.Log.LogInfo("[TakeoverManager] Seq: starting PlayMumbleSequence coroutine.");
            // Replace silences the voices too; Mix and Off start them. A suppressed loop is
            // remembered, so a Replace that fails later can start it once.
            if (SoundtrackSilencesBed)
                _mumbleSuppressed = true;
            else
            StartMumble();

            // Step 5 — Typewriter dialogue
            var dialoguePool = _activeDialoguePool ?? DialoguePool;
            string passage;
            if (_useQuotaProgressionPayload)
                passage = Y4NGZCompany.Core.QuotaProgressionRegistry.GetCurrentPayload(DialoguePool).Dialogue;
            else
                passage = dialoguePool[UnityEngine.Random.Range(0, dialoguePool.Length)];
            StartCoroutine(ShowDialogue(passage));

            // Hold for the configured duration. While AdoptConfiguredMediaLength
            // is still waiting on the decoder the hold cannot end, because the
            // answer it is about to publish may be longer than the configured
            // duration; once it publishes, that length takes over.
            while (elapsed < duration || _mediaLengthPending)
            {
                if (_mediaLengthSeconds > 0d) duration = (float)_mediaLengthSeconds;
                elapsed += Time.deltaTime;
                yield return null;
            }

            // Stop emergency flash
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }

            // Step 6 — CRT channel-change transition
            yield return StartCoroutine(CRTTransition());

            // Step 7 — Restore
            yield return StartCoroutine(RestoreCoroutine());
            _takeoverActive = false;
            _takeoverCoroutine = null;

            var onFinished = _onTakeoverFinished;
            _onTakeoverFinished = null;
            _activeDialoguePool = DialoguePool;

            try { onFinished?.Invoke(); }
            catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] onFinished callback failed: {ex.Message}"); }

            RaiseTakeoverEnded();
        }

        // Fires only on normal completion paths, not from ForceRestore.
        private static void RaiseTakeoverEnded()
        {
            try { OnTakeoverEnded?.Invoke(); }
            catch (Exception ex) { TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] OnTakeoverEnded handler failed: {ex.Message}"); }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 6 — CRT Channel-Change Transition
        // ─────────────────────────────────────────────────────────────────────

        // Classic old-TV channel change: kill audio/dialogue → white phosphor
        // flash → static snow → black → then RestoreAll brings back the original
        // monitor content. Monitors stay black during the 1.5s light restore,
        // then pop back on — like the tube warming up again.
        private IEnumerator CRTTransition()
        {
            // Kill audio and dialogue — the "TV" is shutting off
            // Closed first, so a soundtrack failure from here on recovers nothing.
            _audioBedOpen = false;
            if (_dialogueCanvasGO != null) { Destroy(_dialogueCanvasGO); _dialogueCanvasGO = null; }
            // The handle stays set until RestoreAll, so nothing can start the loop again.
            if (_mumbleCoroutine != null) StopCoroutine(_mumbleCoroutine);
            if (_mumbleSource != null) _mumbleSource.Stop();
            if (_alarmSource != null) _alarmSource.Stop();
            if (_droneSource != null) _droneSource.Stop();
            // Before the first SetAllMonitorTexture below. A mirror loop still running
            // would blit the primary's picture back over the white/snow/black frames.
            StopAdditionalMediaPlayback();
            StopSoundtrack("CRT transition");

            var white = CRTStatic.CreateSolidTexture(Color.white);
            var black = CRTStatic.CreateSolidTexture(Color.black);
            var noise = CRTStatic.CreateNoiseTexture(256, 256);

            // Static burst audio — TV snow sound
            PlayStaticBurst();

            // White phosphor flash
            SetAllMonitorTexture(white);
            yield return new WaitForSeconds(0.06f);

            // Static / snow
            SetAllMonitorTexture(noise);
            yield return new WaitForSeconds(0.25f);

            // Black (tube off)
            SetAllMonitorTexture(black);
            yield return new WaitForSeconds(0.15f);

            // Delayed cleanup — textures stay valid through RestoreAll
            Destroy(white, 5f);
            Destroy(black, 5f);
            Destroy(noise, 5f);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 7 — Restore
        // ─────────────────────────────────────────────────────────────────────

        private IEnumerator RestoreCoroutine()
        {
            if (TakeoverBootstrap.CfgDimLights.Value && _savedLights.Count > 0)
                yield return StartCoroutine(RestoreLights());
            RestoreAll(immediate: false);
        }

        private void RestoreAll(bool immediate)
        {
            var sor = StartOfRound.Instance;

            // Restore HUD (alpha-based — no animator triggered)
            RestoreHUD(immediate);

            // Restore top monitor UI components. Not gated on StartOfRound —
            // the list holds direct component references (vanilla + clones), so
            // it must unwind even if the round object has already gone away.
            try
            {
                foreach (var (graphic, wasEnabled) in _disabledMonitorGraphics)
                    SetEnabled(graphic, wasEnabled);
            }
            catch (Exception ex)
            {
                WarnFailedOnce("Restoring the quota and deadline monitor graphics", "some may stay hidden", ex);
            }
            _disabledMonitorGraphics.Clear();

            // Restore video reel
            if (sor != null)
            {
                try
                {
                    var vr = sor.screenLevelVideoReel;
                    if (vr != null)
                    {
                        vr.Stop();
                        vr.clip      = _savedVideoClip;
                        vr.isLooping = _savedVideoLooping;
                        if (_savedVideoPlaying && _savedVideoClip != null) vr.Play();
                    }
                    SetEnabled(sor.screenLevelDescription, _levelDescWasEnabled);
                }
                catch (Exception ex)
                {
                    WarnFailedOnce("Restoring the moon video reel and description", "that monitor may stay blank", ex);
                }
            }

            // Restore the MapScreenVideo RawImage
            if (_videoReelRawImage != null)
            {
                try { _videoReelRawImage.texture = _savedVideoReelTexture; }
                catch (Exception ex)
                {
                    WarnFailedOnce("Restoring the map screen's video image", "it may keep the takeover picture", ex);
                }
                _videoReelRawImage    = null;
                _savedVideoReelTexture = null;
            }

            // Detach top-monitor overlays synchronously. Object.Destroy is
            // deferred until end-of-frame; leaving an enabled RawImage bound
            // to the soon-to-be-released takeover RT produces the bright-green
            // rectangles seen during restore.
            foreach (var img in _topMonitorOverlayImages)
            {
                if (img == null) continue;
                try
                {
                    img.enabled = false;
                    img.texture = null;
                    img.gameObject.SetActive(false);
                    Destroy(img.gameObject);
                }
                catch (Exception ex)
                {
                    WarnFailedOnce("Removing a top-monitor overlay", "it may stay over its monitor", ex);
                }
            }
            _topMonitorOverlayImages.Clear();

            if (_generalImprovementsLeaseCoroutine != null)
            {
                StopCoroutine(_generalImprovementsLeaseCoroutine);
                _generalImprovementsLeaseCoroutine = null;
            }
            _generalImprovementsMonitorLease?.Release();
            _generalImprovementsMonitorLease = null;

            // Re-enable ManualCameraRenderer components BEFORE restoring textures.
            // Order matters: the MCR's OnEnable/Update sets material.mainTexture back to
            // its camera's RT. If we restore textures first, the MCR's next frame
            // overwrites them anyway. Re-enabling first, then force-restoring
            // non-MCR textures below, gives MCR-driven meshes their live camera feed
            // back and leaves other meshes with their original textures.
            foreach (var (component, wasEnabled) in _disabledComponents)
            {
                try { if (component != null) component.enabled = wasEnabled; }
                catch (Exception ex)
                {
                    WarnFailedOnce("Re-enabling a monitor's ManualCameraRenderer", "its camera feed may not come back", ex);
                }
            }
            _disabledComponents.Clear();

            // Restore all monitor materials (runs after MCR re-enable so MCR-owned
            // meshes get a final pass from the live camera, not our saved stub).
            foreach (var (r, origTex) in _overriddenRenderers)
            {
                try
                {
                    if (r == null) continue;
                    var mats = r.materials;
                    if (r.sharedMaterial != null) r.sharedMaterial.mainTexture = origTex;

                    _savedHDRPState.TryGetValue(r, out var savedSlots);
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        // Only restore slots we actually overrode. Frame/chassis
                        // slots were skipped on apply — leave them alone.
                        if (savedSlots == null || i >= savedSlots.Length) continue;
                        var s = savedSlots[i];
                        if (!s.overridden) continue;

                        // Restore the per-slot mainTexture (camera RT for slot
                        // 1/2 — mapTexture / shipScreen1 / shipScreen2). Using
                        // the renderer-level origTex here would clobber slot
                        // 1/2 with the slot-0 ComputerTerminalTexture and
                        // leave the camera screens scrambled after restore.
                        TakeoverScreenPaint.SetTextures(m, s.mainTex, s.baseColor, s.unlitColor, s.emissive);
                        TakeoverScreenPaint.SetEmission(m, s.emissiveColor, s.hadEmissionKW, s.hadEmissiveMapKW);
                    }
                    r.SetPropertyBlock(null);
                }
                catch (Exception ex)
                {
                    WarnFailedOnce("Restoring a monitor's materials", "its screen may keep the takeover picture", ex);
                }
            }
            _overriddenRenderers.Clear();
            _savedHDRPState.Clear();

            // Snap lights if immediate
            if (immediate)
            {
                foreach (var (l, origI, origC) in _savedLights)
                {
                    try { if (l != null) { l.intensity = origI; l.color = origC; } }
                    catch (Exception ex)
                    {
                        WarnFailedOnce("Restoring a ship light", "it may stay dimmed", ex);
                    }
                }
                _savedLights.Clear();
            }

            // Restore speaker volume
            if (_speakerVolumeSaved && sor?.speakerAudioSource != null)
            {
                sor.speakerAudioSource.volume = _savedSpeakerVolume;
                _speakerVolumeSaved = false;
            }

            // MCR re-enable already happened before texture restore (see above).

            // Stop flash if still running (safety — normally stopped before CRT)
            if (_flashCoroutine != null) { StopCoroutine(_flashCoroutine); _flashCoroutine = null; }

            // Stop MapScreenVideo pin-blit so the VP can resume naturally
            if (_mapBlitCoroutine != null) { StopCoroutine(_mapBlitCoroutine); _mapBlitCoroutine = null; }
            _mapScreenRT = null;

            // Destroy temp objects
            if (_videoFallbackCoroutine != null) { StopCoroutine(_videoFallbackCoroutine); _videoFallbackCoroutine = null; }
            if (_signalLostCoroutine != null) { StopCoroutine(_signalLostCoroutine); _signalLostCoroutine = null; }
            DestroySignalLostFrames();
            _usingConfiguredVideoSource = false;
            if (_videoPlayer != null)
            {
                _videoPlayer.errorReceived    -= OnVideoErrorReceived;
                _videoPlayer.prepareCompleted -= OnVideoPrepareCompleted;
                Destroy(_videoPlayer);
                _videoPlayer = null;
            }
            // Closed before anything below can raise a player event, so no failure from
            // here on starts a bed layer: ForceRestore never revives audio.
            _audioBedOpen = false;
            _droneSuppressed = false;
            _mumbleSuppressed = false;
            _soundtrackConfirmed = false;
            // Order matters: the hidden player must let go of the dummy RT before the RT
            // is released, and the AudioSource must outlive the player that targets it.
            if (_soundtrackCoroutine != null) { StopCoroutine(_soundtrackCoroutine); _soundtrackCoroutine = null; }
            DisposeSoundtrackPlayer();
            if (_soundtrackSource != null) { Destroy(_soundtrackSource.gameObject); _soundtrackSource = null; }
            _soundtrackPlan = default;
            if (_mumbleCoroutine != null) { StopCoroutine(_mumbleCoroutine); _mumbleCoroutine = null; }
            if (_alarmSource  != null) { Destroy(_alarmSource.gameObject); _alarmSource = null; }
            if (_droneSource  != null) { Destroy(_droneSource.gameObject); _droneSource = null; }
            if (_mumbleSource != null) { Destroy(_mumbleSource.gameObject); _mumbleSource = null; }
            // Nothing plays this takeover's clips any more; the next preparation may evict
            // them.
            _audio = TakeoverAudioSnapshot.Empty;
            TakeoverAudioOverrides.ReleaseCapture();
            if (_dialogueCanvasGO != null) { Destroy(_dialogueCanvasGO); _dialogueCanvasGO = null; }
            // Restore OpenBodyCams first, preserving its original ordering
            // relative to the physical-surface bridge. Both must detach from
            // takeover state before that render texture is released.
            OpenBodyCamsCompat.Restore();
            // Claim-owned ticker/fuel surfaces must restore their saved feed
            // bindings before the takeover RT is released. A released RT is
            // rendered as bright green by Unity.
            ShipSystemsTakeoverBridge.EndExternalMonitorTakeover();
            // After the bridge has let go, for the same reason the primary RT below waits
            // for it - a released RenderTexture renders as bright green on anything still
            // bound to it.
            DestroyAdditionalMediaPlayers();
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
            if (_customImageTexture != null)
            {
                Destroy(_customImageTexture);
                _customImageTexture = null;
            }
            _savedVideoClip = null;

        }
    }
}
