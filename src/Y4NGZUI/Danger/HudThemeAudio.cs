using System;
using UnityEngine;
using Y4NGZCompany.Facility.Shared;
using Y4NGZCore.Lifecycle;

namespace Y4NGZUI
{
    /// <summary>
    /// The HUD theme sounds' one driver, <see cref="Out"/>: the hit flicker's, the fear loop's, the insanity bursts', the
    /// typing ticks' and the death cue's clips (<see cref="HudSounds"/>) on five 2D <see cref="AudioSource"/>s, one per
    /// <see cref="HudVoice"/>, on one <c>HideAndDontSave</c> object built at <see cref="Install"/> and kept, death and every
    /// round included, to the plugin teardown, which stops every voice and destroys it. The sources are set up as
    /// <see cref="HelmetAudio"/>'s: top voice priority, listener effects and reverb zones bypassed, no mixer group, so
    /// vanilla's listener filters and the helmet muffle never touch them, and the game's master volume applies. Not tied to
    /// helmet immersion or <c>[Helmet] Helmet Sound</c>.
    /// <para>The 25 clips are requested once, at install, from <c>Audio\</c> beside <c>Y4NGZUI.dll</c> through
    /// <see cref="FacilityAudioClipLoader"/> on the plugin's coroutine host, so they have loaded before first use. A hit or
    /// a burst (<see cref="Padded"/>) plays a copy built once when its clip arrives, the clip followed by
    /// <see cref="PadSeconds"/> of silence, so its voice keeps playing, and its read head counting, until all of the real
    /// clip has been heard; <c>TryHeard</c> reports the unpadded length. A hit or burst whose padded copy cannot be built
    /// stays silent, so its dip never shows (one line). A clip missing when a Play needs it writes one line and the Play
    /// returns false.</para>
    /// <para>The heard position is the read head less L (<see cref="LatencySamples"/>, from the DSP buffer setting read at
    /// each Play). Client-local presentation: nothing replicates. No allocation per call; the padded copies allocate once
    /// per clip at load.</para>
    /// </summary>
    internal static partial class HudThemeAudio
    {
        private const string TeardownLabel = "HudThemeAudio";
        private const string ObjectName = "Y4NGZUI_HudThemeAudio";
        private const int VoiceCount = 5;
        private const int SourcePriority = 0; // the game drops these last when it runs out of real voices

        // One voice's source and what its last Play started.
        private sealed class Voice
        {
            internal AudioSource Source;
            internal HudSound Sound;
            internal bool Playing; // a Play started Sound and no Stop or failed Play came since
            internal bool Loop;
            internal bool Reached; // a loop's read head has reached Latency since the Play
            internal int Latency; // L in Sound's clip samples, read at the Play
        }

        private static readonly Voice[] Voices = { new Voice(), new Voice(), new Voice(), new Voice(), new Voice() };
        // What a Play starts: the padded copy of a hit or burst (Copies), else the loaded clip; null until it has loaded.
        private static readonly AudioClip[] Clips = new AudioClip[HudSounds.Count];
        private static readonly bool[] Copies = new bool[HudSounds.Count];
        private static readonly int[] Lengths = new int[HudSounds.Count]; // the loaded clip's samples per channel, unpadded
        private static readonly bool[] MissingLogged = new bool[HudSounds.Count];

        private static bool _installed;
        private static GameObject _object;

        /// <summary>The driver's sound output: one object for the process; before <see cref="Install"/> and after the teardown every Play returns false and TryHeard false.</summary>
        internal static readonly IHudSoundOut Out = new Output();

