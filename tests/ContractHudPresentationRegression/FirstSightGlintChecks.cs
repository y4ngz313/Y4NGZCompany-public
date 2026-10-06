using System;
using Y4NGZCompany.Contracts.ObjectiveHints;

// #1343. Drives production per-target/round policy and Locate completion gate without Unity;
// scene visibility, shader ownership, target collection and material restoration require live proof.
internal static class FirstSightGlintChecks
{
    private const string Defuse = "defuse.locate";
    private const string Blackout = "blackout.locate";

    internal static void Run(Action<bool, string> check)
    {
        var policy = new ObjectiveGlintPolicy();
        check(policy.TryConsume(41, true, false, false)
            && !policy.TryConsume(41, true, false, false),
            "first-sight glint: a target plays only once per round");
        check(policy.TryConsume(42, true, false, false),
            "first-sight glint: another target on the same objective retains its own first sight");
        policy.Reset();
        check(policy.TryConsume(41, true, false, false),
            "first-sight glint: round reset admits the same target again");

        policy.Reset();
        check(!ObjectiveGlintPolicy.Enabled(false, true)
            && !policy.TryConsume(51, ObjectiveGlintPolicy.Enabled(false, true), false, false)
            && !policy.TryConsume(51, ObjectiveGlintPolicy.Enabled(true, true), false, false),
            "first-sight glint: disabled master consumes the first sight without delayed replay");
        check(!ObjectiveGlintPolicy.Enabled(true, false)
            && !policy.TryConsume(52, ObjectiveGlintPolicy.Enabled(true, false), false, false)
            && !policy.TryConsume(52, ObjectiveGlintPolicy.Enabled(true, true), false, false),
            "first-sight glint: disabled accent consumes the first sight without delayed replay");
        check(!policy.TryConsume(53, true, true, false)
            && !policy.TryConsume(53, true, false, false),
            "first-sight glint: word-only pity ownership consumes and suppresses the same target");
        check(!policy.TryConsume(54, true, false, true)
            && !policy.TryConsume(54, true, false, false),
            "first-sight glint: an outlined target consumes and suppresses its accent");
        check(policy.TryConsume(55, true, false, false),
            "first-sight glint: suppressed targets do not disable unrelated targets");

        const float epsilon = .0001f;
        check(ObjectiveGlintPolicy.Envelope(-epsilon) == 0f
            && ObjectiveGlintPolicy.Envelope(0f) == 0f
            && Math.Abs(ObjectiveGlintPolicy.Envelope(.075f) - .5f) < epsilon
            && Math.Abs(ObjectiveGlintPolicy.Envelope(.15f) - 1f) < epsilon,
            "first-sight glint: 0.15s onset rises once from dark to full intensity");
        check(Math.Abs(ObjectiveGlintPolicy.Envelope(.6f) - 1f) < epsilon
            && Math.Abs(ObjectiveGlintPolicy.Envelope(.9f) - .5f) < epsilon
            && ObjectiveGlintPolicy.Envelope(1.2f) == 0f
            && ObjectiveGlintPolicy.Envelope(2f) == 0f,
            "first-sight glint: flat hold then 0.6s fade ends at 1.2s without pulse");

        check(ObjectiveGlintTransition.IsCompleted(Defuse, true, 0, Defuse, true, 1)
            && !ObjectiveGlintTransition.IsCompleted(Defuse, false, 1, Defuse, true, 1),
            "first-sight glint: same Locate row must transition unfound to found while observed");
        check(!ObjectiveGlintTransition.IsCompleted(Blackout, true, 1, Blackout, false, 2)
            && ObjectiveGlintTransition.IsCompleted(Blackout, true, 2, Blackout, true, 3),
            "first-sight glint: partial breaker progress is not a completion cue");
        check(!ObjectiveGlintTransition.IsCompleted(Defuse, true, 0, Blackout, true, 1)
            && !ObjectiveGlintTransition.IsCompleted(Defuse, true, 0, null, true, 1)
            && !ObjectiveGlintTransition.IsCompleted(null, false, 0, Defuse, true, 1),
            "first-sight glint: row switch, disappearance or initially found row cannot complete");
    }
}
