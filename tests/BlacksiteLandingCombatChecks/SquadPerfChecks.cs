using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// #1293 R3: six production soldiers - three rifles, three batons - against two hunting Eyeless Dog
// bodies on open ground, fifteen simulated seconds at 30, 60 and 120 fps on real Unity frames. The
// squad must fight at every rate, its brain's share of one frame must stay small, and two of the
// brain's events are proved on their own frames. A live fight is physics and so not frame-identical:
// each member's decision count and sequence per rate are evidence, not a row.
//
// Rows:
//  SQUAD_ENGAGE    at every rate the squad fights: each rifle member releases at least one round
//                  (BlacksiteSoldierAI.PresentAuthoritativeShot), and each baton member closes to
//                  BlacksiteCombatPolicy.BatonAttackRange of a dog and swings at least
//                  MinimumBatonSwings times. Failure names the member, its shots, swings, closest
//                  approach and its last decisions, so a squad that decided once and stood cannot pass.
//  SQUAD_COMBAT_END
//                  a second squad at EventRowsFps whose dogs do not hunt. A baton commits Combat on
//                  a dog it cannot engage and holds an engagement only while its draw runs; when the
//                  controller drops it (HasCombatIntent true -> false under the committed Combat, no
//                  table change) the next frame makes exactly one decision, caused by Outcome.
//  SQUAD_ENGAGEABLE_WORLD
//                  the same squad, its riflemen quiet on their fallback with both dogs in view and no
//                  target. Dog 0 takes a pursuit lease on a squadmate, so it becomes their target with
//                  no table change: each rifleman decides for World within one perception pass
//                  (VisualTickSeconds, plus the frame the pass lands on).
//  SQUAD_RIFLE_LANE
//                  rifle member 4's dog has two batons standing at it between him and it, so his lane
//                  is blocked by squadmates who do not move off it. He must find a firing position
//                  round them: at least LaneRifleMinimumRounds rounds per rate, two thirds of what the
//                  base build's run 2 released (18 / 13 / 16). Failure names each rifle's rounds, the
//                  seconds his last fire readiness was FriendlyLane and his committed repositions.
//  SQUAD_RIFLE_LANE_FLANK
//                  a scene of its own, LaneSceneSeconds per rate: one rifle, one hunting dog 10 m
//                  ahead, and one squadmate standing 1.1 m in front of the dog, in the rifle's lane, a
//                  body that is never stepped. No step beside his spot clears the lane, so only the
//                  flank search round the dog gives him a shot: at least LaneSceneMinimumRounds rounds.
//  SQUAD_RIFLE_LANE_SWITCH
//                  the same, plus a second hunting dog to the east with a clear lane, and two walls
//                  beside the first dog that take the line to it from every flank spot. Only the switch
//                  to the second dog gives him a shot: at least LaneSceneMinimumRounds rounds.
//  SQUAD_PERF      at every rate, the most expensive frame's brain CPU time (the six Brain.Frame() calls,
//                  decisions included, on the main thread's own cycle clock, QueryThreadCycleTime,
//                  calibrated to ms before each row) stays under BrainBudgetMs. Wall time is printed
//                  beside it, not judged: a saturated machine deschedules the main thread inside
//                  Brain.Frame and that frame's wall time is the OS's, not the brain's (#1305 G7). With
//                  no thread cycle clock the row fails; it never judges wall time. A brain stall that
//                  blocks without using CPU (synchronous I/O, a lock, Sleep, waiting on a job) is
//                  outside the judged clock and shows only in the printed wall max and preempted calls.
//                  Mean / p95 / max of the six members' Update statements and of the brain's wall
//                  and CPU share, the preempted brain calls, and the CPU-worst and wall-worst frames'
//                  owner splits (SQUAD_PERF_OWNERS) are printed per rate.
//  UAT_MUTED_BUILDS
//                  #1433 S2: the squad at UatFps twice, each on fresh identities: UatWarmupSeconds stepped,
//                  then UatIntervalSeconds with every member's detail window open (IsDetailOpen answered
//                  true), unmuted then muted (OutputMuted answered by the fixture). Muted, the sink (Capture)
//                  sees no Gait, no TraceMotion (Motion with stallOwner=) and no MotionRequest line; the
//                  unmuted control sees Gait and TraceMotion lines, so the row can fail.
//  UAT_MUTED_CENSUS
//                  #1433 S2: the muted census (BlacksiteHitchTracer.CountUatLine calls plus sink lines) is
//                  within UatCensusTolerance of the unmuted one (sink lines; Capture replaces Log, so
//                  nothing there may count: CountUatLine counts zero unmuted, or a gate double counts),
//                  and CountUatLine counts at least UatMinimumCountsPerMemberSecond lines per stepped
//                  member per muted second.
//
// What runs, all production IL on the isolated fixture copy, as BlacksiteMovingRifleChecks runs it:
//   * the actual BlacksiteSoldierVanilla prefab, bound by the production Start, the production
//     EnemyType, the equipment bundle the batons draw from;
//   * every frame, for each member in turn, the statements of BlacksiteSoldierAI.Update a living,
//     unstunned, uncaptured member on open ground reaches, in Update's own order: MeasureActualMovement,
//     UpdateAnimation, UpdateEquipmentPresentation, Navigator.TickMaintenance, TickWorldLadder,
//     TickJump, EnsureCombatController, TickMonsterReaction (Update's return when it takes the frame),
//     Navigator.SetAutomaticRotation(AgentOwnsRotation), BlacksiteCombatController.TickServer(
//     ResolveCombatDisabledServer()), UpdatePoseFlagsServer, UpdateFacing and Brain.Frame(). Unity
//     moves the agents, advances the animators and calls the soldiers' LateUpdate;
//   * ahead of the members, the squad's perception pass on its own clock
//     (BlacksiteSightPolicy.VisualTickSeconds): every member's PerceiveServer into one squad table,
//     the table's Expire, and RequestDecision(World) to every member when ChangeCount moved.
//
// Declared boundaries, none of them a decision:
//   * Update's first line returns for an unspawned NetworkObject, so its statements are entered here;
//     the ones not entered (stun refresh, transport lifecycle, raid withdrawal, cargo threat, entrance
//     and elevator rides, lights, role cues) return without effect for a member with no mission.
//     With no mission each member is its own one-member decision queue.
//   * server identity (IsServerAuthority, and the round manager's IsServer through the shipped setter),
//     the frame clock as server time, NetworkVariable writes stored in place, the weapon snapshot stored
//     the way RifleGuardChecks stores it, SyncPositionToClients skipped; voices, squad reports and the
//     monster side of gunfire skipped; the dogs' damage receipt takes HP only, from 100000.
//   * the dogs are bodies the fixture places, enabled so the engagement gate (ContactEngageable)
//     sees a live contact, with none of their own Unity entry points running (CoilWatchFireChecks'
//     list). In the rate rows each holds a BlacksiteVanillaMonsters pursuit lease on one member for
//     the whole run, which is what makes it a hunting contact (Hunts) rather than knowledge; the
//     event rows start with neither leased and lease dog 0 mid-run. No lease is driven.
//   * the squad table is fixture-owned and the accessor (TryGetWorld) answers with it.
//   * BlacksiteDiagnostics is enabled and its lines are captured in the production line format into
//     <ProjectDirectory>/squad-perf-uat.log; the summaries, each member's fight and every decision
//     sequence go to <ProjectDirectory>/squad-perf-evidence.txt.
//   * #1305 F1: in the three timed SQUAD_PERF rows the production hitch ledger runs with no tracer
//     object (BlacksiteHitchTracer._active set by the fixture): Step mirrors the live Update's scopes
//     round the statements it invokes and closes one ledger frame per Step; each row ends with the
//     members' AddToCostCensus and one SQUAD_PERF_COST line carrying the live [UAT][Cost] body, and
//     the first timed squad prints one SQUAD_PERF_INVENTORY line per member. Both are evidence, not
//     rows. On those three costed rows the SQUAD_PERF_RATE update*Ms columns include the reflection
//     scope overhead, so compare them only with other costed runs.
//   * #1305 G7: the worst brain frames' owners. Test-side probes (OwnerEnter / OwnerExit) on named
//     production and Unity methods, and the UAT sink (Capture), count inclusive time and calls per
//     owner only while Step runs a member's Brain.Frame() (probeArmed), with gen-0 collections and
//     each member's brain wall and CPU time, decisions and Decide calls per Step. The CPU-worst and the
//     wall-worst frame's splits go on two SQUAD_PERF_OWNERS lines per rate (the wall one also on
//     SQUAD_PERF_RATE as brainMaxOwners=), and the CPU-worst one on the SQUAD_PERF failure. A probe
//     that cannot be resolved or patched (an extern Unity binding has no IL body and is not patched)
//     is listed once as "owner probe unavailable" and left out of the split. Each rate also prints
//     the row's gen-0 collections, the Steps whose brain saw one, and every owner's time and calls
//     over the whole row (SQUAD_PERF_OWNER_TOTALS). cyclesPerMs is the best cycles-to-wall ratio of
//     CalibrationWindows busy windows before each timed row (preemption only lowers a window's ratio);
//     a brain call is preempted when its wall time exceeds its CPU time by more than PreemptedGapMs
//     and is over twice it.
//   * the random seed is fixed and the same at every rate (Seed), set before the squad is built.
//   * the squad's layout: the batons start south of the dogs, the rifles about 9.5 m north of them,
//     facing them. The batons close on dog 1 from its north side and stand there, in rifle member 4's
//     lane (SQUAD_RIFLE_LANE); the other two rifles' lanes stay clear. The lane scenes' standing
//     squadmate is the actual prefab, Started and never stepped; their walls are on the world layer.
//   * a WarmupSeconds run at the first rate, discarded, compiles the code paths before anything is
//     timed, so a frame's cost is the brain's and not the JIT's.
public static class BlacksiteSquadPerfChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string Row = "#1293 R3";
    private const float Base = 1950f;
    private const float RowSeconds = 15f, WarmupSeconds = 3f;
    private const float BrainBudgetMs = 50f;
    private const int Seed = 1293;
    private static readonly int[] Rates = { 30, 60, 120 };
    // BlacksiteSoldierSpawnState.Equipment per member: 0 a rifle, 1 a baton.
    private static readonly byte[] Loadout = { 0, 1, 0, 1, 0, 1 };
    private static readonly Vector3[] ContactOffsets = { new Vector3(-3f, 0f, 6f), new Vector3(3f, 0f, 6f) };
    // Where each member starts, from (Base, 0, Base); rifles face the point between the dogs.
    private static readonly Vector3[] MemberOffsets = {
        new Vector3(-6f, 0f, 15f), new Vector3(-3f, 0f, -5f), new Vector3(0f, 0f, 15.5f),
        new Vector3(1f, 0f, -5f), new Vector3(6f, 0f, 15f), new Vector3(5f, 0f, -5f) };
    // SQUAD_ENGAGE: swings a baton in reach of a hunting dog must land in one RowSeconds run.
    private const int MinimumBatonSwings = 3;
    // SQUAD_RIFLE_LANE: the rifle whose lane the batons stand in, and his rounds per rate (Rates order).
    private const int LaneRifle = 4;
    private static readonly int[] LaneRifleMinimumRounds = { 12, 9, 11 };
    // The member each dog's pursuit lease names: a baton and a rifle, one per dog.
    private static readonly int[] ContactHunts = { 1, 4 };
    // SQUAD_COMBAT_END / SQUAD_ENGAGEABLE_WORLD: one squad at this rate, the window a baton has to
    // commit, draw and drop its Combat (the draw is 1.233 s), the quiet the squad keeps before the
    // lease, and the window the riflemen have to answer it.
    private const int EventRowsFps = 60;
    private const float CombatEndWindowSeconds = 4f;
    private const int QuietFrames = 30;
    private const float QuietCeilingSeconds = 3f;
    private const float EngageableWindowSeconds = 1f;
    // SQUAD_RIFLE_LANE_FLANK / _SWITCH: each scene's seconds per rate, and the rifle's rounds in one: a
    // rifle that holds a blocked lane releases none, as SQUAD_ENGAGE reads a rifle that fought.
    private const float LaneSceneSeconds = 10f;
    private const int LaneSceneMinimumRounds = 1;

    // One scene's cast, from (Base, 0, Base): each member's loadout and start, the members that only
    // stand where they are put (never stepped), each dog's spot and the member its lease names, the
    // walls on the world layer, and the scene's first NetworkObjectId. Rifles face the dogs' middle.
    private sealed class Layout
    {
        internal string Name;
        internal ulong IdBase;
        internal byte[] Loadout;
        internal Vector3[] Members, Contacts;
        internal int[] Hunts;
        internal bool[] Standing;
        internal Bounds[] Walls;
    }
    private static readonly Layout SquadLayout = new Layout {
        Name = "squad", IdBase = 129300, Loadout = Loadout, Members = MemberOffsets, Contacts = ContactOffsets,
        Hunts = ContactHunts, Standing = new bool[Loadout.Length], Walls = new Bounds[0] };
    // The rifle 10 m north of the dog, the standing squadmate 1.1 m in front of it.
    private static readonly Layout FlankLayout = new Layout {
        Name = "flank", IdBase = 139300, Loadout = new byte[] { 0, 1 },
        Members = new[] { new Vector3(0f, 0f, 16f), new Vector3(0f, 0f, 7.1f) }, Contacts = new[] { new Vector3(0f, 0f, 6f) },
        Hunts = new[] { 0 }, Standing = new[] { false, true }, Walls = new Bounds[0] };
    // The flank scene, a second dog 6 m east of the first, and a 7 m wall 2 m either side of the first.
    private static readonly Layout SwitchLayout = new Layout {
        Name = "switch", IdBase = 149300, Loadout = new byte[] { 0, 1 },
        Members = new[] { new Vector3(0f, 0f, 16f), new Vector3(0f, 0f, 7.1f) },
        Contacts = new[] { new Vector3(0f, 0f, 6f), new Vector3(6f, 0f, 6f) },
        Hunts = new[] { 0, 0 }, Standing = new[] { false, true },
        Walls = new[] { new Bounds(new Vector3(2f, 1.5f, 6.5f), new Vector3(.3f, 3f, 7f)),
            new Bounds(new Vector3(-2f, 1.5f, 6.5f), new Vector3(.3f, 3f, 7f)) } };
    // #1433 S2: UAT_MUTED_*: the squad layout twice, each interval on its own network identities so
    // neither inherits the other's detail windows or change gates, warmed up then counted at UatFps.
    private const string UatRow = "#1433 S2";
    private const int UatFps = 60;
    private const float UatWarmupSeconds = 1f, UatIntervalSeconds = 4f;
    // The muted census within this share of the unmuted one (measured 577 against 578, 0.2%; at 35% a
    // gait census that stopped counting still passed); CountUatLine calls per stepped member per
    // muted second at least this (the gait alone is 5 Hz per member, the motion heartbeat 1 Hz).
    private const float UatCensusTolerance = .10f;
    private const int UatMinimumCountsPerMemberSecond = 3;
    private static readonly Layout UatOnLayout = new Layout {
        Name = "uatOn", IdBase = 159300, Loadout = Loadout, Members = MemberOffsets, Contacts = ContactOffsets,
        Hunts = ContactHunts, Standing = new bool[Loadout.Length], Walls = new Bounds[0] };
    private static readonly Layout UatMutedLayout = new Layout {
        Name = "uatMuted", IdBase = 169300, Loadout = Loadout, Members = MemberOffsets, Contacts = ContactOffsets,
        Hunts = ContactHunts, Standing = new bool[Loadout.Length], Walls = new Bounds[0] };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly List<string> Lines = new List<string>();
    private static object fixtureWorld;
    // Rounds released per member (PresentAuthoritativeShot), reset per rate.
    private static readonly Dictionary<object, int> Shots = new Dictionary<object, int>();
    // #1305 F1: the production hitch ledger (BlacksiteHitchTracer.Ledger), its _active switch and
    // CountUatLine; set for the run, so a captured [UAT] line counts while a cost row runs.
    private static object costLedger;
    private static FieldInfo tracerActive;
    private static MethodInfo countUatLine;
    // #1305 G7: the owners of the brain's share, in print order. Each slot counts every call and its
    // inclusive time once per outermost entry; UnityLog is UnityEngine.Debug's log calls, BepLog
    // BepInEx's ManualLogSource, Audio AudioSource's play calls, Decide is BlacksiteSoldierBrain.Tick
    // (an admitted decision), UatSink is Capture. OwnerOf maps each patched method to its slot.
    private static readonly string[] OwnerNames = {
        "Route", "Walk", "Agent", "Handle", "MotionRequest", "Hazard",
        "RifleSearch", "Flank", "BatonLanes", "UnityLog", "BepLog", "Audio", "Decide", "UatSink" };
    private static readonly int OwnerDecide = Array.IndexOf(OwnerNames, "Decide"), OwnerUatSink = Array.IndexOf(OwnerNames, "UatSink");
    private static readonly Dictionary<MethodBase, int> OwnerOf = new Dictionary<MethodBase, int>();
    private static readonly bool[] OwnerProbed = new bool[OwnerNames.Length];
    private static readonly long[] OwnerTicks = new long[OwnerNames.Length], OwnerStart = new long[OwnerNames.Length];
    private static readonly int[] OwnerCalls = new int[OwnerNames.Length], OwnerDepth = new int[OwnerNames.Length];
    // Set by Step round each member's Brain.Frame() only; probesOpen counts owners with a call open,
    // uatOutsideDecide the UAT sink's ticks with no Decide open (so the brain's rest is exact).
    private static bool probeArmed;
    private static int probesOpen;
    private static long uatOutsideDecide;
    // #1433 S2: set only while a UAT_MUTED_* interval counts; off, the three prefixes run the originals.
    private static bool uatSection, uatMuted;
    private static int uatCounted;
    // #1305 G7: the calling (main) thread's own cycle clock (the cycles it ran, user and kernel),
    // never its wall time; cycleThread is GetCurrentThread's pseudo-handle, resolved once in Run. Each
    // timed row calibrates cycles per ms over CalibrationWindows busy windows of CalibrationWindowMs wall.
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr threadHandle, out ulong cycleTime);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();
    private static IntPtr cycleThread;
    private const int CalibrationWindows = 12;
    private const double CalibrationWindowMs = 4, PreemptedGapMs = 1;
    private static ulong Cycles()
    {
        if (!QueryThreadCycleTime(cycleThread, out ulong cycles))
            throw new InvalidOperationException("thread cycle clock unavailable: QueryThreadCycleTime returned false");
        return cycles;
    }
    private static double CalibrateCyclesPerMs()
    {
        double best = 0;
        long window = (long)(Stopwatch.Frequency * CalibrationWindowMs / 1000.0);
        for (int w = 0; w < CalibrationWindows; w++)
        {
            ulong c0 = Cycles();
            long t0 = Stopwatch.GetTimestamp(), t1;
            do t1 = Stopwatch.GetTimestamp(); while (t1 - t0 < window);
            ulong c1 = Cycles();
            double ratio = (c1 - c0) / Ms(t1 - t0);
            if (ratio > best) best = ratio;
        }
        return best;
    }

    private sealed class Decision
    {
        internal float At;
        internal string Cause, Intent, Reason;
        internal int Count;
        internal string Token => "(" + Cause + ", " + Intent + ", " + Reason + (Count > 1 ? ", x" + Count : "") + ")";
    }

    private sealed class RateResult
    {
        internal int Fps, Frames, BrainMaxFrame;
        // #1305 G7: the owner split of the frame BrainMaxFrame names (Owners), or null before a Step.
        internal string BrainMaxOwners;
        // #1305 G7: the row's gen-0 collections (RunRate's loop), the Steps whose brain saw one, and each
        // owner's armed ticks and calls summed over every Step of the row (SQUAD_PERF_OWNER_TOTALS).
        internal int GcRow, BrainGcFrames;
        internal readonly long[] OwnerTicks = new long[OwnerNames.Length], OwnerCalls = new long[OwnerNames.Length];
        // #1305 G7: the judged clock. Cycles per ms calibrated before the row (0: no CPU clock), each
        // Step's brain CPU ms, the CPU-worst frame (index, time, its wall ms, its preempted calls and its
        // owner split), and the brain calls and Steps the OS preempted over the whole row.
        internal double CyclesPerMs, BrainCpuMaxWallMs;
        internal int BrainCpuMaxFrame, BrainCpuMaxPreempted, PreemptedCalls, PreemptedFrames;
        internal float BrainCpuMaxAt;
        internal string BrainCpuMaxOwners;
        internal readonly List<double> BrainCpuMs = new List<double>();
        internal float Seconds, BrainMaxAt;
        internal List<Decision>[] Sequences;
        internal int[] Shots, Swings, Repositions;
        internal float[] Closest, LaneHeld;
        // #1305 F1: the row's SQUAD_PERF_COST line, or null when the row ran without the ledger.
        internal string Cost;
        internal readonly List<double> UpdateMs = new List<double>(), BrainMs = new List<double>(), PerceptionMs = new List<double>();
    }

    // One scene at one frame rate: what Run's Build made and its Step reads, and what the last Step
    // saw per member (decisions on that frame and their cause, the controller's HasCombatIntent).
    private sealed class Squad
    {
        internal readonly int Fps;
        internal readonly Layout Layout;
        internal readonly EnemyAI[] Members, Dogs;
        internal readonly object[] Combats, Navigators, Brains;
        internal readonly int[] Seen, Decided;
        internal readonly string[] Cause;
        internal readonly bool[] Engaged;
        // The baton snapshot Sequence of the last swing counted; every phase change advances it, so a
        // swing that starts on the frame the previous one ends still reads as a new swing.
        internal readonly uint[] LastSwingSequence;
        // The controller's committed-reposition deadline last seen; a new value is a new reposition.
        internal readonly float[] LastCommit;
        internal readonly List<GameObject> Owned = new List<GameObject>();
        internal readonly RateResult Result;
        internal object Expired;
        internal int PerceivedChanges;
        internal float Began, NextPerception;
        // #1305 F1: the previous Step's Stopwatch timestamp; 0 before the row's first Step.
        internal long LastStep;
        internal double BrainMax = -1, BrainCpuMax = -1;
        // #1305 G7: this Step's brain wall and CPU ms, gen-0 collections and Decide calls per member.
        internal readonly double[] MemberBrainMs, MemberCpuMs;
        internal readonly int[] MemberGc, MemberTicks;

        internal Squad(int fps, Layout layout)
        {
            Fps = fps; Layout = layout;
            int members = layout.Loadout.Length;
            Members = new EnemyAI[members]; Dogs = new EnemyAI[layout.Contacts.Length];
            Combats = new object[members]; Navigators = new object[members]; Brains = new object[members];
            Seen = new int[members]; Decided = new int[members]; Cause = new string[members];
            Engaged = new bool[members]; LastSwingSequence = new uint[members]; LastCommit = new float[members];
            MemberBrainMs = new double[members]; MemberCpuMs = new double[members]; MemberGc = new int[members]; MemberTicks = new int[members];
            Result = new RateResult { Fps = fps, Sequences = new List<Decision>[members],
                Shots = new int[members], Swings = new int[members], Closest = new float[members],
                Repositions = new int[members], LaneHeld = new float[members] };
        }
    }

    // #1433 S2: one UAT_MUTED_* interval: the sink's (Capture's) lines per area, TraceMotion's own Motion
    // lines (stallOwner=; the event-driven Motion lines stay ungated), and the tracer's CountUatLine calls.
    private sealed class UatInterval
    {
        internal bool Muted;
        internal float Seconds;
        internal int Members, Captured, TraceMotion, Counted;
        internal readonly SortedDictionary<string, int> Areas = new SortedDictionary<string, int>(StringComparer.Ordinal);
        internal int Area(string area) => Areas.TryGetValue(area, out int n) ? n : 0;
        // Every line built is counted once: by the sink when it reached it, by CountUatLine when the mute
        // stopped it at its source. Unmuted, Capture replaces Log, so only the sink counts.
        internal int Census => Muted ? Counted + Captured : Captured;
        internal void Add(string line)
        {
            int open = line.IndexOf("[UAT][", StringComparison.Ordinal);
            if (open < 0) return;
            open += 6;
            int close = line.IndexOf(']', open);
            string area = close < 0 ? line.Substring(open) : line.Substring(open, close - open);
            Captured++;
            Areas.TryGetValue(area, out int n); Areas[area] = n + 1;
            if (area == "Motion" && line.IndexOf("stallOwner=", StringComparison.Ordinal) >= 0) TraceMotion++;
        }
        internal string Line => UatRow + " UAT_MUTED_INTERVAL muted=" + (Muted ? "on" : "off") + " fps=" + UatFps + " seconds=" + F(Seconds)
            + " members=" + Members + " gait=" + Area("Gait") + " motion=" + TraceMotion + " motionAll=" + Area("Motion")
            + " motionRequest=" + Area("MotionRequest") + " captured=" + Captured + " countUatLine=" + Counted + " census=" + Census
            + " areas=[" + string.Join(",", Areas.Select(a => a.Key + ":" + a.Value)) + "]";
    }

    private static string F(double v) => v.ToString("0.000", Inv);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static double Percentile(List<double> values, double share)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[Math.Max(0, (int)Math.Ceiling(share * sorted.Count) - 1)];
    }

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool ServerTime(ref double __result) { __result = Time.timeAsDouble; return false; }
    private static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    private static bool EnemyHit(EnemyAI __instance, int __0) { __instance.enemyHP -= __0; return false; }
    private static void ShotReleased(object __instance) { Shots.TryGetValue(__instance, out int n); Shots[__instance] = n + 1; }
    // The production line format (BlacksiteDiagnostics.Log), so the trace reads like a Gale log.
    private static bool Capture(string area, string message)
    {
        long c0 = probeArmed ? Stopwatch.GetTimestamp() : 0;
        if (costLedger != null && (bool)tracerActive.GetValue(null)) countUatLine.Invoke(costLedger, null);
        Lines.Add("[Info   :MoonContracts] [MoonContracts.Blacksite][UAT][" + (area ?? "General") + "] t="
            + Time.time.ToString("0.00", Inv) + " " + message);
        if (c0 != 0)
        {
            long spent = Stopwatch.GetTimestamp() - c0;
            OwnerCalls[OwnerUatSink]++; OwnerTicks[OwnerUatSink] += spent;
            if (OwnerDepth[OwnerDecide] == 0) uatOutsideDecide += spent;
        }
        return false;
    }
    // #1433 S2: the mute and the detail window, answered by the fixture only inside a UAT_MUTED_* interval.
    private static bool UatMuted(ref bool __result) { if (!uatSection) return true; __result = uatMuted; return false; }
    private static bool UatDetailOpen(ref bool __result) { if (!uatSection) return true; __result = true; return false; }
    // #1433 S2: counts BlacksiteHitchTracer.CountUatLine inside an interval; the original always runs.
    private static bool UatCounted() { if (uatSection) uatCounted++; return true; }
    // #1305 G7: the owner probe, prefix and finalizer (SpawnInstrumentation's shape), so a call that
    // throws still closes. Every armed call counts; the time is taken at the outermost entry only.
    private static void OwnerEnter(MethodBase __originalMethod)
    {
        if (!probeArmed || !OwnerOf.TryGetValue(__originalMethod, out int owner)) return;
        OwnerCalls[owner]++;
        if (OwnerDepth[owner]++ == 0) { probesOpen++; OwnerStart[owner] = Stopwatch.GetTimestamp(); }
    }
    private static void OwnerExit(MethodBase __originalMethod)
    {
        if (probesOpen == 0 || !OwnerOf.TryGetValue(__originalMethod, out int owner) || OwnerDepth[owner] == 0) return;
        if (--OwnerDepth[owner] != 0) return;
        probesOpen--;
        OwnerTicks[owner] += Stopwatch.GetTimestamp() - OwnerStart[owner];
    }
    // Patches every overload `name` declared on `owner` with the owner probe for slot `ownerName`.
    // What cannot be resolved or patched is listed and left out of the split; a method with no IL
    // body (an extern Unity binding) is not patched, so no probe changes what it does.
    private static void ProbeOwner(Harmony harmony, Type owner, string typeName, string name, string ownerName, List<string> unavailable)
    {
        int slot = Array.IndexOf(OwnerNames, ownerName);
        if (owner == null) { unavailable.Add("owner probe unavailable: " + typeName + "." + name + " (" + ownerName + ": type not found)"); return; }
        var enter = new HarmonyMethod(typeof(BlacksiteSquadPerfChecks), nameof(OwnerEnter));
        var exit = new HarmonyMethod(typeof(BlacksiteSquadPerfChecks), nameof(OwnerExit));
        int found = 0;
        foreach (var method in AccessTools.GetDeclaredMethods(owner))
        {
            if (method.Name != name) continue;
            found++;
            string label = typeName + "." + name + "(" + string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name)) + ")";
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
            {
                unavailable.Add("owner probe unavailable: " + label + " (" + ownerName + ": no IL body)");
                continue;
            }
            try
            {
                harmony.Patch(method, prefix: enter, finalizer: exit);
                OwnerOf[method] = slot;
                OwnerProbed[slot] = true;
            }
            catch (Exception e) { unavailable.Add("owner probe unavailable: " + label + " (" + ownerName + ": " + e.GetType().Name + " " + e.Message + ")"); }
        }
        if (found == 0) unavailable.Add("owner probe unavailable: " + typeName + "." + name + " (" + ownerName + ": no such method)");
    }
    // Step's owner split starts empty on every Step.
    private static void ResetOwners(Squad s)
    {
        Array.Clear(OwnerTicks, 0, OwnerTicks.Length); Array.Clear(OwnerCalls, 0, OwnerCalls.Length);
        Array.Clear(OwnerDepth, 0, OwnerDepth.Length);
        probesOpen = 0; uatOutsideDecide = 0;
        Array.Clear(s.MemberBrainMs, 0, s.MemberBrainMs.Length); Array.Clear(s.MemberGc, 0, s.MemberGc.Length);
        Array.Clear(s.MemberTicks, 0, s.MemberTicks.Length); Array.Clear(s.MemberCpuMs, 0, s.MemberCpuMs.Length);
    }
    // The Step's owner split into the row's totals.
    private static void FoldOwners(RateResult r)
    {
        for (int o = 0; o < OwnerNames.Length; o++) { r.OwnerTicks[o] += OwnerTicks[o]; r.OwnerCalls[o] += OwnerCalls[o]; }
    }
    // The Step's split, formatted on a new worst brain frame only: each stepped member's brain wall ms
    // (and CPU ms when the row has the cycle clock), gen-0 collections, decisions and Decide calls; the
    // brain's and the whole Step's collections; each probed owner's inclusive ms / calls; the brain
    // total (wall, CPU) and its wall rest outside Decide and the UAT sink.
    private static string Owners(Squad s, double brain, double brainCpu, int stepGc)
    {
        bool cpu = s.Result.CyclesPerMs > 0;
        var text = new StringBuilder("members=[");
        int gc = 0;
        bool first = true;
        for (int i = 0; i < s.Members.Length; i++)
        {
            if (s.Layout.Standing[i]) continue;
            if (!first) text.Append(", ");
            first = false;
            gc += s.MemberGc[i];
            text.Append(i).Append(':').Append(F(s.MemberBrainMs[i])).Append("ms");
            if (cpu) text.Append(" cpu=").Append(F(s.MemberCpuMs[i]));
            text.Append(" gc=").Append(s.MemberGc[i]).Append(" dec=").Append(s.Decided[i]);
            if (OwnerProbed[OwnerDecide]) text.Append(" ticks=").Append(s.MemberTicks[i]);
        }
        text.Append("] gc=").Append(gc).Append(" stepGc=").Append(stepGc);
        for (int o = 0; o < OwnerNames.Length; o++)
            if (OwnerProbed[o]) text.Append(' ').Append(OwnerNames[o]).Append('=').Append(F(Ms(OwnerTicks[o]))).Append('/').Append(OwnerCalls[o]);
        text.Append(" brain=").Append(F(brain));
        if (cpu) text.Append(" brainCpu=").Append(F(brainCpu));
        if (OwnerProbed[OwnerDecide]) text.Append(" rest=").Append(F(brain - Ms(OwnerTicks[OwnerDecide]) - Ms(uatOutsideDecide)));
        return text.ToString();
    }
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static string Argument(string flag)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        string contractsPath = Argument("-contractsBundlePath");
        Check(contractsPath != null && Argument("-equipmentBundlePath") != null,
            Row + " squad perf: the rows run the actual soldier prefab and the batons' equipment, so they need -contractsBundlePath and -equipmentBundlePath");
        string evidencePath = Path.GetFullPath(Path.Combine(Application.dataPath, "../squad-perf-evidence.txt"));
        string tracePath = Path.GetFullPath(Path.Combine(Application.dataPath, "../squad-perf-uat.log"));

        var harmony = new Harmony(parent.Id + ".squadPerf");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var targetingType = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var loaderType = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var worldType = assembly.GetType(Ns + "BlacksiteWorldModel", true);
        var worldRowType = assembly.GetType(Ns + "BlacksiteWorldRow", true);
        var causeType = assembly.GetType(Ns + "BlacksiteDecisionCause", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        var brainType = AccessTools.Property(soldierType, "Brain").PropertyType;
        float visualTick = Convert.ToSingle(AccessTools.Field(assembly.GetType(Ns + "BlacksiteSightPolicy", true), "VisualTickSeconds").GetValue(null));
        int soldierHealth = Convert.ToInt32(AccessTools.Field(policyType, "SoldierHealth").GetValue(null));
        float batonRange = Convert.ToSingle(AccessTools.Field(policyType, "BatonAttackRange").GetValue(null));
        var bridge = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
        var pursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
        var leaseType = bridge.GetNestedType("Pursuit", BindingFlags.NonPublic);
        var batonVariable = AccessTools.Field(soldierType, "_baton");
        var batonValue = AccessTools.Property(batonVariable.FieldType, "Value");
        var batonPhase = AccessTools.Field(batonValue.PropertyType, "Phase");
        var batonSequence = AccessTools.Field(batonValue.PropertyType, "Sequence");
        object swingPhase = Enum.Parse(batonPhase.FieldType, "Swing");
        // The dogs this run leased; the finally block takes their leases back whatever threw.
        var leased = new List<EnemyAI>();

        MethodInfo Required(Type owner, string name, params Type[] types)
        {
            var method = types.Length == 0 ? AccessTools.Method(owner, name) : AccessTools.Method(owner, name, types);
            if (method == null) throw new Exception(Row + " squad perf: production " + owner.Name + "." + name + " is missing");
            return method;
        }
        MethodInfo Getter(Type owner, string name)
        {
            var getter = AccessTools.PropertyGetter(owner, name);
            if (getter == null) throw new Exception(Row + " squad perf: production " + owner.Name + "." + name + " is missing");
            return getter;
        }
        // BlacksiteSoldierAI.Update's statements, in its order, and the perception pass's.
        var measure = Required(soldierType, "MeasureActualMovement");
        var animation = Required(soldierType, "UpdateAnimation");
        var presentation = Required(soldierType, "UpdateEquipmentPresentation");
        var maintenance = Required(navigatorType, "TickMaintenance");
        var ladder = Required(navigatorType, "TickWorldLadder");
        var jump = Required(navigatorType, "TickJump");
        var ensureCombat = Required(soldierType, "EnsureCombatController");
        var reaction = Required(soldierType, "TickMonsterReaction");
        var rotation = Required(navigatorType, "SetAutomaticRotation", typeof(bool));
        var agentOwnsRotation = Getter(soldierType, "AgentOwnsRotation");
        var tick = Required(controllerType, "TickServer", typeof(bool));
        var disabled = Required(soldierType, "ResolveCombatDisabledServer");
        var poseFlags = Required(soldierType, "UpdatePoseFlagsServer", typeof(bool));
        var facing = Required(soldierType, "UpdateFacing");
        var frameEntry = Required(brainType, "Frame");
        var decisionCount = Getter(brainType, "Decisions");
        var lastCause = Getter(brainType, "LastCause");
        var intentRow = Getter(soldierType, "Intent");
        var perceive = Required(soldierType, "PerceiveServer");
        // #1305 H (C4): the pass computes each member's monster reaction after its look; the base DLL
        // has no such step (its TickMonsterReaction polls on its own clock).
        var observeReaction = AccessTools.Method(soldierType, "ObserveMonsterReactionServer");
        var expire = Required(worldType, "Expire");
        var changeCount = Getter(worldType, "ChangeCount");
        var request = Required(soldierType, "RequestDecision", causeType);
        object worldCause = Enum.Parse(causeType, "World");
        var engageable = Required(soldierType, "ContactEngageable", typeof(EnemyAI));
        var combatIntent = Getter(controllerType, "HasCombatIntent");
        var findTarget = Required(soldierType, "TryFindCombatTarget",
            typeof(PlayerControllerB).MakeByRefType(), typeof(EnemyAI).MakeByRefType());
        // SQUAD_RIFLE_LANE: the controller's last fire readiness and its committed-reposition deadline.
        var fireReadiness = Getter(controllerType, "LastFireReadiness");
        object friendlyLane = Enum.Parse(fireReadiness.ReturnType, "FriendlyLane");
        var commitDeadline = AccessTools.Field(controllerType, "_repositionCommittedUntil");
        if (commitDeadline == null) throw new Exception(Row + " squad perf: production BlacksiteCombatController._repositionCommittedUntil is missing");
        // #1305 F1: the live [UAT][Cost] table. The production hitch ledger behind BlacksiteHitchTracer,
        // its scopes entered round the statements Step runs, one frame closed per Step, and the
        // soldiers' census at the end of each six-member rate row.
        var tracerType = assembly.GetType(Ns + "BlacksiteHitchTracer", true);
        var scopeType = assembly.GetType(Ns + "BlacksiteHitchScope", true);
        var ledgerType = assembly.GetType(Ns + "BlacksiteHitchLedger", true);
        var activeField = AccessTools.Field(tracerType, "_active");
        if (activeField == null || activeField.FieldType != typeof(bool)) throw new Exception(Row + " squad perf: production BlacksiteHitchTracer._active (bool) is missing");
        var ledgerField = AccessTools.Field(tracerType, "Ledger");
        var ledgerProperty = ledgerField == null ? AccessTools.Property(tracerType, "Ledger") : null;
        object ledger = ledgerField != null ? ledgerField.GetValue(null) : ledgerProperty?.GetValue(null);
        if (ledger == null || !ledgerType.IsInstanceOfType(ledger)) throw new Exception(Row + " squad perf: production BlacksiteHitchTracer.Ledger is missing");
        var scopeMethod = Required(tracerType, "Scope", scopeType);
        var closeFrame = Required(ledgerType, "CloseFrame", typeof(int), typeof(double));
        var flushCost = Required(ledgerType, "FlushCost", typeof(bool), typeof(bool));
        var countUat = Required(ledgerType, "CountUatLine");
        var resetLedger = Required(ledgerType, "Reset");
        var addToCensus = Required(soldierType, "AddToCostCensus", ledgerType);
        // #1433 S2: each UAT_MUTED_* interval starts with no rate limiter or detail window left over.
        var resetDiagnostics = Required(diagnosticsType, "Reset");
        object[] ScopeArgs(string name)
        {
            if (!Enum.IsDefined(scopeType, name)) throw new Exception(Row + " squad perf: production BlacksiteHitchScope." + name + " is missing");
            return new[] { Enum.Parse(scopeType, name) };
        }
        object[] soldierUpdateScope = ScopeArgs("SoldierUpdate"), diagnosticsScope = ScopeArgs("SoldierDiagnostics"),
            animationScope = ScopeArgs("SoldierAnimation"), presentationScope = ScopeArgs("SoldierPresentation"),
            navigatorScope = ScopeArgs("SoldierNavigator"), combatScope = ScopeArgs("SoldierCombat"),
            brainScope = ScopeArgs("SoldierBrain"), perceptionScope = ScopeArgs("SquadPerception");
        // Whether the running row feeds the ledger; Step's scopes are no-ops (null) otherwise.
        bool costing = false;
        IDisposable Scoped(object[] scope) => costing ? (IDisposable)scopeMethod.Invoke(null, scope) : null;
        void EndCosting()
        {
            costing = false;
            activeField.SetValue(null, false);
            resetLedger.Invoke(ledger, null);
        }

        var owned = new List<GameObject>();
        GameObject Make(string name, Vector3 at) { var go = new GameObject(name); owned.Add(go); go.transform.position = at; return go; }
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance; var oldNetwork = GameNetworkManager.Instance;
        float savedCapture = Time.captureDeltaTime;
        object savedEquipmentBundle = AccessTools.Field(assetsType, "_bundle").GetValue(null);
        object savedEquipmentAttempted = AccessTools.Field(assetsType, "_attempted").GetValue(null);
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        // Assigned inside the try block; RunRate reads them.
        FixtureRoundManager manager = null; GameObject prefab = null; EnemyType soldierEnemyType = null;
        var results = new List<RateResult>();
        // #1305 F1: one SQUAD_PERF_INVENTORY line per member of the first timed squad.
        var inventory = new List<string>();
        // #1305 G7: one "owner probe unavailable" line per probe that could not be installed.
        var ownerUnavailable = new List<string>();
        // #1305 G7: why the thread cycle clock cannot be read, or null; SQUAD_PERF fails on it.
        string cycleClockError = null;
        var trace = new StringBuilder();
        Lines.Clear(); fixtureWorld = null;
        costLedger = ledger; tracerActive = activeField; countUatLine = countUat;
        try
        {
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception(Row + " squad perf: fixture boundary " + prefix + " has no production method");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteSquadPerfChecks), prefix));
            }
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Patch(method, nameof(Skip)); }
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            // The installed base Start expects a spawned scene enemy; the soldier's own Start runs.
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            // Returns on its first line for an unspawned NetworkObject; its statements are entered below.
            Patch(AccessTools.Method(soldierType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(ServerTime));
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon));
            foreach (string name in new[] { "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(FixtureWorld));
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(Capture));
            // #1433 S2: UAT_MUTED_*: the mute, every detail window and the census, the fixture's only inside an interval.
            Patch(AccessTools.PropertyGetter(diagnosticsType, "OutputMuted"), nameof(UatMuted));
            Patch(AccessTools.Method(diagnosticsType, "IsDetailOpen", new[] { typeof(int) }), nameof(UatDetailOpen));
            Patch(AccessTools.Method(tracerType, "CountUatLine"), nameof(UatCounted));
            // The dogs are bodies the fixture places; none of their own Unity entry points run.
            foreach (var type in new[] { typeof(EnemyAI), typeof(MouthDogAI) })
                foreach (var name in new[] { "OnEnable", "OnDisable", "Update", "LateUpdate", "FixedUpdate", "DoAIInterval" })
                { var method = AccessTools.Method(type, name); if (method != null && method.DeclaringType == type) Patch(method, nameof(Skip)); }
            foreach (var name in new[] { "Awake", "Start", "OnDestroy" })
            { var method = AccessTools.Method(typeof(MouthDogAI), name); if (method != null && method.DeclaringType == typeof(MouthDogAI)) Patch(method, nameof(Skip)); }
            // Observation only: every round the production controller releases.
            harmony.Patch(Required(soldierType, "PresentAuthoritativeShot"),
                postfix: new HarmonyMethod(typeof(BlacksiteSquadPerfChecks), nameof(ShotReleased)));
            // #1305 G7: the owner probes, once, before any row runs (OwnerNames).
            var reachabilityType = assembly.GetType(Ns + "BlacksiteReachability", false);
            var coordinatorType = assembly.GetType(Ns + "BlacksiteInteractionCoordinator", false);
            var motionOwnerType = navigatorType?.GetNestedType("BlacksiteMotionOwner", BindingFlags.NonPublic | BindingFlags.Public);
            ProbeOwner(harmony, reachabilityType, "BlacksiteReachability", "Route", "Route", ownerUnavailable);
            ProbeOwner(harmony, reachabilityType, "BlacksiteReachability", "Walk", "Walk", ownerUnavailable);
            foreach (var name in new[] { "SetDestination", "SetPath", "ResetPath" })
                ProbeOwner(harmony, typeof(NavMeshAgent), "NavMeshAgent", name, "Agent", ownerUnavailable);
            ProbeOwner(harmony, coordinatorType, "BlacksiteInteractionCoordinator", "TryHandleDestination", "Handle", ownerUnavailable);
            ProbeOwner(harmony, motionOwnerType, "BlacksiteMotionOwner", "Request", "MotionRequest", ownerUnavailable);
            ProbeOwner(harmony, navigatorType, "BlacksiteNavigator", "RefuseHazardRoute", "Hazard", ownerUnavailable);
            ProbeOwner(harmony, controllerType, "BlacksiteCombatController", "TryFindCombatPosition", "RifleSearch", ownerUnavailable);
            ProbeOwner(harmony, controllerType, "BlacksiteCombatController", "TryFindFlankPosition", "Flank", ownerUnavailable);
            ProbeOwner(harmony, soldierType, "BlacksiteSoldierAI", "CloseOnBatonTarget", "BatonLanes", ownerUnavailable);
            foreach (var name in new[] { "Log", "LogWarning", "LogError", "LogFormat", "LogWarningFormat", "LogErrorFormat", "LogException", "LogAssertion" })
                ProbeOwner(harmony, typeof(Debug), "Debug", name, "UnityLog", ownerUnavailable);
            var bepLogType = AccessTools.TypeByName("BepInEx.Logging.ManualLogSource");
            foreach (var name in new[] { "Log", "LogInfo", "LogWarning", "LogError", "LogDebug", "LogMessage", "LogFatal" })
                ProbeOwner(harmony, bepLogType, "ManualLogSource", name, "BepLog", ownerUnavailable);
            foreach (var name in new[] { "Play", "PlayOneShot", "PlayDelayed", "PlayScheduled" })
                ProbeOwner(harmony, typeof(AudioSource), "AudioSource", name, "Audio", ownerUnavailable);
            ProbeOwner(harmony, brainType, "BlacksiteSoldierBrain", "Tick", "Decide", ownerUnavailable);
            // Capture is the UAT sink and patched above.
            OwnerProbed[OwnerUatSink] = true;
            foreach (var line in ownerUnavailable) Debug.Log(line);
            // #1305 G7: the judged clock, read once here; no fallback to wall time.
            try
            {
                cycleThread = GetCurrentThread();
                if (!QueryThreadCycleTime(cycleThread, out _)) cycleClockError = "QueryThreadCycleTime returned false";
            }
            catch (Exception e) { cycleClockError = e.GetType().Name + " " + e.Message; }
            if (cycleClockError != null) Debug.Log("thread cycle clock unavailable: " + cycleClockError);
            if (!InternalEditorUtility.tags.Contains("Enemy")) InternalEditorUtility.AddTag("Enemy");

            // ---- the world -------------------------------------------------------------------
            var round = Make("SquadPerfRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Layer 11 is the world the sight test sees; the dogs' bodies are on Enemies (19).
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 1;
            manager = Make("SquadPerfRoundManager", Vector3.zero).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            // The host, through the shipped setter (d1d01789): RequestDecision's guard reads it.
            var isServer = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
            Check(isServer != null && isServer.GetSetMethod(true) != null, Row + " squad perf: installed NetworkBehaviour.IsServer is settable");
            isServer.SetValue(manager, true);
            var network = Make("SquadPerfNetwork", Vector3.zero).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            // One uncontrolled player far away: the player scan exists and considers nobody.
            var player = Make("SquadPerfAbsentPlayer", new Vector3(Base + 200f, 0f, Base + 200f)).AddComponent<FixturePlayer>();
            player.gameplayCamera = Make("SquadPerfAbsentPlayerCamera", player.transform.position + Vector3.up * 1.6f).AddComponent<Camera>();
            player.playerEye = player.gameplayCamera.transform;
            player.isPlayerControlled = false; player.isPlayerDead = false; player.isInsideFactory = false;
            round.allPlayerScripts = new[] { (PlayerControllerB)player };
            network.localPlayerController = player;

            var ground = Make("SquadPerfGround", new Vector3(Base, -.1f, Base)); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(80f, .2f, 80f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(80f, .2f, 80f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(90f, 12f, 90f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + " squad perf: the fixture bakes its ground");
            mesh = NavMesh.AddNavMeshData(data);

            // ---- the actual soldier prefab and equipment bundle --------------------------------
            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var contracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath)) ?? AssetBundle.LoadFromFile(contractsPath);
            Check(contracts != null, Row + " squad perf: the contracts bundle loads");
            prefab = contracts.LoadAsset<GameObject>(prefabPath);
            Check(prefab != null, Row + " squad perf: the actual soldier prefab loads");
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
                ?? AssetBundle.LoadFromFile(Argument("-equipmentBundlePath"));
            Check(equipment != null, Row + " squad perf: the equipment bundle loads");
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            soldierEnemyType = (EnemyType)AccessTools.Method(loaderType, "CreateBlacksiteSoldierEnemyType").Invoke(null, new object[] { prefab });
            Check(soldierEnemyType != null, Row + " squad perf: the production EnemyType");

            await RunRate(SquadLayout, Rates[0], WarmupSeconds, false);
            foreach (int fps in Rates)
                results.Add(await RunRate(SquadLayout, fps, RowSeconds, true));
            var flankResults = new List<RateResult>();
            var switchResults = new List<RateResult>();
            foreach (int fps in Rates)
            {
                flankResults.Add(await RunRate(FlankLayout, fps, LaneSceneSeconds, false));
                switchResults.Add(await RunRate(SwitchLayout, fps, LaneSceneSeconds, false));
            }
            var eventFailures = new List<string>();
            var eventEvidence = new List<string>();
            await RunEventRows(eventFailures, eventEvidence);
            // #1433 S2: UAT_MUTED_*: the unmuted control, then the muted interval, each on a fresh squad.
            var uatOn = await RunUatInterval(UatOnLayout, false);
            var uatOff = await RunUatInterval(UatMutedLayout, true);

            // ---- the evidence ------------------------------------------------------------------
            var evidence = new StringBuilder();
            evidence.AppendLine("# " + Row + " squad perf evidence; assembly=" + assembly.Location + " seconds=" + F(RowSeconds)
                + " seed=" + Seed + " loadout=" + string.Join(",", Loadout.Select(Equipment)));
            foreach (var line in inventory) evidence.AppendLine(line);
            foreach (var line in ownerUnavailable) evidence.AppendLine(line);
            foreach (var r in results)
            {
                evidence.AppendLine(Summary(r)); evidence.AppendLine(r.Cost);
                evidence.AppendLine(OwnersLine(r, true)); evidence.AppendLine(OwnersLine(r, false)); evidence.AppendLine(OwnerTotalsLine(r));
            }
            foreach (var r in results)
                for (int m = 0; m < r.Sequences.Length; m++)
                    evidence.AppendLine("SQUAD_PERF_ENGAGE fps=" + r.Fps + " member=" + m + " equipment=" + Equipment(Loadout[m]) + " " + Engagement(r, m));
            foreach (var r in results)
                for (int m = 0; m < Loadout.Length; m++)
                    if (Loadout[m] == 0) evidence.AppendLine("SQUAD_RIFLE_LANE fps=" + r.Fps + " member=" + m + " " + Lane(r, m));
            foreach (var r in flankResults) evidence.AppendLine("SQUAD_RIFLE_LANE_FLANK fps=" + r.Fps + " member=0 " + Lane(r, 0) + " " + LastDecisions(r, 0));
            foreach (var r in switchResults) evidence.AppendLine("SQUAD_RIFLE_LANE_SWITCH fps=" + r.Fps + " member=0 " + Lane(r, 0) + " " + LastDecisions(r, 0));
            foreach (var r in results)
                for (int m = 0; m < r.Sequences.Length; m++)
                    evidence.AppendLine("SQUAD_PERF_SEQUENCE fps=" + r.Fps + " member=" + m + " equipment=" + Equipment(Loadout[m])
                        + " decisions=" + r.Sequences[m].Count + " sequence=" + string.Join(" ", r.Sequences[m].Select(d => d.Token + "@" + F(d.At))));
            foreach (var line in eventEvidence) evidence.AppendLine(line);
            evidence.AppendLine(uatOn.Line); evidence.AppendLine(uatOff.Line);
            Directory.CreateDirectory(Path.GetDirectoryName(evidencePath));
            File.WriteAllText(evidencePath, evidence.ToString());
            File.WriteAllText(tracePath, trace.ToString());
            foreach (var r in results) { Debug.Log(Summary(r)); Debug.Log(OwnersLine(r, true)); Debug.Log(OwnersLine(r, false)); Debug.Log(OwnerTotalsLine(r)); }
            Debug.Log("SQUAD_PERF_EVIDENCE path=" + evidencePath + " trace=" + tracePath);

            // ---- SQUAD_RIFLE_LANE_FLANK / SQUAD_RIFLE_LANE_SWITCH ------------------------------
            var unflanked = flankResults.Where(r => r.Shots[0] < LaneSceneMinimumRounds).Select(r => r.Fps + " fps: " + Lane(r, 0) + " " + LastDecisions(r, 0)).ToList();
            Check(unflanked.Count == 0,
                Row + " SQUAD_RIFLE_LANE_FLANK: a rifle whose only dog has a squadmate standing in his lane, with no step beside his spot "
                + "that clears it, must walk round the dog to a clear lane and release at least " + LaneSceneMinimumRounds + " rounds in "
                + F(LaneSceneSeconds) + " s; " + string.Join(" || ", unflanked) + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            var unswitched = switchResults.Where(r => r.Shots[0] < LaneSceneMinimumRounds).Select(r => r.Fps + " fps: " + Lane(r, 0) + " " + LastDecisions(r, 0)).ToList();
            Check(unswitched.Count == 0,
                Row + " SQUAD_RIFLE_LANE_SWITCH: a rifle whose dog has a squadmate standing in his lane and walls taking every flank spot's "
                + "line, with a second dog in view down a clear lane, must switch to it and release at least " + LaneSceneMinimumRounds
                + " rounds in " + F(LaneSceneSeconds) + " s; " + string.Join(" || ", unswitched) + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            Debug.Log("PASS " + Row + " SQUAD_RIFLE_LANE_FLANK / SQUAD_RIFLE_LANE_SWITCH: the rifle fired past a squadmate standing in his lane, "
                + "by the flank: " + string.Join("; ", flankResults.Select(r => r.Fps + " fps " + Lane(r, 0)))
                + "; by the switch: " + string.Join("; ", switchResults.Select(r => r.Fps + " fps " + Lane(r, 0))) + ".");

            // ---- SQUAD_ENGAGE ------------------------------------------------------------------
            var idle = new List<string>();
            foreach (var r in results)
                for (int m = 0; m < Loadout.Length; m++)
                {
                    bool fought = Loadout[m] == 1 ? r.Closest[m] <= batonRange && r.Swings[m] >= MinimumBatonSwings : r.Shots[m] > 0;
                    if (fought) continue;
                    var last = r.Sequences[m].Skip(Math.Max(0, r.Sequences[m].Count - 6));
                    idle.Add(r.Fps + " fps member " + m + " (" + Equipment(Loadout[m]) + "): " + Engagement(r, m) + " decisions="
                        + r.Sequences[m].Count + " last=" + string.Join(" ", last.Select(d => d.Token + "@" + F(d.At))));
                }
            Check(idle.Count == 0,
                Row + " SQUAD_ENGAGE: every member must fight the hunting dogs at every rate - a rifle releases at least one round, a baton "
                + "closes to " + F(batonRange) + " m of a dog and swings at least " + MinimumBatonSwings + " times in " + F(RowSeconds) + " s; "
                + string.Join(" || ", idle) + ". Evidence " + evidencePath + ", UAT trace " + tracePath);

            // ---- SQUAD_RIFLE_LANE --------------------------------------------------------------
            var shortLanes = new List<string>();
            for (int k = 0; k < results.Count; k++)
                if (results[k].Shots[LaneRifle] < LaneRifleMinimumRounds[k])
                    shortLanes.Add(results[k].Fps + " fps: member " + LaneRifle + " rounds=" + results[k].Shots[LaneRifle] + " (needs "
                        + LaneRifleMinimumRounds[k] + "); rifles " + string.Join(", ", Enumerable.Range(0, Loadout.Length)
                            .Where(m => Loadout[m] == 0).Select(m => "member " + m + " " + Lane(results[k], m))));
            Check(shortLanes.Count == 0,
                Row + " SQUAD_RIFLE_LANE: rifle member " + LaneRifle + " has batons standing in his lane to his dog and must find a firing "
                + "position round them, releasing at least " + string.Join(" / ", LaneRifleMinimumRounds) + " rounds at "
                + string.Join(" / ", Rates) + " fps (two thirds of the base build's 18 / 13 / 16); "
                + string.Join(" || ", shortLanes) + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            Debug.Log("PASS " + Row + " SQUAD_RIFLE_LANE: rifle member " + LaneRifle + " fired past the batons standing in his lane: "
                + string.Join("; ", results.Select(r => r.Fps + " fps " + Lane(r, LaneRifle))) + ".");

            // ---- SQUAD_COMBAT_END / SQUAD_ENGAGEABLE_WORLD ---------------------------------------
            Check(eventFailures.Count == 0, string.Join(" || ", eventFailures) + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            Debug.Log("PASS " + Row + " SQUAD_COMBAT_END / SQUAD_ENGAGEABLE_WORLD: at " + EventRowsFps + " fps, each baton whose controller "
                + "dropped its engagement under a committed Combat decided once, on the next frame, for Outcome; each rifleman on his fallback "
                + "decided for World within one perception pass of a dog becoming his target through a squadmate's pursuit lease: "
                + string.Join("; ", eventEvidence) + ".");

            // ---- SQUAD_PERF --------------------------------------------------------------------
            // #1305 G7: judged on the brain's own CPU time; on a saturated machine its wall time is the OS's.
            Check(cycleClockError == null, Row + " SQUAD_PERF: thread cycle clock unavailable (" + cycleClockError
                + "); the row judges the brain's own CPU time (kernel32 QueryThreadCycleTime) and never falls back to wall time");
            var overBudget = results.Where(r => r.BrainCpuMs.Max() >= BrainBudgetMs)
                .Select(r => r.Fps + " fps: brain CPU " + F(r.BrainCpuMs.Max()) + " ms on frame " + r.BrainCpuMaxFrame + " (t=" + F(r.BrainCpuMaxAt)
                    + " s; wall " + F(r.BrainCpuMaxWallMs) + " ms; preempted calls " + r.BrainCpuMaxPreempted + ") owners: " + r.BrainCpuMaxOwners).ToList();
            Check(overBudget.Count == 0,
                Row + " SQUAD_PERF: the brain's own CPU time in one frame (six Brain.Frame() calls, decisions included, thread cycle time) must stay under "
                + F(BrainBudgetMs) + " ms; " + string.Join("; ", overBudget));
            Debug.Log("PASS " + Row + " SQUAD_ENGAGE / SQUAD_PERF: six production members (" + string.Join(",", Loadout.Select(Equipment))
                + ") against two hunting dogs, " + F(RowSeconds) + " s per rate, every member fighting at every rate ("
                + string.Join("; ", results.Select(r => r.Fps + " fps shots=" + r.Shots.Sum() + " swings=" + r.Swings.Sum()
                    + " decisions=" + string.Join("/", r.Sequences.Select(q => q.Count))))
                + ") and a brain CPU time under " + F(BrainBudgetMs) + " ms on every frame: "
                + string.Join("; ", results.Select(r => r.Fps + " fps brain CPU max=" + F(r.BrainCpuMs.Max()) + " ms (wall max=" + F(r.BrainMs.Max())
                    + " ms, preempted calls=" + r.PreemptedCalls + ") update max=" + F(r.UpdateMs.Max()) + " ms"))
                + ". Evidence " + evidencePath + ", UAT trace " + tracePath + ".");

            // ---- UAT_MUTED_BUILDS / UAT_MUTED_CENSUS ---------------------------------------------
            // #1433 S2: muted, a gated producer builds nothing, and the census still counts every line it would have.
            Debug.Log(uatOn.Line); Debug.Log(uatOff.Line);
            Check(uatOff.Area("Gait") == 0 && uatOff.TraceMotion == 0 && uatOff.Area("MotionRequest") == 0
                && uatOn.Area("Gait") > 0 && uatOn.TraceMotion > 0,
                UatRow + " UAT_MUTED_BUILDS: with Blacksite UAT Output Muted on and every member's detail window open, no Gait, TraceMotion "
                + "(Motion stallOwner=) or MotionRequest line may reach the sink, and the unmuted control must print Gait and TraceMotion lines; "
                + "muted gait=" + uatOff.Area("Gait") + " motion=" + uatOff.TraceMotion + " motionRequest=" + uatOff.Area("MotionRequest")
                + ", unmuted gait=" + uatOn.Area("Gait") + " motion=" + uatOn.TraceMotion + " motionRequest=" + uatOn.Area("MotionRequest")
                + " (" + F(uatOff.Seconds) + " s / " + F(uatOn.Seconds) + " s at " + UatFps + " fps, " + uatOff.Members + " members). "
                + uatOn.Line + " || " + uatOff.Line + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            Debug.Log("PASS " + UatRow + " UAT_MUTED_BUILDS: muted, the sink saw no Gait, TraceMotion or MotionRequest line in "
                + F(uatOff.Seconds) + " s; the unmuted control saw gait=" + uatOn.Area("Gait") + " motion=" + uatOn.TraceMotion
                + " motionRequest=" + uatOn.Area("MotionRequest") + ".");
            float uatMinimumCounted = UatMinimumCountsPerMemberSecond * uatOff.Members * uatOff.Seconds;
            bool uatCensusHolds = uatOn.Census > 0 && Math.Abs(uatOff.Census - uatOn.Census) <= UatCensusTolerance * uatOn.Census;
            Check(uatCensusHolds && uatOn.Counted == 0 && uatOff.Counted >= uatMinimumCounted,
                UatRow + " UAT_MUTED_CENSUS: the muted census (CountUatLine calls + sink lines) must be within "
                + (UatCensusTolerance * 100f).ToString("0", Inv) + "% of the unmuted census (sink lines), CountUatLine must count nothing "
                + "unmuted (Capture replaces Log there, so any count is a gate's double count), and CountUatLine must count at least "
                + UatMinimumCountsPerMemberSecond + " lines per member per muted second (" + F(uatMinimumCounted) + "); muted census="
                + uatOff.Census + " (countUatLine=" + uatOff.Counted + " + sink=" + uatOff.Captured + "), unmuted census=" + uatOn.Census
                + " (sink=" + uatOn.Captured + "), unmuted countUatLine=" + uatOn.Counted + " (must be 0). " + uatOn.Line + " || " + uatOff.Line
                + ". Evidence " + evidencePath + ", UAT trace " + tracePath);
            Debug.Log("PASS " + UatRow + " UAT_MUTED_CENSUS: muted census=" + uatOff.Census + " (countUatLine=" + uatOff.Counted + " + sink="
                + uatOff.Captured + ", at least " + F(uatMinimumCounted) + " counted) against unmuted census=" + uatOn.Census + ", within "
                + (UatCensusTolerance * 100f).ToString("0", Inv) + "%.");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            foreach (var dog in leased) pursuits.Remove(dog);
            leased.Clear(); Shots.Clear();
            AccessTools.Field(assetsType, "_bundle").SetValue(null, savedEquipmentBundle);
            AccessTools.Field(assetsType, "_attempted").SetValue(null, savedEquipmentAttempted);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            harmony.UnpatchSelf();
            probeArmed = false; probesOpen = 0; uatOutsideDecide = 0;
            uatSection = false; uatMuted = false; uatCounted = 0;
            OwnerOf.Clear(); Array.Clear(OwnerProbed, 0, OwnerProbed.Length); Array.Clear(OwnerDepth, 0, OwnerDepth.Length);
            EndCosting();
            costLedger = null; tracerActive = null; countUatLine = null;
            Lines.Clear(); fixtureWorld = null;
        }

        // ---- one scene at one frame rate: a fresh cast and contacts, built and Started -------------
        async Task<Squad> Build(Layout layout, int fps, bool hunting)
        {
            var s = new Squad(fps, layout);
            try { await Populate(s, hunting); }
            catch { Teardown(s); throw; }
            return s;
        }

        async Task Populate(Squad s, bool hunting)
        {
            int fps = s.Fps;
            Layout layout = s.Layout;
            float dt = 1f / fps;
            Time.captureDeltaTime = dt;
            await NextFrame(); await NextFrame();
            Check(Mathf.Abs(Time.deltaTime - dt) <= 1e-5f, Row + " squad perf: a play-mode frame must be 1/" + fps + " s, saw " + Time.deltaTime);
            UnityEngine.Random.InitState(Seed);
            Lines.Clear();
            fixtureWorld = Activator.CreateInstance(worldType, true);
            manager.SpawnedEnemies.Clear();

            // The scene's walls, on the world layer the sight test and the line checks see.
            foreach (var wall in layout.Walls)
            {
                var block = new GameObject("SquadPerfWall"); s.Owned.Add(block); block.layer = 11;
                block.transform.position = new Vector3(Base, 0f, Base) + wall.center;
                block.AddComponent<BoxCollider>().size = wall.size;
            }

            // The contacts: Eyeless Dog bodies standing on the ground ahead of the squad.
            for (int c = 0; c < layout.Contacts.Length; c++)
            {
                var root = new GameObject("SquadPerfDog" + layout.Name + fps + "_" + c); s.Owned.Add(root);
                root.transform.position = new Vector3(Base, 0f, Base) + layout.Contacts[c];
                root.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
                var dogAgent = root.AddComponent<NavMeshAgent>();
                var dog = (EnemyAI)root.AddComponent<FixtureDog>();
                dog.agent = dogAgent;
                var dogNet = root.AddComponent<NetworkObject>();
                ulong dogId = layout.IdBase + (ulong)(fps * 10 + 8 + c);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(dogNet, dogId);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(dog, dogId);
                dog.isOutside = true; dog.isEnemyDead = false; dog.stunNormalizedTimer = -1f; dog.enemyHP = 100000;
                dog.ventAnimationFinished = true;
                dog.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                dog.eye = new GameObject("SquadPerfDogEye").transform;
                dog.eye.SetParent(root.transform, false); dog.eye.localPosition = new Vector3(0f, .7f, .5f);
                var body = new GameObject("SquadPerfDogBody"); body.layer = 19; body.tag = "Enemy";
                body.transform.SetParent(root.transform, false);
                var box = body.AddComponent<BoxCollider>(); box.center = new Vector3(0f, .45f, 0f); box.size = new Vector3(.8f, .9f, 1.4f);
                body.AddComponent<FixtureCollision>().mainScript = dog;
                // A standing body: it neither steers round the squad nor yields to it.
                dogAgent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
                dogAgent.avoidancePriority = 0;
                dogAgent.Warp(root.transform.position);
                manager.SpawnedEnemies.Add(dog);
                s.Dogs[c] = dog;
            }

            // The cast, through the same path ContractAssetLoader and MovingRifleChecks use.
            Vector3 between = new Vector3(Base, 0f, Base) + layout.Contacts.Aggregate(Vector3.zero, (sum, c) => sum + c) / layout.Contacts.Length;
            for (int i = 0; i < s.Members.Length; i++)
            {
                Vector3 start = new Vector3(Base, 0f, Base) + layout.Members[i];
                Vector3 forward = layout.Loadout[i] == 0 ? Vector3.ProjectOnPlane(between - start, Vector3.up).normalized : Vector3.forward;
                var actor = Object.Instantiate(prefab); s.Owned.Add(actor); actor.name = "SquadPerfMember" + layout.Name + fps + "_" + i;
                foreach (var behaviour in actor.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
                actor.transform.SetPositionAndRotation(start, Quaternion.LookRotation(forward, Vector3.up));
                var scanNode = new GameObject("BlacksiteSoldierScanNode");
                scanNode.transform.SetParent(actor.transform, false);
                scanNode.AddComponent<FixtureScanNode>();
                var agent = actor.AddComponent<NavMeshAgent>();
                var soldier = (EnemyAI)actor.AddComponent(soldierType);
                soldier.agent = agent;
                soldier.enemyType = soldierEnemyType;
                soldier.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                Call(Prop(soldier, "Navigator"), "Bind", agent);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
                // An explicit test: in the editor a missing GetComponent<T> is a fake null that `??` keeps.
                var net = actor.GetComponent<NetworkObject>();
                if (net == null) net = actor.AddComponent<NetworkObject>();
                ulong id = layout.IdBase + (ulong)(fps * 10 + i);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, id);
                Set(soldier, "_index", i);
                var spawn = Get(soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
                Set(spawnState, "IsConfigured", true); Set(spawnState, "MemberIndex", i);
                Set(spawnState, "Equipment", layout.Loadout[i]); Set(spawnState, "Health", soldierHealth);
                Set(spawn, "m_InternalValue", spawnState);
                Set(soldier, "_initialized", true);
                soldier.isOutside = true; soldier.isEnemyDead = false; soldier.stunNormalizedTimer = -1f;
                agent.Warp(start);
                Check((bool)Prop(soldier, "UsesBaton") == (layout.Loadout[i] == 1),
                    Row + " squad perf: member " + i + " carries the " + Equipment(layout.Loadout[i]));
                s.Members[i] = soldier;
            }
            Physics.SyncTransforms();

            // One frame: each soldier's own Start (rig, agent, animator, aim pose, combat controller).
            await NextFrame();
            for (int i = 0; i < s.Members.Length; i++)
            {
                var soldier = s.Members[i];
                Check((bool)Get(soldier, "_runtimeComponentsReady"), Row + " squad perf: the production Start completed for member " + i);
                s.Combats[i] = Get(soldier, "_combatController");
                Check(s.Combats[i] != null, Row + " squad perf: Start built member " + i + "'s combat controller");
                // The mission's spawn configuration (BlacksiteSoldierAI.ConfigureServer) arms the loadout.
                Call(s.Combats[i], "ConfigureServerLoadout");
                AccessTools.Property(soldierType, "PerceptionSlot").SetValue(soldier, i);
                var animator = (Animator)Get(soldier, "_animator");
                Check(animator != null && animator.runtimeAnimatorController != null, Row + " squad perf: member " + i + "'s animator and controller are bound");
                // No camera renders this headless row; Unity evaluates the real animator rather than culling it.
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                s.Navigators[i] = Prop(soldier, "Navigator");
                s.Brains[i] = Prop(soldier, "Brain");
                s.Seen[i] = (int)decisionCount.Invoke(s.Brains[i], null);
                s.Result.Sequences[i] = new List<Decision>();
                s.Result.Closest[i] = float.PositiveInfinity;
            }

            // The hunt: each dog holds a pursuit lease on one member for the whole run, so every
            // stepped member's engagement gate admits every dog from the first perception pass on.
            if (hunting)
            {
                for (int c = 0; c < s.Dogs.Length; c++) Lease(s.Dogs[c], s.Members[layout.Hunts[c]]);
                for (int i = 0; i < s.Members.Length; i++)
                    if (!layout.Standing[i])
                        foreach (var dog in s.Dogs)
                            Check((bool)engageable.Invoke(s.Members[i], new object[] { dog }),
                                Row + " squad perf: fixture - member " + i + " (" + Equipment(layout.Loadout[i]) + ") must find " + dog.name
                                + " engageable (ContactEngageable: an enabled body with a collider, hunting under its pursuit lease)");
            }
            Shots.Clear();
            s.Expired = Activator.CreateInstance(typeof(List<>).MakeGenericType(worldRowType));
            s.PerceivedChanges = (int)changeCount.Invoke(fixtureWorld, null);
            s.Began = Time.time; s.NextPerception = s.Began;
        }

        void Lease(EnemyAI dog, EnemyAI hunted)
        {
            var lease = Activator.CreateInstance(leaseType, true);
            AccessTools.Field(leaseType, "Soldier").SetValue(lease, hunted);
            AccessTools.Field(leaseType, "Expires").SetValue(lease, float.PositiveInfinity);
            pursuits[dog] = lease;
            leased.Add(dog);
        }

        // One server frame of the scene, entered right after a frame boundary: the squad's
        // perception pass (BlacksiteSquadDirector.UpdatePerceptionServer) on its own clock, ahead of
        // the members' Updates, then each member's Update statements and Brain.Frame(), timed; the
        // decisions, the controller's engagement and the fight are read after the timed statements.
        // A standing member is a body: none of it runs. Returns whether the perception pass ran.
        bool Step(Squad s)
        {
            var result = s.Result;
            bool[] standing = s.Layout.Standing;
            float now = Time.time;
            bool pass = now >= s.NextPerception;
            // #1305 G7: the Step's gen-0 collections from here, and its owner split from empty.
            int stepGc = GC.CollectionCount(0);
            ResetOwners(s);
            // #1305 F1: the frame that just ended, from the previous Step to this one, render included,
            // closed as the live tracer closes it; its hitch line, if any, is captured as live logs it.
            if (costing)
            {
                long stepAt = Stopwatch.GetTimestamp();
                if (s.LastStep != 0)
                {
                    var hitch = (string)closeFrame.Invoke(ledger, new object[] { Time.frameCount - 1, Ms(stepAt - s.LastStep) });
                    if (hitch != null) Capture("Hitch", hitch);
                }
                s.LastStep = stepAt;
            }
            using (Scoped(perceptionScope))
            {
                long p0 = Stopwatch.GetTimestamp();
                if (pass)
                {
                    s.NextPerception = now + visualTick;
                    for (int i = 0; i < s.Members.Length; i++)
                        if (!standing[i])
                        {
                            perceive.Invoke(s.Members[i], new object[] { fixtureWorld, now });
                            observeReaction?.Invoke(s.Members[i], null);
                        }
                    ((IList)s.Expired).Clear();
                    expire.Invoke(fixtureWorld, new object[] { now, s.Expired });
                    int changes = (int)changeCount.Invoke(fixtureWorld, null);
                    if (changes != s.PerceivedChanges)
                    {
                        s.PerceivedChanges = changes;
                        for (int i = 0; i < s.Members.Length; i++)
                            if (!standing[i] && !s.Members[i].isEnemyDead) request.Invoke(s.Members[i], new[] { worldCause });
                    }
                }
                result.PerceptionMs.Add(Ms(Stopwatch.GetTimestamp() - p0));
            }

            double update = 0, brain = 0, brainCpu = 0;
            // #1305 G7: the brain's CPU clock runs on rows that calibrated it; preempted counts this Step's calls.
            bool cpuClock = result.CyclesPerMs > 0;
            int preempted = 0;
            for (int i = 0; i < s.Members.Length; i++)
            {
                if (standing[i]) continue;
                var soldier = s.Members[i];
                object navigator = s.Navigators[i];
                long b0 = 0, b1 = 0;
                ulong c0 = 0, c1 = 0;
                // #1305 F1: the live Update's scopes round the statements Step invokes, SoldierUpdate outermost.
                using (Scoped(soldierUpdateScope))
                {
                    long u0 = Stopwatch.GetTimestamp();
                    using (Scoped(diagnosticsScope)) measure.Invoke(soldier, null);
                    using (Scoped(animationScope)) animation.Invoke(soldier, null);
                    using (Scoped(presentationScope)) presentation.Invoke(soldier, null);
                    using (Scoped(navigatorScope))
                    {
                        maintenance.Invoke(navigator, null);
                        if ((bool)ladder.Invoke(navigator, null) || (bool)jump.Invoke(navigator, null))
                            throw new Exception(Row + " squad perf: open ground offered member " + i + " a ladder or a jump");
                    }
                    ensureCombat.Invoke(soldier, null);
                    // Update returns on this line when the monster reaction takes the frame.
                    bool reacted = (bool)reaction.Invoke(soldier, null);
                    if (!reacted)
                    {
                        rotation.Invoke(navigator, new object[] { (bool)agentOwnsRotation.Invoke(soldier, null) });
                        // Production scopes only the combat controller's TickServer as Soldier.Combat.
                        using (Scoped(combatScope))
                            tick.Invoke(s.Combats[i], new object[] { (bool)disabled.Invoke(soldier, null) });
                        poseFlags.Invoke(soldier, new object[] { false });
                        facing.Invoke(soldier, null);
                    }
                    if (!reacted)
                        using (Scoped(brainScope))
                        {
                            // #1305 G7: the probes count the brain's share only.
                            int gc0 = GC.CollectionCount(0), ticks0 = OwnerCalls[OwnerDecide];
                            probeArmed = true;
                            if (cpuClock) c0 = Cycles();
                            b0 = Stopwatch.GetTimestamp();
                            frameEntry.Invoke(s.Brains[i], null);
                            b1 = Stopwatch.GetTimestamp();
                            if (cpuClock) c1 = Cycles();
                            probeArmed = false;
                            s.MemberGc[i] = GC.CollectionCount(0) - gc0;
                            s.MemberTicks[i] = OwnerCalls[OwnerDecide] - ticks0;
                        }
                    update += Ms(Stopwatch.GetTimestamp() - u0);
                }
                brain += Ms(b1 - b0);
                s.MemberBrainMs[i] = Ms(b1 - b0);
                if (cpuClock)
                {
                    double cpu = (c1 - c0) / result.CyclesPerMs, wall = s.MemberBrainMs[i];
                    s.MemberCpuMs[i] = cpu;
                    brainCpu += cpu;
                    if (wall - cpu > PreemptedGapMs && cpu < .5 * wall) preempted++;
                }

                int decided = (int)decisionCount.Invoke(s.Brains[i], null);
                s.Decided[i] = decided - s.Seen[i];
                s.Cause[i] = null;
                if (decided != s.Seen[i])
                {
                    object published = intentRow.Invoke(soldier, null);
                    var decision = new Decision
                    {
                        At = now - s.Began,
                        Count = decided - s.Seen[i],
                        Cause = lastCause.Invoke(s.Brains[i], null).ToString(),
                        Intent = AccessTools.Field(published.GetType(), "Intent").GetValue(published).ToString(),
                        Reason = (string)AccessTools.Field(published.GetType(), "Reason").GetValue(published) ?? "none"
                    };
                    result.Sequences[i].Add(decision);
                    s.Cause[i] = decision.Cause;
                    s.Seen[i] = decided;
                }
                s.Engaged[i] = (bool)combatIntent.Invoke(s.Combats[i], null);

                // The fight: a baton's swings (one per new swing Sequence), a rifle's seconds held on a
                // friendly lane and his committed repositions, and how close the member's root came to
                // either dog's.
                if (s.Layout.Loadout[i] == 1)
                {
                    object snapshot = batonValue.GetValue(batonVariable.GetValue(soldier));
                    uint sequence = (uint)batonSequence.GetValue(snapshot);
                    if (batonPhase.GetValue(snapshot).Equals(swingPhase) && sequence != s.LastSwingSequence[i])
                    { result.Swings[i]++; s.LastSwingSequence[i] = sequence; }
                }
                else
                {
                    if (fireReadiness.Invoke(s.Combats[i], null).Equals(friendlyLane)) result.LaneHeld[i] += Time.deltaTime;
                    float commit = (float)commitDeadline.GetValue(s.Combats[i]);
                    if (commit > 0f && commit != s.LastCommit[i]) result.Repositions[i]++;
                    s.LastCommit[i] = commit;
                }
                foreach (var dog in s.Dogs)
                {
                    Vector3 gap = dog.transform.position - soldier.transform.position; gap.y = 0f;
                    result.Closest[i] = Mathf.Min(result.Closest[i], gap.magnitude);
                }
            }
            // #1305 G7: the Step's owner split into the row, and whether its brain saw a collection.
            FoldOwners(result);
            for (int i = 0; i < s.Members.Length; i++)
                if (s.MemberGc[i] > 0) { result.BrainGcFrames++; break; }
            if (brain > s.BrainMax)
            {
                s.BrainMax = brain; result.BrainMaxFrame = result.Frames; result.BrainMaxAt = now - s.Began;
                result.BrainMaxOwners = Owners(s, brain, brainCpu, GC.CollectionCount(0) - stepGc);
            }
            if (cpuClock)
            {
                result.PreemptedCalls += preempted;
                if (preempted > 0) result.PreemptedFrames++;
                if (brainCpu > s.BrainCpuMax)
                {
                    s.BrainCpuMax = brainCpu; result.BrainCpuMaxFrame = result.Frames; result.BrainCpuMaxAt = now - s.Began;
                    result.BrainCpuMaxWallMs = brain; result.BrainCpuMaxPreempted = preempted;
                    result.BrainCpuMaxOwners = Owners(s, brain, brainCpu, GC.CollectionCount(0) - stepGc);
                }
                result.BrainCpuMs.Add(brainCpu);
            }
            result.UpdateMs.Add(update);
            result.BrainMs.Add(brain);
            result.Frames++;
            return pass;
        }

        void Teardown(Squad s)
        {
            foreach (var line in Lines) trace.AppendLine(line);
            Lines.Clear();
            foreach (var dog in s.Dogs) if (dog != null) { pursuits.Remove(dog); leased.Remove(dog); }
            manager.SpawnedEnemies.Clear();
            fixtureWorld = null;
            foreach (var navigator in s.Navigators) if (navigator != null) Call(navigator, "Dispose");
            foreach (var go in s.Owned) if (go != null) Object.DestroyImmediate(go);
            Physics.SyncTransforms();
        }

        // ---- one rate: `seconds` simulated seconds of a scene whose dogs hunt ----------------------
        // `cost` feeds the production hitch ledger for the row and prints its [UAT][Cost] line.
        async Task<RateResult> RunRate(Layout layout, int fps, float seconds, bool cost)
        {
            var s = await Build(layout, fps, true);
            try
            {
                trace.AppendLine("[Info   :MoonContracts] Priming round contract current=squad-" + (layout == SquadLayout ? "perf" : layout.Name) + "-" + fps + "fps seconds=" + F(seconds) + " members=" + s.Members.Length);
                if (cost && inventory.Count == 0)
                    for (int i = 0; i < s.Members.Length; i++)
                    {
                        string line = Inventory(i, s.Members[i], layout.Loadout[i]);
                        inventory.Add(line);
                        Debug.Log(line);
                    }
                // #1305 G7: the judged clock's cycles per ms, calibrated on this thread right before the timed loop.
                if (cost && cycleClockError == null)
                {
                    s.Result.CyclesPerMs = CalibrateCyclesPerMs();
                    if (s.Result.CyclesPerMs <= 0) cycleClockError = "QueryThreadCycleTime did not advance over " + CalibrationWindows + " busy windows";
                }
                if (cost)
                {
                    resetLedger.Invoke(ledger, null);
                    activeField.SetValue(null, true);
                    costing = true;
                }
                // #1305 G7: the row's gen-0 collections, render and frame boundaries included.
                int rowGc = GC.CollectionCount(0);
                while (Time.time - s.Began < seconds)
                {
                    await NextFrame();
                    Step(s);
                }
                s.Result.GcRow = GC.CollectionCount(0) - rowGc;
                if (cost)
                {
                    foreach (var member in s.Members)
                        if (member != null && !member.isEnemyDead) addToCensus.Invoke(member, new[] { ledger });
                    var costLine = (string)flushCost.Invoke(ledger, new object[] { false, false });
                    EndCosting();
                    Check(!string.IsNullOrEmpty(costLine), Row + " squad perf: production BlacksiteHitchLedger.FlushCost returned no [UAT][Cost] line at " + fps + " fps");
                    s.Result.Cost = "SQUAD_PERF_COST fps=" + fps + " [UAT][Cost] " + costLine;
                    Debug.Log(s.Result.Cost);
                }
                var result = s.Result;
                result.Seconds = Time.time - s.Began;
                for (int i = 0; i < s.Members.Length; i++)
                    result.Shots[i] = Shots.TryGetValue(s.Members[i], out int released) ? released : 0;
                for (int i = 0; i < s.Members.Length; i++)
                    Check(layout.Standing[i] || result.Sequences[i].Count > 0,
                        Row + " squad perf: fixture - " + layout.Name + " member " + i + " (" + Equipment(layout.Loadout[i]) + ") made no decision in "
                        + F(result.Seconds) + " s at " + fps + " fps; the contacts never reached the squad table");
                return result;
            }
            finally
            {
                if (cost) EndCosting();
                Teardown(s);
            }
        }

        // ---- SQUAD_COMBAT_END and SQUAD_ENGAGEABLE_WORLD: one squad whose dogs do not hunt --------
        async Task RunEventRows(List<string> failures, List<string> evidenceLines)
        {
            var s = await Build(SquadLayout, EventRowsFps, false);
            try
            {
                trace.AppendLine("[Info   :MoonContracts] Priming round contract current=squad-events-" + EventRowsFps + "fps members=" + s.Members.Length);
                float frameSeconds = 1f / EventRowsFps;
                string IntentOf(EnemyAI soldier)
                {
                    object published = intentRow.Invoke(soldier, null);
                    return AccessTools.Field(published.GetType(), "Intent").GetValue(published).ToString();
                }
                string Recent(int i) => string.Join(" ", s.Result.Sequences[i].Skip(Math.Max(0, s.Result.Sequences[i].Count - 4))
                    .Select(d => d.Token + "@" + F(d.At)));
                bool Acquires(EnemyAI soldier) => (bool)findTarget.Invoke(soldier, new object[] { null, null });

                // SQUAD_COMBAT_END. Neither dog is engageable, so a baton that commits Combat on one
                // holds an engagement only while its own draw runs (BatonCommitted): the draw ending with
                // nothing to hit is the controller dropping the engagement, with no table change.
                // Per baton: 0 waits for an engagement held under a committed Combat, 1 holds it, 2 saw
                // it dropped on the last frame, 3 is answered.
                var batons = Enumerable.Range(0, Loadout.Length).Where(i => Loadout[i] == 1).ToArray();
                var stage = new int[Loadout.Length];
                var droppedAt = new float[Loadout.Length];
                while (batons.Any(i => stage[i] < 3) && Time.time - s.Began < CombatEndWindowSeconds)
                {
                    await NextFrame();
                    Step(s);
                    foreach (int i in batons)
                    {
                        bool combat = IntentOf(s.Members[i]) == "Combat";
                        if (stage[i] == 0)
                        {
                            if (combat && s.Engaged[i]) stage[i] = 1;
                        }
                        else if (stage[i] == 1)
                        {
                            // A decision on this frame changed the engagement itself; wait for the next hold.
                            if (!combat || (!s.Engaged[i] && s.Decided[i] > 0)) stage[i] = 0;
                            else if (!s.Engaged[i]) { stage[i] = 2; droppedAt[i] = Time.time - s.Began; }
                        }
                        else if (stage[i] == 2)
                        {
                            evidenceLines.Add("SQUAD_COMBAT_END member=" + i + " droppedAt=" + F(droppedAt[i]) + " nextFrameDecisions=" + s.Decided[i]
                                + " cause=" + (s.Cause[i] ?? "none") + " intent=" + IntentOf(s.Members[i]));
                            if (s.Decided[i] != 1 || s.Cause[i] != "Outcome")
                                failures.Add(Row + " SQUAD_COMBAT_END: baton member " + i + "'s controller dropped its engagement at t=" + F(droppedAt[i])
                                    + " s (HasCombatIntent true -> false under a committed Combat, no table change); the next frame must make exactly one "
                                    + "decision caused by Outcome, it made " + s.Decided[i] + " (cause=" + (s.Cause[i] ?? "none") + "). Decisions: " + Recent(i));
                            stage[i] = 3;
                        }
                    }
                }
                foreach (int i in batons)
                    if (stage[i] < 3)
                        failures.Add(Row + " SQUAD_COMBAT_END: fixture - baton member " + i + " must commit Combat on a dog it cannot engage, hold an "
                            + "engagement (its draw) and drop it within " + F(CombatEndWindowSeconds) + " s; it reached stage " + stage[i]
                            + " (intent=" + IntentOf(s.Members[i]) + ", engaged=" + s.Engaged[i] + "). Decisions: " + Recent(i));

                // SQUAD_ENGAGEABLE_WORLD. The riflemen go quiet, each holding his fallback with both dogs in
                // view and neither one a target, then dog 0 takes a pursuit lease on a squadmate: the dog
                // becomes his target with no table change, and the next perception pass is his event. The
                // batons may still be busy at the dogs; only the riflemen's decisions are read.
                var rifles = Enumerable.Range(0, Loadout.Length).Where(i => Loadout[i] == 0).ToArray();
                int quiet = 0;
                float quietFrom = Time.time;
                while (quiet < QuietFrames)
                {
                    Check(Time.time - quietFrom < QuietCeilingSeconds, Row + " SQUAD_ENGAGEABLE_WORLD: fixture - the riflemen must go " + QuietFrames
                        + " frames without a decision within " + F(QuietCeilingSeconds) + " s; " + string.Join("; ",
                            rifles.Select(i => "member " + i + ": " + Recent(i))));
                    await NextFrame();
                    Step(s);
                    quiet = rifles.Any(i => s.Decided[i] > 0) ? 0 : quiet + 1;
                }
                var heldBefore = new string[Loadout.Length];
                foreach (int i in rifles)
                {
                    heldBefore[i] = IntentOf(s.Members[i]);
                    Check(heldBefore[i] != "Combat" && !Acquires(s.Members[i]),
                        Row + " SQUAD_ENGAGEABLE_WORLD: fixture - rifleman " + i + " must hold a non-Combat decision with no combat target before the lease; "
                        + "intent=" + heldBefore[i] + ", target=" + Acquires(s.Members[i]));
                }
                // The lease begins right after a pass, so the next pass is one VisualTickSeconds away.
                bool passed;
                do { await NextFrame(); passed = Step(s); } while (!passed);
                Lease(s.Dogs[0], s.Members[ContactHunts[0]]);
                float leaseAt = Time.time;
                foreach (int i in rifles)
                    Check(Acquires(s.Members[i]), Row + " SQUAD_ENGAGEABLE_WORLD: fixture - the lease on member " + ContactHunts[0]
                        + " makes " + s.Dogs[0].name + " rifleman " + i + "'s combat target (TryFindCombatTarget)");
                var answeredAfter = new float[Loadout.Length];
                var answeredCause = new string[Loadout.Length];
                while (rifles.Any(i => answeredCause[i] == null) && Time.time - leaseAt < EngageableWindowSeconds)
                {
                    await NextFrame();
                    Step(s);
                    foreach (int i in rifles)
                        if (answeredCause[i] == null && s.Decided[i] > 0)
                        { answeredCause[i] = s.Cause[i]; answeredAfter[i] = Time.time - leaseAt; }
                }
                float bound = visualTick + frameSeconds + 1e-3f;
                foreach (int i in rifles)
                {
                    evidenceLines.Add("SQUAD_ENGAGEABLE_WORLD member=" + i + " before=" + heldBefore[i] + " decidedAfter="
                        + (answeredCause[i] == null ? "none" : F(answeredAfter[i])) + " cause=" + (answeredCause[i] ?? "none") + " intent=" + IntentOf(s.Members[i]));
                    if (answeredCause[i] != "World" || answeredAfter[i] > bound)
                        failures.Add(Row + " SQUAD_ENGAGEABLE_WORLD: rifleman " + i + " held " + heldBefore[i] + " with " + s.Dogs[0].name
                            + " in view and no target; the dog became his target through a pursuit lease on member " + ContactHunts[0]
                            + " (no table change), so he must decide with cause World within one perception pass (" + F(bound) + " s); "
                            + (answeredCause[i] == null ? "he made no decision in " + F(EngageableWindowSeconds) + " s"
                                : "his first decision came " + F(answeredAfter[i]) + " s after the lease with cause " + answeredCause[i])
                            + ". Decisions: " + Recent(i));
                }
            }
            finally { Teardown(s); }
        }

        // ---- UAT_MUTED_BUILDS / UAT_MUTED_CENSUS: one interval of a fresh hunting squad ------------
        // #1433 S2: UatWarmupSeconds stepped as every other row, then UatIntervalSeconds with every detail
        // window open and the mute answered `muted`; the sink's lines from the interval's first Step and
        // the tracer's CountUatLine calls over the same Steps.
        async Task<UatInterval> RunUatInterval(Layout layout, bool muted)
        {
            resetDiagnostics.Invoke(null, null);
            var s = await Build(layout, UatFps, true);
            try
            {
                trace.AppendLine("[Info   :MoonContracts] Priming round contract current=squad-" + layout.Name + "-" + UatFps + "fps muted="
                    + (muted ? "on" : "off") + " seconds=" + F(UatIntervalSeconds) + " members=" + s.Members.Length);
                while (Time.time - s.Began < UatWarmupSeconds)
                {
                    await NextFrame();
                    Step(s);
                }
                int first = Lines.Count;
                float countFrom = Time.time;
                uatCounted = 0; uatMuted = muted; uatSection = true;
                try
                {
                    while (Time.time - countFrom < UatIntervalSeconds)
                    {
                        await NextFrame();
                        Step(s);
                    }
                }
                finally { uatSection = false; uatMuted = false; }
                var interval = new UatInterval { Muted = muted, Seconds = Time.time - countFrom, Counted = uatCounted,
                    Members = layout.Standing.Count(standing => !standing) };
                for (int k = first; k < Lines.Count; k++) interval.Add(Lines[k]);
                return interval;
            }
            finally { Teardown(s); }
        }
    }

    private static string Equipment(byte loadout) => loadout == 1 ? "baton" : "rifle";
    private static string Engagement(RateResult r, int member)
        => "shots=" + r.Shots[member] + " swings=" + r.Swings[member] + " closest=" + F(r.Closest[member]) + " m";
    private static string Lane(RateResult r, int member)
        => "rounds=" + r.Shots[member] + " friendlyLaneSeconds=" + F(r.LaneHeld[member]) + " repositions=" + r.Repositions[member];
    private static string LastDecisions(RateResult r, int member)
        => "decisions=" + r.Sequences[member].Count + " last=" + string.Join(" ", r.Sequences[member]
            .Skip(Math.Max(0, r.Sequences[member].Count - 6)).Select(d => d.Token + "@" + F(d.At)));

    // #1305 F1: what one member carries that costs a frame, read from its whole hierarchy.
    private static string Inventory(int member, EnemyAI soldier, byte loadout)
    {
        var root = soldier.gameObject;
        var animator = Get(soldier, "_animator") as Animator;
        bool animated = animator != null;
        var layers = new List<string>();
        if (animated) for (int l = 0; l < animator.layerCount; l++) layers.Add(animator.GetLayerName(l));
        var rigidbodies = root.GetComponentsInChildren<Rigidbody>(true);
        return "SQUAD_PERF_INVENTORY member=" + member + " loadout=" + Equipment(loadout)
            + " animator=" + (animated ? animator.layerCount.ToString(Inv) : "none")
            + " layers=[" + string.Join("|", layers) + "]"
            + " cullingMode=" + (animated ? animator.cullingMode.ToString() : "none")
            + " updateMode=" + (animated ? animator.updateMode.ToString() : "none")
            + " lights=[" + string.Join("|", root.GetComponentsInChildren<Light>(true).Select(l => l.name + ":" + l.type + ":" + l.shadows
                + ":" + l.range.ToString("0.00", Inv) + ":" + l.enabled)) + "]"
            + " audio=[" + string.Join("|", root.GetComponentsInChildren<AudioSource>(true).Select(a => a.name + ":"
                + a.spatialBlend.ToString("0.00", Inv) + ":" + a.maxDistance.ToString("0.0", Inv))) + "]"
            + " colliders=[" + string.Join("|", root.GetComponentsInChildren<Collider>(true).Select(c => c.GetType().Name + ":" + c.isTrigger
                + ":" + c.gameObject.layer)) + "]"
            + " rigidbodies=" + rigidbodies.Length + " kinematic=" + rigidbodies.Count(r => r.isKinematic)
            + " navAgents=" + root.GetComponentsInChildren<NavMeshAgent>(true).Length
            + " lodGroups=" + root.GetComponentsInChildren<LODGroup>(true).Length
            + " skinned=[" + string.Join("|", root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name + ":"
                + (r.bones?.Length ?? 0) + ":" + r.updateWhenOffscreen)) + "]"
            // The fixture project's manifest leaves out the particle module, so this counts by type name.
            + " particleSystems=" + root.GetComponentsInChildren<Component>(true).Count(c => c != null && c.GetType().Name == "ParticleSystem");
    }

    private static string Summary(RateResult r)
        => "SQUAD_PERF_RATE fps=" + r.Fps + " frames=" + r.Frames + " seconds=" + F(r.Seconds)
            + " decisions=" + r.Sequences.Sum(s => s.Count)
            + " updateMeanMs=" + F(r.UpdateMs.Average()) + " updateP95Ms=" + F(Percentile(r.UpdateMs, .95)) + " updateMaxMs=" + F(r.UpdateMs.Max())
            + " brainMeanMs=" + F(r.BrainMs.Average()) + " brainP95Ms=" + F(Percentile(r.BrainMs, .95)) + " brainMaxMs=" + F(r.BrainMs.Max())
            + " brainMaxFrame=" + r.BrainMaxFrame + " brainMaxAt=" + F(r.BrainMaxAt)
            + (r.BrainCpuMs.Count > 0
                ? " brainCpuMeanMs=" + F(r.BrainCpuMs.Average()) + " brainCpuP95Ms=" + F(Percentile(r.BrainCpuMs, .95)) + " brainCpuMaxMs=" + F(r.BrainCpuMs.Max())
                    + " brainCpuMaxFrame=" + r.BrainCpuMaxFrame + " brainCpuMaxAt=" + F(r.BrainCpuMaxAt)
                : " brainCpu=unavailable")
            + " preemptedCalls=" + r.PreemptedCalls + " preemptedFrames=" + r.PreemptedFrames + " cyclesPerMs=" + r.CyclesPerMs.ToString("0", Inv)
            + " perceptionMeanMs=" + F(r.PerceptionMs.Average()) + " perceptionMaxMs=" + F(r.PerceptionMs.Max())
            + " gcRow=" + r.GcRow + " brainGcFrames=" + r.BrainGcFrames
            + " brainMaxOwners=" + (r.BrainMaxOwners ?? "none");
    // #1305 G7: the CPU-worst (judged) or the wall-worst brain frame's owner split, one line each per rate.
    private static string OwnersLine(RateResult r, bool cpu)
        => cpu
            ? "SQUAD_PERF_OWNERS fps=" + r.Fps + " judged=cpu brainCpuMaxMs=" + (r.BrainCpuMs.Count > 0 ? F(r.BrainCpuMs.Max()) : "unavailable")
                + " frame=" + r.BrainCpuMaxFrame + " " + (r.BrainCpuMaxOwners ?? "none")
            : "SQUAD_PERF_OWNERS fps=" + r.Fps + " judged=wall brainMaxMs=" + F(r.BrainMs.Max()) + " frame=" + r.BrainMaxFrame + " " + (r.BrainMaxOwners ?? "none");
    // #1305 G7: each probed owner's ms / calls over every armed call of the row, one line per rate.
    private static string OwnerTotalsLine(RateResult r)
    {
        var text = new StringBuilder("SQUAD_PERF_OWNER_TOTALS fps=").Append(r.Fps).Append(" frames=").Append(r.Frames)
            .Append(" gcRow=").Append(r.GcRow).Append(" brainGcFrames=").Append(r.BrainGcFrames);
        for (int o = 0; o < OwnerNames.Length; o++)
            if (OwnerProbed[o]) text.Append(' ').Append(OwnerNames[o]).Append('=').Append(F(Ms(r.OwnerTicks[o]))).Append('/').Append(r.OwnerCalls[o]);
        return text.ToString();
    }
}
