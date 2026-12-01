// #1702 S14: play-mode proof that the production WhistleblowerAnimationDriver builds its graph from the real
// y4ngz-whistleblower.bundle with every state bound. run.ps1 compiles the production driver, loader, rig asset
// names and fugitive policy alone (Assets/Production, beside FixtureStubs.cs) and runs this Editor fixture in
// Unity 2022.3.9f1 batchmode WITH graphics:
//   -executeMethod WhistleblowerDriverChecks.Start -wbBundle <bundle> -wbSha <bundle.sha256>
//   -wbPoses <review-poses.json> -wbEvidence <dir>
// Rows R1-R11 each write "PASS <row>: ..." or "FAIL <row>: ..." to <evidence>/results.txt and the log; the last
// line "WhistleblowerDriverChecks PASS rows=..." is the result, with exit code 0. The play-mode entry (no domain
// reload), the key-bone lookup and the tolerance classes follow V6's asset-pipeline/WhistleblowerVanillaRigReview.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.Whistleblower;
using Act = Y4NGZCompany.Contracts.Whistleblower.WhistleblowerAnimationAction;
using Mode = Y4NGZCompany.Contracts.Whistleblower.WhistleblowerAnimationMode;
using Object = UnityEngine.Object;

public static class WhistleblowerDriverChecks
{
    const string Tag = "[WhistleblowerDriverChecks] ";
    const string RunKey = "WhistleblowerDriverChecks.Run";
    const string OptionsEnabledKey = "WhistleblowerDriverChecks.OptionsEnabled", OptionsKey = "WhistleblowerDriverChecks.Options";
    const string BundleFileName = "y4ngz-whistleblower.bundle";
    const string PrefabName = "WhistleblowerVanillaRig", AvatarName = "WhistleblowerVanillaAvatar";

    // WhistleblowerEnemyRegistry.VanillaVisualScale, copied by hand: the registry is not compiled here.
    const float RegistryScale = 1.576f;
    // WhistleblowerEnemyAI feeds the driver Mathf.InverseLerp(0.05f, EscapeSpeed, speed).
    const float StoppedSpeed = .05f, EscapeSpeed = 6.6f;

    // Clip facts (docs/assets/40-whistleblower-vanilla-rig.md), the fixture's own copy.
    static readonly (WhistleblowerClip Clip, string Address, float Length, bool Loop)[] ClipFacts =
    {
        (WhistleblowerClip.Idle, "WhistleblowerVanilla_Idle1", 4.000f, true),
        (WhistleblowerClip.CombatIdle, "WhistleblowerVanilla_CombatIdle", 2.000f, true),
        (WhistleblowerClip.Walk, "WhistleblowerVanilla_Walk", 1.000f, true),
        (WhistleblowerClip.Sprint, "WhistleblowerVanilla_Sprint", 1.317f, true),
        (WhistleblowerClip.PunchLeft, "WhistleblowerVanilla_PunchLeft", .800f, false),
        (WhistleblowerClip.PunchRight, "WhistleblowerVanilla_PunchRight", .800f, false),
        (WhistleblowerClip.Evade, "WhistleblowerVanilla_Evade", .900f, false),
        (WhistleblowerClip.Hurt, "WhistleblowerVanilla_Hurt1", .550f, true),
        (WhistleblowerClip.Stumble, "WhistleblowerVanilla_Stumble", 1.200f, false),
        (WhistleblowerClip.CrawlBackward, "WhistleblowerVanilla_CrawlBackward", 1.000f, true),
        (WhistleblowerClip.GetUp, "WhistleblowerVanilla_GetUp", 2.000f, false),
        (WhistleblowerClip.Die, "WhistleblowerVanilla_Die", 1.667f, false),
    };

    // The driver's states and the clip each must bind: an independent copy of the mapping, never read from the driver.
    static readonly (string Name, WhistleblowerClip Clip, string Address)[] LocomotionSlots =
    {
        ("Idle", WhistleblowerClip.Idle, "WhistleblowerVanilla_Idle1"),
        ("Guard", WhistleblowerClip.CombatIdle, "WhistleblowerVanilla_CombatIdle"),
        ("Walk", WhistleblowerClip.Walk, "WhistleblowerVanilla_Walk"),
        ("Run", WhistleblowerClip.Sprint, "WhistleblowerVanilla_Sprint"),
    };
    static readonly (string Name, WhistleblowerClip Clip, string Address)[] ActionSlots =
    {
        ("PunchLeft", WhistleblowerClip.PunchLeft, "WhistleblowerVanilla_PunchLeft"),
        ("PunchRight", WhistleblowerClip.PunchRight, "WhistleblowerVanilla_PunchRight"),
        ("Evade", WhistleblowerClip.Evade, "WhistleblowerVanilla_Evade"),
        ("Hurt", WhistleblowerClip.Hurt, "WhistleblowerVanilla_Hurt1"),
        ("Fall", WhistleblowerClip.GetUp, "WhistleblowerVanilla_GetUp"),
        ("Crawl", WhistleblowerClip.CrawlBackward, "WhistleblowerVanilla_CrawlBackward"),
        ("GetUp", WhistleblowerClip.GetUp, "WhistleblowerVanilla_GetUp"),
        ("Stumble", WhistleblowerClip.Stumble, "WhistleblowerVanilla_Stumble"),
        ("Death", WhistleblowerClip.Die, "WhistleblowerVanilla_Die"),
    };
    const int Idle = 0, Guard = 1, Walk = 2, Run = 3;
    const int NoAction = -1, HurtSlot = 3, FallSlot = 4, CrawlSlot = 5, GetUpSlot = 6, DeathSlot = 8;

    static readonly (Act Action, int Slot)[] ActionCases =
    {
        (Act.PunchLeft, 0), (Act.PunchRight, 1), (Act.Evade, 2), (Act.HeadHit, 3), (Act.BodyHit, 3), (Act.RibHit, 3),
        (Act.KnockdownFront, FallSlot), (Act.KnockdownBack, FallSlot), (Act.StepBack, 2), (Act.Stumble, 7), (Act.Death, DeathSlot),
        (Act.WindUp, 2),
    };

    // R4: mode, ground speed (m/s), the heading in the instance's facing frame, expected locomotion state.
    static readonly (Mode Mode, float Speed, Vector3 Heading, int Expected)[] LocomotionCases =
    {
        (Mode.Hiding, 0f, Vector3.forward, Idle),
        (Mode.Hiding, 1.5f, Vector3.forward, Walk),
        (Mode.Custody, 1.5f, Vector3.forward, Walk),
        (Mode.Custody, 0f, Vector3.forward, Idle),
        (Mode.Escape, 6f, Vector3.forward, Run),
        (Mode.Cornered, 0f, Vector3.forward, Guard),
        (Mode.Cornered, .95f, Vector3.back, Guard),
        (Mode.Cornered, 2f, Vector3.forward, Walk),
        (Mode.Cornered, 3.5f, Vector3.forward, Run),
        (Mode.LastStand, 0f, Vector3.forward, Guard),
        (Mode.LastStand, 1.6f, Vector3.right, Guard),
        (Mode.LastStand, 1.6f, Vector3.left, Guard),
        (Mode.LastStand, 1.6f, Vector3.forward, Walk),
        (Mode.LastStand, 5f, Vector3.forward, Run),
        (Mode.Hiding, 0f, Vector3.forward, Idle),
    };
    const float LocomotionCaseSeconds = 1.2f, LocomotionCheckFrom = .6f;

    // Effective timings (docs/assets/40 "Timing parity").
    const float PunchSeconds = .800f, PunchContactLeft = .4333f, PunchContactRight = .3667f;
    const float StumbleSeconds = 1.2f / 1.15f, EvadeSeconds = .9f / 1.5f;
    const float CrawlStart = 1.667f, CrawlEnd = 5.667f, KnockdownSeconds = 7.667f;
    const float ChainTolerance = .15f;

    // Footfall phases per cycle and the driver's intensities.
    const int WalkStepsPerCycle = 2, RunStepsPerCycle = 4;
    const float WalkIntensity = .62f, RunIntensity = 1f;

    // R7: samples per second over one cycle, the stance band above the foot's lowest height, the allowed reference error.
    const float StrideRate = 120f, StanceBand = .02f, StrideTolerance = .10f;

    // WhistleblowerVanillaRigBuilder.PlaybackClasses as V6's review applies them (metres at player size).
    static readonly (string Label, float Tolerance)[] Classes = { ("body", .015f), ("elbows/knees", .08f), ("toes/heels", .03f) };

    const int Width = 640, Height = 720;
    const float FieldOfView = 30f;

    // R10 and R11 run every rig on a fixed 60 Hz game clock so the 0.1 s samples land on exact frames: the warm-up,
    // the sample spacing and the lead before the first action, in frames.
    const int FrameRate = 60, WarmUpFrames = 60, SampleFrames = 6, LeadFrames = 18;
    // Each frame of that clock lasts ClockStretch longer than 1/60 s. A step whose length is a whole number of frames
    // then ends on the frame its length reaches, as exact arithmetic has it, every run; at exactly 1/60 s the float
    // rounding of the absolute game time decides between that frame and the next.
    const float ClockStretch = .001f, FrameSeconds = (1f + ClockStretch) / FrameRate;
    // WhistleblowerEnemyAI's crawl speed, fed to the driver only.
    const float CrawlFeedSpeed = .72f;
    // Metric limits in metres at player size. The torso and thigh radii and the camera heights are fractions of the
    // standing head height; the head is hidden within HeadClearance of its own end of the camera ray.
    const float SpikeLimit = .25f, HoldLimit = .03f, HoldWindowSeconds = 1f, TwinLimit = .01f, RiseLimit = .10f, ParkLimit = .01f, ParkSeconds = .5f;
    const float TorsoRadius = .085f, ThighRadius = .04f, HeadClearance = .10f, HeadFloor = .05f;
    const float AttackerDistance = 2f, AttackerEyeHeight = .92f, AttackerLookHeight = .45f, AttackerFieldOfView = 70f;
    const float ClockTolerance = .002f, AfterKnockdownSeconds = .7f;
    // The driver's cross-fade into a knockdown step. After it, R10 judges the GetUp step against the GetUp clip alone
    // (GetUpTwinSpikes, TwinSpikeLimit): the clip's own knee drop scores near SpikeLimit by sample phase.
    const float GetUpCrossFadeSeconds = .4f;
    const int SheetWidth = 320, SheetHeight = 360;

    // R10's hits while down: what a peer can still send before the replicated knockdown flag reaches it.
    static readonly (float Time, Act Action)[] KnockdownHits = { (2.5f, Act.HeadHit), (4.3f, Act.BodyHit), (6.4f, Act.RibHit) };
    // R10's burst: three hits 0.2 s apart on a cornered rig, each restarting the Hurt slot, sampled until
    // BurstAfterSeconds past the last. Every frame the action layer shows more than MixerFloor, the action mixer's
    // inputs sum to at least MixerSumLimit. A second burst rig is knocked down in the frame of its last hit, after it,
    // as the AI orders them.
    static readonly (float Time, Act Action)[] BurstHits = { (0f, Act.HeadHit), (.2f, Act.BodyHit), (.4f, Act.RibHit) };
    const float BurstAfterSeconds = 1.2f, MixerFloor = .01f, MixerSumLimit = .99f;
    // A transition judged against a twin rig doing the same motion without it (one hit for the burst, running on for
    // the death from Run) may reach the twin's SPIKE plus TwinSpikeMargin when that is above SpikeLimit.
    const float TwinSpikeMargin = .01f;
    // R11: the get-up fade-out death lands this long before the chain ends; the standing death comes at this Escape
    // speed (Run); the late flinch's death comes this long after its hit, near the end of the 0.55 s Hurt clip.
    const float FadeOutDeathLead = .2f, RunDeathSpeed = 6f, LateFlinchDeath = .45f;

    // The bones R10 and R11 sample, and the indices the metrics read.
    static readonly HumanBodyBones[] KnockdownBones =
    {
        HumanBodyBones.Head, HumanBodyBones.Neck, HumanBodyBones.Chest, HumanBodyBones.Hips,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
    };
    const int HeadBone = 0, NeckBone = 1, HipsBone = 3, LeftUpperLeg = 4, RightUpperLeg = 5, LeftLowerLeg = 6, RightLowerLeg = 7;

    [Serializable]
    public class ReviewClip
    {
        public string address;
        public bool loop;
        public float length;
        public float contact = -1f;
        public float[] times;
        // times x bones x 3: metarig-local positions x k (metres at player size).
        public float[] positions;
    }

    [Serializable]
    public class ReviewData
    {
        public string bundleSha256;
        public float k;
        public float registryScale;
        public string[] bones;
        public List<ReviewClip> clips = new List<ReviewClip>();
    }

    [Serializable]
    public class FidelityClip
    {
        public string address;
        public float rigMaxCm, rigMeanCm, rigWorstTime;
        public string rigWorstBone;
        public int rigWorstFrame;
        public float[] rigClassMaxCm;
        public bool rigWithin;
        public float rawMaxCm, rawMeanCm, rawWorstTime;
        public string rawWorstBone;
        public int rawWorstFrame;
        public float[] rawClassMaxCm;
        public bool rawOutside;
    }

    [Serializable]
    public class FidelitySummary
    {
        public string bundleSha256;
        public float k, rigScale, rawScale;
        public string convention;
        public string[] bones, classes;
        public float[] tolerancesCm;
        public List<FidelityClip> clips = new List<FidelityClip>();
        public string result;
    }

    sealed class RowFailure : Exception
    {
        public RowFailure(string message) : base(message) { }
    }

    sealed class Rig
    {
        public GameObject Root;
        public Animator Animator;
        public Transform Metarig;
        public WhistleblowerAnimationDriver Driver;
        public bool Dead;

        // As WhistleblowerEnemyAI does every frame: world velocity (`heading` is a unit direction in the instance's
        // facing frame), the normalized speed, the mode and the dead flag.
        public void Move(float speed, Vector3 heading, Mode mode)
        {
            Vector3 velocity = Root.transform.rotation * (heading * speed);
            Driver.SetMovement(Mathf.InverseLerp(StoppedSpeed, EscapeSpeed, speed), velocity, mode, Dead);
        }

        public void Hold(Mode mode) => Move(0f, Vector3.forward, mode);
    }

    // One clip playable in a graph that drives an Animator, with its time and the product of the weights above it.
    sealed class ClipState
    {
        public AnimationClip Clip;
        public double Time;
        public float Weight;
    }

    // V6's manual sampling: explicit SetTime and Evaluate(0), foot IK off.
    sealed class ManualPose : IDisposable
    {
        PlayableGraph _graph;
        readonly AnimationClipPlayable _playable;

        public ManualPose(Animator animator, AnimationClip clip, string name)
        {
            _graph = PlayableGraph.Create(name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _playable = AnimationClipPlayable.Create(_graph, clip);
            _playable.SetApplyFootIK(false);
            AnimationPlayableOutput.Create(_graph, "Pose", animator).SetSourcePlayable(_playable);
            _graph.Play();
        }

        public void At(float time)
        {
            _playable.SetTime(time);
            _graph.Evaluate(0f);
        }

        public void Dispose()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }
    }

