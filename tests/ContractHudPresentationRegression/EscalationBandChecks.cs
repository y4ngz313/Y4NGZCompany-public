using System;
using System.Collections.Generic;
using Y4NGZCompany.Escalations._Shared;

// #1343 S2/S7. The escalation toast's timeline, card-side geometry, decode, copy and rising-edge
// rule, driven through the production policy (EscalationAnnouncementPolicy.cs). The Unity presenter
// is not exercised here.
internal static class EscalationBandChecks
{
    private const float Epsilon = 1e-4f;
    private static bool Near(double a, double b, double tolerance = 1e-4) => Math.Abs(a - b) <= tolerance;

    /// <summary>A client's view of the Congregation, fed host snapshots the way
    /// CongregationEscalationState.OnReceiveState is: the previous fields are what the last
    /// message left, and each message raises at most one band.</summary>
    private sealed class CongregationClient
    {
        private CongregationAnnouncementSnapshot _state;
        internal readonly List<EscalationAnnouncementKind> Shown = new List<EscalationAnnouncementKind>();

        internal void Receive(CongregationAnnouncementSnapshot snapshot, double endServerTime, double nowServerTime)
        {
            EscalationAnnouncementKind kind = EscalationAnnouncementEdges.SelectCongregation(
                _state, snapshot, EscalationAnnouncementEdges.EventAge(endServerTime, nowServerTime));
            _state = snapshot;
            if (kind != EscalationAnnouncementKind.None)
                Shown.Add(kind);
        }

        internal int Count(EscalationAnnouncementKind kind)
        {
            int count = 0;
            for (int i = 0; i < Shown.Count; i++)
                if (Shown[i] == kind) count++;
            return count;
        }
    }

    /// <summary>MoonEscalationState.OnReceiveState's abort check, one message at a time.</summary>
    private sealed class AbortClient
    {
        private bool _aborted;
        internal int Shown;

        internal void Receive(bool aborted, double abortServerTime, double nowServerTime)
        {
            bool was = _aborted;
            _aborted = aborted;
            if (EscalationAnnouncementEdges.ShouldAnnounce(EscalationAnnouncementKind.BlacksiteAborted, was, aborted,
                    EscalationAnnouncementEdges.EventAge(abortServerTime, nowServerTime)))
                Shown++;
        }
    }

    private static CongregationAnnouncementSnapshot Snap(bool active = false, bool started = false, bool complete = false, bool ruined = false)
        => new CongregationAnnouncementSnapshot(active, started, complete, ruined);

    /// <summary>Flash frames over a whole band, starting from previousT = -1 at Show and then
    /// stepping through <paramref name="frames"/>, then <paramref name="dt"/> to the end.</summary>
    private static int CountFlashes(float dt, params float[] frames)
    {
        float previous = -1f, t = 0f;
        int flashes = EscalationBandTimeline.FlashFrame(previous, t) ? 1 : 0;
        for (int i = 0; i < frames.Length; i++)
        {
            previous = t; t = frames[i];
            if (EscalationBandTimeline.FlashFrame(previous, t)) flashes++;
        }
        while (t < EscalationBandTimeline.TotalSeconds + dt)
        {
            previous = t; t += dt;
            if (EscalationBandTimeline.FlashFrame(previous, t)) flashes++;
        }
        return flashes;
    }

    private static string Decode(string target, float t, int frame)
    {
        var buffer = new char[target.Length];
        int length = EscalationBandDecode.Write(target, t, frame, buffer);
        return new string(buffer, 0, length);
    }

