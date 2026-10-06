using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;
using Object = UnityEngine.Object;

// #861 / #715: Monitor Takeover audio on the compiled plugin, in play mode, judged at the listener.
//
// What is real: the selected Y4NGZMonitorTakeover.dll and Y4NGZCore.dll, their config binding, the
// takeover sequence from BeginTakeover to ForceRestore or its natural end, the host publication
// writer and the client receive handlers, UnityWebRequest MP3/WAV/OGG decoding, VideoPlayer
// preparation/errors on generated MP4s, AudioSources, and the mixed output: AudioRenderer, or, where
// this editor's renderer delivers nothing, the AudioListener's own output (H0 records which and why).
//
// Fixture boundaries (setup, not behaviour under test): StartOfRound/TimeOfDay/NetworkManager exist
// with their vanilla lifecycles skipped; NetworkManager.IsServer answers the row's role; named
// messages are captured instead of sent and handed to the receive handlers with the host's sender id
// (one process, two profile folders: this is wire and hash-policy evidence, NOT connected peers);
// monitor painting, the dialogue canvas and the reward/suit side effects of a quota completion are
// skipped; YouTube links are seeded straight into the resolver's cache and every network download is
// blocked; the bundled alarm and voices are generated 440/700 Hz clips. A row whose fault is injected
// says "injected" in its method; every other failure path is the engine's own.
//
// Observation only (nothing is changed or skipped): UnityWebRequestMultimedia.GetAudioClip and
// MonoBehaviour.StartCoroutine are traced so a row can hold the real in-flight request and know which
// component actually runs its load, and the plugin's audio preparation/request methods are counted.
public static class TakeoverAudioNativeChecks
{
    private const string PendingRun = "TakeoverAudioNativeChecks.Pending";

    [InitializeOnLoadMethod]
    private static void ResumePlayModeRun()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingRun, false))
        {
            SessionState.SetBool(PendingRun, false);
            RunInPlayMode();
        }
    }

    public static void Run()
    {
        // The takeover needs a live player loop; SessionState carries the request across the
        // play-mode domain reload.
        if (!Application.isPlaying)
        {
            SessionState.SetBool(PendingRun, true);
            ResumePlayModeRun();
            EditorApplication.EnterPlaymode();
            return;
        }
        RunInPlayMode();
    }

    private static async void RunInPlayMode()
    {
        int exitCode = 2;
        try
        {
            exitCode = await TakeoverAudioFixture.RunAll();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            TakeoverAudioFixture.WriteHarnessFailure(exception);
        }
        EditorApplication.Exit(exitCode);
    }
}

internal static class TakeoverAudioFixture
{
    // ── Tones (Hz) ──────────────────────────────────────────────────────────────────────────────
    private const float Theme = 1000f, ThemeV2 = 1100f, VideoTrack = 1250f;
    private const float Alarm = 660f, AlarmV2 = 770f, Foreign = 880f;
    private const float VoiceA = 1500f, VoiceB = 1800f, VoiceC = 1200f;
    private const float BuiltInAlarm = 440f, BuiltInVoice = 700f, Drone = 55f;
    // Peak 0.25 s Goertzel amplitude at the listener. Every fixture tone is generated at 0.5 and
    // every production layer plays it at 0.5 volume or more, so "heard" is far below a real layer and
    // "silent" far above the noise floor of the other layers.
    private const float Heard = 0.03f, Silent = 0.008f;
    // The approved preparation window (#861 plan), stated here rather than read from production, so a
    // shortened constant fails the timing rows instead of moving their bar.
    private const float ApprovedWindow = 2f;
    private const float Window = 2f; // TakeoverAudioPolicy.PreparationWindowSeconds; only used for timeouts.
    // The approved startup deadline for a VideoPlayer-driven soundtrack (#861 plan), stated here.
    // Early: two frames of detection lag. Late: one 0.25 s watch poll plus three frames.
    private const float ApprovedStartupSeconds = 4f;
    private const float StartupEarlyTolerance = 2f / FixtureAudioPump.CaptureFramerate;
    private const float StartupLateTolerance = 0.25f + 3f / FixtureAudioPump.CaptureFramerate;

    private const string Natural = "natural";
    private const string Guard = "regression guard (expected PASS on 9b529e1)";

    private static readonly string[] TakeoverSourceNames = { "Y4NGZ_Soundtrack", "Y4NGZ_Alarm", "Y4NGZ_Drone", "Y4NGZ_MumbleAudio" };

    // ── Inputs ──────────────────────────────────────────────────────────────────────────────────
    private static string _monitorPath, _monitorSha, _corePath, _coreSha, _bepinexCore, _mediaSource, _resultsDirectory, _label;
    private static string _hostRoot, _clientRoot;
    private static HashSet<string> _selected;

    // ── Production handles ──────────────────────────────────────────────────────────────────────
    private static Assembly _monitor;
    private static Type _bootstrap, _registry, _manager, _plugin, _pluginHost, _patches, _youtube, _schema, _suitGate, _soundtrackMode;
    private static object _log, _config;
    private static Harmony _harmony;
    private static string _payloadMessage, _soundtrackMessage;

    // ── Fixture state ───────────────────────────────────────────────────────────────────────────
    private static FixtureAudioPump _pump;
    private static NetworkManager _network;
    private static TimeOfDay _time;
    private static AudioClip _builtInAlarm, _builtInVoice;
    private static bool _outputAvailable;
    private static int _quota = 100;
    private static float _orbitDelay = 1.5f;
    private static int _mainThread;
    private static Watch _watch;
    private static bool _isServer = true;
    private static readonly List<KeyValuePair<string, byte[]>> Captured = new List<KeyValuePair<string, byte[]>>();
    private static readonly List<string> UncachedYoutube = new List<string>();
    private static readonly List<string> ProductionExceptions = new List<string>();
    private static readonly List<LogLine> Logs = new List<LogLine>();

    // ── Load trace (observation only) ───────────────────────────────────────────────────────────
    // Every audio request created and every plugin routine started, in call order. Holding the
    // request keeps its finalizer from disposing it behind the row's back.
    private sealed class TracedRequest
    {
        public UnityWebRequest Request;
        public string File;
        public int Sequence;
        public MonoBehaviour StartedInside;
    }

    private sealed class TracedRoutine
    {
        public MonoBehaviour Owner;
        public int Sequence;
    }

    private static readonly List<TracedRequest> TracedRequests = new List<TracedRequest>();
    private static readonly List<TracedRoutine> TracedRoutines = new List<TracedRoutine>();
    private static readonly Stack<MonoBehaviour> StartingOn = new Stack<MonoBehaviour>();
    private static int _traceSequence;
    private static int _audioPreparations;
    private static FieldInfo _requestPointer;
    // C5's injected fault: the next audio request for this exact file finds it held open exclusively.
    private static string _holdOnRequest;
    private static FileStream _heldOpen;
    private static string _holdError;

    private struct LogLine
    {
        public int Frame;
        public string Level;
        public string Text;
    }

    private sealed class Row
    {
        public string Id, Name, Method, Exposes;
        public Func<RowResult, Task> Body;
        public bool NeedsOutput = true;
        // Plays a configured picture video: the takeover's monitor handoff waits for end of frame.
        public bool NeedsRenderedFrames;
        // Judges a VideoPlayer's own audio track: BLOCKED unless the H1 positive control was heard.
        public bool NeedsVideoTrack;
    }

    private sealed class RowResult
    {
        public string Id, Name, Method, Exposes, Status = "PASS";
        public readonly List<string> Failures = new List<string>();
        public readonly List<string> Evidence = new List<string>();
        public void Fail(string message) { Failures.Add(message); }
        public void Note(string message) { Evidence.Add(message); }
    }

    private sealed class RowAbort : Exception
    {
        public RowAbort(string message) : base(message) { }
    }

    /// <summary>
    /// The editor stopped advancing frames or rendering audio. Ends the whole run with exit 2 and the
    /// rows finished so far, instead of hanging until the runner's timeout.
    /// </summary>
    private sealed class HarnessStall : Exception
    {
        public HarnessStall(string message) : base(message) { }
    }

    // Real seconds without a new frame, or past a capture's own length, before the run is a stall.
    private const double StallSeconds = 20d;
    private const double HeartbeatSeconds = 15d;
    // Real seconds without one completed NextFrame before the run is declared frozen from the editor loop.
    private const double FrozenSeconds = 60d;
    private static double _nextHeartbeat;
    private static string _currentRow = "setup";
    private static long _progress, _progressSeen = -1;
    private static double _progressAt;
    // Set by H0: whether WaitForEndOfFrame ever resumes in this editor (batch mode renders no frames).
    private static bool _endOfFrameSeen;

    private static IEnumerator ProbeEndOfFrame()
    {
        yield return new WaitForEndOfFrame();
        _endOfFrameSeen = true;
    }

    // Set by H1: whether this editor gets a VideoPlayer's routed audio track to the listener at all.
    private static bool _videoTrackDelivered;

    /// <summary>
    /// One log line every 15 real seconds from the editor loop, which runs even when the player loop
    /// or the fixture's continuations do not: frames, rendered samples and DSP time tell a frozen
    /// loop from silent audio. A fixture that completes no frame wait for a minute ends the run (2).
    /// </summary>
    private static void Heartbeat()
    {
        double now = EditorApplication.timeSinceStartup;
        if (_progress != _progressSeen)
        {
            _progressSeen = _progress;
            _progressAt = now;
        }
        else if (now - _progressAt > FrozenSeconds)
        {
            EditorApplication.update -= Heartbeat;
            string message = $"the fixture completed no frame wait for {FrozenSeconds:0} s in row {_currentRow} "
                + $"(frame {Time.frameCount}, rendered {(_pump != null ? _pump.RenderedFrames : -1)}, dsp {AudioSettings.dspTime:F2})";
            Debug.Log("[TakeoverAudioFixture] HARNESS " + message);
            WriteHarnessFailure(new HarnessStall(message));
            EditorApplication.Exit(2);
            return;
        }
        if (now < _nextHeartbeat) return;
        _nextHeartbeat = now + HeartbeatSeconds;
        Debug.Log($"[TakeoverAudioFixture] heartbeat row={_currentRow} wall={now:F0}s frame={Time.frameCount} time={Time.time:F2} "
            + $"rendered={(_pump != null ? _pump.RenderedFrames : -1)} renderFailures={(_pump != null ? _pump.RenderFailures : -1)} "
            + $"dsp={AudioSettings.dspTime:F2} capture={(_pump != null ? _pump.Mode : "none")}");
    }

    /// <summary>One takeover: when it began, when its audio was decided, what existed then.</summary>
    private sealed class Run
    {
        public float BegunAt, DecidedAt;
    }

    /// <summary>Every production AudioSource created after a point, with its clip.</summary>
    private sealed class Watch
    {
        public readonly HashSet<int> Known = new HashSet<int>();
        public readonly List<string> Created = new List<string>();
        public float Since;
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Entry
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    internal static async Task<int> RunAll()
    {
        _mainThread = Thread.CurrentThread.ManagedThreadId;
        ReadArguments();
        Setup();
        EditorApplication.update -= Heartbeat;
        EditorApplication.update += Heartbeat;
        var results = new List<RowResult>();
        bool stalled = false, gateFailed = false;
        List<Row> rows = Rows();
        // H1 is the control for the rows that judge a VideoPlayer's track, so it runs with them.
        bool trackControl = _selected != null && rows.Any(row => row.NeedsVideoTrack && _selected.Contains(row.Id));
        foreach (Row row in rows)
        {
            if (row.Id != "H0" && _selected != null && !_selected.Contains(row.Id) && !(row.Id == "H1" && trackControl)) continue;
            try
            {
                RowResult result = await RunRow(row);
                // H0 is the capture gate, not a product rule: its failure is the harness's, and every
                // row that needs listener output is then BLOCKED rather than judged.
                if (row.Id == "H0" && result.Status != "PASS")
                {
                    result.Status = "HARNESS";
                    _outputAvailable = false;
                    gateFailed = true;
                    Debug.Log("[TakeoverAudioFixture] ROW H0 HARNESS: " + string.Join(" | ", result.Failures));
                }
                // H1 is a control, not a product rule: when it fails, only the rows that need a picture
                // player's track are BLOCKED; the rest still run.
                if (row.Id == "H1" && result.Status == "FAIL")
                {
                    result.Status = "HARNESS";
                    _videoTrackDelivered = false;
                    gateFailed = true;
                    Debug.Log("[TakeoverAudioFixture] ROW H1 HARNESS: " + string.Join(" | ", result.Failures));
                }
                results.Add(result);
            }
            catch (HarnessStall stall)
            {
                var stopped = new RowResult { Id = row.Id, Name = row.Name, Method = row.Method, Exposes = row.Exposes, Status = "HARNESS" };
                stopped.Fail("harness stall: " + stall.Message);
                results.Add(stopped);
                Debug.Log($"[TakeoverAudioFixture] ROW {row.Id} HARNESS: {stall.Message}");
                stalled = true;
                break;
            }
        }
        EditorApplication.update -= Heartbeat;
        WriteResults(results);
        _pump.StopCapture();
        // A BLOCKED row is a harness limit (H0, the end-of-frame gate or the H1 control), never a product verdict.
        if (stalled || gateFailed || results.Any(result => result.Status == "BLOCKED")) return 2;
        return results.All(result => result.Status == "PASS") ? 0 : 1;
    }

