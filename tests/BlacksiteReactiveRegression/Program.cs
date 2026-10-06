using Y4NGZCompany.Escalations.BlacksiteRetrieval;
int checks=0;
void Check(bool value,string why){checks++;if(!value)throw new Exception(why);}
foreach(int swing in new[]{0,1,2}) foreach(int fps in new[]{15,30,60,120})
{
    bool touched=false;float previous=0;
    for(int frame=1;frame<=Math.Ceiling(BlacksiteBatonPolicy.Duration(swing)*fps);frame++)
    {
        float now=frame/(float)fps;bool hit=BlacksiteBatonPolicy.CrossesHitWindow(swing,previous,now);
        if(now<BlacksiteBatonPolicy.ActiveFrom(swing)||previous>BlacksiteBatonPolicy.ActiveUntil(swing))Check(!hit,"no hit outside authored active window");
        touched|=hit;previous=now;
    }
    Check(touched,"each authored swing crosses its active window at every tested frame rate");
    Check(BlacksiteBatonPolicy.CrossesHitWindow(swing,BlacksiteBatonPolicy.ActiveFrom(swing)-.02f,BlacksiteBatonPolicy.ActiveUntil(swing)+.02f),"a frame spanning the window cannot lose the hit sweep");
}
Check(!BlacksiteBatonPolicy.InHand(BlacksiteBatonPhase.Drawing,.499f)&&BlacksiteBatonPolicy.InHand(BlacksiteBatonPhase.Drawing,.5f),"draw changes socket at the fitted grab frame");
Check(BlacksiteBatonPolicy.InHand(BlacksiteBatonPhase.Stowing,.599f)&&!BlacksiteBatonPolicy.InHand(BlacksiteBatonPhase.Stowing,.6f),"stow changes socket at the fitted release frame");
Check(!BlacksiteBatonPolicy.Powered(BlacksiteBatonPhase.Drawing,.899f)&&BlacksiteBatonPolicy.Powered(BlacksiteBatonPhase.Drawing,.9f),"power begins after the draw grasp");
Check(!BlacksiteBatonPolicy.Powered(BlacksiteBatonPhase.Stowing,.27f)&&BlacksiteBatonPolicy.InHand(BlacksiteBatonPhase.Stowing,.27f),"power stops while the weapon is still in the hand");
// #874 S2.3 / #1219 F2. The recovery frame follows the hit window with a full blend, and one
// BatonAnimatorSpeed factor drives both the swing clock and the clip playback, so the hit window and
// the recovery frame stay inside the clip the animator is actually playing.
const float BatonBlendOut=.1f;
foreach(int swing in new[]{0,1,2})
{
    Check(BlacksiteBatonPolicy.ReadyAt(swing)>=BlacksiteBatonPolicy.ActiveUntil(swing)+BatonBlendOut-1e-4f,$"swing {swing} recovery leaves a full blend after its own hit window");
    Check(BlacksiteBatonPolicy.ReadyAt(swing)<BlacksiteBatonPolicy.Duration(swing)-1e-3f,$"swing {swing} recovery actually shortens the shipped full-clip wait");
    Check(0f<BlacksiteBatonPolicy.ActiveFrom(swing)&&BlacksiteBatonPolicy.ActiveFrom(swing)<BlacksiteBatonPolicy.ActiveUntil(swing)
        &&BlacksiteBatonPolicy.ActiveUntil(swing)*BlacksiteBatonPolicy.BatonAnimatorSpeed<BlacksiteBatonPolicy.ClipSeconds(swing),
        $"swing {swing} hit window lies inside the clip at the attack playback rate");
}
Check(BlacksiteHelmetLightPolicy.Enabled(true,false,true,0,false),"facility lights on during daytime");
Check(!BlacksiteHelmetLightPolicy.Enabled(true,true,true,.3f,true),"leaving into daytime turns lights off");
Check(BlacksiteHelmetLightPolicy.Enabled(true,true,true,.7f,false),"nighttime exterior lights on");
Check(BlacksiteHelmetLightPolicy.Enabled(true,true,false,0,false),"moons without daylight keep lights on");
Check(BlacksiteHelmetLightPolicy.Enabled(true,true,true,.63f,true)&&!BlacksiteHelmetLightPolicy.Enabled(true,true,true,.63f,false),"dusk has hysteresis");
Check(!BlacksiteHelmetLightPolicy.Enabled(false,false,false,1,true),"dead soldiers have no light");
// #874 S2.1b: melee close-in geometry. Melee reach is an annulus measured on the real clips by
// BlacksiteMeleeReachChecks (straight ahead on level ground the three swings connect over
// [1.50,2.60], [1.55,2.75] and [1.15,2.25] m, so the shared envelope is 1.55-2.25 m). Both walls
// stand a margin inside that envelope, and the settle band stands the same margin inside them: v11
// broke the outer invariant (1.35+1.1+0.2=2.65 outside a 1.8 gate) and S2.1 broke the inner one (a
// 1.15 m stand-off inside an arc that starts at 1.55). The lane clearance is 0.95 m, itself 0.17 m
// over the 0.78 m physical minimum S2.2 measured (player controller 0.4 plus body capsule 0.38).
float meleeMargin=BlacksiteCombatPolicy.BatonReachMargin,meleeStandOff=BlacksiteCombatPolicy.BatonStandOff;
float meleeStop=BlacksiteCombatPolicy.BatonApproachStop,meleeMin=BlacksiteCombatPolicy.BatonAttackMinRange;
float meleeGate=BlacksiteCombatPolicy.BatonAttackRange;
float meleeSettled=BlacksiteCombatPolicy.BatonSettledRange(meleeStandOff,meleeStop);
Check(Math.Abs(meleeSettled-(meleeStandOff+meleeStop+BlacksiteCombatPolicy.BatonSettleSlack))<.0001f,"the settled range is the stand-off plus the stop plus the shared slack");
Check(meleeMin+meleeMargin<=meleeStandOff+.0005f,"the stand-off stays a margin outside the minimum attack range");
Check(meleeSettled<=meleeGate-meleeMargin+.0005f,"the worst settle stays a margin inside the attack gate");
Check(meleeMin>BlacksiteCombatPolicy.BatonBodySeparation,"the minimum attack range is further out than two bodies can be pushed together");
Check(meleeStandOff>=BlacksiteCombatPolicy.BatonBodySeparation+.15f,"the stand-off stays outside the 0.95 m lane clearance with margin");
Check(BlacksiteCombatPolicy.BatonSettlesInsideGate(meleeStandOff,meleeStop),"the shipped stand-off and stop satisfy both invariants");
Check(!BlacksiteCombatPolicy.BatonSettlesInsideGate(1.35f,1.1f),"the v11 stand-off at the 1.1 m movement default does not");
Check(!BlacksiteCombatPolicy.BatonSettlesInsideGate(1.15f,.25f),"the S2.1 stand-off, which settled inside the measured arc, does not either");
Check(!BlacksiteCombatPolicy.BatonSettlesInsideGate(.6f,meleeStop),"a stand-off inside the lane clearance is refused even though it settles inside the gate");
Check(BlacksiteCombatPolicy.LaneSeparation(BlacksiteCombatPolicy.BatonLaneSpacingDegrees)>=BlacksiteCombatPolicy.BatonBodySeparation,"adjacent lanes are at least the lane clearance apart");
Check(BlacksiteCombatPolicy.LaneSeparation(22f)<BlacksiteCombatPolicy.BatonBodySeparation,"the v11 22-degree lane spacing was not");
foreach(float bearing in new[]{60f,120f,180f})Check(BlacksiteCombatPolicy.LaneSeparation(bearing)>=BlacksiteCombatPolicy.BatonBodySeparation,$"lane bearing {bearing} clears the lane clearance");
Check(BlacksiteCombatPolicy.BatonCanAttack(meleeGate,0,0)&&!BlacksiteCombatPolicy.BatonCanAttack(meleeGate+.01f,0,0),"the attack gate is closed at its own range");
Check(BlacksiteCombatPolicy.BatonCanAttack(meleeMin,0,0)&&!BlacksiteCombatPolicy.BatonCanAttack(meleeMin-.01f,0,0),"the minimum attack range is closed at its own range");
Check(BlacksiteCombatPolicy.BatonInsideMinimumReach(meleeMin-.01f,0)&&!BlacksiteCombatPolicy.BatonInsideMinimumReach(meleeMin,0),"inside the minimum reach is the complement of the annulus, not an overlap");
// #1063 WP2: the gap is SIGNED and the gate is ASYMMETRIC, so this case is a contact a storey
// ABOVE - which is what the positive number it has always been given describes. A contact a storey
// BELOW is out of reach too, by the other wall, and BlacksiteTierOneRegression pins both walls.
Check(!BlacksiteCombatPolicy.BatonInsideMinimumReach(1f,BlacksiteCombatPolicy.BatonAttackVerticalRange),"a contact a storey above is out of reach entirely, not too close");
Check(!BlacksiteCombatPolicy.BatonInsideMinimumReach(1f,-BlacksiteCombatPolicy.BatonAttackVerticalRange),"and so is one a storey below, because no strike capsule reaches under the member's own floor plane by a storey");
Check(BlacksiteCombatPolicy.BatonInsideMinimumReach(1f,-(BlacksiteEngagementGeometry.VerticalDepthTolerance-.01f)),"but one just under his feet is too close, which is a back-out rather than a refusal");
Check(!BlacksiteCombatPolicy.BatonCanAttack(meleeStandOff,BlacksiteCombatPolicy.BatonAttackVerticalRange,0),"a contact a full storey up is not in melee reach");
Check(BlacksiteCombatPolicy.BatonInReach(meleeStandOff,0)&&!BlacksiteCombatPolicy.BatonCanAttack(meleeStandOff,0,BlacksiteCombatPolicy.BatonFacingDegrees),"in reach but off the cone is reach without an attack, which is why it turns");
Check(BlacksiteCombatPolicy.BatonCanAttack(meleeStandOff,0,BlacksiteCombatPolicy.BatonFacingDegrees-.01f),"the last degree inside the cone still attacks");
// A contact inside the arc is backed out to a point the agent can actually walk to, capped by the
// settle band, and a contact out of reach is closed on at the stand-off itself.
Check(Math.Abs(BlacksiteCombatPolicy.BatonLaneRadius(meleeMin)-meleeStandOff)<.0001f
    &&Math.Abs(BlacksiteCombatPolicy.BatonLaneRadius(8f)-meleeStandOff)<.0001f,"an ordinary close-in is placed on the stand-off circle");
