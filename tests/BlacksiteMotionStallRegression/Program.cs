using System.Linq;
using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;

// #874 S4: one body writer. The stall vocabulary is seven owners, first match wins. #1293 R2: one
// progress ledger (BlacksiteMotionMonitor): per member one commitment, judged (Travel by path
// advance, Push by device events) or declared (never judged); a judged commitment with no progress
// for 8 s is answered once per window, a refused route at once, and nothing moves a body. Every row
// below drives the production rules; no row replays a deleted owner.

// A member standing on a complete path 12 m short of its goal, under the default contract, with
// the Agent writing its body and no dwell.
static BlacksiteMotionSample Stood()
{
    var contract = BlacksiteArrivalPolicy.Resolve(
        BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, 0f);
    return new BlacksiteMotionSample
    {
        Now = 100f,
        Speed = 0f,
        HasGoal = true,
        Path = BlacksitePathState.Complete,
        Remaining = 12f,
        GoalRemaining = 12f,
        StoppingDistance = contract.StopDistance,
        StoppingDistanceOwner = contract.StopOwner,
        ArrivalFloor = contract.ArrivalFloor,
        ArrivalTolerance = contract.ArrivalTolerance,
        BodyWriter = BlacksiteBodyWriter.Agent
    };
}

// ---------------------------------------------------------------------------
// 1. The seven owners: each reachable from a real state, each with its own token.
// ---------------------------------------------------------------------------
var tokens = new Dictionary<BlacksiteStallOwner, string>();
void Reach(BlacksiteMotionSample sample, BlacksiteStallOwner expected, string token, string label)
{
    var owner = BlacksiteMotionPolicy.Classify(sample, out string detail);
    Check(owner == expected, $"{label}: expected {expected}, classified {owner}");
    string printed = BlacksiteMotionPolicy.Describe(owner, detail);
    Check(printed == token, $"{label}: expected stallOwner={token}, printed {printed}");
    tokens[owner] = printed;
}

var moving = Stood(); moving.Speed = 3.1f;
Reach(moving, BlacksiteStallOwner.Moving, "moving", "a walking member");
var seated = Stood(); seated.BodyWriter = BlacksiteBodyWriter.Seated;
Reach(seated, BlacksiteStallOwner.Seated, "seated", "a member in a ship seat, dead or captured");
var crossing = Stood(); crossing.BodyWriter = BlacksiteBodyWriter.Crossing; crossing.OffMeshLink = true;
Reach(crossing, BlacksiteStallOwner.Crossing, "crossing", "a member on a link, a ladder, a lift ride or a cart");
var combat = Stood(); combat.InCombat = true;
Reach(combat, BlacksiteStallOwner.Combat, "combat", "a member with combat intent");
var dwelling = Stood(); dwelling.DwellUntil = dwelling.Now + 2.5f;
Reach(dwelling, BlacksiteStallOwner.Dwell, "dwell:2.5", "a member in a door, queue or deploy dwell");
var arrived = Stood(); arrived.Remaining = arrived.GoalRemaining = 1f;
Reach(arrived, BlacksiteStallOwner.Arrived, "arrived", "a member inside its goal's arrival contract");
Reach(Stood(), BlacksiteStallOwner.Stalled, "stalled", "a member standing 12 m short with nothing owning it");

foreach (BlacksiteStallOwner owner in Enum.GetValues(typeof(BlacksiteStallOwner)))
{
    Check(tokens.ContainsKey(owner), $"no constructed sample reaches {owner}");
    Check(Array.IndexOf(BlacksiteMotionPolicy.Precedence, owner) >= 0, $"{owner} is missing from the precedence table");
}
Check(BlacksiteMotionPolicy.Precedence.Length == tokens.Count, "the precedence table lists each owner once");
Check(tokens.Values.Distinct(StringComparer.Ordinal).Count() == tokens.Count,
    "two owners printed the same stallOwner token");

// ---------------------------------------------------------------------------
// 2. Precedence. One sample carries EVERY owner's condition; retiring the winner hands the frame
//    to the next one, in the table's order: moving over everything, seated over arrived, combat
//    over dwell, dwell over stalled.
// ---------------------------------------------------------------------------
var ladder = Stood();
ladder.Speed = 3.1f; ladder.BodyWriter = BlacksiteBodyWriter.Seated; ladder.InCombat = true;
ladder.DwellUntil = ladder.Now + 3f; ladder.GoalRemaining = 1f;
var retire = new Dictionary<BlacksiteStallOwner, Action>
{
    [BlacksiteStallOwner.Moving] = () => ladder.Speed = 0f,
    [BlacksiteStallOwner.Seated] = () => ladder.BodyWriter = BlacksiteBodyWriter.Crossing,
    [BlacksiteStallOwner.Crossing] = () => ladder.BodyWriter = BlacksiteBodyWriter.Agent,
    [BlacksiteStallOwner.Combat] = () => ladder.InCombat = false,
    [BlacksiteStallOwner.Dwell] = () => ladder.DwellUntil = 0f,
    [BlacksiteStallOwner.Arrived] = () => ladder.GoalRemaining = 12f,
    [BlacksiteStallOwner.Stalled] = () => { }
};
foreach (var expected in BlacksiteMotionPolicy.Precedence)
{
    var owner = BlacksiteMotionPolicy.Classify(ladder, out _);
    Check(owner == expected, $"precedence: expected {expected}, classified {owner}");
    retire[expected]();
}
var seatedAtGoal = Stood(); seatedAtGoal.BodyWriter = BlacksiteBodyWriter.Seated; seatedAtGoal.GoalRemaining = .5f;
Check(BlacksiteMotionPolicy.Classify(seatedAtGoal, out _) == BlacksiteStallOwner.Seated,
    "a member seated at its goal is seated, not arrived");
var fightingInDwell = Stood(); fightingInDwell.InCombat = true; fightingInDwell.DwellUntil = fightingInDwell.Now + 1f;
Check(BlacksiteMotionPolicy.Classify(fightingInDwell, out _) == BlacksiteStallOwner.Combat,
    "a combat hold is named combat, not the dwell it rides on");
var walkingThroughEverything = ladder;
walkingThroughEverything.Speed = BlacksiteMotionPolicy.MovingSpeed;
walkingThroughEverything.BodyWriter = BlacksiteBodyWriter.Crossing; walkingThroughEverything.InCombat = true;
Check(BlacksiteMotionPolicy.Classify(walkingThroughEverything, out _) == BlacksiteStallOwner.Moving,
    "a body that moves is moving, whoever writes it");

// ---------------------------------------------------------------------------
// 3. Boundaries of each owner.
// ---------------------------------------------------------------------------
var slow = Stood(); slow.Speed = BlacksiteMotionPolicy.MovingSpeed - .01f;
Check(BlacksiteMotionPolicy.Classify(slow, out _) == BlacksiteStallOwner.Stalled, "just under 0.20 m/s is not moving");

