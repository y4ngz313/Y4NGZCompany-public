using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

internal static class BlacksiteObjectiveLeaseChecks
{
    private const string Namespace = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const ulong ObjectId = 1788201UL, CarrierId = 1788202UL, ContainerId = 1788203UL;
    private static readonly Vector3 Field = new Vector3(1788f, 0f, 2200f);
    private static Fixture active;

    internal static void Run(Assembly assembly, Harmony harmony, EnemyAI next)
    {
        FailedStandRotation(assembly, next);
        AccessRefusedAfterArrival(assembly, next);
        ClosedBarrierHolderKept(assembly, next);
        FailedStandFallback(assembly, next);
    }

    private static void FailedStandRotation(Assembly assembly, EnemyAI soldier)
    {
        using (var scene = new Fixture(assembly, soldier, "FailedStandRotation"))
        {
            scene.Initialize(false);
            Vector3 first = scene.Approach();
            scene.TickPhase("Approach");
            scene.Release("NoProgress", "fixture stall");
            scene.Assert(scene.FailedStands == 1 && scene.Failed(first),
                $"NoProgress Approach must remember the published stand {first}, failedStands={scene.FailedStands}");

            scene.Reserve();
            Vector3 second = scene.Approach();
            float firstSecond = Vector3.Distance(first, second);
            scene.Assert(firstSecond >= scene.FailedRadius,
                $"second stand must rotate beyond the failed radius={scene.FailedRadius:0.000}, distance={firstSecond:0.000}");
            scene.TickPhase("Approach");
            scene.Release("NoProgress", "fixture second stall");
            scene.Assert(scene.FailedStands == 2 && scene.Failed(first) && scene.Failed(second),
                $"both local failed stands must survive attempt closure, failedStands={scene.FailedStands}");

            scene.Reserve();
            Vector3 third = scene.Approach();
            float firstThird = Vector3.Distance(first, third), secondThird = Vector3.Distance(second, third);
            scene.Assert(firstThird >= scene.FailedRadius && secondThird >= scene.FailedRadius,
                $"third stand must avoid both failures, radius={scene.FailedRadius:0.000}, distances={firstThird:0.000}/{secondThird:0.000}");
            scene.TickPhase("Travel");
            scene.Release("NoProgress", "fixture travel stall");
            scene.Assert(scene.FailedStands == 2 && !scene.Failed(third),
                $"Travel NoProgress must not blame the stand {third}, failedStands={scene.FailedStands}");

            scene.Reserve();
            Vector3 interrupted = scene.Approach();
            scene.TickPhase("Approach");
            scene.Release("Threat", "fixture interruption");
            scene.Assert(scene.FailedStands == 2 && !scene.Failed(interrupted),
                $"Threat interruption must not blame the stand {interrupted}, failedStands={scene.FailedStands}");
            Debug.Log($"PASS objective approach (#1788 W2-S2 FailedStandRotation): two failed stands persisted, P1-P2={firstSecond:0.000} m, P1-P3={firstThird:0.000} m, P2-P3={secondThird:0.000} m (radius={scene.FailedRadius:0.000} m), Travel and Threat kept failedStands={scene.FailedStands}.");
        }
    }

