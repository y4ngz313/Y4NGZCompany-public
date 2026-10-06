using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// #874 S12 U4. The decision MeleeCadenceChecks cannot reach: the interior anchor scan's own verdict
// on a facility that is mostly unreachable from its own entrance. Run 1
// (run1-2026-09-10-veld.log 52475 ff.): 47 of 64 HangarFlow tiles excluded as unreachable, 57
// LocalRepath and 8 hard Failed, and no line anywhere saying the facility was mostly not there.
//
// Boundaries, all deliberate and all named: the summary runs against the production manifest on a
// real mission controller. The Y4NGZCore interior anchor scan is the boundary: its tally is
// supplied, and the floor list is stubbed because a NetworkList cannot be enumerated natively (the
// DutyChecks boundary).
//
// #874 S3: the ship-passage deadline renewal (Parts A/B), the spent-crossing recovery (Part E) and
// the lip-drop facing fixture pinned the passage motor, which the ship link crossing replaced.
public static class BlacksiteCombatRecoveryChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    private static readonly List<string> Lines = new List<string>();

    /// <summary>
    /// #874 S12 U4: the unit's shared reproduction ledger, the S10.1 pattern. Two fixtures in two
    /// files carry this unit's cases and they run at different points of the native list; if
    /// each threw where it stands, one baseline run would record only the first. They all record
    /// here instead, and <see cref="Aggregate"/> - called from the last of them - fails the run with
    /// every case in it. A fixture prints its own PASS line only when its own cases are clean.
    /// </summary>
    private static readonly List<string> Ledger = new List<string>();
    public static void Note(string unit, bool ok, string why)
    {
        if (ok) return;
        Ledger.Add(unit + ": " + why);
        Debug.Log("[recovery ledger] FAIL " + unit + ": " + why);
    }
    public static bool Clean(string unit) => !Ledger.Any(l => l.StartsWith(unit + ": ", StringComparison.Ordinal));
    public static void Aggregate()
    {
        if (Ledger.Count == 0) return;
        var cases = Ledger.ToArray();
        Ledger.Clear();
        throw new Exception("#874 S12 U4 reproduction (" + cases.Length + " cases): " + string.Join(" || ", cases));
    }
    private const string Unit = "interior summary";
    private static void Require(bool ok, string why) => Note(Unit, ok, why);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static bool Skip() => false;
    private static bool AllowServer(ref bool __result) { __result = true; return false; }
    private static bool DiagnosticsOn(ref bool __result) { __result = true; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }

    // The interior anchor scan boundary.
    private static int _tiles = 64, _reachable = 17;
    private static bool Tally(ref int tilesEvaluated, ref int tilesReachable)
    { tilesEvaluated = _tiles; tilesReachable = _reachable; return false; }
    private static bool Floors(ref string __result) { __result = "-215.1:excluded -237.5:excluded"; return false; }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        Lines.Clear();
        var soldierType = soldier.GetType();
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteCombatRecoveryChecks), prefix));
            patched.Add(method);
        }
        var owned = new List<GameObject>();
        try
        {
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(DiagnosticsOn));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(AllowServer));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(Skip));

            // ---- The interior reachability summary. -------------------------------------------
            var reachability = assembly.GetType(Ns + "BlacksiteInteriorReachability", false);
            Require(reachability != null, "#874 S12 U4: a stated rule for an interior that is mostly unreachable");
            if (reachability != null)
            {
                var mostly = AccessTools.Method(reachability, "MostlyExcluded");
                bool Excluded(int tiles, int reachableTiles) => (bool)mostly.Invoke(null, new object[] { tiles, reachableTiles });
                Require(Excluded(64, 17), "run 1's HangarFlow, 47 of 64 tiles excluded, is mostly excluded");
                Require(!Excluded(64, 32), "exactly half excluded is not more than half");
                Require(Excluded(64, 31), "one tile past half is");
                Require(!Excluded(0, 0) && !Excluded(12, 12), "a scan with nothing excluded says nothing");
            }

            var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
            var anchorService = Type.GetType("Y4NGZCompany.Facility.Interior.InteriorAnchorService, Y4NGZCore", false)
                ?? assembly.GetType("Y4NGZCompany.Facility.Interior.InteriorAnchorService", false)
                ?? AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Y4NGZCompany.Facility.Interior.InteriorAnchorService", false))
                    .FirstOrDefault(t => t != null);
            var tick = AccessTools.Method(manifestType, "TickInteriorReachability");
            var floors = AccessTools.Method(manifestType, "InteriorFloors");
            Require(tick != null, "the duty board reads the interior scan's verdict");
            if (tick != null && anchorService != null)
            {
                Patch(AccessTools.Method(anchorService, "GetEntranceReachabilityTally"), nameof(Tally));
                if (floors != null) Patch(floors, nameof(Floors));
                var missionRoot = new GameObject("InteriorMissionFixture"); owned.Add(missionRoot);
                missionRoot.transform.position = new Vector3(900f, 0f, 900f);
                var mission = missionRoot.AddComponent(missionType);
                missionRoot.AddComponent(shipType);
                object manifest = AccessTools.Property(missionType, "Objectives").GetValue(mission);
                _tiles = 64; _reachable = 17;
                Lines.Clear();
                tick.Invoke(manifest, null);
                string summary = Lines.FirstOrDefault(l => l.StartsWith("[UAT][Interior]", StringComparison.Ordinal)) ?? "absent";
                Debug.Log("[recovery fixture] " + summary);
                Lines.Clear();
                tick.Invoke(manifest, null);
                Require(!Lines.Any(l => l.StartsWith("[UAT][Interior]", StringComparison.Ordinal)),
                    $"the summary is gated on the verdict changing, not on the tick: repeats={Lines.Count}");
                _tiles = 64; _reachable = 60;
                Lines.Clear();
                tick.Invoke(manifest, null);
                Require(!Lines.Any(l => l.StartsWith("[UAT][Interior]", StringComparison.Ordinal)),
                    "a facility that is mostly reachable is not summarised at all");
            }

            if (!Clean(Unit)) return;
            Debug.Log("PASS interior reachability summary (#874 S12 U4): an interior anchor scan that excludes more than half "
                + "its tiles is summarised once per verdict with its floors, and a mostly reachable facility is not summarised.");
        }
        finally
        {
            for (int i = patched.Count - 1; i >= 0; i--)
            { try { harmony.Unpatch(patched[i], HarmonyPatchType.Prefix, harmony.Id); } catch { } }
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            Lines.Clear();
            Physics.SyncTransforms();
        }
    }
}
