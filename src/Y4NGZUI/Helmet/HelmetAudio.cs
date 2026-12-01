using System;
using System.Globalization;
using System.IO;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Facility.Shared;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// The helmet's own sounds, heard only by the local player while helmet immersion is on
    /// (<see cref="HelmetSettings.Immersion"/>): breath inside the helmet after the stamina has run out twice
    /// (<see cref="HelmetBreathModel"/>), a knock when hit (<see cref="Knock"/>), and with <c>[Helmet] Muffle</c> above 0
    /// a low-pass on everything outside (<see cref="MufflePatch"/>).
    /// <para>
    /// The sounds play on three 2D <see cref="AudioSource"/>s (breath exhale, breath inhale and knock) on one
    /// <c>HideAndDontSave</c> object, at the top voice priority, with listener effects and reverb zones bypassed and no
    /// mixer group, so vanilla's listener filters (its underwater low-pass) and the muffle never touch them; the game's
    /// master volume still applies. The object exists only while helmet immersion is on, <c>[Helmet] Helmet Sound</c> is
    /// above 0 and the local player is alive and controlled. Otherwise the tick stops every source and destroys the
    /// object, and the next tick that allows it builds it again (revive, rejoin). The breath episode
    /// (<see cref="HelmetBreath"/>) is ticked from here but does not depend on the object: it runs with Helmet Sound or
    /// Breath Volume at 0 (silent, for the fog puff) and clears, the emptyings it counted included, with helmet
    /// immersion off, on death, loss of control, <see cref="ResetForRound"/> (round end, ship leaving),
    /// <see cref="ResetForSession"/> (disconnect) and the plugin teardown. The clips are requested once, on the first
    /// build, from <c>Audio\</c> beside <c>Y4NGZUI.dll</c> through <see cref="FacilityAudioClipLoader"/> (on the
    /// plugin's coroutine host, so a load outlives the object) and kept; a clip that has not arrived is not played.
    /// </para>
    /// <para>
    /// Each clip missing when needed writes one <c>[VisorPostFx] helmet</c> line, and under the Pilot each knock too.
    /// Client-local: every input is the local player's own state, so there is nothing to sync, late join included.
    /// </para>
    /// </summary>
    internal static class HelmetAudio
    {
        private const string TickLabel = "HelmetAudio";
        private const string ObjectName = "Y4NGZUI_HelmetAudio";
        private const string AudioFolder = "Audio";
        private const int SourcePriority = 0; // the game drops these last when it runs out of real voices (80)
        private const string ImmersionOff = "helmet immersion off";

        // Knock: source volume per unit of Helmet Sound x Knock Volume, 0.6 to 1 at the defaults, which puts the clips
        // (-16 dBFS RMS) 8 to 12 dB over vanilla's TakeDamage clip (-28.6 dBFS RMS, played at volume 1 on a hit)
        private const float KnockLightGain = 1.2f; // the lightest hit
        private const float KnockHardGain = 2f; // the hardest hit
        private const float KnockLightPitch = 1.05f;
        private const float KnockHardPitch = 0.9f;

        // Muffle
        private const float MuffleOpenHz = 20000f; // the open cutoff vanilla's UnderwaterScreenFilters eases back to
        private const float MuffleFullRatio = 0.2f; // Muffle 1 cuts at 0.2 of that, 4000 Hz

        // Clip slots in ClipFiles: the knock slots are a pair played at random
        private const int ExhaleClip = 0;
        private const int InhaleClip = 1;
        private const int KnockClips = 2;

        private static readonly string[] ClipFiles =
        {
            "helmet-breath-exhale-1.ogg",
            "helmet-breath-inhale-1.ogg",
            "helmet-knock-1.ogg",
            "helmet-knock-2.ogg",
        };

        private static readonly AudioClip[] Clips = new AudioClip[ClipFiles.Length];
        private static readonly bool[] MissingLogged = new bool[ClipFiles.Length];

        private static bool _installed;
        private static bool _clipsRequested;
        private static GameObject _object;
        private static AudioSource _exhaleSource;
        private static AudioSource _inhaleSource;
        private static bool _breathScheduled; // a breath clip was queued and may still be pending or playing
        private static AudioSource _knockSource;
        private static bool _stoodDown; // helmet immersion off: the episode cleared and every source released

        /// <summary>Called once from <c>UiPlugin.Awake</c>, after <see cref="VisorPostFxHost.Install"/>: the teardown, the muffle patch and the tick.</summary>
        internal static void Install(Harmony harmony)
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                TickLabel,
                Uninstall);
            if (harmony != null)
            {
                try
                {
                    harmony.PatchAll(typeof(MufflePatch));
                }
                catch (Exception e)
                {
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] {nameof(HelmetAudio)} muffle patch was not applied "
                        + $"({e.GetType().Name}: {e.Message}); [Helmet] Muffle has no effect.");
                }
            }
            ModuleTickRegistry.RegisterTick(
                ModuleHarmonyIds.Ui,
                ModuleTickOrder.GameplayUiVisibility,
                TickLabel,
                Tick);
        }

        /// <summary>Round end or the ship leaving: the breath episode and its count clear, every source stops and the object goes; the next alive tick builds it again.</summary>
        internal static void ResetForRound()
        {
            HelmetBreath.Reset("round reset");
            Release();
        }

        /// <summary>Disconnect: the breath episode and its count clear, every source stops and the object goes; the next lobby's first alive tick builds it again.</summary>
        internal static void ResetForSession()
        {
            HelmetBreath.Reset("disconnect");
            Release();
        }

        /// <summary>
        /// The knock of a hit on the helmet, louder and lower with <paramref name="strength01"/> (0..1). Does nothing
        /// while helmet immersion is off, Helmet Sound or Knock Volume is 0, before a knock clip has loaded, and unless the
        /// local player is alive and controlled.
        /// </summary>
        internal static void Knock(float strength01)
        {
            // No source: helmet immersion off, Helmet Sound 0 or no alive, controlled local player at the last tick.
            if (_knockSource == null)
                return;

            float master = HelmetSettings.SoundVolume;
            if (!(master > 0f) || AliveControlledLocal() == null)
                return;

            float strength = VisorFogModel.Clamp01(strength01);
            float volume = Mathf.Min(1f, Mathf.Lerp(KnockLightGain, KnockHardGain, strength) * master * HelmetSettings.KnockVolume);
            if (!(volume > 0f))
                return;

            AudioClip clip = PickPair(KnockClips);
            if (clip == null)
                return;

            if (!_knockSource.isPlaying)
                _knockSource.pitch = Mathf.Lerp(KnockLightPitch, KnockHardPitch, strength);
            _knockSource.PlayOneShot(clip, volume);
            if (VisorPostFxHost.PilotLines)
                VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                    "helmet knock played strength={0:F2} volume={1:F2} clip={2}", strength, volume, clip.name));
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            HelmetBreath.Reset("teardown");
            Release();
            Array.Clear(Clips, 0, Clips.Length);
            Array.Clear(MissingLogged, 0, MissingLogged.Length);
            _clipsRequested = false;
        }

        private static void Tick()
        {
            if (!_installed)
                return;

            if (!HelmetSettings.Immersion)
            {
                if (!_stoodDown)
                {
                    _stoodDown = true;
                    HelmetBreath.Reset(ImmersionOff);
                    Release();
                }
                return;
            }

            _stoodDown = false;

            PlayerControllerB local = AliveControlledLocal();
            if (local == null)
            {
                HelmetBreath.Reset(GoneReason());
                // A managed reference check: also true for an object destroyed under us, which Release forgets.
                if ((object)_object != null)
                    Release();
                return;
            }

            float deltaTime = Time.deltaTime;
            bool underwater = local.isUnderwater;
            HelmetBreath.Tick(local, underwater, deltaTime);
            bool hasCue = HelmetBreath.TakeCue(out HelmetBreathCue cue);

            float master = HelmetSettings.SoundVolume;
            if (!(master > 0f))
            {
                if ((object)_object != null)
                    Release();
                return;
            }

            // Unity's null: never built, released, or destroyed under us.
            if (_object == null)
                Build();

            PlayBreath(hasCue, in cue, underwater, master);
        }

        /// <summary>
        /// The breath clip of <paramref name="cue"/> (when <paramref name="hasCue"/>) scheduled on the audio clock at
        /// <c>cue.StartAt</c>, one source per clip so a queued clip never meets the one before it, at the episode's level
        /// when it was queued. Under water vanilla's own breathing loop is the only breath, and Breath Volume 0 is
        /// silence: both cancel what is queued or playing. The breath's pitch is never varied, so the clips run as long as
        /// they were measured to.
        /// </summary>
        private static void PlayBreath(bool hasCue, in HelmetBreathCue cue, bool underwater, float master)
        {
            float breathVolume = HelmetSettings.BreathVolume;
            if (underwater || !(breathVolume > 0f) || !HelmetBreath.Active)
            {
                if (_breathScheduled)
                {
                    _exhaleSource.Stop();
                    _inhaleSource.Stop();
                    _breathScheduled = false;
                }

                return;
            }

            if (!hasCue)
                return;

            bool exhale = cue.Kind == HelmetBreathEvent.Exhale;
            AudioClip clip = ClipAt(exhale ? ExhaleClip : InhaleClip);
            float volume = Mathf.Min(1f, HelmetBreathModel.Volume(cue.Level) * master * breathVolume);
            if (clip == null || !(volume > 0f))
                return;

            AudioSource source = exhale ? _exhaleSource : _inhaleSource;
            source.clip = clip;
            source.volume = volume;
            source.PlayScheduled(cue.StartAt);
            _breathScheduled = true;
        }

        /// <summary>One of the two loaded clips at <paramref name="first"/> and the slot after it, at random; null when neither has loaded.</summary>
        private static AudioClip PickPair(int first)
        {
            AudioClip a = ClipAt(first);
            AudioClip b = ClipAt(first + 1);
            if (a == null)
                return b;
            if (b == null)
                return a;
            return UnityEngine.Random.value < 0.5f ? a : b;
        }

        /// <summary>The clip in <paramref name="slot"/>; null until it has loaded, and the first time a sound needs it then, one line naming the file and where it was looked for.</summary>
        private static AudioClip ClipAt(int slot)
        {
            AudioClip clip = Clips[slot];
            if (clip == null && !MissingLogged[slot])
            {
                MissingLogged[slot] = true;
                string directory = Path.GetDirectoryName(typeof(HelmetAudio).Assembly.Location) ?? string.Empty;
                VisorPostFxHost.Info("helmet clip not loaded: " + ClipFiles[slot] + " (looked for "
                    + Path.Combine(directory, AudioFolder, ClipFiles[slot]) + "); its sound stays silent");
            }
            return clip;
        }

        private static PlayerControllerB AliveControlledLocal()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            return local != null && !local.isPlayerDead && local.isPlayerControlled ? local : null;
        }

        /// <summary>Why the local player has no episode or object: dead, else not controlled.</summary>
        private static string GoneReason()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB local = network != null ? network.localPlayerController : null;
            return local != null && local.isPlayerDead ? "death" : "not controlled";
        }

        private static void Build()
        {
            Release();
            _object = new GameObject(ObjectName) { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(_object);
            _exhaleSource = AddSource();
            _inhaleSource = AddSource();
            _knockSource = AddSource();
            RequestClips();
        }

        private static AudioSource AddSource()
        {
            AudioSource source = _object.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = SourcePriority;
            source.bypassListenerEffects = true;
            source.bypassReverbZones = true;
            return source;
        }

        private static void RequestClips()
        {
            if (_clipsRequested)
                return;

            _clipsRequested = true;
            for (int i = 0; i < ClipFiles.Length; i++)
            {
                int slot = i;
                FacilityAudioClipLoader.Request(UiPlugin.CoroutineHost, ClipFiles[i], clip => Clips[slot] = clip);
            }
        }

        /// <summary>
        /// Stops every source and destroys the object. Safe on a released or destroyed object.
        /// The breath episode is not touched: <see cref="HelmetBreath"/> outlives the sound.
        /// </summary>
        private static void Release()
        {
            Stop(_exhaleSource);
            Stop(_inhaleSource);
            Stop(_knockSource);

            if (_object != null)
                UnityEngine.Object.Destroy(_object);

            _object = null;
            _exhaleSource = null;
            _inhaleSource = null;
            _breathScheduled = false;
            _knockSource = null;
        }

        private static void Stop(AudioSource source)
        {
            if (source != null)
                source.Stop();
        }

        /// <summary>
        /// <c>[Helmet] Muffle</c>. After vanilla's <c>UnderwaterScreenFilters</c> has written the listener's low-pass for
        /// this HUD update, and while helmet immersion is on and the local player is alive and controlled, the filter is
        /// enabled and its cutoff lowered to <c>20000 * 0.2^Muffle</c> Hz when that is lower. Vanilla runs that method every
        /// HUD update with a local player: under water it eases the cutoff toward 700 Hz, which wins the minimum; otherwise
        /// it eases the cutoff back toward 20000 Hz and disables the filter from 19000 Hz up. So once this stops writing
        /// (Muffle 0, helmet immersion off, death, the patch removed at teardown) vanilla's next updates open the filter by
        /// themselves: nothing is stored or restored. At Muffle 0 or with helmet immersion off it returns before touching
        /// anything. The helmet's own sources bypass the filter.
        /// </summary>
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.UnderwaterScreenFilters))]
        private static class MufflePatch
        {
            [HarmonyPostfix]
            private static void Postfix(HUDManager __instance)
            {
                float muffle = HelmetSettings.Muffle;
                if (!(muffle > 0f) || !HelmetSettings.Immersion)
                    return;

                AudioLowPassFilter lowPass = __instance.audioListenerLowPass;
                if (lowPass == null || AliveControlledLocal() == null)
                    return;

                float cutoff = MuffleOpenHz * Mathf.Pow(MuffleFullRatio, Mathf.Min(muffle, 1f));
                lowPass.enabled = true;
                lowPass.cutoffFrequency = Mathf.Min(lowPass.cutoffFrequency, cutoff);
            }
        }
    }
}