    private static void AccessRefusedAfterArrival(Assembly assembly, EnemyAI soldier)
    {
        using (var scene = new Fixture(assembly, soldier, "AccessRefusedAfterArrival"))
        {
            scene.Initialize(false);
            Vector3 first = scene.Approach();
            scene.Arrive(first);
            scene.Assert(scene.Access(), $"unobstructed published stand {first} must admit physical access");
            var panel = scene.BlockPickupLine(first);
            string refusal = scene.Line(first);
            scene.Assert(refusal != null && refusal.Contains(panel.name) && !scene.Access(),
                $"arrived pickup must be refused by {panel.name}, line={refusal ?? "clear"}, speed={scene.Agent.velocity.magnitude:0.000}");
            object job = scene.Job;
            for (int observe = 1; observe <= 15; observe++)
            {
                scene.Refresh();
                int measured = (int)Prop(job, "ObservesWithoutProgress");
                scene.Assert(scene.Phase == "Reserved" && measured == observe,
                    $"blocked arrival must retain lease before observe 16, observe={observe}, measured={measured}, phase={scene.Phase}, blocker={panel.name}");
            }
            scene.Refresh();
            scene.Assert(scene.Phase == "Available" && !(bool)Prop(job, "AttemptOpen"),
                $"blocked arrival must release on observe 16, phase={scene.Phase}, attemptOpen={Prop(job, "AttemptOpen")}, blocker={panel.name}");
            string close = scene.Logs.Find(line => line.Contains("no pickup access at the published point in 16 observes"));
            scene.Assert(close != null && close.Contains(panel.name) && close.Contains("cause=NoProgress"),
                $"observe-16 release must name the refused pickup and blocker={panel.name}, close={close ?? "missing"}");
            scene.Assert(scene.FailedStands == 1 && scene.Failed(first),
                $"refused arrival must remember stand={first}, failedStands={scene.FailedStands}");

            scene.Reserve();
            Vector3 replacement = scene.Approach();
            float separation = Vector3.Distance(first, replacement);
            string replacementRefusal = scene.Line(replacement);
            scene.Assert(panel.GetComponent<Collider>().enabled && separation >= scene.FailedRadius && replacementRefusal == null,
                $"retry must avoid failed stand and see around retained blocker={panel.name}, distance={separation:0.000}, radius={scene.FailedRadius:0.000}, line={replacementRefusal ?? "clear"}");
            Debug.Log($"PASS objective approach (#1788 W2-S2 AccessRefusedAfterArrival): settled speed={scene.Agent.velocity.magnitude:0.000} m/s, Reserved through 15 observes and released NoProgress on 16 behind {panel.name}, failedStands={scene.FailedStands}, retry separation={separation:0.000} m with a clear pickup line.");
        }
    }

    private static void ClosedBarrierHolderKept(Assembly assembly, EnemyAI soldier)
    {
        using (var scene = new Fixture(assembly, soldier, "ClosedBarrierHolderKept"))
        {
            scene.Initialize(true);
            Vector3 stand = scene.Approach();
            scene.Arrive(stand);
            scene.Assert(!(bool)Prop(scene.Container, "IsOpen") && scene.BarrierClosed && !scene.Access(),
                $"closed container must publish a lock stand and refuse pickup, closed={scene.BarrierClosed}, stand={stand}");
            object job = scene.Job;
            for (int observe = 1; observe <= 20; observe++)
            {
                scene.Refresh();
                int measured = (int)Prop(job, "ObservesWithoutProgress");
                scene.Assert(scene.Phase == "Reserved" && measured == observe && (bool)Prop(job, "AttemptOpen"),
                    $"closed-barrier holder must not expire as a refused open pickup, observe={observe}, measured={measured}, phase={scene.Phase}, closed={scene.BarrierClosed}");
            }
            scene.Assert(scene.FailedStands == 0 && scene.BarrierClosed,
                $"closed lock work must not poison failed stands, failedStands={scene.FailedStands}, closed={scene.BarrierClosed}");
            Debug.Log($"PASS objective approach (#1788 W2-S2 ClosedBarrierHolderKept): closed container retained Reserved at its lock stand for {(int)Prop(job, "ObservesWithoutProgress")} observes, stand distance={Vector3.Distance(soldier.transform.position, stand):0.000} m, failedStands={scene.FailedStands}.");
        }
    }

