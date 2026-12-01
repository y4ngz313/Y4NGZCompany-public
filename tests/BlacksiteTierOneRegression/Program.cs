using System.Collections.Generic;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;

// #1019 S5: BlacksiteBodyCollision is Unity-bound, so its solid soldier capsule radius is
// restated here as the literal BlacksiteCombatPolicy.cs:286-289 cites it at.
const float BlacksiteBodyCollision_Radius = .38f;

// #1219 F2: a visible contact in the band moves the rifleman only when his strafe cadence is due,
// and that step never outranks a remedy with its own cause, nor happens against an unseen contact.
foreach (float distance in new[] { 3.5f, 8f, 13.9f, 14f })
{
    Check(BlacksiteCombatPolicy.RepositionReason(distance, true, 0, 0, strafeDue: true) == BlacksiteRepositionReason.Strafe,
        "A due cadence steps a rifleman laterally anywhere inside the band.");
}
Check(BlacksiteCombatPolicy.RepositionReason(3f, true, 0, 0, strafeDue: true) == BlacksiteRepositionReason.TooClose
      && BlacksiteCombatPolicy.RepositionReason(17f, true, 0, 0, strafeDue: true) == BlacksiteRepositionReason.OutOfRange
      && BlacksiteCombatPolicy.RepositionReason(8f, false, 0, 0, strafeDue: true) == BlacksiteRepositionReason.LostSight
      && BlacksiteCombatPolicy.RepositionReason(8f, true, 1f, 0, strafeDue: true) == BlacksiteRepositionReason.BlockedLane
      && BlacksiteCombatPolicy.RepositionReason(8f, true, 0, BlacksiteCombatPolicy.NoEffectRounds, strafeDue: true) == BlacksiteRepositionReason.NoEffect,
    "Every remedy with its own cause outranks the cadence step.");
Check(BlacksiteCombatPolicy.FiringWalkSpeed > BlacksiteCombatPolicy.MovingShotSpeedThreshold
      && BlacksiteCombatPolicy.FiringWalkSpeed >= BlacksiteCombatPolicy.CrouchEnterSpeedThreshold
      && BlacksiteCombatPolicy.FiringWalkSpeed < BlacksiteCombatPolicy.CrouchExitSpeedThreshold,
    "A burst slows a step to a walking shot that neither drops a standing member into a crouch nor stands a crouched one up.");
foreach (float distance in new[] { 4.5f, 8f, 10.9f, 11.1f, 13.9f })
    Check(BlacksiteCombatPolicy.RepositionReason(distance, true, 0) == BlacksiteRepositionReason.None,
        "Crossing the old 11m threshold must not cause move/fire oscillation.");
Check(BlacksiteCombatPolicy.RepositionReason(3f, true, 0) == BlacksiteRepositionReason.TooClose, "Retreat when crowded.");
Check(BlacksiteCombatPolicy.RepositionReason(17f, true, 0) == BlacksiteRepositionReason.OutOfRange, "Close excessive distance.");
// #1293 R1: the brief corner peek is the perception pass's sight grace (WorldModelChecks); visible
// here is already that member's own-sight bit, so an unseen contact is a lost sightline.
Check(BlacksiteCombatPolicy.RepositionReason(8f, false, 0) == BlacksiteRepositionReason.LostSight, "Sustained occlusion permits a move.");
Check(BlacksiteCombatPolicy.RepositionReason(8f, true, .2f) == BlacksiteRepositionReason.None, "Crossing teammate does not trigger an instant shuffle.");
Check(BlacksiteCombatPolicy.RepositionReason(8f, true, 1f) == BlacksiteRepositionReason.BlockedLane, "Persistent friendly blockage needs a new position.");

foreach (bool eligible in new[] {false,true})
foreach (bool visible in new[] {false,true})
foreach (bool blocked in new[] {false,true})
foreach (float body in new[] {0f, 12f, 25f, 180f, float.NaN, float.PositiveInfinity})
foreach (float rifle in new[] {0f, 6f, 15f, 90f, float.NaN, float.PositiveInfinity})
{
    bool ready=BlacksiteCombatPolicy.CanReleaseShot(eligible,visible,blocked,body,rifle);
    bool expected=eligible && visible && !blocked && float.IsFinite(body) && float.IsFinite(rifle) && body <= 18 && rifle <= 10;
    Check(ready == expected, "Aim eligibility must match the entire target/lane/body/barrel matrix.");
}
Check(!BlacksiteCombatPolicy.CanReleaseShot(false,true,false,0,0), "Ignore cancels even a perfectly aimed shot.");
Check(!BlacksiteCombatPolicy.CanBeginEntrance(74f,0f), "Old landing destination completion cannot authorize a remote entrance.");
Check(!BlacksiteCombatPolicy.CanBeginEntrance(1f,12f), "An entrance on another floor is not close.");
Check(BlacksiteCombatPolicy.CanBeginEntrance(2f,1f), "A reachable close threshold may begin entry.");

// The first animation event wins; duplicate events and the timer cannot release it twice.
foreach (bool eventPresent in new[] {false,true})
{
    int remaining=3, fired=0; float due=.32f, last=-100f;
    for (float now=0;now<2;now+=.01f)
    {
        bool marker=eventPresent && now>=.32f && now<.4f;
        foreach (bool fromEvent in new[] {true,true,false})
        {
            if (remaining==0 || (fromEvent&&!marker)) continue;
            if (!BlacksiteCombatPolicy.CanReleaseScheduledShot(now,due,remaining==3,fromEvent)) continue;
            Check(now-last>=.119f,"Repeated animation callbacks must not double-release or accelerate a burst.");
            last=now; fired++; remaining--; due=now+.12f;
        }
    }
    Check(fired==3,"A burst fires exactly three rounds with or without an animation event.");
}
Check(!BlacksiteCombatPolicy.CanReleaseScheduledShot(.25f,.32f,true,true),"A stale early event cannot release the next action.");
Check(!BlacksiteCombatPolicy.CanReleaseScheduledShot(.35f,.32f,true,false),"Fallback leaves time for the authored marker.");
// Regression: a brief lost-contact notification used to null the target, causing SelectTarget
// to reset both acquisition and settle on the next peek. Exercise the production identity/ramp.
var acquisition = new BlacksiteCombatAcquisition();
var playerContact = new object();
var monsterContact = new object();
Check(acquisition.Select(playerContact), "The first contact begins a new acquisition.");
Check(acquisition.Observe(10f, true, .9f, .5f), "First sight begins the acquisition ramp.");
Check(!acquisition.IsComplete(10.6f), "Acquisition must still telegraph before the deadline.");
Check(!acquisition.Observe(10.65f, false, .9f, .5f), "Losing sight must not begin another ramp.");
Check(!acquisition.IsComplete(10.95f), "A matured ramp cannot authorize firing at an unseen target.");
Check(!acquisition.Select(playerContact), "Reacquiring the same identity preserves the original ramp.");
Check(!acquisition.Observe(11f, true, .9f, .5f), "A brief peek must not restart acquisition or its bark.");
Check(acquisition.IsComplete(11f), "A short occlusion must not indefinitely delay the first shot.");
acquisition.Observe(11.1f, false, .9f, .5f);
acquisition.Observe(11.4f, false, .9f, .5f);
Check(acquisition.Observe(11.8f, true, .9f, .5f), "Repeated lost-sight ticks cannot refresh the grace clock.");
Check(!acquisition.IsComplete(11.8f), "A long sight break requires another acquisition beat.");
Check(acquisition.IsComplete(12.71f), "The restarted ramp completes normally.");
Check(acquisition.Select(monsterContact), "Switching from player to monster resets acquisition.");
Check(!acquisition.IsComplete(12.72f), "A new enemy cannot inherit the player's acquired aim.");
Check(!acquisition.Observe(13f, false, .35f, .5f), "A shared but unseen target cannot begin a ramp.");
Check(!acquisition.IsComplete(15f), "Elapsed time alone cannot acquire an unseen contact.");
Check(acquisition.Observe(15f, true, .35f, .5f), "The shared contact begins acquisition when actually seen.");
Check(acquisition.IsComplete(15.36f), "The newly observed contact can acquire normally.");
acquisition.Clear();
Check(acquisition.Target == null && !acquisition.IsComplete(100f), "Expiry or ignore clears all acquisition state.");

// Regression: loss of contact must never replace a committed reload/reposition path with a hold.
// Model the decision boundary at several think rates and require both path continuity and expiry.
foreach (float step in new[] { .07f, .14f, .25f })
{
    bool pathAlive = true;
    bool resumed = false;
    for (float now = 0f; now < 5f; now += step)
    {
        bool moving = now < 2.4f;
        var action = BlacksiteCombatPolicy.NoContactAction(now <= 4f, false, moving,
            now < 1.78f, false, false, inOwnSight: false);
        if (action == BlacksiteNoContactAction.Hold || action == BlacksiteNoContactAction.FinishAction)
            pathAlive = false;
        if (moving)
            Check(pathAlive && action == BlacksiteNoContactAction.ContinueReposition,
                "An occluded reload/reposition must keep its destination at every think rate.");
        if (now > 2.4f && now <= 4f)
            Check(action == BlacksiteNoContactAction.Search, "After arrival, memory permits a bounded last-known search.");
        if (now > 4f)
            Check(action == BlacksiteNoContactAction.ResumeDuty, "Expired memory must release the soldier to its job.");
        resumed |= action == BlacksiteNoContactAction.ResumeDuty;
    }
    Check(resumed, "No-contact behavior must terminate.");
}
Check(BlacksiteCombatPolicy.NoContactAction(true, false, false, false, false, false, inOwnSight: true) == BlacksiteNoContactAction.Hold,
    "Brief occlusion preserves the firing position.");
Check(BlacksiteCombatPolicy.NoContactAction(true, false, false, false, false, false, inOwnSight: false) == BlacksiteNoContactAction.Search,
    "Sustained occlusion requests movement instead of repeated holds.");
Check(BlacksiteCombatPolicy.NoContactAction(true, false, false, false, false, true, inOwnSight: false) == BlacksiteNoContactAction.Hold,
    "A defensive-only member must not chase a lost contact.");
Check(BlacksiteCombatPolicy.NoContactAction(false, false, true, true, false, false, inOwnSight: false) == BlacksiteNoContactAction.ContinueReposition,
    "Memory expiring during a committed reload move cannot erase its path.");
Check(BlacksiteCombatPolicy.NoContactAction(false, false, false, true, false, false, inOwnSight: false) == BlacksiteNoContactAction.Hold,
    "A stationary reload still owns its bounded action.");
Check(BlacksiteCombatPolicy.NoContactAction(false, true, true, false, false, false, inOwnSight: false) == BlacksiteNoContactAction.FinishAction,
    "A committed shot or grenade retains its action ownership.");

// #874 S7.2/S7.3: the reaction-budget constants themselves, so a change to any of them fails a
// test rather than a live run. #1305 H (D5): the 1.5 s combat persistence floor is deleted with
// the utility table, and its rows with it.
float Policy(string name)
{
    var field = typeof(BlacksiteCombatPolicy).GetField(name, System.Reflection.BindingFlags.Static
        | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
    return field == null || field.FieldType != typeof(float) ? float.NaN : (float)field.GetValue(null);
}
float threatRadius = Policy("ThreatRadius");
float engagement = Policy("MaximumEngagementDistance");
Check(Math.Abs(threatRadius - 12f) < .0001f, "The threat radius is 12 m.");
Check(Math.Abs(engagement - 11f) < .0001f, "The rifle engagement ceiling is 11 m.");
// The derivation, not just the number: the threat radius is the rifle's own engagement ceiling
// plus one navigator goal re-issue, so a contact a rifle would already engage - or one that is a
// single re-issue outside it - counts as a threat for every role.
Check(threatRadius > engagement, "The threat radius is wider than the rifle engagement ceiling.");
Check(Math.Abs(threatRadius - (engagement + 1f)) < .0001f,
    "The threat radius is the engagement ceiling plus one agent step of navigator hysteresis.");
// The threat radius is above every stand-off the 2026-09-09 run measured (8.25 to 9.07 m) and is
// not a melee number: melee reach is the S2.1b gate and stays exactly where it is.
Check(threatRadius > 9.07f, "The threat radius covers the stand-offs the run actually produced.");
Check(BlacksiteCombatPolicy.BatonAttackRange < threatRadius,
    "Melee reach is the inner threat band and the threat radius the outer one.");

// The actual weapon's native measurement owns the calibration. Here the obligation is that
// arrival remains inside the gate with margin, not that a historical default never changes.
Check(BlacksiteCombatPolicy.BatonSettlesInsideGate(BlacksiteCombatPolicy.BatonStandOff, BlacksiteCombatPolicy.BatonApproachStop),
    "The settle band still lands inside the reach gate with margin at both ends.");

// #874 S10.1/S10.4: the predictive melee commit and the cover ring, pinned where the arithmetic is
// checkable without Unity.
//
// Every measured connect band contains the reach gate. Native checks independently establish
// the bands against the actual weapon at multiple frame rates and swing-start phases.
for (int swing = 0; swing < 3; swing++)
{
    Check(BlacksiteEngagementGeometry.ConnectInner(BlacksiteBodyProfile.Humanoid, swing) < BlacksiteCombatPolicy.BatonAttackMinRange
          && BlacksiteEngagementGeometry.ConnectOuter(BlacksiteBodyProfile.Humanoid, swing) > BlacksiteCombatPolicy.BatonAttackRange,
        "Each measured connect band contains the whole reach gate.");
}
// The commit test is the SAME annulus and the SAME cone, applied to the predicted range.
Check(BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, 1.90f, 0f, 0f), "A predicted 1.90 m on the nose commits.");
Check(!BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackMinRange - .01f, 0f, 0f),
    "A predicted range inside the minimum reach does not commit.");
Check(!BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackRange + .01f, 0f, 0f),
    "A predicted range outside the gate does not commit.");
Check(BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackMinRange, 0f, 0f)
      && BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackRange, 0f, 0f),
    "Both walls of the gate are inclusive, exactly as BatonInReach has them.");
Check(!BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, 1.90f, 0f, BlacksiteCombatPolicy.BatonFacingDegrees),
    "The facing cone is unchanged and still gates the commit.");
Check(!BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, 1.90f, BlacksiteCombatPolicy.BatonAttackVerticalRange, 0f),
    "The vertical limit is unchanged and still gates the commit.");
