using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

// The DoorSaw group (-Check DoorSaw): the Stranger's door saw at a locked door that closes his only route, on the
// production BundyAIChainsaw, BundyDoorOpener and BundyDoorBreakaway with his real AI interval, on this class's
// harness (RunGroup). The steel door is the shipped door's build (BlacksitePathGateChecks.BuildLockedDoor: DoorLock,
// AnimatedObjectTrigger, InteractTrigger, NavMeshObstacle and the solid on the layer-9 Cube under the animated
// DoorMesh) at the shipped leaf's size, with a renderer on the leaf and an editor-built controller whose open clip
// turns the leaf 99.9 deg about its hinge edge with Door1Open's curve types (Euler angles on the animator's own
// transform, an enable curve on the lock object's BoxCollider); the sliding and double-leaf doors change only that
// clip or add the second trigger. The bunker door is the real Generic Interiors prefab. The four steel-door hinge rows,
// the knockdown and the rig capture bind Bundy's shipped controller (-bundyBundle) on an Animator under the Stranger as
// his creatureAnimator (no avatar, root motion or animation events); the other rows bind none. His door saw's timing is
// his own clip-length table (DoorSawSeconds) either way; the attack index he plays is read off PlayAttack, his blade's
// contact off SetSawContactServer and EndSawContact, and what a loose copy hits off its OnCollisionEnter. The host's
// sends are counted at BundyDoorBreakaway.Send and go nowhere (no NetworkManager); his
// ClientRpc door sounds reach his own PlayBundyAudioLocal, as the host's own client gets them, with stand-in clips in
// the three door pools, and his body counts as network-spawned inside PlayDoorSound alone; RoundManager.PlayAudibleNoise
// is counted and skipped; DoorLock's and OccludeAudio's lifecycles do not run (Awake reads a dungeon, Update a local
// player). Layer 12, the loose copy's, meets for the group exactly the layers the game's collision-matrix row gives it
// (0, 1, 2, 4, 5, 7, 8, 9, 11, 12, 20, 31), so only the copy's own exclusions keep it off InteractableObject (9) and
// PlayerRagdoll (20). AnimatedObjectTrigger.PlayAudio, which the harness skips, is counted per trigger, and the copy
// build of the one client door the peers row names throws from a fixture prefix on BundyDoorLeafCopy.Init.
public static partial class BlacksiteModdedDoorChecks
{
    // The shipped steel leaf: hinge edge to latch edge, sill to top, face to face; its NavMeshObstacle (thickness,
    // height, width across the frame); Door1Open's turn and length, and the sliding door's slide.
    private const float SteelWidth = 1.51f, SteelHeight = 3.10f, SteelThickness = .20f;
    private static readonly Vector3 SteelObstacle = new Vector3(1.06f, 3.40f, 2.22f);
    private const float SteelOpenDegrees = 99.9f, SteelOpenSeconds = .417f, SlideMetres = 1.6f;
    // The hinge saw as designed: the kick after the saw's start, the stand point (off the leaf face, in from the hinge
    // line), how close to it he starts, and the retry wait after a run that ended before its kick.
    private const float KickSeconds = 4.20f, StandOffMetres = 1.90f, StandInsetMetres = .15f, StartToleranceMetres = .15f, RetryWaitSeconds = 5.5f;
    // How exactly he stands and faces once the saw has started (he is aligned onto the stand point at its start).
    private const float AlignedMetres = .05f, AlignedDegrees = 2f;
    // The copy rests within the rest cap after the kick, lying on the floor with its centre this far past the doorway.
    private const float RestCapSeconds = 8f, PastDoorwayMetres = 1f, LyingMetres = .5f;
    // A row's ceiling in simulated seconds (his 0.98 m/s walk to the stand, the kick, the copy's flight and rest), and
    // how long the first row watches the open doorway after the copy rests.
    private const float SawRowSeconds = 45f, SteadySeconds = 30f;
    // The interrupt rows: how far into the saw, before the kick, and after the kick.
    private const float BeforeKickSeconds = 2f, AfterKickSeconds = .1f;
    private const int SwingSawIndex = 3, HingeSawIndex = 4;
    private const int DoorKickCue = 31, DoorBreakawayCue = 32, DoorLandCue = 33;
    private const int CopyLayer = 12;
    // The ship radar's layer (MapRadar), where a door's map icon under its leaf is drawn.
    private const int MapRadarLayer = 14;
    // The game's collision-matrix row for layer 12 (PhysicsObject), from its DynamicsManager: the layers a body there meets.
    private static readonly int[] CopyLayerRow = { 0, 1, 2, 4, 5, 7, 8, 9, 11, 12, 20, 31 };
    // The hinge saw's state in Bundy's controller and its blade on the hinges after the saw's start; his saw contact's
    // source while the opener holds the blade (SawContactSource.External) and his large stagger's type.
    private static readonly int HingeJamState = Animator.StringToHash("Atk_DoorSaw_HingeJam");
    private const float ContactStartSeconds = .50f, ContactEndSeconds = 3.67f;
    private const int ExternalContact = 4, StaggerLargeType = 2;
    // The game's player, interactable-object, enemy and ragdoll layers, where the bodies in the copy's path stand;
    // vanilla's door rays: the player's interact ray (PlayerControllerB.interactableObjectsMask over grabDistance) and
    // the key's and lockpicker's.
    private const int PlayerLayer = 3, InteractableLayer = 9, EnemyLayer = 19, RagdollLayer = 20, InteractMask = 1073742656, KeyMask = 2816;
    private const float InteractMetres = 5f, KeyMetres = 3f;
    // The landing sound's lookup radius around the kick point, and a leaf wide enough that its lock lies past it.
    private const float LandLookupMetres = 1.5f, WideLeafWidth = 3.6f;
    // Vanilla's haunt flag on a door, which the client doors start with.
    private static readonly FieldInfo Haunt = AccessTools.Field(typeof(DoorLock), "hauntedDoor");

    private static SawProduction doorSaw;
    private static Type occlusionBridge;
    // What the group's seams saw: the host's sends (time, stage, the boxed message), his attack indexes, the stand-in
    // door clips played (time, cue, the emitter's position and parent), what a door sound threw, and the counts.
    private static readonly List<(float At, int Stage, object Message)> sends = new List<(float, int, object)>();
    private static readonly List<(float At, int Index)> sawAttacks = new List<(float, int)>();
    private static readonly List<(float At, int Cue, Vector3 Emitter, string Parent)> doorSounds = new List<(float, int, Vector3, string)>();
    private static readonly List<string> audioErrors = new List<string>();
    private static int unlocks, enemyOpens, doorToggles, noises;
    // The live leaf's local Euler angles when production last measured the door's leaf.
    private static string leafAtMeasure;
    // When his blade's contact first became the opener's and when the opener first ended it at the hinges; what the
    // loose copies hit.
    private static float contactStartAt = -1f, contactEndAt = -1f;
    private static readonly List<Collider> copyHits = new List<Collider>();
    // The triggers that reached AnimatedObjectTrigger.PlayAudio (the vanilla open's sound), the client door whose copy
    // build throws, and how many copy builds that door started.
    private static readonly List<AnimatedObjectTrigger> openAudio = new List<AnimatedObjectTrigger>();
    private static string failingCopy;
    private static int failedBuilds;
    // Every Animator.SetTrigger(string) call: the animator and the trigger's name.
    private static readonly List<(Animator Animator, string Name)> animatorTriggers = new List<(Animator, string)>();

    private sealed class SawProduction
    {
        internal Type Copy, Leaf;
        internal MethodInfo Send, ApplyReleased, ApplyRested, ClearAll, IsReleased, TryGetCopy;
        internal MethodInfo PlayAttack, DoorSound, ClientRpc, Local, Mixer, Stagger, Capture, SetContact, EndContact, Collided, CopyInit, Approaching, Spawned;
        internal MethodInfo[] RoundHooks;
        internal FieldInfo RestPosition, RestRotation, StunHold, LoopReady, Stalled, ContactSource, Entries, EntryDoor, EntryFailed;
        internal PropertyInfo[] Pools;
        internal AudioClip[] Clips;
        internal object[] SavedPools;
        internal AudioClip Unlock;
        internal readonly List<Object> StandIns = new List<Object>();
        // The group's loaded bundles, and Bundy's controller once a row has loaded it.
        internal Dictionary<string, AssetBundle> Bundles;
        internal RuntimeAnimatorController Rig;
        internal string Missing;
    }

    // The host's send: counted, not sent.
    private static bool RecordSend(object[] __args)
    {
        object message = __args[0];
        sends.Add((Time.time, Convert.ToInt32(AccessTools.Field(message.GetType(), "Stage").GetValue(message), CultureInfo.InvariantCulture), message));
        return false;
    }
    private static void RecordAttack(int attackIndex) => sawAttacks.Add((Time.time, attackIndex));
    private static void CountUnlock() => unlocks++;
    private static void CountEnemyOpen() => enemyOpens++;
    private static void CountDoorToggle() => doorToggles++;
    private static bool CountNoise() { noises++; return false; }
    private static void RecordLeafAtMeasure(DoorLock door)
    {
        var animated = door.GetComponent<AnimatedObjectTrigger>();
        leafAtMeasure = animated != null && animated.triggerAnimator != null ? V(animated.triggerAnimator.transform.localEulerAngles) : "no animator";
    }
    // His blade's contact: the first time it is the opener's, and the first end the opener makes of it at the hinges.
    private static void RecordContactStart(Component __instance)
    {
        if (contactStartAt < 0f && IsExternal(__instance)) contactStartAt = Time.time;
    }
    private static void RecordContactEnd(Component __instance, string reason)
    {
        if (contactEndAt < 0f && reason == "the blade left the hinges" && IsExternal(__instance)) contactEndAt = Time.time;
    }
    private static bool IsExternal(Component bundy) => Convert.ToInt32(doorSaw.ContactSource.GetValue(bundy), CultureInfo.InvariantCulture) == ExternalContact;
    private static void RecordCopyHit(Collision collision) => copyHits.Add(collision.collider);
    private static void CountOpenAudio(AnimatedObjectTrigger __instance) => openAudio.Add(__instance);
    private static void CountTrigger(Animator __instance, string __0) => animatorTriggers.Add((__instance, __0));
    // The copy build's last step, after its root, parts, box and body exist, throws for the failing client door.
    private static void FailCopyBuild(string doorName)
    {
        if (doorName != failingCopy) return;
        failedBuilds++;
        throw new InvalidOperationException("the fixture's copy build failure");
    }
    // PlayDoorSound plays for a network-spawned body only (NetworkBehaviour.IsSpawned, which nothing sets without a
    // NetworkManager); the fixture's Stranger counts as spawned, through the shipped setter, for that call alone.
    private static void SpawnForDoorSound(Unity.Netcode.NetworkBehaviour __instance, ref bool __state)
    {
        __state = !__instance.IsSpawned;
        if (__state) doorSaw.Spawned.Invoke(__instance, new object[] { true });
    }
    private static void UnspawnAfterDoorSound(Unity.Netcode.NetworkBehaviour __instance, bool __state)
    {
        if (__state) doorSaw.Spawned.Invoke(__instance, new object[] { false });
    }
    // His door sounds' ClientRpc, delivered as the host's own client gets it; every other cue keeps the Netcode body,
    // which does nothing without a NetworkManager.
    private static bool DeliverAudio(Component __instance, int cue, int clipIndex, float volume, float pitch)
    {
        if (cue != DoorKickCue && cue != DoorBreakawayCue && cue != DoorLandCue) return true;
        try
        {
            doorSaw.Local.Invoke(__instance, new object[] { Enum.ToObject(doorSaw.Local.GetParameters()[0].ParameterType, cue), clipIndex, volume, pitch });
        }
        catch (TargetInvocationException e)
        {
            audioErrors.Add(CueName(cue) + " " + e.InnerException?.GetType().Name + ": " + e.InnerException?.Message);
        }
        return false;
    }
    // A stand-in door clip reaching its emitter: recorded, not played.
    private static bool RecordOneShot(AudioSource __instance, AudioClip clip)
    {
        int pool = doorSaw?.Clips == null ? -1 : Array.IndexOf(doorSaw.Clips, clip);
        if (pool < 0) return true;
        Transform emitter = __instance.transform;
        doorSounds.Add((Time.time, DoorKickCue + pool, emitter.position, emitter.parent != null ? emitter.parent.name : "none"));
        return false;
    }
    // The headless editor cannot add the game's OccludeAudio; his emitters get the fixture's subclass, disabled.
    private static void BridgeOcclusion(AudioSource source, bool addOcclude)
    {
        if (addOcclude && source != null && source.GetComponent<OccludeAudio>() == null)
            ((Behaviour)source.gameObject.AddComponent(occlusionBridge)).enabled = false;
    }

