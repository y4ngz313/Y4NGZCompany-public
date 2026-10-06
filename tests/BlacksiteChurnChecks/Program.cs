// #1219 B: pins blacksite-churn.py to round 3 of the 2026-09-26 playtest (the Infiltrate/Escort
// crossing loop slice B removes). #1233 S2: pins the entrance gate's refused line and drives the
// mission-world rules (BlacksiteMissionWorld: the squad's world is the objective's world) headlessly,
// then replays the round-1 crossing sequence of the 2026-09-27 playtest through them. #1233 S3:
// replays the round-3 closer-member demotion through the squad focus rule.
// The regexes are read out of the script at run time, so the checks follow the script and a regex
// edit that stops matching the fixture fails here. Python is not needed to run this suite.
// Each section is a local function; a later wave appends its own after the last call below.
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

void Check(bool value, string label) { if (!value) throw new Exception(label); }

string root = FindRepoRoot();
var script = ChurnScript.Load(Path.Combine(root, ChurnScript.RelativePath));
string fixturePath = Path.Combine(root, "tests/BlacksiteChurnChecks/fixtures/round3-89750-128470.txt");
var fixture = ChurnPort.Load(fixturePath);

ParserEquivalence();
EntranceRefusedLine();
RoundOneReplay();
MissionWorld();
EscortFocusReplay();

