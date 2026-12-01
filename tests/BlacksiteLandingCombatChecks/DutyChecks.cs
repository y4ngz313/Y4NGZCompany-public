using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// Compiled manifest/order/search methods on the navigator fixture's real baked floor.
// Only server identity, actor availability and outbound recovery are fixture boundaries.
public static class BlacksiteDutyChecks
{
    private static object director;
    private static bool combat, guard;
    private static int recoveries;
    private static bool Director(ref object __result) { __result = director; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Skip() => false;
    private static bool Combat(ref bool __result) { __result = combat; return false; }
    private static bool Guard(ref bool __result) { __result = guard; return false; }
    // #1233 S4: the mission handle a spawned member resolves for itself, answered for case 1 of the
    // guard post rows only, so the ship's live aboard answer (IsAboardShip) can read the deck stance.
    private static object dutyMission;
    private static bool DutyMission(object[] __args, ref bool __result) { __args[0] = dutyMission; __result = dutyMission != null; return false; }
    private static GameObject fixtureRoot;
    private static bool DestroyFixture(Unity.Netcode.NetworkBehaviour __instance) => __instance.gameObject != fixtureRoot;
    private static void ShiftJobTime(ref float now) { now += 100f; }
    // #874 S6.4b. The manifest's NetworkList is backed by a NativeList from the GAME's player-built
    // Unity.Collections, which leaves NativeArray.m_Safety unset; the editor's own checked
    // NativeArray.Enumerator.MoveNext then dereferences that handle, so a non-empty NetworkList
    // cannot be enumerated in this fixture at all (an empty one returns before the check, which is
    // why no earlier check met it). Records enumeration is therefore served from a fixture list
    // while a record is registered, and falls through to the real one the rest of the time.
    private static object recordSource;
    private static bool RecordEnumerator(ref object __result)
    {
        if (recordSource == null) return true;
        __result = AccessTools.Method(recordSource.GetType(), "GetEnumerator").Invoke(recordSource, null);
        return false;
    }
    private static bool Recover() { recoveries++; return false; }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);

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

    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier) => Run(assembly, harmony, soldier, false);

    // #1271 S3b: the Backup group (-Check Backup). The player-knowledge and backup-post rows sit
    // behind NavigatorChecks on the All path, which since #1788 W3-S2 runs past #1206's ride row
    // and now runs green after the #1019 S5 margin follow-up. This quick, isolated group builds the
    // navigator fixture's floor and soldier and runs only those rows on the mission fixture.
    public static void RunBackup(Assembly assembly, Harmony harmony)
    {
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(new Vector3(100, -.1f, 100), Quaternion.identity, Vector3.one), size = new Vector3(30, .2f, 30), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(new Vector3(100, 0, 100), new Vector3(40, 10, 40)), Vector3.zero, Quaternion.identity);
        Check(data != null, "the Backup group's navigation floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        // In headless editor mode native network dispatch has no spawned owner.
        var sync = AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients");
        harmony.Patch(sync, prefix: new HarmonyMethod(typeof(BlacksiteDutyChecks), nameof(Skip)));
        var host = new GameObject("BackupGroupSoldier");
        try
        {
            host.transform.position = new Vector3(100, 0, 100);
            var soldier = (EnemyAI)host.AddComponent(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
            // Enabled, as the All path's soldier is: CanRespondToPlayer reads isActiveAndEnabled, and a
            // synchronous group steps no frame that could run it.
            var agent = host.AddComponent<NavMeshAgent>();
            Check(agent.Warp(host.transform.position) && agent.isOnNavMesh, "the Backup group's soldier binds to its floor");
            Call(Prop(soldier, "Navigator"), "Bind", agent);
            Set(soldier, "_initialized", true);
            Run(assembly, harmony, soldier, true);
        }
        finally
        {
            harmony.Unpatch(sync, HarmonyPatchType.Prefix, harmony.Id);
            UnityEngine.Object.DestroyImmediate(host);
            mesh.Remove(); UnityEngine.Object.DestroyImmediate(data);
        }
        // #1305 S: the guard post floor row, on its own floor and hover ship (RunGuardPostFloor).
        RunGuardPostFloor(assembly, harmony);
    }

    // #1305 S (R2): a guard post resolves on the squad's ground navmesh from the landing plan, never
    // at the guard's own body. Titan round 4: the loop's one waypoint (source=rendezvousProjected) was
    // held by a squadmate who had just landed on it, and members 4 and 5, mid-rappel under a deck 6 m
    // above the floor, were each given their own body as the Guard goal (source=held). The HOVER ship
    // here publishes what the touchdown seal publishes (exit, egress slots, rendezvous, rope foot) by
    // hand; its 6 m floor square has no reachable ground on the loop's 5, 8 and 11 m candidate rings (the
    // island west of it is cut off by a 2 m gap), so the loop is that one projected post, and a squadmate
    // stands on it. Run by the Backup group: Run's own guard post rows sit behind NavigatorChecks on the All path.
    public static void RunGuardPostFloor(Assembly assembly, Harmony harmony)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const string Row = "#1305 S guard post floor: ";
        const float DeckHeight = 6f, HalfFloor = 3f;
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
        float minChange = (float)AccessTools.Field(assembly.GetType(ns + "BlacksiteArrivalPolicy", true), "MinDestinationChange").GetValue(null);
        Vector3 foot = new Vector3(300f, 0f, 300f), island = foot + new Vector3(-6.5f, 0f, 0f);
        NavMeshBuildSource Square(Vector3 centre, float size) => new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(centre + Vector3.down * .1f, Quaternion.identity, Vector3.one), size = new Vector3(size, .2f, size), area = 0 };
        var sources = new List<NavMeshBuildSource> { Square(foot, HalfFloor * 2f), Square(island, HalfFloor) };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(foot, new Vector3(HalfFloor * 7f, 10f, HalfFloor * 7f)), Vector3.zero, Quaternion.identity);
        Check(data != null, Row + "the foot floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteDutyChecks), prefix)); patched.Add(method); }
        // An unspawned NetworkVariable is a fixture boundary: if the writer refuses without a spawned
        // owner the backing value is set directly (as Run's SetRendezvous does).
        void SetNetwork(object owner, string field, object value)
        {
            var variable = Get(owner, field);
            try { AccessTools.Property(variable.GetType(), "Value").SetValue(variable, value); }
            catch (Exception) { AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, value); }
        }
        var root = new GameObject("GuardPostFloorShip");
        var guardHost = new GameObject("GuardPostFloorGuard");
        var mateHost = new GameObject("GuardPostFloorSquadmate");
        fixtureRoot = root;
        object records = null;
        try
        {
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(DestroyFixture));
            Patch(AccessTools.Method(assembly.GetType(ns + "BlacksiteRaidJob", true), "Tick"), nameof(ShiftJobTime));
            var mission = root.AddComponent(missionType);
            var ship = root.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(Director));
            foreach (var property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned", "IsWaitingForTraversal" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            Patch(AccessTools.PropertyGetter(soldierType, "IsShipGuard"), nameof(Guard));
            Patch(AccessTools.PropertyGetter(soldierType, "IsObjectiveCombatActive"), nameof(Combat));
            Patch(AccessTools.Method(soldierType, "BindNavigationInPlace"), nameof(Recover));
            guard = true; combat = false; recoveries = 0;

            // The hover pose: the hull DeckHeight above its rope foot, which is the floor's centre.
            Vector3 dropLocal = (Vector3)Prop(Get(ship, "_dropLandingLocal"), "Value");
            dropLocal.y = -DeckHeight;
            root.transform.SetPositionAndRotation(foot - dropLocal, Quaternion.identity);
            Set(ship, "_landingPosition", root.transform.position);
            Set(ship, "_landingRotation", root.transform.rotation);
            SetNetwork(ship, "_dropLandingLocal", dropLocal);
            SetNetwork(ship, "_hoverDeployment", true);
            SetNetwork(ship, "_rendezvous", foot);
            // The plan's exit is the step-off 2 m from the rope foot, where the hover search publishes it.
            Vector3 exit = foot + Vector3.forward * 2f;
            AccessTools.Property(shipType, "ExitPosition").SetValue(ship, exit);
            Vector3 slot = foot + new Vector3(-2f, 0f, 0f);
            Set(ship, "_egressPositions", new[] { slot, foot });
            Check((bool)Prop(ship, "IsHovering") && Vector3.Distance((Vector3)Prop(ship, "DropLandingPosition"), foot) < .01f
                    && Vector3.Distance((Vector3)Prop(ship, "RendezvousPosition"), foot) < .01f,
                Row + "the fixture ship hovers with its rope foot and rendezvous at the floor's centre, foot="
                + Prop(ship, "DropLandingPosition") + ", rendezvous=" + Prop(ship, "RendezvousPosition"));

            EnemyAI Member(GameObject host, Vector3 at)
            {
                host.transform.position = at;
                var member = (EnemyAI)host.AddComponent(soldierType);
                member.agent = host.AddComponent<NavMeshAgent>();
                Check(member.agent.Warp(at) && member.agent.isOnNavMesh, Row + "a member binds to the foot floor at " + at);
                Call(Prop(member, "Navigator"), "Bind", member.agent);
                Set(member, "_initialized", true);
                member.isOutside = true; member.isEnemyDead = false;
                return member;
            }
            Vector3 stance = foot + new Vector3(2f, 0f, -2f);
            var soldier = Member(guardHost, stance);
            var mate = Member(mateHost, foot);
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(mate, 301UL);
            Patch(AccessTools.PropertyGetter(Prop(soldier, "Navigator").GetType(), "HasCommittedMotion"), nameof(False));
            var manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            members.Add(soldier); members.Add(mate);
            var planner = Prop(manifest, "Planner");
            var guardPoint = AccessTools.Method(planner.GetType(), "GuardPatrolPoint");
            ulong id = (ulong)Prop(soldier, "NetworkObjectId");
            Check(id != 301UL, Row + "the guard and the squadmate are two members");
            string Source() => (string)Call(manifest, "GuardPostSource", id);
            Check(NavMesh.SamplePosition(foot, out var footHit, 1f, NavMesh.AllAreas), Row + "the rope foot is on the floor");
            var path = new NavMeshPath();
            void OnFootFloor(Vector3 point, Vector3 body, string what)
            {
                string route = NavMesh.CalculatePath(footHit.position, point, NavMesh.AllAreas, path) ? path.status.ToString() : "none";
                float dy = Mathf.Abs(point.y - foot.y), off = Vector3.Distance(point, body);
                Check(dy <= .5f && route == "PathComplete" && off > minChange,
                    Row + what + " is on the foot floor, reachable from the foot and off his body - was " + point.ToString("F2")
                    + " (|dy|=" + dy.ToString("0.00") + " m, path from the foot=" + route + ", " + off.ToString("0.00")
                    + " m from his body at " + body.ToString("F2") + ")");
            }

            // 1. On the rope, half way down from the deck and not aboard: the post and the order are on
            //    the foot floor.
            Vector3 rope = foot + Vector3.up * (DeckHeight * .5f);
            soldier.transform.position = rope;
            Check(!(bool)Call(ship, "Aboard", rope), Row + "the rope stance is below the deck, not aboard");
            Vector3 ropePost = (Vector3)guardPoint.Invoke(planner, new object[] { soldier });
            Check(Source() == "held" && (string)Get(planner, "_patrolLoopSource") == "rendezvousProjected",
                Row + "the loop is the one projected post and the squadmate standing on it holds it, source="
                + Source() + ", loop=" + Get(planner, "_patrolLoopSource"));
            OnFootFloor(ropePost, rope, "a rope guard's post");
            Vector3 ropeGoal = (Vector3)Prop(AccessTools.Method(planner.GetType(), "PlanMember").Invoke(planner, new object[] { soldier }), "Destination");
            OnFootFloor(ropeGoal, rope, "his Guard order's destination");

            // 2. Standing on the floor, the waypoint still held: his ground slot, never his feet. Standing
            //    ON a post he is at it: asked again from there, the post is the same point (no flip to the
            //    exit and back), because it is routed from the plan exit and never reads his body.
            void Stand(Vector3 at) { Check(soldier.agent.Warp(at), Row + "the guard rebinds to the foot floor at " + at.ToString("F2")); soldier.transform.position = at; }
            void KeepsPost(Vector3 post, string what)
            {
                Stand(post);
                Vector3 again = (Vector3)guardPoint.Invoke(planner, new object[] { soldier });
                Check(Source() == "held" && Vector3.Distance(again, post) < .1f, Row + "a guard standing on " + what + " " + post.ToString("F2")
                    + " keeps it as his post, was " + again.ToString("F2") + ", source=" + Source());
                Stand(stance);
            }
            Stand(stance);
            Vector3 floorPost = (Vector3)guardPoint.Invoke(planner, new object[] { soldier });
            Check(Source() == "held", Row + "the squadmate still holds the one post, source=" + Source());
            OnFootFloor(floorPost, stance, "a floor guard's post");
            Check(Vector3.Distance(Vector3.ProjectOnPlane(floorPost - slot, Vector3.up), Vector3.zero) < .5f,
                Row + "a floor guard with the post held is sent to his ground slot " + slot.ToString("F2") + ", was " + floorPost.ToString("F2"));
            KeepsPost(floorPost, "his ground slot");

            // 3. His published slot unusable - on the 6 m deck, over the gap with no floor within reach, or on
            //    the island the exit cannot reach (a Partial path): the post is still on the foot floor (the
            //    slot taken down to the floor, the plan exit, the path's last corner), never the raw slot,
            //    and he keeps it standing on it.
            Vector3 SlotPost(Vector3 raw, string where)
            {
                Set(ship, "_egressPositions", new[] { raw, foot });
                Vector3 post = (Vector3)guardPoint.Invoke(planner, new object[] { soldier });
                Check(Source() == "held" && Vector3.Distance(post, raw) > .5f, Row + "a floor guard whose slot is " + where
                    + " is not posted on that raw slot " + raw.ToString("F2") + " - was " + post.ToString("F2") + ", source=" + Source());
                OnFootFloor(post, stance, "a floor guard's post with his slot " + where);
                KeepsPost(post, "the post for his slot " + where);
                return post;
            }
            Vector3 deckPost = SlotPost(slot + Vector3.up * DeckHeight, "on the deck");
            Vector3 gapPost = SlotPost(foot + Vector3.back * HalfFloor * 2f, "over the gap");
            Check(Vector3.Distance(Vector3.ProjectOnPlane(gapPost - exit, Vector3.up), Vector3.zero) < .5f,
                Row + "a guard whose slot does not sample is posted at the plan exit " + exit.ToString("F2") + ", was " + gapPost.ToString("F2"));
            Vector3 cutPost = SlotPost(island, "on the cut-off island");
            bool partial = NavMesh.SamplePosition(exit, out var exitHit, 1f, NavMesh.AllAreas) && NavMesh.SamplePosition(island, out var islandHit, 1f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(exitHit.position, islandHit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathPartial && path.corners.Length > 0;
            Check(partial, Row + "the gap cuts the island off from the plan exit: the path to it is Partial");
            Vector3 lastCorner = path.corners[path.corners.Length - 1];
            Check(Vector3.Distance(cutPost, lastCorner) < .1f, Row + "an island-slot guard is posted at the last corner " + lastCorner.ToString("F2")
                + " of the exit's Partial path to it, was " + cutPost.ToString("F2"));
            Debug.Log("PASS #1305 S guard post floor: with the loop's one post (rendezvousProjected) held by a squadmate standing on it, a guard on the rope "
                + (DeckHeight * .5f).ToString("0.0") + " m under a " + DeckHeight.ToString("0.0") + " m hover deck is posted at " + ropePost.ToString("F2")
                + " and ordered to " + ropeGoal.ToString("F2") + ", on the foot floor with a complete route from the foot, "
                + Vector3.Distance(ropePost, rope).ToString("0.00") + " m off his body; on the floor he is posted at his ground slot "
                + floorPost.ToString("F2") + ", " + Vector3.Distance(floorPost, stance).ToString("0.00") + " m from his feet; with that slot on the deck, over the gap or on"
                + " the cut-off island he is posted at " + deckPost.ToString("F2") + ", " + gapPost.ToString("F2") + " (the plan exit) and " + cutPost.ToString("F2")
                + " (the exit's Partial path's last corner), each on the foot floor and off the raw slot; standing on any of these four posts he keeps it.");
        }
        finally
        {
            (records as IDisposable)?.Dispose();
            UnityEngine.Object.DestroyImmediate(guardHost); UnityEngine.Object.DestroyImmediate(mateHost);
            UnityEngine.Object.DestroyImmediate(root);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            mesh.Remove(); UnityEngine.Object.DestroyImmediate(data);
            fixtureRoot = null; director = null; guard = combat = false;
        }
    }

    // The response rows on this mission fixture: player knowledge, then the backup post, which
    // advances progress by moving real actors on a two-storey floor and so needs the real clock.
    private static void RunResponses(Assembly assembly, Harmony harmony, EnemyAI soldier, object manifest)
    {
        BlacksitePlayerKnowledgeChecks.Run(assembly, harmony, soldier, manifest, director);
        harmony.Unpatch(AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteRaidJob", true), "Tick"),
            HarmonyPatchType.Prefix, harmony.Id);
        BlacksiteBackupChecks.Run(assembly, harmony, soldier, manifest, director);
    }

    private static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier, bool responsesOnly)
    {
        string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteDutyChecks), prefix)); patched.Add(method); }
        var root = new GameObject("DutyMissionFixture");
        fixtureRoot = root;
        var inside = new GameObject("InsideDutyNode");
        var outside = new GameObject("OutsideDutyNode");
        var unreachable = new GameObject("UnreachableOutdoorDutyNode");
        object records = null;
        try
        {
            // Headless actors are never spawned; skip NGO's destroy-time lazy variable
            // initialization and dispose the fixture list explicitly below.
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(DestroyFixture));
            Patch(AccessTools.Method(assembly.GetType(ns + "BlacksiteRaidJob", true), "Tick"), nameof(ShiftJobTime));
            root.transform.position = new Vector3(100, 0, 100);
            var mission = root.AddComponent(missionType);
            root.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(Director));
            var type = soldier.GetType();
            foreach (var property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned", "IsWaitingForTraversal" })
                Patch(AccessTools.PropertyGetter(type, property), nameof(False));
            Patch(AccessTools.PropertyGetter(type, "IsShipGuard"), nameof(Guard));
            Patch(AccessTools.PropertyGetter(type, "IsObjectiveCombatActive"), nameof(Combat));
            Patch(AccessTools.Method(type, "BindNavigationInPlace"), nameof(Recover));
            var navigator = Prop(soldier, "Navigator");
            Patch(AccessTools.PropertyGetter(navigator.GetType(), "HasCommittedMotion"), nameof(False));
            var manifest = Prop(mission, "Objectives");
            ((IList)Get(manifest, "_members")).Add(soldier);
            inside.transform.position = new Vector3(94, 0, 100);
            outside.transform.position = new Vector3(106, 0, 100);
            Set(manifest, "_insideSearchNodes", new[] { inside });
            unreachable.transform.position = new Vector3(100, 4, 100);
            Set(manifest, "_outsideSearchNodes", new[] { unreachable, outside });
            soldier.agent.Warp(new Vector3(100, 0, 100)); soldier.isOutside = true;
            combat = guard = false; recoveries = 0;
            if (responsesOnly) { RunResponses(assembly, harmony, soldier, manifest); return; }
            Check(!(bool)Call(manifest, "RequiresInterior", soldier), "unassigned outdoor raider does not default to infiltration");
            var order = PlanAndOrderFor(manifest, soldier);
            Vector3 goal = (Vector3)Prop(order, "Destination");
            Check(Vector3.Distance(goal, outside.transform.position) < .1f, "outdoor duty uses actual outdoor node path");
            // #1018 S4 (design note F.3.2): the plan state moved onto the planner with its name
            // and all twenty of its field names, so this is a one-argument re-point and not one
            // assertion below changes.
            var planner = Prop(manifest, "Planner");
            var duties = (IDictionary)Get(planner, "_duties");
            var id = Prop(soldier, "NetworkObjectId");
            var duty = duties[id]; var budget = Get(duty, "Budget");
            Check(Prop(budget, "Kind").ToString() == "Sweep", "free raider owns a persistent sweep job");
            float assigned = (float)Prop(budget, "AssignedAt");
            outside.transform.position = new Vector3(109, 0, 100);
            Set(duty, "ReviseAt", -1f);
            order = PlanAndOrderFor(manifest, soldier);
            Check((Vector3)Prop(order, "Destination") == goal && (float)Prop(budget, "AssignedAt") == assigned,
                "repeated order queries retain traveling goal and its original budget");

            soldier.isOutside = false;
            order = PlanAndOrderFor(manifest, soldier);
            Check(Vector3.Distance((Vector3)Prop(order, "Destination"), inside.transform.position) < .1f,
                "world transition invalidates outside route and immediately uses indoor nodes");
            // #874 S4.2: destination churn. The 2026-09-09 run gave members 4 and 5 eighty-four and
            // eighty-eight discretionary legs a median 3.2 m apart, and member 4's posts alternated
            // about a metre apart - inside the navigator's own 1 m re-issue hysteresis, so the
            // reported goal changed while the issued destination, and remainingDistance, never did.
            var routes = (IDictionary)Get(manifest, "_searchRoutes");
            var visited = (IDictionary)Get(manifest, "_visited");
            var policyType = assembly.GetType(ns + "BlacksiteArrivalPolicy", true);
            float minChange = (float)AccessTools.Field(policyType, "MinDestinationChange").GetValue(null);
            // The headless editor run has no frames, so the per-frame route-query budget
            // (SpendCandidatePath) never refills on its own. Releasing it by hand is a fixture
            // boundary, not a production change: the planner under test is the one that runs.
            void AllowPlanning() { Set(manifest, "_candidatePathFrame", -1); }
            soldier.isOutside = true;
            visited.Clear(); routes.Remove(id);
            outside.transform.position = new Vector3(105, 0, 100);
            Set(duty, "ReviseAt", -1f); AllowPlanning();
            var churnOrder = PlanAndOrderFor(manifest, soldier);
            Vector3 post = (Vector3)Prop(churnOrder, "Destination");
            Check(Vector3.Distance(post, outside.transform.position) < .1f,
                "the discretionary duty takes the outdoor post it planned");
            // The duty has arrived at that post; the planner now offers one a metre away.
            Set(duty, "Arrived", true); Set(duty, "ArrivedGoal", post);
            outside.transform.position = post + Vector3.right;
            visited.Clear(); Set(routes[id], "Until", -1f); Set(routes[id], "Next", -1f);
            Set(duty, "ReviseAt", -1f); AllowPlanning();
            churnOrder = PlanAndOrderFor(manifest, soldier);
            Check(Vector3.Distance((Vector3)Prop(churnOrder, "Destination"), post) < .01f,
                $"a discretionary goal move under {minChange:0.00} m is never issued");
            // A genuinely different post clears the same gate and is issued.
            outside.transform.position = post + Vector3.right * 4f;
            visited.Clear(); Set(routes[id], "Until", -1f); Set(routes[id], "Next", -1f);
            Set(duty, "ReviseAt", -1f); AllowPlanning();
            churnOrder = PlanAndOrderFor(manifest, soldier);
            Check(Vector3.Distance((Vector3)Prop(churnOrder, "Destination"), outside.transform.position) < .1f,
                "a post further away than the minimum destination change is issued normally");

            // #874 S4.2: a duty is never re-created for a member the board has retired. Member 5 of
            // the 2026-09-09 run boarded the ship at L12083, so the planner pass's membership sweep
            // retired its duty on every tick while its own withdrawal think loop asked OrderFor for
            // an order about three times a second; the fresh-duty branch re-created the entry each
            // time and the budget generation never left 1, so no progress budget could expire.
            harmony.Unpatch(AccessTools.PropertyGetter(type, "HasBoardedShip"), HarmonyPatchType.Prefix, harmony.Id);
            Set(soldier, "_boardedShip", true);
            TickPlanner(manifest);
            Check(!duties.Contains(id), "boarding retires the duty, which is a real membership change");
            var retired = PlanAndOrderFor(manifest, soldier);
            Check(!duties.Contains(id), "a retired member is answered, never re-enrolled");
            // #1305 S (R2): the answer is NO order. The duty board's hold at the member's own feet is
            // deleted: the navigator issued it at the body.
            object[] retiredOrder = { soldier, null };
            Check(!(bool)AccessTools.Method(planner.GetType(), "TryGetOrder").Invoke(planner, retiredOrder)
                    && !(bool)Prop(retired, "HasDutyKind"),
                "a retired member has no order - nothing to issue at his feet - instead of a duty it no longer has, saw "
                + Prop(retired, "Destination"));
            PlanAndOrderFor(manifest, soldier);
            Check(!duties.Contains(id), "repeated queries from a retired member cannot resurrect its budget");
            Set(soldier, "_boardedShip", false);
            Patch(AccessTools.PropertyGetter(type, "HasBoardedShip"), nameof(False));
            PlanAndOrderFor(manifest, soldier);
            Check(duties.Contains(id), "a member the board owns again gets a duty on first sight");
            duty = duties[id]; budget = Get(duty, "Budget");
            // The issuer tag the [UAT][Motion] line prints for every destination this order sets.
            Check((string)Prop(Get(duty, "Order"), "IssuerTag") == "duty:" + Prop(budget, "Kind"),
                "a duty-issued order tags its destinations duty:<kind>");

            // #874 S4.2, the A1/A5 scenario from the movement findings' fixture plan: an order with
            // a 0.6 m reach. The headless run has no frames, so the settle is placed at the worst
            // case the profile's own stop permits and the arrival contract is read off the live
            // navigator, exactly as the S1.2 approach fixture does for the cart handle.
            var profileType = assembly.GetType(ns + "BlacksiteApproachProfile", true);
            float slack = (float)AccessTools.Field(profileType, "SettleSlack").GetValue(null);
            float reachMargin = (float)AccessTools.Field(policyType, "ProfileReachMargin").GetValue(null);
            const float OrderReach = .6f;
            float orderStop = OrderReach - slack - reachMargin;
            object reachProfile = Activator.CreateInstance(profileType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { orderStop, OrderReach, Vector3.zero, true, true }, null);
            Call(navigator, "ApplySpawnMovement");
            float movementDefault = soldier.agent.stoppingDistance;
            Call(navigator, "ApplyApproachProfile", reachProfile);
            Call(navigator, "RecordOrderArrivalTolerance", OrderReach);
            float reachStop = (float)Prop(navigator, "StopDistance");
            float reachFloor = (float)Prop(navigator, "ArrivalFloor");
            float reachTolerance = (float)Prop(navigator, "ArrivalTolerance");
            Check(Mathf.Abs(soldier.agent.stoppingDistance - orderStop) < .0001f,
                "the 0.60 m reach order owns the agent's stopping distance");
            Check(reachStop + slack < OrderReach,
                $"the worst-case settle {reachStop + slack:0.00} m is inside the 0.60 m reach");
            Check(reachStop <= reachFloor && reachFloor <= reachTolerance && reachTolerance <= OrderReach,
                $"the reach order's arrival contract is ordered and inside its own gate: {reachStop:0.00}/{reachFloor:0.00}/{reachTolerance:0.00}");
            // The same member at the movement default settles OUTSIDE that gate, and under the old
            // thresholds every authority above it called that arrival: 1.30 m is inside the old
            // 1.45 m arrival floor and well inside the old 1.8 m board tolerance. It is now
            // outside both this order's floor and its tolerance, so it is not arrived and the
            // motion monitor judges it instead of it standing there for 31.5 s.
            float defaultSettle = movementDefault + slack;
            Check(defaultSettle > OrderReach && defaultSettle <= 1.45f,
                "the movement default settles outside a 0.60 m gate and inside the historical 1.45 m floor");
            Check(defaultSettle > reachFloor && defaultSettle > reachTolerance,
                "a member parked at the movement default is neither arrived nor unsupervised under the reach order");
            Call(navigator, "ReleaseApproachProfile");
            Call(navigator, "RecordOrderArrivalTolerance", 0f);
            Debug.Log("PASS built duty churn, persistence and reach arrival: a discretionary goal move under the navigator's own re-issue distance is never issued, a real move is, a retired member is planned for without a duty entry or a reset budget, duty-issued orders carry their duty kind, and an order with a 0.60 m reach settles inside its gate while a member parked at the movement default is supervised rather than declared arrived.");

            // #874 S6.4b: squad focus, on the built manifest and the real baked floor. RC3 of the
            // 2026-09-09 run: the anchor was the MEMBER holding a live reservation, so through
            // every objective backoff and bench window there was no anchor at all and the whole
            // squad reverted to the frontier while the drive sat known and static one storey up.
            {
                var focusPolicy = assembly.GetType(ns + "BlacksiteSquadFocusPolicy", true);
                var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
                var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
                var objectiveKindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
                var attainableRule = AccessTools.Method(focusPolicy, "Attainable");
                var rankRule = AccessTools.Method(focusPolicy, "Rank");
                // The Behaviour regression compiles a stub of BlacksiteObjectivePhase, because the
                // real one lives in a Unity.Netcode file. This pins the stub against the real enum:
                // a renamed, reordered or added phase fails here instead of drifting silently.
                var phases = Enum.GetValues(phaseType);
                Check(phases.Length == 7, "no objective phase was added without reviewing the squad focus rule");
                foreach (var phase in phases)
                {
                    string name = phase.ToString();
                    bool expected = name == "Available" || name == "Reserved" || name == "Carried";
                    Check((bool)attainableRule.Invoke(null, new[] { phase }) == expected,
                        "the squad anchors on phase " + name + ": " + expected);
                    Check(((int)rankRule.Invoke(null, new[] { phase }) > 0) == expected,
                        "phase " + name + " ranks as an anchor candidate: " + expected);
                }

                // #964 S14 U2: the objective KIND vocabulary, pinned exactly the way the phase
                // vocabulary above is. BlacksiteJobLifecycleRegression compiles a stub of
                // BlacksiteObjectiveKind that carries Witness, because the real enum lives beside a
                // NetworkSerializable struct in a Unity.Netcode file and cannot be compiled
                // headlessly; this reads the REAL enum by name and by wire value, so a renamed,
                // reordered, removed or renumbered member fails here instead of drifting silently.
                // Witness is appended and every value the network already carries keeps its number.
                string[] expectedKinds = { "ShadowDrive", "Survey", "Apparatus", "Payload", "Loot", "Salvage", "Witness" };
                string[] kinds = Enum.GetNames(objectiveKindType);
                Check(kinds.Length == expectedKinds.Length,
                    "the objective kind vocabulary is [" + string.Join(", ", expectedKinds)
                    + "], found [" + string.Join(", ", kinds) + "]");
                for (int k = 0; k < expectedKinds.Length; k++)
                {
                    Check(kinds[k] == expectedKinds[k],
                        "objective kind " + k + " is " + expectedKinds[k] + ", found " + kinds[k]);
                    Check(Convert.ToInt32(Enum.Parse(objectiveKindType, expectedKinds[k])) == k,
                        "objective kind " + expectedKinds[k] + " keeps wire value " + k
                        + ", found " + Convert.ToInt32(Enum.Parse(objectiveKindType, expectedKinds[k])));
                }

                // #964 S14 U2: and the escort's own reach contract, read off the real types rather
                // than transcribed. The reach IS U1's fixed CustodyTakeDistance, so the duty board
                // and custody carry one number for "close enough"; the stop pays the two budgets
                // every other profile in BlacksiteObjectiveManifestController.Jobs.cs pays, so a
                // settled escort stands inside the gate rather than on its boundary.
                var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
                var arrivalPolicyType = assembly.GetType(ns + "BlacksiteArrivalPolicy", true);
                var custodySettingsType = assembly.GetType(ns + "BlacksiteCustodySettings", true);
                float custodyReach = (float)AccessTools.Field(manifestType, "CustodyReachDistance").GetValue(null);
                float custodyStop = (float)AccessTools.Field(manifestType, "CustodyStopDistance").GetValue(null);
                float takeDistance = (float)AccessTools.Field(custodySettingsType, "CustodyTakeDistance").GetValue(null);
                float custodySlack = (float)AccessTools.Field(arrivalPolicyType, "SettleSlack").GetValue(null);
                float custodyMargin = (float)AccessTools.Field(arrivalPolicyType, "ProfileReachMargin").GetValue(null);
                Check(Mathf.Abs(custodyReach - takeDistance) < 1e-4f,
                    "the custody approach reach is the custody take distance " + takeDistance.ToString("0.00")
                    + ", was " + custodyReach.ToString("0.00"));
                Check(Mathf.Abs(custodyStop - (custodyReach - custodySlack - custodyMargin)) < 1e-4f,
                    "the custody stop is the reach less the settle slack and the sampled-destination margin: "
                    + custodyStop.ToString("0.00") + " vs "
                    + (custodyReach - custodySlack - custodyMargin).ToString("0.00"));
                Check(custodyStop + custodySlack < custodyReach,
                    "a settled escort stands inside the custody gate: "
                    + (custodyStop + custodySlack).ToString("0.00") + " < " + custodyReach.ToString("0.00"));

                // Records enumeration is the fixture boundary (see RecordEnumerator above): the
                // manifest's own `foreach (var r in Records)` runs unchanged and sees the record.
                // The indexer-based Snapshots view stays empty, which is what an unreserved,
                // unassigned board looks like anyway and is what every reader here expects.
                var recordList = typeof(List<>).MakeGenericType(snapshotType);
                recordSource = Activator.CreateInstance(recordList);
                var addRecord = AccessTools.Method(recordList, "Add");
                var clearRecords = AccessTools.Method(recordList, "Clear");
                Patch(AccessTools.Method(records.GetType(), "GetEnumerator"), nameof(RecordEnumerator));
                Vector3 driveAt = new Vector3(108f, 0f, 100f);
                object Record(string phase)
                {
                    object box = Activator.CreateInstance(snapshotType);
                    AccessTools.Field(snapshotType, "ObjectId").SetValue(box, 114UL);
                    AccessTools.Field(snapshotType, "CarrierId").SetValue(box, ulong.MaxValue);
                    AccessTools.Field(snapshotType, "Kind").SetValue(box, Enum.Parse(objectiveKindType, "ShadowDrive"));
                    AccessTools.Field(snapshotType, "Phase").SetValue(box, Enum.Parse(phaseType, phase));
                    AccessTools.Field(snapshotType, "Position").SetValue(box, driveAt);
                    AccessTools.Field(snapshotType, "Outside").SetValue(box, false);
                    return box;
                }
                var supportPoints = (IDictionary)Get(manifest, "_supportPoints");
                var supportCenters = (IDictionary)Get(manifest, "_supportCenters");
                var supportUntil = (IDictionary)Get(manifest, "_supportUntil");
                void ClearPlanCaches()
                {
                    supportPoints.Clear(); supportCenters.Clear(); supportUntil.Clear();
                    ((IDictionary)Get(manifest, "_blockedSupport")).Clear();
                    ((IDictionary)Get(manifest, "_supportCursor")).Clear();
                    ((IDictionary)Get(manifest, "_supportMisses")).Clear();
                    routes.Remove(id); visited.Clear(); AllowPlanning();
                }
                float floorTolerance = (float)AccessTools.Field(assembly.GetType(ns + "BlacksiteResponsePolicy", true), "FloorTolerance").GetValue(null);
                soldier.isOutside = false;
                Check(soldier.agent.Warp(new Vector3(100f, 0f, 100f)), "the focus fixture soldier binds to the baked floor");
                soldier.transform.position = new Vector3(100f, 0f, 100f);
                void Register(string phase)
                {
                    clearRecords.Invoke(recordSource, null);
                    addRecord.Invoke(recordSource, new[] { Record(phase) });
                }
                Register("Available");
                ClearPlanCaches();
                Set(duty, "ReviseAt", -1f);
                var focusOrder = PlanAndOrderFor(manifest, soldier);
                Vector3 staged = (Vector3)Prop(focusOrder, "Destination");
                float ring = Vector3.ProjectOnPlane(staged - driveAt, Vector3.up).magnitude;
                // SupportPoint rings at 2.60 and 4.20 m and samples within 0.65 m of a candidate.
                Check(ring > 1.9f && ring < 4.9f,
                    "an unassigned member with a known, unreserved objective stages on the objective's support ring, was "
                    + ring.ToString("0.00") + " m from the record position");
                Check(Mathf.Abs(staged.y - driveAt.y) <= floorTolerance,
                    "the staging point is judged against the RECORD's storey, not the member's own height");
                Check(Vector3.Distance(staged, inside.transform.position) > 4f
                    && Vector3.Distance(staged, driveAt) < Vector3.Distance(inside.transform.position, driveAt),
                    "the member is not sent to a SearchLastKnown frontier node while the objective is known");
                Check(supportPoints.Contains(id) && Vector3.Distance((Vector3)supportPoints[id], staged) < .01f,
                    "the staging point is SupportPoint's own reserved, separated, operator-lane-clear slot");
                Check(!(bool)Prop(focusOrder, "IsInteractionOperator")
                    && !(bool)Prop(Prop(focusOrder, "Approach"), "HasValue"),
                    "the staging point is an ordinary order destination, with no exact approach contract of its own");
                var focusLog = (IDictionary)Get(manifest, "_focusLogged");
                Check(focusLog.Contains(id) && focusLog[id].ToString() == "(Objective, 114)",
                    "the member's anchor kind and object are recorded once for the [UAT][Objective] event=focus line");

                // The same destination, through the crowd claim (#874 S4.3): the second claimant on
                // it is separated when its goal leaves room for the ring. #874 Q1: the room is the
                // caller's acceptance radius; the navigator passes what its goal test allows, and
                // this passes the arrival table's widest ring. #1293 R4 narrowed ClaimDestination to
                // the entrance queue, so the navigator's own TryClaimDestination is called with
                // exact=false and that radius, and its out point is read.
                var claimMethod = AccessTools.Method(director.GetType(), "TryClaimDestination");
                float widestRing = (float)AccessTools.Field(
                    director.GetType().Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteArrivalPolicy", true),
                    "MaxClaimOffset").GetValue(null);
                Vector3 ClaimStaged(ulong token)
                {
                    var claimArgs = new object[] { soldier, token, staged, false, widestRing, null };
                    claimMethod.Invoke(director, claimArgs);
                    return (Vector3)claimArgs[5];
                }
                var openClaims = (IDictionary)Get(director, "_destinationClaims");
                openClaims.Clear();
                Vector3 owned = ClaimStaged(6401UL);
                Vector3 helper = ClaimStaged(6402UL);
                Check(Vector3.Distance(owned, staged) < .05f
                    && Vector3.ProjectOnPlane(helper - owned, Vector3.up).magnitude >= .8f,
                    "two members staging on one objective anchor are separated by the crowd claim, were "
                    + Vector3.ProjectOnPlane(helper - owned, Vector3.up).magnitude.ToString("0.00") + " m apart");
                openClaims.Clear();

                // The contrast: a record the squad cannot act on releases it back to the frontier.
                Register("Unavailable");
                ClearPlanCaches();
                Set(duty, "Arrived", true); Set(duty, "ArrivedGoal", staged); Set(duty, "ReviseAt", -1f);
                var releasedOrder = PlanAndOrderFor(manifest, soldier);
                Check(Vector3.Distance((Vector3)Prop(releasedOrder, "Destination"), inside.transform.position) < .1f,
                    "an unavailable objective releases the member back to the frontier node");
                Check(focusLog[id].ToString() == "(Search, " + ulong.MaxValue + ")",
                    "the anchor change is recorded once, with no object to name");
                recordSource = null;
                ClearPlanCaches();
                Set(duty, "Arrived", false); Set(duty, "ReviseAt", -1f);
                Debug.Log("PASS squad focus (#874 S6.4), the objective kind vocabulary and the custody approach contract (#964 S14 U2)");
            }

            guard = true; soldier.isOutside = true;
            PlanAndOrderFor(manifest, soldier);
            Check(Prop(budget, "Kind").ToString() == "Guard", "duty change immediately replaces search with ship guard");

            // #874 S8.8: a guard post is a point on the GROUND, and the duty measures the point the
            // navigator will actually issue. Run 1 of the 2026-09-09 v13 test 3 run planned both
            // guards mid-egress at deck height (t=120.36 member=4, kind=Guard, attempt=2,
            // goal=(-96.87, 17.21, -19.70), 14 m above RendezvousPosition (-99.18, 3.18, -19.41)),
            // because Jobs.cs seeded the ring's result with soldier.transform.position and returned
            // it verbatim when every bearing was rejected. The navigator then clamped the ISSUED
            // destination to the 3.5 m ring while the duty measured the unclamped deck goal:
            // t=149.34 member=4, kind=Guard, attempt=4, terminal=Invalidated, phase=Travel,
            // remaining=44.1, result=Reassign on a no-progress close.
            // #874 P-S1: the leash is now the Guard duty's own goal selection
            // (BlacksiteSquadPlanner.ShapeDutyOrder), so the ORDER carries the leashed point, the
            // navigator issues it unchanged and the duty measures that same point.
            // #874 Q6: the ring and ClampGuardGoal are gone. The Guard duty's goal is a waypoint of
            // the patrol loop, proved on the ground inside the leash by route; with every candidate
            // refused the post is still the projected rendezvous, never the guard's own position.
            {
                var deploymentType = assembly.GetType(ns + "BlacksiteDeploymentPolicy", true);
                float guardLeash = (float)AccessTools.Field(deploymentType, "GuardLeash").GetValue(null);
                float agentRadius = (float)AccessTools.Field(policyType, "AgentRadius").GetValue(null);
                var ship = Prop(manifest, "Ship");
                Vector3 rendezvous = new Vector3(104f, 0f, 100f);
                var rendezvousVariable = Get(ship, "_rendezvous");
                var rendezvousValue = AccessTools.Property(rendezvousVariable.GetType(), "Value");
                void SetRendezvous(Vector3 value)
                {
                    // An unspawned NetworkVariable is a fixture boundary, not a production path: if
                    // the writer refuses without a spawned owner the backing value is set directly.
                    try { rendezvousValue.SetValue(rendezvousVariable, value); }
                    catch (Exception) { AccessTools.Field(rendezvousVariable.GetType(), "m_InternalValue").SetValue(rendezvousVariable, value); }
                }
                SetRendezvous(rendezvous);
                // #874 (2026-09-23): the hull footprint is measured at the ship's LANDING pose, not
                // its live transform (the ship leaves after deployment), so the fixture lands it
                // where its hull stands.
                var shipTransform = ((Component)ship).transform;
                object landingPositionWas = Get(ship, "_landingPosition"), landingRotationWas = Get(ship, "_landingRotation");
                Set(ship, "_landingPosition", shipTransform.position);
                Set(ship, "_landingRotation", shipTransform.rotation);
                Check(Vector3.Distance((Vector3)Prop(ship, "RendezvousPosition"), rendezvous) < .01f,
                    "the fixture ship publishes a ground rendezvous the guard ring is built around");
                // The fixture's hull sits at (100, 0, 100) and the rendezvous is 4 m from it, so
                // BlacksiteHullBlockers.InsideGroundFootprint with GuardClearance refuses the loop's
                // candidates near the hull; whatever the fixture floor leaves, the post is on the
                // ground: a loop waypoint or, with every candidate refused, run 1's projected
                // rendezvous - on the real footprint rule rather than a stubbed one.
                var patrolPoints = (IDictionary)Get(manifest, "_patrolPoints");
                var guardDuty = (IDictionary)Get(manifest, "_guardDuty");
                void ForgetPatrol() { patrolPoints.Remove(id); guardDuty.Remove(id); }
                object PlanGuard()
                {
                    ForgetPatrol();
                    Set(duty, "Retry", true); AllowPlanning();
                    return PlanAndOrderFor(manifest, soldier);
                }

                // 1. Standing on the deck (#1233 S4 rule 1: aboard is the ship's live answer, by body
                //    position): the exit is his duty - the planner resolves Egress - and no patrol post
                //    is planned for him. The mission handle is answered for this case only: case 2's
                //    ground stance is the fixture hull's own origin.
                var tryGetMission = AccessTools.Method(type, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) });
                dutyMission = mission;
                Patch(tryGetMission, nameof(DutyMission));
                try
                {
                    Vector3 deck = shipTransform.TransformPoint(new Vector3(0f, 0f, 2f));
                    soldier.transform.position = deck;
                    Check((bool)Call(ship, "Aboard", deck),
                        "the deck stance is on the hull's deck strip, so the ship reads the guard aboard (#1233 S4: Aboard)");
                    object intent = AccessTools.Method(planner.GetType(), "ResolveIntent").Invoke(planner, new object[] { soldier });
                    string intentKind = intent.GetType().GetField("Item1").GetValue(intent).ToString();
                    Check(intentKind == "Egress",
                        "a guard standing on the deck resolves the Egress duty - the exit is the duty - was " + intentKind);
                    ForgetPatrol();
                    var tryPatrol = AccessTools.Method(planner.GetType(), "TryPatrolWaypoint", new[] { type, typeof(Vector3).MakeByRefType() });
                    Check(!(bool)tryPatrol.Invoke(planner, new object[] { soldier, null }),
                        "a guard aboard the ship is planned no patrol post");
                    Check((string)Call(manifest, "GuardPostSource", id) == "notDeployed",
                        "the refusal names itself for the [UAT][Job] line, was source="
                        + Call(manifest, "GuardPostSource", id));
                }
                finally
                {
                    harmony.Unpatch(tryGetMission, HarmonyPatchType.Prefix, harmony.Id);
                    patched.Remove(tryGetMission);
                    dutyMission = null;
                }

                // 2. On the ground: the post is a loop waypoint on the rendezvous storey inside the
                //    leash, or - with every candidate refused - the ground rendezvous projected onto
                //    the mesh; never the guard's own position.
                Vector3 stance = new Vector3(100f, 0f, 100f);
                Check(soldier.agent.Warp(stance), "the guard rebinds to the fixture floor for its ground post");
                soldier.transform.position = stance;
                Vector3 groundGoal = (Vector3)Prop(PlanGuard(), "Destination");
                string groundSource = (string)Call(manifest, "GuardPostSource", id);
                float toRendezvous = Vector3.Distance(groundGoal, rendezvous);
                Check(groundSource == "rendezvousProjected" || groundSource.StartsWith("patrol:"),
                    "the [UAT][Job] line names the rule that produced the post, was source=" + groundSource);
                Check(groundSource != "rendezvousProjected" || toRendezvous <= agentRadius * 2f,
                    "with every candidate refused the post is the ground rendezvous projected within one body width, was "
                    + toRendezvous.ToString("0.00") + " m from it at " + groundGoal.ToString("F2"));
                Check(Mathf.Abs(groundGoal.y - rendezvous.y) <= 2f && toRendezvous <= guardLeash,
                    "the post is on the rendezvous storey and inside the guard leash");
                Check(Vector3.Distance(groundGoal, soldier.transform.position) > 1.5f,
                    "the post is a post, not the guard's own position");
                Vector3 groundTask = (Vector3)Get(duty, "TaskGoal");
                Check(Vector3.Distance(groundTask, groundGoal) < .01f,
                    "the duty measures exactly that post");

                // 3. RC-F, measured rather than assumed: a retry discards the held patrol point
                //    (Duties.cs). With the seed fixed, five retries plan the same post, so the
                //    discard re-runs the planner instead of hopping bearings.
                var retries = new List<Vector3>();
                for (int retry = 0; retry < 5; retry++)
                    retries.Add((Vector3)Prop(PlanGuard(), "Destination"));
                float spread = retries.Max(p => Vector3.Distance(p, retries[0]));
                Check(spread < .01f,
                    "RC-F: with a ground seed the patrol-point discard replans the same post, spread was "
                    + spread.ToString("0.00") + " m over " + retries.Count + " retries");
                Debug.Log("RC-F measured: " + retries.Count + " retries, distinct posts="
                    + retries.Select(p => p.ToString("F2")).Distinct().Count() + ", spread=" + spread.ToString("0.00") + " m");
                Debug.Log("PASS guard ground post (#874 S8.8)");

                ForgetPatrol();
                SetRendezvous(Vector3.zero);
                Set(ship, "_landingPosition", landingPositionWas);
                Set(ship, "_landingRotation", landingRotationWas);
                Set(duty, "Retry", false);
            }

            Call(manifest, "ClearDutyJobs");
            Check(duties.Count == 0 && ((IDictionary)Get(manifest, "_searchRoutes")).Count == 0,
                "mission cleanup releases member jobs and route state");
            Check(AccessTools.Method(directorType, "RefreshSquadOrder") == null
                && AccessTools.Method(directorType, "TryResolveSweepAssignment") == null,
                "director has no competing order or sweep planner");
            // #1018 S4 (design note F.3.3): S4's deletions, pinned by the fixture that already pins
            // the last two. AccessTools answers null for a name that is gone, so each row fails the
            // moment a deleted rule is re-added under its old name - which the compiler cannot see,
            // and which is the one class of regression review cannot catch either.
            var s4ManifestType = manifest.GetType();
            var s4PlannerType = planner.GetType();
            Check(AccessTools.Method(s4ManifestType, "HoldWithoutOrder") == null
                && AccessTools.Method(s4ManifestType, "ChooseIdleGoal") == null
                && AccessTools.Method(s4ManifestType, "ForgetDuty") == null
                && AccessTools.Method(s4ManifestType, "IdleChoiceSteps") == null
                && AccessTools.Method(s4ManifestType, "DutyIntent") == null
                && AccessTools.Method(s4ManifestType, "TickResourceBroker") == null
                && AccessTools.Field(s4ManifestType, "_duties") == null,
                "the duty board's planning body, plan state and idle rule are gone from the manifest");
            // The three that SURVIVE, and where. BlacksiteIdlePolicy/BlacksiteIdleGoal are the
            // planner's coverage/frontier preference now (design note G9), so ChooseIdleGoal is a
            // planner method rather than a deleted one; asserting where it lives is what stops the
            // row above from passing vacuously because the whole rule was dropped.
            Check(AccessTools.Method(s4PlannerType, "ChooseIdleGoal") != null
                && AccessTools.Field(s4PlannerType, "_duties") != null
                && AccessTools.Inner(s4PlannerType, "Duty") != null
                && AccessTools.Method(s4PlannerType, "Tick") != null
                && AccessTools.Method(s4PlannerType, "TryGetAssignment") != null
                && AccessTools.Method(s4PlannerType, "Release") != null,
                "the planner owns the pass, the plan state, the preference and the one read");
            // #1020 S6 (design note A.5, F.3.2 block J2): S4 kept five names on the manifest and
            // called all five forwarders. THREE of them were - TickDutyJobs had zero production
            // callers at all - and those three are deleted; every caller names the planner, which
            // is the type that owns the pass, the replan and the goal. TWO of them never were:
            // TryGetOrder (the old OrderFor) is a one-line projection with live production callers, and ClearDutyJobs
            // is 35 lines of mission reset only the manifest can do. So the row asserts both
            // halves - the three gone, the two present, and the planner methods they went to - and
            // cannot pass vacuously if the duty board were dropped wholesale.
            Check(AccessTools.Method(s4ManifestType, "TickDutyJobs") == null
                && AccessTools.Method(s4ManifestType, "RequestImmediateReplan") == null
                && AccessTools.Method(s4ManifestType, "TryResiteForVetoTerminal") == null
                && AccessTools.Method(s4ManifestType, "TryGetOrder") != null
                && AccessTools.Method(s4ManifestType, "ClearDutyJobs") != null
                && AccessTools.Method(s4PlannerType, "Tick") != null
                && AccessTools.Method(s4PlannerType, "RequestImmediateReplan") != null
                && AccessTools.Method(s4PlannerType, "NoteStalled") != null,
                "the three duty-board forwarders are gone; TryGetOrder and ClearDutyJobs stay because"
                + " they are live, and the planner owns the pass, the replan and the answer to a stalled member");
            var s4SoldierType = soldier.GetType();
            // #1020 S6: ClearHoldWithoutOrder was a true one-line forwarder to ClearIdleAction with
            // one caller. It is deleted; the caller names the idle action.
            Check(AccessTools.Method(s4SoldierType, "HoldWithoutOrder") == null
                && AccessTools.Field(s4SoldierType, "_holdingGoal") == null
                && AccessTools.Field(s4SoldierType, "_hasHoldingGoal") == null
                && AccessTools.Method(s4SoldierType, "ClearHoldWithoutOrder") == null
                && AccessTools.Method(s4SoldierType, "ExecuteIdleAction") != null
                && AccessTools.Method(s4SoldierType, "ClearIdleAction") != null,
                "HoldWithoutOrder is replaced by the bounded idle action, and the forwarder that"
                + " carried its name to ClearIdleAction is gone too");
            var s4BrainType = AccessTools.Inner(s4SoldierType, "BlacksiteSoldierBrain");
            Check(s4BrainType != null
                && AccessTools.Field(s4BrainType, "_stand") == null
                && AccessTools.Inner(s4BrainType, "StandResult") == null,
                "the brain's Stand verdict cache is deleted rather than re-keyed (design note G2)");

            // #1018 S4 (design note C.2, F.5): the no-reset persistence scenario, as far as a live
            // manifest allows. Two passes with NOTHING reset in between: a byte-identical refresh
            // must not move `seq`, and a real re-issue must move it. That distinction is the one
            // measurement #952's forensics needed and could not make - 70 to 73 % of its re-issues
            // were byte-identical and indistinguishable in the log. #1293 R2: the assignment has no
            // expiry, so the refresh has nothing to extend; what survives the second pass is seq.
            // #1305 S (R2): this member is still an outside ship guard with no post (no rendezvous to
            // prove a loop round), so its goal is his ground slot - the ship's published exit while no
            // egress slots are - never his stance.
            var persistShip = Prop(manifest, "Ship");
            var shipExit = AccessTools.Property(persistShip.GetType(), "ExitPosition");
            shipExit.SetValue(persistShip, new Vector3(104, 0, 100));
            var tryGetAssignment = AccessTools.Method(s4PlannerType, "TryGetAssignment");
            object[] probe = { Prop(soldier, "NetworkObjectId"), null };
            TickPlanner(manifest);
            Check((bool)tryGetAssignment.Invoke(planner, probe), "the pass issues one assignment per member");
            int firstSeq = (int)Get(probe[1], "Sequence");
            Check(firstSeq > 0, "an issued assignment has a positive sequence");
            var persistDuty = duties[Prop(soldier, "NetworkObjectId")];
            Set(manifest, "_candidatePathFrame", -1);
            TickPlanner(manifest);
            Check((bool)tryGetAssignment.Invoke(planner, probe), "the assignment survives a second pass");
            int secondSeq = (int)Get(probe[1], "Sequence");
            Check(secondSeq == firstSeq,
                "a byte-identical refresh does not move seq, first=" + firstSeq + " second=" + secondSeq);
            // A real re-issue: the goal must actually move, or the byte-identical guard correctly
            // refuses to bump the sequence - which is the whole point of the guard.
            Vector3 beforeReissue = (Vector3)Get(probe[1], "Destination");
            Set(persistDuty, "Retry", true);
            Set(persistDuty, "TaskGoal", new Vector3(900, 0, 900));
            Set(persistDuty, "HasTaskGoal", true); Set(persistDuty, "Arrived", false);
            Set(manifest, "_candidatePathFrame", -1);
            // The setup moves the exit, which moves that slot ~4 m.
            shipExit.SetValue(persistShip, new Vector3(108, 0, 100));
            outside.transform.position = new Vector3(150, 0, 100);
            var reissueRoute = ((IDictionary)Get(manifest, "_searchRoutes"))[id];
            if (reissueRoute != null) { Set(reissueRoute, "Next", -1f); Set(reissueRoute, "Until", -1f); }
            TickPlanner(manifest);
            Check((bool)tryGetAssignment.Invoke(planner, probe), "the member still holds an assignment");
            Vector3 afterReissue = (Vector3)Get(probe[1], "Destination");
            int thirdSeq = (int)Get(probe[1], "Sequence");
            // #1018 S4 (fix batch 3, item 6): the setup's claim and the rule's claim are two rows,
            // so a setup that quietly stops moving the goal fails as a setup rather than passing
            // the rule vacuously. 1.45 m is BlacksiteArrivalPolicy.MinDestinationChange, which this
            // fixture cannot name - the production type is internal and the harness reaches
            // production only by reflection - and the headless suite asserts that constant against
            // its own source.
            Check(Vector3.Distance(afterReissue, beforeReissue) > 1.45f,
                "the setup really moved the goal, moved="
                + Vector3.Distance(afterReissue, beforeReissue));
            Check(thirdSeq == secondSeq + 1,
                "a moved goal bumps seq exactly once, seq=" + secondSeq + "->" + thirdSeq);
            shipExit.SetValue(persistShip, Vector3.zero);

            guard = combat = false; soldier.isOutside = true;
            BlacksiteApproachChecks.Run(assembly, harmony, soldier, manifest);
            BlacksiteReactiveChecks.Run(assembly, harmony, soldier, manifest);
            RunResponses(assembly, harmony, soldier, manifest);
            BlacksiteClaimChecks.Run(soldier, director);
            Debug.Log("PASS built duty board: outdoor/indoor paths, retained goals and budgets, world changes, guard transition and cleanup.");
        }
        finally
        {
            (records as IDisposable)?.Dispose();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(inside); UnityEngine.Object.DestroyImmediate(outside); UnityEngine.Object.DestroyImmediate(unreachable);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            fixtureRoot = null; recordSource = null;
            director = null; combat = guard = false;
        }
    }
}
