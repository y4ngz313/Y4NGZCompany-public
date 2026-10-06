using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #988 B1/B2. The melee CONNECT rules, against the real baton swings on the shipped equipment
// bundle, and every one of them is a reproduction of a measured failure in the 2026-09-12
// Whistleblower run (artifacts/blacksite-v16-plan/investigations/combat-investigation.md).
//
// Three questions, each of which the unchanged tree answers wrongly:
//
//  1. A SQUADMATE'S BODY between the swinger and the monster. BatonSegmentClear failed the strike
//     on any EnemyAI or PlayerControllerB collider on the cast line, and a BlacksiteSoldierAI is an
//     EnemyAI, so four raiders converging on 60-degree lanes stood in each other's swing lines and
//     vetoed each other's swings.
//  2. A COMBAT-INELIGIBLE PLAYER sharing the swept capsule. SweepBatonSegment registered the nearer
//     player as the victim, took the per-swing dedup slot for it, logged a hit and applied nothing,
//     while its own body blocked the lane to the monster behind it. Six of the seven landed sweeps
//     in that run went this way (`victim=178706`, never followed by a `Local client hit enemy`).
//  3. A CONTACT INSIDE THE MINIMUM REACH. The reach gate is [1.62, 2.17] m and the measured connect
//     band of swings 1 and 2 starts at 0.73 m, so a contact standing on the actor was refused a
//     swing the weapon can physically make - five `holding the gate: predicted=0.00` stalls.
//
// Honest limits, all deliberate and all the same ones BlacksiteMeleeReachChecks states: the
// headless editor run is one synchronous frame so the animator is sampled by hand on production's
// own 60 Hz frame grid; the sweep, its occlusion casts, the contact geometry, line of sight and
// the whole engagement decision are production and run against real colliders; network dispatch,
// enemy damage application and player damage application are boundaries and are counted rather
// than applied.
public static class BlacksiteMeleeConnectChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Fps = 60f, Dt = 1f / Fps;
    // The fixture's poll step, 0.14 s; the hand-over poll runs at the board's own cadence.
    private const float Think = .14f;
    private static double clock;
    private static readonly List<GameObject> owned = new List<GameObject>();
    private static readonly List<string> failures = new List<string>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool OneShot() => false;

    // The two boundaries, counted. Nothing about the decision that reaches them is stubbed.
    private static int enemyHits, playerDamage, impactCues, stunRpcs, killReports;
    // #1271 S8: the kill row marks the victim dead inside the hit, as vanilla HitEnemy does at 0 HP.
    private static bool killOnHit;
    private static bool EnemyHit(EnemyAI __instance) { enemyHits++; if (killOnHit) __instance.isEnemyDead = true; return false; }
    private static bool KillReport() { killReports++; return false; }
    private static bool PlayerDamage() { playerDamage++; return false; }
    private static bool ImpactRpc() { impactCues++; return false; }
    private static bool StunRpc() { stunRpcs++; return false; }
    // Combat eligibility is the input the second case is ABOUT, so it is driven rather than fixed.
    private static bool playerEligible = true;
    private static bool Eligible(ref bool __result) { __result = playerEligible; return false; }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) failures.Add(why); }
    private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    public static void Run(Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int c = Array.IndexOf(args, "-contractsBundlePath"), e = Array.IndexOf(args, "-equipmentBundlePath");
        if (c < 0 || e < 0) { Debug.LogWarning("UNRESOLVED melee connect: pass contracts and equipment bundles"); return; }

        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .First(a => a.GetName().Name == "Y4NGZCompany" && a.GetType(Ns + "BlacksiteCombatPolicy", false) != null);
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var batonPolicy = assembly.GetType(Ns + "BlacksiteBatonPolicy", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteBatonSnapshot", true);
        // #988 round 2: the damage row drives the production ApplyDamageServer, which writes the
        // replicated SPAWN state. Network dispatch is this fixture's boundary for that variable in
        // exactly the way it already is for the baton snapshot.
        var spawnStateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteBatonPhase", true);
        float ActiveFrom(int s) => (float)AccessTools.Method(batonPolicy, "ActiveFrom", new[] { typeof(int) }).Invoke(null, new object[] { s });
        float ActiveUntil(int s) => (float)AccessTools.Method(batonPolicy, "ActiveUntil", new[] { typeof(int) }).Invoke(null, new object[] { s });
        float Duration(int s) => (float)AccessTools.Method(batonPolicy, "Duration", new[] { typeof(int) }).Invoke(null, new object[] { s });
        float Constant(Type type, string name, float fallback)
        { var field = AccessTools.Field(type, name); return field == null ? fallback : (float)field.GetValue(null); }
        // #1019 S5 (note F.3.5 #7): the fallbacks were the SHIPPED values, so a renamed or deleted
        // constant made this fixture quietly measure a stale envelope and still pass. -1 makes the
        // absence a failed geometry assertion on the very next line that uses it, which is what
        // "degrading reflection" was always supposed to mean here.
        float minRange = Constant(policyType, "BatonAttackMinRange", -1f);
        float standOff = Constant(policyType, "BatonStandOff", -1f);
        float headOffset = Constant(batonPolicy, "HeadOffset", -1f);
        if (minRange < 0f || standOff < 0f || headOffset < 0f)
            throw new Exception("#1019 S5: BlacksiteCombatPolicy.BatonAttackMinRange/BatonStandOff or "
                + "BlacksiteBatonPolicy.HeadOffset is missing - the connect envelope cannot be measured against a guess: "
                + $"minRange={minRange} standOff={standOff} headOffset={headOffset}");

        var harmony = new Harmony(parent.Id + ".connect");
        AssetBundle contracts = null, equipment = null;
        NavMeshData surface = null; NavMeshDataInstance mesh = default;
        bool ownsContracts = false, ownsEquipment = false;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        bool savedAttempted = false; object savedBundle = null; bool restoreAssets = false;
        clock = 9000d;
        failures.Clear(); owned.Clear();
        var evidence = new List<string>();
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var m = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Eligible)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "ApplyAuthoritativePlayerDamage"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(PlayerDamage)));
            harmony.Patch(AccessTools.Method(soldierType, "BatonImpactClientRpc"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(ImpactRpc)));
            harmony.Patch(AccessTools.Method(soldierType, "BatonStunClientRpc"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(StunRpc)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(EnemyHit)));
            harmony.Patch(AccessTools.Method(soldierType, "ReportKillClearToSquad"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(KillReport)));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMeleeConnectChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(spawnStateType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMeleeConnectChecks), nameof(WriteVariable)).MakeGenericMethod(spawnStateType)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), "PlayOneShot", new[] { typeof(AudioClip) }),
                prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(OneShot)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteMeleeConnectChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("ConnectRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("ConnectStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            // Layer 0 only, as BlacksiteMeleeReachChecks does. It matters here: a soldier body
            // capsule and the escorted player both live OUTSIDE this mask in the shipped layer
            // matrix, so line of sight is unaffected by them and the whole question is what the
            // sweep's own ~0 occlusion cast does with them.
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(ground);
            ground.name = "ConnectGround"; ground.layer = 0;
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
            Check(contracts != null && equipment != null, "the connect fixture loads the actual contracts and equipment bundles");
            if (contracts == null || equipment == null) throw new Exception(string.Join(" | ", failures));
            // #988 round 2, NIT 4: the previous asset state is captured so the finally can put it
            // back. Leaving _bundle pointing at a bundle this fixture unloads, with _attempted still
            // true, would make every later Load<T> return null from a dead handle.
            savedAttempted = (bool)AccessTools.Field(assetsType, "_attempted").GetValue(null);
            savedBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
            restoreAssets = true;
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            ((System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();

            var prefab = contracts.LoadAsset<GameObject>("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
            Check(prefab != null, "the connect fixture loads the actual soldier visual prefab");
            if (prefab == null) throw new Exception(string.Join(" | ", failures));

            // The swinger: a production soldier with the production presentation's own baton.
            var go = new GameObject("ConnectRaider"); owned.Add(go); go.transform.position = Vector3.zero;
            var agent = go.AddComponent<NavMeshAgent>();
            var soldier = (EnemyAI)go.AddComponent(soldierType);
            soldier.agent = agent;
            Call(Prop(soldier, "Navigator"), "Bind", agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 9411UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 9411UL);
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

            // The monster: a real CrawlerAI with the vanilla collider shape the sweep resolves
            // through (EnemyAICollisionDetect on a child collider), on the Enemies layer (19) the
            // #1219 F1 resolver's shovel mask admits - outside the layer-0 sight mask, as in play.
            // Its capsule is deliberately the player-sized one BlacksiteMeleeReachChecks measures
            // the whole connect envelope against - radius 0.4, height 2.5, centre 1.28 - because
            // these cases are about the OCCLUSION rule and that is the one contact shape whose
            // connect distances and blocking geometry the reach fixture has already proved on this
            // bundle. Nothing here re-measures reach; it reuses a measurement.
            var monsterHost = new GameObject("ConnectCrawler"); owned.Add(monsterHost);
            var crawler = monsterHost.AddComponent<FixtureCrawler>();
            crawler.enabled = false;
            crawler.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            crawler.enemyType.canBeStunned = true;
            crawler.isEnemyDead = false; crawler.enemyHP = 4;
            var monsterBody = new GameObject("CrawlerBody"); monsterBody.layer = 19;
            monsterBody.transform.SetParent(monsterHost.transform, false);
            var monsterCollider = monsterBody.AddComponent<CapsuleCollider>();
            monsterCollider.radius = .4f; monsterCollider.height = 2.5f; monsterCollider.center = new Vector3(0, 1.28f, 0);
            monsterBody.AddComponent<FixtureCollision>().mainScript = crawler;

            // The bystander: the player's own controller capsule, as BlacksiteMeleeReachChecks
            // models it, on the Player layer so it is outside the sight mask exactly as in play.
            var bystanderHost = new GameObject("ConnectBystander"); owned.Add(bystanderHost);
            bystanderHost.layer = 3;
            var bystander = bystanderHost.AddComponent<FixturePlayer>();
            bystander.isInsideFactory = false;
            var bystanderBody = bystanderHost.AddComponent<CapsuleCollider>();
            bystanderBody.radius = .4f; bystanderBody.height = 2.5f; bystanderBody.center = new Vector3(0, 1.28f, 0);
            bystanderHost.SetActive(false);

            // Three blockers of IDENTICAL geometry, differing only in who owns them. That is the
            // whole rule under test - "world geometry and the victim occlude, bodies do not" - and
            // isolating ownership from shape is what makes the three results comparable: a body
            // capsule that happened to sit off the cast line would read as a pass for the wrong
            // reason. The shape is the one BlacksiteMeleeReachChecks already proves blocks every
            // swing at this range, so the geometry is a measurement rather than a guess.
            GameObject Plate(string name, int layer, Action<GameObject> own)
            {
                var host = new GameObject(name); owned.Add(host);
                own?.Invoke(host);
                var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = name + "Plate"; plate.layer = layer;
                plate.transform.SetParent(host.transform, false);
                plate.transform.localScale = new Vector3(2.4f, 2f, .08f);
                plate.transform.localPosition = new Vector3(0, 1f, 0);
                host.SetActive(false);
                return host;
            }
            // The control for the control: plain world geometry. If the occlusion rule were deleted
            // rather than narrowed, every assertion below would still pass and this one would not.
            var wall = Plate("ConnectWall", 0, null);
            // A squadmate, on the Enemies layer, owned by a real BlacksiteSoldierAI so the
            // production cast resolves it exactly as it resolves a live raider.
            var mateHost = Plate("ConnectSquadmate", 19, h => ((Behaviour)h.AddComponent(soldierType)).enabled = false);
            // And a bystanding player, on the Player layer, owned by a real PlayerControllerB.
            var matePlayerHost = Plate("ConnectBlockingPlayer", 3, h => h.AddComponent<FixturePlayer>().isInsideFactory = false);
            Physics.SyncTransforms();

            var hitTargets = Get(soldier, "_batonHitTargets");
            var baton = Get(soldier, "_baton");

            // One production sweep of one swing, on production's own 60 Hz frame grid.
            bool Sweep(int swing)
            {
                var state = Prop(baton, "Value");
                Set(state, "Phase", Enum.Parse(phaseType, "Swing")); Set(state, "Swing", (byte)swing);
                Set(state, "Started", 9000d); Set(state, "Sequence", (uint)(9600 + swing));
                Set(baton, "m_InternalValue", state);
                Call(hitTargets, "Clear");
                Set(soldier, "_hasBatonHead", false);
                Set(soldier, "_batonLastElapsed", 0f);
                enemyHits = playerDamage = impactCues = stunRpcs = 0;
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1;
                int last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    float elapsed = frame * Dt;
                    clock = 9000d + elapsed;
                    animator.Play("BatonAttack" + swing, 0, elapsed / Duration(swing));
                    animator.Update(0f);
                    sweep.Invoke(soldier, null);
                }
                return enemyHits > 0;
            }

            void Place(float monsterDistance)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                monsterHost.transform.position = Vector3.forward * monsterDistance;
                Physics.SyncTransforms();
            }

            // The furthest forward the hand itself ever gets inside any hit window. A blocker behind
            // that plane is behind the cast's own origin and correctly cannot block anything, so it
            // is what decides where an interposed body has to stand. Exactly BlacksiteMeleeReachChecks'
            // wall placement, reused so the geometry these cases run on is already proved.
            float gripFrontZ = float.NegativeInfinity;
            for (int swing = 0; swing < 3; swing++)
            {
                soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                int first = Mathf.FloorToInt(ActiveFrom(swing) / Dt) - 1, last = Mathf.CeilToInt(ActiveUntil(swing) / Dt) + 1;
                for (int frame = first; frame <= last; frame++)
                {
                    animator.Play("BatonAttack" + swing, 0, frame * Dt / Duration(swing));
                    animator.Update(0f);
                    gripFrontZ = Mathf.Max(gripFrontZ, batonModel.transform.position.z);
                }
            }
            const float Range = 2.2f;
            float blockerZ = (gripFrontZ + (Range - monsterCollider.radius)) * .5f;
            Check(blockerZ > gripFrontZ + .04f && blockerZ < Range - monsterCollider.radius - .04f,
                $"the interposed body stands between the furthest the hand ever reaches and the contact: blockerZ={F(blockerZ)}, gripFrontZ={F(gripFrontZ)}, face={F(Range - monsterCollider.radius)}");
            evidence.Add($"gripFrontZ={F(gripFrontZ)} blockerZ={F(blockerZ)} range={F(Range)}");

            // (0) The control. The monster alone is struck; without this every assertion below could
            // pass on a fixture that never connects at all.
            int openHits = 0; var open = new bool[3];
            for (int swing = 0; swing < 3; swing++) { Place(Range); open[swing] = Sweep(swing); if (open[swing]) openHits++; }
            Check(openHits > 0, $"the connect fixture strikes an unobstructed crawler at {F(Range)} m with at least one swing");
            evidence.Add("open=" + string.Join("/", open.Select(h => h ? "hit" : "miss")));

            // (0b) And the rule is narrowed, not deleted: a plain solid wall on that same line still
            // blocks every swing that connects without it.
            wall.transform.position = new Vector3(0, 0, blockerZ);
            wall.SetActive(true); Physics.SyncTransforms();
            int walled = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                if (!open[swing]) continue;
                Place(Range);
                bool through = Sweep(swing);
                evidence.Add($"wall{swing}=" + (through ? "THROUGH" : "blocked"));
                Check(!through, $"a solid wall at z={F(blockerZ)} still blocks swing {swing} against a contact at {F(Range)} m");
                if (!through) walled++;
            }
            wall.SetActive(false); Physics.SyncTransforms();
            Check(walled == openHits, $"world geometry still occludes every swing it occluded before: {walled} of {openHits}");

            // (1) A body between the swinger and the monster is not cover - the same plate, at the
            // same place, that just blocked every swing as world geometry. Four raiders converging
            // on 60-degree lanes stand in each other's swing lines by construction, so on the
            // unchanged tree the convergence B3 orders would veto its own swings; and the escorted
            // player in WitnessEscort was a perfect shield for the thing hunting him.
            // The bystanding player is the escorted one: combat-ineligible, exactly as in the run.
            playerEligible = false;
            foreach (var owner in new[] { (host: mateHost, what: "a squadmate"), (host: matePlayerHost, what: "a bystanding player") })
            {
                owner.host.transform.position = new Vector3(0, 0, blockerZ);
                owner.host.SetActive(true); Physics.SyncTransforms();
                int through = 0;
                for (int swing = 0; swing < 3; swing++)
                {
                    if (!open[swing]) continue;
                    Place(Range);
                    bool hit = Sweep(swing);
                    evidence.Add($"{owner.host.name}{swing}=" + (hit ? "hit" : "BLOCKED"));
                    Check(hit, $"{owner.what} between the swinger and the monster does not stop swing {swing}: the monster "
                        + $"stands at {F(Range)} m and the body at {F(blockerZ)} m, where the identical plain plate blocks it");
                    if (hit) through++;
                }
                owner.host.SetActive(false); Physics.SyncTransforms();
                Check(through == openHits,
                    $"every swing that connects in the open still connects through {owner.what}: {through} of {openHits}");
            }
            playerEligible = true;

            // (2) A combat-ineligible player sharing the swept capsule consumes nothing. It stands
            // where the run's own player stood: nearer than the monster and on the same line, which
            // on the unchanged tree both registered it as the victim and blocked the monster behind.
            playerEligible = false;
            bystanderHost.transform.position = new Vector3(0, 0, blockerZ);
            bystanderHost.SetActive(true); Physics.SyncTransforms();
            int throughBystander = 0;
            for (int swing = 0; swing < 3; swing++)
            {
                if (!open[swing]) continue;
                Place(Range);
                bool hit = Sweep(swing);
                int slots = ((System.Collections.IEnumerable)hitTargets).Cast<object>().Count();
                evidence.Add($"ineligible{swing}=" + (hit ? "hit" : "CONSUMED") + $",slots={slots},playerDamage={playerDamage},cues={impactCues}");
                Check(hit, $"an ineligible player inside the swept capsule does not consume swing {swing}: the monster behind it is still struck");
                Check(playerDamage == 0, $"an ineligible player takes no damage from swing {swing}: applied={playerDamage}");
                Check(slots == enemyHits, $"an ineligible player never takes a per-swing dedup slot on swing {swing}: slots={slots}, realVictims={enemyHits}");
                Check(impactCues == enemyHits, $"an ineligible player produces no impact cue of its own on swing {swing}: cues={impactCues}, enemyHits={enemyHits}");
                if (hit) throughBystander++;
            }
            bystanderHost.SetActive(false); playerEligible = true; Physics.SyncTransforms();
            Check(throughBystander == openHits,
                $"every swing that connects in the open still connects past an ineligible player: {throughBystander} of {openHits}");

            // (2b) #1271 S8: a baton blow that kills its monster reports the kill to the squad once,
            // as a rifle round does. The swing's dedup slot and the sweep's dead-candidate gate keep
            // the rest of the swing from reporting it again; a blow the monster survives reports none.
            int killSwing = Array.IndexOf(open, true);
            Check(killSwing >= 0, "#1271 S8: at least one swing connects in the open, so the kill rows have a swing to use");
            Place(Range); killReports = 0;
            Sweep(killSwing);
            Check(killReports == 0, $"#1271 S8: a baton blow the monster survives reports no kill: reports={killReports}");
            Place(Range); killReports = 0; killOnHit = true;
            bool killed = Sweep(killSwing);
            killOnHit = false;
            evidence.Add($"batonKill{killSwing}=hit:{killed},dead:{crawler.isEnemyDead},reports={killReports}");
            Check(killed && crawler.isEnemyDead && killReports == 1,
                $"#1271 S8: a baton blow that kills the monster calls ReportKillClearToSquad exactly once: hit={killed}, dead={crawler.isEnemyDead}, reports={killReports}");
            crawler.isEnemyDead = false;

            // (3) A contact inside the minimum reach is swung at, not backed away from. The whole
            // production engagement decision runs: line of sight, the contact velocity estimator,
            // the reach gate, the predictive commit and the close-quarters branch.
            var engage = AccessTools.Method(soldierType, "ResolveBatonEngagement",
                new[] { typeof(PlayerControllerB), typeof(EnemyAI) });
            Check(engage != null, "the production baton engagement decision is reachable from the fixture");
            if (engage != null)
            {
                // #1019 S5: the samples are derived from the close-quarters WINDOW, not from the
                // gate's inner wall alone. The exemption's own band is
                // [BatonConnectInner(1) - SwingAbortMargin, BatonAttackMinRange) = [0.63, 1.27),
                // and the old -.1/-.4/-.7 offsets were chosen against a 1.62 m wall: against the
                // 1.27 m one the deepest of them lands at 0.57 m, BELOW the measured band, where
                // the close-in correctly backs out instead. Three points strictly inside the
                // window - just under the wall, the midpoint, and just inside the measured inner
                // edge - keep the row measuring the exemption rather than its edge.
                // #1101: derive the window from the CONTACT's own profile, not from the Humanoid
                // constants. The contact driven here is a CrawlerAI, which the GroundCrawler adapter
                // takes (BlacksiteThreatAdapters.cs:659), and #1063 WP2 made the band per-profile:
                // GroundCrawler is the Humanoid band translated by -0.10 m, so its window is
                // [0.53, 1.17) against the Humanoid [0.63, 1.27). The Humanoid-derived samples
                // opened at 1.17 m - exactly the crawler's own MinReach, which
                // BatonCloseQuartersSwingFor refuses by `range >= MinReach(profile)` - so the first
                // sample fell through to the ordinary gate and committed swing 0. The band each
                // swing is measured against is read here too, so the assertion below states the
                // profile's own numbers rather than the Humanoid literals.
                var abortMarginField = AccessTools.Field(policyType, "SwingAbortMargin");
                var geometryType = assembly.GetType(Ns + "BlacksiteEngagementGeometry", true);
                var minReachCall = AccessTools.Method(geometryType, "MinReach");
                var connectInnerCall = AccessTools.Method(geometryType, "ConnectInner");
                if (abortMarginField == null || minReachCall == null || connectInnerCall == null)
                    throw new Exception("#1019 S5/#1101: SwingAbortMargin, BlacksiteEngagementGeometry.MinReach or .ConnectInner is missing - the close-quarters window cannot be derived");
                object contactProfile = Enum.Parse(assembly.GetType(Ns + "BlacksiteBodyProfile", true), "GroundCrawler");
                float bandOther = (float)connectInnerCall.Invoke(null, new object[] { contactProfile, 1 });
                float bandZero = (float)connectInnerCall.Invoke(null, new object[] { contactProfile, 0 });
                float closeInner = bandOther - (float)abortMarginField.GetValue(null);
                minRange = (float)minReachCall.Invoke(null, new object[] { contactProfile });
                float[] insideRanges =
                {
                    minRange - .1f,
                    (closeInner + minRange) * .5f,
                    closeInner + .02f
                };
                foreach (float range in insideRanges)
                {
                    var state = Prop(baton, "Value");
                    Set(state, "Phase", Enum.Parse(phaseType, "Ready")); Set(state, "Swing", (byte)0);
                    Set(state, "Started", 9000d); Set(state, "Sequence", (uint)9700);
                    Set(baton, "m_InternalValue", state);
                    Set(soldier, "_nextSwing", 0);
                    Place(range);
                    clock = 9000d;
                    engage.Invoke(soldier, new object[] { null, (EnemyAI)crawler });
                    var after = Prop(baton, "Value");
                    string phase = Get(after, "Phase").ToString();
                    int committed = Convert.ToInt32(Get(after, "Swing"));
                    string blocked = (string)Prop(soldier, "BatonBlockedReason");
                    evidence.Add($"insideReach@{F(range)}=phase:{phase},swing:{committed},blocked:{blocked}");
                    Check(phase == "Swing",
                        $"a contact {F(range)} m away - inside the {F(minRange)} m minimum reach and square on the nose - is swung at "
                        + $"rather than backed away from: phase={phase}, blocked={blocked}");
                    Check(phase != "Swing" || committed == 1 || committed == 2,
                        $"the close-quarters swing is 1 or 2, whose measured band starts at {F(bandOther)} m for this contact's "
                        + $"profile, never 0 whose band starts at {F(bandZero)} m: swing={committed}");
                }
            }

            // (4) #988 round 2, BLOCKING 1. The cargo hand-over, under exactly the alert that broke
            // it: a live exact monster contact inside ThreatRadius, which is what makes B2's
            // re-draw run every server frame. PrepareHandsForCargo is a POLL - the duty board acts
            // only on the frame it returns true - so it has to be able to observe Stowed.
            var prepare = AccessTools.Method(soldierType, "PrepareHandsForCargo");
            var tickBaton = AccessTools.Method(soldierType, "TickBatonServer", new[] { typeof(bool) });
            float stowSeconds = Constant(batonPolicy, "StowSeconds", 1.7f);
            soldier.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward, Vector3.up));
            monsterHost.transform.position = Vector3.forward * 4f;
            // #874 WP F: a positional anchor alone is not an attackable alert. Receive the real
            // crawler order, which retains its identity. #1293 R1: the knowledge half is the squad
            // table's row, which this fixture has no director for; the order alone is the alert.
            crawler.enabled = true; crawler.isOutside = soldier.isOutside;
            Physics.SyncTransforms();
            Call(soldier, "ReceiveMonsterAlertOrder", crawler);
            var alertProperty = AccessTools.Property(soldierType, "BatonAlertIsLive");
            bool alertLive = alertProperty != null && (bool)alertProperty.GetValue(soldier);
            Check(alertLive, "the hand-over case runs under a live alert: an exact monster track 4 m away is inside the 12 m threat radius");
            // Start from Ready, the state the alert re-draw holds a raider in.
            var handoverState = Prop(baton, "Value");
            Set(handoverState, "Phase", Enum.Parse(phaseType, "Ready")); Set(handoverState, "Started", 9000d);
            Set(handoverState, "Sequence", (uint)9800);
            Set(baton, "m_InternalValue", handoverState);
            clock = 9000d;
            bool granted = (bool)prepare.Invoke(soldier, null);
            string afterPoll = Get(Prop(baton, "Value"), "Phase").ToString();
            Check(!granted && afterPoll == "Stowing",
                $"a poll from Ready begins the stow rather than granting the hands: granted={granted}, phase={afterPoll}");
            // Then run the server clock across the whole stow at the production think cadence, with
            // the alert live the entire time, polling exactly as the duty board does.
            string observed = "never";
            float observedAt = -1f;
            for (int step = 1; step <= 120 && observed == "never"; step++)
            {
                clock = 9000d + step * Think;
                tickBaton.Invoke(soldier, new object[] { false });
                if ((bool)prepare.Invoke(soldier, null))
                { observed = Get(Prop(baton, "Value"), "Phase").ToString(); observedAt = step * Think; }
            }
            evidence.Add($"handover={observed}@{F(observedAt)}s stow={F(stowSeconds)}s alert={alertLive}");
            Check(observed == "Stowed",
                "a member with a live in-radius monster contact that is asked to free its hands actually frees them: "
                + $"the poll observed {observed} across {F(120 * Think)} s of the alert re-draw");
            Check(observedAt >= 0f && observedAt <= stowSeconds + Think * 2f,
                $"and it frees them inside the authored stow, not on a timeout: observed at {F(observedAt)} s, stow {F(stowSeconds)} s");
            // The latch is bounded: past CargoHandoverSeconds with nobody polling, the alert draws again.
            float handoverSeconds = Constant(soldierType, "CargoHandoverSeconds", -1f);
            Check(handoverSeconds > stowSeconds && handoverSeconds < 10f,
                $"the hand-over latch is bounded by one stow and a margin rather than by the fight: {F(handoverSeconds)} s");
            var pending = AccessTools.Property(soldierType, "IsCargoHandoverPending");
            Check(pending != null && (bool)pending.GetValue(soldier),
                "the latch is observable while a hand-over is in progress");

            // (5) #988 round 2, NIT 5. The damage clock (HasRecentDamage) stamped by the production
            // damage path. #1305 H (C2): the decision's damage lock is deleted; the clock stays the
            // fact a bitten baton member's convergence on its live contact reads
            // (TryConvergeOnOrderedContact), which needs a mission, a squad director and a contact
            // and is not drivable headlessly; what IS drivable is that ApplyDamageServer stamps it.
            var applyDamage = AccessTools.Method(soldierType, "ApplyDamageServer");
            var recentDamage = AccessTools.Property(soldierType, "HasRecentDamage");
            Check(applyDamage != null && recentDamage != null, "the production damage path and its clock are reachable");
            if (applyDamage != null && recentDamage != null)
            {
                Check(!(bool)recentDamage.GetValue(soldier), "a member that has not been hit has no recent damage");
                // Health first: ApplyDamageServer on a zero-health snapshot resolves a death, and
                // this row is about the clock the hit stamps, not about the death path.
                var healthState = Prop(spawn, "Value");
                Set(healthState, "Health", 10); Set(spawn, "m_InternalValue", healthState);
                applyDamage.Invoke(soldier, new object[] { 2, null });
                Check((bool)recentDamage.GetValue(soldier),
                    "a member the production damage path just hit for force 2 has recent damage");
                evidence.Add("recentDamage=armed");
            }

            Debug.Log("S988_CONNECT headOffset=" + F(headOffset) + " " + string.Join(" | ", evidence));
            if (failures.Count > 0) throw new Exception(string.Join(" | ", failures));
            Debug.Log("PASS built melee connect rules: a squadmate's body and a combat-ineligible player neither block nor consume a baton swing, "
                + "while the identical plate as world geometry still blocks every one of them; a baton blow that kills reports KillClear once (#1271 S8); "
                + "a contact inside the minimum reach is committed to "
                + "with swing 1 or 2 instead of held at the gate; a member under a live in-radius monster alert that is asked to free its hands "
                + "reaches Stowed inside the authored stow instead of being re-drawn forever by the alert; and the production damage path stamps "
                + "the recent-damage clock the convergence reads.");
        }
        finally
        {
            playerEligible = true; killOnHit = false;
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            foreach (var o in owned) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            owned.Clear();
            if (restoreAssets)
            {
                AccessTools.Field(assetsType, "_bundle").SetValue(null, savedBundle);
                AccessTools.Field(assetsType, "_attempted").SetValue(null, savedAttempted);
                ((System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null)).Clear();
            }
            if (ownsEquipment && equipment != null) equipment.Unload(true);
            if (ownsContracts && contracts != null) contracts.Unload(true);
            if (savedRound != null) { Singleton(typeof(StartOfRound), savedRound); savedRound.collidersAndRoomMaskAndDefault = savedMask; }
            if (savedManager != null) Singleton(typeof(RoundManager), savedManager);
            harmony.UnpatchSelf();
        }
    }
}
