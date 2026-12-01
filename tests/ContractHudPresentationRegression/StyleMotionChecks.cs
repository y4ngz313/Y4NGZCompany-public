using System;
using Y4NGZCompany.Contracts._Shared;

// #1684 A5: the Vanilla card styles' motion (ContractHudStyleMotion): the settle/hide flicker, the Minimal rule and the
// main row's typewriter start, and a Bracket segment driven frame by frame on a fake clock. Frames are 1/64 s so every
// sampled time is exact in binary.
internal static class StyleMotionChecks
{
    private const float Frame = 1f / 64f;

    internal static void Run(Action<bool, string> check)
    {
        Flicker(check);
        Rule(check);
        BracketBuild(check);
        BracketRespanAndCollapse(check);
        BracketGuards(check);
        BracketJoins(check);
        Timeline(check);
    }

    private static void Flicker(Action<bool, string> check)
    {
        check(ContractHudStyleMotion.FlickerAlpha(.0125f) == 1f && ContractHudStyleMotion.FlickerAlpha(.0375f) == .745f
                && ContractHudStyleMotion.FlickerAlpha(.0625f) == .545f && ContractHudStyleMotion.FlickerAlpha(.0875f) == .745f
                && ContractHudStyleMotion.FlickerAlpha(.11f) == 1f,
            "#1684 flicker: alpha holds 1/.745/.545/.745/1 between its keys at .025 s steps");
        check(ContractHudStyleMotion.FlickerOffset(.0125f) == 0f && ContractHudStyleMotion.FlickerOffset(.025f) == -4f
                && ContractHudStyleMotion.FlickerOffset(.0625f) == -4f && ContractHudStyleMotion.FlickerOffset(.0875f) == -4f
                && ContractHudStyleMotion.FlickerOffset(.10f) == 0f && ContractHudStyleMotion.FlickerOffset(.11f) == 0f,
            "#1684 flicker: the 4-unit blip toward the screen centre shows only inside [.025, .10)");
        check(ContractHudStyleMotion.FlickerAlpha(-.01f) == 1f && ContractHudStyleMotion.FlickerAlpha(float.NaN) == 1f
                && ContractHudStyleMotion.FlickerAlpha(.10f) == 1f && ContractHudStyleMotion.FlickerOffset(float.NaN) == 0f,
            "#1684 flicker: outside its .10 s, and for a NaN clock, the card is untouched (alpha 1, offset 0)");
    }

    private static void Rule(Action<bool, string> check)
    {
        bool rises = true;
        float last = ContractHudStyleMotion.RuleFill(0f);
        for (int k = 1; k <= 24; k++)
        {
            float fill = ContractHudStyleMotion.RuleFill(k * Frame);
            if (k * Frame < ContractHudStyleMotion.RuleDrawSeconds ? fill <= last : fill != 1f) rises = false;
            last = fill;
        }
        check(ContractHudStyleMotion.RuleFill(0f) == 0f && ContractHudStyleMotion.RuleFill(.25f) == 1f && rises,
            "#1684 rule: the Minimal rule draws from 0 to full over .25 s, rising every frame, then stays full");
        check(ContractHudStyleMotion.RuleFill(-1f) == 0f && ContractHudStyleMotion.RuleFill(float.NaN) == 0f,
            "#1684 rule: a NaN or negative clock draws nothing");
        // Ease-out 1-(1-u)^2: the main row may type once the rule reaches .40, at u = 1 - sqrt(.6).
        float delay = ContractHudStyleMotion.RuleTypewriterDelay;
        check(ContractHudStyleMotion.RuleFill(delay) >= .40f && ContractHudStyleMotion.RuleFill(MathF.BitDecrement(delay)) < .40f
                && Math.Abs(delay - .25 * (1 - Math.Sqrt(.6))) < 1e-6,
            "#1684 rule: the typewriter delay is the first moment the rule reaches .40; got " + delay);
    }