// The abort: three 30 fps frames of lead, the existing reach margin, and a window the per-frame
// committed-swing check always sees, whatever the frame phase.
Check(Math.Abs(BlacksiteCombatPolicy.SwingAbortLeadSeconds - .1f) < .0001f, "The abort lead is 0.1 s, three frames at 30 fps.");
Check(Math.Abs(BlacksiteCombatPolicy.SwingAbortMargin - BlacksiteCombatPolicy.BatonReachMargin) < .0001f,
    "The abort margin is the reach margin the envelope already spends.");
for (int swing = 0; swing < 3; swing++)
{
    float opens = BlacksiteCombatPolicy.ImpactLeadSeconds(swing) - BlacksiteCombatPolicy.SwingAbortLeadSeconds;
    float closes = BlacksiteBatonPolicy.ActiveUntil(swing);
    Check(closes - opens >= 2f / 30f,
        "The abort window is longer than two 30 fps frames.");
    Check(!BlacksiteCombatPolicy.SwingAbortWindow(swing, opens - .001f) && BlacksiteCombatPolicy.SwingAbortWindow(swing, opens),
        "The abort window opens one abort lead before the strike.");
    Check(!BlacksiteCombatPolicy.SwingAbortWindow(swing, closes),
        "The abort window closes when the hit window does; after that the swing owes its recovery frame.");
    // Inside the band, and one margin outside it, the swing plays; beyond that it is called off.
    Check(!BlacksiteCombatPolicy.ShouldAbortSwingFor(BlacksiteBodyProfile.Humanoid, swing, opens, 1.90f), "A swing that will land in the band is not aborted.");
    Check(!BlacksiteCombatPolicy.ShouldAbortSwingFor(BlacksiteBodyProfile.Humanoid, swing, opens,
            BlacksiteEngagementGeometry.ConnectOuter(BlacksiteBodyProfile.Humanoid, swing) + BlacksiteCombatPolicy.SwingAbortMargin),
        "A swing exactly one margin outside the band is not aborted.");
    Check(BlacksiteCombatPolicy.ShouldAbortSwingFor(BlacksiteBodyProfile.Humanoid, swing, opens,
            BlacksiteEngagementGeometry.ConnectOuter(BlacksiteBodyProfile.Humanoid, swing) + BlacksiteCombatPolicy.SwingAbortMargin + .01f),
        "A swing that will land past the band plus its margin is aborted.");
    Check(BlacksiteCombatPolicy.ShouldAbortSwingFor(BlacksiteBodyProfile.Humanoid, swing, opens,
            BlacksiteEngagementGeometry.ConnectInner(BlacksiteBodyProfile.Humanoid, swing) - BlacksiteCombatPolicy.SwingAbortMargin - .01f),
        "A swing that will land inside the band is aborted too.");
    Check(!BlacksiteCombatPolicy.ShouldAbortSwingFor(BlacksiteBodyProfile.Humanoid, swing, 0f, 12.63f),
        "A swing is never aborted before its abort window opens.");
}
// S10.4: every melee cover slot settles inside the reach gate, and the rifle radii are unchanged.
for (int step = 0; step < BlacksiteCombatPolicy.CoverRingSlots; step++)
{
    Check(BlacksiteCombatPolicy.BatonSettlesInsideGate(
            BlacksiteCombatPolicy.CoverRingRadius(true, step), BlacksiteCombatPolicy.BatonApproachStop),
        "Every melee cover slot settles inside the reach gate.");
    Check(Math.Abs(BlacksiteCombatPolicy.CoverRingRadius(true, step) - BlacksiteCombatPolicy.BatonStandOff) < .0001f,
        "A melee cover slot is the stand-off itself, the only radius the settle band allows.");
    Check(Math.Abs(BlacksiteCombatPolicy.CoverRingRadius(false, step) - (step < 6 ? 6f : 9f)) < .0001f,
        "The rifle cover radii are unchanged at 6 m and 9 m.");
}

// #1010 A2: the melee gate is TWO measurements and used to be one number. BatonInReach has always
// taken a range and a vertical gap separately; BlacksiteSoldierAI.Equipment fed it the 3D distance
// between transform roots, which spends the contact's height out of the horizontal reach the
// close-in actually walks. Nothing below changes a constant - every one of them is asserted
// unchanged above - it pins the arithmetic the 2026-09-12 run exposed.
//
// A contact riding a squadmate's head sits about 1.65 m up (BlacksiteVanillaMonsters.PoseCapture
// parks it on GetThreatLookTransform). With the gap spent inside the range, the furthest a member
// could stand and still open the gate was sqrt(2.17^2 - 1.65^2) = 1.41 m, while the ONLY
// destination the close-in ever issues is the 1.72 m stand-off circle - 0.31 m outside the gate it
// is walking to, so the member arrives and the gate is shut.
Check((float)Math.Sqrt(BlacksiteCombatPolicy.BatonAttackRange * BlacksiteCombatPolicy.BatonAttackRange - 1.65f * 1.65f)
        < BlacksiteCombatPolicy.BatonStandOff,
    "A 3D reach test cannot open the gate anywhere on the stand-off circle for a contact 1.65 m up, which is why the range is horizontal.");
Check(!BlacksiteCombatPolicy.BatonInReach(
        (float)Math.Sqrt(BlacksiteCombatPolicy.BatonStandOff * BlacksiteCombatPolicy.BatonStandOff + 1.65f * 1.65f), 1.65f),
    "The 3D distance from the stand-off to a contact 1.65 m up is outside the gate.");
Check(BlacksiteCombatPolicy.BatonInReach(BlacksiteCombatPolicy.BatonStandOff, 1.65f),
    "The horizontal distance to the same contact is the stand-off itself, which is inside the gate and under the vertical limit.");
Check(!BlacksiteCombatPolicy.BatonInReach(BlacksiteCombatPolicy.BatonStandOff, BlacksiteCombatPolicy.BatonAttackVerticalRange),
    "The vertical limit still gates on its own, so a horizontal range never buys height.");
Check(BlacksiteCombatPolicy.BatonInReach(BlacksiteCombatPolicy.BatonStandOff, 0f),
    "A contact on the soldier's own floor reads the same range it always did.");
// The low contact. BatonLowContactHeight names the shape the measured envelope has never covered:
// BlacksiteMeleeReachChecks sweeps a 2.5 m standing capsule and a 1.5 m crouched one whose centre
// is at 0.70 m, so a body whose whole collider is below that centre is outside every measurement
// the envelope is derived from and owes the downward capsule instead.
Check(Math.Abs(BlacksiteCombatPolicy.BatonLowContactHeight - .7f) < .0001f,
    "BatonLowContactHeight is the crouched fixture capsule's own centre height, 0.70 m.");
Check(BlacksiteCombatPolicy.BatonLowContactHeight < BlacksiteCombatPolicy.BatonAttackVerticalRange,
    "A low contact is well inside the vertical gate, so the gate was never what refused it.");
Check(.3f < BlacksiteCombatPolicy.BatonLowContactHeight,
    "The 0.30 m body the 2026-09-12 run swung at for 23 s is a low contact.");
Check(2.5f > BlacksiteCombatPolicy.BatonLowContactHeight,
    "The 2.50 m player capsule the envelope is measured with is not, so the measured envelope is untouched.");
// The overhead contact. Above this the contact is not standing on the soldier's floor, so its own Y
// is not a plane any lane can be sampled at.
Check(Math.Abs(BlacksiteCombatPolicy.BatonOverheadContactHeight - 1f) < .0001f,
    "BatonOverheadContactHeight is 1.00 m.");
Check(BlacksiteCombatPolicy.BatonOverheadContactHeight > .3f,
    "The 0.30 m floor steps the reach fixture sweeps are not overhead contacts.");
Check(BlacksiteCombatPolicy.BatonOverheadContactHeight < 1.65f,
    "A contact riding a squadmate's head is.");
Check(BlacksiteCombatPolicy.BatonOverheadContactHeight <= BlacksiteCombatPolicy.BatonAttackVerticalRange,
    "Nothing the vertical gate still admits is left on a plane the lane sweep cannot sample.");
// #1293 R3: the contact velocity is the squad table row's own; what the baton decides on is the
// rate the range changes in the actor's frame, dot(contact velocity - actor velocity, unit(toward)).
// A contact walking straight away from a standing actor at 4.6 m/s opens the range at 4.6 m/s.
Check(Math.Abs(BlacksiteContactVelocity.RadialSpeed(4.6f, 0f, 0f, 0f, 0f, 0f, 1.9f, 0f, 0f) - 4.6f) < .0001f,
    "Walking straight away opens the range at the walking speed.");
Check(BlacksiteContactVelocity.PredictRange(2f, 4.6f, .9f) > 6f, "A retreating contact is predicted well outside the gate.");
Check(BlacksiteContactVelocity.PredictRange(1f, -4.6f, .9f) == 0f && BlacksiteContactVelocity.PredictRange(2f, 4.6f, -1f) == 2f,
    "A predicted range never goes below zero, and a negative lead predicts the range now.");
// The range rate is measured in the actor's frame, so an actor closing on a laterally moving
// contact is not called off for a range it is about to leave: a contact 1.9 m ahead crossing at
// 4.6 m/s while the actor closes at 4.8 m/s has a NEGATIVE radial speed even though the contact is
// not retreating.
Check(BlacksiteContactVelocity.RadialSpeed(0f, 0f, 4.6f, 4.8f, 0f, 0f, 1.9f, 0f, 0f) < 0f,
    "An actor closing faster than the contact travels reports a closing range.");
Check(BlacksiteContactVelocity.RadialSpeed(4.6f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f) == 0f,
    "Two bodies on one point have no bearing, so no radial speed.");
// A teleport is not locomotion: twice the vanilla sprint cannot be reached by anything that walks.
Check(BlacksiteContactVelocity.MaximumTrackedSpeed > 6.6f * 1.9f,
    "The tracked speed ceiling is above twice the vanilla sprint.");
Check(BlacksiteContactVelocity.IsLocomotion(6.6f, 0f, 0f) && !BlacksiteContactVelocity.IsLocomotion(40f / .14f, 0f, 0f),
    "A sprint is locomotion; a warp is not, and is never decided on as a velocity.");

