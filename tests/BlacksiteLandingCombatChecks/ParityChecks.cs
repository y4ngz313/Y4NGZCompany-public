using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEditor;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S0: the vanilla parity harness. On real interior geometry - four ripped vanilla tiles and the
// Toystore AtHallwayT and AtHallwayS tiles from their shipped bundle - a production soldier and a bare vanilla
// NavMeshAgent walk the same targets from the same start, and a target fails when the soldier does
// not arrive inside 1.25 x the vanilla agent's time. A failure is named by the soldier's own
// stallOwner token, read through the builder the [UAT][Motion] line prints from
// (BlacksiteNavigator.BuildMotionSample -> BlacksiteMotionPolicy.Describe). Nothing here decides
// what a finding means; every failure is a row.
//
// Production here: the soldier prefab from the contracts bundle, prepared the way
// ContractAssetLoader.PrepareBlacksitePrefab prepares it (agent values, rig contract, hit and body
// colliders), bound the way EnsureRuntimeComponents binds it (Navigator.Bind, ConfigureAgent,
// EnsureInteractions), and driven every frame by the Update motor ladder in its production order
// (MeasureActualMovement, TickMaintenance, TickWorldLadder, TickJump, ApplyAgentMoveSpeed) and by
// LateTick, so the link crossing and the navigator's corridor ring both run. The
// bake is the vanilla dungeon bake by value (RoundManager.BakeDunGenNavMesh -> NavMeshSurface.CollectSources
// with collectObjects Children: layers 35072, render meshes, the NavMeshModifier markups and
// NavMeshModifierVolume boxes, no obstacle- or agent-bearing source; agent type 0 at radius 0.35 /
// height 1 / slope 55.9 / climb 0.8 / min region 2, which the group also writes into the project's
// agent-type-0 settings for its duration) and the sweep mask is the vanilla
// StartOfRound.collidersAndRoomMaskAndDefault 1107298561. Every tile root carries a DunGen.Tile, as in
// the live dungeon.
//
// Fixture boundaries, all named:
//   - The DECISION is the fixture's. The brain's selection needs a mission, a director and a
//     planner; here the member holds one duty goal (the target) and the duty board's own navigator
//     request, SetDestinationThrottled(goal, issuer: "duty:Sweep"), is made once at the start of
//     the leg and again on every decision production requests for the member (RequestDecision,
//     observed by a postfix), which is when the brain enters its executor. A request raised by
//     that navigator request itself is dropped, as the brain drops a self-caused one.
//   - LateTick for frame N runs at the start of frame N+1's step, before anything else of that
//     frame: the position it sweeps is the one the agent left at the end of frame N.
//   - The two actors walk one after the other, never together: two agents at one start push each
//     other. The idle actor's agent (soldier) or GameObject (reference) is disabled.
//   - Legs are chained: each leg starts where the reference arrived on the previous one; the
//     soldier gets there through the production transfer (BlacksiteNavigator.TryTransferTo).
//   - Ripped tiles carry only GameObject, Transform, MeshRenderer (no materials), MeshFilter,
//     colliders, OffMeshLink and NavMeshObstacle (PrepareInteriorTiles.py): every MonoBehaviour is
//     dropped. As in the live dungeon the bake ignores the obstacles and the carving ones cut the
//     baked mesh afterwards. Toystore: under
//     Arrangements only the arrangements ToystoreArrangements names stay active (AtHallwayT A+D,
//     AtHallwayS C+D) and every Blockers child is off, standing in for DunGen's LocalPropSet choice.
public static class BlacksiteParityChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string SoldierPrefab = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
    private const string TileFolder = "Assets/InteriorTiles/";
    // The Toystore tiles from the bundle, and the LocalPropSet arrangements each one keeps active:
    // AtHallwayT's A holds the overhead Beam (7)/(8) and its D the Beam (20) the morning log names;
    // AtHallwayS's C holds a floor-level Beam (7) (y 0.15) and its D a floor-level Beam (8) (y 0.17),
    // the two the log names 15 m apart at one z.
    private static readonly Dictionary<string, string[]> ToystoreArrangements = new Dictionary<string, string[]>
    {
        ["AtHallwayT"] = new[] { "ArrangementA", "ArrangementD" },
        ["AtHallwayS"] = new[] { "ArrangementC", "ArrangementD" },
    };
    private static bool IsToystore(string tile) => ToystoreArrangements.ContainsKey(tile);
    // Facts §E: StartOfRound.collidersAndRoomMaskAndDefault = Default | Room | Colliders | Terrain | Vehicle.
    private const int SweepMask = 1107298561;
    // Facts §D: the dungeon NavMeshSurface layerMask = Room 8 | Colliders 11 | NavigationSurface 15.
    private const int BakeLayers = 35072;
    private static readonly int[] Rates = { 30, 60, 120 };
    private const int TargetCount = 20;
    private const float GridStep = 2f, GridSample = 1f, TargetSpacing = 2f, NodeSample = 2f;
    private const float ReferenceLimitSeconds = 60f, RatioLimit = 1.25f;
    private const float StillSpeed = .2f, StillSeconds = 4f, ArrivalMargin = .25f;
    // A soldier leg is measured only from the reference's own start: placed on the navmesh (the
    // nearest bake point within 0.1 m) and within 0.25 m of it across the floor.
    private const float StartOnMesh = .1f, StartDisplacement = .25f;
    private const string DutyKind = "Sweep";

    private static readonly List<string> Lines = new List<string>();
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
    // #1293 R3: the members production asked to decide, and the member whose request is in flight.
    private static readonly HashSet<object> decisionRequested = new HashSet<object>();
    private static object deciding;
    private static void DecisionRequested(object __instance, object[] __args)
    {
        if (ReferenceEquals(__instance, deciding)) return;
        decisionRequested.Add(__instance);
        if (traces.TryGetValue(__instance, out var trace)) trace.Pending.Add(__args[0].ToString());
    }

    // #1293 R3 (A1(c)) PARITY_DECISION_SEQUENCE: per member and leg, the ordered decisions the
    // fixture answers. Each entry is the causes production requested since the previous answer
    // ("fixture" for the leg's own request) and the destination the answer requested. Causes still
    // pending when the leg ends close the sequence as an "unanswered" entry, printed and never
    // compared. At is printed, never compared.
    private sealed class DecisionTrace
    {
        internal float From;
        internal readonly List<string> Pending = new List<string>();
        internal readonly List<(string Entry, float At)> Entries = new List<(string Entry, float At)>();
    }
    private static readonly Dictionary<object, DecisionTrace> traces = new Dictionary<object, DecisionTrace>();
    private static void BeginTrace(Actor soldier) => traces[soldier.Ai] = new DecisionTrace { From = Time.time };
    private static void EndTrace(Actor soldier, Dictionary<string, List<(string Entry, float At)>> into, string key)
    {
        if (!traces.TryGetValue(soldier.Ai, out var trace)) return;
        traces.Remove(soldier.Ai);
        if (trace.Pending.Count > 0) trace.Entries.Add((Unanswered + string.Join("+", trace.Pending), Time.time - trace.From));
        string unique = key;
        for (int n = 2; into.ContainsKey(unique); n++) unique = key + "#" + n;
        into[unique] = trace.Entries;
    }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static string V(Vector3 p) => p.x.ToString("0.0", CultureInfo.InvariantCulture) + ","
        + p.y.ToString("0.0", CultureInfo.InvariantCulture) + "," + p.z.ToString("0.0", CultureInfo.InvariantCulture);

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

    private static object Invoke(MethodInfo method, object target, params object[] args)
    {
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    // The production members this harness reaches, resolved once.
    private sealed class Production
    {
        internal Type Soldier, Navigator, Rig, State, Loader, Clutter;
        internal MethodInfo Bind, Configure, Interactions, Maintenance, Ladder, Jump, Speed, Request,
            LateTick, Warp, Sample, Describe, PathToken, Measure, Decide, TryBind, HitDetection, BodyCollision, Combat, LevelGeometry, StepClimb,
            NoteDutyAttempt, RouteGeneration, ForgetIssued;
        internal PropertyInfo NavigatorProperty;
        internal FieldInfo MeasuredSpeed, ArrivalFloor, SamplePath;
        internal string Issuer;
    }

    private sealed class Actor
    {
        internal GameObject Root;
        internal EnemyAI Ai;
        internal NavMeshAgent Agent;
        internal object Navigator;
    }

    private sealed class Target
    {
        internal string Name;
        internal Vector3 Position;
        internal string Skipped;
        // A named target (door:, pipe:, link:, island:) is walked even when it lies near the leg's
        // start; only the grid fill is skipped there.
        internal bool Forced;
    }

    public static async Task Run(Assembly assembly, Harmony parent, bool cartRoutesOnly = false)
    {
        var harmony = new Harmony(parent.Id + ".parity");
        var failures = new List<string>();
        int rows = 0, unresolved = 0;
        var owned = new List<GameObject>();
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        float savedCapture = Time.captureDeltaTime, savedFixed = Time.fixedDeltaTime, savedScale = Time.timeScale;
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var attemptedField = AccessTools.Field(assetsType, "_attempted");
        var bundleField = AccessTools.Field(assetsType, "_bundle");
        object savedAttempted = attemptedField.GetValue(null), savedBundle = bundleField.GetValue(null);
        // BlacksitePhysicalStep reads the project's agent-type-0 climb; the game's project settings are
        // radius .35, height 1, slope 55.9, climb .8 (facts §D). This project's differ, so the group
        // sets the game's values for its own duration and puts the project's back afterwards.
        // (NavMeshBuilder.navMeshSettingsObject is the scene's bake settings, not these.)
        var navSettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset")[0]);
        float[] savedAgent = null;
        // BlacksitePhysicalStep.StepClimb caches the climb it first reads (-1 = unread); an earlier
        // group fills it with this project's value, so the group clears it after writing the game's
        // settings and again when it has put the project's back.
        var stepClimbCache = AccessTools.Field(assembly.GetType(Ns + "BlacksitePhysicalStep", true), "_stepClimb");
        try
        {
            if (stepClimbCache == null) throw new Exception("#874 S0 parity: BlacksitePhysicalStep._stepClimb is gone");
            savedAgent = SetProjectAgent(navSettings, GameAgent);
            stepClimbCache.SetValue(null, -1f);
            var p = Resolve(assembly);
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#874 S0 parity: a fixture seam is missing for " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteParityChecks), prefix));
            }
            var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.Method(p.Soldier, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            harmony.Patch(p.Decide, postfix: new HarmonyMethod(typeof(BlacksiteParityChecks), nameof(DecisionRequested)));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(Skip));
            // The hit capsule's vanilla contact handler asks CompareTag("Enemy"), a tag this project
            // does not define; there is no player or enemy on these tiles for it to touch.
            Patch(AccessTools.Method(typeof(EnemyAICollisionDetect), "OnTriggerStay"), nameof(Skip));

            // The round singletons live on INACTIVE hosts, so their vanilla Awake/Start/Update never
            // run across the frames this group steps.
            if (RoundManager.Instance == null)
            { var host = new GameObject("ParityRoundManager"); host.SetActive(false); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (RoundManager.Instance.SpawnedEnemies == null) RoundManager.Instance.SpawnedEnemies = new List<EnemyAI>();
            if (StartOfRound.Instance == null)
            { var host = new GameObject("ParityStartOfRound"); host.SetActive(false); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = SweepMask;

            var args = Environment.GetCommandLineArgs();
            int contractsIndex = Array.IndexOf(args, "-contractsBundlePath");
            int equipmentIndex = Array.IndexOf(args, "-equipmentBundlePath");
            if (contractsIndex < 0 || equipmentIndex < 0)
                throw new Exception("#874 S0 parity needs -contractsBundlePath and -equipmentBundlePath");
            var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(SoldierPrefab))
                ?? AssetBundle.LoadFromFile(args[contractsIndex + 1]);
            var prefab = contracts != null ? contracts.LoadAsset<GameObject>(SoldierPrefab) : null;
            if (prefab == null) throw new Exception("#874 S0 parity: the production soldier prefab did not load from " + args[contractsIndex + 1]);
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
                ?? AssetBundle.LoadFromFile(args[equipmentIndex + 1]);
            if (equipment == null) throw new Exception("#874 S0 parity: the equipment bundle did not load from " + args[equipmentIndex + 1]);
            // LifecycleChecks.cs:83-86: the static the production loader fills from beside its assembly.
            attemptedField.SetValue(null, true);
            bundleField.SetValue(null, equipment);
            int interiorIndex = Array.IndexOf(args, "-interiorBundlePath");
            string interiorBundle = interiorIndex >= 0 && interiorIndex + 1 < args.Length ? args[interiorIndex + 1] : null;

            // RunNative.ps1 passes -interiorTilesUnavailable when it could not extract the ripped tiles
            // this run (no ripped project, no Python): whatever an earlier run left in the project is
            // not this run's fixture, so every ripped tile is UNRESOLVED with that reason.
            int unavailableIndex = Array.IndexOf(args, "-interiorTilesUnavailable");
            string unavailable = unavailableIndex >= 0 && unavailableIndex + 1 < args.Length ? args[unavailableIndex + 1] : null;
            string inventoryPath = Path.Combine(Application.dataPath, "InteriorTiles/inventory.json");
            string inventory = unavailable == null && File.Exists(inventoryPath) ? File.ReadAllText(inventoryPath) : null;
            string Choice(string key)
            {
                var match = inventory != null ? Regex.Match(inventory, "\"" + key + "\": \"([^\"]+)\"") : Match.Empty;
                return match.Success ? match.Groups[1].Value : null;
            }
            var tiles = new List<(string Name, string Missing)>
            {
                ("HallwayCorner", unavailable), ("LargeForkTileB", unavailable), ("AtHallwayT", null), ("AtHallwayS", null),
                (Choice("mansion") ?? "Mansion", unavailable ?? (Choice("mansion") == null ? "no mansion choice in " + inventoryPath : null)),
                (Choice("mineshaft") ?? "Mineshaft", unavailable ?? (Choice("mineshaft") == null ? "no mineshaft choice in " + inventoryPath : null))
            };
            if (cartRoutesOnly)
            {
                PayloadCartRouteChecks.RunCorridors(assembly);
                // #1262 P1: a Jump-area link beside a link-free detour, the link alone, and a walkable-area link.
                PayloadCartRouteChecks.RunLinkDetour(assembly);
                tiles.RemoveAll(tile => tile.Name != "LargeForkTileB");
            }
            foreach (var tile in tiles)
            {
                if (tile.Missing != null)
                { unresolved++; Debug.Log("Parity/" + tile.Name + "/*: UNRESOLVED " + tile.Missing); continue; }
                try
                {
                    (int ran, int failed, bool resolved) = await RunTile(p, prefab, tile.Name, interiorBundle, owned, failures, cartRoutesOnly);
                    rows += ran;
                    if (!resolved) unresolved++;
                }
                catch (Exception e)
                {
                    // A tile whose setup throws is a failed row; the tiles after it still run.
                    string row = "Parity/" + tile.Name + "/*: FAIL harness " + e.GetType().Name + ": " + e.Message;
                    rows++; failures.Add(row);
                    Debug.LogException(e);
                    Debug.Log(row);
                }
            }
        }
        finally
        {
            if (savedAgent != null) SetProjectAgent(navSettings, savedAgent);
            stepClimbCache?.SetValue(null, -1f);
            Time.captureDeltaTime = savedCapture; Time.fixedDeltaTime = savedFixed; Time.timeScale = savedScale;
            harmony.UnpatchSelf();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
            attemptedField.SetValue(null, savedAttempted);
            bundleField.SetValue(null, savedBundle);
            Lines.Clear();
            decisionRequested.Clear(); deciding = null; traces.Clear();
            Physics.SyncTransforms();
        }
        if (cartRoutesOnly && unresolved > 0)
            throw new Exception("#1219 D cart route fixture requires the real LargeForkTileB tile");
        if (failures.Count > 0)
            throw new Exception("#874 S0 parity: " + failures.Count + " of " + rows + " rows failed ("
                + unresolved + " tiles unresolved): " + string.Join(" || ", failures));
        Debug.Log(cartRoutesOnly
            ? "PASS #1219 D cart routes: LargeForkTileB, narrow doorway and clear room"
            : "PASS #874 S0 parity: " + rows + " rows, " + unresolved + " tiles unresolved");
    }

    // Facts §D: the game's agent type 0.
    private static readonly float[] GameAgent = { .35f, 1f, 55.9f, .8f };
    private static readonly string[] AgentFields = { "agentRadius", "agentHeight", "agentSlope", "agentClimb" };

    // Writes radius/height/slope/climb into the project's agent-type-0 settings and returns the
    // values it replaced.
    private static float[] SetProjectAgent(SerializedObject settings, float[] values)
    {
        settings.Update();
        var type = settings.FindProperty("m_Settings.Array.data[0].agentTypeID");
        if (type == null || type.intValue != 0)
            throw new Exception("#874 S0 parity: the project's first agent settings are not agent type 0");
        var previous = new float[AgentFields.Length];
        for (int i = 0; i < AgentFields.Length; i++)
        {
            var field = settings.FindProperty("m_Settings.Array.data[0]." + AgentFields[i]);
            if (field == null) throw new Exception("#874 S0 parity: no " + AgentFields[i] + " in the project's agent settings");
            previous[i] = field.floatValue;
            field.floatValue = values[i];
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        return previous;
    }

    private static string ProjectAgent()
    {
        var agent = NavMesh.GetSettingsByIndex(0);
        return F(agent.agentRadius) + "/" + F(agent.agentHeight) + "/" + F(agent.agentSlope) + "/" + F(agent.agentClimb);
    }

    private static Production Resolve(Assembly assembly)
    {
        var p = new Production();
        p.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        p.Navigator = p.Soldier.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        p.Rig = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        p.State = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        p.Loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var sampleType = assembly.GetType(Ns + "BlacksiteMotionSample", true);
        var policy = assembly.GetType(Ns + "BlacksiteMotionPolicy", true);
        var jobKind = assembly.GetType(Ns + "BlacksiteJobKind", true);
        p.NavigatorProperty = AccessTools.Property(p.Soldier, "Navigator");
        p.Bind = AccessTools.Method(p.Navigator, "Bind", new[] { typeof(NavMeshAgent) });
        p.Configure = AccessTools.Method(p.Navigator, "ConfigureAgent");
        p.Interactions = AccessTools.Method(p.Navigator, "EnsureInteractions");
        p.Maintenance = AccessTools.Method(p.Navigator, "TickMaintenance");
        p.Ladder = AccessTools.Method(p.Navigator, "TickWorldLadder");
        p.Jump = AccessTools.Method(p.Navigator, "TickJump");
        p.Speed = AccessTools.Method(p.Navigator, "ApplyAgentMoveSpeed");
        p.Request = AccessTools.Method(p.Navigator, "SetDestinationThrottled",
            new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
        p.LateTick = AccessTools.Method(p.Navigator, "LateTick", new[] { typeof(float) });
        p.Warp = AccessTools.Method(p.Navigator, "TryTransferTo", new[] { typeof(Vector3) });
        p.Sample = AccessTools.Method(p.Navigator, "BuildMotionSample", new[] { typeof(float) });
        p.Describe = AccessTools.Method(policy, "Describe", new[] { sampleType });
        p.SamplePath = AccessTools.Field(sampleType, "Path");
        p.PathToken = p.SamplePath != null ? AccessTools.Method(policy, "PathToken", new[] { p.SamplePath.FieldType }) : null;
        p.Measure = AccessTools.Method(p.Soldier, "MeasureActualMovement");
        p.Decide = AccessTools.Method(p.Soldier, "RequestDecision");
        p.Combat = AccessTools.Method(p.Soldier, "EnsureCombatController");
        p.TryBind = AccessTools.Method(p.Rig, "TryBind");
        p.HitDetection = AccessTools.Method(p.Loader, "EnsureSoldierHitDetection");
        p.BodyCollision = AccessTools.Method(p.Loader, "EnsureSoldierBodyCollision");
        p.Clutter = assembly.GetType(Ns + "BlacksiteClutterObstacle", true);
        p.LevelGeometry = AccessTools.Method(p.Clutter, "IsStaticLevelGeometry", new[] { typeof(Collider) });
        p.NoteDutyAttempt = AccessTools.Method(p.Navigator, "NoteDutyAttempt");
        p.RouteGeneration = AccessTools.PropertyGetter(p.Navigator, "RouteGeneration");
        p.ForgetIssued = AccessTools.Method(p.Navigator, "ForgetIssuedDestination");
        p.StepClimb = AccessTools.PropertyGetter(assembly.GetType(Ns + "BlacksitePhysicalStep", true), "StepClimb");
        p.MeasuredSpeed = AccessTools.Field(p.Soldier, "_speedLast1s");
        p.ArrivalFloor = AccessTools.Field(sampleType, "ArrivalFloor");
        // BlacksiteMemberOrder.IssuerTag for a duty-stamped order: "duty:" + DutyKind.
        p.Issuer = "duty:" + Enum.Parse(jobKind, DutyKind);
        foreach (var member in new MemberInfo[] { p.Navigator, p.NavigatorProperty, p.Bind, p.Configure, p.Interactions,
                     p.Maintenance, p.Ladder, p.Jump, p.Speed, p.Request, p.LateTick, p.Warp, p.Sample,
                     p.Describe, p.PathToken, p.Measure, p.Decide, p.Combat, p.TryBind, p.HitDetection, p.BodyCollision,
                     p.LevelGeometry, p.StepClimb, p.NoteDutyAttempt, p.RouteGeneration, p.MeasuredSpeed, p.ArrivalFloor, p.SamplePath,
                     p.ForgetIssued })
            if (member == null) throw new Exception("#874 S0 parity: a production member the harness drives is gone");
        return p;
    }

    // ---- the world ------------------------------------------------------------------------------

    private static GameObject LoadTile(string tile, string interiorBundle, out AssetBundle loaded, out string source, out string failure)
    {
        loaded = null; failure = null;
        if (!IsToystore(tile))
        {
            source = TileFolder + tile + ".prefab";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (asset == null) failure = "no fixture prefab at " + source + " (RunNative.ps1 runs PrepareInteriorTiles.py for -Check Parity)";
            return asset;
        }
        source = interiorBundle ?? "(no -interiorBundlePath)";
        if (string.IsNullOrEmpty(interiorBundle) || !File.Exists(interiorBundle))
        { failure = "interior bundle not found: " + source; return null; }
        loaded = AssetBundle.LoadFromFile(interiorBundle);
        if (loaded == null) { failure = "AssetBundle.LoadFromFile returned null for " + interiorBundle; return null; }
        // The tile is not a container asset: DunGen's tile sets (level1hallwaytiles.asset) reference
        // it, so loading the bundle's assets loads it as their dependency.
        loaded.LoadAllAssets();
        var prefab = Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(g => g.name == tile && g.transform.parent == null && !g.scene.IsValid());
        if (prefab == null) failure = "no " + tile + " root among the loaded assets of " + interiorBundle;
        else source = interiorBundle + ":" + tile;
        return prefab;
    }

    private static Bounds RendererBounds(GameObject root)
    {
        bool any = false; var bounds = new Bounds(root.transform.position, Vector3.zero);
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled) continue;
            if (!any) { bounds = renderer.bounds; any = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }

    private static async Task<(int Rows, int Failed, bool Resolved)> RunTile(Production p, GameObject prefab, string tile,
        string interiorBundle, List<GameObject> owned, List<string> failures, bool cartRoutesOnly)
    {
        GameObject root = null; AssetBundle loaded = null; NavMeshData data = null; NavMeshDataInstance mesh = default;
        var rebuilt = new List<Mesh>();
        int ran = 0, failed = 0;
        try
        {
            var asset = LoadTile(tile, interiorBundle, out loaded, out string source, out string failure);
            if (asset == null) { Debug.Log("Parity/" + tile + "/*: UNRESOLVED " + failure); return (0, 0, false); }
            root = Object.Instantiate(asset, Vector3.zero, Quaternion.identity);
            root.name = tile;
            var boundary = new StringBuilder();
            // Each kept prop-set candidate, by the host whose pick kept it, for naming a blocker.
            var propHosts = new Dictionary<Transform, string>();
            if (IsToystore(tile))
            {
                // DunGen's LocalPropSet picks at generation; this is the pick the evidence walked.
                string[] keep = ToystoreArrangements[tile];
                var all = root.GetComponentsInChildren<Transform>(true);
                var arrangements = all.FirstOrDefault(t => t.name == "Arrangements");
                var blockers = all.FirstOrDefault(t => t.name == "Blockers");
                if (arrangements != null)
                    foreach (Transform child in arrangements)
                    {
                        child.gameObject.SetActive(keep.Contains(child.name));
                        if (keep.Contains(child.name)) propHosts[child] = HierarchyPath(root.transform, arrangements);
                    }
                if (blockers != null)
                    foreach (Transform child in blockers) child.gameObject.SetActive(false);
                boundary.Append("Arrangements=").Append(arrangements != null ? string.Join("+", keep.Select(k => k.Substring("Arrangement".Length))) : "missing")
                    .Append(" Blockers=").Append(blockers != null ? "off(" + blockers.childCount + ")" : "missing")
                    .Append(" beams=").Append(string.Join("|", root.GetComponentsInChildren<Collider>()
                        .Where(c => c.name.StartsWith("Beam", StringComparison.Ordinal)).Select(c => c.name).Distinct().OrderBy(n => n, StringComparer.Ordinal)));
            }
            else
            {
                boundary.Append("ripped prefab: MonoBehaviours and materials dropped");
                ApplyPropSets(root, tile, boundary, propHosts);
            }
            // In the live dungeon every tile root carries a DunGen.Tile, which is what
            // BlacksiteClutterObstacle.IsStaticLevelGeometry reads; the extraction drops it with the
            // other MonoBehaviours, so a ripped tile gets it back here. The Toystore tiles keep their own.
            if (root.GetComponent<DunGen.Tile>() == null) { root.AddComponent<DunGen.Tile>(); boundary.Append(" dunGenTile=added"); }
            else boundary.Append(" dunGenTile=bundle");
            // The live dungeon keeps its NavMeshObstacles: the bake ignores them (render meshes only),
            // then the carving ones cut the baked mesh at runtime.
            var obstacles = root.GetComponentsInChildren<NavMeshObstacle>().Where(o => o.enabled).ToList();
            var carvers = obstacles.Where(o => o.carving).ToList();
            if (obstacles.Count > 0) boundary.Append(" obstacles=").Append(obstacles.Count).Append(" carving=").Append(carvers.Count);
            var markups = new List<NavMeshBuildMarkup>();
            var volumes = new List<NavMeshBuildSource>();
            if (!IsToystore(tile))
            {
                RebuildProBuilder(root, tile, rebuilt);
                if (rebuilt.Count > 0) boundary.Append(" probuilder=").Append(string.Join("|", rebuilt.Select(m => m.name)));
                RestoreModifiers(root, tile, markups, volumes);
            }
            else
            {
                foreach (var modifier in root.GetComponentsInChildren<NavMeshModifier>())
                    if (modifier.isActiveAndEnabled && Baked(modifier.gameObject) && modifier.AffectsAgentType(0))
                        markups.Add(Markup(modifier.transform, modifier.overrideArea, modifier.area, modifier.ignoreFromBuild,
                            modifier.applyToChildren, modifier.overrideGenerateLinks, modifier.generateLinks));
                foreach (var volume in root.GetComponentsInChildren<NavMeshModifierVolume>())
                    if (volume.isActiveAndEnabled && Baked(volume.gameObject) && volume.AffectsAgentType(0))
                        volumes.Add(ModifierBox(volume.transform, volume.center, volume.size, volume.area));
            }
            Physics.SyncTransforms();

            // Facts §D: the vanilla dungeon bake, by value - NavMeshSurface.CollectSources with
            // collectObjects Children: the modifiers' markups, the render meshes on the baked layers,
            // no source whose object carries a NavMeshAgent or NavMeshObstacle (the surface's
            // ignore defaults), then the modifier volumes as ModifierBox sources.
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, BakeLayers, NavMeshCollectGeometry.RenderMeshes, 0, false,
                markups, false, sources);
            int ignored = sources.RemoveAll(s => s.component != null
                && (s.component.gameObject.GetComponent<NavMeshAgent>() != null || s.component.gameObject.GetComponent<NavMeshObstacle>() != null));
            sources.AddRange(volumes);
            boundary.Append(" markups=").Append(markups.Count).Append(" volumes=").Append(volumes.Count).Append(" ignoredSources=").Append(ignored);
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.agentHeight = 1f; settings.agentSlope = 55.9f; settings.agentClimb = .8f;
            settings.minRegionArea = 2f; settings.overrideVoxelSize = false; settings.overrideTileSize = false;
            settings.buildHeightMesh = false;
            Bounds tileBounds = RendererBounds(root);
            Bounds bakeBounds = tileBounds; bakeBounds.Expand(10f);
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bakeBounds, Vector3.zero, Quaternion.identity);
            if (data == null) { Debug.Log("Parity/" + tile + "/*: UNRESOLVED the bake returned no data from " + sources.Count + " sources"); return (0, 0, false); }
            mesh = NavMesh.AddNavMeshData(data);
            int baked = NavMesh.CalculateTriangulation().indices.Length / 3;
            if (baked == 0) { Debug.Log("Parity/" + tile + "/*: UNRESOLVED the bake produced 0 triangles from " + sources.Count + " sources"); return (0, 0, false); }
            // The carve lands once the obstacle counts as stationary; wait that long, then read the mesh.
            // Each carver prints whether the bake had surface inside its footprint before and after.
            var carveBefore = carvers.Select(MeshInside).ToList();
            if (carvers.Count > 0)
            {
                float settle = carvers.Max(o => o.carveOnlyStationary ? o.carvingTimeToStationary : 0f) + .1f, from = Time.time;
                do await NextFrame(); while (Time.time - from < settle);
            }
            int triangles = NavMesh.CalculateTriangulation().indices.Length / 3;
            if (carvers.Count > 0) boundary.Append(" baked=").Append(baked).Append(" carved=").Append(triangles);
            for (int i = 0; i < carvers.Count; i++)
                boundary.Append(" carve[").Append(carvers[i].name).Append("]=").Append(V(carvers[i].transform.TransformPoint(carvers[i].center)))
                    .Append(" size=").Append(V(Vector3.Scale(carvers[i].size, carvers[i].transform.lossyScale)))
                    .Append(" surfaceInside=").Append(carveBefore[i] ? "yes" : "no").Append('>').Append(MeshInside(carvers[i]) ? "yes" : "no");
            if (cartRoutesOnly)
            {
                PayloadCartRouteChecks.RunPitLinks(p.Soldier.Assembly, root);
                return (1, 0, true);
            }

            // The tile's AI nodes: renamed FixtureAINode<n> by the extraction (the fixture project
            // has no AINode tag); the bundle's own tag index is not resolvable here, so by name.
            var nodeName = IsToystore(tile) ? new Regex(@"^AINode(?: \((\d+)\))?$") : new Regex(@"^FixtureAINode(\d+)$");
            var nodes = root.GetComponentsInChildren<Transform>(true)
                .Select(t => (Node: t, Match: nodeName.Match(t.name)))
                .Where(n => n.Match.Success)
                .OrderBy(n => n.Match.Groups[1].Success ? int.Parse(n.Match.Groups[1].Value, CultureInfo.InvariantCulture) : -1)
                .Select(n => n.Node)
                .ToList();
            var nodeTargets = new List<Target>();
            foreach (var node in nodes)
            {
                var target = new Target { Name = "node:" + node.name, Position = node.position };
                if (NavMesh.SamplePosition(node.position, out NavMeshHit hit, NodeSample, NavMesh.AllAreas)) target.Position = hit.position;
                else target.Skipped = "offMesh";
                nodeTargets.Add(target);
            }
            var startTarget = nodeTargets.FirstOrDefault(t => t.Skipped == null);
            if (startTarget == null) { Debug.Log("Parity/" + tile + "/*: UNRESOLVED no AI node samples onto the bake (nodes=" + nodes.Count + ")"); return (0, 0, false); }
            Vector3 start = startTarget.Position;

            // The named targets that put the soldier where the playtest evidence stood come first;
            // the nodes and the grid fill follow them.
            var targets = new List<Target>();
            var doorNote = new StringBuilder();
            string island = null; bool live = true;
            // The squad row's two legs: the far doorway and back to the start doorway.
            Target farDoor = null, nearDoor = null;
            if (tile == "HallwayCorner")
            {
                // Round 4 walked the corridor doorway to doorway, through the bend where the floor
                // pipes stand. The tile starts at its first doorway.
                var doors = HallwayDoors.Select(name => DoorTarget(root, name, doorNote)).ToList();
                if (doors[0].Skipped == null) start = doors[0].Position;
                else doorNote.Append(" start=node(").Append(doors[0].Name).Append(' ').Append(doors[0].Skipped).Append(')');
                targets.Add(doors[1]);
                targets.Add(doors[0]);
                nearDoor = doors[0];
                farDoor = doors[1];
                // The inner corner between the floor pipes, walked from the second doorway and back.
                var corner = CornerTarget(root, start.y, doorNote);
                Target Again(Target door, string suffix) => new Target { Name = door.Name + suffix, Position = door.Position, Skipped = door.Skipped, Forced = true };
                targets.Add(Again(doors[1], "#2"));
                targets.Add(corner);
                targets.Add(Again(doors[1], "#3"));
                foreach (string pipe in HallwayPipes)
                    targets.Add(PipeTarget(root, pipe, start));
            }
            if (tile == "LargeForkTileB") island = IslandProof(root, start, targets, out live);
            targets.AddRange(nodeTargets);
            AddSamples(targets, tileBounds, start);

            // levelGeometry=<n>/<m>: of the tile's m enabled colliders, the n the production
            // BlacksiteClutterObstacle.IsStaticLevelGeometry calls level geometry (the gate of
            // BlacksitePhysicalStep's Steppable arm); projectAgent0 is the project's agent type 0 the production reads.
            var tileColliders = root.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToList();
            int levelGeometry = tileColliders.Count(c => (bool)Invoke(p.LevelGeometry, null, c));
            var header = new StringBuilder("Parity/" + tile + " header: source=" + source + " boundary=[" + boundary + "] sources="
                + sources.Count + " triangles=" + triangles + " links=" + root.GetComponentsInChildren<OffMeshLink>().Length
                + " nodes=" + nodes.Count + " targets=" + targets.Count + " start=" + V(start)
                + " levelGeometry=" + levelGeometry + "/" + tileColliders.Count + " projectAgent0=" + ProjectAgent()
                + " stepClimb=" + F((float)Invoke(p.StepClimb, null)));
            if (island != null)
            {
                header.Append(" island=").Append(island);
                if (!live) { failed++; failures.Add("Parity/" + tile + " island: " + island); }
            }
            // The colliders the playtest evidence names, with the nearest bake point under them, so a
            // row that never meets them can be read against where they stand.
            string[] named = tile == "HallwayCorner" ? HallwayPipes
                : IsToystore(tile) ? new[] { "Beam (7)", "Beam (8)", "Beam (20)" }
                : tile == "LargeForkTileB" ? new[] { "GeneratorBox" } : new string[0];
            foreach (var collider in root.GetComponentsInChildren<Collider>().Where(c => named.Contains(c.name)))
            {
                var b = collider.bounds;
                header.Append(" evidence[").Append(collider.name).Append("]=").Append(V(b.min)).Append(">").Append(V(b.max));
                if (NavMesh.SamplePosition(b.center, out NavMeshHit under, 3f, NavMesh.AllAreas)) header.Append(" mesh=").Append(V(under.position));
                // BlacksitePhysicalStep's Steppable arm forgives only static level geometry
                // (BlacksiteClutterObstacle.IsStaticLevelGeometry: isStatic, or a DunGen.Tile parent);
                // both the flag and the production predicate are part of the row.
                header.Append(" static=").Append(collider.gameObject.isStatic ? "true" : "false")
                    .Append(" levelGeometry=").Append((bool)Invoke(p.LevelGeometry, null, collider) ? "true" : "false");
            }
            header.Append(doorNote);
            header.Append(" order=").Append(string.Join("|", targets.Select(t => t.Name)));
            Debug.Log(header.ToString());

            // #1293 R3 (A1(c)): each rate's decision sequences, compared below.
            var sequences = new Dictionary<int, Dictionary<string, List<(string Entry, float At)>>>();
            foreach (int fps in Rates)
            {
                ran++;
                string row;
                sequences[fps] = new Dictionary<string, List<(string Entry, float At)>>();
                try
                {
                    var result = await RunRate(p, prefab, tile, fps, start, targets, owned, line => Blocker(root, propHosts, line), sequences[fps]);
                    row = result.Row;
                    if (!result.Ok) { failed++; failures.Add(row.Split('\n')[0]); }
                }
                catch (Exception e)
                {
                    row = "Parity/" + tile + "/" + fps + "fps: FAIL harness " + e.GetType().Name + ": " + e.Message;
                    failed++; failures.Add(row);
                    Debug.LogException(e);
                }
                Debug.Log(row);
            }
            {
                ran++;
                var sequenceRow = DecisionSequenceRow("Parity/" + tile + "/decisionSequence", sequences);
                if (!sequenceRow.Ok) { failed++; failures.Add(sequenceRow.Row.Split('\n')[0]); }
                Debug.Log(sequenceRow.Row);
            }
            // HallwayCorner only: the four-soldier row, after the three single-actor rows, on the
            // same tile, bake and link ends.
            if (tile == "HallwayCorner")
            {
                ran++;
                string row;
                try
                {
                    var result = await RunSquad(p, prefab, tile, start, farDoor, nearDoor, owned, line => Blocker(root, propHosts, line));
                    row = result.Row;
                    if (!result.Ok) { failed++; failures.Add(row.Split('\n')[0]); }
                    ran++;
                    if (!result.SequenceOk) { failed++; failures.Add(result.SequenceRow.Split('\n')[0]); }
                    Debug.Log(result.SequenceRow);
                }
                catch (Exception e)
                {
                    row = "Parity/" + tile + "/squad4: FAIL harness " + e.GetType().Name + ": " + e.Message;
                    failed++; failures.Add(row);
                    Debug.LogException(e);
                }
                Debug.Log(row);
            }
            return (ran, failed, true);
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            if (loaded != null) loaded.Unload(true);
            foreach (var built in rebuilt) if (built != null) Object.DestroyImmediate(built);
            Physics.SyncTransforms();
        }
    }

    // The facility room meshes (HallwayCorner "Mesh", LargeForkTileB "ComplexFactoryRoom" and
    // "BackDoorWall") are ProBuilderMesh components: their MeshFilter and MeshCollider are empty in
    // the shipped prefab and ProBuilder rebuilds both at runtime from the component's own positions
    // and faces. PrepareInteriorTiles.py carries that data by value in <Tile>.probuilder.json; the
    // same triangles are put back on the same MeshFilter and MeshCollider here.
    [Serializable] private sealed class BuiltMeshes { public BuiltMesh[] meshes; }
    [Serializable] private sealed class BuiltMesh { public string path; public string name; public float[] positions; public int[] triangles; }

    private static void RebuildProBuilder(GameObject root, string tile, List<Mesh> rebuilt)
    {
        string file = Path.Combine(Application.dataPath, "InteriorTiles", tile + ".probuilder.json");
        if (!File.Exists(file)) throw new Exception("#874 S0 parity: " + file + " is missing (PrepareInteriorTiles.py writes it)");
        var built = JsonUtility.FromJson<BuiltMeshes>(File.ReadAllText(file));
        foreach (var entry in built.meshes ?? new BuiltMesh[0])
        {
            Transform node = Node(root, entry.path, entry.name, "ProBuilder");
            var vertices = new Vector3[entry.positions.Length / 3];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(entry.positions[i * 3], entry.positions[i * 3 + 1], entry.positions[i * 3 + 2]);
            var built3d = new Mesh { name = entry.name + " (ProBuilder)" };
            if (vertices.Length > 65535) built3d.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            built3d.vertices = vertices;
            built3d.triangles = entry.triangles;
            built3d.RecalculateBounds();
            built3d.RecalculateNormals();
            rebuilt.Add(built3d);
            var filter = node.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh == null) filter.sharedMesh = built3d;
            var collider = node.GetComponent<MeshCollider>();
            if (collider != null && collider.sharedMesh == null) collider.sharedMesh = built3d;
        }
    }

    // The prefab path the extraction wrote (child indices from the root), checked against the name.
    private static Transform Node(GameObject root, string path, string name, string what)
    {
        Transform node = root.transform;
        foreach (string step in path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            node = node.GetChild(int.Parse(step, CultureInfo.InvariantCulture));
        if (node.name != name)
            throw new Exception("#874 S0 parity: " + what + " path " + path + " is " + node.name + ", expected " + name);
        return node;
    }

    // The NavMeshModifier and NavMeshModifierVolume components are MonoBehaviours, so the extraction
    // drops them and carries their values in <Tile>.modifiers.json. They are applied here the way
    // NavMeshSurface.CollectSources applies them: an active, enabled component on a baked layer that
    // affects agent type 0 becomes a markup, or a ModifierBox source.
    [Serializable] private sealed class Modifiers { public ModifierMarkup[] markups; public ModifierVolume[] volumes; }
    [Serializable] private sealed class ModifierMarkup
    {
        public string path; public string name; public bool enabled; public int[] agents;
        public bool overrideArea; public int area; public bool ignoreFromBuild; public bool applyToChildren;
        public bool overrideGenerateLinks; public bool generateLinks;
    }
    [Serializable] private sealed class ModifierVolume
    {
        public string path; public string name; public bool enabled; public int[] agents;
        public float[] center; public float[] size; public int area;
    }

    private static bool Baked(GameObject owner) => (BakeLayers & (1 << owner.layer)) != 0;
    private static bool AffectsAgentZero(int[] agents) => agents != null && (agents.Contains(-1) || agents.Contains(0));

    private static NavMeshBuildMarkup Markup(Transform owner, bool overrideArea, int area, bool ignoreFromBuild,
        bool applyToChildren, bool overrideGenerateLinks, bool generateLinks) => new NavMeshBuildMarkup
    {
        root = owner, overrideArea = overrideArea, area = area, ignoreFromBuild = ignoreFromBuild,
        applyToChildren = applyToChildren, overrideGenerateLinks = overrideGenerateLinks, generateLinks = generateLinks
    };

    // NavMeshSurface.AppendModifierVolumes.
    private static NavMeshBuildSource ModifierBox(Transform owner, Vector3 center, Vector3 size, int area)
    {
        Vector3 scale = owner.lossyScale;
        return new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.ModifierBox,
            transform = Matrix4x4.TRS(owner.TransformPoint(center), owner.rotation, Vector3.one),
            size = new Vector3(size.x * Mathf.Abs(scale.x), size.y * Mathf.Abs(scale.y), size.z * Mathf.Abs(scale.z)),
            area = area
        };
    }

    private static void RestoreModifiers(GameObject root, string tile, List<NavMeshBuildMarkup> markups, List<NavMeshBuildSource> volumes)
    {
        string file = Path.Combine(Application.dataPath, "InteriorTiles", tile + ".modifiers.json");
        if (!File.Exists(file)) throw new Exception("#874 S0 parity: " + file + " is missing (PrepareInteriorTiles.py writes it)");
        var modifiers = JsonUtility.FromJson<Modifiers>(File.ReadAllText(file));
        foreach (var entry in modifiers.markups ?? new ModifierMarkup[0])
        {
            var node = Node(root, entry.path, entry.name, "NavMeshModifier");
            if (entry.enabled && node.gameObject.activeInHierarchy && Baked(node.gameObject) && AffectsAgentZero(entry.agents))
                markups.Add(Markup(node, entry.overrideArea, entry.area, entry.ignoreFromBuild, entry.applyToChildren,
                    entry.overrideGenerateLinks, entry.generateLinks));
        }
        foreach (var entry in modifiers.volumes ?? new ModifierVolume[0])
        {
            var node = Node(root, entry.path, entry.name, "NavMeshModifierVolume");
            if (entry.enabled && node.gameObject.activeInHierarchy && Baked(node.gameObject) && AffectsAgentZero(entry.agents))
                volumes.Add(ModifierBox(node, new Vector3(entry.center[0], entry.center[1], entry.center[2]),
                    new Vector3(entry.size[0], entry.size[1], entry.size[2]), entry.area));
        }
    }

    // DunGen's LocalPropSet keeps PropCount of its candidates at generation and destroys the rest;
    // the extraction carries each set in <Tile>.propsets.json. The fixture's pick is fixed: the
    // first PropCount.Min candidates in authored order, or the first PropCount.Max when Min is 0
    // (so a set that may be empty still stands its props), and every other candidate is
    // deactivated. Sets are taken parents first; a set whose host is disabled or already inactive
    // does not run, as DunGen only processes the active ones. GlobalProp objects are kept: their
    // count is a dungeon-wide choice a single tile cannot make.
    [Serializable] private sealed class PropSets { public PropSet[] sets; public GlobalProp[] globals; }
    [Serializable] private sealed class PropSet { public string path; public string name; public bool enabled; public int min; public int max; public PropCandidate[] candidates; }
    [Serializable] private sealed class PropCandidate { public string path; public string name; }
    [Serializable] private sealed class GlobalProp { public string path; public string name; public int group; }

    private static void ApplyPropSets(GameObject root, string tile, StringBuilder boundary, Dictionary<Transform, string> propHosts)
    {
        string file = Path.Combine(Application.dataPath, "InteriorTiles", tile + ".propsets.json");
        if (!File.Exists(file)) throw new Exception("#874 S0 parity: " + file + " is missing (PrepareInteriorTiles.py writes it)");
        var parsed = JsonUtility.FromJson<PropSets>(File.ReadAllText(file));
        var sets = (parsed.sets ?? new PropSet[0]).OrderBy(s => string.IsNullOrEmpty(s.path) ? 0 : s.path.Split('/').Length).ToList();
        boundary.Append(" propSets=").Append(sets.Count).Append(" globalProps=").Append((parsed.globals ?? new GlobalProp[0]).Length).Append("(kept)");
        foreach (var set in sets)
        {
            var host = Node(root, set.path, set.name, "LocalPropSet");
            string hostPath = HierarchyPath(root.transform, host);
            boundary.Append(" pick[").Append(hostPath).Append("]=");
            if (!set.enabled || !host.gameObject.activeInHierarchy)
            { boundary.Append(!set.enabled ? "notRun(disabled)" : "notRun(inactive)"); continue; }
            // A weighted table may list one object more than once (a heavier weight); the pick is
            // over distinct objects in authored order, and a "nothing" entry is one choice of its own.
            var distinct = new List<Transform>();
            bool nothing = false;
            foreach (var candidate in set.candidates ?? new PropCandidate[0])
            {
                // A null table entry is DunGen's "nothing"; JsonUtility reads it as an empty entry.
                if (string.IsNullOrEmpty(candidate.name)) { if (!nothing) { nothing = true; distinct.Add(null); } continue; }
                var node = Node(root, candidate.path, candidate.name, "LocalPropSet candidate");
                if (!distinct.Contains(node)) distinct.Add(node);
            }
            int count = Mathf.Min(set.min > 0 ? set.min : Mathf.Max(set.max, 0), distinct.Count);
            var kept = distinct.Take(count).ToList();
            foreach (var node in distinct.Skip(count)) if (node != null) node.gameObject.SetActive(false);
            foreach (var node in kept) if (node != null) propHosts[node] = hostPath;
            // The survivors as they stand after the pick, read back from the hierarchy.
            var survivors = distinct.Where(n => n == null ? kept.Contains(null) : n.gameObject.activeSelf).Select(n => n == null ? "<nothing>" : n.name).ToList();
            boundary.Append(survivors.Count > 0 ? string.Join("|", survivors) : "<none>")
                .Append('(').Append(set.min).Append("..").Append(set.max).Append(" of ").Append(distinct.Count)
                .Append(distinct.Count != (set.candidates ?? new PropCandidate[0]).Length ? "/" + set.candidates.Length + " entries" : "").Append(')');
        }
    }

    private static string HierarchyPath(Transform root, Transform node)
    {
        var names = new List<string>();
        for (var t = node; t != null && t != root; t = t.parent) names.Add(t.name);
        names.Reverse();
        return names.Count > 0 ? string.Join("/", names) : root.name;
    }

    // The collider a log line's "blocked by <name>" means, named by its place in the tile: among the
    // tile's active colliders of that name, the one whose bounds lie nearest the point the line
    // gives. The kept prop-set candidate it belongs to, if any, is named with the set's host.
    private static readonly Regex BlockedBy = new Regex(@"blocked by (.+?)(?:, position=|,|$)");
    private static readonly Regex LinePoint = new Regex(@"(?:position=| at |start=)\((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)");

    private static string Blocker(GameObject root, Dictionary<Transform, string> propHosts, string line)
    {
        var named = BlockedBy.Match(line);
        if (!named.Success || root == null) return "";
        string name = named.Groups[1].Value;
        var point = LinePoint.Match(line);
        var colliders = root.GetComponentsInChildren<Collider>().Where(c => c.enabled && c.name == name).ToList();
        if (colliders.Count == 0) return " blocker=" + name + "(not in the tile)";
        Collider chosen = colliders[0];
        if (point.Success)
        {
            var at = new Vector3(float.Parse(point.Groups[1].Value, CultureInfo.InvariantCulture),
                float.Parse(point.Groups[2].Value, CultureInfo.InvariantCulture), float.Parse(point.Groups[3].Value, CultureInfo.InvariantCulture));
            chosen = colliders.OrderBy(c => c.bounds.SqrDistance(at)).First();
        }
        var note = new StringBuilder(" blocker=").Append(HierarchyPath(root.transform, chosen.transform));
        if (colliders.Count > 1) note.Append(" nearestOf=").Append(colliders.Count);
        for (var t = chosen.transform; t != null && t != root.transform; t = t.parent)
            if (propHosts.TryGetValue(t, out string host)) { note.Append(" propSet=").Append(host).Append(':').Append(t.name); break; }
        return note.ToString();
    }

    // The deterministic navmesh samples: a fixed 2 m grid over the tile, each point sampled within
    // 1 m. They are taken farthest-first from every earlier target (ties in grid order), so twenty
    // targets cover the tile instead of one corner of it; a point within 2 m of an earlier target
    // and a point with no complete path from the start are never taken.
    private static void AddSamples(List<Target> targets, Bounds bounds, Vector3 start)
    {
        var candidates = new List<Vector3>();
        for (float y = bounds.min.y; y <= bounds.max.y; y += GridStep)
            for (float z = bounds.min.z; z <= bounds.max.z; z += GridStep)
                for (float x = bounds.min.x; x <= bounds.max.x; x += GridStep)
                    if (NavMesh.SamplePosition(new Vector3(x, y, z), out NavMeshHit hit, GridSample, NavMesh.AllAreas)
                        && !candidates.Any(c => (c - hit.position).sqrMagnitude < .01f))
                        candidates.Add(hit.position);
        var taken = targets.Where(t => t.Skipped == null).Select(t => t.Position).ToList();
        var path = new NavMeshPath();
        while (targets.Count < TargetCount && candidates.Count > 0)
        {
            int best = -1; float bestDistance = -1f;
            for (int i = 0; i < candidates.Count; i++)
            {
                float nearest = taken.Count == 0 ? float.MaxValue : taken.Min(t => Vector3.Distance(t, candidates[i]));
                if (nearest > bestDistance) { bestDistance = nearest; best = i; }
            }
            if (bestDistance < TargetSpacing) break;
            Vector3 chosen = candidates[best];
            candidates.RemoveAt(best);
            if (!NavMesh.CalculatePath(start, chosen, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            taken.Add(chosen);
            targets.Add(new Target { Name = "sample:" + V(chosen), Position = chosen });
        }
    }

    // LargeForkTileB: the authored links onto and off TopOfElevator are live in the fixture. A link
    // end is an island end when it lies over TopOfElevator and, with every authored link
    // deactivated, has no complete path from the start; with the links active every island end
    // must have one. The targets it adds: link:<name>@end for each link whose end is an island end,
    // then island:beyond, the far end of each link whose start is an island end and whose end is
    // not (the GeneratorBox drop of round 3).
    private static string IslandProof(GameObject root, Vector3 start, List<Target> targets, out bool live)
    {
        live = false;
        var top = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "TopOfElevator");
        var renderer = top != null ? top.GetComponentInChildren<Renderer>() : null;
        if (renderer == null) return "missing TopOfElevator renderer";
        Bounds island = renderer.bounds;
        bool Over(Vector3 p) => p.x >= island.min.x - 1f && p.x <= island.max.x + 1f && p.z >= island.min.z - 1f && p.z <= island.max.z + 1f;
        Vector3? Sampled(Vector3 p) => NavMesh.SamplePosition(p, out NavMeshHit hit, 1f, NavMesh.AllAreas) ? hit.position : (Vector3?)null;
        var links = root.GetComponentsInChildren<OffMeshLink>().Where(l => l.startTransform != null && l.endTransform != null)
            .Select(l => (Link: l, Start: Sampled(l.startTransform.position), End: Sampled(l.endTransform.position))).ToList();
        var path = new NavMeshPath();
        string Status(Vector3? point) => point == null ? "offMesh"
            : NavMesh.CalculatePath(start, point.Value, NavMesh.AllAreas, path) ? path.status.ToString() : "Failed";
        foreach (var link in links) link.Link.activated = false;
        var off = links.Select(l => (Start: Status(l.Start), End: Status(l.End))).ToList();
        foreach (var link in links) link.Link.activated = true;
        var on = links.Select(l => (Start: Status(l.Start), End: Status(l.End))).ToList();
        const string Complete = nameof(NavMeshPathStatus.PathComplete);
        bool IslandEnd(Vector3? point, string offStatus) => point != null && Over(point.Value) && offStatus != Complete;
        var statuses = new List<string>();
        int islandEnds = 0; bool all = true;
        var onto = new List<Target>();
        var beyond = new List<(string Name, Vector3 Point)>();
        for (int i = 0; i < links.Count; i++)
        {
            bool startIsland = IslandEnd(links[i].Start, off[i].Start), endIsland = IslandEnd(links[i].End, off[i].End);
            if (startIsland) { islandEnds++; all &= on[i].Start == Complete; statuses.Add(links[i].Link.name + "@start" + V(links[i].Start.Value) + ":off=" + off[i].Start + ",on=" + on[i].Start); }
            if (endIsland) { islandEnds++; all &= on[i].End == Complete; statuses.Add(links[i].Link.name + "@end" + V(links[i].End.Value) + ":off=" + off[i].End + ",on=" + on[i].End); }
            if (endIsland) onto.Add(new Target { Name = "link:" + links[i].Link.name + "@end", Position = links[i].End.Value, Forced = true });
            // Links are bidirectional: a link with one island end whose other end lies below it is
            // a drop off the island, whichever end the author called its start.
            Vector3? islandPoint = startIsland != endIsland ? (startIsland ? links[i].Start : links[i].End) : null;
            Vector3? other = startIsland != endIsland ? (startIsland ? links[i].End : links[i].Start) : null;
            if (islandPoint != null && other != null && other.Value.y < islandPoint.Value.y)
                beyond.Add((links[i].Link.name, other.Value));
        }
        // island:beyond follows the first link end, so each forced leg starts away from its target:
        // walked back to back, the reference arrives at one link end inside the next one's radius.
        for (int i = 0; i < onto.Count; i++)
        {
            targets.Add(onto[i]);
            if (i == 0)
                foreach (var (name, point) in beyond)
                    targets.Add(new Target { Name = "island:beyond" + (beyond.Count > 1 ? ":" + name : ""), Position = point, Forced = true });
        }
        if (beyond.Count > 0) statuses.Add("beyond=" + string.Join("|", beyond.Select(b => b.Name + "@" + V(b.Point))));
        live = islandEnds >= 2 && all;
        return "TopOfElevator bounds=" + V(island.min) + ">" + V(island.max) + " islandEnds=" + islandEnds
            + (statuses.Count > 0 ? " " + string.Join(" ", statuses) : "") + (islandEnds < 2 ? " (fewer than two island link ends)" : "");
    }

    // HallwayCorner's two DunGen doorways (the Doorway components are dropped by the extraction; the
    // transforms stay) and the round-4 floor pipes at the inner corner.
    private static readonly string[] HallwayDoors = { "HallwayConnector", "HallwayConnector (4)" };
    private static readonly string[] HallwayPipes = { "Collider (7)", "Collider (8)" };
    private const float DoorInset = .75f, DoorSample = 1.5f;

    // door:<name> is the bake point within 1.5 m of the doorway stepped 0.75 m into the tile (a
    // DunGen doorway faces out of its tile, so inward is -forward). The header gets its transform.
    private static Target DoorTarget(GameObject root, string name, StringBuilder note)
    {
        var door = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        var target = new Target { Name = "door:" + name, Forced = true };
        if (door == null) { target.Skipped = "noDoorway"; note.Append(" door[").Append(name).Append("]=missing"); return target; }
        note.Append(" door[").Append(name).Append("]=").Append(V(door.position)).Append(" fwd=").Append(V(door.forward));
        Vector3 asked = door.position - door.forward * DoorInset;
        if (NavMesh.SamplePosition(asked, out NavMeshHit hit, DoorSample, NavMesh.AllAreas)) target.Position = hit.position;
        else target.Skipped = "noMesh(" + V(asked) + ")";
        return target;
    }

    // pipe:<name>@near is the bake point nearest the collider's bounds centre on the start side,
    // with a complete path from the start.
    private static Target PipeTarget(GameObject root, string name, Vector3 start)
    {
        var target = new Target { Name = "pipe:" + name + "@near", Forced = true };
        var collider = root.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.name == name);
        if (collider == null) { target.Skipped = "noCollider"; return target; }
        Vector3 centre = collider.bounds.center;
        Vector3 along = Vector3.ProjectOnPlane(centre - start, Vector3.up);
        along = along.sqrMagnitude > .0001f ? along.normalized : Vector3.forward;
        bool near = NavMesh.SamplePosition(centre, out NavMeshHit hit, 2f, NavMesh.AllAreas)
            && Vector3.Dot(hit.position - centre, along) <= 0f;
        if (!near) near = NavMesh.SamplePosition(centre - along, out hit, 2f, NavMesh.AllAreas);
        if (!near) { target.Skipped = "noMesh(" + V(centre) + ")"; return target; }
        target.Position = hit.position;
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(start, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            target.Skipped = "path" + path.status;
        return target;
    }

    // Whether the navmesh has surface inside a box obstacle's volume: the nearest bake point within
    // its half height plus 0.5 m (the bake's height error) of its centre, inside its local x/z
    // footprint. A landed carve reads "no"; surface on another floor does not count.
    private static bool MeshInside(NavMeshObstacle obstacle)
    {
        Vector3 centre = obstacle.transform.TransformPoint(obstacle.center);
        float reach = obstacle.size.y * obstacle.transform.lossyScale.y * .5f + .5f;
        if (!NavMesh.SamplePosition(centre, out NavMeshHit hit, reach, NavMesh.AllAreas)) return false;
        Vector3 local = obstacle.transform.InverseTransformPoint(hit.position) - obstacle.center;
        return Mathf.Abs(local.x) <= obstacle.size.x * .5f && Mathf.Abs(local.z) <= obstacle.size.z * .5f;
    }

    // corner:SW is the bake point within 1 m of the floor-level midpoint between the two pipes'
    // bounds centres (y = the floor the tile starts on). The header gets the point asked.
    private static Target CornerTarget(GameObject root, float floor, StringBuilder note)
    {
        var target = new Target { Name = "corner:SW", Forced = true };
        var pipes = HallwayPipes.Select(name => root.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.name == name)).ToList();
        if (pipes.Any(c => c == null)) { target.Skipped = "noCollider"; note.Append(" corner=missing"); return target; }
        Vector3 asked = (pipes[0].bounds.center + pipes[1].bounds.center) * .5f;
        asked.y = floor;
        note.Append(" corner[SW]=").Append(V(asked));
        if (NavMesh.SamplePosition(asked, out NavMeshHit hit, 1f, NavMesh.AllAreas)) { target.Position = hit.position; note.Append(" mesh=").Append(V(hit.position)); }
        else target.Skipped = "noMesh(" + V(asked) + ")";
        return target;
    }

    // ---- one tile at one frame rate ---------------------------------------------------------------

    private static async Task<(string Row, bool Ok)> RunRate(Production p, GameObject prefab, string tile, int fps,
        Vector3 start, List<Target> targets, List<GameObject> owned, Func<string, string> blocker,
        Dictionary<string, List<(string Entry, float At)>> sequences)
    {
        float dt = 1f / fps;
        Time.captureDeltaTime = dt;
        await NextFrame(); await NextFrame();
        if (Mathf.Abs(Time.deltaTime - dt) > 1e-5f)
            throw new Exception("a play-mode frame must be 1/" + fps + " s, saw deltaTime=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture));

        Actor soldier = Spawn(p, prefab, start, owned);
        var referenceObject = new GameObject("ParityReference");
        owned.Add(referenceObject);
        try
        {
            referenceObject.SetActive(false);
            referenceObject.transform.position = start;
            var reference = referenceObject.AddComponent<NavMeshAgent>();
            // Unity defaults, except the three pace values copied from the soldier's configured agent.
            reference.speed = soldier.Agent.speed;
            reference.acceleration = soldier.Agent.acceleration;
            reference.angularSpeed = soldier.Agent.angularSpeed;

            float arrivalFloor = (float)p.ArrivalFloor.GetValue(Invoke(p.Sample, soldier.Navigator, 0f));
            float radius = arrivalFloor + ArrivalMargin;
            Debug.Log("Parity/" + tile + "/" + fps + "fps setup: arrival=" + F(radius) + " (arrivalFloor " + F(arrivalFloor)
                + " + " + F(ArrivalMargin) + ") pace speed=" + F(reference.speed) + " acceleration=" + F(reference.acceleration)
                + " angularSpeed=" + F(reference.angularSpeed) + " soldierRadius=" + F(soldier.Agent.radius)
                + " issuer=" + p.Issuer + " deltaTime=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture));

            var fails = new List<string>();
            var skipped = new List<string>();
            int counted = 0; float maxRatio = 0f, maxStartDelta = 0f;
            // ---- the reference tour ----
            // The reference walks every leg first, on the tile's own navmesh: in vanilla nothing
            // carves it, and a soldier carve standing while it walked would change its route. Each
            // leg starts where the reference arrived on the previous one.
            var legs = new List<(Target Target, Vector3 Start, float ReferenceSeconds)>();
            soldier.Agent.enabled = false;
            Vector3 current = start;
            var path = new NavMeshPath();
            foreach (var target in targets)
            {
                if (target.Skipped != null) { skipped.Add("  skipped:" + target.Skipped + " target=" + target.Name); continue; }
                // A fill leg must carry real travel: the grid's own spacing past the arrival radius, or
                // the leg times one decision, not a mechanism.
                // Named targets are exempt; a named target inside the arrival radius is no leg at all.
                float fromStart = Vector3.Distance(current, target.Position);
                if (target.Forced ? fromStart <= radius : fromStart < TargetSpacing + radius)
                { skipped.Add("  skipped:" + (target.Forced ? "atStart(" : "nearStart(") + F(fromStart) + "m) target=" + target.Name); continue; }

                // ---- the reference leg ----
                referenceObject.transform.position = current;
                referenceObject.SetActive(true);
                reference.Warp(current);
                // No complete route from this leg's start: a fill sample was already filtered by it
                // from the tile start; a named one is skipped here, by the same rule.
                if (!NavMesh.CalculatePath(current, target.Position, reference.areaMask, path) || path.status != NavMeshPathStatus.PathComplete)
                {
                    referenceObject.SetActive(false);
                    string near = NavMesh.SamplePosition(current, out NavMeshHit onMesh, 2f, NavMesh.AllAreas)
                        ? V(onMesh.position) + "@" + F(Vector3.Distance(current, onMesh.position)) + "m" : "none";
                    skipped.Add("  skipped:" + (target.Forced ? "unrouted(" + path.status + ")" : "referencePath" + path.status) + " target=" + target.Name + " from=" + V(current) + " mesh=" + near);
                    continue;
                }
                reference.SetDestination(target.Position);
                float from = Time.time; float referenceSeconds = -1f;
                while (Time.time - from < ReferenceLimitSeconds)
                {
                    await NextFrame();
                    if (reference.pathPending) continue;
                    if (reference.pathStatus != NavMeshPathStatus.PathComplete) break;
                    // Arrival along the agent's own complete path, not through the radius around a
                    // point the path never reaches, and on the mesh: an agent mid-link is in the air,
                    // and the next leg would start from there.
                    if (reference.remainingDistance <= radius && !reference.isOnOffMeshLink) { referenceSeconds = Time.time - from; break; }
                }
                Vector3 arrived = referenceObject.transform.position;
                string referenceStatus = reference.pathStatus.ToString();
                referenceObject.SetActive(false);
                if (referenceSeconds < 0f)
                {
                    skipped.Add("  skipped:" + (referenceStatus != nameof(NavMeshPathStatus.PathComplete) ? "reference" + referenceStatus : "referenceTimeout")
                        + " target=" + target.Name);
                    continue;
                }
                legs.Add((target, current, referenceSeconds));
                current = arrived;
            }

            // ---- the soldier legs ----
            foreach (var (target, legStart, referenceSeconds) in legs)
            {
                // ---- 1. the attempt: the leg boundary is the production one ----
                // The duty board opens a new attempt (BlacksiteSquadPlanner.BeginDutyAttempt ->
                // Navigator.NoteDutyAttempt) and the member's first request, issued where it stands
                // (the previous leg's end), adopts it as a new route generation.
                soldier.Agent.enabled = true;
                Lines.Clear();
                BeginTrace(soldier);
                long genAtStart = (long)Invoke(p.RouteGeneration, soldier.Navigator);
                Invoke(p.NoteDutyAttempt, soldier.Navigator);
                Request(p, soldier, target.Position);
                long genFirstIssue = (long)Invoke(p.RouteGeneration, soldier.Navigator);

                // ---- 2. the placement: the reference's own start ----
                // The warp is the fixture's, not production's: it puts the member where the reference
                // began this leg. It resets the agent's path, so the issued-destination record the
                // first request left is forgotten with it (the reset NoteWorldChanged makes for the
                // same reason: it was measured from a place the member no longer stands in).
                Invoke(p.Warp, soldier.Navigator, legStart);
                Invoke(p.ForgetIssued, soldier.Navigator);

                // ---- 3. the guard: measured only from the reference's start, on the mesh ----
                Vector3 placed = soldier.Root.transform.position;
                float offMesh = NavMesh.SamplePosition(placed, out NavMeshHit placedHit, 2f, NavMesh.AllAreas)
                    ? Vector3.Distance(placed, placedHit.position) : float.PositiveInfinity;
                float startDelta = Vector3.ProjectOnPlane(placed - legStart, Vector3.up).magnitude;
                // The attempt request's own answer: an attempt it did not adopt (gen=<a>><a>) is
                // adopted by the measured request instead, and the row says which.
                var attempt = Lines.Select(l => AttemptAnswer.Match(l)).FirstOrDefault(m => m.Success);
                string legHead = "target=" + target.Name + " from=" + V(legStart) + " placed=" + V(placed) + " startDelta=" + F(startDelta)
                    + " gen=" + genAtStart + ">" + genFirstIssue
                    + " attempt=" + (attempt != null ? attempt.Groups[1].Value + "/" + attempt.Groups[2].Value : "none");
                Debug.Log("Parity/" + tile + "/" + fps + "fps leg " + legHead + " onMesh=" + F(offMesh));
                if (offMesh > StartOnMesh)
                {
                    traces.Remove(soldier.Ai);
                    skipped.Add("  skipped:startOffMesh(" + F(offMesh) + "m) " + legHead);
                    continue;
                }
                if (startDelta > StartDisplacement)
                {
                    traces.Remove(soldier.Ai);
                    skipped.Add("  skipped:startDisplaced(" + F(startDelta) + "m) " + legHead);
                    continue;
                }
                maxStartDelta = Mathf.Max(maxStartDelta, startDelta);

                // ---- 4. the measured leg ----
                Request(p, soldier, target.Position);
                float from = Time.time;
                float still = 0f, soldierSeconds = -1f;
                string ended = null;
                // The soldier's own stallOwner on every frame of the leg, the --stalls owners= tally.
                var owners = new Dictionary<string, int>();
                string token = null, pathToken = null;
                // The leg is watched past its deadline so the mechanism has time to show: until
                // arrival, a stationary spell over 4 s, or 1.25 x reference + 4 s.
                while (true)
                {
                    await NextFrame();
                    Invoke(p.LateTick, soldier.Navigator, dt);
                    Drive(p, soldier, target.Position);
                    float elapsed = Time.time - from;
                    float speed = (float)p.MeasuredSpeed.GetValue(soldier.Ai);
                    object sample = Invoke(p.Sample, soldier.Navigator, speed);
                    token = (string)Invoke(p.Describe, null, sample);
                    // The path= field of the same [UAT][Motion] sample.
                    pathToken = (string)Invoke(p.PathToken, null, p.SamplePath.GetValue(sample));
                    owners[token] = owners.TryGetValue(token, out int seen) ? seen + 1 : 1;
                    if (Vector3.Distance(soldier.Root.transform.position, target.Position) <= radius) { soldierSeconds = elapsed; break; }
                    still = speed < StillSpeed ? still + dt : 0f;
                    if (still > StillSeconds) { ended = "still"; break; }
                    if (elapsed > RatioLimit * referenceSeconds + StillSeconds) { ended = "timeout"; break; }
                }
                EndTrace(soldier, sequences, "member=0 leg=" + target.Name);
                counted++;
                if (soldierSeconds >= 0f && soldierSeconds > RatioLimit * referenceSeconds) ended = "late";
                if (ended == null)
                {
                    maxRatio = Mathf.Max(maxRatio, soldierSeconds / referenceSeconds);
                }
                else
                {
                    string ratio = soldierSeconds >= 0f ? F(soldierSeconds / referenceSeconds) : "DNF";
                    string mechanism = Mechanism(owners, pathToken, ratio, out string derivedFrom);
                    var sub = new StringBuilder("  target=" + target.Name + " mechanism=" + mechanism
                        + " soldier=" + (soldierSeconds >= 0f ? F(soldierSeconds) : "DNF") + " reference=" + F(referenceSeconds));
                    sub.Append("\n    ended=").Append(ended).Append(" at=").Append(V(soldier.Root.transform.position))
                        .Append(" owners=").Append(string.Join(",", owners.OrderByDescending(o => o.Value).Select(o => o.Key + ":" + o.Value)));
                    // The leg boundary: the route generation at the leg's start, after the attempt's
                    // first request, and at its end; where the member was placed against the
                    // reference's start.
                    sub.Append("\n    gen=").Append(genAtStart).Append('>').Append(genFirstIssue).Append('>')
                        .Append((long)Invoke(p.RouteGeneration, soldier.Navigator))
                        .Append(" startDelta=").Append(F(startDelta));
                    // Evidence, not verdict: the first refused motion request the soldier's own
                    // log carried on this leg, else its last motion-request answer.
                    string evidence = Lines.FirstOrDefault(Refusing)
                        ?? Lines.LastOrDefault(l => l.StartsWith("[UAT][MotionRequest]", StringComparison.Ordinal));
                    if (evidence != null) sub.Append("\n    evidence=").Append(Clip(evidence)).Append(blocker(evidence));
                    if (derivedFrom != null) sub.Append("\n    derivedFrom=").Append(Clip(derivedFrom)).Append(blocker(derivedFrom));
                    // Behind a bare noPath: every line the leg carried, so the reader sees why the
                    // soldier never moved.
                    if (mechanism == "noPath")
                        foreach (var line in Trace(mechanism == "noPath"))
                            sub.Append("\n    trace=").Append(Clip(line));
                    if (mechanism == "noPath") sub.Append("\n    path=").Append(pathToken ?? "none");
                    fails.Add(sub.ToString());
                }
            }
            string head = "Parity/" + tile + "/" + fps + "fps: ";
            var row = new StringBuilder(fails.Count == 0
                ? head + "PASS targets=" + counted + " maxRatio=" + F(maxRatio) + " maxStartDelta=" + F(maxStartDelta)
                : head + "FAIL " + fails.Count + " of " + counted + " maxStartDelta=" + F(maxStartDelta));
            foreach (var line in fails) row.Append('\n').Append(line);
            foreach (var line in skipped) row.Append('\n').Append(line);
            return (row.ToString(), fails.Count == 0);
        }
        finally
        {
            Lines.Clear();
            traces.Remove(soldier.Ai);
            owned.Remove(referenceObject);
            Object.DestroyImmediate(referenceObject);
            owned.Remove(soldier.Root);
            try { Object.DestroyImmediate(soldier.Root); } catch (Exception e) { Debug.Log("Parity soldier teardown: " + e.Message); }
        }
    }

    // ---- HallwayCorner: four soldiers at once (#874 S1) -------------------------------------------

    // One rate of the squad row: the member-legs it measured, its failing sub-lines, or the reason
    // it could not be measured.
    private sealed class SquadRate
    {
        internal string Unresolved;
        internal readonly List<string> Fails = new List<string>();
        internal int Counted;
        internal float MaxRatio;
        // #1293 R3 (A1(c)): this rate's decision sequence per member and leg.
        internal readonly Dictionary<string, List<(string Entry, float At)>> Sequences = new Dictionary<string, List<(string Entry, float At)>>();
    }

    // The member token a production log line carries ("member=<i>, ..." or ", member=<i>, ..."); a
    // line without one (a squad-level [UAT][Route] line) belongs to every member's view.
    private static readonly Regex MemberToken = new Regex(@"(?<![A-Za-z])member=(-?\d+)");

    private static bool OfMember(string line, int member)
    {
        var m = MemberToken.Match(line);
        return !m.Success || m.Groups[1].Value == member.ToString(CultureInfo.InvariantCulture);
    }

    // The round-4 shape: four raiders released together at the first doorway, walking to the far
    // doorway and back. One soldier alone walks the tile clean; this row asks whether four bunched
    // bodies, pushed sideways by each other's avoidance, meet the floor pipes at the inner bend.
    // Unlike the single-actor rows the actors of one kind walk together, the reference agents among
    // themselves and the soldiers among themselves, and nothing is placed between the legs.
    private static async Task<(string Row, bool Ok, string SequenceRow, bool SequenceOk)> RunSquad(Production p, GameObject prefab, string tile, Vector3 start,
        Target farDoor, Target nearDoor, List<GameObject> owned, Func<string, string> blocker)
    {
        string head = "Parity/" + tile + "/squad4";
        foreach (var door in new[] { farDoor, nearDoor })
            if (door.Skipped != null)
                return (head + ": UNRESOLVED " + door.Skipped + " target=" + door.Name, true,
                    head + "/decisionSequence: UNRESOLVED the squad row did not run", true);

        // Bunched at contact, on purpose: each slot is 0.5 m off the tile start in x and z, so
        // neighbouring bodies stand ~1 m apart, touching at the soldier agent's 0.45 m radius.
        const float SlotOffset = .5f;
        var offsets = new[]
        {
            new Vector3(-SlotOffset, 0f, -SlotOffset), new Vector3(SlotOffset, 0f, -SlotOffset),
            new Vector3(-SlotOffset, 0f, SlotOffset), new Vector3(SlotOffset, 0f, SlotOffset)
        };
        var slots = new Vector3[offsets.Length];
        for (int i = 0; i < offsets.Length; i++)
        {
            if (!NavMesh.SamplePosition(start + offsets[i], out NavMeshHit hit, 1f, NavMesh.AllAreas))
                return (head + ": UNRESOLVED noSlot(" + i + ")", true,
                    head + "/decisionSequence: UNRESOLVED the squad row did not run", true);
            slots[i] = hit.position;
        }

        var fails = new List<string>();
        var unresolved = new List<string>();
        var failsByRate = new Dictionary<int, int>();
        int counted = 0; float maxRatio = 0f;
        var sequences = new Dictionary<int, Dictionary<string, List<(string Entry, float At)>>>();
        foreach (int fps in Rates)
        {
            var rate = await RunSquadRate(p, prefab, tile, fps, slots, farDoor, nearDoor, owned, blocker);
            sequences[fps] = rate.Sequences;
            if (rate.Unresolved != null) { unresolved.Add(rate.Unresolved + " rate=" + fps + "fps"); continue; }
            counted += rate.Counted;
            maxRatio = Mathf.Max(maxRatio, rate.MaxRatio);
            if (rate.Fails.Count == 0) continue;
            failsByRate[fps] = rate.Fails.Count;
            fails.Add("  rate=" + fps + "fps");
            fails.AddRange(rate.Fails);
        }
        int failing = failsByRate.Values.Sum();
        var row = new StringBuilder(head + ": ");
        // worst= is the rate with the most failing member-legs, the lowest rate on a tie.
        if (failing > 0)
            row.Append("FAIL ").Append(failing).Append(" of ").Append(counted)
                .Append(" worst=").Append(failsByRate.OrderByDescending(r => r.Value).First().Key).Append("fps");
        else if (unresolved.Count > 0) row.Append("UNRESOLVED ").Append(unresolved[0]);
        else row.Append("PASS legs=2 members=").Append(slots.Length)
            .Append(" rates=").Append(string.Join("|", Rates.Select(r => r.ToString(CultureInfo.InvariantCulture))))
            .Append(" maxRatio=").Append(F(maxRatio));
        foreach (var line in fails) row.Append('\n').Append(line);
        foreach (var reason in unresolved) row.Append("\n  skipped:").Append(reason);
        var sequenceRow = DecisionSequenceRow(head + "/decisionSequence", sequences);
        return (row.ToString(), failing == 0, sequenceRow.Row, sequenceRow.Ok);
    }

    private static async Task<SquadRate> RunSquadRate(Production p, GameObject prefab, string tile, int fps, Vector3[] slots,
        Target farDoor, Target nearDoor, List<GameObject> owned, Func<string, string> blocker)
    {
        string head = "Parity/" + tile + "/squad4";
        float dt = 1f / fps;
        Time.captureDeltaTime = dt;
        await NextFrame(); await NextFrame();
        if (Mathf.Abs(Time.deltaTime - dt) > 1e-5f)
            throw new Exception("a play-mode frame must be 1/" + fps + " s, saw deltaTime=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture));

        var result = new SquadRate();
        int size = slots.Length;
        var legs = new[] { farDoor, nearDoor };
        var soldiers = new List<Actor>();
        var referenceObjects = new List<GameObject>();
        try
        {
            // Member 0 first: its configured agent gives the reference pace and the arrival radius,
            // then it stands with its agent off until the soldier tour.
            soldiers.Add(Spawn(p, prefab, slots[0], owned, 0, "ParitySoldier0"));
            var pace = soldiers[0].Agent;
            var references = new NavMeshAgent[size];
            for (int i = 0; i < size; i++)
            {
                var referenceObject = new GameObject("ParityReference" + i);
                owned.Add(referenceObject);
                referenceObjects.Add(referenceObject);
                referenceObject.SetActive(false);
                referenceObject.transform.position = slots[i];
                var reference = referenceObject.AddComponent<NavMeshAgent>();
                // Unity defaults, except the three pace values copied from the soldier's configured agent.
                reference.speed = pace.speed;
                reference.acceleration = pace.acceleration;
                reference.angularSpeed = pace.angularSpeed;
                references[i] = reference;
            }
            float arrivalFloor = (float)p.ArrivalFloor.GetValue(Invoke(p.Sample, soldiers[0].Navigator, 0f));
            float radius = arrivalFloor + ArrivalMargin;
            soldiers[0].Agent.enabled = false;
            Debug.Log(head + " setup: fps=" + fps + " arrival=" + F(radius) + " (arrivalFloor " + F(arrivalFloor)
                + " + " + F(ArrivalMargin) + ") slots=" + string.Join("|", slots.Select(s => V(s)))
                + " pace speed=" + F(pace.speed) + " acceleration=" + F(pace.acceleration)
                + " angularSpeed=" + F(pace.angularSpeed) + " soldierRadius=" + F(pace.radius)
                + " issuer=" + p.Issuer
                + " deltaTime=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture));

            // ---- the reference tour: four vanilla agents released together ----
            // All four are active at once, so Unity's avoidance acts among them. A leg's reference
            // time is its slowest agent's arrival, each by RunRate's rule; leg 2 starts where each
            // agent stands.
            for (int i = 0; i < size; i++)
            {
                referenceObjects[i].transform.position = slots[i];
                referenceObjects[i].SetActive(true);
                references[i].Warp(slots[i]);
            }
            var referenceSeconds = new float[legs.Length][];
            for (int leg = 0; leg < legs.Length; leg++)
            {
                var seconds = Enumerable.Repeat(-1f, size).ToArray();
                foreach (var reference in references) reference.SetDestination(legs[leg].Position);
                float from = Time.time;
                while (seconds.Any(s => s < 0f))
                {
                    await NextFrame();
                    float elapsed = Time.time - from;
                    for (int i = 0; i < size; i++)
                    {
                        var reference = references[i];
                        if (seconds[i] >= 0f || reference.pathPending) continue;
                        if (reference.pathStatus != NavMeshPathStatus.PathComplete)
                        {
                            result.Unresolved = "referencePath" + reference.pathStatus + " member=" + i + " leg=" + legs[leg].Name;
                            return result;
                        }
                        if (reference.remainingDistance <= radius && !reference.isOnOffMeshLink) seconds[i] = elapsed;
                    }
                    int waiting = Array.FindIndex(seconds, s => s < 0f);
                    if (waiting >= 0 && elapsed >= ReferenceLimitSeconds)
                    {
                        result.Unresolved = "referenceTimeout member=" + waiting + " leg=" + legs[leg].Name;
                        return result;
                    }
                }
                referenceSeconds[leg] = seconds;
            }
            foreach (var referenceObject in referenceObjects) referenceObject.SetActive(false);

            // ---- the soldier tour: four production soldiers released together ----
            for (int i = 1; i < size; i++) soldiers.Add(Spawn(p, prefab, slots[i], owned, i, "ParitySoldier" + i));
            soldiers[0].Agent.enabled = true;
            for (int i = 0; i < size; i++)
            {
                Invoke(p.Warp, soldiers[i].Navigator, slots[i]);
                Invoke(p.ForgetIssued, soldiers[i].Navigator);
            }
            for (int leg = 0; leg < legs.Length; leg++)
            {
                Target target = legs[leg];
                Vector3 goal = target.Position;
                float squadReference = referenceSeconds[leg].Max();
                // All four get the leg's attempt and goal in one frame, in member order. A member that
                // did not arrive on leg 1 is re-goaled from where it stands.
                Lines.Clear();
                foreach (var soldier in soldiers) BeginTrace(soldier);
                foreach (var soldier in soldiers)
                {
                    Invoke(p.NoteDutyAttempt, soldier.Navigator);
                    Request(p, soldier, goal);
                }
                float from = Time.time;
                var seconds = Enumerable.Repeat(-1f, size).ToArray();
                var ended = new string[size];
                var endedAt = new Vector3[size];
                var still = new float[size];
                var owners = Enumerable.Range(0, size).Select(_ => new Dictionary<string, int>()).ToArray();
                var pathTokens = new string[size];
                while (true)
                {
                    await NextFrame();
                    float elapsed = Time.time - from;
                    for (int i = 0; i < size; i++)
                    {
                        var soldier = soldiers[i];
                        Invoke(p.LateTick, soldier.Navigator, dt);
                        // An arrived member stands as a body the others avoid and asks nothing more.
                        if (seconds[i] >= 0f) continue;
                        Drive(p, soldier, goal);
                        // A member whose leg ended still keeps driving at its goal, as the live one
                        // did; its tally is closed.
                        if (ended[i] != null) continue;
                        float speed = (float)p.MeasuredSpeed.GetValue(soldier.Ai);
                        object sample = Invoke(p.Sample, soldier.Navigator, speed);
                        string token = (string)Invoke(p.Describe, null, sample);
                        pathTokens[i] = (string)Invoke(p.PathToken, null, p.SamplePath.GetValue(sample));
                        owners[i][token] = owners[i].TryGetValue(token, out int seen) ? seen + 1 : 1;
                        Vector3 at = soldier.Root.transform.position;
                        if (Vector3.Distance(at, goal) <= radius) { seconds[i] = elapsed; endedAt[i] = at; continue; }
                        still[i] = speed < StillSpeed ? still[i] + dt : 0f;
                        if (still[i] > StillSeconds) { ended[i] = "still"; endedAt[i] = at; }
                    }
                    bool open = false;
                    for (int i = 0; i < size; i++) open |= seconds[i] < 0f && ended[i] == null;
                    if (!open) break;
                    if (elapsed > RatioLimit * squadReference + StillSeconds)
                    {
                        for (int i = 0; i < size; i++)
                            if (seconds[i] < 0f && ended[i] == null) { ended[i] = "timeout"; endedAt[i] = soldiers[i].Root.transform.position; }
                        break;
                    }
                }
                for (int i = 0; i < size; i++) EndTrace(soldiers[i], result.Sequences, "member=" + i + " leg=" + target.Name);
                Debug.Log(head + " leg fps=" + fps + " target=" + target.Name + " squadReference=" + F(squadReference)
                    + " references=" + string.Join("|", referenceSeconds[leg].Select(s => F(s)))
                    + " soldiers=" + string.Join("|", seconds.Select(s => s >= 0f ? F(s) : "DNF")));

                // ---- the verdict, per member-leg, against the squad's slowest reference ----
                // Lines is one list for all four; each failing member's mechanism, evidence and
                // trace are read from its own lines (and the lines no member token claims).
                var legLines = Lines.ToList();
                for (int i = 0; i < size; i++)
                {
                    result.Counted++;
                    string end = ended[i] ?? (seconds[i] > RatioLimit * squadReference ? "late" : null);
                    if (end == null) { result.MaxRatio = Mathf.Max(result.MaxRatio, seconds[i] / squadReference); continue; }
                    int member = i;
                    string ratio = seconds[i] >= 0f ? F(seconds[i] / squadReference) : "DNF";
                    var sub = new StringBuilder();
                    Lines.Clear();
                    Lines.AddRange(legLines.Where(l => OfMember(l, member)));
                    try
                    {
                        string mechanism = Mechanism(owners[i], pathTokens[i], ratio, out string derivedFrom);
                        sub.Append("  member=").Append(i).Append(" target=").Append(target.Name).Append(" mechanism=").Append(mechanism)
                            .Append(" soldier=").Append(seconds[i] >= 0f ? F(seconds[i]) : "DNF").Append(" reference=").Append(F(squadReference))
                            .Append(" (own reference ").Append(F(referenceSeconds[leg][i])).Append(')');
                        sub.Append("\n    ended=").Append(end).Append(" at=").Append(V(endedAt[i]))
                            .Append(" owners=").Append(string.Join(",", owners[i].OrderByDescending(o => o.Value).Select(o => o.Key + ":" + o.Value)));
                        string evidence = Lines.FirstOrDefault(Refusing)
                            ?? Lines.LastOrDefault(l => l.StartsWith("[UAT][MotionRequest]", StringComparison.Ordinal));
                        if (evidence != null) sub.Append("\n    evidence=").Append(Clip(evidence)).Append(blocker(evidence));
                        if (derivedFrom != null) sub.Append("\n    derivedFrom=").Append(Clip(derivedFrom)).Append(blocker(derivedFrom));
                        if (mechanism == "noPath")
                            foreach (var line in Trace(mechanism == "noPath"))
                                sub.Append("\n    trace=").Append(Clip(line));
                        if (mechanism == "noPath") sub.Append("\n    path=").Append(pathTokens[i] ?? "none");
                    }
                    finally
                    {
                        Lines.Clear();
                        Lines.AddRange(legLines);
                    }
                    result.Fails.Add(sub.ToString());
                }
            }
            return result;
        }
        finally
        {
            Lines.Clear();
            foreach (var referenceObject in referenceObjects)
            {
                owned.Remove(referenceObject);
                Object.DestroyImmediate(referenceObject);
            }
            foreach (var soldier in soldiers)
            {
                traces.Remove(soldier.Ai);
                owned.Remove(soldier.Root);
                try { Object.DestroyImmediate(soldier.Root); } catch (Exception e) { Debug.Log("Parity soldier teardown: " + e.Message); }
            }
        }
    }

    // A refusal by the soldier's own contract: a motion request answered Blocked or Unreachable
    // (BlacksiteMotionOutcome).
    private static bool Refusing(string line)
        => line.StartsWith("[UAT][MotionRequest]", StringComparison.Ordinal)
           && (line.Contains("outcome=Blocked") || line.Contains("outcome=Unreachable"));

    private const int TraceLines = 12, FullTraceLines = 40;

    // Each distinct line of the leg once, in order of first appearance, with its count when it
    // repeated: the motion-request, route and jump lines, or every line when all is set.
    private static IEnumerable<string> Trace(bool all)
        => Lines.Where(l => all || l.StartsWith("[UAT][MotionRequest]", StringComparison.Ordinal)
                            || l.StartsWith("[UAT][Route]", StringComparison.Ordinal) || l.StartsWith("[UAT][Jump]", StringComparison.Ordinal))
            .GroupBy(l => l).Take(all ? FullTraceLines : TraceLines)
            .Select(g => g.Count() > 1 ? g.Key + " x" + g.Count() : g.Key);

    private static string Clip(string line) => line.Length > 400 ? line.Substring(0, 400) : line;

    private static readonly Regex AttemptAnswer = new Regex(@"^\[UAT\]\[MotionRequest\] .*?result=([^,]+), reason=([^,]+)");

    // Cause over symptom, over the whole leg. In order, from every stallOwner token the leg carried
    // (the seven owners: moving, arrived, dwell:<s>, crossing, seated, combat, stalled) and every
    // line it logged:
    //   1. noPath - a request answered Blocked or Unreachable, or (the soldier never arriving) the
    //      [UAT][Motion] path= of its last sample is Invalid or none;
    //   2. the leg's most frequent other token (not moving or stalled);
    //   3. slow:<soldier/reference>.
    private static string Mechanism(Dictionary<string, int> owners, string pathToken, string ratio, out string derivedFrom)
    {
        string Owned(string owner) => "stallOwner " + owner + " x" + owners[owner];
        bool IsLine(string line, string tag) => line.StartsWith("[UAT][" + tag + "]", StringComparison.Ordinal);

        string refused = Lines.FirstOrDefault(l => IsLine(l, "MotionRequest") && (l.Contains("outcome=Blocked") || l.Contains("outcome=Unreachable")));
        if (refused != null || (ratio == "DNF" && (pathToken == "Invalid" || pathToken == "none")))
        {
            derivedFrom = refused ?? "[UAT][Motion] path=" + pathToken;
            return "noPath";
        }

        string other = owners.Where(o => o.Key != "moving" && o.Key != "stalled").OrderByDescending(o => o.Value).Select(o => o.Key).FirstOrDefault();
        if (other != null) { derivedFrom = Owned(other); return other; }
        derivedFrom = null;
        return "slow:" + ratio;
    }

    // The production soldier, prepared as ContractAssetLoader.PrepareBlacksitePrefab prepares it and
    // bound as EnsureRuntimeComponents binds it; LifecycleChecks.Build is the pattern.
    private static Actor Spawn(Production p, GameObject prefab, Vector3 at, List<GameObject> owned, int memberIndex = 0, string name = "ParitySoldier")
    {
        var actor = new Actor { Root = Object.Instantiate(prefab, at, Quaternion.identity) };
        owned.Add(actor.Root);
        actor.Root.name = name;
        foreach (var behaviour in actor.Root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null) behaviour.enabled = false;
        actor.Root.layer = 19; // ContractAssetLoader: ResolveLayer("Enemies", 19)
        if (actor.Root.GetComponent<Unity.Netcode.NetworkObject>() == null) actor.Root.AddComponent<Unity.Netcode.NetworkObject>();
        actor.Ai = (EnemyAI)actor.Root.AddComponent(p.Soldier);
        actor.Ai.enabled = false; // driven by hand below, never by the player loop

        var spawn = Activator.CreateInstance(p.State);
        AccessTools.Field(p.State, "IsConfigured").SetValue(spawn, true);
        AccessTools.Field(p.State, "Equipment").SetValue(spawn, (byte)1);
        AccessTools.Field(p.State, "Health").SetValue(spawn, 4);
        AccessTools.Field(p.State, "MemberIndex").SetValue(spawn, memberIndex);
        Set(Get(actor.Ai, "_spawnState"), "m_InternalValue", spawn);
        Set(actor.Ai, "_initialized", true);

        var bindArgs = new object[] { actor.Root, null, null };
        if (!(bool)Invoke(p.TryBind, null, bindArgs)) throw new Exception("authored rig contract: " + bindArgs[2]);
        var authored = (CapsuleCollider)AccessTools.Property(p.Rig, "HitCapsule").GetValue(bindArgs[1]);
        if (authored != null && authored.GetComponent<EnemyAICollisionDetect>() == null)
            authored.gameObject.AddComponent<FixtureCollision>();
        Invoke(p.HitDetection, null, actor.Ai, bindArgs[1]);
        Invoke(p.BodyCollision, null, actor.Ai);

        var agent = actor.Root.GetComponent<NavMeshAgent>();
        if (agent == null) agent = actor.Root.AddComponent<NavMeshAgent>();
        agent.enabled = false;
        agent.speed = 3.6f; agent.angularSpeed = 540f; agent.acceleration = 18f; agent.stoppingDistance = 7.5f;
        agent.radius = .45f; agent.height = 2.65f; agent.autoBraking = true; agent.updateRotation = true;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        actor.Ai.agent = agent;
        actor.Agent = agent;
        actor.Root.transform.position = at;
        agent.enabled = true;
        if (!agent.Warp(at) || !agent.isOnNavMesh) throw new Exception("the soldier agent does not bind to the bake at " + V(at));

        actor.Navigator = p.NavigatorProperty.GetValue(actor.Ai);
        Invoke(p.Bind, actor.Navigator, agent);
        Invoke(p.Configure, actor.Navigator);
        Invoke(p.Interactions, actor.Navigator);
        Invoke(p.Combat, actor.Ai);
        actor.Ai.isOutside = false;
        return actor;
    }

    // The decision's one request. It answers any decision request pending for the member, and
    // records the answer in the member's decision trace when one is open.
    private static void Request(Production p, Actor soldier, Vector3 goal)
    {
        if (traces.TryGetValue(soldier.Ai, out var trace))
        {
            trace.Entries.Add(((trace.Pending.Count == 0 ? "fixture" : string.Join("+", trace.Pending)) + " goal=" + V(goal), Time.time - trace.From));
            trace.Pending.Clear();
        }
        decisionRequested.Remove(soldier.Ai);
        deciding = soldier.Ai;
        try { Invoke(p.Request, soldier.Navigator, goal, true, null, p.Issuer); }
        finally { deciding = null; }
    }

    // #1293 R3 (A1(c)) PARITY_DECISION_SEQUENCE: every member-leg's ANSWERED decision sequence is the
    // same at each rate. Each rate is compared with the lowest rate that ran the leg. The unanswered
    // tail is printed per rate and never compared, because it is whatever was pending at the fixture's
    // own frame-quantized leg end (its 3D arrival radius, not production's horizontal arrival), so
    // which side of that cut a position-sampled event lands on depends on the rate. A leg a rate
    // skipped (its reference or start guard) is named, not compared. Every sequence is printed, so a
    // cause a clock produces (a monitor's Outcome) shows up rather than being filtered.
    private const string Unanswered = "unanswered ";
    private static (string Row, bool Ok) DecisionSequenceRow(string head,
        Dictionary<int, Dictionary<string, List<(string Entry, float At)>>> byRate)
    {
        var rates = byRate.Keys.OrderBy(r => r).ToList();
        var keys = byRate.Values.SelectMany(s => s.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        var diverged = new List<string>();
        var uncompared = new List<string>();
        var tails = new List<string>();
        int compared = 0, decisions = 0;
        List<(string Entry, float At)> Answered(List<(string Entry, float At)> sequence)
            => sequence.Where(e => !e.Entry.StartsWith(Unanswered, StringComparison.Ordinal)).ToList();
        foreach (string key in keys)
        {
            var present = rates.Where(r => byRate[r].ContainsKey(key)).ToList();
            foreach (int r in present)
                Debug.Log(head + " " + key + " " + r + "fps: " + string.Join(" > ", byRate[r][key].Select(e => e.Entry + " @" + F(e.At) + "s")));
            if (present.Any(r => byRate[r][key].Any(e => e.Entry.StartsWith(Unanswered, StringComparison.Ordinal))))
                tails.Add("  unanswered (not compared): " + key + ": " + string.Join(" | ", present.Select(r =>
                {
                    var tail = byRate[r][key].Where(e => e.Entry.StartsWith(Unanswered, StringComparison.Ordinal)).ToList();
                    return r + "fps=" + (tail.Count == 0 ? "none" : tail[0].Entry.Substring(Unanswered.Length) + " @" + F(tail[0].At) + "s");
                })));
            if (present.Count < rates.Count)
                uncompared.Add("  uncompared: " + key + " ran at " + string.Join("|", present) + "fps of " + string.Join("|", rates) + "fps");
            if (present.Count < 2) continue;
            compared++;
            var baseline = Answered(byRate[present[0]][key]);
            decisions += baseline.Count;
            for (int k = 1; k < present.Count; k++)
            {
                var other = Answered(byRate[present[k]][key]);
                int at = 0;
                while (at < baseline.Count && at < other.Count && baseline[at].Entry == other[at].Entry) at++;
                if (at == baseline.Count && at == other.Count) continue;
                diverged.Add("  " + key + ": " + present[0] + "fps and " + present[k] + "fps first differ at decision " + at + ": "
                    + SequenceEntry(baseline, at) + " | " + SequenceEntry(other, at));
            }
        }
        string rateList = string.Join("|", rates);
        var row = new StringBuilder(head + ": " + (diverged.Count > 0
            ? "FAIL " + diverged.Count + " divergence(s) over " + compared + " member-legs, rates=" + rateList
            : compared == 0 ? "UNRESOLVED no member-leg ran at two rates, rates=" + rateList
            : "PASS member-legs=" + compared + " answered decisions=" + decisions + " rates=" + rateList));
        foreach (var line in diverged) row.Append('\n').Append(line);
        foreach (var line in uncompared) row.Append('\n').Append(line);
        foreach (var line in tails) row.Append('\n').Append(line);
        return (row.ToString(), diverged.Count == 0);
    }

    private static string SequenceEntry(List<(string Entry, float At)> sequence, int index)
        => index < sequence.Count ? sequence[index].Entry + " @" + F(sequence[index].At) + "s" : "<end>";

    // BlacksiteSoldierAI.Update's motor ladder, in its order, then the decision's one request on
    // a frame production requested a decision for the member.
    private static void Drive(Production p, Actor soldier, Vector3 goal)
    {
        Invoke(p.Measure, soldier.Ai);
        Invoke(p.Maintenance, soldier.Navigator);
        if ((bool)Invoke(p.Ladder, soldier.Navigator)) return;
        if ((bool)Invoke(p.Jump, soldier.Navigator)) return;
        Invoke(p.Speed, soldier.Navigator);
        if (decisionRequested.Contains(soldier.Ai)) Request(p, soldier, goal);
    }
}