// ---------------------------------------------------------------------------
// a. Parser equivalence: the C# port of tally() and --monitor over the fixture prints what
//    `python blacksite-churn.py <fixture>` and `... --monitor` printed when the fixture was cut,
//    and every raw line of the kinds the tally counts is matched by the script's regex.
// ---------------------------------------------------------------------------
void ParserEquivalence()
{
    Check(fixture.Count == 2311, $"the fixture has 2311 lines (a header and 2310 [UAT] lines), found {fixture.Count}");
    Check(fixture[0].StartsWith("# Source: ", StringComparison.Ordinal), "the fixture opens with its # source comment");

    // Raw counts use plain string tests, independent of the script's regexes.
    var uat = fixture.Skip(1).Where(l => l.Contains("[UAT][", StringComparison.Ordinal)).ToList();
    Check(uat.Count == 2310, $"2310 [UAT] lines, found {uat.Count}");
    Check(uat.All(l => script.Ts.IsMatch(l)), "TS matches the clock on every [UAT] line");

    // An issue line is `[Job] t=<t> member=<n>, kind=...`; `[Job] t=<t> object=..., event=retarget,
    // kind=retarget` is a job event, not an issue, and tally() does not count it.
    var jobIssues = fixture.Where(l => AfterClock(l, "[Job] t=") is { } rest && rest.StartsWith("member=", StringComparison.Ordinal) && rest.Contains("kind=", StringComparison.Ordinal)).ToList();
    int jobParsed = jobIssues.Count(l => script.Job.IsMatch(l));
    Check(jobIssues.Count == 230 && jobParsed == jobIssues.Count, $"JOB matches every [Job] issue line: {jobParsed} of {jobIssues.Count} (230 expected)");
    Check(fixture.Count(l => script.Job.IsMatch(l)) == 230, "JOB matches nothing but the 230 issue lines");

    var cleared = fixture.Where(l => AfterClock(l, "[Entrance] t=") is { } rest && rest.StartsWith("event=cleared,", StringComparison.Ordinal)).ToList();
    int clearedParsed = cleared.Count(l => script.Entrance.Match(l) is { Success: true } m && m.Groups[2].Value == "cleared");
    Check(cleared.Count == 159 && clearedParsed == cleared.Count, $"ENTRANCE matches every event=cleared line: {clearedParsed} of {cleared.Count} (159 expected)");

    var captures = fixture.Where(l => l.Contains("[Capture] t=", StringComparison.Ordinal)).ToList();
    int captureParsed = captures.Count(l => script.Capture.IsMatch(l));
    Check(captures.Count == 285 && captureParsed == captures.Count, $"CAPTURE matches every [Capture] line: {captureParsed} of {captures.Count} (285 expected)");

    var monitorRaw = fixture.Where(l => l.Contains(script.MonitorPrefix + " t=", StringComparison.Ordinal)).ToList();
    Check(monitorRaw.Count == 5 && monitorRaw.All(l => ChurnPort.MonitorSample(script, l, 0) != null),
        $"the monitor rule reads every [Monitor] line: {monitorRaw.Count(l => ChurnPort.MonitorSample(script, l, 0) != null)} of {monitorRaw.Count} (5 expected)");
    Check(!fixture.Any(l => script.Squad.IsMatch(l) || script.Smart.IsMatch(l)),
        "the round-3 fixture has no [Squad] registration or [SmartPath] line");

    var tally = ChurnPort.RunTally(script, fixture, 0, fixture.Count);
    (int Member, int Issues, (string Kind, int N)[] Kinds, int Crossings, int PlannerSamples)[] members =
    {
        (0, 54, new[] { ("Objective", 6), ("Infiltrate", 19), ("Escort", 27), ("Sweep", 2) }, 39, 109),
        (1, 57, new[] { ("Escort", 26), ("Infiltrate", 19), ("Objective", 11), ("Sweep", 1) }, 38, 107),
        (2, 49, new[] { ("Escort", 25), ("Infiltrate", 17), ("Sweep", 3), ("Objective", 4) }, 34, 108),
        (3, 58, new[] { ("Escort", 31), ("Infiltrate", 21), ("Sweep", 2), ("Objective", 4) }, 44, 112),
        (4, 7, new[] { ("Guard", 7) }, 2, 41),
        (5, 5, new[] { ("Guard", 5) }, 2, 18),
    };
    Check(tally.Jobs.Keys.SequenceEqual(members.Select(m => m.Member)), "Job issues for members 0-5 exactly");
    foreach (var (member, issues, kinds, crossings, plannerSamples) in members)
    {
        var jobs = tally.Jobs[member];
        Check(jobs.Count == issues, $"member {member}: {issues} Job issues, found {jobs.Count}");
        foreach (var (kind, n) in kinds)
            Check(jobs.Count(j => j.Kind == kind) == n, $"member {member}: {n} {kind} issues, found {jobs.Count(j => j.Kind == kind)}");
        Check(jobs.Select(j => j.Kind).Distinct().Count() == kinds.Length, $"member {member}: no Job kind beyond {string.Join("/", kinds.Select(k => k.Kind))}");
        Check(tally.Crossings[member] == crossings, $"member {member}: {crossings} entrance crossings, found {tally.Crossings[member]}");
        Check(tally.Planner[member].Count == plannerSamples, $"member {member}: {plannerSamples} [Planner] samples parsed, found {tally.Planner[member].Count}");
    }
    Check(tally.Crossings.Total == 159, $"159 entrance crossings in total, found {tally.Crossings.Total}");
    Check(tally.Refused.Count == 0 && tally.Smart.Count == 0, "no entrance refusal or SmartPath counts on the fixture");

    // The tally text, verbatim as the script printed it for the fixture (the kind/reason dicts are
    // in first-seen order, like Python's).
    string[] expectedTally =
    {
        "lines 1-2311 (2311 lines)",
        "",
        "Job issues per member (kind / reason):",
        "  member 0: 54 issues {'Objective': 6, 'Infiltrate': 19, 'Escort': 27, 'Sweep': 2} reasons={'next goal': 3, 'roomAdvance': 2, 'duty': 40, 'follow': 9}; planner seq 36->153 (0.28/s over 412s)",
        "  member 1: 57 issues {'Escort': 26, 'Infiltrate': 19, 'Objective': 11, 'Sweep': 1} reasons={'follow': 6, 'roomAdvance': 9, 'duty': 39, 'next goal': 3}; planner seq 5->173 (0.40/s over 420s)",
        "  member 2: 49 issues {'Escort': 25, 'Infiltrate': 17, 'Sweep': 3, 'Objective': 4} reasons={'follow': 7, 'roomAdvance': 6, 'duty': 35, 'next goal': 1}; planner seq 6->129 (0.29/s over 418s)",
        "  member 3: 58 issues {'Escort': 31, 'Infiltrate': 21, 'Sweep': 2, 'Objective': 4} reasons={'follow': 9, 'roomAdvance': 3, 'duty': 46}; planner seq 6->128 (0.29/s over 420s)",
        "  member 4: 7 issues {'Guard': 7} reasons={'next goal': 5, 'duty': 2}; planner seq 4->13 (0.02/s over 384s)",
        "  member 5: 5 issues {'Guard': 5} reasons={'next goal': 3, 'duty': 2}; planner seq 8->13 (0.09/s over 56s)",
        "",
        "Entrance crossings (event=cleared): {0: 39, 1: 38, 2: 34, 3: 44, 5: 2, 4: 2} total 159",
    };
    CheckLines(tally.Output, expectedTally, "tally");

    var (rows, monitorOutput) = ChurnPort.MonitorSummary(script, fixture, 0, fixture.Count);
    Check(rows.Count == 5, $"5 monitor verdicts, found {rows.Count}");
    Check(rows.Count(r => r.Event == "warp") == 2 && rows.Count(r => r.Event == "stalled") == 1 && rows.Count(r => r.Event == "squadStalled") == 2,
        "monitor verdicts: warp 2, stalled 1, squadStalled 2");
    Check(rows.Count(r => r.Member == 1) == 2 && rows.Count(r => r.Member == 5) == 1 && rows.Count(r => r.Member == null) == 2,
        "monitor verdicts by member: 1 twice, 5 once, the squad twice");
    string[] expectedMonitor =
    {
        "5 monitor lines; by event {'squadStalled': 2, 'warp': 2, 'stalled': 1}; by member {'squad': 2, 1: 2, 5: 1}",
        "member=1:",
        "  line=2165 t=2278.71 warp from=(-113.14, 3.04, -17.65), to=none, path=None, goal=(313.68, 267.19, -72.93), remaining=-1.00",
        "  line=2221 t=2286.90 stalled goal=(313.68, 267.19, -72.93), path=None",
        "member=5:",
        "  line=1939 t=2233.55 warp from=(1.47, -219.60, 67.77), to=(-1.49, -219.60, 67.31), path=Complete, goal=(-16.36, -219.46, 65.89), remaining=17.71",
        "member=squad:",
        "  line=379 t=1942.82 squadStalled goal=(-99.18, 3.18, -19.41), path=Complete, answer=reachable",
        "  line=1431 t=2125.07 squadStalled goal=(-99.18, 3.18, -19.41), path=Complete, answer=reachable",
    };
    CheckLines(monitorOutput, expectedMonitor, "--monitor");

    Console.WriteLine($"PASS #1219 B parser equivalence: round 3 fixture, {jobIssues.Count} Job issues (m0 {members[0].Issues}, m1 {members[1].Issues}, m2 {members[2].Issues}, m3 {members[3].Issues}, m4 {members[4].Issues}, m5 {members[5].Issues}), "
        + $"{tally.Crossings.Total} entrance crossings, {rows.Count} monitor verdicts; every [Job] issue, event=cleared, [Capture] and [Monitor] line parsed; tally and --monitor text match the script.");
}

