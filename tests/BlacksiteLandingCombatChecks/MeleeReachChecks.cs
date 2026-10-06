using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 S2.1b. The melee connect envelope, measured on the real equipment bundle, and the policy
// numbers derived from it.
//
// S2.3 proved the defect and refused to fix it: the authored arc puts the weapon head far enough out
// that a contact at 1.00 m or 1.30 m was passed over while 1.60 m and 1.75 m connected, yet S2.1
// placed the close-in goal at 1.15 m and called [1.15, 1.60] its settled range. This fixture stops
// guessing. It sweeps the whole plausible band with the production TickBatonSweep against the real
// BatonAttack0/1/2 clips and reports, per swing, exactly which root distances the arc accepts a
// player-sized contact at - across the facing cone and across a floor step - and then asserts that
// the shipped stand-off, gate and minimum range sit inside that measured band with margin.
//
// Honest limits, all deliberate:
//  - The headless editor run is one synchronous frame, so the animator is sampled by hand. The
//    full geometry map uses a 60 Hz frame grid; the level-ahead reach contract additionally varies
//    the frame rate and the swing start's phase within a frame. Production builds every capsule.
//  - The sweep itself, its occlusion casts, the contact geometry and line of sight are production
//    and run against real colliders. Network dispatch, player damage application and combat
//    eligibility are boundaries, as they are in the cadence fixture.
//  - A floor offset is a pure vertical displacement of the contact capsule - a contact on a kerb or
//    a step - not a second baked floor. The sweep is geometry; what it stands on does not enter it.
public static class BlacksiteMeleeReachChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Fps = 60f, Dt = 1f / Fps;
    private static double clock;
    private static readonly List<GameObject> owned = new List<GameObject>();
    private static readonly List<string> failures = new List<string>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool Damage() => false;
    private static int rpcSends;
    private static bool ImpactRpc() { rpcSends++; return false; }
    private static bool OneShot() => false;

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) failures.Add(why); }
    private static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    // One measured band: the distances a single (swing, bearing, floor) column accepted.
    private sealed class Band
    {
        internal float Min = float.PositiveInfinity, Max = float.NegativeInfinity;
        internal int Accepted, Gaps;
        internal bool Any => Accepted > 0;
        internal void Add(float distance, bool hit, bool previousHit)
        {
            if (!hit) return;
            if (Accepted > 0 && !previousHit) Gaps++;
            Accepted++;
            Min = Mathf.Min(Min, distance); Max = Mathf.Max(Max, distance);
        }
        public override string ToString() => Any ? "[" + F(Min) + "," + F(Max) + "]" + (Gaps > 0 ? "!" + Gaps : string.Empty) : "none";
    }

    public static void Run(Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int c = Array.IndexOf(args, "-contractsBundlePath"), e = Array.IndexOf(args, "-equipmentBundlePath");
        if (c < 0 || e < 0) { Debug.LogWarning("UNRESOLVED melee reach: pass contracts and equipment bundles"); return; }

        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .First(a => a.GetName().Name == "Y4NGZCompany" && a.GetType(Ns + "BlacksiteCombatPolicy", false) != null);
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var batonPolicy = assembly.GetType(Ns + "BlacksiteBatonPolicy", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteBatonSnapshot", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteBatonPhase", true);
        var activeFrom = AccessTools.Method(batonPolicy, "ActiveFrom", new[] { typeof(int) });
        var activeUntil = AccessTools.Method(batonPolicy, "ActiveUntil", new[] { typeof(int) });
        var durationMethod = AccessTools.Method(batonPolicy, "Duration", new[] { typeof(int) });
        float ActiveFrom(int s) => (float)activeFrom.Invoke(null, new object[] { s });
        float ActiveUntil(int s) => (float)activeUntil.Invoke(null, new object[] { s });
        float Duration(int s) => (float)durationMethod.Invoke(null, new object[] { s });
        var connectInnerCall = AccessTools.Method(policyType, "BatonConnectInner", new[] { typeof(int) });
        var connectOuterCall = AccessTools.Method(policyType, "BatonConnectOuter", new[] { typeof(int) });

        // Degrading reflection: against the unchanged tree BatonAttackMinRange does not exist yet,
        // and this fixture must report a failed assertion about geometry, not a missing field.
        float Constant(Type type, string name, float fallback)
        { var field = AccessTools.Field(type, name); return field == null ? fallback : (float)field.GetValue(null); }
        float minRange = Constant(policyType, "BatonAttackMinRange", -1f);
        float attackRange = Constant(policyType, "BatonAttackRange", 1.8f);
        float standOff = Constant(policyType, "BatonStandOff", 1.15f);
        float approachStop = Constant(policyType, "BatonApproachStop", .25f);
        float slack = Constant(policyType, "BatonSettleSlack", .2f);
        float cone = Constant(policyType, "BatonFacingDegrees", 35f);
        float clearance = Constant(policyType, "BatonBodySeparation", .95f);
        float settled = standOff + approachStop + slack;
        const float Margin = .10f;
        // #874 S2.1r: the shaft sweep's own numbers, read the same degrading way. Against the
        // head-only tree they do not exist yet, so the fixture must fail an assertion about
        // geometry rather than throw on a missing field.
        float headOffset = Constant(batonPolicy, "HeadOffset", .57f);
        float headRadius = Constant(batonPolicy, "HeadRadius", .18f);
        float shaftRadius = Constant(batonPolicy, "ShaftRadius", -1f);

        var harmony = new Harmony(parent.Id + ".reach");
        AssetBundle contracts = null, equipment = null;
        NavMeshData surface = null; NavMeshDataInstance mesh = default;
        bool ownsContracts = false, ownsEquipment = false;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        clock = 7000d;
        failures.Clear(); owned.Clear();
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var m = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "ApplyAuthoritativePlayerDamage"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Damage)));
            harmony.Patch(AccessTools.Method(soldierType, "BatonImpactClientRpc"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(ImpactRpc)));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMeleeReachChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), "PlayOneShot", new[] { typeof(AudioClip) }),
                prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(OneShot)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteMeleeReachChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("ReachRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("ReachStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(ground);
            ground.name = "ReachGround"; ground.layer = 0;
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

            var openContracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
            var openEquipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime") != null);
            contracts = openContracts ?? AssetBundle.LoadFromFile(args[c + 1]);
            equipment = openEquipment ?? AssetBundle.LoadFromFile(args[e + 1]);
            ownsContracts = openContracts == null; ownsEquipment = openEquipment == null;
            Check(contracts != null && equipment != null, "the reach fixture loads the actual contracts and equipment bundles");
            if (contracts == null || equipment == null) throw new Exception(string.Join(" | ", failures));
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            ((System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();

            var prefab = contracts.LoadAsset<GameObject>("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
            Check(prefab != null, "the reach fixture loads the actual soldier visual prefab");
            if (prefab == null) throw new Exception(string.Join(" | ", failures));

            var go = new GameObject("ReachRaider"); owned.Add(go); go.transform.position = Vector3.zero;
            var agent = go.AddComponent<NavMeshAgent>();
            var soldier = (EnemyAI)go.AddComponent(soldierType);
            soldier.agent = agent;
            Call(Prop(soldier, "Navigator"), "Bind", agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 8744UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 8744UL);
            Set(soldier, "_index", 0);
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
            var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
            Set(spawnState, "IsConfigured", true); Set(spawnState, "Equipment", (byte)1); Set(spawn, "m_InternalValue", spawnState);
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
            Check(batonHand != null && batonModel != null,
                "the production presentation built the actual baton sockets and model from the bundle");
            if (batonHand == null || batonModel == null) throw new Exception(string.Join(" | ", failures));
            // A swing holds the weapon in the hand; park it there once instead of running the whole
            // presentation per sample. Nothing else about the model's transform is touched.
            batonModel.transform.SetParent(batonHand, false);
            batonModel.transform.localPosition = Vector3.zero; batonModel.transform.localRotation = Quaternion.identity;

            // The baton's own geometry, measured rather than assumed, because the shaft sweep's
            // radius is derived from it. Every vertex of every mesh under the model is expressed in
            // the model's own local frame - the frame the production sweep builds its grip and head
            // points in - and bucketed into 0.05 m slabs along its +Y axis. The "shaft" is what the
            // head sphere does not already cover: local y below HeadOffset - HeadRadius.
            var meshMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var meshMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var slabs = new SortedDictionary<int, float>();
            float measuredShaftRadius = 0f, measuredHeadRadius = 0f;
            int meshVertices = 0;
            void Accumulate(Mesh source, Transform owner)
            {
                if (source == null || owner == null) return;
                var toLocal = batonModel.transform.worldToLocalMatrix * owner.localToWorldMatrix;
                // The shipped bundle disables runtime-readable mesh access.
                // Editor mesh data reads its real vertices without changing that import contract.
                using (var meshData = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source))
                using (var vertices = new NativeArray<Vector3>(meshData[0].vertexCount, Allocator.Temp,
                    NativeArrayOptions.UninitializedMemory))
                {
                    meshData[0].GetVertices(vertices);
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 p = toLocal.MultiplyPoint3x4(vertices[i]);
                        meshVertices++;
                        meshMin = Vector3.Min(meshMin, p); meshMax = Vector3.Max(meshMax, p);
                        float radial = Mathf.Sqrt(p.x * p.x + p.z * p.z);
                        int slab = Mathf.FloorToInt(p.y / .05f);
                        slabs[slab] = slabs.TryGetValue(slab, out float held) ? Mathf.Max(held, radial) : radial;
                        if (p.y < headOffset - headRadius) measuredShaftRadius = Mathf.Max(measuredShaftRadius, radial);
                        else measuredHeadRadius = Mathf.Max(measuredHeadRadius, Vector3.Distance(p, new Vector3(0, headOffset, 0)));
                    }
                }
            }
            foreach (var filter in batonModel.GetComponentsInChildren<MeshFilter>(true)) Accumulate(filter.sharedMesh, filter.transform);
            foreach (var skin in batonModel.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Accumulate(skin.sharedMesh, skin.transform);
            Debug.Log($"S21B_BATONMESH vertices={meshVertices} localMin={meshMin.ToString("F3")} localMax={meshMax.ToString("F3")} "
                + $"headOffset={headOffset.ToString("0.000", CultureInfo.InvariantCulture)} headRadius={headRadius.ToString("0.000", CultureInfo.InvariantCulture)} "
                + $"shaftBelow={(headOffset - headRadius).ToString("0.000", CultureInfo.InvariantCulture)} "
                + $"measuredShaftRadius={measuredShaftRadius.ToString("0.0000", CultureInfo.InvariantCulture)} "
                + $"measuredHeadRadius={measuredHeadRadius.ToString("0.0000", CultureInfo.InvariantCulture)} "
                + "slabs=" + string.Join(",", slabs.Select(s => (s.Key * .05f).ToString("0.00", CultureInfo.InvariantCulture) + ":" + s.Value.ToString("0.0000", CultureInfo.InvariantCulture))));
            Check(meshVertices > 0, "the reach fixture reads the actual baton mesh geometry out of the equipment bundle");
            Check(shaftRadius > 0f,
                "the baton policy names a shaft radius for the sweep rather than testing the weapon head alone: "
                + $"BlacksiteBatonPolicy.ShaftRadius={F(shaftRadius)}");
            Check(shaftRadius >= measuredShaftRadius - 1e-4f && shaftRadius <= measuredShaftRadius + .01f + 1e-4f,
                "the authored shaft radius is the measured half-thickness of the real baton mesh below the head sphere, rounded up to the "
                + $"centimetre, and nothing more: authored={shaftRadius.ToString("0.0000", CultureInfo.InvariantCulture)}, "
                + $"measured={measuredShaftRadius.ToString("0.0000", CultureInfo.InvariantCulture)}");
            Check(Mathf.Abs(headRadius - .18f) < 1e-4f && Mathf.Abs(headOffset - .57f) < 1e-4f,
                $"the head offset and head radius are unchanged: offset={F(headOffset)}, radius={F(headRadius)}");

            // The contact: the player's own controller capsule - radius 0.4, height 2.5, centre
            // 1.28 up - standing on the same floor. It is a CapsuleCollider rather than a
            // CharacterController on purpose: measured here (S21B_VARIANT), a CharacterController
            // added in a batch-mode editor session is returned by neither Physics.OverlapCapsule
            // nor Physics.OverlapSphere, so a controller contact would silently measure an empty
            // envelope. The geometry the sweep tests against is identical either way. #1219 F1: on
            // the Player layer (3), with PlayerControllerB on the collider's own object, which is
            // what the shovel-mask resolver accepts - and outside the layer-0 sight mask, as in play.
            var contact = new GameObject("ReachContact"); owned.Add(contact); contact.layer = 3;
            var player = contact.AddComponent<FixturePlayer>();
            player.isInsideFactory = false;
            var body = contact.AddComponent<CapsuleCollider>();
            body.radius = .4f; body.height = 2.5f; body.center = new Vector3(0, 1.28f, 0);
            var hitTargets = Get(soldier, "_batonHitTargets");
            var baton = Get(soldier, "_baton");

            // Where the hand was on the frame a sweep was accepted. The production occlusion cast
            // starts there, so it is what decides whether a given blocker is in front of the hand.
            Vector3 acceptGrip = Vector3.zero, acceptHead = Vector3.zero;
            // The full map uses 60 Hz. The timing grid below varies these two values without
            // changing the authored clips, hit windows or production sweep.
            float sweepDt = Dt, sweepPhase = 0f;
            bool Sweep(int swing)
            {
                var state = Prop(baton, "Value");
                Set(state, "Phase", Enum.Parse(phaseType, "Swing")); Set(state, "Swing", (byte)swing);
                Set(state, "Started", 7000d); Set(state, "Sequence", (uint)(9100 + swing));
                Set(baton, "m_InternalValue", state);
                Call(hitTargets, "Clear");
                Set(soldier, "_hasBatonHead", false);
                Set(soldier, "_batonLastElapsed", 0f);
                rpcSends = 0;
                int first = Mathf.FloorToInt(ActiveFrom(swing) / sweepDt - sweepPhase) - 1;
                int last = Mathf.CeilToInt(ActiveUntil(swing) / sweepDt - sweepPhase) + 1;
                float duration = Duration(swing);
                for (int frame = first; frame <= last; frame++)
                {
                    float elapsed = (frame + sweepPhase) * sweepDt;
                    clock = 7000d + elapsed;
                    animator.Play("BatonAttack" + swing, 0, elapsed / duration);
                    animator.Update(0f);
                    sweep.Invoke(soldier, null);
                    if (rpcSends > 0)
                    {
                        acceptGrip = batonModel.transform.position;
                        acceptHead = batonModel.transform.TransformPoint(new Vector3(0, headOffset, 0));
                        return true;
                    }
                }
                return false;
            }

            bool ConnectsAt(int swing, Vector3 position)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                contact.transform.position = position;
                Physics.SyncTransforms();
                return Sweep(swing);
            }

            bool Connects(int swing, float bearing, float distance, float floor)
                => ConnectsAt(swing, Quaternion.Euler(0, bearing, 0) * Vector3.forward * distance + Vector3.up * floor);

            // The rearmost point either end of the weapon reaches inside its own hit window, in the
            // actor's forward axis. Nothing behind this plane is part of the strike.
            float WeaponRearZ(int swing)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                float rear = float.PositiveInfinity;
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1, last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    animator.Play("BatonAttack" + swing, 0, frame * Dt / Duration(swing));
                    animator.Update(0f);
                    rear = Mathf.Min(rear, batonModel.transform.position.z);
                    rear = Mathf.Min(rear, batonModel.transform.TransformPoint(new Vector3(0, headOffset, 0)).z);
                }
                return rear;
            }

            // Frame-by-frame evidence at stand-off includes the actual world weapon length, so a
            // silent scan can never be mistaken for a silent fixture.
            var handsProperty = AccessTools.Property(soldierType, "HandsUnavailable");
            void Diagnose(int swing, float distance)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                contact.transform.position = Vector3.forward * distance;
                Physics.SyncTransforms();
                var state = Prop(baton, "Value");
                Set(state, "Phase", Enum.Parse(phaseType, "Swing")); Set(state, "Swing", (byte)swing);
                Set(state, "Started", 7000d); Set(state, "Sequence", (uint)9200);
                Set(baton, "m_InternalValue", state);
                Call(hitTargets, "Clear"); Set(soldier, "_hasBatonHead", false); Set(soldier, "_batonLastElapsed", 0f);
                rpcSends = 0;
                var row = new StringBuilder();
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1, last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    float elapsed = frame * Dt;
                    clock = 7000d + elapsed;
                    animator.Play("BatonAttack" + swing, 0, elapsed / Duration(swing));
                    animator.Update(0f);
                    Vector3 grip = batonModel.transform.position;
                    Vector3 head = batonModel.transform.TransformPoint(new Vector3(0, headOffset, 0));
                    int before = rpcSends;
                    sweep.Invoke(soldier, null);
                    var around = Physics.OverlapSphere(head, headRadius, ~0, QueryTriggerInteraction.Collide);
                    row.Append(F(elapsed)).Append(":head=").Append(head.ToString("F2"))
                       .Append(",grip=").Append(grip.ToString("F2"))
                       .Append(",worldLength=").Append(F(Vector3.Distance(grip, head)))
                       .Append(",root=").Append(F(Vector3.Distance(Vector3.zero, head)))
                       .Append(",gapToContact=").Append(F(Vector3.Distance(head, body.ClosestPoint(head))))
                       .Append(",around=").Append(around.Length == 0 ? "-" : string.Join("+", around.Select(x => x.name)))
                       .Append(rpcSends > before ? ",HIT " : " ");
                }
                var sight = AccessTools.Method(soldierType, "HasLineOfSight", new[] { typeof(PlayerControllerB), typeof(string).MakeByRefType() });
                var sightArgs = new object[] { player, null };
                bool seen = (bool)sight.Invoke(soldier, sightArgs);
                Debug.Log($"S21B_DIAG swing={swing} distance={F(distance)} sight={seen} rays={sightArgs[1]} "
                    + $"hands={(handsProperty == null ? "?" : handsProperty.GetValue(soldier).ToString())} "
                    + $"rigScale={visual.transform.lossyScale.ToString("F3")} modelScale={batonModel.transform.lossyScale.ToString("F3")} "
                    + $"window={F(ActiveFrom(swing))}-{F(ActiveUntil(swing))} accepted={rpcSends} {row}");
            }
            for (int swing = 0; swing < 3; swing++) Diagnose(swing, standOff);

            // Where the swept weapon actually is inside its own window, in the actor's own frame.
            // This is the evidence that separates a sweep defect from an animation fact: the gap is
            // measured from the whole shaft, not from the head, against a crouched capsule parked
            // at the stand-off. A positive gap is clearance the swept weapon never closes.
            float gripFrontZ = float.NegativeInfinity;
            var shaftRows = new List<string>();
            float CrouchedShaftGap(int swing, float distance)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                contact.transform.position = Vector3.forward * distance;
                Physics.SyncTransforms();
                float gap = float.PositiveInfinity, gripLowY = float.PositiveInfinity, gripHighZ = float.NegativeInfinity;
                float headLowY = float.PositiveInfinity, headHighY = float.NegativeInfinity;
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1, last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    animator.Play("BatonAttack" + swing, 0, frame * Dt / Duration(swing));
                    animator.Update(0f);
                    Vector3 g = batonModel.transform.position, h = batonModel.transform.TransformPoint(new Vector3(0, headOffset, 0));
                    gripLowY = Mathf.Min(gripLowY, g.y); gripHighZ = Mathf.Max(gripHighZ, g.z);
                    headLowY = Mathf.Min(headLowY, h.y); headHighY = Mathf.Max(headHighY, h.y);
                    for (int s = 0; s <= 40; s++)
                    {
                        Vector3 p = Vector3.Lerp(g, h, s / 40f);
                        float radius = s == 40 ? headRadius : Mathf.Max(shaftRadius, 0f);
                        gap = Mathf.Min(gap, Vector3.Distance(p, body.ClosestPoint(p)) - radius);
                    }
                }
                gripFrontZ = Mathf.Max(gripFrontZ, gripHighZ);
                shaftRows.Add($"swing{swing}: gripLowY={F(gripLowY)} gripFrontZ={F(gripHighZ)} headY=[{F(headLowY)},{F(headHighY)}] crouchedGap@{F(distance)}m={gap.ToString("0.000", CultureInfo.InvariantCulture)}");
                return gap;
            }
            // The same measurement for the weapon head alone, swept between consecutive frames the
            // way production sweeps it. A positive result proves the head never came within its own
            // radius of the contact, so any hit there was the shaft's.
            float HeadGap(int swing, float distance)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                contact.transform.position = Vector3.forward * distance;
                Physics.SyncTransforms();
                float gap = float.PositiveInfinity;
                bool has = false; Vector3 previous = Vector3.zero;
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1, last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    animator.Play("BatonAttack" + swing, 0, frame * Dt / Duration(swing));
                    animator.Update(0f);
                    Vector3 h = batonModel.transform.TransformPoint(new Vector3(0, headOffset, 0));
                    if (has)
                        for (int s = 0; s <= 20; s++)
                        {
                            Vector3 p = Vector3.Lerp(previous, h, s / 20f);
                            gap = Mathf.Min(gap, Vector3.Distance(p, body.ClosestPoint(p)) - headRadius);
                        }
                    previous = h; has = true;
                }
                return gap;
            }

            body.height = 1.5f; body.center = new Vector3(0, .7f, 0);
            float[] crouchGap = new float[3];
            for (int swing = 0; swing < 3; swing++) crouchGap[swing] = CrouchedShaftGap(swing, standOff);
            body.height = 2.5f; body.center = new Vector3(0, 1.28f, 0);
            Debug.Log("S21B_SHAFT crouchCapsuleTop=1.45 " + string.Join(" | ", shaftRows));

            var bearings = new[] { 0f, 15f, -15f, 25f, -25f, 35f, -35f };
            var floors = new[] { 0f, .3f, -.3f };
            const float From = .6f, To = 2.8f, StepMetres = .05f;
            int steps = Mathf.RoundToInt((To - From) / StepMetres);

            var perSwing = new Band[3];
            var dead = new List<string>();
            var ahead = new Band[3];
            float[] swingIntersectionMin = new float[3], swingIntersectionMax = new float[3];
            for (int swing = 0; swing < 3; swing++)
            {
                perSwing[swing] = new Band();
                swingIntersectionMin[swing] = float.NegativeInfinity; swingIntersectionMax[swing] = float.PositiveInfinity;
                foreach (float floor in floors)
                {
                    var row = new StringBuilder();
                    foreach (float bearing in bearings)
                    {
                        var band = new Band();
                        bool previous = false;
                        for (int i = 0; i <= steps; i++)
                        {
                            float distance = From + i * StepMetres;
                            bool hit = Connects(swing, bearing, distance, floor);
                            band.Add(distance, hit, previous);
                            perSwing[swing].Add(distance, hit, true);
                            previous = hit;
                        }
                        row.Append(bearing.ToString("+0;-0;0")).Append("deg=").Append(band).Append(' ');
                        if (bearing == 0f && floor == 0f) ahead[swing] = band;
                        // A column that never connects cannot narrow an intersection - it empties
                        // it. Record it by name instead, so the evidence says which bearing or
                        // floor step the arc cannot serve rather than reporting an inverted band.
                        if (band.Any)
                        {
                            swingIntersectionMin[swing] = Mathf.Max(swingIntersectionMin[swing], band.Min);
                            swingIntersectionMax[swing] = Mathf.Min(swingIntersectionMax[swing], band.Max);
                        }
                        else dead.Add($"swing{swing}@{bearing:0}deg/{floor:+0.0;-0.0;0.0}m");
                    }
                    Debug.Log($"S21B_ENVELOPE swing={swing} floor={floor:+0.0;-0.0;0.0} {row}");
                }
                Debug.Log($"S21B_SWING swing={swing} union=[{F(perSwing[swing].Min)},{F(perSwing[swing].Max)}] "
                    + $"intersection=[{F(swingIntersectionMin[swing])},{F(swingIntersectionMax[swing])}] samples={perSwing[swing].Accepted}");
            }
            Debug.Log("S21B_DEAD count=" + dead.Count + " " + string.Join(" ", dead));
            // #874 S2.1r, residual 2. The shaft sweep closes the arcs radially, not laterally: the
            // ten empty columns are the bearings whose swing never travels to that side of the
            // actor at all, and no sweep geometry reaches where the weapon does not go. This is a
            // ratchet on the measurement, not an endorsement of it - a change that empties an
            // eleventh column fails here, and the column names are in the message.
            Check(dead.Count <= 10,
                $"no more than the ten measured lateral columns are empty: {dead.Count} of "
                + $"{3 * bearings.Length * floors.Length} never connect ({string.Join(" ", dead)})");
            // The derivation basis is the contact straight ahead on level ground, because that is
            // the geometry the close-in actually produces: the earliest hit window opens 0.800 s
            // after its swing starts and the actor turns at 300 deg/s, so a swing begun anywhere
            // inside the facing cone is square on a standing contact long before the head arrives.
            // The off-axis and floor-step columns are reported as a robustness map, not as the
            // basis: they describe a contact that side-steps or stands on a kerb mid-windup, and
            // they show the arcs are not symmetric - swing 1 loses the right edge of the cone and
            // swing 2 does not reach the left half of it at all.
            // The 0.05 m grid quantises both edges inwards: a reported minimum of 1.55 only says the
            // true wall is somewhere in (1.50, 1.55]. Both walls carry a margin, so refine them to
            // 0.01 m rather than throw 0.05 m of real envelope away on each side.
            float[] refinedMin = new float[3], refinedMax = new float[3];
            for (int swing = 0; swing < 3; swing++)
            {
                refinedMin[swing] = ahead[swing].Min; refinedMax[swing] = ahead[swing].Max;
                for (float d = ahead[swing].Min - StepMetres + .01f; d < ahead[swing].Min - 1e-4f; d += .01f)
                    if (Connects(swing, 0f, d, 0f)) { refinedMin[swing] = d; break; }
                for (float d = ahead[swing].Max + .01f; d < ahead[swing].Max + StepMetres - 1e-4f; d += .01f)
                    if (Connects(swing, 0f, d, 0f)) refinedMax[swing] = d; else break;
            }
            Debug.Log($"S21B_REFINED ahead001=[{string.Join(",", Enumerable.Range(0, 3).Select(s => "[" + F(refinedMin[s]) + "," + F(refinedMax[s]) + "]"))}]");
            float inner = refinedMin.Max(), outer = refinedMax.Min();
            float unionInner = perSwing.Min(b => b.Min), unionOuter = perSwing.Max(b => b.Max);
            Debug.Log($"S21B_DERIVED ahead=[{string.Join(",", ahead.Select(b => b.ToString()))}] inner={F(inner)} outer={F(outer)} "
                + $"union=[{F(unionInner)},{F(unionOuter)}] "
                + $"coneIntersectionMin=[{string.Join(",", swingIntersectionMin.Select(F))}] coneIntersectionMax=[{string.Join(",", swingIntersectionMax.Select(F))}] "
                + $"margin={F(Margin)} requiredMinRange>={F(inner + Margin)} requiredGate<={F(outer - Margin)} "
                + $"widthAvailable={F(outer - inner)} widthNeeded={F(4 * Margin + approachStop + slack)}");
            Check(inner > 0 && outer >= inner + 4 * Margin + approachStop + slack - 2e-3f,
                $"the authored arcs share a connect envelope straight ahead wide enough to host a settle band: inner={F(inner)}, outer={F(outer)}");
            Check(ahead.All(b => b.Gaps == 0),
                $"the connect envelope of each swing is one contiguous band, not a set of slivers: {string.Join(",", ahead.Select(b => b.ToString()))}");
            // #874 S2.1r, residual 3 of the head-only sweep: its inner wall was 1.52 m, so a contact
            // that had walked in to the lane clearance stood under the arc rather than inside it and
            // the whole close-in depended on backing it out again. With the shaft swept the inner
            // wall reaches the clearance itself, so the back-out is a choice about spacing and not a
            // requirement of the geometry.
            Check(inner <= clearance + Margin + 1e-4f,
                $"the shared connect envelope reaches in to within the margin of the lane clearance, so nothing the close-in can be standing "
                + $"beside is under the arc: inner={F(inner)}, clearance={F(clearance)}, margin={F(Margin)}");

            // #1219 integration: a faster attack samples different chords of the authored arc.
            // A gate calibrated to one 60 Hz phase can admit contacts beyond another frame grid's
            // safety margin. Measure the common straight-ahead band, not copied policy literals.
            float[] timingInner = (float[])refinedMin.Clone(), timingOuter = (float[])refinedMax.Clone();
            foreach (int fps in new[] { 30, 60, 120 })
            {
                int phases = fps == 30 ? 8 : 4;
                for (int phase = 0; phase < phases; phase++)
                {
                    sweepDt = 1f / fps;
                    sweepPhase = (float)phase / phases;
                    for (int swing = 0; swing < 3; swing++)
                    {
                        var band = new Band();
                        bool previous = false;
                        for (int sample = 0; sample <= 220; sample++)
                        {
                            float distance = From + sample * .01f;
                            bool hit = Connects(swing, 0f, distance, 0f);
                            band.Add(distance, hit, previous);
                            previous = hit;
                        }
                        string row = $"fps={fps} phase={sweepPhase:0.000} swing={swing} band={band}";
                        Debug.Log("S1219_REACH_GRID " + row);
                        Check(band.Any && band.Gaps == 0, "the frame-grid connect band is contiguous: " + row);
                        Check(minRange >= band.Min + Margin - 1e-4f
                              && attackRange <= band.Max - Margin + 1e-4f,
                            $"the whole attack gate clears the frame-grid envelope by {F(Margin)} m: "
                            + row + $" gate=[{F(minRange)},{F(attackRange)}]");
                        Check(Connects(swing, 0f, standOff - approachStop - slack, 0f)
                              && Connects(swing, 0f, settled, 0f),
                            "both extremes of an arrived contact are struck on the frame grid: " + row);
                        timingInner[swing] = Mathf.Max(timingInner[swing], band.Min);
                        timingOuter[swing] = Mathf.Min(timingOuter[swing], band.Max);
                    }
                }
            }
            sweepDt = Dt; sweepPhase = 0f;
            for (int swing = 0; swing < 3; swing++)
            {
                float recordedInner = (float)connectInnerCall.Invoke(null, new object[] { swing });
                float recordedOuter = (float)connectOuterCall.Invoke(null, new object[] { swing });
                Check(recordedInner >= timingInner[swing] - 1e-4f
                      && recordedOuter <= timingOuter[swing] + 1e-4f,
                    $"the predictive swing band fits the measured frame-grid intersection: swing={swing} "
                    + $"recorded=[{F(recordedInner)},{F(recordedOuter)}] "
                    + $"measured=[{F(timingInner[swing])},{F(timingOuter[swing])}]");
            }

            // The crouched contact: the same scan on the shorter capsule, at floor level.
            var crouchBands = new Band[3];
            var crouchAhead = new Band[3];
            for (int swing = 0; swing < 3; swing++)
            {
                body.height = 1.5f; body.center = new Vector3(0, .7f, 0);
                var band = new Band();
                var row = new StringBuilder();
                foreach (float bearing in bearings)
                {
                    bool previous = false;
                    var column = new Band();
                    for (int i = 0; i <= steps; i++)
                    {
                        float distance = From + i * StepMetres;
                        bool hit = Connects(swing, bearing, distance, 0f);
                        column.Add(distance, hit, previous); band.Add(distance, hit, true); previous = hit;
                    }
                    if (bearing == 0f) crouchAhead[swing] = column;
                    row.Append(bearing.ToString("+0;-0;0")).Append("deg=").Append(column).Append(' ');
                }
                crouchBands[swing] = band;
                Debug.Log($"S21B_CROUCH swing={swing} union=[{F(band.Min)},{F(band.Max)}] {row}");
            }
            var crouchEdges = new List<string>();
            foreach (float edge in new[] { inner, outer, standOff, settled })
                foreach (int swing in new[] { 0, 1, 2 })
                    crouchEdges.Add($"swing{swing}@{F(edge)}m=" + (Connects(swing, 0f, edge, 0f) ? "hit" : "miss"));
            Debug.Log("S21B_CROUCHEDGES " + string.Join(" ", crouchEdges));

            // #874 S2.1r, residual 1, and the measured limit of what a sweep change can do about it.
            // A crouched contact's capsule tops out at 1.45 m. Swings 0 and 2 raise the whole weapon
            // over that height at the distances straight ahead where the arc is otherwise live -
            // S21B_SHAFT reports the clearance the shaft never closes - so no sweep geometry can
            // strike a crouched contact with them there without re-authoring the clip or inflating a
            // radius, and neither is in scope. What the shaft sweep does fix is the radial half of
            // the defect: the swing that does reach a crouched contact straight ahead now covers the
            // whole settle band contiguously, where the head-only sweep did not begin until 1.75 m -
            // three centimetres outside the stand-off - and every bearing in the cone is covered by
            // at least one swing across the whole settle band.
            body.height = 1.5f; body.center = new Vector3(0, .7f, 0);
            var crouchSettle = new List<string>();
            int crouchCovering = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                bool atStandOff = Connects(swing, 0f, standOff, 0f);
                bool atSettle = Connects(swing, 0f, settled, 0f);
                if (atStandOff && atSettle) crouchCovering++;
                crouchSettle.Add($"swing{swing}: standOff {F(standOff)}m={(atStandOff ? "hit" : "miss")}, settle {F(settled)}m={(atSettle ? "hit" : "miss")}, "
                    + $"band={crouchAhead[swing]}, shaftClearance={crouchGap[swing].ToString("0.000", CultureInfo.InvariantCulture)}");
                Check(crouchAhead[swing].Gaps == 0,
                    $"the crouched connect band of swing {swing} straight ahead is one contiguous band, not a set of slivers: {crouchAhead[swing]}");
                Check(atStandOff == atSettle && atStandOff == crouchAhead[swing].Any,
                    $"a swing that reaches a crouched contact straight ahead at all reaches it across the whole settle band, and one that does not "
                    + $"reaches it nowhere: swing {swing}, standOff={atStandOff}, settle={atSettle}, band={crouchAhead[swing]}");
                Check(crouchAhead[swing].Any || crouchGap[swing] > 0f,
                    $"a swing that never strikes a crouched contact straight ahead clears it by a measured height rather than by an accident of the "
                    + $"sweep: swing {swing}, clearance={crouchGap[swing].ToString("0.000", CultureInfo.InvariantCulture)} m");
                if (!crouchAhead[swing].Any) continue;
                Check(crouchAhead[swing].Min <= standOff + 1e-4f && crouchAhead[swing].Max >= settled - 1e-4f,
                    $"the crouched connect band of swing {swing} straight ahead contains the whole settle band [{F(standOff)},{F(settled)}]: {crouchAhead[swing]}");
            }
            Check(crouchCovering >= 1,
                $"at least one swing strikes a crouched contact straight ahead across the whole settle band: {string.Join("; ", crouchSettle)}");
            // Across the cone the guarantee is per bearing, not per swing.
            var crouchCone = new List<string>();
            foreach (float bearing in bearings.Where(b => Mathf.Abs(b) < cone + .01f))
            {
                int covering = 0;
                for (int swing = 0; swing < 3; swing++)
                    if (Connects(swing, bearing, standOff, 0f) && Connects(swing, bearing, settled, 0f)) covering++;
                crouchCone.Add($"{bearing:0}deg={covering}of3");
                Check(covering >= 1,
                    $"a crouched contact at {bearing:0} degrees is struck at both ends of the settle band by at least one swing: covering={covering}");
            }
            Debug.Log("S21B_CROUCHSETTLE " + string.Join(" ", crouchSettle) + " | cone " + string.Join(" ", crouchCone));

            // #1010 A2, the third stance: a 0.30 m body on the floor - a snare flea, which is the
            // shape the 2026-09-12 run met. It is the same scan as the crouched one above, on the
            // same grid, at the same bearings, with the only difference the capsule: a 0.15 m
            // radius sphere sitting on the floor instead of a 0.40 m capsule 1.5 or 2.5 m tall.
            //
            // Nothing the weapon is swept as reaches it. TickBatonSweep lays its capsules along the
            // animated weapon, which is held in hand_R, and S21B_SHAFT above measures the whole of
            // that between waist and shoulder height - which is exactly why a grounded flea passed
            // the reach gate at vgap=0, range=1.72, took a committed swing, and was passed clean
            // over in silence for 23 s. What connects here is the low-strike capsule the production
            // sweep now lays from the weapon head straight down to the soldier's own floor plane
            // for a contact whose whole collider is below BatonLowContactHeight. This block is the
            // measurement of that capsule, and it is production's own: nothing here reaches into
            // TickBatonSweep or changes what it lays.
            float savedRadius = body.radius;
            body.radius = .15f; body.height = .3f; body.center = new Vector3(0, .15f, 0);
            var lowAhead = new Band[3];
            var lowBands = new Band[3];
            for (int swing = 0; swing < 3; swing++)
            {
                var band = new Band();
                var row = new StringBuilder();
                foreach (float bearing in bearings)
                {
                    bool previous = false;
                    var column = new Band();
                    for (int i = 0; i <= steps; i++)
                    {
                        float distance = From + i * StepMetres;
                        bool hit = Connects(swing, bearing, distance, 0f);
                        column.Add(distance, hit, previous); band.Add(distance, hit, true); previous = hit;
                    }
                    if (bearing == 0f) lowAhead[swing] = column;
                    row.Append(bearing.ToString("+0;-0;0")).Append("deg=").Append(column).Append(' ');
                }
                lowBands[swing] = band;
                Debug.Log($"S21B_LOW swing={swing} union={band} {row}");
            }
            var lowSettle = new List<string>();
            int lowCovering = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                bool atStandOff = Connects(swing, 0f, standOff, 0f);
                bool atSettle = Connects(swing, 0f, settled, 0f);
                if (atStandOff && atSettle) lowCovering++;
                lowSettle.Add($"swing{swing}: standOff {F(standOff)}m={(atStandOff ? "hit" : "miss")}, settle {F(settled)}m={(atSettle ? "hit" : "miss")}, band={lowAhead[swing]}");
                Check(lowAhead[swing].Gaps == 0,
                    $"the low connect band of swing {swing} straight ahead is one contiguous band, not a set of slivers: {lowAhead[swing]}");
            }
            var lowCone = new List<string>();
            foreach (float bearing in bearings.Where(b => Mathf.Abs(b) < cone + .01f))
            {
                int covering = 0;
                for (int swing = 0; swing < 3; swing++)
                    if (Connects(swing, bearing, standOff, 0f) && Connects(swing, bearing, settled, 0f)) covering++;
                lowCone.Add($"{bearing:0}deg={covering}of3");
            }
            Debug.Log("S21B_LOWSETTLE " + string.Join(" ", lowSettle) + " | cone " + string.Join(" ", lowCone));
            // The assertion the close-in actually needs, and the only one this stance can carry: a
            // member standing anywhere in its own settle band strikes a 0.30 m body in front of it.
            // It is deliberately the same shape as the crouched guarantee - at least one swing
            // across the WHOLE band - and not a per-swing one, because the downward capsule follows
            // the head and the three arcs do not travel the same way.
            Check(lowCovering >= 1,
                "at least one swing strikes a 0.30 m body straight ahead across the whole settle band, which is the shape the waist-to-shoulder "
                + $"weapon capsules pass over: {string.Join("; ", lowSettle)}");
            Check(lowBands.Any(b => b.Any),
                $"a 0.30 m body is struck at all: {string.Join(" ", lowBands.Select(b => b.ToString()))}");
            // #1010 A2 (RunNative 2026-09-13), the widened half of this stance, measured rather than
            // implied. The low sweep lays TWO capsules per pose: the drop from the weapon head to
            // the floor, and the weapon's own shadow lying ON that floor from the grip's projection
            // to the head's. The shadow's near end puts a HeadRadius ground disc around the point
            // under the member's own hand, so a grounded body beside - or slightly behind - that
            // hand is struck where nothing but the head's arc could reach it before. That is a real
            // widening of where a grounded contact may be hit from, it is a judgement about how the
            // melee should feel rather than something a fixture can settle, and it is pinned here so
            // the review has the number instead of an inference.
            Vector3 GripAt(int swing, float pose)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                animator.Play("BatonAttack" + swing, 0,
                    Mathf.Lerp(ActiveFrom(swing), ActiveUntil(swing), pose) / Duration(swing));
                animator.Update(0f);
                return batonModel.transform.position;
            }
            var gripRows = new List<string>();
            int gripDisc = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                Vector3 grip = GripAt(swing, .5f);
                Vector3 under = new Vector3(grip.x, 0f, grip.z);
                bool struck = ConnectsAt(swing, under);
                if (struck) gripDisc++;
                gripRows.Add($"swing{swing}: grip=({F(grip.x)},{F(grip.y)},{F(grip.z)}) body at {F(new Vector2(under.x, under.z).magnitude)}m "
                    + $"on bearing {Mathf.Atan2(under.x, under.z) * Mathf.Rad2Deg:0}deg={(struck ? "hit" : "miss")}");
            }
            Debug.Log("S21B_LOWGRIP " + string.Join(" ", gripRows));
            Check(gripDisc == 3,
                "a 0.30 m body on the floor directly under the member's own hand is inside the ground disc the shadow "
                + $"capsule's grip end lays, on every swing: {string.Join("; ", gripRows)}");
            body.radius = savedRadius; body.height = 2.5f; body.center = new Vector3(0, 1.28f, 0);
            Physics.SyncTransforms();

            // #874 S2.1r, residual 3. The occlusion rule is the shaft's too, and it is exercised on
            // strikes the head demonstrably cannot make: each case below is a distance where HeadGap
            // stays positive across the whole window, so the accepted contact came from a shaft
            // capsule, and the blocker is placed from the measurement - between where the hand
            // actually was on the accepting frame and the contact's own near face - because a
            // production cast that starts at the hand cannot be blocked by something behind it.
            var railing = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(railing);
            railing.name = "ReachRailing"; railing.layer = 0;
            railing.transform.localScale = new Vector3(2.4f, 2f, .08f);
            railing.SetActive(false); Physics.SyncTransforms();
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(plate);
            plate.name = "ReachPlate"; plate.layer = 0;
            plate.transform.localScale = new Vector3(.5f, .5f, .04f);
            plate.SetActive(false); Physics.SyncTransforms();
            var occlusion = new List<string>();
            int occluded = 0, railed = 0;
            // A shaft strike happens where the weapon lies across the contact, and on these clips
            // the hand is already past the contact's near face when that happens - measured, not
            // assumed - so a wall in front of the actor is not between the two and correctly does
            // not block. What is between them is the production cast's own line: hand to the point
            // on the contact the accepted capsule reached. A plate on that line must block.
            // Rather than pick a case and hope, scan every distance of both stances for a strike the
            // head cannot make where anything can physically be interposed at all, and report what
            // the scan finds.
            int candidates = 0;
            foreach (bool crouched in new[] { false, true })
                for (int swing = 0; swing < 3; swing++)
                    for (int i = 0; i <= steps; i++)
                    {
                        float distance = From + i * StepMetres;
                        body.height = crouched ? 1.5f : 2.5f; body.center = new Vector3(0, crouched ? .7f : 1.28f, 0);
                        plate.SetActive(false); railing.SetActive(false); Physics.SyncTransforms();
                        if (!Connects(swing, 0f, distance, 0f)) continue;
                        if (HeadGap(swing, distance) <= 0f) continue;
                        Vector3 hand = acceptGrip, point = body.ClosestPoint(acceptHead), mid = Vector3.Lerp(hand, point, .5f);
                        float toContact = Vector3.Distance(mid, body.ClosestPoint(mid)), toActor = new Vector2(mid.x, mid.z).magnitude;
                        if (Vector3.Distance(hand, point) < .3f || toContact < .04f || toActor < .45f) continue;
                        candidates++;
                        if (occluded >= 3) continue;
                        plate.transform.SetPositionAndRotation(mid, Quaternion.LookRotation((point - hand).normalized, Vector3.up));
                        plate.SetActive(true); Physics.SyncTransforms();
                        bool through = Connects(swing, 0f, distance, 0f);
                        plate.SetActive(false); Physics.SyncTransforms();
                        occlusion.Add($"{(crouched ? "crouched" : "standing")}{swing}@{F(distance)}: hand={hand.ToString("F2")} point={point.ToString("F2")} "
                            + $"clearOfContact={F(toContact)} {(through ? "HIT" : "blocked")}");
                        Check(!through,
                            "a solid plate across the line the production occlusion cast actually runs - hand to accepted contact point - blocks a "
                            + $"strike the weapon head cannot make: swing {swing} at {F(distance)} m{(crouched ? " crouched" : string.Empty)}, plate "
                            + $"{F(toContact)} m clear of the contact and {F(toActor)} m out from the actor");
                        occluded++;
                    }
            body.height = 2.5f; body.center = new Vector3(0, 1.28f, 0);
            // On these clips the shaft crosses a contact only once the hand is already touching it,
            // so this scan is expected to find nothing to interpose. The check is that the
            // measurement and the assertion agree: if a case exists it must block, and if none does
            // the wall case below is what carries the rule.
            Check(candidates == occluded || occluded >= 3,
                $"every interposable strike the scan found was actually tested: candidates={candidates}, tested={occluded}");
            // And the plain case the S2.1b suite never covered: a wall across the front of a raider
            // whose hand never gets past it. This is the railing rule as a player meets it.
            body.height = 2.5f; body.center = new Vector3(0, 1.28f, 0);
            const float WallRange = 2.2f;
            float wallZ = (gripFrontZ + (WallRange - body.radius)) * .5f;
            Check(wallZ > gripFrontZ + .04f && wallZ < WallRange - body.radius - .04f,
                $"the occluding wall stands between the furthest the hand ever reaches and the contact: wallZ={F(wallZ)}, gripFrontZ={F(gripFrontZ)}, face={F(WallRange - body.radius)}");
            railing.transform.position = new Vector3(0, 1f, wallZ);
            for (int swing = 0; swing < 3; swing++)
            {
                railing.SetActive(false); Physics.SyncTransforms();
                bool open = Connects(swing, 0f, WallRange, 0f);
                railing.SetActive(true); Physics.SyncTransforms();
                bool through = Connects(swing, 0f, WallRange, 0f);
                railing.SetActive(false); Physics.SyncTransforms();
                occlusion.Add($"wall{swing}@{F(WallRange)}: open={(open ? "hit" : "MISS")} {(through ? "HIT" : "blocked")}");
                Check(open, $"the wall case is a real hit to begin with for swing {swing}: contact at {F(WallRange)} m with no wall");
                Check(!through, $"a wall at z={F(wallZ)} blocks swing {swing} against a contact at {F(WallRange)} m");
                if (open && !through) railed++;
            }
            Check(railed == 3, $"every swing is blocked by the wall in front of it: {railed} of 3");
            Debug.Log($"S21B_OCCLUSION shaftOnlyCandidates={candidates} tested={occluded} wallBlocked={railed} wallZ={F(wallZ)} gripFrontZ={F(gripFrontZ)} "
                + string.Join(" | ", occlusion));

            // Nothing behind the hand. The shaft runs from the grip forward to the head, so a
            // contact whose whole capsule sits half a metre behind the rearmost point either end of
            // the weapon reaches inside its window is never struck, at any swing.
            float rearZ = float.PositiveInfinity;
            for (int swing = 0; swing < 3; swing++) rearZ = Mathf.Min(rearZ, WeaponRearZ(swing));
            var behind = new List<string>();
            for (int swing = 0; swing < 3; swing++)
            {
                bool hit = ConnectsAt(swing, new Vector3(.9f, 0f, rearZ - .5f));
                behind.Add($"swing{swing}=" + (hit ? "HIT" : "clear"));
                Check(!hit,
                    $"the sweep of swing {swing} does not strike a contact standing beside the actor half a metre behind the weapon's own "
                    + $"rearmost plane: rearmost z={F(rearZ)}, contact centre z={F(rearZ - .5f)}, x=0.90");
            }
            Debug.Log($"S21B_BEHIND rearZ={F(rearZ)} contactZ={F(rearZ - .5f)} " + string.Join(" ", behind));

            // The overturned S2.1 pair, kept as evidence rather than as a claim in a comment: the
            // connect-at-settle assertion below, applied to the numbers this unit replaced. 1.15 m
            // was the stand-off and 1.60 m the worst settle its 0.25 m stop permitted.
            var overturned = new List<string>();
            foreach (float legacy in new[] { 1.15f, 1.60f })
                foreach (int swing in new[] { 0, 1, 2 })
                    foreach (float floor in floors)
                        overturned.Add($"swing{swing}@{F(legacy)}m/{floor:+0.0;-0.0;0.0}=" + (Connects(swing, 0f, legacy, floor) ? "hit" : "miss"));
            Debug.Log("S21B_OVERTURNED " + string.Join(" ", overturned));
            // The ordinary gate refuses an inner band that the close-quarters exemption can
            // physically strike. Measure both ends rather than pinning an obsolete gate default.
            float abortMargin = Constant(policyType, "SwingAbortMargin", -1f);
            if (connectInnerCall == null || abortMargin < 0f)
                throw new Exception($"#1019 S5: BatonConnectInner(int) or SwingAbortMargin is missing: margin={abortMargin}");
            float closeInner = (float)connectInnerCall.Invoke(null, new object[] { 1 });
            float refusedInner = closeInner - abortMargin;
            var refusedBand = new List<string>();
            foreach (float sample in new[] { refusedInner + .02f, minRange - .02f })
                foreach (int swing in new[] { 0, 1, 2 })
                    foreach (float floor in floors)
                        refusedBand.Add($"swing{swing}@{F(sample)}m/{floor:+0.0;-0.0;0.0}=" + (Connects(swing, 0f, sample, floor) ? "hit" : "miss"));
            Debug.Log($"S21B_REFUSED_BAND [{F(refusedInner)},{F(minRange)}) " + string.Join(" ", refusedBand));
            Check(refusedInner < minRange && refusedBand.Count(x => x.EndsWith("hit")) > 0,
                $"#1019 S5: the band the gate refuses is [{F(refusedInner)},{F(minRange)}) and the weapon physically reaches inside it "
                + $"({refusedBand.Count(x => x.EndsWith("hit"))} of {refusedBand.Count} sampled hits), which is what the close-quarters exemption is for");

            // ---- The assertions the S2.1 fixture lacked. --------------------------------------
            var settleEvidence = new List<string>();
            foreach (int swing in new[] { 0, 1, 2 })
                foreach (float floor in floors)
                {
                    bool atStandOff = Connects(swing, 0f, standOff, floor);
                    bool atSettle = Connects(swing, 0f, settled, floor);
                    if (floor == 0f)
                        settleEvidence.Add($"swing{swing}: standOff {F(standOff)}m={(atStandOff ? "hit" : "MISS")}, settle {F(settled)}m={(atSettle ? "hit" : "MISS")}");
                    Check(atStandOff,
                        $"a contact parked at the melee stand-off on a {floor:+0.0;-0.0;0.0} m floor step is actually struck by swing {swing}: standOff={F(standOff)}m, envelope=[{F(inner)},{F(outer)}]m");
                    Check(atSettle,
                        $"a contact parked at the worst settle the melee stop permits on a {floor:+0.0;-0.0;0.0} m floor step is actually struck by swing {swing}: settle={F(settled)}m, envelope=[{F(inner)},{F(outer)}]m");
                }
            // Off the nose the arcs are one-sided, so the guarantee weakens in a measured way rather
            // than silently: swing 0 alone covers the whole settle band at every bearing the cone
            // admits and every floor step, and at least two of the three swings always do.
            var coverage = new List<string>();
            foreach (float bearing in bearings.Where(b => Mathf.Abs(b) < cone + .01f))
                foreach (float floor in floors)
                    foreach (float distance in new[] { standOff, settled })
                    {
                        int connecting = 0;
                        bool broad = false;
                        foreach (int swing in new[] { 0, 1, 2 })
                        {
                            bool hit = Connects(swing, bearing, distance, floor);
                            if (hit) connecting++;
                            if (swing == 0) broad = hit;
                        }
                        coverage.Add($"{bearing:0}deg/{floor:+0.0;-0.0;0.0}m@{F(distance)}={connecting}of3");
                        Check(broad,
                            $"the broad swing connects across the whole settle band at {bearing:0} degrees on a {floor:+0.0;-0.0;0.0} m floor step: distance={F(distance)}");
                        Check(connecting >= 2,
                            $"at least two of the three swings connect at {bearing:0} degrees on a {floor:+0.0;-0.0;0.0} m floor step: distance={F(distance)}, connecting={connecting}");
                    }
            Debug.Log("S21B_COVERAGE " + string.Join(" ", coverage));

            Check(minRange > 0, "the melee policy authors a minimum attack range rather than swinging from inside the arc");
            Check(minRange >= inner + Margin - 1e-4f,
                $"the minimum attack range clears the measured inner edge by the margin: minRange={F(minRange)}, inner={F(inner)}, margin={F(Margin)}");
            Check(attackRange <= outer - Margin + 1e-4f,
                $"the attack gate stays inside the measured outer edge by the margin: gate={F(attackRange)}, outer={F(outer)}, margin={F(Margin)}");
            Check(standOff >= minRange + Margin - 1e-4f,
                $"the stand-off leaves the margin above the minimum attack range: standOff={F(standOff)}, minRange={F(minRange)}, margin={F(Margin)}");
            Check(settled <= attackRange - Margin + 1e-4f,
                $"the worst settle leaves the margin below the attack gate: settle={F(settled)}, gate={F(attackRange)}, margin={F(Margin)}");

            if (failures.Count > 0) throw new Exception("S2.1b melee reach: " + string.Join(" | ", failures));
            Debug.Log("PASS measured the melee connect envelope of the whole swept baton on the actual equipment bundle and derived the close-in from it: the "
                + $"bundled baton mesh runs from {measuredShaftRadius.ToString("0.000", CultureInfo.InvariantCulture)} m half-thickness below the "
                + $"{F(headOffset)} m head to {measuredHeadRadius.ToString("0.000", CultureInfo.InvariantCulture)} m around the head point, so production "
                + $"sweeps the head at its unchanged {F(headRadius)} m and the shaft at {F(shaftRadius)} m along the whole grip-to-head segment; sweeping that "
                + $"TickBatonSweep against a {F(body.radius)} m by {F(body.height)} m player capsule from {F(From)} to {F(To)} m in {F(StepMetres)} m steps, at "
                + $"{bearings.Length} bearings across the {cone:0} degree cone and floor steps of {string.Join("/", floors.Select(x => x.ToString("+0.0;-0.0;0.0")))} m, "
                + $"the three authored swings connect straight ahead over [{F(refinedMin[0])},{F(refinedMax[0])}], [{F(refinedMin[1])},{F(refinedMax[1])}] and "
                + $"[{F(refinedMin[2])},{F(refinedMax[2])}] m once both walls are refined to 0.01 m, so their shared envelope is {F(inner)} to {F(outer)} m - "
                + $"reaching in past the {F(clearance)} m lane clearance where the head alone stopped at 1.52 - and the whole reachable union is "
                + $"{F(unionInner)} to {F(unionOuter)} m; the derived {F(minRange)} m minimum range and {F(attackRange)} m gate clear that envelope by "
                + $"{F(Margin)} m and the {F(standOff)} m stand-off through the {F(settled)} m worst settle clears those by {F(Margin)} m again, so every swing "
                + $"connects at both ends of the settle band on level ground and on a {F(.3f)} m step either way ({string.Join("; ", settleEvidence)}); a wall in "
                + $"front of the raider still blocks all three swings and nothing is struck behind the hand; off the nose the arcs stay one-sided, which is where "
                + $"the weapon travels and not what it is swept as - swing 1 loses the +35 degree edge and swing 2 the whole left half, {dead.Count} of "
                + $"{3 * bearings.Length * floors.Length} scanned columns never connecting - so the guarantee there is the measured one: the broad swing covers the "
                + $"settle band at every admitted bearing and floor step and at least two of the three always do; and a crouched contact is now struck across "
                + $"{F(crouchBands.Min(b => b.Min))} to {F(crouchBands.Max(b => b.Max))} m, by at least one swing across the whole settle band at every admitted "
                + $"bearing and by swing 1 contiguously from {F(crouchAhead[1].Min)} m straight ahead, while swings 0 and 2 clear a crouched contact straight ahead "
                + $"by {crouchGap[0].ToString("0.000", CultureInfo.InvariantCulture)} and {crouchGap[2].ToString("0.000", CultureInfo.InvariantCulture)} m of "
                + "measured height that no sweep radius may close; and #1010 A2's third stance, a 0.30 m body on the floor - the shape every capsule laid along "
                + $"the waist-to-shoulder weapon passes over - is struck across {string.Join("/", lowBands.Select(b => b.ToString()))} by the low-strike capsule "
                + $"production drops from the weapon head to the soldier's own floor plane, {lowCovering} of the three swings covering the whole settle band "
                + $"straight ahead ({string.Join("; ", lowSettle)}), and struck on all three swings directly under the member's own hand by the "
                + $"ground disc that capsule's grip end lays ({string.Join("; ", gripRows)}) - a widening of the grounded envelope that is measured here and "
                + "owed a human verdict.");
        }
        finally
        {
            if (mesh.valid) mesh.Remove();
            if (surface != null) UnityEngine.Object.DestroyImmediate(surface);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            owned.Clear();
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            ((System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();
            AccessTools.Field(assetsType, "_bundle").SetValue(null, null);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, false);
            harmony.UnpatchSelf();
            if (contracts != null && ownsContracts) contracts.Unload(false);
            if (equipment != null && ownsEquipment) equipment.Unload(false);
        }
    }
}
