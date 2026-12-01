using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The insanity HUD dropout: its model's lead-in, gone lengths, triggers and exits (HudDropoutModel), the frame lead-in in
// the flicker model, HUD opacity's dropout factor, the gate term, its effects over the real suppression registry beside
// the Hide HUD key's hold and other holders (HudDropoutEffects, HudManualHideHold) and the silenced HUD cues
// (HudDropoutCues). Timed fades step only through HudSuppressionFader.Advance and deferred destroys land only at
// Object.EndFrame. Every message starts with its row id (DRP-...).
internal static class HudDropoutRows
{
    private const float Dt = 1f / 144f;
    private const float KeySeconds = GameplayUiTransitionFade.ManualHideSeconds;
    private const string Dropout = HudManualHideHold.DropoutHolder;
    private const string Manual = HudManualHideHold.Holder;
    private const string Station = "DRP.StationStandIn";
    private const string DeathScreen = "DRP.DeathScreenStandIn";
    private const float Setting = 0.6f;
    private const float Slack = 1e-4f;
    private const int AllSurfaces = -1;

    private delegate void Exit(Rig rig, HudDropoutInput live);

    internal static void Run(Action<bool, string> check)
    {
        StockLeadInIsAnIrregularDyingBulb(check);
        FrameLeadInDipsThroughoutAtAnyLight(check);
        FlickerLeadInEndsCleanly(check);
        GoneLastsTheDrawnLengthThenIdle(check);
        SameSeedGivesTheSameDropout(check);
        FirstOnsetNormalThenLongerAndOneDropoutPerCrossing(check);
        WobblesAndEventsDuringARunNeverChain(check);
        RoundNotLiveAndReviveStartFresh(check);
        AResetWithTheShareHighWaitsForARise(check);
        TheShipLeavingIsNotALiveRound(check);
        EventsWaitWhileTheDropoutCannotStart(check);
        ToggleOffNeverLeavesIdleAndKeepsOpacityOnTheSetting(check);
        GateNamesTheDropoutBetweenTheKeyAndTheWindowAndSnaps(check);
        EveryExitPutsEverythingBack(check);
        DeathInTheGonePhaseEndsItBesideADeathScreenClaim(check);
        TheLowestSettingComesBackExactly(check);
        ReplacedHudEndsTheDropoutAndLetsGoOfItsSounds(check);
        DropoutKeyAndStationHoldersStackInAnyReleaseOrder(check);
        TheKeyAndTheDropoutNeverReleaseEachOther(check);
        HudCuesSilentOnlyWhileGone(check);
        DestroyedSourcesAndCuesAreNeverSilenced(check);
        AFullDropoutAllocatesNothing(check);
    }

    // Seconds 0..1.5 of fifty stock-route lead-ins at 1 ms: cuts to DropoutMin, dips strictly between, on/off flips,
    // stretches of unequal length that shrink toward the end, never a ramp, and the last stretch a cut ending at 1.5 s.
    private static void StockLeadInIsAnIrregularDyingBulb(Action<bool, string> check)
    {
        bool cuts = true, dips = true, wavers = true, unequal = true, endsAtLeadIn = true, phases = true;
        int fewestFlips = int.MaxValue;
        float early = 0f, late = 0f;
        int earlyCount = 0, lateCount = 0;
        for (uint seed = 1; seed <= 50; seed++)
        {
            var model = new HudDropoutModel(seed);
            HudDropoutInput live = Live();
            float start = Begin(model, 10f, live);
            bool cut = false, dip = false, rose = false, fell = false;
            int flips = 0;
            float last = model.StockFactor;
            for (int ms = 1; ms < 1500; ms++)
            {
                model.Step(start + ms * 0.001f, live);
                float f = model.StockFactor;
                phases &= model.Phase == HudDropoutPhase.LeadIn && !model.LeadInFrame;
                cut |= f == HudOpacity.DropoutMin;
                dip |= f > HudOpacity.DropoutMin && f < HudDropoutModel.OnLevelMin;
                rose |= f > last;
                fell |= f < last;
                if ((f >= HudDropoutModel.OnLevelMin) != (last >= HudDropoutModel.OnLevelMin))
                    flips++;
                last = f;
            }

            model.Step(start + HudDropoutModel.LeadInSeconds, live);
            phases &= model.Gone && model.StockFactor == 1f;
            cuts &= cut;
            dips &= dip;
            wavers &= rose && fell;
            fewestFlips = Math.Min(fewestFlips, flips);

            var lengths = new HashSet<float>();
            float from = 0f;
            for (int i = 0; i < model.Segments; i++)
            {
                float length = model.SegmentEnd(i) - from;
                lengths.Add(length);
                if ((i & 1) == 0 && i < model.Segments - 1)
                {
                    if (from < HudDropoutModel.LeadInSeconds * 0.5f)
                    {
                        early += length;
                        earlyCount++;
                    }
                    else
                    {
                        late += length;
                        lateCount++;
                    }
                }

                from = model.SegmentEnd(i);
            }

            unequal &= lengths.Count >= 3;
            endsAtLeadIn &= model.SegmentEnd(model.Segments - 1) == HudDropoutModel.LeadInSeconds
                && model.SegmentLevel(model.Segments - 1) == HudOpacity.DropoutMin;
        }

        bool shrinks = earlyCount > 0 && lateCount > 0 && early / earlyCount > late / lateCount;
        check(cuts && dips && wavers && unequal && endsAtLeadIn && phases && fewestFlips >= 6 && shrinks,
            $"DRP-1a: every stock lead-in of 50 seeds must cut to DropoutMin, dip strictly between DropoutMin and the on level, "
            + $"rise and fall (never a ramp), flip on/off at least 6 times (fewest {fewestFlips}), have stretches of unequal "
            + "length whose on stretches shrink toward the end, last 1.5 s in LeadIn with no frame lead-in, end on a cut at "
            + "exactly 1.5 s and then go Gone with the factor back at exactly 1.");
    }

    // The frame route's lead-in: the model flags it for 1.5 s with the stock factor held at exactly 1, and the flicker
    // model with that flag dips in every half second of it at Light 1 and at Light 0 with no insanity, never to 0; without
    // the flag, at Light 0 and no insanity, nothing dips.
    private static void FrameLeadInDipsThroughoutAtAnyLight(Action<bool, string> check)
    {
        var model = new HudDropoutModel(5u);
        HudDropoutInput live = Live(frame: true, theme: HudTheme.Immersive);
        float start = Begin(model, 10f, live);
        bool flagged = true;
        for (int cs = 1; cs < 150; cs++)
        {
            model.Step(start + cs * 0.01f, live);
            flagged &= model.LeadInFrame && model.StockFactor == 1f && model.Phase == HudDropoutPhase.LeadIn;
        }

        model.Step(start + HudDropoutModel.LeadInSeconds, live);
        flagged &= model.Gone && !model.LeadInFrame;

        bool throughout = true, aboveZero = true;
        foreach (float light in new[] { 1f, 0f })
        {
            var flicker = new HudFlickerModel(9u);
            var dipped = new bool[3];
            for (int frame = 0; frame * Dt < HudDropoutModel.LeadInSeconds; frame++)
            {
                float t = frame * Dt;
                flicker.Step(t, 0f, light, 1f, AllSurfaces, leadIn: true);
                float lowest = Lowest(flicker);
                aboveZero &= lowest > 0f;
                if (lowest < 1f)
                    dipped[Math.Min(2, (int)(t / 0.5f))] = true;
            }

            throughout &= dipped[0] && dipped[1] && dipped[2];
        }

        var off = new HudFlickerModel(9u);
        bool still = true;
        for (int frame = 0; frame * Dt < HudDropoutModel.LeadInSeconds; frame++)
        {
            off.Step(frame * Dt, 0f, 0f, 1f, AllSurfaces);
            still &= Lowest(off) == 1f;
        }

        check(flagged && throughout && aboveZero && still,
            "DRP-1b: a frame-route lead-in must flag LeadInFrame for 1.5 s with StockFactor exactly 1, then go Gone with "
            + "the flag off; the flicker model with the flag must dip in each half second of it at Light 1 and at Light 0 "
            + "with no insanity, never to 0, and without the flag nothing dips at Light 0.");
    }

