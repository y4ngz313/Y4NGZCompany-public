using System.Linq;
using System.Reflection;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;
uint Bits(params BlacksiteBehaviour[] values) { uint bits = 0; foreach (var v in values) bits |= BlacksiteBehaviourSelector.Bit(v); return bits; }
// #1305 H (C2, D5): the brain's ONE decision rule, BlacksiteBehaviourSelector.Decide. The utility
// table, its continuity bonus, the 1.5 s Combat floor, the damage lock and the Hazard candidate are
// deleted, and so are the rows that pinned them and the transcribed legacy oracle (never re-pinned).
// What is pinned is the order the rule promises, over the same two facts the brain reads.
BlacksiteBehaviour Decide(uint available, BlacksiteThreatIntent intent, BlacksiteThreatProximity threat,
    bool carrier = false, BlacksiteThreatProximity playerAttacker = BlacksiteThreatProximity.None)
{
    bool inBand = BlacksiteBehaviourSelector.InBand(intent, threat, carrier);
    return BlacksiteBehaviourSelector.Decide(available, inBand,
        BlacksiteBehaviourSelector.Attacker(inBand, intent, playerAttacker, carrier), carrier,
        BlacksiteBehaviourSelector.Fighting(intent));
}
var engage = BlacksiteThreatIntent.Engage;
var noThreat = BlacksiteThreatProximity.None;
var inRadius = BlacksiteThreatProximity.ThreatRadius;
var inReach = BlacksiteThreatProximity.MeleeReach;
var crossings = new[] { BlacksiteBehaviour.CommittedTraversal, BlacksiteBehaviour.EntranceTraversal };

// (1) Combat in band beats every job step - a withdrawal, the objective, the
// squad order, the idle hold - and is not beaten by any of them.
foreach (var step in new[] { BlacksiteBehaviour.Withdrawal,
    BlacksiteBehaviour.ObjectiveJob, BlacksiteBehaviour.SquadOrder, BlacksiteBehaviour.IdleWithGoal })
foreach (var band in new[] { inRadius, inReach })
    Check(Decide(Bits(BlacksiteBehaviour.Combat, step), engage, band) == BlacksiteBehaviour.Combat,
        $"#1305 H: an engageable contact at {band} takes the member from {step}.");
// ...except a committed crossing: a contact merely in band does not interrupt a ride or an entrance use.
foreach (var crossing in crossings)
foreach (var band in new[] { inRadius, inReach })
    Check(Decide(Bits(BlacksiteBehaviour.Combat, crossing), engage, band) == crossing,
        $"#1305 H: a contact at {band} does not take the frame from {crossing}.");

// (2) The attacker exception (D2): an engageable player that just hit this member, himself in band,
// or a captor this member rescues, preempts the crossing. Another contact in band inside the attacker
// window is not the attacker (VerifyNet N2), and once Combat's executor refuses (its bit masked) the
// crossing takes the frame back.
foreach (var crossing in crossings)
{
    foreach (var band in new[] { inRadius, inReach })
        Check(Decide(Bits(BlacksiteBehaviour.Combat, crossing), engage, band, playerAttacker: band) == BlacksiteBehaviour.Combat,
            $"#1305 H: an attacking player at {band} preempts {crossing}.");
    Check(Decide(Bits(BlacksiteBehaviour.Combat, crossing), BlacksiteThreatIntent.Rescue, noThreat) == BlacksiteBehaviour.Combat,
        $"#1305 H: a captor rescue preempts {crossing}.");
    Check(Decide(Bits(BlacksiteBehaviour.Combat, crossing), engage, noThreat, playerAttacker: noThreat) == crossing,
        $"#1305 H: an attacker outside the band does not preempt {crossing}.");
    foreach (var band in new[] { inRadius, inReach })
        Check(Decide(Bits(BlacksiteBehaviour.Combat, crossing), engage, band, playerAttacker: noThreat) == crossing,
            $"#1305 H: another contact at {band} while the attacking player is out of band does not preempt {crossing}.");
    Check(Decide(Bits(crossing), engage, inReach, playerAttacker: inReach) == crossing,
        $"#1305 H: a refused Combat hands {crossing} back its frame.");
}

// (3) The carrier ignores out-of-band Combat: a ThreatRadius contact is not in band for the protected
// carrier (cargo leaves first), attacker or not; a contact inside melee reach is on him and he fights.
var combatJob = Bits(BlacksiteBehaviour.Combat, BlacksiteBehaviour.ObjectiveJob);
Check(Decide(combatJob, engage, inRadius, carrier: true) == BlacksiteBehaviour.ObjectiveJob,
    "#1305 H: a protected carrier keeps walking the cargo out against a ThreatRadius contact.");
Check(Decide(combatJob, engage, inRadius, carrier: true, playerAttacker: inRadius) == BlacksiteBehaviour.ObjectiveJob,
    "#1305 H: and a ThreatRadius attacker is out of band for him too.");
Check(Decide(combatJob, engage, inReach, carrier: true) == BlacksiteBehaviour.Combat,
    "#1305 H: a protected carrier with a contact inside melee reach fights.");
Check(Decide(combatJob, engage, inRadius) == BlacksiteBehaviour.Combat,
    "#1305 H: a non-carrier under a ThreatRadius contact fights rather than working the objective.");

// (4) Without an in-band contact, Withdrawal precedes Combat's memory and
// ordered convergence; the carrier's job precedes it too; the job and the idle hold follow it.
Check(Decide(Bits(BlacksiteBehaviour.Combat, BlacksiteBehaviour.Withdrawal), engage, noThreat) == BlacksiteBehaviour.Withdrawal,
    "#1305 H: with nothing in band Withdrawal precedes combat memory.");
Check(Decide(combatJob, engage, noThreat, carrier: true) == BlacksiteBehaviour.ObjectiveJob,
    "#1305 H: and so does the protected carrier's job.");
foreach (var job in new[] { BlacksiteBehaviour.ObjectiveJob, BlacksiteBehaviour.SquadOrder, BlacksiteBehaviour.IdleWithGoal })
    Check(Decide(Bits(BlacksiteBehaviour.Combat, job), engage, noThreat) == BlacksiteBehaviour.Combat,
        $"#1305 H: combat memory precedes {job}; its executor declines when nothing remains.");

// (5) Only a fighting intent is in band or offered combat memory: an Ignore (a corpse, a captor
// another member rescues), an Evade, a Withdraw or a Watch never enters Combat ahead of the
// objective, the squad order or the idle hold, at any range (VerifyLive B1: the deleted
// table scored Combat 0 for them).
foreach (var intent in new[] { BlacksiteThreatIntent.Ignore, BlacksiteThreatIntent.Evade,
    BlacksiteThreatIntent.Withdraw, BlacksiteThreatIntent.Watch })
