using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1219 A5: no single predicate that cannot become true may freeze a Blacksite round. Every wait
// is registered in BlacksiteWaits with an owner, a predicate, a fallback and a finite bound, and
// every hold in the per-tick owners names the wait it is (or says why it is not one). The three
// sections below pin the catalogue, the record's deadline arithmetic and the source scan.

void Check(bool value, string label) { if (!value) throw new Exception(label); }

// ---------------------------------------------------------------------------
// a. The catalogue: one unique token per wait, a named owner, predicate and fallback, and a
//    finite positive bound read from the owner's own constant.
// ---------------------------------------------------------------------------
var tokens = new HashSet<string>(StringComparer.Ordinal);
Check(BlacksiteWaits.All.Length == Enum.GetValues(typeof(BlacksiteWaitKind)).Length, "BlacksiteWaits.All lists every wait kind");
foreach (var kind in BlacksiteWaits.All)
{
    string token = BlacksiteWaits.Token(kind);
    Check(token != "unknown" && tokens.Add(token), $"{kind}: token '{token}' is unknown or not unique");
    Check(BlacksiteWaits.Owner(kind) != "unknown", $"{kind}: no owner");
    Check(BlacksiteWaits.Predicate(kind) != "unknown", $"{kind}: no predicate");
    Check(BlacksiteWaits.Fallback(kind) != "unknown", $"{kind}: no fallback");
    float max = BlacksiteWaits.MaxSeconds(kind);
    Check(!float.IsNaN(max) && !float.IsInfinity(max) && max > 0f, $"{kind}: MaxSeconds {max} is not a finite positive bound");
}
Console.WriteLine($"PASS #1219 A5 catalogue: {tokens.Count} waits, each with a unique token, owner, predicate, fallback and a finite bound ("
    + string.Join(", ", BlacksiteWaits.All.Select(k => $"{BlacksiteWaits.Token(k)}={BlacksiteWaits.MaxSeconds(k):0.0}s")) + ").");

// R2 A1d (#1293): one wait. The ship's landing bound is the only clock a round may wait on; every
// other hold ends on its own event or on the progress ledger's answer, so the catalogue holds
// exactly ShipReady (DepartureVeto, ShipLadderHold and ShipLadderWait were deleted with their tags).
var waitKinds = Enum.GetValues(typeof(BlacksiteWaitKind)).Cast<BlacksiteWaitKind>().ToArray();
Check(waitKinds.Length == 1 && waitKinds[0] == BlacksiteWaitKind.ShipReady
        && BlacksiteWaits.All.Length == 1 && BlacksiteWaits.All[0] == BlacksiteWaitKind.ShipReady,
    "R2 A1d: the wait catalogue holds exactly {ShipReady}, was {" + string.Join(", ", waitKinds) + "}");
Console.WriteLine("PASS R2 A1d: the wait catalogue holds exactly {ShipReady}.");

// R2 A1d (#1293) lift-off fold: the veto that replaced DepartureVeto holds only on a term that ends on
// its own event. A living, controlled player, an attached cart, cargo on the cable and the ship FIFO's
// holder hold the lift-off; a dead or uncontrolled player, an unattached cart, an enemy and any member
// do not (the departure verdict is reached only once every unboarded member is stranded).
Check(BlacksiteLiftOffHolds.Of(BlacksiteLiftOffBody.Player, active: true) == BlacksiteLiftOffHold.Player,
    "R2 A1d fold: a living, controlled player holds the lift-off");
Check(BlacksiteLiftOffHolds.Of(BlacksiteLiftOffBody.Player, active: false) == BlacksiteLiftOffHold.None,
    "R2 A1d fold: a dead or uncontrolled player does not hold the lift-off");
Check(BlacksiteLiftOffHolds.Of(BlacksiteLiftOffBody.Cart, active: true) == BlacksiteLiftOffHold.Cart
        && BlacksiteLiftOffHolds.Of(BlacksiteLiftOffBody.Cart, active: false) == BlacksiteLiftOffHold.None,
    "R2 A1d fold: a cart holds the lift-off only while someone is attached to it");