// ---------------------------------------------------------------------------------------------
// #1019 S5 block 23: the per-profile engagement invariant, asserted through the PUBLIC functions.
//
// Deliberately NOT `ArrivalToleranceFitsEveryProfile == 6`: that constant is the BUILD assertion
// and nothing reads it, so comparing it to its own definition would be vacuous. What is asserted
// here is the arithmetic the build assertion is about, re-derived per profile from MinReach,
// MaxReach, StandOff and ArrivalTolerance.
foreach (BlacksiteBodyProfile profile in Enum.GetValues(typeof(BlacksiteBodyProfile)))
{
    float min = BlacksiteEngagementGeometry.MinReach(profile);
    float max = BlacksiteEngagementGeometry.MaxReach(profile);
    float standOff = BlacksiteEngagementGeometry.StandOff(profile);
    float margin = BlacksiteEngagementGeometry.ReachMargin;
    float tolerance = BlacksiteEngagementGeometry.ArrivalTolerance;

    if (profile == BlacksiteBodyProfile.Hazard)
    {
        // A hazard is walked around, never reached: it has no gate, no ring and no hit test at all.
        Check(min == 0f && max == 0f && standOff == 0f,
            "#1019 S5: the Hazard profile has no reach gate and no stand-off.");
        Check(!BlacksiteEngagementGeometry.InReach(profile, 1f, 0f)
              && !BlacksiteEngagementGeometry.InsideMinimumReach(profile, 1f, 0f)
              && !BlacksiteEngagementGeometry.CanAttack(profile, 1f, 0f, 0f),
            "#1019 S5: nothing is ever in reach of a Hazard-profile contact.");
        Check(BlacksiteEngagementGeometry.PlaneFor(profile) == BlacksiteRingPlane.None,
            "#1019 S5: a Hazard contact has no ring plane.");
        continue;
    }

    // THE acceptance criterion: a member that has arrived anywhere its own settle allows is inside
    // the gate, both ways. This is what fails the BUILD in BlacksiteEngagementGeometry.
    Check(tolerance <= (max - min) * .5f + .0001f,
        $"#1019 S5: ArrivalTolerance {tolerance:0.000} fits inside half the {profile} band "
        + $"({min:0.00} to {max:0.00}).");
    Check(Math.Abs(standOff - (min + max) * .5f) < .0001f,
        $"#1019 S5: the {profile} stand-off is the gate's midpoint, not a chosen number.");
    Check(standOff - tolerance >= min + margin - .0001f,
        $"#1019 S5: a {profile} settle that lands SHORT is still outside the inner wall plus its margin.");
    Check(BlacksiteEngagementGeometry.SettledRange(profile) <= max - margin + .0001f,
        $"#1019 S5: a {profile} settle that lands LONG is still inside the outer wall minus its margin.");
    // The gate is a deliberate narrowing of what the weapon physically connects over, at both ends,
    // for every profile and every swing.
    for (int swing = 0; swing < 3; swing++)
    {
        Check(BlacksiteEngagementGeometry.ConnectInner(profile, swing) + margin <= min + .0001f,
            $"#1019 S5: the {profile} gate opens outside swing {swing}'s own measured inner wall.");
        // Per swing, and NOT `|| swing != 2`, which was true for swings 0 and 1 by construction and
        // therefore asserted nothing about them. The bound that holds for EVERY swing is
        // containment: the gate's outer wall is inside that swing's own measured outer wall by at
        // least the margin. The native fixture checks these recorded bands against actual hits.
        Check(max <= BlacksiteEngagementGeometry.ConnectOuter(profile, swing) - margin + .0001f,
            $"#1019 S5: the {profile} gate closes at least a margin inside swing {swing}'s own measured outer wall "
            + $"({max:0.00} against {BlacksiteEngagementGeometry.ConnectOuter(profile, swing):0.00} - {margin:0.00}).");
    }
    Check(max <= BlacksiteEngagementGeometry.SharedConnectOuter(profile) - margin + .0001f,
        $"#1019 S5: the {profile} outer wall is the shared measured band minus the margin, exactly.");
    Check(BlacksiteEngagementGeometry.SharedConnectInner(profile) + margin <= min + .0001f,
        $"#1019 S5: the {profile} inner wall is outside the shared measured band plus the margin.");
    // Two bodies have to fit: this member's own solid capsule plus the contact's.
    Check(BlacksiteBodyCollision_Radius + BlacksiteEngagementGeometry.RadiusOf(profile) <= min + .0001f,
        $"#1019 S5: a soldier body and a {profile} body both fit inside its minimum reach.");
    // The walls, the ring and the hit test are one translation of the humanoid row by the body.
    float translation = BlacksiteEngagementGeometry.RadiusOf(profile) - BlacksiteEngagementGeometry.MeasuredBodyRadius;
    Check(Math.Abs(min - (BlacksiteEngagementGeometry.HumanoidMinReach + translation)) < .0001f
          && Math.Abs(max - (BlacksiteEngagementGeometry.HumanoidMaxReach + translation)) < .0001f
          && Math.Abs(standOff - (BlacksiteEngagementGeometry.HumanoidStandOff + translation)) < .0001f,
        $"#1019 S5: the {profile} row is the humanoid row translated by its own body radius.");
    Check(BlacksiteEngagementGeometry.InReach(profile, min, 0f)
          && BlacksiteEngagementGeometry.InReach(profile, max, 0f)
          && !BlacksiteEngagementGeometry.InReach(profile, min - .01f, 0f)
          && !BlacksiteEngagementGeometry.InReach(profile, max + .01f, 0f),
        $"#1019 S5: the {profile} gate is inclusive at both walls and refuses a centimetre outside either.");
    Check(BlacksiteEngagementGeometry.InsideMinimumReach(profile, min - .01f, 0f)
          && !BlacksiteEngagementGeometry.InsideMinimumReach(profile, min, 0f),
        $"#1019 S5: inside the {profile} minimum reach is the complement of its gate, not an overlap.");
    Check(!BlacksiteEngagementGeometry.InReach(profile, standOff, BlacksiteEngagementGeometry.VerticalTolerance),
        $"#1019 S5: a {profile} contact a storey away is out of reach whatever the horizontal says.");
    Check(BlacksiteEngagementGeometry.PlaneFor(profile)
          == (profile == BlacksiteBodyProfile.Ceiling ? BlacksiteRingPlane.CarrierFeet : BlacksiteRingPlane.ContactGround),
        $"#1019 S5: the {profile} ring is sampled on the plane its contact stands on.");

    // ---------------------------------------------------------------------------------------
    // #1063 WP2: the vertical gate is ONE-SIDED, and the gap it is measured against is SIGNED.
    //
    // The refusal above - a contact a storey UP is out of reach whatever the horizontal says - is
    // the case the 1.70 m tolerance was authored for and it is unchanged. What the 2026-09-15
    // session proved is that the same number, applied to an ABSOLUTE gap, also refused every
    // contact the measurement put BELOW the member: a MouthDog whose root was 0.05 m from the
    // soldiers' own feet read a 1.94 to 2.97 m gap off a collider authored two metres up, and no
    // baton path in three deployments ever opened. A baton swung downward is goofy and it
    // connects, so only the ABOVE side is refused now.
    //
    // This is NOT the same assertion as the one above with the sign flipped: that one is true of
    // an absolute gap as well, and this one is false of it.
    //
    // The band is BOUNDED below, and the bound is the sweep's own geometry rather than the 1.70 m
    // above wall: the low-strike capsules terminate on the member's floor plane at HeadRadius, so
    // .18 m under his feet is the deepest anything the weapon lays can touch (HeadRadius); the wall
    // sits at .28 m, one ReachMargin further, on the permissive side. Past it the gate must
    // REFUSE, or the member holds, commits, whiffs and recommits forever - Firing and Acquiring are
    // retained outcomes, so nothing releases the approach. The close-in is the answer there, and it
    // already knows how: ResolveBatonLaneFloor casts down to the ground under a contact below.
    float depth = BlacksiteEngagementGeometry.VerticalDepthTolerance;
    Check(BlacksiteEngagementGeometry.InReach(profile, standOff, -(depth - .01f))
          && BlacksiteEngagementGeometry.InReach(profile, standOff, -.01f)
          && BlacksiteEngagementGeometry.InReach(profile, standOff, 0f)
          && BlacksiteEngagementGeometry.InReach(profile, standOff, BlacksiteEngagementGeometry.VerticalTolerance - .01f),
        $"#1063 WP2: a {profile} contact BELOW the member, inside the strike's own depth, is in reach on its horizontal alone.");
    Check(!BlacksiteEngagementGeometry.InReach(profile, standOff, -depth)
          && !BlacksiteEngagementGeometry.InReach(profile, standOff, -(depth + .01f))
          && !BlacksiteEngagementGeometry.InReach(profile, standOff, -12f),
        $"#1063 WP2: a {profile} contact DEEPER than the strike reaches is not in reach - it is walked down to, not swung at.");
    Check(!BlacksiteEngagementGeometry.InsideMinimumReach(profile, min - .01f, -12f)
          && !BlacksiteEngagementGeometry.InsideMinimumReach(profile, min - .01f, -depth),
        $"#1063 WP2: and it is not a back-out either, so nothing holds the {profile} close-in off its walk.");
    Check(BlacksiteEngagementGeometry.InsideMinimumReach(profile, min - .01f, -(depth - .01f)),
        $"#1063 WP2: a {profile} contact below and INSIDE the depth band is still too close, which is a back-out.");
    Check(BlacksiteEngagementGeometry.CanAttack(profile, standOff, -(depth - .01f), 0f)
          && !BlacksiteEngagementGeometry.CanAttack(profile, standOff, -depth, 0f)
          && !BlacksiteEngagementGeometry.CanAttack(profile, standOff, BlacksiteEngagementGeometry.VerticalTolerance, 0f),
        $"#1063 WP2: the {profile} attack gate has two different walls, and both of them are walls.");
    // The MouthDog case the whole issue is about: root-containing collider, member on the same
    // ground, gap effectively zero. It must stay in reach at every range the gate admits.
    Check(BlacksiteEngagementGeometry.InReach(profile, min, -.05f)
          && BlacksiteEngagementGeometry.InReach(profile, standOff, -.05f)
          && BlacksiteEngagementGeometry.InReach(profile, max, -.05f),
        $"#1063 WP2: the measured MouthDog gap of 0.05 m below is in reach across the whole {profile} gate.");
    Check(!BlacksiteEngagementGeometry.InReach(profile, standOff, float.NaN)
          && !BlacksiteEngagementGeometry.InsideMinimumReach(profile, min - .01f, float.NaN)
          && !BlacksiteEngagementGeometry.CanAttack(profile, standOff, float.NaN, 0f),
        $"#1063 WP2: an UNMEASURED gap is refused by the {profile} gate rather than admitted by it.");

    // #1063 WP2: the close-in's ring never lands a settle inside the capture ring - the profile's
    // own minimum reach, which is the contact's measured body translated out of the humanoid row.
    // Swept over every range the close-in can be handed, including the inside-minimum-reach
    // push-out branch and the far approach.
    for (float sweep = 0f; sweep <= 12f; sweep += .05f)
    {
        float lane = BlacksiteEngagementGeometry.LaneRadius(profile, sweep);
        Check(lane >= BlacksiteEngagementGeometry.MinimumLaneRadius(profile) - .0001f,
            $"#1063 WP2: the {profile} lane radius at {sweep:0.00} m is at or outside its minimum lane radius.");
        Check(lane - BlacksiteEngagementGeometry.ApproachStop - BlacksiteEngagementGeometry.SettleSlack
              >= min - .0001f,
            $"#1063 WP2: a {profile} member that settles SHORT of the lane it was issued at {sweep:0.00} m "
            + "is still outside that class's minimum reach.");
        Check(lane <= BlacksiteEngagementGeometry.SettledRange(profile) + .0001f,
            $"#1063 WP2: and the {profile} lane at {sweep:0.00} m is still capped at the far edge of the settle band.");
    }
    Check(BlacksiteEngagementGeometry.MinimumLaneRadius(profile) <= standOff + .0001f,
        $"#1063 WP2: the {profile} floor never pushes the ordinary close-in off its own stand-off circle.");
}

// #1063 WP2: the asymmetry, stated once over the predicate itself. Two walls, two derivations.
Check(BlacksiteEngagementGeometry.WithinVerticalReach(0f)
      && BlacksiteEngagementGeometry.WithinVerticalReach(BlacksiteEngagementGeometry.VerticalTolerance - .01f)
      && !BlacksiteEngagementGeometry.WithinVerticalReach(BlacksiteEngagementGeometry.VerticalTolerance)
      && !BlacksiteEngagementGeometry.WithinVerticalReach(BlacksiteEngagementGeometry.VerticalTolerance + .01f),
    "#1063 WP2: the ABOVE wall is VerticalTolerance and it is exclusive, exactly as it always was.");
Check(BlacksiteEngagementGeometry.WithinVerticalReach(-(BlacksiteEngagementGeometry.VerticalDepthTolerance - .01f))
      && !BlacksiteEngagementGeometry.WithinVerticalReach(-BlacksiteEngagementGeometry.VerticalDepthTolerance)
      && !BlacksiteEngagementGeometry.WithinVerticalReach(-1000f),
    "#1063 WP2: the BELOW wall is VerticalDepthTolerance, so depth is bounded rather than unbounded.");
Check(!BlacksiteEngagementGeometry.WithinVerticalReach(float.NaN),
    "#1063 WP2: an unmeasured gap fails both walls, which is the safe answer for a sentinel.");
// The below wall is the SWEEP's geometry and not a chosen number: the low-strike capsules
// terminate on the member's own floor plane and are laid at the weapon head's radius, so nothing
// the weapon lays reaches deeper than that radius under his feet.
Check(Math.Abs(BlacksiteEngagementGeometry.StrikeFloorDepth - BlacksiteBatonPolicy.HeadRadius) < .0001f,
    "#1063 WP2: StrikeFloorDepth is the baton head's own radius, which is where every low-strike capsule ends.");
Check(Math.Abs(BlacksiteEngagementGeometry.VerticalDepthTolerance
        - (BlacksiteEngagementGeometry.StrikeFloorDepth + BlacksiteEngagementGeometry.ReachMargin)) < .0001f,
    "#1063 WP2: the below wall is that depth plus the margin every other wall here is measured with.");
Check(BlacksiteEngagementGeometry.VerticalDepthTolerance < BlacksiteCombatPolicy.BatonLowContactHeight,
    "#1063 WP2: and it is TIGHTER than the low-contact height, so it cannot re-admit a band no capsule can touch.");
Check(BlacksiteEngagementGeometry.VerticalDepthTolerance < BlacksiteEngagementGeometry.VerticalTolerance,
    "#1063 WP2: the gate is asymmetric - a baton reaches much further up than down.");
// The Hazard row keeps its absence of a gate on BOTH sides: nothing is ever in reach of one.
Check(!BlacksiteEngagementGeometry.InReach(BlacksiteBodyProfile.Hazard, 1f, -.1f)
      && !BlacksiteEngagementGeometry.InsideMinimumReach(BlacksiteBodyProfile.Hazard, 1f, -.1f)
      && BlacksiteEngagementGeometry.MinimumLaneRadius(BlacksiteBodyProfile.Hazard) == 0f,
    "#1063 WP2: a Hazard contact is still never reached, from below or from anywhere else.");
// #1063 WP2: the close-quarters swing takes the same asymmetric view, through the profile-aware
// entry point the executor now calls.
Check(BlacksiteCombatPolicy.BatonCloseQuartersSwingFor(BlacksiteBodyProfile.Humanoid, 1,
        BlacksiteCombatPolicy.BatonAttackMinRange - .1f,
        -(BlacksiteEngagementGeometry.VerticalDepthTolerance - .01f), 0f, out _),
    "#1063 WP2: a contact just below and inside the minimum reach takes a close-quarters swing.");
Check(!BlacksiteCombatPolicy.BatonCloseQuartersSwingFor(BlacksiteBodyProfile.Humanoid, 1,
        BlacksiteCombatPolicy.BatonAttackMinRange - .1f, -12f, 0f, out _),
    "#1063 WP2: one four metres down does not - there is nothing there for the capsules to meet.");
Check(!BlacksiteCombatPolicy.BatonCloseQuartersSwingFor(BlacksiteBodyProfile.Humanoid, 1,
        BlacksiteCombatPolicy.BatonAttackMinRange - .1f, BlacksiteCombatPolicy.BatonAttackVerticalRange, 0f, out _),
    "#1063 WP2: one a storey ABOVE and inside the minimum reach still does not.");

// The gate must contain the entire arrival band plus its margin on both sides.
Check(Math.Abs(BlacksiteCombatPolicy.BatonAttackMinRange
        - (BlacksiteCombatPolicy.BatonAttackRange
           - 2f * (BlacksiteEngagementGeometry.ArrivalTolerance + BlacksiteCombatPolicy.BatonReachMargin))) < .0001f,
    "#1019 S5: BatonAttackMinRange is MaxReach - 2 * (ArrivalTolerance + ReachMargin), not a chosen number.");
Check(BlacksiteCombatPolicy.BatonAttackMinRange >= BlacksiteCombatPolicy.BatonBodySeparation,
    "#1019 S5: and it still clears the lane clearance two bodies need.");
Check(BlacksiteCombatPolicy.BatonAttackMinRange
      >= BlacksiteEngagementGeometry.MeasuredConnectInner + BlacksiteCombatPolicy.BatonReachMargin,
    "#1019 S5: and it still sits outside the measured shared inner wall plus its margin, so the weapon reaches everything the gate admits.");
Check(BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackMinRange, 0f, 0f)
      && !BlacksiteEngagementGeometry.CanAttack(BlacksiteBodyProfile.Humanoid, BlacksiteCombatPolicy.BatonAttackMinRange - .01f, 0f, 0f),
    "#1019 S5: the commit test opens exactly at the new inner wall and refuses a centimetre inside it.");
// The inward arm of BatonSettlesInsideGate, which is the half the shipped invariant never had.
Check(BlacksiteCombatPolicy.BatonStandOff - BlacksiteEngagementGeometry.ArrivalTolerance
      >= BlacksiteCombatPolicy.BatonAttackMinRange + BlacksiteCombatPolicy.BatonReachMargin - .0001f,
    "#1019 S5: the shipped stand-off's INWARD settle lands outside the inner wall plus its margin - the arm the invariant was missing.");
Check(!BlacksiteCombatPolicy.BatonSettlesInsideGate(
        BlacksiteCombatPolicy.BatonAttackMinRange + BlacksiteCombatPolicy.BatonReachMargin,
        BlacksiteCombatPolicy.BatonApproachStop),
    "#1019 S5: a ring that clears the inner wall by the margin alone is REFUSED, because its inward settle does not.");