foreach (var band in new[] { noThreat, inRadius, inReach })
foreach (var step in new[] { BlacksiteBehaviour.ObjectiveJob,
    BlacksiteBehaviour.SquadOrder, BlacksiteBehaviour.IdleWithGoal })
    Check(!BlacksiteBehaviourSelector.InBand(intent, band, false)
          && Decide(Bits(BlacksiteBehaviour.Combat, step), intent, band) == step,
        $"#1305 H: intent {intent} at {band} is not in band and does not take the member from {step}.");

// (6) The job precedes the idle hold, and the idle hold is the total last answer.
Check(Decide(Bits(BlacksiteBehaviour.ObjectiveJob, BlacksiteBehaviour.SquadOrder), engage, noThreat)
    == BlacksiteBehaviour.ObjectiveJob, "#1305 H: an interaction operator's ObjectiveJob precedes a squad order.");
Check(Decide(Bits(BlacksiteBehaviour.SquadOrder, BlacksiteBehaviour.IdleWithGoal), engage, noThreat)
    == BlacksiteBehaviour.SquadOrder, "#1305 H: the squad order precedes the idle hold.");
Check(Decide(0u, engage, noThreat) == BlacksiteBehaviour.IdleWithGoal
    && Decide(Bits(BlacksiteBehaviour.Evade, BlacksiteBehaviour.Hold, BlacksiteBehaviour.IdleWithGoal), engage, inReach)
       == BlacksiteBehaviour.IdleWithGoal,
    "#1305 H: with nothing offered the rule still supplies the idle hold; Evade and Hold are never brain answers.");

// (7) The brain's reject-and-try-next loop terminates inside CandidateCount on every mask, intent,
// band, carrier and attacker fact, executing only available, untried kinds and ending on the idle hold.
foreach (var intent in (BlacksiteThreatIntent[])Enum.GetValues(typeof(BlacksiteThreatIntent)))
foreach (var band in new[] { noThreat, inRadius, inReach })
foreach (bool carrier in new[] { false, true })
foreach (var attacker in new[] { noThreat, inRadius, inReach })
for (uint mask = 0; mask < (1U << BlacksiteBehaviourSelector.CandidateCount); mask++)
{
    uint available = mask << 1, rejected = 0;
    bool reachedFallback = false;
    for (int attempt = 0; attempt < BlacksiteBehaviourSelector.CandidateCount; attempt++)
    {
        var choice = Decide(available & ~rejected, intent, band, carrier, attacker);
        if (choice == BlacksiteBehaviour.IdleWithGoal) { reachedFallback = true; break; }
        uint bit = Bits(choice);
        Check((available & bit) != 0 && (rejected & bit) == 0, "#1305 H: only available, untried kinds execute.");
        rejected |= bit;
    }
    Check(reachedFallback, "#1305 H: every refused combination terminates on the idle hold.");
}
// #874 S6.4b, RC3 of the 2026-09-09 run. HISTORICAL REPRODUCTION, kept as a labelled contrast and
// never as a correct rule: the squad focus of BlacksiteObjectiveManifestController.Raid.cs:112-136
// at main 6b357cb, transcribed. `focus` was the MEMBER holding a Reserved/Carried non-Loot record,
// so through every objective backoff (1/3/6/12/24 s) and 30 s bench there was no focus at all and
// each member fell to SearchGoal(lead). The known objective's own position was not an input to that
// rule anywhere: 22 [UAT][Raid] search lines, visited 4 -> 31, all on the -219 storey after L5496,
// while the drive sat known and static on -205.
string LegacyFocus(bool anyKnownObjective, bool objectiveAttainable, bool liveReservation)
    => liveReservation ? "carrier" : "search";
Check(LegacyFocus(anyKnownObjective: true, objectiveAttainable: true, liveReservation: false) == "search",
    "the pre-S6.4b rule sent a squad with a known attainable objective and no live reservation to the frontier.");

BlacksiteSquadFocus Focus(bool standingDown, bool anyKnown, bool attainable, bool liveCarrier, bool liveReservation,
    bool holderInMemberWorld = true, bool standRefused = false)
    => BlacksiteSquadFocusPolicy.Resolve(standingDown, anyKnown, attainable, standRefused,
        liveCarrier, liveReservation, holderInMemberWorld, false);

// AC7. The backoff window is the case the run failed: a record exists, is attainable, and nobody
// holds it. That is the objective's own position, not a frontier seed.
Check(Focus(false, true, true, false, false).Kind == BlacksiteSquadFocusKind.Objective,
    "a known attainable objective with no live reservation anchors the squad on the objective.");
Check(Focus(false, true, true, false, false).Anchor == "objective",
    "the objective anchor prints the event=focus vocabulary.");
Check(Focus(false, true, true, false, true).Kind == BlacksiteSquadFocusKind.Carrier,
    "a live reservation anchors the squad on the reserved operator.");
Check(Focus(false, true, true, true, false).Kind == BlacksiteSquadFocusKind.Carrier
    && Focus(false, true, true, true, false).Anchor == "carrier",
    "a live carrier anchors the squad on the carrier.");
Check(Focus(false, false, false, false, false).Kind == BlacksiteSquadFocusKind.Search,
    "with no non-Loot record at all the squad searches.");
Check(Focus(false, true, false, false, false).Kind == BlacksiteSquadFocusKind.Search
    && Focus(false, true, false, false, false).Anchor == "search",
    "an objective that is only Unavailable or Extracted releases the squad back to the frontier.");
Check(Focus(true, true, true, false, false).Kind == BlacksiteSquadFocusKind.None
    && Focus(true, true, true, false, false).Anchor == "none",
    "a returning or withdrawing member has no squad anchor.");

// #1233 S3 (rule 2): the holder's world is the only world term left. A live carrier is the anchor in
// any world, because the objective moves with it; a reserved operator in the other world is still
// walking TO the objective, so the record is the anchor until the operator enters this world.
Check(Focus(false, true, true, true, false, holderInMemberWorld: false).Kind == BlacksiteSquadFocusKind.Carrier,
    "a live carrier in the other world is still the squad's anchor.");
Check(Focus(false, true, true, false, true, holderInMemberWorld: false).Kind == BlacksiteSquadFocusKind.Objective,
    "a reserved operator in the other world leaves the squad anchored on the record it is walking to.");

