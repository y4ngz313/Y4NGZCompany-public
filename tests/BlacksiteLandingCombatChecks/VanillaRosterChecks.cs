using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

// Built production actor adapters plus installed native Harmony bodies and real physics/NavMesh.
// Network startup/delivery and health receipt are boundaries. No target, vision, capture, damage
// conversion, lease, animation-event or cleanup decisions are replaced.
public static class BlacksiteVanillaRosterChecks
{
    private static bool server = true;
    private static int hitCount, hitForce;
    private static EnemyAI lastVictim;
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Hit(EnemyAI __instance, int force) { hitCount++; hitForce += force; lastVictim = __instance; return false; }
    private static bool State(EnemyAI __instance, int stateIndex) { __instance.currentBehaviourStateIndex = stateIndex; return false; }
    private static object Get(object o, string name) => AccessTools.Field(o.GetType(), name).GetValue(o);
    private static void Set(object o, string name, object value) => AccessTools.Field(o.GetType(), name).SetValue(o, value);
    private static object Call(Type t, string name, params object[] args) => AccessTools.Method(t, name).Invoke(null, args);
    private static object Invoke(object o, string name, params object[] args) => AccessTools.Method(o.GetType(), name).Invoke(o, args);
    private static void Check(bool value, string reason) { if (!value) throw new Exception(reason); }
    private static object Prop(object o, string name) => AccessTools.Property(o.GetType(), name).GetValue(o);
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }
    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".vanillaRoster");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var bridge = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var eventType = bridge.GetNestedType("Event", BindingFlags.NonPublic);
        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance; var oldNetwork = GameNetworkManager.Instance; var oldManager = RoundManager.Instance;
        NavMeshDataInstance mesh = default; NavMeshData data = null;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix) => harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteVanillaRosterChecks), prefix));
        void Event(EnemyAI enemy, EnemyAI soldier, string action) => Call(bridge, "ApplyEvent", enemy, soldier, Enum.Parse(eventType, action));
        void Expire(EnemyAI enemy) { var clocks = (IDictionary)AccessTools.Field(bridge, "NextHit").GetValue(null); clocks.Remove(enemy); }
        void ResetDamage() { hitCount = 0; hitForce = 0; lastVictim = null; }
        EnemyAI Native(Type type, string name, Vector3 position)
        {
            var enemy = (EnemyAI)Make(name).AddComponent(type);
            enemy.transform.position = position; enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f;
            enemy.agent = enemy.gameObject.AddComponent<NavMeshAgent>(); enemy.agent.Warp(position);
            enemy.creatureAnimator = enemy.gameObject.AddComponent<Animator>();
            enemy.creatureSFX = enemy.gameObject.AddComponent<AudioSource>(); enemy.creatureVoice = enemy.creatureSFX;
            enemy.eye = Make(name + "Eye").transform; enemy.eye.SetParent(enemy.transform); enemy.eye.localPosition = Vector3.up;
            enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            return enemy;
        }
        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(CentipedeAI), typeof(RoundManager), typeof(SandSpiderWebTrap) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                { var method = AccessTools.Method(type, name); if (method != null) Patch(method, nameof(Skip)); }
            Patch(AccessTools.Method(typeof(ClaySurgeonAI), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(bridge, "Authority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            foreach (var name in new[] { "NotifyAttackedByEnemy", "DropCarriedDriveServer", "UpdatePoseFlagsServer" }) Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "HitEnemy"), nameof(Hit));
            Patch(AccessTools.Method(typeof(EnemyAI), "PlayerIsTargetable"), nameof(True));
            Patch(AccessTools.Method(typeof(PlayerControllerB), "HasLineOfSightToPosition"), nameof(False));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            foreach (string name in new[] { "BlacksiteVanillaStrategyPatches", "BlacksiteVanillaUpdatePatches", "BlacksiteCoilObservationPatch", "BlacksiteBarberBeatPatch", "BlacksiteJesterCrankPatch", "BlacksiteCapturedPlayerCollisionPatches", "BlacksiteNativePlayerCapturePatches", "BlacksiteDogCollisionPatch", "BlacksiteFleaRescuePatch", "BlacksiteFleaPosePatch", "BlacksiteSpiderWebPatch", "BlacksiteVanillaHitClockPatches" })
                harmony.CreateClassProcessor(assembly.GetType(ns + name, true)).Patch();
            // #1293 R5: the Thumper and the Nutcracker folded into the lease, so the installed strategy gate
            // and the lease's after-Update postfix now own their Update and DoAIInterval too.
            foreach (var folded in new[] { typeof(CrawlerAI), typeof(NutcrackerEnemyAI) })
                foreach (string method in new[] { "Update", "DoAIInterval" })
                {
                    var info = Harmony.GetPatchInfo(AccessTools.Method(folded, method));
                    Check(info != null && info.Transpilers.Any(p => p.owner == harmony.Id),
                        $"#1293 R5: the installed strategy gate transpiles {folded.Name}.{method}");
                    if (method == "Update")
                        Check(folded != typeof(NutcrackerEnemyAI) || info.Postfixes.Any(p => p.owner == harmony.Id),
                            "#1293 R5: the lease's after-Update postfix runs on the Nutcracker");
                }
            Debug.Log("PASS installed native roster: all strategy, observer, attack-clock and collision patch boundaries applied, the Thumper's and the Nutcracker's included.");
            var round = Make("RosterRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.livingPlayers = 1; round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            var manager = Make("RosterRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            var network = Make("RosterNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var floor = Make("RosterPhysicalFloor"); floor.layer = 11; floor.transform.position = new Vector3(600, -.1f, 600);
            floor.AddComponent<BoxCollider>().size = new Vector3(40, .2f, 40);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(floor.transform.position, Quaternion.identity, Vector3.one), size = new Vector3(40, .2f, 40), area = 0 }
            }, new Bounds(new Vector3(600, 0, 600), new Vector3(45, 10, 45)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(data);
            var a = (EnemyAI)Make("RosterSoldierA").AddComponent(soldierType);
            var b = (EnemyAI)Make("RosterSoldierB").AddComponent(soldierType);
            foreach (var soldier in new[] { a, b })
            {
                soldier.transform.position = new Vector3(600, 0, 601);
                var agent = soldier.gameObject.AddComponent<NavMeshAgent>(); agent.Warp(soldier.transform.position);
                Invoke(AccessTools.Property(soldierType, "Navigator").GetValue(soldier), "Bind", agent);
                soldier.stunNormalizedTimer = -1f;
                // A member in the world is configured; an un-configured one is a stowed rider (#1283 S7a).
                var spawn = Get(soldier, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(spawn, "m_InternalValue", state);
                Call(bridge, "Register", soldier);
            }
            b.transform.position += Vector3.right * 5f;
            var coil = (SpringManAI)Native(typeof(FixtureCoil), "NativeCoil", new Vector3(600, 0, 605));
            Physics.SyncTransforms();
            Check((bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f), "forward soldier sees Coil-Head");
            // #1283 S7a: the same member stowed aboard the inbound aircraft - held for its seat and not
            // yet configured - is no participant: nothing may see, lease or strike it before the door.
            // The configured control is the row above and the Living read after the release below.
            var stowSpawn = Get(a, "_spawnState"); var stowState = Prop(stowSpawn, "Value");
            object stowNavigator = AccessTools.Property(soldierType, "Navigator").GetValue(a);
            Set(stowState, "IsConfigured", false); Set(stowSpawn, "m_InternalValue", stowState);
            Invoke(stowNavigator, "SetPassengerHold", true);
            bool stowedLiving = (bool)Call(bridge, "Living", a), stowedSees = (bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f);
            Invoke(stowNavigator, "SetPassengerHold", false);
            Set(stowState, "IsConfigured", true); Set(stowSpawn, "m_InternalValue", stowState);
            Check(!stowedLiving && !stowedSees && (bool)Call(bridge, "Living", a),
                "#1283 S7a: a seated, un-configured (stowed) soldier is not a living participant while the same soldier configured is: "
                + "stowed living=" + stowedLiving + " sees=" + stowedSees);
            server = false;
            Check((bool)Call(bridge, "AddSoldierObservers", false, coil), "remote native owner counts replicated soldier registration");
            a.transform.rotation = Quaternion.Euler(0, 180, 0); b.transform.rotation = a.transform.rotation;
            Check(!(bool)Call(bridge, "AddSoldierObservers", false, coil), "looking away removes both soldier observers");
            Check((bool)Call(bridge, "AddSoldierObservers", true, coil), "native player observation survives without a soldier observer");
            a.transform.rotation = Quaternion.identity;
            var wall = Make("RosterOccludingWall"); wall.layer = 11; wall.transform.position = new Vector3(600, 1.7f, 603);
            wall.AddComponent<BoxCollider>().size = new Vector3(4, 4, .2f); Physics.SyncTransforms();
            Check(!(bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f), "wall blocks upper and lower observation samples");
            wall.SetActive(false); a.stunNormalizedTimer = 1f; Physics.SyncTransforms();
            Check(!(bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f), "stunned soldiers cannot hold Coil-Head");
            a.stunNormalizedTimer = -1f; server = true;
            // Execute the installed native Update, including the injected observation local.
            var player = Make("NativeCoilPlayer").AddComponent<FixturePlayer>();
            player.gameplayCamera = Make("NativePlayerCamera").AddComponent<Camera>();
            player.transform.position = new Vector3(610,0,610); player.gameplayCamera.transform.position = player.transform.position + Vector3.up;
            network.localPlayerController = player;
            round.allPlayerScripts = new PlayerControllerB[] { player, player, player, player };
            coil.mainCollider = coil.gameObject.AddComponent<CapsuleCollider>();
            coil.animStopPoints = Make("NativeSpringStopPoints").AddComponent<FixtureAnimationStop>();
            coil.animStopPoints.canAnimationStop = true; coil.currentBehaviourStateIndex = 1;
            AccessTools.Property(typeof(NetworkBehaviour), "IsOwner").SetValue(coil, true);
            Set(coil,"currentAnimSpeed",0f); Set(coil,"stopAndGoMinimumInterval",0f);
            coil.Update();
            Check((bool)Get(coil,"stoppingMovement") && coil.agent.speed == 0f, "installed Coil-Head Update stops at a soldier observer");
            a.transform.rotation = Quaternion.Euler(0,180,0); Set(coil,"stopAndGoMinimumInterval",0f);
            coil.Update();
            Check(!(bool)Get(coil,"stoppingMovement") && coil.movingTowardsTargetPlayer, "installed Coil-Head Update resumes its native player strategy after observers look away");
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            AccessTools.Property(typeof(NetworkBehaviour), "IsOwner").SetValue(coil, false);
            a.transform.rotation = Quaternion.identity;
            Event(coil, a, "Acquire");
            Check((bool)Call(bridge, "OwnsStrategy", coil), "coil NPC lease owns player strategy");
            coil.onCooldownPhase = 2f;
            Check(!(bool)Call(bridge, "OwnsStrategy", coil), "native cooldown continues through the ordinary interval");
            coil.onCooldownPhase = 0f;
            Event(coil, b, "Release"); Check((bool)Call(bridge, "OwnsStrategy", coil), "stale victim release cannot erase another lease");
            Event(coil, a, "Release");
            coil.transform.position = a.transform.position + Vector3.forward;
            coil.currentBehaviourStateIndex = 1; coil.timeAtLastCooldown = Time.realtimeSinceStartup - 1f;
            Set(coil, "hitPlayerTimer", -1f); Set(coil, "stoppingMovement", false); ResetDamage();
            // #1293 R5 (D3): the contact gate is vanilla SpringManAI.OnCollideWithPlayer's own, on the
            // native fields, and the coil's own stop/go verdict (stoppingMovement - which the installed
            // Update above writes from the player check plus the injected soldier observers) is the only
            // observer in it. Natively frozen, it strikes nobody; moving, a landed contact is lethal
            // whoever else is looking. The verdict is written as the Update leaves it while b faces it.
            int soldierHealth = (int)AccessTools.Field(assembly.GetType(ns + "BlacksiteCombatPolicy", true), "SoldierHealth").GetValue(null);
            b.transform.rotation = Quaternion.LookRotation(coil.transform.position - b.transform.position, Vector3.up);
            Set(coil, "stoppingMovement", true);
            Call(bridge, "CollectSoldiers"); Call(bridge, "Contact", coil, a);
            Check(hitCount == 0, "#1293 R5: a natively frozen Coil-Head strikes nobody it touches");
            // ...the verdict, not a squadmate's gaze, is the gate: still moving (its stop RPC not yet in) it kills...
            Set(coil, "stoppingMovement", false); Call(bridge, "Contact", coil, a);
            Check(hitCount == 1 && hitForce >= soldierHealth,
                "#1293 R5: a moving Coil-Head kills the soldier it touches whoever is facing it, the strike lethal (force "
                + hitForce + " against " + soldierHealth + " health)");
            // ...and so does the touched soldier's own gaze: a still faces the coil here.
            b.transform.rotation = Quaternion.Euler(0, 180, 0);
            Expire(coil); Set(coil, "hitPlayerTimer", -1f); ResetDamage();
            Check((bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f), "the touched soldier is still facing the Coil-Head");
            Call(bridge, "Contact", coil, a); Call(bridge, "Contact", coil, a);
            Check(hitCount == 1 && hitForce >= soldierHealth && (float)Get(coil, "hitPlayerTimer") == .2f,
                "Coil-Head lethal strike (CaptureKillRawDamage) on the soldier facing it consumes native window once: hits=" + hitCount + " force=" + hitForce);
            a.transform.rotation = Quaternion.Euler(0, 180, 0);
            Debug.Log("PASS built Coil-Head: native patch boundary, remote observer discovery, player observer preservation, FOV/wall/stun gates, cooldown, the native stop/go verdict as the contact gate's only observer, and a lethal strike once per native window (#1293 R5).");
            Set(a, "_monsterDamageRemainder", 0); ResetDamage();
            var spider = (SandSpiderAI)Native(typeof(FixtureSpider), "NativeSpider", a.transform.position + Vector3.forward);
            spider.meshContainer = spider.transform; spider.currentBehaviourStateIndex = 2; Set(spider, "timeSinceHittingPlayer", 2f);
            Call(bridge, "Contact", spider, a); Call(bridge, "Contact", spider, b);
            Check(hitCount == 1 && hitForce == 3 && lastVictim == a && spider.overrideAnimation == .8f, "spider native attack presentation and fixed contact victim");
            Check((float)Get(spider, "timeSinceHittingPlayer") == 0f, "spider attack consumes native clock");
            var butler = (ButlerEnemyAI)Native(typeof(FixtureButler), "NativeButler", a.transform.position + Vector3.forward);
            butler.currentBehaviourStateIndex = 2; Set(butler, "timeSinceChangingItem", 2f);
            Set(a, "_monsterDamageRemainder", 0); ResetDamage();
            for (int i = 0; i < 3; i++) { Expire(butler); Set(butler, "timeSinceHittingPlayer", 1f); Call(bridge, "Contact", butler, a); }
            Check(hitCount == 1 && hitForce == 1 && (int)Get(a, "_monsterDamageRemainder") == 5, "three native 10-damage stabs accumulate without turning each into 25 damage");
            butler.currentBehaviourStateIndex = 0; Expire(butler); Set(butler, "timeSinceHittingPlayer", 1f); Call(bridge, "Contact", butler, a);
            Check(hitCount == 1, "passive butler contact is not an automatic stab");
            var barber = (ClaySurgeonAI)Native(typeof(FixtureBarber), "NativeBarber", a.transform.position + Vector3.forward);
            Set(barber, "timeSinceSnip", 2f); ResetDamage(); Call(bridge, "Contact", barber, a); Call(bridge, "Contact", barber, a);
            Check(hitCount == 1 && hitForce >= 40 && (float)Get(barber, "timeSinceSnip") == 0f && (float)Get(barber, "beatTimer") == 2f,
                "barber lethal snip uses native rhythm pause and only one victim event: hits=" + hitCount + " force=" + hitForce + " snip=" + Get(barber,"timeSinceSnip") + " beat=" + Get(barber,"beatTimer") + " server=" + Call(bridge,"Authority"));
            // 2026-09-16 playtest (WP B): the three classes NOTHING can damage. They are built
            // through the same Fixture helper as every other roster actor - the editor refuses
            // AddComponent for a shipped type it has not compiled, which is what the generated
            // subclasses in RunNative.ps1 are for - and their own Unity entry points are skipped
            // first, because each of the three DECLARES Start/Update/DoAIInterval over the base
            // ones this block already skipped.
            foreach (var type in new[] { typeof(PufferAI), typeof(JesterAI), typeof(DressGirlAI) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "DoAIInterval" })
                { var declared = AccessTools.DeclaredMethod(type, name); if (declared != null) Patch(declared, nameof(Skip)); }
            var puffer = (PufferAI)Native(typeof(FixturePuffer), "NativePuffer", a.transform.position + Vector3.forward * 3f);
            var jester = (JesterAI)Native(typeof(FixtureJester), "NativeJester", a.transform.position + Vector3.forward * 4f);
            var ghostGirl = (DressGirlAI)Native(typeof(FixtureGhostGirl), "NativeGhostGirl", a.transform.position + Vector3.forward * 5f);
            foreach (var enemy in new EnemyAI[] { coil, barber, butler, puffer, jester, ghostGirl })
                Check((bool)Call(assembly.GetType(ns + "BlacksiteThreatAdapterRegistry"), "WeaponsExcludedFor", enemy), "invulnerable or passive roster target excluded from rifle fire");
            // The REASON, asserted rather than restated: these three inherit EnemyAI.HitEnemy
            // unchanged, so enemyHP never decrements for any attacker and every hit the squad lands
            // is wasted. A shipped override appearing here is the signal to drop the exclusion.
            foreach (var enemy in new EnemyAI[] { puffer, jester, ghostGirl })
                Check(AccessTools.Method(enemy.GetType(), "HitEnemy")?.DeclaringType == typeof(EnemyAI),
                    "a class excluded for invulnerability still inherits EnemyAI.HitEnemy: " + enemy.GetType().BaseType.Name);
            // ... and the contrast, so the exclusion cannot silently widen to a class the squad
            // must keep killing: the bunker spider DOES override HitEnemy and stays a weapon target.
            Check(AccessTools.Method(spider.GetType(), "HitEnemy")?.DeclaringType != typeof(EnemyAI)
                  && !(bool)Call(assembly.GetType(ns + "BlacksiteThreatAdapterRegistry"), "WeaponsExcludedFor", spider),
                "a damageable roster target is still a weapon target: " + spider.GetType().BaseType.Name);
            // #947 S12 U1: the Giant Sapsucker row, built through the same helper as every other
            // roster actor. The shipped type cannot be added directly - the editor refuses
            // AddComponent for a type it has not compiled, which is what the Fixture subclasses are
            // for - so the row is tied to the shipped type through the actor's base type instead of
            // through IsVerifiedVisibleThreatConsumer, which is exact-type equality. The support
            // LEVEL is deliberately not pinned: S12 U3 rewrites this row to AvoidUnlessHostile while
            // the hostile latch is cold. KiwiThreatChecks.cs owns the bird's behaviour.
            var capabilities = assembly.GetType(ns + "BlacksiteMonsterCapabilities", true);
            // Integration (S12 U1 + U3): the row is found by its RuntimeTypeName, not its display
            // name, because U3 owns the row text and calls the bird the Giant Sapsucker.
            string kiwiRowType = null, kiwiRowSupport = null, kiwiRowName = null;
            foreach (var entry in (IEnumerable)AccessTools.Field(capabilities, "Rows").GetValue(null))
                if (string.Equals((string)Prop(entry, "RuntimeTypeName"), nameof(GiantKiwiAI), StringComparison.Ordinal))
                {
                    kiwiRowType = nameof(GiantKiwiAI);
                    kiwiRowName = (string)Get(entry, "DisplayName");
                    kiwiRowSupport = Get(entry, "Support").ToString();
                }
            Check(kiwiRowType == nameof(GiantKiwiAI), "the capability table carries a row naming GiantKiwiAI: " + (kiwiRowType ?? "<missing>"));
            Check(!string.IsNullOrEmpty(kiwiRowName), "the GiantKiwiAI row has a display name: " + (kiwiRowName ?? "<missing>"));
            Check(kiwiRowSupport != "Unsupported", "the GiantKiwiAI row claims a supported interaction: " + (kiwiRowSupport ?? "<missing>"));
            var kiwi = Native(typeof(FixtureKiwi), "NativeKiwi", a.transform.position + Vector3.forward * 7f);
            Check(kiwi.GetType().BaseType == typeof(GiantKiwiAI) && typeof(GiantKiwiAI).Name == kiwiRowType,
                "the built roster actor is the shipped GiantKiwiAI the table row names");
            kiwi.gameObject.SetActive(false);
            ResetDamage(); Expire(spider); Set(spider,"timeSinceHittingPlayer",2f);
            player.isPlayerControlled = true; player.isInsideFactory = true;
            player.transform.position = spider.transform.position + Vector3.right * .2f;
            player.gameplayCamera.transform.position = player.transform.position + Vector3.up;
            round.allPlayerScripts = new PlayerControllerB[] { player };
            Call(bridge,"Contact",spider,a);
            Check(hitCount == 0, "closer eligible visible player keeps priority over soldier contact");
            player.isPlayerDead = true; Call(bridge,"Contact",spider,a);
            Check(hitCount == 1, "dead player does not shield a soldier from the native spider attack");
            round.allPlayerScripts = Array.Empty<PlayerControllerB>(); player.isPlayerDead = false; player.isPlayerControlled = false;
            var web = Make("NativeSpiderWeb").AddComponent<FixtureWeb>(); web.mainScript = spider;
            var capsule = a.gameObject.AddComponent<CapsuleCollider>();
            Invoke(web,"OnTriggerStay",capsule);
            Check((float)Get(a,"_webSlowUntil") > Time.time, "native web trigger applies an expiring soldier movement penalty");
            Set(web,"webHasBeenBroken",true); Set(a,"_webSlowUntil",0f); Invoke(web,"OnTriggerStay",capsule);
            Check((float)Get(a,"_webSlowUntil") == 0f, "broken web does not refresh soldier slow");
            var pursuits = (IDictionary)AccessTools.Field(bridge,"Pursuits").GetValue(null);
            Call(bridge,"Acquire",butler,a); Call(bridge,"CollectSoldiers");
            Call(bridge,"TickPursuit",butler,pursuits[butler],.2f);
            Check(!pursuits.Contains(butler) && butler.currentBehaviourStateIndex == 0, "butler releases a group instead of immediately attacking the whole crew");
            b.transform.position += Vector3.right * 15f;
            Call(bridge,"Acquire",butler,a);
            for(int i=0;i<41;i++) Call(bridge,"TickPursuit",butler,pursuits[butler],.2f);
            Check(butler.currentBehaviourStateIndex == 2, "isolated soldier eventually triggers butler hostility");
            Call(bridge,"Release",butler);
            Call(bridge,"Acquire",barber,a); barber.destination = Vector3.zero;
            Invoke(barber,"DanceBeat");
            Check(barber.isJumping && (float)Get(barber,"jumpTimer") == barber.jumpTime && barber.destination.sqrMagnitude > 1f,
                "native barber beat preserves the jump timer and dispatches a bounded NPC destination");
            Call(bridge,"Release",barber);
            Debug.Log("PASS built spider, butler and barber contacts: native presentation fields, damage amounts, shared clocks, passive/invulnerable gates and duplicate suppression.");
            var giant = (ForestGiantAI)Native(typeof(FixtureGiant), "NativeGiant", a.transform.position + Vector3.forward);
            giant.currentBehaviourStateIndex = 1; giant.holdPlayerPoint = Make("NativeGiantGrip").transform;
            giant.holdPlayerPoint.position = a.transform.position + Vector3.up * 4f;
            ResetDamage(); Call(bridge, "Contact", giant, a);
            var captures = (IDictionary)AccessTools.Field(bridge, "Captures").GetValue(null);
            Check(captures.Contains(giant) && hitCount == 0 && a.inSpecialAnimation && (bool)Get(giant, "inEatingPlayerAnimation"), "giant starts native grab before applying lethal damage");
            Call(bridge, "PoseCapture", a); Check(Vector3.Distance(a.transform.position, giant.holdPlayerPoint.position) < .01f, "soldier follows authored giant grip");
            Call(bridge, "Contact", giant, b); Check(Get(captures[giant], "Soldier") == a, "grab victim cannot change to another collider");
            Set(captures[giant], "Started", Time.time - 4.5f); Call(bridge, "TickCaptures"); Check(hitCount == 0, "native giant rescue window precedes 4.7-second bite");
            giant.stunNormalizedTimer = 1f; Call(bridge, "TickCaptures");
            Check(!captures.Contains(giant) && hitCount == 0 && !(bool)Get(a, "_monsterCaptured"), "stun rescues captured soldier and clears peer flags");
            Check(Mathf.Abs(a.transform.position.y) < .3f, "grab release returns soldier to physical floor");
            // #874 S13: the half of the rescue the fixture never pinned. A stun release has to put
            // the CAPTOR back as well as the victim: ClearCapture clears inSpecialAnimation for
            // every captor and, for a Forest Keeper, the inEatingPlayerAnimation vanilla's own
            // escape branch clears (ForestGiantAI.EatPlayerAnimation, IL_027b: it stops
            // creatureVoice and writes the flag false). Both are pinned through what READS them
            // rather than by echoing the fields back, because a copied flag proves nothing:
            // Contact() refuses a giant that is still flagged eating, which is the recapture
            // below, and BlacksiteThreatAdapterRegistry.ObserveState reads inSpecialAnimation as
            // "the native motor owns this body and it is not attacking" - the squad-side verdict
            // that would leave a released Forest Keeper classified as a stunned body the squad may
            // walk past. Run 1 of 2026-09-20 is why it matters: the second and third grabs of that
            // round (t=175.22, t=183.86, both after a killed=False release) were only possible
            // because this restore ran. Nothing here asserts the authored eat CLIP, which vanilla
            // never cancels.
            giant.stunNormalizedTimer = -1f; giant.currentBehaviourStateIndex = 1;
            var observeState = AccessTools.Method(assembly.GetType(ns + "BlacksiteThreatAdapterRegistry", true),
                "ObserveState", new[] { typeof(EnemyAI) });
            Check(observeState.Invoke(null, new object[] { giant }).ToString() != "Stunned",
                "an unstunned released captor is a contact the squad may act on again rather than a body the native "
                + "motor still owns: state=" + observeState.Invoke(null, new object[] { giant })
                + ", inSpecialAnimation=" + giant.inSpecialAnimation);
            // ClearCapture also wrote the shared re-arm clock, so the released captor must refuse a
            // fresh grab on the very next contact even though it is unstunned and back in its
            // chase state.
            Call(bridge, "Contact", giant, a);
            Check(!captures.Contains(giant) && hitCount == 0,
                "the captor's re-arm cooldown refuses a fresh grab immediately after a release");
            giant.stunNormalizedTimer = -1f; giant.currentBehaviourStateIndex = 1; Expire(giant); Call(bridge, "Contact", giant, a);
            // ...and once that clock expires it grabs again. Contact() refuses a giant that is
            // still flagged eating, so a capture here is proof the release actually restored the
            // native state rather than proof that a field was copied. This is the mechanism run 1
            // of 2026-09-20 exercised twice: grabs at t=175.22 and t=183.86 both followed a
            // killed=False release of the same Forest Keeper.
            Check(captures.Contains(giant),
                "an expired re-arm clock leaves the released captor eligible to grab again");
            Set(captures[giant], "Started", Time.time - 4.8f); Call(bridge, "TickCaptures"); Call(bridge, "TickCaptures");
            Check(hitCount == 1 && hitForce >= 40 && (bool)Get(a, "_monsterConsumed"), "giant bite kills and consumes once after native delay");
            // #1262 P4 (acceptance 2): the kill no longer ends the capture a tick early. The fixture skips
            // the real HitEnemy, so the death the 1000 raw would have caused is written by hand; the body
            // is posed at the grip first, so "not moved to the floor" below has a height to measure.
            Call(bridge, "PoseCapture", a);
            Vector3 heldAt = a.transform.position;
            a.isEnemyDead = true;
            Call(bridge, "TickCaptures");
            Check(captures.Contains(giant) && (bool)Get(a, "_monsterCaptured"),
                "#1262 P4: a killed victim's capture is not ended by its death; it runs to endAt");
            Call(bridge, "PoseCapture", a);
            Check(captures.Contains(giant) && (bool)Get(a, "_monsterCaptured"),
                "#1262 P4: PoseCapture does not release a killed victim either; the capture runs to endAt");
            Set(captures[giant], "Started", Time.time - 7.8f); Call(bridge, "TickCaptures");
            Check(!captures.Contains(giant) && !(bool)Get(a, "_monsterCaptured") && (bool)Get(a, "_monsterConsumed")
                  && Vector3.Distance(a.transform.position, heldAt) < .001f,
                "#1262 P4: released at endAt, still consumed (hidden), and not moved to the floor: " + heldAt + " -> " + a.transform.position);
            // Fixture reset: the rows below reuse `a` alive. The consumed release skipped the navigator's
            // living release (floor cast, seat end, agent restore), so the fixture runs it by hand.
            a.isEnemyDead = false; Set(a, "_monsterConsumed", false);
            Invoke(Prop(a, "Navigator"), "EndMonsterCapture");
            Expire(giant);
            var dog = (MouthDogAI)Native(typeof(FixtureDog), "NativeDog", a.transform.position + Vector3.forward);
            dog.currentBehaviourStateIndex = 3; dog.mouthGrip = Make("DogMouthGrip").transform; dog.mouthGrip.position = a.transform.position + Vector3.up;
            ResetDamage(); Call(bridge, "Contact", dog, a); Call(bridge, "Contact", dog, b);
            // #1101: the contact frame is a capture, NOT a kill. #1065 WP4 (9756399a) deleted
            // DogGrab's contact-frame 1000 raw so the dog takes the common capture window like every
            // other captor - the shape the bracken pair below already has - and BlacksiteTierOneRegression
            // pins it ("no capture kind kills on the contact frame"). The lethality moved down to the
            // TickCaptures past the grace, where it is asserted.
            Check(hitCount == 0 && captures.Contains(dog) && (bool)Get(dog, "inKillAnimation"), "native dog lunge starts one mouth capture and no contact-frame kill");
            Set(dog, "inLunge", true);
            Set(dog, "hasEnteredChaseModeFully", true);
            Set(dog, "roundManager", manager);
            Set(captures[dog], "Started", Time.time - 6f);
            Call(bridge, "TickCaptures");
            Check(hitCount == 1 && !captures.Contains(dog) && !(bool)Get(dog, "inLunge") && !(bool)Get(dog, "inKillAnimation"),
                "completed dog kill is lethal once past the capture grace and releases native lunge and capture flags");
            AccessTools.Property(typeof(NetworkBehaviour), "IsOwner").SetValue(dog, true);
            var noise = dog.transform.position + Vector3.right * 6f;
            // This native hearing continuation keeps the observed position exact only for the
            // assertion; DetectNoise uses this same branch with its normal sound uncertainty.
            Invoke(dog, "EnrageDogOnLocalClient", noise, 6f, false, false);
            Check(Vector3.Distance(dog.destination, noise) < .5f && dog.moveTowardsDestination,
                "after a soldier kill native dog hearing redirects pursuit to a new sound");
            Expire(dog); dog.currentBehaviourStateIndex = 3;
            Call(bridge, "Contact", dog, a);
            dog.enabled = false; Call(bridge, "TickCaptures"); Check(!captures.Contains(dog) && !(bool)Get(a, "_monsterCaptured"), "disabled dog releases corpse/capture state");
            var bracken = (FlowermanAI)Native(typeof(FixtureBracken), "NativeBracken", a.transform.position + Vector3.forward);
            bracken.crackNeckAudio = bracken.creatureSFX;
            ResetDamage(); Call(bridge, "Contact", bracken, a); Check(hitCount == 0 && bracken.inKillAnimation, "bracken native neck snap is delayed");
            Set(captures[bracken], "Started", Time.time - .7f); Call(bridge, "TickCaptures"); Check(hitCount == 1, "bracken kills at native .65-second neck snap");
            Call(bridge, "EndCapture", bracken, true);
            var flea = (CentipedeAI)Native(typeof(FixtureFlea), "NativeFlea", a.transform.position + Vector3.forward);
            flea.currentBehaviourStateIndex = 2; flea.modelContainer = Make("FleaModel").transform; flea.modelContainer.SetParent(flea.transform);
            Set(a, "_monsterDamageRemainder", 0); ResetDamage(); Call(bridge, "Contact", flea, a);
            Check(captures.Contains(flea) && !flea.agent.enabled && (bool)Get(a, "_monsterCaptured"), "flea uses native cling posture and disables victim observation");
            Check(!(bool)Call(bridge, "SoldierSees", a, coil, 30f, 68f), "flea attachment blinds Coil-Head observer");
            Set(captures[flea], "NextDamage", Time.time - 1f); Call(bridge, "TickCaptures"); Check(hitCount == 0, "first 10-damage flea interval preserves fractional health");
            flea.ReactBehaviourToBeingHurt();
            Check(!captures.Contains(flea) && !(bool)Get(a, "_monsterCaptured") && flea.currentBehaviourStateIndex == 0, "native flea hurt reaction rescues NPC without player RPC");
            Check(flea.clingingToPlayer == null && giant.inSpecialAnimationWithPlayer == null && bracken.inSpecialAnimationWithPlayer == null,
                "native player victim slots stay empty throughout NPC captures");
            Debug.Log("PASS built native victim bridge: giant delayed bite/grip/rescue/consumption; a killed victim held to endAt by TickCaptures and PoseCapture and released hidden where it hung (#1262 P4); dog lunge kill; bracken neck snap; flea cling/blindness/interval/rescue; fixed victims, disable cleanup and no fabricated players.");
            // #874 Plan F: ONE committed rescuer per captured squadmate. Every baton member inside
            // RescueRadius used to take the Rescue intent, because the query behind it was
            // stateless. The capture record now names one member - the eligible one closest to the
            // victim - keeps it while it stays eligible, hands it on when it is not, and loses it
            // with the record. Driven through the production TryGetRescueContact on three fresh
            // registered baton members, so the election and every eligibility gate are the
            // production ones.
            {
                EnemyAI Member(string name, Vector3 position)
                {
                    var member = (EnemyAI)Make(name).AddComponent(soldierType);
                    member.transform.position = position;
                    var agent = member.gameObject.AddComponent<NavMeshAgent>(); agent.Warp(position);
                    Invoke(AccessTools.Property(soldierType, "Navigator").GetValue(member), "Bind", agent);
                    member.stunNormalizedTimer = -1f;
                    var spawn = Get(member, "_spawnState"); var state = Prop(spawn, "Value");
                    Set(state, "IsConfigured", true); Set(state, "Equipment", (byte)1); Set(spawn, "m_InternalValue", state);
                    Check((bool)Prop(member, "UsesBaton"), "rescue fixture: " + name + " carries the baton");
                    Call(bridge, "Register", member);
                    return member;
                }
                var rescueContact = AccessTools.Method(soldierType, "TryGetRescueContact");
                object RescueCaptor(EnemyAI member)
                {
                    var args = new object[] { null, null };
                    return (bool)rescueContact.Invoke(member, args) ? args[1] : null;
                }
                Vector3 at = new Vector3(615, 0, 615);
                var held = Member("RescueVictim", at);
                var near = Member("RescueNear", at + Vector3.right * 2f);
                var far = Member("RescueFar", at + Vector3.right * 4f);
                var snare = (FlowermanAI)Native(typeof(FixtureBracken), "RescueSnare", at + Vector3.forward);
                snare.crackNeckAudio = snare.creatureSFX;
                // #1233 S6 (rule 5): a rescuer needs a captor its baton can hit, so the snare carries
                // the vanilla hittable shape a real Bracken has - a trigger on the Enemies layer with
                // EnemyAICollisionDetect for its main script. The election is still the thing under test.
                var snareBody = Make("RescueSnareBody"); snareBody.layer = 19; snareBody.transform.SetParent(snare.transform, false);
                var snareCapsule = snareBody.AddComponent<CapsuleCollider>(); snareCapsule.isTrigger = true; snareCapsule.height = 2f; snareCapsule.center = Vector3.up;
                snareBody.AddComponent<FixtureCollision>().mainScript = snare;
                Physics.SyncTransforms();
                Event(snare, held, "BrackenGrab");
                Check(captures.Contains(snare) && (bool)Get(held, "_monsterCaptured"), "rescue fixture: the bracken holds the squadmate");
                // Asked by the FARTHER member first: the election is closest-first whoever asks.
                Check(RescueCaptor(far) == null, "Plan F: two baton members inside the radius - the farther one is not the rescuer");
                Check(ReferenceEquals(RescueCaptor(near), snare), "Plan F: the closer one is, and its rescue contact is the captor");
                Check(RescueCaptor(held) == null, "Plan F: the held squadmate is never its own rescuer");
                // Commitment: coming closer does not take a rescue off a member that can still do it.
                far.transform.position = at + Vector3.right * 1f;
                Check(RescueCaptor(far) == null && ReferenceEquals(RescueCaptor(near), snare),
                    "Plan F: the committed rescuer keeps the capture while it stays eligible, even with another member now closer");
                // #1233 S6 (rule 1): a rescuer whose baton found no route to the captor on its last
                // think hands the rescue on - the melee executor's own ApproachBlocked verdict on this
                // captor, seeded here exactly as ResolveBatonEngagement leaves it (the readiness, the
                // measured contact and its sample time). No counter: the verdict is one think's.
                var readinessType = assembly.GetType(ns + "BlacksiteFireReadiness", true);
                var readiness = AccessTools.Property(soldierType, "LastBatonReadiness");
                readiness.SetValue(near, Enum.Parse(readinessType, "ApproachBlocked"));
                Set(near, "_batonVelocityContact", snare); Set(near, "_batonContactTrackedAt", Time.time);
                Check(RescueCaptor(near) == null && ReferenceEquals(RescueCaptor(far), snare),
                    "#1233 S6: a rescuer blocked from the captor on its last think hands the rescue to the member with a route");
                // The verdict ages out with its sample and the member is eligible again, but the
                // incumbent keeps the capture while IT stays eligible.
                Set(near, "_batonContactTrackedAt", Time.time - 5f);
                Check(ReferenceEquals(RescueCaptor(far), snare) && RescueCaptor(near) == null,
                    "#1233 S6: a stale blocked verdict no longer refuses the member, and the new incumbent keeps the capture");
                readiness.SetValue(near, Enum.Parse(readinessType, "NoTarget"));
                // The rest of the block continues from the handoff: `far` now holds the rescue.
                far.isEnemyDead = true;
                Check(ReferenceEquals(RescueCaptor(near), snare), "#1233 S6: and when the new incumbent dies the route-clear member takes it back");
                far.isEnemyDead = false;
                Check(ReferenceEquals(RescueCaptor(near), snare) && RescueCaptor(far) == null,
                    "Plan F: a returning member does not take a rescue off the incumbent");
                // Handoff: the rescuer dies and the other member takes the capture over.
                near.isEnemyDead = true;
                Check(ReferenceEquals(RescueCaptor(far), snare), "Plan F: the rescuer dies and the other member takes over");
                Check(RescueCaptor(near) == null, "Plan F: and the dead member holds no rescue");
                // Release: the record ends in ClearCapture and nobody is left rescuing it.
                Call(bridge, "EndCapture", snare, true);
                Check(!captures.Contains(snare) && !(bool)Get(held, "_monsterCaptured")
                      && RescueCaptor(far) == null && RescueCaptor(near) == null && RescueCaptor(held) == null,
                    "Plan F: EndCapture releases the capture and with it its only rescuer");
                near.isEnemyDead = false;
                Debug.Log("PASS #874 Plan F one committed rescuer: closest-first election, commitment, handoff on death, release with the capture.");

                // #1262 P4 follow-up (stale-rescuer): a capture that has KILLED its victim keeps its record -
                // and the rescuer named on it - until endAt, and that leftover rescuer must not count as busy
                // with it. Three fresh baton members well outside RescueRadius of the Plan F group above, so
                // the rescuer is the closest eligible baton to both victims and nobody else stands in either
                // election. Both captors carry the vanilla hittable shape the election's engagement gate asks for.
                void HittableBody(EnemyAI enemy, string name)
                {
                    var body = Make(name); body.layer = 19; body.transform.SetParent(enemy.transform, false);
                    var bodyCapsule = body.AddComponent<CapsuleCollider>(); bodyCapsule.isTrigger = true; bodyCapsule.height = 2f; bodyCapsule.center = Vector3.up;
                    body.AddComponent<FixtureCollision>().mainScript = enemy;
                }
                Vector3 staleAt = new Vector3(588, 0, 588);
                var victimA = Member("StaleVictimA", staleAt);
                var staleRescuer = Member("StaleRescuer", staleAt + Vector3.right * 2f);
                var victimB = Member("StaleVictimB", staleAt + Vector3.right * 3f);
                var staleDog = (MouthDogAI)Native(typeof(FixtureDog), "StaleDog", victimA.transform.position + Vector3.forward);
                staleDog.currentBehaviourStateIndex = 3; staleDog.mouthGrip = Make("StaleDogMouthGrip").transform;
                staleDog.mouthGrip.position = victimA.transform.position + Vector3.up;
                Set(staleDog, "roundManager", manager);
                HittableBody(staleDog, "StaleDogBody");
                Physics.SyncTransforms();
                ResetDamage(); Call(bridge, "Contact", staleDog, victimA);
                Check(captures.Contains(staleDog) && (bool)Get(victimA, "_monsterCaptured"), "stale-rescuer setup: the dog holds victim A");
                Check(ReferenceEquals(RescueCaptor(staleRescuer), staleDog), "stale-rescuer setup: the closest baton is elected to rescue victim A from the dog");
                // The kill past the grace. The fixture skips the real HitEnemy, so the death the 1000 raw
                // would have caused is written by hand, as the #1262 P4 consume rows above do.
                Set(captures[staleDog], "Started", Time.time - .7f); Call(bridge, "TickCaptures");
                victimA.isEnemyDead = true;
                Check(hitCount == 1 && captures.Contains(staleDog) && (bool)Get(captures[staleDog], "Killed")
                      && ReferenceEquals(Get(captures[staleDog], "Rescuer"), staleRescuer),
                    "stale-rescuer setup: the dog kills victim A and its record, with the rescuer still named on it, runs on to endAt: hits="
                    + hitCount + ", held=" + captures.Contains(staleDog));
                var staleFlea = (CentipedeAI)Native(typeof(FixtureFlea), "StaleFlea", victimB.transform.position + Vector3.forward);
                staleFlea.currentBehaviourStateIndex = 2; staleFlea.modelContainer = Make("StaleFleaModel").transform;
                staleFlea.modelContainer.SetParent(staleFlea.transform);
                HittableBody(staleFlea, "StaleFleaBody");
                Physics.SyncTransforms();
                Call(bridge, "Contact", staleFlea, victimB);
                Check(captures.Contains(staleFlea) && (bool)Get(victimB, "_monsterCaptured"), "stale-rescuer setup: the flea clings to victim B");
                object staleElected = RescueCaptor(staleRescuer);
                var fleaRescuer = captures.Contains(staleFlea) ? Get(captures[staleFlea], "Rescuer") as EnemyAI : null;
                Check(ReferenceEquals(staleElected, staleFlea),
                    "#1262 P4 follow-up: a rescuer left on a capture that already killed its victim is elected for the next live capture at once: "
                    + $"rescue contact={(staleElected is EnemyAI got ? got.name : "none")}, flea rescuer={(fleaRescuer != null ? fleaRescuer.name : "none")}");
                // Fixture reset: both captures end, and victim A is alive again with the living release the
                // dead one skipped run by hand, as the consume rows do.
                Call(bridge, "EndCapture", staleFlea, true);
                Call(bridge, "EndCapture", staleDog, true);
                victimA.isEnemyDead = false; Set(victimA, "_monsterConsumed", false);
                Invoke(Prop(victimA, "Navigator"), "EndMonsterCapture");
                Check(!captures.Contains(staleDog) && !captures.Contains(staleFlea) && !(bool)Get(victimA, "_monsterCaptured")
                      && !(bool)Get(victimB, "_monsterCaptured"), "stale-rescuer: both captures are released");
                Debug.Log("PASS #1262 P4 stale-rescuer: a killed capture's leftover rescuer is electable for a live one.");
            }
            // Reliable RPCs on different objects may arrive around a real player grab.
            giant.currentBehaviourStateIndex = 1; Expire(giant); Event(giant, a, "GiantGrab");
            giant.inSpecialAnimationWithPlayer = player;
            Call(bridge, "EndCapture", giant, true);
            Check(giant.inSpecialAnimation && (bool)Get(giant,"inEatingPlayerAnimation") && giant.currentBehaviourStateIndex == 1,
                "late NPC release cannot erase an active native player grab");
            giant.inSpecialAnimationWithPlayer = null; giant.inSpecialAnimation = false; Set(giant,"inEatingPlayerAnimation",false);
            server = false; ResetDamage(); Expire(spider); Set(spider, "timeSinceHittingPlayer", 2f); Call(bridge, "Contact", spider, a);
            Check(hitCount == 0, "client presentation cannot apply authoritative damage");
            server = true; Call(bridge, "Reset");
            Check(captures.Count == 0 && ((IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null)).Count == 0, "round reset releases every actor lease and capture");
        }
        finally
        {
            server = true; Call(bridge, "Reset");
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove(); if (data != null) UnityEngine.Object.DestroyImmediate(data);
            harmony.UnpatchSelf();
        }
    }

    // ================= #874 N8: the Old Bird (decision 7) ====================================
    //
    // Replaces #874 WP F's "never targeted or fought; soldiers neither fight nor back away". Melee
    // soldiers flee an Old Bird; a rifle may fire at it at most twice and flees once it is spent or
    // the Old Bird attacks it or a squadmate. Three production BlacksiteSoldierAI members of ONE squad
    // on a baked NavMesh, a RadMechAI stand-in (FixtureRadMech, RunNative.ps1), and the production
    // class description, reaction poll, retreat search, acquisition gate, combat controller target
    // gate and burst commit, futile-damage memo, stomp event and round reset:
    //   OLD_BIRD_CLASS        the shipped class is refused-but-seen with the stated evade band;
    //   BATON_FLEES           a baton member that sees it is answered with the evade and walks to a
    //                         retreat point farther from it; it never becomes a weapon target or an
    //                         order, and the baton is never drawn;
    //   RIFLE_WARNING         a rifle acquires it, BeginFiring commits exactly two bursts (the second
    //                         stays valid while in flight), then the target gate, the acquisition and
    //                         the reaction poll turn it away - and it is still SEEN (the rifle's own
    //                         perception pass keeps it in the squad table), however many futile rounds
    //                         were booked on it;
    //   WARNING_YIELDS        with warning fire open, an attackable crawler farther away than the Old
    //                         Bird is still the one the acquisition takes from the squad table, and a
    //                         crawler selected while the Old Bird is held takes the rifle off it inside
    //                         the sticky window;
    //   RIFLE_FLEES_ON_STOMP  with the Old Bird associated to a rifle 8 m away (the association gunfire
    //                         writes), its stomp still damages the member under the foot, and closes the
    //                         warning for every squad with a member in reach - the unfired squadmate rifle
    //                         far away flees, and so does a rifle of ANOTHER squad inside the reach;
    //   ROUND_RESET           the monster registry's round reset reopens the budget.
    // Boundaries, none of them a decision under test: server identity; NGO spawn (the stand-in's
    // NetworkObject id and spawned flag are written); TYPE IDENTITY - IsVerifiedVisibleThreatConsumer
    // is exact-type, so it is answered true for the stand-in alone, exactly as for the shipped
    // RadMechAI; SetDestinationThrottled is captured, not walked - the issued goal is what is judged;
    // the fire animation, HoldForCombatAction and the weapon snapshot transport; HitEnemy is counted,
    // not applied; and the registry's soldier roster (CollectSoldiers, stubbed empty by PrepareFixture
    // because it reaches MoonEscalationState, which this editor cannot load) is this fixture's members.
    // #1293 R1: the squad table is the fixture's own (no mission, so no director): TryGetWorld hands it
    // to every member, and the fixture runs a member's PerceiveServer - the director pass's per-member
    // half - wherever a row needs that member's eyes.
    private static EnemyAI oldBirdActor;
    private static IList oldBirdScratch;
    private static readonly List<EnemyAI> oldBirdRoster = new List<EnemyAI>();
    private static bool OldBirdRosterScan()
    { oldBirdScratch.Clear(); foreach (var member in oldBirdRoster) oldBirdScratch.Add(member); return false; }
    private static Vector3 oldBirdGoal;
    private static string oldBirdIssuer;
    private static int oldBirdGoals, oldBirdShots;
    private static bool OldBirdClock(ref double __result) { __result = 0d; return false; }
    private static bool OldBirdIsShippedType(EnemyAI enemy, ref bool __result)
    { if (!ReferenceEquals(enemy, oldBirdActor)) return true; __result = true; return false; }
    private static bool OldBirdDestination(Vector3 destination, string issuer)
    { oldBirdGoal = destination; oldBirdIssuer = issuer; oldBirdGoals++; return false; }
    private static bool OldBirdShot() { oldBirdShots++; return false; }
    private static bool OldBirdWeaponWrite(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    // #1262 P4: the keeper rows' captured [UAT] lines (BlacksiteDiagnostics.Log, forced on for that block only).
    private static readonly List<string> keeperLines = new List<string>();
    private static bool KeeperLog(string area, string message) { keeperLines.Add("[UAT][" + area + "] " + message); return false; }
    // #1293 R1: the squad table every member reaches through TryGetWorld while RunOldBirdEncounter runs.
    private static object oldBirdWorld;
    private static bool OldBirdWorld(object[] __args, ref bool __result)
    { __args[0] = oldBirdWorld; __result = oldBirdWorld != null; return false; }

    public static void RunOldBirdEncounter(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".oldBird");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const ulong Squad = 8800UL;
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var bridge = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var threats = assembly.GetType(ns + "BlacksiteThreatAdapterRegistry", true);
        var monsterRegistry = assembly.GetType(ns + "BlacksiteMonsterCombatAdapterRegistry", true);
        var compatibility = assembly.GetType(ns + "BlacksiteMonsterCapabilities", true);
        var combatPolicy = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);
        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance;
        NavMeshDataInstance mesh = default; NavMeshData data = null;
        NetworkObject birdNet = null;
        IDictionary targets = null;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        MethodInfo Required(Type owner, string name)
        {
            var method = AccessTools.Method(owner, name);
            if (method == null) throw new Exception($"#874 N8: {owner.Name}.{name} is missing - the Old Bird rows cannot run.");
            return method;
        }
        void Patch(MethodBase method, string prefix)
        { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteVanillaRosterChecks), prefix)); }
        oldBirdActor = null; oldBirdGoals = oldBirdShots = 0; oldBirdIssuer = null; oldBirdRoster.Clear();
        oldBirdScratch = (IList)AccessTools.Field(monsterRegistry, "SoldierScratch").GetValue(null);
        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    Patch(AccessTools.DeclaredMethod(type, name), nameof(Skip));
            foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate", "DoAIInterval" })
                foreach (var monster in new[] { typeof(RadMechAI), typeof(CrawlerAI) })
                    Patch(AccessTools.DeclaredMethod(monster, name), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(OldBirdClock));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestAcquisitionVoice"), nameof(Skip));
            Patch(Required(soldierType, "IsServerAuthority"), nameof(True));
            Patch(Required(soldierType, "SetDestinationThrottled"), nameof(OldBirdDestination));
            Patch(Required(soldierType, "SetWeaponSnapshotServer"), nameof(OldBirdWeaponWrite));
            Patch(Required(soldierType, "HoldForCombatAction"), nameof(Skip));
            Patch(Required(soldierType, "TriggerCombatFireAnimation"), nameof(OldBirdShot));
            Patch(Required(soldierType, "HitEnemy"), nameof(Hit));
            Patch(Required(monsterRegistry, "IsServerAuthority"), nameof(True));
            Patch(Required(monsterRegistry, "CollectSoldiers"), nameof(OldBirdRosterScan));
            Patch(Required(compatibility, "IsVerifiedVisibleThreatConsumer"), nameof(OldBirdIsShippedType));
            var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
            oldBirdWorld = Activator.CreateInstance(worldType, true);
            Patch(Required(soldierType, "TryGetWorld"), nameof(OldBirdWorld));

            // One open floor and nothing on the world mask: every sight ray is clear, so what the rows
            // measure is the decision, not the geometry.
            var round = Make("OldBirdRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            var manager = Make("OldBirdRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            Vector3 origin = new Vector3(820f, 0f, 820f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(origin + Vector3.down * .1f, Quaternion.identity, Vector3.one), size = new Vector3(40, .2f, 40), area = 0 }
            }, new Bounds(origin, new Vector3(45, 10, 45)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(data);

            var birdHost = Make("OldBird");
            birdHost.transform.position = origin + Vector3.forward * 8f;
            birdNet = birdHost.AddComponent<NetworkObject>();
            var bird = (EnemyAI)birdHost.AddComponent(typeof(FixtureRadMech));
            Check(bird is RadMechAI, "#874 N8: the stand-in is the shipped RadMechAI");
            oldBirdActor = bird;
            bird.ventAnimationFinished = true; bird.stunNormalizedTimer = -1f; bird.isEnemyDead = false;
            bird.inSpecialAnimation = false; bird.isOutside = true;
            bird.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(birdNet, 8801UL);
            AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(birdNet, true);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(bird, 8801UL);
            manager.SpawnedEnemies = new List<EnemyAI> { bird };

            EnemyAI Member(string name, int index, Vector3 at, byte equipment, ulong squad = Squad)
            {
                var go = Make(name);
                go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.forward));
                var member = (EnemyAI)go.AddComponent(soldierType);
                member.agent = go.AddComponent<NavMeshAgent>();
                member.agent.Warp(at);
                var navigator = Prop(member, "Navigator");
                Invoke(navigator, "Bind", member.agent);
                var net = member.GetComponent<NetworkObject>() ?? go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(8810 + index));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(8810 + index));
                Set(member, "_index", index);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                var spawn = Get(member, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "Equipment", equipment);
                Set(state, "SquadId", squad); Set(state, "MemberIndex", index);
                Set(spawn, "m_InternalValue", state);
                Set(member, "_combatController", null);
                Set(member, "_initialized", true);
                Set(member, "_transportLost", false);
                Set(member, "_raidRegroupUntil", -1f);
                member.isOutside = true; member.isEnemyDead = false; member.stunNormalizedTimer = -1f;
                // #1293 R1: the member's bit in the table's sight masks (RegisterMember's slot; the index here).
                AccessTools.Property(soldierType, "PerceptionSlot").SetValue(member, index);
                Invoke(navigator, "ApplySpawnMovement");
                oldBirdRoster.Add(member);
                return member;
            }
            var baton = Member("OldBirdBaton", 0, origin, 1);
            var rifle = Member("OldBirdRifle", 1, origin + Vector3.right * 3f, 2);
            var second = Member("OldBirdSecondRifle", 2, origin + Vector3.left * 3f, 2);
            // A rifle of ANOTHER squad, parked out of everything until the stomp row walks it in.
            var stranger = Member("OldBirdStrangerRifle", 3, origin + Vector3.left * 12f, 2, Squad + 1UL);
            Check((bool)Prop(baton, "UsesBaton") && !(bool)Prop(rifle, "UsesBaton") && !(bool)Prop(second, "UsesBaton")
                  && !(bool)Prop(stranger, "UsesBaton"),
                "#874 N8: the fixture squad is one baton and two rifles, beside one rifle of another squad");
            Physics.SyncTransforms();

            var reaction = Required(bridge, "SoldierReaction");
            var reactionTick = Required(soldierType, "TickMonsterReaction");
            var canConsider = Required(soldierType, "CanConsiderEnemy");
            var canSight = Required(soldierType, "CanSightEnemy");
            var perceive = Required(soldierType, "PerceiveServer");
            var findTarget = Required(soldierType, "TryFindCombatTarget");
            var tryGetRow = Required(worldType, "TryGet");
            var worldReset = Required(worldType, "Reset");
            var warningOpen = Required(threats, "WarningFireOpen");
            var observeDamage = Required(threats, "ObserveDamageAttempt");
            var gaveUp = Required(threats, "GaveUpOn");
            var beginFiring = Required(controllerType, "BeginFiring");
            var isValidEnemy = Required(controllerType, "IsValidEnemy");
            // #1305 H (C4): the reaction is the squad pass's (ObserveMonsterReactionServer), computed here
            // from a cleared contact so that it begins (resolved by name: the base DLL has no such call and
            // fails these rows). The evade's kind is Evade.
            var observeReaction = AccessTools.Method(soldierType, "ObserveMonsterReactionServer");
            const string evadeKind = "Evade";
            void React(EnemyAI member)
            {
                Set(member, "_monsterReaction", null);
                observeReaction?.Invoke(member, null);
            }
            EnemyAI Reacts(EnemyAI member, out bool watch)
            {
                var args = new object[] { member, false };
                var got = (EnemyAI)reaction.Invoke(null, args);
                watch = (bool)args[1];
                return got;
            }
            bool Considers(EnemyAI member) => (bool)canConsider.Invoke(member, new object[] { bird });
            bool Open(EnemyAI member) => (bool)warningOpen.Invoke(null, new object[] { bird, member });
            string Selected(EnemyAI member) => Prop(member, "SelectedBehaviour").ToString();
            float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }
            // #1293 R1: the member's own look at the world (the director pass's per-member half) on a
            // table holding nothing else, then what it holds and what the acquisition takes from it.
            void Look(EnemyAI member)
            {
                worldReset.Invoke(oldBirdWorld, null);
                perceive.Invoke(member, new object[] { oldBirdWorld, Time.time });
            }
            bool Sighted(EnemyAI member, EnemyAI enemy)
            {
                var args = new object[] { enemy.NetworkObjectId, null };
                return (bool)tryGetRow.Invoke(oldBirdWorld, args) && Get(args[1], "Source").ToString() == "Saw"
                    && (bool)Invoke(args[1], "SeenByMember", (int)Prop(member, "PerceptionSlot"));
            }
            EnemyAI Target(EnemyAI member)
            {
                var args = new object[] { null, null };
                return (bool)findTarget.Invoke(member, args) ? args[1] as EnemyAI : null;
            }
            string Named(object contact) => contact is EnemyAI named ? named.name : "none";
            void Weapon(EnemyAI member, string state)
            {
                var variable = AccessTools.Field(soldierType, "_weaponState").GetValue(member);
                object snapshot = AccessTools.Method(snapshotType, "CreateReady").Invoke(null, new object[] { 18, 0 });
                AccessTools.Field(snapshotType, "State").SetValue(snapshot, Enum.Parse(weaponStateType, state));
                AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, snapshot);
            }
            // The production evade arm, with its reaction begun: the reaction picks the contact and
            // the evade's re-target issues the retreat.
            void Flees(EnemyAI member, string who)
            {
                oldBirdGoals = 0; oldBirdIssuer = null;
                React(member);
                Check((bool)reactionTick.Invoke(member, null),
                    $"#874 N8: the {who}'s reaction poll takes the think for the Old Bird");
                float before = Flat(member.transform.position, bird.transform.position);
                float after = Flat(oldBirdGoal, bird.transform.position);
                Check(oldBirdGoals == 1 && oldBirdIssuer == "order:MonsterRetreat" && after > before + 3f,
                    $"#874 N8: the {who} is sent to a retreat point AWAY from the Old Bird through the existing monster "
                    + $"retreat: goals={oldBirdGoals}, issuer={oldBirdIssuer ?? "none"}, {before:0.0} m -> {after:0.0} m");
                Check(Selected(member) == evadeKind,
                    $"#874 N8: and commits the evade behaviour, selected={Selected(member)}");
            }

            // OLD_BIRD_CLASS.
            var describeArgs = new object[] { bird, null, null, null };
            Check((bool)Required(threats, "DescribeClass").Invoke(null, describeArgs), "#874 N8: DescribeClass answers for a live Old Bird");
            object birdClass = describeArgs[2];
            float range = (float)AccessTools.Field(combatPolicy, "MonsterReactionRange").GetValue(null);
            float cone = (float)AccessTools.Field(combatPolicy, "MonsterReactionConeDegrees").GetValue(null);
            Check((bool)Get(birdClass, "EngagementRefused") && !(bool)Get(birdClass, "WeaponsExcluded")
                  && (float)Get(birdClass, "ReactionRange") == range && (float)Get(birdClass, "ReactionConeDegrees") == cone
                  && !(bool)Get(birdClass, "ReactionIsWatch"),
                $"#874 N8 OLD_BIRD_CLASS: an Old Bird is refused but not weapons-excluded (so it stays seen) and carries the "
                + $"{range:0} m / {cone:0} deg evade band: refused={Get(birdClass, "EngagementRefused")} excluded={Get(birdClass, "WeaponsExcluded")} "
                + $"range={Get(birdClass, "ReactionRange")} cone={Get(birdClass, "ReactionConeDegrees")} watch={Get(birdClass, "ReactionIsWatch")}");

            // BATON_FLEES.
            Check(ReferenceEquals(Reacts(baton, out bool batonWatch), bird) && !batonWatch,
                "#874 N8 BATON_FLEES: a baton member that sees an Old Bird 8 m away is answered with the evade, not a watch");
            Check(!Open(baton) && !Considers(baton),
                "#874 N8 BATON_FLEES: a baton member has no warning fire and its acquisition never takes an Old Bird");
            Invoke(baton, "ReceiveMonsterAlertOrder", bird);
            Check(!(bool)Prop(baton, "HasMonsterAlertOrder"),
                "#874 N8 BATON_FLEES: and a squad order to close on it is refused");
            Flees(baton, "baton member");
            Check(!(bool)Prop(baton, "BatonCommitted"), "#874 N8 BATON_FLEES: the baton is never drawn or swung at an Old Bird");

            // RIFLE_WARNING.
            var controller = Activator.CreateInstance(controllerType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { rifle }, null);
            Set(rifle, "_combatController", controller);
            Weapon(rifle, "Ready");
            Check(Reacts(rifle, out _) == null && Open(rifle) && Considers(rifle),
                "#874 N8 RIFLE_WARNING: a rifle with its warning left is not sent away and its acquisition may take the Old Bird");
            Look(rifle);
            EnemyAI warningTarget = Target(rifle);
            bool warningSighted = Sighted(rifle, bird);
            worldReset.Invoke(oldBirdWorld, null);
            Check(warningSighted && ReferenceEquals(warningTarget, bird),
                "#874 N8 RIFLE_WARNING: the rifle's own eyes put the Old Bird in the squad table and its acquisition takes it as its "
                + $"target (#1293 R1: the perception pass is the vision scan): sighted={warningSighted}, target={Named(warningTarget)}");

            // WARNING_YIELDS. An attackable crawler FARTHER away than the Old Bird still wins the acquisition,
            // and takes the rifle off a held Old Bird inside the sticky window. #1233 S6 (rule 5): the
            // crawler is D4's "reachable aggressive Crawler" - it carries the vanilla hittable shape a
            // real Crawler has and holds a pursuit lease on this rifle (it is hunting him), which is
            // what the engagement gate admits; a bodiless crawler seen at 11 m would be a sighting.
            var crawler = (EnemyAI)Make("OldBirdCrawler").AddComponent(typeof(FixtureCrawler));
            crawler.transform.position = rifle.transform.position + Vector3.forward * 11f;
            crawler.ventAnimationFinished = true; crawler.stunNormalizedTimer = -1f; crawler.isEnemyDead = false;
            crawler.inSpecialAnimation = false; crawler.isOutside = true;
            crawler.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            var crawlerBody = Make("OldBirdCrawlerBody"); crawlerBody.layer = 19; crawlerBody.transform.SetParent(crawler.transform, false);
            var crawlerCapsule = crawlerBody.AddComponent<CapsuleCollider>(); crawlerCapsule.isTrigger = true; crawlerCapsule.height = 2f; crawlerCapsule.center = Vector3.up;
            crawlerBody.AddComponent<FixtureCollision>().mainScript = crawler;
            var crawlerPursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
            var crawlerLease = Activator.CreateInstance(bridge.GetNestedType("Pursuit", BindingFlags.NonPublic), true);
            AccessTools.Field(crawlerLease.GetType(), "Soldier").SetValue(crawlerLease, rifle);
            AccessTools.Field(crawlerLease.GetType(), "Expires").SetValue(crawlerLease, Time.time + 30f);
            crawlerPursuits[crawler] = crawlerLease;
            // #1293 R1: the squad table keys the crawler's row by its NetworkObjectId.
            var crawlerNet = crawler.gameObject.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(crawlerNet, 8802UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(crawler, 8802UL);
            manager.SpawnedEnemies.Add(crawler);
            Physics.SyncTransforms();
            float birdRange = Flat(rifle.transform.position, bird.transform.position);
            float crawlerRange = Flat(rifle.transform.position, crawler.transform.position);
            Look(rifle);
            EnemyAI yieldTarget = Target(rifle);
            bool birdSighted = Sighted(rifle, bird), crawlerSighted = Sighted(rifle, crawler);
            worldReset.Invoke(oldBirdWorld, null);
            Check(Open(rifle) && birdRange < crawlerRange && ReferenceEquals(yieldTarget, crawler) && birdSighted && crawlerSighted,
                $"#874 N8 WARNING_YIELDS: with its warning open, the rifle's acquisition takes the attackable crawler at "
                + $"{crawlerRange:0.0} m over the Old Bird at {birdRange:0.0} m, and its eyes hold both in the squad table: "
                + $"target={Named(yieldTarget)}, birdSighted={birdSighted}, crawlerSighted={crawlerSighted}");
            var selectTarget = Required(controllerType, "SelectTarget");
            selectTarget.Invoke(controller, new object[] { null, bird, false });
            Check(ReferenceEquals(Prop(controller, "CurrentEnemyTarget"), bird),
                "#874 N8 WARNING_YIELDS: the rifle holds the Old Bird for its warning");
            selectTarget.Invoke(controller, new object[] { null, crawler, false });
            Check(ReferenceEquals(Prop(controller, "CurrentEnemyTarget"), crawler),
                "#874 N8 WARNING_YIELDS: an attackable crawler selected inside the sticky window takes the rifle off the Old Bird");
            manager.SpawnedEnemies.Remove(crawler);
            crawlerPursuits.Remove(crawler);
            crawler.gameObject.SetActive(false);
            Set(controller, "_enemyTarget", bird);
            oldBirdShots = 0;
            int bursts = 0;
            // Every aimed burst the controller commits goes through BeginFiring, and it only gets
            // there with a target IsValidEnemy passes (the aim point, the fire gate and the stray-round
            // gate all ask it). A burst is modelled as committed, then finished.
            while (bursts < 5 && (bool)isValidEnemy.Invoke(controller, new object[] { bird }))
            {
                Weapon(rifle, "Ready");
                beginFiring.Invoke(controller, new object[] { 10f });
                bursts++;
                Check((bool)isValidEnemy.Invoke(controller, new object[] { bird }),
                    $"#874 N8 RIFLE_WARNING: burst {bursts} stays a valid target while it is in flight, so the evade never cuts it");
                Weapon(rifle, "Recovering");
            }
            Check(bursts == 2 && oldBirdShots == 2,
                $"#874 N8 RIFLE_WARNING: the rifle commits exactly two bursts at the Old Bird: bursts={bursts}, fire animations={oldBirdShots}");
            Check(!Open(rifle) && !Considers(rifle),
                "#874 N8 RIFLE_WARNING: spent, the warning closes and the acquisition refuses the Old Bird");
            Required(controllerType, "EngageEnemy").Invoke(controller, new object[] { bird });
            Check(oldBirdShots == 2, "#874 N8 RIFLE_WARNING: an engage order for it commits nothing more");
            Check(ReferenceEquals(Reacts(rifle, out _), bird),
                "#874 N8 RIFLE_WARNING: and the reaction poll now evades it, as it does for the baton member");
            // Up to six futile rounds were booked on it; none may make it invisible.
            for (int round_ = 0; round_ < 6; round_++)
                observeDamage.Invoke(null, new object[] { bird, 20, 20, "rifle" });
            Look(rifle);
            EnemyAI spentTarget = Target(rifle);
            bool spentSighted = Sighted(rifle, bird);
            worldReset.Invoke(oldBirdWorld, null);
            Check(!(bool)gaveUp.Invoke(null, new object[] { bird }) && (bool)canSight.Invoke(rifle, new object[] { bird })
                  && spentTarget == null && spentSighted,
                "#874 N8 RIFLE_WARNING: after its warning the rifle still SEES the Old Bird and keeps it in the squad table, but takes "
                + "no target - futile rounds never give it up into the weapons exclusion that would blind the sight gate: "
                + $"target={Named(spentTarget)}, sighted={spentSighted}");

            // RIFLE_FLEES_ON_STOMP.
            Check(Open(second) && Reacts(second, out _) == null,
                "#874 N8 RIFLE_FLEES_ON_STOMP: a squadmate rifle that has not fired still has its warning");
            baton.transform.position = bird.transform.position + Vector3.back * 3f;
            baton.agent.Warp(baton.transform.position);
            stranger.transform.position = bird.transform.position + Vector3.right * 4f;
            stranger.agent.Warp(stranger.transform.position);
            Physics.SyncTransforms();
            Check(Open(stranger), "#874 N8 RIFLE_FLEES_ON_STOMP: the other squad's rifle has its own warning before the stomp");
            // The association gunfire writes (SignalSoldierThreat / ForceAggro): the RIFLE that fired,
            // 8.5 m away and out of the stomp's reach.
            targets = (IDictionary)AccessTools.Field(monsterRegistry, "Targets").GetValue(null);
            var targetStateType = monsterRegistry.GetNestedType("TargetState", BindingFlags.NonPublic);
            var association = Activator.CreateInstance(targetStateType, true);
            AccessTools.Field(targetStateType, "Soldier").SetValue(association, rifle);
            // #1293 R5: the ledger holds only the member; the Old Bird is its own table row's NativeVisibleThreat.
            targets[bird] = association;
            hitCount = 0; lastVictim = null;
            // #1305 H (C4): a stale contact the hit's immediate recompute must replace.
            Set(baton, "_monsterReaction", stranger);
            Required(monsterRegistry, "NotifyRadMechStomp").Invoke(null, new object[] { bird });
            Check(hitCount == 1 && ReferenceEquals(lastVictim, baton),
                $"#874 N8 RIFLE_FLEES_ON_STOMP: with the Old Bird associated to a rifle out of reach, the stomp still lands on "
                + $"the baton member under the foot: hits={hitCount}, victim={(lastVictim != null ? lastVictim.name : "none")}");
            Check(!ReferenceEquals(Get(baton, "_monsterReaction"), stranger) && ReferenceEquals(Get(baton, "_monsterReaction"), Reacts(baton, out _)),
                "#874 N8 RIFLE_FLEES_ON_STOMP: the member that was hit re-reads its reaction at once (#1305 H)");
            Check(!Open(second) && !Considers(second) && ReferenceEquals(Reacts(second, out _), bird),
                "#874 N8 RIFLE_FLEES_ON_STOMP: one attack on a squadmate closes the squad's warning fire - the rifle that "
                + "never fired no longer takes the Old Bird and is answered with the evade");
            Check(!Open(stranger) && ReferenceEquals(Reacts(stranger, out _), bird),
                "#874 N8 RIFLE_FLEES_ON_STOMP: and a stomp inside the reach of ANOTHER squad's rifle closes that squad's warning "
                + "too, although the damage went to somebody else");
            Flees(second, "unfired rifle");

            // ROUND_RESET.
            targets.Remove(bird);
            Required(monsterRegistry, "Reset").Invoke(null, null);
            Check(Open(second) && Open(rifle),
                "#874 N8 ROUND_RESET: the monster registry's round reset reopens every member's warning budget");
            Debug.Log("PASS #874 N8 Old Bird: refused-but-seen class with its evade band; a baton member flees it and never draws; "
                + "a rifle fires exactly two bursts, then evades it and still sees it; a farther attackable contact wins over "
                + "the warning; a stomp lands under the foot whoever the Old Bird is associated with and closes the warning of "
                + "every squad in reach, so an unfired rifle flees; the round reset reopens the budget.");

            // #1262 P4 (acceptance 1): the Forest Keeper, canBeStunned false. A baton cannot END its attack
            // (a stun is what releases a capture), so a baton member evades it - faced while backing off -
            // and is never elected to rescue from it; a rifle takes it as an ordinary target. Fresh members
            // on the same floor, with the Old Bird off the roster so the keeper is the one contact.
            {
                var diagnostics = assembly.GetType(ns + "BlacksiteDiagnostics", true);
                var diagnosticsOn = AccessTools.PropertyGetter(diagnostics, "Enabled");
                if (diagnosticsOn == null) throw new Exception("#1262 P4: BlacksiteDiagnostics.Enabled is missing - the keeper lines cannot be read.");
                Patch(diagnosticsOn, nameof(True));
                Patch(Required(diagnostics, "Log"), nameof(KeeperLog));
                Patch(Required(soldierType, "DropCarriedDriveServer"), nameof(Skip));
                Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
                keeperLines.Clear();
                manager.SpawnedEnemies.Remove(bird);
                Vector3 keeperAt = origin + Vector3.back * 12f;
                var keeperHost = Make("KeeperGiant");
                keeperHost.transform.SetPositionAndRotation(keeperAt, Quaternion.LookRotation(Vector3.left));
                var keeper = (EnemyAI)keeperHost.AddComponent(typeof(FixtureGiant));
                // #1293 R1: the squad table keys the keeper's row by its NetworkObjectId.
                var keeperNet = keeperHost.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(keeperNet, 8803UL);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(keeper, 8803UL);
                Check(keeper is ForestGiantAI, "#1262 P4: the stand-in is the shipped ForestGiantAI");
                keeper.ventAnimationFinished = true; keeper.stunNormalizedTimer = -1f; keeper.isEnemyDead = false;
                keeper.inSpecialAnimation = false; keeper.isOutside = true;
                // Already in its chase state, so the lease's SetState(1) has nothing to switch.
                keeper.currentBehaviourStateIndex = 1;
                keeper.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                keeper.enemyType = ScriptableObject.CreateInstance<EnemyType>(); keeper.enemyType.enemyName = "KeeperGiant";
                keeper.enemyType.canBeStunned = false;
                keeper.creatureAnimator = keeperHost.AddComponent<Animator>();
                ((ForestGiantAI)keeper).holdPlayerPoint = Make("KeeperGrip").transform;
                ((ForestGiantAI)keeper).holdPlayerPoint.position = keeperAt + Vector3.up * 4f;
                // The vanilla hittable shape (a trigger on the Enemies layer with EnemyAICollisionDetect),
                // so the rescue control below can only be refused by the stun immunity, never the body.
                var keeperBody = Make("KeeperGiantBody"); keeperBody.layer = 19; keeperBody.transform.SetParent(keeper.transform, false);
                var keeperCapsule = keeperBody.AddComponent<CapsuleCollider>();
                keeperCapsule.isTrigger = true; keeperCapsule.radius = 1f; keeperCapsule.height = 4f; keeperCapsule.center = Vector3.up * 2f;
                keeperBody.AddComponent<FixtureCollision>().mainScript = keeper;
                manager.SpawnedEnemies.Add(keeper);
                // The baton faces +Z with the keeper square on its right: 90 degrees of yaw to close.
                var keeperBaton = Member("KeeperBaton", 4, keeperAt + Vector3.left * 6f, 1);
                var keeperRifle = Member("KeeperRifle", 5, keeperAt + Vector3.right * 6f, 2);
                var keeperHeld = Member("KeeperHeld", 6, keeperAt + Vector3.back * 3f, 1);
                var keeperNear = Member("KeeperNear", 7, keeperAt + new Vector3(-3f, 0f, -3f), 1);
                foreach (var member in new[] { keeperBaton, keeperRifle, keeperHeld, keeperNear }) Call(bridge, "Register", member);
                Physics.SyncTransforms();

                // The class: attackable, not refused, NOT stunnable, reacted to at the one default band.
                var describeKeeper = new object[] { keeper, null, null, null };
                Check((bool)Required(threats, "DescribeClass").Invoke(null, describeKeeper), "#1262 P4: DescribeClass answers for a live keeper");
                object keeperClass = describeKeeper[2];
                float monsterRange = (float)AccessTools.Field(combatPolicy, "MonsterReactionRange").GetValue(null);
                Check(!(bool)Get(keeperClass, "Stunnable") && !(bool)Get(keeperClass, "WeaponsExcluded") && !(bool)Get(keeperClass, "EngagementRefused")
                      && (float)Get(keeperClass, "ReactionRange") == monsterRange && Get(keeperClass, "Profile").ToString() == "Giant",
                    $"#1262 P4 keeper class: a Forest Keeper is a Giant the weapons may hit and cannot stun, reacted to at MonsterReactionRange "
                    + $"({monsterRange:0} m): stunnable={Get(keeperClass, "Stunnable")} excluded={Get(keeperClass, "WeaponsExcluded")} "
                    + $"refused={Get(keeperClass, "EngagementRefused")} range={Get(keeperClass, "ReactionRange")} profile={Get(keeperClass, "Profile")}");

                // The baton: acquired, it is told to evade and turned to face the keeper (the 0.5 s FacePoint).
                string AcquireLine(EnemyAI member) => keeperLines.FirstOrDefault(l =>
                    l.StartsWith("[UAT][Monster] acquire type=" + keeper.GetType().Name + ", member=" + Prop(member, "MemberIndex") + ",", StringComparison.Ordinal));
                bool facedBefore = (bool)Get(keeperBaton, "_hasFacingTarget");
                Call(bridge, "Acquire", keeper, keeperBaton);
                string batonLine = AcquireLine(keeperBaton);
                Check(batonLine != null && batonLine.Contains("intent=Evade, reason=unstunnable"),
                    "#1262 P4 keeper: a baton member acquired by a keeper is told to evade it because its baton cannot stun it: "
                    + (batonLine ?? "no acquire line in [" + string.Join(" / ", keeperLines) + "]"));
                var faceAt = (Vector3)Get(keeperBaton, "_facingTarget");
                Check(!facedBefore && (bool)Get(keeperBaton, "_hasFacingTarget") && Vector3.Distance(faceAt, keeper.transform.position) < .5f,
                    $"#1262 P4 keeper: the acquisition itself turns the member to face the keeper: before={facedBefore}, "
                    + $"target={Get(keeperBaton, "_hasFacingTarget")} at {Vector3.Distance(faceAt, keeper.transform.position):0.00} m from it");
                Check(ReferenceEquals(Reacts(keeperBaton, out bool keeperWatch), keeper) && !keeperWatch,
                    "#1262 P4 keeper: the reaction poll answers the baton member with the keeper as an evade, not a watch");
                Vector3 toKeeper = keeper.transform.position - keeperBaton.transform.position; toKeeper.y = 0f;
                float yawNeeded = Vector3.Angle(Vector3.ProjectOnPlane(keeperBaton.transform.forward, Vector3.up), toKeeper);
                float keeperBefore = Flat(keeperBaton.transform.position, keeper.transform.position);
                oldBirdGoals = 0; oldBirdIssuer = null;
                React(keeperBaton);
                Check((bool)reactionTick.Invoke(keeperBaton, null), "#1262 P4 keeper: the baton member's reaction poll takes the think for the keeper");
                float keeperAfter = Flat(oldBirdGoal, keeper.transform.position);
                Check(oldBirdGoals == 1 && oldBirdIssuer == "order:MonsterRetreat" && keeperAfter > keeperBefore + 3f && Selected(keeperBaton) == evadeKind,
                    $"#1262 P4 keeper: the baton member backs off through the monster retreat and commits the evade: goals={oldBirdGoals}, "
                    + $"issuer={oldBirdIssuer ?? "none"}, {keeperBefore:0.0} m -> {keeperAfter:0.0} m, selected={Selected(keeperBaton)}");
                float yawError = (float)Get(keeperBaton, "_facingYawError");
                int yawFrame = (int)Get(keeperBaton, "_facingYawFrame");
                Check(yawFrame == Time.frameCount && Mathf.Abs(Mathf.Abs(yawError) - yawNeeded) <= 1f,
                    $"#1262 P4 keeper: the evade arm faces the keeper while backing off - it asked this frame for the whole "
                    + $"{yawNeeded:0.0} deg between the member's forward and the keeper (asked {yawError:0.0}, frame {yawFrame} vs {Time.frameCount}); "
                    + "at 300 deg/s any yaw, at most 180 deg, is closed in 180 / 300 = 0.6 s < 1 s");

                // The rifle: the same keeper acquired by a rifle is an ordinary target.
                Call(bridge, "Release", keeper);
                Call(bridge, "Acquire", keeper, keeperRifle);
                string rifleLine = AcquireLine(keeperRifle);
                var attackableBy = Required(threats, "IsAttackableBy");
                bool rifleConsiders = (bool)canConsider.Invoke(keeperRifle, new object[] { keeper });
                bool batonConsiders = (bool)canConsider.Invoke(keeperBaton, new object[] { keeper });
                bool batonMay = (bool)attackableBy.Invoke(null, new object[] { keeper, keeperBaton });
                bool rifleMay = (bool)attackableBy.Invoke(null, new object[] { keeper, keeperRifle });
                Check(rifleLine != null && rifleLine.Contains("intent=Engage, reason=attackable") && rifleConsiders && !batonConsiders && !batonMay && rifleMay,
                    $"#1262 P4 keeper: a rifle acquired by the keeper engages it and may acquire it, the baton may not: "
                    + $"line={rifleLine ?? "none"}, rifleConsiders={rifleConsiders}, batonConsiders={batonConsiders}, "
                    + $"IsAttackableBy(baton)={batonMay}, IsAttackableBy(rifle)={rifleMay}");

                // keeper-order (#1262 P4): an order is an instruction to CLOSE, so the baton refuses one onto a
                // keeper and never converges on it; the rifle, whose weapon stops it, takes the same order.
                Invoke(keeperBaton, "ReceiveMonsterAlertOrder", keeper);
                Check(!(bool)Prop(keeperBaton, "HasMonsterAlertOrder"), "#1262 P4 keeper-order: a baton member ordered onto a keeper refuses the order");
                string converge = Invoke(keeperBaton, "ConvergeOnOrderedContact", keeper).ToString();
                Check(converge == "NoTarget", "#1262 P4 keeper-order: and never converges on it: readiness=" + converge);
                Invoke(keeperRifle, "ReceiveMonsterAlertOrder", keeper);
                Check((bool)Prop(keeperRifle, "HasMonsterAlertOrder"), "#1262 P4 keeper-order: a rifle member ordered onto the same keeper accepts the order");
                Debug.Log("PASS #1262 P4 keeper-order: a baton member refuses an order onto a keeper and never converges on it; a rifle accepts the same order.");

                // keeper-track (#1262 P4 follow-up; #1293 R1): the squad knows the keeper as ONE Saw row in its
                // table, written here as both members' own sightings of it. What one member knows the squad
                // knows; what differs is what each member does with the row.
                {
                    var worldClass = assembly.GetType(ns + "BlacksiteWorldClass", true);
                    var saw = Required(worldType, "Saw");
                    worldReset.Invoke(oldBirdWorld, null);
                    foreach (var member in new[] { keeperBaton, keeperRifle })
                        saw.Invoke(oldBirdWorld, new object[] { keeper.NetworkObjectId, keeper, Enum.Parse(worldClass, "Monster"),
                            keeper.transform.position, keeper.isOutside, member.NetworkObjectId, (int)Prop(member, "PerceptionSlot"), Time.time });
                    var batonAlert = AccessTools.PropertyGetter(soldierType, "BatonAlertIsLive");
                    if (batonAlert == null) throw new Exception("#1262 P4 keeper-track: BlacksiteSoldierAI.BatonAlertIsLive is missing.");

                    // No pre-draw: the keeper's Saw row sits inside ThreatRadius of the baton, and the
                    // contact behind it is one its weapon cannot stop. The control flips the keeper stunnable
                    // for one read, so the refusal is the stun immunity and not the radius or the row.
                    float threatRadius = (float)AccessTools.Field(combatPolicy, "ThreatRadius").GetValue(null);
                    float batonRange = Vector3.Distance(keeperBaton.transform.position, keeper.transform.position);
                    Check(batonRange <= threatRadius,
                        $"#1262 P4 keeper-track setup: the baton stands {batonRange:0.0} m from the keeper, inside the {threatRadius:0.0} m threat radius");
                    bool alert = (bool)batonAlert.Invoke(keeperBaton, null);
                    keeper.enemyType.canBeStunned = true;
                    bool controlAlert = (bool)batonAlert.Invoke(keeperBaton, null);
                    keeper.enemyType.canBeStunned = false;
                    Check(!alert, "#1262 P4 keeper-track: a baton whose squad table holds a keeper's Saw row inside ThreatRadius does not pre-draw");
                    Check(controlAlert,
                        "#1262 P4 keeper-track control: the same row with a stunnable monster pre-draws the baton (#1293 R1: BatonAlertIsLive "
                        + "reads the squad's Saw Monster rows)");

                    // The acquisition: nothing in view (the keeper leaves the round's roster for this read), so
                    // the squad's row is the only source. The rifle's engagement gate is admitted by the
                    // production pursuit lease the rifle acquisition row above left on the keeper - Hunts.
                    var keeperPursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
                    Check(keeperPursuits.Contains(keeper) && ReferenceEquals(Get(keeperPursuits[keeper], "Soldier"), keeperRifle),
                        "#1262 P4 keeper-track setup: the keeper still holds the pursuit lease on the rifle its acquisition opened");
                    manager.SpawnedEnemies.Remove(keeper);
                    EnemyAI batonTarget = Target(keeperBaton);
                    EnemyAI rifleTarget = Target(keeperRifle);
                    manager.SpawnedEnemies.Add(keeper);
                    worldReset.Invoke(oldBirdWorld, null);
                    Check(batonTarget == null,
                        $"#1262 P4 keeper-track: the baton's acquisition takes no target from the squad's keeper row: target={Named(batonTarget)}");
                    Check(ReferenceEquals(rifleTarget, keeper),
                        $"#1262 P4 keeper-track: the rifle's acquisition takes the keeper from the same row: target={Named(rifleTarget)}");
                    Debug.Log("PASS #1262 P4 keeper-track: the squad's one keeper row is a rifle's target and never a baton's (no target, no pre-draw).");
                }

                // Rescue: a keeper holding a baton squadmate is nobody's rescue, because no baton can stun it.
                var keeperCaptures = (IDictionary)AccessTools.Field(bridge, "Captures").GetValue(null);
                Call(bridge, "ApplyEvent", keeper, keeperHeld, Enum.Parse(bridge.GetNestedType("Event", BindingFlags.NonPublic), "GiantGrab"));
                Check(keeperCaptures.Contains(keeper) && (bool)Get(keeperHeld, "_monsterCaptured"), "#1262 P4 keeper setup: the keeper holds a baton squadmate");
                var rescueContact = Required(soldierType, "TryGetRescueContact");
                object RescueCaptor(EnemyAI member)
                {
                    var args = new object[] { null, null };
                    return (bool)rescueContact.Invoke(member, args) ? args[1] : null;
                }
                keeperLines.Clear();
                object batonRescue = RescueCaptor(keeperBaton), nearRescue = RescueCaptor(keeperNear);
                var assigns = keeperLines.Where(l => l.StartsWith("[UAT][Rescue] assign", StringComparison.Ordinal)).ToList();
                Check(batonRescue == null && nearRescue == null && assigns.Count == 0,
                    $"#1262 P4 keeper: no baton member inside the rescue radius is elected to rescue from a keeper and no assign line is "
                    + $"written: baton={batonRescue != null}, near={nearRescue != null}, lines=[{string.Join(" / ", assigns)}]");
                // The control: the same capture, members and geometry with a STUNNABLE captor elect the closer
                // baton, so the refusal above is the stun immunity and not the radius, the body or the route.
                keeper.enemyType.canBeStunned = true;
                object controlRescue = RescueCaptor(keeperNear);
                keeper.enemyType.canBeStunned = false;
                Check(ReferenceEquals(controlRescue, keeper),
                    "#1262 P4 keeper control: the same capture with a stunnable captor elects the closer baton member");
                Check(RescueCaptor(keeperNear) == null && RescueCaptor(keeperBaton) == null,
                    "#1262 P4 keeper: and once the captor cannot be stunned again, nobody keeps the rescue");
                Call(bridge, "EndCapture", keeper, true);
                Call(bridge, "Release", keeper);
                Check(!keeperCaptures.Contains(keeper) && !(bool)Get(keeperHeld, "_monsterCaptured"), "#1262 P4 keeper: the capture is released");
                Debug.Log("PASS #1262 P4 keeper: baton Evade/unstunnable + face, rifle Engage/attackable, no rescue from a keeper.");
            }
        }
        finally
        {
            if (targets != null && oldBirdActor != null) targets.Remove(oldBirdActor);
            oldBirdRoster.Clear(); oldBirdScratch?.Clear();
            if (birdNet != null) AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(birdNet, false);
            AccessTools.Method(threats, "ResetWarningFire")?.Invoke(null, null);
            AccessTools.Method(threats, "ResetFutileDamage")?.Invoke(null, null);
            // #1262 P4: the keeper rows registered members and a capture with the vanilla-monster bridge.
            try { Call(bridge, "Reset"); } catch { }
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove(); if (data != null) UnityEngine.Object.DestroyImmediate(data);
            oldBirdActor = null; oldBirdWorld = null;
            harmony.UnpatchSelf();
        }
    }

    // ================= #874 F09: the PHYSICAL Coil-Head encounter =========================
    //
    // What the rows above establish is the helper surface: they call Contact() directly and count a
    // substituted HitEnemy. That is useful and it is not lethality. This block drives the whole
    // chain the reported encounter needs and that nothing has ever executed:
    //
    //   watched -> the last real observer stops seeing it -> native pursuit in behaviour state 1
    //   -> a REAL EnemyAICollisionDetect.OnTriggerStay between the authored soldier hit capsule and
    //   the Coil-Head's collider -> BlacksiteSoldierAI.OnCollideWithEnemy -> Contact ->
    //   ApplyVanillaMonsterDamage -> the production HitEnemy/ApplyDamageServer -> the replicated
    //   health number -> KillEnemy -> corpse cleanup.
    //
    // Nothing on that chain is substituted. HitEnemy is NOT patched here, the soldier is the actual
    // bundled prefab wired by the production ContractAssetLoader.EnsureSoldierHitDetection and
    // BlacksiteSoldierAI.EnsureHitDetectionWired, the installed game's shipped layer-collision
    // matrix is applied before any overlap (this editor project lets every layer collide with every
    // layer, which would be a false pass), and Unity's own physics delivers the trigger callback.
    //
    // Declared boundaries, all of them network delivery or presentation, none of them an
    // observation, contact, damage or death decision:
    //   * NetworkObject spawn. The replicated spawn-state applier is subscribed by hand exactly as
    //     OnNetworkSpawn subscribes it, so the production death transition still runs.
    //   * SetCoilheadOnCooldownClientRpc delivery: an unspawned actor has no NetworkManager, so the
    //     installed RPC body returns before its own field writes. The prefix below performs those
    //     writes and nothing else.
    //   * EnemyAI.Update (the interval scheduler and remote-position interpolation). DoAIInterval is
    //     driven explicitly on the native AIIntervalTime cadence instead, so SpringManAI's own
    //     Update - the observer hysteresis, hitPlayerTimer, timeSpentMoving and the cooldown entry -
    //     runs untouched on every real frame.
    //   * EnemyAI.StartSearch/StopSearch (needs a generated interior's AI nodes), EnemyAI.KillEnemy
    //     (vanilla corpse audio and agent teardown; BlacksiteSoldierAI.KillEnemy sets isEnemyDead
    //     itself), squad fan-out, pose flags, lifecycle presentation and audio.
    //
    // Not provable here, and reported as a live gate rather than asserted: whether the SHIPPED
    // Coil-Head prefab's NavMeshAgent avoidance lets it press its collider into a soldier's hit
    // capsule in a real interior. The travel row proves the lease closes the distance; the contact
    // rows place the pair in contact and measure what physics then does.
    private static int coilContacts;
    private static EnemyAI damageVictim;
    private static readonly List<float> damageTimes = new List<float>();
    private static readonly List<int> damageRaws = new List<int>();
    // #1293 R5 A1a: when the coil's collider first reached the prey, so time-to-death is measured from contact.
    private static float firstPreyContactAt = -1f;
    private static void RecordContact(EnemyAI __instance, EnemyAI collidedEnemy)
    {
        if (!(collidedEnemy is SpringManAI)) return;
        coilContacts++;
        if (__instance == damageVictim && firstPreyContactAt < 0f) firstPreyContactAt = Time.time;
    }
    // #1293 R5: the [UAT] lines the A1 rows read, captured only while a row opens the window.
    private static bool coilDiagnostics;
    private static readonly List<string> coilLines = new List<string>();
    private static bool CoilDiagnosticsOn(ref bool __result) { if (!coilDiagnostics) return true; __result = true; return false; }
    private static bool CoilLog(string area, string message)
    { if (!coilDiagnostics) return true; coilLines.Add("[UAT][" + area + "] " + message); return false; }
    private static void RecordDamage(EnemyAI __instance, EnemyAI attacker, int rawDamage)
    { if (__instance == damageVictim && attacker is SpringManAI) { damageTimes.Add(Time.time); damageRaws.Add(rawDamage); } }
    // Installed v81 SpringManAI.SetCoilheadOnCooldownClientRpc, execute branch, transcribed because
    // its delivery cannot reach an unspawned actor. The enterCooldownSFX one-shot is presentation.
    private static bool Cooldown(SpringManAI __instance, bool setTrue)
    {
        __instance.timeSpentMoving = 0f;
        if (setTrue)
        {
            __instance.onCooldownPhase = 20f;
            Set(__instance, "setOnCooldown", true);
            Set(__instance, "inCooldownAnimation", true);
            __instance.SwitchToBehaviourStateOnLocalClient(0);
        }
        else
        {
            __instance.onCooldownPhase = 0f;
            Set(__instance, "setOnCooldown", false);
            __instance.timeAtLastCooldown = Time.realtimeSinceStartup;
        }
        return false;
    }

    public static async Task RunPhysicalCoilEncounter(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".coilPhysical");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var bridge = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var rigType = assembly.GetType(ns + "BlacksiteSoldierRigBinding", true);
        var combatType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance; var oldNetwork = GameNetworkManager.Instance; var oldManager = RoundManager.Instance;
        NavMeshDataInstance mesh = default; NavMeshData data = null;
        EnemyType soldierEnemyType = null;
        var savedIgnores = new bool[32, 32];
        bool matrixApplied = false;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix)
        { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteVanillaRosterChecks), prefix)); }
        void Post(MethodBase method, string postfix)
        { if (method != null) harmony.Patch(method, postfix: new HarmonyMethod(typeof(BlacksiteVanillaRosterChecks), postfix)); }
        try
        {
            // The generated fixture project ships no user tags, and the whole native dispatch is
            // other.CompareTag("Enemy") - which THROWS on an undefined tag rather than returning
            // false. Register it before anything touches a collider.
            if (!InternalEditorUtility.tags.Contains("Enemy")) InternalEditorUtility.AddTag("Enemy");
            Check(InternalEditorUtility.tags.Contains("Enemy"),
                "the Enemy tag must exist before a physical enemy-versus-enemy dispatch can be measured");

            // The installed game's own layer matrix, read out of globalgamemanagers by
            // BlacksiteBodySeparationChecks. Taken from there by reflection rather than copied: two
            // transcriptions of the shipped matrix is how one of them goes stale.
            var shipped = (uint[])AccessTools.Field(typeof(BlacksiteBodySeparationChecks), "ShippedMatrix").GetValue(null);
            Check(shipped != null && shipped.Length == 32, "the shipped collision matrix is available to the physical encounter");
            for (int i = 0; i < 32; i++)
                for (int j = 0; j < 32; j++)
                    savedIgnores[i, j] = Physics.GetIgnoreLayerCollision(i, j);
            matrixApplied = true;
            for (int i = 0; i < 32; i++)
                for (int j = i; j < 32; j++)
                    Physics.IgnoreLayerCollision(i, j, ((shipped[i] >> j) & 1u) == 0u);
            Check(!Physics.GetIgnoreLayerCollision(19, 19),
                "the shipped matrix must let Enemies collide with Enemies, which is the only route a "
                + "Coil-Head collider can reach a soldier's hit capsule");

            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                    Patch(AccessTools.Method(type, name), nameof(Skip));
            Patch(AccessTools.Method(bridge, "Authority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            // The installed base Start expects a spawned scene enemy. The scenario configures its
            // real agent, native strategy, collision and sight dependencies explicitly below.
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            Patch(AccessTools.Method(typeof(EnemyAI), "StartSearch"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "StopSearch"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "KillEnemy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(SpringManAI), nameof(SpringManAI.SetCoilheadOnCooldownClientRpc)), nameof(Cooldown));
            Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.PlayRandomClip)), nameof(Skip));
            foreach (var overload in typeof(AudioSource).GetMethods().Where(m => m.Name == "PlayOneShot"))
                Patch(overload, nameof(Skip));
            foreach (var name in new[] { "NotifyAttackedByEnemy", "DropCarriedDriveServer", "UpdatePoseFlagsServer",
                "ApplyLifecyclePresentation", "ApplyReactionVisual", "InterruptForStimulusServer", "BroadcastSquadStimulusServer" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            // The soldier decision loop is unreachable without a spawned NetworkObject - production
            // Update returns on its first line - so skipping it changes nothing and keeps the
            // per-frame unspawned-NetworkObject warning out of a thirty-second physics run.
            Patch(AccessTools.Method(soldierType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "LateUpdate"), nameof(Skip));
            Patch(AccessTools.Method(combatType, "TickServer"), nameof(Skip));
            Post(AccessTools.Method(soldierType, "OnCollideWithEnemy"), nameof(RecordContact));
            Post(AccessTools.Method(soldierType, "ApplyVanillaMonsterDamage"), nameof(RecordDamage));
            var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(CoilDiagnosticsOn));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CoilLog));
            foreach (string patchClass in new[] { "BlacksiteVanillaStrategyPatches", "BlacksiteVanillaUpdatePatches",
                "BlacksiteCoilObservationPatch", "BlacksiteCapturedPlayerCollisionPatches", "BlacksiteVanillaHitClockPatches" })
                harmony.CreateClassProcessor(assembly.GetType(ns + patchClass, true)).Patch();

            server = true;
            Call(bridge, "Reset");
            coilContacts = 0; damageTimes.Clear(); damageRaws.Clear(); damageVictim = null;
            coilDiagnostics = false; coilLines.Clear(); firstPreyContactAt = -1f;

            var round = Make("CoilPhysicalRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Soldier sight and enemy contact clearance use the installed enemy sight mask.
            round.collidersAndRoomMaskAndDefault = 1107298561;
            // Player sight also needs its eye and foliage mask. This arena has no foliage;
            // its walls use the same included layers. This does not verify shipped foliage.
            round.collidersRoomDefaultAndFoliage = round.collidersAndRoomMaskAndDefault;
            round.allPlayersDead = false; round.livingPlayers = 1;
            var manager = Make("CoilPhysicalRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("CoilPhysicalNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);

            // The arena carries NO floor collider on purpose: the navigation surface is an explicit
            // build source, and every remaining collider in the scene is therefore either an actor
            // or the one occluding wall, so a sight line can only be broken by the thing under test.
            var surface = new Vector3(900f, -.1f, 900f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(surface, Quaternion.identity, Vector3.one),
                    size = new Vector3(40, .2f, 40), area = 0 } },
                new Bounds(new Vector3(900, 0, 900), new Vector3(50, 12, 50)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(data);

            // ---- every real player camera in the encounter, all four of them --------------------
            var players = new PlayerControllerB[4];
            for (int i = 0; i < players.Length; i++)
            {
                var host = Make("CoilPhysicalPlayer" + i);
                players[i] = host.AddComponent<FixturePlayer>();
                players[i].gameplayCamera = Make("CoilPhysicalPlayerCamera" + i).AddComponent<Camera>();
                players[i].transform.position = new Vector3(1200f + i, 0f, 1200f);
                players[i].gameplayCamera.transform.SetParent(players[i].transform);
                players[i].gameplayCamera.transform.localPosition = Vector3.up * 1.6f;
                players[i].playerEye = players[i].gameplayCamera.transform;
                players[i].isPlayerControlled = false; players[i].isPlayerDead = false; players[i].isInsideFactory = false;
            }
            round.allPlayerScripts = players;
            network.localPlayerController = players[0];

            // ---- the squad: the actual bundled prefab through the production wiring -------------
            var arguments = Environment.GetCommandLineArgs();
            int contractsIndex = Array.IndexOf(arguments, "-contractsBundlePath");
            Check(contractsIndex >= 0,
                "the physical Coil-Head encounter measures the AUTHORED soldier hit capsule, so it needs -contractsBundlePath");
            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var loaded = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath));
            var contracts = loaded ?? AssetBundle.LoadFromFile(arguments[contractsIndex + 1]);
            Check(contracts != null, "the physical encounter loads the actual contracts bundle");
            var prefab = contracts.LoadAsset<GameObject>(prefabPath);
            Check(prefab != null, "the physical encounter loads the actual soldier prefab");
            soldierEnemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType")
                .Invoke(null, new object[] { prefab });
            Check(soldierEnemyType != null, "the physical soldier uses the production EnemyType");
            int configuredHealth = (int)AccessTools.Field(policyType, "SoldierHealth").GetValue(null);
            // #1262 P5: every coil contact deals CaptureKillRawDamage, which one full-health member does not survive.
            int lethal = (int)AccessTools.Field(policyType, "CaptureKillRawDamage").GetValue(null);

            EnemyAI Soldier(string name, int index, Vector3 position, out CapsuleCollider hitCapsule)
            {
                var actor = UnityEngine.Object.Instantiate(prefab); objects.Add(actor); actor.name = name;
                foreach (var behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null) behaviour.enabled = false;
                actor.transform.position = position;
                // BlacksiteSoldierAI.Start -> EnsureRuntimeComponents -> EnsureScanNode adds a
                // ScanNodeProperties and then writes to it. This editor project cannot AddComponent
                // a shipped MonoBehaviour - the same limitation the generated Fixture* subclasses
                // exist for - so that AddComponent yields nothing, the write throws, and
                // EnsureRuntimeComponents aborts before Navigator.ConfigureAgent and
                // EnsureHitDetectionWired. Handing it the node it looks for, under the exact name
                // it searches for, lets the production Start run to completion: GetComponent finds
                // the subclass and AddComponent is never reached. Production is untouched.
                var scanNode = new GameObject("BlacksiteSoldierScanNode");
                scanNode.transform.SetParent(actor.transform, false);
                scanNode.AddComponent<FixtureScanNode>();
                var agent = actor.AddComponent<NavMeshAgent>();
                var soldier = (EnemyAI)actor.AddComponent(soldierType);
                soldier.agent = agent;
                soldier.enemyType = soldierEnemyType;
                soldier.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                Invoke(Prop(soldier, "Navigator"), "Bind", agent);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
                var bindArgs = new object[] { actor, null, null };
                Check((bool)AccessTools.Method(rigType, "TryBind").Invoke(null, bindArgs), "authored soldier rig: " + bindArgs[2]);
                var rig = bindArgs[1];
                var authored = (CapsuleCollider)AccessTools.Property(rigType, "HitCapsule").GetValue(rig);
                Check(authored != null, "the authored soldier prefab carries the hit capsule the contact arrives on");
                // This editor cannot AddComponent the installed EnemyAICollisionDetect directly; the
                // generated subclass is the same type to Unity's message dispatch and to the native
                // OnTriggerStay, and the production loader is what wires it.
                if (authored.GetComponent<EnemyAICollisionDetect>() == null) authored.gameObject.AddComponent<FixtureCollision>();
                AccessTools.Method(loaderType, "EnsureSoldierHitDetection").Invoke(null, new[] { soldier, rig });
                AccessTools.Method(loaderType, "EnsureSoldierBodyCollision").Invoke(null, new object[] { soldier });
                // ...and then the per-instance runtime wiring, which is what actually runs in play.
                Invoke(soldier, "EnsureHitDetectionWired");
                // Every MonoBehaviour on the instantiated prefab was disabled above so the authored
                // visual scripts stay out of the way; Unity does not deliver OnTriggerStay to a
                // DISABLED behaviour, so the detectors the production wiring just configured have to
                // come back on. In play they were never off.
                foreach (var detect in actor.GetComponentsInChildren<EnemyAICollisionDetect>(true))
                    if (detect != null) detect.enabled = true;
                // EnemyAI has no isInsideFactory - that member belongs to PlayerControllerB.
                // isOutside is the whole interior/exterior fact an EnemyAI carries.
                soldier.isOutside = false;
                soldier.isEnemyDead = false; soldier.stunNormalizedTimer = -1f;
                var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
                Set(spawnState, "IsConfigured", true); Set(spawnState, "MemberIndex", index);
                Set(spawnState, "Equipment", (byte)1); Set(spawnState, "Health", configuredHealth);
                Set(spawn, "m_InternalValue", spawnState);
                Set(soldier, "_initialized", true);
                // OnNetworkSpawn is the boundary; its subscription is not. Without this the
                // production death transition (ApplySpawnState -> KillEnemy) never runs.
                var changed = spawn.GetType().GetField("OnValueChanged");
                changed.SetValue(spawn, Delegate.Combine((Delegate)changed.GetValue(spawn),
                    Delegate.CreateDelegate(changed.FieldType, soldier, AccessTools.Method(soldierType, "OnSpawnStateChanged"))));
                agent.Warp(position);
                agent.updateRotation = false;
                Call(bridge, "Register", soldier);
                hitCapsule = authored;
                return soldier;
            }

            var prey = Soldier("CoilPreySoldier", 0, new Vector3(900f, 0f, 900f), out var preyHit);
            var guard = Soldier("CoilGuardSoldier", 1, new Vector3(906f, 0f, 900f), out _);
            damageVictim = prey;
            prey.transform.rotation = Quaternion.identity;                       // facing +Z
            guard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);           // facing away
            var preyDetect = preyHit.GetComponent<EnemyAICollisionDetect>();
            Check(preyDetect != null && preyDetect.mainScript == prey && preyDetect.canCollideWithEnemies && !preyDetect.onlyCollideWhenGrounded,
                "the production wiring leaves the authored hit capsule dispatching enemy contacts: detect=" + (preyDetect != null)
                + " canCollideWithEnemies=" + (preyDetect != null && preyDetect.canCollideWithEnemies));
            Check(preyHit.isTrigger && preyHit.attachedRigidbody != null && preyHit.attachedRigidbody.isKinematic,
                "the hit capsule is the kinematic trigger body Unity needs before it will deliver a trigger callback at all: trigger="
                + preyHit.isTrigger + " rigidbody=" + (preyHit.attachedRigidbody != null));
            Debug.Log("COIL_CONTACT soldierDetectors=" + prey.GetComponentsInChildren<EnemyAICollisionDetect>(true).Length
                + " hitCapsule radius=" + preyHit.radius + " height=" + preyHit.height + " centerY=" + preyHit.center.y
                + " layer=" + preyHit.gameObject.layer + " tag=" + preyHit.tag + " health=" + configuredHealth);

            // ---- the Coil-Head, shaped like the vanilla prefab the installed dispatch requires ---
            var coilRoot = Make("PhysicalCoil"); coilRoot.layer = 19;
            var coil = (SpringManAI)coilRoot.AddComponent<FixtureCoil>();
            coil.transform.position = new Vector3(900f, 0f, 904f);
            coil.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            coil.ventAnimationFinished = true; coil.stunNormalizedTimer = -1f;
            coil.isOutside = false;
            coil.agent = coilRoot.AddComponent<NavMeshAgent>(); coil.agent.Warp(coil.transform.position);
            coil.agent.updateRotation = true;
            coil.creatureAnimator = coilRoot.AddComponent<Animator>();
            coil.creatureSFX = coilRoot.AddComponent<AudioSource>(); coil.creatureVoice = coil.creatureSFX;
            coil.eye = Make("PhysicalCoilEye").transform;
            coil.eye.SetParent(coil.transform); coil.eye.localPosition = Vector3.up * 1.6f; coil.eye.localRotation = Quaternion.identity;
            coil.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState() };
            coil.searchForPlayers = new AISearchRoutine();
            coil.springNoises = new AudioClip[] { null };
            coil.animStopPoints = Make("PhysicalCoilStopPoints").AddComponent<FixtureAnimationStop>();
            coil.animStopPoints.canAnimationStop = true;
            var coilBody = Make("PhysicalCoilCollision");
            coilBody.transform.SetParent(coil.transform, false);
            coilBody.layer = 19; coilBody.tag = "Enemy";
            var coilCapsule = coilBody.AddComponent<CapsuleCollider>();
            coilCapsule.radius = .5f; coilCapsule.height = 2f; coilCapsule.center = new Vector3(0f, 1f, 0f);
            coilCapsule.isTrigger = true;
            coilBody.AddComponent<FixtureCollision>().mainScript = coil;
            coil.mainCollider = coilCapsule;
            manager.SpawnedEnemies.Add(coil);
            Physics.SyncTransforms();
            // Every native branch this encounter depends on - the observer hysteresis, the movement
            // budget, the cooldown entry - is behind base.IsOwner or base.IsServer, and the lease
            // puts the host on both (Acquire hands the Coil-Head to NetworkManager.ServerClientId).
            //
            // Written through the shipped setters rather than a Harmony prefix on the getters:
            // installed Unity.Netcode NetworkBehaviour declares IsOwner and IsServer as plain
            // auto-properties over <IsOwner>k__BackingField and <IsServer>k__BackingField, and a
            // three-instruction getter is inlined into this method when the JIT compiles it - which
            // happens before this method's own Patch calls have run, so the detour was never
            // reached and the whole block ran as a non-owner no-op. The assertion below is what
            // caught that, and it stays exactly as strict.
            foreach (string flag in new[] { "IsOwner", "IsServer" })
            {
                var property = AccessTools.Property(typeof(NetworkBehaviour), flag);
                Check(property != null && property.GetSetMethod(nonPublic: true) != null,
                    "installed NetworkBehaviour." + flag + " is settable: property=" + (property != null));
                property.SetValue(coil, true);
            }
            Check(coil.IsOwner && coil.IsServer,
                "the fixture's Coil-Head is host-owned and host-served: owner=" + coil.IsOwner + " server=" + coil.IsServer);

            // ---- the fixture's clock: native Update is Unity's, the interval is the game's -------
            // Life support for the rows that are NOT about health. One scenario runs every row, and
            // a member that dies during the observation rows would take the cooldown and lethality
            // rows with it. While `sustain` is on the prey's replicated health is written back through
            // m_InternalValue - no production path, no death transition - and those rows assert on the
            // DAMAGE APPLICATIONS instead, which is the stronger statement anyway. #1262 P5: a coil
            // contact is lethal, so the sustained health is a hundred times the configured one - far
            // above what one contact takes - rather than the configured health a single hit empties.
            // It is switched off for the rows that measure health, the resumption and the kill, which
            // start from the configured health again (RealHealth), and those rows are the ones that matter.
            bool sustain = true;
            void WriteHealth(int health)
            {
                var carrier = Get(prey, "_spawnState"); var value = Prop(carrier, "Value");
                Set(value, "Health", health); Set(value, "IsDead", false);
                Set(carrier, "m_InternalValue", value);
            }
            void TopUp() { if (sustain) WriteHealth(configuredHealth * 100); }
            void RealHealth() { sustain = false; WriteHealth(configuredHealth); }
            float lastInterval = Time.time;
            void Interval(bool immediate)
            {
                if (!immediate && Time.time - lastInterval < coil.AIIntervalTime) return;
                lastInterval = Time.time;
                coil.DoAIInterval();
            }
            async Task Step(int frames, bool fastInterval = false)
            {
                for (int i = 0; i < frames; i++)
                {
                    TopUp();
                    Call(bridge, "UpdateRuntime");
                    Interval(fastInterval);
                    await NextFrame();
                }
            }
            int Health() => (int)Prop(prey, "ReplicatedHealth");
            bool Stopped() => (bool)Get(coil, "stoppingMovement");
            var pursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
            // Budgets are SECONDS, not frames. Everything this block waits on is a native
            // wall-clock timer - SpringManAI's 0.15 s stop/go hysteresis (stopAndGoMinimumInterval,
            // decremented by Time.deltaTime), its 9 s movement budget, the 0.2 s hitPlayerTimer
            // window, the lease's own 0.2 s scan - and the harness runs Unity with -batchmode
            // -nographics, where a frame costs a fraction of a millisecond. A sixty-FRAME budget
            // was a few tens of milliseconds of game time there, so the second stop/go flip could
            // not physically occur inside it however correct the code was. The frame cap is only a
            // guard against a stalled player loop.
            async Task<bool> Until(Func<bool> condition, float seconds, bool fastInterval = false)
            {
                float deadline = Time.time + seconds;
                for (int frames = 0; frames < 100000; frames++)
                {
                    if (condition()) return true;
                    if (Time.time >= deadline) break;
                    await Step(1, fastInterval);
                }
                return condition();
            }
            // Run frames for a wall-clock window, sampling between them.
            async Task Observe(float seconds, Action sample)
            {
                float deadline = Time.time + seconds;
                for (int frames = 0; frames < 100000 && Time.time < deadline; frames++)
                { await Step(1); sample?.Invoke(); }
            }

            // One frame so each soldier's production Start runs to completion now that the scan node
            // is there. That is the first time Navigator.ConfigureAgent has ever executed in this
            // fixture, and it takes the agents to the production radius 0.45 and MedQuality
            // avoidance, which is the correct geometry. It also turns updateRotation back on, and
            // the facing of these two members is the fixture's to control for every observation row
            // below, so the fixture takes it back.
            await Step(1);
            foreach (var member in new[] { prey, guard })
            {
                member.agent.updateRotation = false;
                // _runtimeComponentsReady is written on the LAST line of EnsureRuntimeComponents, so
                // it is the fact "Start reached the end this time" rather than a restatement of a
                // setting. It was unreachable before the scan node was pre-created.
                Check((bool)Get(member, "_runtimeComponentsReady"),
                    "the production Start completed for " + member.name + ": agentRadius=" + member.agent.radius
                    + " avoidance=" + member.agent.obstacleAvoidanceType);
            }
            prey.transform.rotation = Quaternion.identity;
            guard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();

            // ---- R1: the lease acquires it and native pursuit starts ----------------------------
            Check(await Until(() => pursuits.Contains(coil), 2f),
                "a Coil-Head that can see a living member is acquired by the squad lease");
            Check(coil.currentBehaviourStateIndex == 1,
                "an acquired Coil-Head is put into its native chase state: state=" + coil.currentBehaviourStateIndex);

            // ---- R2a: a genuinely watched Coil-Head does not advance on the member ---------------
            // Measured at four metres, where the two NavMeshAgents do not overlap. The first version
            // of this row measured displacement while the pair was deliberately interpenetrating and
            // caught a 0.30 m move that was Unity's crowd solver separating two overlapping agents,
            // not the Coil-Head advancing: the freeze's own writer (agent.speed = 0, native Update
            // case 1's stopping branch) was holding, and the mod issues no destination while
            // stoppingMovement is true. The claim is "it does not close on the member", so that is
            // what is measured, here and again in contact below.
            Check((bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f), "the facing member really sees the Coil-Head");
            Check(await Until(Stopped, 2f), "a watched Coil-Head stops: stoppingMovement=" + Stopped());
            float watchedGap = Vector3.Distance(coil.transform.position, prey.transform.position);
            float closestWatched = watchedGap;
            await Observe(.6f, () => closestWatched = Mathf.Min(closestWatched, Vector3.Distance(coil.transform.position, prey.transform.position)));
            Check(watchedGap > 2f, "the approach row is measured before the pair are in contact: gap=" + watchedGap);
            // A real advance is metres: the Coil-Head chases at 6 to 14.5 m/s, which is 0.1 to 0.25 m
            // in a single frame and about 3.9 m across this window. The tolerance is sub-frame jitter.
            Check(closestWatched >= watchedGap - .15f,
                "a watched Coil-Head never closes on the member it is looking at: " + watchedGap + " -> " + closestWatched);
            Check(coil.agent.speed == 0f && Stopped(),
                "and the native freeze is what is holding it: stoppingMovement=" + Stopped() + " agentSpeed=" + coil.agent.speed);

            // ---- R5 A1b COIL_WATCHED_FROZEN: watched by a squadmate, frozen in contact, it kills nobody ----
            // #1293 R5 (D3): a soldier looking at a Coil-Head freezes it exactly as vanilla's own player
            // check does (BlacksiteCoilObservationPatch adds every living soldier that sees it to the
            // native observation local), and the contact gate is vanilla's own on that native verdict, so
            // a frozen coil pressed against a member strikes nobody. The touched member turns his BACK on
            // it; the squadmate six metres to his side is the only one looking.
            // The fixture coil's NavMeshAgent is the fixture's own: at its 0.5 m default radius the crowd
            // solver shoves a coil that does not press in off the member's hit capsule within frames, and
            // the claim is about a coil that STAYS in contact, so it is narrowed for this row only.
            float coilRadius = coil.agent.radius;
            coil.agent.radius = .1f;
            prey.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Vector3 frozenAt = prey.transform.position + Vector3.forward * .4f;
            guard.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(frozenAt - guard.transform.position, Vector3.up));
            coil.agent.Warp(frozenAt); Physics.SyncTransforms();
            Check(!(bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f) && (bool)Call(bridge, "SoldierSees", guard, coil, 30f, 68f),
                "R5 A1b setup: the touched member has his back to the Coil-Head and only the squadmate looks at it");
            damageTimes.Clear(); damageRaws.Clear();
            // The warp is not a move the coil made: the crowd solver's one separation step settles first.
            await Observe(.25f, null);
            coilContacts = 0;
            Vector3 heldAt = coil.transform.position;
            float drift = 0f, watchedFrom = Time.time;
            bool heldFrozen = true;
            await Observe(2.2f, () =>
            {
                drift = Mathf.Max(drift, Vector3.Distance(coil.transform.position, heldAt));
                heldFrozen &= Stopped() && coil.agent.speed == 0f;
            });
            float watchedFor = Time.time - watchedFrom;
            Check(heldFrozen && drift < .1f && watchedFor >= 2f && coilContacts > 0 && damageTimes.Count == 0,
                "R5 A1b COIL_WATCHED_FROZEN FAIL: a Coil-Head only a squadmate watches must stay natively frozen and still in "
                + "contact for 2 s and kill nobody: frozen=" + heldFrozen + " stoppingMovement=" + Stopped() + " agentSpeed="
                + coil.agent.speed + " drift=" + drift.ToString("0.000") + " seconds=" + watchedFor.ToString("0.00") + " contacts="
                + coilContacts + " applications=" + damageTimes.Count + " raws=" + string.Join("/", damageRaws));
            Debug.Log("PASS R5 A1b COIL_WATCHED_FROZEN: a squadmate's gaze held the Coil-Head natively frozen against the member's "
                + "back for " + watchedFor.ToString("0.00") + " s (drift " + drift.ToString("0.000") + " m, " + coilContacts
                + " physical contacts) and it struck nobody.");
            coil.agent.radius = coilRadius;
            prey.transform.rotation = Quaternion.identity;
            guard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            damageTimes.Clear(); damageRaws.Clear();

            // ---- R3: occlusion removes observation ----------------------------------------------
            coil.agent.Warp(new Vector3(900f, 0f, 906f)); Physics.SyncTransforms();
            var wall = Make("PhysicalCoilWall"); wall.layer = 11;
            wall.transform.position = new Vector3(900f, 1.7f, 903f);
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, .3f);
            Physics.SyncTransforms();
            // The inputs the native observer branch actually reads, asserted before the transition
            // is waited on. If the observer set is not empty the fault is in the observation walk;
            // if it is empty and the Coil-Head still will not move, the fault is downstream of it.
            Call(bridge, "CollectSoldiers");
            Check(!(bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f),
                "geometry between the member and the Coil-Head removes observation even while he faces it");
            Check(!(bool)Call(bridge, "AddSoldierObservers", false, coil),
                "with the sight line broken the observer set the native Update reads is empty: prey="
                + Call(bridge, "SoldierSees", prey, coil, 30f, 68f) + " guard="
                + Call(bridge, "SoldierSees", guard, coil, 30f, 68f));
            Check(await Until(() => !Stopped(), 3f),
                "an occluded Coil-Head resumes its native pursuit: stoppingMovement=" + Stopped()
                + " observers=" + Call(bridge, "AddSoldierObservers", false, coil)
                + " state=" + coil.currentBehaviourStateIndex
                + " setOnCooldown=" + Get(coil, "setOnCooldown") + " phase=" + coil.onCooldownPhase
                + " stopAndGoMinimumInterval=" + Get(coil, "stopAndGoMinimumInterval")
                + " timeSpentMoving=" + coil.timeSpentMoving + " stun=" + coil.stunNormalizedTimer
                + " leased=" + pursuits.Contains(coil));
            float occludedFrom = Vector3.Distance(coil.transform.position, prey.transform.position);
            await Observe(1f, null);
            Check(Vector3.Distance(coil.transform.position, prey.transform.position) < occludedFrom - .5f,
                "and the lease actually walks it towards the member: " + occludedFrom + " -> "
                + Vector3.Distance(coil.transform.position, prey.transform.position));
            wall.SetActive(false); Physics.SyncTransforms();
            Check(await Until(Stopped, 3f), "removing the occluder restores the freeze");

            // ---- R4: another real observer still counts ------------------------------------------
            coil.agent.Warp(new Vector3(903f, 0f, 902f)); Physics.SyncTransforms();
            prey.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            guard.transform.rotation = Quaternion.LookRotation(coil.transform.position - guard.transform.position);
            Check(!(bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f) && (bool)Call(bridge, "SoldierSees", guard, coil, 30f, 68f),
                "the prey has turned away and only the second member is looking");
            Check(await Until(Stopped, 3f) && (bool)Call(bridge, "AddSoldierObservers", false, coil),
                "a second living member holds the Coil-Head on its own");

            // ---- R5: an observer that is stunned stops observing ---------------------------------
            var guardSpawn = Get(guard, "_spawnState"); var guardState = Prop(guardSpawn, "Value");
            Set(guardState, "IsStunned", true); Set(guardSpawn, "m_InternalValue", guardState);
            guard.stunNormalizedTimer = 1f;
            Check(!(bool)Call(bridge, "AddSoldierObservers", false, coil),
                "a stunned member is not an observer");
            Check(await Until(() => !Stopped(), 3f), "and the Coil-Head it was holding resumes");
            Set(guardState, "IsStunned", false); Set(guardSpawn, "m_InternalValue", guardState);
            guard.stunNormalizedTimer = -1f;
            Check(await Until(Stopped, 3f), "an observer that recovers from the stun holds it again");

            // ---- R6: an observer that leaves the world stops observing ---------------------------
            guard.isOutside = true;
            Check(!(bool)Call(bridge, "AddSoldierObservers", false, coil), "a member in another world is not an observer");
            Check(await Until(() => !Stopped(), 3f), "and the Coil-Head resumes");
            guard.isOutside = false;
            Check(await Until(Stopped, 3f), "a member that comes back into the same world observes again");

            // ---- R6b: an observer that dies stops observing --------------------------------------
            // The REPLICATED flag, because that is the one a remote peer has when it runs this same
            // observer walk on the Coil-Head's owner, and Living() reads it beside isEnemyDead. The
            // native flag's half is covered by the real kill at the end of this block.
            var guardDead = Get(guard, "_spawnState"); var guardDeadState = Prop(guardDead, "Value");
            Set(guardDeadState, "IsDead", true); Set(guardDead, "m_InternalValue", guardDeadState);
            Check(!(bool)Call(bridge, "AddSoldierObservers", false, coil), "a member the squad has lost is not an observer");
            Check(await Until(() => !Stopped(), 3f), "and the Coil-Head it was holding resumes");
            Set(guardDeadState, "IsDead", false); Set(guardDead, "m_InternalValue", guardDeadState);
            Check(await Until(Stopped, 3f), "the remaining living observer holds it again");

            // ---- R7: a real player camera is an observer -----------------------------------------
            guard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Check(await Until(() => !Stopped(), 3f), "with both members looking away the Coil-Head is unobserved");
            var watcher = players[2];
            watcher.isPlayerControlled = true; watcher.isInsideFactory = true;
            watcher.transform.position = coil.transform.position + Vector3.forward * 5f;
            watcher.transform.rotation = Quaternion.LookRotation(coil.transform.position - watcher.transform.position);
            Physics.SyncTransforms();
            Check(watcher.HasLineOfSightToPosition(coil.transform.position + Vector3.up * 1.6f, 68f, 30),
                "the controlled player's own camera really sees the Coil-Head");
            Check(await Until(Stopped, 3f), "a real player camera freezes it with no soldier observer at all");
            watcher.isPlayerControlled = false; watcher.isInsideFactory = false;
            watcher.transform.position = new Vector3(1200f, 0f, 1200f); Physics.SyncTransforms();
            Check(await Until(() => !Stopped(), 3f), "and it resumes when that player is gone");

            // ---- R8: a nearer eligible player still outranks the soldier --------------------------
            coil.agent.Warp(prey.transform.position + Vector3.forward * .4f); Physics.SyncTransforms();
            var nearer = players[3];
            nearer.isPlayerControlled = true; nearer.isInsideFactory = true;
            nearer.transform.position = coil.transform.position + Vector3.right * .2f;
            nearer.transform.rotation = Quaternion.Euler(0f, 180f, 0f);            // looking away: not an observer
            Physics.SyncTransforms();
            Call(bridge, "CollectSoldiers");
            Check(!(bool)Call(bridge, "AnyoneObserves", coil), "the priority row is measured on a genuinely unobserved Coil-Head");
            coilContacts = 0; int priorityApplications = damageTimes.Count;
            await Observe(.6f, null);
            Check(coilContacts > 0 && damageTimes.Count == priorityApplications,
                "a closer eligible player keeps priority over a colliding soldier: contacts=" + coilContacts
                + " applications=" + priorityApplications + "->" + damageTimes.Count);
            nearer.isPlayerControlled = false; nearer.isInsideFactory = false;
            nearer.transform.position = new Vector3(1203f, 0f, 1200f); Physics.SyncTransforms();

            // ---- R9: genuinely unobserved contact lands its lethal hit once per native window -----
            // #1262 P5: sustained, because one real hit now kills; the kill itself is R10/R11's.
            damageTimes.Clear(); damageRaws.Clear();
            int beforeDamage = Health();
            Check(await Until(() => damageTimes.Count >= 3, 6f),
                "a genuinely unobserved Coil-Head in physical contact keeps landing its native hit: applications="
                + damageTimes.Count + " contacts=" + coilContacts + " state=" + coil.currentBehaviourStateIndex
                + " stopping=" + Stopped() + " health=" + beforeDamage + "->" + Health()
                + " active=" + Call(bridge, "Active", coil) + " living=" + Call(bridge, "Living", prey)
                + " sameWorld=" + Call(bridge, "SameWorld", coil, prey) + " stun=" + coil.stunNormalizedTimer
                + " captured=" + Call(bridge, "VictimCaptured", prey) + " specialPlayer=" + (coil.inSpecialAnimationWithPlayer != null)
                + " gap=" + Vector3.Distance(coil.transform.position, prey.transform.position)
                + " clear=" + Call(bridge, "Clear", coil.transform.position + Vector3.up * .5f, prey.transform.position + Vector3.up * .7f)
                + " betterPlayer=" + Call(bridge, "BetterPlayer", coil, prey)
                + " nextHit=" + ((IDictionary)AccessTools.Field(bridge, "NextHit").GetValue(null))[coil]
                + " time=" + Time.time + " hitPlayerTimer=" + Get(coil, "hitPlayerTimer")
                + " cooldown=" + Get(coil, "setOnCooldown") + " cooldownAge=" + (Time.realtimeSinceStartup - coil.timeAtLastCooldown)
                + " observed=" + Call(bridge, "AnyoneObserves", coil));
            for (int i = 1; i < damageTimes.Count; i++)
                Check(damageTimes[i] - damageTimes[i - 1] >= .19f,
                    "no second hit inside the native 0.2 s window: gap=" + (damageTimes[i] - damageTimes[i - 1]));
            foreach (int raw in damageRaws)
                Check(raw == lethal, "every contact applies CaptureKillRawDamage (" + lethal + ") and nothing else: raw=" + raw);

            // ---- R10: the native movement budget, its cooldown, and the resumption ---------------
            // THE REGRESSION. Vanilla stands a Coil-Head down after 9 s of movement and re-enters
            // behaviour state 1 from DoAIInterval case 0's own player scan. This package gates that
            // interval while it holds the lease, so before the fix the Coil-Head left the cooldown
            // in state 0, kept the lease, followed the member for the rest of the round and could
            // never hit it again - Contact's state-1 gate is native OnCollideWithPlayer's own gate.
            coil.timeSpentMoving = 8.95f;
            Check(await Until(() => (bool)Get(coil, "setOnCooldown"), 8f),
                "vanilla's own movement budget puts the Coil-Head on cooldown: timeSpentMoving=" + coil.timeSpentMoving);
            Check(coil.currentBehaviourStateIndex == 0, "and vanilla drops it out of the chase state while it cools");
            int cooldownApplications = damageTimes.Count;
            await Observe(.6f, null);
            Check(damageTimes.Count == cooldownApplications,
                "a cooling Coil-Head does not damage anybody: applications=" + cooldownApplications + "->" + damageTimes.Count);
            Check(await Until(() => !(bool)Get(coil, "setOnCooldown") && coil.onCooldownPhase <= 0f, 30f, fastInterval: true),
                "the native cooldown completes through the ungated interval: phase=" + coil.onCooldownPhase
                + " setOnCooldown=" + Get(coil, "setOnCooldown"));
            Check(await Until(() => coil.currentBehaviourStateIndex == 1, 3f),
                "REPRO #874 F09: a leased Coil-Head that has finished vanilla's cooldown must return to its chase "
                + "state; before the repair nothing ever wrote it again - the gate this package puts on DoAIInterval "
                + "removes the only native writer - and the contact gate then refused every hit for the rest of the "
                + "round. state=" + coil.currentBehaviourStateIndex + " phase=" + coil.onCooldownPhase
                + " setOnCooldown=" + Get(coil, "setOnCooldown") + " leased=" + pursuits.Contains(coil));

            // ---- R5 A1a COIL_UNWATCHED_KILLS: a MOVING Coil-Head reaches a member's back and he is dead within 1 s ----
            // #1293 R5 (D3), the pass-7 live failure (l.35235): "coil contact refused ... cause=observed-by=player=..."
            // while the native coil was MOVING. The contact gate is vanilla's own on the native stop/go verdict, so
            // the only observer it knows is the one the installed native Update counts. The divergence pinned here
            // is a controlled player in ANOTHER monster's grip (inAnimationWithEnemy) facing the coil with a clear
            // line: the old mod observer (CoilObserver: controlled, alive, same world, LOS, horizontal LOS) counted
            // him, vanilla's stop/go check does not (PlayerIsTargetable refuses a player in an enemy's animation).
            // The native verdict is "may move", the coil walks into the member's back from 3 m, and the member
            // dies within a second of its first contact, as a player would. This also is the F09 resumption's
            // damage half: the kill is the coil's first strike after the cooldown above.
            var heldPlayer = players[1];
            var captor = Make("A1aCaptor"); captor.SetActive(false);
            heldPlayer.inAnimationWithEnemy = captor.AddComponent<FixtureUnknownEnemy>();
            heldPlayer.playerUsername = "A1aHeldPlayer";
            heldPlayer.isPlayerControlled = true; heldPlayer.isInsideFactory = true;
            prey.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            guard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            coil.agent.Warp(prey.transform.position + Vector3.forward * 3f);
            heldPlayer.transform.position = prey.transform.position + Vector3.forward * 9f;
            heldPlayer.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Physics.SyncTransforms();
            bool oldObserverCounted = heldPlayer.HasLineOfSightToPosition(coil.transform.position + Vector3.up * .6f, 68f)
                && coil.PlayerHasHorizontalLOS(heldPlayer);
            bool nativeCounts = coil.PlayerIsTargetable(heldPlayer);
            Check(oldObserverCounted && !nativeCounts && !(bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f)
                  && !(bool)Call(bridge, "SoldierSees", guard, coil, 30f, 68f),
                "R5 A1a setup: the held player faces the Coil-Head with a clear line (old observer=" + oldObserverCounted
                + "), vanilla's own stop/go check skips him (PlayerIsTargetable=" + nativeCounts + "), and neither member looks at it");
            RealHealth();
            int resumedHealth = Health();
            int resumedApplications = damageTimes.Count;
            coilLines.Clear(); firstPreyContactAt = -1f; coilDiagnostics = true;
            bool died = await Until(() => prey.isEnemyDead, 8f);
            coilDiagnostics = false;
            float killedAt = damageTimes.Count > resumedApplications ? damageTimes[resumedApplications] : -1f;
            float toDeath = firstPreyContactAt >= 0f && killedAt >= 0f ? killedAt - firstPreyContactAt : float.PositiveInfinity;
            // The line names the attacker's runtime type: SpringManAI in the game, its Fixture subclass here.
            string hitLine = "[UAT][Hit] source=" + coil.GetType().Name + ", member=0, raw=" + lethal + ", force=";
            Check(died && toDeath <= 1f && coilLines.Any(line => line.StartsWith(hitLine, StringComparison.Ordinal)),
                "R5 A1a COIL_UNWATCHED_KILLS FAIL: a moving Coil-Head that reaches a member's back must kill him within 1.0 s of "
                + "its first contact: died=" + died + " health=" + resumedHealth + "->" + Health() + " firstContact="
                + firstPreyContactAt.ToString("0.00") + " killedAt=" + killedAt.ToString("0.00") + " toDeath=" + toDeath.ToString("0.00")
                + " applications=" + (damageTimes.Count - resumedApplications) + " contacts=" + coilContacts + " stopping=" + Stopped()
                + " state=" + coil.currentBehaviourStateIndex + " lines=[" + string.Join(" / ", coilLines.Where(line =>
                    line.StartsWith("[UAT][Monster] coil", StringComparison.Ordinal) || line.StartsWith("[UAT][Hit]", StringComparison.Ordinal))) + "]");
            Debug.Log("PASS R5 A1a COIL_UNWATCHED_KILLS: with a held player facing it (counted by the old mod observer, not by "
                + "vanilla), the moving Coil-Head killed the member it reached from behind " + toDeath.ToString("0.00")
                + " s after its first contact; " + coilLines.First(line => line.StartsWith(hitLine, StringComparison.Ordinal)));
            heldPlayer.isPlayerControlled = false; heldPlayer.isInsideFactory = false; heldPlayer.inAnimationWithEnemy = null;
            heldPlayer.transform.position = new Vector3(1201f, 0f, 1200f); Physics.SyncTransforms();

            // ---- R11: it eventually kills, and the corpse stops being a contact ------------------
            Check(await Until(() => prey.isEnemyDead, 20f),
                "continued valid contact kills the member under the existing damage rules: health=" + Health()
                + " applications=" + damageTimes.Count);
            Check(damageTimes.Count - resumedApplications == 1,
                "#1262 P5: one lethal contact (CaptureKillRawDamage) kills a member at the configured " + resumedHealth
                + " health: applications since the cooldown=" + (damageTimes.Count - resumedApplications));
            Check((bool)Prop(prey, "ReplicatedDead") && Health() == 0,
                "the kill went through the replicated spawn state: dead=" + Prop(prey, "ReplicatedDead") + " health=" + Health());
            Check(!(bool)Call(bridge, "Living", prey), "a dead member is no longer a living participant");
            // #1283 S7a: a rider stowed aboard the inbound aircraft is spawned and seated but never
            // configured (no InitializeServer), so its spawn state is default(T). The same production
            // HitEnemy that just killed the configured prey, given the lethal raw itself as its force
            // (no less than the force that killed the prey), must change nothing on
            // it: ApplyDamageServer's configured gate keeps a stray hit from writing a replicated death
            // the door never sees. The second member is the subject and is restored before R11 goes on.
            var hitPatches = Harmony.GetPatchInfo(AccessTools.Method(soldierType, "HitEnemy"));
            Check(!guard.isEnemyDead && !(bool)Get(guard, "_deadHandled") && (bool)Call(soldierType, "IsServerAuthority")
                  && (hitPatches == null || hitPatches.Prefixes.Count == 0),
                "#1283 S7a stowed-hit setup: the subject is alive, the hit runs with server authority and HitEnemy is the production body");
            var riderSpawn = Get(guard, "_spawnState");
            object configuredRider = Prop(riderSpawn, "Value");
            object stowedRider = Activator.CreateInstance(configuredRider.GetType());
            bool riderInitialized = (bool)Get(guard, "_initialized");
            object riderNavigator = Prop(guard, "Navigator");
            Set(riderSpawn, "m_InternalValue", stowedRider); Set(guard, "_initialized", false);
            Invoke(riderNavigator, "SetPassengerHold", true);
            guard.HitEnemy(lethal, null, false, -1);
            object hitRider = Prop(riderSpawn, "Value");
            bool riderDead = guard.isEnemyDead, riderDeadHandled = (bool)Get(guard, "_deadHandled");
            Invoke(riderNavigator, "SetPassengerHold", false);
            Set(riderSpawn, "m_InternalValue", configuredRider); Set(guard, "_initialized", riderInitialized);
            Check(!riderDead && !riderDeadHandled && hitRider.Equals(stowedRider),
                "#1283 S7a: a hit on a stowed (un-configured) rider changes nothing: dead=" + riderDead
                + " deadHandled=" + riderDeadHandled + " health=" + Get(hitRider, "Health")
                + " configured=" + Get(hitRider, "IsConfigured") + " replicatedDead=" + Get(hitRider, "IsDead")
                + " stateUnchanged=" + hitRider.Equals(stowedRider));
            Check(!preyHit.enabled, "the corpse's hit capsule is disabled, so it is no longer a contact surface");
            prey.transform.rotation = Quaternion.LookRotation(coil.transform.position - prey.transform.position);
            Check(!(bool)Call(bridge, "SoldierSees", prey, coil, 30f, 68f),
                "a corpse pointed straight at the Coil-Head is not an observer");
            int afterDeath = damageTimes.Count;
            await Observe(.6f, null);
            Check(damageTimes.Count == afterDeath, "nothing keeps damaging the corpse: applications=" + afterDeath + "->" + damageTimes.Count);
            Check(await Until(() => !pursuits.Contains(coil) || !ReferenceEquals(Get(pursuits[coil], "Soldier"), prey), 3f),
                "the lease on the dead member is released");

            // ---- R12: round reset ----------------------------------------------------------------
            Call(bridge, "Reset");
            Check(pursuits.Count == 0
                  && ((IDictionary)AccessTools.Field(bridge, "NextHit").GetValue(null)).Count == 0,
                "a round reset clears the lease and the contact clocks");

            // ---- R5 CAPTURE_KILL_HANDOFF_SAFE: a capture kill's death notification inside TickCaptures ----
            // #1293 R5 (verifier BLOCKING on b63f471f): a capture that runs its grace out kills its member from
            // inside TickCaptures' walk over the bridge's Scratch - ApplyVanillaMonsterDamage -> the production
            // HitEnemy -> ApplyDamageServer -> the replicated spawn state -> KillEnemy ->
            // BlacksiteMonsterTargeting.NotifySoldierUnavailable - and the lease handoff there cleared and refilled
            // that same Scratch, so every host capture kill threw out of the runtime pass and the captures after it
            // never ticked. Two members are held by two Brackens past the native neck snap, the first-registered
            // capture walked first, and the first victim's Thumper lease has a free teammate in sight. One
            // production UpdateRuntime: nothing escapes it, the Thumper is handed on inside the walk, and the
            // second capture still kills its member in the same pass. The round reset above left no capture, lease
            // or participant behind; the Coil-Head is put away so the pass sees only this row's actors.
            coil.gameObject.SetActive(false);
            var killedMember = Soldier("CaptureKillHeld", 2, new Vector3(896f, 0f, 912f), out _);
            var secondMember = Soldier("CaptureKillSecond", 3, new Vector3(906f, 0f, 912f), out _);
            var freeMember = Soldier("CaptureKillFree", 4, new Vector3(896f, 0f, 918f), out _);
            // One frame for each member's production Start, as the encounter's own members had.
            await NextFrame();
            foreach (var member in new[] { killedMember, secondMember, freeMember })
            {
                member.agent.updateRotation = false;
                member.transform.rotation = Quaternion.identity;
                Check((bool)Get(member, "_runtimeComponentsReady"),
                    "R5 CAPTURE_KILL_HANDOFF_SAFE setup: the production Start completed for " + member.name);
            }
            Physics.SyncTransforms();
            EnemyAI RowEnemy(Type type, string name, Vector3 position)
            {
                var host = Make(name);
                var enemy = (EnemyAI)host.AddComponent(type);
                enemy.transform.position = position; enemy.isOutside = false;
                enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f;
                enemy.agent = host.AddComponent<NavMeshAgent>(); enemy.agent.Warp(position);
                enemy.creatureAnimator = host.AddComponent<Animator>();
                enemy.creatureSFX = host.AddComponent<AudioSource>(); enemy.creatureVoice = enemy.creatureSFX;
                enemy.eye = Make(name + "Eye").transform; enemy.eye.SetParent(enemy.transform, false); enemy.eye.localPosition = Vector3.up;
                enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                return enemy;
            }
            var monsterEvent = bridge.GetNestedType("Event", BindingFlags.NonPublic);
            var captures = (IDictionary)AccessTools.Field(bridge, "Captures").GetValue(null);
            var firstCaptor = RowEnemy(typeof(FixtureBracken), "CaptureKillBracken", killedMember.transform.position + Vector3.forward);
            var secondCaptor = RowEnemy(typeof(FixtureBracken), "CaptureSecondBracken", secondMember.transform.position + Vector3.forward);
            var thumper = (CrawlerAI)RowEnemy(typeof(FixtureCrawler), "CaptureKillThumper", new Vector3(899f, 0f, 915f));
            thumper.searchForPlayers = new AISearchRoutine(); thumper.currentBehaviourStateIndex = 1;
            // The host's capture records and lease record exactly as BeginCapture and Acquire publish them.
            Call(bridge, "ApplyEvent", firstCaptor, killedMember, Enum.Parse(monsterEvent, "BrackenGrab"));
            Call(bridge, "ApplyEvent", secondCaptor, secondMember, Enum.Parse(monsterEvent, "BrackenGrab"));
            Call(bridge, "ApplyEvent", thumper, killedMember, Enum.Parse(monsterEvent, "Acquire"));
            var walkOrder = new List<object>();
            foreach (var key in captures.Keys) walkOrder.Add(key);
            Check(walkOrder.Count == 2 && ReferenceEquals(walkOrder[0], firstCaptor) && ReferenceEquals(walkOrder[1], secondCaptor)
                  && pursuits.Contains(thumper) && ReferenceEquals(Get(pursuits[thumper], "Soldier"), killedMember)
                  && (bool)Call(bridge, "Living", killedMember) && (bool)Call(bridge, "Living", secondMember),
                "R5 CAPTURE_KILL_HANDOFF_SAFE setup: two live captures, the lethal one walked first, and the Thumper leased on its victim: captures="
                + walkOrder.Count + " thumperLeased=" + pursuits.Contains(thumper));
            // Past the native neck snap (the policy's CaptureKillGraceSeconds) and short of the Bracken's 1 s release.
            float pastSnap = Time.time - (float)AccessTools.Field(policyType, "CaptureKillGraceSeconds").GetValue(null) - .05f;
            Set(captures[firstCaptor], "Started", pastSnap);
            Set(captures[secondCaptor], "Started", pastSnap);
            Exception escaped = null;
            try { Call(bridge, "UpdateRuntime"); }
            catch (TargetInvocationException thrown) { escaped = thrown.InnerException ?? thrown; }
            object firstCapture = captures.Contains(firstCaptor) ? captures[firstCaptor] : null;
            object secondCapture = captures.Contains(secondCaptor) ? captures[secondCaptor] : null;
            bool firstKilled = firstCapture != null && (bool)Get(firstCapture, "Killed");
            bool secondTicked = secondCapture != null && (bool)Get(secondCapture, "Killed");
            bool killedDead = killedMember.isEnemyDead && (bool)Get(killedMember, "_deadHandled") && (bool)Prop(killedMember, "ReplicatedDead");
            bool secondDead = secondMember.isEnemyDead && (bool)Get(secondMember, "_deadHandled") && (bool)Prop(secondMember, "ReplicatedDead");
            var handedTo = pursuits.Contains(thumper) ? Get(pursuits[thumper], "Soldier") as EnemyAI : null;
            Check(escaped == null && firstKilled && killedDead && ReferenceEquals(handedTo, freeMember) && secondTicked && secondDead,
                "R5 CAPTURE_KILL_HANDOFF_SAFE FAIL: a capture kill inside TickCaptures runs the real death notification and the host's "
                + "runtime pass goes on: escaped=" + (escaped == null ? "none" : escaped.GetType().Name + ": " + escaped.Message)
                + " firstKilled=" + firstKilled + " firstMemberDead=" + killedDead
                + " thumperLease=" + (handedTo != null ? handedTo.name : "none")
                + " secondCaptureTicked=" + secondTicked + " secondMemberDead=" + secondDead);
            // The next pass is the ordinary one again: both killed captures release at the Bracken's 1 s endAt.
            Set(captures[firstCaptor], "Started", Time.time - 1.05f);
            Set(captures[secondCaptor], "Started", Time.time - 1.05f);
            Call(bridge, "UpdateRuntime");
            Check(captures.Count == 0,
                "R5 CAPTURE_KILL_HANDOFF_SAFE: the next pass releases both killed captures at endAt: captures=" + captures.Count);
            Debug.Log("PASS R5 CAPTURE_KILL_HANDOFF_SAFE: a capture kill inside TickCaptures ran the real death (HitEnemy -> spawn state -> "
                + "KillEnemy -> BlacksiteMonsterTargeting.NotifySoldierUnavailable), the dead member's Thumper passed to "
                + handedTo.name + " inside the walk, and the second capture still killed its member in the same UpdateRuntime with nothing "
                + "escaping; the next pass released both at endAt.");

            // ---- R5 RELEASE_GONE_MEMBER_LOWERS_GUN ----------------------------------------------------
            // #1293 R5 (network-state note): the deleted Nutcracker adapter lowered the gun on every release; the
            // lease lowers it in ApplyEvent's Release arm, which Publish skips when the leased member is gone (null,
            // or destroyed - a despawn under a dedicated server). The strategy gate releasing that lease on the host
            // must still lower the gun.
            var gunner = (NutcrackerEnemyAI)RowEnemy(typeof(FixtureNutcracker), "ReleaseGoneGunner", new Vector3(910f, 0f, 905f));
            Call(bridge, "ApplyEvent", gunner, freeMember, Enum.Parse(monsterEvent, "Acquire"));
            var aimingGun = AccessTools.Field(typeof(NutcrackerEnemyAI), "aimingGun");
            aimingGun.SetValue(gunner, true); gunner.inSpecialAnimation = true;
            Set(pursuits[gunner], "Soldier", null);
            bool gunnerOwned = (bool)Call(bridge, "OwnsStrategy", gunner);
            Check(!gunnerOwned && !pursuits.Contains(gunner) && !(bool)aimingGun.GetValue(gunner) && !gunner.inSpecialAnimation,
                "R5 RELEASE_GONE_MEMBER_LOWERS_GUN FAIL: a Nutcracker whose leased member is gone is released with its gun lowered on the host: owned="
                + gunnerOwned + " leased=" + pursuits.Contains(gunner) + " aimingGun=" + aimingGun.GetValue(gunner)
                + " inSpecialAnimation=" + gunner.inSpecialAnimation);
            Debug.Log("PASS R5 RELEASE_GONE_MEMBER_LOWERS_GUN: the strategy gate released a Nutcracker whose member is gone and the host lowered its gun.");

            Debug.Log("PASS physical Coil-Head encounter: shipped layer matrix, authored hit capsule, real "
                + "EnemyAICollisionDetect.OnTriggerStay dispatch, a squadmate's gaze freezing it in contact with no strike (R5 A1b), "
                + "occlusion, second observer, observer stun/world/death, real player camera, player priority, one hit per native "
                + "window, the native cooldown and its resumption, a moving coil killing the member whose back it reaches within 1 s "
                + "(R5 A1a, CaptureKillRawDamage through real health), and corpse cleanup. Contacts delivered=" + coilContacts
                + ", damage applications=" + damageTimes.Count + ".");
        }
        finally
        {
            server = true;
            damageVictim = null; coilDiagnostics = false;
            try { Call(bridge, "Reset"); } catch { }
            if (matrixApplied)
                for (int i = 0; i < 32; i++)
                    for (int j = i; j < 32; j++)
                        Physics.IgnoreLayerCollision(i, j, savedIgnores[i, j]);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove(); if (data != null) UnityEngine.Object.DestroyImmediate(data);
            if (soldierEnemyType != null) UnityEngine.Object.DestroyImmediate(soldierEnemyType);
            harmony.UnpatchSelf();
        }
    }
}
