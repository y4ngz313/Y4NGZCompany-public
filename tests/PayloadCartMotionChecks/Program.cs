using System;
using Y4NGZCompany.Contracts.Payload;

namespace PayloadCartMotionChecks
{
    /// <summary>
    /// Headless checks for the Payload cart motion policy (#1003). The runtime feeds these routines
    /// wheel-probe masks from PayloadCartGroundSampler (FL=1, FR=2, RL=4, RR=8) and root heights in
    /// metres; here both are hand-built, which is why the policy lives in a pure arithmetic file.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("an unsampled pose ahead is a ledge", UnsampledPoseIsLedge);
            Run("keeping all four wheels is not a ledge", AllWheelsIsNotLedge);
            Run("losing any single wheel is a ledge", SingleMissingWheelIsLedge);
            Run("a cart already on three wheels may step level or better", ThreeWheelCartMayStep);
            Run("a cart already on three wheels may not lose another", ThreeWheelCartMayNotLoseMore);
            Run("a diagonal cart keeps its two wheels and regains the rest", DiagonalCartSteps);
            Run("the rule is exactly the loss of a wheel that has floor", LedgeIsWheelLoss);
            Run("support needs a diagonal, not an axle or a side", SupportNeedsDiagonal);
            Run("support rejects one wheel and no wheels", SupportRejectsSparseMasks);
            Run("grounding allows a step up only when already grounded", GroundingStepHeight);
            Run("grounding refuses a drop past the snap distance", GroundingSnapDistance);
            Run("grounding refuses an unstable mask at any height", GroundingNeedsStableSupport);
            Run("the alignment projection is a cosine and never negative", NpcAlignment);
            Run("the write-off watchdog drops its strikes and threshold on the round-over edge", KillZoneRoundBoundaryReset);
            Run("the write-off watchdog re-resolves its threshold on the next moon", KillZoneRearmsPerRound);
            Run("the push walk cycle only reverses for a body that is being pulled backwards", PushWalkDirection);
            Run("the coupled haul speed law has no brake band and no cliff", NpcCoupledHaulSpeedLaw);
            Run("a cart a quarter turn off its route turns on the spot and then hauls", NpcCoupledHaulTurnsThenHauls);
            Run("a handle-anchored turn holds the pusher inside the leash through a 180-degree re-target", NpcHandlePivotHoldsTheLeash);
            Run("the handle is an exact invariant of the pivot and the yaw it advances", NpcHandlePivotAlgebra);
            Run("a refused swing is refined only when it took nothing at all", NpcPivotRefinesOnlyWhenRefused);
            Run("a planned manoeuvre whose endpoints fit but whose swept rotation collides is refused", NpcSweptManoeuvreRefused);
            Run("a planned run whose endpoints fit but whose swept travel collides is refused", NpcSweptRunRefused);
            Run("a clear manoeuvre is admitted whole and keeps the handle under the pusher", NpcClearManoeuvreAdmitted);
            Run("two blocked releases from the same pose with no cart route latch the stuck verdict, once", StuckVerdictLatchesOnTheSecondSamePoseRelease);
            Run("a blocked release from a changed pose re-arms at the new pose instead of latching", StuckVerdictChangedPoseRearms);
            Run("a proven cart route from the pose disarms the stuck verdict", StuckVerdictRouteProofDisarms);
            Run("same XZ but different Y is a new pose and re-arms rather than latches", StuckVerdictVerticalChangeRearms);
            Run("a route leg is taken at whichever chassis heading is the smaller turn", RouteChassisYawPicksNearerAxis);
            Run("push look turns at most 100 degrees either side of facing the cart, and not while the cart is out of reach", PushLookClampsYawOnlyWithHandleInReach);