    // Built at t = 0 toward centre 100, half-span 40.
    private static void BracketBuild(Action<bool, string> check)
    {
        var segment = new ContractHudBracketSegment();
        check(segment.Phase == ContractHudBracketPhase.Hidden && !segment.Visible && !segment.EndTicksVisible,
            "#1684 bracket: a new segment draws nothing");

        segment.Begin(0f);
        segment.Step(0f, 100f, 40f);
        bool tickHeld = segment.Phase == ContractHudBracketPhase.Tick && segment.HalfSpan == 2f && segment.Centre == 100f;
        int firstGrow = -1, firstReady = -1, firstBuilt = -1;
        bool rising = true, belowTarget = true, ticksEarly = false;
        float last = segment.HalfSpan;
        for (int k = 1; k <= 30; k++)
        {
            segment.Step(k * Frame, 100f, 40f);
            if (segment.Phase == ContractHudBracketPhase.Tick) tickHeld &= segment.HalfSpan == 2f;
            if (firstGrow < 0 && segment.Phase == ContractHudBracketPhase.Grow) firstGrow = k;
            if (firstReady < 0 && segment.TypewriterReady) firstReady = k;
            if (firstBuilt < 0 && segment.Phase == ContractHudBracketPhase.Built) firstBuilt = k;
            if (firstBuilt < 0 && segment.HalfSpan >= 40f) belowTarget = false;
            if (segment.EndTicksVisible && segment.Phase != ContractHudBracketPhase.Built) ticksEarly = true;
            if (segment.HalfSpan < last) rising = false;
            last = segment.HalfSpan;
        }
        // The tick holds for 2/60 s: frames 1 and 2 (<= .03125) still tick, frame 3 (.046875) grows.
        check(tickHeld && firstGrow == 3,
            "#1684 bracket: the 4-unit centre tick holds for 2/60 s before the growth; growth began on frame " + firstGrow);
        // The growth ends .30 s after the tick, at .3333 s: frame 21 (.328) still grows, frame 22 (.344) is built.
        check(firstBuilt == 22 && belowTarget && rising && !ticksEarly
                && segment.HalfSpan == 40f && segment.Centre == 100f && segment.EndTicksVisible,
            "#1684 bracket: the segment grows over .30 s after the tick and its end ticks snap in only once built; built on frame "
                + firstBuilt);
        // Half the growth, .1833 s: frame 11 (.172) is too early, frame 12 (.1875) types; the timeline helper agrees.
        float typeAfterChrome = ContractHudStyleMotion.TypewriterDelay(ContractCardPresentation.Bracket)
            - ContractHudStyleMotion.ChromeStartDelay(ContractCardPresentation.Bracket);
        check(firstReady == 12 && firstReady == (int)Math.Ceiling(typeAfterChrome / Frame),
            "#1684 bracket: the row types at 50 % of the growth and not a frame before; ready on frame " + firstReady);
    }

    private static void BracketRespanAndCollapse(Action<bool, string> check)
    {
        var segment = new ContractHudBracketSegment();
        segment.Begin(0f);
        for (int k = 0; k <= 30; k++)
            segment.Step(k * Frame, 100f, 40f);

        // A built segment eases to a new target over .24 s from where it is drawn.
        segment.Step(31 * Frame, 120f, 60f);
        bool noJump = segment.HalfSpan == 40f && segment.Centre == 100f;
        for (int k = 32; k <= 46; k++)
            segment.Step(k * Frame, 120f, 60f);
        // Frame 46 is .234 s into the tween: still easing; frame 47 (.25 s) has arrived.
        bool easing = segment.HalfSpan > 40f && segment.HalfSpan < 60f && segment.EndTicksVisible;
        segment.Step(47 * Frame, 120f, 60f);
        check(noJump && easing && segment.HalfSpan == 60f && segment.Centre == 120f,
            "#1684 bracket: a built segment re-spans to a changed block over .24 s without jumping");

        // A target changing mid-tween eases on from the drawn span, never snapping back or ahead.
        segment.Step(50 * Frame, 120f, 80f);
        for (int k = 51; k <= 53; k++)
            segment.Step(k * Frame, 120f, 80f);
        float before = segment.HalfSpan;
        segment.Step(54 * Frame, 120f, 100f);
        float retargeted = segment.HalfSpan;
        segment.Step(55 * Frame, 120f, 100f);
        check(retargeted > before && retargeted < 80f && segment.HalfSpan > retargeted,
            "#1684 bracket: a target changing mid-tween continues from the drawn span");
        for (int k = 56; k <= 72; k++)
            segment.Step(k * Frame, 120f, 100f);

        // The hide: collapse to the centre over .20 s, whatever the block does meanwhile.
        segment.Collapse(80 * Frame);
        bool centreHeld = true, shrinking = true;
        float last = 100f;
        for (int k = 80; k <= 92; k++)
        {
            segment.Step(k * Frame, 0f, 10f);
            centreHeld &= segment.Centre == 120f;
            if (segment.HalfSpan > last || (k > 80 && segment.HalfSpan == last) || segment.HalfSpan <= 0f) shrinking = false;
            last = segment.HalfSpan;
        }
        segment.Step(93 * Frame, 0f, 10f);
        check(centreHeld && shrinking && segment.Centre == 120f && segment.HalfSpan == 0f && segment.IsCollapsed
                && !segment.Visible && !segment.EndTicksVisible,
            "#1684 bracket: a collapse shrinks the segment to its own centre in .20 s");

        segment.Reset();
        check(segment.Phase == ContractHudBracketPhase.Hidden && segment.HalfSpan == 0f && !segment.Visible
                && !segment.TypewriterReady && !segment.EndTicksVisible,
            "#1684 bracket: Reset leaves nothing drawn and no typewriter latch");

        segment.Begin(2f);
        segment.Step(2f, 50f, 30f);
        check(segment.Phase == ContractHudBracketPhase.Tick && segment.HalfSpan == 2f && !segment.TypewriterReady,
            "#1684 bracket: a later Begin rebuilds from the centre tick");
    }

