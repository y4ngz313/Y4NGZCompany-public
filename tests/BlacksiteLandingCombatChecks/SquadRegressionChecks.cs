using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S11 U2. Two v14 systems that silently disabled themselves, plus the mission cover ring
// that never covered, against the compiled combat controller, the compiled EngageBaton, the
// compiled DetectNoise and the compiled cover scorer.
//
//  W1 BlacksiteCombatController.SelectTarget wrote _targetStickyUntil BEFORE the `if (same)
//     return;`, so re-selecting the same contact on every 0.14 s think refreshed the 3 s
//     commitment for as long as the contact was held and the +80 swap margin never lapsed.
//  W3 A squad's own footsteps (12 m) and gunfire (24-32 m) reach squadmates' DetectNoise, which
//     stamped _lastStimulusTime - the exact clock the player-hearing branch gates on at 0.8 s. A
//     moving or firing squad deafened itself to players.
//  I6 The mission cover ring scored a slot by ONE linecast and penalised a blocked sightline +12,
//     so the ring preferred standing in the open. The proven peek-cover scorer already existed in
//     TryFindBoundedCombatPosition.
//
// I8 (RegroupOutnumbered never counting players) is pinned Unity-free in
// tests/BlacksiteBehaviourRegression, because the rule it broke is a pure policy.
//
// Honest limits, the ones the neighbouring fixtures already declare:
//  - The headless editor run is one synchronous frame, so Time.time never advances. Every elapsed
//    interval is expressed the way the runtime stores it: by writing the clock field the runtime
//    would have written that long ago (RifleTargetChecks' pattern), and the server clock the baton
//    reads is this fixture's (CombatVetoChecks' pattern).
//  - Acquisition is a fixture boundary in W3: sight (EvaluatePlayerSight) and CanHearPlayer are
//    supplied, because ReactiveChecks and SightChecks own those. What is under test is the CLOCK
//    the hearing branch gates on, which is the whole of W3. #1293 R1: that branch is the member's
//    look in the squad perception pass (PerceiveServer), run here once on a fixture-owned table.
//  - Vanilla noise dispatch is a fixture boundary: RoundManager.PlayAudibleNoise is replaced by a
//    forwarder to the listening member, so the production emitter, the production squad-noise
//    marking and the production DetectNoise are all real IL.
//
// Failures are recorded through BlacksiteCombatVetoChecks' deferred ledger so one baseline run
// records every case rather than aborting on the first.
public static class BlacksiteSquadRegressionChecks
{
    private static double clock;
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static readonly List<string> lines = new List<string>();
    private static readonly HashSet<EnemyAI> blind = new HashSet<EnemyAI>();
    private static readonly HashSet<PlayerControllerB> carriers = new HashSet<PlayerControllerB>();
    private static readonly List<string> reactions = new List<string>();
    private static readonly List<string> audible = new List<string>();
    private static EnemyAI noiseListener;
    private static bool captureReactions;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool NoSmartPath(ref bool __result) { __result = false; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool Capture(string area, string message)
    { lines.Add("[UAT][" + area + "] " + message); return false; }
    private static bool Sight(EnemyAI __instance, ref bool __result)
    { __result = !blind.Contains(__instance); return false; }
    // #1293 R1: the pass's player sight test, answered "not seen" (out dot NaN, out rays none).
    private static bool Unseen(object[] __args, ref bool __result)
    { __args[4] = float.NaN; __args[5] = "none"; __result = false; return false; }
    private static bool Carrier(PlayerControllerB player, ref bool __result)
    { __result = player != null && carriers.Contains(player); return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);

    // Vanilla noise dispatch, replaced by a forwarder to the one listening member. It runs INSIDE
    // whatever squad-noise marking the production emitter wrapped it in, which is exactly the fact
    // W3 is about.
    private static bool AudibleNoise(Vector3 noisePosition, float noiseRange, float noiseLoudness)
    {
        audible.Add($"pos={noisePosition.ToString("0.00")} range={noiseRange:0.0} loudness={noiseLoudness:0.00}");
        if (noiseListener != null && Vector3.Distance(noiseListener.transform.position, noisePosition) <= noiseRange)
        {
            AccessTools.Method(noiseListener.GetType(), "DetectNoise")
                .Invoke(noiseListener, new object[] { noisePosition, noiseLoudness, 0, 0 });
        }
        return false;
    }

    // Phase 2 of W3 records what the hearing branch ASKED for instead of letting the reaction run,
    // so the 1.5 s Noise reaction debounce (a different throttle entirely) cannot mask the result.
    // #1293 R1: the pass's hearing writes the Heard row only when the reaction is actually taken
    // (it stamps _lastStimulusTime), so that sub-case records AND runs it (runReactions); the
    // debounce is cleared by ResetClocks before it.
    private static bool runReactions;
    private static bool RecordReaction(object[] __args)
    {
        if (!captureReactions) return true;
        reactions.Add(__args[0] + "@" + ((Vector3)__args[1]).ToString("0.00"));
        return runReactions;
    }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static void Record(bool ok, string failure) => BlacksiteCombatVetoChecks.Record(ok, failure);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static float Constant(Type owner, string name, float fallback)
    {
        var field = AccessTools.Field(owner, name);
        return field == null || field.FieldType != typeof(float) ? fallback : (float)field.GetValue(null);
    }
    private static float FieldOr(object target, string name, float fallback)
    {
        var field = AccessTools.Field(target.GetType(), name);
        return field == null ? fallback : Convert.ToSingle(field.GetValue(target));
    }
    private static double DoubleOr(object target, string name, double fallback)
    {
        var field = AccessTools.Field(target.GetType(), name);
        return field == null ? fallback : Convert.ToDouble(field.GetValue(target));
    }

    private const float Think = .14f, Base = 1400f;

    public static void Run(Assembly assembly, Harmony parent)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var targetingType = assembly.GetType(ns + "BlacksiteMonsterTargeting", true);
        var vanillaType = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var registryType = assembly.GetType(ns + "BlacksiteMonsterCombatAdapterRegistry", true);
        var batonPhaseType = assembly.GetType(ns + "BlacksiteBatonPhase", true);
        var reactionKindType = assembly.GetType(ns + "BlacksiteSoldierReactionKind", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);
        var spawnStateType = assembly.GetType(ns + "BlacksiteSoldierSpawnState", true);
        var weaponSnapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);

