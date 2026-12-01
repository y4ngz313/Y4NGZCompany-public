using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Unity.Collections;
using UnityEngine;

// Runtime half of the takeover audio fixture. It lives in its own runtime assembly
// (Assets/FixtureRuntime, NativeAudioFixture.Runtime.asmdef) because an editor assembly cannot
// contribute components to a play-mode scene.

/// <summary>
/// Captures the listener's rendered output. AudioRenderer takes the main mix away from the audio
/// device, so nothing the fixture plays reaches the speakers, and every rendered sample passes
/// through here once. Frames are paced to the wall clock so game time (captureFramerate) and the
/// decoders' real time agree.
/// </summary>
public sealed class FixtureAudioPump : MonoBehaviour
{
    public const int CaptureFramerate = 60;

    public static FixtureAudioPump Instance { get; private set; }

    public bool Capturing { get; private set; }
    /// <summary>
    /// True once capture moved to the AudioListener's own output (see UseListenerCapture). The audio
    /// thread reads it, so it is published and read with Volatile.
    /// </summary>
    public bool ListenerCapture => Volatile.Read(ref _listenerCapture);
    public string Mode => ListenerCapture ? "listener" : Capturing ? "renderer" : "none";
    public int Channels { get; private set; }
    public int SampleRate { get; private set; }
    public long RenderedFrames => Interlocked.Read(ref _renderedFrames);
    public int RenderFailures { get; private set; }

    // Recordings are filled on the main thread (renderer) or the audio thread (listener).
    private readonly object _gate = new object();
    private readonly List<Recording> _recordings = new List<Recording>();
    private NativeArray<float> _buffer;
    private Stopwatch _clock;
    private long _pacedFrames;
    private long _renderedFrames;
    private float[] _managed;
    private bool _listenerCapture;

    /// <summary>A mono downmix of the next <c>seconds</c> of rendered output.</summary>
    public sealed class Recording
    {
        public readonly float[] Samples;
        private int _count;

        public Recording(int length) { Samples = new float[length]; }

        /// <summary>Acquire read: every sample below the returned count is already written.</summary>
        public int Count => Volatile.Read(ref _count);
        public bool Done => Count >= Samples.Length;

        /// <summary>The single producer, under the pump's gate: the sample first, then its count (release).</summary>
        internal void Add(float sample)
        {
            int count = _count;
            Samples[count] = sample;
            Volatile.Write(ref _count, count + 1);
        }
    }

    private void Awake()
    {
        Instance = this;
    }

    public bool StartCapture()
    {
        if (Capturing) return true;
        Time.captureFramerate = CaptureFramerate;
        SampleRate = AudioSettings.outputSampleRate;
        Channels = ChannelsFor(AudioSettings.GetConfiguration().speakerMode);
        Capturing = AudioRenderer.Start();
        _clock = Stopwatch.StartNew();
        _pacedFrames = 0;
        return Capturing;
    }

    public void StopCapture()
    {
        if (Capturing) AudioRenderer.Stop();
        Capturing = false;
        Volatile.Write(ref _listenerCapture, false);
        Time.captureFramerate = 0;
    }

    /// <summary>
    /// For an editor whose AudioRenderer delivers nothing while its audio system runs: stops the
    /// renderer and records what the listener itself outputs (OnAudioFilterRead on the listener,
    /// the final mix), silencing it so nothing reaches the speakers. Frame pacing is unchanged.
    /// </summary>
    public void UseListenerCapture(AudioListener listener)
    {
        if (Capturing) AudioRenderer.Stop();
        Capturing = false;
        FixtureListenerTap tap = listener.GetComponent<FixtureListenerTap>();
        if (tap == null) tap = listener.gameObject.AddComponent<FixtureListenerTap>();
        tap.Attach(this);
        SampleRate = AudioSettings.outputSampleRate;
        Channels = ChannelsFor(AudioSettings.GetConfiguration().speakerMode);
        // Last: the audio thread starts feeding only after everything above is visible to it.
        Volatile.Write(ref _listenerCapture, true);
    }

