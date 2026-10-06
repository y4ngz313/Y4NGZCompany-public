using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// #1195/#1343: the card's OPTIONAL section - phases, recovered hold/fade/collapse, late-join rule,
// the stacking order beside the #883 power-fault row, and the row feed the #1196 cues run on -
// driven through the production publication and section policy without Unity.
internal static class SideCardChecks
{
    private static SideObjectiveSnapshot Radios(int count, bool completed = false, bool claimed = false)
        => new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory, "Radios",
            count, 3, completed, claimed, revealed: true);

    private static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;

    /// <summary>The HUD's feed: the section and its cue tracker see Contract S once per revision.</summary>
    private sealed class Card
    {
        internal readonly SideObjectivePublication Publication = new SideObjectivePublication();
        internal readonly ContractHudSideSection Section = new ContractHudSideSection();
        internal readonly ContractHudRowFeedbackTracker Cues = new ContractHudRowFeedbackTracker();
        private int _revision = int.MinValue;

        internal void Publish(in SideObjectiveSnapshot snapshot, float now)
        {
            Publication.Apply(snapshot);
            if (Publication.Revision == _revision)
                return;
            _revision = Publication.Revision;
            Section.Observe(Publication.Phase, Publication.Title, Publication.Row, now);
            Cues.Observe(Section.CueRows, now, seedOnly: false);
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        // Hidden: nothing drawn, no height, and nothing for the per-frame tick to do.
        var card = new Card();
        card.Publish(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Radios", 0, 3, false, false, revealed: false), 1f);
        check(card.Section.Stage == ContractHudSideStage.Hidden && !card.Section.Reserved && !card.Section.Active
                && !card.Section.HoldsCard && card.Section.CueRows.Count == 0,
            "before the crew's first sighting the section reserves no height, holds no card and has nothing to tick");

        // Reveal: header payload and one card row; the cue tracker still seeds its first row.
        card.Publish(Radios(0), 10f);
        check(card.Section.Stage == ContractHudSideStage.Shown && card.Section.Reserved && card.Section.HoldsCard
                && !card.Section.Dimmed,
            "the reveal shows the section and lets it open a card with no contract");
        check(ContractHudSideSection.Header(card.Section.Title) == "OPTIONAL \u00B7 GRAND ARMORY"
                && ContractHudSideSection.Header("TRIAL") == "OPTIONAL \u00B7 TRIAL"
                && ContractHudSideSection.Header("") == "OPTIONAL",
            "the optional header uppercases a known payload and omits the separator when empty");
        check(card.Section.Row.Text == "Tune the frequencies" && card.Section.Row.Total == 3
                && ContractHudRowFeedback.ShowsCounter(card.Section.Row),
            "Progress is a counted action row, carrying the n/m counter the roll cue animates");
        check(card.Cues.Count == 1 && card.Cues[0].Key == SideObjectivePolicy.ProgressKey
                && card.Cues[0].Cue == ContractHudRowCue.None,
            "the tracker seeds the first row without a progress cue; reveal sweep is explicit");

        // Progress, then a fall: both cue, and the card shows the published count.
        card.Publish(Radios(1), 11f);
        check(card.Cues[0].Cue == ContractHudRowCue.Progress && card.Cues[0].RollDirection == 1
                && card.Section.Row.Complete == 1,
            "a step done sweeps the side row and rolls its counter up");
        card.Publish(Radios(0), 12f);
        check(card.Section.Row.Complete == 0 && card.Cues[0].RollDirection == -1 && card.Cues[0].RollAt == 12f,
            "a step undone shows the lower count and rolls the counter down");

        // #880 exemption: the one-step shape the pins would hold complete reaches the side row as published.
        var single = new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Code", 1, 1, completed: false, rewardClaimed: false, revealed: true);
        var undone = new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Code", 0, 1, completed: false, rewardClaimed: false, revealed: true);
        var pinnedRows = new List<MoonContractObjective>();
        var pinnedKeys = new HashSet<string>(StringComparer.Ordinal);
        var pinCard = new Card();
        pinCard.Publish(single, 1f);
        pinnedRows.Add(pinCard.Publication.Row);
        ContractHudObjectivePresentation.PinCompletedActions(pinnedRows, pinnedKeys, null);
        pinCard.Publish(undone, 2f);
        pinnedRows[0] = pinCard.Publication.Row;
        ContractHudObjectivePresentation.PinCompletedActions(pinnedRows, pinnedKeys, null);
        check(pinnedRows[0].IsComplete && !pinCard.Section.Row.IsComplete && pinCard.Section.Row.Complete == 0
                && !pinCard.Section.CueRows[0].IsComplete,
            "the #880 pins would hold a one-step side row complete; the section and its cues show it undone");

        // Claim step: a new row identity, still under the objective's name, still no cue on arrival.
        card.Publish(Radios(3, completed: true), 15f);
        check(card.Section.Stage == ContractHudSideStage.Shown && card.Section.Row.Text == "Open the case"
                && !ContractHudRowFeedback.ShowsCounter(card.Section.Row)
                && ContractHudSideSection.Header(card.Section.Title) == "OPTIONAL \u00B7 GRAND ARMORY",
            "completion turns the row into the interior's claim verb under the same header, with no counter");
        check(card.Cues.Count == 1 && card.Cues[0].Key == SideObjectivePolicy.ClaimKey && card.Cues[0].Cue == ContractHudRowCue.None,
            "the progress row leaves the tracker and the claim row arrives without a cue");

        // Recovered: hold, dim, fade, collapse.
        check(ContractHudSideSection.RecoveredHoldSeconds >= 2f && ContractHudSideSection.RecoveredHoldSeconds <= 4f
                && ContractHudSideSection.RecoveredHoldSeconds == 3f && ContractHudSideSection.FadeSeconds == .35f,
            "Reward recovered holds for 3 s, then fades for 0.35 s");
        card.Publish(Radios(3, completed: true, claimed: true), 20f);
        check(card.Section.Stage == ContractHudSideStage.Recovered && card.Section.Dimmed && card.Section.HoldsCard
                && card.Section.Row.Text == "Reward recovered" && card.Section.Row.IsComplete,
            "a claimed reward reads Reward recovered, dimmed, and still holds the card");
        check(!card.Section.Tick(22.99f) && card.Section.Stage == ContractHudSideStage.Recovered && Near(card.Section.Alpha(22.99f), 1f),
            "the recovered row holds at full strength for the whole hold");
        check(card.Section.Tick(23f) && card.Section.Stage == ContractHudSideStage.Fading && card.Section.Reserved
                && !card.Section.HoldsCard && Near(card.Section.Alpha(23f), 1f) && Near(card.Section.Alpha(23.175f), .5f),
            "after the hold it fades in place, still taking its height, and no longer holds a card open");
        check(!card.Section.Tick(23.3f) && card.Section.Stage == ContractHudSideStage.Fading,
            "the fade runs its full length");
        check(card.Section.Tick(23.35f) && card.Section.Stage == ContractHudSideStage.Collapsed && !card.Section.Reserved
                && !card.Section.Active && card.Section.CueRows.Count == 0 && Near(card.Section.Alpha(23.35f), 0f),
            "then it collapses: no height, no cue rows, nothing left to tick");
        check(!card.Section.Tick(1000f) && !card.Section.Reserved,
            "a collapsed section stays collapsed while the objective stays recovered");

        // A different objective after a collapse shows again (#1198 publishes through the same state).
        card.Publish(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Morse", 0, 1, false, false, revealed: true), 30f);
        check(card.Section.Stage == ContractHudSideStage.Shown && card.Section.Row.Text == "Decipher the morse code",
            "a new objective after a collapse opens the section again");

        // A skipped claim step still earns its hold: the card drew this objective.
        var skip = new Card();
        skip.Publish(Radios(2), 1f);
        skip.Publish(Radios(3, completed: true, claimed: true), 2f);
        check(skip.Section.Stage == ContractHudSideStage.Recovered,
            "progress straight to recovered still shows Reward recovered before the collapse");

        // Late join and reset: first observed recovered never shows.
        var late = new Card();
        late.Publish(Radios(3, completed: true, claimed: true), 5f);
        check(late.Section.Stage == ContractHudSideStage.Collapsed && !late.Section.Reserved && !late.Section.HoldsCard
                && late.Cues.Count == 0,
            "a late joiner whose first reading is already recovered never sees the section");
        check(!late.Section.Tick(8.5f) && !late.Section.Reserved,
            "and no hold timeline starts for it");
        var reset = new Card();
        reset.Publish(Radios(1), 1f);
        reset.Section.Reset();
        reset.Section.Observe(reset.Publication.Phase, reset.Publication.Title, reset.Publication.Row, 2f);
        check(reset.Section.Stage == ContractHudSideStage.Shown && reset.Section.Row.Complete == 1,
            "a card that hid and reset shows an objective still in progress again at its current count");
        reset.Publish(Radios(3, completed: true, claimed: true), 3f);
        reset.Section.Reset();
        reset.Section.Observe(reset.Publication.Phase, reset.Publication.Title, reset.Publication.Row, 4f);
        check(reset.Section.Stage == ContractHudSideStage.Collapsed,
            "a card that hid and reset during the recovered hold does not replay it");

        // Round reset and lobby change: the publication hides and the section follows.
        reset.Publish(Radios(1), 5f);
        reset.Publication.Reset();
        reset.Section.Observe(reset.Publication.Phase, reset.Publication.Title, reset.Publication.Row, 6f);
        check(reset.Section.Stage == ContractHudSideStage.Hidden && !reset.Section.Reserved && reset.Section.Title.Length == 0
                && reset.Section.CueRows.Count == 0,
            "a round reset hides the section and clears its title and row");

        // A hidden-to-visible reading with the same source key cues only on its first reveal.
        // Mutation candidate: remove the !seen guard from firstReveal and the second reveal wrongly cues.
        var reveal = new ContractHudSideRevealPolicy();
        var hiddenRadios = Radios(0).WithRevealed(false);
        check(!reveal.Observe(hiddenRadios, SideObjectivePhase.Hidden)
                && reveal.Observe(Radios(0), SideObjectivePhase.Progress)
                && !reveal.Observe(Radios(1), SideObjectivePhase.Progress)
                && !reveal.Observe(Radios(3, completed: true), SideObjectivePhase.ClaimReward),
            "only the actual first hidden-to-progress transition cues, not progress or phase switches");
        check(!reveal.Observe(hiddenRadios, SideObjectivePhase.Hidden)
                && !reveal.Observe(Radios(0), SideObjectivePhase.Progress),
            "hiding and reopening a previously revealed key cannot replay the reveal cue");
        var trial = new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial, "Radios", "Radios",
            0, 1, false, false, revealed: false);
        check(!reveal.Observe(trial, SideObjectivePhase.Hidden)
                && reveal.Observe(trial.WithRevealed(true), SideObjectivePhase.Progress),
            "the source participates in reveal identity, not just the entry or header");
        var hiddenMorse = new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Morse", 0, 1, false, false, revealed: false);
        check(!reveal.Observe(hiddenMorse, SideObjectivePhase.Hidden)
                && reveal.Observe(hiddenMorse.WithRevealed(true), SideObjectivePhase.Progress),
            "another entry under the same interior header has its own first reveal");
        var completedReveal = new ContractHudSideRevealPolicy();
        var hiddenComplete = Radios(3, completed: true).WithRevealed(false);
        check(!completedReveal.Observe(hiddenComplete, SideObjectivePhase.Hidden)
                && completedReveal.Observe(Radios(3, completed: true), SideObjectivePhase.ClaimReward)
                && !completedReveal.Observe(hiddenComplete, SideObjectivePhase.Hidden)
                && !completedReveal.Observe(Radios(3, completed: true), SideObjectivePhase.ClaimReward),
            "the first reveal directly into the claim step cues once for that key");
        var lateClaim = new ContractHudSideRevealPolicy();
        check(!lateClaim.Observe(Radios(3, completed: true), SideObjectivePhase.ClaimReward),
            "an already-completed claim step as the first reading is a silent late-join seed");
        var lateReveal = new ContractHudSideRevealPolicy();
        check(!lateReveal.Observe(Radios(1), SideObjectivePhase.Progress)
                && !lateReveal.Observe(hiddenRadios, SideObjectivePhase.Hidden)
                && !lateReveal.Observe(Radios(2), SideObjectivePhase.Progress),
            "an initial late-join seed and its later card reopen do not replay a reveal");
        check(!reveal.Observe(hiddenRadios, SideObjectivePhase.Hidden)
                && !reveal.Observe(Radios(0), SideObjectivePhase.Progress),
            "returning to a previously revealed key after another key still cannot replay its cue");
        check(!reveal.Observe(SideObjectiveSnapshot.None, SideObjectivePhase.Hidden)
                && !reveal.Observe(hiddenRadios, SideObjectivePhase.Hidden)
                && reveal.Observe(Radios(0), SideObjectivePhase.Progress),
            "a round reset clears key history so the same source key can reveal next round");

        var sweep = new ContractHudRowFeedbackTracker();
        check(!sweep.PlayRevealSweep(SideObjectivePolicy.ProgressKey, 10f),
            "a reveal sweep cannot fabricate a row the tracker has not seeded");
        sweep.Observe(pinCard.Section.CueRows, 12f, seedOnly: true);
        check(sweep.PlayRevealSweep(SideObjectivePolicy.ProgressKey, 12f)
                && sweep[0].Cue == ContractHudRowCue.Progress && sweep[0].SweepAt == 12f
                && sweep[0].RollAt == float.NegativeInfinity && sweep[0].WordAt == float.NegativeInfinity
                && sweep.ActiveUntil == 12f + ContractHudRowFeedback.SweepSeconds,
            "the explicit reveal cue is only a sweep, without a fabricated count, roll or word pulse");

        // Stacking, bottom up: power-fault row, OPTIONAL section, main objective body.
        const float bottom = 14f, power = 68f, side = 60f;
        check(ContractHudSideSectionLayout.SideBottom(bottom, power) == bottom + power
                && ContractHudSideSectionLayout.SideBottom(bottom, 0f) == bottom,
            "the OPTIONAL section sits directly above the power-fault row, or on the card's bottom padding without one");
        check(ContractHudSideSectionLayout.BodyBottom(bottom, power, side) == bottom + power + side
                && ContractHudSideSectionLayout.BodyBottom(bottom, power, 0f) == bottom + power,
            "the main objective body sits above both sections, and a hidden section gives its height back");
        check(ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, power, 0f) == 82f
                && ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, power, side) == bottom + power + side
                && ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, 0f, side) == bottom + side,
            "a card with no contract is exactly its sections: the #883 fault-only card keeps its 82 units");
        check(!ContractHudSideSectionLayout.SideDivider(mainObjectiveShown: false)
                && ContractHudSideSectionLayout.SideDivider(mainObjectiveShown: true)
                && !ContractHudSideSectionLayout.PowerFaultDivider(mainObjectiveShown: false, sideShown: false)
                && ContractHudSideSectionLayout.PowerFaultDivider(mainObjectiveShown: false, sideShown: true)
                && ContractHudSideSectionLayout.PowerFaultDivider(mainObjectiveShown: true, sideShown: false),
            "each section draws its top divider only when something is drawn above it");

        // Closing a card with no contract: one rule, whichever tick (fault or OPTIONAL) reads it first.
        var fading = new Card();
        fading.Publish(Radios(1), 1f);
        fading.Publish(Radios(3, completed: true, claimed: true), 2f);
        check(ContractHudSideSection.CloseSectionsOnlyCard(false, fading.Section.Stage) == ContractHudSectionsOnlyClose.Keep,
            "a card with no contract stays open through the recovered hold");
        fading.Section.Tick(2f + ContractHudSideSection.RecoveredHoldSeconds);
        check(fading.Section.Stage == ContractHudSideStage.Fading
                && ContractHudSideSection.CloseSectionsOnlyCard(false, fading.Section.Stage) == ContractHudSectionsOnlyClose.Fade,
            "a fault poll landing on the frame the section starts fading fades the card out, never snaps it shut");
        check(ContractHudSideSection.CloseSectionsOnlyCard(true, ContractHudSideStage.Fading) == ContractHudSectionsOnlyClose.Keep
                && ContractHudSideSection.CloseSectionsOnlyCard(false, ContractHudSideStage.Fading) == ContractHudSectionsOnlyClose.Fade,
            "a battery fault keeps the card while the section fades in place; restoring power mid-fade fades the card out");
        check(ContractHudSideSection.CloseSectionsOnlyCard(true, ContractHudSideStage.Hidden) == ContractHudSectionsOnlyClose.Keep
                && ContractHudSideSection.CloseSectionsOnlyCard(false, ContractHudSideStage.Shown) == ContractHudSectionsOnlyClose.Keep,
            "either section alone keeps a card with no contract open");
        check(ContractHudSideSection.CloseSectionsOnlyCard(false, ContractHudSideStage.Hidden) == ContractHudSectionsOnlyClose.Immediate
                && ContractHudSideSection.CloseSectionsOnlyCard(false, ContractHudSideStage.Collapsed) == ContractHudSectionsOnlyClose.Immediate,
            "with neither section needing it the card closes at once, as the fault-only card always has");
    }
}
