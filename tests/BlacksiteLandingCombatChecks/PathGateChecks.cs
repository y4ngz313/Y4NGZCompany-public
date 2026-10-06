using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S8.7 / #1233 S5: what the hand nominates. The route is the navigator's; this file proves
// only the discovery half of BlacksiteDoorInteraction.TryCreatePathTask - which collider on the
// agent's own path is an operable gate and which is not - on a member standing within reach of it
// with a live path in hand. Nothing here operates, confirms or refuses: #1233 S5 deleted the
// per-run refusal, the 12 s approach, the reservation and the three success verdicts, and the
// crossing itself is proven on real frames by BlacksiteDoorRouteChecks.
//
// Run 1 of the 2026-09-09 v13 test (Experimentation / Defuse) logged `Operated path gate 'Cube'`
// 22 times against `Cube.000`, a 0.62 x 12.10 x 21.36 m slab of STATIC exterior geometry whose base
// sits 1.25 m above a walkable navmesh (findings-entrance-ship.md section 3), through a trigger
// further up the same scene branch that animated something else. The rows below keep every rule
// that stopped that: the physical mask plus layer 9, solid bodies only, a DoorLock owning the leaf
// wherever the prefab nests it, and an AnimatedObjectTrigger owning a collider only when the
// collider is under the animator that trigger drives.
//
// #874 (asylum door): the sweeps run against the real collidersAndRoomMaskAndDefault value
// 0x42000901, and the facility door is built as the shipped prefab is (BuildLockedDoor: DoorLock,
// AnimatedObjectTrigger, InteractTrigger, NavMeshObstacle, a solid and a trigger BoxCollider on one
// layer-9 `DoorMesh/Cube`).
public static class BlacksitePathGateChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    // The run's measured blocker (findings-entrance-ship.md section 3: 0.62 x 12.10 x 21.36 m,
    // x ~ -99.61, z in [-22.26, -0.90], y in [4.47, 16.57] over a floor at y ~ 3.22, so a base
    // 1.25 m above the walkable surface).
    private const float SlabThickness = .62f;
    private const float SlabHeight = 12.10f;
    private const float SlabLength = 21.36f;
    private const float SlabBase = 1.25f;
    private static readonly Vector3 Field = new Vector3(900f, 0f, 900f);
    // #874 (asylum door): the shipped values. StartOfRound.collidersAndRoomMaskAndDefault is
    // 1107298561 = 0x42000901 (layers 0, 8, 11, 25, 30; BodySeparationChecks.cs:30), door leaves sit
    // on layer 9 (InteractableObject) and their DoorMesh on layer 24.
    internal const int RealPhysicalMask = 0x42000901;
    internal const int InteractableObjectLayer = 9;
    internal const int DoorMeshLayer = 24;
    // A door leaf: thin across the route, tall enough to stop a body, wide enough to fill a doorway.
    private const float LeafThickness = .25f;
    private const float LeafHeight = 2.4f;
    private const float LeafWidth = 2.4f;
    // Where the member stands for every row: inside the hand's reach of a leaf at Field. The reach
    // is stoppingDistance + SettleSlack + PartialPathProbeExtension, read off the runtime below.
    private const float StandBefore = 1.2f;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;
    private static bool AllowServer(ref bool __result) { __result = true; return false; }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);

    public static void Run(Assembly assembly, Harmony parent, EnemyAI soldier)
    {
        var harmony = new Harmony(parent.Id + ".pathgate");
        var doorType = assembly.GetType(Ns + "BlacksiteDoorInteraction", true);
        var taskType = assembly.GetType(Ns + "BlacksiteInteractionTask", true);
        var policyType = assembly.GetType(Ns + "BlacksiteArrivalPolicy", true);
        var create = AccessTools.Method(doorType, "TryCreatePathTask");
        var context = AccessTools.Property(taskType, "Context");
        float probeExtension = (float)AccessTools.Field(doorType, "PartialPathProbeExtension").GetValue(null);
        float settle = (float)AccessTools.Field(policyType, "SettleSlack").GetValue(null);
        Check(create != null && context != null, "the production discovery entry point is gone");

        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        Vector3 savedPosition = soldier.transform.position;
        bool savedOutside = soldier.isOutside;
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        NavMeshAgent agent = null;
        bool ownedAgent = false;
        object navigator = null;
        AudioClip unlockClip = null;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"),
                prefix: new HarmonyMethod(typeof(BlacksitePathGateChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldier.GetType(), "IsServerAuthority"),
                prefix: new HarmonyMethod(typeof(BlacksitePathGateChecks), nameof(AllowServer)));
            foreach (Type host in new[] { typeof(AnimatedObjectTrigger), typeof(InteractTrigger),
                typeof(DoorLock), typeof(StartOfRound) })
            {
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate",
                    "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null)
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksitePathGateChecks), nameof(Skip)));
                }
            }
            var netDestroy = AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy");
            if (netDestroy != null)
                harmony.Patch(netDestroy, prefix: new HarmonyMethod(typeof(BlacksitePathGateChecks), nameof(Skip)));

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("PathGateStartOfRound");
                owned.Add(host);
                var round = host.AddComponent<FixtureRound>();
                var setter = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
                if (setter != null) setter.Invoke(null, new object[] { round });
                else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, round);
            }
            // Every gate body the fixture authors on the Default layer is inside the real mask;
            // layers 9 (InteractableObject) and 24 (DoorMesh) are outside it, as in game.
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = RealPhysicalMask;
            unlockClip = AudioClip.Create("PathGateUnlock", 64, 1, 8000, false);

            BuildFloor(owned, ref surface, ref mesh);

            agent = soldier.GetComponent<NavMeshAgent>();
            if (agent == null) { agent = soldier.gameObject.AddComponent<NavMeshAgent>(); ownedAgent = true; }
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            navigator = Prop(soldier, "Navigator");
            Set(navigator, "_agent", agent);
            Set(navigator, "_interactionCoordinator", null);
            Set(soldier, "_initialized", true);
            soldier.isOutside = true;

            object interaction = Activator.CreateInstance(doorType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { soldier, agent }, null);

            Vector3 stand = Field + Vector3.left * StandBefore;
            Vector3 destination = Field + Vector3.right * 6f;
            float reach = agent.stoppingDistance + settle + probeExtension;
            Check(StandBefore < reach, $"the stand is inside the hand's reach: stand={StandBefore:0.00}, reach={reach:0.00}");

            // The member stands within reach with the route to the far goal in hand, as a held
            // body has it: the agent's own synchronous path, assigned as its current path.
            var path = new NavMeshPath();
            void Stand()
            {
                Check(agent.Warp(stand), "the member binds to the path-gate fixture floor at the stand");
                soldier.transform.position = agent.nextPosition;
                Physics.SyncTransforms();
                Check(agent.CalculatePath(destination, path) && agent.SetPath(path) && agent.hasPath && !agent.pathPending,
                    "the member holds a live path toward the far goal");
            }
            bool TryCreate(out object task)
            {
                Stand();
                object[] args = { destination, null };
                bool made = (bool)create.Invoke(interaction, args);
                task = args[1];
                return made;
            }
            object Door(object task) => Get(context.GetValue(task), "Door");
            object Trigger(object task) => Get(context.GetValue(task), "AnimatedTrigger");

            // -----------------------------------------------------------------------------------
            // Row 1: the physical mask. A trigger volume is not geometry, and a body on a layer
            // outside collidersAndRoomMaskAndDefault is not in the way either.
            // -----------------------------------------------------------------------------------
            GameObject gate = BuildSlabGate(owned, "S87SlabGate", out Collider slab, out AnimatedObjectTrigger trigger);
            Physics.SyncTransforms();
            Check(TryCreate(out object control) && control != null && ReferenceEquals(Trigger(control), trigger) && Door(control) == null,
                "control: the run's solid slab on the Default layer under its own animated root is a path gate");
            slab.isTrigger = true;
            Physics.SyncTransforms();
            Check(!TryCreate(out _), "an isTrigger volume across the route is not a path gate under the physical mask");
            slab.isTrigger = false;
            SetLayer(gate.transform, DoorMeshLayer);
            Physics.SyncTransforms();
            Check(!TryCreate(out _), "a body on a layer outside collidersAndRoomMaskAndDefault is not a path gate either");
            SetLayer(gate.transform, 0);
            // An open bool gate is walked through: no task at all.
            trigger.isBool = true; trigger.boolValue = true;
            Check(!TryCreate(out _), "a path gate that reads open is not nominated: the body walks through");
            trigger.isBool = false; trigger.boolValue = false;
            gate.SetActive(false);

            // -----------------------------------------------------------------------------------
            // Row 2 (#874, asylum door): the Rubber Rooms trap. TheDoorOfFUCK/Trigger1|Trigger2 are
            // SOLID layer-9 colliders carrying their own AnimatedObjectTrigger and InteractTrigger,
            // driving a sibling DoorMesh's animator. On layer 9 only a DoorLock is a gate, and the
            // trigger's animator is not the collider's ancestor either.
            // -----------------------------------------------------------------------------------
            GameObject trap = BuildTrapTrigger(owned, out GameObject trapBody, out _);
            Physics.SyncTransforms();
            Check(!TryCreate(out _), "a solid layer-9 AnimatedObjectTrigger with no DoorLock is not nominated");
            SetLayer(trapBody.transform, 0);
            Physics.SyncTransforms();
            Check(!TryCreate(out _), "and on the Default layer it is still not: its animator drives a sibling, not this body");
            trap.SetActive(false);

            // -----------------------------------------------------------------------------------
            // Row 3: ownership is the animator's subtree. The 2026-09-09 shape: a trigger above the
            // hit collider whose animator moves something ELSE does not own it; the same trigger
            // with the collider under its animator does, however deep the collider is nested.
            // -----------------------------------------------------------------------------------
            GameObject foreign = BuildSlabGate(owned, "S87ForeignAnimatorGate", out Collider foreignSlab, out AnimatedObjectTrigger foreignTrigger);
            var shutter = new GameObject("Shutter");
            shutter.transform.SetParent(foreign.transform, false);
            foreignTrigger.triggerAnimator = shutter.AddComponent<Animator>();
            Physics.SyncTransforms();
            Check(!TryCreate(out _), "an AnimatedObjectTrigger whose animator drives another body does not own the slab it stands above");
            var spacer = new GameObject("Spacer");
            spacer.transform.SetParent(shutter.transform, false);
            foreignSlab.transform.SetParent(spacer.transform, true);
            Physics.SyncTransforms();
            Check(TryCreate(out object nested) && nested != null && ReferenceEquals(Trigger(nested), foreignTrigger),
                "the same trigger owns the slab once the slab is under the animator it drives, two levels down");
            foreign.SetActive(false);

            // -----------------------------------------------------------------------------------
            // Row 4 (#874, asylum door): a real facility door. The DoorLock sits ON the solid leaf
            // collider, on layer 9, outside the physical mask - the shipped prefab's shape.
            // -----------------------------------------------------------------------------------
            GameObject doorRoot = BuildLockedDoor(owned, "S87FacilityDoor", unlockClip, out DoorLock door, out AnimatedObjectTrigger animated, out _, out _);
            Physics.SyncTransforms();
            Check(door.gameObject.layer == InteractableObjectLayer
                    && (StartOfRound.Instance.collidersAndRoomMaskAndDefault & (1 << door.gameObject.layer)) == 0,
                "the fixture door's leaf is on a layer the physical mask excludes, as in game");
            Check(TryCreate(out object doorTask) && doorTask != null && ReferenceEquals(Door(doorTask), door) && ReferenceEquals(Trigger(doorTask), animated),
                "a DoorLock on its own solid layer-9 leaf collider is found by the door probe, with its trigger");
            // #1305 E3: a lock is not a wall. A locked door is offered like any other.
            door.LockDoor(32f);
            Check(TryCreate(out object lockedTask) && lockedTask != null && ReferenceEquals(Door(lockedTask), door),
                "a locked DoorLock is offered: the hand unlocks it");
            // An open DoorLock is walked through. #1233 S5: the flag is vanilla's own, no adapter.
            door.UnlockDoor();
            door.OpenDoorAsEnemy();
            Check(!TryCreate(out _), "an unlocked, open DoorLock is not nominated: the body walks through");
            doorRoot.SetActive(false);

            // -----------------------------------------------------------------------------------
            // Row 5 (#1233 S5, rule 8): an unfamiliar hierarchy. The DoorLock three levels above a
            // layer-9 leaf named nothing like the prefab's, the trigger and obstacle beside it.
            // -----------------------------------------------------------------------------------
            GameObject bulkhead = BuildBulkheadDoor(owned, unlockClip, out DoorLock bulkLock, out AnimatedObjectTrigger bulkTrigger, out _, out _);
            Physics.SyncTransforms();
            Check(TryCreate(out object bulkTask) && bulkTask != null && ReferenceEquals(Door(bulkTask), bulkLock) && ReferenceEquals(Trigger(bulkTask), bulkTrigger),
                "a DoorLock three levels above its layer-9 leaf, under names the prefab never uses, is found by the door probe");
            bulkhead.SetActive(false);

            // -----------------------------------------------------------------------------------
            // Row 6: reach. The same gate 3 m past the stand is not in hand; a held body does not
            // operate a door it has not reached.
            // -----------------------------------------------------------------------------------
            GameObject far = BuildSlabGate(owned, "S87FarGate", out _, out _);
            far.transform.position = Field + Vector3.right * (reach + 1.5f);
            Physics.SyncTransforms();
            Check(!TryCreate(out _), $"a gate {reach + 1.5f:0.00} m along the route is beyond the hand's reach of {reach:0.00} m and is not nominated");
            far.SetActive(false);

            Debug.Log($"PASS path gate discovery (#874 S8.7 / #1233 S5): with the member standing {StandBefore:0.00} m before a gate on its "
                + $"own live path (reach {reach:0.00} m), the run's {SlabThickness:0.00}x{SlabHeight:0.00}x{SlabLength:0.00} m slab under its "
                + "animated root is a path gate while an isTrigger volume, a body outside collidersAndRoomMaskAndDefault (0x42000901) and "
                + "an open bool gate are not; a solid layer-9 AnimatedObjectTrigger with no DoorLock (the Rubber Rooms trap) is not "
                + "nominated on either layer; a trigger owns a collider only under the animator it drives, however deep; a DoorLock on "
                + "its own solid layer-9 leaf (the shipped prefab shape) and a DoorLock three levels above a layer-9 leaf named 'Slab' "
                + "are both found with their triggers; a locked door is offered; an unlocked open DoorLock is walked through; and a gate "
                + "beyond reach is not in hand.");
        }
        finally
        {
            if (navigator != null)
            {
                Call(navigator, "RestoreWorldInteractionNavigation");
                Set(navigator, "_agent", null);
            }
            Set(soldier, "_initialized", false);
            soldier.isOutside = savedOutside;
            soldier.transform.position = savedPosition;
            if (agent != null && ownedAgent) Object.DestroyImmediate(agent);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (unlockClip != null) Object.DestroyImmediate(unlockClip);
            if (mesh.valid) mesh.Remove();
            if (surface != null) Object.DestroyImmediate(surface);
            if (StartOfRound.Instance != null && savedRound != null)
                StartOfRound.Instance.collidersAndRoomMaskAndDefault = savedMask;
            harmony.UnpatchSelf();
            Physics.SyncTransforms();
        }
    }

    private static void BuildFloor(List<GameObject> owned, ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "S87GateFloor";
        floor.transform.position = Field + Vector3.down * .1f;
        floor.transform.localScale = new Vector3(40f, .2f, 40f);
        owned.Add(floor);

        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                size = new Vector3(40f, .2f, 40f), area = 0 } };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field, new Vector3(60f, 10f, 60f)), Vector3.zero, Quaternion.identity);
        if (surface == null) throw new Exception("path gate fixture floor must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    /// <summary>
    /// The run's slab, on the route, under a root carrying the animator, the AnimatedObjectTrigger
    /// and the InteractTrigger that IsUsablePathGate requires. The collider is a child of the
    /// animated root, which is what the ownership rule requires.
    /// </summary>
    private static GameObject BuildSlabGate(List<GameObject> owned, string name, out Collider slab, out AnimatedObjectTrigger trigger)
    {
        var root = new GameObject(name);
        root.transform.position = Field;
        owned.Add(root);
        var animator = root.AddComponent<Animator>();
        trigger = root.AddComponent<FixtureAnimatedTrigger>();
        trigger.triggerAnimator = animator;
        trigger.triggerByChance = false;
        trigger.isBool = false;
        trigger.boolValue = false;
        var interact = root.AddComponent<FixtureInteractTrigger>();
        interact.interactable = true;
        interact.holdInteraction = false;
        interact.isLadder = false;

        var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Cube";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, SlabBase + SlabHeight * .5f, 0f);
        body.transform.localScale = new Vector3(SlabThickness, SlabHeight, SlabLength);
        slab = body.GetComponent<Collider>();
        return root;
    }

    /// <summary>
    /// #874 (asylum door): the Rubber Rooms `RRDoorsShenanigans/TheDoorOfFUCK` shape. `Trigger1` is a
    /// SOLID layer-9 BoxCollider carrying its own AnimatedObjectTrigger and InteractTrigger, a sibling
    /// of a layer-24 `DoorMesh` whose Animator it drives. No DoorLock anywhere.
    /// </summary>
    private static GameObject BuildTrapTrigger(List<GameObject> owned, out GameObject body, out AnimatedObjectTrigger trigger)
    {
        var root = new GameObject("TheDoorOfFUCK");
        root.transform.position = Field;
        owned.Add(root);
        var mesh = new GameObject("DoorMesh");
        mesh.layer = DoorMeshLayer;
        mesh.transform.SetParent(root.transform, false);
        var animator = mesh.AddComponent<Animator>();

        body = new GameObject("Trigger1");
        body.layer = InteractableObjectLayer;
        body.transform.SetParent(root.transform, false);
        trigger = body.AddComponent<FixtureAnimatedTrigger>();
        trigger.triggerAnimator = animator;
        trigger.triggerByChance = false;
        trigger.isBool = false;
        trigger.boolValue = false;
        var interact = body.AddComponent<FixtureInteractTrigger>();
        interact.interactable = true;
        interact.holdInteraction = false;
        interact.isLadder = false;
        var solid = body.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, 1.2f, 0f);
        solid.size = new Vector3(.25f, 2.4f, 2.4f);
        return root;
    }

    /// <summary>
    /// #874 (asylum door): a facility door built the way the shipped prefab is. `<name>` is the
    /// door's root; `DoorMesh` (layer 24) carries the Animator vanilla's AnimatedObjectTrigger
    /// drives; `Cube` (layer 9, InteractableObject) carries the DoorLock with the three members its
    /// own UnlockDoor writes (doorTrigger, doorLockSFX and the NavMeshObstacle Awake resolves),
    /// the AnimatedObjectTrigger, the InteractTrigger, one SOLID leaf BoxCollider and one trigger
    /// BoxCollider. The DoorLock owns the solid collider the sweep hits (depth 0). `leaf` is the
    /// DoorMesh transform, the part the vanilla animation moves. The obstacle is parked 24 m up so
    /// its carving cannot perturb this synchronous fixture's own floor.
    /// </summary>
    internal static GameObject BuildLockedDoor(
        List<GameObject> owned,
        string name,
        AudioClip unlockClip,
        out DoorLock door,
        out AnimatedObjectTrigger animated,
        out NavMeshObstacle obstacle,
        out Transform leaf)
    {
        var root = new GameObject(name);
        root.transform.position = Field;
        owned.Add(root);

        var mesh = new GameObject("DoorMesh");
        mesh.layer = DoorMeshLayer;
        mesh.transform.SetParent(root.transform, false);
        var animator = mesh.AddComponent<Animator>();
        leaf = mesh.transform;

        var cube = new GameObject("Cube");
        cube.layer = InteractableObjectLayer;
        cube.transform.SetParent(mesh.transform, false);
        door = cube.AddComponent<FixtureDoor>();
        door.canBeLocked = true;
        animated = cube.AddComponent<FixtureAnimatedTrigger>();
        animated.isBool = true;
        animated.boolValue = false;
        animated.animationString = "Open";
        animated.triggerByChance = false;
        animated.triggerAnimator = animator;
        obstacle = cube.AddComponent<NavMeshObstacle>();
        obstacle.center = new Vector3(0f, 24f, 0f);
        AccessTools.Field(typeof(DoorLock), "navMeshObstacle").SetValue(door, obstacle);
        door.doorTrigger = cube.AddComponent<FixtureInteractTrigger>();
        door.doorLockSFX = cube.AddComponent<AudioSource>();
        door.unlockSFX = unlockClip;

        var solid = cube.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, LeafHeight * .5f, 0f);
        solid.size = new Vector3(LeafThickness, LeafHeight, LeafWidth);
        var volume = cube.AddComponent<BoxCollider>();
        volume.isTrigger = true;
        volume.center = solid.center;
        volume.size = new Vector3(LeafThickness + 1f, LeafHeight, LeafWidth);
        return root;
    }

    /// <summary>
    /// #1233 S5 (rule 8): the unfamiliar door BlacksiteDoorRouteChecks crosses. `Bulkhead [DoorLock,
    /// AnimatedObjectTrigger, InteractTrigger, NavMeshObstacle, AudioSource] / Frame / Panel
    /// [Animator, the part the animation moves] / Slab [layer 9, one solid collider and a trigger
    /// volume]`. No name the shipped prefab uses; the operable component three levels above the
    /// collider the route meets. The obstacle is parked 24 m up here; the route fixture puts it
    /// across the doorway.
    /// </summary>
    internal static GameObject BuildBulkheadDoor(List<GameObject> owned, AudioClip unlockClip, out DoorLock door,
        out AnimatedObjectTrigger animated, out NavMeshObstacle obstacle, out Transform panel)
    {
        var root = new GameObject("Bulkhead");
        root.transform.position = Field;
        owned.Add(root);
        var frame = new GameObject("Frame");
        frame.transform.SetParent(root.transform, false);
        var panelObject = new GameObject("Panel");
        panelObject.transform.SetParent(frame.transform, false);
        var animator = panelObject.AddComponent<Animator>();
        panel = panelObject.transform;
        var slab = new GameObject("Slab");
        slab.layer = InteractableObjectLayer;
        slab.transform.SetParent(panelObject.transform, false);
        var solid = slab.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, LeafHeight * .5f, 0f);
        solid.size = new Vector3(LeafThickness, LeafHeight, LeafWidth);
        var volume = slab.AddComponent<BoxCollider>();
        volume.isTrigger = true; volume.center = solid.center; volume.size = new Vector3(LeafThickness + 1f, LeafHeight, LeafWidth);

        door = root.AddComponent<FixtureDoor>();
        door.canBeLocked = true;
        animated = root.AddComponent<FixtureAnimatedTrigger>();
        animated.isBool = true; animated.boolValue = false; animated.animationString = "Open";
        animated.triggerByChance = false; animated.triggerAnimator = animator;
        obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.center = new Vector3(0f, 24f, 0f);
        AccessTools.Field(typeof(DoorLock), "navMeshObstacle").SetValue(door, obstacle);
        door.doorTrigger = root.AddComponent<FixtureInteractTrigger>();
        door.doorLockSFX = root.AddComponent<AudioSource>();
        door.unlockSFX = unlockClip;
        return root;
    }

    private static void SetLayer(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++) SetLayer(root.GetChild(i), layer);
    }
}
