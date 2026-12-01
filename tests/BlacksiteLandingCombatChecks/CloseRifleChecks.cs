using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using static BlacksiteMovingRifleChecks;

// #1788 W2-S1: six seconds of close pressure on the real rifleman, not a mocked readiness gate.
// Live member 5 is RearGuard; member 3 is the standing Rifleman control. Neither pose is forced.
// Boundaries match MovingRifle: unspawned host/network writes, vanilla singleton lifecycle,
// optional weapon-plugin attachment, squad fan-out and the target's damage receipt. The real
// controller, perception, brain, navigator, animation events, aim solver and shot gates all run.
// Per role and rate (30/60/120 fps) the target closes 3 -> 1.8 m over 1 s and holds. Pass: Firing and
// a released round each within 2.0 s of acquisition, at least one round released at <= 2.0 m root to
// root resolving Enemy, and the (100000 HP) target alive throughout. Each round's impact kind is logged.
// #1788 W3-S1: three more rows (TOO_CLOSE_FIRE, Rifleman, 30/60/120 fps) put a Masked, leased to the soldier through the
// production pursuit ledger, at a fixed world point 2.8 m ahead and require an Enemy round while he backs away under a TooClose step.
public static class BlacksiteCloseRifleChecks
{
    private const float Base = 1300f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly int[] Rates = { 30, 60, 120 };
    private static readonly List<string> Trace = new List<string>();
    private static object world;
    private static int rounds;
    // One entry per PresentAuthoritativeShot; the frame loop fills the time, distance and bore angle.
    private static readonly List<RoundSample> RoundLog = new List<RoundSample>();
    private static bool repositionRequested;
    // #1788 W3-S1: set only while a TooClose row runs; ShotPresented calls it inside the PresentAuthoritativeShot postfix.
    private static Func<TooCloseShot> tooCloseSample;
    private static readonly List<TooCloseShot> TooCloseShots = new List<TooCloseShot>();

    [Serializable]
    private sealed class AngleSample
    {
        public float t, bodyAngle, rifleAngle, muzzleRootAngle, muzzleAimDistance, poseWeight, boreRifleAngle, boreAimDistance;
        public string state, layers, velocityDirection;
        public Vector3 localVelocity, aimFromMuzzle, aimFromBore, rootForward, muzzleForward;
        public bool crouched, aiming;
    }

    [Serializable]
    private sealed class RoundSample
    {
        public float t = -1f, distance = -1f, boreRifleAngle, boreAimDistance;
        public string impact;
        public Vector3 tracerOrigin, endPoint;
    }

    [Serializable]
    private sealed class RateResult
    {
        public int memberIndex, fps, rounds, closeRounds, frames, highAngleFrames, targetHpEnd;
        public float acquired = -1f, firstFiring = -1f, firstRound = -1f, firstRoundDistance = -1f, firstCloseRound = -1f,
            targetDeadAt = -1f, maxRifleAngle, maxBoreRifleAngle, maxBoreRifleAngleEngaged;
        public bool passed;
        public string role, failure, impacts, reasons, states, csv;
        public AngleSample[] highAngleSamples;
        public AngleSample atCloseRange;
        public RoundSample[] roundLog;
    }

    [Serializable]
    private sealed class Summary
    {
        public string companyAssembly, companySha256, coreAssembly, coreSha256;
        public string weaponBundle, weaponSha256, muzzleLandmark, boreReference;
        public RateResult[] rates;
        public TooCloseResult[] tooClose;
    }

    // #1788 W3-S1: everything the TooClose verdict reads, taken inside the PresentAuthoritativeShot postfix.
    [Serializable]
    private sealed class TooCloseShot
    {
        public float t = -1f, sinceAcquisition = -1f, distance, planarSpeed, localVz, agentSpeed;
        public bool active;
        public string impact, reason, state;
    }

    [Serializable]
    private sealed class TooCloseResult
    {
        public int memberIndex, fps, frames, tooCloseCommits;
        public float acquired = -1f, commitAt = -1f, stepEndAt = -1f, firstMovingRound = -1f, firstMovingSpeed, firstMovingVz,
            firstMovingDistance, fixtureDrift, engageableLostAt = -1f, notEngageableAt = -1f, immediateAttackerAt = -1f;
        public bool passed, fixtureFault;
        public string role, failure = "", impacts, reasons, csv, fixture;
        public TooCloseShot[] shots = new TooCloseShot[0];
    }

    // The per-row objects the shared build hands back; fields are filled by Build, read by the frame loops.
    private sealed class Rig
    {
        public EnemyAI soldier, target;
        public object combat, navigator, acquisition, aimPose;
        public Animator animator;
        public GameObject model, targetRoot;
        public Transform muzzle;
        public HostFrames frames;
        public Dictionary<int, string> names;
        public MethodInfo aimReadiness, getAimPoint;
        public Vector3 forward;
    }

    // RLE preserves the times and durations of brief animation/readiness states, not only their set.
    private sealed class Runs
    {
        private readonly List<string> runs = new List<string>();
        private string last;
        private float first, end;
        private int count;
        public void Add(string value, float t)
        {
            if (last != value) { Flush(); last = value; first = t; count = 0; }
            end = t; count++;
        }
        private void Flush()
        {
            if (count != 0) runs.Add(last + "[" + F(first) + ".." + F(end) + "]x" + count);
        }
        public override string ToString() { Flush(); count = 0; return string.Join(" -> ", runs); }
    }

    private static string F(float value) => value.ToString("0.000", Inv);
    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    private static string V(Vector3 value) => F(value.x) + "," + F(value.y) + "," + F(value.z);
    private static string At(float value) => value < 0f ? "never" : F(value);
    private static string Hash(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var input = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = world; __result = world != null; return false; }
    private static bool EnemyHit(EnemyAI __instance, int __0)
    { __instance.enemyHP -= __0; return false; }
    // #1788 W3-S1: the TooClose rows' leased Masked is skipped exactly like the dog: its vanilla lifecycle, not the component.
    private static bool TargetLifecycle(EnemyAI __instance) => !(__instance is FixtureDog || __instance is FixtureMasked);
    private static bool Capture(string area, string message)
    {
        Trace.Add("[Info   :MoonContracts] [MoonContracts.Blacksite][UAT][" + area + "] t=" + F(Time.time) + " " + message);
        return false;
    }
    private static void ShotPresented(object[] __args)
    {
        rounds++;
        RoundLog.Add(new RoundSample { tracerOrigin = (Vector3)__args[0], endPoint = (Vector3)__args[1], impact = __args[4].ToString() });
        // #1788 W3-S1: sampled here, at the authoritative round, not on the frame after it.
        if (tooCloseSample == null) return;
        var sampled = tooCloseSample();
        sampled.impact = __args[4].ToString();
        TooCloseShots.Add(sampled);
    }
    private static void RepositionCommitted() { repositionRequested = true; }