foreach(float range in new[]{.78f,1.2f,meleeMin-.2f,meleeMin-.01f})
{
    float radius=BlacksiteCombatPolicy.BatonLaneRadius(range);
    Check(radius>=meleeStandOff-.0001f&&radius<=meleeSettled+.0001f,$"a back-out from {range} m lands in the settle band");
    Check(radius-range>=meleeStop+BlacksiteCombatPolicy.BatonSettleSlack-.0001f,$"a back-out from {range} m is longer than the agent's own arrival tolerance");
}
// A settled actor must satisfy the gate from every lane bearing, not only straight in.
foreach(float bearing in new[]{0f,60f,120f,180f})
{
    double radians=bearing*Math.PI/180d;
    double laneX=meleeStandOff*Math.Cos(radians),laneZ=meleeStandOff*Math.Sin(radians);
    double drift=meleeStop+BlacksiteCombatPolicy.BatonSettleSlack;
    double worstRange=Math.Sqrt(laneX*laneX+laneZ*laneZ)+drift;
    Check(worstRange<=meleeGate-meleeMargin+.0005,$"a settled stop on the {bearing}-degree lane is still a margin inside the gate");
    Check(Math.Sqrt(laneX*laneX+laneZ*laneZ)>=meleeMin+meleeMargin-.0005,$"a settled stop on the {bearing}-degree lane is still a margin outside the minimum reach");
}
Console.WriteLine($"PASS {checks} authored melee timing, melee close-in geometry, cargo hand transitions, lighting and concurrent cable checks.");


Check(!BlacksiteBatonPolicy.DamageRequiresStow(false,false),"ordinary damage does not put away an available weapon");
Check(BlacksiteBatonPolicy.DamageRequiresStow(true,false),"hard stun still releases the weapon");
Check(BlacksiteBatonPolicy.DamageRequiresStow(false,true),"occupied hands cannot retain combat pose");

// #874 S7.4: the slime geometry. Member 3 of the 2026-09-09 Offense run withdrew at 4.5 m/s into a
// Hygrodere and got 0.3 s of warning. #1305 H (C3): a live slime is a route and fire constraint now
// (BlacksiteNavigator.RefuseHazardRoute), so the speed-scaled warning band, probe and travel budget
// are gone with the hold they sized; the ray geometry the admission measures with stays pinned.
Check(Math.Abs(BlacksiteHazardPolicy.RayRadius-.7f)<1e-4f,"the ray radius is the native slime sweep radius");
Check(Math.Abs(BlacksiteHazardPolicy.MinimumWarningRadius-3.2f)<1e-4f,"a standing member keeps the 2.5 m clamp plus the 0.7 m ray radius the shipped build had");
Check(Math.Abs(BlacksiteHazardPolicy.FootprintMargin-.35f)<1e-4f,"acceptance G's tolerance is half the ray radius");
Check(Math.Abs(BlacksiteHazardPolicy.FootprintBand-BlacksiteArrivalPolicy.MinDestinationChange)<1e-4f,
    "the footprint band is the navigator's own smallest meaningful goal move");

