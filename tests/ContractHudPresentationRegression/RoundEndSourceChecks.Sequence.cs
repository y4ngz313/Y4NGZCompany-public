using System;
using System.Collections;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1523 G3f: observe the real timeline/prefab presenter/binding at the Core source's public beat boundary.
// #1684 S5: the fake game runs one 60 Hz frame per step: its endgame animator holds the last round's finished clip until
// this report's displayStats trigger has been taken, then plays the report's clip from a chosen start. Every beat, cue,
// footer and hand-off is read against vanilla's EndgameStats clip times, or against realtime where the clip is frozen
// or never starts.
internal static partial class RoundEndSourceChecks
{
    private const float Frame = 1f / 60f;
    // Float slack for a clock built from a frame count.
    private const float ClockSlack = 0.0001f;
    // SCRAP, CONTRACT, DEATHS and QUOTA in meter slots 0-3, GRADE in the pinned slot 5.
    private static readonly int[] RowSlots = { 0, 1, 2, 3, 5 };
    // Vanilla's EndgameStats.anim keys: the four player rows' Symbol, then the grade letter.
    private static readonly float[] RowBeats = { 0.5333f, 1.85f, 3.15f, 4.4667f, 6.9167f };
    private const float ScrapLineBeat = 5.4333f;
    private const float BodyFadeStart = 8.5833f;
    private const float BodyFadeEnd = 8.6833f;
    // ContractPerformanceReportUi.CellRevealSeconds and CountWindowSeconds, and #1684 S8's QuotaCountSeconds.
    private const float RevealSeconds = 0.05f;
    private const float CountWindowSeconds = 0.6f;
    private const float QuotaCountSeconds = 1.5f;
    // #1684 S8: QUOTA's values keep changing across at least this much of its count (see H3-C31).
    private const float QuotaTallySpreadSeconds = 1.4f;
    // ContractPerformanceReportUi.ReportIntroTimeoutSeconds and PerformanceReportClock.StallSeconds.
    private const float IntroTimeoutSeconds = 3f;
    private const float StallSeconds = 0.5f;
    // ContractPerformanceReportUi.ConfirmFlashSeconds and GradeFlickerSeconds.
    private const float ConfirmFlashSeconds = 0.12f;
    private const float GradeFlickerSeconds = 0.2f;
    // The shipped [HUD] Report Speed.
    private const float SlowSpeed = 0.8f;
    // The realtime a default host's clip reads 0: its trigger, set before the first step, is read from the second.
    private const float ClipStartRealtime = 2 * Frame;

    private static void RunRevealSequenceChecks(Action<bool, string> check)
    {
        SequenceHost fullReport = PlaysReportCells(check);
        PlaysFailureCues(check);
        HandoffWaitsForTheBodyFade(check, fullReport);
        LateStartSettlesSilently(check);
        StartPastTheFadeSettlesEverything(check);
        StaleClipWaitsForTheTrigger(check, fullReport);
        TriggerCountsTwoFramesAfterItIsSet(check);
        FrozenClipRunsOnRealtime(check, fullReport);
        IntroTimeoutRunsOnRealtime(check, fullReport);
        SettledPublishesDoNotReplayCells(check);
        AbandoningTheRevealPreservesTheTimeline(check, fullReport);
        NewPlaybackRejectsThePreviousToken(check, fullReport);
        RunStockRowChecks(check, fullReport);
        RunReportSpeedChecks(check, fullReport);
    }

    private static SequenceHost PlaysReportCells(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        check(RevealsInOrder(beats, RowSlots) && !fixture.Source.Current.Revealing,
            "H3-C17: Begin and initial values must precede each tile's Reveal/Values/Confirm in order, grade last, then one End; "
                + "#1684 S5: SCRAP, CONTRACT, DEATHS and QUOTA take slots 0-3, GRADE slot 5, and slot 4 never receives a beat.");

        string revealed = string.Empty;
        bool onBeats = true;
        for (int i = 0; i < RowSlots.Length; i++)
        {
            float at = RevealClip(beats, RowSlots[i]);
            revealed += " " + at.ToString("0.0000");
            onBeats &= OnBeat(at, RowBeats[i]);
        }
        check(onBeats,
            "H3-C18: #1684 S5: each cell must pop on its vanilla beat (0.5333, 1.85, 3.15, 4.4667, 6.9167 s of the clip) within one frame; got" + revealed + ".");

        check(host.FooterShows.Count == 1 && OnBeat(host.FooterShows[0].Clip, ScrapLineBeat)
                && host.FooterShows[0].Order > LastBeatOrder(beats, HudRoundEndBeat.Reveal, 3)
                && host.FooterShows[0].Order < FirstBeatOrder(beats, HudRoundEndBeat.Confirm, 3)
                && host.FooterShows[0].Order < FirstBeatOrder(beats, HudRoundEndBeat.Reveal, 5),
            "H3-C18: #1684 S5: the footer line must show once, on the scrap line's beat (5.4333 s), before GRADE; "
                + "#1684 S8: during QUOTA's count, after its Reveal and before its Confirm.");

        check(AllBefore(beats, host, BodyFadeStart),
            "H3-C18: #1684 S5: every beat and cue must land before the report body starts to fade (8.5833 s).");

        string[] settled = Settled(fixture);
        check(CountsUpTo(beats, 0, settled[0]) && CountsUpTo(beats, 3, settled[3]) && CountsUpTo(beats, 5, settled[5]),
            "H3-C19: SCRAP and QUOTA must count through changing values to their settled figure and GRADE must flicker to its letter, after Reveal and before Confirm.");
        check(SetsAtOnce(beats, 1, settled[1]) && SetsAtOnce(beats, 2, settled[2]),
            "H3-C19: #1684 S5: CONTRACT and DEATHS state a word or a count: one value, the settled one, between Reveal and Confirm.");

        // #1684 S8: on this fixture (QUOTA 600 to 482) a steady 1.5 s tally changes value from 4.55 to 6.0333 s, a
        // 1.4833 s spread; a 0.6 s count spans 0.5 s and an ease-out over 1.5 s stops changing at 5.80 s (1.25 s), so
        // a 1.4 s spread pins a steady tally without pinning its formula. QUOTA's Confirm lands at 6.05 s, two frames
        // past 4.4667 + 0.05 + 1.5: the 4.4667 beat is off the 60 Hz grid (QUOTA pops on at 4.4833), and 90 frames
        // summed in float fall short of 1.5 s, so the count runs a 91st.
        float quotaSpread = ValueChangeSpread(beats, RowSlots[3]);
        float quotaConfirm = ConfirmClip(beats, RowSlots[3]);
        float quotaSettles = RowBeats[3] + RevealSeconds + QuotaCountSeconds;
        float scrapPlays = ConfirmClip(beats, RowSlots[0]) - RevealClip(beats, RowSlots[0]);
        check(quotaSpread >= QuotaTallySpreadSeconds
                && quotaConfirm >= quotaSettles - ClockSlack && quotaConfirm <= quotaSettles + 2 * Frame + ClockSlack
                && scrapPlays <= RevealSeconds + CountWindowSeconds + 2 * Frame + ClockSlack,
            "H3-C31: #1684 S8: QUOTA must count for 1.5 s as a steady tally, its value changing across at least "
                + $"{QuotaTallySpreadSeconds} s, with its Confirm at {quotaSettles:0.0000} s (4.4667 + 0.05 + 1.5) or at most two "
                + "frames after, while SCRAP still pops on and counts within 0.65 s; got a "
                + $"{quotaSpread:0.0000} s spread, Confirm at {quotaConfirm:0.0000} s and SCRAP in {scrapPlays:0.0000} s.");

        check(CuesAre(host, PerformanceReportCue.Reveal, PerformanceReportCue.Settle, PerformanceReportCue.Reveal,
                    PerformanceReportCue.Reveal, PerformanceReportCue.Reveal, PerformanceReportCue.Settle,
                    PerformanceReportCue.Reveal, PerformanceReportCue.Grade)
                && RevealCuesOnBeats(host),
            "H3-C19: #1684 S5: each cell must play Reveal on its beat, a counted value Settle when it lands, and GRADE its Grade cue; got "
                + DescribeCues(host) + ".");
        return host;
    }

