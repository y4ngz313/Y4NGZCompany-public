using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Contracts.Lgu;
using Y4NGZCompany.Experience.UITheme;

// What Contracted publishes for a prefab card theme (ContractHudCardSource, staged by
// ContractHudCardRows) at each beat ContractHUDManager publishes it, the Changed edge, and the card height the
// manager takes from the source while the card slot holds a prefab view. The manager's publish calls are
// followed step by step (PublishCardSource's argument rules are restated in Live below); the texts and states
// come from the real row builders. Messages start with the row id.
internal static class CardSourceChecks
{
    // A measured two-line FAULT or OPTIONAL section.
    private const float Section = 58f;

    private const string Title = "WHISTLEBLOWER";
    private const string Fault = "FAILURE \u00B7 SHIP POWER: Install the battery";

    internal static void Run(Action<bool, string> check)
    {
        IntroPublishesTitleThenTheMeasuredRows(check);
        AdvancePublishesTheCheckThenTheNextRow(check);
        BlackoutPublishesItsPair(check);
        VoidedRowIsTheFailedRowAlone(check);
        SideAndFaultRowsFollowTheirSections(check);
        ResultAndHideClearTheCard(check);
        ChangedFiresOncePerRealChange(check);
        HeightIsThePrefabsLaidOutHeight(check);
        SectionsRevisionMovesOnSectionTextAlone(check);
        SideRevealPublishesTheVisibleCount(check);
        BeltChangeReadsThePrefabHeightAgain(check);
        GoalIsTheStepWithItsContext(check);
        ContainmentWaveClockIsTheTimer(check);
        DrillClockIsTheTimer(check);
        DefusalGoalMarksAndClock(check);
        ClockTickRaisesOneChange(check);
        EmptyCardsClearTheStep(check);
        AllCompleteAndSalvageSteps(check);
        BlackoutStepIsThePairsOpenRow(check);
        AdvanceStepFollowsThePublishedRow(check);
        FailedStatusRowIsItsText(check);
        StepMembersDefaultEmpty(check);
        LongTextsCrossWhole(check);
        LateTimerMovesTheTimerAlone(check);
        AdvanceLandsUnderTheLiveClock(check);
    }

    // ---- AnimateApprovedArrival

    private static void IntroPublishesTitleThenTheMeasuredRows(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        int changed = 0;
        source.Changed += () => changed++;
        var objectives = new List<MoonContractObjective>
        {
            new MoonContractObjective("Find the <witness>", 0, 1, key: "wb.find"),
            new MoonContractObjective("Window 2:00", 0, 1, kind: MoonContractObjectiveKind.Status, key: "wb.window"),
            new MoonContractObjective("Escort the witness", 0, 1, key: "wb.escort"),
        };

        // The intro starts with the title alone.
        source.ClearStaged();
        Live(source, Title);
        check(changed == 1 && source.Current.Title == Title && source.Current.Objectives.Count == 0,
            $"S10-CS1: the intro's first publish must be the title alone (changed {changed}, rows {source.Current.Objectives.Count}).");

        // The measured rows follow: the selected action with the live status as context, escaped, no count on a 1-step row.
        ContractHudCardRows.Live(MoonContractType.Whistleblower, objectives, source.Rows);
        Live(source, Title);
        HudCheckRow row = source.Current.Objectives.Count == 1 ? source.Current.Objectives[0] : default;
        check(changed == 2 && row.Text == "Find the \u2039witness\u203a \u00B7 Window 2:00" && row.State == HudCheckState.Open,
            $"S10-CS1: the intro's final card must be the title and the selected row with its status context, escaped and open (changed {changed}, row '{row.Text}' {row.State}).");

        // The typewriter's end republishes the same card.
        check(!Live(source, Title) && changed == 2,
            $"S10-CS1: the publish after the typewriter must change nothing (changed {changed}).");

        var salvage = new List<HudCheckRow>();
        ContractHudCardRows.Live(MoonContractType.None, objectives, salvage);
        var done = new List<HudCheckRow>();
        ContractHudCardRows.Live(MoonContractType.Whistleblower,
            new[] { new MoonContractObjective("Find the witness", 1, 1, key: "wb.find") }, done);
        check(salvage.Count == 1 && salvage[0].Text == "Collect the scrap" && salvage[0].State == HudCheckState.Open
              && done.Count == 1 && done[0].Text == ContractHudCardRows.AllComplete && done[0].State == HudCheckState.Done,
            "S10-CS1: no moon contract must read the salvage row, and a finished contract the one done 'Objectives complete' row.");
    }

    // ---- AnimateObjectiveAdvance

    private static void AdvancePublishesTheCheckThenTheNextRow(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        int changed = 0;
        source.Changed += () => changed++;
        var completed = new MoonContractObjective("Recover the samples", 3, 3, key: "wb.samples");
        var after = new List<MoonContractObjective>
        {
            completed,
            new MoonContractObjective("Escort the witness", 0, 1, key: "wb.escort"),
        };

        ContractHudCardRows.Advance(completed, false, MoonContractType.Whistleblower, after, source.Rows);
        Live(source, Title);
        bool landing = changed == 1 && source.Current.Objectives.Count == 1
            && source.Current.Objectives[0].Text == "Recover the samples 3/3"
            && source.Current.Objectives[0].State == HudCheckState.Done;

        ContractHudCardRows.Advance(completed, true, MoonContractType.Whistleblower, after, source.Rows);
        Live(source, Title);
        List<HudCheckRow> rows = source.Current.Objectives;
        bool expanded = changed == 2 && rows.Count == 2 && rows[0].State == HudCheckState.Done
            && rows[1].Text == "Escort the witness" && rows[1].State == HudCheckState.Open;

        ContractHudCardRows.Live(MoonContractType.Whistleblower, after, source.Rows);
        Live(source, Title);
        bool settled = changed == 3 && rows.Count == 1 && rows[0].Text == "Escort the witness"
            && rows[0].State == HudCheckState.Open;
        check(landing && expanded && settled,
            $"S10-CS2: an advance must publish the completed row alone and done (with its count), then it over the next open row, then the next row alone (changed {changed}, landing {landing}, expanded {expanded}, settled {settled}).");
    }