// dwell:<s> prints the seconds left, and a dwell whose deadline has come owns nothing.
var dwellFour = Stood(); dwellFour.DwellUntil = dwellFour.Now + 4f;
Check(BlacksiteMotionPolicy.Describe(dwellFour) == "dwell:4.0", $"dwell prints its remaining seconds, was {BlacksiteMotionPolicy.Describe(dwellFour)}");
var dwellHalf = Stood(); dwellHalf.DwellUntil = dwellHalf.Now + .5f;
Check(BlacksiteMotionPolicy.Describe(dwellHalf) == "dwell:0.5", $"a half-second dwell prints 0.5, was {BlacksiteMotionPolicy.Describe(dwellHalf)}");
var dwellSpent = Stood(); dwellSpent.DwellUntil = dwellSpent.Now;
Check(BlacksiteMotionPolicy.Classify(dwellSpent, out _) == BlacksiteStallOwner.Stalled,
    "a dwell ends at its deadline: the same frame reads stalled");

// The arrival contract's edge: max(stop + margin, tolerance) is arrived, a hair beyond is not.
var edge = Stood();
float arrivalEdge = Math.Max(edge.StoppingDistance + BlacksiteMotionPolicy.ArrivalMargin, edge.ArrivalTolerance);
edge.GoalRemaining = arrivalEdge;
Check(BlacksiteMotionPolicy.Classify(edge, out _) == BlacksiteStallOwner.Arrived, "exactly the arrival contract is arrived");
edge.GoalRemaining = arrivalEdge + .01f;
Check(BlacksiteMotionPolicy.Classify(edge, out _) == BlacksiteStallOwner.Stalled, "beyond the arrival contract is stalled");
var noGoal = Stood(); noGoal.HasGoal = false;
Check(BlacksiteMotionPolicy.Classify(noGoal, out _) == BlacksiteStallOwner.Arrived, "a member with no goal has nothing to reach");
// A reached leg 30 m short of its goal is judged by the goal, not the leg.
var leg = Stood(); leg.Remaining = .3f; leg.Leg = "groundRoute"; leg.GoalRemaining = 30.3f;
Check(BlacksiteMotionPolicy.Classify(leg, out _) == BlacksiteStallOwner.Stalled, "a reached leg short of its goal is stalled");
Console.WriteLine($"PASS #874 S4 vocabulary: {string.Join(", ", BlacksiteMotionPolicy.Precedence.Select(o => tokens[o]))}");

// ---------------------------------------------------------------------------
// 4. #1293 R2: the progress ledger (BlacksiteMotionMonitor.Observe), judged on path advance - the
//    route's remaining distance, never the body's displacement. Ticks every 0.25 s unless a row
//    says otherwise; every row is a Travel commitment on one planner goal on one route unless it
//    says so. The leg defaults to the route's end and the body stands far from it.
// ---------------------------------------------------------------------------
const float Tick = .25f, LegAdvance = 1.1f, ChainTick = 1f / 30f;
static Vector3 RouteEndAt(float z) => new Vector3(0f, 0f, z);
static Vector3 GoalAt(float x) => new Vector3(x, 0f, 200f);
BlacksiteMotionMonitor.Verdict[] Ledger(float until, Func<float, float> remaining,
    Func<float, Vector3> goal = null, Func<float, BlacksiteCommitmentKind> kind = null,
    Func<float, Vector3> routeEnd = null, Func<float, Vector3> leg = null, Func<float, Vector3> body = null,
    Func<float, bool> refused = null, Func<float, Vector3> refusedGoal = null,
    Func<float, bool> progressEvent = null, float step = Tick)
{
    var c = default(BlacksiteMotionMonitor.Commitment);
    var verdicts = new List<BlacksiteMotionMonitor.Verdict>();
    for (int i = 0; i * step <= until + 1e-4f; i++)
    {
        float t = i * step;
        // A device's report (the cart's NoteProgress).
        if (progressEvent?.Invoke(t) ?? false) BlacksiteMotionMonitor.Progress(ref c, t);
        Vector3 end = routeEnd?.Invoke(t) ?? RouteEndAt(100f);
        var reading = new BlacksiteMotionMonitor.Reading
        {
            Goal = goal?.Invoke(t) ?? GoalAt(0f),
            Kind = kind?.Invoke(t) ?? BlacksiteCommitmentKind.Travel,
            Remaining = remaining(t),
            RouteEnd = end,
            Leg = leg?.Invoke(t) ?? end,
            LegReach = LegAdvance,
            Body = body?.Invoke(t) ?? default,
            Refused = refused?.Invoke(t) ?? false,
            RefusedGoal = refusedGoal?.Invoke(t) ?? default
        };
        verdicts.Add(BlacksiteMotionMonitor.Observe(ref c, t, reading));
    }
    return verdicts.ToArray();
}
string At(BlacksiteMotionMonitor.Verdict[] verdicts, BlacksiteMotionMonitor.Verdict wanted, float step = Tick)
    => string.Join(",", verdicts.Select((v, i) => (v, i)).Where(p => p.v == wanted).Select(p => (p.i * step).ToString("0.##")));
string Stalls(BlacksiteMotionMonitor.Verdict[] verdicts) => At(verdicts, BlacksiteMotionMonitor.Verdict.Stalled);
bool OnlyStalls(BlacksiteMotionMonitor.Verdict[] verdicts)
    => verdicts.All(v => v == BlacksiteMotionMonitor.Verdict.None || v == BlacksiteMotionMonitor.Verdict.Stalled);
static float Blocked(float _) => 20f;

// #1305 J3 (c): the one stall judge on the UAT "member 4 stall" (path=Complete, remaining 2.97 m,
// 0 m in 5 s). (i) A Travel commitment standing 2.97 m short of its post on a Complete path, with no
// path advance and no passed corner, is answered Stalled once, at the 8 s window and not before, so
// the planner's NoteStalled replan is reached. (ii) The corrected premise: that stand was the patrol
// alert scan (Navigator.Dwell, AlertScanSeconds), a declared Dwell the ledger never judges however
// long it holds; the scan's own deadline ends it. First in this section so a monitor mutant names it.
var shortOfPost = Ledger(15.75f, _ => 2.97f, kind: _ => Kind(), body: _ => RouteEndAt(100f - 2.97f));
Check(Stalls(shortOfPost) == "8" && OnlyStalls(shortOfPost),
    $"#1305 J3 (c) (i): a Travel member 2.97 m short of its post on a Complete path with no advance is answered stalled once, at 8 s; answered at [{Stalls(shortOfPost)}]");
var scanning = Ledger(15.75f, _ => 2.97f, kind: _ => Kind(dwell: true), body: _ => RouteEndAt(100f - 2.97f));
Check(Kind(dwell: true) == BlacksiteCommitmentKind.Dwell && scanning.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    $"#1305 J3 (c) (ii): the same member in the patrol-alert scan dwell is {Kind(dwell: true)} and never judged, answered at [{Stalls(scanning)}]");
Console.WriteLine("PASS #1305 J3 (c): 2.97 m short of a post on a Complete path, Travel is answered stalled at 8 s; the patrol-alert scan dwell over the same stand is never judged.");