// The phase test is a phase test. S6.5a re-arms an exhausted mission objective to Available
// instead of setting it Unavailable, and the anchor must survive that without a single edit here.
foreach (var attainable in new[] { BlacksiteObjectivePhase.Available, BlacksiteObjectivePhase.Reserved, BlacksiteObjectivePhase.Carried })
    Check(BlacksiteSquadFocusPolicy.Attainable(attainable) && BlacksiteSquadFocusPolicy.Rank(attainable) > 0,
        $"{attainable} is an attainable objective phase.");
foreach (var finished in new[] { BlacksiteObjectivePhase.Loaded, BlacksiteObjectivePhase.Extracted, BlacksiteObjectivePhase.Unavailable, BlacksiteObjectivePhase.Staged })
    Check(!BlacksiteSquadFocusPolicy.Attainable(finished) && BlacksiteSquadFocusPolicy.Rank(finished) == 0,
        $"{finished} is not an attainable objective phase.");
Check(BlacksiteSquadFocusPolicy.Rank(BlacksiteObjectivePhase.Carried) > BlacksiteSquadFocusPolicy.Rank(BlacksiteObjectivePhase.Reserved)
    && BlacksiteSquadFocusPolicy.Rank(BlacksiteObjectivePhase.Reserved) > BlacksiteSquadFocusPolicy.Rank(BlacksiteObjectivePhase.Available),
    "the anchor follows the most advanced attempt on the board.");

// The frontier's objective term. With weight one the score is the whole leader -> node ->
// objective path length, so of two nodes the same distance away the one that shortens the trip to
// the objective wins, and an equal-detour pair is left to the plain distance.
float near = BlacksiteSquadFocusPolicy.SearchScore(10f, 4f, true);
float far = BlacksiteSquadFocusPolicy.SearchScore(10f, 40f, true);
Check(near < far, "with an objective known the candidate closer to it wins an equal-distance pair.");
Check(Math.Abs(near - 14f) < .0001f, "the objective term has weight one, so the score is the whole detour length.");
Check(BlacksiteSquadFocusPolicy.SearchScore(10f, 40f, false) == 10f,
    "with nothing known the score is the plain distance the frontier has always used.");

// #874 S8.1. The last metres to a door (#1305 G2: the leg's hand-off, BlacksiteInteractionCoordinator.TickLeg).
// The 2026-09-09 run 1 handed the member from the ground-route walker to the entrance owner at
// CanBeginEntrance's 4.5 m but armed the threshold hold only inside EntranceThresholdCloseDistance
// 3.0 m; members 0, 2 and 3 stood in the 3.74 to 4.40 m band nobody owned for 250 s, restarting the
// same transition every 0.46 s, and nothing counted the failures. The hand-off is now one number.
Check(Math.Abs(BlacksiteArrivalPolicy.EntranceHandoffDistance - 3f) < .0001f,
    "the hand-off to the entrance owner is the tighter of the two numbers that used to bracket the dead band.");
Check(BlacksiteCombatPolicy.CanBeginEntrance(2.99f, 0f),
    "a member inside the hand-off is the entrance owner's.");
foreach (float band in new[] { 3.01f, 3.74f, 3.8f, 4.4f, 4.5f })
    Check(!BlacksiteCombatPolicy.CanBeginEntrance(band, 0f),
        $"{band:0.00} m is the ground-route walker's, not the entrance owner's: the band between 3.0 and 4.5 m is nobody's no more.");
Check(BlacksiteCombatPolicy.CanBeginEntrance(1f, 2.5f) && !BlacksiteCombatPolicy.CanBeginEntrance(1f, 2.51f),
    "the vertical term of the hand-off is unchanged.");

// #874 N6: the up-front door weighs the objective. Vow (seed 86393907): the cart sat in a pocket only
// the fire exit walks to, and the squad kept the main door for the whole round.
Check(BlacksiteEntrancePolicy.PrefersObjectiveDoor(mainUsable: true, mainReachesObjective: false, alternateReachesObjective: true),
    "a door that reaches the objective replaces a main door that cannot (the Vow pocket).");
Check(!BlacksiteEntrancePolicy.PrefersObjectiveDoor(mainUsable: true, mainReachesObjective: true, alternateReachesObjective: true),
    "the main door the landing proved is kept whenever it reaches the objective, however near another door is.");
Check(!BlacksiteEntrancePolicy.PrefersObjectiveDoor(mainUsable: true, mainReachesObjective: false, alternateReachesObjective: false),
    "a door that does not reach the objective never replaces a usable main door.");
Check(BlacksiteEntrancePolicy.PrefersObjectiveDoor(mainUsable: false, mainReachesObjective: false, alternateReachesObjective: true),
    "with the main endpoint refused (#1150), the door that reaches the objective is preferred over the nearest one.");

// #874 S11 U2 (I8). RegroupOutnumbered is unchanged and still holds its own three rows in
// BlacksiteTierTwoThreeRegression. What was dead is the tally that feeds it: the loop in
// BlacksiteSoldierAI.UpdateRaidWithdrawal iterated RoundManager.SpawnedEnemies only, so a two-man
// element facing three players counted zero threats and never broke contact. The tally is now a
// rule here, and the two members of that rule are pinned together.
Check(BlacksiteRaidPolicy.RegroupThreats(0, 2) == 2,
    "two living players seen inside the threat radius are two threats: they were counted as none, which is I8.");
Check(BlacksiteRaidPolicy.RegroupOutnumbered(BlacksiteRaidPolicy.RegroupThreats(0, 2), 1, true),
    "an isolated raider with two players on it and no enemies at all breaks contact for regroup - the one situation the rule was written for.");
Check(BlacksiteRaidPolicy.RegroupOutnumbered(BlacksiteRaidPolicy.RegroupThreats(1, 2), 2, true),
    "and a mixed count of one enemy and two players outnumbers a pair.");
Check(!BlacksiteRaidPolicy.RegroupOutnumbered(BlacksiteRaidPolicy.RegroupThreats(0, 2), 4, true),
    "while two players do not scatter a four-member group: the counted total still meets the unchanged policy, not a new one.");
Check(!BlacksiteRaidPolicy.RegroupOutnumbered(BlacksiteRaidPolicy.RegroupThreats(0, 1), 1, true),
    "and one player is never an outnumbering: the >= 2 floor is unchanged.");
Check(!BlacksiteRaidPolicy.RegroupOutnumbered(BlacksiteRaidPolicy.RegroupThreats(1, 2), 1, false),
    "unseen threats still cannot trigger an omniscient retreat.");
