using System;
using Y4NGZCompany.Escalations.Congregation;
using Y4NGZCompany.Escalations._Shared;
using static Checks;

internal static class Program
{
    static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

    static void CheckSlash(int attackIndex, string name)
    {
        float contact = CongregantAttackWindow.ContactSeconds(attackIndex);
        float duration = CongregantAttackWindow.DurationSeconds(attackIndex);
        Require(contact > 0 && contact < duration, name + " contact falls outside its clip");
        float normalized = CongregantAttackWindow.ContactNormalizedTime(attackIndex);
        Require(Near(normalized * duration, contact, .0001f), name + " contact normalized time does not map back to its clip seconds");

        var attack = new CongregantAttackWindow();
        attack.Begin(17, 100, contact, duration);
        Require(attack.IsSwinging(100), name + " did not start swinging");
        Require(!attack.TryConsume(100 + contact - .02f, out _), name + " damaged before the blade reached its target");
        Require(attack.TryConsume(100 + contact, out ulong target) && target == 17, name + " contact did not retain the original target");
        Require(!attack.TryConsume(100 + contact + .01f, out _) && !attack.TryConsume(200, out _), name + " damaged twice");
        Require(attack.IsSwinging(100 + contact + .01f), name + " swing ended at contact instead of running its clip");
        Require(!attack.IsSwinging(100 + duration), name + " swing outlasted its clip");

        attack.Begin(22, 300, contact, duration);
        attack.Cancel(); // Hit, stun, death, lost aggro, execution lock and fleeing use the same cancellation path.
        Require(!attack.TryConsume(300 + contact, out _) && !attack.TryConsume(400, out _), name + " interrupted before contact still delivered a hit");
        Require(!attack.IsSwinging(300 + contact), name + " cancelled swing still held the walking pace");
    }

    static void CheckPlantedFootTravel(string role, float walkSpeed, float runSpeed)
    {
        CheckGaitCycles(role + " walk/run", walkSpeed, CongregantLocomotion.WalkClipSeconds, runSpeed);
        CheckGaitCycles(role + " flee/run", walkSpeed * 1.667f, CongregantLocomotion.FleeClipSeconds, runSpeed);
    }

    static void CheckGaitCycles(string gait, float walkSpeed, float walkSeconds, float runSpeed)
    {
        // At playback rate 1, the actor must cover the backwards travel of the planted foot
        // over one normalized cycle. Blending speeds directly (rather than stride lengths and
        // durations) slides the foot because the walk/flee and run cycles have different lengths.
        float walkFootTravel = -walkSpeed * walkSeconds;
        float runFootTravel = -runSpeed * CongregantLocomotion.RunClipSeconds;
        foreach (float blend in new[] { 0f, .25f, .5f, .75f, 1f })
        {
            float reference = CongregantLocomotion.GaitReferenceSpeed(walkSpeed, walkSeconds, runSpeed, blend);
            float cycleSeconds = (1f - blend) * walkSeconds + blend * CongregantLocomotion.RunClipSeconds;
            float actorTravel = reference * cycleSeconds;
            float footTravel = (1f - blend) * walkFootTravel + blend * runFootTravel;
            Require(Near(actorTravel + footTravel, 0f, .0001f),
                gait + " planted foot slides over a cycle at blend " + blend);
        }
    }

    struct CountingProbe : ICongregantPerceptionProbe
    {
        public bool LineClear;
        public bool HearsPlayer;
        public int LineTests;
        public int HearingCalls;
        public bool IsLineClear(PerceptionVector from, PerceptionVector to) { LineTests++; return LineClear; }
        public bool Hears(float rootDistance) { HearingCalls++; return HearsPlayer; }
    }

    static readonly PerceptionVector Eye = new PerceptionVector(0, 2.4f, 0);
    static readonly PerceptionVector Chest = new PerceptionVector(0, 1.6f, 0);
    static readonly PerceptionVector Forward = new PerceptionVector(0, 0, 1);

    static CongregantPerceptionPair SightPair(PerceptionVector camera)
    {
        float rootDistance = new PerceptionVector(camera.X, 0, camera.Z).Magnitude;
        return new CongregantPerceptionPair(Eye, Chest, Forward, camera, rootDistance, 5.5f, 18f,
            false, camera, Forward, 0f, 0f);
    }