    private static void PlaysFailureCues(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture(failedRound: true);
        var host = new SequenceHost(fixture.Trace);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();

        check(CuesAre(host, PerformanceReportCue.Reveal, PerformanceReportCue.Settle, PerformanceReportCue.Failure,
                    PerformanceReportCue.Reveal, PerformanceReportCue.Reveal, PerformanceReportCue.Reveal,
                    PerformanceReportCue.Failure),
            "H3-C24: #1684 S5: CONTRACT FAILURE must reveal with the Failure cue instead of Reveal, an unchanged QUOTA must not count or Settle, "
                + "and an F grade must land on Failure instead of Grade; got " + DescribeCues(host) + ".");
        check(SetsAtOnce(fixture.Trace.Beats, 3, "600"),
            "H3-C24: an unchanged QUOTA must be set once at its figure, not counted.");
    }

    private static void HandoffWaitsForTheBodyFade(Action<bool, string> check, SequenceHost fullReport)
    {
        check(HandsOffAfterTheBodyFade(fullReport) && fullReport.Opens == 1,
            "H3-C20: the live report must open once and hand off exactly once, after its End, once the clock reaches the body fade's end (8.6833 s).");

        using var fixture = new SequenceFixture();
        var preview = new SequenceHost(fixture.Trace);
        using var sequence = fixture.Sequence(preview, preview: true);
        sequence.Drain();
        check(SameBeats(fullReport.Trace.Beats, preview.Trace.Beats)
                && SameSchedule(fullReport, preview) && preview.Handoffs.Count == 0 && preview.Opens == 0,
            "H3-C20: preview must play the same tile values, cues and beat times as a live report without opening or handing off to XP.");
    }

    private static void LateStartSettlesSilently(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, startClip: 3.6f);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;
        string[] settled = Settled(fixture);