// ---------------------------------------------------------------------------
// b. The entrance gate's refused line (#1233 S2): BlacksiteMissionWorld.RefusedLine is the
//    contract's fixed format, the script's ENTRANCE regex reads it as event=refused for its member,
//    and the tally counts it as a refusal, never as a crossing.
// ---------------------------------------------------------------------------
void EntranceRefusedLine()
{
    const string Prefix = "[Info   :Contracted] [MoonContracts.Blacksite][UAT][Entrance] ";
    string body = BlacksiteMissionWorld.RefusedLine(2, true, true);
    Check(body == "event=refused, member=2, world=outside, missionWorld=inside, reason=notMissionWorld",
        "the refused line is exactly the contract's format: " + body);
    string refused = Prefix + "t=174.12 " + body;
    var m = script.Entrance.Match(refused);
    Check(m.Success && m.Groups[1].Value == "174.12" && m.Groups[2].Value == "refused" && m.Groups[3].Value == "2",
        "ENTRANCE reads the refused line as t=174.12, event=refused, member=2");
    var synthetic = new[]
    {
        Prefix + "t=172.85 event=cleared, member=0, spread=4.37, columnSize=1, direction=out.",
        refused,
        Prefix + "t=175.12 " + body,
        Prefix + "t=176.10 " + BlacksiteMissionWorld.RefusedLine(3, false, false),
    };
    var tally = ChurnPort.RunTally(script, synthetic, 0, synthetic.Length);
    CheckLines(tally.Output, new[]
    {
        "lines 1-4 (4 lines)",
        "",
        "Job issues per member (kind / reason):",
        "",
        "Entrance crossings (event=cleared): {0: 1} total 1",
        "",
        "Entrance refusals (event=refused): {2: 2, 3: 1} total 3",
    }, "refusal tally");
    Console.WriteLine("PASS #1233 S2 refused line: " + body + " parses as event=refused; the tally counts 1 crossing and 3 refusals (member 2 twice, member 3 once), never a refusal as a crossing.");
}