    sealed class Errors
    {
        public readonly float[] ClassMax = new float[Classes.Length];
        public float Max = -1f, Sum, WorstTime;
        public int Count, WorstFrame;
        public string WorstBone = "";

        public void Add(string bone, int frame, float time, float error)
        {
            int c = BoneClass(bone);
            ClassMax[c] = Mathf.Max(ClassMax[c], error);
            Sum += error;
            Count++;
            if (error > Max) { Max = error; WorstBone = bone; WorstFrame = frame; WorstTime = time; }
        }

        public float Mean => Count > 0 ? Sum / Count : 0f;
        public bool Within => Count > 0 && Classes.Select((c, i) => ClassMax[i] <= c.Tolerance).All(x => x);
        public float[] ClassMaxCm => ClassMax.Select(e => e * 100f).ToArray();
    }

    sealed class StepCounter
    {
        public bool Counting;
        public int Count;
        public readonly List<float> Intensities = new List<float>();

        public void On(float intensity)
        {
            if (!Counting) return;
            Count++;
            Intensities.Add(intensity);
        }
    }

    sealed class StepWindow
    {
        public int Steps;
        public float Seconds, ClipSeconds, Rate, Cycles, Expected, MinIntensity, MaxIntensity;
    }

    sealed class FrameRun
    {
        public readonly List<string> Failures = new List<string>();
        public readonly List<string> Shots = new List<string>();
        public int Textured, Swapped;
    }

    sealed class KnockdownSample
    {
        public int Frame, Action;
        public float GameTime, ActionWeight;
        // The GetUp slot's clip time in the driver's graph.
        public double GetUpTime;
        // Bone positions in the rig's start frame (the world frame shifted to StartPosition) and in the root's frame.
        public Vector3[] World, Local;
    }

    // A rig on the knockdown clock: the AI's feed, the actions it receives at fixed frames (0 is the first action's
    // frame) and the samples it records. It faces +Z at yaw 0, so its start frame is the world frame shifted.
    sealed class KnockdownRig
    {
        public string Label, SheetFolder, SheetPrefix;
        public Rig Rig;
        public Transform[] Bones;
        public Vector3 StartPosition;
        public int SampleFrom, SampleTo, Anchor;
        public float StandingHead;
        public readonly List<(int Frame, Act Action)> Events = new List<(int Frame, Act Action)>();
        public readonly List<KnockdownSample> Samples = new List<KnockdownSample>();
        public readonly List<(string Path, float Coverage, float Spread)> Sheet = new List<(string Path, float Coverage, float Spread)>();
        // The AI's feed, every frame.
        public Action<Rig, int> Feed = CorneredFeed;
        // With WatchMixer, over every frame from SampleFrom to SampleTo with the action layer above MixerFloor: the lowest
        // summed input weight of the action mixer, its frame and the action layer's weight there.
        public bool WatchMixer;
        public int MixerFrames, LowestMixerFrame;
        public float LowestMixer = float.MaxValue, LowestMixerRoot;
        // With WatchWrap, over every frame from SampleFrom to SampleTo: the Hurt slot's clip phase and effective weight
        // last frame, the frames it showed above MixerFloor and the first wrap (WatchHurtWrap; WrapFrame -1 for none).
        public bool WatchWrap;
        public float HurtPhase = -1f, HurtWeight, WrapFrom, WrapTo, WrapWeight;
        public int HurtFrames, WrapFrame = -1;
    }

    // One sample's value of a metric: the sample index, the value in metres and the bone or part that gave it.
    readonly struct Finding
    {
        public readonly int Index;
        public readonly float Value;
        public readonly string Note;

        public Finding(int index, float value, string note)
        {
            Index = index;
            Value = value;
            Note = note;
        }
    }

    static readonly (string Name, Func<IEnumerator> Body)[] Rows =
    {
        ("R1 identity", new Func<IEnumerator>(Identity)),
        ("R2 loader", new Func<IEnumerator>(Loader)),
        ("R3 states bound", new Func<IEnumerator>(StatesBound)),
        ("R4 locomotion selection", new Func<IEnumerator>(LocomotionSelection)),
        ("R5 actions and timings", new Func<IEnumerator>(ActionsAndTimings)),
        ("R6 footsteps", new Func<IEnumerator>(Footsteps)),
        ("R7 stride", new Func<IEnumerator>(Stride)),
        ("R8 fidelity", new Func<IEnumerator>(Fidelity)),
        ("R9 frames", new Func<IEnumerator>(Frames)),
        ("R10 knockdown and hit continuity", new Func<IEnumerator>(KnockdownContinuity)),
        ("R11 death continuity", new Func<IEnumerator>(DeathContinuity)),
    };

    static string _bundlePath, _shaPath, _posesPath, _evidence, _resultsPath;
    static ReviewData _poses;
    static readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();
    static int _row = -1;
    static bool _settle;
    static string _verdict;
    static int _passed;
    static readonly List<string> _failedRows = new List<string>();
    static readonly List<Object> _spawned = new List<Object>();
    // R3's bound clips by address; R6, R7, R8 and R9 use exactly these.
    static readonly Dictionary<string, AnimationClip> _bound = new Dictionary<string, AnimationClip>();
    static int _statesBound;
    static string _fidelity = "NOT-RUN";
    static int _frames;