// #874 S10.2. Every number the player sight test is derived from, pinned where it is derived.
// The shipped body capsule BlacksiteSightPolicy.EyeHeight is fed from at runtime. BlacksiteBodyCollision
// is a Unity type and cannot be compiled here, so the two arguments are restated once, next to the
// assertion that the derivation reproduces the 2.18 m origin's replacement rather than a chosen number.
const float BodyCenterY=1f, BodyHeight=1.8f, BodyTop=BodyCenterY+BodyHeight/2f;
Check(Math.Abs(BlacksiteSightPolicy.VisionRange-15f)<1e-4f,"the acquire range is the shipped 15 m and nothing widens it");
Check(Math.Abs(BlacksiteSightPolicy.VisualTickSeconds-.10f)<1e-4f,"the visual tick the hysteresis is derived from is the shipped 0.10 s");
Check(Math.Abs(BlacksiteSightPolicy.VisionKeepRange-16f)<1e-4f,"the keep range is 16 m");
Check(BlacksiteSightPolicy.KeepRangeHysteresis>=2f*BlacksiteSightPolicy.PlayerWalkSpeed*BlacksiteSightPolicy.VisualTickSeconds,
    $"the release hysteresis covers two visual ticks of a walk: {2f*BlacksiteSightPolicy.PlayerWalkSpeed*BlacksiteSightPolicy.VisualTickSeconds:0.00} m");
Check(BlacksiteSightPolicy.KeepRangeHysteresis-1f<2f*BlacksiteSightPolicy.PlayerWalkSpeed*BlacksiteSightPolicy.VisualTickSeconds,
    "the release hysteresis is the SMALLEST whole metre that covers them, not a chosen margin");
Check(BlacksiteSightPolicy.InRange(15f,false)&&!BlacksiteSightPolicy.InRange(15.01f,false),
    "an untracked contact is still acquired at exactly the shipped 15 m and no further");
Check(BlacksiteSightPolicy.InRange(15.6f,true)&&BlacksiteSightPolicy.InRange(16f,true)&&!BlacksiteSightPolicy.InRange(16.01f,true),
    "a tracked contact is released at 16 m, which covers run 3's whole 15.02-15.60 m flip band");
Check(Math.Abs(BlacksiteSightPolicy.VisualGraceSeconds-.35f)<1e-4f,
    "the consumer grace is 0.35 s");
Check(BlacksiteSightPolicy.Visible(true,float.NegativeInfinity,10f)&&!BlacksiteSightPolicy.HeldByGrace(true,9.99f,10f),
    "a live raw sample is visible and is never attributed to the grace");
Check(BlacksiteSightPolicy.Visible(false,10f-BlacksiteSightPolicy.VisualGraceSeconds+.01f,10f)
    &&BlacksiteSightPolicy.HeldByGrace(false,10f-BlacksiteSightPolicy.VisualGraceSeconds+.01f,10f),
    "one blocked tick inside the grace keeps the consumer answer and is reported as graced");
Check(!BlacksiteSightPolicy.Visible(false,10f-BlacksiteSightPolicy.VisualGraceSeconds-.01f,10f),
    "a loss older than the grace is a real loss");
Check(!BlacksiteSightPolicy.Visible(false,float.NegativeInfinity,10f),"a contact never seen is never graced into visibility");
Check(!BlacksiteSightPolicy.Visible(false,11f,10f),"a stamp from the future cannot hold a sighting open");
Check(Math.Abs(BlacksiteSightPolicy.EyeHeight(BodyCenterY,BodyHeight)-1.75f)<1e-4f,"the eye is 1.75 m");
Check(Math.Abs(BodyTop-BlacksiteSightPolicy.EyeHeight(BodyCenterY,BodyHeight)-BlacksiteSightPolicy.HeadHalfHeight)<1e-4f
    &&BlacksiteSightPolicy.EyeHeight(BodyCenterY,BodyHeight)<BodyTop
    &&BlacksiteSightPolicy.EyeHeight(BodyCenterY,BodyHeight)>BodyCenterY-BodyHeight/2f,
    "the eye is one head half-height under the soldier's own capsule top and inside that capsule, where 2.18 m sat 0.28 m above it");
Check(Math.Abs(BlacksiteSightPolicy.BodySampleSpacing-(BlacksiteSightPolicy.PlayerCapsuleDiameter+BlacksiteSightPolicy.LinecastTolerance))<1e-4f
    &&Math.Abs(BlacksiteSightPolicy.BodySampleSpacing-.85f)<1e-4f,
    "the chest-to-shins spacing is the 0.80 m player capsule diameter plus the 0.05 m linecast tolerance");
Check(BlacksiteSightPolicy.ShinSampleHeight>BlacksiteSightPolicy.StairRiserHeight
    &&BlacksiteSightPolicy.ChestSampleHeight>BlacksiteSightPolicy.ShinSampleHeight,
    "the low sample clears a stair riser and still sits under the chest sample");
Check(Math.Abs(BlacksiteSightPolicy.PredictionHorizonSeconds-1f)<1e-4f
    &&Math.Abs(BlacksiteSightPolicy.PredictionHorizonSeconds*BlacksiteSightPolicy.PlayerWalkSpeed-4.6f)<1e-4f,
    "the prediction horizon is one second, 4.60 m at a walk and about one corridor width");
Check(Math.Abs(BlacksiteSightPolicy.PredictionElapsed(10.5f,10f)-.5f)<1e-4f
    &&Math.Abs(BlacksiteSightPolicy.PredictionElapsed(13f,10f)-BlacksiteSightPolicy.PredictionHorizonSeconds)<1e-4f
    &&BlacksiteSightPolicy.PredictionElapsed(10f,10f)==0f
    &&BlacksiteSightPolicy.PredictionElapsed(10f,float.NegativeInfinity)==BlacksiteSightPolicy.PredictionHorizonSeconds,
    "extrapolation is clamped to the horizon in both directions");
