using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1702 S9 / #1788 S3: real actors, sight raycasts, holds, conversion/death presentation, NavMesh and reset.
// Only offline transport and unrelated round/equipment setup are replaced; conversion and death remain real.
// HandoffChecks supplies its existing Awake/adapter-discovery/NavMeshPath-constructor boundaries.
public static class BlacksiteMaskedVsSoldiersChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private static World world;

    private static object Get(object instance, string name) => AccessTools.Field(instance.GetType(), name).GetValue(instance);
    private static void Set(object instance, string name, object value) => AccessTools.Field(instance.GetType(), name).SetValue(instance, value);
    private static object Prop(object instance, string name) => AccessTools.Property(instance.GetType(), name).GetValue(instance);
    private static object Call(Type type, string name, params object[] args) => AccessTools.Method(type, name).Invoke(null, args);
    private static object Invoke(object instance, string name, params object[] args) => AccessTools.Method(instance.GetType(), name).Invoke(instance, args);
    private static void Check(bool okay, string message)
    {
        if (!okay) throw new Exception("#1702 S9 Masked: " + message);
    }

    private static bool Skip() => false;
    private static bool Authority(ref bool __result) { __result = world.Server; return false; }
    private static bool Listening(ref bool __result) { __result = world.Listening; return false; }
    private static bool Singleton(ref NetworkManager __result) { __result = world.NetManager; return false; }
    private static bool DiagnosticsEnabled(ref bool __result) { __result = true; return false; }
    private static bool DiagnosticsUnmuted(ref bool __result) { __result = false; return false; }
    private static bool Clock(ref double __result) { __result = Time.timeAsDouble; return false; }

    // Observe the real writers without replacing their Animator calls.
    private static void ObserveBool(EnemyAI __instance, int parameterHash, bool value)
    {
        if (value && parameterHash == Animator.StringToHash("Dead") && __instance.creatureAnimator != null
            && world.Presentations.TryGetValue(__instance.creatureAnimator, out var trace))
            trace.DeadWrites++;
    }

    private static void ObserveCrossfade(Animator __instance, string __0)
    {
        if ((__0 == "Death" || __0 == "BatonDead") && world.Presentations.TryGetValue(__instance, out var trace))
            trace.DeathCrossfades++;
    }

    private sealed class PresentationTrace
    {
        internal int DeadWrites;
        internal int DeathCrossfades;
    }

    private static void ObserveDeadState(EnemyAI __instance)
    {
        world.DeadPresentations.TryGetValue(__instance, out int count);
        world.DeadPresentations[__instance] = count + 1;
    }

    // NGO write transport is absent; retain the real value and its production OnValueChanged subscribers.
    private static bool WriteVariable<T>(NetworkVariable<T> __instance, T value)
    {
        T previous = (T)Get(__instance, "m_InternalValue");
        Set(__instance, "m_InternalValue", value);
        if (!EqualityComparer<T>.Default.Equals(previous, value)) __instance.OnValueChanged?.Invoke(previous, value);
        return false;
    }

    // Vanilla corpse teardown needs a live round; count entry after the production soldier's death latch instead.
    private static bool Corpse(EnemyAI __instance)
    {
        world.Deaths.TryGetValue(__instance, out int count);
        world.Deaths[__instance] = count + 1;
        return false;
    }

    // The offline NGO spawn transport returns a real Masked, not a decision or a fabricated registry entry.
    private static bool Spawn(Vector3 __0, float __1, int __2, EnemyType __3, ref NetworkObjectReference __result)
    {
        Check(world.ExpectedSpawnSoldier != null && !world.SpawnedFor(world.ExpectedSpawnSoldier)
            && !world.Dead(world.ExpectedSpawnSoldier) && !(bool)Prop(world.ExpectedSpawnSoldier, "IsConverted"),
            "R2: no conversion latch or death may precede a successful spawn");
        var risen = world.Masked("RisenMasked", __3, __0);
        // Identity's agent.Warp is setup, not vanilla spawn positioning: retain the exact requested pose.
        risen.transform.position = __0;
        risen.transform.rotation = Quaternion.Euler(0f, __1, 0f);
        world.Spawns.Add(risen);
        __result = new NetworkObjectReference(risen.NetworkObject);
        return false;
    }

    // NGO's SpawnManager is absent; resolve only this fixture's real spawned identities.
    private static bool Resolve(NetworkObjectReference __instance, ref NetworkObject __0, ref bool __result)
    {
        ulong id = (ulong)Prop(__instance, "NetworkObjectId");
        world.NetworkObjects.TryGetValue(id, out var found);
        __0 = found;
        __result = found != null && found.IsSpawned;
        return false;
    }

    // The reset still chooses and requests Despawn; offline NGO transport completes that object's destruction.
    private static bool Despawn(NetworkObject __instance, bool __0)
    {
        if (!world.NetworkObjects.ContainsKey(__instance.NetworkObjectId)) return true;
        world.Despawns++;
        AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(__instance, false);
        if (__0) Object.DestroyImmediate(__instance.gameObject);
        return false;
    }

    private static void CaptureLog(object sender, EventArgs args)
    {
        if (ReferenceEquals(sender, Prop(args, "Source")) && Prop(args, "Level").ToString() == "Info")
            world.InfoLines.Add(Prop(args, "Data")?.ToString() ?? "");
    }

    private sealed class World : IDisposable
    {
        internal readonly Type SoldierType, Bridge, MaskedHooks, Escalation;
        internal readonly List<MaskedPlayerEnemy> Spawns = new List<MaskedPlayerEnemy>();
        internal readonly Dictionary<EnemyAI, int> Deaths = new Dictionary<EnemyAI, int>();
        internal readonly Dictionary<EnemyAI, int> DeadPresentations = new Dictionary<EnemyAI, int>();
        internal readonly Dictionary<Animator, PresentationTrace> Presentations = new Dictionary<Animator, PresentationTrace>();
        internal readonly List<string> InfoLines = new List<string>();
        internal readonly Dictionary<ulong, NetworkObject> NetworkObjects = new Dictionary<ulong, NetworkObject>();
        internal EnemyAI ExpectedSpawnSoldier;
        internal readonly Vector3 Origin = new Vector3(780f, 0f, 780f);
        internal bool Server = true;
        internal bool Listening = true;
        internal NetworkManager NetManager;
        internal int Despawns;
        internal RoundManager Manager;
        private readonly Harmony harmony;
        private readonly List<Object> owned = new List<Object>();
        private readonly StartOfRound oldRound = StartOfRound.Instance;
        private readonly RoundManager oldManager = RoundManager.Instance;
        private readonly GameNetworkManager oldNetwork = GameNetworkManager.Instance;
        private readonly FieldInfo logField;
        private readonly object oldLog;
        private object logSource;
        private EventInfo logEvent;
        private Delegate logHandler;
        private NavMeshDataInstance navMesh;
        private ulong nextId = 17020900;
        private int member;
        // Another fixture's boundary on the soldier's threat look, lifted by Setup and put back by Dispose.
        private readonly List<KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>> liftedLook = new List<KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>>();
        private MethodInfo lookMethod;

        internal World(Assembly assembly, Harmony parent)
        {
            SoldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            Bridge = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
            MaskedHooks = assembly.GetType(Ns + "MaskedVsSoldiers", true);
            Escalation = assembly.GetType("Y4NGZCompany.Escalations._Shared.MoonEscalationState", true);
            harmony = new Harmony(parent.Id + ".maskedSoldiers");
            logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
            oldLog = logField.GetValue(null);
        }

        private void Patch(MethodBase method, string prefix)
        {
            Check(method != null, "missing fixture boundary for " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMaskedVsSoldiersChecks), prefix));
        }

        internal void Setup(Assembly assembly)
        {
            // Scene/prefab lifecycle expects the game's managers and authored models, absent in this isolated scene.
            foreach (var type in new[] { typeof(StartOfRound), typeof(RoundManager), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(NetworkManager) })
                foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                {
                    var method = AccessTools.Method(type, name);
                    if (method != null) Patch(method, nameof(Skip));
                }
            // No NGO host: vary only authority, leaving all capture, kill, cap and reset decisions intact.
            Patch(AccessTools.Method(Bridge, "Authority"), nameof(Authority));
            Patch(AccessTools.Method(SoldierType, "IsServerAuthority"), nameof(Authority));
            Patch(AccessTools.Method(Escalation, "IsServer"), nameof(Authority));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "Singleton"), nameof(Singleton));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "IsServer"), nameof(Authority));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "IsListening"), nameof(Listening));
            var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(DiagnosticsEnabled));
            Patch(AccessTools.PropertyGetter(diagnostics, "OutputMuted"), nameof(DiagnosticsUnmuted));
            Patch(AccessTools.Method(SoldierType, "HandleDeadState"), nameof(ObserveDeadState));
            Patch(AccessTools.Method(SoldierType, "TrySetBool"), nameof(ObserveBool));
            Patch(AccessTools.Method(typeof(Animator), "CrossFadeInFixedTime",
                new[] { typeof(string), typeof(float), typeof(int), typeof(float) }), nameof(ObserveCrossfade));
            // No NGO clock or item-spawn transport; presentation and all death/turn decisions remain real.
            Patch(AccessTools.Method(SoldierType, "GetServerTime"), nameof(Clock));
            Patch(AccessTools.Method(assembly.GetType(Ns + "BlacksiteEquipmentAssets", true), "DropServer"), nameof(Skip));
            // Equipment/cargo/AI fan-out requires a mission and authored soldier; none is the capture/death decision.
            foreach (string name in new[] { "NotifyAttackedByEnemy", "DropCarriedDriveServer", "UpdatePoseFlagsServer", "ApplyReactionVisual" })
                Patch(AccessTools.Method(SoldierType, name), nameof(Skip));
            // The combat tick is an unrelated weapon controller requiring a mission, as in BatonDropChecks.
            Patch(AccessTools.Method(assembly.GetType(Ns + "BlacksiteCombatController", true), "TickServer"), nameof(Skip));
            // Vanilla hit audio/round teardown needs the game; soldier ApplyDamageServer and KillEnemy remain real.
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "KillEnemy"), nameof(Corpse));
            // Navigator release may publish a position; there is no transport peer in this fixture.
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            // Offline variables have no NetworkBehaviour ownership/dirty queue; preserve their callbacks above.
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            foreach (string name in new[] { "BlacksiteSoldierSpawnState", "BlacksitePredatorHold" })
            {
                Type valueType = assembly.GetType(Ns + name, true);
                harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(valueType), "Value"),
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMaskedVsSoldiersChecks), nameof(WriteVariable)).MakeGenericMethod(valueType)));
            }
            // Destruction has no NGO registration to unsubscribe, and the soldier has no spawned mission to notify.
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkObject), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(SoldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(RoundManager), "SpawnEnemyGameObject"), nameof(Spawn));
            Patch(AccessTools.Method(typeof(NetworkObjectReference), "TryGet", new[] { typeof(NetworkObject).MakeByRefType(), typeof(NetworkManager) }), nameof(Resolve));
            Patch(AccessTools.Method(typeof(NetworkObject), "Despawn"), nameof(Despawn));
            // Sees aims at the member's head, GetThreatLookTransform (the eye Soldier binds as _headAnchor). On the All
            // path HandoffChecks' boundary (EstablishSoldierBoundaries, HandoffChecks.cs:118) is still installed on the
            // shared Harmony and answers every soldier's look with his root, so the sight line would end at his feet -
            // on the floor's top face once he stands at Origin.y, where the linecast hits MaskedFloor. That boundary is
            // lifted for this world and reinstalled by Dispose, so every row reads the production look, as the focused
            // Masked group does.
            lookMethod = AccessTools.Method(SoldierType, "GetThreatLookTransform");
            var lookPatches = Harmony.GetPatchInfo(lookMethod);
            if (lookPatches != null)
            {
                foreach (var patch in lookPatches.Prefixes) liftedLook.Add(new KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>(HarmonyPatchType.Prefix, patch));
                foreach (var patch in lookPatches.Postfixes) liftedLook.Add(new KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>(HarmonyPatchType.Postfix, patch));
                foreach (var patch in lookPatches.Transpilers) liftedLook.Add(new KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>(HarmonyPatchType.Transpiler, patch));
                foreach (var patch in lookPatches.Finalizers) liftedLook.Add(new KeyValuePair<HarmonyPatchType, HarmonyLib.Patch>(HarmonyPatchType.Finalizer, patch));
                foreach (var lifted in liftedLook) harmony.Unpatch(lookMethod, lifted.Value.PatchMethod);
            }

            NetManager = Make("MaskedNetcode").AddComponent<NetworkManager>();
            var round = Make("MaskedRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            Manager = Make("MaskedRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, Manager);
            Manager.SpawnedEnemies = new List<EnemyAI>();
            Manager.storedPathCorners = new Vector3[256];
            var network = Make("MaskedNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var floor = Make("MaskedFloor"); floor.layer = 11; floor.transform.position = Origin - Vector3.up * .1f;
            floor.AddComponent<BoxCollider>().size = new Vector3(150f, .2f, 150f);
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = floor.transform.localToWorldMatrix,
                    size = new Vector3(150f, .2f, 150f), area = 0 }
            }, new Bounds(Origin, new Vector3(155f, 10f, 155f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "fixture floor must bake a real NavMesh");
            owned.Add(data); navMesh = NavMesh.AddNavMeshData(data);
            // A private log sink observes the actual production Info line without depending on global listeners.
            logSource = Activator.CreateInstance(logField.FieldType, "S9MaskedNative");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType, AccessTools.Method(typeof(BlacksiteMaskedVsSoldiersChecks), nameof(CaptureLog)));
            logEvent.AddEventHandler(logSource, logHandler);
        }

        internal GameObject Make(string name)
        {
            var go = new GameObject(name); owned.Add(go); return go;
        }

        private void Identity(EnemyAI enemy)
        {
            var net = enemy.GetComponent<NetworkObject>() ?? enemy.gameObject.AddComponent<NetworkObject>();
            // Seed a received spawned identity without starting NGO; production reads the genuine component fields.
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, nextId++);
            AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(net, true);
            AccessTools.Property(typeof(NetworkBehaviour), "IsSpawned").SetValue(enemy, true);
            NetworkObjects.Add(net.NetworkObjectId, net);
            enemy.isOutside = true; enemy.stunNormalizedTimer = -1f; enemy.ventAnimationFinished = true;
            enemy.agent = enemy.gameObject.AddComponent<NavMeshAgent>();
            Check(enemy.agent.Warp(enemy.transform.position), "fixture actor must stand on the floor NavMesh");
            enemy.eye = Make(enemy.name + "Eye").transform;
            enemy.eye.SetParent(enemy.transform, false); enemy.eye.localPosition = Vector3.up;
            enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState() };
        }

        internal EnemyType EnemyType(string name, int max)
        {
            var type = ScriptableObject.CreateInstance<EnemyType>(); owned.Add(type);
            type.enemyName = name; type.MaxCount = max; type.enemyPrefab = Make(name + "Prefab");
            type.enemyPrefab.SetActive(false);
            type.enemyPrefab.AddComponent<NetworkObject>();
            type.enemyPrefab.AddComponent<FixtureMasked>();
            type.audioClips = new AudioClip[3];
            return type;
        }

        internal MaskedPlayerEnemy Masked(string name, EnemyType type, Vector3 position)
        {
            var go = Make(name); go.transform.position = position;
            var masked = go.AddComponent<FixtureMasked>(); Identity(masked);
            masked.enemyType = type;
            masked.creatureSFX = go.AddComponent<AudioSource>(); masked.creatureVoice = masked.creatureSFX;
            masked.creatureAnimator = go.AddComponent<Animator>();
            var controller = new AnimatorController(); owned.Add(controller);
            controller.AddParameter("killing", AnimatorControllerParameterType.Bool); controller.AddLayer("Base");
            owned.Add(controller.layers[0].stateMachine);
            masked.creatureAnimator.runtimeAnimatorController = controller;
            masked.creatureAnimator.Rebind(); masked.creatureAnimator.Update(0f);
            masked.maskEyesGlow = new[] { go.AddComponent<MeshRenderer>() };
            masked.maskEyesGlowLight = go.AddComponent<Light>();
            masked.maskFloodParticle = go.AddComponent<ParticleSystem>();
            masked.maskFloodParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Set(masked, "enemyEnabled", true); Set(masked, "timeAtLastUsingEntrance", Time.realtimeSinceStartup - 10f);
            Manager.SpawnedEnemies.Add(masked);
            return masked;
        }

        internal EnemyAI Soldier(string name, Vector3 position)
        {
            var go = Make(name); go.transform.position = position;
            var soldier = (EnemyAI)go.AddComponent(SoldierType); Identity(soldier);
            soldier.enemyHP = 10;
            var body = Make(name + "Body"); body.transform.SetParent(go.transform, false); body.AddComponent<SkinnedMeshRenderer>();
            var helmet = Make(name + "Helmet"); helmet.transform.SetParent(go.transform, false); helmet.AddComponent<MeshRenderer>();
            helmet.AddComponent<BoxCollider>();
            Set(soldier, "_helmetLight", helmet.AddComponent<Light>());
            soldier.creatureVoice = go.AddComponent<AudioSource>();
            soldier.creatureVoice.pitch = .87f;
            Set(soldier, "_voiceSource", soldier.creatureVoice);
            Invoke(Prop(soldier, "Navigator"), "Bind", soldier.agent);
            Set(soldier, "_headAnchor", soldier.eye);
            int index = member++; Set(soldier, "_index", index); Set(soldier, "_initialized", true);
            var variable = Get(soldier, "_spawnState"); var state = Prop(variable, "Value");
            Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
            Set(state, "Equipment", (byte)2); Set(state, "Health", 10); Set(variable, "m_InternalValue", state);
            // Awake/OnNetworkSpawn are absent; bind the same real spawn-state subscriber that a spawned soldier uses.
            var changed = AccessTools.Field(variable.GetType(), "OnValueChanged");
            changed.SetValue(variable, Delegate.CreateDelegate(changed.FieldType, soldier, AccessTools.Method(SoldierType, "OnSpawnStateChanged")));
            Call(Bridge, "Register", soldier);
            return soldier;
        }

        internal void WithBatonPresentation(EnemyAI soldier)
        {
            // A real native Animator/controller, with the two death destinations and an observable Dead bool.
            // The authored model/asset load is not needed to exercise the compiled presentation writers.
            var visual = Make(soldier.name + "Rig"); visual.transform.SetParent(soldier.transform, false);
            var controller = new AnimatorController(); owned.Add(controller);
            controller.AddLayer("Base");
            foreach (string parameter in new[] { "Dead", "Carrying", "CarryTwoHanded" })
                controller.AddParameter(parameter, AnimatorControllerParameterType.Bool);
            var machine = controller.layers[0].stateMachine; owned.Add(machine);
            var clip = new AnimationClip(); owned.Add(clip);
            clip.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, 1f, 0f));
            foreach (string name in new[] { "StandingPatrol", "Death", "BatonDead" })
            {
                var state = machine.AddState(name); state.motion = clip; owned.Add(state);
                if (name == "StandingPatrol") machine.defaultState = state;
            }
            var animator = visual.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind(); animator.Play("StandingPatrol", 0, .35f); animator.Update(0f);
            Check(animator.isInitialized && animator.GetCurrentAnimatorStateInfo(0).IsName("StandingPatrol")
                && !animator.GetBool("Dead"), "presentation control must start alive in StandingPatrol");
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            soldier.creatureAnimator = animator; Set(soldier, "_animator", animator);
            Set(soldier, "_rigBinding", soldier.gameObject.AddComponent(SoldierType.Assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true)));
            Set(soldier, "_batonAnimator", controller); Set(soldier, "_batonAnimation", "StandingPatrol");
            Set(soldier, "_batonHand", visual.transform); Set(soldier, "_batonHip", visual.transform);
            var baton = Make(soldier.name + "Baton"); baton.transform.SetParent(visual.transform, false);
            Set(soldier, "_batonModel", baton);
            // No live equip cue is due. Keep the empty effect host separate so lifecycle model visibility
            // cannot start the unrelated authored audio/asset loader in this offline presentation fixture.
            var effects = Make(soldier.name + "BatonEffects"); effects.transform.SetParent(visual.transform, false);
            effects.SetActive(false);
            Set(soldier, "_batonEffects", effects.AddComponent(SoldierType.Assembly.GetType(Ns + "BlacksiteBatonEffects", true)));
            var variable = Get(soldier, "_spawnState"); var spawn = Prop(variable, "Value");
            Set(spawn, "Equipment", (byte)1); Set(variable, "m_InternalValue", spawn);
            Set(Get(soldier, "_animationRoleSpeed"), "m_InternalValue", Invoke(soldier, "GetRoleMoveSpeed"));
            Presentations.Add(animator, new PresentationTrace());
        }

        internal void Present(EnemyAI soldier)
        {
            // Full EnemyAI.Update needs the live game; these are the actual next-frame presentation owners.
            Set(soldier, "_lastPosition", soldier.transform.position);
            Invoke(soldier, "TickPresentationLod");
            Invoke(soldier, "UpdateAnimation");
            Invoke(soldier, "UpdateEquipmentPresentation");
            Invoke(soldier, "RestoreGuardTraversalController");
            Invoke(soldier, "AlignRopeHands");
        }

        internal int DeathCount(EnemyAI soldier) => Deaths.TryGetValue(soldier, out int count) ? count : 0;
        internal int DeadPresentationCount(EnemyAI soldier) => DeadPresentations.TryGetValue(soldier, out int count) ? count : 0;
        internal bool SpawnedFor(EnemyAI soldier) => (bool)Invoke(AccessTools.Field(MaskedHooks, "SpawnedFor").GetValue(null), "Contains", soldier);
        internal int Lines(string fragment, string category = null)
        {
            int count = 0;
            foreach (string line in InfoLines)
                if (line.Contains(fragment) && (category == null || line.Contains(category))) count++;
            return count;
        }
        internal int CapLines => Lines("Further skips this round are not logged.");

        internal void Rendered(EnemyAI soldier, bool enabled, string label)
        {
            var renderers = soldier.GetComponentsInChildren<Renderer>(true);
            Check(renderers.Length == 2, label + ": body and helmet controls must both exist");
            foreach (var renderer in renderers)
                Check(renderer.enabled == enabled, label + ": every soldier renderer must be " + (enabled ? "visible" : "hidden"));
        }

        internal void Converted(EnemyAI soldier, ulong maskedId, string label)
        {
            Check(DeathCount(soldier) == 0 && DeadPresentationCount(soldier) == 0,
                label + ": conversion must bypass ordinary KillEnemy and HandleDeadState");
            Check(Dead(soldier) && (bool)Prop(soldier, "IsConverted") && (ulong)Prop(soldier, "ConvertedIntoId") == maskedId
                && soldier.enemyHP == 0 && (int)Prop(soldier, "ReplicatedHealth") == 0,
                label + ": converted/dead/zero health and the risen Masked identity must agree");
            Check(Prop(soldier, "EffectiveLifecycle").ToString() == "Converted" && soldier.NetworkObject.IsSpawned,
                label + ": hidden Converted soldier must remain spawned");
            Rendered(soldier, false, label);
            Check(!soldier.agent.enabled && !soldier.creatureVoice.isPlaying && soldier.creatureVoice.pitch == 1f
                && !((Light)Get(soldier, "_helmetLight")).enabled, label + ": converted body must stop movement, voice and light");
            foreach (var collider in soldier.GetComponentsInChildren<Collider>(true))
                Check(!collider.enabled, label + ": converted soldier must have no collision");
            if (soldier.creatureAnimator != null)
            {
                var animator = soldier.creatureAnimator;
                var trace = Presentations[animator];
                Check(!animator.enabled, label + ": converted animator must be disabled before the next presentation frame");
                for (int frame = 0; frame < 3; frame++)
                {
                    Present(soldier);
                    // A late identity/runtime retry must not kick-start this disabled controller either.
                    Invoke(soldier, "KickstartAnimator");
                    Check(!animator.enabled, label + ": converted animator must remain disabled after presentation");
                    Check(trace.DeadWrites == 0 && !animator.GetBool("Dead"), label + ": converted presentation must never write Dead=true");
                    Check(trace.DeathCrossfades == 0 && !animator.IsInTransition(0)
                        && animator.GetCurrentAnimatorStateInfo(0).IsName("StandingPatrol"),
                        label + ": converted presentation must never issue a death/BatonDead crossfade");
                    Check(animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms,
                        label + ": converted equipment must not force AlwaysAnimate");
                }
            }
        }

        internal void Released(MaskedPlayerEnemy masked, EnemyAI soldier, string label)
        {
            Check(!Held(soldier, masked), label + ": replicated hold must be released");
            Call(MaskedHooks, "AfterUpdate", masked);
            Check(!(bool)Get(masked, "inKillAnimation") && !masked.inSpecialAnimation && !masked.creatureAnimator.GetBool("killing"),
                label + ": captor must leave the vanilla kill presentation");
        }

        internal void Aborted(MaskedPlayerEnemy masked, EnemyAI soldier, string reason, int spawnsBefore, int logsBefore)
        {
            Check(!Dead(soldier) && !soldier.isEnemyDead && !(bool)Prop(soldier, "ReplicatedDead")
                && !(bool)Prop(soldier, "IsConverted") && soldier.enemyHP == 10 && (int)Prop(soldier, "ReplicatedHealth") == 10
                && DeathCount(soldier) == 0 && DeadPresentationCount(soldier) == 0 && !SpawnedFor(soldier),
                "abort " + reason + ": prey must remain alive at unchanged health without death or a conversion latch");
            Check(Spawns.Count == spawnsBefore
                && Lines("event=abort reason=" + reason, "[UAT][Masked]") == logsBefore + 1,
                "abort " + reason + ": no Masked may spawn and exactly one reasoned UAT abort must be emitted");
            Released(masked, soldier, "abort " + reason);
            Rendered(soldier, true, "abort " + reason);
        }

        internal void ReceiveConverted(EnemyAI soldier, ulong maskedId, bool initialSnapshot)
        {
            var variable = Get(soldier, "_spawnState");
            var state = Prop(variable, "Value");
            Set(state, "IsDead", true); Set(state, "IsConverted", true); Set(state, "ConvertedIntoId", maskedId); Set(state, "Health", 0);
            if (initialSnapshot)
            {
                // NGO has received the initial value before OnNetworkSpawn applies this same production entry.
                Set(variable, "m_InternalValue", state);
                Invoke(soldier, "ApplySpawnState", state, false);
            }
            else AccessTools.Property(variable.GetType(), "Value").SetValue(variable, state);
        }
        internal bool Dead(EnemyAI soldier) => soldier.isEnemyDead && (bool)Prop(soldier, "ReplicatedDead");
        internal bool Held(EnemyAI soldier, MaskedPlayerEnemy masked) => (bool)Invoke(soldier, "PredatorHeldBy", masked.NetworkObjectId);
        internal void Tick() => Call(MaskedHooks, "TickServer");
        internal void Age(MaskedPlayerEnemy masked, float elapsed)
        {
            // Move only the stored start clock; the real host step makes every timing and death decision.
            var grabs = (IDictionary)AccessTools.Field(MaskedHooks, "Grabs").GetValue(null);
            object record = grabs[masked]; Set(record, "StartedAt", Time.time - elapsed); grabs[masked] = record;
        }
        internal void Grab(MaskedPlayerEnemy masked, EnemyAI soldier)
        {
            Check((bool)Call(MaskedHooks, "Grab", masked, soldier), "contact must capture a living configured soldier");
            Check(Held(soldier, masked), "replicated predator hold must name its actual Masked captor");
        }
        internal MaskedPlayerEnemy Finish(MaskedPlayerEnemy masked, EnemyAI soldier)
        {
            ExpectedSpawnSoldier = soldier;
            int before = Spawns.Count;
            Grab(masked, soldier); Age(masked, 3f); Tick();
            Check(Spawns.Count == before + 1, "host step must spawn one Masked at 3.0 s");
            var risen = Spawns[before];
            Converted(soldier, risen.NetworkObjectId, "completed turn");
            Released(masked, soldier, "completed turn");
            return risen;
        }
        // #1788 W4-S1 HELD_STILL: lifts one Setup boundary for the row whose subject it is.
        internal void Unskip(MethodBase method)
        {
            Check(method != null, "missing fixture boundary to lift");
            harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
        }
        // #1788 W4-S1 HELD_STILL: a row's own actors join this world's teardown, destroyed under its boundaries.
        internal void Own(Object item) => owned.Add(item);

        public void Dispose()
        {
            Server = true;
            try { Call(Bridge, "Reset"); }
            finally
            {
                if (logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
                logField.SetValue(null, oldLog);
                for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
                if (navMesh.valid) navMesh.Remove();
                AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
                AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
                harmony.UnpatchSelf();
                foreach (var lifted in liftedLook)
                {
                    var patch = lifted.Value;
                    var method = new HarmonyMethod(patch.PatchMethod, patch.priority, patch.before, patch.after, patch.debug);
                    var owner = new Harmony(patch.owner);
                    if (lifted.Key == HarmonyPatchType.Prefix) owner.Patch(lookMethod, prefix: method);
                    else if (lifted.Key == HarmonyPatchType.Postfix) owner.Patch(lookMethod, postfix: method);
                    else if (lifted.Key == HarmonyPatchType.Transpiler) owner.Patch(lookMethod, transpiler: method);
                    else owner.Patch(lookMethod, finalizer: method);
                }
                liftedLook.Clear();
            }
        }
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        world = new World(assembly, parent);
        try
        {
            world.Setup(assembly);
            Type hooks = world.MaskedHooks;
            var type = world.EnemyType("S9Masked", 2);
            var masked = world.Masked("MaskedCaptor", type, world.Origin);
            var soldier = world.Soldier("MaskedPrey", world.Origin + Vector3.forward * 5f);
            world.WithBatonPresentation(soldier);
            Check((bool)Call(world.Bridge, "Living", soldier), "selection control must be a living configured participant");
            Physics.SyncTransforms();
            Check((bool)Call(hooks, "MayAcquire", masked, soldier), "45 degree / 60 m sight must admit the visible soldier with no player target");
            masked.targetPlayer = world.Make("PlayerTarget").AddComponent<FixturePlayer>(); masked.currentBehaviourStateIndex = 1;
            Check(!(bool)Call(hooks, "MayAcquire", masked, soldier), "a Masked chasing a player must not acquire a soldier");
            masked.targetPlayer = null; masked.currentBehaviourStateIndex = 0;
            soldier.transform.position = world.Origin + Vector3.forward * 61f;
            Check(!(bool)Call(hooks, "MayAcquire", masked, soldier), "a soldier beyond 60 m must not be acquired");
            soldier.transform.position = world.Origin + Vector3.right * 5f;
            Check(!(bool)Call(hooks, "MayAcquire", masked, soldier), "a soldier outside the 45 degree cone must not be acquired");
            soldier.transform.position = world.Origin + Vector3.forward * 5f;
            var wall = world.Make("SightBlocker"); wall.layer = 11; wall.transform.position = world.Origin + new Vector3(0f, 1f, 2.5f);
            wall.AddComponent<BoxCollider>().size = new Vector3(2f, 3f, .2f); Physics.SyncTransforms();
            Check(!(bool)Call(hooks, "MayAcquire", masked, soldier), "a wall must occlude the soldier through vanilla sight raycasts");
            wall.SetActive(false); Physics.SyncTransforms();
            Call(hooks, "AfterInterval", masked, false);
            Check(!(bool)Call(hooks, "MayAcquire", masked, soldier), "a suppressed interval must refuse acquisition within one second");
            var suppressed = (IDictionary)AccessTools.Field(hooks, "RouteSuppressedAt").GetValue(null);
            suppressed[masked] = Time.time - 1.01f;
            Check((bool)Call(hooks, "MayAcquire", masked, soldier), "the route suppression must expire after one second");
            Call(hooks, "AfterInterval", masked, true);
            Debug.Log("PASS Masked selection (#1702 S9): visible configured prey accepted; player chase, range, cone, wall and suppressed interval refused; suppression expires.");

            world.Rendered(soldier, true, "R1 living control");
            world.ExpectedSpawnSoldier = soldier;
            world.Grab(masked, soldier);
            masked.transform.position += Vector3.right + Vector3.up * .2f;
            Call(hooks, "AfterUpdate", masked);
            Vector3 heldPosition = masked.transform.position + masked.transform.forward * .7f;
            Check(Vector3.Distance(soldier.transform.position, heldPosition) < .001f
                && Quaternion.Angle(soldier.transform.rotation, Quaternion.LookRotation(-masked.transform.forward)) < .1f,
                "AfterUpdate must pose the held soldier 0.7 m ahead, facing the captor");
            Check((bool)Get(masked, "inKillAnimation") && masked.inSpecialAnimation && masked.creatureAnimator.GetBool("killing"),
                "capture must present the real kill-animation flags and Animator killing bool");
            world.Age(masked, 2.999f); world.Tick();
            Check(!world.Dead(soldier) && !(bool)Prop(soldier, "IsConverted") && world.DeathCount(soldier) == 0
                && world.Spawns.Count == 0 && world.Held(soldier, masked), "R1: 2.999 s must leave the living soldier held without a spawn");
            world.Rendered(soldier, true, "R1 before deadline");
            Vector3 exact = soldier.transform.position;
            float soldierYaw = soldier.transform.eulerAngles.y;
            Check(NavMesh.SamplePosition(exact, out var nearby, .5f, NavMesh.AllAreas)
                && Vector3.Distance(exact, nearby.position) > .05f, "R2: exact-position control must differ from its nearby NavMesh sample");
            int projectLines = world.Lines("event=project", "[UAT][Masked]");
            world.Age(masked, 3f); world.Tick();
            Check(world.Spawns.Count == 1, "R1: 3.0 s must spawn exactly one Masked");
            var risen = world.Spawns[0];
            world.Converted(soldier, risen.NetworkObjectId, "R1");
            world.Released(masked, soldier, "R1");
            world.Tick(); world.Tick();
            soldier.KillEnemy();
            world.Converted(soldier, risen.NetworkObjectId, "R1 later tick/kill");
            Check(world.Lines("Soldier " + Prop(soldier, "MemberIndex") + " turned by a Masked") == 1,
                "R1: the host must report the turn once, not another ordinary death");
            Debug.Log("PASS Masked R1 turn (#1788 S3 A1): alive and visible at 2.999 s; dead+converted/HP0 at 3.0 s, no ordinary death presentation, body hidden immediately, hold released, later kill inert; subsequent real animation/equipment passes keep the animator disabled, Dead=false, no death crossfade and culling unchanged.");

            Check(risen != null && risen.NetworkObject.IsSpawned && risen.enemyType == type && risen.removedPowerLevel
                && Vector3.Distance(risen.transform.position, exact) < .001f
                && Mathf.Abs(Mathf.DeltaAngle(risen.transform.eulerAngles.y, soldierYaw)) < .1f
                && Mathf.Abs(Mathf.DeltaAngle(risen.transform.eulerAngles.y, masked.transform.eulerAngles.y)) > 170f,
                "R2: one live Masked of the killer's type must use the EXACT soldier position and SOLDIER yaw without a power debit");
            Check(world.SpawnedFor(soldier) && world.Lines("event=project", "[UAT][Masked]") == projectLines,
                "R2: only a resolved spawn may latch conversion; an in-range exact position must not log projection");
            Check(!(bool)Call(hooks, "TryConvert", masked, soldier) && world.Spawns.Count == 1,
                "R2: repeated ticks and direct conversion reentry must not duplicate the Masked");
            Debug.Log("PASS Masked R2 exact spawn (#1788 S3 A3/A4): one killer-type Masked at exact soldier position and yaw; no early latch, no projection, removedPowerLevel set, no duplicate; teardown checked by reset row.");

            var stunned = world.Masked("StunnedCaptor", type, world.Origin + Vector3.left * 5f);
            var rescued = world.Soldier("RescuedPrey", stunned.transform.position + Vector3.forward);
            world.Grab(stunned, rescued); world.Age(stunned, 2.5f); stunned.stunNormalizedTimer = 1f;
            world.Tick(); Call(hooks, "AfterUpdate", stunned);
            Check(!world.Dead(rescued) && world.DeathCount(rescued) == 0 && !world.Held(rescued, stunned)
                && !stunned.creatureAnimator.GetBool("killing") && world.Spawns.Count == 1,
                "a stun before 3 s must release living prey, end presentation and never spawn");
            Debug.Log("PASS Masked stun rescue (#1702 S9): stun at 2.5 s releases a living soldier, clears killing presentation and spawns nothing.");

            var projectedType = world.EnemyType("S3ProjectedMasked", 2);
            var projector = world.Masked("ProjectedCaptor", projectedType, world.Origin + Vector3.left * 10f);
            var projectedPrey = world.Soldier("ProjectedPrey", projector.transform.position + Vector3.forward);
            world.ExpectedSpawnSoldier = projectedPrey;
            world.Grab(projector, projectedPrey);
            projectedPrey.transform.position += Vector3.up * 1.25f;
            Vector3 offMesh = projectedPrey.transform.position;
            bool outsideExactSearch = !NavMesh.SamplePosition(offMesh, out _, .5f, NavMesh.AllAreas);
            bool insideProjectionSearch = NavMesh.SamplePosition(offMesh, out var projected, 3f, NavMesh.AllAreas);
            Check(outsideExactSearch && insideProjectionSearch,
                "R3: projection control must be beyond 0.5 m but within the real 3 m NavMesh search");
            projectLines = world.Lines("event=project", "[UAT][Masked]");
            world.Age(projector, 3f); world.Tick();
            var projectedRisen = world.Spawns[world.Spawns.Count - 1];
            world.Converted(projectedPrey, projectedRisen.NetworkObjectId, "R3");
            world.Released(projector, projectedPrey, "R3");
            Check(Vector3.Distance(projectedRisen.transform.position, projected.position) < .001f
                && Vector3.Distance(projectedRisen.transform.position, offMesh) > .5f
                && world.Lines("event=project", "[UAT][Masked]") == projectLines + 1,
                "R3: off-mesh conversion must use the projected point and emit exactly one project event");
            Debug.Log("PASS Masked R3 projection (#1788 S3 A4): real NavMesh rejects 0.5 m and accepts 3 m; turn uses projected point and logs one project event.");

            var cappedType = world.EnemyType("S9CappedMasked", 3);
            var capped = world.Masked("CappedCaptor", cappedType, world.Origin + Vector3.right * 10f);
            var capA = world.Finish(capped, world.Soldier("CappedPreyA", capped.transform.position + Vector3.forward));
            world.Finish(capped, world.Soldier("CappedPreyB", capped.transform.position + Vector3.forward));
            var retryPrey = world.Soldier("CapRetryPrey", capped.transform.position + Vector3.forward);
            int beforeAbort = world.Spawns.Count;
            int abortLines = world.Lines("event=abort reason=cap", "[UAT][Masked]");
            world.Grab(capped, retryPrey); world.Age(capped, 3f); world.Tick();
            world.Aborted(capped, retryPrey, "cap", beforeAbort, abortLines);
            var stillCapped = world.Soldier("StillCappedPrey", capped.transform.position + Vector3.forward);
            abortLines = world.Lines("event=abort reason=cap", "[UAT][Masked]");
            world.Grab(capped, stillCapped); world.Age(capped, 3f); world.Tick();
            world.Aborted(capped, stillCapped, "cap", beforeAbort, abortLines);
            Check(world.CapLines == 1, "R4: two cap aborts after two turned prey must print the MaxCount Info line only once this round");
            capA.isEnemyDead = true; // The live count loses one Masked; keep the same prey and its real failed attempt.
            world.Finish(capped, retryPrey);
            Check(world.Spawns.Count == beforeAbort + 1 && world.SpawnedFor(retryPrey),
                "R4: a fresh grab of the same soldier must convert once capacity is free");
            Debug.Log("PASS Masked R4 cap abort/retry (#1788 S3 A3): two turned prey fill MaxCount; subsequent grabs release living HP10 prey, no latch/spawn, abort=cap and one Info line; the same prey turns when a live slot frees.");

            var failureType = world.EnemyType("S3FailureMasked", 2);
            var failureCaptor = world.Masked("FailureCaptor", failureType, world.Origin + Vector3.right * 20f);
            var stranded = world.Soldier("NoNavMeshPrey", failureCaptor.transform.position + Vector3.forward);
            world.Grab(failureCaptor, stranded);
            stranded.transform.position = world.Origin + Vector3.right * 200f;
            Physics.SyncTransforms();
            Check(!NavMesh.SamplePosition(stranded.transform.position, out _, 10f, NavMesh.AllAreas)
                && !Physics.Raycast(stranded.transform.position + Vector3.up * .15f, Vector3.down, 50f, 1 << 11),
                "R5: abort control must have neither NavMesh nor ground beneath it");
            beforeAbort = world.Spawns.Count; abortLines = world.Lines("event=abort reason=navmesh", "[UAT][Masked]");
            world.Age(failureCaptor, 3f); world.Tick();
            world.Aborted(failureCaptor, stranded, "navmesh", beforeAbort, abortLines);
            Debug.Log("PASS Masked R5 navmesh abort (#1788 S3 A3): no mesh or ground yields abort=navmesh, no spawn/latch/death and living released HP10 prey.");

            var disconnected = world.Soldier("NetworkAbortPrey", failureCaptor.transform.position + Vector3.forward);
            world.Grab(failureCaptor, disconnected);
            world.Listening = false;
            beforeAbort = world.Spawns.Count; abortLines = world.Lines("event=abort reason=network", "[UAT][Masked]");
            int identitiesBefore = world.NetworkObjects.Count;
            world.Age(failureCaptor, 3f); world.Tick();
            world.Aborted(failureCaptor, disconnected, "network", beforeAbort, abortLines);
            Check(world.NetworkObjects.Count == identitiesBefore, "R6: a non-listening network must not leave a stray spawned object");
            world.Listening = true;
            Debug.Log("PASS Masked R6 network abort (#1788 S3 A3): non-listening NGO yields abort=network before spawning or converting; living HP10 prey released, no latch or stray object.");

            world.Server = false;
            foreach (bool initialSnapshot in new[] { false, true })
            {
                var peer = world.Soldier(initialSnapshot ? "LateJoinConverted" : "ClientConverted", world.Origin + Vector3.back * 15f);
                world.WithBatonPresentation(peer);
                if (initialSnapshot) Set(peer, "_initialized", false);
                world.Rendered(peer, true, "R7 visible control");
                world.ReceiveConverted(peer, risen.NetworkObjectId, initialSnapshot);
                Check(world.DeathCount(peer) == 0, "R7: replicated converted state must bypass ordinary KillEnemy");
                world.Converted(peer, risen.NetworkObjectId, initialSnapshot ? "R7 initial snapshot" : "R7 callback");
                peer.KillEnemy();
                world.Converted(peer, risen.NetworkObjectId, "R7 later vanilla kill");
            }
            world.Server = true;
            Debug.Log("PASS Masked R7 replicated precedence (#1788 S3 A2): non-authority change callback and initial ApplySpawnState snapshot apply IsDead+IsConverted+id as hidden Converted, never ordinary death; later KillEnemy and real presentation passes keep the animator disabled, Dead=false, no death crossfade and culling unchanged.");

            var ordinary = world.Soldier("OrdinaryDeadPrey", failureCaptor.transform.position + Vector3.forward);
            world.WithBatonPresentation(ordinary);
            world.Grab(failureCaptor, ordinary);
            beforeAbort = world.Spawns.Count;
            ordinary.KillEnemy(); ordinary.KillEnemy();
            world.Tick(); world.Released(failureCaptor, ordinary, "R8 ordinary death");
            Check(world.Dead(ordinary) && !(bool)Prop(ordinary, "IsConverted") && (ulong)Prop(ordinary, "ConvertedIntoId") == 0UL
                && world.DeathCount(ordinary) == 1 && world.DeadPresentationCount(ordinary) == 1
                && Prop(ordinary, "EffectiveLifecycle").ToString() == "Dead" && world.Spawns.Count == beforeAbort,
                "R8: an ordinary kill during a grab must die once through HandleDeadState, remain Dead rather than Converted and never spawn a Masked");
            world.Rendered(ordinary, true, "R8 ordinary corpse");
            world.Present(ordinary);
            ordinary.creatureAnimator.Update(.02f);
            Check(ordinary.creatureAnimator.enabled && ordinary.creatureAnimator.GetBool("Dead")
                && world.Presentations[ordinary.creatureAnimator].DeadWrites > 0,
                "R8: ordinary death must retain its enabled animator and Dead=true");
            Check(world.Presentations[ordinary.creatureAnimator].DeathCrossfades == 1
                && ordinary.creatureAnimator.IsInTransition(0)
                && ordinary.creatureAnimator.GetNextAnimatorStateInfo(0).IsName("BatonDead")
                && ordinary.creatureAnimator.cullingMode == AnimatorCullingMode.AlwaysAnimate,
                "R8: ordinary baton death must still crossfade to BatonDead and force AlwaysAnimate");
            Debug.Log("PASS Masked R8 ordinary death (#1788 S3 A4): a non-Masked kill during a grab enters vanilla death and HandleDeadState once, releases the hold, remains rendered Dead and never converts; the next real presentation pass keeps the animator enabled, Dead=true and the BatonDead crossfade with AlwaysAnimate.");

            var pending = world.Masked("ResetCaptor", type, world.Origin + Vector3.back * 5f);
            var pendingPrey = world.Soldier("ResetPrey", pending.transform.position + Vector3.forward);
            world.Grab(pending, pendingPrey); world.Age(pending, 2f);
            Call(hooks, "AfterInterval", masked, false);
            var spawnedObjects = new List<GameObject>();
            foreach (var spawn in world.Spawns) spawnedObjects.Add(spawn.gameObject);
            int despawnsBefore = world.Despawns;
            Call(world.Escalation, "ResetRunState", true);
            foreach (var spawnedObject in spawnedObjects)
                Check(spawnedObject != null, "deferred departure must retain converted Masked until the vanilla sweep");
            Call(world.Escalation, "CompleteDeferredTeardown", "S3 native fixture");
            foreach (var spawnedObject in spawnedObjects)
                Check(spawnedObject == null, "R2: registered converted Masked must be destroyed by real deferred teardown");
            foreach (var spawn in world.Spawns)
                Check(!world.Manager.SpawnedEnemies.Contains(spawn), "reset must remove every converted Masked from the live registry");
            Check(world.Despawns == despawnsBefore + spawnedObjects.Count, "reset must despawn each registered conversion exactly once");
            Check(!world.SpawnedFor(soldier), "reset must clear the prior round's per-soldier conversion latch");
            Check(!world.Held(pendingPrey, pending), "Blacksite reset must release the pending soldier hold");
            foreach (var enemy in world.Manager.SpawnedEnemies)
                if (enemy is MaskedPlayerEnemy captor)
                    Check(!(bool)Get(captor, "inKillAnimation") && !captor.inSpecialAnimation && !captor.creatureAnimator.GetBool("killing"),
                        "no Masked may retain a kill pose after Blacksite reset");
            world.Tick();
            Check(!world.Dead(pendingPrey) && world.DeathCount(pendingPrey) == 0, "reset must cancel a pending kill");
            var nextPrey = world.Soldier("NextRoundPrey", masked.transform.position + masked.transform.forward * 5f);
            Physics.SyncTransforms();
            Check((bool)Call(hooks, "MayAcquire", masked, nextPrey), "reset must permit immediate acquisition after a suppressed interval");
            // Three original same-type captors remain in this isolated scene; leave capacity for the new round's conversion.
            type.MaxCount = 4;
            int priorSpawns = world.Spawns.Count;
            var nextRisen = world.Finish(masked, nextPrey);
            Check(world.Spawns.Count == priorSpawns + 1 && nextRisen.NetworkObject.IsSpawned && nextRisen.enemyType == type,
                "a fresh soldier must complete capture and conversion after reset");
            cappedType.MaxCount = 1;
            var nextCappedPrey = world.Soldier("NextRoundCappedPrey", capped.transform.position + Vector3.forward);
            beforeAbort = world.Spawns.Count; abortLines = world.Lines("event=abort reason=cap", "[UAT][Masked]");
            world.Grab(capped, nextCappedPrey); world.Age(capped, 3f); world.Tick();
            world.Aborted(capped, nextCappedPrey, "cap", beforeAbort, abortLines);
            Check(world.CapLines == 2, "the next round must be allowed its own cap skip line");
            GameObject nextSpawn = nextRisen.gameObject;
            despawnsBefore = world.Despawns;
            Call(world.Escalation, "ResetRunState", true);
            Call(world.Escalation, "CompleteDeferredTeardown", "S3 next-round native fixture");
            Check(nextSpawn == null && world.Despawns == despawnsBefore + 1, "the next round's converted Masked must also be purged");
            Debug.Log("PASS Masked reset purge (#1702 S9): deferred reset despawns conversions, releases pending holds and ends every kill pose; immediate acquisition, fresh conversion and cap logging work next round.");

            world.Server = false;
            var client = world.Masked("ClientCaptor", type, world.Origin + Vector3.back * 10f);
            var clientPrey = world.Soldier("ClientPrey", client.transform.position + Vector3.forward);
            var player = world.Make("StalePlayerGrab").AddComponent<FixturePlayer>();
            client.inSpecialAnimationWithPlayer = player; player.inAnimationWithEnemy = client;
            player.isPlayerDead = true; client.inSpecialAnimation = true; Set(client, "inKillAnimation", true);
            Call(hooks, "AfterUpdate", client);
            Check(client.inSpecialAnimationWithPlayer == player, "a still-running player kill must retain its vanilla player reference");
            client.inSpecialAnimation = false; Set(client, "inKillAnimation", false); player.isPlayerDead = false;
            Call(hooks, "AfterUpdate", client);
            Check(client.inSpecialAnimationWithPlayer == player, "a live player still bound to this Masked must retain its reference");
            player.inAnimationWithEnemy = null;
            Call(hooks, "AfterUpdate", client);
            Check(client.inSpecialAnimationWithPlayer == null, "a finished grab must clear a live player no longer bound to this Masked on a client");
            client.inSpecialAnimationWithPlayer = player; player.inAnimationWithEnemy = client; player.isPlayerDead = true;
            Call(hooks, "AfterUpdate", client);
            Check(client.inSpecialAnimationWithPlayer == null, "a finished kill must clear its dead player reference on a client");
            Debug.Log("PASS Masked stale player cleanup (#1702 S9): client presentation preserves active/bound player grabs and clears finished dead or unbound references.");

            int before = world.Spawns.Count;
            Check(!(bool)Call(hooks, "Grab", client, clientPrey), "non-authority contact must refuse capture");
            world.Tick(); Call(world.Bridge, "UpdateRuntime");
            Check(!world.Held(clientPrey, client) && !world.Dead(clientPrey) && world.DeathCount(clientPrey) == 0
                && world.Spawns.Count == before,
                "non-authority must never hold, kill or convert the soldier");
            Debug.Log("PASS Masked client refusal (#1702 S9): Authority=false refuses Grab; TickServer and the runtime entry never hold, kill or spawn.");
        }
        finally
        {
            try { world.Dispose(); }
            finally { world = null; }
        }
    }

    // #1788 W2-S1 DEAD_SOLDIER_QUIET: a killed rifleman's combat ends in one step at the death, and his corpse,
    // once the death clip has played, stops taking the per-frame presentation pass - on the host, and on a late
    // joiner whose first replicated state already says IsDead. Before the fix the host's dead branch re-ran
    // TickServer(disabled) every frame (a [UAT][CombatDecision] reason=Disabled line every 2 s, still naming the
    // contact he died fighting as live) and every peer ran the whole presentation pass for every corpse.
    //
    // What runs, all production IL: the actual BlacksiteSoldierVanilla prefab and its animator, bound by the
    // production Start (BlacksiteMovingRifleChecks.CreateRifleman, the shared unspawned-host boundary); the
    // controller's own NotifyImmediateAttacker (the attacked-by-a-monster entry) for a live, acquired contact; the
    // production KillEnemy; and on every real 60 Hz frame for ten seconds after it, UpdateSpawned - all of Update
    // after its unspawned-NetworkObject return - for both corpses, while Unity advances their animators.
    //
    // Declared boundaries, none of them a death, combat or presentation decision:
    //   * vanilla EnemyAI.Update is entered every frame and answered here: unspawned and ownerless it would take
    //     the client position chase onto serverPosition (the origin). The row counts the entry production keeps.
    //   * IsServerAuthority answers host, except inside the late joiner's own calls - its Start, which applies the
    //     replicated state and so dies, and its UpdateSpawned. Unity's LateUpdate of that body runs outside the
    //     scope. Its pose flags are the stored value the host wrote for its own dead member.
    //   * NetworkVariable writes land in their stored value, GetServerTime is the frame clock, voices and squad
    //     reports are skipped, BlacksiteDiagnostics is on and its lines are captured.
    //   * the contact is an Eyeless Dog body (FixtureDog, no native AI) standing 8 m ahead.
    // Every counted step is an observing Harmony prefix: it records the frame and lets the method run.
    private static class DeadQuiet
    {
        internal const string Row = "DEAD_SOLDIER_QUIET";
        internal static readonly Dictionary<object, EnemyAI> Owners = new Dictionary<object, EnemyAI>();
        internal static readonly Dictionary<EnemyAI, Dictionary<string, List<int>>> Calls = new Dictionary<EnemyAI, Dictionary<string, List<int>>>();
        internal static readonly List<string> Lines = new List<string>();
        internal static bool ClientScope;

        internal static void Clear() { Owners.Clear(); Calls.Clear(); Lines.Clear(); ClientScope = false; }

        internal static List<int> Frames(EnemyAI soldier, string step)
            => Calls.TryGetValue(soldier, out var steps) && steps.TryGetValue(step, out var frames) ? frames : new List<int>();

        private static void Record(object key, string step)
        {
            if (key == null || !Owners.TryGetValue(key, out EnemyAI soldier)) return;
            if (!Calls.TryGetValue(soldier, out var steps)) Calls[soldier] = steps = new Dictionary<string, List<int>>();
            if (!steps.TryGetValue(step, out var frames)) steps[step] = frames = new List<int>();
            frames.Add(Time.frameCount);
        }

        private static void Step(object __instance, MethodBase __originalMethod) => Record(__instance, __originalMethod.Name);
        private static void PoseCapture(object __0) => Record(__0, "PoseCapture");
        private static void Propagation(object __instance) => Record(__instance, "WeaponPropagation.Tick");
        private static bool VanillaUpdate(EnemyAI __instance) { Record(__instance, "EnemyAI.Update"); return !Owners.ContainsKey(__instance); }
        private static bool Authority(ref bool __result) { __result = !ClientScope; return false; }
        private static bool Capture(string area, string message)
        {
            Lines.Add("[UAT][" + (area ?? "General") + "] t=" + Time.time.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + message);
            return false;
        }
    }

    private sealed class CorpsePose
    {
        internal bool Transition, Dead;
        internal float Normalized;
        internal int Hash;
        internal Vector3 Position;
    }

    public static async System.Threading.Tasks.Task RunDeadSoldierQuiet(Assembly assembly, Harmony parent)
    {
        const string Row = DeadQuiet.Row;
        const float Base = 3600f, Fps = 60f, ObserveSeconds = 10f, SettleBoundSeconds = 5f;
        const int HostIndex = 4, JoinerIndex = 5;
        string contractsPath = BlacksiteMovingRifleChecks.Argument("-contractsBundlePath");
        string equipmentPath = BlacksiteMovingRifleChecks.Argument("-equipmentBundlePath");
        if (contractsPath == null || equipmentPath == null)
            throw new Exception(Row + ": the row runs the actual soldier prefab and animator; pass -ContractsBundlePath and -EquipmentBundlePath to RunNative.ps1");

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var monstersType = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.Public | BindingFlags.NonPublic);
        var propagationType = AccessTools.Field(soldierType, "_weaponPropagation").FieldType;
        var harmony = new Harmony(parent.Id + ".deadSoldierQuiet");
        var owned = new List<GameObject>();
        GameObject Make(string name, Vector3 at) { var go = new GameObject(name); owned.Add(go); go.transform.position = at; return go; }
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance; var oldNetwork = GameNetworkManager.Instance;
        float savedCapture = Time.captureDeltaTime;
        object savedBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
        object savedAttempted = AccessTools.Field(assetsType, "_attempted").GetValue(null);
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        DeadQuiet.Clear();
        try
        {
            void Boundary(MethodBase method, Type owner, string prefix)
            {
                if (method == null) throw new Exception(Row + ": fixture boundary " + prefix + " has no production method");
                harmony.Patch(method, prefix: new HarmonyMethod(owner, prefix));
            }
            void Observe(Type type, string name, string observer = "Step")
            {
                var method = type == null ? null : AccessTools.Method(type, name);
                if (method == null) throw new Exception(Row + ": observed step " + name + " has no production method");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(DeadQuiet), observer));
            }
            var rifle = typeof(BlacksiteMovingRifleChecks);
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Boundary(method, rifle, "Skip"); }
            Boundary(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), rifle, "Skip");
            Boundary(AccessTools.Method(soldierType, "OnDestroy"), rifle, "Skip");
            // The installed base Start expects a spawned scene enemy; the soldier's own Start runs.
            Boundary(AccessTools.Method(typeof(EnemyAI), "Start"), rifle, "Skip");
            Boundary(AccessTools.Method(typeof(EnemyAI), "Update"), typeof(DeadQuiet), "VanillaUpdate");
            Boundary(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), rifle, "Skip");
            Boundary(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), rifle, "Skip");
            Boundary(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), rifle, "True");
            Boundary(AccessTools.Method(soldierType, "IsServerAuthority"), typeof(DeadQuiet), "Authority");
            Boundary(AccessTools.Method(soldierType, "GetServerTime"), rifle, "ServerTime");
            Boundary(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), rifle, "WriteWeapon");
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Boundary(AccessTools.Method(soldierType, name), rifle, "Skip");
            Boundary(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), rifle, "True");
            Boundary(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), typeof(DeadQuiet), "Capture");

            // The per-frame steps a settled corpse no longer needs, the ones it keeps, and the one-time work.
            string[] skipped = { "TickPresentationLod", "UpdateMuzzleLight", "UpdateHelmetLightPose", "UpdateAnimation",
                "UpdateEquipmentPresentation", "ApplyLifecyclePresentation", "UpdateServerAuthority", "HandleDeadState" };
            string[] kept = { "EnemyAI.Update", "MeasureActualMovement", "PoseCapture", "ReapplyPredatorPose" };
            // Entered only from the host's dead branch for a dead member, so each is a once-counter.
            string[] hostRelease = { "PublishIntent", "UpdatePoseFlagsServer", "ReleaseJump", "ReleaseWorldLadder" };
            foreach (string name in skipped) Observe(soldierType, name);
            foreach (string name in new[] { "MeasureActualMovement", "ReapplyPredatorPose" }) Observe(soldierType, name);
            foreach (string name in new[] { "PublishIntent", "UpdatePoseFlagsServer" }) Observe(soldierType, name);
            foreach (string name in new[] { "ReleaseJump", "ReleaseWorldLadder" }) Observe(navigatorType, name);
            Observe(monstersType, "PoseCapture", "PoseCapture");
            Observe(controllerType, "TickWeaponServer");
            Observe(navigatorType, "BeginSeat");
            Observe(propagationType, "Tick", "Propagation");
            skipped = skipped.Concat(new[] { "WeaponPropagation.Tick" }).ToArray();

            // ---- the world: MovingRifle's ground, managers and absent player ------------------------
            var round = Make("DeadQuietRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 1;
            var manager = Make("DeadQuietRoundManager", Vector3.zero).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("DeadQuietNetwork", Vector3.zero).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var player = Make("DeadQuietAbsentPlayer", new Vector3(Base + 200f, 0f, Base + 200f)).AddComponent<FixturePlayer>();
            player.gameplayCamera = Make("DeadQuietAbsentPlayerCamera", player.transform.position + Vector3.up * 1.6f).AddComponent<Camera>();
            player.playerEye = player.gameplayCamera.transform;
            player.isPlayerControlled = false; player.isPlayerDead = false; player.isInsideFactory = false;
            round.allPlayerScripts = new[] { (PlayerControllerB)player };
            network.localPlayerController = player;
            var ground = Make("DeadQuietGround", new Vector3(Base, -.1f, Base)); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(40f, .2f, 40f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 40f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(50f, 12f, 50f)), Vector3.zero, Quaternion.identity);
            if (data == null) throw new Exception(Row + ": the fixture bakes its ground");
            mesh = NavMesh.AddNavMeshData(data);

            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath)) ?? AssetBundle.LoadFromFile(contractsPath);
            var prefab = contracts != null ? contracts.LoadAsset<GameObject>(prefabPath) : null;
            if (prefab == null) throw new Exception(Row + ": the actual soldier prefab loads from " + contractsPath);
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual")) ?? AssetBundle.LoadFromFile(equipmentPath);
            if (equipment == null) throw new Exception(Row + ": the equipment bundle loads from " + equipmentPath);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            var enemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType").Invoke(null, new object[] { prefab });

            Time.captureDeltaTime = 1f / Fps;
            await BlacksiteMovingRifleChecks.NextFrame(); await BlacksiteMovingRifleChecks.NextFrame();

            // ---- the late joiner: his first replicated state already says IsDead ------------------
            var joiner = BlacksiteMovingRifleChecks.CreateRifleman(assembly, prefab, enemyType, owned, "DeadQuietLateJoiner",
                new Vector3(Base + 6f, 0f, Base - 4f), 17880012UL);
            var joinerSpawn = Get(joiner, "_spawnState"); var joinerState = Prop(joinerSpawn, "Value");
            Set(joinerState, "IsDead", true); Set(joinerState, "Health", 0); Set(joinerState, "MemberIndex", JoinerIndex);
            Set(joinerSpawn, "m_InternalValue", joinerState);
            Set(joiner, "_index", JoinerIndex);
            Set(joiner, "_initialized", false);
            DeadQuiet.Owners[joiner] = joiner; DeadQuiet.Owners[Prop(joiner, "Navigator")] = joiner;
            DeadQuiet.ClientScope = true;
            try { await BlacksiteMovingRifleChecks.NextFrame(); }
            finally { DeadQuiet.ClientScope = false; }
            int joinerStartFrame = Time.frameCount;
            if (!joiner.isEnemyDead || !(bool)Get(joiner, "_deadStateApplied"))
                throw new Exception(Row + ": fixture: the late joiner's Start must apply its replicated IsDead state (KillEnemy, HandleDeadState)");

            // ---- the host rifleman and his live contact --------------------------------------------
            var host = BlacksiteMovingRifleChecks.CreateRifleman(assembly, prefab, enemyType, owned, "DeadQuietRifleman",
                new Vector3(Base, 0f, Base - 4f), 17880011UL);
            DeadQuiet.Owners[host] = host; DeadQuiet.Owners[Prop(host, "Navigator")] = host;
            var dogRoot = Make("DeadQuietDog", host.transform.position + Vector3.forward * 8f);
            var dogAgent = dogRoot.AddComponent<NavMeshAgent>();
            var dog = (EnemyAI)dogRoot.AddComponent<FixtureDog>();
            dog.enabled = false;
            dog.agent = dogAgent;
            var dogNet = dogRoot.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(dogNet, 17880013UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(dog, 17880013UL);
            dog.isOutside = true; dog.isEnemyDead = false; dog.stunNormalizedTimer = -1f; dog.enemyHP = 100;
            dog.eye = new GameObject("DeadQuietDogEye").transform;
            dog.eye.SetParent(dogRoot.transform, false); dog.eye.localPosition = new Vector3(0f, .7f, .5f);
            var dogBody = new GameObject("DeadQuietDogBody"); dogBody.layer = 19;
            dogBody.transform.SetParent(dogRoot.transform, false);
            var dogBox = dogBody.AddComponent<BoxCollider>(); dogBox.center = new Vector3(0f, .45f, 0f); dogBox.size = new Vector3(.8f, .9f, 1.4f);
            dogAgent.Warp(dogRoot.transform.position);
            manager.SpawnedEnemies.Add(dog);
            Physics.SyncTransforms();
            await BlacksiteMovingRifleChecks.NextFrame();

            var controller = Get(host, "_combatController");
            if (controller == null) throw new Exception(Row + ": fixture: production Start built the host's combat controller");
            DeadQuiet.Owners[controller] = host;
            var joinerController = Get(joiner, "_combatController");
            if (joinerController != null) DeadQuiet.Owners[joinerController] = joiner;
            // The living frame's first pass routes the rifle source (UpdateSpawned: TryAttachHostedWeapon,
            // ConfigureWeaponAudio). A late joiner that arrives dead never takes a living pass, so his stays unrouted.
            Invoke(host, "ConfigureWeaponAudio");
            var propagation = Get(host, "_weaponPropagation");
            if (propagation != null) DeadQuiet.Owners[propagation] = host;
            AccessTools.Method(controllerType, "NotifyImmediateAttacker", new[] { typeof(EnemyAI) }).Invoke(controller, new object[] { dog });
            var acquisition = Get(controller, "_acquisition");
            if (!ReferenceEquals(Get(controller, "_enemyTarget"), dog) || !ReferenceEquals(Prop(acquisition, "Target"), dog))
                throw new Exception(Row + ": fixture: the host must hold the dog as a live, acquired contact before the kill");

            Transform WeaponRoot(EnemyAI soldier) { var rig = Get(soldier, "_rigBinding"); return rig != null ? (Transform)Prop(rig, "WeaponRoot") : null; }
            List<Renderer> Body(EnemyAI soldier)
            {
                var root = WeaponRoot(soldier);
                return soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(r => r != null && (root == null || !r.transform.IsChildOf(root))).Cast<Renderer>().ToList();
            }
            bool Shows(Renderer r) => r != null && r.enabled && r.gameObject.activeInHierarchy && r.gameObject.layer != 23;
            var hostShown = Body(host).Where(Shows).ToList();
            if (hostShown.Count == 0) throw new Exception(Row + ": fixture: the host's body renders before the kill");

            // ---- the kill ----------------------------------------------------------------------------
            bool HostDecision(string line) => line.Contains("[UAT][CombatDecision]") && line.Contains(" member=" + HostIndex + ",");
            bool JoinerDecision(string line) => line.Contains("[UAT][CombatDecision]") && line.Contains(" member=" + JoinerIndex + ",");
            int killFrame = Time.frameCount;
            int linesBefore = DeadQuiet.Lines.Count;
            host.KillEnemy(false);
            int linesAfterKill = DeadQuiet.Lines.Count;
            var deathLines = DeadQuiet.Lines.GetRange(linesBefore, linesAfterKill - linesBefore).Where(HostDecision).ToList();
            string Held()
            {
                var held = new List<string>();
                foreach (string field in new[] { "_playerTarget", "_enemyTarget", "_lastPlayerContact", "_immediateAttacker", "_immediatePlayerAttacker" })
                    if (Get(controller, field) is Object unity ? unity != null : Get(controller, field) != null) held.Add(field);
                if (Prop(acquisition, "Target") != null) held.Add("acquisition.Target");
                return string.Join(",", held);
            }
            string heldAtDeath = Held();
            // The host's dead pose flags are what a late joiner reads with the spawn state.
            Set(Get(joiner, "_poseFlags"), "m_InternalValue", Get(Get(host, "_poseFlags"), "m_InternalValue"));

            // ---- ten seconds of real frames: the whole of UpdateSpawned for both corpses --------------
            var updateSpawned = AccessTools.Method(soldierType, "UpdateSpawned");
            var poses = new Dictionary<EnemyAI, Dictionary<int, CorpsePose>> { [host] = new Dictionary<int, CorpsePose>(), [joiner] = new Dictionary<int, CorpsePose>() };
            void Sample(EnemyAI soldier, int frame)
            {
                var animator = Get(soldier, "_animator") as Animator;
                var pose = new CorpsePose { Position = soldier.transform.position };
                if (animator != null && animator.isActiveAndEnabled && animator.isInitialized)
                {
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    pose.Transition = animator.IsInTransition(0); pose.Normalized = info.normalizedTime; pose.Hash = info.shortNameHash;
                    pose.Dead = animator.GetBool("Dead");
                }
                poses[soldier][frame] = pose;
            }
            int frames = Mathf.RoundToInt(ObserveSeconds * Fps);
            var loopFrames = new List<int>();
            for (int i = 0; i < frames; i++)
            {
                await BlacksiteMovingRifleChecks.NextFrame();
                int frame = Time.frameCount;
                loopFrames.Add(frame);
                updateSpawned.Invoke(host, null);
                DeadQuiet.ClientScope = true;
                try { updateSpawned.Invoke(joiner, null); }
                finally { DeadQuiet.ClientScope = false; }
                Sample(host, frame); Sample(joiner, frame);
            }
            int firstFrame = loopFrames[0], lastFrame = loopFrames[loopFrames.Count - 1], observed = loopFrames.Count;

            // ---- verdicts: every violated invariant is named -----------------------------------------
            var failures = new List<string>();
            string Census(EnemyAI soldier, int from)
                => string.Join(", ", skipped.Select(step => step + "=" + DeadQuiet.Frames(soldier, step).Count(f => f >= from)).Where(s => !s.EndsWith("=0")));
            // The first loop frame after the last skipped-step call; -1 when the pass never stopped.
            int Settle(EnemyAI soldier, string who)
            {
                int lastCall = int.MinValue;
                foreach (string step in skipped)
                    foreach (int f in DeadQuiet.Frames(soldier, step))
                        if (f >= firstFrame) lastCall = Math.Max(lastCall, f);
                int index = loopFrames.FindIndex(f => f > lastCall);
                if (index < 0)
                {
                    failures.Add($"{who}: settled-corpse quiet - the per-frame presentation pass never stopped; {ObserveSeconds:0} s after death it still ran "
                        + Census(soldier, loopFrames[Math.Max(0, observed - (int)(2f * Fps))]) + " in the last 2 s");
                    return -1;
                }
                int quiet = loopFrames[index];
                float seconds = index / Fps;
                if (seconds > SettleBoundSeconds)
                    failures.Add($"{who}: settled-corpse quiet - the pass stopped only {seconds:0.00} s after death (> {SettleBoundSeconds:0} s)");
                var pose = poses[soldier][quiet];
                if (pose.Transition || pose.Normalized < 1f || !pose.Dead)
                    failures.Add($"{who}: death clip - the pass stopped at +{seconds:0.00} s before the death clip finished "
                        + $"(state={pose.Hash}, t={pose.Normalized:0.00}, transition={pose.Transition}, Dead={pose.Dead})");
                int fed = DeadQuiet.Frames(soldier, "UpdateAnimation").Count(f => f >= firstFrame && f < quiet);
                if (fed != index)
                    failures.Add($"{who}: death clip - UpdateAnimation ran on {fed} of the {index} frames before the corpse settled");
                float moved = (poses[soldier][lastFrame].Position - pose.Position).magnitude;
                if (moved > .01f)
                    failures.Add($"{who}: settled corpse moved {moved:0.000} m");
                return quiet;
            }
            void Corpse(EnemyAI soldier, string who)
            {
                foreach (string step in kept)
                {
                    int ran = DeadQuiet.Frames(soldier, step).Count(f => f >= firstFrame);
                    if (ran != observed) failures.Add($"{who}: kept step {step} must run on every frame ({ran} of {observed})");
                }
                var animator = Get(soldier, "_animator") as Animator;
                if (animator == null || !animator.enabled || !animator.isActiveAndEnabled)
                    failures.Add($"{who}: corpse invariant - the Animator must stay enabled");
                else if (!animator.GetBool("Dead"))
                    failures.Add($"{who}: corpse invariant - Dead=true on the animator");
                if (!soldier.isEnemyDead || !(bool)Prop(soldier, "ReplicatedDead"))
                    failures.Add($"{who}: corpse invariant - isEnemyDead and the replicated IsDead");
                if (Prop(soldier, "EffectiveLifecycle").ToString() != "Dead")
                    failures.Add($"{who}: corpse invariant - lifecycle Dead, saw {Prop(soldier, "EffectiveLifecycle")}");
                if (!Body(soldier).Any(Shows))
                    failures.Add($"{who}: corpse invariant - the body renderers must stay visible");
                if (soldier.agent != null && soldier.agent.enabled)
                    failures.Add($"{who}: corpse invariant - navigation released (agent disabled)");
                if (!(bool)Prop(soldier, "IsSeated"))
                    failures.Add($"{who}: corpse invariant - navigation released (body seated)");
                int seats = DeadQuiet.Frames(soldier, "BeginSeat").Count;
                if (seats != 1)
                    failures.Add($"{who}: one-time death setup - BeginSeat ran {seats} times (expected exactly 1)");
            }

            // Combat, host: one disable at the death frame, nothing after it.
            var hostTicks = DeadQuiet.Frames(host, "TickWeaponServer");
            int ticksAtDeath = hostTicks.Count(f => f == killFrame), ticksAfter = hostTicks.Count(f => f > killFrame);
            if (ticksAtDeath > 1)
                failures.Add($"host: combat - {ticksAtDeath} combat ticks at the death frame (at most 1)");
            if (ticksAfter > 0)
                failures.Add($"host: combat - the controller worked after the death frame: TickWeaponServer ran {ticksAfter} times on "
                    + $"{hostTicks.Where(f => f > killFrame).Distinct().Count()} frames over {ObserveSeconds:0} s (expected 0)");
            if (deathLines.Count > 1 || deathLines.Any(l => !l.Contains("reason=Disabled") || !l.Contains("liveContact=False")))
                failures.Add("host: combat - at most one reason=Disabled decision trace at death, with no live contact; saw "
                    + (deathLines.Count == 0 ? "none" : string.Join(" | ", deathLines)));
            var afterLines = DeadQuiet.Lines.GetRange(linesAfterKill, DeadQuiet.Lines.Count - linesAfterKill).Where(HostDecision).ToList();
            if (afterLines.Count > 0)
                failures.Add($"host: combat - {afterLines.Count} [UAT][CombatDecision] lines for member {HostIndex} after the death frame (expected 0); first: {afterLines[0]}");
            if (heldAtDeath.Length > 0)
                failures.Add("host: combat - target, acquisition and live contact must be cleared at death; still held: " + heldAtDeath);
            string heldAtEnd = Held();
            if (heldAtEnd.Length > 0)
                failures.Add("host: combat - target, acquisition and live contact must stay cleared; held at the end: " + heldAtEnd);
            object weaponState = Get(Prop(host, "WeaponSnapshot"), "State");
            if (weaponState.ToString() != "Disabled")
                failures.Add("host: combat - the weapon must be Disabled, saw " + weaponState);
            // Host release: once, on the first dead frame.
            foreach (string step in hostRelease)
            {
                int ran = DeadQuiet.Frames(host, step).Count(f => f >= firstFrame);
                if (ran != 1) failures.Add($"host: one-time release - {step} ran {ran} times after the death frame (expected exactly 1)");
            }
            object intent = Get(Prop(host, "Intent"), "Intent");
            if (intent.ToString() != "None")
                failures.Add("host: one-time release - the published intent must be None, saw " + intent);
            // Late joiner: his death setup came from the replicated state, at Start, before his first frame.
            var joinerSeats = DeadQuiet.Frames(joiner, "BeginSeat");
            if (joinerSeats.Count == 0 || joinerSeats[0] > joinerStartFrame)
                failures.Add("late joiner: one-time death setup must run from the replicated state before his first frame");
            if (DeadQuiet.Frames(joiner, "TickWeaponServer").Count > 0)
                failures.Add($"late joiner: combat - a client ticked combat {DeadQuiet.Frames(joiner, "TickWeaponServer").Count} times");
            int joinerLines = DeadQuiet.Lines.Count(JoinerDecision);
            if (joinerLines > 0)
                failures.Add($"late joiner: combat - {joinerLines} [UAT][CombatDecision] lines for member {JoinerIndex}");
            int hostQuiet = Settle(host, "host"), joinerQuiet = Settle(joiner, "late joiner");
            Corpse(host, "host"); Corpse(joiner, "late joiner");
            if (!hostShown.All(Shows))
                failures.Add("host: corpse invariant - every body renderer shown before the kill must still show");
            if (failures.Count > 0)
                throw new Exception(Row + ": " + string.Join(" || ", failures));

            int propagated = DeadQuiet.Frames(host, "WeaponPropagation.Tick").Count;
            var hostPose = poses[host][hostQuiet];
            float hostSettle = loopFrames.IndexOf(hostQuiet) / Fps, joinerSettle = loopFrames.IndexOf(joinerQuiet) / Fps;
            Debug.Log($"PASS {Row} (#1788 W2-S1): the actual BlacksiteSoldierVanilla rifleman holding enemy:{dog.NetworkObjectId} as a live, "
                + $"acquired contact, killed through KillEnemy: {ticksAtDeath} combat tick and {deathLines.Count} reason=Disabled trace "
                + $"(liveContact=False) at the death frame, then 0 ticks and 0 [UAT][CombatDecision] lines over {ObserveSeconds:0} s of real "
                + $"{Fps:0} Hz frames, target/acquisition/attacker cleared, weapon Disabled; host release (intent None, jump and ladder "
                + $"release, pose flags) once. Host corpse settled +{hostSettle:0.00} s after death on a finished death clip (state {hostPose.Hash}, "
                + $"t={hostPose.Normalized:0.00}); a late joiner whose first state was IsDead got his death setup at Start and settled "
                + $"+{joinerSettle:0.00} s. After settling neither ran LOD, lights, animation writes, equipment, lifecycle, weapon propagation "
                + $"({(propagation != null ? propagated + " ticks while the clip played" : "unrouted")}) or the dead branch, while vanilla Update, "
                + "MeasureActualMovement and the capture pose ran every frame; both corpses keep an enabled Animator with Dead=true, visible "
                + "body renderers, a disabled agent, a seated body and exactly one death setup.");
        }
        finally
        {
            DeadQuiet.ClientScope = false;
            Time.captureDeltaTime = savedCapture;
            AccessTools.Field(assetsType, "_bundle").SetValue(null, savedBundle);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, savedAttempted);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            harmony.UnpatchSelf();
            DeadQuiet.Clear();
        }
    }

    // #1788 W4-S1 HELD_STILL: a soldier a Masked holds stands still in its hands, as vanilla's victim does until it
    // turns. Lawson: "When a masked converts a blacksite, the blacksite needs to play the same animation a vanilla
    // player would when getting turned. Right now they just play their vanilla animation and it looks a bit glitchy."
    // On every peer his animator settles once into the standing rest idle and nothing writes it until the hold ends:
    // the locomotion, turn and aim parameters read 0, Stance/IdentitySeed/AnimationPhase stay frozen, the aim overlay
    // is off, layer 0 is StandingPatrol (never BatonHit), no gesture or hit trigger fires, and the body stays pinned
    // 0.7 m before the captor, facing it. A rescue hands him back to the ordinary writer at once, with no burst.
    //
    // What runs, all production IL: the actual BlacksiteSoldierVanilla prefab bound by its production Start
    // (BlacksiteMovingRifleChecks.CreateRifleman) with the rifle controller it authors, or the equipment bundle's baton
    // controller; the Masked side is this file's World - MaskedVsSoldiers.Grab, TickServer, AfterUpdate and TryConvert
    // through World's offline spawn transport. Every real 60 Hz frame runs TickServer, each captor's AfterUpdate and
    // each soldier's UpdateSpawned, in that order and each under its own peer's authority, while the captor drifts
    // sideways at 0.3 m/s (its facing kept): the held body follows it, so only the hold keeps a running writer from
    // sampling velocity.
    //   A: a rifleman who walked and aimed for 0.5 s is held the full 3.0 s and turns - never a death state or clip.
    //   B: a baton raider is held 1.5 s on the host and on a client that receives the hold through _predatorHold;
    //      a replicated DirectDamage reaction mid-hold plays no BatonHit and sets no Hit trigger.
    //   C: a stun at 1.0 s rescues a rifleman; the writer resumes on the release frame and tracks a commanded move.
    // Declared boundaries beyond World's, none of them a hold, presentation or conversion decision:
    //   * the game managers' Start/Update/LateUpdate and vanilla EnemyAI.Start do not run (as in DEAD_SOLDIER_QUIET);
    //     vanilla EnemyAI.Update, unspawned and ownerless, would chase serverPosition, and Unity's own soldier Update
    //     would add a second, unordered UpdateSpawned: neither runs for the row's soldiers;
    //   * the captors' MonoBehaviour is disabled: vanilla MaskedPlayerEnemy Start/Update need the live game;
    //   * the host's authority tick (UpdateServerAuthority) runs while the soldier is captured or dead - its capture
    //     and dead branches; otherwise the row moves the body on its agent (Warp) instead of the brain;
    //   * voices and squad reports are skipped, and the weapon snapshot write lands in its stored value;
    //   * ApplyReactionVisual and UpdatePoseFlagsServer, World's boundaries for its unauthored soldiers, run for real.
    // Animator.SetTrigger is observed: a prefix records the gesture and lets the call run.
    private static class HeldRow
    {
        internal const string Row = "HELD_STILL";
        internal const float Fps = 60f, Drift = .3f, StandOff = 3f, Walk = 2f, PreludeSeconds = .5f, CheckFrom = .25f;
        internal const float BatonSeconds = 1.5f, ReactAt = .75f, RescueAt = 1f, Command = 1.8f;
        internal const int StandFrames = 6, ResumeFrames = 30;
        internal static readonly string[] Zeroed = { "Speed", "MoveX", "MoveZ", "MoveSpeed", "PlanarVelocityX", "PlanarVelocityY", "TurnRate", "TurnAngle" };
        internal static readonly string[] Cleared = { "Aiming", "Crouched", "Climbing" };
        // What a client receives from the host every frame besides the spawn state and the hold, which arrive by callback.
        internal static readonly string[] Replicated = { "_poseFlags", "_turnAngle", "_animationRoleSpeed", "_baton" };
        private static readonly string[] States = { "StandingPatrol", "BatonHit", "BatonDead", "Death", "Dead", "BatonReady",
            "BatonDraw", "BatonStow", "BatonAttack0", "BatonAttack1", "BatonAttack2", "BatonRope", "BatonJump", "BatonJumpRunning",
            "RestToAim", "AimToRest", "RestToSlung", "SlungToRest", "RestTurn90", "RestTurn180", "RestIdleVariant" };
        internal static readonly int StandingPatrol = Animator.StringToHash("StandingPatrol"), BatonHit = Animator.StringToHash("BatonHit");
        internal static readonly int[] DeathStates = { Animator.StringToHash("BatonDead"), Animator.StringToHash("Death"), Animator.StringToHash("Dead") };
        private static readonly Dictionary<int, string> Gestures = new[] { "Hit", "Fire", "Reload", "Radio", "Signal" }
            .ToDictionary(name => Animator.StringToHash(name));
        internal static readonly HashSet<object> Owned = new HashSet<object>();
        internal static readonly HashSet<Animator> Watched = new HashSet<Animator>();
        internal static readonly List<string> Triggers = new List<string>();
        internal static bool Recording;
        internal static FieldInfo Captured;
        internal static PropertyInfo HeldStillProperty;
        internal static MethodInfo UpdateSpawned;
        internal static float HoldDistance;

        internal static void Clear()
        {
            Owned.Clear(); Watched.Clear(); Triggers.Clear(); Recording = false;
            Captured = null; HeldStillProperty = null; UpdateSpawned = null;
        }
        // A build without the hold (the base) has no HeldStill: read as "not held", so the row's own assertions decide.
        internal static bool Still(EnemyAI soldier) => HeldStillProperty != null && (bool)HeldStillProperty.GetValue(soldier);
        internal static bool IsCaptured(EnemyAI soldier) => (bool)Captured.GetValue(soldier);
        internal static string Name(int hash)
        {
            if (hash == 0) return "none";
            foreach (string state in States) if (Animator.StringToHash(state) == hash) return state;
            return hash.ToString();
        }
        private static bool Unowned(object __instance) => !Owned.Contains(__instance);
        private static bool HostTick(EnemyAI __instance) => !Owned.Contains(__instance) || __instance.isEnemyDead || IsCaptured(__instance);
        private static void TriggerId(Animator __instance, int __0) => Record(__instance, __0);
        private static void TriggerName(Animator __instance, string __0) => Record(__instance, Animator.StringToHash(__0));
        private static void Record(Animator animator, int hash)
        {
            if (Recording && Watched.Contains(animator) && Gestures.TryGetValue(hash, out string name))
                Triggers.Add(name + " on " + animator.transform.root.name + " at frame " + Time.frameCount);
        }
    }

    // One soldier of the row on one peer, the captor that holds him there, and what his animator read when the checks began.
    private sealed class HeldActor
    {
        internal EnemyAI Soldier;
        internal MaskedPlayerEnemy Captor;
        internal HeldActor Host; // the host member a client copy mirrors; null on the host
        internal bool Baton;
        internal string Who = "";
        internal Animator Animator;
        internal Component AimPose;
        internal int AimLayer = -1;
        internal readonly Dictionary<string, AnimatorControllerParameterType> Parameters = new Dictionary<string, AnimatorControllerParameterType>();
        internal bool Referenced;
        internal int Stance, Seed;
        internal float Phase;
        internal bool Client => Host != null;
        internal bool Has(string name, AnimatorControllerParameterType type) => Parameters.TryGetValue(name, out var found) && found == type;
        internal float Float(string name) => Has(name, AnimatorControllerParameterType.Float) ? Animator.GetFloat(name) : 0f;
        internal int Int(string name) => Has(name, AnimatorControllerParameterType.Int) ? Animator.GetInteger(name) : 0;
        internal bool Bool(string name) => Has(name, AnimatorControllerParameterType.Bool) && Animator.GetBool(name);
    }

    private static string HeldF(float value) => value.ToString("0.000##", System.Globalization.CultureInfo.InvariantCulture);
    private static string HeldAt(HeldActor actor, float t) => actor.Who + "t=+" + t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";

    // Where the row stands a soldier before the grab: StandOff ahead of his captor, walked along its right axis.
    private static Vector3 HeldWalk(MaskedPlayerEnemy captor, float seconds)
        => captor.transform.position + captor.transform.forward * HeldRow.StandOff
            + captor.transform.right * (HeldRow.Walk * (seconds - HeldRow.PreludeSeconds * .5f));

    private static Quaternion HeldFacing(Vector3 from, Transform target)
    {
        Vector3 toward = target.position - from;
        toward.y = 0f;
        return Quaternion.LookRotation(toward.sqrMagnitude > 1e-6f ? toward : Vector3.forward);
    }

    // The actual soldier prefab as a spawned member. OnNetworkSpawn is absent, so the row seeds the spawned identity and
    // binds the two change subscribers it binds (the spawn state and the predator hold); his production Start, next
    // frame, applies the identity as a spawn does (KickstartAnimator, and BindEquipment: the baton controller for a raider).
    private static HeldActor HeldSoldier(Assembly assembly, GameObject prefab, EnemyType enemyType, List<GameObject> owned,
        string name, MaskedPlayerEnemy captor, ulong id, int index, bool baton, HeldActor host)
    {
        var soldier = BlacksiteMovingRifleChecks.CreateRifleman(assembly, prefab, enemyType, owned, name, HeldWalk(captor, 0f), id);
        soldier.transform.rotation = HeldFacing(soldier.transform.position, captor.transform);
        var variable = Get(soldier, "_spawnState"); var state = Prop(variable, "Value");
        Set(state, "MemberIndex", index); Set(state, "Equipment", (byte)(baton ? 1 : 0));
        Set(variable, "m_InternalValue", state);
        Set(soldier, "_index", index);
        Set(soldier, "_initialized", false);
        var net = soldier.GetComponent<NetworkObject>();
        AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(net, true);
        AccessTools.Property(typeof(NetworkBehaviour), "IsSpawned").SetValue(soldier, true);
        world.NetworkObjects[id] = net;
        foreach (string[] subscriber in new[] { new[] { "_spawnState", "OnSpawnStateChanged" }, new[] { "_predatorHold", "OnPredatorHoldChanged" } })
        {
            var replicated = Get(soldier, subscriber[0]);
            var changed = AccessTools.Field(replicated.GetType(), "OnValueChanged");
            changed.SetValue(replicated, Delegate.CreateDelegate(changed.FieldType, soldier, AccessTools.Method(world.SoldierType, subscriber[1])));
        }
        Call(world.Bridge, "Register", soldier);
        HeldRow.Owned.Add(soldier);
        return new HeldActor { Soldier = soldier, Captor = captor, Host = host, Baton = baton,
            Who = (host != null ? "client " : "host ") + (baton ? "baton " : "rifle ") + name + ", " };
    }

    // After the prelude: the animator the production Start bound (the baton raider's swapped to the bundle's baton
    // controller), its parameters, the aim layer and pose, and the observers that watch it.
    private static void HeldBind(HeldActor actor, string aimLayerName)
    {
        string who = actor.Soldier.name;
        actor.Animator = Get(actor.Soldier, "_animator") as Animator;
        Check(actor.Animator != null && actor.Animator.runtimeAnimatorController != null && actor.Animator.isInitialized,
            HeldRow.Row + " fixture: " + who + "'s production Start must bind the prefab's animator");
        Check((bool)Prop(actor.Soldier, "UsesBaton") == actor.Baton
            && (!actor.Baton || ReferenceEquals(actor.Animator.runtimeAnimatorController, Get(actor.Soldier, "_batonAnimator"))),
            HeldRow.Row + " fixture: " + who + (actor.Baton ? " must wear the equipment bundle's baton controller" : " must carry the rifle"));
        foreach (var parameter in actor.Animator.parameters) actor.Parameters[parameter.name] = parameter.type;
        actor.AimPose = Get(actor.Soldier, "_aimPose") as Component;
        actor.AimLayer = actor.Animator.GetLayerIndex(aimLayerName);
        HeldRow.Watched.Add(actor.Animator);
        if (!world.Presentations.ContainsKey(actor.Animator)) world.Presentations.Add(actor.Animator, new PresentationTrace());
    }

    // One real 60 Hz frame in production's order: the captors drift (while they hold), the host's grab step, then per
    // actor - under its own peer's authority - the captor's presentation after its Update and the soldier's UpdateSpawned.
    // A client copy first receives what the host replicates to it every frame.
    private static async System.Threading.Tasks.Task HeldFrame(IList<HeldActor> actors, bool drift, Action before = null)
    {
        await BlacksiteMovingRifleChecks.NextFrame();
        if (drift)
            foreach (var actor in actors) actor.Captor.transform.position += actor.Captor.transform.right * (HeldRow.Drift / HeldRow.Fps);
        before?.Invoke();
        world.Tick();
        foreach (var risen in world.Spawns) if (risen != null && risen.enabled) risen.enabled = false;
        foreach (var actor in actors)
        {
            world.Server = !actor.Client;
            try
            {
                if (actor.Client)
                    foreach (string field in HeldRow.Replicated)
                        Set(Get(actor.Soldier, field), "m_InternalValue", Get(Get(actor.Host.Soldier, field), "m_InternalValue"));
                Call(world.MaskedHooks, "AfterUpdate", actor.Captor);
                HeldRow.UpdateSpawned.Invoke(actor.Soldier, null);
            }
            finally { world.Server = true; }
        }
    }

    // 0.5 s of an ordinary life before the grab: the row walks the body across its captor's front on the agent, facing
    // it, and a rifleman aims at it (the stored pose flags and aim point the host publishes), so the writer leaves real
    // Speed, turn and aim history for the hold to settle.
    private static async System.Threading.Tasks.Task HeldPrelude(IList<HeldActor> actors, bool aim, byte aimingFlag)
    {
        if (aim)
            foreach (var actor in actors)
            {
                Set(Get(actor.Soldier, "_poseFlags"), "m_InternalValue", aimingFlag);
                Set(Get(actor.Soldier, "_aimPoint"), "m_InternalValue", actor.Captor.eye.position);
            }
        int frames = Mathf.RoundToInt(HeldRow.PreludeSeconds * HeldRow.Fps);
        for (int k = 1; k <= frames; k++)
        {
            float seconds = k / HeldRow.Fps;
            await HeldFrame(actors, false, () =>
            {
                foreach (var actor in actors)
                {
                    Vector3 at = HeldWalk(actor.Captor, seconds);
                    // A client's body is placed, not navigated; the host's walks on its agent.
                    var agent = actor.Soldier.agent;
                    if (agent != null && agent.enabled && agent.isOnNavMesh)
                        Check(agent.Warp(at), HeldRow.Row + " fixture: " + actor.Soldier.name + " must walk on the floor NavMesh");
                    else actor.Soldier.transform.position = at;
                    actor.Soldier.transform.rotation = HeldFacing(at, actor.Captor.transform);
                }
            });
        }
    }

    // A client receives the host's predator hold: the replicated value lands and its production change subscriber runs.
    private static void HeldReceiveHold(HeldActor actor, ulong captorId, string stage)
    {
        var variable = Get(actor.Soldier, "_predatorHold");
        var hold = Activator.CreateInstance(variable.GetType().GetGenericArguments()[0]);
        Set(hold, "CaptorId", captorId);
        Set(hold, "Stage", Enum.Parse(AccessTools.Field(hold.GetType(), "Stage").FieldType, stage));
        world.Server = false;
        try { AccessTools.Property(variable.GetType(), "Value").SetValue(variable, hold); }
        finally { world.Server = true; }
    }

    // One replicated reaction on this peer: the spawn-state write and its production change subscriber
    // (OnSpawnStateChanged -> ApplySpawnState -> ApplyReactionVisual), as the host writes it and a client receives it.
    private static void HeldReact(HeldActor actor, byte reaction)
    {
        var variable = Get(actor.Soldier, "_spawnState"); var state = Prop(variable, "Value");
        Set(state, "ReactionValue", reaction);
        Set(state, "ReactionSequence", (ushort)((ushort)Get(state, "ReactionSequence") + 1));
        world.Server = !actor.Client;
        try { AccessTools.Property(variable.GetType(), "Value").SetValue(variable, state); }
        finally { world.Server = true; }
    }

    // The grab frame: the host's contact row takes each host member (MaskedVsSoldiers.Grab presents at once), each client
    // copy receives the replicated hold naming its own copy of the captor, and the gesture recorder starts. Returns the clock.
    private static async System.Threading.Tasks.Task<float> HeldGrab(IList<HeldActor> actors)
    {
        float at = 0f;
        await HeldFrame(actors, false, () =>
        {
            foreach (var actor in actors)
                if (actor.Client) HeldReceiveHold(actor, actor.Captor.NetworkObjectId, "Held");
                else world.Grab(actor.Captor, actor.Soldier);
            HeldRow.Triggers.Clear();
            HeldRow.Recording = true;
            at = Time.time;
        });
        return at;
    }

    // The hold's frame invariants, the writer's parameters first: locomotion, turn and pose parameters at 0, Stance,
    // IdentitySeed and AnimationPhase frozen, the aim overlay off, layer 0 StandingPatrol (never BatonHit), the body
    // pinned before its captor and facing it, no gesture trigger, and HeldStill.
    private static void HeldCheck(string scenario, HeldActor actor, float t)
    {
        string p = HeldRow.Row + " " + scenario + ": ", at = HeldAt(actor, t);
        var animator = actor.Animator;
        foreach (string name in HeldRow.Zeroed)
        {
            float value = actor.Float(name);
            if (Mathf.Abs(value) >= 1e-4f)
                Check(false, $"{p}{name} must stay 0 while a Masked holds the soldier ({at}, {name}={HeldF(value)})");
        }
        foreach (string name in HeldRow.Cleared)
            if (actor.Bool(name)) Check(false, $"{p}{name} must stay false while a Masked holds the soldier ({at}, {name}=True)");
        int stance = actor.Int("Stance"), seed = actor.Int("IdentitySeed");
        float phase = actor.Float("AnimationPhase");
        if (!actor.Referenced) { actor.Referenced = true; actor.Stance = stance; actor.Seed = seed; actor.Phase = phase; }
        if (stance != actor.Stance)
            Check(false, $"{p}Stance must not change while a Masked holds the soldier ({at}, Stance={stance}, held {actor.Stance})");
        if (seed != actor.Seed)
            Check(false, $"{p}IdentitySeed must not change while a Masked holds the soldier ({at}, IdentitySeed={seed}, held {actor.Seed})");
        if (phase != actor.Phase)
            Check(false, $"{p}AnimationPhase must not change while a Masked holds the soldier ({at}, AnimationPhase={HeldF(phase)}, held {HeldF(actor.Phase)})");
        if (actor.AimLayer >= 0 && animator.GetLayerWeight(actor.AimLayer) >= 1e-3f)
            Check(false, $"{p}the aim layer weight must stay 0 while a Masked holds the soldier ({at}, weight={HeldF(animator.GetLayerWeight(actor.AimLayer))})");
        if (actor.AimPose != null)
        {
            float pose = (float)Get(actor.AimPose, "_poseWeight");
            if (pose >= 1e-3f) Check(false, $"{p}the aim pose weight must stay 0 while a Masked holds the soldier ({at}, _poseWeight={HeldF(pose)})");
        }
        int current = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        int next = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
        string selected = actor.Baton ? Get(actor.Soldier, "_batonAnimation") as string : null;
        if (actor.Baton && (current == HeldRow.BatonHit || next == HeldRow.BatonHit || selected == "BatonHit"))
            Check(false, $"{p}the baton must never play BatonHit while a Masked holds the soldier ({at}, state={HeldRow.Name(current)}, next={HeldRow.Name(next)}, selected={selected})");
        if (current != HeldRow.StandingPatrol && next != HeldRow.StandingPatrol)
            Check(false, $"{p}layer 0 must be in or entering StandingPatrol while a Masked holds the soldier ({at}, state={HeldRow.Name(current)}, next={HeldRow.Name(next)})");
        Transform body = actor.Soldier.transform, captor = actor.Captor.transform;
        Vector3 toward = captor.position - body.position;
        toward.y = 0f;
        float yaw = toward.sqrMagnitude > 1e-6f ? Mathf.Abs(Mathf.DeltaAngle(body.eulerAngles.y, Quaternion.LookRotation(toward).eulerAngles.y)) : 180f;
        if (yaw > 10f)
            Check(false, $"{p}the held soldier must face his captor ({at}, yaw error={HeldF(yaw)} deg, captor={actor.Captor.name} "
                + $"id={actor.Captor.NetworkObjectId} at {captor.position}, body at {body.position} yaw {HeldF(body.eulerAngles.y)})");
        Vector3 forward = captor.forward;
        forward.y = 0f;
        forward.Normalize();
        float off = Vector3.Distance(body.position, captor.position + forward * HeldRow.HoldDistance);
        if (off > .05f)
            Check(false, $"{p}the held soldier must stand {HeldF(HeldRow.HoldDistance)} m before his captor ({at}, off by {HeldF(off)} m, "
                + $"captor={actor.Captor.name} id={actor.Captor.NetworkObjectId} at {captor.position}, body at {body.position})");
        if (HeldRow.Triggers.Count > 0)
            Check(false, $"{p}no Hit, Fire, Reload, Radio or Signal trigger may fire while a Masked holds the soldier ({at}, fired: {string.Join("; ", HeldRow.Triggers)})");
        if (!HeldRow.Still(actor.Soldier))
            Check(false, $"{p}HeldStill must be true while a Masked holds the soldier ({at}, HeldStill=False)");
    }

    // A turn is never a death: no ordinary KillEnemy or HandleDeadState, no Dead write, no death crossfade, no death state.
    private static void HeldNotDead(string scenario, HeldActor actor, float t)
    {
        string p = HeldRow.Row + " " + scenario + ": ", at = HeldAt(actor, t);
        int kills = world.DeathCount(actor.Soldier), deaths = world.DeadPresentationCount(actor.Soldier);
        if (kills != 0 || deaths != 0)
            Check(false, $"{p}the turn must never be an ordinary death ({at}, KillEnemy={kills}, HandleDeadState={deaths})");
        var trace = world.Presentations[actor.Animator];
        if (trace.DeadWrites != 0 || trace.DeathCrossfades != 0)
            Check(false, $"{p}the turn must never write Dead or cross-fade to a death clip ({at}, Dead writes={trace.DeadWrites}, death cross-fades={trace.DeathCrossfades})");
        var animator = actor.Animator;
        if (!animator.isActiveAndEnabled || !animator.isInitialized) return;
        int current = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        int next = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
        if (Array.IndexOf(HeldRow.DeathStates, current) >= 0 || Array.IndexOf(HeldRow.DeathStates, next) >= 0 || actor.Bool("Dead"))
            Check(false, $"{p}the held soldier must never enter a death state ({at}, state={HeldRow.Name(current)}, next={HeldRow.Name(next)}, Dead={actor.Bool("Dead")})");
    }

    public static async System.Threading.Tasks.Task RunHeldStill(Assembly assembly, Harmony parent)
    {
        const string Row = HeldRow.Row;
        const float Fps = HeldRow.Fps;
        string contractsPath = BlacksiteMovingRifleChecks.Argument("-contractsBundlePath");
        string equipmentPath = BlacksiteMovingRifleChecks.Argument("-equipmentBundlePath");
        if (contractsPath == null || equipmentPath == null)
            throw new Exception(Row + ": the row runs the actual soldier prefab and both controllers; pass -ContractsBundlePath and -EquipmentBundlePath to RunNative.ps1");

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var maskedPolicy = assembly.GetType(Ns + "MaskedVsSoldiersPolicy", true);
        float killDelay = (float)AccessTools.Field(maskedPolicy, "KillDelaySeconds").GetValue(null);
        string aimLayerName = (string)AccessTools.Field(assembly.GetType(Ns + "BlacksiteAimPosePolicy", true), "AimLayerName").GetValue(null);
        float stationary = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteLocomotionSpeedTable", true), "StationaryBlend").GetValue(null);
        byte aimingFlag = (byte)AccessTools.Field(soldierType, "AimingPoseFlag").GetValue(null);
        byte directDamage = Convert.ToByte(Enum.Parse(assembly.GetType(Ns + "BlacksiteSoldierReactionKind", true), "DirectDamage"));
        var harmony = new Harmony(parent.Id + ".heldStill");
        var owned = new List<GameObject>();
        float savedCapture = Time.captureDeltaTime;
        object savedBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
        object savedAttempted = AccessTools.Field(assetsType, "_attempted").GetValue(null);
        HeldRow.Clear();
        HeldRow.HoldDistance = (float)AccessTools.Field(maskedPolicy, "HoldDistance").GetValue(null);
        HeldRow.Captured = AccessTools.Field(soldierType, "_monsterCaptured");
        HeldRow.HeldStillProperty = AccessTools.Property(soldierType, "HeldStill");
        HeldRow.UpdateSpawned = AccessTools.Method(soldierType, "UpdateSpawned");
        world = new World(assembly, parent);
        try
        {
            void Boundary(MethodBase method, Type owner, string prefix)
            {
                if (method == null) throw new Exception(Row + ": fixture boundary " + prefix + " has no production method");
                harmony.Patch(method, prefix: new HarmonyMethod(owner, prefix));
            }
            var rifle = typeof(BlacksiteMovingRifleChecks);
            foreach (var type in new[] { typeof(StartOfRound), typeof(RoundManager), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(NetworkManager) })
                foreach (string name in new[] { "Start", "Update", "LateUpdate", "FixedUpdate" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Boundary(method, rifle, "Skip"); }
            // The installed base Start expects a spawned scene enemy; the soldier's own Start runs.
            Boundary(AccessTools.Method(typeof(EnemyAI), "Start"), rifle, "Skip");
            Boundary(AccessTools.Method(typeof(EnemyAI), "Update"), typeof(HeldRow), "Unowned");
            Boundary(AccessTools.Method(soldierType, "Update"), typeof(HeldRow), "Unowned");
            Boundary(AccessTools.Method(soldierType, "UpdateServerAuthority"), typeof(HeldRow), "HostTick");
            Boundary(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), rifle, "True");
            Boundary(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), rifle, "WriteWeapon");
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Boundary(AccessTools.Method(soldierType, name), rifle, "Skip");
            Boundary(AccessTools.Method(typeof(Animator), "SetTrigger", new[] { typeof(int) }), typeof(HeldRow), "TriggerId");
            Boundary(AccessTools.Method(typeof(Animator), "SetTrigger", new[] { typeof(string) }), typeof(HeldRow), "TriggerName");
            world.Setup(assembly);
            world.Unskip(AccessTools.Method(soldierType, "ApplyReactionVisual"));
            world.Unskip(AccessTools.Method(soldierType, "UpdatePoseFlagsServer"));
            world.Manager.tempColliderResults = new Collider[64];
            StartOfRound.Instance.collidersRoomDefaultAndFoliage = 1 << 11;

            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath)) ?? AssetBundle.LoadFromFile(contractsPath);
            var prefab = contracts != null ? contracts.LoadAsset<GameObject>(prefabPath) : null;
            if (prefab == null) throw new Exception(Row + ": the actual soldier prefab loads from " + contractsPath);
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual")) ?? AssetBundle.LoadFromFile(equipmentPath);
            if (equipment == null) throw new Exception(Row + ": the equipment bundle loads from " + equipmentPath);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            var enemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType").Invoke(null, new object[] { prefab });
            var captorType = world.EnemyType("W4S1HeldMasked", 8);
            MaskedPlayerEnemy Captor(string name, Vector3 at)
            {
                var masked = world.Masked(name, captorType, at);
                masked.enabled = false;
                // World.Identity seeds only the NetworkObject's id; the hold and FindHeld read the behaviour's. Unseeded,
                // every captor is id 0 and B's host and client captors would each find the other's soldier in this shared
                // process (each peer's copy of the captor stands for its own spawned identity).
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(masked, masked.NetworkObject.NetworkObjectId);
                Check(masked.NetworkObjectId != 0UL, $"{Row} fixture: captor {name} must carry its own spawned id");
                return masked;
            }
            Time.captureDeltaTime = 1f / Fps;
            await BlacksiteMovingRifleChecks.NextFrame(); await BlacksiteMovingRifleChecks.NextFrame();

            // ---- A: the full hold and the turn (rifle, host) -----------------------------------------
            var captorA = Captor("HeldCaptorA", world.Origin + new Vector3(-30f, 0f, -30f));
            var a = HeldSoldier(assembly, prefab, enemyType, owned, "HeldRiflemanA", captorA, 17880401UL, 11, false, null);
            var onlyA = new[] { a };
            await BlacksiteMovingRifleChecks.NextFrame();
            await HeldPrelude(onlyA, true, aimingFlag);
            HeldBind(a, aimLayerName);
            float walkedA = a.Float("Speed"), aimedA = a.AimPose != null ? (float)Get(a.AimPose, "_poseWeight") : 0f;
            Check(walkedA > stationary, $"{Row} fixture: the prelude must leave Speed history for the hold to settle (Speed={HeldF(walkedA)})");
            world.ExpectedSpawnSoldier = a.Soldier;
            float grabAt = await HeldGrab(onlyA);
            float t = 0f;
            bool turned = false;
            for (int frame = 0, cap = Mathf.CeilToInt((killDelay + .5f) * Fps); !turned && frame < cap; frame++)
            {
                await HeldFrame(onlyA, true);
                t = Time.time - grabAt;
                turned = (bool)Prop(a.Soldier, "IsConverted");
                HeldNotDead("A", a, t);
                if (!turned && t >= HeldRow.CheckFrom - 1e-4f) HeldCheck("A", a, t);
            }
            HeldRow.Recording = false;
            Check(turned, $"{Row} A: the {HeldF(killDelay)} s step must turn the held soldier ({HeldAt(a, t)}, IsConverted=False)");
            Check(Mathf.Abs(t - killDelay) <= 1.5f / Fps, $"{Row} A: the turn must come at vanilla's {HeldF(killDelay)} s kill moment ({HeldAt(a, t)})");
            Check(world.Spawns.Count == 1 && (ulong)Prop(a.Soldier, "ConvertedIntoId") == world.Spawns[0].NetworkObjectId && !world.Held(a.Soldier, captorA),
                $"{Row} A: the turn must raise one Masked, name it and release the hold ({HeldAt(a, t)}, spawns={world.Spawns.Count})");
            float turnedAt = t;
            for (int frame = 0; frame < 5; frame++)
            {
                await HeldFrame(onlyA, false);
                HeldNotDead("A", a, Time.time - grabAt);
            }
            Debug.Log($"PASS Masked {Row} A (#1788 W4-S1): the actual rifleman walked and aimed for {HeldF(HeldRow.PreludeSeconds)} s "
                + $"(Speed {HeldF(walkedA)}, aim pose {HeldF(aimedA)}); from +{HeldF(HeldRow.CheckFrom)} s of the hold to the turn at "
                + $"+{HeldF(turnedAt)} s, on real {Fps:0} Hz frames with the captor drifting {HeldF(HeldRow.Drift)} m/s, the locomotion, turn "
                + "and pose parameters read 0, Stance/IdentitySeed/AnimationPhase stayed frozen, the aim layer and pose weight 0, layer 0 "
                + $"StandingPatrol, no gesture trigger, the body pinned {HeldF(HeldRow.HoldDistance)} m before the captor and facing it; the "
                + $"turn raised Masked {world.Spawns[0].NetworkObjectId} with no KillEnemy, HandleDeadState, Dead write, death cross-fade or death state.");

            // ---- B: the baton raider, on the host and on a client, through a mid-hold reaction -----------
            var captorB = Captor("HeldCaptorB", world.Origin + new Vector3(0f, 0f, -30f));
            var mirrorB = Captor("HeldCaptorBClient", world.Origin + new Vector3(0f, 0f, -50f));
            var b = HeldSoldier(assembly, prefab, enemyType, owned, "HeldRaiderB", captorB, 17880402UL, 12, true, null);
            await BlacksiteMovingRifleChecks.NextFrame();
            // The same member as a client spawns him: his Start applies the replicated state without authority.
            var bc = HeldSoldier(assembly, prefab, enemyType, owned, "HeldRaiderBClient", mirrorB, 17880403UL, 12, true, b);
            world.Server = false;
            try { await BlacksiteMovingRifleChecks.NextFrame(); }
            finally { world.Server = true; }
            var pairB = new[] { b, bc };
            await HeldPrelude(pairB, false, aimingFlag);
            foreach (var actor in pairB)
            {
                HeldBind(actor, aimLayerName);
                Check(actor.Float("Speed") > stationary,
                    $"{Row} fixture: the prelude must leave Speed history for the hold to settle ({actor.Who}Speed={HeldF(actor.Float("Speed"))})");
            }
            grabAt = await HeldGrab(pairB);
            int reactFrame = -1;
            int reactIndex = Mathf.RoundToInt(HeldRow.ReactAt * Fps), holdB = Mathf.RoundToInt(HeldRow.BatonSeconds * Fps);
            for (int frame = 1; frame <= holdB; frame++)
            {
                bool react = frame == reactIndex;
                await HeldFrame(pairB, true, () =>
                {
                    if (!react) return;
                    reactFrame = Time.frameCount;
                    foreach (var actor in pairB) HeldReact(actor, directDamage);
                });
                t = Time.time - grabAt;
                if (react)
                    foreach (var actor in pairB)
                    {
                        ushort sequence = (ushort)Get(Prop(Get(actor.Soldier, "_spawnState"), "Value"), "ReactionSequence");
                        Check((ushort)Get(actor.Soldier, "_lastAppliedReactionSequence") == sequence,
                            $"{Row} fixture: the replicated DirectDamage reaction must reach ApplySpawnState ({HeldAt(actor, t)})");
                        if (actor.Has("Hit", AnimatorControllerParameterType.Trigger) && actor.Animator.GetBool("Hit"))
                            Check(false, $"{Row} B: a DirectDamage reaction during the hold must not set the Hit trigger ({HeldAt(actor, t)}, Hit=True)");
                    }
                if (t >= HeldRow.CheckFrom - 1e-4f)
                    foreach (var actor in pairB) HeldCheck("B", actor, t);
            }
            Check(reactFrame > 0, $"{Row} fixture: the reaction must land mid-hold");
            // The end: a stun on both peers' captor; the host releases, and the client then receives the cleared hold.
            // The client's stunned captor ends its presentation, but its victim stays held still until the hold clears.
            await HeldFrame(pairB, false, () => { captorB.stunNormalizedTimer = 1f; mirrorB.stunNormalizedTimer = 1f; });
            t = Time.time - grabAt;
            Check(!HeldRow.Still(b.Soldier) && !HeldRow.IsCaptured(b.Soldier),
                $"{Row} B: the host's release must end the hold on the stun frame ({HeldAt(b, t)}, HeldStill={HeldRow.Still(b.Soldier)}, captured={HeldRow.IsCaptured(b.Soldier)})");
            Check(HeldRow.Still(bc.Soldier) && HeldRow.IsCaptured(bc.Soldier),
                $"{Row} B: the client must stay held still until the cleared hold arrives ({HeldAt(bc, t)}, HeldStill={HeldRow.Still(bc.Soldier)}, captured={HeldRow.IsCaptured(bc.Soldier)})");
            await HeldFrame(pairB, false, () => HeldReceiveHold(bc, 0UL, "None"));
            HeldRow.Recording = false;
            t = Time.time - grabAt;
            foreach (var actor in pairB)
                Check(!HeldRow.Still(actor.Soldier) && !HeldRow.IsCaptured(actor.Soldier),
                    $"{Row} B: the stun must end the hold ({HeldAt(actor, t)}, HeldStill={HeldRow.Still(actor.Soldier)}, captured={HeldRow.IsCaptured(actor.Soldier)})");
            Debug.Log($"PASS Masked {Row} B (#1788 W4-S1): the actual baton raider on the bundle's baton controller, held {HeldF(HeldRow.BatonSeconds)} s "
                + $"on the host and on a client presenting the replicated _predatorHold through AfterUpdate under client authority: from "
                + $"+{HeldF(HeldRow.CheckFrom)} s the same hold invariants on both, layer 0 StandingPatrol and never BatonHit; a replicated "
                + $"DirectDamage reaction at +{HeldF(HeldRow.ReactAt)} s reached ApplyReactionVisual on both and set no Hit trigger, no BatonHit "
                + "and no AnimationPhase/IdentitySeed change; the stun's host release ended the hold there at once, and the client stayed "
                + "held still until the cleared _predatorHold arrived, then ended it.");

            // ---- C: the stun rescue hands the rifleman back to the ordinary writer ---------------------
            var captorC = Captor("HeldCaptorC", world.Origin + new Vector3(30f, 0f, -30f));
            var c = HeldSoldier(assembly, prefab, enemyType, owned, "HeldRiflemanC", captorC, 17880404UL, 13, false, null);
            var onlyC = new[] { c };
            await BlacksiteMovingRifleChecks.NextFrame();
            await HeldPrelude(onlyC, true, aimingFlag);
            HeldBind(c, aimLayerName);
            Check(c.Float("Speed") > stationary, $"{Row} fixture: the prelude must leave Speed history for the hold to settle (Speed={HeldF(c.Float("Speed"))})");
            grabAt = await HeldGrab(onlyC);
            for (int frame = 1, holdC = Mathf.RoundToInt(HeldRow.RescueAt * Fps); frame < holdC; frame++)
            {
                await HeldFrame(onlyC, true);
                t = Time.time - grabAt;
                if (t >= HeldRow.CheckFrom - 1e-4f) HeldCheck("C", c, t);
            }
            float heldPhase = c.Float("AnimationPhase");
            // The existing stun-rescue row's trigger: the host's step releases the living soldier on this frame.
            await HeldFrame(onlyC, false, () => captorC.stunNormalizedTimer = 1f);
            HeldRow.Recording = false;
            t = Time.time - grabAt;
            Check(!world.Held(c.Soldier, captorC) && !HeldRow.IsCaptured(c.Soldier) && !(bool)Prop(c.Soldier, "IsConverted"),
                $"{Row} C: the stun must release the living soldier on the host ({HeldAt(c, t)})");
            Check(!HeldRow.Still(c.Soldier), $"{Row} C: HeldStill must end with the rescue ({HeldAt(c, t)}, HeldStill=True)");
            float roleSpeed = Mathf.Max(.1f, (float)Prop(c.Soldier, "AnimationRoleMoveSpeed"));
            float commanded = Mathf.Clamp01(HeldRow.Command / roleSpeed), peak = 0f;
            int resumed = -1, tracked = -1;
            for (int k = 0; k <= HeldRow.ResumeFrames; k++)
            {
                bool moving = k > HeldRow.StandFrames;
                if (k > 0)
                    await HeldFrame(onlyC, false, () =>
                    {
                        if (!moving) return;
                        Transform body = c.Soldier.transform;
                        Check(c.Soldier.agent.enabled && c.Soldier.agent.Warp(body.position - body.forward * (HeldRow.Command / Fps)),
                            $"{Row} fixture: the released soldier must be back on his agent for the commanded move");
                    });
                t = Time.time - grabAt;
                float speed = c.Float("Speed");
                peak = Mathf.Max(peak, speed);
                if (resumed < 0 && c.Float("AnimationPhase") != heldPhase) resumed = k;
                if (!moving && speed >= stationary)
                    Check(false, $"{Row} C: Speed must stay at rest after the rescue until the body moves - no burst from the hold ({HeldAt(c, t)}, Speed={HeldF(speed)})");
                if (speed > commanded + .1f)
                    Check(false, $"{Row} C: Speed must not spike after the rescue ({HeldAt(c, t)}, Speed={HeldF(speed)}, commanded move blend {HeldF(commanded)})");
                if (moving && tracked < 0 && speed >= stationary) tracked = k;
            }
            Check(resumed >= 0, $"{Row} C: AnimationPhase must move again within {HeldRow.ResumeFrames} frames of the rescue ({HeldAt(c, t)}, "
                + $"AnimationPhase={HeldF(c.Float("AnimationPhase"))}, held {HeldF(heldPhase)})");
            Check(tracked >= 0, $"{Row} C: Speed must track the commanded {HeldF(HeldRow.Command)} m/s move within {HeldF(HeldRow.ResumeFrames / Fps)} s of the rescue "
                + $"({HeldAt(c, t)}, Speed={HeldF(c.Float("Speed"))})");
            Debug.Log($"PASS Masked {Row} C (#1788 W4-S1): the hold invariants held to the stun at +{HeldF(HeldRow.RescueAt)} s; the host released the "
                + $"living rifleman, HeldStill ended on the release frame, AnimationPhase moved {resumed} frames after it, Speed stayed below "
                + $"{HeldF(stationary)} for the {HeldRow.StandFrames} still frames and tracked the commanded {HeldF(HeldRow.Command)} m/s move "
                + $"{tracked - HeldRow.StandFrames} frames after it began, peaking at {HeldF(peak)} (blend {HeldF(commanded)}): no burst from the hold.");
        }
        finally
        {
            HeldRow.Recording = false;
            try
            {
                world.Server = true;
                foreach (var go in owned) world.Own(go);
                world.Dispose();
            }
            finally
            {
                world = null;
                Time.captureDeltaTime = savedCapture;
                AccessTools.Field(assetsType, "_bundle").SetValue(null, savedBundle);
                AccessTools.Field(assetsType, "_attempted").SetValue(null, savedAttempted);
                harmony.UnpatchSelf();
                HeldRow.Clear();
            }
        }
    }
}
