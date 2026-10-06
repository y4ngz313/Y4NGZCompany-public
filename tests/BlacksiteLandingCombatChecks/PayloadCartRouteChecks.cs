using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Production query, native physics and vanilla agent bake. Only the scene and entry points
// are supplied by the fixture; no route, collision or support decision is replaced.
public static class PayloadCartRouteChecks
{
    private const string Ns = "Y4NGZCompany.Contracts.Payload.";

    // Internal, not private: MineshaftOracleChecks puts the same query to its two-storey scene (#1262 P1).
    internal sealed class Query
    {
        private readonly MethodInfo prove;
        private readonly MethodInfo describe;
        private readonly MethodInfo proveLinkFree;
        private readonly MethodInfo contiguous;
        private readonly object scratch;
        internal Query(Assembly assembly)
        {
            Type route = assembly.GetType(Ns + "PayloadCartRoute", true);
            prove = AccessTools.Method(route, "Prove");
            describe = AccessTools.Method(route, "Describe");
            proveLinkFree = AccessTools.Method(route, "ProveLinkFree");
            contiguous = AccessTools.Method(route, "IsSurfaceContiguous");
            scratch = Activator.CreateInstance(assembly.GetType(Ns + "PayloadCartRouteScratch", true), true);
        }
        /// <summary>The pose every row proves from: the chassis faced away from the goal.</summary>
        internal static Quaternion Facing(Vector3 from, Vector3 goal)
        {
            Vector3 heading = Vector3.ProjectOnPlane(goal - from, Vector3.up);
            return Quaternion.LookRotation(-heading.normalized, Vector3.up);
        }
        internal bool Prove(Vector3 from, Vector3 goal, out string refusal)
            => Prove(from, Facing(from, goal), goal, out refusal);
        /// <summary>#1271 D1: the same proof from a given chassis pose (a placed cart's own yaw).</summary>
        internal bool Prove(Vector3 from, Quaternion rotation, Vector3 goal, out string refusal)
        {
            object[] args = { from, rotation, goal,
                NavMesh.AllAreas, scratch, null, null };
            bool result = (bool)prove.Invoke(null, args);
            refusal = (string)args[6];
            return result;
        }
        /// <summary>
        /// #1262 P1: the route half alone (the oracle's link-free path on the cart mask), with no
        /// footprint, so a row can judge which way the path goes apart from whether the chassis fits it.
        /// </summary>
        internal bool ProveLinkFree(Vector3 from, Vector3 goal, out string refusal)
        {
            object[] args = { from, goal, NavMesh.AllAreas, scratch, null };
            bool result = (bool)proveLinkFree.Invoke(null, args);
            refusal = (string)args[4];
            return result;
        }
        /// <summary>The last proof's corners, cart pose first, copied out of the scratch.</summary>
        internal Vector3[] Corners()
        {
            int count = (int)ScratchField("CornerCount").GetValue(scratch);
            var corners = new Vector3[count];
            Array.Copy((Vector3[])ScratchField("Corners").GetValue(scratch), corners, count);
            return corners;
        }
        /// <summary>#1262 P1: where the last proof's footprint ended (the goal, or the car landing).</summary>
        internal Vector3 WalkGoal => (Vector3)ScratchField("WalkGoal").GetValue(scratch);
        /// <summary>Where the last refusal was measured and what refused it; diagnostics only.</summary>
        internal string Where()
        {
            var at = (Vector3)ScratchField("RefusedAt").GetValue(scratch);
            var blocker = ScratchField("Blocker").GetValue(scratch) as Collider;
            return "at " + at.ToString("F2") + (blocker != null ? " blocker=" + blocker.name : "");
        }
        /// <summary>Where the last refusal was measured (a <c>link</c>'s near corner).</summary>
        internal Vector3 RefusedAt => (Vector3)ScratchField("RefusedAt").GetValue(scratch);
        /// <summary>#1283: a <c>link</c> refusal's far corner and where the forward surface ray from the near one stopped.</summary>
        internal Vector3 RefusedTo => (Vector3)ScratchField("RefusedTo").GetValue(scratch);
        internal Vector3 RefusedHit => (Vector3)ScratchField("RefusedHit").GetValue(scratch);
        /// <summary>The name of what refused the last proof, or null.</summary>
        internal string BlockerName
        {
            get
            {
                var blocker = ScratchField("Blocker").GetValue(scratch) as Collider;
                return blocker != null ? blocker.name : null;
            }
        }
        /// <summary>#1271 D1: the production diagnostic line for the last refusal (PayloadCartRoute.Describe).</summary>
        internal string Describe(string refusal) => (string)describe.Invoke(null, new object[] { refusal, scratch });
        /// <summary>The production surface test between two corners, on every area.</summary>
        internal bool Contiguous(Vector3 a, Vector3 b)
            => (bool)contiguous.Invoke(null, new object[] { a, b, NavMesh.AllAreas });
        private FieldInfo ScratchField(string name)
        {
            FieldInfo field = AccessTools.Field(scratch.GetType(), name);
            Check(field != null, "PayloadCartRouteScratch." + name + " is gone");
            return field;
        }
    }

    /// <summary>#1262 P1: the one area the cart's mask leaves out of the caller's (Unity's Jump).</summary>
    internal static int JumpArea(Assembly assembly)
    {
        FieldInfo field = AccessTools.Field(assembly.GetType(Ns + "PayloadCartRoute", true), "JumpArea");
        Check(field != null, "#1262 P1: PayloadCartRoute.JumpArea names the area the cart mask leaves out");
        return (int)field.GetRawConstantValue();
    }

    private static float Length(IList<Vector3> corners)
    {
        float metres = 0f;
        for (int i = 1; i < corners.Count; i++) metres += Vector3.Distance(corners[i - 1], corners[i]);
        return metres;
    }

    private static void Check(bool value, string reason)
    {
        if (!value) throw new Exception("#1219 D " + reason);
    }

