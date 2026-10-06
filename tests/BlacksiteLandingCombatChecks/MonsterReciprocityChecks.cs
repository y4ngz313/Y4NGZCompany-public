using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// Execute built Company methods against installed native BlobAI/CrawlerAI bodies and real physics.
// Boundaries: unspawned fixture subclasses, network/round startup, player perception input, and
// final health/RPC delivery. Acquisition, contact eligibility, the bite clocks and shape stay compiled.
public static class BlacksiteMonsterReciprocityChecks
{
    private static bool server = true;
    private static int hits, forceTotal;
    private static EnemyAI victim;
    private static int requests;
    private static object requested;
    private static PlayerControllerB seen;
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Sight(ref PlayerControllerB __result) { __result = seen; return false; }
    private static bool State(EnemyAI __instance, int stateIndex) { __instance.currentBehaviourStateIndex = stateIndex; return false; }
    private static bool Hit(EnemyAI __instance, int force) { victim = __instance; hits++; forceTotal += force; return false; }
    private static bool CaptureRequest(object[] __args) { requests++; requested = __args[0]; return false; }
    private static object Get(object o, string f) => AccessTools.Field(o.GetType(), f).GetValue(o);
    private static void Set(object o, string f, object value) => AccessTools.Field(o.GetType(), f).SetValue(o, value);
    private static object Call(Type t, string name, params object[] args) => AccessTools.Method(t, name).Invoke(null, args);
    private static void Check(bool value, string why) { if (!value) throw new Exception(why); }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".monsters");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var bridge = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var footprint = assembly.GetType(ns + "BlacksiteHazardFootprint", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var threatRegistry = assembly.GetType(ns + "BlacksiteThreatAdapterRegistry", true);
        var eventType = bridge.GetNestedType("Event", BindingFlags.NonPublic);
        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance; var oldNetwork = GameNetworkManager.Instance;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix) => harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMonsterReciprocityChecks), prefix));
        void Event(EnemyAI enemy, EnemyAI soldier, string action) => Call(bridge, "ApplyEvent", enemy, soldier, Enum.Parse(eventType, action));
        void ExpireContacts()
        {
            var gate = AccessTools.Field(bridge, "SlimeHits").GetValue(null);
            var times = (IDictionary)Get(gate, "_next");
            var keys = new List<object>(); foreach (var key in times.Keys) keys.Add(key);
            foreach (var key in keys) times[key] = Time.time - 1f;
        }
        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                { var method = AccessTools.Method(type, name); if (method != null) Patch(method, nameof(Skip)); }
            Patch(AccessTools.Method(bridge, "SlimeAuthority"), nameof(Server));
            Patch(AccessTools.Method(bridge, "Authority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "HitEnemy"), nameof(Hit));
            // The slime's touch and the crawler's bite reach the member's own combat entry through ApplyVanillaMonsterDamage,
            // and its lease the member's acquire warning; both entries are boundaries (AlertPropagation
            // owns the second), the conversion and the health call are not.
            Patch(AccessTools.Method(soldierType, "NotifyAttackedByEnemy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "NoteAdapterAcquireServer"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "PlayerIsTargetable"), nameof(True));
            Patch(AccessTools.Method(typeof(EnemyAI), "CheckLineOfSightForPlayer"), nameof(Sight));
            Patch(AccessTools.Method(typeof(EnemyAI), "SetDestinationToPosition"), nameof(True));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            Patch(AccessTools.Method(typeof(PlayerControllerB), "HasLineOfSightToPosition"), nameof(False));
            foreach (string name in new[] { "BlacksiteVanillaStrategyPatches", "BlacksiteVanillaHitClockPatches", "BlacksiteSlimeRayPatch" })
                harmony.CreateClassProcessor(assembly.GetType(ns + name, true)).Patch();
            var round = Make("MonsterFixtureRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.livingPlayers = 1; round.collidersAndRoomMaskAndDefault = 1 << 11;
            var network = Make("MonsterFixtureNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var player = Make("NativePlayerCandidate").AddComponent<FixturePlayer>();
            player.isPlayerControlled = true; network.localPlayerController = player;
            var a = (EnemyAI)Make("SlimeAndCrawlerVictimA").AddComponent(soldierType);
            var b = (EnemyAI)Make("SlimeAndCrawlerVictimB").AddComponent(soldierType);
            a.transform.position = new Vector3(300, 0, 301); b.transform.position = new Vector3(304, 0, 301);
            // Configured members, as every soldier in the world is (#1283 S7a); the lease reads Living.
            foreach (var member in new[] { a, b })
            {
                var spawn = Get(member, "_spawnState"); var spawnState = AccessTools.Property(spawn.GetType(), "Value").GetValue(spawn);
                Set(spawnState, "IsConfigured", true); Set(spawn, "m_InternalValue", spawnState);
            }
            foreach (var actor in new[] { a, b })
                for (int i = 0; i < 2; i++)
                {
                    var body = Make("DuplicateBodyCollider"); body.layer = 19; body.transform.SetParent(actor.transform);
                    body.transform.localPosition = Vector3.up * (.35f + .4f * i);
                    body.AddComponent<BoxCollider>().size = new Vector3(.5f, .6f, .5f);
                }
            var blob = Make("NativeSlime").AddComponent<FixtureBlob>();
            blob.transform.position = new Vector3(300, .15f, 300); blob.serverPosition = blob.transform.position;
            blob.ventAnimationFinished = true; blob.stunNormalizedTimer = -1f;
            blob.centerPoint = blob.transform;
            var bone = Make("SlimeBone").AddComponent<Rigidbody>(); bone.isKinematic = true;
            bone.position = blob.transform.position + Vector3.forward * 5f;
            blob.SlimeBones = new[] { bone }; blob.SlimeRaycastTargets = new[] { bone.transform };
            var ray = new Ray(blob.serverPosition, Vector3.forward); Set(blob, "slimeRay", ray);
            var nativeRay = AccessTools.Method(typeof(BlobAI), "RaycastCollisionWithPlayers");
            void Sample() { Physics.SyncTransforms(); nativeRay.Invoke(blob, new object[] { 5f }); }
            Call(bridge, "Reset"); hits = 0; forceTotal = 0; Set(a, "_monsterDamageRemainder", 0);
            Check((bool)Call(threatRegistry, "WeaponsExcludedFor", blob), "Hygrodere is excluded from rifle and grenade eligibility");
            Sample(); Sample(); Check(hits == 1 && forceTotal == 1, "native slime rays deduplicate repeated body colliders and same-frame contacts");
            ExpireContacts(); Sample(); ExpireContacts(); Sample();
            // #1293 R5: a touch is 35 raw through ApplyVanillaMonsterDamage, so the carry is the member's one
            // monster-damage remainder: 105 raw is four units and 5 raw left over.
            Check(hits == 3 && forceTotal == 4 && (int)Get(a, "_monsterDamageRemainder") == 5,
                "three native 35-damage contacts consume four soldier health units through the one monster damage path, without "
                + $"per-hit rounding inflation: force={forceTotal}, remainder={Get(a, "_monsterDamageRemainder")}");
            ExpireContacts(); Set(blob, "tamedTimer", 2f); Set(blob, "angeredTimer", 0f); Sample();
            Check(hits == 3 && !(bool)Call(footprint, "Near", blob, a.transform.position, 2.5f), "safely tamed slime neither damages nor triggers avoidance");
            Set(blob, "angeredTimer", 2f); Sample(); Check(hits == 4, "angered slime remains dangerous despite tame timer");
            ExpireContacts(); server = false; Sample(); Check(hits == 4, "clients cannot apply slime damage"); server = true;
            blob.stunNormalizedTimer = 0f; Sample(); Check(hits == 4, "native stun boundary prevents slime damage"); blob.stunNormalizedTimer = -1f;
            a.transform.position = new Vector3(300, 0, 303);
            var wall = Make("SlimeOccludingWall"); wall.layer = 11; wall.transform.position = new Vector3(300, 1, 302);
            wall.AddComponent<BoxCollider>().size = new Vector3(5, 4, .2f); Sample();
            Check(hits == 4, "slime footprint cannot extend contact damage through a wall");
            wall.SetActive(false); a.transform.position += Vector3.up * 4; Sample(); Check(hits == 4, "slime cannot damage a soldier on another floor");
            a.transform.position = new Vector3(300, 0, 301); a.enabled = false; Sample(); Check(hits == 4, "disabled victim cannot take hazard damage"); a.enabled = true;
            a.isEnemyDead = true; Sample(); Check(hits == 4, "dead victim cannot take hazard damage"); a.isEnemyDead = false;
            Call(bridge, "Reset"); Sample(); Check(hits == 5, "round reset clears the hazard cooldown");
            Check((bool)Call(footprint, "Near", blob, a.transform.position, 2.5f), "nearby visible indoor slime exposes avoidance candidate");
            var navData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(300, -.1f, 300), Quaternion.identity, Vector3.one),
                    size = new Vector3(20, .2f, 20), area = 0 }
            }, new Bounds(new Vector3(300, 0, 300), new Vector3(24, 10, 24)), Vector3.zero, Quaternion.identity);
            Check(navData != null, "indoor hazard navigation fixture must bake");
            var navInstance = NavMesh.AddNavMeshData(navData);
            var escapeAgent = a.gameObject.AddComponent<NavMeshAgent>();
            var navigator = AccessTools.Property(soldierType, "Navigator").GetValue(a);
            AccessTools.Method(navigator.GetType(), "Bind").Invoke(navigator, new object[] { escapeAgent });
            try
            {
                Check(escapeAgent.Warp(a.transform.position) && escapeAgent.isOnNavMesh, "hazard victim starts on actual navigation");
                {
                    // #1305 H (C3): a slime is a disc in the squad's table, not a contact the member holds
                    // on. The perception pass's read (ObserveHazardRowsServer) sends a member standing in a
                    // live disc out of it through its own motion owner's Request (captured, not walked:
                    // HazardFootprintChecks walks it); a tamed slime is no disc and raises nothing.
                    var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
                    var world = Activator.CreateInstance(worldType, true);
                    var live = AccessTools.Method(worldType, "Live");
                    object hazardClass = Enum.Parse(assembly.GetType(ns + "BlacksiteWorldClass", true), "Hazard");
                    var read = AccessTools.Method(soldierType, "ObserveHazardRowsServer");
                    var motion = AccessTools.Property(navigator.GetType(), "Motion").GetValue(navigator);
                    var request = AccessTools.Method(motion.GetType(), "Request");
                    harmony.Patch(request, prefix: new HarmonyMethod(typeof(BlacksiteMonsterReciprocityChecks), nameof(CaptureRequest)));
                    void Pass()
                    {
                        live.Invoke(world, new object[] { 9301UL, blob, hazardClass, blob.serverPosition, false, Time.time });
                        read.Invoke(a, new object[] { world, Time.time });
                    }
                    try
                    {
                        requests = 0; requested = null;
                        Set(blob, "tamedTimer", 2f); Set(blob, "angeredTimer", 0f);
                        Pass();
                        Check(requests == 0, "core collision with tamed slime does not create an escape job");
                        Set(blob, "angeredTimer", 2f);
                        Pass();
                        Vector3 escape = requested != null ? (Vector3)AccessTools.Field(requested.GetType(), "Position").GetValue(requested) : a.transform.position;
                        string issuer = requested != null ? (string)AccessTools.Field(requested.GetType(), "Issuer").GetValue(requested) : null;
                        Check(requests == 1 && issuer == "order:HazardEscape" && Vector3.Distance(escape, a.transform.position) > 1f
                            && !(bool)Call(footprint, "Near", blob, escape, .75f),
                            $"indoor slime: the member standing in it asks its own motion owner for a reachable goal outside the footprint: "
                            + $"requests={requests}, issuer={issuer ?? "none"}, escape={escape}");
                        Set(blob, "angeredTimer", 0f);
                        Pass();
                        Check(requests == 1, "a slime tamed during the escape raises nothing more: there is no hold to release");
                    }
                    finally { harmony.Unpatch(request, HarmonyPatchType.Prefix, harmony.Id); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(escapeAgent); Set(navigator, "_agent", null); navInstance.Remove(); UnityEngine.Object.DestroyImmediate(navData); }
            blob.gameObject.SetActive(false);
            Debug.Log("PASS built slime contact on native ray method: weapon exclusion; shape/wall/floor gates; duplicate overlap and 0.25s cadence; native 35-damage conversion through ApplyVanillaMonsterDamage's remainder; tame/anger/stun/client/death/disable/reset.");

            // #947 S12 U1: the Giant Sapsucker collision path, GiantKiwiAI.cs:3289-3303. A non-Tiny
            // soldier takes the native HitEnemy(4) on the bird's own 0.15 s enemy-hit window. Nothing
            // in the mod intercepts it and nothing should; this row exists so a later kiwi change
            // cannot silently move reciprocal damage off the native path.
            var enemyAwake = AccessTools.Method(typeof(EnemyAI), "Awake");
            Patch(enemyAwake, nameof(Skip));
            var kiwi = Make("NativeKiwi").AddComponent<FixtureKiwi>();
            harmony.Unpatch(enemyAwake, HarmonyPatchType.Prefix, harmony.Id);
            kiwi.transform.position = new Vector3(300, 0, 302);
            var soldierType2 = ScriptableObject.CreateInstance<EnemyType>(); soldierType2.EnemySize = EnemySize.Medium;
            a.enemyType = soldierType2; a.isEnemyDead = false;
            var contact = a.GetComponentInChildren<Collider>();
            hits = 0; forceTotal = 0; victim = null;
            Set(kiwi, "attacking", true); Set(kiwi, "timeSinceHittingGround", 0f); Set(kiwi, "timeSinceHittingEnemy", -1f);
            kiwi.OnCollideWithEnemy(contact, a);
            Check(hits == 1 && forceTotal == 4 && ReferenceEquals(victim, a), "native sapsucker slam hits a non-Tiny soldier once for four");
            kiwi.OnCollideWithEnemy(contact, a);
            Check(hits == 1, "the native 0.15s enemy-hit window suppresses the duplicate sapsucker collision");
            Set(kiwi, "attacking", false); Set(kiwi, "timeSinceHittingEnemy", -1f);
            kiwi.OnCollideWithEnemy(contact, a);
            Check(hits == 1, "a sapsucker that is not attacking cannot damage a soldier by contact");
            Set(kiwi, "attacking", true); Set(kiwi, "timeSinceHittingGround", 1f);
            kiwi.OnCollideWithEnemy(contact, a);
            Check(hits == 1, "a sapsucker off the ground cannot damage a soldier by contact");
            Set(kiwi, "timeSinceHittingGround", 0f); a.isEnemyDead = true;
            kiwi.OnCollideWithEnemy(contact, a);
            Check(hits == 1, "a soldier corpse takes no further native sapsucker contact damage");
            a.isEnemyDead = false; a.enemyType = null; kiwi.gameObject.SetActive(false);
            hits = 0; forceTotal = 0; victim = null;

            // #1293 R5: the Thumper is the lease's since its registry adapter folded into it - a contact row
            // (Contact, its NextHit hold, Event.CrawlerHit) behind the installed strategy gate.
            foreach (var member in new[] { a, b }) Call(bridge, "Register", member);
            var pursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
            var holds = (IDictionary)AccessTools.Field(bridge, "NextHit").GetValue(null);
            var crawler = Make("NativeCrawler").AddComponent<FixtureCrawler>();
            crawler.transform.position = new Vector3(300, 0, 300); crawler.agent = crawler.gameObject.AddComponent<NavMeshAgent>();
            crawler.creatureAnimator = crawler.gameObject.AddComponent<Animator>(); crawler.searchForPlayers = new AISearchRoutine();
            crawler.ventAnimationFinished = true; crawler.stunNormalizedTimer = -1f; crawler.currentBehaviourStateIndex = 1;
            Set(crawler, "nearPlayerColliders", new Collider[4]); Set(crawler, "timeSinceHittingPlayer", 1f);
            b.transform.position = new Vector3(301, 0, 301); player.transform.position = new Vector3(300, 0, 299);
            // A native player half a metre from the crawler's eye with a clear line: the lease's BetterPlayer.
            var camera = Make("NativePlayerCamera").AddComponent<Camera>(); camera.enabled = false;
            camera.transform.position = new Vector3(300, 1, 299.5f); player.gameplayCamera = camera; player.isInsideFactory = true;
            round.allPlayerScripts = new PlayerControllerB[] { player };
            seen = null; hits = 0; forceTotal = 0; victim = null; Physics.SyncTransforms();
            void Bite(EnemyAI member) => Call(bridge, "Contact", crawler, member);
            Bite(a);
            Check(hits == 0 && !holds.Contains(crawler) && !pursuits.Contains(crawler),
                "native player priority refuses a crawler contact before it bites, arms its hold or takes a lease");
            player.isPlayerControlled = false;
            a.isOutside = true; Bite(a); Check(hits == 0, "separate combat worlds refuse the crawler contact"); a.isOutside = false;
            wall.transform.position = new Vector3(300, 1, 300.5f); wall.SetActive(true); Physics.SyncTransforms();
            Bite(a); Check(hits == 0, "an occluded contact cannot bite");
            wall.SetActive(false); Physics.SyncTransforms();
            Bite(a);
            Check(hits == 1 && forceTotal == 2 && ReferenceEquals(victim, a) && (float)Get(crawler, "timeSinceHittingPlayer") == 0f,
                $"a valid crawler contact bites once through ApplyVanillaMonsterDamage (50 raw = force 2) and restarts the native bite clock: hits={hits}, force={forceTotal}");
            Bite(a); Bite(b); Check(hits == 1, "the crawler's own 0.77 s hold refuses a second bite on anyone");
            Call(bridge, "Acquire", crawler, b); Call(bridge, "Release", crawler); crawler.currentBehaviourStateIndex = 1;
            Set(crawler, "timeSinceHittingPlayer", 1f); Bite(a);
            Check(hits == 1 && holds.Contains(crawler), "release and reacquisition cannot erase the bite hold");
            holds.Remove(crawler); Set(crawler, "timeSinceHittingPlayer", .3f); Bite(a);
            Check(hits == 1, "the native 0.65 s bite clock gates the contact");
            Set(crawler, "timeSinceHittingPlayer", 1f); crawler.stunNormalizedTimer = 0f; Bite(a);
            Check(hits == 1, "a stunned crawler cannot bite"); crawler.stunNormalizedTimer = -1f;
            Bite(b); Check(hits == 2 && ReferenceEquals(victim, b), "once its clocks allow, the crawler bites the member it touches");

            Set(crawler, "hasEnteredChaseMode", false); crawler.agent.stoppingDistance = 0f;
            Call(bridge, "Acquire", crawler, b);
            Check(pursuits.Contains(crawler) && (bool)Get(crawler, "hasEnteredChaseMode") && Mathf.Approximately(crawler.agent.stoppingDistance, .5f),
                "the lease's first acquire opens the crawler's own chase housekeeping");
            crawler.searchForPlayers.inProgress = true; crawler.movingTowardsTargetPlayer = false; crawler.DoAIInterval();
            Check(!crawler.movingTowardsTargetPlayer, "the installed interval gate keeps player-only movement off during the lease");
            crawler.stunNormalizedTimer = 0f; crawler.Update();
            Check(crawler.agent.speed <= .11f && (bool)Get(crawler, "hasEnteredChaseMode"), "native Update retains stun speed housekeeping while the lease owns the chase");
            crawler.stunNormalizedTimer = -1f;
            Call(bridge, "Release", crawler);
            Check(!crawler.moveTowardsDestination && !crawler.movingTowardsTargetPlayer && crawler.currentBehaviourStateIndex == 0,
                "a released crawler with no player to hand it to stops walking to the member and leaves its chase state");
            crawler.Update();
            Check(!(bool)Get(crawler, "hasEnteredChaseMode"), "native strategy executes normally after the lease is released");

            crawler.currentBehaviourStateIndex = 1; Call(bridge, "Acquire", crawler, a);
            Set(crawler, "timeSinceHittingPlayer", 1f); a.isEnemyDead = true;
            Call(bridge, "NotifySoldierUnavailable", a);
            Check(pursuits.Contains(crawler) && ReferenceEquals(Get(pursuits[crawler], "Soldier"), b) && (float)Get(crawler, "timeSinceHittingPlayer") == 0f,
                "a member's death hands the crawler to the teammate it sees, with a fresh bite clock for the new victim");
            a.isEnemyDead = false;

            pursuits.Remove(crawler);
            Event(crawler, a, "Acquire"); Event(crawler, b, "Acquire");
            Check(ReferenceEquals(Get(pursuits[crawler], "Soldier"), b), "a replicated handoff re-points the client's lease without a release in between");
            Event(crawler, a, "Release");
            Check((bool)Call(bridge, "OwnsStrategy", crawler), "an old victim's release cannot clear a newer replicated handoff");
            crawler.enabled = false;
            Check(!(bool)Call(bridge, "OwnsStrategy", crawler), "a disabled crawler releases its lease"); crawler.enabled = true;
            Event(crawler, b, "Acquire"); Call(bridge, "Reset");
            Check(!(bool)Call(bridge, "OwnsStrategy", crawler), "round reset releases the lease");
            Debug.Log("PASS built crawler lease + installed native Update/DoAIInterval: player priority, world and wall gates; one bite through ApplyVanillaMonsterDamage on the native bite clock and its own hold across release; stun refusal; death handoff with a fresh bite clock; replicated lease and native motor preservation.");
        }
        finally
        {
            Call(bridge, "Reset");
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            harmony.UnpatchSelf();
        }
    }
}
