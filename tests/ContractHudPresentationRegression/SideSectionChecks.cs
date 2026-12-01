using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;

// #1614: one section builder for four sources. The Wesley interior and trial objectives come
// through the host publication, ship power and the CodeRebirth crashed ship through
// SideObjectiveLocalPolicy; every one becomes a ContractHudSideSection with its header (#1684: an
// optional section's bare name, a fault's `FAILURE · NAME`) over one action row, and the stack and
// the sections-only card treat them all alike.
internal static class SideSectionChecks
{
    private static readonly Regex OptionalHeaderShape = new Regex("^[A-Z0-9]+( [A-Z0-9]+)*$", RegexOptions.CultureInvariant);
    private static readonly Regex FaultHeaderShape = new Regex("^FAILURE \u00B7 [A-Z0-9]+( [A-Z0-9]+)*$", RegexOptions.CultureInvariant);

    private const float MeasuredFault = 50f;
    private const float MeasuredOptional = 60f;

    /// <summary>A section driven through real readings to <paramref name="stage"/>, its recovered
    /// hold starting at 0 s.</summary>
    internal static ContractHudSideSection SectionAt(ContractHudSideKind kind, ContractHudSideStage stage)
    {
        var section = new ContractHudSideSection();
        if (stage == ContractHudSideStage.Hidden)
            return section;
        section.Observe(SideObjectivePhase.Progress, kind, "Source", new MoonContractObjective("Do the work", 0, 1, key: "work"), 0f);
        if (stage == ContractHudSideStage.Shown)
            return section;
        section.Observe(SideObjectivePhase.Recovered, kind, "Source", new MoonContractObjective("Work done", 1, 1, key: "done"), 0f);
        if (stage == ContractHudSideStage.Fading || stage == ContractHudSideStage.Collapsed)
            section.Tick(ContractHudSideSection.RecoveredHoldSeconds);
        if (stage == ContractHudSideStage.Collapsed)
            section.Tick(ContractHudSideSection.RecoveredHoldSeconds + ContractHudSideSection.FadeSeconds);
        return section;
    }

    private static bool Drawn(ContractHudSideSection section, ContractHudSideKind kind)
    {
        MoonContractObjective row = section.Row;
        return section.Stage == ContractHudSideStage.Shown && section.Kind == kind
            && (kind == ContractHudSideKind.Fault ? FaultHeaderShape : OptionalHeaderShape).IsMatch(ContractHudSideSection.Header(section.Kind, section.Title))
            && !string.IsNullOrEmpty(row.Text) && row.Kind != MoonContractObjectiveKind.Status;
    }

    // The HUD's per-slot height rule: the measured height while the section takes room, else 0.
    private static float[] Heights(ContractHudSideSection fault, ContractHudSideSection wesley, ContractHudSideSection crash)
        => new[]
        {
            fault.Reserved ? MeasuredFault : 0f,
            wesley.Reserved ? MeasuredOptional : 0f,
            crash.Reserved ? MeasuredOptional : 0f,
        };

    internal static void Run(Action<bool, string> check)
    {
        // (a) Four sources, one section shape.
        var interior = new SideObjectivePublication();
        interior.Apply(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, SideObjectiveCopyTable.GrandArmory,
            "Radios", 0, 3, false, false, revealed: true), "328 Crowd");
        var interiorSection = new ContractHudSideSection();
        interiorSection.Observe(interior.Phase, ContractHudSideKind.Optional, interior.Title, interior.Row, 0f);
        check(Drawn(interiorSection, ContractHudSideKind.Optional)
                && ContractHudSideSection.Header(interiorSection.Kind, interiorSection.Title) == "GRAND ARMORY",
            "#1684 a Wesley interior snapshot draws as its bare interior name, GRAND ARMORY, over one action row");
        var unknownInterior = new SideObjectivePublication();
        unknownInterior.Apply(new SideObjectiveSnapshot(SideObjectiveSource.WesleyInterior, "NewInterior",
            "Radios", 0, 3, false, false, revealed: true), "328 Crowd");
        var unknownInteriorSection = new ContractHudSideSection();
        unknownInteriorSection.Observe(unknownInterior.Phase, ContractHudSideKind.Optional, unknownInterior.Title, unknownInterior.Row, 0f);
        check(Drawn(unknownInteriorSection, ContractHudSideKind.Optional)
                && ContractHudSideSection.Header(unknownInteriorSection.Kind, unknownInteriorSection.Title) == "OPTIONAL",
            "#1684 an interior missing from the copy table draws under the bare OPTIONAL header, never its internal id");