// #1126. Weapon exclusion is not blindness. #1091 added the witness to
// BlacksiteThreatAdapterRegistry.WeaponsExcludedFor so the squad would stop batoning the man it is
// paid to escort out, and the squad went BLIND to him instead: BlacksiteSoldierAI.CanConsiderEnemy
// was both the weapons gate and the first gate of EvaluateEnemySight, so CanSeeEnemyForSquad went
// false, the #990 knowledge model never recorded a sighting and the 2026-09-18 March round produced
// no [Custody] line at all. The soldier now asks two gates - CanConsiderEnemy for weapons,
// CanSightEnemy for sight - and the predicate below is the ONE term that separates them, so the rule
// is pinned here instead of only in the Unity-bound fixture. The escort-objective row is the
// regression: excluded from weapons and seen anyway, at the same time.
Check(BlacksiteSightPolicy.BlindedByWeaponExclusion(weaponsExcluded:true,isEscortObjective:false)
    &&!BlacksiteSightPolicy.BlindedByWeaponExclusion(weaponsExcluded:true,isEscortObjective:true)
    &&!BlacksiteSightPolicy.BlindedByWeaponExclusion(weaponsExcluded:false,isEscortObjective:false)
    &&!BlacksiteSightPolicy.BlindedByWeaponExclusion(weaponsExcluded:false,isEscortObjective:true),
    "#1126: a weapons-excluded escort objective is still seen by the squad, and every other weapons-excluded contact - swarm, slime, cold sapsucker, Puffer, a given-up instance - stays exactly as unseen as it is today");
// #874 S11 U2 (W1). The target commitment, driven by a re-selection every 0.14 s.
// BlacksiteCombatController.SelectTarget wrote its deadline before the `if (same) return;`, so a
// contact re-selected every think re-armed the 3 s commitment forever and the +80 swap margin
// never lapsed. The rule is Unity-free, so it is pinned here rather than restated in a fixture;
// BlacksiteSquadRegressionChecks drives the compiled controller through the same case natively.
const float StickSeconds=3f;                                      // BlacksiteCombatController.TargetStickSeconds, unchanged
const float ThinkCadence=.14f;                                    // the simulation's own decision step
const int HeldPriority=220, ClosePriority=220;                    // two ordinary players, GetTargetPriority
float deadline=0f, clock=0f;
deadline=BlacksiteCombatPolicy.NextTargetStickyDeadline(false,clock,deadline,StickSeconds);
Check(Math.Abs(deadline-StickSeconds)<1e-4f,"selecting a contact arms the 3 s commitment");
int refusals=0;
for(clock=ThinkCadence;clock<=4f+1e-4f;clock+=ThinkCadence)
{
    // Every think re-selects the SAME contact, which is what SelectTarget does while a contact is
    // held: the acquisition scan returns it again 7.1 times a second.
    if(BlacksiteCombatPolicy.RefusesTargetSwap(true,true,false,clock,deadline,HeldPriority,HeldPriority))refusals++;
    deadline=BlacksiteCombatPolicy.NextTargetStickyDeadline(true,clock,deadline,StickSeconds);
}
Check(refusals==0,"a same-target re-selection is never a swap and is never refused as one");
Check(deadline<=StickSeconds+1e-4f,
    $"four seconds of same-target re-selection every {ThinkCadence:0.00} s must not push the {StickSeconds:0.0} s "
    +$"commitment past where the first selection put it; deadline={deadline:0.00}, now={clock-ThinkCadence:0.00}");
Check(!BlacksiteCombatPolicy.RefusesTargetSwap(false,true,false,4.02f,deadline,ClosePriority,HeldPriority),
    $"an ordinary candidate inside the +{BlacksiteCombatPolicy.TargetSwapMargin} margin is taken on the first think after the "
    +$"{StickSeconds:0.0} s commitment expires; deadline={deadline:0.00}");
Check(BlacksiteCombatPolicy.RefusesTargetSwap(false,true,false,2.9f,3f,ClosePriority,HeldPriority),
    "and is still refused while that commitment stands, which is what the clock is for");
Check(!BlacksiteCombatPolicy.RefusesTargetSwap(false,true,false,2.9f,3f,HeldPriority+BlacksiteCombatPolicy.TargetSwapMargin,HeldPriority),
    $"a candidate that clears the +{BlacksiteCombatPolicy.TargetSwapMargin} margin still takes the selection immediately");
Check(!BlacksiteCombatPolicy.RefusesTargetSwap(false,true,true,2.9f,3f,ClosePriority,HeldPriority),
    "and a forced selection is never refused");
Check(!BlacksiteCombatPolicy.RefusesTargetSwap(false,false,false,2.9f,3f,ClosePriority,HeldPriority),
    "nor is one taken with nothing valid to hold on to");
Check(Math.Abs(BlacksiteCombatPolicy.NextTargetStickyDeadline(false,4.02f,deadline,StickSeconds)-(4.02f+StickSeconds))<1e-4f,
    "and a genuine change of choice arms a fresh commitment from the moment it was taken");

// #944 S11 U6: the diagnostic volume rules. Against the unchanged tree BlacksiteDiagnosticGates.cs
// does not exist, so this block does not compile and the reproduction is the build failure; against
// this tree it asserts the rule the runtime applies, not a restatement of it. The hold line was
// 6,086 lines in run 2 with 5,942 of them the identical "candidate=Hazard, accepted=False,
// reason=hazard" refusal, and the alert line 4,260 with 4,214 reaching nobody.
var holdGate = new BlacksiteChangeGate();
string hazardHold = "current=IdleWithGoal, candidate=Hazard, accepted=False, reason=hazard";
string combatHold = "current=IdleWithGoal, candidate=Combat, accepted=False, reason=combat-floor";
Check(holdGate.ShouldReport(3, hazardHold, out int firstFold) && firstFold == 0,
    "the first hold report for a member is always news.");
Check(!holdGate.ShouldReport(3, hazardHold, out _) && !holdGate.ShouldReport(3, hazardHold, out _),
    "an identical hold for the same member is folded, not printed.");
Check(holdGate.ShouldReport(4, hazardHold, out int otherFold) && otherFold == 0,
    "the gate is per member: another member's identical hold is still its own first report.");
Check(holdGate.ShouldReport(3, combatHold, out int foldedRepeats) && foldedRepeats == 2,
    "a change prints and carries the number of identical reports folded since the last line.");
Check(holdGate.ShouldReport(3, hazardHold, out int backAgain) && backAgain == 0,
    "returning to the previous state is a change, and the fold count restarts.");
holdGate.Reset();
Check(holdGate.ShouldReport(3, hazardHold, out int afterReset) && afterReset == 0,
    "a new deployment does not inherit the last one's hold state for a reused member index.");