// R2 A1c (i) BlockedTravelAnsweredOnce: a Travel member whose route's remaining distance never
// improves gets exactly one answer at the 8 s window - not at 7.75 s, not every tick after it - and
// that answer is the stall, never a warp: nothing in the verdict set moves a body.
var blocked = Ledger(15.75f, Blocked);
Check(Stalls(blocked) == "8" && OnlyStalls(blocked),
    $"R2 A1c (i) BlockedTravelAnsweredOnce: a blocked Travel member is answered exactly once, at 8 s, with stalled; answered at [{Stalls(blocked)}]");
// Still stuck, it is answered again only after another whole window.
var stillBlocked = Ledger(24f, Blocked);
Check(Stalls(stillBlocked) == "8,16,24",
    $"R2 A1c (i) a commitment still stuck is answered once per window (8, 16, 24 s), answered at [{Stalls(stillBlocked)}]");
Console.WriteLine("PASS R2 A1c (i) BlockedTravelAnsweredOnce: a blocked Travel member is answered once at 8 s with stalled (no warp), and again only once per further window.");

// R2 A1c (ii) OscillatingBodyAnswered: the class the body-displacement window missed. The body swings
// 2 m back and forth along its route (remaining 12 m <-> 14 m every 0.5 s): it moves on every sample,
// but it never reaches a new best, so it is answered at the window.
var oscillating = Ledger(8f, t => ((int)(t / .5f) & 1) == 0 ? 12f : 14f);
Check(Stalls(oscillating) == "8",
    $"R2 A1c (ii) OscillatingBodyAnswered: a body swinging 2 m on its route never sets a new best and is answered at 8 s, answered at [{Stalls(oscillating)}]");
Console.WriteLine("PASS R2 A1c (ii) OscillatingBodyAnswered: a remaining distance swinging 12 m <-> 14 m never sets a new best and is answered at 8 s.");

// R2 A1c (iii) DeclaredKindsNeverAnswered: a declared commitment is progress by declaration. Each
// standing still on a blocked route for 120 s is never answered; the same member as Travel is.
foreach (var declared in new[] { BlacksiteCommitmentKind.Dwell, BlacksiteCommitmentKind.Queue, BlacksiteCommitmentKind.Seat,
    BlacksiteCommitmentKind.Crossing, BlacksiteCommitmentKind.Combat, BlacksiteCommitmentKind.None })
{
    var held = Ledger(120f, Blocked, kind: _ => declared);
    Check(held.All(v => v == BlacksiteMotionMonitor.Verdict.None) && !BlacksiteMotionMonitor.Judged(declared),
        $"R2 A1c (iii) DeclaredKindsNeverAnswered: a {declared} member still for 120 s is never answered, answered at [{Stalls(held)}]");
}
// The kind, first match wins: stranded outranks everything, a seat outranks a dwell, combat intent,
// a wait, the crossing body writer and travel, a declared wait outranks the cart (a coupled pair
// queued at a door is a Queue), and the coupled pair outranks the crossing body writer it is.
BlacksiteCommitmentKind Kind(bool stranded = false, bool seated = false, bool dwell = false, bool combat = false,
    bool queued = false, bool coupled = false, bool agent = true, bool travelling = true)
    => BlacksiteMotionMonitor.KindOf(stranded, seated, dwell, combat, queued, coupled, agent, travelling);
Check(Kind(stranded: true, seated: true, dwell: true, agent: false) == BlacksiteCommitmentKind.Stranded
        && Kind(seated: true, dwell: true, combat: true, queued: true, agent: false) == BlacksiteCommitmentKind.Seat
        && Kind(dwell: true, combat: true) == BlacksiteCommitmentKind.Dwell
        && Kind(combat: true, queued: true) == BlacksiteCommitmentKind.Combat
        && Kind(queued: true, coupled: true, agent: false) == BlacksiteCommitmentKind.Queue
        && Kind(coupled: true, agent: false) == BlacksiteCommitmentKind.Push
        && Kind(agent: false) == BlacksiteCommitmentKind.Crossing
        && Kind() == BlacksiteCommitmentKind.Travel
        && Kind(travelling: false) == BlacksiteCommitmentKind.None,
    "R2 A1c (iii) kind precedence: stranded, seat, dwell, combat, queue, push, crossing, travel, none");
// Push is judged by device events only: no event for 8 s is answered, an event every 2 s never is,
// whatever its remaining distance does.
var pushBlocked = Ledger(8f, t => 20f - t, kind: _ => BlacksiteCommitmentKind.Push);
var pushMoving = Ledger(40f, Blocked, kind: _ => BlacksiteCommitmentKind.Push, progressEvent: t => t % 2f == 0f);
Check(Stalls(pushBlocked) == "8" && pushMoving.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    $"R2 A1c (iii) a pusher with no device event for 8 s is answered at [{Stalls(pushBlocked)}]; one with an event every 2 s at [{Stalls(pushMoving)}]");
Console.WriteLine("PASS R2 A1c (iii) DeclaredKindsNeverAnswered: Dwell, Queue, Seat, Crossing, Combat and no commitment are never answered over 120 s; the kind precedence holds; Push is judged by device events alone.");

// R2 A1c (iv) RerouteReseedsBest: a route whose end moved more than MinDestinationChange is a new
// route for the same goal and re-seeds the best without counting as progress: rerouted at 4 s onto
// an end 10 m away and 5 m shorter, it is still answered at 8 s. The same 5 m on a route to the
// same end is progress and moves the answer to 12 s.
var movedEnd = Ledger(12f, t => t < 4f ? 20f : 15f, routeEnd: t => RouteEndAt(t < 4f ? 100f : 90f));
var sameRoute = Ledger(12f, t => t < 4f ? 20f : 15f);
Check(Stalls(movedEnd) == "8" && Stalls(sameRoute) == "12",
    $"R2 A1c (iv) RerouteReseedsBest: a moved route end 5 m shorter is not progress (answered at [{Stalls(movedEnd)}], expected 8) while the same 5 m to the same end is (answered at [{Stalls(sameRoute)}], expected 12)");
// The first metre on a longer rerouted route is progress.
var longerRoute = Ledger(16f, t => t < 4f ? 20f : t < 6f ? 30f : 29f, routeEnd: t => RouteEndAt(t < 4f ? 100f : 90f));
Check(Stalls(longerRoute) == "14",
    $"R2 A1c (iv) a 1 m advance on a longer rerouted route is progress (answered at [{Stalls(longerRoute)}], expected 14)");
Console.WriteLine("PASS R2 A1c (iv) RerouteReseedsBest: a route end moved more than MinDestinationChange re-seeds the best without progress; the same advance to the same end is progress; a 1 m advance on the new route is progress.");