    // The lead-in flag falling mid-burst (the toggle off or the player losing control on the frame route, where the
    // flicker keeps stepping): in that step the lead-in's burst ends and every multiplier is written again, a running hit
    // dip and a running flutter stay as they were, nothing dips until the next insanity burst, and that burst comes no
    // sooner than the shortest normal gap at the share.
    private static void FlickerLeadInEndsCleanly(Action<bool, string> check)
    {
        const float share = 0.45f;
        const float hitBrightness = 0.9f;
        float hitDip = 1f - VisorHudLightPlan.SurfaceAlpha(hitBrightness, VisorHudLightModel.ClampStrength(1f));
        var hit = new HudFlickerModel(21u);
        int frame = 0;
        bool deeper = false;
        for (; frame < 200 && !deeper; frame++)
        {
            hit.Step(frame * Dt, share, 1f, hitBrightness, 0, leadIn: true);
            deeper = frame >= 10 && Lowest(hit) < 1f - hitDip;
        }

        hit.Step(frame * Dt, share, 1f, hitBrightness, 0);
        bool hitKept = deeper && hit.Changed != 0 && Every(hit, 1f - hitDip);

        var flutter = new HudFlickerModel(22u);
        int surface = 0;
        float flutterLevel = 1f;
        for (frame = 0; frame < 144 * 25 && surface == 0; frame++)
        {
            flutter.Step(frame * Dt, 0f, 1f, 1f, AllSurfaces);
            surface = Dipped(flutter, out flutterLevel);
        }

        flutter.Step(frame++ * Dt, 0f, 1f, 1f, AllSurfaces, leadIn: true);
        flutter.Step(frame * Dt, 0f, 1f, 1f, AllSurfaces);
        bool flutterKept = surface != 0 && Dipped(flutter, out float after) == surface && after == flutterLevel
            && OnlyDipped(flutter, surface);

        var gap = new HudFlickerModel(23u);
        bool dipping = false;
        for (frame = 0; frame < 200 && !dipping; frame++)
        {
            gap.Step(frame * Dt, share, 1f, 1f, 0, leadIn: true);
            dipping = frame >= 10 && Lowest(gap) < 1f;
        }

        float fall = frame * Dt;
        gap.Step(fall, share, 1f, 1f, 0);
        bool retired = dipping && gap.Changed != 0 && Lowest(gap) == 1f;
        int bursts = gap.Bursts;
        bool quiet = true;
        float next = float.NaN;
        for (int i = 1; i < 144 * 15; i++)
        {
            float now = fall + i * Dt;
            gap.Step(now, share, 1f, 1f, 0);
            if (gap.Bursts != bursts)
            {
                next = now;
                break;
            }

            quiet &= Lowest(gap) == 1f;
        }

        bool waited = next - fall >= ShortestGap(share) - 0.001f;
        check(hitKept && flutterKept && retired && quiet && waited,
            "DRP-1e: the lead-in flag falling mid-burst must end the lead-in's burst in that step and write every multiplier "
            + "again (a running hit dip left on every surface, a running flutter left on its surface), nothing may dip "
            + $"after it until the next insanity burst, and that burst must start no sooner than the shortest normal gap at "
            + $"0.45 ({ShortestGap(share):0.###} s; next after {next - fall:0.###} s).");
    }

    // The first dropout's HUD stays gone for its drawn 3-4 s, the next (longer) one for its drawn 7-8 s, each sampled
    // every 10 ms, then Idle with the factor at 1.
    private static void GoneLastsTheDrawnLengthThenIdle(Action<bool, string> check)
    {
        bool normal = true, longer = true;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var model = new HudDropoutModel(seed);
            HudDropoutInput live = Live();
            float start = Begin(model, 10f, live);
            normal &= !model.Longer && model.GoneSeconds >= HudDropoutModel.GoneMinSeconds
                && model.GoneSeconds < HudDropoutModel.GoneMaxSeconds && HoldsGone(model, start, live);

            live.Share = 0.3f;
            model.Step(start + 20f, live);
            live.Share = 0.45f;
            model.Step(start + 30f, live);
            longer &= model.Longer && model.GoneSeconds >= HudDropoutModel.LongerMinSeconds
                && model.GoneSeconds < HudDropoutModel.LongerMaxSeconds && HoldsGone(model, start + 30f, live);
        }