// The alert summary window. 1.0 s is the [UAT][Decision] heartbeat interval, deliberately not the
// 0.5 s AlertPropagationCooldownSeconds: members rebroadcast every ~0.16 s, so 0.5 s only halves it.
var alertGate = new BlacksiteWindowGate(1f);
Check(alertGate.ShouldReport(2, 100f, out int firstAlert) && firstAlert == 0,
    "the first zero-recipient report in a window prints.");
Check(!alertGate.ShouldReport(2, 100.16f, out _) && !alertGate.ShouldReport(2, 100.99f, out _),
    "further reports inside the window are folded.");
Check(alertGate.ShouldReport(2, 101f, out int foldedAlerts) && foldedAlerts == 2,
    "the line that closes the window carries the count it folded.");
Check(alertGate.ShouldReport(3, 100.5f, out int otherKey) && otherKey == 0,
    "the window is per key, so one reporter cannot silence another.");
Check(alertGate.ShouldReport(2, 102f, out int nextWindow) && nextWindow == 0,
    "an idle window re-arms with nothing folded.");

// #951 S11H U3 (b): the hold line's fold key is (member, candidate), not member alone.
// BlacksiteSoldierAI.Behaviour emits a Hazard refusal and then a Combat refusal inside one think,
// so a member-only key sees a change on every single report: 11,558 of Test 3's 11,622
// [UAT][BehaviourHold] lines carried repeats=0. The two-part key folds each candidate against its
// own last line, and repeats= still carries everything folded since that line.
var alternatingGate = new BlacksiteChangeGate();
Check(alternatingGate.ShouldReport(3, "Hazard", hazardHold, out int firstHazard) && firstHazard == 0,
    "the first Hazard refusal for a member is news.");
Check(alternatingGate.ShouldReport(3, "Combat", combatHold, out int firstCombat) && firstCombat == 0,
    "the Combat refusal that follows it in the same think is a different candidate, so it is news too.");
Check(!alternatingGate.ShouldReport(3, "Hazard", hazardHold, out _),
    "an alternating Hazard/Combat refusal for one member is folded, not printed.");
Check(!alternatingGate.ShouldReport(3, "Combat", combatHold, out _),
    "and so is the Combat half of the next think.");
Check(alternatingGate.ShouldReport(3, "Hazard", "current=IdleWithGoal, candidate=Hazard, accepted=True, reason=none",
        out int foldedHazard) && foldedHazard == 1,
    "a real change of the Hazard tuple prints and carries the Hazard holds folded since its own last line.");
Check(alternatingGate.ShouldReport(4, "Hazard", hazardHold, out int otherMember) && otherMember == 0,
    "the key is still per member: another member's identical Hazard hold is its own first report.");
alternatingGate.Reset();
Check(alternatingGate.ShouldReport(3, "Hazard", hazardHold, out int afterAlternatingReset) && afterAlternatingReset == 0,
    "Reset clears both halves of the key, so a reused member index inherits nothing.");
Check(holdGate.ShouldReport(5, hazardHold, out int singleKeyed) && singleKeyed == 0,
    "and the single-key overload every other caller uses is unchanged.");

// #874 G5: the detail capture window's cap rule. The window exists to keep the 17,469-line
// [UAT][Gait] and 8,860-line [UAT][Motion] floods of Full11 round 3 behind a short, bounded
// capture. A flapping trigger - a member that stalls, recovers and stalls again on every think -
// must not be able to hold the window open forever, which is what the 3x cap and the quiet gap
// after it are for. The rule is Unity-free so it is pinned here rather than restated in a fixture.
var capture = new BlacksiteDetailCapture();
capture.Configure(8f);
Check(capture.Open(2, "stall", 100f, out bool firstOpen, out string noCap) && firstOpen && noCap == null,
    "the first failure transition for a member opens the window and reports it as a first open.");
Check(capture.IsOpen(2, 104f) && capture.IsOpen(2, 107.9f),
    "the window stays open for the configured seconds.");
Check(!capture.IsOpen(2, 108.1f),
    "and closes on its own once those seconds are spent.");
Check(!capture.IsOpen(3, 104f),
    "the window is per member: one member's capture does not open another's.");

// Re-opening while open extends to a full window from the moment of the new trigger, until the
// cap. Opened at 200, the cap is at 200 + 3*8 = 224 whatever the re-trigger pattern.
capture.Reset();
capture.Configure(8f);
capture.Open(1, "stall", 200f, out _, out _);
capture.Open(1, "motionRequest", 204f, out bool extendOpen, out string extendCap);
Check(!extendOpen && extendCap == null,
    "re-opening an open window is an extension, not a second open line.");
Check(capture.IsOpen(1, 211.9f),
    "the extension runs a full window from the re-trigger, past where the first window would have closed.");
capture.Open(1, "stall", 211f, out _, out _);
capture.Open(1, "stall", 218f, out _, out string cappedAt);
Check(cappedAt == "capped",
    "the extension that would carry the window past three times the configured seconds is capped and says so.");
Check(!capture.IsOpen(1, 224.1f),
    "a flapping trigger cannot hold the window open past the 3x cap: 200 + 3*8 = 224.");
Check(!capture.Open(1, "stall", 225f, out bool afterCapOpen, out _) && !afterCapOpen,
    "and the member must be quiet for one full window after the cap before a new capture is granted.");
Check(capture.Open(1, "stall", 227f, out bool afterGapOpen, out _) && afterGapOpen,
    "once the quiet gap is spent a fresh failure transition opens a new window normally.");

// The close is what the [UAT][Capture] close line is built from, and it fires once.
capture.Reset();
capture.Configure(4f);
capture.Open(0, "stall", 500f, out _, out _);
Check(!capture.TryCloseExpired(0, 503f, out _),
    "a live window is not reported as closed.");
Check(capture.TryCloseExpired(0, 504.5f, out float heldFor) && heldFor >= 4f,
    "an expired window is reported closed once, with the seconds it was actually open.");
Check(!capture.TryCloseExpired(0, 505f, out _),
    "and never a second time, so one window is one open line and one close line.");

// Zero seconds is the off switch, not a zero-length window: nothing opens and nothing is logged.
var disabled = new BlacksiteDetailCapture();
disabled.Configure(0f);
Check(!disabled.Open(0, "stall", 300f, out bool disabledOpen, out _) && !disabledOpen,
    "a configured zero disables capture entirely: no window opens.");
Check(!disabled.IsOpen(0, 300f),
    "and IsOpen is false for every member, so no high-rate detail is ever emitted.");

// #951 S11H U3 (g): a warp frame's arithmetic never proposes a hazard - Test 3 asked about 449 m.
Check(BlacksiteHazardPolicy.MaxProposalRange == 40f,
    "no hazard beyond 40 m is ever proposed");