// R2 A1c (v) LegChainIsProgress: the ground-route follower re-issues a new leg each time the body comes
// within its 1.10 m advance radius, so a long outdoor walk is a chain of short legs, none of which
// shows a 1 m advance of its own. The re-issue onto the next leg from within the old leg's reach is a
// passed corner, and that is progress. The ledger reads at 30 Hz, after the follower, and the first
// read of each new leg is the navigator's pending path (-1).
BlacksiteMotionMonitor.Verdict[] LegChain(float until, float spacing, Func<float, float> along, Func<float, float, int, int> follow,
    Func<float, Vector3> goal = null)
{
    var c = default(BlacksiteMotionMonitor.Commitment);
    var verdicts = new List<BlacksiteMotionMonitor.Verdict>();
    int leg = -1;
    for (int i = 0; i * ChainTick <= until + 1e-4f; i++)
    {
        float t = i * ChainTick, x = along(t);
        int next = follow(t, x, leg);
        bool pending = next != leg;
        leg = next;
        Vector3 end = RouteEndAt(leg * spacing);
        verdicts.Add(BlacksiteMotionMonitor.Observe(ref c, t, new BlacksiteMotionMonitor.Reading
        {
            Goal = goal?.Invoke(t) ?? GoalAt(0f), Kind = BlacksiteCommitmentKind.Travel,
            Remaining = pending ? -1f : leg * spacing - x,
            RouteEnd = end, Leg = end, LegReach = LegAdvance, Body = RouteEndAt(x)
        }));
    }
    return verdicts.ToArray();
}
float FirstAnswer(BlacksiteMotionMonitor.Verdict[] verdicts)
{
    int i = Array.IndexOf(verdicts, BlacksiteMotionMonitor.Verdict.Stalled);
    return i < 0 ? -1f : i * ChainTick;
}
// The follower: once the body is within the advance radius of its leg's point, the next corridor
// point beyond that radius.
foreach (float spacing in new[] { 1.1f, .9f })
{
    var walked = LegChain(60f, spacing, t => 3f * t,
        (_, x, leg) => leg >= 0 && leg * spacing - x > LegAdvance ? leg : (int)Math.Floor((x + LegAdvance) / spacing) + 1);
    Check(walked.All(v => v == BlacksiteMotionMonitor.Verdict.None),
        $"R2 A1c (v) LegChainIsProgress: a member walking a chain of {spacing} m legs at 3 m/s for 60 s is never answered, first answered at {FirstAnswer(walked):0.00} s");
}
// Control: the same chain re-issued every 0.5 s before the body reaches a leg's end, while the body
// swings 0.4 m on the spot: no corner is ever passed, so it is answered at the window.
var abandoned = LegChain(10f, .9f, t => .4f * (float)Math.Sin(2.0 * Math.PI * t), (t, _, _) => ((int)(t / .5f) & 1) == 0 ? 2 : 3);
float abandonedAt = FirstAnswer(abandoned);
Check(abandonedAt >= 8f - 1e-3f && abandonedAt < 8f + 2f * ChainTick,
    $"R2 A1c (v) control: a chain re-issued before each leg's end while the body oscillates is answered at the window, answered at {abandonedAt:0.00} s");
Console.WriteLine("PASS R2 A1c (v) LegChainIsProgress: a 3 m/s walk on chains of 1.1 m and 0.9 m legs is never answered over 60 s; the same chain re-issued before each leg's end while the body oscillates is answered at 8 s.");

// R2 A1c (vi) ReissueSamePointIsNotReseed: the entrance Approach re-issues its own point every 0.2 s,
// and each re-issue's first read is the navigator's pending path (-1). A re-issue to the same point
// is the same route: a member walking 1.5 m/s toward it for 20 s is never answered, and the same
// member standing still is answered at 8 s and 16 s. Ticked at 30 Hz.
bool Reissued(float t) => (int)Math.Round(t / ChainTick) % 6 == 0;
var approachWalk = Ledger(20f, t => Reissued(t) ? -1f : 40f - 1.5f * t,
    routeEnd: _ => RouteEndAt(40f), body: t => RouteEndAt(1.5f * t), step: ChainTick);
var approachStill = Ledger(20f, t => Reissued(t) ? -1f : 40f,
    routeEnd: _ => RouteEndAt(40f), body: _ => RouteEndAt(0f), step: ChainTick);
float approachStillAt = FirstAnswer(approachStill);
Check(approachWalk.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    $"R2 A1c (vi) ReissueSamePointIsNotReseed: a 20 s walk whose point is re-issued every 0.2 s is never answered, first answered at {FirstAnswer(approachWalk):0.00} s");
Check(approachStill.Count(v => v == BlacksiteMotionMonitor.Verdict.Stalled) == 2
        && approachStillAt >= 8f - 1e-3f && approachStillAt < 8f + 2f * ChainTick,
    $"R2 A1c (vi) the same re-issues to a body standing still are answered at 8 s and 16 s, first answered at {approachStillAt:0.00} s");
Console.WriteLine("PASS R2 A1c (vi) ReissueSamePointIsNotReseed: a point re-issued every 0.2 s is one route - a 1.5 m/s walk to it is never answered over 20 s, a body standing still is answered at 8 s and 16 s.");

// R2 A1c (vii) StepChainIsOneCommitment: the commitment is the planner goal, not the raw step, the
// leg or the issuer. Smart-path steps alternate between two points 2 m apart every 0.45 s while the
// planner goal is re-asked within MinDestinationChange (0.6 m apart): one commitment, so a body
// standing still is answered at 8 s. A walk along a 2 m step chain toward the same goal is never
// answered, and a goal that moved 3 m at 5 s opens a new commitment, answered at 13 s.
Vector3 JitteredGoal(float t) => GoalAt(((int)(t / .45f) & 1) == 0 ? 0f : .6f);
Vector3 AlternateStep(float t) => RouteEndAt(((int)(t / .45f) & 1) == 0 ? 10f : 12f);
var stepsStuck = Ledger(15.75f, t => AlternateStep(t).z, goal: JitteredGoal, routeEnd: AlternateStep);
Check(Stalls(stepsStuck) == "8",
    $"R2 A1c (vii) StepChainIsOneCommitment: a stuck step chain toward one goal is answered at 8 s, answered at [{Stalls(stepsStuck)}]");
var stepsWalked = LegChain(30f, 2f, t => 1.5f * t,
    (_, x, leg) => leg >= 0 && leg * 2f - x > LegAdvance ? leg : (int)Math.Floor((x + LegAdvance) / 2f) + 1, JitteredGoal);
Check(stepsWalked.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    $"R2 A1c (vii) a walk along the step chain is never answered, first answered at {FirstAnswer(stepsWalked):0.00} s");
var goalMoved = Ledger(14f, Blocked, goal: t => GoalAt(t < 5f ? 0f : 3f));
Check(Stalls(goalMoved) == "13",
    $"R2 A1c (vii) a goal moved 3 m at 5 s opens a new commitment, answered at [{Stalls(goalMoved)}], expected 13");
Console.WriteLine("PASS R2 A1c (vii) StepChainIsOneCommitment: steps flipping every 0.45 s under one planner goal re-asked within 0.6 m are one commitment, answered at 8 s when stuck and never when walked; a goal moved 3 m opens a new one.");

// R2 A1c (viii) StrandedEdgeAnsweredOnce: entering the stranded fact is a miss answered at once, once
// per entry; while it stands the member is never judged, and leaving it opens a new commitment.
var strandedTwice = Ledger(20f, t => 50f - 1.5f * t,
    kind: t => (t >= 2f && t < 10f) || t >= 14f ? BlacksiteCommitmentKind.Stranded : BlacksiteCommitmentKind.Travel);
