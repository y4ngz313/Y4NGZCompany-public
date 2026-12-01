using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #1293 R1: the squad table's Player rows, the director's perception pass that forgets and expires
// them, and the manifest assignments that read them, on the native navigator floor. Sight (the Saw
// row a member's eyes write), unspawned network identities and voice delivery are explicit fixture
// boundaries.
public static class BlacksitePlayerKnowledgeChecks
{
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static ulong ignored = ulong.MaxValue;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Skip() => false;
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);
    // The director's pass runs only on an initialized server mission. The fixture mission is neither,
    // so both are answered for that one mission, and only while the fixture runs a pass.
    private static object passMission;
    private static bool PassMission(object __instance, ref bool __result)
    { if (passMission == null || !ReferenceEquals(__instance, passMission)) return true; __result = true; return false; }
    // A member's squad table. The members are unspawned, so TryGetSquadDirector finds no mission; the
    // lookup is answered with the fixture director's table, as a live host's would be, and only for
    // the rows that read it through a member. The vanilla targetability half of combat eligibility
    // needs a round, so a live, controlled player is eligible under the same switch.
    private static object tableWorld;
    private static bool World(object[] __args, ref bool __result)
    { if (tableWorld == null) return true; __args[0] = tableWorld; __result = true; return false; }
    private static bool LivePlayer(object[] __args, ref bool __result)
    {
        if (tableWorld == null) return true;
        __result = __args[0] is PlayerControllerB player && player.isPlayerControlled && !player.isPlayerDead;
        return false;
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
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI original, object manifest, object director)
    {
        harmony = new Harmony(harmony.Id + ".players");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var patches = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksitePlayerKnowledgeChecks), prefix)); patches.Add(method); }
        var soldiers = new List<EnemyAI> { original };
        var members = (IList)Get(manifest, "_members");
        // #1159: the debug ignore bridge moved to Y4NGZCore so the Whistleblower and the CCTV
        // cameras consult the same switch. Same private delegate, one assembly over, plus the
        // resolve latch the Core version keeps so the lookup survives a round reset.
        var bridge = Type.GetType("Y4NGZCompany.Core.Compat.MobIgnoreBridge, Y4NGZCore", true);
        var ignoredField = AccessTools.Field(bridge, "_isIgnored");
        var resolvedField = AccessTools.Field(bridge, "_resolved");
        // #1446 (Y4NGZPerformance#48): the bridge asks Debug Tools' per-player IsIgnoredPlayer(object)
        // first and the client id only when that is unbound. The run's AssemblyResolve can find a
        // profile's Y4NGZDebugTools, which binds it, so both lookups are answered from the fixture's switch.
        var ignoredPlayerField = AccessTools.Field(bridge, "_isIgnoredPlayer");
        object savedIgnore = ignoredField.GetValue(null);
        object savedIgnorePlayer = ignoredPlayerField.GetValue(null);
        object savedResolved = resolvedField.GetValue(null);
        try
        {
            Call(manifest, "ClearDutyJobs"); members.Clear();
            for (ulong member=1000;member<1006;member++)
            {
                for(int query=0;query<4;query++) Check((bool)Call(manifest,"SpendCandidatePath",member),"each member receives four candidate queries");
                Check(!(bool)Call(manifest,"SpendCandidatePath",member),"one member cannot monopolize candidate queries");
                Check(((IDictionary)Get(manifest,"_planningBlocked"))[member].ToString()=="PlanningBudget","budget deferral is distinct from unreachable geometry");
            }
            Check(!(bool)Call(manifest,"SpendCandidatePath",1006UL),"squad candidate budget is twenty-four");
            Call(manifest,"ClearDutyJobs");

            Set(director, "_outsideMainEntrance", new Vector3(100, 0, 90));
            Set(director, "_insideMainEntrance", new Vector3(100, -200, 90));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(original.GetType(), "OnDestroy"), nameof(Destroy));
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable" })
                Patch(AccessTools.Method(typeof(PlayerControllerB), lifecycle), nameof(Skip));
            Patch(AccessTools.Method(director.GetType(), "CanReport"), nameof(True));
            Patch(AccessTools.Method(director.GetType(), "RequestVoice"), nameof(Skip));
            object mission = Get(director, "_mission");
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(PassMission));
            Patch(AccessTools.PropertyGetter(mission.GetType(), "IsInitialized"), nameof(PassMission));
            Patch(AccessTools.Method(original.GetType(), "TryGetWorld"), nameof(World));
            Patch(AccessTools.Method(original.GetType(), "IsPlayerCombatEligible"), nameof(LivePlayer));
            ignoredField.SetValue(null, new Func<ulong, bool>(id => id == ignored));
            ignoredPlayerField.SetValue(null, new Func<object, bool>(subject => subject is PlayerControllerB player && player.actualClientId == ignored));
            resolvedField.SetValue(null, true);
            ignored = ulong.MaxValue;
            for (int i = 1; i < 4; i++)
            {
                var go = new GameObject("PlayerResponseMember" + i); owned.Add(go);
                go.transform.position = new Vector3(96 + i * 3, 0, 98);
                var soldier = (EnemyAI)go.AddComponent(original.GetType());
                soldier.agent = go.AddComponent<NavMeshAgent>();
                Call(Prop(soldier, "Navigator"), "Bind", soldier.agent);
                soldiers.Add(soldier);
            }
            for (int i = 0; i < soldiers.Count; i++)
            {
                var soldier = soldiers[i];
                var net = soldier.GetComponent<NetworkObject>() ?? soldier.gameObject.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(101 + i));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, (ulong)(101 + i));
                Set(soldier, "_index", i); Set(soldier, "_combatController", null);
                soldier.isOutside = true; soldier.isEnemyDead = false;
                soldier.agent.Warp(i == 3 ? new Vector3(86, 0, 86) : new Vector3(96 + i * 3, 0, 98));
                members.Add(soldier); Call(director, "RegisterMember", soldier);
            }
            var nodes = new List<GameObject>();
            foreach (var point in new[] { new Vector3(96, 0, 105), new Vector3(104, 0, 105), new Vector3(100, 0, 110) })
            { var node = new GameObject("EvidenceFrontier"); owned.Add(node); node.transform.position = point; nodes.Add(node); }
            Set(manifest, "_outsideSearchNodes", nodes.ToArray());
            Set(manifest, "_insideSearchNodes", nodes.ToArray());
            // A player's row is keyed by his NetworkObjectId; unspawned, every player would be 0.
            PlayerControllerB Player(ulong id, Vector3 point)
            {
                var go = new GameObject("ObservedPlayer" + id); owned.Add(go);
                var player = go.AddComponent<FixturePlayer>();
                player.actualClientId = id; player.isPlayerControlled = true;
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(player, 5000UL + id);
                player.transform.position = point; return player;
            }
            var first = Player(10, new Vector3(100, 0, 105));
            var second = Player(20, new Vector3(106, 0, 102));
            var world = Prop(director, "World");
            var worldType = world.GetType();
            object playerClass = Enum.Parse(assembly.GetType(ns + "BlacksiteWorldClass", true), "Player");
            var saw = AccessTools.Method(worldType, "Saw");
            var told = AccessTools.Method(worldType, "Told");
            float memory = Convert.ToSingle(AccessTools.Field(worldType, "MemorySeconds").GetRawConstantValue());
            int Slot(EnemyAI member) => (int)Prop(member, "PerceptionSlot");
            ulong Key(PlayerControllerB player) => player.NetworkObjectId;
            // Sight is the fixture boundary: this is the write the pass makes when a member's eyes see him.
            string See(EnemyAI member, PlayerControllerB player) => saw.Invoke(world, new object[] { Key(player), player, playerClass,
                player.transform.position, !player.isInsideFactory, member.NetworkObjectId, Slot(member), Time.time }).ToString();
            // What a radio report writes: where he is, from nobody's eyes.
            string Tell(PlayerControllerB player, Vector3 point, bool outside, EnemyAI reporter) => told.Invoke(world, new object[] {
                Key(player), player, playerClass, point, outside, reporter.NetworkObjectId, Time.time }).ToString();
            object Row(PlayerControllerB player)
            { object[] args = { Key(player), null }; return (bool)Call(world, "TryGet", args) ? args[1] : null; }
            int PlayerRows() => ((IEnumerable)Prop(world, "Rows")).Cast<object>().Count(r => Get(r, "Class").ToString() == "Player");
            bool SeenBy(object row, EnemyAI member) => (bool)Call(row, "SeenByMember", Slot(member));
            // Contact lost: no member's eyes hold the row, last seen `age` seconds ago. This synchronous
            // group steps no frame, so the age is written rather than waited out.
            void Lose(object row, float age)
            { Set(row, "SightMask", 0u); Set(row, "SeenAt", Time.time - age); Set(row, "SawAt", Time.time - age); }
            // The director's one perception pass (revoke, then expire), its 0.1 s clock released.
            // NetworkBehaviour.IsServer is an auto-property (a 7-byte getter), so the JIT inlines it into a
            // director pass compiled before the prefix above existed - which the All path does - and the
            // prefix alone cannot answer it there. The mission's own server flag is written for the pass and
            // put back after; the prefix still answers IsInitialized.
            var serverFlag = AccessTools.Field(typeof(NetworkBehaviour), "<IsServer>k__BackingField");
            void Pass()
            {
                bool wasServer = (bool)serverFlag.GetValue(mission);
                passMission = mission;
                try
                {
                    serverFlag.SetValue(mission, true);
                    Set(director, "_nextPerceptionAt", float.NegativeInfinity); Call(director, "UpdatePerceptionServer");
                    Check((float)Get(director, "_nextPerceptionAt") > float.NegativeInfinity,
                        "fixture: the director's perception pass must run past its server and initialized gate");
                }
                finally { serverFlag.SetValue(mission, wasServer); passMission = null; }
            }
            var findTarget = AccessTools.Method(original.GetType(), "TryFindCombatTarget");
            object[] targets = { null, null };
            bool Target(EnemyAI member) { targets[0] = null; targets[1] = null; return (bool)findTarget.Invoke(member, targets); }
            void Refresh() { Set(manifest, "_nextPlayerAssignments", -1f); Call(manifest, "RefreshPlayerAssignments"); }
            var assignments = (IDictionary)Get(manifest, "_playerAssignments");
            var trackers = (IDictionary)Get(manifest, "_playerTrackers");

            // #1293 R1 (b), the #314 locality rule as the Source field: a combat target is a row some
            // member's EYES wrote. A Told row - what a radio report or an adapter acquire writes - tells
            // the squad where the player is and never makes anybody fire-eligible. The same point seen by
            // another member is a target for a member with no sightline of his own (#874 S10.3; firing is
            // still gated by his own sight bit and lane), and a report never downgrades that sighting.
            var rifleman = soldiers[1];
            tableWorld = world;
            string reported = Tell(first, first.transform.position, true, soldiers[3]);
            bool toldTarget = Target(rifleman);
            Check(reported == "New" && (bool)Prop(rifleman, "IsAware") && !toldTarget && targets[0] == null,
                "#1293 R1 (b): a Told player row 7 m from a rifleman makes the squad aware but gives him no combat target, so he "
                + "has nothing to fire at; told=" + reported + ", target=" + toldTarget + ", source=" + Get(Row(first), "Source"));
            string sighted = See(soldiers[2], first);
            object seen = Row(first);
            bool sawTarget = Target(rifleman);
            Check(sawTarget && ReferenceEquals(targets[0], first) && !SeenBy(seen, rifleman),
                "#1293 R1 (b): the same point seen by another member's eyes is the rifleman's target with no sightline of his own; saw="
                + sighted + ", target=" + sawTarget + ", source=" + Get(seen, "Source"));
            Vector3 sightedAt = (Vector3)Get(seen, "Position");
            string downgrade = Tell(first, first.transform.position + Vector3.right * 3f, true, soldiers[3]);
            bool keptTarget = Target(rifleman);
            Check(downgrade == "None" && Get(seen, "Source").ToString() == "Saw" && SeenBy(seen, soldiers[2])
                && (Vector3)Get(seen, "Position") == sightedAt && keptTarget && ReferenceEquals(targets[0], first),
                "#1293 R1 (b): a report on a row a member's eyes hold does not downgrade it: it stays Saw, in that member's sight, "
                + "where it was seen, and still the rifleman's target; told=" + downgrade + ", source=" + Get(seen, "Source")
                + ", position=" + Get(seen, "Position") + ", target=" + keptTarget);
            tableWorld = null;
            Call(world, "Forget", Key(first));
            Debug.Log("PASS #1293 R1 (b): a Told player row is known to the squad and is nobody's target; the same point seen by "
                + "another member is a rifleman's target without his own sightline; a later report does not downgrade the sighting.");

            See(original, first); Refresh();
            Check(PlayerRows() == 1 && (ulong)trackers[10UL] == 101UL, "first reporter becomes assigned tracker; contacts=" + PlayerRows() + ", owners="
                + string.Join(",", trackers.Keys.Cast<object>().Select(k => k + ":" + trackers[k])) + ", members="
                + string.Join(",", soldiers.Select(s => Prop(s, "NetworkObjectId") + ":" + Call(manifest, "CanRespondToPlayer", s))));
            // #1293 R1: there is no radio report to deliver. One member's sighting is the squad's row.
            Check(assignments.Count == 4, "one member's sighting interrupts all four available member duties");
            tableWorld = world;
            Check((bool)Prop(soldiers[3], "IsAware") && !SeenBy(Row(first), soldiers[3]),
                "a distant member reads the same row, so knows the location, but holds no sight bit on it, so no visual fire eligibility");
            tableWorld = null;
            var goals = new List<Vector3>();
            foreach (var soldier in soldiers)
            {
                var order = PlanAndOrderFor(manifest, soldier);
                Check((bool)Prop(order, "IsPlayerResponse"), "response overrides ordinary duty");
                Vector3 point = (Vector3)Prop(order, "Destination");
                Check(goals.All(g => Vector3.Distance(g, point) >= 1.8f), "response destinations are separately reserved"); goals.Add(point);
                var path = new NavMeshPath();
                Check(NavMesh.CalculatePath(soldier.transform.position, point, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete,
                    "each response goal has a complete native route");
            }
            // #1018 S4 (design note F.3.2): one-argument re-point; the field names are unchanged.
            var planner = Prop(manifest, "Planner");
            var duties = (IDictionary)Get(planner, "_duties");
            var budget = Get(duties[101UL], "Budget"); float assignedAt = (float)Prop(budget, "AssignedAt");
            var contact = Row(first); Vector3 observed = (Vector3)Get(contact, "Position");
            // He moves indoors where nobody sees him: no write, and the pass keeps an eligible player.
            first.transform.position = new Vector3(700, -200, 700); first.isInsideFactory = true;
            Pass();
            Check(ReferenceEquals(Row(first), contact) && (Vector3)Get(contact, "Position") == observed && (bool)Get(contact, "Outside"),
                "hidden movement and a world change cannot alter evidence or erase identity");
            Lose(contact, 5f); Refresh();
            var tracking = PlanAndOrderFor(manifest, original);
            Check(Vector3.Distance((Vector3)Prop(tracking, "Destination"), observed) < .8f, "lost-contact tracker visits actual last observation");
            var assignment = assignments[101UL];
            original.agent.Warp((Vector3)Get(assignment, "Goal"));
            Set(assignment, "ArrivedAt", Time.time - 3f); Set(assignment, "NextPlan", -1f);
            tracking = PlanAndOrderFor(manifest, original);
            Check(Vector3.Distance((Vector3)Prop(tracking, "Destination"), observed) > 1.8f, "checking last sighting advances to another evidence-area frontier; goal=" + Prop(tracking, "Destination") + ", arrived=" + Get(assignment, "ArrivedAt") + ", time=" + Time.time);

            See(original, second); Refresh();
            Check(trackers.Count == 2 && (ulong)trackers[10UL] == 101UL && (ulong)trackers[20UL] != 101UL,
                "second player gets a distinct tracker without stealing the first");
            ulong secondOwner = (ulong)trackers[20UL]; Refresh();
            Check((ulong)trackers[20UL] == secondOwner, "repeated planning retains tracker ownership");
            original.isEnemyDead = true; Refresh();
            Check((ulong)trackers[10UL] != 101UL && (ulong)trackers[10UL] != (ulong)trackers[20UL],
                "tracker casualty transfers responsibility without duplicate ownership");
            original.isEnemyDead = false;
            // #1293 R1: the pass forgets a player who can no longer be known ([UAT][World] forgot entity=.. cause=..).
            ignored = 10; Pass(); Refresh();
            Check(Row(first) == null && Row(second) != null
                && !trackers.Contains(10UL), "ignore revokes only that player's knowledge and pursuit; firstRow="
                + (Row(first) != null ? Get(Row(first), "Source").ToString() : "none") + ", secondRow="
                + (Row(second) != null ? Get(Row(second), "Source").ToString() : "none") + ", trackers="
                + string.Join(",", trackers.Keys.Cast<object>().Select(k => k + ":" + trackers[k])));
            ignored = ulong.MaxValue;
            second.isPlayerDead = true; Pass(); Refresh();
            Check(PlayerRows() == 0 && assignments.Count == 0, "player death clears response ownership");
            second.isPlayerDead = false; first.isInsideFactory = false; first.transform.position = observed;
            See(original, first); Refresh();
            contact = Row(first);
            int originalSlot = Slot(original);
            Check((bool)Call(contact, "Announce", originalSlot), "a member's first sighting of a player is his discovery announcement");
            // #1293 R1: a response lasts while its row does, MemorySeconds (14 s) after the last contact; it
            // used to be raid-long (accepted: player search ends 14 s after the last contact).
            Lose(contact, memory - 1f); Pass(); Refresh();
            Check(ReferenceEquals(Row(first), contact) && assignments.Count > 0 && trackers.Contains(10UL),
                "a contact last seen inside the table's memory keeps its assigned search");
            Check((bool)Prop(PlanAndOrderFor(manifest, original), "IsPlayerResponse")
                && (float)Prop(budget, "AssignedAt") == assignedAt, "persistent search keeps the underlying duty budget for later resumption");
            string again = See(original, first);
            Check(again == "Reacquired", "a sighting of a player the squad remembers but nobody sees is a reacquisition, was " + again);
            Check(!(bool)Call(contact, "Announce", originalSlot), "reacquisition does not repeat first discovery announcement");
            Lose(contact, memory + 1f); Pass(); Refresh();
            Check(Row(first) == null && assignments.Count == 0 && !trackers.Contains(10UL)
                && !((IDictionary)Get(manifest, "_playerSearches")).Contains(10UL),
                "#1293 R1: the search ends when the row expires, " + memory + " s after the last contact; rows=" + PlayerRows()
                + ", assignments=" + assignments.Count);
            Check(!(bool)Prop(PlanAndOrderFor(manifest, original), "IsPlayerResponse") && (float)Prop(budget, "AssignedAt") == assignedAt,
                "the ended search resumes the retained duty with its original budget");
            string met = See(original, first); Refresh();
            contact = Row(first);
            Check(met == "New" && assignments.Count == 4, "a sighting after the row expired is a new contact and summons available crew again; saw="
                + met + ", assignments=" + assignments.Count);
            Check((bool)Call(contact, "Announce", originalSlot), "a player met again after his row expired is announced afresh");
            Lose(contact, 1f);
            Tell(first, new Vector3(100, -200, 105), false, soldiers[3]);
            Refresh();
            var crossWorld = PlanAndOrderFor(manifest, original);
            // #1305 G2 (R16): the cross-world response names the door's far side, its real goal; the leg crosses.
            Check((bool)Prop(crossWorld, "IsPlayerResponse") && !(bool)Prop(crossWorld, "TargetOutside")
                && (Vector3)Prop(crossWorld, "Destination") == (Vector3)Prop(director, "InsideMainEntrance"),
                "a reported interior transition routes through the entrance, to its inside side, without becoming an extraction order");
            // Failed response actions expire without forgetting the observed player.
            var blockedAssignment=assignments[101UL];
            Set(blockedAssignment,"HasGoal",false);Set(blockedAssignment,"NextPlan",-1f);
            Set(blockedAssignment,"Cover",false);Set(blockedAssignment,"WasVisible",false);
            Set(contact,"Outside",true);Set(blockedAssignment,"Outside",true);
            var searchState=((IDictionary)Get(manifest,"_playerSearches"))[10UL];
            Call(Get(searchState,"Checked"),"Add",0);Set(searchState,"RevisitAt",Time.time+90f);
            Set(manifest,"_outsideSearchNodes",Array.Empty<GameObject>());
            PlanAndOrderFor(manifest,original);
            Check(Get(duties[101UL],"Blocked").ToString()=="NoReachableCandidate","empty frontier reports blocked instead of a successful self-position goal");
            // #874 S4: the response ends on the motion monitor's stalled signal, not a budget clock.
            Call(planner,"NoteStalled",original,original.transform.position,Enum.Parse(assembly.GetType(ns+"BlacksitePathState",true),"Complete"));
            TickPlanner(manifest);
            Check(ReferenceEquals(Row(first), contact) && !(bool)Call(manifest,"HasPlayerResponse",original),
                "expired response yields its action while retaining the player identity");
            Set(manifest,"_outsideSearchNodes",nodes.ToArray());

            // #1271 S3b: backup is a post the squad releases as one. Inside the quiet window neither
            // guard is released, the arrived one included; past it both are, the unreachable one too.
            var called=Get(manifest,"_backupGuards");Call(called,"Add",102UL);Call(called,"Add",103UL);
            Set(manifest,"_backupPoint",soldiers[1].transform.position);Set(manifest,"_backupOutside",true);
            var blockedPosition=soldiers[2].transform.position;soldiers[2].transform.position=new Vector3(700,0,700);
            float quiet=(float)AccessTools.Field(assembly.GetType(ns+"BlacksiteResponsePolicy",true),"PostQuietSeconds").GetRawConstantValue();
            Set(manifest,"_backupLastThreat",Time.time-quiet+1f);
            Call(manifest,"TickGuardBackup");
            Check((bool)Call(manifest,"GuardCalledIn",102UL) && (bool)Call(manifest,"GuardCalledIn",103UL),
                "inside the post's quiet window neither guard is released, the arrived one included");
            Set(manifest,"_backupLastThreat",Time.time-quiet-1f);
            Call(manifest,"TickGuardBackup");
            Check(!(bool)Call(manifest,"GuardCalledIn",102UL) && !(bool)Call(manifest,"GuardCalledIn",103UL),
                "past the quiet window the squad releases the post, the unreachable guard included");
            soldiers[2].transform.position=blockedPosition;Call(called,"Clear");
            first.isPlayerControlled = false; Pass(); Refresh();
            Check(PlayerRows() == 0, "disconnect revokes remembered player");
            first.isPlayerControlled = true; See(original, first); Call(director, "Reset"); Call(manifest, "ClearDutyJobs");
            Check(((IEnumerable)Prop(world, "Rows")).Cast<object>().Count() == 0 && assignments.Count == 0 && trackers.Count == 0,
                "raid cleanup removes knowledge and all response reservations");
            Debug.Log("PASS built player knowledge (#1293 R1 table): Told rows never targets and never downgrade a sighting, one sighting is the squad's, observed-only locations, distinct native routes, checked frontiers, two stable trackers, casualty handoff, selective ignore, death/disconnect forgetting, search ending with the row's 14 s memory, reacquisition vs new contact, bounded search and retained duty.");
        }
        finally
        {
            tableWorld = null; passMission = null;
            ignoredField.SetValue(null, savedIgnore); ignoredPlayerField.SetValue(null, savedIgnorePlayer); resolvedField.SetValue(null, savedResolved);
            members.Clear(); members.Add(original); original.isEnemyDead = false;
            Call(manifest, "ClearDutyJobs"); Call(director, "Reset");
            foreach (var go in owned) UnityEngine.Object.DestroyImmediate(go);
            foreach (var method in patches) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            owned.Clear(); ignored = ulong.MaxValue;
        }
    }
}