    static CongregantPerceptionPair BeamPair(PerceptionVector origin, PerceptionVector direction, float halfAngle)
    {
        float rootDistance = new PerceptionVector(origin.X, 0, origin.Z).Magnitude;
        return new CongregantPerceptionPair(Eye, Chest, Forward, origin, rootDistance, 5.5f, 18f,
            true, origin, direction, 20f, halfAngle);
    }

    static CongregationAlarmCause Eval(CongregantPerceptionPair pair, bool lineClear, bool hears, out int lineTests, out int hearingCalls)
    {
        var probe = new CountingProbe { LineClear = lineClear, HearsPlayer = hears };
        var cause = CongregantPerception.EvaluatePair(in pair, ref probe);
        lineTests = probe.LineTests;
        hearingCalls = probe.HearingCalls;
        return cause;
    }

    static bool TryRaise(ref bool latch, bool isServer, bool ritualPhase)
    {
        if (!CongregantPerception.CanRaiseAlarm(isServer, true, ritualPhase, latch)) return false;
        latch = true;
        return true;
    }

    static PerceptionVector AtYaw(float degrees, float distance)
    {
        double radians = degrees * Math.PI / 180.0;
        return new PerceptionVector((float)(Math.Sin(radians) * distance), 2.4f, (float)(Math.Cos(radians) * distance));
    }

    struct GlanceRowProbe : ICongregantGlanceProbe
    {
        public float[] Distances;
        public ulong[] ClientIds;
        public bool[] Candidates;
        public bool[] Clear;
        public int Current;
        public int LineTests;
        public int[] TestsPerIndex;
        public int Count => Distances.Length;
        public bool IsCandidate(int index) => Candidates == null || Candidates[index];
        public float Distance(int index) => Distances[index];
        public ulong ClientId(int index) => ClientIds[index];
        public bool IsCurrent(int index) => index == Current;
        public bool IsLineClear(int index) { LineTests++; TestsPerIndex[index]++; return Clear[index]; }
    }

    static int SelectGlance(float[] distances, ulong[] clientIds, bool[] clear, int current, out GlanceRowProbe probe, bool[] candidates = null)
    {
        probe = new GlanceRowProbe
        {
            Distances = distances, ClientIds = clientIds, Candidates = candidates, Clear = clear,
            Current = current, TestsPerIndex = new int[distances.Length]
        };
        return CongregantPerception.SelectGlanceTarget(ref probe);
    }

    static void CheckGlanceSelectionRows()
    {
        GlanceRowProbe probe;
        Require(SelectGlance(new[] { 3f, 6f }, new ulong[] { 1, 0 }, new[] { true, true }, 1, out probe) == 1 && probe.LineTests == 1,
            "Glance selection: the current target was dropped for a nearer visible candidate (no stickiness), or more than its own line was tested");
        Require(SelectGlance(new[] { 3f, 6f }, new ulong[] { 1, 0 }, new[] { true, false }, 1, out probe) == 0,
            "Glance selection: the current target was kept, or nothing chosen, when its line was blocked");
        Require(SelectGlance(new[] { 2f, 5f, 8f }, new ulong[] { 0, 1, 2 }, new[] { false, true, true }, -1, out probe) == 1 && probe.LineTests == 2,
            "Glance selection: an occluded nearest player suppressed the glance instead of falling back to the next visible candidate");
        Require(SelectGlance(new[] { 4f, 4f }, new ulong[] { 7, 3 }, new[] { true, true }, -1, out probe) == 1 && probe.LineTests == 1,
            "Glance selection: an exact distance tie did not go to the lowest client id");
        Require(SelectGlance(new[] { 2f, 5f, 8f }, new ulong[] { 0, 1, 2 }, new[] { false, false, false }, 1, out probe) == -1
            && probe.LineTests == 3 && probe.TestsPerIndex[1] == 1,
            "Glance selection: no clear candidate did not return -1, or a line was tested more than once");
        Require(SelectGlance(new[] { 9f, 1f, 5f, 3f }, new ulong[] { 0, 1, 2, 3 }, new[] { true, false, true, true }, -1, out probe) == 3 && probe.LineTests == 2,
            "Glance selection: line tests did not run nearest first and stop at the first clear candidate");
        Require(SelectGlance(new[] { 2f, 6f }, new ulong[] { 0, 1 }, new[] { true, true }, 0, out probe, new[] { false, true }) == 1
            && probe.TestsPerIndex[0] == 0,
            "Glance selection: a current target outside the glance radius or yaw was kept or line-tested");
        Require(SelectGlance(new[] { 2f }, new ulong[] { 0 }, new[] { true }, -1, out probe, new[] { false }) == -1 && probe.LineTests == 0,
            "Glance selection: a non-candidate was chosen or line-tested");
    }

