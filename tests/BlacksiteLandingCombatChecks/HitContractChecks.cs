using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

// #1219 F1. The one hit resolver, the monster damage table and the baton victim flash, measured on
// the production paths the 2026-09-26 playtest broke.
//
// Rows (Run):
//  (a) A player 3 m from the swinger with a huge non-trigger child box around him - the vanilla
//      Player prefab's LineOfSightCube, layer 18, at the size the round-2 log printed
//      (10.84 x 5.49 x 11.74) - is not struck. The old body picker took that box as the player's
//      body, so every capsule the swing laid overlapped "the player" (log 74516: range=1.09 while
//      [Sighting] said 5.64).
//  (b) The same player, box and all, at 1.2 m IS struck, and the confirmed hit's [UAT][Baton] line
//      carries dist= (root to root) within MaxReach(Humanoid) + 0.5 m and collider= naming the
//      player's own controller capsule; the impact payload's world point lies on that capsule.
//  (c) A Coil-Head moving by its own native verdict (stoppingMovement false) touching a soldier lands
//      CaptureKillRawDamage (#1262 P5: coil-head contact is lethal), once per native 0.2 s window.
//  (d) R5 A1a COIL_PLAYER_GAZE_NOT_A_GATE (#1293 R5, D3): the same touch while a player's camera is
//      on the coil still kills - the gate is vanilla's own on the native verdict, never a second
//      observer test (the pass-7 "cause=observed-by=player" refusal) - and once the verdict is
//      frozen the touch is refused with cause=frozen.
//  (e) An enemy type with no table row touching a soldier takes the documented generic contact
//      damage with exactly one `fallback=default` line for the type, and no line anywhere says the
//      old "no simulated damage fallback".
//  (f) #1293 R5 (D3): a squadmate facing the coil freezes it through the native observer injection
//      (AddSoldierObservers) and the frozen coil lands nothing, with one cause=frozen line per 2 s;
//      turned away, the coil moves again and the touch lands; state 0 refuses once with cause=state=0.
//  (g) A Giant swing commits through the real engagement gate, briefly loses physical line of
//      sight, then lands at Giant-only root range after cover clears, before another combat think.
//  (h) The body cache shares real resolver results, invalidates changed/dead contacts and
//      disabled/inactive/destroyed colliders, and never caches a null: a body switched on later
//      (a camouflage dropped) is found on the very next read (#1233 S6, rule 1).
//  (i) #1233 S6 (rule 5), the engagement gate on unfamiliar geometry. A plain EnemyAI the squad has
//      no row, adapter or class for, standing inside its own generic contact reach and in plain
//      view: with its EnemyAICollisionDetect body switched off (camouflage), or with a solid body
//      and no EnemyAICollisionDetect at all, the member's own acquisition returns NO target, the
//      sighting is still in the squad table (#1293 R1: the member's own perception pass writes it as
//      a Saw row his own eyes hold), the baton says NoTarget/not hittable and the carrier's cargo
//      latch stays unarmed. The same creature with a body but 8 m away and showing no threat is
//      knowledge too. With a body AND in reach it is acquired, the baton measures its body, the
//      cargo latch arms, and the Combat goal is the body, not a stale interaction destination.
//      #1293 R2: a witness escort's latch frees nobody - neither the threat tick nor a direct hit
//      drops his record (custody is not in his hands); a drive carrier's frees his hands on both.
//
// RunFlashCapture samples the production envelope and per-victim budget at 60 fps using the
// authored contracts prefab. This built-in fixture does not judge an HDRP material. It owns the
// victim-wrapped shell and thin world widths, the surface contact (A5, #1271 S6), follow and expiry.
//
// Honest limits, the same ones BlacksiteMeleeConnectChecks states: the animator is sampled by hand
// on production's own 60 Hz grid; the sweep, the resolver, the occlusion casts, the contact table
// and every observer test are production and run on real colliders; network dispatch, player damage
// application and the soldier's HitEnemy are boundaries and are counted rather than applied.
public static class BlacksiteHitContractChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Fps = 60f, Dt = 1f / Fps;
    private static double clock;
    private static readonly List<GameObject> owned = new List<GameObject>();
    private static readonly List<string> failures = new List<string>();
    private static readonly List<string> lines = new List<string>();

    private static bool Skip() => false;
    // #1293 R2: the carrier's hand-free drop, counted rather than applied.
    private static int drops;
    private static bool Drop() { drops++; return false; }
    private static bool True(ref bool __result) { __result = true; return false; }
    // A null player is not eligible: the controller asks IsValidPlayer(null) on every MONSTER
    // contact before it looks at the enemy, and an unconditional "yes" would aim at nobody.
    private static bool LivePlayer(object[] __args, ref bool __result) { __result = __args[0] != null; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool State(EnemyAI __instance, int stateIndex) { __instance.currentBehaviourStateIndex = stateIndex; return false; }
    private static bool CaptureLog(string area, string message) { lines.Add("[UAT][" + area + "] " + message); return false; }

    // The boundaries, counted. Nothing about the decision that reaches them is stubbed.
    private static int playerDamage, impactRpcs, enemyHits;
    private static readonly List<Vector3> impactPoints = new List<Vector3>();
    private static bool PlayerDamage() { playerDamage++; return false; }
    // BatonImpactClientRpc(ulong victimId, Vector3 worldPoint, Vector3 localPoint, Vector3 localNormal):
    // an unspawned NetworkBehaviour cannot send, so the send is counted and its world point kept.
    private static bool ImpactRpc(object[] __args)
    {
        impactRpcs++;
        foreach (var argument in __args) if (argument is Vector3 point) { impactPoints.Add(point); break; }
        return false;
    }
    private static bool EnemyHit() { enemyHits++; return false; }
    private static readonly List<int> monsterRaw = new List<int>();
    private static readonly List<EnemyAI> monsterAttackers = new List<EnemyAI>();
    private static void RecordMonsterDamage(EnemyAI attacker, int rawDamage) { monsterRaw.Add(rawDamage); monsterAttackers.Add(attacker); }
    private static int bodyResolutions;
    private static void BodyResolved() { bodyResolutions++; }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static object Static(Type t, string n, params object[] a) => AccessTools.Method(t, n).Invoke(null, a);
    private static void Check(bool ok, string why) { if (!ok) failures.Add(why); }
    private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string F3(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int c = Array.IndexOf(args, "-contractsBundlePath"), e = Array.IndexOf(args, "-equipmentBundlePath");
        if (c < 0 || e < 0) { Debug.LogWarning("UNRESOLVED hit contract: pass contracts and equipment bundles"); return; }

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var batonPolicy = assembly.GetType(Ns + "BlacksiteBatonPolicy", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteBatonSnapshot", true);
        var spawnStateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteBatonPhase", true);
        var geometryType = assembly.GetType(Ns + "BlacksiteEngagementGeometry", true);
        var profileType = assembly.GetType(Ns + "BlacksiteBodyProfile", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var bridge = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
        var registry = assembly.GetType(Ns + "BlacksiteMonsterCombatAdapterRegistry", true);
        float ActiveFrom(int s) => (float)AccessTools.Method(batonPolicy, "ActiveFrom", new[] { typeof(int) }).Invoke(null, new object[] { s });
        float ActiveUntil(int s) => (float)AccessTools.Method(batonPolicy, "ActiveUntil", new[] { typeof(int) }).Invoke(null, new object[] { s });
        float Duration(int s) => (float)AccessTools.Method(batonPolicy, "Duration", new[] { typeof(int) }).Invoke(null, new object[] { s });
        // No fallbacks: a renamed constant must fail the row that reads it, not measure a guess.
        var maxReachCall = AccessTools.Method(geometryType, "MaxReach");
        var defaultDamageField = AccessTools.Field(bridge, "DefaultContactDamage");
        if (maxReachCall == null || defaultDamageField == null)
            throw new Exception("#1219 F1: BlacksiteEngagementGeometry.MaxReach or BlacksiteVanillaMonsters.DefaultContactDamage is missing - "
                + $"maxReach={maxReachCall != null} defaultContactDamage={defaultDamageField != null}");
        float humanoidReach = (float)maxReachCall.Invoke(null, new object[] { Enum.Parse(profileType, "Humanoid") });
        int defaultDamage = Convert.ToInt32(defaultDamageField.GetValue(null));

        var harmony = new Harmony(parent.Id + ".hitContract");
        AssetBundle contracts = null, equipment = null;
        NavMeshData surface = null; NavMeshDataInstance mesh = default;
        bool ownsContracts = false, ownsEquipment = false;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        int savedEyeMask = savedRound != null ? savedRound.collidersRoomDefaultAndFoliage : 0;
        PlayerControllerB[] savedPlayers = savedRound != null ? savedRound.allPlayerScripts : null;
        bool savedAttempted = false; object savedBundle = null; bool restoreAssets = false;
        clock = 11000d;
        failures.Clear(); owned.Clear(); lines.Clear();
        var evidence = new List<string>();
        void Prefix(MethodBase method, string name)
        {
            if (method == null) throw new Exception("#1219 F1: the hit-contract fixture boundary is missing for " + name);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), name));
        }
        try
        {
            foreach (string lifecycle in new[] { "Awake", "Start", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var m = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (m != null) Prefix(m, nameof(Skip)); }
            Prefix(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), nameof(Skip));
            Prefix(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            Prefix(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Prefix(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Prefix(AccessTools.Method(bridge, "Authority"), nameof(True));
            Prefix(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), nameof(LivePlayer));
            Prefix(AccessTools.Method(soldierType, "GetServerTime"), nameof(Clock));
            Prefix(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            foreach (var name in new[] { "NotifyAttackedByEnemy", "UpdatePoseFlagsServer" })
                Prefix(AccessTools.Method(soldierType, name), nameof(Skip));
            Prefix(AccessTools.Method(soldierType, "DropCarriedDriveServer"), nameof(Drop));
            Prefix(AccessTools.Method(soldierType, "ApplyAuthoritativePlayerDamage"), nameof(PlayerDamage));
            Prefix(AccessTools.Method(soldierType, "BatonImpactClientRpc"), nameof(ImpactRpc));
            Prefix(AccessTools.Method(soldierType, "BatonStunClientRpc"), nameof(Skip));
            Prefix(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            // The soldier's own HitEnemy is the boundary the monster rows count through; the raw
            // amount is recorded one step earlier, where the table hands it to the soldier.
            Prefix(AccessTools.Method(soldierType, "HitEnemy"), nameof(Skip));
            harmony.Patch(AccessTools.Method(soldierType, "ApplyVanillaMonsterDamage"),
                postfix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(RecordMonsterDamage)));
            Prefix(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Prefix(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureLog));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteHitContractChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(spawnStateType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteHitContractChecks), nameof(WriteVariable)).MakeGenericMethod(spawnStateType)));
            foreach (var overload in typeof(AudioSource).GetMethods().Where(m => m.Name == "PlayOneShot"))
                Prefix(overload, nameof(Skip));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) Prefix(startup, nameof(Skip));
            if (RoundManager.Instance == null)
            { var host = new GameObject("HitContractRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("HitContractStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            // Layer 0 only for sight, as the melee fixtures have it: the LineOfSightCube (18), the
            // player (3) and every enemy body (19) are outside it, so line of sight is never what
            // decides these rows - the resolver is.
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;
            StartOfRound.Instance.collidersRoomDefaultAndFoliage = 1;
            StartOfRound.Instance.allPlayerScripts = Array.Empty<PlayerControllerB>();

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(ground);
            ground.name = "HitContractGround"; ground.layer = 0;
            ground.transform.position = new Vector3(0, -.1f, 0); ground.transform.localScale = new Vector3(60, .2f, 60);
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            surface = NavMeshBuilder.BuildNavMeshData(settings,
                new List<NavMeshBuildSource> { new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(new Vector3(0, -.1f, 0), Quaternion.identity, Vector3.one),
                    size = new Vector3(60, .2f, 60), area = 0 } },
                new Bounds(Vector3.zero, new Vector3(80, 20, 80)), Vector3.zero, Quaternion.identity);
            mesh = NavMesh.AddNavMeshData(surface);

            var openContracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
            var openEquipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime") != null);
            contracts = openContracts ?? AssetBundle.LoadFromFile(args[c + 1]);
            equipment = openEquipment ?? AssetBundle.LoadFromFile(args[e + 1]);
            ownsContracts = openContracts == null; ownsEquipment = openEquipment == null;
            Check(contracts != null && equipment != null, "the hit-contract fixture loads the actual contracts and equipment bundles");
            if (contracts == null || equipment == null) throw new Exception(string.Join(" | ", failures));
            savedAttempted = (bool)AccessTools.Field(assetsType, "_attempted").GetValue(null);
            savedBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
            restoreAssets = true;
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            ((IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();
            var prefab = contracts.LoadAsset<GameObject>("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
            Check(prefab != null, "the hit-contract fixture loads the actual soldier visual prefab");
            if (prefab == null) throw new Exception(string.Join(" | ", failures));

            // ================= (a)/(b): the swept hit against a player ============================
            var go = new GameObject("HitContractRaider"); owned.Add(go); go.transform.position = Vector3.zero;
            var agent = go.AddComponent<NavMeshAgent>();
            var soldier = (EnemyAI)go.AddComponent(soldierType);
            soldier.agent = agent;
            Call(Prop(soldier, "Navigator"), "Bind", agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 12190UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 12190UL);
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
            AccessTools.Method(soldierType, "UpdateEquipmentPresentation").Invoke(soldier, null);
            var sweep = AccessTools.Method(soldierType, "TickBatonSweep");
            var batonHand = (Transform)Get(soldier, "_batonHand");
            var batonModel = (GameObject)Get(soldier, "_batonModel");
            Check(batonHand != null && batonModel != null, "the production presentation built the actual baton sockets and model from the bundle");
            if (batonHand == null || batonModel == null) throw new Exception(string.Join(" | ", failures));
            batonModel.transform.SetParent(batonHand, false);
            batonModel.transform.localPosition = Vector3.zero; batonModel.transform.localRotation = Quaternion.identity;

            // The player as the shovel sees him: PlayerControllerB on the collider's own object, on
            // the Player layer, with the controller-sized capsule the melee fixtures measure against
            // (a CharacterController added in batch mode is invisible to overlap queries, see
            // BlacksiteMeleeReachChecks). Under him, the vanilla Player prefab's LineOfSightCube:
            // layer 18, NOT a trigger, at the size log line 74516 printed, centred on the root so it
            // swallows the swinger at 3 m exactly as it swallowed member 1 in round 2.
            var playerRoot = new GameObject("HitContractPlayer"); owned.Add(playerRoot); playerRoot.layer = 3;
            var player = playerRoot.AddComponent<FixturePlayer>();
            player.isInsideFactory = false; player.isPlayerControlled = true; player.isPlayerDead = false;
            var playerBody = playerRoot.AddComponent<CapsuleCollider>();
            playerBody.radius = .4f; playerBody.height = 2.5f; playerBody.center = new Vector3(0, 1.28f, 0);
            var sightCube = new GameObject("LineOfSightCube"); sightCube.layer = 18;
            sightCube.transform.SetParent(playerRoot.transform, false);
            sightCube.transform.localPosition = new Vector3(0, 5.49f * .5f, 0);
            var sightBox = sightCube.AddComponent<BoxCollider>();
            sightBox.size = new Vector3(10.84f, 5.49f, 11.74f); sightBox.isTrigger = false;
            Physics.SyncTransforms();

            var hitTargets = Get(soldier, "_batonHitTargets");
            var baton = Get(soldier, "_baton");
            bool Sweep(int swing)
            {
                var state = Prop(baton, "Value");
                Set(state, "Phase", Enum.Parse(phaseType, "Swing")); Set(state, "Swing", (byte)swing);
                Set(state, "Started", 11000d); Set(state, "Sequence", (uint)(12190 + swing));
                Set(baton, "m_InternalValue", state);
                Call(hitTargets, "Clear");
                Set(soldier, "_hasBatonHead", false);
                Set(soldier, "_batonLastElapsed", 0f);
                playerDamage = impactRpcs = enemyHits = 0; impactPoints.Clear(); lines.Clear();
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1;
                int last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    float elapsed = frame * Dt;
                    clock = 11000d + elapsed;
                    animator.Play("BatonAttack" + swing, 0, elapsed / Duration(swing));
                    animator.Update(0f);
                    sweep.Invoke(soldier, null);
                }
                return playerDamage > 0 || impactRpcs > 0;
            }
            void Place(float distance)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                playerRoot.transform.SetPositionAndRotation(Vector3.forward * distance, Quaternion.Euler(0, 180, 0));
                Physics.SyncTransforms();
            }

            // (a) 3 m, the box around him: no swing may land.
            for (int swing = 0; swing < 3; swing++)
            {
                Place(3f);
                bool hit = Sweep(swing);
                var batonLines = lines.Where(l => l.StartsWith("[UAT][Baton]")).ToList();
                evidence.Add($"a.swing{swing}=" + (hit ? "HIT" : "miss") + $",damage={playerDamage},rpc={impactRpcs}"
                    + (batonLines.Count > 0 ? ",lines=" + string.Join(" / ", batonLines) : string.Empty));
                Check(!hit && playerDamage == 0 && impactRpcs == 0,
                    $"F1 (a): swing {swing} does not strike a player 3.00 m away through the LineOfSightCube around him: "
                    + $"damage={playerDamage} rpc={impactRpcs} lines={string.Join(" / ", batonLines)}");
                Check(!lines.Any(l => l.Contains("LineOfSightCube")),
                    $"F1 (a): no hit or contact line names the LineOfSightCube on swing {swing}: {string.Join(" / ", lines)}");
            }
            // (a) the range gate, on the same resolver: the production engagement decision for that
            // player at 3 m measures his capsule, not the box, and does not commit a swing.
            var engage = AccessTools.Method(soldierType, "ResolveBatonEngagement", new[] { typeof(PlayerControllerB), typeof(EnemyAI) });
            Check(engage != null, "F1 (a): the production baton engagement decision is reachable");
            if (engage != null)
            {
                Place(3f);
                var ready = Prop(baton, "Value");
                Set(ready, "Phase", Enum.Parse(phaseType, "Ready")); Set(ready, "Swing", (byte)0);
                Set(ready, "Started", 11000d); Set(ready, "Sequence", (uint)12200);
                Set(baton, "m_InternalValue", ready);
                Set(soldier, "_nextSwing", 0);
                clock = 11000d; lines.Clear();
                engage.Invoke(soldier, new object[] { player, null });
                string phase = Get(Prop(baton, "Value"), "Phase").ToString();
                float gateRange = Convert.ToSingle(Get(soldier, "_batonRange"), CultureInfo.InvariantCulture);
                string blocked = (string)Prop(soldier, "BatonBlockedReason");
                evidence.Add($"a.gate=phase:{phase},range:{F(gateRange)},blocked:{blocked}");
                Check(phase != "Swing",
                    $"F1 (a): the range gate does not commit a swing at a player 3.00 m away inside a LineOfSightCube: phase={phase}, range={F(gateRange)}, blocked={blocked}");
                Check(gateRange >= 3f - playerBody.radius - .1f,
                    $"F1 (a): the gate measures the player's own capsule, not the box around him: range={F(gateRange)} m at a 3.00 m root distance, blocked={blocked}");
            }

            // (b) 1.2 m, the same box: struck, measured root to root, on his own capsule.
            int hits = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                Place(1.2f);
                bool hit = Sweep(swing);
                // ", victim=" and not "refused victim=": an invariant refusal carries dist= too.
                var hitLine = lines.FirstOrDefault(l => l.StartsWith("[UAT][Baton]") && l.Contains(", victim=player:"));
                evidence.Add($"b.swing{swing}=" + (hit ? "hit" : "miss") + $",damage={playerDamage},rpc={impactRpcs}"
                    + (hitLine != null ? ",line=" + hitLine : string.Empty));
                if (!hit) continue;
                hits++;
                Check(playerDamage == 1 && impactRpcs == 1,
                    $"F1 (b): swing {swing} strikes the player once and sends one impact: damage={playerDamage} rpc={impactRpcs}");
                Check(hitLine != null, $"F1 (b): swing {swing}'s confirmed hit writes its [UAT][Baton] victim=player line: {string.Join(" / ", lines)}");
                if (hitLine == null) continue;
                var dist = Regex.Match(hitLine, @"dist=(-?[0-9]+(?:\.[0-9]+)?)");
                var collider = Regex.Match(hitLine, @"collider=([^,\s]+)");
                Check(dist.Success && collider.Success, $"F1 (b): the hit line carries dist= and collider=: {hitLine}");
                if (dist.Success)
                {
                    float measured = float.Parse(dist.Groups[1].Value, CultureInfo.InvariantCulture);
                    Check(measured <= humanoidReach + .5f,
                        $"F1 (b): dist={F(measured)} is within reach + 0.5 = {F(humanoidReach)} + 0.50 m");
                    Check(Mathf.Abs(measured - 1.2f) <= .05f,
                        $"F1 (b): dist= is the root-to-root distance, 1.20 m here: dist={F(measured)}");
                }
                if (collider.Success)
                    Check(collider.Groups[1].Value == playerRoot.name,
                        $"F1 (b): collider= names the player's own capsule ({playerRoot.name}), not {collider.Groups[1].Value}");
                if (impactPoints.Count == 1)
                {
                    float off = Vector3.Distance(playerBody.ClosestPoint(impactPoints[0]), impactPoints[0]);
                    evidence.Add($"b.swing{swing}.point={impactPoints[0].ToString("F3")},offCapsule={F3(off)}");
                    Check(off <= .02f, $"F1 (b): the impact payload's world point lies on the player's capsule: {F3(off)} m off it");
                }
            }
            Check(hits > 0, $"F1 (b): at least one authored swing strikes a player 1.20 m away with the LineOfSightCube still around him: hits={hits}");
            playerRoot.SetActive(false); go.SetActive(false); Physics.SyncTransforms();

            // ================= (c)/(d)/(e): the contact table ======================================
            var round = StartOfRound.Instance;
            var worldAt = new Vector3(18f, 0f, -18f);
            GameObject Make(string name) { var host = new GameObject(name); owned.Add(host); return host; }
            EnemyAI Native(Type type, string name, Vector3 position, Quaternion rotation)
            {
                var host = Make(name);
                var enemy = (EnemyAI)host.AddComponent(type);
                enemy.transform.SetPositionAndRotation(position, rotation);
                enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f; enemy.isOutside = true; enemy.isEnemyDead = false;
                enemy.enemyType = ScriptableObject.CreateInstance<EnemyType>(); enemy.enemyType.enemyName = name;
                // #1262 P4: a stand-in for a stunnable class, so a baton member may acquire it; the keeper sets false.
                enemy.enemyType.canBeStunned = true;
                enemy.agent = host.AddComponent<NavMeshAgent>(); enemy.agent.Warp(position);
                enemy.creatureAnimator = host.AddComponent<Animator>();
                enemy.creatureSFX = host.AddComponent<AudioSource>(); enemy.creatureVoice = enemy.creatureSFX;
                enemy.eye = Make(name + "Eye").transform; enemy.eye.SetParent(enemy.transform, false); enemy.eye.localPosition = Vector3.up * 1.6f;
                enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                // The vanilla shape the soldier's own hit capsule meets: a trigger on the Enemies
                // layer carrying EnemyAICollisionDetect for its main script.
                var body = Make(name + "Collision"); body.layer = 19;
                body.transform.SetParent(enemy.transform, false);
                var capsule = body.AddComponent<CapsuleCollider>(); capsule.radius = .5f; capsule.height = 2f; capsule.center = Vector3.up; capsule.isTrigger = true;
                body.AddComponent<FixtureCollision>().mainScript = enemy;
                return enemy;
            }
            Collider BodyOf(EnemyAI enemy) => enemy.GetComponentInChildren<EnemyAICollisionDetect>(true).GetComponent<Collider>();
            EnemyAI Member(string name, Vector3 position, Quaternion rotation)
            {
                var member = (EnemyAI)Make(name).AddComponent(soldierType);
                member.transform.SetPositionAndRotation(position, rotation);
                var memberAgent = member.gameObject.AddComponent<NavMeshAgent>(); memberAgent.Warp(position);
                member.agent = memberAgent;
                Call(Prop(member, "Navigator"), "Bind", memberAgent);
                member.stunNormalizedTimer = -1f; member.isOutside = true; member.isEnemyDead = false;
                // A member in the world is configured; an un-configured one is a stowed rider (#1283 S7a).
                var memberSpawn = Get(member, "_spawnState"); var memberState = Prop(memberSpawn, "Value");
                Set(memberState, "IsConfigured", true); Set(memberSpawn, "m_InternalValue", memberState);
                Static(bridge, "Register", member);
                return member;
            }
            void Touch(EnemyAI member, EnemyAI enemy)
            {
                Static(bridge, "CollectSoldiers");
                Call(member, "OnCollideWithEnemy", BodyOf(enemy), enemy);
            }
            SpringManAI Coil(string name)
            {
                // Fresh per row, so no native clock or NextHit entry carries between them. Exactly the
                // armed state VanillaRosterChecks drives its Contact rows from: chasing, off cooldown,
                // its hit window clear, and moving by its own stop/go verdict - the gate under test.
                var coil = (SpringManAI)Native(typeof(FixtureCoil), name, worldAt + Vector3.forward, Quaternion.Euler(0, 180, 0));
                coil.currentBehaviourStateIndex = 1;
                coil.timeAtLastCooldown = Time.realtimeSinceStartup - 1f;
                Set(coil, "hitPlayerTimer", -1f); Set(coil, "stoppingMovement", false); Set(coil, "setOnCooldown", false);
                return coil;
            }
            void ResetDamage() { monsterRaw.Clear(); monsterAttackers.Clear(); lines.Clear(); }

            Static(bridge, "Reset");
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            // The touched member faces +Z, straight at the coil 1 m ahead. A squadmate 5 m to his
            // side faces away: registered, living, and not looking.
            var touched = Member("HitContractTouched", worldAt, Quaternion.identity);
            var mate = Member("HitContractMate", worldAt + Vector3.right * 5f, Quaternion.Euler(0, 180, 0));
            Physics.SyncTransforms();

            // (c) #1293 R5 (D3): the gate is vanilla SpringManAI.OnCollideWithPlayer's own on the native
            // fields. Moving by its own verdict (stoppingMovement false), the touch is lethal - #1262 P5's
            // CaptureKillRawDamage, read from the policy so a renamed constant fails here, not a guess.
            int lethal = (int)AccessTools.Field(assembly.GetType(Ns + "BlacksiteCombatPolicy", true), "CaptureKillRawDamage").GetValue(null);
            var coilClocks = (IDictionary)AccessTools.Field(bridge, "NextHit").GetValue(null);
            // A landed touch writes the table's NextHit and the coil's native hit timer, and Time.time
            // cannot move inside one editor call; re-arm both so the next touch reaches the gate again.
            void Rearm(SpringManAI coil) { coilClocks.Remove(coil); Set(coil, "hitPlayerTimer", -1f); }
            var coilC = Coil("HitContractCoilC");
            Physics.SyncTransforms();
            ResetDamage();
            Touch(touched, coilC);
            int rawC = monsterRaw.Sum();
            evidence.Add($"c=raw:{string.Join("/", monsterRaw)}");
            Check(monsterRaw.Count == 1 && rawC == lethal && monsterAttackers[0] == coilC,
                $"#1262 P5 (c): a moving Coil-Head touching a soldier kills him (CaptureKillRawDamage {lethal}): raw={string.Join("/", monsterRaw)}");
            Touch(touched, coilC);
            Check(monsterRaw.Count == 1,
                $"F1 (c): and only once inside its native 0.2 s window: applications={monsterRaw.Count}");
            coilC.gameObject.SetActive(false);

            // (d) R5 A1a COIL_PLAYER_GAZE_NOT_A_GATE: a player's camera on the coil reaches the contact gate
            // only through the native verdict, never as a second observer test (the pass-7 live failure:
            // "cause=observed-by=player=..." while the native coil was moving). The player stands 7 m out on
            // the far side of the coil, further than the member, so he is never the "better" target, and
            // faces it, so vanilla's own look test says he sees it. The verdict is written as the native
            // Update leaves it - moving a frame before his stop lands, then frozen - because this fixture
            // does not run that Update (VanillaRosterChecks' physical encounter does).
            var watcherRoot = Make("HitContractWatcher"); watcherRoot.layer = 3;
            var watcher = watcherRoot.AddComponent<FixturePlayer>();
            watcher.isInsideFactory = false; watcher.isPlayerControlled = true; watcher.isPlayerDead = false;
            watcher.playerUsername = "HitContractWatcher";
            var eye = Make("HitContractWatcherEye");
            eye.transform.SetParent(watcherRoot.transform, false);
            eye.transform.localPosition = Vector3.up * 1.6f;
            watcher.gameplayCamera = eye.AddComponent<Camera>(); watcher.gameplayCamera.enabled = false;
            watcher.playerEye = eye.transform;
            var coilD = Coil("HitContractCoilD");
            watcherRoot.transform.position = worldAt + Vector3.forward * 7f;
            Vector3 look = coilD.transform.position + Vector3.up * 1.6f - (watcherRoot.transform.position + Vector3.up * 1.6f);
            watcherRoot.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(look, Vector3.up), Vector3.up);
            eye.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            Physics.SyncTransforms();
            round.allPlayerScripts = new PlayerControllerB[] { watcher };
            bool vanillaSight = watcher.HasLineOfSightToPosition(coilD.transform.position + Vector3.up * 1.6f, 68f, 30);
            bool vanillaCone = coilD.PlayerHasHorizontalLOS(watcher);
            Check(vanillaSight && vanillaCone,
                $"R5 A1a (d) setup: by vanilla's own tests the player is looking at the coil: HasLineOfSightToPosition={vanillaSight} PlayerHasHorizontalLOS={vanillaCone}");
            ResetDamage();
            Touch(touched, coilD);
            evidence.Add($"d.moving=raw:{string.Join("/", monsterRaw)},sight={vanillaSight},cone={vanillaCone},lines={string.Join(" / ", lines)}");
            Check(monsterRaw.Count == 1 && monsterRaw[0] == lethal,
                $"R5 A1a (d) COIL_PLAYER_GAZE_NOT_A_GATE FAIL: a Coil-Head moving by its own verdict kills the soldier it touches "
                + $"while a player looks at it (CaptureKillRawDamage {lethal}): raw={string.Join("/", monsterRaw)} lines=[{string.Join(" / ", lines)}]");
            // ...and once the verdict lands (his gaze freezes it natively), the same touch is refused as frozen.
            Rearm(coilD);
            Set(coilD, "stoppingMovement", true);
            ResetDamage();
            Touch(touched, coilD);
            evidence.Add($"d.frozen=raw:{string.Join("/", monsterRaw)},lines={string.Join(" / ", lines)}");
            Check(monsterRaw.Count == 0 && lines.Any(l => l.EndsWith("cause=frozen.", StringComparison.Ordinal)),
                $"R5 A1a (d): the natively frozen coil lands nothing and names the gate (cause=frozen): raw={string.Join("/", monsterRaw)} lines=[{string.Join(" / ", lines)}]");
            coilD.gameObject.SetActive(false);
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            watcherRoot.SetActive(false);
            Physics.SyncTransforms();

            // (f) #1293 R5 (D3): a squadmate's gaze reaches the contact gate only through the native freeze.
            // The mate is a rifle (Equipment 0) 2 m from the coil, facing it; the touched member turns his
            // back, so the soldiers BlacksiteCoilObservationPatch adds to the native stop/go local are the
            // mate or nobody, and the verdict is written as the native Update leaves it for that set.
            var closeCoil = Coil("HitContractCloseCoil");
            List<string> Refusals(string cause) => lines.Where(l => l == $"[UAT][Monster] coil contact refused: id={closeCoil.GetInstanceID()}, "
                + $"member={Prop(touched, "MemberIndex")}, cause={cause}.").ToList();
            mate.transform.SetPositionAndRotation(closeCoil.transform.position + Vector3.right * 2f,
                Quaternion.LookRotation(Vector3.left, Vector3.up));
            touched.transform.rotation = Quaternion.Euler(0, 180, 0);
            var mateSpawn = Get(mate, "_spawnState");
            var mateState = Prop(mateSpawn, "Value");
            Set(mateState, "IsConfigured", true); Set(mateState, "Equipment", (byte)0); Set(mateState, "MemberIndex", 1);
            Set(mateSpawn, "m_InternalValue", mateState);
            Physics.SyncTransforms();
            bool mateFreezes = (bool)Static(bridge, "AddSoldierObservers", false, closeCoil);
            bool touchedSees = (bool)Static(bridge, "SoldierSees", touched, closeCoil, 30f, 68f);
            Set(closeCoil, "stoppingMovement", mateFreezes);
            ResetDamage();
            Touch(touched, closeCoil);
            Touch(touched, closeCoil);
            var frozenLines = Refusals("frozen");
            evidence.Add($"f.watched=mateFreezes:{mateFreezes},touchedSees:{touchedSees},raw:{string.Join("/", monsterRaw)},lines={string.Join(" / ", lines)}");
            Check(!(bool)Prop(mate, "UsesBaton") && mateFreezes && !touchedSees && monsterRaw.Count == 0,
                $"#1293 R5 (f): a squadmate facing the coil from 2 m freezes it natively and the frozen coil strikes nobody it touches: "
                + $"mateFreezes={mateFreezes},touchedSees={touchedSees},raw={string.Join("/", monsterRaw)}");
            // #1262 P5 acceptance 4: one [UAT][Monster] line names the gate that held, once per cause per 2 s.
            Check(frozenLines.Count == 1,
                $"#1293 R5 (f): two refused touches inside 2 s write exactly one 'coil contact refused ... cause=frozen' "
                + $"line naming the touched member: {frozenLines.Count} of [{string.Join(" / ", lines)}]");
            // Turned away, nobody holds it: the verdict is moving again and the same touch lands.
            mate.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Physics.SyncTransforms();
            bool awayFreezes = (bool)Static(bridge, "AddSoldierObservers", false, closeCoil);
            Set(closeCoil, "stoppingMovement", awayFreezes);
            ResetDamage();
            Touch(touched, closeCoil);
            evidence.Add($"f.turnedAway=freezes:{awayFreezes},raw:{string.Join("/", monsterRaw)}");
            Check(!awayFreezes && monsterRaw.Count == 1 && monsterRaw[0] == lethal && monsterAttackers[0] == closeCoil,
                $"#1293 R5 (f): with the squadmate turned away the coil moves again and the touch lands CaptureKillRawDamage: "
                + $"freezes={awayFreezes},raw={string.Join("/", monsterRaw)}");
            // The state gate names itself too: a coil out of its chase state refuses with cause=state=0, once.
            Rearm(closeCoil);
            closeCoil.currentBehaviourStateIndex = 0;
            ResetDamage();
            Touch(touched, closeCoil);
            Touch(touched, closeCoil);
            var stateLines = Refusals("state=0");
            evidence.Add($"f.state0=raw:{string.Join("/", monsterRaw)},lines={string.Join(" / ", lines)}");
            Check(monsterRaw.Count == 0 && stateLines.Count == 1,
                $"#1262 P5 (f): a coil in state 0 lands nothing and writes exactly one 'cause=state=0' refusal line for two touches: "
                + $"raw={string.Join("/", monsterRaw)},lines={stateLines.Count} of [{string.Join(" / ", lines)}]");
            closeCoil.currentBehaviourStateIndex = 1;
            touched.transform.rotation = Quaternion.identity;
            closeCoil.gameObject.SetActive(false);
            mate.transform.SetPositionAndRotation(worldAt + Vector3.right * 5f, Quaternion.Euler(0, 180, 0));
            Physics.SyncTransforms();

            // (e) An enemy type with no table row: the generic rule, logged once per type. The type is
            // this fixture's own (FixtureHitContractEnemy), so no earlier group can have spent its
            // once-per-type line, and it is a plain EnemyAI: no vanilla damage field to read.
            Static(diagnosticsType, "Reset");
            ResetDamage();
            var strayA = Native(typeof(FixtureHitContractEnemy), "HitContractStrayA", worldAt + Vector3.forward, Quaternion.Euler(0, 180, 0));
            Physics.SyncTransforms();
            Touch(touched, strayA);
            Touch(touched, strayA);
            int firstApplications = monsterRaw.Count;
            var rawA = monsterRaw.ToList();
            strayA.gameObject.SetActive(false);
            var strayB = Native(typeof(FixtureHitContractEnemy), "HitContractStrayB", worldAt + Vector3.forward, Quaternion.Euler(0, 180, 0));
            Physics.SyncTransforms();
            Touch(touched, strayB);
            // The registry's own verdict on the type: its one table read refuses a type with no row
            // (the default row is Unsupported). Driven directly because nothing on the contact path has to reach it.
            var passive = AccessTools.Method(registry, "PassiveAcquires");
            Check(passive != null && !(bool)passive.Invoke(null, new object[] { strayB }),
                "F1 (e): the passive-acquire ledger's table read refuses a type with no table row");
            var fallbackLines = lines.Where(l => l.Contains("fallback=default")).ToList();
            var oldWording = lines.Where(l => l.Contains("no simulated damage fallback")).ToList();
            evidence.Add($"e.default={defaultDamage},strayA=raw:{string.Join("/", rawA)},all=raw:{string.Join("/", monsterRaw)},"
                + $"fallbackLines={fallbackLines.Count}:{string.Join(" / ", fallbackLines)}");
            Check(firstApplications == 1 && rawA.Count == 1 && rawA[0] == defaultDamage && monsterAttackers[0] == strayA,
                $"F1 (e): an enemy type with no table row lands the documented default contact damage ({defaultDamage}) once per cooldown: raw={string.Join("/", rawA)}");
            Check(monsterRaw.Count == 2 && monsterRaw[1] == defaultDamage && monsterAttackers[1] == strayB,
                $"F1 (e): a second instance of that type has its own clock and lands the default too: raw={string.Join("/", monsterRaw)}");
            Check(fallbackLines.Count == 1 && fallbackLines[0].Contains(nameof(FixtureHitContractEnemy)),
                $"F1 (e): exactly one fallback=default line for the type across two instances and three touches: {string.Join(" / ", fallbackLines)}");
            Check(oldWording.Count == 0,
                $"F1 (e): no line says the old 'no simulated damage fallback': {string.Join(" / ", oldWording)}");
            // The cached native-field accessor must read each instance's current value, not cache
            // the first damage value. Non-positive exposed values use the same safe default.
            strayB.gameObject.SetActive(false);
            foreach (int fieldDamage in new[] { 47, 73, 0 })
            {
                ResetDamage();
                var nativeDamage = Native(typeof(FixtureHitContractNativeDamage), "HitContractNativeDamage",
                    worldAt + Vector3.forward, Quaternion.Euler(0, 180, 0));
                Set(nativeDamage, "playerDamage", fieldDamage);
                Physics.SyncTransforms();
                Touch(touched, nativeDamage);
                int expected = fieldDamage > 0 ? fieldDamage : defaultDamage;
                Check(monsterRaw.Count == 1 && monsterRaw[0] == expected,
                    $"F1 native damage field {fieldDamage}: expected {expected}, got {string.Join("/", monsterRaw)}");
                evidence.Add($"e.nativeField={fieldDamage},raw={string.Join("/", monsterRaw)}");
                nativeDamage.gameObject.SetActive(false);
            }
            Static(bridge, "Reset");

            // (g) Keep the committed swing's contact/profile production-owned. The fixture owns
            // only a ready weapon, a native Giant body and a piece of cover that crosses its sight.
            // #1262 P4: the body stands for the Giant PROFILE, not a keeper - stunnable, so the baton engages it.
            go.SetActive(true);
            soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            agent.Warp(Vector3.zero);
            const float giantDistance = 2.8f;
            var giant = Native(typeof(FixtureGiant), "HitContractGiant", Vector3.forward * giantDistance, Quaternion.Euler(0, 180, 0));
            giant.enemyHP = 20; giant.enemyType.canBeStunned = true;
            var giantBody = (CapsuleCollider)BodyOf(giant);
            giantBody.radius = 1.2f; giantBody.height = 4f; giantBody.center = Vector3.up * 2f;
            Physics.SyncTransforms();
            float giantReach = (float)maxReachCall.Invoke(null, new object[] { Enum.Parse(profileType, "Giant") });
            float rootSlack = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteHitResolver", true), "RootReachSlack").GetValue(null);
            Check(giantDistance > humanoidReach + rootSlack && giantDistance <= giantReach,
                $"F1 (g) setup: {F(giantDistance)} m is outside the Humanoid hit wall {F(humanoidReach + rootSlack)} "
                + $"and inside the Giant gate {F(giantReach)}");
            clock = 12000d;
            AccessTools.Method(soldierType, "SetBatonPhase", new[] { phaseType })
                .Invoke(soldier, new[] { Enum.Parse(phaseType, "Ready") });
            Set(soldier, "_nextSwing", 0);
            string committed = engage.Invoke(soldier, new object[] { null, giant }).ToString();
            var committedState = Prop(baton, "Value");
            string committedPhase = Get(committedState, "Phase").ToString();
            uint committedSequence = (uint)Get(committedState, "Sequence");
            double committedAt = (double)Get(committedState, "Started");
            int giantSwing = (byte)Get(committedState, "Swing");
            Check(committed == "Firing" && committedPhase == "Swing",
                $"F1 (g): the real Giant engagement commits a swing at 2.8 m: readiness={committed},phase={committedPhase}");
            var cover = Make("HitContractGiantSightCover");
            cover.layer = 0; cover.transform.position = new Vector3(0, 3, 1.4f);
            cover.AddComponent<BoxCollider>().size = new Vector3(8, 8, .2f);
            Physics.SyncTransforms();
            clock = committedAt + .14d;
            string lost = engage.Invoke(soldier, new object[] { null, giant }).ToString();
            var lostState = Prop(baton, "Value");
            Check(lost == "LostSight" && Get(lostState, "Phase").ToString() == "Swing"
                && (uint)Get(lostState, "Sequence") == committedSequence && (double)Get(lostState, "Started") == committedAt,
                $"F1 (g): physical cover gives LostSight without replacing the committed swing: readiness={lost},phase={Get(lostState, "Phase")}");
            cover.SetActive(false); Physics.SyncTransforms();
            // Do NOT re-engage after the cover clears: the hit can precede the next think, and a
            // fresh engagement would hide the stale-profile bug by measuring Giant again.
            enemyHits = impactRpcs = playerDamage = 0; impactPoints.Clear(); lines.Clear();
            Static(diagnosticsType, "Reset");
            int giantFirst = Mathf.FloorToInt(ActiveFrom(giantSwing) / Dt) - 1;
            int giantLast = Mathf.CeilToInt(ActiveUntil(giantSwing) / Dt) + 1;
            for (int frame = giantFirst; frame <= giantLast; frame++)
            {
                float elapsed = frame * Dt;
                clock = committedAt + elapsed;
                animator.Play("BatonAttack" + giantSwing, 0, elapsed / Duration(giantSwing));
                animator.Update(0f);
                sweep.Invoke(soldier, null);
            }
            Check(enemyHits == 1 && impactRpcs == 1 && playerDamage == 0,
                $"F1 (g): the committed Giant swing survives LostSight and lands once at Giant-only root range: "
                + $"enemyHits={enemyHits},rpc={impactRpcs},playerDamage={playerDamage},lines={string.Join(" / ", lines)}");
            Check(impactPoints.Count == 1 && Vector3.Distance(giantBody.ClosestPoint(impactPoints[0]), impactPoints[0]) <= .02f,
                "F1 (g): the single impact payload lies on the Giant's real collider");
            evidence.Add($"g=commit:{committed},lost:{lost},range:{F(giantDistance)},hits:{enemyHits},rpc:{impactRpcs}");
            Static(bridge, "Reset");
            giant.gameObject.SetActive(false); Physics.SyncTransforms();

            // #1262 P4 keeper-sweep: the same 2.8 m and the same Giant-sized body, but a keeper
            // (canBeStunned false). The engagement refuses it before measuring it, so no engagement can
            // commit a swing at it; the swing is therefore forced through it by Sweep, which drives the
            // committed phase directly as rows (a)/(b) do, and it is the sweep's own gate under test.
            var keeper = Native(typeof(FixtureGiant), "HitContractKeeper", Vector3.forward * giantDistance, Quaternion.Euler(0, 180, 0));
            keeper.enemyHP = 20; keeper.enemyType.canBeStunned = false;
            var keeperBody = (CapsuleCollider)BodyOf(keeper);
            keeperBody.radius = 1.2f; keeperBody.height = 4f; keeperBody.center = Vector3.up * 2f;
            soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            agent.Warp(Vector3.zero);
            Physics.SyncTransforms();
            clock = 13000d;
            AccessTools.Method(soldierType, "SetBatonPhase", new[] { phaseType })
                .Invoke(soldier, new[] { Enum.Parse(phaseType, "Ready") });
            Set(soldier, "_nextSwing", 0);
            uint keeperSequence = (uint)Get(Prop(baton, "Value"), "Sequence");
            string keeperReadiness = engage.Invoke(soldier, new object[] { null, keeper }).ToString();
            var keeperState = Prop(baton, "Value");
            float keeperRange = Convert.ToSingle(Get(soldier, "_batonRange"), CultureInfo.InvariantCulture);
            Check(keeperReadiness == "NoTarget" && Get(keeperState, "Phase").ToString() == "Ready"
                && (uint)Get(keeperState, "Sequence") == keeperSequence && keeperRange < 0f && Get(soldier, "_batonContactBody") == null,
                $"#1262 P4 keeper-sweep: the baton engagement refuses a keeper at {F(giantDistance)} m before measuring its body and commits "
                + $"nothing: readiness={keeperReadiness},phase={Get(keeperState, "Phase")},range={F(keeperRange)},blocked={Get(soldier, "_batonBlocked")}");
            string keeperTag = "enemy:" + keeper.GetInstanceID();
            int keeperSeen = 0, keeperCandidates = 0, keeperHits = 0, keeperRpcs = 0;
            var keeperLines = new List<string>();
            for (int swing = 0; swing < 3; swing++)
            {
                Static(diagnosticsType, "Reset");
                Sweep(swing);
                keeperHits += enemyHits; keeperRpcs += impactRpcs;
                keeperCandidates += (int)Get(soldier, "_batonSweepCandidates");
                if (((HashSet<int>)Get(soldier, "_batonSweepColliders")).Contains(keeperBody.GetInstanceID())) keeperSeen++;
                keeperLines.AddRange(lines.Where(l => l.Contains(keeperTag)));
            }
            Check(keeperSeen > 0 && keeperCandidates == 0 && keeperHits == 0 && keeperRpcs == 0 && keeperLines.Count == 0,
                $"#1262 P4 keeper-sweep: swings forced through a keeper's collider at {F(giantDistance)} m meet it and never make it a candidate or "
                + $"land: swingsThatMetIt={keeperSeen}/3,candidates={keeperCandidates},enemyHits={keeperHits},rpc={keeperRpcs},"
                + $"lines naming it=[{string.Join(" / ", keeperLines)}]");
            evidence.Add($"keeperSweep=engage:{keeperReadiness},met:{keeperSeen}/3,candidates:{keeperCandidates},hits:{keeperHits},rpc:{keeperRpcs}");
            keeper.gameObject.SetActive(false); Physics.SyncTransforms();
            RunEngagementGateChecks(assembly, harmony, soldier, evidence, worldAt);
            RunBodyCacheChecks(assembly, harmony, soldier);

            Debug.Log("F1_HIT reach=" + F(humanoidReach) + " " + string.Join(" | ", evidence));
            if (failures.Count > 0) throw new Exception(string.Join(" | ", failures));
            Debug.Log("PASS built hit contract: (a) no baton hit on a player 3 m away inside a non-trigger LineOfSightCube; (b) a hit at 1.2 m "
                + "with dist= root to root inside reach + 0.5 and collider= his own capsule; (c) a moving Coil-Head touching a soldier "
                + "kills (CaptureKillRawDamage) once per native window; (e) an enemy type with no "
                + "table row lands the documented default with one fallback=default line and no 'no simulated damage fallback' line.");
            Debug.Log("PASS R5 A1a (d) COIL_PLAYER_GAZE_NOT_A_GATE: a player looking at a moving Coil-Head does not stop its lethal touch; "
                + "the native frozen verdict refuses it with cause=frozen.");
            Debug.Log("PASS #1293 R5 (f) coil native freeze: a rifle facing the coil from 2 m freezes it and the frozen coil lands nothing, with one "
                + "cause=frozen refusal line per 2 s; turned away the touch kills again; state 0 refuses once with cause=state=0.");
            Debug.Log("PASS F1 committed Giant profile: real commit -> LostSight -> one physical hit and impact at 2.8 m without another engagement.");
            Debug.Log("PASS F1 contact body cache: a null is re-asked every read and a late body is found at once; changed/destroyed contacts and disabled/inactive/destroyed colliders invalidate.");
            Debug.Log("PASS #1233 S6 engagement gate: a camouflaged or EnemyAICollisionDetect-less unfamiliar enemy in reach and in view is a sighting, not a target - no cargo latch, baton NoTarget; the same body out of reach with no threat is knowledge; in reach it is acquired, measured, the latch arms and the Combat goal is the body. #1293 R2: the armed latch and a direct hit leave a witness escort holding his prisoner, while a drive carrier frees his hands on both.");
            Debug.Log("PASS #1262 P4 keeper-sweep: a baton neither commits to nor lands a swing on a keeper; its colliders are not sweep candidates.");
        }
        finally
        {
            Static(bridge, "Reset");
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            foreach (var o in owned) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            owned.Clear();
            if (restoreAssets)
            {
                AccessTools.Field(assetsType, "_bundle").SetValue(null, savedBundle);
                AccessTools.Field(assetsType, "_attempted").SetValue(null, savedAttempted);
                ((IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();
            }
            if (ownsEquipment && equipment != null) equipment.Unload(true);
            if (ownsContracts && contracts != null) contracts.Unload(true);
            if (savedRound != null)
            {
                Singleton(typeof(StartOfRound), savedRound);
                savedRound.collidersAndRoomMaskAndDefault = savedMask;
                savedRound.collidersRoomDefaultAndFoliage = savedEyeMask;
                savedRound.allPlayerScripts = savedPlayers;
            }
            if (savedManager != null) Singleton(typeof(RoundManager), savedManager);
            harmony.UnpatchSelf();
        }
    }

    // ================= (i) #1233 S6: the engagement gate on unfamiliar geometry =================
    // The member is a protected carrier for these rows and nothing else is stubbed on the decision:
    // the member's perception pass, the engagement gate, the acquisition, the per-frame cargo latch,
    // the direct-damage path, the baton's own engagement decision and the combat controller's target
    // selection are all production. DropCarriedDriveServer is the counted boundary; whether this
    // member escorts a witness is the fixture's (TryGetEscortedWitness). #1293 R1: the squad table
    // is the fixture's (no mission, so no director): TryGetWorld hands it to the member, and the
    // fixture runs the member's PerceiveServer - the director pass's per-member half - where the
    // vision scan used to be asked.
    private static bool gateCarrier, gateEscorting;
    private static object gateWorld;
    private static bool Carrier(ref bool __result) { __result = gateCarrier; return false; }
    private static bool GateWorld(object[] __args, ref bool __result) { __args[0] = gateWorld; __result = gateWorld != null; return false; }
    private static bool Escorting(object[] __args, ref bool __result) { __args[0] = null; __result = gateEscorting; return false; }

    private static void RunEngagementGateChecks(Assembly assembly, Harmony parent, EnemyAI soldier, List<string> evidence, Vector3 worldAt)
    {
        var soldierType = soldier.GetType();
        var resolver = assembly.GetType(Ns + "BlacksiteHitResolver", true);
        var applyDamage = AccessTools.Method(soldierType, "ApplyDamageServer");
        var escorting = AccessTools.Method(soldierType, "TryGetEscortedWitness");
        var find = AccessTools.Method(soldierType, "TryFindCombatTarget");
        var perceive = AccessTools.Method(soldierType, "PerceiveServer");
        var worldType = assembly.GetType(Ns + "BlacksiteWorldModel", true);
        var tryGetRow = AccessTools.Method(worldType, "TryGet");
        var worldReset = AccessTools.Method(worldType, "Reset");
        var slotProperty = AccessTools.Property(soldierType, "PerceptionSlot");
        var engageable = AccessTools.Method(soldierType, "ContactEngageable");
        var tickCargo = AccessTools.Method(soldierType, "TickCargoThreatServer");
        var engage = AccessTools.Method(soldierType, "ResolveBatonEngagement", new[] { typeof(PlayerControllerB), typeof(EnemyAI) });
        var ensureController = AccessTools.Method(soldierType, "EnsureCombatController");
        var combatGoal = AccessTools.Property(soldierType, "CombatGoal");
        var phaseType = assembly.GetType(Ns + "BlacksiteBatonPhase", true);
        var setPhase = AccessTools.Method(soldierType, "SetBatonPhase", new[] { phaseType });
        var carrierGetter = AccessTools.PropertyGetter(soldierType, "IsObjectiveCarrier");
        Check(applyDamage != null && escorting != null && find != null && perceive != null && engageable != null && tickCargo != null && engage != null
              && ensureController != null && combatGoal != null && carrierGetter != null && slotProperty != null,
            "#1233 S6 (i): the damage path, the escort read, the acquisition, the member's perception pass, the engagement gate, the cargo "
            + "tick, the baton decision, the controller and the Combat goal are all reachable from the fixture");
        if (applyDamage == null || escorting == null || find == null || perceive == null || engageable == null || tickCargo == null || engage == null
            || ensureController == null || combatGoal == null || carrierGetter == null || slotProperty == null) return;

        var harmony = new Harmony(parent.Id + ".engagementGate");
        harmony.Patch(carrierGetter, prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(Carrier)));
        harmony.Patch(AccessTools.Method(soldierType, "TryGetWorld"), prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(GateWorld)));
        harmony.Patch(escorting, prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(Escorting)));
        gateWorld = Activator.CreateInstance(worldType, true);
        object savedSlot = slotProperty.GetValue(soldier);
        slotProperty.SetValue(soldier, 0);
        var spawned = RoundManager.Instance.SpawnedEnemies;
        if (spawned == null) RoundManager.Instance.SpawnedEnemies = spawned = new List<EnemyAI>();
        int spawnedBefore = spawned.Count;
        try
        {
            gateCarrier = true;
            Vector3 at = new Vector3(-worldAt.x, 0f, -worldAt.z);
            soldier.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.forward, Vector3.up));
            soldier.agent.Warp(at);

            // An enemy the squad knows nothing about: a plain EnemyAI with no adapter, no contact
            // row and no class. `detect` builds the vanilla hittable shape (a trigger on the Enemies
            // layer carrying EnemyAICollisionDetect); without it the body is a SOLID capsule on the
            // same layer that any ray would strike and vanilla's shovel would never resolve.
            EnemyAI Stranger(string name, Vector3 position, bool detect)
            {
                var host = new GameObject(name); owned.Add(host);
                var enemy = (EnemyAI)host.AddComponent<FixtureHitContractEnemy>();
                // #1293 R1: the squad table keys the sighting by NetworkObjectId, so each stranger has its own.
                var net = host.AddComponent<NetworkObject>();
                ulong id = 12330UL + (ulong)owned.Count;
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(enemy, id);
                enemy.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.back, Vector3.up));
                enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f; enemy.isOutside = true; enemy.isEnemyDead = false;
                enemy.enemyType = ScriptableObject.CreateInstance<EnemyType>(); enemy.enemyType.enemyName = name;
                // #1262 P4: stunnable, so the baton member's acquisition (IsAttackableBy) still admits it.
                enemy.enemyType.canBeStunned = true;
                enemy.agent = host.AddComponent<NavMeshAgent>(); enemy.agent.Warp(position);
                enemy.creatureAnimator = host.AddComponent<Animator>();
                enemy.creatureSFX = host.AddComponent<AudioSource>(); enemy.creatureVoice = enemy.creatureSFX;
                var eye = new GameObject(name + "Eye"); owned.Add(eye);
                enemy.eye = eye.transform; enemy.eye.SetParent(enemy.transform, false); enemy.eye.localPosition = Vector3.up * 1.6f;
                enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                var body = new GameObject(name + "Body"); body.layer = 19;
                body.transform.SetParent(enemy.transform, false);
                var capsule = body.AddComponent<CapsuleCollider>(); capsule.radius = .5f; capsule.height = 2f; capsule.center = Vector3.up; capsule.isTrigger = detect;
                if (detect) body.AddComponent<FixtureCollision>().mainScript = enemy;
                spawned.Add(enemy);
                Physics.SyncTransforms();
                return enemy;
            }
            void Fresh()
            {
                // The latch and the acquisition cache are the member's own retained state; a row
                // starts with neither, exactly as a carrier that has sensed nothing yet. The cache is
                // keyed on the squad table's ChangeCount; int.MinValue matches no table.
                Set(soldier, "_cargoThreatUntil", 0f);
                Set(soldier, "_acquiredChangeCount", int.MinValue);
                Set(soldier, "_acquiredEnemy", null); Set(soldier, "_acquiredPlayer", null);
                worldReset.Invoke(gateWorld, null);
                var controller = Get(soldier, "_combatController");
                if (controller != null) Call(controller, "Reset");
                Static(resolver, "Reset");
                // Row (g) leaves a committed swing in flight; every baton decision here starts armed.
                setPhase.Invoke(soldier, new[] { Enum.Parse(phaseType, "Ready") });
                Set(soldier, "_nextSwing", 0);
                drops = 0;
                lines.Clear();
            }
            // A deactivated fixture enemy leaves the round's roster too, as a despawned one does.
            void Retire(EnemyAI enemy)
            {
                enemy.gameObject.SetActive(false); spawned.Remove(enemy); Physics.SyncTransforms();
            }
            // The member's own look at the world (the pass's per-member half), then whether the table
            // holds this enemy as a Saw row his own eyes have: a sighting, whatever the acquisition does.
            bool Sighted(EnemyAI enemy)
            {
                perceive.Invoke(soldier, new object[] { gateWorld, Time.time });
                var args = new object[] { enemy.NetworkObjectId, null };
                if (!(bool)tryGetRow.Invoke(gateWorld, args)) return false;
                object row = args[1];
                return Get(row, "Source").ToString() == "Saw" && Get(row, "Class").ToString() == "Monster"
                    && (bool)Call(row, "SeenByMember", 0);
            }
            EnemyAI Acquired(out bool found)
            {
                var args = new object[] { null, null };
                found = (bool)find.Invoke(soldier, args);
                return (EnemyAI)args[1];
            }
            bool Gate(EnemyAI enemy) => (bool)engageable.Invoke(soldier, new object[] { enemy });
            string Baton(EnemyAI enemy) => engage.Invoke(soldier, new object[] { null, enemy }).ToString();
            string Blocked() => (string)Get(soldier, "_batonBlocked");

            void ExpectKnowledge(EnemyAI enemy, string row, string why)
            {
                Fresh();
                bool sighted = Sighted(enemy);
                bool gate = Gate(enemy);
                EnemyAI target = Acquired(out bool found);
                tickCargo.Invoke(soldier, null);
                bool latched = (bool)Prop(soldier, "HasImmediateCargoThreat");
                string readiness = Baton(enemy);
                evidence.Add($"i.{row}=sighted:{sighted},gate:{gate},"
                    + $"found:{found},latch:{latched},drops:{drops},baton:{readiness}/{Blocked()}");
                Check(sighted,
                    $"#1233 S6 (i) {row}: {why} - the member's perception pass holds it as a sighting in the squad table (#1293 R1: a Saw "
                    + "Monster row his own eyes hold)");
                Check(!gate, $"#1233 S6 (i) {row}: {why} - the engagement gate refuses it");
                Check(!found && target == null, $"#1233 S6 (i) {row}: {why} - the acquisition returns no target: found={found}, target={(target != null ? target.name : "none")}");
                Check(!latched && drops == 0,
                    $"#1233 S6 (i) {row}: {why} - the carrier's cargo latch stays unarmed and nothing is dropped: latch={latched}, drops={drops}");
            }

            // (i-1) Visible, inside its own generic contact reach, and its hittable body switched
            // off - the camouflage case of round 3 (2026-09-27, t=1158.72) on geometry that is not
            // a Dreadweaver's.
            var camouflaged = Stranger("HitContractGateCamouflaged", at + Vector3.forward * 2f, detect: true);
            camouflaged.GetComponentInChildren<Collider>().enabled = false; Physics.SyncTransforms();
            ExpectKnowledge(camouflaged, "camouflaged", "a body switched off inside native reach");
            Check(Baton(camouflaged) == "NoTarget" && Blocked() == "not hittable",
                $"#1233 S6 (i) camouflaged: the baton's own decision agrees with the gate - NoTarget, not hittable: readiness={Baton(camouflaged)}, blocked={Blocked()}");
            Retire(camouflaged);

            // (i-2) Visible, in reach, a solid body on the Enemies layer and NO EnemyAICollisionDetect
            // anywhere under it: a modded creature vanilla's shovel cannot resolve.
            var stranger = Stranger("HitContractGateStranger", at + Vector3.forward * 2f, detect: false);
            ExpectKnowledge(stranger, "noDetect", "a solid body with no EnemyAICollisionDetect inside native reach");
            Check(Baton(stranger) == "NoTarget" && Blocked() == "not hittable",
                $"#1233 S6 (i) noDetect: the baton refuses it as not hittable too: readiness={Baton(stranger)}, blocked={Blocked()}");
            Retire(stranger);

            // (i-3) A perfectly hittable body, seen at 8 m, hunting nobody, having hurt nobody, and
            // outside its own native reach: knowledge until it qualifies.
            var distant = Stranger("HitContractGateDistant", at + Vector3.forward * 8f, detect: true);
            ExpectKnowledge(distant, "distant", "a hittable body 8 m away showing no threat");

            // (i-4) The same creature two metres away: its native attack can reach this member, so
            // it is acquired, the baton measures ITS body, the latch arms, and the Combat goal is that
            // body rather than any earlier destination. #1293 R2: this member escorts a witness, so
            // the armed latch drops nothing.
            distant.transform.position = at + Vector3.forward * 2f; distant.agent.Warp(distant.transform.position); Physics.SyncTransforms();
            Fresh();
            gateEscorting = true;
            bool reachSighted = Sighted(distant);
            bool reachGate = Gate(distant);
            EnemyAI reachTarget = Acquired(out bool reachFound);
            tickCargo.Invoke(soldier, null);
            bool reachLatched = (bool)Prop(soldier, "HasImmediateCargoThreat");
            int escortThreatDrops = drops;
            string reachReadiness = Baton(distant);
            var measuredBody = (Collider)Get(soldier, "_batonContactBody");
            var distantBody = distant.GetComponentInChildren<Collider>();
            ensureController.Invoke(soldier, null);
            var controller = Get(soldier, "_combatController");
            AccessTools.Method(controller.GetType(), "SelectTarget").Invoke(controller, new object[] { null, distant, false });
            var goal = (Vector3?)combatGoal.GetValue(soldier);
            float goalOff = goal.HasValue ? Vector3.Distance(distantBody.ClosestPoint(goal.Value), goal.Value) : float.NaN;
            evidence.Add($"i.reachable=sighted:{reachSighted},gate:{reachGate},found:{reachFound},latch:{reachLatched},"
                + $"escortDrops:{escortThreatDrops},baton:{reachReadiness}/{Blocked()},body:{(measuredBody != null ? measuredBody.name : "none")},goal:{(goal.HasValue ? goal.Value.ToString("F2") : "none")},goalOffBody:{F3(goalOff)}");
            Check(reachSighted,
                "#1233 S6 (i) reachable: the member's perception pass holds the reachable aggressor as a sighting in the squad table");
            Check(reachGate && reachFound && reachTarget == distant,
                $"#1233 S6 (i) reachable: the gate admits it and the acquisition returns it: gate={reachGate}, found={reachFound}, target={(reachTarget != null ? reachTarget.name : "none")}");
            Check(reachLatched && escortThreatDrops == 0,
                $"#1293 R2 (i) reachable: the cargo latch arms and a witness escort keeps his prisoner - the threat tick drops nothing: latch={reachLatched}, drops={escortThreatDrops}");
            Check(reachReadiness != "NoTarget" && ReferenceEquals(measuredBody, distantBody),
                $"#1233 S6 (i) reachable: the baton engages and measures the creature's own body: readiness={reachReadiness}, blocked={Blocked()}, body={(measuredBody != null ? measuredBody.name : "none")}");
            Check(goal.HasValue && goalOff <= 1.5f,
                $"#1233 S6 (i) reachable: the Combat goal is the body ({F3(goalOff)} m off its collider), not a stale destination: goal={(goal.HasValue ? goal.Value.ToString("F2") : "none")}");

            // #1293 R2: a direct hit on the escort arms the same latch and still drops nothing; the
            // same threat and the same hit on a drive carrier free his hands, so the row reaches the
            // drop and the escort is the only thing that withholds it. After the baton and goal rows:
            // the hit's own reaction turns him toward the stimulus.
            var spawnVariable = Get(soldier, "_spawnState");
            object spawnBeforeHits = Prop(spawnVariable, "Value");
            // The fixture's soldier is configured with no health, so the first hit kills him and
            // ApplyDamageServer refuses every later one (IsDead). Each hit lands on the same living
            // member: 3 health, alive, written back before it.
            object living = Prop(spawnVariable, "Value");
            Set(living, "Health", 3); Set(living, "IsDead", false);
            Quaternion facingBeforeHits = soldier.transform.rotation;
            drops = 0;
            Set(spawnVariable, "m_InternalValue", living);
            applyDamage.Invoke(soldier, new object[] { 1, null });
            int escortHitDrops = drops;
            gateEscorting = false;
            drops = 0;
            tickCargo.Invoke(soldier, null);
            int carrierThreatDrops = drops;
            drops = 0;
            Set(spawnVariable, "m_InternalValue", living);
            applyDamage.Invoke(soldier, new object[] { 1, null });
            int carrierHitDrops = drops;
            Set(spawnVariable, "m_InternalValue", spawnBeforeHits);
            soldier.transform.rotation = facingBeforeHits;
            evidence.Add($"i.escortHit=drops:{escortHitDrops},carrier=threat:{carrierThreatDrops},hit:{carrierHitDrops}");
            Check(escortHitDrops == 0,
                $"#1293 R2 (i) escortHit: a direct hit on a witness escort drops nothing - custody ends only on his death or a stun: drops={escortHitDrops}");
            Check(carrierThreatDrops == 1 && carrierHitDrops == 1,
                $"#1293 R2 (i) carrier: the same threat and the same hit on a drive carrier free his hands once each: threat={carrierThreatDrops}, hit={carrierHitDrops}");
            Retire(distant);
        }
        finally
        {
            gateCarrier = false;
            gateEscorting = false;
            gateWorld = null;
            slotProperty.SetValue(soldier, savedSlot);
            harmony.UnpatchSelf();
            if (spawned.Count > spawnedBefore) spawned.RemoveRange(spawnedBefore, spawned.Count - spawnedBefore);
            var controller = Get(soldier, "_combatController");
            if (controller != null) Call(controller, "Reset");
            Set(soldier, "_cargoThreatUntil", 0f);
            Set(soldier, "_acquiredChangeCount", int.MinValue);
            Set(soldier, "_acquiredEnemy", null); Set(soldier, "_acquiredPlayer", null);
            Static(resolver, "Reset");
        }
    }

    private static void RunBodyCacheChecks(Assembly assembly, Harmony parent, EnemyAI soldier)
    {
        // Count actual hierarchy resolutions, without replacing their inputs, results or cache.
        // Measurements and threat-body reads alternate because both consumers share this cache.
        var resolver = assembly.GetType(Ns + "BlacksiteHitResolver", true);
        var harmony = new Harmony(parent.Id + ".bodyCache");
        harmony.Patch(AccessTools.Method(resolver, "ResolveBody"),
            postfix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(BodyResolved)));
        try
        {
            EnemyAI Contact(string name, Vector3 position)
            {
                var root = new GameObject(name); owned.Add(root); root.transform.position = position;
                return root.AddComponent<FixtureHitContractEnemy>();
            }
            Collider Body(EnemyAI contact, string name, Vector3 offset)
            {
                var host = new GameObject(name); host.layer = 19;
                host.transform.SetParent(contact.transform, false); host.transform.localPosition = offset;
                var collider = host.AddComponent<BoxCollider>();
                collider.size = new Vector3(.5f, 2f, .5f); collider.center = Vector3.up;
                host.AddComponent<FixtureCollision>().mainScript = contact;
                Physics.SyncTransforms();
                return collider;
            }
            Vector3 Measure(EnemyAI contact, Vector3 root) => (Vector3)Call(soldier, "MeasureBatonContact", contact, root);
            Collider ThreatBody(EnemyAI contact) => (Collider)Call(soldier, "ThreatContactCollider", contact);
            void ExpectBody(EnemyAI contact, Collider expected, int scans, string transition)
            {
                Vector3 measured = Measure(contact, contact.transform.position);
                var bounds = expected.bounds;
                Check(ReferenceEquals(ThreatBody(contact), expected)
                    && Mathf.Abs(measured.x - bounds.center.x) < .001f && Mathf.Abs(measured.z - bounds.center.z) < .001f
                    && bodyResolutions == scans,
                    $"F1 (h) {transition}: range measurement and threat body use the live replacement with {scans} scans, "
                    + $"got body={ThreatBody(contact)},point={measured},scans={bodyResolutions}");
            }
            var missing = Contact("HitContractNoBody", new Vector3(-12, 0, -12));
            bodyResolutions = 0;
            for (int read = 0; read < 8; read++)
            {
                Check(Measure(missing, missing.transform.position) == missing.transform.position && ThreatBody(missing) == null,
                    "F1 (h): an unhittable contact measures its root and exposes no threat body");
            }
            // #1233 S6 (rule 1): no cached null. Each of the sixteen reads above asked the hierarchy,
            // because "no body" is a live fact the gate re-asks every think.
            Check(bodyResolutions == 16, $"F1 (h) / #1233 S6: a bodiless contact is re-asked on every read, never cached as null: scans={bodyResolutions}");
            var lateBody = Body(missing, "HitContractLateBody", Vector3.right);
            ExpectBody(missing, lateBody, 17, "a body switched on later is found on the very next read");

            var other = Contact("HitContractOtherBody", new Vector3(-8, 0, -12));
            var original = Body(other, "HitContractOriginalBody", Vector3.zero);
            ExpectBody(other, original, 18, "changed contact");
            ExpectBody(missing, lateBody, 19, "returning contact resolves its new hierarchy");
            ExpectBody(other, original, 20, "switching back to the live contact");

            var replacement = Body(other, "HitContractDisabledReplacement", Vector3.right);
            original.enabled = false; Physics.SyncTransforms();
            ExpectBody(other, replacement, 21, "disabled collider");
            var afterInactive = Body(other, "HitContractInactiveReplacement", Vector3.right * 2);
            replacement.gameObject.SetActive(false); Physics.SyncTransforms();
            ExpectBody(other, afterInactive, 22, "inactive collider");
            var afterDestroyed = Body(other, "HitContractDestroyedReplacement", Vector3.right * 3);
            UnityEngine.Object.DestroyImmediate(afterInactive); Physics.SyncTransforms();
            ExpectBody(other, afterDestroyed, 23, "destroyed collider");

            // Destroy only the owner component: a cached collider still physically exists, but
            // must never be returned for a Unity-destroyed contact whose managed wrapper survives.
            Vector3 deadRoot = other.transform.position;
            UnityEngine.Object.DestroyImmediate(other);
            Check(Measure(other, deadRoot) == deadRoot && ThreatBody(other) == null && bodyResolutions == 23,
                "F1 (h): destroyed contact clears the old live body without a hierarchy scan");
            ExpectBody(missing, lateBody, 24, "live contact after destroyed owner");
            UnityEngine.Object.DestroyImmediate(lateBody); Physics.SyncTransforms();
            for (int read = 0; read < 8; read++)
                Check(Measure(missing, missing.transform.position) == missing.transform.position && ThreatBody(missing) == null,
                    "F1 (h): destroying the last body restores root fallback and no threat body");
            Check(bodyResolutions == 40,
                $"F1 (h) / #1233 S6: destroying the last body is re-asked on every read too: scans={bodyResolutions}");
        }
        finally { harmony.UnpatchSelf(); }
    }

    // ================= the authored victim flash lifecycle ====================================
    public static async Task RunFlashCapture(Assembly assembly, Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int d = Array.IndexOf(args, "-flashCaptureDirectory"), c = Array.IndexOf(args, "-contractsBundlePath");
        if (d < 0 || c < 0) throw new Exception("Flash lifecycle requires its evidence directory and contracts bundle.");
        string directory = args[d + 1];
        var flashType = assembly.GetType(Ns + "BlacksiteBatonVictimFlash", true);
        var play = AccessTools.Method(flashType, "Play", new[] { typeof(Transform), typeof(Vector3), typeof(Vector3), typeof(ulong) });
        var contactPoint = AccessTools.Method(assembly.GetType(Ns + "BlacksiteSoldierAI", true), "BatonContactPoint");
        var loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var bundleProperty = AccessTools.Property(loader, "Bundle");
        var savedBundle = bundleProperty.GetValue(null);
        var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b =>
            b.Contains("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab"));
        bool ownsBundle = contracts == null;
        if (contracts == null) contracts = AssetBundle.LoadFromFile(args[c + 1]);
        if (contracts == null) throw new Exception("Flash lifecycle could not load the contracts bundle.");
        var harmony = new Harmony(parent.Id + ".hitFlash");
        var objects = new List<GameObject>();
        var failures = new List<string>();
        var report = new StringBuilder();
        int savedCapture = Time.captureFramerate;
        GameObject Host() => GameObject.Find("BlacksiteBatonVictimFlash");
        LineRenderer[] Arcs() => Host() == null ? Array.Empty<LineRenderer>()
            : Host().GetComponentsInChildren<LineRenderer>().Where(r => r.enabled).ToArray();
        Light[] Lights() => Host() == null ? Array.Empty<Light>()
            : Host().GetComponentsInChildren<Light>().Where(l => l.enabled).ToArray();
        try
        {
            bundleProperty.SetValue(null, contracts);
            Time.captureFramerate = (int)Fps;
            // The A5 victims are plain EnemyAIs; their vanilla lifecycle has no scene to run in.
            foreach (string lifecycle in new[] { "Awake", "Start", "Update", "LateUpdate", "OnDestroy" })
            {
                var method = AccessTools.DeclaredMethod(typeof(EnemyAI), lifecycle);
                if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(Skip)));
            }
            float duration = (float)AccessTools.Field(flashType, "OffSeconds").GetRawConstantValue();
            float lift = (float)AccessTools.Field(flashType, "ShellLift").GetRawConstantValue();
            int frames = Mathf.CeilToInt(duration * Fps) + 3;
            var prefab = contracts.LoadAsset<GameObject>(
                "assets/y4ngz/contracts/blacksiteretrieval/generated/s9/blacksitebatonvictimimpact.prefab");
            if (prefab == null) throw new Exception("Authored HDRP victim impact is missing from the contracts bundle.");
            var authored = prefab.GetComponentsInChildren<LineRenderer>(true);
            Vector3 At(LineRenderer line, int k) => line.useWorldSpace ? line.GetPosition(k) : line.transform.TransformPoint(line.GetPosition(k));
            Vector3 Contact(Collider body, Vector3 from, Vector3 to, out Vector3 normal)
            {
                var call = new object[] { body, from, to, null };
                var point = (Vector3)contactPoint.Invoke(null, call);
                normal = (Vector3)call[3];
                return point;
            }

            // A5 (#1271 S6) contact: production BatonContactPoint on the two colliders Physics.ClosestPoint
            // cannot answer - a non-convex MeshCollider and a CharacterController, each a 0.3 m x 2.6 m
            // capsule - struck by a segment through the body (0.15 m off its axis) and by one grazing it
            // on the diagonal (0.40 m off, inside the bounds' corner but outside the body).
            var primitive = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var capsuleMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(primitive);
            var meshRoot = new GameObject("FlashContactMesh"); objects.Add(meshRoot);
            meshRoot.transform.position = new Vector3(20f, 1.3f, 0f); meshRoot.transform.localScale = new Vector3(.6f, 1.3f, .6f);
            var meshBody = meshRoot.AddComponent<MeshCollider>(); meshBody.convex = false; meshBody.sharedMesh = capsuleMesh;
            var controllerRoot = new GameObject("FlashContactController"); objects.Add(controllerRoot);
            controllerRoot.transform.position = new Vector3(24f, 0f, 0f);
            var controller = controllerRoot.AddComponent<CharacterController>();
            controller.radius = .3f; controller.height = 2.6f; controller.center = Vector3.up * 1.3f;
            Physics.SyncTransforms();
            Vector3 diagonal = new Vector3(1f, 0f, 1f).normalized, sideways = new Vector3(1f, 0f, -1f).normalized;
            foreach (var body in new Collider[] { meshBody, controller })
                foreach (float offset in new[] { .15f, .40f })
                {
                    Vector3 axis = body.transform.position; axis.y = 1.3f;
                    Vector3 through = axis + diagonal * offset;
                    Vector3 point = Contact(body, through - sideways, through + sideways, out Vector3 normal);
                    Vector3 radial = point - axis; radial.y = 0f;
                    float off = radial.magnitude - .3f, outward = Vector3.Dot(normal, radial.normalized);
                    string row = $"{body.GetType().Name} offset={F(offset)}";
                    string line = $"A5 contact {row}: point={point.ToString("F3")} offSurface={F3(off)} normalOut={F3(outward)}";
                    report.AppendLine(line); Debug.Log(line);
                    if (Mathf.Abs(off) > .02f || Mathf.Abs(point.y - 1.3f) > .05f)
                        failures.Add($"A5 (#1271 S6): the baton contact on a {row} lies on its surface: {F3(off)} m off it (negative is inside), y={F3(point.y)}");
                    if (outward < .5f)
                        failures.Add($"A5 (#1271 S6): the baton contact normal on a {row} points out of the body: dot={F3(outward)}");
                }

            // A5 (#1271 S6) shell: the flash on a Flowerman-sized trigger capsule (0.6 x 2.6 x 0.6) and
            // a Hoarder-Bug-sized trigger box (0.8 x 0.7 x 0.8), each the vanilla hittable shape the
            // production ResolveBody finds from the victim root, struck across the face the camera sees.
            // The strands must cover each body: >= 75 % of every bounds axis, centred on it, outside it.
            foreach (string name in new[] { "flowerman", "hoarderbug" })
            {
                bool tall = name == "flowerman";
                var victim = new GameObject("FlashVictim-" + name); objects.Add(victim);
                victim.transform.position = new Vector3(tall ? 0f : 6f, 0f, 0f);
                var enemy = victim.AddComponent<FixtureHitContractEnemy>();
                var bodyObject = new GameObject("FlashVictimBody-" + name) { layer = 19 };
                bodyObject.transform.SetParent(victim.transform, false);
                Collider body;
                if (tall) { var capsule = bodyObject.AddComponent<CapsuleCollider>(); capsule.radius = .3f; capsule.height = 2.6f; capsule.center = Vector3.up * 1.3f; body = capsule; }
                else { var b = bodyObject.AddComponent<BoxCollider>(); b.size = new Vector3(.8f, .7f, .8f); b.center = Vector3.up * .35f; body = b; }
                body.isTrigger = true;
                bodyObject.AddComponent<FixtureCollision>().mainScript = enemy;
                Physics.SyncTransforms();
                Bounds bounds = body.bounds;
                if (BlacksitePresentationCapture.Enabled)
                {
                    // Render-only stand-in for the body, so a frame shows the wrap against something.
                    var look = GameObject.CreatePrimitive(tall ? PrimitiveType.Capsule : PrimitiveType.Cube); objects.Add(look);
                    UnityEngine.Object.DestroyImmediate(look.GetComponent<Collider>());
                    look.transform.SetParent(victim.transform, false);
                    look.transform.localPosition = bounds.center - victim.transform.position;
                    look.transform.localScale = tall ? new Vector3(.6f, 1.3f, .6f) : bounds.size;
                }
                // Distance from the victim's real surface: the capsule's axis segment less its radius, the box's own bounds.
                float Off(Vector3 p) => tall
                    ? Vector3.Distance(p, new Vector3(bounds.center.x, Mathf.Clamp(p.y, bounds.min.y + .3f, bounds.max.y - .3f), bounds.center.z)) - .3f
                    : Mathf.Sqrt(bounds.SqrDistance(p));
                Vector3 across = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * .6f, bounds.max.z + .2f);
                Vector3 point = Contact(body, across + Vector3.left, across + Vector3.right, out Vector3 normal);
                play.Invoke(null, new object[] { victim.transform, point, normal, 0UL });
                var arcs = Arcs(); var lights = Lights();
                if (arcs.Length != authored.Length || lights.Length != 1)
                    throw new Exception($"{name}: confirmed impact did not produce one authored flash");
                BlacksitePresentationCapture.Shot("spark-" + name, bounds.center,
                    bounds.center + (tall ? new Vector3(.8f, .4f, 2.8f) : new Vector3(.5f, .3f, 1.6f)));
                var shell = new Bounds(At(arcs[0], 0), Vector3.zero);
                float width = 0f, surfaceError = 0f;
                foreach (var arc in arcs)
                {
                    width = Mathf.Max(width, arc.widthMultiplier * arc.widthCurve.keys.Max(key => key.value)
                        * (arc.useWorldSpace ? 1f : arc.transform.lossyScale.x));
                    for (int k = 0; k < arc.positionCount; k++)
                    { Vector3 p = At(arc, k); shell.Encapsulate(p); surfaceError = Mathf.Max(surfaceError, Mathf.Abs(Off(p) - lift)); }
                }
                bool covers = true;
                for (int axis = 0; axis < 3; axis++)
                    covers &= shell.size[axis] >= .75f * bounds.size[axis]
                        && Mathf.Abs(shell.center[axis] - bounds.center[axis]) <= .15f * bounds.size[axis] + lift;
                var allowed = bounds; allowed.Expand(2f * (lift + .05f));
                string measured = $"A5 shell {name}: body={bounds.size.ToString("F3")} shell={shell.size.ToString("F3")} "
                    + $"offset={(shell.center - bounds.center).ToString("F3")} width={F3(width)} surfaceError={F3(surfaceError)} contact={point.ToString("F3")}";
                report.AppendLine(measured); Debug.Log(measured);
                if (width > .03f)
                    failures.Add($"A5 (#1271 S6): {name}: every strand stays a thin world-space line: widest {F3(width)} m");
                if (!covers || !allowed.Contains(shell.min) || !allowed.Contains(shell.max))
                    failures.Add($"A5 (#1271 S6): {name}: the strands cover >= 75 % of every axis of the victim's bounds, centred on it and no further out: {measured}");
                if (surfaceError > .02f)
                    failures.Add($"A5 (#1271 S6): {name}: every strand point sits {F3(lift)} m outside the victim's collider: worst error {F3(surfaceError)} m");
                Vector3 before = lights[0].transform.position, arcBefore = At(arcs[0], 0);
                victim.transform.position += Vector3.right * .25f;
                AccessTools.Method(flashType, "Tick").Invoke(null, null);
                if (Vector3.Distance(lights[0].transform.position - before, Vector3.right * .25f) > .001f
                    || Vector3.Distance(At(arcs[0], 0) - arcBefore, Vector3.right * .25f) > .001f)
                    failures.Add($"{name}: flash did not follow its victim");
                for (int frame = 0; frame < frames; frame++)
                {
                    await NextFrame();
                    report.AppendLine($"victim={name} frame={frame} arcs={Arcs().Length} lights={Lights().Length}");
                }
                if (Arcs().Length != 0 || Lights().Length != 0)
                    failures.Add($"{name}: emitters survived the production expiry");
            }
            // Drive the actual Debug RPC receiver with an unresolved network victim.
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteHitContractChecks), nameof(Skip)));
            var receiverRoot = new GameObject("UnresolvedImpactReceiver"); objects.Add(receiverRoot); receiverRoot.SetActive(false);
            var receiver = receiverRoot.AddComponent(assembly.GetType(Ns + "BlacksiteSoldierAI", true));
            Call(receiver, "BatonImpactClientRpc", 123UL, Vector3.up, Vector3.zero, Vector3.forward);
            Call(receiver, "BatonImpactClientRpc", 123UL, Vector3.up, Vector3.zero, Vector3.forward);
            if (Lights().Length != 1 || Arcs().Length != authored.Length)
                failures.Add("Repeated impact on one network victim stacked effects");
            Call(receiver, "BatonImpactClientRpc", 124UL, Vector3.up, Vector3.zero, Vector3.forward);
            if (Lights().Length != 2 || Arcs().Length != authored.Length * 2)
                failures.Add("Distinct network victims did not retain independent impacts");
            for (int frame = 0; frame < frames; frame++) await NextFrame();
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "victim-flash-timing.txt"),
                "Production lifecycle only; HDRP visibility is not judged by this built-in fixture.\n" + report);
            if (failures.Count > 0) throw new Exception("Victim flash lifecycle: " + string.Join(" | ", failures));
            Debug.Log("PASS authored victim flash lifecycle: A5 victim-wrapped shell at thin world widths on a surface contact, following, expiry and one effect per network victim.");
        }
        finally
        {
            Time.captureFramerate = savedCapture;
            foreach (var obj in objects) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            var host = Host(); if (host != null) UnityEngine.Object.DestroyImmediate(host);
            bundleProperty.SetValue(null, savedBundle);
            if (ownsBundle) contracts.Unload(true);
            harmony.UnpatchSelf();
        }
    }
}