        /// <summary>Called once from <c>UiPlugin.Awake</c>, after the coroutine host exists: the teardown, the object with its five voices and every clip's request.</summary>
        internal static void Install()
        {
            if (_installed)
                return;

            _installed = true;
            ModuleTickRegistry.RegisterTeardown(
                ModuleHarmonyIds.Ui,
                ModuleTeardownOrder.GameplayHudSurfaces,
                TeardownLabel,
                Uninstall);
            _object = new GameObject(ObjectName) { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(_object);
            for (int v = 0; v < VoiceCount; v++)
                Voices[v].Source = AddSource();
            for (int i = 0; i < HudSounds.Count; i++)
            {
                int index = i;
                FacilityAudioClipLoader.Request(UiPlugin.CoroutineHost, HudSounds.File((HudSound)i), clip => Loaded(index, clip));
            }
        }

        /// <summary>The unpadded length of <paramref name="sound"/> in seconds; 0 until its clip has loaded.</summary>
        internal static float Seconds(HudSound sound)
        {
            AudioClip clip = Clips[(int)sound];
            return clip != null && clip.frequency > 0 ? Lengths[(int)sound] / (float)clip.frequency : 0f;
        }

        private static void Uninstall()
        {
            if (!_installed)
                return;

            _installed = false;
            for (int v = 0; v < VoiceCount; v++)
            {
                Silence(Voices[v]);
                Voices[v].Source = null;
            }

            if (_object != null)
                UnityEngine.Object.Destroy(_object);
            _object = null;
            for (int i = 0; i < HudSounds.Count; i++)
            {
                if (Copies[i] && Clips[i] != null)
                    UnityEngine.Object.Destroy(Clips[i]);
                Clips[i] = null;
                Copies[i] = false;
                Lengths[i] = 0;
                MissingLogged[i] = false;
            }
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

        // The loader's callback: the clip as it plays, a padded copy for a hit or burst, published only once it is whole.
        // Once per clip per install.
        private static void Loaded(int index, AudioClip clip)
        {
            if (!_installed || clip == null || Clips[index] != null)
                return;

            var sound = (HudSound)index;
            AudioClip playing = clip;
            if (Padded(sound))
            {
                playing = PaddedCopy(clip);
                if (playing == null)
                {
                    MissingLogged[index] = true;
                    UiPlugin.Log?.LogWarning("[Y4NGZUI] HUD sound " + HudSounds.File(sound)
                        + " could not be read for its padded copy; it stays silent and its HUD dip does not show.");
                    return;
                }

                Copies[index] = true;
            }

            Lengths[index] = clip.samples;
            Clips[index] = playing;
        }

        // The clip's samples followed by PadSeconds of silence, in a new clip; null, with nothing left behind, when the clip
        // cannot be read or the copy not written.
        private static AudioClip PaddedCopy(AudioClip clip)
        {
            int channels = clip.channels;
            int frames = clip.samples;
            if (channels <= 0 || frames <= 0)
                return null;

            var data = new float[frames * channels];
            if (!clip.GetData(data, 0))
                return null;

            int total = frames + PadSamples(clip.frequency);
            Array.Resize(ref data, total * channels);
            AudioClip copy = AudioClip.Create(clip.name + "-padded", total, channels, clip.frequency, false);
            if (copy.SetData(data, 0))
                return copy;

            UnityEngine.Object.Destroy(copy);
            return null;
        }

        // The clip a Play of sound starts; null until it has loaded, and the first time a Play needs it then, one line.
        private static AudioClip ClipFor(HudSound sound)
        {
            int index = (int)sound;
            if ((uint)index >= HudSounds.Count)
                return null;

            AudioClip clip = Clips[index];
            if (clip == null && !MissingLogged[index])
            {
                MissingLogged[index] = true;
                UiPlugin.Log?.LogWarning("[Y4NGZUI] HUD sound not loaded: " + HudSounds.File(sound)
                    + " (looked for in Audio\\ beside Y4NGZUI.dll); it stays silent.");
            }

            return clip;
        }

        // The voice's state; null for a value outside the enum.
        private static Voice VoiceOf(HudVoice voice) => (uint)voice < VoiceCount ? Voices[(int)voice] : null;

        private static void Silence(Voice voice)
        {
            if (voice.Source != null)
                voice.Source.Stop();
            voice.Playing = false;
        }

        private static int LatencyFor(int clipFrequency)
        {
            AudioSettings.GetDSPBufferSize(out int bufferLength, out int numBuffers);
            return LatencySamples(bufferLength, numBuffers, clipFrequency, AudioSettings.outputSampleRate);
        }

        private sealed class Output : IHudSoundOut
        {
            bool IHudSoundOut.Play(HudVoice voice, HudSound sound, bool loop)
            {
                Voice state = VoiceOf(voice);
                // Unity's null: not built, torn down or destroyed under us.
                if (state == null || state.Source == null)
                    return false;

                AudioClip clip = ClipFor(sound);
                if (clip == null)
                {
                    Silence(state);
                    return false;
                }

                AudioSource source = state.Source;
                source.clip = clip;
                source.loop = loop;
                source.volume = HudSounds.Volume(sound);
                source.Play();
                state.Sound = sound;
                state.Playing = true;
                state.Loop = loop;
                state.Reached = false;
                state.Latency = LatencyFor(clip.frequency);
                return true;
            }

            // Over a voice that a Play started, the one-shot is scaled against that clip's volume; over a voice at gain 0
            // it is silent too.
            bool IHudSoundOut.PlayOneShot(HudVoice voice, HudSound sound)
            {
                Voice state = VoiceOf(voice);
                if (state == null || state.Source == null)
                    return false;

                AudioClip clip = ClipFor(sound);
                if (clip == null)
                    return false;

                AudioSource source = state.Source;
                if (!state.Playing)
                    source.volume = 1f;
                float volume = source.volume;
                source.PlayOneShot(clip, volume > 0f ? HudSounds.Volume(sound) / volume : 0f);
                return true;
            }

            void IHudSoundOut.SetGain(HudVoice voice, float gain)
            {
                Voice state = VoiceOf(voice);
                if (state == null || !state.Playing || state.Source == null)
                    return;

                float share = gain > 0f ? (gain < 1f ? gain : 1f) : 0f;
                state.Source.volume = HudSounds.Volume(state.Sound) * share;
            }

            void IHudSoundOut.Stop(HudVoice voice)
            {
                Voice state = VoiceOf(voice);
                if (state != null)
                    Silence(state);
            }

            // False only while the voice plays nothing; the position is below 0 until the clip is heard.
            bool IHudSoundOut.TryHeard(HudVoice voice, out int samples, out int length)
            {
                samples = 0;
                length = 0;
                Voice state = VoiceOf(voice);
                if (state == null || !state.Playing || state.Source == null || !state.Source.isPlaying)
                    return false;

                length = Lengths[(int)state.Sound];
                samples = Heard(state.Source.timeSamples, state.Latency, length, state.Loop, ref state.Reached);
                return true;
            }
        }
    }
}