    private static List<Row> Rows() => new List<Row>
    {
        new Row { Id = "H0", Name = "harness: a fixture-owned tone reaches the listener capture and stops with its source", Method = "fixture",
            Exposes = "harness gate, not a product rule", Body = H0, NeedsOutput = false },
        new Row { Id = "H1", Name = "harness: a fixture-owned VideoPlayer built like the hidden soundtrack player gets clip_audio.mp4's 1250 Hz track to the listener and stops with it (positive control)",
            Method = "fixture", Exposes = "control for E5 and E10, not a product rule", Body = H1 },

        new Row { Id = "A1", Name = "local WAV soundtrack in Replace is heard and the whole built-in bed stays silent", Method = Natural, Exposes = Guard, Body = A1 },
        new Row { Id = "A2", Name = "local MP3 soundtrack in Mix is heard over the alarm, drone and voices", Method = Natural, Exposes = Guard, Body = A2 },
        new Row { Id = "A3", Name = "local OGG soundtrack in Replace is heard and the whole built-in bed stays silent", Method = Natural, Exposes = Guard, Body = A3 },
        new Row { Id = "A4", Name = "SoundtrackMode Off keeps the configured MP3 alarm and WAV/OGG voices instead of the built-in ones", Method = Natural, Exposes = Guard, Body = A4 },
        new Row { Id = "A5", Name = "a looping Replace soundtrack does not extend the takeover and the natural end silences it", Method = Natural, Exposes = Guard, Body = A5 },
        new Row { Id = "A6", Name = "SoundtrackVolume 0 in Replace is intentional silence: nothing heard and no fallback bed", Method = Natural, Exposes = Guard, Body = A6 },

        new Row { Id = "B1", Name = "Orbit Delay 0 with a cold cache: the configured alarm is heard on the first takeover", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: PlayAlarm decides in the frame the decode starts, so the built-in alarm plays", Body = B1 },
        new Row { Id = "B2", Name = "Orbit Delay 0 with a cold cache: a local Replace soundtrack is heard on the first takeover and the bed stays silent", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: ResolvePlan reads an empty cache and the takeover falls back to the bed", Body = B2 },
        new Row { Id = "B3", Name = "Orbit Delay 0 with a cold cache: configured voices are used on the first takeover", Method = Natural, Exposes = Guard, Body = B3 },
        new Row { Id = "B4", Name = "a soundtrack that is decoded only after the 2 s window: the takeover decides on time with the built-in bed, the late clip never starts mid-takeover, and the next takeover plays it",
            Method = "real MP3 request and decode; injected: production's loader coroutine, wrapped where it is started, observes its finished request only 4 s after sending it", Exposes = Guard, Body = B4 },
        new Row { Id = "B5", Name = "the debug skip-delay takeover still waits the 2 s preparation window before its first sound, with nothing to decode and with a warmed configured alarm", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: BeginTakeover(skipOrbitDelay: true) makes its first sound in the frame it starts, with no preparation window", Body = B5 },

        new Row { Id = "P1", Name = "host: publishing the quota payload decodes the verified alarm, voice and soundtrack before any takeover", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: nothing decodes until BeginTakeover", Body = P1 },
        new Row { Id = "P2", Name = "client: receiving the payload decodes the verified files, and its first zero-delay takeover hears them (emulated wire)", Method = "emulated wire (captured host bytes to the client handlers)",
            Exposes = "expected FAIL on 9b529e1: payload receipt does not start decoding; the client's first takeover hears the built-in alarm", Body = P2 },

        new Row { Id = "C1", Name = "a corrupt local Replace soundtrack keeps the built-in bed audible and is reported a bounded number of times", Method = Natural, Exposes = Guard, Body = C1 },
        new Row { Id = "C2", Name = "a partly invalid voice list plays only its valid clip; a wholly invalid list plays the built-in voices", Method = Natural, Exposes = Guard, Body = C2 },
        new Row { Id = "C3", Name = "a client hears the host's alarm only from an identical copy; a different or missing copy hears the built-in alarm (emulated wire)", Method = "emulated wire (captured host bytes to the client handlers)", Exposes = Guard, Body = C3 },
        new Row { Id = "C4", Name = "an overlong alarm name is never published or played as the different file its truncation names", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: the name is truncated to 120 characters, which is a different real file, and that file plays", Body = C4 },
        new Row { Id = "C5", Name = "a client alarm whose first decode fails with its loader alive is not retried inside that preparation; the next receipt of the same payload decodes the same verified file and it is heard (emulated wire)",
            Method = "injected (the client's file is held open exclusively while its first decode reads it) + emulated wire",
            Exposes = "expected FAIL on 9b529e1: receiving the payload starts no decode (P2), and a failed key is never loaded again", Body = C5 },

        new Row { Id = "D1", Name = "both load owners destroyed mid-decode and recreated: the next takeover decodes and plays the soundtrack", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: the static Loading key outlives the destroyed coroutine and no later request decodes", Body = D1 },
        new Row { Id = "D2", Name = "disconnect mid-decode, then a new lobby: no audio survives and the new host's selection plays", Method = Natural, Exposes = Guard, Body = D2 },
        new Row { Id = "D3", Name = "a decoded soundtrack clip destroyed after its takeover is decoded again for the next one", Method = "injected (Object.Destroy on the decoded clip)",
            Exposes = "expected FAIL on 9b529e1: the cache still holds the destroyed clip, so the next Replace falls back forever", Body = D3 },
        new Row { Id = "D4", Name = "a soundtrack file replaced under the same name plays its new content in the next takeover", Method = Natural, Exposes = Guard, Body = D4 },
        new Row { Id = "D5", Name = "an alarm file replaced under the same name plays its new content in the next host takeover, dialogue unchanged", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: the host reuses the quota's cached payload and its stale alarm hash", Body = D5 },
        new Row { Id = "D6", Name = "a slow decode from an abandoned selection never plays in the newer takeover", Method = Natural, Exposes = Guard, Body = D6 },
        new Row { Id = "D7", Name = "a real pending decode whose loader GameObject is deactivated has its request disposed and stops reading Loading before any new request; after reactivation it decodes and plays", Method = "natural (the fixture deactivates the loader's GameObject)",
            Exposes = "expected FAIL on 9b529e1 (publishing starts no decode, P1) and on candidate 01 (#861 R1: the request and its Loading entry outlive the stopped coroutine until a later request)", Body = D7 },
        new Row { Id = "D8", Name = "a real pending decode run by the fallback TakeoverManager (no plugin host) that is destroyed has its request disposed and stops reading Loading before any new request; a recreated manager decodes and plays it", Method = "natural (the fixture destroys the loader's GameObject)",
            Exposes = "expected FAIL on 9b529e1 (publishing starts no decode, P1) and on candidate 01 (#861 R1: the request and its Loading entry outlive the destroyed coroutine until a later request)", Body = D8 },
        new Row { Id = "D9", Name = "the soundtrack clip a running takeover captured keeps playing through a new selection and a reset, nothing swaps in late, and the next takeover plays the new selection",
            Method = "natural (a new quota publication and the registry's new-lobby reset arrive while the takeover plays)", Exposes = Guard + "; #861 pinning of captured clips", Body = D9 },

        new Row { Id = "E1", Name = "hidden-VideoPlayer YouTube soundtrack with an audio track: Replace is heard and the bed stays silent", Method = Natural, Exposes = Guard, Body = E1 },
        new Row { Id = "E2", Name = "hidden-VideoPlayer soundtrack with no audio track: Replace lifts, drone and voices return once, no late alarm or whine", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: a resolved plan keeps the bed suppressed and the takeover is silent", Body = E2 },
        new Row { Id = "E3", Name = "hidden-VideoPlayer soundtrack that fails to decode: Replace lifts, drone and voices return once, no late alarm or whine", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: errorReceived only stops the soundtrack and the takeover is silent", Body = E3 },
        new Row { Id = "E4", Name = "a later player error after the hidden soundtrack was heard: it stops, drone and voices return once, nothing revives after ForceRestore", Method = "injected (VideoPlayer error callback after playback)",
            Exposes = "expected FAIL on 9b529e1: the bed stays suppressed after the error", Body = E4 },
        new Row { Id = "E5", Name = "shared picture/audio VideoPlayer with an audio track: the picture player's track is heard and the bed stays silent", Method = Natural, Exposes = Guard, Body = E5,
            NeedsRenderedFrames = true, NeedsVideoTrack = true },
        new Row { Id = "E6", Name = "shared picture/audio VideoPlayer with no audio track: Replace lifts, drone and voices return once, no late alarm or whine", Method = Natural,
            Exposes = "expected FAIL on 9b529e1: ReuseVideoTrack keeps the bed suppressed and the takeover is silent", Body = E6, NeedsRenderedFrames = true },
        new Row { Id = "E7", Name = "a local Replace soundtrack that stops mid-takeover and will not restart: it stays silent, drone and voices return once, no late alarm or whine", Method = "injected (the soundtrack AudioSource is disabled and stopped mid-takeover)",
            Exposes = "expected FAIL on 9b529e1: the loop watch keeps retrying a source that cannot play and the bed never returns", Body = E7 },
        new Row { Id = "E8", Name = "PlayVideoSound: a playing Mix soundtrack mutes the configured video's own track", Method = Natural, Exposes = Guard, Body = E8,
            NeedsRenderedFrames = true },
        new Row { Id = "E9", Name = "a hidden soundtrack VideoPlayer that never prepares and reports no error: Replace holds until the approved 4 s startup deadline and lifts there, drone and voices return once, no late alarm or whine",
            Method = "injected (the hidden soundtrack VideoPlayer is stopped every frame from creation, so it stays unprepared with no error)",
            Exposes = "expected FAIL on 9b529e1: nothing watches a soundtrack player that never prepares, so the takeover stays silent", Body = E9 },
        new Row { Id = "E10", Name = "a later error on the shared picture/audio VideoPlayer after its track was heard: the track stops, drone and voices return once, no late alarm or whine",
            Method = "injected (VideoPlayer error callback on the shared player after playback)",
            Exposes = "expected FAIL on 9b529e1: the picture player's error handler leaves Replace suppression in force", Body = E10, NeedsRenderedFrames = true, NeedsVideoTrack = true },

        new Row { Id = "S1", Name = "SoundtrackMode Off publishes without throwing and a 1.0-layout reader parses both messages exactly", Method = "emulated wire (captured host bytes)",
            Exposes = Guard + "; #782", Body = S1, NeedsOutput = false },
        new Row { Id = "S2", Name = "published names, hashes, mode and volume round-trip through the real writer and receive handlers; other senders are ignored", Method = "emulated wire (captured host bytes to the client handlers)",
            Exposes = Guard, Body = S2, NeedsOutput = false },
    };

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Setup
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    private static void ReadArguments()
    {
        _monitorPath = Argument("-monitorAssembly");
        _monitorSha = Argument("-monitorSha256");
        _corePath = Argument("-coreAssembly");
        _coreSha = Argument("-coreSha256");
        _bepinexCore = Argument("-bepinexCore");
        _mediaSource = Argument("-mediaSource");
        _resultsDirectory = Argument("-resultsDirectory");
        _label = Argument("-fixtureLabel");
        string rows = Argument("-rows");
        _selected = string.Equals(rows, "all", StringComparison.OrdinalIgnoreCase)
            ? null
            : new HashSet<string>(rows.Split(',').Select(row => row.Trim()).Where(row => row.Length > 0), StringComparer.OrdinalIgnoreCase);
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        // Short roots: the overlong-name row needs a 125-character file name under MAX_PATH.
        _hostRoot = Path.Combine(project, "b", "h");
        _clientRoot = Path.Combine(project, "b", "c");
    }

    private static string Argument(string name)
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, name);
        if (index < 0 || index + 1 >= arguments.Length) throw new ArgumentException("Missing command-line argument " + name);
        return arguments[index + 1];
    }

    private static void Setup()
    {
        Application.runInBackground = true;
        Application.logMessageReceivedThreaded += OnUnityLog;
        foreach (string root in new[] { _hostRoot, _clientRoot })
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
        }

        Require(Sha256(_monitorPath) == _monitorSha.ToLowerInvariant(), "the Monitor Takeover DLL on disk is not the one the runner recorded");
        Require(Sha256(_corePath) == _coreSha.ToLowerInvariant(), "the Core DLL on disk is not the one the runner recorded");
        var libraries = new List<string> { _corePath };
        libraries.AddRange(Directory.GetFiles(_bepinexCore, "*.dll"));
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
        {
            string file = new AssemblyName(args.Name).Name + ".dll";
            string found = libraries.FirstOrDefault(path => string.Equals(Path.GetFileName(path), file, StringComparison.OrdinalIgnoreCase));
            return found == null ? null : Assembly.LoadFrom(found);
        };
        UseProfile(_hostRoot);

        _monitor = Assembly.LoadFrom(_monitorPath);
        _bootstrap = Type("Y4NGZCompany.Bootstrap.TakeoverBootstrap");
        _registry = Type("Y4NGZCompany.Core.QuotaProgressionRegistry");
        _manager = Type("Y4NGZCompany.ShipSystems.Takeover.TakeoverManager");
        _plugin = Type("Y4NGZCompany.ShipSystems.Takeover.MonitorTakeoverPlugin");
        _pluginHost = Type("Y4NGZCompany.ShipSystems.Takeover.MonitorTakeoverHost");
        _patches = Type("Y4NGZCompany.ShipSystems.Takeover.Patches");
        _youtube = Type("Y4NGZCompany.Core.YoutubeVideoResolver");
        _schema = Type("Y4NGZCompany.ShipSystems.Takeover.MonitorTakeoverConfigSchemaMigration");
        _suitGate = Type("Y4NGZCompany.Core.QuotaProgressionSuitGate");
        _soundtrackMode = Type("Y4NGZCompany.Core.TakeoverSoundtrackMode");
        _payloadMessage = (string)AccessTools.Field(_registry, "PayloadMessage").GetValue(null);
        _soundtrackMessage = (string)AccessTools.Field(_registry, "SoundtrackMessage").GetValue(null);

        _harmony = new Harmony("y4ngz.monitortakeover.native-audio-fixture");
        PatchBoundaries();
        PatchTrace();

        Assembly bepinex = Assembly.Load("BepInEx");
        Type logType = bepinex.GetType("BepInEx.Logging.ManualLogSource", true);
        _log = Activator.CreateInstance(logType, "Y4NGZMonitorTakeover");
        EventInfo logEvent = logType.GetEvent("LogEvent");
        logEvent.AddEventHandler(_log, Delegate.CreateDelegate(logEvent.EventHandlerType,
            typeof(TakeoverAudioFixture).GetMethod(nameof(OnProductionLog), BindingFlags.NonPublic | BindingFlags.Static)));
        AccessTools.Field(_bootstrap, "Log").SetValue(null, _log);

        Type configType = bepinex.GetType("BepInEx.Configuration.ConfigFile", true);
        string configPath = Path.Combine(_hostRoot, "config", "com.y4ngz.company.monitortakeover.cfg");
        _config = Activator.CreateInstance(configType, configPath, true);
        AccessTools.Field(_bootstrap, "Config").SetValue(null, _config);
        AccessTools.Method(_bootstrap, "BindConfig").Invoke(null, null);
        AccessTools.Method(_registry, "Initialize").Invoke(null, new[] { _config, _log });
        // The candidate gates registry-triggered preparation on a successful plugin initialize.
        MethodInfo presentationActive = AccessTools.PropertySetter(_bootstrap, "PresentationActive");
        if (presentationActive != null) presentationActive.Invoke(null, new object[] { true });

        _builtInAlarm = ToneClip("FixtureBuiltInAlarm", BuiltInAlarm, 2f);
        _builtInVoice = ToneClip("FixtureBuiltInVoice", BuiltInVoice, 0.8f);
        AccessTools.Field(_bootstrap, "AlarmClip").SetValue(null, _builtInAlarm);
        AccessTools.Field(_bootstrap, "MumbleClips").SetValue(null, new[] { _builtInVoice });

        new GameObject("FixtureListener").AddComponent<AudioListener>();
        _pump = new GameObject("FixtureAudioPump").AddComponent<FixtureAudioPump>();
        var round = new GameObject("FixtureRound").AddComponent<FixtureRound>();
        round.inShipPhase = true;
        Singleton(typeof(StartOfRound), round);
        _time = new GameObject("FixtureTimeOfDay").AddComponent<FixtureTimeOfDay>();
        Singleton(typeof(TimeOfDay), _time);

        var network = new GameObject("FixtureNetworkManager");
        _network = network.AddComponent<NetworkManager>();
        _network.NetworkConfig = new NetworkConfig();
        AccessTools.PropertySetter(typeof(NetworkManager), nameof(NetworkManager.Singleton)).Invoke(null, new object[] { _network });
        NewLobby();
        AccessTools.PropertySetter(typeof(NetworkManager), nameof(NetworkManager.IsListening)).Invoke(_network, new object[] { true });
        IsServer = true;

        EnsurePluginHost();
        EnsureManager();
        _outputAvailable = _pump.StartCapture();
        Debug.Log($"[TakeoverAudioFixture] capture={_outputAvailable} rate={_pump.SampleRate} channels={_pump.Channels} label={_label}");
    }

    private static Type Type(string name) => _monitor.GetType(name, true);

    private static void PatchBoundaries()
    {
        foreach (Type type in new[] { typeof(StartOfRound), typeof(TimeOfDay) })
            SkipDeclared(type, "Awake", "Start", "OnEnable", "OnDisable", "Update", "LateUpdate", "FixedUpdate", "OnDestroy");
        SkipDeclared(typeof(NetworkManager), "Awake", "OnEnable", "OnDisable", "OnDestroy", "OnValidate", "Update", "LateUpdate", "OnApplicationQuit");
        // NetworkManager.IsServer is a two-field read the JIT may inline into the plugin, so the role
        // is set on the real NetworkClient state it reads rather than patched.
        foreach (MethodInfo send in typeof(CustomMessagingManager).GetMethods(BindingFlags.Instance | BindingFlags.Public))
        {
            if (send.Name == "SendNamedMessageToAll") Prefix(send, nameof(CaptureToAll));
            else if (send.Name == "SendNamedMessage") Prefix(send, nameof(CaptureToSome));
        }
        Prefix(AccessTools.Method(_manager, "OverrideMonitors"), nameof(Skip));
        Prefix(AccessTools.Method(_manager, "ShowDialogue"), nameof(SkipRoutine));
        Prefix(AccessTools.Method(_registry, "ApplyRewardsThroughQuota"), nameof(Skip));
        Prefix(AccessTools.Method(_suitGate, "OnUnlockStateMaybeChanged"), nameof(Skip));
        Prefix(AccessTools.Method(_suitGate, "RefreshRack"), nameof(Skip));
        // No network: Prefetch is small enough to be inlined, so the two downloads behind it are
        // blocked as well.
        Prefix(AccessTools.Method(_youtube, "Prefetch"), nameof(BlockPrefetch));
        Prefix(AccessTools.Method(_youtube, "EnsureYtDlpAsync"), nameof(NoTool));
        Prefix(AccessTools.Method(_youtube, "EnsureFfmpegAsync"), nameof(NoTool));
    }

    private static void PatchTrace()
    {
        _requestPointer = AccessTools.Field(typeof(UnityWebRequest), "m_Ptr");
        Require(_requestPointer != null && _requestPointer.FieldType == typeof(IntPtr), "harness: UnityWebRequest.m_Ptr is missing, so disposal cannot be observed");
        MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), nameof(MonoBehaviour.StartCoroutine), new[] { typeof(IEnumerator) });
        Require(start != null, "harness: MonoBehaviour.StartCoroutine(IEnumerator) is missing");
        _harmony.Patch(start,
            prefix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(TraceRoutineStart)),
            postfix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(TraceRoutineStarted)));
        foreach (MethodInfo get in typeof(UnityWebRequestMultimedia).GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (get.Name == nameof(UnityWebRequestMultimedia.GetAudioClip))
                _harmony.Patch(get, postfix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(TraceAudioRequest)));
        }
        // Whatever this build calls its audio preparation and request steps; a name a build lacks
        // only means it has no such step.
        Type overrides = Type("Y4NGZCompany.ShipSystems.Takeover.TakeoverAudioOverrides");
        foreach (MethodInfo method in overrides.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (method.Name is "Prepare" or "PreparePayload" or "SelectSoundtrack" or "EnsureRequested" or "Request")
                _harmony.Patch(method, prefix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(CountAudioPreparation)));
        }
        // B4: the production loader coroutine (Load on the candidates, LoadClip on 9b529e1), wrapped
        // where it is started, and only while B4 arms a delay. Its request still runs and decodes for
        // real. Not a postfix on the loader itself: 9b529e1's 15-byte LoadClip stub ran unwrapped under
        // one (A05: no DelayedLoad frame in its coroutine stack), while the candidates' 22-byte Load
        // was wrapped.
        _loaderOwner = overrides;
        _harmony.Patch(start, prefix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(WrapLoad)));
    }

