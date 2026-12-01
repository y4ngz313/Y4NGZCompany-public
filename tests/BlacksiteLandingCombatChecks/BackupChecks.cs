using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 S1.4/S1.5 on a real two-storey baked NavMesh: a lower floor, an upper floor six metres
// above it, and a ramp between them. Server identity, voice delivery and network identity
// resolution are the only fixture boundaries; manifest, response and idle selection are compiled.
public static class BlacksiteBackupChecks
{
    private static readonly Dictionary<ulong, NetworkObject> identities = new Dictionary<ulong, NetworkObject>();
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Skip() => false;
    private static NetworkManager fakeManager;
    private static bool Manager(ref NetworkManager __result) { __result = fakeManager; return false; }
    private static bool LocalClient(ref ulong __result) { __result = 0; return false; }
    private static bool Resolve(ulong id, ref NetworkObject __result)
    { if (!identities.TryGetValue(id, out __result)) return true; return false; }
    // #1293 R4: the car's link keeps its lane in the member's mission broker; these members are
    // unspawned, so the link-end row answers TryGetMission with the fixture's mission.
    private static object linkMission;
    private static bool LinkMission(object[] __args, ref bool __result)
    { __args[0] = linkMission; __result = linkMission != null; return false; }
    // #1305 J3 (b): the fixture has no room graph, so this stands every idle place in one room.
    private static bool OneRoom(ref int __result) { __result = 0; return false; }
    // The installed player's NativeArray enumerator is incompatible with this older editor;
    // retain native indexed reads instead.
    private static bool SnapshotEnumerator<T>(NetworkList<T> __instance, ref IEnumerator<T> __result) where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }
    // #874 S7.6: every [UAT] line the manifest writes during a scenario, so "logged once per goal
    // change" is asserted on the emitted line rather than on the state behind it. The prefix
    // returns true, so the production logger still runs and still decides its own suppression.
    private static readonly List<string> diagnostics = new List<string>();
    private static bool LogSpy(string area, string message)
    { diagnostics.Add("[" + area + "] " + message); return true; }
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);

    // #1018 S4 (block 9): the duty board's OrderFor both READ and PLANNED, so every row below could
    // decide one member's order by asking for it. After S4 OrderFor is a read and planning is the
    // planner's once-per-server-tick pass, so these rows call the planner's single-member seam
    // instead: it runs the SAME planning body the pass runs, for this member only, and returns the
    // projection. A row that tested one member's rule therefore still tests exactly that rule.
    //
    // The cadence itself is not tested here and must not be: it is pinned by the no-reset
    // persistence rows in BlacksiteDutyChecks and the two-core A/B rows in BlacksiteBehaviourChecks.
    private static object PlanAndOrderFor(object manifest, object member)
    {
        var planner = AccessTools.Property(manifest.GetType(), "Planner").GetValue(manifest);
        return AccessTools.Method(planner.GetType(), "PlanMember").Invoke(planner, new[] { member });
    }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);

    // #1020 S6: the TickDutyJobs forwarder is deleted, and this IS the pass it stood in front of -
    // the whole-squad broker sweep, interior scan, route observation, membership sweep and
    // per-member plan. Every row below that drove the forwarder meant "run the squad pass".
    //
    // The forwarder was TickInteriorReachability(); Planner.Tick(Time.time);, so it ran the interior
    // scan FIRST and the planner's Tick runs the broker sweep first and the scan second. That
    // reordering is production-invisible: TickDutyJobs had zero production callers and every real
    // call site already entered Planner.Tick.
    //
    // #1293 R3: the pass evaluates only the members asked to decide (MarkDirty) or due. Every row
    // here means a pass over the whole squad, so every member is marked first, standing in for the
    // decision requests production raises between two passes.
    private static void TickPlanner(object manifest)
    {
        var planner = AccessTools.Property(manifest.GetType(), "Planner").GetValue(manifest);
        AccessTools.Method(planner.GetType(), "MarkAllDirty").Invoke(planner, null);
        AccessTools.Method(planner.GetType(), "Tick").Invoke(planner, new object[] { Time.time });
    }
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    private const float FloorY = 0f, UpperY = 6f;
    // #874 S7.6: two further storeys, both disconnected from the entrance floor by construction.
    // IslandY sits 2.5 m up, inside the response's off-storey threshold, so a guard answering a
    // call there is on its OWN storey as far as the order is concerned and the bounded
    // alternatives (support slot, floor node, entrance hold) are what must resolve it. DeepY sits
    // 30 m down, outside that threshold: the run's mineshaft shape, where the reported floor is
    // reachable only by the elevator (LogOutput.log L9536-L9979, reported floor y=-219.3 against
    // an entrance storey at y=-182.16).
    private const float IslandY = 2.5f, DeepY = -30f;
    // The anchor order's goal is the reported floor point put back on the NavMesh, so it may sit
    // up to the same-storey tolerance away from the raw reported height and no further.
    private const float AnchorSlack = 1.25f;
    // #874 S9.5. LedgeX sits 15 m clear of every baked box, so nothing within the response's own
    // three-metre NavMesh sample radius carries a mesh: the only evidence about that spot is
    // physical, which is the stair the run's reporter was standing on. AirborneRaise 1.80 m is
    // inside BlacksitePhysicalStep's 1.96 m body capsule and well above the 1.25 m same-storey
    // tolerance, so it is a genuine off-floor displacement that must still anchor on the floor.
    private const float LedgeX = 230f, LedgeY = 0f, AirborneRaise = 1.8f;
    // A 0.9 m box beside the last good navmesh point: inside one body height vertically and inside
    // the three-metre sample radius horizontally, so the last good point is a better sample of the
    // SAME place rather than a different one.
    private const float StepY = .9f;
    // Two further reports on the same storey. Both are above FloorAnchorTolerance 2.5 (so the
    // NavMesh sample under them is refused and unchanged code adopts the raw airborne height) and
    // both are under FloorChangeMetres 3 (so neither is a material floor change), which is exactly
    // the -182.1 -> -181.3 -> -179.8 walk the run's anchor took.
    private const float OffFloorRaiseA = 2.6f, OffFloorRaiseB = 2.9f;
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Vector3 Upstairs = new Vector3(200, UpperY, 216);
    private static readonly Vector3 Entrance = new Vector3(200, FloorY, 188);
    private static readonly Vector3 Island = new Vector3(176, IslandY, 196);
    private static readonly Vector3 Deep = new Vector3(200, DeepY, 200);

    private static Transform Marker(GameObject parent, string name, Vector3 localPosition)
    {
        var marker = new GameObject(name);
        marker.transform.SetParent(parent.transform, false);
        marker.transform.localPosition = localPosition;
        return marker.transform;
    }

    private static NavMeshBuildSource Box(Vector3 center, Vector3 size, Quaternion rotation) => new NavMeshBuildSource
    { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(center, rotation, Vector3.one), size = size, area = 0 };

    public static void Run(Assembly assembly, Harmony parent, EnemyAI original, object manifest, object director)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var harmony = new Harmony(parent.Id + ".backup");
        var patches = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteBackupChecks), prefix)); patches.Add(method); }
        var members = (IList)Get(manifest, "_members");
        var records = Prop(manifest, "Records");
        // The replicated list is backed by a NativeList, so reads go through the NetworkList
        // indexer rather than IList.
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        object RecordAt(int index) => recordItem.GetValue(records, new object[] { index });
        var recordType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var backupPhase = assembly.GetType(ns + "BlacksiteBackupPhase", true);
        // #1018 S4 (design note F.3.2): the plan state kept the name `Duty` and every field name it
        // had, and moved onto BlacksiteSquadPlanner, which is a NESTED type - so the inner lookup
        // goes through the planner's own type and every Get/Set row below is unchanged.
        var planner = Prop(manifest, "Planner");
        var dutyType = AccessTools.Inner(planner.GetType(), "Duty");
        var floors = new List<NavMeshBuildSource>
        {
            Box(new Vector3(200, FloorY - .1f, 196), new Vector3(30, .2f, 26), Quaternion.identity),
            Box(new Vector3(200, UpperY - .1f, 216), new Vector3(30, .2f, 12), Quaternion.identity),
            // #874 S7.6: the 2.5 m island. Its 4 m of clear air to the entrance floor and its 4 m
            // horizontal gap keep it a separate layer, so no path ever crosses onto it.
            Box(new Vector3(Island.x, IslandY - .1f, Island.z), new Vector3(10, .2f, 10), Quaternion.identity)
        };
        var withRamp = new List<NavMeshBuildSource>(floors)
        { Box(new Vector3(200, 3f, 204.5f), new Vector3(6, .2f, 15.2f), Quaternion.Euler(-23.2f, 0, 0)) };
        var bounds = new Bounds(new Vector3(200, 3, 202), new Vector3(70, 40, 70));
        var settings = NavMesh.GetSettingsByIndex(0);
        var connectedData = NavMeshBuilder.BuildNavMeshData(settings, withRamp, bounds, Vector3.zero, Quaternion.identity);
        var severedData = NavMeshBuilder.BuildNavMeshData(settings, floors, bounds, Vector3.zero, Quaternion.identity);
        // #874 S7.6: the elevator-only storey is its own bake 30 m down, added only for the
        // scenario that needs it, so no other scenario's geometry moves.
        var deepData = NavMeshBuilder.BuildNavMeshData(settings,
            new List<NavMeshBuildSource> { Box(new Vector3(200, DeepY - .1f, 196), new Vector3(30, .2f, 26), Quaternion.identity) },
            new Bounds(new Vector3(200, DeepY, 196), new Vector3(40, 8, 36)), Vector3.zero, Quaternion.identity);
        Check(connectedData != null && severedData != null && deepData != null, "two-storey response fixture must bake");
        var mesh = NavMesh.AddNavMeshData(connectedData);
        bool connected = true;
        void UseRamp(bool ramp)
        {
            if (connected == ramp) return;
            mesh.Remove(); mesh = NavMesh.AddNavMeshData(ramp ? connectedData : severedData); connected = ramp;
        }
        var soldiers = new List<EnemyAI>();
        var nodes = new List<GameObject>();
        var islandNodes = new List<GameObject>();
        var deepNodes = new List<GameObject>();
        object savedShipAccess = null, savedPassage = null; var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        object ship = Prop(manifest, "Ship");
        try
        {
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(True));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(original.GetType(), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(original.GetType(), "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(manifest.GetType(), "Resolve"), nameof(Resolve));
            Patch(AccessTools.Method(assembly.GetType(ns + "BlacksiteDiagnostics", true), "Log"), nameof(LogSpy));
            // The manifest writes records back through the replicated list. Nothing here is
            // spawned, so ownership arbitration and dirty marking are fixture boundaries; the
            // list contents themselves stay native.
            fakeManager = (NetworkManager)FormatterServices.GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(Manager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(LocalClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(records.GetType(), "MarkNetworkObjectDirty"), nameof(Skip));
            var enumerator = AccessTools.Method(records.GetType(), "GetEnumerator");
            harmony.Patch(enumerator, prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteBackupChecks), nameof(SnapshotEnumerator)).MakeGenericMethod(recordType)));
            patches.Add(enumerator);
            Set(records, "m_NetworkBehaviour", Get(manifest, "_mission"));
            savedShipAccess = AccessTools.Property(shipType, "AccessValidated").GetValue(ship);
            AccessTools.PropertySetter(shipType, "AccessValidated").Invoke(ship, new object[] { true });
            // A report is answered only while the squad is on the moon, which since #1174 is
            // PassageProven rather than AccessValidated; without it every report
            // below returned before dispatching (#1271 S3b, identical on base 3838ceca).
            savedPassage = AccessTools.Property(shipType, "PassageProven").GetValue(ship);
            AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new object[] { true });
            Set(director, "_insideMainEntrance", Entrance);
            Set(director, "_outsideMainEntrance", new Vector3(200, FloorY, 186));
            Call(director, "Reset"); members.Clear(); Call(manifest, "ClearDutyJobs");

            EnemyAI Make(string name, int index, ulong id, byte equipment, Vector3 point)
            {
                var go = new GameObject(name); owned.Add(go); go.transform.position = point;
                var s = (EnemyAI)go.AddComponent(original.GetType());
                s.agent = go.AddComponent<NavMeshAgent>();
                Call(Prop(s, "Navigator"), "Bind", s.agent);
                var net = go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                identities[id] = net;
                Set(s, "_index", index); Set(s, "_combatController", null);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "Equipment", equipment); Set(spawn, "m_InternalValue", state);
                s.isOutside = false; s.isEnemyDead = false; s.agent.Warp(point);
                members.Add(s); Call(director, "RegisterMember", s);
                soldiers.Add(s); return s;
            }
            var guardA = Make("BackupGuardA", 4, 201, (byte)2, new Vector3(196, FloorY, 190));
            var guardB = Make("BackupGuardB", 5, 202, (byte)2, new Vector3(204, FloorY, 190));
            var operatorRaider = Make("BackupOperator", 0, 203, (byte)1, Upstairs);
            var helper = Make("BackupHelper", 1, 204, (byte)1, new Vector3(200, FloorY, 194));
            void MakeNodes(List<GameObject> into, params Vector3[] points)
            {
                foreach (var point in points)
                { var node = new GameObject("BackupNode"); owned.Add(node); node.transform.position = point; into.Add(node); }
            }
            MakeNodes(nodes, new Vector3(196, UpperY, 214), new Vector3(204, UpperY, 218), new Vector3(192, FloorY, 192));
            // #874 S7.6: a real facility floor carries hundreds of AI nodes, and the node loop and
            // the entrance hold share ONE four-route-per-member frame budget. Five nodes on a
            // storey the guard cannot walk to is enough to spend that budget the way the run's
            // floor did, which is what starved the hold (LogOutput.log L9979).
            MakeNodes(islandNodes,
                Island + new Vector3(-3, 0, -3), Island + new Vector3(3, 0, -3),
                Island + new Vector3(-3, 0, 3), Island + new Vector3(3, 0, 3), Island);
            MakeNodes(deepNodes,
                Deep + new Vector3(-4, 0, 4), Deep + new Vector3(4, 0, 4),
                Deep + new Vector3(-4, 0, -8), Deep + new Vector3(4, 0, -8), Deep + new Vector3(-8, 0, -4));
            // No AINode tag exists in the fixture project, so the node caches are always supplied
            // explicitly; mission cleanup drops them and every scenario restores its own set.
            void Nodes(GameObject[] set)
            { Set(manifest, "_insideSearchNodes", set); Set(manifest, "_outsideSearchNodes", Array.Empty<GameObject>()); }
            Nodes(nodes.ToArray());
            var duties = (IDictionary)Get(planner, "_duties");
            var responses = (IDictionary)Get(manifest, "_backupResponses");
            var supportUntil = (IDictionary)Get(manifest, "_supportUntil");
            var planningBlocked = (IDictionary)Get(manifest, "_planningBlocked");
            var backupGuards = Get(manifest, "_backupGuards");
            // A single synchronous editor frame never rolls the per-frame candidate budget or the
            // three-second support cache, so a fixture replan clears both explicitly. The support
            // cursor and its rejection count are deliberately retained: successive passes must
            // advance through the whole candidate circle exactly as successive frames do.
            var blockedSupport = (IDictionary)Get(manifest, "_blockedSupport");
            void Replan(ulong id)
            {
                Set(manifest, "_candidatePathFrame", -1);
                // A deferred pass retries on the next frame; a refused one keeps its three-second
                // cached answer, which is what leaves route budget for the bounded alternatives.
                if (!blockedSupport.Contains(id) || blockedSupport[id].ToString() == "PlanningBudget") supportUntil.Remove(id);
                planningBlocked.Remove(id);
                if (responses.Contains(id)) Set(responses[id], "NextPlan", -1f);
            }
            // #1271 S3b: a report. With no post open it opens one (the dispatch); otherwise it only moves it.
            void Dispatch(EnemyAI reporter, bool casualty) => Call(manifest, "RequestGuardBackup", reporter, casualty);
            bool CalledIn(ulong id) => (bool)Call(manifest, "GuardCalledIn", id);
            int LoggedAnchorLines(EnemyAI guard) => diagnostics.Count(line => line.StartsWith("[Backup]")
                && line.Contains("member=" + Prop(guard, "MemberIndex") + ",") && line.Contains("reason=FloorAnchor"));
            object Record(ulong objectId, string kind, string phase, ulong carrier, Vector3 point)
            {
                var record = Activator.CreateInstance(recordType);
                Set(record, "ObjectId", objectId); Set(record, "CarrierId", carrier);
                Set(record, "Kind", Enum.Parse(kindType, kind)); Set(record, "Phase", Enum.Parse(phaseType, phase));
                Set(record, "Position", point); Set(record, "Outside", false);
                return record;
            }
            var pathProbe = new NavMeshPath();
            bool Reaches(EnemyAI from, Vector3 goal) => NavMesh.CalculatePath(from.transform.position, goal, NavMesh.AllAreas, pathProbe)
                && pathProbe.status == NavMeshPathStatus.PathComplete;
            Check(Reaches(guardA, Upstairs), "the baked ramp connects the entrance floor to the upstairs floor");

            // (g) A guard holding a reservation is dispatched: the reservation is released as an
            // interruption, and no dispatched guard can be selected as an operator afterwards.
            var cargo = new GameObject("BackupPayload"); owned.Add(cargo); cargo.transform.position = Upstairs;
            var cargoNet = cargo.AddComponent<NetworkObject>(); identities[900] = cargoNet;
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", Record(900, "Payload", "Reserved", 201UL, Upstairs));
            Call(manifest, "BeginAttempt", RecordAt(0), 201UL);
            Dispatch(operatorRaider, false);
            Check(CalledIn(201) && CalledIn(202), "a damage report dispatches both rifle guards");
            var released = RecordAt(0);
            Check(Get(released, "Phase").ToString() == "Available" && (ulong)Get(released, "CarrierId") == ulong.MaxValue,
                "a dispatched guard's reservation is released instead of being kept while it answers the call");
            var history = ((IDictionary)Get(manifest, "_attempts"))[900UL];
            Check((int)Prop(history, "Failures") == 0, "releasing a reservation to a backup call is an interruption, not an objective failure");
            var selectOperator = AccessTools.Method(manifest.GetType(), "SelectOperator");
            object Select(object record, IEnumerable<EnemyAI> candidates)
            {
                var typed = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(original.GetType()));
                foreach (var s in candidates) typed.Add(s);
                return selectOperator.Invoke(manifest, new object[] { record, typed });
            }
            Check(Select(Record(900, "Payload", "Available", ulong.MaxValue, Upstairs), new[] { guardA, guardB }) == null,
                "a dispatched guard is never selected as the objective operator");
            Check(Select(Record(900, "Payload", "Available", ulong.MaxValue, Upstairs), new[] { guardA, helper }) == helper,
                "an uncalled raider is still selectable while the guards answer the call");
            Call(nativeRecords, "Clear");

            // (a) The response chooses an upstairs support position with a complete stairs route.
            var goals = new List<Vector3>();
            foreach (var guard in new[] { guardA, guardB })
            {
                ulong id = (ulong)Prop(guard, "NetworkObjectId");
                Replan(id);
                var order = PlanAndOrderFor(manifest, guard);
                Vector3 goal = (Vector3)Prop(order, "Destination");
                Check(Mathf.Abs(goal.y - UpperY) <= 1.25f,
                    "the response stands on the REPORTED floor, not the guard's own: goal=" + goal + ", guard=" + guard.transform.position);
                Check(Reaches(guard, goal), "the chosen upstairs support position has a complete route from the entrance floor");
                Check(goals.All(g => Vector3.Distance(g, goal) >= 1.2f), "the two guards take separately reserved positions");
                goals.Add(goal);
                Check(Get(duties[id], "Intent").ToString().Contains("Backup"), "the response owns the guard's duty");
            }
            ulong idA = (ulong)Prop(guardA, "NetworkObjectId"), idB = (ulong)Prop(guardB, "NetworkObjectId");
            Set(manifest, "_candidatePathFrame", -1); Call(manifest, "TickGuardBackup");
            Check(Get(responses[idA], "Phase").ToString() == "TravelToReportedFloor",
                "a guard on the entrance floor is travelling to the reported floor, phase=" + Get(responses[idA], "Phase"));
            var budgetA = Get(duties[idA], "Budget");
            // The travel phase opens its own attempt; replanning inside it keeps that clock.
            Set(manifest, "_candidatePathFrame", -1);
            TickPlanner(manifest);
            Check(Prop(budgetA, "Kind").ToString() == "Backup", "the response owns the guard's progress budget");
            int generation = (int)Prop(budgetA, "Generation");
            guardA.agent.Warp(new Vector3(200, 4.4f, 208));
            Set(manifest, "_candidatePathFrame", -1);
            TickPlanner(manifest);
            Check(CalledIn(idA), "an advancing guard is not released by its own progress budget");
            Check((int)Prop(budgetA, "Generation") == generation, "replanning inside one response phase keeps the unresolved clock");

            // (iii) #1271 S3b (replaces (f), whose stall ended the guard's response): backup is a post
            // (pass rule 8), not a dispatch/return loop. In round 2 every stall, blocked plan and 12 s
            // quiet ended the response and the next report dispatched it again (Player.log
            // 28858..39761). The first report opens the post; two more reports 8 s apart and a motion
            // stall on one guard between them neither end it nor dispatch it again. An editor call has
            // one Time.time, so the 8 s are emulated by stepping the stored clocks back. #874 S4: the
            // stall is the motion monitor's stalled signal, delivered to the planner's one entry point.
            void StepClocks(float seconds)
            {
                foreach (string clock in new[] { "_backupBegan", "_backupLastThreat" })
                    Set(manifest, clock, (float)Get(manifest, clock) - seconds);
            }
            int Dispatches() => diagnostics.Count(line => line.StartsWith("[Backup] dispatch "));
            string Ends() => string.Join(" | ", diagnostics.Where(line => line.StartsWith("[Backup]") && line.Contains("response ended")));
            // The goal the planner gives a guard on the post, re-planned until it lands on floorY or
            // four passes are spent (a spent route budget defers a pass rather than answering it).
            Vector3 PostGoal(EnemyAI guard, float floorY)
            {
                ulong id = (ulong)Prop(guard, "NetworkObjectId"); Vector3 goal; int pass = 0;
                do { Replan(id); goal = (Vector3)Prop(PlanAndOrderFor(manifest, guard), "Destination"); }
                while (Mathf.Abs(goal.y - floorY) > 1.25f && ++pass < 4);
                return goal;
            }
            guardA.agent.Warp(new Vector3(196, FloorY, 190)); guardB.agent.Warp(new Vector3(204, FloorY, 190));
            foreach (var s in new[] { operatorRaider, helper }) Set(Prop(s, "Navigator"), "_hasLastGoodNavPosition", false);
            responses.Clear(); Call(backupGuards, "Clear"); diagnostics.Clear();
            operatorRaider.transform.position = Upstairs;
            Dispatch(operatorRaider, false);
            foreach (var guard in new[] { guardA, guardB }) PostGoal(guard, UpperY);
            Check(Get(duties[idA], "Intent").ToString().Contains("Backup"),
                "(iii) setup: the guard's duty is the post, so the stall takes the planner's Backup answer");
            StepClocks(8f);
            Dispatch(operatorRaider, false);
            Call(planner, "NoteStalled", guardA, (Vector3)Get(manifest, "_backupPoint"),
                Enum.Parse(assembly.GetType(ns + "BlacksitePathState", true), "Complete"));
            Set(manifest, "_candidatePathFrame", -1);
            TickPlanner(manifest); Call(manifest, "TickGuardBackup");
            Check(CalledIn(idA) && CalledIn(idB) && Ends() == "",
                "(iii) a motion stall keeps the guard on its post and ends nothing: calledIn=" + CalledIn(idA) + "/" + CalledIn(idB)
                + ", ended=[" + Ends() + "]");
            StepClocks(8f);
            Dispatch(operatorRaider, false);
            Check(Dispatches() == 1 && Ends() == "" && CalledIn(idA) && CalledIn(idB),
                "(iii) three reports 8 s apart and a stall between them are ONE post: dispatch lines=" + Dispatches()
                + ", ended=[" + Ends() + "], calledIn=" + CalledIn(idA) + "/" + CalledIn(idB));
            foreach (var guard in new[] { guardA, guardB })
            {
                Vector3 goal = PostGoal(guard, UpperY);
                Check(Mathf.Abs(goal.y - UpperY) <= 1.25f && Reaches(guard, goal),
                    "(iii) the post's goal is on the reporter's floor with a route to it, goal=" + goal);
                guard.agent.Warp(goal);
            }
            Set(manifest, "_candidatePathFrame", -1); Call(manifest, "TickGuardBackup");
            foreach (var guard in new[] { guardA, guardB })
            {
                ulong id = (ulong)Prop(guard, "NetworkObjectId");
                string phase = responses.Contains(id) ? Get(responses[id], "Phase").ToString() : "ended";
                Check(CalledIn(id) && Mathf.Abs(guard.transform.position.y - UpperY) <= 1.25f
                    && (phase == "LocalSupportArrival" || phase == "CombatOrSearch"),
                    "(iii) the guards reach the reporter's floor and hold the post there, phase=" + phase + ", at=" + guard.transform.position);
            }
            // Between reports the post follows its living reporter; a dead one leaves his last point.
            operatorRaider.transform.position = Upstairs + new Vector3(4, 0, 2);
            Call(manifest, "TickGuardBackup");
            Check((Vector3)Get(manifest, "_backupPoint") == operatorRaider.transform.position,
                "(iii) the post follows its living reporter with no report, point=" + Get(manifest, "_backupPoint"));
            Vector3 lastPoint = operatorRaider.transform.position;
            operatorRaider.isEnemyDead = true; operatorRaider.transform.position = Upstairs + new Vector3(-4, 0, 2);
            Call(manifest, "TickGuardBackup");
            operatorRaider.isEnemyDead = false; operatorRaider.transform.position = Upstairs;
            Check((Vector3)Get(manifest, "_backupPoint") == lastPoint,
                "(iii) a dead reporter leaves the post at his last point, point=" + Get(manifest, "_backupPoint"));
            // Printed per row because (h) below carries a standing failure that stops the group first.
            Debug.Log("PASS (iii) #1271 S3b backup is one post: three reports 8 s apart and a stall between them - one dispatch, "
                + "nothing ended, both guards on the reporter's floor; the post follows its living reporter and keeps a dead one's last point.");

            // (A3) #1271 S3b replay of round 2, t=500.77..654.90 (Player.log 28858..39761): the ten
            // reports and their reporters' floors - the squad's y=-200.9 is this fixture's upper floor,
            // the coil-watch catwalk (y=-207.x) and y=-213.0 its lower one - on two reporters. Each gap
            // is emulated on the stored clocks and the post is ticked at the END of it, its quietest
            // moment, with the guards standing where they were sent. Round 2 ended the response eight
            // times in this window and re-dispatched it on the next report.
            var replay = new (float t, bool upper, int line)[]
            {
                (500.77f, false, 28858), (526.66f, false, 30848), (546.90f, true, 32274), (567.62f, true, 33549),
                (594.86f, true, 35540), (615.05f, true, 36942), (627.38f, false, 37725), (648.52f, true, 39249),
                (651.80f, false, 39485), (654.90f, true, 39761)
            };
            float quiet = (float)assembly.GetType(ns + "BlacksiteResponsePolicy", true).GetField("PostQuietSeconds", Any).GetRawConstantValue();
            responses.Clear(); Call(backupGuards, "Clear"); diagnostics.Clear();
            helper.transform.position = new Vector3(200, FloorY, 194);
            float previous = replay[0].t; bool upperBefore = replay[0].upper; int floorChanges = 0;
            foreach (var report in replay)
            {
                float gap = report.t - previous; previous = report.t;
                if (gap > 0f)
                {
                    StepClocks(gap); Call(manifest, "TickGuardBackup");
                    Check(CalledIn(idA) && CalledIn(idB) && Ends() == "",
                        $"(A3) the post holds through the {gap:0.00} s gap before the report at t={report.t:0.00} (Player.log {report.line}): "
                        + $"calledIn={CalledIn(idA)}/{CalledIn(idB)}, ended=[{Ends()}]");
                }
                if (report.upper != upperBefore) floorChanges++;
                upperBefore = report.upper;
                Dispatch(report.upper ? operatorRaider : helper, false);
                float floorY = report.upper ? UpperY : FloorY;
                foreach (var guard in new[] { guardA, guardB })
                {
                    Vector3 goal = PostGoal(guard, floorY);
                    Check(Mathf.Abs(goal.y - floorY) <= 1.25f,
                        $"(A3) the guard's goal follows its reporter to floorY={floorY} at t={report.t:0.00} (Player.log {report.line}), goal={goal}");
                    guard.agent.Warp(goal); // every gap is long enough to walk it
                }
            }
            int restarts = diagnostics.Count(line => line.StartsWith("[Backup]") && line.Contains("travel restarted"));
            Check(Dispatches() == 1 && restarts == floorChanges && !diagnostics.Any(line => line.Contains("return to rendezvous")),
                $"(A3) round 2's ten reports are ONE post: dispatch lines={Dispatches()}, travel restarts={restarts} for "
                + $"{floorChanges} floor changes, ended=[{Ends()}]");
            // Only the squad releases it: past the quiet window with no report, both guards go home.
            StepClocks(quiet + 1f); Call(manifest, "TickGuardBackup");
            Check(!CalledIn(idA) && !CalledIn(idB)
                && diagnostics.Count(line => line.Contains("response ended: area checked; return to rendezvous")) == 2,
                $"(A3) the post is released once, by the {quiet:0} s quiet window: calledIn={CalledIn(idA)}/{CalledIn(idB)}, ended=[{Ends()}]");
            guardB.agent.Warp(new Vector3(204, FloorY, 190));
            operatorRaider.transform.position = Upstairs;
            Debug.Log("PASS (A3) #1271 S3b round 2 replay (Player.log 28858..39761): ten reports, one dispatch, the goal floor followed "
                + floorChanges + " floor changes, held through every gap up to 27.24 s, released only by the " + quiet.ToString("0") + " s quiet window.");

            // (d) A changing contact retargets without restarting travel; a materially different
            // floor restarts it.
            guardA.agent.Warp(new Vector3(196, FloorY, 190));
            responses.Clear(); Call(backupGuards, "Clear");
            Dispatch(operatorRaider, false);
            Replan(idB); PlanAndOrderFor(manifest, guardB);
            Set(manifest, "_candidatePathFrame", -1); Call(manifest, "TickGuardBackup");
            var phaseBefore = Get(responses[idB], "Phase");
            operatorRaider.transform.position = Upstairs + new Vector3(2, 0, 1);
            Call(manifest, "RequestGuardBackup", operatorRaider, false);
            Check((Vector3)Get(manifest, "_backupPoint") == operatorRaider.transform.position
                && Get(responses[idB], "Phase").ToString() == phaseBefore.ToString(),
                "a contact moving inside the same room retargets the response without restarting travel");
            operatorRaider.transform.position = new Vector3(200, FloorY, 194);
            Call(manifest, "RequestGuardBackup", operatorRaider, false);
            Check(Get(responses[idB], "Phase").ToString() == "Dispatched"
                && Mathf.Abs(((Vector3)Call(manifest, "ReportedFloor")).y - FloorY) < 1f,
                "a contact on a materially different floor restarts travel against the new floor");
            operatorRaider.transform.position = Upstairs;

            // (c) A casualty call is answered at the casualty's own position.
            responses.Clear(); Call(backupGuards, "Clear");
            Vector3 casualty = new Vector3(198, UpperY, 218);
            operatorRaider.transform.position = casualty;
            Dispatch(operatorRaider, true);
            Check((Vector3)Get(manifest, "_backupPoint") == casualty && CalledIn(idA),
                "a casualty call dispatches to the casualty position");
            operatorRaider.transform.position = Upstairs;

            // (e) A single surviving guard answers alone.
            responses.Clear(); Call(backupGuards, "Clear");
            guardB.isEnemyDead = true; Call(director, "Reset");
            foreach (var s in soldiers) Call(director, "RegisterMember", s);
            Dispatch(operatorRaider, false);
            Check(CalledIn(idA) && !CalledIn(idB), "the surviving guard answers alone");
            Replan(idA);
            var soloOrder = PlanAndOrderFor(manifest, guardA);
            Check(Mathf.Abs(((Vector3)Prop(soloOrder, "Destination")).y - UpperY) <= 1.25f,
                "the single responder still gets an upstairs position");
            guardB.isEnemyDead = false;

            // (i) #874 S7.6: the reported floor is a storey the guard cannot WALK to. In the run
            // both rifle guards entered the facility on the entrance storey at y=-182.16 while the
            // call was on the mineshaft's bottom floor at y=-219.3, 37 m below and reachable only
            // by the elevator. The response judged support candidates, floor nodes and the
            // entrance hold against that floor from the storey above, counted four blocked passes
            // and ended with the guard standing still (LogOutput.log L9613, L9890, L9979). The
            // order off that storey must BE the reported floor anchor, so the elevator, the stairs
            // or a world ladder owns the route, exactly as S6.4b does for the squad's own
            // off-storey members.
            // The rule is one pure function shared with S6.4b's squad order, pinned here because
            // the console regressions must not grow a second copy of the threshold.
            var responsePolicy = assembly.GetType(ns + "BlacksiteResponsePolicy", true);
            float offStoreyMetres = (float)responsePolicy.GetField("OffStoreyMetres", Any).GetRawConstantValue();
            var offStorey = responsePolicy.GetMethod("OffStorey", Any);
            bool OffStorey(float actorY, float anchorY) => (bool)offStorey.Invoke(null, new object[] { actorY, anchorY });
            Check(Mathf.Abs(offStoreyMetres - 4f) < 1e-5f,
                "the off-storey threshold is the four metres S6.4b already uses and the native mineshaft task's own "
                + "vertical gate, not a number of its own, read=" + offStoreyMetres);
            Check(!OffStorey(FloorY, FloorY + 1.25f) && !OffStorey(FloorY, FloorY + 3f) && !OffStorey(FloorY, IslandY)
                && OffStorey(FloorY, UpperY) && OffStorey(FloorY, DeepY),
                "the threshold sits above the same-storey tolerance and the material floor change, and both the "
                + "six-metre ramp storey and the thirty-metre shaft are off it");
            var deepMesh = NavMesh.AddNavMeshData(deepData);
            GameObject carRoot = null;
            try
            {
                responses.Clear(); Call(backupGuards, "Clear"); Call(manifest, "ClearDutyJobs");
                ((IDictionary)Get(manifest, "_supportPoints")).Clear();
                diagnostics.Clear();
                Nodes(nodes.Concat(deepNodes).ToArray());
                guardA.agent.Warp(new Vector3(196, FloorY, 190));
                operatorRaider.transform.position = Deep;
                Dispatch(operatorRaider, false);
                Check(CalledIn(idA), "the elevator-only storey still dispatches the guard");
                Vector3 reported = (Vector3)Call(manifest, "ReportedFloor");
                Check(Mathf.Abs(reported.y - DeepY) <= 1.25f,
                    "the reported floor resolves onto the elevator-only storey, floorY=" + reported.y);
                Check(!Reaches(guardA, reported),
                    "the elevator-only storey has no walking route from the entrance floor");
                Set(manifest, "_candidatePathFrame", -1); Call(manifest, "TickGuardBackup");
                object anchorOrder = null; string anchorKind = null;
                // Successive planning passes, driven the way the run's four two-second blocked
                // passes were: the support circle is walked first, then the bounded alternatives.
                for (int pass = 0; pass < 8 && CalledIn(idA) && anchorKind != "FloorAnchor"; pass++)
                {
                    Replan(idA); anchorOrder = PlanAndOrderFor(manifest, guardA);
                    anchorKind = responses.Contains(idA) ? Get(responses[idA], "Kind").ToString() : null;
                }
                Vector3 anchorGoal = anchorOrder != null ? (Vector3)Prop(anchorOrder, "Destination") : Vector3.zero;
                string anchorPhase = responses.Contains(idA) ? Get(responses[idA], "Phase").ToString() : "ended";
                Check(anchorKind == "FloorAnchor" && CalledIn(idA)
                    && Vector3.Distance(anchorGoal, reported) <= AnchorSlack,
                    "a guard on the entrance storey answering a call on a storey reachable only by elevator must be "
                    + "ordered to the reported floor anchor, not ended after 4 bounded alternatives: phase=" + anchorPhase
                    + ", order=" + anchorKind + ", goal=" + anchorGoal + ", floorY=" + reported.y
                    + ", calledIn=" + CalledIn(idA) + ", response ended='reported floor y=" + DeepY.ToString("0.0")
                    + " has no reachable standing point after 4 bounded alternatives (support slot, floor node, entrance hold)'");
                Check(Prop(Prop(anchorOrder, "SquadOrder"), "Kind").ToString() == "SearchLastKnown",
                    "the anchor order is an ordinary SearchLastKnown destination the navigator and the interaction "
                    + "coordinator already resolve, kind=" + Prop(Prop(anchorOrder, "SquadOrder"), "Kind"));
                // The anchor is logged once per goal change, not once per planning pass.
                int logged = LoggedAnchorLines(guardA);
                for (int pass = 0; pass < 3; pass++) { Replan(idA); PlanAndOrderFor(manifest, guardA); }
                Check(LoggedAnchorLines(guardA) == logged && logged == 1,
                    "reason=FloorAnchor is logged once per goal change, lines=" + LoggedAnchorLines(guardA));

                // The order the interaction coordinator receives clears the mineshaft task's own
                // gates, and the car's link (#1293 R4) takes the trip to the reported storey.
                Check(Mathf.Abs(anchorGoal.y - guardA.transform.position.y) >= 4f,
                    "the anchor order clears the native mineshaft task's own four-metre vertical gate, gap="
                    + Mathf.Abs(anchorGoal.y - guardA.transform.position.y));
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
                {
                    var method = AccessTools.Method(typeof(MineshaftElevatorController), lifecycle);
                    if (method != null) Patch(method, nameof(Skip));
                }
                carRoot = new GameObject("BackupElevator"); owned.Add(carRoot);
                carRoot.transform.position = new Vector3(188, FloorY, 196);
                var car = carRoot.AddComponent<FixtureElevator>();
                var boundsHost = new GameObject("BackupElevatorBounds");
                boundsHost.transform.SetParent(carRoot.transform, false);
                var trigger = boundsHost.AddComponent<BoxCollider>();
                trigger.isTrigger = true; trigger.size = new Vector3(2.5f, 2.4f, 2.5f);
                trigger.center = new Vector3(0f, 1.2f, 0f);
                car.elevatorBounds = trigger;
                car.elevatorInsidePoint = Marker(carRoot, "BackupElevatorInside", Vector3.zero);
                car.elevatorTopPoint = Marker(carRoot, "BackupElevatorTop", Vector3.zero);
                car.elevatorBottomPoint = Marker(carRoot, "BackupElevatorBottom", new Vector3(0f, DeepY, 0f));
                car.elevatorBottomPointDoor = Marker(carRoot, "BackupElevatorBottomDoor", new Vector3(3f, DeepY, 0f));
                car.elevatorDoorOpen = true; car.elevatorFinishedMoving = true;
                Physics.SyncTransforms();
                var interaction = assembly.GetType(ns + "BlacksiteElevatorInteraction", true);
                // #1293 R4 (was #874 S6.5b ResolveTargetFloor): the car is one link whose ends are its
                // two landings. The guard stands on the entrance storey - the TOP landing's own storey -
                // and the anchor order's goal is on the elevator-only storey down the shaft, which he
                // cannot walk to, so the coordinator's question (TryCreateNativeMineshaftTask) takes the
                // car from the top landing to the bottom one, the storey the call is on.
                // The guard's coordinator is built (and registers the round) before the car's round
                // stands in, so nothing here resets the round's brokers.
                Call(Prop(guardA, "Navigator"), "EnsureInteractions");
                RoundManager savedRound = RoundManager.Instance;
                MineshaftElevatorController savedCar = savedRound != null ? savedRound.currentMineshaftElevator : null;
                RoundManager round = savedRound;
                var linkHarmony = new Harmony(harmony.Id + ".link");
                try
                {
                    foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
                    {
                        var method = AccessTools.DeclaredMethod(typeof(RoundManager), lifecycle);
                        if (method != null) linkHarmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteBackupChecks), nameof(Skip)));
                    }
                    if (round == null)
                    {
                        var roundHost = new GameObject("BackupRoundManager"); owned.Add(roundHost);
                        round = roundHost.AddComponent<FixtureRoundManager>();
                        AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, round);
                    }
                    round.currentMineshaftElevator = car;
                    object mission = Get(manifest, "_mission");
                    linkMission = mission;
                    linkHarmony.Patch(AccessTools.Method(original.GetType(), "TryGetMission", new[] { mission.GetType().MakeByRefType(), typeof(bool) }),
                        prefix: new HarmonyMethod(typeof(BlacksiteBackupChecks), nameof(LinkMission)));
                    object elevator = Get(Prop(Prop(guardA, "Navigator"), "Interactions"), "_elevatorInteraction");
                    object[] take = { anchorGoal, null };
                    bool taken = (bool)interaction.GetMethod("TryCreateNativeMineshaftTask", Any).Invoke(elevator, take);
                    object link = taken ? Prop(take[1], "Context") : null;
                    bool sourceBottom = link != null && (bool)Get(link, "SourceBottom");
                    bool targetBottom = link != null && (bool)Prop(link, "TargetBottom");
                    Check(link != null && !sourceBottom && targetBottom,
                        "#1293 R4: the car's link takes the guard from the top landing to the bottom one for the anchor "
                        + "order's goal, the storey the call is on, so the coordinator carries him down instead of leaving "
                        + "him upstairs: taken=" + taken + ", link=" + (link == null ? "none" : (sourceBottom ? "bottom" : "top")
                        + "->" + (targetBottom ? "bottom" : "top")));
                }
                finally
                {
                    linkMission = null;
                    if (round != null) round.currentMineshaftElevator = savedCar;
                    if (!ReferenceEquals(RoundManager.Instance, savedRound))
                        AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedRound);
                    linkHarmony.UnpatchSelf();
                }

                // The same guard and the same off-storey gap, but a storey it can WALK to: the
                // S1.4 separately reserved support slot judged against the reported floor still
                // wins, so the anchor never replaces a staircase answer with two guards standing
                // on one point.
                responses.Clear(); Call(backupGuards, "Clear");
                ((IDictionary)Get(manifest, "_supportPoints")).Clear();
                supportUntil.Clear(); blockedSupport.Clear();
                operatorRaider.transform.position = Upstairs;
                Dispatch(operatorRaider, false);
                Replan(idA);
                var stairsOrder = PlanAndOrderFor(manifest, guardA);
                string stairsKind = Get(responses[idA], "Kind").ToString();
                Check(OffStorey(guardA.transform.position.y, UpperY) && stairsKind == "SupportSlot"
                    && Mathf.Abs(((Vector3)Prop(stairsOrder, "Destination")).y - UpperY) <= 1.25f,
                    "an off-storey reported floor the guard can walk to keeps its separately reserved support slot "
                    + "rather than the anchor: kind=" + stairsKind + ", goal=" + Prop(stairsOrder, "Destination"));

                // Re-measurement gate: standing ON that storey, the ordinary search still finds a
                // reachable standing point, so the floor-node fallback needs no change.
                responses.Clear(); Call(backupGuards, "Clear");
                operatorRaider.transform.position = Deep;
                Dispatch(operatorRaider, false);
                guardA.agent.Warp(new Vector3(205, DeepY, 195));
                Set(manifest, "_candidatePathFrame", -1);
                ((IDictionary)Get(manifest, "_supportPoints")).Clear();
                supportUntil.Clear(); blockedSupport.Clear();
                object onFloorOrder = null; string onFloorKind = null;
                for (int pass = 0; pass < 8 && CalledIn(idA)
                    && onFloorKind != "SupportSlot" && onFloorKind != "FloorNode"; pass++)
                {
                    Replan(idA); onFloorOrder = PlanAndOrderFor(manifest, guardA);
                    onFloorKind = responses.Contains(idA) ? Get(responses[idA], "Kind").ToString() : null;
                }
                Vector3 onFloorGoal = onFloorOrder != null ? (Vector3)Prop(onFloorOrder, "Destination") : Vector3.zero;
                Check((onFloorKind == "SupportSlot" || onFloorKind == "FloorNode") && CalledIn(idA)
                    && Mathf.Abs(onFloorGoal.y - DeepY) <= 1.25f && Reaches(guardA, onFloorGoal),
                    "a guard standing on the reported storey still resolves an ordinary standing point there, so the "
                    + "floor-node fallback needs no change: kind=" + onFloorKind + ", goal=" + onFloorGoal);
                Set(manifest, "_candidatePathFrame", -1); Call(manifest, "TickGuardBackup");
                string arrivedPhase = Get(responses[idA], "Phase").ToString();
                Check(arrivedPhase == "LocalSupportArrival" || arrivedPhase == "CombatOrSearch",
                    "reaching the reported storey advances the response past travel, phase=" + arrivedPhase);
            }
            finally
            {
                deepMesh.Remove();
                if (carRoot != null) { owned.Remove(carRoot); UnityEngine.Object.DestroyImmediate(carRoot); }
                guardA.agent.Warp(new Vector3(196, FloorY, 190));
                operatorRaider.transform.position = Upstairs;
            }

            // (b) A reported point on the guard's OWN storey with no reachable standing point on
            // it: bounded alternatives fall back to the entrance-side hold, and with the entrance
            // unreachable too the guard holds at its post instead of looping (#1271 S3b: it no longer
            // ends the response). The island is 2.5 m up, inside the off-storey threshold, so this is
            // the case the alternatives own rather than the case the elevator owns (#874 S7.6).
            UseRamp(false);
            responses.Clear(); Call(backupGuards, "Clear"); Call(manifest, "ClearDutyJobs");
            Nodes(nodes.Concat(islandNodes).ToArray());
            operatorRaider.transform.position = Island;
            Dispatch(operatorRaider, false);
            // Successive planning passes walk the whole candidate circle, exactly as successive
            // frames do under the four-route-per-member budget, before the alternatives are used.
            Check(CalledIn(idA), "the unreachable-island scenario still dispatches the guard");
            object severedOrder = null; string severedKind = null;
            for (int pass = 0; pass < 8 && severedKind != "EntranceHold" && CalledIn(idA); pass++)
            {
                Replan(idA); severedOrder = PlanAndOrderFor(manifest, guardA);
                severedKind = responses.Contains(idA) ? Get(responses[idA], "Kind").ToString() : null;
            }
            Vector3 severedGoal = severedOrder != null ? (Vector3)Prop(severedOrder, "Destination") : Vector3.zero;
            Check(severedKind == "EntranceHold" && CalledIn(idA) && Reaches(guardA, severedGoal) && Mathf.Abs(severedGoal.y - FloorY) < 1.25f,
                "an unreachable reported floor on the guard's own storey falls back to a reachable entrance-side hold, "
                + "which the floor-node loop must not starve of the last route query in the per-member frame budget: "
                + "kind=" + severedKind + ", goal=" + severedGoal + ", calledIn=" + CalledIn(idA));
            // #1271 S3b: backup is a post, so a pathologically unavailable destination no longer ends
            // it: the guard holds its previous goal, or where it stands, and keeps re-planning.
            Set(director, "_insideMainEntrance", new Vector3(400, 0, 400));
            diagnostics.Clear();
            object heldOrder = null;
            for (int pass = 0; pass < 10; pass++)
            { Replan(idA); heldOrder = PlanAndOrderFor(manifest, guardA); }
            Vector3 heldGoal = (Vector3)Prop(heldOrder, "Destination");
            Check(CalledIn(idA) && Ends() == ""
                && (Vector3.Distance(heldGoal, severedGoal) < .1f || Vector3.Distance(heldGoal, guardA.transform.position) < .1f),
                "a pathologically unavailable destination keeps the post and holds instead of ending it: goal=" + heldGoal
                + ", calledIn=" + CalledIn(idA) + ", ended=[" + Ends() + "]");
            Set(director, "_insideMainEntrance", Entrance);
            UseRamp(true);

            // (h) Once an operator owns the objective, an idle helper makes a purposeful choice,
            // holds a covering position instead of hopping, and never renews its duty budget.
            responses.Clear(); Call(backupGuards, "Clear"); Call(manifest, "ClearDutyJobs"); Nodes(nodes.ToArray());
            ((IDictionary)Get(manifest, "_supportPoints")).Clear();
            operatorRaider.transform.position = new Vector3(200, FloorY, 192);
            operatorRaider.agent.Warp(operatorRaider.transform.position);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", Record(900, "Payload", "Reserved", 203UL, new Vector3(200, FloorY, 200)));
            Vector3 lane = new Vector3(200, FloorY, 200);
            ulong opId = (ulong)Prop(operatorRaider, "NetworkObjectId"), helperId = (ulong)Prop(helper, "NetworkObjectId");
            var opDuty = Activator.CreateInstance(dutyType, true);
            Set(opDuty, "TaskGoal", lane); Set(opDuty, "HasTaskGoal", true);
            duties[opId] = opDuty;
            helper.transform.position = new Vector3(200, FloorY, 196); helper.agent.Warp(helper.transform.position);
            Replan(helperId);
            PlanAndOrderFor(manifest, helper);
            var helperDuty = duties[helperId];
            Set(helperDuty, "ObservedPosition", helper.transform.position);
            Set(helperDuty, "IdleSince", Time.time - 5f); Set(helperDuty, "NextPlan", Time.time + 30f);
            Set(manifest, "_candidatePathFrame", -1);
            var laneOrder = PlanAndOrderFor(manifest, helper);
            Vector3 cleared = (Vector3)Prop(laneOrder, "Destination");
            Check(Get(helperDuty, "IdleGoal").ToString() == "Lane",
                "a helper standing on the operator's approach lane clears it, choice=" + Get(helperDuty, "IdleGoal"));
            Vector3 laneVector = Vector3.ProjectOnPlane(lane - operatorRaider.transform.position, Vector3.up);
            float offset = Vector3.Distance(Vector3.ProjectOnPlane(cleared - operatorRaider.transform.position, Vector3.up),
                laneVector * Mathf.Clamp01(Vector3.Dot(Vector3.ProjectOnPlane(cleared - operatorRaider.transform.position, Vector3.up), laneVector) / laneVector.sqrMagnitude));
            Check(offset >= 1.5f && Reaches(helper, cleared), "the cleared position is off the lane and reachable, offset=" + offset);
            // Standing on that covering position the helper may hold once; #1305 J3 R32 (R2): with no
            // order between ticks it never observes the same place twice in a row.
            helper.transform.position = cleared; helper.agent.Warp(cleared);
            Vector3 held = cleared;
            string previousChoice = null;
            for (int tick = 0; tick < 3; tick++)
            {
                Set(helperDuty, "ObservedPosition", helper.transform.position);
                Set(helperDuty, "IdleSince", Time.time - 5f); Set(helperDuty, "NextPlan", Time.time + 30f);
                Set(manifest, "_candidatePathFrame", -1);
                var repeat = PlanAndOrderFor(manifest, helper);
                string idleChoice = Get(helperDuty, "IdleGoal").ToString();
                Check(!(idleChoice == "Observe" && previousChoice == "Observe"),
                    "#1305 J3 (b): a helper holding a covering position never observes the same place twice in a row without an order, tick="
                    + tick + ", choice=" + idleChoice);
                previousChoice = idleChoice;
                Check((Vector3)Prop(repeat, "Destination") == held, "repeated idle ticks do not alternate goals around the actor");
            }
            // #1305 J3 (b): clearing the operator's lane is never a hold. Spent in this room (the
            // fixture's one stand-in room, where he held at the covering point), the helper put back
            // ON the lane still takes the Lane step to that same covering point.
            var placeTile = AccessTools.Method(planner.GetType(), "IdlePlaceTile");
            harmony.Patch(placeTile, prefix: new HarmonyMethod(typeof(BlacksiteBackupChecks), nameof(OneRoom)));
            try
            {
                Set(helperDuty, "IdleHeld", true); Set(helperDuty, "IdleHeldTile", 0); Set(helperDuty, "IdleHeldAt", held);
                helper.transform.position = new Vector3(200, FloorY, 196); helper.agent.Warp(helper.transform.position);
                Set(helperDuty, "ObservedPosition", helper.transform.position);
                Set(helperDuty, "IdleSince", Time.time - 5f); Set(helperDuty, "NextPlan", Time.time + 30f);
                Set(manifest, "_candidatePathFrame", -1);
                var relane = PlanAndOrderFor(manifest, helper);
                Check(Get(helperDuty, "IdleGoal").ToString() == "Lane",
                    "#1305 J3 (b): a helper on the operator's lane at a place it already held still steps off the lane, choice="
                    + Get(helperDuty, "IdleGoal") + ", spent=" + Get(helperDuty, "IdleHeld") + ", goal=" + Prop(relane, "Destination"));
                Check((bool)Get(helperDuty, "IdleHeld"),
                    "#1305 J3 (b): the lane review issued no order, so the place it held stays spent");
            }
            finally
            {
                harmony.Unpatch(placeTile, HarmonyPatchType.Prefix, harmony.Id);
                helper.transform.position = held; helper.agent.Warp(held);
            }
            // The duty budget is measured against the duty goal, never the idle reposition, so a
            // member standing on a nearer idle point is still Travelling toward its real goal.
            Set(helperDuty, "TaskGoal", new Vector3(196, UpperY, 214)); Set(helperDuty, "HasTaskGoal", true);
            var helperBudget = Get(helperDuty, "Budget");
            Set(manifest, "_candidatePathFrame", -1);
            TickPlanner(manifest);
            Check(Prop(helperBudget, "Phase").ToString() == "Travel",
                "an idle reposition never becomes the progress yardstick, phase=" + Prop(helperBudget, "Phase"));
            // A helper stuck on the operator's lane with no reachable alternative reports the
            // blockage after a bounded number of tries instead of hopping around the actor.
            mesh.Remove(); connected = false;
            Nodes(Array.Empty<GameObject>());
            Set(helperDuty, "IdleBlocked", 0);
            helper.transform.position = new Vector3(200, FloorY, 196);
            Vector3 stuck = helper.transform.position;
            for (int tick = 0; tick < 3; tick++)
            {
                Set(helperDuty, "ObservedPosition", helper.transform.position);
                Set(helperDuty, "IdleSince", Time.time - 5f); Set(helperDuty, "NextPlan", Time.time + 30f);
                Set(helperDuty, "IdleCovering", false);
                Set(manifest, "_candidatePathFrame", -1);
                var blockedOrder = PlanAndOrderFor(manifest, helper);
                Check((Vector3)Prop(blockedOrder, "Destination") == held || Vector3.Distance((Vector3)Prop(blockedOrder, "Destination"), stuck) < .1f,
                    "a blocked helper holds rather than hopping, tick=" + tick);
            }
            Check(Get(helperDuty, "Blocked").ToString() == "NoReachableCandidate",
                "a bounded number of blocked idle choices reports blockage, blocked=" + Get(helperDuty, "Blocked"));
            // #1018 S4 / #872 D8 (design note C.5, F.3.3): the hold is asserted AS A HOLD, not as a
            // coordinate. Before S4 a refusal and a support slot the member happened to be standing
            // on were the same destination and nothing downstream could tell them apart, which is
            // how remaining=Infinity reached BlacksiteRaidJob's closure epsilon and produced the
            // 2026-09-12 run's 25 s Reassign cycle. The invariant is now checkable: a destination
            // that IS the member's own point is a Hold or a Post and never a travel leg.
            var tryGetAssignment = AccessTools.Method(planner.GetType(), "TryGetAssignment");
            object[] assignmentProbe = { Prop(helper, "NetworkObjectId"), null };
            Check((bool)tryGetAssignment.Invoke(planner, assignmentProbe),
                "a planned member has exactly one assignment, on the planner");
            string blockedGoalKind = Get(assignmentProbe[1], "GoalKind").ToString();
            Vector3 blockedGoal = (Vector3)Get(assignmentProbe[1], "Destination");
            Check(Vector3.Distance(blockedGoal, helper.transform.position) > 1.45f
                  || blockedGoalKind == "Hold" || blockedGoalKind == "Post",
                "a destination that is the member's own point says so in its own field, goalKind=" + blockedGoalKind);
            mesh = NavMesh.AddNavMeshData(connectedData); connected = true;

            // (j) #874 S9.5: the reported floor anchor is pinned to ON-MESH evidence. In run 2 the
            // reporter (member 1) was taking melee on a stair at y=-178.8 while its floor was
            // y=-182.1; Backup.cs:92 cleared _hasBackupFloor on EVERY report, so the anchor tracked
            // -182.1 -> -181.3 -> -179.8, and at -179.8 NavMesh.SamplePosition found nothing and the
            // else branch adopted the RAW airborne height. Both rifle guards were then judged
            // against a storey that does not exist and ended 12 s after dispatch with "reported
            // floor y=-179.8 has no reachable standing point after 4 bounded alternatives"
            // (run2-adamance.log t=640.13..652.37), while the fight was on the top floor 6-20 m from
            // the entrance and their travel goal was already correct.
            responses.Clear(); Call(backupGuards, "Clear"); Call(manifest, "ClearDutyJobs");
            Call(nativeRecords, "Clear"); Nodes(nodes.ToArray());
            ((IDictionary)Get(manifest, "_supportPoints")).Clear();
            supportUntil.Clear(); blockedSupport.Clear();
            // A physical-only ledge: real collider, no baked NavMesh anywhere within the response's
            // own three-metre sample radius. This is the run's shape - the stair the reporter stood
            // on carries a collider and no navmesh - without any map coordinate in the fixture.
            GameObject ledge = new GameObject("S95PhysicalLedge"); owned.Add(ledge);
            ledge.transform.position = new Vector3(LedgeX, LedgeY - .1f, 196);
            var ledgeBox = ledge.AddComponent<BoxCollider>();
            ledgeBox.size = new Vector3(6, .2f, 6);
            GameObject step = new GameObject("S95LowStep"); owned.Add(step);
            step.transform.position = new Vector3(201.5f, StepY - .1f, 194);
            var stepBox = step.AddComponent<BoxCollider>();
            stepBox.size = new Vector3(1.2f, .2f, 1.2f);
            Physics.SyncTransforms();
            void ClearLastGood(EnemyAI s)
            { Set(Prop(s, "Navigator"), "_hasLastGoodNavPosition", false); }
            void SetLastGood(EnemyAI s, Vector3 point)
            { Set(Prop(s, "Navigator"), "_lastGoodNavPosition", point); Set(Prop(s, "Navigator"), "_hasLastGoodNavPosition", true); }
            foreach (var s in soldiers) ClearLastGood(s);
            string FloorSource()
            { var field = AccessTools.Field(manifest.GetType(), "_backupFloorSource"); return field == null ? "raw" : (field.GetValue(manifest) ?? "raw").ToString(); }

            // (j1) A reporter one and a half body heights off its own floor, over ground the
            // NavMesh does not carry, must still anchor on that floor.
            diagnostics.Clear();
            operatorRaider.transform.position = new Vector3(LedgeX, LedgeY + AirborneRaise, 196);
            Dispatch(operatorRaider, false);
            Vector3 airborne = (Vector3)Call(manifest, "ReportedFloor");
            Check(Mathf.Abs(airborne.y - LedgeY) <= 1e-3f,
                "a report from a reporter " + AirborneRaise.ToString("0.00") + " m above its floor must anchor on the floor: floorY="
                + airborne.y.ToString("0.00") + ", expected=" + LedgeY.ToString("0.00") + ", floorSource=" + FloorSource());
            Check(FloorSource() == "supportingGround",
                "the anchor names the evidence it used, floorSource=" + FloorSource());
            Check(diagnostics.Any(line => line.StartsWith("[Backup] dispatch") && line.Contains("floorSource=supportingGround")),
                "the dispatch line carries floorSource=");

            // (j2) Three reports on ONE storey move the contact without re-deriving the anchor.
            // Each step is smaller than the three-metre material floor change, exactly as the run's
            // -182.1 -> -181.3 -> -179.8 was, so none of them is different travel.
            responses.Clear(); Call(backupGuards, "Clear");
            diagnostics.Clear();
            operatorRaider.transform.position = new Vector3(200, FloorY, 196);
            Dispatch(operatorRaider, false);
            Vector3 firstAnchor = (Vector3)Call(manifest, "ReportedFloor");
            Check(Mathf.Abs(firstAnchor.y - FloorY) <= AnchorSlack && FloorSource() == "sample",
                "the first report anchors on the baked floor, floorY=" + firstAnchor.y.ToString("0.00") + ", floorSource=" + FloorSource());
            foreach (float raise in new[] { OffFloorRaiseA, OffFloorRaiseB })
            {
                operatorRaider.transform.position = new Vector3(200, FloorY + raise, 196);
                Call(manifest, "RequestGuardBackup", operatorRaider, false);
                Vector3 kept = (Vector3)Call(manifest, "ReportedFloor");
                Check(Mathf.Abs(kept.y - firstAnchor.y) <= 1e-3f,
                    "three reports on one storey must not re-derive the backup anchor: floorY=" + kept.y.ToString("0.00")
                    + " after a report " + raise.ToString("0.00") + " m off the floor, expected=" + firstAnchor.y.ToString("0.00")
                    + ", floorSource=" + FloorSource());
            }
            Check(!diagnostics.Any(line => line.StartsWith("[Backup]") && line.Contains("travel restarted")),
                "a same-storey report never restarts travel");

            // (j3) The reporter publishes the navigator's last good NavMesh position. A soldier
            // taking melee on a railing is precisely when its transform is least trustworthy.
            responses.Clear(); Call(backupGuards, "Clear");
            diagnostics.Clear();
            Vector3 lastGood = new Vector3(200, FloorY, 194);
            SetLastGood(operatorRaider, lastGood);
            operatorRaider.transform.position = new Vector3(201.5f, StepY, 194);
            Dispatch(operatorRaider, false);
            Vector3 published = (Vector3)Get(manifest, "_backupPoint");
            Check(Vector3.Distance(published, lastGood) <= 1e-3f,
                "a reporter with a last good navmesh position within one body height publishes it instead of its transform: observed="
                + published.ToString("0.00") + ", expected=" + lastGood.ToString("0.00") + ", floorSource=" + FloorSource());
            Check(FloorSource() == "lastGoodNav",
                "a report taken from the navigator's last good position names that evidence, floorSource=" + FloorSource());
            // A last-good position further away than the sample radius is a DIFFERENT place, not a
            // better sample of this one, so the transform still owns the report.
            responses.Clear(); Call(backupGuards, "Clear");
            SetLastGood(operatorRaider, new Vector3(190, FloorY, 194));
            operatorRaider.transform.position = new Vector3(201.5f, StepY, 194);
            Dispatch(operatorRaider, false);
            Check(Vector3.Distance((Vector3)Get(manifest, "_backupPoint"), operatorRaider.transform.position) <= 1e-3f,
                "a stale last-good position further than the sample radius does not move the report, observed="
                + Get(manifest, "_backupPoint"));
            foreach (var s in soldiers) ClearLastGood(s);
            owned.Remove(ledge); owned.Remove(step);
            UnityEngine.Object.DestroyImmediate(ledge); UnityEngine.Object.DestroyImmediate(step);
            Physics.SyncTransforms();
            responses.Clear(); Call(backupGuards, "Clear"); Call(manifest, "ClearDutyJobs");
            operatorRaider.transform.position = Upstairs;

            Debug.Log("PASS built backup response on a two-storey floor: reported-floor support with a stairs route, per-guard phases and deadlines, retarget rules, casualty and lone responder, bounded alternatives that hold at the post, assignment exclusivity, and purposeful non-hopping idle choices; and (#1271 S3b) backup is one post - reports 8 s apart and a stall neither end nor re-dispatch it, it follows its reporter, and round 2's ten-report series (Player.log 28858..39761) holds one post until the quiet window releases it; and (#874 S7.6) a reported floor reachable only by elevator is ordered as the floor anchor, logged once, whose goal resolves the mineshaft trip to that storey, while an off-storey floor the guard can walk to keeps its separated support slot, a guard standing on the reported storey still finds an ordinary standing point, and the floor-node loop leaves the entrance hold its route query; and (#874 S9.5) the floor anchor is pinned to on-mesh evidence - an airborne report falls back to the supporting ground under it, three reports on one storey keep the anchor they already resolved, and a reporter within one body height of its navigator's last good navmesh position publishes that position instead of its transform.");

            // #1283 S6: the five rows below share one witness record (object 950), the reader of its last approach
            // verdict, the member-index setter, the one search node and the planning-cause reader. The operator
            // rows run first, so a resolver rule they pin fails on its own row rather than on SavedStandClearsRefusal.
            const ulong s6Witness = 950;
            var s6Refusals = (IDictionary)Get(manifest, "_lastApproachRefusal");
            string S6Refusal() => s6Refusals.Contains(s6Witness) ? (string)s6Refusals[s6Witness] : "absent";
            // The fixture's soldiers all spawn as member 0; the storey-local election reads their own indices.
            void S6MemberIndex(EnemyAI s, int index)
            { var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value"); Set(state, "MemberIndex", index); Set(spawn, "m_InternalValue", state); }
            var s6Nodes = new List<GameObject>(); MakeNodes(s6Nodes, new Vector3(188, FloorY, 186));
            string S6Blocked(ulong id) => planningBlocked.Contains(id) ? planningBlocked[id].ToString() : "none";
            // #1293 R1: a witness's stand is resolved from his Live row, which the director's pass publishes
            // from his own transform; with no row TryPickupApproach has nobody to stand beside. The record
            // here has no body, so each row seeds the Live row where the record says he stands.
            var s6World = Prop(director, "World");
            object s6WitnessClass = Enum.Parse(assembly.GetType(ns + "BlacksiteWorldClass", true), "Witness");
            void S6Live(Vector3 at) => Call(s6World, "Live", s6Witness, null, s6WitnessClass, at, false, Time.time);

            // #1283 S6 OperatorRefusedFromAfarTakesSquadOrder: an operator whose stand is refused from afar has no
            // point to walk to, so it takes the squad's order (its own storey's search) instead of the pickup leg's
            // hold at its feet, and the refusal is charged to nobody. The witness it reserved stands on the ledge,
            // where the navmesh carries nothing, so TryStand refuses him from any distance. Measured 5 m off, the
            // refusal is about the spot: the operator keeps the hold, its NoReachableCandidate and the probe close.
            // Before the diversion the operator held at its own feet, 36 m from the witness, for the whole claim.
            foreach (var s in soldiers) S6MemberIndex(s, (int)Get(s, "_index"));
            // The squad stands where the escort rows below stand it, all within 14 m of the operator, so the
            // operator's search is a search and not the lead's regroup hold.
            helper.agent.Warp(new Vector3(188, FloorY, 186));
            guardA.agent.Warp(new Vector3(196, FloorY, 190)); guardB.agent.Warp(new Vector3(204, FloorY, 190));
            var s6Probes = (IDictionary)Get(manifest, "_pickupProbeFailures");
            int S6Probes() => s6Probes.Contains(s6Witness) ? (int)s6Probes[s6Witness] : 0;
            Vector3 s6Ledge = new Vector3(LedgeX, LedgeY, 196);
            // One fresh plan of the operator (member 0, its own storey lead) with the witness at s6At. The retry
            // gate is open, so the resolver measures again; its last verdict is kept. Answers the assignment.
            object S6PlanOperator(string s6Row, Vector3 s6At)
            {
                Call(manifest, "ClearDutyJobs"); Nodes(s6Nodes.ToArray());
                Call(nativeRecords, "Clear");
                Call(nativeRecords, "Add", Record(s6Witness, "Witness", "Reserved", opId, s6At));
                ((IDictionary)Get(manifest, "_approachRetry")).Remove(s6Witness);
                S6Live(s6At);
                PlanAndOrderFor(manifest, operatorRaider);
                object[] s6Read = { opId, null };
                Check((bool)tryGetAssignment.Invoke(planner, s6Read), s6Row + ": the operator is planned");
                return s6Read[1];
            }
            string S6Order(object s6Assignment) => "order=" + Get(s6Assignment, "OrderKind") + ", goal=" + Get(s6Assignment, "Destination")
                + ", goalKind=" + Get(s6Assignment, "GoalKind");
            Call(manifest, "ClearAttemptState", s6Witness);
            operatorRaider.agent.Warp(new Vector3(194, FloorY, 192));
            Vector3 s6OpFeet = operatorRaider.transform.position;
            var s6FarPlan = S6PlanOperator("#1283 S6 OperatorRefusedFromAfarTakesSquadOrder", s6Ledge);
            Check(S6Refusal() != "none" && S6Refusal() != "absent",
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: the plan measures the stand from 36 m and refuses it, refusal=" + S6Refusal());
            Check(Get(s6FarPlan, "OrderKind").ToString() != "RecoverDrive",
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: refused from afar, the operator takes the squad's order, not the pickup leg, "
                + S6Order(s6FarPlan));
            Check(Get(s6FarPlan, "GoalKind").ToString() != "Hold" || Vector3.Distance((Vector3)Get(s6FarPlan, "Destination"), s6OpFeet) > 1.45f,
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: refused from afar, the operator does not hold at its own feet, " + S6Order(s6FarPlan));
            Check(S6Blocked(opId) != "NoReachableCandidate",
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: PickupApproach's own-feet cause goes with its answer, blocked=" + S6Blocked(opId));
            Check(S6Probes() == 0,
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: a refusal measured from afar charges no probe, probes=" + S6Probes());
            operatorRaider.transform.position = s6Ledge + new Vector3(-5f, 0f, 0f);
            Vector3 s6LocalFeet = operatorRaider.transform.position;
            var s6NearPlan = S6PlanOperator("#1283 S6 OperatorRefusedFromAfarTakesSquadOrder", s6Ledge);
            Check(Get(s6NearPlan, "OrderKind").ToString() == "RecoverDrive" && Get(s6NearPlan, "GoalKind").ToString() == "Hold"
                && Vector3.Distance((Vector3)Get(s6NearPlan, "Destination"), s6LocalFeet) <= 1.45f,
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: refused 5 m off, the operator keeps the pickup leg's hold at its feet, "
                + S6Order(s6NearPlan));
            Check(S6Blocked(opId) == "NoReachableCandidate" || Get(s6NearPlan, "Blocked").ToString() == "NoReachableCandidate",
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: the local hold carries NoReachableCandidate, blocked=" + S6Blocked(opId)
                + ", assignment blocked=" + Get(s6NearPlan, "Blocked"));
            Check(S6Probes() >= 1,
                "#1283 S6 OperatorRefusedFromAfarTakesSquadOrder: the local refusal is charged a probe, probes=" + S6Probes());
            operatorRaider.agent.Warp(new Vector3(194, FloorY, 192));
            Debug.Log("PASS #1283 S6 OperatorRefusedFromAfarTakesSquadOrder: a witness stand refused from 36 m sends its operator to "
                + "the squad's search with no NoReachableCandidate and no probe charged; refused from 5 m the operator keeps the "
                + "pickup leg's hold at its feet, NoReachableCandidate and a charged probe.");

            // #1283 S6 (A2) PublishedStandOperatorApproaches: the next measurement that publishes a stand brings the
            // operator back to its approach. Refused from afar (the ledge) it searches; the witness then steps onto
            // the entrance floor, 14 m from it, TryStand publishes, PublishApproach resets the refusal to none, and
            // the plan is the pickup leg to the published stand with its custody profile, while an escort in its
            // world supports it again. Without that reset the stale refusal, still read from afar, kept it searching.
            Call(manifest, "ClearAttemptState", s6Witness);
            var s6Searching = S6PlanOperator("#1283 S6 (A2) PublishedStandOperatorApproaches", s6Ledge);
            Check(Get(s6Searching, "OrderKind").ToString() != "RecoverDrive" && S6Refusal() != "none" && S6Refusal() != "absent",
                "#1283 S6 (A2) PublishedStandOperatorApproaches: refused from afar, the operator takes the squad's order, refusal="
                + S6Refusal() + ", " + S6Order(s6Searching));
            var s6Approach = S6PlanOperator("#1283 S6 (A2) PublishedStandOperatorApproaches", new Vector3(208, FloorY, 194));
            Check(S6Refusal() == "none",
                "#1283 S6 (A2) PublishedStandOperatorApproaches: the stand published on the entrance floor resets the refusal, refusal="
                + S6Refusal() + ", " + S6Order(s6Approach));
            var s6Stands = (IDictionary)Get(manifest, "_pickupApproaches");
            bool s6Published = s6Stands.Contains(s6Witness);
            Vector3 s6Stand = s6Published ? (Vector3)s6Stands[s6Witness] : Vector3.zero;
            string s6ApproachKind = Get(s6Approach, "GoalKind").ToString();
            Check(s6Published && Get(s6Approach, "OrderKind").ToString() == "RecoverDrive"
                && Vector3.Distance((Vector3)Get(s6Approach, "Destination"), s6Stand) <= 1f
                && (bool)Prop(Get(s6Approach, "Approach"), "HasValue")
                && (s6ApproachKind == "Interact" || s6ApproachKind == "Travel"),
                "#1283 S6 (A2) PublishedStandOperatorApproaches: the operator walks the published stand " + (s6Published ? s6Stand.ToString() : "absent")
                + " under its approach profile, " + S6Order(s6Approach) + ", approach=" + Prop(Get(s6Approach, "Approach"), "HasValue"));
            object[] s6FocusArgs = { helper, null, null, null };
            object s6EscortFocus = AccessTools.Method(manifest.GetType(), "ResolveSquadFocus").Invoke(manifest, s6FocusArgs);
            Check(Prop(s6EscortFocus, "Kind").ToString() == "Carrier",
                "#1283 S6 (A2) PublishedStandOperatorApproaches: an escort in the operator's world supports it again, focus="
                + Prop(s6EscortFocus, "Kind"));
            Debug.Log("PASS #1283 S6 (A2) PublishedStandOperatorApproaches: refused from afar the operator searches; once the witness "
                + "steps onto the entrance floor 14 m off, the published stand resets the refusal to none, the operator's order is the "
                + "pickup leg to that stand under its custody profile, and an escort in its world resolves Carrier focus.");
            // The rows below start from the state they had before these two ran: no plan, no record, no verdict.
            Call(manifest, "ClearDutyJobs"); Call(nativeRecords, "Clear"); Call(manifest, "ClearAttemptState", s6Witness);
            Call(s6World, "Forget", s6Witness);
            foreach (var s in soldiers) S6MemberIndex(s, 0);
            operatorRaider.transform.position = Upstairs;

            // #1283 S6 SavedStandClearsRefusal: a saved stand the resolver still serves is its answer. The
            // operator, 25 m off on the entrance floor, has the witness's upstairs stand published; the
            // witness steps 1 m while the ramp is severed and the stand is refused from afar; he steps back
            // inside the 0.35 m cache and SavedApproach serves the saved stand. Before the fix the refusal
            // survived that hit, and StandRefusedFromAfar kept the squad searching beside a served stand.
            var s6Pickup = AccessTools.Method(manifest.GetType(), "TryPickupApproach");
            var s6FromAfar = AccessTools.Method(manifest.GetType(), "StandRefusedFromAfar");
            bool S6Stand(Vector3 witness, out Vector3 point)
            {
                var args = new object[] { Record(s6Witness, "Witness", "Reserved", opId, witness), operatorRaider, Vector3.zero };
                S6Live(witness);
                bool stood = (bool)s6Pickup.Invoke(manifest, args);
                point = (Vector3)args[2]; return stood;
            }
            bool S6RefusedFromAfar(Vector3 witness) => (bool)s6FromAfar.Invoke(manifest,
                new object[] { Record(s6Witness, "Witness", "Reserved", opId, witness), operatorRaider });
            Call(manifest, "ClearAttemptState", s6Witness);
            operatorRaider.agent.Warp(new Vector3(194, FloorY, 192)); Physics.SyncTransforms();
            Vector3 s6Moved = Upstairs + new Vector3(1f, 0f, 0f), s6Back = Upstairs + new Vector3(.1f, 0f, 0f);
            Check(S6Stand(Upstairs, out Vector3 s6Saved) && S6Refusal() == "none",
                "#1283 S6 SavedStandClearsRefusal: over the ramp the witness's stand publishes, refusal=" + S6Refusal());
            UseRamp(false); ((IDictionary)Get(manifest, "_approachRetry")).Remove(s6Witness);
            Check(!S6Stand(s6Moved, out _) && S6Refusal() != "none" && S6RefusedFromAfar(s6Moved),
                "#1283 S6 SavedStandClearsRefusal: 1 m on, with the ramp severed, the stand is refused from afar, refusal=" + S6Refusal());
            bool s6Served = S6Stand(s6Back, out Vector3 s6Point);
            Check(s6Served && s6Point == s6Saved,
                "#1283 S6 SavedStandClearsRefusal: back within 0.35 m, SavedApproach serves the saved stand, served=" + s6Served + ", point=" + s6Point);
            Check(S6Refusal() == "none" && !S6RefusedFromAfar(s6Back),
                "#1283 S6 SavedStandClearsRefusal: the served saved stand must clear the earlier refusal, refusal=" + S6Refusal());
            UseRamp(true); Call(manifest, "ClearAttemptState", s6Witness);
            Debug.Log("PASS #1283 S6 SavedStandClearsRefusal: a witness stand refused from 25 m while the ramp is severed, then served "
                + "again by SavedApproach within 0.35 m, reads refusal=none and is not refused from afar.");

            // #1283 S6 EscortFallThroughLeavesHolder: an escort with a Carrier focus and no ring slot takes the
            // squad route under its own storey lead, never the holder's. The holder (member 1) has no route,
            // so it leads nobody, and stands on the only search node; the witness it reserved stands where
            // the navmesh carries nothing, so every ring candidate fails its sample and the escort's route
            // queries are left for the search. Before the fix SearchGoal(holder) wrote the HOLDER's
            // NoReachableCandidate (which ends every Carrier follow on it, AnchorRouted), and the refused
            // ring's cause rode on the search leg the escort fell through to.
            foreach (var s in soldiers) S6MemberIndex(s, (int)Get(s, "_index"));
            Call(manifest, "ClearDutyJobs"); Call(nativeRecords, "Clear"); Call(manifest, "ClearAttemptState", s6Witness);
            Nodes(s6Nodes.ToArray());
            helper.agent.Warp(new Vector3(188, FloorY, 186)); operatorRaider.agent.Warp(new Vector3(194, FloorY, 192));
            guardA.agent.Warp(new Vector3(196, FloorY, 190)); guardB.agent.Warp(new Vector3(204, FloorY, 190));
            S6Live(new Vector3(LedgeX, LedgeY, 196));
            Call(nativeRecords, "Add", Record(s6Witness, "Witness", "Reserved", helperId, new Vector3(LedgeX, LedgeY, 196)));
            Vector3 s6Feet = operatorRaider.transform.position;
            Set(manifest, "_candidatePathFrame", -1);
            PlanAndOrderFor(manifest, operatorRaider);
            object[] s6Probe = { opId, null };
            Check((bool)tryGetAssignment.Invoke(planner, s6Probe), "#1283 S6 EscortFallThroughLeavesHolder: the escort is planned");
            Vector3 s6Goal = (Vector3)Get(s6Probe[1], "Destination");
            string s6Kind = Get(s6Probe[1], "GoalKind").ToString();
            Check(!planningBlocked.Contains(helperId),
                "#1283 S6 EscortFallThroughLeavesHolder: the escort's plan must leave the holder's cause alone, holder blocked=" + S6Blocked(helperId));
            Check(Vector3.Distance(s6Goal, s6Feet) > 1.45f || s6Kind != "Hold",
                "#1283 S6 EscortFallThroughLeavesHolder: the escort walks the squad route, not its own feet, goal=" + s6Goal + ", goalKind=" + s6Kind);
            Check(S6Blocked(opId) != "NoReachableCandidate",
                "#1283 S6 EscortFallThroughLeavesHolder: the escort's route order carries no ring refusal, blocked=" + S6Blocked(opId));
            // Re-planned while its search leg is live: SearchGoal hands the leg back without touching the
            // cause, so only the fall-through clears the ring's replayed NoReachableCandidate.
            duties.Remove(opId); Set(manifest, "_candidatePathFrame", -1);
            PlanAndOrderFor(manifest, operatorRaider);
            Check(S6Blocked(opId) != "NoReachableCandidate" && !planningBlocked.Contains(helperId),
                "#1283 S6 EscortFallThroughLeavesHolder: re-planned on a live search leg, the escort still carries no ring refusal, blocked="
                + S6Blocked(opId) + ", holder blocked=" + S6Blocked(helperId));
            Debug.Log("PASS #1283 S6 EscortFallThroughLeavesHolder: an escort whose ring around an off-mesh witness has no slot falls "
                + "through to its own storey's search, leaves the route-less holder's cause alone and carries no ring refusal, "
                + "also on a live search leg.");

            // #1283 S6 EscortFallThroughSkipsHolderLead: the same fall-through with the holder as member 0 and
            // the escort as member 1, so the holder is the lowest index on the escort's storey. A Carrier focus
            // never elects its holder as the storey lead: before the fix LocalLead did, and SearchGoal(holder),
            // whose only node lies under the holder's feet, wrote the holder's NoReachableCandidate.
            S6MemberIndex(helper, 0); S6MemberIndex(operatorRaider, 1);
            Call(manifest, "ClearDutyJobs"); Call(nativeRecords, "Clear"); Call(manifest, "ClearAttemptState", s6Witness);
            Nodes(s6Nodes.ToArray());
            Call(nativeRecords, "Add", Record(s6Witness, "Witness", "Reserved", helperId, new Vector3(LedgeX, LedgeY, 196)));
            S6Live(new Vector3(LedgeX, LedgeY, 196));
            s6Feet = operatorRaider.transform.position;
            PlanAndOrderFor(manifest, operatorRaider);
            object[] s6LeadProbe = { opId, null };
            Check((bool)tryGetAssignment.Invoke(planner, s6LeadProbe), "#1283 S6 EscortFallThroughSkipsHolderLead: the escort is planned");
            Vector3 s6LeadGoal = (Vector3)Get(s6LeadProbe[1], "Destination");
            string s6LeadKind = Get(s6LeadProbe[1], "GoalKind").ToString();
            Check(!planningBlocked.Contains(helperId),
                "#1283 S6 EscortFallThroughSkipsHolderLead: the holder, member 0, is not the escort's lead, holder blocked=" + S6Blocked(helperId));
            Check(Vector3.Distance(s6LeadGoal, s6Feet) > 1.45f || s6LeadKind != "Hold",
                "#1283 S6 EscortFallThroughSkipsHolderLead: the escort walks the squad route, not its own feet, goal=" + s6LeadGoal + ", goalKind=" + s6LeadKind);
            Check(S6Blocked(opId) != "NoReachableCandidate",
                "#1283 S6 EscortFallThroughSkipsHolderLead: the escort's route order carries no ring refusal, blocked=" + S6Blocked(opId));
            Debug.Log("PASS #1283 S6 EscortFallThroughSkipsHolderLead: with the route-less holder as member 0 on the escort's storey, "
                + "the escort's fall-through elects its own storey lead past the holder, leaves the holder's cause alone and carries "
                + "no ring refusal.");
            Call(manifest, "ClearDutyJobs"); Call(nativeRecords, "Clear"); Call(manifest, "ClearAttemptState", s6Witness);
            Call(s6World, "Forget", s6Witness);
            foreach (var s in soldiers) S6MemberIndex(s, 0);
            Nodes(nodes.ToArray()); operatorRaider.transform.position = Upstairs;
        }
        finally
        {
            Call(nativeRecords, "Clear");
            Call(manifest, "ClearDutyJobs");
            Call(director, "Reset");
            foreach (var s in soldiers) s.isEnemyDead = false;
            members.Clear(); members.Add(original);
            Call(director, "RegisterMember", original);
            if (savedShipAccess != null) AccessTools.PropertySetter(shipType, "AccessValidated").Invoke(ship, new[] { savedShipAccess });
            if (savedPassage != null) AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new[] { savedPassage });
            Set(manifest, "_insideSearchNodes", null); Set(manifest, "_outsideSearchNodes", null);
            foreach (var go in owned) UnityEngine.Object.DestroyImmediate(go);
            owned.Clear(); identities.Clear();
            Set(records, "m_NetworkBehaviour", null); fakeManager = null;
            foreach (var method in patches) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            mesh.Remove();
            diagnostics.Clear();
            UnityEngine.Object.DestroyImmediate(connectedData); UnityEngine.Object.DestroyImmediate(severedData);
            UnityEngine.Object.DestroyImmediate(deepData);
        }
    }
}