// A record as the mission-world rules read it: its kind and phase, its published world, and
// whether a live carrier holds it and where that carrier stands.
static (BlacksiteObjectiveKind Kind, BlacksiteObjectivePhase Phase, bool Outside, bool LiveCarrier, bool CarrierOutside) Rec(
    BlacksiteObjectiveKind kind, BlacksiteObjectivePhase phase, bool outside, bool liveCarrier = false, bool carrierOutside = false)
    => (kind, phase, outside, liveCarrier, carrierOutside);

// What RequiresInterior answers a mission member (no record of its own, no duty world): the
// primary focus record picked in TryFocusRecord's order, its world, then the member's.
static bool MemberInterior(bool usesBaton,
    params (BlacksiteObjectiveKind Kind, BlacksiteObjectivePhase Phase, bool Outside, bool LiveCarrier, bool CarrierOutside)[] records)
{
    int rank = 0, focus = -1;
    for (int i = 0; i < records.Length; i++)
        if (BlacksiteMissionWorld.TakesFocus(records[i].Kind, records[i].Phase, ref rank)) focus = i;
    bool hasFocus = focus >= 0;
    var r = hasFocus ? records[focus] : default;
    return BlacksiteMissionWorld.Interior(hasFocus,
        hasFocus && BlacksiteMissionWorld.ObjectiveOutside(r.Phase, r.LiveCarrier, r.CarrierOutside, r.Outside), usesBaton);
}

// The entrance gate for a mission member standing in memberOutside, asking for the other world.
static bool Admits(bool memberOutside, bool intendsInterior)
    => BlacksiteMissionWorld.AdmitsCrossing(!memberOutside, intendsInterior, false);