Check(At(strandedTwice, BlacksiteMotionMonitor.Verdict.Stranded) == "2,14" && Stalls(strandedTwice) == ""
        && !BlacksiteMotionMonitor.Judged(BlacksiteCommitmentKind.Stranded),
    $"R2 A1c (viii) StrandedEdgeAnsweredOnce: entering stranded is answered at 2 s and 14 s only, answered at [{At(strandedTwice, BlacksiteMotionMonitor.Verdict.Stranded)}], stalls at [{Stalls(strandedTwice)}]");
Console.WriteLine("PASS R2 A1c (viii) StrandedEdgeAnsweredOnce: each entry into the stranded fact is answered once and the fact is never judged.");

// A2 MonitorLinkWalkRound2Member4 (#1271 S1, on the R2 rule). 2026-09-29 round 2, member 4: a 3.6 m/s
// walk on a Complete path to its Backup goal across an off-mesh link, 88.5 m left. Unity's own
// remaining read Infinity on that route; the navigator's corner-based distance is finite and falls
// 3.6 m a second, so the walk is never answered.
var linkWalk = Ledger(24f, t => 88.5f - 3.6f * t);
Check(linkWalk.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    $"A2 MonitorLinkWalkRound2Member4: a member walking 3.6 m/s on a route across a link is never answered, answered at [{Stalls(linkWalk)}]");
Console.WriteLine("PASS A2 MonitorLinkWalkRound2Member4: round 2 member 4's 3.6 m/s link walk (88.5 m on corner-based remaining) is never answered.");

// A3 MonitorStuckBodyAnswered (was warp-then-stalled): a body jittering 0.3 m on the spot is stuck.
// It is answered at 8 s and, still jittering, again at 16 s; nothing moves it in between.
var jitter = Ledger(20f, t => ((int)(t / 2f) & 1) == 1 ? 19.7f : 20f);
Check(Stalls(jitter) == "8,16" && OnlyStalls(jitter),
    $"A3 MonitorStuckBodyAnswered: a body jittering 0.3 m is answered at 8 s and 16 s and never warped, answered at [{Stalls(jitter)}]");
Console.WriteLine("PASS A3 MonitorStuckBodyAnswered: a body jittering 0.3 m on its route is answered at 8 s and again at 16 s, never warped.");

// Ticked every frame, the window is still the whole 8 s: exactly one answer, and none before 8 s.
const float Frame = 1f / 60f;
var framed = Ledger(8.5f, Blocked, step: Frame);
int firstAnswer = Array.IndexOf(framed, BlacksiteMotionMonitor.Verdict.Stalled);
Check(framed.Count(v => v == BlacksiteMotionMonitor.Verdict.Stalled) == 1 && firstAnswer * Frame >= 8f - 1e-3f,
    $"ticking every frame does not judge sooner than the 8 s window, first answer at {firstAnswer * Frame:0.000} s");
// 0.9 m better than the best is not progress; 1.0 m is, and restarts the window.
var creeping = Ledger(8f, t => t == 0f ? 20f : 19.1f);
Check(Stalls(creeping) == "8", $"a route 0.9 m shorter than its best has not progressed: answered at [{Stalls(creeping)}]");
var stepped = Ledger(14f, t => t < 4f ? 20f : 19f);
Check(Stalls(stepped) == "12", $"a route 1.0 m shorter at 4 s restarts the window: answered at [{Stalls(stepped)}], expected 12");
// Progress after an answer restarts the window: 1 m every 2 s from 8 s to 20 s, then stuck again,
// is answered 8 s after its last advance.
var resumed = Ledger(28f, t => t <= 8f ? 20f : 20f - (int)((Math.Min(t, 20f) - 8f) / 2f));
Check(Stalls(resumed) == "8,28", $"progress after an answer restarts the window: answered at [{Stalls(resumed)}], expected 8,28");
// No path (the navigator's -1) is nothing to advance on: judged like a blocked route.
var noPath = Ledger(8f, _ => -1f);
Check(Stalls(noPath) == "8", $"a Travel member with no path is answered at the window, answered at [{Stalls(noPath)}]");
// A planner goal moved more than MinDestinationChange opens a new commitment.
var regoaled = Ledger(18f, Blocked, goal: t => GoalAt(t < 10f ? 0f : 3f));
Check(Stalls(regoaled) == "8,18", $"a new goal at 10 s opens a new commitment: answered at [{Stalls(regoaled)}], expected 8,18");
// A declared stretch is progress: the window of a Travel commitment opens where the stretch ends,
// and one declared tick inside a window restarts it.
var dwellThenTravel = Ledger(18f, Blocked, kind: t => t < 8f ? BlacksiteCommitmentKind.Dwell : BlacksiteCommitmentKind.Travel);
Check(Stalls(dwellThenTravel) == "16", $"the window opens where a dwell ends: answered at [{Stalls(dwellThenTravel)}], expected 16");
var dwellMidWindow = Ledger(16f, Blocked, kind: t => t == 6f ? BlacksiteCommitmentKind.Dwell : BlacksiteCommitmentKind.Travel);
Check(Stalls(dwellMidWindow) == "14.25", $"one declared tick inside the window restarts it: answered at [{Stalls(dwellMidWindow)}], expected 14.25");
Console.WriteLine("PASS #1293 R2 ledger: one answer per 8 s window and none sooner at frame rate, 0.9 m is not progress and 1.0 m is, progress after an answer restarts the window, no path is judged, a new goal or a declared stretch opens a new commitment.");

// R2 A1e (a) RefusedRouteAnsweredAtOnce: a route the motion owner refused for the member's goal is a
// miss with evidence, answered on its first observation without waiting the window, once per goal.
// The member walks his route (progress), so only the refusal can answer.
Vector3 floodedGoal = new Vector3(40f, -3f, 12f);
static float Walking(float t) => 30f - 1.5f * t;
var refusedOnce = Ledger(20f, Walking, refused: t => t >= 1f, refusedGoal: _ => floodedGoal);
Check(At(refusedOnce, BlacksiteMotionMonitor.Verdict.Refused) == "1" && Stalls(refusedOnce) == "",
    $"R2 A1e (a) RefusedRouteAnsweredAtOnce: a refused route is answered on its first observation and once, answered at [{At(refusedOnce, BlacksiteMotionMonitor.Verdict.Refused)}], expected 1");
// Another refused goal is another answer; the same goal a hair away, or after the refusal paused, is not.
var refusedTwoGoals = Ledger(20f, Walking, refused: t => t < 5f || t >= 6f,
    refusedGoal: t => t < 10f ? floodedGoal : t < 14f ? floodedGoal + new Vector3(.5f, 0f, 0f) : floodedGoal + new Vector3(5f, 0f, 0f));
Check(At(refusedTwoGoals, BlacksiteMotionMonitor.Verdict.Refused) == "0,14",
    $"R2 A1e (a) one answer per refused goal: answered at [{At(refusedTwoGoals, BlacksiteMotionMonitor.Verdict.Refused)}], expected 0,14");