        var trial = new SideObjectivePublication();
        trial.Apply(new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial, "Release", "Release", 0, 5, false, false, revealed: true), "328 Crowd");
        var trialSection = new ContractHudSideSection();
        trialSection.Observe(trial.Phase, ContractHudSideKind.Optional, trial.Title, trial.Row, 0f);
        check(Drawn(trialSection, ContractHudSideKind.Optional)
                && ContractHudSideSection.Header(trialSection.Kind, trialSection.Title) == "CROWD",
            "#1684 a Wesley trial on 328 Crowd draws as the moon without its number, CROWD, over its step row");
        var noLevelTrial = new SideObjectivePublication();
        noLevelTrial.Apply(new SideObjectiveSnapshot(SideObjectiveSource.WesleyTrial, "Release", "Release", 0, 5, false, false, revealed: true), null);
        var noLevelTrialSection = new ContractHudSideSection();
        noLevelTrialSection.Observe(noLevelTrial.Phase, ContractHudSideKind.Optional, noLevelTrial.Title, noLevelTrial.Row, 0f);
        check(Drawn(noLevelTrialSection, ContractHudSideKind.Optional)
                && ContractHudSideSection.Header(noLevelTrialSection.Kind, noLevelTrialSection.Title) == "TRIAL",
            "#1684 a trial read with no level loaded draws as TRIAL");

        // The escalation's own rows (ShipPowerEscalationObjectiveState needs the game): recovery done,
        // the install step pending.
        var shipPowerRows = new List<MoonContractObjective>
        {
            new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerRecoverFallbackText, 1, 1, key: "shippower.recover"),
            new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerInstallText, 0, 1, key: "shippower.install"),
        };
        var shipPower = new ContractHudSideSection();
        SideObjectivePhase shipPhase = SideObjectiveLocalPolicy.Resolve(true, shipPowerRows,
            SideObjectiveLocalPolicy.ShipPowerRestoredText, SideObjectiveLocalPolicy.ShipPowerRestoredKey, out MoonContractObjective shipRow);
        shipPower.Observe(shipPhase, ContractHudSideKind.Fault, SideObjectiveLocalPolicy.ShipPowerTitle, shipRow, 0f);
        check(Drawn(shipPower, ContractHudSideKind.Fault)
                && ContractHudSideSection.Header(shipPower.Kind, shipPower.Title) == "FAILURE \u00B7 SHIP POWER"
                && shipPower.Row.Key == "shippower.install",
            "#1614 the ship-power escalation draws as FAILURE \u00B7 SHIP POWER over its first pending step");

        var crashRows = new List<MoonContractObjective>
        {
            new MoonContractObjective("Search the wreckage", 0, 1, key: "crashship.search"),
        };
        var crash = new ContractHudSideSection();
        SideObjectivePhase crashPhase = SideObjectiveLocalPolicy.Resolve(true, crashRows,
            SideObjectiveLocalPolicy.CrashedShipSearchedText, SideObjectiveLocalPolicy.CrashedShipSearchedKey, out MoonContractObjective crashRow);
        crash.Observe(crashPhase, ContractHudSideKind.Optional, SideObjectiveLocalPolicy.CrashedShipTitle, crashRow, 0f);
        check(Drawn(crash, ContractHudSideKind.Optional)
                && ContractHudSideSection.Header(crash.Kind, crash.Title) == "CRASHED SHIP"
                && crash.Row.Key == "crashship.search",
            "#1684 the CodeRebirth crashed ship draws as CRASHED SHIP over its search row");

        // (b) Resolve: hidden, first pending, all complete.
        check(SideObjectiveLocalPolicy.Resolve(false, crashRows, "Done", "done", out MoonContractObjective hiddenRow) == SideObjectivePhase.Hidden
                && hiddenRow.Text == null
                && SideObjectiveLocalPolicy.Resolve(true, new List<MoonContractObjective>(), "Done", "done", out _) == SideObjectivePhase.Hidden
                && SideObjectiveLocalPolicy.Resolve(true, null, "Done", "done", out _) == SideObjectivePhase.Hidden,
            "#1614 a source that is not visible, or has nothing to do, resolves Hidden with no row");
        var pendingRows = new List<MoonContractObjective>
        {
            new MoonContractObjective("First", 1, 1, key: "first"),
            new MoonContractObjective("Second", 0, 2, key: "second"),
            new MoonContractObjective("Third", 0, 1, key: "third"),
        };
        check(SideObjectiveLocalPolicy.Resolve(true, pendingRows, "Done", "done", out MoonContractObjective pending) == SideObjectivePhase.Progress
                && pending.Key == "second" && pending.Total == 2,
            "#1614 a visible source shows its first incomplete objective as the Progress row");
        var doneRows = new List<MoonContractObjective>
        {
            new MoonContractObjective("First", 1, 1, key: "first"),
            new MoonContractObjective("Second", 2, 2, key: "second"),
        };
        check(SideObjectiveLocalPolicy.Resolve(true, doneRows, SideObjectiveLocalPolicy.CrashedShipSearchedText,
                    SideObjectiveLocalPolicy.CrashedShipSearchedKey, out MoonContractObjective done) == SideObjectivePhase.Recovered
                && done.Text == SideObjectiveLocalPolicy.CrashedShipSearchedText && done.Key == SideObjectiveLocalPolicy.CrashedShipSearchedKey
                && done.IsComplete && done.Total == 1,
            "#1614 every objective complete resolves Recovered with the source's completion row");

        // A drawn source that completes holds its completion row; a first reading already complete never shows.
        crashRows[0] = new MoonContractObjective("Search the wreckage", 1, 1, key: "crashship.search");
        crashPhase = SideObjectiveLocalPolicy.Resolve(true, crashRows,
            SideObjectiveLocalPolicy.CrashedShipSearchedText, SideObjectiveLocalPolicy.CrashedShipSearchedKey, out crashRow);
        check(crash.Observe(crashPhase, ContractHudSideKind.Optional, SideObjectiveLocalPolicy.CrashedShipTitle, crashRow, 5f)
                && crash.Stage == ContractHudSideStage.Recovered && crash.Row.Text == SideObjectiveLocalPolicy.CrashedShipSearchedText,
            "#1614 a searched wreck the card drew holds Wreckage searched through the recovered hold");
        var lateCrash = new ContractHudSideSection();
        lateCrash.Observe(crashPhase, ContractHudSideKind.Optional, SideObjectiveLocalPolicy.CrashedShipTitle, crashRow, 5f);
        check(lateCrash.Stage == ContractHudSideStage.Collapsed && !lateCrash.Reserved,
            "#1614 a card whose first reading is the wreck already searched never shows it");

        // (c) Ship-power visibility, moved from the #883 battery row.
        check(SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: false, shipIsLeaving: false, actionable: false)
                && SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: false, shipIsLeaving: false, actionable: true),
            "S5 a landed emergency shows whether or not the recovery item is aboard");
        check(SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: true, shipIsLeaving: false, actionable: true)
                && !SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: true, shipIsLeaving: false, actionable: false),
            "S5 in orbit the emergency shows only while a recovery action is available on the ship");
        check(!SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: true, shipIsLeaving: true, actionable: true)
                && !SideObjectiveLocalPolicy.ShipPowerVisible(active: true, inShipPhase: false, shipIsLeaving: true, actionable: true),
            "S5 a leaving ship hides the emergency in orbit and before the ship-phase flag changes");
        check(!SideObjectiveLocalPolicy.ShipPowerVisible(active: false, inShipPhase: false, shipIsLeaving: false, actionable: true)
                && !SideObjectiveLocalPolicy.ShipPowerVisible(active: false, inShipPhase: true, shipIsLeaving: false, actionable: true),
            "S5 no emergency, no fault, whatever the recovery mode");

        // (d) A fault fading out while an optional section stays: per-section height, alpha and card rule.
        ContractHudSideSection fault = SectionAt(ContractHudSideKind.Fault, ContractHudSideStage.Fading);
        ContractHudSideSection wesley = SectionAt(ContractHudSideKind.Optional, ContractHudSideStage.Shown);
        var noCrash = new ContractHudSideSection();
        float midFade = ContractHudSideSection.RecoveredHoldSeconds + ContractHudSideSection.FadeSeconds * .5f;
        float[] fadingHeights = Heights(fault, wesley, noCrash);
        check(fault.Stage == ContractHudSideStage.Fading && wesley.Stage == ContractHudSideStage.Shown
                && fadingHeights[0] == MeasuredFault && fadingHeights[1] == MeasuredOptional
                && ContractHudSideSectionLayout.StackHeight(fadingHeights) == MeasuredFault + MeasuredOptional
                && ContractHudSideSectionLayout.SectionBottom(14f, fadingHeights, 1) == 14f
                && fault.Alpha(midFade) > 0f && fault.Alpha(midFade) < 1f && wesley.Alpha(midFade) == 1f
                && ContractHudSideSection.CloseSectionsOnlyCard(new[] { fault, wesley, noCrash }) == ContractHudSectionsOnlyClose.Keep,
            "#1614 a fault fading in place keeps its slot while the shown OPTIONAL keeps full height and alpha and holds the card");
        fault.Tick(ContractHudSideSection.RecoveredHoldSeconds + ContractHudSideSection.FadeSeconds);
        float[] afterHeights = Heights(fault, wesley, noCrash);
        check(fault.Stage == ContractHudSideStage.Collapsed
                && ContractHudSideSectionLayout.StackHeight(afterHeights) == MeasuredOptional
                && ContractHudSideSectionLayout.SectionBottom(14f, afterHeights, 1) == 14f
                && !ContractHudSideSectionLayout.Divider(mainObjectiveShown: false, afterHeights, 1)
                && ContractHudSideSection.CloseSectionsOnlyCard(new[] { fault, wesley, noCrash }) == ContractHudSectionsOnlyClose.Keep,
            "#1614 the collapsed fault returns only its own height; the OPTIONAL section stays and keeps the card");

        // (e) One reveal types at a time: a section whose reveal has not started is drawn invisible.
        check(SideObjectivePolicy.RowAlpha(revealPending: true, sectionAlpha: 1f) == 0f
                && SideObjectivePolicy.RowAlpha(revealPending: false, sectionAlpha: .5f) == .5f,
            "#1614 a section waiting for its turn to type is drawn at alpha 0, not full strength");
    }
}
