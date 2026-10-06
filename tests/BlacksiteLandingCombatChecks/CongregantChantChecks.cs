using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// Focused -Check Chant. Runs the candidate's audio/lifecycle methods and real AudioSources in
// play mode, using the authored sidecar. Enemy AI and round setup are absent, and the imported
// OccludeAudio uses a runtime bridge with its vanilla lifecycle unchanged. Replicated actor/ceremony
// fields are supplied at their receive boundary. This is not connected-peer proof.
public static class CongregantChantChecks
{
    private const string Namespace = "Y4NGZCompany.Escalations.Congregation.";
    private static Type _occlusionType;

    private static OccludeAudio AddOcclusion(GameObject owner)
        => (OccludeAudio)owner.AddComponent(_occlusionType);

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
                instruction.operand = AccessTools.Method(typeof(CongregantChantChecks), nameof(AddOcclusion));
                replacements++;
            }
            yield return instruction;
        }
        if (replacements != 1)
            throw new Exception("The native OccludeAudio attachment boundary changed: " + replacements);
    }

    private static bool Skip() => false;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Congregant chant: " + message);
    }

    private static async Task WaitDsp(double target)
    {
        float deadline = Time.realtimeSinceStartup + 8f;
        while (AudioSettings.dspTime < target)
        {
            Check(Time.realtimeSinceStartup < deadline, "audio DSP did not advance; audio-disabled runs cannot pass this check");
            await Task.Yield();
        }
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static int SampleDistance(int a, int b, int length)
    {
        int distance = Math.Abs(a - b);
        return Math.Min(distance, length - distance);
    }

    private static void SamePhase(AudioSource first, AudioSource second, string transition)
    {
        Check(first != null && second != null && first.isPlaying && second.isPlaying, transition + ": both singers must be audible");
        for (int attempt = 0; attempt < 8; attempt++)
        {
            double before = AudioSettings.dspTime;
            int a = first.timeSamples, b = second.timeSamples;
            if (AudioSettings.dspTime != before) continue;
            Check(SampleDistance(a, b, first.clip.samples) <= 2,
                transition + ": newly eligible singer drifted from the already playing singer (" + a + "/" + b + ")");
            return;
        }
        throw new Exception("Could not read singers within one DSP buffer");
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".congregant-chant");
        Type actorType = assembly.GetType(Namespace + "CongregantAI", true);
        Type state = assembly.GetType(Namespace + "CongregationEscalationState", true);
        Type assets = assembly.GetType(Namespace + "CongregationPropsAssets", true);
        Type phase = assembly.GetType(Namespace + "CultistRitualPhase", true);
        Type role = assembly.GetType(Namespace + "CultistRole", true);
        var owned = new List<GameObject>();
        var oldRound = StartOfRound.Instance;
        var cache = (IDictionary)AccessTools.Field(assets, "Assets").GetValue(null);
        var savedCache = new Dictionary<object, object>();
        foreach (DictionaryEntry entry in cache) savedCache.Add(entry.Key, entry.Value);
        object savedBundle = AccessTools.Field(assets, "_bundle").GetValue(null);
        object savedAttempted = AccessTools.Field(assets, "_attempted").GetValue(null);
        object savedOptional = AccessTools.Field(assets, "_optionalReported").GetValue(null);
        AssetBundle bundle = null;
        bool oldPause = AudioListener.pause;
        float oldVolume = AudioListener.volume;

        object Get(Type type, string field, object instance = null) => AccessTools.Field(type, field).GetValue(instance);
        void Set(Type type, string field, object value, object instance = null) => AccessTools.Field(type, field).SetValue(instance, value);
        void Call(Type type, string method, object instance = null, params object[] arguments)
            => AccessTools.Method(type, method).Invoke(instance, arguments);
        GameObject Make(string name)
        {
            var obj = new GameObject(name);
            owned.Add(obj);
            return obj;
        }
        AudioSource Chant(EnemyAI actor) => (AudioSource)Get(actorType, "_chantSource", actor);
        void SetPhase(EnemyAI actor, string value, bool aggro = false)
        {
            Set(actorType, "_phase", Enum.Parse(phase, value), actor);
            Set(actorType, "_aggroed", aggro, actor);
            // This is the same local presentation path used after full-state and phase RPCs.
            Call(actorType, "ApplyAnimationState", actor, false);
        }
        EnemyAI Actor(string name, string cultistRole, ulong id)
        {
            var obj = Make(name);
            obj.transform.position = new Vector3(2f, 0f, 2f);
            var network = obj.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(network, id);
            var actor = (EnemyAI)obj.AddComponent(actorType);
            Set(actorType, "_role", Enum.Parse(role, cultistRole), actor);
            Set(actorType, "_ritualSpot", obj.transform.position, actor);
            SetPhase(actor, "Phase1Idle");
            return actor;
        }
        void Begin(double start)
        {
            Set(state, "_active", true);
            Set(state, "_complete", false);
            Set(state, "_ruined", false);
            Set(state, "_ceremonyStarted", true);
            Set(state, "_ceremonyStartServerTime", start);
            Set(state, "_phase", Enum.Parse(phase, "Phase3AllPray"));
            Set(state, "_ritualPoint", new Vector3(2f, 0f, 2f));
            Set(state, "_drumPosition", new Vector3(3f, 0f, 2f));
            Set(state, "_drumActive", true);
            Set(state, "_drumLoopStartServerTime", start + 11.6d);
            Set(state, "_tempoRampStartServerTime", -1d);
            Set(state, "_localBlowsHandled", false);
        }
        void Loops(double now) => Call(state, "UpdateCeremonyLoops", null, now);

        try
        {
            // Imported Assembly-CSharp components need the same runtime bridge as FixtureRound.
            // Replace only attachment; vanilla OccludeAudio.Start/Update and every AudioSource call run.
            _occlusionType = typeof(FixtureRound).Assembly.GetType("FixtureOccludeAudio", true);
            Check(typeof(OccludeAudio).IsAssignableFrom(_occlusionType), "occlusion bridge must inherit vanilla behavior");
            var bridge = new HarmonyMethod(typeof(CongregantChantChecks), nameof(BridgeOcclusion));
            harmony.Patch(AccessTools.Method(state, "CreateLocalDrum"), transpiler: bridge);
            harmony.Patch(AccessTools.Method(actorType, "ScheduleLocalChant"), transpiler: bridge);
            // Do not patch LateUpdate, phase presentation, registration or source scheduling.
            foreach (string method in new[] { "Start", "Update" })
                harmony.Patch(AccessTools.Method(actorType, method), prefix: new HarmonyMethod(typeof(CongregantChantChecks), nameof(Skip)));
            foreach (string method in new[] { "Awake", "Start", "Update", "OnEnable", "OnDisable", "OnDestroy" })
            {
                MethodInfo boundary = AccessTools.DeclaredMethod(typeof(StartOfRound), method);
                if (boundary != null)
                    harmony.Patch(boundary, prefix: new HarmonyMethod(typeof(CongregantChantChecks), nameof(Skip)));
            }
            var round = Make("ChantRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.inShipPhase = false;
            round.shipIsLeaving = false;
            round.shipHasLanded = true;
            round.audioListener = Make("ChantListener").AddComponent<AudioListener>();
            round.audioListener.transform.position = new Vector3(2f, 1f, 2f);
            AudioListener.pause = false;
            AudioListener.volume = 1f;
            await WaitDsp(AudioSettings.dspTime + 0.08d);

            string[] args = Environment.GetCommandLineArgs();
            int input = Array.IndexOf(args, "-congregationPropsBundlePath");
            Check(input >= 0 && input + 1 < args.Length, "pass -congregationPropsBundlePath with the authored ceremony audio");
            bundle = AssetBundle.LoadFromFile(args[input + 1]);
            Check(bundle != null, "authored ceremony sidecar must load");
            cache.Clear();
            Set(assets, "_bundle", bundle);
            Set(assets, "_attempted", true);
            AudioClip chant = (AudioClip)AccessTools.Property(assets, "TribalLoop").GetValue(null);
            Check(chant != null && chant.LoadAudioData(), "authored chant must load its sample data");
            while (chant.loadState == AudioDataLoadState.Loading) await NextFrame();
            Check(chant.loadState == AudioDataLoadState.Loaded, "authored chant data must finish loading");
            Type mixType = assembly.GetType(Namespace + "CongregationAudioMix", true);
            // #1336 the choir cap assumes TribalLoopPeak; measure the authored clip so a louder re-export fails here.
            var chantSamples = new float[chant.samples * chant.channels];
            Check(chant.GetData(chantSamples, 0), "authored chant GetData must return its decoded samples");
            float clipPeak = 0f;
            foreach (float sample in chantSamples) clipPeak = Mathf.Max(clipPeak, Mathf.Abs(sample));
            float tribalLoopPeak = (float)AccessTools.Field(mixType, "TribalLoopPeak").GetRawConstantValue();
            Check(clipPeak <= tribalLoopPeak + 0.002f,
                "chant clip peak stays within CongregationAudioMix.TribalLoopPeak, so the choir cap keeps the summed chant under full scale");

            Begin(1000d);
            // The smoke exercises ceremony audio, not fire rendering.
            Set(state, "_localFireObject", Make("ChantFireBoundary"));
            Call(state, "CreateLocalDrum");
            var drum = (AudioSource)Get(state, "_drumSource");
            var blows = (AudioSource)Get(state, "_blowsSource");
            Check(drum != null && drum.clip != null && blows != null && blows.clip != null, "drum and blows retain their authored clips");
            foreach (AudioSource source in ((GameObject)Get(state, "_localDrumObject")).GetComponents<AudioSource>())
                Check(source.clip != chant, "the drum must never emit the congregants' chant");
            var red = Actor("RedSinger", "Red", 84501);
            var black = Actor("BlackSinger", "Black", 84502);
            var white = Actor("WhiteSinger", "White", 84503);
            var drummer = Actor("AwaitingDrummer", "Black", 84504);
            Set(state, "_hasDrummer", true);
            Set(state, "_drummerNetworkObjectId", 84504UL);
            SetPhase(black, "Phase2RedPray");
            SetPhase(white, "Phase3AllPray");
            Check(!(bool)Get(actorType, "_isDrummer", drummer) && !(bool)Get(actorType, "_drumming", drummer),
                "drummer exclusion row must model a client awaiting the first drumming flag");
            Check(((IList)Get(state, "Cultists")).Count == 0, "client-side row must not rely on the server Cultists roster");

            Loops(1000d);
            Check(blows.isPlaying && Chant(red) == null, "blows start at ceremony entry, not the chant");
            double beforeEntry = AudioSettings.dspTime;
            Loops(1011.3d);
            AudioSource first = Chant(red), second = Chant(black), leader = Chant(white);
            Check(first != null && second != null && leader != null && Chant(drummer) == null,
                "red/black/white at the ritual sing, but the replicated drummer ID never sings");
            // Three singers (red/black/white) are under the choir cap, so each keeps 0.60.
            Check(first.transform.parent == red.transform && first.spatialBlend == 1f
                && first.rolloffMode == AudioRolloffMode.Custom && first.priority == 64
                && first.dopplerLevel == 0f && first.maxDistance == 100f
                && Mathf.Abs(first.volume - 0.60f) < 0.0001f && first.pitch == 1f
                && first.GetComponent<OccludeAudio>().useReverb,
                "actor-local emitter retains the requested spatial mix and vanilla occlusion");
            // #1336 D2 ranges: Unity evaluates the custom rolloff at distance / maxDistance.
            AnimationCurve chantCurve = first.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            AnimationCurve drumCurve = drum.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            AnimationCurve blowsCurve = blows.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            Check(blows.rolloffMode == AudioRolloffMode.Custom && blows.maxDistance == 500f
                && Mathf.Abs(blows.volume - 1f) < 0.0001f
                && blowsCurve.Evaluate(150f / 500f) >= 0.5f && blowsCurve.Evaluate(300f / 500f) >= 0.15f
                && drum.rolloffMode == AudioRolloffMode.Custom && drum.maxDistance == 250f
                && Mathf.Abs(drum.volume - 1f) < 0.0001f
                && drumCurve.Evaluate(80f / 250f) >= 0.5f && drumCurve.Evaluate(180f / 250f) >= 0.15f
                && chantCurve.Evaluate(30f / 100f) >= 0.4f,
                "horn, drum and chant carry their #1336 custom distance curves");
            Type profileType = assembly.GetType(Namespace + "CongregationAudioProfile", true);
            bool MatchesProfile(AnimationCurve curve, string profileName)
            {
                object profile = Get(mixType, profileName);
                float maxDistance = (float)AccessTools.Property(profileType, "MaxDistance").GetValue(profile);
                MethodInfo gainAt = AccessTools.Method(profileType, "GainAt");
                // 1.6 samples beyond maxDistance, where Unity holds the last key (the horn's floor).
                foreach (float x in new[] { 0f, 0.1f, 0.2f, 0.3f, 0.5f, 0.7f, 0.9f, 1f, 1.6f })
                    if (Mathf.Abs(curve.Evaluate(x) - (float)gainAt.Invoke(profile, new object[] { x * maxDistance })) >= 0.01f)
                        return false;
                return true;
            }
            Check(MatchesProfile(blowsCurve, "Horn") && MatchesProfile(drumCurve, "Drum") && MatchesProfile(chantCurve, "Chant"),
                "live ceremony curves match CongregationAudioMix profiles");
            var pending = Actor("ArrivingBeforeScheduledEntry", "Red", 84507);
            Loops(1011.35d);
            Check(Mathf.Abs(first.volume - 0.50f) < 0.0001f && Mathf.Abs(second.volume - 0.50f) < 0.0001f
                && Mathf.Abs(leader.volume - 0.50f) < 0.0001f && Mathf.Abs(Chant(pending).volume - 0.50f) < 0.0001f,
                "a fourth singer caps every chant source at 2.0 / 4 = 0.50");
            await WaitDsp(beforeEntry + 0.15d);
            Check(first.timeSamples == 0 && second.timeSamples == 0 && Chant(pending).timeSamples == 0,
                "chants, including an arrival after scheduling, must not enter before ceremonyStart + 11.6");
            await WaitDsp(beforeEntry + 0.55d);
            Check(first.timeSamples > 0 && drum.timeSamples > 0, "scheduled chant and drum actually advance native sample clocks");
            Check(first.GetComponent<AudioLowPassFilter>() != null && first.GetComponent<AudioReverbFilter>() != null
                && drum.GetComponent<AudioLowPassFilter>() != null && drum.GetComponent<AudioReverbFilter>() != null,
                "vanilla OccludeAudio.Start must create real low-pass and reverb filters on actor and drum");
            SamePhase(first, second, "initial idle/praying entry");
            SamePhase(first, leader, "white prayer entry");
            SamePhase(first, Chant(pending), "arrival while the first batch is scheduled ahead");
            pending.enabled = false;
            Check(Math.Abs(first.timeSamples / (double)chant.frequency - drum.timeSamples / (double)drum.clip.frequency) < 0.002d,
                "initial drum and singers must share their scheduled sample origin");
            Loops(1011.8d);
            Check(ReferenceEquals(first, Chant(red)) && red.GetComponentsInChildren<AudioSource>().Length == 1,
                "repeated state updates must not double or restart an actor's source");

            Set(state, "_phase", Enum.Parse(phase, "Stare"));
            SetPhase(red, "Stare");
            SetPhase(white, "Stare");
            Check(first.isPlaying && leader.isPlaying, "standing stare preserves chants including white");
            Set(state, "_phase", Enum.Parse(phase, "Aggro"));
            SetPhase(white, "Phase3AllPray");
            SetPhase(red, "Aggro", true);
            Check(!first.isPlaying && leader.isPlaying, "local aggro stops red immediately while white keeps its local ritual phase");
            SetPhase(red, "Traveling");
            Loops(1012d);
            Check(!first.isPlaying, "walking back does not resume early");
            SetPhase(red, "Phase3AllPray");
            // Simulate a large ServerTime correction: new singers must join the existing DSP grid,
            // not use a fresh server-time-plus-lead estimate that drifts from audible peers.
            Loops(1015d);
            await WaitDsp(AudioSettings.dspTime + 0.3d);
            SamePhase(first, leader, "return after corrected server clock");
            var late = Actor("LateActorReplica", "Red", 84505);
            Loops(1018d);
            await WaitDsp(AudioSettings.dspTime + 0.3d);
            SamePhase(Chant(late), leader, "late actor replica after corrected server clock");
            Set(state, "_tempoRampStartServerTime", 1000d);
            Loops(1020d);
            Check(drum.pitch > 1f && first.pitch == 1f && leader.pitch == 1f, "tempo ramp changes only the drum");

            SetPhase(red, "Fleeing");
            Check(!first.isPlaying, "flee phase stops immediately");
            SetPhase(black, "Phase4Demon");
            Check(!second.isPlaying, "replicated lift phase stops without a replicated execution lock");
            AudioSource dying = Chant(late);
            late.isEnemyDead = true;
            Call(actorType, "ApplyAnimationState", late, false);
            Check(Chant(late) == null && !dying.isPlaying, "local or replicated death stops and destroys its chant source immediately");
            Set(actorType, "_seraphimExecutionLocked", true, white);
            Call(actorType, "ApplyAnimationState", white, false);
            Check(!leader.isPlaying, "local execution lock stops the white singer before movement");
            Loops(1020.2d);
            Check(!first.isPlaying && !second.isPlaying && !leader.isPlaying && drum.isPlaying,
                "no eligible singers is silence, without stopping the drum");

            Set(actorType, "_seraphimExecutionLocked", false, white);
            SetPhase(white, "Phase3AllPray");
            Loops(1020.3d);
            await WaitDsp(AudioSettings.dspTime + 0.25d);
            Check(leader.isPlaying, "singing can resume after all sources were silent");
            white.enabled = false;
            Check(Chant(white) == null && !leader.isPlaying, "OnDisable stops and destroys the source");
            await NextFrame();
            white.enabled = true;
            Loops(1021d);
            await WaitDsp(AudioSettings.dspTime + 0.25d);
            leader = Chant(white);
            Check(leader != null && leader.isPlaying && white.GetComponentsInChildren<AudioSource>().Length == 1,
                "re-enabled actor registers once and resumes one source");
            Object.DestroyImmediate(white.gameObject);
            Check(leader == null, "OnDestroy removes the actor-owned audio");

            // Fresh peer: no existing source clock, ceremony already running. The offset at the
            // scheduled instant is (elapsed - 11.6 + lead), not sample zero or the raw receive time.
            Call(state, "ResetRunState", null, true);
            Call(state, "DestroyLocalDrum");
            Begin(2000d);
            var joiner = Actor("FreshPeerLateJoin", "White", 84506);
            Set(state, "_hasDrummer", false);
            Call(state, "CreateLocalDrum");
            Loops(2024d);
            AudioSource joined = Chant(joiner);
            int expected = (int)(Math.Round(12.5d * chant.frequency) % chant.samples);
            Check(joined != null && SampleDistance(joined.timeSamples, expected, chant.samples) <= 2,
                "fresh peer late join sets current timeSamples including the scheduled lead");
            await WaitDsp(AudioSettings.dspTime + 0.3d);
            Check(joined.isPlaying && joined.timeSamples != expected, "fresh peer late join plays from that offset");

            Set(state, "_ruined", true);
            Call(state, "UpdateLocalCeremonyAudio");
            Check(Chant(joiner) == null && !joined.isPlaying, "ruin stops and destroys every local singer");
            Loops(2025d);
            Check(Chant(joiner) == null, "stale actor ritual phase cannot restart a ruined ceremony");
            Set(state, "_ruined", false);
            Loops(2025d);
            await WaitDsp(AudioSettings.dspTime + 0.25d);
            joined = Chant(joiner);
            Check(joined != null && joined.isPlaying, "fixture resumes before round-end stop");
            round.shipIsLeaving = true;
            Call(state, "UpdateLocalCeremonyAudio");
            Loops(2026d);
            Check(Chant(joiner) == null && !joined.isPlaying, "ship leave suppresses stale active state and actor phase");
            Call(state, "ResetRunState", null, true);
            round.shipIsLeaving = false;
            Loops(2027d);
            Check(Chant(joiner) == null, "reset cannot restart audio from actors left standing for deferred teardown");
            Begin(3000d);
            Call(state, "DestroyLocalDrum");
            Call(state, "CreateLocalDrum");
            Loops(3024d);
            Check(Chant(joiner) != null && SampleDistance(Chant(joiner).timeSamples, expected, chant.samples) <= 2,
                "next round establishes a new offset rather than retaining the old DSP origin");
            Debug.Log("PASS Congregant chants: native initial/resume/latejoin DSP playback, peer-local eligibility, drummer exclusion, tempo isolation, disable/destroy, ruin/ship-leave/reset.");
        }
        finally
        {
            Call(state, "ResetRunState", null, false);
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            cache.Clear();
            foreach (var entry in savedCache) cache.Add(entry.Key, entry.Value);
            Set(assets, "_bundle", savedBundle);
            Set(assets, "_attempted", savedAttempted);
            Set(assets, "_optionalReported", savedOptional);
            if (bundle != null) bundle.Unload(true);
            AudioListener.pause = oldPause;
            AudioListener.volume = oldVolume;
            harmony.UnpatchSelf();
            _occlusionType = null;
        }
    }
}