            if (_failed == 0)
            {
                Console.WriteLine($"Payload cart motion checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Payload cart motion checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // #1219 D1: the cart travels along -local Z with the handle trailing, or backs along +Z. A
        // route leg must never ask the chassis for more than a quarter turn.
        private static void RouteChassisYawPicksNearerAxis()
        {
            float Yaw(float current, float x, float z) => PayloadCartMotionMath.RouteChassisYaw(current, x, z);
            Assert(Math.Abs(Yaw(0f, 0f, -1f)) < 1e-3f, "travelling -Z from yaw 0 keeps yaw 0 (hauled forward)");
            Assert(Math.Abs(Yaw(0f, 0f, 1f)) < 1e-3f, "travelling +Z from yaw 0 backs the cart instead of turning 180");
            float east = Yaw(0f, 1f, 0f);
            Assert(Math.Abs(Math.Abs(east) - 90f) < 1e-3f, $"a sideways leg is exactly a quarter turn, got {east}");
            float slight = Yaw(170f, 0f, -1f);
            Assert(Math.Abs(PayloadCartMotionMath.DeltaDegrees(170f, slight)) <= 10f + 1e-3f,
                $"a cart at 170 degrees reverses along -Z with a 10 degree correction, got {slight}");
            for (int deg = -180; deg < 180; deg += 7)
            {
                double r = deg * Math.PI / 180d;
                float turned = Yaw(33f, (float)Math.Sin(r), (float)Math.Cos(r));
                Assert(Math.Abs(PayloadCartMotionMath.DeltaDegrees(33f, turned)) <= 90f + 1e-3f,
                    $"leg bearing {deg} asked for more than a quarter turn ({turned})");
            }
            Assert(Yaw(42f, 0f, 0f) == 42f, "a zero-length leg keeps the yaw");
        }

        // #1219 D3: half a chassis, the same-pose measure the cart passes. The rule never reads the
        // cart's own extents, so any positive value exercises it.
        private const float HalfChassis = .7f;

        private static void StuckVerdictLatchesOnTheSecondSamePoseRelease()
        {
            var verdict = new PayloadCartStuckVerdict();
            Assert(!verdict.Latched && !verdict.Armed && verdict.Token == "none", "a fresh cart has no verdict");
            Assert(!verdict.NoteBlockedRelease(11.7f, 0f, -70.9f, HalfChassis, false), "one blocked release is not a verdict");
            Assert(verdict.Armed && !verdict.Latched && verdict.Token == "armed", "the first blocked release arms the pose");
            Assert(verdict.NoteBlockedRelease(11.7f + .3f, 0f, -70.9f - .2f, HalfChassis, false),
                "the second blocked release within half a chassis latches, and says so");
            Assert(verdict.Latched && !verdict.Armed && verdict.Token == "latched", "the verdict is latched");
            Assert(!verdict.NoteBlockedRelease(11.7f, 0f, -70.9f, HalfChassis, false) && verdict.Latched,
                "a latched verdict reports its transition once and stays latched");
            Assert(!verdict.NoteBlockedRelease(40f, 0f, 40f, HalfChassis, true) && verdict.Latched,
                "a latched verdict is sticky: neither a new pose nor a proven route clears it");
            var edge = new PayloadCartStuckVerdict();
            edge.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false);
            Assert(edge.NoteBlockedRelease(HalfChassis, 0f, 0f, HalfChassis, false), "exactly half a chassis apart is the same pose");
        }

        private static void StuckVerdictChangedPoseRearms()
        {
            var verdict = new PayloadCartStuckVerdict();
            verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false);
            float moved = HalfChassis + .01f;
            Assert(!verdict.NoteBlockedRelease(moved, 0f, 0f, HalfChassis, false) && !verdict.Latched && verdict.Armed,
                "a blocked release just past half a chassis away is a new pose, not the second release of the old one");
            Assert(!verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false) && !verdict.Latched,
                "the first pose was replaced, so going back there counts as a new pose again");
            Assert(verdict.NoteBlockedRelease(0f, 0f, .5f, HalfChassis, false) && verdict.Latched,
                "and the second blocked release at the re-armed pose latches");
        }

        private static void StuckVerdictRouteProofDisarms()
        {
            var verdict = new PayloadCartStuckVerdict();
            verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false);
            Assert(!verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, true) && !verdict.Latched && !verdict.Armed,
                "a blocked release with a cart route proved from the same pose neither latches nor keeps the pose armed");
            Assert(!verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false) && verdict.Armed && !verdict.Latched,
                "the next no-route release there is the first of a new pair");
            Assert(verdict.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, false) && verdict.Latched,
                "and the one after it latches");
            var proven = new PayloadCartStuckVerdict();
            for (int i = 0; i < 5; i++) proven.NoteBlockedRelease(0f, 0f, 0f, HalfChassis, true);
            Assert(!proven.Latched && !proven.Armed, "blocked releases from a pose with a proven route never latch; A4's budget bounds them");
        }

        private static void StuckVerdictVerticalChangeRearms()
        {
            var verdict = new PayloadCartStuckVerdict();
            // A blocked release at y=0 arms there. A second one at the same XZ but y=3 (elevator, portal) is a
            // different floor: the step has not been refused on it, so it must re-arm, not latch.
            verdict.NoteBlockedRelease(10f, 0f, 20f, HalfChassis, false);
            Assert(!verdict.Latched && verdict.Armed,
                "the first blocked release at the lower floor arms the verdict there");
            Assert(!verdict.NoteBlockedRelease(10f, 3f, 20f, HalfChassis, false) && !verdict.Latched && verdict.Armed,
                "a blocked release at the same XZ three metres higher is a different floor, not the second release of the lower one");
            // The higher pose is now armed. A second release there latches.
            Assert(verdict.NoteBlockedRelease(10f, 3f, 20f, HalfChassis, false) && verdict.Latched,
                "and the second blocked release at the higher pose latches");
        }

        private static void NpcAlignment()
        {
            Assert(Math.Abs(PayloadCartMotionMath.NpcAlignmentSpeedScale(0f) - 1f) < .0001f, "aligned cart keeps full cap");
            Assert(Math.Abs(PayloadCartMotionMath.NpcAlignmentSpeedScale(45f) - .7071068f) < .0001f, "45-degree cap is cosine-scaled");
            Assert(PayloadCartMotionMath.NpcAlignmentSpeedScale(90f) < .0001f, "perpendicular cart cannot pull carrier forward");
            Assert(PayloadCartMotionMath.NpcAlignmentSpeedScale(179f) == 0f, "backward cart cannot reverse the carrier cap");
        }
        /// <summary>
        /// #1071 follow-up: S pulls the cart, so the pusher's walk cycle has to be able to run
        /// backwards. Both the pusher's own body and every observer's mirror of it go through this one
        /// rule, which is why it lives in the arithmetic file rather than beside either caller.
        /// </summary>
        private static void PushWalkDirection()
        {
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(1.8f, 1.8f) == 1f,
                "A body travelling along its own facing walks forward.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(-1.8f, 1.8f) == -1f,
                "A body pulled straight backwards walks backwards.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(0f, 1.8f) == 1f,
                "A pure sideways shuffle is ambiguous and keeps the forward cycle.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(-0.4f, 1.8f) == 1f,
                "A mostly sideways drift is inside the dead zone and must not flip the cycle.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(-0.9f, 1.8f) == -1f,
                "At the 120-degree edge the body is already travelling backwards.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(0f, 0f) == 1f,
                "A standing body has no direction; the default is forward.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(-1f, -1f) == 1f,
                "A negative planar speed is not a reading; the default is forward.");
            Assert(PayloadCartMotionMath.PushWalkDirectionSign(float.NaN, 1.8f) == 1f,
                "A non-finite reading never reverses the cycle.");
            Assert(Math.Abs(PayloadCartMotionMath.PushWalkReverseAlignment - .5f) < .0001f,
                "The reverse threshold is cos 120 degrees; a 90-degree shuffle sits inside it.");
        }

        /// <summary>
        /// #1070. On 2026-09-15 the watchdog carried one Experimentation strike and the Experimentation
        /// fall threshold across the round boundary; the old guard returned early from the poll, which
        /// froze both instead of clearing them.
        /// </summary>
        private static void KillZoneRoundBoundaryReset()
        {
            var state = new PayloadKillZoneWatchdogState();
            state.Strikes = 1;
            state.ArmedUntil = 123.5f;
            Assert(Math.Abs(state.ResolveFallThreshold(-219.57f, 18f) + 237.57f) < .01f,
                "the threshold is the moon's lowest known Y less the margin.");

            Assert(state.NoteRoundOver(true), "the first poll after the round ended is the reset edge.");
            Assert(state.Strikes == 0, "the strike counter must not survive the round.");
            Assert(state.ArmedUntil == 0f, "the arm window must not survive the round.");
            Assert(!state.FallThresholdResolved, "the resolved fall threshold must not survive the round.");

            state.Strikes = 2;
            Assert(!state.NoteRoundOver(true), "a repeat round-over poll is not another edge.");
            Assert(!state.NoteRoundOver(false), "a live round is not an edge.");
            Assert(state.NoteRoundOver(true), "the next round boundary is an edge again.");
            Assert(state.Strikes == 0, "the next round boundary clears that round's strikes too.");
        }

        private static void KillZoneRearmsPerRound()
        {
            var state = new PayloadKillZoneWatchdogState();
            float experimentation = state.ResolveFallThreshold(-219.57f, 18f);
            state.Strikes = 1;
            state.NoteRoundOver(true);
            state.NoteRoundOver(false);

            Assert(state.Strikes == 0, "a strike from the previous moon can never complete the count on this one.");
            Assert(!state.FallThresholdResolved, "the next moon must resolve its own threshold.");

            // Titan's own floor sits far below Experimentation's. The cart logged at Y -1566.37 is above
            // Titan's threshold and only fell below the stale Experimentation one.
            float titan = state.ResolveFallThreshold(-1548.4f, 18f);
            Assert(Math.Abs(titan + 1566.4f) < .01f, "Titan's threshold comes from Titan's lowest known Y.");
            Assert(-1566.37f > titan, "a cart at Titan's Y -1566.37 is above Titan's own threshold.");
            Assert(-1566.37f < experimentation, "the stale Experimentation threshold is what wrote that cart off.");

            state.Strikes = 2;
            state.ArmedUntil = 9f;
            state.ResetForNewRound();
            Assert(state.Strikes == 0 && state.ArmedUntil == 0f && !state.FallThresholdResolved,
                "a cart configured for a new round starts with no watchdog history.");
        }

        // #874 (2026-09-20): the coupled haul's speed law, which replaces the whole follow-point
        // drive - the 0.25 m deadband, the proportional gain, the signed feed-forward, the bounded
        // overrun reverse and the boolean alignment gate - with one projection.
        //
        // The two bodies no longer move independently: the cart takes one step and the operator is
        // carried by the step it actually took, so there is no gap to measure and nothing to feed
        // forward. What is left is how much of the haul the coupling can transmit down the route,
        // which is the cosine of the alignment the cart will have AFTER this step's own turn.
        //
        // The defect it answers: the retired gate handed the whole command to a cart 44.9 degrees
        // off its heading and NOTHING to one 45.1 degrees off, so a transient misalignment became a
        // total stall - "carrier advanced 1.5m, cart handle moved 0.02m" - and even the cosine that
        // softened that still had a brake band and a jam ladder behind it.
        private static void NpcCoupledHaulSpeedLaw()
        {
            const float push = 2.07f;   // PayloadCartController.NpcPushSpeed at the shipped multiplier.
            float turn = CartTurnRateDegreesPerSecond * FixedStepSeconds;
            // A square cart transmits the whole haul. A quarter-turn error transmits nothing
            // if this step cannot turn; otherwise the completed part of the turn is credited.
            Assert(Math.Abs(Coupled(0f, push) - push) < .0001f, "a square cart receives the whole haul speed");
            Assert(PayloadCartMotionMath.CoupledHaulSpeed(0f, 90f, push, 0f, FixedStepSeconds) < .0001f,
                "a cart that cannot turn out of a quarter-turn error transmits nothing");
            Assert(Coupled(180f, push) < .0001f, "and a reversed one transmits nothing rather than driving backwards");
            // The turn this step can take is credited BEFORE the projection, so an error the cart
            // simply turns out of is not an error at all - which is what a band cannot express.
            Assert(Math.Abs(Coupled(turn, push) - push) < .0001f,
                "an error the step's own turn removes is fully transmitted");
            Assert(Math.Abs(Coupled(turn * .5f, push) - push) < .0001f, "and so is half of one");
            // Monotone, bounded and never negative: a forward haul may not become a reverse, and
            // nothing may ask for more than the haul speed.
            float previous = float.PositiveInfinity;
            for (float error = 0f; error <= 180f; error += 1f)
            {
                float commanded = Coupled(error, push);
                Assert(commanded >= 0f && commanded <= push + .0001f,
                    $"the transmitted share must stay inside [0, push]; {error:0} degrees gave {commanded:0.000}");
                Assert(commanded <= previous + .0001f, $"and must fall monotonically; {error:0} degrees broke it");
                previous = commanded;
            }
            // CONTINUITY. The retired gate's cliff at the band edge was the whole stall: one degree
            // of steering may never be the difference between hauling and parking.
            for (float error = 0f; error <= 179f; error += 1f)
                Assert(Math.Abs(Coupled(error, push) - Coupled(error + 1f, push)) < push * .03f,
                    $"a degree of misalignment at {error:0} moved the command by more than three per cent of it");
            // And nothing the cart can still transmit through parks: a second of haul at any
            // alignment inside the retired band walks the handle far past the 0.09 m the
            // 2026-09-20 run logged while its operator covered seven metres.
            for (float error = 0f; error <= 44f; error += 4f)
                Assert(IntegrateHandleTravel(Coupled(error, push), 1f) > .5f,
                    $"one second at {error:0} degrees off must haul the handle past half a metre");
            Assert(Coupled(float.NaN, push) == 0f
                    && PayloadCartMotionMath.CoupledHaulSpeed(0f, 0f, float.NaN, CartTurnRateDegreesPerSecond, FixedStepSeconds) == 0f
                    && PayloadCartMotionMath.CoupledHaulSpeed(0f, 0f, push, CartTurnRateDegreesPerSecond, float.NaN) == 0f,
                "an unreadable term commands a stop, not a NaN");
            Assert(PayloadCartMotionMath.CoupledHaulSpeed(0f, 0f, 0f, CartTurnRateDegreesPerSecond, FixedStepSeconds) == 0f,
                "a zero haul speed stays zero");
            // The alignment is the shortest way round, so a route 359 degrees away is one degree off.
            Assert(Math.Abs(Coupled(359f, push) - Coupled(1f, push)) < .0001f,
                "the alignment is the shortest angle between the cart's yaw and its square pose");
        }
        /// <summary>The production law at one alignment error, at the motor's own turn rate and step.</summary>
        private static float Coupled(float errorDegrees, float haulSpeed)
            => PayloadCartMotionMath.CoupledHaulSpeed(0f, errorDegrees, haulSpeed,
                CartTurnRateDegreesPerSecond, FixedStepSeconds);

        // #874: the turn-then-haul sequence, integrated. A pair handed a route a quarter turn away
        // - the 2026-09-16 run's attach re-target was 143 degrees off the parked cart - turns on
        // the spot about the handle, which moves neither body, and hauls as soon as the swing has
        // closed the angle. The retired law needed the alignment inside a 45-degree band before it
        // would move at all, and the brake that enforced the band froze the route heading the turn
        // was aimed at, so the refusal re-armed itself for as long as the geometry held.
        private static void NpcCoupledHaulTurnsThenHauls()
        {
            const float push = 2.07f;
            float perStep = CartTurnRateDegreesPerSecond * FixedStepSeconds;
            float error = 90f, travelled = 0f, speed = 0f, hauledAt = -1f, time = 0f;
            for (int step = 0; step < 500; step++)
            {
                speed = PayloadCartMotionMath.DriveSpeed(speed, Coupled(error, push), FixedStepSeconds);
                travelled += speed * FixedStepSeconds;
                error = Math.Max(0f, error - perStep);
                time += FixedStepSeconds;
                if (hauledAt < 0f && speed > push * .9f) hauledAt = time;
            }
            Assert(hauledAt > 0f, "a pair a quarter turn off its route must reach its haul speed");
            Assert(hauledAt < 90f / CartTurnRateDegreesPerSecond + push / PayloadCartMotionMath.Acceleration + .1f,
                $"and reach it inside the swing plus one acceleration; took {hauledAt:0.00} s");
            Assert(travelled > 5f, $"the pair must be hauling by the end of the window; {travelled:0.00} m");
            // The first third of that swing transmits almost nothing, which is the property that
            // keeps a still-swinging cart from driving sideways off the route it was handed.
            float sideways = 0f, sidewaysSpeed = 0f, sidewaysError = 90f;
            for (int step = 0; step < (int)(30f / perStep); step++)
            {
                sidewaysSpeed = PayloadCartMotionMath.DriveSpeed(sidewaysSpeed, Coupled(sidewaysError, push), FixedStepSeconds);
                sideways += sidewaysSpeed * FixedStepSeconds;
                sidewaysError = Math.Max(0f, sidewaysError - perStep);
            }
            Assert(sideways < .5f,
                $"the first 30 degrees of a quarter turn may not walk the cart off its route; {sideways:0.000} m");
        }

        // #874 (2026-09-22): THE POSE-ROUTE CONTRACT, and the 2026-09-22 jam it answers.
        //
        // At t=1549.28 the cart sat square on its leg (alignment 0.0) with its operator on the
        // handle and a COMPLETE route, and the swept advance one half-length ahead overlapped
        // RegularRoomStorageTile: `leg:overlap, sweep:RegularRoomStorageTile`. The pair reversed
        // 0.25 m twice and let the handle go after 4.02 s, and the same episode repeats at
        // 73314-74038. The planner that replaces it searches cart POSES, so the one thing it may
        // never do is admit a manoeuvre because its two ends fit: an opening a cart can stand at
        // either side of is not an opening it can swing or drive through.
        //
        // PayloadCartMotionMath.ResolveCoupledManoeuvre is that rule, and the production planner
        // and the motor put the SAME predicate through it (PayloadCartController.CartPoseClear).
        // Here the predicate is a stated piece of geometry, so the assertion is about the rule.

        // The cart's authored handle offset and the motor's own yaw sub-step.
        private const float HandleDistance = 1.4f;

        /// <summary>
        /// A wall the cart may not rotate through: every pose whose yaw falls strictly inside
        /// [<paramref name="fromDegrees"/>, <paramref name="toDegrees"/>] is refused, and every
        /// other pose - including both ends of the swing - is clear.
        /// </summary>
        private static PayloadCartMotionMath.CoupledPoseProbe YawBand(float fromDegrees, float toDegrees)
            => (fx, fz, fyaw, tx, tz, tyaw) => !(tyaw > fromDegrees && tyaw < toDegrees);

        private static void NpcSweptManoeuvreRefused()
        {
            var wall = YawBand(30f, 60f);
            // THE ENDPOINT CHECK, which is what the retired acceptance amounted to: one jump
            // straight to the target yaw. The target is clear, so it is admitted.
            Assert(PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    90f, 90f, 0f, PivotCoarseStepDegrees, wall,
                    out _, out _, out float endpointYaw, out _),
                "the control must hold: a single jump to a clear endpoint is admitted, which is exactly why an endpoint is not a route");
            Assert(Math.Abs(endpointYaw - 90f) < .001f, "and it lands on the yaw it was asked for");
            // THE SWEPT CHECK at the motor's own sub-step. The same two ends, the same wall, and
            // the swing is refused at the first pose that touches it.
            Assert(!PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    90f, PivotCoarseStepDegrees, 0f, PivotCoarseStepDegrees, wall,
                    out float endX, out float endZ, out float sweptYaw, out float taken),
                "a swing whose ends fit but whose swept rotation collides must be refused");
            Assert(sweptYaw > 0f && sweptYaw <= 30f + 1e-3,
                $"and it must report the yaw it actually reached, short of the wall; reached {sweptYaw:0.0}");
            Assert(taken == 0f, "a refused swing takes no run either");
            // The pose it reports has to be a real one the planner can keep as a lesser node: the
            // handle is still exactly FollowDistance from the chassis and still under the pusher.
            PayloadCartMotionMath.CartHandlePoint(0f, 0f, 0f, HandleDistance, out float startHandleX, out float startHandleZ);
            PayloadCartMotionMath.CartHandlePoint(endX, endZ, sweptYaw, HandleDistance, out float endHandleX, out float endHandleZ);
            Assert(Distance(startHandleX, startHandleZ, endHandleX, endHandleZ) < .0005f,
                "the pose a refused swing reports must still hold the handle where the pusher is standing");
            // A wall the swing never touches is not a refusal: the rule may not simply forbid turns.
            Assert(PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    20f, PivotCoarseStepDegrees, 0f, PivotCoarseStepDegrees, wall,
                    out _, out _, out float clearYaw, out _)
                    && Math.Abs(clearYaw - 20f) < .001f,
                "a swing that stops short of the wall is admitted whole");
        }

        private static void NpcSweptRunRefused()
        {
            // A cart on yaw 0 travels along -Z, so a doorway 1.4 m ahead of it sits at z=-1.4. Both
            // ENDS of the run are clear floor; the swept box through the opening is not.
            PayloadCartMotionMath.CoupledPoseProbe jamb =
                (fx, fz, fyaw, tx, tz, tyaw) => !(tz < -1.0f && tz > -1.8f);
            const float run = 2.8f, stride = .7f;
            Assert(PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    0f, PivotCoarseStepDegrees, run, run, jamb,
                    out _, out float endpointZ, out _, out float endpointRun),
                "the control must hold: one stride straight to a clear endpoint is admitted");
            Assert(Math.Abs(endpointZ + run) < .001f && Math.Abs(endpointRun - run) < .001f,
                "and it reports the whole run");
            Assert(!PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    0f, PivotCoarseStepDegrees, run, stride, jamb,
                    out _, out float sweptZ, out _, out float sweptRun),
                "a run whose ends fit but whose swept travel collides must be refused");
            Assert(Math.Abs(sweptRun - stride) < .001f && Math.Abs(sweptZ + stride) < .001f,
                $"and it must stop at the last sub-pose that cleared; took {sweptRun:0.00} m to z={sweptZ:0.00}");
            // A reverse is the same rule in the other direction, which is what makes backing out of
            // an opening a manoeuvre the planner can prove rather than a blind nudge.
            PayloadCartMotionMath.CoupledPoseProbe behind =
                (fx, fz, fyaw, tx, tz, tyaw) => !(tz > 1.0f);
            Assert(!PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                    0f, PivotCoarseStepDegrees, -2.1f, stride, behind,
                    out _, out float reversedZ, out _, out float reversedRun),
                "a reverse the world refuses part way is refused");
            Assert(reversedRun < 0f && Math.Abs(reversedRun + stride) < .001f
                    && Math.Abs(reversedZ - stride) < .001f,
                $"and it reports a NEGATIVE run to the pose it reached; got {reversedRun:0.00} m to z={reversedZ:0.00}");
        }

        private static void NpcClearManoeuvreAdmitted()
        {
            PayloadCartMotionMath.CoupledPoseProbe open = (fx, fz, fyaw, tx, tz, tyaw) => true;
            // A 70-degree swing - the planner's own turn primitive - followed by one chassis length.
            Assert(PayloadCartMotionMath.ResolveCoupledManoeuvre(3f, -2f, 15f, HandleDistance,
                    85f, PivotCoarseStepDegrees, .7f, .7f, open,
                    out float endX, out float endZ, out float endYaw, out float taken),
                "a manoeuvre nothing refuses is admitted");
            Assert(Math.Abs(endYaw - 85f) < .001f && Math.Abs(taken - .7f) < .001f,
                $"and lands on the yaw and the run it was asked for; yaw {endYaw:0.00}, run {taken:0.000}");
            // The pivot is handle-anchored, so the handle only moves by the RUN, along the cart's
            // own travel axis - the property that keeps the pusher's hands on it through a turn.
            PayloadCartMotionMath.CartHandlePoint(3f, -2f, 15f, HandleDistance, out float beforeX, out float beforeZ);
            PayloadCartMotionMath.CartHandlePoint(endX, endZ, endYaw, HandleDistance, out float afterX, out float afterZ);
            Assert(Math.Abs(Distance(beforeX, beforeZ, afterX, afterZ) - .7f) < .001f,
                "the handle travels exactly the run and not the arc of the turn");
            // A manoeuvre that asks for nothing is trivially admitted and moves nothing.
            Assert(PayloadCartMotionMath.ResolveCoupledManoeuvre(1f, 1f, 40f, HandleDistance,
                    40f, PivotCoarseStepDegrees, 0f, .7f, open,
                    out float heldX, out float heldZ, out float heldYaw, out float heldRun)
                    && heldX == 1f && heldZ == 1f && Math.Abs(heldYaw - 40f) < .001f && heldRun == 0f,
                "a manoeuvre with no swing and no run holds the pose");
            // Unreadable geometry, and a missing predicate, refuse rather than admit: an admitted
            // NaN pose is a pose the pair would be driven to.
            Assert(!PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, float.NaN, HandleDistance,
                    90f, PivotCoarseStepDegrees, .7f, .7f, open, out _, out _, out _, out _)
                    && !PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                        90f, PivotCoarseStepDegrees, .7f, .7f, null, out _, out _, out _, out _),
                "an unreadable term, or no predicate at all, refuses the manoeuvre rather than admitting it");
            // The swing is the shortest way round, so a target 350 degrees away is ten degrees off
            // and costs five sub-steps rather than a hundred and seventy-five.
            int probes = 0;
            PayloadCartMotionMath.CoupledPoseProbe counted = (fx, fz, fyaw, tx, tz, tyaw) => { probes++; return true; };
            PayloadCartMotionMath.ResolveCoupledManoeuvre(0f, 0f, 0f, HandleDistance,
                350f, PivotCoarseStepDegrees, 0f, .7f, counted, out _, out _, out float shortYaw, out _);
            Assert(probes == 5, $"a ten-degree swing costs five sub-steps at the motor's own granularity; spent {probes}");
            Assert(Math.Abs(PayloadCartMotionMath.DeltaDegrees(shortYaw, 350f)) < .001f,
                "and it arrives at the target yaw by the short way round");
        }

        // Full-controller turn convergence, blocked-pair recovery and the coupled step against real
        // colliders run in the native ApproachChecks fixture and tests/PayloadCartPhysicsChecks.
        /// <summary>The motor's own acceleration-limited travel at a held command.</summary>
        private static float IntegrateHandleTravel(float commandedSpeed, float seconds)
        {
            float speed = 0f, travelled = 0f;
            int steps = (int)Math.Round(seconds / FixedStepSeconds);
            for (int step = 0; step < steps; step++)
            {
                speed = PayloadCartMotionMath.DriveSpeed(speed, commandedSpeed, FixedStepSeconds);
                travelled += speed * FixedStepSeconds;
            }
            return travelled;
        }

        private static void UnsampledPoseIsLedge()
        {
            Assert(PayloadCartMotionMath.IsLedgeAhead(15, false, 0), "A pose with no ground sample at all must read as a ledge.");
            // A stale mask cannot rescue a failed sample.
            Assert(PayloadCartMotionMath.IsLedgeAhead(15, false, PayloadCartMotionMath.AllWheelsMask),
                "An unsampled pose must read as a ledge even with a full mask.");
            Assert(PayloadCartMotionMath.IsLedgeAhead(0, false, 0), "An unsampled pose is a ledge whatever the cart stands on.");
        }

        private static void AllWheelsIsNotLedge()
        {
            Assert(PayloadCartMotionMath.AllWheelsMask == 15, "FL|FR|RL|RR should be 15.");
            Assert(!PayloadCartMotionMath.IsLedgeAhead(15, true, 15), "Four wheels to four wheels is floor, not a ledge.");
        }

        private static void SingleMissingWheelIsLedge()
        {
            // 7 = no RR, 11 = no RL, 13 = no FR, 14 = no FL.
            foreach (int mask in new[] { 7, 11, 13, 14 })
                Assert(PayloadCartMotionMath.IsLedgeAhead(15, true, mask), $"Stepping from four wheels to mask {mask} drops one over air.");
        }

        private static void ThreeWheelCartMayStep()
        {
            // 13 = FL+RL+RR, the front-right already hanging. This is a legal resting state, so the
            // cart must be able to hold its ground and to walk back onto full floor.
            Assert(PayloadCartMotionMath.HasStableSupport(13), "Mask 13 contains the FL+RR diagonal and can be stood on.");
            Assert(!PayloadCartMotionMath.IsLedgeAhead(13, true, 13), "Holding the same three wheels is not a ledge.");
            Assert(!PayloadCartMotionMath.IsLedgeAhead(13, true, 15), "Reversing back onto four wheels must never be refused.");
        }

        private static void ThreeWheelCartMayNotLoseMore()
        {
            // 9 = FL+RR: the rear-left the cart had at mask 13 is gone, so this step costs a wheel.
            Assert(PayloadCartMotionMath.IsLedgeAhead(13, true, 9), "Losing the rear-left from mask 13 is a ledge.");
            Assert(PayloadCartMotionMath.IsLedgeAhead(13, true, 5), "Losing the rear-right from mask 13 is a ledge.");
        }

        private static void DiagonalCartSteps()
        {
            Assert(PayloadCartMotionMath.HasStableSupport(9), "FL+RR is a supporting diagonal.");
            Assert(!PayloadCartMotionMath.IsLedgeAhead(9, true, 9), "Holding a diagonal is not a ledge.");
            Assert(!PayloadCartMotionMath.IsLedgeAhead(9, true, 15), "Recovering from a diagonal onto four wheels is not a ledge.");
            Assert(PayloadCartMotionMath.IsLedgeAhead(9, true, 1), "Dropping the rear-right off a diagonal is a ledge.");
        }

        private static void LedgeIsWheelLoss()
        {
            for (int current = 0; current < 16; current++)
                for (int next = 0; next < 16; next++)
                {
                    bool lost = (current & ~next & 15) != 0;
                    Assert(PayloadCartMotionMath.IsLedgeAhead(current, true, next) == lost,
                        $"Mask {current} to {next}: the rule must fire exactly when a wheel with floor loses it.");
                    // Gaining wheels is never a ledge, whatever the cart is standing on.
                    if ((current & ~next) == 0)
                        Assert(!PayloadCartMotionMath.IsLedgeAhead(current, true, next),
                            $"Mask {current} to {next} keeps every wheel and must be allowed.");
                }
        }

        private static void SupportNeedsDiagonal()
        {
            Assert(PayloadCartMotionMath.HasStableSupport(15), "Four wheels support the centre.");
            Assert(PayloadCartMotionMath.HasStableSupport(9), "FL+RR is a supporting diagonal.");
            Assert(PayloadCartMotionMath.HasStableSupport(6), "FR+RL is a supporting diagonal.");
            Assert(!PayloadCartMotionMath.HasStableSupport(3), "One axle (FL+FR) cannot hold the centre.");
            Assert(!PayloadCartMotionMath.HasStableSupport(5), "One side (FL+RL) cannot hold the centre.");
        }

        private static void SupportRejectsSparseMasks()
        {
            Assert(!PayloadCartMotionMath.HasStableSupport(0), "No contacts is no support.");
            Assert(!PayloadCartMotionMath.HasStableSupport(1), "One wheel is no support.");
            Assert(!PayloadCartMotionMath.HasStableSupport(8), "One wheel is no support.");
        }

        private static void GroundingStepHeight()
        {
            // A 0.2 m rise is inside StepHeight for a cart already rolling, but outside the much
            // tighter tolerance a falling cart gets when it first touches down.
            Assert(PayloadCartMotionMath.CanGround(15, 0f, 0.2f, true), "A grounded cart should take a 0.2 m step up.");
            Assert(!PayloadCartMotionMath.CanGround(15, 0f, 0.2f, false), "An airborne cart must not snap up 0.2 m.");
            Assert(PayloadCartMotionMath.CanGround(15, 0f, 0f, false), "A flat landing should ground.");
        }

        private static void GroundingSnapDistance()
        {
            Assert(PayloadCartMotionMath.CanGround(15, 0f, -0.1f, true), "A 0.1 m drop is inside the ground snap.");
            Assert(!PayloadCartMotionMath.CanGround(15, 0f, -0.3f, true), "A 0.3 m drop is past the ground snap and must fall.");
        }

        private static void GroundingNeedsStableSupport()
        {
            Assert(!PayloadCartMotionMath.CanGround(3, 0f, 0f, true), "One axle on floor is not grounded, however flat.");
            Assert(PayloadCartMotionMath.CanGround(9, 0f, 0f, true), "A supporting diagonal on flat floor is grounded.");
        }

        // ---------------------------------------------------------------------------------------
        // 2026-09-16: the closed-loop cart/pusher geometry. Three implementation passes on #940 and
        // #1054 changed scalar laws - speed, deadband, brake plumbing, release tokens - and shipped,
        // because every check in this file was a single call with a hand-written argument. Nothing
        // ever INTEGRATED cart yaw and handle position over a turn, which is the only thing that
        // could have shown the 2.66 m arc the run measured. These two fixtures do.
        // ---------------------------------------------------------------------------------------

        // PayloadCartController.NpcLeashBreakMetres. Repeated here because the production constant
        // lives beside UnityEngine types this headless suite cannot link; a change to one without
        // the other is what the assertion text names.
        private const float LeashBreakMetres = 2.5f;
        // PayloadCartController.CartTurnRateDegreesPerSecond, and Unity's default fixed step.
        private const float CartTurnRateDegreesPerSecond = 55f;
        private const float FixedStepSeconds = .02f;

        private static float Distance(float ax, float az, float bx, float bz)
            => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        /// <summary>
        /// Integrate a re-target of <paramref name="turnDegrees"/> at the cart's own turn rate with
        /// the pusher standing still on the handle, and report how far the handle ever got from him
        /// under the handle-anchored pivot and under the centre pivot it replaces.
        /// </summary>
        private static void SweepRetarget(float turnDegrees, out float worstPivot, out float worstCentre,
            out float centreCrossedAtDegrees, out float finalYaw)
        {
            float d = PayloadCartMotionMath.NpcHandleDistanceMetres;
            // The pusher is at the handle of a cart parked on yaw 0, which puts the cart centre one
            // FollowDistance behind him.
            const float pusherX = 0f, pusherZ = 0f;
            float cartX = 0f, cartZ = -PayloadCartMotionMath.NpcHandleDistanceMetres, yaw = 0f;
            float centreX = cartX, centreZ = cartZ, centreYaw = 0f;
            worstPivot = 0f; worstCentre = 0f; centreCrossedAtDegrees = -1f;
            for (int step = 0; step < 4000; step++)
            {
                float delta = Math.Min(CartTurnRateDegreesPerSecond * FixedStepSeconds, turnDegrees - yaw);
                if (delta <= 0f) break;
                // The pivot: the handle as it stands now is the axis, and the body swings round it.
                PayloadCartMotionMath.CartHandlePoint(cartX, cartZ, yaw, d, out float hx, out float hz);
                PayloadCartMotionMath.PivotAboutHandle(cartX, cartZ, hx, hz, delta, out cartX, out cartZ);
                yaw += delta;
                PayloadCartMotionMath.CartHandlePoint(cartX, cartZ, yaw, d, out float px, out float pz);
                float pivoted = Distance(px, pz, pusherX, pusherZ);
                if (pivoted > worstPivot) worstPivot = pivoted;
                // The centre pivot: the body stays where it is and only the yaw turns, so the handle
                // rides an arc of 2 * FollowDistance * sin(turn / 2).
                centreYaw += delta;
                PayloadCartMotionMath.CartHandlePoint(centreX, centreZ, centreYaw, d, out float cx, out float cz);
                float centred = Distance(cx, cz, pusherX, pusherZ);
                if (centred > worstCentre) worstCentre = centred;
                if (centreCrossedAtDegrees < 0f && centred > LeashBreakMetres) centreCrossedAtDegrees = centreYaw;
            }
            finalYaw = yaw;
        }

        private static void NpcHandlePivotHoldsTheLeash()
        {
            float d = PayloadCartMotionMath.NpcHandleDistanceMetres;

            // The worst case: a full reversal.
            SweepRetarget(180f, out float worstPivot, out float worstCentre, out float crossedAt, out float finalYaw);
            Assert(Math.Abs(finalYaw - 180f) < .001f, "the 180-degree re-target completes at the cart's own turn rate");
            Assert(worstPivot <= LeashBreakMetres,
                $"a handle-anchored turn must never push the handle past the {LeashBreakMetres} m leash; worst {worstPivot:0.000} m");
            Assert(worstPivot < .01f,
                $"a handle-anchored turn must not move the handle at all; worst {worstPivot:0.000} m");
            Assert(worstCentre > LeashBreakMetres,
                $"the centre pivot this replaces must still be shown to break the leash; worst {worstCentre:0.00} m");
            Assert(Math.Abs(worstCentre - 2f * d) < .01f,
                $"a 180-degree centre pivot throws the handle 2 * FollowDistance ({2f * d:0.00} m), measured {worstCentre:0.00} m");
            Assert(Math.Abs(crossedAt - 126.5f) < 1f,
                $"the centre pivot crosses the leash at 126.5 degrees, measured {crossedAt:0.0}");

            // The re-target the 2026-09-16 host run actually produced: the manifest sent the carrier
            // to the extraction point 143 degrees off the parked cart's yaw on the attach tick.
            SweepRetarget(143f, out worstPivot, out worstCentre, out _, out finalYaw);
            Assert(Math.Abs(finalYaw - 143f) < .001f, "the 143-degree re-target completes");
            Assert(worstPivot < .01f, $"the run's own re-target must not move the handle; worst {worstPivot:0.000} m");
            Assert(worstCentre > LeashBreakMetres && Math.Abs(worstCentre - 2.655f) < .01f,
                $"the run's 2.66 m separation is reproduced by the centre pivot; measured {worstCentre:0.000} m");

            // A turn small enough to stay inside the leash under either model still has to behave.
            SweepRetarget(30f, out worstPivot, out worstCentre, out _, out _);
            Assert(worstPivot < .01f && worstCentre < LeashBreakMetres,
                "a 30-degree correction is inside the leash either way and the pivot still holds the handle");
        }

        private static void NpcHandlePivotAlgebra()
        {
            float d = PayloadCartMotionMath.NpcHandleDistanceMetres;
            // The handle derivation matches PayloadCartController.NpcHandlePosition: centre plus
            // FollowDistance along (sin yaw, cos yaw), the 180-degree follow offset already folded in.
            PayloadCartMotionMath.CartHandlePoint(0f, 0f, 90f, d, out float hx, out float hz);
            Assert(Math.Abs(hx - d) < .0001f && Math.Abs(hz) < .0001f,
                "a cart on yaw 90 carries its handle on +X");
            PayloadCartMotionMath.CartHandlePoint(3f, -2f, 0f, d, out hx, out hz);
            Assert(Math.Abs(hx - 3f) < .0001f && Math.Abs(hz - (-2f + d)) < .0001f,
                "a cart on yaw 0 carries its handle on +Z of its own centre");

            // Pivoting the body by an angle and advancing the yaw by the same angle leaves the
            // handle exactly where it was: the property the motor relies on.
            foreach (float delta in new[] { -180f, -37.5f, -1.1f, 0f, 1.1f, 37.5f, 180f })
            {
                float cartX = 4.25f, cartZ = -1.75f, yaw = 61f;
                PayloadCartMotionMath.CartHandlePoint(cartX, cartZ, yaw, d, out float beforeX, out float beforeZ);
                PayloadCartMotionMath.PivotAboutHandle(cartX, cartZ, beforeX, beforeZ, delta, out float nextX, out float nextZ);
                PayloadCartMotionMath.CartHandlePoint(nextX, nextZ, yaw + delta, d, out float afterX, out float afterZ);
                Assert(Distance(beforeX, beforeZ, afterX, afterZ) < .0005f,
                    $"the handle is invariant under a {delta:0.0}-degree handle-anchored pivot");
                Assert(Math.Abs(Distance(nextX, nextZ, beforeX, beforeZ) - d) < .0005f,
                    "the pivot keeps the cart centre exactly FollowDistance from the handle");
            }

            // Unreadable inputs hold the pose rather than throwing it somewhere.
            PayloadCartMotionMath.PivotAboutHandle(1f, 2f, 0f, 0f, float.NaN, out float heldX, out float heldZ);
            Assert(heldX == 1f && heldZ == 2f, "an unreadable turn holds the cart where it is");
        }

        // -------------------------------------------------------------------------------------------
        // 2026-09-16 (WP2), kept for the half of it that survives #874: the handle pivot's two-pass
        // subdivision. All 23 releases of the 2026-09-16 round 2 were reason=poseBlocked with
        // grace=0.00, 15 of them at an identical leash=0.01, delta=0.31, yawError=0.0 - the pusher
        // parked ON the handle and aligned, and the cart's own gate refusing to move - because the
        // pivot vetoed a 1.1-degree rotation against a 2-degree sub-step and that veto entered the
        // pose gate. #874 removed the gate, the brake and the unstick ladder the veto used to feed;
        // the subdivision itself is still what decides how much of a tight swing the cart takes, so
        // it is still pinned here. It is a model of the production law, not a call into it: the law
        // lives beside UnityEngine types this headless suite cannot link, which is the same reason
        // LeashBreakMetres above is restated rather than referenced.
        // -------------------------------------------------------------------------------------------

        // PayloadCartController.ResolveNpcPivotRotation: the coarse sub-step StepCartMotion passes,
        // its floor, and the quarter-swing the refined pass uses.
        private const float PivotCoarseStepDegrees = 2f;
        private const float PivotCoarseFloorDegrees = .5f;
        private const float PivotRefinedFloorDegrees = .05f;
        private const float PivotRefinedFraction = .25f;

        /// <summary>
        /// The two-pass subdivision, with <paramref name="clearedDegrees"/> standing in for
        /// CartPoseClear: every candidate at or below it is clear, everything past it is refused.
        /// Reports how much of the swing was taken and how many pose tests it cost, because the cost
        /// on the CLEAR path is the guardrail this change had to respect.
        /// </summary>
        private static float ResolvePivot(float sweepDegrees, float stepDegrees, float clearedDegrees,
            out int poseTests, out bool vetoed)
        {
            poseTests = 0; vetoed = false;
            float accepted = 0f;
            float coarse = Math.Max(PivotCoarseFloorDegrees, stepDegrees);
            float refined = Math.Max(PivotRefinedFloorDegrees, sweepDegrees * PivotRefinedFraction);
            // The retry is a refinement only while it is strictly finer than what was already tried.
            int passes = refined < coarse ? 2 : 1;
            for (int pass = 0; pass < passes; pass++)
            {
                float granularity = pass == 0 ? coarse : refined;
                int steps = Math.Max(1, (int)Math.Ceiling(sweepDegrees / granularity - 1e-6));
                bool refusedOutright = false;
                for (int i = 1; i <= steps; i++)
                {
                    float candidate = sweepDegrees * i / steps;
                    poseTests++;
                    if (candidate > clearedDegrees + 1e-6) { refusedOutright = i == 1; break; }
                    accepted = candidate;
                }
                if (!refusedOutright) break;
                vetoed = pass == passes - 1;
            }
            return accepted;
        }

        private static void NpcPivotRefinesOnlyWhenRefused()
        {
            // The motor's own per-step swing: CartTurnRateDegreesPerSecond * FixedStepSeconds.
            float perStep = CartTurnRateDegreesPerSecond * FixedStepSeconds;
            Assert(Math.Abs(perStep - 1.1f) < .0001f, "the motor's per-step swing is the 1.1 degrees the run measured");

            // THE QUIET PATH. A swing nothing refuses still costs exactly one pose sweep, which is
            // what keeps the refinement off every fixed step of every ordinary haul.
            float taken = ResolvePivot(perStep, PivotCoarseStepDegrees, 180f, out int tests, out bool vetoed);
            Assert(Math.Abs(taken - perStep) < .0001f && tests == 1 && !vetoed,
                $"a clear swing takes all of it in one pose test; took {taken:0.000} in {tests}");

            // THE DEFECT. Half the swing is available and the old all-or-nothing veto took none of
            // it, so the cart held its yaw, the brake froze the heading and the refusal repeated
            // forever. The refined pass takes what is there.
            taken = ResolvePivot(perStep, PivotCoarseStepDegrees, .6f, out tests, out vetoed);
            Assert(taken > 0f && !vetoed,
                $"a swing with 0.6 of 1.1 degrees available must not be a veto; took {taken:0.000}");
            Assert(taken <= .6f + 1e-4, "and it may never accept a pose the sweep refused");
            Assert(tests <= 1 + (int)Math.Ceiling(1d / PivotRefinedFraction),
                $"the refined pass costs at most a quarter-step ladder; spent {tests} pose tests");

            // A GENUINE VETO is still a veto: a wall hard against the cart clears nothing, and the
            // swing is then held for the step rather than degraded to a centre pivot.
            taken = ResolvePivot(perStep, PivotCoarseStepDegrees, 0f, out tests, out vetoed);
            Assert(taken == 0f && vetoed, "a swing that clears nothing at the finest granularity is still a veto");

            // The 180-degree attach pre-aim keeps its coarse 10-degree ladder and is unaffected.
            taken = ResolvePivot(180f, 10f, 180f, out tests, out vetoed);
            Assert(Math.Abs(taken - 180f) < .0001f && tests == 18 && !vetoed,
                $"the attach pre-aim still walks its 18 coarse sub-steps; spent {tests}");

            // A RETRY MAY NEVER BE COARSER THAN WHAT IT RETRIES. The pre-aim's quarter-swing is 45
            // degrees against its own 10-degree ladder, and a 45-degree jump checked as an endpoint
            // plus a straight chord can accept a swing the 10-degree ladder correctly refused. The
            // pre-aim refusal must therefore stand, at exactly the cost it had before this change.
            taken = ResolvePivot(180f, 10f, 5f, out tests, out vetoed);
            Assert(taken == 0f && vetoed && tests == 1,
                $"a pre-aim refused at 10 degrees must not be retried at 45; took {taken:0.0} in {tests} tests");
            // And the motor's own swing, the one case where a quarter IS finer, still refines.
            Assert(perStep * PivotRefinedFraction < PivotCoarseStepDegrees,
                "the motor's 1.1-degree swing is the case the refinement exists for");
        }


        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        // #1283: pushing in first person, vanilla mouse look turned the head a full circle and the
        // arms left the grips. The body may look 100 degrees either way from facing the cart
        // (cart yaw + 180); the orbit view stays square to the handle. Neither view corrects while
        // the handle is out of reach: after an entrance crossing the cart yaw is stale until the
        // server re-places the cart, and a correction then would aim the re-placed cart.
        private static void PushLookClampsYawOnlyWithHandleInReach()
        {
            bool Near(float actual, float expected) => Math.Abs(PayloadCartMotionMath.DeltaDegrees(expected, actual)) < 1e-3f;
            float FirstPerson(float current, float cart) => PayloadPushLook.BodyYaw(current, cart, false, handleInReach: true);

            float yaw = FirstPerson(340f, 10f);
            Assert(Near(yaw, 290f), $"first person 150 degrees right of facing the cart must stop at +100 (290); got {yaw:0.###}");
            yaw = FirstPerson(40f, 10f);
            Assert(Near(yaw, 90f), $"first person 150 degrees left of facing the cart must stop at -100 (90); got {yaw:0.###}");
            yaw = FirstPerson(250f, 10f);
            Assert(yaw == 250f, $"a first-person look inside the limit is left exactly as it is; got {yaw:0.###}");
            yaw = FirstPerson(290f, 10f);
            Assert(Near(yaw, 290f), $"a first-person look exactly on the +100 limit stays; got {yaw:0.###}");
            yaw = FirstPerson(10f, 350f);
            Assert(Near(yaw, 70f), $"the limit holds across the 0/360 wrap (facing 170, 160 left must stop at 70); got {yaw:0.###}");
            yaw = PayloadPushLook.BodyYaw(250f, 10f, true, handleInReach: true);
            Assert(Near(yaw, 190f), $"the orbit view keeps the body square to the handle (190); got {yaw:0.###}");

            yaw = PayloadPushLook.BodyYaw(340f, 10f, false, handleInReach: false);
            Assert(yaw == 340f, $"no first-person clamp while the cart has not caught up after an entrance crossing (340 stays); got {yaw:0.###}");
            yaw = PayloadPushLook.BodyYaw(250f, 10f, true, handleInReach: false);
            Assert(yaw == 250f, $"no orbit-view squaring while the cart has not caught up after an entrance crossing (250 stays); got {yaw:0.###}");
        }
    }
}
