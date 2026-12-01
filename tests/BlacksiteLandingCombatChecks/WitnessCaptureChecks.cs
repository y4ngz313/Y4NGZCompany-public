using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #964 recovery (2026-09-20): a MOVING witness is taken into custody through the production
// dwell/acquisition chain, and everything that chain refuses is still refused.
//
// The existing WitnessEscortChecks writes the replicated escort id straight into its backing
// field, so it proves the transport, the portal and the boarding of a witness somebody already
// holds. Nothing in the suite has ever proved the TAKE, and the 2026-09-20 Toystore run is what
// that gap cost: the 15 MB preserved log contains no [UAT][Custody] line at all, and every
// [UAT][Objective] event=arrived line for goalKind=Witness reads settled=False (whole-log 33082,
// 33788, 33896, 36470, 37167, 40772). This file drives the real chain end to end:
//
//   C1  A cart-less, prop-less STATIONARY cargo record still needs the operator to settle. The
//       correction is witness-scoped, so this is the case that fails if it ever stops being.
//   C2  Each refusal the take must keep, one violated term at a time, with both bodies moving:
//       beyond BlacksiteCustodySettings.CustodyTakeDistance, a real wall between the two bodies,
//       the wrong world, and the operator's own objective combat.
//   C3  The take itself. Both agents carry real velocity, the escort is inside the body gate with
//       an unobstructed line to him, and the record goes Reserved -> Carried through
//       TryAcquireOnDwellServer -> Acquire -> WhistleblowerEnemyAI.TryBeginCustodyServer ->
//       BlacksiteCustodyPolicy.CanBegin. The first tick inside the gate takes NOBODY, which is
//       how "not instantaneous" is measured rather than asserted.
//   C4  #1293 R2: custody is an attachment. The escort walks on and the witness's own LateUpdate
//       writes his body at his seat (WhistleblowerEnemyAI.CustodySeat, in the escort's yaw) on
//       every frame, with custody held throughout.
//   C5  #1293 R2: no distance break. A 12 m teleport of the escort keeps custody and puts the
//       witness on the new seat in the same frame; only a real event releases him: the escort
//       killed is cause=escortDead, outside he cowers and inside he hides as his own reaction, and
//       his agent is bound again where the hold left him (bound=True).
//   C6  Recapture: the real take refuses inside CustodyRetakeBackoffSeconds and succeeds past it.
//   #874 F02 appends the witness's own half of the escort, driven by HIS OWN BRAIN
//   (UpdateServerBehaviour, the one statement his Update makes on the server) on every frame:
//   C7  the post-break cooldown from his side: inside the re-take backoff he does not walk back
//       to a soldier standing in plain sight, and past it he does.
//   C8  recognition is a real line of sight: one wall between the same two bodies refuses it,
//       and so does an un-configured soldier with nothing between them (#1283 S7a: stowed).
//   C9  two eligible soldiers resolve to one deterministically and never alternate.
//   C10 the cooperative take: his walk closes the last metres, he stands, and the board's own
//       1.1 s dwell completes against him. This is the acquisition the preserved runs never made.
//   C11 the 2026-09-21 t=490.62 -> t=497.25 loss, on #1293 R2's rule: the escort is commanded by
//       the production GetAgentMoveSpeed() on every frame of a real march, its role term and its
//       command are his normal role speed (no escort cap), and custody and the seat hold on every
//       frame.
//   C12 #1293 R2: an obstruction holding the witness's body no longer breaks custody - the
//       attachment puts him back on his seat every frame and the escort is not slowed for him -
//       and the only terminal is a real event: the escort stunned is cause=escortStunned.
//   C13 the ESCORT's own decision core, which C1-C12 deliberately do not drive: the real mission,
//       transport, director, manifest and planner, one eligible member and one free witness seven
//       metres apart. The reservation, the planned approach, the recognition, the dwell, the take,
//       the replacement extraction order and the march through a real doorway pinch all arise on
//       their own, with the member driven through Brain.Frame() and the board through the three
//       passes of its own server tick, on the mission's own RefreshInterval. #1293 R2: on every
//       frame of the march the member's role term and command are his normal role speed, custody
//       holds and the witness is on his seat.
//   R2 A1b (#1293 R2, run before C1): a real member takes a real witness inside
//       CustodyTakeDistance and walks 150 m of baked route (the longest the bake has if shorter,
//       never under 60 m) under the production speed arbitration: an average body speed of at
//       least 3.0 m/s with the first second excluded, custody held, no event=broken line and the
//       witness on his seat on every frame; then the manifest's own LoadWitnessRecordServer seats
//       him, driven as the boarding rows drive it: the record Loaded, _custodyEscort cleared and
//       the transport's passenger.
//   R2 A1b-pursuit (verdict-pass7 l.35/l.34640): a live witness whose sampled stand point has a
//       static box inside the 0.32 m body capsule, with a complete route from his operator 22 m
//       off, gets a stand from TryPickupApproach with no refusal recorded, and a helper's squad
//       focus is not Search.
//   R2_UNBOUND_NOT_OFFERED (#1293 R2, run after C13 on C13's own board, member and witness): the
//       board's Drop releases him over a hole (bound=False); for at least 3 s the free member gets
//       no reservation, lease, probe or retry stamp on him and the break is his one custody line;
//       on the lane his retry binds him in one tick and the board reserves him; unbound again
//       while reserved, the record is released on the board's next pass and stays released.
//   Every R2 row prints one PASS or FAIL line and never throws; a FAIL is thrown once every row
//   below has run (rule 8), so a DLL without the attachment still prints both carrier lines.
//
//   What is still NOT driven, and stays a live gate: the board crossing whose completion loads
//   the witness (R2 A1b calls its per-record custody event directly), the departure, the
//   witness-knowledge intake, the rendezvous loading, the raid/return rules, a second member and
//   everything multiplayer. C13 stops at the first stretch of the extraction march on purpose and
//   claims nothing beyond it.
//
// Fixture boundaries, every one of them setup rather than the behaviour under test, and none of
// them a seeded result:
//   - nothing is spawned, so IsServer, NetworkBehaviour.NetworkManager and
//     NetworkManager.LocalClientId are answered here: the NetworkVariable Value setter reaches
//     for a local client id before it consults its own write permission, and off-spawn there is
//     no manager to ask. The SETTER ITSELF IS NOT BYPASSED - TryBeginCustodyServer performs its
//     own replicated write of _custodyEscort, which is precisely the difference between this file
//     and WitnessEscortChecks, where the escort id is poked into m_InternalValue and the take is
//     therefore never exercised;
//   - that real write needs NGO's serializer and equality registrations for the value types it
//     touches, which Main owns and installs from the Handoff bootstrap. This file registers
//     nothing itself. The types this chain writes are NetworkVariable<ulong> (_custodyEscort, set
//     on every take and cleared on every break) and the NetworkList<BlacksiteObjectiveSnapshot>
//     the mission's Awake constructs; every other replicated member on this path is read only;
//   - capture and custody checks advance real Unity frames at a fixed 60 Hz simulation step,
//     including an interrupted dwell; only the re-take backoff is expired by rewinding
//     _custodyLastBreakAt. The production update consumes Unity's frame delta;
//   - the operator's combat intent is answered from this file, because building a live
//     BlacksiteCombatController is not what this case measures. The board's own
//     !carrier.IsObjectiveCombatActive term still runs;
//   - the witness's behaviour-state array is filled from his own CreateBehaviourStates, and his
//     client RPCs are skipped, because nothing here is spawned. His Start and Update are skipped
//     and his LateUpdate is NOT: #1293 R2's attachment is the one writer of his body while he is
//     held, on every peer, and it runs on this file's real frames as it runs in the game;
//   - C13 adds five of its own, declared at its own block rather than here because C1-C12 run
//     before a single one of them is applied: the mission handle a member resolves for itself
//     and six lifecycle answers, squad voice and the interaction gesture, combat and hazard
//     perception as "no work", vanilla's AI-node roam, and the replicated record list's dirty
//     marking and enumerator. None of them decides a goal, an order, a reservation or a custody.
// The take distance, the 2.2 m reach, the RaycastAll line of sight, the world test, the dwell, the
// custody stage machine, the attachment, the release decision, the cower and hiding entries, the
// hand-off bind and the re-take backoff are all production, on real physics and a real baked
// navmesh.
public static class WitnessCaptureChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string WitnessTypeName = "Y4NGZCompany.Contracts.Whistleblower.WhistleblowerEnemyAI";

    // This fixture's own frame, clear of every other check's field.
    private static readonly Vector3 Field = new Vector3(2100f, 0f, 2100f);

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }
    private static bool Skip() => false;
    private static bool TrueResult(ref bool __result) { __result = true; return false; }
    private static bool ZeroClient(ref ulong __result) { __result = 0UL; return false; }

    private static NetworkManager fakeManager;
    private static bool Manager(ref NetworkManager __result) { __result = fakeManager; return false; }

    // The operator's combat intent, owned by the fixture so the board's own refusal term can be
    // exercised without standing up a combat controller. The term itself is production.
    private static bool combatIntent;
    private static bool CombatIntent(ref bool __result) { __result = combatIntent; return false; }

    // The plugin logger is not initialized in this native fixture. #1293 R2: the [UAT][Custody]
    // lines are kept, because a break's own cause and "no event=broken line" are row claims.
    private static readonly List<string> CustodyLines = new List<string>();
    // R2_UNBOUND_NOT_OFFERED: the board's [UAT][Objective] lines, kept only while that row runs.
    private static readonly List<string> ObjectiveLines = new List<string>();
    private static bool captureObjectiveLines;
    private static bool CaptureLog(string area, string message)
    {
        if (area == "Custody") CustodyLines.Add("[UAT][Custody] " + message);
        else if (area == "Objective" && captureObjectiveLines) ObjectiveLines.Add(message);
        return false;
    }
    private static string BreakLine() => CustodyLines.Find(line => line.Contains("event=broken"));

    // #1293 R2: "on his seat". The attachment writes him exactly there on the host, so the bound is
    // float noise at these coordinates plus a margin: a few centimetres.
    private const float SeatTolerance = .03f;
    // The seat production writes him at: CustodySeat in the carrier's yaw, from the carrier's body.
    private static Vector3 SeatAt(Vector3 seat, Vector3 carrier, float yaw)
        => carrier + Quaternion.Euler(0f, yaw, 0f) * seat;
    // How far the held body is from his seat. The attachment writes him in LateUpdate from the
    // carrier's pose at that moment, and this file runs in the Update phase, so the pose he was
    // written from is either the carrier's pose now (the agents stepped after the scripts) or the
    // pose the previous frame's tick left (they stepped before them). The error is the distance to
    // the nearer of those two seats, which is exact under either order and allows no frame of lag.
    private static float SeatError(Vector3 seat, Transform carrier, Transform held, Vector3 lastPosition, float lastYaw)
        => Mathf.Min(Vector3.Distance(held.position, SeatAt(seat, carrier.position, carrier.eulerAngles.y)),
            Vector3.Distance(held.position, SeatAt(seat, lastPosition, lastYaw)));
    // #1293 R2: the speed arbitration's role term against the normal role speed of the pace the
    // member is on (BlacksitePatrolPolicy.AgentSpeed(CurrentPace)); an escort cap shows as a role
    // term below it. commanded is what the arbitration returns for agent.speed.
    private static float RoleTerm(MethodInfo arbitration, MethodInfo currentPace, MethodInfo agentSpeed,
        object soldier, out float normal, out float commanded)
    {
        object[] args = { 0f, null };
        commanded = (float)arbitration.Invoke(soldier, args);
        normal = (float)agentSpeed.Invoke(null, new[] { currentPace.Invoke(soldier, null) });
        return (float)args[0];
    }
    // #1293 R2 (rule 8): the carrier rows' FAIL lines, printed instead of thrown. Run throws them
    // together once every row in this file has printed its own line.
    private static readonly List<string> DeferredFailures = new List<string>();

    private const ulong WitnessObjectId = 20101UL;
    private const ulong EscortObjectId = 20102UL;
    private const ulong CargoObjectId = 20103UL;
    private static NetworkObject witnessIdentity, escortIdentity, cargoIdentity;
    private static bool ResolveObject(ulong id, ref NetworkObject __result)
    {
        __result = id == WitnessObjectId ? witnessIdentity
            : id == EscortObjectId ? escortIdentity
            : id == CargoObjectId ? cargoIdentity
            : fixtureIdentities.TryGetValue(id, out NetworkObject extra) ? extra
            : null;
        return false;
    }

    // #874 F11: the identities C13's own actors are resolved through, beside the three constants
    // above. Same boundary, same reason - nothing here is spawned, so the manifest's static
    // Resolve has no SpawnManager to ask.
    private const ulong MemberObjectId = 20111UL;
    private const ulong PrisonerObjectId = 20112UL;
    private static readonly Dictionary<ulong, NetworkObject> fixtureIdentities
        = new Dictionary<ulong, NetworkObject>();

    // #874 F11: the mission handle a spawned member resolves for itself, answered for C13 exactly
    // as BlacksiteEntranceTransferChecks answers it. Null for C1-C12, which run before it is set.
    private static object autonomousMission;
    private static bool MissionHandle(object[] __args, ref bool __result)
    { __args[0] = autonomousMission; __result = autonomousMission != null; return false; }
    private static bool FalseResult(ref bool __result) { __result = false; return false; }
    // #1293 R1: the director's perception pass runs only on an initialized server mission. C13's
    // mission is unspawned and uninitialized, so its IsInitialized is answered for that one mission
    // and only while the fixture runs the pass the mission's Update would run (IsServer likewise,
    // through its setter in C13's PerceptionPass).
    private static object perceivingMission;
    private static bool PerceivingMission(object __instance, ref bool __result)
    { if (perceivingMission == null || !ReferenceEquals(__instance, perceivingMission)) return true; __result = true; return false; }
    private static bool NoContact(ref string reason, ref bool __result)
    { reason = "fixture-no-contact"; __result = false; return false; }

    // The installed player's NativeArray enumerator is incompatible with this older editor, so a
    // non-empty NetworkList cannot be walked by its own enumerator; indexed reads are fine.
    // BlacksiteBackupChecks and BlacksiteReactiveChecks solve the same problem the same way.
    private static bool SnapshotEnumerator<T>(NetworkList<T> __instance, ref IEnumerator<T> __result)
        where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }

    private static object Get(object target, string name)
        => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value)
        => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);

    // #874 F11: C13's own field, clear of the capture strip's frame, and the narrow passage the
    // extraction march has to clear. The doorway is 1.7 m wide against an agent radius of .45, so
    // the walkable lane through it is .80 m - single file for two bodies .89 m across. #1293 R2:
    // the witness is held on his seat beside the man walking through it, so the pinch is a real
    // obstruction on the escort's own route and takes no ground from the man he holds.
    private static readonly Vector3 EscortField = new Vector3(2160f, 0f, 2100f);
    private const float GateOffsetX = 1.6f, GateWidth = 1.7f, GateNearZ = 17f, GateFarZ = 20f;

    private static object Prop(object target, string name)
        => AccessTools.Property(target.GetType(), name).GetValue(target);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) setter.Invoke(null, new object[] { value });
        else AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        Check(assembly != null, "#964 recovery: the witness capture fixture needs the isolated fixture assembly");
        var harmony = new Harmony(parent.Id + ".witness-capture");
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        // #874 F11: C13's plate, and BOTH missions' replicated record lists. The capture board's
        // list is a NativeList the mission's Awake allocates and nothing ever freed; it is
        // unmanaged memory, so an undisposed one leaks for the life of the editor session.
        NavMeshData approachSurface = null;
        NavMeshDataInstance approachMesh = default;
        object captureRecords = null, autonomousRecords = null;
        autonomousMission = null;
        fixtureIdentities.Clear();
        CustodyLines.Clear();
        DeferredFailures.Clear();
        var savedRound = RoundManager.Instance;
        var savedStart = StartOfRound.Instance;
        int savedMask = savedStart != null ? savedStart.collidersAndRoomMaskAndDefault : 0;
        var patched = new List<MethodBase>();
        combatIntent = false;
        float savedCaptureDeltaTime = Time.captureDeltaTime;

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var witnessType = assembly.GetType(WitnessTypeName, true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var custodyType = assembly.GetType(Ns + "BlacksiteCustodySettings", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteObjectivePhase", true);
        var kindType = assembly.GetType(Ns + "BlacksiteObjectiveKind", true);

        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(WitnessCaptureChecks), prefix));
            patched.Add(method);
        }

        try
        {
            // Unlimited headless frame rates make tiny movement steps lose precision at this
            // field's world coordinates. Advance the real player loop at a deterministic 60 Hz.
            Time.captureDeltaTime = 1f / 60f;
            // ---- patches: identity, replication and diagnostics ----
            var isServer = AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer");
            Check(isServer != null, "#964 recovery: the capture fixture needs NetworkBehaviour.IsServer to answer for unspawned actors");
            Patch(isServer, nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            // TryBeginCustodyServer writes _custodyEscort through the public NetworkVariable
            // setter, and that setter is deliberately left intact: the write is the acquisition's
            // own. Off-spawn it reaches NetworkBehaviour.NetworkManager for a local client id
            // before it consults its write permission, and CanClientWrite then asks that manager
            // whether it is the server, so both are answered here - the same pair BackupChecks
            // answers for the manifest's own replicated writes. SetDirty is skipped because
            // marking an unspawned variable dirty reaches for a NetworkObject that does not
            // exist; the value has already been stored by then. NGO's serializer and equality
            // registrations for ulong are Main's Handoff bootstrap, not this file's.
            fakeManager = (NetworkManager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(Manager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(ZeroClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GrabbableObject), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourServerRpc"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourClientRpc"), nameof(Skip));
            // #1293 R2: the witness's LateUpdate is NOT skipped. It is the attachment - the one
            // writer of his body while he is held, on every peer - and it runs on this file's real
            // frames exactly as it runs in the game. It does nothing while he is free.
            foreach (var actorType in new[] { soldierType, witnessType })
                foreach (var callback in actorType == witnessType
                             ? new[] { "Start", "Update" }
                             : new[] { "Start", "Update", "LateUpdate" })
                    Patch(AccessTools.DeclaredMethod(actorType, callback), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(TrueResult));
            Patch(AccessTools.PropertyGetter(soldierType, "IsObjectiveCombatActive"), nameof(CombatIntent));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureLog));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveObject));
            Patch(AccessTools.Method(witnessType, "ShowTipClientRpc"), nameof(Skip));
            Patch(AccessTools.Method(witnessType, "PlayActionClientRpc"), nameof(Skip));
            foreach (var host in new[] { typeof(StartOfRound), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
                    Patch(AccessTools.DeclaredMethod(host, name) ?? AccessTools.Method(host, name), nameof(Skip));

            // ---- world ----
            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("WitnessCaptureStartOfRound");
                owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            // Layer mask 1 is the Default layer, which is what CreatePrimitive puts a wall on.
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;
            var roundHost = new GameObject("WitnessCaptureRoundManager");
            owned.Add(roundHost);
            var round = roundHost.AddComponent<FixtureRoundManager>();
            round.SpawnedEnemies = new List<EnemyAI>();
            Singleton(typeof(RoundManager), round);

            BakeField(ref surface, ref mesh);
            Check(NavMesh.SamplePosition(Field, out _, 1f, NavMesh.AllAreas), "#964 recovery: the capture fixture floor bakes");

            // ---- the board ----
            var boardHost = new GameObject("WitnessCaptureMission");
            owned.Add(boardHost);
            boardHost.transform.position = Field + new Vector3(0f, 0f, -40f);
            var mission = boardHost.AddComponent(missionType);
            captureRecords = Get(mission, "ObjectiveSnapshots");
            object manifest = Prop(mission, "Objectives");
            Check(manifest != null, "#964 recovery: the dwell gate belongs to the objective board");

            // ---- the escort ----
            var escortHost = new GameObject("WitnessCaptureEscort");
            owned.Add(escortHost);
            escortHost.transform.position = Field;
            var escort = (EnemyAI)escortHost.AddComponent(soldierType);
            escort.isEnemyDead = false;
            escort.isOutside = true;
            if (escort.enemyType == null) escort.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            var escortAgent = escortHost.AddComponent<NavMeshAgent>();
            escortAgent.radius = .45f; escortAgent.height = 2.65f; escortAgent.speed = 3.6f;
            escortAgent.acceleration = 18f; escortAgent.angularSpeed = 270f; escortAgent.stoppingDistance = .9f;
            escortAgent.autoBraking = true; escortAgent.updatePosition = true; escortAgent.updateRotation = false;
            escort.agent = escortAgent;
            object navigator = Prop(escort, "Navigator");
            AccessTools.Field(navigator.GetType(), "_agent").SetValue(navigator, escortAgent);
            escortIdentity = escortHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(escortIdentity, EscortObjectId);
            TrySetNetworkBehaviourId(escort, EscortObjectId);
            Check(escortAgent.Warp(Field), "#964 recovery: the escort binds to the fixture floor");
            // #874 F02: a spawned squad member is in RoundManager's live enemy set, and the
            // witness's own recognition walks it. Registering him here is what makes him visible
            // to a man with eyes rather than to a fixture handle.
            round.SpawnedEnemies.Add(escort);

            // ---- a second soldier, for the choice ----
            // Further down the strip and in plain sight, so the recognition has two eligible men
            // to pick between and C9 can prove it picks one and keeps picking it. He carries no
            // agent and no identity: nothing asks him to walk or to be resolved, and a body plus a
            // world flag is the whole of what eligibility and the sight ray read.
            var secondHost = new GameObject("WitnessCaptureSecondEscort");
            owned.Add(secondHost);
            secondHost.transform.position = Field + new Vector3(0f, 0f, 9f);
            var secondEscort = (EnemyAI)secondHost.AddComponent(soldierType);
            secondEscort.isEnemyDead = false;
            secondEscort.isOutside = true;
            if (secondEscort.enemyType == null) secondEscort.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            round.SpawnedEnemies.Add(secondEscort);

            // ---- the witness ----
            // He starts twelve metres down the strip, clear of the cargo case's line of sight:
            // his body collider is real, so a witness standing next to the prop would block the
            // prop's own reach ray and C1 would be measuring the wrong refusal.
            var witnessHost = new GameObject("WitnessCaptureWitness");
            owned.Add(witnessHost);
            witnessHost.transform.position = Field + new Vector3(0f, 0f, 12f);
            var witnessAgent = witnessHost.AddComponent<NavMeshAgent>();
            witnessAgent.radius = .44f; witnessAgent.height = 2.55f; witnessAgent.speed = 3.55f;
            witnessAgent.stoppingDistance = 1.55f; witnessAgent.updatePosition = true; witnessAgent.updateRotation = false;
            var witnessBody = witnessHost.AddComponent<BoxCollider>();
            witnessBody.size = new Vector3(.88f, 2.55f, .88f);
            witnessBody.center = new Vector3(0f, 1.275f, 0f);
            var witness = (EnemyAI)witnessHost.AddComponent(witnessType);
            witness.agent = witnessAgent;
            witness.isOutside = true;
            witness.isEnemyDead = false;
            if (witness.enemyType == null) witness.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            // His own behaviour-state array, from his own builder, however many states he has by
            // the time this runs: SwitchToBehaviourState indexes it and #874 F02 appends the rally.
            var buildStates = AccessTools.Method(witnessType, "CreateBehaviourStates");
            Check(buildStates != null, "#964 recovery: the witness owns the behaviour-state array custody switches into");
            // Vanilla's state switch reads the behaviour state's clips through these two, and an
            // actor nothing spawned has neither. Setup only; no clip is authored or played.
            witness.creatureVoice = witnessHost.AddComponent<AudioSource>();
            witness.creatureSFX = witnessHost.AddComponent<AudioSource>();
            witness.enemyBehaviourStates = (EnemyBehaviourState[])buildStates.Invoke(null, null);
            witnessIdentity = witnessHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(witnessIdentity, WitnessObjectId);
            TrySetNetworkBehaviourId(witness, WitnessObjectId);
            round.SpawnedEnemies.Add(witness);
            Check(witnessAgent.Warp(witnessHost.transform.position), "#964 recovery: the witness binds to the fixture floor");

            // ---- a stationary cargo record, for the contrast ----
            var cargoHost = new GameObject("WitnessCaptureCargo");
            owned.Add(cargoHost);
            cargoHost.transform.position = Field + new Vector3(0f, 0f, .6f);
            var cargo = cargoHost.AddComponent<FixtureCargo>();
            cargo.enabled = false;
            cargo.grabbable = true;
            cargoIdentity = cargoHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(cargoIdentity, CargoObjectId);
            Physics.SyncTransforms();

            // ---- the production gate ----
            var gate = AccessTools.Method(manifestType, "TryAcquireOnDwellServer");
            Check(gate != null, "#964 recovery: the board exposes its real per-record dwell/acquisition gate");

            object Record(string kind, ulong objectId, bool outside, Vector3 position)
            {
                object box = Activator.CreateInstance(snapshotType);
                AccessTools.Field(snapshotType, "ObjectId").SetValue(box, objectId);
                AccessTools.Field(snapshotType, "CarrierId").SetValue(box, EscortObjectId);
                AccessTools.Field(snapshotType, "Kind").SetValue(box, Enum.Parse(kindType, kind));
                AccessTools.Field(snapshotType, "Phase").SetValue(box, Enum.Parse(phaseType, "Reserved"));
                AccessTools.Field(snapshotType, "Position").SetValue(box, position);
                AccessTools.Field(snapshotType, "Outside").SetValue(box, outside);
                return box;
            }
            string PhaseOf(object box) => AccessTools.Field(snapshotType, "Phase").GetValue(box).ToString();

            // The record is passed by ref, so the box comes back out of the argument array. The
            // parameter cannot be called `record`: C# refuses a local-function parameter that
            // shadows a local of the enclosing scope, and the cases below declare one.
            bool AtAccess(ref object box, NetworkObject target, GrabbableObject prop, Vector3 approach)
            {
                object[] args = { box, escort, target, prop, null, approach, true };
                bool result = (bool)gate.Invoke(manifest, args);
                box = args[0];
                return result;
            }

            float takeDistance = (float)AccessTools.Field(custodyType, "CustodyTakeDistance").GetValue(null);
            float retakeBackoff = (float)AccessTools.Field(custodyType, "CustodyRetakeBackoffSeconds").GetValue(null);

            // ===================================================================== #1293 R2 A1b
            // The carrier rows run FIRST, on their own field, board, transport and actors, all gone
            // again before C1: a DLL without the attachment then prints both rows' FAIL lines before
            // the custody rows below stop on the first member it does not have (rule 8).
            await RunCarrierRows(assembly, parent, round);

            // #1293 R2: the seat the attachment holds him at, read from production so every row
            // below follows it rather than a number of its own; and the speed arbitration's role
            // term, which is how C11, C12 and C13 see that an escort is not capped.
            var seatField = AccessTools.Field(witnessType, "CustodySeat");
            Check(seatField != null, "#1293 R2: the witness owns the seat his attachment writes him at (CustodySeat)");
            Vector3 custodySeat = (Vector3)seatField.GetValue(null);
            var speedOwnerType = assembly.GetType(Ns + "BlacksiteSpeedOwner", true);
            var arbitration = AccessTools.Method(soldierType, "GetAgentMoveSpeed",
                new[] { typeof(float).MakeByRefType(), speedOwnerType.MakeByRefType() });
            var currentPace = AccessTools.PropertyGetter(soldierType, "CurrentPace");
            var agentSpeed = AccessTools.Method(assembly.GetType(Ns + "BlacksitePatrolPolicy", true), "AgentSpeed");
            Check(arbitration != null && currentPace != null && agentSpeed != null,
                "#1293 R2: the speed arbitration's role term and the pace it is calibrated against are readable");
            float RoleOf(EnemyAI soldier, out float normalRole, out float command)
                => RoleTerm(arbitration, currentPace, agentSpeed, soldier, out normalRole, out command);

            // =========================================================================== C1
            // A stationary cargo record keeps the settle term. This is the case that fails if the
            // witness correction is ever widened past the witness.
            escortAgent.velocity = new Vector3(0f, 0f, 1.75f);
            await NextFrame();
            Check(!(bool)Prop(escort, "IsSettledForInteraction"),
                "#964 recovery: the fixture escort carries real agent velocity - without it nothing below measures "
                + "the moving case at all, velocity=" + escortAgent.velocity.magnitude.ToString("0.00") + " m/s");
            object cargoRecord = Record("Loot", CargoObjectId, true, cargoHost.transform.position);
            Check(!AtAccess(ref cargoRecord, cargoIdentity, cargo, cargoHost.transform.position),
                "#964 recovery: an operator still walking does not pick a stationary prop up in passing");
            escortAgent.velocity = Vector3.zero;
            await NextFrame();
            Check((bool)Prop(escort, "IsSettledForInteraction"),
                "#964 recovery: a halted operator satisfies the settle term the cargo kinds keep");
            Check(AtAccess(ref cargoRecord, cargoIdentity, cargo, cargoHost.transform.position)
                && PhaseOf(cargoRecord) == "Reserved",
                "#964 recovery: the settled operator has access without taking the prop instantly");

            // =========================================================================== C2
            // Every refusal the take keeps, one violated term at a time, with both bodies moving.
            escortAgent.velocity = new Vector3(0f, 0f, 1.75f);
            witnessAgent.velocity = new Vector3(0f, 0f, 1.70f);

            witnessHost.transform.position = Field + new Vector3(0f, 0f, takeDistance + .4f);
            witnessAgent.Warp(witnessHost.transform.position);
            Physics.SyncTransforms();
            object record = Record("Witness", WitnessObjectId, true, witnessHost.transform.position);
            Check(!AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                "#964: a witness beyond the take distance is still out of reach, at "
                + (takeDistance + .4f).ToString("0.00") + " m against a gate of " + takeDistance.ToString("0.00"));

            witnessHost.transform.position = Field + new Vector3(0f, 0f, 1f);
            witnessAgent.Warp(witnessHost.transform.position);
            Physics.SyncTransforms();
            record = Record("Witness", WitnessObjectId, false, witnessHost.transform.position);
            Check(!AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                "#964: a witness recorded in the other world is not taken from this one");

            record = Record("Witness", WitnessObjectId, true, witnessHost.transform.position);
            combatIntent = true;
            Check(!AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                "#964: an operator answering a fight does not take a prisoner while he does it");
            combatIntent = false;

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "WitnessCaptureWall";
            owned.Add(wall);
            wall.transform.position = Field + new Vector3(0f, 1.25f, .5f);
            wall.transform.localScale = new Vector3(4f, 2.5f, .2f);
            Physics.SyncTransforms();
            record = Record("Witness", WitnessObjectId, true, witnessHost.transform.position);
            Check(!AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                "#964: a wall between the two bodies refuses custody the way it refuses a pickup");
            Object.DestroyImmediate(wall);
            owned.Remove(wall);
            Physics.SyncTransforms();

            // =========================================================================== C3
            // The take. Both bodies moving, inside the gate, with a clear line between them.
            escortAgent.velocity = Vector3.forward * 1.75f;
            witnessAgent.velocity = Vector3.forward * 1.70f;
            await NextFrame();
            Check(!(bool)Prop(escort, "IsSettledForInteraction"),
                "#964 recovery: the escort is still moving at the moment of the take - that is the whole case");
            Check(Vector3.Distance(escortHost.transform.position, witnessHost.transform.position) <= takeDistance,
                "#964 recovery: and inside the body gate the custody policy re-checks for itself");
            record = Record("Witness", WitnessObjectId, true, witnessHost.transform.position);
            Check(AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                "#964 recovery: a moving escort pacing a moving witness inside the take distance stands in the "
                + "custody access. Unfixed, carrier.IsSettledForInteraction refuses here and the dwell never starts, "
                + "which is what settled=False on every event=arrived line in the preserved run recorded");
            Check(PhaseOf(record) == "Reserved" && !(bool)Prop(witness, "IsInCustody"),
                "#964 recovery: and the first tick inside the gate takes nobody, because the dwell has not run");

            // A gap after partial dwell invalidates it; returning inside reach starts a fresh dwell.
            await NextFrame();
            witnessAgent.Warp(escortHost.transform.position + Vector3.forward * (takeDistance + .4f));
            Physics.SyncTransforms();
            Check(!AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position)
                && !(bool)Prop(witness, "IsInCustody"),
                "#964: leaving reach resets a partly completed moving capture");
            witnessAgent.Warp(escortHost.transform.position + Vector3.forward);
            escortAgent.velocity = Vector3.forward * 1.75f;
            witnessAgent.velocity = Vector3.forward * 1.70f;
            Physics.SyncTransforms();
            Check(AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position)
                && !(bool)Prop(witness, "IsInCustody"), "#964: reacquiring reach must restart, not resume, capture");
            float ready = Time.time + 1.1f;
            Vector3 captureStart = escortHost.transform.position;
            while (Time.time < ready + .25f && !(bool)Prop(witness, "IsInCustody"))
            {
                escortAgent.velocity = Vector3.forward * 1.70f;
                witnessAgent.velocity = Vector3.forward * 1.70f;
                await NextFrame();
                Check(AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position),
                    "#964: the two moving bodies retain physical access throughout capture");
                if (Time.time < ready)
                    Check(PhaseOf(record) == "Reserved" && !(bool)Prop(witness, "IsInCustody"),
                        "#964: pacing inside reach must not capture before the complete dwell");
            }
            Check(Vector3.Distance(captureStart, escortHost.transform.position) > 1f,
                "#964: the native agent actually moved during capture, rather than merely accepting a velocity setter");
            Check((bool)Prop(witness, "IsInCustody"),
                "#964 recovery: the sustained dwell reaches TryBeginCustodyServer and the witness is taken");
            Check((bool)AccessTools.Method(witnessType, "IsEscortedBy").Invoke(witness, new object[] { escort }),
                "#964 recovery: and it is this escort who holds him");
            Check(PhaseOf(record) == "Carried",
                "#964 recovery: the board's record follows custody into Carried, was " + PhaseOf(record));

            // =========================================================================== C4
            // #1293 R2: custody is an attachment. The escort walks on; the witness's server tick
            // (UpdateCustodyServer, which only watches for the real events) runs every frame; and
            // his own LateUpdate writes his body at his seat in the escort's yaw on every frame. He
            // has no walk of his own while held, so the body IS the claim: custody held and the seat
            // held, frame by frame, over six simulated seconds of walking.
            var updateCustody = AccessTools.Method(witnessType, "UpdateCustodyServer");
            var beginCustody = AccessTools.Method(witnessType, "TryBeginCustodyServer");
            Vector3 escortWas = escortHost.transform.position;
            float escortYawWas = escortHost.transform.eulerAngles.y;
            // The escort's pose at the end of this frame's tick, which the attachment may write him from.
            void NoteEscort()
            {
                escortWas = escortHost.transform.position;
                escortYawWas = escortHost.transform.eulerAngles.y;
            }
            float SeatNow() => SeatError(custodySeat, escortHost.transform, witnessHost.transform, escortWas, escortYawWas);
            Vector3 followFrom = escortHost.transform.position;
            Vector3 previousWitness = witnessHost.transform.position;
            float followUntil = Time.time + 6f;
            float witnessTravel = 0f, worstFollowSeat = 0f;
            int followFrames = 0;
            while (Time.time < followUntil)
            {
                escortAgent.velocity = Vector3.forward * 1.7f;
                updateCustody.Invoke(witness, null);
                NoteEscort();
                await NextFrame();
                followFrames++;
                float followSeat = SeatNow();
                worstFollowSeat = Mathf.Max(worstFollowSeat, followSeat);
                Check((bool)Prop(witness, "IsInCustody"),
                    "#1293 R2 C4: custody holds while the escort walks, lost at frame " + followFrames);
                Check(followSeat <= SeatTolerance,
                    "#1293 R2 C4: the witness is on his seat on every frame the escort walks - " + followSeat.ToString("0.000")
                    + " m off it at frame " + followFrames + ", escort=" + (escortHost.transform.position - Field)
                    + ", witness=" + (witnessHost.transform.position - Field));
                witnessTravel += Vector3.Distance(previousWitness, witnessHost.transform.position);
                previousWitness = witnessHost.transform.position;
            }
            float followWalked = Vector3.Distance(followFrom, escortHost.transform.position);
            Check(followWalked > 1f && witnessTravel > 1f,
                "#1293 R2 C4: the escort really walked and the held body went with him - escort "
                + followWalked.ToString("0.00") + " m, witness " + witnessTravel.ToString("0.00") + " m");

            // =========================================================================== C5
            // #1293 R2: there is no distance to break on. The escort is teleported twelve metres -
            // the separation the deleted rule broke custody over - and the attachment writes the
            // witness on the new seat in that same frame's LateUpdate; the server tick then keeps
            // custody for as long as it runs. Only a real event ends it.
            escortHost.transform.position = Field + new Vector3(0f, 0f, -12f);
            escortAgent.Warp(escortHost.transform.position);
            if (escortAgent.isOnNavMesh) escortAgent.ResetPath();
            escortAgent.velocity = Vector3.zero;
            Physics.SyncTransforms();
            int ticks = 0;
            float worstApartSeat = 0f;
            float apartUntil = Time.time + 2.5f;
            while (Time.time < apartUntil)
            {
                NoteEscort();
                await NextFrame();
                float apartSeat = SeatNow();
                worstApartSeat = Mathf.Max(worstApartSeat, apartSeat);
                Check(apartSeat <= SeatTolerance,
                    "#1293 R2 C5: a teleported escort has the witness on his new seat in the same frame and on every "
                    + "frame after - " + apartSeat.ToString("0.000") + " m off it at tick " + ticks);
                updateCustody.Invoke(witness, null);
                ticks++;
                Check((bool)Prop(witness, "IsInCustody"),
                    "#1293 R2 C5: twelve metres of teleport keep custody - there is no distance break, lost at tick " + ticks);
            }
            // The real event: the escort is killed. His death is the cause, the hand-off bind gives
            // the witness's agent his body back where the hold left it, and what he does next is his
            // own reaction to the world he is in.
            int coweringState = (int)AccessTools.Field(witnessType, "CoweringState").GetRawConstantValue();
            int hidingState = (int)AccessTools.Field(witnessType, "HidingState").GetRawConstantValue();
            string ReleaseOnDeath(string world, int expectedState, string reaction)
            {
                Vector3 heldAt = witnessHost.transform.position;
                CustodyLines.Clear();
                escort.isEnemyDead = true;
                updateCustody.Invoke(witness, null);
                string deathLine = BreakLine();
                Check(!(bool)Prop(witness, "IsInCustody") && deathLine != null && deathLine.Contains("cause=escortDead"),
                    "#1293 R2 C5 (" + world + "): the escort's death is what releases him, line=" + (deathLine ?? "none"));
                float boundAt = Vector3.Distance(witnessAgent.nextPosition, heldAt);
                Check(deathLine.Contains("bound=True") && witnessAgent.updatePosition && witnessAgent.isOnNavMesh && boundAt <= 1f,
                    "#1293 R2 C5 (" + world + "): BindAgentAfterHoldServer gives his agent the body back where the hold left "
                    + "it - \"" + deathLine + "\", updatePosition=" + witnessAgent.updatePosition + ", agent "
                    + boundAt.ToString("0.00") + " m from the body");
                Check(witness.currentBehaviourStateIndex == expectedState,
                    "#1158/#1293 R2 C5 (" + world + "): his own reaction is to " + reaction + ", state was "
                    + witness.currentBehaviourStateIndex + " against " + expectedState);
                escort.isEnemyDead = false;
                return deathLine;
            }
            string outsideRelease = ReleaseOnDeath("outside", coweringState, "cower where he stands");
            // The same event inside hands him to his own hiding state. The same escort takes him
            // again past the backoff with the escort in the facility; the attachment gives him his
            // carrier's world on the next frame, and the escort's death leaves him hiding there.
            escort.isOutside = false;
            AccessTools.Field(witnessType, "_custodyLastBreakAt").SetValue(witness, Time.time - retakeBackoff - 1f);
            Check((bool)beginCustody.Invoke(witness, new object[] { escort }),
                "#1293 R2 C5: past the backoff the escort takes him again where the release left him");
            NoteEscort();
            await NextFrame();
            float insideSeat = SeatNow();
            Check(!witness.isOutside && insideSeat <= SeatTolerance,
                "#1293 R2 C5: held, his world and his seat are his carrier's - isOutside=" + witness.isOutside
                + ", " + insideSeat.ToString("0.000") + " m off the seat");
            string insideRelease = ReleaseOnDeath("inside", hidingState, "hide");
            // Back to the strip's own world for every row below: the board's records and the
            // recognition rows are all outside, where both of them stood before this case.
            escort.isOutside = true;
            witness.isOutside = true;

            // =========================================================================== C6
            // Recapture. The backoff is what makes a break buy the crew time, and it is expired
            // through production's own comparison rather than by clearing the cause.
            witnessHost.transform.position = escortHost.transform.position + new Vector3(0f, 0f, 1f);
            witnessAgent.Warp(witnessHost.transform.position);
            Physics.SyncTransforms();
            Check(!(bool)beginCustody.Invoke(witness, new object[] { escort }),
                "#963: inside the " + retakeBackoff.ToString("0") + " s re-take backoff the real gate refuses, "
                + "so a break the crew earned is not undone on the next tick");
            AccessTools.Field(witnessType, "_custodyLastBreakAt").SetValue(witness, Time.time - retakeBackoff - 1f);
            Check((bool)beginCustody.Invoke(witness, new object[] { escort }),
                "#963: and past the backoff the same escort may take him again");
            Check((bool)Prop(witness, "IsInCustody"), "#963: the recapture establishes custody again");

            // ===================================================================== #874 F02 setup
            // Everything below drives the WITNESS'S OWN BRAIN: UpdateServerBehaviour is the one
            // statement WhistleblowerEnemyAI.Update makes on the server, and it is entered on
            // every simulated frame of every loop that follows. Nothing seeds a state, a target or
            // a custody: the recognition, its wall test, its cooldown, the approach, the board's
            // 1.1 s dwell and the take all run for themselves. The escort's commanded speed is the
            // production GetAgentMoveSpeed() on every frame he walks, so his speed is exercised
            // through the arbitration that ships.
            //
            // The escort's agent keeps updateRotation false for the whole fixture, so his yaw is the
            // identity and his seat (#1293 R2) sits at the same offset from him on every frame.
            var brainTick = AccessTools.Method(witnessType, "UpdateServerBehaviour");
            Check(brainTick != null, "#874 F02: the witness owns a server behaviour tick to drive");
            var commandedSpeed = AccessTools.Method(soldierType, "GetAgentMoveSpeed", Type.EmptyTypes);
            Check(commandedSpeed != null, "#874 F02: the escort owns the commanded-speed arbitration");
            int rallyState = (int)AccessTools.Field(witnessType, "RallyState").GetRawConstantValue();
            var rallyField = AccessTools.Field(witnessType, "_rallyEscort");
            var breakType = assembly.GetType(Ns + "BlacksiteCustodyBreak", true);
            var releaseCustody = AccessTools.Method(witnessType, "ReleaseCustodyServer");
            void Brain() => brainTick.Invoke(witness, null);
            int State() => witness.currentBehaviourStateIndex;
            object Chosen() => rallyField.GetValue(witness);
            // Runs his brain for a real span and reports whether he ever reached the walk.
            async Task<bool> RanUntilRally(float seconds)
            {
                float until = Time.time + seconds;
                bool reached = false;
                while (Time.time < until)
                {
                    await NextFrame();
                    Brain();
                    if (State() == rallyState) reached = true;
                }
                return reached;
            }
            // Puts the three bodies where a case needs them and clears every steering leftover, so
            // a path an earlier case issued cannot walk somebody during the next one.
            void Stand(Vector3 witnessAt, Vector3 escortAt, Vector3 secondAt)
            {
                witnessHost.transform.position = witnessAt;
                witnessAgent.Warp(witnessAt);
                witnessAgent.velocity = Vector3.zero;
                if (witnessAgent.isOnNavMesh) { witnessAgent.ResetPath(); witnessAgent.isStopped = false; }
                escortHost.transform.position = escortAt;
                escortAgent.Warp(escortAt);
                escortAgent.velocity = Vector3.zero;
                if (escortAgent.isOnNavMesh) { escortAgent.ResetPath(); escortAgent.isStopped = false; }
                secondHost.transform.position = secondAt;
                Physics.SyncTransforms();
            }
            // A member standing in the world is configured, and only a configured one is a man to walk
            // to (#1283 S7a: an un-configured one is still stowed aboard the inbound aircraft). Both
            // soldiers are made so before the first recognition case below.
            void Configure(EnemyAI soldier, bool configured)
            {
                object spawnField = Get(soldier, "_spawnState");
                object spawnBox = Prop(spawnField, "Value");
                Set(spawnBox, "IsConfigured", configured);
                Set(spawnField, "m_InternalValue", spawnBox);
            }
            Configure(escort, true);
            Configure(secondEscort, true);

            // Hand him back: C6 left him held, and every case below is about a FREE witness. The
            // release is production's own, with the board's cause, and it is what stamps the
            // re-take backoff C7 measures.
            releaseCustody.Invoke(witness, new object[] { Enum.Parse(breakType, "Cleanup"), -1 });
            Check(!(bool)Prop(witness, "IsInCustody"), "#874 F02: the board's release frees him for the recognition cases");
            // The second soldier starts well outside the recognition range, so C7 and C8 measure
            // one man and one line of sight.
            Vector3 farOff = Field + new Vector3(0f, 0f, 60f);
            Stand(Field + new Vector3(0f, 0f, 6f), Field, farOff);

            // =========================================================================== C7
            // The post-break cooldown, from his side. A break stamps the same 15 s backoff that
            // refuses the take (C6), and inside it he must not walk himself back into the hands
            // the crew just took him out of - otherwise the rescue is undone on the next tick and
            // the counterplay is a formality.
            Check(!await RanUntilRally(0.6f),
                "#874 F02: inside the re-take backoff a freed witness must not walk back to an escort in plain sight; "
                + "state was " + State() + ", range "
                + Vector3.Distance(witnessHost.transform.position, Field).ToString("0.00") + " m");
            AccessTools.Field(witnessType, "_custodyLastBreakAt").SetValue(witness, Time.time - retakeBackoff - 1f);

            // =========================================================================== C8
            // Recognition is not omniscience. The same soldier, the same distance, one wall.
            var sightWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sightWall.name = "WitnessRallyWall";
            owned.Add(sightWall);
            sightWall.transform.position = Field + new Vector3(0f, 1.25f, 3f);
            sightWall.transform.localScale = new Vector3(6f, 2.5f, .2f);
            Physics.SyncTransforms();
            Check(!await RanUntilRally(0.6f),
                "#874 F02: a soldier he cannot see does not attract him - the recognition is a real line of sight, "
                + "not a proximity test; state was " + State());
            Object.DestroyImmediate(sightWall);
            owned.Remove(sightWall);
            Physics.SyncTransforms();
            // #1283 S7a: the same man, the same distance, nothing between them - but not yet
            // configured, the state a soldier stowed aboard the inbound aircraft is in until the door.
            // He is not a man to walk to; the row after is the same man configured.
            Configure(escort, false);
            Check(!await RanUntilRally(0.6f),
                "#1283 S7a: an un-configured (stowed) soldier in range and in plain sight is not rally-eligible; state was " + State());
            Configure(escort, true);
            Check(await RanUntilRally(0.6f),
                "#874 F02: with the wall gone the same man is recognised and the walk begins");

            // =========================================================================== C9
            // Two eligible soldiers, and the choice does not oscillate. The nearer man is chosen
            // and stays chosen across many samples; when he stops being eligible the other one is
            // taken. Nothing alternates between them, which is what stops two soldiers trading a
            // claim on the same prisoner.
            Stand(Field + new Vector3(0f, 0f, 6f), Field, Field + new Vector3(0f, 0f, 13f));
            await RanUntilRally(0.4f);
            Check(ReferenceEquals(Chosen(), escort),
                "#874 F02: of two visible soldiers he walks to the nearer one");
            for (int i = 0; i < 40; i++)
            {
                await NextFrame();
                Brain();
                Check(ReferenceEquals(Chosen(), escort),
                    "#874 F02: and he keeps walking to the same one - two soldiers must never alternate a claim on him");
            }
            escort.isEnemyDead = true;
            float swapUntil = Time.time + 0.8f;
            while (Time.time < swapUntil && !ReferenceEquals(Chosen(), secondEscort))
            { await NextFrame(); Brain(); }
            Check(ReferenceEquals(Chosen(), secondEscort),
                "#874 F02: a dead escort is not a man to walk to, and the choice moves to the one who is left");
            escort.isEnemyDead = false;

            // =========================================================================== C10
            // The cooperative take, end to end. He closes the last metres himself and stands, and
            // the board's own dwell gate - the one that could never complete against a moving,
            // indifferent man - completes against a standing one. The escort does not move a step.
            Stand(Field + new Vector3(0f, 0f, 6f), Field, farOff);
            record = Record("Witness", WitnessObjectId, true, witnessHost.transform.position);
            float joinUntil = Time.time + 8f;
            bool stood = false;
            float closest = float.MaxValue;
            while (Time.time < joinUntil && !(bool)Prop(witness, "IsInCustody"))
            {
                await NextFrame();
                Brain();
                float range = Vector3.Distance(witnessHost.transform.position, escortHost.transform.position);
                if (range < closest) closest = range;
                if (range <= takeDistance) stood = true;
                AtAccess(ref record, witnessIdentity, null, witnessHost.transform.position);
            }
            Check(stood, "#874 F02: his own walk has to bring him inside the take distance - closest approach was "
                + closest.ToString("0.00") + " m against a gate of " + takeDistance.ToString("0.00") + " m");
            Check((bool)Prop(witness, "IsInCustody"),
                "#874 F02: and standing there through the production 1.1 s dwell is what takes him. This is the "
                + "acquisition the 2026-09-20 and 2026-09-21 runs never completed against a man who would not stop: "
                + "closest approach " + closest.ToString("0.00") + " m, state " + State());
            Check(PhaseOf(record) == "Carried",
                "#874 F02: the board's record follows that take into Carried, was " + PhaseOf(record));

            // =========================================================================== C11
            // The march, at the speed the escort is actually commanded. The 2026-09-21 t=490.62 ->
            // t=497.25 loss was an escort capped below the walk he had to hold the witness to;
            // #1293 R2 deleted the cap with the walk, so the production arbitration commands him on
            // every frame and both its role term and its command have to be his normal role speed,
            // while the witness, through his own brain, stays held and on his seat.
            // The march runs UP the strip, and its budget is the bake: 40 m of floor centred four
            // metres behind the field, so z runs from Field-24 to Field+16. Starting fourteen
            // metres back and aiming past the far lip leaves C11 and C12 together about twenty-four
            // metres of walking without the escort falling off the mesh or ARRIVING: an arrived
            // escort stops for his own reason, and C12 needs him still walking.
            Vector3 marchStart = Field + new Vector3(0f, 0f, -14f);
            escortHost.transform.position = marchStart;
            escortAgent.Warp(marchStart);
            Physics.SyncTransforms();
            Vector3 marchGoal = Field + new Vector3(0f, 0f, 15f);
            float marched = 0f, fastestSpeed = 0f, normalSpeed = 0f, worstRoleGap = 0f, worstCommandGap = 0f;
            float worstMarchSeat = 0f;
            int marchFrames = 0;
            Vector3 lastEscort = escortHost.transform.position;
            float marchUntil = Time.time + 4.5f;
            while (Time.time < marchUntil)
            {
                float marchRole = RoleOf(escort, out float marchNormal, out float speed);
                normalSpeed = marchNormal;
                worstRoleGap = Mathf.Max(worstRoleGap, marchNormal - marchRole);
                worstCommandGap = Mathf.Max(worstCommandGap, marchNormal - speed);
                if (speed > fastestSpeed) fastestSpeed = speed;
                escortAgent.speed = speed;
                escortAgent.SetDestination(marchGoal);
                NoteEscort();
                await NextFrame();
                float marchSeat = SeatNow();
                worstMarchSeat = Mathf.Max(worstMarchSeat, marchSeat);
                Brain();
                marched += Vector3.Distance(lastEscort, escortHost.transform.position);
                lastEscort = escortHost.transform.position;
                marchFrames++;
                Check((bool)Prop(witness, "IsInCustody"),
                    "#1293 R2 C11: ordinary walking keeps custody - lost after " + marched.ToString("0.00")
                    + " m of march at frame " + marchFrames + ", escort commanded " + speed.ToString("0.00") + " m/s");
                Check(marchSeat <= SeatTolerance,
                    "#1293 R2 C11: and the witness is on his seat on every frame of it - " + marchSeat.ToString("0.000")
                    + " m off it at frame " + marchFrames);
            }
            Check(marched > 4f,
                "#874 F02: the escort actually walked the prisoner rather than standing still - " + marched.ToString("0.00") + " m");
            Check(worstRoleGap < .001f && worstCommandGap < .01f,
                "#1293 R2 C11: an escort holding a prisoner walks at his normal role speed - the arbitration's role term fell "
                + worstRoleGap.ToString("0.000") + " m/s and its command " + worstCommandGap.ToString("0.000")
                + " m/s below the " + normalSpeed.ToString("0.00") + " m/s of his pace");

            // =========================================================================== C12
            // #1293 R2: an obstruction no longer breaks custody. Something in the world holding the
            // witness's body - put back where it caught him on every frame, which is what making no
            // ground physically is - is overruled by the attachment in the same frame's LateUpdate:
            // he is on his seat at the start of every frame, custody holds, and the escort walks on
            // at his role speed rather than slowing for him. The wait still has an outcome, and the
            // only terminal is a real event: the escort stunned.
            Vector3 pinned = witnessHost.transform.position;
            float blockUntil = Time.time + 2.5f;
            float worstBlockedSeat = 0f, worstBlockedRoleGap = 0f;
            int blockedFrames = 0;
            while (Time.time < blockUntil)
            {
                float blockedRole = RoleOf(escort, out float blockedNormal, out float blockedSpeed);
                worstBlockedRoleGap = Mathf.Max(worstBlockedRoleGap, blockedNormal - blockedRole);
                escortAgent.speed = blockedSpeed;
                escortAgent.SetDestination(marchGoal);
                NoteEscort();
                await NextFrame();
                float blockedSeat = SeatNow();
                worstBlockedSeat = Mathf.Max(worstBlockedSeat, blockedSeat);
                Brain();
                // The obstruction: his body is put back where it caught him.
                witnessHost.transform.position = pinned;
                blockedFrames++;
                Check((bool)Prop(witness, "IsInCustody"),
                    "#1293 R2 C12: an obstruction is not a break - custody lost at frame " + blockedFrames);
                Check(blockedSeat <= SeatTolerance,
                    "#1293 R2 C12: the attachment puts the held body back on his seat every frame - "
                    + blockedSeat.ToString("0.000") + " m off it at frame " + blockedFrames);
            }
            Check(worstBlockedRoleGap < .001f,
                "#1293 R2 C12: and the escort is not slowed for him - the role term fell "
                + worstBlockedRoleGap.ToString("0.000") + " m/s below his pace's");
            // The terminal: the escort is stunned. That event, and nothing else, ends custody.
            object stunVariable = Get(escort, "_spawnState");
            object stunValue = Prop(stunVariable, "Value");
            Set(stunValue, "IsStunned", true);
            Set(stunVariable, "m_InternalValue", stunValue);
            CustodyLines.Clear();
            Brain();
            string stunLine = BreakLine();
            Check(!(bool)Prop(witness, "IsInCustody") && stunLine != null && stunLine.Contains("cause=escortStunned"),
                "#1293 R2 C12: the stunned escort is a real event and ends custody with its own cause, line="
                + (stunLine ?? "none"));
            Check(State() == coweringState,
                "#1158/#1293 R2 C12: outside, his own reaction is the cower, state " + State());
            Set(stunValue, "IsStunned", false);
            Set(stunVariable, "m_InternalValue", stunValue);
            // C1-C12's evidence is emitted HERE rather than at the end of the run, so a C13 that
            // fails cannot take the twelve cases in front of it off the log with it. They are
            // complete at this line and nothing below touches their actors.
            Debug.Log("PASS witness moving capture and custody lifecycle (#964/#963/#1158, #1293 R2): a stationary "
                + "prop still requires a settled operator; a witness beyond the take distance, behind a wall, in the "
                + "other world or held by an operator in combat is refused; a moving escort pacing a moving witness "
                + "inside the take distance takes nobody on the first tick and takes him through "
                + "TryBeginCustodyServer when the 1.1 s dwell completes; the attachment then holds him on his seat for "
                + $"{followFrames} frames of walking ({witnessTravel:0.00} m travelled, worst {worstFollowSeat:0.000} m off the seat); "
                + $"a 12 m teleport of the escort keeps custody for {ticks} ticks with the witness on the new seat from the same "
                + $"frame (worst {worstApartSeat:0.000} m); only the escort's death releases him - outside he cowers, inside he "
                + "hides, his agent bound where the hold left him (\"" + outsideRelease + "\"; \"" + insideRelease + "\"); and "
                + "the re-take backoff refuses and then admits a real recapture.");
            Debug.Log("PASS witness recognition, cooperative approach and the attached march (#874 F02, #1293 R2): inside the "
                + retakeBackoff.ToString("0") + " s backoff a freed witness will not walk back to a soldier in plain "
                + "sight and past it he will; a wall between them refuses the recognition and removing it grants it; "
                + "of two visible soldiers he takes the nearer one and never alternates, and moves to the other only "
                + "when the first stops being a man who could hold him; his own walk closes the last "
                + closest.ToString("0.00") + " m and the production 1.1 s dwell takes him at a standstill; the escort "
                + "then walks him " + marched.ToString("0.00") + " m at a commanded " + fastestSpeed.ToString("0.00")
                + " m/s, his normal role speed " + normalSpeed.ToString("0.00") + " m/s with no escort cap, the witness "
                + "never more than " + worstMarchSeat.ToString("0.000") + " m off his seat; an obstruction holding the "
                + "witness's body for " + blockedFrames + " frames breaks nothing (worst " + worstBlockedSeat.ToString("0.000")
                + " m off the seat, the escort unslowed); and the stunned escort is what ends it (\"" + stunLine + "\").");

            // =========================================================================== C13
            // THE ESCORT'S OWN DECISION CORE.
            //
            // C1-C12 drove the WITNESS's brain against a soldier who was a real body on a real
            // navigator, but whose goals, orders and march were this file's. C13 stands the other
            // half up and hands both halves back to production: the real mission, its transport,
            // its director, its manifest and its planner, ONE eligible member and ONE free
            // witness, seven metres apart, neither acquired and neither holding anything.
            //
            // What drives it, and that is the whole case:
            //   - the member through BlacksiteSoldierBrain.Frame(), the one statement
            //     BlacksiteSoldierAI.Update's tail calls, on every simulated frame;
            //   - the witness through UpdateServerBehaviour, exactly as C7-C12 drive him;
            //   - the board through three passes of its own server tick, in the order
            //     BlacksiteRetrievalMissionController.UpdateServer runs them (Refresh, then
            //     AssignReservations, then Planner.Tick) and on the mission's own RefreshInterval
            //     rather than per frame, because a 4 Hz board is what the dwell is measured by.
            //
            // Nothing below reserves the record, elects the operator, writes a duty, issues a
            // destination, moves a body or begins a custody. The recognition, the election, the
            // planned approach, the standing movement request, the 1.1 s dwell, the take, the
            // replacement Extract order toward the transport's own boarding point, the commanded
            // speed and the attachment are production's, on a clock that really advanced.
            //
            // THE PRECISE NATIVE SEGMENT: free witness -> board reservation -> planned approach ->
            // dwell -> custody -> the first stretch of the extraction march, through a real
            // doorway pinch and out the far side. It stops there deliberately: boarding, the
            // Carried -> Loaded transition, the departure, the witness-knowledge intake, the
            // rendezvous loading and the return rule are NOT exercised and are not claimed. Each
            // needs a landed transport, a contract state or a rendezvous container this segment
            // has no business standing up, and none of them is the thing under test. The member
            // never arrives: the boarding point is sixty metres up the lane on purpose.
            //
            // The boundaries C13 adds to the ones this file already declares, all of them applied
            // HERE so that C1-C12 above ran without a single one of them:
            //   - the mission handle a spawned member resolves for itself (TryGetMission), and the
            //     six lifecycle answers a headless member has no way to have. These are
            //     BlacksiteEntranceTransferChecks' own list, minus its UsesBaton stub: the duty
            //     under test here comes from the RECORD, not from a baton raider's infiltration;
            //   - squad voice and the interaction gesture, which need audio and a rig;
            //   - combat and hazard perception answered as "no work", so the ORDER executor is the
            //     one that runs and the selection is deterministic;
            //   - vanilla's AI-node roam (StartSearch/StopSearch), because this fixture has no
            //     authored node graph. The dispatch around it is untouched: UpdateHidingServer
            //     still asks discovery first and the recognition second, and the roam is what he
            //     would do only if the recognition found nobody;
            //   - the replicated record list's dirty marking and its enumerator, the pair
            //     BlacksiteBackupChecks answers for the same list.
            //   - the member's own MonoBehaviour is disabled, exactly as NativeChecks disables
            //     every brain-driven soldier it hands to a fixture (the door, entrance and
            //     passage-recovery members are all built that way). The decision core is entered
            //     once per frame BY THIS FILE, and a live EnemyAI message loop beside it would be
            //     a second writer on the same body. His Start/Update/LateUpdate are patched away
            //     already; this closes vanilla's own EnemyAI.LateUpdate, which the soldier does
            //     not override and which the patch loop therefore never reached.
            void Boundary(MethodBase method, string what, string prefix)
            {
                Check(method != null, "#874 F11: a fixture boundary this segment needs is gone: " + what);
                Patch(method, prefix);
            }
            var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
            Boundary(AccessTools.Method(soldierType, "TryGetMission",
                new[] { missionType.MakeByRefType(), typeof(bool) }), "TryGetMission", nameof(MissionHandle));
            Boundary(AccessTools.Method(soldierType, "RequestSquadVoice"), "RequestSquadVoice", nameof(Skip));
            Boundary(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), "PlayWorldInteractionGesture", nameof(Skip));
            Boundary(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), "TryExecuteSelectedCombat", nameof(NoContact));
            // #1305 H (C3): the hazard hold exists only on the base DLL; where it does, it answers false.
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold)
                Boundary(hazardHold, "TickHazardAvoidance", nameof(FalseResult));
            foreach (string absent in new[]
                     { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                       "IsWaitingForTraversal", "IsShipGuard" })
                Boundary(AccessTools.PropertyGetter(soldierType, absent), absent, nameof(FalseResult));
            foreach (MethodInfo roam in typeof(EnemyAI).GetMethods(
                         BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (roam.Name == "StartSearch" || roam.Name == "StopSearch") Patch(roam, nameof(Skip));
            Boundary(AccessTools.PropertyGetter(missionType, "IsInitialized"), "IsInitialized", nameof(PerceivingMission));

            // ---- C13 world: the lane, the narrow passage and the real walls beside it ----
            BakeApproachField(ref approachSurface, ref approachMesh);
            float gateLeftEdge = GateOffsetX - GateWidth * .5f;
            float gateRightEdge = GateOffsetX + GateWidth * .5f;
            const float laneHalf = 3.5f;
            void Pinch(string name, float fromX, float toX)
            {
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = name;
                owned.Add(block);
                block.transform.position = EscortField
                    + new Vector3((fromX + toX) * .5f, 1.25f, (GateNearZ + GateFarZ) * .5f);
                block.transform.localScale = new Vector3(toX - fromX, 2.5f, GateFarZ - GateNearZ);
            }
            Pinch("WitnessAutonomousPinchLeft", -laneHalf, gateLeftEdge);
            Pinch("WitnessAutonomousPinchRight", gateRightEdge, laneHalf);
            Physics.SyncTransforms();
            Vector3 gateMiddle = EscortField + new Vector3(0f, 0f, (GateNearZ + GateFarZ) * .5f);
            Check(!NavMesh.SamplePosition(gateMiddle + new Vector3(-2f, 0f, 0f), out _, .4f, NavMesh.AllAreas),
                "#874 F11: the pinch has to be a real hole in the floor - a fixture whose obstruction "
                + "is decoration would measure an ideal march and call it a wait");
            Check(NavMesh.SamplePosition(gateMiddle + new Vector3(GateOffsetX, 0f, 0f), out _, .4f, NavMesh.AllAreas),
                "#874 F11: and the doorway through it has to be walkable, or nobody reaches the far side");

            // ---- C13 board: the real mission, transport, director, manifest and planner ----
            var autoHost = new GameObject("WitnessAutonomousMission");
            owned.Add(autoHost);
            autoHost.transform.position = EscortField + new Vector3(0f, 0f, 64f);
            var boardingPoint = new GameObject("BoardingPoint").transform;
            boardingPoint.SetParent(autoHost.transform, false);
            var doorApproach = new GameObject("DoorApproach").transform;
            doorApproach.SetParent(autoHost.transform, false);
            doorApproach.localPosition = new Vector3(0f, 0f, 2f);
            var autoMission = autoHost.AddComponent(missionType);
            var autoShip = autoHost.AddComponent(shipType);
            autonomousMission = autoMission;
            autonomousRecords = Get(autoMission, "ObjectiveSnapshots");
            Check(autonomousRecords != null, "#874 F11: the mission constructs its replicated record list in Awake");
            object autoBoard = Prop(autoMission, "Objectives");
            object autoPlanner = Prop(autoBoard, "Planner");
            object autoDirector = Prop(autoMission, "SquadDirector");
            Check(autoBoard != null && autoPlanner != null && autoDirector != null,
                "#874 F11: the mission owns its manifest, its planner and its squad director on the server");
            // The replicated writes the board makes for itself, on the same terms C1-C12's
            // _custodyEscort write is made: the list is real and its contents are native, and only
            // the ownership arbitration and the dirty marking an unspawned list cannot do are
            // answered here.
            Set(autonomousRecords, "m_NetworkBehaviour", autoMission);
            Boundary(AccessTools.Method(autonomousRecords.GetType(), "MarkNetworkObjectDirty"),
                "MarkNetworkObjectDirty", nameof(Skip));
            var recordEnumerator = AccessTools.Method(autonomousRecords.GetType(), "GetEnumerator");
            Check(recordEnumerator != null, "#874 F11: the record list exposes the enumerator the board walks");
            harmony.Patch(recordEnumerator, prefix: new HarmonyMethod(
                AccessTools.Method(typeof(WitnessCaptureChecks), nameof(SnapshotEnumerator))
                    .MakeGenericMethod(snapshotType)));
            patched.Add(recordEnumerator);
            object nativeRecords = Get(autonomousRecords, "m_List");
            var recordItem = AccessTools.Property(autonomousRecords.GetType(), "Item");
            object RecordAt(int index) => recordItem.GetValue(autonomousRecords, new object[] { index });

            // The squad's published route, which ConfigureRouteServer would have written. Setup:
            // no case below measures an entrance, and a zero vector there is a goal at the world
            // origin that nothing on this plate could ever answer.
            var autoNode = new GameObject("WitnessAutonomousNode");
            owned.Add(autoNode);
            autoNode.transform.position = EscortField + new Vector3(0f, 0f, -6f);
            Set(autoBoard, "_outsideSearchNodes", new[] { autoNode });
            Set(autoBoard, "_insideSearchNodes", new[] { autoNode });
            Vector3 autoEntrance = autoNode.transform.position;
            foreach (string route in new[]
                     { "_outsideMainEntrance", "_insideMainEntrance", "_outsideFireExit", "_insideFireExit" })
                Set(autoDirector, route, autoEntrance);

            // ---- C13 member: a real soldier with a real navigator, coordinator and brain ----
            var memberHost = new GameObject("WitnessAutonomousMember");
            owned.Add(memberHost);
            memberHost.transform.position = EscortField;
            var member = (EnemyAI)memberHost.AddComponent(soldierType);
            member.enabled = false;
            member.isEnemyDead = false;
            member.isOutside = true;
            if (member.enemyType == null) member.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            var memberAgent = memberHost.AddComponent<NavMeshAgent>();
            memberAgent.radius = .45f; memberAgent.height = 2.65f; memberAgent.speed = 3.6f;
            memberAgent.acceleration = 18f; memberAgent.angularSpeed = 270f; memberAgent.stoppingDistance = .9f;
            memberAgent.autoBraking = true; memberAgent.updatePosition = true;
            // His facing is the navigation's, not the fixture's: #1293 R2's seat is taken off his own
            // yaw, so the witness is held where a man walking would hold him.
            memberAgent.updateRotation = true;
            member.agent = memberAgent;
            var memberIdentity = memberHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(memberIdentity, MemberObjectId);
            TrySetNetworkBehaviourId(member, MemberObjectId);
            fixtureIdentities[MemberObjectId] = memberIdentity;
            Check(memberAgent.Warp(EscortField) && memberAgent.isOnNavMesh,
                "#874 F11: the member binds to the autonomous field");
            object memberNav = Prop(member, "Navigator");
            Call(memberNav, "Bind", memberAgent);
            // EnsureInteractions is the soldier's own runtime-component step; the coordinator
            // cannot be constructed before the agent is bound, so the fixture calls the same
            // method production calls rather than assuming Bind does it.
            Call(memberNav, "EnsureInteractions");
            Set(member, "_initialized", true);
            Set(member, "_index", 0);
            object spawnVariable = Get(member, "_spawnState");
            object spawnValue = Prop(spawnVariable, "Value");
            Set(spawnValue, "IsConfigured", true);
            Set(spawnValue, "Equipment", (byte)1);
            Set(spawnVariable, "m_InternalValue", spawnValue);
            ((System.Collections.IList)Get(autoBoard, "_members")).Add(member);
            Call(autoDirector, "RegisterMember", member);
            round.SpawnedEnemies.Add(member);
            // The member is initialised by hand above, so the fixture raises the Spawned decision
            // request Initialize raises.
            AccessTools.Method(soldierType, "RequestDecision").Invoke(member,
                new[] { Enum.Parse(soldierType.Assembly.GetType(soldierType.Namespace + ".BlacksiteDecisionCause", true), "Spawned") });

            // ---- C13 prisoner: the real witness, free, seven metres up the lane ----
            // He carries no extra collider, unlike C1-C12's witness: in the shipped game his body
            // sits outside collidersAndRoomMaskAndDefault, and a Default-layer box on him here
            // would refuse the board's own standing-point test at his own feet.
            var prisonerHost = new GameObject("WitnessAutonomousPrisoner");
            owned.Add(prisonerHost);
            prisonerHost.transform.position = EscortField + new Vector3(0f, 0f, 7f);
            var prisonerAgent = prisonerHost.AddComponent<NavMeshAgent>();
            prisonerAgent.radius = .44f; prisonerAgent.height = 2.55f; prisonerAgent.speed = 3.55f;
            prisonerAgent.stoppingDistance = 1.55f; prisonerAgent.updatePosition = true; prisonerAgent.updateRotation = false;
            var prisoner = (EnemyAI)prisonerHost.AddComponent(witnessType);
            prisoner.agent = prisonerAgent;
            prisoner.isOutside = true;
            prisoner.isEnemyDead = false;
            if (prisoner.enemyType == null) prisoner.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            prisoner.creatureVoice = prisonerHost.AddComponent<AudioSource>();
            prisoner.creatureSFX = prisonerHost.AddComponent<AudioSource>();
            prisoner.enemyBehaviourStates = (EnemyBehaviourState[])buildStates.Invoke(null, null);
            var prisonerIdentity = prisonerHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(prisonerIdentity, PrisonerObjectId);
            TrySetNetworkBehaviourId(prisoner, PrisonerObjectId);
            fixtureIdentities[PrisonerObjectId] = prisonerIdentity;
            round.SpawnedEnemies.Add(prisoner);
            Check(prisonerAgent.Warp(prisonerHost.transform.position) && prisonerAgent.isOnNavMesh,
                "#874 F11: the prisoner binds to the autonomous field");
            Physics.SyncTransforms();

            // ---- C13 record: registered Available and unclaimed, which is the objective identity
            // the discovery pass would have written and nothing more. Its phase, its carrier and
            // its position from here on are the board's.
            ulong noCarrier = (ulong)AccessTools.Field(manifestType, "NoCarrier").GetRawConstantValue();
            object freeRecord = Activator.CreateInstance(snapshotType);
            AccessTools.Field(snapshotType, "ObjectId").SetValue(freeRecord, PrisonerObjectId);
            AccessTools.Field(snapshotType, "CarrierId").SetValue(freeRecord, noCarrier);
            AccessTools.Field(snapshotType, "Kind").SetValue(freeRecord, Enum.Parse(kindType, "Witness"));
            AccessTools.Field(snapshotType, "Phase").SetValue(freeRecord, Enum.Parse(phaseType, "Available"));
            AccessTools.Field(snapshotType, "Position").SetValue(freeRecord, prisonerHost.transform.position);
            AccessTools.Field(snapshotType, "Outside").SetValue(freeRecord, true);
            Call(nativeRecords, "Add", freeRecord);
            Check((int)Prop(autonomousRecords, "Count") == 1,
                "#874 F11: the board carries exactly the one witness record this segment is about");

            // ---- C13 drivers and readers ----
            object memberBrain = Prop(member, "Brain");
            var memberFrame = AccessTools.Method(memberBrain.GetType(), "Frame");
            Check(memberFrame != null, "#874 F11: the member owns the decision core Update's tail calls");
            var refreshRecord = AccessTools.Method(manifestType, "Refresh");
            var assignReservations = AccessTools.Method(manifestType, "AssignReservations");
            var plannerPass = AccessTools.Method(autoPlanner.GetType(), "Tick");
            var tryGetOrder = AccessTools.Method(autoPlanner.GetType(), "TryGetOrder");
            var rallySight = AccessTools.Method(witnessType, "HasRallyLineOfSight");
            Check(refreshRecord != null && assignReservations != null && plannerPass != null
                    && tryGetOrder != null && rallySight != null,
                "#874 F11: the board's own passes, its one order read and the recognition's sight test are reachable");
            float refreshInterval = (float)AccessTools.Field(missionType, "RefreshInterval").GetRawConstantValue();
            float rallyRange = (float)AccessTools.Field(witnessType, "RallySightDistance").GetRawConstantValue();
            object coordinator = Prop(member, "_interactionCoordinator");
            Check(coordinator != null,
                "#874 F11: EnsureInteractions builds the interaction coordinator once the agent is bound");

            float nextBoardAt = -1f;
            void BoardPass()
            {
                if (Time.time < nextBoardAt) return;
                nextBoardAt = Time.time + refreshInterval;
                refreshRecord.Invoke(autoBoard, new object[] { 0 });
                assignReservations.Invoke(autoBoard, null);
                plannerPass.Invoke(autoPlanner, new object[] { Time.time });
            }
            // #1293 R1: the mission's Update runs the squad director's perception pass on every server
            // frame, before the board's refresh. It publishes the witness's Live row (and its sight
            // bits), which the board's standing-point test resolves him by; it keeps its own 0.1 s clock.
            // The mission is a server for its pass through the shipped setter: the installed
            // NetworkBehaviour.IsServer is an auto-property the JIT inlines into UpdatePerceptionServer,
            // so the fixture-wide getter prefix above never reaches the pass once an earlier fixture in
            // the same run (RifleTargetChecks' stranded survivor) has compiled it.
            var perceptionPass = AccessTools.Method(autoDirector.GetType(), "UpdatePerceptionServer");
            var missionIsServer = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
            void PerceptionPass()
            {
                perceivingMission = autoMission;
                missionIsServer.SetValue(autoMission, true);
                try { perceptionPass.Invoke(autoDirector, null); }
                finally { perceivingMission = null; missionIsServer.SetValue(autoMission, false); }
            }
            // #1305 S: the member's order, or the empty order when he holds no assignment (no order).
            object MemberOrder()
            {
                object[] args = { member, null };
                tryGetOrder.Invoke(autoPlanner, args);
                return args[1];
            }
            string RecordPhase() => AccessTools.Field(snapshotType, "Phase").GetValue(RecordAt(0)).ToString();
            ulong RecordCarrier() => (ulong)AccessTools.Field(snapshotType, "CarrierId").GetValue(RecordAt(0));
            bool Held() => (bool)Prop(prisoner, "IsInCustody");
            bool Requesting() => (bool)Get(coordinator, "_hasDesiredDestination");
            Vector3 Requested() => (Vector3)Get(coordinator, "_desiredDestination");
            // #1293 R2: the member's pose at the end of the last tick, which the prisoner's attachment
            // may have written him from (SeatError), and the seat error measured at the top of the
            // current frame, before any tick moves anybody; -1 while he is not held.
            Vector3 memberWas = memberHost.transform.position;
            float memberYawWas = memberHost.transform.eulerAngles.y;
            float seatError = -1f;
            float Range() => Vector3.Distance(prisonerHost.transform.position, memberHost.transform.position);
            float Pace() => (float)commandedSpeed.Invoke(member, null);
            string Where(Vector3 point) => (point - EscortField).ToString("0.00");
            // Every bounded wait below reports the same six facts, so a row that times out says
            // WHICH half of the chain stopped rather than only that it did.
            string Trace()
            {
                object order = MemberOrder();
                return "duty=" + Prop(order, "DutyKind")
                    + ", goal=" + Where((Vector3)Prop(order, "Destination"))
                    + ", request=" + (Requesting() ? Where(Requested()) : "none")
                    + ", record=" + RecordPhase() + "/carrier=" + RecordCarrier()
                    + ", custody=" + Held() + ", witnessState=" + prisoner.currentBehaviourStateIndex
                    + ", seat=" + seatError.ToString("0.000") + ", range=" + Range().ToString("0.00")
                    + ", pace=" + Pace().ToString("0.00")
                    + ", member=" + Where(memberHost.transform.position)
                    + ", witness=" + Where(prisonerHost.transform.position);
            }
            // One bounded run of both decision loops and the board's own tick, on real frames.
            // `until` is tested BEFORE each tick so a run ends on the tick that satisfied it, and
            // `observe` runs immediately after each tick, exactly as the entrance-transfer
            // fixture's own Decide does. #1293 R2: the seat is measured at the top of each frame,
            // before the ticks, against the pose the previous frame's ticks left.
            async Task<float> Drive(float seconds, Func<bool> until, Action observe = null)
            {
                float from = Time.time;
                while (Time.time - from < seconds && (until == null || !until()))
                {
                    memberWas = memberHost.transform.position;
                    memberYawWas = memberHost.transform.eulerAngles.y;
                    await NextFrame();
                    seatError = Held()
                        ? SeatError(custodySeat, memberHost.transform, prisonerHost.transform, memberWas, memberYawWas)
                        : -1f;
                    PerceptionPass();
                    BoardPass();
                    memberFrame.Invoke(memberBrain, null);
                    brainTick.Invoke(prisoner, null);
                    if (observe != null) observe();
                }
                return Time.time - from;
            }

            // ------------------------------------------------------------------ C13.1 the start
            // Both free, apart, and genuinely able to see each other. If any of this is untrue the
            // rest of the segment is measuring something other than an autonomous acquisition.
            Check(RecordPhase() == "Available" && RecordCarrier() == noCarrier,
                "#874 F11: the segment starts with an unclaimed witness record, saw "
                + RecordPhase() + "/" + RecordCarrier());
            Check(!Held(), "#874 F11: and with nobody holding him");
            float startRange = Range();
            // The acquisition's own measurement baseline, taken HERE rather than after the board
            // has claimed him. He is already in the walk by the first tick, so a window opened
            // later credits neither body with the ground it had already covered - which is what
            // made the 2026-09-22 r11 run measure 0.96 m of a walk that began before it looked.
            Vector3 memberStart = memberHost.transform.position;
            Vector3 prisonerStart = prisonerHost.transform.position;
            Check(startRange > 5f && startRange < rallyRange,
                "#874 F11: the two start several metres apart and inside the recognition's own range - "
                + startRange.ToString("0.00") + " m against " + rallyRange.ToString("0.00") + " m");
            Check(startRange > takeDistance * 3f,
                "#874 F11: and nowhere near the take gate, so the last metres have to be walked");
            Check((bool)rallySight.Invoke(prisoner, new object[] { member }),
                "#874 F11: with a real, unobstructed line between them - the pinch is far enough up "
                + "the lane that it occludes the march and never the join");

            // -------------------------------------------------------- C13.2 the board's own claim
            float claimSpent = await Drive(3f, () => RecordPhase() != "Available");
            Check(RecordPhase() == "Reserved" && RecordCarrier() == MemberObjectId,
                "#874 F11: the board's own reservation pass puts the witness on the one eligible member "
                + "inside " + claimSpent.ToString("0.00") + " s; nothing here wrote a carrier - " + Trace());
            // An order's identity here is WHERE IT SENDS HIM, never the planner's own duty-kind
            // token. That token is internal vocabulary - BlacksiteMemberOrder.DutyKind is a
            // BlacksiteJobKind, the planner's intent, not the squad-order kind - and a row that
            // spelled it would fail the day it is renamed while the behaviour was untouched. It
            // stays in the failure trace, where a name is worth having, and out of every claim.
            object approachOrder = MemberOrder();
            Vector3 approachGoal = (Vector3)Prop(approachOrder, "Destination");
            Check(Vector3.Distance(approachGoal, prisonerHost.transform.position) < 2f,
                "#874 F11: the planner's own order for the reserved member is the MAN himself, resolved "
                + "by the board's own standing-point test - goal " + Where(approachGoal)
                + " against a witness at " + Where(prisonerHost.transform.position) + " - " + Trace());
            // The decision loop's own half of it. Bounded rather than sampled on one tick: the
            // brain resolves the duty board on the decision its order raises, not on a frame the
            // fixture picks, and that timing is production's.
            float requestSpent = await Drive(2f, () => Requesting());
            Check(Requesting(),
                "#874 F11: the decision loop has to turn that order into a standing movement request - "
                + requestSpent.ToString("0.00") + " s and none was made - " + Trace());
            Check(Vector3.Distance(Requested(), prisonerHost.transform.position) < 3f,
                "#874 F11: and the request is for the man, not for somewhere else - asked for "
                + Where(Requested()) + " with the witness at " + Where(prisonerHost.transform.position));

            // ------------------------------------------------------- C13.3 the cooperative take
            // Both halves walk. He is recognised and joins; the member closes his share under his
            // own order; the board's 1.1 s dwell completes and the take is production's. What the
            // two of them walked is measured from C13.1's baseline, over the whole acquisition.
            bool recognised = false;
            float closestJoin = float.MaxValue;
            // Where his own walk ended: the first tick on which he stands in his own hold band
            // (_rallyStanding: his agent stopped by his own brain) or, if he never does, the tick of
            // the take. The observer runs after the ticks and before the frame's agent step and its
            // LateUpdate, so the body read there is where his last walking step put him - nothing the
            // attachment's seat or a body pressing on a standing man does afterwards is his walk.
            var rallyStandingField = AccessTools.Field(witnessType, "_rallyStanding");
            Check(rallyStandingField != null, "#874 F11: the witness owns his rally hold flag (_rallyStanding)");
            bool RallyStanding() => (bool)rallyStandingField.GetValue(prisoner);
            Vector3 rallyWalkEnd = prisonerHost.transform.position, rallyMemberAt = memberHost.transform.position;
            string rallyWalkEndedBy = null, rallyWalkTrace = null;
            float joinSpent = await Drive(14f, Held, () =>
            {
                if (prisoner.currentBehaviourStateIndex == rallyState) recognised = true;
                float range = Range();
                if (range < closestJoin) closestJoin = range;
                if (rallyWalkEndedBy == null)
                {
                    rallyWalkEnd = prisonerHost.transform.position;
                    rallyMemberAt = memberHost.transform.position;
                    rallyWalkEndedBy = RallyStanding() ? "he stood in his hold band" : Held() ? "the take" : null;
                    if (rallyWalkEndedBy != null) rallyWalkTrace = Trace();
                }
            });
            Check(recognised,
                "#874 F11: the witness has to recognise the member and start walking to him - he never left "
                + "state " + prisoner.currentBehaviourStateIndex + " in " + joinSpent.ToString("0.00")
                + " s, closest approach " + closestJoin.ToString("0.00") + " m - " + Trace());
            Check(Held(),
                "#874 F11: and the pair has to reach the board's 1.1 s dwell and the take on its own - closest "
                + "approach " + closestJoin.ToString("0.00") + " m against a gate of "
                + takeDistance.ToString("0.00") + " m after " + joinSpent.ToString("0.00") + " s - " + Trace());
            Check(joinSpent >= 1.1f,
                "#874 F11: a take can never be faster than the board's own dwell, spent "
                + joinSpent.ToString("0.00") + " s");
            Check((bool)AccessTools.Method(witnessType, "IsEscortedBy").Invoke(prisoner, new object[] { member }),
                "#874 F11: and it is the member the board planned who holds him - " + Trace());
            float memberTravel = Vector3.Distance(memberStart, memberHost.transform.position);
            float prisonerTravel = Vector3.Distance(prisonerStart, rallyWalkEnd);
            Vector3 prisonerStep = rallyWalkEnd - prisonerStart;
            float reissueMetres = (float)AccessTools.Field(witnessType, "RallyReissueMetres").GetRawConstantValue();
            // The member's share. He is the one under an order and the one the board sent, so the
            // bar is the scenario's own separation rather than a chosen metre: he has to have
            // covered the bulk of it on his own legs.
            Check(memberTravel > startRange * .5f,
                "#874 F11: the member has to walk the bulk of the separation himself - he covered "
                + memberTravel.ToString("0.00") + " m of a " + startRange.ToString("0.00")
                + " m gap - " + Trace());
            // His own half, stated as what it is rather than as a share he does not own. HOW FAR
            // he has to come is the member's to decide - the member is the one under an order and
            // the one who covers the ground - so the claim is that his body went TOWARD the man,
            // by more than the threshold his own rally walk counts the man as having moved at all
            // (RallyReissueMetres). A standing man cannot satisfy it and a pinned metre would have
            // been asserting a split neither of them owns.
            Check(prisonerTravel > reissueMetres,
                "#874 F11: the witness has to take a real walk of his own, not a settle - he covered "
                + prisonerTravel.ToString("0.00") + " m against the " + reissueMetres.ToString("0.00")
                + " m at which his own walk counts a point as having moved - " + Trace());
            Check(Vector3.Dot(prisonerStep.normalized, (memberStart - prisonerStart).normalized) > .9f,
                "#874 F11: and every metre of it toward the man he recognised, not away or across - "
                + "his walk ended (" + (rallyWalkEndedBy ?? "never") + ") at " + Where(rallyWalkEnd) + " from "
                + Where(prisonerStart) + " with the member starting at " + Where(memberStart) + " and then at "
                + Where(rallyMemberAt) + " - at that tick " + (rallyWalkTrace ?? Trace()));
            Check(RecordPhase() == "Carried",
                "#874 F11: the board's record follows that take into Carried, was " + RecordPhase());

            // ------------------------------------------- C13.4 the mission's extraction approach
            // On the destination again rather than on a duty-kind token, and bounded by the
            // planner's own replan cadence rather than by a tick: the duty board is not re-planned
            // on the frame the phase changes, and that cadence is production's.
            Vector3 boarding = (Vector3)Prop(autoShip, "BoardingPosition");
            float replanSpent = await Drive(5f,
                () => Vector3.Distance((Vector3)Prop(MemberOrder(), "Destination"), boarding) < 1.5f);
            Vector3 extractGoal = (Vector3)Prop(MemberOrder(), "Destination");
            Check(Vector3.Distance(extractGoal, boarding) < 1.5f,
                "#874 F11: a carried witness replans his escort onto the transport's own boarding point "
                + "- after " + replanSpent.ToString("0.00") + " s the goal was still " + Where(extractGoal)
                + " against a boarding point at " + Where(boarding) + " - " + Trace());
            Check(Vector3.Distance(extractGoal, prisonerHost.transform.position) > 5f,
                "#874 F11: and it is a genuinely different place from the approach he has just finished, "
                + "not the same goal re-stamped - goal " + Where(extractGoal) + ", witness "
                + Where(prisonerHost.transform.position));

            // ------------------------------------------------ C13.5 - C13.7 the attached march
            // Up the lane to the pinch (C13.5), through it and clear (C13.6) and two seconds on
            // (C13.7), on the member's decision loop alone. Nothing here writes a destination or a
            // speed: Brain.Frame's own ApplyAgentMoveSpeed is the only writer of agent.speed, and it
            // is the production arbitration that decides it. #1293 R2: on every frame of all three
            // the arbitration's role term and command are the member's normal role speed - no escort
            // cap - custody holds, and the witness is on his seat, through the 1.7 m doorway too: the
            // pinch is on the member's route, and the man he holds goes through it at his side.
            Vector3 marchFrom = memberHost.transform.position;
            float worstSeat13 = 0f, worstRoleGap13 = 0f, worstCommandGap13 = 0f, normalRole13 = 0f, fastestCommand13 = 0f;
            int heldFrames13 = 0;
            void Attached(string stretch)
            {
                // The trace is built on the FAILING frame only: this runs several hundred times
                // and a per-frame diagnostic string would be the loop's whole cost.
                if (!Held())
                    Check(false, "#1293 R2 " + stretch + ": custody holds on every frame of the march - " + Trace());
                if (seatError > SeatTolerance)
                    Check(false, "#1293 R2 " + stretch + ": the witness is on his seat on every frame of the march - " + Trace());
                worstSeat13 = Mathf.Max(worstSeat13, seatError);
                float roleTerm13 = RoleOf(member, out float normalRole, out float command);
                normalRole13 = normalRole;
                worstRoleGap13 = Mathf.Max(worstRoleGap13, normalRole - roleTerm13);
                worstCommandGap13 = Mathf.Max(worstCommandGap13, normalRole - command);
                fastestCommand13 = Mathf.Max(fastestCommand13, command);
                heldFrames13++;
            }
            float marchSpent = await Drive(12f,
                () => memberHost.transform.position.z >= EscortField.z + GateNearZ - .5f,
                () => Attached("C13.5 the march"));
            float marched13 = memberHost.transform.position.z - marchFrom.z;
            Check(memberHost.transform.position.z >= EscortField.z + GateNearZ - .5f,
                "#874 F11: the member has to walk his prisoner up the lane toward the boarding point under "
                + "his own order - he made " + marched13.ToString("0.00") + " m in "
                + marchSpent.ToString("0.00") + " s - " + Trace());
            float clearSpent = await Drive(10f,
                () => memberHost.transform.position.z >= EscortField.z + GateFarZ + 1.5f,
                () => Attached("C13.6 the pinch"));
            Check(memberHost.transform.position.z >= EscortField.z + GateFarZ + 1.5f,
                "#874 F11: the escort has to clear the narrow passage under his own order inside "
                + clearSpent.ToString("0.00") + " s - " + Trace());
            // Settled, not merely touched: two further seconds of ordinary marching, so no single
            // frame answers the rows above.
            await Drive(2f, null, () => Attached("C13.7 beyond the pinch"));
            Check(worstRoleGap13 < .001f && worstCommandGap13 < .01f,
                "#1293 R2 C13: an escort walking his prisoner out walks at his normal role speed - the arbitration's "
                + "role term fell " + worstRoleGap13.ToString("0.000") + " m/s and its command "
                + worstCommandGap13.ToString("0.000") + " m/s below the " + normalRole13.ToString("0.00")
                + " m/s of his pace");
            Check(RecordPhase() == "Carried" && RecordCarrier() == MemberObjectId,
                "#874 F11: and the board still says this member is walking him out, saw "
                + RecordPhase() + "/" + RecordCarrier());
            Check(Vector3.Distance(memberHost.transform.position, boarding) > 5f,
                "#874 F11: the segment stops short of the transport on purpose - boarding, the "
                + "Carried -> Loaded transition and the departure are not exercised and are not claimed; "
                + "the member is still " + Vector3.Distance(memberHost.transform.position, boarding).ToString("0.00")
                + " m out");

            Debug.Log("PASS autonomous witness acquisition and escort (#874 F11, #1293 R2): on the real mission, "
                + "transport, director, manifest and planner, one eligible member and one free witness "
                + startRange.ToString("0.00") + " m apart resolve the whole chain themselves - the board "
                + "reserves the record to him in " + claimSpent.ToString("0.00") + " s, the planner's own "
                + "order sends him to the man at his own live standing point, the decision core turns it "
                + "into the standing movement request, the witness recognises him and walks, and the "
                + "production 1.1 s dwell takes him after " + joinSpent.ToString("0.00") + " s at a closest "
                + "approach of " + closestJoin.ToString("0.00") + " m (member walked " + memberTravel.ToString("0.00")
                + " m, witness " + prisonerTravel.ToString("0.00") + " m); the board then replans him onto the "
                + "transport's boarding point in " + replanSpent.ToString("0.00") + " s and he walks "
                + marched13.ToString("0.00") + " m to the pinch, through it and two seconds beyond under Brain.Frame "
                + "alone: " + heldFrames13 + " frames with custody held, the role term his normal "
                + normalRole13.ToString("0.00") + " m/s (commanded up to " + fastestCommand13.ToString("0.00")
                + " m/s) and the witness never more than " + worstSeat13.ToString("0.000") + " m off his seat. "
                + "Boarding, loading, the departure and everything multiplayer are NOT exercised here.");

            // =================================================================== R2_UNBOUND_NOT_OFFERED
            // #1293 R2: a witness whose agent found no navmesh at his release is offered to nobody until
            // his own per-tick retry binds him, and a reservation standing when he goes unbound is
            // released once. C13's own mission, transport, director, manifest, planner, member and
            // witness, continued from the march: the member still holds him.
            //
            // Production: the board's Release (through DropCarrier, its external entry), the release and
            // its hand-off bind, his retry in UpdateServerBehaviour, Refresh, AssignReservations,
            // SelectOperator, the planner's tick with its claim-ledger sweep, and the seat's hold and
            // hand-back (EnterShipHoldServer, LeaveShipHoldServer). Emulated: the drop's trigger
            // (DropCarrier is called the way the transport leaving without its carrier calls it - #1305 J2:
            // cause HolderLost - so the
            // member stays alive and eligible); the hole (his body is put 3 m up beside the lane,
            // outside the bake, in the frame of the release, and later onto the lane); and in the last
            // stage the seat's hold and hand-back are driven directly in one step, as R2 A1b drives
            // LoadWitnessRecordServer, on a man the board has just reserved.
            // The mission is a server for its board passes through the shipped IsServer setter, as
            // RunCarrierRows serves its actors, so the claim ledger is live. One PASS or FAIL line; a
            // FAIL is thrown with the others below (rule 8).
            const string UnboundRow = "R2_UNBOUND_NOT_OFFERED";
            var unboundVerdicts = new List<string>();
            string unboundFacts = "nothing released";
            ObjectiveLines.Clear();
            captureObjectiveLines = true;
            try
            {
                string him = "witness=" + PrisonerObjectId + ",", objectTag = "object=" + PrisonerObjectId + ",";
                var unboundField = AccessTools.Field(witnessType, "_agentUnbound")
                    ?? throw new MissingMemberException("the fixture member WhistleblowerEnemyAI._agentUnbound is gone");
                bool Unbound() => (bool)unboundField.GetValue(prisoner);
                var dropCarrier = AccessTools.Method(manifestType, "DropCarrier")
                    ?? throw new MissingMemberException("the fixture member BlacksiteObjectiveManifestController.DropCarrier is gone");
                var enterHold = AccessTools.Method(witnessType, "EnterShipHoldServer")
                    ?? throw new MissingMemberException("the fixture member WhistleblowerEnemyAI.EnterShipHoldServer is gone");
                var leaveHold = AccessTools.Method(witnessType, "LeaveShipHoldServer")
                    ?? throw new MissingMemberException("the fixture member WhistleblowerEnemyAI.LeaveShipHoldServer is gone");
                object broker = Prop(Prop(autoMission, "Blackboard"), "Broker");
                object objectiveKey = AccessTools.Method(assembly.GetType(Ns + "BlacksiteResourceKey", true), "Objective")
                    .Invoke(null, new object[] { PrisonerObjectId });
                var holderOf = AccessTools.Method(broker.GetType(), "TryGetHolder");
                // The claim ledger's lease on this record's carrier slot, Objective(id), if any.
                bool Lease(out ulong holder, out float grantedAt)
                {
                    object[] args = { objectiveKey, null };
                    bool held = (bool)holderOf.Invoke(broker, args);
                    holder = held ? (ulong)AccessTools.Field(args[1].GetType(), "Holder").GetValue(args[1]) : 0UL;
                    grantedAt = held ? (float)AccessTools.Field(args[1].GetType(), "GrantedAt").GetValue(args[1]) : -1f;
                    return held;
                }
                var retryStamps = (IDictionary)Get(autoBoard, "_retryAt");
                var probeFailures = (IDictionary)Get(autoBoard, "_pickupProbeFailures");
                var jobs = (IDictionary)Get(autoBoard, "_jobs");
                float RetryStamp() => retryStamps.Contains(PrisonerObjectId) ? (float)retryStamps[PrisonerObjectId] : -1f;
                int Probes() => probeFailures.Contains(PrisonerObjectId) ? (int)probeFailures[PrisonerObjectId] : 0;
                int Generation() => jobs.Contains(PrisonerObjectId) ? (int)Prop(jobs[PrisonerObjectId], "Generation") : 0;
                bool AttemptOpen() => jobs.Contains(PrisonerObjectId) && (bool)Prop(jobs[PrisonerObjectId], "AttemptOpen");
                List<string> CustodyFor(int from)
                    => CustodyLines.GetRange(from, CustodyLines.Count - from).FindAll(line => line.Contains(him));
                List<string> ObjectiveFor(int from)
                    => ObjectiveLines.GetRange(from, ObjectiveLines.Count - from).FindAll(line => line.Contains(objectTag));
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                // No navmesh within twice the bind's sample radius and nothing under him for 40 m.
                bool Hole(Vector3 at) => !NavMesh.SamplePosition(at, out _, 2f, NavMesh.AllAreas)
                    && !Physics.Raycast(at + Vector3.up * .5f, Vector3.down, 40f, mask, QueryTriggerInteraction.Ignore);
                float nextServedPassAt = -1f;
                void ServedBoardPass()
                {
                    if (Time.time < nextServedPassAt) return;
                    nextServedPassAt = Time.time + refreshInterval;
                    missionIsServer.SetValue(autoMission, true);
                    try
                    {
                        refreshRecord.Invoke(autoBoard, new object[] { 0 });
                        assignReservations.Invoke(autoBoard, null);
                        plannerPass.Invoke(autoPlanner, new object[] { Time.time });
                    }
                    finally { missionIsServer.SetValue(autoMission, false); }
                }
                // One real frame: the director's pass, the board, the member's brain, the witness's brain.
                async Task ServedTick()
                {
                    await NextFrame();
                    PerceptionPass();
                    ServedBoardPass();
                    memberFrame.Invoke(memberBrain, null);
                    brainTick.Invoke(prisoner, null);
                }
                async Task<float> Live(float seconds, Func<bool> until, Action observe)
                {
                    float from = Time.time;
                    while (Time.time - from < seconds && (until == null || !until()))
                    {
                        await ServedTick();
                        observe?.Invoke();
                    }
                    return Time.time - from;
                }

                // ---- stage 1: the board lets him go over a hole ----
                if (!Held() || RecordPhase() != "Carried" || RecordCarrier() != MemberObjectId)
                    throw new InvalidOperationException("premise: C13 leaves the member holding him - " + Trace());
                await NextFrame();
                Vector3 hole = new Vector3(EscortField.x + 12f, EscortField.y + 3f, memberHost.transform.position.z);
                if (!Hole(hole))
                    throw new InvalidOperationException("premise: the hole at " + Where(hole) + " has navmesh or a floor under it");
                prisonerHost.transform.position = hole;
                Physics.SyncTransforms();
                int custodyFrom = CustodyLines.Count;
                missionIsServer.SetValue(autoMission, true);
                try
                {
                    dropCarrier.Invoke(autoBoard, new object[] { member,
                        Enum.Parse(assembly.GetType(Ns + "BlacksiteReleaseCause", true), "HolderLost"),
                        UnboundRow + ": the transport left without its carrier" });
                }
                finally { missionIsServer.SetValue(autoMission, false); }
                float releasedAt = Time.time;
                string breakLine = CustodyFor(custodyFrom).Find(line => line.Contains("event=broken")) ?? "no event=broken line";
                bool leasedAtRelease = Lease(out ulong releaseHolder, out _);
                float retryStamp = RetryStamp();
                int probesAtRelease = Probes(), generationAtRelease = Generation();
                bool stranded = (bool)Prop(Prop(member, "Navigator"), "IsStranded");
                unboundFacts = "released at " + Where(hole) + ": " + breakLine;
                if (Held() || !Unbound())
                    throw new InvalidOperationException("premise: the release has to leave him free and unbound over the hole - held="
                        + Held() + ", unbound=" + Unbound() + ", " + breakLine);
                if (RecordPhase() != "Available" || RecordCarrier() != noCarrier || member.isEnemyDead || stranded)
                    throw new InvalidOperationException("premise: the drop leaves his record Available and the member free and "
                        + "eligible - record " + RecordPhase() + "/" + RecordCarrier() + ", dead=" + member.isEnemyDead
                        + ", stranded=" + stranded);

                // ---- stage 2: unbound, with a free eligible member standing by ----
                // Past the drop's own retry stamp by at least a second and a half, and never under 3 s,
                // so the board's every reason to wait has expired well inside the window.
                int objectiveFrom = ObjectiveLines.Count;
                float window = Mathf.Max(3f, retryStamp - Time.time + 1.5f);
                string firstClaim = null, firstLease = null, boundEarly = null;
                bool leaseGone = !leasedAtRelease;
                int passes = 0;
                float lastPassAt = nextServedPassAt;
                float watched = await Live(window, null, () =>
                {
                    string since = "+" + (Time.time - releasedAt).ToString("0.00") + " s";
                    if (nextServedPassAt != lastPassAt) { passes++; lastPassAt = nextServedPassAt; }
                    if (firstClaim == null && (RecordPhase() != "Available" || RecordCarrier() != noCarrier))
                        firstClaim = since + ": record " + RecordPhase() + "/carrier=" + RecordCarrier();
                    bool leased = Lease(out ulong holder, out float granted);
                    if (!leased) leaseGone = true;
                    else if (firstLease == null && (leaseGone || granted >= releasedAt))
                        firstLease = since + ": holder " + holder + ", granted at +" + (granted - releasedAt).ToString("0.00") + " s";
                    if (boundEarly == null && !Unbound()) boundEarly = since;
                });
                List<string> windowCustody = CustodyFor(custodyFrom);
                List<string> windowObjective = ObjectiveFor(objectiveFrom);
                // The squad's focus line names the record it stages on; it is no commitment to him.
                List<string> windowClaims = windowObjective.FindAll(line => !line.StartsWith("event=focus"));
                string reservedLine = windowClaims.Find(line => line.StartsWith("reserved "));
                bool leasedAtEnd = Lease(out ulong endHolder, out _);
                if (boundEarly != null)
                    unboundVerdicts.Add("premise: he bound on his own at " + boundEarly + " with no floor under him");
                if (reservedLine != null)
                    unboundVerdicts.Add("the board reserved the unbound witness: " + reservedLine);
                if (firstClaim != null)
                    unboundVerdicts.Add("his record left Available/unreserved while he was unbound at " + firstClaim);
                if (reservedLine == null && windowClaims.Count > 0)
                    unboundVerdicts.Add("the board logged him while he was unbound (" + windowClaims.Count + " line(s)): " + windowClaims[0]);
                if (firstLease != null)
                    unboundVerdicts.Add("Objective(" + PrisonerObjectId + ") was leased after the release at " + firstLease);
                if (leasedAtEnd)
                    unboundVerdicts.Add("Objective(" + PrisonerObjectId + ") is still leased to " + endHolder + " "
                        + watched.ToString("0.00") + " s after the release");
                if (RetryStamp() != retryStamp)
                    unboundVerdicts.Add("his retry stamp moved from +" + (retryStamp - releasedAt).ToString("0.00") + " s to +"
                        + (RetryStamp() - releasedAt).ToString("0.00") + " s while he was unbound");
                if (Probes() != probesAtRelease)
                    unboundVerdicts.Add("his standing point was probed while he was unbound: " + probesAtRelease + " -> " + Probes());
                if (Generation() != generationAtRelease)
                    unboundVerdicts.Add("an attempt was opened on him while he was unbound: generation "
                        + generationAtRelease + " -> " + Generation());
                if (windowCustody.Count != 1 || !windowCustody[0].Contains("event=broken") || !windowCustody[0].Contains("bound=False"))
                    unboundVerdicts.Add("exactly one [UAT][Custody] line for him, the break with bound=False, was expected - saw "
                        + windowCustody.Count + ": " + string.Join(" | ", windowCustody));
                unboundFacts += "; unbound for " + watched.ToString("0.00") + " s (" + passes + " board passes, retry stamp at +"
                    + (retryStamp - releasedAt).ToString("0.00") + " s) beside member " + Where(memberHost.transform.position)
                    + " (eligible: alive, stranded=False): record " + RecordPhase() + "/carrier=" + RecordCarrier()
                    + ", Objective lease at release " + (leasedAtRelease ? "held by " + releaseHolder : "none") + ", at the end "
                    + (leasedAtEnd ? "held by " + endHolder : "none") + ", " + windowClaims.Count + " board line(s) naming him and "
                    + (windowObjective.Count - windowClaims.Count) + " squad focus line(s), " + windowCustody.Count + " custody line(s)";

                // ---- stage 3: floor under him ----
                if (!NavMesh.SamplePosition(new Vector3(EscortField.x - 2f, EscortField.y, hole.z), out NavMeshHit floorHit, .5f, NavMesh.AllAreas))
                    throw new InvalidOperationException("premise: no baked lane beside the hole at z " + (hole.z - EscortField.z).ToString("0.00"));
                int bindFrom = CustodyLines.Count, claimFrom = ObjectiveLines.Count;
                prisonerHost.transform.position = floorHit.position;
                Physics.SyncTransforms();
                await ServedTick();
                List<string> boundLines = CustodyFor(bindFrom);
                bool boundInOneTick = !Unbound();
                float bindClaimSpent = await Live(2f, () => RecordPhase() != "Available", null);
                List<string> afterBind = CustodyFor(bindFrom);
                string claimLine = ObjectiveFor(claimFrom).Find(line => line.StartsWith("reserved Witness"));
                bool leasedToMember = Lease(out ulong claimHolder, out _) && claimHolder == MemberObjectId;
                if (!boundInOneTick)
                    unboundVerdicts.Add("his retry did not bind him within one tick on the baked lane at " + Where(floorHit.position));
                if (boundLines.Count != 1 || !boundLines[0].Contains("event=bound") || !boundLines[0].Contains("bound=True")
                    || afterBind.Count != 1)
                    unboundVerdicts.Add("exactly one event=bound, bound=True line on that tick and no other was expected - saw "
                        + afterBind.Count + ": " + string.Join(" | ", afterBind));
                if (RecordPhase() != "Reserved" || RecordCarrier() != MemberObjectId || claimLine == null)
                    unboundVerdicts.Add("the board did not reserve him to the member within " + bindClaimSpent.ToString("0.00")
                        + " s of the bind (" + (claimLine ?? "no reserved Witness line") + ") - " + Trace());
                if (!leasedToMember)
                    unboundVerdicts.Add("premise: the reservation took no Objective lease for the member, so the ledger is not live "
                        + "and the lease claims above measured nothing");
                unboundFacts += "; on the lane his retry bound him in one tick (" + (boundLines.Count > 0 ? boundLines[0] : "no line")
                    + ") and the board reserved him to member " + MemberObjectId + " " + bindClaimSpent.ToString("0.00")
                    + " s later with the Objective lease " + (leasedToMember ? "granted" : "missing");

                // ---- stage 4: a reservation standing when he goes unbound is released once ----
                // The seat's hold and hand-back in one step, so the record is Reserved when it happens:
                // what a Loaded record handed back Available and re-reserved in that manifest tick meets
                // on the next tick, when TickWitnessBoardingServer hands the seat back.
                Vector3 secondHole = new Vector3(EscortField.x + 12f, EscortField.y + 3f, prisonerHost.transform.position.z);
                if (!Hole(secondHole))
                    throw new InvalidOperationException("premise: the second hole at " + Where(secondHole) + " has navmesh or a floor under it");
                int generationReserved = Generation(), handBackFrom = CustodyLines.Count, releaseFrom = ObjectiveLines.Count;
                enterHold.Invoke(prisoner, null);
                prisonerHost.transform.position = secondHole;
                Physics.SyncTransforms();
                leaveHold.Invoke(prisoner, null);
                if (!Unbound())
                    throw new InvalidOperationException("premise: the seat's hand-back over the second hole left him bound - "
                        + string.Join(" | ", CustodyFor(handBackFrom)));
                float releaseSpent = await Live(2f, () => RecordPhase() != "Reserved", null);
                bool released = RecordPhase() == "Available" && RecordCarrier() == noCarrier;
                bool openAfterRelease = AttemptOpen();
                string reclaimed = null, rebound = null;
                await Live(1.5f, null, () =>
                {
                    if (reclaimed == null && (RecordPhase() != "Available" || RecordCarrier() != noCarrier))
                        reclaimed = RecordPhase() + "/carrier=" + RecordCarrier();
                    if (rebound == null && !Unbound()) rebound = Where(prisonerHost.transform.position);
                });
                if (rebound != null)
                    unboundVerdicts.Add("premise: he bound again at " + rebound + " with no floor under him");
                string reReserved = ObjectiveFor(releaseFrom).Find(line => line.StartsWith("reserved "));
                if (!released)
                    unboundVerdicts.Add("the reservation standing when he went unbound was not released within "
                        + releaseSpent.ToString("0.00") + " s - " + Trace());
                else if (releaseSpent > refreshInterval + .05f)
                    unboundVerdicts.Add("the standing reservation was released after " + releaseSpent.ToString("0.00")
                        + " s, not on the board's next pass (" + refreshInterval.ToString("0.00") + " s)");
                if (released && openAfterRelease)
                    unboundVerdicts.Add("the record went Available with its attempt still open");
                if (reclaimed != null || reReserved != null || Generation() != generationReserved)
                    unboundVerdicts.Add("the board took him back while he was unbound: " + (reclaimed ?? "record Available")
                        + ", " + (reReserved ?? "no reserved line") + ", generation " + generationReserved + " -> " + Generation());
                unboundFacts += "; unbound again over " + Where(secondHole) + " by the seat's hold and hand-back ("
                    + string.Join(" | ", CustodyFor(handBackFrom)) + "), the standing reservation "
                    + (released ? "closed once in " + releaseSpent.ToString("0.00") + " s" : "still " + RecordPhase() + " after "
                        + releaseSpent.ToString("0.00") + " s") + ", then " + (reclaimed ?? "Available") + " for 1.5 s (generation "
                    + generationReserved + " -> " + Generation() + ")";
            }
            catch (Exception error)
            {
                Exception inner = error is TargetInvocationException wrapped && wrapped.InnerException != null
                    ? wrapped.InnerException : error;
                unboundVerdicts.Add("threw " + inner.GetType().Name + ": " + inner.Message);
            }
            finally { captureObjectiveLines = false; }
            if (unboundVerdicts.Count == 0) Debug.Log("PASS " + UnboundRow + ": " + unboundFacts);
            else
            {
                string unboundLine = "FAIL " + UnboundRow + ": " + string.Join(" || ", unboundVerdicts) + " (" + unboundFacts + ")";
                Debug.Log(unboundLine);
                DeferredFailures.Add(unboundLine);
            }

            // #1293 R2 (rule 8): a FAIL an R2 row printed instead of throwing fails the group here,
            // after every row in this file has printed its own line.
            if (DeferredFailures.Count > 0)
                throw new Exception("#1293 R2: " + DeferredFailures.Count + " R2 row failure(s): "
                    + string.Join(" || ", DeferredFailures));
        }
        finally
        {
            Time.captureDeltaTime = savedCaptureDeltaTime;
            // Teardown never masks an assertion: every step is attempted and every step's own
            // failure is reported rather than thrown over the check's result.
            void Step(Action step, string what)
            { try { step(); } catch (Exception error) { Debug.LogWarning($"[witness capture fixture] teardown {what}: {error.Message}"); } }

            Step(() => { if (mesh.valid) mesh.Remove(); }, "navmesh");
            Step(() => { if (surface != null) Object.DestroyImmediate(surface); }, "navmesh data");
            Step(() => { if (approachMesh.valid) approachMesh.Remove(); }, "approach navmesh");
            Step(() => { if (approachSurface != null) Object.DestroyImmediate(approachSurface); }, "approach navmesh data");
            // #874 F11: the mission handle is dropped BEFORE the bodies and the record list is
            // disposed AFTER them, because a destroyed member runs its own OnDestroy ->
            // Navigator.Dispose -> Coordinator.Interrupt -> RestoreWorldInteractionNavigation ->
            // ApplyNavigationSettings -> IsObjectiveCarrier, which asks the board whether it is
            // carrying anything. Production's own TryGetMission refuses the moment the mission
            // object is gone (it tests NetworkManager.Singleton and missionObject.IsSpawned), so
            // this handle has to refuse at the same moment; leaving it answering while the
            // teardown had already taken the replicated list away is what put a NullReference
            // inside FindCarrier in the 2026-09-22 r8 run. It is a fixture lifetime order, not a
            // production guard: on a spawned mission that list is never absent.
            autonomousMission = null;
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                GameObject victim = owned[i];
                Step(() => { if (victim != null) Object.DestroyImmediate(victim); }, "scene");
            }
            // Both boards' lists, after every body that could still ask one of them a question.
            Step(() => { if (captureRecords is IDisposable capture) capture.Dispose(); }, "capture objective snapshots");
            Step(() => { if (autonomousRecords is IDisposable list) list.Dispose(); }, "objective snapshots");
            foreach (MethodBase method in patched)
                Step(() => harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id), "unpatch " + method.Name);
            Step(() => Singleton(typeof(RoundManager), savedRound), "round manager");
            Step(() =>
            {
                Singleton(typeof(StartOfRound), savedStart);
                if (StartOfRound.Instance != null) StartOfRound.Instance.collidersAndRoomMaskAndDefault = savedMask;
            }, "start of round");
            witnessIdentity = null; escortIdentity = null; cargoIdentity = null; fakeManager = null;
            combatIntent = false;
            autonomousMission = null;
            fixtureIdentities.Clear();
            CustodyLines.Clear();
            ObjectiveLines.Clear();
            captureObjectiveLines = false;
            DeferredFailures.Clear();
        }
    }

    // A flat strip wide enough for the escort to walk the witness twelve metres down it.
    private static void BakeField(ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        var sources = new List<NavMeshBuildSource>
        {
            new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Field + new Vector3(0f, -.1f, -4f), Quaternion.identity, Vector3.one),
                size = new Vector3(16f, .2f, 40f),
                area = 0
            }
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field + new Vector3(0f, 0f, -4f), new Vector3(40f, 20f, 60f)), Vector3.zero, Quaternion.identity);
        Check(surface != null, "#964 recovery: the capture fixture floor must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    private static void TrySetNetworkBehaviourId(object behaviour, ulong id)
    {
        var property = AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId");
        if (property != null && property.CanWrite) property.SetValue(behaviour, id);
    }

    // #874 F11: C13's plate - an approach lane, a 1.7 m doorway cut through the wall across it at
    // z+17..z+20 and offset 1.6 m off the centre line, and the rest of the lane beyond it. The
    // only route up the lane is single file through that door, which is the narrow passage C13.6's
    // escort has to clear before the blocker goes in; it is NOT the blocker and is not claimed as
    // one. Fifty metres of lane past it, so the transport's boarding point is never reached and
    // this segment claims nothing about boarding.
    private static void BakeApproachField(ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        NavMeshBuildSource Plate(Vector3 centre, Vector3 size) => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(EscortField + centre, Quaternion.identity, Vector3.one),
            size = size,
            area = 0
        };
        // The doorway plate overlaps each lane by 0.3 m, so the bake cannot leave a seam where two
        // boxes merely abut and the door stays the only connection.
        const float laneHalf = 3.5f;
        var sources = new List<NavMeshBuildSource>
        {
            Plate(new Vector3(0f, -.1f, 4f), new Vector3(laneHalf * 2f, .2f, 26f)),
            Plate(new Vector3(GateOffsetX, -.1f, (GateNearZ + GateFarZ) * .5f),
                new Vector3(GateWidth, .2f, GateFarZ - GateNearZ + .6f)),
            Plate(new Vector3(0f, -.1f, 45f), new Vector3(laneHalf * 2f, .2f, 50f))
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(EscortField + new Vector3(0f, 0f, 30f), new Vector3(20f, 8f, 100f)),
            Vector3.zero, Quaternion.identity);
        Check(surface != null, "#874 F11: the autonomous escort field must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    // ============================================================================ #1293 R2
    // The carrier rows' own field: an L of baked lane, 98 m up from CarrierField and 98 m across at
    // its top, eight metres wide and overlapping at the corner, so the route a carrier walks is over
    // 150 m of navmesh with one real corner in it. Clear of every other field in this file.
    private static readonly Vector3 CarrierField = new Vector3(2240f, 0f, 2100f);
    private const ulong CarrierObjectId = 20121UL, CarriedObjectId = 20122UL;
    private const ulong PursuitWitnessObjectId = 20123UL, PursuitOperatorObjectId = 20124UL, PursuitHelperObjectId = 20125UL;
    // R2 A1b's own acceptance: 150 m of route (the longest the bake has if it is shorter, never under
    // 60 m), walked at an average body speed of at least 3.0 m/s with the first second excluded.
    private const float CarrierRouteMetres = 150f, CarrierRouteFloorMetres = 60f, CarrierAverageFloor = 3f;

    private static void BakeCarrierField(ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        NavMeshBuildSource Plate(Vector3 centre, Vector3 size) => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(CarrierField + centre, Quaternion.identity, Vector3.one),
            size = size,
            area = 0
        };
        var sources = new List<NavMeshBuildSource>
        {
            Plate(new Vector3(0f, -.1f, 45f), new Vector3(8f, .2f, 98f)),
            Plate(new Vector3(45f, -.1f, 90f), new Vector3(98f, .2f, 8f)),
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(CarrierField + new Vector3(45f, 0f, 45f), new Vector3(110f, 10f, 110f)),
            Vector3.zero, Quaternion.identity);
        if (surface == null) throw new InvalidOperationException("the carrier field does not bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    /// <summary>
    /// #1293 R2: rows R2 A1b and R2 A1b-pursuit, on their own baked L, board, transport, members and
    /// witnesses, all gone again before C1. Each prints exactly one PASS or FAIL line and never
    /// throws (rule 8): a member the DLL under test does not have is a FAIL verdict naming it, and
    /// every FAIL is kept in DeferredFailures for Run to throw once every row has printed its line.
    /// It runs inside Run's own NGO, identity, lifecycle and diagnostics boundaries and adds one of
    /// its own: the board's record list is enumerated by index, the boundary C13 and
    /// BlacksiteBackupChecks answer for the same list. The members are built as C13 builds its
    /// member and the witnesses as C13 builds its prisoner.
    /// </summary>
    private static async Task RunCarrierRows(Assembly assembly, Harmony parent, RoundManager round)
    {
        const string WalkRow = "R2 A1b", PursuitRow = "R2 A1b-pursuit";
        var harmony = new Harmony(parent.Id + ".witness-r2");
        var patched = new List<MethodBase>();
        var owned = new List<GameObject>();
        var spawned = new List<EnemyAI>();
        var identities = new List<ulong>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        object records = null;
        void Report(string label, List<string> verdicts, string facts)
        {
            if (verdicts.Count == 0) { Debug.Log("PASS " + label + ": " + facts); return; }
            string line = "FAIL " + label + ": " + string.Join(" || ", verdicts) + " (" + facts + ")";
            Debug.Log(line);
            DeferredFailures.Add(line);
        }
        string Failure(Exception error)
        {
            Exception inner = error is TargetInvocationException wrapped && wrapped.InnerException != null
                ? wrapped.InnerException : error;
            return inner.GetType().Name + ": " + inner.Message;
        }
        // A member both DLLs carry; a missing one stops the row with a FAIL naming it.
        T Need<T>(T member, string what) where T : class
            => member ?? throw new MissingMemberException("the fixture member " + what + " is gone");
        Type Named(string name) => Need(assembly.GetType(Ns + name, false), name);
        // Every actor here is a server's, through the shipped IsServer setter as C13's PerceptionPass
        // sets it: the fixture-wide getter prefix cannot reach a caller the JIT compiled with the
        // auto-property inlined before this file patched it.
        var serverFlag = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
        void Serve(NetworkBehaviour behaviour) { if (serverFlag != null && serverFlag.CanWrite) serverFlag.SetValue(behaviour, true); }

        Type soldierType = null, witnessType = null, shipType = null, snapshotType = null, phaseType = null, kindType = null;
        object manifest = null, ship = null, director = null;
        MethodInfo buildStates = null;
        object Record(ulong objectId, string phase, ulong carrierId, Vector3 position)
        {
            object box = Activator.CreateInstance(snapshotType);
            AccessTools.Field(snapshotType, "ObjectId").SetValue(box, objectId);
            AccessTools.Field(snapshotType, "CarrierId").SetValue(box, carrierId);
            AccessTools.Field(snapshotType, "Kind").SetValue(box, Enum.Parse(kindType, "Witness"));
            AccessTools.Field(snapshotType, "Phase").SetValue(box, Enum.Parse(phaseType, phase));
            AccessTools.Field(snapshotType, "Position").SetValue(box, position);
            AccessTools.Field(snapshotType, "Outside").SetValue(box, true);
            return box;
        }
        // A real soldier with a bound navigator and interaction coordinator, outside, configured,
        // his own MonoBehaviour disabled: C13's member.
        EnemyAI NewMember(string name, ulong id, Vector3 at)
        {
            var host = new GameObject(name);
            owned.Add(host);
            host.transform.position = at;
            var member = (EnemyAI)host.AddComponent(soldierType);
            member.enabled = false;
            member.isEnemyDead = false;
            member.isOutside = true;
            if (member.enemyType == null) member.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            var agent = host.AddComponent<NavMeshAgent>();
            agent.radius = .45f; agent.height = 2.65f; agent.speed = 3.6f;
            agent.acceleration = 18f; agent.angularSpeed = 270f; agent.stoppingDistance = .9f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = true;
            member.agent = agent;
            var identity = host.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
            TrySetNetworkBehaviourId(member, id);
            Serve(member);
            fixtureIdentities[id] = identity;
            identities.Add(id);
            if (!agent.Warp(at) || !agent.isOnNavMesh)
                throw new InvalidOperationException(name + " does not bind to the carrier field at " + (at - CarrierField));
            object navigator = Need(Prop(member, "Navigator"), "BlacksiteSoldierAI.Navigator");
            Call(navigator, "Bind", agent);
            Call(navigator, "EnsureInteractions");
            Set(member, "_initialized", true);
            Set(member, "_index", 0);
            object spawnVariable = Get(member, "_spawnState");
            object spawnValue = Prop(spawnVariable, "Value");
            Set(spawnValue, "IsConfigured", true);
            Set(spawnValue, "Equipment", (byte)1);
            Set(spawnVariable, "m_InternalValue", spawnValue);
            round.SpawnedEnemies.Add(member);
            spawned.Add(member);
            return member;
        }
        // A real witness with his own agent and behaviour states, outside and free: C13's prisoner.
        EnemyAI NewWitness(string name, ulong id, Vector3 at)
        {
            var host = new GameObject(name);
            owned.Add(host);
            host.transform.position = at;
            var agent = host.AddComponent<NavMeshAgent>();
            agent.radius = .44f; agent.height = 2.55f; agent.speed = 3.55f;
            agent.stoppingDistance = 1.55f; agent.updatePosition = true; agent.updateRotation = false;
            var witness = (EnemyAI)host.AddComponent(witnessType);
            witness.agent = agent;
            witness.isOutside = true;
            witness.isEnemyDead = false;
            if (witness.enemyType == null) witness.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            witness.creatureVoice = host.AddComponent<AudioSource>();
            witness.creatureSFX = host.AddComponent<AudioSource>();
            witness.enemyBehaviourStates = (EnemyBehaviourState[])buildStates.Invoke(null, null);
            var identity = host.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
            TrySetNetworkBehaviourId(witness, id);
            Serve(witness);
            fixtureIdentities[id] = identity;
            identities.Add(id);
            round.SpawnedEnemies.Add(witness);
            spawned.Add(witness);
            if (!agent.Warp(at) || !agent.isOnNavMesh)
                throw new InvalidOperationException(name + " does not bind to the carrier field at " + (at - CarrierField));
            return witness;
        }

        try
        {
            // ---- the harness: the L, and a board whose transport stands at the end of it ----
            string harnessFailure = null;
            try
            {
                soldierType = Named("BlacksiteSoldierAI");
                witnessType = Need(assembly.GetType(WitnessTypeName, false), "WhistleblowerEnemyAI");
                var missionType = Named("BlacksiteRetrievalMissionController");
                shipType = Named("BlacksiteShipController");
                snapshotType = Named("BlacksiteObjectiveSnapshot");
                phaseType = Named("BlacksiteObjectivePhase");
                kindType = Named("BlacksiteObjectiveKind");
                buildStates = Need(AccessTools.Method(witnessType, "CreateBehaviourStates"), "WhistleblowerEnemyAI.CreateBehaviourStates");
                BakeCarrierField(ref surface, ref mesh);
                var boardHost = new GameObject("R2CarrierBoard");
                owned.Add(boardHost);
                boardHost.transform.position = CarrierField + new Vector3(90f, 0f, 90f);
                var boardingPoint = new GameObject("BoardingPoint").transform;
                boardingPoint.SetParent(boardHost.transform, false);
                var doorApproach = new GameObject("DoorApproach").transform;
                doorApproach.SetParent(boardHost.transform, false);
                doorApproach.localPosition = new Vector3(0f, 0f, 2f);
                object mission = boardHost.AddComponent(missionType);
                ship = boardHost.AddComponent(shipType);
                Serve((NetworkBehaviour)mission);
                Serve((NetworkBehaviour)ship);
                records = Get(mission, "ObjectiveSnapshots");
                manifest = Need(Prop(mission, "Objectives"), "BlacksiteRetrievalMissionController.Objectives");
                director = Prop(mission, "SquadDirector");
            }
            catch (Exception error) { harnessFailure = Failure(error); }
            if (harnessFailure != null)
            {
                Report(WalkRow, new List<string> { "the harness could not be built: " + harnessFailure }, "nothing walked");
                Report(PursuitRow, new List<string> { "the harness could not be built: " + harnessFailure }, "nothing measured");
                return;
            }

            // ======================================================================= R2 A1b
            // A real member takes a real witness inside the take distance and walks the L to the
            // transport under the production speed arbitration (the navigator's own
            // ApplyAgentMoveSpeed every frame, one raw destination issued once), the witness's own
            // brain ticking every frame and his attachment writing his body. Nothing re-speeds,
            // re-issues or moves either body. At the end the manifest's own per-record custody event -
            // what the escort's completed board crossing runs - seats him on the transport, driven
            // directly as the boarding rows drive it.
            var walkVerdicts = new List<string>();
            string walkFacts = "nothing walked";
            try
            {
                Vector3 start = CarrierField;
                Vector3 goal = (Vector3)Need(AccessTools.Property(shipType, "BoardingPosition"),
                    "BlacksiteShipController.BoardingPosition").GetValue(ship);
                var route = new NavMeshPath();
                bool routed = NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, route)
                    && route.status == NavMeshPathStatus.PathComplete;
                float routeMetres = 0f;
                Vector3[] corners = route.corners;
                for (int i = 1; i < corners.Length; i++) routeMetres += Vector3.Distance(corners[i - 1], corners[i]);
                // Short of the transport by more than the member's arrival slowdown and stop, so every
                // metre measured is walked at his role speed and none of it is his arrival.
                const float arrivalMargin = 5f;
                float walkMetres = Mathf.Min(CarrierRouteMetres, routeMetres - arrivalMargin);
                walkFacts = "baked route " + routeMetres.ToString("0.0") + " m (" + route.status + "), "
                    + walkMetres.ToString("0.0") + " m to walk; nothing walked";
                if (!routed || walkMetres < CarrierRouteFloorMetres)
                    walkVerdicts.Add("the baked route is " + routeMetres.ToString("0.0") + " m (" + route.status
                        + "); this row needs at least " + CarrierRouteFloorMetres.ToString("0") + " m of complete route");
                else
                {
                    EnemyAI carrier = NewMember("R2CarrierMember", CarrierObjectId, start);
                    EnemyAI carried = NewWitness("R2CarriedWitness", CarriedObjectId, start + new Vector3(0f, 0f, -.8f));
                    Physics.SyncTransforms();
                    object carrierNav = Prop(carrier, "Navigator");
                    var take = Need(AccessTools.Method(witnessType, "TryBeginCustodyServer"), "WhistleblowerEnemyAI.TryBeginCustodyServer");
                    var inCustody = Need(AccessTools.PropertyGetter(witnessType, "IsInCustody"), "WhistleblowerEnemyAI.IsInCustody");
                    var brain = Need(AccessTools.Method(witnessType, "UpdateServerBehaviour"), "WhistleblowerEnemyAI.UpdateServerBehaviour");
                    var applySpeed = Need(AccessTools.Method(carrierNav.GetType(), "ApplyAgentMoveSpeed"),
                        "BlacksiteNavigator.ApplyAgentMoveSpeed");
                    var issue = Need(AccessTools.Method(carrierNav.GetType(), "IssueRawAgentDestination", new[] { typeof(Vector3) }),
                        "BlacksiteNavigator.IssueRawAgentDestination");
                    var load = Need(AccessTools.Method(manifest.GetType(), "LoadWitnessRecordServer"),
                        "BlacksiteObjectiveManifestController.LoadWitnessRecordServer");
                    var isPassenger = Need(AccessTools.Method(shipType, "IsPassenger"), "BlacksiteShipController.IsPassenger");
                    var escortVariable = Need(AccessTools.Field(witnessType, "_custodyEscort"), "WhistleblowerEnemyAI._custodyEscort");
                    // The new rule's own members are read optionally: a DLL without them FAILS on the claim.
                    var seatField = AccessTools.Field(witnessType, "CustodySeat");
                    Vector3? seat = seatField != null ? (Vector3?)(Vector3)seatField.GetValue(null) : null;
                    if (seat == null)
                        walkVerdicts.Add("WhistleblowerEnemyAI.CustodySeat is missing: there is no attachment seat to hold him at");
                    var ownerType = assembly.GetType(Ns + "BlacksiteSpeedOwner", false);
                    var arbitration = ownerType == null ? null : AccessTools.Method(soldierType, "GetAgentMoveSpeed",
                        new[] { typeof(float).MakeByRefType(), ownerType.MakeByRefType() });
                    var currentPace = AccessTools.PropertyGetter(soldierType, "CurrentPace");
                    var patrolType = assembly.GetType(Ns + "BlacksitePatrolPolicy", false);
                    var agentSpeed = patrolType == null ? null : AccessTools.Method(patrolType, "AgentSpeed");
                    bool roleReadable = arbitration != null && currentPace != null && agentSpeed != null;
                    if (!roleReadable)
                        walkVerdicts.Add("the speed arbitration's role term is not readable (GetAgentMoveSpeed(out, out), "
                            + "CurrentPace, BlacksitePatrolPolicy.AgentSpeed)");
                    bool CarriedHeld() => (bool)inCustody.Invoke(carried, null);

                    // The take runs inside a later player-loop frame, as the board's dwell takes him in the
                    // mission's Update, so that frame's LateUpdate is the attachment's first write. Taken
                    // in the frame that created both bodies, before any player-loop frame of Run (these rows
                    // are the first thing Run does), no LateUpdate preceded the frame-1 measurement, which
                    // read him where he stood: exactly 0.43 m, his start to his seat, at frame 1.
                    await NextFrame();
                    if (!(bool)take.Invoke(carried, new object[] { carrier }))
                        walkVerdicts.Add("the carrier " + Vector3.Distance(carrier.transform.position, carried.transform.position).ToString("0.00")
                            + " m from the witness was refused the take");
                    else
                    {
                        CustodyLines.Clear();
                        issue.Invoke(carrierNav, new object[] { goal });
                        float startedAt = Time.time, deadline = startedAt + walkMetres / CarrierAverageFloor + 5f;
                        Transform carrierBody = carrier.transform, carriedBody = carried.transform;
                        Vector3 carrierAt = carrierBody.position, carriedAt = carriedBody.position;
                        float walked = 0f, carrierMetres = 0f, carriedMetres = 0f, seconds = 0f;
                        float worstSeat = 0f, worstRoleGap = 0f, normalSpeed = 0f, slowestCommand = float.MaxValue;
                        int frames = 0, lostFrame = -1, offSeatFrame = -1, offSeatFrames = 0;
                        while (walked < walkMetres && Time.time < deadline)
                        {
                            // The carrier's pose at the end of the last tick, which the attachment may
                            // have written the witness from (SeatError).
                            Vector3 poseWas = carrierBody.position;
                            float yawWas = carrierBody.eulerAngles.y;
                            await NextFrame();
                            frames++;
                            float step = Vector3.ProjectOnPlane(carrierBody.position - carrierAt, Vector3.up).magnitude;
                            float carriedStep = Vector3.ProjectOnPlane(carriedBody.position - carriedAt, Vector3.up).magnitude;
                            carrierAt = carrierBody.position;
                            carriedAt = carriedBody.position;
                            walked += step;
                            if (Time.time - startedAt > 1f)
                            {
                                carrierMetres += step;
                                carriedMetres += carriedStep;
                                seconds += Time.deltaTime;
                            }
                            if (!CarriedHeld()) { lostFrame = frames; break; }
                            if (seat.HasValue)
                            {
                                float error = SeatError(seat.Value, carrierBody, carriedBody, poseWas, yawWas);
                                if (error > worstSeat) worstSeat = error;
                                if (error > SeatTolerance) { offSeatFrames++; if (offSeatFrame < 0) offSeatFrame = frames; }
                            }
                            applySpeed.Invoke(carrierNav, null);
                            if (roleReadable)
                            {
                                float roleTerm = RoleTerm(arbitration, currentPace, agentSpeed, carrier, out float normalRole, out _);
                                normalSpeed = normalRole;
                                worstRoleGap = Mathf.Max(worstRoleGap, normalRole - roleTerm);
                            }
                            // What the one writer of agent.speed commanded him this frame.
                            if (Time.time - startedAt > 1f) slowestCommand = Mathf.Min(slowestCommand, carrier.agent.speed);
                            brain.Invoke(carried, null);
                        }
                        float elapsed = Time.time - startedAt;
                        float average = seconds > 0f ? carrierMetres / seconds : 0f;
                        float carriedAverage = seconds > 0f ? carriedMetres / seconds : 0f;
                        string walkBreak = BreakLine();
                        if (lostFrame >= 0)
                            walkVerdicts.Add("custody was lost at frame " + lostFrame + " after " + walked.ToString("0.0")
                                + " m: " + (walkBreak ?? "no event=broken line"));
                        else if (walkBreak != null)
                            walkVerdicts.Add("a custody break was logged during the walk: " + walkBreak);
                        if (lostFrame < 0 && walked < walkMetres)
                            walkVerdicts.Add("the carrier walked only " + walked.ToString("0.0") + " m of " + walkMetres.ToString("0.0")
                                + " m in " + elapsed.ToString("0.0") + " s");
                        if (average < CarrierAverageFloor)
                            walkVerdicts.Add("the carrier's average body speed was " + average.ToString("0.00") + " m/s, under "
                                + CarrierAverageFloor.ToString("0.0") + " m/s");
                        if (lostFrame < 0 && carriedAverage < CarrierAverageFloor)
                            walkVerdicts.Add("the witness's average body speed was " + carriedAverage.ToString("0.00") + " m/s, under "
                                + CarrierAverageFloor.ToString("0.0") + " m/s");
                        if (offSeatFrame >= 0)
                            walkVerdicts.Add("the witness left his seat: " + worstSeat.ToString("0.000") + " m at worst, first over "
                                + SeatTolerance.ToString("0.00") + " m at frame " + offSeatFrame + ", " + offSeatFrames + " frame(s) over");
                        if (roleReadable && worstRoleGap > .001f)
                            walkVerdicts.Add("the carrier's role term fell " + worstRoleGap.ToString("0.00") + " m/s below his normal role speed "
                                + normalSpeed.ToString("0.00") + " m/s - an escort cap");
                        if (roleReadable && slowestCommand < normalSpeed - .001f)
                            walkVerdicts.Add("the carrier was commanded down to " + slowestCommand.ToString("0.00") + " m/s, under his normal role speed "
                                + normalSpeed.ToString("0.00") + " m/s");
                        walkFacts = "baked route " + routeMetres.ToString("0.0") + " m, walked " + walked.ToString("0.0") + " m of "
                            + walkMetres.ToString("0.0") + " m in " + elapsed.ToString("0.00") + " s over " + frames + " frames; average "
                            + "body speed carrier " + average.ToString("0.00") + " m/s, witness " + carriedAverage.ToString("0.00")
                            + " m/s (first second excluded); normal role speed " + normalSpeed.ToString("0.00") + " m/s, role term "
                            + worstRoleGap.ToString("0.00") + " m/s under it at worst, slowest command "
                            + (slowestCommand < float.MaxValue ? slowestCommand.ToString("0.00") : "n/a") + " m/s; witness "
                            + (seat.HasValue ? worstSeat.ToString("0.000") + " m off his seat at worst" : "with no seat to measure")
                            + "; " + (walkBreak ?? "no event=broken line");
                        if (lostFrame < 0)
                        {
                            // The extraction seat: the per-record custody event of the escort's completed
                            // board crossing, for the record he carried.
                            object[] seatArgs = { Record(CarriedObjectId, "Carried", carrier.NetworkObjectId, carriedBody.position), carrier };
                            bool loaded = (bool)load.Invoke(manifest, seatArgs);
                            string phase = AccessTools.Field(snapshotType, "Phase").GetValue(seatArgs[0]).ToString();
                            ulong holder = (ulong)Prop(escortVariable.GetValue(carried), "Value");
                            bool passenger = (bool)isPassenger.Invoke(ship, new object[] { carried.NetworkObjectId });
                            string seatBreak = BreakLine();
                            if (!loaded || phase != "Loaded")
                                walkVerdicts.Add("the extraction seat did not load him: loaded=" + loaded + ", phase=" + phase);
                            if (holder != ulong.MaxValue)
                                walkVerdicts.Add("the seat left _custodyEscort naming " + holder + ": custody did not end at the seat");
                            if (!passenger)
                                walkVerdicts.Add("the transport's passenger seat does not hold him (IsPassenger false)");
                            if (walkBreak == null && seatBreak != null)
                                walkVerdicts.Add("the seat was logged as a custody break: " + seatBreak);
                            walkFacts += "; seat: phase=" + phase + ", _custodyEscort="
                                + (holder == ulong.MaxValue ? "none" : holder.ToString()) + ", passenger=" + passenger;
                        }
                    }
                }
            }
            catch (Exception error) { walkVerdicts.Add("threw " + Failure(error)); }
            Report(WalkRow, walkVerdicts, walkFacts);

            // =============================================================== R2 A1b-pursuit
            // verdict-pass7 l.35/l.34640: S6 Search ran on a known, live, routable witness, because
            // his stand was refused "no body fits" over a complete route. A live witness - his Live
            // row in the squad's world model, where the director's pass publishes it - stands on a
            // point whose body capsule (0.32 m, 0.48 m to 1.8 m above it) holds a small static box at
            // chest height on the round's collidersAndRoomMaskAndDefault, with the floor under him
            // untouched; his operator stands 22 m down the lane on a complete route, so a refusal
            // would be measured from afar. The manifest's own TryPickupApproach has to give that
            // operator a stand and record no refusal, and a helper's squad focus must not be Search.
            var pursuitVerdicts = new List<string>();
            string pursuitFacts = "nothing measured";
            try
            {
                if (!NavMesh.SamplePosition(CarrierField + new Vector3(0f, 0f, 30f), out NavMeshHit standHit, 1f, NavMesh.AllAreas))
                    throw new InvalidOperationException("the witness's stand point does not sample on the carrier field");
                Vector3 stand = standHit.position;
                EnemyAI operatorMember = NewMember("R2PursuitOperator", PursuitOperatorObjectId, CarrierField + new Vector3(0f, 0f, 52f));
                EnemyAI helper = NewMember("R2PursuitHelper", PursuitHelperObjectId, CarrierField + new Vector3(0f, 0f, 56f));
                // The man himself, free, standing on the sampled point. He carries no collider of his
                // own here: in the shipped game his body is outside collidersAndRoomMaskAndDefault.
                EnemyAI pursued = NewWitness("R2PursuitWitness", PursuitWitnessObjectId, stand);
                var overhang = GameObject.CreatePrimitive(PrimitiveType.Cube);
                overhang.name = "R2PursuitOverhang";
                owned.Add(overhang);
                overhang.isStatic = true;
                overhang.transform.position = stand + new Vector3(.1f, 1.2f, 0f);
                overhang.transform.localScale = new Vector3(.3f, .6f, .3f);
                Physics.SyncTransforms();
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                bool inCapsule = Array.IndexOf(Physics.OverlapCapsule(stand + Vector3.up * .48f, stand + Vector3.up * 1.8f, .32f,
                    mask, QueryTriggerInteraction.Ignore), overhang.GetComponent<Collider>()) >= 0;
                var operatorRoute = new NavMeshPath();
                bool operatorRouted = NavMesh.CalculatePath(operatorMember.transform.position, stand, NavMesh.AllAreas, operatorRoute)
                    && operatorRoute.status == NavMeshPathStatus.PathComplete;
                float operatorRange = Vector3.Distance(operatorMember.transform.position, stand);
                var objectivePolicy = assembly.GetType(Ns + "BlacksiteObjectivePolicy", false);
                var localField = objectivePolicy != null ? AccessTools.Field(objectivePolicy, "LocalRefusalMetres") : null;
                if (!inCapsule)
                    pursuitVerdicts.Add("premise: the box is not inside the 0.32 m body capsule over the stand point");
                if (!operatorRouted)
                    pursuitVerdicts.Add("premise: the operator has no complete route to the witness (" + operatorRoute.status + ")");
                if (localField != null && operatorRange <= (float)localField.GetRawConstantValue())
                    pursuitVerdicts.Add("premise: the operator " + operatorRange.ToString("0.00") + " m off is not measuring from afar");

                object world = Need(director != null ? Prop(director, "World") : null, "BlacksiteSquadDirector.World");
                Type worldClass = Named("BlacksiteWorldClass");
                Vector3 live = pursued.transform.position;
                Call(world, "Live", PursuitWitnessObjectId, null, Enum.Parse(worldClass, "Witness"), live, true, Time.time);
                object pursuitRecord = Record(PursuitWitnessObjectId, "Reserved", operatorMember.NetworkObjectId, live);
                var enumerator = Need(AccessTools.Method(records.GetType(), "GetEnumerator"), "NetworkList.GetEnumerator");
                harmony.Patch(enumerator, prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(WitnessCaptureChecks), nameof(SnapshotEnumerator)).MakeGenericMethod(snapshotType)));
                patched.Add(enumerator);
                object nativeRecords = Get(records, "m_List");
                Call(nativeRecords, "Add", pursuitRecord);
                try
                {
                    var pickup = Need(AccessTools.Method(manifest.GetType(), "TryPickupApproach"),
                        "BlacksiteObjectiveManifestController.TryPickupApproach");
                    object[] pickupArgs = { pursuitRecord, operatorMember, Vector3.zero };
                    bool stood = (bool)pickup.Invoke(manifest, pickupArgs);
                    Vector3 point = (Vector3)pickupArgs[2];
                    var refusals = (IDictionary)Need(Get(manifest, "_lastApproachRefusal"),
                        "BlacksiteObjectiveManifestController._lastApproachRefusal");
                    string refusal = refusals.Contains(PursuitWitnessObjectId) ? (string)refusals[PursuitWitnessObjectId] : "absent";
                    var resolveFocus = Need(AccessTools.Method(manifest.GetType(), "ResolveSquadFocus"),
                        "BlacksiteObjectiveManifestController.ResolveSquadFocus");
                    object[] focusArgs = { helper, null, null, null };
                    object focus = resolveFocus.Invoke(manifest, focusArgs);
                    string focusKind = Prop(focus, "Kind").ToString();
                    var focusReason = AccessTools.Property(focus.GetType(), "Reason");
                    string reason = focusReason != null ? (string)focusReason.GetValue(focus) : "unknown";
                    if (!stood)
                        pursuitVerdicts.Add("TryPickupApproach refused the live, routable witness: refusal=" + refusal);
                    else if (Vector3.Distance(point, stand) > .05f)
                        pursuitVerdicts.Add("the stand published is " + (point - CarrierField).ToString("0.00")
                            + ", not his sampled point " + (stand - CarrierField).ToString("0.00"));
                    if (stood && refusal != "absent" && refusal != "none")
                        pursuitVerdicts.Add("a refusal is recorded for him: " + refusal);
                    if (focusKind == "Search")
                        pursuitVerdicts.Add("the helper's squad focus is Search (" + reason + ") on a known, live, routable witness");
                    pursuitFacts = "stand " + (stand - CarrierField).ToString("0.00") + " with a static box in its body capsule ("
                        + inCapsule + "), operator " + operatorRange.ToString("0.00") + " m off over a "
                        + operatorRoute.status + " route; TryPickupApproach stood=" + stood + " at "
                        + (point - CarrierField).ToString("0.00") + ", refusal=" + refusal + "; helper focus="
                        + focusKind + " (" + reason + ")";
                }
                finally { Call(nativeRecords, "Clear"); }
            }
            catch (Exception error) { pursuitVerdicts.Add("threw " + Failure(error)); }
            Report(PursuitRow, pursuitVerdicts, pursuitFacts);
        }
        finally
        {
            // Teardown never masks a row's line: every step is attempted and its own failure is
            // reported. The record list is disposed after every body that could still ask it a
            // question, and its enumerator boundary is removed last.
            void Step(Action step, string what)
            { try { step(); } catch (Exception error) { Debug.LogWarning($"[witness carrier rows] teardown {what}: {error.Message}"); } }
            foreach (EnemyAI actor in spawned)
                Step(() => { round.SpawnedEnemies.Remove(actor); }, "spawned enemies");
            foreach (ulong id in identities)
                fixtureIdentities.Remove(id);
            Step(() => { if (mesh.valid) mesh.Remove(); }, "navmesh");
            Step(() => { if (surface != null) Object.DestroyImmediate(surface); }, "navmesh data");
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                GameObject victim = owned[i];
                Step(() => { if (victim != null) Object.DestroyImmediate(victim); }, "scene");
            }
            Step(() => { if (records is IDisposable list) list.Dispose(); }, "objective snapshots");
            Step(() =>
            {
                if (ship != null && AccessTools.Field(ship.GetType(), "_passengerSeatList")?.GetValue(ship) is IDisposable seats)
                    seats.Dispose();
            }, "passenger seats");
            foreach (MethodBase method in patched)
                Step(() => harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id), "unpatch " + method.Name);
            CustodyLines.Clear();
        }
    }
}