        check(SameSlots(RevealOrder(beats), RowSlots)
                && SettlesSilently(beats, 0, settled[0]) && SettlesSilently(beats, 1, settled[1])
                && SettlesSilently(beats, 2, settled[2]),
            "H3-C25: #1684 S5: a report reaching its cells after their beats (clock at 3.6 s) must settle SCRAP, CONTRACT and DEATHS "
                + "at once, in order, at their final values and without a flash.");
        check(CuesAre(host, PerformanceReportCue.Reveal, PerformanceReportCue.Settle, PerformanceReportCue.Reveal, PerformanceReportCue.Grade)
                && OnBeat(host.Cues[0].Clip, RowBeats[3]) && OnBeat(host.Cues[2].Clip, RowBeats[4]),
            "H3-C25: the late cells must make no sound; QUOTA and GRADE, still ahead of the clock, play on their beats; got " + DescribeCues(host) + ".");
        check(host.FooterShows.Count == 1 && OnBeat(host.FooterShows[0].Clip, ScrapLineBeat) && HandsOffAfterTheBodyFade(host),
            "H3-C25: the footer keeps its beat and the late report still hands off once after the body fade.");
    }

    // #1684 S5: a report applied late: this round's trigger was set before the report's first frame and its clip is
    // already at 9 s when the report first reads it.
    private static void StartPastTheFadeSettlesEverything(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, startClip: 9f);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;
        string[] settled = Settled(fixture);

        bool allSettled = SameSlots(RevealOrder(beats), RowSlots);
        foreach (int slot in RowSlots)
            allSettled &= SettlesSilently(beats, slot, settled[slot]);
        check(allSettled && host.Cues.Count == 0 && host.FooterShows.Count == 1 && HandsOffAfterTheBodyFade(host)
                && host.Handoffs[0].Step == beats[FindBeat(beats, HudRoundEndBeat.Reveal, RowSlots[0])].Step
                && !fixture.Source.Current.Revealing,
            "H3-C26: #1684 S5: a report applied after this round's trigger, its clip already past the body fade (9 s), must settle "
                + "every cell silently in order, show the footer, make no sound and hand off once, in the frame it settles; got "
                + DescribeCues(host) + ".");
    }

    // #1684 S5: the report starts at FillEndGameStats (StartOfRound.cs:3099), a second before vanilla sets displayStats
    // (:3233), while the endgame animator still holds the last round's finished clip: nothing in EndgameStats.controller
    // leaves the stats state.
    private static void StaleClipWaitsForTheTrigger(Action<bool, string> check, SequenceHost fullReport)
    {
        const int triggerStep = 60;
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, triggerStep: triggerStep);
        using var sequence = fixture.Sequence(host, preview: false);
        while (host.Steps < triggerStep + 1 && sequence.Step()) { }
        check(host.Steps == triggerStep + 1 && fixture.Trace.Count(HudRoundEndBeat.Reveal) == 0 && host.Cues.Count == 0
                && host.FooterShows.Count == 0 && host.Handoffs.Count == 0,
            "H3-C27: #1684 S5: until its displayStats trigger has surely been taken (two frames after it is set; on the frame after, "
                + "the animator still holds the last round's finished stats clip, 12 s), a report must not read that clip: no cell "
                + "settles, no cue plays, no footer shows and nothing hands off.");

        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;
        string revealed = string.Empty;
        bool onBeats = true;
        for (int i = 0; i < RowSlots.Length; i++)
        {
            float at = RevealClip(beats, RowSlots[i]);
            revealed += " " + at.ToString("0.0000");
            onBeats &= OnBeat(at, RowBeats[i]);
        }
        check(onBeats && SameBeats(fullReport.Trace.Beats, beats) && SameCuesAndFooter(fullReport, host)
                && HandsOffAfterTheBodyFade(host),
            "H3-C27: after the trigger the cells, cues, footer and hand-off must land on the same clip beats as a report whose clip "
                + "was already running; reveals at" + revealed + ", cues " + DescribeCues(host) + ".");

        var epoch = new EndgameStatsTriggerEpoch();
        epoch.BeginEpoch();
        epoch.NoteTrigger(10);
        bool taken = epoch.IsTriggerCurrent(12);
        epoch.BeginEpoch();
        check(taken && !epoch.IsTriggerCurrent(13),
            "H3-C27: a new epoch (the preview opening the panel again) must drop the trigger the previous one followed.");
    }

    // #1684 S5: the preview sets its trigger after WaitForEndOfFrame, past that frame's animator update, so the animator
    // takes it only in the next frame's update, after the report has read; vanilla's coroutine-phase trigger is taken
    // sooner. One rule covers both phases.
    private static void TriggerCountsTwoFramesAfterItIsSet(Action<bool, string> check)
    {
        const int setOn = 40;
        var epoch = new EndgameStatsTriggerEpoch();
        epoch.BeginEpoch();
        epoch.NoteTrigger(setOn);
        EndgameStatsReading sameFrame = epoch.Read(setOn, hasAnimator: true, clipReadable: true, clipSeconds: 12f);
        EndgameStatsReading nextFrame = epoch.Read(setOn + 1, hasAnimator: true, clipReadable: true, clipSeconds: 12f);
        EndgameStatsReading twoFramesOn = epoch.Read(setOn + 2, hasAnimator: true, clipReadable: true, clipSeconds: 0f);
        check(sameFrame.State == EndgameStatsClipState.AwaitingTrigger
                && nextFrame.State == EndgameStatsClipState.AwaitingTrigger
                && twoFramesOn.State == EndgameStatsClipState.Playing && twoFramesOn.ClipSeconds == 0f,
            "H3-C30: #1684 S5: a stats trigger stamped on frame N must not be read on N or N+1 (set at end of frame, the animator "
                + "takes it only in N+1's update, after the report reads) and must be read from N+2; got " + sameFrame.State + ", "
                + nextFrame.State + ", " + twoFramesOn.State + ".");
    }

    // #1684 S5: the endgame animator at speed 0, or Time.timeScale 0, freezes the report's clip mid-report.
    private static void FrozenClipRunsOnRealtime(Action<bool, string> check, SequenceHost fullReport)
    {
        const float freezeAt = 2.5f;
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, freezeAt: freezeAt);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        // The clock holds on the frozen reading for StallSeconds of realtime, then runs on realtime from it.
        float frozeAt = host.FrozeAtRealtime;
        string revealed = string.Empty;
        bool onRealtime = !float.IsNaN(frozeAt) && OnBeat(RevealClip(beats, RowSlots[1]), RowBeats[1]);
        for (int i = 2; i < RowSlots.Length; i++)
        {
            float at = RevealRealtime(beats, RowSlots[i]);
            revealed += " " + at.ToString("0.000");
            onRealtime &= WithinFrames(at, frozeAt + StallSeconds + RowBeats[i] - freezeAt, 2);
        }
        check(onRealtime && SameCueKinds(fullReport, host),
            "H3-C28: #1684 S5: a clip frozen at 2.5 s must hold the report clock for 0.5 s of realtime and then run it on realtime: "
                + "CONTRACT plays on its clip beat, DEATHS, QUOTA and GRADE 0.5 s plus their beat's distance from the freeze after "
                + $"it ({frozeAt:0.000} s), with every cue; reveals at{revealed} s, cues {DescribeCues(host)}.");
        check(host.Handoffs.Count == 1
                && WithinFrames(host.Handoffs[0].Realtime, frozeAt + StallSeconds + BodyFadeEnd - freezeAt, 2),
            "H3-C28: the frozen report must still hand off once, when its realtime clock reaches the body fade's end (8.6833 s).");
    }

    // #1684 S5: a round whose stats trigger never reaches the animator (another mod skipped it, a moon without time).
    private static void IntroTimeoutRunsOnRealtime(Action<bool, string> check, SequenceHost fullReport)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, triggerStep: SequenceHost.Never);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        // The intro starts with the cells' starting values; the clock starts at 0 where the wait gives up.
        int prepared = FindBeat(beats, HudRoundEndBeat.Value, RowSlots[0]);
        float introStart = prepared >= 0 ? beats[prepared].Realtime : float.NaN;
        float clockStart = RevealRealtime(beats, RowSlots[0]) - RowBeats[0];
        bool onRealtime = clockStart >= introStart + IntroTimeoutSeconds - ClockSlack
            && clockStart < introStart + IntroTimeoutSeconds + 2 * Frame;
        string revealed = string.Empty;
        for (int i = 0; i < RowSlots.Length; i++)
        {
            float at = RevealRealtime(beats, RowSlots[i]) - clockStart;
            revealed += " " + at.ToString("0.000");
            onRealtime &= WithinFrames(at, RowBeats[i], 1);
        }
        check(onRealtime && SameCueKinds(fullReport, host) && host.FooterShows.Count == 1
                && WithinFrames(host.FooterShows[0].Realtime - clockStart, ScrapLineBeat, 1),
            "H3-C29: #1684 S5: with no trigger the report must wait out its 3 s intro and then play every cell, cue and the footer on "
                + $"realtime from 0 there; clock started {clockStart - introStart:0.000} s into the intro, reveals at{revealed} s.");
        check(host.Handoffs.Count == 1 && host.Handoffs[0].Realtime - clockStart >= BodyFadeEnd - ClockSlack
                && host.Handoffs[0].Realtime - clockStart < BodyFadeEnd + 2 * Frame,
            "H3-C29: the report with no trigger must hand off once, when its realtime clock reaches the body fade's end (8.6833 s).");
    }

    private static void SettledPublishesDoNotReplayCells(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture();
        check(fixture.Binding.HasPrefabView && fixture.Trace.Beats.Count == 0
                && fixture.Source.Current.FooterCells[3].Value == "482" && fixture.Source.Current.EffectiveGrade == "S",
            "H3-C21: publishing a settled prefab report must expose its final quota and grade without starting reveal beats.");

        fixture.Report.RevisedQuota.Amount = 519;
        fixture.Report.GradeOverride = "A";
        List<ContractPerformanceReportBox> boxes = BuildBoxes(fixture.Report);
        fixture.Binding.PublishReport(fixture.Report, fixture.Report.Title, null, boxes);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(!fixture.Binding.HasPrefabView, "H3-C21: the republish scenario must actually leave the prefab presentation.");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        ContractPerformanceReportData retained = fixture.Binding.ReportFor(fixture.Hud.endgameStatsAnimator.transform);
        check(ReferenceEquals(retained, fixture.Report), "H3-C21: a theme switch must retain this round's settled report.");
        fixture.Binding.PublishReport(retained, retained.Title, null, fixture.Binding.PublishedBoxes);
        check(fixture.Binding.HasPrefabView && !fixture.Source.Current.Revealing && fixture.Trace.Beats.Count == 0
                && fixture.Source.Current.FooterCells[3].Value == "519" && fixture.Source.Current.EffectiveGrade == "A",
            "H3-C21: settled updates and theme-switch republishing must show the new final values without replaying any reveal beat.");
    }

    private static void AbandoningTheRevealPreservesTheTimeline(Action<bool, string> check, SequenceHost fullReport)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace);
        using var sequence = fixture.Sequence(host, preview: false);
        StepToThirdReveal(check, sequence, fixture.Trace, "H3-C22");
        int beforeClear = fixture.Trace.Beats.Count;
        fixture.Binding.ClearReportOverride();
        check(fixture.Trace.Beats.Count == beforeClear + 1
                && fixture.Trace.Beats[beforeClear].Kind == HudRoundEndBeat.End && !fixture.Source.Current.Revealing,
            "H3-C22: abandoning after the third Reveal must emit one End immediately and settle the source.");

        sequence.Drain();
        check(fixture.Trace.Beats.Count == beforeClear + 1 && fixture.Trace.Count(HudRoundEndBeat.End) == 1,
            "H3-C22: all remaining values, reveals, confirms and the old playback's End must be dropped after abandonment.");
        check(SameSchedule(fullReport, host) && HandsOffAfterTheBodyFade(host)
                && host.Handoffs[0].Step == fullReport.Handoffs[0].Step
                && host.Handoffs[0].Clip == fullReport.Handoffs[0].Clip,
            "H3-C22: abandoning visuals must preserve the uninterrupted cues, their beat times and the hand-off's step and clock.");
    }

    private static void NewPlaybackRejectsThePreviousToken(Action<bool, string> check, SequenceHost fullReport)
    {
        using var fixture = new SequenceFixture();
        var oldHost = new SequenceHost(fixture.Trace);
        using var oldSequence = fixture.Sequence(oldHost, preview: true);
        StepToThirdReveal(check, oldSequence, fixture.Trace, "H3-C23");
        int oldBeatCount = fixture.Trace.Beats.Count;

        var newHost = new SequenceHost(fixture.Trace);
        using var newSequence = fixture.Sequence(newHost, preview: true);
        while (fixture.Trace.Count(HudRoundEndBeat.Begin) < 2 && newSequence.Step()) { }
        check(fixture.Trace.Beats.Count >= oldBeatCount + 2
                && fixture.Trace.Beats[oldBeatCount].Kind == HudRoundEndBeat.End
                && fixture.Trace.Beats[oldBeatCount + 1].Kind == HudRoundEndBeat.Begin && fixture.Source.Current.Revealing,
            "H3-C23: starting a second playback on the same binding must end the previous reveal before beginning the new one.");

        int newBeatCount = fixture.Trace.Beats.Count;
        oldSequence.Drain();
        check(fixture.Trace.Beats.Count == newBeatCount && fixture.Source.Current.Revealing,
            "H3-C23: draining the old playback must emit no stale values/cues and its End must not end the new reveal.");
        newSequence.Drain();
        check(SameBeats(fullReport.Trace.Beats, fixture.Trace.Beats, rightStart: oldBeatCount + 1)
                && !fixture.Source.Current.Revealing,
            "H3-C23: only the newest playback may publish its complete tile sequence and final End.");
    }

    private static void StepToThirdReveal(Action<bool, string> check, SequenceStepper sequence, SequenceTrace trace, string row)
    {
        while (trace.Count(HudRoundEndBeat.Reveal) < 3 && sequence.Step()) { }
        check(trace.Count(HudRoundEndBeat.Reveal) == 3
                && trace.Beats[trace.Beats.Count - 1].Kind == HudRoundEndBeat.Reveal
                && trace.Beats[trace.Beats.Count - 1].Slot == 2,
            row + ": interruption must occur at the third tile's Reveal, before its value and Confirm.");
    }

    // The report at the shipped Report Speed against the speed-1 report (fullReport), its clock's realtime fallback at
    // that speed, a challenge file's longer clip, the key's range and the hold that plays the endgame animator at the
    // speed. The host's animator plays the clip at the speed.
    private static void RunReportSpeedChecks(Action<bool, string> check, SequenceHost fullReport)
    {
        SequenceHost slowReport = SlowReportKeepsTheClipBeats(check, fullReport);
        SlowFailedRoundSetsQuotaAtOnce(check);
        SlowReportHandsOffAfterTheBodyFade(check, slowReport);
        SlowFrozenClipRunsAtTheSpeed(check, fullReport);
        SlowIntroTimeoutRunsAtTheSpeed(check, fullReport);
        ChallengeClipHandsOffAtTheBodyFade(check);
        SlowReportAfterTheClipEndedSettlesEverything(check);
        ReportSpeedKeyRange(check);
        EndgameStatsSpeedHoldGivesBackTheFoundSpeed(check);
    }

    private static SequenceHost SlowReportKeepsTheClipBeats(Action<bool, string> check, SequenceHost fullReport)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, speed: SlowSpeed);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        string revealed = string.Empty;
        bool onBeats = RevealsInOrder(beats, RowSlots);
        for (int i = 0; i < RowSlots.Length; i++)
        {
            float clip = RevealClip(beats, RowSlots[i]);
            float realtime = RevealRealtime(beats, RowSlots[i]) - ClipStartRealtime;
            revealed += $" {clip:0.0000}/{realtime:0.000}";
            onBeats &= OnBeat(clip, RowBeats[i]) && OnBeat(realtime, RowBeats[i] / SlowSpeed);
        }
        check(onBeats && host.FooterShows.Count == 1 && OnBeat(host.FooterShows[0].Clip, ScrapLineBeat),
            "S6a: at Report Speed 0.8 every cell must pop on, in order, on its speed-1 clip beat within one frame, which is "
                + "the beat / 0.8 of realtime after the clip starts, and the footer on the scrap line's beat; got clip/realtime"
                + revealed + ".");

        string[] settled = Settled(fixture);
        float quotaConfirm = ConfirmClip(beats, RowSlots[3]);
        float quotaSettles = RowBeats[3] + RevealSeconds + QuotaCountSeconds;
        float quotaRealtime = ConfirmRealtime(beats, RowSlots[3]) - RevealRealtime(beats, RowSlots[3]);
        float quotaStretched = (RevealSeconds + QuotaCountSeconds) / SlowSpeed;
        check(CountsUpTo(beats, 3, settled[3]) && ValueChangeSpread(beats, RowSlots[3]) >= QuotaTallySpreadSeconds
                && quotaConfirm >= quotaSettles - ClockSlack && quotaConfirm <= quotaSettles + 2 * Frame + ClockSlack
                && quotaRealtime >= quotaStretched - ClockSlack && quotaRealtime <= quotaStretched + 2 * Frame + ClockSlack,
            $"S6a: at 0.8 QUOTA must still tally steadily for 1.5 s of the clip, its Confirm at {quotaSettles:0.0000} clip s or "
                + $"at most two frames after, its pop-on and tally taking {quotaStretched:0.0000} s of realtime (1.875 s for the "
                + $"tally); got Confirm at {quotaConfirm:0.0000} s after {quotaRealtime:0.0000} s.");

        bool slowTweens = GradeTweensTake(beats, SlowSpeed, out string slow);
        bool fullTweens = GradeTweensTake(fullReport.Trace.Beats, 1f, out string full);
        check(slowTweens && fullTweens,
            "S6a: at 0.8 GRADE's pop-on (0.05 s at speed 1), flicker (0.2 s) and flash (0.12 s) must each take 1.25 times as "
                + $"much realtime, rounded up to a frame; got {slow} against {full} at speed 1.");

        check(SameCueKinds(fullReport, host) && RevealCuesOnBeats(host),
            "S6a: at 0.8 the cues must play in the speed-1 order, each Reveal on its clip beat; got " + DescribeCues(host) + ".");
        return host;
    }

    private static void SlowFailedRoundSetsQuotaAtOnce(Action<bool, string> check)
    {
        using var fixture = new SequenceFixture(failedRound: true);
        var host = new SequenceHost(fixture.Trace, speed: SlowSpeed);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();

        check(CuesAre(host, PerformanceReportCue.Reveal, PerformanceReportCue.Settle, PerformanceReportCue.Failure,
                    PerformanceReportCue.Reveal, PerformanceReportCue.Reveal, PerformanceReportCue.Reveal,
                    PerformanceReportCue.Failure)
                && SetsAtOnce(fixture.Trace.Beats, 3, "600"),
            "S6b: at 0.8 an unchanged QUOTA must still be set once at its figure, without a count or Settle, and the failed "
                + "round must play the speed-1 cues; got " + DescribeCues(host) + ".");
    }

    private static void SlowReportHandsOffAfterTheBodyFade(Action<bool, string> check, SequenceHost slowReport)
    {
        float handoff = slowReport.Handoffs.Count == 1 ? slowReport.Handoffs[0].Realtime - ClipStartRealtime : float.NaN;
        check(HandsOffAfterTheBodyFade(slowReport) && slowReport.Opens == 1 && OnBeat(handoff, BodyFadeEnd / SlowSpeed),
            "S6c: at 0.8 the live report must open once and hand off once, after its End, when the clip reaches the body "
                + $"fade's end (8.6833 s), {BodyFadeEnd / SlowSpeed:0.000} s of realtime after it starts; got {handoff:0.000} s.");

        using var fixture = new SequenceFixture();
        var preview = new SequenceHost(fixture.Trace, speed: SlowSpeed);
        using var sequence = fixture.Sequence(preview, preview: true);
        sequence.Drain();
        check(SameBeats(slowReport.Trace.Beats, preview.Trace.Beats)
                && SameSchedule(slowReport, preview) && preview.Handoffs.Count == 0 && preview.Opens == 0,
            "S6c: a preview at 0.8 must play the live report's tile values, cues and beat times without opening or handing "
                + "off to XP.");
    }

    // The clock holds on the frozen reading for StallSeconds of realtime, then runs from it at the report's speed.
    private static void SlowFrozenClipRunsAtTheSpeed(Action<bool, string> check, SequenceHost fullReport)
    {
        const float freezeAt = 2.5f;
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, freezeAt: freezeAt, speed: SlowSpeed);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        float fallbackStart = host.FrozeAtRealtime + StallSeconds;
        string revealed = string.Empty;
        bool atSpeed = !float.IsNaN(fallbackStart) && OnBeat(RevealClip(beats, RowSlots[1]), RowBeats[1]);
        for (int i = 2; i < RowSlots.Length; i++)
        {
            float at = RevealRealtime(beats, RowSlots[i]);
            revealed += " " + at.ToString("0.000");
            atSpeed &= WithinFrames(at, fallbackStart + (RowBeats[i] - freezeAt) / SlowSpeed, 2);
        }
        check(atSpeed && SameCueKinds(fullReport, host) && host.Handoffs.Count == 1
                && WithinFrames(host.Handoffs[0].Realtime, fallbackStart + (BodyFadeEnd - freezeAt) / SlowSpeed, 2),
            "S6d: at 0.8 a clip frozen at 2.5 s must hold the report clock for 0.5 s of realtime and then run it at 0.8 of "
                + "realtime: CONTRACT plays on its clip beat, DEATHS, QUOTA, GRADE and the hand-off their beat's distance from "
                + $"the freeze over 0.8 after the fallback starts ({fallbackStart:0.000} s), with every cue; reveals at{revealed} s, "
                + $"cues {DescribeCues(host)}.");
    }

    // With no trigger the clock starts at 0 where the intro wait gives up and runs at the report's speed from there.
    private static void SlowIntroTimeoutRunsAtTheSpeed(Action<bool, string> check, SequenceHost fullReport)
    {
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, triggerStep: SequenceHost.Never, speed: SlowSpeed);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;

        int prepared = FindBeat(beats, HudRoundEndBeat.Value, RowSlots[0]);
        float introStart = prepared >= 0 ? beats[prepared].Realtime : float.NaN;
        float clockStart = RevealRealtime(beats, RowSlots[0]) - RowBeats[0] / SlowSpeed;
        bool atSpeed = clockStart >= introStart + IntroTimeoutSeconds - ClockSlack
            && clockStart < introStart + IntroTimeoutSeconds + 2 * Frame;
        string revealed = string.Empty;
        for (int i = 0; i < RowSlots.Length; i++)
        {
            float at = RevealRealtime(beats, RowSlots[i]) - clockStart;
            revealed += " " + at.ToString("0.000");
            atSpeed &= WithinFrames(at, RowBeats[i] / SlowSpeed, 1);
        }
        float handoff = host.Handoffs.Count == 1 ? host.Handoffs[0].Realtime - clockStart : float.NaN;
        check(atSpeed && SameCueKinds(fullReport, host)
                && handoff >= BodyFadeEnd / SlowSpeed - ClockSlack && handoff < BodyFadeEnd / SlowSpeed + 2 * Frame,
            "S6d: at 0.8 with no trigger the report must wait out its 3 s intro and then land every cell and the hand-off at "
                + $"its beat / 0.8 of realtime from there; clock started {clockStart - introStart:0.000} s into the intro, "
                + $"reveals at{revealed} s, hand-off at {handoff:0.000} s.");
    }

    // A challenge file's stats clip runs on to EndgameStatsChallenge.anim's m_StopTime, past the standard clip's
    // 11.65 s end; the report still hands off at the body fade's end.
    private static void ChallengeClipHandsOffAtTheBodyFade(Action<bool, string> check)
    {
        const float challengeClipEnd = 16.8f;
        string got = string.Empty;
        bool atBodyFade = true;
        foreach (float speed in new[] { 1f, SlowSpeed })
        {
            using var fixture = new SequenceFixture();
            var host = new SequenceHost(fixture.Trace, freezeAt: challengeClipEnd, speed: speed);
            using var sequence = fixture.Sequence(host, preview: false);
            sequence.Drain();
            bool once = host.Handoffs.Count == 1;
            float clip = once ? host.Handoffs[0].Clip : float.NaN;
            float realtime = once ? host.Handoffs[0].Realtime - ClipStartRealtime : float.NaN;
            got += $" {clip:0.000} clip s after {realtime:0.000} s at {speed};";
            atBodyFade &= HandsOffAfterTheBodyFade(host) && OnBeat(clip, BodyFadeEnd) && OnBeat(realtime, BodyFadeEnd / speed);
        }
        check(atBodyFade,
            "S6e: a challenge file's clip, running on to 16.8 s, must hand off once at the body fade's end (8.6833 clip s, "
                + "8.6833 / speed s of realtime), not at 11.65 or 16.8 s, at speeds 1 and 0.8; got" + got);
    }

    // The animator reads the finished clip (11.65 s) when a report applies after the stats clip has ended; at 0.8 it
    // settles every cell and hands off at once, as the same report does at speed 1 past the body fade.
    private static void SlowReportAfterTheClipEndedSettlesEverything(Action<bool, string> check)
    {
        const float clipEnd = 11.65f;
        using var fixture = new SequenceFixture();
        var host = new SequenceHost(fixture.Trace, startClip: clipEnd, speed: SlowSpeed);
        using var sequence = fixture.Sequence(host, preview: false);
        sequence.Drain();
        List<SequenceBeat> beats = fixture.Trace.Beats;
        string[] settled = Settled(fixture);

        bool allSettled = SameSlots(RevealOrder(beats), RowSlots);
        foreach (int slot in RowSlots)
            allSettled &= SettlesSilently(beats, slot, settled[slot]);
        check(allSettled && host.Cues.Count == 0 && HandsOffAfterTheBodyFade(host)
                && host.Handoffs[0].Step == beats[FindBeat(beats, HudRoundEndBeat.Reveal, RowSlots[0])].Step
                && !fixture.Source.Current.Revealing,
            "S6g: at 0.8 a report applied after the stats clip has ended (11.65 s) must settle every cell silently in order, "
                + "make no sound and hand off once, in the frame it settles; got " + DescribeCues(host) + ".");
    }

    // [HUD] Report Speed ships a default inside its range, 0.7 to 1 (the stock speed), and the value a report reads is
    // clamped to that range.
    private static void ReportSpeedKeyRange(Action<bool, string> check)
    {
        float min = ContractPerformanceReportUi.MinReportSpeed, max = ContractPerformanceReportUi.MaxReportSpeed;
        float shipped = ContractPerformanceReportUi.DefaultReportSpeed;
        check(min == 0.7f && max == 1f, $"S6f: Report Speed must range 0.7 to 1 (the stock speed), got {min} to {max}.");
        check(shipped == 0.8f && shipped >= min && shipped <= max,
            $"S6f: Report Speed must default to 0.8, inside its range, got {shipped}.");
        check(ContractPerformanceReportUi.ClampReportSpeed(float.NaN) == 1f
                && ContractPerformanceReportUi.ClampReportSpeed(0.1f) == 0.7f
                && ContractPerformanceReportUi.ClampReportSpeed(0.5f) == 0.7f
                && ContractPerformanceReportUi.ClampReportSpeed(2f) == 1f
                && ContractPerformanceReportUi.ClampReportSpeed(0.75f) == 0.75f,
            "S6f: a NaN or high Report Speed must play at the stock speed (1), a low one at 0.7, and one in range as set.");
    }

    // The report's hold on the endgame stats animator's speed, on stub animators: a release gives back the speed the
    // hold found, and only to an animator that is alive and still has the speed the hold wrote.
    private static void EndgameStatsSpeedHoldGivesBackTheFoundSpeed(Action<bool, string> check)
    {
        var hold = new EndgameStatsSpeedHold();
        var animator = new UnityEngine.Animator();
        bool wrote = hold.Hold(animator, SlowSpeed, out float found);
        float held = animator.speed;
        bool released = hold.Release(out bool gaveBack);
        check(wrote && found == 1f && held == SlowSpeed && released && gaveBack && animator.speed == 1f,
            $"S6h1: a hold at 0.8 must write 0.8, and its release give back 1 and return true; wrote {wrote}, found {found}, "
                + $"held {held}, released {released}, gave back {gaveBack}, now {animator.speed}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator { speed = 0.9f };
        hold.Hold(animator, SlowSpeed, out found);
        held = animator.speed;
        hold.Release(out gaveBack);
        check(found == 0.9f && held == SlowSpeed && gaveBack && animator.speed == 0.9f,
            $"S6h2: an animator found at 0.9 (another writer's speed) must be held at 0.8 and given back 0.9; found {found}, "
                + $"held {held}, now {animator.speed}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator { speed = 0.5f };
        bool freshReleased = hold.Release(out bool freshGaveBack);
        hold.Hold(animator, SlowSpeed, out _);
        hold.Release(out _);
        animator.speed = 0.5f;
        released = hold.Release(out gaveBack);
        check(!freshReleased && !freshGaveBack && !released && !gaveBack && animator.speed == 0.5f,
            $"S6h3: a release with no hold (a fresh one, or one already released) must write nothing and return false; "
                + $"fresh {freshReleased}, released again {released}, speed set to 0.5 now {animator.speed}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator();
        hold.Hold(animator, SlowSpeed, out _);
        hold.Hold(animator, SlowSpeed, out found);
        held = animator.speed;
        hold.Release(out gaveBack);
        check(found == 1f && held == SlowSpeed && gaveBack && animator.speed == 1f,
            $"S6h4: a second hold on the same animator (a retry) must find the original 1, not 0.8, and its release give "
                + $"back 1; found {found}, held {held}, now {animator.speed}.");

        hold = new EndgameStatsSpeedHold();
        var first = new UnityEngine.Animator();
        var second = new UnityEngine.Animator { speed = 0.9f };
        hold.Hold(first, SlowSpeed, out _);
        hold.Hold(second, SlowSpeed, out _);
        float firstAfterSecondHold = first.speed, secondHeld = second.speed;
        hold.Release(out gaveBack);
        check(firstAfterSecondHold == 1f && secondHeld == SlowSpeed && gaveBack && second.speed == 0.9f && first.speed == 1f,
            $"S6h5: a hold on a new animator must give the first one back its 1, and the release later give the second its "
                + $"0.9; first {firstAfterSecondHold} then {first.speed}, second held {secondHeld} then {second.speed}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator { speed = 0.5f };
        wrote = hold.Hold(animator, 1f, out _);
        held = animator.speed;
        released = hold.Release(out gaveBack);
        bool noAnimator = !hold.Hold(null, SlowSpeed, out _) && !hold.Release(out _);
        var earlier = new UnityEngine.Animator();
        hold.Hold(earlier, SlowSpeed, out _);
        bool stockHoldWrote = hold.Hold(earlier, 1f, out _);
        check(!wrote && held == 0.5f && !released && !gaveBack && animator.speed == 0.5f && noAnimator
                && !stockHoldWrote && earlier.speed == 1f && !hold.Release(out _),
            $"S6h6: at speed 1 (or with no animator) a hold must write and record nothing, so its release writes nothing "
                + $"and returns false, and it must still give back an earlier slowed hold; wrote {wrote}, an animator at 0.5 "
                + $"now {animator.speed}, released {released}, no animator {noAnimator}, earlier {earlier.speed}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator();
        hold.Hold(animator, SlowSpeed, out _);
        animator.speed = 0.6f;
        released = hold.Release(out gaveBack);
        bool releasedAgain = hold.Release(out _);
        check(released && !gaveBack && animator.speed == 0.6f && !releasedAgain,
            $"S6h7: a speed another writer set after the hold (0.8 -> 0.6) must stay, and the release clear the hold; "
                + $"released {released}, gave back {gaveBack}, now {animator.speed}, released again {releasedAgain}.");

        hold = new EndgameStatsSpeedHold();
        animator = new UnityEngine.Animator();
        hold.Hold(animator, SlowSpeed, out _);
        UnityEngine.Object.DestroyImmediate(animator);
        released = hold.Release(out gaveBack);
        releasedAgain = hold.Release(out _);
        check(released && !gaveBack && animator.speed == SlowSpeed && !releasedAgain,
            $"S6h8: a destroyed animator must get no write, and the release clear the hold; released {released}, "
                + $"gave back {gaveBack}, speed {animator.speed}, released again {releasedAgain}.");
    }

    // GRADE's pop-on (its Reveal to its first flicker), flicker (to its Confirm) and flash (to the End after it), in
    // realtime: each takes its speed-1 length over speed, rounded up to a frame.
    private static bool GradeTweensTake(List<SequenceBeat> beats, float speed, out string got)
    {
        int grade = RowSlots[4];
        int reveal = FindBeat(beats, HudRoundEndBeat.Reveal, grade);
        int flicker = reveal < 0 ? -1 : FindBeat(beats, HudRoundEndBeat.Value, grade, reveal + 1);
        int confirm = FindBeat(beats, HudRoundEndBeat.Confirm, grade);
        int end = FindBeat(beats, HudRoundEndBeat.End, -1);
        if (flicker < 0 || confirm < 0 || end < 0)
        {
            got = "no GRADE reveal, flicker, Confirm or End";
            return false;
        }

        float popOn = beats[flicker].Realtime - beats[reveal].Realtime;
        float flickers = beats[confirm].Realtime - beats[flicker].Realtime;
        float flash = beats[end].Realtime - beats[confirm].Realtime;
        got = $"{popOn:0.0000}/{flickers:0.0000}/{flash:0.0000} s";
        return OnBeat(popOn, RevealSeconds / speed) && OnBeat(flickers, GradeFlickerSeconds / speed)
            && OnBeat(flash, ConfirmFlashSeconds / speed);
    }

    // The settled text of each meter slot: the published footer values for 0-3, the grade for 5.
    private static string[] Settled(SequenceFixture fixture)
    {
        var settled = new string[6];
        for (int slot = 0; slot < fixture.Source.Current.FooterCells.Count && slot < 5; slot++)
            settled[slot] = fixture.Source.Current.FooterCells[slot].Value;
        settled[5] = fixture.Source.Current.EffectiveGrade;
        return settled;
    }

    private static bool OnBeat(float at, float beat) => at >= beat - ClockSlack && at < beat + Frame + ClockSlack;

    private static bool RevealsInOrder(List<SequenceBeat> beats, int[] slots)
    {
        int next = 0;
        if (!TakeBeat(beats, ref next, HudRoundEndBeat.Begin, -1))
            return false;
        foreach (int slot in slots)
        {
            if (!TakeBeat(beats, ref next, HudRoundEndBeat.Value, slot))
                return false;
        }
        foreach (int slot in slots)
        {
            if (!TakeBeat(beats, ref next, HudRoundEndBeat.Reveal, slot))
                return false;
            int firstValue = next;
            while (next < beats.Count && beats[next].Kind == HudRoundEndBeat.Value && beats[next].Slot == slot)
                next++;
            if (next == firstValue || !TakeBeat(beats, ref next, HudRoundEndBeat.Confirm, slot))
                return false;
        }
        return TakeBeat(beats, ref next, HudRoundEndBeat.End, -1) && next == beats.Count;
    }

    private static bool TakeBeat(List<SequenceBeat> beats, ref int next, HudRoundEndBeat kind, int slot)
    {
        if (next >= beats.Count || beats[next].Kind != kind || beats[next].Slot != slot)
            return false;
        next++;
        return true;
    }

    private static int FindBeat(List<SequenceBeat> beats, HudRoundEndBeat kind, int slot, int from = 0)
    {
        for (int i = from; i < beats.Count; i++)
        {
            if (beats[i].Kind == kind && beats[i].Slot == slot)
                return i;
        }
        return -1;
    }

    private static float RevealClip(List<SequenceBeat> beats, int slot)
    {
        int index = FindBeat(beats, HudRoundEndBeat.Reveal, slot);
        return index < 0 ? float.NaN : beats[index].Clip;
    }

    private static float RevealRealtime(List<SequenceBeat> beats, int slot)
    {
        int index = FindBeat(beats, HudRoundEndBeat.Reveal, slot);
        return index < 0 ? float.NaN : beats[index].Realtime;
    }

    private static float ConfirmClip(List<SequenceBeat> beats, int slot)
    {
        int index = FindBeat(beats, HudRoundEndBeat.Confirm, slot);
        return index < 0 ? float.NaN : beats[index].Clip;
    }

    private static float ConfirmRealtime(List<SequenceBeat> beats, int slot)
    {
        int index = FindBeat(beats, HudRoundEndBeat.Confirm, slot);
        return index < 0 ? float.NaN : beats[index].Realtime;
    }

    // #1684 S8: clip seconds from the first to the last frame a slot's value changes between its Reveal and its
    // Confirm, each value compared with the one before it (the first with the slot's starting text); NaN when it never
    // reveals or never changes.
    private static float ValueChangeSpread(List<SequenceBeat> beats, int slot)
    {
        int reveal = FindBeat(beats, HudRoundEndBeat.Reveal, slot);
        if (reveal < 0)
            return float.NaN;

        string previous = null;
        for (int i = 0; i < reveal; i++)
        {
            if (beats[i].Kind == HudRoundEndBeat.Value && beats[i].Slot == slot)
                previous = beats[i].Value;
        }

        float first = float.NaN, last = float.NaN;
        for (int i = reveal + 1; i < beats.Count; i++)
        {
            SequenceBeat beat = beats[i];
            if (beat.Slot != slot)
                continue;
            if (beat.Kind == HudRoundEndBeat.Confirm)
                break;
            if (beat.Kind != HudRoundEndBeat.Value || beat.Value == previous)
                continue;
            if (float.IsNaN(first))
                first = beat.Clip;
            last = beat.Clip;
            previous = beat.Value;
        }
        return last - first;
    }

    // At most `frames` whole frames (and float slack) from the expected time, either side.
    private static bool WithinFrames(float at, float expected, int frames) =>
        Math.Abs(at - expected) <= frames * Frame + ClockSlack;

    private static int FirstBeatOrder(List<SequenceBeat> beats, HudRoundEndBeat kind, int slot)
    {
        int index = FindBeat(beats, kind, slot);
        return index < 0 ? -1 : beats[index].Order;
    }

    private static int LastBeatOrder(List<SequenceBeat> beats, HudRoundEndBeat kind, int slot)
    {
        for (int i = beats.Count - 1; i >= 0; i--)
        {
            if (beats[i].Kind == kind && beats[i].Slot == slot)
                return beats[i].Order;
        }
        return int.MaxValue;
    }

    private static List<int> RevealOrder(List<SequenceBeat> beats)
    {
        var slots = new List<int>();
        foreach (SequenceBeat beat in beats)
        {
            if (beat.Kind == HudRoundEndBeat.Reveal)
                slots.Add(beat.Slot);
        }
        return slots;
    }

    private static bool SameSlots(List<int> actual, int[] expected)
    {
        if (actual.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }

    private static bool AllBefore(List<SequenceBeat> beats, SequenceHost host, float clip)
    {
        foreach (SequenceBeat beat in beats)
        {
            if (beat.Clip >= clip)
                return false;
        }
        foreach (SequenceCue cue in host.Cues)
        {
            if (cue.Clip >= clip)
                return false;
        }
        foreach (SequenceMark footer in host.FooterShows)
        {
            if (footer.Clip >= clip)
                return false;
        }
        return true;
    }

    private static bool CountsUpTo(List<SequenceBeat> beats, int slot, string settled)
    {
        bool revealed = false;
        int frames = 0;
        string first = null, last = null;
        bool intermediate = false;
        foreach (SequenceBeat beat in beats)
        {
            if (beat.Slot != slot)
                continue;
            if (beat.Kind == HudRoundEndBeat.Reveal)
                revealed = true;
            else if (revealed && beat.Kind == HudRoundEndBeat.Value)
            {
                if (frames++ == 0)
                    first = beat.Value;
                else if (beat.Value != first && beat.Value != settled)
                    intermediate = true;
                last = beat.Value;
            }
            else if (revealed && beat.Kind == HudRoundEndBeat.Confirm)
                return frames > 1 && first != settled && intermediate && last == settled;
        }
        return false;
    }

    // Exactly one value between the slot's Reveal and its Confirm, and it is the settled one.
    private static bool SetsAtOnce(List<SequenceBeat> beats, int slot, string settled)
    {
        int reveal = FindBeat(beats, HudRoundEndBeat.Reveal, slot);
        if (reveal < 0)
            return false;
        int values = 0;
        for (int i = reveal + 1; i < beats.Count; i++)
        {
            SequenceBeat beat = beats[i];
            if (beat.Slot != slot)
                continue;
            if (beat.Kind == HudRoundEndBeat.Confirm)
                return values == 1;
            if (beat.Kind == HudRoundEndBeat.Value && (beat.Value != settled || ++values > 1))
                return false;
        }
        return false;
    }

    // A late cell: one Reveal, then its settled value once, and never a flash.
    private static bool SettlesSilently(List<SequenceBeat> beats, int slot, string settled)
    {
        int reveal = FindBeat(beats, HudRoundEndBeat.Reveal, slot);
        if (reveal < 0)
            return false;
        int values = 0;
        for (int i = reveal + 1; i < beats.Count; i++)
        {
            SequenceBeat beat = beats[i];
            if (beat.Slot != slot)
                continue;
            if (beat.Kind != HudRoundEndBeat.Value || beat.Value != settled)
                return false;
            values++;
        }
        return values == 1;
    }

    private static bool CuesAre(SequenceHost host, params PerformanceReportCue[] expected)
    {
        if (host.Cues.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (host.Cues[i].Cue != expected[i])
                return false;
        }
        return true;
    }

    // Each Reveal cue sounds on its own cell's beat, in row order.
    private static bool RevealCuesOnBeats(SequenceHost host)
    {
        int next = 0;
        foreach (SequenceCue cue in host.Cues)
        {
            if (cue.Cue != PerformanceReportCue.Reveal)
                continue;
            if (next >= RowBeats.Length || !OnBeat(cue.Clip, RowBeats[next++]))
                return false;
        }
        return next == RowBeats.Length;
    }

    private static string DescribeCues(SequenceHost host)
    {
        var parts = new List<string>();
        foreach (SequenceCue cue in host.Cues)
            parts.Add(cue.Cue + "@" + cue.Clip.ToString("0.000"));
        return "[" + string.Join(", ", parts) + "]";
    }

    private static bool SameBeats(List<SequenceBeat> left, List<SequenceBeat> right, int rightStart = 0)
    {
        if (left.Count != right.Count - rightStart)
            return false;
        for (int i = 0; i < left.Count; i++)
        {
            SequenceBeat a = left[i], b = right[rightStart + i];
            if (a.Kind != b.Kind || a.Slot != b.Slot || a.Value != b.Value)
                return false;
        }
        return true;
    }

    private static bool SameSchedule(SequenceHost left, SequenceHost right) =>
        left.Steps == right.Steps && SameCuesAndFooter(left, right);

    // The same cues at the same clip times, and the footer at the same clip times.
    private static bool SameCuesAndFooter(SequenceHost left, SequenceHost right)
    {
        if (!SameCueKinds(left, right) || left.FooterShows.Count != right.FooterShows.Count)
            return false;
        for (int i = 0; i < left.Cues.Count; i++)
        {
            if (left.Cues[i].Clip != right.Cues[i].Clip)
                return false;
        }
        for (int i = 0; i < left.FooterShows.Count; i++)
        {
            if (left.FooterShows[i].Clip != right.FooterShows[i].Clip)
                return false;
        }
        return true;
    }

    private static bool SameCueKinds(SequenceHost left, SequenceHost right)
    {
        if (left.Cues.Count != right.Cues.Count)
            return false;
        for (int i = 0; i < left.Cues.Count; i++)
        {
            if (left.Cues[i].Cue != right.Cues[i].Cue)
                return false;
        }
        return true;
    }

    private static bool HandsOffAfterTheBodyFade(SequenceHost host)
    {
        if (host.Handoffs.Count != 1 || host.Trace.Count(HudRoundEndBeat.End) != 1)
            return false;
        SequenceBeat end = host.Trace.Beats[host.Trace.Beats.Count - 1];
        SequenceHandoff handoff = host.Handoffs[0];
        return end.Kind == HudRoundEndBeat.End && handoff.Order > end.Order && handoff.Clip >= BodyFadeEnd - ClockSlack;
    }

    private sealed class SequenceFixture : IDisposable
    {
        internal readonly HUDManager Hud;
        internal readonly ContractPerformanceReportData Report;
        internal readonly ContractRoundEndThemeBinding Binding;
        internal readonly HudRoundEndVanillaSource Source;
        internal readonly SequenceTrace Trace = new SequenceTrace();
        private readonly List<ContractPerformanceReportBox> _boxes;

        // failedRound: CONTRACT FAILURE, the quota unchanged and an F grade.
        internal SequenceFixture(bool failedRound = false)
        {
            Reset();
            Hud = MakeHud();
            HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
                .With(HudSurface.RoundReport, new RoundEndViewRenderer()));
            ContractRoundEndThemeBinding.RegisterOwnership();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Binding = new ContractRoundEndThemeBinding(null);
            Source = (HudRoundEndVanillaSource)Binding.Report.Source;
            Source.Beat += Trace.RecordBeat;
            Binding.Subscribe();
            Binding.OnFillEndGameStats(Hud.endgameStatsAnimator.transform, null, true);
            Report = MakeReport();
            if (failedRound)
            {
                Report.Completed = false;
                Report.Directive = PerformanceReportCells.Contract(hasContract: true, completed: false);
                Report.RevisedQuota = PerformanceReportCells.Quota(600, 600);
                Report.GradeOverride = "F";
            }
            _boxes = BuildBoxes(Report);
            Binding.PublishReport(Report, Report.Title, null, _boxes);
        }

        internal SequenceStepper Sequence(SequenceHost host, bool preview) => new SequenceStepper(host,
            ContractPerformanceReportUi.RunReportSequence(
                host, new FooterRecordingCells(new PerformanceReportPrefabCells(Binding, _boxes), host), preview));

        internal SequenceStepper Sequence(SequenceHost host, IPerformanceReportStockRows stockRows) => new SequenceStepper(host,
            ContractPerformanceReportUi.RunReportSequence(
                host, new FooterRecordingCells(new PerformanceReportPrefabCells(Binding, _boxes), host), preview: false, stockRows));

        public void Dispose()
        {
            Source.Beat -= Trace.RecordBeat;
            Binding.Unsubscribe();
            Reset();
        }
    }

    private readonly struct SequenceBeat
    {
        internal readonly HudRoundEndBeat Kind;
        internal readonly int Slot, Order, Step;
        internal readonly string Value;
        internal readonly float Clip, Realtime;
        internal SequenceBeat(HudRoundEndBeat kind, int slot, string value, int order, int step, float clip, float realtime)
        {
            Kind = kind;
            Slot = slot;
            Value = value;
            Order = order;
            Step = step;
            Clip = clip;
            Realtime = realtime;
        }
    }

    private sealed class SequenceTrace
    {
        internal readonly List<SequenceBeat> Beats = new List<SequenceBeat>();
        private int _order;
        // The step, the report's clip and the realtime of the host stepping now; a beat outside a step keeps the last.
        internal int Step;
        internal float Clip;
        internal float Realtime;
        internal int NextOrder() => _order++;
        internal void RecordBeat(HudRoundEndBeat kind, int slot, string value) =>
            Beats.Add(new SequenceBeat(kind, slot, value, NextOrder(), Step, Clip, Realtime));
        internal int Count(HudRoundEndBeat kind)
        {
            int count = 0;
            foreach (SequenceBeat beat in Beats)
            {
                if (beat.Kind == kind)
                    count++;
            }
            return count;
        }
    }

    private readonly struct SequenceCue
    {
        internal readonly PerformanceReportCue Cue;
        internal readonly float Clip, Realtime;
        internal SequenceCue(PerformanceReportCue cue, float clip, float realtime)
        {
            Cue = cue;
            Clip = clip;
            Realtime = realtime;
        }
    }

    private readonly struct SequenceMark
    {
        internal readonly int Order;
        internal readonly float Clip, Realtime;
        internal SequenceMark(int order, float clip, float realtime)
        {
            Order = order;
            Clip = clip;
            Realtime = realtime;
        }
    }

    private readonly struct SequenceHandoff
    {
        internal readonly int Order, Step;
        internal readonly float Clip, Realtime;
        internal SequenceHandoff(int order, int step, float clip, float realtime)
        {
            Order = order;
            Step = step;
            Clip = clip;
            Realtime = realtime;
        }
    }

    // #1684 S5: the game one report runs in, one 60 Hz frame per step (realtime is the step count times a frame). The
    // last round's trigger came before this report's epoch began (FillEndGameStats). The endgame animator reads that
    // round's finished clip until this report's stats trigger, set on triggerStep (0: before the report's first step;
    // Never: not at all), has been taken. It is taken as the preview's end-of-frame trigger is, the later case: by the
    // next step's animator update, after that step's report has read. From the step after that its clip runs from
    // startClip, Speed clip seconds per realtime second, frozen once it reaches freezeAt. The animator plays at the
    // report's speed and is read as Unity reports it, as native row S6n1 measured: normalizedTime over the stats clip's
    // length, and a state length of that clip length over the speed. The production TryStockClipSeconds turns that back
    // into clip seconds and the production EndgameStatsTriggerEpoch into the reading.
    private sealed class SequenceHost : IPerformanceReportSequenceHost
    {
        internal const int Never = -1;
        // The standard EndgameStats clip's length; the host's animator reads every clip against it.
        private const float StatsClipLength = 11.65f;
        // The last round's finished EndgameStats clip: past its end and every beat.
        private const float StaleClip = 12f;
        internal readonly SequenceTrace Trace;
        internal readonly List<SequenceCue> Cues = new List<SequenceCue>();
        internal readonly List<SequenceHandoff> Handoffs = new List<SequenceHandoff>();
        internal readonly List<SequenceMark> FooterShows = new List<SequenceMark>();
        internal int Steps;
        internal int Opens;
        // The realtime the report's clip first read freezeAt; NaN until then.
        internal float FrozeAtRealtime = float.NaN;
        private readonly EndgameStatsTriggerEpoch _epoch = new EndgameStatsTriggerEpoch();
        private readonly float _startClip;
        private readonly int _triggerStep;
        private readonly float _freezeAt;
        internal SequenceHost(
            SequenceTrace trace, float startClip = 0f, int triggerStep = 0, float freezeAt = float.PositiveInfinity,
            float speed = 1f)
        {
            Trace = trace;
            _startClip = startClip;
            _triggerStep = triggerStep;
            _freezeAt = freezeAt;
            Speed = speed;
            _epoch.NoteTrigger(-2);
            _epoch.BeginEpoch();
            if (triggerStep == 0)
                _epoch.NoteTrigger(0);
        }
        // The clip this report's trigger started, once the animator has taken it (in the step after it was set, after
        // the report's read); NaN before. The second step after the trigger reads the start.
        internal float TriggeredClip => _triggerStep == Never || Steps <= _triggerStep + 1
            ? float.NaN
            : Math.Min(_startClip + (Steps - _triggerStep - 2) * Frame * Speed, _freezeAt);
        public float UnscaledDeltaTime => Frame;
        public float Realtime => Steps * Frame;
        public float Speed { get; }
        public EndgameStatsReading ReadEndgameStats()
        {
            float stock = float.IsNaN(TriggeredClip) ? StaleClip : TriggeredClip;
            bool readable = ContractPerformanceReportUi.TryStockClipSeconds(
                stock / StatsClipLength, StatsClipLength / Speed, Speed, out float clip);
            return _epoch.Read(frame: Steps, hasAnimator: true, clipReadable: readable, clipSeconds: clip);
        }
        public void OpenReport() => Opens++;
        public void Engaged() { }
        public void Play(PerformanceReportCue cue) => Cues.Add(new SequenceCue(cue, TriggeredClip, Realtime));
        public void HandOff() => Handoffs.Add(new SequenceHandoff(Trace.NextOrder(), Steps, TriggeredClip, Realtime));
        internal void FooterShown() => FooterShows.Add(new SequenceMark(Trace.NextOrder(), TriggeredClip, Realtime));
        // A step's start, before the sequence runs in it: the trigger is stamped with its step.
        internal void BeginStep()
        {
            if (Steps == _triggerStep)
                _epoch.NoteTrigger(Steps);
            if (float.IsNaN(FrozeAtRealtime) && TriggeredClip >= _freezeAt)
                FrozeAtRealtime = Realtime;
        }
    }

    // The prefab tiles have no footer field, so their ShowFooter does nothing; this records when the sequence calls it.
    private sealed class FooterRecordingCells : IPerformanceReportCells
    {
        private readonly IPerformanceReportCells _inner;
        private readonly SequenceHost _host;
        internal FooterRecordingCells(IPerformanceReportCells inner, SequenceHost host)
        {
            _inner = inner;
            _host = host;
        }
        public int Count => _inner.Count;
        public ContractPerformanceReportBox Box(int index) => _inner.Box(index);
        public void Begin() => _inner.Begin();
        public void Prepare(int index, string value) => _inner.Prepare(index, value);
        public bool Reveal(int index) => _inner.Reveal(index);
        public void Fade(int index, float alpha) => _inner.Fade(index, alpha);
        public void Activate(int index) => _inner.Activate(index);
        public void SetValue(int index, string value) => _inner.SetValue(index, value);
        public void Scan(int index, float progress, int direction) => _inner.Scan(index, progress, direction);
        public void ShowDirection(int index, bool shown) => _inner.ShowDirection(index, shown);
        public bool Confirm(int index, bool strong) => _inner.Confirm(index, strong);
        public void Flash(int index, float pulse, bool strong) => _inner.Flash(index, pulse, strong);
        public void Deactivate(int index) => _inner.Deactivate(index);
        public void ShowFooter()
        {
            _host.FooterShown();
            _inner.ShowFooter();
        }
        public void End() => _inner.End();
    }

    // Unity steps nested IEnumerators and waits before resuming their parents. Count only yielded frames, and move the
    // host's game one frame per step.
    private sealed class SequenceStepper : IDisposable
    {
        private readonly SequenceHost _host;
        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();
        internal SequenceStepper(SequenceHost host, IEnumerator sequence)
        {
            _host = host;
            _stack.Push(sequence);
        }
        internal bool Step()
        {
            if (_stack.Count == 0)
                return false;
            if (++_host.Steps > 2048)
                throw new InvalidOperationException("H3-C17..C29: the report sequence exceeded 2048 steps.");
            _host.BeginStep();
            _host.Trace.Step = _host.Steps;
            _host.Trace.Clip = _host.TriggeredClip;
            _host.Trace.Realtime = _host.Realtime;
            int transitions = 0;
            while (_stack.Count > 0)
            {
                if (++transitions > 2048)
                    throw new InvalidOperationException("H3-C17..C29: the report sequence did not yield a frame.");
                IEnumerator current = _stack.Peek();
                if (!current.MoveNext())
                {
                    _stack.Pop();
                    (current as IDisposable)?.Dispose();
                    continue;
                }
                if (current.Current is IEnumerator nested)
                    _stack.Push(nested);
                else if (current.Current == null)
                    return true;
                else
                    throw new InvalidOperationException("H3-C17..C29: unsupported report yield: " + current.Current.GetType().Name);
            }
            return false;
        }
        internal void Drain()
        {
            while (Step()) { }
        }
        public void Dispose()
        {
            while (_stack.Count > 0)
                (_stack.Pop() as IDisposable)?.Dispose();
        }
    }
}