foreach (var never in new[] { BlacksiteLiftOffBody.Enemy, BlacksiteLiftOffBody.Member })
    Check(BlacksiteLiftOffHolds.Of(never, active: true) == BlacksiteLiftOffHold.None
            && BlacksiteLiftOffHolds.Of(never, active: false) == BlacksiteLiftOffHold.None,
        $"R2 A1d fold: {never} does not hold the lift-off");
Check(BlacksiteLiftOffHolds.Rope(fifoHeld: true, playerOnRope: false, cargoOnCable: false) == BlacksiteLiftOffHold.Occupant
        && BlacksiteLiftOffHolds.Rope(false, false, cargoOnCable: true) == BlacksiteLiftOffHold.CargoOnCable
        && BlacksiteLiftOffHolds.Rope(false, playerOnRope: true, false) == BlacksiteLiftOffHold.Player
        && BlacksiteLiftOffHolds.Rope(false, false, false) == BlacksiteLiftOffHold.None,
    "R2 A1d fold: the FIFO holder, cargo on the cable and a player on the rope hold the lift-off, and an empty rope does not");
Check(BlacksiteLiftOffHolds.Label(BlacksiteLiftOffHold.Occupant | BlacksiteLiftOffHold.CargoOnCable) == "occupant|cargoOnCable"
        && BlacksiteLiftOffHolds.Label(BlacksiteLiftOffHold.None) == "none",
    "R2 A1d fold: the refusal line names the holding terms");
Console.WriteLine("PASS R2 A1d lift-off fold: a living, controlled player, an attached cart, cargo on the cable and the FIFO holder hold the lift-off; a dead or uncontrolled player, an unattached cart, an enemy and any member do not.");

// ---------------------------------------------------------------------------
// b. BlacksiteWait.Open refuses a bound that is not finite and positive, and a wait opened for its
//    own MaxSeconds is open just before its deadline and expired at it.
// ---------------------------------------------------------------------------
foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f, -1f })
{
    bool refused = false;
    try { BlacksiteWait.Open(BlacksiteWaitKind.ShipReady, 100f, bad); }
    catch (ArgumentOutOfRangeException) { refused = true; }
    Check(refused, $"BlacksiteWait.Open accepted the bound {bad}");
}
foreach (var kind in BlacksiteWaits.All)
{
    float max = BlacksiteWaits.MaxSeconds(kind);
    var wait = BlacksiteWait.Open(kind, 100f, max);
    Check(wait.IsOpen && wait.Deadline == 100f + max, $"{kind}: the deadline is the open time plus the bound");
    Check(!wait.Expired(MathF.BitDecrement(wait.Deadline)), $"{kind}: expired before its deadline");
    Check(wait.Expired(wait.Deadline), $"{kind}: not expired at its deadline");
}
Check(!default(BlacksiteWait).Expired(float.MaxValue), "no wait open never expires into a fallback");
Console.WriteLine("PASS #1219 A5 deadline: NaN, +/-Infinity, 0 and a negative bound are refused; every wait is open one tick before its deadline and expired at it.");