Check(Math.Abs(BlacksiteRaidPolicy.RegroupThreatRange - 18f) < 1e-4f
    && BlacksiteRaidPolicy.RegroupThreatRange > BlacksiteRaidPolicy.RegroupAllyRange,
    "players are counted at the same 18 m the enemy half already used - no second radius - and the 14 m support radius is unchanged and tighter.");

// #947 S12 U2. The reposition ladder, Unity-free. Run 2 of the 2026-09-10 Deluge raid held members
// at a constant 9.3 to 10.7 m from a Giant Sapsucker for tens of seconds (stallOwner=hold:combat-action
// x992, movedMetresLast5s=0.00 on 43 % of combat decisions) because RepositionReason returned None
// for the whole 3.5-14 m band while every round in every magazine was landing on a rock.
// #1219 F2: called directly. The degrading-reflection lookup on an exact five-argument signature
// broke when the ladder gained its optional strafe-cadence argument; the ladder it pins is linked
// source, so there is no unchanged tree left to degrade against.
string Reposition(float distance, bool visible, float blockedLane, int roundsWithoutEffect)
    => BlacksiteCombatPolicy.RepositionReason(distance, visible, blockedLane, roundsWithoutEffect).ToString();
int magazine = BlacksiteCombatPolicy.NoEffectRounds;

Check(Reposition(9.3f, true, 0f, magazine) == "NoEffect",
    "a contact 9.3 m away in plain sight that has absorbed a whole magazine with no enemy impact must move, not hold.");
Check(Reposition(9.3f, true, 0f, magazine - 1) == "None",
    "and the rule is a whole magazine: one round short of it still holds the firing stance.");
// The four existing reasons keep their exact meaning: NoEffect is appended to the end of the ladder
// and is only reachable when nothing more specific applies.
Check(Reposition(3.4f, true, 0f, magazine) == "TooClose", "the 3.5 m band floor still outranks the magazine rule.");
Check(Reposition(14.1f, true, 0f, magazine) == "OutOfRange", "the 14 m band ceiling still outranks it.");
Check(Reposition(9.3f, false, 0f, magazine) == "LostSight", "a lost sightline still outranks it.");
Check(Reposition(9.3f, true, 1f, magazine) == "BlockedLane", "a friendly in the lane still outranks it, and explains the misses.");
// #948 S12 U3: the three Unity-free numbers the sapsucker avoidance is built on. Degrading
// reflection in the same style as the S7.2 block above: against the unchanged tree the three
// constants do not exist yet, so each case below fails as a MISSING BUDGET rather than as a
// compile error, which is what makes this a reproduction of the run-2 defect and not a rewrite.
//
// Run 2 (2026-09-10, Deluge): one Giant Sapsucker killed 7 of 12 soldiers across two deployments
// and the landing search put the ship 4.3 m from its nest (log line 53272). Vanilla marks a threat
// as an egg thief at less than 3 m from an egg (GiantKiwiAI.cs:574) and gives up on a threat it
// cannot see after 4 s (GiantKiwiAI.cs:1970). Those two vanilla numbers are the only measurements
// here; everything else is a budget derived from them.
const float VanillaEggThiefTrigger = 3f;      // GiantKiwiAI.cs:574, the < 3 m egg-thief mark.
const float VanillaThreatGiveUpSeconds = 4f;  // GiantKiwiAI.cs:1970, timeSinceSeeingThreat > 4.
var hazardPolicy = typeof(BlacksiteHazardPolicy);
float HazardConstant(string name)
{
    var field = hazardPolicy.GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
    return field != null && field.IsLiteral ? (float)field.GetRawConstantValue() : float.NaN;
}
float HazardCall(string name, params object[] args)
{
    var method = hazardPolicy.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
    return method != null ? (float)method.Invoke(null, args) : float.NaN;
}

float eggFootprint = HazardConstant("EggFootprintRadius");
Check(!float.IsNaN(eggFootprint),
    "#948 S12 U3: BlacksiteHazardPolicy must declare EggFootprintRadius - the radius a soldier keeps "
    + "from a sapsucker egg. Run 2 had no egg awareness at all: KiwiBabyItem appears nowhere in src/.");
Check(eggFootprint > VanillaEggThiefTrigger,
    $"#948 S12 U3: the avoid radius must EXCEED the vanilla {VanillaEggThiefTrigger:0.0} m egg-thief trigger "
    + $"(GiantKiwiAI.cs:574), or a soldier standing exactly on the edge is already marked: "
    + $"EggFootprintRadius={eggFootprint:0.00}m.");
Check(Math.Abs(eggFootprint - (VanillaEggThiefTrigger + BlacksiteArrivalPolicy.MinDestinationChange)) < 1e-4f,
    $"#948 S12 U3: the margin above the trigger is exactly one goal quantum, so the record cannot flicker "
    + $"with the navigator's own destination hysteresis: expected {VanillaEggThiefTrigger:0.0} + "
    + $"MinDestinationChange {BlacksiteArrivalPolicy.MinDestinationChange:0.00} = "
    + $"{VanillaEggThiefTrigger + BlacksiteArrivalPolicy.MinDestinationChange:0.00}m, got {eggFootprint:0.00}m.");
Check(eggFootprint >= VanillaEggThiefTrigger + BlacksiteArrivalPolicy.MinDestinationChange,
    "#948 S12 U3: and it is never tighter than that sum, which is the assertion the unit brief names.");

float latch = HazardConstant("HostileLatchSeconds");
Check(!float.IsNaN(latch),
    "#948 S12 U3: BlacksiteHazardPolicy must declare HostileLatchSeconds - how long a sapsucker that "
    + "has committed to a soldier stays a threat to fight rather than a hazard to walk around.");
Check(latch >= VanillaThreatGiveUpSeconds * 3f,
    $"#948 S12 U3: and it must cover three whole vanilla give-up windows, because the bird's state-2 "
    + $"chase re-acquires inside one: HostileLatchSeconds={latch:0.0}s, "
    + $"3 x {VanillaThreatGiveUpSeconds:0.0}s = {VanillaThreatGiveUpSeconds * 3f:0.0}s.");
Check(Math.Abs(latch - 12f) < 1e-4f,
    $"#948 S12 U3: 12 s is exactly those three windows and nothing more; a longer latch keeps a squad "
    + $"fighting a bird that has already left: HostileLatchSeconds={latch:0.0}s.");