    static void CheckPerceptionRows()
    {
        int lines, hears;

        // Sight: forward cone only. The old rule alarmed on anyone within the close radius.
        Require(Eval(SightPair(new PerceptionVector(0, 1.6f, 3)), true, false, out _, out _) == CongregationAlarmCause.Sight, "A player 3 m in front with a clear line was not seen");
        Require(Eval(SightPair(new PerceptionVector(0, 1.6f, -3)), true, false, out lines, out _) == CongregationAlarmCause.None && lines == 0, "A silent player directly behind was detected, or a line was tested outside the sight cone (blind close range)");
        Require(Eval(SightPair(new PerceptionVector(0, 1.6f, -2)), true, false, out _, out _) == CongregationAlarmCause.None, "A silent player 2 m behind was detected");
        Require(Eval(SightPair(AtYaw(59, 3)), true, false, out _, out _) == CongregationAlarmCause.Sight, "A player 59 deg off forward was outside the 60 deg sight cone");
        Require(Eval(SightPair(AtYaw(61, 3)), true, false, out _, out _) == CongregationAlarmCause.None, "A player 61 deg off forward was inside the 60 deg sight cone");
        Require(Eval(SightPair(AtYaw(0, 5.4f)), true, false, out _, out _) == CongregationAlarmCause.Sight, "A player 5.4 m ahead was outside the close radius");
        Require(Eval(SightPair(AtYaw(0, 6f)), true, false, out _, out _) == CongregationAlarmCause.None, "A silent player 6 m ahead was seen past the close radius");

        // Occlusion: a wall blocks sight but not hearing.
        Require(Eval(SightPair(new PerceptionVector(0, 1.6f, 1)), false, false, out _, out _) == CongregationAlarmCause.None, "A player behind a wall was seen through it");
        Require(Eval(SightPair(new PerceptionVector(0, 1.6f, 1)), false, true, out _, out hears) == CongregationAlarmCause.Sound && hears == 1, "Hearing did not pass through a wall");

        // Flashlight: the beam lights the head or chest from any side.
        var behind = new PerceptionVector(0, 1.6f, -4);
        var atHead = Eye - behind;
        Require(Eval(BeamPair(behind, atHead, 18f), true, false, out _, out _) == CongregationAlarmCause.Light, "A beam aimed at the head from behind did not light the congregant (facing must not matter)");
        Require(Eval(BeamPair(behind, new PerceptionVector(0.5f, 0, 0.866f), 18f), true, false, out lines, out _) == CongregationAlarmCause.None && lines == 0, "A beam rotated 30 deg away lit the congregant or tested a line outside its cone");
        var noBeam = BeamPair(behind, atHead, 18f);
        noBeam = new CongregantPerceptionPair(noBeam.Eye, noBeam.Chest, noBeam.RootForward, noBeam.Camera, noBeam.RootDistance,
            noBeam.CloseRadius, noBeam.SoundRadius, false, noBeam.BeamOrigin, noBeam.BeamDirection, noBeam.BeamRange, noBeam.BeamHalfAngleDegrees);
        Require(Eval(noBeam, true, false, out lines, out _) == CongregationAlarmCause.None && lines == 0, "A player with no active held beam lit the congregant");
        Require(Eval(BeamPair(behind, atHead, 18f), false, false, out _, out _) == CongregationAlarmCause.None, "A beam blocked by a wall lit the congregant");
        Require(Eval(BeamPair(behind, Forward, 5f), true, false, out lines, out _) == CongregationAlarmCause.Light && lines == 1, "A beam reaching only the chest did not light the congregant");

        Require(FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(true, false, true, true, true), "A held, switched-on, charged, emitting flashlight did not qualify");
        Require(!FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(true, false, false, true, true), "A switched-off flashlight qualified");
        Require(!FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(true, true, true, true, true), "A pocketed lamp (helmet lamp) qualified");
        Require(!FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(true, false, true, false, true), "An empty-battery flashlight qualified");
        Require(!FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(false, false, true, true, true), "A flashlight not held by this player qualified");
        Require(!FlashlightBeamAwareness.QualifiesAsActiveHeldBeam(true, false, true, true, false), "A flashlight whose light is not emitting qualified");
        FlashlightBeamAwareness.ClampBeam(50f, 120f, out float range, out float half);
        Require(range == 20f && half == 18f, "A long wide beam was not capped at 20 m and 18 deg");
        FlashlightBeamAwareness.ClampBeam(10f, 20f, out range, out half);
        Require(range == 10f && half == 10f, "A short narrow beam was altered by the cap instead of using its own range and half angle");

        // One-shot injury/death alarm.
        bool latch = false;
        int raised = 0;
        if (CongregantPerception.DamageRaisesAlarmImmediately(false) && TryRaise(ref latch, true, true)) raised++;
        Require(raised == 1, "A non-lethal hit did not raise the alarm");
        Require(!TryRaise(ref latch, true, true), "A second hit raised the one-shot alarm again");
        latch = false;
        raised = 0;
        if (CongregantPerception.DamageRaisesAlarmImmediately(true) && TryRaise(ref latch, true, true)) raised++;
        Require(raised == 0, "A lethal hit raised the alarm itself instead of leaving it to the death path");
        Require(CongregantPerception.ResolveKill(false, false, true, false) == CongregationKillOutcome.Continue, "A non-white death with survivors did not continue the ritual");
        if (TryRaise(ref latch, true, true)) raised++;
        if (TryRaise(ref latch, true, true)) raised++;
        Require(raised == 1, "A lethal hit did not alarm exactly once through the death path");
        latch = false;
        Require(!TryRaise(ref latch, false, true) && !latch, "A peer copy raised the alarm");
        Require(!TryRaise(ref latch, true, false) && !latch, "The alarm was raised outside the ritual phases");
        Require(CongregantPerception.ResolveKill(false, true, true, false) == CongregationKillOutcome.RuinWhiteLeader, "The white leader's death did not take precedence");
        Require(CongregantPerception.ResolveKill(false, false, false, false) == CongregationKillOutcome.RuinAllDead, "The last congregant's death did not ruin the ceremony");
        Require(CongregantPerception.ResolveKill(false, false, false, true) == CongregationKillOutcome.Continue, "A death with pending spawns ruined the ceremony");
        Require(CongregantPerception.ResolveKill(true, true, false, false) == CongregationKillOutcome.Continue, "A death after the ceremony completed ruined it");

        // Deterministic fallback target.
        Require(CongregantPerception.IsNearerCandidate(7f, 5, false, 0f, 0), "The first candidate did not win");
        Require(CongregantPerception.IsNearerCandidate(3f, 9, true, 4f, 1), "A nearer candidate lost");
        Require(!CongregantPerception.IsNearerCandidate(5f, 0, true, 4f, 1), "A farther candidate won");
        Require(CongregantPerception.IsNearerCandidate(4f, 1, true, 4f, 2), "An exact tie did not go to the lower id when it came later");
        Require(!CongregantPerception.IsNearerCandidate(4f, 2, true, 4f, 1), "An exact tie did not keep the lower id when it came later");
        Require(!CongregantPerception.IsNearerCandidate(float.NaN, 0, false, 0f, 0) && !CongregantPerception.IsNearerCandidate(float.NaN, 0, true, 4f, 1), "A NaN distance won");

        // Glance.
        Require(Near(CongregantPerception.SignedYawDegrees(Forward, new PerceptionVector(1, 0, 0)), 90f, .001f), "A target to the right was not +90 deg");
        Require(Near(CongregantPerception.SignedYawDegrees(Forward, new PerceptionVector(-1, 0, 0)), -90f, .001f), "A target to the left was not -90 deg");
        Require(CongregantPerception.QuantizeGlance(66f, 0) == 3 && CongregantPerception.QuantizeGlance(-66f, 0) == -3, "The authored yaw did not quantize to the full step");
        Require(CongregantPerception.QuantizeGlance(0f, 0) == 0, "Straight ahead did not quantize to 0");
        Require(CongregantPerception.QuantizeGlance(200f, 0) == 3, "An over-wide yaw was not clamped to the full step");
        Require(CongregantPerception.QuantizeGlance(1.6f * 22f, 1) == 1, "Glance step moved before the hysteresis band was crossed");
        Require(CongregantPerception.QuantizeGlance(1.8f * 22f, 1) == 2, "Glance step did not move after the hysteresis band was crossed");
        Require(!CongregantPerception.IsGlanceCandidate(10.5f, 0f), "A player beyond 10 m was a glance candidate");
        Require(!CongregantPerception.IsGlanceCandidate(5f, 101f), "A player past 100 deg was a glance candidate");
        Require(CongregantPerception.IsGlanceCandidate(5f, -90f), "A player 90 deg to the left within 10 m was not a glance candidate");
        Require(CongregantPerception.ShouldSendGlance(0, 2, .1f, 0f), "Clearing the glance was held back");
        Require(!CongregantPerception.ShouldSendGlance(2, 1, .1f, 0f), "A changed glance step was sent inside the resend interval");
        Require(CongregantPerception.ShouldSendGlance(2, 1, .6f, 0f), "A changed glance step was not sent after the resend interval");
        Require(!CongregantPerception.ShouldSendGlance(2, 2, 100f, 0f), "An unchanged glance step was sent");

        float yaw = 0f;
        float oneTick = CongregantPerception.StepGlanceYaw(0f, 3, .04f);
        Require(oneTick > 0f && oneTick <= CongregantPerception.GlanceEasePerSecond * .04f + 1e-6f, "One glance tick moved faster than the ease rate");
        for (int i = 0; i < 15; i++)
        {
            float next = CongregantPerception.StepGlanceYaw(yaw, 3, .04f);
            Require(next - yaw <= CongregantPerception.GlanceEasePerSecond * .04f + 1e-6f && next <= 1f, "Glance easing moved too fast or overshot +1");
            yaw = next;
        }
        Require(yaw == 1f, "Glance did not reach +1 within 0.6 s");
        for (int i = 0; i < 15; i++)
        {
            yaw = CongregantPerception.StepGlanceYaw(yaw, 0, .04f);
            Require(yaw >= 0f, "Glance easing overshot 0 on the way back");
        }
        Require(yaw == 0f, "Glance did not return to 0 for step 0");
        CheckGlanceSelectionRows();
    }

