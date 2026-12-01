using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #965 S14 U3: the escorted witness crosses a paired entrance, rides a cabin and boards the ship.
//
// The three things this fixture measures are the three seams the escort has to survive, and all
// three are production code driven on real geometry. #1293 R2: custody is an attachment - the
// witness's own LateUpdate writes his body at his seat (WhistleblowerEnemyAI.CustodySeat) in his
// carrier's yaw - so every seam is the CARRIER's, and the witness goes where the carrier went on
// the frame's attachment write. This file's checks are synchronous, so that write is the witness's
// own LateUpdate invoked by hand, once, where a frame would run it.
//
//  W1  A soldier holding the witness crosses a paired entrance: on the attachment write the witness
//      stands on his seat beside his escort on the far side with his escort's world. When the
//      escort's own exit endpoint refuses, nobody crosses and nobody moves. An authored internal
//      teleport is crossed the same way: the witness rides it on his seat, in the same world.
//  W2  A cabin delta moves the escort and the attachment brings the witness on his seat by the same
//      delta. #1293 R4 / #1305 G3: the escort rides the car on a ride slot of his own and the
//      witness rides on his seat; the squad trip's rendezvous (and its bounded wait) is gone.
//  W3  #1219 C2: a carried witness becomes Loaded only by his escort's completed board crossing
//      (the custody event), never by standing in the boarding area; the seat ends custody (#1293
//      R2) and he is seated as a passenger in plain sight, handed back when his record leaves
//      Loaded, and - before that - blocks lift-off through the doorway box with no term added for
//      him ("verify, do not add").
//
// Fixture boundaries, every one of them setup rather than the behaviour under test: nothing is
// spawned, so IsServer is patched the way the rest of this suite patches it, the replicated escort
// id is written straight to its backing field, and the manifest's NetworkObject resolution is
// served from this file; the headless run has no frames, so the soldier's per-frame witness memo is
// released by hand exactly as ObjectiveApproachChecks releases the pickup probe's query throttle,
// and the witness's attachment write is invoked by hand; the ship's landing phase is answered true
// because it is replicated state, not geometry; and W3's seat clears the replicated escort id
// through the public NetworkVariable setter, answered with WitnessCaptureChecks' NGO set. The
// portal endpoints, the world flip, the attachment, the cabin delta, the occupancy count, the
// custody event, the doorway box and the record transition are all production.
public static class BlacksiteWitnessEscortChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string WitnessTypeName = "Y4NGZCompany.Contracts.Whistleblower.WhistleblowerEnemyAI";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    // This fixture's own frame, clear of every other check's field.
    private static readonly Vector3 Field = new Vector3(1500f, 0f, 1500f);
    private static readonly Vector3 CabinField = new Vector3(1500f, 0f, 1560f);
    private static readonly Vector3 ShipField = new Vector3(1500f, 0f, 1440f);

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;
    private static bool TrueResult(ref bool __result) { __result = true; return false; }

    private static readonly List<string> Lines = new List<string>();
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }

    // #1293 R2: the attachment. The seat production holds a witness at, read from production, and
    // where that seat is for a carrier's body now: CustodySeat in the carrier's yaw. The attachment
    // writes him exactly there on the host, so the bound is float noise plus a margin.
    private const float SeatTolerance = .03f;
    private static Vector3 CustodySeat(Type witnessType)
    {
        var field = AccessTools.Field(witnessType, "CustodySeat");
        Check(field != null, "#1293 R2: the witness owns the seat his attachment writes him at (CustodySeat)");
        return (Vector3)field.GetValue(null);
    }
    private static Vector3 SeatOf(Vector3 seat, Transform carrier)
        => carrier.position + Quaternion.Euler(0f, carrier.eulerAngles.y, 0f) * seat;
    // The witness's own LateUpdate, the attachment's one write, invoked where a frame would run it.
    private static void Attach(EnemyAI witness)
    {
        var lateUpdate = AccessTools.DeclaredMethod(witness.GetType(), "LateUpdate");
        Check(lateUpdate != null, "#1293 R2: the witness's LateUpdate is the attachment that writes a held body");
        lateUpdate.Invoke(witness, null);
    }

    private static NetworkObject witnessIdentity, escortIdentity;
    private static ulong witnessObjectId, escortObjectId;
    private static bool ResolveObject(ulong id, ref NetworkObject __result)
    {
        __result = id == witnessObjectId ? witnessIdentity : id == escortObjectId ? escortIdentity : null;
        return false;
    }

    private static object Prop(object target, string name)
        => AccessTools.Property(target.GetType(), name).GetValue(target);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) setter.Invoke(null, new object[] { value });
        else AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    public static void Run(Assembly assembly, Harmony parent, EnemyAI soldier)
    {
        var harmony = new Harmony(parent.Id + ".witness");
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        var savedRound = RoundManager.Instance;
        var savedStart = StartOfRound.Instance;
        int savedMask = savedStart != null ? savedStart.collidersAndRoomMaskAndDefault : 0;
        Vector3 savedSoldier = soldier.transform.position;
        bool savedOutside = soldier.isOutside;
        NavMeshAgent ownedAgent = null;
        object navigator = null;

        var soldierType = soldier.GetType();
        var witnessType = assembly.GetType(WitnessTypeName, true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var elevatorType = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);

        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix, string postfix = null)
        {
            if (method == null) return;
            harmony.Patch(method,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(BlacksiteWitnessEscortChecks), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(BlacksiteWitnessEscortChecks), postfix));
            patched.Add(method);
        }

        try
        {
            // ---- patches ----
            var isServer = AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer");
            Check(isServer != null, "#965 S14 U3: the witness fixture needs NetworkBehaviour.IsServer to answer for unspawned actors");
            Patch(isServer, nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(TrueResult));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureLog));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveObject));
            Patch(AccessTools.PropertyGetter(shipType, "IsGrounded"), nameof(TrueResult));
            // Only the two vanilla hosts the elevator fixtures already patch. Nothing this file
            // builds is ticked: every check is one synchronous call and the scene is destroyed in
            // the same one. The mission's and the ship's own lifecycle methods are deliberately left
            // alone, because their bodies reach MoonEscalationState, whose
            // AsyncInstantiateOperation field cannot be loaded by this editor at all (the same
            // 2022.3.9 limit HandoffChecks stubs the spawner for); patching them would only make
            // Harmony compile them.
            void SkipLifecycle(Type host, params string[] names)
            {
                foreach (string name in names)
                {
                    var method = AccessTools.DeclaredMethod(host, name) ?? AccessTools.Method(host, name);
                    if (method != null)
                        Patch(method, nameof(Skip));
                }
            }
            SkipLifecycle(typeof(MineshaftElevatorController), "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate");
            SkipLifecycle(typeof(StartOfRound), "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate");

            // ---- world ----
            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("WitnessStartOfRound");
                owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;
            var roundHost = new GameObject("WitnessRoundManager");
            owned.Add(roundHost);
            var round = roundHost.AddComponent<FixtureRoundManager>();
            round.SpawnedEnemies = new List<EnemyAI>();
            Singleton(typeof(RoundManager), round);

            BakeField(ref surface, ref mesh);
            Check(NavMesh.SamplePosition(Field, out _, 1f, NavMesh.AllAreas), "#965 S14 U3: the witness fixture floor bakes");

            // ---- actors ----
            soldier.isEnemyDead = false;
            soldier.isOutside = false;
            // An agent binds where there is mesh under it, so the escort stands on this fixture's
            // own floor before it gets one.
            soldier.transform.position = Field;
            NavMeshAgent soldierAgent = soldier.agent ?? soldier.GetComponent<NavMeshAgent>();
            if (soldierAgent == null)
            { soldierAgent = soldier.gameObject.AddComponent<NavMeshAgent>(); ownedAgent = soldierAgent; }
            Check(soldierAgent != null, "#965 S14 U3: the escort fixture needs the soldier's own agent");
            soldierAgent.speed = 3.6f; soldierAgent.acceleration = 18f; soldierAgent.angularSpeed = 270f;
            soldierAgent.radius = .45f; soldierAgent.height = 2.65f; soldierAgent.stoppingDistance = 1.1f;
            soldierAgent.autoBraking = true; soldierAgent.updatePosition = true; soldierAgent.updateRotation = false;
            if (!soldierAgent.enabled) soldierAgent.enabled = true;
            // Vanilla's own field and the navigator's, which is where this class's _agent reads
            // from. Awake, which normally writes both, is not run for an actor nothing spawned.
            soldier.agent = soldierAgent;
            navigator = Prop(soldier, "Navigator");
            AccessTools.Field(navigator.GetType(), "_agent").SetValue(navigator, soldierAgent);
            ulong soldierId = IdentityOf(soldier, 9651UL);
            escortObjectId = soldierId;
            escortIdentity = soldier.GetComponent<NetworkObject>();

            var witnessHost = new GameObject("FixtureWitness");
            owned.Add(witnessHost);
            witnessHost.transform.position = Field + new Vector3(-16f, 0f, 0f);
            var witnessAgent = witnessHost.AddComponent<NavMeshAgent>();
            witnessAgent.radius = .44f; witnessAgent.height = 2.55f; witnessAgent.speed = 3.55f;
            witnessAgent.stoppingDistance = 1.55f; witnessAgent.updatePosition = true; witnessAgent.updateRotation = false;
            var witnessBody = witnessHost.AddComponent<BoxCollider>();
            witnessBody.size = new Vector3(.88f, 2.55f, .88f);
            witnessBody.center = new Vector3(0f, 1.275f, 0f);
            var witness = (EnemyAI)witnessHost.AddComponent(witnessType);
            witness.agent = witnessAgent;
            witness.isOutside = false;
            // A body to hide. Vanilla's EnableEnemyMesh walks these two arrays and nothing else, so
            // an unstowed witness has to carry a real renderer for "he is out of the world" to be a
            // measurement rather than a tautology.
            var witnessMesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            witnessMesh.name = "FixtureWitnessBody";
            witnessMesh.transform.SetParent(witnessHost.transform, false);
            witnessMesh.transform.localPosition = new Vector3(0f, 1.275f, 0f);
            witnessMesh.transform.localScale = new Vector3(.88f, 2.55f, .88f);
            witness.meshRenderers = new[] { witnessMesh.GetComponent<MeshRenderer>() };
            witness.skinnedMeshRenderers = new SkinnedMeshRenderer[0];
            if (witness.enemyType == null) witness.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            witnessObjectId = 9652UL;
            witnessIdentity = witnessHost.GetComponent<NetworkObject>() ?? witnessHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(witnessIdentity, witnessObjectId);
            TrySetNetworkBehaviourId(witness, witnessObjectId);
            round.SpawnedEnemies.Add(witness);

            // Custody itself is U1's and is proved by U1's own fixture; here it is setup, written
            // straight to the replicated field because nothing in this scene is spawned.
            object escortVariable = AccessTools.Field(witnessType, "_custodyEscort").GetValue(witness);
            Check(escortVariable != null, "#965 S14 U3: U1's replicated escort id is what makes a soldier an escort");
            void Hold(ulong id)
            {
                AccessTools.Field(escortVariable.GetType(), "m_InternalValue").SetValue(escortVariable, id);
                ReleaseWitnessMemo(soldier, soldierType);
            }
            Hold(soldierId);
            Check((bool)Prop(witness, "IsInCustody"), "#965 S14 U3: the fixture escort holds the witness");
            Check((bool)AccessTools.Method(witnessType, "IsEscortedBy").Invoke(witness, new object[] { soldier }),
                "#965 S14 U3: the witness names this soldier as his escort");

            // Read optionally, the way ApproachChecks reads the members its own fix adds: on
            // unchanged code this file has to reach its behavioural failing reproduction below
            // rather than stop on a member that does not exist yet.
            var escortFlag = AccessTools.PropertyGetter(soldierType, "IsEscortingWitness");
            if (escortFlag != null)
                Check((bool)escortFlag.Invoke(soldier, null),
                    "#965 S14 U3: the soldier holding the witness reports IsEscortingWitness, was False");

            CheckEntrance(soldier, soldierAgent, witness, owned, soldierType);
            CheckElevator(soldier, soldierAgent, witness, elevatorType, owned, soldierType);
            // #1293 R2: W3's seat clears the replicated escort id through the public NetworkVariable
            // setter (WhistleblowerEnemyAI.EnterShipHoldServer), so it is answered from here on with
            // the NGO set WitnessCaptureChecks answers its take with; nothing before this line writes one.
            linkManager = (NetworkManager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(LinkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(ZeroClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            CheckBoarding(soldier, witness, witnessType, manifestType, missionType, shipType, owned);

            Debug.Log("PASS witness escort traversal and boarding (#965 S14 U3, #1219 C2, #1293 R2): an escorted witness "
                + "rides a paired entrance on his seat beside his escort with his escort's world, an exit endpoint the escort "
                + "is refused leaves both bodies where they stood, and a cabin delta moves him with his escort by the same delta, "
                + "on the link that carries "
                + "his escort; a carried witness standing in the boarding area stays Carried until his escort's completed "
                + "board crossing loads him (the aboard line, the carrier cleared, custody ended by the seat, a visible "
                + "passenger on his seat), a crossing by another member or while he is still in the facility loads nothing, "
                + "he is handed back when the record leaves Loaded, and he blocks lift-off through the doorway with no "
                + "ship-side term added.");
        }
        finally
        {
            // Teardown never masks an assertion: every step is attempted and every step's own
            // failure is reported rather than thrown over the check's result.
            void Step(Action step, string what)
            { try { step(); } catch (Exception error) { Debug.LogWarning($"[witness fixture] teardown {what}: {error.Message}"); } }

            Step(() => { if (mesh.valid) mesh.Remove(); }, "navmesh");
            Step(() => { if (surface != null) Object.DestroyImmediate(surface); }, "navmesh data");
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                GameObject victim = owned[i];
                Step(() => { if (victim != null) Object.DestroyImmediate(victim); }, "scene");
            }
            foreach (MethodBase method in patched)
                Step(() => harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id), "unpatch " + method.Name);
            Step(() => Singleton(typeof(RoundManager), savedRound), "round manager");
            Step(() => Singleton(typeof(StartOfRound), savedStart), "start of round");
            Step(() => { if (savedStart != null) savedStart.collidersAndRoomMaskAndDefault = savedMask; }, "mask");
            Step(() => { soldier.transform.position = savedSoldier; soldier.isOutside = savedOutside; }, "escort");
            Step(() =>
            {
                if (ownedAgent == null) return;
                if (navigator != null) AccessTools.Field(navigator.GetType(), "_agent").SetValue(navigator, null);
                soldier.agent = null;
                Object.DestroyImmediate(ownedAgent);
            }, "agent");
            witnessIdentity = null;
            escortIdentity = null;
            linkManager = null;
            Physics.SyncTransforms();
        }
    }

    // ---- W1: the paired entrance ----

    private static void CheckEntrance(
        EnemyAI soldier, NavMeshAgent soldierAgent, EnemyAI witness,
        List<GameObject> owned, Type soldierType)
    {
        // Two doorways on one baked floor: the near mouth at -14 looking in, the far mouth at +14
        // looking back. Only the paired doorway changes world spaces, exactly as the production
        // transfer assumes, so the geometry a crossing needs is the two endpoints and nothing else.
        var nearHost = new GameObject("WitnessEntranceNear");
        owned.Add(nearHost);
        nearHost.transform.position = Field + new Vector3(-14f, 0f, 0f);
        var near = nearHost.AddComponent<FixtureEntrance>();
        var nearPoint = new GameObject("NearEntrancePoint").transform;
        nearPoint.SetParent(nearHost.transform, false);
        nearPoint.SetPositionAndRotation(nearHost.transform.position, Quaternion.LookRotation(Vector3.right));

        var farHost = new GameObject("WitnessEntranceFar");
        owned.Add(farHost);
        farHost.transform.position = Field + new Vector3(14f, 0f, 0f);
        var far = farHost.AddComponent<FixtureEntrance>();
        var farPoint = new GameObject("FarEntrancePoint").transform;
        farPoint.SetParent(farHost.transform, false);
        farPoint.SetPositionAndRotation(farHost.transform.position, Quaternion.LookRotation(Vector3.left));

        near.entrancePoint = nearPoint; near.exitScript = far; near.entranceId = 0; near.isEntranceToBuilding = false;
        far.entrancePoint = farPoint; far.exitScript = near; far.entranceId = 0; far.isEntranceToBuilding = true;
        Physics.SyncTransforms();

        Vector3 start = Field + new Vector3(-12f, 0f, 0f);
        Vector3 endpoint = farPoint.position + farPoint.forward * .8f;
        Check(NavMesh.SamplePosition(endpoint, out _, 1f, NavMesh.AllAreas),
            "#965 S14 U3: the far endpoint of the fixture doorway is standable");

        var transfer = AccessTools.Method(soldier.GetType(), "TransferThroughEntranceServer");
        Check(transfer != null, "#965 S14 U3: the paired entrance transfer is the seam the escort hooks");
        Vector3 seat = CustodySeat(witness.GetType());
        float SeatGap() => Vector3.Distance(witness.transform.position, SeatOf(seat, soldier.transform));
        string Bodies() => $"escort={soldier.transform.position} (outside={soldier.isOutside}), "
            + $"witness={witness.transform.position} (outside={witness.isOutside}), seat gap={SeatGap():0.000} m";

        // Both inside, the witness wherever the last row left him; the attachment write then puts
        // him where the hold has him, on his seat beside the escort.
        void Place()
        {
            Check(soldierAgent.Warp(start), "#965 S14 U3: the escort binds to the fixture floor");
            soldier.transform.position = soldierAgent.nextPosition;
            soldier.isOutside = false;
            witness.transform.position = start - Vector3.right * 1.6f;
            witness.agent.Warp(witness.transform.position);
            witness.isOutside = false;
            ReleaseWitnessMemo(soldier, soldierType);
            Attach(witness);
            Physics.SyncTransforms();
            Check(SeatGap() <= SeatTolerance && (bool)Prop(witness, "IsInCustody"),
                "#1293 R2 W1: the held witness stands on his seat before the crossing - " + Bodies());
        }

        // 1. The crossing itself. Only the escort is transferred; the witness is not touched by the
        //    transfer and is on his seat beside him, in his world, on the frame's attachment write.
        Place();
        Vector3 witnessBefore = witness.transform.position;
        Lines.Clear();
        bool crossed = (bool)transfer.Invoke(soldier, new object[] { near, "witness escort fixture", null });
        Check(crossed, "#965 S14 U3: an escorted crossing whose endpoints are both standable is taken, was refused");
        Check(Vector3.Distance(soldier.transform.position, endpoint) < 1.5f,
            $"#965 S14 U3: the escort lands on the far endpoint, was {soldier.transform.position} against {endpoint}");
        Attach(witness);
        Check((bool)Prop(witness, "IsInCustody"), "#1293 R2 W1: the crossing keeps custody - " + Bodies());
        Check(Vector3.Distance(witness.transform.position, witnessBefore) > 4f && SeatGap() <= SeatTolerance,
            "#1293 R2 W1: the escorted witness rides the crossing on his seat beside his escort - " + Bodies());
        Check(witness.isOutside && soldier.isOutside,
            "#1293 R2 W1: and his world is his escort's: the crossing's flip reaches him through the attachment - " + Bodies());
        Check(Lines.Exists(line => line.StartsWith("[UAT][Custody]", StringComparison.Ordinal) && line.Contains("event=world")
                && line.Contains("outside=False->True")),
            "#1293 R2 W1: the world he was given is logged as the attachment's event=world, lines="
            + string.Join(" | ", Lines.ToArray()));

        // 2. A refused endpoint. The mouth the escort would ARRIVE at is moved off the mesh, so his
        //    own exit endpoint sample refuses the crossing: nobody crosses, nobody moves, and the
        //    attachment write leaves the witness on the seat he already had.
        Vector3 savedFar = farPoint.position;
        Quaternion savedRotation = farPoint.rotation;
        try
        {
            farPoint.SetPositionAndRotation(Field + new Vector3(40f, 0f, 0f), Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            Place();
            Vector3 soldierAt = soldier.transform.position;
            Vector3 witnessAt = witness.transform.position;
            object[] refusedArgs = { near, "witness escort fixture refusal", null };
            bool refused = !(bool)transfer.Invoke(soldier, refusedArgs);
            Check(refused,
                "#1293 R2 W1: a crossing whose exit endpoint the escort cannot bind at is refused, was taken");
            Attach(witness);
            Check(Vector3.Distance(soldier.transform.position, soldierAt) < .01f
                && Vector3.Distance(witness.transform.position, witnessAt) < .01f,
                "#1293 R2 W1: a refused crossing (" + refusedArgs[2] + ") leaves both bodies where they stood (escort was "
                + soldierAt + ", witness was " + witnessAt + ") - " + Bodies());
            Check(!witness.isOutside && !soldier.isOutside, "#1293 R2 W1: a refused crossing flips nothing - " + Bodies());
        }
        finally
        {
            farPoint.SetPositionAndRotation(savedFar, savedRotation);
            Physics.SyncTransforms();
        }

        CheckStrandedExit(soldier, soldierAgent, near, far, soldierType);
    }

    // Reuse the paired doorway and baked floor, but remove the director and age transport loss
    // past the old two-minute cutoff. The real transfer, navmesh sample and world flip run here.
    private static void CheckStrandedExit(EnemyAI soldier, NavMeshAgent agent,
        EntranceTeleport near, EntranceTeleport far, Type soldierType)
    {
        string[] names = { "_transportLost", "_strandedSince", "_insideMainEntrance", "_squadDirector",
            "_boardedShip", "_nextStrandedExitLog" };
        var saved = names.ToDictionary(name => name, name => AccessTools.Field(soldierType, name).GetValue(soldier));
        var spacing = AccessTools.Field(soldierType, "_nextStrandedExitAt");
        var exit = AccessTools.Method(soldierType, "TryStrandedExitServer");
        var entranceType = soldierType.Assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var reset = AccessTools.Method(entranceType, "ResetRoundCache");
        Check(spacing != null && spacing.IsStatic && exit != null && reset != null,
            "#1052: stranded exit has a shared spacing gate and round reset");
        object oldSpacing = spacing.GetValue(null);
        bool oldOutside = soldier.isOutside;
        Vector3 oldPosition = soldier.transform.position, farPosition = far.entrancePoint.position;
        try
        {
            reset.Invoke(null, null);
            AccessTools.Field(soldierType, "_transportLost").SetValue(soldier, true);
            AccessTools.Field(soldierType, "_strandedSince").SetValue(soldier, Time.time - 180f);
            AccessTools.Field(soldierType, "_insideMainEntrance").SetValue(soldier, near.entrancePoint.position);
            AccessTools.Field(soldierType, "_squadDirector").SetValue(soldier, null);
            AccessTools.Field(soldierType, "_boardedShip").SetValue(soldier, false);
            Check(agent.Warp(near.entrancePoint.position), "#1052: stranded member stands at the inside door");
            soldier.isOutside = false;
            far.entrancePoint.position += Vector3.up * 100f;
            Check(!(bool)exit.Invoke(soldier, null) && !soldier.isOutside,
                "#1052: missing exit navmesh refuses without flipping the member outside");
            Check((float)spacing.GetValue(null) == 0f, "#1052: refusal does not consume exit spacing");
            far.entrancePoint.position = farPosition;
            Check((bool)exit.Invoke(soldier, null) && soldier.isOutside,
                "#1052: directorless survivor still exits after 180 seconds and after a refused attempt");
            Check(Vector3.Distance(soldier.transform.position, farPosition) < 1.5f,
                "#1052: survivor lands at the paired outside doorway");
            object coordinator = Prop(soldier, "_interactionCoordinator");
            Check(coordinator == null || !(bool)Prop(coordinator, "HasActiveTask"),
                "#1052: completed stranded exit leaves no queued interaction");
            Check((float)spacing.GetValue(null) >= Time.time + 1.49f,
                "#1052: successful crossing reserves 1.5 seconds for every stranded member");
            Check(agent.Warp(near.entrancePoint.position), "#1052: re-stage the next admission at the door");
            soldier.isOutside = false;
            Check(!(bool)exit.Invoke(soldier, null) && !soldier.isOutside,
                "#1052: an immediate second admission cannot cross into the first body");
            spacing.SetValue(null, Time.time - .01f);
            Check((bool)exit.Invoke(soldier, null) && soldier.isOutside,
                "#1052: admission resumes when spacing expires");
            reset.Invoke(null, null);
            Check((float)spacing.GetValue(null) == 0f, "#1052: round reset clears stranded spacing");
            Debug.Log("PASS stranded survivor exit (#1052): late exit, navmesh refusal/retry, spacing, world flip and cleanup.");
        }
        finally
        {
            foreach (var entry in saved) AccessTools.Field(soldierType, entry.Key).SetValue(soldier, entry.Value);
            far.entrancePoint.position = farPosition;
            reset.Invoke(null, null);
            spacing.SetValue(null, oldSpacing);
            agent.Warp(oldPosition);
            soldier.isOutside = oldOutside;
        }
    }

    // ---- W2: the cabin ----

    private static void CheckElevator(
        EnemyAI soldier, NavMeshAgent soldierAgent, EnemyAI witness,
        Type elevatorType, List<GameObject> owned, Type soldierType)
    {
        MineshaftElevatorController car = BuildCabin(owned, out Bounds cabin);
        Check(cabin.size.y > 1f, "#965 S14 U3: the fixture cabin has a volume to stand in");
        // #1293 R4: the ride's context is the car's link (Link), over the same cabin adapter.
        var adapterType = elevatorType.GetNestedType("NativeMineshaftAdapter", Any);
        var linkType = elevatorType.GetNestedType("Link", Any);
        Check(adapterType != null && linkType != null,
            "#965 S14 U3 / #1293 R4: the cabin adapter and the car's link are the production types the ride runs on");
        object adapter = Activator.CreateInstance(adapterType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { car }, null);
        object link = Activator.CreateInstance(linkType, true);
        AccessTools.Field(linkType, "Car").SetValue(link, adapter);

        var isInside = AccessTools.Method(adapterType, "IsInside");
        Vector3 inside = car.elevatorInsidePoint.position;
        Check((bool)isInside.Invoke(adapter, new object[] { inside + Vector3.up * .6f }),
            "#965 S14 U3: the fixture cabin measures its own interior");

        // 1. The cabin delta moves the escort, and the attachment write brings the witness with him
        //    on his seat by the same delta: there is no witness carry of the cabin's own.
        var carry = AccessTools.Method(elevatorType, "CarryActorWithElevator");
        Check(carry != null, "#965 S14 U3: CarryActorWithElevator is the one place a cabin moves its rider");
        ConstructorInfo elevatorCtor = null;
        foreach (var candidate in elevatorType.GetConstructors(Any))
            if (candidate.GetParameters().Length == 3) elevatorCtor = candidate;
        Check(elevatorCtor != null, "#965 S14 U3: the cabin interaction is built from its coordinator, member and agent");
        object interaction = elevatorCtor.Invoke(new object[] { null, soldier, soldierAgent });
        bool savedUpdatePosition = soldierAgent.updatePosition;
        Vector3 seat = CustodySeat(witness.GetType());
        soldier.transform.position = inside + new Vector3(.4f, 0f, 0f);
        ReleaseWitnessMemo(soldier, soldierType);
        Attach(witness);
        Physics.SyncTransforms();
        AccessTools.Field(linkType, "LastInsidePosition").SetValue(link, inside);
        Vector3 delta = new Vector3(0f, -3f, 0f);
        Vector3 before = witness.transform.position, escortBefore = soldier.transform.position;
        carry.Invoke(interaction, new object[] { link, inside + delta });
        soldierAgent.updatePosition = savedUpdatePosition;
        Attach(witness);
        Vector3 moved = witness.transform.position - before, escortMoved = soldier.transform.position - escortBefore;
        float seatGap = Vector3.Distance(witness.transform.position, SeatOf(seat, soldier.transform));
        Check((escortMoved - delta).magnitude < .01f,
            $"#965 S14 U3: the cabin carries the escort by its own delta, moved={escortMoved}, delta={delta}");
        Check((moved - delta).magnitude < .01f && seatGap <= SeatTolerance && (bool)Prop(witness, "IsInCustody"),
            $"#1293 R2 W2: the held witness rides the cabin on his seat by the same delta, moved={moved}, delta={delta}, "
            + $"seat gap={seatGap:0.000} m");

        // 2. A person fits: no witness term was added to the cart's fit gate.
        var fit = AccessTools.Method(elevatorType, "FitsNpcElevator");
        Check(fit == null, "#965 S14 U3: the cabin fit gate stays the cart's alone, because a person fits where his escort does");
    }

    // ---- W3: the ship ----

    private static void CheckBoarding(
        EnemyAI soldier, EnemyAI witness, Type witnessType, Type manifestType,
        Type missionType, Type shipType, List<GameObject> owned)
    {
        var shipHost = new GameObject("WitnessShip");
        owned.Add(shipHost);
        shipHost.transform.SetPositionAndRotation(ShipField, Quaternion.identity);
        var boardingPoint = new GameObject("BoardingPoint").transform;
        boardingPoint.SetParent(shipHost.transform, false);
        boardingPoint.localPosition = new Vector3(0f, 0f, 5.4f);
        // The prefab's other boarding anchor: BlacksiteShipController.BoardingSlot measures every seat's
        // walk from DoorApproach (#870), so the seat taken below reads it. Two metres doorward of the
        // boarding point, as WitnessCaptureChecks' ship hosts place it.
        var doorApproach = new GameObject("DoorApproach").transform;
        doorApproach.SetParent(shipHost.transform, false);
        doorApproach.localPosition = new Vector3(0f, 0f, 7.4f);
        var mission = shipHost.AddComponent(missionType);
        var ship = shipHost.AddComponent(shipType);
        object manifest = Prop(mission, "Objectives");
        Check(manifest != null, "#965 S14 U3: the boarding transition belongs to the objective board");
        Physics.SyncTransforms();

        Vector3 aboard = boardingPoint.position;

        // The lift-off occupancy claim, verified rather than added to: a witness standing in the
        // doorway is an EnemyAI in the door box, which the ship already counts.
        var doorway = AccessTools.Method(shipType, "DoorwayOccupied");
        Check(doorway != null, "#965 S14 U3: the ship's doorway occupancy box is what gates lift-off");
        witness.transform.position = shipHost.transform.TransformPoint(new Vector3(0f, 0f, 8.5f));
        witness.agent.enabled = false;
        Physics.SyncTransforms();
        Check((bool)doorway.Invoke(ship, null),
            "#965 S14 U3: a witness standing in the doorway blocks lift-off with no ship-side term added");
        witness.transform.position = ShipField + new Vector3(0f, 0f, 40f);
        Physics.SyncTransforms();
        Check(!(bool)doorway.Invoke(ship, null),
            "#965 S14 U3: and a witness who is not in the doorway does not block it");

        // #1219 C2: Carried becomes Loaded only by the custody event of the escort's completed board
        // crossing (LoadWitnessRecordServer, the per-record entry the crossing's completion runs for
        // each record its member carries). The per-tick TickWitnessRecordServer never loads him.
        var tick = AccessTools.Method(manifestType, "TickWitnessRecordServer");
        var load = AccessTools.Method(manifestType, "LoadWitnessRecordServer");
        Check(tick != null && load != null,
            "#1219 C2: the board keeps the per-record tick and gains the board crossing's per-record custody event");
        var snapshotType = witnessType.Assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
        var phaseType = witnessType.Assembly.GetType(Ns + "BlacksiteObjectivePhase", true);
        object Record(string phase, ulong carrier)
        {
            object box = Activator.CreateInstance(snapshotType);
            AccessTools.Field(snapshotType, "ObjectId").SetValue(box, witnessObjectId);
            AccessTools.Field(snapshotType, "CarrierId").SetValue(box, carrier);
            AccessTools.Field(snapshotType, "Kind").SetValue(box,
                Enum.Parse(witnessType.Assembly.GetType(Ns + "BlacksiteObjectiveKind", true), "Witness"));
            AccessTools.Field(snapshotType, "Phase").SetValue(box, Enum.Parse(phaseType, phase));
            AccessTools.Field(snapshotType, "Position").SetValue(box, witness.transform.position);
            return box;
        }
        string PhaseOf(object box) => AccessTools.Field(snapshotType, "Phase").GetValue(box).ToString();

        // Standing in the ship's boarding area, outside, in custody - and his escort has not crossed:
        // the per-tick board leaves him Carried, however long he stands there.
        witness.isOutside = true;
        witness.transform.position = aboard;
        Physics.SyncTransforms();
        object[] standing = { Record("Carried", escortObjectId) };
        for (int i = 0; i < 3; i++)
            Check(!(bool)tick.Invoke(manifest, standing) && PhaseOf(standing[0]) == "Carried",
                "#1219 C2: a witness standing in the boarding area whose escort has not crossed stays Carried, phase=" + PhaseOf(standing[0]));

        // Still in the building: his escort's crossing does not load a man whose own world flag says facility.
        witness.isOutside = false;
        Physics.SyncTransforms();
        object[] inside = { Record("Carried", escortObjectId), soldier };
        Check(!(bool)load.Invoke(manifest, inside) && PhaseOf(inside[0]) == "Carried",
            "#1219 C2: a witness whose world flag still says facility is not loaded by the crossing, phase=" + PhaseOf(inside[0]));
        witness.isOutside = true;
        Physics.SyncTransforms();

        // Another member's crossing is not his escort's.
        object[] other = { Record("Carried", escortObjectId + 7UL), soldier };
        Check(!(bool)load.Invoke(manifest, other) && PhaseOf(other[0]) == "Carried",
            "#1219 C2: a crossing by a member who is not his carrier loads nothing, phase=" + PhaseOf(other[0]));

        // The escort's completed board crossing: the custody event.
        Lines.Clear();
        object[] boarding = { Record("Carried", escortObjectId), soldier };
        Check((bool)load.Invoke(manifest, boarding),
            "#1219 C2: the escort's completed board crossing loads the witness he carried");
        Check(PhaseOf(boarding[0]) == "Loaded",
            "#1219 C2: the record becomes Loaded, was " + PhaseOf(boarding[0]));
        Check((ulong)AccessTools.Field(snapshotType, "CarrierId").GetValue(boarding[0]) != escortObjectId,
            "#874: once aboard the ship holds him, not a man - the record's carrier is cleared");
        // #1293 R2: the seat is the carrier's deliberate release - the replicated escort id is cleared
        // in the same step, so the passenger seat is his one writer and no break is logged.
        Check(!(bool)Prop(witness, "IsInCustody") && (bool)Prop(witness, "IsHeldAboard"),
            "#1293 R2 W3: the seat ends custody and holds him: IsInCustody=" + Prop(witness, "IsInCustody")
            + ", IsHeldAboard=" + Prop(witness, "IsHeldAboard"));
        Check(!Lines.Exists(line => line.Contains("[UAT][Custody]") && line.Contains("event=broken")),
            "#1293 R2 W3: and the seat is not logged as a custody break, lines=" + string.Join(" | ", Lines.ToArray()));
        Check(Lines.Exists(line => line.Contains("[UAT][Custody]") && line.Contains("event=aboard")
                && line.Contains("witness=" + witnessObjectId) && line.Contains("member=")),
            "#965 S14 U3: boarding writes the aboard event with U1's keys in U1's order, lines="
            + string.Join(" | ", Lines.ToArray()));
        Check(Vector3.Distance(witness.transform.position, (Vector3)Prop(ship, "BoardingPosition")) < 1f,
            "#965 S14 U3: the loaded witness is held on his reserved seat (the boarding anchor here), at " + witness.transform.position);
        // #874 (2026-09-20): he rides VISIBLY. The first cut took him out of the world - every
        // renderer and collider switched off - which is the same hiding that preceded round 3's
        // despawn, and it is what made a passenger indistinguishable from a deleted body.
        bool visible = false;
        foreach (Renderer renderer in witness.GetComponentsInChildren<Renderer>(true)) visible |= renderer.enabled;
        bool solid = false;
        foreach (Collider collider in witness.GetComponentsInChildren<Collider>(true)) solid |= collider.enabled;
        Check(visible && solid,
            $"#874: the loaded witness rides the transport in plain sight, visible={visible}, solid={solid}");
        var isPassenger = AccessTools.Method(shipType, "IsPassenger");
        Check(isPassenger != null && (bool)isPassenger.Invoke(ship, new object[] { witnessObjectId }),
            "#874: and he is on the transport's passenger manifest, which is what owns his transform");

        // The ride: the hull moves and the passenger moves with it, off a ship-local seat, with
        // no NavMeshAgent.Warp anywhere in it - the ship's own navigation is gone by then.
        var hold = AccessTools.Method(shipType, "ApplyPassengers");
        Check(hold != null, "#874: the transport owns its passengers' transforms every frame, on every peer");
        shipHost.transform.position += new Vector3(0f, 6f, 0f);
        Physics.SyncTransforms();
        hold.Invoke(ship, null);
        object[] riding = { Record("Loaded", escortObjectId) };
        Check(!(bool)tick.Invoke(manifest, riding),
            "#965 S14 U3: a witness already aboard writes his record no further");
        Check(Vector3.Distance(witness.transform.position, (Vector3)Prop(ship, "BoardingPosition")) < .01f,
            "#874: and he rides the hull he is aboard, at " + witness.transform.position);

        // The record is still the only truth about his body: one that leaves Loaded takes him off
        // the passenger manifest, and nothing has to be un-hidden because nothing was hidden.
        witness.transform.position = ShipField + new Vector3(0f, 0f, 40f);
        Physics.SyncTransforms();
        object[] reopened = { Record("Carried", escortObjectId) };
        tick.Invoke(manifest, reopened);
        Check(!(bool)isPassenger.Invoke(ship, new object[] { witnessObjectId }),
            "#874: a witness whose record leaves Loaded stops being a passenger");
        bool back = false;
        foreach (Renderer renderer in witness.GetComponentsInChildren<Renderer>(true)) back |= renderer.enabled;
        bool touchable = false;
        foreach (Collider collider in witness.GetComponentsInChildren<Collider>(true)) touchable |= collider.enabled;
        Check(back && touchable,
            $"#874: and he is still in the world, visible={back}, solid={touchable}");
    }

    // ---- scene ----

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
                transform = Matrix4x4.TRS(Field + new Vector3(0f, -.1f, 0f), Quaternion.identity, Vector3.one),
                size = new Vector3(34f, .2f, 12f),
                area = 0
            }
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field, new Vector3(60f, 20f, 30f)), Vector3.zero, Quaternion.identity);
        Check(surface != null, "#965 S14 U3: the witness fixture floor must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    private static MineshaftElevatorController BuildCabin(List<GameObject> owned, out Bounds cabin)
    {
        var root = new GameObject("WitnessCabin");
        root.transform.position = CabinField;
        owned.Add(root);
        var car = root.AddComponent<FixtureElevator>();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "WitnessCabinFloor";
        floor.layer = 0;
        floor.transform.SetParent(root.transform, false);
        floor.transform.localPosition = new Vector3(0f, -.1f, 0f);
        floor.transform.localScale = new Vector3(2.9f, .2f, 2.9f);
        var boundsHost = new GameObject("WitnessCabinBounds");
        boundsHost.transform.SetParent(root.transform, false);
        var trigger = boundsHost.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(2.5f, 2.4f, 2.5f);
        trigger.center = new Vector3(0f, 1.2f, 0f);
        car.elevatorBounds = trigger;
        car.elevatorInsidePoint = Marker(root, "WitnessCabinInsidePoint", Vector3.zero);
        car.elevatorTopPoint = Marker(root, "WitnessCabinTopPoint", Vector3.zero);
        car.elevatorBottomPoint = Marker(root, "WitnessCabinBottomPoint", new Vector3(0f, -20f, 0f));
        car.elevatorBottomPointDoor = Marker(root, "WitnessCabinBottomDoor", new Vector3(3f, -20f, 0f));
        car.elevatorDoorOpen = true;
        car.elevatorFinishedMoving = true;
        Physics.SyncTransforms();
        cabin = trigger.bounds;
        return car;
    }

    private static Transform Marker(GameObject root, string name, Vector3 localPosition)
    {
        var marker = new GameObject(name).transform;
        marker.SetParent(root.transform, false);
        marker.localPosition = localPosition;
        return marker;
    }

    // ---- identity and the per-frame memo ----

    private static ulong IdentityOf(EnemyAI soldier, ulong fallback)
    {
        try { if (soldier.NetworkObjectId != 0UL) return soldier.NetworkObjectId; }
        catch { }
        var identity = soldier.GetComponent<NetworkObject>() ?? soldier.gameObject.AddComponent<NetworkObject>();
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, fallback);
        TrySetNetworkBehaviourId(soldier, fallback);
        return soldier.NetworkObjectId;
    }

    private static void TrySetNetworkBehaviourId(object behaviour, ulong id)
    {
        var property = AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId");
        if (property != null && property.CanWrite) property.SetValue(behaviour, id);
    }

    // The soldier resolves the witness he is holding once per frame. A headless -executeMethod run
    // is one frame from start to finish, so the memo is released by hand whenever this fixture moves
    // a body or changes custody, exactly as ObjectiveApproachChecks releases the pickup probe's
    // one-second query throttle for the same reason.
    private static void ReleaseWitnessMemo(EnemyAI soldier, Type soldierType)
    {
        var field = AccessTools.Field(soldierType, "_escortedWitnessFrame");
        if (field != null) field.SetValue(soldier, -1);
    }

    // ---- #1271 S3b (pass contract rule 7), #1293 R2: custody survives links by the attachment ----
    //
    // A real escort soldier walks his own path onto an off-mesh link between two baked floors, and
    // production crosses it - TickJump -> BeginLinkCrossing -> BlacksiteLinkCrossing, the Detour jump
    // arm, because no ship owns the link - on real 60 Hz play-mode frames, while the witness he took
    // through the production TryBeginCustodyServer runs his own brain (UpdateServerBehaviour ->
    // UpdateCustodyServer) on every one of those frames and his own LateUpdate - the attachment, the
    // one writer of a held body - runs as the player loop runs it. The escort's frame is
    // BlacksiteSoldierAI.Update's motor ladder in its order (LateTick for the frame before,
    // MeasureActualMovement, TickMaintenance, TickWorldLadder, TickJump, ApplyAgentMoveSpeed), and a
    // dead escort's frame is Update's dead branch, ReleaseJump("dead"). Nothing carries the witness
    // across: he is on his seat (WhistleblowerEnemyAI.CustodySeat in the escort's yaw) because the
    // escort is where he is.
    //
    //   L1  a 10 m rise: custody held on every frame through the escort's landing + 3 s with no break
    //       of any cause, the witness on his seat on every frame (in the air too), and on the far
    //       floor's storey no later than the escort's land frame + 1.
    //   L1e the same link landing 0.55 m inside the upper floor's eroded right-hand edge: the seat is
    //       the escort's own, so a landing beside a drop changes nothing of the above.
    //   L2  the escort killed mid-air, in both update orders: the real event releases him on the kill
    //       frame (cause=escortDead), he falls to the floor below (TryFloorBelow, fell=) and his agent
    //       is bound there by BindAgentAfterHoldServer (bound=True) with his body on navmesh, and his
    //       own reaction inside is to hide - never the escape run.
    //   L3  replay, round 3 of #1271 (56 Vow, Player.log 59695 jump begin, 59735 land, 59871 broken
    //       cause=leash leash=39.60, t=1204.26-1206.39): the logged link start (-146.73, -219.54, 49.90)
    //       end (-149.79, -171.72, 49.90) - rise 47.82 m, planar 3.06 m - translated to this field. No
    //       custody break and the witness on his seat through begin + 3.2 s (t=1204.26-1207.46).
    //
    // Fixture boundaries, setup rather than behaviour: the NGO answers WitnessCaptureChecks gives an
    // unspawned take (IsServer, NetworkBehaviour.NetworkManager, LocalClientId, CanClientWrite, SetDirty,
    // the witness's state and client RPCs), the escort's Unity callbacks and the witness's Start and
    // Update (their frames are driven by hand, in production order), SyncPositionToClients, the
    // diagnostics sink and the manifest's NetworkObject resolution; the round singletons sit on inactive
    // hosts with one inside AI node and no players. A released witness's brain is not ticked past his
    // release: what he does in hiding is not these rows' claim. The link, the crossing, the attachment,
    // the release, the bind and his reaction are production.
    private const ulong LinkEscortId = 12711UL, LinkWitnessId = 12712UL;
    private static readonly Vector3 LinkField = new Vector3(1500f, 0f, 1700f);
    private const float LinkFrameSeconds = 1f / 60f;
    // The far floor's storey gate: the soldier's own 1.25 m y-gate at a crossing's far side.
    private const float LinkFloorTolerance = 1.25f;

    private static NetworkManager linkManager;
    private static bool LinkManager(ref NetworkManager __result) { __result = linkManager; return false; }
    private static bool ZeroClient(ref ulong __result) { __result = 0UL; return false; }
    private static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static string V(Vector3 p) => "(" + F(p.x) + "," + F(p.y) + "," + F(p.z) + ")";

    private static async Task NextLinkFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static object LinkInvoke(MethodInfo method, object target, params object[] args)
    {
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    private sealed class LinkProduction
    {
        internal Type Soldier, Witness;
        internal PropertyInfo Navigator, IsJumping, InCustody;
        internal MethodInfo Bind, Configure, Interactions, LateTick, Measure, Maintenance, Ladder, Jump, Speed,
            Issue, Release, Brain, Take, States;
        internal int EscapeState, HidingState;
        // WhistleblowerEnemyAI.CustodySeat: where the attachment holds him, in the escort's yaw.
        internal Vector3 Seat;
        // BlacksiteCustodySettings.CustodyTakeDistance, the L1e premise's probe: one take reach to the
        // escort's right of his landing is past the upper floor's edge.
        internal float Reach;
    }

    private sealed class LinkRow
    {
        internal string Name;
        // Start and End are relative to Origin; each floor is baked with its top at its end's height.
        internal Vector3 Origin, Start, End;
        // Where the escort starts, in metres before the link start along the link's direction.
        internal float EscortBefore;
        internal bool EdgeRight;
        internal int KillAfterFrames = -1;
        internal bool WitnessFirst;
        // The watch runs this long after the escort's landing, or after the jump's begin.
        internal bool WindowFromBegin;
        internal float WindowSeconds;
    }

    private static LinkProduction ResolveLink(Assembly assembly)
    {
        var p = new LinkProduction();
        p.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        p.Witness = assembly.GetType(WitnessTypeName, true);
        var navigator = p.Soldier.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        Check(navigator != null, "#1271 S3b links: the soldier's navigator is the crossing's owner");
        p.Navigator = AccessTools.Property(p.Soldier, "Navigator");
        p.IsJumping = AccessTools.Property(navigator, "IsJumping");
        p.Bind = AccessTools.Method(navigator, "Bind", new[] { typeof(NavMeshAgent) });
        p.Configure = AccessTools.Method(navigator, "ConfigureAgent");
        p.Interactions = AccessTools.Method(navigator, "EnsureInteractions");
        p.LateTick = AccessTools.Method(navigator, "LateTick", new[] { typeof(float) });
        p.Measure = AccessTools.Method(p.Soldier, "MeasureActualMovement");
        p.Maintenance = AccessTools.Method(navigator, "TickMaintenance");
        p.Ladder = AccessTools.Method(navigator, "TickWorldLadder");
        p.Jump = AccessTools.Method(navigator, "TickJump");
        p.Speed = AccessTools.Method(navigator, "ApplyAgentMoveSpeed");
        p.Issue = AccessTools.Method(navigator, "IssueRawAgentDestination", new[] { typeof(Vector3) });
        p.Release = AccessTools.Method(navigator, "ReleaseJump");
        p.Brain = AccessTools.Method(p.Witness, "UpdateServerBehaviour");
        p.Take = AccessTools.Method(p.Witness, "TryBeginCustodyServer");
        p.States = AccessTools.Method(p.Witness, "CreateBehaviourStates");
        p.InCustody = AccessTools.Property(p.Witness, "IsInCustody");
        var escape = AccessTools.Field(p.Witness, "EscapeState");
        var hiding = AccessTools.Field(p.Witness, "HidingState");
        var seat = AccessTools.Field(p.Witness, "CustodySeat");
        var reach = AccessTools.Field(assembly.GetType(Ns + "BlacksiteCustodySettings", true), "CustodyTakeDistance");
        foreach (var member in new MemberInfo[] { p.Navigator, p.IsJumping, p.Bind, p.Configure,
                     p.Interactions, p.LateTick, p.Measure, p.Maintenance, p.Ladder, p.Jump, p.Speed, p.Issue, p.Release,
                     p.Brain, p.Take, p.States, p.InCustody, escape, hiding, seat, reach })
            Check(member != null, "#1271 S3b links: a production member the fixture drives is gone");
        p.EscapeState = (int)escape.GetRawConstantValue();
        p.HidingState = (int)hiding.GetRawConstantValue();
        p.Seat = (Vector3)seat.GetValue(null);
        p.Reach = (float)reach.GetValue(null);
        return p;
    }

    /// <summary>#1271 S3b (pass contract rule 7): rows L1, L1e, L2 (both update orders) and the L3 round 3 replay.</summary>
    public static async Task RunLinkCustody(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".witness-links");
        var patched = new List<MethodBase>();
        var hosts = new List<GameObject>();
        var savedRound = RoundManager.Instance;
        var savedStart = StartOfRound.Instance;
        float savedCapture = Time.captureDeltaTime;
        StartOfRound start = null;
        int savedMask = 0;
        GameNetcodeStuff.PlayerControllerB[] savedPlayers = null;
        var failures = new List<string>();
        var passes = new List<string>();
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, "#1271 S3b links: the fixture seam for " + prefix + " is gone");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteWitnessEscortChecks), prefix));
            patched.Add(method);
        }
        try
        {
            var p = ResolveLink(assembly);
            var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
            Time.captureDeltaTime = LinkFrameSeconds;
            // The unspawned take and release, answered exactly as WitnessCaptureChecks answers them.
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            linkManager = (NetworkManager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(LinkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(ZeroClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(TrueResult));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourServerRpc"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourClientRpc"), nameof(Skip));
            // #1293 R2: the witness's LateUpdate is NOT skipped. It is the attachment - the one writer
            // of his body while he is held - and runs on these real frames as the player loop runs it.
            foreach (var actorType in new[] { p.Soldier, p.Witness })
                foreach (var callback in actorType == p.Witness
                             ? new[] { "Start", "Update" }
                             : new[] { "Start", "Update", "LateUpdate" })
                {
                    var method = AccessTools.DeclaredMethod(actorType, callback);
                    if (method != null) Patch(method, nameof(Skip));
                }
            Patch(AccessTools.Method(p.Soldier, "IsServerAuthority"), nameof(TrueResult));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureLog));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveObject));
            foreach (var rpc in new[] { "ShowTipClientRpc", "PlayActionClientRpc" })
            {
                var method = AccessTools.Method(p.Witness, rpc);
                if (method != null) Patch(method, nameof(Skip));
            }

            // The round singletons on inactive hosts, as ShipCrossingChecks keeps them, with one inside
            // AI node so no search ever falls back to a tag lookup, and no players.
            var roundHost = new GameObject("LinkRoundManager");
            roundHost.SetActive(false);
            hosts.Add(roundHost);
            var round = roundHost.AddComponent<FixtureRoundManager>();
            round.SpawnedEnemies = new List<EnemyAI>();
            var node = new GameObject("LinkInsideNode");
            hosts.Add(node);
            node.transform.position = LinkField + new Vector3(0f, 0f, -40f);
            round.insideAINodes = new[] { node };
            Singleton(typeof(RoundManager), round);
            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("LinkStartOfRound");
                host.SetActive(false);
                hosts.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            start = StartOfRound.Instance;
            savedMask = start.collidersAndRoomMaskAndDefault;
            savedPlayers = start.allPlayerScripts;
            start.collidersAndRoomMaskAndDefault = 1;
            start.allPlayerScripts = Array.Empty<GameNetcodeStuff.PlayerControllerB>();

            // Round 3's link, as logged (x, y, z), relative to its own start.
            Vector3 loggedStart = new Vector3(-146.73f, -219.54f, 49.90f);
            Vector3 loggedEnd = new Vector3(-149.79f, -171.72f, 49.90f);
            Vector3 rise10 = new Vector3(-3f, 10f, 0f);
            var rows = new[]
            {
                new LinkRow { Name = "L1 10 m rise", Origin = LinkField, End = rise10,
                    EscortBefore = 6f, WindowSeconds = 3f },
                new LinkRow { Name = "L1e landing beside the upper floor's edge", Origin = LinkField + new Vector3(0f, 0f, 60f),
                    End = rise10, EscortBefore = 6f, EdgeRight = true, WindowSeconds = 3f },
                new LinkRow { Name = "L2 escort killed mid-crossing, escort frame first", Origin = LinkField + new Vector3(0f, 0f, 120f),
                    End = rise10, EscortBefore = 6f, KillAfterFrames = 12, WindowSeconds = 3f },
                new LinkRow { Name = "L2 escort killed mid-crossing, witness frame first", Origin = LinkField + new Vector3(0f, 0f, 180f),
                    End = rise10, EscortBefore = 6f, KillAfterFrames = 12, WitnessFirst = true, WindowSeconds = 3f },
                new LinkRow { Name = "L3 replay round 3 Player.log 59695/59735/59871", Origin = LinkField + new Vector3(0f, 0f, 240f),
                    End = loggedEnd - loggedStart, EscortBefore = .4f, WindowFromBegin = true, WindowSeconds = 3.2f },
            };
            foreach (var row in rows)
            {
                try { passes.Add(await RunLinkRow(p, row, round)); }
                catch (Exception error)
                {
                    Exception inner = error is TargetInvocationException wrapped && wrapped.InnerException != null ? wrapped.InnerException : error;
                    failures.Add(inner.GetType() == typeof(Exception) ? inner.Message : inner.ToString());
                }
            }
        }
        finally
        {
            void Step(Action step, string what)
            { try { step(); } catch (Exception error) { Debug.LogWarning($"[witness link fixture] teardown {what}: {error.Message}"); } }

            Step(() => Time.captureDeltaTime = savedCapture, "capture step");
            foreach (MethodBase method in patched)
                Step(() => harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id), "unpatch " + method.Name);
            Step(() =>
            {
                if (start == null) return;
                start.collidersAndRoomMaskAndDefault = savedMask;
                start.allPlayerScripts = savedPlayers;
            }, "start of round");
            Step(() => Singleton(typeof(RoundManager), savedRound), "round manager");
            Step(() => Singleton(typeof(StartOfRound), savedStart), "start of round instance");
            for (int i = hosts.Count - 1; i >= 0; i--)
            {
                GameObject host = hosts[i];
                Step(() => { if (host != null) Object.DestroyImmediate(host); }, "host");
            }
            witnessIdentity = null;
            escortIdentity = null;
            linkManager = null;
            Lines.Clear();
            Physics.SyncTransforms();
        }
        if (failures.Count > 0)
            throw new Exception("#1271 S3b custody over links: " + failures.Count + " failures: " + string.Join(" || ", failures));
        foreach (var line in passes) Debug.Log(line);
    }

    private static NavMeshBuildSource LinkFloor(Vector3 top, Quaternion facing, Vector3 size)
        => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            area = 0,
            size = size,
            transform = Matrix4x4.TRS(top + Vector3.down * (size.y * .5f), facing, Vector3.one)
        };

    private static async Task<string> RunLinkRow(LinkProduction p, LinkRow row, RoundManager round)
    {
        var owned = new List<GameObject>();
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        EnemyAI escort = null, witness = null;
        try
        {
            Vector3 start = row.Origin + row.Start, end = row.Origin + row.End;
            Vector3 d = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, d);
            Quaternion facing = Quaternion.LookRotation(d);
            float rise = end.y - start.y;

            // ---- the two floors and the one link between them ----
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .45f;
            settings.voxelSize = settings.agentRadius / 3f;
            var sources = new List<NavMeshBuildSource>
            {
                // The lower floor: 16 m along the link and 8 m across, its link-side edge 0.6 m past the start.
                LinkFloor(start + d * (.6f - 8f), facing, new Vector3(8f, .2f, 16f)),
                // The upper floor: from 0.6 m short of the link end to 13.4 m past it; L1e puts its
                // right-hand edge 0.55 m from the end, so the end stands 0.1 m inside the eroded edge.
                LinkFloor(end + d * (7f - .6f) + right * (row.EdgeRight ? .55f - 4f : 0f), facing, new Vector3(8f, .2f, 14f)),
            };
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds((start + end) * .5f, new Vector3(80f, Mathf.Abs(rise) + 12f, 80f)), Vector3.zero, Quaternion.identity);
            Check(data != null, row.Name + ": the two floors bake");
            mesh = NavMesh.AddNavMeshData(data);
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = start, endPosition = end, width = 0f, costModifier = -1f,
                bidirectional = true, area = 0, agentTypeID = settings.agentTypeID
            });
            Check(link.valid, row.Name + ": the off-mesh link is added");
            // The lower storey's physical ground, as production floors have one: a body let go in
            // mid-air falls to the floor below (TryFloorBelow), and that reads physics, not navmesh.
            // It spans the lower floor and runs on under the link to the foot of the upper floor; the
            // bake above is unchanged.
            const float groundFrom = .6f - 16f, groundDepth = .3f;
            float groundTo = Vector3.ProjectOnPlane(end - start, Vector3.up).magnitude - .6f;
            var lowerGround = new GameObject(row.Name + " lower ground");
            owned.Add(lowerGround);
            lowerGround.layer = 0;
            lowerGround.transform.SetPositionAndRotation(
                start + d * ((groundFrom + groundTo) * .5f) + Vector3.down * (groundDepth * .5f), facing);
            lowerGround.AddComponent<BoxCollider>().size = new Vector3(8f, groundDepth, groundTo - groundFrom);
            Physics.SyncTransforms();
            Vector3 OnMesh(Vector3 point, string what)
            {
                Check(NavMesh.SamplePosition(point, out NavMeshHit hit, .6f, NavMesh.AllAreas),
                    row.Name + ": " + what + " " + V(point) + " is on the baked floor");
                return hit.position;
            }
            Vector3 escortStart = OnMesh(start - d * row.EscortBefore, "the escort's start");
            Vector3 goal = OnMesh(end + d * 6f, "the escort's goal");
            // Premise: the goal is reached over the link and only over it - the route's corners stand on
            // both of its ends.
            var route = new NavMeshPath();
            Check(NavMesh.CalculatePath(escortStart, goal, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete
                    && route.corners.Any(c => Vector3.Distance(c, start) < .6f) && route.corners.Any(c => Vector3.Distance(c, end) < .6f),
                row.Name + ": the upper floor is reached over the link, status=" + route.status
                + ", corners=" + string.Join(" ", route.corners.Select(V)));
            if (row.EdgeRight)
                Check(!NavMesh.SamplePosition(end + right * p.Reach, out _, 1f, NavMesh.AllAreas),
                    row.Name + ": premise - one take reach to the right of this landing is past the upper floor's edge (no navmesh "
                    + "within 1 m of " + V(end + right * p.Reach) + ")");

            // ---- the escort: a real soldier and navigator on this floor ----
            var escortHost = new GameObject(row.Name + " escort");
            owned.Add(escortHost);
            escortHost.transform.SetPositionAndRotation(escortStart, facing);
            escort = (EnemyAI)escortHost.AddComponent(p.Soldier);
            escort.enabled = false;
            escort.isEnemyDead = false;
            escort.isOutside = false;
            if (escort.enemyType == null) escort.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            foreach (var field in p.Soldier.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(escort) == null) field.SetValue(escort, new NavMeshPath());
            var escortAgent = escortHost.AddComponent<NavMeshAgent>();
            escortAgent.speed = 3.6f; escortAgent.acceleration = 18f; escortAgent.angularSpeed = 270f;
            escortAgent.radius = .45f; escortAgent.height = 2.65f; escortAgent.stoppingDistance = 1.1f;
            escortAgent.autoBraking = true;
            escort.agent = escortAgent;
            escortIdentity = escortHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(escortIdentity, LinkEscortId);
            TrySetNetworkBehaviourId(escort, LinkEscortId);
            escortObjectId = LinkEscortId;
            Check(escortAgent.Warp(escortStart) && escortAgent.isOnNavMesh, row.Name + ": the escort binds to the lower floor");
            escortHost.transform.rotation = facing;
            AccessTools.Field(p.Soldier, "_initialized").SetValue(escort, true);
            var indexField = AccessTools.Field(p.Soldier, "_index");
            if (indexField != null) indexField.SetValue(escort, 0);
            object spawnVariable = AccessTools.Field(p.Soldier, "_spawnState").GetValue(escort);
            object spawnValue = Prop(spawnVariable, "Value");
            void Spawn(string name, object value) => AccessTools.Field(spawnValue.GetType(), name).SetValue(spawnValue, value);
            Spawn("IsConfigured", true);
            Spawn("Equipment", (byte)1);
            Spawn("Health", 4);
            Spawn("MemberIndex", 0);
            AccessTools.Field(spawnVariable.GetType(), "m_InternalValue").SetValue(spawnVariable, spawnValue);
            object navigator = p.Navigator.GetValue(escort);
            LinkInvoke(p.Bind, navigator, escortAgent);
            LinkInvoke(p.Configure, navigator);
            LinkInvoke(p.Interactions, navigator);
            Check(!escortAgent.autoTraverseOffMeshLink, row.Name + ": ConfigureAgent hands every link to TickJump");
            round.SpawnedEnemies.Add(escort);

            // ---- the witness: taken by that soldier through the production take ----
            var witnessHost = new GameObject(row.Name + " witness");
            owned.Add(witnessHost);
            Vector3 takeSpot = OnMesh(escortStart - d * 1f, "the take spot");
            witnessHost.transform.SetPositionAndRotation(takeSpot, facing);
            var witnessAgent = witnessHost.AddComponent<NavMeshAgent>();
            // WhistleblowerEnemyAI.ConfigureAgent's own numbers; autoTraverseOffMeshLink is Unity's default, as in production.
            witnessAgent.speed = 3.55f; witnessAgent.angularSpeed = 540f; witnessAgent.acceleration = 18f;
            witnessAgent.stoppingDistance = 1.55f; witnessAgent.radius = .44f; witnessAgent.height = 2.55f;
            witnessAgent.baseOffset = 0f; witnessAgent.autoBraking = true; witnessAgent.updateRotation = true;
            witness = (EnemyAI)witnessHost.AddComponent(p.Witness);
            witness.agent = witnessAgent;
            witness.isOutside = false;
            witness.isEnemyDead = false;
            if (witness.enemyType == null) witness.enemyType = ScriptableObject.CreateInstance<EnemyType>();
            witness.creatureVoice = witnessHost.AddComponent<AudioSource>();
            witness.creatureSFX = witnessHost.AddComponent<AudioSource>();
            witness.enemyBehaviourStates = (EnemyBehaviourState[])LinkInvoke(p.States, null);
            witnessIdentity = witnessHost.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(witnessIdentity, LinkWitnessId);
            TrySetNetworkBehaviourId(witness, LinkWitnessId);
            witnessObjectId = LinkWitnessId;
            round.SpawnedEnemies.Add(witness);
            Check(witnessAgent.Warp(takeSpot) && witnessAgent.isOnNavMesh, row.Name + ": the witness binds to the lower floor");
            Physics.SyncTransforms();
            Check((bool)LinkInvoke(p.Take, witness, escort), row.Name + ": the escort takes the witness through TryBeginCustodyServer");
            // From here on nothing places him: the attachment holds him on his seat from this frame's LateUpdate.
            ReleaseWitnessMemo(escort, p.Soldier);
            Physics.SyncTransforms();

            // ---- the frames ----
            Lines.Clear();
            LinkInvoke(p.Issue, navigator, goal);
            float nextIssue = Time.time + .5f;
            void EscortFrame()
            {
                // BlacksiteSoldierAI.Update's dead branch: a member killed in the air never reaches TickJump.
                if (escort.isEnemyDead) { LinkInvoke(p.Release, navigator, "dead"); return; }
                LinkInvoke(p.LateTick, navigator, LinkFrameSeconds);
                LinkInvoke(p.Measure, escort);
                LinkInvoke(p.Maintenance, navigator);
                if ((bool)LinkInvoke(p.Ladder, navigator)) return;
                if ((bool)LinkInvoke(p.Jump, navigator)) return;
                LinkInvoke(p.Speed, navigator);
                if (Time.time < nextIssue) return;
                nextIssue = Time.time + .5f;
                LinkInvoke(p.Issue, navigator, goal);
            }
            void WitnessFrame() => LinkInvoke(p.Brain, witness);
            bool Held() => (bool)p.InCustody.GetValue(witness);
            // The seat gap, measured at the top of a frame: the distance from his body to the nearer of
            // the seat of the escort's pose now and the seat of the pose the last frame's ticks left
            // (agents may step before or after the scripts), so the attachment is allowed no frame of lag.
            Transform escortBody = escortHost.transform, witnessBody = witnessHost.transform;
            Vector3 escortWas = escortBody.position;
            float escortYawWas = escortBody.eulerAngles.y;
            Vector3 SeatAt(Vector3 carrier, float yaw) => carrier + Quaternion.Euler(0f, yaw, 0f) * p.Seat;
            float SeatGap() => Mathf.Min(
                Vector3.Distance(witnessBody.position, SeatAt(escortBody.position, escortBody.eulerAngles.y)),
                Vector3.Distance(witnessBody.position, SeatAt(escortWas, escortYawWas)));

            int frame = 0, beginFrame = -1, landFrame = -1, farFrame = -1, killFrame = -1, releaseFrame = -1;
            int lostFrame = -1, offSeatFrame = -1, escapeFrame = -1, boundFrame = -1, releaseState = -1;
            float deadline = Time.time + 20f, windowEnd = float.MaxValue, beginGap = -1f, worstSeat = 0f, worstLandedSeat = 0f;
            bool wasJumping = false;
            string boundAt = "never";
            var trace = new StringBuilder();
            while (Time.time < deadline && Time.time < windowEnd)
            {
                await NextLinkFrame();
                frame++;
                // The top of the frame: what the last frame's ticks and his attachment write left.
                bool held = Held();
                Vector3 at = witnessBody.position;
                float seatGap = held ? SeatGap() : -1f;
                if (held)
                {
                    worstSeat = Mathf.Max(worstSeat, seatGap);
                    if (landFrame >= 0) worstLandedSeat = Mathf.Max(worstLandedSeat, seatGap);
                    if (seatGap > SeatTolerance && offSeatFrame < 0) offSeatFrame = frame;
                }
                else if (releaseFrame < 0 && lostFrame < 0) lostFrame = frame;
                if (escapeFrame < 0 && witness.currentBehaviourStateIndex == p.EscapeState) escapeFrame = frame;
                if (releaseFrame >= 0)
                {
                    // After the release: his agent has the body back and it stands on navmesh.
                    if (witnessAgent.enabled && witnessAgent.isOnNavMesh && witnessAgent.updatePosition
                        && NavMesh.SamplePosition(at, out NavMeshHit under, .3f, NavMesh.AllAreas))
                    {
                        boundFrame = frame;
                        boundAt = V(at - row.Origin) + " (navmesh " + F(Vector3.Distance(under.position, at)) + " m, agent "
                            + F(Vector3.Distance(witnessAgent.nextPosition, at)) + " m)";
                    }
                    if (boundFrame >= 0 || frame - releaseFrame > 3) break;
                }

                if (row.KillAfterFrames >= 0 && beginFrame >= 0 && frame - beginFrame == row.KillAfterFrames)
                {
                    escort.isEnemyDead = true;
                    killFrame = frame;
                }
                // A released witness's brain is not ticked: his hiding is his own and not this row's claim.
                bool tickWitness = releaseFrame < 0;
                if (row.WitnessFirst) { if (tickWitness) WitnessFrame(); EscortFrame(); }
                else { EscortFrame(); if (tickWitness) WitnessFrame(); }
                if (killFrame >= 0 && releaseFrame < 0 && !Held())
                {
                    releaseFrame = frame;
                    releaseState = witness.currentBehaviourStateIndex;
                }
                escortWas = escortBody.position;
                escortYawWas = escortBody.eulerAngles.y;

                bool jumping = (bool)p.IsJumping.GetValue(navigator);
                if (jumping && beginFrame < 0)
                {
                    beginFrame = frame;
                    beginGap = Vector3.ProjectOnPlane(at - start, Vector3.up).magnitude;
                    if (row.WindowFromBegin) windowEnd = Time.time + row.WindowSeconds;
                }
                if (!jumping && wasJumping && landFrame < 0 && !escort.isEnemyDead)
                {
                    landFrame = frame;
                    if (!row.WindowFromBegin) windowEnd = Time.time + row.WindowSeconds;
                }
                wasJumping = jumping;
                if (beginFrame >= 0 && farFrame < 0 && held && Mathf.Abs(at.y - end.y) < LinkFloorTolerance) farFrame = frame;
                if (trace.Length < 2400 && (frame % 12 == 0 || frame == beginFrame || frame == landFrame || frame == killFrame))
                    trace.Append(" f" + frame + ": escort=" + V(escortBody.position - row.Origin) + (jumping ? " jumping" : "")
                        + (escort.isEnemyDead ? " dead" : "") + " witness=" + V(at - row.Origin) + " custody=" + held
                        + " seat=" + seatGap.ToString("0.000", CultureInfo.InvariantCulture)
                        + " state=" + witness.currentBehaviourStateIndex + ";");
                if (row.KillAfterFrames >= 0 && beginFrame >= 0 && releaseFrame < 0 && frame - beginFrame > row.KillAfterFrames + 180)
                    break; // Three seconds past the death with no release: the verdict below reports it.
            }

            // ---- verdicts ----
            string breakLine = Lines.FirstOrDefault(l => l.StartsWith("[UAT][Custody]", StringComparison.Ordinal) && l.Contains("event=broken"));
            string Facts() => " (begin frame " + beginFrame + ", land frame " + landFrame + ", far-floor frame " + farFrame
                + ", custody lost at frame " + lostFrame + ", first off-seat frame " + offSeatFrame + ", worst seat gap "
                + worstSeat.ToString("0.000", CultureInfo.InvariantCulture) + " m; trace:" + trace + ")";
            Check(beginFrame >= 0, row.Name + ": the escort never began a crossing on the link; agent onLink="
                + (escortAgent.isOnNavMesh && escortAgent.isOnOffMeshLink) + ", path=" + escortAgent.pathStatus + Facts());
            Check(offSeatFrame < 0, row.Name + ": the attachment holds the witness on his seat on every frame he is held, "
                + SeatTolerance.ToString("0.00", CultureInfo.InvariantCulture) + " m tolerance" + Facts());
            if (row.KillAfterFrames < 0)
            {
                Check(breakLine == null, row.Name + ": custody broke across the link: " + breakLine + Facts());
                Check(lostFrame < 0 && Held(), row.Name + ": custody is held on every frame of the watch" + Facts());
                Check(landFrame >= 0, row.Name + ": the escort lands on the upper floor" + Facts());
                Check(farFrame >= 0 && farFrame <= landFrame + 1, row.Name + ": the witness is on the far floor's storey (|y - "
                    + F(end.y) + "| < " + F(LinkFloorTolerance) + ") no later than the escort's land frame + 1" + Facts());
                return "PASS #1271 S3b " + row.Name + ": rise " + F(rise) + " m over " + F(Vector3.ProjectOnPlane(end - start, Vector3.up).magnitude)
                    + " m; the witness " + F(beginGap) + " m from the link start at the begin (frame " + beginFrame + "), the escort landed at frame "
                    + landFrame + " and the witness was on the far floor's storey at frame " + farFrame + "; custody held on every frame through "
                    + (row.WindowFromBegin ? "begin" : "landing") + " + " + F(row.WindowSeconds) + " s with no break, the witness on his seat on "
                    + "every frame (worst " + worstSeat.ToString("0.000", CultureInfo.InvariantCulture) + " m, after the landing "
                    + worstLandedSeat.ToString("0.000", CultureInfo.InvariantCulture) + " m); witness at " + V(witnessBody.position - row.Origin)
                    + ", escort at " + V(escortBody.position - row.Origin);
            }
            Check(killFrame >= 0 && (lostFrame < 0 || lostFrame > killFrame),
                row.Name + ": custody is held on every frame up to the kill (kill frame " + killFrame + ")" + Facts());
            Check(releaseFrame == killFrame, row.Name + ": the escort's death releases him on the kill frame " + killFrame
                + ", released at frame " + releaseFrame + Facts());
            Check(breakLine != null && breakLine.Contains("cause=escortDead") && breakLine.Contains("bound=True"),
                row.Name + ": the break names the dead escort and BindAgentAfterHoldServer bound his agent: " + breakLine + Facts());
            Check(releaseState == p.HidingState && escapeFrame < 0,
                row.Name + ": inside, his own reaction is to hide - state " + releaseState + " against " + p.HidingState
                + ", escape frame " + escapeFrame + Facts());
            Check(boundFrame >= 0, row.Name + ": within three frames of the release his agent has the body back, on navmesh: "
                + "agent enabled=" + witnessAgent.enabled + ", onNavMesh=" + witnessAgent.isOnNavMesh + ", updatePosition="
                + witnessAgent.updatePosition + ", body " + V(witnessBody.position - row.Origin) + Facts());
            return "PASS #1271 S3b " + row.Name + ": killed " + row.KillAfterFrames + " frames into the crossing, held on his seat on every "
                + "frame before it (worst " + worstSeat.ToString("0.000", CultureInfo.InvariantCulture) + " m), released on the kill frame "
                + releaseFrame + " into hiding, never the escape; his body on navmesh at frame " + boundFrame + ", " + boundAt
                + "; \"" + breakLine + "\"";
        }
        finally
        {
            void Step(Action step, string what)
            { try { step(); } catch (Exception error) { Debug.LogWarning($"[witness link fixture] {row.Name} teardown {what}: {error.Message}"); } }
            Step(() => { round.SpawnedEnemies.Remove(escort); round.SpawnedEnemies.Remove(witness); }, "spawned enemies");
            for (int i = 0; i < owned.Count; i++)
            {
                GameObject victim = owned[i];
                Step(() => { if (victim != null) Object.DestroyImmediate(victim); }, "scene");
            }
            Step(() => { if (link.valid) link.Remove(); }, "link");
            Step(() => { if (mesh.valid) mesh.Remove(); }, "navmesh");
            Step(() => { if (data != null) Object.DestroyImmediate(data); }, "navmesh data");
            escortIdentity = null;
            witnessIdentity = null;
            Physics.SyncTransforms();
        }
    }
}