    internal static void Run(Action<bool, string> check)
    {
        // 1. Phase boundaries.
        var boundaries = new (float T, EscalationBandPhase Phase)[]
        {
            (0f, EscalationBandPhase.SlideIn),
            (0.25f, EscalationBandPhase.Resolve),
            (0.45f, EscalationBandPhase.Pulse),
            (1.45f, EscalationBandPhase.Hold),
            (3f, EscalationBandPhase.Collapse),
            (3.5f, EscalationBandPhase.Sweep),
            (3.95f, EscalationBandPhase.Idle),
        };
        for (int i = 0; i < boundaries.Length; i++)
        {
            check(EscalationBandTimeline.Phase(boundaries[i].T) == boundaries[i].Phase,
                $"the toast enters {boundaries[i].Phase} exactly at {boundaries[i].T}s, so its beats land where the timeline says");
            if (i > 0)
                check(EscalationBandTimeline.Phase(boundaries[i].T - Epsilon) == boundaries[i - 1].Phase,
                    $"just before {boundaries[i].T}s the toast is still in {boundaries[i - 1].Phase}; no phase starts early");
        }
        check(EscalationBandTimeline.Phase(-0.5f) == EscalationBandPhase.SlideIn,
            "a negative t (a Show on the frame it is called) is the slide-in, never a later phase");
        check(EscalationBandTimeline.Phase(60f) == EscalationBandPhase.Idle && EscalationBandTimeline.IsIdle(3.95f)
            && !EscalationBandTimeline.IsIdle(3.95f - Epsilon),
            "the toast is idle from 3.95 s on and not a frame before, so the root deactivates right after the sweep");
        int holdMilliseconds = 0;
        for (int ms = 0; ms < 5000; ms++)
            if (EscalationBandTimeline.Phase(ms / 1000f) == EscalationBandPhase.Hold) holdMilliseconds++;
        check(Math.Abs(holdMilliseconds - 1550) <= 1, "the copy holds still for 1.55 s of reading time, to 3.0 s");

        // 2. Samplers.
        check(Near(EscalationBandTimeline.SlideOffset(0f), 1) && Near(EscalationBandTimeline.SlideOffset(-1f), 1),
            "the toast starts one toast width off to the right");
        check(EscalationBandTimeline.SlideOffset(0.25f) == 0f && EscalationBandTimeline.SlideOffset(2f) == 0f,
            "the toast has landed by 0.25 s and stays put");
        check(Near(EscalationBandTimeline.SlideOffset(0.125f), 0.125, 1e-4),
            "the slide is a cubic ease-out: halfway through the time it has an eighth of its width left");
        float lastSlide = 2f;
        bool slideMonotonic = true;
        for (float t = 0f; t <= 0.25f; t += 0.01f)
        {
            float offset = EscalationBandTimeline.SlideOffset(t);
            slideMonotonic &= offset <= lastSlide;
            lastSlide = offset;
        }
        check(slideMonotonic, "the slide never moves back to the right");
        check(EscalationBandTimeline.DecodeProgress(0f) == 0f && EscalationBandTimeline.DecodeProgress(0.05f) == 0f,
            "nothing resolves before the decode starts at 0.05 s");
        check(Near(EscalationBandTimeline.DecodeProgress(0.25f), 0.5, 1e-4) && EscalationBandTimeline.DecodeProgress(0.45f - Epsilon) < 1f,
            "the decode runs linearly from 0.05 s and is half resolved at 0.25 s");
        check(EscalationBandTimeline.DecodeProgress(0.45f) == 1f && EscalationBandTimeline.DecodeProgress(3f) == 1f,
            "the decode is complete at 0.45 s, so the final copy is up for the pulses and the hold");
        check(EscalationBandTimeline.VignetteAlpha(0f, EscalationAnnouncementTone.Warning) == 0f,
            "the vignette starts clear");
        check(Near(EscalationBandTimeline.VignetteAlpha(0.3f, EscalationAnnouncementTone.Warning), 0.12, 1e-3)
            && Near(EscalationBandTimeline.VignetteAlpha(0.3f, EscalationAnnouncementTone.Lethal), 0.12, 1e-3),
            "the danger vignette peaks at 0.12 alpha at 0.3 s for warning and lethal copy");
        check(EscalationBandTimeline.VignetteAlpha(0.6f, EscalationAnnouncementTone.Warning) == 0f
            && EscalationBandTimeline.VignetteAlpha(2f, EscalationAnnouncementTone.Lethal) == 0f,
            "the vignette is gone from 0.6 s on");
        bool calmClear = true;
        for (float t = 0f; t < 1f; t += 0.01f)
            calmClear &= EscalationBandTimeline.VignetteAlpha(t, EscalationAnnouncementTone.Calm) == 0f;
        check(calmClear, "a calm announcement (the ceremony ruined) never flashes the danger vignette");
        check(Near(EscalationBandTimeline.VignetteInset(1920f, 1080f), 108, 1e-3)
            && Near(EscalationBandTimeline.VignetteInset(1280f, 720f), 72, 1e-3)
            && Near(EscalationBandTimeline.VignetteInset(1080f, 1920f), 108, 1e-3),
            "the vignette fades out within 10% of the screen's shorter side, whatever the orientation");
        check(EscalationBandTimeline.VignetteInset(0f, 1080f) == 0f,
            "a zero-size root gets no vignette frame rather than a negative inset");
        check(EscalationBandTimeline.RuleBrightness(0.45f) == 1f && EscalationBandTimeline.RuleBrightness(0.95f) == 1f
            && EscalationBandTimeline.RuleBrightness(1.45f) == 1f && EscalationBandTimeline.RuleBrightness(2f) == 1f,
            "the rules sit at their own colour between and after the two pulses");
        check(Near(EscalationBandTimeline.RuleBrightness(0.7f), 1.3, 1e-3) && Near(EscalationBandTimeline.RuleBrightness(1.2f), 1.3, 1e-3),
            "each of the two pulses (0.45-0.95 s, 0.95-1.45 s) peaks at +30% halfway through");
        check(EscalationBandTimeline.CollapseProgress(3f) == 0f && EscalationBandTimeline.CollapseProgress(3.5f) == 1f,
            "the collapse runs from the toast at 3.0 s to the strip at 3.5 s");
        float lastCollapse = -1f;
        bool collapseMonotonic = true;
        for (float t = 2.9f; t <= 3.6f; t += 0.005f)
        {
            float progress = EscalationBandTimeline.CollapseProgress(t);
            collapseMonotonic &= progress >= lastCollapse;
            lastCollapse = progress;
        }
        check(collapseMonotonic, "the collapse only ever moves toward the strip");
        check(EscalationBandTimeline.BandAlpha(0f) == 1f && EscalationBandTimeline.BandAlpha(3.39f) == 1f
            && EscalationBandTimeline.BandAlpha(3.45f) > 0f && EscalationBandTimeline.BandAlpha(3.45f) < 1f
            && EscalationBandTimeline.BandAlpha(3.5f) == 0f,
            "the box is opaque until 3.4 s and fades out by 3.5 s, when it reaches the strip");
        check(EscalationBandTimeline.TextAlpha(3f - Epsilon) == 1f && EscalationBandTimeline.TextAlpha(3.1f) > 0f
            && EscalationBandTimeline.TextAlpha(3.2f) == 0f,
            "the copy is readable through the hold and gone by 3.2 s");
        check(EscalationBandTimeline.AccentBlend(3f) == 0f && EscalationBandTimeline.AccentBlend(3.3f) == 0f
            && EscalationBandTimeline.AccentBlend(3.4f) > 0f && EscalationBandTimeline.AccentBlend(3.5f) == 1f,
            "the colours cross-fade to the strip's accent only from 3.3 s to 3.5 s");
        check(!EscalationBandTimeline.SweepActive(3.5f - Epsilon) && EscalationBandTimeline.SweepActive(3.5f)
            && !EscalationBandTimeline.SweepActive(3.95f) && EscalationBandTimeline.SweepProgress(3.5f) == 0f
            && Near(EscalationBandTimeline.SweepProgress(3.725f), 0.5, 1e-3),
            "the accent sweep crosses the strip from 3.5 s to 3.95 s, after the toast lands on it");
        foreach (float idle in new[] { 3.95f, 10f })
        {
            check(EscalationBandTimeline.SlideOffset(idle) == 0f
                && EscalationBandTimeline.DecodeProgress(idle) == 1f
                && EscalationBandTimeline.VignetteAlpha(idle, EscalationAnnouncementTone.Warning) == 0f
                && EscalationBandTimeline.RuleBrightness(idle) == 1f
                && EscalationBandTimeline.CollapseProgress(idle) == 1f
                && EscalationBandTimeline.TextAlpha(idle) == 0f
                && EscalationBandTimeline.BandAlpha(idle) == 0f
                && !EscalationBandTimeline.SweepActive(idle),
                $"at {idle}s every sampler is at rest and nothing is visible, so an idle toast draws nothing");
        }

        // 3. The rule flash: exactly one frame at any frame rate, a hitch included.
        check(CountFlashes(1f / 30f) == 1, "the landing flash fires exactly once at 30 fps");
        check(CountFlashes(1f / 60f) == 1, "the landing flash fires exactly once at 60 fps");
        check(CountFlashes(1f / 144f) == 1, "the landing flash fires exactly once at 144 fps");
        check(CountFlashes(1f / 60f, 0.4f) == 1,
            "a single 0.4 s hitch over the landing still flashes once, on the first frame after it");
        check(!EscalationBandTimeline.FlashFrame(-1f, 0f) && EscalationBandTimeline.FlashFrame(0.24f, 0.25f)
            && !EscalationBandTimeline.FlashFrame(0.25f, 0.26f),
            "the flash belongs to the first rendered frame at or after landing, never to the Show frame or the next one");

        // 4. Decode.
        const string body = "The ritual fire is lit. Kill the congregants to disrupt the ceremony.";
        check(Decode(body, 0.45f, 13) == body && Decode(body, 9f, 270) == body,
            "a finished decode reads exactly the copy");
        bool shapeKept = true, prefixResolved = true, cleanGlyphs = true;
        int lastResolved = -1;
        bool resolvedMonotonic = true;
        for (float t = 0f; t <= 0.55f; t += 0.01f)
        {
            int frame = EscalationBandDecode.ScrambleFrame(t);
            string decoded = Decode(body, t, frame);
            int resolved = EscalationBandDecode.ResolvedCount(body.Length, t);
            resolvedMonotonic &= resolved >= lastResolved;
            lastResolved = resolved;
            shapeKept &= decoded.Length == body.Length;
            for (int i = 0; i < body.Length && i < decoded.Length; i++)
            {
                if (char.IsWhiteSpace(body[i])) shapeKept &= decoded[i] == body[i];
                else cleanGlyphs &= !char.IsWhiteSpace(decoded[i]) && decoded[i] != '<' && decoded[i] != '>' && decoded[i] != '!';
                if (i < resolved) prefixResolved &= decoded[i] == body[i];
            }
        }
        check(shapeKept, "the scramble keeps the copy's length and word gaps at every step, so the line never jumps");
        check(cleanGlyphs, "a scrambled letter is never a gap, a tag bracket or an exclamation mark");
        check(prefixResolved && resolvedMonotonic, "the copy resolves left to right and a resolved letter stays resolved");
        check(EscalationBandDecode.ResolvedCount(body.Length, 0f) == 0 && EscalationBandDecode.ResolvedCount(body.Length, 0.45f) == body.Length
            && EscalationBandDecode.ResolvedCount(body.Length, 0.45f - Epsilon) < body.Length,
            "nothing is resolved at Show and everything is by the end of the decode at 0.45 s, not a frame earlier");
        check(Decode(body, 0.2f, 6) == Decode(body, 0.2f, 6),
            "the scramble is a pure function of (t, frame): no random stream is read");
        check(Decode(body, 0.1f, 3) != Decode(body, 0.1f, 4),
            "the scramble moves from one scramble frame to the next");
        check(EscalationBandDecode.ScrambleFrame(0.1f) == 3 && EscalationBandDecode.ScrambleFrame(1f / 30f - Epsilon) == 0,
            "the scramble advances 30 times a second whatever the render rate");
        check(EscalationBandDecode.Write(string.Empty, 0.2f, 6, new char[0]) == 0,
            "an empty line decodes to nothing rather than throwing");

        // 5. Copy.
        void Row(EscalationAnnouncementKind kind, string header, string text, EscalationAnnouncementTone tone)
        {
            EscalationAnnouncementCopy copy = EscalationAnnouncementCopyTable.For(kind);
            check(copy.Header == header && copy.Body == text && copy.Tone == tone, $"{kind} reads '{header}: {text}' as {tone}");
            check(copy.Header.IndexOf('!') < 0 && copy.Body.IndexOf('!') < 0, $"{kind} carries no exclamation mark");
        }
        Row(EscalationAnnouncementKind.CongregationGathering, "ESCALATION",
            "The Congregation is gathering outside. Kill the congregants before the ritual completes.", EscalationAnnouncementTone.Warning);
        Row(EscalationAnnouncementKind.RitualFireLit, "ESCALATION",
            "The ritual fire is lit. Kill the congregants to disrupt the ceremony.", EscalationAnnouncementTone.Warning);
        Row(EscalationAnnouncementKind.CeremonyComplete, "ESCALATION", "The ceremony is complete.", EscalationAnnouncementTone.Lethal);
        Row(EscalationAnnouncementKind.CeremonyRuined, "ESCALATION",
            "The ceremony is ruined. The congregants are dead.", EscalationAnnouncementTone.Calm);
        Row(EscalationAnnouncementKind.StrangerHunting, "ESCALATION",
            "The Stranger is hunting you. It cannot be stopped. Survive.", EscalationAnnouncementTone.Warning);
        Row(EscalationAnnouncementKind.BlacksiteAborted, "BLACKSITE ABORTED",
            "The Blacksite team turned back.", EscalationAnnouncementTone.Warning);
        check(EscalationAnnouncementCopyTable.CongregationStrip(false, 0) == "FIGURES GATHERING OUTSIDE",
            "the strip reads the gathering before the fire is lit");
        check(EscalationAnnouncementCopyTable.CongregationStrip(true, 42) == "KILL THE CONGREGANTS · RITUAL 42%",
            "once the fire is lit the strip says what to do and how far the ritual is");
        check(EscalationAnnouncementCopyTable.CongregationStrip(true, 42).IndexOf('!') < 0
            && EscalationAnnouncementCopyTable.CongregationStrip(false, 0).IndexOf('!') < 0,
            "the strip carries no exclamation mark");

        // 6. Rising edge: duplicates and resends never re-announce.
        const double now = 1000d;
        var complete = new CongregationClient();
        complete.Receive(Snap(), 0d, now);
        complete.Receive(Snap(active: true), 0d, now + 1);
        complete.Receive(Snap(active: true, started: true), 0d, now + 20);
        complete.Receive(Snap(active: true, started: true), 0d, now + 21);
        complete.Receive(Snap(started: true, complete: true), now + 80, now + 80.2);
        for (int i = 0; i < 3; i++)
            complete.Receive(Snap(started: true, complete: true), now + 80, now + 80.5 + i);
        check(complete.Shown.Count == 3
            && complete.Count(EscalationAnnouncementKind.CongregationGathering) == 1
            && complete.Count(EscalationAnnouncementKind.RitualFireLit) == 1
            && complete.Count(EscalationAnnouncementKind.CeremonyComplete) == 1
            && complete.Shown[0] == EscalationAnnouncementKind.CongregationGathering
            && complete.Shown[1] == EscalationAnnouncementKind.RitualFireLit
            && complete.Shown[2] == EscalationAnnouncementKind.CeremonyComplete,
            "a client shows gathering, fire lit and complete exactly once each, whatever the duplicates and resends");

        var ruined = new CongregationClient();
        ruined.Receive(Snap(), 0d, now);
        ruined.Receive(Snap(active: true), 0d, now + 1);
        ruined.Receive(Snap(active: true, started: true), 0d, now + 20);
        ruined.Receive(Snap(active: true, started: true), 0d, now + 21);
        ruined.Receive(Snap(started: true, ruined: true), now + 50, now + 50.1);
        for (int i = 0; i < 3; i++)
            ruined.Receive(Snap(started: true, ruined: true), now + 50, now + 50.5 + i);
        check(ruined.Shown.Count == 3
            && ruined.Count(EscalationAnnouncementKind.CongregationGathering) == 1
            && ruined.Count(EscalationAnnouncementKind.RitualFireLit) == 1
            && ruined.Count(EscalationAnnouncementKind.CeremonyRuined) == 1
            && ruined.Shown[2] == EscalationAnnouncementKind.CeremonyRuined,
            "the ruined path shows gathering, fire lit and ruined exactly once each");

        var abort = new AbortClient();
        abort.Receive(false, 0d, now);
        abort.Receive(true, now + 5, now + 5.1);
        for (int i = 0; i < 3; i++)
            abort.Receive(true, now + 5, now + 6 + i);
        check(abort.Shown == 1, "a Blacksite abort is shown once on every client, never again on a resend");

        // 7. Late join: the current ongoing state once, never history.
        var lateComplete = new CongregationClient();
        lateComplete.Receive(Snap(started: true, complete: true), now, now + 30);
        var lateRuined = new CongregationClient();
        lateRuined.Receive(Snap(started: true, ruined: true), now, now + 30);
        var lateAbort = new AbortClient();
        lateAbort.Receive(true, now, now + 30);
        check(lateComplete.Shown.Count == 0 && lateRuined.Shown.Count == 0 && lateAbort.Shown == 0,
            "a player joining 30 s after the ceremony ended or the Blacksite aborted is not told it as news");

        var lateRitual = new CongregationClient();
        for (int i = 0; i < 3; i++)
            lateRitual.Receive(Snap(active: true, started: true), 0d, now + i * 1.5);
        check(lateRitual.Shown.Count == 1 && lateRitual.Shown[0] == EscalationAnnouncementKind.RitualFireLit,
            "a player joining a lit ritual is told once, with the newest state (fire lit, not the gathering)");

        check(EscalationAnnouncementEdges.ShouldAnnounce(EscalationAnnouncementKind.StrangerHunting, false, true, double.PositiveInfinity),
            "a player joining while the Stranger hunts is still told: an ongoing threat is not history");

        var unstamped = new CongregationClient();
        unstamped.Receive(Snap(started: true, complete: true), 0d, now);
        var unstampedAbort = new AbortClient();
        unstampedAbort.Receive(true, 0d, now);
        check(unstamped.Shown.Count == 0 && unstampedAbort.Shown == 0,
            "a terminal event with no host stamp (an older host) is treated as history, never replayed");

        check(EscalationAnnouncementEdges.ShouldAnnounce(EscalationAnnouncementKind.CeremonyComplete, false, true, EscalationAnnouncementEdges.TerminalFreshSeconds)
            && !EscalationAnnouncementEdges.ShouldAnnounce(EscalationAnnouncementKind.CeremonyComplete, false, true, EscalationAnnouncementEdges.TerminalFreshSeconds + 0.01),
            "a terminal event is news for exactly TerminalFreshSeconds, so a joiner who lands mid-event still sees it");
        check(EscalationAnnouncementEdges.ShouldAnnounce(EscalationAnnouncementKind.BlacksiteAborted, false, true,
                EscalationAnnouncementEdges.EventAge(now + 0.3, now)),
            "a client clock slightly behind the host's stamp (negative age) still counts the event as fresh");

        // 8. The card-side toast's geometry (#1343 S7 D6), in y-up root space. At 1920x1080 a
        // settled card is 500 x 176 card units at scale 0.75 (375 x 132), 24 in from the right and
        // 57 down (the 24 margin plus the 38 + 6 strip above it, at 0.75).
        // Root units near 1920 carry a float ulp of ~1.2e-4, so positions compare to a thousandth.
        bool At(float actual, double expected) => Near(actual, expected, 1e-3);
        var root1080 = new EscalationToastBox(0f, 0f, 1920f, 1080f);
        var restingCard = new EscalationToastBox(1521f, 891f, 375f, 132f);
        EscalationToastBox toast = EscalationToastLayout.ToastRect(true, restingCard, root1080, root1080, 82f);
        check(At(toast.X, 1521) && At(toast.Width, 375),
            "toast: exactly as wide as the card and sharing its left edge");
        check(At(toast.YMax, 886.5) && At(toast.Height, 61.5) && At(EscalationToastLayout.CardUnit(toast), 0.75),
            "toast: its top hangs 6 card units (4.5 at rest) below the card's bottom and its natural height scales by width / 500");
        EscalationToastBox tall = EscalationToastLayout.ToastRect(true, restingCard, root1080, root1080, 200f);
        check(At(tall.Height, 85.5) && At(tall.YMax, 886.5) && At(tall.X, 1521) && At(tall.Width, 375),
            "toast: a natural height above three strip heights is capped at 114 card units (85.5 at rest), still hanging from the card");
        var notched = new EscalationToastBox(0f, 40f, 1880f, 1040f);
        EscalationToastBox low = EscalationToastLayout.ToastRect(true, new EscalationToastBox(1600f, 60f, 375f, 132f), root1080, notched, 82f);
        check(At(low.X, 1505) && At(low.Width, 375) && At(low.Y, 40) && At(low.Height, 61.5),
            "toast: a card near the safe area's bottom-right shifts the toast left and up inside the safe area, unresized");
        EscalationToastBox narrow = EscalationToastLayout.ToastRect(true, new EscalationToastBox(0f, 500f, 375f, 132f), root1080,
            new EscalationToastBox(0f, 0f, 300f, 1080f), 82f);
        check(At(narrow.X, 0) && At(narrow.Width, 300) && At(narrow.YMax, 496.4) && At(narrow.Height, 49.2),
            "toast: wider than the safe area it narrows to it, and its gap and height follow the narrower card unit");
        EscalationToastBox fallback1080 = EscalationToastLayout.ToastRect(false, restingCard, root1080, root1080, 82f);
        check(At(fallback1080.X, 1521.6) && At(fallback1080.Width, 374.4) && At(fallback1080.YMax, 1056) && At(fallback1080.Height, 61.4016),
            "toast: without a card it takes the top-right corner, 0.195 of the width, inset 24/1080 of the height, natural height at width / 500");
        var root720 = new EscalationToastBox(0f, 0f, 1280f, 720f);
        EscalationToastBox fallback720 = EscalationToastLayout.ToastRect(false, default, root720, root720, 82f);
        check(At(fallback720.X, 1014.4) && At(fallback720.Width, 249.6) && At(fallback720.YMax, 704) && At(fallback720.Height, 40.9344),
            "toast: the fallback corner at 1280x720 is 249.6 wide, 16 in from the top and the right");
        EscalationToastBox fallbackSafe = EscalationToastLayout.ToastRect(false, default, root1080, new EscalationToastBox(60f, 0f, 1800f, 1040f), 200f);
        check(At(fallbackSafe.X, 1461.6) && At(fallbackSafe.YMax, 1016) && At(fallbackSafe.Width, 374.4) && At(fallbackSafe.Height, 85.3632),
            "toast: the fallback corner is the safe area's, sized by the root, with the same three-strip cap");
        // The vanilla HUD font (3270-HUDIngame: point size 90, ascent 72, descent -18, line height
        // 98.1) makes a TMP line (72 + 18) / 90 = 1 em tall, advancing 98.1 / 90 em per line.
        float headerLine = EscalationToastLayout.HeaderFontUnits;
        float twoBodyLines = EscalationToastLayout.BodyFontUnits * (90f + 98.1f) / 90f;
        check(EscalationToastLayout.NaturalHeightUnits(headerLine, twoBodyLines) <= EscalationToastLayout.MaxHeightUnits,
            "toast: a header at the card title's 32 and two body lines at the objective's 22 fit under the three-strip cap unclipped");
    }
}