    static string Arg(string key) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    public static void Start()
    {
        SessionState.SetBool(RunKey, true);
        // V6: a batchmode editor with graphics crashes in the play-mode domain reload, so enter play mode without
        // one and put the project's play-mode options back before exiting.
        SessionState.SetBool(OptionsEnabledKey, EditorSettings.enterPlayModeOptionsEnabled);
        SessionState.SetInt(OptionsKey, (int)EditorSettings.enterPlayModeOptions);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunKey, false)) return;
        SessionState.SetBool(RunKey, false);
        try { Begin(); }
        catch (Exception e)
        {
            Debug.LogException(e);
            _failedRows.Add("setup");
            Emit("FAIL setup: " + e.Message);
            Finish();
            return;
        }
        EditorApplication.update += Step;
    }

    static void Begin()
    {
        _evidence = Arg("-wbEvidence") ?? throw new Exception("Missing -wbEvidence");
        Directory.CreateDirectory(_evidence);
        _resultsPath = Path.Combine(_evidence, "results.txt");
        File.WriteAllText(_resultsPath, "");
        _bundlePath = Arg("-wbBundle") ?? throw new Exception("Missing -wbBundle");
        _shaPath = Arg("-wbSha") ?? throw new Exception("Missing -wbSha");
        _posesPath = Arg("-wbPoses") ?? throw new Exception("Missing -wbPoses");
        Emit("WhistleblowerDriverChecks Unity " + Application.unityVersion + ", playMode=" + Application.isPlaying + ", graphics "
            + SystemInfo.graphicsDeviceType + ", bundle " + _bundlePath);
        if (!Application.isPlaying) throw new Exception("Application.isPlaying is false after EnteredPlayMode");
        _poses = JsonUtility.FromJson<ReviewData>(File.ReadAllText(_posesPath));
        if (_poses == null || _poses.bones == null || _poses.clips == null) throw new Exception(_posesPath + " is not a review-poses.json");
        Emit("review poses " + _posesPath + ": " + _poses.clips.Count + " clips, bones " + string.Join(",", _poses.bones) + ", k "
            + _poses.k.ToString("0.0000000", CultureInfo.InvariantCulture) + ", registryScale " + F(_poses.registryScale, "0.0000"));
        // The game's frame pacing; it also bounds the frame count of the per-frame rows.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
    }

    // Steps the current row by one player-loop frame per editor tick: a row yields null to wait a frame and yields an
    // IEnumerator to run it inline.
    static void Step()
    {
        if (_settle)
        {
            // One frame between rows so the previous row's Object.Destroy calls land.
            _settle = false;
            return;
        }
        if (_stack.Count == 0)
        {
            if (++_row >= Rows.Length)
            {
                Finish();
                return;
            }
            _verdict = null;
            _stack.Push(Rows[_row].Body());
        }
        try
        {
            while (_stack.Count > 0)
            {
                IEnumerator top = _stack.Peek();
                if (top.MoveNext())
                {
                    if (top.Current is IEnumerator nested) { _stack.Push(nested); continue; }
                    return;
                }
                _stack.Pop();
            }
            EndRow(null);
        }
        catch (Exception e) { EndRow(e); }
    }

    static void EndRow(Exception error)
    {
        while (_stack.Count > 0)
        {
            IEnumerator open = _stack.Pop();
            try { (open as IDisposable)?.Dispose(); }
            catch (Exception e) { Debug.LogException(e); }
        }
        string name = Rows[_row].Name;
        if (error == null && _verdict != null)
        {
            _passed++;
            Emit("PASS " + name + ": " + _verdict);
        }
        else
        {
            if (error != null && !(error is RowFailure)) Debug.LogException(error);
            _failedRows.Add(name);
            Emit("FAIL " + name + ": " + (error == null ? "the row ended without a verdict" : error is RowFailure ? error.Message : error.GetType().Name + ": " + error.Message));
        }
        Cleanup();
        _settle = true;
    }

    static void Cleanup()
    {
        Time.timeScale = 1f;
        foreach (Object spawned in _spawned)
            if (spawned != null) Object.Destroy(spawned);
        _spawned.Clear();
    }

    static void Finish()
    {
        EditorApplication.update -= Step;
        Cleanup();
        int states = LocomotionSlots.Length + ActionSlots.Length;
        bool pass = _failedRows.Count == 0 && _passed == Rows.Length;
        Emit(pass
            ? "WhistleblowerDriverChecks PASS rows=" + _passed + " states=" + _statesBound + "/" + states + " fidelity=" + _fidelity + " frames=" + _frames
            : "WhistleblowerDriverChecks FAIL rows=" + _passed + "/" + Rows.Length + " failed=[" + string.Join(", ", _failedRows) + "] states=" + _statesBound + "/" + states
                + " fidelity=" + _fidelity + " frames=" + _frames);
        EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(OptionsEnabledKey, false);
        EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(OptionsKey, 0);
        AssetDatabase.SaveAssets();
        EditorApplication.Exit(pass ? 0 : 1);
    }

    static void Emit(string line)
    {
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", Tag + line);
        if (_resultsPath != null) File.AppendAllText(_resultsPath, line + Environment.NewLine);
    }

    static void Verdict(List<string> failures, string summary)
    {
        if (failures.Count > 0) throw new RowFailure(string.Join("; ", failures));
        _verdict = summary;
    }

    static string F(float value, string format = "0.000") => value.ToString(format, CultureInfo.InvariantCulture);
    static string F(double value, string format = "0.000") => value.ToString(format, CultureInfo.InvariantCulture);

    static void Check(List<string> failures, List<string> lines, string label, float actual, float expected, float tolerance)
    {
        lines.Add(label + "=" + F(actual, "0.0000"));
        if (Mathf.Abs(actual - expected) > tolerance)
            failures.Add(label + " is " + F(actual, "0.0000") + ", expected " + F(expected, "0.0000") + " +-" + F(tolerance, "0.###"));
    }

    // Throws when game time stops advancing (a paused or broken player loop) instead of hanging until the timeout.
    static void Watch(float realStart, float limitSeconds)
    {
        if (Time.realtimeSinceStartup - realStart > limitSeconds)
            throw new RowFailure("game time stalled: " + F(limitSeconds, "0") + " s of real time passed (Time.time " + F(Time.time) + ", timeScale " + F(Time.timeScale, "0.##") + ")");
    }

    static Rig Spawn(float scale, Vector3 position, float yaw, bool withDriver)
    {
        GameObject prefab = WhistleblowerVisualAssets.Prefab;
        if (prefab == null) throw new RowFailure("WhistleblowerVisualAssets.Prefab is null (R2 did not load the bundle)");
        GameObject root = Object.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f));
        _spawned.Add(root);
        root.transform.localScale = Vector3.one * scale;
        Animator animator = root.GetComponentInChildren<Animator>(true);
        if (animator == null) throw new RowFailure(prefab.name + " has no Animator");
        Transform metarig = root.transform.Find("ScavengerModel/metarig");
        if (metarig == null) throw new RowFailure(prefab.name + " has no ScavengerModel/metarig");
        // Nothing renders between grabs; the skin must still follow the pose.
        foreach (SkinnedMeshRenderer body in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) body.updateWhenOffscreen = true;
        var rig = new Rig { Root = root, Animator = animator, Metarig = metarig };
        if (withDriver)
        {
            rig.Driver = root.AddComponent<WhistleblowerAnimationDriver>();
            rig.Driver.Configure(animator);
        }
        else
        {
            animator.applyRootMotion = false;
            animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        return rig;
    }

    static void Retire(Rig rig)
    {
        _spawned.Remove(rig.Root);
        Object.Destroy(rig.Root);
    }

    static AnimationClip Bound(string address)
    {
        if (_bound.TryGetValue(address, out AnimationClip clip)) return clip;
        throw new RowFailure(address + " was not bound in R3");
    }

    // Every AnimationPlayableOutput that targets this Animator (the driver's graph), read through the editor's graph
    // list so the driver needs no test hook.
    static IEnumerable<AnimationPlayableOutput> DriverOutputs(Animator animator)
    {
        foreach (PlayableGraph graph in UnityEditor.Playables.Utility.GetAllGraphs())
        {
            if (!graph.IsValid()) continue;
            for (int i = 0; i < graph.GetOutputCount(); i++)
            {
                PlayableOutput output = graph.GetOutput(i);
                if (!output.IsOutputValid() || output.GetPlayableOutputType() != typeof(AnimationPlayableOutput)) continue;
                var animation = (AnimationPlayableOutput)output;
                if (animation.GetTarget() == animator) yield return animation;
            }
        }
    }

    // Every clip playable under those outputs.
    static List<ClipState> GraphClips(Animator animator)
    {
        var found = new List<ClipState>();
        foreach (AnimationPlayableOutput output in DriverOutputs(animator)) Collect(output.GetSourcePlayable(), output.GetWeight(), found);
        return found;
    }

    // The driver's root mixer weight on its action layer (input 1) and the summed input weights of the action mixer
    // under it; (-1, -1) when that mixer is not reachable.
    static (float Root, float Inner) ActionLayer(Animator animator)
    {
        foreach (AnimationPlayableOutput output in DriverOutputs(animator))
        {
            Playable root = output.GetSourcePlayable();
            if (!root.IsValid() || root.GetInputCount() != 2) continue;
            Playable action = root.GetInput(1);
            float inner = 0f;
            for (int i = 0; i < action.GetInputCount(); i++) inner += action.GetInputWeight(i);
            return (root.GetInputWeight(1), inner);
        }
        return (-1f, -1f);
    }

    // One action slot's clip time and effective weight (the root mixer's action-layer weight times the slot's
    // action-mixer weight) in the driver's graph; (-1, 0) when it is not reachable.
    static (double Time, float Weight) ActionSlot(Animator animator, int slot)
    {
        foreach (AnimationPlayableOutput output in DriverOutputs(animator))
        {
            Playable root = output.GetSourcePlayable();
            if (!root.IsValid() || root.GetInputCount() != 2) continue;
            Playable action = root.GetInput(1);
            return (action.GetInput(slot).GetTime(), root.GetInputWeight(1) * action.GetInputWeight(slot));
        }
        return (-1d, 0f);
    }

    static void Collect(Playable playable, float weight, List<ClipState> found)
    {
        if (!playable.IsValid()) return;
        if (playable.IsPlayableOfType<AnimationClipPlayable>())
            found.Add(new ClipState { Clip = ((AnimationClipPlayable)playable).GetAnimationClip(), Time = playable.GetTime(), Weight = weight });
        for (int i = 0; i < playable.GetInputCount(); i++)
            Collect(playable.GetInput(i), weight * playable.GetInputWeight(i), found);
    }

    static ClipState Strongest(Animator animator, AnimationClip clip) =>
        GraphClips(animator).Where(c => c.Clip == clip).OrderByDescending(c => c.Weight).FirstOrDefault();

    static ClipState Dominant(Animator animator) => GraphClips(animator).OrderByDescending(c => c.Weight).FirstOrDefault();

    static string Describe(ClipState state) =>
        state == null ? "none" : (state.Clip != null ? state.Clip.name : "null") + " weight " + F(state.Weight, "0.00") + " at clip " + F(state.Time) + " s";

    static string ActionName(int slot) =>
        slot == NoAction ? "none"
        : slot >= 0 && slot < WhistleblowerAnimationDriver.ActionStateCount ? WhistleblowerAnimationDriver.ActionStateName(slot)
        : slot.ToString(CultureInfo.InvariantCulture);

    // Index into Classes, as WhistleblowerVanillaRigBuilder.PlaybackClass: elbows and knees, toes and heels, else the body.
    static int BoneClass(string bone) =>
        (bone.StartsWith("arm.", StringComparison.Ordinal) && bone.Contains("_lower")) || bone.StartsWith("shin.", StringComparison.Ordinal) ? 1
        : bone.StartsWith("toe", StringComparison.Ordinal) || bone.StartsWith("heel", StringComparison.Ordinal) ? 2
        : 0;

    // V6's key-bone lookup: the review bones by name among every transform under ScavengerModel/metarig.
    static Transform[] KeyBones(Rig rig, string[] names)
    {
        Transform[] all = rig.Metarig.GetComponentsInChildren<Transform>(true);
        return names.Select(n =>
        {
            Transform[] matches = all.Where(t => t.name == n).ToArray();
            if (matches.Length != 1) throw new RowFailure("bone " + n + " matched " + matches.Length + " transforms under metarig");
            return matches[0];
        }).ToArray();
    }

    // V6 reads metarig.InverseTransformPoint(bone) * k, metres at player size; at the registry scale the metarig's
    // lossy scale is k. This reading keeps the metarig's frame and origin but stays in world metres, so it equals V6's
    // at rig scale (R8 asserts lossyScale == k there) and is 1/1.576 of it at root scale 1: the raw control.
    static Vector3 Metres(Transform metarig, Transform bone) => Quaternion.Inverse(metarig.rotation) * (bone.position - metarig.position);

    static Vector3 RootLocal(Transform root, Vector3 world) => Quaternion.Inverse(root.rotation) * (world - root.position);

    static string Sha256(string path)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
    }

    // R1: the bundle, its tracked .sha256 record and the poses V6 recorded name the same bytes.
    static IEnumerator Identity()
    {
        var failures = new List<string>();
        string actual = Sha256(_bundlePath);
        string record = File.ReadAllText(_shaPath);
        Match match = Regex.Match(record, @"\A(?<hash>[0-9a-fA-F]{64}) \*(?<name>[^\r\n]+)\r?\n?\z");
        if (!match.Success) failures.Add(_shaPath + " is not one '<hash> *<name>' line: '" + record.Trim() + "'");
        else
        {
            string recorded = match.Groups["hash"].Value.ToLowerInvariant();
            if (match.Groups["name"].Value != BundleFileName) failures.Add(_shaPath + " names " + match.Groups["name"].Value + ", not " + BundleFileName);
            if (recorded != actual) failures.Add("bundle SHA-256 " + actual + " is not the recorded " + recorded);
        }
        if (_poses.bundleSha256 != actual) failures.Add("bundle SHA-256 " + actual + " is not review-poses bundleSha256 " + _poses.bundleSha256);
        Verdict(failures, "SHA-256 " + actual + " (" + new FileInfo(_bundlePath).Length + " bytes) = " + Path.GetFileName(_shaPath) + " record = review-poses bundleSha256");
        yield break;
    }

    // R2: the production loader accepts the bundle quietly; prefab, avatar and all 12 clips are the documented ones.
    static IEnumerator Loader()
    {
        var failures = new List<string>();
        int warningsBefore = ContractsBootstrap.Log.Warnings, errorsBefore = ContractsBootstrap.Log.Errors;
        WhistleblowerVisualAssets.Load(_bundlePath);
        int warnings = ContractsBootstrap.Log.Warnings - warningsBefore, errors = ContractsBootstrap.Log.Errors - errorsBefore;
        if (!WhistleblowerVisualAssets.Ready)
            throw new RowFailure("Ready is false after Load(" + _bundlePath + "); loader warnings " + warnings + ", errors " + errors + " (the [Contracts] lines in unity.log)");
        if (warnings != 0 || errors != 0) failures.Add("the loader logged " + warnings + " warnings and " + errors + " errors");

        if (WhistleblowerVanillaRigAssets.Prefab != PrefabName) failures.Add("WhistleblowerVanillaRigAssets.Prefab is " + WhistleblowerVanillaRigAssets.Prefab);
        if (WhistleblowerVanillaRigAssets.AvatarName != AvatarName) failures.Add("WhistleblowerVanillaRigAssets.AvatarName is " + WhistleblowerVanillaRigAssets.AvatarName);
        GameObject prefab = WhistleblowerVisualAssets.Prefab;
        string avatarName = "none";
        if (prefab == null) failures.Add("Prefab is null while Ready");
        else
        {
            if (prefab.name != WhistleblowerVanillaRigAssets.Prefab) failures.Add("Prefab is " + prefab.name + ", not " + WhistleblowerVanillaRigAssets.Prefab);
            Animator animator = prefab.GetComponentInChildren<Animator>(true);
            Avatar avatar = animator != null ? animator.avatar : null;
            if (avatar == null) failures.Add(prefab.name + " has no Animator avatar");
            else
            {
                avatarName = avatar.name + " (human " + avatar.isHuman + ", valid " + avatar.isValid + ")";
                if (!avatar.isValid || !avatar.isHuman || avatar.name != WhistleblowerVanillaRigAssets.AvatarName)
                    failures.Add("avatar " + avatarName + " is not a valid humanoid named " + WhistleblowerVanillaRigAssets.AvatarName);
            }
        }

        Array ids = Enum.GetValues(typeof(WhistleblowerClip));
        if (WhistleblowerVisualAssets.ClipCount != ClipFacts.Length || ids.Length != ClipFacts.Length)
            failures.Add("ClipCount " + WhistleblowerVisualAssets.ClipCount + " and " + ids.Length + " WhistleblowerClip values, expected " + ClipFacts.Length);
        int accepted = 0;
        foreach (WhistleblowerClip id in ids)
        {
            int index = Array.FindIndex(ClipFacts, f => f.Clip == id);
            if (index < 0) { failures.Add("no clip fact for WhistleblowerClip." + id); continue; }
            var fact = ClipFacts[index];
            int before = failures.Count;
            string address = WhistleblowerVisualAssets.Address(id);
            if (address != fact.Address) failures.Add("Address(" + id + ") is " + address + ", expected " + fact.Address);
            AnimationClip clip = WhistleblowerVisualAssets.Clip(id);
            if (clip == null) { failures.Add("Clip(" + id + ") is null"); continue; }
            if (clip.name != fact.Address) failures.Add("Clip(" + id + ") is " + clip.name + ", expected " + fact.Address);
            if (clip.legacy) failures.Add(clip.name + " is legacy");
            if (!clip.humanMotion) failures.Add(clip.name + " is not humanoid");
            if (Mathf.Abs(clip.length - fact.Length) > 1f / 60f) failures.Add(clip.name + " is " + F(clip.length) + " s, expected " + F(fact.Length));
            if (clip.isLooping != fact.Loop) failures.Add(clip.name + " loop " + clip.isLooping + ", expected " + fact.Loop);
            ReviewClip review = _poses.clips.FirstOrDefault(c => c.address == fact.Address);
            if (review == null) failures.Add("review-poses has no " + fact.Address);
            else if (Mathf.Abs(review.length - clip.length) > 1e-3f || review.loop != clip.isLooping)
                failures.Add(clip.name + " (" + F(clip.length) + " s, loop " + clip.isLooping + ") differs from review-poses (" + F(review.length) + " s, loop " + review.loop + ")");
            if (failures.Count == before) accepted++;
            Emit("CLIP " + id + " <- " + clip.name + ": " + F(clip.length) + " s, loop " + clip.isLooping + ", humanMotion " + clip.humanMotion + ", legacy " + clip.legacy);
        }
        Verdict(failures, "Ready; prefab " + (prefab != null ? prefab.name : "null") + ", avatar " + avatarName + "; " + accepted + "/" + ClipFacts.Length
            + " clips humanoid, not legacy, documented length and loop; loader warnings " + warnings + ", errors " + errors);
        yield break;
    }

    // R3: the real driver on the real prefab binds all 13 states to the documented clips.
    static IEnumerator StatesBound()
    {
        var failures = new List<string>();
        var lines = new List<string>();
        if (Mathf.Abs(RegistryScale - _poses.registryScale) > 1e-4f)
            failures.Add("registry scale " + F(RegistryScale, "0.0000") + " is not review-poses registryScale " + F(_poses.registryScale, "0.0000"));
        Rig rig = Spawn(RegistryScale, Vector3.zero, 0f, true);
        rig.Driver.SetMovement(0f, Vector3.zero, Mode.Hiding, false);
        if (!rig.Driver.IsReady) failures.Add("IsReady is false after Configure and one SetMovement");
        if (rig.Animator.runtimeAnimatorController != null) failures.Add("the Animator still has controller " + rig.Animator.runtimeAnimatorController.name);
        if (rig.Animator.applyRootMotion) failures.Add("applyRootMotion is on");
        if (rig.Animator.cullingMode != AnimatorCullingMode.AlwaysAnimate) failures.Add("culling is " + rig.Animator.cullingMode);
        if (WhistleblowerAnimationDriver.LocomotionStateCount != LocomotionSlots.Length)
            failures.Add("LocomotionStateCount is " + WhistleblowerAnimationDriver.LocomotionStateCount + ", expected " + LocomotionSlots.Length);
        if (WhistleblowerAnimationDriver.ActionStateCount != ActionSlots.Length)
            failures.Add("ActionStateCount is " + WhistleblowerAnimationDriver.ActionStateCount + ", expected " + ActionSlots.Length);

        _bound.Clear();
        int bound = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            bool locomotion = pass == 0;
            var slots = locomotion ? LocomotionSlots : ActionSlots;
            int count = Mathf.Min(slots.Length, locomotion ? WhistleblowerAnimationDriver.LocomotionStateCount : WhistleblowerAnimationDriver.ActionStateCount);
            string kind = locomotion ? "locomotion" : "action";
            for (int slot = 0; slot < count; slot++)
            {
                var expected = slots[slot];
                string name = locomotion ? WhistleblowerAnimationDriver.LocomotionStateName(slot) : WhistleblowerAnimationDriver.ActionStateName(slot);
                WhistleblowerClip table = locomotion ? WhistleblowerAnimationDriver.LocomotionStateClip(slot) : WhistleblowerAnimationDriver.ActionStateClip(slot);
                AnimationClip clip = locomotion ? rig.Driver.BoundLocomotionClip(slot) : rig.Driver.BoundActionClip(slot);
                lines.Add(name + " <- " + (clip != null ? clip.name : "null") + " (" + kind + " " + slot + ")");
                int before = failures.Count;
                if (name != expected.Name) failures.Add(kind + " " + slot + " is named " + name + ", expected " + expected.Name);
                if (table != expected.Clip) failures.Add(kind + " " + slot + " " + name + " reads WhistleblowerClip." + table + ", expected " + expected.Clip);
                if (clip == null) failures.Add(kind + " " + slot + " " + name + " bound no clip");
                else if (clip.name != expected.Address) failures.Add(kind + " " + slot + " " + name + " bound " + clip.name + ", expected " + expected.Address);
                if (failures.Count != before) continue;
                bound++;
                _bound[clip.name] = clip;
            }
        }
        _statesBound = bound;
        int states = LocomotionSlots.Length + ActionSlots.Length;

        // The graph itself, read independently of the Bound* accessors.
        List<ClipState> graph = GraphClips(rig.Animator);
        string[] graphNames = graph.Select(c => c.Clip != null ? c.Clip.name : "null").OrderBy(n => n, StringComparer.Ordinal).ToArray();
        string[] expectedNames = LocomotionSlots.Concat(ActionSlots).Select(s => s.Address).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        if (!graphNames.SequenceEqual(expectedNames))
            failures.Add("the graph driving the Animator holds " + graph.Count + " clip playables [" + string.Join(", ", graphNames) + "], expected [" + string.Join(", ", expectedNames) + "]");

        Emit("STATES BOUND " + bound + "/" + states);
        foreach (string line in lines) Emit("  " + line);
        Verdict(failures, bound + "/" + states + " states bound (" + _bound.Count + " unique clips), " + graph.Count + " clip playables in the driver's graph on avatar "
            + rig.Animator.avatar.name + ", IsReady " + rig.Driver.IsReady);
        yield break;
    }

    // R4: per-frame movement as the AI feeds it selects the documented locomotion state in every mode.
    static IEnumerator LocomotionSelection()
    {
        var failures = new List<string>();
        var lines = new List<string>();
        // Turned, so the driver must read the velocity against the instance's facing.
        Rig rig = Spawn(RegistryScale, Vector3.zero, 37f, true);
        foreach (var c in LocomotionCases)
        {
            float t0 = Time.time, r0 = Time.realtimeSinceStartup;
            int frames = 0, wrong = 0, last = -2;
            while (Time.time - t0 < LocomotionCaseSeconds)
            {
                rig.Move(c.Speed, c.Heading, c.Mode);
                yield return null;
                Watch(r0, 30f);
                if (Time.time - t0 < LocomotionCheckFrom) continue;
                frames++;
                last = rig.Driver.ActiveLocomotionState;
                if (last != c.Expected) wrong++;
            }
            string state = last >= 0 && last < WhistleblowerAnimationDriver.LocomotionStateCount
                ? WhistleblowerAnimationDriver.LocomotionStateName(last) : last.ToString(CultureInfo.InvariantCulture);
            string label = c.Mode + " " + F(c.Speed, "0.##") + " m/s" + (c.Speed > 0f ? HeadingName(c.Heading) : "")
                + " (normalized " + F(Mathf.InverseLerp(StoppedSpeed, EscapeSpeed, c.Speed)) + ")";
            lines.Add(label + " -> " + state);
            Emit("LOCOMOTION " + label + " -> " + state + ", expected " + LocomotionSlots[c.Expected].Name + ", " + wrong + "/" + frames + " frames wrong in "
                + F(LocomotionCheckFrom, "0.0") + "-" + F(LocomotionCaseSeconds, "0.0") + " s");
            if (frames == 0) failures.Add(label + ": no frames checked");
            else if (wrong > 0) failures.Add(label + " -> " + state + " (" + wrong + "/" + frames + " frames wrong), expected " + LocomotionSlots[c.Expected].Name);
        }
        Verdict(failures, LocomotionCases.Length + " cases: " + string.Join("; ", lines));
    }

    static string HeadingName(Vector3 heading) =>
        heading == Vector3.forward ? " forward" : heading == Vector3.back ? " backward" : heading == Vector3.right ? " sideways right" : " sideways left";

    // R5: each action reaches its slot, the timings match the clips, the knockdown chain runs on schedule and a death
    // during the fall runs the reversed GetUp on to its first frame, flat on his back.
    static IEnumerator ActionsAndTimings()
    {
        var failures = new List<string>();
        var timings = new List<string>();
        Rig probe = Spawn(RegistryScale, new Vector3(-6f, 0f, 0f), 0f, true);
        probe.Hold(Mode.Hiding);
        Check(failures, timings, "PunchPlaybackRate", WhistleblowerAnimationDriver.PunchPlaybackRate, 1f, 1e-4f);
        Check(failures, timings, "PunchDuration(true)", probe.Driver.PunchDuration(true), PunchSeconds, .01f);
        Check(failures, timings, "PunchDuration(false)", probe.Driver.PunchDuration(false), PunchSeconds, .01f);
        Check(failures, timings, "PunchContactDelay(true)", probe.Driver.PunchContactDelay(true), PunchContactLeft, .01f);
        Check(failures, timings, "PunchContactDelay(false)", probe.Driver.PunchContactDelay(false), PunchContactRight, .01f);
        Check(failures, timings, "StumbleDuration", probe.Driver.StumbleDuration, StumbleSeconds, .01f);
        Check(failures, timings, "EvadeDuration", probe.Driver.EvadeDuration, EvadeSeconds, .01f);
        foreach (bool front in new[] { true, false })
        {
            Check(failures, timings, "KnockdownDuration(" + front + ")", WhistleblowerAnimationDriver.KnockdownDuration(front), KnockdownSeconds, .03f);
            Check(failures, timings, "CrawlStartTime(" + front + ")", WhistleblowerAnimationDriver.CrawlStartTime(front), CrawlStart, .02f);
            Check(failures, timings, "CrawlEndTime(" + front + ")", WhistleblowerAnimationDriver.CrawlEndTime(front), CrawlEnd, .02f);
        }
        Emit("TIMINGS " + string.Join(", ", timings));
        Retire(probe);

        // Every action on a fresh instance settled for a few frames.
        var actions = new List<string>();
        foreach (Act value in Enum.GetValues(typeof(Act)))
            if (!ActionCases.Any(c => c.Action == value)) failures.Add("WhistleblowerAnimationAction." + value + " has no expected slot");
        foreach (var c in ActionCases)
        {
            Rig rig = Spawn(RegistryScale, new Vector3(-3f, 0f, 0f), 0f, true);
            for (int i = 0; i < 3; i++) { rig.Hold(Mode.Cornered); yield return null; }
            rig.Driver.ApplyAction(c.Action);
            if (c.Action == Act.Death) rig.Dead = true;
            int immediate = rig.Driver.ActiveActionState;
            rig.Hold(Mode.Cornered);
            yield return null;
            int next = rig.Driver.ActiveActionState;
            actions.Add(c.Action + "->" + ActionName(next));
            if (next != c.Slot)
                failures.Add(c.Action + " -> " + ActionName(next) + " a frame later (" + ActionName(immediate) + " at the call), expected " + ActionSlots[c.Slot].Name);
            Retire(rig);
            yield return null;
        }
        Emit("ACTIONS " + string.Join(", ", actions));

        // The knockdown chain against the fixture's own schedule, in game time (the driver's clock); real time is logged.
        Rig chain = Spawn(RegistryScale, Vector3.zero, 0f, true);
        for (int i = 0; i < 3; i++) { chain.Hold(Mode.Cornered); yield return null; }
        float t0 = Time.time, r0 = Time.realtimeSinceStartup;
        chain.Driver.ApplyAction(Act.KnockdownFront);
        var transitions = new List<(int State, float Game, float Real)> { (chain.Driver.ActiveActionState, 0f, 0f) };
        int crawlMismatch = 0, knockdownMismatch = 0;
        while (Time.time - t0 < KnockdownSeconds + 1f)
        {
            chain.Hold(Mode.Cornered);
            yield return null;
            Watch(r0, 60f);
            int state = chain.Driver.ActiveActionState;
            float game = Time.time - t0;
            if (state != transitions[transitions.Count - 1].State) transitions.Add((state, game, Time.realtimeSinceStartup - r0));
            if (chain.Driver.IsCrawling != (state == CrawlSlot)) crawlMismatch++;
            bool inChain = state == FallSlot || state == CrawlSlot || state == GetUpSlot;
            if (inChain != chain.Driver.IsKnockdownPlaying && (inChain || game > KnockdownSeconds + .5f)) knockdownMismatch++;
        }
        string chainLine = string.Join(" ", transitions.Select(t => ActionName(t.State) + "@" + F(t.Game) + " (real " + F(t.Real) + ")"));
        Emit("KNOCKDOWN " + chainLine);
        int[] expectedStates = { FallSlot, CrawlSlot, GetUpSlot, NoAction };
        float[] expectedTimes = { 0f, CrawlStart, CrawlEnd, KnockdownSeconds };
        if (!transitions.Select(t => t.State).SequenceEqual(expectedStates))
            failures.Add("knockdown chain " + chainLine + ", expected Fall, Crawl, GetUp, none");
        else
            for (int i = 1; i < expectedStates.Length; i++)
                if (Mathf.Abs(transitions[i].Game - expectedTimes[i]) > ChainTolerance)
                    failures.Add(ActionName(expectedStates[i]) + " began at " + F(transitions[i].Game) + " s, expected " + F(expectedTimes[i]) + " +-" + F(ChainTolerance, "0.00"));
        if (crawlMismatch > 0) failures.Add("IsCrawling disagreed with the Crawl state on " + crawlMismatch + " frames");
        if (knockdownMismatch > 0) failures.Add("IsKnockdownPlaying disagreed with the chain on " + knockdownMismatch + " frames");
        Retire(chain);

        // Death halfway through the Fall: the Fall slot's reversed GetUp runs on past the seat and parks on its first
        // frame, against that frame posed on a rig without a driver.
        AnimationClip getUp = Bound("WhistleblowerVanilla_GetUp");
        Rig falling = Spawn(RegistryScale, new Vector3(3f, 0f, 0f), 0f, true);
        Rig lying = Spawn(RegistryScale, new Vector3(6f, 0f, 0f), 0f, false);
        for (int i = 0; i < 3; i++) { falling.Hold(Mode.Hiding); yield return null; }
        float d0 = Time.time, fallDeath = WhistleblowerAnimationDriver.CrawlStartTime(true) * .5f;
        r0 = Time.realtimeSinceStartup;
        falling.Driver.ApplyAction(Act.KnockdownFront);
        while (Time.time - d0 < fallDeath) { falling.Hold(Mode.Hiding); yield return null; Watch(r0, 30f); }
        int beforeDeath = falling.Driver.ActiveActionState;
        ClipState atDeath = Strongest(falling.Animator, getUp);
        float deathAt = Time.time - d0;
        falling.Driver.ApplyAction(Act.Death);
        falling.Dead = true;
        var seen = new HashSet<int>();
        ClipState continued = null;
        while (Time.time - d0 < deathAt + 2.5f)
        {
            falling.Hold(Mode.Hiding);
            yield return null;
            Watch(r0, 60f);
            seen.Add(falling.Driver.ActiveActionState);
            if (continued == null && Time.time - d0 >= deathAt + .3f) continued = Strongest(falling.Animator, getUp);
        }
        ClipState parked = Strongest(falling.Animator, getUp), die = Strongest(falling.Animator, Bound("WhistleblowerVanilla_Die"));
        float poseGap;
        using (var pose = new ManualPose(lying.Animator, getUp, "WhistleblowerDriverChecks/Actions/GetUp"))
        {
            pose.At(0f);
            poseGap = PoseGap(falling, lying);
        }
        string deathLine = "death at " + F(deathAt) + " s into the fall (" + ActionName(beforeDeath) + ", " + Describe(atDeath) + "); +0.3 s " + Describe(continued)
            + "; states after [" + string.Join(", ", seen.Select(ActionName)) + "]; parked " + Describe(parked) + "; Die " + Describe(die)
            + "; pose gap to GetUp at 0 s " + F(poseGap * 100f, "0.00") + " cm";
        Emit("DEATH " + deathLine);
        if (beforeDeath != FallSlot) failures.Add(F(fallDeath) + " s into the knockdown the state is " + ActionName(beforeDeath) + ", not Fall");
        if (seen.Any(s => s != FallSlot)) failures.Add("after a death in the fall the driver showed [" + string.Join(", ", seen.Select(ActionName)) + "]");
        if (atDeath == null || continued == null || continued.Time > atDeath.Time - .15f)
            failures.Add("the reversed GetUp did not run on from the fall: " + Describe(atDeath) + " at the death, " + Describe(continued) + " 0.3 s later");
        if (parked == null || parked.Time > .01f || parked.Weight < .9f)
            failures.Add("the death in the fall is not parked on the first GetUp frame: " + Describe(parked));
        if (die != null && die.Weight > .01f) failures.Add("the Die clip shows after a death in the fall: " + Describe(die));
        if (poseGap > .02f) failures.Add("parked " + F(poseGap * 100f, "0.00") + " cm from GetUp's first frame");
        Verdict(failures, "timings " + string.Join(", ", timings) + "; actions " + string.Join(", ", actions) + "; knockdown " + chainLine + "; " + deathLine);
    }

    // The largest gap between two rigs' poses: every KnockdownBones bone relative to the hips in the root's frame, and
    // the hips height. Relative to the hips, the driver's horizontal hip hold drops out.
    static float PoseGap(Rig a, Rig b)
    {
        Vector3 hipsA = RootLocal(a.Root.transform, a.Animator.GetBoneTransform(HumanBodyBones.Hips).position);
        Vector3 hipsB = RootLocal(b.Root.transform, b.Animator.GetBoneTransform(HumanBodyBones.Hips).position);
        float worst = Mathf.Abs(hipsA.y - hipsB.y);
        foreach (HumanBodyBones bone in KnockdownBones)
        {
            Transform boneA = a.Animator.GetBoneTransform(bone), boneB = b.Animator.GetBoneTransform(bone);
            if (boneA == null || boneB == null) continue;
            worst = Mathf.Max(worst, (RootLocal(a.Root.transform, boneA.position) - hipsA - (RootLocal(b.Root.transform, boneB.position) - hipsB)).magnitude);
        }
        return worst;
    }

    // R6: footsteps per cycle of the clip actually playing, at the playback speed the driver actually runs it.
    static IEnumerator Footsteps()
    {
        var failures = new List<string>();
        Rig rig = Spawn(RegistryScale, Vector3.zero, 21f, true);
        var counter = new StepCounter();
        rig.Driver.Footstep += counter.On;

        float t0 = Time.time, r0 = Time.realtimeSinceStartup;
        counter.Counting = true;
        while (Time.time - t0 < 1f) { rig.Move(0f, Vector3.forward, Mode.Hiding); yield return null; Watch(r0, 30f); }
        counter.Counting = false;
        int idle = counter.Count;
        if (idle != 0) failures.Add("Hiding, stopped: " + idle + " footsteps in 1 s, expected none");

        var walk = new StepWindow();
        yield return MeasureSteps(rig, counter, 1.5f, Mode.Hiding, Bound("WhistleblowerVanilla_Walk"), WalkStepsPerCycle, walk);
        var run = new StepWindow();
        yield return MeasureSteps(rig, counter, 6f, Mode.Escape, Bound("WhistleblowerVanilla_Sprint"), RunStepsPerCycle, run);

        string walkLine = StepLine("Hiding 1.5 m/s Walk", walk, WalkStepsPerCycle, WalkIntensity);
        string runLine = StepLine("Escape 6 m/s Run", run, RunStepsPerCycle, RunIntensity);
        Emit("FOOTSTEPS idle " + idle + " in 1.0 s; " + walkLine + "; " + runLine);
        foreach (var (label, w, intensity) in new[] { ("walk", walk, WalkIntensity), ("run", run, RunIntensity) })
        {
            if (Mathf.Abs(w.Steps - w.Expected) > 1f + 1e-3f) failures.Add(label + " " + w.Steps + " steps, expected " + F(w.Expected, "0.0") + " +-1");
            if (w.Steps > 0 && (Mathf.Abs(w.MinIntensity - intensity) > .01f || Mathf.Abs(w.MaxIntensity - intensity) > .01f))
                failures.Add(label + " intensity " + F(w.MinIntensity, "0.00") + "-" + F(w.MaxIntensity, "0.00") + ", expected " + F(intensity, "0.00"));
        }
        Verdict(failures, "idle " + idle + "; " + walkLine + "; " + runLine);
    }

    static string StepLine(string label, StepWindow w, int perCycle, float intensity) =>
        label + " " + w.Steps + " steps in " + F(w.Seconds, "0.00") + " s (expected " + F(w.Expected, "0.0") + ": playback x" + F(w.Rate) + ", "
        + F(w.Cycles, "0.00") + " cycles x " + perCycle + "), intensity " + F(w.MinIntensity, "0.00") + "-" + F(w.MaxIntensity, "0.00") + " (expected " + F(intensity, "0.00") + ")";

    static IEnumerator MeasureSteps(Rig rig, StepCounter counter, float speed, Mode mode, AnimationClip clip, int perCycle, StepWindow result)
    {
        float t0 = Time.time, r0 = Time.realtimeSinceStartup;
        // Lead-in: the state switches, its dwell passes and the clip blends fully in.
        while (Time.time - t0 < .6f) { rig.Move(speed, Vector3.forward, mode); yield return null; Watch(r0, 30f); }
        ClipState start = Strongest(rig.Animator, clip);
        if (start == null) throw new RowFailure(clip.name + " is not in the driver's graph");
        float w0 = Time.time;
        counter.Count = 0;
        counter.Intensities.Clear();
        counter.Counting = true;
        while (Time.time - w0 < 3f) { rig.Move(speed, Vector3.forward, mode); yield return null; Watch(r0, 60f); }
        counter.Counting = false;
        ClipState end = Strongest(rig.Animator, clip);
        result.Seconds = Time.time - w0;
        // Looping clip playables are not wrapped: the time difference is the clip time played in the window.
        result.ClipSeconds = (float)(end.Time - start.Time);
        result.Rate = result.ClipSeconds / result.Seconds;
        result.Cycles = result.ClipSeconds / clip.length;
        result.Expected = result.Cycles * perCycle;
        result.Steps = counter.Count;
        result.MinIntensity = counter.Intensities.Count > 0 ? counter.Intensities.Min() : 0f;
        result.MaxIntensity = counter.Intensities.Count > 0 ? counter.Intensities.Max() : 0f;
    }

    // R7: ground speed of the bound Walk and Sprint cycles at player size, against the driver's stride references.
    static IEnumerator Stride()
    {
        var failures = new List<string>();
        var lines = new List<string>();
        Rig rig = Spawn(RegistryScale, new Vector3(0f, 0f, 8f), 0f, false);
        yield return null;
        Transform left = rig.Animator.GetBoneTransform(HumanBodyBones.LeftFoot), right = rig.Animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (left == null || right == null) throw new RowFailure("the avatar maps no LeftFoot/RightFoot");
        var measured = new Dictionary<string, float>();
        foreach (var (label, address, reference, constant) in new[]
        {
            ("Walk", "WhistleblowerVanilla_Walk", WhistleblowerAnimationDriver.WalkReferenceSpeed, "WalkReferenceSpeed"),
            ("Sprint", "WhistleblowerVanilla_Sprint", WhistleblowerAnimationDriver.RunReferenceSpeed, "RunReferenceSpeed"),
        })
        {
            AnimationClip clip = Bound(address);
            int n = Mathf.RoundToInt(clip.length * StrideRate);
            var times = new float[n + 1];
            var l = new Vector3[n + 1];
            var r = new Vector3[n + 1];
            using (var pose = new ManualPose(rig.Animator, clip, "WhistleblowerDriverChecks/Stride/" + label))
            {
                for (int i = 0; i <= n; i++)
                {
                    times[i] = Mathf.Min(i / StrideRate, clip.length);
                    pose.At(times[i]);
                    l[i] = RootLocal(rig.Root.transform, left.position);
                    r[i] = RootLocal(rig.Root.transform, right.position);
                }
            }
            var (leftSpeed, leftStance) = StanceSpeed(times, l);
            var (rightSpeed, rightStance) = StanceSpeed(times, r);
            float speed = (leftSpeed + rightSpeed) * .5f;
            measured[label] = speed;
            lines.Add(label + " " + F(speed) + " m/s (left " + F(leftSpeed) + " over " + leftStance + " stance samples, right " + F(rightSpeed) + " over " + rightStance
                + "; " + (n + 1) + " samples at " + F(StrideRate, "0") + " Hz, root scale " + F(RegistryScale) + "); driver " + constant + " " + F(reference));
            if (float.IsNaN(speed) || speed <= 0f) failures.Add(label + " stance speed " + F(speed) + " is not a forward stride");
            else if (Mathf.Abs(reference - speed) > StrideTolerance * speed)
                failures.Add(constant + " " + F(reference) + " is " + F((reference / speed - 1f) * 100f, "0.0") + "% from the measured " + label + " " + F(speed) + " m/s (+-10% allowed)");
        }
        Emit("STRIDE Walk=" + F(measured["Walk"]) + " Sprint=" + F(measured["Sprint"]));
        foreach (string line in lines) Emit("  " + line);
        Verdict(failures, string.Join("; ", lines));
    }

    // Stance: samples within StanceBand of the foot's lowest height. Speed: the mean of -dz/dt over consecutive stance
    // samples, z forward in root space (the body faces +Z).
    static (float Speed, int Samples) StanceSpeed(float[] times, Vector3[] foot)
    {
        float floor = foot.Min(p => p.y);
        int samples = foot.Count(p => p.y <= floor + StanceBand), pairs = 0;
        double sum = 0;
        for (int i = 0; i + 1 < foot.Length; i++)
        {
            float dt = times[i + 1] - times[i];
            if (dt <= 0f || foot[i].y > floor + StanceBand || foot[i + 1].y > floor + StanceBand) continue;
            sum += -(foot[i + 1].z - foot[i].z) / dt;
            pairs++;
        }
        return (pairs > 0 ? (float)(sum / pairs) : float.NaN, samples);
    }

    // R8: the 12 bound clips land on V6's source poses at the registry scale and miss them at root scale 1.
    static IEnumerator Fidelity()
    {
        var failures = new List<string>();
        string[] bones = _poses.bones;
        if (bones == null || bones.Length != 10) throw new RowFailure("review-poses has " + (bones != null ? bones.Length : 0) + " key bones, expected 10");
        var summary = new FidelitySummary
        {
            bundleSha256 = _poses.bundleSha256, k = _poses.k, rigScale = RegistryScale, rawScale = 1f, bones = bones,
            convention = "metarig frame and origin, world metres: Quaternion.Inverse(metarig.rotation) * (bone.position - metarig.position); at root scale "
                + F(RegistryScale) + " the metarig's lossy scale is k, so this equals V6's metarig.InverseTransformPoint(bone) * k",
            classes = Classes.Select(c => c.Label).ToArray(), tolerancesCm = Classes.Select(c => c.Tolerance * 100f).ToArray(),
        };
        Emit("FIDELITY clip | rig-scale " + F(RegistryScale) + " max/mean cm (worst; class maxima) | raw 1.000 max/mean cm (worst) | verdict");
        int rigWithin = 0, rawOutside = 0;
        foreach (string address in ClipFacts.Select(f => f.Address))
        {
            if (!_bound.TryGetValue(address, out AnimationClip clip)) { failures.Add(address + " was not bound in R3"); continue; }
            ReviewClip review = _poses.clips.FirstOrDefault(c => c.address == address);
            if (review == null || review.times == null || review.positions == null || review.positions.Length != review.times.Length * bones.Length * 3)
            {
                failures.Add("review-poses has no usable poses for " + address);
                continue;
            }
            var measured = new Errors[2];
            for (int pass = 0; pass < 2; pass++)
            {
                bool rigScale = pass == 0;
                Rig rig = Spawn(rigScale ? RegistryScale : 1f, new Vector3(10f + 3f * pass, 0f, 0f), 0f, false);
                yield return null;
                Transform[] keys = KeyBones(rig, bones);
                if (rigScale && Mathf.Abs(rig.Metarig.lossyScale.x - _poses.k) > 1e-4f * _poses.k)
                    failures.Add(address + ": metarig lossy scale " + rig.Metarig.lossyScale.x.ToString("0.0000000", CultureInfo.InvariantCulture) + " at root scale "
                        + F(RegistryScale) + " is not k " + _poses.k.ToString("0.0000000", CultureInfo.InvariantCulture));
                var errors = new Errors();
                using (var pose = new ManualPose(rig.Animator, clip, "WhistleblowerDriverChecks/Fidelity/" + address + (rigScale ? "/rig" : "/raw")))
                {
                    for (int j = 0; j < review.times.Length; j++)
                    {
                        pose.At(review.times[j]);
                        for (int b = 0; b < keys.Length; b++)
                        {
                            int o = (j * keys.Length + b) * 3;
                            var expected = new Vector3(review.positions[o], review.positions[o + 1], review.positions[o + 2]);
                            errors.Add(bones[b], j, review.times[j], Vector3.Distance(Metres(rig.Metarig, keys[b]), expected));
                        }
                    }
                }
                Retire(rig);
                measured[pass] = errors;
            }
            Errors atRig = measured[0], raw = measured[1];
            var entry = new FidelityClip
            {
                address = address,
                rigMaxCm = atRig.Max * 100f, rigMeanCm = atRig.Mean * 100f, rigWorstBone = atRig.WorstBone, rigWorstFrame = atRig.WorstFrame, rigWorstTime = atRig.WorstTime,
                rigClassMaxCm = atRig.ClassMaxCm, rigWithin = atRig.Within,
                rawMaxCm = raw.Max * 100f, rawMeanCm = raw.Mean * 100f, rawWorstBone = raw.WorstBone, rawWorstFrame = raw.WorstFrame, rawWorstTime = raw.WorstTime,
                rawClassMaxCm = raw.ClassMaxCm, rawOutside = !raw.Within,
            };
            summary.clips.Add(entry);
            if (entry.rigWithin) rigWithin++;
            else failures.Add(address + " at rig scale: " + string.Join(", ", Classes.Select((c, i) => c.Label + " " + F(entry.rigClassMaxCm[i], "0.00") + " cm (<= " + F(c.Tolerance * 100f, "0.#") + ")")));
            if (entry.rawOutside) rawOutside++;
            else failures.Add(address + " at root scale 1 is within tolerance (max " + F(entry.rawMaxCm, "0.00") + " cm): the raw control does not discriminate");
            Emit("FIDELITY " + address + " | " + F(entry.rigMaxCm, "0.00") + "/" + F(entry.rigMeanCm, "0.00") + " (" + entry.rigWorstBone + " f" + entry.rigWorstFrame
                + " t=" + F(entry.rigWorstTime) + "; " + string.Join(", ", Classes.Select((c, i) => c.Label + " " + F(entry.rigClassMaxCm[i], "0.00"))) + ") | "
                + F(entry.rawMaxCm, "0.00") + "/" + F(entry.rawMeanCm, "0.00") + " (" + entry.rawWorstBone + " f" + entry.rawWorstFrame + ") | rig "
                + (entry.rigWithin ? "within" : "OUTSIDE") + ", raw " + (entry.rawOutside ? "outside" : "WITHIN"));
        }
        bool gate = rigWithin == ClipFacts.Length && rawOutside == ClipFacts.Length;
        summary.result = gate ? "PASS" : "FAIL";
        _fidelity = summary.result;
        string path = Path.Combine(_evidence, "fidelity-summary.json");
        File.WriteAllText(path, JsonUtility.ToJson(summary, true));
        Emit("FIDELITY RESULT " + summary.result + " rigWithin=" + rigWithin + "/" + ClipFacts.Length + " rawOutside=" + rawOutside + "/" + ClipFacts.Length + " (" + path + ")");
        Verdict(failures, rigWithin + "/" + ClipFacts.Length + " clips within tolerance at root scale " + F(RegistryScale) + ", " + rawOutside + "/" + ClipFacts.Length
            + " outside at root scale 1; " + path);
    }

    // R9: one PNG per custom clip, rendered while the real driver plays it.
    static IEnumerator Frames()
    {
        var run = new FrameRun();
        string folder = Path.Combine(_evidence, "frames");
        Directory.CreateDirectory(folder);
        foreach (string old in Directory.GetFiles(folder, "*_driver.png")) File.Delete(old);
        bool asyncShaders = ShaderUtil.allowAsyncCompilation;
        // A shader compiling asynchronously renders as a placeholder; the grabs need the real Standard shader.
        ShaderUtil.allowAsyncCompilation = false;
        Stage();
        // The body faces +Z: a 3/4 front view, from the punching side for the punches, from higher up on the floor.
        var front = new Vector3(-.55f, .25f, .8f);
        var floor = new Vector3(.7f, .6f, .55f);
        try
        {
            Rig guard = FrameRig(run);
            yield return Capture(guard, Mode.Cornered, Time.time, 1.5f, "CombatIdle", front, run, "Cornered, stopped");
            Retire(guard);
            yield return null;

            yield return ActionShot(Act.PunchLeft, "PunchLeft", d => d.PunchContactDelay(true), new Vector3(-.75f, .2f, .65f), run);
            yield return ActionShot(Act.PunchRight, "PunchRight", d => d.PunchContactDelay(false), new Vector3(.75f, .2f, .65f), run);
            yield return ActionShot(Act.StepBack, "Evade", d => .3f, front, run);
            yield return ActionShot(Act.Stumble, "Stumble", d => .5f, front, run);

            Rig down = FrameRig(run);
            float s0 = Time.time, r0 = Time.realtimeSinceStartup;
            while (Time.time - s0 < .5f) { down.Hold(Mode.Cornered); yield return null; Watch(r0, 30f); }
            float t0 = Time.time;
            down.Driver.ApplyAction(Act.KnockdownFront);
            yield return Capture(down, Mode.Cornered, t0, WhistleblowerAnimationDriver.CrawlStartTime(true) + 1.5f, "CrawlBackward", floor, run, "ApplyAction(KnockdownFront)");
            yield return Capture(down, Mode.Cornered, t0, WhistleblowerAnimationDriver.CrawlEndTime(true) + 1f, "GetUp", floor, run, "ApplyAction(KnockdownFront)");
            Retire(down);
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            Time.timeScale = 1f;
        }
        foreach (string shot in run.Shots) Emit("FRAME " + shot);
        if (run.Textured == 0) run.Failures.Add("no material carried a _BaseColorMap into the Standard swap (" + run.Swapped + " materials swapped)");
        if (_frames != 7) run.Failures.Add(_frames + "/7 frames valid");
        Verdict(run.Failures, _frames + "/7 frames in " + folder + " (" + run.Textured + "/" + run.Swapped + " swapped materials textured from _BaseColorMap)");
    }

    static IEnumerator ActionShot(Act action, string label, Func<WhistleblowerAnimationDriver, float> delay, Vector3 direction, FrameRun run)
    {
        Rig rig = FrameRig(run);
        float s0 = Time.time, r0 = Time.realtimeSinceStartup;
        while (Time.time - s0 < .5f) { rig.Hold(Mode.Cornered); yield return null; Watch(r0, 30f); }
        float t0 = Time.time;
        rig.Driver.ApplyAction(action);
        yield return Capture(rig, Mode.Cornered, t0, delay(rig.Driver), label, direction, run, "ApplyAction(" + action + ")");
        Retire(rig);
        yield return null;
    }

    static Rig FrameRig(FrameRun run, Vector3 position = default)
    {
        Rig rig = Spawn(RegistryScale, position, 0f, true);
        SwapToStandard(rig.Root, run);
        return rig;
    }

    // Drives the rig until `at` seconds after t0, freezes game time so the skinned pose holds, renders it, and checks
    // that the clip the grab is named for carries the pose.
    static IEnumerator Capture(Rig rig, Mode mode, float t0, float at, string label, Vector3 direction, FrameRun run, string after)
    {
        float r0 = Time.realtimeSinceStartup;
        while (Time.time - t0 < at) { rig.Hold(mode); yield return null; Watch(r0, 60f); }
        float captured = Time.time - t0;
        Time.timeScale = 0f;
        try
        {
            // Two frozen frames: the player loop evaluates and skins the held pose before the manual render.
            yield return null;
            yield return null;
            string address = "WhistleblowerVanilla_" + label;
            ClipState shown = Strongest(rig.Animator, Bound(address));
            ClipState top = Dominant(rig.Animator);
            string path = Path.Combine(_evidence, "frames", address + "_driver.png");
            var (coverage, spread) = Render(rig, direction, path);
            bool valid = File.Exists(path) && coverage >= .02f && spread >= .02f;
            bool playing = shown != null && shown.Weight >= .5f;
            int locomotion = rig.Driver.ActiveLocomotionState;
            run.Shots.Add(Path.GetFileName(path) + " at " + F(captured) + " s after " + after + " (action " + ActionName(rig.Driver.ActiveActionState) + ", locomotion "
                + (locomotion >= 0 && locomotion < LocomotionSlots.Length ? LocomotionSlots[locomotion].Name : locomotion.ToString(CultureInfo.InvariantCulture)) + "): "
                + Describe(shown) + "; dominant " + Describe(top) + "; body covers " + F(coverage * 100f, "0.0") + "% of the frame, luminance sd " + F(spread));
            if (!valid) run.Failures.Add(Path.GetFileName(path) + " is missing or uniform (coverage " + F(coverage * 100f, "0.0") + "%, luminance sd " + F(spread) + ")");
            if (!playing) run.Failures.Add(address + " does not carry the pose at the grab: " + Describe(shown) + ", dominant " + Describe(top));
            if (valid && playing) _frames++;
        }
        finally { Time.timeScale = 1f; }
    }

    // The grabs only: HDRP/Lit cannot render in this built-in project, so each renderer gets Standard with the source
    // material's _BaseColorMap as _MainTex and its _BaseColor as _Color.
    static void SwapToStandard(GameObject root, FrameRun run)
    {
        Shader standard = Shader.Find("Standard");
        if (standard == null) throw new RowFailure("Shader.Find(\"Standard\") is null");
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] source = renderer.sharedMaterials;
            var swapped = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                Material from = source[i];
                var to = new Material(standard) { name = (from != null ? from.name : "none") + " (fixture Standard)" };
                _spawned.Add(to);
                to.SetFloat("_Glossiness", .2f);
                if (from != null)
                {
                    bool hasMap = from.HasProperty("_BaseColorMap") || from.GetTexturePropertyNames().Contains("_BaseColorMap");
                    Texture map = hasMap ? from.GetTexture("_BaseColorMap") : null;
                    if (map != null) { to.SetTexture("_MainTex", map); run.Textured++; }
                    if (from.HasProperty("_BaseColor")) to.SetColor("_Color", from.GetColor("_BaseColor"));
                }
                swapped[i] = to;
                run.Swapped++;
            }
            renderer.sharedMaterials = swapped;
        }
    }

    // Key and fill directional lights and a flat ambient term; no floor, so the frame's coverage is the body's.
    static void Stage()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.38f, .38f, .4f);
        RenderSettings.fog = false;
        AddLight(new Vector3(40f, 145f, 0f), 1.1f, true);
        AddLight(new Vector3(25f, 215f, 0f), .45f, false);
        AddLight(new Vector3(20f, 10f, 0f), .6f, false);
    }

    static void AddLight(Vector3 euler, float intensity, bool shadows)
    {
        var light = new GameObject("Fixture light " + F(intensity, "0.00")).AddComponent<Light>();
        _spawned.Add(light.gameObject);
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(euler);
        light.intensity = intensity;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
    }

    // World bounds of the posed skeleton (every transform under metarig, the _end tips included), padded for the
    // flesh and helmet around the joints. The bones are where the skin is drawn, at any root scale.
    static Bounds BodyBounds(Rig rig)
    {
        Transform[] bones = rig.Metarig.GetComponentsInChildren<Transform>(true);
        var bounds = new Bounds(bones[0].position, Vector3.zero);
        foreach (Transform bone in bones) bounds.Encapsulate(bone.position);
        bounds.Expand(.4f);
        return bounds;
    }

    // Frames the whole body from `direction`, renders it after the frozen frames and returns the share of pixels off
    // the background and the luminance standard deviation.
    static (float Coverage, float Spread) Render(Rig rig, Vector3 direction, string path)
    {
        Bounds bounds = BodyBounds(rig);
        float aspect = (float)Width / Height;
        float vertical = FieldOfView * Mathf.Deg2Rad;
        float narrow = Mathf.Min(vertical, 2f * Mathf.Atan(Mathf.Tan(vertical * .5f) * aspect));
        float distance = bounds.extents.magnitude / Mathf.Sin(narrow * .5f) * .9f;
        return RenderCamera(bounds.center + direction.normalized * distance, bounds.center, FieldOfView, Width, Height, path);
    }

    // Renders what a camera at `position` looking at `target` sees into a PNG and returns the share of pixels off the
    // background and the luminance standard deviation.
    static (float Coverage, float Spread) RenderCamera(Vector3 position, Vector3 target, float fieldOfView, int width, int height, string path)
    {
        var cameraObject = new GameObject("Fixture camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        var background = new Color(.05f, .05f, .055f);
        camera.backgroundColor = background;
        camera.fieldOfView = fieldOfView;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = 100f;
        camera.transform.position = position;
        camera.transform.LookAt(target);
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        camera.targetTexture = rt;
        RenderTexture previous = RenderTexture.active;
        Texture2D image = null;
        try
        {
            camera.Render();
            camera.Render();
            RenderTexture.active = rt;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Color32[] pixels = image.GetPixels32();
            Color32 bg = background;
            int off = 0;
            double sum = 0, squares = 0;
            foreach (Color32 p in pixels)
            {
                if (Mathf.Abs(p.r - bg.r) + Mathf.Abs(p.g - bg.g) + Mathf.Abs(p.b - bg.b) > 24) off++;
                double luminance = (.2126 * p.r + .7152 * p.g + .0722 * p.b) / 255.0;
                sum += luminance;
                squares += luminance * luminance;
            }
            double mean = sum / pixels.Length;
            return ((float)off / pixels.Length, (float)Math.Sqrt(Math.Max(0, squares / pixels.Length - mean * mean)));
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            rt.Release();
            Object.Destroy(rt);
            if (image != null) Object.Destroy(image);
            Object.Destroy(cameraObject);
        }
    }

    // R10: the knockdown chain as the server shows it, sampled every 0.1 s on the fixed clock. The hit rig takes a head,
    // a body and a rib hit while down; a twin beside it takes none. SPIKE: no bone leaves the line between its
    // neighbouring samples. HEAD: the attacker's camera keeps the head in view. HOLD: some bone keeps moving through
    // every second of the chain. TWIN: the hits change nothing. A third rig takes BurstHits standing: SPIKE, and the
    // action mixer never empties under a showing action layer. A fourth takes BurstHits and is knocked down after the
    // last in its frame: SPIKE. The burst rigs and the single-hit twin add WRAP: the Hurt clip never wraps to its first
    // frame while it shows (WatchHurtWrap).
    static IEnumerator KnockdownContinuity()
    {
        var failures = new List<string>();
        var run = new FrameRun();
        string folder = SheetFolder("knockdown", "kd_*.png");
        KnockdownRig hit = KnockdownSetup("hit", Vector3.zero, run), twin = KnockdownSetup("twin", new Vector3(3f, 0f, 0f), run);
        foreach (KnockdownRig kd in new[] { hit, twin })
        {
            kd.Events.Add((0, Act.KnockdownFront));
            kd.SampleFrom = -LeadFrames;
            kd.SampleTo = Mathf.FloorToInt((KnockdownSeconds + AfterKnockdownSeconds) * FrameRate);
        }
        foreach (var (time, action) in KnockdownHits) hit.Events.Add((Mathf.RoundToInt(time * FrameRate), action));
        hit.SheetFolder = folder;
        hit.SheetPrefix = "kd";
        KnockdownRig burst = KnockdownSetup("burst", new Vector3(6f, 0f, 0f), run), single = KnockdownSetup("single hit", new Vector3(9f, 0f, 0f), run);
        KnockdownRig burstDown = KnockdownSetup("burst into knock-down", new Vector3(12f, 0f, 0f), run);
        foreach (var (time, action) in BurstHits)
        {
            burst.Events.Add((Mathf.RoundToInt(time * FrameRate), action));
            burstDown.Events.Add((Mathf.RoundToInt(time * FrameRate), action));
        }
        int lastHit = Mathf.RoundToInt(BurstHits[BurstHits.Length - 1].Time * FrameRate);
        burstDown.Events.Add((lastHit, Act.KnockdownFront));
        single.Events.Add((0, BurstHits[0].Action));
        foreach (KnockdownRig kd in new[] { burst, single, burstDown })
        {
            kd.SampleFrom = -LeadFrames;
            kd.SampleTo = Mathf.RoundToInt((BurstHits[BurstHits.Length - 1].Time + BurstAfterSeconds) * FrameRate);
            kd.WatchWrap = true;
        }
        burst.WatchMixer = true;
        KnockdownRig[] rigs = { hit, twin, burst, single, burstDown };
        yield return RunKnockdown(rigs);
        foreach (KnockdownRig kd in rigs) CheckSamples(kd);

        List<Finding> spikes = Spikes(hit), heads = HeadMargins(hit), holds = HoldWindows(hit), twins = TwinGaps(hit, twin);
        if (spikes.Count == 0 || heads.Count == 0 || holds.Count == 0 || twins.Count == 0)
            throw new RowFailure("too few samples: " + hit.Samples.Count + " (spike " + spikes.Count + ", head " + heads.Count + ", hold " + holds.Count + ", twin " + twins.Count + ")");
        List<Finding> hidden = heads.Where(f => f.Value < 0f).OrderBy(f => f.Index).ToList();
        float clock = Mathf.Max(ClockDeviation(hit), ClockDeviation(twin));
        int[] getUpWindow = Enumerable.Range(1, hit.Samples.Count - 2)
            .Where(k => hit.Samples[k].Action == GetUpSlot && hit.Samples[k].GetUpTime >= GetUpCrossFadeSeconds).ToArray();
        if (getUpWindow.Length == 0) throw new RowFailure("no GetUp sample after the step's " + F(GetUpCrossFadeSeconds, "0.0") + " s cross-fade");
        List<Finding> getUpTwin = GetUpTwinSpikes(hit, getUpWindow, run);
        float getUpLimit = TwinSpikeLimit(getUpTwin);
        Finding[] overSpike = spikes.Where(f => f.Value > (getUpWindow.Contains(f.Index) ? getUpLimit : SpikeLimit)).ToArray();
        Finding getUpWorst = spikes.First(f => getUpWindow.Contains(f.Index)), otherWorst = spikes.First(f => !getUpWindow.Contains(f.Index));
        Emit("CONTINUITY " + hit.Samples.Count + " samples every 0.1 s from " + F(Rel(hit, hit.Samples[0]), "0.0") + " s to " + F(Rel(hit, hit.Samples.Last()), "0.0")
            + " s; standing head " + F(hit.StandingHead) + " m; clock deviation " + F(clock * 1000f, "0.00") + " ms; hits "
            + string.Join(", ", KnockdownHits.Select(h => h.Action + "@" + F(h.Time, "0.0"))) + "; bones " + string.Join(", ", KnockdownBones.Select((b, i) => b + "=" + hit.Bones[i].name)));
        Emit("CONTINUITY STATES hit " + StateSequence(hit) + " | twin " + StateSequence(twin));
        Emit("CONTINUITY SPIKE max " + F(otherWorst.Value) + " m outside the GetUp step after its " + F(GetUpCrossFadeSeconds, "0.0") + " s cross-fade (limit " + F(SpikeLimit, "0.00")
            + "); inside it (" + F(Rel(hit, hit.Samples[getUpWindow[0]]), "0.0") + " to " + F(Rel(hit, hit.Samples[getUpWindow[getUpWindow.Length - 1]]), "0.0") + " s) max "
            + F(getUpWorst.Value) + " m at " + Located(hit, getUpWorst) + " (limit " + F(getUpLimit) + ": the GetUp clip alone at the same clip times scores " + F(getUpTwin[0].Value)
            + " m at " + Located(hit, getUpTwin[0]) + " " + getUpTwin[0].Note + ", plus " + F(TwinSpikeMargin, "0.00") + ", at least " + F(SpikeLimit, "0.00") + "); worst " + Worst(hit, spikes));
        Emit("CONTINUITY HEAD hidden " + hidden.Count + "/" + heads.Count + " samples"
            + (hidden.Count > 0 ? ", first " + F(Rel(hit, hit.Samples[hidden[0].Index]), "0.0") + " s, last " + F(Rel(hit, hit.Samples[hidden[hidden.Count - 1].Index]), "0.0") + " s" : "")
            + "; smallest margins " + Worst(hit, heads));
        Emit("CONTINUITY HOLD " + holds.Count + " windows, smallest " + F(holds[0].Value) + " m from " + F(Rel(hit, hit.Samples[holds[0].Index]), "0.0")
            + " s (limit " + F(HoldLimit, "0.00") + "); smallest " + Worst(hit, holds));
        Emit("CONTINUITY TWIN max " + F(twins[0].Value) + " m (limit " + F(TwinLimit, "0.00") + "); worst " + Worst(hit, twins));
        string sheet = SheetSummary(hit, folder, run);
        Emit("CONTINUITY FRAMES " + sheet);

        foreach (Finding f in overSpike)
            failures.Add("SPIKE " + F(f.Value) + " m at " + Located(hit, f) + ", over " + F(getUpWindow.Contains(f.Index) ? getUpLimit : SpikeLimit));
        if (hidden.Count > 0) failures.Add("HEAD hidden in " + hidden.Count + "/" + heads.Count + " samples, first at " + Located(hit, hidden[0]));
        if (holds[0].Value < HoldLimit) failures.Add("HOLD " + F(holds[0].Value) + " m in the window from " + Located(hit, holds[0]) + ", under " + F(HoldLimit, "0.00"));
        if (twins[0].Value > TwinLimit) failures.Add("TWIN " + F(twins[0].Value) + " m at " + Located(hit, twins[0]) + ", over " + F(TwinLimit, "0.00"));
        if (clock > ClockTolerance) failures.Add("the game clock drifted " + F(clock * 1000f, "0.00") + " ms from the frame count");
        SheetFailures(hit, failures);

        List<Finding> burstSpikes = Spikes(burst), singleSpikes = Spikes(single);
        float burstLimit = TwinSpikeLimit(singleSpikes);
        string mixer = burst.MixerFrames == 0
            ? "the action layer never showed"
            : "action mixer sum lowest " + F(burst.LowestMixer) + " at " + F(burst.LowestMixerFrame / (float)FrameRate, "0.000") + " s with the action layer at "
                + F(burst.LowestMixerRoot, "0.00") + " (limit " + F(MixerSumLimit, "0.00") + " over " + burst.MixerFrames + " frames above " + F(MixerFloor, "0.00") + ")";
        Emit("CONTINUITY BURST " + string.Join(", ", BurstHits.Select(h => h.Action + "@" + F(h.Time, "0.0"))) + " cornered; states " + StateSequence(burst)
            + "; SPIKE max " + F(burstSpikes[0].Value) + " m (limit " + F(burstLimit) + ": the single " + BurstHits[0].Action + " twin's max " + F(singleSpikes[0].Value)
            + " m plus " + F(TwinSpikeMargin, "0.00") + ", at least " + F(SpikeLimit, "0.00") + "); worst " + Worst(burst, burstSpikes) + "; single twin worst "
            + Worst(single, singleSpikes) + "; " + mixer + "; burst " + WrapNote(burst) + "; single twin " + WrapNote(single));
        if (burstSpikes[0].Value > burstLimit) failures.Add("burst: SPIKE " + F(burstSpikes[0].Value) + " m at " + Located(burst, burstSpikes[0]) + ", over " + F(burstLimit));
        if (burst.MixerFrames == 0) failures.Add("burst: " + mixer);
        else if (burst.LowestMixer < MixerSumLimit)
            failures.Add("burst: the action mixer sums to " + F(burst.LowestMixer) + " at " + F(burst.LowestMixerFrame / (float)FrameRate, "0.000") + " s while the action layer shows "
                + F(burst.LowestMixerRoot, "0.00"));

        List<Finding> burstDownSpikes = Spikes(burstDown);
        Emit("CONTINUITY BURST KNOCKDOWN the burst, then KnockdownFront@" + F(lastHit / (float)FrameRate, "0.0") + " after the last hit in its frame; states "
            + StateSequence(burstDown) + "; SPIKE max " + F(burstDownSpikes[0].Value) + " m (limit " + F(burstLimit) + ", the burst's); worst " + Worst(burstDown, burstDownSpikes)
            + "; " + WrapNote(burstDown));
        if (burstDownSpikes[0].Value > burstLimit)
            failures.Add("burst into knock-down: SPIKE " + F(burstDownSpikes[0].Value) + " m at " + Located(burstDown, burstDownSpikes[0]) + ", over " + F(burstLimit));
        foreach (KnockdownRig kd in new[] { burst, single, burstDown })
            if (kd.WrapFrame >= 0) failures.Add(kd.Label + ": " + WrapNote(kd));
        Verdict(failures, "SPIKE " + F(spikes[0].Value) + " m, HEAD hidden 0/" + heads.Count + ", HOLD smallest " + F(holds[0].Value) + " m, TWIN " + F(twins[0].Value) + " m; burst SPIKE "
            + F(burstSpikes[0].Value) + " m (limit " + F(burstLimit) + "), action mixer sum lowest " + F(burst.LowestMixer) + "; burst into knock-down SPIKE "
            + F(burstDownSpikes[0].Value) + " m (limit " + F(burstLimit) + "); WRAP none in 3 rigs; " + sheet);
    }

    // R11: a death in the middle of the fall, in the middle of the crawl, 0.9 s into the get-up and in the get-up's
    // fade-out (FadeOutDeathLead before the chain ends, the action layer between 0 and 1), a standing death from Run and
    // a death LateFlinchDeath after a HeadHit, near the end of its Hurt clip. Per case SPIKE as in R10 (the death from
    // Run against a twin that runs on, TwinSpikeLimit) and PARK: the last 0.5 s hold still. The knockdown cases add
    // RISE: the head never climbs more than RiseLimit above where it was at the death (he does not stand up). The late
    // flinch adds WRAP as in R10; its SPIKE is printed beside a twin that takes the hit without the death, not judged:
    // the Hurt clip's end pose, held under the death's cross-fade, bends the hand's path by about the twin margin.
    static IEnumerator DeathContinuity()
    {
        var failures = new List<string>();
        var run = new FrameRun();
        string folder = SheetFolder("death-getup", "dg_*.png");
        float crawlStart = WhistleblowerAnimationDriver.CrawlStartTime(true), crawlEnd = WhistleblowerAnimationDriver.CrawlEndTime(true);
        float chainEnd = WhistleblowerAnimationDriver.KnockdownDuration(true);
        // Death time from the first action (Start); a case without one runs at RunDeathSpeed until it dies at 0.
        var cases = new (string Label, float Death, Act? Start, bool FadeOut)[]
        {
            ("fall", crawlStart * .5f, Act.KnockdownFront, false), ("crawl", (crawlStart + crawlEnd) * .5f, Act.KnockdownFront, false),
            ("get-up", crawlEnd + .9f, Act.KnockdownFront, false), ("get-up fade-out", chainEnd - FadeOutDeathLead, Act.KnockdownFront, true),
            ("run", 0f, null, false), ("late flinch", LateFlinchDeath, Act.HeadHit, false),
        };
        const int sheetCase = 2, flinchCase = 5;
        var rigs = new KnockdownRig[cases.Length];
        for (int i = 0; i < cases.Length; i++)
        {
            bool sheet = i == sheetCase;
            KnockdownRig kd = rigs[i] = KnockdownSetup(cases[i].Label, new Vector3(sheet ? 0f : 3f * (i + 1), 0f, 0f), run);
            int death = Mathf.RoundToInt(cases[i].Death * FrameRate);
            if (cases[i].Start is Act start) kd.Events.Add((0, start));
            else kd.Feed = RunFeed;
            kd.WatchWrap = cases[i].Start == Act.HeadHit;
            kd.Events.Add((death, Act.Death));
            kd.Anchor = death;
            kd.SampleFrom = death - LeadFrames;
            kd.SampleTo = death + Mathf.RoundToInt(2.5f * FrameRate);
            if (sheet)
            {
                kd.SheetFolder = folder;
                kd.SheetPrefix = "dg";
            }
        }
        KnockdownRig runTwin = KnockdownSetup("run twin", new Vector3(3f * (cases.Length + 1), 0f, 0f), run);
        runTwin.Feed = RunFeed;
        runTwin.SampleFrom = -LeadFrames;
        runTwin.SampleTo = Mathf.RoundToInt(2.5f * FrameRate);
        KnockdownRig flinchTwin = KnockdownSetup("flinch twin", new Vector3(3f * (cases.Length + 2), 0f, 0f), run);
        flinchTwin.Events.Add((0, Act.HeadHit));
        flinchTwin.Anchor = rigs[flinchCase].Anchor;
        flinchTwin.SampleFrom = rigs[flinchCase].SampleFrom;
        flinchTwin.SampleTo = rigs[flinchCase].SampleTo;
        yield return RunKnockdown(rigs.Append(runTwin).Append(flinchTwin).ToArray());
        CheckSamples(runTwin);
        CheckSamples(flinchTwin);
        List<Finding> runTwinSpikes = Spikes(runTwin), flinchTwinSpikes = Spikes(flinchTwin);
        float runLimit = TwinSpikeLimit(runTwinSpikes), flinchLimit = TwinSpikeLimit(flinchTwinSpikes);
        Emit("DEATH-CONTINUITY run twin: running on at " + F(RunDeathSpeed, "0.0") + " m/s in Escape; SPIKE max " + F(runTwinSpikes[0].Value) + " m; worst "
            + Worst(runTwin, runTwinSpikes));
        Emit("DEATH-CONTINUITY flinch twin: the late flinch's " + Act.HeadHit + " without the death, over its samples; SPIKE max " + F(flinchTwinSpikes[0].Value) + " m; worst "
            + Worst(flinchTwin, flinchTwinSpikes));

        for (int i = 0; i < rigs.Length; i++)
        {
            KnockdownRig kd = rigs[i];
            bool knockdown = cases[i].Start == Act.KnockdownFront, flinch = cases[i].Start == Act.HeadHit;
            CheckSamples(kd);
            int deathIndex = (kd.Anchor - kd.SampleFrom) / SampleFrames;
            KnockdownSample atDeath = kd.Samples[deathIndex];
            List<Finding> spikes = Spikes(kd);
            Finding rise = Rise(kd, deathIndex);
            float park = Parked(kd), clock = ClockDeviation(kd);
            string death = knockdown
                ? "death at " + F(kd.Anchor / (float)FrameRate, "0.00") + " s into the knockdown"
                : flinch
                    ? "death " + F(FrameTime(kd.Anchor), "0.00") + " s into a cornered " + Act.HeadHit + " (Hurt clip " + F(HurtClip.length, "0.00") + " s)"
                    : "standing death after " + F(WarmUpFrames / (float)FrameRate, "0.0") + " s at " + F(RunDeathSpeed, "0.0") + " m/s in Escape";
            float spikeLimit = knockdown ? SpikeLimit : flinch ? flinchLimit : runLimit;
            Emit("DEATH-CONTINUITY " + kd.Label + ": " + death + " (" + ActionName(atDeath.Action) + " w" + F(atDeath.ActionWeight, "0.00") + " before it); SPIKE max "
                + F(spikes[0].Value) + " m (" + (flinch ? "not judged; the flinch twin's max plus " + F(TwinSpikeMargin, "0.00") + " would be " + F(spikeLimit) : "limit " + F(spikeLimit)
                    + (knockdown ? "" : ": the run twin's max plus " + F(TwinSpikeMargin, "0.00") + ", at least " + F(SpikeLimit, "0.00")))
                + "); worst " + Worst(kd, spikes)
                + (knockdown ? "; RISE " + F(rise.Value) + " m above the head at the death (" + F(atDeath.World[HeadBone].y) + " m, limit " + F(RiseLimit, "0.00") + "), peak at " + Located(kd, rise) : "")
                + "; PARK " + F(park, "0.0000") + " m over the last " + F(ParkSeconds, "0.0") + " s (limit " + F(ParkLimit, "0.00") + "); clock deviation " + F(clock * 1000f, "0.00")
                + " ms; states " + StateSequence(kd) + (kd.WatchWrap ? "; " + WrapNote(kd) : ""));
            if (cases[i].FadeOut && (atDeath.Action != GetUpSlot || atDeath.ActionWeight <= MixerFloor || atDeath.ActionWeight >= 1f - MixerFloor))
                failures.Add(kd.Label + ": the death landed in " + ActionName(atDeath.Action) + " at action weight " + F(atDeath.ActionWeight, "0.00") + ", not inside the get-up's fade-out");
            if (!flinch && spikes[0].Value > spikeLimit) failures.Add(kd.Label + ": SPIKE " + F(spikes[0].Value) + " m at " + Located(kd, spikes[0]) + ", over " + F(spikeLimit));
            if (knockdown && rise.Value > RiseLimit) failures.Add(kd.Label + ": RISE " + F(rise.Value) + " m at " + Located(kd, rise) + ", over " + F(RiseLimit, "0.00"));
            if (park > ParkLimit) failures.Add(kd.Label + ": PARK " + F(park, "0.0000") + " m, over " + F(ParkLimit, "0.00"));
            if (clock > ClockTolerance) failures.Add(kd.Label + ": the game clock drifted " + F(clock * 1000f, "0.00") + " ms from the frame count");
            if (kd.WrapFrame >= 0) failures.Add(kd.Label + ": " + WrapNote(kd));
        }
        KnockdownRig getUp = rigs[sheetCase];
        string sheetLine = SheetSummary(getUp, folder, run);
        Emit("DEATH-CONTINUITY FRAMES " + sheetLine);
        SheetFailures(getUp, failures);
        Verdict(failures, cases.Length + " cases without a judged spike, rise, unparked pose or wrap; " + sheetLine);
    }

    static string SheetFolder(string name, string pattern)
    {
        string folder = Path.Combine(_evidence, "frames", name);
        Directory.CreateDirectory(folder);
        foreach (string old in Directory.GetFiles(folder, pattern)) File.Delete(old);
        return folder;
    }

    // A rig at `position` facing +Z under the AI's driver. Every rig swaps its materials to Standard: HDRP/Lit cannot
    // render here, and a rig outside the camera's view still casts a shadow into it.
    static KnockdownRig KnockdownSetup(string label, Vector3 position, FrameRun run)
    {
        Rig rig = FrameRig(run, position);
        Transform[] bones = KnockdownBones.Select(b => rig.Animator.GetBoneTransform(b)).ToArray();
        // The humanoid map leaves the Neck unmapped; the joint under the Head is the neck then.
        if (bones[NeckBone] == null && bones[HeadBone] != null) bones[NeckBone] = bones[HeadBone].parent;
        string[] missing = KnockdownBones.Where((b, i) => bones[i] == null).Select(b => b.ToString()).ToArray();
        if (missing.Length > 0) throw new RowFailure("the avatar maps no " + string.Join(", ", missing));
        // As the server's AI does: the root follows the hip travel the driver hands over.
        rig.Driver.RootDisplacement += displacement => rig.Root.transform.position += displacement;
        return new KnockdownRig { Label = label, Rig = rig, Bones = bones, StartPosition = position };
    }

    // The AI's feed: stopped in Cornered, except the crawl's 0.72 m/s straight backward during the crawl step.
    static void CorneredFeed(Rig rig, int frame)
    {
        float time = frame / (float)FrameRate;
        if (time >= WhistleblowerAnimationDriver.CrawlStartTime(true) && time < WhistleblowerAnimationDriver.CrawlEndTime(true))
            rig.Move(CrawlFeedSpeed, Vector3.back, Mode.Cornered);
        else
            rig.Hold(Mode.Cornered);
    }

    // Running forward at RunDeathSpeed in Escape until the dead flag is set, then stopped.
    static void RunFeed(Rig rig, int frame)
    {
        if (rig.Dead) rig.Hold(Mode.Escape);
        else rig.Move(RunDeathSpeed, Vector3.forward, Mode.Escape);
    }

    // Every rig on one fixed game clock of FrameSeconds per frame, one player-loop frame per step (the editor ticks far
    // faster than the player loop, so a step waits for Time.frameCount to move). Step n feeds every rig and fires the
    // actions scheduled for n; the sample after that frame is `n + 1` frames after the first action. The frame after
    // step 0 lasts half a frame, so an action that starts at step 0 ends half a frame from any frame time (FrameTime);
    // ClockStretch settles the steps that start on a frame. A rig samples every SampleFrames from its SampleFrom to
    // its SampleTo, and reads its standing head height LeadFrames before the first action.
    static IEnumerator RunKnockdown(KnockdownRig[] rigs)
    {
        bool asyncShaders = ShaderUtil.allowAsyncCompilation;
        // A shader compiling asynchronously renders as a placeholder; the contact sheet needs the real Standard shader.
        ShaderUtil.allowAsyncCompilation = false;
        Time.captureDeltaTime = FrameSeconds;
        Stage();
        try
        {
            int last = rigs.Max(r => r.SampleTo);
            float r0 = Time.realtimeSinceStartup;
            for (int n = -WarmUpFrames; n < last; n++)
            {
                foreach (KnockdownRig kd in rigs)
                {
                    foreach (var (frame, action) in kd.Events)
                    {
                        if (frame != n) continue;
                        kd.Rig.Driver.ApplyAction(action);
                        if (action == Act.Death) kd.Rig.Dead = true;
                    }
                    kd.Feed(kd.Rig, n);
                }
                int playerFrame = Time.frameCount;
                if (n == 0) Time.captureDeltaTime = .5f * FrameSeconds;
                while (Time.frameCount == playerFrame)
                {
                    yield return null;
                    Watch(r0, 120f);
                }
                if (n == 0) Time.captureDeltaTime = FrameSeconds;
                int elapsed = n + 1;
                foreach (KnockdownRig kd in rigs)
                {
                    if (elapsed == -LeadFrames) kd.StandingHead = kd.Bones[HeadBone].position.y - kd.StartPosition.y;
                    if (elapsed < kd.SampleFrom || elapsed > kd.SampleTo) continue;
                    if (kd.WatchMixer) WatchActionMixer(kd, elapsed);
                    if (kd.WatchWrap) WatchHurtWrap(kd, elapsed);
                    if ((elapsed - kd.SampleFrom) % SampleFrames == 0) Sample(kd, elapsed);
                }
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            Time.captureFramerate = 0;
        }
    }

    // One frame of a WatchMixer rig: with the action layer above MixerFloor, the action mixer's summed input weight.
    static void WatchActionMixer(KnockdownRig kd, int frame)
    {
        var (root, inner) = ActionLayer(kd.Rig.Animator);
        if (root <= MixerFloor) return;
        kd.MixerFrames++;
        if (inner >= kd.LowestMixer) return;
        kd.LowestMixer = inner;
        kd.LowestMixerFrame = frame;
        kd.LowestMixerRoot = root;
    }

    // One frame of a WatchWrap rig. The looping Hurt clip samples its playable time modulo its length, so a fall in that
    // phase from one frame to the next is a wrap to its first frame; it counts while both frames show the slot's
    // effective weight above MixerFloor (a hit starting the slot from weight 0 plays it from its first frame, no wrap).
    static void WatchHurtWrap(KnockdownRig kd, int frame)
    {
        var (time, weight) = ActionSlot(kd.Rig.Animator, HurtSlot);
        float phase = Mathf.Repeat((float)time, HurtClip.length), shown = Mathf.Min(weight, kd.HurtWeight);
        if (weight > MixerFloor) kd.HurtFrames++;
        if (kd.WrapFrame < 0 && kd.HurtPhase >= 0f && phase < kd.HurtPhase && shown > MixerFloor)
        {
            kd.WrapFrame = frame;
            kd.WrapFrom = kd.HurtPhase;
            kd.WrapTo = phase;
            kd.WrapWeight = shown;
        }
        kd.HurtPhase = phase;
        kd.HurtWeight = weight;
    }

    static AnimationClip HurtClip => WhistleblowerVisualAssets.Clip(WhistleblowerAnimationDriver.ActionStateClip(HurtSlot));

    static string WrapNote(KnockdownRig kd) => kd.WrapFrame < 0
        ? "WRAP none (Hurt above " + F(MixerFloor, "0.00") + " in " + kd.HurtFrames + " frames)"
        : "WRAP Hurt clip phase " + F(kd.WrapFrom, "0.000") + " -> " + F(kd.WrapTo, "0.000") + " s at " + F((kd.WrapFrame - kd.Anchor) / (float)FrameRate, "0.000")
            + " s with effective weight " + F(kd.WrapWeight, "0.00");

    static void Sample(KnockdownRig kd, int frame)
    {
        Rig rig = kd.Rig;
        var sample = new KnockdownSample
        {
            Frame = frame, GameTime = Time.time, Action = rig.Driver.ActiveActionState, ActionWeight = ActionLayer(rig.Animator).Root,
            GetUpTime = ActionSlot(rig.Animator, GetUpSlot).Time,
            World = new Vector3[kd.Bones.Length], Local = new Vector3[kd.Bones.Length],
        };
        for (int i = 0; i < kd.Bones.Length; i++)
        {
            Vector3 position = kd.Bones[i].position;
            sample.World[i] = position - kd.StartPosition;
            sample.Local[i] = RootLocal(rig.Root.transform, position);
        }
        kd.Samples.Add(sample);
        if (kd.SheetFolder == null) return;

        // The attacker: 2 m in front of the start position at eye height, looking at the standing body's middle.
        float standing = kd.StandingHead;
        Vector3 eye = kd.StartPosition + new Vector3(0f, AttackerEyeHeight * standing, AttackerDistance);
        Vector3 look = kd.StartPosition + new Vector3(0f, AttackerLookHeight * standing, 0f);
        string path = Path.Combine(kd.SheetFolder, kd.SheetPrefix + "_" + (kd.Samples.Count - 1).ToString("000", CultureInfo.InvariantCulture) + "_"
            + Mathf.RoundToInt((frame - kd.Anchor) * 1000f / FrameRate).ToString(CultureInfo.InvariantCulture) + ".png");
        var (coverage, spread) = RenderCamera(eye, look, AttackerFieldOfView, SheetWidth, SheetHeight, path);
        kd.Sheet.Add((path, coverage, spread));
    }

    static void CheckSamples(KnockdownRig kd)
    {
        int expected = (kd.SampleTo - kd.SampleFrom) / SampleFrames + 1;
        if (kd.Samples.Count != expected) throw new RowFailure(kd.Label + " recorded " + kd.Samples.Count + " samples, expected " + expected);
    }

    static string SheetSummary(KnockdownRig kd, string folder, FrameRun run) =>
        kd.Sheet.Count + " PNGs in " + folder + " (body covers " + F(kd.Sheet.Min(s => s.Coverage) * 100f, "0.0") + "-" + F(kd.Sheet.Max(s => s.Coverage) * 100f, "0.0")
        + "% of the frame; " + run.Textured + "/" + run.Swapped + " swapped materials textured from _BaseColorMap)";

    static void SheetFailures(KnockdownRig kd, List<string> failures)
    {
        int missing = kd.Sheet.Count(s => !File.Exists(s.Path));
        if (kd.Sheet.Count != kd.Samples.Count || missing > 0)
            failures.Add("the contact sheet has " + kd.Sheet.Count + "/" + kd.Samples.Count + " frames, " + missing + " missing on disk");
    }

    static float Rel(KnockdownRig kd, KnockdownSample sample) => (sample.Frame - kd.Anchor) / (float)FrameRate;

    // The game time of a sample `frame` frames after the first action, from the first action (RunKnockdown).
    static float FrameTime(int frame) => (frame > 0 ? frame - .5f : frame) * FrameSeconds;

    // How far the game clock's progress between samples departs from the frame count.
    static float ClockDeviation(KnockdownRig kd)
    {
        KnockdownSample first = kd.Samples[0];
        float worst = 0f;
        foreach (KnockdownSample s in kd.Samples)
            worst = Mathf.Max(worst, Mathf.Abs(s.GameTime - first.GameTime - (FrameTime(s.Frame) - FrameTime(first.Frame))));
        return worst;
    }

    // The SPIKE limit for a transition whose twin does the same motion without it.
    static float TwinSpikeLimit(List<Finding> twinSpikes) => Mathf.Max(SpikeLimit, twinSpikes[0].Value + TwinSpikeMargin);

    static string StateSequence(KnockdownRig kd)
    {
        var parts = new List<string>();
        int previous = int.MinValue;
        foreach (KnockdownSample s in kd.Samples)
        {
            if (s.Action == previous) continue;
            previous = s.Action;
            parts.Add(ActionName(s.Action) + "@" + F(Rel(kd, s), "0.0"));
        }
        return string.Join(" ", parts);
    }

    // "<time> s <action state> w<root-mixer action weight>" of a finding's sample, then its value and part.
    static string Located(KnockdownRig kd, Finding finding)
    {
        KnockdownSample s = kd.Samples[finding.Index];
        return F(Rel(kd, s), "0.0") + " s " + ActionName(s.Action) + " w" + F(s.ActionWeight, "0.00");
    }

    static string Worst(KnockdownRig kd, List<Finding> ordered) =>
        string.Join(", ", ordered.Take(5).Select(f => Located(kd, f) + " " + F(f.Value) + " m" + (f.Note.Length > 0 ? " " + f.Note : "")));

    // Per interior sample, the largest distance of any bone from the midpoint of its two neighbouring samples; worst first.
    static List<Finding> Spikes(KnockdownRig kd)
    {
        var found = new List<Finding>();
        for (int k = 1; k + 1 < kd.Samples.Count; k++)
        {
            float worst = -1f;
            int bone = 0;
            for (int b = 0; b < kd.Bones.Length; b++)
            {
                float deviation = (kd.Samples[k].World[b] - (kd.Samples[k - 1].World[b] + kd.Samples[k + 1].World[b]) * .5f).magnitude;
                if (deviation <= worst) continue;
                worst = deviation;
                bone = b;
            }
            found.Add(new Finding(k, worst, KnockdownBones[bone].ToString()));
        }
        return found.OrderByDescending(f => f.Value).ToList();
    }

    // SPIKE of the GetUp clip alone at full weight, posed on a rig without the driver at the GetUp clip time of each of
    // `kd`'s samples in `window` and of their neighbours; worst first.
    static List<Finding> GetUpTwinSpikes(KnockdownRig kd, int[] window, FrameRun run)
    {
        KnockdownRig twin = KnockdownSetup("get-up twin", new Vector3(-3f, 0f, 0f), run);
        UnityEngine.Object.DestroyImmediate(twin.Rig.Driver);
        var found = new List<Finding>();
        AnimationClip clip = WhistleblowerVisualAssets.Clip(WhistleblowerAnimationDriver.ActionStateClip(GetUpSlot));
        using (var pose = new ManualPose(twin.Rig.Animator, clip, "WhistleblowerGetUpTwin"))
        {
            Vector3[] At(int k)
            {
                pose.At((float)kd.Samples[k].GetUpTime);
                return twin.Bones.Select(b => b.position - twin.StartPosition).ToArray();
            }

            foreach (int k in window)
            {
                Vector3[] before = At(k - 1), here = At(k), after = At(k + 1);
                float worst = -1f;
                int bone = 0;
                for (int b = 0; b < here.Length; b++)
                {
                    float deviation = (here[b] - (before[b] + after[b]) * .5f).magnitude;
                    if (deviation <= worst) continue;
                    worst = deviation;
                    bone = b;
                }
                found.Add(new Finding(k, worst, KnockdownBones[bone].ToString()));
            }
        }
        UnityEngine.Object.Destroy(twin.Rig.Root);
        return found.OrderByDescending(f => f.Value).ToList();
    }

    // Per sample from the first action to the end of the knockdown plus AfterKnockdownSeconds, the clearance between
    // the attacker's line of sight to the head (less its last HeadClearance) and what hides it: the torso, either thigh
    // or the floor. Negative is hidden. Smallest first.
    static List<Finding> HeadMargins(KnockdownRig kd)
    {
        float standing = kd.StandingHead;
        var eye = new Vector3(0f, AttackerEyeHeight * standing, AttackerDistance);
        var found = new List<Finding>();
        for (int k = 0; k < kd.Samples.Count; k++)
        {
            float time = Rel(kd, kd.Samples[k]);
            if (time < 0f || time > KnockdownSeconds + AfterKnockdownSeconds) continue;
            Vector3[] w = kd.Samples[k].World;
            Vector3 toHead = w[HeadBone] - eye;
            Vector3 end = eye + toHead * (Mathf.Max(0f, toHead.magnitude - HeadClearance) / toHead.magnitude);
            float torso = SegmentDistance(eye, end, w[HipsBone], w[NeckBone]) - TorsoRadius * standing;
            float thigh = Mathf.Min(SegmentDistance(eye, end, w[LeftUpperLeg], w[LeftLowerLeg]), SegmentDistance(eye, end, w[RightUpperLeg], w[RightLowerLeg])) - ThighRadius * standing;
            float floor = w[HeadBone].y - HeadFloor;
            float margin = Mathf.Min(torso, Mathf.Min(thigh, floor));
            found.Add(new Finding(k, margin, margin == torso ? "torso" : margin == thigh ? "thigh" : "floor"));
        }
        return found.OrderBy(f => f.Value).ToList();
    }

    // Per window of HoldWindowSeconds of samples inside the knockdown, the largest distance any bone strays from its
    // place in the window's first sample, in the root's frame; smallest first.
    static List<Finding> HoldWindows(KnockdownRig kd)
    {
        int span = Mathf.RoundToInt(HoldWindowSeconds * FrameRate / SampleFrames);
        var found = new List<Finding>();
        for (int i = 0; i + span < kd.Samples.Count; i++)
        {
            if (Rel(kd, kd.Samples[i]) < 0f || Rel(kd, kd.Samples[i + span]) > KnockdownSeconds + 1e-3f) continue;
            float moved = 0f;
            for (int m = i + 1; m <= i + span; m++)
                for (int b = 0; b < kd.Bones.Length; b++)
                    moved = Mathf.Max(moved, (kd.Samples[m].Local[b] - kd.Samples[i].Local[b]).magnitude);
            found.Add(new Finding(i, moved, "window"));
        }
        return found.OrderBy(f => f.Value).ToList();
    }

    // Per sample, the largest root-local gap of any bone between the two rigs; largest first.
    static List<Finding> TwinGaps(KnockdownRig a, KnockdownRig b)
    {
        var found = new List<Finding>();
        for (int k = 0; k < a.Samples.Count && k < b.Samples.Count; k++)
        {
            float worst = -1f;
            int bone = 0;
            for (int i = 0; i < a.Bones.Length; i++)
            {
                float gap = (a.Samples[k].Local[i] - b.Samples[k].Local[i]).magnitude;
                if (gap <= worst) continue;
                worst = gap;
                bone = i;
            }
            found.Add(new Finding(k, worst, KnockdownBones[bone].ToString()));
        }
        return found.OrderByDescending(f => f.Value).ToList();
    }

    // From the death sample on, the head's peak height above its height at that sample.
    static Finding Rise(KnockdownRig kd, int deathIndex)
    {
        float baseline = kd.Samples[deathIndex].World[HeadBone].y;
        var peak = new Finding(deathIndex, 0f, "");
        for (int k = deathIndex; k < kd.Samples.Count; k++)
        {
            float rise = kd.Samples[k].World[HeadBone].y - baseline;
            if (rise > peak.Value) peak = new Finding(k, rise, "");
        }
        return peak;
    }

    // The largest distance any bone strays, over the last ParkSeconds of samples, from its place at their start.
    static float Parked(KnockdownRig kd)
    {
        int first = kd.Samples.Count - 1 - Mathf.RoundToInt(ParkSeconds * FrameRate / SampleFrames);
        float moved = 0f;
        for (int m = first + 1; m < kd.Samples.Count; m++)
            for (int b = 0; b < kd.Bones.Length; b++)
                moved = Mathf.Max(moved, (kd.Samples[m].World[b] - kd.Samples[first].World[b]).magnitude);
        return moved;
    }

    // Closest distance between the segments p1-q1 and p2-q2.
    static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        const float epsilon = 1e-8f;
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = d1.sqrMagnitude, e = d2.sqrMagnitude, f = Vector3.Dot(d2, r), s, t;
        if (a <= epsilon && e <= epsilon) return r.magnitude;
        if (a <= epsilon)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= epsilon)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2), denominator = a * e - b * b;
                s = denominator > epsilon ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }
        return ((p1 + d1 * s) - (p2 + d2 * t)).magnitude;
    }
}