// The nest footprint the landing search and the navigator both measure from. The ring the search
// actually refuses (nest footprint + BlacksiteDeploymentPolicy.GuardLeash) is asserted in
// KiwiAvoidanceChecks instead: BlacksiteDeploymentPolicy takes a UnityEngine reference, which this
// project deliberately does not have.
//
// The vanilla nest radius (GiantKiwiAI.protectNestRadius = 7) is the usual footprint; the egg
// radius is the floor under it, so a mod that shrinks protectNestRadius cannot shrink the ring
// below what an egg alone already earns.
foreach (float protectNest in new[] { 0f, 2f, eggFootprint, 7f, 20f })
    Check(HazardCall("NestFootprintRadius", protectNest) >= eggFootprint - 1e-4f,
        $"#948 S12 U3: a nest footprint is never tighter than one egg footprint: protectNestRadius="
        + $"{protectNest:0.0}m, NestFootprintRadius={HazardCall("NestFootprintRadius", protectNest):0.00}m.");
Check(Math.Abs(HazardCall("NestFootprintRadius", 7f) - 7f) < 1e-4f,
    "#948 S12 U3: and at the shipped protectNestRadius 7 m the footprint is that radius exactly, not a widened one.");

// The slime side of the shared footprint type is untouched: every S7.4 budget still reads the same.
// #1305 H (C3): the speed-scaled warning band (WarningSeconds, WarningRadius) went with the hold.
Check(Math.Abs(BlacksiteHazardPolicy.RayRadius - .7f) < 1e-4f
    && Math.Abs(BlacksiteHazardPolicy.FootprintMargin - .35f) < 1e-4f
    && Math.Abs(BlacksiteHazardPolicy.RouteSampleMetres - .5f) < 1e-4f
    && Math.Abs(BlacksiteHazardPolicy.MinimumWarningRadius - 3.2f) < 1e-4f,
    "#948 S12 U3: generalising the footprint must not move one S7.4 slime budget.");

// #964 S14 U2: the witness wiring's two Unity-free surfaces.
//
// (1) The manifest's own break cause. BlacksiteObjectiveManifestController.Drop, DropCarrier and
// CleanupServer end custody for reasons that belong to the BOARD, not to the witness: a mid-round
// contract change, a mission cleanup, a record taken off a carrier the board no longer trusts. It is
// never DECIDED: Cleanup is only ever passed in by a caller.
Check(BlacksiteCustodyPolicy.BreakToken(BlacksiteCustodyBreak.Cleanup) == "cleanup",
    "#964 S14 U2: a manifest-originated break has its own token on the [UAT][Custody] event=broken line.");
// #1293 R2: custody ends only on a real event - his death, a knockdown (when the setting frees him),
// the escort's death or stun. With none of them true nothing else can break it: the leash and the
// escort's combat are not inputs any more.
foreach (bool witnessDead in new[] { false, true })
    foreach (bool knocked in new[] { false, true })
        foreach (bool breakOnKnockdown in new[] { false, true })
            foreach (bool escortAlive in new[] { false, true })
                foreach (bool stunned in new[] { false, true })
                {
                    BlacksiteCustodyBreak decided = BlacksiteCustodyPolicy.Decide(escortAlive, stunned,
                        knocked, witnessDead, breakOnKnockdown);
                    Check(decided != BlacksiteCustodyBreak.Cleanup,
                        "#964 S14 U2: Decide never returns Cleanup; the manifest passes it, the policy never chooses it.");
                    bool realEvent = witnessDead || (knocked && breakOnKnockdown) || !escortAlive || stunned;
                    Check((decided != BlacksiteCustodyBreak.None) == realEvent,
                        $"#1293 R2: custody breaks exactly on a real event (dead={witnessDead}, knocked={knocked}/{breakOnKnockdown}, "
                        + $"escortAlive={escortAlive}, stunned={stunned}), decided {decided}.");
                }

// (2) The escort's approach contract while he is marching the witness to the ship's boarding
// point (BlacksiteObjectiveManifestController.Jobs.cs CustodyProfile). The literals live in a
// Unity-bound file, so BlacksiteDutyChecks reads them off the real type in the native fixture and
// checks them against exactly this arithmetic; what is pinned here is the arithmetic itself.
// The reach IS U1's fixed CustodyTakeDistance, so the duty board and custody carry one number for
// "close enough" instead of two that can disagree. The stop pays the two budgets every other
// profile in that file pays: SettleSlack, because a NavMeshAgent with autoBraking settles anywhere
// inside its stopping distance, and ProfileReachMargin, because the issued destination is itself a
// sampled navigation point. It is the shape of BlacksitePlayerResponseStopDistance, one gate down.
float custodyReach = BlacksiteCustodySettings.CustodyTakeDistance;
float custodyStop = custodyReach - BlacksiteArrivalPolicy.SettleSlack - BlacksiteArrivalPolicy.ProfileReachMargin;
Check(Math.Abs(custodyStop - .9f) < 1e-4f,
    $"#964 S14 U2: the custody stop is 1.20 - 0.20 - 0.10 = 0.90 m, was {custodyStop:0.00} m.");
Check(custodyStop + BlacksiteArrivalPolicy.SettleSlack < custodyReach,
    $"#964 S14 U2: a settled escort stands inside the custody gate rather than on its boundary: "
    + $"{custodyStop + BlacksiteArrivalPolicy.SettleSlack:0.00} m < {custodyReach:0.00} m.");

// #990 S16 D3: idle with intent. #957 made Coverage, Frontier, Blocked and Observe holds that
// issue no destination, and the 2026-09-12 Whistleblower run showed what that is worth to a squad
// whose route planner has no committed route: the planner failed its first and only plan at
// t=105.67, never produced an `event=planned` line again, and all four raiders idled through
// Coverage/Observe/Frontier/Blocked for a 35 s stretch in which none of them moved a metre. With
// no route, the two choices that already mean "nothing for me here" walk instead of holding.
Check(BlacksiteIdlePolicy.IssuesRoutelessDestination(BlacksiteIdleGoal.Frontier, false),
    "#990: a routeless idle Frontier issues a destination instead of a held sweep");
Check(BlacksiteIdlePolicy.IssuesRoutelessDestination(BlacksiteIdleGoal.Blocked, false),
    "#990: a routeless idle Blocked issues a destination instead of a held sweep");
Check(!BlacksiteIdlePolicy.IssuesRoutelessDestination(BlacksiteIdleGoal.Frontier, true)
    && !BlacksiteIdlePolicy.IssuesRoutelessDestination(BlacksiteIdleGoal.Blocked, true),
    "#990: with a committed route the #957 hold is unchanged, because the squad already has somewhere to be");