    public static async Task RunDoorSaw(Assembly assembly, Harmony parent)
    {
        bool[] matrix = Enumerable.Range(0, 32).Select(layer => Physics.GetIgnoreLayerCollision(CopyLayer, layer)).ToArray();
        try
        {
            for (int layer = 0; layer < 32; layer++) Physics.IgnoreLayerCollision(CopyLayer, layer, !CopyLayerRow.Contains(layer));
            await RunGroup("DoorSaw", "DoorSaw", assembly, parent,
                "on the production Stranger at a constructed steel door and the Generic Interiors bunker door",
                (p, continuation, bundles, owned, patch) => SawRows(assembly, p, bundles, owned, patch));
        }
        finally
        {
            for (int layer = 0; layer < 32; layer++) Physics.IgnoreLayerCollision(CopyLayer, layer, matrix[layer]);
            if (doorSaw != null)
            {
                if (doorSaw.Missing == null) doorSaw.ClearAll.Invoke(null, new object[] { "fixture" });
                if (doorSaw.SavedPools != null)
                    for (int i = 0; i < doorSaw.Pools.Length; i++) doorSaw.Pools[i].SetValue(null, doorSaw.SavedPools[i]);
                foreach (var standIn in doorSaw.StandIns) if (standIn != null) Object.DestroyImmediate(standIn);
                doorSaw = null;
                occlusionBridge = null;
            }
        }
    }