// A new planner goal refused at the same point is answered again.
var refusedNewGoal = Ledger(20f, Walking, goal: t => GoalAt(t < 10f ? 0f : 3f),
    refused: _ => true, refusedGoal: _ => floodedGoal);
Check(At(refusedNewGoal, BlacksiteMotionMonitor.Verdict.Refused) == "0,10",
    $"R2 A1e (a) a new goal refused at the same point is answered again: answered at [{At(refusedNewGoal, BlacksiteMotionMonitor.Verdict.Refused)}], expected 0,10");
Console.WriteLine("PASS R2 A1e (a) RefusedRouteAnsweredAtOnce: a refused route is answered on its first observation, once per refused goal and planner goal, without the window.");

// R2 A1e (c) RefusalOnlyForJudgedKinds: a member in a declared commitment is using what he holds -
// a ship-ladder FIFO, a crossing - so a refusal standing on him is not answered (the answer would
// release those leases). Only the routed kinds, Travel and Push, are. A queued member whose refusal
// still stands when he travels again is answered then.
foreach (var declared in new[] { BlacksiteCommitmentKind.Queue, BlacksiteCommitmentKind.Crossing,
    BlacksiteCommitmentKind.Dwell, BlacksiteCommitmentKind.Seat, BlacksiteCommitmentKind.Combat, BlacksiteCommitmentKind.None,
    BlacksiteCommitmentKind.Stranded })
{
    var held = Ledger(20f, Blocked, kind: _ => declared, refused: _ => true, refusedGoal: _ => floodedGoal);
    Check(At(held, BlacksiteMotionMonitor.Verdict.Refused) == "",
        $"R2 A1e (c) RefusalOnlyForJudgedKinds: a {declared} member's standing refusal is never answered, answered at [{At(held, BlacksiteMotionMonitor.Verdict.Refused)}]");
}
var refusedPush = Ledger(20f, Blocked, kind: _ => BlacksiteCommitmentKind.Push, refused: _ => true,
    refusedGoal: _ => floodedGoal, progressEvent: _ => true);
var queuedThenTravel = Ledger(20f, Walking, kind: t => t < 5f ? BlacksiteCommitmentKind.Queue : BlacksiteCommitmentKind.Travel,
    refused: _ => true, refusedGoal: _ => floodedGoal);
Check(At(refusedPush, BlacksiteMotionMonitor.Verdict.Refused) == "0" && At(queuedThenTravel, BlacksiteMotionMonitor.Verdict.Refused) == "5",
    $"R2 A1e (c) a pusher's refusal is answered at once (at [{At(refusedPush, BlacksiteMotionMonitor.Verdict.Refused)}]), a queued member's when he travels (at [{At(queuedThenTravel, BlacksiteMotionMonitor.Verdict.Refused)}], expected 5)");
Console.WriteLine("PASS R2 A1e (c) RefusalOnlyForJudgedKinds: a standing refusal is never answered for Queue, Crossing, Dwell, Seat, Combat, None or Stranded; for Push at once; for a queued member when he travels.");

// ---------------------------------------------------------------------------
// 6. #1219 C1: a path that ends short of its point is never arrived. The agent's remaining
//    distance is to the END of a Partial path, so a member standing there reads inside the stop
//    distance; PathStopsShort (Partial, None or Invalid with the path's end beyond the tolerance)
//    turns that into Stalled. A Complete or Pending path, and an unmeasured (negative) gap, are
//    untouched. The ledger's Travel kind then reads the path-true arrival and nothing else.
// ---------------------------------------------------------------------------
float tolerance = Stood().ArrivalTolerance;
Check(BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Partial, tolerance + .01f, tolerance)
        && BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.None, 14f, tolerance)
        && BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Invalid, 14f, tolerance),
    "a Partial, None or Invalid path ending beyond the tolerance stops short");
Check(!BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Partial, tolerance, tolerance)
        && !BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Partial, -1f, tolerance),
    "a Partial end inside the tolerance, or a gap not measured, does not stop short");
Check(!BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Complete, 14f, tolerance)
        && !BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Pending, 14f, tolerance),
    "a Complete or Pending path never stops short");
BlacksiteMotionSample AtPathEnd(BlacksitePathState path, float remaining, float gap)
{
    var sample = Stood();
    sample.Path = path; sample.Remaining = remaining; sample.GoalRemaining = remaining < 0f ? .2f : remaining;
    sample.PathEndGap = gap;
    return sample;
}
// Test 3 round 2, member 5: remaining=0.40 on a Partial path whose end is the deck edge below the seat.
Reach(AtPathEnd(BlacksitePathState.Partial, .4f, 3.5f), BlacksiteStallOwner.Stalled, "stalled",
    "a member at the end of a Partial path beyond the tolerance of its goal");
Reach(AtPathEnd(BlacksitePathState.Partial, .4f, tolerance * .5f), BlacksiteStallOwner.Arrived, "arrived",
    "a member at the end of a Partial path within the tolerance of its goal");
// Test 3 round 3: the Board goal 14 m up the rope, no path, the body's floor 14 m below it.
Reach(AtPathEnd(BlacksitePathState.None, -1f, 14f), BlacksiteStallOwner.Stalled, "stalled",
    "a member with no path under a goal a storey above, within its horizontal tolerance");
Reach(AtPathEnd(BlacksitePathState.Complete, .4f, -1f), BlacksiteStallOwner.Arrived, "arrived",
    "a member at the end of a Complete path");
Reach(AtPathEnd(BlacksitePathState.Pending, .4f, 14f), BlacksiteStallOwner.Arrived, "arrived",
    "a Pending path inside the contract keeps its classification");
Reach(AtPathEnd(BlacksitePathState.Pending, 12f, 14f), BlacksiteStallOwner.Stalled, "stalled",
    "a Pending path outside the contract keeps its classification");
Check(Kind(dwell: true) != BlacksiteCommitmentKind.Travel && Kind(travelling: false) == BlacksiteCommitmentKind.None,
    "a busy member is declared, and one with no issued goal or path-true arrived has no commitment");
Check(Kind() == BlacksiteCommitmentKind.Travel && BlacksiteMotionMonitor.Judged(Kind()),
    "a member not path-true arrived at its issued goal - a Partial end included - is a judged Travel commitment");
Console.WriteLine("PASS #1219 C1 path end: a Partial/None/Invalid path ending beyond the tolerance is Stalled (a Partial end 3.5 m off, a goal 14 m up with no path), inside it or unmeasured is Arrived, Complete and Pending classify as before; the ledger judges only a member not path-true arrived.");

// ---------------------------------------------------------------------------
// 7. #1262 P2 (D2): the ship departs on facts only. The departure authority
//    (BlacksiteExtractionSequence.Departure) reads each living member's BlacksiteBoardingFact: all
//    Boarded departs AllBoarded, any fact but Stranded holds, all unboarded Stranded departs Stranded.
//    Mutations these rows catch: an Elevator fact that no longer holds (run 1 of 2026-09-29, the
//    ship left four men at the car) fails (a); a Stranded member outvoting a held one fails (e).
// ---------------------------------------------------------------------------
BlacksiteDepartureVerdict Depart(params BlacksiteBoardingFact[] living) => BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep.PersonnelClimb, living);
const BlacksiteBoardingFact Aboard = BlacksiteBoardingFact.Boarded, Lift = BlacksiteBoardingFact.Elevator, Lost = BlacksiteBoardingFact.Stranded;