    // ---- the Blackout checklist

    private static void BlackoutPublishesItsPair(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        ContractHudCardRows.Live(MoonContractType.BlackoutAudit, Blackout(locate: 0, reset: 0), source.Rows);
        Live(source, "BLACKOUT AUDIT", kind: MoonContractType.BlackoutAudit);
        bool before = source.Current.Objectives.Count == 1
            && source.Current.Objectives[0].Text == "Locate the breaker boxes 0/3";

        ContractHudCardRows.Live(MoonContractType.BlackoutAudit, Blackout(locate: 3, reset: 1), source.Rows);
        Live(source, "BLACKOUT AUDIT", kind: MoonContractType.BlackoutAudit);
        List<HudCheckRow> rows = source.Current.Objectives;
        bool pair = rows.Count == 2
            && rows[0].Text == "Locate the breaker boxes 3/3" && rows[0].State == HudCheckState.Done
            && rows[1].Text == "Reset the breakers 1/3" && rows[1].State == HudCheckState.Open
            && source.Current.IconName == "contract-blackoutaudit";
        check(before && pair,
            $"S10-CS3: before discovery the card must publish the locate row alone; once a box is found, both Blackout rows with their own counts and states, under the kind's icon name (before {before}, rows {rows.Count}, icon '{source.Current.IconName}').");
    }

    // ---- a voided contract

    private static void VoidedRowIsTheFailedRowAlone(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        var voided = new List<MoonContractObjective>
        {
            new MoonContractObjective("Find the witness", 1, 1, key: "wb.find"),
            new MoonContractObjective("Escort the witness", 0, 1, failed: true, key: "wb.escort"),
            new MoonContractObjective("Window 2:00", 0, 1, kind: MoonContractObjectiveKind.Status, key: "wb.window"),
        };
        ContractHudCardRows.Live(MoonContractType.Whistleblower, voided, source.Rows);
        Live(source, Title);
        List<HudCheckRow> rows = source.Current.Objectives;
        check(rows.Count == 1 && rows[0].Text == "Escort the witness" && rows[0].State == HudCheckState.Failed,
            $"S10-CS4: a voided contract must publish its failed row as Failed, with no status context and no separate 'Contract voided.' row (rows {rows.Count}, first '{(rows.Count > 0 ? rows[0].Text : null)}').");

        var cart = new List<MoonContractObjective>
        {
            new MoonContractObjective("BLACKSITE TEAM LEFT WITH THE CART", 0, 2, true,
                MoonContractObjectiveKind.Status, key: "payload.blacksite", lost: true),
        };
        ContractHudCardRows.Live(MoonContractType.Whistleblower, cart, source.Rows);
        Live(source, Title);
        check(rows.Count == 1 && rows[0].Text == "BLACKSITE TEAM LEFT WITH THE CART" && rows[0].State == HudCheckState.Failed,
            $"S10-CS4: a failed status row must carry no step count (got '{(rows.Count > 0 ? rows[0].Text : null)}').");
    }

    // ---- the OPTIONAL and FAULT rows

    private static void SideAndFaultRowsFollowTheirSections(Action<bool, string> check)
    {
        // The FAULT section's one prefab row is its header and its row, as the stock section states them.
        string fault = ContractHudCardRows.Fault(SideObjectiveLocalPolicy.ShipPowerTitle, ContractHudCardRows.Row(
            new MoonContractObjective(SideObjectiveLocalPolicy.ShipPowerInstallText, 0, 1, key: "shippower.install")));
        check(fault == Fault,
            $"S10-CS5: the FAULT section must publish one row, its header then its row (got '{fault}').");

        var source = new ContractHudCardSource();
        int changed = 0;
        source.Changed += () => changed++;
        HudCheckRow side = ContractHudCardRows.Row(new MoonContractObjective("Photograph the <statue>", 1, 2, key: "side.photo"));
        source.Rows.Add(new HudCheckRow("Escort the witness", HudCheckState.Open));

        Live(source, Title, sideHeight: Section, side: side, faultVisible: true);
        HudContractCardState state = source.Current;
        check(changed == 1 && state.HasSide && state.Side.Text == "Photograph the \u2039statue\u203a 1/2"
              && state.Side.State == HudCheckState.Open && state.Fault == Fault,
            $"S10-CS5: a shown OPTIONAL section and FAULT section must publish the side row and fault beside the main row (side '{state.Side.Text}', fault '{state.Fault}').");

        // The section collapses (height 0) while the manager still holds its last row; the FAULT section clears.
        Live(source, Title, sideHeight: 0f, side: side, faultVisible: false);
        check(changed == 2 && !state.HasSide && state.Side.Text == null && state.Side.State == HudCheckState.Open
              && state.Fault == null,
            $"S10-CS5: a collapsed section must drop the side row (even with a stale row held) and a hidden FAULT section its fault (side '{state.Side.Text}', fault '{state.Fault}').");
    }

    // ---- a result publish and Hide

