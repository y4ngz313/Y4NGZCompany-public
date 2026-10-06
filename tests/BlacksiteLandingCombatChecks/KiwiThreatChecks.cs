using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

// #947 S12 U1. Installed vanilla GiantKiwiAI bodies (CheckLOSForCreatures, DoAIInterval, HitEnemy)
// driven against the built Company assembly, with real colliders and real Physics overlaps.
// Boundaries, all of them network delivery or path validation and none of them a threat decision:
// EnemyAI.Awake/Start/Update/DoAIInterval, GiantKiwiAI.Start, BreakIntoShip (needs a ship door),
// SwitchToBehaviourState(OnLocalClient), ChangeOwnershipOfEnemy, SetDestinationToPosition,
// PathIsIntersectedByLineOfSight, SyncWatchingThreatServerRpc and the NetworkObjectReference
// constructor it builds its argument with. The :621 adoption test, the :1943 reassignment, the
// :1970 give-up clock, the egg-thief list and the :3342 hit reaction all execute unchanged.
//
// The fixture assumes NO other mod is patching GiantKiwiAI: it is written against shipped vanilla
// IL only, so ScandalsTweaks, Buttery Fixes, LethalElements, ReXuvination and Spawn Cycle Fixes
// are all assumed absent. On the Cuckoo profile all five are present and only live play decides.
public static class BlacksiteKiwiThreatChecks
{
    private static bool server = true;
    private static readonly List<string> Failures = new List<string>();
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool State(EnemyAI __instance, int stateIndex) { __instance.currentBehaviourStateIndex = stateIndex; return false; }
    private static object Get(object o, string name) => AccessTools.Field(o.GetType(), name).GetValue(o);
    private static void Set(object o, string name, object value) => AccessTools.Field(o.GetType(), name).SetValue(o, value);
    private static object Call(Type t, string name, params object[] args) => AccessTools.Method(t, name).Invoke(null, args);
    private static object Invoke(object o, string name, params object[] args) => AccessTools.Method(o.GetType(), name).Invoke(o, args);
    private static void Check(bool value, string reason) { if (!value) Failures.Add(reason); }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".kiwiThreat");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var registry = assembly.GetType(ns + "BlacksiteMonsterCombatAdapterRegistry", true);
        // Absent on the unchanged tree; every case below then reproduces the shipped defect.
        var patches = assembly.GetType(ns + "BlacksiteKiwiThreatPatches", false);
        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance; var oldNetwork = GameNetworkManager.Instance; var oldManager = RoundManager.Instance;
        Failures.Clear();
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix)
        { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteKiwiThreatChecks), prefix)); }

        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    Patch(AccessTools.Method(type, name), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourState"), nameof(State));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            Patch(AccessTools.Method(typeof(EnemyAI), "ChangeOwnershipOfEnemy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SetDestinationToPosition"), nameof(True));
            Patch(AccessTools.Method(typeof(EnemyAI), "PathIsIntersectedByLineOfSight"), nameof(False));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "BreakIntoShip"), nameof(False));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "SyncWatchingThreatServerRpc"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "AddToThreatsHoldingEggListServerRpc"), nameof(Skip));
            // :623 builds a NetworkObjectReference from an unspawned fixture NetworkObject, which
            // both the constructor and the implicit conversion refuse. Delivery is the boundary; the
            // decision to re-sync is not, and it still runs.
            Patch(AccessTools.Constructor(typeof(NetworkObjectReference), new[] { typeof(NetworkObject) }), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkObjectReference), "op_Implicit", new[] { typeof(NetworkObject) }), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(registry, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(registry, "CollectSoldiers"), nameof(Skip));
            if (patches != null)
            {
                Patch(AccessTools.Method(patches, "IsServerAuthority"), nameof(Server));
                AccessTools.Method(patches, "Apply").Invoke(null, new object[] { harmony });
            }

            var round = Make("KiwiFixtureRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.livingPlayers = 1; round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            var manager = Make("KiwiFixtureRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.tempColliderResults = new Collider[64];
            var network = Make("KiwiFixtureNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var localPlayer = Make("KiwiFixtureLocalPlayer").AddComponent<FixturePlayer>();
            network.localPlayerController = localPlayer; localPlayer.transform.position = new Vector3(900, 0, 900);

            // No world geometry near the bird on purpose: GiantKiwiAI's own sight linecast uses mask
            // 33556737, and a fixture floor on layer 11 would occlude every candidate.
            var kiwi = (GiantKiwiAI)Make("FixtureKiwiBird").AddComponent<FixtureKiwi>();
            kiwi.transform.position = new Vector3(700, 0, 700);
            kiwi.eye = Make("FixtureKiwiEye").transform; kiwi.eye.SetParent(kiwi.transform); kiwi.eye.localPosition = Vector3.up;
            kiwi.agent = kiwi.gameObject.AddComponent<NavMeshAgent>();
            kiwi.creatureAnimator = kiwi.gameObject.AddComponent<Animator>();
            kiwi.creatureSFX = kiwi.gameObject.AddComponent<AudioSource>(); kiwi.creatureVoice = kiwi.creatureSFX;
            kiwi.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            kiwi.stunNormalizedTimer = -1f; kiwi.enemyHP = 5; kiwi.AIIntervalTime = 1f;
            kiwi.birdNest = Make("FixtureKiwiNest"); kiwi.birdNest.transform.position = kiwi.transform.position;
            kiwi.searchForLostEgg = new AISearchRoutine();
            // GiantKiwiAI.Start seeds these; it is a fixture boundary (it spawns a nest and eggs over
            // the network), and RoundManager.RandomNumberInRadius dereferences the seed.
            Set(kiwi, "birdRandom", new System.Random(947));
            Set(kiwi, "idleRandom", new System.Random(12));
            var egg = Make("FixtureKiwiNestEgg").AddComponent<FixtureKiwiEgg>();
            egg.transform.position = kiwi.transform.position;
            kiwi.eggs = new List<KiwiBabyItem> { egg };

            // Layer 19 is the body layer GiantKiwiAI.visibleThreatsMask (524296) scans, and vanilla
            // resolves IVisibleThreat on the COLLIDER's own transform, so the fixture candidate
            // collider sits on the soldier root. Which authored capsule the shipped prefab presents
            // to that overlap is a live question; run 2 proves at least one of them resolves.
            EnemyAI Soldier(string name, Vector3 position)
            {
                var soldier = (EnemyAI)Make(name).AddComponent(soldierType);
                soldier.transform.position = position;
                soldier.gameObject.layer = 19;
                var body = soldier.gameObject.AddComponent<BoxCollider>();
                body.size = new Vector3(.75f, 1.8f, .75f); body.center = Vector3.up;
                soldier.stunNormalizedTimer = -1f;
                return soldier;
            }
            var a = Soldier("KiwiCorpseSoldierA", kiwi.transform.position + Vector3.forward * 1.2f);
            var b = Soldier("KiwiLivingSoldierB", kiwi.transform.position + Vector3.forward * 8f);
            Physics.SyncTransforms();

            var watching = AccessTools.Field(typeof(GiantKiwiAI), "watchingThreat");
            var attacking = AccessTools.Field(typeof(GiantKiwiAI), "attackingThreat");
            var thieves = (IList)AccessTools.Field(typeof(GiantKiwiAI), "seenThreatsHoldingEgg").GetValue(kiwi);
            var seeing = AccessTools.Field(typeof(GiantKiwiAI), "timeSinceSeeingThreat");
            var scan = AccessTools.Method(typeof(GiantKiwiAI), "CheckLOSForCreatures");

            void Hold(EnemyAI soldier, int state)
            {
                watching.SetValue(kiwi, soldier); attacking.SetValue(kiwi, soldier);
                kiwi.currentBehaviourStateIndex = state;
                seeing.SetValue(kiwi, 0f);
                thieves.Clear(); thieves.Add(soldier.transform);
                if (patches != null) Call(patches, "Reset");
            }

            // B1. The bird holds soldier A in both fields and has A's transform marked as an egg
            // thief. A dies the way the runtime kills him - isEnemyDead, then HandleDeadState, which
            // disables every collider so the 40 m overlap can never re-scan the body - and the
            // release runs through exactly the entry BlacksiteSoldierAI.KillEnemy already calls.
            try
            {
                Hold(a, 1);
                a.isEnemyDead = true;
                AccessTools.Method(soldierType, "HandleDeadState").Invoke(a, null);
                Physics.SyncTransforms();
                Check((int)AccessTools.Method(soldierType, "GetThreatLevel").Invoke(a, new object[] { kiwi.eye.position }) == 0,
                    "B1 a corpse still reports a non-zero IVisibleThreat threat level");
                Check((int)AccessTools.Method(soldierType, "GetThreatLevel").Invoke(b, new object[] { kiwi.eye.position }) > 0,
                    "B1 a living soldier must still report a threat level");
                if (patches != null) Call(patches, "ReleaseDeadThreat", kiwi, a);
                Check(watching.GetValue(kiwi) == null && attacking.GetValue(kiwi) == null,
                    "B1 bird still targets the corpse: watching=" + (watching.GetValue(kiwi) == null ? "null" : "corpse")
                        + " attacking=" + (attacking.GetValue(kiwi) == null ? "null" : "corpse"));
                Check(!thieves.Contains(a.transform), "B1 the corpse is still marked as an egg thief");

                // The registry path: the ledger's release was the no-op that made every release line in
                // run 2 bookkeeping only. Drive it through NotifySoldierUnavailable, as KillEnemy does.
                Hold(a, 1);
                var targets = (IDictionary)AccessTools.Field(registry, "Targets").GetValue(null); targets.Clear();
                var scratch = (IList)AccessTools.Field(registry, "SoldierScratch").GetValue(null); scratch.Clear();
                var stateType = registry.GetNestedType("TargetState", BindingFlags.NonPublic);
                var targetState = Activator.CreateInstance(stateType, true);
                AccessTools.Field(stateType, "Soldier").SetValue(targetState, a);
                targets[kiwi] = targetState;
                AccessTools.Method(registry, "NotifySoldierUnavailable").Invoke(null, new object[] { a });
                Check(watching.GetValue(kiwi) == null && attacking.GetValue(kiwi) == null,
                    "B1 the passive ledger's release is still a no-op: the bird keeps the corpse through NotifySoldierUnavailable");
                Check(!thieves.Contains(a.transform), "B1 NotifySoldierUnavailable left the corpse on the egg-thief list");
                targets.Clear();

                // The S12 U3 entry: a LIVING soldier stays marked for the whole round in vanilla, so
                // avoidance is unachievable after one mistake. U3's latch calls this when it cools.
                thieves.Clear(); thieves.Add(b.transform);
                bool pruned = patches != null && (bool)Call(patches, "PruneLiveSoldier", kiwi, b.transform);
                Check(pruned && !thieves.Contains(b.transform), "B1 PruneLiveSoldier cannot clear a living soldier's egg-thief mark");
            }
            catch (Exception e) { Failures.Add("B1 threw: " + e.GetBaseException().Message); }

            // B2. The real vanilla interval. State 2, the corpse in both fields, one nest egg and a
            // living soldier eight metres out. Vanilla's :621 stickiness cannot replace a threat that
            // is nearer the protected position than the living squad, so on the unchanged tree the
            // bird keeps the corpse and :1929-1935 pins timeSinceSeeingThreat at zero forever.
            try
            {
                Hold(a, 2);
                b.gameObject.SetActive(true); Physics.SyncTransforms();
                kiwi.DoAIInterval();
                Check(ReferenceEquals(watching.GetValue(kiwi), b),
                    "B2 bird still targets the corpse: watchingThreat is not the living soldier after one AI interval");
                Check(ReferenceEquals(attacking.GetValue(kiwi), b),
                    "B2 vanilla :1943 did not reassign attackingThreat to the living soldier");
                Check(attacking.GetValue(kiwi) != null,
                    "B2 a state-2 release must never leave attackingThreat null: GiantKiwiAI.cs:1903 dereferences it before its own null check");

                // The same adoption through the scan vanilla uses in states 0 and 1.
                Hold(a, 1);
                if (patches != null) Call(patches, "ReleaseDeadThreat", kiwi, a);
                bool found = (bool)scan.Invoke(kiwi, new object[] { kiwi.transform.position, false, false });
                Check(found && ReferenceEquals(watching.GetValue(kiwi), b),
                    "B2 the released bird did not adopt the nearest living threat through the vanilla :621 branch");
            }
            catch (Exception e) { Failures.Add("B2 threw: " + e.GetBaseException().Message); }

            // B3. Nothing living to adopt. timeSinceSeeingThreat must accumulate and :1970 must leave
            // state 2 within four seconds - and the interval must not throw, which is the whole reason
            // the release keeps attackingThreat non-null while state 2 is held.
            try
            {
                Hold(a, 2);
                b.gameObject.SetActive(false); Physics.SyncTransforms();
                for (int i = 0; i < 5 && kiwi.currentBehaviourStateIndex == 2; i++) kiwi.DoAIInterval();
                Check((float)seeing.GetValue(kiwi) > 4f,
                    "B3 timeSinceSeeingThreat never passed the shipped 4 s give-up: " + seeing.GetValue(kiwi));
                Check(kiwi.currentBehaviourStateIndex == 1,
                    "B3 the bird never left state 2 with no living threat: state=" + kiwi.currentBehaviourStateIndex);
                b.gameObject.SetActive(true);
            }
            catch (Exception e) { Failures.Add("B3 threw (the state-2 interval must survive a released threat): " + e.GetBaseException().Message); }

            // B4. The review's first flag. HitEnemy with playerWhoHit null - exactly what a soldier
            // rifle passes - takes the nearest layer-19 collider within 6 m of the eye and indexes
            // tempColliderResults[-1] when that overlap is empty, AFTER the damage has landed.
            try
            {
                kiwi.transform.position = new Vector3(900, 0, 940);
                a.gameObject.SetActive(false); b.gameObject.SetActive(false); Physics.SyncTransforms();
                kiwi.enemyHP = 5; kiwi.isEnemyDead = false;
                kiwi.HitEnemy(1, null, false, -1);
                Check(kiwi.enemyHP == 4, "B4 the empty-overlap hit did not apply its damage: enemyHP=" + kiwi.enemyHP);
                a.gameObject.SetActive(true); b.gameObject.SetActive(true);
                kiwi.transform.position = new Vector3(700, 0, 700); Physics.SyncTransforms();
            }
            catch (Exception e) { Failures.Add("B4 HitEnemy threw on an empty 6 m overlap (GiantKiwiAI.cs:3343-3359 indexes -1): " + e.GetBaseException().Message); }

            if (Failures.Count > 0)
                throw new Exception("REPRO #947 S12 U1 (" + Failures.Count + "): " + string.Join(" | ", Failures.ToArray()));
            Debug.Log("PASS kiwi dead-threat release (#947 S12 U1): installed vanilla GiantKiwiAI bodies only; "
                + "assumes ScandalsTweaks, Buttery Fixes, LethalElements, ReXuvination and Spawn Cycle Fixes are absent.");
        }
        finally
        {
            server = true;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            harmony.UnpatchSelf();
        }
    }
}
