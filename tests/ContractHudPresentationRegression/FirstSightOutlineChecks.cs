using System;
using Y4NGZCompany.Contracts.ObjectiveHints;
using Y4NGZCompany.ShipSystems.Rendering.Outlines;

// Drives the production first-sight outline policy without Unity: its per-target/round
// latch and its pop-in / hold / fade timing under Core's halo style. The outline itself
// (renderer eligibility, the pity window taking over a live outline, the halo on
// screen and the dimmer through-wall part) requires live proof.
internal static class FirstSightOutlineChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const float epsilon = .0001f;
        check(Math.Abs(FirstSightOutlinePolicy.DurationSeconds - 2f) < epsilon
            && Math.Abs(FirstSightOutlinePolicy.HoldSeconds - 1.7667f) < epsilon,
            "first-sight outline: gone 2s after the sighting, the hold ending one fade (0.2333s) before");
        float hold = FirstSightOutlinePolicy.HoldSeconds;
        (float t, float expected)[] envelope =
        {
            (0f, 0f), (.0667f, .3f), (.25f, .8425f), (.45f, 1f), (1.7667f, 1f), (1.8f, 1f),
            (1.8834f, .3f), (float.NaN, 0f),
        };
        bool envelopeMatches = true;
        foreach ((float t, float expected) in envelope)
            envelopeMatches &= Math.Abs(OutlineHaloStyle.Opacity(t, 0f, hold) - expected) < epsilon;
        check(envelopeMatches,
            "first-sight outline: pops in 0 -> 0.3 -> 0.8425 -> 1 by 0.45s, holds at full, then fades through 0.3 and is gone at 2s");
        check(Math.Abs(OutlineHaloStyle.Opacity(2f, 0f, hold)) < epsilon
            && OutlineHaloStyle.Opacity(-epsilon, 0f, hold) == 0f,
            "first-sight outline: dark at 2s and before the sighting");
        check(OutlineHaloStyle.FadeFinished(2f + 1e-4f, hold) && !OutlineHaloStyle.FadeFinished(1.99f, hold),
            "first-sight outline: the fade has finished just past 2s and not at 1.99s");

        var policy = new FirstSightOutlinePolicy();
        bool first = policy.TryConsume(61, true, false);
        bool second = policy.TryConsume(61, true, false);
        policy.Reset();
        check(first && !second && policy.TryConsume(61, true, false),
            "first-sight outline: a target outlines once per round and again after round reset");

        policy.Reset();
        check(!policy.TryConsume(62, false, false)
            && !policy.TryConsume(62, true, false),
            "first-sight outline: a disabled first sighting is consumed and never replays");
        check(!policy.TryConsume(63, true, true)
            && !policy.TryConsume(63, true, false),
            "first-sight outline: a pity blink on the target consumes and suppresses its outline");
        check(policy.TryConsume(64, true, false),
            "first-sight outline: suppressed targets do not consume unrelated targets");

        float[] opacities = { .1f, .5f, .9f };
        bool popInRoundTrips = true;
        foreach (float opacity in opacities)
            popInRoundTrips &= Math.Abs(OutlineHaloStyle.PopIn(OutlineHaloStyle.InversePopIn(opacity)) - opacity) < epsilon;
        check(popInRoundTrips,
            "first-sight outline: a sighting joining a fading cue resumes the pop-in at the opacity the fade left");

        check(ObjectiveOutlineOwners.HintChannel == 2,
            "first-sight outline: every hint draws on Core channel 2, Blue");
    }
}