    static void Main()
    {
        // Measured contact frames on the retargeted clips: t = (frame - 1) / 30.
        Require(Near(CongregantAttackWindow.KnifeInwardContactSeconds, 36f / 30f, .001f)
            && Near(CongregantAttackWindow.KnifeInwardDurationSeconds, 66f / 30f, .001f), "KnifeInward timing is not frame 37 of 67");
        Require(Near(CongregantAttackWindow.KnifeOutwardContactSeconds, 25f / 30f, .001f)
            && Near(CongregantAttackWindow.KnifeOutwardDurationSeconds, 61f / 30f, .001f), "KnifeOutward timing is not frame 26 of 62");
        CheckSlash(CongregantAttackWindow.KnifeInwardIndex, "KnifeInward");
        CheckSlash(CongregantAttackWindow.KnifeOutwardIndex, "KnifeOutward");
        Require(CongregantAttackWindow.ContactSeconds(CongregantAttackWindow.KnifeInwardIndex)
            != CongregantAttackWindow.ContactSeconds(CongregantAttackWindow.KnifeOutwardIndex), "Both slashes share one contact time");

        int first = CongregantAttackWindow.KnifeInwardIndex;
        int second = CongregantAttackWindow.NextAttackIndex(first);
        Require(second == CongregantAttackWindow.KnifeOutwardIndex && CongregantAttackWindow.NextAttackIndex(second) == first, "Slashes do not alternate");

        var replacement = new CongregantAttackWindow();
        replacement.Begin(31, 300, CongregantAttackWindow.KnifeOutwardContactSeconds, CongregantAttackWindow.KnifeOutwardDurationSeconds);
        replacement.Cancel();
        replacement.Begin(32, 301, CongregantAttackWindow.KnifeInwardContactSeconds, CongregantAttackWindow.KnifeInwardDurationSeconds);
        Require(!replacement.TryConsume(301 + CongregantAttackWindow.KnifeOutwardContactSeconds, out _), "A replacement attack inherited its predecessor's timer");
        Require(replacement.TryConsume(301 + CongregantAttackWindow.KnifeInwardContactSeconds, out ulong target) && target == 32, "A replacement attack retained its predecessor's victim");
        replacement.Begin(0, 400, CongregantAttackWindow.KnifeInwardContactSeconds, CongregantAttackWindow.KnifeInwardDurationSeconds); // Host client ID zero is a valid target, not an empty sentinel.
        Require(replacement.TryConsume(402, out target) && target == 0, "Host target was dropped");

        // Reach: the damage test and the impact-sound test (range plus front half).
        Require(CongregantAttackWindow.IsInReach(0, 0, 1.2f, 0, 1, 1.65f), "A victim straight ahead in range was missed");
        Require(CongregantAttackWindow.IsInReach(1.1f, .3f, .2f, 0, 1, 1.65f), "A victim at the side-front in range was missed");
        Require(!CongregantAttackWindow.IsInReach(0, 0, -1.2f, 0, 1, 1.65f), "A victim behind the cultist was hit");
        Require(!CongregantAttackWindow.IsInReach(0, 0, 1.7f, 0, 1, 1.65f), "A victim beyond attack range was hit");
        Require(!CongregantAttackWindow.IsInReach(0, 1.7f, .1f, 0, 1, 1.65f), "Range ignored height");
        Require(CongregantAttackWindow.IsInReach(0, .5f, 0, 0, 1, 1.65f), "A victim directly on the cultist was missed");

        Require(!CongregantLocomotion.WantsRun(true, 6.49f, false, 1.65f), "Walk switched early");
        Require(CongregantLocomotion.WantsRun(true, 6.5f, false, 1.65f), "Distant target did not start running");
        Require(CongregantLocomotion.WantsRun(true, 4, true, 1.65f), "Run chattered inside the distance buffer");
        Require(!CongregantLocomotion.WantsRun(true, 3.5f, true, 1.65f), "Run did not stop before close combat");
        Require(!CongregantLocomotion.WantsRun(false, 100, true, 1.65f), "Lost destination retained run intent");
        Require(!CongregantLocomotion.WantsRun(true, float.PositiveInfinity, true, 1.65f), "Unresolved path distance started a run");
        Require(!CongregantLocomotion.WantsRun(true, 5.5f, true, 4), "Large attack range did not extend the walking buffer");
        float progress = 0;
        for (int i = 0; i < 15; i++) progress = CongregantLocomotion.Advance(progress, true, 1f/30);
        Require(Math.Abs(CongregantLocomotion.Blend(progress)-.5f) < .0001f, "Blend did not reach halfway at half a second");
        float halfway = CongregantLocomotion.Blend(progress);
        progress = CongregantLocomotion.Advance(progress, false, 1f/30);
        Require(CongregantLocomotion.Blend(progress) < halfway && CongregantLocomotion.Blend(progress) > .4f, "Reversal snapped instead of decelerating");
        for (int i = 0; i < 40; i++) progress = CongregantLocomotion.Advance(progress, false, 1f/30);
        Require(progress == 0 && CongregantLocomotion.Blend(progress) == 0, "Walk endpoint drifted");
        for (int i = 0; i < 40; i++) progress = CongregantLocomotion.Advance(progress, true, 1f/30);
        Require(progress == 1 && CongregantLocomotion.Blend(progress) == 1, "Run endpoint drifted");

        // Creepy run: 23 frames; scale changes do not retime contacts.
        Require(Near(CongregantLocomotion.RunClipSeconds, 22f / 30f, .0005f), "Run cycle is not the 0.7333 s creepy run");
        CheckPlantedFootTravel("Red", CongregantLocomotion.WalkStrideSpeed, CongregantLocomotion.RedRunStrideSpeed);
        CheckPlantedFootTravel("Black", CongregantLocomotion.BlackWalkStrideSpeed, CongregantLocomotion.BlackRunStrideSpeed);
        CheckPlantedFootTravel("White", CongregantLocomotion.WalkStrideSpeed, CongregantLocomotion.WhiteRunStrideSpeed);

        Console.WriteLine("CongregantAnimationRegression: distance hysteresis, loss of target, attack buffer and reversible gait transitions passed.");
        Console.WriteLine("CongregantAnimationRegression: per-slash contact timing, cancellation, one-shot delivery, alternation, reach, replacement and host target passed.");
        Console.WriteLine("CongregantAnimationRegression: creepy-run cycle and planted-foot travel across each role's walk/flee/run blends passed.");
        CheckPerceptionRows();
        Console.WriteLine("CongregantAnimationRegression: sight cone, hearing, flashlight beam, one-shot alarm, fallback target and glance rules passed.");
        SeraphimFrameBudgetChecks.Run();
        CongregationProgressChecks.Run();
        SeraphimSummonPrewarmChecks.Run();
        SeraphimEyeAimChecks.Run();
        CongregationAudioMixChecks.Run();
        CongregantFootfallChecks.Run();
    }
}