    private static void TraceRoutineStart(MonoBehaviour __instance, IEnumerator __0, out bool __state)
    {
        __state = __0 != null && __0.GetType().Assembly == _monitor;
        if (!__state) return;
        TracedRoutines.Add(new TracedRoutine { Owner = __instance, Sequence = ++_traceSequence });
        StartingOn.Push(__instance);
    }

    private static void TraceRoutineStarted(bool __state)
    {
        if (__state && StartingOn.Count > 0) StartingOn.Pop();
    }

    private static void TraceAudioRequest(UnityWebRequest __result)
    {
        if (__result == null) return;
        string local;
        try { local = new Uri(__result.url).LocalPath; }
        catch (Exception) { local = string.Empty; }
        TracedRequests.Add(new TracedRequest
        {
            Request = __result,
            File = Path.GetFileName(local),
            Sequence = ++_traceSequence,
            StartedInside = StartingOn.Count > 0 ? StartingOn.Peek() : null,
        });
        // Taken before the request is sent, so the request's own read is the first to meet the hold.
        if (_holdOnRequest != null && _heldOpen == null && local.Length > 0
            && string.Equals(Path.GetFullPath(local), _holdOnRequest, StringComparison.OrdinalIgnoreCase))
        {
            try { _heldOpen = new FileStream(_holdOnRequest, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception exception) { _holdError = exception.GetType().Name + ": " + exception.Message; }
        }
    }

    private static void CountAudioPreparation() => _audioPreparations++;

    // Armed by B4 only; null otherwise, so every other row's loads run unwrapped.
    private static string _delayFile;
    private static float _delaySeconds;
    // What the armed loader did: yielded its sent request's operation, and what that request held
    // when the held loader resumed.
    private static bool _delaySent, _delayResumed, _delayDoneAtResume;
    private static string _delayResultAtResume;
    private static float _delayHeldFor;

    private static Type _loaderOwner;

    private static void WrapLoad(ref IEnumerator __0)
    {
        if (_delayFile == null || __0 == null) return;
        Type routine = __0.GetType();
        if (routine.DeclaringType == _loaderOwner
            && (routine.Name.StartsWith("<Load>", StringComparison.Ordinal) || routine.Name.StartsWith("<LoadClip>", StringComparison.Ordinal)))
            __0 = new DelayedLoad(__0, _delayFile, _delaySeconds);
    }

    /// <summary>
    /// Injected fault: the loader of one file resumes only a fixed real time after its request was
    /// sent. The request, its decode and everything the loader then does are production's own.
    /// </summary>
    private sealed class DelayedLoad : IEnumerator
    {
        private readonly IEnumerator _inner;
        private readonly string _file;
        private readonly float _seconds;
        private float _resumeAt = -1f, _sentAt;
        private UnityWebRequestAsyncOperation _operation;

        public DelayedLoad(IEnumerator inner, string file, float seconds)
        {
            _inner = inner;
            _file = file;
            _seconds = seconds;
        }

        public object Current { get; private set; }

        public bool MoveNext()
        {
            if (_resumeAt >= 0f)
            {
                if (Time.realtimeSinceStartup < _resumeAt) { Current = null; return true; }
                _resumeAt = -1f;
                // Read before production's loader resumes: it disposes the request right after.
                _delayResumed = true;
                _delayHeldFor = Time.realtimeSinceStartup - _sentAt;
                try
                {
                    _delayDoneAtResume = _operation.isDone;
                    _delayResultAtResume = _operation.webRequest.result.ToString();
                }
                catch (Exception exception)
                {
                    _delayResultAtResume = "unreadable: " + exception.GetType().Name;
                }
            }
            bool more = _inner.MoveNext();
            Current = _inner.Current;
            if (more && Current is UnityWebRequestAsyncOperation operation && Names(operation.webRequest))
            {
                _operation = operation;
                _sentAt = Time.realtimeSinceStartup;
                _resumeAt = _sentAt + _seconds;
                _delaySent = true;
            }
            return more;
        }

        public void Reset() => throw new NotSupportedException();

        private bool Names(UnityWebRequest request)
        {
            try { return string.Equals(Path.GetFileName(new Uri(request.url).LocalPath), _file, StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }
    }

    private static void ClearTrace()
    {
        TracedRequests.Clear();
        TracedRoutines.Clear();
        StartingOn.Clear();
    }

    private static void ReleaseHold()
    {
        _holdOnRequest = null;
        _holdError = null;
        if (_heldOpen != null) { _heldOpen.Dispose(); _heldOpen = null; }
    }

    private static void SkipDeclared(Type type, params string[] names)
    {
        foreach (string name in names)
        {
            MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (method != null) _harmony.Patch(method, prefix: new HarmonyMethod(typeof(TakeoverAudioFixture), nameof(Skip)));
        }
    }

    private static void Prefix(MethodBase method, string prefix)
    {
        Require(method != null, "fixture boundary missing for " + prefix);
        _harmony.Patch(method, prefix: new HarmonyMethod(typeof(TakeoverAudioFixture), prefix));
    }

    private static bool Skip() => false;

    private static bool SkipRoutine(ref IEnumerator __result)
    {
        __result = Empty();
        return false;
    }

    private static IEnumerator Empty() { yield break; }

    /// <summary>The peer role, written into the NetworkClient that NetworkManager.IsServer reads.</summary>
    internal static bool IsServer
    {
        get => _isServer;
        set
        {
            _isServer = value;
            if (_network == null) return;
            FieldInfo connectionField = AccessTools.Field(typeof(NetworkManager), "ConnectionManager");
            object connection = connectionField.GetValue(_network);
            if (connection == null)
            {
                connection = Activator.CreateInstance(connectionField.FieldType, true);
                connectionField.SetValue(_network, connection);
            }
            FieldInfo clientField = AccessTools.Field(connection.GetType(), "LocalClient");
            object client = clientField.GetValue(connection);
            if (client == null)
            {
                client = Activator.CreateInstance(clientField.FieldType, true);
                clientField.SetValue(connection, client);
            }
            AccessTools.PropertySetter(client.GetType(), "IsServer").Invoke(client, new object[] { value });
            AccessTools.PropertySetter(client.GetType(), "IsClient").Invoke(client, new object[] { true });
            if (_network.IsServer != value) throw new InvalidOperationException("NetworkManager.IsServer did not follow the fixture role");
        }
    }

    private static bool NoTool(ref Task<string> __result)
    {
        __result = Task.FromResult<string>(null);
        return false;
    }

    private static bool CaptureToAll(string __0, FastBufferWriter __1)
    {
        Captured.Add(new KeyValuePair<string, byte[]>(__0, __1.ToArray()));
        return false;
    }

    private static bool CaptureToSome(string __0, FastBufferWriter __2)
    {
        Captured.Add(new KeyValuePair<string, byte[]>(__0, __2.ToArray()));
        return false;
    }

    private static bool BlockPrefetch(string __0)
    {
        try
        {
            object[] probe = { __0, null };
            bool link = (bool)AccessTools.Method(_youtube, "IsYoutubeUrl").Invoke(null, new object[] { __0 });
            if (link && !(bool)AccessTools.Method(_youtube, "TryGetCachedVideo").Invoke(null, probe))
                lock (UncachedYoutube) UncachedYoutube.Add(__0);
        }
        catch { }
        return false;
    }

    private static void OnProductionLog(object sender, EventArgs args)
    {
        string level = args.GetType().GetProperty("Level")?.GetValue(args)?.ToString() ?? "?";
        string text = args.GetType().GetProperty("Data")?.GetValue(args)?.ToString() ?? string.Empty;
        int frame = Thread.CurrentThread.ManagedThreadId == _mainThread ? Time.frameCount : -1;
        lock (Logs) Logs.Add(new LogLine { Frame = frame, Level = level, Text = text });
        Debug.Log("[MonitorTakeover " + level + "] " + text);
    }

    private static void OnUnityLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Exception) return;
        if ((stackTrace ?? string.Empty).IndexOf("Y4NGZCompany", StringComparison.Ordinal) < 0) return;
        lock (ProductionExceptions) ProductionExceptions.Add(condition);
    }

    private static void UseProfile(string bepinexRoot)
    {
        Type paths = Assembly.Load("BepInEx").GetType("BepInEx.Paths", true);
        AccessTools.Method(paths, "SetExecutablePath").Invoke(null, new object[]
        {
            EditorApplication.applicationPath, bepinexRoot,
            Path.GetDirectoryName(typeof(StartOfRound).Assembly.Location), Array.Empty<string>()
        });
        Directory.CreateDirectory((string)AccessTools.Property(paths, "ConfigPath").GetValue(null));
    }

    private static void Singleton(Type type, object value)
    {
        MethodInfo setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        FieldInfo field = AccessTools.Field(type, "Instance") ?? AccessTools.Field(type, "<Instance>k__BackingField");
        Require(field != null, "no Instance member on " + type.Name);
        field.SetValue(null, value);
    }

    private static void NewLobby()
    {
        object messaging = Activator.CreateInstance(typeof(CustomMessagingManager),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { _network }, null);
        AccessTools.PropertySetter(typeof(NetworkManager), nameof(NetworkManager.CustomMessagingManager)).Invoke(_network, new[] { messaging });
    }

    private static void EnsurePluginHost()
    {
        var current = AccessTools.PropertyGetter(_plugin, "CoroutineHost").Invoke(null, null) as MonoBehaviour;
        if (current != null) return;
        var host = (MonoBehaviour)new GameObject("FixturePluginHost").AddComponent(_pluginHost);
        AccessTools.PropertySetter(_plugin, "CoroutineHost").Invoke(null, new object[] { host });
    }

    private static void EnsureManager()
    {
        if (Manager == null) AccessTools.Method(_manager, "EnsureInstance").Invoke(null, null);
        Require(Manager != null, "TakeoverManager.EnsureInstance produced no manager");
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Row driver
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    private static async Task<RowResult> RunRow(Row row)
    {
        var result = new RowResult { Id = row.Id, Name = row.Name, Method = row.Method, Exposes = row.Exposes };
        if (row.NeedsOutput && !_outputAvailable)
        {
            result.Status = "BLOCKED";
            result.Fail("listener output capture is unavailable in this editor (see H0); no audio verdict is possible");
            return result;
        }
        if (row.NeedsRenderedFrames && !_endOfFrameSeen)
        {
            result.Status = "BLOCKED";
            result.Fail("this editor never reached end of frame (see H0), so the takeover's configured picture video can neither start nor hand the "
                + "monitors over; run with -Interactive");
            return result;
        }
        if (row.NeedsVideoTrack && !_videoTrackDelivered)
        {
            result.Status = "BLOCKED";
            result.Fail("this editor never got a fixture-owned VideoPlayer's routed 1250 Hz track to the listener (the H1 positive control), so a silent "
                + "video track here would not be the product's");
            return result;
        }

        int exceptionsBefore;
        lock (ProductionExceptions) exceptionsBefore = ProductionExceptions.Count;
        _currentRow = row.Id;
        Debug.Log("[TakeoverAudioFixture] ROW " + row.Id + " start");
        try
        {
            await ResetForRow();
            await row.Body(result);
        }
        catch (HarnessStall)
        {
            throw;
        }
        catch (RowAbort abort)
        {
            result.Fail(abort.Message);
        }
        catch (Exception exception)
        {
            Exception root = exception.GetBaseException();
            result.Fail("fixture exception " + root.GetType().Name + ": " + root.Message);
            Debug.LogException(exception);
        }

        try
        {
            if (row.NeedsOutput) await EndAndExpectSilence(result);
            else if (ManagerActive) ForceRestore("fixture: row end");
        }
        catch (HarnessStall)
        {
            throw;
        }
        catch (Exception exception)
        {
            result.Fail("teardown: " + exception.GetBaseException().Message);
        }
        _watch = null;

        lock (ProductionExceptions)
        {
            for (int index = exceptionsBefore; index < ProductionExceptions.Count; index++)
                result.Fail("unhandled production exception: " + ProductionExceptions[index]);
        }
        result.Status = result.Failures.Count == 0 ? "PASS" : "FAIL";
        Debug.Log($"[TakeoverAudioFixture] ROW {row.Id} {result.Status}: {string.Join(" | ", result.Failures)}");
        return result;
    }

    private static async Task ResetForRow()
    {
        if (ManagerActive) ForceRestore("fixture: row reset");
        await Frames(2);
        UseProfile(_hostRoot);
        IsServer = true;
        NextQuota();
        Configure();
        Captured.Clear();
        ClearTrace();
        EnsurePluginHost();
        EnsureManager();
    }

    private static void NextQuota()
    {
        _quota++;
        _time.timesFulfilledQuota = _quota;
    }

    /// <summary>ForceRestore, then nothing of the takeover may remain audible or alive.</summary>
    private static async Task EndAndExpectSilence(RowResult result)
    {
        if (ManagerActive) ForceRestore("fixture: row end");
        await Until(() => ProductionSources().Count == 0, 3f);
        await Frames(4);
        float[] after = await Listen(0.5f);
        foreach (float tone in new[] { Theme, ThemeV2, VideoTrack, Alarm, AlarmV2, Foreign, VoiceA, VoiceB, VoiceC, BuiltInAlarm, BuiltInVoice, Drone })
        {
            float level = PeakLevel(after, tone);
            if (level > Silent) result.Fail($"{tone:0} Hz still heard after ForceRestore ({level:F4})");
        }
        foreach (string name in TakeoverSourceNames)
        {
            int count = CountNamed(name);
            if (count > 0) result.Fail($"{count} '{name}' source(s) survived ForceRestore");
        }
        int players = Object.FindObjectsOfType<VideoPlayer>(true).Count(player => !player.gameObject.name.StartsWith("Fixture", StringComparison.Ordinal));
        if (players > 0) result.Fail(players + " production VideoPlayer(s) survived ForceRestore");
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Rows
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    private static async Task H0(RowResult r)
    {
        // Only a passing gate turns the audio rows on.
        bool started = _outputAvailable;
        _outputAvailable = false;
        AudioConfiguration audio = AudioSettings.GetConfiguration();
        r.Note($"AudioRenderer capture={started} rate={_pump.SampleRate} channels={_pump.Channels} batchmode={Application.isBatchMode} "
            + $"config: speakerMode={audio.speakerMode} dspBuffer={audio.dspBufferSize} sampleRate={audio.sampleRate} realVoices={audio.numRealVoices} "
            + $"driverCaps={AudioSettings.driverCapabilities} listeners={Object.FindObjectsOfType<AudioListener>().Length}");
        Require(started, "AudioRenderer.Start() returned false");

        // Frames and rendered samples must both advance before any tone can be judged. End of frame
        // is probed alongside: the monitor handoff of a configured picture video waits for it.
        _endOfFrameSeen = false;
        _pump.StartCoroutine(ProbeEndOfFrame());
        long renderedBefore = _pump.RenderedFrames;
        double dspBefore = AudioSettings.dspTime, wallBefore = EditorApplication.timeSinceStartup;
        await Frames(30);
        r.Note($"end of frame reached within 30 frames: {_endOfFrameSeen} (rows that play a configured picture video need it)");
        long rendered = _pump.RenderedFrames - renderedBefore;
        r.Note($"30 frames took {EditorApplication.timeSinceStartup - wallBefore:F2}s wall: {rendered} samples rendered, "
            + $"dsp advanced {AudioSettings.dspTime - dspBefore:F3}s, render failures {_pump.RenderFailures}");
        if (rendered == 0)
        {
            // Root cause, not only the symptom: does the editor's audio system run without the
            // renderer, and does the listener itself output anything to capture instead?
            AudioListener listener = Object.FindObjectOfType<AudioListener>();
            Require(listener != null, "harness: there is no AudioListener to capture at");
            _pump.UseListenerCapture(listener);
            long listenerBefore = _pump.RenderedFrames;
            double dspFree = AudioSettings.dspTime, wallFree = EditorApplication.timeSinceStartup;
            await Frames(30);
            rendered = _pump.RenderedFrames - listenerBefore;
            r.Note($"AudioRenderer delivered nothing; with it stopped, 30 frames ({EditorApplication.timeSinceStartup - wallFree:F2}s wall) advanced dsp "
                + $"{AudioSettings.dspTime - dspFree:F3}s and the listener output {rendered} samples (dsp 0 means this editor's audio system is not running at all)");
        }
        r.Note("capture mode " + _pump.Mode);
        Require(rendered > 0, "neither AudioRenderer nor the AudioListener produced samples over 30 frames; this editor produces no listener output, so no audio verdict is possible");

        var probe = new GameObject("FixtureToneProbe");
        try
        {
            AudioSource source = probe.AddComponent<AudioSource>();
            source.clip = ToneClip("FixtureProbeTone", Theme, 1f);
            source.loop = true;
            source.spatialBlend = 0f;
            source.Play();
            await Frames(6);
            float[] on = await Listen(0.5f);
            source.Stop();
            await Frames(6);
            float[] off = await Listen(0.5f);
            r.Note("playing " + Levels(on, Theme) + "; stopped " + Levels(off, Theme) + $"; render failures {_pump.RenderFailures}");
            if (PeakLevel(on, Theme) < 0.2f) r.Fail("a 0.5-amplitude fixture tone was not captured at the listener");
            if (PeakLevel(off, Theme) > Silent) r.Fail("the capture still holds the tone after its source stopped");
        }
        finally
        {
            Object.Destroy(probe);
        }
        _outputAvailable = r.Failures.Count == 0;
    }

    /// <summary>
    /// Control for E5 and E10, with no production code involved: a fixture-owned VideoPlayer built
    /// the way the hidden soundtrack player is (StartSoundtrack) plays clip_audio.mp4 with its track
    /// routed to a 2D AudioSource on its own GameObject (as Y4NGZ_Soundtrack: volume 0.8, loop, no
    /// playOnAwake). Unless 1250 Hz reaches the listener while it plays and is gone after Stop, with
    /// no player error, this editor cannot judge a video track. playOnAwake goes false before url:
    /// set after it, the player starts itself and its AudioSource never plays (receipt
    /// native/receipts/h1-setter-order-a05.txt).
    /// </summary>
    private static async Task H1(RowResult r)
    {
        _videoTrackDelivered = false;
        string path = Path.Combine(_mediaSource, "clip_audio.mp4");
        Require(File.Exists(path), "harness: the generated media has no clip_audio.mp4");
        r.Note($"batchmode={Application.isBatchMode} endOfFrame={_endOfFrameSeen}");
        var carrier = new GameObject("FixtureVideoControl");
        var target = new GameObject("FixtureVideoControlSource");
        var texture = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32);
        var errors = new List<string>();
        try
        {
            texture.Create();
            AudioSource source = target.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.volume = 0.8f;
            source.loop = true;
            source.playOnAwake = false;
            VideoPlayer player = carrier.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = new Uri(path).AbsoluteUri;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = texture;
            player.isLooping = true;
            player.skipOnDrop = true;
            player.waitForFirstFrame = false;
            player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetTargetAudioSource(0, source);
            player.errorReceived += (_, message) => errors.Add(message);
            float started = Time.time;
            player.Prepare();
            player.Play();
            await Until(() => player.isPrepared || errors.Count > 0, 8f);
            bool prepared = player.isPrepared;
            r.Note($"prepared={prepared} {Time.time - started:F2}s after Prepare()");
            bool heard = prepared && await UntilHeard(VideoTrack, 4f);
            float[] on = await Listen(0.5f);
            r.Note($"while playing {Levels(on, VideoTrack)} {VideoState(player, source)}");
            player.Stop();
            await Frames(6);
            float[] off = await Listen(0.5f);
            r.Note($"after Stop {Levels(off, VideoTrack)}; errors [{string.Join("; ", errors)}]");
            if (!heard || PeakLevel(on, VideoTrack) < Heard || PeakLevel(off, VideoTrack) > Silent || errors.Count > 0)
                r.Fail("the positive control never got clip_audio.mp4's 1250 Hz track to the listener and stopped with it, so this editor cannot judge a video track");
        }
        finally
        {
            Object.Destroy(carrier);
            Object.Destroy(target);
            // The player lets go of its RenderTexture before the texture is released.
            await Frames(2);
            texture.Release();
            Object.Destroy(texture);
        }
        _videoTrackDelivered = r.Failures.Count == 0;
    }

    private static string VideoState(VideoPlayer player, AudioSource source)
    {
        string track = player.audioTrackCount > 0
            ? $"enabled0={player.IsAudioTrackEnabled(0)} channels0={player.GetAudioChannelCount(0)} rate0={player.GetAudioSampleRate(0)} "
            : string.Empty;
        return $"mode={player.audioOutputMode} tracks={player.audioTrackCount} controlled={player.controlledAudioTrackCount} {track}"
            + $"targetIsSource={ReferenceEquals(player.GetTargetAudioSource(0), source)} timeReference={player.timeReference} timeUpdateMode={player.timeUpdateMode} "
            + $"isPlaying={player.isPlaying} time={player.time:F2} frame={player.frame}; source activeAndEnabled={source.isActiveAndEnabled} mute={source.mute} "
            + $"volume={source.volume:F2} isPlaying={source.isPlaying} mixer={(source.outputAudioMixerGroup != null ? source.outputAudioMixerGroup.name : "none")}; "
            + $"AudioListener.pause={AudioListener.pause}";
    }

    private static async Task A1(RowResult r)
    {
        Place("theme.wav", "a1_theme.wav");
        Configure(soundtrack: "a1_theme.wav", mode: "Replace");
        await ReplaceIsHeard(r, Theme, "the WAV soundtrack");
    }

    private static async Task A2(RowResult r)
    {
        Place("theme.mp3", "a2_theme.mp3");
        Configure(soundtrack: "a2_theme.mp3", mode: "Mix");
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Theme, BuiltInAlarm);
        ExpectHeard(r, opening, Theme, "the MP3 soundtrack");
        ExpectHeard(r, opening, BuiltInAlarm, "the alarm under Mix");
        float[] bed = await Bed(r, run, Theme, Drone, BuiltInVoice);
        ExpectHeard(r, bed, Theme, "the looping MP3 soundtrack");
        ExpectHeard(r, bed, Drone, "the drone under Mix");
        ExpectHeard(r, bed, BuiltInVoice, "the voices under Mix");
        ExpectSingleSources(r);
    }

    private static async Task A3(RowResult r)
    {
        Place("theme.ogg", "a3_theme.ogg");
        Configure(soundtrack: "a3_theme.ogg", mode: "Replace");
        await ReplaceIsHeard(r, Theme, "the OGG soundtrack");
    }

    private static async Task A4(RowResult r)
    {
        Place("alarm.mp3", "a4_alarm.mp3");
        Place("voice_c.wav", "a4_voice_c.wav");
        Place("voice_b.ogg", "a4_voice_b.ogg");
        Place("theme.wav", "a4_theme.wav");
        Configure(soundtrack: "a4_theme.wav", mode: "Off", alarm: "a4_alarm.mp3", voices: "a4_voice_c.wav,a4_voice_b.ogg");
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Alarm, BuiltInAlarm, Theme);
        ExpectHeard(r, opening, Alarm, "the configured MP3 alarm");
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm");
        ExpectSilent(r, opening, Theme, "the soundtrack under Off");
        float[] bed = await Bed(r, run, VoiceC, VoiceB, BuiltInVoice, Drone, Theme);
        if (PeakLevel(bed, VoiceC) < Heard && PeakLevel(bed, VoiceB) < Heard) r.Fail("neither configured voice (1200/1800 Hz) was heard");
        ExpectSilent(r, bed, BuiltInVoice, "the built-in voices");
        ExpectHeard(r, bed, Drone, "the drone");
        ExpectSilent(r, bed, Theme, "the soundtrack under Off");
        ExpectSingleSources(r);
    }