// (a) Run 1 of 2026-09-29: two aboard by rope, four at the bottom of the Mineshaft in an open elevator session.
Check(Depart(Lift, Lift, Lift, Lift, Aboard, Aboard) == BlacksiteDepartureVerdict.Hold,
    "#1262 P2 departure: four members in an open elevator session and two aboard hold the climb (run 1 left them at the car)");
Check(BlacksiteExtractionSequence.Token(Lift) == "elevator", "#1262 P2 departure: the hold line names the elevator session");
Console.WriteLine("PASS #1262 P2 departure: four members held by an elevator session and two aboard hold the climb; the hold names elevator.");

// (b) Every living member aboard departs, an empty roster included.
Check(Depart(Aboard, Aboard, Aboard, Aboard, Aboard, Aboard) == BlacksiteDepartureVerdict.AllBoarded
    && Depart() == BlacksiteDepartureVerdict.AllBoarded,
    "#1262 P2 departure: every living member aboard (an empty roster included) departs allBoarded");
Console.WriteLine("PASS #1262 P2 departure: every living member aboard, or nobody living, departs allBoarded.");

// (c) A member with neither a route nor a session toward the ship is left as a survivor.
Check(Depart(Aboard, Lost) == BlacksiteDepartureVerdict.Stranded && Depart(Lost) == BlacksiteDepartureVerdict.Stranded,
    "#1262 P2 departure: a living member with no route and no session departs stranded");
Check(BlacksiteExtractionSequence.Token(Lost) == "stranded" && BlacksiteExtractionSequence.Token(BlacksiteDepartureVerdict.Stranded) == "stranded",
    "#1262 P2 departure: the stranded fact and verdict both print stranded");
Console.WriteLine("PASS #1262 P2 departure: a member with no route and no session departs stranded, spelled stranded.");

// (d) Every session fact and a route each hold on their own.
foreach (var fact in new[] { BlacksiteBoardingFact.Queued, BlacksiteBoardingFact.Crossing, BlacksiteBoardingFact.Entrance, BlacksiteBoardingFact.Route })
    Check(Depart(Aboard, fact) == BlacksiteDepartureVerdict.Hold,
        $"#1262 P2 departure: a member {BlacksiteExtractionSequence.Token(fact)} toward the ship holds the climb");
Console.WriteLine("PASS #1262 P2 departure: queued at the ship FIFO, crossing, in an entrance and on a route each hold the climb.");

// (e) A stranded member does not outvote a held one.
Check(Depart(Lost, BlacksiteBoardingFact.Route) == BlacksiteDepartureVerdict.Hold,
    "#1262 P2 departure: a stranded member beside one with a route holds the climb");
Console.WriteLine("PASS #1262 P2 departure: a stranded member does not outvote a held one.");

// (f) Only the climb departs.
Check(BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep.CargoLift, new[] { Aboard, Aboard }) == BlacksiteDepartureVerdict.Hold,
    "#1262 P2 departure: nothing departs outside the climb, all aboard included");
Console.WriteLine("PASS #1262 P2 departure: outside PersonnelClimb nothing departs.");

// ---------------------------------------------------------------------------
// 8. #1233 S5 (rules 4 and 6): a body at rest where its route ends short of the goal is the one
//    place a request for that goal is never a re-issue. Round 2 of 2026-09-27 (round2-vow-
//    shadowraid.log:3149-3297): member 1 stood at the carve boundary of a locked door on a Partial
//    route, the hand unlocked the door, and every request for the same goal was folded as
//    identicalIssue/sameGoal until the 22 s revalidation re-asked the route. StandsAtRouteEnd is the
//    C1 path-end verdict plus no more than the agent's stop contract left to walk. IsIdenticalIssue
//    answers false for it, and every other clause is unchanged (#1293 R2 deleted the age clause).
// ---------------------------------------------------------------------------
float stop = Stood().StoppingDistance;
Check(BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Partial, 3.5f, .4f, stop, tolerance),
    "#1233 S5: a member inside its stop contract of a Partial end 3.5 m short of the goal stands at its route's end");
Check(BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Invalid, 3.5f, .4f, stop, tolerance),
    "#1233 S5: and so does one at the end of an Invalid route in force");
Check(!BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Partial, 3.5f, 12f, stop, tolerance),
    "#1233 S5: a member still 12 m from a Partial end is walking, not standing at it");
Check(!BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Complete, -1f, .4f, stop, tolerance),
    "#1233 S5: a member at the end of a Complete path has arrived, not stood at a route's end");
Check(!BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Partial, tolerance * .5f, .4f, stop, tolerance),
    "#1233 S5: a Partial end inside the goal's tolerance is arrival, not a route's end");
Check(!BlacksiteMotionPolicy.IsIdenticalIssue(goalMove: 0f, legMove: 0f, legInForce: false,
        legReached: false, goalReached: false, routeEnded: true),
    "#1233 S5: a request for the same goal from a body standing at its route's end is issued, never folded");
Check(BlacksiteMotionPolicy.IsIdenticalIssue(goalMove: 0f, legMove: 0f, legInForce: false,
        legReached: false, goalReached: false, routeEnded: false),
    "#1233 S5 control: the same request from a body still walking its route is the byte-identical re-issue it always was");
Console.WriteLine("PASS #1233 S5 route end: a body inside its stop contract of a Partial/Invalid end beyond the goal's tolerance stands at its route's end and a request for the same goal is issued on that event; a walking body, a Complete end and a Partial end inside the tolerance are not.");

// A5 IdenticalIssueLostPathReissues (#1271 S1, #1293 R2): the fold cannot outlive a path, and what
// ends it is the route event, never the issue's age. 2026-09-29 round 2, member 4 after the warp
// (Player.log 31642-32153): path=none, legRemaining=-1.00, remaining=88.50 to the same Backup goal
// at issuedAge 10.47-18.52, and every request was Dropped identicalIssue (dropped=164 -> 178) until
// the second stall. A body with no path (the navigator's -1, PathEndGap the 88.5 m from its floor
// to the goal) stands at its route's end, so the same request is issued and rebuilds the path; a
// body still walking a Partial path 12 m short of its end folds however long ago it was issued -
// the gate has no age term (the 22 s revalidation is gone), and a walk that stops progressing is
// the progress ledger's miss.
bool Identical(BlacksitePathState path, float gap, float remaining)
    => BlacksiteMotionPolicy.IsIdenticalIssue(goalMove: 0f, legMove: 0f, legInForce: false,
        legReached: false, goalReached: false,
        routeEnded: BlacksiteMotionPolicy.StandsAtRouteEnd(path, gap, remaining, stop, tolerance));
Check(!Identical(BlacksitePathState.None, 88.5f, -1f),
    "A5 IdenticalIssueLostPathReissues: a request for the same goal from a body whose issued path is gone is issued on the route event, not dropped as identicalIssue");
