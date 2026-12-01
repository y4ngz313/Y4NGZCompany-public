using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;

// #1305: the one landing judge, per cached moon. BlacksiteLandingSearch decides the landing once,
// before flight, and seals it as a BlacksiteLandingPlan: ground where the full ship fits and its
// drop, staging and entrance legs are proven at the pose, else a hover over the first rope foot the
// outside navmesh flood reaches with a clear corridor (the nearest obstructed one when none has).
// There is no deadline and no fly-over fallback, so every cached moon must end in a plan. Passes,
// each a whole search on the moon's real geometry and navigation:
//
// 1. THE JUDGE PASS (4 ms slices) asserts Found, the moon's mode (Ground: Vow, Adamance, Rend; Hover:
//    Experimentation, Assurance; Either: Titan, Landslide), the plan's invariants (six egress slots, a
//    foot on outside navigation, one approach), a ground plan inside the 6 s ground share, a hover
//    plan reached because the ground share expired or its sites ran out, and the corridor: a ground
//    plan's altitude is the one Clear proves; a hover plan's is that too when CorridorClear, else
//    MaxAltitude over a corridor Clear refuses.
// 2. THE SLICE-BUDGET ROWS re-run the search at 2 ms and 8 ms; the plan (mode, origin, yaw, foot) and
//    the step counters (approaches, support rays, hull queries) must equal the 4 ms pass's.
// 3. THE BLOCKED PASSES put a slab over the plan's descent column, then a wall across its corridor,
//    and run the search again: it must still end in a plan, a clear one must fly clear of the
//    obstacle; a ground plan is always clear and a hover plan reports CorridorClear honestly (the
//    corridor is a movement obligation, never a reason a foot does not exist).
// 4. LANDSLIDE ONLY: the live touchdown's site (yaw 265.5, the live pose, and 270.5, this fixture's
//    base-accepted pose) replayed through the search's own TryAccess: neither may be accepted, and
//    a pose that reaches the drop leg must be refused on it, blocked by moon geometry within 2 m of
//    where live touchdown's drop-to-staging walk struck Cube (28). At least one pose must reach it.
// 5. REPEAT VISITS (#1788): disabled and first-miss jobs must reproduce the judge pose and counters;
//    a hit re-proves the same pose for less work; a hull obstruction makes it stale and a full search
//    must replace the stored pose. Each visit runs in 4 ms editor-update slices after all older passes.
//
// Every pass prints one `JUDGE <moon> pass=...` line (outcome, mode, origin, yaw, foot, slices,
// fixture wall seconds, support rays, hull queries) for before/after tables. An entrance lifted 200 m
// must end the search within three slices with its own refusal, `[UAT][Landing] outcome=none`.
// No extracted game assets are committed or packaged; the scenes come from the local fixture cache.
public static class BlacksiteLandingJudgeChecks
{
    private const string Pending = "BlacksiteLandingJudgeChecks.Pending";
    private const int Mask = 2305, Members = 6;
    private static readonly Vector3 CrewShip = new Vector3(1.27f, .28f, -7.5f);
    private static readonly string[] GroundMoons = { "Level3Vow", "Level10Adamance", "Level5Rend" };
    private static readonly string[] HoverMoons = { "Level1Experimentation", "Level2Assurance" };
    private static readonly string[] EitherMoons = { "Level8Titan", "Landslide" };

    // One 91 fps frame per Advance (Test 3's measured rate); only the [UAT][Landing] line's seconds=.
    private const float SimulatedFrameSeconds = 1f / 91f;
    // The runtime's default slice, its outside-ship slice, and twice the default.
    private const double SliceMilliseconds = 4d, WideSliceMilliseconds = 8d;
    private const double NarrowSliceMilliseconds = BlacksiteLandingSearch.OutsideShipSliceMilliseconds;
    // #1293 P2: Rend cast 175,396 support rays before the cabin pre-test and 78,346 with it.
    private const int RendSupportRayCeiling = 120000;
    // The ground share hands over at the first Step past 6 s of work; one Step is far below 0.1 s.
    private const float GroundHandoffCeilingSeconds = BlacksiteLandingSearch.GroundShareSeconds + .1f;
    private const int EarlyRefusalSlices = 3;

    private static GameObject prefab;
    private static AssetBundle bundle;
    private static NavMeshData data;
    private static NavMeshDataInstance mesh;
    private static BlacksiteLandingSearch search;
    private static float simulated;
    private static double sliceMilliseconds, searchMilliseconds;
    private static int slices, overBudgetSlices;
    private static double worstSliceMilliseconds;
    private static System.Diagnostics.Stopwatch passWatch;
    private enum Pass { Judge, NarrowSlices, WideSlices, BlockedColumn, BlockedCorridor }
    private static Pass pass;
    private static string judgeLine, landingLine, refusalLine, corridorLine, budgetLine, judgeOutcome, replayLine;
    private static Vector3 site;
    private static Quaternion siteYaw;
    private static GameObject blocker;
    private static Vector3 mainEntrance;
    private static BlacksiteEntranceApproach entrance;
    private static Vector3[] nodes;

    private static int judgeSupportRays, judgeHullQueries, revisitVisit;
    private static readonly BlacksiteLandingCacheHeader RevisitHeader =
        new BlacksiteLandingCacheHeader("fixture", "fixture-ship-hash", BlacksiteLandingSearch.LandingPolicyVersion);
    private static readonly List<string> revisitLogs = new List<string>();
    private static readonly List<string> revisitLines = new List<string>(5);
    private static BlacksiteLandingPlacementCache revisitCache;
    private static BlacksiteLandingCacheKey revisitKey;
    private static BlacksiteLandingPlacementJob revisitJob;
    private static BlacksiteLandingPlan firstVisitPlan;
    private static float firstVisitWorkSeconds;
    private static string revisitDirectory;
    private static GameObject revisitBlocker;
    private static System.Diagnostics.Stopwatch revisitWatch;

