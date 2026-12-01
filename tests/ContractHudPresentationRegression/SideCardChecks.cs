using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.ShipSystems;

// #1195/#1343/#1614: the card's in-card sections - phases, recovered hold/fade/collapse, late-join
// rule, the stacking order of the ship-power FAULT over the OPTIONAL sections, and the row feed the
// #1196 cues run on - driven through the production publication and section policy without Unity.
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
            Publication.Apply(snapshot, null);
            if (Publication.Revision == _revision)
                return;
            _revision = Publication.Revision;
            Section.Observe(Publication.Phase, ContractHudSideKind.Optional, Publication.Title, Publication.Row, now);
            Cues.Observe(Section.CueRows, now, seedOnly: false);
        }
    }

    private sealed class PowerStatusProvider : IShipPowerStatusProvider
    {
        internal const string SpareInstruction = "Find spare battery";
        internal const string ApparatusInstruction = "Recover the apparatus";

        internal bool UsesSpareBattery;
        public bool IsRestoreObjectiveActive { get; set; }
        public bool IsBatteryBroken => IsRestoreObjectiveActive;
        public bool IsShipPowerOnline => !IsBatteryBroken;
        public bool IsAnyPlayerHoldingRestoreItem { get; set; }
        public bool IsRestoreRecoveryActionableInOrbit { get; set; }
        public string RestoreRecoveryObjectiveText => UsesSpareBattery ? SpareInstruction : ApparatusInstruction;
    }

    // The HUD's ship-power poll over the real facade. The escalation's rows (it needs the game) are
    // rebuilt from the provider's live wording, complete once the escalation reads power restored.
    private static bool PollShipPower(ContractHudSideSection section, bool inShipPhase, bool shipIsLeaving,
        float now = 0f, bool restored = false)
    {
        bool active = ShipSystemsServices.IsRestoreObjectiveActive || ShipSystemsServices.IsBatteryBroken;
        bool visible = restored || SideObjectiveLocalPolicy.ShipPowerVisible(active, inShipPhase, shipIsLeaving,
            ShipSystemsServices.IsRestoreRecoveryActionableInOrbit);
        var rows = new List<MoonContractObjective>
        {
            new MoonContractObjective(ShipSystemsServices.RestoreRecoveryObjectiveText, restored ? 1 : 0, 1, key: "shippower.recover"),
        };
        SideObjectivePhase phase = SideObjectiveLocalPolicy.Resolve(visible, rows,
            SideObjectiveLocalPolicy.ShipPowerRestoredText, SideObjectiveLocalPolicy.ShipPowerRestoredKey, out MoonContractObjective row);
        return section.Observe(phase, ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle, row, now);
    }

    // #1614: the same poll in the gap after a run reset, where the escalation (it needs the game)
    // reads no rows while the battery stays broken: the HUD observer adds the live recover row.
    private static bool PollShipPowerInResetGap(ContractHudSideSection section, bool inShipPhase, bool shipIsLeaving)
    {
        bool emergency = ShipSystemsServices.IsRestoreObjectiveActive || ShipSystemsServices.IsBatteryBroken;
        bool visible = SideObjectiveLocalPolicy.ShipPowerVisible(emergency, inShipPhase, shipIsLeaving,
            ShipSystemsServices.IsRestoreRecoveryActionableInOrbit);
        var rows = new List<MoonContractObjective>();
        if (visible && SideObjectiveLocalPolicy.NeedsRecoverFallback(emergency, rows.Count))
            rows.Add(new MoonContractObjective(ShipSystemsServices.RestoreRecoveryObjectiveText, 0, 1, key: "shippower.recover"));
        SideObjectivePhase phase = SideObjectiveLocalPolicy.Resolve(visible, rows,
            SideObjectiveLocalPolicy.ShipPowerRestoredText, SideObjectiveLocalPolicy.ShipPowerRestoredKey, out MoonContractObjective row);
        return section.Observe(phase, ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle, row, 0f);
    }

    private static ContractHudSectionsOnlyClose Close(params ContractHudSideSection[] sections)
        => ContractHudSideSection.CloseSectionsOnlyCard(sections);

    private static void ShipPowerChecks(Action<bool, string> check)
    {
        var section = new ContractHudSideSection();
        var noOptional = new ContractHudSideSection();
        var provider = new PowerStatusProvider { UsesSpareBattery = true, IsRestoreRecoveryActionableInOrbit = true };
        object previous = ModuleCapabilityRegistry.Get<object>(ModuleCapabilities.ShipPowerStatus);
        if (previous != null)
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.ShipPowerStatus, previous);
        try
        {
            check(!ShipSystemsServices.IsRestoreRecoveryActionableInOrbit
                    && !PollShipPower(section, inShipPhase: false, shipIsLeaving: false)
                    && !section.Reserved
                    && !PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && !section.Reserved,
                "S5 unavailable provider cannot show a ship-power fault on a moon or in orbit");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.ShipPowerStatus, provider);
            check(!PollShipPower(section, inShipPhase: false, shipIsLeaving: false)
                    && !section.Reserved,
                "S5 an installed but inactive provider cannot open the fault section");

            provider.IsRestoreObjectiveActive = true;
            check(PollShipPower(section, inShipPhase: false, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown && section.Kind == ContractHudSideKind.Fault
                    && section.Row.Text == PowerStatusProvider.SpareInstruction,
                "S5 a landed emergency shows the provider's spare-battery action as a FAULT section");
            check(!PollShipPower(section, inShipPhase: false, shipIsLeaving: false),
                "S5 an unchanged emergency poll does not request another text measurement or card resize");

            provider.UsesSpareBattery = false;
            // Mutation candidate: Observe compares only the phase; this same-emergency wording change is then lost.
            check(PollShipPower(section, inShipPhase: false, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown && section.Row.Text == PowerStatusProvider.ApparatusInstruction,
                "S5 a runtime spare-to-apparatus mode change refreshes the visible instruction on the next poll");
            provider.IsRestoreRecoveryActionableInOrbit = false;
            check(!PollShipPower(section, inShipPhase: false, shipIsLeaving: false) && section.Stage == ContractHudSideStage.Shown,
                "S5 a landed apparatus emergency stays visible when the recovery item is not aboard");

            // Mutation candidate: remove the orbit actionable gate; this row strands the sections-only card.
            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && !section.Reserved
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Immediate,
                "S5 an active but unactionable orbit emergency removes the fault and releases a fault-only card");
            check(Close(section, SideSectionChecks.SectionAt(ContractHudSideKind.Optional, ContractHudSideStage.Shown))
                    == ContractHudSectionsOnlyClose.Keep,
                "S5 hiding an unactionable orbit fault does not close an OPTIONAL card that still has work");

            provider.IsRestoreRecoveryActionableInOrbit = true;
            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown && section.Row.Text == PowerStatusProvider.ApparatusInstruction
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Keep,
                "S5 an apparatus available on the ship reopens the active orbit fault and keeps its card");
            provider.IsRestoreRecoveryActionableInOrbit = false;
            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && !section.Reserved
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Immediate,
                "S5 losing orbit recovery actionability removes a shown apparatus fault without changing the emergency or its wording");
            provider.UsesSpareBattery = true;
            provider.IsRestoreRecoveryActionableInOrbit = true;
            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown && section.Row.Text == PowerStatusProvider.SpareInstruction,
                "S5 switching back to spare mode reopens the orbit action without cycling the emergency");

            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: true)
                    && !section.Reserved,
                "S5 departure hides even an actionable active orbit emergency");
            check(!PollShipPower(section, inShipPhase: false, shipIsLeaving: true)
                    && !section.Reserved,
                "S5 departure also suppresses the fault before the ship-phase flag changes");

            provider.IsRestoreObjectiveActive = false;
            check(!PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && !section.Reserved,
                "S5 an actionable recovery mode does not revive an inactive orbit emergency");
            provider.IsRestoreObjectiveActive = true;
            check(PollShipPower(section, inShipPhase: false, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown,
                "S5 a later landed emergency can reopen the fault after the prior emergency cleared");

            // #1614: a run reset empties the escalation's rows while the battery stays broken; a poll in
            // that gap keeps the shown orbit fault and its sections-only card instead of blinking it.
            check(!PollShipPowerInResetGap(section, inShipPhase: true, shipIsLeaving: false)
                    && section.Stage == ContractHudSideStage.Shown && section.Row.Key == "shippower.recover"
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Keep
                    && !SideObjectiveLocalPolicy.NeedsRecoverFallback(emergency: false, rowCount: 0)
                    && !SideObjectiveLocalPolicy.NeedsRecoverFallback(emergency: true, rowCount: 1),
                "#1614 a live emergency with no escalation rows keeps the shown orbit fault on its recover row, and only then");

            // #1614: restored power holds its completion row, fades a card it holds alone, then closes it.
            provider.IsRestoreObjectiveActive = false;
            check(PollShipPower(section, inShipPhase: false, shipIsLeaving: false, now: 10f, restored: true)
                    && section.Stage == ContractHudSideStage.Recovered && section.Dimmed
                    && section.Row.Text == SideObjectiveLocalPolicy.ShipPowerRestoredText && section.Row.IsComplete
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Keep,
                "#1614 restored power turns a shown fault into its dimmed completion row, which holds the card");
            section.Tick(10f + ContractHudSideSection.RecoveredHoldSeconds);
            check(section.Stage == ContractHudSideStage.Fading && Close(section, noOptional) == ContractHudSectionsOnlyClose.Fade,
                "#1614 after the hold a fault-only card fades out with its section");
            section.Tick(10f + ContractHudSideSection.RecoveredHoldSeconds + ContractHudSideSection.FadeSeconds);
            check(section.Stage == ContractHudSideStage.Collapsed
                    && !PollShipPower(section, inShipPhase: false, shipIsLeaving: false, now: 20f, restored: true)
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Immediate,
                "#1614 a collapsed fault stays gone while power stays restored, and releases its card");
            var late = new ContractHudSideSection();
            check(PollShipPower(late, inShipPhase: false, shipIsLeaving: false, now: 20f, restored: true)
                    && late.Stage == ContractHudSideStage.Collapsed && !late.Reserved && !late.HoldsCard,
                "#1614 a card whose first reading is power already restored never shows the completion row");

            provider.IsRestoreObjectiveActive = true;
            PollShipPower(section, inShipPhase: true, shipIsLeaving: false);
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.ShipPowerStatus, provider);
            check(PollShipPower(section, inShipPhase: true, shipIsLeaving: false)
                    && !section.Reserved
                    && Close(section, noOptional) == ContractHudSectionsOnlyClose.Immediate,
                "S5 losing a provider while its orbit emergency is visible removes the stale fault and releases its card");
        }
        finally
        {
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.ShipPowerStatus, provider);
            if (previous != null)
                ModuleCapabilityRegistry.Register(ModuleCapabilities.ShipPowerStatus, previous);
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
        check(ContractHudSideSection.Header(ContractHudSideKind.Optional, card.Section.Title) == "GRAND ARMORY"
                && ContractHudSideSection.Header(ContractHudSideKind.Optional, "TRIAL") == "TRIAL"
                && ContractHudSideSection.Header(ContractHudSideKind.Optional, "") == "OPTIONAL"
                && ContractHudSideSection.Header(ContractHudSideKind.Fault, "Ship power") == "FAILURE \u00B7 SHIP POWER"
                && ContractHudSideSection.Header(ContractHudSideKind.Fault, null) == "FAILURE",
            "an optional header is its payload upper-cased (OPTIONAL with none); a fault header is FAILURE, then the payload after a dot when present");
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
                && ContractHudSideSection.Header(card.Section.Kind, card.Section.Title) == "GRAND ARMORY",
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
        reset.Section.Observe(reset.Publication.Phase, ContractHudSideKind.Optional, reset.Publication.Title, reset.Publication.Row, 2f);
        check(reset.Section.Stage == ContractHudSideStage.Shown && reset.Section.Row.Complete == 1,
            "a card that hid and reset shows an objective still in progress again at its current count");
        reset.Publish(Radios(3, completed: true, claimed: true), 3f);
        reset.Section.Reset();
        reset.Section.Observe(reset.Publication.Phase, ContractHudSideKind.Optional, reset.Publication.Title, reset.Publication.Row, 4f);
        check(reset.Section.Stage == ContractHudSideStage.Collapsed,
            "a card that hid and reset during the recovered hold does not replay it");

        // Round reset and lobby change: the publication hides and the section follows.
        reset.Publish(Radios(1), 5f);
        reset.Publication.Reset();
        reset.Section.Observe(reset.Publication.Phase, ContractHudSideKind.Optional, reset.Publication.Title, reset.Publication.Row, 6f);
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

        // Stacking consumes supplied TMP measurements, including fractional height and wrapped text.
        // #1614: top to bottom FAULT, Wesley OPTIONAL, crashed-ship OPTIONAL; a section off the card is 0.
        const float bottom = 14f, shortPower = 52.25f, wrappedPower = 107.5f, side = 60f, crash = 40f;
        float[] faultAndSide = { shortPower, side, 0f };
        check(Near(ContractHudSideSectionLayout.StackHeight(faultAndSide), 112.25f)
                && Near(ContractHudSideSectionLayout.SectionBottom(bottom, faultAndSide, 1), bottom)
                && Near(ContractHudSideSectionLayout.SectionBottom(bottom, faultAndSide, 0), 74f)
                && Near(ContractHudSideSectionLayout.BodyBottom(bottom, ContractHudSideSectionLayout.StackHeight(faultAndSide)), 126.25f)
                && Near(ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, ContractHudSideSectionLayout.StackHeight(faultAndSide)), 126.25f),
            "S5/#1614 the measured fault height sits over OPTIONAL and under the main body, and sizes the sections-only card");
        float[] wrapped = { wrappedPower, side, 0f };
        check(Near(ContractHudSideSectionLayout.SectionBottom(bottom, wrapped, 0), 74f)
                && Near(ContractHudSideSectionLayout.BodyBottom(bottom, ContractHudSideSectionLayout.StackHeight(wrapped)), 181.5f)
                && Near(ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, ContractHudSideSectionLayout.StackHeight(wrapped)), 181.5f),
            "S5 a longer measured fault action expands the body offset and the sections-only card without a fixed-height cap");
        float[] faultOnly = { wrappedPower, 0f, 0f };
        check(Near(ContractHudSideSectionLayout.SectionBottom(bottom, faultOnly, 0), bottom)
                && Near(ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, ContractHudSideSectionLayout.StackHeight(faultOnly)), 121.5f),
            "S5 hiding OPTIONAL returns only its height while a fault-only card still fits the measured action");
        float[] sideOnly = { 0f, side, 0f };
        check(Near(ContractHudSideSectionLayout.SectionBottom(bottom, sideOnly, 1), bottom)
                && Near(ContractHudSideSectionLayout.BodyBottom(bottom, ContractHudSideSectionLayout.StackHeight(sideOnly)), 74f)
                && Near(ContractHudSideSectionLayout.SectionsOnlyHeight(bottom, ContractHudSideSectionLayout.StackHeight(new float[3])), bottom),
            "S5 removing the fault returns its full measured height without moving OPTIONAL below the card padding");
        float[] all = { shortPower, side, crash };
        check(Near(ContractHudSideSectionLayout.SectionBottom(bottom, all, 2), bottom)
                && Near(ContractHudSideSectionLayout.SectionBottom(bottom, all, 1), 54f)
                && Near(ContractHudSideSectionLayout.SectionBottom(bottom, all, 0), 114f)
                && Near(ContractHudSideSectionLayout.BodyBottom(bottom, ContractHudSideSectionLayout.StackHeight(all)), 166.25f),
            "#1614 three sections stack FAULT, Wesley OPTIONAL and crashed-ship OPTIONAL top to bottom on the card padding");
        check(!ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, sideOnly, 1)
                && ContractHudSideSectionLayout.Divider(mainObjectiveShown: true, sideOnly, 1)
                && !ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, faultAndSide, 0)
                && ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, faultAndSide, 1)
                && ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, all, 2)
                && !ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, new[] { 0f, 0f, crash }, 2),
            "each section draws its top divider only when something is drawn above it");

        // Closing a card with no contract: one rule over every section, whichever poll reads it first.
        var noFault = new ContractHudSideSection();
        var fading = new Card();
        fading.Publish(Radios(1), 1f);
        fading.Publish(Radios(3, completed: true, claimed: true), 2f);
        check(Close(noFault, fading.Section) == ContractHudSectionsOnlyClose.Keep,
            "a card with no contract stays open through the recovered hold");
        fading.Section.Tick(2f + ContractHudSideSection.RecoveredHoldSeconds);
        check(fading.Section.Stage == ContractHudSideStage.Fading
                && Close(noFault, fading.Section) == ContractHudSectionsOnlyClose.Fade,
            "a poll landing on the frame the section starts fading fades the card out, never snaps it shut");
        var faultShown = SideSectionChecks.SectionAt(ContractHudSideKind.Fault, ContractHudSideStage.Shown);
        check(Close(faultShown, fading.Section) == ContractHudSectionsOnlyClose.Keep
                && Close(noFault, fading.Section) == ContractHudSectionsOnlyClose.Fade,
            "a battery fault keeps the card while the section fades in place; restoring power mid-fade fades the card out");
        check(Close(faultShown, new ContractHudSideSection()) == ContractHudSectionsOnlyClose.Keep
                && Close(noFault, SideSectionChecks.SectionAt(ContractHudSideKind.Optional, ContractHudSideStage.Shown))
                    == ContractHudSectionsOnlyClose.Keep,
            "either section alone keeps a card with no contract open");
        check(Close(noFault, new ContractHudSideSection()) == ContractHudSectionsOnlyClose.Immediate
                && Close(noFault, SideSectionChecks.SectionAt(ContractHudSideKind.Optional, ContractHudSideStage.Collapsed))
                    == ContractHudSectionsOnlyClose.Immediate,
            "with no section needing it the card closes at once, as the fault-only card always has");

        ShipPowerChecks(check);
    }
}