// #988 B2. The hole the reach gate leaves at its inner wall, and the abort rule that has to stop
// closing it again. DEGRADING REFLECTION, deliberately, for the same reason the behaviour
// regression uses it: against the unchanged tree BatonCloseQuartersSwing and the four-argument
// ShouldAbortSwing do not exist, and this file must then fail as a wrong DECISION - "the contact
// was inside the minimum reach and no swing was taken" - rather than as a compile error.
var combatPolicy = typeof(BlacksiteCombatPolicy);
var closeQuartersMethod = combatPolicy.GetMethod("BatonCloseQuartersSwing",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
bool CloseQuarters(int nextSwing, float range, float vertical, float angle, out int swing)
{
    swing = -1;
    if (closeQuartersMethod == null) return false;   // the unchanged tree: the gate simply refuses
    object[] arguments = { nextSwing, range, vertical, angle, 0 };
    bool taken = (bool)closeQuartersMethod.Invoke(null, arguments);
    swing = (int)arguments[4];
    return taken;
}

// The contact that has walked inside the minimum reach: the whole of the 2026-09-12 run's
// `inside minimum reach` back-out and, one think later, its five `holding the gate: predicted=0.00`
// stalls. The member used to step back out to the 1.72 m stand-off, arrive in the gate again and
// hold; it now swings, with a swing whose measured band actually reaches there.
// Derive the close-quarters sample from the measured gate, not a historical default.
float insideTheGate = meleeMin - .1f;
Check(CloseQuarters(0, insideTheGate, 0f, 0f, out int gateSwing),
    $"#988 B2: a contact {insideTheGate:0.00} m away - inside the {meleeMin:0.00} m minimum reach and square on the nose - is swung at, not backed away from.");
Check(gateSwing == 1 || gateSwing == 2,
    $"#988 B2: the close-quarters cycle skips the broad swing and uses swing 1 or 2: swing={gateSwing}.");
Check(CloseQuarters(2, insideTheGate, 0f, 0f, out int cycledSwing) && cycledSwing == 2,
    $"#988 B2: the actor's own 0-1-2 cycle is kept, with swing 0 stepped over rather than replaced: swing={cycledSwing}.");
// Sample just inside the gate and near the weapon's lower contact boundary.
foreach (float range in new[] { meleeMin - .01f, 0.9f, 0.75f })
    Check(CloseQuarters(0, range, 0f, 0f, out _),
        $"#988 B2: a contact {range:0.00} m away - inside the {meleeMin:0.00} m gate and inside the measured 0.73 m band - is swung at.");
// Nothing widens. Below the measured band, off the cone, over the vertical gap, or simply standing
// in the ordinary gate, this branch refuses and the unchanged commit owns the decision. The
// PREDICTION is deliberately not an input: BlacksiteContactVelocity is relative, so an actor
// sprinting at a strafing contact reads the same as a contact walking onto a standing actor.
Check(!CloseQuarters(0, 0.4f, 0f, 0f, out _),
    "#988 B2: a contact 0.40 m away is inside the weapon, not inside its band, and is not swung at.");
Check(!CloseQuarters(0, insideTheGate, 0f, BlacksiteCombatPolicy.BatonFacingDegrees, out _),
    "#988 B2: the 35-degree facing cone is unchanged at close quarters.");
Check(!CloseQuarters(0, insideTheGate, BlacksiteCombatPolicy.BatonAttackVerticalRange, 0f, out _),
    "#988 B2: the 1.7 m vertical gap is unchanged at close quarters.");
// #1063 WP2: unchanged UPWARD. Downward the wall is the strike's own depth instead, so a contact
// just under the member's feet is swung at and one a storey down is walked to.
Check(CloseQuarters(0, insideTheGate, -(BlacksiteEngagementGeometry.VerticalDepthTolerance - .01f), 0f, out _),
    "#1063 WP2: a contact just BELOW the member is swung at, which is the owner ruling for this issue.");
Check(!CloseQuarters(0, insideTheGate, -BlacksiteCombatPolicy.BatonAttackVerticalRange, 0f, out _),
    "#1063 WP2: one 1.7 m below is not, because the low-strike capsules end on his own floor plane.");
Check(!CloseQuarters(0, BlacksiteCombatPolicy.BatonAttackMinRange, 0f, 0f, out _)
      && !CloseQuarters(0, 1.9f, 0f, 0f, out _),
    "#988 B2: a contact standing in the ordinary gate is still the ordinary commit's business, not this branch's.");

// The abort rule is UNCHANGED, and that is an assertion rather than an omission. An exemption for
// swings committed at close quarters was written and withdrawn: it let a committed swing survive a
// contact sprinting out of the band, which BlacksiteMeleeApproachChecks measures as the S10.1
// homing attack (its 6.6 m/s sprint break moved from 3.34 m to 2.41 m). Both walls stand for every
// swing, so "keep the abort rule for targets moving away" is satisfied by not touching it.
float insideWall = BlacksiteCombatPolicy.BatonConnectInner(1) - BlacksiteCombatPolicy.SwingAbortMargin - .2f;
float outsideWall = BlacksiteCombatPolicy.BatonConnectOuter(1) + BlacksiteCombatPolicy.SwingAbortMargin + .2f;
float atImpact = BlacksiteCombatPolicy.ImpactLeadSeconds(1);
Check(BlacksiteCombatPolicy.ShouldAbortSwing(1, atImpact, insideWall)
      && BlacksiteCombatPolicy.ShouldAbortSwing(1, atImpact, outsideWall),
    "#988 B2: a swing is still called off at both walls, whichever side of the gate it was committed from.");
Check(combatPolicy.GetMethod("ShouldAbortSwing",
        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
        null, new[] { typeof(int), typeof(float), typeof(float), typeof(bool) }, null) == null,
    "#988 B2: no swing is exempt from an abort wall; the withdrawn close-quarters overload must not come back unmeasured.");
foreach (int swing in new[] { 0, 1, 2 })
    Check(!BlacksiteCombatPolicy.ShouldAbortSwing(swing,
            BlacksiteCombatPolicy.ImpactLeadSeconds(swing) - BlacksiteCombatPolicy.SwingAbortLeadSeconds - .01f, 0f),
        "#988 B2: the abort WINDOW is unchanged; outside it nothing aborts.");

// #1064 WP3: committed motion no longer stows the weapon, and an armed weapon cannot be flipped by
// a transient claim. The 2026-09-15 capture is the fixture:
//   D1 - riflemen 4 and 5 logged reason=Disabled, weaponState=Disabled unbroken from t=112.56 to
//        t=125.10 while a MouthDog was 3 to 14 m away and the squad had already sighted and
//        alerted at t=111.95. First round on target t=129.13, 17.2 s after the first sighting.
//   D3 - a 20 ms from=Disabled,to=Ready immediately followed by from=Ready,to=Disabled, once per
//        member on a roughly one-second round robin, for every member walking the guard ring.
// Both are replayed against the OLD rule and answered under the new one, so neither check is
// vacuous: the old rule is restated here rather than deleted from history.
//
// The D3 fixture's alternating traversal claim is a SYNTHETIC MODEL of a claim raised and dropped
// between thinks, not a trace of the recovery or passage path. In production the narrowing alone
// closes the flip - after it, every claim the arbitration sees is immediate, and the replicated
// _climbingPose only ever trails a leg that has already stowed the weapon - so the dwell and the
// Engage override have no live producer. They are pinned here as the rules a future non-immediate
// claim is answered by, which is why the fixture has to drive that claim itself.
{
    const float Think = .14f;   // the simulation's own decision step

    // The production arbitration, transcribed from BlacksiteSoldierAI.ResolveCombatDisabledServer.
    // `legNeedsBothHands` is Navigator.RequiresBothHands; `motionClaim` is the wider
    // Navigator.HasCommittedMotion the OLD rule read instead.
    // `climbPose` is the replicated _climbingPose the presentation reads: it trails this host's own
    // leg by a frame because it is published through the pose flags, so it is the one traversal
    // source that can be transient with no leg behind it at all.
    (bool Disabled, float ArmedAt) Arbitrate(bool oldRule, bool motionClaim, bool legNeedsBothHands,
        bool bodyUnavailable, BlacksiteThreatIntent intent, bool exactContact, float now, float armedAt,
        bool climbPose = false)
    {
        bool traversal = climbPose || (oldRule ? motionClaim : legNeedsBothHands);
        bool handsPhysicallyTaken = oldRule ? traversal : legNeedsBothHands;
        bool engagementWins = !oldRule && BlacksiteCombatPolicy.EngagementWinsHands(
            intent, exactContact, handsPhysicallyTaken, !bodyUnavailable);
        bool disabled = bodyUnavailable || (traversal && !engagementWins);
        bool armed = !float.IsNegativeInfinity(armedAt);
        bool immediate = bodyUnavailable || handsPhysicallyTaken;
        if (!oldRule && disabled && !immediate && armed
            && BlacksiteCombatPolicy.HoldsArmedDwell(now, armedAt))
        {
            disabled = false;
        }
        if (!disabled && !armed) armedAt = now;
        else if (disabled) armedAt = float.NegativeInfinity;
        return (disabled, armedAt);
    }

    // D3's flip: a member walking the guard ring whose recovery/passage legs claim and release
    // motion on alternate thinks. No leg ever needs both hands and nothing owns the body.
    int Flips(bool oldRule, bool throughClimbPose)
    {
        float armedAt = float.NegativeInfinity;
        bool wasDisabled = true;
        int transitions = 0;
        for (int think = 0; think * Think < .5f; think++)
        {
            float now = think * Think;
            bool claim = think % 2 == 0;
            var step = Arbitrate(oldRule, motionClaim: !throughClimbPose && claim, legNeedsBothHands: false,
                bodyUnavailable: false, BlacksiteThreatIntent.Engage, exactContact: false, now, armedAt,
                climbPose: throughClimbPose && claim);
            armedAt = step.ArmedAt;
            if (step.Disabled != wasDisabled) transitions++;
            wasDisabled = step.Disabled;
        }
        return transitions;
    }
    foreach (bool throughClimbPose in new[] { false, true })
    {
        Check(Flips(oldRule: true, throughClimbPose) >= 2,
            "#1064 WP3: the OLD rule must still reproduce D3 - an alternating traversal claim flips the weapon at least twice inside 0.5 s.");
        Check(Flips(oldRule: false, throughClimbPose) <= 1,
            "#1064 WP3: under the new rule a walking member arms once inside 0.5 s and does not flip back; the 20 ms Disabled->Ready->Disabled twitch is closed.");
    }
    // The two halves answer D3 independently: the NARROWING closes an ordinary motion claim on its
    // own, and the DWELL closes a claim the narrowing cannot see through - a replicated climbing
    // flag with no live leg behind it - on its own. Neither is carried by the other.
    Check(Flips(oldRule: false, throughClimbPose: true) <= 1
          && BlacksiteCombatPolicy.HoldsArmedDwell(Think, 0f),
        "#1064 WP3: the dwell alone must bridge a transient climbing-pose claim between two combat thinks.");

    // D1: a member walking a ship-passage Walk leg sights a contact at
    // 10 m. It must be armed on the FIRST think, not 12.5 s later.
    var first = Arbitrate(oldRule: false, motionClaim: true, legNeedsBothHands: false,
        bodyUnavailable: false, BlacksiteThreatIntent.Engage, exactContact: true, 0f, float.NegativeInfinity);
    Check(!first.Disabled,
        "#1064 WP3: a walking soldier that sights a contact at 10 m is armed within one think.");
    Check(Arbitrate(oldRule: true, motionClaim: true, legNeedsBothHands: false,
            bodyUnavailable: false, BlacksiteThreatIntent.Engage, exactContact: true, 0f, float.NegativeInfinity).Disabled,
        "#1064 WP3: the OLD rule must still reproduce D1 - ordinary committed motion disabled the weapon outright.");

    // A leg that genuinely needs both hands stows on the frame it starts, dwell or no dwell, and
    // no intent argues with it.
    Check(Arbitrate(oldRule: false, motionClaim: true, legNeedsBothHands: true,
            bodyUnavailable: false, BlacksiteThreatIntent.Engage, exactContact: true, .01f, 0f).Disabled,
        "#1064 WP3: a world ladder, a jump arc or a passage climb/rappel/drop still takes the hands immediately.");
    Check(Arbitrate(oldRule: false, motionClaim: false, legNeedsBothHands: false,
            bodyUnavailable: true, BlacksiteThreatIntent.Engage, exactContact: true, .01f, 0f).Disabled,
        "#1064 WP3: an elevator ride, an entrance teleport, stun or a non-combat lifecycle still disables immediately.");

    // The dwell is a floor, not a latch: it expires.
    Check(!BlacksiteCombatPolicy.HoldsArmedDwell(BlacksiteCombatPolicy.ArmedDwellSeconds, 0f)
          && BlacksiteCombatPolicy.HoldsArmedDwell(BlacksiteCombatPolicy.ArmedDwellSeconds - .01f, 0f)
          && !BlacksiteCombatPolicy.HoldsArmedDwell(0f, float.NegativeInfinity),
        "#1064 WP3: the armed dwell is exactly ArmedDwellSeconds long and a weapon that never armed has none.");
    Check(BlacksiteCombatPolicy.ArmedDwellSeconds >= 10f * Think,
        "#1064 WP3: the dwell must outlast several combat thinks, or it cannot bridge a claim released and retaken between them.");

    // Change 3's table, value by value. Only Engage over a LIVE EXACT contact wins, and only
    // against a claim the member could drop.
    foreach (BlacksiteThreatIntent intent in Enum.GetValues(typeof(BlacksiteThreatIntent)))
    foreach (bool exact in new[] { false, true })
    foreach (bool taken in new[] { false, true })
    foreach (bool body in new[] { false, true })
        Check(BlacksiteCombatPolicy.EngagementWinsHands(intent, exact, taken, body)
                == (intent == BlacksiteThreatIntent.Engage && exact && !taken && body),
            "#1064 WP3: only an Engage decision over a live exact contact, with the hands free and the body its own, wins the arbitration.");

    // Change 4: walk and shoot. The band WIDENS while moving and is unchanged standing.
    Check(!BlacksiteCombatPolicy.IsMovingShot(BlacksiteCombatPolicy.MovingShotSpeedThreshold)
          && BlacksiteCombatPolicy.IsMovingShot(BlacksiteCombatPolicy.MovingShotSpeedThreshold + .01f)
          && !BlacksiteCombatPolicy.IsMovingShot(float.NaN),
        "#1064 WP3: a member under the walking threshold takes a standing shot.");
    foreach (float body in new[] { 0f, 17.9f, 18.1f, 23.9f, 24.1f, 40f })
    foreach (float rifle in new[] { 0f, 9.9f, 10.1f, 15.9f, 16.1f, 40f })
    {
        Check(BlacksiteCombatPolicy.CanReleaseShot(true, true, false, body, rifle)
                == (body <= BlacksiteCombatPolicy.BodyAimToleranceDegrees && rifle <= BlacksiteCombatPolicy.RifleAimToleranceDegrees),
            "#1064 WP3: the standing band is exactly the 18/10 degrees it always was.");
        Check(BlacksiteCombatPolicy.CanReleaseShot(true, true, false, body, rifle, moving: true)
                == (body <= BlacksiteCombatPolicy.BodyAimToleranceDegrees + BlacksiteCombatPolicy.MovingAimToleranceBonusDegrees
                    && rifle <= BlacksiteCombatPolicy.RifleAimToleranceDegrees + BlacksiteCombatPolicy.MovingAimToleranceBonusDegrees),
            "#1064 WP3: a walking shot is held to the same band plus the stride bonus, and to nothing looser.");
    }
    Check(BlacksiteCombatPolicy.MovingAimToleranceBonusDegrees > 0f
          && BlacksiteCombatPolicy.RifleAimToleranceDegrees + BlacksiteCombatPolicy.MovingAimToleranceBonusDegrees
                <= BlacksiteCombatPolicy.BodyAimToleranceDegrees,
        "#1064 WP3: the walking muzzle band stays inside the standing BODY band; a stride may not aim the rifle somewhere the torso never faced.");
    Check(!BlacksiteCombatPolicy.CanReleaseShot(false, true, false, 0f, 0f, moving: true)
          && !BlacksiteCombatPolicy.CanReleaseShot(true, false, false, 0f, 0f, moving: true)
          && !BlacksiteCombatPolicy.CanReleaseShot(true, true, true, 0f, 0f, moving: true)
          && !BlacksiteCombatPolicy.CanReleaseShot(true, true, false, float.NaN, 0f, moving: true),
        "#1064 WP3: eligibility, sight, the friendly lane and a NaN angle still veto a walking shot.");
}

// #1209: a soldier gunshot passes through the victim's own Bullet Resistance exactly once, inside
// [0, raw]; the baton and an absent or older Better Armory leave the host's raw damage alone.
{
    int calls = 0;
    Func<int, int> Resisting(Func<int, int> answer) => raw => { calls++; return answer(raw); };
    // LGU 3.14.1 GetBulletDamageResistance: raw - RoundToInt(raw * percent / 100).
    int Lgu(int raw, int percent) => raw - (int)Math.Round(raw * (percent / 100f), MidpointRounding.ToEven);

    foreach (int raw in new[] { 4, 6 })   // BlacksiteCombatController's single and burst rounds
    foreach (int percent in new[] { 25, 50, 75 })
    {
        calls = 0;
        int applied = BlacksiteCombatPolicy.VictimOwnedPlayerDamage(raw, true, Resisting(d => Lgu(d, percent)));
        Check(applied == Lgu(raw, percent) && calls == 1,
            $"#1209: a {raw}-damage gunshot at {percent}% resistance applies LGU's answer once; applied={applied}, calls={calls}");
    }

    calls = 0;
    Check(BlacksiteCombatPolicy.VictimOwnedPlayerDamage(20, false, Resisting(d => 1)) == 20 && calls == 0,
        "#1209: a baton hit is not a bullet and never asks the resistance");
    Check(BlacksiteCombatPolicy.VictimOwnedPlayerDamage(6, true, null) == 6,
        "#1209: no Better Armory, or one without the resolver, applies the host's raw damage");
    Check(BlacksiteCombatPolicy.VictimOwnedPlayerDamage(6, true, Resisting(d => Lgu(d, 125))) == 0,
        "#1209: a resistance past 100% floors at nothing instead of healing");
    Check(BlacksiteCombatPolicy.VictimOwnedPlayerDamage(6, true, Resisting(d => d + 5)) == 6,
        "#1209: resistance never adds damage");
    calls = 0;
    Check(BlacksiteCombatPolicy.VictimOwnedPlayerDamage(0, true, Resisting(d => 3)) == 0 && calls == 0,
        "#1209: a zero-damage hit has nothing to resist");
}
FloodWaterRows.Run(Check);

Console.WriteLine($"PASS {checks} pure policy checks including the #874 S7.4 slime geometry ({BlacksiteHazardPolicy.SlimeFootprintRadius:0.00} m slime disc) and the #874 S10.2 sight budget ({BlacksiteSightPolicy.VisionRange:0.0}/{BlacksiteSightPolicy.VisionKeepRange:0.0} m at a {BlacksiteSightPolicy.EyeHeight(BodyCenterY,BodyHeight):0.00} m eye, {BlacksiteSightPolicy.VisualGraceSeconds:0.00} s grace, {BlacksiteSightPolicy.PredictionHorizonSeconds:0.0} s horizon).");

namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { internal enum BlacksiteSoldierTacticalRole { Leader, Pointman, Support, RearGuard } }