// Integration: renamed from `held` to `heldGoal`. #988 B3's order-arbitration block below declares
// a top-level `string held`, and C# forbids an inner-scope declaration of a name an enclosing scope
// uses anywhere in the file's top-level statements. Rows and assertions are otherwise unchanged.
foreach (var heldGoal in new[] { BlacksiteIdleGoal.Coverage, BlacksiteIdleGoal.Observe })
    Check(!BlacksiteIdlePolicy.IssuesRoutelessDestination(heldGoal, false)
        && !BlacksiteIdlePolicy.IssuesRoutelessDestination(heldGoal, true),
        $"#990: {heldGoal} is deliberate observation and stays a held sweep with or without a route");
foreach (var stepping in new[] { BlacksiteIdleGoal.Lane, BlacksiteIdleGoal.Patrol })
    Check(!BlacksiteIdlePolicy.IssuesRoutelessDestination(stepping, false),
        $"#990: {stepping} already steps under #957 and is not routed through the routeless rule twice");

// #988 B3. An alert about a monster is an ORDER, and a member that has just been hit cannot go
// back to sweeping rooms. Degrading reflection, same contract as the S7.2 block above: against the
// unchanged tree the three policy members below do not exist, the legacy fallbacks describe what
// that tree actually did, and every row fails as a wrong OUTCOME rather than as a compile error.
var combatPolicyType = typeof(BlacksiteCombatPolicy);
MethodInfo alertOrders = combatPolicyType.GetMethod("MonsterAlertOrders",
    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
    null, new[] { typeof(float), typeof(float) }, null);
float PolicyConstant(string name, float fallback)
{ var field = combatPolicyType.GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); return field == null ? fallback : (float)field.GetValue(null); }
// The tree before #988 had no MonsterAlertOrders: an alert about a monster raised knowledge and was
// never an instruction, so the fallback answers false.
bool Orders(float contactToReporter, float contactToMember)
    => alertOrders == null ? false : (bool)alertOrders.Invoke(null, new object[] { contactToReporter, contactToMember });
float orderRadius = PolicyConstant("MonsterAlertOrderRadius", -1f);
float orderSeconds = PolicyConstant("MonsterAlertOrderSeconds", -1f);
float withdrawalClear = PolicyConstant("WithdrawalContactClearRange", -1f);

// The 2026-09-12 run. Member 5 saw the crawler at 2.46 m; the alert reached members 1, 2 and 3 at
// 18 to 20 m. Members 2 and 3 answered `respondedAt=none` and engaged 15 s later.
Check(Orders(2.46f, 18f),
    "#988 B3: a raider 18 m from a contact a squadmate is fighting is ordered onto it, not merely told about it.");
Check(Orders(2.46f, 19.5f) == (19.5f <= orderRadius),
    "#988 B3: the recipient radius is the order's own, and it is what decides 19.5 m.");
Check(!Orders(2.46f, orderRadius + 1f),
    "#988 B3: a raider outside the order radius is still only informed.");
Check(!Orders(BlacksiteCombatPolicy.ThreatRadius + 1f, 5f),
    "#988 B3: a reporter that is not itself in the fight raises knowledge, never an order.");
Check(Orders(BlacksiteCombatPolicy.ThreatRadius, 0f),
    "#988 B3: a reporter exactly on the threat radius is in the fight.");
Check(orderRadius > BlacksiteCombatPolicy.ThreatRadius,
    $"#988 B3: the order reaches squadmates outside the reporter's own threat radius, which is the point of ordering them in: "
    + $"radius={orderRadius:0.0} m, threat={BlacksiteCombatPolicy.ThreatRadius:0.0} m.");
Check(orderSeconds > BlacksiteBatonPolicy.DrawSeconds && orderSeconds < 15f,
    $"#988 B3: one report holds the order long enough to walk in and draw, and not for the rest of the mission: {orderSeconds:0.0} s.");
Check(Math.Abs(withdrawalClear - BlacksiteCombatPolicy.ThreatRadius) < 1e-4f,
    $"#988 B5: a withdrawal is deferred by exactly the contacts combat is fighting: clear={withdrawalClear:0.0} m, threat={BlacksiteCombatPolicy.ThreatRadius:0.0} m.");

// #988 round 2, SHOULD-FIX 3: an order ARBITRATES. Two reporters fighting two monsters used to
// make a third raider oscillate X/Y/X every think, because the last writer won. Degrading
// reflection as above: without the predicate the legacy answer is "always replace", which is the
// defect, and the alternating sequence below fails as a wrong OUTCOME.
MethodInfo orderReplaces = combatPolicyType.GetMethod("MonsterAlertOrderReplaces",
    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
    null, new[] { typeof(float), typeof(float) }, null);
bool Replaces(float heldRange, float rivalRange)
    => orderReplaces == null || (bool)orderReplaces.Invoke(null, new object[] { heldRange, rivalRange });
float swapMargin = PolicyConstant("MonsterAlertOrderSwapMargin", -1f);
// The oscillation: monster X at 9 m and monster Y at 10 m, reported alternately every think.
string held = "none";
var walked = new List<string>();
for (int think = 0; think < 8; think++)
{
    string rival = think % 2 == 0 ? "X" : "Y";
    float rivalRange = rival == "X" ? 9f : 10f;
    float heldRange = held == "X" ? 9f : held == "Y" ? 10f : float.PositiveInfinity;
    if (held == "none" || (rival != held && Replaces(heldRange, rivalRange))) held = rival;
    walked.Add(held);
}
Check(walked.Distinct().Count() == 1 && walked[0] == "X",
    $"#988 B3: two reporters one metre apart do not make a third raider walk X/Y/X - it keeps the order it took: {string.Join("", walked)}.");
// But a genuinely nearer contact does take the member: one whole lane step closer is the test.
Check(Replaces(9f, 9f - swapMargin),
    $"#988 B3: a contact a whole lane step ({swapMargin:0.00} m) nearer than the held one does replace the order.");
Check(!Replaces(9f, 9f - swapMargin + .01f),
    "#988 B3: and a centimetre short of that does not, so the swap is a threshold and not a race.");
Check(swapMargin > 0f && Math.Abs(swapMargin - BlacksiteCombatPolicy.LaneSeparation(BlacksiteCombatPolicy.BatonLaneSpacingDegrees)) < 1e-4f,
    $"#988 B3: the margin is the melee lane separation the member is being ordered onto, not a chosen number: {swapMargin:0.00} m.");
Check(BlacksiteCombatPolicy.MonsterAlertOrderCooldownSeconds > 0f
      && BlacksiteCombatPolicy.MonsterAlertOrderCooldownSeconds <= BlacksiteCombatPolicy.MonsterAlertOrderSeconds,
    "#988 B3: the per-recipient order throttle is shorter than the order it throttles.");

