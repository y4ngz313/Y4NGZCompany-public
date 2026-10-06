using System;
using Y4NGZCompany.Escalations.Congregation;

internal static class Program
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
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
        SeraphimFrameBudgetChecks.Run();
        CongregationProgressChecks.Run();
        SeraphimSummonPrewarmChecks.Run();
        SeraphimEyeAimChecks.Run();
        CongregationAudioMixChecks.Run();
        CongregantFootfallChecks.Run();
    }
}
