using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using UnityEditorInternal;

// #874 S2.2: player body separation. The editor project's own collision matrix lets every layer
// collide with every layer, so the installed game's shipped matrix (read out of
// Lethal Company_Data/globalgamemanagers, PhysicsManager m_LayerCollisionMatrix) is applied here
// before any measurement and restored afterwards. Boundaries: PlayerControllerB.Update is not
// reachable headless, so the native push probe re-executes that method's exact enemy-push formula;
// no frames elapse inside an -executeMethod run, so movement is stepped by hand.
public static class BlacksiteBodySeparationChecks
{
    private static readonly uint[] ShippedMatrix =
    {
        4122639359u,4122639359u,4122639359u,4088081207u,4122639359u,4122639359u,3047844343u,3048897527u,
        4122672127u,3047848895u,3019898880u,4122639359u,2148539319u,3048893439u,3036687351u,3036676352u,
        3221291016u,3048877055u,3047686144u,4121832447u,2981247415u,4122881023u,3045064704u,4127075327u,
        4127124479u,3221225480u,4126076919u,2952790016u,4261343231u,3187601407u,2544437567u,4294967295u,
    };
    private const int PlayerLayer = 3;
    private const int EnemiesLayer = 19;
    private const int BodyLayer = 23;
    private const int ShotgunMask = 524288;        // ShotgunItem.ShootGun enemy sweep
    private const int ShovelMask = 1084754248;     // Shovel.shovelMask
    private const int WorldMask = 1107298561;      // StartOfRound.collidersAndRoomMaskAndDefault
    // PlayerControllerB: thisController.radius is assigned 0.4f; standing height/center are the
    // uncrouched lerp targets in its Update.
    private const float PlayerRadius = .4f;
    private const float PlayerHeight = 2.5f;
    private const float PlayerCenterY = 1.28f;
    private const float PlayerSkin = .08f;
    private const float WalkSpeed = 4.5f;