// #1305 J3 (R32): an ordered contact the member cannot see gets ONE approach. Members ordered onto a
// contact behind a wall stood at the wall facing it, re-ordered every pass, and others joined them.
Check(BlacksiteCombatPolicy.MonsterAlertOrderYields(BlacksiteFireReadiness.ApproachBlocked, false),
    "#1305 J3 (d): an ordered approach refused for its geometry (ApproachBlocked) yields the order.");
Check(BlacksiteCombatPolicy.MonsterAlertOrderYields(BlacksiteFireReadiness.HoldingLane, false),
    "#1305 J3 (d): an ordered member holding at the lane ring without sight yields the order.");
Check(!BlacksiteCombatPolicy.MonsterAlertOrderYields(BlacksiteFireReadiness.Repositioning, false),
    "#1305 J3 (d): an ordered member still walking its approach keeps the order.");
Check(BlacksiteCombatPolicy.MonsterAlertOrderYields(BlacksiteFireReadiness.Repositioning, true),
    "#1305 J3 (d): an ordered member standing on its approach goal still unseen yields the order.");
foreach (var notYet in new[] { BlacksiteFireReadiness.HandsBusy, BlacksiteFireReadiness.PoseMissing, BlacksiteFireReadiness.NoTarget })
    Check(!BlacksiteCombatPolicy.MonsterAlertOrderYields(notYet, false),
        $"#1305 J3 (d): an ordered member that cannot act yet ({notYet}) keeps the order.");

// #1011 A3, observed failure O3 of the 2026-09-12 run. A snare flea clung to member 2 and killed it
// at t=414.64 while three melee members stood inside reach: the cling is modelled as a capture for
// up to 300 s, one connected baton hit ends it, and NO decision produced the hit because nothing on
// the soldier side ever asked whether a squadmate was captured. Member 1 held ApproachBlocked, member
// 3 reported LostSight through the victim's own body on 60 of its 76 verdicts, and the backup
// riflemen put 24 rounds into a 1 HP enemy riding a squadmate's head.
//
// #1305 H (C2, D5): the rescue score, the Hazard trade and the transcribed-oracle rows went with the
// table and the Hazard candidate. What stays is the production radius rule and the rule row below.
MethodInfo rescueTakesCall = combatPolicyType.GetMethod("RescueTakesPriority",
    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
    new[] { typeof(float), typeof(float) }, null);