    private static (string Name, Func<int, Task<string>> Body)[] SawRows(Assembly assembly, Production p, Dictionary<string, AssetBundle> bundles,
        List<GameObject> owned, Patcher patch)
    {
        doorSaw = ResolveSaw(assembly, p);
        doorSaw.Bundles = bundles;
        if (doorSaw.Missing == null)
        {
            patch(doorSaw.Send, nameof(RecordSend));
            patch(doorSaw.PlayAttack, null, nameof(RecordAttack));
            patch(doorSaw.SetContact, null, nameof(RecordContactStart));
            patch(doorSaw.EndContact, nameof(RecordContactEnd));
            patch(doorSaw.Collided, nameof(RecordCopyHit));
            patch(doorSaw.CopyInit, nameof(FailCopyBuild));
            patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "PlayAudio"), null, nameof(CountOpenAudio));
            patch(AccessTools.Method(typeof(Animator), nameof(Animator.SetTrigger), new[] { typeof(string) }), nameof(CountTrigger));
            patch(doorSaw.DoorSound, nameof(SpawnForDoorSound), nameof(UnspawnAfterDoorSound));
            patch(doorSaw.ClientRpc, nameof(DeliverAudio));
            occlusionBridge = typeof(FixtureRound).Assembly.GetType("FixtureOccludeAudio", true);
            patch(doorSaw.Mixer, nameof(BridgeOcclusion));
            patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) }), nameof(RecordOneShot));
            patch(AccessTools.Method(typeof(RoundManager), "PlayAudibleNoise"), nameof(CountNoise));
            patch(AccessTools.Method(typeof(DoorLock), "UnlockDoorSyncWithServer"), nameof(CountUnlock));
            patch(AccessTools.Method(typeof(DoorLock), "OpenDoorAsEnemyServerRpc"), nameof(CountEnemyOpen));
            patch(AccessTools.Method(typeof(DoorLock), "OpenOrCloseDoor"), nameof(CountDoorToggle));
            MethodInfo measure = AccessTools.Method(doorSaw.Leaf, "Measure");
            if (measure != null) patch(measure, nameof(RecordLeafAtMeasure));
            foreach (Type host in new[] { typeof(DoorLock), typeof(OccludeAudio) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null && method.DeclaringType == host) patch(method, nameof(Skip));
                }
            doorSaw.SavedPools = doorSaw.Pools.Select(pool => pool.GetValue(null)).ToArray();
            doorSaw.Clips = new AudioClip[doorSaw.Pools.Length];
            for (int i = 0; i < doorSaw.Pools.Length; i++)
            {
                doorSaw.Clips[i] = AudioClip.Create("DoorSawStandIn" + i, 4410, 1, 44100, false);
                doorSaw.StandIns.Add(doorSaw.Clips[i]);
                doorSaw.Pools[i].SetValue(null, new[] { doorSaw.Clips[i] });
            }
            doorSaw.Unlock = AudioClip.Create("DoorSawUnlock", 64, 1, 8000, false);
            doorSaw.StandIns.Add(doorSaw.Unlock);
        }
        Func<int, Task<string>> Hinge(string row, SawCase c) => index => RunHingeSaw(p, owned, index, row, c);
        Func<int, Task<string>> Swing(string row, Fallback f) => index => RunSwingSaw(p, owned, index, row, f);
        return new (string, Func<int, Task<string>>)[]
        {
            ("HingeSawPushFaceHingesRight", Hinge("HingeSawPushFaceHingesRight", SawCase.PushHingesRight)),
            ("HingeSawPushFaceHingesLeft", Hinge("HingeSawPushFaceHingesLeft", SawCase.PushHingesLeft)),
            ("HingeSawPullFace", Hinge("HingeSawPullFace", SawCase.PullFace)),
            ("HingeSawRootTurned", Hinge("HingeSawRootTurned", SawCase.RootTurned)),
            ("HingeSawWideLeaf", Hinge("HingeSawWideLeaf", SawCase.WideLeaf)),
            ("HingeSawPeersAndRoundReset", Hinge("HingeSawPeersAndRoundReset", SawCase.Peers)),
            ("SwingSawDoubleDoor", Swing("SwingSawDoubleDoor", Fallback.DoubleDoor)),
            ("SwingSawSlidingDoor", Swing("SwingSawSlidingDoor", Fallback.SlidingDoor)),
            ("SwingSawPartMissing", Swing("SwingSawPartMissing", Fallback.PartMissing)),
            ("SwingSawNarrowDoorway", Swing("SwingSawNarrowDoorway", Fallback.NarrowDoorway)),
            ("SwingSawNoFlightRoom", Swing("SwingSawNoFlightRoom", Fallback.NoFlightRoom)),
            ("HingeSawBunkerHeavyDoor", index => RunBunker(p, bundles, owned, index, "HingeSawBunkerHeavyDoor")),
            ("HingeSawStunBeforeKick", Hinge("HingeSawStunBeforeKick", SawCase.StunBeforeKick)),
            ("HingeSawDeathBeforeKick", Hinge("HingeSawDeathBeforeKick", SawCase.DeathBeforeKick)),
            ("HingeSawKnockdownBeforeKick", Hinge("HingeSawKnockdownBeforeKick", SawCase.KnockdownBeforeKick)),
            ("HingeSawRigCaptureBeforeKick", Hinge("HingeSawRigCaptureBeforeKick", SawCase.RigCaptureBeforeKick)),
            ("HingeSawStunAfterKick", Hinge("HingeSawStunAfterKick", SawCase.StunAfterKick)),
            ("HingeSawBatteryRoute", Hinge("HingeSawBatteryRoute", SawCase.Battery)),
            ("RealPrefabSurvey", index => RealPrefabSurvey(bundles, owned, index)),
        };
    }

    /// <summary>The door saw's production members the rows drive, by reflection; Missing names what was not found.</summary>
    private static SawProduction ResolveSaw(Assembly assembly, Production p)
    {
        const string ai = "Y4NGZCompany.Escalations.Bundy.AI.", catalogName = "Y4NGZCompany.Escalations.Bundy.BundyAudioCatalog";
        var s = new SawProduction();
        var missing = new List<string>();
        T Found<T>(T member, string name) where T : class { if (member == null) missing.Add(name); return member; }
        if (p.Missing != null) missing.Add(p.Missing);
        Type breakaway = Found(assembly.GetType(ai + "BundyDoorBreakaway"), ai + "BundyDoorBreakaway");
        Type message = Found(assembly.GetType(ai + "BundyDoorBreakawayMessage"), ai + "BundyDoorBreakawayMessage");
        Type hooks = Found(assembly.GetType(ai + "BundyDoorBreakawayRoundPatches"), ai + "BundyDoorBreakawayRoundPatches");
        Type catalog = Found(assembly.GetType(catalogName), catalogName);
        s.Copy = Found(assembly.GetType(ai + "BundyDoorLeafCopy"), ai + "BundyDoorLeafCopy");
        s.Leaf = assembly.GetType(ai + "BundyDoorLeaf");
        if (missing.Count > 0) { s.Missing = string.Join(", ", missing); return s; }
        foreach (string name in new[] { "Send", "ApplyReleased", "ApplyRested", "ClearAll", "IsReleased", "TryGetCopy" })
            AccessTools.Field(typeof(SawProduction), name).SetValue(s, Found(AccessTools.Method(breakaway, name), "BundyDoorBreakaway." + name));
        s.RoundHooks = new[] { "OnSetShipReadyToLand", "OnShipLeave", "OnEndOfGame", "OnDisconnect" }
            .Select(name => Found(AccessTools.Method(hooks, name), "BundyDoorBreakawayRoundPatches." + name)).ToArray();
        s.RestPosition = Found(AccessTools.Field(message, "RestPosition"), "BundyDoorBreakawayMessage.RestPosition");
        s.RestRotation = Found(AccessTools.Field(message, "RestRotation"), "BundyDoorBreakawayMessage.RestRotation");
        s.PlayAttack = Found(AccessTools.Method(p.StrangerBase, "PlayAttack"), "BundyAIBase.PlayAttack");
        s.DoorSound = Found(AccessTools.Method(p.StrangerBase, "PlayDoorSound"), "BundyAIBase.PlayDoorSound");
        s.ClientRpc = Found(AccessTools.Method(p.StrangerBase, "PlayBundyAudioClientRpc"), "BundyAIBase.PlayBundyAudioClientRpc");
        s.Local = Found(AccessTools.Method(p.StrangerBase, "PlayBundyAudioLocal"), "BundyAIBase.PlayBundyAudioLocal");
        s.Mixer = Found(AccessTools.Method(p.StrangerBase, "ApplyMixerRoutingToSource"), "BundyAIBase.ApplyMixerRoutingToSource");
        s.Stagger = Found(AccessTools.Method(p.StrangerBase, "BeginStaggerInternal"), "BundyAIBase.BeginStaggerInternal");
        s.Capture = Found(AccessTools.Method(p.StrangerBase, "BeginPestControlCapture"), "BundyAIBase.BeginPestControlCapture");
        s.SetContact = Found(AccessTools.Method(p.StrangerBase, "SetSawContactServer"), "BundyAIBase.SetSawContactServer");
        s.EndContact = Found(AccessTools.Method(p.StrangerBase, "EndSawContact"), "BundyAIBase.EndSawContact");
        s.ContactSource = Found(AccessTools.Field(p.StrangerBase, "_sawContactSource"), "BundyAIBase._sawContactSource");
        s.Collided = Found(AccessTools.Method(s.Copy, "OnCollisionEnter"), "BundyDoorLeafCopy.OnCollisionEnter");
        s.CopyInit = Found(AccessTools.Method(s.Copy, "Init"), "BundyDoorLeafCopy.Init");
        Type entry = AccessTools.Inner(breakaway, "Entry");
        s.Entries = Found(AccessTools.Field(breakaway, "Entries"), "BundyDoorBreakaway.Entries");
        s.EntryDoor = Found(entry != null ? AccessTools.Field(entry, "Door") : null, "BundyDoorBreakaway.Entry.Door");
        s.EntryFailed = Found(entry != null ? AccessTools.Field(entry, "Failed") : null, "BundyDoorBreakaway.Entry.Failed");
        s.StunHold = Found(AccessTools.Field(p.StrangerBase, "_stunHoldActive"), "BundyAIBase._stunHoldActive");
        s.LoopReady = Found(AccessTools.Field(p.StrangerBase, "_movementLoopAudioReadyUntil"), "BundyAIBase._movementLoopAudioReadyUntil");
        s.Stalled = Found(AccessTools.Field(p.StrangerBase, "_sawStalled"), "BundyAIBase._sawStalled");
        s.Approaching = Found(AccessTools.PropertyGetter(p.Opener, "IsApproachingDoorSaw"), "BundyDoorOpener.IsApproachingDoorSaw");
        s.Spawned = Found(AccessTools.PropertySetter(typeof(Unity.Netcode.NetworkBehaviour), "IsSpawned"), "NetworkBehaviour.IsSpawned (setter)");
        s.Pools = new[] { "DoorKickClips", "DoorBreakawayClips", "DoorLandClips" }
            .Select(name => Found(AccessTools.Property(catalog, name), "BundyAudioCatalog." + name)).ToArray();
        s.Missing = missing.Count > 0 ? string.Join(", ", missing) : null;
        return s;
    }

    private static void Resolved(string row)
    {
        if (doorSaw == null || doorSaw.Missing != null)
            throw new RowFailure("FAIL (" + row + ") production: " + (doorSaw?.Missing ?? "the door saw's members") + " not found");
    }

    private static void ResetSaw()
    {
        sends.Clear(); sawAttacks.Clear(); doorSounds.Clear(); audioErrors.Clear();
        unlocks = 0; enemyOpens = 0; doorToggles = 0; noises = 0; leafAtMeasure = null;
        contactStartAt = -1f; contactEndAt = -1f; copyHits.Clear();
        openAudio.Clear(); animatorTriggers.Clear(); failingCopy = null; failedBuilds = 0;
    }

    private static void ClearCopies()
    {
        if (doorSaw != null && doorSaw.Missing == null) doorSaw.ClearAll.Invoke(null, new object[] { "fixture" });
    }

    // ---- the doors -----------------------------------------------------------------------------------

    private enum LeafKind { Hinged, Sliding, Double }

    /// <summary>
    /// A door under test: its lock object's parts and its leaf, the leaf's renderer-box centre in leaf space, and the
    /// normal toward his side. Hinge, Width and Stand are where the design puts the hinge saw: the hinge line (the
    /// leaf's pivot), the flat direction across the leaf from it, and the stand point 1.90 m off the leaf face and
    /// 0.15 m in from the hinge line.
    /// </summary>
    private sealed class SawDoor
    {
        internal GameObject Root; internal DoorLock Door; internal AnimatedObjectTrigger Animated; internal NavMeshObstacle Obstacle; internal Transform Leaf;
        internal Vector3 CentreLocal, Normal;
        internal Vector3 Hinge => Leaf.position;
        internal Vector3 Width => Vector3.ProjectOnPlane(Leaf.TransformPoint(CentreLocal) - Leaf.position, Vector3.up).normalized;
        internal Vector3 Stand => Hinge + Width * StandInsetMetres + Normal * StandOffMetres;
        // His kick point across the floor: the hinge line, 0.15 m in.
        internal Vector3 Kick => Hinge + Width * StandInsetMetres;
    }

    /// <summary>
    /// The shipped steel door at its size (a leaf <paramref name="width"/> across), under the scene's holder at
    /// <paramref name="yaw"/>: the Cube (lock object, solid, trigger volume, obstacle) half a leaf in from DoorMesh, so
    /// DoorMesh's origin is the hinge edge, a renderer box on the leaf, a radar icon on the leaf as the shipped door's
    /// `Plane` (a flat MapRadar-layer strip by the sill, 0.90 m longer than the leaf, that 0.90 m past the hinge edge), a
    /// NetworkObject on the root, and the leaf's controller (<see cref="LeafController"/>). A double door also has a
    /// second leaf's trigger.
    /// </summary>
    private static SawDoor BuildSteelDoor(Scene scene, string cubeName, float amount, LeafKind kind, float yaw, float width = SteelWidth)
    {
        GameObject root = BlacksitePathGateChecks.BuildLockedDoor(scene.Built, "SteelDoorMapModel", doorSaw.Unlock, out DoorLock door,
            out AnimatedObjectTrigger animated, out NavMeshObstacle obstacle, out Transform leaf);
        root.transform.SetParent(scene.Holder.transform, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        root.AddComponent<Unity.Netcode.NetworkObject>();
        door.gameObject.name = cubeName;
        door.transform.localPosition = new Vector3(0f, 0f, width * .5f);
        foreach (var box in door.GetComponents<BoxCollider>())
        {
            box.center = new Vector3(0f, SteelHeight * .5f, 0f);
            box.size = new Vector3(box.isTrigger ? SteelThickness + 1f : SteelThickness, SteelHeight, width);
        }
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, SteelObstacle.y * .5f, 0f);
        obstacle.size = SteelObstacle + Vector3.forward * (width - SteelWidth);
        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(face.GetComponent<Collider>());
        face.name = "SteelDoorFace";
        face.layer = leaf.gameObject.layer;
        face.transform.SetParent(leaf, false);
        face.transform.localPosition = new Vector3(0f, SteelHeight * .5f, width * .5f);
        face.transform.localScale = new Vector3(SteelThickness, SteelHeight, width);
        var radar = GameObject.CreatePrimitive(PrimitiveType.Plane);
        Object.DestroyImmediate(radar.GetComponent<Collider>());
        radar.name = "RadarDoorSquare";
        radar.layer = MapRadarLayer;
        radar.transform.SetParent(leaf, false);
        radar.transform.localPosition = new Vector3(0f, .05f, width * .5f - .45f);
        radar.transform.localScale = new Vector3(.04f, 1f, (width + .9f) * .1f);
        if (kind == LeafKind.Double)
        {
            var second = new GameObject("DoorTriggerB");
            second.transform.SetParent(door.transform, false);
            door.doorTriggerB = second.AddComponent<FixtureInteractTrigger>();
        }
        var controller = LeafController(kind == LeafKind.Sliding, amount, cubeName);
        leaf.GetComponent<Animator>().runtimeAnimatorController = controller;
        Physics.SyncTransforms();
        return new SawDoor { Root = root, Door = door, Animated = animated, Obstacle = obstacle, Leaf = leaf, CentreLocal = new Vector3(0f, SteelHeight * .5f, width * .5f) };
    }

    /// <summary>
    /// The leaf's controller as the shipped door's: a bool `Open`, a default `Close` state and an `Open` state, whose
    /// clip turns the leaf <paramref name="amount"/> degrees about its local up (a hinged leaf) or slides it
    /// <paramref name="amount"/> metres along its width (a sliding one) over Door1Open's length. The turn is in
    /// Door1Open's curve type, Euler angles on the animator's own transform, and each clip holds the BoxCollider of the
    /// lock object at <paramref name="lockPath"/> enabled, as Door1Open does. A trigger `Kick`, which no transition
    /// reads, is the animation string of a door whose trigger is not a bool.
    /// </summary>
    private static AnimatorController LeafController(bool slides, float amount, string lockPath)
    {
        var controller = new AnimatorController { name = "DoorSawLeaf" };
        controller.AddParameter("Open", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Kick", AnimatorControllerParameterType.Trigger);
        controller.AddLayer("Base Layer");
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState closed = machine.AddState("Close"), open = machine.AddState("Open");
        AnimationClip closing = LeafClip("Door1Close", slides, 0f, lockPath), opening = LeafClip("Door1Open", slides, amount, lockPath);
        closed.motion = closing;
        open.motion = opening;
        machine.defaultState = closed;
        AnimatorStateTransition toOpen = closed.AddTransition(open), toClose = open.AddTransition(closed);
        toOpen.hasExitTime = false; toOpen.duration = 0f; toOpen.AddCondition(AnimatorConditionMode.If, 0f, "Open");
        toClose.hasExitTime = false; toClose.duration = 0f; toClose.AddCondition(AnimatorConditionMode.IfNot, 0f, "Open");
        doorSaw.StandIns.Add(controller); doorSaw.StandIns.Add(closing); doorSaw.StandIns.Add(opening);
        return controller;
    }

    private static AnimationClip LeafClip(string name, bool slides, float amount, string lockPath)
    {
        var clip = new AnimationClip { name = name };
        if (slides)
            clip.SetCurve("", typeof(Transform), "localPosition.z", AnimationCurve.Linear(0f, 0f, SteelOpenSeconds, amount));
        else
            for (int i = 0; i < 3; i++)
                UnityEditor.AnimationUtility.SetEditorCurve(clip, UnityEditor.EditorCurveBinding.FloatCurve("", typeof(Transform), "localEulerAnglesRaw." + "xyz"[i]),
                    AnimationCurve.Linear(0f, 0f, SteelOpenSeconds, i == 1 ? amount : 0f));
        UnityEditor.AnimationUtility.SetEditorCurve(clip, UnityEditor.EditorCurveBinding.FloatCurve(lockPath, typeof(BoxCollider), "m_Enabled"),
            AnimationCurve.Constant(0f, SteelOpenSeconds, 1f));
        return clip;
    }

    /// <summary>
    /// The steel door's world: the door at the field (a leaf <paramref name="width"/> across), the frame laid on its
    /// obstacle with his side <paramref name="side"/> along the root's right (start 6 m back on it, the goal 6 m past the
    /// leaf), the floor, the wall and any <paramref name="extras"/> baked, the doorway open, then the door locked
    /// (vanilla LockDoor) and its carve closing the doorway.
    /// </summary>
    private static async Task<SawDoor> SteelScene(Scene scene, List<GameObject> owned, float amount, LeafKind kind, float yaw, float side,
        Func<Scene, SawDoor, (Vector2 At, Vector2 Size)[]> extras, float width = SteelWidth)
    {
        scene.Holder = new GameObject(scene.Row + "Holder"); owned.Add(scene.Holder);
        scene.Holder.transform.position = Field;
        SawDoor d = BuildSteelDoor(scene, "Cube", amount, kind, yaw, width);
        d.Normal = Vector3.ProjectOnPlane(d.Root.transform.right * side, Vector3.up).normalized;
        Frame(scene, new[] { d.Obstacle }, Field.y, -d.Normal, 0f, .3f, 30f, new Vector2(0f, -6f), new Vector2(0f, 6f));
        await LockAndCarve(scene, d, extras != null ? extras(scene, d) : Array.Empty<(Vector2 At, Vector2 Size)>());
        return d;
    }

    private static async Task LockAndCarve(Scene scene, SawDoor d, (Vector2 At, Vector2 Size)[] extras)
    {
        Bake(scene, extras);
        Physics.SyncTransforms();
        Need(scene.Row, Route(scene) == NavMeshPathStatus.PathComplete, "fixture: the doorway must be open before the lock");
        d.Door.LockDoor(32f);
        float from = Time.time;
        while (Route(scene) != NavMeshPathStatus.PathPartial && Time.time - from < 3f) await NextFrame();
        Need(scene.Row, Route(scene) == NavMeshPathStatus.PathPartial, "fixture: the locked leaf's carve must close the doorway");
    }

    // A wall square to the leaf 0.6 m beside the stand point on the hinge side, from the doorway wall out past the
    // stand: inside the body room the hinge saw needs, clear of the stand itself.
    private static (Vector2 At, Vector2 Size)[] NarrowWall(Scene scene, SawDoor d)
    {
        float along = Vector3.Dot(d.Stand - scene.Pivot, scene.Along) - Mathf.Sign(Vector3.Dot(d.Width, scene.Along)) * .6f;
        return new[] { (new Vector2(along, -1.4f), new Vector2(.2f, 2.5f)) };
    }

    // A wall across the whole leaf 1.0 m past its far face: inside the 1.5 m the kicked leaf needs to fly.
    private static (Vector2 At, Vector2 Size)[] FlightWall(Scene scene, SawDoor d)
    {
        float along = Vector3.Dot(d.Leaf.TransformPoint(d.CentreLocal) - scene.Pivot, scene.Along);
        return new[] { (new Vector2(along, SteelThickness * .5f + 1.1f), new Vector2(2.4f, .2f)) };
    }

    // ---- the run -------------------------------------------------------------------------------------

    // The four steel-door hinge cases come first (HingeRun's steel cases); the wide leaf is the push-face door 3.6 m across.
    private enum SawCase
    {
        PushHingesRight, PushHingesLeft, PullFace, RootTurned, Peers, Bunker, StunBeforeKick, DeathBeforeKick, KnockdownBeforeKick, RigCaptureBeforeKick,
        StunAfterKick, Battery, WideLeaf
    }
    private enum Fallback { DoubleDoor, SlidingDoor, PartMissing, NarrowDoorway, NoFlightRoom }

    /// <summary>What his door saw's lines said, when, and his body as the saw started; his intervals and those of his approach.</summary>
    private sealed class SawWatch
    {
        internal string Choice, StartLine, EndLine;
        internal float ChoiceAt = -1f, StartAt = -1f, EndAt = -1f, CompleteAt = -1f;
        internal Vector3 StartBody, StartForward;
        internal int Seen, StartLines, EndLines, CompleteLines, Intervals, ApproachIntervals, ApproachDrives;
    }

    /// <summary>
    /// His frames until <paramref name="done"/> or <paramref name="seconds"/>: <paramref name="before"/>, his opener's
    /// Update and its lines read with his body as it left the opener, and his AI interval every AIIntervalTime (the
    /// battery route's destination writes counted over the intervals that began in his saw approach).
    /// </summary>
    private static async Task Watch(Production p, Member m, SawWatch w, Func<bool> done, float seconds, Action before)
    {
        float from = Time.time;
        while (!done() && Time.time - from < seconds)
        {
            await NextFrame();
            before?.Invoke();
            p.OpenerUpdate.Invoke(m.Opener, null);
            for (; w.Seen < Lines.Count; w.Seen++)
            {
                string line = Lines[w.Seen];
                if (!line.StartsWith("[Bundy] Bundy door saw ", StringComparison.Ordinal)) continue;
                if (line.Contains(" choice on '"))
                {
                    if (w.Choice == null) { w.Choice = line.Substring(line.IndexOf("': ", StringComparison.Ordinal) + 3); w.ChoiceAt = Time.time; }
                }
                else if (line.Contains(" start on locked door '"))
                {
                    if (w.StartLines++ == 0) { w.StartAt = Time.time; w.StartLine = line; w.StartBody = m.Ai.transform.position; w.StartForward = m.Ai.transform.forward; }
                }
                else if (line.Contains(" ended after "))
                {
                    if (w.EndLines++ == 0) { w.EndAt = Time.time; w.EndLine = line; }
                }
                else if (line.Contains(" complete on '"))
                {
                    if (w.CompleteLines++ == 0) w.CompleteAt = Time.time;
                }
            }
            if (Time.time >= m.NextPursuit)
            {
                m.NextPursuit = Time.time + (m.Ai.AIIntervalTime > 0f ? m.Ai.AIIntervalTime : PursuitSeconds);
                bool approaching = (bool)doorSaw.Approaching.Invoke(m.Opener, null);
                int drives = routeDrives;
                m.Ai.DoAIInterval();
                w.Intervals++;
                if (approaching) { w.ApproachIntervals++; w.ApproachDrives += routeDrives - drives; }
            }
            Physics.SyncTransforms();
        }
    }

    private static async Task<string> RunHingeSaw(Production p, List<GameObject> owned, int index, string row, SawCase c)
    {
        Resolved(row);
        bool left = c == SawCase.PushHingesLeft || c == SawCase.PullFace;
        float degrees = c == SawCase.PushHingesLeft ? -SteelOpenDegrees : SteelOpenDegrees;
        var scene = new Scene { Row = row };
        try
        {
            SawDoor d = await SteelScene(scene, owned, degrees, LeafKind.Hinged, c == SawCase.RootTurned ? 90f : 0f, left ? 1f : -1f, null,
                c == SawCase.WideLeaf ? WideLeafWidth : SteelWidth);
            if (c == SawCase.WideLeaf)
                Need(row, Horizontal(d.Door.transform.position, d.Kick) > LandLookupMetres,
                    "fixture: the wide leaf's lock must lie more than " + F(LandLookupMetres) + " m from the kick point, not " + F(Horizontal(d.Door.transform.position, d.Kick)));
            string expected = "hinge saw (hinges on his " + (left ? "left" : "right") + ", " + (c == SawCase.PullFace ? "pull" : "push") + " face)";
            return await HingeRun(p, scene, d, index, c, expected, degrees);
        }
        finally { ClearCopies(); Dispose(scene, owned); }
    }

    /// <summary>
    /// The Generic Interiors bunker door (`BunkerHeavyDoorMapModel`): the real prefab with its leaf trigger rebound,
    /// a DoorLock (which does not bind in the editor) put on the trigger's lock object with its cached obstacle as
    /// vanilla's Awake caches it, his side the one where the hinges are on his right, then the hinge saw's run. A failed
    /// run also logs how the leaf's clips sample (<see cref="LeafSampling"/>, taken before the run).
    /// </summary>
    private static async Task<string> RunBunker(Production p, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index, string row)
    {
        Resolved(row);
        Scene scene = null;
        try
        {
            scene = Instantiate(row, "-genericBunkerBundlePath", "BunkerHeavyDoorMapModel", bundles, owned);
            Activate(scene);
            var triggers = scene.Instance.GetComponentsInChildren<AnimatedObjectTrigger>(true);
            Need(row, triggers.Length == 1 && triggers[0].triggerAnimator != null,
                "fixture: the bunker door must have one leaf trigger with its animator, not " + triggers.Length);
            AnimatedObjectTrigger animated = triggers[0];
            GameObject carrier = animated.gameObject;
            var obstacle = carrier.GetComponent<NavMeshObstacle>();
            var interact = carrier.GetComponent<InteractTrigger>();
            Need(row, obstacle != null && interact != null, "fixture: the bunker door's lock object must carry its obstacle and its trigger");
            var door = carrier.AddComponent<FixtureDoor>();
            door.canBeLocked = true;
            door.doorTrigger = interact;
            door.doorLockSFX = carrier.AddComponent<AudioSource>();
            door.unlockSFX = doorSaw.Unlock;
            AccessTools.Field(typeof(DoorLock), "navMeshObstacle").SetValue(door, obstacle);
            if (scene.Instance.GetComponent<Unity.Netcode.NetworkObject>() == null) scene.Instance.AddComponent<Unity.Netcode.NetworkObject>();
            Transform leaf = animated.triggerAnimator.transform;
            var renderers = leaf.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.layer != MapRadarLayer).ToArray();
            Need(row, renderers.Length > 0, "fixture: the bunker door's leaf must have a renderer");
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var d = new SawDoor { Root = scene.Instance, Door = door, Animated = animated, Obstacle = obstacle, Leaf = leaf, CentreLocal = leaf.InverseTransformPoint(bounds.center) };
            d.Normal = -Vector3.Cross(Vector3.up, d.Width).normalized;
            Frame(scene, new[] { obstacle }, bounds.min.y, -d.Normal, 0f, .3f, 30f, new Vector2(0f, -6f), new Vector2(0f, 6f));
            await LockAndCarve(scene, d, Array.Empty<(Vector2 At, Vector2 Size)>());
            List<string> sampling = LeafSampling(animated.triggerAnimator);
            try
            {
                return await HingeRun(p, scene, d, index, SawCase.Bunker, "hinge saw (hinges on his right, ", SteelOpenDegrees);
            }
            catch (RowFailure)
            {
                sampling[0] += ", at production's measure " + (leafAtMeasure ?? "not measured");
                foreach (string line in sampling) Debug.Log(Group + "." + row + " [leaf] " + line);
                throw;
            }
        }
        finally { ClearCopies(); Dispose(scene, owned); }
    }

    /// <summary>
    /// The leaf's animator and its clips, then each clip sampled three ways on throwaway copies of the animator's
    /// subtree, never the live door: (a) an empty rig (<see cref="EmptyRig"/>) with SampleAnimation, (b) a clone of the
    /// animator's GameObject with its Animator off with SampleAnimation, (c) an empty rig with an Animator of its own
    /// (no controller or avatar, always animating, rebound) played through one PlayableGraph per clip.
    /// </summary>
    private static List<string> LeafSampling(Animator animator)
    {
        Transform live = animator.transform;
        RuntimeAnimatorController controller = animator.runtimeAnimatorController;
        AnimationClip[] clips = controller != null ? controller.animationClips.Where(c => c != null).ToArray() : Array.Empty<AnimationClip>();
        return new List<string>
        {
            "animator " + live.name + ", controller " + (controller != null ? controller.name : "none") + ", avatar "
                + (animator.avatar != null ? animator.avatar.name : "none") + ", applyRootMotion " + animator.applyRootMotion + ", clips "
                + string.Join(" | ", clips.Select(c => c.name + " " + F(c.length) + "s legacy " + c.legacy + " empty " + c.empty + " looping "
                    + c.isLooping + " wrap " + c.wrapMode + " genericRoot " + c.hasGenericRootTransform + " rootCurves " + c.hasRootCurves
                    + " motionCurves " + c.hasMotionCurves))
                + "; live local euler before the run " + V(live.localEulerAngles),
            SampledOn("(a) empty rig, SampleAnimation", live, clips, () => EmptyRig(live, live.parent), false),
            SampledOn("(b) clone, Animator off, SampleAnimation", live, clips, () =>
            {
                GameObject clone = Object.Instantiate(live.gameObject, live.parent, false);
                clone.GetComponent<Animator>().enabled = false;
                return clone.transform;
            }, false),
            SampledOn("(c) empty rig, own Animator, PlayableGraph", live, clips, () => EmptyRig(live, live.parent), true),
        };
    }

    // Empty GameObjects with the names and hierarchy of the live subtree, its root under the live root's parent.
    private static Transform EmptyRig(Transform live, Transform parent)
    {
        Transform copy = new GameObject(live.name).transform;
        copy.SetParent(parent, false);
        foreach (Transform child in live) EmptyRig(child, copy);
        return copy;
    }

    // One way of sampling, on a fresh copy from make destroyed after: each clip by SampleAnimation on the copy, or with
    // graph, through its own PlayableGraph on an Animator added to the copy with the live animator's root motion.
    private static string SampledOn(string way, Transform live, AnimationClip[] clips, Func<Transform> make, bool graph)
    {
        Transform copy = null;
        try
        {
            copy = make();
            var pairs = new List<(Transform Live, Transform Copy)>();
            PairNodes(live, copy, pairs);
            AtLiveRest(pairs);
            Animator own = null;
            if (graph)
            {
                own = copy.gameObject.AddComponent<Animator>();
                own.applyRootMotion = live.GetComponent<Animator>().applyRootMotion;
                own.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                own.Rebind();
            }
            var parts = new List<string>();
            foreach (AnimationClip clip in clips)
            {
                if (!graph)
                {
                    parts.Add(ClipMotion(clip, pairs, at => clip.SampleAnimation(copy.gameObject, at)));
                    continue;
                }
                PlayableGraph clipGraph = PlayableGraph.Create("DoorSawLeafSampling");
                try
                {
                    clipGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var playable = AnimationClipPlayable.Create(clipGraph, clip);
                    AnimationPlayableOutput.Create(clipGraph, "Leaf", own).SetSourcePlayable(playable);
                    parts.Add(ClipMotion(clip, pairs, at => { playable.SetTime(at); clipGraph.Evaluate(); }));
                }
                finally { clipGraph.Destroy(); }
            }
            return way + ": " + string.Join("; ", parts);
        }
        catch (Exception e)
        {
            Exception cause = e.InnerException ?? e;
            return way + ": threw " + cause.GetType().Name + ": " + cause.Message;
        }
        finally { if (copy != null) Object.DestroyImmediate(copy.gameObject); }
    }

    // A clip on a copy put back at the live door's local transforms before each sample: the root's turn and shift
    // from the clip's start to its end and its Euler angles there (a looping clip also just before its end, short of
    // the wrap), and how many direct children moved, with theirs.
    private static string ClipMotion(AnimationClip clip, List<(Transform Live, Transform Copy)> pairs, Action<float> sampleAt)
    {
        var start = PosedAt(pairs, sampleAt, 0f);
        var end = PosedAt(pairs, sampleAt, clip.length);
        string text = clip.name + " root " + PoseChange(start[0], end[0]) + " to euler " + V(end[0].Rot.eulerAngles);
        if (clip.isLooping) text += " (before the wrap " + PoseChange(start[0], PosedAt(pairs, sampleAt, clip.length - .001f)[0]) + ")";
        Transform copy = pairs[0].Copy;
        string[] moved = Enumerable.Range(1, start.Count - 1)
            .Where(i => Quaternion.Angle(start[i].Rot, end[i].Rot) > .01f || Vector3.Distance(start[i].Pos, end[i].Pos) > .0001f)
            .Select(i => copy.GetChild(i - 1).name + " " + PoseChange(start[i], end[i])).ToArray();
        return text + ", children moved " + moved.Length + "/" + (start.Count - 1) + (moved.Length > 0 ? " (" + string.Join(", ", moved) + ")" : "");
    }

    // The copy at the live door's local transforms, sampled at the time: its root's and direct children's local poses.
    private static List<(Vector3 Pos, Quaternion Rot)> PosedAt(List<(Transform Live, Transform Copy)> pairs, Action<float> sampleAt, float time)
    {
        AtLiveRest(pairs);
        sampleAt(time);
        Transform copy = pairs[0].Copy;
        var poses = new List<(Vector3 Pos, Quaternion Rot)> { (copy.localPosition, copy.localRotation) };
        foreach (Transform child in copy) poses.Add((child.localPosition, child.localRotation));
        return poses;
    }

    private static void AtLiveRest(List<(Transform Live, Transform Copy)> pairs)
    {
        foreach (var (live, copy) in pairs)
        {
            copy.localPosition = live.localPosition;
            copy.localRotation = live.localRotation;
            copy.localScale = live.localScale;
        }
    }

    // The live subtree and its copy node by node; both keep the live hierarchy's child order.
    private static void PairNodes(Transform live, Transform copy, List<(Transform Live, Transform Copy)> pairs)
    {
        pairs.Add((live, copy));
        for (int i = 0; i < live.childCount && i < copy.childCount; i++) PairNodes(live.GetChild(i), copy.GetChild(i), pairs);
    }

    private static string PoseChange((Vector3 Pos, Quaternion Rot) from, (Vector3 Pos, Quaternion Rot) to) =>
        F(Quaternion.Angle(from.Rot, to.Rot)) + " deg/" + Vector3.Distance(from.Pos, to.Pos).ToString("0.000", CultureInfo.InvariantCulture) + " m";

    /// <summary>
    /// Bundy's shipped controller on an Animator under the Stranger, as his creatureAnimator: the controller on the
    /// Animator of the -bundyBundle bundle's BundyChainsaw prefab, the one his creatureAnimator plays in the game, with no
    /// avatar, root motion or animation events. A missing bundle, prefab or controller is the row's UNRESOLVED line.
    /// </summary>
    private static Animator BindRig(Member m)
    {
        var rig = new GameObject("BundyRig").AddComponent<Animator>();
        rig.transform.SetParent(m.Ai.transform, false);
        rig.applyRootMotion = false;
        rig.fireEvents = false;
        rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (doorSaw.Rig == null)
        {
            AssetBundle bundle = Bundle("-bundyBundle", doorSaw.Bundles, out string path);
            GameObject prefab = bundle.LoadAsset<GameObject>("BundyChainsaw");
            Animator shipped = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
            doorSaw.Rig = shipped != null ? shipped.runtimeAnimatorController : null;
            if (doorSaw.Rig == null) throw new RowFailure("UNRESOLVED no BundyChainsaw prefab with an Animator controller in " + path);
        }
        rig.runtimeAnimatorController = doorSaw.Rig;
        rig.Rebind();
        m.Ai.creatureAnimator = rig;
        return rig;
    }

    // The first of the rig's layers whose current or next state is the hinge saw's; -1 when none is.
    private static int JamLayer(Animator rig)
    {
        for (int layer = 0; layer < rig.layerCount; layer++)
            if (rig.GetCurrentAnimatorStateInfo(layer).shortNameHash == HingeJamState || rig.GetNextAnimatorStateInfo(layer).shortNameHash == HingeJamState)
                return layer;
        return -1;
    }

    // A body standing in the copy's path, past metres beyond the leaf's centre along the kick and aside metres from it
    // across the leaf (toward the latch edge): a 2 m capsule on the layer just off the floor, on a free body with no
    // gravity, so only a contact moves it.
    private static Transform Body(Scene scene, SawDoor d, int layer, float past, float aside)
    {
        var body = new GameObject("CopyPathBody" + layer); scene.Built.Add(body);
        body.layer = layer;
        Vector3 at = d.Leaf.TransformPoint(d.CentreLocal) - d.Normal * past + d.Width * aside;
        body.transform.position = new Vector3(at.x, scene.Pivot.y + 1.02f, at.z);
        var capsule = body.AddComponent<CapsuleCollider>();
        capsule.radius = .4f;
        capsule.height = 2f;
        body.AddComponent<Rigidbody>().useGravity = false;
        return body.transform;
    }

    /// <summary>
    /// The released door tried as vanilla's actors try a door, from 1 m off the leaf's centre on his side: (interact) the
    /// player's interact ray meets no InteractTrigger and none of the door's triggers is interactable; (key) the key's
    /// ray resolves no DoorLock as KeyItem resolves it, and the UnlockDoorSyncWithServer a key calls changes nothing;
    /// (lockpick) the lockpicker's ray, the same, and the door's TryPickingLock changes nothing; (meter) no enabled
    /// collider of the door overlaps an enemy in the doorway, so the enemy door meter's OnTriggerStay never reaches it.
    /// After each: the door open and unlocked, the leaf parts and the obstacle off, its one copy, no vanilla toggle.
    /// </summary>
    private static string Attempts(SawDoor d, GameObject copy, List<string> failures)
    {
        Vector3 centre = d.Leaf.TransformPoint(d.CentreLocal), eye = centre + d.Normal;
        var tried = new List<string>();
        void Tried(string what, bool reached, string result)
        {
            int toggles = doorToggles + playerTriggers + interacts + CallsOf(d.Animated) + RpcsOf(d.Animated);
            if (reached || !IsOpened(d.Door) || d.Door.isLocked || !LeafOff(d) || d.Obstacle.enabled || CopyCount() != 1 || Copy(d.Door) != copy || toggles != 0)
                failures.Add("(" + what + ") " + result + "; then open=" + IsOpened(d.Door) + " locked=" + d.Door.isLocked + " leaf off=" + LeafOff(d)
                    + " obstacle=" + d.Obstacle.enabled + " copies=" + CopyCount() + " vanilla toggles=" + toggles);
            tried.Add(what + ": " + result);
        }
        Transform Aim(int mask, float metres) => Physics.Raycast(eye, -d.Normal, out RaycastHit hit, metres, mask, QueryTriggerInteraction.Collide) ? hit.transform : null;

        Transform hover = Aim(InteractMask, InteractMetres);
        var triggers = d.Leaf.GetComponentsInChildren<InteractTrigger>(true).Concat(new[] { d.Door.doorTrigger, d.Door.doorTriggerB }).Where(t => t != null).Distinct().ToArray();
        Tried("interact", (hover != null && hover.GetComponent<InteractTrigger>() != null) || triggers.Any(t => t.interactable),
            "the interact ray hit " + (hover != null ? hover.name : "nothing") + ", " + triggers.Count(t => t.interactable) + " of " + triggers.Length + " door triggers interactable");
        Transform keyed = Aim(KeyMask, KeyMetres);
        DoorLock found = keyed != null ? keyed.GetComponent<DoorLock>() : null;
        TriggerPointToDoor pointer = keyed != null ? keyed.GetComponent<TriggerPointToDoor>() : null;
        if (found == null && pointer != null) found = pointer.pointToDoor;
        string ray = "the ray hit " + (keyed != null ? keyed.name : "nothing") + (found != null ? " (door " + found.name + ")" : "");
        d.Door.UnlockDoorSyncWithServer();
        Tried("key", found != null, ray + ", then UnlockDoorSyncWithServer");
        d.Door.TryPickingLock();
        Tried("lockpick", found != null || d.Door.isPickingLock, ray + ", then TryPickingLock");
        Collider[] met = Physics.OverlapSphere(centre, .5f, ~0, QueryTriggerInteraction.Collide).Where(hit => hit.transform.IsChildOf(d.Root.transform)).ToArray();
        Tried("meter", met.Length > 0, "an enemy in the doorway overlaps " + met.Length + " door colliders");
        return ", after the release " + string.Join("; ", tried);
    }

    /// <summary>
    /// His hinge saw at <paramref name="d"/>, hunting the round's only player at the goal past it (the Battery case: the
    /// player shelters in the shut ship as his saw approach begins, and the battery route to the goal takes his intervals
    /// from then on). Every case passes on (choice) the choice line
    /// reading <paramref name="expected"/> (a prefix when it ends in ", "), (attack) index 4 played once and never 3,
    /// (start) the saw started with him within 0.05 m and 2 deg of the stand point (1.90 m off the leaf, 0.15 m in from
    /// the hinge) after an approach that ended within 0.15 m of it, (interval) and no exception from him or a door sound.
    /// The released cases also pass on (kick) one Released send 4.20 s (one frame) after the start, (unlock) one vanilla
    /// unlock, (open) the door marked open as an enemy opens it, the leaf trigger's bool set and the vanilla open never
    /// played, (parts) every renderer and collider under the leaf off, the triggers not interactable, the obstacle and
    /// the leaf's animator off and every GameObject as active as before, (rest) one Rested send within 8 s of the kick,
    /// the one copy frozen at that pose, lying on the floor and past the doorway, (route) the doorway open, (sound) one
    /// kick and one breakaway at the kick from the contact point, one landing at the copy's first hard impact and no
    /// audible noise, (complete) and the run's end. The four steel-door cases, on Bundy's controller, also pass on (state)
    /// his Animator in Atk_DoorSaw_HingeJam within two frames of the start and every frame to the kick, (blade) his
    /// blade's contact from 0.50 s to 3.67 s after the start (one frame each), and (bodies) the copy hitting the floor
    /// and never the player-, interactable-, enemy- and ragdoll-layer bodies standing in its path, which stay where they
    /// stood. The first row then tries the door as vanilla's actors do (<see cref="Attempts"/>), re-locks it and watches
    /// 30 s (steady, the copy still at its rest pose); Peers adds the peer, repeat, late, client fallback, failure, reset
    /// and hooks clauses (<see cref="PeersAndReset"/>), WideLeaf a lock past the landing's lookup around the kick point,
    /// and Bunker the mesh colliders. The before-kick cases (a stun hold, death, a knockdown or a rig capture 2 s in) pass on
    /// (end) the run ending 2 s in with the cause and a retry 5.5 s later, (door) locked, shut and never unlocked, (kept)
    /// nothing sent, no copy and the leaf intact; StunAfterKick on (complete) and (released) one copy; Battery on (route)
    /// and (approach) no battery destination write while he approached the stand.
    /// </summary>
    private static async Task<string> HingeRun(Production p, Scene scene, SawDoor d, int index, SawCase c, string expected, float degrees)
    {
        string row = scene.Row;
        bool battery = c == SawCase.Battery, steel = c <= SawCase.RootTurned;
        bool beforeKick = c == SawCase.StunBeforeKick || c == SawCase.DeathBeforeKick || c == SawCase.KnockdownBeforeKick || c == SawCase.RigCaptureBeforeKick;
        bool released = !beforeKick && !battery, full = released && c != SawCase.StunAfterKick;
        bool[] active = d.Root.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject.activeSelf).ToArray();
        NewRound(scene.Built, index);
        ResetCounts(); ResetSaw();
        var m = Spawn(p, scene, scene.Built, stranger: true);
        Animator rig = steel || c == SawCase.KnockdownBeforeKick || c == SawCase.RigCaptureBeforeKick ? BindRig(m) : null;
        // Four bodies in the copy's path, 0.885 m apart across the capsules' centres, two of them aside of the centre
        // line his door rays take.
        Transform[] bodies = steel
            ? new[] { Body(scene, d, PlayerLayer, 1.3f, 0f), Body(scene, d, EnemyLayer, 2.5f, 0f), Body(scene, d, InteractableLayer, 1.9f, .65f), Body(scene, d, RagdollLayer, 1.9f, -.65f) }
            : Array.Empty<Transform>();
        Vector3[] bodiesAt = bodies.Select(standing => standing.position).ToArray();
        PlayerControllerB target = HuntTarget(scene, sheltered: false);
        Action restore = HuntRound(p, scene, m, target, battery ? scene.At(scene.Goal) : (Vector3?)null);
        try
        {
            var w = new SawWatch();
            float interruptedAt = -1f, jamAt = -1f;
            // The rig's layer in the hinge saw's state when it first got there, and the frames from then to the kick (and
            // those of them it was out of it).
            int jamLayer = -1, jamFrames = 0, jamGaps = 0;
            void Before()
            {
                if (w.StartAt < 0f) { doorSaw.LoopReady.SetValue(m.Ai, float.PositiveInfinity); doorSaw.Stalled.SetValue(m.Ai, false); }
                // Battery: the target shelters in the shut ship once his saw approach is under way, so the battery route
                // takes his intervals from then on.
                if (battery && !target.isInHangarShipRoom && (bool)doorSaw.Approaching.Invoke(m.Opener, null))
                {
                    target.isInsideFactory = false;
                    target.isInHangarShipRoom = true;
                }
                if (steel && w.StartAt >= 0f && SendAt(0) < 0f)
                {
                    int layer = JamLayer(rig);
                    if (layer >= 0 && jamAt < 0f) { jamAt = Time.time; jamLayer = layer; }
                    if (jamAt >= 0f) { jamFrames++; if (layer < 0) jamGaps++; }
                }
                if (interruptedAt >= 0f) return;
                float kick = SendAt(0);
                if (beforeKick ? w.StartAt >= 0f && Time.time - w.StartAt >= BeforeKickSeconds
                    : c == SawCase.StunAfterKick && kick >= 0f && Time.time - kick >= AfterKickSeconds)
                {
                    interruptedAt = Time.time;
                    if (c == SawCase.DeathBeforeKick) m.Ai.isEnemyDead = true;
                    else if (c == SawCase.KnockdownBeforeKick) doorSaw.Stagger.Invoke(m.Ai, new object[] { StaggerLargeType, true });
                    else if (c == SawCase.RigCaptureBeforeKick) doorSaw.Capture.Invoke(m.Ai, null);
                    else { doorSaw.Stagger.Invoke(m.Ai, new object[] { 0, false }); doorSaw.StunHold.SetValue(m.Ai, true); }
                }
            }
            bool Done()
            {
                if (w.EndAt >= 0f) return Time.time - w.EndAt >= 1f;
                if (battery) return w.StartAt >= 0f && Time.time - w.StartAt >= .5f;
                if (c == SawCase.StunAfterKick) return w.CompleteAt >= 0f && Time.time - w.CompleteAt >= .5f;
                float rest = SendAt(1);
                return rest >= 0f && Time.time - rest >= .25f;
            }
            await Watch(p, m, w, Done, SawRowSeconds, Before);

            var failures = new List<string>();
            void Check(bool ok, string clause) { if (!ok) failures.Add(clause); }
            float kickAt = SendAt(0), restAt = SendAt(1);
            bool prefix = expected.EndsWith(", ", StringComparison.Ordinal);
            Check(w.Choice != null && (prefix ? w.Choice.StartsWith(expected, StringComparison.Ordinal) : w.Choice == expected),
                "(choice) the choice line reads '" + (w.Choice ?? "none") + "', not '" + expected + (prefix ? "...'" : "'"));
            Check(sawAttacks.Count(a => a.Index == HingeSawIndex) == 1 && sawAttacks.All(a => a.Index != SwingSawIndex),
                "(attack) he played attack indexes [" + string.Join(", ", sawAttacks.Select(a => a.Index)) + "], not the hinge saw's 4 once");
            float off = Horizontal(w.StartBody, d.Stand);
            float facing = Vector3.Angle(Vector3.ProjectOnPlane(w.StartForward, Vector3.up), -d.Normal);
            float standOff = Vector3.Dot(w.StartBody - d.Hinge, d.Normal), inset = Vector3.Dot(w.StartBody - d.Hinge, d.Width);
            Match startLine = Regex.Match(w.StartLine ?? string.Empty, @", (\d+[.,]\d+) m and (\d+[.,]\d+) deg off his stand point");
            float approachOff = startLine.Success ? Parse(startLine.Groups[1].Value) : float.NaN;
            Check(w.StartAt >= 0f && off <= AlignedMetres && facing <= AlignedDegrees && Mathf.Abs(standOff - StandOffMetres) <= AlignedMetres
                    && Mathf.Abs(inset - StandInsetMetres) <= AlignedMetres && approachOff <= StartToleranceMetres,
                "(start) " + (w.StartAt < 0f ? "no saw start line" : "he started " + F(off) + " m and " + F(facing) + " deg off the stand point, "
                    + F(standOff) + " m off the leaf and " + F(inset) + " m in from the hinge, his approach ending " + F(approachOff)
                    + " m off it; the bounds are " + F(AlignedMetres) + " m, " + F(AlignedDegrees) + " deg, " + F(StandOffMetres) + " m, " + F(StandInsetMetres)
                    + " m and " + F(StartToleranceMetres) + " m"));
            var exceptions = Lines.Where(l => l.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Check(exceptions.Count == 0 && audioErrors.Count == 0, "(interval) " + string.Join(" | ", exceptions.Concat(audioErrors)));
            string measured = "choice '" + w.Choice + "', start " + F(off) + " m/" + F(facing) + " deg off the stand point (approach " + F(approachOff) + " m)";

            if (beforeKick)
            {
                string cause = c == SawCase.DeathBeforeKick ? "death" : "interrupted by " + (c == SawCase.KnockdownBeforeKick ? "knockdown"
                    : c == SawCase.RigCaptureBeforeKick ? "rig capture" : "stun hold");
                Match end = Regex.Match(w.EndLine ?? string.Empty, @"ended after (\d+[.,]\d+)s: (.+); the door stays locked, retry from (\d+[.,]\d+)\.$");
                float after = end.Success ? Parse(end.Groups[1].Value) : float.NaN, retry = end.Success ? Parse(end.Groups[3].Value) - w.EndAt : float.NaN;
                Check(end.Success && end.Groups[2].Value == cause && Mathf.Abs(after - BeforeKickSeconds) <= 2f * FrameSeconds + .01f
                        && Mathf.Abs(retry - RetryWaitSeconds) <= .1f && w.EndLines == 1 && w.CompleteLines == 0,
                    "(end) '" + (w.EndLine ?? "no ended line") + "' (" + w.EndLines + " ended, " + w.CompleteLines + " complete lines); expected '" + cause
                        + "' after " + F(BeforeKickSeconds) + "s and a retry " + F(RetryWaitSeconds) + "s later");
                Check(d.Door.isLocked && !IsOpened(d.Door) && unlocks == 0 && enemyOpens == 0 && CallsOf(d.Animated) == 0,
                    "(door) locked=" + d.Door.isLocked + " open=" + IsOpened(d.Door) + " unlocks=" + unlocks + " enemy opens=" + enemyOpens + " vanilla opens=" + CallsOf(d.Animated));
                Check(sends.Count == 0 && Copy(d.Door) == null && LeafOn(d) && d.Obstacle.enabled && d.Obstacle.carving && d.Animated.triggerAnimator.enabled,
                    "(kept) sends=" + sends.Count + " copy=" + (Copy(d.Door) != null) + " leaf intact=" + LeafOn(d) + " obstacle=" + d.Obstacle.enabled + "/" + d.Obstacle.carving
                        + " animator=" + d.Animated.triggerAnimator.enabled);
                measured += ", ended " + F(after) + "s in (" + (end.Success ? end.Groups[2].Value : "?") + "), retry " + F(retry) + "s later";
            }
            if (battery)
            {
                Check(routeTook > 0, "(route) the battery route never took his interval");
                Check(w.ApproachIntervals > 0 && w.ApproachDrives == 0,
                    "(approach) the battery route wrote his destination " + w.ApproachDrives + " times over " + w.ApproachIntervals + " intervals of his saw approach");
                measured += ", battery route took " + routeTook + " intervals, destination writes " + routeDrives + " (" + w.ApproachDrives + " over "
                    + w.ApproachIntervals + " approach intervals)";
            }
            if (released)
            {
                float kickAfter = kickAt - w.StartAt;
                Check(kickAt >= 0f && sends.Count(s => s.Stage == 0) == 1 && kickAfter >= KickSeconds - .001f && kickAfter <= KickSeconds + FrameSeconds + .001f,
                    "(kick) " + sends.Count(s => s.Stage == 0) + " Released sends, the first " + F(kickAfter) + "s after the start, not one at " + F(KickSeconds) + "s");
                Check(unlocks == 1 && !d.Door.isLocked, "(unlock) " + unlocks + " vanilla unlocks, locked=" + d.Door.isLocked);
                Check(IsOpened(d.Door) && enemyOpens >= 1 && d.Animated.boolValue && CallsOf(d.Animated) == 0 && RpcsOf(d.Animated) == 0 && playerTriggers == 0 && doorToggles == 0,
                    "(open) open=" + IsOpened(d.Door) + " enemy opens=" + enemyOpens + " bool=" + d.Animated.boolValue + " vanilla opens=" + CallsOf(d.Animated)
                        + " rpcs=" + RpcsOf(d.Animated) + " player toggles=" + (playerTriggers + doorToggles));
                bool[] activeNow = d.Root.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject.activeSelf).ToArray();
                bool triggersOff = !d.Door.doorTrigger.interactable && d.Leaf.GetComponentsInChildren<InteractTrigger>(true).All(t => !t.interactable);
                Check(LeafOff(d) && triggersOff && !d.Obstacle.enabled && !d.Obstacle.carving && !d.Animated.triggerAnimator.enabled && active.SequenceEqual(activeNow) && d.Door.enabled,
                    "(parts) leaf off=" + LeafOff(d) + " triggers off=" + triggersOff + " obstacle=" + d.Obstacle.enabled + "/" + d.Obstacle.carving
                        + " animator=" + d.Animated.triggerAnimator.enabled + " active as before=" + active.SequenceEqual(activeNow));
                GameObject kicked = Copy(d.Door);
                int radarParts = kicked != null ? kicked.GetComponentsInChildren<Renderer>(true).Count(r => r.gameObject.layer == MapRadarLayer) : 0;
                Check(kicked != null && CopyCount() == 1 && radarParts == 0,
                    "(copy) copy=" + (kicked != null) + ", " + CopyCount() + " copies, " + radarParts + " radar-layer renderers on it");
                measured += ", kick +" + F(kickAfter) + "s";
                if (steel)
                {
                    float jamAfter = jamAt - w.StartAt, bladeOn = contactStartAt - w.StartAt, bladeOff = contactEndAt - w.StartAt;
                    Check(jamAt >= 0f && jamAfter <= 2f * FrameSeconds + .001f && jamGaps == 0,
                        "(state) " + (jamAt < 0f ? "his Animator never reached Atk_DoorSaw_HingeJam before the kick"
                            : "Atk_DoorSaw_HingeJam from +" + F(jamAfter) + "s, out of it " + jamGaps + " of " + jamFrames + " frames to the kick"));
                    Check(contactStartAt >= 0f && contactEndAt >= 0f && Mathf.Abs(bladeOn - ContactStartSeconds) <= FrameSeconds + .001f
                            && Mathf.Abs(bladeOff - ContactEndSeconds) <= FrameSeconds + .001f,
                        "(blade) the blade's contact " + (contactStartAt < 0f ? "never began" : "began +" + F(bladeOn) + "s") + " and "
                            + (contactEndAt < 0f ? "never left the hinges" : "left the hinges +" + F(bladeOff) + "s") + ", not +" + F(ContactStartSeconds)
                            + "s and +" + F(ContactEndSeconds) + "s");
                    measured += ", Atk_DoorSaw_HingeJam +" + F(jamAfter) + "s on layer " + jamLayer + " for " + jamFrames + " frames, blade on the hinges +"
                        + F(bladeOn) + "s to +" + F(bladeOff) + "s";
                }
            }
            if (c == SawCase.StunAfterKick)
                Check(w.CompleteLines == 1 && w.EndLines == 0, "(complete) " + w.CompleteLines + " complete and " + w.EndLines + " ended lines after a stun past the kick");
            if (full)
            {
                GameObject copy = Copy(d.Door);
                var box = copy != null ? copy.GetComponent<BoxCollider>() : null;
                var body = copy != null ? copy.GetComponent<Rigidbody>() : null;
                object restedMessage = sends.FirstOrDefault(s => s.Stage == 1).Message;
                Vector3 kickDirection = -d.Normal;
                float restAfter = restAt - kickAt, past = float.NaN, nearest = float.NaN, lying = float.NaN, lowest = float.NaN, poseOff = float.NaN, poseTurn = float.NaN;
                if (box != null)
                {
                    Vector3[] corners = Corners(box);
                    Vector3 centre = box.transform.TransformPoint(box.center);
                    past = Vector3.Dot(centre - d.Hinge, kickDirection);
                    nearest = corners.Min(corner => Vector3.Dot(corner - d.Hinge, kickDirection));
                    lying = centre.y - scene.Pivot.y;
                    lowest = corners.Min(corner => corner.y) - scene.Pivot.y;
                }
                if (copy != null && restedMessage != null)
                {
                    poseOff = Vector3.Distance(copy.transform.position, (Vector3)doorSaw.RestPosition.GetValue(restedMessage));
                    poseTurn = Quaternion.Angle(copy.transform.rotation, (Quaternion)doorSaw.RestRotation.GetValue(restedMessage));
                }
                Check(restAt >= 0f && sends.Count(s => s.Stage == 1) == 1 && restAfter <= RestCapSeconds + FrameSeconds && body != null && body.isKinematic
                        && poseOff <= .001f && poseTurn <= .1f,
                    "(rest) " + sends.Count(s => s.Stage == 1) + " Rested sends, " + F(restAfter) + "s after the kick, kinematic=" + (body != null && body.isKinematic)
                        + ", " + F(poseOff) + " m and " + F(poseTurn) + " deg off the sent pose");
                Check(past >= PastDoorwayMetres && nearest >= .15f && lying <= LyingMetres && lowest >= -.05f,
                    "(rest) the copy's centre is " + F(past) + " m past the hinge line along the kick (its nearest corner " + F(nearest) + " m), "
                        + F(lying) + " m above the floor (lowest corner " + F(lowest) + " m)");
                Check(Route(scene) == NavMeshPathStatus.PathComplete, "(route) the route through the doorway is " + Route(scene));
                int kicks = doorSounds.Count(s => s.Cue == DoorKickCue), breaks = doorSounds.Count(s => s.Cue == DoorBreakawayCue), lands = doorSounds.Count(s => s.Cue == DoorLandCue);
                var kickSound = doorSounds.FirstOrDefault(s => s.Cue == DoorKickCue);
                var landSound = doorSounds.FirstOrDefault(s => s.Cue == DoorLandCue);
                float emitterOff = kicks > 0 ? Horizontal(kickSound.Emitter, d.Kick) : float.NaN;
                bool atKick = doorSounds.Where(s => s.Cue != DoorLandCue).All(s => Mathf.Abs(s.At - kickAt) <= .001f);
                bool landed = lands == 1 && landSound.At > kickAt && landSound.At <= restAt + FrameSeconds && copy != null && landSound.Parent == copy.name;
                Check(kicks == 1 && breaks == 1 && atKick && emitterOff <= .15f && landed && noises == 0
                        && LinesWith("[Bundy] Door sound DoorKick on '" + d.Door.name + "'") == 1 && LinesWith("[Bundy] Door sound DoorBreakaway on '" + d.Door.name + "'") == 1
                        && LinesWith("[Bundy] Door sound DoorLand on '" + d.Door.name + "'") == 1,
                    "(sound) kick " + kicks + ", breakaway " + breaks + " (at the kick " + atKick + ", " + F(emitterOff) + " m from the contact point), landing " + lands
                        + " at +" + F(landSound.At - kickAt) + "s on '" + landSound.Parent + "', noise " + noises + ", door sound lines " + LinesWith("[Bundy] Door sound "));
                Check(w.CompleteLines == 1 && w.EndLines == 0, "(complete) " + w.CompleteLines + " complete and " + w.EndLines + " ended lines");
                measured += ", rest +" + F(restAfter) + "s " + F(past) + " m past the hinge line, kick/breakaway at the kick " + F(emitterOff)
                    + " m from the contact point, landing +" + F(landSound.At - kickAt) + "s, noise " + noises;
                if (c == SawCase.WideLeaf)
                    measured += ", the lock " + F(Horizontal(d.Door.transform.position, d.Kick)) + " m from the kick point";
                if (steel)
                {
                    int struck = copyHits.Count(hit => hit != null && bodies.Any(standing => standing.gameObject.layer == hit.gameObject.layer));
                    float shifted = bodies.Select((standing, i) => Vector3.Distance(standing.position, bodiesAt[i])).Max();
                    float turned = bodies.Max(standing => Quaternion.Angle(standing.rotation, Quaternion.identity));
                    Check(copyHits.Count > 0 && struck == 0 && shifted <= .001f && turned <= .1f,
                        "(bodies) the copy hit " + copyHits.Count + " colliders, " + struck + " of them on a body's layer (3, 9, 19, 20); the bodies in its path moved "
                            + F(shifted) + " m and turned " + F(turned) + " deg");
                    measured += ", the copy hit " + string.Join("/", copyHits.Where(hit => hit != null).Select(hit => hit.name).Distinct()) + " and no body in its path";
                }

                if (c == SawCase.PushHingesRight && copy != null)
                {
                    measured += Attempts(d, copy, failures);
                    Vector3 pose = copy.transform.position;
                    d.Door.LockDoor(32f);
                    int starts = w.StartLines, unlocked = unlocks;
                    await Watch(p, m, w, () => false, SteadySeconds, null);
                    float moved = copy != null ? Vector3.Distance(copy.transform.position, pose) : float.PositiveInfinity;
                    Check(Route(scene) == NavMeshPathStatus.PathComplete && Copy(d.Door) == copy && moved <= .001f && LeafOff(d) && !d.Obstacle.enabled
                            && w.StartLines == starts && sends.Count == 2 && unlocks == unlocked,
                        "(steady) " + F(SteadySeconds) + "s after a re-lock: route " + Route(scene) + ", the copy " + (copy != null ? "moved " + F(moved) + " m" : "is gone")
                            + ", leaf off " + LeafOff(d) + ", obstacle " + d.Obstacle.enabled + ", " + (w.StartLines - starts) + " new saw starts, " + sends.Count + " sends");
                    measured += ", doorway open and the copy at its rest pose " + F(SteadySeconds) + "s after a re-lock";
                }
                if (c == SawCase.Peers && kickAt >= 0f && restAt >= 0f)
                    measured += await PeersAndReset(scene, d, degrees, failures);
                if (c == SawCase.Bunker)
                {
                    var meshes = d.Leaf.GetComponentsInChildren<MeshCollider>(true);
                    Check(meshes.Length >= 2 && meshes.All(mesh => !mesh.enabled), "(bunker) " + meshes.Count(mesh => mesh.enabled) + " of " + meshes.Length + " mesh colliders under the leaf still on");
                    measured += ", " + meshes.Length + " leaf mesh colliders off";
                }
            }
            Print(row, scene);
            measured += ", " + w.Intervals + " intervals";
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
            return "PASS " + measured;
        }
        finally { restore(); }
    }

    /// <summary>
    /// After the host's rest, the same door on the peers, built where the host's stands and locked there first, as a
    /// late joiner's seed locks it. (host) The host's copy is at the pose its Rested message carries. (peer) A peer that
    /// got Released launches its own copy with the leaf off and the lock clear, and on Rested its copy blends there and
    /// freezes. (repeat) Both messages again change nothing. (late) A door that gets Rested only places its copy there at
    /// once, the lock clear. The client doors that follow are also haunted, and get Released then Rested. (fallback) At
    /// a door whose trigger is not a bool and whose leaf its peer cannot find, locked there or not, the peer fires its
    /// animator's trigger once: triggers off, lock and haunt clear, no open sound, no replicated or vanilla trigger call,
    /// no copy. (open) A shut bool door with no leaf found opens there the same way (its bool and its animator's bool
    /// set), and one already open stays open. (usable) A door whose trigger has no animator keeps its triggers usable,
    /// unlocked. (failure) A door whose copy build throws loses that copy, root and all, logs the failure once, takes the
    /// same fallback with its leaf intact, and builds nothing on a later Rested or a replay. (lock) No client path calls
    /// UnlockDoorSyncWithServer. (reset) The first round hook clears all three copies and every door's release, and
    /// (hooks) each of the four round hooks patches its vanilla boundary and clears a copy alone.
    /// </summary>
    private static async Task<string> PeersAndReset(Scene scene, SawDoor host, float degrees, List<string> failures)
    {
        void Check(bool ok, string clause) { if (!ok) failures.Add(clause); }
        object released = sends.First(s => s.Stage == 0).Message, rested = sends.First(s => s.Stage == 1).Message;
        var restPosition = (Vector3)doorSaw.RestPosition.GetValue(rested);
        var restRotation = (Quaternion)doorSaw.RestRotation.GetValue(rested);
        float Off(GameObject copy) => copy != null ? Vector3.Distance(copy.transform.position, restPosition) : float.PositiveInfinity;
        float Turn(GameObject copy) => copy != null ? Quaternion.Angle(copy.transform.rotation, restRotation) : float.PositiveInfinity;
        bool Frozen(GameObject copy) => copy != null && copy.GetComponent<Rigidbody>() != null && copy.GetComponent<Rigidbody>().isKinematic;

        GameObject hostCopy = Copy(host.Door);
        Check(Off(hostCopy) <= .001f && Turn(hostCopy) <= .1f, "(host) the host's copy is " + F(Off(hostCopy)) + " m and " + F(Turn(hostCopy)) + " deg off its Rested pose");

        SawDoor peer = BuildSteelDoor(scene, "PeerCube", degrees, LeafKind.Hinged, 0f);
        peer.Door.LockDoor(32f);
        int unlocked = unlocks;
        Apply(doorSaw.ApplyReleased, peer.Door, released);
        GameObject peerCopy = Copy(peer.Door);
        bool flying = peerCopy != null && !Frozen(peerCopy) && LeafOff(peer);
        await Seconds(1f);
        float flown = peerCopy != null ? Off(peerCopy) : float.NaN;
        Apply(doorSaw.ApplyRested, peer.Door, rested);
        await Seconds(.75f);
        Check(flying && Off(peerCopy) <= .001f && Turn(peerCopy) <= .1f && Frozen(peerCopy) && !peer.Door.isLocked
                && LinesWith("Door breakaway on 'PeerCube'") == 1 && LinesWith("Door leaf copy of 'PeerCube' moved to the host's rest pose") == 1,
            "(peer) launched with the leaf off " + flying + ", then " + F(Off(peerCopy)) + " m and " + F(Turn(peerCopy)) + " deg off the host's rest pose, frozen "
                + Frozen(peerCopy) + ", locked " + peer.Door.isLocked + ", breakaway lines " + LinesWith("Door breakaway on 'PeerCube'"));
        Vector3 pose = peerCopy != null ? peerCopy.transform.position : Vector3.zero;
        Apply(doorSaw.ApplyReleased, peer.Door, released);
        Apply(doorSaw.ApplyRested, peer.Door, rested);
        await NextFrame();
        Check(peerCopy != null && Copy(peer.Door) == peerCopy && Vector3.Distance(peerCopy.transform.position, pose) <= .0001f && CopyCount() == 2
                && LinesWith("Door breakaway on 'PeerCube'") == 1 && LinesWith("Door leaf copy of 'PeerCube' moved") == 1,
            "(repeat) a repeated Released and Rested changed the peer: same copy " + (peerCopy != null && Copy(peer.Door) == peerCopy) + ", " + CopyCount() + " copies, "
                + LinesWith("Door breakaway on 'PeerCube'") + " breakaway lines");

        SawDoor late = BuildSteelDoor(scene, "LateCube", degrees, LeafKind.Hinged, 0f);
        late.Door.LockDoor(32f);
        Apply(doorSaw.ApplyRested, late.Door, rested);
        GameObject lateCopy = Copy(late.Door);
        Check(Off(lateCopy) <= .001f && Turn(lateCopy) <= .1f && Frozen(lateCopy) && LeafOff(late) && !late.Door.isLocked
                && LinesWith("Door breakaway on 'LateCube'") == 1 && LinesWith("placed at the host's rest pose") == 1,
            "(late) a Rested-only door's copy is " + F(Off(lateCopy)) + " m and " + F(Turn(lateCopy)) + " deg off the host's rest pose, frozen " + Frozen(lateCopy)
                + ", leaf off " + LeafOff(late) + ", locked " + late.Door.isLocked);

        // A client door, haunted, locked unless stated; with its leaf's renderers off (as a renderer culler leaves them),
        // its peer finds no leaf.
        SawDoor Client(string name, bool leaf, bool locked = true)
        {
            SawDoor door = BuildSteelDoor(scene, name, degrees, LeafKind.Hinged, 0f);
            if (locked) door.Door.LockDoor(32f);
            Haunt.SetValue(door.Door, true);
            if (!leaf)
                foreach (Renderer renderer in door.Leaf.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            return door;
        }
        void Deliver(SawDoor door) { Apply(doorSaw.ApplyReleased, door.Door, released); Apply(doorSaw.ApplyRested, door.Door, rested); }
        bool Open(SawDoor door) => door.Animated.boolValue && door.Animated.triggerAnimator.GetBool(door.Animated.animationString);
        int Fired(SawDoor door) => animatorTriggers.Count(t => t.Animator == door.Animated.triggerAnimator && t.Name == door.Animated.animationString);
        int Sounds(SawDoor door) => openAudio.Count(trigger => trigger == door.Animated);
        bool Haunted(SawDoor door) => (bool)Haunt.GetValue(door.Door);
        bool Cleared(SawDoor door) => !door.Door.isLocked && !Haunted(door) && Copy(door.Door) == null && Sounds(door) == 0
            && RpcsOf(door.Animated) == 0 && CallsOf(door.Animated) == 0;
        string State(SawDoor door) => "triggers " + (door.Door.doorTrigger.interactable ? "on" : "off") + ", locked " + door.Door.isLocked + ", haunted " + Haunted(door)
            + ", bool " + door.Animated.boolValue + (door.Animated.triggerAnimator != null ? ", animator bool " + door.Animated.triggerAnimator.GetBool("Open") : ", no animator")
            + ", animator triggers " + Fired(door) + ", open sounds " + Sounds(door) + ", rpcs " + RpcsOf(door.Animated) + ", vanilla opens " + CallsOf(door.Animated)
            + ", copy " + (Copy(door.Door) != null);

        // Every client door is built, then its animator gets a frame to start before the messages reach it.
        SawDoor[] fired = { Client("TriggerCube", false, false), Client("TriggerLockedCube", false) };
        foreach (SawDoor door in fired) { door.Animated.isBool = false; door.Animated.animationString = "Kick"; }
        SawDoor shut = Client("ShutNoLeafCube", false), opened = Client("OpenNoLeafCube", false, false), bare = Client("NoAnimatorCube", false);
        bare.Animated.triggerAnimator = null;
        SawDoor failing = Client("FailCube", true);
        await NextFrame();
        opened.Animated.boolValue = true;
        opened.Animated.triggerAnimator.SetBool(opened.Animated.animationString, true);

        foreach (SawDoor door in fired.Concat(new[] { shut, opened, bare })) Deliver(door);
        foreach (SawDoor door in fired)
            Check(Fired(door) == 1 && !door.Animated.boolValue && !door.Door.doorTrigger.interactable && Cleared(door),
                "(fallback) a client finding no leaf at a door whose trigger is not a bool, " + (door == fired[1] ? "locked" : "unlocked") + " there: " + State(door));
        Check(Open(shut) && !shut.Door.doorTrigger.interactable && Cleared(shut) && Open(opened) && !opened.Door.doorTrigger.interactable && Cleared(opened),
            "(open) a client finding no leaf at a shut bool door, locked there: " + State(shut) + "; at one already open: " + State(opened));
        Check(bare.Door.doorTrigger.interactable && !bare.Door.isLocked && !Haunted(bare) && Copy(bare.Door) == null
                && LinesWith("Door breakaway on 'NoAnimatorCube' (client) failed") == 0 && LinesWith("Door breakaway on 'NoAnimatorCube' (client): vanilla unlock failed") == 0,
            "(usable) a client finding no leaf at a door whose trigger has no animator, locked there: " + State(bare));

        Transform container = hostCopy != null ? hostCopy.transform.parent : null;
        int roots = container != null ? container.childCount : -1, copies = CopyCount();
        failingCopy = failing.Door.name;
        try
        {
            Apply(doorSaw.ApplyReleased, failing.Door, released);
            await NextFrame();
            Apply(doorSaw.ApplyRested, failing.Door, rested);
            Deliver(failing);
            await NextFrame();
        }
        finally { failingCopy = null; }
        const string failureLine = "Door breakaway on 'FailCube' (client) failed: ";
        Check(failedBuilds == 1 && container != null && container.childCount == roots && CopyCount() == copies && Failed(failing.Door) && LinesWith(failureLine) == 1
                && LinesWith("Door breakaway on 'FailCube'") == 1 && LeafOn(failing) && Open(failing) && !failing.Door.doorTrigger.interactable && Cleared(failing),
            "(failure) a client whose copy build threw: " + failedBuilds + " builds started, "
                + (container != null ? container.childCount - roots + " roots left under the copies' container" : "no container") + ", " + (CopyCount() - copies)
                + " copies more, failed " + Failed(failing.Door) + ", failure lines " + LinesWith(failureLine) + ", leaf intact " + LeafOn(failing) + ", " + State(failing));
        Check(unlocks == unlocked, "(lock) the client applies called UnlockDoorSyncWithServer " + (unlocks - unlocked) + " times");

        string[] boundaries = doorSaw.RoundHooks.Select(hook => hook.GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>()
            .Select(patch => patch.info.declaringType?.Name + "." + patch.info.methodName).FirstOrDefault() ?? "none").ToArray();
        string[] expected = { "StartOfRound.SetShipReadyToLand", "StartOfRound.ShipLeave", "StartOfRound.EndOfGameClientRpc", "GameNetworkManager.Disconnect" };
        Check(boundaries.SequenceEqual(expected), "(hooks) the round hooks patch " + string.Join(", ", boundaries) + ", not " + string.Join(", ", expected));

        int before = CopyCount();
        doorSaw.RoundHooks[0].Invoke(null, null);
        await NextFrame();
        Check(before == 3 && hostCopy == null && peerCopy == null && lateCopy == null && CopyCount() == 0
                && !IsReleased(host.Door) && !IsReleased(peer.Door) && !IsReleased(late.Door) && LinesWith("Door leaf copies cleared: 3 (SetShipReadyToLand)") == 1,
            "(reset) " + before + " copies before, " + CopyCount() + " after SetShipReadyToLand, released doors left "
                + new[] { host, peer, late }.Count(door => IsReleased(door.Door)));
        var cleared = new List<string>();
        for (int i = 1; i < doorSaw.RoundHooks.Length; i++)
        {
            string boundary = expected[i].Substring(expected[i].IndexOf('.') + 1);
            SawDoor fresh = BuildSteelDoor(scene, "HookCube" + i, degrees, LeafKind.Hinged, 0f);
            Apply(doorSaw.ApplyRested, fresh.Door, rested);
            bool had = Copy(fresh.Door) != null;
            doorSaw.RoundHooks[i].Invoke(null, null);
            await NextFrame();
            if (had && CopyCount() == 0 && LinesWith("Door leaf copies cleared: 1 (" + boundary + ")") == 1) cleared.Add(boundary);
        }
        Check(cleared.Count == doorSaw.RoundHooks.Length - 1, "(hooks) only " + string.Join(", ", cleared) + " cleared a copy alone");
        return ", peer copy flew " + F(flown) + " m short of the rest pose then blended onto it, late copy placed, peer and late locks cleared, no-leaf clients opened "
            + "locally (trigger fired " + string.Join("/", fired.Select(Fired)) + " times), the failed build's root removed, " + before + " copies cleared at SetShipReadyToLand, "
            + string.Join("/", cleared) + " each cleared one";
    }

    /// <summary>
    /// His door saw at a steel door the hinge saw refuses, which gets the swing saw. Passes on (choice) the choice line
    /// reading `swing saw (&lt;reason&gt;)`, (attack) index 3 played and never 4, (complete) the run's end, (unlock) one
    /// vanilla unlock, (open) the vanilla open played once and the door open, (kept) nothing sent, no copy and the leaf
    /// intact, (sound) no door sound, (interval) and no exception from him.
    /// </summary>
    private static async Task<string> RunSwingSaw(Production p, List<GameObject> owned, int index, string row, Fallback f)
    {
        Resolved(row);
        var scene = new Scene { Row = row };
        Action restore = null;
        try
        {
            string reason = f == Fallback.DoubleDoor ? "LeafNotHinged: SecondLeaf" : f == Fallback.SlidingDoor ? "LeafNotHinged: Slides"
                : f == Fallback.PartMissing ? "PartsMissing" : f == Fallback.NarrowDoorway ? "NoBodyRoom" : "NoFlightRoom";
            LeafKind kind = f == Fallback.DoubleDoor ? LeafKind.Double : f == Fallback.SlidingDoor ? LeafKind.Sliding : LeafKind.Hinged;
            Func<Scene, SawDoor, (Vector2 At, Vector2 Size)[]> extras = null;
            if (f == Fallback.NarrowDoorway) extras = NarrowWall;
            if (f == Fallback.NoFlightRoom) extras = FlightWall;
            SawDoor d = await SteelScene(scene, owned, kind == LeafKind.Sliding ? SlideMetres : SteelOpenDegrees, kind, 0f, -1f, extras);
            // The missing part: the obstacle vanilla's Awake caches, gone until the choice is made (the swing saw's
            // vanilla unlock needs it back).
            FieldInfo cached = AccessTools.Field(typeof(DoorLock), "navMeshObstacle");
            if (f == Fallback.PartMissing) cached.SetValue(d.Door, null);
            NewRound(scene.Built, index);
            ResetCounts(); ResetSaw();
            var m = Spawn(p, scene, scene.Built, stranger: true);
            restore = HuntRound(p, scene, m, HuntTarget(scene, sheltered: false), null);
            var w = new SawWatch();
            void Before()
            {
                if (w.StartAt < 0f) { doorSaw.LoopReady.SetValue(m.Ai, float.PositiveInfinity); doorSaw.Stalled.SetValue(m.Ai, false); }
                if (f == Fallback.PartMissing && w.Choice != null && cached.GetValue(d.Door) == null) cached.SetValue(d.Door, d.Obstacle);
            }
            await Watch(p, m, w, () => (w.CompleteAt >= 0f && Time.time - w.CompleteAt >= .5f) || (w.EndAt >= 0f && Time.time - w.EndAt >= .5f), SawRowSeconds, Before);

            var failures = new List<string>();
            void Check(bool ok, string clause) { if (!ok) failures.Add(clause); }
            string expected = "swing saw (" + reason;
            Check(w.Choice != null && (w.Choice == expected + ")" || w.Choice.StartsWith(expected + ": ", StringComparison.Ordinal)),
                "(choice) the choice line reads '" + (w.Choice ?? "none") + "', not '" + expected + ")' or '" + expected + ": ...'");
            Check(sawAttacks.Any(a => a.Index == SwingSawIndex) && sawAttacks.All(a => a.Index != HingeSawIndex),
                "(attack) he played attack indexes [" + string.Join(", ", sawAttacks.Select(a => a.Index)) + "], not the swing saw's 3");
            Check(w.CompleteAt >= 0f && w.EndLines == 0, "(complete) " + w.CompleteLines + " complete and " + w.EndLines + " ended lines: " + w.EndLine);
            Check(unlocks == 1 && !d.Door.isLocked, "(unlock) " + unlocks + " vanilla unlocks, locked=" + d.Door.isLocked);
            Check(CallsOf(d.Animated) == 1 && IsOpened(d.Door), "(open) the vanilla open played " + CallsOf(d.Animated) + " times, open=" + IsOpened(d.Door));
            Check(sends.Count == 0 && Copy(d.Door) == null && LeafOn(d) && d.Animated.triggerAnimator.enabled,
                "(kept) sends=" + sends.Count + " copy=" + (Copy(d.Door) != null) + " leaf intact=" + LeafOn(d) + " animator=" + d.Animated.triggerAnimator.enabled);
            Check(doorSounds.Count == 0 && LinesWith("[Bundy] Door sound ") == 0, "(sound) " + doorSounds.Count + " door sounds played");
            var exceptions = Lines.Where(l => l.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Check(exceptions.Count == 0 && audioErrors.Count == 0, "(interval) " + string.Join(" | ", exceptions.Concat(audioErrors)));
            Print(row, scene);
            string measured = "choice '" + w.Choice + "', attack indexes [" + string.Join(", ", sawAttacks.Select(a => a.Index)) + "], complete "
                + F(w.CompleteAt - w.StartAt) + "s after the start, unlocks " + unlocks + ", vanilla opens " + CallsOf(d.Animated) + ", " + w.Intervals + " intervals";
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
            return "PASS " + measured;
        }
        finally { restore?.Invoke(); ClearCopies(); Dispose(scene, owned); }
    }

    // ---- reads ---------------------------------------------------------------------------------------

    private static GameObject Copy(DoorLock door)
    {
        var args = new object[] { door, null };
        return (bool)doorSaw.TryGetCopy.Invoke(null, args) ? (GameObject)args[1] : null;
    }

    private static int CopyCount() => Object.FindObjectsOfType(doorSaw.Copy).Length;
    private static bool IsReleased(DoorLock door) => (bool)doorSaw.IsReleased.Invoke(null, new object[] { door });
    // Whether this peer's release of the door failed (BundyDoorBreakaway's entry for it).
    private static bool Failed(DoorLock door) => ((System.Collections.IList)doorSaw.Entries.GetValue(null)).Cast<object>()
        .Any(entry => ReferenceEquals(doorSaw.EntryDoor.GetValue(entry), door) && (bool)doorSaw.EntryFailed.GetValue(entry));
    private static void Apply(MethodInfo stage, DoorLock door, object message) => stage.Invoke(null, new object[] { door, message });
    private static bool IsOpened(DoorLock door) => (bool)AccessTools.Field(typeof(DoorLock), "isDoorOpened").GetValue(door);
    private static bool LeafOff(SawDoor d)
        => d.Leaf.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled) && d.Leaf.GetComponentsInChildren<Collider>(true).All(c => !c.enabled);
    private static bool LeafOn(SawDoor d)
        => d.Leaf.GetComponentsInChildren<Renderer>(true).All(r => r.enabled) && d.Leaf.GetComponentsInChildren<Collider>(true).All(c => c.enabled);
    private static float SendAt(int stage) { foreach (var send in sends) if (send.Stage == stage) return send.At; return -1f; }
    private static int LinesWith(string text) => Lines.Count(line => line.Contains(text));
    private static float Parse(string number) => float.Parse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
    private static string CueName(int cue) => cue == DoorKickCue ? "DoorKick" : cue == DoorBreakawayCue ? "DoorBreakaway" : cue == DoorLandCue ? "DoorLand" : cue.ToString(CultureInfo.InvariantCulture);

    private static Vector3[] Corners(BoxCollider box)
    {
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = box.transform.TransformPoint(box.center + Vector3.Scale(box.size * .5f,
                new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
        return corners;
    }
}