// ---------------------------------------------------------------------------
// c. The source scan (README.md): every hold in the per-tick owners is tagged with a registered
//    wait or says what bounds it. A listed owner that is missing fails, so a rename cannot drop a
//    scope silently.
// ---------------------------------------------------------------------------
string root = FindRepoRoot();
const string Retrieval = "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/";
static bool TickOrUpdate(string name) => name.StartsWith("Tick", StringComparison.Ordinal) || name.StartsWith("Update", StringComparison.Ordinal);
var scope = new (string File, string[] Named, bool TickAndUpdate)[]
{
    ("src/Y4NGZCompany/Escalations/_Shared/MoonEscalationState.cs", new[] { "UpdateBlacksiteExtraction" }, false),
    (Retrieval + "BlacksiteShipController.cs", new[] { "TryBeginDepartureServer" }, true),
    (Retrieval + "BlacksiteShipController.Rendezvous.cs", new[] { "RecoverCargoContainer" }, true),
    (Retrieval + "BlacksiteSoldierAI.cs", new[] { "UpdateExtractionRoute" }, false),
    (Retrieval + "BlacksiteMotionMonitor.Server.cs", new[] { "TickMember" }, false),
};
var problems = new List<string>();
var scanned = new List<string>();
foreach (var (file, named, tickAndUpdate) in scope)
{
    string path = Path.Combine(root, file);
    Check(File.Exists(path), $"scope file {file} is missing");
    string source = File.ReadAllText(path);
    string masked = LivenessScan.Mask(source);
    Check(masked.Length == source.Length, $"{file}: masking moved offsets");
    var methods = LivenessScan.Methods(masked, name => Array.IndexOf(named, name) >= 0 || (tickAndUpdate && TickOrUpdate(name)));
    foreach (string name in named)
        Check(methods.Any(m => m.Name == name), $"{file}: scoped method {name} was not found (renamed? update the scope)");
    if (tickAndUpdate)
        Check(methods.Any(m => TickOrUpdate(m.Name)), $"{file}: no Tick*/Update* method was found");
    foreach (var method in methods)
    {
        problems.AddRange(LivenessScan.Holds(file, source, masked, method, tokens));
        scanned.Add(method.Name);
    }
}
Check(problems.Count == 0, "unregistered holds:\n  " + string.Join("\n  ", problems));
Console.WriteLine($"PASS #1219 A5 scan: {scanned.Count} per-tick owner methods ({string.Join(", ", scanned)}), every hold on a predicate tagged with a registered wait or its bound.");

// The negative self-check: the scanner must flag what it exists to flag, or the pass above means
// nothing. An untagged `if (!IsGrounded) return;` inside a Tick method, a `while` on a predicate,
// an unknown wait token, an untagged `if (...) { ...; return; }` block and a tag attached to no
// detected hold are each reported; a tagged guard, a not-a-wait guard and a guard in a string or
// comment are not.
const string Snippet = """
    internal sealed class Probe
    {
        private void TickProbeServer(float now)
        {
            if (!IsGrounded) return;
            while (HookBusy) { now++; }
            if (Expired(now)) return; // wait:noSuchWait
            if (!CargoReadyForDeparture) return; // wait:shipReady
            if (PassageProven) // not-a-wait: ends when the lane's holder crosses
            {
                Log("proven");
                return;
            }
            Log($"if ({(IsGrounded ? "x" : "y")}) return;"); // if (IsGrounded) return;
            if (HookBusy) { Log("x"); return; }
            now++; // wait:shipReady
        }
        private void Unscoped() { if (!IsGrounded) return; }
    }
    """;
string snippetMasked = LivenessScan.Mask(Snippet);
var probes = LivenessScan.Methods(snippetMasked, TickOrUpdate);
Check(probes.Count == 1 && probes[0].Name == "TickProbeServer", "the self-check finds exactly its one Tick method");
var flagged = LivenessScan.Holds("probe", Snippet, snippetMasked, probes[0], tokens);
Check(flagged.Count == 5, "the self-check flags exactly five holds:\n  " + string.Join("\n  ", flagged));
Check(flagged.Any(p => p.StartsWith("probe:5:") && p.Contains("IsGrounded")), "an untagged `if (!IsGrounded) return;` is flagged with file:line");
Check(flagged.Any(p => p.StartsWith("probe:6:") && p.Contains("HookBusy")), "an untagged while on a predicate is flagged");
Check(flagged.Any(p => p.StartsWith("probe:7:") && p.Contains("noSuchWait")), "a wait tag naming an unknown token is flagged");
Check(flagged.Any(p => p.StartsWith("probe:15:") && p.Contains("HookBusy")), "an untagged `if (...) { ...; return; }` block is flagged");
Check(flagged.Any(p => p.StartsWith("probe:16:") && p.Contains("attached to no detected hold")), "a tag attached to no detected hold is flagged");
Console.WriteLine("PASS #1219 A5 self-check: the scan flags an untagged `if (!IsGrounded) return;`, an untagged predicate loop, an unknown wait token, an untagged block-form hold and a tag attached to no hold, and passes tagged guards and text in strings and comments.");

static string FindRepoRoot()
{
    foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
    {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Y4NGZCompany.slnx"))) return dir.FullName;
    }
    throw new Exception("repo root not found: no Y4NGZCompany.slnx above " + AppContext.BaseDirectory);
}
