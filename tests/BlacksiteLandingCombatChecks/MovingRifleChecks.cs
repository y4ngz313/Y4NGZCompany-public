using System;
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
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1219 F2.1: a rifleman fights a laterally moving contact 8-12 m away for thirty simulated seconds
// on real Unity frames, and the row reports whether he moves while he shoots and whether he still
// hits. Lawson, 2026-09-26: "ranged soldiers never move while shooting or even move much at all".
//
// What runs, all production IL on the isolated fixture copy:
//   * the actual BlacksiteSoldierVanilla prefab, bound by the production Start (rig binding,
//     Navigator.ConfigureAgent, the aim pose helper, the animator the bundle authors);
//   * every frame, the statements of BlacksiteSoldierAI.Update that a living, unstunned, uncaptured
//     rifleman on open ground reaches, in Update's own order: MeasureActualMovement,
//     UpdateAnimation (which writes the locomotion parameters, drives the aim pose and emits the
//     [UAT][Gait] sample), UpdateEquipmentPresentation, Navigator.TickMaintenance, TickWorldLadder,
//     TickJump, EnsureCombatController, Navigator.SetAutomaticRotation,
//     BlacksiteCombatController.TickServer(ResolveCombatDisabledServer()), UpdatePoseFlagsServer,
//     UpdateFacing and Brain.Frame - so target acquisition (TryFindCombatTarget over the squad
//     table), every fire gate (sight, acquisition ramp, settle, aim readiness off the real animator, the
//     friendly lane), every movement decision (UpdateTacticalMovement -> SetCombatDestination) and
//     every round (FireShotEvent -> ResolveAuthoritativeShot against the target's real collider)
//     are the runtime's. Unity itself moves the NavMeshAgent, advances the animator and calls the
//     soldier's LateUpdate (Navigator.LateTick).
//   * #1293 R1: what the rifleman knows is the squad table, written by the squad's perception pass.
//     This member has no squad director, so the fixture runs the director's pass for its one member
//     on the pass's own clock (BlacksiteSightPolicy.VisualTickSeconds): the production
//     PerceiveServer, then the table's Expire, then RequestDecision(World) to the member on a
//     ChangeCount move. The table is fixture-owned and the accessor (TryGetWorld) answers with it.
//   * nothing writes a decision timer, a weapon state, a destination, a speed or a facing.
//
// Declared boundaries - network identity, network transport, presentation fan-out and the target's
// damage receipt, none of them a movement or fire-eligibility decision:
//   * Update's first line returns for an unspawned NetworkObject, so the statements above are
//     entered by this fixture; the ones it does not enter (stun refresh, transport lifecycle, raid
//     withdrawal, cargo threat, monster reaction, entrance/elevator rides, lights and role cues)
//     all return without effect for this member on open ground with no mission.
//   * IsServerAuthority answers host; GetServerTime answers the frame clock (Time.timeAsDouble);
//     NetworkVariable writes land in their stored value (SetDirty/CanClientWrite) and the weapon
//     snapshot is stored the way RifleGuardChecks stores it; SyncPositionToClients is skipped.
//   * voices and squad reports (RequestAcquisitionVoice, RequestSquadVoice, ReportAllyAttachedToSquad,
//     ReportKillClearToSquad) and the monster-side reactions to gunfire
//     (SignalSoldierThreat, ForceAggro) are skipped: this member has no squad, and the target is a
//     stimulus whose path the fixture owns.
//   * the target is an Eyeless Dog body (FixtureDog, component disabled so no native AI runs) on a
//     real NavMeshAgent the fixture steers along a lateral line 10 m in front of the rifleman;
//     EnemyAI.HitEnemyOnLocalClient is its damage receipt: HP is taken (so the #1083 give-up clock
//     sees real damage), counted, and nothing else runs. It starts with enough HP to live 30 s.
//   * BlacksiteDiagnostics is enabled and its lines are captured into the row's UAT trace with the
//     production format, and a detail capture window is kept open so the production [UAT][Gait]
//     sampler runs. The actual MX16A4 model is attached using the RiflePoseProbe fixture's
//     presentation boundary, so the production muzzle-angle and support-grip gates remain active.
//
// Firing is never forced: every shot counted here is one the production controller released. Shot
// counts therefore differ organically between builds; the hit comparison is made over the common
// prefix of both runs' shots (the first min(n_after, n_before) rounds, same fps, same seed) as well
// as over each run's full count, and both are reported.
//
// Acceptance (coordinator, 2026-09-27): per fps, >= 30 % of the released rounds leave a body that
// moved on that frame, and the hit rate is >= the C baseline's (4acf6c80, same fixture, same seed,
// same fps) minus 10 percentage points. The baseline run passes -f2Baseline, which records the same
// evidence without the moving assertion; the candidate run requires -f2BaselineEvidence with a
// nonempty shot sequence at every requested frame rate before any candidate row starts.
public static class BlacksiteMovingRifleChecks
{
    internal const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Base = 1300f;
    private const float RowSeconds = 30f;
    private const float TargetRange = 10f, TargetLateral = 4f, TargetSpeed = 3f;
    private const float MovingShare = .30f, HitRateSlack = .10f;
    // Planar body displacement per frame below this is numerical rest, not motion.
    private const float RestSpeed = .01f;
    private static readonly int[] Rates = { 30, 60, 120 };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly List<string> Lines = new List<string>();
    private static readonly List<Shot> Shots = new List<Shot>();
    private static int damageReceipts;
    private static Func<Shot> sampleShot;

