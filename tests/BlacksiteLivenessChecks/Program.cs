using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;

// #1219 A5: no single predicate that cannot become true may freeze a Blacksite round. Every wait
// is registered in BlacksiteWaits with an owner, a predicate, a fallback and a finite bound. The
// two sections below pin the catalogue and the record's deadline arithmetic.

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