    private static void ResultAndHideClearTheCard(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        int changed = 0;
        source.Changed += () => changed++;
        source.Rows.Add(new HudCheckRow("Escort the witness", HudCheckState.Open));
        Live(source, Title, sideHeight: Section, side: new HudCheckRow("Side", HudCheckState.Open), faultVisible: true,
            belt: "BLACKSITE RETRIEVAL // CLOSING", lethal: true);

        // A result publish: the source keeps the result alone; a result never carries an icon, rows, sections or a belt even if given them.
        source.Publish(MoonContractType.Whistleblower, Title, true, new HudCheckRow("Side", HudCheckState.Open), Fault,
            "CONTRACT COMPLETE +120", "BLACKSITE RETRIEVAL // CLOSING", true);
        HudContractCardState state = source.Current;
        check(changed == 2 && state.Title == Title && state.Result == "CONTRACT COMPLETE +120"
              && state.Objectives.Count == 0 && source.Rows.Count == 0 && !state.HasSide && state.Side.Text == null
              && state.Fault == null && state.BeltText == null && !state.BeltLethal && state.IconName == null,
            $"S10-CS6: the result card must publish the title and result alone (rows {state.Objectives.Count}, staged {source.Rows.Count}, side {state.HasSide}, fault '{state.Fault}', belt '{state.BeltText}').");

        source.PublishHidden();
        check(changed == 3 && state.Title == null && state.Result == null && state.Objectives.Count == 0 && !state.HasSide
              && state.Fault == null && state.BeltText == null && state.IconName == null,
            $"S10-CS6: Hide must publish the empty card (changed {changed}, title '{state.Title}', result '{state.Result}').");
        check(!source.PublishHidden() && changed == 3,
            $"S10-CS6: a second Hide must change nothing (changed {changed}).");

        // A fading Hide: the strip goes at once (the belt's pass means the strip shows); the rest stays until FadeOut ends.
        var fading = new ContractHudCardSource();
        fading.Rows.Add(new HudCheckRow("Escort the witness", HudCheckState.Open));
        Live(fading, Title, sideHeight: Section, side: new HudCheckRow("Side", HudCheckState.Open), faultVisible: true,
            belt: "BLACKSITE RETRIEVAL // CLOSING", lethal: true);
        int fadingChanged = 0;
        fading.Changed += () => fadingChanged++;
        HudContractCardState kept = fading.Current;
        check(fading.PublishBeltHidden() && fadingChanged == 1 && kept.BeltText == null && !kept.BeltLethal
              && kept.Title == Title && kept.IconName == "contract-whistleblower" && kept.Objectives.Count == 1
              && kept.HasSide && kept.Fault == Fault && !fading.PublishBeltHidden() && fadingChanged == 1,
            $"S10-CS6: a fading Hide must drop the belt alone, once, and keep the rest of the card (changed {fadingChanged}, belt '{kept.BeltText}', rows {kept.Objectives.Count}, side {kept.HasSide}).");
    }

    // ---- the Changed edge

    private static void ChangedFiresOncePerRealChange(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState current = source.Current;
        int changed = 0;
        HudCheckState seen = HudCheckState.Failed;
        source.Changed += () =>
        {
            changed++;
            seen = source.Current.Objectives.Count > 0 ? source.Current.Objectives[0].State : HudCheckState.Failed;
        };

        source.Rows.Add(new HudCheckRow("Locate the breaker boxes 1/3", HudCheckState.Open));
        check(source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, "BELT", false)
              && changed == 1 && seen == HudCheckState.Open,
            $"S10-CS7: the first publish must raise Changed once, after the state is in place (changed {changed}, seen {seen}).");