// ---------------------------------------------------------------------------------------------
// #1019 S5 block 24: the threat table, swept. BlacksiteThreatResponsePolicy.Decide is Unity-free
// and total, so every (profile x state x role x band x context corner) is driven here rather than
// argued about - and the adversarial lens becomes an assertion instead of a claim: Ignore is
// produced ONLY by Dead and by the row for a contact this member's weapon cannot stop, and each
// of the other four intents only by the one row that may produce it. #1233 S6: HoldPosition and
// its blocked-think axis are deleted; whether a contact may be fought at all is
// BlacksiteSoldierAI.ContactEngageable, asked before this table, and the native HitContract rows pin it.
//
// The four state-producing facts a live adapter owns - a clinging flea, a captor, a stun, an
// inSpecialAnimation - cannot be reached from here; BlacksiteThreatTableChecks asserts those
// against real actors.
int tableRows = 0;
var producedIntents = new HashSet<BlacksiteThreatIntent>();
var profiles = (BlacksiteBodyProfile[])Enum.GetValues(typeof(BlacksiteBodyProfile));
var states = (BlacksiteThreatState[])Enum.GetValues(typeof(BlacksiteThreatState));
var roles = (BlacksiteEngagementRole[])Enum.GetValues(typeof(BlacksiteEngagementRole));
var bands = new[]
{
    BlacksiteThreatProximity.None, BlacksiteThreatProximity.ThreatRadius, BlacksiteThreatProximity.MeleeReach
};
foreach (var profile in profiles)
foreach (var state in states)
foreach (var role in roles)
foreach (var band in bands)
foreach (bool excluded in new[] { false, true })
foreach (bool stunnable in new[] { false, true })
foreach (var support in new[] { BlacksiteMonsterSupportLevel.Unsupported, BlacksiteMonsterSupportLevel.ExplicitStateAdapter })
foreach (bool watchClass in new[] { false, true })
foreach (bool allyCaptured in new[] { false, true })
foreach (bool contactIsCaptor in new[] { false, true })
foreach (bool inReactionRange in new[] { false, true })
foreach (bool isObserver in new[] { false, true })
foreach (bool withdrawing in new[] { false, true })
{
    // #1262 P4: every class carries the one reaction band; what decides is the weapon and the support.
    var threatClass = new BlacksiteThreatClass(profile, .4f, 2f, 0f, excluded,
        BlacksiteCombatPolicy.MonsterReactionRange, BlacksiteCombatPolicy.MonsterReactionConeDegrees, watchClass, support,
        stunnable: stunnable);
    var context = new BlacksiteSquadContext(allyCaptured, contactIsCaptor,
        isObserver, inReactionRange, withdrawing);
    var response = BlacksiteThreatResponsePolicy.Decide(in threatClass, state, role, band, in context);
    var intent = response.Intent;
    tableRows++;
    producedIntents.Add(intent);

    // The rows, in order, re-derived here rather than restated: this expectation is written from
    // the row list and compared to what the table did.
    bool known = support != BlacksiteMonsterSupportLevel.Unsupported;
    bool weaponStops = !excluded && (role != BlacksiteEngagementRole.Melee || stunnable);
    BlacksiteThreatIntent expected;
    if (state == BlacksiteThreatState.Dead) expected = BlacksiteThreatIntent.Ignore;
    else if (withdrawing && band == BlacksiteThreatProximity.None) expected = BlacksiteThreatIntent.Withdraw;
    else if (role == BlacksiteEngagementRole.Melee && allyCaptured && contactIsCaptor)
        expected = BlacksiteThreatIntent.Rescue;
    else if (known && !weaponStops && inReactionRange && !watchClass) expected = BlacksiteThreatIntent.Evade;
    else if (inReactionRange && watchClass && isObserver) expected = BlacksiteThreatIntent.Watch;
    else if (!weaponStops) expected = BlacksiteThreatIntent.Ignore;
    else expected = BlacksiteThreatIntent.Engage;
    Check(intent == expected,
        $"#1019 S5 block 24: the table's rows decide in order ({profile}/{state}/{role}/{band}, excluded={excluded}, "
        + $"stunnable={stunnable}, known={known}, watch={watchClass}/{inReactionRange}, rescue={allyCaptured}/{contactIsCaptor}, "
        + $"observer={isObserver}, withdrawing={withdrawing}): {intent} vs {expected}.");

    // The lens, as five one-way implications. Each names the ONLY row that may produce that intent.
    Check(intent != BlacksiteThreatIntent.Ignore || state == BlacksiteThreatState.Dead || !weaponStops,
        $"#1019 S5 block 24 / #1262 P4: Ignore is produced only by Dead or by a weapon that cannot stop the contact - nothing falls through "
        + $"({profile}/{state}/{role}, excluded={excluded}, stunnable={stunnable}).");
    Check(intent != BlacksiteThreatIntent.Rescue
          || (role == BlacksiteEngagementRole.Melee && allyCaptured && contactIsCaptor),
        $"#1019 S5 block 24: Rescue needs a Melee member, a captured ally and this contact as its captor "
        + $"({role}, {allyCaptured}/{contactIsCaptor}).");
    Check(intent != BlacksiteThreatIntent.Watch || (watchClass && inReactionRange && isObserver),
        $"#1019 S5 block 24: Watch is the coil-head's own observer and nobody else ({watchClass}/{inReactionRange}/{isObserver}).");
    Check(intent != BlacksiteThreatIntent.Evade || (known && !weaponStops && inReactionRange && !watchClass),
        $"#1262 P4: Evade is a known class this member's weapon cannot stop, seen in its band, and nothing else "
        + $"({known}/{weaponStops}/{inReactionRange}/{watchClass}).");
    Check(intent != BlacksiteThreatIntent.Withdraw || (withdrawing && band == BlacksiteThreatProximity.None),
        $"#1019 S5 block 24: Withdraw needs a withdrawing member with nothing in its threat band ({withdrawing}, {band}).");

    // The response's own shape follows the intent: a ring and a gate exist exactly when the member
    // is being sent at the contact.
    bool engages = intent == BlacksiteThreatIntent.Engage || intent == BlacksiteThreatIntent.Rescue;
    Check(response.ApproachRing.HasRing == (engages && profile != BlacksiteBodyProfile.Hazard),
        $"#1019 S5 block 24: a ring exists exactly when the member is sent at a reachable contact ({intent}/{profile}).");
    Check(response.ReachGate.HasGate == (engages && profile != BlacksiteBodyProfile.Hazard),
        $"#1019 S5 block 24: and so does a reach gate ({intent}/{profile}).");
}
Check(producedIntents.Count == 6,
    $"#1019 S5 block 24: the sweep reaches all six intents, so none of the five implications above is vacuous: {producedIntents.Count}.");
Console.WriteLine($"  #1019 S5 block 24: {tableRows} threat-table rows swept, {producedIntents.Count} distinct intents produced.");

// #874 N8 (decision 7), replacing #874 WP F's "never targeted or fought; soldiers neither fight nor
// back away". The Old Bird is a class the weapons cannot hurt (EngagementRefused) WITH a reaction
// range. A baton member evades it inside that range and ignores it outside; a rifle member with
// warning fire left answers exactly as for an attackable twin - it may fire, and it is NOT sent away
// by the evade row - and once the warning is spent or the squad is attacked it evades like a baton.
// Driven as a differential against the attackable twin over every profile, state, role and band,
// the reaction sighting, the warning bit and the context corners that own rows 2 and 3, with the
// expectation re-derived from the decision rather than read back from the table. A refusal placed
// below row 7 would engage a stunned Old Bird, a warning bit read for a baton would send it at the
// Old Bird, and a warning bit that skipped the evade for everyone would stop the baton fleeing -
// each fails here.
{
    int oldBirdRows = 0, oldBirdFights = 0, oldBirdEvades = 0;
    foreach (var profile in profiles)
    foreach (var state in states)
    foreach (var role in roles)
    foreach (var band in bands)
    foreach (bool seen in new[] { false, true })
    foreach (bool warningOpen in new[] { false, true })
    foreach (bool withdrawing in new[] { false, true })
    foreach (bool allyCaptured in new[] { false, true })
    foreach (bool contactIsCaptor in new[] { false, true })
    {
        var oldBird = new BlacksiteThreatClass(profile, .4f, 2f, 0f, false,
            BlacksiteCombatPolicy.MonsterReactionRange, BlacksiteCombatPolicy.MonsterReactionConeDegrees, false,
            BlacksiteMonsterSupportLevel.NativeVisibleThreat, engagementRefused: true);
        var twin = new BlacksiteThreatClass(profile, .4f, 2f, 0f, false,
            BlacksiteCombatPolicy.MonsterReactionRange, BlacksiteCombatPolicy.MonsterReactionConeDegrees, false,
            BlacksiteMonsterSupportLevel.NativeVisibleThreat);
        var context = new BlacksiteSquadContext(allyCaptured, contactIsCaptor,
            false, seen, withdrawing, warningOpen);
        var got = BlacksiteThreatResponsePolicy.Decide(in oldBird, state, role, band, in context);
        var attackable = BlacksiteThreatResponsePolicy.Decide(in twin, state, role, band, in context);
        oldBirdRows++;
        // Rows 1 to 3 - dead, leaving with nothing in band, the committed melee rescue - precede
        // everything the class changes, and the warning fire is the rifle's alone.
        bool earlyRow = state == BlacksiteThreatState.Dead
            || (withdrawing && band == BlacksiteThreatProximity.None)
            || (role == BlacksiteEngagementRole.Melee && allyCaptured && contactIsCaptor);
        bool warningFire = role == BlacksiteEngagementRole.Rifle && warningOpen;
        BlacksiteThreatIntent expected = earlyRow || warningFire ? attackable.Intent
            : seen ? BlacksiteThreatIntent.Evade : BlacksiteThreatIntent.Ignore;
        Check(got.Intent == expected,
            $"#874 N8: the Old Bird decides {expected} ({profile}/{state}/{role}/{band}, seen={seen}, warning={warningOpen}, "
            + $"withdrawing={withdrawing}, rescue={allyCaptured}/{contactIsCaptor}): {got.Intent}.");
        if (!earlyRow && !warningFire)
            Check(!got.ApproachRing.HasRing && !got.ReachGate.HasGate,
                $"#874 N8: a member without warning fire is never sent at an Old Bird ({role}/{state}/{band}): "
                + $"ring={got.ApproachRing.HasRing}, gate={got.ReachGate.HasGate}.");
        bool fights = got.Intent == BlacksiteThreatIntent.Engage;
        Check(!fights || warningFire,
            $"#874 N8: only a rifle with warning fire left fights an Old Bird ({role}, warning={warningOpen}): {got.Intent}.");
        if (fights) oldBirdFights++;
        if (got.Intent == BlacksiteThreatIntent.Evade) oldBirdEvades++;
    }
    Check(oldBirdFights > 0 && oldBirdEvades > 0 && oldBirdFights + oldBirdEvades < oldBirdRows,
        $"#874 N8: the differential covers the warning fire, the evade and the rest ({oldBirdFights} fight, "
        + $"{oldBirdEvades} evade of {oldBirdRows}).");
    Console.WriteLine($"  #874 N8: Old Bird - {oldBirdFights} of {oldBirdRows} table rows fight it (rifle warning fire only), "
        + $"{oldBirdEvades} evade it, every other row answers as for its attackable twin or ignores it.");
}

