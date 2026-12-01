using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal partial class TakeoverManager : MonoBehaviour
    {
        // ─────────────────────────────────────────────────────────────────────
        // Step 3 — Video + Monitors
        // ─────────────────────────────────────────────────────────────────────

        // The media value SetupVideo handed the configured player, the key the media notice
        // reports it under if that player never prepares.
        private string _configuredMediaSource;

        private void SetupVideo()
        {
            if (_useQuotaProgressionPayload)
            {
                var payload = Y4NGZCompany.Core.QuotaProgressionRegistry.GetCurrentPayload(DialoguePool);
                // A blank media value is the built-in video, which needs no notice.
                if (!string.IsNullOrWhiteSpace(payload.MediaFile))
                {
                    var source = Y4NGZCompany.Core.QuotaProgressionRegistry.HoldsHostPayloadFor(payload.Quota)
                        ? Y4NGZCompany.Core.TakeoverMediaSource.Host
                        : Y4NGZCompany.Core.TakeoverMediaSource.OwnPick;
                    if (Y4NGZCompany.Core.QuotaProgressionRegistry.TryResolveTakeoverMedia(payload.MediaFile, payload.MediaHash,
                            source, out string path, out Y4NGZCompany.Core.TakeoverMediaProblem problem, out string reason))
                    {
                        string extension = System.IO.Path.GetExtension(path);
                        if (extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
                        {
                            _configuredMediaSource = payload.MediaFile;
                            SetupVideoForUrl(path, looping: Y4NGZCompany.Core.QuotaProgressionRegistry.LoopVideo);
                            return;
                        }
                        if (SetupImage(path, payload.MediaFile)) return;
                    }
                    else
                    {
                        TakeoverMediaNoticeHub.Report(payload.MediaFile, problem, Y4NGZCompany.Core.TakeoverMediaRole.Video, reason);
                    }
                }
            }
            SetupDefaultVideo();
        }

        // The takeover's own video: the loose y4ngz_monitor_takeover.mp4 deployed
        // beside this plugin, played through VideoPlayer.url. Without the file
        // the monitors carry CRT static from the start; the warning
        // TakeoverBootstrap.ResolveTakeoverVideoPath printed at load is the only
        // line that says so.
        //
        // Deliberately NOT marked as a configured source: _usingConfiguredVideoSource
        // drives the watchdog's swap to this video, and the default video has
        // nothing behind it to swap to.
        private void SetupDefaultVideo()
        {
            string loosePath = TakeoverBootstrap.TakeoverVideoPath;
            if (!string.IsNullOrEmpty(loosePath))
            {
                SetupVideoForUrl(loosePath, looping: true, configuredSource: false);
                return;
            }

            _usingConfiguredVideoSource = false;
            EnsureRenderTexture();
            StartSignalLostStatic();
        }

        // The RT outlives every VideoPlayer swap. Downstream state — the GI
        // property-block lease, the MapScreenVideo blit loop, the RawImage
        // redirect and every material write — is bound to this texture by
        // identity, so replacing the player without replacing the texture
        // means a fallback needs no rebinding anywhere.
        private void EnsureRenderTexture()
        {
            if (_renderTexture != null) return;

            _renderTexture = CreateMonitorRenderTexture();
        }

        /// <summary>
        /// One 1080p ARGB32 monitor render texture, cleared to black.
        ///
        /// <para>Cleared up front because an uncleared RT can read as bright green, and every
        /// surface bound to it can legitimately be drawn before the first decoded frame lands.
        /// That must look like a dark screen, not a fault. Shared with the extra media players
        /// so a second texture cannot quietly acquire different clear behaviour.</para>
        /// </summary>
        private RenderTexture CreateMonitorRenderTexture()
        {
            var texture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32);
            texture.Create();
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = texture;
                GL.Clear(true, true, Color.black);
            }
            catch (Exception ex)
            {
                WarnFailedOnce("Clearing a takeover render texture", "its screens may show green until the first frame", ex);
            }
            finally { RenderTexture.active = previous; }
            return texture;
        }

        private void SetupVideoForUrl(string path, bool looping, bool configuredSource = true)
        {
            EnsureRenderTexture();
            _usingConfiguredVideoSource = configuredSource;
            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            // Before the source: a player given its url while playOnAwake is still true starts
            // by itself and never feeds the AudioSource routed below, whatever is set afterwards;
            // with playOnAwake off first, the player is heard and starts only at
            // PrimeVideoForDisplay's Play().
            _videoPlayer.playOnAwake = false;
            _videoPlayer.source = VideoSource.Url;
            _videoPlayer.url = path;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _renderTexture;
            _videoPlayer.isLooping = looping;
            if (configuredSource && _soundtrackPlan.Kind == TakeoverSoundtrackKind.ReuseVideoTrack)
            {
                // The soundtrack link and the media link are the same video. Bind this
                // player's own track to the soundtrack source instead of opening the file twice.
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                _videoPlayer.controlledAudioTrackCount = 1;
                // Enabled explicitly, because WatchSoundtrack confirms the soundtrack only
                // on a prepared, enabled track routed to its source.
                _videoPlayer.EnableAudioTrack(0, true);
                _videoPlayer.SetTargetAudioSource(0, EnsureSoundtrackSource());
            }
            else
            {
                // Media audio is a property of USER-CONFIGURED media. The default
                // takeover video is scored by the mumble/alarm/drone layer this class
                // already drives, and letting its own track through would double it.
                // Precedence: a playing soundtrack mutes the media's own track.
                _videoPlayer.audioOutputMode =
                    configuredSource
                    && Y4NGZCompany.Core.QuotaProgressionRegistry.PlayVideoSound
                    && !_soundtrackPlan.Active
                        ? VideoAudioOutputMode.Direct
                        : VideoAudioOutputMode.None;
            }
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Preparing {(configuredSource ? "configured" : "default")} MP4 "
                + $"'{System.IO.Path.GetFileName(path)}' through VideoPlayer.url.");
            HardenAndPrepare(_videoPlayer);
        }

        private bool SetupImage(string path, string mediaSource)
        {
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                if (bytes.Length > 32 * 1024 * 1024)
                {
                    TakeoverBootstrap.Log.LogWarning("[TakeoverManager] Configured image exceeds the 32 MB limit; using the default video.");
                    return false;
                }
                _customImageTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!_customImageTexture.LoadImage(bytes, markNonReadable: false))
                {
                    TakeoverMediaNoticeHub.Report(mediaSource, Y4NGZCompany.Core.TakeoverMediaProblem.CannotBeUsed,
                        Y4NGZCompany.Core.TakeoverMediaRole.Video, "it did not load as an image");
                    return false;
                }
                _customImageTexture.name = "Y4NGZ_CustomTakeoverImage";
                EnsureRenderTexture();
                Graphics.Blit(_customImageTexture, _renderTexture);
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Loaded configured image '{System.IO.Path.GetFileName(path)}'.");
                return true;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[TakeoverManager] Configured image failed: {ex.Message}");
                string reason = ex is System.IO.IOException || ex is UnauthorizedAccessException
                    ? "it could not be read (" + ex.Message + ")"
                    : "it did not load as an image";
                TakeoverMediaNoticeHub.Report(mediaSource, Y4NGZCompany.Core.TakeoverMediaProblem.CannotBeUsed,
                    Y4NGZCompany.Core.TakeoverMediaRole.Video, reason);
                return false;
            }
        }

        // ── Video decode hardening ────────────────────────────────────────────
        //
        // A decoder that never opens the media leaves the player at
        // `isPrepared=False frame=-1` for the whole sequence; that does not
        // mean decoding is merely slow. Unity reports the condition through
        // `errorReceived`, which this subscribes to; everything else below
        // closes the stall causes that produce this same silent symptom, all
        // of which are cheap and independent of one another:
        //
        //  • a carrier GameObject that is inactive or a disabled component —
        //    Prepare() on either is a silent no-op forever;
        //  • an audio track the player is nominally driving with no output —
        //    with VideoAudioOutputMode.None the track count must be zeroed
        //    explicitly or the media open can hang waiting on an audio sink;
        //  • timeReference/waitForFirstFrame settings that make the player
        //    wait on a clock that never advances.
        private void HardenAndPrepare(VideoPlayer player)
        {
            if (player == null) return;

            try
            {
                // Never let the player block on an audio sink we do not want.
                if (player.audioOutputMode == VideoAudioOutputMode.None)
                {
                    ushort tracks = player.audioTrackCount;
                    for (ushort i = 0; i < tracks; i++)
                        player.EnableAudioTrack(i, false);
                    player.controlledAudioTrackCount = 0;
                }

                player.skipOnDrop       = true;
                player.playbackSpeed    = 1f;
                player.timeReference    = VideoTimeReference.Freerun;
                // Do not gate the first presented frame on the player's own
                // readiness handshake; we drive presentation from the RT.
                player.waitForFirstFrame = false;

                player.errorReceived    -= OnVideoErrorReceived;
                player.errorReceived    += OnVideoErrorReceived;
                player.prepareCompleted -= OnVideoPrepareCompleted;
                player.prepareCompleted += OnVideoPrepareCompleted;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning(
                    $"[TakeoverManager] Video hardening failed: {ex.Message}");
            }

            LogVideoCarrierState("setup");
            IssuePrepare(player, "initial");
        }

        // Prepare() is only meaningful on an active carrier with an enabled
        // component. Verify — and repair — that before every issue, and say so
        // in one line when it was not true, because that is the difference
        // between "slow decoder" and "we asked a disabled component to work".
        private void IssuePrepare(VideoPlayer player, string reason)
        {
            if (player == null) return;

            try
            {
                if (!player.gameObject.activeInHierarchy)
                {
                    TakeoverBootstrap.Log.LogWarning(
                        "[TakeoverManager] Video cannot prepare: the carrier GameObject " +
                        $"'{player.gameObject.name}' is inactive. Reactivating it.");
                    player.gameObject.SetActive(true);
                }
                if (!player.enabled)
                {
                    TakeoverBootstrap.Log.LogWarning(
                        "[TakeoverManager] Video cannot prepare: the VideoPlayer component was " +
                        "disabled. Re-enabling it.");
                    player.enabled = true;
                }
                player.Prepare();
                TakeoverBootstrap.Log.LogInfo($"[TakeoverManager] Video Prepare() issued ({reason}).");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning(
                    $"[TakeoverManager] Video Prepare() ({reason}) threw: {ex.Message}");
            }
        }

        // Unity's own words for why the media would not open. This is the line
        // that tells a codec problem apart from a state problem.
        private void OnVideoErrorReceived(VideoPlayer source, string message)
        {
            TakeoverBootstrap.Log.LogError(
                $"[TakeoverManager] VideoPlayer error: {message} " +
                $"(clip='{(source != null && source.clip != null ? source.clip.name : "null")}' " +
                $"url='{(source != null ? source.url : string.Empty)}'). " +
                "This is why the takeover has no picture; the static fallback will carry the sequence.");
            // When this player's track IS the soundtrack, its error is the soundtrack's too.
            if (source != null && source == _videoPlayer && _soundtrackPlan.Kind == TakeoverSoundtrackKind.ReuseVideoTrack)
                FailSoundtrack($"the takeover video it shares reported an error: {message}");
        }

        private void OnVideoPrepareCompleted(VideoPlayer source)
        {
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Video prepared: {source?.width}x{source?.height} " +
                $"frames={source?.frameCount} audioTracks={source?.audioTrackCount}.");
        }

        private void LogVideoCarrierState(string site)
        {
            VideoPlayer player = _videoPlayer;
            if (player == null)
            {
                TakeoverBootstrap.Log.LogInfo($"[Diag/Video] carrier ({site}): no VideoPlayer.");
                return;
            }

            GameObject carrier = player.gameObject;
            VideoClip clip = player.clip;
            TakeoverBootstrap.Log.LogInfo(
                $"[Diag/Video] carrier ({site}): go='{carrier.name}' activeSelf={carrier.activeSelf} " +
                $"activeInHierarchy={carrier.activeInHierarchy} hideFlags={carrier.hideFlags} " +
                $"scene='{carrier.scene.name}' componentEnabled={player.enabled} " +
                $"players-on-carrier={carrier.GetComponents<VideoPlayer>().Length} " +
                $"source={player.source} audioOut={player.audioOutputMode} " +
                $"audioTracks={player.audioTrackCount} controlledTracks={player.controlledAudioTrackCount} " +
                $"clip='{(clip != null ? clip.name : "null")}' clipLen={(clip != null ? clip.length : 0d):F2} " +
                // The takeover player always plays a url, so the clip fields read null and zero.
                $"clipSize={(clip != null ? clip.width : 0)}x{(clip != null ? clip.height : 0)} " +
                $"clipFps={(clip != null ? clip.frameRate : 0f):F2} " +
                $"clipPath='{(clip != null ? clip.originalPath : string.Empty)}'");
        }

        // Prime the VideoPlayer for display WITHOUT holding the sequence
        // hostage to its prepare timeout. Play() is unconditional: it implies
        // Prepare(), so an unprepared player still starts decoding and the
        // picture appears the moment it is ready.
        private IEnumerator PrimeVideoForDisplay()
        {
            if (_videoPlayer == null) yield break;

            float elapsed = 0f;
            while (!_videoPlayer.isPrepared && elapsed < VideoPrimeGraceSeconds)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            bool prepared = _videoPlayer.isPrepared;
            _videoPlayer.Play();

            if (prepared)
            {
                // WaitForEndOfFrame so the render pipeline has flushed the
                // first decoded frame before the RT reaches monitor materials.
                yield return new WaitForEndOfFrame();
            }
            else
            {
                TakeoverBootstrap.Log.LogInfo(
                    "[TakeoverManager] Video is still decoding at monitor-handoff time; the sequence continues " +
                    "and the picture appears as soon as the first frame lands.");
            }

            if (_videoFallbackCoroutine != null) StopCoroutine(_videoFallbackCoroutine);
            _videoFallbackCoroutine = StartCoroutine(WatchVideoDecode(elapsed));
        }

        // Resolve the hold length from the configured media.
        //
        // Two things make this a coroutine. VideoPlayer.length is 0 until
        // isPrepared, and nothing in the sequence waits for prepare; and the
        // watchdog may hand the screen to the default video, whose length must
        // never become the hold. Watching _usingConfiguredVideoSource covers
        // both: SwapToDefaultVideo clears it, so a fallback leaves the
        // configured Takeover Duration standing.
        private IEnumerator AdoptConfiguredMediaLength()
        {
            _mediaLengthPending = true;
            _mediaLengthSeconds = 0d;

            float waited = 0f;
            while (_takeoverActive
                   && _usingConfiguredVideoSource
                   && _videoPlayer != null
                   && !_videoPlayer.isPrepared
                   && waited < MediaLengthPrepareGraceSeconds)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            if (_takeoverActive
                && _usingConfiguredVideoSource
                && _videoPlayer != null
                && _videoPlayer.isPrepared
                && _videoPlayer.length > 0.5d)
            {
                _mediaLengthSeconds = Mathf.Clamp((float)_videoPlayer.length, 3f, MediaLengthMaxSeconds);
                TakeoverBootstrap.Log.LogInfo(
                    $"[TakeoverManager] HoldForWholeVideo: holding for the configured video's "
                    + $"{_mediaLengthSeconds:F1}s (reported {_videoPlayer.length:F1}s after {waited:F1}s of prepare).");
            }
            else
            {
                TakeoverBootstrap.Log.LogInfo(
                    "[TakeoverManager] HoldForWholeVideo: no usable length from the configured video after "
                    + $"{waited:F1}s ({(_usingConfiguredVideoSource ? "still the configured source" : "fell back to the default video")}); "
                    + "keeping the configured Takeover Duration.");
            }

            _mediaLengthPending = false;
        }

        // Always-on decode watchdog. It never blocks the sequence; it escalates
        // in three steps, and every step is visible in the log:
        //   1. a configured source that has not decoded hands over to the
        //      default video (the RT is reused, so nothing needs rebinding);
        //   2. Prepare() is re-issued, with the carrier verified active and
        //      enabled first, and the carrier state dumped alongside;
        //   3. if nothing has decoded at all, the monitors go to CRT static
        //      rather than staying a black wall — a takeover that looks
        //      hijacked is a far better failure than one that looks broken.
        private IEnumerator WatchVideoDecode(float alreadyWaited)
        {
            float elapsed = alreadyWaited;
            float nextRetryAt = elapsed + PrepareRetrySeconds;
            bool swapped = false;

            while (_takeoverActive && elapsed < SignalLostAfterSeconds)
            {
                if (_videoPlayer != null && _videoPlayer.isPrepared)
                {
                    // Decoded after all. Make sure it is actually running and
                    // that no static is covering it.
                    if (!_videoPlayer.isPlaying) _videoPlayer.Play();
                    StopSignalLostStatic("the video decoded");
                    _videoFallbackCoroutine = null;
                    yield break;
                }

                if (!swapped
                    && _usingConfiguredVideoSource
                    && elapsed >= ConfiguredVideoFallbackSeconds)
                {
                    string seconds = ConfiguredVideoFallbackSeconds.ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
                    string reason = $"it did not start within {seconds} s";
                    if (!Y4NGZCompany.Core.YoutubeVideoResolver.IsYoutubeUrl(_configuredMediaSource))
                        reason += "; an MP4 that is not H.264 often cannot play";
                    TakeoverBootstrap.Log.LogWarning(
                        $"[TakeoverManager] Configured video did not start within {seconds} s; using the default takeover video.");
                    TakeoverMediaNoticeHub.Report(_configuredMediaSource, Y4NGZCompany.Core.TakeoverMediaProblem.CannotBeUsed,
                        Y4NGZCompany.Core.TakeoverMediaRole.Video, reason);
                    SwapToDefaultVideo();
                    swapped = true;
                    nextRetryAt = elapsed + PrepareRetrySeconds;
                }
                else if (elapsed >= nextRetryAt)
                {
                    LogVideoCarrierState("retry");
                    IssuePrepare(_videoPlayer, "watchdog retry");
                    if (_videoPlayer != null && !_videoPlayer.isPlaying) _videoPlayer.Play();
                    nextRetryAt = elapsed + PrepareRetrySeconds;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            _videoFallbackCoroutine = null;
            if (!_takeoverActive) yield break;
            if (_videoPlayer != null && _videoPlayer.isPrepared) yield break;

            LogVideoCarrierState("signal-lost");
            TakeoverBootstrap.Log.LogError(
                $"[TakeoverManager] No video frame decoded within {SignalLostAfterSeconds:F0}s. The monitors " +
                "are switching to CRT static so the takeover is not a black wall. If a 'VideoPlayer error' " +
                "line appears above, that is the authoritative reason; if none does, the decoder accepted the " +
                "media and never produced a frame.");
            StartSignalLostStatic();
        }

        // ───── Extra media players ─────
        //
        // Everything below is additive and reached only when a resolved plan is
        // active. The primary player keeps every asymmetric privilege:
        // it alone gets SwapToDefaultVideo, the media-length hold, the signal-
        // lost static, the map-screen blit, the bridge handoff and any media
        // audio. An extra player is a picture source and nothing else.

        /// <summary>
        /// Opens the extra decoders for a resolved plan. Player 0 is the primary that
        /// <see cref="SetupVideo"/> already built from the quota's own media, so the pool fills
        /// players 1..n-1. Rebinding the primary would move the media-length hold, the
        /// soundtrack's ReuseVideoTrack case and the configured-source watchdog onto a
        /// different file.
        /// </summary>
        private void SetupAdditionalMediaPlayers(TakeoverMediaPlan plan, bool looping)
        {
            if (!plan.Active) return;

            // The cap counts decoders, and the primary is a decoder, so the pool may open at
            // most cap-1 of them. A cap of 1 therefore opens none, which is the documented
            // "cap lower than pool" outcome rather than a special case.
            int extras = Math.Min(Math.Max(0, plan.MaxPlayers - 1), plan.Sources.Count);
            for (int index = 0; index < extras; index++)
                CreateMediaPlayer(index + 1, plan.Sources[index], looping);

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Per-monitor media: opened {_extraMediaPlayers.Count} extra player(s) "
                + $"from a pool of {plan.Sources.Count} resolved source(s) under a cap of {plan.MaxPlayers}, "
                + $"seed {plan.Seed}.");
        }

        private void CreateMediaPlayer(int index, string source, bool looping)
        {
            var entry = new TakeoverExtraMediaPlayer
            {
                Index = index,
                Source = source,
                Texture = CreateMonitorRenderTexture(),
            };
            entry.Texture.name = $"Y4NGZ_TakeoverMedia{index}";
            _extraMediaPlayers.Add(entry);

            string extension = System.IO.Path.GetExtension(source ?? string.Empty);
            if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                // A still costs no decoder at all: one blit and the texture is finished.
                if (TryBlitImageInto(source, entry)) return;
                TakeoverBootstrap.Log.LogWarning(
                    $"[TakeoverManager] Per-monitor media source '{System.IO.Path.GetFileName(source)}' "
                    + "could not be loaded as an image; that surface mirrors the primary instead.");
                entry.MirrorLoop = StartCoroutine(MirrorPrimaryLoop(entry));
                return;
            }

            var player = gameObject.AddComponent<VideoPlayer>();
            // Before the url, for the reason SetupVideoForUrl gives.
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = source;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = entry.Texture;
            player.isLooping = looping;
            // Unconditional. The media-audio toggle and the soundtrack are properties of
            // THE takeover's media, of which there is exactly one; six simultaneous audio tracks
            // would be noise, not a feature.
            player.audioOutputMode = VideoAudioOutputMode.None;
            entry.Player = player;
            HardenAndPrepare(player);
            // Play() implies Prepare(), and nothing waits on this player - the picture appears
            // on its surface the moment the decoder produces one.
            player.Play();
            entry.Watchdog = StartCoroutine(WatchMediaPlayerDecode(entry));
        }

        private bool TryBlitImageInto(string path, TakeoverExtraMediaPlayer entry)
        {
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                if (bytes.Length > 32 * 1024 * 1024) return false;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes, markNonReadable: false))
                {
                    Destroy(texture);
                    return false;
                }
                texture.name = $"Y4NGZ_TakeoverMediaImage{entry.Index}";
                entry.ImageTexture = texture;
                Graphics.Blit(texture, entry.Texture);
                return true;
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning(
                    $"[TakeoverManager] Per-monitor media image load failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// The extra players' watchdog. Deliberately NOT <see cref="WatchVideoDecode"/>: that one
        /// owns the primary and escalates to <see cref="SwapToDefaultVideo"/>, and an extra
        /// player must never spin up a second default-video decoder - that would spend a decoder
        /// slot to show the content some other surface is already showing. It mirrors the
        /// primary instead, so the surface stays lit and its texture identity never changes.
        /// </summary>
        private IEnumerator WatchMediaPlayerDecode(TakeoverExtraMediaPlayer entry)
        {
            float elapsed = 0f;
            while (_takeoverActive && elapsed < ConfiguredVideoFallbackSeconds)
            {
                if (entry.Player == null) { entry.Watchdog = null; yield break; }
                if (entry.Player.isPrepared)
                {
                    if (!entry.Player.isPlaying) entry.Player.Play();
                    entry.Watchdog = null;
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            entry.Watchdog = null;
            if (!_takeoverActive) yield break;
            if (entry.Player != null && entry.Player.isPrepared) yield break;

            TakeoverBootstrap.Log.LogWarning(
                $"[TakeoverManager] Per-monitor media source '{System.IO.Path.GetFileName(entry.Source)}' "
                + $"did not decode within {ConfiguredVideoFallbackSeconds:F0}s; its surfaces mirror the "
                + "primary video for the rest of the takeover.");
            if (entry.Player != null)
            {
                try { entry.Player.Stop(); } catch { /* harmless: the player is destroyed below */ }
                entry.Player.errorReceived -= OnVideoErrorReceived;
                entry.Player.prepareCompleted -= OnVideoPrepareCompleted;
                Destroy(entry.Player);
                entry.Player = null;
            }
            entry.MirrorLoop = StartCoroutine(MirrorPrimaryLoop(entry));
        }

        private IEnumerator MirrorPrimaryLoop(TakeoverExtraMediaPlayer entry)
        {
            while (_takeoverActive && entry.Texture != null && _renderTexture != null)
            {
                try { Graphics.Blit(_renderTexture, entry.Texture); }
                catch (Exception ex)
                {
                    WarnFailedOnce("Mirroring the primary video onto a per-monitor surface", "that surface may freeze", ex);
                }
                yield return null;
            }
            entry.MirrorLoop = null;
        }

        /// <summary>
        /// Silences the extra players for the CRT transition. Stopping the mirror loops is the
        /// point: a loop still running would repaint the primary's picture over the white / snow
        /// / black frames <see cref="SetAllMonitorTexture"/> just wrote.
        /// </summary>
        private void StopAdditionalMediaPlayback()
        {
            foreach (TakeoverExtraMediaPlayer entry in _extraMediaPlayers)
            {
                if (entry == null) continue;
                if (entry.Watchdog != null) { StopCoroutine(entry.Watchdog); entry.Watchdog = null; }
                if (entry.MirrorLoop != null) { StopCoroutine(entry.MirrorLoop); entry.MirrorLoop = null; }
                if (entry.Player != null) { try { entry.Player.Stop(); } catch { /* harmless: RestoreAll destroys the player */ } }
            }
        }

        /// <summary>
        /// Teardown, in the one order that cannot leave a surface reading a released texture:
        /// coroutines, then the player that targets the texture, then the texture. Called from
        /// <see cref="RestoreAll"/> AFTER the bridge has ended the external takeover, for the
        /// same reason the primary's release waits for it - a released RenderTexture renders as
        /// bright green.
        /// </summary>
        private void DestroyAdditionalMediaPlayers()
        {
            foreach (TakeoverExtraMediaPlayer entry in _extraMediaPlayers)
            {
                if (entry == null) continue;
                if (entry.Watchdog != null) { StopCoroutine(entry.Watchdog); entry.Watchdog = null; }
                if (entry.MirrorLoop != null) { StopCoroutine(entry.MirrorLoop); entry.MirrorLoop = null; }
                if (entry.Player != null)
                {
                    try { entry.Player.Stop(); } catch { /* harmless: the player is destroyed below */ }
                    entry.Player.errorReceived -= OnVideoErrorReceived;
                    entry.Player.prepareCompleted -= OnVideoPrepareCompleted;
                    Destroy(entry.Player);
                    entry.Player = null;
                }
                if (entry.Texture != null)
                {
                    entry.Texture.Release();
                    Destroy(entry.Texture);
                    entry.Texture = null;
                }
                if (entry.ImageTexture != null)
                {
                    Destroy(entry.ImageTexture);
                    entry.ImageTexture = null;
                }
            }
            _extraMediaPlayers.Clear();
            _mediaPaintSites.Clear();
            _mediaPlan = default;
        }

        /// <summary>Texture for a player slot; slot 0 is always the primary.</summary>
        private Texture MediaTextureFor(int playerIndex)
        {
            if (playerIndex <= 0) return _renderTexture;
            int extra = playerIndex - 1;
            if (extra >= _extraMediaPlayers.Count) return _renderTexture;
            return _extraMediaPlayers[extra].Texture != null
                ? _extraMediaPlayers[extra].Texture
                : (Texture)_renderTexture;
        }

        // Replace the current player with the takeover's own default video,
        // keeping the RT. Reached only from the watchdog, and only while a
        // user-configured source is in use (_usingConfiguredVideoSource), so
        // the default video is never swapped in for itself.
        private void SwapToDefaultVideo()
        {
            // The player about to be destroyed carries the soundtrack's track too.
            if (_soundtrackPlan.Kind == TakeoverSoundtrackKind.ReuseVideoTrack)
                FailSoundtrack("the takeover video it shares did not start within " + ConfiguredVideoFallbackSeconds.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " s and was replaced by the default video");

            if (_videoPlayer != null)
            {
                try { _videoPlayer.Stop(); } catch { /* harmless: the player is destroyed below */ }
                Destroy(_videoPlayer);
                _videoPlayer = null;
            }

            SetupDefaultVideo();
            // Play() rather than Prepare()-then-wait, for the reason
            // PrimeVideoForDisplay gives.
            _videoPlayer?.Play();
        }

        private void StartSignalLostStatic()
        {
            if (_signalLostCoroutine != null || _renderTexture == null) return;
            _signalLostCoroutine = StartCoroutine(SignalLostStaticLoop());
        }

        private void StopSignalLostStatic(string reason)
        {
            if (_signalLostCoroutine == null) return;
            StopCoroutine(_signalLostCoroutine);
            _signalLostCoroutine = null;
            DestroySignalLostFrames();
            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] CRT static fallback stopped: {reason}.");
        }

        private void DestroySignalLostFrames()
        {
            if (_signalLostFrames == null) return;
            for (int i = 0; i < _signalLostFrames.Length; i++)
                if (_signalLostFrames[i] != null) Destroy(_signalLostFrames[i]);
            _signalLostFrames = null;
        }

        private IEnumerator SignalLostStaticLoop()
        {
            // A handful of pre-generated frames cycled on a timer: snow has to
            // move to read as snow, and regenerating noise every frame would
            // allocate a texture per frame for the length of the takeover.
            const int FrameCount = 6;
            _signalLostFrames = new Texture2D[FrameCount];
            for (int i = 0; i < FrameCount; i++)
                _signalLostFrames[i] = CRTStatic.CreateNoiseTexture(320, 180);

            var wait = new WaitForSeconds(0.05f);
            int index = 0;
            while (_takeoverActive && _renderTexture != null)
            {
                // A real frame beat us to it — stand down rather than paint over it.
                if (_videoPlayer != null && _videoPlayer.isPrepared)
                {
                    _signalLostCoroutine = null;
                    DestroySignalLostFrames();
                    TakeoverBootstrap.Log.LogInfo(
                        "[TakeoverManager] CRT static fallback stopped: the video decoded late.");
                    yield break;
                }

                Texture2D frame = _signalLostFrames[index];
                index = (index + 1) % FrameCount;
                if (frame != null)
                {
                    try { Graphics.Blit(frame, _renderTexture); }
                    catch (Exception ex)
                    {
                        WarnFailedOnce("Drawing the CRT static", "the monitors may stay black", ex);
                    }
                }
                yield return wait;
            }

            _signalLostCoroutine = null;
            DestroySignalLostFrames();
        }

        /// <summary>
        /// Deals the claimed vanilla surfaces to the open media players.
        ///
        /// <para>Runs after every discovery pass rather than inside them, because the assignment
        /// is defined over the SORTED surface list: two peers can enumerate the same wall in
        /// different orders, and assigning during traversal would hand them different videos.
        /// Sites assigned to player 0 are left exactly as the passes painted them, so the
        /// primary's surfaces are never written twice.</para>
        /// </summary>
        private void AssignPerMonitorMedia()
        {
            if (!_mediaPlan.Active || _mediaPaintSites.Count == 0) return;

            var keys = new List<TakeoverMediaSurfaceKey>(_mediaPaintSites.Count);
            foreach (TakeoverMediaPaintSite site in _mediaPaintSites) keys.Add(site.Key);
            TakeoverMediaAssignment.SortDeterministically(keys);

            int playerCount = TakeoverMediaAssignment.ClampPlayerCount(
                ActiveMediaPlayerCount, _mediaPlan.Sources.Count, keys.Count);
            if (playerCount < 2) return;
            int[] permutation = TakeoverMediaAssignment.BuildPermutation(_mediaPlan.Seed, playerCount);

            int reassigned = 0;
            foreach (TakeoverMediaPaintSite site in _mediaPaintSites)
            {
                int player = TakeoverMediaAssignment.PlayerForSurface(
                    keys.IndexOf(site.Key), playerCount, permutation);
                if (player == 0) continue;
                Texture texture = MediaTextureFor(player);
                if (texture == null || texture == _renderTexture) continue;
                if (site.Overlay != null) site.Overlay.texture = texture;
                else PaintScreenMaterial(site.Material, texture);
                reassigned++;
            }

            TakeoverBootstrap.Log.LogInfo(
                $"[TakeoverManager] Per-monitor media: {_mediaPaintSites.Count} surfaces across "
                + $"{playerCount} player(s) from a pool of {_mediaPlan.Sources.Count} source(s), "
                + $"seed {_mediaPlan.Seed} ({reassigned} moved off the primary).");
        }
    }
}