    private static string Moon
    {
        get
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-blacksiteMoon");
            return index < 0 ? "Level3Vow" : args[index + 1];
        }
    }
    private static float FootToDeck => BlacksiteLandingGearPolicy.DefaultFootToDeck;

    [InitializeOnLoadMethod]
    private static void Resume()
    {
        EditorApplication.playModeStateChanged -= Changed;
        EditorApplication.playModeStateChanged += Changed;
    }

    public static void Run()
    {
        if (!EditorApplication.isPlaying)
        {
            SessionState.SetBool(Pending, true);
            EditorSceneManager.OpenScene("Assets/Moons/" + Moon + ".unity");
            EditorApplication.EnterPlaymode(); return;
        }
        Begin();
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false); Begin();
    }

    private static void Begin()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            bundle = AssetBundle.LoadFromFile(args[Array.IndexOf(args, "-blacksiteBundlePath") + 1]);
            if (bundle == null) throw new Exception("Missing ship bundle");
            prefab = null;
            foreach (var item in bundle.LoadAllAssets<GameObject>()) if (item.name == "BlacksiteShip") prefab = item;
            if (!BlacksiteLandingGeometry.ConfigureShip(prefab.transform, out var versionWhy)) throw new Exception(versionWhy);
            string guid = File.ReadAllText(Path.Combine(Application.dataPath, "Moons/" + Moon + ".navguid"));
            data = AssetDatabase.LoadAssetAtPath<NavMeshData>(AssetDatabase.GUIDToAssetPath(guid));
            Transform surface = null;
            foreach (var t in Object.FindObjectsOfType<Transform>()) if (t.name == "FixtureNavSurface") surface = t;
            mesh = NavMesh.AddNavMeshData(data, surface.position, surface.rotation);
            Physics.SyncTransforms();
            var all = Object.FindObjectsOfType<Transform>();
            BlacksiteLandingSearchChecks.RegisterLadders(all);
            mainEntrance = all.Single(t => t.name == "FixtureMainEntrance").position;
            nodes = all.Where(t => t.name.StartsWith("FixtureOutsideNode")).Select(t => t.position).ToArray();
            if (!GroundMoons.Contains(Moon) && !HoverMoons.Contains(Moon) && !EitherMoons.Contains(Moon))
                throw new Exception(Moon + " is not in any expectation set; add it with its measured outcome");
            // The landing job's one entrance approach, resolved as the runtime resolves it.
            entrance = BlacksiteLandingGeometry.ResolveEntranceApproach(mainEntrance, Mask,
                () => BlacksiteLandingGeometry.OutsideReach(nodes, mainEntrance, Mask));
            Debug.Log("ENTRANCE " + Moon + " " + entrance);
            if (!entrance.Resolved) throw new Exception(Moon + " main entrance has no approach: " + entrance.Verdict);
            RequireEarlyEntranceRefusal();
            StartPass(Pass.Judge);
        }
        catch (Exception e) { Finish(e); }
    }

    // #874 plan B: an entrance with no approach ends the search before any candidate, hull or cable
    // work, with the approach's own refusal. The anchor is the real entrance lifted 200 m.
    private static void RequireEarlyEntranceRefusal()
    {
        var lifted = BlacksiteLandingGeometry.ResolveEntranceApproach(mainEntrance + Vector3.up * 200f, Mask,
            () => BlacksiteLandingGeometry.OutsideReach(nodes, mainEntrance, Mask));
        if (lifted.Resolved || !lifted.Verdict.StartsWith("no nav in bound"))
            throw new Exception(Moon + " a lifted entrance must be refused as no nav in bound: " + lifted);
        var refused = new BlacksiteLandingSearch(lifted, CrewShip, nodes, Mask, FootToDeck, Members);
        int advanced = 0;
        for (; advanced < EarlyRefusalSlices && !refused.Complete; advanced++) refused.Advance();
        if (!refused.Complete || refused.Found || refused.Slices > EarlyRefusalSlices)
            throw new Exception(Moon + " an unresolvable entrance did not end the landing search within " + EarlyRefusalSlices
                + " slices: complete=" + refused.Complete + ", found=" + refused.Found + ", " + refused.Summary);
        if (refused.FailureReason != lifted.Refusal || refused.CandidateCount != 0 || refused.SupportRays != 0 || refused.HullQueries != 0)
            throw new Exception(Moon + " an unresolvable entrance must refuse before any candidate, hull or cable work with its own reason: "
                + refused.FailureReason + ", " + refused.Summary);
        refusalLine = BlacksiteLandingSearch.FormatLandingLine("none", refused.FailureReason, advanced * SimulatedFrameSeconds,
            refused.Slices, refused.MaxSliceMilliseconds, refused.Approaches, null, null, refused.LipNavGap);
        Debug.Log("[UAT][Landing] " + refusalLine);
        RequireShape(refusalLine, "none");
    }

    private static void StartPass(Pass next)
    {
        pass = next;
        simulated = 0f; slices = 0; overBudgetSlices = 0; worstSliceMilliseconds = 0d; searchMilliseconds = 0d;
        sliceMilliseconds = next == Pass.NarrowSlices ? NarrowSliceMilliseconds : next == Pass.WideSlices ? WideSliceMilliseconds : SliceMilliseconds;
        // The slab sits below the corridor's floor so every rung's column is blocked; the wall spans
        // every rung of the leg, so the judge pass's pose can only be refused, never lifted past it.
        if (next == Pass.BlockedColumn)
            blocker = Block("UnknownColumnSlab", site + Vector3.up * (BlacksiteFlightCorridor.MinAltitude * .5f), Quaternion.identity, new Vector3(40, 1, 40));
        else if (next == Pass.BlockedCorridor)
            blocker = Block("UnknownCorridorWall", site + Vector3.up * ((BlacksiteFlightCorridor.MinAltitude + BlacksiteFlightCorridor.MaxAltitude) * .5f) + BlacksiteFlightCorridor.Heading(siteYaw) * 90f,
                Quaternion.LookRotation(BlacksiteFlightCorridor.Heading(siteYaw)), new Vector3(60, 60, 1));
        search = new BlacksiteLandingSearch(entrance, CrewShip, nodes, Mask, FootToDeck, Members);
        passWatch = System.Diagnostics.Stopwatch.StartNew();
        EditorApplication.update += Step;
    }

    private static void Step()
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            search.Advance(sliceMilliseconds);
            double milliseconds = clock.Elapsed.TotalMilliseconds;
            searchMilliseconds += milliseconds;
            slices++;
            simulated += SimulatedFrameSeconds;
            if (milliseconds > sliceMilliseconds) overBudgetSlices++;
            worstSliceMilliseconds = Math.Max(worstSliceMilliseconds, milliseconds);
            if (!search.Complete) return;
            EditorApplication.update -= Step;
            passWatch.Stop();
            Debug.Log("ASYNC SEARCH " + Moon + " (" + Token + " pass) " + search.Summary + ", slicesOver"
                + sliceMilliseconds.ToString("0") + "ms=" + overBudgetSlices + ", worstSliceMs=" + worstSliceMilliseconds.ToString("0.00"));
            if (pass == Pass.Judge) JudgeOutcome();
            else if (pass == Pass.NarrowSlices || pass == Pass.WideSlices) JudgeSliceBudget();
            else JudgeBlocked();
        }
        catch (Exception e) { EditorApplication.update -= Step; Finish(e); }
    }

    private static string Token => pass == Pass.Judge ? "judge" : pass == Pass.NarrowSlices ? "narrowSlices" : pass == Pass.WideSlices ? "wideSlices"
        : pass == Pass.BlockedColumn ? "blockedColumn" : "blockedCorridor";

    // The machine-greppable per-pass line; `none` fields when the search sealed no plan.
    private static string PassLine()
    {
        bool found = search.Found; var plan = search.Plan;
        string line = "JUDGE " + Moon + " pass=" + Token + " sliceMs=" + sliceMilliseconds.ToString("0")
            + " outcome=" + (found ? plan.Hover ? "hover" : "ground" : "none") + " mode=" + (found ? plan.Hover ? "hover" : "ground" : "none")
            + " origin=" + (found ? plan.Origin.ToString("F2") : "none") + " yaw=" + (found ? plan.Rotation.eulerAngles.y.ToString("0.0") : "none")
            + " foot=" + (found ? plan.Foot.ToString("F2") : "none") + " corridor=" + (found ? plan.CorridorClear ? "clear" : "obstructed" : "none")
            + " altitude=" + (found ? plan.Access.Altitude.ToString("0") : "none")
            + " slices=" + search.Slices + " wallSeconds=" + passWatch.Elapsed.TotalSeconds.ToString("0.00")
            + " searchSeconds=" + (searchMilliseconds / 1000d).ToString("0.00")
            + " supportRays=" + search.SupportRays + " hullQueries=" + search.HullQueries + " work=" + search.WorkSeconds.ToString("0.000") + "s";
        Debug.Log(line);
        return line;
    }

    // Every found plan, whatever the pass: one approach (the first pose through the chain is the
    // answer, #1283 S7a), exactly six egress slots (the release indexes one per member), a foot on
    // the outside navigation, and the corridor the plan says it flies.
    private static string RequirePlan()
    {
        if (!search.Found)
            throw new Exception(Moon + " " + Token + ": the landing search ended with no plan: " + (search.FailureReason ?? "none") + ", " + search.Summary);
        var plan = search.Plan;
        string outcome = plan.Hover ? "hover" : "ground";
        if (search.Approaches != 1)
            throw new Exception(Moon + " " + Token + ": the landing search kept searching after its first accepted pose: approaches=" + search.Approaches + ", " + search.Summary);
        if (plan.Egress == null || plan.Egress.Length != Members)
            throw new Exception(Moon + " " + Token + ": the " + outcome + " plan carries " + (plan.Egress?.Length ?? 0) + " egress slots for " + Members + " members");
        if (!BlacksiteLandingGeometry.TryFloorNav(plan.Foot, Mask, out _, .6f))
            throw new Exception(Moon + " " + Token + ": the " + outcome + " plan's foot " + plan.Foot.ToString("F2") + " has no supported outside navigation");
        bool clear = BlacksiteFlightCorridor.Clear(plan.Origin, plan.Rotation, Mask, null, out float proven, out string corridorWhy);
        if (!plan.Hover || plan.CorridorClear)
        {
            if (!plan.CorridorClear || !clear || proven != plan.Access.Altitude || plan.Access.Altitude < BlacksiteFlightCorridor.MinAltitude)
                throw new Exception(Moon + " " + Token + ": the " + outcome + " plan's corridor is not the proven one: corridorClear=" + plan.CorridorClear
                    + " altitude=" + plan.Access.Altitude + " proven=" + (clear ? proven.ToString() : corridorWhy) + " (origin=" + plan.Origin.ToString("F2")
                    + ", yaw=" + plan.Rotation.eulerAngles.y.ToString("0.0") + ")");
        }
        else if (plan.Access.Altitude != BlacksiteFlightCorridor.MaxAltitude || clear)
            throw new Exception(Moon + " " + Token + ": an obstructed hover plan must fly MaxAltitude over a corridor Clear refuses: altitude=" + plan.Access.Altitude
                + " clear=" + clear + " (origin=" + plan.Origin.ToString("F2") + ")");
        return outcome;
    }

    private static void JudgeOutcome()
    {
        try
        {
            judgeLine = PassLine();
            string outcome = RequirePlan();
            if (GroundMoons.Contains(Moon) && outcome != "ground")
                throw new Exception(Moon + " must accept a GROUND landing, not " + outcome + ": " + search.Summary);
            if (HoverMoons.Contains(Moon) && outcome != "hover")
                throw new Exception(Moon + " was measured as a hover moon and now reports " + outcome + "; re-measure the expectation sets: " + search.Summary);
            if (outcome == "ground")
            {
                if (search.WorkSeconds > BlacksiteLandingSearch.GroundShareSeconds)
                    throw new Exception(Moon + " accepted ground only after the " + BlacksiteLandingSearch.GroundShareSeconds + "s ground share: work="
                        + search.WorkSeconds.ToString("0.00") + "s over " + slices + " slices");
                if (Moon == "Level5Rend" && search.SupportRays >= RendSupportRayCeiling)
                    throw new Exception(Moon + " cast " + search.SupportRays + " support rays, ceiling " + RendSupportRayCeiling + " (#1293 P2): " + search.Summary);
            }
            else
            {
                // Hover only BECAUSE the ground phase ended: its share ran out, or it tried every site.
                Debug.Log("HANDOFF " + Moon + " groundWork=" + search.GroundWorkSeconds.ToString("0.000") + "s groundShareExpired=" + search.GroundShareExpired
                    + " groundSitesLeft=" + search.GroundSitesLeft);
                if (search.GroundShareExpired ? search.GroundWorkSeconds <= BlacksiteLandingSearch.GroundShareSeconds : search.GroundSitesLeft != 0)
                    throw new Exception(Moon + " reached hover with its ground phase neither expired nor exhausted: groundShareExpired=" + search.GroundShareExpired
                        + ", groundWork=" + search.GroundWorkSeconds.ToString("0.00") + "s, groundSitesLeft=" + search.GroundSitesLeft + ", " + search.Summary);
                if (!(search.GroundWorkSeconds <= GroundHandoffCeilingSeconds))
                    throw new Exception(Moon + " handed over to hover after " + search.GroundWorkSeconds.ToString("0.000") + " s of ground work, past the share plus one step ("
                        + GroundHandoffCeilingSeconds.ToString("0.0") + " s): " + search.Summary);
            }
            var plan = search.Plan;
            landingLine = BlacksiteLandingSearch.FormatLandingLine(outcome, search.FailureReason, simulated, search.Slices,
                search.MaxSliceMilliseconds, search.Approaches, plan.Foot, plan.Origin, search.LipNavGap);
            Debug.Log("[UAT][Landing] " + landingLine);
            RequireShape(landingLine, outcome);
            site = plan.Origin; siteYaw = plan.Rotation;
            judgeOutcome = Outcome(search);
            budgetLine = "sliceMs=" + SliceMilliseconds.ToString("0") + " slices=" + slices;
            Debug.Log("BUDGET " + Moon + " " + budgetLine + " " + judgeOutcome);
            judgeSupportRays = search.SupportRays; judgeHullQueries = search.HullQueries;
            StartPass(Pass.NarrowSlices);
        }
        catch (Exception e) { Finish(e); }
    }

    // #1271 S5: on the work clock the plan is a function of the moon alone, so a 2 ms and an 8 ms
    // search seal the 4 ms pass's plan with the same step counters; only the slice count moves.
    private static void JudgeSliceBudget()
    {
        try
        {
            PassLine();
            string outcome = Outcome(search), line = "sliceMs=" + sliceMilliseconds.ToString("0") + " slices=" + slices;
            Debug.Log("BUDGET " + Moon + " " + line + " " + outcome);
            if (outcome != judgeOutcome)
                throw new Exception(Moon + " the landing plan depends on the slice budget: " + line + " gave [" + outcome + "], the "
                    + SliceMilliseconds.ToString("0") + " ms judge pass gave [" + judgeOutcome + "]");
            budgetLine += "; " + line;
            if (pass == Pass.NarrowSlices) { StartPass(Pass.WideSlices); return; }
            budgetLine += " " + judgeOutcome;
            StartPass(Pass.BlockedColumn);
        }
        catch (Exception e) { Finish(e); }
    }

    private static string Outcome(BlacksiteLandingSearch s)
    {
        var plan = s.Plan;
        return "found=" + s.Found + " mode=" + (s.Found ? plan.Hover ? "hover" : "ground" : "none")
            + " origin=" + (s.Found ? plan.Origin.ToString("F4") : "none") + " yaw=" + (s.Found ? plan.Rotation.eulerAngles.y.ToString("F3") : "none")
            + " foot=" + (s.Found ? plan.Foot.ToString("F4") : "none")
            + " approaches=" + s.Approaches + " supportRays=" + s.SupportRays + " hullQueries=" + s.HullQueries;
    }

    // The unknown obstacle, on the Default layer the search mask includes, like any moon prop.
    private static GameObject Block(string name, Vector3 at, Quaternion facing, Vector3 size)
    {
        var go = new GameObject(name); go.transform.SetPositionAndRotation(at, facing);
        go.AddComponent<BoxCollider>().size = size; Physics.SyncTransforms(); return go;
    }

    // One unknown obstacle over the judge pass's pose; the search must still seal a plan.
    private static void JudgeBlocked()
    {
        try
        {
            PassLine();
            var collider = blocker.GetComponent<Collider>();
            if (BlacksiteFlightCorridor.Clear(site, siteYaw, Mask, null, out _, out string blockedWhy))
                throw new Exception(Moon + " " + Token + ": the sweep did not see the obstacle on the judge pass's corridor");
            string outcome = RequirePlan();
            var plan = search.Plan;
            float altitude = plan.Access.Altitude;
            if (plan.CorridorClear)
            {
                if (!BlacksiteLandingCombatChecks.FlightClear(plan.Origin, plan.Rotation, altitude, Mask, collider, out string flownWhy))
                    throw new Exception(Moon + " " + Token + ": the flown corridor crosses the obstacle: " + flownWhy);
                if (!BlacksiteLandingCombatChecks.FlightShape(plan.Origin, plan.Rotation, altitude, out string shapeWhy))
                    throw new Exception(Moon + " " + Token + ": the departure does not climb the column before the leg: " + shapeWhy);
            }
            string line = Token + ": outcome=" + outcome + " site=" + plan.Origin.ToString("F2") + " yaw=" + plan.Rotation.eulerAngles.y.ToString("0.0")
                + " corridor=" + (plan.CorridorClear ? "clear" : "obstructed") + " altitude=" + altitude + " moved=" + Vector3.Distance(site, plan.Origin).ToString("0.0")
                + "m refused=[" + blockedWhy + "] slices=" + slices;
            Debug.Log("CORRIDOR " + Moon + " " + line);
            corridorLine = corridorLine == null ? line : corridorLine + "; " + line;
            Object.DestroyImmediate(blocker); blocker = null; Physics.SyncTransforms();
            if (pass == Pass.BlockedColumn) { StartPass(Pass.BlockedCorridor); return; }
            if (Moon == "Landslide") ReplayLandslide();
            StartRevisits();
        }
        catch (Exception e) { Finish(e); }
    }

    private static void FinishRevisits()
    {
        try
        {
            WriteResult();
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }

    private static void StartRevisits()
    {
        // Fixed fixture IDs, independent of string hashes and the order of the expectation sets.
        int levelId = Moon switch
        {
            "Level1Experimentation" => 0, "Level2Assurance" => 1, "Level3Vow" => 2,
            "Level5Rend" => 3, "Level8Titan" => 4, "Level10Adamance" => 5, "Landslide" => 6,
            _ => throw new Exception(Moon + " revisit visit=0: no fixture level ID")
        };
        revisitDirectory = Path.Combine(Path.GetTempPath(), "y4ngz-landing-cache-" + Guid.NewGuid().ToString("N"));
        revisitCache = new BlacksiteLandingPlacementCache(Path.Combine(revisitDirectory, "landings.json"), RevisitHeader, Debug.LogWarning);
        revisitKey = new BlacksiteLandingCacheKey(Moon, levelId, Members, CrewShip, FootToDeck);
        revisitLines.Clear();
        StartRevisit(0);
    }

    private static void StartRevisit(int visit)
    {
        revisitVisit = visit;
        revisitLogs.Clear();
        if (visit == 3)
        {
            // Obstruct the cached cabin's centre in its own frame, including a banked ground pose or
            // a hover's air pose, rather than merely blocking a corridor an obstructed hover may still accept.
            var center = new Vector3(0, (BlacksiteLandingGeometry.CabinFloor + BlacksiteLandingGeometry.HullTop) * .5f,
                BlacksiteLandingGeometry.CabinZ);
            var size = new Vector3(2f, 2f, 2f);
            revisitBlocker = Block("CachedLandingHullBlock", firstVisitPlan.Origin + firstVisitPlan.Rotation * center, firstVisitPlan.Rotation, size);
            RequireRevisit(!BlacksiteLandingGeometry.ClearUsableVolume(firstVisitPlan.Origin, firstVisitPlan.Rotation, Mask, null, FootToDeck, out _),
                "fixture obstruction did not invalidate the cached hull pose");
        }
        revisitWatch = System.Diagnostics.Stopwatch.StartNew();
        revisitJob = new BlacksiteLandingPlacementJob(entrance, CrewShip, nodes, Mask, FootToDeck, Members,
            revisitKey, revisitCache, enabled: visit != 0, log: revisitLogs.Add);
        EditorApplication.update += StepRevisit;
    }

    private static void StepRevisit()
    {
        try
        {
            revisitJob.Advance(SliceMilliseconds);
            if (!revisitJob.Complete) return;
            EditorApplication.update -= StepRevisit;
            revisitWatch.Stop();
            RecordRevisit();
            RequireRevisitResult();
            if (revisitVisit < 3) { StartRevisit(revisitVisit + 1); return; }
            FinishRevisits();
        }
        catch (Exception e) { Finish(e); }
    }

    private static void RecordRevisit()
    {
        bool found = revisitJob.Found; var plan = revisitJob.Plan;
        string line = "REVISIT " + Moon + " visit=" + revisitVisit + " cache=" + revisitJob.CacheOutcome
            + " mode=" + (found ? plan.Hover ? plan.CorridorClear ? "hover-clear" : "hover-obstructed" : "ground" : "none")
            + " origin=" + (found ? plan.Origin.ToString("F2", CultureInfo.InvariantCulture) : "none")
            + " yaw=" + (found ? plan.Rotation.eulerAngles.y.ToString("0.0", CultureInfo.InvariantCulture) : "none")
            + " slices=" + revisitJob.TotalSlices + " work=" + revisitJob.TotalWorkSeconds.ToString("0.000", CultureInfo.InvariantCulture) + "s"
            + " wallSeconds=" + revisitWatch.Elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture)
            + " supportRays=" + revisitJob.Current.SupportRays + " hullQueries=" + revisitJob.Current.HullQueries
            + " log=\"" + string.Join(" | ", revisitLogs) + "\"";
        RecordRevisitLine(line);
    }

    private static void RecordRevisitLine(string line)
    {
        revisitLines.Add(line);
        Debug.Log(line);
        // Preserve completed visits even if a later assertion fails and no PASS is written.
        File.AppendAllText(Path.Combine(Application.dataPath, "../" + Moon + "-judge-results.txt"), line + Environment.NewLine);
    }

    private static void RequireRevisitResult()
    {
        string expected = revisitVisit == 0 ? "disabled" : revisitVisit == 1 ? "miss" : revisitVisit == 2 ? "hit" : "stale";
        var current = revisitJob.Current;
        bool placed = revisitJob.Found;
        var plan = revisitJob.Plan;
        string outcome = placed ? (plan.Hover ? "hover" : "ground") : "none";
        string line = BlacksiteLandingSearch.FormatLandingLine(outcome, current.FailureReason,
            (float)revisitWatch.Elapsed.TotalSeconds, current.Slices, current.MaxSliceMilliseconds, current.Approaches,
            placed ? plan.Foot : (Vector3?)null, placed ? plan.Origin : (Vector3?)null, current.LipNavGap, revisitJob.CacheOutcome);
        Debug.Log("[UAT][Landing] " + line);
        RequireShape(line, outcome);
        RequireRevisit(line.EndsWith(", cache=" + expected, StringComparison.Ordinal),
            "landing line must end with cache=" + expected + ": " + line);
        int lipNavGapIndex = line.IndexOf(", lipNavGap=", StringComparison.Ordinal);
        RequireRevisit(lipNavGapIndex >= 0 && line.IndexOf(", cache=", StringComparison.Ordinal) > lipNavGapIndex,
            "landing cache field must follow lipNavGap=: " + line);
        RequireRevisit(revisitJob.CacheOutcome == expected, "expected cache=" + expected + ", got " + revisitJob.CacheOutcome);
        int outcomeLog = RequireRevisitLog(expected);
        if (revisitVisit == 3)
        {
            RequireRevisit(System.Text.RegularExpressions.Regex.IsMatch(revisitLogs[outcomeLog], @" reason=[a-z]+(?:-[a-z]+)*: .+"),
                "stale cache log has no named failed check: " + revisitLogs[outcomeLog]);
            RequireRevisit(!revisitJob.Current.IsProbe, "stale probe did not hand over to a full search");
            RequireRevisit(revisitJob.Found, "fixture limitation: no replacement landing with the cached hull obstructed: "
                + revisitJob.Current.FailureReason + ", " + revisitJob.Current.Summary);
            RequireRevisit(Vector3.Distance(firstVisitPlan.Origin, revisitJob.Plan.Origin) > .25f,
                "full search reused the obstructed visit 1 origin: " + revisitJob.Plan.Origin.ToString("F3"));
            RequireRevisit(RequireRevisitLog("written") > outcomeLog, "replacement was not written after the stale refusal");
            RequireStoredRevisit();
            return;
        }

        RequireRevisit(revisitJob.Found, "no sealed landing: " + revisitJob.Current.FailureReason + ", " + revisitJob.Current.Summary);
        if (revisitVisit < 2)
        {
            RequireRevisit(revisitJob.Plan.Origin.Equals(site)
                && Mathf.DeltaAngle(siteYaw.eulerAngles.y, revisitJob.Plan.Rotation.eulerAngles.y) == 0f,
                "origin/yaw differ from the 4 ms judge: origin=" + revisitJob.Plan.Origin.ToString("F4")
                + " yaw=" + revisitJob.Plan.Rotation.eulerAngles.y.ToString("F3") + " judgeOrigin=" + site.ToString("F4")
                + " judgeYaw=" + siteYaw.eulerAngles.y.ToString("F3"));
            RequireRevisit(revisitJob.Current.SupportRays == judgeSupportRays && revisitJob.Current.HullQueries == judgeHullQueries,
                "search counters differ from the 4 ms judge: supportRays=" + revisitJob.Current.SupportRays + "/" + judgeSupportRays
                + " hullQueries=" + revisitJob.Current.HullQueries + "/" + judgeHullQueries);
            if (revisitVisit == 0)
                RequireRevisit(!File.Exists(revisitCache.Path), "disabled cache created a store file");
            else
            {
                RequireRevisit(RequireRevisitLog("written") > outcomeLog, "full-proof seal was not written after the miss");
                RequireStoredRevisit();
                firstVisitPlan = revisitJob.Plan;
                firstVisitWorkSeconds = revisitJob.TotalWorkSeconds;
            }
            return;
        }

        RequireRevisit(revisitJob.Current.IsProbe, "hit did not re-prove a cached candidate");
        RequireRevisit(Vector3.Distance(firstVisitPlan.Origin, revisitJob.Plan.Origin) <= .01f
            && Mathf.Abs(Mathf.DeltaAngle(firstVisitPlan.Rotation.eulerAngles.y, revisitJob.Plan.Rotation.eulerAngles.y)) <= .1f,
            "hit pose differs from visit 1 by more than 0.01 m or 0.1 degrees");
        RequireRevisit(revisitJob.TotalWorkSeconds < firstVisitWorkSeconds,
            "hit work must be below visit 1: hit=" + revisitJob.TotalWorkSeconds.ToString("0.000000")
            + "s miss=" + firstVisitWorkSeconds.ToString("0.000000") + "s");
        RecordRevisitLine("REVISIT_WORK " + Moon + " hitToMissRatio="
            + (revisitJob.TotalWorkSeconds / firstVisitWorkSeconds).ToString("0.000", CultureInfo.InvariantCulture));
    }

    private static int RequireRevisitLog(string outcome)
    {
        string prefix = "[MoonContracts.Blacksite] Landing placement cache: " + outcome + " key=" + revisitKey.Text + " reason=";
        int index = revisitLogs.FindIndex(line => line.StartsWith(prefix, StringComparison.Ordinal));
        RequireRevisit(index >= 0, "missing " + outcome + " cache log: " + string.Join(" | ", revisitLogs));
        return index;
    }

    private static void RequireStoredRevisit()
    {
        RequireRevisit(File.Exists(revisitCache.Path), "cache store file was not written");
        // Read a fresh store, not just the job's in-memory mirror, so replacement must reach disk.
        var stored = new BlacksiteLandingPlacementCache(revisitCache.Path, RevisitHeader, Debug.LogWarning);
        var lookup = stored.Lookup(true, revisitKey, out var entry, out string reason);
        RequireRevisit(lookup == BlacksiteLandingCacheLookup.Candidate, "stored seal is not a Candidate: " + lookup + " reason=" + reason);
        RequireRevisit(entry.Plan.Origin.Equals(revisitJob.Plan.Origin),
            "stored origin " + entry.Plan.Origin.ToString("F4") + " does not equal the sealed origin " + revisitJob.Plan.Origin.ToString("F4"));
    }

    private static void RequireRevisit(bool condition, string reason)
    {
        if (!condition) throw new Exception(Moon + " revisit visit=" + revisitVisit + ": " + reason);
    }

    // #1305: the live 2026-10-02 Landslide touchdown refused its sealed ground pose (-117.27, 1.20,
    // -42.48) yaw 265.5 after flight on `drop to staging: physical route blocked by Cube (28) at
    // (-131.59, -2.17, -43.58)`. The search's candidate there is the ring seed 18 m east and 3 m north
    // of the main entrance; headings 1 (265.5) and 2 (270.5, the pose base accepted at that site in
    // this fixture) are placed exactly as the search places them and asked the search's own
    // TryAccess. Accepting either is the defect (base accepted 270.5; the drop leg was touchdown's
    // alone). A pose refused before the drop leg is a fixture-vs-live fact, logged, not a pass.
    private static readonly Vector3 LiveDropBlock = new Vector3(-131.59f, -2.17f, -43.58f);
    private const float LiveDropBlockMetres = 2f;
    private static void ReplayLandslide()
    {
        Vector3 seed = mainEntrance + new Vector3(18f, 0f, 3f);
        if (!BlacksiteLandingGeometry.ProbeGround(seed, 4f, Mask, null, out var floor, out var floorWhy))
            throw new Exception("Landslide replay: no floor under the ring seed " + seed.ToString("F2") + ": " + floorWhy);
        Vector3 candidate = floor.point;
        var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(mainEntrance - candidate, Vector3.up).normalized);
        var failures = new System.Collections.Generic.List<string>();
        int dropLegRefusals = 0;
        foreach (var (label, heading) in new[] { ("live", 1), ("fixtureBase", 2) })
        {
            var rotation = facing * Quaternion.Euler(0, heading * 5f, 0);
            string line;
            if (!BlacksiteLandingGeometry.TrySupport(candidate, rotation, Mask, FootToDeck, out var origin, out var supportWhy)
                && (!BlacksiteLandingGeometry.TryBankedRotation(rotation, supportWhy, out var banked)
                    || !BlacksiteLandingGeometry.TrySupport(candidate, rotation = banked, Mask, FootToDeck, out origin, out supportWhy)))
                line = label + ": yaw=" + rotation.eulerAngles.y.ToString("0.0") + " unsupported in the fixture: " + supportWhy;
            else
            {
                bool accepted = BlacksiteBoardingGeometry.TryAccess(origin, rotation, Mask, FootToDeck, out _, out _, out var accessWhy, members: Members, deferGroundRoutes: true);
                line = label + ": origin=" + origin.ToString("F2") + " yaw=" + rotation.eulerAngles.y.ToString("0.0") + " accepted=" + accepted + " reason=" + (accessWhy ?? "none");
                if (accepted) failures.Add(line + ": the search's access accepts the pose touchdown refused on its drop-to-staging leg");
                else if (accessWhy.StartsWith("drop to staging"))
                {
                    dropLegRefusals++;
                    if (!DropLegBlock(accessWhy, out string blockWhy)) failures.Add(line + ": " + blockWhy);
                    else line += " " + blockWhy;
                }
                else line += " (refused before the drop leg: a fixture-vs-live fact, live reached the leg here)";
            }
            Debug.Log("REPLAY Landslide " + line);
            replayLine = replayLine == null ? line : replayLine + "; " + line;
        }
        if (dropLegRefusals == 0) failures.Add("no replay pose reached the drop-to-staging leg: " + replayLine);
        if (failures.Count > 0) throw new Exception("Landslide replay " + string.Join(" | ", failures));
    }

    // The refusal's blocker must be moon geometry (not a Blacksite hull or probe) struck within 2 m of
    // the live block point. The route walk reports its blocker and floor point only in its reason.
    private static bool DropLegBlock(string reason, out string why)
    {
        var match = System.Text.RegularExpressions.Regex.Match(reason, @"blocked by (.+) at \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)$");
        if (!match.Success) { why = "the drop-to-staging refusal names no blocking collider and point"; return false; }
        string name = match.Groups[1].Value;
        var hit = new Vector3(float.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(match.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture));
        float distance = Vector3.Distance(hit, LiveDropBlock);
        if (distance > LiveDropBlockMetres)
        { why = "blocked at " + hit.ToString("F2") + ", " + distance.ToString("0.00") + " m from live's block point " + LiveDropBlock.ToString("F2"); return false; }
        var moon = Physics.OverlapSphere(hit, 1.5f, Mask, QueryTriggerInteraction.Ignore)
            .FirstOrDefault(c => c.name == name && !c.transform.root.name.StartsWith("Blacksite") && !c.transform.IsChildOf(BlacksitePhysicalStep.ProbeTransform));
        if (moon == null) { why = "the blocker " + name + " at " + hit.ToString("F2") + " is not moon geometry beside that point"; return false; }
        why = "blocker=" + moon.transform.root.name + "/" + name + " layer=" + moon.gameObject.layer + " liveBlockDistance=" + distance.ToString("0.00") + "m namesCube28=" + (name == "Cube (28)");
        return true;
    }

    private static void WriteResult()
    {
        File.WriteAllText(Path.Combine(Application.dataPath, "../" + Moon + "-judge-results.txt"),
            string.Join(Environment.NewLine, revisitLines) + Environment.NewLine +
            "PASS landing judge (#1305): " + Moon + " judge=[" + judgeLine + "] landing=[" + landingLine + "] sliceBudgets=[" + budgetLine
            + "] corridor=[" + corridorLine + "] unresolvedEntrance=[" + refusalLine + "]" + (replayLine == null ? "" : " replay=[" + replayLine + "]") + Environment.NewLine);
    }

    private static void RequireShape(string line, string outcome)
    {
        if (!line.StartsWith("outcome=" + outcome + ", reason="))
            throw new Exception("the [UAT][Landing] line must lead with outcome= then reason=: " + line);
        foreach (var key in new[] { ", seconds=", ", slices=", ", maxSliceMs=", ", approaches=", ", drop=", ", station=" })
            if (!line.Contains(key))
                throw new Exception("the [UAT][Landing] line is missing " + key.Trim(',', ' ') + ": " + line);
    }

    // The plan's retained corridor as its consumers use it: it starts at the plan's exit and ends at
    // the entrance, and a walker driven by BlacksiteGroundRouteFollower (native paths between its
    // waypoints, world ladders by the ladder motor, every step physically supported and clear)
    // walks it out to the entrance and back. One NavMesh query from the exit to the entrance is not
    // the contract: on Vow the exit-to-door path is partial while every corridor leg is complete.
    internal static bool ProveRetainedRoute(in BlacksiteLandingPlan plan, BlacksiteEntranceApproach approach, int mask, out string why)
    {
        var route = plan.Access.GroundRoute;
        if (route == null || route.Length < 2) { why = "the plan carries no ground route"; return false; }
        if (Vector3.Distance(route[0], plan.Exit) >= 1f) { why = "the route starts " + Vector3.Distance(route[0], plan.Exit).ToString("0.00") + " m from the plan's exit"; return false; }
        float arrival = Vector3.Distance(route[route.Length - 1], approach.Entrance);
        if (arrival >= approach.ArrivalMetres + 1f) { why = "the route ends " + arrival.ToString("0.00") + " m from the entrance"; return false; }
        return WalkRetainedRoute(route, mask, out why);
    }

    internal static bool WalkRetainedRoute(Vector3[] corridor, int mask, out string why)
    {
        var actor = new GameObject("GroundCorridorWalker");
        actor.transform.position = corridor[0];
        try
        {
            foreach (bool outbound in new[] { true, false })
            {
                Vector3 end = outbound ? corridor[corridor.Length - 1] : corridor[0];
                int steps = 0;
                while (BlacksiteGroundRouteFollower.TryWaypoint(corridor, actor.transform.position, end, outbound,
                    BlacksiteArrivalPolicy.GroundRouteAdvanceRadius, out var waypoint, out _))
                {
                    if (++steps > 6000) { why = (outbound ? "outbound" : "inbound") + " walk stalled at " + actor.transform.position.ToString("F2") + " next=" + waypoint.ToString("F2"); return false; }
                    if (BlacksiteLandingApproach.TryUpcomingLadder(corridor, actor.transform.position, outbound, mask, out _, out var climb))
                    {
                        waypoint = climb[0];
                        if (Vector3.Distance(actor.transform.position, climb[0]) <= .35f)
                        {
                            climb[0] = actor.transform.position;
                            var motor = new BlacksiteWorldLadderMotor(climb); var result = BlacksitePassageResult.Moving;
                            for (int frame = 0; frame < 3600 && result == BlacksitePassageResult.Moving; frame++)
                                result = motor.Tick(actor.transform, 1f / 60, mask, false, null);
                            if (result != BlacksitePassageResult.Complete) { why = "world ladder on the corridor: " + motor.Reason; return false; }
                            continue;
                        }
                    }
                    if (!StepToward(actor.transform, waypoint, mask, out why)) { why = (outbound ? "outbound: " : "inbound: ") + why; return false; }
                }
                // The follower hands the last advance radius to the destination itself; walk it.
                for (int tail = 0; Vector3.Distance(actor.transform.position, end) > .12f; tail++)
                {
                    if (tail > 200) { why = (outbound ? "outbound" : "inbound") + " walk ended " + Vector3.Distance(actor.transform.position, end).ToString("0.00") + " m short of the corridor end " + end.ToString("F2"); return false; }
                    if (!StepToward(actor.transform, end, mask, out why)) { why = (outbound ? "outbound arrival: " : "inbound arrival: ") + why; return false; }
                }
            }
            why = null; return true;
        }
        finally { Object.DestroyImmediate(actor); }
    }

    // One 0.12 m step along the native ground path toward target, on supported floor and clear of
    // obstacles, as the walking body would take it. The body stands on navigation within 0.6 m of
    // its floor; the waypoint resolves as the outside soldier resolves it (BlacksiteMotionOwner:
    // SamplePosition within 8 m). A carved tile can hide navigation 0.12 m away from a 0.6 m query
    // box (Rend, after the hull carve), so the body's sample is asked in a 1 m box and the 0.6 m
    // bound is applied to the distance it returns.
    private const float WalkerNavMetres = .6f, WalkerQueryMetres = 1f, OutsideWaypointSampleMetres = 8f;
    private static bool StepToward(Transform actor, Vector3 target, int mask, out string why)
    {
        why = null;
        var path = new NavMeshPath();
        if (!NavMesh.SamplePosition(actor.position, out var start, WalkerQueryMetres, ~BlacksiteShipNavigation.DeckAreaMask)
            || start.distance > WalkerNavMetres
            || !NavMesh.SamplePosition(target, out var finish, OutsideWaypointSampleMetres, ~BlacksiteShipNavigation.DeckAreaMask)
            || !NavMesh.CalculatePath(start.position, finish.position, ~BlacksiteShipNavigation.DeckAreaMask, path)
            || path.status != NavMeshPathStatus.PathComplete
            || !BlacksiteLandingGeometry.WalkCorners(actor, path.corners, mask, out why))
        {
            why = "the native path toward " + target.ToString("F3") + " is not walkable from " + actor.position.ToString("F3") + ": " + (why ?? "status=" + path.status)
                + " corners=" + string.Join(";", path.corners.Select(p => p.ToString("F3")));
            return false;
        }
        // corners[0] is the body's own navigation sample, which on sloped mesh sits beside its floor
        // (Landslide: 0.16 m sideways); steering at it walks the body away from its route.
        var nextCorner = path.corners.Skip(1).FirstOrDefault(p => Vector3.ProjectOnPlane(p - actor.position, Vector3.up).sqrMagnitude > .01f);
        if (nextCorner == Vector3.zero) nextCorner = target;
        Vector3 next = Vector3.MoveTowards(actor.position, nextCorner, .12f);
        if (!BlacksiteLandingGeometry.Ground(next, .6f, mask, null, out var floor)
            || !BlacksitePhysicalStep.ClearNavigationSegment(actor, actor.position, floor.point, mask, null, out var blocker))
        { why = "physical step blocked at " + actor.position.ToString("F3") + " toward " + next.ToString("F3"); return false; }
        actor.position = floor.point;
        return true;
    }

    private static void Finish(Exception error)
    {
        EditorApplication.update -= Step;
        EditorApplication.update -= StepRevisit;
        revisitWatch?.Stop();
        try
        {
            try
            {
                if (revisitBlocker != null)
                {
                    Object.DestroyImmediate(revisitBlocker); revisitBlocker = null; Physics.SyncTransforms();
                }
            }
            finally
            {
                if (revisitDirectory != null && Directory.Exists(revisitDirectory)) Directory.Delete(revisitDirectory, true);
            }
        }
        catch (Exception cleanupError) { error = error == null ? cleanupError : new AggregateException(error, cleanupError); }
        revisitDirectory = null; revisitCache = null; revisitJob = null;
        if (mesh.valid) mesh.Remove();
        if (bundle != null) bundle.Unload(true);
        if (blocker != null) Object.DestroyImmediate(blocker);
        bundle = null; data = null; search = null; blocker = null;
        if (error != null) Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
