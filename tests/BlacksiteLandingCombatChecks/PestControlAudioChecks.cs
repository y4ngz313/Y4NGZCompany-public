using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// #1702 S17, focused -Check PestControlAudio only. The candidate assembler, preview coroutines,
// sound rig and bundle loader run unchanged on real frames. Only AudioSource playback is recorded
// instead of rendered. Vanilla room occlusion is disabled because this listener-only fixture has
// no StartOfRound; this proves cue timing/placement, not perceived loudness or facility acoustics.
public static class PestControlAudioChecks
{
    private const string Namespace = "Y4NGZCompany.Contracts.PestControl.";
    private const float FrameSeconds = 1f / 60f;
    private const float TimingTolerance = 2f * FrameSeconds + 0.001f;
    private const float CarryMeters = 45f;
    private static readonly string[] Addresses =
    {
        "contracts/pestcontrol/pest_lever_clack_a.wav",
        "contracts/pestcontrol/pest_lever_clack_b.wav",
        "contracts/pestcontrol/pest_cage_slam.wav",
        "contracts/pestcontrol/pest_winch_run_loop.wav",
        "contracts/pestcontrol/pest_winch_stop.wav",
        "contracts/pestcontrol/pest_zap.wav"
    };
    private static readonly List<Cue> Cues = new List<Cue>();
    private static Transform _root;
    private static Type _occlusionType;

    private sealed class Cue
    {
        internal string Kind;
        internal AudioSource Source;
        internal AudioClip Clip;
        internal float Gain;
        internal float Volume;
        internal float Pitch;
        internal bool Loop;
        internal int Frame;
        internal float Time;
        internal Transform Parent;
        internal Vector3 World;
        internal Vector3 Local;
        internal Vector3 PartWorld;
    }

    private sealed class Signal
    {
        internal string Name;
        internal bool Down;
        internal int Frame;
        internal float Time;
        internal Vector3 FenceWorld;
        internal Vector3 FenceEmitterWorld;
        internal Vector3 FenceEmitterLocal;
    }

    private static OccludeAudio AddOcclusion(GameObject owner)
    {
        var occlusion = (OccludeAudio)owner.AddComponent(_occlusionType);
        // Vanilla Update dereferences StartOfRound at its periodic room check. Keep the real
        // profile/propagation driver, but do not run that unrelated game-scene dependency.
        occlusion.enabled = false;
        return occlusion;
    }