    // BetterArmory/Weapons/WeaponLandmarks.cs, WeaponLandmarkCatalog.MX16A4, lines 356-363
    // (read from Y4NGZUpgrades/675-W8-B-balance-defaults): the API's authored prefab-root bore.
    // Only the optional bridge's data lookup is substituted; production ReseatMuzzle does the math.
    private static bool MuzzleLandmark(ref Vector3 localPosition, ref Vector3 localForward, ref bool __result)
    {
        localPosition = new Vector3(0f, 0f, .5963f);
        localForward = Vector3.forward;
        __result = true;
        return false;
    }

    private static string VelocityDirection(Vector3 local)
    {
        if (Planar(local) < .01f) return "stationary";
        string longitudinal = local.z < -.01f ? "backward" : local.z > .01f ? "forward" : "";
        string lateral = local.x < -.01f ? "left" : local.x > .01f ? "right" : "";
        return longitudinal + (longitudinal != "" && lateral != "" ? "+" : "") + lateral;
    }

    private static string StateName(int hash, Dictionary<int, string> names)
        => hash == 0 ? "none" : names.TryGetValue(hash, out string name) ? name : "hash:" + hash;
    private static string Layers(Animator animator)
    {
        var text = new StringBuilder();
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            if (layer != 0) text.Append(';');
            text.Append(animator.GetLayerName(layer)).Append('=').Append(F(animator.GetLayerWeight(layer)));
        }
        return text.ToString();
    }
    private static float Weight(Animator animator, string name)
    { int index = animator.GetLayerIndex(name); return index < 0 ? -1f : animator.GetLayerWeight(index); }

    // The same ordering as MovingRifle and the living-host statements in BlacksiteSoldierAI.Update.
    // Perception is the director's actual pass, on its own production VisualTickSeconds clock.
    private sealed class HostFrames
    {
        private readonly EnemyAI soldier;
        private readonly object combat, navigator, brain, expired;
        private readonly MethodInfo measure, animation, presentation, maintenance, ladder, jump, perceive,
            expire, changeCount, requestDecision, ensureCombat, rotation, ownsFacing, tick, disabled,
            poseFlags, facing, brainFrame;
        private readonly object worldCause;
        private readonly float visualTick;
        private float nextPerception;
        private int perceivedChanges;

        public HostFrames(Assembly assembly, EnemyAI soldier)
        {
            this.soldier = soldier;
            combat = Get(soldier, "_combatController"); navigator = Prop(soldier, "Navigator"); brain = Prop(soldier, "Brain");
            MethodInfo M(object owner, string name, params Type[] types)
                => types.Length == 0 ? AccessTools.Method(owner.GetType(), name) : AccessTools.Method(owner.GetType(), name, types);
            measure = M(soldier, "MeasureActualMovement"); animation = M(soldier, "UpdateAnimation");
            presentation = M(soldier, "UpdateEquipmentPresentation"); maintenance = M(navigator, "TickMaintenance");
            ladder = M(navigator, "TickWorldLadder"); jump = M(navigator, "TickJump");
            perceive = M(soldier, "PerceiveServer"); expire = M(world, "Expire");
            changeCount = AccessTools.PropertyGetter(world.GetType(), "ChangeCount");
            var causeType = assembly.GetType(Ns + "BlacksiteDecisionCause", true);
            requestDecision = M(soldier, "RequestDecision", causeType); worldCause = Enum.Parse(causeType, "World");
            expired = Activator.CreateInstance(typeof(List<>).MakeGenericType(assembly.GetType(Ns + "BlacksiteWorldRow", true)));
            visualTick = Convert.ToSingle(AccessTools.Field(assembly.GetType(Ns + "BlacksiteSightPolicy", true), "VisualTickSeconds").GetValue(null));
            ensureCombat = M(soldier, "EnsureCombatController"); rotation = M(navigator, "SetAutomaticRotation", typeof(bool));
            ownsFacing = AccessTools.PropertyGetter(combat.GetType(), "OwnsFacing"); tick = M(combat, "TickServer", typeof(bool));
            disabled = M(soldier, "ResolveCombatDisabledServer"); poseFlags = M(soldier, "UpdatePoseFlagsServer", typeof(bool));
            facing = M(soldier, "UpdateFacing"); brainFrame = M(brain, "Frame");
        }

        public void Tick()
        {
            float now = Time.time;
            measure.Invoke(soldier, null); animation.Invoke(soldier, null); presentation.Invoke(soldier, null);
            maintenance.Invoke(navigator, null);
            Check(!(bool)ladder.Invoke(navigator, null) && !(bool)jump.Invoke(navigator, null),
                "CLOSE_RIFLE: open ground must not require traversal");
            if (now >= nextPerception)
            {
                nextPerception = now + visualTick;
                perceive.Invoke(soldier, new object[] { world, now });
                ((IList)expired).Clear(); expire.Invoke(world, new object[] { now, expired });
                int changes = (int)changeCount.Invoke(world, null);
                if (changes != perceivedChanges) { perceivedChanges = changes; requestDecision.Invoke(soldier, new[] { worldCause }); }
            }
            ensureCombat.Invoke(soldier, null);
            rotation.Invoke(navigator, new object[] { !(bool)ownsFacing.Invoke(combat, null) });
            tick.Invoke(combat, new object[] { (bool)disabled.Invoke(soldier, null) });
            poseFlags.Invoke(soldier, new object[] { false }); facing.Invoke(soldier, null); brainFrame.Invoke(brain, null);
        }
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        string evidence = Argument("-closeRifleEvidencePath") ?? Path.GetDirectoryName(Application.dataPath);
        Directory.CreateDirectory(evidence);
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var targeting = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var capture = AccessTools.Field(diagnostics, "DetailCapture").GetValue(null);
        float savedDetail = (float)Prop(capture, "ConfiguredSeconds"), savedDelta = Time.captureDeltaTime;
        var savedRandom = UnityEngine.Random.state;
        object savedBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
        object savedAttempted = AccessTools.Field(assetsType, "_attempted").GetValue(null);
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance; var oldNetwork = GameNetworkManager.Instance;
        var harmony = new Harmony(parent.Id + ".closeRifle");
        var owned = new List<GameObject>();
        var loaded = new List<AssetBundle>();
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        GameObject Make(string name, Vector3 position)
        { var go = new GameObject(name); owned.Add(go); go.transform.position = position; return go; }
        AssetBundle Bundle(string flag, string asset = null)
        {
            var existing = asset == null ? null : AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(asset));
            if (existing != null) return existing;
            string path = Argument(flag);
            Check(!string.IsNullOrEmpty(path) && File.Exists(path), "CLOSE_RIFLE: required bundle " + flag);
            var bundle = AssetBundle.LoadFromFile(path);
            Check(bundle != null, "CLOSE_RIFLE: could not load " + path); loaded.Add(bundle); return bundle;
        }
        var results = new List<RateResult>();
        Trace.Clear();
        try
        {
            void Patch(MethodBase method, string name, bool shared = false)
            {
                Check(method != null, "CLOSE_RIFLE: missing fixture boundary " + name);
                harmony.Patch(method, prefix: new HarmonyMethod(shared ? typeof(BlacksiteMovingRifleChecks) : typeof(BlacksiteCloseRifleChecks), name));
            }
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (string name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Patch(method, nameof(Skip), true); }
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip), true);
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip), true);
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip), true);
            foreach (string name in new[] { "Start", "Update", "LateUpdate" })
            {
                var method = AccessTools.Method(typeof(MouthDogAI), name);
                if (method != null) Patch(method, nameof(TargetLifecycle));
            }
            // #1788 W3-S1: the TooClose rows' FixtureMasked; only methods MaskedPlayerEnemy itself declares, skipped for fixture instances alone.
            foreach (string name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate", "DoAIInterval" })
            {
                var method = AccessTools.Method(typeof(MaskedPlayerEnemy), name);
                if (method != null && method.DeclaringType == typeof(MaskedPlayerEnemy)) Patch(method, nameof(TargetLifecycle));
            }
            Patch(AccessTools.Method(soldierType, "Update"), nameof(Skip), true);
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip), true);
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip), true);
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True), true);
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True), true);
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(ServerTime), true);
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon), true);
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip), true);
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(FixtureWorld));
            Patch(AccessTools.Method(targeting, "SignalSoldierThreat"), nameof(Skip), true);
            Patch(AccessTools.Method(targeting, "ForceAggro"), nameof(Skip), true);
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True), true);
            Patch(AccessTools.Method(diagnostics, "Log", new[] { typeof(string), typeof(string) }), nameof(Capture));
            Patch(AccessTools.Method(assembly.GetType(Ns + "BlacksiteUpgradesWeaponBridge", true), "TryGetMuzzle"), nameof(MuzzleLandmark));
            harmony.Patch(AccessTools.Method(soldierType, "PresentAuthoritativeShot"), postfix: new HarmonyMethod(typeof(BlacksiteCloseRifleChecks), nameof(ShotPresented)));
            harmony.Patch(AccessTools.Method(combatType, "CommitReposition"), postfix: new HarmonyMethod(typeof(BlacksiteCloseRifleChecks), nameof(RepositionCommitted)));
            if (!InternalEditorUtility.tags.Contains("Enemy")) InternalEditorUtility.AddTag("Enemy");

            var round = Make("CloseRifleRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11; round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 1;
            var manager = Make("CloseRifleRoundManager", Vector3.zero).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256]; manager.tempColliderResults = new Collider[64]; manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("CloseRifleNetwork", Vector3.zero).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            var player = Make("CloseRifleAbsentPlayer", new Vector3(Base + 200f, 0f, Base + 200f)).AddComponent<FixturePlayer>();
            player.gameplayCamera = Make("CloseRifleAbsentPlayerCamera", player.transform.position + Vector3.up * 1.6f).AddComponent<Camera>();
            player.playerEye = player.gameplayCamera.transform; player.isPlayerControlled = false; player.isPlayerDead = false; player.isInsideFactory = false;
            round.allPlayerScripts = new[] { (PlayerControllerB)player }; network.localPlayerController = player;
            var ground = Make("CloseRifleGround", new Vector3(Base, -.1f, Base)); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(80f, .2f, 80f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(80f, .2f, 80f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(90f, 12f, 90f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "CLOSE_RIFLE: fixture ground bakes"); mesh = NavMesh.AddNavMeshData(data);

            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var prefab = Bundle("-contractsBundlePath", prefabPath).LoadAsset<GameObject>(prefabPath);
            Check(prefab != null, "CLOSE_RIFLE: actual soldier prefab loads");
            var equipment = Bundle("-equipmentBundlePath", "BlacksiteBaton_Visual");
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment); AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            var loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
            var enemyType = (EnemyType)AccessTools.Method(loader, "CreateBlacksiteSoldierEnemyType").Invoke(null, new object[] { prefab });
            Check(enemyType != null, "CLOSE_RIFLE: production EnemyType exists");
            var weaponTemplate = Bundle("-f2WeaponBundlePath").LoadAllAssets<GameObject>().SingleOrDefault(p => p.name == "Y4NGZ_MX16A4");
            Check(weaponTemplate != null && weaponTemplate.GetComponentsInChildren<Renderer>(true).Length > 0,
                "CLOSE_RIFLE: real rendered MX16A4, no primitive fallback");
            // The bore reference the rifle solver seats (BlacksiteRiflePose.Seat): the model-local grip point
            // the aimed line starts from. Read from the assembly under test; base and candidate share it.
            var dominantPalm = (Vector3)AccessTools.Field(assembly.GetType(Ns + "BlacksiteRiflePose", true), "DominantPalm").GetValue(null);

            // #1788 W3-S1: the production pursuit ledger the TooClose rows lease their Masked through.
            var monsters = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
            var applyEvent = AccessTools.Method(monsters, "ApplyEvent"); var huntsMethod = AccessTools.Method(monsters, "Hunts");
            var eventType = monsters.GetNestedType("Event", BindingFlags.NonPublic | BindingFlags.Public);
            Check(applyEvent != null && huntsMethod != null && eventType != null, "CLOSE_RIFLE: BlacksiteVanillaMonsters keeps ApplyEvent, Hunts and its Event kinds");
            object acquireEvent = Enum.Parse(eventType, "Acquire"), releaseEvent = Enum.Parse(eventType, "Release");
            // The enemy's own sight acquisition is not run (BlacksiteVanillaMonsters.UpdateRuntime is not ticked), so the lease its
            // acquisition leaves behind is written by ApplyEvent (BlacksiteVanillaMonsters.Attacks.cs:490-505), the same call every
            // client peer makes on the host's Acquire event. Acquire itself is not called: its ReactToAcquisition ends in
            // NotifyAttackedByEnemy, which would make this enemy an immediate attacker, and the immediate-attacker rule is the other branch.
            void Lease(EnemyAI enemy, EnemyAI member, object kind) => applyEvent.Invoke(null, new object[] { enemy, member, kind });
            bool Hunts(EnemyAI enemy) => (bool)huntsMethod.Invoke(null, new object[] { enemy });
            foreach (int memberIndex in new[] { 5, 3 })
                foreach (int fps in Rates) results.Add(await RunRate(fps, memberIndex, prefab, enemyType, weaponTemplate, manager));
            // #1788 W3-S1: TOO_CLOSE_FIRE rows, after the six rows above, on the Rifleman (member 3) only.
            var tooCloseResults = new List<TooCloseResult>();
            foreach (int fps in Rates) tooCloseResults.Add(await RunTooClose(fps, 3, prefab, enemyType, weaponTemplate, manager));
            var summary = new Summary {
                companyAssembly = Argument("-companyAssembly"), coreAssembly = Argument("-coreAssembly"), weaponBundle = Argument("-f2WeaponBundlePath"),
                muzzleLandmark = "WeaponLandmarkCatalog.MX16A4: position=(0,0,0.5963), forward=(0,0,1); production ReseatMuzzle",
                boreReference = "hosted model TransformPoint(BlacksiteRiflePose.DominantPalm=" + V(dominantPalm) + "); boreRifleAngle = dot<=0 ? 180 : Angle(muzzle.forward, aim - bore)",
                rates = results.ToArray(), tooClose = tooCloseResults.ToArray() };
            summary.companySha256 = Hash(summary.companyAssembly); summary.coreSha256 = Hash(summary.coreAssembly); summary.weaponSha256 = Hash(summary.weaponBundle);
            File.WriteAllText(Path.Combine(evidence, "close-rifle-summary.json"), JsonUtility.ToJson(summary, true));
            Check(results.All(r => r.passed), string.Join("\n", results.Where(r => !r.passed).Select(ResultLine)));
            // #1788 W3-S1: the TooClose rows run to completion, and their CSVs and the summary are written, before any verdict throws.
            // A fixture fault (the enemy became an immediate attacker, or stopped being engageable) is reported first and
            // alone, so it can never read as the behaviour verdict, a pass, or the other way round.
            var tooCloseFaults = tooCloseResults.Where(r => r.fixtureFault).ToArray();
            if (tooCloseFaults.Length != 0) throw new Exception(string.Join("\n", tooCloseFaults.Select(r => r.failure)));
            var tooCloseFailed = tooCloseResults.Where(r => !r.passed).ToArray();
            if (tooCloseFailed.Length != 0) throw new Exception(string.Join("\n", tooCloseFailed.Select(r => r.failure)));

            // #1788 W3-S1: the real prefab, animator, rendered MX16A4 and perception build both row sets share.
            // The enemy is placed targetOffset ahead of the idle soldier; the 2 s rows (3 m) then move it with
            // the soldier, the TooClose rows pin it at the world point it was first placed.
            async Task Build(Rig rig, int fps, int memberIndex, object role, GameObject source, EnemyType type, GameObject weapon,
                FixtureRoundManager enemies, List<GameObject> rateOwned, float targetOffset, bool leasedMasked)
            {
                Time.captureDeltaTime = 1f / fps;
                await NextFrame(); await NextFrame();
                Check(Mathf.Abs(Time.deltaTime - 1f / fps) <= 1e-5f, "CLOSE_RIFLE: real frame delta at " + fps + " fps");
                UnityEngine.Random.InitState(1788 + fps);
                var soldier = CreateRifleman(assembly, source, type, rateOwned, "CloseRifleman" + fps, new Vector3(Base, 0f, Base - 5f), (ulong)(178800 + fps));
                var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
                Set(spawnState, "MemberIndex", memberIndex); Set(spawnState, "TacticalRoleValue", Convert.ToByte(role));
                Set(spawn, "m_InternalValue", spawnState);
                Set(soldier, "_index", memberIndex); Set(soldier, "_tacticalRole", role);
                rig.soldier = soldier; rig.navigator = Prop(soldier, "Navigator");
                await NextFrame();
                Check((bool)Get(soldier, "_runtimeComponentsReady"), "CLOSE_RIFLE: production Start completes");
                var combat = Get(soldier, "_combatController"); Call(combat, "ConfigureServerLoadout");
                world = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteWorldModel", true), true);
                AccessTools.Property(soldierType, "PerceptionSlot").SetValue(soldier, 0);
                var animator = (Animator)Get(soldier, "_animator");
                Check(animator != null && animator.runtimeAnimatorController != null, "CLOSE_RIFLE: actual animator/controller binds");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var model = AttachWeaponModel(assembly, soldier, weapon);
                var visual = Get(soldier, "_weaponVisual"); var rig2 = Get(soldier, "_rigBinding");
                Call(visual, "ReseatMuzzle", rig2, model.transform);
                Check((bool)Get(visual, "_muzzleReseated"), "CLOSE_RIFLE: production muzzle reseats onto authored MX16A4 bore");
                var muzzle = (Transform)Prop(rig2, "Muzzle");
                Check(Vector3.Distance(muzzle.position, model.transform.TransformPoint(new Vector3(0f, 0f, .5963f))) < .0001f
                    && Vector3.Angle(muzzle.forward, model.transform.TransformDirection(Vector3.forward)) < .01f,
                    "CLOSE_RIFLE: re-seated muzzle matches the actual model's bore");
                var frames = new HostFrames(assembly, soldier);
                for (int warm = 0; warm < fps / 2; warm++) { await NextFrame(); frames.Tick(); }
                var initialWeapon = Prop(soldier, "WeaponSnapshot");
                Check(Get(initialWeapon, "State").ToString() == "Ready" && Convert.ToInt32(Get(initialWeapon, "Magazine")) == 18
                    && !animator.GetBool("Crouched") && Planar(soldier.agent.velocity) < .01f,
                    "CLOSE_RIFLE: stimulus starts standing idle, Ready, magazine 18");

                // MouthDogAI is the same non-excluded Humanoid fixture type used by MovingRifle.
                // Skip its vanilla lifecycle, not the component: ContactEngageable requires an
                // active, enabled enemy. The 2.5 m body avoids the short-target adapter.
                // #1788 W3-S1: the TooClose rows use FixtureMasked instead (leasedMasked): a dog is never leased, so it is engageable
                // only inside its 3 m reach and the soldier drops it once he backs away; a Masked is the live case (it leased the member).
                var targetRoot = new GameObject("CloseRifleHumanoid" + fps); rateOwned.Add(targetRoot);
                var target = leasedMasked ? (EnemyAI)targetRoot.AddComponent<FixtureMasked>() : targetRoot.AddComponent<FixtureDog>();
                rig.target = target;
                var targetNet = targetRoot.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(targetNet, (ulong)(179800 + fps));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(target, (ulong)(179800 + fps));
                target.isOutside = true; target.isEnemyDead = false; target.stunNormalizedTimer = -1f; target.enemyHP = 100000;
                if (leasedMasked) target.ventAnimationFinished = true;
                target.eye = new GameObject("CloseRifleHumanoidEye").transform;
                target.eye.SetParent(targetRoot.transform, false); target.eye.localPosition = new Vector3(0f, 1.75f, 0f);
                var body = new GameObject("CloseRifleHumanoidBody"); body.transform.SetParent(targetRoot.transform, false); body.layer = 19; body.tag = "Enemy";
                var box = body.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 1.25f, 0f); box.size = new Vector3(.8f, 2.5f, .8f);
                body.AddComponent<FixtureCollision>().mainScript = target;
                enemies.SpawnedEnemies.Add(target);
                Vector3 forward = soldier.transform.forward;
                targetRoot.transform.position = soldier.transform.position + forward * targetOffset;
                Physics.SyncTransforms();
                var adapter = assembly.GetType(Ns + "BlacksiteThreatAdapterRegistry", true);
                var describe = adapter.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                    .Single(m => m.Name == "TryDescribe" && m.GetParameters().Length == 6);
                object[] description = { target, soldier, box, soldier.transform.position.y, null, null };
                Check((bool)describe.Invoke(null, description) && Get(description[4], "Profile").ToString() == "Humanoid"
                    && !(bool)Get(description[4], "WeaponsExcluded"), "CLOSE_RIFLE: target is a measured, attackable Humanoid");
                // #1788 W3-S1: a Masked is engageable only while it hunts the member (the dog also by native reach inside 3 m), so the
                // lease is in the ledger before the engagement check and before the first frame, as the enemy's own acquisition leaves it.
                if (leasedMasked) Lease(target, soldier, acquireEvent);
                Check(target.isActiveAndEnabled && (bool)Call(soldier, "ContactEngageable", target),
                    "CLOSE_RIFLE: target must pass production engagement at " + targetOffset.ToString("0.#", Inv) + " m; enabled=" + target.isActiveAndEnabled
                    + ", hittable=" + (Call(soldier, "ThreatContactCollider", target) != null) + (leasedMasked ? ", hunts=" + Hunts(target) : ""));
                var names = new Dictionary<int, string>();
                foreach (string name in new[] { "StandingPatrol", "CrouchEnter", "CrouchedLocomotion", "CrouchFire", "RestToAim", "StandingAimed", "CrouchExit", "RestIdleVariant" }
                    .Concat(animator.runtimeAnimatorController.animationClips.Select(c => c.name))) names[Animator.StringToHash(name)] = name;
                Call(capture, "Configure", 16f);
                AccessTools.Method(diagnostics, "OpenDetailWindow").Invoke(null, new object[] { (int)Prop(soldier, "DiagnosticIdentity"), memberIndex, "close-rifle" });
                rig.soldier = soldier; rig.target = target; rig.combat = combat; rig.animator = animator; rig.model = model; rig.muzzle = muzzle;
                rig.frames = frames; rig.targetRoot = targetRoot; rig.names = names; rig.forward = forward;
                rig.aimReadiness = AccessTools.Method(soldierType, "GetCombatAimReadiness");
                rig.getAimPoint = AccessTools.Method(combatType, "GetCurrentAimPoint");
                rig.acquisition = Get(combat, "_acquisition"); rig.aimPose = Get(soldier, "_aimPose");
            }

            async Task<RateResult> RunRate(int fps, int memberIndex, GameObject source, EnemyType type, GameObject weapon, FixtureRoundManager enemies)
            {
                var role = AccessTools.Method(assembly.GetType(Ns + "BlacksiteFormationPlanner", true), "ResolveRole")
                    .Invoke(null, new object[] { memberIndex, 6 });
                var result = new RateResult { fps = fps, memberIndex = memberIndex, role = role.ToString(),
                    csv = Path.Combine(evidence, "close-rifle-" + role + "-" + fps + ".csv") };
                var rateOwned = new List<GameObject>();
                var rig = new Rig();
                try
                {
                    await Build(rig, fps, memberIndex, role, source, type, weapon, enemies, rateOwned, 3f, false);
                    var soldier = rig.soldier; var combat = rig.combat; var animator = rig.animator; var model = rig.model; var muzzle = rig.muzzle;
                    var frames = rig.frames; var targetRoot = rig.targetRoot; var target = rig.target; var names = rig.names; Vector3 forward = rig.forward;
                    var aimReadiness = rig.aimReadiness; var getAimPoint = rig.getAimPoint; var acquisition = rig.acquisition; var aimPose = rig.aimPose;
                    var reasons = new Runs(); var states = new Runs();
                    var angleSamples = new List<AngleSample>(); var angleKeys = new HashSet<string>();
                    rounds = 0; RoundLog.Clear();
                    float began = Time.time;
                    using (var csv = new StreamWriter(result.csv, false, new UTF8Encoding(false)))
                    {
                        csv.WriteLine("role,memberIndex,t,distance,decision,weaponState,magazine,releasedShots,bodyAngle,rifleAngle,aimReadiness,rootForwardX,rootForwardY,rootForwardZ,muzzleX,muzzleY,muzzleZ,muzzleForwardX,muzzleForwardY,muzzleForwardZ,aimX,aimY,aimZ,muzzleRootAngle,state,stateHash,nextState,nextStateHash,inTransition,baseWeight,aimWeight,carryWeight,allLayerWeights,crouched,aiming,localVelocityX,localVelocityY,localVelocityZ,velocityDirection,updateRotation,repositionRequested,repositionActive,repositionMoving,repositionReason,poseWeight,acquired,aimFromMuzzleX,aimFromMuzzleY,aimFromMuzzleZ,muzzleAimDistance,boreOriginX,boreOriginY,boreOriginZ,boreRifleAngle,boreAimDistance,targetHP,roundImpacts");
                        for (int frame = 0; frame <= fps * 6; frame++)
                        {
                            if (frame != 0) await NextFrame();
                            float t = Time.time - began;
                            targetRoot.transform.position = soldier.transform.position + forward * Mathf.Lerp(3f, 1.8f, Mathf.Clamp01(t));
                            Physics.SyncTransforms();
                            repositionRequested = false;
                            int roundsBefore = RoundLog.Count;
                            frames.Tick();
                            float distance = Planar(targetRoot.transform.position - soldier.transform.position);
                            if (result.targetDeadAt < 0f && (target.isEnemyDead || target.enemyHP <= 0)) result.targetDeadAt = t;
                            bool acquired = ReferenceEquals(Prop(acquisition, "Target"), target);
                            if (acquired && result.acquired < 0f) result.acquired = t;
                            string reason = Prop(combat, "LastFireReadiness").ToString();
                            var snapshot = Prop(soldier, "WeaponSnapshot");
                            string weaponState = Get(snapshot, "State").ToString(); int magazine = Convert.ToInt32(Get(snapshot, "Magazine"));
                            if (result.firstFiring < 0f && (reason == "Firing" || weaponState == "FiringBurst")) result.firstFiring = t;
                            if (result.firstRound < 0f && (rounds > 0 || magazine < 18)) result.firstRound = t;
                            Vector3 aimPoint = (Vector3)getAimPoint.Invoke(combat, null);
                            object[] aimArgs = { aimPoint, 0f, 0f };
                            string readiness = aimReadiness.Invoke(soldier, aimArgs).ToString();
                            float bodyAngle = (float)aimArgs[1], rifleAngle = (float)aimArgs[2];
                            Vector3 aimFromMuzzle = aimPoint - muzzle.position;
                            float muzzleAimDistance = aimFromMuzzle.magnitude;
                            // The fixture's own bore measure, independent of the assembly under test.
                            Vector3 boreOrigin = model.transform.TransformPoint(dominantPalm);
                            Vector3 aimFromBore = aimPoint - boreOrigin;
                            float boreAimDistance = aimFromBore.magnitude;
                            float boreRifleAngle = Vector3.Dot(muzzle.forward, aimFromBore) > 0f ? Vector3.Angle(muzzle.forward, aimFromBore) : 180f;
                            var frameImpacts = new StringBuilder();
                            for (int r = roundsBefore; r < RoundLog.Count; r++)
                            {
                                var shot = RoundLog[r];
                                shot.t = t; shot.distance = distance; shot.boreRifleAngle = boreRifleAngle; shot.boreAimDistance = boreAimDistance;
                                if (result.firstRoundDistance < 0f) result.firstRoundDistance = distance;
                                if (distance <= 2f) { result.closeRounds++; if (result.firstCloseRound < 0f) result.firstCloseRound = t; }
                                if (frameImpacts.Length != 0) frameImpacts.Append(';');
                                frameImpacts.Append(shot.impact);
                                Debug.Log("CLOSE_RIFLE_ROUND role=" + result.role + " fps=" + fps + " n=" + (r + 1) + " t=" + F(t) + " distance=" + F(distance)
                                    + " impact=" + shot.impact + " boreRifleAngle=" + F(boreRifleAngle) + " boreAimDistance=" + F(boreAimDistance)
                                    + " tracerOrigin=" + V(shot.tracerOrigin) + " end=" + V(shot.endPoint));
                            }
                            var current = animator.GetCurrentAnimatorStateInfo(0); var next = animator.GetNextAnimatorStateInfo(0);
                            string state = StateName(current.shortNameHash, names), nextState = StateName(next.shortNameHash, names);
                            string layers = Layers(animator);
                            bool crouched = animator.GetBool("Crouched"), aiming = animator.GetBool("Aiming");
                            Vector3 velocity = soldier.transform.InverseTransformDirection(soldier.agent.velocity);
                            string direction = VelocityDirection(velocity);
                            float muzzleRootAngle = Vector3.Angle(muzzle.forward, soldier.transform.forward);
                            float poseWeight = (float)Get(aimPose, "_poseWeight");
                            reasons.Add(reason, t); states.Add(state, t); result.maxRifleAngle = Mathf.Max(result.maxRifleAngle, rifleAngle); result.frames++;
                            result.maxBoreRifleAngle = Mathf.Max(result.maxBoreRifleAngle, boreRifleAngle);
                            if (aiming && poseWeight >= .95f) result.maxBoreRifleAngleEngaged = Mathf.Max(result.maxBoreRifleAngleEngaged, boreRifleAngle);
                            if (rifleAngle > 30f) result.highAngleFrames++;
                            bool highAngleSample = rifleAngle > 30f && angleKeys.Add(state + "/" + crouched + "/" + direction);
                            if (highAngleSample || frame == fps)
                            {
                                var sample = new AngleSample {
                                    t = t, bodyAngle = bodyAngle, rifleAngle = rifleAngle, muzzleRootAngle = muzzleRootAngle,
                                    muzzleAimDistance = muzzleAimDistance, aimFromMuzzle = aimFromMuzzle, poseWeight = poseWeight,
                                    boreRifleAngle = boreRifleAngle, boreAimDistance = boreAimDistance, aimFromBore = aimFromBore,
                                    rootForward = soldier.transform.forward, muzzleForward = muzzle.forward,
                                    state = state, layers = layers, crouched = crouched, aiming = aiming, localVelocity = velocity, velocityDirection = direction };
                                if (highAngleSample) angleSamples.Add(sample);
                                if (frame == fps) result.atCloseRange = sample;
                            }
                            csv.WriteLine(result.role + "," + memberIndex + "," + F(t) + "," + F(distance) + "," + reason + "," + weaponState + "," + magazine + "," + rounds
                                + "," + F(bodyAngle) + "," + F(rifleAngle) + "," + readiness + "," + V(soldier.transform.forward) + "," + V(muzzle.position) + "," + V(muzzle.forward) + "," + V(aimPoint)
                                + "," + F(muzzleRootAngle) + "," + Csv(state) + "," + current.shortNameHash + "," + Csv(nextState) + "," + next.shortNameHash + "," + animator.IsInTransition(0)
                                + "," + F(animator.GetLayerWeight(0)) + "," + F(Weight(animator, "Aim")) + "," + F(Weight(animator, "Carry")) + "," + Csv(layers) + "," + crouched + "," + aiming
                                + "," + V(velocity) + "," + direction + "," + soldier.agent.updateRotation + "," + repositionRequested + "," + Prop(combat, "IsRepositionActive")
                                + "," + Get(combat, "_lastMovementMoving") + "," + Get(combat, "_lastMovementReason") + "," + F(poseWeight) + "," + acquired
                                + "," + V(aimFromMuzzle) + "," + F(muzzleAimDistance)
                                + "," + V(boreOrigin) + "," + F(boreRifleAngle) + "," + F(boreAimDistance) + "," + target.enemyHP + "," + Csv(frameImpacts.ToString()));
                        }
                    }
                    result.rounds = rounds; result.reasons = reasons.ToString(); result.states = states.ToString(); result.highAngleSamples = angleSamples.ToArray();
                    result.roundLog = RoundLog.ToArray(); result.targetHpEnd = target.enemyHP;
                    result.impacts = string.Join(",", RoundLog.GroupBy(r => r.impact).Select(g => g.Key + "=" + g.Count()));
                    bool timely = result.acquired >= 0f && result.firstFiring >= result.acquired && result.firstFiring - result.acquired <= 2f
                        && result.firstRound >= result.acquired && result.firstRound - result.acquired <= 2f;
                    // #1788 W2-S1: the 1.8 m hold is the contact this row is about, so a round must hit the enemy inside 2.0 m;
                    // and the target is unkillable here, so a death would mean the contact ended early.
                    result.failure = !timely ? "no round within 2.0 s of acquisition"
                        : result.closeRounds == 0 ? "no round released at <= 2.0 m"
                        : !RoundLog.Any(r => r.distance <= 2f && r.impact == "Enemy") ? "no Enemy impact at <= 2.0 m"
                        : result.targetDeadAt >= 0f ? "fixture target died at t=" + F(result.targetDeadAt) + ", ending the contact early"
                        : "";
                    result.passed = result.failure.Length == 0;
                    Debug.Log(ResultLine(result));
                    return result;
                }
                finally
                {
                    enemies.SpawnedEnemies.Clear(); world = null;
                    if (rig.navigator != null) Call(rig.navigator, "Dispose");
                    foreach (var go in rateOwned) if (go != null) Object.DestroyImmediate(go);
                    Physics.SyncTransforms();
                }
            }

            // #1788 W3-S1: TOO_CLOSE_FIRE. The enemy is placed once at a fixed WORLD point 2.8 m ahead of the idle
            // Rifleman (inside TooClose's 3.5 m), kept there every frame, and never made an immediate attacker, so the
            // production policy alone decides to back away and to fire. Each round is sampled inside the
            // PresentAuthoritativeShot postfix (tooCloseSample), not on the next frame.
            async Task<TooCloseResult> RunTooClose(int fps, int memberIndex, GameObject source, EnemyType type, GameObject weapon, FixtureRoundManager enemies)
            {
                var role = AccessTools.Method(assembly.GetType(Ns + "BlacksiteFormationPlanner", true), "ResolveRole")
                    .Invoke(null, new object[] { memberIndex, 6 });
                var result = new TooCloseResult { fps = fps, memberIndex = memberIndex, role = role.ToString(),
                    csv = Path.Combine(evidence, "close-rifle-tooclose-" + fps + ".csv") };
                var rateOwned = new List<GameObject>();
                var rig = new Rig();
                try
                {
                    result.fixture = "FixtureMasked leased through BlacksiteVanillaMonsters.ApplyEvent(Acquire)";
                    await Build(rig, fps, memberIndex, role, source, type, weapon, enemies, rateOwned, 2.8f, true);
                    var soldier = rig.soldier; var combat = rig.combat; var animator = rig.animator; var targetRoot = rig.targetRoot;
                    var target = rig.target; var acquisition = rig.acquisition; var aimPose = rig.aimPose;
                    var aimReadiness = rig.aimReadiness; var getAimPoint = rig.getAimPoint;
                    Vector3 fixturePoint = targetRoot.transform.position;
                    // Optional: the fix may latch a firing walk in this field; the CSV records it, no verdict reads it.
                    var firingWalk = AccessTools.Field(combat.GetType(), "_tooCloseFiringWalk");
                    var decisionReasons = new List<string>();
                    rounds = 0; RoundLog.Clear(); TooCloseShots.Clear();
                    float began = Time.time, acquiredAt = -1f, commitAt = -1f, stepEndAt = -1f, maxDrift = 0f;
                    tooCloseSample = () =>
                    {
                        float now = Time.time - began;
                        if (acquiredAt < 0f && ReferenceEquals(Prop(acquisition, "Target"), target)) acquiredAt = now;
                        Vector3 velocity = soldier.agent.velocity, local = soldier.transform.InverseTransformDirection(velocity);
                        return new TooCloseShot {
                            t = now, sinceAcquisition = acquiredAt < 0f ? -1f : now - acquiredAt,
                            distance = Planar(targetRoot.transform.position - soldier.transform.position),
                            active = (bool)Prop(combat, "IsRepositionActive"), reason = Get(combat, "_lastMovementReason").ToString(),
                            state = Prop(combat, "CurrentState").ToString(), planarSpeed = Planar(velocity), localVz = local.z, agentSpeed = soldier.agent.speed };
                    };
                    using (var csv = new StreamWriter(result.csv, false, new UTF8Encoding(false)))
                    {
                        csv.WriteLine("role,memberIndex,t,sinceAcquisition,distanceToEnemy,fixtureDrift,contactEngageable,hunts,immediateAttacker,isRepositionActive,commitThisFrame,lastMovementReason,currentState,lastFireReadiness,aimSettleUntil,slowsForFiring,agentSpeed,planarSpeed,localVx,localVz,poseWeight,aiming,aimReadiness,bodyAngle,rifleAngle,magazine,releasedShots,tooCloseFiringWalk,roundImpacts");
                        int written = 0;
                        for (int frame = 0; frame <= fps * 6; frame++)
                        {
                            if (frame != 0) await NextFrame();
                            float t = Time.time - began;
                            float drift = Vector3.Distance(targetRoot.transform.position, fixturePoint);
                            maxDrift = Mathf.Max(maxDrift, drift);
                            targetRoot.transform.position = fixturePoint;
                            Physics.SyncTransforms();
                            repositionRequested = false;
                            rig.frames.Tick();
                            float distance = Planar(targetRoot.transform.position - soldier.transform.position);
                            if (ReferenceEquals(Prop(acquisition, "Target"), target) && acquiredAt < 0f) acquiredAt = t;
                            bool active = (bool)Prop(combat, "IsRepositionActive");
                            string moveReason = Get(combat, "_lastMovementReason").ToString();
                            string reason = Prop(combat, "LastFireReadiness").ToString();
                            if (!decisionReasons.Contains(reason)) decisionReasons.Add(reason);
                            // CommitReposition stamps its reason right after the call (TraceMovement), so it is read after the tick.
                            if (repositionRequested && moveReason == "TooClose") { result.tooCloseCommits++; if (commitAt < 0f) commitAt = t; }
                            if (commitAt >= 0f && stepEndAt < 0f && t > commitAt && !active) stepEndAt = t;
                            // The fixture's two preconditions, read from production every frame: the contact stays engageable through its pursuit
                            // lease (BlacksiteVanillaMonsters.Hunts) and is never the immediate attacker (BlacksiteCombatController.IsImmediateAttacker).
                            bool engageable = target.isActiveAndEnabled && (bool)Call(soldier, "ContactEngageable", target);
                            bool hunts = Hunts(target);
                            bool immediate = (bool)Call(combat, "IsImmediateAttacker", target);
                            if (!(engageable && hunts) && result.notEngageableAt < 0f) result.notEngageableAt = t;
                            if (!engageable && acquiredAt >= 0f && result.engageableLostAt < 0f) result.engageableLostAt = t;
                            if (immediate && result.immediateAttackerAt < 0f) result.immediateAttackerAt = t;
                            Vector3 velocity = soldier.agent.velocity, local = soldier.transform.InverseTransformDirection(velocity);
                            object[] aimArgs = { (Vector3)getAimPoint.Invoke(combat, null), 0f, 0f };
                            string readiness = aimReadiness.Invoke(soldier, aimArgs).ToString();
                            float settle = (float)Get(combat, "_aimSettleUntil");
                            int magazine = Convert.ToInt32(Get(Prop(soldier, "WeaponSnapshot"), "Magazine"));
                            var frameImpacts = new StringBuilder();
                            for (; written < TooCloseShots.Count; written++)
                            {
                                if (frameImpacts.Length != 0) frameImpacts.Append(';');
                                frameImpacts.Append(TooCloseShots[written].impact);
                            }
                            result.frames++;
                            csv.WriteLine(result.role + "," + memberIndex + "," + F(t) + "," + (acquiredAt < 0f ? "" : F(t - acquiredAt)) + "," + F(distance) + "," + F(drift)
                                + "," + engageable + "," + hunts + "," + immediate
                                + "," + active + "," + (repositionRequested && moveReason == "TooClose") + "," + moveReason + "," + Prop(combat, "CurrentState") + "," + reason
                                + "," + (settle <= 0f ? "unset" : F(settle - began)) + "," + Prop(combat, "SlowsForFiring") + "," + F(soldier.agent.speed) + "," + F(Planar(velocity))
                                + "," + F(local.x) + "," + F(local.z) + "," + F((float)Get(aimPose, "_poseWeight")) + "," + animator.GetBool("Aiming") + "," + readiness
                                + "," + F((float)aimArgs[1]) + "," + F((float)aimArgs[2]) + "," + magazine + "," + rounds
                                + "," + (firingWalk == null ? "" : Convert.ToString(firingWalk.GetValue(combat), Inv)) + "," + Csv(frameImpacts.ToString()));
                        }
                    }
                    tooCloseSample = null;
                    result.acquired = acquiredAt; result.commitAt = commitAt; result.stepEndAt = stepEndAt; result.fixtureDrift = maxDrift;
                    result.shots = TooCloseShots.ToArray(); result.reasons = string.Join(",", decisionReasons);
                    result.impacts = string.Join(",", TooCloseShots.GroupBy(s => s.impact).Select(g => g.Key + "=" + g.Count()));
                    var hit = TooCloseShots.FirstOrDefault(s => s.impact == "Enemy" && s.active && s.reason == "TooClose" && s.localVz < 0f
                        && s.planarSpeed > .5f && s.sinceAcquisition >= 0f && s.sinceAcquisition <= 2.5f);
                    if (hit != null) { result.firstMovingRound = hit.t; result.firstMovingSpeed = hit.planarSpeed; result.firstMovingVz = hit.localVz; result.firstMovingDistance = hit.distance; }
                    result.passed = hit != null && commitAt >= 0f;
                    // #1788 W3-S1: a fixture fault is not the behaviour under test. It is recorded here, after the CSV is closed, and thrown by
                    // Run before any verdict, with different text, so it cannot read as a pass or as "no round during the backpedal".
                    var faults = new List<string>();
                    if (result.immediateAttackerAt >= 0f)
                        faults.Add("the enemy became an immediate attacker at t=" + F(result.immediateAttackerAt) + " (it may reach the soldier only through its pursuit lease)");
                    if (result.notEngageableAt >= 0f)
                        faults.Add("the enemy stopped being a hunting, engageable contact (ContactEngageable or Hunts false) at t=" + F(result.notEngageableAt));
                    if (faults.Count != 0)
                    {
                        result.fixtureFault = true; result.passed = false;
                        result.failure = "TOO_CLOSE_FIRE fps=" + fps + ": fixture precondition: " + string.Join("; ", faults) + "; " + TooCloseDetail(result);
                        Debug.Log(result.failure);
                        return result;
                    }
                    result.failure = result.passed ? ""
                        : "TOO_CLOSE_FIRE fps=" + fps + ": no Enemy round during the active TooClose backpedal within 2.5 s of acquisition; " + TooCloseDetail(result);
                    Debug.Log(result.passed ? "PASS TOO_CLOSE_FIRE fps=" + fps + " " + TooCloseDetail(result) : result.failure);
                    return result;
                }
                finally
                {
                    tooCloseSample = null; TooCloseShots.Clear();
                    // The lease is the ledger's (static); the soldier it names is destroyed below, so release it first, by the same ApplyEvent.
                    if (rig.target != null && rig.soldier != null) Lease(rig.target, rig.soldier, releaseEvent);
                    enemies.SpawnedEnemies.Clear(); world = null;
                    if (rig.navigator != null) Call(rig.navigator, "Dispose");
                    foreach (var go in rateOwned) if (go != null) Object.DestroyImmediate(go);
                    Physics.SyncTransforms();
                }
            }
        }
        finally
        {
            File.WriteAllLines(Path.Combine(evidence, "close-rifle-uat.log"), Trace);
            Time.captureDeltaTime = savedDelta; Call(capture, "Configure", savedDetail);
            UnityEngine.Random.state = savedRandom;
            AccessTools.Field(assetsType, "_bundle").SetValue(null, savedBundle); AccessTools.Field(assetsType, "_attempted").SetValue(null, savedAttempted);
            foreach (var go in owned) if (go != null) Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove(); if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var bundle in loaded) if (bundle != null) bundle.Unload(false);
            harmony.UnpatchSelf(); world = null; Trace.Clear(); rounds = 0; RoundLog.Clear(); repositionRequested = false;
            tooCloseSample = null; TooCloseShots.Clear();
        }
    }

    private static string ResultLine(RateResult r)
        => "CLOSE_RIFLE role=" + r.role + " fps=" + r.fps + ": " + (r.passed ? "PASS" : r.failure)
            + " (acquired t=" + At(r.acquired) + ", firstFiring=" + At(r.firstFiring) + ", firstRound=" + At(r.firstRound)
            + " at " + (r.firstRoundDistance < 0f ? "-" : F(r.firstRoundDistance)) + " m, rounds=" + r.rounds
            + ", roundsAt<=2.0m=" + r.closeRounds + " (first " + At(r.firstCloseRound) + "), impacts=" + (string.IsNullOrEmpty(r.impacts) ? "none" : r.impacts)
            + ", targetDead=" + At(r.targetDeadAt) + ", targetHP=" + r.targetHpEnd + "); reasons=" + r.reasons
            + "; states=" + r.states + "; maxRifleAngle=" + F(r.maxRifleAngle) + ", maxBoreRifleAngle=" + F(r.maxBoreRifleAngle)
            + " (aimed, pose>=0.95: " + F(r.maxBoreRifleAngleEngaged) + ")";

    // #1788 W3-S1: the one description both the PASS line and the failure text carry, so the CSV's before/after trace
    // and the exception name the same commit, step end, rounds and decision reasons.
    private static string TooCloseDetail(TooCloseResult r)
        => "(acquired t=" + At(r.acquired) + ", commit t=" + At(r.commitAt) + ", stepEnd t=" + At(r.stepEndAt)
            + ", first moving round t=" + At(r.firstMovingRound) + " (since acquisition "
            + (r.firstMovingRound < 0f || r.acquired < 0f ? "never" : F(r.firstMovingRound - r.acquired)) + "), speed="
            + (r.firstMovingRound < 0f ? "-" : F(r.firstMovingSpeed)) + " m/s, vz=" + (r.firstMovingRound < 0f ? "-" : F(r.firstMovingVz))
            + ", distance=" + (r.firstMovingRound < 0f ? "-" : F(r.firstMovingDistance)) + " m, TooCloseCommits=" + r.tooCloseCommits
            + ", rounds=" + r.shots.Length + ", impacts=" + (string.IsNullOrEmpty(r.impacts) ? "none" : r.impacts)
            + ", fixtureDrift=" + F(r.fixtureDrift) + ", engageableLost t=" + At(r.engageableLostAt) + ", immediateAttacker=" + (r.immediateAttackerAt >= 0f)
            + ", fixture=" + r.fixture + "); shots=[" + string.Join("; ", r.shots.Select((s, i) => "#" + (i + 1) + " t=" + F(s.t)
                + " impact=" + s.impact + " active=" + s.active + " reason=" + s.reason + " vz=" + F(s.localVz) + " speed=" + F(s.planarSpeed)))
            + "]; reasons={" + r.reasons + "}; csv=" + r.csv;
}
