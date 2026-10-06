using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S5.3: elevator boarding on real colliders.
//
// Every "physical step refused" in the 2026-09-09 Offense / Shadow Raid run named AnimContainer,
// the vanilla mineshaft cabin's animated root, and the members producing them were standing right
// across the cabin mouth: x -9.69 to -13.32, z 74.10 to 75.10, a 3.6 m spread, each aimed at a
// different corner of a guessed 1.04 m square (findings-elevator.md RC2/RC3). Member 3 cycled slots
// 3, 0, 1, 2 while moving 10 to 29 cm and was dropped from the trip at 7.1 s of an 18 s window;
// member 1 solved the identical problem at 9.8 s.
//
// The scene here is a hand-authored cabin - four walls with a 1.4 m door gap on one face, corner
// posts, its own floor slab, all under a MineshaftElevatorController-bearing root named
// AnimContainer, with the lobby NavMesh stopping at the door plane exactly as the real one does.
// RC2 and RC3 are about OUR geometry, not about the vanilla mesh, so a measured box reproduces them
// faithfully; the interior is 2.5 m square, the size the elevator findings give. The car's landing
// markers belong to the shaft, as vanilla's do, so the cabin can travel between them.
//
// #1293 R4 / #1305 G3: the car is one link that carries the squad, each rider on a ride slot of the
// cabin floor. This file keeps the geometry rows (the F5 pillar's doorway line, the ride point's
// reach, floor support under the car-step ignore and the shaft-sized bounds); ElevatorLinkChecks.cs
// runs the link itself on this cabin. The geometry rows own their clock: nothing in them reads
// Time.deltaTime, the walking step length is supplied per step.
public static partial class BlacksiteElevatorBoardingChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;
    private static bool AllowServer(ref bool __result) { __result = true; return false; }

    // Cabin, in the fixture's own frame. The door is on +x, so "depth" is x and "lateral" is z.
    private static readonly Vector3 Field = new Vector3(600f, 0f, 600f);
    private const float InteriorHalf = 1.25f;   // 2.5 m square clear interior
    private const float WallThickness = .2f;
    private const float WallHeight = 2.4f;
    private const float DoorGap = 1.4f;
    private const float PostSize = .12f;
    private const float WalkSpeed = 3.6f;       // BlacksitePhysicalStep.WalkSpeed
    private const float BoardCommitDistance = 2.4f; // BlacksiteElevatorGeometry.BoardCommitDistance
    private const float StepHeight = .32f;      // BlacksitePhysicalStep.StepHeight
    // #874 S9.1: Adamance's shaft, in proportion and with no map coordinate. The run's bounds ran
    // from 38.03 m under the car to 4.56 m over it (cabinBounds y -220.20 to -177.61 with the car
    // at -182.17), a 42.59 m column against a 37.39 m travel.
    private const float ShaftBelow = 38f;
    private const float ShaftAbove = 4.5f;
    // The authored in-car marker sat 0.35 m above the top landing in the run
    // (inside y -181.82 against landingTop -182.17).
    private const float InsideMarkerLift = .35f;
    private const float ShaftTravel = 37f;       // Vow's shaft: rise 37.41 m at log 13745
    private const float CarSpeed = 8.3f;         // Vow's riders read 8.29-8.76 m/s (log 13249-13253)

    private static MethodInfo _rawStep;      // BlacksitePhysicalStep.TryStep (explicit mask and ignore)
    private static MethodInfo _clearSegment; // BlacksitePhysicalStep.ClearSegment
    private static MethodInfo _beginCarStep, _endCarStep; // BlacksiteElevatorInteraction's car scope
    private static Predicate<Collider> _carStepIgnore;     // ... composed with IgnoreSquadBodies
    private static Predicate<Collider> _ignoreSquadBodies;
    private static PropertyInfo _physicalMask;             // BlacksiteNavigator.PhysicalMask
    private static Type _geometryType;
    private static FieldInfo _failureReason, _failureBlocker;

    // Async because the link rows (ElevatorLinkChecks.cs) step real frames.
    public static async Task Run(Assembly assembly, Harmony parent, EnemyAI soldier)
    {
        var harmony = new Harmony(parent.Id + ".elevator");
        Resolve(assembly);

        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        Vector3 savedPosition = soldier.transform.position;
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"),
                prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldier.GetType(), "IsServerAuthority"),
                prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(AllowServer)));
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                foreach (Type host in new[] { typeof(MineshaftElevatorController), typeof(StartOfRound) })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null)
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(Skip)));
                }
            }

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("ElevatorStartOfRound");
                owned.Add(host);
                var setter = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
                var round = host.AddComponent<FixtureRound>();
                if (setter != null) setter.Invoke(null, new object[] { round });
                else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, round);
            }
            // Everything the fixture authors sits on the Default layer, so one bit is the whole
            // world for the production sweeps.
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            MineshaftElevatorController car = BuildCabin(owned, out Bounds cabin, out GameObject cabinFloor, out Transform shaft);
            BuildLobbyFloor(owned);
            BakeLobbyNavMesh(ref surface, ref mesh);
            Physics.SyncTransforms();

            // The cabin interior deliberately has no NavMesh, which is the real condition: the
            // agent path ends at the door and the last stretch is hand-stepped.
            Check(NavMesh.SamplePosition(Field + new Vector3(3f, 0f, 0f), out _, .5f, NavMesh.AllAreas),
                "the lobby outside the cabin door bakes");
            Check(!NavMesh.SamplePosition(Field, out _, .4f, NavMesh.AllAreas),
                "the cabin interior has no baked NavMesh, so boarding is a hand-stepped threshold");

            var actorHost = new GameObject("ElevatorFixtureActor");
            owned.Add(actorHost);
            Transform actor = actorHost.transform;
            Type adapterType = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true).GetNestedType("NativeMineshaftAdapter", Any);
            Check(adapterType != null, "the native mineshaft adapter is the car's production reader");
            object adapter = Activator.CreateInstance(adapterType, Any, null, new object[] { car }, null);

            CheckPillarDoorwayLine(actor, owned);

            // 1. The one ride point and the cabin floor, on the real colliders.
            CheckRidePointReachability(actor, adapter);
            CheckFloorSupportSurvivesTheIgnore(actor, adapter, car, cabin, cabinFloor);

            // 2. #874 S9.1 (RC-E1): the same cabin with the vanilla mineshaft's shaft-sized bounds.
            CheckShaftSizedBounds(assembly, actor, car);

            // 3. #1293 R4 / #1305 G3: the link itself on this cabin - staging, boarding, the F5 pillar,
            // the ride and its long frames, its atomicity, a refused boarding step, a survivor with no
            // mission and his retries, and the refusals (ElevatorLinkChecks.cs).
            await RunLinkRows(assembly, harmony, car, shaft, owned);

            Debug.Log("PASS elevator boarding (#874 S5.3, #1293 R4): the measured door normal and doorway waypoint lead "
                + "a rider onto the cabin's ride point, which a straight swept segment reaches from the doorway, with the "
                + "cabin floor still required under every step; #874 S9.1: with the same cabin's bounds stretched to the "
                + "vanilla mineshaft's shaft proportions the adapter takes its cabin floor from the car's own in-car marker, "
                + "refuses the shaft-sized bounds, keeps the ride point and the doorway within one step height of the "
                + "landing, clamps IsInside to the body column above that floor, and boards a rider at 30/60/120 fps.");
        }
        finally
        {
            _endCarStep?.Invoke(null, null);
            if (mesh.valid) mesh.Remove();
            if (surface != null) Object.DestroyImmediate(surface);
            // Destroy while the lifecycle patches are still in force: the controller's OnDisable and
            // StartOfRound's own teardown both dereference a live round in this headless fixture.
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
            var restore = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
            if (restore != null) restore.Invoke(null, new object[] { savedRound });
            else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, savedRound);
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            soldier.transform.position = savedPosition;
            Physics.SyncTransforms();
        }
    }

    // #1056 F5, measured on the vanilla cabin (bounds 2.03 x 1.80 m): the member's pose and
    // BottomRoomPillar2, each as a depth out from the cabin centre along the door normal and a lateral
    // across the door. The link row (ElevatorLinkChecks.CheckLinkPillar) stands the same pose and
    // pillar beside its own cabin, measured from the door face and the cabin side.
    private const float F5CabinHalfDepth = 2.03f * .5f, F5CabinHalfWidth = 1.80f * .5f;
    private const float F5PoseDepth = 2.355f, F5PoseLateral = 1.56f;
    private const float F5PillarDepth = 1.5f, F5PillarLateral = 1.7f;
    private const float F5PillarDepthSize = .85f, F5PillarLateralSize = .92f, F5PillarHeight = 2.4f;

    // #1056: the reproduction only. From the F5 pose the straight line to the doorway waypoint clips
    // the pillar's corner: production capsule sweeps refuse it on both mirrored sides at three frame
    // rates. How the link boards past it - on its agent to the landing first, the hand step only in
    // the corridor - is CheckLinkPillar, on the production path.
    private static void CheckPillarDoorwayLine(Transform actor, List<GameObject> owned)
    {
        var root = new GameObject("F5PillarRetry");
        root.transform.position = Field + new Vector3(50f, 0f, 50f);
        owned.Add(root);
        Panel(root, "RetryFloor", new Vector3(0f,-.1f,0f), new Vector3(12f,.2f,12f));
        var pillar = Panel(root, "BottomRoomPillar2", new Vector3(-F5PillarDepth, F5PillarHeight * .5f, F5PillarLateral),
            new Vector3(F5PillarDepthSize, F5PillarHeight, F5PillarLateralSize));
        Vector3 center = root.transform.position;
        object geometry = _geometryType.GetMethod("Build", Any).Invoke(null, new object[] {
            new Bounds(center + Vector3.up*1.2f, new Vector3(F5CabinHalfDepth * 2f, 2.4f, F5CabinHalfWidth * 2f)),
            Vector3.right, Vector3.forward, center + Vector3.left*4f });
        try
        {
            foreach (int sign in new[] { -1, 1 })
            foreach (int fps in new[] {30,60,120})
            {
                pillar.transform.localPosition = new Vector3(-F5PillarDepth, F5PillarHeight * .5f, sign * F5PillarLateral);
                actor.position = center + new Vector3(-F5PoseDepth, 0f, sign * F5PoseLateral);
                Physics.SyncTransforms();
                Collider blocker = null;
                for (int i=0; i<fps*3; i++)
                    if (!Step(actor,Doorway(geometry,center.y),WalkSpeed/fps,out blocker,out _)) break;
                Check(blocker == pillar.GetComponent<Collider>(),
                    $"old doorway line reproduces pillar refusal: side={sign}, fps={fps}, blocker={(blocker != null ? blocker.name : "none")}");
            }
            Debug.Log("PASS F5 pillar doorway line (#1056): from the F5 pose the straight line to the doorway waypoint is refused "
                + "by BottomRoomPillar2 on both sides at 30/60/120 fps.");
        }
        finally
        {
            actor.position = Field + new Vector3(40f,0f,0f);
            root.SetActive(false);
            Physics.SyncTransforms();
        }
    }

    // ---- production entry points ----

    private static void Resolve(Assembly assembly)
    {
        Type step = assembly.GetType(Ns + "BlacksitePhysicalStep", true);
        Type interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
        Type navigator = assembly.GetType(Ns + "BlacksiteSoldierAI", true).GetNestedType("BlacksiteNavigator", Any);
        Type failure = assembly.GetType(Ns + "BlacksiteStepFailure", true);
        _geometryType = assembly.GetType(Ns + "BlacksiteElevatorGeometry", true);
        _rawStep = step.GetMethods(Any).Single(m => m.Name == "TryStep" && m.GetParameters().Length == 7);
        _clearSegment = step.GetMethod("ClearSegment", Any);
        _ignoreSquadBodies = step.GetField("IgnoreSquadBodies", Any)?.GetValue(null) as Predicate<Collider>;
        _beginCarStep = interaction.GetMethod("BeginCarStep", Any);
        _endCarStep = interaction.GetMethod("EndCarStep", Any);
        _carStepIgnore = interaction.GetField("CarStepIgnore", Any)?.GetValue(null) as Predicate<Collider>;
        _physicalMask = navigator?.GetProperty("PhysicalMask", Any);
        _failureReason = failure.GetField("Reason", Any);
        _failureBlocker = failure.GetField("Blocker", Any);
        Check(_beginCarStep != null && _endCarStep != null && _carStepIgnore != null,
            "the elevator-aware ignore is a named, scoped production entry point");
        Check(_ignoreSquadBodies != null && _physicalMask != null,
            "the hand step's squad-body ignore and collision mask are the production ones");
    }

    private static object Property(object target, string name)
        => target.GetType().GetProperty(name, Any).GetValue(target);

    private static object Invoke(object target, string name, params object[] args)
        => target.GetType().GetMethod(name, Any).Invoke(target, args);

    // BlacksiteElevatorGeometry.LandingStandoff: the landing sits this far outside the door face, and
    // the link's hand step starts only this near it (TickHolder's corridor-first rule).
    private static float LandingStandoff => (float)_geometryType.GetField("LandingStandoff", Any).GetRawConstantValue();

    private static Vector3 Doorway(object geometry, float floorY)
        => (Vector3)Invoke(geometry, "DoorwayWaypoint", floorY);

    /// <summary>
    /// One production walking step: BlacksitePhysicalStep.TryStep with the navigator's collision
    /// mask and the elevator's car-scope ignore, exactly as WalkCabinThreshold drives it.
    /// </summary>
    private static bool Step(Transform actor, Vector3 target, float step, out Collider blocker, out string reason)
    {
        var args = new object[] { actor, target, step, (int)_physicalMask.GetValue(null), _carStepIgnore, null, null };
        bool ok = (bool)_rawStep.Invoke(null, args);
        blocker = ok ? null : _failureBlocker.GetValue(args[6]) as Collider;
        reason = ok ? null : _failureReason.GetValue(args[6]) as string;
        if (ok) actor.position = (Vector3)args[5];
        return ok;
    }

    // ---- scene ----

    private static MineshaftElevatorController BuildCabin(List<GameObject> owned, out Bounds cabin, out GameObject cabinFloor,
        out Transform shaft)
    {
        // The vanilla cabin's animated root. The ignore predicate keys on the controller component
        // rather than on this name, but the name is what the 2026-09-09 log printed, so the fixture
        // reproduces both.
        var root = new GameObject("AnimContainer");
        root.transform.position = Field;
        owned.Add(root);
        var car = root.AddComponent<FixtureElevator>();

        float wallCentre = InteriorHalf + WallThickness * .5f;
        float span = (InteriorHalf + WallThickness) * 2f;
        // The cabin's own floor slab covers the whole car footprint out to the outer wall faces, so
        // it meets the lobby floor at the door plane with no seam. It is the ONLY support inside
        // the car: removing it leaves an empty shaft, which is what the ignore must never bridge.
        cabinFloor = Panel(root, "ElevatorCabinFloor",
            new Vector3(0f, -.1f, 0f), new Vector3(span, .2f, span));
        Panel(root, "ElevatorBackWall", new Vector3(-wallCentre, WallHeight * .5f, 0f),
            new Vector3(WallThickness, WallHeight, span));
        Panel(root, "ElevatorSideWallPositive", new Vector3(0f, WallHeight * .5f, wallCentre),
            new Vector3(span, WallHeight, WallThickness));
        Panel(root, "ElevatorSideWallNegative", new Vector3(0f, WallHeight * .5f, -wallCentre),
            new Vector3(span, WallHeight, WallThickness));
        // The door face: two jambs with a 1.4 m clear gap between them.
        float jambWidth = InteriorHalf - DoorGap * .5f;
        float jambCentre = DoorGap * .5f + jambWidth * .5f;
        Panel(root, "ElevatorDoorJambPositive", new Vector3(wallCentre, WallHeight * .5f, jambCentre),
            new Vector3(WallThickness, WallHeight, jambWidth));
        Panel(root, "ElevatorDoorJambNegative", new Vector3(wallCentre, WallHeight * .5f, -jambCentre),
            new Vector3(WallThickness, WallHeight, jambWidth));
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Panel(root, $"ElevatorCornerPost{sx}{sz}",
                    new Vector3(sx * (InteriorHalf - PostSize * .5f), WallHeight * .5f, sz * (InteriorHalf - PostSize * .5f)),
                    new Vector3(PostSize, WallHeight, PostSize));

        // elevatorBounds is the cabin's interior trigger volume, which is what IsInside tests and
        // what BlacksiteElevatorGeometry measures.
        var boundsHost = new GameObject("ElevatorBounds");
        boundsHost.transform.SetParent(root.transform, false);
        var trigger = boundsHost.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(InteriorHalf * 2f, WallHeight, InteriorHalf * 2f);
        trigger.center = new Vector3(0f, WallHeight * .5f, 0f);
        car.elevatorBounds = trigger;
        car.elevatorInsidePoint = Marker(root, "ElevatorInsidePoint", Vector3.zero);
        // Vanilla's landing markers belong to the shaft, not to the car, so the car travels between them.
        var shaftHost = new GameObject("ElevatorShaft");
        shaftHost.transform.position = Field;
        owned.Add(shaftHost);
        shaft = shaftHost.transform;
        car.elevatorTopPoint = Marker(shaftHost, "ElevatorTopPoint", Vector3.zero);
        car.elevatorBottomPoint = Marker(shaftHost, "ElevatorBottomPoint", new Vector3(0f, -ShaftTravel, 0f));
        car.elevatorBottomPointDoor = Marker(shaftHost, "ElevatorBottomPointDoor", new Vector3(3f, -ShaftTravel, 0f));
        car.elevatorDoorOpen = true;
        car.elevatorFinishedMoving = true;
        Physics.SyncTransforms();
        cabin = trigger.bounds;
        return car;
    }

    private static GameObject Panel(GameObject root, string name, Vector3 localPosition, Vector3 size)
    {
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = name;
        panel.layer = 0;
        panel.transform.SetParent(root.transform, false);
        panel.transform.localPosition = localPosition;
        panel.transform.localScale = size;
        return panel;
    }

    private static Transform Marker(GameObject root, string name, Vector3 localPosition)
    {
        var marker = new GameObject(name);
        marker.transform.SetParent(root.transform, false);
        marker.transform.localPosition = localPosition;
        return marker.transform;
    }

    private static void BuildLobbyFloor(List<GameObject> owned)
    {
        // The lobby floor starts at the cabin's door plane and runs away from it. It deliberately
        // does not extend under the cabin: the cabin's own floor slab is the only support inside,
        // which is what makes the shaft test below meaningful.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "ElevatorLobbyFloor";
        floor.layer = 0;
        floor.transform.position = Field + new Vector3(InteriorHalf + WallThickness + 7.5f, -.1f, 0f);
        floor.transform.localScale = new Vector3(15f, .2f, 20f);
        owned.Add(floor);
    }

    // #874 N5: `drop` bakes the same lobby that far down the shaft, for the ride's bottom landing.
    private static void BakeLobbyNavMesh(ref NavMeshData surface, ref NavMeshDataInstance mesh, float drop = 0f)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        var sources = new List<NavMeshBuildSource>
        {
            new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(
                    Field + new Vector3(InteriorHalf + WallThickness + 7.5f, -.1f - drop, 0f), Quaternion.identity, Vector3.one),
                size = new Vector3(15f, .2f, 20f),
                area = 0
            }
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field + new Vector3(9f, -drop, 0f), new Vector3(40f, 20f, 40f)), Vector3.zero, Quaternion.identity);
        Check(surface != null, "the elevator lobby floor must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    // ---- 1. the ride point and floor support, on the real colliders ----

    private static void CheckRidePointReachability(Transform actor, object adapter)
    {
        Vector3 doorway = (Vector3)Invoke(adapter, "DoorwayWaypoint");
        Vector3 ride = (Vector3)Property(adapter, "RidePoint");
        object geometry = Property(adapter, "Geometry");
        // No elevator ignore here on purpose: this is a statement about where the ride point IS,
        // not about the ignore. It has to be reachable from the doorway by a straight swept segment
        // through real cabin colliders.
        var args = new object[] { actor, doorway, ride, 1, _ignoreSquadBodies, null };
        bool clear = (bool)_clearSegment.Invoke(null, args);
        var blocker = args[5] as Collider;
        Check(clear,
            $"the ride point is reachable from the doorway waypoint by a straight swept segment: blocker={(blocker != null ? blocker.name : "none")}, ride={ride}, doorway={doorway}");
        Check((bool)Invoke(adapter, "IsInside", ride + Vector3.up * .6f), "a body on the ride point is inside the cabin");
        Check((float)Invoke(geometry, "DepthOf", ride) < (float)Invoke(geometry, "DepthOf", doorway),
            "the ride point is further from the door than the doorway waypoint");
        float landingY = (float)Invoke(adapter, "FloorHeight", false);
        Check(Mathf.Abs(ride.y - landingY) <= StepHeight && Mathf.Abs(doorway.y - landingY) <= StepHeight,
            $"the ride point and the doorway stand on the car's floor at the landing: ride={ride.y:0.00}, doorway={doorway.y:0.00}, landing={landingY:0.00}");
    }

    private static void CheckFloorSupportSurvivesTheIgnore(
        Transform actor, object adapter, MineshaftElevatorController car, Bounds cabin, GameObject cabinFloor)
    {
        Vector3 ride = (Vector3)Property(adapter, "RidePoint");
        var floorCollider = cabinFloor.GetComponent<Collider>();
        actor.position = ride;
        // With the cabin floor present the step deeper into the cabin is taken.
        _beginCarStep.Invoke(null, new object[] { car, cabin });
        bool supported;
        try { supported = Step(actor, ride + new Vector3(-.3f, 0f, 0f), .15f, out _, out _); }
        finally { _endCarStep.Invoke(null, null); }
        Check(supported, "with the cabin floor present a step inside the cabin is supported");

        // Remove the cabin floor: the car is now an empty shaft. The elevator-aware ignore reaches
        // the horizontal sweep only, so the floor support test must still refuse the step.
        floorCollider.enabled = false;
        Physics.SyncTransforms();
        try
        {
            actor.position = ride;
            _beginCarStep.Invoke(null, new object[] { car, cabin });
            bool stepped;
            string reason;
            try { stepped = Step(actor, ride + new Vector3(-.3f, 0f, 0f), .15f, out _, out reason); }
            finally { _endCarStep.Invoke(null, null); }
            Check(!stepped,
                "the elevator-aware ignore never disables floor support: a step over an empty shaft is refused");
            Check(reason != null && reason.IndexOf("ground", StringComparison.OrdinalIgnoreCase) >= 0,
                $"the refusal over an empty shaft names the missing ground: reason={reason ?? "none"}");
        }
        finally
        {
            floorCollider.enabled = true;
            Physics.SyncTransforms();
            actor.position = Field + new Vector3(40f, 0f, 0f);
        }
    }

    // ---- 2. #874 S9.1 (RC-E1): a shaft-sized elevatorBounds ----

    private struct ShaftRun
    {
        internal bool Boarded;
        internal float Seconds;
        internal float WorstRideDrop;
    }

    /// <summary>
    /// The vanilla mineshaft publishes the SHAFT as <c>elevatorBounds</c>, not the cabin. The
    /// hand-authored 2.5 m box the rest of this fixture builds is exactly why S5.3 shipped with
    /// <c>bounds.min.y</c> as the cabin floor, so this case stretches that same cabin's bounds
    /// collider to Adamance's proportions - <see cref="ShaftBelow"/> under the car and
    /// <see cref="ShaftAbove"/> over it, a 42.5 m column against the run's 42.59 m - and lifts the
    /// authored in-car marker <see cref="InsideMarkerLift"/> above the landing, where the run
    /// logged it. Only the SHAPE is taken from the run; no map coordinate is.
    ///
    /// Everything is driven through the production <c>NativeMineshaftAdapter</c>, so the floor
    /// source, the doorway waypoint, the ride point and <c>IsInside</c> are the real ones.
    /// </summary>
    private static void CheckShaftSizedBounds(Assembly assembly, Transform actor, MineshaftElevatorController car)
    {
        var trigger = (BoxCollider)car.elevatorBounds;
        Vector3 savedCentre = trigger.center;
        Vector3 savedSize = trigger.size;
        Vector3 savedInside = car.elevatorInsidePoint.localPosition;
        try
        {
            // The car floor is the fixture's own y = 0 plane, which is also the top landing
            // (elevatorTopPoint) and the top face of the cabin floor slab.
            trigger.size = new Vector3(savedSize.x, ShaftBelow + ShaftAbove, savedSize.z);
            trigger.center = new Vector3(savedCentre.x, (ShaftAbove - ShaftBelow) * .5f, savedCentre.z);
            car.elevatorInsidePoint.localPosition = new Vector3(0f, InsideMarkerLift, 0f);
            Physics.SyncTransforms();
            Bounds shaft = trigger.bounds;
            Check(Mathf.Abs(shaft.size.y - (ShaftBelow + ShaftAbove)) < 1e-3f,
                $"the stretched bounds really are shaft-sized: height={shaft.size.y:0.00}m");

            var interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
            var adapterType = interaction.GetNestedType("NativeMineshaftAdapter", Any);
            Check(adapterType != null, "the native mineshaft adapter is where the cabin floor is resolved");
            object adapter = Activator.CreateInstance(adapterType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { car }, null);
            Check((bool)adapterType.GetProperty("HasGeometry", Any).GetValue(adapter),
                "the horizontal derivation still succeeds on a shaft-sized bounds; only y is in question");

            float landingY = (float)Invoke(adapter, "FloorHeight", false);
            Vector3 doorway = (Vector3)Invoke(adapter, "DoorwayWaypoint");
            Vector3 ride = (Vector3)Property(adapter, "RidePoint");
            float worstDrop = Mathf.Max(Mathf.Abs(doorway.y - landingY), Mathf.Abs(ride.y - landingY));
            Check(worstDrop <= StepHeight,
                $"a shaft-sized elevatorBounds must not place the ride point or the doorway under the car: "
                + $"ride.y={ride.y:0.00}, doorway.y={doorway.y:0.00}, landing.y={landingY:0.00}, delta={worstDrop:0.00}m "
                + $"(limit StepHeight {StepHeight:0.00}), floorSource={FloorSourceOf(adapterType, adapter)}");

            // The floor source order and the refusal, once the geometry is right.
            string source = FloorSourceOf(adapterType, adapter);
            Check(source == "insidePoint",
                $"the cabin floor comes from the car's own in-car marker, not from the shaft bounds: floorSource={source}");
            var cabinFloorY = adapterType.GetMethod("CabinFloorY", Any);
            Check(cabinFloorY != null, "the adapter names the cabin floor it resolved");
            var floorArguments = new object[] { null };
            float resolved = (float)cabinFloorY.Invoke(adapter, floorArguments);
            Check(Mathf.Abs(resolved - landingY) <= StepHeight,
                $"the resolved cabin floor is the car's floor, not the marker 0.35 m above it "
                + $"(the downward probe removes the lift): cabinFloorY={resolved:0.00}, landing={landingY:0.00}");

            var geometryType = assembly.GetType(Ns + "BlacksiteElevatorGeometry", true);
            object geometry = adapterType.GetProperty("Geometry", Any).GetValue(adapter);
            Check(!(bool)geometryType.GetProperty("BoundsAreCabinShaped", Any).GetValue(geometry),
                "a 42.5 m bounds is refused as a cabin");
            float maximum = (float)geometryType.GetField("MaxCabinHeightMetres", Any).GetRawConstantValue();
            float column = (float)assembly.GetType(Ns + "BlacksiteWorldLadderColumn", true)
                .GetField("BodyColumnMetres", Any).GetRawConstantValue();
            Check(Mathf.Abs(maximum - column * 2f) < 1e-5f,
                $"the cabin-height guard is two body columns, not a number of its own: {maximum:0.00} against {column * 2f:0.00}");

            // IsInside is clamped to the body column above the resolved floor, so a member standing
            // in the shaft footprint 20 m under the car is no longer "inside the cabin".
            var isInside = adapterType.GetMethod("IsInside", Any);
            Vector3 centre = new Vector3(shaft.center.x, resolved, shaft.center.z);
            Check((bool)isInside.Invoke(adapter, new object[] { centre + Vector3.up * .6f }),
                "a member standing on the cabin floor is inside the cabin");
            Check(!(bool)isInside.Invoke(adapter, new object[] { centre - Vector3.up * (ShaftBelow * .5f) }),
                "a member in the shaft footprint half a shaft under the car is not inside the cabin");
            Check(!(bool)isInside.Invoke(adapter, new object[] { centre + Vector3.up * (column + .5f) }),
                "a member a body column and a half above the cabin floor is not inside the cabin");

            // The loud failure the holder takes instead of issuing an unreachable destination.
            var disagrees = interaction.GetMethod("CabinFloorDisagreesWithLanding", Any);
            Check(disagrees != null, "the cabin-floor disagreement is a named predicate the link can fail on");
            var disagreeArguments = new object[] { landingY - ShaftBelow, landingY, 0f };
            Check((bool)disagrees.Invoke(null, disagreeArguments),
                "a boarding target a shaft under the landing is a defect, not a destination");
            Check(Mathf.Abs((float)disagreeArguments[2] - ShaftBelow) < 1e-3f,
                $"the refusal measures the disagreement it reports: {(float)disagreeArguments[2]:0.00}m");
            disagreeArguments = new object[] { landingY + StepHeight * .5f, landingY, 0f };
            Check(!(bool)disagrees.Invoke(null, disagreeArguments),
                "a target within one step height of the landing is an ordinary boarding target");

            foreach (int fps in new[] { 30, 60, 120 })
            {
                ShaftRun run = BoardThroughAdapter(actor, adapter, car, shaft, fps, 20f);
                Check(run.Boarded,
                    $"a rider boards through a shaft-sized bounds once the floor comes from the car: "
                    + $"fps={fps}, seconds={run.Seconds:0.00}, worstRideDrop={run.WorstRideDrop:0.00}m");
                Debug.Log($"[elevator fixture] shaft bounds: fps={fps}, boarded={run.Boarded}, "
                    + $"seconds={run.Seconds:0.00}, worstRideDrop={run.WorstRideDrop:0.00}m");
            }

            Debug.Log($"[elevator fixture] shaft bounds: cabinHeight={shaft.size.y:0.00}, "
                + $"cabinFloorY={resolved:0.00}, landing={landingY:0.00}, floorSource={source}, "
                + $"boundsRejected=shaft, doorway={doorway}, ride={ride}, worstDrop={worstDrop:0.00}m");
        }
        finally
        {
            trigger.center = savedCentre;
            trigger.size = savedSize;
            car.elevatorInsidePoint.localPosition = savedInside;
            actor.position = Field + new Vector3(40f, 0f, 0f);
            Physics.SyncTransforms();
        }
    }

    private static string FloorSourceOf(Type adapterType, object adapter)
    {
        var method = adapterType.GetMethod("CabinFloorY", Any);
        if (method == null)
            return "bounds";   // pre-S9.1: the only source there was.
        var arguments = new object[] { null };
        method.Invoke(adapter, arguments);
        return arguments[0] as string ?? "none";
    }

    /// <summary>
    /// One rider from the top staging point onto the ride point, by the link's corridor-first rule
    /// (<c>BlacksiteElevatorInteraction.TickHolder</c>) and through the production adapter's own
    /// landing, door corridor and ride point. Further than <see cref="LandingStandoff"/> from the
    /// landing (the adapter's <c>LandingOf</c>, held to the corridor by <c>ClampToLanding</c>), or more
    /// than the hand step's 1.2 m storey band off it, the member is on its agent: it can only close on
    /// the landing as the NavMesh carries it. On the landing the rest is the production hand step
    /// toward the geometry's <c>BoardingTarget</c>, with the car scope open.
    /// </summary>
    private static ShaftRun BoardThroughAdapter(
        Transform actor, object adapter, MineshaftElevatorController car, Bounds cabin, int fps, float limitSeconds)
    {
        float landingY = (float)Invoke(adapter, "FloorHeight", false);
        object geometry = Property(adapter, "Geometry");
        Vector3 landing = (Vector3)Invoke(geometry, "ClampToLanding", (Vector3)Invoke(adapter, "LandingOf", false), landingY);
        actor.position = (Vector3)Invoke(adapter, "StagingOf", false);
        float dt = 1f / fps;
        var result = new ShaftRun();
        float clock = 0f;
        // The link holds the body from the first hand step it takes until a step is refused (AgentSaved).
        bool stepping = false;
        while (clock < limitSeconds && !result.Boarded)
        {
            Vector3 ride = (Vector3)Property(adapter, "RidePoint");
            result.WorstRideDrop = Mathf.Max(result.WorstRideDrop, Mathf.Abs(ride.y - landingY));
            if (stepping || (Horizontal(actor.position, landing) <= LandingStandoff && Mathf.Abs(actor.position.y - landing.y) < StepStoreyBand))
            {
                // The link's boarding target: the door corridor, then the ride point.
                object[] args = { actor.position, ride, ride.y };
                Vector3 target = (Vector3)Invoke(geometry, "BoardingTarget", args);
                _beginCarStep.Invoke(null, new object[] { car, cabin });
                try { stepping = Step(actor, target, WalkSpeed * dt, out _, out _); }
                finally { _endCarStep.Invoke(null, null); }
            }
            else if (NavMesh.SamplePosition(landing, out NavMeshHit hit, 1f, NavMesh.AllAreas))
            {
                actor.position = Vector3.MoveTowards(actor.position, hit.position, WalkSpeed * dt);
            }
            if ((bool)Invoke(adapter, "IsInside", actor.position + Vector3.up * .6f)
                && Horizontal(actor.position, ride) <= RidePointReach)
                result.Boarded = true;
            clock += dt;
        }
        result.Seconds = clock;
        actor.position = Field + new Vector3(40f, 0f, 0f);
        return result;
    }

    /// <summary>An OffMeshLinkData as the agent would report it; its fields are the engine's own.</summary>
    private static OffMeshLinkData LinkData(Vector3 start, Vector3 end, OffMeshLink authored)
    {
        object boxed = default(OffMeshLinkData);
        void Set(string name, object value)
        {
            FieldInfo field = typeof(OffMeshLinkData).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Check(field != null, $"#874 N5: OffMeshLinkData still carries {name}");
            field.SetValue(boxed, value);
        }
        Set("m_Valid", 1);
        Set("m_Activated", 1);
        Set("m_InstanceID", authored != null ? authored.GetInstanceID() : 0);
        Set("m_StartPos", start);
        Set("m_EndPos", end);
        return (OffMeshLinkData)boxed;
    }

    /// <summary>One real player-loop frame, as BlacksiteDoorRouteChecks steps them.</summary>
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static float Horizontal(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}