    private static IEnumerable<CodeInstruction> BridgeOcclusion(IEnumerable<CodeInstruction> input)
    {
        int replacements = 0;
        foreach (CodeInstruction instruction in input)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(GameObject)
                && method.Name == nameof(GameObject.AddComponent) && method.IsGenericMethod
                && method.GetGenericArguments()[0] == typeof(OccludeAudio))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(PestControlAudioChecks), nameof(AddOcclusion));
                replacements++;
            }
            yield return instruction;
        }
        Check(replacements == 1, "fixture", "native OccludeAudio attachment boundary changed: " + replacements);
    }

    private static bool OneShot(AudioSource __instance, AudioClip clip, float volumeScale)
        => Record("OneShot", __instance, clip, volumeScale);

    private static bool Play(AudioSource __instance) => Record("Play", __instance, __instance.clip, 1f);
    private static bool Stop(AudioSource __instance) => Record("Stop", __instance, __instance.clip, 1f);

    private static bool Record(string kind, AudioSource source, AudioClip clip, float gain)
    {
        if (_root == null || !source.transform.IsChildOf(_root)) return true;
        Transform part = source.transform.parent;
        var cue = new Cue
        {
            Kind = kind, Source = source, Clip = clip, Gain = gain, Volume = source.volume,
            Pitch = source.pitch, Loop = source.loop, Frame = Time.frameCount, Time = Time.time,
            Parent = part, World = source.transform.position, Local = source.transform.localPosition,
            PartWorld = part != null ? part.position : Vector3.zero
        };
        Cues.Add(cue);
        Debug.Log("PEST_AUDIO_CUE kind=" + kind + " source=" + source.name + " instance=" + source.GetInstanceID()
            + " clip=" + (clip != null ? clip.name : "null") + " volumeScale=" + F(gain)
            + " volume=" + F(cue.Volume) + " loop=" + cue.Loop + " pitch=" + F(cue.Pitch)
            + " frame=" + cue.Frame + " time=" + F(cue.Time) + " world=" + V(cue.World)
            + " local=" + V(cue.Local) + " parent=" + (part != null ? part.name : "null"));
        return false;
    }

    private static void Check(bool condition, string row, string message)
    {
        if (!condition) throw new Exception("FAIL PestControlAudio " + row + ": " + message);
    }

    private static void Pass(string row, string message) => Debug.Log("PASS PestControlAudio " + row + ": " + message);
    private static string F(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    private static string V(Vector3 value) => "(" + F(value.x) + "," + F(value.y) + "," + F(value.z) + ")";
    private static T Get<T>(object instance, string property)
        => (T)AccessTools.Property(instance.GetType(), property).GetValue(instance);
    private static object Call(object instance, string method, params object[] arguments)
        => AccessTools.Method(instance.GetType(), method).Invoke(instance, arguments);

    private static Action Subscribe(object instance, string name, Delegate handler)
    {
        EventInfo signal = instance.GetType().GetEvent(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (signal != null)
        {
            signal.GetAddMethod(true).Invoke(instance, new object[] { handler });
            return () => signal.GetRemoveMethod(true).Invoke(instance, new object[] { handler });
        }
        // Some preview callbacks remain fields when a non-controller caller assigns them.
        FieldInfo field = AccessTools.Field(instance.GetType(), name);
        Check(field != null, "fixture", "missing preview callback " + name);
        field.SetValue(instance, Delegate.Combine((Delegate)field.GetValue(instance), handler));
        return () => field.SetValue(instance, Delegate.Remove((Delegate)field.GetValue(instance), handler));
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static async Task Advance(float seconds)
    {
        float target = Time.time + seconds;
        float deadline = Time.realtimeSinceStartup + 60f;
        while (Time.time < target)
        {
            Check(Time.realtimeSinceStartup < deadline, "fixture", "play-mode clock did not advance");
            await NextFrame();
        }
    }

    private static Cue Only(int start, string kind, AudioSource source, string row)
    {
        Cue[] matching = Cues.Skip(start).Where(cue => cue.Kind == kind && cue.Source == source).ToArray();
        Check(matching.Length == 1, row, "expected one " + kind + " on " + source.name + ", got " + matching.Length);
        return matching[0];
    }

    private static Signal Only(List<Signal> signals, int start, string name, string row)
    {
        Signal[] matching = signals.Skip(start).Where(signal => signal.Name == name).ToArray();
        Check(matching.Length == 1, row, "expected one " + name + " event, got " + matching.Length);
        return matching[0];
    }

    private static void CheckLever(Cue cue, Signal contact, AudioSource source, Transform arm, AudioClip[] clips, string row)
    {
        Check(cue.Source == source && cue.Parent == arm && cue.Local.sqrMagnitude < 0.000001f,
            row, "lever cue must follow the moving arm pivot");
        Check(clips.Take(2).Contains(cue.Clip), row, "lever must use one of the two bundled masters, not a fallback");
        Check(cue.Frame == contact.Frame, row, "lever cue must occur on the contact event frame");
        Check(Mathf.Abs(cue.Gain - 0.56f) < 0.0001f && cue.Pitch >= 0.95f && cue.Pitch <= 1.05f,
            row, "lever gain/pitch must use the calibrated cue envelope");
    }

    private static void DumpSource(StringBuilder dump, string label, AudioSource source, Transform part)
    {
        AnimationCurve curve = source.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
        string prefix = "PEST_AUDIO_DUMP " + label;
        dump.AppendLine(prefix + " source=" + source.name + " spatialBlend=" + F(source.spatialBlend)
            + " minDistance=" + F(source.minDistance) + " maxDistance=" + F(source.maxDistance)
            + " rolloffMode=" + source.rolloffMode + " volume=" + F(source.volume)
            + " mixer=" + (source.outputAudioMixerGroup != null ? source.outputAudioMixerGroup.name : "null")
            + " priority=" + source.priority + " spread=" + F(source.spread)
            + " parent=" + (source.transform.parent != null ? source.transform.parent.name : "null")
            + " world=" + V(source.transform.position) + " local=" + V(source.transform.localPosition)
            + " partWorld=" + V(part.position));
        foreach (Keyframe key in curve.keys)
            dump.AppendLine(prefix + " key time=" + F(key.time) + " value=" + F(key.value)
                + " inTangent=" + F(key.inTangent) + " outTangent=" + F(key.outTangent));
        foreach (float distance in new[] { 0.5f, 1f, 2f, 3f, 5f, 10f, 20f, 45f })
            dump.AppendLine(prefix + " distanceMeters=" + F(distance) + " normalizedDistance=" + F(distance / source.maxDistance)
                + " curveGain=" + F(curve.Evaluate(distance / source.maxDistance)));
    }

    private static void CopyAudioBundle(Assembly assembly)
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, "-companyAssembly");
        Check(index >= 0 && index + 1 < arguments.Length, "fixture", "candidate -companyAssembly is required");
        const string fileName = "y4ngz-contracted-audio.bundle";
        string source = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(arguments[index + 1])), fileName);
        string destination = Path.Combine(Path.GetDirectoryName(assembly.Location), fileName);
        Check(File.Exists(source), "a", "build the candidate with its audio sidecar beside the DLL: " + source);
        // PrepareFixture rewrites the candidate DLL into its isolated fixture directory. The real
        // synchronous loader resolves beside that DLL, so carry the candidate sidecar with it.
        if (!string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) File.Copy(source, destination, true);
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".pest-control-audio");
        var subscriptions = new List<Action>();
        var signals = new List<Signal>();
        var owned = new GameObject("PestAudioFixture");
        float oldCaptureDelta = Time.captureDeltaTime;
        var oldRandom = UnityEngine.Random.state;
        GameObject[] oldListeners = Object.FindObjectsOfType<AudioListener>()
            .Select(listener => listener.gameObject).Distinct().ToArray();
        Cues.Clear();
        try
        {
            Check(StartOfRound.Instance == null, "fixture", "listener fallback requires no round singleton");
            // Unity can leave its default-scene camera alive when the runner adds its test scene.
            // Isolate the real FindObjectOfType fallback from that unrelated listener, then restore it.
            foreach (GameObject previousListener in oldListeners) previousListener.SetActive(false);
            Time.captureDeltaTime = FrameSeconds;
            await NextFrame();
            CopyAudioBundle(assembly);
            _occlusionType = typeof(FixtureRound).Assembly.GetType("FixtureOccludeAudio", true);
            Type spatial = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractSpatialAudio", true);
            harmony.Patch(AccessTools.Method(spatial, "ApplyCarryProfileCore"),
                transpiler: new HarmonyMethod(typeof(PestControlAudioChecks), nameof(BridgeOcclusion)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) }),
                prefix: new HarmonyMethod(typeof(PestControlAudioChecks), nameof(OneShot)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.Play), Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(PestControlAudioChecks), nameof(Play)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.Stop), Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(PestControlAudioChecks), nameof(Stop)));

            Type assembler = assembly.GetType(Namespace + "PestControlTrapAssembler", true);
            // The assembler places the lever at the pose it is given and solves none. This is the pose
            // the floorless fixture used to fall back to: local +Z, 2.75 m past the cage edge, at the
            // cage floor, so the listener below still stands on the lever's side.
            Vector3 trapCenter = new Vector3(13f, 2f, -9f);
            Vector3 leverPosition = trapCenter + Quaternion.Euler(0f, 37f, 0f) * Vector3.forward * (3f * 0.5f + 2.75f);
            var preview = (MonoBehaviour)AccessTools.Method(assembler, "Build").Invoke(null,
                new object[] { owned.transform, "PestAudioTrap", trapCenter, 37f, 3f, 4f, false, leverPosition, 37f });
            Check(preview != null, "fixture", "real noninteractive assembler must return a preview");
            _root = preview.transform;
            Transform fence = Get<Transform>(preview, "Fence");
            Transform arm = Get<Transform>(preview, "LeverArm");
            Check(fence != null && arm != null, "fixture", "assembler must expose real moving parts");
            float footprint = Get<float>(preview, "FootprintMeters");
            Check(Mathf.Abs(footprint - 3f) < 0.001f, "fixture", "assembler must retain its requested footprint");
            float half = footprint * 0.5f;
            Vector3 leverLocal = _root.InverseTransformPoint(Get<Vector3>(preview, "LeverPosition"));
            bool alongX = Mathf.Abs(leverLocal.x) > Mathf.Abs(leverLocal.z);
            float side = Mathf.Sign(alongX ? leverLocal.x : leverLocal.z);
            Vector3 outward = alongX ? Vector3.right * side : Vector3.forward * side;
            var listenerObject = new GameObject("PestAudioListener");
            listenerObject.transform.SetParent(owned.transform, false);
            var listener = listenerObject.AddComponent<AudioListener>();
            listener.transform.position = _root.TransformPoint(outward * (half + 2f) + Vector3.up * 1.6f);

            Type rigType = assembly.GetType(Namespace + "PestControlTrapSoundRig", true);
            object rig = AccessTools.Method(rigType, "Attach").Invoke(null, new object[] { preview, CarryMeters });
            AudioSource lever = Get<AudioSource>(rig, "LeverSource");
            AudioSource slam = Get<AudioSource>(rig, "FenceSource");
            AudioSource winch = Get<AudioSource>(rig, "WinchSource");
            AudioSource zap = Get<AudioSource>(rig, "ZapSource");
            Check(lever != null && slam != null && winch != null && zap != null, "a", "attach must synchronously create all emitters");
            Check(zap.name == "PestZapAudio" && zap.transform.parent == _root, "a", "zap emitter must be a child of the trap root");
            Type audio = assembly.GetType(Namespace + "PestControlTrapAudio", true);
            Type loader = assembly.GetType("Y4NGZCompany.Assets.CompressedContractAudio", true);
            var bundle = (AssetBundle)AccessTools.Property(loader, "Bundle").GetValue(null);
            Check(bundle != null, "a", "attach must synchronously preload the actual compressed-audio sidecar");
            AudioClip[] clips = Addresses.Select(address => bundle.LoadAsset<AudioClip>(address)).ToArray();
            for (int i = 0; i < clips.Length; i++)
                Check(clips[i] != null && clips[i].loadState == AudioDataLoadState.Loaded, "a", "missing/unloaded bundle address " + Addresses[i]);
            var leverClips = (IReadOnlyList<AudioClip>)AccessTools.Property(audio, "LeverClips").GetValue(null);
            Check(leverClips.Count == 2 && leverClips.Contains(clips[0]) && leverClips.Contains(clips[1]),
                "a", "lever cache must contain both exact bundle assets");
            Check((AudioClip)AccessTools.Property(audio, "SlamClip").GetValue(null) == clips[2]
                && (AudioClip)AccessTools.Property(audio, "WinchRunClip").GetValue(null) == clips[3]
                && (AudioClip)AccessTools.Property(audio, "WinchStopClip").GetValue(null) == clips[4]
                && (AudioClip)AccessTools.Property(audio, "ZapClip").GetValue(null) == clips[5],
                "a", "slam/run/stop/zap caches must be the exact bundle assets");
            Check(Cues.Count == 0, "a", "preloading/attachment must not play a cue");
            Pass("a", "all six addresses synchronously loaded from the candidate sidecar; cue identity is checked below");

            void Mark(string name, bool down = false)
            {
                signals.Add(new Signal
                {
                    Name = name, Down = down, Frame = Time.frameCount, Time = Time.time,
                    FenceWorld = fence.position, FenceEmitterWorld = slam.transform.position,
                    FenceEmitterLocal = slam.transform.localPosition
                });
                Debug.Log("PEST_AUDIO_EVENT name=" + name + " down=" + down + " frame=" + Time.frameCount + " time=" + F(Time.time));
            }
            subscriptions.Add(Subscribe(preview, "LeverContact", (Action<bool>)(down => Mark("LeverContact", down))));
            subscriptions.Add(Subscribe(preview, "FenceLanded", (Action)(() => Mark("FenceLanded"))));
            subscriptions.Add(Subscribe(preview, "FenceRaiseBegan", (Action)(() => Mark("FenceRaiseBegan"))));
            subscriptions.Add(Subscribe(preview, "FenceRaised", (Action)(() => Mark("FenceRaised"))));
            Type state = preview.GetType().GetNestedType("TrapMotionState", BindingFlags.Public | BindingFlags.NonPublic);
            void Snap(string value) => Call(preview, "SnapTo", Enum.Parse(state, value));
            Type originType = preview.GetType().GetNestedType("LeverThrowOrigin", BindingFlags.Public | BindingFlags.NonPublic);
            object localPrediction = Enum.Parse(originType, "LocalPrediction");
            object localEcho = Enum.Parse(originType, "LocalEcho");
            object remoteThrow = Enum.Parse(originType, "Remote");
            void Begin(bool down, float elapsed, object origin)
                => Call(preview, "BeginLeverVisual", down, elapsed, origin);
            void Move(string method, string row)
            {
                var arguments = new object[] { null };
                Check((bool)Call(preview, method, arguments), row, method + " refused: " + arguments[0]);
            }

            await NextFrame();
            await NextFrame();
            var beforeObject = new GameObject("PestAudioBefore");
            beforeObject.transform.SetParent(_root, false);
            AudioSource before = beforeObject.AddComponent<AudioSource>();
            before.playOnAwake = false;
            before.loop = false;
            AccessTools.Method(spatial, "ApplyFacilityCarryProfile").Invoke(null, new object[] { before, CarryMeters, 2f, 25f, 110 });
            var dump = new StringBuilder();
            DumpSource(dump, "BEFORE", before, _root);
            DumpSource(dump, "AFTER Lever", lever, arm);
            DumpSource(dump, "AFTER Fence", slam, fence);
            DumpSource(dump, "AFTER Winch", winch, _root);
            string dumpPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../pest-control-audio-dump.txt"));
            File.WriteAllText(dumpPath, dump.ToString());
            Debug.Log(dump.ToString());
            Debug.Log("PEST_AUDIO_DUMP file=" + dumpPath);
            Object.DestroyImmediate(beforeObject);

            int cueStart = Cues.Count, signalStart = signals.Count;
            float pressedAt = Time.time;
            int pressFrame = Time.frameCount;
            Begin(true, 0f, localPrediction);
            Check(Cues.Count == cueStart, "b", "lever must not clack on the interact press");
            await Advance(0.6f);
            Cue leverCue = Only(cueStart, "OneShot", lever, "b");
            Signal contact = Only(signals, signalStart, "LeverContact", "b");
            CheckLever(leverCue, contact, lever, arm, clips, "b");
            Check(contact.Down && contact.Frame > pressFrame && Mathf.Abs(contact.Time - pressedAt - 0.3335f) <= TimingTolerance,
                "b", "contact must occur 0.3335 seconds after press, within two 60 Hz frames");
            Pass("b", "one lever clack on the real contact frame, not the press frame");

            cueStart = Cues.Count; signalStart = signals.Count;
            Begin(true, 0f, localPrediction);
            await Advance(0.10f);
            float echoedAt = Time.time;
            Begin(true, 0.05f, localEcho);
            await Advance(0.6f);
            contact = Only(signals, signalStart, "LeverContact", "c-before");
            CheckLever(Only(cueStart, "OneShot", lever, "c-before"), contact, lever, arm, clips, "c-before");
            Check(Mathf.Abs(contact.Time - echoedAt - (0.3335f - 0.05f)) <= TimingTolerance,
                "c-before", "echo before contact must deliver the contact on the restarted throw's clock");
            Pass("c-before", "puller echo before contact produces one clack on the restarted throw's contact frame");

            cueStart = Cues.Count; signalStart = signals.Count;
            Begin(true, 0f, localPrediction);
            await Advance(0.45f);
            contact = Only(signals, signalStart, "LeverContact", "c-after");
            Begin(true, 0.20f, localEcho);
            await Advance(0.4f);
            CheckLever(Only(cueStart, "OneShot", lever, "c-after"),
                Only(signals, signalStart, "LeverContact", "c-after"), lever, arm, clips, "c-after");
            Pass("c-after", "puller echo after contact does not deliver the pull's contact twice");

            cueStart = Cues.Count; signalStart = signals.Count;
            Begin(true, 0f, localPrediction);
            await Advance(1.25f);
            CheckLever(Only(cueStart, "OneShot", lever, "c-delayed"),
                Only(signals, signalStart, "LeverContact", "c-delayed"), lever, arm, clips, "c-delayed");
            Begin(true, 0.05f, localEcho);
            await Advance(0.6f);
            CheckLever(Only(cueStart, "OneShot", lever, "c-delayed"),
                Only(signals, signalStart, "LeverContact", "c-delayed"), lever, arm, clips, "c-delayed");
            Pass("c-delayed", "a puller echo delayed 1.25 seconds still cannot replay the delivered contact");

            cueStart = Cues.Count; signalStart = signals.Count;
            Begin(true, 0f, localPrediction);
            await Advance(0.37f);
            contact = Only(signals, signalStart, "LeverContact", "c-new-pull");
            CheckLever(Only(cueStart, "OneShot", lever, "c-new-pull"), contact, lever, arm, clips, "c-new-pull");
            await Advance(Mathf.Max(0f, contact.Time + 0.2f - Time.time));
            float otherPressedAt = Time.time;
            int otherCueStart = Cues.Count, otherSignalStart = signals.Count;
            Begin(true, 0f, remoteThrow);
            await Advance(0.6f);
            Signal otherContact = Only(signals, otherSignalStart, "LeverContact", "c-new-pull");
            Check(contact.Down && otherContact.Down
                && Mathf.Abs(otherPressedAt - contact.Time - 0.2f) <= TimingTolerance
                && Mathf.Abs(otherContact.Time - otherPressedAt - 0.3335f) <= TimingTolerance,
                "c-new-pull", "a distinct same-direction pull 0.2 seconds after contact must get its own contact");
            CheckLever(Only(otherCueStart, "OneShot", lever, "c-new-pull"), otherContact, lever, arm, clips, "c-new-pull");
            Check(Cues.Skip(cueStart).Count(cue => cue.Kind == "OneShot" && cue.Source == lever) == 2,
                "c-new-pull", "two distinct same-direction pulls must produce two clacks");
            Pass("c-new-pull", "a nearby non-owner pull in the same direction gets a new contact and clack");

            cueStart = Cues.Count; signalStart = signals.Count;
            pressedAt = Time.time;
            Begin(true, 0f, localPrediction);
            await Advance(0.05f);
            Check(Cues.Count == cueStart && signals.Count == signalStart,
                "c-interleaved-pending", "the predicted pull must be interrupted before its contact");
            float remotePressedAt = Time.time;
            Begin(true, 0f, remoteThrow);
            await Advance(0.6f);
            Signal remoteContact = Only(signals, signalStart, "LeverContact", "c-interleaved-pending");
            CheckLever(Only(cueStart, "OneShot", lever, "c-interleaved-pending"),
                remoteContact, lever, arm, clips, "c-interleaved-pending");
            Check(remoteContact.Down && Mathf.Abs(remoteContact.Time - remotePressedAt - 0.3335f) <= TimingTolerance,
                "c-interleaved-pending", "the replacing remote throw must deliver its own contact");
            await Advance(Mathf.Max(0f, pressedAt + 1.5f - Time.time));
            int echoCueStart = Cues.Count, echoSignalStart = signals.Count;
            echoedAt = Time.time;
            Begin(true, 0.05f, localEcho);
            await Advance(0.6f);
            contact = Only(signals, echoSignalStart, "LeverContact", "c-interleaved-pending");
            CheckLever(Only(echoCueStart, "OneShot", lever, "c-interleaved-pending"),
                contact, lever, arm, clips, "c-interleaved-pending");
            Check(contact.Down && Mathf.Abs(echoedAt - pressedAt - 1.5f) <= TimingTolerance
                && Mathf.Abs(contact.Time - echoedAt - (0.3335f - 0.05f)) <= TimingTolerance,
                "c-interleaved-pending", "the delayed local echo must deliver the interrupted prediction's own contact");
            Check(Cues.Skip(cueStart).Count(cue => cue.Kind == "OneShot" && cue.Source == lever) == 2,
                "c-interleaved-pending", "remote contact must not consume the pending local contact");
            Pass("c-interleaved-pending", "remote replacement clacks once; the delayed echo then delivers the pending local pull's clack");

            cueStart = Cues.Count; signalStart = signals.Count;
            pressedAt = Time.time;
            Begin(true, 0f, localPrediction);
            await Advance(0.45f);
            contact = Only(signals, signalStart, "LeverContact", "c-interleaved-delivered");
            CheckLever(Only(cueStart, "OneShot", lever, "c-interleaved-delivered"),
                contact, lever, arm, clips, "c-interleaved-delivered");
            int remoteCueStart = Cues.Count, remoteSignalStart = signals.Count;
            remotePressedAt = Time.time;
            Begin(true, 0f, remoteThrow);
            await Advance(0.6f);
            remoteContact = Only(signals, remoteSignalStart, "LeverContact", "c-interleaved-delivered");
            CheckLever(Only(remoteCueStart, "OneShot", lever, "c-interleaved-delivered"),
                remoteContact, lever, arm, clips, "c-interleaved-delivered");
            Check(contact.Down && remoteContact.Down && Mathf.Abs(remoteContact.Time - remotePressedAt - 0.3335f) <= TimingTolerance,
                "c-interleaved-delivered", "a remote throw must get its own contact after a delivered local prediction");
            await Advance(Mathf.Max(0f, pressedAt + 1.5f - Time.time));
            echoCueStart = Cues.Count; echoSignalStart = signals.Count;
            Begin(true, 0.05f, localEcho);
            await Advance(0.6f);
            Check(Cues.Count == echoCueStart && signals.Count == echoSignalStart
                && Cues.Skip(cueStart).Count(cue => cue.Kind == "OneShot" && cue.Source == lever) == 2,
                "c-interleaved-delivered", "an intervening remote throw must not make a delivered local contact replay");
            Pass("c-interleaved-delivered", "local prediction and remote throw each clack once; the delayed local echo stays silent");

            cueStart = Cues.Count; signalStart = signals.Count;
            int catchupFrame = Time.frameCount;
            Begin(true, 0.4f, remoteThrow);
            CheckLever(Only(cueStart, "OneShot", lever, "c-catchup"),
                Only(signals, signalStart, "LeverContact", "c-catchup"), lever, arm, clips, "c-catchup");
            Check(signals[signalStart].Frame == catchupFrame, "c-catchup", "an in-progress throw already past contact must clack on its first frame");
            await Advance(0.2f);
            Only(cueStart, "OneShot", lever, "c-catchup");
            Pass("c-catchup", "elapsed contact-to-end catchup clacks once immediately");

            Snap("Rest");
            cueStart = Cues.Count; signalStart = signals.Count;
            Move("TryDrop", "d");
            await Advance(1f);
            Cue slamCue = Only(cueStart, "OneShot", slam, "d");
            Signal landed = Only(signals, signalStart, "FenceLanded", "d");
            Vector3 fenceEdge = outward * (half + 0.15f) + Vector3.up * 0.3f;
            Check(slamCue.Clip == clips[2] && slamCue.Frame == landed.Frame && slamCue.Parent == fence,
                "d", "bundled slam must play on the landing frame from the fence");
            Check(Vector3.Distance(slamCue.Local, fenceEdge) < 0.01f
                && Mathf.Abs(slamCue.World.y - slamCue.PartWorld.y - 0.3f) < 0.01f,
                "d", "landing emitter must sit 0.3m above the fence bottom on the listener-facing perimeter");
            Vector3 offset = slamCue.World - _root.position;
            Check(new Vector2(offset.x, offset.z).magnitude > 1f, "d", "slam must not originate at the platform centre");
            Check(Mathf.Abs(slamCue.Gain - 0.61f) < 0.0001f && slamCue.Pitch >= 0.97f && slamCue.Pitch <= 1.03f,
                "d", "slam must use its calibrated gain/pitch");
            Pass("d", "one bundled slam at FenceLanded, at the moving fence edge rather than floor centre");

            listener.transform.position = _root.TransformPoint(-outward * (half + 2f) + Vector3.up * 1.6f);
            await NextFrame();
            await NextFrame();
            Check(Vector3.Distance(slam.transform.localPosition, -outward * (half + 0.15f) + Vector3.up * 0.3f) < 0.01f,
                "e", "fence emitter must follow a listener crossing to the other side without a new cue");
            Transform[] heads = _root.GetComponentsInChildren<Transform>(true)
                .Where(part => part.name == "Winch0" || part.name == "Winch1" || part.name == "Winch2" || part.name == "Winch3").ToArray();
            Check(heads.Length == 4, "fixture", "real assembler must provide four winch heads");
            Vector3[] headPositions = heads.Select(part => _root.InverseTransformPoint(part.position)).ToArray();
            float winchHalf = headPositions.Average(point => Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.z)));
            float winchY = headPositions.Average(point => point.y);
            cueStart = Cues.Count; signalStart = signals.Count;
            float raisedAt = Time.time;
            Move("TryRaise", "e");
            await Advance(2.5f);
            Cue runCue = Only(cueStart, "Play", winch, "e");
            Cue stopCue = Only(cueStart, "OneShot", winch, "e");
            Signal began = Only(signals, signalStart, "FenceRaiseBegan", "e");
            Signal raised = Only(signals, signalStart, "FenceRaised", "e");
            Cue[] stops = Cues.Skip(cueStart).Where(cue => cue.Kind == "Stop" && cue.Source == winch).ToArray();
            Check(runCue.Clip == clips[3] && runCue.Loop && Mathf.Abs(runCue.Volume - 0.24f) < 0.0001f
                && runCue.Pitch >= 0.97f && runCue.Pitch <= 1.03f && runCue.Frame == began.Frame,
                "e", "bundled run must start looped at the calibrated volume on FenceRaiseBegan");
            Check(Mathf.Abs(began.Time - raisedAt - 0.3335f) <= TimingTolerance
                && Mathf.Abs(raised.Time - raisedAt - 2.3335f) <= TimingTolerance,
                "e", "raise audio must retain contact delay plus the existing two-second motion");
            Check(stops.Length == 2 && stops[0].Frame == began.Frame && stops[1].Frame == raised.Frame
                && Cues.IndexOf(stops[0]) < Cues.IndexOf(runCue) && Cues.IndexOf(stops[1]) < Cues.IndexOf(stopCue),
                "e", "winch must stop before run starts and before the finish clunk");
            Check(stopCue.Clip == clips[4] && stopCue.Frame == raised.Frame && !stopCue.Loop
                && Mathf.Abs(stopCue.Volume - 1f) < 0.0001f && Mathf.Abs(stopCue.Gain - 0.32f) < 0.0001f,
                "e", "one bundled stop clunk must play on FenceRaised after resetting loop/volume");
            Vector3 winchEdge = -outward * (winchHalf + 0.15f) + Vector3.up * winchY;
            Check(runCue.Parent == _root && Vector3.Distance(runCue.Local, winchEdge) < 0.01f
                && Vector3.Distance(stopCue.Local, winchEdge) < 0.01f,
                "e", "winch must sound at its heads' height and listener-facing perimeter");
            Check(Mathf.Abs(raised.FenceEmitterWorld.y - raised.FenceWorld.y - 0.3f) < 0.01f
                && Mathf.Abs(raised.FenceEmitterLocal.y - 0.3f) < 0.001f,
                "e", "raised fence emitter must travel back to rest height with its fence");
            Pass("e", "loop and stop clunk bracket the unchanged raise motion at winch-head height; fence emitter follows the lift");

            listener.transform.position = _root.position + Vector3.up * 1.6f;
            cueStart = Cues.Count; signalStart = signals.Count;
            Move("TryDrop", "d2");
            await Advance(1f);
            slamCue = Only(cueStart, "OneShot", slam, "d2");
            landed = Only(signals, signalStart, "FenceLanded", "d2");
            Vector3 centreSlam = _root.InverseTransformPoint(slamCue.World);
            Check(slamCue.Clip == clips[2] && slamCue.Parent == fence && slamCue.Frame == landed.Frame
                && Mathf.Abs(slamCue.World.y - slamCue.PartWorld.y - 0.3f) < 0.01f,
                "d2", "centre-listener slam must still play at fence height on the landing frame");
            Check(Mathf.Abs(Mathf.Max(Mathf.Abs(centreSlam.x), Mathf.Abs(centreSlam.z)) - half - 0.15f) <= 0.05f
                && Mathf.Min(Mathf.Abs(centreSlam.x), Mathf.Abs(centreSlam.z)) <= 0.05f,
                "d2", "a listener inside the cage must hear the slam from a fence side, never the platform centre");
            cueStart = Cues.Count; signalStart = signals.Count;
            Move("TryRaise", "d2");
            await Advance(2.5f);
            runCue = Only(cueStart, "Play", winch, "d2");
            began = Only(signals, signalStart, "FenceRaiseBegan", "d2");
            Vector3 centreWinch = _root.InverseTransformPoint(runCue.World);
            Check(runCue.Clip == clips[3] && runCue.Parent == _root && runCue.Frame == began.Frame && runCue.Loop
                && Mathf.Abs(centreWinch.y - winchY) < 0.01f,
                "d2", "centre-listener winch must run at the heads' height on FenceRaiseBegan");
            Check(Mathf.Abs(Mathf.Max(Mathf.Abs(centreWinch.x), Mathf.Abs(centreWinch.z)) - winchHalf - 0.15f) <= 0.05f
                && Mathf.Min(Mathf.Abs(centreWinch.x), Mathf.Abs(centreWinch.z)) <= 0.05f,
                "d2", "a listener inside the cage must hear the winch from a fence side, never the platform centre");
            Pass("d2", "centre listener hears both the landing and the running winch from a perimeter side at their part heights");

            cueStart = Cues.Count; signalStart = signals.Count;
            Snap("Dropped");
            await NextFrame();
            Snap("Rest");
            Begin(false, 0.6f, remoteThrow);
            await Advance(0.6f);
            Check(Cues.Count == cueStart && signals.Count == signalStart, "f-silent", "snap/finished catchup must not replay historical cues or callbacks");
            Pass("f-silent", "late-join snaps and a completed lever visual remain silent");

            Snap("Dropped");
            cueStart = Cues.Count; signalStart = signals.Count;
            Move("TryRaise", "f-interrupt");
            await Advance(0.5f);
            Only(cueStart, "Play", winch, "f-interrupt");
            Only(signals, signalStart, "FenceRaiseBegan", "f-interrupt");
            int interruptedAt = Cues.Count;
            Snap("Rest");
            await Advance(2.5f);
            Only(interruptedAt, "Stop", winch, "f-interrupt");
            Check(!Cues.Skip(interruptedAt).Any(cue => cue.Kind != "Stop")
                && !signals.Skip(signalStart).Any(signal => signal.Name == "FenceRaised"),
                "f-interrupt", "interrupted raise must stop its loop without a stop clunk or delayed completion");
            Pass("f-interrupt", "state interruption stops the active loop without a finish clunk, including after the old end time");

            // #1702 S7: the preview reports each zapped body's centre; the rig plays one zap per
            // frame from those bodies and the listener-following emitters never drag it off them.
            var zapStarted = (Action<Vector3>)AccessTools.Field(preview.GetType(), "ZapStarted").GetValue(preview);
            Check(zapStarted != null, "h", "attach must subscribe the rig to the preview's ZapStarted");
            Vector3 bodyA = _root.TransformPoint(new Vector3(0.4f, 0.9f, -0.3f));
            Vector3 bodyB = _root.TransformPoint(new Vector3(-0.6f, 0.7f, 0.5f));
            Vector3 bodies = (bodyA + bodyB) * 0.5f;
            cueStart = Cues.Count;
            int zapFrame = Time.frameCount;
            zapStarted(bodyA);
            zapStarted(bodyB);
            Cue zapCue = Only(cueStart, "OneShot", zap, "h");
            Check(zapCue.Clip == clips[5] && zapCue.Frame == zapFrame && zapCue.Parent == _root
                && Vector3.Distance(zapCue.World, bodyA) < 0.001f,
                "h", "bundled zap must play once, on the zap frame, from the first body");
            Check(Mathf.Abs(zapCue.Gain - 0.55f) < 0.0001f && zapCue.Pitch >= 0.95f && zapCue.Pitch <= 1.05f,
                "h", "zap must use its calibrated gain/pitch");
            Check(Vector3.Distance(zap.transform.position, bodies) < 0.001f,
                "h", "zaps starting on one frame must share one shot from the middle of their bodies");
            listener.transform.position = _root.TransformPoint(outward * (half + 2f) + Vector3.up * 1.6f);
            await Advance(1.4f);
            Check(Vector3.Distance(slam.transform.localPosition, outward * (half + 0.15f) + Vector3.up * 0.3f) < 0.01f,
                "h", "fence emitter must still follow the listener during the zap");
            Check(Vector3.Distance(zap.transform.position, bodies) < 0.001f,
                "h", "the zap emitter must stay on the bodies for its whole clip");
            Only(cueStart, "OneShot", zap, "h");
            Pass("h", "one bundled zap from the zapped bodies, held there while the perimeter emitters follow the listener");

            Check(Cues.All(cue => cue.Source.gameObject != _root.gameObject), "g", "no cue may originate on the trap root AudioSource");
            Check(Cues.All(cue => cue.Source == lever || cue.Source == slam || cue.Source == winch || cue.Source == zap),
                "g", "every cue must use its dedicated part emitter");
            Check(Cues.Where(cue => cue.Kind != "Stop").All(cue => clips.Contains(cue.Clip)),
                "g", "every played cue must use a bundled master, not a vanilla fallback");
            Pass("g", "all recorded playback uses the four part emitters and bundled masters; no root-origin cue");
        }
        finally
        {
            foreach (Action unsubscribe in subscriptions) unsubscribe();
            _root = null;
            Object.DestroyImmediate(owned);
            harmony.UnpatchSelf();
            Cues.Clear();
            _occlusionType = null;
            Time.captureDeltaTime = oldCaptureDelta;
            UnityEngine.Random.state = oldRandom;
            foreach (GameObject listener in oldListeners)
                if (listener != null) listener.SetActive(true);
        }
    }
}