Check(Identical(BlacksitePathState.Partial, 3.5f, 12f),
    "A5 control IdenticalIssuePartialWalkFolds: the same request from a body still walking a Partial path 12 m from its end is still folded");
Console.WriteLine("PASS A5 IdenticalIssueLostPathReissues: a lost path (path=None, remaining -1, 88.5 m short) is re-issued on the route event; a Partial path still being walked folds, with no age term to re-validate it.");

// ---------------------------------------------------------------------------
// 9. #1262 P3 (contract rule 3): a member waiting for the car is the navigator's generic
//    `InTraversalQueue`, fed through `queued`, a declared Queue, never judged (#1305 G3: the car's
//    own state ends a wait the car refuses, not the ledger).
// ---------------------------------------------------------------------------
var onTrip = Ledger(40f, Blocked, kind: _ => Kind(queued: true));
Check(onTrip.All(v => v == BlacksiteMotionMonitor.Verdict.None),
    "#1262 P3: a member queued for the elevator link, 40 s with no progress, is never answered");
var offTrip = Ledger(16f, Blocked, kind: _ => Kind(queued: false));
Check(Stalls(offTrip) == "8,16" && OnlyStalls(offTrip),
    $"#1262 P3 control: the same member off any trip is answered at 8 s and 16 s and never warped, answered at [{Stalls(offTrip)}]");
Console.WriteLine("PASS #1262 P3 ledger: a member queued for the elevator link is never answered over 40 s; the same member off the queue is answered at 8 s and 16 s.");

// S3 entrance band (#1305, Titan round 4 member 3): an Infiltrate order built as PlanDutyOrder
// builds it (no approach, .45 m) walks the ground route to the door's bound navigation, which lies
// inside the hand-off by construction. Standing there 2.48 m from the door on a Complete path, the
// order's own tolerance must make the goal arrived (the navigator's HasArrived, which the monitor's
// `travelling` reads), or the ledger judges Travel and stalls at 8 s with a false Unreachable.
// 3.5 m, outside the band, is still Travel and still answered.
var door = new Vector3(0f, 0f, 200f);
var infiltrate = new BlacksiteMemberOrder(
    new BlacksiteSquadOrder(0, BlacksiteSquadOrderKind.Infiltrate, BlacksiteFormationKind.SpreadSecurity, door, door - new Vector3(0f, 0f, 197.52f)),
    door, door, 1.2f, .45f, false);
var doorContract = BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.GroundRouteStoppingDistance,
    "ground-route", false, 0f, 0f, infiltrate.ArrivalTolerance);
BlacksiteCommitmentKind LevelAtDoor(float remaining) => Kind(travelling:
    !(BlacksiteMotionPolicy.GoalWithinContract(remaining, doorContract.StopDistance, doorContract.ArrivalTolerance)
      && !BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Complete, 0f, doorContract.ArrivalTolerance)));
var inBand = Ledger(9f, _ => 0f, goal: _ => door, kind: _ => LevelAtDoor(2.48f));
Check(infiltrate.ArrivalTolerance == BlacksiteArrivalPolicy.EntranceHandoffDistance && Stalls(inBand) == "",
    $"S3 entrance band: an Infiltrate order 2.48 m from its door at the route end has arrived (tolerance {infiltrate.ArrivalTolerance:0.00}, contract {doorContract.ArrivalTolerance:0.00}); answered at [{Stalls(inBand)}]");
var pastBand = Ledger(9f, _ => 0f, goal: _ => door, kind: _ => LevelAtDoor(3.5f));
Check(LevelAtDoor(3.5f) == BlacksiteCommitmentKind.Travel && Stalls(pastBand) == "8",
    $"S3 entrance band: the same order 3.5 m from the door is still Travel and answered at 8 s, answered at [{Stalls(pastBand)}]");
Console.WriteLine("PASS S3 entrance band: an Infiltrate order carries the 3.0 m hand-off, so a member at its door route's end 2.48 m out is arrived and never stalled; 3.5 m out is still Travel and answered at 8 s.");

// Shared by S4/S5: the order's goal and corridor contracts (#1305 OrderToleranceFor), and the door
// goal's height-aware arrival (#1305 WithinArrival) on a Complete path.
BlacksiteArrivalContract UnderInfiltrate(bool corridor) => BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.GroundRouteStoppingDistance,
    "ground-route", false, 0f, 0f, BlacksiteArrivalPolicy.OrderToleranceFor(corridor, infiltrate.ArrivalTolerance));
BlacksiteCommitmentKind AtDoor(float horizontal, float vertical = 0f) => Kind(travelling:
    !(BlacksiteArrivalPolicy.WithinArrival(horizontal, vertical, doorContract.ArrivalTolerance,
          true, infiltrate.ArrivalTolerance, BlacksiteCombatPolicy.EntranceHandoffHeight)
      && !BlacksiteMotionPolicy.PathStopsShort(BlacksitePathState.Complete, 0f, doorContract.ArrivalTolerance)));

// S4 corridor (#1305): the ship-to-door corridor is walked under its own contract. The order's
// 3.0 m band is the goal's completion test; as the follower's advance it would skip proven corners.
var corridorContract = UnderInfiltrate(true);
Check(Math.Abs(corridorContract.ArrivalTolerance - .9f) < 1e-4f && Math.Abs(corridorContract.AdvanceRadius - 1.1f) < 1e-4f
        && doorContract.ArrivalTolerance == BlacksiteArrivalPolicy.EntranceHandoffDistance,
    $"S4 corridor: under a 3.0 Infiltrate order the corridor is tolerance 0.90 / advance 1.10 and the goal 3.00; corridor {corridorContract.ArrivalTolerance:0.00} / {corridorContract.AdvanceRadius:0.00}, goal {doorContract.ArrivalTolerance:0.00}");
Console.WriteLine("PASS S4 corridor: under a 3.0 m Infiltrate order the corridor contract stays 0.90 / 1.10 while the goal contract is 3.00.");

// S5 stair (#1305): a door goal arrives where the hand-off begins, height included. 2.9 m out and
// 2.6 m below the door, CanBeginEntrance refuses the hand-off, so an arrival edge there would leave
// a stand nobody owns; he is still Travel and the ledger answers him. 2.39 m out and level arrives.
var belowDoor = Ledger(9f, _ => 0f, goal: _ => door, kind: _ => AtDoor(2.9f, -2.6f));
Check(AtDoor(2.9f, -2.6f) == BlacksiteCommitmentKind.Travel && Stalls(belowDoor) == "8"
        && AtDoor(2.39f) == BlacksiteCommitmentKind.None,
    $"S5 stair: 2.9 m out and 2.6 m below the door is Travel, answered at 8 s, and 2.39 m level has arrived; below {AtDoor(2.9f, -2.6f)} answered at [{Stalls(belowDoor)}], level {AtDoor(2.39f)}");
Console.WriteLine("PASS S5 stair: on a 3.0 m door order, 2.9 m out and 2.6 m below the door has not arrived (Travel, answered at 8 s); 2.39 m out and level has.");

SurvivingChecks.Run(Check);
