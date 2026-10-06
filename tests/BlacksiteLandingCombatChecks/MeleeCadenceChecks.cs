using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 S2.3. Attack recovery, blend-out and the impact cue, measured on the real equipment bundle.
//
// Everything here runs the compiled EngageBaton / TickBatonServer / UpdateEquipmentPresentation /
// TickBatonSweep against the actual bundled BlacksiteBatonRuntime controller, avatar and baton
// visual, bound to the actual contracts soldier prefab's skeleton. Animation, sweep and cue all read
// the one replicated server clock, which this fixture owns.
//
// Honest limits, all deliberate:
//  - The headless editor run is one synchronous frame, so the fixture clock is what GetServerTime
//    returns and the animator is stepped by hand at a fixed rate. Nothing else about the timebase
//    changes: production still derives every phase, animation start offset and sweep segment from
//    (serverTime - _baton.Value.Started).
//  - Network dispatch is the boundary. BatonImpactClientRpc is intercepted and its AUDIO half - the
//    weapon-side Impact() cue - is delivered by hand to the host effects component and to a second,
//    client-side peer effects component, because an unspawned NetworkBehaviour cannot send. The
//    #1219 F1 victim flash the same body plays is measured by BlacksiteHitContractChecks.
//  - Player damage application and combat eligibility are boundaries. Line of sight, the weapon
//    sweep, the occlusion casts and the contact geometry are not: they run against real colliders.
//  - Locomotion is absent on purpose. The contact is parked inside the attack gate so the melee
//    close-in never runs; MeleeApproachChecks owns approach, this owns the weapon's own timing.
//  - There is no squad table, so the contact's world-row velocity the baton engagement reads
//    (ContactRowVelocity) is the fixture's: zero for a parked contact, and in G2 what the contact
//    moved since the previous think.
public static class BlacksiteMeleeCadenceChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Think = .14f, BlendOut = .1f, Fps = 60f, Dt = 1f / Fps, Step = 1f / 120f;
    private static double clock;
    private static readonly List<GameObject> owned = new List<GameObject>();
    private static readonly List<string> failures = new List<string>();
    private static readonly List<string> headTrace = new List<string>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }

    // #929, #1262 P6: the baton draw/stow cues (embedded item_equip_ufx_4/_2) are presentation-driven off the replicated snapshot, not RPC-driven,
    // so "does a client peer hear it" is answered by running the identical presentation with
    // authority off. A toggled prefix, rather than a fixed `true`, is what lets Part F ask that.
    private static bool authorityResult = true;
    private static bool Authority(ref bool __result) { __result = authorityResult; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static Vector3 contactVelocity;
    private static bool RowVelocity(ref Vector3 __result) { __result = contactVelocity; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }

    private static int damageApplied;
    private static bool Damage() { damageApplied++; return false; }

    // Production turns every frame on Time.deltaTime. A headless run is one synchronous frame, so
    // the engine clock never advances; route the identical facing step through the fixture's own
    // fixed delta instead. Nothing about the rotation itself changes.
    private static bool Face(object __instance, Vector3 point, float degreesPerSecond)
    {
        AccessTools.Method(__instance.GetType(), "FaceCombatPointAtStep")
            .Invoke(__instance, new object[] { point, degreesPerSecond, Dt });
        return false;
    }

    // The ClientRpc's audio half, delivered by hand to every peer this fixture owns.
    private static readonly List<object> peers = new List<object>();
    private static int rpcSends;
    private static bool ImpactRpc()
    {
        rpcSends++;
        foreach (var effects in peers) AccessTools.Method(effects.GetType(), "Impact").Invoke(effects, null);
        return false;
    }

    private static readonly Dictionary<AudioSource, List<string>> played = new Dictionary<AudioSource, List<string>>();
    private static bool OneShot(AudioSource __instance, AudioClip clip)
    {
        if (!played.TryGetValue(__instance, out var list)) played[__instance] = list = new List<string>();
        list.Add(clip != null ? clip.name : "null");
        return false;
    }
    private static int CueCount(string name)
        => played.Sum(entry => entry.Value.Count(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)));
    private static int CueCount(AudioSource source, string name)
        => played.TryGetValue(source, out var list) ? list.Count(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)) : 0;
    private static void ClearCues() { foreach (var entry in played) entry.Value.Clear(); }

    // #929: one shape for every bundled baton cue clip. A 3D cue source needs mono; the bundle's
    // authored rate is 48 kHz; a cue that starts more than five milliseconds after the event reads
    // as late. The length band is the clip's own measured length plus or minus 0.05 s, so a
    // silently reverted or re-authored clip fails by name here rather than only being noticed live.
    private static string MeasureBundledCue(AssetBundle bundle, string name, float expectedLength, string tag, string why)
    {
        var clip = bundle.LoadAsset<AudioClip>(name);
        Check(clip != null, $"the equipment bundle carries a {name} clip");
        if (clip == null) return name + "=absent";
        clip.LoadAudioData();
        var samples = new float[clip.samples * clip.channels];
        clip.GetData(samples, 0);
        float threshold = Mathf.Pow(10f, -35f / 20f);
        int lead = 0;
        while (lead < samples.Length && Mathf.Abs(samples[lead]) < threshold) lead++;
        float leadSeconds = lead / (float)(clip.frequency * clip.channels);
        float peak = samples.Length > 0 ? samples.Max(Mathf.Abs) : 0f;
        Debug.Log($"{tag} name={clip.name} channels={clip.channels} frequency={clip.frequency} length={F(clip.length)} "
            + $"leadingSilence={F(leadSeconds)} peak={F(peak)} peakDbfs={F(peak > 0 ? 20d * Math.Log10(peak) : -999d)}");
        Check(leadSeconds <= .005f,
            $"the loaded {name} clip starts within five milliseconds of the cue: leadingSilence={F(leadSeconds)}s, length={F(clip.length)}s");
        Check(clip.channels == 1 && clip.frequency == 48000,
            $"the {name} clip is the mono 48 kHz a 3D cue source needs: channels={clip.channels}, frequency={clip.frequency}");
        Check(clip.length >= expectedLength - .05f && clip.length <= expectedLength + .05f,
            $"{why}: length={F(clip.length)}s, expected {F(expectedLength)}s +/- 0.050s");
        return $"{name} is {clip.channels}-channel {clip.frequency} Hz, {F(clip.length)}s long with {F(leadSeconds)}s of leading silence and a {F(peak > 0 ? 20d * Math.Log10(peak) : -999d)} dBFS peak";
    }

    // #991: the same shape as MeasureBundledCue, for the two supplied jump clips. A sidecar built
    // before #991 has neither, and the runtime then flies the scripted arc while the member plays a
    // walk cycle. That is a look defect rather than a crash, which is exactly why it has to fail
    // here by name instead of being noticed live.
    private static string MeasureBundledClip(AssetBundle bundle, string name, float expectedLength, string tag, string why)
    {
        var clip = bundle.LoadAsset<AnimationClip>(name);
        Check(clip != null, $"the equipment bundle carries a {name} animation clip (#991); a sidecar without it is stale");
        if (clip == null) return name + "=absent";
        Debug.Log($"{tag} name={clip.name} length={F(clip.length)} frameRate={F(clip.frameRate)} "
            + $"legacy={clip.legacy} looping={clip.isLooping}");
        Check(clip.length >= expectedLength - .05f && clip.length <= expectedLength + .05f,
            $"{why}: length={F(clip.length)}s, expected {F(expectedLength)}s +/- 0.050s");
        Check(!clip.isLooping, $"the {name} clip is not a loop: a jump is played once and handed back");
        return $"{name} is {F(clip.length)}s at {F(clip.frameRate)} fps, non-looping";
    }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) failures.Add(why); }
    // #874 S12 U4: the shared reproduction ledger this unit aggregates at the end of this fixture.
    private const string MeleeLaneUnit = "melee lane";
    private static string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    // Degrading reflection, so the unchanged tree reports a failed assertion about behaviour rather
    // than a missing-member exception. No authored recovery means "the clip end", which is the defect.
    private static MethodInfo readyAtMethod, durationMethod, activeFromMethod, activeUntilMethod;
    private static float ReadyAt(int swing) => readyAtMethod != null
        ? (float)readyAtMethod.Invoke(null, new object[] { swing })
        : (float)durationMethod.Invoke(null, new object[] { swing });
    private static float Duration(int swing) => (float)durationMethod.Invoke(null, new object[] { swing });
    private static float ActiveFrom(int swing) => (float)activeFromMethod.Invoke(null, new object[] { swing });
    private static float ActiveUntil(int swing) => (float)activeUntilMethod.Invoke(null, new object[] { swing });
    // #1219 F2.2: the one factor the attack clip plays at. Duration/ActiveFrom/ActiveUntil/ReadyAt
    // are wall seconds on the replicated swing clock; multiplied by this they are seconds on the
    // authored clip. A tree without the constant (the C baseline) plays attacks at 1.0, so the
    // same row still runs there and reports the unscaled timing rather than a missing member.
    private static float batonSpeed = 1f;
    private static float Raw(float wallSeconds) => wallSeconds * batonSpeed;

    // A pose is the sampled arm/torso chain plus the swept weapon head, in the visual root's frame.
    // The arm is walked up from the weapon hand rather than named, so the sampled chain is whatever
    // the shipped rig actually calls its forearm, upper arm and shoulder.
    private struct Pose { internal Vector3[] Points; internal Quaternion[] Rotations; internal Vector3 Head; }
    private static Pose Capture(Transform root, Transform[] bones, Transform batonHand)
    {
        var pose = new Pose { Points = new Vector3[bones.Length], Rotations = new Quaternion[bones.Length] };
        for (int i = 0; i < bones.Length; i++)
        {
            pose.Points[i] = root.InverseTransformPoint(bones[i].position);
            pose.Rotations[i] = Quaternion.Inverse(root.rotation) * bones[i].rotation;
        }
        pose.Head = root.InverseTransformPoint(batonHand.TransformPoint(new Vector3(0, .57f, 0)));
        return pose;
    }
    private static float HeadDistance(Pose a, Pose b) => Vector3.Distance(a.Head, b.Head);
    private static float JointDistance(Pose a, Pose b)
    { float worst = 0; for (int i = 0; i < a.Points.Length; i++) worst = Mathf.Max(worst, Vector3.Distance(a.Points[i], b.Points[i])); return worst; }
    private static float JointAngle(Pose a, Pose b)
    { float worst = 0; for (int i = 0; i < a.Rotations.Length; i++) worst = Mathf.Max(worst, Quaternion.Angle(a.Rotations[i], b.Rotations[i])); return worst; }

    private sealed class Encounter
    {
        internal double Acquisition = -1, TurnComplete = -1, DrawStart = -1, DrawEnd = -1, FirstContact = -1;
        internal readonly List<double> SwingStart = new List<double>();
        internal readonly List<double> ReadyBack = new List<double>();
        internal readonly List<double> Contacts = new List<double>();
        internal readonly List<string> Phases = new List<string>();
        internal int WindowFrames, BlendedInWindow, CuesBeforeWindow;
        // #1219 F2.2: one entry per accepted contact - the swing, its wall elapsed on the server
        // clock, the animator's own clip time on that frame and whether the attack state was the
        // one playing.
        internal readonly List<int> HitSwing = new List<int>();
        internal readonly List<double> HitElapsed = new List<double>();
        internal readonly List<float> HitClipTime = new List<float>();
        internal readonly List<bool> HitInState = new List<bool>();
        internal double Cadence = -1;
    }

    public static void Run(Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int c = Array.IndexOf(args, "-contractsBundlePath"), e = Array.IndexOf(args, "-equipmentBundlePath");
        if (c < 0 || e < 0) { Debug.LogWarning("UNRESOLVED melee cadence: pass contracts and equipment bundles"); return; }

        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .First(a => a.GetName().Name == "Y4NGZCompany" && a.GetType(Ns + "BlacksiteCombatPolicy", false) != null);
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var batonPolicy = assembly.GetType(Ns + "BlacksiteBatonPolicy", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var effectsType = assembly.GetType(Ns + "BlacksiteBatonEffects", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteBatonSnapshot", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteBatonPhase", true);
        readyAtMethod = AccessTools.Method(batonPolicy, "ReadyAt", new[] { typeof(int) });
        durationMethod = AccessTools.Method(batonPolicy, "Duration", new[] { typeof(int) });
        activeFromMethod = AccessTools.Method(batonPolicy, "ActiveFrom", new[] { typeof(int) });
        activeUntilMethod = AccessTools.Method(batonPolicy, "ActiveUntil", new[] { typeof(int) });
        var speedField = AccessTools.Field(batonPolicy, "BatonAnimatorSpeed");
        batonSpeed = speedField != null && speedField.IsLiteral ? Convert.ToSingle(speedField.GetRawConstantValue()) : 1f;
        Debug.Log($"S1219_BATONSPEED speed={F(batonSpeed)} source={(speedField != null ? "BlacksiteBatonPolicy.BatonAnimatorSpeed" : "absent-baseline-1.0")}");
        float drawSeconds = (float)AccessTools.Field(batonPolicy, "DrawSeconds").GetValue(null);
        float turnRate = (float)AccessTools.Field(batonPolicy, "TurnDegreesPerSecond").GetValue(null);
        float facingCone = (float)AccessTools.Field(policyType, "BatonFacingDegrees").GetValue(null);
        // #874 S2.1b: this fixture parks its contact rather than approaching, so it must park it
        // where the close-in would actually settle. Degrading reflection keeps the unchanged tree
        // reporting behaviour rather than a missing field.
        float Melee(string name, float fallback)
        { var field = AccessTools.Field(policyType, name); return field == null ? fallback : (float)field.GetValue(null); }
        float meleeStandOff = Melee("BatonStandOff", 1.15f);
        float meleeGate = Melee("BatonAttackRange", 1.8f);
        float meleeSettle = meleeStandOff + Melee("BatonApproachStop", .25f) + Melee("BatonSettleSlack", .2f);
        bool authored = readyAtMethod != null;

        var harmony = new Harmony(parent.Id + ".cadence");
        AssetBundle contracts = null, equipment = null;
        NavMeshData surface = null; NavMeshDataInstance mesh = default;
        bool ownsContracts = false, ownsEquipment = false;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        clock = 5000d;
        failures.Clear(); peers.Clear(); played.Clear(); owned.Clear();
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var m = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(True)));
            authorityResult = true;
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Authority)));
            harmony.Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            contactVelocity = Vector3.zero;
            harmony.Patch(AccessTools.Method(soldierType, "ContactRowVelocity"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(RowVelocity)));
            harmony.Patch(AccessTools.Method(soldierType, "ApplyAuthoritativePlayerDamage"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Damage)));
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            harmony.Patch(AccessTools.Method(navigatorType, "FaceCombatPoint"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Face)));
            harmony.Patch(AccessTools.Method(soldierType, "BatonImpactClientRpc"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(ImpactRpc)));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMeleeCadenceChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), "PlayOneShot", new[] { typeof(AudioClip) }),
                prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(OneShot)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteMeleeCadenceChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("CadenceRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("CadenceStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            // Real ground under both actors, and the navigation the agent is bound to.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(ground);
            ground.name = "CadenceGround"; ground.layer = 0;
            ground.transform.position = new Vector3(0, -.1f, 0); ground.transform.localScale = new Vector3(40, .2f, 40);
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            surface = NavMeshBuilder.BuildNavMeshData(settings,
                new List<NavMeshBuildSource> { new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(new Vector3(0, -.1f, 0), Quaternion.identity, Vector3.one),
                    size = new Vector3(40, .2f, 40), area = 0 } },
                new Bounds(Vector3.zero, new Vector3(60, 20, 60)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(surface);

            // Earlier fixtures may still hold these open; reuse rather than fail a second load.
            var openContracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
            var openEquipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime") != null);
            contracts = openContracts ?? AssetBundle.LoadFromFile(args[c + 1]);
            equipment = openEquipment ?? AssetBundle.LoadFromFile(args[e + 1]);
            ownsContracts = openContracts == null; ownsEquipment = openEquipment == null;
            Check(contracts != null && equipment != null, "the cadence fixture loads the actual contracts and equipment bundles");
            if (contracts == null || equipment == null) throw new Exception(string.Join(" | ", failures));
            // The production loader reads the bundle from beside its own assembly, which the fixture
            // copy is not. Hand it the very bundle under test so every Load goes through production.
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            ((System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();

            var prefab = contracts.LoadAsset<GameObject>("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
            Check(prefab != null, "the cadence fixture loads the actual soldier visual prefab");
            if (prefab == null) throw new Exception(string.Join(" | ", failures));

            // ---- The production actor. -------------------------------------------------------
            var go = new GameObject("CadenceRaider"); owned.Add(go); go.transform.position = Vector3.zero;
            var agent = go.AddComponent<NavMeshAgent>();
            var soldier = (EnemyAI)go.AddComponent(soldierType);
            soldier.agent = agent;
            Call(Prop(soldier, "Navigator"), "Bind", agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 8743UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 8743UL);
            Set(soldier, "_index", 0);
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
            var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
            Set(spawnState, "IsConfigured", true); Set(spawnState, "Equipment", (byte)1); Set(spawn, "m_InternalValue", spawnState);
            Check((bool)Prop(soldier, "UsesBaton"), "the cadence raider carries the baton");
            soldier.isOutside = true; soldier.isEnemyDead = false;
            agent.Warp(Vector3.zero);

            var visual = UnityEngine.Object.Instantiate(prefab); owned.Add(visual);
            visual.transform.SetParent(go.transform, false);
            foreach (var behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
            var animator = visual.GetComponentInChildren<Animator>(true);
            Check(animator != null, "the actual soldier prefab carries an animator");
            if (animator == null) throw new Exception(string.Join(" | ", failures));
            animator.enabled = true; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Set(soldier, "_rigBinding", go.AddComponent(rigType));
            Set(soldier, "_animator", animator);
            Set(soldier, "_initialized", true);

            var presentation = AccessTools.Method(soldierType, "UpdateEquipmentPresentation");
            var sweep = AccessTools.Method(soldierType, "TickBatonSweep");
            presentation.Invoke(soldier, null);
            var batonHand = (Transform)Get(soldier, "_batonHand");
            var batonModel = (GameObject)Get(soldier, "_batonModel");
            var hostEffects = Get(soldier, "_batonEffects");
            Check(batonHand != null && batonModel != null && hostEffects != null,
                "the production presentation built the actual baton sockets, model and effects from the bundle");
            if (batonHand == null || hostEffects == null) throw new Exception(string.Join(" | ", failures));
            peers.Add(hostEffects);
            // A second, client-side peer object with its own effects component: what a remote client
            // owns. One accepted contact must reach exactly one playback on each.
            var peerRoot = new GameObject("CadenceClientPeerBaton"); owned.Add(peerRoot);
            var peerEffects = peerRoot.AddComponent(effectsType);
            peers.Add(peerEffects);
            var hostCues = (AudioSource)Get(hostEffects, "_cues");
            var peerCues = (AudioSource)Get(peerEffects, "_cues");
            ClearCues();

            var controller = equipment.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime");
            Check(controller != null, "the actual baton runtime controller is in the bundle");
            Debug.Log("S23_SCALE hand=" + ((Transform)Get(soldier, "_batonHand")).position.ToString("F3")
                + " modelLossyScale=" + batonModel.transform.lossyScale.ToString("F3")
                + " headOffsetFromHand=" + F(Vector3.Distance(batonHand.position, batonModel.transform.TransformPoint(new Vector3(0, .57f, 0))))
                + " visualLossyScale=" + visual.transform.lossyScale.ToString("F3"));
            var inventory = equipment.GetAllAssetNames().Select(System.IO.Path.GetFileNameWithoutExtension).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Debug.Log("S23_INVENTORY count=" + inventory.Length + " " + string.Join(",", inventory));
            foreach (var required in new[] { "BlacksiteBatonRuntime", "BlacksiteBatonAvatar", "BlacksiteBaton_Visual", "BlacksiteBaton_Holster",
                "Impact", "Swing", "PowerOn", "PowerOff", "ElectricLoop", "Drop" })
                Check(inventory.Contains(required, StringComparer.OrdinalIgnoreCase),
                    "the rebuilt equipment bundle still carries " + required + " (" + inventory.Length + " assets)");
            Debug.Log("S23_CLIPS " + string.Join(", ", controller.animationClips.Select(x => x.name + "=" + F(x.length))));

            var everyBone = animator.GetComponentsInChildren<Transform>(true);
            var chain = new List<Transform>();
            var hand = everyBone.FirstOrDefault(t => t.name == "hand_R");
            for (var joint = hand; joint != null && chain.Count < 4; joint = joint.parent) chain.Add(joint);
            foreach (var name in new[] { "spine_001", "spine_002" })
            { var joint = everyBone.FirstOrDefault(t => t.name == name); if (joint != null && !chain.Contains(joint)) chain.Add(joint); }
            var bones = chain.ToArray();
            Debug.Log("S23_BONES " + string.Join("/", bones.Select(b => b.name)));
            Check(hand != null && bones.Length >= 5, "the cadence fixture resolves the weapon arm chain: " + string.Join("/", bones.Select(b => b.name)));
            if (hand == null || bones.Length < 5) throw new Exception(string.Join(" | ", failures));
            var root = animator.transform;

            // ---- Part A: where each attack clip may leave for its destination. ----------------
            animator.speed = 1f;
            Pose PoseAt(string state)
            { animator.Play(state, 0, 0); animator.Update(0f); return Capture(root, bones, batonHand); }
            List<Pose> Trace(string state, float seconds)
            {
                var list = new List<Pose>();
                animator.Play(state, 0, 0); animator.Update(0f);
                list.Add(Capture(root, bones, batonHand));
                for (float t = 0; t < seconds - 1e-4f; t += Step) { animator.Update(Step); list.Add(Capture(root, bones, batonHand)); }
                return list;
            }
            var readyFirst = PoseAt("BatonReady");
            var attackFirst = new Pose[3];
            for (int s = 0; s < 3; s++) attackFirst[s] = PoseAt("BatonAttack" + s);
            // The blend budget. A .15 s crossfade may move the weapon head no faster than 2.5 m/s,
            // every sampled joint no faster than 2 m/s - under this actor's own 3.6 m/s walk, so it
            // cannot read as a teleport - and no joint faster than the 300 deg/s the actor already
            // turns at. The follow-through being replaced runs at 5-10 m/s, so the blend is always
            // the slower motion of the two.
            const float BlendWindow = .15f, HeadBudget = 2.5f * BlendWindow, JointBudget = 2f * BlendWindow, AngleBudget = 300f * BlendWindow;
            var evidence = new string[3];
            var earliest = new float[3];
            var clipLengths = new float[3];
            for (int s = 0; s < 3; s++)
            {
                // #1219 F2.2: Part A samples the clip itself at animator speed 1, so every bound it
                // compares is taken onto the clip's own clock: the policy's wall seconds times the
                // attack playback factor. The blend is a fixed-time crossfade the attack state also
                // plays at that factor.
                float duration = Raw(Duration(s)), until = Raw(ActiveUntil(s)), floor = until + Raw(BlendOut);
                animator.Play("BatonAttack" + s, 0, 0); animator.Update(0f);
                var authoredClip = animator.GetCurrentAnimatorClipInfo(0);
                clipLengths[s] = authoredClip.Length > 0 && authoredClip[0].clip != null ? authoredClip[0].clip.length : -1f;
                var trace = Trace("BatonAttack" + s, duration);
                var table = new StringBuilder();
                float coherent = -1, atFloorHead = -1, atFloorJoint = -1, atFloorAngle = -1;
                var next = attackFirst[(s + 1) % 3];
                for (int i = 0; i < trace.Count; i++)
                {
                    float t = i * Step;
                    if (t < floor - 1e-4f) continue;
                    float h = HeadDistance(trace[i], readyFirst), j = JointDistance(trace[i], readyFirst), a = JointAngle(trace[i], readyFirst);
                    if (atFloorHead < 0) { atFloorHead = h; atFloorJoint = j; atFloorAngle = a; }
                    if (coherent < 0 && h <= HeadBudget && j <= JointBudget && a <= AngleBudget) coherent = t;
                    if (i % 6 == 0)
                        table.Append(F(t)).Append(":h=").Append(F(h)).Append(",j=").Append(F(j)).Append(",deg=").Append(F(a))
                             .Append(",nextH=").Append(F(HeadDistance(trace[i], next))).Append(' ');
                }
                earliest[s] = coherent;
                Debug.Log($"S23_POSE swing={s} speed={F(batonSpeed)} clip={F(clipLengths[s])} duration={F(duration)} activeUntil={F(until)} blendFloor={F(floor)} "
                    + $"atFloor(head={F(atFloorHead)},joint={F(atFloorJoint)},deg={F(atFloorAngle)}) "
                    + $"budget(head={F(HeadBudget)},joint={F(JointBudget)},deg={F(AngleBudget)}) "
                    + $"earliestCoherent={F(coherent)} authored={F(Raw(ReadyAt(s)))} savedFromClipEnd={F(duration - Raw(ReadyAt(s)))} (clip seconds)");
                Debug.Log($"S23_POSETABLE swing={s} {table}");
                evidence[s] = $"swing {s} leaves at {F(ReadyAt(s))}s wall = {F(Raw(ReadyAt(s)))}s of clip, the first 30 fps frame at or after the {F(coherent)}s the pose sample allows "
                    + $"(at the {F(floor)}s clip blend floor it is still {F(atFloorHead)} m and {F(atFloorAngle)} degrees from BatonReady)";
            }

            // ---- Part B: the production timeline, on the server clock. ------------------------
            // #1219 F1: on the Player layer, PlayerControllerB on the collider's own object - what the
            // shovel-mask hit resolver accepts - and outside the layer-0 sight mask, as in play.
            var playerRoot = new GameObject("CadenceContact"); owned.Add(playerRoot); playerRoot.layer = 3;
            var player = playerRoot.AddComponent<FixturePlayer>();
            var bodyCollider = playerRoot.AddComponent<CapsuleCollider>();
            bodyCollider.radius = .4f; bodyCollider.height = 2f; bodyCollider.center = Vector3.up;
            player.isInsideFactory = false;
            var combat = Activator.CreateInstance(combatType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { soldier }, null);
            Set(soldier, "_combatController", combat);
            var baton = Get(soldier, "_baton");

            Encounter Simulate(float bearingDegrees, float range, double seconds)
            {
                var record = new Encounter();
                Call(combat, "Reset");
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                agent.Warp(Vector3.zero);
                player.transform.position = Quaternion.Euler(0, bearingDegrees, 0) * Vector3.forward * range;
                var reset = Prop(baton, "Value");
                Set(reset, "Phase", Enum.Parse(phaseType, "Stowed")); Set(reset, "Swing", (byte)0);
                Set(reset, "Started", clock); Set(reset, "Sequence", (uint)0);
                Set(baton, "m_InternalValue", reset);
                Set(soldier, "_nextSwing", 0);
                Set(soldier, "_hasBatonHead", false);
                Set(soldier, "_batonAnimation", null);
                Set(soldier, "_presentedBatonSequence", (uint)0);
                Physics.SyncTransforms();
                damageApplied = 0; rpcSends = 0; ClearCues();
                double began = clock, nextThink = clock;
                string previousPhase = "Stowed"; uint previousSequence = 0; int cuesAtSwingStart = 0;
                headTrace.Clear();
                while (clock - began < seconds)
                {
                    clock += Dt;
                    if (clock >= nextThink)
                    {
                        nextThink = clock + Think;
                        Call(combat, "EngagePlayer", player);
                        string reason = Prop(soldier, "LastBatonReadiness").ToString();
                        if (record.Acquisition < 0 && reason != "NoTarget" && reason != "LostSight") record.Acquisition = clock - began;
                        if (record.TurnComplete < 0 && record.Acquisition >= 0 && reason != "Turning") record.TurnComplete = clock - began;
                    }
                    Call(combat, "TickServer", false);
                    presentation.Invoke(soldier, null);
                    animator.Update(Dt);
                    sweep.Invoke(soldier, null);

                    var snapshot = Prop(baton, "Value");
                    string phase = Get(snapshot, "Phase").ToString();
                    uint sequence = (uint)Get(snapshot, "Sequence");
                    int swing = (byte)Get(snapshot, "Swing");
                    double elapsed = clock - (double)Get(snapshot, "Started");
                    if (phase != previousPhase || sequence != previousSequence)
                    {
                        record.Phases.Add(F(clock - began) + "=" + phase + (phase == "Swing" ? swing.ToString() : string.Empty));
                        if (phase == "Drawing" && record.DrawStart < 0) record.DrawStart = clock - began;
                        if (phase == "Ready" && previousPhase == "Drawing" && record.DrawEnd < 0) record.DrawEnd = clock - began;
                        if (phase == "Swing") { record.SwingStart.Add(clock - began); cuesAtSwingStart = CueCount("Impact"); }
                        if (phase == "Ready" && previousPhase == "Swing") record.ReadyBack.Add(clock - began);
                        previousPhase = phase; previousSequence = sequence;
                    }
                    if (phase == "Swing")
                    {
                        if (headTrace.Count < 400 && elapsed >= ActiveFrom(swing) - .05 && elapsed <= ActiveUntil(swing) + .05)
                        {
                            Vector3 head = batonModel.transform.TransformPoint(new Vector3(0, .57f, 0));
                            headTrace.Add(F(elapsed) + ":" + head.ToString("F2") + ":gap=" + F(Vector3.Distance(head, bodyCollider.ClosestPoint(head))));
                        }
                        if (elapsed <= ActiveUntil(swing) + 1e-4)
                        {
                            record.WindowFrames++;
                            var info = animator.GetCurrentAnimatorClipInfo(0);
                            bool blending = animator.IsInTransition(0) || info.Length != 1 || info[0].weight < .999f;
                            if (blending && elapsed > BlendOut + .02f) record.BlendedInWindow++;
                        }
                        if (elapsed < ActiveFrom(swing) && CueCount("Impact") > cuesAtSwingStart) record.CuesBeforeWindow++;
                    }
                    while (rpcSends > record.Contacts.Count)
                    {
                        record.Contacts.Add(clock - began);
                        if (record.FirstContact < 0) record.FirstContact = clock - began;
                        // #1219 F2.2: where the ANIMATOR is on its clip on the frame the production
                        // sweep confirmed the contact, read off the animator itself rather than
                        // derived from the policy, so a playback factor the window does not follow
                        // shows up as a hit outside the authored strike frames.
                        var hitState = animator.GetCurrentAnimatorStateInfo(0);
                        var hitClips = animator.GetCurrentAnimatorClipInfo(0);
                        float hitLength = hitClips.Length > 0 && hitClips[0].clip != null ? hitClips[0].clip.length : -1f;
                        record.HitSwing.Add(swing);
                        record.HitElapsed.Add(elapsed);
                        record.HitClipTime.Add(hitLength > 0f ? Mathf.Min(hitState.normalizedTime, 1f) * hitLength : -1f);
                        record.HitInState.Add(phase == "Swing" && hitState.IsName("BatonAttack" + swing) && !animator.IsInTransition(0));
                    }
                }
                if (record.SwingStart.Count > 2)
                    record.Cadence = (record.SwingStart[record.SwingStart.Count - 1] - record.SwingStart[1]) / (record.SwingStart.Count - 2);
                return record;
            }

            // A contact already inside the gate, approached from four bearings: pure weapon timing.
            var turnLatency = new List<string>();
            foreach (float bearing in new[] { 0f, 45f, 90f, 180f })
            {
                var quick = Simulate(bearing, meleeStandOff, 2.0);
                float geometric = Mathf.Max(0, bearing - facingCone) / turnRate;
                turnLatency.Add($"{bearing:0}deg={F(quick.TurnComplete)}s(geometric {F(geometric)}s)");
                Check(quick.TurnComplete >= 0 && quick.TurnComplete <= geometric + Think + 2 * Dt + 1e-3,
                    $"a contact {bearing:0} degrees off the nose is turned onto within its own geometric turn plus one decision tick: measured={F(quick.TurnComplete)}s, geometric={F(geometric)}s");
            }
            // The authored arc's own reach, measured rather than assumed: the range the swept head
            // actually crosses a contact capsule at decides which range the cue contract is proved at.
            float mainRange = -1; var reach = new List<string>();
            foreach (float range in new[] { 1.0f, 1.3f, 1.6f, meleeStandOff, meleeSettle, meleeGate - .05f })
            {
                var probe = Simulate(0f, range, 5.0);
                reach.Add(F(range) + "m=" + probe.Contacts.Count + "hits/" + probe.SwingStart.Count + "swings");
                if (probe.Contacts.Count > 0 && (mainRange < 0 || Mathf.Abs(range - meleeStandOff) < 1e-4f)) mainRange = range;
            }
            Debug.Log("S23_REACH " + string.Join(" ", reach));
            Check(mainRange > 0, "the authored swing arc reaches a contact capsule somewhere inside the attack gate: " + string.Join(" ", reach));
            if (mainRange < 0) mainRange = meleeStandOff;
            var main = Simulate(0f, mainRange, 9.0);
            var windows = main.SwingStart.Select((t, i) => F(t + ActiveFrom(i % 3)) + "-" + F(t + ActiveUntil(i % 3))).ToList();
            Debug.Log($"S23_TIMELINE acquisition={F(main.Acquisition)} turnComplete={F(main.TurnComplete)} drawStart={F(main.DrawStart)} drawEnd={F(main.DrawEnd)} "
                + $"firstSwing={F(main.SwingStart.Count > 0 ? main.SwingStart[0] : -1)} stowedToFirstContact={F(main.FirstContact)} "
                + $"swings=[{string.Join(",", main.SwingStart.Select(F))}] windows=[{string.Join(",", windows)}] "
                + $"ready=[{string.Join(",", main.ReadyBack.Select(F))}] contacts=[{string.Join(",", main.Contacts.Select(F))}] "
                + $"recoveries=[{string.Join(",", main.ReadyBack.Select((t, i) => F(t - main.SwingStart[i])))}] "
                + $"sustainedInterval={F(main.Cadence)} damage={damageApplied} rpc={rpcSends} turnLatency=[{string.Join(",", turnLatency)}]");
            Debug.Log("S23_PHASES " + string.Join(" ", main.Phases));
            Debug.Log("S23_HEAD " + string.Join(" ", headTrace));
            Debug.Log($"S23_CUES rpc={rpcSends} hostImpact={CueCount(hostCues, "Impact")} peerImpact={CueCount(peerCues, "Impact")} "
                + $"swingCue={CueCount("Swing")} all={string.Join("/", played.SelectMany(x => x.Value).GroupBy(x => x).Select(g => g.Key + "x" + g.Count()))}");

            Check(rpcSends > 0, "the production sweep produced accepted contacts against the real contact capsule");
            Check(CueCount(hostCues, "Impact") == rpcSends,
                $"the impact cue plays exactly once on the host per accepted contact: rpc={rpcSends}, host={CueCount(hostCues, "Impact")}");
            Check(CueCount(peerCues, "Impact") == rpcSends,
                $"the impact cue plays exactly once on a client peer per accepted contact: rpc={rpcSends}, peer={CueCount(peerCues, "Impact")}");
            // #988 round 2: and from NO other emitter. The host and peer counts above are per
            // source, so a third source - the #988 B4 victim-side stun arc was written with one -
            // could double the cue without either of them moving. This counts Impact across every
            // AudioSource the fixture saw, which is the whole scene.
            Check(CueCount("Impact") == rpcSends * 2,
                $"the impact cue has exactly two emitters, the host baton and the peer baton, and no third: "
                + $"total={CueCount("Impact")}, expected={rpcSends * 2} (rpc={rpcSends}), "
                + $"sources={string.Join("/", played.Where(x => x.Value.Contains("Impact")).Select(x => (x.Key == null ? "destroyed" : x.Key.gameObject.name) + "x" + x.Value.Count(c => c == "Impact")))}");
            Check(main.CuesBeforeWindow == 0, $"no impact cue is played during a windup: {main.CuesBeforeWindow} frames");
            Check(damageApplied == rpcSends, $"one authoritative damage application per accepted contact: damage={damageApplied}, rpc={rpcSends}");
            Check(main.BlendedInWindow == 0,
                $"the attack clip stays in its strike pose with no blend running across the authored window: blended={main.BlendedInWindow} of {main.WindowFrames} frames");
            // #1219 F2.2: every confirmed hit, on the clip. The sweep accepts a contact on the frame
            // whose interpolated segment crosses [ActiveFrom, ActiveUntil], so the frame can lie up
            // to one server step past either edge; on the clip that step is Dt * speed.
            float hitSlack = Raw(Dt) + 1e-3f;
            for (int i = 0; i < main.HitSwing.Count; i++)
            {
                int s = main.HitSwing[i];
                float clipTime = main.HitClipTime[i], from = Raw(ActiveFrom(s)), until = Raw(ActiveUntil(s));
                double expectedClip = main.HitElapsed[i] * batonSpeed;
                Debug.Log($"S1219_BATONHIT hit={i} swing={s} speed={F(batonSpeed)} elapsed={F(main.HitElapsed[i])} clipTime={F(clipTime)} "
                    + $"expectedClip={F(expectedClip)} window=[{F(from)},{F(until)}] clipLength={F(clipLengths[s])} inAttackState={main.HitInState[i]}");
                Check(main.HitInState[i],
                    $"#1219 F2.2: hit {i} (swing {s}) lands while BatonAttack{s} is the settled state: elapsed={F(main.HitElapsed[i])}");
                Check(clipTime >= from - hitSlack && clipTime <= until + hitSlack,
                    $"#1219 F2.2: hit {i} (swing {s}) lands inside the authored strike frames on the clip at speed {F(batonSpeed)}: "
                    + $"clipTime={F(clipTime)}, window=[{F(from)},{F(until)}] +/- {F(hitSlack)}");
                Check(Math.Abs(clipTime - expectedClip) <= hitSlack + .02f,
                    $"#1219 F2.2: the animator plays the swing at the policy's factor, so clip time is server elapsed x {F(batonSpeed)}: "
                    + $"clipTime={F(clipTime)}, elapsed x speed={F(expectedClip)}");
            }
            Check(main.HitSwing.Count == rpcSends,
                $"#1219 F2.2: every accepted contact has its clip time recorded: recorded={main.HitSwing.Count}, rpc={rpcSends}");

            // ---- Part C: a swing that connects with nothing. ----------------------------------
            player.transform.position = new Vector3(0, 0, 60f); Physics.SyncTransforms();
            ClearCues(); rpcSends = 0;
            var missState = Prop(baton, "Value");
            Set(missState, "Phase", Enum.Parse(phaseType, "Swing")); Set(missState, "Swing", (byte)0);
            Set(missState, "Started", clock); Set(missState, "Sequence", (uint)9001);
            Set(baton, "m_InternalValue", missState);
            Set(soldier, "_hasBatonHead", false);
            for (float t = 0; t < Duration(0); t += Dt)
            { clock += Dt; presentation.Invoke(soldier, null); animator.Update(Dt); sweep.Invoke(soldier, null); }
            Debug.Log($"S23_MISS rpc={rpcSends} impactCues={CueCount("Impact")} swingCues={CueCount("Swing")}");
            Check(rpcSends == 0 && CueCount("Impact") == 0, "a swing that connects with nothing plays no impact cue");
            Check(CueCount("Swing") == 1, $"a swing still announces itself with its own windup cue exactly once: {CueCount("Swing")}");

            // ---- Part D: the shipped impact clip itself. ---------------------------------------
            // #929: the impact cue is Lawson's supplied "new hit sound blacksite.wav", downmixed to
            // mono, left at its authored 48 kHz and scaled to the -1.0 dBTP ceiling. Measured length
            // 0.850333 s (40816 frames), lead 0.104 ms. The band is that measurement plus or minus
            // 0.05 s, which still refuses both the 0.22 s placeholder and the 0.492 s S2.3 zap.
            string impactSummary = MeasureBundledCue(equipment, "Impact", .850333f, "S23_IMPACTCLIP",
                "the bundled impact cue is Lawson's supplied hit sound at its measured length");

            // ---- Part F: the embedded draw and stow cues (#1262 P6). --------------------------
            // Production no longer reads the bundle's Equip clip: the draw and stow play Rust & Blood
            // item_equip_ufx_4/_2, embedded in the DLL and decoded by ContractAssetLoader.LoadEmbeddedWav
            // like the footsteps. Load them the way production does and publish them where the
            // presentation reads them. Source lengths 0.857 s / 0.750 s (192 kHz stereo PCM), +/- 0.05 s.
            var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
            var loadEmbeddedWav = AccessTools.Method(loaderType, "LoadEmbeddedWav", new[] { typeof(string) });
            object savedEquipClip = AccessTools.PropertyGetter(loaderType, "BlacksiteBatonEquipClip").Invoke(null, null);
            object savedStowClip = AccessTools.PropertyGetter(loaderType, "BlacksiteBatonStowClip").Invoke(null, null);
            var embeddedClips = new List<AudioClip>();
            string MeasureEmbeddedCue(string fileName, string property, float expectedLength)
            {
                var clip = (AudioClip)loadEmbeddedWav.Invoke(null, new object[] { fileName });
                AccessTools.PropertySetter(loaderType, property).Invoke(null, new object[] { clip });
                Check(clip != null, $"the DLL embeds and decodes {fileName} (#1262 P6)");
                if (clip == null) return fileName + "=absent";
                embeddedClips.Add(clip);
                Debug.Log($"S1262_EMBEDCUE name={clip.name} length={F(clip.length)} frequency={clip.frequency} channels={clip.channels}");
                Check(clip.length > 0f, $"the embedded {clip.name} clip decodes to audio: length={F(clip.length)}s");
                Check(Mathf.Abs(clip.length - expectedLength) < .05f,
                    $"the embedded {clip.name} clip is the supplied file at its measured length: length={F(clip.length)}s, expected {F(expectedLength)}s +/- 0.050s");
                return $"{clip.name} is {clip.channels}-channel {clip.frequency} Hz, {F(clip.length)}s long";
            }
            string equipSummary = MeasureEmbeddedCue("item_equip_ufx_4.wav", "BlacksiteBatonEquipClip", .857f) + ", "
                + MeasureEmbeddedCue("item_equip_ufx_2.wav", "BlacksiteBatonStowClip", .75f);

            // ---- Part H: the two supplied jump clips (#991). ------------------------------------
            // Lengths measured off the FBX AnimationStack LocalStop before import: Unarmed Jump is
            // 2.33333 s (71 keys at 30 fps) and Unarmed Jump Running is 1.40000 s (43 keys). The
            // band is that measurement plus or minus 0.05 s, the same band the two cues use.
            string standingJumpSummary = MeasureBundledClip(equipment, "BS_Melee_Unarmed_Jump", 2.333333f,
                "S991_JUMPCLIP", "the bundled standing jump is Lawson's supplied Unarmed Jump at its measured length");
            string runningJumpSummary = MeasureBundledClip(equipment, "BS_Melee_Unarmed_Jump_Running", 1.4f,
                "S991_JUMPCLIP", "the bundled running jump is Lawson's supplied Unarmed Jump Running at its measured length");
            var jumpController = equipment.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime");
            var jumpStateHost = new GameObject("JumpStateProbe"); owned.Add(jumpStateHost);
            var jumpProbe = jumpStateHost.AddComponent<Animator>();
            jumpProbe.runtimeAnimatorController = jumpController; jumpProbe.Rebind();
            foreach (string state in new[] { "BatonJump", "BatonJumpRunning" })
                Check(jumpController != null && jumpProbe.HasState(0, Animator.StringToHash(state)),
                    $"the bundled baton controller carries the {state} state (#991)");

            // The cue itself. Drawing is announced by the same presented-sequence rule the swing uses,
            // so a draw must play item_equip_ufx_4 exactly once and re-presenting the same sequence must not
            // replay it. It is presentation-driven off the replicated snapshot, never RPC-driven, so
            // the identical presentation with authority off is what a client peer runs.
            void PresentDraw(uint sequence)
            {
                var drawState = Prop(baton, "Value");
                Set(drawState, "Phase", Enum.Parse(phaseType, "Drawing"));
                Set(drawState, "Started", clock); Set(drawState, "Sequence", sequence);
                Set(baton, "m_InternalValue", drawState);
                presentation.Invoke(soldier, null);
            }
            player.transform.position = new Vector3(0, 0, 60f); Physics.SyncTransforms();
            ClearCues();
            PresentDraw(9101);
            int equipAfterDraw = CueCount(hostCues, "item_equip_ufx_4");
            for (int i = 0; i < 8; i++) { clock += Dt; presentation.Invoke(soldier, null); }
            int equipAfterHold = CueCount(hostCues, "item_equip_ufx_4");
            Debug.Log($"S1262_EQUIPCUE hostDraw={equipAfterDraw} hostAfterHold={equipAfterHold} "
                + $"powerOn={CueCount(hostCues, "PowerOn")} all={string.Join("/", played.SelectMany(x => x.Value).GroupBy(x => x).Select(g => g.Key + "x" + g.Count()))}");
            Check(equipAfterDraw == 1,
                $"a draw plays the equip cue exactly once on the host: equip={equipAfterDraw}");
            Check(equipAfterHold == 1,
                $"re-presenting the same draw sequence does not replay the equip cue: equip={equipAfterHold}");

            // The same replicated draw, presented by a client peer: authority off, and the peer's own
            // effects component (so its own cue source) is what the presentation writes into.
            var savedEffects = Get(soldier, "_batonEffects");
            Set(soldier, "_batonEffects", peerEffects);
            authorityResult = false;
            ClearCues();
            clock += 1d;
            PresentDraw(9102);
            int equipOnPeer = CueCount(peerCues, "item_equip_ufx_4");
            authorityResult = true;
            Set(soldier, "_batonEffects", savedEffects);
            Debug.Log($"S1262_EQUIPPEER peerDraw={equipOnPeer} hostSource={CueCount(hostCues, "item_equip_ufx_4")}");
            Check(equipOnPeer == 1,
                $"the same replicated draw plays the equip cue exactly once on a client peer: equip={equipOnPeer}");

            // #1262 P6: the stow's cue, on the same presented-sequence rule as the draw.
            void PresentStow(uint sequence)
            {
                var stowState = Prop(baton, "Value");
                Set(stowState, "Phase", Enum.Parse(phaseType, "Stowing"));
                Set(stowState, "Started", clock); Set(stowState, "Sequence", sequence);
                Set(baton, "m_InternalValue", stowState);
                presentation.Invoke(soldier, null);
            }
            ClearCues();
            clock += 1d;
            PresentStow(9103);
            int stowAfterStow = CueCount(hostCues, "item_equip_ufx_2");
            for (int i = 0; i < 8; i++) { clock += Dt; presentation.Invoke(soldier, null); }
            int stowAfterHold = CueCount(hostCues, "item_equip_ufx_2");
            Debug.Log($"S1262_STOWCUE hostStow={stowAfterStow} hostAfterHold={stowAfterHold} "
                + $"all={string.Join("/", played.SelectMany(x => x.Value).GroupBy(x => x).Select(g => g.Key + "x" + g.Count()))}");
            Check(stowAfterStow == 1,
                $"a stow plays the stow cue exactly once on the host: stow={stowAfterStow}");
            Check(stowAfterHold == 1,
                $"re-presenting the same stow sequence does not replay the stow cue: stow={stowAfterHold}");
            // Leave the loader as this fixture found it; the decoded clips are this fixture's own.
            AccessTools.PropertySetter(loaderType, "BlacksiteBatonEquipClip").Invoke(null, new[] { savedEquipClip });
            AccessTools.PropertySetter(loaderType, "BlacksiteBatonStowClip").Invoke(null, new[] { savedStowClip });
            foreach (var clip in embeddedClips) UnityEngine.Object.DestroyImmediate(clip);

            // The cue sources themselves must be on the facility carry path, not bare speakers.
            foreach (var pair in new[] { Tuple.Create("host", hostEffects), Tuple.Create("peer", (object)peerEffects) })
            {
                var cueSource = (AudioSource)Get(pair.Item2, "_cues");
                var loopSource = (AudioSource)Get(pair.Item2, "_loop");
                var occlude = cueSource != null ? cueSource.GetComponent<OccludeAudio>() : null;
                Debug.Log($"S929_BATONROUTE peer={pair.Item1} cueRolloff={cueSource?.rolloffMode} cueMax={F(cueSource?.maxDistance ?? -1)} "
                    + $"cueVolume={F(cueSource?.volume ?? -1)} loopRolloff={loopSource?.rolloffMode} loopMax={F(loopSource?.maxDistance ?? -1)} "
                    + $"loopVolume={F(loopSource?.volume ?? -1)} occlude={(occlude != null)} reverb={(occlude != null && occlude.useReverb)}");
                Check(cueSource != null && cueSource.rolloffMode == AudioRolloffMode.Custom,
                    $"the {pair.Item1} baton cue source uses the facility carry rolloff, not Linear: {cueSource?.rolloffMode}");
                Check(cueSource != null && Mathf.Abs(cueSource.maxDistance - 15f) < .01f,
                    $"the {pair.Item1} baton cue source keeps its 15 m range: {F(cueSource?.maxDistance ?? -1)}");
                Check(loopSource != null && loopSource.rolloffMode == AudioRolloffMode.Custom,
                    $"the {pair.Item1} baton loop source uses the facility carry rolloff, not Linear: {loopSource?.rolloffMode}");
                Check(loopSource != null && Mathf.Abs(loopSource.maxDistance - 8f) < .01f,
                    $"the {pair.Item1} baton loop source keeps its 8 m range: {F(loopSource?.maxDistance ?? -1)}");
                // A headless editor refuses AddComponent on the patched Assembly-CSharp copy, so the
                // reverb send is asserted where the component exists and left to the live check
                // where it does not. Production is null-safe on exactly this.
                if (occlude != null)
                    Check(occlude.useReverb,
                        $"the {pair.Item1} baton cue source carries OccludeAudio with the facility reverb send");
            }

            // ---- Part E: the authored recovery contract. ---------------------------------------
            Check(authored, "the baton policy authors a recovery point per swing rather than waiting for the clip end");
            for (int s = 0; s < 3; s++)
            {
                Check(ReadyAt(s) >= ActiveUntil(s) + BlendOut - 1e-4f,
                    $"swing {s} recovery leaves room for the blend after its own hit window: readyAt={F(ReadyAt(s))}, activeUntil+blend={F(ActiveUntil(s) + BlendOut)}");
                Check(ReadyAt(s) <= Duration(s) + 1e-4f,
                    $"swing {s} recovery cannot outlast its own clip: readyAt={F(ReadyAt(s))}, duration={F(Duration(s))}");
                // #1219 F2.2: the scaled window, taken back onto the clip, is still the authored
                // 27-31/24-28/29-33 strike frames, and the scaled duration is the whole clip.
                Check(Mathf.Abs(Raw(ActiveFrom(s)) - (s == 0 ? 27 : s == 1 ? 24 : 29) / 30f) < 1e-4f
                    && Mathf.Abs(Raw(ActiveUntil(s)) - (s == 0 ? 31 : s == 1 ? 28 : 33) / 30f) < 1e-4f,
                    $"swing {s} keeps its authored 30 fps sweep window on the clip at speed {F(batonSpeed)}: "
                    + $"clip window=[{F(Raw(ActiveFrom(s)))},{F(Raw(ActiveUntil(s)))}]");
                Check(clipLengths[s] > 0f && Mathf.Abs(Raw(Duration(s)) - clipLengths[s]) <= 1f / 30f + 1e-3f,
                    $"swing {s} duration at speed {F(batonSpeed)} is the bundled clip's own length: duration x speed={F(Raw(Duration(s)))}, clip={F(clipLengths[s])}");
                Check(earliest[s] > 0 && Raw(ReadyAt(s)) >= earliest[s] - 1e-3f,
                    $"swing {s} never leaves before the sampled pose allows a coherent blend: readyAt={F(Raw(ReadyAt(s)))} clip s, earliest={F(earliest[s])}");
                Check(earliest[s] > 0 && Raw(ReadyAt(s)) <= earliest[s] + Raw(BlendOut),
                    $"swing {s} does not idle past the frame its own pose allows: readyAt={F(Raw(ReadyAt(s)))} clip s, earliest={F(earliest[s])}");
                Check(ReadyAt(s) < Duration(s) - 1e-3f,
                    $"swing {s} actually shortens the shipped full-clip recovery: readyAt={F(ReadyAt(s))}, clip={F(Duration(s))}");
            }
            for (int i = 0; i < main.ReadyBack.Count && i < main.SwingStart.Count; i++)
                Check(Mathf.Abs((float)(main.ReadyBack[i] - main.SwingStart[i]) - ReadyAt(i % 3)) <= Dt + 1e-3f,
                    $"swing {i % 3} crossfades out at its authored recovery point: measured={F(main.ReadyBack[i] - main.SwingStart[i])}, authored={F(ReadyAt(i % 3))}");
            for (int i = 1; i < main.SwingStart.Count; i++)
            {
                double gap = main.SwingStart[i] - main.SwingStart[i - 1], expected = ReadyAt((i - 1) % 3);
                Check(gap >= expected - Dt - 1e-3 && gap <= expected + Think + Dt + 1e-3,
                    $"attempt {i} follows its predecessor by that swing's authored recovery plus at most one think: gap={F(gap)}, authored={F(expected)}");
            }
            double expectedCadence = (ReadyAt(0) + ReadyAt(1) + ReadyAt(2)) / 3.0;
            Check(main.Cadence > 0 && Math.Abs(main.Cadence - expectedCadence) <= Think + Dt,
                $"the measured sustained attempt interval is the authored recovery plus decision latency: measured={F(main.Cadence)}s, authored mean={F(expectedCadence)}s");
            // The reviewed 1.2-1.5 second band is not reachable on these clips: at 1.5 seconds every
            // swing is still mid follow-through (swing 0 is 1.10 m and 168 degrees from BatonReady).
            // The bar this fixture holds is the one the animation actually permits.
            Check(main.Cadence > 0 && main.Cadence <= expectedCadence + Think + Dt,
                $"sustained melee attempts arrive at the fastest cadence the authored follow-throughs permit: measured={F(main.Cadence)}s, authored mean={F(expectedCadence)}s");

            // ---- Part G (#874 S12 U4): the lane hold and the commit. ---------------------------
            // Run 2 (run2-2026-09-10-deluge.log 56399) parked member 1 at range=10.66 with
            // reach=1.62-2.17, moveGoal=(0.00, 0.00, 0.00) and blocked=lane 180 held by a squadmate
            // for 10.38 s, and committed eight swings at ranges of 4.27 to 8.37 m that it then
            // aborted for prediction miss. Both are decided here against the production close-in.
            //
            // Assumes absent: nothing else patches BlacksiteSoldierAI's melee path in this editor.
            // The vanilla mods that patch GiantKiwiAI on the Cuckoo profile (ScandalsTweaks,
            // Buttery Fixes, LethalElements, ReXuvination, Spawn Cycle Fixes) are not loaded here
            // and touch no member of this fixture.
            float standOff = Melee("BatonStandOff", 1.72f);
            float laneSpacing = Melee("BatonLaneSpacingDegrees", 60f);
            float laneSeparation = (float)AccessTools.Method(policyType, "LaneSeparation").Invoke(null, new object[] { laneSpacing });
            var holdRangeField = AccessTools.Field(soldierType, "MeleeLaneHoldRange");
            float holdRange = holdRangeField != null ? (float)holdRangeField.GetValue(null) : standOff + laneSeparation;
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, holdRangeField != null,
                $"#874 S12 U4: the melee lane hold range is a named, derived constant: standOff={F(standOff)}, laneSeparation={F(laneSeparation)}, expected={F(standOff + laneSeparation)}");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, Mathf.Abs(holdRange - (standOff + laneSeparation)) < .0001f && holdRange > meleeGate && holdRange > meleeSettle,
                $"the lane hold range is the stand-off circle plus one lane separation and stays outside the gate: holdRange={F(holdRange)}, standOff={F(standOff)}, laneSeparation={F(laneSeparation)}, gate={F(meleeGate)}, settle={F(meleeSettle)}");

            var claims = (System.Collections.IDictionary)AccessTools.Field(soldierType, "BatonLaneClaims").GetValue(null);
            var peerRoots = new List<GameObject>();
            // Every lane on the contact's circle claimed by a squadmate: the run's condition, built
            // from real claims through the production IsBatonLaneTaken rather than a patched answer.
            void ClaimEveryLane(Vector3 contactPoint)
            {
                claims.Clear();
                Vector3 awayFromActor = Vector3.ProjectOnPlane(contactPoint - soldier.transform.position, Vector3.up).normalized;
                for (int lane = 0; lane < 6; lane++)
                {
                    Vector3 point = contactPoint + Quaternion.Euler(0, lane * laneSpacing, 0) * -awayFromActor * standOff;
                    var peerRoot = new GameObject("CadenceLanePeer" + lane); owned.Add(peerRoot); peerRoots.Add(peerRoot);
                    peerRoot.transform.position = point;
                    var peer = (EnemyAI)peerRoot.AddComponent(soldierType);
                    peer.isEnemyDead = false;
                    claims[peer] = point;
                }
                Physics.SyncTransforms();
            }

            string LaneDecision(float range, out Vector3 goal, out float goalToContact)
            {
                Call(combat, "Reset");
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                agent.Warp(Vector3.zero);
                player.transform.position = Vector3.forward * range;
                var ready = Prop(baton, "Value");
                Set(ready, "Phase", Enum.Parse(phaseType, "Ready")); Set(ready, "Started", clock);
                Set(baton, "m_InternalValue", ready);
                ClaimEveryLane(player.transform.position);
                Call(Prop(soldier, "Navigator"), "RequestImmediateDestinationRefresh");
                clock += Think;
                Call(combat, "EngagePlayer", player);
                goal = (Vector3)Prop(soldier, "BatonApproachGoal");
                bool hasGoal = (bool)Prop(soldier, "HasBatonApproachGoal");
                if (!hasGoal) goal = Vector3.zero;
                goalToContact = hasGoal ? Vector3.Distance(goal, player.transform.position) : -1f;
                return Prop(soldier, "LastBatonReadiness").ToString();
            }

            string farReason = LaneDecision(10.66f, out Vector3 farGoal, out float farGoalToContact);
            string farBlocked = (string)Prop(soldier, "BatonBlockedReason");
            Debug.Log($"S12U4_LANE far range=10.660 reason={farReason} moveGoal={farGoal.ToString("F2")} goalToContact={F(farGoalToContact)} "
                + $"holdRange={F(holdRange)} blocked={farBlocked} claims={claims.Count}");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, farReason == "Repositioning" && farGoalToContact > 0f,
                "a baton member with every lane claimed by a squadmate at 10.66 m must close on the lane's bearing, not hold it: "
                + $"reason={farReason}, moveGoal={farGoal.ToString("F2")}, range=10.660, reach={F(meleeStandOff)}-{F(meleeGate)}, blocked={farBlocked}");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, farGoalToContact < 0f || Mathf.Abs(farGoalToContact - holdRange) < 1.01f,
                $"the approach goal is the hold-off point on the lane's own bearing: goalToContact={F(farGoalToContact)}, holdRange={F(holdRange)}");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, farGoalToContact < 0f || farGoalToContact < 10.66f,
                $"the approach goal is closer to the contact than the member was: goalToContact={F(farGoalToContact)}, range=10.660");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, farGoal == Vector3.zero || (claims.Contains(soldier) && (Vector3)claims[soldier] == farGoal),
                "the closing member claims the point it is walking to, so the claim moves with it");

            // Inside the hold range the stance is still right: the member is among the lanes and one
            // lane-separation step from the one it is queueing for.
            string nearReason = LaneDecision(3f, out Vector3 nearGoal, out float nearGoalToContact);
            Debug.Log($"S12U4_LANE near range=3.000 reason={nearReason} moveGoal={nearGoal.ToString("F2")} goalToContact={F(nearGoalToContact)} holdRange={F(holdRange)}");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit, nearReason == "HoldingLane",
                $"inside the lane hold range a crowded ring is still waited out rather than walked around: reason={nearReason}, range=3.000, holdRange={F(holdRange)}");
            claims.Clear();
            for (int i = 0; i < peerRoots.Count; i++) if (peerRoots[i] != null) UnityEngine.Object.DestroyImmediate(peerRoots[i]);
            peerRoots.Clear();

            // G2: the commit. A contact closing at a player's own walk speed puts the PREDICTED
            // range inside the gate while the contact itself is still metres away; run 2 committed
            // eight such swings at 4.27 to 8.37 m and aborted every one at its hit window. Two
            // scripted encounters: the charge that must not be swung at, and the arrival that must.
            float connectOuter = (float)AccessTools.Method(policyType, "BatonConnectOuter").Invoke(null, new object[] { 0 });
            float connectInner = (float)AccessTools.Method(policyType, "BatonConnectInner").Invoke(null, new object[] { 0 });
            float abortMargin = Melee("SwingAbortMargin", .1f);

            // The first think at which the baton phase becomes Swing, and the range it was taken at.
            float Encounter(float from, float to, float speed, int settleThinks, out float predicted)
            {
                Call(combat, "Reset");
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                agent.Warp(Vector3.zero);
                var ready = Prop(baton, "Value");
                Set(ready, "Phase", Enum.Parse(phaseType, "Ready")); Set(ready, "Started", clock); Set(ready, "Swing", (byte)0);
                Set(baton, "m_InternalValue", ready);
                Set(soldier, "_nextSwing", 0);
                predicted = -1f;
                float range = from;
                Vector3 previousAt = Vector3.forward * range;
                for (int think = 0; think < 200; think++)
                {
                    player.transform.position = Vector3.forward * range;
                    contactVelocity = (player.transform.position - previousAt) / Think;
                    previousAt = player.transform.position;
                    Physics.SyncTransforms();
                    clock += Think;
                    Call(combat, "EngagePlayer", player);
                    if (Get(Prop(baton, "Value"), "Phase").ToString() == "Swing")
                    {
                        predicted = (float)Get(soldier, "_batonPredictedRange");
                        return (float)Get(soldier, "_batonRange");
                    }
                    if (range - speed * Think >= to) range -= speed * Think;
                    else if (settleThinks-- <= 0) break;
                    else range = to;
                }
                contactVelocity = Vector3.zero;
                return -1f;
            }

            float chargeCommit = Encounter(12f, 3f, 4.6f, 0, out float chargePredicted);
            Debug.Log($"S12U4_COMMIT charge commitRange={F(chargeCommit)} predictedRange={F(chargePredicted)} "
                + $"band=[{F(connectInner)}, {F(connectOuter)}] margin={F(abortMargin)} closingSpeed=4.600");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit,
                chargeCommit < 0f || chargeCommit <= connectOuter + abortMargin + .0005f,
                "a swing may only be committed at a range the weapon can connect over, whatever the prediction says: "
                + $"commitRange={F(chargeCommit)}, predictedRange={F(chargePredicted)}, band=[{F(connectInner)}, {F(connectOuter)}], margin={F(abortMargin)}, closingSpeed=4.600");

            // The same contact once it has arrived: the commit is unchanged and still happens.
            float arrivalCommit = Encounter(4f, 1.9f, 1.5f, 8, out float arrivalPredicted);
            Debug.Log($"S12U4_COMMIT arrival commitRange={F(arrivalCommit)} predictedRange={F(arrivalPredicted)} "
                + $"band=[{F(connectInner)}, {F(connectOuter)}] margin={F(abortMargin)} closingSpeed=1.500");
            BlacksiteCombatRecoveryChecks.Note(MeleeLaneUnit,
                arrivalCommit > 0f && arrivalCommit <= connectOuter + abortMargin + .0005f,
                "a contact that has actually arrived is still committed to exactly as before: "
                + $"commitRange={F(arrivalCommit)}, predictedRange={F(arrivalPredicted)}, band=[{F(connectInner)}, {F(connectOuter)}], gate={F(meleeStandOff)}-{F(meleeGate)}");

            if (failures.Count > 0) throw new Exception("S2.3 melee cadence: " + string.Join(" | ", failures));
            // #874 S12 U4: this unit is the last of its four fixtures to run, so it fails the run
            // with every case the shared ledger recorded, not only its own.
            BlacksiteCombatRecoveryChecks.Aggregate();
            Debug.Log("PASS built melee attack recovery on the actual equipment bundle: at attack playback speed " + F(batonSpeed) + " the three authored swings return to Ready at "
                + $"{F(ReadyAt(0))}/{F(ReadyAt(1))}/{F(ReadyAt(2))}s instead of their {F(Duration(0))}/{F(Duration(1))}/{F(Duration(2))}s clip ends "
                + $"({string.Join("; ", evidence)}), never before their own {F(ActiveUntil(0))}/{F(ActiveUntil(1))}/{F(ActiveUntil(2))}s hit window plus a {F(BlendOut)}s blend, "
                + $"with the 27-31/24-28/29-33 clip-frame sweep unchanged on the clip, {main.HitSwing.Count} confirmed hits each inside it by the animator's own clip time (S1219_BATONHIT), and no blend running across it; a contact already inside the gate is turned onto in "
                + $"{string.Join(", ", turnLatency)}, struck {F(main.FirstContact)}s after acquisition from a stowed weapon of which {F(drawSeconds)}s is the draw, "
                + $"and sustained attempts arrive every {F(main.Cadence)}s; the impact cue plays exactly once on the host and once on a client peer per accepted "
                + $"contact, never at windup and never on a miss; a draw plays the embedded equip cue exactly once on the host and once on a client peer "
                + $"and a stow the embedded stow cue exactly once (#1262 P6), "
                + $"both baton sources are on the facility carry path with the reverb send; and {impactSummary}, {equipSummary}; "
                + $"and (#991) {standingJumpSummary} and {runningJumpSummary}, both reachable as BatonJump and BatonJumpRunning states.");
        }
        finally
        {
            if (mesh.valid) mesh.Remove();
            if (surface != null) UnityEngine.Object.DestroyImmediate(surface);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            owned.Clear(); peers.Clear(); played.Clear();
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            var assets = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
            ((System.Collections.IDictionary)AccessTools.Field(assets, "Assets").GetValue(null)).Clear();
            AccessTools.Field(assets, "_bundle").SetValue(null, null);
            AccessTools.Field(assets, "_attempted").SetValue(null, false);
            harmony.UnpatchSelf();
            if (contracts != null && ownsContracts) contracts.Unload(false);
            if (equipment != null && ownsEquipment) equipment.Unload(false);
        }
    }
}