    public Recording Record(float seconds)
    {
        var recording = new Recording(Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate)));
        lock (_gate) _recordings.Add(recording);
        return recording;
    }

    /// <summary>Audio thread: one block of the listener's interleaved output.</summary>
    internal void Feed(float[] data, int channels)
    {
        if (!ListenerCapture || channels <= 0) return;
        int frames = data.Length / channels;
        Append(data, frames, channels);
    }

    private void Append(float[] interleaved, int frames, int channels)
    {
        lock (_gate)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                float sum = 0f;
                int offset = frame * channels;
                for (int channel = 0; channel < channels; channel++) sum += interleaved[offset + channel];
                float mono = sum / channels;
                for (int index = 0; index < _recordings.Count; index++)
                {
                    Recording recording = _recordings[index];
                    if (!recording.Done) recording.Add(mono);
                }
            }
            _recordings.RemoveAll(recording => recording.Done);
        }
        Interlocked.Add(ref _renderedFrames, frames);
    }

    private void LateUpdate()
    {
        if (_clock == null) return;
        if (Capturing)
        {
            int frames = AudioRenderer.GetSampleCountForCaptureFrame();
            if (frames > 0)
            {
                int needed = frames * Channels;
                if (!_buffer.IsCreated || _buffer.Length < needed)
                {
                    if (_buffer.IsCreated) _buffer.Dispose();
                    _buffer = new NativeArray<float>(needed, Allocator.Persistent);
                    _managed = new float[needed];
                }

                NativeArray<float> slice = _buffer.GetSubArray(0, needed);
                if (!AudioRenderer.Render(slice)) RenderFailures++;
                else
                {
                    NativeArray<float>.Copy(slice, _managed, needed);
                    Append(_managed, frames, Channels);
                }
            }
        }

        // One captured frame is 1/60 s of game time; never let it run ahead of the wall clock,
        // or VideoPlayer audio (fed in real time) would underrun the faster game clock.
        _pacedFrames++;
        long dueMilliseconds = _pacedFrames * 1000L / CaptureFramerate;
        long ahead = dueMilliseconds - _clock.ElapsedMilliseconds;
        if (ahead > 0) Thread.Sleep((int)ahead);
    }

    private void OnDestroy()
    {
        StopCapture();
        if (_buffer.IsCreated) _buffer.Dispose();
        if (Instance == this) Instance = null;
    }

    private static int ChannelsFor(AudioSpeakerMode mode)
    {
        switch (mode)
        {
            case AudioSpeakerMode.Mono: return 1;
            case AudioSpeakerMode.Quad: return 4;
            case AudioSpeakerMode.Surround: return 5;
            case AudioSpeakerMode.Mode5point1: return 6;
            case AudioSpeakerMode.Mode7point1: return 8;
            default: return 2;
        }
    }
}

/// <summary>
/// Sits on the fixture's AudioListener. In listener capture it hands the final mix to the pump and
/// zeroes it, so the run is silent on the machine's speakers either way.
/// </summary>
public sealed class FixtureListenerTap : MonoBehaviour
{
    private FixtureAudioPump _pump;

    /// <summary>Main thread; published for the audio thread with Volatile.</summary>
    public void Attach(FixtureAudioPump pump) => Volatile.Write(ref _pump, pump);

    private void OnAudioFilterRead(float[] data, int channels)
    {
        // Compared by reference only, never through Unity's main-thread null check.
        FixtureAudioPump pump = Volatile.Read(ref _pump);
        if (ReferenceEquals(pump, null) || !pump.ListenerCapture) return;
        pump.Feed(data, channels);
        System.Array.Clear(data, 0, data.Length);
    }
}

/// <summary>
/// The round singleton the takeover reads <c>inShipPhase</c>, speaker positions, the game's alarm
/// (<c>alarmSFX</c>) and the ship (<c>shipAnimator</c>) from. Its vanilla lifecycle is skipped by the
/// fixture; nothing else about it is faked.
/// </summary>
public class FixtureRound : StartOfRound
{
}

/// <summary>
/// The quota counter the takeover payload is keyed on. Each fixture row advances it, the way a
/// real rollover would; its vanilla lifecycle is skipped like the round's.
/// </summary>
public class FixtureTimeOfDay : TimeOfDay
{
}