        // The commitment and the margin the sticky clock is made of. Absent members degrade to the
        // documented values so the reproduction fails on BEHAVIOUR, never on a missing member.
        float stickSeconds = Constant(combatType, "TargetStickSeconds", 3f);
        int swapMargin = 80;
        var marginField = AccessTools.Field(policyType, "TargetSwapMargin");
        if (marginField != null && marginField.FieldType == typeof(int)) swapMargin = (int)marginField.GetValue(null);

        var harmony = new Harmony(parent.Id + ".squadregressions");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        PlayerControllerB[] savedPlayers = savedRound != null ? savedRound.allPlayerScripts : null;
        clock = 6000d;
        lines.Clear(); owned.Clear(); blind.Clear(); carriers.Clear();
        reactions.Clear(); audible.Clear(); noiseListener = null; captureReactions = false;

        float openSlot = float.NaN, coveredSlot = float.NaN;
        bool stickyHeld = false, lapsedSwap = false, swingLockHeld = false;
        float playerClockAge = 0f;
        int footstepReactions = -1;
        bool walkerHeard = false;
        try
        {
            void Patch(MethodBase method, string prefix)
            { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteSquadRegressionChecks), prefix)); }

            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
                Patch(AccessTools.Method(typeof(PlayerControllerB), lifecycle), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(Clock));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PublishCombatFormationSlot"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "HasCombatLineOfSight"), nameof(Sight));
            Patch(AccessTools.Method(soldierType, "IsConfirmedDriveCarrier"), nameof(Carrier));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(Capture));
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), nameof(NoSmartPath));
            foreach (var replicated in new[] { snapshotType, spawnStateType, weaponSnapshotType })
                harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(replicated), "Value"),
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteSquadRegressionChecks), nameof(WriteVariable)).MakeGenericMethod(replicated)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                Patch(startup, nameof(Skip));
            if (RoundManager.Instance == null)
            { var host = new GameObject("SquadRegressionRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("SquadRegressionStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;
            RoundManager.Instance.SpawnedEnemies = new List<EnemyAI>();

            GameObject Solid(string name, Vector3 center, Vector3 size)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name; go.layer = 0; go.transform.position = center;
                go.transform.localScale = size; owned.Add(go); return go;
            }
            Solid("SquadRegressionGround", new Vector3(Base, -.1f, Base + 6f), new Vector3(40, .2f, 60));
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            data = NavMeshBuilder.BuildNavMeshData(settings,
                new List<NavMeshBuildSource> { new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(Base, -.1f, Base + 6f), Quaternion.identity, Vector3.one),
                    size = new Vector3(40, .2f, 60), area = 0 } },
                new Bounds(new Vector3(Base, 3, Base + 6f), new Vector3(60, 30, 80)), Vector3.zero, Quaternion.identity);
            Check(data != null, "the squad regression fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);

            PlayerControllerB Contact(string name, Vector3 at, bool body)
            {
                var root = new GameObject(name); owned.Add(root); root.layer = 0;
                var made = root.AddComponent<FixturePlayer>();
                if (body)
                { var capsule = root.AddComponent<CapsuleCollider>(); capsule.radius = .5f; capsule.height = 2f; capsule.center = Vector3.up; }
                made.isInsideFactory = false; made.isPlayerControlled = true; made.isPlayerDead = false;
                made.transform.position = at;
                return made;
            }

            EnemyAI Member(string name, int index, ulong id, Vector3 at, byte equipment, bool agentBound)
            {
                var go = new GameObject(name); owned.Add(go);
                go.transform.position = at;
                var made = (EnemyAI)go.AddComponent(soldierType);
                if (agentBound)
                {
                    var navAgent = go.AddComponent<NavMeshAgent>();
                    navAgent.radius = .45f; navAgent.height = 2.65f; navAgent.acceleration = 18f; navAgent.angularSpeed = 270f;
                    navAgent.autoBraking = true; navAgent.updatePosition = true; navAgent.updateRotation = false;
                    made.agent = navAgent;
                    Call(Prop(made, "Navigator"), "Bind", navAgent);
                }
                var net = go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(made, id);
                Set(made, "_index", index);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(made) == null) field.SetValue(made, new NavMeshPath());
                var spawn = Get(made, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index); Set(state, "Equipment", equipment);
                Set(spawn, "m_InternalValue", state);
                var visual = new GameObject(name + "BatonStub"); owned.Add(visual); visual.transform.SetParent(go.transform, false);
                Set(made, "_batonModel", visual);
                Set(made, "_initialized", true);
                made.isOutside = true; made.isEnemyDead = false;
                if (agentBound)
                {
                    made.agent.Warp(go.transform.position);
                    Call(Prop(made, "Navigator"), "ApplySpawnMovement");
                }
                return made;
            }

            object Controller(EnemyAI member)
            {
                object made = Activator.CreateInstance(combatType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { member }, null);
                Set(member, "_combatController", made);
                return made;
            }

            // ================= W1: the sticky target commitment actually lapses =================
            // The clock is Time.time, which cannot advance inside one headless call, so an elapsed
            // commitment is expressed the way the runtime stores it: by writing the deadline the
            // runtime would have written three seconds ago.
            {
                var member = Member("StickyMember", 0, 9411UL, new Vector3(Base - 15f, 0, Base), 1, true);
                var controller = Controller(member);
                var held = Contact("StickyHeldContact", new Vector3(Base - 15f, 0, Base + 8f), false);
                var closer = Contact("StickyCloserContact", new Vector3(Base - 15f, 0, Base + 4f), false);
                var select = AccessTools.Method(combatType, "SelectTarget");
                Check(select != null, "the combat controller still arbitrates targets through SelectTarget");
                object Target() => Get(controller, "_playerTarget");
                float Deadline() => (float)Get(controller, "_targetStickyUntil");

                Call(controller, "Reset");
                select.Invoke(controller, new object[] { held, null, false });
                Check(ReferenceEquals(Target(), held), "the first selection takes the contact it was offered");
                Check(Deadline() > Time.time, $"the first selection arms the {stickSeconds:0.00} s commitment, deadline={Deadline() - Time.time:0.00} s away");

                // The commitment has run out. Re-selecting the SAME contact on the next 0.14 s
                // think must not extend it: that write is W1.
                Set(controller, "_targetStickyUntil", Time.time - .01f);
                select.Invoke(controller, new object[] { held, null, false });
                stickyHeld = Deadline() <= Time.time;
                Record(stickyHeld,
                    "a lapsed target commitment must not be re-armed by re-selecting the same contact on the next "
                    + $"{Think:0.00} s think: deadline={Deadline() - Time.time:0.00} s from now, commitment={stickSeconds:0.00} s");

                // and the ordinary candidate that the +80 margin refused while the commitment stood
                // is taken on the first think after it lapses.
                select.Invoke(controller, new object[] { closer, null, false });
                lapsedSwap = ReferenceEquals(Target(), closer);
                Record(lapsedSwap,
                    "once the commitment has lapsed, an ordinary candidate inside the "
                    + $"+{swapMargin} swap margin is taken on the very next think: target="
                    + (ReferenceEquals(Target(), held) ? "still the held contact" : ReferenceEquals(Target(), closer) ? "the closer contact" : "none"));

                // Positive controls, green before and after: a LIVE commitment still refuses an
                // ordinary swap, and still yields to one that clears the margin.
                Call(controller, "Reset");
                select.Invoke(controller, new object[] { held, null, false });
                select.Invoke(controller, new object[] { closer, null, false });
                Check(ReferenceEquals(Target(), held),
                    "a live commitment still refuses an ordinary swap, which is the whole point of the clock");
                carriers.Add(closer);
                select.Invoke(controller, new object[] { closer, null, false });
                Check(ReferenceEquals(Target(), closer),
                    $"a candidate clearing the +{swapMargin} margin (a confirmed drive carrier, 500 against 220) still takes the selection immediately");
                carriers.Clear();

                // S10.1's swing lock does not read this clock at all: it is gated on
                // BatonSwingInFlight and the immediate-attacker score. With the commitment expired
                // and the phase in Swing, an ordinary contact is still refused and deferred.
                Call(controller, "Reset");
                select.Invoke(controller, new object[] { held, null, false });
                Set(controller, "_targetStickyUntil", Time.time - .01f);
                var baton = Get(member, "_baton");
                var batonState = Prop(baton, "Value");
                Set(batonState, "Phase", Enum.Parse(batonPhaseType, "Swing"));
                Set(batonState, "Started", clock);
                Set(baton, "m_InternalValue", batonState);
                Check((bool)Prop(member, "BatonSwingInFlight"), "the swing-lock case actually has a swing in flight");
                lines.Clear();
                select.Invoke(controller, new object[] { closer, null, false });
                swingLockHeld = ReferenceEquals(Target(), held)
                    && lines.Any(l => l.Contains("target locked through swing"));
                Record(swingLockHeld,
                    "S10.1's swing lock survives the sticky fix untouched - it is gated on BatonSwingInFlight and the "
                    + "immediate-attacker score, never on the commitment clock: target="
                    + (ReferenceEquals(Target(), held) ? "held" : "swapped mid-arc")
                    + ", lines=" + (lines.Count == 0 ? "none" : string.Join("/", lines)));
                Set(batonState, "Phase", Enum.Parse(batonPhaseType, "Ready"));
                Set(baton, "m_InternalValue", batonState);
                Call(controller, "Reset");
            }

            // ============ W3 / #1233 S8: a squad's own noise is not a stimulus ============
            // #874 S11 U2 had put a squadmate's footstep and gunfire on a second clock so the
            // player-hearing gate stayed open; #1233 S8 deletes the reaction outright. The row now
            // proves three things through the production emitters: (1) the noise still goes out
            // through RoundManager.PlayAudibleNoise, which is what every vanilla monster hears; (2) a
            // squadmate hearing it reacts to nothing - no stimulus clock, no replicated reaction, no
            // [UAT][Reaction] line, no ReactToStimulusServer call at all; (3) a player-shaped noise,
            // direct or relayed by the director, still reacts, and the member still hears a player.
            {
                var walker = Member("NoiseWalker", 0, 9413UL, new Vector3(Base + 15f, 0, Base + 14f), 1, true);
                var listener = Member("NoiseListener", 1, 9414UL, new Vector3(Base + 15f, 0, Base + 18f), 2, true);
                Controller(walker); Controller(listener);
                noiseListener = listener;
                var player = Contact("NoiseWalkingPlayer", new Vector3(Base + 15f, 0, Base + 24f), false);
                StartOfRound.Instance.allPlayerScripts = new[] { player };
                harmony.Patch(AccessTools.Method(typeof(RoundManager), "PlayAudibleNoise"),
                    prefix: new HarmonyMethod(typeof(BlacksiteSquadRegressionChecks), nameof(AudibleNoise)));
                Patch(AccessTools.Method(soldierType, "ReactToStimulusServer"), nameof(RecordReaction));

                var stimulusField = AccessTools.Field(soldierType, "_lastStimulusTime");
                Check(stimulusField != null, "the player-hearing branch still gates on a stimulus clock");
                Check(AccessTools.Field(soldierType, "_lastSquadNoiseTime") == null,
                    "#1233 S8 deleted the squad's own-noise clock; a second stimulus channel is back");
                ushort Sequence() => (ushort)Get(Prop(Get(listener, "_spawnState"), "Value"), "ReactionSequence");
                void ResetClocks()
                {
                    stimulusField.SetValue(listener, float.NegativeInfinity);
                    // Time.time cannot advance headlessly, so the 1.5 s Noise reaction debounce is
                    // cleared between sub-cases rather than waited out.
                    var cooldown = Get(listener, "_reactionCooldown");
                    var reset = AccessTools.Method(cooldown.GetType(), "Clear");
                    Check(reset != null, "the reaction debounce can still be cleared between fixture sub-cases");
                    reset.Invoke(cooldown, null);
                }

                // Positive control, green before and after: a noise with no squad emitter behind it
                // is a player-shaped stimulus and still stamps the player-hearing clock.
                ResetClocks(); audible.Clear();
                AccessTools.Method(soldierType, "DetectNoise").Invoke(listener,
                    new object[] { listener.transform.position + Vector3.right * 3f, .8f, 0, 0 });
                Check((float)stimulusField.GetValue(listener) > float.NegativeInfinity,
                    "an unattributed noise still stamps the player-hearing clock: that channel is untouched");

                // A squadmate walks two metres away. Its footstep goes out through the production
                // emitter and reaches this member's production DetectNoise.
                ResetClocks(); audible.Clear(); lines.Clear(); reactions.Clear();
                walker.transform.position = listener.transform.position + Vector3.forward * 2f;
                Set(walker, "_nextFootstepNoiseAt", Time.time - 1f);
                Physics.SyncTransforms();
                ushort before = Sequence();
                captureReactions = true;
                AccessTools.Method(soldierType, "EmitFootstepNoise").Invoke(walker, null);
                captureReactions = false;
                Check(audible.Count == 1, "the squadmate's production footstep emitter announced exactly one noise to the vanilla listeners, was " + audible.Count);
                playerClockAge = Time.time - (float)stimulusField.GetValue(listener);
                footstepReactions = reactions.Count;
                Record(float.IsInfinity(playerClockAge) && footstepReactions == 0 && Sequence() == before
                        && !lines.Any(l => l.StartsWith("[UAT][Reaction]", StringComparison.Ordinal)),
                    "a squadmate's own footstep must be no stimulus at all: clock="
                    + (float.IsInfinity(playerClockAge) ? "open" : $"{playerClockAge:0.00} s") + $", reactionsAsked={footstepReactions}, "
                    + $"replicatedSequence={before}->{Sequence()}, reactionLines={lines.Count(l => l.StartsWith("[UAT][Reaction]", StringComparison.Ordinal))} after one squad footstep at 2.00 m");

                // #1283 S7a: a rider takes no steps. The same walker, stowed aboard the inbound aircraft
                // (not yet configured) and then boarded for the flight home (the replicated Boarded pose
                // flag), is carried by the hull, and the production emitter announces nothing for him.
                // The positive control is the one noise above, from the same walker on the ground.
                byte boardedFlag = Convert.ToByte(AccessTools.Field(soldierType, "BoardedPoseFlag").GetRawConstantValue());
                var walkerSpawn = Get(walker, "_spawnState"); var walkerState = Prop(walkerSpawn, "Value");
                var walkerPose = Get(walker, "_poseFlags"); byte heldPose = (byte)Prop(walkerPose, "Value");
                audible.Clear();
                Set(walkerState, "IsConfigured", false); Set(walkerSpawn, "m_InternalValue", walkerState);
                Set(walker, "_nextFootstepNoiseAt", Time.time - 1f);
                AccessTools.Method(soldierType, "EmitFootstepNoise").Invoke(walker, null);
                int stowedNoises = audible.Count;
                Set(walkerState, "IsConfigured", true); Set(walkerSpawn, "m_InternalValue", walkerState);
                Set(walkerPose, "m_InternalValue", (byte)(heldPose | boardedFlag));
                Set(walker, "_nextFootstepNoiseAt", Time.time - 1f);
                AccessTools.Method(soldierType, "EmitFootstepNoise").Invoke(walker, null);
                int boardedNoises = audible.Count - stowedNoises;
                Set(walkerPose, "m_InternalValue", heldPose);
                Record(stowedNoises == 0 && boardedNoises == 0,
                    $"#1283 S7a: a riding walker's production footstep emitter must announce nothing: stowed (un-configured)={stowedNoises}, boarded={boardedNoises} noises");

                // The director's relay of a PLAYER noise still reacts: this is the hop a squadmate's
                // own footstep no longer enters, and it is untouched for a genuine stimulus.
                ResetClocks();
                var relay = AccessTools.Method(soldierType, "ReceiveSquadStimulusFromDirector");
                Check(relay != null, "the squad director still relays a stimulus to the rest of the squad");
                relay.Invoke(listener, new object[] { Enum.Parse(reactionKindType, "Noise"), player.transform.position });
                Record((float)stimulusField.GetValue(listener) > float.NegativeInfinity,
                    "a player noise relayed by the director must still stamp the player-hearing clock: the relay is for genuine stimuli");

                // The same, through the gunfire origin at the fire path: one shot, 24 m of noise,
                // announced to the vanilla listeners and to nobody in the squad.
                ResetClocks(); audible.Clear(); reactions.Clear(); lines.Clear();
                Patch(AccessTools.Method(vanillaType, "Authority"), nameof(True));
                Patch(AccessTools.Method(vanillaType, "Living"), nameof(True));
                Patch(AccessTools.Method(registryType, "IsServerAuthority"), nameof(False));
                Patch(AccessTools.Method(soldierType, "PresentAuthoritativeShot"), nameof(Skip));
                Patch(AccessTools.Method(soldierType, "HasCombatAimAlignment"), nameof(True));
                Patch(AccessTools.Method(soldierType, "TriggerCombatFireAnimation"), nameof(Skip));
                Patch(AccessTools.Method(combatType, "ApplyShotDamage"), nameof(Skip));
                var gunner = Member("NoiseGunner", 2, 9415UL, listener.transform.position + Vector3.forward * 3f, 2, true);
                var gunnerController = Controller(gunner);
                var weaponVariable = Get(gunner, "_weaponState");
                object ready = AccessTools.Method(weaponSnapshotType, "CreateReady").Invoke(null, new object[] { 18, 0 });
                AccessTools.Field(weaponSnapshotType, "State").SetValue(ready, Enum.Parse(weaponStateType, "FiringBurst"));
                AccessTools.Field(weaponVariable.GetType(), "m_InternalValue").SetValue(weaponVariable, ready);
                Set(gunnerController, "_burstSize", 1);
                Set(gunnerController, "_shotsRemaining", 1);
                Set(gunnerController, "_playerTarget", player);
                Set(gunnerController, "_lastPlayerContact", player);
                before = Sequence();
                captureReactions = true;
                Call(gunnerController, "FireShotEvent");
                captureReactions = false;
                float gunfirePlayerAge = Time.time - (float)stimulusField.GetValue(listener);
                Debug.Log($"S8_SQUAD_SELF_NOISE footstepGate={(float.IsInfinity(playerClockAge) ? "open" : playerClockAge.ToString("0.00"))} "
                    + $"footstepReactions={footstepReactions} gunfireNoises={audible.Count} gunfireReactions={reactions.Count} "
                    + $"gunfireGate={(float.IsInfinity(gunfirePlayerAge) ? "open" : gunfirePlayerAge.ToString("0.00"))}");
                Record(audible.Count > 0,
                    "the gunfire half must actually fire the shot it is measuring, and the vanilla listeners must still hear it: audible noises=" + audible.Count);
                Record(float.IsInfinity(gunfirePlayerAge) && reactions.Count == 0 && Sequence() == before,
                    "a squadmate's own gunfire must be no stimulus at all: clock="
                    + (float.IsInfinity(gunfirePlayerAge) ? "open" : $"{gunfirePlayerAge:0.00} s") + $", reactionsAsked={reactions.Count}, "
                    + $"replicatedSequence={before}->{Sequence()} after one shot at 3.00 m");

                // The outcome the deletion serves: the same member, with a squadmate's noise just
                // behind it, still hears a player walking six metres away.
                // #1293 R1: hearing is the member's look in the squad perception pass, so the pass is
                // what runs: PerceiveServer on a fixture-owned table, the player not in sight.
                Patch(AccessTools.Method(soldierType, "EvaluatePlayerSight"), nameof(Unseen));
                Patch(AccessTools.Method(soldierType, "CanHearPlayer"), nameof(True));
                ResetClocks(); audible.Clear(); reactions.Clear();
                Set(walker, "_nextFootstepNoiseAt", Time.time - 1f);
                AccessTools.Method(soldierType, "EmitFootstepNoise").Invoke(walker, null);
                var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
                object world = Activator.CreateInstance(worldType, true);
                AccessTools.Property(soldierType, "PerceptionSlot").SetValue(listener, 0);
                captureReactions = true; runReactions = true;
                AccessTools.Method(soldierType, "PerceiveServer").Invoke(listener, new object[] { world, Time.time });
                captureReactions = false; runReactions = false;
                object[] heardRow = { player.NetworkObjectId, null };
                bool rowHeld = (bool)AccessTools.Method(worldType, "TryGet").Invoke(world, heardRow);
                string rowState = rowHeld ? Get(heardRow[1], "Class") + "/" + Get(heardRow[1], "Source") : "none";
                Record(rowState == "Player/Heard",
                    "#1293 R1: the player the pass heard and did not see stands in the squad table as a Heard Player row, row=" + rowState);
                walkerHeard = reactions.Any(r => r.StartsWith("Noise@", StringComparison.Ordinal));
                Debug.Log($"S8_WALKER_STILL_HEARD reactions={(reactions.Count == 0 ? "none" : string.Join("/", reactions))} "
                    + $"distance={Vector3.Distance(listener.transform.position, player.transform.position):0.00}");
                Record(walkerHeard,
                    "a squad that has just made its own noise still hears a player walking "
                    + $"{Vector3.Distance(listener.transform.position, player.transform.position):0.00} m away: reactions="
                    + (reactions.Count == 0 ? "none" : string.Join("/", reactions)));
                blind.Clear();
                noiseListener = null;
                StartOfRound.Instance.allPlayerScripts = savedPlayers;
            }

            // ============ I6: a cover slot behind geometry outscores an open one ============
            // The scorer under test is the one TryFindBoundedCombatPosition already uses. Where it
            // has not been shared yet the fixture reproduces the ring's own single-linecast score
            // instead, so this case fails on the RANKING rather than on a missing member.
            {
                Vector3 center = new Vector3(Base + 8f, 0, Base + 30f);
                Vector3 targetPoint = center + Vector3.up * 1.2f;
                Vector3 open = center + Vector3.forward * 2.07f;
                Vector3 covered = center + Vector3.back * 2.07f;
                // A corner, which is what cover is: a 2 m slab between the covered slot and the
                // contact whose edge sits 0.35 m to one side of that slot's sight line. The body at
                // 1.25 m is behind it; a 0.72 m step to that side is not. The open slot on the far
                // side of the contact has nothing in front of it at all.
                var crate = Solid("SquadRegressionCrate",
                    covered + Vector3.forward * .6f + Vector3.left * .65f + Vector3.up * .85f,
                    new Vector3(2f, 1.7f, .5f));
                Physics.SyncTransforms();
                var scorer = AccessTools.Method(combatType, "PeekCoverScore",
                    new[] { typeof(Vector3), typeof(Vector3), typeof(Vector3) });
                float bodyHeight = Constant(policyType, "CoverBodySampleHeight", 1.25f);
                float peekOffset = Constant(policyType, "CoverPeekOffset", .72f);
                float Score(Vector3 stance)
                {
                    Vector3 flat = targetPoint - stance; flat.y = 0f;
                    Vector3 lateral = Vector3.Cross(Vector3.up, flat.sqrMagnitude < .0001f ? Vector3.forward : flat.normalized);
                    lateral.y = 0f;
                    lateral = lateral.sqrMagnitude < .0001f ? Vector3.right : lateral.normalized;
                    if (scorer == null)
                    {
                        // The unchanged ring: one linecast from 1.6 m, +12 for a blocked sightline,
                        // expressed as a score so higher is still better.
                        bool sight = !Physics.Linecast(stance + Vector3.up * 1.6f, targetPoint,
                            StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore);
                        return sight ? 0f : -12f;
                    }
                    Vector3 body = stance + Vector3.up * bodyHeight;
                    return Mathf.Max(
                        (float)scorer.Invoke(null, new object[] { body, targetPoint, lateral * peekOffset }),
                        (float)scorer.Invoke(null, new object[] { body, targetPoint, -lateral * peekOffset }));
                }
                openSlot = Score(open);
                coveredSlot = Score(covered);
                Debug.Log($"S11U2_COVER_RING_PEEK openSlot={openSlot:0.00} coveredSlot={coveredSlot:0.00} "
                    + $"shared={(scorer != null)} bodyHeight={bodyHeight:0.00} peek={peekOffset:0.00}");
                Record(coveredSlot > openSlot,
                    "a mission cover slot whose body is behind a crate but whose peek is clear must outscore a slot standing "
                    + $"in the open: covered={coveredSlot:0.00}, open={openSlot:0.00}, "
                    + (scorer == null ? "the ring is still scoring one linecast at +12" : "shared peek-cover scorer"));
                Object.DestroyImmediate(crate); owned.Remove(crate);
                Physics.SyncTransforms();
            }

            Debug.Log($"PASS squad regressions W1 W3 I6 I8 (#874 S11 U2): a target commitment that has run its "
                + $"{stickSeconds:0.00} s is not re-armed by re-selecting the same contact on the next {Think:0.00} s think, so the "
                + $"+{swapMargin} swap margin lapses and an ordinary candidate is taken on the very next think, while a live "
                + $"commitment still refuses one and S10.1's swing lock still holds a contact through an arc "
                + $"(swingLock={swingLockHeld}); a squad's own footsteps and gunfire reach the vanilla listeners and are no "
                + $"stimulus to the squad (#1233 S8: footstepReactions={footstepReactions}), so a member whose squadmate has just walked and fired still hears a "
                + $"player walking 6.00 m away (heard={walkerHeard}); and a cover slot whose body is behind a crate with a clear "
                + $"peek outscores an open one on the shared peek-cover scorer ({coveredSlot:0.00} against {openSlot:0.00}). "
                + $"RegroupOutnumbered counting living players is pinned Unity-free in BlacksiteBehaviourRegression.");
        }
        finally
        {
            noiseListener = null; captureReactions = false; runReactions = false;
            blind.Clear(); carriers.Clear(); reactions.Clear(); audible.Clear(); lines.Clear();
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            foreach (var item in owned) if (item != null) Object.DestroyImmediate(item);
            owned.Clear();
            if (savedRound != null)
            { savedRound.collidersAndRoomMaskAndDefault = savedMask; savedRound.allPlayerScripts = savedPlayers; }
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            harmony.UnpatchSelf();
            Physics.SyncTransforms();
        }
    }
}