// ---------------------------------------------------------------------------
// c. The round-1 replay (#1233 S2, rule 8): the 2026-09-27 playtest, Adamance, Payload
//    (874-playtest-0923/playtest-2026-09-27-1954/rounds/round1-adamance-payload.log). Every
//    [UAT][Entrance] event=cleared line is a crossing request; the objective's custody comes from
//    the manifest's own lines. The deleted commitment opened eleven epochs on anchor events, each
//    renewing every member's crossing. Here the gate is fed the same requests in order and admits a
//    doorway only toward the member's own world by RequiresInterior. Required: at most one admitted
//    crossing per member per objective-world change.
// ---------------------------------------------------------------------------
void RoundOneReplay()
{
    // The eleven [UAT][WorldCommit] event=commit lines (epochs 0-10) and the five
    // entranceOscillation expiries of the deleted rule, for the comparison printed below.
    int[] epochLines = { 1801, 2509, 4463, 4860, 6170, 7313, 7434, 8345, 10460, 10984, 15599 };
    int[] expiryLines = { 4861, 5128, 8726, 8921, 15600 };
    // Kind: 'R' reserved (the record at its own world), 'C' the pickup's closed Completed line (Carried),
    // 'D' dropped to Available at the cart's world, 'U' lost (Unavailable), 'X' the recall, 'E' a
    // crossing request whose far side is Outside. The record (object 328) was registered Available
    // inside (line 1367). Every carrier crossing released the cart first (`[Cargo] cart released,
    // reason=unsupported`: 4462, 6169, 7433, 10459, 15598) and the record stayed Carried by the
    // carrier until the drop, so by the live owner the objective was outside from each carrier's
    // transfer to its drop, and inside again at the cart's own world (every later reservation line
    // prints outside=False).
    var events = new (int Line, char Kind, int Member, bool Outside)[]
    {
        (1795, 'R', 0, false), (2515, 'E', 0, false), (3300, 'C', 0, false), (3994, 'E', 1, false),
        (4142, 'E', 2, false), (4317, 'E', 3, false), (4468, 'E', 0, true), (4490, 'D', 0, false),
        (4639, 'E', 1, true), (4725, 'R', 3, false), (4866, 'E', 0, false), (5133, 'E', 1, false),
        (6049, 'C', 3, false), (6175, 'E', 3, true), (6205, 'D', 3, false), (6500, 'R', 2, false),
        (6537, 'E', 2, true), (6800, 'E', 2, false), (7310, 'C', 2, false), (7439, 'E', 2, true),
        (7449, 'D', 2, false), (8005, 'R', 1, false), (8338, 'C', 1, false), (8731, 'E', 2, false),
        (8926, 'E', 3, false), (8943, 'D', 1, false), (10001, 'R', 1, false), (10366, 'C', 1, false),
        (10466, 'E', 1, true), (10482, 'D', 1, false), (10634, 'E', 0, true), (10854, 'E', 3, true),
        (10989, 'E', 0, false), (11143, 'E', 2, true), (11265, 'E', 3, false), (11421, 'E', 2, false),
        (11582, 'E', 1, false), (12646, 'R', 1, false), (15494, 'C', 1, false), (15605, 'E', 1, true),
        (15627, 'U', 1, false), (15632, 'X', -1, false), (15806, 'E', 0, true), (16132, 'E', 2, true),
        (16291, 'E', 3, true),
    };
    int requests = events.Count(e => e.Kind == 'E');

    // Runs the sequence through one gate. Members 0-3 deploy from the ship (outside). A request from
    // a member already on its far side changes no world and is not a crossing. An admitted crossing
    // moves the member; when it is the carrier's, it moves the objective too, and it belongs to the
    // objective-world change it opens.
    (int Admitted, int Refused, int Same, List<int> Changes, int MaxPerChange, int[] PerMember, bool AllOutside) Replay(
        Func<bool, bool, bool, bool> gate)
    {
        bool[] outside = { true, true, true, true };
        var phase = BlacksiteObjectivePhase.Available; int holder = -1; bool recordOutside = false, recall = false;
        bool MissionInterior()
        {
            if (recall) return false;
            int rank = 0;
            bool hasFocus = BlacksiteMissionWorld.TakesFocus(BlacksiteObjectiveKind.Payload, phase, ref rank);
            return BlacksiteMissionWorld.Interior(hasFocus, hasFocus && BlacksiteMissionWorld.ObjectiveOutside(
                phase, holder >= 0, holder >= 0 && outside[holder], recordOutside), true);
        }
        // RequiresInterior's duty branches, which S2 leaves as they are: the recall goes out, a
        // carrier takes its load to the ship, a holder goes to its record. Everyone else: the mission.
        bool IntendsInterior(int member)
            => !recall && (member == holder && phase == BlacksiteObjectivePhase.Carried ? false
                : member == holder && phase == BlacksiteObjectivePhase.Reserved ? !recordOutside
                : MissionInterior());
        int admitted = 0, refusedCount = 0, same = 0, change = 0;
        var changes = new List<int>();
        var perChange = new Dictionary<(int Change, int Member), int>();
        var perMember = new int[4];
        bool worldOutside = !MissionInterior();
        void Settle(int line)
        {
            bool now = !MissionInterior();
            if (now == worldOutside) return;
            worldOutside = now; change++; changes.Add(line);
        }
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case 'R': phase = BlacksiteObjectivePhase.Reserved; holder = e.Member; recordOutside = e.Outside; break;
                case 'C': phase = BlacksiteObjectivePhase.Carried; holder = e.Member; break;
                case 'D': phase = BlacksiteObjectivePhase.Available; holder = -1; recordOutside = e.Outside; break;
                case 'U': phase = BlacksiteObjectivePhase.Unavailable; holder = -1; break;
                case 'X': recall = true; break;
                case 'E':
                    if (outside[e.Member] == e.Outside) { same++; continue; }
                    if (!gate(e.Outside, IntendsInterior(e.Member), recall)) { refusedCount++; continue; }
                    outside[e.Member] = e.Outside; admitted++; perMember[e.Member]++;
                    Settle(e.Line);
                    perChange[(change, e.Member)] = perChange.TryGetValue((change, e.Member), out int n) ? n + 1 : 1;
                    continue;
            }
            Settle(e.Line);
        }
        return (admitted, refusedCount, same, changes, perChange.Values.Max(), perMember, outside.All(o => o));
    }

    // The logged crossings all happened, so replaying them through a gate that admits every doorway
    // reproduces the round - and it breaks the bound, which is what keeps this row from being vacuous.
    var logged = Replay((_, _, _) => true);
    Check(logged.Admitted == requests && logged.MaxPerChange > 1,
        $"the logged round crosses {logged.Admitted} of {requests} and {logged.MaxPerChange} times per member per change");
    var replay = Replay(BlacksiteMissionWorld.AdmitsCrossing);
    Check(replay.MaxPerChange <= 1,
        $"#1233 S2 round-1 replay: at most one admitted crossing per member per objective-world change, found {replay.MaxPerChange}");
    Check(replay.Admitted == 16 && replay.Refused == 5 && replay.Same == 5 && replay.Admitted + replay.Refused + replay.Same == requests,
        $"26 requests: 16 admitted, 5 refused, 5 already on the far side; found {replay.Admitted}/{replay.Refused}/{replay.Same}");
    Check(replay.Changes.SequenceEqual(new[] { 4468, 4490, 6175, 6205, 7439, 7449, 10466, 10482, 15605, 15627, 15632 }),
        "the objective's world changes only at the five carrier crossings, their drops, the loss and the recall: " + string.Join(", ", replay.Changes));
    Check(replay.PerMember.All(n => n == 4) && replay.AllOutside,
        "each raider crosses four times (in, out as carrier, in, out on the recall) and all four leave with the recall");
    Console.WriteLine($"PASS #1233 S2 round-1 replay (round1-adamance-payload.log): the deleted rule logged {requests} crossings over "
        + $"{epochLines.Length} epochs (commit lines {string.Join(", ", epochLines)}) and {expiryLines.Length} oscillation expiries "
        + $"(lines {string.Join(", ", expiryLines)}), up to {logged.MaxPerChange} per member per objective-world change; "
        + $"the objective-world gate admits {replay.Admitted}, refuses {replay.Refused}, and {replay.Same} are already on the far side; "
        + $"{replay.Changes.Count} objective-world changes (lines {string.Join(", ", replay.Changes)}); at most {replay.MaxPerChange} per member per change "
        + $"(m0 {replay.PerMember[0]}, m1 {replay.PerMember[1]}, m2 {replay.PerMember[2]}, m3 {replay.PerMember[3]}).");
}