    private static void FailedStandFallback(Assembly assembly, EnemyAI soldier)
    {
        using (var scene = new Fixture(assembly, soldier, "FailedStandFallback"))
        {
            scene.Initialize(false);
            scene.BuildPickupPocket();
            List<Vector3> admissible = scene.PocketCandidates(out string candidates);
            scene.Assert(admissible.Count == 3 && admissible.TrueForAll(point =>
                    Mathf.Abs(point.x - Field.x) < .01f && point.z > Field.z),
                $"the U-shaped pocket must admit only heading 0 at the three radii, admissible={admissible.Count}: {candidates}");

            Vector3 stand = scene.Approach();
            int releases = 0;
            while (!admissible.TrueForAll(scene.Failed))
            {
                scene.Assert(releases < scene.FailureLimit - 1 && !scene.Failed(stand)
                        && admissible.Exists(point => Vector3.Distance(point, stand) < .01f),
                    $"clean pocket candidates must be preferred before fallback, stand={stand}, failedStands={scene.FailedStands}, failures={scene.Failures}, admissible={candidates}");
                int before = scene.Failures;
                scene.TickPhase("Approach");
                scene.Release("NoProgress", "fixture pocket stall");
                releases++;
                scene.Assert(scene.Failed(stand) && scene.Failures == before + 1,
                    $"a production Approach release must spend one failure and remember its pocket stand, stand={stand}, failures={before}->{scene.Failures}");
                if (admissible.TrueForAll(scene.Failed)) break;
                scene.Reserve();
                stand = scene.Approach();
            }

            scene.Reserve();
            scene.Assert(scene.OperatorIsLocal,
                $"fallback must be tested with a local operator so a refused probe would be charged, operator={soldier.transform.position}");
            int probesBefore = scene.ProbeFailures;
            Vector3 fallback = scene.Approach("no standing point published while only failed stands remain");
            scene.Arrive(fallback);
            string line = scene.Line(fallback);
            scene.Assert(scene.Failed(fallback) && scene.CanOccupy(fallback) && line == null
                    && scene.ProbeFailures == probesBefore,
                $"fallback must be a settled, occupiable failed stand with a clear pickup line and no probe charge, point={fallback}, failed={scene.Failed(fallback)}, line={line ?? "clear"}, probes={probesBefore}->{scene.ProbeFailures}");
            int failuresBefore = scene.Failures;
            object fallbackJob = scene.Job;
            scene.TickPhase("Approach");
            scene.Release("NoProgress", "fixture fallback stall");
            scene.Assert(!(bool)Prop(fallbackJob, "AttemptOpen") && scene.Failures == failuresBefore + 1
                    && scene.Failures <= scene.FailureLimit,
                $"a fallback stall must close Failed and spend the bounded history, attemptOpen={Prop(fallbackJob, "AttemptOpen")}, failures={failuresBefore}->{scene.Failures}/{scene.FailureLimit}");
            Debug.Log($"PASS objective approach (#1788 W2-S2 FailedStandFallback): admissible={admissible.Count} [{candidates}], covered by {releases} failed-stand releases (radius={scene.FailedRadius:0.000} m); fallback={fallback.ToString("0.000")} is settled, occupiable and line-clear, probe charges={probesBefore}->{scene.ProbeFailures}, subsequent NoProgress failures={failuresBefore}->{scene.Failures}/{scene.FailureLimit}.");
        }
    }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static bool Skip() => false;
    private static bool AllowServer(ref bool __result) { __result = true; return false; }