        // The same card recomputed: fresh but equal strings and rows, and null where empty was published.
        source.Rows.Clear();
        source.Rows.Add(new HudCheckRow(new string("Locate the breaker boxes 1/3".ToCharArray()), HudCheckState.Open));
        bool same = !source.Publish(MoonContractType.Whistleblower, new string(Title.ToCharArray()), false,
            new HudCheckRow("stale", HudCheckState.Done), string.Empty, string.Empty, new string("BELT".ToCharArray()), false);
        same &= !source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, "BELT", false);
        check(same && changed == 1,
            $"S10-CS7: an identical recompute must not raise Changed (changed {changed}).");

        source.Rows.Clear();
        source.Rows.Add(new HudCheckRow("Locate the breaker boxes 1/3", HudCheckState.Done));
        source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, "BELT", false);
        bool state = changed == 2 && seen == HudCheckState.Done;
        source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, "BELT", true);
        bool lethal = changed == 3 && current.BeltLethal;
        source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, null, true);
        bool beltGone = changed == 4 && current.BeltText == null && !current.BeltLethal;
        bool noBeltNoLethal = !source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null,
            string.Empty, true) && changed == 4;
        check(state && lethal && beltGone && noBeltNoLethal && ReferenceEquals(current, source.Current),
            $"S10-CS7: a row's state alone, the belt's severity alone and the belt's end must each raise Changed once, severity without a belt is no change, and Current stays one instance (changed {changed}).");
    }

    // ---- the card height

    private static void HeightIsThePrefabsLaidOutHeight(Action<bool, string> check)
    {
        var view = new PreferredView { Preferred = 300f };
        bool prefab = Bits(ContractHudCardSource.CardHeight(72f, view)) == Bits(300f)
            && Bits(ContractHudCardSource.CardHeight(1234.5f, view)) == Bits(300f);

        var restyled = new RestyleAttachment();
        bool other = true;
        foreach (float stock in new[] { 0f, 72f, 1234.5678f, -0f })
        {
            other &= Bits(ContractHudCardSource.CardHeight(stock, null)) == Bits(stock);
            other &= Bits(ContractHudCardSource.CardHeight(stock, restyled)) == Bits(stock);
        }

        view.Preferred = 0f;
        bool gone = Bits(ContractHudCardSource.CardHeight(72f, view)) == Bits(72f);
        check(prefab && other && gone,
            $"S10-CS8: under a prefab view the card height must be its laid-out height whether the stock height is below or above it; with no attachment, a restyling one or a gone view (0) the stock height bit for bit (prefab {prefab}, other {other}, gone {gone}).");
    }

    // ---- the manager re-measures a prefab card when SectionsRevision moves

    private static void SectionsRevisionMovesOnSectionTextAlone(Action<bool, string> check)
    {
        const string FindBattery = "FAILURE \u00B7 SHIP POWER: Find spare battery";
        var source = new ContractHudCardSource();
        var side = new HudCheckRow("Stabilise the pressure 0/3", HudCheckState.Open);
        source.Rows.Add(new HudCheckRow("Escort the witness", HudCheckState.Open));
        source.Publish(MoonContractType.Whistleblower, Title, true, side, FindBattery, null, "BELT", false);
        int start = source.SectionsRevision;

        // The ship-power step: the fault line alone grows, the main row stays.
        source.Publish(MoonContractType.Whistleblower, Title, true, side, Fault, null, "BELT", false);
        bool fault = source.SectionsRevision == start + 1;

        // Not the sections: an identical recompute, the belt, the main rows, the OPTIONAL row's state.
        source.Publish(MoonContractType.Whistleblower, Title, true, side, Fault, null, "BELT", false);
        source.Publish(MoonContractType.Whistleblower, Title, true, side, Fault, null, "BELT // CLOSING", true);
        source.Rows.Clear();
        source.Rows.Add(new HudCheckRow("Escort the witness to the ship", HudCheckState.Open));
        source.Publish(MoonContractType.Whistleblower, Title, true, side, Fault, null, "BELT // CLOSING", true);
        source.Publish(MoonContractType.Whistleblower, Title, true, new HudCheckRow(side.Text, HudCheckState.Done), Fault,
            null, "BELT // CLOSING", true);
        bool others = source.SectionsRevision == start + 1;

        source.Publish(MoonContractType.Whistleblower, Title, true, new HudCheckRow("Stabilise the pressure 1/3",
            HudCheckState.Done), Fault, null, "BELT // CLOSING", true);
        bool sideText = source.SectionsRevision == start + 2;
        source.Publish(MoonContractType.Whistleblower, Title, false, default, Fault, null, "BELT // CLOSING", true);
        bool sideGone = source.SectionsRevision == start + 3;
        check(fault && others && sideText && sideGone,
            $"S10-CS9: SectionsRevision must move once for a fault text change, an OPTIONAL text change and the OPTIONAL row leaving, and not for an identical publish, the belt, the main rows or the OPTIONAL row's state (fault {fault}, others {others}, side text {sideText}, side gone {sideGone}; moved {source.SectionsRevision - start}).");
    }

    // ---- the OPTIONAL row types in on a prefab card with the stock reveal

    private static void SideRevealPublishesTheVisibleCount(Action<bool, string> check)
    {
        const string Row = "W7B side reveal: a newly revealed side section publishes 0 visible characters to the card source";
        // PublishCardSource's count for the published slot: pending (or opening), typing at the stock count, else all.
        int pending = ContractHudSideRevealPolicy.CardVisibleCharacters(true, false, 99999);
        int pendingStale = ContractHudSideRevealPolicy.CardVisibleCharacters(true, false, 7);
        int typing = ContractHudSideRevealPolicy.CardVisibleCharacters(false, true, 7);
        int typingFirst = ContractHudSideRevealPolicy.CardVisibleCharacters(false, true, 0);
        int typingNegative = ContractHudSideRevealPolicy.CardVisibleCharacters(false, true, -3);
        int typed = ContractHudSideRevealPolicy.CardVisibleCharacters(false, true, int.MaxValue);
        int idle = ContractHudSideRevealPolicy.CardVisibleCharacters(false, false, 7);
        int idleAll = ContractHudSideRevealPolicy.CardVisibleCharacters(false, false, int.MaxValue);
        check(pending == 0 && pendingStale == 0 && typing == 7 && typingFirst == 0 && typingNegative == 0 && typed == -1
              && idle == -1 && idleAll == -1,
            $"{Row}: a pending or opening reveal must show none whatever the stock text holds, a typing one the stock count (never below 0), a finished typewriter (int.MaxValue) and no reveal all (-1) (pending {pending}/{pendingStale}, typing {typing}/{typingFirst}/{typingNegative}, typed {typed}, idle {idle}/{idleAll}).");

        var source = new ContractHudCardSource();
        int changed = 0;
        source.Changed += () => changed++;
        HudContractCardState state = source.Current;
        var side = new HudCheckRow("Photograph the statue 0/2", HudCheckState.Open);
        source.Rows.Add(new HudCheckRow("Escort the witness", HudCheckState.Open));
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, "BELT", false, pending);
        int start = source.SectionsRevision;
        bool first = changed == 1 && state.HasSide && state.Side.Text == side.Text && state.SideVisibleCharacters == 0;
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, "BELT", false, typing);
        bool seven = changed == 2 && state.SideVisibleCharacters == 7 && state.Side.Text == side.Text;
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, "BELT", false, typed);
        bool all = changed == 3 && state.SideVisibleCharacters == -1;
        bool still = !source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, "BELT", false, idle)
            && changed == 3;
        check(first && seven && all && still && source.SectionsRevision == start,
            $"{Row}: the same side row published at 0, 7 then all must raise Changed each time and carry each count, an identical publish none, and SectionsRevision must not move (first {first}, seven {seven}, all {all}, still {still}, revision moved {source.SectionsRevision - start}).");

        // Every other publish shows all: a fading Hide keeps the count it had; no side row, a result or the hidden card all.
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, "BELT", false, typing);
        bool beltKept = source.PublishBeltHidden() && state.SideVisibleCharacters == 7;
        source.Publish(MoonContractType.Whistleblower, Title, false, default, null, null, null, false, typing);
        bool noSide = state.SideVisibleCharacters == -1;
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, null, false, typing);
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, "CONTRACT COMPLETE +120", null, false, typing);
        bool result = state.SideVisibleCharacters == -1;
        source.Publish(MoonContractType.Whistleblower, Title, true, side, null, null, null, false, typing);
        source.PublishHidden();
        check(beltKept && noSide && result && state.SideVisibleCharacters == -1,
            $"{Row}: a fading Hide must keep the typing count, and a publish without a side row, a result card and the hidden card must each show all (belt {beltKept}, no side {noSide}, result {result}, hidden {state.SideVisibleCharacters}).");
    }

    // ---- a belt-only change re-reads a prefab card's height (RenderLivePanel's belt branch)

    private static void BeltChangeReadsThePrefabHeightAgain(Action<bool, string> check)
    {
        // A card sized at one line (120) while the prefab lays its objective out on two (168).
        const float Current = 120f;
        var view = new PreferredView { Preferred = 168f };
        float prefab = ContractHudCardSource.BeltChangedHeight(Current, view);
        bool reread = view.Reads == 1 && Bits(prefab) == Bits(168f);

        var restyled = new RestyleAttachment();
        bool kept = Bits(ContractHudCardSource.BeltChangedHeight(Current, null)) == Bits(Current)
            && Bits(ContractHudCardSource.BeltChangedHeight(Current, restyled)) == Bits(Current);

        view.Preferred = 0f;
        bool gone = Bits(ContractHudCardSource.BeltChangedHeight(Current, view)) == Bits(Current);
        check(reread && kept && gone,
            $"S10-CS10: a belt-only change must read a prefab card's height again and give it (once, 168 over the card's 120), while no attachment or a restyling one keeps the card's 120 and a gone prefab (0) keeps it too (reads {view.Reads}, prefab {prefab}, kept {kept}, gone {gone}).");
    }

    // ---- the step the card's goal line states (HudContractCardState.Goal, GoalContext, MarksDone, MarksTotal, Timer)

    private static void GoalIsTheStepWithItsContext(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.LguExorcism, LguContractObjectiveLines.Exorcism(true, "Zeholika", false, 1, 3, false));
        check(state.Goal == "Place the ritual items" && state.GoalContext == "DEMON \u00B7 ZEHOLIKA" && state.MarksDone == 1
              && state.MarksTotal == 3 && string.IsNullOrEmpty(state.Timer)
              && FirstRow(state) == "Place the ritual items \u00B7 DEMON \u00B7 ZEHOLIKA 1/3",
            $"S10-CS11: an Exorcism card must state the step's words, the demon's name as its context, marks 1/3 and no clock, its row unchanged ({Shown(state)}, row '{FirstRow(state)}').");

        Stage(source, MoonContractType.Whistleblower, new List<MoonContractObjective>
        {
            new MoonContractObjective("Find the <witness>", 0, 1, key: "wb.find"),
            new MoonContractObjective("Window <2:00>", 0, 1, kind: MoonContractObjectiveKind.Status, key: "wb.window"),
        });
        check(state.Goal == "Find the \u2039witness\u203a" && state.GoalContext == "Window \u20392:00\u203a" && state.MarksTotal == 0
              && state.MarksDone == 0 && string.IsNullOrEmpty(state.Timer),
            $"S10-CS11: a single step must keep a status row that is no countdown as its context, both escaped, with no marks and no clock ({Shown(state)}).");
    }

    private static void ContainmentWaveClockIsTheTimer(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.ContainmentBreach, new List<MoonContractObjective>
        {
            new MoonContractObjective("Survive wave 1", 1, 1, key: "containment.wave.1"),
            new MoonContractObjective("Survive wave 2 \u00B7 00:45", 0, 1, key: "containment.wave.2"),
            new MoonContractObjective("Survive wave 3 \u00B7 01:30", 0, 1, key: "containment.wave.3"),
        });
        check(state.Goal == "Survive wave 2" && string.IsNullOrEmpty(state.GoalContext) && state.Timer == "00:45"
              && state.MarksDone == 0 && state.MarksTotal == 0 && FirstRow(state) == "Survive wave 2 \u00B7 00:45",
            $"S10-CS12: a Containment wave's goal must be the wave without its clock, the clock the timer, no context or marks, its row unchanged ({Shown(state)}, row '{FirstRow(state)}').");
    }

    private static void DrillClockIsTheTimer(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.ShadowRaid, Drill(timer: true));
        check(state.Goal == "Wait for the drill to finish" && string.IsNullOrEmpty(state.GoalContext) && state.Timer == "00:45"
              && state.MarksTotal == 0 && FirstRow(state) == "Wait for the drill to finish \u00B7 DRILL \u00B7 00:45",
            $"S10-CS13: a Shadow Raid drill must leave the DRILL countdown out of the goal and its context and make its clock the timer, its row unchanged ({Shown(state)}, row '{FirstRow(state)}').");
    }

    private static void DefusalGoalMarksAndClock(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.LguDefusal, Defusal(LguContractObjectiveLines.DetonationText(false, false, 299.5f)));
        bool running = state.Goal == "Cut the wires" && state.GoalContext == "SERIAL \u00B7 AB12" && state.MarksDone == 0
            && state.MarksTotal == 3 && state.Timer == "04:59"
            && FirstRow(state) == "Cut the wires \u00B7 SERIAL \u00B7 AB12 \u00B7 DETONATION \u00B7 04:59 0/3";
        string runningShown = Shown(state);

        Stage(source, MoonContractType.LguDefusal, Defusal(LguContractObjectiveLines.DetonationText(false, false, -1f)));
        bool unreadable = state.Timer == "--:--" && state.Goal == "Cut the wires" && state.GoalContext == "SERIAL \u00B7 AB12";

        // A countdown row that reads a word: no clock, and still no part of the context.
        Stage(source, MoonContractType.LguDefusal, Defusal(LguContractObjectiveLines.DetonationText(false, true, 0f)));
        bool suspended = string.IsNullOrEmpty(state.Timer) && state.Goal == "Cut the wires"
            && state.GoalContext == "SERIAL \u00B7 AB12" && state.MarksTotal == 3;

        // The detonation fails the wires row: the same split as a live step, and the clock row reads DEVICE LOST.
        Stage(source, MoonContractType.LguDefusal, LguContractObjectiveLines.Defusal(true, "AB12",
            LguContractObjectiveLines.DetonationText(true, false, 0f), false, 1, 3, true));
        bool lost = state.Goal == "Cut the wires" && state.GoalContext == "SERIAL \u00B7 AB12" && state.MarksDone == 1
            && state.MarksTotal == 3 && string.IsNullOrEmpty(state.Timer) && state.Objectives.Count == 1
            && state.Objectives[0].Text == "Cut the wires 1/3" && state.Objectives[0].State == HudCheckState.Failed;
        check(running && unreadable && suspended && lost,
            $"S10-CS14: a Defusal step must read 'Cut the wires' with 'SERIAL \u00B7 AB12' as context, marks 0/3 and timer 04:59 ({runningShown}); an unreadable clock reads --:-- ({unreadable}); SUSPENDED gives no timer ({suspended}); a detonation keeps words, context and marks 1/3 with no timer, its failed row unchanged ({lost}; now {Shown(state)}).");
    }

    private static void ClockTickRaisesOneChange(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.LguDefusal, Defusal(LguContractObjectiveLines.DetonationText(false, false, 299.5f)));
        int changed = 0;
        source.Changed += () => changed++;
        string goal = state.Goal;
        string context = state.GoalContext;

        Stage(source, MoonContractType.LguDefusal, Defusal(LguContractObjectiveLines.DetonationText(false, false, 298.4f)));
        check(changed == 1 && state.Timer == "04:58" && state.Goal == goal && state.GoalContext == context
              && state.MarksDone == 0 && state.MarksTotal == 3,
            $"S10-CS15: a clock tick from 04:59 to 04:58 must raise Changed once and move the timer alone (changed {changed}, {Shown(state)}).");

        bool same = !Stage(source, MoonContractType.LguDefusal,
            Defusal(LguContractObjectiveLines.DetonationText(false, false, 298.9f)));
        check(same && changed == 1,
            $"S10-CS16: the same step staged again from a fresh list must raise no Changed (changed {changed}).");
    }

    private static void EmptyCardsClearTheStep(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        string clock = LguContractObjectiveLines.DetonationText(false, false, 299.5f);

        // PublishCardSource's sections-only card: no title and nothing staged.
        Stage(source, MoonContractType.LguDefusal, Defusal(clock));
        bool staged = !string.IsNullOrEmpty(state.Goal) && !string.IsNullOrEmpty(state.GoalContext)
            && state.MarksTotal == 3 && !string.IsNullOrEmpty(state.Timer);
        source.ClearStaged();
        Live(source, null, kind: MoonContractType.LguDefusal);
        bool sections = Cleared(state);

        Stage(source, MoonContractType.LguDefusal, Defusal(clock));
        source.Publish(MoonContractType.LguDefusal, "DEFUSAL", false, default, null, "CONTRACT COMPLETE +120", null, false);
        bool result = Cleared(state);

        Stage(source, MoonContractType.LguDefusal, Defusal(clock));
        source.PublishHidden();
        bool hidden = Cleared(state) && source.Step.Goal == null && source.Step.GoalContext == null
            && source.Step.Timer == null && source.Step.MarksTotal == 0;
        check(staged && sections && result && hidden,
            $"S10-CS17: a sections-only card, a result and Hide must each publish no goal, context, marks or timer (staged {staged}, sections {sections}, result {result}, hidden {hidden}; now {Shown(state)}).");
    }

    private static void AllCompleteAndSalvageSteps(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.None, new List<MoonContractObjective>());
        bool salvage = state.Goal == "Collect the scrap" && string.IsNullOrEmpty(state.GoalContext) && state.MarksTotal == 0
            && string.IsNullOrEmpty(state.Timer);
        string salvageShown = Shown(state);

        // The wires cut: every row closes and the clock reads SUSPENDED.
        Stage(source, MoonContractType.LguDefusal, LguContractObjectiveLines.Defusal(true, "AB12",
            LguContractObjectiveLines.DetonationText(false, true, 0f), true, 3, 3, false));
        bool done = state.Goal == ContractHudCardRows.AllComplete && string.IsNullOrEmpty(state.GoalContext)
            && state.MarksDone == 0 && state.MarksTotal == 0 && string.IsNullOrEmpty(state.Timer);
        check(salvage && done,
            $"S10-CS18: a salvage card's goal must read 'Collect the scrap' ({salvageShown}) and a finished contract's 'Objectives complete', with no context, marks or timer ({Shown(state)}).");
    }

    private static void BlackoutStepIsThePairsOpenRow(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.BlackoutAudit, Blackout(locate: 0, reset: 0), "BLACKOUT AUDIT");
        bool before = state.Goal == "Locate the breaker boxes" && state.MarksDone == 0 && state.MarksTotal == 3;

        Stage(source, MoonContractType.BlackoutAudit, Blackout(locate: 2, reset: 1), "BLACKOUT AUDIT");
        bool locating = state.Objectives.Count == 2 && state.Goal == "Locate the breaker boxes" && state.MarksDone == 2
            && state.MarksTotal == 3;

        Stage(source, MoonContractType.BlackoutAudit, Blackout(locate: 3, reset: 1), "BLACKOUT AUDIT");
        bool resetting = state.Objectives.Count == 2 && state.Goal == "Reset the breakers" && state.MarksDone == 1
            && state.MarksTotal == 3 && string.IsNullOrEmpty(state.Timer);
        check(before && locating && resetting,
            $"S10-CS19: the Blackout pair must state its first open row: locate 2/3 while boxes remain, then reset 1/3 once all 3 are found (before {before}, locating {locating}, rows {state.Objectives.Count}, {Shown(state)}).");
    }

    private static void AdvanceStepFollowsThePublishedRow(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        int changed = 0;
        source.Changed += () => changed++;
        var completed = new MoonContractObjective("Recover the samples", 3, 3, key: "wb.samples");
        var after = new List<MoonContractObjective>
        {
            completed,
            new MoonContractObjective("Escort the witness", 0, 1, key: "wb.escort"),
            new MoonContractObjective("Window 2:00", 0, 1, kind: MoonContractObjectiveKind.Status, key: "wb.window"),
        };

        // The completed row alone while its check lands: its full count lit.
        source.Step = ContractHudCardRows.Advance(completed, false, MoonContractType.Whistleblower, after, source.Rows);
        Live(source, Title);
        bool landing = changed == 1 && state.Objectives.Count == 1 && state.Goal == "Recover the samples"
            && string.IsNullOrEmpty(state.GoalContext) && state.MarksDone == 3 && state.MarksTotal == 3;
        string landingShown = Shown(state);

        source.Step = ContractHudCardRows.Advance(completed, true, MoonContractType.Whistleblower, after, source.Rows);
        Live(source, Title);
        bool next = changed == 2 && state.Goal == "Escort the witness" && state.GoalContext == "Window 2:00"
            && state.MarksDone == 0 && state.MarksTotal == 0 && state.Objectives.Count == 2;
        check(landing && next,
            $"S10-CS20: an advance must state the completed row while it lands, marks 3/3 ({landingShown}), then the next row's publish must replace it ({Shown(state)}, changed {changed}).");
    }

    private static void FailedStatusRowIsItsText(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.Payload, new List<MoonContractObjective>
        {
            new MoonContractObjective("PAYLOAD \u00B7 WRITTEN OFF", 0, 1, true, MoonContractObjectiveKind.Status, key: "payload.status"),
            new MoonContractObjective("Push the cart to the ship", 0, 1, key: "payload.push"),
        });
        bool payload = state.Goal == "PAYLOAD \u00B7 WRITTEN OFF" && string.IsNullOrEmpty(state.GoalContext)
            && state.MarksTotal == 0 && string.IsNullOrEmpty(state.Timer);
        string payloadShown = Shown(state);

        Stage(source, MoonContractType.Payload, new List<MoonContractObjective>
        {
            new MoonContractObjective("BLACKSITE TEAM LEFT WITH THE CART", 0, 2, true, MoonContractObjectiveKind.Status,
                key: "payload.blacksite", lost: true),
        });
        bool cart = state.Goal == "BLACKSITE TEAM LEFT WITH THE CART" && state.MarksDone == 0 && state.MarksTotal == 0;

        Stage(source, MoonContractType.ShadowRaid, new List<MoonContractObjective>
        {
            new MoonContractObjective("DRIVE LOST", 0, 1, true, MoonContractObjectiveKind.Status, key: "shadow.blacksite", lost: true),
            new MoonContractObjective("Recover the hard drive", 0, 1, true, key: "shadow.drive"),
        });
        bool drive = state.Goal == "DRIVE LOST" && string.IsNullOrEmpty(state.GoalContext) && state.MarksTotal == 0;
        check(payload && cart && drive,
            $"S10-CS21: a failed status row must state its own text with no context, marks or timer ({payloadShown}; cart {cart}; drive {drive}, {Shown(state)}).");
    }

    private static void StepMembersDefaultEmpty(Action<bool, string> check)
    {
        var fresh = new HudContractCardState();
        HudContractCardState unpublished = new ContractHudCardSource().Current;
        ContractHudCardStep none = default;
        check(fresh.Goal == null && fresh.GoalContext == null && fresh.MarksDone == 0 && fresh.MarksTotal == 0
              && fresh.Timer == null && Cleared(unpublished) && unpublished.Goal == null && none.Goal == null
              && none.GoalContext == null && none.MarksTotal == 0 && none.Timer == null,
            $"S10-CS22: a new card state, an unpublished source and the default step must hold no goal, context, marks or timer ({Shown(fresh)}).");
    }

    private static void LongTextsCrossWhole(Action<bool, string> check)
    {
        const string LongStep = "Lure a monster onto the platform and drop the cage before it wakes";
        string serial = "SERIAL \u00B7 " + LguContractObjectiveLines.StatusValue("an-448-zeholika-northwing");
        string fault = ContractHudCardRows.Fault(SideObjectiveLocalPolicy.ShipPowerTitle, ContractHudCardRows.Row(
            new MoonContractObjective("Carry the spare battery from the far end of the facility to the ship's breaker panel",
                0, 1, key: "shippower.carry")));
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        source.Step = ContractHudCardRows.Live(MoonContractType.LguDefusal, new List<MoonContractObjective>
        {
            new MoonContractObjective(LongStep, 0, 1, key: "lgu.lure"),
            new MoonContractObjective(serial, 0, 1, kind: MoonContractObjectiveKind.Status, key: "lgu.defusal.serial"),
        }, source.Rows);
        source.Publish(MoonContractType.LguDefusal, "DEFUSAL", false, default, fault, null, null, false);
        check(state.Fault == fault && fault.Length > 80 && state.Goal == LongStep && state.GoalContext == serial,
            $"S10-CS23: a long fault, goal and context must cross whole, as their sources state them; cutting them is the theme's (fault '{state.Fault}', {Shown(state)}).");
    }

    private static void LateTimerMovesTheTimerAlone(Action<bool, string> check)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, MoonContractType.ShadowRaid, Drill(timer: false));
        bool before = state.Goal == "Wait for the drill to finish" && string.IsNullOrEmpty(state.Timer);
        int changed = 0;
        source.Changed += () => changed++;
        string goal = state.Goal;
        string context = state.GoalContext;

        Stage(source, MoonContractType.ShadowRaid, Drill(timer: true));
        check(before && changed == 1 && state.Timer == "00:45" && state.Goal == goal && state.GoalContext == context
              && state.MarksDone == 0 && state.MarksTotal == 0,
            $"S10-CS24: a drill countdown that appears after the first publish must set the timer alone with one Changed (before {before}, changed {changed}, {Shown(state)}).");
    }

    private static void AdvanceLandsUnderTheLiveClock(Action<bool, string> check)
    {
        string clock = LguContractObjectiveLines.DetonationText(false, false, 299.5f);
        List<MoonContractObjective> found = LguContractObjectiveLines.Defusal(true, "AB12", clock, false, 0, 3, false);
        bool defusal = AdvanceKeepsTheClock(MoonContractType.LguDefusal,
            LguContractObjectiveLines.Defusal(false, "AB12", clock, false, 0, 3, false), found, found[0], "04:59", 0,
            out string defusalShown);

        // Mounting the drill starts its countdown in the poll that completes the mount.
        List<MoonContractObjective> mounted = Drill(timer: true);
        bool drill = AdvanceKeepsTheClock(MoonContractType.ShadowRaid, Drill(timer: false, mounted: false), mounted, mounted[1],
            "00:45", 1, out string drillShown);
        check(defusal && drill,
            $"S10-CS25: an advance's first beat must state the completed row (its goal, no marks, its done row alone) under the contract's live clock, which the next row's beat keeps: a Defusal's found device keeps DETONATION's 04:59 with no Changed for the timer ({defusalShown}); a drill mount states the DRILL countdown its poll starts, 00:45, once ({drillShown}; defusal {defusal}, drill {drill}).");
    }

    // The live card, then AnimateObjectiveAdvance's two beats: the completed row alone, then it over the next row. True when both beats
    // read clock, the first states the completed row and the timer moves only starts times across them.
    private static bool AdvanceKeepsTheClock(MoonContractType kind, List<MoonContractObjective> before, List<MoonContractObjective> after,
        MoonContractObjective completed, string clock, int starts, out string landingShown)
    {
        var source = new ContractHudCardSource();
        HudContractCardState state = source.Current;
        Stage(source, kind, before);
        int changed = 0;
        int moves = 0;
        string timer = state.Timer;
        source.Changed += () =>
        {
            changed++;
            if (state.Timer != timer)
            {
                moves++;
                timer = state.Timer;
            }
        };

        source.Step = ContractHudCardRows.Advance(completed, false, kind, after, source.Rows);
        Live(source, Title, kind: kind);
        bool landing = changed == 1 && state.Timer == clock && state.Goal == completed.Text
            && string.IsNullOrEmpty(state.GoalContext) && state.MarksTotal == 0 && state.Objectives.Count == 1
            && state.Objectives[0].Text == completed.Text && state.Objectives[0].State == HudCheckState.Done;
        landingShown = Shown(state);

        source.Step = ContractHudCardRows.Advance(completed, true, kind, after, source.Rows);
        Live(source, Title, kind: kind);
        return landing && changed == 2 && state.Timer == clock && state.Goal != completed.Text && moves == starts;
    }

    // ---- the manager's publish, beat by beat (ContractHUDManager.CardSource.cs PublishCardSource)

    // A live card: the title, the staged rows, the OPTIONAL row while its section has height, the FAULT row
    // while its section has height, the belt's pass.
    private static bool Live(ContractHudCardSource source, string title, float sideHeight = 0f, HudCheckRow side = default,
        bool faultVisible = false, string belt = null, bool lethal = false,
        MoonContractType kind = MoonContractType.Whistleblower) =>
        source.Publish(kind, title, sideHeight > 0f, side, faultVisible ? Fault : null, null, belt, belt != null && lethal);

    // ContractHUDManager's live beat: the rows and the step they state staged together, then the live publish.
    private static bool Stage(ContractHudCardSource source, MoonContractType kind,
        IReadOnlyList<MoonContractObjective> objectives, string title = Title)
    {
        source.Step = ContractHudCardRows.Live(kind, objectives, source.Rows);
        return Live(source, title, kind: kind);
    }

    // The Defusal card while the wires stay to cut (0/3), its countdown row reading detonation.
    private static List<MoonContractObjective> Defusal(string detonation) =>
        LguContractObjectiveLines.Defusal(true, "AB12", detonation, false, 0, 3, false);

    // The Shadow Raid drill, mounted (holding the container) unless not, with its countdown row above the hold step while timer.
    private static List<MoonContractObjective> Drill(bool timer, bool mounted = true)
    {
        var objectives = new List<MoonContractObjective>
        {
            new MoonContractObjective("Collect the drill from the drop ship", 1, 1, key: "shadow.drill.collect"),
            new MoonContractObjective("Drop the drill in front of the container", mounted ? 1 : 0, 1, key: "shadow.drill.mount"),
            new MoonContractObjective("Wait for the drill to finish", 0, 1, key: "shadow.drill.hold"),
            new MoonContractObjective("Recover the hard drive", 0, 1, key: "shadow.drive"),
        };
        if (timer)
            objectives.Insert(2, new MoonContractObjective("DRILL \u00B7 00:45", 0, 1, kind: MoonContractObjectiveKind.Status,
                key: "shadow.drill.timer"));
        return objectives;
    }

    private static bool Cleared(HudContractCardState state) => string.IsNullOrEmpty(state.Goal)
        && string.IsNullOrEmpty(state.GoalContext) && state.MarksDone == 0 && state.MarksTotal == 0
        && string.IsNullOrEmpty(state.Timer);

    private static string FirstRow(HudContractCardState state) =>
        state.Objectives.Count > 0 ? state.Objectives[0].Text : null;

    private static string Shown(HudContractCardState state) =>
        $"goal '{state.Goal}', context '{state.GoalContext}', marks {state.MarksDone}/{state.MarksTotal}, timer '{state.Timer}'";

    private static List<MoonContractObjective> Blackout(int locate, int reset) => new List<MoonContractObjective>
    {
        new MoonContractObjective("Locate the breaker boxes", locate, 3, key: "blackout.locate"),
        new MoonContractObjective("Reset the breakers", reset, 3, key: "blackout.breakers"),
    };

    private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

    /// <summary>
    /// A prefab card reporting <see cref="Preferred"/> as its laid-out height (0 once the instance is gone), counting
    /// the reads.
    /// </summary>
    private sealed class PreferredView : HudSurfaceAttachment, IHudContractCardView
    {
        internal float Preferred;
        internal int Reads;

        public float PreferredHeight
        {
            get
            {
                Reads++;
                return Preferred;
            }
        }
        public bool HeightIsProvisional => false;
        public void SetTitle(string text, Sprite icon) { }
        public void SetObjective(int index, string text, HudCheckState state, bool active) { }
        public void SetSide(string text, HudCheckState state, bool active) { }
        public void SetSideVisibleCharacters(int count) { }
        public void SetFault(string text, bool active) { }
        public void SetResult(string text, bool active) { }
        public RectTransform BeltDock => null;
        public void SetBeltShown(bool shown) { }
        public void PlayIntro() { }
        public void PlayHide() { }
        public override void Dispose() { }
    }

    /// <summary>A theme that restyles Contracted's own card: an attachment, but no prefab view.</summary>
    private sealed class RestyleAttachment : HudSurfaceAttachment
    {
        public override void Dispose() { }
    }
}