FieldInfo rescueRadiusField = combatPolicyType.GetField("RescueRadius",
    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
float rescueRadius = rescueRadiusField != null && rescueRadiusField.IsLiteral
    ? (float)rescueRadiusField.GetRawConstantValue() : float.NaN;
// The unchanged tree: no squadmate was ever worth walking to, at any distance.
bool RescueTakesPriority(float allyDistance)
    => rescueTakesCall != null && (bool)rescueTakesCall.Invoke(null, new object[] { allyDistance, rescueRadius });

Check(!float.IsNaN(rescueRadius),
    "#1011 A3: BlacksiteCombatPolicy must declare RescueRadius - how far a captured squadmate may be "
    + "and still be this member's business. The unchanged tree has no such question.");
Check(Math.Abs(rescueRadius - 12f) < 1e-4f && Math.Abs(rescueRadius - BlacksiteCombatPolicy.ThreatRadius) < 1e-4f,
    $"#1011 A3: and it is ThreatRadius exactly - 12 m, the same band every other threat consumer uses: {rescueRadius:0.00} m.");

// (a) Target preference. The captured ally at 6 m and the one at 15 m, which is the acceptance pair.
Check(RescueTakesPriority(6f),
    "#1011 A3 (O3): a squadmate held by a monster 6 m away makes its captor this member's preferred target. "
    + "Three melee members stood inside that distance while member 2 was eaten at t=414.64.");
Check(!RescueTakesPriority(15f),
    "#1011 A3: a captured squadmate 15 m away is outside the band and produces no preference at all - "
    + "the captor there is an ordinary contact, answered the ordinary way.");
Check(RescueTakesPriority(rescueRadius),
    "#1011 A3: the bound is inclusive - a victim standing exactly on the radius is rescued.");
Check(!RescueTakesPriority(rescueRadius + .01f),
    "#1011 A3: and one centimetre past it is not, so the radius is a threshold rather than a race.");
Check(!RescueTakesPriority(-1f),
    "#1011 A3: a caller that has measured nothing is refused rather than read as a victim on top of this member.");

// (b) #1305 H (C2): a rescue is in band wherever its captor is, so it takes the member from its
// squad order, a withdrawal and the carrier's job (and, row (2) above, a crossing).
foreach (var job in new[] { BlacksiteBehaviour.SquadOrder, BlacksiteBehaviour.Withdrawal,
    BlacksiteBehaviour.ObjectiveJob })
    Check(Decide(Bits(BlacksiteBehaviour.Combat, job), BlacksiteThreatIntent.Rescue, noThreat, carrier: true)
          == BlacksiteBehaviour.Combat,
        $"#1011 A3 (O3) / #1305 H: with a squadmate captured nearby the rescuer fights instead of {job}.");

// #1019 S5 (design note S2): two contacts whose table row answers a non-fighting intent, so the
// rule never enters Combat for them (#1305 H: not in band).
{
    var band = BlacksiteThreatProximity.MeleeReach;
    // A butler that has LEFT state 2 is weapons-excluded again, which every acquisition reader
    // already refuses.
    var coldButler = new BlacksiteThreatClass(BlacksiteBodyProfile.Humanoid, .4f, 2f, 0f,
        weaponsExcluded: true, reactionRange: 0f, reactionConeDegrees: 0f, reactionIsWatch: false,
        support: BlacksiteMonsterSupportLevel.ExplicitStateAdapter);
    var neutral = new BlacksiteSquadContext(false, false, false, false, false);
    var butlerResponse = BlacksiteThreatResponsePolicy.Decide(
        in coldButler, BlacksiteThreatState.Idle, BlacksiteEngagementRole.Melee, band, in neutral);
    Check(butlerResponse.Intent == BlacksiteThreatIntent.Ignore
          && !BlacksiteBehaviourSelector.InBand(butlerResponse.Intent, band, false),
        $"#1019 S5 (b): a butler that left state 2 is Ignore and never in band: {butlerResponse.Intent}.");
    // A WITHDRAWING member with an acquired target outside its threat band leaves.
    var ordinary = new BlacksiteThreatClass(BlacksiteBodyProfile.Humanoid, .4f, 2f, 0f,
        weaponsExcluded: false, reactionRange: 0f, reactionConeDegrees: 0f, reactionIsWatch: false,
        support: BlacksiteMonsterSupportLevel.Unsupported);
    var leaving = new BlacksiteSquadContext(false, false, false, false, true);
    var withdrawResponse = BlacksiteThreatResponsePolicy.Decide(
        in ordinary, BlacksiteThreatState.Chasing, BlacksiteEngagementRole.Melee,
        BlacksiteThreatProximity.None, in leaving);
    Check(withdrawResponse.Intent == BlacksiteThreatIntent.Withdraw,
        $"#1019 S5 (c): a withdrawing member with a distant acquired target withdraws: {withdrawResponse.Intent}.");
}

// #874 P-S2: follow is continuous. A carrier holds 5 s then walks 15 s, three times; an
// escort follows a slot 3 m behind it. Under the Follow contract the escort's goal is re-derived
// every 0.45 s path refresh from the anchor's sampled speed and heading, its leg leads that goal
// while the anchor moves, and it is paced to the anchor inside the band. #1271 S2: its arrival is
// the production Classify of its own goal, like every member's, over the sample's one-second speed
// window - pacing and the lead, not an anchor band, keep it from arriving while the anchor walks.
// The REPRODUCTION is the 2026-09-23 R3 shape (log 66167-69063): a slot re-sampled every 2 s and
// walked to an ordinary stop - member 1 printed 28 arrivals in 72 s.
{
    const float dt = .05f, refresh = .45f, sample = .1f, slotBehind = 3f, carrierSpeed = 3f, role = 4.8f;
    float stop = BlacksiteArrivalPolicy.DefaultStoppingDistance, band = BlacksiteMotionPolicy.FollowBandMetres;
    // Carrier position along its route at time t: holds [0,5), walks [5,20), and so on.
    float Carrier(float t)
    {
        float x = 0f;
        for (float start = 0f; start < t; start += 20f)
            x += carrierSpeed * Math.Min(15f, Math.Max(0f, t - start - 5f));
        return x;
    }
    bool CarrierWalking(float t) => t % 20f >= 5f;

    // The Follow contract.
    float me = -slotBehind, anchorSpeed = 0f, anchorAt = Carrier(0f), sampledAt = 0f, leg = me, nextRefresh = 0f;
    bool wasArrived = false, stoodWhileWalking = false;
    int[] arrivalsPerStop = new int[3]; int arrivalsWhileWalking = 0;
    // The body over the trailing second, which is what BlacksiteMotionSample.Speed measures.
    var window = new Queue<float>();
    int windowSteps = (int)Math.Round(1f / dt);
    for (float t = 0f; t < 60f; t += dt)
    {
        float anchor = Carrier(t);
        if (t - sampledAt >= sample)
        {
            anchorSpeed = BlacksiteMotionPolicy.SmoothAnchorSpeed(anchorSpeed, Math.Abs(anchor - anchorAt) / (t - sampledAt), t - sampledAt);
            anchorAt = anchor; sampledAt = t;
        }
        bool anchorMoving = BlacksiteMotionPolicy.AnchorMoving(anchorSpeed);
        float goal = anchor - slotBehind;
        if (t >= nextRefresh)
        {
            leg = goal + BlacksiteMotionPolicy.FollowLead(anchorMoving, anchorSpeed, stop, slotBehind);
            nextRefresh = t + refresh;
        }
        float gap = Math.Min(Math.Abs(goal - me), Math.Abs(leg - me));
        float speed = BlacksiteMotionPolicy.FollowSpeed(role, anchorMoving, anchorSpeed, gap, band);
        bool agentStops = Math.Abs(leg - me) <= stop;
        if (!agentStops) me += Math.Sign(leg - me) * Math.Min(speed * dt, Math.Abs(leg - me) - stop);
        // Once caught up, a walking carrier never finds its escort standing on its leg.
        if (t > 2f && CarrierWalking(t) && CarrierWalking(t - 1f) && agentStops) stoodWhileWalking = true;
        window.Enqueue(me);
        if (window.Count > windowSteps + 1) window.Dequeue();
        var frame = new BlacksiteMotionSample
        {
            Speed = Math.Abs(me - window.Peek()) / Math.Max(dt, (window.Count - 1) * dt), HasGoal = true,
            Path = BlacksitePathState.Complete, Remaining = Math.Abs(leg - me), GoalRemaining = Math.Abs(goal - me),
            PathEndGap = -1f, StoppingDistance = stop, Leg = BlacksiteMotionPolicy.FollowLeg,
            Follow = true, AnchorMoving = anchorMoving, FollowGap = gap, FollowBand = band, FollowOffPath = true
        };
        bool arrived = BlacksiteMotionPolicy.Classify(frame, out _) == BlacksiteStallOwner.Arrived;
        if (arrived && !wasArrived)
        {
            if (CarrierWalking(t) && anchorMoving) arrivalsWhileWalking++;
            else arrivalsPerStop[Math.Min(2, (int)(t / 20f))]++;
        }
        wasArrived = arrived;
    }
    Check(arrivalsWhileWalking == 0, $"#874 P-S2: a follow never arrives while its anchor walks, was {arrivalsWhileWalking}.");
    Check(arrivalsPerStop.All(n => n == 1),
        $"#874 P-S2: one arrival per anchor stop, at most and at least, was {string.Join("/", arrivalsPerStop)}.");
    Check(!stoodWhileWalking, "#874 P-S2: an escort keeping pace with a walking carrier never stands inside the stop distance of its own leg.");

    // REPRODUCTION: the slot re-sampled every 2 s (the log's cadence), walked at the role speed to
    // an ordinary stop.
    const float resample = 2f;
    float old = -slotBehind, slot = old; int oldArrivals = 0; bool oldWas = false;
    for (float t = 0f; t < 60f; t += dt)
    {
        if (t % resample < dt) slot = Carrier(t) - slotBehind;
        float left = Math.Abs(slot - old);
        if (left > stop) old += Math.Sign(slot - old) * Math.Min(role * dt, left - stop);
        bool oldArrived = Math.Abs(slot - old) <= stop + BlacksiteMotionPolicy.ArrivalMargin;
        if (oldArrived && !oldWas) oldArrivals++;
        oldWas = oldArrived;
    }
    Check(oldArrivals > 3 * arrivalsPerStop.Length,
        $"#874 P-S2 REPRODUCTION: the 2 s re-sampled slot stops the escort far more than once per carrier stop, was {oldArrivals}.");
}
PatrolChecks.Run(Check);
FollowChecks.Run(Check);
DecisionQueueChecks.Run(Check);
HoldLookChecks.Run(Check);
SoldierLodChecks.Run(Check);

Console.WriteLine($"PASS: {Checks.Passed} decision-rule, interruption, bounded fallback, squad-focus and follow checks.");