    private static GameObject Box(GameObject parent, string name, Vector3 position, Vector3 size)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.layer = 8;
        box.transform.SetParent(parent.transform);
        box.transform.position = position;
        box.transform.localScale = size;
        return box;
    }

    public static void RunCorridors(Assembly assembly)
    {
        var root = new GameObject("CartRouteCorridors");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        try
        {
            Box(root, "Floor", new Vector3(0, -.25f, 0), new Vector3(12, .5f, 24));
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
                NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentSlope = 55.9f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(Vector3.zero, new Vector3(20, 10, 30)), Vector3.zero, Quaternion.identity);
            Check(data != null, "corridor bake returned no data");
            mesh = NavMesh.AddNavMeshData(data);
            var query = new Query(assembly);
            Vector3 from = new Vector3(0, 0, -7), goal = new Vector3(0, 0, 7);
            Check(query.Prove(from, goal, out string clearReason), "clear room refused " + clearReason);
            Debug.Log("PASS CartRoutes/ClearRoom: accepted link-free route");

            // The walking bake cannot see this barrier. A cart can still go round its east end;
            // rejecting the direct line must not reject that physically supported detour.
            var detourBarrier = Box(root, "UnbakedBarrier", new Vector3(-2.5f, 1.5f, 0),
                new Vector3(7, 3, .3f));
            Physics.SyncTransforms();
            Check(query.Prove(from, goal, out string detourReason),
                "unbaked barrier's clear detour refused: " + detourReason);
            Debug.Log("PASS CartRoutes/UnbakedBarrierDetour: accepted supported route around unbaked seven-metre barrier");
            Object.DestroyImmediate(detourBarrier);
            Physics.SyncTransforms();

            // The old one-metre terminal allowance stopped the chassis before this barrier.
            // A complete walking route still exists, but the goal footprint is obstructed.
            var goalBarrier = Box(root, "BlockedGoal", goal + new Vector3(0, 1, .1f),
                new Vector3(12, 2, .1f));
            Physics.SyncTransforms();
            var goalWalking = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, goalWalking)
                && goalWalking.status == NavMeshPathStatus.PathComplete,
                "blocked-goal fixture needs a complete walking path");
            Check(!query.Prove(from, goal, out string goalReason),
                "terminal approach bypassed chassis proof: " + goalReason);
            Debug.Log("PASS CartRoutes/BlockedGoal: rejected reason=" + goalReason);
            Object.DestroyImmediate(goalBarrier);
            Physics.SyncTransforms();

            // The doorway is deliberately added after the bake, as a dynamic obstruction.
            // The walking path remains complete, so only the cart corridor proof can reject it.
            Vector3 size = (Vector3)AccessTools.PropertyGetter(
                assembly.GetType(Ns + "PayloadCartController", true), "SpawnClearanceSize").Invoke(null, null);
            float doorwayWidth = size.x * .8f;
            float wallWidth = (12f - doorwayWidth) * .5f;
            Box(root, "DoorLeft", new Vector3(-(doorwayWidth + wallWidth) * .5f, 1.5f, 0), new Vector3(wallWidth, 3, .4f));
            Box(root, "DoorRight", new Vector3((doorwayWidth + wallWidth) * .5f, 1.5f, 0), new Vector3(wallWidth, 3, .4f));
            Physics.SyncTransforms();
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking)
                && walking.status == NavMeshPathStatus.PathComplete, "door fixture needs a complete walking path");
            Check(!query.Prove(from, goal, out string doorReason)
                && doorReason != null && doorReason.StartsWith("noCartRoute:", StringComparison.Ordinal),
                "narrow doorway accepted or missing refusal: " + doorReason);
            Debug.Log("PASS CartRoutes/NarrowDoorway: rejected reason=" + doorReason
                + ", doorway=" + doorwayWidth.ToString("0.00") + ", cartWidth=" + size.x.ToString("0.00"));

            // Being near the goal cannot make an overlapped chassis a proven route.
            Box(root, "BlockedStart", from + Vector3.up, new Vector3(1, 2, 1));
            Physics.SyncTransforms();
            Check(!query.Prove(from, from + Vector3.forward * .2f, out string nearReason),
                "short route bypassed chassis proof: " + nearReason);
            Debug.Log("PASS CartRoutes/BlockedStartNearGoal: rejected reason=" + nearReason);
        }
        finally
        {
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
        RunTinyGap(assembly);
        RunBentCorridor(assembly);
        // #1271 D1, #1305 C1 (D6): the Payload spawn always places a cart. #1305 H2 (R22): the haul's own
        // oracle, Prove to the main door, gates every ranked pose; only the main-entrance last resort may be unproved.
        // Each spawn row runs on its own, so one row's failure does not hide the next one's; the
        // group fails after all of them.
        var spawnFailures = new List<string>();
        void SpawnRow(string name, Action<Assembly> row)
        {
            try { row(assembly); }
            catch (Exception e)
            {
                Exception cause = e is TargetInvocationException wrapped && wrapped.InnerException != null ? wrapped.InnerException : e;
                spawnFailures.Add("FAIL CartRoutes/" + name + ": " + cause.Message);
                Debug.Log(spawnFailures[spawnFailures.Count - 1]);
            }
        }
        SpawnRow("VowRound1", RunVowRound1);
        SpawnRow("TitanRound1", RunTitanRound1);
        SpawnRow("Level1FlowRound1", a => RunLevel1FlowSpawn(a, false));
        SpawnRow("AllRoutesRefused", a => RunLevel1FlowSpawn(a, true));
        SpawnRow("NoFitAnywhere", a => RunNoFit(a, false));
        SpawnRow("NoFitEvenAtTheDoor", a => RunNoFit(a, true));
        SpawnRow("PastTheTileCap", RunPastTheTileCap);
        SpawnRow("MarchRound2Band", RunMarchRound2Band);
        SpawnRow("VowLibraryProofGate", RunVowLibraryProofGate);
        // #1271 D1 (InteriorAnchorService): a tall tile's probe reaches its floor, and the tile an
        // entrance anchor stands in is reachable by definition.
        RunTallTileProbeSnap();
        RunEntranceTileReachable();
        Check(spawnFailures.Count == 0, spawnFailures.Count + " spawn row(s) failed: " + string.Join(" | ", spawnFailures));
    }

    private static void RunBentCorridor(Assembly assembly)
    {
        var root = new GameObject("CartRouteBentCorridor");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        try
        {
            // Four-metre-wide L: the inner wall forces a real nav corner, with ample cart
            // turning room. Walls participate in both the bake and the chassis physics.
            Box(root, "HorizontalFloor", new Vector3(60, -.25f, 0), new Vector3(12, .5f, 4));
            Box(root, "VerticalFloor", new Vector3(64, -.25f, 4), new Vector3(4, .5f, 12));
            Box(root, "BottomWall", new Vector3(60, 1.5f, -2.2f), new Vector3(12.4f, 3, .4f));
            Box(root, "LeftWall", new Vector3(53.8f, 1.5f, 0), new Vector3(.4f, 3, 4));
            Box(root, "InnerHorizontalWall", new Vector3(58, 1.5f, 2.2f), new Vector3(8, 3, .4f));
            Box(root, "InnerVerticalWall", new Vector3(61.8f, 1.5f, 6), new Vector3(.4f, 3, 8));
            Box(root, "RightWall", new Vector3(66.2f, 1.5f, 4), new Vector3(.4f, 3, 12.4f));
            Box(root, "EndWall", new Vector3(64, 1.5f, 10.2f), new Vector3(4.4f, 3, .4f));
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
                NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentSlope = 55.9f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(60, 0, 4), new Vector3(20, 10, 20)), Vector3.zero, Quaternion.identity);
            Check(data != null, "bent corridor bake returned no data");
            mesh = NavMesh.AddNavMeshData(data);
            Vector3 from = new Vector3(56, 0, 0), goal = new Vector3(64, 0, 8);
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking)
                && walking.status == NavMeshPathStatus.PathComplete
                && walking.corners.Length > 2 && NavMesh.Raycast(from, goal, out _, NavMesh.AllAreas),
                "bent corridor must force a complete walking route around an actual corner");
            Check(new Query(assembly).Prove(from, goal, out string refusal),
                "wide bent cart corridor refused: " + refusal);
            Debug.Log("PASS CartRoutes/WideBentCorridor: accepted four-metre L around baked wall");
        }
        finally
        {
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
    }

    private static void RunTinyGap(Assembly assembly)
    {
        var root = new GameObject("CartRouteTinyGap");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        try
        {
            Box(root, "LeftFloor", new Vector3(28.95f, -.25f, 0), new Vector3(2, .5f, 4));
            Box(root, "RightFloor", new Vector3(31.05f, -.25f, 0), new Vector3(2, .5f, 4));
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
                NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .01f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .005f;
            settings.minRegionArea = .01f;
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(30, 0, 0), new Vector3(6, 4, 6)), Vector3.zero, Quaternion.identity);
            Check(data != null, "tiny-gap bake returned no data");
            mesh = NavMesh.AddNavMeshData(data);
            Check(NavMesh.SamplePosition(new Vector3(29.95f, 0, 0), out NavMeshHit left, .1f, NavMesh.AllAreas),
                "tiny-gap left edge missing");
            Check(NavMesh.SamplePosition(new Vector3(30.05f, 0, 0), out NavMeshHit right, .1f, NavMesh.AllAreas),
                "tiny-gap right edge missing");
            float span = Vector3.Distance(left.position, right.position);
            Check(span > 0f && span < .2f && NavMesh.Raycast(left.position, right.position, out _, NavMesh.AllAreas),
                "fixture must have a real disconnected surface gap below 0.2m, span=" + span);
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = left.position, endPosition = right.position,
                agentTypeID = settings.agentTypeID, bidirectional = true, costModifier = -1f
            });
            Check(link.valid, "tiny-gap link was not added");
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(left.position, right.position, NavMesh.AllAreas, walking)
                && walking.status == NavMeshPathStatus.PathComplete, "tiny-gap link must complete the walking route");
            var contiguous = AccessTools.Method(assembly.GetType(Ns + "PayloadCartRoute", true), "IsSurfaceContiguous");
            Check(!(bool)contiguous.Invoke(null, new object[] { left.position, right.position, NavMesh.AllAreas }),
                "short disconnected link accepted as contiguous surface");
            Debug.Log("PASS CartRoutes/TinyGap: rejected disconnected link, span=" + span.ToString("0.000"));
        }
        finally
        {
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
    }

    // #1262 P1, the Facility's shape (2026-09-29, Vow: 4 of 5 spawn candidates refused
    // noCartRoute:link). With NavMesh.AllAreas the shortest path takes a vanilla tile's Jump link
    // even where a link-free detour of real floor exists, and the link check then refuses a cart
    // that could have gone round. Here a start floor and a goal floor face each other across a 3 m
    // pit. ONE authored link on Unity's Jump area bridges it and is the shortest path. The pit's far
    // end is walled, and a 3.6 m passage past that wall is the detour, 15 m longer. The pit walls are
    // baked, as RunBentCorridor's are, so the detour turns round a wall corner and not over a drop.
    private static readonly Vector3 LinkDetourOrigin = new Vector3(120f, 0f, 0f);
    private const float PitHalfWidth = 1.5f, PitNearZ = -2f, PitFarZ = 10f;

    // Whether any corner, or any point of a leg between two corners, lies over the pit.
    private static bool OverPit(IList<Vector3> corners)
    {
        bool Inside(Vector3 point)
        {
            Vector3 local = point - LinkDetourOrigin;
            return local.x > -PitHalfWidth && local.x < PitHalfWidth && local.z > PitNearZ && local.z < PitFarZ;
        }
        for (int i = 0; i < corners.Count; i++)
        {
            if (Inside(corners[i])) return true;
            if (i == 0) continue;
            int steps = Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i]) / .1f);
            for (int k = 1; k < steps; k++)
                if (Inside(Vector3.Lerp(corners[i - 1], corners[i], k / (float)steps))) return true;
        }
        return false;
    }

    public static void RunLinkDetour(Assembly assembly)
    {
        Vector3 o = LinkDetourOrigin;
        var root = new GameObject("CartRouteLinkDetour");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .35f;
        settings.agentHeight = 1f;
        settings.agentSlope = 55.9f;
        settings.agentClimb = .8f;
        settings.minRegionArea = 2f;
        void Bake()
        {
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
                NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(o + new Vector3(0f, 0f, 6f), new Vector3(24f, 10f, 20f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "link-detour bake returned no data");
            mesh = NavMesh.AddNavMeshData(data);
        }
        try
        {
            // The pit is x -1.5..1.5, z -2..10 with no floor under it. Its two long sides from z 2
            // and its far end are walled; the passage past the end wall is z 10.4..14.
            Box(root, "StartFloor", o + new Vector3(-5.75f, -.25f, 6f), new Vector3(8.5f, .5f, 16f));
            Box(root, "GoalFloor", o + new Vector3(5.75f, -.25f, 6f), new Vector3(8.5f, .5f, 16f));
            Box(root, "PassageFloor", o + new Vector3(0f, -.25f, 12f), new Vector3(3.2f, .5f, 4f));
            Box(root, "PitWallWest", o + new Vector3(-1.7f, 1.5f, 6.2f), new Vector3(.4f, 3f, 8.4f));
            Box(root, "PitWallEast", o + new Vector3(1.7f, 1.5f, 6.2f), new Vector3(.4f, 3f, 8.4f));
            Box(root, "PitWallEnd", o + new Vector3(0f, 1.5f, 10.2f), new Vector3(3.8f, 3f, .4f));
            Bake();
            Vector3 from = o + new Vector3(-6f, 0f, 0f), goal = o + new Vector3(6f, 0f, 0f);
            Check(NavMesh.SamplePosition(o + new Vector3(-1.6f, 0f, 0f), out NavMeshHit west, 1f, NavMesh.AllAreas),
                "link-detour west pit edge missing");
            Check(NavMesh.SamplePosition(o + new Vector3(1.6f, 0f, 0f), out NavMeshHit east, 1f, NavMesh.AllAreas),
                "link-detour east pit edge missing");
            float span = Vector3.Distance(west.position, east.position);
            Check(span >= 3f && NavMesh.Raycast(west.position, east.position, out _, NavMesh.AllAreas),
                "the pit must be a real disconnected surface gap of at least 3 m, span=" + span);
            int jump = JumpArea(assembly);
            Check(jump == 2 && NavMesh.GetAreaFromName("Jump") == jump,
                "#1262 P1: the cart mask leaves out Unity's built-in Jump area (2), saw JumpArea=" + jump
                + ", Jump=" + NavMesh.GetAreaFromName("Jump"));
            NavMeshLinkInstance Link(int area)
            {
                var added = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = west.position, endPosition = east.position, agentTypeID = settings.agentTypeID,
                    bidirectional = true, costModifier = -1f, area = area
                });
                Check(added.valid, "the pit's area-" + area + " link was not added");
                return added;
            }

            // (a) The detour stands: every-area walking takes the Jump link, the cart goes round.
            link = Link(jump);
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking)
                && walking.status == NavMeshPathStatus.PathComplete && OverPit(walking.corners),
                "the scene's premise: on every area the shortest walking path takes the Jump link over the pit");
            float pitCrossing = Length(walking.corners);
            var query = new Query(assembly);
            Check(query.Prove(from, goal, out string detourRefusal),
                "#1262 P1: the cart mask leaves the Jump link out and the link-free detour is proven; refused "
                + detourRefusal + " " + query.Where());
            Vector3[] corners = query.Corners();
            Check(corners.Length >= 2, "the proven detour has corners, saw " + corners.Length);
            string cornerList = string.Join(" ", corners.Select(corner => (corner - o).ToString("F1")));
            for (int i = 1; i < corners.Length; i++)
                Check(query.Contiguous(corners[i - 1], corners[i]),
                    "proven corners " + (i - 1) + "-" + i + " are not joined by surface: " + cornerList);
            Check(!OverPit(corners), "a proven corner or leg lies over the pit: " + cornerList);
            float detour = Length(corners);
            Check(detour > pitCrossing && detour - pitCrossing >= 12f,
                "the proven route is the detour, at least 12 m longer than the pit crossing: detour="
                + detour.ToString("0.00") + "m, crossing=" + pitCrossing.ToString("0.00") + "m, local=[" + cornerList + "]");
            Debug.Log("PASS CartRoutes/LinkDetour: accepted link-free detour, corners=" + corners.Length
                + ", detour=" + detour.ToString("0.00") + "m, pitCrossing=" + pitCrossing.ToString("0.00")
                + "m (the every-area walking path takes the Jump link), span=" + span.ToString("0.00")
                + ", local=[" + cornerList + "]");

            // (b) Wall the passage off with a box the bake sees and rebake: the Jump link is now the
            // only way between the floors, and it is outside the cart's mask.
            NavMesh.RemoveLink(link);
            Box(root, "DetourWall", o + new Vector3(0f, 1.5f, 12.45f), new Vector3(5f, 3f, 4.1f));
            Bake();
            link = Link(jump);
            int cartMask = NavMesh.AllAreas & ~(1 << jump);
            var masked = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking)
                && walking.status == NavMeshPathStatus.PathComplete && OverPit(walking.corners),
                "with the passage walled, the walking path still crosses by the Jump link");
            bool maskedFound = NavMesh.CalculatePath(from, goal, cartMask, masked);
            Check(!maskedFound || masked.status != NavMeshPathStatus.PathComplete,
                "with the passage walled, the cart's mask (no Jump) has no complete path, saw " + masked.status);
            Check(!query.Prove(from, goal, out string onlyRefusal) && onlyRefusal == "noCartRoute:path",
                "#1262 P1: with the Jump link the only route, the cart has no path: " + onlyRefusal + " " + query.Where());
            Debug.Log("PASS CartRoutes/LinkOnly: rejected reason=" + onlyRefusal + ", link area=" + jump
                + " (outside the cart mask), walking=PathComplete over the link, cartMask="
                + (maskedFound ? masked.status.ToString() : "none"));

            // (c) The same pit with its link on the walkable area: inside the cart's mask, and still
            // refused for what it is, two corners with no surface between them.
            NavMesh.RemoveLink(link);
            link = Link(0);
            Check(NavMesh.CalculatePath(from, goal, cartMask, masked)
                && masked.status == NavMeshPathStatus.PathComplete && OverPit(masked.corners),
                "a walkable-area link joins the floors inside the cart's mask");
            Check(!query.Prove(from, goal, out string walkableRefusal) && walkableRefusal == "noCartRoute:link",
                "#1262 P1: a walkable-area link is still refused as a surface gap: " + walkableRefusal + " " + query.Where());
            Debug.Log("PASS CartRoutes/WalkableLink: rejected reason=" + walkableRefusal
                + ", link area=0 (inside the cart mask), span=" + span.ToString("0.00") + ", surface=disconnected");
        }
        finally
        {
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
    }

    // #1262 P1: the cart's mask leaves Unity's Jump area out. On LargeForkTileB (19 of its 25 links on
    // Jump, 6 on the walkable area) a pit link on Jump is therefore never a way the cart can go: the
    // route half either finds no cart path (`path`) or a link-free route round the pit that never
    // takes it. Whether the chassis then fits that route is the footprint's own verdict (on the real
    // tile the walkway round the pit refuses `sweep` against a rail), never `link`. A pit link on the
    // walkable area is inside the mask and is still caught by what it is (`link`).
    public static void RunPitLinks(Assembly assembly, GameObject tile)
    {
        var query = new Query(assembly);
        int jump = JumpArea(assembly);
        var walking = new NavMeshPath();
        int rows = 0;
        foreach (var link in tile.GetComponentsInChildren<OffMeshLink>()
            .Where(link => link.startTransform != null && link.endTransform != null)
            .OrderBy(link => link.name, StringComparer.Ordinal))
        {
            Vector3 start = link.startTransform.position, end = link.endTransform.position;
            if (Mathf.Abs(start.y - end.y) > .5f || Vector3.Distance(start, end) < 3f) continue;
            if (!NavMesh.SamplePosition(start, out NavMeshHit startHit, 1f, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(end, out NavMeshHit endHit, 1f, NavMesh.AllAreas)) continue;
            start = startHit.position; end = endHit.position;
            if (!NavMesh.CalculatePath(start, end, NavMesh.AllAreas, walking)
                || walking.status != NavMeshPathStatus.PathComplete
                || !NavMesh.Raycast(start, end, out _, NavMesh.AllAreas)) continue;
            string outcome;
            if (link.area == jump)
            {
                bool routed = query.ProveLinkFree(start, end, out string routeRefusal);
                if (routed)
                {
                    Vector3[] corners = query.Corners();
                    for (int i = 1; i < corners.Length; i++)
                    {
                        Vector3 a = corners[i - 1], b = corners[i];
                        bool crosses = (Vector3.Distance(a, start) < 1f && Vector3.Distance(b, end) < 1f)
                            || (Vector3.Distance(a, end) < 1f && Vector3.Distance(b, start) < 1f);
                        Check(!crosses, "LargeForkTileB Jump-area pit link " + link.name + " was taken by the cart route, corners "
                            + (i - 1) + "-" + i + ": " + a.ToString("F2") + " -> " + b.ToString("F2"));
                        Check(query.Contiguous(a, b), "LargeForkTileB Jump-area pit link " + link.name + ": route corners "
                            + (i - 1) + "-" + i + " are not joined by surface: " + a.ToString("F2") + " -> " + b.ToString("F2"));
                    }
                    outcome = "route round the pit, corners=" + corners.Length + ", length=" + Length(corners).ToString("0.00") + "m";
                }
                else
                {
                    Check(routeRefusal == "noCartRoute:path", "LargeForkTileB Jump-area pit link " + link.name
                        + ": outside the cart mask the route half must refuse path or route round it, saw " + routeRefusal + " " + query.Where());
                    outcome = "route rejected reason=" + routeRefusal;
                }
                bool proven = query.Prove(start, end, out string refusal);
                Check(proven || refusal != "noCartRoute:link", "LargeForkTileB Jump-area pit link " + link.name
                    + " is outside the cart mask, so the full proof can never refuse it as a link, saw " + refusal + " " + query.Where());
                outcome += ", footprint=" + (proven ? "accepted" : refusal + " " + query.Where());
            }
            else
            {
                bool proven = query.Prove(start, end, out string refusal);
                Check(!proven && refusal == "noCartRoute:link", "LargeForkTileB walkable-area pit link " + link.name
                    + " accepted or wrong refusal: " + refusal + " " + query.Where());
                outcome = "rejected reason=" + refusal;
            }
            rows++;
            Debug.Log("PASS CartRoutes/LargeForkTileB: " + outcome + ", link=" + link.name + ", area=" + link.area
                + ", span=" + Vector3.Distance(start, end).ToString("0.00") + ", walking=PathComplete, surface=disconnected");
        }
        Check(rows > 0, "LargeForkTileB has no proven flat pit link; cannot claim the playtest mechanism");
    }

    // =========================================================================================
    // #1271 D1, #1305 C1 (D6), #1305 H2 (R22): the Payload spawn. The cart always spawns, and the route
    // proof is a gate. Every fitted pose is ranked by a NavMesh walk from the main
    // door: Walkable poses first, then poses at least PayloadCartPlacer.MinEntranceWalkMeters of walk
    // out, then (#1305 D18) the 60-120 m walk band, past it, short of it; inside each band rooms before
    // transit tiles, then the walk nearest 90 m first. A tile's best fitted rectangle is put to the
    // pusher's stand, then to the haul's own oracle, PayloadCartRoute.Prove to the main door, whose
    // sweep is the one clearance test: a refusal at the standing pose burns the rectangle and the tile
    // refits; any other refusal spends the tile. Every ranked tile is proved, with no cap, and the
    // first proved pose that wins its claim is placed, else the main-entrance room's proved pose; past those, the last
    // resort is the main-entrance room's first fitted rectangle (entrance-room), else a measured floor
    // point in it (entrance-floor), the only pose that may spawn unproved.
    // Each tile below is a GameObject with a DunGen.Tile whose bounds are its renderers' (the root
    // stays at the world origin, so the local override is the world box), named so
    // TileRoomClassifierRuntime reads it as a room or a hallway. The scenes are layer 8 boxes baked
    // with RunCorridors' vanilla agent. The placer's grid and gates and the anchor probes read
    // StartOfRound's physics mask, which BlacksiteParityChecks.Run sets for the group (1107298561, the
    // vanilla collidersAndRoomMaskAndDefault).
    // =========================================================================================

    private static DunGen.Tile NewTile(GameObject scene, string name)
    {
        var root = new GameObject(name);
        root.transform.SetParent(scene.transform, false);
        return root.AddComponent<DunGen.Tile>();
    }

    private static void Seal(DunGen.Tile tile)
    {
        var renderers = tile.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        tile.OverrideAutomaticTileBounds = true;
        tile.TileBoundsOverride = bounds;
        tile.RecalculateBounds();
    }

    /// <summary>A layer 8 box over the given ranges, local to <paramref name="origin"/>.</summary>
    private static GameObject Span(GameObject parent, string name, Vector3 origin,
        float x0, float x1, float y0, float y1, float z0, float z1)
        => Box(parent, name, origin + new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f),
            new Vector3(x1 - x0, y1 - y0, z1 - z0));

    private static NavMeshDataInstance BakeAgent(GameObject root, Bounds bounds, out NavMeshData data, out int agentTypeID)
    {
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
            NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .35f;
        settings.agentHeight = 1f;
        settings.agentSlope = 55.9f;
        settings.agentClimb = .8f;
        settings.minRegionArea = 2f;
        agentTypeID = settings.agentTypeID;
        data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        Check(data != null, root.name + " bake returned no data");
        return NavMesh.AddNavMeshData(data);
    }

    /// <summary>InteriorAnchorService's path question: both ends sampled 12 m onto the mesh, a complete path.</summary>
    private static bool CompletePath(Vector3 from, Vector3 to, out float metres)
    {
        metres = 0f;
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 12f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(to, out NavMeshHit end, 12f, NavMesh.AllAreas)) return false;
        var path = new NavMeshPath();
        if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path)
            || path.status != NavMeshPathStatus.PathComplete) return false;
        metres = Length(path.corners);
        return true;
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private static string GateMask() => StartOfRound.Instance != null
        ? StartOfRound.Instance.collidersAndRoomMaskAndDefault + " (StartOfRound)"
        : Physics.DefaultRaycastLayers + " (Physics.DefaultRaycastLayers, no StartOfRound)";

    /// <summary>PayloadContract.SpawnVerticalOffset: the lift from the placed floor point to the spawned root.</summary>
    private static float SpawnLift(Assembly assembly)
        => (float)AccessTools.Field(assembly.GetType(Ns + "PayloadContract", true), "SpawnVerticalOffset").GetRawConstantValue();

    /// <summary>
    /// #1271 D1: PayloadCartPlacer's one-call seam, ResolveForTiles (the budgeted path's candidate
    /// collect, clearance scan, ranking, pusher check, route proof, claim and main-entrance last
    /// resort, run to completion), and its result, by reflection. #1305 E1: members newer than the
    /// base (RankedScans and the placement's route fields) resolve at first use, so the rows that
    /// read only older members also run against the base placer.
    /// </summary>
    private sealed class Placer
    {
        private readonly Type placer;
        private readonly Type placement;
        private readonly MethodInfo resolve;
        private readonly MethodInfo release;
        private readonly MethodInfo mainDoor;
        private MethodInfo ranked;
        private Type scan;
        internal readonly float MinEntranceWalk;
        internal Placer(Assembly assembly)
        {
            placer = assembly.GetType(Ns + "PayloadCartPlacer", true);
            placement = assembly.GetType(Ns + "PayloadCartPlacement", true);
            resolve = AccessTools.Method(placer, "ResolveForTiles");
            release = AccessTools.Method(placer, "ReleaseReservation");
            FieldInfo minimum = AccessTools.Field(placer, "MinEntranceWalkMeters");
            Check(resolve != null && release != null && minimum != null,
                "#1271 D1: PayloadCartPlacer's ResolveForTiles seam or MinEntranceWalkMeters is gone");
            MinEntranceWalk = (float)minimum.GetRawConstantValue();
            // #1283: the main door is the squad's own insideMain resolver.
            mainDoor = AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations._Shared.MoonEscalationState", true),
                "FindInsideMainEntrancePosition");
            Check(mainDoor != null, "#1283: MoonEscalationState.FindInsideMainEntrancePosition, the main door, is gone");
        }
        /// <summary>
        /// #1305 C1 (D6): the reserved placement, never null. Parameters past the tiles and the
        /// entrances, if the seam has any, get their defaults, so the same rows also run against a
        /// placer whose seam still carries out parameters and read its null as their own failure.
        /// </summary>
        internal object Resolve(List<DunGen.Tile> tiles, List<Vector3> entrances)
        {
            ParameterInfo[] parameters = resolve.GetParameters();
            var args = new object[parameters.Length];
            args[0] = tiles;
            args[1] = entrances;
            for (int i = 2; i < args.Length; i++)
            {
                Type type = parameters[i].ParameterType.IsByRef ? parameters[i].ParameterType.GetElementType() : parameters[i].ParameterType;
                args[i] = type.IsValueType ? Activator.CreateInstance(type) : null;
            }
            return resolve.Invoke(null, args);
        }
        /// <summary>#1283: the main door, MoonEscalationState.FindInsideMainEntrancePosition (the squad's insideMain).</summary>
        internal Vector3 MainDoor() => (Vector3)mainDoor.Invoke(null, null);
        internal void Release(object placed) => release.Invoke(null, new[] { placed });
        internal T Read<T>(object placed, string field)
        {
            FieldInfo info = AccessTools.Field(placement, field);
            Check(info != null, "PayloadCartPlacement." + field + " is gone");
            return (T)info.GetValue(placed);
        }
        /// <summary>
        /// #1305 E1: the placement's own order (RankedScans), one entry per scanned tile: tile, main-door
        /// walk to its fitted pose, room, and whether that walk was complete.
        /// </summary>
        internal List<(string Name, float Walk, bool Room, bool Walkable)> Order(List<DunGen.Tile> tiles, List<Vector3> entrances)
        {
            if (ranked == null)
            {
                ranked = AccessTools.Method(placer, "RankedScans");
                scan = placer.GetNestedType("TileScan", BindingFlags.NonPublic);
                Check(ranked != null && scan != null, "#1305 E1 (R13): PayloadCartPlacer.RankedScans, the placement's own order, is gone");
            }
            var order = new List<(string Name, float Walk, bool Room, bool Walkable)>();
            foreach (object entry in (IList)ranked.Invoke(null, new object[] { tiles, entrances }))
            {
                object grid = AccessTools.Field(scan, "Grid").GetValue(entry);
                order.Add((((DunGen.Tile)AccessTools.Field(grid.GetType(), "Tile").GetValue(grid)).name,
                    (float)AccessTools.Field(scan, "EntranceDistance").GetValue(entry),
                    (bool)AccessTools.Field(scan, "IsRoom").GetValue(entry),
                    (bool)AccessTools.Field(scan, "Walkable").GetValue(entry)));
            }
            return order;
        }
    }

    /// <summary>#1271 D1: InteriorAnchorService's tile verdicts (Y4NGZCore), by reflection.</summary>
    private static class Anchors
    {
        private static readonly Type Service =
            Type.GetType("Y4NGZCompany.Facility.Interior.InteriorAnchorService, Y4NGZCore", true);
        internal static void Reset() => AccessTools.Method(Service, "ResetRunState").Invoke(null, null);
        internal static bool Reachable(DunGen.Tile tile, List<Vector3> entrances)
            => (bool)AccessTools.Method(Service, "IsTileReachableFromEntrance").Invoke(null, new object[] { tile, entrances });
        internal static float Walk(DunGen.Tile tile, List<Vector3> entrances)
            => (float)AccessTools.Method(Service, "EstimateTileEntrancePathDistance").Invoke(null, new object[] { tile, entrances });
        internal static (int Evaluated, int Reachable) Tally()
        {
            object[] args = { 0, 0 };
            AccessTools.Method(Service, "GetEntranceReachabilityTally").Invoke(null, args);
            return ((int)args[0], (int)args[1]);
        }
        /// <summary>The probe tiles used before #1271, unchanged in production: 5 m up, 12 m down.</summary>
        internal static Vector3 ResolveFloorPosition(Vector3 point)
            => (Vector3)AccessTools.Method(Service, "ResolveFloorPosition").Invoke(null, new object[] { point });
    }

    // ---- CartRoutes/VowRound1 (#1305 E1 (R13)) -------------------------------------------------------
    //
    // Vow round 1 of the 2026-10-03 playtest (Level1Flow, LogOutput.log 3052-3056, 3091, 8981): the
    // placer ranked SmallPillarRoom(Clone) 27.4 m, DoubleDoorRoom(Clone) 40.3 m and
    // 4x4ServerRoomTile(Clone) 45.0 m by the walk from the nearest entrance and put the cart in
    // SmallPillarRoom at (-33.7,-225.8,146.9) yaw 0, entrance=fire. Every haul then refused
    // noCartRoute:link at (-9.7,-225.8,132.0) to (12.1,-225.8,132.0), hit (7.2,-225.8,132.0). The scene
    // replays it in world coordinates, floor tops at y -225.8, walls 3 m high:
    //   * StartRoom(Clone) x -16.4..-0.4, z 58..74 with the main door (a FixtureEntrance, entrance 0,
    //     inside) at (-8.36, -225.8, 65.89). The log's door stands at y -219.46, on a 6.3 m rise the
    //     scene does not model, so the door stands on the floor under it;
    //   * SmallRoom2(Clone) x -14.4..-2.4, z 74..86, through a 4 m doorway in StartRoom's north wall:
    //     inside 25 m of walk from the door and link-free to it;
    //   * floor that is no tile: a passage x -0.4..11.6, z 62..70 out of StartRoom's east doorway to a
    //     corridor x 11.6..16.4, z 62..136; a strip x -36..7.55, z 128..136 whose NavMesh edge faces
    //     the corridor across a void at x 7.2; a fire hall x -56..-41.7, z 136.4..158 with the fire
    //     exit (entrance 1, inside) at (-51.98, -225.8, 154.73);
    //   * SmallPillarRoom(Clone) x -41.7..-25.7, z 136..157.8 round the log's pose, a 4 m doorway
    //     south onto the strip and one west into the fire hall, about 30 m of walk from the fire exit.
    // One NavMesh link on the walkable area joins exactly the log's two corners, and SmallPillarRoom's
    // only way to the main door crosses it. By the main door's walk SmallPillarRoom (past the link) is
    // far tier and ranks before SmallRoom2 (near tier), so the proof, not the pre-rank, decides.
    private static readonly Vector3 VowOrigin = new Vector3(0f, -225.8f, 0f);
    private static readonly Vector3 VowLinkNear = new Vector3(-9.7f, -225.8f, 132.0f);
    private static readonly Vector3 VowLinkFar = new Vector3(12.1f, -225.8f, 132.0f);
    private static readonly Vector3 VowLinkHit = new Vector3(7.2f, -225.8f, 132.0f);
    private static readonly Vector3 VowCartPose = new Vector3(-33.7f, -225.8f, 146.9f);

    private static void RunVowRound1(Assembly assembly)
    {
        Vector3 o = VowOrigin;
        var placer = new Placer(assembly);
        var query = new Query(assembly);
        float lift = SpawnLift(assembly);
        var scene = new GameObject("CartRouteVowRound1");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        object spawn = null;
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -16.4f, -.4f, -.5f, 0f, 58f, 74f);
            Span(start.gameObject, "WallSouth", o, -16.4f, -.4f, 0f, 3f, 58f, 58.4f);
            Span(start.gameObject, "WallWest", o, -16.4f, -16f, 0f, 3f, 58.4f, 73.6f);
            Span(start.gameObject, "WallEastSouth", o, -.8f, -.4f, 0f, 3f, 58.4f, 62f);
            Span(start.gameObject, "WallEastNorth", o, -.8f, -.4f, 0f, 3f, 70f, 73.6f);
            Span(start.gameObject, "WallNorthWest", o, -16.4f, -10.4f, 0f, 3f, 73.6f, 74f);
            Span(start.gameObject, "WallNorthEast", o, -6.4f, -.4f, 0f, 3f, 73.6f, 74f);
            DunGen.Tile side = NewTile(scene, "SmallRoom2(Clone)");
            Span(side.gameObject, "Floor", o, -14.4f, -2.4f, -.5f, 0f, 74f, 86f);
            Span(side.gameObject, "WallWest", o, -14.4f, -14f, 0f, 3f, 74f, 85.6f);
            Span(side.gameObject, "WallEast", o, -2.8f, -2.4f, 0f, 3f, 74f, 85.6f);
            Span(side.gameObject, "WallNorth", o, -14.4f, -2.4f, 0f, 3f, 85.6f, 86f);
            DunGen.Tile pillar = NewTile(scene, "SmallPillarRoom(Clone)");
            Span(pillar.gameObject, "Floor", o, -41.7f, -25.7f, -.5f, 0f, 136f, 157.8f);
            Span(pillar.gameObject, "WallSouthWest", o, -41.7f, -35.7f, 0f, 3f, 136f, 136.4f);
            Span(pillar.gameObject, "WallSouthEast", o, -31.7f, -25.7f, 0f, 3f, 136f, 136.4f);
            Span(pillar.gameObject, "WallEast", o, -26.1f, -25.7f, 0f, 3f, 136.4f, 157.8f);
            Span(pillar.gameObject, "WallNorth", o, -41.7f, -26.1f, 0f, 3f, 157.4f, 157.8f);
            Span(pillar.gameObject, "WallWestSouth", o, -41.7f, -41.3f, 0f, 3f, 136.4f, 137f);
            Span(pillar.gameObject, "WallWestNorth", o, -41.7f, -41.3f, 0f, 3f, 141f, 157.4f);
            var floors = new GameObject("Floors");
            floors.transform.SetParent(scene.transform, false);
            Span(floors, "EastPassage", o, -.4f, 11.6f, -.5f, 0f, 62f, 70f);
            Span(floors, "EastCorridor", o, 11.6f, 16.4f, -.5f, 0f, 62f, 136f);
            Span(floors, "WestStrip", o, -36f, 7.55f, -.5f, 0f, 128f, 136f);
            Span(floors, "FireHall", o, -56f, -41.7f, -.5f, 0f, 136.4f, 158f);
            var tiles = new List<DunGen.Tile> { start, side, pillar };
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(-19.8f, 1f, 108f), new Vector3(76f, 8f, 104f)), out data, out int agent);

            // The log's two corners stand on the strip's and the corridor's NavMesh with no surface
            // between them, and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(VowLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 E1 premise: the log's near corner " + VowLinkNear.ToString("F1") + " stands on the strip's NavMesh");
            Check(NavMesh.SamplePosition(VowLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 E1 premise: the log's far corner " + VowLinkFar.ToString("F1") + " stands on the corridor's NavMesh");
            Check(!query.Contiguous(nearEdge.position, farEdge.position),
                "#1305 E1 premise: no surface across the void, corners " + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2"));
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = VowLinkNear, endPosition = VowLinkFar,
                agentTypeID = agent, bidirectional = true, costModifier = -1f, area = 0
            });
            Check(link.valid, "#1305 E1 premise: the walkable-area link across the void was not added");

            void Entrance(string name, int id, Vector3 at)
            {
                var host = new GameObject(name);
                host.transform.SetParent(scene.transform, false);
                host.transform.position = at;
                var entrance = host.AddComponent<FixtureEntrance>();
                entrance.entranceId = id;
                entrance.isEntranceToBuilding = false;
                entrance.entrancePoint = host.transform;
            }
            Vector3 door = o + new Vector3(-8.36f, 0f, 65.89f), fire = o + new Vector3(-51.98f, 0f, 154.73f);
            Entrance("InsideMainEntrance", 0, door);
            Entrance("InsideFireExit", 1, fire);
            var entrances = new List<Vector3> { door, fire };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, door) < .01f,
                "#1305 E1 premise: the squad's insideMain resolver answers this row's entrance 0, saw " + goal.ToString("F2"));

            float minWalk = placer.MinEntranceWalk;
            Anchors.Reset();
            float fireWalk = Anchors.Walk(pillar, entrances);
            Check(fireWalk >= minWalk, "#1305 E1 premise: as in the log (27.4 m), SmallPillarRoom is at least " + minWalk
                + " m of walk from the nearest entrance, the fire exit, saw " + fireWalk.ToString("0.0") + " m");
            bool pillarProven = query.Prove(VowCartPose + Vector3.up * lift, Quaternion.identity, door, out string pillarRefusal);
            string pillarText = pillarProven ? "proven" : query.Describe(pillarRefusal);
            Check(!pillarProven && pillarRefusal == "noCartRoute:link"
                && Vector3.Distance(query.RefusedAt, VowLinkNear) < .3f && Vector3.Distance(query.RefusedTo, VowLinkFar) < .3f
                && Vector3.Distance(query.RefusedHit, VowLinkHit) < .3f,
                "#1305 E1 premise: Prove from the log's SmallPillarRoom pose to the main door refuses the log's link at "
                + VowLinkNear.ToString("F1") + " to " + VowLinkFar.ToString("F1") + " hit " + VowLinkHit.ToString("F1") + ", saw " + pillarText);
            Vector3 sideCentre = o + new Vector3(-8.4f, 0f, 80f);
            Check(query.Prove(sideCentre + Vector3.up * lift, door, out string sideRefusal),
                "#1305 E1 premise: SmallRoom2 has a cart route to the main door, saw " + query.Describe(sideRefusal));

            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            string tileName = placer.Read<string>(spawn, "TileName");
            Vector3 pose = placer.Read<Vector3>(spawn, "Position");
            Quaternion yaw = placer.Read<Quaternion>(spawn, "Rotation");
            bool placedProven = query.Prove(pose + Vector3.up * lift, yaw, door, out string placedRefusal);
            Check(placedProven, "#1305 E1 (R13): the cart spawned in '" + tileName + "' at " + pose.ToString("F1")
                + " with no cart route to the main door (" + query.Describe(placedRefusal) + "); the fire-side room was chosen over"
                + " SmallRoom2, whose route proves");
            Check(tileName != pillar.name, "#1305 E1 (R13): the cart never takes SmallPillarRoom, whose route crosses the link, saw '" + tileName + "'");
            bool routeProved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            Check(routeProved && proofs >= 2, "#1305 E1 (R13): the placement says its pose proved after SmallPillarRoom's refusal,"
                + " saw RouteProved=" + routeProved + " RouteProofs=" + proofs);
            string source = placer.Read<string>(spawn, "Source");

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c => "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + ","
                + c.Walk.ToString("0.0") + "m" + (c.Walkable ? "" : ",unwalkable") + ")"));
            int pillarRank = order.FindIndex(c => c.Name == pillar.name), sideRank = order.FindIndex(c => c.Name == side.name);
            Check(pillarRank >= 0 && sideRank > pillarRank && order[pillarRank].Walkable && order[pillarRank].Walk >= minWalk
                && order[sideRank].Walk < minWalk,
                "#1305 E1 premise: by the main door's walk SmallPillarRoom (past the link, at least " + minWalk
                + " m) ranks before SmallRoom2 (near tier): " + ranking);
            Debug.Log("PASS CartRoutes/VowRound1: tile='" + tileName + "' source=" + source + " pos=" + pose.ToString("F1")
                + " proved=" + (routeProved ? 1 : 0) + "/" + proofs + " order=" + ranking + "; SmallPillarRoom route " + pillarText);
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/TitanRound1 (#1305 C1 (D6), #1305 E1 (R13)) ---------------------------------------
    //
    // Titan round 1 of the 2026-10-03 playtest (LogOutput.log 4221-4224): the placer ranked
    // SmallStorageTile(Clone) 47.3 m, TallServerRoomTile(Clone) 48.7 m and CentreRoomTile(Clone)
    // 58.4 m, all tier=full, refused all 88 poses for the spawn-time route proof and logged
    // PAYLOAD_SPAWN none scannedTiles=58 refused=88 reason='SmallStorageTile(Clone)' noCartRoute:link
    // at (-8.5,-213.4,85.2) to (3.1,-213.4,87.2); no cart this round, and Blacksite was skipped. The
    // scene replays it in world coordinates, floor tops at y -213.4, walls 3 m high:
    //   * StartRoom(Clone) x 2.2..20, z 82..92.4, open on its west side, with the main door (a
    //     FixtureEntrance, entrance 0, inside) at (16, -213.4, 87.2);
    //   * HallwayTileTypeB(Clone), a 4.8 m corridor x -12.4..-7.6, z 58..103.8, open on its east side;
    //   * west of the corridor, each through a 4 m doorway in its east wall: SmallStorageTile(Clone)
    //     x -24.8..-12.4, z 79..91.4; TallServerRoomTile(Clone) x -24.8..-12.4, z 91.4..103.8;
    //     CentreRoomTile(Clone) x -28.4..-12.4, z 58..74.
    // Between the corridor and StartRoom a 9.8 m void (x -7.6..2.2) the bake cannot bridge; one
    // NavMesh link on the walkable area joins exactly the log's two corners. Every ranked candidate's
    // way to the main door crosses it, so the three rooms head the order and each one's
    // proof refuses the link. #1305 E1 (R13): the main-entrance room StartRoom, whose pose proves,
    // takes the cart (entrance-room).
    private static readonly Vector3 TitanOrigin = new Vector3(0f, -213.4f, 0f);
    private static readonly Vector3 TitanLinkNear = new Vector3(-8.5f, -213.4f, 85.2f);
    private static readonly Vector3 TitanLinkFar = new Vector3(3.1f, -213.4f, 87.2f);

    private static void RunTitanRound1(Assembly assembly)
    {
        Vector3 o = TitanOrigin;
        var placer = new Placer(assembly);
        var query = new Query(assembly);
        float lift = SpawnLift(assembly);
        var scene = new GameObject("CartRouteTitanRound1");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        object spawn = null;
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, 2.2f, 20f, -.5f, 0f, 82f, 92.4f);
            Span(start.gameObject, "WallSouth", o, 2.2f, 20f, 0f, 3f, 82f, 82.4f);
            Span(start.gameObject, "WallNorth", o, 2.2f, 20f, 0f, 3f, 92f, 92.4f);
            Span(start.gameObject, "WallEast", o, 19.6f, 20f, 0f, 3f, 82.4f, 92f);
            DunGen.Tile hall = NewTile(scene, "HallwayTileTypeB(Clone)");
            Span(hall.gameObject, "Floor", o, -12.4f, -7.6f, -.5f, 0f, 58f, 103.8f);
            DunGen.Tile WestRoom(string name, float x0, float z0, float z1)
            {
                DunGen.Tile tile = NewTile(scene, name);
                float doorway = (z0 + z1) * .5f;
                Span(tile.gameObject, "Floor", o, x0, -12.4f, -.5f, 0f, z0, z1);
                Span(tile.gameObject, "WallWest", o, x0, x0 + .4f, 0f, 3f, z0, z1);
                Span(tile.gameObject, "WallSouth", o, x0 + .4f, -12.4f, 0f, 3f, z0, z0 + .4f);
                Span(tile.gameObject, "WallNorth", o, x0 + .4f, -12.4f, 0f, 3f, z1 - .4f, z1);
                Span(tile.gameObject, "WallEastSouth", o, -12.8f, -12.4f, 0f, 3f, z0 + .4f, doorway - 2f);
                Span(tile.gameObject, "WallEastNorth", o, -12.8f, -12.4f, 0f, 3f, doorway + 2f, z1 - .4f);
                return tile;
            }
            DunGen.Tile storage = WestRoom("SmallStorageTile(Clone)", -24.8f, 79f, 91.4f);
            DunGen.Tile server = WestRoom("TallServerRoomTile(Clone)", -24.8f, 91.4f, 103.8f);
            DunGen.Tile centreRoom = WestRoom("CentreRoomTile(Clone)", -28.4f, 58f, 74f);
            var tiles = new List<DunGen.Tile> { start, hall, storage, server, centreRoom };
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(-4.2f, 1f, 80.9f), new Vector3(52f, 8f, 50f)), out data, out int agent);

            // The log's two corners stand on the corridor's and StartRoom's NavMesh with no surface
            // between them, and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(TitanLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 C1 (D6) premise: the log's near corner " + TitanLinkNear.ToString("F1") + " stands on the corridor's NavMesh");
            Check(NavMesh.SamplePosition(TitanLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 C1 (D6) premise: the log's far corner " + TitanLinkFar.ToString("F1") + " stands on StartRoom's NavMesh");
            Check(!query.Contiguous(nearEdge.position, farEdge.position),
                "#1305 C1 (D6) premise: no surface across the void, corners " + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2"));
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = TitanLinkNear, endPosition = TitanLinkFar,
                agentTypeID = agent, bidirectional = true, costModifier = -1f, area = 0
            });
            Check(link.valid, "#1305 C1 (D6) premise: the walkable-area link across the void was not added");

            Vector3 door = o + new Vector3(16f, 0f, 87.2f);
            var host = new GameObject("InsideMainEntrance");
            host.transform.SetParent(scene.transform, false);
            host.transform.position = door;
            var entrance = host.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = host.transform;
            var entrances = new List<Vector3> { door };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, door) < .01f,
                "#1305 C1 (D6) premise: the squad's insideMain resolver answers this row's entrance 0, saw " + goal.ToString("F2"));

            Anchors.Reset();
            float minWalk = placer.MinEntranceWalk;
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c =>
                "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + "," + c.Walk.ToString("0.0") + "m)"));
            Check(order.Count >= 3 && new[] { storage.name, server.name, centreRoom.name }.All(n => order.Take(3).Any(c => c.Name == n))
                && order.Take(3).All(c => c.Room && c.Walk >= minWalk),
                "#1305 C1 (D6) premise: SmallStorageTile, TallServerRoomTile and CentreRoomTile, rooms at least "
                + minWalk + " m out, head the order: " + ranking);
            Vector3 storageCentre = o + new Vector3(-18.6f, 0f, 85.2f);
            bool storageProven = query.Prove(storageCentre + Vector3.up * lift, door, out string storageRefusal);
            string storageText = storageProven ? "proven" : query.Describe(storageRefusal);
            Check(!storageProven && storageRefusal == "noCartRoute:link"
                && Vector3.Distance(query.RefusedAt, TitanLinkNear) < .3f && Vector3.Distance(query.RefusedTo, TitanLinkFar) < .3f,
                "#1305 C1 (D6) premise: Prove from SmallStorageTile to the main door refuses the log's link at "
                + TitanLinkNear.ToString("F1") + " to " + TitanLinkFar.ToString("F1") + ", saw " + storageText);

            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            string tileName = placer.Read<string>(spawn, "TileName");
            string source = placer.Read<string>(spawn, "Source");
            Vector3 pose = placer.Read<Vector3>(spawn, "Position");
            Quaternion yaw = placer.Read<Quaternion>(spawn, "Rotation");
            bool placedProven = query.Prove(pose + Vector3.up * lift, yaw, door, out string placedRefusal);
            Check(placedProven, "#1305 E1 (R13): the cart spawned in '" + tileName + "' (source=" + source + ") with no cart route to the main door ("
                + query.Describe(placedRefusal) + "); every ranked room's route crosses the link, so the main-entrance room, whose pose proves, takes it; order " + ranking);
            Check(tileName == start.name && source == "entrance-room",
                "#1305 E1 (R13): on the Titan round-1 shape the cart spawns in the main-entrance room StartRoom (entrance-room), saw '"
                + tileName + "' source=" + source + "; order " + ranking);
            bool routeProved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            Check(routeProved && proofs >= 4, "#1305 E1 (R13): StartRoom's pose proved after the three ranked rooms refused,"
                + " saw RouteProved=" + routeProved + " RouteProofs=" + proofs);
            Debug.Log("PASS CartRoutes/TitanRound1: tile='" + tileName + "' source=" + source + " pos=" + pose.ToString("F1")
                + " yaw=" + yaw.eulerAngles.y.ToString("0.0") + " proved=1/" + proofs + " order=" + ranking + "; SmallStorageTile route " + storageText);
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/Level1FlowRound1 and CartRoutes/AllRoutesRefused ------------------------------
    //
    // Round 1 of the 2026-09-29 playtest (696 Collateral, Level1Flow, Player.log 4686-4700): every
    // DoubleDoorRoom fit refused noCartRoute:sweep at one stride point against 'Cube (1)' on the
    // shared approach to StartRoom, SmallLRoom and LargeForkTileB refused noCartRoute:link, no cart
    // spawned and the contract fell back to Salvage. The scene is that round in miniature around
    // (0, 0, 300); local layout, floor tops at y 0, walls 3 m high:
    //   * StartRoom(Clone) x -5..5, z -12..0, with the entrance anchor at (0, 0, -8);
    //   * MediumRoomHallway1B(Clone), the 4 m corridor x -2..2, z 0.4..16 (a hallway);
    //   * SmallPillarRoom(Clone) off the corridor's east side, x 2.4..10.4, z 6..14 (about 21 m walk);
    //   * DoubleDoorRoom(Clone) at the corridor's end, x -8..8, z 16.4..32.4 (32.4 m walk), clear;
    //   * SmallLRoom(Clone) and SmallStorageTile(Clone) past a 0.5 m floor gap north of
    //     DoubleDoorRoom, joined to it only by one NavMesh link on the walkable area.
    // 'Cube (1)' is added after the bake, a collider the walking bake does not carve, across the
    // corridor at z 2.7..3.3 from its west wall to x 1.2: every walking path stays complete, and the
    // 0.8 m left beside it is narrower than the 0.86 m chassis. The placer is given the anchor as its
    // entrance list; a FixtureEntrance (entrance 0, inside) stands on it, as the live entrance does,
    // and is the main door (#1283). Level1FlowRound1 switches Cube (1) off and the cart takes
    // DoubleDoorRoom, the first-ranked room on the near side of the gap (#1305 E1). AllRoutesRefused keeps
    // Cube (1) and adds a crate in every room's own doorway approach, so no ranked candidate has a
    // cart route to the main door; #1305 E1 (R13): the near-main last resort is chosen, the
    // main-entrance room StartRoom, whose pose proves.
    private static readonly Vector3 FlowOrigin = new Vector3(0f, 0f, 300f);

    private static void RunLevel1FlowSpawn(Assembly assembly, bool allRoutesRefused)
    {
        Vector3 o = FlowOrigin;
        var placer = new Placer(assembly);
        var query = new Query(assembly);
        var scene = new GameObject("CartRouteLevel1Flow");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        GameObject entranceObject = null;
        var placed = new List<object>();
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -5.4f, 5.4f, -.5f, 0f, -12.4f, .4f);
            Span(start.gameObject, "WallSouth", o, -5.4f, 5.4f, 0f, 3f, -12.4f, -12f);
            Span(start.gameObject, "WallWest", o, -5.4f, -5f, 0f, 3f, -12f, 0f);
            Span(start.gameObject, "WallEast", o, 5f, 5.4f, 0f, 3f, -12f, 0f);
            Span(start.gameObject, "WallNorthWest", o, -5.4f, -2f, 0f, 3f, 0f, .4f);
            Span(start.gameObject, "WallNorthEast", o, 2f, 5.4f, 0f, 3f, 0f, .4f);

            DunGen.Tile hall = NewTile(scene, "MediumRoomHallway1B(Clone)");
            Span(hall.gameObject, "Floor", o, -2.4f, 2.4f, -.5f, 0f, .4f, 16f);
            Span(hall.gameObject, "WallWest", o, -2.4f, -2f, 0f, 3f, .4f, 16f);
            Span(hall.gameObject, "WallEastSouth", o, 2f, 2.4f, 0f, 3f, .4f, 7f);
            Span(hall.gameObject, "WallEastNorth", o, 2f, 2.4f, 0f, 3f, 13f, 16f);

            DunGen.Tile near = NewTile(scene, "SmallPillarRoom(Clone)");
            Span(near.gameObject, "Floor", o, 2.4f, 10.8f, -.5f, 0f, 5.6f, 14.4f);
            Span(near.gameObject, "WallSouth", o, 2.4f, 10.8f, 0f, 3f, 5.6f, 6f);
            Span(near.gameObject, "WallNorth", o, 2.4f, 10.8f, 0f, 3f, 14f, 14.4f);
            Span(near.gameObject, "WallEast", o, 10.4f, 10.8f, 0f, 3f, 6f, 14f);

            DunGen.Tile room = NewTile(scene, "DoubleDoorRoom(Clone)");
            Span(room.gameObject, "Floor", o, -8.4f, 8.4f, -.5f, 0f, 16f, 32.8f);
            Span(room.gameObject, "WallSouthWest", o, -8.4f, -2f, 0f, 3f, 16f, 16.4f);
            Span(room.gameObject, "WallSouthEast", o, 2f, 8.4f, 0f, 3f, 16f, 16.4f);
            Span(room.gameObject, "WallNorthWest", o, -8.4f, -2f, 0f, 3f, 32.4f, 32.8f);
            Span(room.gameObject, "WallNorthEast", o, 2f, 8.4f, 0f, 3f, 32.4f, 32.8f);
            Span(room.gameObject, "WallWest", o, -8.4f, -8f, 0f, 3f, 16.4f, 32.4f);
            Span(room.gameObject, "WallEast", o, 8f, 8.4f, 0f, 3f, 16.4f, 32.4f);

            DunGen.Tile wing = NewTile(scene, "SmallLRoom(Clone)");
            Span(wing.gameObject, "Floor", o, -6.4f, 6.4f, -.5f, 0f, 33.3f, 45.7f);
            Span(wing.gameObject, "WallSouthWest", o, -6.4f, -2f, 0f, 3f, 33.3f, 33.7f);
            Span(wing.gameObject, "WallSouthEast", o, 2f, 6.4f, 0f, 3f, 33.3f, 33.7f);
            Span(wing.gameObject, "WallWest", o, -6.4f, -6f, 0f, 3f, 33.7f, 45.3f);
            Span(wing.gameObject, "WallEast", o, 6f, 6.4f, 0f, 3f, 33.7f, 45.3f);
            Span(wing.gameObject, "WallNorthWest", o, -6.4f, -2f, 0f, 3f, 45.3f, 45.7f);
            Span(wing.gameObject, "WallNorthEast", o, 2f, 6.4f, 0f, 3f, 45.3f, 45.7f);

            DunGen.Tile storage = NewTile(scene, "SmallStorageTile(Clone)");
            Span(storage.gameObject, "Floor", o, -6.4f, 6.4f, -.5f, 0f, 45.7f, 58.1f);
            Span(storage.gameObject, "WallWest", o, -6.4f, -6f, 0f, 3f, 45.7f, 57.7f);
            Span(storage.gameObject, "WallEast", o, 6f, 6.4f, 0f, 3f, 45.7f, 57.7f);
            Span(storage.gameObject, "WallNorth", o, -6.4f, 6.4f, 0f, 3f, 57.7f, 58.1f);

            var tiles = new List<DunGen.Tile> { start, hall, near, room, wing, storage };
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(1f, 1.5f, 23f), new Vector3(26f, 8f, 76f)), out data, out int agent);

            // The gap north of DoubleDoorRoom: an edge on each side, no surface between them, and one
            // link on the walkable area (inside the cart's mask) across it.
            Check(NavMesh.SamplePosition(o + new Vector3(0f, 0f, 32.6f), out NavMeshHit roomEdge, 1f, NavMesh.AllAreas),
                "#1271 D1 premise: DoubleDoorRoom's north doorway has NavMesh");
            Check(NavMesh.SamplePosition(o + new Vector3(0f, 0f, 33.5f), out NavMeshHit wingEdge, 1f, NavMesh.AllAreas),
                "#1271 D1 premise: SmallLRoom's south doorway has NavMesh");
            Check(wingEdge.position.z - roomEdge.position.z > .5f && !query.Contiguous(roomEdge.position, wingEdge.position),
                "#1271 D1 premise: no surface across the floor gap, edges " + roomEdge.position.ToString("F2") + " and " + wingEdge.position.ToString("F2"));
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = roomEdge.position, endPosition = wingEdge.position,
                agentTypeID = agent, bidirectional = true, costModifier = -1f, area = 0
            });
            Check(link.valid, "#1271 D1 premise: the walkable-area link across the gap was not added");

            GameObject cube = Span(hall.gameObject, "Cube (1)", o, -2f, 1.2f, 0f, 1.2f, 2.7f, 3.3f);
            Physics.SyncTransforms();
            Vector3 anchor = o + new Vector3(0f, 0f, -8f);
            entranceObject = new GameObject("InsideMainEntrance");
            entranceObject.transform.position = anchor;
            var entrance = entranceObject.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = entranceObject.transform;
            var entrances = new List<Vector3> { anchor };
            Vector3 nearCentre = o + new Vector3(6.4f, 0f, 10f), roomCentre = o + new Vector3(0f, 0f, 24.4f);
            Vector3 wingCentre = o + new Vector3(0f, 0f, 39.5f), storageCentre = o + new Vector3(0f, 0f, 51.7f);
            Check(CompletePath(nearCentre, anchor, out _) && CompletePath(roomCentre, anchor, out _)
                && CompletePath(wingCentre, anchor, out _) && CompletePath(storageCentre, anchor, out _),
                "#1271 D1 premise: every room walks to the entrance, past the unbaked Cube (1) and across the link");
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, anchor) < .01f,
                "#1283 premise: the squad's insideMain resolver answers the FixtureEntrance on the anchor, the main door, saw " + goal.ToString("F2"));

            // The order both rows share.
            Anchors.Reset();
            float minWalk = placer.MinEntranceWalk;
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c =>
                "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + "," + c.Walk.ToString("0.0") + "m)"));
            int roomRank = order.FindIndex(c => c.Name == room.name);
            Check(order.Count == 5 && roomRank >= 0 && order[roomRank].Room && order[roomRank].Walk >= minWalk
                && order.Take(roomRank).All(c => (c.Name == wing.name || c.Name == storage.name) && c.Walk > order[roomRank].Walk),
                "#1305 G6 (D18) premise: DoubleDoorRoom is a room at least " + minWalk + " m out, and only SmallLRoom and SmallStorageTile,"
                + " past the floor gap and with longer walks (the band takes walks nearer 90 m first), rank ahead of it: " + ranking);
            int nearRank = order.FindIndex(c => c.Name == near.name);
            Check(nearRank >= 0 && order[nearRank].Room && order[nearRank].Walk < minWalk
                && order.FindLastIndex(c => c.Walk >= minWalk) < nearRank,
                "#1271 D1: SmallPillarRoom is a room short of " + minWalk + " m, ranked after every tile past it: " + ranking);

            if (allRoutesRefused)
            {
                // ---- CartRoutes/AllRoutesRefused ----
                // Cube (1) stays, and a crate in every room's own doorway approach leaves less than the
                // chassis beside it; added after the bake, so the walking paths stay complete.
                Span(near.gameObject, "ApproachCrate", o, 2.6f, 3.2f, 0f, 1.2f, 7f, 12.3f);
                Span(room.gameObject, "ApproachCrate", o, -2f, 1.3f, 0f, 1.2f, 16.6f, 17.2f);
                Span(wing.gameObject, "ApproachCrate", o, -2f, 1.3f, 0f, 1.2f, 33.9f, 34.5f);
                Span(storage.gameObject, "ApproachCrate", o, -2f, 1.3f, 0f, 1.2f, 45.9f, 46.5f);
                Physics.SyncTransforms();
                var routes = new List<string>();
                foreach (var (tile, centre) in new[] { (hall, o + new Vector3(0f, 0f, 8.2f)), (near, nearCentre), (room, roomCentre),
                    (wing, wingCentre), (storage, storageCentre) })
                {
                    Check(!query.Prove(centre, anchor, out string routeRefusal),
                        "#1305 C1 (D6) premise: " + tile.name + " has a cart route to the main door past Cube (1) and the approach crates");
                    routes.Add(tile.name + ":" + routeRefusal);
                }
                Anchors.Reset();
                object blocked = placer.Resolve(tiles, entrances);
                placed.Add(blocked);
                string blockedTile = placer.Read<string>(blocked, "TileName");
                string blockedSource = placer.Read<string>(blocked, "Source");
                Vector3 blockedPose = placer.Read<Vector3>(blocked, "Position");
                Quaternion blockedYaw = placer.Read<Quaternion>(blocked, "Rotation");
                Check(blockedTile == start.name && blockedSource == "entrance-room",
                    "#1305 E1 (R13): with every ranked route refused the near-main last resort is chosen, the main-entrance room '"
                    + start.name + "' (entrance-room), saw '" + blockedTile + "' source=" + blockedSource + "; order " + ranking);
                bool blockedProved = placer.Read<bool>(blocked, "RouteProved");
                int blockedProofs = placer.Read<int>(blocked, "RouteProofs");
                Check(blockedProved, "#1305 E1 (R13): StartRoom's pose proved its route to the main door, saw RouteProved=False RouteProofs="
                    + blockedProofs + " refusal=" + placer.Read<string>(blocked, "RouteRefusal"));
                Check(query.Prove(blockedPose + Vector3.up * SpawnLift(assembly), blockedYaw, anchor, out string blockedRefusal),
                    "#1305 E1 (R13): the placed pose in StartRoom has a cart route to the main door, saw " + query.Describe(blockedRefusal));
                Debug.Log("PASS CartRoutes/AllRoutesRefused: tile='" + blockedTile + "' source=" + blockedSource + " pose="
                    + blockedPose.ToString("F2") + " proved=1/" + blockedProofs + " routes=[" + string.Join(" ", routes) + "]");
                return;
            }

            // ---- CartRoutes/Level1FlowRound1 ----
            // Cube (1) switched off: the corridor is clear; the poses past the gap refuse the link and DoubleDoorRoom takes the cart.
            cube.SetActive(false);
            Physics.SyncTransforms();
            Anchors.Reset();
            object spawn = placer.Resolve(tiles, entrances);
            placed.Add(spawn);
            string tileName = placer.Read<string>(spawn, "TileName");
            Vector3 pose = placer.Read<Vector3>(spawn, "Position");
            float walk = placer.Read<float>(spawn, "EntrancePathDistance");
            Check(tileName == room.name && walk >= minWalk,
                "#1271 D1: with the corridor clear the cart spawns in DoubleDoorRoom, the first-ranked room whose route does not cross the"
                + " floor-gap link, saw '" + tileName + "' at " + walk.ToString("0.0") + " m; order " + ranking);
            bool proved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            Check(proved && proofs == roomRank + 1, "#1305 E1 (R13): DoubleDoorRoom proves on the first proof after the " + roomRank
                + " pose(s) ranked ahead of it, past the floor-gap link, refuse, saw RouteProved=" + proved + " RouteProofs=" + proofs);
            float offCentre = Flat(pose, roomCentre);
            Check(offCentre <= 1f, "#1271 D1: the cart stands within 1 m of DoubleDoorRoom's clear-floor centre "
                + roomCentre.ToString("F2") + ", saw " + pose.ToString("F2"));
            Check(CompletePath(pose, anchor, out float walking), "#1271 D1 premise: the placed cart's pusher walks to the entrance");
            Debug.Log("PASS CartRoutes/Level1FlowRound1: tile='" + tileName + "' entrancePath=" + walk.ToString("0.0") + "m pose="
                + pose.ToString("F2") + " proved=1/" + proofs);
            Debug.Log("[Payload] Level1Flow round 1 (#1271 D1): order=" + ranking + ", minEntranceWalk=" + minWalk.ToString("0.0")
                + "m, offCentre=" + offCentre.ToString("0.00") + "m, walking="
                + walking.ToString("0.0") + "m complete, gateMask=" + GateMask());
        }
        finally
        {
            foreach (object p in placed) placer.Release(p);
            Anchors.Reset();
            if (entranceObject != null) Object.DestroyImmediate(entranceObject);
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/MarchRound2Band (#1305 G6 (D18)) -----------------------------------------------
    //
    // March round 2 of the #1305 playtest (Payload, log 13695-13698, t~654): the placer ranked
    // AssemblyTile(Clone) at 26.7 m of main-door walk first, the nearest room at least 25 m out, over
    // rooms at 98.8 m and 105.7 m, and the cart spawned beside the entrance. #1305 D18 ranks by an
    // entrance-walk band: 60-120 m first, then past 120 m, then short of 60 m; inside a band the walk
    // nearest 90 m first. The scene around (-300, 0, 900), one flat floor at y 0 with no walls:
    //   * StartRoom(Clone) x -4..4, z -4..4 with the main door (entrance 0, inside) at its centre;
    //   * a 4 m corridor that is no tile, x -2..2, z 4..112;
    //   * three 8 x 8 m rooms open onto it, so every fitted pose's walk runs nearly straight from the
    //     door: AssemblyTile(Clone) x 2..10 round z 24.5 (a room by its square bounds), DeepRoomA(Clone)
    //     x 2..10 round z 96.6 and DeepRoomB(Clone) x -10..-2 round z 103.5 (the fitted poses walk about
    //     2 m past each centre, so the walks land near 26.7, 98.8 and 105.7 m).
    // The band puts DeepRoomA (in, nearest 90 m) first, DeepRoomB (in) next and AssemblyTile (shallow)
    // last; DeepRoomA's straight route to the door proves, so the cart spawns there.
    private static readonly Vector3 MarchOrigin = new Vector3(-300f, 0f, 900f);

    private static void RunMarchRound2Band(Assembly assembly)
    {
        Vector3 o = MarchOrigin;
        var placer = new Placer(assembly);
        var scene = new GameObject("CartRouteMarchRound2Band");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        object spawn = null;
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -4f, 4f, -.5f, 0f, -4f, 4f);
            var floors = new GameObject("Floors");
            floors.transform.SetParent(scene.transform, false);
            Span(floors, "Corridor", o, -2f, 2f, -.5f, 0f, 4f, 112f);
            DunGen.Tile Room(string name, float x0, float zCentre)
            {
                DunGen.Tile tile = NewTile(scene, name);
                Span(tile.gameObject, "Floor", o, x0, x0 + 8f, -.5f, 0f, zCentre - 4f, zCentre + 4f);
                return tile;
            }
            DunGen.Tile assemblyTile = Room("AssemblyTile(Clone)", 2f, 24.5f);
            DunGen.Tile deepA = Room("DeepRoomA(Clone)", 2f, 96.6f);
            DunGen.Tile deepB = Room("DeepRoomB(Clone)", -10f, 103.5f);
            var tiles = new List<DunGen.Tile> { start, assemblyTile, deepA, deepB };
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(0f, 1f, 54f), new Vector3(26f, 6f, 120f)), out data, out _);

            Vector3 anchor = o;
            var door = new GameObject("InsideMainEntrance");
            door.transform.SetParent(scene.transform, false);
            door.transform.position = anchor;
            var entrance = door.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = door.transform;
            var entrances = new List<Vector3> { anchor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, anchor) < .01f,
                "#1305 G6 (D18) premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c => "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + ","
                + c.Walk.ToString("0.0") + "m" + (c.Walkable ? "" : ",unwalkable") + ")"));
            float WalkOf(DunGen.Tile tile) => order.First(c => c.Name == tile.name).Walk;
            Check(order.Count == 3 && order.All(c => c.Room && c.Walkable)
                && order.Any(c => c.Name == assemblyTile.name) && order.Any(c => c.Name == deepA.name) && order.Any(c => c.Name == deepB.name),
                "#1305 G6 (D18) premise: the ranked candidates are AssemblyTile, DeepRoomA and DeepRoomB, all rooms with a complete walk: " + ranking);
            float assemblyWalk = WalkOf(assemblyTile), deepAWalk = WalkOf(deepA), deepBWalk = WalkOf(deepB);
            Check(Mathf.Abs(assemblyWalk - 26.7f) <= 2f && Mathf.Abs(deepAWalk - 98.8f) <= 2f && Mathf.Abs(deepBWalk - 105.7f) <= 2f,
                "#1305 G6 (D18) premise: the fitted poses' main-door walks are within 2 m of the log's 26.7, 98.8 and 105.7 m: " + ranking);

            // (a) The order: both deep rooms in the 60-120 m band, the one nearest 90 m first; the
            // shallow AssemblyTile after both.
            int assemblyRank = order.FindIndex(c => c.Name == assemblyTile.name);
            Check(order[0].Name == deepA.name && order[1].Name == deepB.name && assemblyRank > 1,
                "#1305 G6 (D18): DeepRoomA (" + deepAWalk.ToString("0.0") + " m) heads the order, then DeepRoomB ("
                + deepBWalk.ToString("0.0") + " m), and AssemblyTile (" + assemblyWalk.ToString("0.0") + " m, short of 60 m) ranks after both: " + ranking);

            // (b) The real placement lands in DeepRoomA, whose route proves.
            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            string tileName = placer.Read<string>(spawn, "TileName");
            float walk = placer.Read<float>(spawn, "EntrancePathDistance");
            bool routeProved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            Check(tileName == deepA.name && routeProved,
                "#1305 G6 (D18): the cart spawns in DeepRoomA with its route to the main door proved, saw '" + tileName + "' at "
                + walk.ToString("0.0") + " m RouteProved=" + routeProved + " RouteProofs=" + proofs + "; order " + ranking);

            // (c) The PAYLOAD_SPAWN band token for that walk; resolved here, not in Placer, so the row
            // still runs on a placer without it and fails at (a).
            MethodInfo bandName = AccessTools.Method(assembly.GetType(Ns + "PayloadCartPlacer", true), "SpawnBandName");
            Check(bandName != null, "#1305 G6 (D18): PayloadCartPlacer.SpawnBandName, the log's band token, is gone");
            string band = (string)bandName.Invoke(null, new object[] { walk });
            Check(band == "in", "#1305 G6 (D18): SpawnBandName(" + walk.ToString("0.0") + ") names the 60-120 m band 'in', saw '" + band + "'");
            Debug.Log("PASS CartRoutes/MarchRound2Band: tile='" + tileName + "' entrancePath=" + walk.ToString("0.0") + "m band=" + band
                + " proved=1/" + proofs + " walks AssemblyTile=" + assemblyWalk.ToString("0.0") + "m DeepRoomA=" + deepAWalk.ToString("0.0")
                + "m DeepRoomB=" + deepBWalk.ToString("0.0") + "m order=" + ranking);
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/VowLibraryProofGate (#1305 H2 (R22)) -------------------------------------------
    //
    // Vow (RubberRoomsFlow) of the 2026-10-05 playtest (playtest-2026-10-05-1141 LogOutput.log
    // 3169-3182): all eight ranked poses refused noCartRoute:link, the first Library(Clone) at
    // (-6.85,-219.57,94.65), its break between (-12.5,-219.6,102.2) and (-12.5,-219.6,103.9), hit
    // (-12.5,-219.6,102.9); the placer held that unproved pose and published PAYLOAD_SPAWN
    // source=clearance-scan:Library(Clone) entrancePath=86.6m band=in proved=0/8. The scene keeps the
    // main door, Library's pose and its break in world coordinates (floor tops at y -219.6, no walls);
    // the log's other tiles and its six breaks are laid out freely behind that one break:
    //   * StartRoom(Clone), a 2.4 m square x -9.56..-7.16, z 64.69..67.09 round the main door (a
    //     FixtureEntrance, entrance 0, inside) at (-8.36, -219.46, 65.89): too small for any tier, so
    //     the main-entrance room holds no fitted rectangle while routes through it prove;
    //   * floor that is no tile: a passage x -7.16..24, z 64..68 east out of StartRoom, a corridor
    //     x 10..14, z 64..109.65 north off it, and a hall x -16..14, z 103.65..109.65 west to the break;
    //   * SmallRoom2(Clone) x 24..32, z 62..70 at the passage's east end: about 36 m of walk (band
    //     shallow) straight along the passage, on the door's side of the break, so its cart route proves;
    //   * the island, 0.5 m south of that hall across a void (x -16..-2.85): a hall x -80..-2.85,
    //     z 99.25..103.15 with Library(Clone) x -10.85..-2.85, z 91.25..99.25 round the log's pose;
    //     ConferenceRoom, MorgueTrans, a second Library and MainContLeft south of the island hall, and
    //     RegularDoorwayHallway, RegularHallwayObjective and CornerBasement north of it, all 8 m
    //     squares from x -38 west, so their walks run 20 m or more past Library's.
    // One NavMesh link on the walkable area joins exactly the log's two corners. Every island tile's
    // route to the main door crosses it, so the eight rank ahead of SmallRoom2 (walks 60 m and more,
    // Library nearest 90 m) and each one's proof refuses the link. (a) R22: the cart takes SmallRoom2,
    // the ninth proof, never Library. (b) Without SmallRoom2 only the main-entrance last resort is
    // left, and the cart spawns in StartRoom, never on an unproved ranked pose.
    private static readonly Vector3 GateOrigin = new Vector3(0f, -219.6f, 0f);
    private static readonly Vector3 GateDoor = new Vector3(-8.36f, -219.46f, 65.89f);
    private static readonly Vector3 LibraryPose = new Vector3(-6.85f, -219.57f, 94.65f);
    private static readonly Vector3 LibraryLinkNear = new Vector3(-12.5f, -219.6f, 102.2f);
    private static readonly Vector3 LibraryLinkFar = new Vector3(-12.5f, -219.6f, 103.9f);
    private static readonly Vector3 LibraryLinkHit = new Vector3(-12.5f, -219.6f, 102.9f);
    private const float LibraryLogWalk = 86.6f;

    private static void RunVowLibraryProofGate(Assembly assembly)
    {
        Vector3 o = GateOrigin;
        var placer = new Placer(assembly);
        var query = new Query(assembly);
        float lift = SpawnLift(assembly);
        var scene = new GameObject("CartRouteVowLibraryProofGate");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        NavMeshLinkInstance link = default;
        var placed = new List<object>();
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -9.56f, -7.16f, -.5f, 0f, 64.69f, 67.09f);
            var floors = new GameObject("Floors");
            floors.transform.SetParent(scene.transform, false);
            Span(floors, "EastPassage", o, -7.16f, 24f, -.5f, 0f, 64f, 68f);
            Span(floors, "EastCorridor", o, 10f, 14f, -.5f, 0f, 64f, 109.65f);
            Span(floors, "NorthHall", o, -16f, 10f, -.5f, 0f, 103.65f, 109.65f);
            Span(floors, "IslandHall", o, -80f, -2.85f, -.5f, 0f, 99.25f, 103.15f);
            DunGen.Tile Square(string name, float x0, float z0)
            {
                DunGen.Tile tile = NewTile(scene, name);
                Span(tile.gameObject, "Floor", o, x0, x0 + 8f, -.5f, 0f, z0, z0 + 8f);
                return tile;
            }
            DunGen.Tile side = Square("SmallRoom2(Clone)", 24f, 62f);
            DunGen.Tile library = Square("Library(Clone)", -10.85f, 91.25f);
            var island = new List<DunGen.Tile>
            {
                library,
                Square("ConferenceRoom(Clone)", -46f, 91.25f),
                Square("MorgueTrans(Clone)", -56f, 91.25f),
                Square("Library(Clone)", -66f, 91.25f),
                Square("MainContLeft(Clone)", -76f, 91.25f),
                Square("RegularDoorwayHallway(Clone)", -46f, 103.15f),
                Square("RegularHallwayObjective(Clone)", -56f, 103.15f),
                Square("CornerBasement(Clone)", -66f, 103.15f),
            };
            var tiles = new List<DunGen.Tile> { start, side };
            tiles.AddRange(island);
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(-24f, 1f, 87f), new Vector3(116f, 8f, 54f)), out data, out int agent);

            // The log's two corners stand on the island's and the north hall's NavMesh with no surface
            // between them, and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(LibraryLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 H2 premise: the log's near corner " + LibraryLinkNear.ToString("F1") + " stands on the island's NavMesh");
            Check(NavMesh.SamplePosition(LibraryLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 H2 premise: the log's far corner " + LibraryLinkFar.ToString("F1") + " stands on the north hall's NavMesh");
            Check(!query.Contiguous(nearEdge.position, farEdge.position),
                "#1305 H2 premise: no surface across the break, corners " + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2"));
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = LibraryLinkNear, endPosition = LibraryLinkFar,
                agentTypeID = agent, bidirectional = true, costModifier = -1f, area = 0
            });
            Check(link.valid, "#1305 H2 premise: the walkable-area link across the break was not added");

            var host = new GameObject("InsideMainEntrance");
            host.transform.SetParent(scene.transform, false);
            host.transform.position = GateDoor;
            var entrance = host.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = host.transform;
            var entrances = new List<Vector3> { GateDoor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, GateDoor) < .01f,
                "#1305 H2 premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            // The order: the eight island tiles first, Library at the log's walk first of them, SmallRoom2 after.
            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c => "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + ","
                + c.Walk.ToString("0.0") + "m" + (c.Walkable ? "" : ",unwalkable") + ")"));
            var islandNames = island.Select(t => t.name).OrderBy(n => n, StringComparer.Ordinal).ToList();
            int sideRank = order.FindIndex(c => c.Name == side.name);
            Check(order.Count == tiles.Count - 1 && order.Take(island.Count).All(c => c.Walkable)
                && order.Take(island.Count).Select(c => c.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(islandNames)
                && order[0].Name == library.name && Mathf.Abs(order[0].Walk - LibraryLogWalk) <= 5f
                && sideRank >= island.Count && order[sideRank].Walkable,
                "#1305 H2 premise: the eight island tiles rank first, Library(Clone) first at the log's " + LibraryLogWalk
                + " m (+-5 m), and SmallRoom2 ninth or later: " + ranking);

            // Library's route refuses the log's break; SmallRoom2's fitted pose proves.
            bool libraryProven = query.Prove(LibraryPose + Vector3.up * lift, Quaternion.Euler(0f, 180f, 0f), GateDoor, out string libraryRefusal);
            string libraryText = libraryProven ? "proven" : query.Describe(libraryRefusal);
            Check(!libraryProven && libraryRefusal == "noCartRoute:link"
                && Vector3.Distance(query.RefusedAt, LibraryLinkNear) < .3f && Vector3.Distance(query.RefusedTo, LibraryLinkFar) < .3f,
                "#1305 H2 premise: Prove from the log's Library pose to the main door refuses the log's link at "
                + LibraryLinkNear.ToString("F1") + " to " + LibraryLinkFar.ToString("F1") + " hit " + LibraryLinkHit.ToString("F1") + ", saw " + libraryText);
            Anchors.Reset();
            object sideOnly = placer.Resolve(new List<DunGen.Tile> { start, side }, entrances);
            placed.Add(sideOnly);
            Vector3 sidePose = placer.Read<Vector3>(sideOnly, "Position");
            string sideTile = placer.Read<string>(sideOnly, "TileName");
            bool sideProven = query.Prove(sidePose + Vector3.up * lift, placer.Read<Quaternion>(sideOnly, "Rotation"), GateDoor, out string sideRefusal);
            Check(sideTile == side.name && sideProven, "#1305 H2 premise: SmallRoom2's fitted pose " + sidePose.ToString("F1")
                + " has a cart route to the main door, saw tile '" + sideTile + "' " + (sideProven ? "proven" : query.Describe(sideRefusal)));
            placer.Release(sideOnly);
            placed.Remove(sideOnly);

            // (a) The gate: every ranked pose is proved; SmallRoom2, the ninth, proves and takes the cart.
            Anchors.Reset();
            object spawn = placer.Resolve(tiles, entrances);
            placed.Add(spawn);
            string tileName = placer.Read<string>(spawn, "TileName");
            string source = placer.Read<string>(spawn, "Source");
            bool routeProved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            string refusal = placer.Read<string>(spawn, "RouteRefusal");
            Check(tileName == side.name && source == "clearance-scan" && routeProved && proofs >= island.Count + 1 && tileName != library.name,
                "#1305 H2 (R22): the route proof is a gate; with the eight island poses refused the cart spawns in SmallRoom2, whose route"
                + " proves (clearance-scan, at least " + (island.Count + 1) + " proofs), never on Library's unproved pose, saw TileName='" + tileName
                + "' Source=" + source + " RouteProved=" + routeProved + " RouteProofs=" + proofs + " RouteRefusal=" + (refusal ?? "null")
                + "; order " + ranking);

            // (b) The last resort: without SmallRoom2 no ranked pose proves, and the cart spawns in the main-entrance room.
            Anchors.Reset();
            object last = placer.Resolve(tiles.Where(t => t != side).ToList(), entrances);
            placed.Add(last);
            string lastTile = placer.Read<string>(last, "TileName");
            string lastSource = placer.Read<string>(last, "Source");
            bool lastProved = placer.Read<bool>(last, "RouteProved");
            int lastProofs = placer.Read<int>(last, "RouteProofs");
            string lastRefusal = placer.Read<string>(last, "RouteRefusal");
            Check(lastTile == start.name && (lastSource == "entrance-room" || lastSource == "entrance-floor") && lastTile != library.name,
                "#1305 H2 (R22): with no ranked pose proved the only unproved publication is the main-entrance last resort StartRoom"
                + " (entrance-room or entrance-floor), never a clearance-scan pose, saw TileName='" + lastTile + "' Source=" + lastSource
                + " RouteProved=" + lastProved + " RouteProofs=" + lastProofs + " RouteRefusal=" + (lastRefusal ?? "null"));
            Debug.Log("PASS CartRoutes/VowLibraryProofGate: tile='" + tileName + "' source=" + source + " proved=1/" + proofs + " order=" + ranking
                + "; lastResort tile='" + lastTile + "' source=" + lastSource + " proved=" + (lastProved ? 1 : 0) + "/" + lastProofs
                + " refusal=" + (lastRefusal ?? "none") + "; Library route " + libraryText);
        }
        finally
        {
            foreach (object p in placed) placer.Release(p);
            Anchors.Reset();
            if (link.valid) NavMesh.RemoveLink(link);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/PastTheTileCap (#1305) -------------------------------------------------------
    //
    // Every candidate is scanned; no tile cap stops the scan short of a holding tile. The scene
    // around (0, 0, 1200), one flat floor at y 0 with no walls:
    //   * StartRoom(Clone) x -6..0, z -6..6, with the main door (entrance 0, inside) at (-3, 0, 0);
    //   * LoadingHallway(Clone) x 0..8, z -4..4, open floor beside StartRoom, a transit tile given
    //     last of the 26 tiles, so the scan (in the collect's tile order) reaches it last;
    //   * Closet00..Closet24(Clone), 25 strips 1.9 x 13 m side by side north of StartRoom (x -6..41.5,
    //     z 6..19): rooms by name, 24.7 m2 each (past the 24 m2 room-prop floor), but a 1.9 m strip is
    //     3 grid cells across and no tier of the 4-cell-wide footprint fits.
    // So the hallway, scanned 26th of 26, holds the only fit. #1305 E1: a scan with no fitted pose is
    // never Walkable, so the order ranks the hallway first. #1305 C1 (D6): a scan stopped short of it
    // would put the cart in the main-entrance room, StartRoom, instead.
    private static readonly Vector3 CapOrigin = new Vector3(0f, 0f, 1200f);
    private const int CapClosets = 25;

    private static void RunPastTheTileCap(Assembly assembly)
    {
        Vector3 o = CapOrigin;
        var placer = new Placer(assembly);
        var scene = new GameObject("CartRoutePastTheCap");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        object spawn = null;
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -6f, 0f, -.5f, 0f, -6f, 6f);
            DunGen.Tile hall = NewTile(scene, "LoadingHallway(Clone)");
            Span(hall.gameObject, "Floor", o, 0f, 8f, -.5f, 0f, -4f, 4f);
            var tiles = new List<DunGen.Tile> { start };
            for (int k = 0; k < CapClosets; k++)
            {
                DunGen.Tile closet = NewTile(scene, "Closet" + k.ToString("00") + "(Clone)");
                float x0 = -6f + 1.9f * k;
                Span(closet.gameObject, "Floor", o, x0, x0 + 1.9f, -.5f, 0f, 6f, 19f);
                tiles.Add(closet);
            }
            tiles.Add(hall);
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(17.75f, 1f, 6.5f), new Vector3(52f, 6f, 28f)), out data, out _);

            Vector3 anchor = o + new Vector3(-3f, 0f, 0f);
            var door = new GameObject("InsideMainEntrance");
            door.transform.SetParent(scene.transform, false);
            door.transform.position = anchor;
            var entrance = door.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = door.transform;
            var entrances = new List<Vector3> { anchor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, anchor) < .01f,
                "#1305 premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            int hallRank = order.FindIndex(c => c.Name == hall.name);
            Check(tiles[tiles.Count - 1] == hall && order.Count == CapClosets + 1 && hallRank >= 0 && !order[hallRank].Room
                && order[hallRank].Walkable && order.Count(c => c.Walkable) == 1
                && order.Count(c => c.Room && c.Name.StartsWith("Closet", StringComparison.Ordinal)) == CapClosets,
                "#1305 premise: all 26 tiles are scanned, LoadingHallway (a transit tile, given last) the only one with a fitted,"
                + " Walkable pose, the 25 closets rooms with none; saw " + order.Count + " scans, "
                + order.Count(c => c.Walkable) + " Walkable, hallway at " + hallRank);

            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            string tileName = placer.Read<string>(spawn, "TileName");
            Vector3 pose = placer.Read<Vector3>(spawn, "Position");
            Check(tileName == hall.name, "#1305: the cart spawns in LoadingHallway, scanned 26th of 26, not the main-entrance room, saw '"
                + tileName + "'");
            Debug.Log("PASS CartRoutes/PastTheTileCap: tile='" + tileName + "' scanned=" + order.Count + " (hallway last) rank=" + (hallRank + 1)
                + "/" + order.Count + " pose(local)=" + (pose - o).ToString("F2"));
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/NoFitAnywhere and CartRoutes/NoFitEvenAtTheDoor (#1305 C1 (D6)) ----------------
    //
    // The cart always spawns: with no fit in any ranked candidate the main-entrance room takes it.
    // The scene around (0, 0, 1500), one flat floor at y 0 with no walls:
    //   * StartRoom(Clone) x -4..4, z -6..6, with the main door (entrance 0, inside) at (0, 0, -4): the
    //     entrance tile, never ranked, 16 x 24 grid cells, room for every tier;
    //   * Closet0..Closet2(Clone), three 1.9 x 13 m strips north of it (x -4..1.7, z 6..19): rooms of
    //     24.7 m2, 3 grid cells across, so no tier of the 4-cell-wide footprint fits.
    // NoFitAnywhere: the cart stands on StartRoom's first fitted rectangle (entrance-room).
    // NoFitEvenAtTheDoor: 0.4 m pillars, added after the bake on every third grid cell of StartRoom in
    // both axes, put one in every 3 x 3 block of cells, so no rectangle of the 4-cell-wide footprint
    // fits there either; the cart stands on a measured floor point in StartRoom (entrance-floor).
    private static readonly Vector3 NoFitOrigin = new Vector3(0f, 0f, 1500f);
    private const int NoFitClosets = 3;

    private static void RunNoFit(Assembly assembly, bool cluttered)
    {
        Vector3 o = NoFitOrigin;
        var placer = new Placer(assembly);
        var scene = new GameObject("CartRouteNoFit");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        object spawn = null;
        string row = cluttered ? "NoFitEvenAtTheDoor" : "NoFitAnywhere";
        string expected = cluttered ? "entrance-floor" : "entrance-room";
        try
        {
            DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
            Span(start.gameObject, "Floor", o, -4f, 4f, -.5f, 0f, -6f, 6f);
            var tiles = new List<DunGen.Tile> { start };
            for (int k = 0; k < NoFitClosets; k++)
            {
                DunGen.Tile closet = NewTile(scene, "Closet" + k + "(Clone)");
                float x0 = -4f + 1.9f * k;
                Span(closet.gameObject, "Floor", o, x0, x0 + 1.9f, -.5f, 0f, 6f, 19f);
                tiles.Add(closet);
            }
            foreach (var tile in tiles) Seal(tile);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(0f, 1f, 6.5f), new Vector3(12f, 6f, 29f)), out data, out _);

            Vector3 anchor = o + new Vector3(0f, 0f, -4f);
            var door = new GameObject("InsideMainEntrance");
            door.transform.SetParent(scene.transform, false);
            door.transform.position = anchor;
            var entrance = door.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = door.transform;
            var entrances = new List<Vector3> { anchor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, anchor) < .01f,
                "#1305 C1 (D6) premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            Check(order.Count == NoFitClosets && order.All(c => c.Room && c.Name.StartsWith("Closet", StringComparison.Ordinal)),
                "#1305 C1 (D6) premise: the ranked candidates are the " + NoFitClosets + " closets only (StartRoom holds the entrance), saw "
                + string.Join(" ", order.Select(c => "'" + c.Name + "'")));

            int pillars = 0;
            if (cluttered)
            {
                // Grid cells are 0.5 m from StartRoom's bounds corner (x -4, z -6); a pillar on every
                // third cell centre in both axes.
                for (float x = -3.25f; x < 4f; x += 1.5f)
                    for (float z = -5.25f; z < 6f; z += 1.5f, pillars++)
                        Span(start.gameObject, "Pillar", o, x - .2f, x + .2f, 0f, 1.2f, z - .2f, z + .2f);
                Physics.SyncTransforms();
            }

            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            Check(spawn != null, "#1305 C1 (D6) " + row + ": no ranked candidate fits (" + NoFitClosets + " closets 1.9 m wide)"
                + (cluttered ? " nor does the pillared main-entrance room" : "")
                + " and no cart was placed; the cart always spawns, in the main-entrance room StartRoom (" + expected + ")");
            string tileName = placer.Read<string>(spawn, "TileName");
            Check(tileName == start.name, "#1305 C1 (D6) " + row + ": the cart spawns in the main-entrance room '" + start.name
                + "', saw '" + tileName + "'");
            string source = placer.Read<string>(spawn, "Source");
            Check(source == expected, "#1305 C1 (D6) " + row + ": the last resort is " + expected + ", saw source=" + source);
            Vector3 pose = placer.Read<Vector3>(spawn, "Position");
            Bounds bounds = start.Bounds;
            Check(pose.x >= bounds.min.x && pose.x <= bounds.max.x && pose.z >= bounds.min.z && pose.z <= bounds.max.z
                && Mathf.Abs(pose.y - o.y) <= .15f,
                "#1305 C1 (D6) " + row + ": the cart stands on StartRoom's floor (x -4..4, z -6..6, top y 0), saw local " + (pose - o).ToString("F2"));
            Debug.Log("PASS CartRoutes/" + row + ": tile='" + tileName + "' source=" + source + " tier=" + placer.Read<string>(spawn, "TierName")
                + " pose(local)=" + (pose - o).ToString("F2") + " candidates=" + order.Count + " (closets, no fit)"
                + (cluttered ? " pillars=" + pillars : ""));
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/TallTileProbeSnap (InteriorAnchorService) ---------------------------------
    //
    // Live, round 1's three StartRoom probes sat 8 m above its floor and the tile was "unreachable"
    // (Player.log 4695: nearest estimate 8.4, the straight-line fallback). The scene around
    // (60, 0, 300): a 16 m square room walled 18 m high, so its bounds centre is 8.75 m above the
    // floor, with a 4 m square island under that centre whose top is 8 m above the floor, baked and
    // joined to nothing. The entrance stands outside, through a doorway in the south-west corner, so
    // the walk bends round the wall. Before #1271 the centre probe (ResolveFloorPosition: 5 m up,
    // 12 m down) lands on the island; each retry (the centre plus or minus half the extents) misses
    // the floor, which is past that ray's reach 7 m below the centre, and its 5 m snap lands on the
    // island, nearer than the floor. All three probes are on the island, so no path is complete; the
    // row runs that probe with the production ResolveFloorPosition to prove it. ResolveTileProbe casts
    // through the tile's full height: the centre still lands on the island, the first retry on the
    // floor. Its raycast is skipped without a StartOfRound, so the row requires one.
    private static readonly Vector3 TallOrigin = new Vector3(60f, 0f, 300f);

    private static void RunTallTileProbeSnap()
    {
        Vector3 o = TallOrigin;
        var scene = new GameObject("CartRouteTallTile");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        try
        {
            StartOfRound round = StartOfRound.Instance;
            Check(round != null && (round.collidersAndRoomMaskAndDefault & (1 << 8)) != 0,
                "#1271 D1: the tall-tile row needs StartOfRound's mask with the Room layer; ResolveTileProbe skips its raycast without one");
            var entry = new GameObject("EntranceFloor");
            entry.transform.SetParent(scene.transform, false);
            Span(entry, "Floor", o, -8.4f, 4f, -.5f, 0f, -16f, -8.4f);
            DunGen.Tile tall = NewTile(scene, "TallRoom(Clone)");
            Span(tall.gameObject, "Floor", o, -8.4f, 8.4f, -.5f, 0f, -8.4f, 8.4f);
            Span(tall.gameObject, "WallWest", o, -8.4f, -8f, 0f, 18f, -8f, 8f);
            Span(tall.gameObject, "WallEast", o, 8f, 8.4f, 0f, 18f, -8f, 8f);
            Span(tall.gameObject, "WallNorth", o, -8.4f, 8.4f, 0f, 18f, 8f, 8.4f);
            Span(tall.gameObject, "WallSouthWest", o, -8.4f, -7.6f, 0f, 18f, -8.4f, -8f);
            Span(tall.gameObject, "WallSouthEast", o, -5f, 8.4f, 0f, 18f, -8.4f, -8f);
            Span(tall.gameObject, "Island", o, -2f, 2f, 7.5f, 8f, -2f, 2f);
            Seal(tall);
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(0f, 8.5f, -4f), new Vector3(20f, 21f, 28f)), out data, out _);
            Vector3 anchor = o + new Vector3(-2f, 0f, -13f);
            var entrances = new List<Vector3> { anchor };
            Bounds bounds = tall.Bounds;
            Vector3 offset = new Vector3(bounds.extents.x * .5f, 0f, bounds.extents.z * .5f);
            Vector3[] probes = { bounds.center, bounds.center + offset, bounds.center - offset };

            // The premise: the probes as they were before #1271, the centre by ResolveFloorPosition
            // alone and each retry snapped 5 m onto the mesh after it, have no complete path.
            var before = new List<string>();
            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 probe = Anchors.ResolveFloorPosition(probes[i]);
                if (i > 0 && NavMesh.SamplePosition(probe + Vector3.up * .05f, out NavMeshHit snap, 5f, NavMesh.AllAreas))
                    probe = snap.position;
                Check(!CompletePath(anchor, probe, out _), "#1271 D1 premise: the pre-change probe " + i + " at "
                    + probe.ToString("F2") + " walks to the entrance, so the row cannot tell the change apart");
                before.Add((probe.y - o.y).ToString("0.0"));
            }

            Anchors.Reset();
            Check(Anchors.Reachable(tall, entrances),
                "#1271 D1: ResolveTileProbe reaches the tall tile's floor, yet the tile is unreachable");
            float walk = Anchors.Walk(tall, entrances);
            Check(NavMesh.SamplePosition(new Vector3(probes[1].x, o.y, probes[1].z), out NavMeshHit floor, 1f, NavMesh.AllAreas),
                "#1271 D1 premise: NavMesh on the floor under the first retry");
            Check(CompletePath(anchor, floor.position, out float expected), "#1271 D1 premise: the floor under the first retry walks to the entrance");
            float straight = Vector3.Distance(anchor, floor.position);
            Check(Mathf.Abs(walk - expected) < .05f && expected > straight + 1f,
                "#1271 D1: the tall tile's walk is the complete path to the floor under the first retry ("
                + expected.ToString("0.00") + " m, straight line " + straight.ToString("0.00") + " m), saw " + walk.ToString("0.00"));
            Debug.Log("PASS CartRoutes/TallTileProbeSnap: tile='" + tall.name + "' reachable=True entrancePath=" + walk.ToString("0.0")
                + "m (complete path to the floor under the first retry; straight line " + straight.ToString("0.0")
                + "m); pre-#1271 probes y=" + string.Join(",", before) + " (the island 8 m above the floor, no complete path); mask=" + GateMask());
        }
        finally
        {
            Anchors.Reset();
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/EntranceTileReachable (InteriorAnchorService) -----------------------------
    //
    // The tile an entrance anchor stands in is reachable by definition. Live, StartRoom(Clone), the
    // tile holding the anchor, was logged unreachable once in round 1 and six times in round 2. The
    // scene around (120, 0, 300): a 40 m square tile walled 6 m high whose only floor is a 6 m patch
    // in its south-east corner, with the anchor on it, so its three probe points (the centre and the
    // centre plus or minus half its extents) have no NavMesh within the 12 m the path estimate
    // samples: no probe could ever find it reachable. Its twin 50 m east is the same tile without
    // the anchor, and is probed.
    private static readonly Vector3 AnchorTileOrigin = new Vector3(120f, 0f, 300f);

    private static DunGen.Tile CornerPatchTile(GameObject scene, string name, Vector3 o)
    {
        DunGen.Tile tile = NewTile(scene, name);
        Span(tile.gameObject, "WallNorth", o, -20f, 20f, -.5f, 5.5f, 19.6f, 20f);
        Span(tile.gameObject, "WallSouth", o, -20f, 20f, -.5f, 5.5f, -20f, -19.6f);
        Span(tile.gameObject, "WallWest", o, -20f, -19.6f, -.5f, 5.5f, -19.6f, 19.6f);
        Span(tile.gameObject, "WallEast", o, 19.6f, 20f, -.5f, 5.5f, -19.6f, 19.6f);
        Span(tile.gameObject, "Patch", o, 13f, 19f, -.5f, 0f, -19f, -13f);
        Seal(tile);
        return tile;
    }

    private static void RunEntranceTileReachable()
    {
        Vector3 o = AnchorTileOrigin;
        var scene = new GameObject("CartRouteEntranceTile");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        try
        {
            DunGen.Tile start = CornerPatchTile(scene, "StartRoom(Clone)", o);
            DunGen.Tile twin = CornerPatchTile(scene, "StartRoomTwin(Clone)", o + new Vector3(50f, 0f, 0f));
            mesh = BakeAgent(scene, new Bounds(o + new Vector3(25f, 2.5f, 0f), new Vector3(92f, 9f, 42f)), out data, out _);
            Vector3 anchor = o + new Vector3(16f, 0f, -16f);
            var entrances = new List<Vector3> { anchor };
            Check(NavMesh.SamplePosition(anchor, out _, .5f, NavMesh.AllAreas), "#1271 D1 premise: the anchor stands on its patch's NavMesh");
            Bounds bounds = start.Bounds;
            Vector3 offset = new Vector3(bounds.extents.x * .5f, 0f, bounds.extents.z * .5f);
            foreach (Vector3 probe in new[] { bounds.center, bounds.center + offset, bounds.center - offset })
                Check(!NavMesh.SamplePosition(probe, out _, 12f, NavMesh.AllAreas),
                    "#1271 D1 premise: probe " + probe.ToString("F1") + " has NavMesh within 12 m, so a probe could find the tile reachable");

            Anchors.Reset();
            bool reachable = Anchors.Reachable(start, entrances);
            float walk = Anchors.Walk(start, entrances);
            Check(reachable && walk == 0f,
                "#1271 D1: the tile holding the entrance anchor is reachable with walk 0, saw reachable=" + reachable + " walk=" + walk);
            bool twinReachable = Anchors.Reachable(twin, entrances);
            float twinWalk = Anchors.Walk(twin, entrances);
            Check(!twinReachable, "#1271 D1 premise: the twin without the anchor is probed and unreachable");
            var tally = Anchors.Tally();
            Check(tally.Evaluated == 1 && tally.Reachable == 0,
                "#1271 D1: the reachability tally counts only the probed twin (1 evaluated, 0 reachable), saw "
                + tally.Evaluated + " evaluated, " + tally.Reachable + " reachable");
            Debug.Log("PASS CartRoutes/EntranceTileReachable: tile='" + start.name + "' holds the anchor, reachable=True entrancePath="
                + walk.ToString("0.0") + "m with no NavMesh within 12 m of its 3 probe points; twin '" + twin.name
                + "' reachable=False (probed, estimate " + twinWalk.ToString("0.0") + "m); tally evaluated=" + tally.Evaluated
                + " reachable=" + tally.Reachable);
        }
        finally
        {
            Anchors.Reset();
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            Object.DestroyImmediate(scene);
            Physics.SyncTransforms();
        }
    }
}