// ---------------------------------------------------------------------------
// d. MissionWorld (#1233 S2, rule 1): the squad's world is the objective's world, driven through
//    the pure rules RequiresInterior and the entrance gate read (BlacksiteMissionWorld). One row per
//    rule; each fails when its rule breaks.
// ---------------------------------------------------------------------------
void MissionWorld()
{
    const BlacksiteObjectiveKind Payload = BlacksiteObjectiveKind.Payload, Witness = BlacksiteObjectiveKind.Witness,
        Loot = BlacksiteObjectiveKind.Loot;
    const BlacksiteObjectivePhase Available = BlacksiteObjectivePhase.Available, Reserved = BlacksiteObjectivePhase.Reserved,
        Carried = BlacksiteObjectivePhase.Carried, Loaded = BlacksiteObjectivePhase.Loaded;

    // (a) The carrier drops the object inside and walks back out (round 1: the pusher crossed, the
    //     cart stayed at the door). The record is Available at the cart's own world, so the mission
    //     world stays inside, for a baton raider and any other spawn alike: his re-entry is
    //     admitted, a helper's exit is refused.
    foreach (bool baton in new[] { true, false })
    {
        bool interior = MemberInterior(baton, Rec(Payload, Available, false));
        Check(interior, $"(a) a record dropped inside keeps the mission world inside (usesBaton={baton})");
        Check(Admits(true, interior), "(a) the former carrier, now outside, is admitted back in");
        Check(!Admits(false, interior), "(a) a helper inside is refused the exit");
    }

    // (b) Helpers cross only toward the objective world, whatever the record's live phase.
    foreach (var phase in new[] { Available, Reserved, Carried })
        foreach (bool objectiveOutside in new[] { false, true })
        {
            bool interior = MemberInterior(true, Rec(Payload, phase, objectiveOutside, phase == Carried, objectiveOutside));
            Check(interior == !objectiveOutside, $"(b) a {phase} objective {(objectiveOutside ? "outside" : "inside")} is the mission world");
            foreach (bool helperOutside in new[] { false, true })
                Check(Admits(helperOutside, interior) == (helperOutside != objectiveOutside),
                    $"(b) a helper {(helperOutside ? "outside" : "inside")} crosses iff the {phase} objective is in the other world");
        }
    // With no objective the mission's inside clear decides: baton raiders go in, other spawns stay out.
    Check(MemberInterior(true) && !MemberInterior(false), "(b) no objective: the baton raiders clear inside, other spawns stay outside");
    Check(MemberInterior(true, Rec(Payload, Loaded, true)), "(b) a finished (Loaded) record outside is no objective");

    // (c) The objective's live world flips when its carrier crosses with it, before the record
    //     republishes: every inside member's exit becomes admitted and an entry refused.
    bool carriedIn = MemberInterior(true, Rec(Payload, Carried, false, true, false));
    Check(carriedIn && !Admits(false, carriedIn) && Admits(true, carriedIn),
        "(c) carried inside: an inside member's exit is refused, an outside member's entry admitted");
    bool carriedOut = MemberInterior(true, Rec(Payload, Carried, false, true, true));
    Check(!carriedOut && Admits(false, carriedOut) && !Admits(true, carriedOut),
        "(c) the carrier steps outside with it: an inside member's exit is admitted, an outside member's entry refused");
    Check(MemberInterior(true, Rec(Payload, Carried, false, false, true)),
        "(c) a Carried record without a live carrier is where it last published");

    // (d) Two live non-Loot records in opposite worlds: the primary focus record (TryFocusRecord:
    //     Carried over Reserved over Available, ties to the earlier record) decides, nothing else.
    Check(!MemberInterior(true, Rec(Payload, Reserved, false), Rec(Witness, Carried, true, true, true)),
        "(d) Carried outranks Reserved: the carried witness outside is the mission world");
    Check(MemberInterior(false, Rec(Witness, Available, true), Rec(Payload, Reserved, false)),
        "(d) Reserved outranks Available: the reserved payload inside is the mission world");
    Check(!MemberInterior(true, Rec(Witness, Reserved, true), Rec(Payload, Reserved, false))
        && MemberInterior(true, Rec(Payload, Reserved, false), Rec(Witness, Reserved, true)),
        "(d) a tie goes to the earlier record");
    Check(MemberInterior(false, Rec(Loot, Carried, true, true, true), Rec(Payload, Available, false)),
        "(d) Loot is never the objective, whatever its phase");
    Console.WriteLine("PASS #1233 S2 MissionWorld: (a) a record dropped inside keeps the squad inside - the former carrier's re-entry admitted, a helper's exit refused; "
        + "(b) helpers cross only toward the objective's world; (c) the carrier crossing with it flips every member's permission; "
        + "(d) of two live records in opposite worlds the primary focus record decides.");
}