// #874 P-S4 (2026-09-23 R3 member 5): a monster that has ACQUIRED a member - taken its pursuit
// lease - is answered from the table whether or not the member has seen it, every answer names its
// reason, and a class no authority names is evaded. The roster is the capability table's LeasedMotor rows,
// each row carrying the class facts BlacksiteThreatAdapterRegistry.Describe gives that type, and
// every row is asked UNSEEN (contactInReactionRange false): the Forest Keeper that grabbed member 5
// was never seen by him. A DecideAcquired that consulted sight would leave the Barber and the Jester
// on the Ignore row; one that fell through to row 9 for an unknown class would walk at it.
{
    string[] ignoreReasons = { "dead", "weapons-excluded", "engagement-refused" };
    string[] evadeReasons = { "weapons-excluded", "engagement-refused", "unstunnable", "unclassified" };
    const BlacksiteMonsterSupportLevel Adapter = BlacksiteMonsterSupportLevel.ExplicitStateAdapter;
    const BlacksiteMonsterSupportLevel Contact = BlacksiteMonsterSupportLevel.ContactHazard;
    var rifle = BlacksiteEngagementRole.Rifle;
    var baton = BlacksiteEngagementRole.Melee;
    // #1262 P4: every class carries MonsterReactionRange/ConeDegrees except the coil-head's 22 m watch,
    // and Stunnable is enemyType.canBeStunned - false for the Forest Keeper, which a baton evades (D4).
    var roster = new (string Name, BlacksiteBodyProfile Profile, bool Excluded, bool Stunnable, bool WatchClass,
        BlacksiteMonsterSupportLevel Support, BlacksiteThreatState State, bool Observer, BlacksiteEngagementRole Role,
        BlacksiteThreatIntent Expected, string Reason)[]
    {
        ("Forest Keeper, rifle guard (R3 member 5)", BlacksiteBodyProfile.Giant, false, false, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Forest Keeper, baton", BlacksiteBodyProfile.Giant, false, false, false, Adapter,
            BlacksiteThreatState.Chasing, false, baton, BlacksiteThreatIntent.Evade, "unstunnable"),
        ("Snare Flea on the floor", BlacksiteBodyProfile.GroundCrawler, false, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Snare Flea on the ceiling", BlacksiteBodyProfile.Ceiling, false, true, false, Adapter,
            BlacksiteThreatState.CeilingHeld, false, baton, BlacksiteThreatIntent.Engage, "attackable"),
        ("Bracken", BlacksiteBodyProfile.Humanoid, false, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Bunker Spider", BlacksiteBodyProfile.GroundCrawler, false, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Butler, hostile", BlacksiteBodyProfile.Humanoid, false, true, false, Adapter,
            BlacksiteThreatState.Hostile, false, baton, BlacksiteThreatIntent.Engage, "attackable"),
        ("Butler, passive", BlacksiteBodyProfile.Humanoid, true, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Evade, "weapons-excluded"),
        ("Eyeless Dog", BlacksiteBodyProfile.Humanoid, false, true, false, BlacksiteMonsterSupportLevel.NativeEnemyCollision,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Cadaver Bloom", BlacksiteBodyProfile.Humanoid, false, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Engage, "attackable"),
        ("Barber", BlacksiteBodyProfile.Hazard, true, true, false, Adapter,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Evade, "weapons-excluded"),
        ("Butler Bees", BlacksiteBodyProfile.Hazard, true, true, false, Contact,
            BlacksiteThreatState.Chasing, false, baton, BlacksiteThreatIntent.Evade, "weapons-excluded"),
        ("Jester, popped", BlacksiteBodyProfile.Humanoid, true, true, false, Contact,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Evade, "weapons-excluded"),
        ("Coil-Head, its observer", BlacksiteBodyProfile.Humanoid, true, true, true, Adapter,
            BlacksiteThreatState.Chasing, true, rifle, BlacksiteThreatIntent.Watch, "observer"),
        ("unregistered type", BlacksiteBodyProfile.Humanoid, false, true, false, BlacksiteMonsterSupportLevel.Unsupported,
            BlacksiteThreatState.Chasing, false, rifle, BlacksiteThreatIntent.Evade, "unclassified"),
        ("unregistered giant", BlacksiteBodyProfile.Giant, false, true, false, BlacksiteMonsterSupportLevel.Unsupported,
            BlacksiteThreatState.Chasing, false, baton, BlacksiteThreatIntent.Evade, "unclassified"),
    };
    foreach (var row in roster)
    {
        var threatClass = new BlacksiteThreatClass(row.Profile, .4f, 2f, 0f, row.Excluded,
            row.WatchClass ? 22f : BlacksiteCombatPolicy.MonsterReactionRange,
            row.WatchClass ? 68f : BlacksiteCombatPolicy.MonsterReactionConeDegrees, row.WatchClass, row.Support,
            stunnable: row.Stunnable);
        var unseen = new BlacksiteSquadContext(false, false, row.Observer, false, false);
        var response = BlacksiteThreatResponsePolicy.DecideAcquired(in threatClass, row.State, row.Role,
            BlacksiteThreatProximity.None, in unseen, out string reason);
        Check(response.Intent == row.Expected && reason == row.Reason,
            $"#874 P-S4: acquisition by the {row.Name} answers {row.Expected} ({row.Reason}): {response.Intent} ({reason}).");
    }

    // The rule over every other combination: known classes get exactly the table's answer at an
    // in-band sighting, unknown live ones are evaded, and the table's only silent answer - Ignore -
    // always names a refusal the class actually carries.
    int acquiredRows = 0;
    var acquiredIntents = new HashSet<BlacksiteThreatIntent>();
    foreach (var profile in profiles)
    foreach (var state in states)
    foreach (var role in roles)
    foreach (var band in bands)
    foreach (bool excluded in new[] { false, true })
    foreach (bool refused in new[] { false, true })
    foreach (bool watchClass in new[] { false, true })
    foreach (bool stunnable in new[] { false, true })
    foreach (var support in new[] { BlacksiteMonsterSupportLevel.Unsupported, Adapter })
    foreach (bool isObserver in new[] { false, true })
    foreach (bool withdrawing in new[] { false, true })
    {
        var threatClass = new BlacksiteThreatClass(profile, .4f, 2f, 0f, excluded,
            BlacksiteCombatPolicy.MonsterReactionRange, BlacksiteCombatPolicy.MonsterReactionConeDegrees, watchClass, support,
            refused, stunnable);
        var context = new BlacksiteSquadContext(false, false, isObserver, false, withdrawing);
        var inBand = new BlacksiteSquadContext(false, false, isObserver, true, withdrawing);
        var got = BlacksiteThreatResponsePolicy.DecideAcquired(in threatClass, state, role, band, in context, out string reason);
        acquiredRows++;
        acquiredIntents.Add(got.Intent);
        Check(!string.IsNullOrEmpty(reason), $"#874 P-S4: every acquisition answer names its reason ({profile}/{state}/{got.Intent}).");
        if (support == BlacksiteMonsterSupportLevel.Unsupported && state != BlacksiteThreatState.Dead)
        {
            Check(got.Intent == BlacksiteThreatIntent.Evade && reason == "unclassified"
                  && !got.ApproachRing.HasRing,
                $"#874 P-S4: an unclassified live hunter is evaded, never walked at ({profile}/{state}/{role}): {got.Intent} ({reason}).");
            continue;
        }
        var table = BlacksiteThreatResponsePolicy.Decide(in threatClass, state, role, band, in inBand);
        Check(got.Intent == table.Intent,
            $"#874 P-S4: a known class is answered by the table's own row at an in-band sighting ({profile}/{state}/{role}/{band}, "
            + $"excluded={excluded}, refused={refused}, stunnable={stunnable}, watch={watchClass}, observer={isObserver}): "
            + $"{got.Intent} vs {table.Intent}.");
        Check(got.Intent != BlacksiteThreatIntent.Ignore
              || (Array.IndexOf(ignoreReasons, reason) >= 0
                  && (state == BlacksiteThreatState.Dead || !BlacksiteThreatResponsePolicy.WeaponStops(in threatClass, role))),
            $"#874 P-S4: Ignore is only ever a dead contact or one this member's weapon cannot stop, and says which "
            + $"({profile}/{state}/{role}, excluded={excluded}, refused={refused}, stunnable={stunnable}): {reason}.");
        Check(got.Intent != BlacksiteThreatIntent.Evade || Array.IndexOf(evadeReasons, reason) >= 0,
            $"#1262 P4: an Evade names why the weapon cannot stop the contact ({profile}/{state}/{role}): {reason}.");
    }
    Check(acquiredIntents.Contains(BlacksiteThreatIntent.Engage) && acquiredIntents.Contains(BlacksiteThreatIntent.Evade)
          && acquiredIntents.Contains(BlacksiteThreatIntent.Watch) && acquiredIntents.Contains(BlacksiteThreatIntent.Ignore),
        $"#874 P-S4: the sweep reaches engage, evade, watch and ignore, so none of its implications is vacuous: {acquiredIntents.Count}.");
    Console.WriteLine($"  #874 P-S4: {roster.Length} roster acquisitions and {acquiredRows} swept rows each answer with a named intent; "
        + "an unclassified hunter is evaded.");
}

// #874 N8: the warning budget itself. At most WarningBurstsPerEncounter bursts per member per Old
// Bird, closed for the whole squad by one attack on any member, cleared by the round reset, and a
// full table fails toward the evade rather than toward an uncounted rifle.
{
    var memo = new BlacksiteWarningFireMemo();
    const ulong Bird = 71UL, OtherBird = 72UL, Rifle = 7201UL, Squadmate = 7202UL, Squad = 9UL, OtherSquad = 10UL;
    int cap = BlacksiteWarningFireMemo.WarningBurstsPerEncounter;
    Check(cap == 2, $"#874 N8: decision 7's \"once or twice\" is two bursts: {cap}.");
    Check(memo.MayFire(Bird, Rifle, Squad) && memo.RecordBurst(Bird, Rifle) == 1 && memo.MayFire(Bird, Rifle, Squad),
        "#874 N8: a rifle may fire at an Old Bird, and one burst leaves the second.");
    Check(memo.RecordBurst(Bird, Rifle) == cap && !memo.MayFire(Bird, Rifle, Squad),
        "#874 N8: the second burst closes it - there is no third.");
    Check(memo.MayFire(Bird, Squadmate, Squad) && memo.MayFire(OtherBird, Rifle, Squad),
        "#874 N8: the budget is per member and per Old Bird.");
    Check(memo.RecordAttack(Bird, Squad) && !memo.RecordAttack(Bird, Squad) && memo.WasAttacked(Bird, Squad),
        "#874 N8: an attack latches once per (Old Bird, squad).");
    Check(!memo.MayFire(Bird, Squadmate, Squad),
        "#874 N8: an attack on any member closes the squad's warning fire, even for a rifle that has not fired.");
    Check(memo.MayFire(Bird, Squadmate, OtherSquad) && memo.MayFire(OtherBird, Squadmate, Squad),
        "#874 N8: and only that squad's, and only at that Old Bird.");
    memo.Reset();
    Check(memo.TrackedCount == 0 && memo.MayFire(Bird, Rifle, Squad) && !memo.WasAttacked(Bird, Squad),
        "#874 N8: the round reset clears the budget and the latch.");
    for (ulong member = 0; member < BlacksiteWarningFireMemo.MaxTrackedRows; member++)
        memo.RecordBurst(Bird, 10000UL + member);
    Check(!memo.MayFire(Bird, Rifle, Squad) && memo.RecordBurst(Bird, Rifle) == cap
          && memo.TrackedCount == BlacksiteWarningFireMemo.MaxTrackedRows,
        "#874 N8: a full table closes the budget for an untracked member and never grows past its cap.");
    Console.WriteLine($"  #874 N8: warning budget - {cap} bursts per member per Old Bird, one attack closes the squad's, "
        + $"the round reset clears it, bounded at {BlacksiteWarningFireMemo.MaxTrackedRows} rows.");
}


// ---------------------------------------------------------------------------------------------
// #1020 S6 block 25: BlacksiteCombatPolicy.Outcome is TOTAL over BlacksiteFireReadiness, and all
// eight engagement outcomes are produced.
//
// #1020's own acceptance asked for "every BlacksiteFireReadiness value with no remaining producer
// after the legacy path is gone". The design note's C.4 producer table answers that the set is
// EMPTY - every one of the 28 is produced from BlacksiteCombatController, …Equipment.cs,
// BlacksiteSoldierAimPose or BlacksiteSoldierAI.GetCombatAimReadiness, all of them reached through
// TryExecuteSelectedCombat, which the one decision core calls. So S6 deletes no value and proves
// the set instead (ruling G4). #1271 S3a deleted HoldingCover with the rifle stance it named.
//
// The mapping is written out value by value rather than compared against the production switch,
// which would be a tautology. Its honest limit, stated so nobody reads more into it: an arm
// removed for one of the eleven values that legitimately answer NotArmed would be indistinguishable
// from the default arm. The count row below is what closes that - a NEW value added without an arm
// moves the count and fails here before it can silently answer NotArmed in the field.
{
    var expectedOutcome = new Dictionary<BlacksiteFireReadiness, BlacksiteEngagementOutcome>
    {
        // Acting on the contact this decision.
        { BlacksiteFireReadiness.Ready, BlacksiteEngagementOutcome.Firing },
        { BlacksiteFireReadiness.Firing, BlacksiteEngagementOutcome.Firing },
        { BlacksiteFireReadiness.GrenadeCommitted, BlacksiteEngagementOutcome.Firing },
        // In the band, not yet committed.
        { BlacksiteFireReadiness.Acquiring, BlacksiteEngagementOutcome.Aiming },
        { BlacksiteFireReadiness.Settling, BlacksiteEngagementOutcome.Aiming },
        { BlacksiteFireReadiness.Turning, BlacksiteEngagementOutcome.Aiming },
        // Moving.
        { BlacksiteFireReadiness.Repositioning, BlacksiteEngagementOutcome.Closing },
        // In position and deliberately not acting.
        { BlacksiteFireReadiness.HoldingLane, BlacksiteEngagementOutcome.Holding },
        { BlacksiteFireReadiness.Reloading, BlacksiteEngagementOutcome.Holding },
        { BlacksiteFireReadiness.Recovering, BlacksiteEngagementOutcome.Holding },
        // The contact is known and the line is refused.
        { BlacksiteFireReadiness.LostSight, BlacksiteEngagementOutcome.NoLine },
        { BlacksiteFireReadiness.FriendlyLane, BlacksiteEngagementOutcome.NoLine },
        { BlacksiteFireReadiness.SuppressionStale, BlacksiteEngagementOutcome.NoLine },
        // The contact is known and the geometry is wrong.
        { BlacksiteFireReadiness.OutOfRange, BlacksiteEngagementOutcome.OutOfBand },
        { BlacksiteFireReadiness.ApproachBlocked, BlacksiteEngagementOutcome.OutOfBand },
        // There is nothing to act on.
        { BlacksiteFireReadiness.NoTarget, BlacksiteEngagementOutcome.NoContact },
        { BlacksiteFireReadiness.Ineligible, BlacksiteEngagementOutcome.NoContact },
        // The weapon or the body cannot act: Disabled and the eleven pose, grip, animator and
        // alignment refusals.
        { BlacksiteFireReadiness.Disabled, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.PoseMissing, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.PoseNotEngaged, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.PoseBlending, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.HandsBusy, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.GripMisaligned, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.AnimatorMissing, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.AnimatorTransition, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.AnimationState, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.BodyMisaligned, BlacksiteEngagementOutcome.NotArmed },
        { BlacksiteFireReadiness.RifleMisaligned, BlacksiteEngagementOutcome.NotArmed },
    };
    var readinessValues = (BlacksiteFireReadiness[])Enum.GetValues(typeof(BlacksiteFireReadiness));
    Check(readinessValues.Length == 28 && expectedOutcome.Count == 28,
        $"#1020 S6 block 25: the readiness vocabulary is 28 values and every one is written out here "
        + $"({readinessValues.Length} declared, {expectedOutcome.Count} expected).");
    Check(readinessValues.All(expectedOutcome.ContainsKey),
        "#1020 S6 block 25: every declared readiness value has a row in the expected table, so a new "
        + "value cannot reach Outcome's default arm unnoticed.");
    var producedOutcomes = new HashSet<BlacksiteEngagementOutcome>();
    foreach (var readiness in readinessValues)
    {
        var outcome = BlacksiteCombatPolicy.Outcome(readiness);
        producedOutcomes.Add(outcome);
        Check(outcome == expectedOutcome[readiness],
            $"#1020 S6 block 25: Outcome({readiness}) is {expectedOutcome[readiness]}, not {outcome}.");
    }
    foreach (var outcome in (BlacksiteEngagementOutcome[])Enum.GetValues(typeof(BlacksiteEngagementOutcome)))
        Check(producedOutcomes.Contains(outcome),
            $"#1020 S6 block 25: {outcome} is produced by at least one readiness value, so no outcome "
            + "is dead vocabulary.");
    Check(producedOutcomes.Count == 8,
        $"#1020 S6 block 25: the 28 values collapse to all eight outcomes and no more ({producedOutcomes.Count}).");
    Console.WriteLine($"  #1020 S6 block 25: {readinessValues.Length} readiness values mapped explicitly, "
        + $"{producedOutcomes.Count} engagement outcomes all produced; Outcome's default arm is unreachable.");
}

{
    // #1065 WP4 block 26: the lethality facts of a squad-versus-monster fight. Every one of them
    // was a bare literal at a single Unity-bound call site before this block existed, which is how
    // the 2026-09-15 run reached six dead soldiers and a dog on 7 of 12 HP with nothing failing.
    //
    // Three numbers this block reasons against live in Unity-bound files and are restated here as
    // the literals their own sources cite, the same shape BlacksiteBodyCollision_Radius is restated
    // at the top of this file:
    //   DogEnemyHP            MouthDogAI's shipped enemyHP, the 12 in the run's `hp=12->7`.
    //   MonsterForceDivisor   BlacksiteSoldierAI.ApplyVanillaMonsterDamage's raw-to-force divisor.
    //   SingleShotCadence     BlacksiteCombatController's SingleRecoverySeconds .55 + AimSettleSeconds .3.
    //   BurstKillCadence      two bursts: 2 x (2 x BurstCadenceSeconds .12 + BurstRecoverySeconds .8
    //                         + AimSettleSeconds .3).
    const int DogEnemyHP = 12;
    const int MonsterForceDivisor = 25;
    const float SingleShotCadenceSeconds = .85f;
    const float BurstKillCadenceSeconds = 2f * (2f * .12f + .8f + .3f);
    const int ObservedLandedRounds = 5;
    const float ObservedKillCadenceSeconds = 21.5f / 6f;

    Check(BlacksiteCombatPolicy.RifleDamagePerRound == 2,
        $"#1065 WP4: a rifle round is worth 2 ({BlacksiteCombatPolicy.RifleDamagePerRound}).");
    Check(BlacksiteCombatPolicy.SoldierHealth == 20,
        $"#1065 WP4: a soldier has 20 hit points ({BlacksiteCombatPolicy.SoldierHealth}).");
    Check(BlacksiteCombatPolicy.SoldierHealth == 2 * 10,
        "#1065 WP4: the health call is a doubling of #937's ten, not an unrelated number.");

    // The observed failure, reproduced from the old constant and then from the new one. Five of the
    // eight rounds fired landed: at 1 the dog finished the engagement on 7 of 12 and killed six
    // soldiers; at 2 the same five rounds leave it one round from dead.
    Check(DogEnemyHP - ObservedLandedRounds * 1 == 7,
        "#1065 WP4: the 2026-09-15 log is reproduced by the literal 1 this constant replaced.");
    Check(DogEnemyHP - ObservedLandedRounds * BlacksiteCombatPolicy.RifleDamagePerRound == 2,
        "#1065 WP4: the same five landed rounds now leave a dog on 2 of 12.");
    int roundsToKillDog = (DogEnemyHP + BlacksiteCombatPolicy.RifleDamagePerRound - 1)
        / BlacksiteCombatPolicy.RifleDamagePerRound;
    Check(roundsToKillDog == 6, $"#1065 WP4: six landed rounds kill a dog ({roundsToKillDog}).");
    Check(roundsToKillDog <= BlacksiteCombatPolicy.MagazineCapacity,
        "#1065 WP4: one member kills a dog inside one magazine, so the kill never waits on a reload.");
    Check(roundsToKillDog < BlacksiteCombatPolicy.NoEffectRounds,
        "#1065 WP4: a member who is actually landing rounds on a dog kills it before the "
        + "magazine-without-effect rule could walk him out of the fight.");

    // A capture that runs its grace out is still lethal at the doubled health: the rescue window,
    // not a survivable damage number, is what WP4 added.
    Check(BlacksiteCombatPolicy.CaptureKillRawDamage / MonsterForceDivisor >= BlacksiteCombatPolicy.SoldierHealth,
        $"#1065 WP4: an expired capture applies {BlacksiteCombatPolicy.CaptureKillRawDamage / MonsterForceDivisor} "
        + $"force against {BlacksiteCombatPolicy.SoldierHealth} hit points and is still lethal.");

    // The grace. A DogGrab is NOT a branch: it takes the common capture window, which is what
    // BlacksiteVanillaMonsters.BeginCapture's removed special case used to deny it.
    Check(BlacksiteCombatPolicy.CaptureKillGraceSeconds == .65f,
        $"#1065 WP4: the common capture grace is .65 s ({BlacksiteCombatPolicy.CaptureKillGraceSeconds}).");
    Check(BlacksiteCombatPolicy.CaptureKillGraceSecondsFor(false) == BlacksiteCombatPolicy.CaptureKillGraceSeconds,
        "#1065 WP4: a dog grab - a capture whose captor does not consume its victim - gets exactly "
        + "the common grace, so a rescue swing or a killing burst has the same window it has "
        + "against a Bracken.");
    Check(BlacksiteCombatPolicy.CaptureKillGraceSecondsFor(true) == BlacksiteCombatPolicy.ConsumingCaptureKillGraceSeconds,
        "#1065 WP4: the Forest Keeper's animation-length window is the only other arm.");
    Check(BlacksiteCombatPolicy.ConsumingCaptureKillGraceSeconds > BlacksiteCombatPolicy.CaptureKillGraceSeconds,
        "#1065 WP4: the consuming window is the longer of the two, not a relabelled duplicate.");
    foreach (bool consuming in new[] { false, true })
        Check(BlacksiteCombatPolicy.CaptureKillGraceSecondsFor(consuming) > 0f,
            "#1065 WP4: no capture kind kills on the contact frame - every one of them has a window "
            + "in which a stun, a kill or a world change can release the member alive.");

    // The re-arm cooldown. It is what stops a captor's kill cadence from being travel time alone.
    Check(BlacksiteCombatPolicy.MonsterCaptureRearmSeconds > 0f,
        $"#1065 WP4: the capture re-arm cooldown is positive ({BlacksiteCombatPolicy.MonsterCaptureRearmSeconds}).");
    Check(BlacksiteCombatPolicy.MonsterCaptureRearmSeconds > BlacksiteCombatPolicy.ConsumingCaptureKillGraceSeconds,
        "#1065 WP4: the cooldown outlasts the longest grace, so a captor can never be holding one "
        + "member and already clear to take the next.");
    Check(Math.Abs(BlacksiteCombatPolicy.MonsterCaptureRearmSeconds - roundsToKillDog * SingleShotCadenceSeconds) <= .2f,
        $"#1065 WP4: the cooldown is the ~{roundsToKillDog * SingleShotCadenceSeconds:0.0} s one member needs to "
        + $"kill a dog unaided at the aimed single-fire cadence ({BlacksiteCombatPolicy.MonsterCaptureRearmSeconds}).");
    Check(BlacksiteCombatPolicy.MonsterCaptureRearmSeconds > BurstKillCadenceSeconds,
        $"#1065 WP4: the cooldown also covers a burst-paced kill ({BurstKillCadenceSeconds:0.00} s) with margin.");
    Check(BlacksiteCombatPolicy.MonsterCaptureRearmSeconds + BlacksiteCombatPolicy.CaptureKillGraceSeconds
            > ObservedKillCadenceSeconds,
        $"#1065 WP4: the floor on a captor's kill cadence now exceeds the {ObservedKillCadenceSeconds:0.00} s "
        + "per soldier the 2026-09-15 dog achieved on travel time and a 1 s re-arm.");
    Console.WriteLine($"  #1065 WP4 block 26: rifle {BlacksiteCombatPolicy.RifleDamagePerRound}/round kills a "
        + $"{DogEnemyHP} HP dog in {roundsToKillDog} landed rounds; soldier {BlacksiteCombatPolicy.SoldierHealth} HP; "
        + $"every capture grace positive and DogGrab on the common {BlacksiteCombatPolicy.CaptureKillGraceSeconds} s; "
        + $"captor re-arm {BlacksiteCombatPolicy.MonsterCaptureRearmSeconds} s.");
}


// #1083 (WP I): the combat give-up clock. The 2026-09-16 run spent five minutes, 55 baton contacts
// and 25 rifle rounds on one spore lizard whose [Shot] line read hp=3->3 every time, and nothing in
// the tree read those two numbers. WP B answered the three classes that are provably undamageable
// from vanilla source; this is the general rule behind them for bodies no class list names, while a
// hot sapsucker or a Nutcracker, whose HP does move, is never dropped at all. The Old Bird is not
// left to it: RadMechAI's immunity is a class fact (EngagementRefusedFor), ObserveDamageAttempt never
// counts it, and #874 N8's warning budget, pinned above, bounds the rounds a rifle puts into it.
//
// The production reader is BlacksiteThreatAdapterRegistry.WeaponsExcludedFor, the ONE predicate every
// weapon path asks, so an instance that has given up stops being alerted on, closed in on, swung at,
// stunned and shot at together.
{
    var memo = new BlacksiteFutileDamageMemo();
    const ulong Lizard = 41UL;
    const ulong Crawler = 42UL;

    Check(!memo.IsExcluded(Lizard), "#1083: an unseen contact is never excluded by the memo.");
    Check(!memo.RecordHit(Lizard, 3, 3), "#1083: one futile hit is an accident.");
    Check(!memo.RecordHit(Lizard, 3, 3), "#1083: two futile hits are a coincidence; the squad keeps fighting.");
    Check(!memo.IsExcluded(Lizard), "#1083: two hits must NOT exclude - the whole threshold is three.");
    Check(memo.HitsAgainst(Lizard) == 2, "#1083: and the count is the count of hits that landed on nothing.");
    Check(memo.RecordHit(Lizard, 3, 3), "#1083: the third futile hit is the give-up, and it reports the transition ONCE.");
    Check(memo.IsExcluded(Lizard), "#1083: from then on the instance is weapons-excluded for the round.");
    Check(!memo.RecordHit(Lizard, 3, 3), "#1083: a later hit on a given-up instance re-reports nothing, so the log line is once per instance.");
    Check(memo.IsExcluded(Lizard) && !memo.IsExcluded(Crawler),
        "#1083: the memo is PER INSTANCE - giving up on one spore lizard says nothing about the next contact.");

    // A monster the squad is merely losing to is not one it gives up on.
    Check(!memo.RecordHit(Crawler, 8, 8), "#1083: a crawler's first round happens to read the same HP.");
    Check(!memo.RecordHit(Crawler, 8, 8), "#1083: and a second.");
    Check(memo.HitsAgainst(Crawler) == 2, "#1083: two standing.");
    Check(!memo.RecordHit(Crawler, 8, 6), "#1083: then a round LANDS - the weapon works on this body.");
    Check(memo.HitsAgainst(Crawler) == 0, "#1083: a hit that changes HP resets the count to zero.");
    Check(!memo.RecordHit(Crawler, 6, 6), "#1083: so the clock starts again from one...");
    Check(!memo.RecordHit(Crawler, 6, 6), "#1083: ...and two...");
    Check(!memo.IsExcluded(Crawler), "#1083: ...and a monster that ever takes damage is never given up on by surprise.");
    Check(memo.RecordHit(Crawler, 6, 6), "#1083: three CONSECUTIVE futile hits is still the rule.");

    // Round reset. BlacksiteMonsterCombatAdapterRegistry.Reset() drives this, beside the sapsucker
    // latch, so next round's squad walks in with an empty memo and no opinion about anything.
    memo.Reset();
    Check(!memo.IsExcluded(Lizard) && !memo.IsExcluded(Crawler) && memo.TrackedCount == 0,
        "#1083: reset clears every row - the memo is round state and a NetworkObjectId is re-issued.");
    Check(memo.HitsAgainst(Lizard) == 0, "#1083: including the counts of instances that had not given up yet.");

    // Bounded by construction: a counting row is evicted for a newcomer, a decision never is.
    for (ulong contact = 1000; contact < 1000 + BlacksiteFutileDamageMemo.MaxTrackedContacts; contact++)
        memo.RecordHit(contact, 5, 5);
    Check(memo.TrackedCount == BlacksiteFutileDamageMemo.MaxTrackedContacts, "#1083: the memo fills to its cap.");
    memo.RecordHit(9999UL, 5, 5);
    Check(memo.TrackedCount <= BlacksiteFutileDamageMemo.MaxTrackedContacts,
        "#1083: and never past it - the memo is bounded whatever a modded spawner does.");
    for (int hit = 0; hit < BlacksiteFutileDamageMemo.FutileHitsBeforeGivingUp; hit++) memo.RecordHit(1000UL, 5, 5);
    Check(memo.IsExcluded(1000UL), "#1083: a row that reached the threshold is a decision the round holds...");
    for (ulong contact = 5000; contact < 5000 + BlacksiteFutileDamageMemo.MaxTrackedContacts; contact++)
        memo.RecordHit(contact, 5, 5);
    Check(memo.IsExcluded(1000UL), "#1083: ...and is never evicted to make room for a newcomer.");
    Console.WriteLine($"  #1083: give-up clock - {BlacksiteFutileDamageMemo.FutileHitsBeforeGivingUp} confirmed hits with "
        + $"unchanged enemyHP excludes that INSTANCE for the round, a landed hit resets the count, the round reset clears "
        + $"the memo and it never holds more than {BlacksiteFutileDamageMemo.MaxTrackedContacts} rows.");
}

// #874 Q7: the stance owner, the fire pose, the rest turn, the gesture gate and the speed table.
{
    // E2: every (intent, action, hand owner, legs-on-tree, stunned) combination against an independent oracle.
    int stanceRows = 0;
    foreach (BlacksiteHandOwner owner in Enum.GetValues(typeof(BlacksiteHandOwner)))
    foreach (bool intent in new[] { false, true })
    foreach (bool action in new[] { false, true })
    foreach (bool onTree in new[] { false, true })
    foreach (bool stunned in new[] { false, true })
    {
        var stance = BlacksiteStancePolicy.Resolve(intent, action, owner, onTree, stunned);
        bool aiming = owner == BlacksiteHandOwner.Weapon && (intent || action);
        bool slung = (owner == BlacksiteHandOwner.Incapacitated && stunned) || (owner == BlacksiteHandOwner.Traversal && !onTree);
        Check(stance.Aiming == aiming && stance.HandsUnavailable == slung,
            $"#874 Q7: stance for owner={owner}, intent={intent}, action={action}, onTree={onTree}, stunned={stunned} is "
            + $"aiming={aiming}/slung={slung}, was {stance.Aiming}/{stance.HandsUnavailable} ({stance.Reason}).");
        Check(!(stance.Aiming && stance.HandsUnavailable), "#874 Q7: a slung rifle is never also raised.");
        stanceRows++;
    }
    var stunnedStance = BlacksiteStancePolicy.Resolve(false, false, BlacksiteHandOwner.Incapacitated, true, true);
    Check(stunnedStance.HandsUnavailable && stunnedStance.Reason == BlacksiteStanceReason.Incapacitated,
        "#874 S5: a stunned member slings the rifle.");
    var seatedStance = BlacksiteStancePolicy.Resolve(false, false, BlacksiteHandOwner.Incapacitated, true, false);
    Check(!seatedStance.HandsUnavailable && seatedStance.Reason == BlacksiteStanceReason.Incapacitated,
        "#874 S5: a boarded, captured or dead member slings nothing.");
    var carryWhileTarget = BlacksiteStancePolicy.Resolve(true, false, BlacksiteHandOwner.Cargo, true, false);
    Check(!carryWhileTarget.Aiming && !carryWhileTarget.HandsUnavailable && carryWhileTarget.Reason == BlacksiteStanceReason.Cargo,
        "#874 Q7: carry-while-target neither raises nor slings: the legs stay on the tree and the Carry layer owns the arms.");
    var ladderWhileTarget = BlacksiteStancePolicy.Resolve(true, false, BlacksiteHandOwner.Traversal, false, false);
    Check(!ladderWhileTarget.Aiming && ladderWhileTarget.HandsUnavailable && ladderWhileTarget.Reason == BlacksiteStanceReason.TraversalState,
        "#874 Q7: ladder-while-target on the rungs slings the rifle and does not raise it.");
    var approachWhileTarget = BlacksiteStancePolicy.Resolve(true, false, BlacksiteHandOwner.Traversal, true, false);
    Check(!approachWhileTarget.Aiming && !approachWhileTarget.HandsUnavailable && approachWhileTarget.Reason == BlacksiteStanceReason.TraversalWalk,
        "#874 Q7: walking to the ladder foot keeps the walking legs: nothing slung, nothing raised.");
    var reload = BlacksiteStancePolicy.Resolve(false, true, BlacksiteHandOwner.Weapon, true, false);
    Check(reload.Aiming && reload.Reason == BlacksiteStanceReason.WeaponAction,
        "#874 Q7: a reload with the intent lapsed stays raised until the action ends.");
    var releasing = BlacksiteStancePolicy.Resolve(true, true, BlacksiteHandOwner.Releasing, true, false);
    Check(!releasing.Aiming && !releasing.HandsUnavailable, "#874 Q7: the carry handback neither raises nor slings.");
    var rest = BlacksiteStancePolicy.Resolve(false, false, BlacksiteHandOwner.Weapon, true, false);
    Check(!rest.Aiming && !rest.HandsUnavailable && rest.Reason == BlacksiteStanceReason.Rest, "#874 Q7: no intent and no action is the rest stance.");

    // The fire pose: RestToAim only at its end and never blending; every non-aimed state refused.
    var raise = BlacksiteAimPosePolicy.ClassifyFirePose("RestToAim");
    for (float t = 0f; t < BlacksiteAimPosePolicy.RaiseReadyNormalizedTime - .001f; t += .05f)
        Check(!BlacksiteAimPosePolicy.AcceptsFirePose(raise, t, false, true),
            $"#874 Q7: a half-raised rifle (RestToAim at {t:0.00}) is not a fire pose.");
    Check(BlacksiteAimPosePolicy.AcceptsFirePose(raise, BlacksiteAimPosePolicy.RaiseReadyNormalizedTime, false, false),
        "#874 Q7: RestToAim at the end of the raise is a fire pose.");
    Check(!BlacksiteAimPosePolicy.AcceptsFirePose(raise, .95f, true, true),
        "#874 Q7: RestToAim while blending (source or destination) is not.");
    foreach (string name in new[] { "AimToRest", "RestToSlung", "SlungToRest", "RestTurn90", "RestTurn180", "RestIdleVariant",
                 "StandingReload", "CrouchReload", "StandingGrenade", "HitQuick", "HitFull", "Signal", "Radio", "Death0",
                 "CrouchEnter", "CrouchExit", "Turn45Left", "Turn45Right", "LadderClimb" })
    foreach (float t in new[] { 0f, .5f, .95f, 1f, 3f })
    foreach (bool transitioning in new[] { false, true })
    foreach (bool overlay in new[] { false, true })
        Check(!BlacksiteAimPosePolicy.AcceptsFirePose(BlacksiteAimPosePolicy.ClassifyFirePose(name), t, transitioning, overlay),
            $"#874 Q7: {name} is never a fire pose (t={t}, transition={transitioning}, overlay={overlay}).");
    foreach (string name in new[] { "StandingAimed", "StandingFire", "WalkingFire", "RunningFire", "CrouchedLocomotion", "CrouchFire" })
        Check(BlacksiteAimPosePolicy.AcceptsFirePose(BlacksiteAimPosePolicy.ClassifyFirePose(name), 0f, true, false),
            $"#874 Q7: {name} is an aimed state and releases a shot, blending into another aimed state included.");
    var patrol = BlacksiteAimPosePolicy.ClassifyFirePose("StandingPatrol");
    Check(!BlacksiteAimPosePolicy.AcceptsFirePose(patrol, .5f, false, false) && BlacksiteAimPosePolicy.AcceptsFirePose(patrol, .5f, false, true),
        "#874 Q7: the patrol tree fires only under a fully raised Aim overlay.");
    foreach (string name in BlacksiteStancePolicy.RestStanceStateNames)
        Check(name == "RestToAim" || BlacksiteAimPosePolicy.ClassifyFirePose(name) == BlacksiteFirePoseKind.Unsupported,
            $"#874 Q7: the rest-stance state {name} is outside the fire-pose table.");

    // The in-place turn: the yaw error over 180, latched, published in every stance. Unity's sign
    // (positive = clockwise = right) for the aimed/crouched sets, mirrored for the rest set whose
    // supplied left-turning clips enter on a positive value.
    var restStance = BlacksiteStancePolicy.Resolve(false, false, BlacksiteHandOwner.Weapon, true, false);
    var aimedStance = BlacksiteStancePolicy.Resolve(true, false, BlacksiteHandOwner.Weapon, true, false);
    bool restSet = BlacksiteStancePolicy.IsRestClipSet(restStance, false);
    Check(restSet && !BlacksiteStancePolicy.IsRestClipSet(aimedStance, false) && !BlacksiteStancePolicy.IsRestClipSet(restStance, true),
        "#874 Q7: only the lowered, standing member reads the rest-turn clip set.");
    float left90 = BlacksiteStancePolicy.TurnAngle(0f, -90f, true, restSet, false, 0f);
    Check(left90 > BlacksiteStancePolicy.RestTurn90Threshold && left90 < BlacksiteStancePolicy.RestTurn180Threshold,
        $"#874 Q7: a 90-degree left turn at rest selects the left-turning RestTurn90 ({left90:0.00}).");
    Check(BlacksiteStancePolicy.TurnAngle(0f, -180f, true, restSet, false, 0f) > BlacksiteStancePolicy.RestTurn180Threshold,
        "#874 Q7: a 180-degree turn at rest selects RestTurn180.");
    Check(BlacksiteStancePolicy.TurnAngle(0f, 90f, true, restSet, false, 0f) < 0f,
        "#874 Q7: a right turn at rest is negative, the side no rest clip is authored for.");
    float aimedLeft = BlacksiteStancePolicy.TurnAngle(0f, -90f, true, false, false, 0f);
    float aimedRight = BlacksiteStancePolicy.TurnAngle(0f, 90f, true, false, false, 0f);
    Check(aimedLeft < -BlacksiteStancePolicy.AimedTurnThreshold && aimedRight > BlacksiteStancePolicy.AimedTurnThreshold,
        $"#874 Q7: an aimed (or crouched) 90-degree turn publishes |TurnAngle| > {BlacksiteStancePolicy.AimedTurnThreshold:0.000}: "
        + $"left {aimedLeft:0.00} enters Turn45Left/CrouchTurnLeft, right {aimedRight:0.00} Turn45Right/CrouchTurnRight.");
    Check(Math.Abs(BlacksiteStancePolicy.AimedTurnThreshold - .4444f) < .001f && Math.Abs(BlacksiteStancePolicy.AimedTurnExitThreshold - .1111f) < .001f,
        "#874 Q7: the aimed thresholds are the builder's 80/20 degrees over 180, as the candidate controller carries them.");
    Check(BlacksiteStancePolicy.TurnAngle(0f, 150f, true, false, false, 0f) > 140f / 180f,
        "#874 Q7: a crouched 150-degree right turn reaches CrouchTurn180.");
    Check(BlacksiteStancePolicy.TurnAngle(left90, -40f, true, restSet, false, 0f) == left90
          && BlacksiteStancePolicy.TurnAngle(aimedLeft, -40f, true, false, false, 0f) == aimedLeft,
        "#874 Q7: the turn's size is held while the body closes the error, so the turn cannot outrun the threshold.");
    Check(BlacksiteStancePolicy.TurnAngle(aimedLeft, -(BlacksiteStancePolicy.TurnDeadZoneDegrees - .5f), true, false, false, 0f) == 0f
          && BlacksiteStancePolicy.TurnDeadZoneDegrees / 180f < BlacksiteStancePolicy.AimedTurnExitThreshold,
        "#874 Q7: inside the dead zone the turn is cleared, which is inside every exit threshold.");
    Check(BlacksiteStancePolicy.TurnAngle(left90, -40f, false, restSet, false, 0f) == 0f,
        "#874 Q7: no facing request, no turn.");
    Check(BlacksiteStancePolicy.TurnAngle(0f, -90f, true, restSet, true, 0f) == 0f
          && BlacksiteStancePolicy.TurnAngle(0f, -90f, true, false, false, BlacksiteLocomotionSpeedTable.StationaryBlend) == 0f,
        "#874 Q7: a slung member and a moving one publish no turn; every turn transition is authored on Speed < .05.");
    for (float error = -720f; error <= 720f; error += 7.5f)
        Check(Math.Abs(BlacksiteStancePolicy.TurnAngle(0f, error, true, false, false, 0f)) <= 1f,
            "#874 Q7: TurnAngle stays in the [-1, 1] range the controller's normalised thresholds are written in.");

    // #874 (2026-09-25): the patrol look-around is one left turn sized for RestTurn90.
    float lookMin = BlacksiteStancePolicy.PatrolLookMinimumDegrees;
    Check(Math.Abs(lookMin - 84.2f) < .01f, $"#874: the smallest patrol look is RestTurn90's 79.2 degrees plus 5 ({lookMin:0.0}).");
    foreach (var (outward, look) in new[] { (-45f, -lookMin), (-95f, -95f), (45f, 45f), (0f, 0f) })
        Check(Math.Abs(BlacksiteStancePolicy.PatrolLookYaw(outward) - look) < .001f,
            $"#874: an outward at {outward:0} degrees is looked at {look:0.0} degrees (got {BlacksiteStancePolicy.PatrolLookYaw(outward):0.0}).");
    float lookTurn = BlacksiteStancePolicy.TurnAngle(0f, BlacksiteStancePolicy.PatrolLookYaw(-45f), true, restSet, false, 0f);
    Check(lookTurn > BlacksiteStancePolicy.RestTurn90Threshold && lookTurn < BlacksiteStancePolicy.RestTurn180Threshold
          && BlacksiteStancePolicy.TurnAngle(lookTurn, -(BlacksiteStancePolicy.TurnDeadZoneDegrees + 1f), true, restSet, false, 0f) == lookTurn
          && BlacksiteStancePolicy.TurnAngle(lookTurn, -(BlacksiteStancePolicy.TurnDeadZoneDegrees - 1f), true, restSet, false, 0f) == 0f,
        $"#874: the patrol look enters RestTurn90 ({lookTurn:0.000}), holds through the turn and clears in the dead zone.");
    Check(BlacksiteStancePolicy.IdleTurnRate(true) == BlacksiteStancePolicy.RestTurnDegreesPerSecond
          && BlacksiteStancePolicy.IdleTurnRate(false) == BlacksiteStancePolicy.FacingTurnDegreesPerSecond,
        "#874: a lowered, standing rifle turns at the rest clip's rate; every other stance keeps the fast turn.");
    Check(lookMin / BlacksiteStancePolicy.IdleTurnRate(true) < 1.97f,
        "#874: the patrol look finishes inside the 1.97 s RestTurn90 clip, so TurnAngle is cleared before the clip returns.");
    for (int seed = -8; seed <= 8; seed++)
    {
        float after = BlacksiteStancePolicy.IdleVariantAfterSeconds(seed);
        Check(after >= 4f && after <= 7f, $"#874: the idle variant waits 4-7 s (seed {seed}: {after:0.0}).");
    }
    Check(BlacksiteStancePolicy.IdleVariantAfterSeconds(4) != BlacksiteStancePolicy.IdleVariantAfterSeconds(5),
        "#874: two guards on consecutive member indices do not play the idle variant in step.");
    Check(!BlacksiteStancePolicy.IdleVariantDue(3.99f, 0, true, true, false)
          && BlacksiteStancePolicy.IdleVariantDue(4f, 0, true, true, false)
          && !BlacksiteStancePolicy.IdleVariantDue(4.5f, 1, true, true, false)
          && BlacksiteStancePolicy.IdleVariantDue(5f, 1, true, true, false),
        "#874: the idle variant is due exactly at the member's seeded stillness.");
    Check(!BlacksiteStancePolicy.IdleVariantDue(30f, 0, false, true, false)
          && !BlacksiteStancePolicy.IdleVariantDue(30f, 0, true, false, false)
          && !BlacksiteStancePolicy.IdleVariantDue(30f, 0, true, true, true),
        "#874: the idle variant never plays outside StandingPatrol, off the rest set, or slung.");
    // #874 (2026-09-25): the idle facing rule. A moving (held) member turns at once at the old rate;
    // a standing one settles first, then turns at its stance's idle rate.
    Check(BlacksiteStancePolicy.IdleFacingMode(true, 0f, true, out float movingRate) == BlacksiteIdleFacingMode.TurnNow
          && movingRate == 240f
          && BlacksiteStancePolicy.IdleFacingMode(true, 0f, false, out float movingAimedRate) == BlacksiteIdleFacingMode.TurnNow
          && movingAimedRate == 240f,
        "#874: a moving held member (the entrance closer) turns immediately at 240 deg/s, whatever its stance.");
    Check(BlacksiteStancePolicy.IdleFacingMode(false, .1f, true, out _) == BlacksiteIdleFacingMode.Settle
          && BlacksiteStancePolicy.IdleFacingMode(false, .1f, false, out _) == BlacksiteIdleFacingMode.Settle,
        "#874: a member standing still for 0.1 s is still settling.");
    Check(BlacksiteStancePolicy.IdleFacingMode(false, .3f, true, out float restRate) == BlacksiteIdleFacingMode.TurnNow
          && restRate == 68f,
        "#874: a lowered rifle still for 0.3 s turns at the rest clip's 68 deg/s.");
    Check(BlacksiteStancePolicy.IdleFacingMode(false, .3f, false, out float aimedRate) == BlacksiteIdleFacingMode.TurnNow
          && aimedRate == 240f,
        "#874: an aimed rifle or a baton still for 0.3 s turns at 240 deg/s.");
    Check(Math.Abs(BlacksiteStancePolicy.IdleTurnSettleSeconds - .24f) < .0001f
          && BlacksiteStancePolicy.IdleFacingMode(false, BlacksiteStancePolicy.IdleTurnSettleSeconds, true, out _) == BlacksiteIdleFacingMode.TurnNow,
        "#874: the settle is twice the 0.12 s float damping and ends exactly there.");
    float stimulusHold = BlacksiteStancePolicy.FacingHoldFor(.24f, 90f, BlacksiteStancePolicy.RestTurnDegreesPerSecond);
    Check(stimulusHold >= 1.66f && stimulusHold > .5f,
        $"#874: a 90-degree look from a fresh stop on the rest set holds long enough to finish ({stimulusHold:0.00} s >= 1.66 s).");
    Check(Math.Abs(BlacksiteStancePolicy.FacingHoldFor(-1f, 0f, 240f) - BlacksiteStancePolicy.FacingHoldMarginSeconds) < .0001f,
        "#874: a settle already served and a turn already finished leave only the margin.");
    // #874 (2026-09-25): the idle variant is cancelled by a walk or a turn, never by standing still.
    Check(BlacksiteStancePolicy.IdleVariantCancel(true, true, false, true, false),
        "#874: moving during RestIdleVariant cancels it.");
    Check(BlacksiteStancePolicy.IdleVariantCancel(true, false, true, true, false),
        "#874: turning during RestIdleVariant cancels it.");
    Check(BlacksiteStancePolicy.IdleVariantCancel(true, false, false, false, false),
        "#874: leaving the standing rest set (crouched, dead, stunned, off Rest) cancels it.");
    Check(!BlacksiteStancePolicy.IdleVariantCancel(true, false, false, true, false),
        "#874: standing still at rest lets the variant play out.");
    Check(!BlacksiteStancePolicy.IdleVariantCancel(true, true, true, false, true)
          && !BlacksiteStancePolicy.IdleVariantCancel(false, true, true, false, false),
        "#874: an authored exit (Aiming, HandsUnavailable) is the controller's, and nothing cancels outside the variant.");

    // E1: a gesture never replaces a moving blend, and the blend never reads a gesture.
    foreach (bool signal in new[] { false, true })
    foreach (BlacksiteHandOwner owner in Enum.GetValues(typeof(BlacksiteHandOwner)))
    foreach (bool engaged in new[] { false, true })
    for (float speed = 0f; speed <= 1f; speed += .01f)
    {
        bool allowed = BlacksiteStancePolicy.AllowsGesture(signal, false, owner, engaged, speed);
        bool expected = owner == BlacksiteHandOwner.Weapon && speed < BlacksiteLocomotionSpeedTable.StationaryBlend && (!signal || !engaged);
        Check(allowed == expected, $"#874 Q7: gesture signal={signal}, owner={owner}, engaged={engaged}, speed={speed:0.00}.");
        Check(!BlacksiteStancePolicy.AllowsGesture(signal, true, owner, engaged, speed), "#874 Q7: a baton member has no rifle gesture.");
    }
    for (float vz = -6f; vz <= 6f; vz += .05f)
    {
        BlacksiteLocomotionSpeedTable.Blend(0f, vz, BlacksiteLocomotionSpeedTable.NormalRoleSpeed, out _, out float mz, out float s);
        if (BlacksiteStancePolicy.AllowsGesture(false, false, BlacksiteHandOwner.Weapon, false, s))
            Check(Math.Abs(mz) < BlacksiteLocomotionSpeedTable.StationaryBlend,
                $"#874 Q7: a gesture is only accepted where MoveZ is already at the tree's centre ({vz:0.00} m/s).");
    }

    // E3: the one speed table reproduces the controller calibration record, in its row order.
    float[] calibrated =
    {
        .847f, .463f, 1.076f, 1.855f,
        .400f, .600f, .580f, .733f, .733f, 1.145f, 1.264f, 1.264f, 1.975f, 1.025f, .990f,
        .942f, 1.712f, .492f, .492f, .495f,
    };
    Check(calibrated.Length == BlacksiteLocomotionSpeedTable.Children.Length, "#874 Q7: one calibration row per blend child.");
    for (int i = 0; i < calibrated.Length; i++)
    {
        var child = BlacksiteLocomotionSpeedTable.Children[i];
        float rate = BlacksiteLocomotionSpeedTable.CalibratedRate(child.GroundSpeed, child.X, child.Z);
        Check(Math.Abs(rate - calibrated[i]) <= .0015f,
            $"#874 Q7: {child.Tree}/{child.Clip}@({child.X}, {child.Z}) rate {rate:0.000} is the calibrated {calibrated[i]:0.000}.");
    }
    Check(BlacksiteLocomotionSpeedTable.RoleSpeed(false) == 3.6f && BlacksiteLocomotionSpeedTable.RoleSpeed(true) == 4.8f,
        "#874 Q7: the role speeds are the table's.");
    Check(Math.Abs(BlacksiteLocomotionSpeedTable.AnimatorSpeed(BlacksiteLocomotionSpeedTable.ReferenceSpeed) - 1f) < 1e-6f,
        "#874 Q7: at the reference speed the calibrated clock is 1.");
    Check(Math.Abs(BlacksiteLocomotionSpeedTable.BatonAnimatorSpeed(BlacksiteLocomotionSpeedTable.NormalRoleSpeed) - 1f) < 1e-6f,
        "#874 Q7: the uncalibrated baton trees play at their authored rate at the ordinary role speed.");
    // Same velocity, same MoveX/MoveZ, same stride in both standing trees: a stance change never re-normalises.
    int sharedPoints = 0;
    foreach (float role in new[] { BlacksiteLocomotionSpeedTable.NormalRoleSpeed, BlacksiteLocomotionSpeedTable.UrgentRoleSpeed })
    foreach (var restChild in BlacksiteLocomotionSpeedTable.Children)
    {
        if (restChild.Tree != "StandingPatrol") continue;
        float vx = restChild.X * role, vz = restChild.Z * role;
        BlacksiteLocomotionSpeedTable.Blend(vx, vz, role, out float mx, out float mz, out _);
        Check(Math.Abs(mx - restChild.X) < 1e-4f && Math.Abs(mz - restChild.Z) < 1e-4f,
            $"#874 Q7: {vx:0.00},{vz:0.00} m/s at role {role} blends onto ({restChild.X}, {restChild.Z}).");
        float speed = (float)Math.Sqrt(vx * vx + vz * vz);
        Check(Math.Abs(BlacksiteLocomotionSpeedTable.StrideSpeed(restChild, role) - speed) <= .01f * speed,
            $"#874 Q7: the rest child {restChild.Clip} strides at the body's {speed:0.00} m/s.");
        foreach (var aimedChild in BlacksiteLocomotionSpeedTable.Children)
        {
            if (aimedChild.Tree != "StandingAimed" || aimedChild.X != restChild.X || aimedChild.Z != restChild.Z) continue;
            Check(Math.Abs(BlacksiteLocomotionSpeedTable.StrideSpeed(aimedChild, role) - speed) <= .01f * speed,
                $"#874 Q7: the aimed child {aimedChild.Clip} at the same point strides at the same {speed:0.00} m/s.");
            sharedPoints++;
        }
    }
    Check(sharedPoints == 6, $"#874 Q7: the three aimed centre-axis points (run, both backward walks) are rest points too, at both role speeds ({sharedPoints}).");
    Console.WriteLine($"  #874 Q7: {stanceRows} stance rows, the fire-pose table, the rest turn, the gesture gate and "
        + $"{BlacksiteLocomotionSpeedTable.Children.Length} calibrated blend children.");
}

// #1219 E4: the stroll capability. The synthetic trees carry the #1283 S3b five-node StandingPatrol
// (the rest children only); the sampler blends by inverse-square distance, which plays a child alone
// on its own point like Unity's gradient band.
{
    var q7 = new StrollTree(("RifleIdle", 0f, 0f), ("RestWalkForward", 0f, .55f), ("RestRunForward", 0f, 1f),
        ("RestWalkBackward", 0f, -.58f), ("RestWalkBackward", 0f, -1f));
    float radius = BlacksiteLocomotionSpeedTable.StrollBlendRadius;

    var rest = BlacksiteLocomotionSpeedTable.SelectStroll(q7);
    Check(rest.IsValid && rest.RunWeight <= BlacksiteLocomotionSpeedTable.StrollRunSelectWeight,
        "#1219 E4: a tree with RestWalkForward strolls straight onto its walk child.");

    // A forward stroll, written through the production blend, lands on the probed point.
    {
        BlacksiteLocomotionSpeedTable.Blend(0f, BlacksiteLocomotionSpeedTable.StrollSpeed, BlacksiteLocomotionSpeedTable.NormalRoleSpeed,
            out float sx, out float sz, out float strollSpeed);
        BlacksiteLocomotionSpeedTable.StrollBlend(rest, ref sx, ref sz);
        q7.Sample(sx, sz);
        Check(sx == 0f && Math.Abs(sz - strollSpeed) < 1e-4d,
            $"#1219 E4: the stroll blends straight ahead with its magnitude kept ({sx:0.000}, {sz:0.000}).");
        Check(q7.Weight("RestRunForward") <= BlacksiteLocomotionSpeedTable.MaxStrollRunWeight && q7.Weight("RestWalkForward") >= BlacksiteLocomotionSpeedTable.MinStrollWalkWeight,
            $"#1219 E4: a forward stroll on {rest.Name} weights RestWalkForward {q7.Weight("RestWalkForward"):0.00} and RestRunForward {q7.Weight("RestRunForward"):0.00}.");
    }

    // #1283 S3a: the heading is replaced, not shaped. On a centre-walk tree every heading, including the
    // strafes and the backward walks, stays on the rest axis, scaled by clamp(2cos, -1, 1)
    // (SF2): full radius within 60 deg of the facing or its reverse, and no fore/aft flip across 90 deg.
    {
        string offAxis = null;
        foreach (float r in new[] { .3f, .55f, 1f })
        for (int degrees = 0; degrees < 360 && offAxis == null; degrees += 5)
        {
            double a = degrees * Math.PI / 180d;
            float x = r * (float)Math.Sin(a), z = r * (float)Math.Cos(a), mx = x, mz = z;
            BlacksiteLocomotionSpeedTable.StrollBlend(rest, ref mx, ref mz);
            double expectedZ = r * Math.Max(-1d, Math.Min(1d, 2d * Math.Cos(a)));
            if (Math.Abs(mx) >= 1e-6f || Math.Abs(mz - expectedZ) >= 1e-4d)
                offAxis = $"{degrees} deg at {r}: ({x:0.000}, {z:0.000}) -> ({mx:0.000}, {mz:0.000}), expected z {expectedZ:0.000}";
        }
        // Continuity: a sideways drift either side of 90 deg must not snap between the forward and backward walks.
        foreach (int degrees in new[] { 89, 91 })
        {
            if (offAxis != null) break;
            double a = degrees * Math.PI / 180d;
            float mx = .55f * (float)Math.Sin(a), mz = .55f * (float)Math.Cos(a);
            BlacksiteLocomotionSpeedTable.StrollBlend(rest, ref mx, ref mz);
            if (Math.Abs(mz) >= .05f || Math.Abs(mx) >= 1e-6f)
                offAxis = $"{degrees} deg at 0.55 snaps fore/aft: ({mx:0.000}, {mz:0.000})";
        }
        Check(offAxis == null, $"#1283 S3a: a non-aiming patrol on a centre-walk tree stays on its rest axis at every heading, fore/aft continuous across 90 deg{(offAxis == null ? "" : " (" + offAxis + ")")}.");
    }
    var mixed = new StrollTree(("RifleIdle", 0f, 0f), ("RestWalkForward", 0f, .55f), ("RunForward", 0f, 1f));
    var mixedCapability = BlacksiteLocomotionSpeedTable.SelectStroll(mixed);
    Check(mixedCapability.IsValid && mixedCapability.Name == "RestWalkForwardLegacyRun",
        "#1219 E4: adding RestWalkForward selects it even when the controller retains the legacy run child.");

    // Membership, not presence: a controller that plays the named clips anywhere but their own points,
    // or has no run child on the forward axis, carries no stroll row.
    var misplaced = new StrollTree(("RifleIdle", 0f, 0f), ("RunForward", 0f, 1f), ("WalkForwardRight", 1f, 0f),
        ("WalkForwardLeft", -1f, 0f), ("RestWalkForward", 0f, -1f), ("WalkBackward", 0f, -.58f));
    Check(!BlacksiteLocomotionSpeedTable.SelectStroll(misplaced).IsValid,
        "#1219 E4: walk clips off their table points are not the stroll's children.");
    var runless = new StrollTree(("RifleIdle", 0f, 0f), ("RestWalkForward", 0f, .55f), ("SprintForward", 0f, 1f));
    Check(!BlacksiteLocomotionSpeedTable.SelectStroll(runless).IsValid,
        "#1219 E4: a tree without the table's run child at (0, 1) is rejected, not assumed.");
    float noneX = .3f, noneZ = radius;
    BlacksiteLocomotionSpeedTable.StrollBlend(BlacksiteStrollCapability.None, ref noneX, ref noneZ);
    Check(noneX == .3f && noneZ == radius, "#1219 E4: with no capability the blend is written as authored.");
}

Console.WriteLine($"PASS: {Checks.Passed} Blacksite combat, continuity, aim, entrance, shot-sequencing, threat-arbitration, lethality and predictive-melee checks.");

// #1219 E4: a StandingPatrol tree as named children at blend points. A sample on a child's point
// plays that point alone; elsewhere the weights fall off with the squared distance.
sealed class StrollTree : IBlacksiteBlendSampler
{
    private readonly (string Clip, float X, float Z)[] _children;
    private readonly float[] _weights;

    internal StrollTree(params (string Clip, float X, float Z)[] children)
    {
        _children = children;
        _weights = new float[children.Length];
    }

    public void Sample(float moveX, float moveZ)
    {
        float total = 0f;
        int exact = -1;
        for (int i = 0; i < _children.Length; i++)
        {
            float dx = moveX - _children[i].X, dz = moveZ - _children[i].Z;
            float distance = dx * dx + dz * dz;
            if (distance < 1e-8f) { exact = i; break; }
            _weights[i] = 1f / distance;
            total += _weights[i];
        }
        for (int i = 0; i < _weights.Length; i++)
            _weights[i] = exact >= 0 ? (i == exact ? 1f : 0f) : _weights[i] / total;
    }

    public float Weight(string clip)
    {
        float weight = 0f;
        for (int i = 0; i < _children.Length; i++)
            if (_children[i].Clip == clip) weight += _weights[i];
        return weight;
    }
}