    private sealed class Shot
    {
        internal float At, BodySpeed, AgentSpeed, Distance, TargetSpeed;
        internal string Impact, State, Clips;
        internal bool Hit => Impact == "Enemy";
    }

    private sealed class RateResult
    {
        internal int Fps, Shots, Hits, Moving, MovingOverThreshold, DistanceInBand, Cancelled, Receipts;
        internal int StandingRecoveries, StandingRecoveriesMoving;
        internal float Seconds, MinDistance = float.PositiveInfinity, MaxDistance;
        internal string HitSequence = "";
        internal string ProductionFired = "absent";
    }

    private static string F(float v) => v.ToString("0.000", Inv);
    internal static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    internal static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    internal static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    internal static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    internal static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    internal static float Planar(Vector3 v) { v.y = 0f; return v.magnitude; }

    internal static bool Skip() => false;
    internal static bool True(ref bool __result) { __result = true; return false; }
    internal static bool ServerTime(ref double __result) { __result = Time.timeAsDouble; return false; }
    internal static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    private static bool EnemyHit(EnemyAI __instance, int __0) { damageReceipts++; __instance.enemyHP -= __0; return false; }
    // The production line format (BlacksiteDiagnostics.Log), so the trace reads like a Gale log.
    private static bool Capture(string area, string message)
    {
        Lines.Add("[Info   :MoonContracts] [MoonContracts.Blacksite][UAT][" + (area ?? "General") + "] t="
            + Time.time.ToString("0.00", Inv) + " " + message);
        return false;
    }
    private static object fixtureWorld;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }
    // Every round the controller actually spent, sampled on the frame it left the muzzle.
    private static void ShotPresented(object[] __args)
    {
        if (sampleShot == null) return;
        var shot = sampleShot();
        shot.Impact = __args[4].ToString();
        Shots.Add(shot);
    }

    internal static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    internal static string Argument(string flag)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    // Shared unspawned-host boundary for the real-frame rifle rows; production Start still runs.
    internal static EnemyAI CreateRifleman(Assembly assembly, GameObject prefab, EnemyType enemyType,
        List<GameObject> owned, string name, Vector3 start, ulong networkId)
    {
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var actor = Object.Instantiate(prefab); owned.Add(actor); actor.name = name;
        foreach (var behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
        actor.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.forward, Vector3.up));
        var scanNode = new GameObject("BlacksiteSoldierScanNode");
        scanNode.transform.SetParent(actor.transform, false);
        scanNode.AddComponent<FixtureScanNode>();
        var agent = actor.AddComponent<NavMeshAgent>();
        var soldier = (EnemyAI)actor.AddComponent(soldierType);
        soldier.agent = agent;
        soldier.enemyType = enemyType;
        soldier.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
        Call(Prop(soldier, "Navigator"), "Bind", agent);
        foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
        // Unity's missing GetComponent<T> is a fake null that `??` keeps.
        var net = actor.GetComponent<NetworkObject>();
        if (net == null) net = actor.AddComponent<NetworkObject>();
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, networkId);
        AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, networkId);
        const int memberIndex = 4;
        Set(soldier, "_index", memberIndex);
        var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
        Set(spawnState, "IsConfigured", true); Set(spawnState, "MemberIndex", memberIndex);
        Set(spawnState, "Equipment", (byte)0);
        Set(spawnState, "Health", (int)AccessTools.Field(policyType, "SoldierHealth").GetValue(null));
        Set(spawn, "m_InternalValue", spawnState);
        Set(soldier, "_initialized", true);
        soldier.isOutside = true; soldier.isEnemyDead = false; soldier.stunNormalizedTimer = -1f;
        agent.Warp(start);
        Check(!(bool)Prop(soldier, "UsesBaton"), name + ": the member carries the rifle");
        return soldier;
    }

    internal static GameObject AttachWeaponModel(Assembly assembly, EnemyAI soldier, GameObject weaponTemplate)
    {
        Call(soldier, "TryAttachHostedWeapon");
        var visual = Get(soldier, "_weaponVisual");
        Check(visual != null, soldier.name + ": production weapon visual exists");
        var rig = Get(soldier, "_rigBinding");
        var weaponRoot = (Transform)Prop(rig, "WeaponRoot");
        var model = Object.Instantiate(weaponTemplate, weaponRoot, false);
        var tuning = assembly.GetType(Ns + "BlacksiteRetrievalTuning", true);
        model.transform.localPosition = (Vector3)AccessTools.Field(tuning, "HostedWeaponLocalPosition").GetValue(null);
        model.transform.localRotation = Quaternion.Euler((Vector3)AccessTools.Field(tuning, "HostedWeaponLocalEuler").GetValue(null));
        model.transform.localScale = Vector3.one * (float)AccessTools.Field(tuning, "HostedWeaponUniformScale").GetValue(null);
        Set(visual, "_model", model);
        Set(visual, "_attachAttempted", true);
        return model;
    }

    internal static Dictionary<int, string> ReadBaselineEvidence(string path)
    {
        Check(!string.IsNullOrEmpty(path) && File.Exists(path),
            "#1219 F2 moving rifle: candidate requires an existing -f2BaselineEvidence file");
        var rates = new Dictionary<int, string>();
        foreach (string line in File.ReadAllLines(path))
        {
            var match = Regex.Match(line, @"^F2_MOVING_RIFLE_RATE fps=(\d+) .*hitSequence=([01]+)$");
            if (match.Success) rates[int.Parse(match.Groups[1].Value, Inv)] = match.Groups[2].Value;
        }
        int[] missing = Rates.Where(fps => !rates.ContainsKey(fps)).ToArray();
        Check(missing.Length == 0,
            "#1219 F2 moving rifle: missing baseline FPS rows with nonempty shot sequences: " + string.Join(",", missing));
        return rates;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        bool baseline = Array.IndexOf(args, "-f2Baseline") >= 0;
        string evidencePath = Argument("-f2EvidencePath") ?? Path.Combine(Application.dataPath, "../f2-moving-rifle-evidence.txt");
        evidencePath = Path.GetFullPath(evidencePath);
        string tracePath = Path.Combine(Path.GetDirectoryName(evidencePath), Path.GetFileNameWithoutExtension(evidencePath) + "-uat.log");
        string baselinePath = Argument("-f2BaselineEvidence");
        var baselineRates = baseline ? null : ReadBaselineEvidence(baselinePath);
        string contractsPath = Argument("-contractsBundlePath");
        Check(contractsPath != null && Argument("-equipmentBundlePath") != null,
            "#1219 F2 moving rifle: the row runs the actual soldier prefab and animator, so it needs -contractsBundlePath and -equipmentBundlePath");

        var harmony = new Harmony(parent.Id + ".movingRifle");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var targetingType = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var movingThresholdField = AccessTools.Field(policyType, "MovingShotSpeedThreshold");
        float movingThreshold = movingThresholdField != null ? Convert.ToSingle(movingThresholdField.GetRawConstantValue()) : .5f;

        var owned = new List<GameObject>();
        GameObject Make(string name, Vector3 at) { var go = new GameObject(name); owned.Add(go); go.transform.position = at; return go; }
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance; var oldNetwork = GameNetworkManager.Instance;
        float savedCapture = Time.captureDeltaTime;
        var capture = AccessTools.Field(diagnosticsType, "DetailCapture").GetValue(null);
        float savedDetailSeconds = (float)Prop(capture, "ConfiguredSeconds");
        object savedEquipmentBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
        object savedEquipmentAttempted = AccessTools.Field(assetsType, "_attempted").GetValue(null);
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        AssetBundle weaponBundle = null;
        GameObject weaponTemplate = null;
        // Assigned inside the try block; RunRate (below) reads them.
        FixtureRoundManager manager = null; GameObject prefab = null; EnemyType soldierEnemyType = null;
        // #1293 R1: the squad table and the perception pass's clock, read by RunRate.
        var worldType = assembly.GetType(Ns + "BlacksiteWorldModel", true);
        var worldRowType = assembly.GetType(Ns + "BlacksiteWorldRow", true);
        float visualTick = Convert.ToSingle(AccessTools.Field(assembly.GetType(Ns + "BlacksiteSightPolicy", true), "VisualTickSeconds").GetValue(null));
        var results = new List<RateResult>();
        var trace = new StringBuilder();
        Lines.Clear(); Shots.Clear(); sampleShot = null;
        try
        {
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#1219 F2 moving rifle: fixture boundary " + prefix + " has no production method");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMovingRifleChecks), prefix));
            }
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Patch(method, nameof(Skip)); }
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            // The installed base Start expects a spawned scene enemy; the soldier's own Start runs.
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            // Returns on its first line for an unspawned NetworkObject; its statements are entered below.
            Patch(AccessTools.Method(soldierType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(ServerTime));
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon));
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(FixtureWorld));
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(Capture));
            harmony.Patch(AccessTools.Method(soldierType, "PresentAuthoritativeShot"),
                postfix: new HarmonyMethod(typeof(BlacksiteMovingRifleChecks), nameof(ShotPresented)));
            if (!InternalEditorUtility.tags.Contains("Enemy")) InternalEditorUtility.AddTag("Enemy");
            string weaponPath = Argument("-f2WeaponBundlePath");
            Check(!string.IsNullOrEmpty(weaponPath) && File.Exists(weaponPath),
                "#1219 F2 moving rifle: supply the real MX16A4 -f2WeaponBundlePath");
            weaponBundle = AssetBundle.LoadFromFile(weaponPath);
            Check(weaponBundle != null, "#1219 F2 moving rifle: MX16A4 bundle loads");
            weaponTemplate = weaponBundle.LoadAllAssets<GameObject>().SingleOrDefault(p => p.name == "Y4NGZ_MX16A4");
            Check(weaponTemplate != null && weaponTemplate.GetComponentsInChildren<Renderer>(true).Length > 0,
                "#1219 F2 moving rifle: the real Y4NGZ_MX16A4 rendered prefab exists; no primitive fallback");
            using (var hash = System.Security.Cryptography.SHA256.Create())
            using (var stream = File.OpenRead(weaponPath))
                Debug.Log("F2_WEAPON path=" + weaponPath + " sha256="
                    + BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant());

            // ---- the world -------------------------------------------------------------------
            var round = Make("MovingRifleRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Layer 11 is the world the sight test sees (RifleGuardChecks' convention); the target's
            // body is on Enemies (19), outside it, as in the game. Rounds see every layer.
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 1;
            manager = Make("MovingRifleRoundManager", Vector3.zero).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("MovingRifleNetwork", Vector3.zero).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            // One uncontrolled player far away: the player scan exists and considers nobody.
            var player = Make("MovingRifleAbsentPlayer", new Vector3(Base + 200f, 0f, Base + 200f)).AddComponent<FixturePlayer>();
            player.gameplayCamera = Make("MovingRifleAbsentPlayerCamera", player.transform.position + Vector3.up * 1.6f).AddComponent<Camera>();
            player.playerEye = player.gameplayCamera.transform;
            player.isPlayerControlled = false; player.isPlayerDead = false; player.isInsideFactory = false;
            round.allPlayerScripts = new[] { (PlayerControllerB)player };
            network.localPlayerController = player;

            var ground = Make("MovingRifleGround", new Vector3(Base, -.1f, Base)); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(80f, .2f, 80f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(80f, .2f, 80f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(90f, 12f, 90f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "#1219 F2 moving rifle: the fixture bakes its ground");
            mesh = NavMesh.AddNavMeshData(data);

            // ---- the actual soldier prefab and equipment bundle --------------------------------
            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath)) ?? AssetBundle.LoadFromFile(contractsPath);
            Check(contracts != null, "#1219 F2 moving rifle: the contracts bundle loads");
            prefab = contracts.LoadAsset<GameObject>(prefabPath);
            Check(prefab != null, "#1219 F2 moving rifle: the actual soldier prefab loads");
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
                ?? AssetBundle.LoadFromFile(Argument("-equipmentBundlePath"));
            Check(equipment != null, "#1219 F2 moving rifle: the equipment bundle loads");
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            soldierEnemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType").Invoke(null, new object[] { prefab });
            Check(soldierEnemyType != null, "#1219 F2 moving rifle: the production EnemyType");

            foreach (int fps in Rates)
                results.Add(await RunRate(fps));

            // ---- the evidence ------------------------------------------------------------------
            var evidence = new StringBuilder();
            evidence.AppendLine("# #1219 F2 moving rifle evidence; build=" + (baseline ? "baseline" : "candidate")
                + " assembly=" + assembly.Location + " seconds=" + F(RowSeconds));
            foreach (var r in results)
                evidence.AppendLine(Summary(r));
            Directory.CreateDirectory(Path.GetDirectoryName(evidencePath));
            File.WriteAllText(evidencePath, evidence.ToString());
            File.WriteAllText(tracePath, trace.ToString());
            Debug.Log("F2_EVIDENCE path=" + evidencePath + " trace=" + tracePath);

            var failures = new List<string>();
            foreach (var r in results)
            {
                float movingShare = r.Shots > 0 ? r.Moving / (float)r.Shots : 0f;
                float hitRate = r.Shots > 0 ? r.Hits / (float)r.Shots : 0f;
                if (r.Seconds < RowSeconds - 1e-3f)
                    failures.Add($"fps={r.Fps}: the row simulated {F(r.Seconds)} s, under {F(RowSeconds)} s");
                if (r.DistanceInBand != r.Shots)
                    failures.Add($"fps={r.Fps}: the contact left the 8-12 m band on {r.Shots - r.DistanceInBand} of {r.Shots} rounds "
                        + $"(min={F(r.MinDistance)}, max={F(r.MaxDistance)}); the geometry under test was not held");
                if (r.Shots == 0) failures.Add($"fps={r.Fps}: no rounds in {F(r.Seconds)} s; no accuracy baseline or candidate proof");
                if (!baseline)
                {
                    if (r.Shots > 0 && movingShare < MovingShare)
                        failures.Add($"fps={r.Fps}: {r.Moving} of {r.Shots} rounds ({F(movingShare * 100f)} %) left a moving body; >= {F(MovingShare * 100f)} % required");
                }
                if (!baseline)
                {
                    string before = baselineRates[r.Fps];
                    int common = Math.Min(before.Length, r.HitSequence.Length);
                    float beforeFull = before.Length > 0 ? before.Count(c => c == '1') / (float)before.Length : 0f;
                    float beforeCommon = common > 0 ? before.Substring(0, common).Count(c => c == '1') / (float)common : 0f;
                    float afterCommon = common > 0 ? r.HitSequence.Substring(0, common).Count(c => c == '1') / (float)common : 0f;
                    bool passFull = hitRate >= beforeFull - HitRateSlack - 1e-4f;
                    bool passCommon = common > 0 && afterCommon >= beforeCommon - HitRateSlack - 1e-4f;
                    Debug.Log($"F2_HITRATE_COMPARE fps={r.Fps} baselineShots={before.Length} baselineHits={before.Count(c => c == '1')} "
                        + $"candidateShots={r.Shots} candidateHits={r.Hits} baselineRate={F(beforeFull)} candidateRate={F(hitRate)} "
                        + $"commonShots={common} baselineCommonRate={F(beforeCommon)} candidateCommonRate={F(afterCommon)} "
                        + $"slack={F(HitRateSlack)} full={(passFull ? "PASS" : "FAIL")} common={(passCommon ? "PASS" : "FAIL")}");
                    if (!passFull || !passCommon)
                        failures.Add($"fps={r.Fps}: hit rate {F(hitRate)} ({r.Hits}/{r.Shots}), common-prefix {F(afterCommon)} over {common}, "
                            + $"is below the C baseline {F(beforeFull)} ({before.Count(c => c == '1')}/{before.Length}), common-prefix {F(beforeCommon)}, minus {F(HitRateSlack)}");
                }
            }
            Check(failures.Count == 0, "#1219 F2 moving rifle: " + string.Join(" || ", failures));
            Debug.Log("PASS moving rifle (#1219 F2" + (baseline ? ", baseline record" : "") + "): the actual soldier prefab and its animator, "
                + "production Start, the Update statements of a living rifleman on open ground and Brain.Frame on real frames, "
                + "against an Eyeless Dog body walked laterally 10 m ahead at " + F(TargetSpeed) + " m/s, " + F(RowSeconds) + " s per rate: "
                + string.Join("; ", results.Select(r => $"{r.Fps} fps shots={r.Shots} hits={r.Hits} moving={r.Moving} (>{F(movingThreshold)} m/s: {r.MovingOverThreshold})"))
                + ". Evidence " + evidencePath + ", UAT trace " + tracePath + ".");
        }
        finally
        {
            sampleShot = null;
            Time.captureDeltaTime = savedCapture;
            Call(capture, "Configure", savedDetailSeconds);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, savedEquipmentBundle);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, savedEquipmentAttempted);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            if (weaponBundle != null) weaponBundle.Unload(true);
            harmony.UnpatchSelf();
            Lines.Clear(); Shots.Clear();
        }

        // ---- one rate: a fresh rifleman and target, thirty simulated seconds ------------------
        async Task<RateResult> RunRate(int fps)
        {
            var result = new RateResult { Fps = fps };
            float dt = 1f / fps;
            Time.captureDeltaTime = dt;
            await NextFrame(); await NextFrame();
            Check(Mathf.Abs(Time.deltaTime - dt) <= 1e-5f, $"#1219 F2 moving rifle: a play-mode frame must be 1/{fps} s, saw {Time.deltaTime}");
            UnityEngine.Random.InitState(1219 + fps);
            Lines.Clear(); Shots.Clear(); damageReceipts = 0;
            var rateOwned = new List<GameObject>();

            // The rifleman, through the same path ContractAssetLoader and the coil encounter use.
            Vector3 start = new Vector3(Base, 0f, Base - 5f);
            var soldier = CreateRifleman(assembly, prefab, soldierEnemyType, rateOwned, "MovingRifleman" + fps, start, (ulong)(12190 + fps));
            var agent = soldier.agent;
            var navigator = Prop(soldier, "Navigator");
            const int memberIndex = 4;

            // The target: an Eyeless Dog body on its own agent, walked by the fixture.
            var dogRoot = new GameObject("MovingRifleDog" + fps); rateOwned.Add(dogRoot);
            dogRoot.transform.position = start + new Vector3(-TargetLateral, 0f, TargetRange);
            var dogAgent = dogRoot.AddComponent<NavMeshAgent>();
            var dog = (EnemyAI)dogRoot.AddComponent<FixtureDog>();
            dog.enabled = false;
            dog.agent = dogAgent;
            var dogNet = dogRoot.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(dogNet, (ulong)(12290 + fps));
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(dog, (ulong)(12290 + fps));
            dog.isOutside = true; dog.isEnemyDead = false; dog.stunNormalizedTimer = -1f; dog.enemyHP = 100000;
            dog.eye = new GameObject("MovingRifleDogEye").transform;
            dog.eye.SetParent(dogRoot.transform, false); dog.eye.localPosition = new Vector3(0f, .7f, .5f);
            var body = new GameObject("MovingRifleDogBody"); body.layer = 19; body.tag = "Enemy";
            body.transform.SetParent(dogRoot.transform, false);
            var box = body.AddComponent<BoxCollider>(); box.center = new Vector3(0f, .45f, 0f); box.size = new Vector3(.8f, .9f, 1.4f);
            dogAgent.speed = TargetSpeed; dogAgent.acceleration = 40f; dogAgent.angularSpeed = 720f; dogAgent.autoBraking = false;
            dogAgent.Warp(dogRoot.transform.position);
            manager.SpawnedEnemies.Clear();
            manager.SpawnedEnemies.Add(dog);
            Physics.SyncTransforms();

            // One frame: the soldier's own Start (rig, agent, animator, aim pose, combat controller).
            await NextFrame();
            Check((bool)Get(soldier, "_runtimeComponentsReady"),
                "#1219 F2 moving rifle: the production Start completed for the rifleman: agentRadius=" + agent.radius);
            var combat = Get(soldier, "_combatController");
            Check(combat != null, "#1219 F2 moving rifle: Start built the combat controller");
            // The mission's spawn configuration (BlacksiteSoldierAI.ConfigureServer) arms the loadout.
            Call(combat, "ConfigureServerLoadout");
            // #1293 R1: an empty squad table for this rate's rifleman, who holds perception slot 0.
            fixtureWorld = Activator.CreateInstance(worldType, true);
            AccessTools.Property(soldierType, "PerceptionSlot").SetValue(soldier, 0);
            var animator = (Animator)Get(soldier, "_animator");
            Check(animator != null && animator.runtimeAnimatorController != null, "#1219 F2 moving rifle: the prefab's animator and controller are bound");
            // No camera renders this headless row. Match RiflePoseProbe's fixture boundary so
            // Unity evaluates the real animator/OnAnimatorIK/LateUpdate instead of culling bones.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Substitute only the optional plugin's model attachment, as RiflePoseProbe does.
            AttachWeaponModel(assembly, soldier, weaponTemplate);
            int identity = (int)Prop(soldier, "DiagnosticIdentity");
            Call(capture, "Configure", RowSeconds + 10f);

            var perceive = M(soldier, "PerceiveServer");
            var expire = M(fixtureWorld, "Expire");
            var changeCount = AccessTools.PropertyGetter(worldType, "ChangeCount");
            var requestDecision = M(soldier, "RequestDecision", assembly.GetType(Ns + "BlacksiteDecisionCause", true));
            object worldCause = Enum.Parse(assembly.GetType(Ns + "BlacksiteDecisionCause", true), "World");
            var expired = Activator.CreateInstance(typeof(List<>).MakeGenericType(worldRowType));
            float nextPerception = 0f;
            int perceivedChanges = (int)changeCount.Invoke(fixtureWorld, null);
            var brain = Prop(soldier, "Brain");
            MethodInfo M(object owner, string name, params Type[] types)
            {
                var method = types.Length == 0 ? AccessTools.Method(owner.GetType(), name) : AccessTools.Method(owner.GetType(), name, types);
                if (method == null) throw new Exception("#1219 F2 moving rifle: production " + owner.GetType().Name + "." + name + " is missing");
                return method;
            }
            var measure = M(soldier, "MeasureActualMovement");
            var animation = M(soldier, "UpdateAnimation");
            var presentation = M(soldier, "UpdateEquipmentPresentation");
            var maintenance = M(navigator, "TickMaintenance");
            var ladder = M(navigator, "TickWorldLadder");
            var jump = M(navigator, "TickJump");
            var ensureCombat = M(soldier, "EnsureCombatController");
            var rotation = M(navigator, "SetAutomaticRotation", typeof(bool));
            var ownsFacing = AccessTools.PropertyGetter(controllerType, "OwnsFacing");
            var tick = M(combat, "TickServer", typeof(bool));
            var disabled = M(soldier, "ResolveCombatDisabledServer");
            var poseFlags = M(soldier, "UpdatePoseFlagsServer", typeof(bool));
            var facing = M(soldier, "UpdateFacing");
            var brainFrame = M(brain, "Frame");
            var openWindow = AccessTools.Method(diagnosticsType, "OpenDetailWindow");
            var stateProperty = AccessTools.Property(controllerType, "CurrentState");
            var soldierBody = soldier.transform;
            Vector3 lastBody = soldierBody.position, lastTarget = dogRoot.transform.position;
            float frameBodySpeed = 0f, frameTargetSpeed = 0f;
            string Clips()
            {
                var infos = animator.GetCurrentAnimatorClipInfo(0);
                return infos.Length == 0 ? "none" : string.Join("|", infos.Select(i => (i.clip != null ? i.clip.name : "none") + ":" + i.weight.ToString("0.00", Inv)));
            }
            sampleShot = () => new Shot
            {
                At = Time.time,
                BodySpeed = frameBodySpeed,
                AgentSpeed = agent.enabled && agent.isOnNavMesh ? Planar(agent.velocity) : 0f,
                Distance = Vector3.Distance(soldierBody.position, dogRoot.transform.position),
                TargetSpeed = frameTargetSpeed,
                State = stateProperty.GetValue(combat).ToString(),
                Clips = Clips()
            };

            trace.AppendLine("[Info   :MoonContracts] Priming round contract current=f2-moving-rifle-" + fps + "fps member=" + memberIndex);
            float side = 1f, began = Time.time, nextWindow = 0f;
            string lastState = null; float recoveredAt = -1f;
            var postRecovery = new List<string>();
            // Post-burst recovery observability (#1219 F2 integration review): whether a body that
            // fired its burst standing starts moving again during Recovering. Observed, never driven.
            int burstFirstShot = 0, recoveryFrames = 0, recoveryMoving = 0, recoveryIndex = 0;
            bool standingBurst = false; float recoveryMax = 0f, recoveryFirstMove = -1f, recoveryBegan = 0f;
            string recoveryClips = "none";
            var recoveries = new List<string>();
            while (Time.time - began < RowSeconds)
            {
                await NextFrame();
                float now = Time.time;
                frameBodySpeed = Planar(soldierBody.position - lastBody) / Time.deltaTime;
                frameTargetSpeed = Planar(dogRoot.transform.position - lastTarget) / Time.deltaTime;
                lastBody = soldierBody.position; lastTarget = dogRoot.transform.position;
                if (now >= nextWindow)
                {
                    nextWindow = now + 1f;
                    openWindow.Invoke(null, new object[] { identity, memberIndex, "f2-moving-rifle" });
                }

                // The stimulus: a lateral walk on the line 10 m ahead of wherever the rifleman now is.
                Vector3 goal = new Vector3(soldierBody.position.x + side * TargetLateral, 0f, soldierBody.position.z + TargetRange);
                if (Planar(dogRoot.transform.position - goal) < .5f)
                {
                    side = -side;
                    goal = new Vector3(soldierBody.position.x + side * TargetLateral, 0f, soldierBody.position.z + TargetRange);
                }
                if (dogAgent.isOnNavMesh) dogAgent.SetDestination(goal);

                // BlacksiteSoldierAI.Update, in its own order, for a living host rifleman.
                measure.Invoke(soldier, null);
                animation.Invoke(soldier, null);
                presentation.Invoke(soldier, null);
                maintenance.Invoke(navigator, null);
                if ((bool)ladder.Invoke(navigator, null) || (bool)jump.Invoke(navigator, null))
                    throw new Exception("#1219 F2 moving rifle: open ground offered a ladder or a jump to the rifleman");
                // The squad's perception pass (BlacksiteSquadDirector.UpdatePerceptionServer), for
                // this squad of one, on its own 0.1 s clock.
                if (now >= nextPerception)
                {
                    nextPerception = now + visualTick;
                    perceive.Invoke(soldier, new object[] { fixtureWorld, now });
                    ((System.Collections.IList)expired).Clear();
                    expire.Invoke(fixtureWorld, new object[] { now, expired });
                    int changes = (int)changeCount.Invoke(fixtureWorld, null);
                    if (changes != perceivedChanges) { perceivedChanges = changes; requestDecision.Invoke(soldier, new[] { worldCause }); }
                }
                ensureCombat.Invoke(soldier, null);
                rotation.Invoke(navigator, new object[] { !(bool)ownsFacing.Invoke(combat, null) });
                tick.Invoke(combat, new object[] { (bool)disabled.Invoke(soldier, null) });
                poseFlags.Invoke(soldier, new object[] { false });
                facing.Invoke(soldier, null);
                brainFrame.Invoke(brain, null);

                // Production-risk evidence: after a burst recovers, a walking body should not keep
                // the planted fire clip. Sampled half a second after each Recovering -> Ready.
                string state = stateProperty.GetValue(combat).ToString();
                if (state == "FiringBurst" && lastState != "FiringBurst") burstFirstShot = Shots.Count;
                if (state == "Recovering" && lastState != "Recovering")
                {
                    var burstShots = Shots.Skip(burstFirstShot).ToList();
                    standingBurst = burstShots.Count > 0 && burstShots.All(s => s.BodySpeed <= RestSpeed);
                    recoveryFrames = recoveryMoving = 0; recoveryMax = 0f; recoveryFirstMove = -1f; recoveryBegan = now; recoveryClips = "none";
                }
                if (state == "Recovering")
                {
                    recoveryFrames++;
                    recoveryMax = Mathf.Max(recoveryMax, frameBodySpeed);
                    if (frameBodySpeed > RestSpeed)
                    {
                        recoveryMoving++;
                        if (recoveryFirstMove < 0f) { recoveryFirstMove = now - recoveryBegan; recoveryClips = Clips(); }
                    }
                }
                if (lastState == "Recovering" && state != "Recovering")
                    recoveries.Add($"burst={recoveryIndex++} standingBurst={standingBurst} recoverySeconds={F(now - recoveryBegan)} frames={recoveryFrames} "
                        + $"movingFrames={recoveryMoving} maxSpeed={F(recoveryMax)} firstMoveAfter={F(recoveryFirstMove)} firstMovingClips=[{recoveryClips}] next={state}");
                if (lastState == "Recovering" && state == "Ready") recoveredAt = now;
                if (recoveredAt >= 0f && now - recoveredAt >= .5f)
                {
                    postRecovery.Add($"t={now.ToString("0.00", Inv)} speed={F(frameBodySpeed)} clips=[{Clips()}]");
                    recoveredAt = -1f;
                }
                lastState = state;
            }

            result.Seconds = Time.time - began;
            result.Receipts = damageReceipts;
            result.Cancelled = Lines.Count(l => l.Contains("[UAT][Shot]") && l.Contains(" cancelled "));
            var fired = Lines.Where(l => l.Contains("[UAT][Shot]") && l.Contains(" fired ")).ToList();
            if (fired.Count > 0)
            {
                var speeds = fired.Select(l => Regex.Match(l, @"speed=([\d.]+)")).Where(m => m.Success)
                    .Select(m => float.Parse(m.Groups[1].Value, Inv)).ToList();
                int prodMoving = fired.Count(l => l.Contains("moving=True"));
                result.ProductionFired = $"lines={fired.Count} movingTrue={prodMoving} meanSpeed={F(speeds.Count > 0 ? speeds.Average() : 0f)}";
            }
            var sequence = new StringBuilder();
            for (int i = 0; i < Shots.Count; i++)
            {
                var s = Shots[i];
                result.Shots++;
                if (s.Hit) result.Hits++;
                if (s.BodySpeed > RestSpeed) result.Moving++;
                if (s.BodySpeed > movingThreshold) result.MovingOverThreshold++;
                if (s.Distance >= 8f && s.Distance <= 12f) result.DistanceInBand++;
                else Debug.Log($"F2_RANGE_VIOLATION fps={fps} shot={i} distance={F(s.Distance)}");
                result.MinDistance = Mathf.Min(result.MinDistance, s.Distance);
                result.MaxDistance = Mathf.Max(result.MaxDistance, s.Distance);
                sequence.Append(s.Hit ? '1' : '0');
                Debug.Log($"F2_SHOT fps={fps} i={i} t={s.At.ToString("0.00", Inv)} bodySpeed={F(s.BodySpeed)} agentSpeed={F(s.AgentSpeed)} "
                    + $"moving={s.BodySpeed > RestSpeed} distance={F(s.Distance)} targetSpeed={F(s.TargetSpeed)} impact={s.Impact} "
                    + $"weaponState={s.State} clips=[{s.Clips}]");
            }
            result.HitSequence = sequence.ToString();
            foreach (var line in postRecovery) Debug.Log($"F2_POSTRECOVERY fps={fps} {line}");
            foreach (var line in recoveries) Debug.Log($"F2_RECOVERY fps={fps} {line}");
            result.StandingRecoveries = recoveries.Count(l => l.Contains("standingBurst=True"));
            result.StandingRecoveriesMoving = recoveries.Count(l => l.Contains("standingBurst=True") && !l.Contains("movingFrames=0 "));
            foreach (var line in Lines) trace.AppendLine(line);
            Debug.Log(Summary(result));
            if (result.Shots == 0)
                Debug.Log($"F2_NOSHOT fps={fps} lastDecisions: " + string.Join(" || ",
                    Lines.Where(l => l.Contains("[UAT][CombatDecision]") || l.Contains("[UAT][CombatMovement]")).Reverse().Take(6).Reverse()));

            manager.SpawnedEnemies.Clear();
            fixtureWorld = null;
            sampleShot = null;
            Call(navigator, "Dispose");
            foreach (var go in rateOwned) if (go != null) Object.DestroyImmediate(go);
            Physics.SyncTransforms();
            return result;
        }
    }

    private static string Summary(RateResult r)
    {
        float moving = r.Shots > 0 ? r.Moving / (float)r.Shots : 0f, hit = r.Shots > 0 ? r.Hits / (float)r.Shots : 0f;
        return $"F2_MOVING_RIFLE_RATE fps={r.Fps} seconds={F(r.Seconds)} shots={r.Shots} hits={r.Hits} hitRate={F(hit)} "
            + $"movingShots={r.Moving} movingShare={F(moving)} overThreshold={r.MovingOverThreshold} cancelled={r.Cancelled} "
            + $"damageReceipts={r.Receipts} standingBurstRecoveries={r.StandingRecoveries} standingRecoveriesMoving={r.StandingRecoveriesMoving} "
            + $"distanceInBand={r.DistanceInBand} minDistance={F(r.Shots > 0 ? r.MinDistance : 0f)} "
            + $"maxDistance={F(r.MaxDistance)} productionFired=({r.ProductionFired}) hitSequence={r.HitSequence}";
    }
}