    private static bool server = true;
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool SkipVanillaPresentation() => false;
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".body-separation");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var bodyType = assembly.GetType(ns + "BlacksiteBodyCollision", true);
        var rigType = assembly.GetType(ns + "BlacksiteSoldierRigBinding", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var ensure = AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations._Shared.EnemyBodyCollision", true), "Ensure");
        var objects = new List<GameObject>();
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        CapsuleCollider Body(GameObject go)
        {
            var capsule = (CapsuleCollider)ensure.Invoke(null, new object[] { go,
                AccessTools.Field(bodyType, "ObjectName").GetRawConstantValue(),
                AccessTools.Field(bodyType, "Radius").GetRawConstantValue(),
                AccessTools.Field(bodyType, "Height").GetRawConstantValue(),
                AccessTools.Field(bodyType, "CenterY").GetRawConstantValue(), false });
            AccessTools.Method(bodyType, "AttachMarker").Invoke(null, new object[] { capsule });
            return capsule;
        }

        var savedIgnores = new bool[32, 32];
        for (int i = 0; i < 32; i++)
            for (int j = 0; j < 32; j++)
                savedIgnores[i, j] = Physics.GetIgnoreLayerCollision(i, j);
        try
        {
            for (int i = 0; i < 32; i++)
                for (int j = i; j < 32; j++)
                    Physics.IgnoreLayerCollision(i, j, ((ShippedMatrix[i] >> j) & 1u) == 0u);
            Check(!Physics.GetIgnoreLayerCollision(PlayerLayer, BodyLayer),
                "shipped matrix must let Player collide with the chosen body layer");
            Check(!Physics.GetIgnoreLayerCollision(PlayerLayer, EnemiesLayer),
                "shipped matrix must let Player collide with Enemies (the trigger capsule's layer)");
            Check(Physics.GetIgnoreLayerCollision(PlayerLayer, PlayerLayer),
                "shipped matrix reproduction sanity: players do not collide with each other");

            // ---- production loader path on the actual bundled soldier prefab ----
            var args = Environment.GetCommandLineArgs();
            int contractsIndex = Array.IndexOf(args, "-contractsBundlePath");
            Check(contractsIndex >= 0, "body separation needs -contractsBundlePath");
            var loaded = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(
                "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
            var contracts = loaded ?? AssetBundle.LoadFromFile(args[contractsIndex + 1]);
            Check(contracts != null, "contracts bundle loadback");
            var prefab = contracts.LoadAsset<GameObject>(
                "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
            Check(prefab != null, "actual production soldier prefab");

            var actor = UnityEngine.Object.Instantiate(prefab);
            objects.Add(actor);
            actor.name = "ProductionSoldier";
            foreach (var behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null) behaviour.enabled = false;
            var soldier = (EnemyAI)actor.AddComponent(soldierType);
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"),
                prefix: new HarmonyMethod(typeof(BlacksiteBodySeparationChecks), nameof(Server)));

            var bind = AccessTools.Method(rigType, "TryBind");
            var bindArgs = new object[] { actor, null, null };
            bool bound = (bool)bind.Invoke(null, bindArgs);
            Check(bound, "authored rig contract on the production prefab: " + bindArgs[2]);
            var rig = bindArgs[1];
            // This editor cannot AddComponent the installed EnemyAICollisionDetect directly, so the
            // authored hit capsule gets the fixture subclass first; the loader then wires that one.
            var authoredHit = (CapsuleCollider)AccessTools.Property(rigType, "HitCapsule").GetValue(rig);
            Check(authoredHit != null, "authored hit capsule");
            if (authoredHit.GetComponent<EnemyAICollisionDetect>() == null)
                authoredHit.gameObject.AddComponent<FixtureCollision>();
            AccessTools.Method(loaderType, "EnsureSoldierHitDetection").Invoke(null, new[] { soldier, rig });
            AccessTools.Method(loaderType, "EnsureSoldierBodyCollision").Invoke(null, new object[] { soldier });

            var hit = (CapsuleCollider)AccessTools.Property(rigType, "HitCapsule").GetValue(rig);
            var body = (CapsuleCollider)AccessTools.Method(bodyType, "Find").Invoke(null, new object[] { actor });
            Check(body != null, "production loader creates the body capsule");
            Check(!body.isTrigger && body.gameObject.layer == BodyLayer,
                "body capsule is solid and on the chosen layer, was trigger=" + body.isTrigger + " layer=" + body.gameObject.layer);
            Check(body.GetComponent<EnemyAICollisionDetect>() == null && body.GetComponents<MonoBehaviour>().OfType<IHittable>().Count() == 0,
                "body capsule carries no damage receiver");
            Check(body.attachedRigidbody == null,
                "body capsule is a static collider, so it can never push another soldier's body");
            Check(hit != null && hit.isTrigger && hit.gameObject.layer == EnemiesLayer,
                "authored hit capsule stays a trigger on Enemies");
            Check(!body.transform.IsChildOf(hit.transform) && body.transform.parent == actor.transform,
                "body capsule hangs off the soldier root, never off the animated rig");
            Check(Body(actor) == body && actor.GetComponentsInChildren<CapsuleCollider>(true).Count(c =>
                    (bool)AccessTools.Method(bodyType, "IsBody").Invoke(null, new object[] { c })) == 1,
                "repeated soldier setup keeps one marked body and preserves geometry-query identity");
            Debug.Log("BODY_CAPSULE radius=" + body.radius + " height=" + body.height + " centerY=" + body.center.y
                + " layer=" + body.gameObject.layer + " | HIT_CAPSULE radius=" + hit.radius + " height=" + hit.height
                + " centerY=" + hit.center.y + " layer=" + hit.gameObject.layer);

            // ---- probes: what actually separates a player from a standing soldier ----
            var playerObject = Make("FixtureBodyPlayer");
            playerObject.layer = PlayerLayer;
            playerObject.tag = "Player";
            var controller = playerObject.AddComponent<CharacterController>();
            controller.radius = PlayerRadius;
            controller.height = PlayerHeight;
            controller.center = new Vector3(0f, PlayerCenterY, 0f);
            controller.skinWidth = PlayerSkin;
            controller.stepOffset = .4f;
            controller.slopeLimit = 45f;
            var player = playerObject.AddComponent<FixturePlayer>();
            player.thisController = controller;

            float expected = PlayerRadius + body.radius - PlayerSkin;
            actor.transform.position = new Vector3(0f, 0f, 4f);
            Physics.SyncTransforms();

            body.enabled = false;
            var triggerOnly = WalkInto(controller, actor.transform.position, Vector3.zero, Vector3.forward, 2f, null);
            Debug.Log("PROBE trigger-only: finalGap=" + triggerOnly.Gap + " crossed=" + triggerOnly.Crossed
                + " travelled=" + triggerOnly.Travelled);
            Check(triggerOnly.Crossed, "probe (a): the shipped trigger-only setup must reproduce the walk-through defect");

            var enemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType")
                .Invoke(null, new object[] { prefab });
            if (enemyType == null)
            {
                Debug.Log("UNRESOLVED probe (b): this editor cannot instantiate EnemyType, native push not measured");
            }
            else
            {
                Check(enemyType.pushPlayerForce == 0f && enemyType.pushPlayerDistance == 0f,
                    "the shipped soldier EnemyType has no push at all");
                enemyType.pushPlayerForce = 3f;
                enemyType.pushPlayerDistance = 1.5f;
                soldier.enemyType = enemyType;
                foreach (var detect in actor.GetComponentsInChildren<EnemyAICollisionDetect>(true))
                    detect.mainScript = soldier;
                var push = WalkInto(controller, actor.transform.position, Vector3.zero, Vector3.forward, 2f, NativePush);
                Debug.Log("PROBE native push (force=3, distance=1.5): finalGap=" + push.Gap + " crossed=" + push.Crossed
                    + " travelled=" + push.Travelled);
                soldier.enemyType = null;
                UnityEngine.Object.DestroyImmediate(enemyType);
            }

            body.enabled = true;
            Physics.SyncTransforms();
            var solid = WalkInto(controller, actor.transform.position, Vector3.zero, Vector3.forward, 2f, null);
            Debug.Log("PROBE dedicated capsule: finalGap=" + solid.Gap + " crossed=" + solid.Crossed
                + " maxStep=" + solid.MaxStep + " expected>=" + expected);
            Check(!solid.Crossed, "a player must never cross a standing soldier's centre plane");
            Check(solid.Gap >= expected - .02f,
                "player stops at least the radii sum minus skin width away, was " + solid.Gap + " expected " + expected);
            Check(solid.MaxStep <= WalkSpeed / 60f + PlayerSkin + .01f,
                "no position jump larger than one frame of movement, was " + solid.MaxStep);

            // Overlap at spawn resolves through the controller's own Move, never a position write.
            Vector3 inside = actor.transform.position;
            controller.enabled = false;
            playerObject.transform.position = inside;
            controller.enabled = true;
            Physics.SyncTransforms();
            for (int frame = 0; frame < 30; frame++) controller.Move(Vector3.zero);
            Check(playerObject.transform.position == inside,
                "nothing teleports a player that spawned inside a soldier");
            // The controller's own overlap recovery clears the penetration on its first Move; the
            // displacement is bounded by that penetration and every later frame is ordinary walking.
            float creep = .5f / 60f;
            controller.Move(Vector3.forward * creep);
            float pop = Vector3.Distance(
                new Vector3(playerObject.transform.position.x, 0f, playerObject.transform.position.z),
                new Vector3(inside.x, 0f, inside.z));
            float maxRecoveryStep = 0f;
            Vector3 previousRecovery = playerObject.transform.position;
            for (int frame = 0; frame < 120; frame++)
            {
                controller.Move(Vector3.forward * creep);
                maxRecoveryStep = Mathf.Max(maxRecoveryStep, Vector3.Distance(previousRecovery, playerObject.transform.position));
                previousRecovery = playerObject.transform.position;
            }
            Debug.Log("OVERLAP recovery: pop=" + pop + " maxLaterStep=" + maxRecoveryStep
                + " to=" + playerObject.transform.position);
            Check(pop >= expected - .05f,
                "a player standing inside a soldier is pushed clear by its own Move, separated " + pop);
            Check(pop <= expected + PlayerSkin + .15f,
                "recovery is bounded by the overlap it resolves, not an arbitrary teleport, was " + pop);
            Check(maxRecoveryStep <= creep + PlayerSkin + .01f,
                "once clear, the player walks normally, was " + maxRecoveryStep);

            // ---- 1.3 m doorway, in sequence and together ----
            var left = Make("DoorFrameLeft");
            left.layer = 8;
            left.transform.position = new Vector3(-2.65f, 1.5f, 10f);
            left.AddComponent<BoxCollider>().size = new Vector3(4f, 3f, .4f);
            var right = Make("DoorFrameRight");
            right.layer = 8;
            right.transform.position = new Vector3(2.65f, 1.5f, 10f);
            right.AddComponent<BoxCollider>().size = new Vector3(4f, 3f, .4f);
            Physics.SyncTransforms();
            Check(Mathf.Abs(Vector3.Distance(new Vector3(-.65f, 0f, 10f), new Vector3(.65f, 0f, 10f)) - 1.3f) < 1e-4f,
                "doorway is 1.3 m wide");

            actor.transform.position = new Vector3(0f, 0f, 8f);
            Physics.SyncTransforms();
            var soldierTransit = StepBody(actor.transform, new Vector3(0f, 0f, 13f), 3.6f, 3f);
            Check(soldierTransit, "soldier clears the doorway alone");
            StepBody(actor.transform, new Vector3(3.5f, 0f, 15f), 3.6f, 3f);
            Physics.SyncTransforms();
            controller.enabled = false;
            playerObject.transform.position = new Vector3(0f, 0f, 8f);
            controller.enabled = true;
            Physics.SyncTransforms();
            var playerTransit = WalkTo(controller, new Vector3(0f, 0f, 13f), 3f);
            Debug.Log("DOORWAY sequence: soldier=" + actor.transform.position + " player=" + playerObject.transform.position
                + " playerMaxStep=" + playerTransit.MaxStep);
            Check(playerTransit.Arrived, "player clears the doorway after the soldier");
            Check(playerTransit.MaxStep <= WalkSpeed / 60f + PlayerSkin + .01f, "no player jump through the doorway");

            controller.enabled = false;
            playerObject.transform.position = new Vector3(-.2f, 0f, 6.6f);
            controller.enabled = true;
            actor.transform.position = new Vector3(.2f, 0f, 7.4f);
            Physics.SyncTransforms();
            float together = 0f, maxTogetherStep = 0f;
            Vector3 previous = playerObject.transform.position;
            for (int frame = 0; frame < 60 * 5; frame++)
            {
                // Both aim through the gap, then step aside on the far side, as a passing pair does.
                StepBody(actor.transform, actor.transform.position.z < 11.5f
                    ? new Vector3(.2f, 0f, 12f) : new Vector3(2.4f, 0f, 13.5f), 3.6f, 1f / 60f);
                Physics.SyncTransforms();
                Vector3 toward = (playerObject.transform.position.z < 11.5f
                    ? new Vector3(-.2f, 0f, 12f) : new Vector3(-2.4f, 0f, 13.5f)) - playerObject.transform.position;
                toward.y = 0f;
                controller.Move(toward.normalized * WalkSpeed / 60f);
                maxTogetherStep = Mathf.Max(maxTogetherStep, Vector3.Distance(previous, playerObject.transform.position));
                previous = playerObject.transform.position;
                together += 1f / 60f;
                if (actor.transform.position.z >= 12.8f && playerObject.transform.position.z >= 12.8f) break;
            }
            Debug.Log("DOORWAY together: seconds=" + together + " soldier=" + actor.transform.position
                + " player=" + playerObject.transform.position + " playerMaxStep=" + maxTogetherStep);
            Check(actor.transform.position.z >= 12.8f && playerObject.transform.position.z >= 12.8f,
                "player and soldier both leave the 1.3 m doorway when they approach together");
            Check(maxTogetherStep <= WalkSpeed / 60f + PlayerSkin + .01f,
                "a soldier body pressing on the player never produces a jump, was " + maxTogetherStep);

            UnityEngine.Object.DestroyImmediate(left);
            UnityEngine.Object.DestroyImmediate(right);
            objects.Remove(left);
            objects.Remove(right);
            actor.transform.position = new Vector3(0f, 0f, 400f);
            controller.enabled = false;
            playerObject.transform.position = new Vector3(0f, 0f, 420f);
            controller.enabled = true;
            Physics.SyncTransforms();

            // ---- six agents over a three-step stair with body colliders enabled ----
            var sources = new List<NavMeshBuildSource>
            {
                Box(new Vector3(200f, -.1f, 200f), new Vector3(14f, .2f, 10f)),
                Box(new Vector3(200f, .15f, 206f), new Vector3(14f, .2f, 2f)),
                Box(new Vector3(200f, .45f, 208f), new Vector3(14f, .2f, 2f)),
                Box(new Vector3(200f, .75f, 210f), new Vector3(14f, .2f, 2f)),
                Box(new Vector3(200f, .9f, 216f), new Vector3(14f, .2f, 10f)),
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(200f, 0f, 208f), new Vector3(40f, 20f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "stair fixture bakes");
            var mesh = NavMesh.AddNavMeshData(data);
            var squad = new List<NavMeshAgent>();
            try
            {
                Vector3 deploy = new Vector3(200f, 0f, 198f);
                // Distinct arrival slots, so six complete routes are proved rather than one shared one.
                Vector3[] goals = Enumerable.Range(0, 6)
                    .Select(i => new Vector3(200f + (i - 2.5f) * 1.4f, .9f, 218f)).ToArray();
                for (int i = 0; i < 6; i++)
                {
                    var member = Make("StairSoldier" + i);
                    member.transform.position = deploy + new Vector3((i - 2.5f) * .55f, 0f, 0f);
                    var agent = member.AddComponent<NavMeshAgent>();
                    agent.radius = .45f;
                    agent.height = 2.65f;
                    agent.speed = 3.6f;
                    agent.acceleration = 18f;
                    agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
                    Check(agent.Warp(member.transform.position) && agent.isOnNavMesh, "stair soldier " + i + " binds");
                    var capsule = Body(member);
                    Check(capsule != null && capsule.enabled && capsule.attachedRigidbody == null,
                        "stair soldier " + i + " carries an enabled static body capsule");
                    squad.Add(agent);
                }
                Physics.SyncTransforms();
                var paths = new NavMeshPath[6];
                for (int i = 0; i < 6; i++)
                {
                    paths[i] = new NavMeshPath();
                    Check(squad[i].CalculatePath(goals[i], paths[i]) && paths[i].status == NavMeshPathStatus.PathComplete,
                        "stair soldier " + i + " has a complete route over the steps with every body capsule live");
                }
                int arrived = 0;
                var corner = new int[6];
                for (int frame = 0; frame < 60 * 12 && arrived < 6; frame++)
                {
                    arrived = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        var route = paths[i].corners;
                        if (corner[i] >= route.Length) { arrived++; continue; }
                        Vector3 target = route[corner[i]];
                        Vector3 delta = target - squad[i].transform.position;
                        float step = 3.6f / 60f;
                        if (delta.magnitude <= step) { squad[i].Move(delta); corner[i]++; }
                        else squad[i].Move(delta.normalized * step);
                    }
                    Physics.SyncTransforms();
                }
                for (int i = 0; i < 6; i++)
                    Debug.Log("STAIR soldier" + i + " at " + squad[i].transform.position + " onMesh=" + squad[i].isOnNavMesh);
                Check(arrived == 6, "all six soldiers finish the staircase; " + arrived + " arrived");
                for (int i = 0; i < 6; i++)
                {
                    Check(Vector3.Distance(squad[i].transform.position, goals[i]) < 1.5f && squad[i].isOnNavMesh,
                        "stair soldier " + i + " ends on its own upper-floor slot rather than stalled against a squadmate");
                    for (int j = i + 1; j < 6; j++)
                        Check(Vector3.Distance(squad[i].transform.position, squad[j].transform.position) > .5f,
                            "stair soldiers " + i + " and " + j + " keep their own arrival slots");
                }

                // Bodies deliberately overlapped: no rigidbody anywhere, so physics cannot separate them.
                squad[0].transform.position = squad[1].transform.position;
                Physics.SyncTransforms();
                Vector3 held = squad[0].transform.position;
                var overlapped = Physics.OverlapCapsule(held + Vector3.up * .1f, held + Vector3.up * 1.9f, .38f,
                    1 << BodyLayer, QueryTriggerInteraction.Collide);
                Check(overlapped.Length >= 2, "two soldier bodies do overlap in the same spot");
                Check(overlapped.All(c => c.attachedRigidbody == null),
                    "overlapping soldier bodies have no rigidbody, so neither is pushed");
                Check(squad[0].transform.position == held, "an overlap never moves a soldier");
            }
            finally
            {
                foreach (var agent in squad) if (agent != null) agent.enabled = false;
                NavMesh.RemoveNavMeshData(mesh);
            }

            // ---- the body capsule must not shadow the trigger capsule ----
            var roster = new List<GameObject>();
            for (int i = 0; i < 6; i++)
            {
                var member = Make("MaskSoldier" + i);
                member.transform.position = new Vector3((i - 2.5f) * 1.2f, 0f, 306f);
                var trigger = new GameObject("BlacksiteHitCapsule");
                trigger.transform.SetParent(member.transform, false);
                trigger.layer = EnemiesLayer;
                var triggerCapsule = trigger.AddComponent<CapsuleCollider>();
                triggerCapsule.isTrigger = true;
                triggerCapsule.radius = .45f;
                triggerCapsule.height = 2.2f;
                triggerCapsule.center = new Vector3(0f, 1.1f, 0f);
                trigger.AddComponent<FixtureCollision>();
                Body(member);
                roster.Add(member);
            }
            Physics.SyncTransforms();
            var shotgunHits = new RaycastHit[10];
            int shotgunCount = Physics.SphereCastNonAlloc(
                new Ray(new Vector3(0f, 1f, 296f), Vector3.forward), 5f, shotgunHits, 15f, ShotgunMask,
                QueryTriggerInteraction.Collide);
            Debug.Log("SHOTGUN slots used=" + shotgunCount + " of " + shotgunHits.Length);
            Check(shotgunCount == 6, "six soldiers use exactly six of the native shotgun's ten slots, used " + shotgunCount);
            Check(Enumerable.Range(0, shotgunCount).All(i => shotgunHits[i].transform.GetComponent<EnemyAICollisionDetect>() != null),
                "every native shotgun slot is a damage receiver, never a body capsule");

            var shovelHits = Physics.SphereCastAll(new Vector3(0f, 1f, 304f), .8f, Vector3.forward, 1.5f,
                ShovelMask, QueryTriggerInteraction.Collide);
            var reached = shovelHits.FirstOrDefault(h => h.transform.GetComponent<EnemyAICollisionDetect>() != null);
            Debug.Log("SHOVEL hits=" + shovelHits.Length + " reachedTrigger=" + (reached.transform != null));
            Check(reached.transform != null, "a shovel-style sweep still reaches a trigger hit capsule");
            foreach (var shovelHit in shovelHits)
                Check(shovelHit.transform.GetComponent<EnemyAICollisionDetect>() != null
                    || shovelHit.transform.GetComponents<MonoBehaviour>().OfType<IHittable>().Count() == 0,
                    "a body capsule in a shovel sweep has no IHittable, so the native loop skips it");
            Check(Physics.OverlapSphere(new Vector3(0f, 1f, 306f), 8f, WorldMask, QueryTriggerInteraction.Collide).Length == 0,
                "no soldier body is visible to the world mask every Blacksite probe uses");

            // The ship's doorway/ladder probe: same ~0 box with triggers ignored. The body capsule
            // must be recognisable so BlacksiteShipController.Occupied can skip it and keep its
            // pre-change verdict, while a player in the same box still counts as an occupant.
            var isBody = AccessTools.Method(bodyType, "IsBody");
            actor.transform.position = new Vector3(0f, 0f, 500f);
            Call(soldier, "SetBodyCollision", true, "fixture reset");
            controller.enabled = false;
            playerObject.transform.position = new Vector3(.9f, 0f, 500f);
            controller.enabled = true;
            Physics.SyncTransforms();
            var occupants = new Collider[32];
            int occupantCount = Physics.OverlapBoxNonAlloc(new Vector3(.45f, 1.6f, 500f), new Vector3(2f, 1.6f, .65f),
                occupants, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            Check(occupantCount < occupants.Length, "doorway-equivalent probe is not saturated");
            var soldierSeen = Enumerable.Range(0, occupantCount).Select(i => occupants[i])
                .Where(c => c != null && c.GetComponentInParent<EnemyAI>() == soldier).ToList();
            Debug.Log("OCCUPANCY hits=" + occupantCount + " soldierColliders=" + soldierSeen.Count
                + " bodyRecognised=" + soldierSeen.Count(c => (bool)isBody.Invoke(null, new object[] { c })));
            Check(soldierSeen.Count > 0 && soldierSeen.All(c => (bool)isBody.Invoke(null, new object[] { c })),
                "every soldier collider a doorway-equivalent probe can see is the body capsule, so skipping IsBody restores the pre-change verdict");
            var playerSeen = Enumerable.Range(0, occupantCount).Select(i => occupants[i])
                .Where(c => c != null && c.GetComponentInParent<PlayerControllerB>() != null).ToList();
            Check(playerSeen.Count > 0 && playerSeen.All(c => !(bool)isBody.Invoke(null, new object[] { c })),
                "a player CharacterController in the same box is never skipped as a body capsule");

            // ---- lifecycle, on both authorities ----
            Set(soldier, "_initialized", true);
            Call(soldier, "ApplyRigBinding", rig);
            int presentationFailures = 0;
            void Present()
            {
                for (int frame = 0; frame < 5; frame++)
                {
                    // A headless actor has no hosted weapon, carry job or rope; a boundary here is
                    // reported, never swallowed into a pass.
                    try { Call(soldier, "UpdateEquipmentPresentation"); }
                    catch (Exception e) { presentationFailures++; Debug.Log("UNRESOLVED presentation frame: " + (e.InnerException ?? e).Message); return; }
                }
            }
            foreach (bool authority in new[] { true, false })
            {
                server = authority;
                string peer = authority ? "host" : "client";
                Call(soldier, "SetBodyCollision", true, "fixture reset");
                Check(body.enabled, peer + ": a living unboarded soldier has body presence");
                Present();
                Check(body.enabled, peer + ": presentation frames leave body presence alone");

                Call(soldier, "BeginMonsterCapture");
                Check(!body.enabled, peer + ": a captured soldier has no body presence");
                Present();
                Check(!body.enabled, peer + ": capture survives presentation frames");
                Call(soldier, "EndMonsterCapture");
                Check(body.enabled, peer + ": a released soldier gets its body back");

                Call(soldier, "ApplyBoardedVisualState", true);
                Check(!body.enabled, peer + ": a boarded soldier has no body presence");
                Present();
                Check(!body.enabled, peer + ": boarding survives presentation frames");
                Call(soldier, "ApplyBoardedVisualState", false);
                Check(body.enabled, peer + ": un-boarding restores body presence for a living actor");

                Call(soldier, "HideConsumedSoldier");
                Check(!body.enabled, peer + ": a consumed soldier has no body presence");
                Call(soldier, "ApplyBoardedVisualState", true);
                Call(soldier, "ApplyBoardedVisualState", false);
                Check(!body.enabled, peer + ": un-boarding never resurrects a consumed body");
                Set(soldier, "_monsterConsumed", false);
                Call(soldier, "SetBodyCollision", true, "fixture reset");
                Check(body.enabled, peer + ": consumption is the only thing that kept it off");

                soldier.isEnemyDead = true;
                Set(soldier, "_deadStateApplied", false);
                Call(soldier, "HandleDeadState");
                Check(!body.enabled, peer + ": a dead soldier has no body presence");
                Call(soldier, "ApplyBoardedVisualState", true);
                Call(soldier, "ApplyBoardedVisualState", false);
                Check(!body.enabled, peer + ": un-boarding never resurrects a dead body");
                soldier.isEnemyDead = false;
                Set(soldier, "_deadStateApplied", false);
                Call(soldier, "SetBodyCollision", true, "fixture reset");
                Check(body.enabled, peer + ": a revived fixture actor gets its body back");
            }
            server = true;
            Debug.Log("PRESENTATION boundary frames skipped=" + presentationFailures);
            RunCongregants(assembly, harmony, objects);

            Debug.Log("PASS body separation: shipped collision matrix applied; players stop " + solid.Gap.ToString("0.00")
                + " m short of a soldier torso where the trigger-only setup walked through; six agents clear a staircase; "
                + "trigger capsule still reachable; lifecycle consistent on host and client.");
        }
        finally
        {
            server = true;
            harmony.UnpatchSelf();
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            for (int i = 0; i < 32; i++)
                for (int j = i; j < 32; j++)
                    Physics.IgnoreLayerCollision(i, j, savedIgnores[i, j]);
        }
    }

    // #845 H: the same shipped matrix and real CharacterController.Move as the soldier rows.
    // Debug's unweaved RPC bodies exercise receipt, not connected NGO delivery. Only vanilla
    // death/animation scene setup is skipped; CongregantAI owns every state transition below.
    private static void RunCongregants(Assembly assembly, Harmony harmony, List<GameObject> objects)
    {
        const string ns = "Y4NGZCompany.Escalations.Congregation.";
        Type actorType = assembly.GetType(ns + "CongregantAI", true);
        Type roleType = assembly.GetType(ns + "CultistRole", true);
        Type phaseType = assembly.GetType(ns + "CultistRitualPhase", true);
        Type collisionType = assembly.GetType(ns + "CongregantCollision", true);
        int executionPhase = Convert.ToInt32(Enum.Parse(phaseType, "Phase4Demon"));
        int livingPhase = Convert.ToInt32(Enum.Parse(phaseType, "Phase1Idle"));
        harmony.Patch(AccessTools.Method(actorType, "IsServerAuthority"),
            prefix: new HarmonyMethod(typeof(BlacksiteBodySeparationChecks), nameof(Server)));
        foreach (string method in new[] { "KillEnemy", "SwitchToBehaviourStateOnLocalClient" })
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), method),
                prefix: new HarmonyMethod(typeof(BlacksiteBodySeparationChecks), nameof(SkipVanillaPresentation)));
        foreach (string tag in new[] { "Enemy", "DoNotSet" })
            if (!InternalEditorUtility.tags.Contains(tag)) InternalEditorUtility.AddTag(tag);

        var player = new GameObject("CongregantBodyPlayer");
        objects.Add(player);
        player.layer = PlayerLayer;
        var controller = player.AddComponent<CharacterController>();
        controller.radius = PlayerRadius;
        controller.height = PlayerHeight;
        controller.center = new Vector3(0f, PlayerCenterY, 0f);
        controller.skinWidth = PlayerSkin;
        controller.stepOffset = .4f;
        controller.slopeLimit = 45f;

        Array roles = Enum.GetValues(roleType);
        string[] transitions = { "host-death", "client-death", "host-execution", "phase-only", "late-dead", "late-execution" };
        for (int i = 0; i < transitions.Length; i++)
        {
            object role = roles.GetValue(i % roles.Length);
            bool prepared = i % 2 == 0;
            string transition = transitions[i];
            string row = "#845 H " + role + "/" + (prepared ? "prefab" : "fallback") + "/" + transition;
            var root = new GameObject(row);
            objects.Add(root);
            root.transform.position = new Vector3(0f, 0f, 604f);
            root.layer = EnemiesLayer;
            // Reproduce the old root receiver; production must remove it before this call returns.
            root.AddComponent<CapsuleCollider>().isTrigger = true;
            root.AddComponent<FixtureCollision>();
            var hitHost = new GameObject("CultistCollision");
            hitHost.transform.SetParent(root.transform, false);
            hitHost.AddComponent<FixtureCollision>();
            var scanHost = new GameObject("ScanNode");
            scanHost.transform.SetParent(root.transform, false);
            scanHost.AddComponent<FixtureScanNode>();
            var actor = (EnemyAI)root.AddComponent(actorType);
            actor.enabled = false;
            Set(actor, "_role", role);
            Call(actor, "EnsureBehaviourStates");
            if (prepared)
                AccessTools.Method(collisionType, "Ensure").Invoke(null, new object[] { actor });
            Call(actor, "EnsureRuntimeComponents");
            Call(actor, "EnsureRuntimeComponents");

            var body = root.transform.Find("CongregantBodyCollider").GetComponent<CapsuleCollider>();
            var hit = hitHost.GetComponent<CapsuleCollider>();
            Check(root.GetComponent<CapsuleCollider>() == null && root.GetComponent<EnemyAICollisionDetect>() == null,
                row + ": duplicate root receiver is removed immediately");
            Check(body.enabled && !body.isTrigger && body.direction == 1 && body.gameObject.layer == BodyLayer
                && body.CompareTag("Untagged") && body.transform.parent == root.transform,
                row + ": a living actor has a root-child solid player blocker");
            Check(body.attachedRigidbody != null && body.attachedRigidbody.isKinematic && !body.attachedRigidbody.useGravity,
                row + ": navigation remains the moving body's only motion authority");
            Check(body.GetComponent<EnemyAICollisionDetect>() == null && !body.GetComponents<MonoBehaviour>().OfType<IHittable>().Any(),
                row + ": physical presence cannot receive duplicate weapon hits");
            var receivers = root.GetComponentsInChildren<EnemyAICollisionDetect>(true);
            Check(receivers.Length == 1 && receivers[0].gameObject == hitHost && receivers[0].mainScript == actor
                && hit.isTrigger && hitHost.layer == EnemiesLayer && hitHost.CompareTag("Enemy")
                && hit.attachedRigidbody.isKinematic && !hit.attachedRigidbody.useGravity,
                row + ": CultistCollision is the sole enemy hit receiver");
            Physics.SyncTransforms();
            var shots = new RaycastHit[10];
            int count = Physics.SphereCastNonAlloc(new Ray(new Vector3(0f, 1f, 600f), Vector3.forward),
                .1f, shots, 8f, ShotgunMask, QueryTriggerInteraction.Collide);
            Check(count == 1 && shots[0].collider == hit,
                row + ": a native enemy sweep consumes exactly one damage slot");
            var alive = WalkInto(controller, root.transform.position, new Vector3(0f, 0f, 600f),
                Vector3.forward, 2f, null);
            Check(!alive.Crossed && alive.Gap >= PlayerRadius + body.radius - PlayerSkin - .02f,
                row + ": living body stops CharacterController movement");

            server = transition.StartsWith("host-", StringComparison.Ordinal);
            switch (transition)
            {
                case "host-death": Call(actor, "KillBySeraphimServer"); break;
                case "client-death": actor.KillEnemy(); break;
                case "host-execution": Call(actor, "BeginSeraphimExecutionServer"); break;
                case "phase-only": Call(actor, "SyncPhaseClientRpc", executionPhase, false, 0UL, 0); break;
                default:
                    Call(actor, "SyncStateClientRpc", Convert.ToInt32(role),
                        transition == "late-dead" ? livingPhase : executionPhase,
                        root.transform.position, root.transform.position, 0, false, 0UL, transition == "late-dead", false, 0);
                    break;
            }
            Check(!body.enabled, row + ": transition disables physical presence immediately");
            Call(actor, "EnsureRuntimeComponents");
            Call(actor, "EnsureRuntimeComponents");
            Check(!body.enabled, row + ": repeated component setup cannot restore a dead/executing blocker");
            var absent = WalkInto(controller, root.transform.position, new Vector3(0f, 0f, 600f),
                Vector3.forward, 2f, null);
            Check(absent.Crossed, row + ": dead/executing actor no longer blocks CharacterController movement");
            Debug.Log("PASS " + row + " livingGap=" + alive.Gap.ToString("0.000") + " absentCrossed=" + absent.Crossed);
            UnityEngine.Object.DestroyImmediate(root);
        }
        server = true;
        Debug.Log("PASS congregant body: six lifecycle scenarios across three roles and prefab/fallback setup; real player movement and one damage slot.");
    }

    private static NavMeshBuildSource Box(Vector3 center, Vector3 size)
        => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
            size = size,
            area = 0,
        };

    private struct Walk
    {
        internal float Gap;
        internal bool Crossed;
        internal bool Arrived;
        internal float Travelled;
        internal float MaxStep;
    }

    // PlayerControllerB.Update's enemy push: OverlapSphereNonAlloc(pos, 1.25, four slots, 1<<Enemies),
    // an EnemyAICollisionDetect with a living mainScript inside pushPlayerDistance, then
    // Normalize((player - collider) * 100) * pushPlayerForce added to the movement.
    private static readonly Collider[] NearbyEnemies = new Collider[4];
    private static Vector3 NativePush(CharacterController controller)
    {
        Vector3 push = Vector3.zero;
        int count = Physics.OverlapSphereNonAlloc(controller.transform.position, 1.25f, NearbyEnemies, ShotgunMask);
        for (int i = 0; i < count; i++)
        {
            var detect = NearbyEnemies[i].gameObject.GetComponent<EnemyAICollisionDetect>();
            if (detect == null || detect.mainScript == null || detect.mainScript.isEnemyDead
                || detect.mainScript.enemyType == null) continue;
            if (Vector3.Distance(controller.transform.position, NearbyEnemies[i].transform.position)
                >= detect.mainScript.enemyType.pushPlayerDistance) continue;
            push += Vector3.Normalize((controller.transform.position - NearbyEnemies[i].transform.position) * 100f)
                * detect.mainScript.enemyType.pushPlayerForce;
        }
        return push;
    }

    private static Walk WalkInto(CharacterController controller, Vector3 target, Vector3 start, Vector3 direction,
        float seconds, Func<CharacterController, Vector3> extra)
    {
        controller.enabled = false;
        controller.transform.position = start;
        controller.enabled = true;
        Physics.SyncTransforms();
        var result = new Walk();
        Vector3 previous = controller.transform.position;
        int frames = Mathf.RoundToInt(seconds * 60f);
        for (int frame = 0; frame < frames; frame++)
        {
            Vector3 velocity = direction * WalkSpeed;
            if (extra != null) velocity += extra(controller);
            controller.Move(velocity / 60f);
            result.MaxStep = Mathf.Max(result.MaxStep, Vector3.Distance(previous, controller.transform.position));
            previous = controller.transform.position;
        }
        Vector3 end = controller.transform.position;
        result.Travelled = Vector3.Distance(start, end);
        Vector3 flatEnd = new Vector3(end.x, 0f, end.z);
        Vector3 flatTarget = new Vector3(target.x, 0f, target.z);
        result.Gap = Vector3.Distance(flatEnd, flatTarget);
        result.Crossed = Vector3.Dot(flatEnd - flatTarget, direction) > 0f;
        return result;
    }

    private static Walk WalkTo(CharacterController controller, Vector3 target, float seconds)
    {
        var result = new Walk();
        Vector3 previous = controller.transform.position;
        int frames = Mathf.RoundToInt(seconds * 60f);
        for (int frame = 0; frame < frames; frame++)
        {
            Vector3 delta = target - controller.transform.position;
            delta.y = 0f;
            if (delta.magnitude < .15f) { result.Arrived = true; break; }
            controller.Move(delta.normalized * WalkSpeed / 60f);
            result.MaxStep = Mathf.Max(result.MaxStep, Vector3.Distance(previous, controller.transform.position));
            previous = controller.transform.position;
        }
        result.Arrived |= Vector3.Distance(
            new Vector3(controller.transform.position.x, 0f, controller.transform.position.z),
            new Vector3(target.x, 0f, target.z)) < .35f;
        return result;
    }

    // Hand-driven soldier motion, as the ship passage and cabin thresholds move a body at runtime.
    private static bool StepBody(Transform body, Vector3 target, float speed, float seconds)
    {
        int frames = Mathf.Max(1, Mathf.RoundToInt(seconds * 60f));
        for (int frame = 0; frame < frames; frame++)
        {
            Vector3 flat = new Vector3(target.x, body.position.y, target.z);
            body.position = Vector3.MoveTowards(body.position, flat, speed / 60f);
            if (Vector3.Distance(body.position, flat) < .05f) return true;
        }
        return Vector3.Distance(new Vector3(body.position.x, 0f, body.position.z), new Vector3(target.x, 0f, target.z)) < .2f;
    }
}