    private static void BracketGuards(Action<bool, string> check)
    {
        var hidden = new ContractHudBracketSegment();
        hidden.Collapse(0f);
        hidden.Step(1f, 50f, 30f);
        check(hidden.Phase == ContractHudBracketPhase.Hidden && !hidden.Visible,
            "#1684 bracket: collapsing a segment that never built draws nothing");

        var segment = new ContractHudBracketSegment();
        segment.Begin(1f);
        segment.Step(.5f, 100f, 40f);
        check(segment.Phase == ContractHudBracketPhase.Tick && segment.HalfSpan == 2f,
            "#1684 bracket: a clock reading before the build counts as no time passed");
        for (int k = 0; k <= 30; k++)
            segment.Step(1f + k * Frame, 100f, 40f);
        segment.Step(float.NaN, 0f, 0f);
        check(segment.Phase == ContractHudBracketPhase.Built && segment.HalfSpan == 40f && segment.Centre == 100f,
            "#1684 bracket: a NaN clock reading changes nothing");

        var early = new ContractHudBracketSegment();
        early.Begin(0f);
        for (int k = 0; k <= 8; k++)
            early.Step(k * Frame, 100f, 40f);
        float grown = early.HalfSpan;
        early.Collapse(8 * Frame);
        early.Step(8 * Frame, 100f, 40f);
        bool fromDrawn = early.HalfSpan == grown && grown > 2f && grown < 40f;
        early.Step(21 * Frame, 100f, 40f);
        check(fromDrawn && early.IsCollapsed && early.HalfSpan == 0f,
            "#1684 bracket: a hide mid-growth collapses from the drawn span");
    }

    private static void BracketJoins(Action<bool, string> check)
    {
        ContractHudStyleMotion.BracketJoin(100f, 110f, out float upperEnd, out float lowerStart);
        check(upperEnd == 102f && lowerStart == 108f,
            "#1684 bracket: segments over blocks 10 units apart meet 6 apart around the gap's middle");
        ContractHudStyleMotion.BracketJoin(100f, 104f, out upperEnd, out lowerStart);
        bool narrow = upperEnd == 99f && lowerStart == 105f;
        ContractHudStyleMotion.BracketJoin(120f, 110f, out upperEnd, out lowerStart);
        check(narrow && upperEnd == 112f && lowerStart == 118f,
            "#1684 bracket: a narrower gap or an overlap mid-tween still leaves the segments exactly 6 apart, never crossing");
    }

    private static void Timeline(Action<bool, string> check)
    {
        const ContractCardPresentation themed = ContractCardPresentation.Themed;
        const ContractCardPresentation framed = ContractCardPresentation.Framed;
        const ContractCardPresentation minimal = ContractCardPresentation.Minimal;
        const ContractCardPresentation bracket = ContractCardPresentation.Bracket;
        check(!ContractHudStyleMotion.FlickersOnSettle(themed) && !ContractHudStyleMotion.FlickersOnSettle(framed)
                && ContractHudStyleMotion.TypewriterDelay(themed) == 0f && ContractHudStyleMotion.TypewriterDelay(framed) == 0f
                && ContractHudStyleMotion.HideDelayBeforeFade(themed) == 0f && ContractHudStyleMotion.HideDelayBeforeFade(framed) == 0f
                && ContractHudStyleMotion.ChromeStartDelay(themed) == 0f && ContractHudStyleMotion.ChromeStartDelay(framed) == 0f,
            "#1684 timeline: a theme's card and Framed type and fade as today, with no flicker or delay");
        check(ContractHudStyleMotion.FlickersOnSettle(minimal) && ContractHudStyleMotion.FlickersOnSettle(bracket)
                && ContractHudStyleMotion.ChromeStartDelay(minimal) == .10f && ContractHudStyleMotion.ChromeStartDelay(bracket) == .10f,
            "#1684 timeline: Minimal and Bracket start their rule or bracket once the .10 s settle flicker ends");
        check(ContractHudStyleMotion.TypewriterDelay(minimal) == .10f + ContractHudStyleMotion.RuleTypewriterDelay
                && Math.Abs(ContractHudStyleMotion.TypewriterDelay(minimal) - (.10 + .25 * (1 - Math.Sqrt(.6)))) < 1e-6
                && Math.Abs(ContractHudStyleMotion.TypewriterDelay(bracket) - (.10 + 2.0 / 60 + .15)) < 1e-6,
            "#1684 timeline: Minimal types after the flicker and 40 % of the rule, Bracket after the flicker, tick and half the growth");
        check(ContractHudStyleMotion.HideDelayBeforeFade(minimal) == .10f
                && Math.Abs(ContractHudStyleMotion.HideDelayBeforeFade(bracket) - .30) < 1e-6,
            "#1684 timeline: before the .5 s fade Minimal flickers (.10 s); Bracket collapses (.20 s) and then flickers");
    }
}