    // Only unspawned NGO boundaries are replaced. Identity resolution remains an id-to-object map;
    // all approach, physics, job, release and history decisions below are production methods.
    private static bool ResolveIdentity(ulong id, ref Unity.Netcode.NetworkObject __result)
    {
        active.Identities.TryGetValue(id, out __result);
        return false;
    }
    private static bool WriteRecord(object __instance, object[] __args)
    {
        if (!ReferenceEquals(__instance, active.Records)) return true;
        object backing = Get(__instance, "m_List");
        AccessTools.PropertySetter(backing.GetType(), "Item").Invoke(backing, __args);
        return false;
    }
    private static bool RecordEnumerator(object __instance, ref object __result)
    {
        if (!ReferenceEquals(__instance, active.Records)) return true;
        var copy = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(active.SnapshotType));
        int count = (int)Prop(__instance, "Count");
        var item = AccessTools.Property(__instance.GetType(), "Item");
        for (int i = 0; i < count; i++) copy.Add(item.GetValue(__instance, new object[] { i }));
        __result = AccessTools.Method(copy.GetType(), "GetEnumerator").Invoke(copy, null);
        return false;
    }
    private static bool CaptureLog(string area, string message)
    {
        active.Logs.Add("[" + area + "] " + message);
        return false;
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly Dictionary<ulong, Unity.Netcode.NetworkObject> Identities = new Dictionary<ulong, Unity.Netcode.NetworkObject>();
        internal readonly List<string> Logs = new List<string>();
        internal object Records, Manifest, Container;
        internal Type SnapshotType;
        internal NavMeshAgent Agent;
        private readonly Assembly assembly;
        private readonly EnemyAI soldier;
        private readonly string row;
        private readonly Harmony patches;
        private readonly Vector3 savedPosition;
        private readonly bool savedOutside, savedInitialized;
        private readonly NavMeshAgent savedPublicAgent;
        private object navigator, savedNavigatorAgent, savedCoordinator;
        private GameObject root, target;
        private NavMeshData data;
        private NavMeshDataInstance mesh;
        private Unity.Netcode.NetworkObject soldierIdentity;
        private ulong savedIdentity, savedBehaviourIdentity;
        private bool ownedIdentity, ownedAgent, savedAgentEnabled;
        private float savedBaseOffset;
        private Type manifestType, kindType, phaseType, jobPhaseType, causeType, resolverType, breachType;

        internal Fixture(Assembly assembly, EnemyAI soldier, string row)
        {
            this.assembly = assembly; this.soldier = soldier; this.row = row;
            patches = new Harmony("blacksite.native.objective-lease." + row);
            savedPosition = soldier.transform.position; savedOutside = soldier.isOutside;
            savedInitialized = (bool)Get(soldier, "_initialized");
            savedPublicAgent = soldier.agent;
            savedBehaviourIdentity = soldier.NetworkObjectId;
        }

        internal void Initialize(bool closed)
        {
            active = this;
            manifestType = assembly.GetType(Namespace + "BlacksiteObjectiveManifestController", true);
            SnapshotType = assembly.GetType(Namespace + "BlacksiteObjectiveSnapshot", true);
            kindType = assembly.GetType(Namespace + "BlacksiteObjectiveKind", true);
            phaseType = assembly.GetType(Namespace + "BlacksiteObjectivePhase", true);
            jobPhaseType = assembly.GetType(Namespace + "BlacksiteJobPhase", true);
            causeType = assembly.GetType(Namespace + "BlacksiteReleaseCause", true);
            resolverType = assembly.GetType(Namespace + "BlacksiteObjectiveApproach", true);
            breachType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.BreachContainerController", true);
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsServer"), nameof(AllowServer));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveIdentity));
            Patch(AccessTools.Method(assembly.GetType(Namespace + "BlacksiteDiagnostics", true), "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(breachType, "Start"), nameof(Skip));

            root = new GameObject("ObjectiveLease" + row);
            var sources = new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                    size = new Vector3(40, .2f, 40), area = 0 } };
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(Field, new Vector3(60, 10, 60)), Vector3.zero, Quaternion.identity);
            Assert(data != null, "fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);
            Box("LeaseFloor", root.transform, Field + Vector3.down * .1f, new Vector3(40, .2f, 40));

            soldierIdentity = soldier.GetComponent<Unity.Netcode.NetworkObject>();
            ownedIdentity = soldierIdentity == null;
            if (ownedIdentity) soldierIdentity = soldier.gameObject.AddComponent<Unity.Netcode.NetworkObject>();
            savedIdentity = soldierIdentity.NetworkObjectId;
            Register(soldierIdentity, CarrierId);
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(soldier, CarrierId);
            Agent = soldier.GetComponent<NavMeshAgent>();
            ownedAgent = Agent == null;
            if (ownedAgent) Agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            savedAgentEnabled = Agent.enabled; savedBaseOffset = Agent.baseOffset;
            Agent.enabled = true; Agent.baseOffset = 0f;
            navigator = Prop(soldier, "Navigator");
            savedNavigatorAgent = Get(navigator, "_agent"); savedCoordinator = Get(navigator, "_interactionCoordinator");
            Set(navigator, "_agent", Agent); Set(navigator, "_interactionCoordinator", null);
            soldier.agent = Agent; Set(soldier, "_initialized", true);
            soldier.isOutside = false;
            Arrive(Field + Vector3.forward * 4f);

            var missionRoot = new GameObject("LeaseMission");
            missionRoot.transform.SetParent(root.transform, false);
            missionRoot.transform.position = Field;
            var mission = missionRoot.AddComponent(assembly.GetType(Namespace + "BlacksiteRetrievalMissionController", true));
            // The squad director exists only for a server (SquadDirector => IsServer ? ... : null). The mission is a
            // server through the shipped setter as well as the prefix above, which misses callers the JIT compiled
            // with the auto-property inlined (AlertPropagationChecks, d1d01789) (#1788 W3-S2).
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer").SetValue(mission, true);
            missionRoot.AddComponent(assembly.GetType(Namespace + "BlacksiteShipController", true));
            Manifest = Prop(mission, "Objectives"); Records = Get(mission, "ObjectiveSnapshots");
            Set(Prop(mission, "SquadDirector"), "_insideMainEntrance", Field + Vector3.forward * 15f);
            Patch(AccessTools.PropertySetter(Records.GetType(), "Item"), nameof(WriteRecord));
            Patch(AccessTools.Method(Records.GetType(), "GetEnumerator"), nameof(RecordEnumerator));

            target = new GameObject(closed ? "LeaseShadowDrive" : "LeaseSalvage");
            target.transform.SetParent(root.transform, false);
            target.transform.position = Field + (closed ? new Vector3(-.48f, .14f, -2.03f) : Vector3.up * .14f);
            target.AddComponent<BoxCollider>().size = Vector3.one * .1f;
            Register(target.AddComponent<Unity.Netcode.NetworkObject>(), ObjectId);
            if (closed) BuildContainer(mission);
            Physics.SyncTransforms();
            object record = Activator.CreateInstance(SnapshotType);
            Set(record, "ObjectId", ObjectId);
            Set(record, "Kind", Enum.Parse(kindType, closed ? "ShadowDrive" : "Salvage"));
            Set(record, "Position", target.transform.position);
            Set(record, "Outside", false);
            Set(record, "Phase", Enum.Parse(phaseType, "Reserved"));
            Set(record, "CarrierId", CarrierId);
            Call(Get(Records, "m_List"), "Add", record);
            Assert(ReferenceEquals(AccessTools.Method(manifestType, "Resolve").Invoke(null, new object[] { ObjectId }),
                    target.GetComponent<Unity.Netcode.NetworkObject>()),
                $"target id={ObjectId} must resolve to the actual pickup transform");
            Assert(ReferenceEquals(Call(Manifest, "Soldier", CarrierId), soldier),
                $"carrier id={CarrierId} must resolve to the real soldier");
        }

        internal void Assert(bool ok, string why)
        {
            if (!ok) throw new Exception("objective approach (#1788 W2-S2 " + row + "): " + why);
        }
        internal object Record => AccessTools.Property(Records.GetType(), "Item").GetValue(Records, new object[] { 0 });
        internal object Job => Call(Manifest, "Job", Record);
        internal string Phase => Get(Record, "Phase").ToString();
        internal object History => Call(Manifest, "Attempts", ObjectId);
        internal int FailedStands => (int)Prop(History, "FailedStands");
        internal int Failures => (int)Prop(History, "Failures");
        internal int FailureLimit => (int)AccessTools.Field(History.GetType(), "MaxFailures").GetValue(null);
        internal int ProbeFailures => Convert.ToInt32(((IDictionary)Get(Manifest, "_pickupProbeFailures"))[ObjectId] ?? 0);
        internal bool OperatorIsLocal => (bool)AccessTools.Method(assembly.GetType(Namespace + "BlacksiteObjectivePolicy", true), "RefusalIsLocal")
            .Invoke(null, new object[] { !soldier.isOutside, Vector3.Distance(soldier.transform.position, target.transform.position) });
        internal float FailedRadius => (float)AccessTools.Field(manifestType, "FailedStandMetres").GetValue(null);
        internal bool BarrierClosed => (bool)Get(((IDictionary)Get(Manifest, "_approachBarrier"))[ObjectId], "Item1");
        internal bool Failed(Vector3 point) => (bool)Call(History, "IsFailedStand", point.x, point.y, point.z, FailedRadius);
        internal bool Access() => (bool)Call(Manifest, "HasPhysicalAccess", Record, null, soldier);
        internal string Line(Vector3 point) => (string)AccessTools.Method(resolverType, "PickupLineRefusal")
            .Invoke(null, new object[] { point + Vector3.up * Agent.baseOffset, target.transform, soldier.transform, null, ~0 });
        internal bool CanOccupy(Vector3 point) => (bool)AccessTools.Method(
                assembly.GetType(Namespace + "BlacksitePhysicalStep", true), "CanOccupy",
                new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Predicate<Collider>) })
            .Invoke(null, new object[] { soldier.transform, point, ~0, null });

        internal Vector3 Approach(string noPointMessage = "pickup approach must resolve")
        {
            object[] args = { Record, soldier, Vector3.zero };
            bool ok = (bool)AccessTools.Method(manifestType, "TryPickupApproach").Invoke(Manifest, args);
            string refusal = ((IDictionary)Get(Manifest, "_lastApproachRefusal"))[ObjectId] as string;
            Assert(ok, $"{noPointMessage}, failedStands={FailedStands}, probes={ProbeFailures}, phase={Phase}, refusal={refusal ?? "none"}");
            Vector3 point = (Vector3)args[2];
            var published = (IDictionary)Get(Manifest, "_pickupApproaches");
            Assert(published.Contains(ObjectId) && (Vector3)published[ObjectId] == point,
                $"resolver must publish stand={point}");
            return point;
        }
        internal void Arrive(Vector3 point)
        {
            Assert(Agent.Warp(point), $"carrier must bind to fixture navmesh at {point}");
            Agent.ResetPath(); Agent.velocity = Vector3.zero;
            soldier.transform.position = Agent.nextPosition;
            Physics.SyncTransforms();
            Assert(Agent.enabled && Agent.isOnNavMesh && (bool)Prop(soldier, "IsSettledForInteraction"),
                $"real carrier must settle on navmesh, speed={Agent.velocity.magnitude:0.000}");
        }
        internal void TickPhase(string phase)
        {
            object job = Job;
            Call(job, "Tick", Time.time, Enum.Parse(jobPhaseType, phase), 1f, .5f);
            Assert((bool)Prop(job, "AttemptOpen") && Prop(job, "Phase").ToString() == phase,
                $"production job must be open in {phase}, actual={Prop(job, "Phase")}");
        }
        internal void Release(string cause, string reason)
        {
            var release = AccessTools.Method(manifestType, "Release");
            var parameters = release.GetParameters();
            var args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++)
                args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
            args[0] = 0; args[1] = Enum.Parse(causeType, cause); args[2] = reason;
            release.Invoke(Manifest, args);
        }
        internal void Reserve()
        {
            object record = Record;
            Set(record, "Phase", Enum.Parse(phaseType, "Reserved")); Set(record, "CarrierId", CarrierId);
            AccessTools.Property(Records.GetType(), "Item").SetValue(Records, record, new object[] { 0 });
            Clear("_approachRetry"); Clear("_jobObserveAt"); Clear("_retryAt");
        }
        internal void Refresh()
        {
            // No editor frames advance in this synchronous native row. Only time throttles are
            // cleared: production ObserveJob/Tick owns the watermark and observe counter.
            Clear("_jobObserveAt"); Clear("_approachRetry");
            Call(Manifest, "Refresh", 0);
        }
        private void Clear(string field) => ((IDictionary)Get(Manifest, field)).Clear();

        internal GameObject BlockPickupLine(Vector3 point)
        {
            float eye = (float)AccessTools.Field(resolverType, "PickupEyeHeight").GetValue(null);
            float lift = (float)AccessTools.Field(resolverType, "PickupTargetLift").GetValue(null);
            Vector3 from = point + Vector3.up * (Agent.baseOffset + eye);
            Vector3 to = target.transform.position + Vector3.up * lift;
            var panel = Box("LeasePickupPanel", root.transform, (from + to) * .5f, new Vector3(.25f, .65f, .05f));
            panel.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up));
            Physics.SyncTransforms();
            return panel;
        }
        internal void BuildPickupPocket()
        {
            // Physical walls are deliberately not baked: the ring must reject the other spokes
            // through its real body-fit and pickup-line tests, not through missing navmesh.
            Box("LeasePocketLeft", root.transform, Field + new Vector3(-.6f, 1.25f, 1f), new Vector3(.2f, 2.5f, 3.2f));
            Box("LeasePocketRight", root.transform, Field + new Vector3(.6f, 1.25f, 1f), new Vector3(.2f, 2.5f, 3.2f));
            Box("LeasePocketBack", root.transform, Field + new Vector3(0f, 1.25f, -.6f), new Vector3(1.4f, 2.5f, .2f));
            Physics.SyncTransforms();
        }

        internal List<Vector3> PocketCandidates(out string description)
        {
            var points = new List<Vector3>();
            var names = new List<string>();
            Vector3 centre = (Vector3)Call(Manifest, "SupportFloor", Record);
            int rings = (int)AccessTools.Field(resolverType, "Rings").GetValue(null);
            int headings = (int)AccessTools.Field(resolverType, "Headings").GetValue(null);
            float min = (float)AccessTools.Field(resolverType, "ObjectRingMin").GetValue(null);
            float step = (float)AccessTools.Field(resolverType, "ObjectRingStep").GetValue(null);
            var tryStand = AccessTools.Method(resolverType, "TryStand");
            for (int ring = 0; ring < rings; ring++)
            {
                float radius = min + ring * step;
                for (int heading = 0; heading < headings; heading++)
                {
                    float degrees = heading * (360f / headings);
                    Vector3 candidate = centre + Quaternion.Euler(0f, degrees, 0f) * Vector3.forward * radius;
                    // The production single-point resolver proves navmesh, storey and route;
                    // the same body-fit and pickup-line methods used by TryRing prove the pocket.
                    object[] args = { candidate, soldier, Vector3.zero, null, null };
                    if (!(bool)tryStand.Invoke(null, args)) continue;
                    Vector3 point = (Vector3)args[2];
                    if (!CanOccupy(point) || Line(point) != null) continue;
                    points.Add(point);
                    names.Add($"r={radius:0.00},heading={degrees:0},point={point.ToString("0.000")}");
                }
            }
            description = string.Join("; ", names);
            return points;
        }

        private void BuildContainer(object mission)
        {
            var containerRoot = new GameObject("LeaseClosedContainer");
            containerRoot.transform.SetParent(root.transform, false); containerRoot.transform.position = Field;
            var anchor = new GameObject("LockAnchor");
            anchor.transform.SetParent(containerRoot.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 2.58f * .52f, .13f);
            const float width = 2.60f, height = 2.58f, length = 3.05f, thickness = .08f;
            Box("LeaseLeft", containerRoot.transform, Field + new Vector3(-(width - thickness) * .5f, height * .5f, -length * .5f), new Vector3(thickness, height, length));
            Box("LeaseRight", containerRoot.transform, Field + new Vector3((width - thickness) * .5f, height * .5f, -length * .5f), new Vector3(thickness, height, length));
            Box("LeaseBack", containerRoot.transform, Field + new Vector3(0f, height * .5f, -length + thickness * .5f), new Vector3(width, height, thickness));
            Box("LeaseRoof", containerRoot.transform, Field + new Vector3(0f, height - thickness * .5f, -length * .5f), new Vector3(width, thickness, length));
            Box("LeaseDoor", containerRoot.transform, Field + new Vector3(0f, height * .5f, -thickness * .5f), new Vector3(width, height, thickness));
            var identity = containerRoot.AddComponent<Unity.Netcode.NetworkObject>();
            Register(identity, ContainerId);
            Container = containerRoot.AddComponent(breachType);
            Set(Container, "_networkObject", identity); Set(Container, "_lockAnchor", anchor.transform);
            Set(Container, "_openLocal", false);
            Set(Get(mission, "_expectedTargetId"), "m_InternalValue", ContainerId);
            var containers = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
            if (!containers.Contains(Container)) containers.Add(Container);
            Assert(ReferenceEquals(AccessTools.Method(breachType, "FindByNetworkId").Invoke(null, new object[] { ContainerId }), Container),
                $"closed barrier id={ContainerId} must resolve to the real container");
        }
        private static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name; box.transform.SetParent(parent, false);
            box.transform.position = position; box.transform.localScale = size;
            return box;
        }
        private void Register(Unity.Netcode.NetworkObject identity, ulong id)
        {
            AccessTools.Property(typeof(Unity.Netcode.NetworkObject), "NetworkObjectId").SetValue(identity, id);
            Identities.Add(id, identity);
        }
        private void Patch(MethodBase method, string prefix)
            => patches.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveLeaseChecks), prefix));

        public void Dispose()
        {
            if (Container != null)
                ((IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null)).Remove(Container);
            (Records as IDisposable)?.Dispose();
            if (navigator != null)
            {
                Set(navigator, "_agent", savedNavigatorAgent);
                Set(navigator, "_interactionCoordinator", savedCoordinator);
            }
            soldier.agent = savedPublicAgent;
            Set(soldier, "_initialized", savedInitialized);
            if (Agent != null)
            {
                if (ownedAgent) Object.DestroyImmediate(Agent);
                else { Agent.baseOffset = savedBaseOffset; Agent.enabled = savedAgentEnabled; }
            }
            if (soldierIdentity != null)
            {
                AccessTools.Property(typeof(Unity.Netcode.NetworkObject), "NetworkObjectId").SetValue(soldierIdentity, savedIdentity);
                if (ownedIdentity) Object.DestroyImmediate(soldierIdentity);
            }
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(soldier, savedBehaviourIdentity);
            Object.DestroyImmediate(root);
            if (mesh.valid) mesh.Remove();
            Object.DestroyImmediate(data);
            soldier.isOutside = savedOutside; soldier.transform.position = savedPosition;
            Physics.SyncTransforms();
            patches.UnpatchSelf();
            active = null;
        }
    }
}
