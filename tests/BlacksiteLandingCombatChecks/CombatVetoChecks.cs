using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S9.4's combat clause, against the compiled EngageBaton, the compiled combat controller and
// the compiled navigator, on a NavMesh baked from this fixture's own geometry.
//
// The defect, measured in the 2026-09-09 v13 run: run 2 member 1 on the stair carried
// `stopOwner=combat, stop=0.15, remaining=Infinity`. Combat drove the member to within 0.15 m of a
// player standing on ground the navmesh does not cover, so the goal itself sat inside the blocked
// volume.
//
// Honest limits, the same ones MeleeApproachChecks declares: the headless editor run is one
// synchronous frame, so Time.time never advances and NavMeshAgent locomotion never simulates. The
// server clock the baton reads is this fixture's.
public static class BlacksiteCombatVetoChecks
{
    private static double clock;
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool NoSmartPath(ref bool __result) { __result = false; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    // The reproduction ledger. Stage 10 U1 adds four failing cases across two fixture files, and the
    // native run aborts on the first exception, so a baseline run would only ever record the first
    // of them. A new case records its verdict here instead of throwing; the LAST new case to run -
    // MeleeApproachChecks, which NativeChecks invokes after HandoffChecks - throws the aggregate. In
    // a passing run the ledger is empty and the mechanism is invisible.
    private static readonly List<string> Ledger = new List<string>();
    internal static void Record(bool ok, string failure)
    {
        if (ok) return;
        Ledger.Add(failure);
        Debug.Log("REPRO FAIL " + failure);
    }
    internal static void ThrowDeferred()
    {
        if (Ledger.Count == 0) return;
        int count = Ledger.Count;
        string text = string.Join(Environment.NewLine, Ledger);
        Ledger.Clear();
        throw new Exception(count + " deferred reproduction failures:" + Environment.NewLine + text);
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static string ReadinessOf(EnemyAI soldier)
        => AccessTools.Property(soldier.GetType(), "LastBatonReadiness").GetValue(soldier).ToString();
    private static bool HasGoal(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "HasBatonApproachGoal");
        return property != null && (bool)property.GetValue(soldier);
    }
    private static Vector3 GoalOf(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "BatonApproachGoal");
        return property == null ? Vector3.zero : (Vector3)property.GetValue(soldier);
    }
    private static string BlockedOf(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "BatonBlockedReason");
        return property == null ? "unreported" : (string)property.GetValue(soldier);
    }
    private static string OwnerOf(object navigator)
    {
        var property = AccessTools.Property(navigator.GetType(), "StoppingDistanceOwner");
        return property == null ? "unnamed" : (string)property.GetValue(navigator);
    }
    private static void ReleaseApproach(EnemyAI soldier)
    {
        var method = AccessTools.Method(soldier.GetType(), "ReleaseBatonApproach");
        if (method != null) method.Invoke(soldier, null);
    }

    private const float Base = 700f;
    // The raider's start and the contact six metres ahead of it on the baked floor.
    private const float StartZ = Base - 6f, ContactZ = Base + 6f;
    // Three 0.25 m steps up to a 0.75 m landing, none of it baked: the S9.4 stair, in the smallest
    // form that puts a contact off the navmesh by more than the agent's own radius.
    private const float StepRise = .25f, LandingY = .75f, StairZ = Base + 22f;

    public static void Run(Assembly assembly, Harmony parent)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var arrivalType = assembly.GetType(ns + "BlacksiteArrivalPolicy", true);
        float Constant(Type type, string name)
        {
            var field = AccessTools.Field(type, name);
            return field == null ? float.NaN : (float)field.GetValue(null);
        }
        float standOff = Constant(policyType, "BatonStandOff");
        float approachStop = Constant(policyType, "BatonApproachStop");
        float agentRadius = Constant(arrivalType, "AgentRadius");
        var harmony = new Harmony(parent.Id + ".combatveto");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        clock = 5000d;
        EnemyAI soldier = null;
        object navigator = null, combat = null, baton = null;
        NavMeshAgent agent = null;
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var method = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Destroy)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Destroy)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Skip)));
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            harmony.Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(NoSmartPath)));
            var snapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteCombatVetoChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteCombatVetoChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("CombatVetoRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("CombatVetoStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            GameObject Solid(string name, Vector3 center, Vector3 size)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name; go.layer = 0; go.transform.position = center;
                go.transform.localScale = size; owned.Add(go); return go;
            }
            Solid("CombatVetoGround", new Vector3(Base, -.1f, Base + 6f), new Vector3(40, .2f, 60));
            // The stair: physical, never baked, so a contact standing on it is off the mesh by more
            // than the agent's own radius while the floor beside it stays perfectly navigable.
            for (int step = 1; step <= 3; step++)
                Solid("CombatVetoStair" + step, new Vector3(Base, step * StepRise - .125f, StairZ - (3 - step) * .5f), new Vector3(3, .25f, .5f));
            Solid("CombatVetoLanding", new Vector3(Base, LandingY - .125f, StairZ + .8f), new Vector3(3, .25f, 2f));
            Physics.SyncTransforms();

            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            data = NavMeshBuilder.BuildNavMeshData(settings,
                new List<NavMeshBuildSource> { new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(Base, -.1f, Base + 6f), Quaternion.identity, Vector3.one),
                    size = new Vector3(40, .2f, 60), area = 0 } },
                new Bounds(new Vector3(Base, 3, Base + 6f), new Vector3(60, 30, 80)), Vector3.zero, Quaternion.identity);
            Check(data != null, "the combat veto fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);

            var playerRoot = new GameObject("CombatVetoPlayer"); owned.Add(playerRoot);
            playerRoot.layer = 0;
            var player = playerRoot.AddComponent<FixturePlayer>();
            var body = playerRoot.AddComponent<CapsuleCollider>();
            body.radius = .5f; body.height = 2f; body.center = Vector3.up;
            player.isInsideFactory = false;
            player.transform.position = new Vector3(Base, 0, ContactZ);

            var go = new GameObject("CombatVetoRaider"); owned.Add(go);
            go.transform.position = new Vector3(Base, 0, StartZ);
            soldier = (EnemyAI)go.AddComponent(soldierType);
            agent = go.AddComponent<NavMeshAgent>();
            agent.radius = .45f; agent.height = 2.65f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            soldier.agent = agent;
            navigator = Prop(soldier, "Navigator");
            Call(navigator, "Bind", agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 8760UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 8760UL);
            Set(soldier, "_index", 0);
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
            Set(navigator, "_interactionCoordinator", null);
            var spawn = Get(soldier, "_spawnState"); var state = Prop(spawn, "Value");
            Set(state, "IsConfigured", true); Set(state, "Equipment", (byte)1); Set(spawn, "m_InternalValue", state);
            Check((bool)Prop(soldier, "UsesBaton"), "the combat veto fixture raider carries the baton");
            var stub = new GameObject("CombatVetoBatonStub"); owned.Add(stub); stub.transform.SetParent(go.transform, false);
            Set(soldier, "_batonModel", stub);
            Set(soldier, "_initialized", true);
            soldier.isOutside = true; soldier.isEnemyDead = false;
            agent.Warp(go.transform.position);
            combat = Activator.CreateInstance(combatType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { soldier }, null);
            Set(soldier, "_combatController", combat);
            baton = Get(soldier, "_baton");
            Call(navigator, "ApplySpawnMovement");
            float baselineStop = agent.stoppingDistance;
            Physics.SyncTransforms();

            // ---- S94_COMBAT_POINT_IN_BLOCKED_VOLUME -------------------------------------------
            // A contact on the unbaked stair landing. Every lane point around it is more than the
            // agent's own radius from the mesh, so the close-in has no ground to stand on and must
            // take the blocked-approach stance instead of closing to its 0.15 m combat stop.
            ReleaseApproach(soldier);
            Call(combat, "Reset");
            Call(navigator, "EndDwell");
            player.transform.position = new Vector3(Base, LandingY, StairZ + .8f);
            var stance = new Vector3(Base, 0, StairZ - 4f);
            soldier.transform.SetPositionAndRotation(stance, Quaternion.LookRotation(Vector3.forward, Vector3.up));
            agent.Warp(stance);
            Call(navigator, "ApplySpawnMovement");
            Call(navigator, "RequestImmediateDestinationRefresh");
            var batonState = Prop(baton, "Value");
            Set(batonState, "Phase", Enum.Parse(assembly.GetType(ns + "BlacksiteBatonPhase", true), "Ready"));
            Set(batonState, "Started", clock); Set(baton, "m_InternalValue", batonState);
            Physics.SyncTransforms();
            Call(combat, "EngagePlayer", player);
            string stairReason = ReadinessOf(soldier);
            string stairBlocked = BlockedOf(soldier);
            float stairStop = (float)Prop(navigator, "EffectiveStoppingDistance");
            string stairOwner = OwnerOf(navigator);
            Vector3 stairGoal = HasGoal(soldier) ? GoalOf(soldier) : Vector3.zero;
            bool goalOnMesh = HasGoal(soldier)
                && NavMesh.SamplePosition(stairGoal, out _, agentRadius, NavMesh.AllAreas)
                && Mathf.Abs(stairGoal.y - player.transform.position.y) <= agentRadius;
            Debug.Log($"S94_COMBAT_POINT_IN_BLOCKED_VOLUME reason={stairReason} stop={stairStop:0.00} stopOwner={stairOwner} "
                + $"goal={(HasGoal(soldier) ? stairGoal.ToString("0.00") : "none")} goalOnContactGround={goalOnMesh} "
                + $"contact={player.transform.position.ToString("0.00")} agentRadius={agentRadius:0.00} blocked={stairBlocked}");
            Record(stairReason == "ApproachBlocked",
                $"a combat approach point that fails SamplePosition({agentRadius:0.00}) takes the blocked-approach stance rather than closing to "
                + $"{approachStop:0.00} m of a contact standing off the mesh: reason={stairReason}, stop={stairStop:0.00}, stopOwner={stairOwner}, "
                + $"goal={(HasGoal(soldier) ? stairGoal.ToString("0.00") : "none")}, contact={player.transform.position.ToString("0.00")}, blocked={stairBlocked}");
            Record(Mathf.Abs(stairStop - baselineStop) < .0001f && stairOwner == "default" && !HasGoal(soldier),
                $"the blocked-volume stance releases the melee reach contract rather than leaving a {approachStop:0.00} m stop on the agent: "
                + $"stop={stairStop:0.00}, owner={stairOwner}, goal={(HasGoal(soldier) ? stairGoal.ToString("0.00") : "none")}");

            Debug.Log($"PASS combat point in blocked volume (#874 S9.4): a contact standing on a {LandingY:0.00} m unbaked stair landing, further "
                + $"from the mesh than the agent's own {agentRadius:0.00} m radius, is reported as a blocked approach with the melee stop "
                + $"released rather than closed on to {approachStop:0.00} m of ground the navigator cannot stand on.");
        }
        finally
        {
            try { if (soldier != null) ReleaseApproach(soldier); } catch { }
            if (navigator != null) { try { Set(navigator, "_agent", null); } catch { } }
            if (soldier != null) { try { Set(soldier, "_initialized", false); } catch { } }
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            foreach (var item in owned) if (item != null) Object.DestroyImmediate(item);
            owned.Clear();
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            harmony.UnpatchSelf();
            Physics.SyncTransforms();
        }
    }
}