    private static async Task A5(RowResult r)
    {
        Place("theme.wav", "a5_theme.wav");
        Configure(soundtrack: "a5_theme.wav", mode: "Replace", duration: 5f);
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Theme);
        ExpectHeard(r, opening, Theme, "the soundtrack");
        bool ended = await Until(() => !ManagerActive, 5f + 8f);
        float length = Time.time - run.DecidedAt;
        r.Note($"takeover ended {length:F2}s after its audio decision (Takeover Duration 5s)");
        Require(ended, "the takeover was still running 13 s after its audio decision with Takeover Duration 5 s");
        if (length > 5f + 4.5f) r.Fail($"the takeover ran {length:F2}s past its audio decision; Takeover Duration is 5 s");
        await Frames(6);
        float[] after = await Listen(0.5f);
        r.Note("after the natural end " + Levels(after, Theme));
        ExpectSilent(r, after, Theme, "the soundtrack after the takeover ended");
    }

    private static async Task A6(RowResult r)
    {
        Place("theme.wav", "a6_theme.wav");
        Configure(soundtrack: "a6_theme.wav", mode: "Replace", volume: 0f);
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Theme, BuiltInAlarm);
        ExpectSilent(r, opening, Theme, "a soundtrack at volume 0");
        ExpectSilent(r, opening, BuiltInAlarm, "the alarm under a volume-0 Replace");
        float[] bed = await ListenFrom(r, run, 4.6f, 3f, "late", Theme, Drone, BuiltInVoice, BuiltInAlarm);
        ExpectSilent(r, bed, Theme, "a soundtrack at volume 0");
        ExpectSilent(r, bed, Drone, "a fallback drone (volume 0 is not a failure)");
        ExpectSilent(r, bed, BuiltInVoice, "fallback voices (volume 0 is not a failure)");
        ExpectSilent(r, bed, BuiltInAlarm, "a fallback alarm (volume 0 is not a failure)");
    }

    private static async Task B1(RowResult r)
    {
        Place("alarm.wav", "b1_alarm.wav");
        Configure(alarm: "b1_alarm.wav", orbitDelay: 0f);
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Alarm, BuiltInAlarm);
        ExpectHeard(r, opening, Alarm, "the configured alarm");
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm");
    }

    private static async Task B2(RowResult r)
    {
        Place("theme.ogg", "b2_theme.ogg");
        Configure(soundtrack: "b2_theme.ogg", mode: "Replace", orbitDelay: 0f);
        await ReplaceIsHeard(r, Theme, "the cold OGG soundtrack");
    }

    private static async Task B3(RowResult r)
    {
        Place("voice_a.mp3", "b3_voice_a.mp3");
        Configure(voices: "b3_voice_a.mp3", orbitDelay: 0f);
        Run run = await Takeover(r);
        float[] bed = await Bed(r, run, VoiceA, BuiltInVoice);
        ExpectHeard(r, bed, VoiceA, "the configured voice");
        ExpectSilent(r, bed, BuiltInVoice, "the built-in voices");
    }

    /// <summary>
    /// The takeover's one audio decision, at the 2 s window, neither waits for nor is changed by a
    /// decode that finishes after it. The request and the decode are real; only production's loader
    /// observes the finished request 4 s after sending it, so the clip deterministically becomes
    /// ready about 2 s after the decision, while the takeover is still running.
    /// </summary>
    private static async Task B4(RowResult r)
    {
        const string name = "b4_late.mp3";
        Place("theme.mp3", name);
        Configure(soundtrack: name, mode: "Replace", orbitDelay: 0f);
        HashSet<int> before = ClipIds();
        _delayFile = name;
        _delaySeconds = 4f;
        _delaySent = _delayResumed = _delayDoneAtResume = false;
        _delayResultAtResume = null;
        try
        {
            Run run = await Takeover(r);
            float delay = run.DecidedAt - run.BegunAt;
            if (delay > Window + 1f) r.Fail($"the audio decision came {delay:F2}s after BeginTakeover; the shared window is {Window:0}s");
            string atDecision = LoadState("SoundtrackFile", name);
            int created = TracedRequests.Count(item => string.Equals(item.File, name, StringComparison.OrdinalIgnoreCase));
            r.Note($"at the audio decision: requests created {created}, sent request awaited by production's loader {_delaySent}, state {atDecision}");
            Require(_delaySent, $"precondition: production's loader never awaited a sent request for {name}");
            Require(atDecision == "Loading", $"precondition: the soundtrack read {atDecision} at the audio decision, not Loading, so this run is not a late load");

            float[] opening = await Opening(r, run, Theme, BuiltInAlarm);
            ExpectHeard(r, opening, BuiltInAlarm, "the built-in alarm while the soundtrack was still loading");
            ExpectSilent(r, opening, Theme, "a soundtrack that was not ready at the audio decision");

            var states = new HashSet<string>();
            bool ready = await Until(() =>
            {
                string state = LoadState("SoundtrackFile", name);
                states.Add(state);
                return state == "Ready";
            }, 6f);
            AudioClip clip = ready ? FindNewClip(before, Theme, 2f) : null;
            int createdByReady = TracedRequests.Count(item => string.Equals(item.File, name, StringComparison.OrdinalIgnoreCase));
            r.Note(ready ? $"ready {Time.time - run.DecidedAt:F2}s after the audio decision; decoded clip {(clip != null ? clip.name + $" {clip.length:F2}s" : "not found")}"
                : "never became ready during the takeover");
            r.Note($"states before Ready [{string.Join(", ", states.Where(state => state != "Ready"))}]; production's loader resumed={_delayResumed} after {_delayHeldFor:F2}s "
                + $"with its request done={_delayDoneAtResume} result={_delayResultAtResume}; requests created by then {createdByReady}");
            Require(ready, "precondition: the held load never became ready during the takeover, so no late swap could be observed");
            Require(states.All(state => state == "Loading" || state == "Ready"), "precondition: the held load left Loading before it became Ready");
            Require(createdByReady == created, "precondition: the soundtrack became Ready through a new request, not the one that was loading at the decision");
            Require(_delayResumed && _delayDoneAtResume && _delayResultAtResume == nameof(UnityWebRequest.Result.Success),
                "precondition: production's loader did not resume on its own finished, successful request");
            Require(clip != null, "precondition: the late load holds no decoded clip carrying the soundtrack's tone");
            Require(ManagerActive, "precondition: the takeover ended before its late clip became ready");
            float[] later = await Listen(3f);
            r.Note("after the late clip became ready " + Levels(later, Theme, Drone, BuiltInAlarm));
            ExpectSilent(r, later, Theme, "the late clip swapping in mid-takeover");
            ExpectHeard(r, later, Drone, "the fallback bed's drone");
        }
        finally
        {
            _delayFile = null;
        }
        await RestoreAndSettle();
        Run next = await Takeover(r);
        float[] second = await Opening(r, next, Theme, BuiltInAlarm);
        ExpectHeard(r, second, Theme, "the late-loaded soundtrack on the next takeover");
        ExpectSilent(r, second, BuiltInAlarm, "the built-in alarm under a ready Replace soundtrack");
    }

    /// <summary>
    /// The debug skip-delay path still waits the approved window before the takeover makes a sound:
    /// first with nothing to decode, so no decode can supply the delay, then with a configured alarm
    /// an ordinary takeover already decoded, so a ready selection does not shorten it.
    /// </summary>
    private static async Task B5(RowResult r)
    {
        await SkipDelayTakeover(r, "no custom audio", BuiltInAlarm, "the built-in alarm");
        await RestoreAndSettle();

        Place("alarm.wav", "b5_alarm.wav");
        Configure(alarm: "b5_alarm.wav");
        Run warm = await Takeover(r);
        ExpectHeard(r, await Opening(r, warm, Alarm), Alarm, "the configured alarm on the warming takeover");
        await RestoreAndSettle();
        await SkipDelayTakeover(r, "warmed configured alarm", Alarm, "the warmed configured alarm");
    }

    private static async Task SkipDelayTakeover(RowResult r, string label, float tone, string what)
    {
        Require(!ManagerActive, "a takeover is still running");
        var run = new Run { BegunAt = Time.time };
        FixtureAudioPump.Recording quiet = _pump.Record(ApprovedWindow - 0.25f);
        AccessTools.Method(_manager, "BeginTakeover").Invoke(Manager, new object[] { true });
        float limit = run.BegunAt + ApprovedWindow + 3f;
        bool sounded = false;
        while (Time.time < limit)
        {
            if (ProductionSources().Any(source => source.isPlaying)) { sounded = true; break; }
            await NextFrame();
        }
        Require(sounded, $"{label}: the skip-delay takeover made no sound within {ApprovedWindow + 3f:0} s");
        run.DecidedAt = Time.time;
        WatchFrom(run);
        float first = run.DecidedAt - run.BegunAt;
        r.Note($"{label}: first takeover sound {first:F3}s after BeginTakeover(skipOrbitDelay: true)");
        if (first < ApprovedWindow - 0.05f)
            r.Fail($"{label}: the skip-delay takeover made its first sound {first:F2}s after BeginTakeover, inside the approved {ApprovedWindow:0} s preparation window");
        else if (first > ApprovedWindow + 1f)
            r.Fail($"{label}: the skip-delay takeover made its first sound only {first:F2}s after BeginTakeover");
        float[] opening = await Opening(r, run, tone, BuiltInAlarm);
        ExpectHeard(r, opening, tone, what + " after the window");
        if (tone != BuiltInAlarm) ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm under a ready configured alarm");
        await Finish(quiet, ApprovedWindow - 0.25f);
        r.Note($"{label}: inside the window " + Levels(quiet.Samples, BuiltInAlarm, Alarm, Drone, BuiltInVoice));
        foreach (float silent in new[] { BuiltInAlarm, Alarm, Drone, BuiltInVoice })
            ExpectSilent(r, quiet.Samples, silent, $"{label}: takeover audio inside the preparation window");
    }

    private static async Task P1(RowResult r)
    {
        Place("alarm.wav", "p1_alarm.wav");
        Place("voice_b.ogg", "p1_voice_b.ogg");
        Place("theme.mp3", "p1_theme.mp3");
        Configure(soundtrack: "p1_theme.mp3", mode: "Mix", alarm: "p1_alarm.wav", voices: "p1_voice_b.ogg");
        HashSet<int> before = ClipIds();
        AccessTools.Method(_registry, "OnQuotaCompleted").Invoke(null, null);
        await ExpectDecoded(r, before, 4f, (Alarm, 1.5f, "alarm"), (VoiceB, 0.9f, "voice"), (Theme, 2f, "soundtrack"));
        if (ManagerActive) r.Fail("publishing the payload started a takeover");
    }

    private static async Task P2(RowResult r)
    {
        foreach (string root in new[] { _hostRoot, _clientRoot })
        {
            UseProfile(root);
            Place("alarm.wav", "p2_alarm.wav");
            Place("voice_a.mp3", "p2_voice_a.mp3");
            Place("theme.wav", "p2_theme.wav");
        }
        UseProfile(_hostRoot);
        Configure(soundtrack: "p2_theme.wav", mode: "Mix", alarm: "p2_alarm.wav", voices: "p2_voice_a.mp3", orbitDelay: 0f);
        HostPublish();
        byte[] payload = Last(_payloadMessage), soundtrack = Last(_soundtrackMessage);
        await Seconds(2f); // whatever the host side decodes is finished before the client snapshot
        HashSet<int> before = ClipIds();

        UseProfile(_clientRoot);
        IsServer = false;
        Deliver("OnPayloadMessage", payload, NetworkManager.ServerClientId);
        Deliver("OnSoundtrackMessage", soundtrack, NetworkManager.ServerClientId);
        await ExpectDecoded(r, before, 4f, (Alarm, 1.5f, "alarm"), (VoiceA, 0.8f, "voice"), (Theme, 2f, "soundtrack"));

        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Alarm, BuiltInAlarm, Theme);
        ExpectHeard(r, opening, Alarm, "the host's alarm on the client's first takeover");
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm on the client");
        ExpectHeard(r, opening, Theme, "the host's soundtrack on the client's first takeover");
    }

    private static async Task C1(RowResult r)
    {
        Place("corrupt.mp3", "c1_corrupt.mp3");
        Configure(soundtrack: "c1_corrupt.mp3", mode: "Replace");
        int logStart = LogCount();
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, BuiltInAlarm, Theme);
        ExpectHeard(r, opening, BuiltInAlarm, "the built-in alarm");
        float[] bed = await Bed(r, run, Drone, BuiltInVoice, Theme);
        ExpectHeard(r, bed, Drone, "the drone");
        ExpectHeard(r, bed, BuiltInVoice, "the built-in voices");
        ExpectSilent(r, bed, Theme, "a soundtrack from a corrupt file");
        List<string> lines = LogsSince(logStart).Where(line => line.Level != "Info" && line.Level != "Debug" && line.Text.IndexOf("c1_corrupt", StringComparison.OrdinalIgnoreCase) >= 0)
            .Select(line => line.Level + ": " + line.Text).ToList();
        r.Note("diagnostics naming the file: " + lines.Count + (lines.Count > 0 ? " | " + string.Join(" | ", lines) : string.Empty));
        if (lines.Count == 0) r.Fail("no warning names the corrupt soundtrack file");
        if (lines.Count > 4) r.Fail(lines.Count + " warnings name the corrupt file during one takeover (repeating, not once per preparation)");
    }

    private static async Task C2(RowResult r)
    {
        Place("voice_a.mp3", "c2_voice_a.mp3");
        Place("corrupt.ogg", "c2_corrupt.ogg");
        Configure(voices: "c2_voice_a.mp3,c2_missing.wav,c2_corrupt.ogg");
        Run run = await Takeover(r);
        float[] bed = await Bed(r, run, VoiceA, BuiltInVoice);
        ExpectHeard(r, bed, VoiceA, "the valid configured voice");
        ExpectSilent(r, bed, BuiltInVoice, "a built-in voice mixed into a partly valid list");
        await RestoreAndSettle();

        NextQuota();
        Configure(voices: "c2_missing.wav,c2_corrupt.ogg");
        Run second = await Takeover(r);
        float[] fallback = await Bed(r, second, BuiltInVoice, VoiceA);
        ExpectHeard(r, fallback, BuiltInVoice, "the built-in voices when no configured voice is usable");
        ExpectSilent(r, fallback, VoiceA, "a voice that is no longer configured");
    }

    private static async Task C3(RowResult r)
    {
        foreach (string copy in new[] { "same", "different", "missing" })
        {
            string name = "c3_" + copy + ".wav";
            UseProfile(_hostRoot);
            IsServer = true;
            NextQuota();
            Place("alarm.wav", name);
            Configure(alarm: name);
            HostPublish();
            byte[] payload = Last(_payloadMessage), soundtrack = Last(_soundtrackMessage);

            UseProfile(_clientRoot);
            IsServer = false;
            if (copy == "same") Place("alarm.wav", name);
            else if (copy == "different") Place("alarm_v2.wav", name);
            Deliver("OnPayloadMessage", payload, NetworkManager.ServerClientId);
            Deliver("OnSoundtrackMessage", soundtrack, NetworkManager.ServerClientId);
            Run run = await Takeover(r);
            float[] opening = await Opening(r, run, Alarm, AlarmV2, BuiltInAlarm);
            if (copy == "same")
            {
                ExpectHeard(r, opening, Alarm, "the host's alarm from an identical client copy");
                ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm despite an identical copy");
            }
            else
            {
                ExpectHeard(r, opening, BuiltInAlarm, "the built-in alarm for a " + copy + " client copy");
                ExpectSilent(r, opening, AlarmV2, "an unverified client copy");
                ExpectSilent(r, opening, Alarm, "the host's alarm without a verified copy");
            }
            await RestoreAndSettle();
        }
    }

    private static async Task C4(RowResult r)
    {
        string shortName = "c4" + new string('a', 114) + ".wav";
        string longName = shortName + "x.wav";
        Place("foreign.wav", shortName);
        Place("alarm.wav", longName);
        Configure(alarm: longName);
        HostPublish();
        PayloadV2 published = ReadPayload(Last(_payloadMessage));
        r.Note($"published alarm '{Shorten(published.Alarm)}' ({published.Alarm.Length} chars)");
        if (string.Equals(published.Alarm, shortName, StringComparison.Ordinal))
            r.Fail("the host published the 120-character truncation, which names a different real file");
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Foreign, Alarm, BuiltInAlarm);
        ExpectSilent(r, opening, Foreign, "the different file the truncated name points at");
        ExpectHeard(r, opening, BuiltInAlarm, "the built-in alarm for a rejected name");
    }

    /// <summary>
    /// A load that fails while its loader is alive stays Failed for that preparation: the takeover
    /// inside it plays the built-in alarm and starts no new decode. Receiving the same payload again
    /// is a new preparation of the same verified path and hash; it decodes the file and it is heard.
    /// </summary>
    private static async Task C5(RowResult r)
    {
        const string name = "c5_alarm.wav";
        foreach (string root in new[] { _hostRoot, _clientRoot })
        {
            UseProfile(root);
            Place("alarm.wav", name);
        }
        UseProfile(_hostRoot);
        Configure(alarm: name);
        HostPublish();
        byte[] payload = Last(_payloadMessage), soundtrack = Last(_soundtrackMessage);
        await Seconds(1f);

        UseProfile(_clientRoot);
        IsServer = false;
        ClearTrace();
        try
        {
            _holdOnRequest = Path.GetFullPath(Path.Combine(MediaDirectory, name));
            Deliver("OnSoundtrackMessage", soundtrack, NetworkManager.ServerClientId);
            Deliver("OnPayloadMessage", payload, NetworkManager.ServerClientId);
            TracedRequest first = TracedRequests.LastOrDefault(item => string.Equals(item.File, name, StringComparison.OrdinalIgnoreCase));
            Require(first != null, $"receiving the payload started no decode of {name} on the client, so there was no load to fail");
            Require(_heldOpen != null, "harness: the exclusive hold was not taken before the client's request read the file"
                + (_holdError == null ? string.Empty : " (" + _holdError + ")"));
            bool failed = await Until(() => LoadState("AlarmFile", name) == "Failed", 10f);
            MonoBehaviour loader = LoaderOf(first);
            bool active = loader != null && loader.isActiveAndEnabled;
            r.Note($"injected: {name} held open exclusively while the client's first decode read it; state {LoadState("AlarmFile", name)}, "
                + $"loader {(loader == null ? "none" : Who(loader))} active={active}");
            Require(failed, $"harness: the first decode did not fail while the file was held open (state {LoadState("AlarmFile", name)})");
            Require(active, "harness: the failed load's loader was not active, so this is not a failure with a live owner");
        }
        finally
        {
            ReleaseHold();
        }

        // The same preparation, with the hold gone: a retry here would decode and be heard.
        int beforeTakeover = TracedRequests.Count;
        Run same = await Takeover(r);
        float[] opening = await Opening(r, same, BuiltInAlarm, Alarm);
        ExpectHeard(r, opening, BuiltInAlarm, "the built-in alarm while the failed alarm waits for a new preparation");
        ExpectSilent(r, opening, Alarm, "the failed alarm inside the preparation it failed in");
        int retried = TracedRequests.Skip(beforeTakeover).Count(item => string.Equals(item.File, name, StringComparison.OrdinalIgnoreCase));
        if (retried > 0) r.Fail($"the client started {retried} new decode(s) of {name} inside the preparation whose load failed");
        await RestoreAndSettle();

        int beforeReceipt = TracedRequests.Count;
        Deliver("OnPayloadMessage", payload, NetworkManager.ServerClientId);
        if (!TracedRequests.Skip(beforeReceipt).Any(item => string.Equals(item.File, name, StringComparison.OrdinalIgnoreCase)))
        {
            r.Fail($"receiving the same payload again started no new decode of {name}; its failed load stays failed for unchanged verified bytes");
            return;
        }
        bool ready = await Until(() => LoadState("AlarmFile", name) == "Ready", 10f);
        r.Note($"after the next receipt: state {LoadState("AlarmFile", name)}");
        if (!ready) r.Fail($"{name} did not decode after the next payload receipt");
        Run next = await Takeover(r);
        float[] heard = await Opening(r, next, Alarm, BuiltInAlarm);
        ExpectHeard(r, heard, Alarm, "the same verified alarm after the new preparation");
        ExpectSilent(r, heard, BuiltInAlarm, "the built-in alarm once the alarm decoded");
    }

    private static async Task D1(RowResult r)
    {
        Place("theme.wav", "d1_theme.wav");
        Configure(soundtrack: "d1_theme.wav", mode: "Replace");
        BeginTakeover();
        // The same frame the decode started: every MonoBehaviour that could own it goes away.
        Object.Destroy(((Component)Manager).gameObject);
        var host = AccessTools.PropertyGetter(_plugin, "CoroutineHost").Invoke(null, null) as MonoBehaviour;
        if (host != null) Object.Destroy(host.gameObject);
        await Frames(3);
        Require(Manager == null, "the destroyed TakeoverManager is still registered");
        EnsurePluginHost();
        EnsureManager();
        await Frames(2);
        await ReplaceIsHeard(r, Theme, "the soundtrack after its owners were recreated");
    }

    private static async Task D2(RowResult r)
    {
        Place("theme.ogg", "d2_theme.ogg");
        Configure(soundtrack: "d2_theme.ogg", mode: "Replace");
        BeginTakeover();
        AccessTools.Method(_patches, "OnDisconnect").Invoke(null, null);
        await Frames(3);
        if (ManagerActive) r.Fail("the disconnect left the takeover running");
        await Until(() => ProductionSources().Count == 0, 3f);
        float[] after = await Listen(0.5f);
        ExpectSilent(r, after, Theme, "the soundtrack after the disconnect");
        ExpectSilent(r, after, BuiltInAlarm, "the alarm after the disconnect");

        NewLobby();
        AccessTools.Method(_registry, "Tick").Invoke(null, null);
        NextQuota();
        Place("theme_v2.wav", "d2_next.wav");
        Configure(soundtrack: "d2_next.wav", mode: "Replace");
        await ReplaceIsHeard(r, ThemeV2, "the new lobby's soundtrack");
    }

    private static async Task D3(RowResult r)
    {
        Place("theme.wav", "d3_theme.wav");
        Configure(soundtrack: "d3_theme.wav", mode: "Replace");
        Run first = await Takeover(r);
        float[] opening = await Opening(r, first, Theme);
        ExpectHeard(r, opening, Theme, "the soundtrack on the first takeover");
        AudioClip clip = ProductionSources().Select(source => source.clip).FirstOrDefault(c => c != null && ClipLevel(c, Theme) >= 0.1f);
        Require(clip != null, "no production source holds the decoded soundtrack clip");
        await RestoreAndSettle();
        Object.Destroy(clip);
        await Frames(2);
        r.Note("injected: destroyed the decoded clip after the first takeover");
        await ReplaceIsHeard(r, Theme, "the soundtrack after its decoded clip was destroyed");
    }

    private static async Task D4(RowResult r)
    {
        Place("theme.wav", "d4_theme.wav");
        Configure(soundtrack: "d4_theme.wav", mode: "Replace");
        Run first = await Takeover(r);
        ExpectHeard(r, await Opening(r, first, Theme), Theme, "the original soundtrack");
        await RestoreAndSettle();
        Place("theme_v2.wav", "d4_theme.wav");
        Run second = await Takeover(r);
        float[] opening = await Opening(r, second, ThemeV2, Theme);
        ExpectHeard(r, opening, ThemeV2, "the replaced soundtrack's new content");
        ExpectSilent(r, opening, Theme, "the replaced soundtrack's old content");
    }

    private static async Task D5(RowResult r)
    {
        Place("alarm.wav", "d5_alarm.wav");
        Configure(alarm: "d5_alarm.wav", randomizeDialogue: true);
        Run first = await Takeover(r);
        ExpectHeard(r, await Opening(r, first, Alarm), Alarm, "the original alarm");
        string dialogue = CurrentDialogue();
        await RestoreAndSettle();
        Place("alarm_v2.wav", "d5_alarm.wav");
        Run second = await Takeover(r);
        float[] opening = await Opening(r, second, AlarmV2, Alarm, BuiltInAlarm);
        ExpectHeard(r, opening, AlarmV2, "the replaced alarm's new content");
        ExpectSilent(r, opening, Alarm, "the replaced alarm's old content");
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm");
        if (!string.Equals(CurrentDialogue(), dialogue, StringComparison.Ordinal)) r.Fail("the second takeover of the same quota rerolled its dialogue");
    }

    private static async Task D6(RowResult r)
    {
        Place("slow.mp3", "d6_old.mp3");
        Place("theme_v2.wav", "d6_new.wav");
        Configure(soundtrack: "d6_old.mp3", mode: "Replace");
        BeginTakeover();
        await Frames(2);
        ForceRestore("fixture: selection abandoned mid-decode");
        await Frames(2);
        Configure(soundtrack: "d6_new.wav", mode: "Replace");
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, ThemeV2, Theme);
        ExpectHeard(r, opening, ThemeV2, "the newer selection");
        ExpectSilent(r, opening, Theme, "the abandoned selection");
        float[] later = await ListenFrom(r, run, 2.3f, 6f, "later", ThemeV2, Theme);
        ExpectSilent(r, later, Theme, "the abandoned selection finishing its decode");
    }

    private static Task D7(RowResult r) => StoppedLoader(r, "d7_slow.mp3", destroy: false);

    private static Task D8(RowResult r) => StoppedLoader(r, "d8_slow.mp3", destroy: true);

    /// <summary>
    /// #861 R1. A real pending decode loses the component actually running it, found from the trace
    /// rather than assumed to be the caller. Before anything requests audio again, the very request
    /// object the load created must read disposed (a validated observable) and the file must no
    /// longer read Loading; a destroy is judged after Unity's own end-of-frame callbacks. Once a
    /// loader is back, the next takeover's preparation decodes the file again and a later takeover
    /// plays it.
    /// </summary>
    private static async Task StoppedLoader(RowResult r, string fileName, bool destroy)
    {
        ProveDisposalObservable(r);
        Place("slow.mp3", fileName);
        Configure(soundtrack: fileName, mode: "Replace");
        MonoBehaviour caller = destroy ? UseManagerAsLoader() : PluginHost;
        Require(caller != null, "harness: no " + (destroy ? "TakeoverManager" : "plugin host") + " to load through");
        string callerName = Who(caller);
        GameObject callerObject = caller.gameObject;
        ClearTrace();
        AccessTools.Method(_registry, "OnQuotaCompleted").Invoke(null, null);

        TracedRequest traced = TracedRequests.LastOrDefault(item => string.Equals(item.File, fileName, StringComparison.OrdinalIgnoreCase));
        Require(traced != null, $"publishing the payload started no decode of {fileName}, so there was no pending load to stop");
        // Held here, so only production can dispose it; a dropped reference does not read disposed.
        UnityWebRequest request = traced.Request;
        MonoBehaviour loader = LoaderOf(traced);
        Require(loader != null, $"harness: the trace saw the request for {fileName} but no plugin routine running it");
        GameObject stopped = loader.gameObject;
        r.Note($"caller {callerName}; loader {Who(loader)} ({(stopped == callerObject ? "same GameObject" : "a different GameObject")})");
        bool pending = !Disposed(request) && !request.isDone;
        string before = LoadState("SoundtrackFile", fileName);
        r.Note($"before the stop: request pending={pending}, state {before}");
        Require(pending && before == "Loading", $"precondition: the decode of {fileName} was not pending when its loader was stopped (pending={pending}, state {before})");

        int preparations = _audioPreparations;
        int requests = TracedRequests.Count;
        string how = destroy ? "destroyed" : "deactivated";
        try
        {
            if (destroy)
            {
                Object.Destroy(stopped);
                // Unity runs OnDisable and OnDestroy at the end of this frame.
                await NextFrame();
                Require(stopped == null, "harness: the loader's GameObject survived Object.Destroy");
                r.Note("TakeoverManager after the destroy: " + (Manager == null ? "gone" : "still alive"));
            }
            else
            {
                stopped.SetActive(false);
            }

            Require(_audioPreparations == preparations && TracedRequests.Count == requests,
                $"precondition: production prepared or requested audio {_audioPreparations - preparations} time(s) and created {TracedRequests.Count - requests} request(s) "
                + "between the stop and the check, so the check cannot isolate the stop");
            bool disposed = Disposed(request);
            string after = LoadState("SoundtrackFile", fileName);
            r.Note($"loader {how}, before any new request: request disposed={disposed}, state {after}");
            if (!disposed) r.Fail($"the pending UnityWebRequest for {fileName} was not disposed when its loader was {how}; it stays alive until something requests the file again");
            if (after == "Loading") r.Fail($"{fileName} still reads Loading after its loader was {how}; no coroutine is left to finish it");
        }
        finally
        {
            if (!destroy && stopped != null) stopped.SetActive(true);
        }

        // The plugin host stays absent after a destroy, so the recreated manager loads again.
        if (destroy) EnsureManager();
        await Frames(2);
        int retryFrom = TracedRequests.Count;
        await Takeover(r);
        TracedRequest retry = TracedRequests.Skip(retryFrom).LastOrDefault(item => string.Equals(item.File, fileName, StringComparison.OrdinalIgnoreCase));
        if (retry == null)
        {
            r.Fail($"the takeover after the loader came back started no new decode of {fileName}");
        }
        else
        {
            MonoBehaviour retryLoader = LoaderOf(retry);
            r.Note("retry loader " + (retryLoader == null ? "none" : Who(retryLoader)));
            if (retryLoader == null || !retryLoader.isActiveAndEnabled) r.Fail($"the retried decode of {fileName} runs on no active loader");
        }
        await RestoreAndSettle();
        bool ready = await Until(() => LoadState("SoundtrackFile", fileName) == "Ready", 40f);
        r.Note($"state {LoadState("SoundtrackFile", fileName)} after waiting up to 40 s for the retried decode");
        Require(ready, $"{fileName} never decoded after its loader came back");
        Run next = await Takeover(r);
        float[] opening = await Opening(r, next, Theme, BuiltInAlarm);
        ExpectHeard(r, opening, Theme, "the soundtrack decoded after its loader came back");
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm under a ready Replace soundtrack");
    }

    /// <summary>
    /// The clip a running takeover captured is pinned: a new selection prepared mid-takeover and a
    /// session reset mid-takeover neither release it nor swap the new file in late; the next
    /// takeover plays the new selection.
    /// </summary>
    private static async Task D9(RowResult r)
    {
        Place("theme.wav", "d9_first.wav");
        Place("theme_v2.wav", "d9_next.wav");
        Configure(soundtrack: "d9_first.wav", mode: "Replace");
        Run run = await Takeover(r);
        ExpectHeard(r, await Opening(r, run, Theme), Theme, "the captured soundtrack");
        AudioSource playing = ProductionSources().FirstOrDefault(source => source.isPlaying && source.clip != null && ClipLevel(source.clip, Theme) >= 0.1f);
        Require(playing != null, "no production source plays the captured soundtrack clip");
        AudioClip captured = playing.clip;

        NextQuota();
        Configure(soundtrack: "d9_next.wav", mode: "Replace");
        AccessTools.Method(_registry, "OnQuotaCompleted").Invoke(null, null);
        await Until(() => LoadState("SoundtrackFile", "d9_next.wav") == "Ready", 4f);
        r.Note("a new selection was published mid-takeover: d9_next.wav " + LoadState("SoundtrackFile", "d9_next.wav"));
        await ExpectCaptureHeld(r, captured, "after a new selection was prepared");

        NewLobby();
        AccessTools.Method(_registry, "Tick").Invoke(null, null);
        await Frames(2);
        Require(ManagerActive, "the registry's new-lobby reset ended the takeover, so the held capture cannot be judged");
        await ExpectCaptureHeld(r, captured, "after the audio state was reset");

        await RestoreAndSettle();
        Run next = await Takeover(r);
        float[] opening = await Opening(r, next, ThemeV2, Theme);
        ExpectHeard(r, opening, ThemeV2, "the new selection on the next takeover");
        ExpectSilent(r, opening, Theme, "the previous takeover's captured soundtrack");
    }

    private static async Task ExpectCaptureHeld(RowResult r, AudioClip captured, string when)
    {
        bool alive = captured != null;
        AudioSource holder = alive ? ProductionSources().FirstOrDefault(source => source.clip == captured) : null;
        r.Note($"{when}: captured clip alive={alive}, held by a source={holder != null}, playing={holder != null && holder.isPlaying}");
        if (!alive) r.Fail($"the captured soundtrack clip was destroyed {when}");
        else if (holder == null) r.Fail($"no takeover source holds the captured soundtrack clip {when}");
        float[] window = await Listen(1.5f);
        r.Note(when + " " + Levels(window, Theme, ThemeV2, Drone));
        ExpectHeard(r, window, Theme, "the captured soundtrack " + when);
        ExpectSilent(r, window, ThemeV2, "the new selection swapping in " + when);
        ExpectSilent(r, window, Drone, "the drone under the still-playing Replace soundtrack " + when);
    }

    private static async Task E1(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe1audio";
        SeedYoutube(link, "clip_audio.mp4");
        Configure(soundtrack: link, mode: "Replace");
        await VideoTrackIsHeard(r);
    }

    private static async Task E2(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe2silent";
        SeedYoutube(link, "clip_silent.mp4");
        Configure(soundtrack: link, mode: "Replace");
        Run run = await Takeover(r);
        await ExpectBedRecovered(r, run, 4.6f);
    }

    private static async Task E3(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe3broken";
        SeedYoutube(link, "clip_corrupt.mp4");
        Configure(soundtrack: link, mode: "Replace");
        Run run = await Takeover(r);
        await ExpectBedRecovered(r, run, 4.6f);
    }

    private static async Task E4(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe4later";
        string cached = SeedYoutube(link, "clip_audio.mp4");
        Configure(soundtrack: link, mode: "Replace");
        Run run = await Takeover(r);
        bool heard = await UntilHeard(VideoTrack, 6f);
        Require(heard, "the hidden player's track was never heard, so no later error can be injected");
        VideoPlayer player = Object.FindObjectsOfType<VideoPlayer>(true)
            .FirstOrDefault(candidate => (candidate.url ?? string.Empty).IndexOf(Path.GetFileName(cached), StringComparison.OrdinalIgnoreCase) >= 0);
        Require(player != null, "no VideoPlayer is playing the cached soundtrack");
        InjectPlayerError(player);
        r.Note($"injected: errorReceived on the hidden soundtrack player {Time.time - run.DecidedAt:F2}s after the audio decision");
        float injectedAt = Time.time - run.DecidedAt;
        await Seconds(0.75f);
        float[] stopped = await Listen(0.5f);
        r.Note("after the error " + Levels(stopped, VideoTrack));
        ExpectSilent(r, stopped, VideoTrack, "the failed soundtrack");
        await ExpectBedRecovered(r, run, injectedAt + 1.5f);
    }

    private static async Task E5(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe5shared";
        SeedYoutube(link, "clip_audio.mp4");
        Configure(soundtrack: link, mode: "Replace", media: link);
        await VideoTrackIsHeard(r);
    }

    private static async Task E6(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe6shared";
        SeedYoutube(link, "clip_silent.mp4");
        Configure(soundtrack: link, mode: "Replace", media: link);
        Run run = await Takeover(r);
        await ExpectBedRecovered(r, run, 4.6f);
    }

    private static async Task E7(RowResult r)
    {
        Place("theme.wav", "e7_theme.wav");
        Configure(soundtrack: "e7_theme.wav", mode: "Replace");
        Run run = await Takeover(r);
        ExpectHeard(r, await Opening(r, run, Theme), Theme, "the soundtrack before the fault");
        AudioSource soundtrack = ProductionSources().FirstOrDefault(source => source.clip != null && ClipLevel(source.clip, Theme) >= 0.1f);
        Require(soundtrack != null, "no production source plays the soundtrack");
        // A disabled source cannot Play(), so the watch's restart does not take.
        soundtrack.enabled = false;
        soundtrack.Stop();
        r.Note("injected: disabled and stopped the soundtrack source");
        float offset = Time.time - run.DecidedAt;
        float[] after = await ListenFrom(r, run, offset + 1.5f, 3f, "after the fault", Theme, Drone, BuiltInVoice, BuiltInAlarm);
        ExpectSilent(r, after, Theme, "a soundtrack revived after it failed");
        ExpectHeard(r, after, Drone, "the drone returning after the soundtrack failed");
        ExpectHeard(r, after, BuiltInVoice, "the voices returning after the soundtrack failed");
        ExpectSilent(r, after, BuiltInAlarm, "a late alarm");
        ExpectNoLateIntro(r);
        ExpectSingleSources(r);
    }

    private static async Task E8(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe8media";
        string cached = SeedYoutube(link, "clip_audio.mp4");
        Place("theme.wav", "e8_theme.wav");
        Configure(soundtrack: "e8_theme.wav", mode: "Mix", media: link, playVideoSound: true);
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, Theme);
        ExpectHeard(r, opening, Theme, "the Mix soundtrack");
        VideoPlayer picture = Object.FindObjectsOfType<VideoPlayer>(true)
            .FirstOrDefault(candidate => (candidate.url ?? string.Empty).IndexOf(Path.GetFileName(cached), StringComparison.OrdinalIgnoreCase) >= 0);
        Require(picture != null, "the configured video was not opened");
        // Direct output bypasses the mixer, so the capture cannot hear it; the player's own state is
        // the evidence that its track is muted.
        r.Note("configured video audioOutputMode=" + picture.audioOutputMode);
        if (picture.audioOutputMode != VideoAudioOutputMode.None)
            r.Fail("the configured video's own track is still routed (" + picture.audioOutputMode + ") while a soundtrack plays");
    }

    /// <summary>
    /// A hidden soundtrack player that stays unprepared and reports no error: the takeover holds
    /// Replace until the approved 4 s startup deadline, gives the soundtrack up there and not
    /// before, the drone and the voices return once, and the intro never plays late.
    /// </summary>
    private static async Task E9(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe9pending";
        string cached = SeedYoutube(link, "clip_audio.mp4");
        Configure(soundtrack: link, mode: "Replace");
        Require(!ManagerActive, "a takeover is still running");
        var run = new Run { BegunAt = Time.time };
        var errors = new List<string>();
        VideoPlayer.ErrorEventHandler onError = (source, message) => errors.Add(message);
        BeginTakeover();
        VideoPlayer held = null;
        FixtureAudioPump.Recording pending = null;
        bool found = false, everPrepared = false;
        float released = -1f;
        float limit = Time.time + Mathf.Max(_orbitDelay, Window) + 3f;
        while (Time.time < limit)
        {
            if (!found)
            {
                held = Object.FindObjectsOfType<VideoPlayer>(true).FirstOrDefault(player =>
                    (player.url ?? string.Empty).IndexOf(Path.GetFileName(cached), StringComparison.OrdinalIgnoreCase) >= 0);
                if (held != null)
                {
                    found = true;
                    held.errorReceived += onError;
                    run.DecidedAt = Time.time;
                    WatchFrom(run);
                    // Everything the listener hears while the player is pending, up to a quarter
                    // second (one analysis window) before the deadline.
                    pending = _pump.Record(ApprovedStartupSeconds - 0.25f);
                    limit = Time.time + ApprovedStartupSeconds + 2f;
                }
            }
            if (found)
            {
                // Unity's null: production destroyed the player.
                if (held == null) { released = Time.time - run.DecidedAt; break; }
                everPrepared |= held.isPrepared;
                held.Stop();
            }
            await NextFrame();
        }
        if (found && held != null) held.errorReceived -= onError;
        Require(found, "no hidden soundtrack VideoPlayer was created for the cached link");
        r.Note("injected: the hidden soundtrack player was stopped every frame from creation; errors it reported while pending: "
            + (errors.Count == 0 ? "none" : string.Join(" | ", errors)));
        Require(!everPrepared, "harness: the hidden player prepared before the injection held it, so this run is not a pending startup");
        Require(errors.Count == 0, "precondition: the held player reported an error while pending, so this run is not a no-error pending startup");

        float[] before = await Finish(pending, ApprovedStartupSeconds - 0.25f);
        r.Note("while pending " + Levels(before, Drone, BuiltInVoice, BuiltInAlarm, VideoTrack));
        ExpectSilent(r, before, Drone, "the drone while the soundtrack was still pending, before the 4 s deadline");
        ExpectSilent(r, before, BuiltInVoice, "the voices while the soundtrack was still pending, before the 4 s deadline");
        ExpectSilent(r, before, BuiltInAlarm, "the alarm under a pending Replace soundtrack");
        if (released < 0f)
        {
            r.Fail($"the hidden soundtrack player was still alive and unprepared {ApprovedStartupSeconds + 2f:0} s after it was created; nothing ended the pending startup");
        }
        else
        {
            r.Note($"production gave up the pending player {released:F2}s after it was created (approved deadline {ApprovedStartupSeconds:0} s)");
            if (released < ApprovedStartupSeconds - StartupEarlyTolerance)
                r.Fail($"the pending soundtrack was given up {released:F2}s after it started, before the approved {ApprovedStartupSeconds:0} s startup deadline");
            else if (released > ApprovedStartupSeconds + StartupLateTolerance)
                r.Fail($"the pending soundtrack was given up only {released:F2}s after it started, past the approved {ApprovedStartupSeconds:0} s startup deadline "
                    + $"(+{StartupLateTolerance:F2}s poll tolerance)");
        }
        await ExpectBedRecovered(r, run, Time.time - run.DecidedAt + 0.5f);
    }

    private static async Task E10(RowResult r)
    {
        string link = "https://youtu.be/Y4NGZe10shared";
        string cached = SeedYoutube(link, "clip_audio.mp4");
        Configure(soundtrack: link, mode: "Replace", media: link);
        Run run = await Takeover(r);
        bool heard = await UntilHeard(VideoTrack, 6f);
        Require(heard, "the shared player's track was never heard, so no later error can be injected");
        VideoPlayer player = Object.FindObjectsOfType<VideoPlayer>(true)
            .FirstOrDefault(candidate => (candidate.url ?? string.Empty).IndexOf(Path.GetFileName(cached), StringComparison.OrdinalIgnoreCase) >= 0);
        Require(player != null, "no VideoPlayer is playing the shared takeover video");
        r.Note($"shared player on '{player.gameObject.name}' audioOutputMode={player.audioOutputMode}");
        InjectPlayerError(player);
        float injectedAt = Time.time - run.DecidedAt;
        r.Note($"injected: errorReceived on the shared picture/audio player {injectedAt:F2}s after the audio decision");
        await Seconds(0.75f);
        float[] stopped = await Listen(0.5f);
        r.Note("after the error " + Levels(stopped, VideoTrack));
        ExpectSilent(r, stopped, VideoTrack, "the failed shared soundtrack");
        await ExpectBedRecovered(r, run, injectedAt + 1.5f);
    }

    private static Task S1(RowResult r)
    {
        Configure();
        HostPublish();
        SoundtrackV1 soundtrack = ReadSoundtrack(Last(_soundtrackMessage));
        PayloadV2 payload = ReadPayload(Last(_payloadMessage));
        r.Note($"soundtrack mode={soundtrack.Mode} source='{soundtrack.Source}' hash='{soundtrack.Hash}' exact={soundtrack.Exact}; payload quota={payload.Quota} exact={payload.Exact}");
        if (!soundtrack.Exact) r.Fail("the soundtrack message does not parse exactly in the 1.0 layout");
        if (soundtrack.Mode != 0 || soundtrack.Source.Length > 0 || soundtrack.Hash.Length > 0) r.Fail("SoundtrackMode Off did not publish the empty Off plan");
        if (!payload.Exact) r.Fail("the payload message does not parse exactly in the 1.0 (v2 payload) layout");
        if (payload.Quota != _quota) r.Fail($"the payload carries quota {payload.Quota}, expected {_quota}");

        UseProfile(_clientRoot);
        IsServer = false;
        Deliver("OnSoundtrackMessage", Last(_soundtrackMessage), NetworkManager.ServerClientId);
        Deliver("OnPayloadMessage", Last(_payloadMessage), NetworkManager.ServerClientId);
        if (!PlanIsOff()) r.Fail("a client that received the Off message does not hold the Off plan");
        return Task.CompletedTask;
    }

    private static Task S2(RowResult r)
    {
        Place("alarm.wav", "s2_alarm.wav");
        Place("voice_a.mp3", "s2_voice_a.mp3");
        Place("voice_b.ogg", "s2_voice_b.ogg");
        Place("theme.wav", "s2_theme.wav");
        string directory = MediaDirectory;
        Configure(soundtrack: "s2_theme.wav", mode: "Mix", volume: 0.55f, alarm: "s2_alarm.wav", voices: "s2_voice_a.mp3,s2_voice_b.ogg");
        HostPublish();
        PayloadV2 payload = ReadPayload(Last(_payloadMessage));
        SoundtrackV1 soundtrack = ReadSoundtrack(Last(_soundtrackMessage));
        string alarmHash = Sha256(Path.Combine(directory, "s2_alarm.wav"));
        string voiceHashes = Sha256(Path.Combine(directory, "s2_voice_a.mp3")) + "," + Sha256(Path.Combine(directory, "s2_voice_b.ogg"));
        string themeHash = Sha256(Path.Combine(directory, "s2_theme.wav"));
        int mix = Convert.ToInt32(Enum.Parse(_soundtrackMode, "Mix"), CultureInfo.InvariantCulture);
        r.Note($"payload alarm='{payload.Alarm}' voices='{payload.Voices}' exact={payload.Exact}; soundtrack mode={soundtrack.Mode} source='{soundtrack.Source}' volume={soundtrack.Volume:F3} exact={soundtrack.Exact}");
        if (!payload.Exact || !soundtrack.Exact) r.Fail("a published message does not parse exactly in the 1.0 layout");
        if (payload.Alarm != "s2_alarm.wav" || !SameHash(payload.AlarmHash, alarmHash)) r.Fail("the published alarm name or hash is not the host file's");
        if (payload.Voices != "s2_voice_a.mp3,s2_voice_b.ogg" || !SameHash(payload.VoiceHashes, voiceHashes)) r.Fail("the published voice names and hashes are not the host files', in order");
        if (soundtrack.Mode != mix || soundtrack.Source != "s2_theme.wav" || !SameHash(soundtrack.Hash, themeHash) || Math.Abs(soundtrack.Volume - 0.55f) > 1e-4f)
            r.Fail("the published soundtrack plan is not the host's Mix/s2_theme.wav/hash/0.55");

        byte[] published = Last(_soundtrackMessage);
        byte[] publishedPayload = Last(_payloadMessage);
        UseProfile(_clientRoot);
        IsServer = false;
        Deliver("OnSoundtrackMessage", OffSoundtrackMessage(), NetworkManager.ServerClientId);
        Deliver("OnSoundtrackMessage", published, 7UL);
        if (!PlanIsOff()) r.Fail("a soundtrack message from a non-host sender changed the client's plan");
        Deliver("OnSoundtrackMessage", published, NetworkManager.ServerClientId);
        object plan = AccessTools.Method(_registry, "GetSoundtrackPlan").Invoke(null, null);
        if (Convert.ToInt32(Field(plan, "Mode"), CultureInfo.InvariantCulture) != mix || (string)Field(plan, "Source") != "s2_theme.wav"
            || !SameHash((string)Field(plan, "Hash"), themeHash) || Math.Abs((float)Field(plan, "Volume") - 0.55f) > 1e-4f)
            r.Fail("the client's received soundtrack plan differs from the host's");

        Deliver("OnPayloadMessage", publishedPayload, NetworkManager.ServerClientId);
        object current = AccessTools.Method(_registry, "GetCurrentPayload").Invoke(null, new object[] { DialoguePool });
        if ((string)Field(current, "AlarmAudioFile") != "s2_alarm.wav" || !SameHash((string)Field(current, "AlarmAudioHash"), alarmHash)
            || (string)Field(current, "MumbleAudioFiles") != "s2_voice_a.mp3,s2_voice_b.ogg" || !SameHash((string)Field(current, "MumbleAudioHashes"), voiceHashes))
            r.Fail("the client's received payload differs from the host's audio fields");
        return Task.CompletedTask;
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Shared row steps
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    private static async Task ReplaceIsHeard(RowResult r, float tone, string what)
    {
        Run run = await Takeover(r);
        float[] opening = await Opening(r, run, tone, BuiltInAlarm, Alarm);
        ExpectHeard(r, opening, tone, what);
        ExpectSilent(r, opening, BuiltInAlarm, "the built-in alarm under Replace");
        float[] bed = await Bed(r, run, tone, Drone, BuiltInVoice);
        ExpectHeard(r, bed, tone, what + " (still looping)");
        ExpectSilent(r, bed, Drone, "the drone under Replace");
        ExpectSilent(r, bed, BuiltInVoice, "the built-in voices under Replace");
        ExpectSingleSources(r);
    }

    private static async Task VideoTrackIsHeard(RowResult r)
    {
        Run run = await Takeover(r);
        bool heard = await UntilHeard(VideoTrack, 6f);
        r.Note(heard ? $"video track heard {Time.time - run.DecidedAt:F2}s after the audio decision" : "video track never heard");
        if (!heard) r.Fail("the soundtrack video's 1250 Hz track never reached the listener");
        float[] bed = await Listen(3f);
        r.Note("while playing " + Levels(bed, VideoTrack, Drone, BuiltInVoice, BuiltInAlarm));
        ExpectHeard(r, bed, VideoTrack, "the soundtrack video's track");
        ExpectSilent(r, bed, Drone, "the drone under Replace");
        ExpectSilent(r, bed, BuiltInVoice, "the built-in voices under Replace");
        ExpectSilent(r, bed, BuiltInAlarm, "the built-in alarm under Replace");
        ExpectSingleSources(r);
    }

    /// <summary>
    /// After a failed Replace soundtrack: the drone and the voices are back, exactly once, and the
    /// takeover's intro (whine, alarm) never plays late.
    /// </summary>
    private static async Task ExpectBedRecovered(RowResult r, Run run, float fromDecision)
    {
        float[] bed = await ListenFrom(r, run, fromDecision, 3f, "after the failure", Drone, BuiltInVoice, BuiltInAlarm, VideoTrack);
        ExpectHeard(r, bed, Drone, "the drone after the soundtrack failed");
        ExpectHeard(r, bed, BuiltInVoice, "the voices after the soundtrack failed");
        ExpectSilent(r, bed, BuiltInAlarm, "a late alarm");
        ExpectSilent(r, bed, VideoTrack, "the failed soundtrack");
        ExpectNoLateIntro(r);
        ExpectSingleSources(r);
    }

    private static void ExpectNoLateIntro(RowResult r)
    {
        ScanWatch();
        List<string> late = _watch == null ? new List<string>()
            : _watch.Created.Where(created => created.Contains("Y4NGZ_Alarm") || created.Contains("Y4NGZ_PowerDown") || created.Contains("FixtureBuiltInAlarm")).ToList();
        if (_watch != null) r.Note("sources created after the decision: " + (_watch.Created.Count == 0 ? "none" : string.Join(", ", _watch.Created)));
        if (late.Count > 0) r.Fail("the intro played late: " + string.Join(", ", late));
    }

    private static void ExpectSingleSources(RowResult r)
    {
        foreach (string name in TakeoverSourceNames)
        {
            int count = CountNamed(name);
            if (count > 1) r.Fail($"{count} '{name}' sources exist at once");
        }
    }

    private static async Task ExpectDecoded(RowResult r, HashSet<int> before, float seconds, params (float hz, float length, string what)[] expected)
    {
        await Until(() => expected.All(item => FindNewClip(before, item.hz, item.length) != null), seconds);
        foreach (var item in expected)
        {
            AudioClip clip = FindNewClip(before, item.hz, item.length);
            r.Note(item.what + (clip == null ? " not decoded" : $" decoded ({clip.length:F2}s)"));
            if (clip == null) r.Fail($"the verified {item.what} ({item.hz:0} Hz) was not decoded within {seconds:0} s, before any takeover");
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    // Takeover handles
    // ═════════════════════════════════════════════════════════════════════════════════════════════

    private static MonoBehaviour Manager
    {
        get
        {
            var manager = AccessTools.PropertyGetter(_manager, "Instance") != null
                ? AccessTools.PropertyGetter(_manager, "Instance").Invoke(null, null) as MonoBehaviour
                : AccessTools.Field(_manager, "Instance").GetValue(null) as MonoBehaviour;
            return manager != null ? manager : null;
        }
    }

    private static bool ManagerActive => Manager != null && (bool)AccessTools.PropertyGetter(_manager, "IsActive").Invoke(null, null);

    private static MonoBehaviour PluginHost => AccessTools.PropertyGetter(_plugin, "CoroutineHost").Invoke(null, null) as MonoBehaviour;

    /// <summary>Takes the plugin host away, so the registry falls back to the TakeoverManager.</summary>
    private static MonoBehaviour UseManagerAsLoader()
    {
        MonoBehaviour host = PluginHost;
        AccessTools.PropertySetter(_plugin, "CoroutineHost").Invoke(null, new object[] { null });
        if (host != null) Object.Destroy(host.gameObject);
        return Manager;
    }

    /// <summary>
    /// The component actually running a traced request's load: the one whose plugin routine created
    /// it, or else the first plugin routine started after it was created.
    /// </summary>
    private static MonoBehaviour LoaderOf(TracedRequest traced)
    {
        if (traced.StartedInside != null) return traced.StartedInside;
        return TracedRoutines.FirstOrDefault(routine => routine.Sequence > traced.Sequence)?.Owner;
    }

    /// <summary>Dispose zeroes the native handle; Abort alone does not (see ProveDisposalObservable).</summary>
    private static bool Disposed(UnityWebRequest request) => (IntPtr)_requestPointer.GetValue(request) == IntPtr.Zero;

    /// <summary>
    /// Harness gate for D7/D8: the trace sees a request this fixture creates, and m_Ptr reads non-zero
    /// while live, still non-zero after Abort alone, and zero after Dispose. Otherwise "disposed" in
    /// those rows would mean nothing.
    /// </summary>
    private static void ProveDisposalObservable(RowResult r)
    {
        int seen = TracedRequests.Count;
        UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.Combine(_mediaSource, "theme.wav")).AbsoluteUri, AudioType.WAV);
        bool traced = TracedRequests.Count == seen + 1 && ReferenceEquals(TracedRequests[seen].Request, request);
        request.SendWebRequest();
        bool live = !Disposed(request);
        request.Abort();
        bool abortedOnly = !Disposed(request);
        request.Dispose();
        bool disposed = Disposed(request);
        r.Note($"disposal observable: traced={traced} live={live} afterAbortOnly={abortedOnly} afterDispose={disposed}");
        Require(traced && live && abortedOnly && disposed,
            "harness: the request trace or UnityWebRequest.m_Ptr cannot tell a live, an aborted-only and a disposed request apart in this editor");
    }

    /// <summary>What this build reports for the load of the selected file behind <paramref name="property"/>.</summary>
    private static string LoadState(string property, string fileName)
    {
        Type overrides = Type("Y4NGZCompany.ShipSystems.Takeover.TakeoverAudioOverrides");
        MethodInfo getState = AccessTools.Method(overrides, "GetState");
        PropertyInfo selected = AccessTools.Property(overrides, property);
        if (getState != null && selected != null)
        {
            object file = selected.GetValue(null);
            string path = (string)AccessTools.Field(file.GetType(), "Path").GetValue(file);
            if (!string.Equals(Path.GetFileName(path ?? string.Empty), fileName, StringComparison.OrdinalIgnoreCase)) return "not selected";
            return getState.Invoke(null, new[] { file }).ToString();
        }
        // 9b529e1 keeps "path|hash" keys in a Loading set, a Failed set and a Cache dictionary.
        bool Names(object key) => string.Equals(Path.GetFileName(key.ToString().Split('|')[0]), fileName, StringComparison.OrdinalIgnoreCase);
        if (AccessTools.Field(overrides, "Loading")?.GetValue(null) is IEnumerable loading && loading.Cast<object>().Any(Names)) return "Loading";
        if (AccessTools.Field(overrides, "Failed")?.GetValue(null) is IEnumerable failed && failed.Cast<object>().Any(Names)) return "Failed";
        if (AccessTools.Field(overrides, "Cache")?.GetValue(null) is IDictionary cache) return cache.Keys.Cast<object>().Any(Names) ? "Ready" : "None";
        throw new RowAbort("harness: this build reports no load state the fixture can read");
    }

    private static string Who(MonoBehaviour behaviour) => $"{behaviour.GetType().Name} on '{behaviour.gameObject.name}' (#{behaviour.GetInstanceID()})";

    private static void BeginTakeover() => AccessTools.Method(_manager, "BeginTakeover").Invoke(Manager, new object[] { false });

    private static void ForceRestore(string reason) => AccessTools.Method(_manager, "ForceRestore").Invoke(Manager, new object[] { reason });

    private static async Task<Run> Takeover(RowResult r)
    {
        Require(!ManagerActive, "a takeover is still running");
        var run = new Run { BegunAt = Time.time };
        BeginTakeover();
        bool decided = await Until(() => ProductionSources().Count > 0, Mathf.Max(_orbitDelay, Window) + 3f);
        Require(decided, $"no takeover audio of any kind started within {Mathf.Max(_orbitDelay, Window) + 3f:F1} s of BeginTakeover");
        run.DecidedAt = Time.time;
        WatchFrom(run);
        r.Note($"audio decided {run.DecidedAt - run.BegunAt:F2}s after BeginTakeover (Orbit Delay {_orbitDelay:0.##}s)");
        return run;
    }

    /// <summary>Every production source created after the run's audio decision is recorded from here.</summary>
    private static void WatchFrom(Run run)
    {
        _watch = new Watch { Since = run.DecidedAt };
        foreach (AudioSource source in ProductionSources()) _watch.Known.Add(source.GetInstanceID());
    }

    private static async Task RestoreAndSettle()
    {
        if (ManagerActive) ForceRestore("fixture: next takeover");
        _watch = null;
        await Until(() => ProductionSources().Count == 0, 3f);
        await Frames(2);
    }

    private static Task<float[]> Opening(RowResult r, Run run, params float[] tones) => ListenFrom(r, run, 0.3f, 0.6f, "opening", tones);

    private static Task<float[]> Bed(RowResult r, Run run, params float[] tones) => ListenFrom(r, run, 2.4f, 3f, "bed", tones);

    private static async Task<float[]> ListenFrom(RowResult r, Run run, float offset, float seconds, string label, params float[] tones)
    {
        float wait = run.DecidedAt + offset - Time.time;
        if (wait > 0f) await Seconds(wait);
        float[] samples = await Listen(seconds);
        r.Note(label + " " + Levels(samples, tones));
        return samples;
    }

    private static async Task<bool> UntilHeard(float tone, float seconds)
    {
        float deadline = Time.time + seconds;
        while (Time.time < deadline)
        {
            if (PeakLevel(await Listen(0.25f), tone) >= Heard) return true;
        }
        return false;
    }

    private static void HostPublish()
    {
        IsServer = true;
        Captured.Clear();
        AccessTools.Method(_registry, "PrepareHostTakeoverPayload").Invoke(null, new object[] { DialoguePool });
    }

    private static string[] DialoguePool => (string[])AccessTools.Field(_manager, "DialoguePool").GetValue(null);

    private static string CurrentDialogue()
    {
        object payload = AccessTools.Method(_registry, "GetCurrentPayload").Invoke(null, new object[] { DialoguePool });
        return (string)Field(payload, "Dialogue");
    }

    private static bool PlanIsOff()
    {
        object plan = AccessTools.Method(_registry, "GetSoundtrackPlan").Invoke(null, null);
        return (bool)AccessTools.PropertyGetter(plan.GetType(), "IsOff").Invoke(plan, null);
    }

    private static object Field(object instance, string name) => AccessTools.Field(instance.GetType(), name).GetValue(instance);

    private static void InjectPlayerError(VideoPlayer player)
    {
        // The engine raises errorReceived through this internal callback; use it so every
        // subscriber runs exactly as for a native error.
        MethodInfo native = typeof(VideoPlayer).GetMethod("InvokeErrorReceivedCallback_Internal", BindingFlags.Static | BindingFlags.NonPublic);
        if (native != null) { native.Invoke(null, new object[] { player, "fixture-injected playback error" }); return; }
        var handlers = typeof(VideoPlayer).GetField("errorReceived", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(player) as Delegate;
        Require(handlers != null, "cannot reach VideoPlayer.errorReceived");
        handlers.DynamicInvoke(player, "fixture-injected playback error");
    }

    // ── Config ──────────────────────────────────────────────────────────────────────────────────

    private static void Configure(
        string soundtrack = "", string mode = "Off", float volume = 0.8f, string alarm = "", string voices = "",
        string media = "", bool playVideoSound = false, float orbitDelay = 1.5f, float duration = 30f, bool randomizeDialogue = false)
    {
        string general = Section("GeneralSection"), audio = Section("AudioSection"), mediaSection = Section("MediaSection"), presentation = Section("PresentationSection");
        Set(audio, "Soundtrack", soundtrack);
        Set(audio, "SoundtrackMode", mode);
        Set(audio, "SoundtrackVolume", volume);
        Set(audio, "AlarmFile", alarm);
        Set(audio, "VoiceFiles", voices);
        Set(audio, "VoiceVolume", 0.6f);
        Set(mediaSection, "MediaForAllQuotas", media);
        Set(mediaSection, "PlayVideoSound", playVideoSound);
        Set(general, "Orbit Delay", orbitDelay);
        Set(general, "Takeover Duration", duration);
        Set(presentation, "Hide HUD", false);
        Set(presentation, "Dim Lights", true);
        Set(presentation, "RandomizeDialogue", randomizeDialogue);
        _orbitDelay = orbitDelay;
    }

    private static string Section(string name) => (string)AccessTools.Field(_schema, name).GetValue(null);

    private static void Set(string section, string key, object value)
    {
        Type definitionType = _config.GetType().Assembly.GetType("BepInEx.Configuration.ConfigDefinition", true);
        object definition = Activator.CreateInstance(definitionType, section, key);
        PropertyInfo indexer = _config.GetType().GetProperty("Item", new[] { definitionType });
        object entry = indexer.GetValue(_config, new[] { definition });
        Type settingType = (Type)entry.GetType().GetProperty("SettingType").GetValue(entry);
        object boxed = settingType.IsEnum ? Enum.Parse(settingType, (string)value) : Convert.ChangeType(value, settingType, CultureInfo.InvariantCulture);
        entry.GetType().GetProperty("BoxedValue").SetValue(entry, boxed);
    }

    // ── Media ───────────────────────────────────────────────────────────────────────────────────

    private static string MediaDirectory => (string)AccessTools.PropertyGetter(_registry, "MediaDirectory").Invoke(null, null);

    private static string Place(string generated, string asName)
    {
        string directory = MediaDirectory;
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, asName);
        File.Copy(Path.Combine(_mediaSource, generated), target, true);
        return target;
    }

    /// <summary>Puts a generated MP4 where the resolver keeps a finished download of the link.</summary>
    private static string SeedYoutube(string link, string generated)
    {
        object[] normalize = { link, null };
        Require((bool)AccessTools.Method(_youtube, "TryNormalizeYoutubeUrl").Invoke(null, normalize), "not a recognized YouTube link: " + link);
        string version = (string)AccessTools.Field(_youtube, "CacheFormatVersion").GetValue(null);
        string key = (string)AccessTools.Method(_youtube, "ComputeTextSha256").Invoke(null, new object[] { version + "\n" + (string)normalize[1] });
        string directory = Path.Combine((string)AccessTools.Method(_youtube, "GetToolCacheRoot").Invoke(null, null), "videos");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, key + ".mp4");
        File.Copy(Path.Combine(_mediaSource, generated), target, true);
        object[] probe = { link, null };
        Require((bool)AccessTools.Method(_youtube, "TryGetCachedVideo").Invoke(null, probe), "the seeded cache entry is not recognized for " + link);
        return target;
    }

    private static AudioClip ToneClip(string name, float hz, float seconds)
    {
        int rate = 44100;
        int samples = Mathf.CeilToInt(rate * seconds);
        var data = new float[samples];
        for (int index = 0; index < samples; index++) data[index] = 0.5f * Mathf.Sin(2f * Mathf.PI * hz * index / rate);
        AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ── Wire (the 1.0 layout an older peer reads) ───────────────────────────────────────────────

    private struct PayloadV2
    {
        public int Quota, SelectionId;
        public string Dialogue, Media, MediaHash, Alarm, AlarmHash, Voices, VoiceHashes;
        public bool Exact;
    }

    private struct SoundtrackV1
    {
        public int Mode;
        public string Source, Hash;
        public float Volume;
        public bool Exact;
    }

    private static PayloadV2 ReadPayload(byte[] bytes)
    {
        var reader = new FastBufferReader(bytes, Allocator.Temp);
        try
        {
            var payload = new PayloadV2();
            reader.ReadValueSafe(out payload.Quota);
            reader.ReadValueSafe(out payload.SelectionId);
            reader.ReadValueSafe(out FixedString4096Bytes dialogue);
            reader.ReadValueSafe(out FixedString512Bytes media);
            reader.ReadValueSafe(out FixedString128Bytes mediaHash);
            reader.ReadValueSafe(out FixedString512Bytes alarm);
            reader.ReadValueSafe(out FixedString128Bytes alarmHash);
            reader.ReadValueSafe(out FixedString4096Bytes voices);
            reader.ReadValueSafe(out FixedString4096Bytes voiceHashes);
            payload.Dialogue = dialogue.ToString();
            payload.Media = media.ToString();
            payload.MediaHash = mediaHash.ToString();
            payload.Alarm = alarm.ToString();
            payload.AlarmHash = alarmHash.ToString();
            payload.Voices = voices.ToString();
            payload.VoiceHashes = voiceHashes.ToString();
            payload.Exact = reader.Position == reader.Length;
            return payload;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static SoundtrackV1 ReadSoundtrack(byte[] bytes)
    {
        var reader = new FastBufferReader(bytes, Allocator.Temp);
        try
        {
            var soundtrack = new SoundtrackV1();
            reader.ReadValueSafe(out soundtrack.Mode);
            reader.ReadValueSafe(out FixedString512Bytes source);
            reader.ReadValueSafe(out FixedString128Bytes hash);
            reader.ReadValueSafe(out soundtrack.Volume);
            soundtrack.Source = source.ToString();
            soundtrack.Hash = hash.ToString();
            soundtrack.Exact = reader.Position == reader.Length;
            return soundtrack;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static byte[] OffSoundtrackMessage()
    {
        var writer = new FastBufferWriter(256, Allocator.Temp);
        try
        {
            FixedString512Bytes source = string.Empty;
            FixedString128Bytes hash = string.Empty;
            writer.WriteValueSafe(0);
            writer.WriteValueSafe(source);
            writer.WriteValueSafe(hash);
            writer.WriteValueSafe(0f);
            return writer.ToArray();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static byte[] Last(string message)
    {
        for (int index = Captured.Count - 1; index >= 0; index--)
            if (Captured[index].Key == message) return Captured[index].Value;
        throw new RowAbort("the host never published " + message);
    }

    private static void Deliver(string handler, byte[] bytes, ulong sender)
    {
        var reader = new FastBufferReader(bytes, Allocator.Temp);
        try
        {
            AccessTools.Method(_registry, handler).Invoke(null, new object[] { sender, reader });
        }
        finally
        {
            reader.Dispose();
        }
    }

    // ── Scene ───────────────────────────────────────────────────────────────────────────────────

    private static List<AudioSource> ProductionSources() => Object.FindObjectsOfType<AudioSource>(true)
        .Where(source => source != null && !source.gameObject.name.StartsWith("Fixture", StringComparison.Ordinal))
        .ToList();

    private static int CountNamed(string name) => ProductionSources().Count(source => source.gameObject.name == name);

    private static void ScanWatch()
    {
        if (_watch == null) return;
        foreach (AudioSource source in ProductionSources())
        {
            if (_watch.Known.Add(source.GetInstanceID()))
                _watch.Created.Add($"{Time.time - _watch.Since:F2}s {source.gameObject.name}" + (source.clip != null ? " clip=" + source.clip.name : string.Empty));
        }
    }

    private static HashSet<int> ClipIds() => new HashSet<int>(Resources.FindObjectsOfTypeAll<AudioClip>().Select(clip => clip.GetInstanceID()));

    /// <summary>
    /// A decoded clip created after <paramref name="before"/> whose PCM carries the tone; a clip
    /// whose samples cannot be read is matched by its unique generated length instead.
    /// </summary>
    private static AudioClip FindNewClip(HashSet<int> before, float hz, float length)
    {
        foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
        {
            if (clip == null || before.Contains(clip.GetInstanceID()) || clip == _builtInAlarm || clip == _builtInVoice) continue;
            // Unity's MP3 decoder can report a longer clip than ffprobe (slow.mp3: 780.00 s decodes as
            // 782.29 s), so long clips match within 1 % of their length.
            if (Mathf.Abs(clip.length - length) > Mathf.Max(0.12f, length * 0.01f)) continue;
            float level = ClipLevel(clip, hz);
            if (level >= 0.1f || level < 0f) return clip;
        }
        return null;
    }

    /// <summary>Tone amplitude in the clip's first half second; -1 when its samples cannot be read.</summary>
    private static float ClipLevel(AudioClip clip, float hz)
    {
        if (clip.loadState != AudioDataLoadState.Loaded || clip.samples <= 0) return 0f;
        int frames = Math.Min(clip.samples, clip.frequency / 2);
        var data = new float[frames * clip.channels];
        if (!clip.GetData(data, 0)) return -1f;
        var mono = new float[frames];
        for (int frame = 0; frame < frames; frame++)
        {
            float sum = 0f;
            for (int channel = 0; channel < clip.channels; channel++) sum += data[frame * clip.channels + channel];
            mono[frame] = sum / clip.channels;
        }
        return Goertzel(mono, 0, frames, hz, clip.frequency);
    }

    // ── Time and capture ────────────────────────────────────────────────────────────────────────

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        double since = EditorApplication.timeSinceStartup;
        do
        {
            await Task.Yield();
            if (Time.frameCount == frame && EditorApplication.timeSinceStartup - since > StallSeconds)
                throw new HarnessStall($"the player loop advanced no frame in {StallSeconds:0} s (frame {frame})");
        }
        while (Time.frameCount == frame);
        _progress++;
        ScanWatch();
    }

    private static async Task Frames(int count)
    {
        for (int index = 0; index < count; index++) await NextFrame();
    }

    private static Task Seconds(float seconds) => Frames(Mathf.Max(1, Mathf.CeilToInt(seconds * FixtureAudioPump.CaptureFramerate)));

    private static async Task<bool> Until(Func<bool> condition, float seconds)
    {
        int frames = Mathf.CeilToInt(seconds * FixtureAudioPump.CaptureFramerate);
        for (int index = 0; index < frames; index++)
        {
            if (condition()) return true;
            await NextFrame();
        }
        return condition();
    }

    private static Task<float[]> Listen(float seconds) => Finish(_pump.Record(seconds), seconds);

    /// <summary>Waits for a capture to fill; a capture that stops filling is a harness stall.</summary>
    private static async Task<float[]> Finish(FixtureAudioPump.Recording recording, float seconds)
    {
        double since = EditorApplication.timeSinceStartup;
        while (!recording.Done)
        {
            double waited = EditorApplication.timeSinceStartup - since;
            if (waited > seconds + StallSeconds)
                throw new HarnessStall($"the listener capture filled {recording.Count} of {recording.Samples.Length} samples in {waited:F0} s "
                    + $"({_pump.RenderedFrames} samples rendered in total, {_pump.RenderFailures} render failures, dsp {AudioSettings.dspTime:F2})");
            await NextFrame();
        }
        return recording.Samples;
    }

    // ── Analysis ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Largest tone amplitude over 0.25 s windows (half overlap).</summary>
    private static float PeakLevel(float[] samples, float hz)
    {
        int rate = _pump.SampleRate;
        int window = Math.Min(samples.Length, rate / 4);
        int hop = Math.Max(1, window / 2);
        float peak = 0f;
        for (int start = 0; start + window <= samples.Length; start += hop)
            peak = Math.Max(peak, Goertzel(samples, start, window, hz, rate));
        return peak;
    }

    /// <summary>Hann-windowed single-frequency amplitude: a full-scale sine reads 1.</summary>
    private static float Goertzel(float[] samples, int start, int count, float hz, int rate)
    {
        if (count < 2) return 0f;
        double coefficient = 2.0 * Math.Cos(2.0 * Math.PI * hz / rate);
        double s1 = 0.0, s2 = 0.0, weights = 0.0;
        for (int index = 0; index < count; index++)
        {
            double weight = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * index / (count - 1));
            double s0 = samples[start + index] * weight + coefficient * s1 - s2;
            s2 = s1;
            s1 = s0;
            weights += weight;
        }
        double power = s1 * s1 + s2 * s2 - coefficient * s1 * s2;
        return (float)(2.0 * Math.Sqrt(Math.Max(0.0, power)) / weights);
    }

    private static string Levels(float[] samples, params float[] tones) =>
        string.Join(" ", tones.Select(tone => $"{tone:0}Hz={PeakLevel(samples, tone):F4}"));

    private static void ExpectHeard(RowResult r, float[] samples, float hz, string what)
    {
        float level = PeakLevel(samples, hz);
        if (level < Heard) r.Fail($"{what} ({hz:0} Hz) was not heard: peak {level:F4}");
    }

    private static void ExpectSilent(RowResult r, float[] samples, float hz, string what)
    {
        float level = PeakLevel(samples, hz);
        if (level > Silent) r.Fail($"{what} ({hz:0} Hz) was heard: peak {level:F4}");
    }

    // ── Logs ────────────────────────────────────────────────────────────────────────────────────

    private static int LogCount()
    {
        lock (Logs) return Logs.Count;
    }

    private static List<LogLine> LogsSince(int start)
    {
        lock (Logs) return Logs.Skip(start).ToList();
    }

    // ── Results ─────────────────────────────────────────────────────────────────────────────────

    private static void WriteResults(List<RowResult> results)
    {
        var text = new StringBuilder();
        foreach (RowResult result in results)
        {
            text.AppendLine($"{result.Status} {result.Id} {result.Name} [{result.Method}]");
            foreach (string failure in result.Failures) text.AppendLine("    FAIL " + failure);
            foreach (string evidence in result.Evidence) text.AppendLine("    " + evidence);
        }
        int pass = results.Count(result => result.Status == "PASS");
        int fail = results.Count(result => result.Status == "FAIL");
        int blocked = results.Count(result => result.Status == "BLOCKED");
        int harness = results.Count(result => result.Status == "HARNESS");
        text.AppendLine($"{_label}: {pass} passed, {fail} failed, {blocked} blocked, {harness} harness of {results.Count}.");
        File.WriteAllText(Path.Combine(_resultsDirectory, "results.txt"), text.ToString());

        var json = new StringBuilder();
        json.Append("{\n");
        json.Append($"  \"label\": {Json(_label)},\n");
        json.Append($"  \"monitorAssembly\": {{ \"path\": {Json(_monitorPath)}, \"sha256\": {Json(_monitorSha)} }},\n");
        json.Append($"  \"coreAssembly\": {{ \"path\": {Json(_corePath)}, \"sha256\": {Json(_coreSha)} }},\n");
        json.Append($"  \"unityVersion\": {Json(Application.unityVersion)},\n");
        json.Append($"  \"outputCapture\": {{ \"available\": {(_outputAvailable ? "true" : "false")}, \"mode\": {Json(_pump.Mode)}, \"batchMode\": {(Application.isBatchMode ? "true" : "false")}, "
            + $"\"endOfFrame\": {(_endOfFrameSeen ? "true" : "false")}, \"videoTrackControl\": {(_videoTrackDelivered ? "true" : "false")}, "
            + $"\"sampleRate\": {_pump.SampleRate}, \"channels\": {_pump.Channels}, \"renderFailures\": {_pump.RenderFailures} }},\n");
        json.Append($"  \"counts\": {{ \"pass\": {pass}, \"fail\": {fail}, \"blocked\": {blocked}, \"harness\": {harness}, \"total\": {results.Count} }},\n");
        lock (UncachedYoutube) json.Append($"  \"blockedUncachedYoutubePrefetch\": [{string.Join(", ", UncachedYoutube.Distinct().Select(Json))}],\n");
        json.Append("  \"rows\": [\n");
        for (int index = 0; index < results.Count; index++)
        {
            RowResult result = results[index];
            json.Append("    { ");
            json.Append($"\"id\": {Json(result.Id)}, \"status\": {Json(result.Status)}, \"name\": {Json(result.Name)}, \"method\": {Json(result.Method)}, \"exposes\": {Json(result.Exposes)}, ");
            json.Append($"\"failures\": [{string.Join(", ", result.Failures.Select(Json))}], \"evidence\": [{string.Join(", ", result.Evidence.Select(Json))}] }}");
            json.Append(index + 1 < results.Count ? ",\n" : "\n");
        }
        json.Append("  ]\n}\n");
        File.WriteAllText(Path.Combine(_resultsDirectory, "summary.json"), json.ToString());
        Debug.Log(text.ToString());
    }

    internal static void WriteHarnessFailure(Exception exception)
    {
        try
        {
            if (string.IsNullOrEmpty(_resultsDirectory)) return;
            Exception root = exception.GetBaseException();
            File.WriteAllText(Path.Combine(_resultsDirectory, "summary.json"),
                "{\n  \"label\": " + Json(_label) + ",\n  \"harnessError\": " + Json(root.GetType().Name + ": " + root.Message) + "\n}\n");
            File.WriteAllText(Path.Combine(_resultsDirectory, "results.txt"), "HARNESS " + root + "\n");
        }
        catch { }
    }

    private static string Json(string value)
    {
        var builder = new StringBuilder("\"");
        foreach (char character in value ?? string.Empty)
        {
            switch (character)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (character < 0x20) builder.Append("\\u").Append(((int)character).ToString("x4"));
                    else builder.Append(character);
                    break;
            }
        }
        return builder.Append('"').ToString();
    }

    // ── Small helpers ───────────────────────────────────────────────────────────────────────────

    private static string Sha256(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
    }

    private static bool SameHash(string actual, string expected) =>
        !string.IsNullOrEmpty(actual) && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    private static string Shorten(string value) => value == null || value.Length <= 24 ? value : value.Substring(0, 10) + "…" + value.Substring(value.Length - 10);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new RowAbort(message);
    }
}