// ---------------------------------------------------------------------------
// e. EscortFocusReplay (#1233 S3, rule 2): a helper with a known objective never falls into a local
//    search. Round 3 of the 2026-09-27 playtest (rounds/round3-integrity-whistleblower.log): at
//    t=1022.06 member 1 reserved witness 673, which stood INSIDE (:1031 outside=False,
//    operatorOutside=True); at t=1024.10 member 1 still held the reservation and the ship ladder
//    (:1307 Objective:673 holder=1, ShipLadder:0 holder=1) and member 2, outside, was demoted to
//    `anchor=search` because "a closer member owns the objective; this world is still unknown"
//    (:1308), searched its own world (:1309) and was issued that search goal as its Escort duty
//    (:1310-1311). Driven through BlacksiteSquadFocusPolicy.Resolve, the rule the planner calls.
// ---------------------------------------------------------------------------
void EscortFocusReplay()
{
    // :1307-1311 - the reserved operator stood in member 2's world (both outside).
    var at1024 = BlacksiteSquadFocusPolicy.Resolve(standingDown: false, anyKnownObjective: true,
        objectiveAttainable: true, standRefused: false, liveCarrier: false, liveReservation: true,
        holderInMemberWorld: true, sweeps: false);
    Check(at1024.Kind == BlacksiteSquadFocusKind.Carrier,
        $"round 3 :1308: member 2 supports the reserved operator instead of searching, was anchor={at1024.Anchor}");
    // Wherever the operator stands and whatever it holds, a known attainable objective whose stand is
    // not refused from afar (#1283 S6) is never a search: the route lengths and the member's world that
    // demoted member 2 are not inputs.
    foreach (bool liveCarrier in new[] { false, true })
        foreach (bool liveReservation in new[] { false, true })
            foreach (bool holderInMemberWorld in new[] { false, true })
            {
                var focus = BlacksiteSquadFocusPolicy.Resolve(false, true, true, false, liveCarrier, liveReservation, holderInMemberWorld, false);
                Check(focus.Kind == BlacksiteSquadFocusKind.Carrier || focus.Kind == BlacksiteSquadFocusKind.Objective,
                    $"round 3 :1308: a known attainable objective whose stand is not refused from afar is never a local search (carrier={liveCarrier}, "
                    + $"reserved={liveReservation}, holderInMemberWorld={holderInMemberWorld}), was anchor={focus.Anchor}");
            }
    Console.WriteLine("PASS #1233 S3 replay round 3 1307-1311 (round3-integrity-whistleblower.log): member 2 outside supports the reserved "
        + "operator instead of anchor=search, and no holder, world or reservation state turns a known attainable objective into a local search.");
}

void CheckLines(IReadOnlyList<string> actual, IReadOnlyList<string> expected, string what)
{
    for (int i = 0; i < Math.Max(actual.Count, expected.Count); i++)
    {
        string a = i < actual.Count ? actual[i] : "<missing>";
        string e = i < expected.Count ? expected[i] : "<missing>";
        Check(a == e, $"{what} line {i + 1} differs from the script's output:\n  expected: {e}\n  actual:   {a}");
    }
}

static string? AfterClock(string line, string marker)
{
    int i = line.IndexOf(marker, StringComparison.Ordinal);
    if (i < 0) return null;
    int space = line.IndexOf(' ', i + marker.Length);
    return space < 0 ? null : line.Substring(space + 1);
}

static string FindRepoRoot()
{
    foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
    {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Y4NGZCompany.slnx"))) return dir.FullName;
    }
    throw new Exception("repo root not found: no Y4NGZCompany.slnx above " + AppContext.BaseDirectory);
}
