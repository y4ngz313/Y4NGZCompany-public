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
        private readonly object scratch;
        internal Query(Assembly assembly)
        {
            Type route = assembly.GetType(Ns + "PayloadCartRoute", true);
            prove = AccessTools.Method(route, "Prove");
            describe = AccessTools.Method(route, "Describe");
            proveLinkFree = AccessTools.Method(route, "ProveLinkFree");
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
        /// <summary>#1283: a <c>link</c> refusal's far corner (<see cref="RefusedAt"/> is the near one).</summary>
        internal Vector3 RefusedTo => (Vector3)ScratchField("RefusedTo").GetValue(scratch);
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
        // #1305 J1 (R26): a NavMesh seam over continuous floor is no link, alone and in the Rend round-2 replay,
        // and nor is a walkable slope the leg's straight line leaves.
        SpawnRow("Seam", RunSeam);
        SpawnRow("SlopeLeg", RunSlopeLeg);
        SpawnRow("RendRound2", RunRendRound2);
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

    // ---- #1305 J1 (R26): NavMesh seams --------------------------------------------------------------
    //
    // A floor of several NavMesh surfaces, the way tiles meet: one vanilla-agent bake per box, each
    // over the scene's WHOLE geometry and clipped by its box, and one floor collider across each seam,
    // so where two boxes meet the floor runs on and neither mesh ends at a geometry edge. Each box's
    // clipped edge is measured on the seam's doorway centre line with that bake alone loaded: a
    // NavMesh.Raycast from SeamProbe inside the box towards SeamProbe past the plane stops where its
    // mesh ends, however far a rebake moved the face. The ray can also stop inside the one bake: the
    // 2026-10-06 head rerun's Seam ray stopped at x 298.667, 1.33 m short of the plane, where a NavMesh
    // tile border falls (ten 29.867 m tiles of the 0.35 m agent from the origin). So where that bake's
    // mesh carries on SeamHop past a stop, the ray resumes there (at most MaxSeamHops times). A high
    // box whose edge stands more than SeamTolerance off its low neighbour's is rebaked with that face
    // moved by the difference (at most MaxSeamRebakes times), so the seam is sub-centimetre whether
    // Unity's clip insets the edge or not; every pass's edges, inner borders and box faces go into the
    // premise messages. Unity does not join separate NavMeshData: a seam the walking path cannot cross
    // gets one walkable-area NavMesh.AddLink between points SeamInset either side of it. Premises per
    // seam: the edges meet within SeamTolerance; the floor is continuous across it (physics); both ends
    // sample onto walkable area; and the NavMesh.Raycast from the low end stops at the border short of
    // the high end, where the pre-R26 surface test refused a link.
    private const float SeamTolerance = .01f, SeamInset = .004f, SeamProbe = 1.5f, SeamHop = .05f;
    private const int MaxSeamRebakes = 3, MaxSeamHops = 8;

    /// <summary>One seam: the boxes below and above its plane, the plane's axis (0 x, 2 z) and the doorway's centre on it at floor height.</summary>
    private struct SeamSpec
    {
        internal readonly int Low, High, Axis;
        internal readonly Vector3 Door;
        internal SeamSpec(int low, int high, int axis, Vector3 door) { Low = low; High = high; Axis = axis; Door = door; }
    }

    private sealed class SeamedNavMesh
    {
        private readonly NavMeshData[] data;
        private readonly NavMeshDataInstance[] meshes;
        private readonly List<NavMeshLinkInstance> links = new List<NavMeshLinkInstance>();
        /// <summary>Per seam after <see cref="Build"/>: its two ends, inside the low and the high box, and the measured width (high edge minus low edge).</summary>
        internal readonly Vector3[] LowEnd, HighEnd;
        internal readonly float[] Width;
        internal int Rebaked, Linked;

        internal SeamedNavMesh(int boxes, int seams)
        {
            data = new NavMeshData[boxes];
            meshes = new NavMeshDataInstance[boxes];
            LowEnd = new Vector3[seams];
            HighEnd = new Vector3[seams];
            Width = new float[seams];
        }

        internal string Widths() => string.Join(",", Width.Select(w => w.ToString("0.000")));

        /// <summary>Bakes, measures and joins every seam; a high box it rebakes has its face moved in <paramref name="boxes"/>.</summary>
        internal void Build(GameObject root, Bounds[] boxes, SeamSpec[] seams, string row)
        {
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
                NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
            NavMeshBuildSettings settings = VanillaAgent();
            for (int b = 0; b < boxes.Length; b++) Bake(b, settings, sources, boxes[b], row);
            var history = new List<string>[seams.Length];
            for (int s = 0; s < seams.Length; s++) history[s] = new List<string>();
            for (int pass = 0; ; pass++)
            {
                var moved = new bool[boxes.Length];
                for (int s = 0; s < seams.Length; s++)
                {
                    SeamSpec seam = seams[s];
                    LowEnd[s] = EdgeAlone(seam.Low, seam, 1f, row, out bool lowEnded, out int lowHops);
                    HighEnd[s] = EdgeAlone(seam.High, seam, -1f, row, out bool highEnded, out int highHops);
                    Width[s] = HighEnd[s][seam.Axis] - LowEnd[s][seam.Axis];
                    string axis = seam.Axis == 0 ? "x" : "z";
                    history[s].Add("pass " + pass + ": low bake " + seam.Low + " edge " + axis + "=" + LowEnd[s][seam.Axis].ToString("0.000")
                        + (lowEnded ? "" : " (mesh runs on)") + (lowHops > 0 ? " past " + lowHops + " inner border(s)" : "")
                        + " at box face " + boxes[seam.Low].max[seam.Axis].ToString("0.000")
                        + ", high bake " + seam.High + " edge " + axis + "=" + HighEnd[s][seam.Axis].ToString("0.000")
                        + (highEnded ? "" : " (mesh runs on)") + (highHops > 0 ? " past " + highHops + " inner border(s)" : "")
                        + " at box face " + boxes[seam.High].min[seam.Axis].ToString("0.000"));
                    if (pass == MaxSeamRebakes || Mathf.Abs(Width[s]) <= SeamTolerance) continue;
                    Vector3 min = boxes[seam.High].min;
                    min[seam.Axis] -= Width[s];
                    boxes[seam.High].SetMinMax(min, boxes[seam.High].max);
                    moved[seam.High] = true;
                }
                if (Array.IndexOf(moved, true) < 0) break;
                for (int b = 0; b < boxes.Length; b++)
                    if (moved[b]) Bake(b, settings, sources, boxes[b], row);
                Rebaked++;
            }
            for (int b = 0; b < data.Length; b++) meshes[b] = NavMesh.AddNavMeshData(data[b]);
            var path = new NavMeshPath();
            for (int s = 0; s < seams.Length; s++)
            {
                SeamSpec seam = seams[s];
                string at = "seam " + s + " at " + seam.Door.ToString("F2");
                Check(Mathf.Abs(Width[s]) <= SeamTolerance, row + " premise: " + at + " is sub-centimetre; the two bakes' edges on the doorway's"
                    + " centre line stand " + Width[s].ToString("0.000") + " m apart after " + Rebaked + " rebake(s): " + string.Join("; ", history[s]));
                float lowEdge = LowEnd[s][seam.Axis], highEdge = HighEnd[s][seam.Axis];
                Vector3 low = LowEnd[s], high = HighEnd[s];
                low[seam.Axis] = Mathf.Min(lowEdge, highEdge) - SeamInset;
                high[seam.Axis] = Mathf.Max(lowEdge, highEdge) + SeamInset;
                LowEnd[s] = low;
                HighEnd[s] = high;
                Check(FloorlessRun(low, high) == 0f, row + " premise: the floor is continuous across " + at);
                Check(NavMesh.SamplePosition(low, out NavMeshHit lowHit, .05f, NavMesh.AllAreas) && (lowHit.mask & 1) != 0
                    && NavMesh.SamplePosition(high, out NavMeshHit highHit, .05f, NavMesh.AllAreas) && (highHit.mask & 1) != 0,
                    row + " premise: both ends of " + at + ", " + low.ToString("F3") + " and " + high.ToString("F3") + ", stand on walkable NavMesh");
                bool stitched = NavMesh.CalculatePath(low, high, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
                bool stopped = NavMesh.Raycast(low, high, out NavMeshHit border, NavMesh.AllAreas);
                Check(stopped && Flat(border.position, high) > SeamInset * .5f, row + " premise: the NavMesh.Raycast across " + at + " from "
                    + low.ToString("F3") + " stops at the border short of " + high.ToString("F3") + ", saw " + (stopped ? "a hit at " : "no hit, at ")
                    + border.position.ToString("F3") + (stitched ? " (Unity joined the two bakes)" : "") + " after " + Rebaked + " rebake(s): "
                    + string.Join("; ", history[s]));
                if (!stitched)
                {
                    NavMeshLinkInstance link = NavMesh.AddLink(new NavMeshLinkData
                    {
                        startPosition = low, endPosition = high, agentTypeID = settings.agentTypeID,
                        bidirectional = true, costModifier = -1f, area = 0
                    });
                    Check(link.valid, row + " premise: the sub-centimetre link across " + at + " was not added");
                    links.Add(link);
                    Linked++;
                }
                Check(NavMesh.CalculatePath(low, high, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete,
                    row + " premise: " + at + " joins for pathfinding, saw " + path.status);
            }
        }

        private void Bake(int b, NavMeshBuildSettings settings, List<NavMeshBuildSource> sources, Bounds box, string row)
        {
            if (data[b] != null) Object.DestroyImmediate(data[b]);
            data[b] = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, box, Vector3.zero, Quaternion.identity);
            Check(data[b] != null, row + " premise: the bake over " + box.min.ToString("F2") + ".." + box.max.ToString("F2") + " returned no data");
        }

        // One bake's edge on the seam's doorway centre line, that bake loaded alone: a NavMesh.Raycast
        // from SeamProbe inside its box towards SeamProbe past the plane stops where its mesh ends. A
        // stop the same mesh carries on SeamHop past is a border inside the bake (a tile border), and the
        // ray resumes from there; hops counts them. When the ray runs on to the far end (or past
        // MaxSeamHops borders), the far end is returned and ended is false.
        private Vector3 EdgeAlone(int b, SeamSpec seam, float outward, string row, out bool ended, out int hops)
        {
            NavMeshDataInstance alone = NavMesh.AddNavMeshData(data[b]);
            try
            {
                Vector3 inside = seam.Door, past = seam.Door;
                inside[seam.Axis] -= outward * SeamProbe;
                past[seam.Axis] += outward * SeamProbe;
                Check(NavMesh.SamplePosition(inside, out NavMeshHit start, .3f, NavMesh.AllAreas),
                    row + " premise: bake " + b + " has NavMesh " + SeamProbe + " m inside the doorway " + seam.Door.ToString("F2")
                    + ", at " + inside.ToString("F2"));
                Vector3 from = start.position;
                for (hops = 0; hops <= MaxSeamHops; hops++)
                {
                    if (!NavMesh.Raycast(from, past, out NavMeshHit edge, NavMesh.AllAreas)) break;
                    Vector3 beyond = edge.position;
                    beyond[seam.Axis] += outward * SeamHop;
                    if (!NavMesh.SamplePosition(beyond, out NavMeshHit on, .2f, NavMesh.AllAreas) || Flat(on.position, beyond) > SeamTolerance)
                    {
                        ended = true;
                        return edge.position;
                    }
                    from = on.position;
                }
                ended = false;
                return past;
            }
            finally
            {
                NavMesh.RemoveNavMeshData(alone);
            }
        }

        internal void Release()
        {
            foreach (NavMeshLinkInstance link in links)
                if (link.valid) NavMesh.RemoveLink(link);
            links.Clear();
            for (int b = 0; b < data.Length; b++)
            {
                if (meshes[b].valid) NavMesh.RemoveNavMeshData(meshes[b]);
                if (data[b] != null) Object.DestroyImmediate(data[b]);
                data[b] = null;
            }
        }
    }

    // ---- CartRoutes/Seam (#1305 J1 (R26)) -----------------------------------------------------------
    //
    // The 2026-10-05 evening playtest's cart placer ran 94 route proofs: 2 passed and 63 refused
    // noCartRoute:link where the floor ran on, because the pre-R26 test demanded that a NavMesh.Raycast
    // between two consecutive path corners end exactly on the other corner, which a polygon border
    // fails. R26: a leg is a link only where it leaves the mesh. The scene around (300, 0, 0), floor top
    // y 0: one floor box x -44..8, z -4..4 (one continuous collider) and a 0.4 m wall 3 m high across it
    // on x = 0 with a 3 m doorway (z -1.5..1.5), wider than the cart. Two bakes clipped at x = 0
    // (SeamedNavMesh) meet in the doorway, within 0.5 m of that plane, with a sub-centimetre seam.
    // Premises: the walking path from the cart pose 40 m behind the seam to the door goal 4 m past it is
    // complete; two consecutive corners straddle the seam, both on walkable area, and the NavMesh.Raycast
    // from the near one stops at the border short of the far one. Prove passes; the pre-R26 test refused
    // noCartRoute:link there.
    private static readonly Vector3 SeamOrigin = new Vector3(300f, 0f, 0f);

    private static void RunSeam(Assembly assembly)
    {
        const string Row = "#1305 J1 (R26)";
        Vector3 o = SeamOrigin;
        var query = new Query(assembly);
        var root = new GameObject("CartRouteSeam");
        var seamed = new SeamedNavMesh(2, 1);
        try
        {
            Span(root, "Floor", o, -44f, 8f, -.5f, 0f, -4f, 4f);
            Span(root, "WallSouth", o, -.2f, .2f, 0f, 3f, -4f, -1.5f);
            Span(root, "WallNorth", o, -.2f, .2f, 0f, 3f, 1.5f, 4f);
            seamed.Build(root, new[] { MinMax(o, -46f, 0f, -2f, 4f, -6f, 6f), MinMax(o, 0f, 10f, -2f, 4f, -6f, 6f) },
                new[] { new SeamSpec(0, 1, 0, o) }, Row);
            float plane = (seamed.LowEnd[0].x + seamed.HighEnd[0].x) * .5f;
            Check(Mathf.Abs(plane - o.x) <= .5f, Row + " premise: the two bakes meet at their clip plane, local x 0, saw local x "
                + (plane - o.x).ToString("0.000") + " after " + seamed.Rebaked + " rebake(s)");

            Vector3 from = o + new Vector3(-40f, 0f, 0f), goal = o + new Vector3(4f, 0f, 0f);
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking) && walking.status == NavMeshPathStatus.PathComplete,
                Row + " premise: the walking path from the cart pose across the seam to the door goal is complete, saw " + walking.status);
            Vector3[] corners = walking.corners;
            string cornerList = string.Join(" ", corners.Select(c => (c - o).ToString("F3")));
            int cross = Array.FindIndex(corners, c => c.x > plane);
            Check(cross > 0, Row + " premise: two consecutive walking corners straddle the seam at local x "
                + (plane - o.x).ToString("0.000") + ", corners (local) [" + cornerList + "]");
            Vector3 near = corners[cross - 1], far = corners[cross];
            Check(NavMesh.SamplePosition(near, out NavMeshHit nearHit, .05f, NavMesh.AllAreas) && (nearHit.mask & 1) != 0
                && NavMesh.SamplePosition(far, out NavMeshHit farHit, .05f, NavMesh.AllAreas) && (farHit.mask & 1) != 0,
                Row + " premise: the corners either side of the seam, " + near.ToString("F3") + " and " + far.ToString("F3")
                + ", stand on walkable NavMesh");
            bool stopped = NavMesh.Raycast(near, far, out NavMeshHit border, NavMesh.AllAreas);
            Check(stopped && Flat(border.position, far) > SeamInset * .5f, Row + " premise: the NavMesh.Raycast from " + near.ToString("F3")
                + " stops at the border short of " + far.ToString("F3") + ", saw " + (stopped ? "a hit at " : "no hit, at ")
                + border.position.ToString("F3"));

            bool proven = query.Prove(from, goal, out string refusal);
            Check(proven, Row + ": the cart route through the doorway over continuous floor crosses a sub-centimetre NavMesh seam ("
                + Flat(near, far).ToString("0.000") + " m between its corners) and must prove; refused " + query.Describe(refusal)
                + "; walking corners (local) [" + cornerList + "]");
            Debug.Log("PASS CartRoutes/Seam: proved across seam at " + ((near + far) * .5f).ToString("F3") + " corners=" + query.Corners().Length
                + ", seam=" + seamed.Width[0].ToString("0.000") + "m, leg=" + Flat(near, far).ToString("0.000") + "m, links=" + seamed.Linked
                + ", rebaked=" + seamed.Rebaked);
        }
        finally
        {
            seamed.Release();
            Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
    }

    // ---- CartRoutes/SlopeLeg (#1305 J1 (R26)) -------------------------------------------------------
    //
    // A NavMesh path climbs a walkable slope without a corner: its string pulling is horizontal, so a
    // straight corridor over a ramp or a hump is one leg, and the straight 3D line between its two
    // corners runs through the air over the ramp's foot or through the hump under its crest. R26's link
    // test asks whether the leg leaves the mesh; a probe on that 3D line stands farther than its 1 m
    // reach from the floor there and finds no mesh, so a test that samples the line refuses a walkable
    // slope as a link. The probe must follow the mesh's height. The scene around (400, 0, 0), one
    // vanilla-agent bake, layer 8 boxes 4 m wide with no walls, every slope 1.5 m over 6 m (14.0
    // degrees, inside the motor's step, wheel-normal and pitch rules), slope boxes 2 m deep:
    //   * ramp, z -2..2: floor top y 0 over x -2..48, the ramp x 48..54, floor top y 1.5 over x 54..60;
    //     cart pose (0, 0, 0), goal (55.5, 1.5, 0);
    //   * hump, z 8..12: floor top y 0 over x -2..6, up to a 1.5 m crest at x 12, down to y 0 at x 18,
    //     floor top y 0 over x 18..26; cart pose (0, 0, 10), goal (24, 0, 10).
    // The ramp's lower flat is 48 m, not 6 m: between 6 m flats the straight line strays at most
    // rise x 6 / 18 = 0.5 m from the floor, while 48 m of flat and a goal 1.5 m onto the upper floor
    // put it rise x 48 / 55.5 = 1.30 m over the ramp's foot. Premises per case: the walking path is
    // complete with exactly 2 corners, and the straight line between them stands at least
    // SlopeGapPremise off the floor top somewhere (physics rays). Verdict: Prove passes in both cases.
    private static readonly Vector3 SlopeOrigin = new Vector3(400f, 0f, 0f);
    private const float SlopeGapPremise = 1.2f, SlopeDepth = 2f;

    /// <summary>A layer 8 box <see cref="SlopeDepth"/> deep whose top face runs from local (x0, y0) to (x1, y1) over z0..z1, local to <paramref name="origin"/>.</summary>
    private static GameObject Slope(GameObject parent, string name, Vector3 origin,
        float x0, float y0, float x1, float y1, float z0, float z1)
    {
        Vector3 run = new Vector3(x1 - x0, y1 - y0, 0f);
        Quaternion tilt = Quaternion.FromToRotation(Vector3.right, run);
        Vector3 top = origin + new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f);
        GameObject box = Box(parent, name, top - tilt * Vector3.up * (SlopeDepth * .5f), new Vector3(run.magnitude, SlopeDepth, z1 - z0));
        box.transform.rotation = tilt;
        return box;
    }

    /// <summary>
    /// #1305 J1 (R26): the straight leg's largest vertical distance from the floor top over or under
    /// it, physics only (a ray down from 10 m above each point, every 0.05 m), never the production
    /// link test.
    /// </summary>
    private static float LineGap(Vector3 a, Vector3 b, out Vector3 widest)
    {
        float gap = 0f;
        widest = a;
        int steps = Mathf.Max(1, Mathf.CeilToInt(Flat(a, b) / .05f));
        for (int k = 0; k <= steps; k++)
        {
            Vector3 point = Vector3.Lerp(a, b, k / (float)steps);
            if (!Physics.Raycast(point + Vector3.up * 10f, Vector3.down, out RaycastHit floor, 20f, 1 << 8, QueryTriggerInteraction.Ignore))
                continue;
            float off = Mathf.Abs(point.y - floor.point.y);
            if (off > gap) { gap = off; widest = point; }
        }
        return gap;
    }

    private static void RunSlopeLeg(Assembly assembly)
    {
        const string Row = "#1305 J1 (R26)";
        Vector3 o = SlopeOrigin;
        var query = new Query(assembly);
        var root = new GameObject("CartRouteSlopeLeg");
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        try
        {
            Span(root, "RampLow", o, -2f, 48f, -.5f, 0f, -2f, 2f);
            Slope(root, "Ramp", o, 48f, 0f, 54f, 1.5f, -2f, 2f);
            Span(root, "RampHigh", o, 54f, 60f, -.5f, 1.5f, -2f, 2f);
            Span(root, "HumpWest", o, -2f, 6f, -.5f, 0f, 8f, 12f);
            Slope(root, "HumpUp", o, 6f, 0f, 12f, 1.5f, 8f, 12f);
            Slope(root, "HumpDown", o, 12f, 1.5f, 18f, 0f, 8f, 12f);
            Span(root, "HumpEast", o, 18f, 26f, -.5f, 0f, 8f, 12f);
            mesh = BakeAgent(root, MinMax(o, -4f, 62f, -3f, 5f, -4f, 14f), out data, out _);

            string ProveLeg(string name, Vector3 from, Vector3 goal)
            {
                var walking = new NavMeshPath();
                Check(NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, walking) && walking.status == NavMeshPathStatus.PathComplete,
                    Row + " " + name + " premise: the walking path from the cart pose to the goal is complete, saw " + walking.status);
                Vector3[] corners = walking.corners;
                string cornerList = string.Join(" ", corners.Select(c => (c - o).ToString("F2")));
                Check(corners.Length == 2, Row + " " + name + " premise: the straight corridor's walking path is one leg of exactly 2"
                    + " corners, saw (local) [" + cornerList + "]");
                float gap = LineGap(corners[0], corners[1], out Vector3 widest);
                Check(gap >= SlopeGapPremise, Row + " " + name + " premise: the straight line between the two corners stands at least "
                    + SlopeGapPremise + " m off the floor somewhere, saw at most " + gap.ToString("0.00") + " m at local "
                    + (widest - o).ToString("F2") + ", corners (local) [" + cornerList + "]");
                bool proven = query.Prove(from, goal, out string refusal);
                Check(proven, Row + " " + name + ": the cart route over the walkable slope stays on the mesh between its two corners (the"
                    + " straight line stands " + gap.ToString("0.00") + " m off the floor at local " + (widest - o).ToString("F2")
                    + ") and must prove; refused " + query.Describe(refusal) + "; corners (local) [" + cornerList + "]");
                return name + " proved corners=" + corners.Length + " lineGap=" + gap.ToString("0.00") + "m";
            }

            string ramp = ProveLeg("ramp", o, o + new Vector3(55.5f, 1.5f, 0f));
            string hump = ProveLeg("hump", o + new Vector3(0f, 0f, 10f), o + new Vector3(24f, 0f, 10f));
            Debug.Log("PASS CartRoutes/SlopeLeg: " + ramp + "; " + hump);
        }
        finally
        {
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
            // refused for what it is, #1305 R26: a leg that leaves the mesh over the pit.
            NavMesh.RemoveLink(link);
            link = Link(0);
            Check(NavMesh.CalculatePath(from, goal, cartMask, masked)
                && masked.status == NavMeshPathStatus.PathComplete && OverPit(masked.corners),
                "a walkable-area link joins the floors inside the cart's mask");
            Check(!query.Prove(from, goal, out string walkableRefusal) && walkableRefusal == "noCartRoute:link",
                "#1262 P1, #1305 R26: a walkable-area link over the pit is still refused as a leg that leaves the mesh: " + walkableRefusal + " " + query.Where());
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
    // walkable area is inside the mask and is still caught by what it is (`link`, #1305 R26: its leg leaves the mesh over the pit).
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
            // #1305 J1 (R26): only a link over a real void, by the fixture's own physics test, is a pit link.
            float voidRun = FloorlessRun(start, end);
            if (voidRun < VoidPremiseMetres) continue;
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
                    + " over a " + voidRun.ToString("0.00") + " m floorless void accepted or wrong refusal: " + refusal + " " + query.Where());
                outcome = "rejected reason=" + refusal;
            }
            rows++;
            Debug.Log("PASS CartRoutes/LargeForkTileB: " + outcome + ", link=" + link.name + ", area=" + link.area
                + ", span=" + Vector3.Distance(start, end).ToString("0.00") + ", walking=PathComplete, surface=disconnected, void="
                + voidRun.ToString("0.00") + "m");
        }
        Check(rows > 0, "LargeForkTileB has no proven flat pit link over a real void (at least " + VoidPremiseMetres
            + " m with no floor, by physics); cannot claim the playtest mechanism");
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
    // vanilla collidersAndRoomMaskAndDefault). NewTile, Seal, Span, BakeAgent, MainDoor, Anchors and the
    // PastTheTileCap and NoFit scenes are internal: BreachContainerPlacementChecks (ContainerScan) builds on them.
    // =========================================================================================

    internal static DunGen.Tile NewTile(GameObject scene, string name)
    {
        var root = new GameObject(name);
        root.transform.SetParent(scene.transform, false);
        return root.AddComponent<DunGen.Tile>();
    }

    internal static void Seal(DunGen.Tile tile)
    {
        var renderers = tile.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        tile.OverrideAutomaticTileBounds = true;
        tile.TileBoundsOverride = bounds;
        tile.RecalculateBounds();
    }

    /// <summary>A layer 8 box over the given ranges, local to <paramref name="origin"/>.</summary>
    internal static GameObject Span(GameObject parent, string name, Vector3 origin,
        float x0, float x1, float y0, float y1, float z0, float z1)
        => Box(parent, name, origin + new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f),
            new Vector3(x1 - x0, y1 - y0, z1 - z0));

    /// <summary>#1305 J1 (R26): a bake box over the given ranges, local to <paramref name="origin"/>.</summary>
    private static Bounds MinMax(Vector3 origin, float x0, float x1, float y0, float y1, float z0, float z1)
    {
        var box = new Bounds();
        box.SetMinMax(origin + new Vector3(x0, y0, z0), origin + new Vector3(x1, y1, z1));
        return box;
    }

    /// <summary>The vanilla agent the spawn and seam scenes bake with: radius 0.35, height 1, slope 55.9, climb 0.8.</summary>
    private static NavMeshBuildSettings VanillaAgent()
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .35f;
        settings.agentHeight = 1f;
        settings.agentSlope = 55.9f;
        settings.agentClimb = .8f;
        settings.minRegionArea = 2f;
        return settings;
    }

    internal static NavMeshDataInstance BakeAgent(GameObject root, Bounds bounds, out NavMeshData data, out int agentTypeID)
    {
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(root.transform, 1 << 8,
            NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
        NavMeshBuildSettings settings = VanillaAgent();
        agentTypeID = settings.agentTypeID;
        data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        Check(data != null, root.name + " bake returned no data");
        return NavMesh.AddNavMeshData(data);
    }

    /// <summary>The main door: entrance 0, inside, standing at <paramref name="at"/>.</summary>
    internal static void MainDoor(GameObject scene, Vector3 at)
    {
        var door = new GameObject("InsideMainEntrance");
        door.transform.SetParent(scene.transform, false);
        door.transform.position = at;
        var entrance = door.AddComponent<FixtureEntrance>();
        entrance.entranceId = 0;
        entrance.isEntranceToBuilding = false;
        entrance.entrancePoint = door.transform;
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

    // #1305 J1 (R26): a link fixture's void, by physics: at least this much of the leg between the
    // link's two corners has no floor under it (the narrowest, Level1Flow's floor gap, is 0.5 m).
    private const float VoidPremiseMetres = .4f;

    /// <summary>
    /// #1305 J1 (R26): the fixtures' own floor test, physics only, never the production link test: the
    /// longest run of the straight leg from <paramref name="a"/> to <paramref name="b"/>, sampled every
    /// 0.05 m, with no layer 8 floor within 2 m under it.
    /// </summary>
    private static float FloorlessRun(Vector3 a, Vector3 b)
    {
        float length = Flat(a, b), run = 0f, longest = 0f;
        int steps = Mathf.Max(1, Mathf.CeilToInt(length / .05f));
        for (int k = 0; k <= steps; k++)
        {
            Vector3 point = Vector3.Lerp(a, b, k / (float)steps);
            bool floor = Physics.Raycast(point + Vector3.up * .5f, Vector3.down, 2.5f, 1 << 8, QueryTriggerInteraction.Ignore);
            run = floor ? 0f : run + length / steps;
            longest = Mathf.Max(longest, run);
        }
        return longest;
    }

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
    internal static class Anchors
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
    // noCartRoute:link at (-9.7,-225.8,132.0) to (12.1,-225.8,132.0). The scene replays it in world
    // coordinates, floor tops at y -225.8, walls 3 m high:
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

            // The log's two corners stand on the strip's and the corridor's NavMesh with a void between
            // them (no floor under the leg, by physics), and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(VowLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 E1 premise: the log's near corner " + VowLinkNear.ToString("F1") + " stands on the strip's NavMesh");
            Check(NavMesh.SamplePosition(VowLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 E1 premise: the log's far corner " + VowLinkFar.ToString("F1") + " stands on the corridor's NavMesh");
            float voidRun = FloorlessRun(nearEdge.position, farEdge.position);
            Check(voidRun >= VoidPremiseMetres, "#1305 E1 premise: a void with no floor lies across the leg between corners "
                + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2") + ", floorless run " + voidRun.ToString("0.00") + " m");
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
                && Vector3.Distance(query.RefusedAt, VowLinkNear) < .3f && Vector3.Distance(query.RefusedTo, VowLinkFar) < .3f,
                "#1305 E1 premise: Prove from the log's SmallPillarRoom pose to the main door refuses the log's link at "
                + VowLinkNear.ToString("F1") + " to " + VowLinkFar.ToString("F1") + ", saw " + pillarText);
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

            // The log's two corners stand on the corridor's and StartRoom's NavMesh with a void between
            // them (no floor under the leg, by physics), and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(TitanLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 C1 (D6) premise: the log's near corner " + TitanLinkNear.ToString("F1") + " stands on the corridor's NavMesh");
            Check(NavMesh.SamplePosition(TitanLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 C1 (D6) premise: the log's far corner " + TitanLinkFar.ToString("F1") + " stands on StartRoom's NavMesh");
            float voidRun = FloorlessRun(nearEdge.position, farEdge.position);
            Check(voidRun >= VoidPremiseMetres, "#1305 C1 (D6) premise: a void with no floor lies across the leg between corners "
                + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2") + ", floorless run " + voidRun.ToString("0.00") + " m");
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

            // The gap north of DoubleDoorRoom: an edge on each side, no floor between them (by physics),
            // and one link on the walkable area (inside the cart's mask) across it.
            Check(NavMesh.SamplePosition(o + new Vector3(0f, 0f, 32.6f), out NavMeshHit roomEdge, 1f, NavMesh.AllAreas),
                "#1271 D1 premise: DoubleDoorRoom's north doorway has NavMesh");
            Check(NavMesh.SamplePosition(o + new Vector3(0f, 0f, 33.5f), out NavMeshHit wingEdge, 1f, NavMesh.AllAreas),
                "#1271 D1 premise: SmallLRoom's south doorway has NavMesh");
            float gapRun = FloorlessRun(roomEdge.position, wingEdge.position);
            Check(wingEdge.position.z - roomEdge.position.z > .5f && gapRun >= VoidPremiseMetres,
                "#1271 D1 premise: no floor across the floor gap, edges " + roomEdge.position.ToString("F2") + " and " + wingEdge.position.ToString("F2")
                + ", floorless run " + gapRun.ToString("0.00") + " m");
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
    // (-6.85,-219.57,94.65), its break between (-12.5,-219.6,102.2) and (-12.5,-219.6,103.9); the
    // placer held that unproved pose and published PAYLOAD_SPAWN source=clearance-scan:Library(Clone)
    // entrancePath=86.6m band=in proved=0/8. The scene keeps the main door, Library's pose and its
    // break in world coordinates (floor tops at y -219.6, no walls); the log's other tiles and its six
    // breaks are laid out freely behind that one break:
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

            // The log's two corners stand on the island's and the north hall's NavMesh with a void between
            // them (no floor under the leg, by physics), and the one link on the walkable area joins exactly them.
            Check(NavMesh.SamplePosition(LibraryLinkNear, out NavMeshHit nearEdge, .3f, NavMesh.AllAreas),
                "#1305 H2 premise: the log's near corner " + LibraryLinkNear.ToString("F1") + " stands on the island's NavMesh");
            Check(NavMesh.SamplePosition(LibraryLinkFar, out NavMeshHit farEdge, .3f, NavMesh.AllAreas),
                "#1305 H2 premise: the log's far corner " + LibraryLinkFar.ToString("F1") + " stands on the north hall's NavMesh");
            float voidRun = FloorlessRun(nearEdge.position, farEdge.position);
            Check(voidRun >= VoidPremiseMetres, "#1305 H2 premise: a void with no floor lies across the break between corners "
                + nearEdge.position.ToString("F2") + " and " + farEdge.position.ToString("F2") + ", floorless run " + voidRun.ToString("0.00") + " m");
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
                + LibraryLinkNear.ToString("F1") + " to " + LibraryLinkFar.ToString("F1") + ", saw " + libraryText);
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

    // ---- CartRoutes/RendRound2 (#1305 J1 (R26), replay) ---------------------------------------------
    //
    // Rend (Manor) of the 2026-10-05 evening playtest: the placer ranked BirthdayRoomTile(Clone) first
    // (pose (14.77,-226.56,70.78), entrancePath 95.2 m), BathroomTileContainer second and
    // LibraryTile(Clone) third (pose (8.29,-219.54,86.07), 65.4 m); every ranked pose refused
    // noCartRoute:link on ordinary floor (Library at (7.4,-219.6,95.2) to (6.2,-219.6,95.2)), and the
    // main-entrance room's last resort, ManorStartRoomSmall(Clone) at (2.52,-212.56,57.53) yaw 270,
    // refused noCartRoute:link at (9.9,-212.6,58.8) to (10.1,-212.6,59.1) and spawned unproved
    // (PAYLOAD_SPAWN source=entrance-room:ManorStartRoomSmall(Clone):full entrancePath=15.6m
    // band=shallow proved=0/53 route=unproved:lastResort refusal=noCartRoute:link). The scene keeps the
    // three poses' x and z and flattens every floor onto the entrance storey (floor tops at y -212.56;
    // the log's storeys at -219.54 and -226.56 and the ramps between them are not modelled), walls 3 m
    // high:
    //   * ManorStartRoomSmall(Clone) x -3..10, z 52..64 round the last-resort pose, its east wall on
    //     x = 10 with a 3 m doorway (z 57.5..60.5) across the log's last-resort break;
    //   * floor that is no tile: a vestibule x 10..22, z 52..66 with the main door (a FixtureEntrance,
    //     entrance 0, inside) at (18, -212.56, 59), 15.6 m of walk from the last-resort pose;
    //   * BirthdayRoomTile(Clone) x 10..20, z 66..76 round its pose, through a 3 m doorway
    //     (x 13.5..16.5) in the wall on z = 66;
    //   * LibraryTile(Clone) x 0..14, z 76..92 round its pose, through a 3 m doorway (x 10.5..13.5) in
    //     the wall on z = 76 into BirthdayRoomTile.
    // Bathroom is left out and the walks are not the log's (the row prints the order). The four areas
    // are four bakes clipped at the walls' centre planes (SeamedNavMesh), and a floor collider that is
    // no tile runs 2 m either side of each wall plane through its doorway, as CartRoutes/Seam's one
    // floor runs across its seam; so each doorway is a sub-centimetre seam, as in CartRoutes/Seam, and
    // every ranked route and the last resort's crosses at least one. The row proves the two ranked log
    // poses (faced away from the door) and the last resort's (yaw 270) to the main door itself, then
    // runs the placer. R26: no ranked refusal and not the last resort's is noCartRoute:link (every route
    // crosses floor that runs on through the seams); a ranked pose proves and takes the cart
    // (clearance-scan, RouteProved), or every ranked refusal is physical (sweep, ledge, step, door or
    // turn; path is connectivity, not physics); never the unproved last resort while a ranked pose
    // proves. The pre-R26 test refused every one of them as a link, the log's outcome.
    private static readonly Vector3 RendOrigin = new Vector3(0f, -212.56f, 0f);
    private static readonly Vector3 RendDoor = new Vector3(18f, -212.56f, 59f);
    private static readonly Vector3 RendBirthdayPose = new Vector3(14.77f, -212.56f, 70.78f);
    private static readonly Vector3 RendLibraryPose = new Vector3(8.29f, -212.56f, 86.07f);
    private static readonly Vector3 RendLastResortPose = new Vector3(2.52f, -212.56f, 57.53f);
    private static readonly string[] PhysicalRefusals =
        { "noCartRoute:sweep", "noCartRoute:ledge", "noCartRoute:step", "noCartRoute:door", "noCartRoute:turn" };

    private static void RunRendRound2(Assembly assembly)
    {
        const string Row = "#1305 J1 (R26) Rend";
        Vector3 o = RendOrigin;
        var placer = new Placer(assembly);
        var query = new Query(assembly);
        float lift = SpawnLift(assembly);
        var scene = new GameObject("CartRouteRendRound2");
        var seamed = new SeamedNavMesh(4, 3);
        object spawn = null;
        try
        {
            DunGen.Tile start = NewTile(scene, "ManorStartRoomSmall(Clone)");
            Span(start.gameObject, "Floor", o, -3f, 10f, -.5f, 0f, 52f, 64f);
            Span(start.gameObject, "WallEastSouth", o, 9.8f, 10.2f, 0f, 3f, 52f, 57.5f);
            Span(start.gameObject, "WallEastNorth", o, 9.8f, 10.2f, 0f, 3f, 60.5f, 64f);
            var floors = new GameObject("Floors");
            floors.transform.SetParent(scene.transform, false);
            Span(floors, "Vestibule", o, 10f, 22f, -.5f, 0f, 52f, 66f);
            // One floor collider across each doorway's seam plane, as CartRoutes/Seam's floor crosses its seam.
            Span(floors, "ThresholdEast", o, 8f, 12f, -.5f, 0f, 57.5f, 60.5f);
            Span(floors, "ThresholdBirthday", o, 13.5f, 16.5f, -.5f, 0f, 64f, 68f);
            Span(floors, "ThresholdLibrary", o, 10.5f, 13.5f, -.5f, 0f, 74f, 78f);
            DunGen.Tile birthday = NewTile(scene, "BirthdayRoomTile(Clone)");
            Span(birthday.gameObject, "Floor", o, 10f, 20f, -.5f, 0f, 66f, 76f);
            Span(birthday.gameObject, "WallSouthWest", o, 10f, 13.5f, 0f, 3f, 65.8f, 66.2f);
            Span(birthday.gameObject, "WallSouthEast", o, 16.5f, 20f, 0f, 3f, 65.8f, 66.2f);
            Span(birthday.gameObject, "WallNorthEast", o, 13.5f, 20f, 0f, 3f, 75.8f, 76.2f);
            DunGen.Tile library = NewTile(scene, "LibraryTile(Clone)");
            Span(library.gameObject, "Floor", o, 0f, 14f, -.5f, 0f, 76f, 92f);
            Span(library.gameObject, "WallSouthWest", o, 0f, 10.5f, 0f, 3f, 75.8f, 76.2f);
            var tiles = new List<DunGen.Tile> { start, birthday, library };
            foreach (var tile in tiles) Seal(tile);
            // Bakes: 0 ManorStartRoomSmall, 1 the vestibule, 2 BirthdayRoomTile, 3 LibraryTile.
            var seams = new[]
            {
                new SeamSpec(0, 1, 0, o + new Vector3(10f, 0f, 59f)),
                new SeamSpec(1, 2, 2, o + new Vector3(15f, 0f, 66f)),
                new SeamSpec(2, 3, 2, o + new Vector3(12f, 0f, 76f)),
            };
            seamed.Build(scene, new[]
            {
                MinMax(o, -5f, 10f, -2f, 4f, 50f, 64f),
                MinMax(o, 10f, 24f, -2f, 4f, 50f, 66f),
                MinMax(o, 10f, 20f, -2f, 4f, 66f, 76f),
                MinMax(o, -2f, 14f, -2f, 4f, 76f, 94f),
            }, seams, Row);

            var host = new GameObject("InsideMainEntrance");
            host.transform.SetParent(scene.transform, false);
            host.transform.position = RendDoor;
            var entrance = host.AddComponent<FixtureEntrance>();
            entrance.entranceId = 0;
            entrance.isEntranceToBuilding = false;
            entrance.entrancePoint = host.transform;
            var entrances = new List<Vector3> { RendDoor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, RendDoor) < .01f,
                Row + " premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            string ranking = string.Join(" ", order.Select(c => "'" + c.Name + "'(" + (c.Room ? "room" : "transit") + ","
                + c.Walk.ToString("0.0") + "m" + (c.Walkable ? "" : ",unwalkable") + ")"));
            Check(order.Count == 2 && order.All(c => c.Walkable) && order.Any(c => c.Name == birthday.name) && order.Any(c => c.Name == library.name),
                Row + " premise: the ranked candidates are BirthdayRoomTile and LibraryTile, each walking to the main door across the doorway seams: " + ranking);

            // The log's poses, each proved to the main door by the haul's own oracle.
            var ranked = new List<string>();
            bool rankedProves = false, rankedPhysical = true, linked = false;
            foreach (var (tile, pose) in new[] { (birthday, RendBirthdayPose), (library, RendLibraryPose) })
            {
                bool proven = query.Prove(pose + Vector3.up * lift, RendDoor, out string refusal);
                rankedProves |= proven;
                rankedPhysical &= proven || Array.IndexOf(PhysicalRefusals, refusal) >= 0;
                linked |= !proven && refusal == "noCartRoute:link";
                ranked.Add(tile.name + "=" + (proven ? "proven" : query.Describe(refusal)));
            }
            bool lastProven = query.Prove(RendLastResortPose + Vector3.up * lift, Quaternion.Euler(0f, 270f, 0f), RendDoor, out string lastRefusal);
            string lastText = start.name + "=" + (lastProven ? "proven" : query.Describe(lastRefusal));
            linked |= !lastProven && lastRefusal == "noCartRoute:link";

            Anchors.Reset();
            spawn = placer.Resolve(tiles, entrances);
            string tileName = placer.Read<string>(spawn, "TileName");
            string source = placer.Read<string>(spawn, "Source");
            bool routeProved = placer.Read<bool>(spawn, "RouteProved");
            int proofs = placer.Read<int>(spawn, "RouteProofs");
            string routeRefusal = placer.Read<string>(spawn, "RouteRefusal");
            string saw = "TileName='" + tileName + "' Source=" + source + " RouteProved=" + routeProved + " RouteProofs=" + proofs
                + " RouteRefusal=" + (routeRefusal ?? "null") + "; ranked [" + string.Join(" ", ranked) + "]; lastResort " + lastText
                + "; order " + ranking;
            Check(!linked && routeRefusal != "noCartRoute:link", Row + ": a ranked pose, the last resort or the placer refused"
                + " noCartRoute:link where the floor runs on through the doorway seams, saw " + saw);
            bool unprovedLastResort = !routeProved && (source == "entrance-room" || source == "entrance-floor");
            Check(!(unprovedLastResort && rankedProves),
                Row + ": the cart spawned on the unproved main-entrance last resort while a ranked pose proves, saw " + saw);
            Check((source == "clearance-scan" && routeProved) || rankedPhysical,
                Row + ": no ranked pose took the cart with its route proved across the doorway seams, and not every ranked refusal is"
                + " physical (sweep, ledge, step, door or turn), saw " + saw);
            Debug.Log("PASS CartRoutes/RendRound2: tile='" + tileName + "' source=" + source + " proved=" + (routeProved ? 1 : 0) + "/" + proofs
                + " order=" + ranking + "; ranked [" + string.Join(" ", ranked) + "]; lastResort " + lastText
                + "; seams=" + seams.Length + " widths=[" + seamed.Widths() + "] links=" + seamed.Linked + " rebaked=" + seamed.Rebaked);
        }
        finally
        {
            if (spawn != null) placer.Release(spawn);
            Anchors.Reset();
            seamed.Release();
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

    /// <summary>
    /// The scene above with <paramref name="closets"/> closets: StartRoom, the closets, then LoadingHallway, sealed and baked,
    /// with the main door at <paramref name="anchor"/>. Returns the tiles in that order.
    /// </summary>
    internal static List<DunGen.Tile> BuildCapScene(GameObject scene, int closets,
        out NavMeshDataInstance mesh, out NavMeshData data, out Vector3 anchor)
    {
        Vector3 o = CapOrigin;
        DunGen.Tile start = NewTile(scene, "StartRoom(Clone)");
        Span(start.gameObject, "Floor", o, -6f, 0f, -.5f, 0f, -6f, 6f);
        DunGen.Tile hall = NewTile(scene, "LoadingHallway(Clone)");
        Span(hall.gameObject, "Floor", o, 0f, 8f, -.5f, 0f, -4f, 4f);
        var tiles = new List<DunGen.Tile> { start };
        for (int k = 0; k < closets; k++)
        {
            DunGen.Tile closet = NewTile(scene, "Closet" + k.ToString("00") + "(Clone)");
            float x0 = -6f + 1.9f * k;
            Span(closet.gameObject, "Floor", o, x0, x0 + 1.9f, -.5f, 0f, 6f, 19f);
            tiles.Add(closet);
        }
        tiles.Add(hall);
        foreach (var tile in tiles) Seal(tile);
        mesh = BakeAgent(scene, new Bounds(o + new Vector3(17.75f, 1f, 6.5f), new Vector3(52f, 6f, 28f)), out data, out _);
        anchor = o + new Vector3(-3f, 0f, 0f);
        MainDoor(scene, anchor);
        return tiles;
    }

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
            var tiles = BuildCapScene(scene, CapClosets, out mesh, out data, out Vector3 anchor);
            DunGen.Tile hall = tiles[tiles.Count - 1];
            var entrances = new List<Vector3> { anchor };
            Vector3 goal = placer.MainDoor();
            Check(Vector3.Distance(goal, anchor) < .01f,
                "#1305 premise: the squad's insideMain resolver answers this row's entrance 0, the main door, saw " + goal.ToString("F2"));

            Anchors.Reset();
            var order = placer.Order(tiles, entrances);
            int hallRank = order.FindIndex(c => c.Name == hall.name);
            Check(hall.name == "LoadingHallway(Clone)" && order.Count == CapClosets + 1 && hallRank >= 0 && !order[hallRank].Room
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

    /// <summary>
    /// The scene above: StartRoom, then the closets, sealed and baked, with the main door at <paramref name="anchor"/>.
    /// Returns the tiles in that order.
    /// </summary>
    internal static List<DunGen.Tile> BuildNoFitScene(GameObject scene,
        out NavMeshDataInstance mesh, out NavMeshData data, out Vector3 anchor)
    {
        Vector3 o = NoFitOrigin;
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
        anchor = o + new Vector3(0f, 0f, -4f);
        MainDoor(scene, anchor);
        return tiles;
    }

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
            var tiles = BuildNoFitScene(scene, out mesh, out data, out Vector3 anchor);
            DunGen.Tile start = tiles[0];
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
