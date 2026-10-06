using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #873: the original cache is a separate NetworkObject aboard before touchdown.
// Exercise the built controller's ground/hover passage proof and the touchdown seal (#1305) with the
// shipped hull and crate. Only moon terrain/navigation and unspawned network setup are supplied here;
// no collision, access, passage, or cargo-retention decision is patched. This is not a replay
// of the Icebound/Adamance scenes or a multiplayer replication test.
public static class BlacksiteCargoLandingChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private static bool SkipDestroy() => false;
    private static int checks;
    private static readonly List<string> Failures = new List<string>();

    private static void Check(bool success, string message)
    {
        checks++;
        if (!success) Failures.Add(message);
    }

    private static object Call(Type type, object target, string name, params object[] args)
        => AccessTools.Method(type, name).Invoke(target, args);

    private static void Set(object target, string name, object value)
        => AccessTools.Field(target.GetType(), name).SetValue(target, value);

    private static object Get(object target, string name)
        => AccessTools.PropertyGetter(target.GetType(), name).Invoke(target, null);

    private static void Replicate<T>(object target, string name, T value)
        => ((NetworkVariable<T>)AccessTools.Field(target.GetType(), name).GetValue(target)).Value = value;

    private static GameObject Prefab(string flag, string name)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing " + flag);
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(name))
            ?? AssetBundle.LoadFromFile(args[index + 1]);
        var prefab = bundle != null ? bundle.LoadAsset<GameObject>(name) : null;
        if (prefab == null) throw new Exception("Could not load shipped " + name);
        return prefab;
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        checks = 0;
        Failures.Clear();
        var harmony = new Harmony(parent.Id + ".cargo-landing");
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var savedSamples = AccessTools.Field(geometry, "LowerHullSamples").GetValue(null);
        var savedGeometry = AccessTools.PropertyGetter(geometry, "ShipGeometry").Invoke(null, null);
        var round = StartOfRound.Instance;
        int savedMask = round != null ? round.collidersAndRoomMaskAndDefault : 0;
        try
        {
            if (round != null) round.collidersAndRoomMaskAndDefault = ~0;
            // Fixture bodies are never NGO-spawned; their destruction has no spawn registration.
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteCargoLandingChecks), nameof(SkipDestroy)));
            var shipPrefab = Prefab("-blacksiteBundlePath", "BlacksiteShip");
            var cratePrefab = Prefab("-contractsBundlePath", "BlacksiteCargoCrate");
            Scenario(assembly, harmony, shipPrefab, cratePrefab, false);
            Scenario(assembly, harmony, shipPrefab, cratePrefab, true);
            if (Failures.Count != 0)
                throw new Exception("Cargo touchdown: " + string.Join(" | ", Failures));
            Debug.Log("PASS cargo touchdown: " + checks + " checks; ground and hover full access with original attached cache; "
                + "pending proof stays pending and the touchdown seal releases the cache; foreign cargo and real hull/passage obstructions still refuse the passage proof; "
                + "#874 F04/S3: a parked cache blocks a climb without owning the rope, a deferred lift leaves the cache loadable and is retried, "
                + "the ground layout closes with the lift itself, the cache holds the ship FIFO by name and never refuses its own trip, "
                + "a lowering owes the deployment sequence while a lift does not, and a despawn hands back its lane.");
        }
        finally
        {
            if (round != null) round.collidersAndRoomMaskAndDefault = savedMask;
            AccessTools.Field(geometry, "LowerHullSamples").SetValue(null, savedSamples);
            AccessTools.PropertySetter(geometry, "ShipGeometry").Invoke(null, new[] { savedGeometry });
            harmony.UnpatchSelf();
        }
    }

    // #874 S3 (plan §3 rule 3): the crate's place in the ship's one FIFO, on the real controller and
    // real play-mode frames at 30/60/120 fps. GROUND: the crate holds the lane from its first
    // rendezvous tick until its layout is decided, then the lane is empty. HOVER: while any living,
    // free member is still aboard the crate never holds the lane; once every member has left, it
    // requests, holds while on the cable, and releases on the ground.
    //
    // Boundaries, as Scenario's: the crate PrepareCargoContainer would spawn is seeded aboard (its
    // NetworkObject.Spawn needs NGO) with the production MeasureCargo footprint; the mission is the
    // hull's own component; the IsServer-gated SquadDirector answers a real director with the hover
    // row's one registered member; the touchdown callback (_deploymentNotified) has run. Every
    // lane verdict and every crate transition below is TickRendezvousServer's own.
    private static object _crateDirector;
    private static bool CrateDirector(ref object __result) { __result = _crateDirector; return false; }
    private const ulong CrateId = 7301UL;

    public static async Task RunCrateOrder(Assembly assembly, Harmony parent)
    {
        checks = 0;
        Failures.Clear();
        var harmony = new Harmony(parent.Id + ".cargo-crate-order");
        var round = StartOfRound.Instance;
        int savedMask = round != null ? round.collidersAndRoomMaskAndDefault : 0;
        float savedCapture = Time.captureDeltaTime;
        var lines = new List<string>();
        try
        {
            if (round != null) round.collidersAndRoomMaskAndDefault = ~0;
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteCargoLandingChecks), nameof(SkipDestroy)));
            harmony.Patch(AccessTools.PropertyGetter(assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true), "SquadDirector"),
                prefix: new HarmonyMethod(typeof(BlacksiteCargoLandingChecks), nameof(CrateDirector)));
            var shipPrefab = Prefab("-blacksiteBundlePath", "BlacksiteShip");
            var cratePrefab = Prefab("-contractsBundlePath", "BlacksiteCargoCrate");
            foreach (int fps in new[] { 30, 60, 120 })
            {
                Time.captureDeltaTime = 1f / fps;
                await NextFrame(); await NextFrame();
                lines.Add(await CrateOrder(assembly, shipPrefab, cratePrefab, false, fps));
                lines.Add(await CrateOrder(assembly, shipPrefab, cratePrefab, true, fps));
            }
            if (Failures.Count != 0)
                throw new Exception("#874 S3 crate order: " + string.Join(" | ", Failures));
            Debug.Log("PASS #874 S3 crate order (" + checks + " checks): " + string.Join("; ", lines));
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            if (round != null) round.collidersAndRoomMaskAndDefault = savedMask;
            _crateDirector = null;
            harmony.UnpatchSelf();
        }
    }

    private static async Task<string> CrateOrder(Assembly assembly, GameObject shipPrefab, GameObject cratePrefab, bool hover, int fps)
    {
        string mode = (hover ? "hover" : "ground") + " " + fps + "fps";
        var owned = new List<GameObject>();
        NavMeshData floorData = null;
        NavMeshDataInstance floorNavigation = default;
        Component ship = null;
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        try
        {
            // Scenario's world, somewhere of its own.
            var groundOrigin = new Vector3(hover ? 2600f : 2800f, 0f, 2600f + fps);
            var floor = new GameObject("CrateOrderFloor"); owned.Add(floor);
            floor.transform.position = groundOrigin + Vector3.down * .1f;
            floor.AddComponent<BoxCollider>().size = new Vector3(100, .2f, 100);
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(100, .2f, 100),
                transform = floor.transform.localToWorldMatrix, area = 0 } };
            floorData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(groundOrigin, new Vector3(100, 10, 100)), Vector3.zero, Quaternion.identity);
            floorNavigation = NavMesh.AddNavMeshData(floorData);
            var root = Object.Instantiate(shipPrefab); owned.Add(root);
            float footToDeck = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true), "DefaultFootToDeck").GetValue(null);
            root.transform.position = groundOrigin + Vector3.up * (hover ? 10f : footToDeck);
            root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
            ship = root.AddComponent(shipType);
            ((Behaviour)ship).enabled = false;
            Call(assembly.GetType(Ns + "BlacksiteBoardingGeometry", true), null, "Apply", root.transform);
            var door = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
            foreach (var collider in door.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            Set(ship, "_door", door.GetComponent<Animator>());
            Set(ship, "_landingRotation", root.transform.rotation);
            Replicate(ship, "_hoverDeployment", hover);
            Replicate(ship, "_phase", (byte)1);
            Physics.SyncTransforms();
            var configure = new object[] { root.transform, null };
            if (!(bool)Call(geometry, null, "ConfigureShip", configure)) throw new Exception((string)configure[1]);
            var accessType = assembly.GetType(Ns + (hover ? "BlacksiteRappelGeometry" : "BlacksiteBoardingGeometry"), true);
            var accessMethod = AccessTools.Method(accessType, "TryAccess");
            var accessArgs = new object[accessMethod.GetParameters().Length];
            accessArgs[0] = root.transform.position; accessArgs[1] = root.transform.rotation;
            accessArgs[2] = ~0; accessArgs[3] = footToDeck;
            int accessIndex = hover ? 5 : 4;
            if (hover) accessArgs[4] = 6;
            accessArgs[accessIndex + 3] = root.transform;
            if (!hover) { accessArgs[8] = 6; accessArgs[9] = false; }
            if (!(bool)accessMethod.Invoke(null, accessArgs))
                throw new Exception(mode + " crate-order preflight: " + accessArgs[accessIndex + 2]);
            Call(shipType, ship, "WriteAccessServer", accessArgs[accessIndex], footToDeck);
            Set(ship, "_navigationData", Call(assembly.GetType(Ns + "BlacksiteShipNavigation", true), null, "Build", root.transform, door));
            Call(shipType, ship, "FinishNavigation");
            Physics.SyncTransforms();
            // #1305: touchdown publishes the plan the search sealed for this pose (ShipCrossingChecks' plan and seal).
            var crateEntrance = groundOrigin + Vector3.forward * 30f;
            if (!BlacksiteShipCrossingChecks.TrySearchPlan(assembly, root.transform.position, root.transform.rotation, accessArgs[accessIndex],
                    (Vector3)accessArgs[accessIndex + 1], crateEntrance, 6, ~0, out object cratePlan, out string planWhy))
                throw new Exception(mode + " crate-order fixture has no landing plan: " + planWhy);
            BlacksiteShipCrossingChecks.Seal(ship, cratePlan, crateEntrance, 6);

            // The crate PrepareCargoContainer would have put aboard, measured by its own MeasureCargo.
            var crateRoot = Object.Instantiate(cratePrefab); owned.Add(crateRoot);
            var crateType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidCargoCrate", true);
            var crate = crateRoot.GetComponent(crateType) ?? crateRoot.AddComponent(crateType);
            ((Behaviour)crate).enabled = false;
            var stand = (Transform)Get(ship, "CargoDeckAnchor");
            crateRoot.transform.SetPositionAndRotation(stand.position, root.transform.rotation);
            if (!(bool)Call(shipType, ship, "MeasureCargo", cratePrefab)) throw new Exception(mode + ": the shipped crate has no measurable footprint");
            Set(ship, "_cargoContainer", crate);
            Replicate(ship, "_cargoContainerId", CrateId);
            Replicate(ship, "_cargoMotion", (byte)3);
            Replicate(ship, "_cargoLayout", (byte)0);

            var mission = root.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            Replicate(mission, "_initialized", true);
            Set(ship, "_mission", mission);
            Set(ship, "_nextRendezvousCheck", float.PositiveInfinity);
            Set(ship, "_nextCargoDeploy", 0f);
            Set(ship, "_deploymentNotified", true);
            _crateDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);

            var ladder = AccessTools.Field(shipType, "Ladder").GetValue(ship);
            var headMethod = AccessTools.Method(ladder.GetType(), "TryGetAdmittedHead");
            var occupantCount = AccessTools.PropertyGetter(ladder.GetType(), "OccupantCount");
            ulong Head() { var a = new object[] { 0UL }; return (bool)headMethod.Invoke(ladder, a) ? (ulong)a[0] : ulong.MaxValue; }
            int Occupants() => (int)occupantCount.Invoke(ladder, null);
            byte Motion() => (byte)Get(ship, "CargoMotion");
            bool LayoutReady() => (bool)Get(ship, "CargoLayoutReady");
            byte Layout() => ((NetworkVariable<byte>)AccessTools.Field(shipType, "_cargoLayout").GetValue(ship)).Value;
            void Tick() => Call(shipType, ship, "TickRendezvousServer");

            if (!hover)
            {
                // Before touchdown is announced and proven the crate cannot deploy; it is item 0 from
                // its first tick all the same.
                AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new object[] { false });
                Set(ship, "_deploymentNotified", false);
                int held = 0, frames = 0;
                float from = Time.time;
                while (Time.time - from < 1f)
                {
                    Tick(); frames++;
                    if (Head() == CrateId && Occupants() == 1 && !LayoutReady()) held++;
                    await NextFrame();
                }
                Check(held == frames, mode + " the crate holds the ship FIFO from its first rendezvous tick while its layout is undecided: held "
                    + held + " of " + frames + " ticks, head=" + Head() + ", occupants=" + Occupants());
                AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new object[] { true });
                Set(ship, "_deploymentNotified", true);
                int holding = 0, notHolding = 0, afterTicks = 0, readyTicks = 0;
                from = Time.time;
                while (Time.time - from < 20f)
                {
                    Tick();
                    if (!LayoutReady()) { if (Head() == CrateId && Occupants() == 1) holding++; else notHolding++; }
                    else
                    {
                        readyTicks++;
                        if (Occupants() != 0) afterTicks++;
                        if (readyTicks >= fps / 2) break;
                    }
                    await NextFrame();
                }
                byte layout = Layout();
                Check(LayoutReady(), mode + " the ground layout is decided within 20 s of the proof: layout=" + layout);
                Check(notHolding == 0, mode + " the crate holds the lane until the layout is decided: " + notHolding + " ticks without it");
                Check(afterTicks == 0 && Occupants() == 0, mode + " the lane is empty once the layout is decided: " + afterTicks
                    + " ticks still held, occupants=" + Occupants());
                return mode + ": held " + (held + holding) + " ticks until layout=" + layout + " (motion " + Motion() + "), then empty for " + readyTicks + " ticks";
            }

            // One member still aboard: a registered, living, free soldier standing on the hull's deck strip
            // (#1233 S4 rule 1: aboard is the ship's live answer, Aboard, by body position).
            var memberRoot = new GameObject("CrateOrderMember"); owned.Add(memberRoot);
            Vector3 deckStance = root.transform.TransformPoint(new Vector3(0f, 0f, 2f));
            Vector3 groundStance = groundOrigin + new Vector3(30f, 0f, -30f);
            memberRoot.transform.position = deckStance;
            var net = memberRoot.AddComponent<NetworkObject>();
            var member = (EnemyAI)memberRoot.AddComponent(soldierType);
            member.enabled = false;
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 7302UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, 7302UL);
            var spawnVariable = AccessTools.Field(soldierType, "_spawnState").GetValue(member);
            var spawnType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
            var spawn = Activator.CreateInstance(spawnType);
            AccessTools.Field(spawnType, "IsConfigured").SetValue(spawn, true);
            AccessTools.Field(spawnType, "MemberIndex").SetValue(spawn, 0);
            AccessTools.Field(spawnVariable.GetType(), "m_InternalValue").SetValue(spawnVariable, spawn);
            member.isOutside = true;
            Check((bool)Call(shipType, ship, "Aboard", deckStance), mode + " the member on the deck strip reads aboard the ship at " + deckStance);
            AccessTools.Method(_crateDirector.GetType(), "RegisterMember").Invoke(_crateDirector, new object[] { member });

            int aboardTicks = 0, heldAboard = 0;
            float start = Time.time;
            while (Time.time - start < 5f)
            {
                Tick(); aboardTicks++;
                if (Head() == CrateId || Occupants() != 0) heldAboard++;
                await NextFrame();
            }
            Check(heldAboard == 0 && Motion() == 3, mode + " with a member aboard the crate never holds the lane over 5 s: held "
                + heldAboard + " of " + aboardTicks + " ticks, motion=" + Motion());
            // The member leaves the ship: its body stands on the ground.
            memberRoot.transform.position = groundStance;
            Check(!(bool)Call(shipType, ship, "Aboard", groundStance), mode + " the member on the ground reads off the ship at " + groundStance);
            int requested = -1, onCable = 0, heldOnCable = 0, groundTicks = 0, heldOnGround = 0, tick = 0;
            float lowerFrom = Time.time, landedAt = -1f;
            while (Time.time - lowerFrom < 30f)
            {
                Tick(); tick++;
                byte motion = Motion();
                if (requested < 0 && Head() == CrateId) requested = tick;
                if (motion == 1 || motion == 2) { onCable++; if (Head() == CrateId && Occupants() == 1) heldOnCable++; }
                if (motion == 0)
                {
                    if (landedAt < 0f) landedAt = Time.time - lowerFrom;
                    groundTicks++;
                    if (Occupants() != 0) heldOnGround++;
                    if (groundTicks >= fps / 2) break;
                }
                await NextFrame();
            }
            Check(requested == 1, mode + " once every member has left the crate requests the lane on the next tick: first held at tick " + requested);
            Check(onCable > 0 && heldOnCable == onCable, mode + " the crate holds the lane every tick it is on the cable: " + heldOnCable + " of " + onCable);
            Check(landedAt >= 0f, mode + " the lowering reaches the ground within 30 s: motion=" + Motion() + ", layout=" + Layout());
            Check(groundTicks > 0 && heldOnGround == 0 && Occupants() == 0, mode + " the lane is released on the ground: " + heldOnGround + " of " + groundTicks + " ticks still held");
            return mode + ": 0 of " + aboardTicks + " ticks held with a member aboard; requested on tick " + requested + " after the last exit, held "
                + heldOnCable + "/" + onCable + " cable ticks, down in " + landedAt.ToString("0.00") + " s, then empty";
        }
        finally
        {
            if (ship != null) Call(shipType, ship, "ReleaseNavigation");
            if (floorNavigation.valid) floorNavigation.Remove();
            if (floorData != null) Object.DestroyImmediate(floorData);
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            _crateDirector = null;
            Physics.SyncTransforms();
        }
    }

    // #874 N1: Icebound seed 61689179 round 3 aborted at touchdown with "door to lip: route endpoint
    // does not match physical floor ... nearestNavDelta=(0.003, 0.006, -0.426)": the deck navigation
    // ended 0.426 m aft of LipStep, past the 0.40 m ship-floor bind, on a leg the landing search had
    // proven on its own probe bake. The real ship is set at the logged pose on a synthetic ground plane
    // fitted through the four logged foot contacts, its bank fitted by the production
    // TryGroundPlacement exactly as the search fits it, and swept +/-0.05 m in x and z. #1305: touchdown
    // never judges the access; at every sample the search's own calls must plan the pose, the search's deck
    // proof must pass, and the probe bake must report the lip-to-deck-navigation gap the touchdown bake reports.
    // Only yaw and tilt were logged, not the quaternion, so this is a sweep around the pose, not a replay.
    private static readonly Vector3 IceboundOrigin = new Vector3(-151.23f, 2.49f, -45.47f);
    private static readonly float[] IceboundFootGround = { -1.39f, -1.54f, -1.25f, -1.54f }; // FL FR BL BR
    // A third of the 0.15 m deck voxel (agent radius 0.45 / 3): two bakes that agree on the voxel phase
    // differ by float error only; a phase disagreement moves the eroded edge by a whole voxel.
    private const float LipGapAgreement = .05f;

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static async Task RunLipAccess(Assembly assembly, Harmony parent)
    {
        checks = 0;
        Failures.Clear();
        var harmony = new Harmony(parent.Id + ".cargo-landing-lip");
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var navigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var boarding = assembly.GetType(Ns + "BlacksiteBoardingGeometry", true);
        var savedSamples = AccessTools.Field(geometry, "LowerHullSamples").GetValue(null);
        var savedGeometry = AccessTools.PropertyGetter(geometry, "ShipGeometry").Invoke(null, null);
        var round = StartOfRound.Instance;
        int savedMask = round != null ? round.collidersAndRoomMaskAndDefault : 0;
        var owned = new List<GameObject>();
        NavMeshData floorData = null;
        NavMeshDataInstance floorNavigation = default;
        Component ship = null;
        try
        {
            if (round != null) round.collidersAndRoomMaskAndDefault = ~0;
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteCargoLandingChecks), nameof(SkipDestroy)));
            var shipPrefab = Prefab("-blacksiteBundlePath", "BlacksiteShip");
            float footToDeck = (float)AccessTools.Field(gear, "DefaultFootToDeck").GetValue(null);
            var feet = (ValueTuple<string, float, float>[])AccessTools.Field(gear, "Feet").GetValue(null);
            var lipStep = (Vector3)AccessTools.Field(boarding, "LipStep").GetValue(null);

            // The ground: the least-squares plane through the logged foot contacts at yaw 0.
            float mx = 0f, mz = 0f, my = 0f;
            for (int i = 0; i < feet.Length; i++) { mx += feet[i].Item2; mz += feet[i].Item3; my += IceboundFootGround[i]; }
            mx /= feet.Length; mz /= feet.Length; my /= feet.Length;
            float xx = 0f, zz = 0f, xz = 0f, xy = 0f, zy = 0f;
            for (int i = 0; i < feet.Length; i++)
            {
                float x = feet[i].Item2 - mx, z = feet[i].Item3 - mz, y = IceboundFootGround[i] - my;
                xx += x * x; zz += z * z; xz += x * z; xy += x * y; zy += z * y;
            }
            float determinant = xx * zz - xz * xz;
            float slopeX = (xy * zz - zy * xz) / determinant, slopeZ = (zy * xx - xy * xz) / determinant;
            var anchor = new Vector3(IceboundOrigin.x + mx, my, IceboundOrigin.z + mz);
            float PlaneY(float x, float z) => anchor.y + slopeX * (x - anchor.x) + slopeZ * (z - anchor.z);
            var normal = new Vector3(-slopeX, 1f, -slopeZ).normalized;
            var floor = new GameObject("IceboundLipFloor"); owned.Add(floor);
            floor.transform.SetPositionAndRotation(anchor - normal * .1f, Quaternion.FromToRotation(Vector3.up, normal));
            floor.AddComponent<BoxCollider>().size = new Vector3(80f, .2f, 80f);
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(80f, .2f, 80f),
                transform = floor.transform.localToWorldMatrix, area = 0 } };
            floorData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(anchor, new Vector3(100f, 20f, 100f)), Vector3.zero, Quaternion.identity);
            floorNavigation = NavMesh.AddNavMeshData(floorData);

            // The ship waits far from the site while each pose is fitted, as it does during the search.
            var park = new Vector3(3000f, -500f, 3000f);
            var root = Object.Instantiate(shipPrefab); owned.Add(root);
            root.transform.position = park;
            root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
            ship = root.AddComponent(shipType);
            ((Behaviour)ship).enabled = false;
            Call(boarding, null, "Apply", root.transform);
            var door = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
            foreach (var collider in door.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            Set(ship, "_door", door.GetComponent<Animator>());
            Replicate(ship, "_hoverDeployment", false);
            Replicate(ship, "_phase", (byte)1);
            Physics.SyncTransforms();
            var configure = new object[] { root.transform, null };
            if (!(bool)Call(geometry, null, "ConfigureShip", configure)) throw new Exception((string)configure[1]);

            var place = AccessTools.Method(geometry, "TryGroundPlacement");
            var access = AccessTools.Method(boarding, "TryAccess");
            var lipEnds = AccessTools.Method(navigation, "TryLipEnds");
            var lipGap = AccessTools.Method(navigation, "LipNavGap");
            var advance = AccessTools.Method(navigation, "AdvanceCandidateDeck");
            var navPoint = AccessTools.Method(geometry, "TryNavPoint");
            var lipTail = AccessTools.Method(navigation, "TryLipTail");
            var walkRoute = AccessTools.Method(geometry, "WalkRoute");
            var probe = (Transform)AccessTools.PropertyGetter(assembly.GetType(Ns + "BlacksitePhysicalStep", true), "ProbeTransform").Invoke(null, null);
            object groundNavTolerance = navPoint.GetParameters()[4].DefaultValue;
            Check(place != null && access != null && lipEnds != null && lipGap != null && advance != null && lipTail != null && walkRoute != null,
                "#874 N1: the placement, access, lip, door-to-lip walk and deck-proof rules are reachable from the fixture");
            if (place == null || access == null || lipEnds == null || lipGap == null || advance == null || lipTail == null || walkRoute == null)
                throw new Exception("Cargo landing lip access: " + string.Join(" | ", Failures));

            var touchdownGaps = new List<float>();
            float probeGap = float.NaN, worstDisagreement = 0f, tilt = 0f;
            int samples = 0, walked = 0, legacyBinds = 0;
            Vector3 loggedOrigin = Vector3.zero;
            Quaternion loggedRotation = Quaternion.identity;
            bool centred = false;
            foreach (float dx in new[] { -.05f, 0f, .05f })
                foreach (float dz in new[] { -.05f, 0f, .05f })
                {
                    samples++;
                    string label = $"#874 N1 sample dx={dx:+0.00;-0.00;0.00} dz={dz:+0.00;-0.00;0.00}";
                    Call(shipType, ship, "ReleaseNavigation");
                    root.transform.SetPositionAndRotation(park, Quaternion.identity);
                    Physics.SyncTransforms();
                    var candidate = new Vector3(IceboundOrigin.x + dx, 0f, IceboundOrigin.z + dz);
                    candidate.y = PlaneY(candidate.x, candidate.z);
                    var placeArgs = new object[] { candidate, Quaternion.identity, ~0, footToDeck, null, null, null, null };
                    if (!(bool)place.Invoke(null, placeArgs)) { Check(false, label + ": the production ground fit refuses the pose: " + placeArgs[6]); continue; }
                    var origin = (Vector3)placeArgs[4];
                    var rotation = (Quaternion)placeArgs[5];
                    tilt = Vector3.Angle(Vector3.up, rotation * Vector3.up);
                    if (dx == 0f && dz == 0f) { loggedOrigin = origin; loggedRotation = rotation; centred = true; }
                    Check(tilt >= 1.5f && tilt <= 4f, label + ": the fitted bank reproduces the logged 2.4-degree tilt, fitted " + tilt.ToString("0.00"));
                    Check(Mathf.Abs(origin.y - IceboundOrigin.y) < .1f, label + ": the fitted deck stands at the logged 2.49 m, fitted " + origin.y.ToString("0.000"));

                    root.transform.SetPositionAndRotation(origin, rotation);
                    Set(ship, "_landingRotation", rotation);
                    Physics.SyncTransforms();
                    var accessArgs = new object[access.GetParameters().Length];
                    accessArgs[0] = origin; accessArgs[1] = rotation; accessArgs[2] = ~0; accessArgs[3] = footToDeck;
                    accessArgs[7] = root.transform; accessArgs[8] = 6; accessArgs[9] = false;
                    if (!(bool)access.Invoke(null, accessArgs)) { Check(false, label + ": access preflight: " + accessArgs[6]); continue; }
                    Call(shipType, ship, "WriteAccessServer", accessArgs[4], footToDeck);
                    // #874 Q11: the production touchdown bake, asynchronous exactly as the ship runs it.
                    Call(shipType, ship, "BeginNavigationBuild");
                    var bake = (AsyncOperation)AccessTools.Field(shipType, "_navigationBuild").GetValue(ship);
                    for (int frame = 0; frame < 600 && bake != null && !bake.isDone; frame++) await NextFrame();
                    Check(bake == null || bake.isDone, label + ": the touchdown bake completes within 600 frames");
                    Call(shipType, ship, "FinishNavigation");
                    Physics.SyncTransforms();
                    // The leg itself on the real hull: the touchdown bake walks from the door onto the lip.
                    var tailArgs = new object[] { root.transform, probe, ~0, true, null, null, null };
                    string walkWhy = null;
                    bool walks = (bool)lipTail.Invoke(null, tailArgs);
                    if (!walks) walkWhy = (string)tailArgs[6];
                    else
                    {
                        var walkArgs = new object[] { probe, root.transform.Find("DoorApproach").position, tailArgs[4], ~0, null, null, false };
                        walks = (bool)walkRoute.Invoke(null, walkArgs);
                        walkWhy = (string)walkArgs[5];
                    }
                    if (walks) walked++;
                    Check(walks, label + ": the touchdown bake walks door to lip on the banked hull: " + walkWhy);
                    var entrance = new Vector3(origin.x, 0f, origin.z + 30f);
                    entrance.y = PlaneY(entrance.x, entrance.z);
                    bool planned = BlacksiteShipCrossingChecks.TrySearchPlan(assembly, origin, rotation, accessArgs[4], (Vector3)accessArgs[5],
                        entrance, 6, ~0, out _, out string planWhy);
                    Check(planned, label + ": the search's own calls plan the pose: " + planWhy);

                    var endArgs = new object[] { root.transform, ~0, null, null, null };
                    float touchdownGap = float.NaN;
                    if ((bool)lipEnds.Invoke(null, endArgs))
                    {
                        touchdownGap = (float)lipGap.Invoke(null, new[] { endArgs[2], endArgs[3] });
                        touchdownGaps.Add(touchdownGap);
                    }
                    else Check(false, label + ": the touchdown bake has lip ends: " + endArgs[4]);
                    // Evidence only: whether the endpoint the leg used to bind would bind at this pose.
                    var legacyArgs = new object[] { root.transform.TransformPoint(lipStep), ~0, null, 1.5f, groundNavTolerance };
                    if ((bool)navPoint.Invoke(null, legacyArgs)) legacyBinds++;

                    // The search's own deck proof for this rotation and ladder, sliced as the search slices it.
                    var deckArgs = new object[] { rotation, accessArgs[4], null, null, null };
                    bool proofDone = false, proofPassed = false;
                    for (int frame = 0; frame < 600 && !proofDone; frame++)
                    {
                        for (int call = 0; call < 256 && !proofDone; call++)
                        {
                            proofPassed = (bool)advance.Invoke(null, deckArgs);
                            proofDone = (bool)deckArgs[2];
                        }
                        if (!proofDone) await NextFrame();
                    }
                    Check(proofDone, label + ": the search's deck proof completes within 600 frames");
                    Check(proofPassed, label + ": the search's deck proof passes door to lip: " + deckArgs[3]);
                    if (!proofDone || !proofPassed || float.IsNaN(touchdownGap)) continue;
                    probeGap = (float)deckArgs[4];
                    float disagreement = Mathf.Abs(probeGap - touchdownGap);
                    worstDisagreement = Mathf.Max(worstDisagreement, disagreement);
                    Check(disagreement <= LipGapAgreement, label + $": the probe bake and the touchdown bake agree on the lip gap, probe={probeGap:0.000} touchdown={touchdownGap:0.000}");
                }
            float lowest = touchdownGaps.Count > 0 ? touchdownGaps.Min() : float.NaN, highest = touchdownGaps.Count > 0 ? touchdownGaps.Max() : float.NaN;
            Check(touchdownGaps.Count == samples && highest - lowest <= LipGapAgreement,
                $"#874 N1: the touchdown lip gap belongs to the hull, not to where it stands: {lowest:0.000}..{highest:0.000} m over {touchdownGaps.Count}/{samples} samples");

            // Evidence only, never asserted: the pre-N1 deck bake (world-frame NavMeshData at zero and
            // identity, raw CollectSources with the door markup, the old settings) at the fitted logged
            // pose, swept along x and then z over +/-0.10 m in 0.01 m steps. The gap is what the live
            // abort measured: LipStep's floor to the nearest deck navigation within 3 m, and over the
            // bind is TryNavSample's own refusal (not within 0.40 m, or more than 0.15 m off the floor).
            string oldBake = "old world-frame bake not measured: the centre pose did not fit";
            if (centred)
            {
                Call(shipType, ship, "ReleaseNavigation");
                int deckArea = (int)AccessTools.Field(navigation, "DeckArea").GetValue(null);
                int deckMask = (int)AccessTools.Field(navigation, "DeckAreaMask").GetValue(null);
                var ground = AccessTools.Method(geometry, "Ground");
                var oldSettings = NavMesh.GetSettingsByIndex(0);
                oldSettings.agentHeight = 2.8f; oldSettings.agentRadius = .45f; oldSettings.buildHeightMesh = true;
                var oldMarkups = new List<NavMeshBuildMarkup> { new NavMeshBuildMarkup { root = door, ignoreFromBuild = true } };
                float oldLowest = float.PositiveInfinity, oldHighest = float.NegativeInfinity;
                int oldBakes = 0, oldOver = 0, oldMissing = 0;
                for (int axis = 0; axis < 2; axis++)
                    for (int step = -10; step <= 10; step++)
                    {
                        var offset = axis == 0 ? new Vector3(step * .01f, 0f, 0f) : new Vector3(0f, 0f, step * .01f);
                        root.transform.SetPositionAndRotation(loggedOrigin + offset, loggedRotation);
                        Physics.SyncTransforms();
                        var oldSources = new List<NavMeshBuildSource>();
                        NavMeshBuilder.CollectSources(root.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, deckArea, oldMarkups, oldSources);
                        for (int i = 0; i < oldSources.Count; i++) { var source = oldSources[i]; source.area = deckArea; oldSources[i] = source; }
                        var oldData = NavMeshBuilder.BuildNavMeshData(oldSettings, oldSources,
                            new Bounds(root.transform.position + Vector3.up * 2f, new Vector3(50f, 18f, 50f)), Vector3.zero, Quaternion.identity);
                        var oldInstance = NavMesh.AddNavMeshData(oldData);
                        try
                        {
                            oldBakes++;
                            var groundArgs = new object[] { root.transform.TransformPoint(lipStep), .6f, ~0, null, null };
                            if (!(bool)ground.Invoke(null, groundArgs)) { oldMissing++; continue; }
                            var lipFloor = ((RaycastHit)groundArgs[4]).point;
                            if (!NavMesh.SamplePosition(lipFloor, out var nearest, 3f, deckMask)) { oldMissing++; oldOver++; continue; }
                            float gap = Vector3.Distance(nearest.position, lipFloor);
                            oldLowest = Mathf.Min(oldLowest, gap); oldHighest = Mathf.Max(oldHighest, gap);
                            if (gap > .4f || Mathf.Abs(nearest.position.y - lipFloor.y) > .15f) oldOver++;
                        }
                        finally { oldInstance.Remove(); Object.DestroyImmediate(oldData); }
                    }
                oldBake = $"old world-frame bake over x then z +/-0.10 m in 0.01 m steps: gap={oldLowest:0.000}..{oldHighest:0.000} m, "
                    + $"past the 0.40 m bind on {oldOver}/{oldBakes} ({oldMissing} without a lip floor or deck navigation within 3 m)"
                    + (oldOver == 0 ? "; the old bake never exceeds 0.40 m at this pose, so the live 0.426 m had another component "
                        + "(e.g. runtime children under the live ship, or a pose the logged yaw/tilt does not pin down)" : "");
            }
            Debug.Log("#874 N1 evidence: " + oldBake);
            if (Failures.Count != 0)
                throw new Exception("Cargo landing lip access: " + string.Join(" | ", Failures));
            Debug.Log($"PASS cargo landing lip access (#874 N1): {checks} checks; Icebound 61689179 pose origin={loggedOrigin:F2} tilt={tilt:0.00} "
                + $"swept +/-0.05 m over {samples} samples; the touchdown bake walks door to lip {walked}/{samples}; lipNavGap touchdown={lowest:0.000}..{highest:0.000} m, "
                + $"probe={probeGap:0.000} m, |probe-touchdown| max={worstDisagreement:0.000} m (tolerance {LipGapAgreement:0.00}); "
                + $"the old LipStep endpoint binds inside 0.40 m on {legacyBinds}/{samples}; {oldBake}.");
        }
        finally
        {
            if (ship != null) Call(shipType, ship, "ReleaseNavigation");
            if (floorNavigation.valid) floorNavigation.Remove();
            if (floorData != null) Object.DestroyImmediate(floorData);
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (round != null) round.collidersAndRoomMaskAndDefault = savedMask;
            AccessTools.Field(geometry, "LowerHullSamples").SetValue(null, savedSamples);
            AccessTools.PropertySetter(geometry, "ShipGeometry").Invoke(null, new[] { savedGeometry });
            Physics.SyncTransforms();
            harmony.UnpatchSelf();
        }
    }

    private static void Scenario(Assembly assembly, Harmony harmony, GameObject shipPrefab, GameObject cratePrefab, bool hover)
    {
        var owned = new List<GameObject>();
        NavMeshData floorData = null;
        NavMeshDataInstance floorNavigation = default;
        Component ship = null;
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        string mode = hover ? "hover" : "ground";
        try
        {
            var groundOrigin = new Vector3(2000f, 0f, 2000f);
            var floor = new GameObject("CargoLandingFloor"); owned.Add(floor);
            floor.transform.position = groundOrigin + Vector3.down * .1f;
            floor.AddComponent<BoxCollider>().size = new Vector3(100, .2f, 100);
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(100, .2f, 100),
                transform = floor.transform.localToWorldMatrix, area = 0 } };
            floorData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(groundOrigin, new Vector3(100, 10, 100)), Vector3.zero, Quaternion.identity);
            floorNavigation = NavMesh.AddNavMeshData(floorData);

            var root = Object.Instantiate(shipPrefab); owned.Add(root);
            float footToDeck = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true), "DefaultFootToDeck").GetValue(null);
            root.transform.position = groundOrigin + Vector3.up * (hover ? 10f : footToDeck);
            root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
            ship = root.AddComponent(shipType);
            ((Behaviour)ship).enabled = false;
            Call(assembly.GetType(Ns + "BlacksiteBoardingGeometry", true), null, "Apply", root.transform);
            var door = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
            foreach (var collider in door.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            Set(ship, "_door", door.GetComponent<Animator>());
            Set(ship, "_landingRotation", root.transform.rotation);
            Replicate(ship, "_hoverDeployment", hover);
            Replicate(ship, "_phase", (byte)1);
            Physics.SyncTransforms();
            var configure = new object[] { root.transform, null };
            if (!(bool)Call(geometry, null, "ConfigureShip", configure)) throw new Exception((string)configure[1]);

            // Obtain the production geometry before cargo exists, just as landing search does.
            var accessType = assembly.GetType(Ns + (hover ? "BlacksiteRappelGeometry" : "BlacksiteBoardingGeometry"), true);
            var accessMethod = AccessTools.Method(accessType, "TryAccess");
            var accessArgs = new object[accessMethod.GetParameters().Length];
            accessArgs[0] = root.transform.position; accessArgs[1] = root.transform.rotation;
            accessArgs[2] = ~0; accessArgs[3] = footToDeck;
            int accessIndex = hover ? 5 : 4;
            if (hover) accessArgs[4] = 6;
            accessArgs[accessIndex + 3] = root.transform;
            if (!hover) { accessArgs[8] = 6; accessArgs[9] = false; }
            if (!(bool)accessMethod.Invoke(null, accessArgs))
                throw new Exception(mode + " fixture preflight: " + accessArgs[accessIndex + 2]);
            Call(shipType, ship, "WriteAccessServer", accessArgs[accessIndex], footToDeck);
            // #874 Q11: this scenario is synchronous, so it bakes the touchdown deck with the same
            // settings synchronously and hands it to the ship's own completion step.
            Set(ship, "_navigationData", Call(assembly.GetType(Ns + "BlacksiteShipNavigation", true), null, "Build", root.transform, door));
            Call(shipType, ship, "FinishNavigation");
            Vector3 entrance = groundOrigin + Vector3.forward * 30f;
            // #1305: the plan the search seals for this pose, made before any cargo exists; touchdown
            // publishes it (Seal, below) and never judges the access. The hull's physical passage proof that
            // still decides something is the re-landing's (TryProvePassageServer), asked with the ignored
            // cargo its one caller, ProveRelandingServer, passes: the ship's own crate, whatever its motion.
            if (!BlacksiteShipCrossingChecks.TrySearchPlan(assembly, root.transform.position, root.transform.rotation, accessArgs[accessIndex],
                    (Vector3)accessArgs[accessIndex + 1], entrance, 6, ~0, out object plan, out string planWhy))
                throw new Exception(mode + " fixture has no landing plan: " + planWhy);
            string reason = null;
            bool Prove()
            {
                Physics.SyncTransforms();
                var own = (Component)Get(ship, "CargoContainer");
                var args = new object[] { 6, own != null ? own.transform : null, ~0, null, null, null };
                bool result = (bool)Call(shipType, ship, "TryProvePassageServer", args);
                reason = (string)args[5];
                return result;
            }
            if (!Prove()) throw new Exception(mode + " empty fixture cannot prove access: " + reason);

            var crateRoot = Object.Instantiate(cratePrefab); owned.Add(crateRoot);
            var crateType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidCargoCrate", true);
            var crate = crateRoot.GetComponent(crateType) ?? crateRoot.AddComponent(crateType);
            ((Behaviour)crate).enabled = false;
            var stand = (Transform)Get(ship, "CargoDeckAnchor");
            crateRoot.transform.SetPositionAndRotation(stand.position, root.transform.rotation);
            Set(ship, "_cargoContainer", crate);
            Replicate(ship, "_cargoContainerId", 1UL);
            Replicate(ship, "_cargoMotion", (byte)3);
            Check(Prove(), mode + " the ship's own aboard crate does not obstruct its passage proof: " + reason);

            var foreign = Object.Instantiate(cratePrefab); owned.Add(foreign);
            foreign.name = crateRoot.name;
            foreign.transform.SetPositionAndRotation(stand.position, root.transform.rotation);
            Check(!Prove(), mode + " another identically named crate must obstruct");
            Object.DestroyImmediate(foreign);

            var blocker = new GameObject("ExternalLandingObstacle"); owned.Add(blocker);
            blocker.AddComponent<BoxCollider>().size = Vector3.one;
            blocker.transform.position = root.transform.TransformPoint(new Vector3(0, 2, 0));
            Check(!Prove(), mode + " external cabin obstruction must refuse the passage");
            blocker.transform.position = root.transform.TransformPoint(new Vector3(4.2f, 1, 0));
            Check(!Prove(), mode + " external side-hull obstruction must refuse the passage");
            Object.DestroyImmediate(blocker);
            crateRoot.transform.position = root.transform.TransformPoint(new Vector3(0, 0, 8.5f));
            Check(!Prove(), mode + " even attached cargo must not block the personnel doorway");
            crateRoot.transform.position = stand.position;
            Check(Prove(), mode + " access recovers after clearing physical obstructions: " + reason);

            if (hover) CableOwnership(shipType, ship, mode);

            // Recreate the 1.5-second post-arrival carving wait before the touchdown callback.
            var mission = root.AddComponent(assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true));
            ((Behaviour)mission).enabled = false;
            Replicate(mission, "_initialized", true);
            Set(ship, "_mission", mission);
            Set(ship, "_nextRendezvousCheck", float.PositiveInfinity);
            Set(ship, "_nextCargoDeploy", float.PositiveInfinity);
            AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new object[] { false });
            Set(ship, "_deploymentNotified", false);
            Replicate(ship, "_cargoLayout", (byte)0);
            Call(shipType, ship, "TickRendezvousServer");
            Check(!(bool)Get(ship, "CargoRetained"), mode + " pending access proof must not permanently refuse cargo deployment");
            Set(ship, "_deploymentNotified", true);
            Call(shipType, ship, "TickRendezvousServer");
            Check((bool)Get(ship, "CargoRetained"), mode + " completed but unproven access still retains cargo safely");
            Replicate(ship, "_cargoLayout", (byte)0);
            Check(Prove(), mode + " cargo remains valid during later access proof: " + reason);
            BlacksiteShipCrossingChecks.Seal(ship, plan, entrance, 6);
            Check((bool)Get(ship, "PassageProven"), mode + " the touchdown seal publishes the passage with the crate aboard");
            Call(shipType, ship, "TickRendezvousServer");
            Check(!(bool)Get(ship, "CargoRetained"), mode + " proven passage leaves cargo eligible for deployment");
        }
        finally
        {
            if (ship != null) Call(shipType, ship, "ReleaseNavigation");
            if (floorNavigation.valid) floorNavigation.Remove();
            if (floorData != null) Object.DestroyImmediate(floorData);
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            Physics.SyncTransforms();
        }
    }

    /// <summary>
    /// #874 F04 / S3: cable OWNERSHIP on the real controller, with the shipped hull and crate.
    /// <c>RecoverCargoContainer</c> is a turn in the ship's one FIFO: a member holding the lane
    /// defers the lift, the lift starts the moment the rope is free, and the cache then holds the
    /// lane under its own container id.
    ///
    /// Every state below is written into the real replicated fields and every verdict comes from
    /// the production methods. Honest limit: with no squad director on a fixture ship the
    /// touchdown-footprint term of the clearance rule is not reachable here - only the phase
    /// parameter that selects it is, which is what the deployment-sequence pair below asserts.
    /// </summary>
    private static void CableOwnership(Type shipType, object ship, string mode)
    {
        var ladder = AccessTools.Field(shipType, "Ladder").GetValue(ship);
        var queueType = ladder.GetType();
        var requestMethod = AccessTools.Method(queueType, "Request");
        var releaseMethod = AccessTools.Method(queueType, "Release");
        var occupantMethod = AccessTools.Method(queueType, "HasOccupant");
        var headMethod = AccessTools.Method(queueType, "TryGetAdmittedHead");
        var occupantCount = AccessTools.PropertyGetter(queueType, "OccupantCount");
        var clearMethod = AccessTools.Method(shipType, "CableClearFor");
        Check(clearMethod != null && requestMethod != null,
            mode + " #874 F04: the cable clearance rule and the ladder lane are reachable from the fixture");
        if (clearMethod == null || requestMethod == null) return;

        bool Lane(ulong member) => (bool)requestMethod.Invoke(ladder, new object[] { member, Time.time });
        void Free(ulong member) => releaseMethod.Invoke(ladder, new object[] { member });
        bool Occupied() => (bool)occupantMethod.Invoke(ladder, new object[] { Time.time });
        ulong Head() { var a = new object[] { 0UL }; return (bool)headMethod.Invoke(ladder, a) ? (ulong)a[0] : ulong.MaxValue; }
        bool Clear(bool lowering, out string why)
        { var a = new object[] { lowering, null }; bool ok = (bool)clearMethod.Invoke(ship, a); why = (string)a[1]; return ok; }
        byte Motion() => (byte)Get(ship, "CargoMotion");
        void SetMotion(byte value) => Replicate(ship, "_cargoMotion", value);

        // The phase split, on the controller's own predicates. The last row is the repair: before
        // #874 F04 a cache STANDING on the touchdown answered CargoUsesCable true, so it owned the
        // rope for the whole round and every consumer of that predicate believed it.
        SetMotion(3);
        Check(!(bool)Get(ship, "CargoUsesCable") && !(bool)Get(ship, "CargoBlocksPersonnelCable"),
            mode + " an aboard cache neither owns the rope nor blocks a climb");
        foreach (byte moving in new byte[] { 1, 2 })
        {
            SetMotion(moving);
            Check((bool)Get(ship, "CargoUsesCable") && (bool)Get(ship, "CargoBlocksPersonnelCable"),
                mode + " a cache on the rope owns it outright, motion=" + moving);
        }
        SetMotion(0);
        Check(!(bool)Get(ship, "CargoUsesCable") && (bool)Get(ship, "CargoBlocksPersonnelCable"),
            mode + " a cache standing on the touchdown blocks a climb WITHOUT owning the rope");

        // A named holder defers the lift; it does not refuse it forever, and a DEFERRAL changes
        // nothing else about the cache.
        //
        // #874 F04 (initial-network-review B1): this is the row that was wrong. The deferred lift
        // used to write RETAINED before either gate, so a crate still physically standing on the
        // touchdown stopped being a ground cache: ContainerOnGround went false, every carrier that
        // arrived STAGED beside a crate it could have loaded into (Cargo.cs:83-84), the staged
        // record latched CargoHoldsBoarding, and the only trigger that re-enters
        // RecoverCargoContainer requires that to be false - so the lift was never retried and the
        // grounded crate held the rope for the rest of the round.
        Replicate(ship, "_cargoLayout", (byte)1);
        Vector3 touchdown = (Vector3)Get(ship, "DropLandingPosition");
        Vector3 rendezvous = (Vector3)Get(ship, "RendezvousPosition");
        Replicate(ship, "_cargoGround", touchdown);
        Check(Lane(5UL), mode + " a member can take the cable lane");
        Call(shipType, ship, "RecoverCargoContainer");
        Check(Motion() == 0, mode + " a lift is DEFERRED while a member holds the rope, never started under it");
        Check((bool)Get(ship, "ContainerOnGround") && !(bool)Get(ship, "CargoRetained"),
            mode + " and a deferred lift leaves a crate that is still standing on the touchdown LOADABLE");
        Check(Vector3.Distance((Vector3)Get(ship, "CargoLoadingPosition"), touchdown) < 2f,
            mode + " so a carrier arriving during the deferral is still sent to the crate rather than to the rendezvous point");
        Check(!Clear(false, out string blocked) && !string.IsNullOrEmpty(blocked),
            mode + " the deferral names its owner: " + blocked);
        Free(5UL);
        Call(shipType, ship, "RecoverCargoContainer");
        Check(Motion() == 2, mode + " the lift starts as soon as the rope is free - the 2026-09-21 run never reached this");
        Check((bool)Get(ship, "CargoRetained") && !(bool)Get(ship, "ContainerOnGround"),
            mode + " the ground layout closes with the lift ITSELF, never with the decision to attempt one");
        Check(Vector3.Distance((Vector3)Get(ship, "CargoLoadingPosition"), rendezvous) < .01f,
            mode + " and only a crate that has actually left the ground sends staging to the rendezvous point");
        Check(Occupied() && Head() == 1UL, mode + " and the cache holds the cable lane under its own container id");
        Check(Lane(1UL) && (int)occupantCount.Invoke(ladder, null) == 1,
            mode + " a renewal keeps ONE reservation rather than opening a second");
        Check(Clear(false, out string self), mode + " a trip is never refused by the cache's own hold: " + self);
        Call(shipType, ship, "RecoverCargoContainer");
        Check(Motion() == 2, mode + " and a cache already on the rope is not sent on a second trip");

        // The phase parameter is load-bearing: a lowering owes the deployment sequence, a lift
        // does not. This is the same branch that decides the touchdown footprint.
        Set(ship, "_deploymentNotified", false);
        Check(!Clear(true, out string lowerWhy) && !string.IsNullOrEmpty(lowerWhy),
            mode + " a lowering owes the deployment sequence: " + lowerWhy);
        Check(Clear(false, out _), mode + " a lift, which leaves the ground, does not owe it");

        // Round transition: the ship goes and its cache's lane goes with it.
        Call(shipType, ship, "ReleaseRappel");
        Check(!Occupied(), mode + " a despawning ship hands the cache's cable lane back");

        // Leave the fixture exactly as it was found; the scenario that follows owns this state.
        Free(1UL);
        SetMotion(3);
        Replicate(ship, "_cargoLayout", (byte)0);
        Set(ship, "_deploymentNotified", false);
    }
}
