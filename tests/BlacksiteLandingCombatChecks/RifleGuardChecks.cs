using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 N7 (Lawson's decision 2): rifle guards shoot the captor of a grabbed squadmate, and engage a
// nearby outdoor threat instead of walking away from a shot, standing blind or holding a dead spot.
//
// Round 1 of the 2026-09-23 playtest (Collateral, seed 68007032, LogOutput.log): an Eyeless Dog
// killed members 1, 2 and 0 in 12.5 s while rifle guards 4 and 5, outside on the Backup duty, fired
// nothing until t=146.27 (5446). The rows below are that failure's shapes:
//  CAPTOR_CLEAR    a dog holds a squadmate beside its own line: the guard fires at the dog and no
//                  round stops on the squadmate. Old code: the #1011 A3 hold, no round at all.
//  CAPTOR_BETWEEN  the squadmate is held between the guard and the dog: the guard holds (FriendlyLane,
//                  holdFire=ally-attached), then moves on the first due search to a spot whose line
//                  clears the squadmate, and fires from there. Old code: no move (the lane grace), no
//                  round.
//  ROUND_WITHHELD  a round whose recoiled line would stop on the held squadmate is not fired. Old
//                  code: the round is fired and lands on him (impact=FriendlySuppressed, magazine
//                  spent), which the control half of the row still shows for a non-captor.
//  NEAR_THREAT     a guard outside, blind to a dog 9 m away behind a wall: reports LostSight rather
//                  than Acquiring (log 4903, 4936), moves only to a spot with a line to the dog (log
//                  5191/5449: member 4 moved to a spot still blind 8.8 m from it), searches again the
//                  moment an early move arrives (log 4933-5191: 3.3 s standing blind), and fires
//                  within ramp + settle of arriving. A dog visible at 15 m is shot rather than
//                  approached (log 4539 -> 4576: member 5 left a settled aim for an OutOfRange walk).
//
// The built BlacksiteCombatController runs on real BlacksiteSoldierAI members with real physics - the
// sight test, the lane cast, the cover search's own casts and each round's raycast - over a NavMesh
// baked from this fixture's ground. Fixture boundaries: server identity, the replicated weapon
// snapshot transport, the aim POSE (GetCombatAimReadiness answers Ready: an animator is not under
// test), the fire animation, voice, squad noise, the navigator's hold and walk (a committed
// destination is recorded, never walked; the member is placed on it), the monster's damage receipt
// (HP is taken, nothing else runs) and the member's behaviour selection - round 1's guards were
// already in Combat (log 4580 selected=Combat, 4829/4832 Brain goal=Combat), so the executor is
// driven directly, as CombatArbitrationChecks' S13 row does. Time.time cannot advance inside one
// synchronous call, so an interval is expressed by writing the clock field the runtime reads, the
// RifleTargetChecks convention. The capture record is written into BlacksiteVanillaMonsters.Captures
// the way ThreatTableChecks writes one. #1293 R1: whether the guard SEES the dog is the squad
// table's sight bit, written by his own production perception pass (PerceiveServer, run before every
// think) over a fixture-owned BlacksiteWorldModel - the member has no squad director, so the table
// accessor TryGetWorld is the boundary; the controller's HasCombatLineOfSight is the firing lane only.
public static class BlacksiteRifleGuardChecks
{
    private const float Base = 880f;
    private static readonly List<string> Lines = new List<string>();
    private static readonly List<string> Impacts = new List<string>();
    private static readonly List<Vector3> Destinations = new List<Vector3>();
    private static int fireAnimations;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Clock(ref double __result) { __result = 0d; return false; }
    private static bool Delay(ref float __result) { __result = .02f; return false; }
    private static bool FireAnimation() { fireAnimations++; return false; }
    private static bool Destination(Vector3 __0) { Destinations.Add(__0); return false; }
    private static bool Presented(object[] __args) { Impacts.Add(__args[4].ToString()); return false; }
    private static bool EnemyHit(EnemyAI __instance, int __0) { __instance.enemyHP -= __0; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
    private static bool ReadyAim<T>(ref T __result) { __result = (T)Enum.Parse(typeof(T), "Ready"); return false; }
    private static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    // #1293 R1: the squad table (see the header). Reset with every scenario's controller.
    private static object fixtureWorld;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }
    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static float Constant(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        if (field == null || !field.IsLiteral) throw new Exception("#874 N7: constant " + type.Name + "." + name + " is missing");
        return Convert.ToSingle(field.GetRawConstantValue());
    }

    // The shortest distance from a round's flight to a capsule axis, sampled every centimetre-scale
    // step along the flight. Deliberately NOT the controller's own closed form: this is the fixture's
    // independent measure of what the runtime claims.
    private static float FlightGap(Vector3 from, Vector3 through, float range, Vector3 bottom, Vector3 top)
    {
        Vector3 direction = (through - from).normalized;
        float best = float.PositiveInfinity;
        for (int i = 0; i <= 1600; i++)
        {
            Vector3 point = from + direction * (range * i / 1600f);
            Vector3 axis = top - bottom;
            float along = axis.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(point - bottom, axis) / axis.sqrMagnitude);
            best = Mathf.Min(best, Vector3.Distance(point, bottom + axis * along));
        }
        return best;
    }

    // The focused -recoveryCheck path runs the Combat group synchronously in the first play-mode
    // frame, where Time.time is still 0. The aim settle cannot be aged there - _aimSettleUntil <= 0
    // is the controller's own "no settle started" - so real frames are stepped until the clock has
    // advanced, the way VanillaRosterChecks' physical encounter steps its frames. Nothing of this
    // fixture exists yet while they run.
    private static async Task ClockStarted()
    {
        for (int frames = 0; Time.time < .05f; frames++)
        {
            if (frames > 5000) throw new Exception($"#874 N7: the play-mode clock did not advance: Time.time={Time.time}");
            int frame = Time.frameCount;
            do { await Task.Yield(); } while (Time.frameCount == frame);
        }
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        await ClockStarted();
        var harmony = new Harmony(parent.Id + ".rifleguard");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var bridge = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var bodyType = assembly.GetType(ns + "BlacksiteBodyCollision", true);
        var ensureBody = AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations._Shared.EnemyBodyCollision", true), "Ensure");
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var targetingType = assembly.GetType(ns + "BlacksiteMonsterTargeting", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);
        var readinessType = assembly.GetType(ns + "BlacksiteFireReadiness", true);
        var tuningType = assembly.GetType(ns + "BlacksiteRetrievalTuning", true);
        var sightType = assembly.GetType(ns + "BlacksiteSightPolicy", true);
        var captureType = bridge.GetNestedType("Capture", BindingFlags.NonPublic);
        var eventType = bridge.GetNestedType("Event", BindingFlags.NonPublic | BindingFlags.Public);
        Check(captureType != null && eventType != null, "#874 N7: BlacksiteVanillaMonsters still keeps its Capture record and Event kinds");
        var captures = (IDictionary)AccessTools.Field(bridge, "Captures").GetValue(null);

        var owned = new List<GameObject>();
        GameObject Make(string name, Vector3 at) { var go = new GameObject(name); owned.Add(go); go.transform.position = at; return go; }
        var oldRound = StartOfRound.Instance;
        var oldManager = RoundManager.Instance;
        RoundManager manager = null;
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        EnemyAI dog = null;
        Lines.Clear(); Impacts.Clear(); Destinations.Clear(); fireAnimations = 0; fixtureWorld = null;
        try
        {
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#874 N7: fixture boundary " + prefix + " has no production method to stand in for");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteRifleGuardChecks), prefix));
            }
            foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
            {
                var method = AccessTools.Method(typeof(StartOfRound), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(Clock));
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon));
            Patch(AccessTools.Method(soldierType, "HoldForCombatAction"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "SetCombatDestination"), nameof(Destination));
            Patch(AccessTools.Method(soldierType, "FaceCombatPoint"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TriggerCombatFireAnimation"), nameof(FireAnimation));
            Patch(AccessTools.Method(soldierType, "GetFireEventDelay"), nameof(Delay));
            Patch(AccessTools.Method(soldierType, "PresentAuthoritativeShot"), nameof(Presented));
            Patch(AccessTools.Method(soldierType, "PresentMagazineStateNetworked"), nameof(Skip));
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(FixtureWorld));
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(CaptureLog));
            harmony.Patch(AccessTools.Method(soldierType, "GetCombatAimReadiness"), prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteRifleGuardChecks), nameof(ReadyAim)).MakeGenericMethod(readinessType)));

            // Layer 11 is the world the sight test and the cover search see (collidersAndRoomMaskAndDefault
            // here); the dog's body is on Enemies (19) and the squadmate's torso capsule on
            // EnemiesNotRendered (23), outside that mask exactly as in the game. Rounds see everything.
            var round = Make("RifleGuardRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            // #1293 R1: the pass looks at RoundManager.SpawnedEnemies; the dog joins it below.
            manager = oldManager;
            if (manager == null)
            {
                foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                {
                    var method = AccessTools.Method(typeof(RoundManager), name);
                    if (method != null) Patch(method, nameof(Skip));
                }
                manager = Make("RifleGuardRoundManager", Vector3.zero).AddComponent<FixtureRoundManager>();
                Singleton(typeof(RoundManager), manager);
            }
            if (manager.SpawnedEnemies == null) manager.SpawnedEnemies = new List<EnemyAI>();
            var ground = Make("RifleGuardGround", new Vector3(Base, -.1f, Base)); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(60f, .2f, 60f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(60f, .2f, 60f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(65f, 10f, 65f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "#874 N7: the rifle guard fixture bakes its ground");
            mesh = NavMesh.AddNavMeshData(data);

            EnemyAI Member(string name, int index, Vector3 at, byte equipment)
            {
                var go = Make(name, at);
                var member = (EnemyAI)go.AddComponent(soldierType);
                var net = go.GetComponent<NetworkObject>();
                if (net == null) net = go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(8700 + index));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(8700 + index));
                Set(member, "_index", index);
                var spawn = Get(member, "_spawnState");
                var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true);
                Set(state, "MemberIndex", index);
                Set(state, "Equipment", equipment);
                Set(spawn, "m_InternalValue", state);
                member.isOutside = true; member.isEnemyDead = false; member.stunNormalizedTimer = -1f;
                return member;
            }
            var rifle = Member("RifleGuard", 4, new Vector3(Base, 0f, Base), 2);
            Check(!(bool)Prop(rifle, "UsesBaton"), "#874 N7: the guard carries the rifle guard duty's rifle");
            var victim = Member("RifleGuardHeld", 2, new Vector3(Base + 1.8f, 0f, Base + 8.3f), 1);
            // #1293 R1: the guard's eyes are slot 0 of the table; the pass runs only for a member that
            // is set up to look (initialized, configured, combat-alive).
            AccessTools.Property(soldierType, "PerceptionSlot").SetValue(rifle, 0);
            Set(rifle, "_initialized", true);
            var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
            var worldClass = assembly.GetType(ns + "BlacksiteWorldClass", true);
            var perceive = AccessTools.Method(soldierType, "PerceiveServer");
            Check(perceive != null, "#1293 R1: the member's one perception pass is reachable");
            fixtureWorld = Activator.CreateInstance(worldType, true);
            // The guard's own eyes, this instant: the production pass for him alone.
            void Look() => perceive.Invoke(rifle, new object[] { fixtureWorld, Time.time });
            var torso = (CapsuleCollider)ensureBody.Invoke(null, new object[] { victim.gameObject,
                AccessTools.Field(bodyType, "ObjectName").GetRawConstantValue(),
                AccessTools.Field(bodyType, "Radius").GetRawConstantValue(),
                AccessTools.Field(bodyType, "Height").GetRawConstantValue(),
                AccessTools.Field(bodyType, "CenterY").GetRawConstantValue(), false });
            AccessTools.Method(bodyType, "AttachMarker").Invoke(null, new object[] { torso });
            Check(torso != null, "#874 N7: the held squadmate has the solid torso capsule a round stops on");
            void Axis(out Vector3 bottom, out Vector3 top)
            {
                Vector3 centre = torso.transform.TransformPoint(torso.center);
                Vector3 half = torso.transform.up * Mathf.Max(0f, torso.height * .5f - torso.radius);
                bottom = centre - half; top = centre + half;
            }

            dog = Make("RifleGuardDog", new Vector3(Base, 0f, Base + 8f)).AddComponent<FixtureDog>();
            var dogNet = dog.gameObject.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(dogNet, 8790UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(dog, 8790UL);
            dog.isOutside = true; dog.isEnemyDead = false; dog.stunNormalizedTimer = -1f; dog.enemyHP = 12;
            manager.SpawnedEnemies.Add(dog);
            dog.eye = Make("RifleGuardDogEye", dog.transform.position).transform;
            dog.eye.SetParent(dog.transform, true);
            dog.eye.localPosition = new Vector3(0f, .7f, .5f);
            GameObject Part(string name, Vector3 centre, Vector3 size)
            {
                var part = Make(name, dog.transform.position);
                part.transform.SetParent(dog.transform, true);
                part.layer = 19;
                var box = part.AddComponent<BoxCollider>(); box.center = centre; box.size = size;
                return part;
            }
            var body = Part("RifleGuardDogBody", new Vector3(0f, .45f, 0f), new Vector3(.8f, .9f, 1.4f));
            // ROUND_WITHHELD's captor: two flanks 0.26 m apart. The 0.14 m lane cast cannot pass between
            // them and a round's 0.09 m cone always does, so the lane clears on the captor and the round
            // flies on to whatever stands behind it - deterministically, whatever Random draws.
            var leftFlank = Part("RifleGuardDogLeftFlank", new Vector3(-.33f, .6f, 0f), new Vector3(.4f, 1.2f, .2f));
            var rightFlank = Part("RifleGuardDogRightFlank", new Vector3(.33f, .6f, 0f), new Vector3(.4f, 1.2f, .2f));
            leftFlank.SetActive(false); rightFlank.SetActive(false);

            object capture = Activator.CreateInstance(captureType, true);
            AccessTools.Field(captureType, "Soldier").SetValue(capture, victim);
            AccessTools.Field(captureType, "Kind").SetValue(capture, Enum.Parse(eventType, "DogGrab"));
            void Held(bool held) { if (held) captures[dog] = capture; else captures.Remove(dog); }

            object Controller()
            {
                var controller = Activator.CreateInstance(controllerType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { rifle }, null);
                Call(controller, "ConfigureServerLoadout");
                dog.enemyHP = 12;
                // #1293 R1: a scenario starts from an empty table; the guard's eyes fill it.
                Call(fixtureWorld, "Reset");
                return controller;
            }
            string State() => AccessTools.Field(snapshotType, "State").GetValue(Prop(rifle, "WeaponSnapshot")).ToString();
            int Magazine() => Convert.ToInt32(AccessTools.Field(snapshotType, "Magazine").GetValue(Prop(rifle, "WeaponSnapshot")));
            void Weapon(string state)
            {
                object written = AccessTools.Method(snapshotType, "CreateReady").Invoke(null, new object[] { 18, 0 });
                AccessTools.Field(snapshotType, "State").SetValue(written, Enum.Parse(weaponStateType, state));
                Set(Get(rifle, "_weaponState"), "m_InternalValue", written);
            }
            string Reason(object controller) => Get(controller, "_lastFireReadiness").ToString();
            void Think(object controller) { Look(); Call(controller, "EngageSelectedTarget"); }
            void Engage(object controller) { Look(); Call(controller, "EngageEnemy", dog); }
            void Place(Vector3 at)
            {
                Vector3 look = dog.transform.position - at; look.y = 0f;
                rifle.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look, Vector3.up));
                Physics.SyncTransforms();
            }
            string Decision() => Lines.LastOrDefault(l => l.StartsWith("[UAT][CombatDecision]", StringComparison.Ordinal)) ?? "no [UAT][CombatDecision] line";
            // Ramp and settle, each aged by exactly its own length; answers the seconds that stood for.
            float DriveToFire(object controller)
            {
                float elapsed = 0f;
                Think(controller);
                if (Reason(controller) == "Acquiring")
                {
                    var ramp = Get(controller, "_acquisition");
                    float required = (float)Get(ramp, "_requiredSeconds");
                    Set(ramp, "_beganAt", Time.time - required - .001f);
                    elapsed += required + .001f;
                    Think(controller);
                }
                if (Reason(controller) == "Settling")
                {
                    elapsed += (float)Get(controller, "_aimSettleUntil") - Time.time;
                    Set(controller, "_aimSettleUntil", Mathf.Max(1e-6f, Time.time - .001f));
                    Think(controller);
                }
                return elapsed;
            }
            // The rounds of the committed burst, released through the production FireShotEvent.
            void Fire(object controller)
            {
                for (int i = 0; i < 3 && State() == "FiringBurst"; i++) Call(controller, "FireShotEvent");
            }
            Check(Time.time >= .05f, $"#874 N7: the clock has advanced past the settle sentinel, Time.time={Time.time}");
            Physics.SyncTransforms();

            // ---- CAPTOR_CLEAR ---------------------------------------------------------------------
            Place(new Vector3(Base, 0f, Base));
            Held(true);
            var guard = Controller();
            Lines.Clear(); fireAnimations = 0;
            Engage(guard);
            DriveToFire(guard);
            Check(State() == "FiringBurst" && fireAnimations == 1 && (bool)Get(guard, "_hasCaptorShot"),
                "#874 N7 CAPTOR_CLEAR: a dog holding a squadmate 1.8 m beside its own line is shot - the #1011 A3 hold "
                + $"applies only when no line clears him: state={State()}, fireAnimations={fireAnimations}, "
                + $"captorShot={Get(guard, "_hasCaptorShot")}, reason={Reason(guard)}, last={Decision()}");
            Check(!Lines.Any(l => l.Contains("holdFire=ally-attached")),
                "#874 N7 CAPTOR_CLEAR: and says it is not holding: " + Decision());
            int loaded = Magazine();
            Impacts.Clear();
            Fire(guard);
            Check(Impacts.Count > 0 && Impacts.Contains("Enemy") && !Impacts.Contains("FriendlySuppressed")
                  && loaded - Magazine() == Impacts.Count,
                "#874 N7 CAPTOR_CLEAR: every round released reaches the dog and none stops on the squadmate: impacts="
                + string.Join(",", Impacts) + $", spent={loaded - Magazine()}");

            // ---- CAPTOR_BETWEEN -------------------------------------------------------------------
            // Held 5.5 m out on the guard's line: every sample on the dog - eye, torso, shin - lies
            // behind him, while a step of 2.4 m or more to either side clears him by ~0.75 m.
            victim.transform.position = new Vector3(Base, 0f, Base + 5.5f);
            Place(new Vector3(Base, 0f, Base));
            var holder = Controller();
            // The search clock is not due, so this is the fire gate alone.
            Set(holder, "_nextCoverSearchAt", Time.time + 30f);
            Lines.Clear(); fireAnimations = 0; Destinations.Clear();
            Engage(holder);
            DriveToFire(holder);
            Check(State() == "Ready" && fireAnimations == 0 && Reason(holder) == "FriendlyLane" && !(bool)Get(holder, "_hasCaptorShot"),
                "#874 N7 CAPTOR_BETWEEN: with the squadmate held on every line to the dog the guard holds under FriendlyLane: "
                + $"state={State()}, fireAnimations={fireAnimations}, reason={Reason(holder)}, captorShot={Get(holder, "_hasCaptorShot")}");
            Check(Decision().Contains("holdFire=ally-attached"), "#874 N7 CAPTOR_BETWEEN: and names the hold: " + Decision());
            Vector3 muzzleOffset = (Vector3)Prop(rifle, "CombatMuzzlePosition") - rifle.transform.position;
            Set(holder, "_nextCoverSearchAt", 0f);
            Think(holder);
            Check(Destinations.Count == 1 && (float)Get(holder, "_repositionCommittedUntil") > Time.time,
                "#874 N7 CAPTOR_BETWEEN: on the first due search he moves for a line - a captor with no clear line is a "
                + $"blocked lane from its first think, not after the lane grace: reason={Reason(holder)}, "
                + $"destinations={Destinations.Count}, committedUntil={Get(holder, "_repositionCommittedUntil")}, now={Time.time}");
            Vector3 vantage = Destinations[0];
            float shotRange = Constant(controllerType, "MaximumShotRange");
            float torsoHeight = Constant(soldierType, "EnemyTorsoSampleHeight");
            float shinHeight = Constant(sightType, "ShinSampleHeight");
            Axis(out Vector3 heldBottom, out Vector3 heldTop);
            float clearance = new[] { dog.eye.position, dog.transform.position + Vector3.up * torsoHeight, dog.transform.position + Vector3.up * shinHeight }
                .Max(sample => FlightGap(vantage + muzzleOffset, sample, shotRange, heldBottom, heldTop));
            Check(clearance > torso.radius + .14f,
                "#874 N7 CAPTOR_BETWEEN: and the spot he moves to has a line to the dog whose whole flight passes the held "
                + $"squadmate by more than his torso radius plus the lane radius: vantage={vantage.ToString("0.00")}, "
                + $"clearance={clearance:0.00}, needed>{torso.radius + .14f:0.00}");
            Place(vantage);
            Lines.Clear(); fireAnimations = 0;
            DriveToFire(holder);
            Check(State() == "FiringBurst" && fireAnimations == 1 && (bool)Get(holder, "_hasCaptorShot"),
                $"#874 N7 CAPTOR_BETWEEN: from there he fires at the dog: state={State()}, reason={Reason(holder)}, last={Decision()}");
            loaded = Magazine();
            Impacts.Clear();
            Fire(holder);
            Check(Impacts.Contains("Enemy") && !Impacts.Contains("FriendlySuppressed") && loaded - Magazine() == Impacts.Count,
                "#874 N7 CAPTOR_BETWEEN: and no round stops on the squadmate: impacts=" + string.Join(",", Impacts));

            // ---- ROUND_WITHHELD -------------------------------------------------------------------
            body.SetActive(false); leftFlank.SetActive(true); rightFlank.SetActive(true);
            dog.eye.localPosition = new Vector3(0f, .7f, 0f);
            victim.transform.position = new Vector3(Base, 0f, Base + 9.2f);
            Place(new Vector3(Base, 0f, Base));
            var burst = Controller();
            // The dog turned its catch into the line after the decision: the round is committed on a
            // captor whose decision found no clear line - the per-round resolution is all that is left.
            Set(burst, "_enemyTarget", dog);
            void Commit() { Weapon("FiringBurst"); Set(burst, "_burstSize", 1); Set(burst, "_shotsRemaining", 1); }
            Commit();
            loaded = Magazine();
            Impacts.Clear();
            Call(burst, "FireShotEvent");
            Check(Impacts.Count == 0 && Magazine() == loaded && State() == "Recovering" && Reason(burst) == "FriendlyLane",
                "#874 N7 ROUND_WITHHELD: a round at a captor that would stop on the squadmate behind it is not fired - no "
                + $"tracer, no magazine: impacts={string.Join(",", Impacts)}, spent={loaded - Magazine()}, state={State()}, reason={Reason(burst)}");
            Held(false);
            Commit();
            Impacts.Clear();
            Call(burst, "FireShotEvent");
            Check(Impacts.Count == 1 && Impacts[0] == "FriendlySuppressed" && Magazine() == loaded - 1,
                "#874 N7 ROUND_WITHHELD (control): the same geometry without a capture fires, and that round does stop on "
                + $"the squadmate - the line above was real: impacts={string.Join(",", Impacts)}, spent={loaded - Magazine()}");
            leftFlank.SetActive(false); rightFlank.SetActive(false); body.SetActive(true);

            // ---- NEAR_THREAT ----------------------------------------------------------------------
            // Outside, the dog 9 m away behind a 2.6 m wall 3.8 m wide. The cover score's favourite
            // (3.3 m to the side: body covered, shoulder-step peek clear) is blind from the member's
            // own eye; 4.2 m to the side sees past the wall.
            victim.transform.position = new Vector3(Base + 20f, 0f, Base - 20f);
            dog.transform.position = new Vector3(Base, 0f, Base + 9f);
            var wall = Make("RifleGuardWall", new Vector3(Base, 1.3f, Base + 4f)); wall.layer = 11;
            wall.AddComponent<BoxCollider>().size = new Vector3(3.8f, 2.6f, .2f);
            Place(new Vector3(Base, 0f, Base));
            var watch = Controller();
            Set(watch, "_nextCoverSearchAt", Time.time + 30f);
            Lines.Clear(); fireAnimations = 0; Destinations.Clear();
            // #1293 R1: seen by his own eyes 2 s ago - inside the squad table's 14 s decay, past the
            // 0.35 s sight grace (it was the controller's own 4 s memory and 0.8 s grace).
            AccessTools.Method(worldType, "Saw").Invoke(fixtureWorld, new object[] { dog.NetworkObjectId, dog,
                Enum.Parse(worldClass, "Monster"), dog.transform.position, true, rifle.NetworkObjectId, 0, Time.time - 2f });
            Engage(watch);
            Think(watch);
            Check(Reason(watch) == "LostSight",
                "#874 N7 NEAR_THREAT: a guard that cannot see the dog reports LostSight, not Acquiring (round 1 log 4903, "
                + $"4936: Acquiring with unseen=2.72 s): reason={Reason(watch)}, last={Decision()}");
            Set(watch, "_nextCoverSearchAt", 0f);
            Think(watch);
            Check(Destinations.Count == 1,
                $"#874 N7 NEAR_THREAT: lost sight moves him: destinations={Destinations.Count}, reason={Reason(watch)}");
            int world = 1 << 11;
            Vector3 dogEye = dog.eye.position;
            Vector3 lineSpot = Destinations[0];
            Check(!Physics.Linecast(lineSpot + muzzleOffset, dogEye, world, QueryTriggerInteraction.Ignore)
                  && !Physics.Linecast(lineSpot + Vector3.up * (muzzleOffset.y), dogEye, world, QueryTriggerInteraction.Ignore),
                "#874 N7 NEAR_THREAT: and only to a spot he can see the dog from; the cover score alone picks the covered "
                + $"one beside the wall and he stands there blind (round 1 log 5449, unseen=9.81 s at 8.8 m): destination={lineSpot.ToString("0.00")}");
            // An early arrival: the move was bounded to 2 s more and he is already standing on its end,
            // blind. The search is due now, not at the deadline plus CoverSearchInterval.
            Set(watch, "_repositionDestination", rifle.transform.position);
            Set(watch, "_repositionCommittedUntil", Time.time + 2f);
            Set(watch, "_nextCoverSearchAt", Time.time + 3.45f);
            Destinations.Clear();
            Think(watch);
            Check(Destinations.Count == 1,
                "#874 N7 NEAR_THREAT: an early arrival searches again at once rather than standing blind to the deadline "
                + $"plus the search interval (round 1 log 4933-5191: 3.3 s): destinations={Destinations.Count}, reason={Reason(watch)}");
            Place(Destinations[0]);
            Lines.Clear(); fireAnimations = 0;
            float elapsed = DriveToFire(watch);
            float budget = Constant(tuningType, "MaxAcquisitionRampSeconds") + Constant(controllerType, "AimSettleSeconds");
            Check(State() == "FiringBurst" && fireAnimations == 1 && elapsed <= budget + .01f,
                $"#874 N7 NEAR_THREAT: from the spot with a line he fires within ramp + settle of arriving ({budget:0.00} s): "
                + $"state={State()}, reason={Reason(watch)}, simulated={elapsed:0.00} s, last={Decision()}");
            wall.SetActive(false);

            // A dog in sight 15 m out - inside the rifle's 16 m but past the 14 m band ceiling.
            dog.transform.position = new Vector3(Base, 0f, Base + 15f);
            Place(new Vector3(Base, 0f, Base));
            var far = Controller();
            Lines.Clear(); fireAnimations = 0; Destinations.Clear();
            Engage(far);
            DriveToFire(far);
            Check(State() == "FiringBurst" && fireAnimations == 1 && Destinations.Count == 0,
                "#874 N7 NEAR_THREAT: a dog he can see and reach at 15 m is shot from where he stands, not walked to "
                + $"(round 1 log 4539 -> 4576): state={State()}, destinations={Destinations.Count}, reason={Reason(far)}");

            Debug.Log("PASS rifle guards (#874 N7): captor shot clear of the held squadmate; hold and move for a line when none clears; "
                + "rounds that would stop on him withheld; blind guard reports LostSight, moves only to a line, searches on early "
                + $"arrival and fires within {budget:0.00} s of arriving; visible dog at 15 m shot, not approached.");
        }
        finally
        {
            if (dog != null) { captures.Remove(dog); if (manager != null) manager.SpawnedEnemies?.Remove(dog); }
            Singleton(typeof(RoundManager), oldManager);
            fixtureWorld = null;
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            foreach (var go in owned) if (go != null) Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            harmony.UnpatchSelf();
            Lines.Clear(); Impacts.Clear(); Destinations.Clear(); fireAnimations = 0;
        }
    }
}