        check(normal && longer,
            "DRP-1c: the first dropout's HUD must stay gone for its drawn [3, 4) s and a later one for its drawn [7, 8) s, "
            + "from the lead-in's end, then go Idle with StockFactor exactly 1.");
    }

    private static void SameSeedGivesTheSameDropout(Action<bool, string> check)
    {
        var a = new HudDropoutModel(42u);
        var b = new HudDropoutModel(42u);
        var c = new HudDropoutModel(43u);
        HudDropoutInput live = Live();
        Begin(a, 10f, live);
        Begin(b, 10f, live);
        Begin(c, 10f, live);
        bool same = a.GoneSeconds == b.GoneSeconds && a.Segments == b.Segments;
        bool differs = a.GoneSeconds != c.GoneSeconds || a.Segments != c.Segments;
        for (float t = 0.001f; t < 6f; t += 0.001f)
        {
            a.Step(10f + t, live);
            b.Step(10f + t, live);
            c.Step(10f + t, live);
            same &= a.StockFactor == b.StockFactor && a.Phase == b.Phase;
            differs |= a.StockFactor != c.StockFactor;
        }

        check(same && differs,
            "DRP-1d: two models with one seed must give the same bulb, gone length and phases step for step, and a "
            + "neighbouring seed a different one.");
    }

    // The first onset gives a normal dropout; with the share held above it nothing follows; below 0.35 and back is a
    // longer one. Onset and max in one step is one normal dropout; a max event after a fall below 0.90 is a longer one.
    private static void FirstOnsetNormalThenLongerAndOneDropoutPerCrossing(Action<bool, string> check)
    {
        var model = new HudDropoutModel(1u);
        HudDropoutInput live = Live();
        float start = Begin(model, 10f, live);
        bool firstNormal = model.Phase == HudDropoutPhase.LeadIn && !model.Longer;
        bool heldAbove = Run(model, start, 20f, live) && model.Dropouts == 1;
        live.Share = 0.3f;
        model.Step(start + 20.5f, live);
        live.Share = 0.45f;
        model.Step(start + 21f, live);
        bool secondLonger = model.Phase == HudDropoutPhase.LeadIn && model.Longer && model.Dropouts == 2;

        var max = new HudDropoutModel(2u);
        HudDropoutInput full = Live();
        full.Share = 0f;
        max.Step(9f, full);
        full.Share = 1f;
        max.Step(10f, full);
        bool oneForBoth = max.Phase == HudDropoutPhase.LeadIn && !max.Longer && max.Dropouts == 1;
        bool noChain = Run(max, 10f, 20f, full) && max.Dropouts == 1;
        full.Share = 0.95f;
        max.Step(30.5f, full);
        full.Share = 1f;
        max.Step(31f, full);
        bool notRearmed = max.Phase == HudDropoutPhase.Idle;
        full.Share = 0.85f;
        max.Step(31.5f, full);
        full.Share = 1f;
        max.Step(32f, full);
        bool maxLonger = max.Phase == HudDropoutPhase.LeadIn && max.Longer && max.Dropouts == 2;

        check(firstNormal && heldAbove && secondLonger && oneForBoth && noChain && notRearmed && maxLonger,
            "DRP-2a: the first onset must start a normal dropout and nothing follow while the share stays above; below "
            + "0.35 and back must start a longer one; onset and max in one step must be one normal dropout; 0.95 and back "
            + "to 1 must start nothing, 0.85 and back to 1 a longer one.");
    }

    // Wobbles across the onset (0.38-0.42) and the max (0.95-1.0) every frame for 20 s start nothing; an event during a
    // running dropout is dropped and its arm used up.
    private static void WobblesAndEventsDuringARunNeverChain(Action<bool, string> check)
    {
        var model = new HudDropoutModel(3u);
        HudDropoutInput live = Live();
        float start = Begin(model, 10f, live);
        Run(model, start, 15f, live);
        bool onsetWobble = Wobble(model, start + 15f, 0.38f, 0.42f) && model.Dropouts == 1;
        live.Share = 1f;
        model.Step(start + 40f, live);
        Run(model, start + 40f, 15f, live);
        bool maxWobble = Wobble(model, start + 55f, 0.95f, 1f) && model.Dropouts == 2;

        var during = new HudDropoutModel(4u);
        HudDropoutInput wavy = Live();
        float from = Begin(during, 10f, wavy);
        wavy.Share = 0.2f;
        during.Step(from + 0.3f, wavy);
        wavy.Share = 0.45f;
        during.Step(from + 0.4f, wavy);
        wavy.Share = 1f;
        during.Step(from + 2f, wavy);
        bool dropped = Run(during, from + 2f, 20f, wavy) && during.Dropouts == 1;

        check(onsetWobble && maxWobble && dropped,
            "DRP-2b: a share wobbling 0.38-0.42 or 0.95-1.0 every frame for 20 s must start nothing, and an onset or max "
            + "event during a running dropout must be dropped with its arm used up.");
    }

    // The round not live ends a running dropout; the landing after it (share 0, then the onset) gives a normal dropout.
    // Reset (revive, ship leave, session) ends a running one and makes the next normal once the share rises through the
    // onset again.
    private static void RoundNotLiveAndReviveStartFresh(Action<bool, string> check)
    {
        var model = new HudDropoutModel(5u);
        HudDropoutInput live = Live();
        float start = Begin(model, 10f, live);
        model.Step(start + 0.5f, live);
        HudDropoutInput orbit = live;
        orbit.RoundLive = false;
        model.Step(start + 0.6f, orbit);
        bool ended = model.Phase == HudDropoutPhase.Idle && model.StockFactor == 1f;
        float landing = Begin(model, start + 1f, live);
        bool fresh = model.Phase == HudDropoutPhase.LeadIn && !model.Longer;

        Run(model, landing, 15f, live);
        model.Reset(77u);
        Begin(model, landing + 17f, live);
        bool revived = model.Phase == HudDropoutPhase.LeadIn && !model.Longer && model.Dropouts == 1;
        model.Step(landing + 17.5f, live);
        model.Reset(78u);
        bool resetEnds = model.Phase == HudDropoutPhase.Idle && model.StockFactor == 1f;

        check(ended && fresh && revived && resetEnds,
            "DRP-2c: the round not live must end a running dropout and the next landing (share 0, then the onset) give a "
            + "normal dropout; after Reset a share that falls below 0.35 and rises past 0.4 must give a normal dropout, and "
            + "Reset must end a running one.");
    }

    // A reset with the share held above the onset (a revive or the ship leaving mid-insanity), and a new model meeting a
    // high share, start nothing for 20 s at 0.6 or at 1; once the share falls below 0.35 and rises past 0.4 the dropout
    // is a normal one, though one ran before the reset.
    private static void AResetWithTheShareHighWaitsForARise(Action<bool, string> check)
    {
        bool waits = true;
        foreach (float high in new[] { 0.6f, 1f })
        {
            var model = new HudDropoutModel(9u);
            HudDropoutInput live = Live();
            float start = Begin(model, 10f, live);
            Run(model, start, 15f, live);
            model.Reset(90u);
            live.Share = high;
            bool idle = Run(model, start + 15f, 20f, live) && model.Phase == HudDropoutPhase.Idle && model.Dropouts == 0;
            live.Share = 0.3f;
            model.Step(start + 35.5f, live);
            live.Share = 0.45f;
            model.Step(start + 36f, live);
            bool normal = model.Phase == HudDropoutPhase.LeadIn && !model.Longer && model.Dropouts == 1;

            var fresh = new HudDropoutModel(10u);
            HudDropoutInput meets = Live();
            meets.Share = high;
            bool freshIdle = Run(fresh, 0f, 20f, meets) && fresh.Phase == HudDropoutPhase.Idle && fresh.Dropouts == 0;
            waits &= idle && normal && freshIdle;
        }

        check(waits,
            "DRP-2e: after Reset with the share held at 0.6 or 1 for 20 s, and on a new model meeting that share, no dropout "
            + "may start; a fall below 0.35 and a rise past 0.4 after the reset must then start a normal dropout.");
    }

    // The ship leaving is not a live round (vanilla keeps the day clock until the round's end, after the takeoff): it ends
    // a running dropout at once, nothing starts through the whole takeoff whatever the share does, and the next landing
    // (share 0, then the onset) gives a normal dropout.
    private static void TheShipLeavingIsNotALiveRound(Action<bool, string> check)
    {
        bool rule = HudDropoutModel.RoundLive(false, false, true) && !HudDropoutModel.RoundLive(false, true, true)
            && !HudDropoutModel.RoundLive(true, false, true) && !HudDropoutModel.RoundLive(false, false, false);

        var model = new HudDropoutModel(12u);
        HudDropoutInput live = Live();
        float start = Begin(model, 10f, live);
        model.Step(start + 0.5f, live);
        bool running = model.Phase == HudDropoutPhase.LeadIn;
        HudDropoutInput leaving = live;
        leaving.RoundLive = HudDropoutModel.RoundLive(inShipPhase: false, shipIsLeaving: true, dayStarted: true);
        float t = start + 0.6f;
        model.Step(t, leaving);
        bool ended = model.Phase == HudDropoutPhase.Idle && model.StockFactor == 1f;
        bool takeoff = true;
        foreach (float share in new[] { 0.45f, 0.3f, 0.45f, 1f, 0.6f, 1f })
        {
            leaving.Share = share;
            for (int i = 0; i < 300; i++)
            {
                t += 0.01f;
                model.Step(t, leaving);
                takeoff &= model.Phase == HudDropoutPhase.Idle && model.Dropouts == 1;
            }
        }

        Begin(model, t + 1f, live);
        bool landing = model.Phase == HudDropoutPhase.LeadIn && !model.Longer;
        check(rule && running && ended && takeoff && landing,
            "DRP-2f: RoundLive must be false in the ship phase, while the ship leaves and before the day clock starts; the "
            + "ship leaving must end a running dropout at once, start none through an 18 s takeoff with the share crossing "
            + "0.35, 0.4, 0.9 and 0.99, and the next landing's onset must give a normal dropout.");
    }

    // While the dropout cannot start (another gate term, dead, spectating, toggle off) an event waits with its arm set,
    // and a fall below the re-arm level still re-arms; it starts once nothing stops it.
    private static void EventsWaitWhileTheDropoutCannotStart(Action<bool, string> check)
    {
        bool waits = true;
        foreach (Func<HudDropoutInput, HudDropoutInput> block in new Func<HudDropoutInput, HudDropoutInput>[]
                 {
                     i => { i.OtherTermHides = true; return i; },
                     i => { i.Alive = false; return i; },
                     i => { i.Controlled = false; return i; },
                     i => { i.Enabled = false; return i; },
                     i => { i.HasLocal = false; return i; },
                 })
        {
            var model = new HudDropoutModel(6u);
            HudDropoutInput live = Live();
            HudDropoutInput blocked = block(live);
            blocked.Share = 0f;
            model.Step(9f, blocked);
            blocked.Share = 0.45f;
            bool idle = Run(model, 9f, 3f, blocked) && model.Phase == HudDropoutPhase.Idle && model.Dropouts == 0;
            model.Step(12.5f, live);
            bool started = model.Phase == HudDropoutPhase.LeadIn && !model.Longer;

            Run(model, 12.5f, 15f, live);
            blocked.Share = 0.3f;
            model.Step(28f, blocked);
            blocked.Share = 0.45f;
            model.Step(28.5f, blocked);
            bool stillIdle = model.Phase == HudDropoutPhase.Idle;
            model.Step(29f, live);
            bool rearmedWhileBlocked = model.Phase == HudDropoutPhase.LeadIn && model.Longer;
            waits &= idle && started && stillIdle && rearmedWhileBlocked;
        }

        check(waits,
            "DRP-2d: with another gate term hiding the HUD, the player dead, spectating, the toggle off or no local "
            + "player an onset must wait (no dropout, arm kept) and start the moment nothing stops it, and a fall below "
            + "0.35 while blocked must still re-arm.");
    }

    // Toggle off over a 0->1->0.3->1 ramp: the model never leaves Idle and its factor stays exactly 1; HUD opacity at
    // that factor through a hit dip run is exactly the setting times the dip at every step.
    private static void ToggleOffNeverLeavesIdleAndKeepsOpacityOnTheSetting(Action<bool, string> check)
    {
        var model = new HudDropoutModel(7u);
        HudDropoutInput off = Live();
        off.Enabled = false;
        bool idle = true;
        float t = 0f;
        foreach ((float from, float to) in new[] { (0f, 1f), (1f, 0.3f), (0.3f, 1f) })
        {
            for (int i = 0; i <= 600; i++, t += 1f / 60f)
            {
                off.Share = from + (to - from) * i / 600f;
                model.Step(t, off);
                idle &= model.Phase == HudDropoutPhase.Idle && model.StockFactor == 1f && !model.LeadInFrame;
            }
        }

        HudOpacity.Carriers = null;
        HudOpacity.SetDip(HudOpacity.Max, null);
        HudOpacity.Set(0.7f, null);
        bool exact = true;
        for (int i = 0; i <= 40; i++)
        {
            float dip = HudOpacity.DipMin + (HudOpacity.Max - HudOpacity.DipMin) * Math.Abs(20 - i) / 20f;
            HudOpacity.SetDip(dip, null);
            HudOpacity.SetDropout(model.StockFactor, null);
            exact &= HudOpacity.Multiplier == 0.7f * (dip > HudOpacity.Max ? HudOpacity.Max : dip);
        }

        HudOpacity.SetDip(HudOpacity.Max, null);
        exact &= HudOpacity.Multiplier == 0.7f;
        HudOpacity.Set(HudOpacity.Max, null);
        check(idle && exact,
            "DRP-3: with the toggle off over a 0->1->0.3->1 ramp the model must never leave Idle and keep StockFactor "
            + "exactly 1, and HudOpacity.Multiplier at that factor must equal the setting x the hit dip exactly at every "
            + "step of a dip run.");
    }

    // The gate's tail names the key first, then the dropout, then the landing/takeoff window; the dropout's term
    // switches at once both ways in the overlay channel and hides the planet card layer.
    private static void GateNamesTheDropoutBetweenTheKeyAndTheWindowAndSnaps(Action<bool, string> check)
    {
        bool order = HudManualHide.GateReason(false, false, true) == GameplayUiHideReason.InsanityDropout
            && HudManualHide.GateReason(false, true, true) == GameplayUiHideReason.InsanityDropout
            && HudManualHide.GateReason(true, true, true) == GameplayUiHideReason.ManualHide
            && HudManualHide.GateReason(false, true, false) == GameplayUiHideReason.ShipTransit
            && HudManualHide.GateReason(false, false, false) == GameplayUiHideReason.None;

        var overlay = new GameplayUiOverlayChannel();
        overlay.Seed(true, GameplayUiHideReason.None);
        var heard = new List<(bool, float)>();
        overlay.Changed += (visible, seconds) => heard.Add((visible, seconds));
        overlay.Publish(false, GameplayUiHideReason.InsanityDropout, 1.5f, false);
        overlay.Publish(true, GameplayUiHideReason.InsanityDropout, 1.5f, false);
        bool snaps = heard.Count == 2 && heard[0] == (false, 0f) && heard[1] == (true, 0f);

        var card = new GameplayUiCardChannel();
        card.Seed(true, GameplayUiHideReason.None);
        var cardHeard = new List<bool>();
        card.Channel.Changed += (visible, seconds) => cardHeard.Add(visible);
        card.Publish(false, GameplayUiHideReason.InsanityDropout, 1.5f, false);
        bool cardHides = cardHeard.Count == 1 && !cardHeard[0];

        check(order && snaps && cardHides,
            "DRP-GATE: the gate's tail must name ManualHide over InsanityDropout over ShipTransit; InsanityDropout must hide "
            + "and show the overlay channel in 0 s at a 1.5 s transition, and hide the planet card layer.");
    }

    // One row per exit, mid lead-in (on the stock route at a cut or dip) and mid gone: after it the model is Idle with no
    // frame lead-in and a factor of exactly 1, the gate term is off, the dropout's hold and silence are gone and HUD
    // opacity is exactly the setting.
    private static void EveryExitPutsEverythingBack(Action<bool, string> check)
    {
        var exits = new[]
        {
            new ExitCase("DEATH", false, HudTheme.Vanilla, (r, l) => { l.Alive = false; r.Step(l); }),
            new ExitCase("SPECTATE", false, HudTheme.Vanilla, (r, l) => { l.Controlled = false; r.Step(l); }),
            new ExitCase("REVIVE", false, HudTheme.Vanilla, (r, l) => r.Effects.Reset(31u, r.Hud, publish: true)),
            new ExitCase("ROUND-END", false, HudTheme.Vanilla, (r, l) => { l.RoundLive = false; r.Step(l); }),
            new ExitCase("DISCONNECT", false, HudTheme.Vanilla, (r, l) => r.Effects.Reset(32u, r.Hud, publish: false)),
            new ExitCase("VANILLA-TO-HAIRLINE", false, HudTheme.Vanilla, (r, l) => { l.Theme = HudTheme.Hairline; r.Step(l); }),
            new ExitCase("HAIRLINE-TO-VANILLA", false, HudTheme.Hairline, (r, l) => { l.Theme = HudTheme.Vanilla; r.Step(l); }),
            new ExitCase("VANILLA-TO-IMMERSIVE", false, HudTheme.Vanilla,
                (r, l) => { l.Theme = HudTheme.Immersive; l.FrameRoute = true; r.Step(l); }),
            new ExitCase("IMMERSIVE-TO-VANILLA", true, HudTheme.Immersive,
                (r, l) => { l.Theme = HudTheme.Vanilla; l.FrameRoute = false; r.Step(l); }),
            new ExitCase("HAIRLINE-TO-IMMERSIVE", false, HudTheme.Hairline,
                (r, l) => { l.Theme = HudTheme.Immersive; l.FrameRoute = true; r.Step(l); }),
            new ExitCase("IMMERSIVE-TO-HAIRLINE", true, HudTheme.Immersive,
                (r, l) => { l.Theme = HudTheme.Hairline; l.FrameRoute = false; r.Step(l); }),
            new ExitCase("ROUTE-FLIP", true, HudTheme.Immersive, (r, l) => { l.FrameRoute = false; r.Step(l); }),
            new ExitCase("OTHER-TERM", false, HudTheme.Vanilla, (r, l) => { l.OtherTermHides = true; r.Step(l); }),
            new ExitCase("TOGGLE-OFF", false, HudTheme.Vanilla, (r, l) => { l.Enabled = false; r.Step(l); }),
            new ExitCase("TOGGLE-OFF-FRAME", true, HudTheme.Immersive, (r, l) => { l.Enabled = false; r.Step(l); },
                flickerRuns: true),
            new ExitCase("SPECTATE-FRAME", true, HudTheme.Immersive, (r, l) => { l.Controlled = false; r.Step(l); },
                flickerRuns: true),
        };

        foreach (ExitCase exit in exits)
        {
            bool ok = true;
            foreach (bool gone in new[] { false, true })
            {
                var rig = new Rig();
                HudDropoutInput live = Live(exit.Frame, exit.Theme);
                rig.Begin(live);
                bool reached = gone ? rig.ToGone(live) : rig.ToLeadIn(live);
                exit.Run(rig, live);
                ok &= reached && rig.NoDropout;
                // The frame's flicker keeps stepping after these exits: the lead-in's burst must not outlive them.
                if (exit.FlickerRuns && !gone)
                    ok &= rig.FlickerRetired();
                rig.Dispose();
            }

            check(ok,
                $"DRP-4-{exit.Name}: the exit mid lead-in ({(exit.Frame ? "frame route, mid-dip" : "stock route at a fault")}) "
                + "and mid gone must leave the model Idle with no frame lead-in and StockFactor exactly 1, the gate term off, "
                + "the dropout's hold released, its sounds playing and HudOpacity.Multiplier exactly the setting"
                + (exit.FlickerRuns
                    ? "; on the exit step the flicker's every multiplier is 1 again, nothing dips until its next insanity "
                      + "burst, and that burst starts no sooner than the shortest normal gap."
                    : "."));
        }
    }

    // A death in the gone phase ends the dropout in that step while a death screen stand-in claims the stock groups in
    // the same frame, once before the dropout's release and once after it: the stand-in keeps every group at 0 under its
    // own claim and its release hands back the value the HUD had before the dropout (the setting).
    private static void DeathInTheGonePhaseEndsItBesideADeathScreenClaim(Action<bool, string> check)
    {
        foreach (bool claimFirst in new[] { true, false })
        {
            var rig = new Rig();
            HudDropoutInput live = Live();
            rig.Begin(live);
            bool gone = rig.ToGone(live) && rig.Gate && rig.Effects.Hold.On && rig.Fixture.AllHeld(Dropout)
                && rig.Fixture.AllAt(0f) && HudDropoutCues.Silent && HudOpacity.Multiplier == Setting;
            if (claimFirst)
                Claim(rig.Fixture, DeathScreen);
            HudDropoutInput dead = live;
            dead.Alive = false;
            rig.Step(dead);
            if (!claimFirst)
                Claim(rig.Fixture, DeathScreen);

            bool ended = rig.NoDropout;
            bool kept = rig.Fixture.AllHeld(DeathScreen) && rig.Fixture.AllAt(0f);
            Release(rig.Fixture, DeathScreen);
            bool handedBack = AllNear(rig.Fixture, Setting);
            rig.Dispose();
            check(gone && ended && kept && handedBack,
                $"DRP-DEATH-{(claimFirst ? "CLAIM-FIRST" : "CLAIM-AFTER")}: a death in the gone phase must end the dropout "
                + "in that step (gate term off, its hold released, HudOpacity.Multiplier exactly the setting, no frame "
                + "lead-in, sounds playing) while a second holder claiming the stock groups in that frame "
                + $"{(claimFirst ? "before" : "after")} the release keeps them at 0, and that holder's release must hand "
                + "back the setting.");
        }
    }

    // HUD opacity at its lowest setting (Min, 0.2) through a stock lead-in cut (m = 0.2 x DropoutMin, 0.004), the gone
    // hold and its release: m exactly, and every stock target and group alpha and what the hold saved for them, within
    // the slack HUD opacity's own rescale allows (HudOpacity.Carries), carry the m of that moment over their values
    // without HUD opacity, and end on the values without a dropout.
    private static void TheLowestSettingComesBackExactly(Action<bool, string> check)
    {
        var rig = new Rig(HudOpacity.Min);
        HudDropoutInput live = Live();
        rig.Begin(live);
        bool cut = false;
        for (int i = 0; i < 400 && rig.Effects.Model.Phase == HudDropoutPhase.LeadIn && !cut; i++)
        {
            rig.Step(live);
            cut = rig.Effects.Model.StockFactor == HudOpacity.DropoutMin;
        }

        cut &= HudOpacity.Multiplier == HudOpacity.Min * HudOpacity.DropoutMin && rig.StockCarries();
        bool gone = rig.ToGone(live) && HudOpacity.Multiplier == HudOpacity.Min && rig.Fixture.AllAt(0f)
            && rig.SavedCarries();
        for (int i = 0; i < 1200 && rig.Effects.Model.Phase != HudDropoutPhase.Idle; i++)
            rig.Step(live);
        bool back = rig.NoDropout && rig.StockCarries();
        rig.Dispose();
        check(cut && gone && back,
            "DRP-RESTORE-MIN: at the lowest setting (0.2) a stock lead-in cut must put m at exactly 0.2 x 0.02 with every "
            + "stock target and group alpha carrying it; in the gone phase m must be exactly 0.2 and the hold's saved alpha "
            + "and hand-back value carry 0.2; after the release every target and group alpha must carry 0.2 again "
            + "(HudOpacity.Carries, its rescale slack) and m be exactly 0.2.");
    }

    // A HUD replaced under the gone phase ends the dropout and lets go of the old HUD's sources and cues; the next gone
    // phase silences the new HUD's.
    private static void ReplacedHudEndsTheDropoutAndLetsGoOfItsSounds(Action<bool, string> check)
    {
        var rig = new Rig();
        HudDropoutInput live = Live(frame: true, theme: HudTheme.Immersive);
        rig.Begin(live);
        bool gone = rig.ToGone(live) && !HudDropoutCues.Plays(rig.Ui, rig.Scan);
        AudioSource oldUi = rig.Ui;
        var newer = new HudHideHoldRows.Fixture();
        rig.Hud = newer.Hud;
        rig.Step(live);
        bool ended = rig.Effects.Model.Phase == HudDropoutPhase.Idle && !rig.Gate && rig.Fixture.NoneHeld(Dropout)
            && !HudDropoutCues.Silent && HudDropoutCues.Plays(oldUi, rig.Scan);
        rig.Ui = new AudioSource();
        live.Share = 0.3f;
        rig.Step(live);
        live.Share = 0.45f;
        rig.Begin(live);
        bool again = rig.ToGone(live) && rig.Silences == 2 && newer.AllHeld(Dropout)
            && !HudDropoutCues.Plays(rig.Ui, rig.Scan) && HudDropoutCues.Plays(oldUi, rig.Scan);
        rig.Dispose();
        check(gone && ended && again,
            "DRP-HUD: a HUD replaced in the gone phase must end the dropout (gate term off, old HUD's groups released) and "
            + "let go of the old HUD's sources, and the next gone phase must silence the new HUD's UI source only.");
    }

    // The dropout's hold, the key's hold and a station stand-in on the same stock groups, quota banner and roots, released
    // in each of the six orders: each release drops only its own claims, every group stays at 0 while any holder holds,
    // and the last release hands back the original values and removes the groups the holds added.
    private static void DropoutKeyAndStationHoldersStackInAnyReleaseOrder(Action<bool, string> check)
    {
        foreach (string[] order in new[]
                 {
                     new[] { Dropout, Manual, Station },
                     new[] { Dropout, Station, Manual },
                     new[] { Manual, Dropout, Station },
                     new[] { Manual, Station, Dropout },
                     new[] { Station, Dropout, Manual },
                     new[] { Station, Manual, Dropout },
                 })
        {
            var rig = new Rig();
            int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
            var dropout = new HudManualHideHold(Dropout);
            var key = new HudManualHideHold();
            dropout.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, 0f);
            key.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, KeySeconds);
            HudSuppressionFader.Advance(KeySeconds);
            CanvasGroup[] roots = { Group(rig.Scanner), rig.CursorGroup, Group(rig.Special), rig.Quota };
            Claim(rig.Fixture, Station);
            foreach (CanvasGroup group in roots)
                HudSuppressionRegistry.Suppress(group, Station, null, 0f);

            bool stacked = rig.Fixture.AllHeld(Dropout) && rig.Fixture.AllHeld(Manual) && rig.Fixture.AllHeld(Station)
                && HeldAtZero(roots, Dropout) && HeldAtZero(roots, Manual) && HeldAtZero(roots, Station);
            var released = new HashSet<string>();
            foreach (string holder in order)
            {
                if (holder == Dropout)
                    dropout.Release(0f);
                else if (holder == Manual)
                    key.Release(0f);
                else
                    ReleaseStation(rig.Fixture, roots);
                released.Add(holder);
                dropout.Pump();
                key.Pump();
                UnityEngine.Object.EndFrame();
                if (released.Count == 3)
                    break;

                foreach (string other in new[] { Dropout, Manual, Station })
                {
                    bool held = !released.Contains(other);
                    stacked &= rig.Fixture.AllHeld(other) == held && HeldAtZero(roots, other) == held;
                }

                stacked &= rig.Fixture.AllAt(0f) && roots[0] != null && roots[2] != null;
            }

            bool back = AllNear(rig.Fixture, Setting) && NoGroup(rig.Scanner) && NoGroup(rig.Special)
                && rig.CursorGroup.alpha == 1f && rig.Quota.alpha == 1f && !dropout.Pending && !key.Pending
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore;
            rig.Dispose();
            check(stacked && back,
                $"DRP-5-{string.Join(">", order)}: the dropout's, the key's and a station holder's claims on the same stock "
                + "groups, quota banner and roots must stack, each release in this order dropping only its own claims "
                + "with every group at 0 while any holder holds, and the last release hand back the original values and "
                + "remove the groups the holds added.");
        }
    }

    // In either order of taking: the key pressed and released while the dropout's hold is on leaves the dropout's claims
    // on every group, the quota banner and the roots; the dropout ending while the key's hold is on leaves the HUD hidden
    // under the key. Either would fail if the two holds shared a holder.
    private static void TheKeyAndTheDropoutNeverReleaseEachOther(Action<bool, string> check)
    {
        foreach (bool dropoutFirst in new[] { true, false })
        {
            var rig = new Rig();
            var dropout = new HudManualHideHold(Dropout);
            var key = new HudManualHideHold();
            if (dropoutFirst)
                dropout.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, 0f);
            key.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, KeySeconds);
            HudSuppressionFader.Advance(KeySeconds);
            if (!dropoutFirst)
                dropout.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, 0f);
            key.Release(KeySeconds);
            HudSuppressionFader.Advance(KeySeconds);
            key.Pump();
            dropout.Reassert(rig.Quota, 0f);
            UnityEngine.Object.EndFrame();
            CanvasGroup[] roots = { Group(rig.Scanner), rig.CursorGroup, Group(rig.Special), rig.Quota };
            bool keyLeftDropout = dropout.On && !key.On && rig.Fixture.AllHeld(Dropout) && rig.Fixture.NoneHeld(Manual)
                && rig.Fixture.AllAt(0f) && roots[0] != null && roots[2] != null && HeldAtZero(roots, Dropout)
                && !HeldBy(roots, Manual);
            dropout.Release(0f);
            dropout.Pump();
            key.Pump();
            UnityEngine.Object.EndFrame();
            bool backA = AllNear(rig.Fixture, Setting) && NoGroup(rig.Scanner) && NoGroup(rig.Special) && rig.Quota.alpha == 1f;
            rig.Dispose();

            rig = new Rig();
            key = new HudManualHideHold();
            HudDropoutInput live = Live();
            if (!dropoutFirst)
                key.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, 0f);
            rig.Begin(live);
            bool reached = rig.ToGone(live);
            if (dropoutFirst)
                key.TurnOn(rig.Hud, rig.Quota, rig.Roots, rig.GameView, rig.HudRoot, 0f);
            HudDropoutInput keyTerm = live;
            keyTerm.OtherTermHides = true;
            rig.Step(keyTerm);
            key.Reassert(rig.Quota, 0f);
            key.Pump();
            UnityEngine.Object.EndFrame();
            roots = new[] { Group(rig.Scanner), rig.CursorGroup, Group(rig.Special), rig.Quota };
            bool dropoutLeftKey = reached && rig.NoDropout && key.On && rig.Fixture.AllHeld(Manual) && rig.Fixture.AllAt(0f)
                && roots[0] != null && roots[2] != null && HeldAtZero(roots, Manual) && !HeldBy(roots, Dropout);
            key.Release(0f);
            key.Pump();
            rig.Effects.Hold.Pump();
            UnityEngine.Object.EndFrame();
            bool backB = AllNear(rig.Fixture, Setting) && NoGroup(rig.Scanner) && NoGroup(rig.Special) && rig.Quota.alpha == 1f;
            rig.Dispose();

            check(keyLeftDropout && backA && dropoutLeftKey && backB,
                $"DRP-KEY-{(dropoutFirst ? "DROPOUT-FIRST" : "KEY-FIRST")}: the Hide HUD key pressed and released while the "
                + "dropout's hold is on must leave every stock group, the quota banner and the roots held at 0 by "
                + $"{Dropout}, and the dropout ending while the key's hold is on must leave them held at 0 by {Manual}; "
                + "each last release must hand back the original values and remove the added groups.");
        }
    }

    // While not silent every PlayOneShot plays; while silent the dialogue source plays nothing, the UI source skips each
    // listed cue and plays the kept ones, and any other source plays; End lets go of both sources.
    private static void HudCuesSilentOnlyWhileGone(Action<bool, string> check)
    {
        var ui = new AudioSource();
        var dialogue = new AudioSource();
        var other = new AudioSource();
        AudioClip[] singles = Clips(15);
        AudioClip[] tips = Clips(2), warnings = Clips(3), typing = Clips(4);
        AudioClip[] kept = Clips(3); // damageSFX, fallDamageSFX, criticalInjury
        var listed = new List<AudioClip>(singles);
        listed.AddRange(tips);
        listed.AddRange(warnings);
        listed.AddRange(typing);

        bool before = true;
        foreach (AudioClip clip in listed)
            before &= HudDropoutCues.Plays(ui, clip) && HudDropoutCues.Plays(dialogue, clip);

        HudDropoutCues.Begin(ui, dialogue);
        foreach (AudioClip clip in singles)
            HudDropoutCues.Add(clip);
        HudDropoutCues.Add(tips);
        HudDropoutCues.Add(warnings);
        HudDropoutCues.Add(typing);
        bool skipped = HudDropoutCues.Silent, otherPlays = true, keptPlays = true, dialogueQuiet = true;
        foreach (AudioClip clip in listed)
        {
            skipped &= !HudDropoutCues.Plays(ui, clip);
            otherPlays &= HudDropoutCues.Plays(other, clip);
            dialogueQuiet &= !HudDropoutCues.Plays(dialogue, clip);
        }

        foreach (AudioClip clip in kept)
        {
            keptPlays &= HudDropoutCues.Plays(ui, clip) && HudDropoutCues.Plays(other, clip);
            dialogueQuiet &= !HudDropoutCues.Plays(dialogue, clip);
        }

        HudDropoutCues.End();
        bool after = !HudDropoutCues.Silent;
        foreach (AudioClip clip in listed)
            after &= HudDropoutCues.Plays(ui, clip) && HudDropoutCues.Plays(dialogue, clip);

        check(before && skipped && otherPlays && keptPlays && dialogueQuiet && after,
            "DRP-CUES: while not silent every PlayOneShot must reach the original; while silent each listed cue on the UI "
            + "source and anything on the dialogue source must be skipped, the kept cues (damage, fall damage, critical "
            + "injury) on the UI source and every cue on another source must play; after End everything plays.");
    }

    // While silent: on the UI source a matched cue Unity has destroyed is never silenced, so the call goes on to vanilla's
    // own handling of it; on the dialogue source everything is skipped while the source is live, a destroyed cue included,
    // and everything plays once the source is destroyed; a destroyed UI source plays everything.
    private static void DestroyedSourcesAndCuesAreNeverSilenced(Action<bool, string> check)
    {
        var ui = new AudioSource();
        var dialogue = new AudioSource();
        AudioClip kept = new AudioClip(), doomed = new AudioClip();
        AudioClip[] list = Clips(2);
        HudDropoutCues.Begin(ui, dialogue);
        HudDropoutCues.Add(kept);
        HudDropoutCues.Add(doomed);
        HudDropoutCues.Add(list);
        bool silenced = !HudDropoutCues.Plays(ui, doomed) && !HudDropoutCues.Plays(ui, list[0])
            && !HudDropoutCues.Plays(dialogue, kept);
        UnityEngine.Object.DestroyImmediate(doomed);
        UnityEngine.Object.DestroyImmediate(list[0]);
        bool cues = HudDropoutCues.Plays(ui, doomed) && HudDropoutCues.Plays(ui, list[0])
            && !HudDropoutCues.Plays(ui, kept) && !HudDropoutCues.Plays(ui, list[1]);
        bool dialogueLive = !HudDropoutCues.Plays(dialogue, doomed) && !HudDropoutCues.Plays(dialogue, list[0])
            && !HudDropoutCues.Plays(dialogue, kept);
        UnityEngine.Object.DestroyImmediate(dialogue);
        bool dialogueGone = HudDropoutCues.Plays(dialogue, kept) && HudDropoutCues.Plays(dialogue, doomed)
            && !HudDropoutCues.Plays(ui, kept);
        UnityEngine.Object.DestroyImmediate(ui);
        bool uiGone = HudDropoutCues.Plays(ui, kept) && HudDropoutCues.Silent;
        HudDropoutCues.End();
        check(silenced && cues && dialogueLive && dialogueGone && uiGone,
            "DRP-CUES-DESTROYED: while silent, on the UI source a destroyed listed cue (alone or in a list) must play while "
            + "its live listed cues stay skipped; on the dialogue source anything, a destroyed cue included, must be "
            + "skipped while the source is live and play once it is destroyed; a destroyed UI source must play everything.");
    }

    // Ten full dropouts, alternating routes: the model, the flicker model with the lead-in flag, the dropout factor without
    // a HUD and the cue set's fill, checks and release allocate nothing.
    private static void AFullDropoutAllocatesNothing(Action<bool, string> check)
    {
        var model = new HudDropoutModel(8u);
        var flicker = new HudFlickerModel(8u);
        var ui = new AudioSource();
        var dialogue = new AudioSource();
        AudioClip clip = Clips(1)[0];
        AudioClip[] list = Clips(3);
        HudOpacity.Carriers = null;
        HudOpacity.SetDip(HudOpacity.Max, null);
        HudOpacity.Set(Setting, null);
        float now = 0f;
        float sink = 0f;
        Cycle(model, flicker, ui, dialogue, clip, list, ref now, ref sink, false);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
            Cycle(model, flicker, ui, dialogue, clip, list, ref now, ref sink, (i & 1) == 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        bool back = HudOpacity.Multiplier == Setting && model.Dropouts == 11;
        HudOpacity.SetDropout(HudOpacity.Max, null);
        HudOpacity.Set(HudOpacity.Max, null);
        check(allocated == 0 && back && sink > 0f,
            $"DRP-6: ten full dropouts on both routes (model, flicker lead-in, dropout factor without a HUD, cue fill, "
            + $"checks and release) must allocate 0 bytes (allocated {allocated}) and end with HUD opacity on the setting.");
    }

    private static void Cycle(HudDropoutModel model, HudFlickerModel flicker, AudioSource ui, AudioSource dialogue,
        AudioClip clip, AudioClip[] list, ref float now, ref float sink, bool frame)
    {
        HudDropoutInput live = Live(frame, frame ? HudTheme.Immersive : HudTheme.Vanilla);
        live.Share = 0.3f;
        model.Step(now, live);
        live.Share = 0.45f;
        bool wasGone = false;
        for (int i = 0; i < 144 * 12; i++, now += Dt)
        {
            model.Step(now, live);
            flicker.Step(now, live.Share, 1f, 1f, AllSurfaces, model.LeadInFrame);
            HudOpacity.SetDropout(model.StockFactor, null);
            if (model.Gone != wasGone)
            {
                wasGone = model.Gone;
                if (wasGone)
                {
                    HudDropoutCues.Begin(ui, dialogue);
                    HudDropoutCues.Add(clip);
                    HudDropoutCues.Add(list);
                }
                else
                {
                    HudDropoutCues.End();
                }
            }

            sink += HudDropoutCues.Plays(ui, clip) ? 1f : 0f;
            sink += flicker.Multiplier(HudFlickerSurface.Vitals) + HudOpacity.Multiplier;
            if (model.Phase == HudDropoutPhase.Idle && i > 0)
                break;
        }
    }

    // One exit: its name, the route and theme the dropout starts on, what it does to the rig, and whether the frame's
    // flicker keeps stepping after it (the HUD still shows and the player lives).
    private sealed class ExitCase
    {
        internal readonly string Name;
        internal readonly bool Frame;
        internal readonly HudTheme Theme;
        internal readonly Exit Run;
        internal readonly bool FlickerRuns;

        internal ExitCase(string name, bool frame, HudTheme theme, Exit run, bool flickerRuns = false)
        {
            Name = name;
            Frame = frame;
            Theme = theme;
            Run = run;
            FlickerRuns = flickerRuns;
        }
    }

    // A live round, a local player alive and controlled, the toggle on, nothing else hiding the HUD, the share at 0.45.
    private static HudDropoutInput Live(bool frame = false, HudTheme theme = HudTheme.Vanilla) => new HudDropoutInput
    {
        Enabled = true,
        HasLocal = true,
        Alive = true,
        Controlled = true,
        RoundLive = true,
        OtherTermHides = false,
        FrameRoute = frame,
        Theme = theme,
        Share = 0.45f,
    };

    // A step at share 0 just before at, then the onset at at: the dropout's start time.
    private static float Begin(HudDropoutModel model, float at, HudDropoutInput live)
    {
        live.Share = 0f;
        model.Step(at - 0.1f, live);
        live.Share = 0.45f;
        model.Step(at, live);
        return at;
    }

    // Gone from the lead-in's end for GoneSeconds, sampled every 10 ms, then Idle with the factor at 1.
    private static bool HoldsGone(HudDropoutModel model, float start, HudDropoutInput live)
    {
        float goneAt = start + HudDropoutModel.LeadInSeconds;
        float end = goneAt + model.GoneSeconds;
        bool held = true;
        for (float t = goneAt + 0.001f; t < end - 0.01f; t += 0.01f)
        {
            model.Step(t, live);
            held &= model.Gone && model.StockFactor == 1f;
        }

        model.Step(end + 0.001f, live);
        return held && model.Phase == HudDropoutPhase.Idle && model.StockFactor == 1f;
    }

    // Steps every 10 ms for seconds after from at the input's share; true when no dropout started in that time.
    private static bool Run(HudDropoutModel model, float from, float seconds, HudDropoutInput input)
    {
        int dropouts = model.Dropouts;
        for (float t = 0.01f; t <= seconds; t += 0.01f)
            model.Step(from + t, input);
        return model.Dropouts == dropouts;
    }

    // The share swapping between low and high every frame for 20 s; true when no dropout started.
    private static bool Wobble(HudDropoutModel model, float from, float low, float high)
    {
        int dropouts = model.Dropouts;
        HudDropoutInput live = Live();
        for (int i = 0; i < 20 * 144; i++)
        {
            live.Share = (i & 1) == 0 ? low : high;
            model.Step(from + i * Dt, live);
        }

        return model.Dropouts == dropouts;
    }

    private static float Lowest(HudFlickerModel flicker)
    {
        float lowest = 1f;
        for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
            lowest = Math.Min(lowest, flicker.Multiplier((HudFlickerSurface)s));
        return lowest;
    }

    // Every surface's multiplier is exactly level.
    private static bool Every(HudFlickerModel flicker, float level)
    {
        for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
        {
            if (flicker.Multiplier((HudFlickerSurface)s) != level)
                return false;
        }

        return true;
    }

    // The first surface below 1 and its multiplier; 0 and 1 when none is.
    private static int Dipped(HudFlickerModel flicker, out float level)
    {
        for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
        {
            level = flicker.Multiplier((HudFlickerSurface)s);
            if (level < 1f)
                return s;
        }

        level = 1f;
        return 0;
    }

    // Every surface but surface at exactly 1.
    private static bool OnlyDipped(HudFlickerModel flicker, int surface)
    {
        for (int s = 1; s < HudFlickerModel.SurfaceCount; s++)
        {
            if (s != surface && flicker.Multiplier((HudFlickerSurface)s) != 1f)
                return false;
        }

        return true;
    }

    // The shortest start-to-start gap of normal insanity bursts at share: the smallest jitter draw times the mean gap.
    private static float ShortestGap(float share) =>
        HudFlickerModel.GapJitterMin * (HudFlickerModel.GapSlowSeconds
            + (HudFlickerModel.GapFastSeconds - HudFlickerModel.GapSlowSeconds) * HudFlickerModel.Rise(share));

    private static AudioClip[] Clips(int count)
    {
        var clips = new AudioClip[count];
        for (int i = 0; i < count; i++)
            clips[i] = new AudioClip();
        return clips;
    }

    private static void Claim(HudHideHoldRows.Fixture fixture, string holder)
    {
        foreach (HUDElement element in fixture.Elements)
            HudSuppressionRegistry.Suppress(element.canvasGroup, holder, element, 0f);
    }

    private static void Release(HudHideHoldRows.Fixture fixture, string holder)
    {
        foreach (HUDElement element in fixture.Elements)
            HudSuppressionRegistry.Release(element.canvasGroup, holder, 0f);
    }

    private static void ReleaseStation(HudHideHoldRows.Fixture fixture, CanvasGroup[] roots)
    {
        Release(fixture, Station);
        foreach (CanvasGroup group in roots)
            HudSuppressionRegistry.Release(group, Station, 0f);
    }

    // Every stock group and element target within Slack of alpha (a value carried through several rescales).
    private static bool AllNear(HudHideHoldRows.Fixture fixture, float alpha)
    {
        foreach (HUDElement element in fixture.Elements)
        {
            if (HudSuppressionRegistry.IsSuppressed(element.canvasGroup)
                || Math.Abs(element.canvasGroup.alpha - alpha) > Slack || Math.Abs(element.targetAlpha - alpha) > Slack)
                return false;
        }

        return true;
    }

    private static bool HeldAtZero(CanvasGroup[] groups, string holder)
    {
        foreach (CanvasGroup group in groups)
        {
            if ((object)group == null || !HudSuppressionRegistry.IsHeldBy(group, holder) || group.alpha != 0f)
                return false;
        }

        return true;
    }

    private static bool HeldBy(CanvasGroup[] groups, string holder)
    {
        foreach (CanvasGroup group in groups)
        {
            if ((object)group != null && HudSuppressionRegistry.IsHeldBy(group, holder))
                return true;
        }

        return false;
    }

    private static CanvasGroup Group(Transform node) => node.GetComponent<CanvasGroup>();

    private static bool NoGroup(Transform node) => (object)node.GetComponent<CanvasGroup>() == null;

    // The stock HUD as the dropout meets it (the seven stock groups, the quota banner and the canvas roots the Hide HUD
    // key claims: ObjectScanner, PlayerCursor with a group of its own, IngamePlayerHUD > SpecialHUDGraphics, the game
    // view under Panel), HUD opacity on the setting over the stock groups, HudDropoutEffects over it as the game side, and
    // the frame's flicker model stepped after it as HudFlicker steps in the same tick.
    private sealed class Rig : IHudDropoutHud
    {
        internal readonly HudHideHoldRows.Fixture Fixture = new HudHideHoldRows.Fixture();
        internal readonly Transform GameView;
        internal readonly Transform Scanner;
        internal readonly Transform Cursor;
        internal readonly Transform HudRoot;
        internal readonly Transform Special;
        internal readonly CanvasGroup CursorGroup;
        internal readonly CanvasGroup Quota = new GameObject("QuotaBanner").AddComponent<CanvasGroup>();
        internal readonly AudioSource Dialogue = new AudioSource();
        internal readonly AudioClip Scan = new AudioClip();
        internal readonly HudDropoutEffects Effects;
        internal readonly HudFlickerModel Flicker = new HudFlickerModel(FlickerSeed);
        internal AudioSource Ui = new AudioSource();
        internal HUDManager Hud;
        internal float Now = 100f;
        internal bool Gate;
        internal int Silences;
        private const uint FlickerSeed = 13u;
        private readonly float _setting;
        // Each stock element's target and group alpha before HUD opacity, in Fixture.Elements' order.
        private readonly float[] _rawTarget;
        private readonly float[] _rawAlpha;
        private HudDropoutInput _last;

        internal Rig(float setting = Setting)
        {
            Transform root = new GameObject("Canvas").transform;
            GameView = Child(Child(Child(root, "Panel"), "GameObject"), "PlayerScreen");
            Scanner = Child(root, "ObjectScanner");
            Child(Scanner, "ScanObject");
            Cursor = Child(root, "PlayerCursor");
            CursorGroup = Cursor.gameObject.AddComponent<CanvasGroup>();
            HudRoot = Child(root, "IngamePlayerHUD");
            HudRoot.gameObject.AddComponent<CanvasGroup>();
            Special = Child(HudRoot, "SpecialHUDGraphics");
            Hud = Fixture.Hud;
            Effects = new HudDropoutEffects(new HudDropoutModel(11u), this);
            HUDElement[] elements = Fixture.Elements;
            _rawTarget = new float[elements.Length];
            _rawAlpha = new float[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                _rawTarget[i] = elements[i].targetAlpha;
                _rawAlpha[i] = elements[i].canvasGroup.alpha;
            }

            _setting = setting;
            HudOpacity.Carriers = null;
            HudOpacity.SetDip(HudOpacity.Max, null);
            HudOpacity.SetDropout(HudOpacity.Max, null);
            HudOpacity.Set(setting, Fixture.Hud);
        }

        internal Transform[] Roots => new[] { Scanner, Cursor, Special };

        // No dropout left: the model Idle with no frame lead-in and a factor of 1, the gate term off, the hold and the
        // silence gone and HUD opacity exactly the setting.
        internal bool NoDropout =>
            Effects.Model.Phase == HudDropoutPhase.Idle && !Effects.Model.LeadInFrame && Effects.Model.StockFactor == 1f
            && Effects.Idle && !Gate && !Effects.Hold.On && Fixture.NoneHeld(Dropout)
            && !HudSuppressionRegistry.IsHeldBy(Quota, Dropout) && !HudSuppressionRegistry.IsHeldBy(CursorGroup, Dropout)
            && !HudDropoutCues.Silent && HudOpacity.Multiplier == _setting;

        // Every stock element's live target and group alpha carry today's m over their values before HUD opacity, within
        // the slack HUD opacity's rescale allows.
        internal bool StockCarries()
        {
            HUDElement[] elements = Fixture.Elements;
            for (int i = 0; i < elements.Length; i++)
            {
                if (!HudOpacity.Carries(elements[i], elements[i].targetAlpha, _rawTarget[i], rescaled: true)
                    || !HudOpacity.Carries(elements[i], elements[i].canvasGroup.alpha, _rawAlpha[i], rescaled: true))
                    return false;
            }

            return true;
        }

        // What a hold saved for every stock group (its alpha and the target its release hands back) carries today's m
        // over the values before HUD opacity, within the same slack.
        internal bool SavedCarries()
        {
            HUDElement[] elements = Fixture.Elements;
            for (int i = 0; i < elements.Length; i++)
            {
                CanvasGroup group = elements[i].canvasGroup;
                if (!HudSuppressionRegistry.TryGetSnapshotAlpha(group, out float alpha)
                    || !HudSuppressionRegistry.TryGetHandBackAlpha(group, out float handBack)
                    || !HudOpacity.Carries(elements[i], alpha, _rawAlpha[i], rescaled: true)
                    || !HudOpacity.Carries(elements[i], handBack, _rawTarget[i], rescaled: true))
                    return false;
            }

            return true;
        }

        public void TurnHoldOn(HudManualHideHold hold) => hold.TurnOn(Hud, Quota, Roots, GameView, HudRoot, 0f);

        public void ReassertHold(HudManualHideHold hold) => hold.Reassert(Quota, 0f);

        public void SetGate(bool active, bool publish) => Gate = active;

        public void Silence()
        {
            Silences++;
            HudDropoutCues.Begin(Ui, Dialogue);
            HudDropoutCues.Add(Scan);
        }

        // One tick: the dropout, then the frame's flicker as HudFlicker.Step takes it (the light at 1, the model's
        // lead-in flag, no surface showing so no flutter starts); it clears while the frame does not draw, the player
        // is gone or dead, or the HUD is hidden.
        internal void Step(HudDropoutInput input)
        {
            _last = input;
            Effects.Step(Now, input, Hud);
            if (input.FrameRoute && input.HasLocal && input.Alive && !Gate && !input.OtherTermHides)
                Flicker.Step(Now, input.Share, 1f, 1f, 0, Effects.Model.LeadInFrame);
            else
                Flicker.Reset(FlickerSeed);
            Now += Dt;
        }

        // Right after an exit that leaves the frame's flicker stepping: every multiplier was written back to 1 on the
        // exit step, and stepping on with the exit's input nothing dips until the next insanity burst, which starts no
        // sooner than the shortest normal gap at the share.
        internal bool FlickerRetired()
        {
            float exit = Now - Dt;
            bool quiet = Flicker.Changed != 0 && Lowest(Flicker) == 1f;
            int bursts = Flicker.Bursts;
            float next = float.NaN;
            for (int i = 0; i < 144 * 15; i++)
            {
                Step(_last);
                if (Flicker.Bursts != bursts)
                {
                    next = Now - Dt;
                    break;
                }

                quiet &= Lowest(Flicker) == 1f;
            }

            return quiet && next - exit >= ShortestGap(_last.Share) - 0.001f;
        }

        // A step at share 0, then the onset.
        internal void Begin(HudDropoutInput live)
        {
            live.Share = 0f;
            Step(live);
            live.Share = 0.45f;
            Step(live);
        }

        // Into the lead-in: on the stock route to its first cut or dip (the factor below 1, applied to HUD opacity),
        // on the frame route a few frames in, at a frame where the flicker's lead-in burst dips a surface.
        internal bool ToLeadIn(HudDropoutInput live)
        {
            for (int i = 0; i < 100; i++)
            {
                if (Effects.Model.Phase != HudDropoutPhase.LeadIn)
                    return false;
                bool there = live.FrameRoute
                    ? i >= 10 && Lowest(Flicker) < 1f
                    : Effects.Model.StockFactor < HudDropoutModel.OnLevelMin;
                if (there)
                    return live.FrameRoute ? Effects.Model.LeadInFrame : HudOpacity.Multiplier < _setting;
                Step(live);
            }

            return false;
        }

        internal bool ToGone(HudDropoutInput live)
        {
            for (int i = 0; i < 400 && !Effects.Model.Gone; i++)
                Step(live);
            return Effects.Model.Gone && Gate && Effects.Hold.On && HudDropoutCues.Silent;
        }

        internal void Dispose()
        {
            Effects.Teardown(Hud);
            HudSuppressionRegistry.ReleaseAll(Station, 0f);
            HudSuppressionRegistry.ReleaseAll(DeathScreen, 0f);
            HudSuppressionRegistry.ReleaseAll(Manual, 0f);
            HudOpacity.SetDropout(HudOpacity.Max, null);
            HudOpacity.Set(HudOpacity.Max, Fixture.Hud);
            UnityEngine.Object.EndFrame();
        }

        private static Transform Child(Transform parent, string name)
        {
            Transform node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }
    }
}

namespace UnityEngine
{
    // The audio types HudDropoutCues compares by reference.
    public sealed class AudioSource : Object
    {
    }

    public sealed class AudioClip : Object
    {
    }
}
