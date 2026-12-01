using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;
using RoundEndParam = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndParam;

// #1523 G3b: the round-end card (one shared RoundEnd instance per card root) against a prefab built from the real
// contract table and a code-built vanilla HUD: EndgameStats with its report, XP and fines pages (each a CanvasGroup the
// row sets as vanilla's clips would) and GameOverScreen. Every message starts with its row id (R1:) so a failure names
// its row.
internal static class HudRoundEndRows
{
    private const string SettledFooterValues = "$340,SUCCESS,1,$1100,A";
    // #1684 S5: Contracted's meter slots, SCRAP 0, CONTRACT 1, DEATHS 2, QUOTA 3 and GRADE 5 (slot 4 unused), the
    // slots its reveal cues in order.
    private static readonly int[] ContractedSlots = { 0, 1, 2, 3, RoundEndPath.GradeCell };
    // #1523 G3l: the prefix of every line the card logs through Core's log.
    private const string CardLog = "[Y4NGZCore] [RoundEndCard] ";

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            EachTenantReplaysOnlyItsOwnPanel(check);
            ColumnNotesSplitTheShiftTotalAndCapByRowCount(check);
            ColumnNotesDropCoronersCauseOfDeathHeading(check);
            SourceCountsEveryFilledStockRow(check);
            FooterDrawsTheGradeCellOnlyWithAGrade(check);
            OutcomeStampFollowsTheOwnersLayer(check);
            GradeOverrideOutranksTheVanillaGrade(check);
            AllDeadDrawsOnlyTheScrapLaneWhileTheThemeReportsTheLoss(check);
            PanelsFollowVanillaPageVisibility(check);
            ReactivatedCardReplaysEveryTenant(check);
            TenantsShareOneCardAndTheLastReleaseRestoresStock(check);
            ThemeSwitchHandsEveryRoundEndStockChildBack(check);
            WrittenLabelsRenderRichTextWithoutStrippingXpTags(check);
            RequiredOnlyAnimatorKeepsTheReportSettled(check);
            SettledAttachmentReleasesTheRevealBool(check);
            SharedReportAndXpPlayOneReveal(check);
            RepublishedReportKeepsTransientValuesUntilEnd(check);
            LateReportAttachmentDoesNotJoinTheReveal(check);
            ThemeSwitchDoesNotResumeTheReveal(check);
            ReactivatedReportSettlesTheReveal(check);
            AbandonedAndReplacedReportsSettleTheReveal(check);
            PendingRevealStartsBeforeTheFirstTile(check);
            PendingRevealDropsWhenATileCueArrives(check);
            HiddenReportPageSettlesTheReveal(check);
            HideCueSettlesTheReveal(check);
            RevealBegunBeforeTheReportShowsRunsOnceShown(check);
            HidingTheReportDropsAPendingReveal(check);
            XpPanelCuesItsEntranceAndARankChange(check);
            ThemeReplacementMidXpDoesNotReplayItsEntrance(check);
            ReplacingBeginHidesTheOldRevealsTiles(check);
            XpDetailLinesReadTheEntry(check);
            XpDetailLinesHideWhileUnknown(check);
            RankTextTakesTheThemesTierColor(check);
            PromoteFiresOncePerPromotedEntry(check);
            ThemeReplacementMidXpDoesNotReplayThePromotion(check);
            PrefabWithoutXpDetailLinesSkipsThem(check);
            DroppedHideCannotLeaveTheCardDrawn(check);
            CueHiddenXpPageStaysOutWhileVisible(check);
            XpHandBackHidesTheCardOverAVisibleLevelUpPage(check);
            RoundEndEndsTheReportAndXpPresentations(check);
            SettledHiddenCardIsLeftAlone(check);
            ShowCueRereadsThePageGroupChain(check);
            CardLogsEveryMoveAndOneReassertPerHideEpisode(check);
            CardBoundOverClosedPagesStartsUndrawn(check);
            SettledHiddenOverADrawnRootIsZeroed(check);
            ContractedEndXpHidesTheCardOverHeldPages(check);
            ThemeSwitchedOnAfterTheRoundKeepsTheCardUndrawn(check);
            // #1789 (W4B): the card's stock hold through the round-end window, the failsafe and child-group claims.
            ShownCardPutsARaisedStockGroupBackInOneFrame(check);
            ShownCardDisablesARaisedStockGraphicInOneFrame(check);
            ForceRestoreKeepsTheCardsStockClaim(check);
            ChildGroupsClaimEveryChildOnTheFillRefresh(check);
            StockHoldWaitsOutsideTheRoundEndWindow(check);
            // #1882: Y4NGZUI's real binding over the card: a MoreCompany report handed back, across the round boundary.
            StockReportHandsEveryMoreCompanySlotBackReadable(check);
            RoundBoundaryBetweenStockAndThemedReports(check);
            // The report renderer's row capacity: the source imports and keeps as many rows as the bound renderer declares.
            DefaultCapacityKeepsFourRows(check);
            DeclaredCapacityImportsEveryRowInSlotOrder(check);
            OwnersThatDeclareTakeTheRenderersCapacity(check);
            LargerReportReadAgainAllocatesNothingAndClearEmptiesEveryRow(check);
            // The wipe stamps on vanilla's all-dead picture and the card's AllDead lanes.
            HudRoundEndStampRows.Run(check);
        }
        finally
        {
            HUDManager.Instance = null;
            StartOfRound.Instance = null;
        }
    }

    private static void EachTenantReplaysOnlyItsOwnPanel(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;

        check((object)card != null && f.ReportSlot.Attachment is IHudRoundEndView
            && Text(card, RoundEndPath.Title) == "PERFORMANCE REPORT" && ActiveRows(card) == "0,1,2"
            && Text(card, RowChild(0, RoundEndPath.Name)) == "Ava"
            && Text(card, RowChild(0, RoundEndPath.Notes)) == "* Most profitable"
            && !Get<TextMeshProUGUI>(card, RowChild(0, RoundEndPath.Total)).gameObject.activeSelf
            && Text(card, RowChild(1, RoundEndPath.Name)) == "Bo" && Text(card, RowChild(2, RoundEndPath.Name)) == "Cy",
            "R1: the Report tenant must draw the title and one row per named vanilla slot in slot order (the blank slot skipped, Row3 inactive), notes as vanilla wrote them less the trailing line break and (#1523 G3h column form) its Notes: heading, with no shift total.");
        Image alive = Get<Image>(card, RowChild(0, RoundEndPath.State));
        Image dead = Get<Image>(card, RowChild(1, RoundEndPath.State));
        Image missing = Get<Image>(card, RowChild(2, RoundEndPath.State));
        check(alive.enabled && ReferenceEquals(alive.sprite, f.Alive) && dead.enabled && ReferenceEquals(dead.sprite, f.ThemeDead)
            && missing.enabled && ReferenceEquals(missing.sprite, f.Missing),
            "R1: a row's state icon must be the theme's sprite for its state name when the theme has one (dead), else vanilla's icon (alive, missing).");
        check(Text(card, RoundEndPath.Rank) == null && Text(card, RoundEndPath.XpValue) == null
            && Text(card, RoundEndPath.FinesTitle) == null && Text(card, RoundEndPath.FiredTitle) == null,
            "R1: the Report tenant must write none of the XpRank, Fines or Fired fields, though its source already holds the XP values.");

        f.XpSlot.Bind(f.LevelUp);
        check(Text(card, RoundEndPath.Rank) == "Intern" && Text(card, RoundEndPath.XpValue) == "120 EXP"
            && Get<Image>(card, RoundEndPath.XpFill).fillAmount == 0.25f && Text(card, RoundEndPath.FinesTitle) == null,
            "R1: binding the XP page must draw its rank, counter and meter on the same card and still leave the fines unwritten.");

        f.FillFines();
        f.Source.ReadFines(f.Hud);
        f.FinesSlot.Bind(f.Penalty);
        check(UnityEngine.Object.Instantiated.Count == 1 && Text(card, RoundEndPath.FinesTitle) == "FINES"
            && Text(card, RoundEndPath.FinesLine) == "1 casualties: -20%\n(0 bodies recovered)"
            && Text(card, RoundEndPath.FinesTotal) == "DUE: $64",
            "R1: the fines tenant must draw the Penalty page's header, line and total on the same card.");

        // The source changes: a second vanilla read with other notes, then the owner's layer on Bo's vanilla slot (2).
        f.Notes[0].text = "Notes: \n* Took the most damage\n";
        f.Source.ReadReport(f.Hud);
        bool reread = Text(card, RowChild(0, RoundEndPath.Notes)) == "* Took the most damage";
        f.Source.SetReportOverride("CONTRACT REPORT", new[] { null, null, "Bo carried the team" }, null, null, null, false);
        bool layered = Text(card, RoundEndPath.Title) == "CONTRACT REPORT"
            && Text(card, RowChild(1, RoundEndPath.Notes)) == "Bo carried the team"
            && Text(card, RowChild(0, RoundEndPath.Notes)) == "* Took the most damage";
        f.Source.ReadReport(f.Hud);
        check(reread && layered && Text(card, RoundEndPath.Title) == "CONTRACT REPORT"
            && Text(card, RowChild(1, RoundEndPath.Notes)) == "Bo carried the team",
            "R1: a source change must replay the report; the owner's title and its notes for one vanilla slot must replace only that row's notes and survive the next vanilla read.");
        f.Unbind();
    }

    // #1523 G3h: a prefab with RowN/Total takes the column form; one without keeps the notes whole.
    private static void ColumnNotesSplitTheShiftTotalAndCapByRowCount(Action<bool, string> check)
    {
        // Contracted's ledger block as PerformanceReportXpLedger.ComposeNotes closes it (the 2026-10-25 playtest's).
        const string ledger = "Notes:\n> Found $390 of scrap: 21 XP\n> Delivered $342: 86 XP\n> Survived the shift: 32 XP\n> Shift total: 139 XP";
        const string nine = "Notes:\n> a: 1 XP\n> b: 1 XP\n> c: 1 XP\n> d: 1 XP\n> e: 1 XP\n> f: 1 XP\n> g: 1 XP\n> h: 1 XP\n> Other: 9 XP\n> Shift total: 17 XP";
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        f.Source.SetReportOverride("BLACKOUT AUDIT", new[] { ledger, null, nine }, null, null, null, false);
        TextMeshProUGUI total0 = Get<TextMeshProUGUI>(card, RowChild(0, RoundEndPath.Total));
        TextMeshProUGUI total1 = Get<TextMeshProUGUI>(card, RowChild(1, RoundEndPath.Total));
        check(Text(card, RowChild(0, RoundEndPath.Notes)) == "> Found $390 of scrap: 21 XP\n> Delivered $342: 86 XP\n> Survived the shift: 32 XP"
            && total0.gameObject.activeSelf && total0.text == "SHIFT TOTAL  139 XP",
            "R1b: a column's notes must drop the Notes: heading and move the closing shift total line to Total as SHIFT TOTAL  N XP, not repeat it.");
        check(Text(card, RowChild(1, RoundEndPath.Notes)) == "> a: 1 XP\n> b: 1 XP\n> c: 1 XP\n> d: 1 XP\n> e: 1 XP\n+4 more"
            && total1.gameObject.activeSelf && total1.text == "SHIFT TOTAL  17 XP",
            "R1b: with three rows a column must cap its notes at 6 lines, the sixth reading +N more for the lines it drops.");

        // Two players leave the report (their slots blank): Bo's column alone takes the one-row cap of 10 lines.
        f.Names[0].text = string.Empty;
        f.Names[3].text = string.Empty;
        f.Source.ReadReport(f.Hud);
        check(ActiveRows(card) == "0" && Text(card, RowChild(0, RoundEndPath.Name)) == "Bo"
            && Text(card, RowChild(0, RoundEndPath.Notes)) == "> a: 1 XP\n> b: 1 XP\n> c: 1 XP\n> d: 1 XP\n> e: 1 XP\n> f: 1 XP\n> g: 1 XP\n> h: 1 XP\n> Other: 9 XP"
            && Text(card, RowChild(0, RoundEndPath.Total)) == "SHIFT TOTAL  17 XP",
            "R1b: one row must lift the cap to 10 lines, so nine note lines show whole.");
        f.Unbind();

        var g = new Fixture(columnForm: false);
        g.FillReport();
        g.Source.ReadReport(g.Hud);
        g.ReportSlot.Bind(g.Endgame);
        g.Source.SetReportOverride("BLACKOUT AUDIT", new[] { ledger }, null, null, null, false);
        check(Text(g.Card, RowChild(0, RoundEndPath.Notes)) == ledger,
            "R1b: a prefab without RowN/Total (the h9 bundle) must keep the owner's notes whole, heading and shift total included.");
        g.Unbind();
    }

    // #1882: Coroner 2.4.2's notes (Strings_en-us.xml): its default replaces a dead player's notes with "Cause of Death: \n*
    // <cause>\n", with that option off the cause follows vanilla's heading, and a living player may get a funny note.
    private static void ColumnNotesDropCoronersCauseOfDeathHeading(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Notes[0].text = "Notes: \n* The goofiest goober.\n";
        f.Notes[2].text = "Cause of Death: \n* Had their neck snapped by a Bracken.\n";
        f.Notes[3].text = "Notes: \nCause of Death:\n* Nobody cared who they were until they put on the Mask.";
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        check(Text(card, RowChild(0, RoundEndPath.Notes)) == "* The goofiest goober."
            && Text(card, RowChild(1, RoundEndPath.Notes)) == "* Had their neck snapped by a Bracken."
            && Text(card, RowChild(2, RoundEndPath.Notes)) == "* Nobody cared who they were until they put on the Mask.",
            "R1c: a column must drop Coroner's Cause of Death: heading alone or under vanilla's Notes: heading and keep its * cause line, and a funny note under Notes: must read as its bullet alone.");

        f.Notes[0].text = "Notes: \nCause of Death: Mauled\n";
        f.Notes[2].text = "cause of death:\n* Mauled by a Bracken.\n";
        f.Notes[3].text = "Notes: \n* Most profitable\nCause of Death:\n* Mauled by a Bracken.\n";
        f.Source.ReadReport(f.Hud);
        check(Text(card, RowChild(0, RoundEndPath.Notes)) == "Cause of Death: Mauled"
            && Text(card, RowChild(1, RoundEndPath.Notes)) == "* Mauled by a Bracken."
            && Text(card, RowChild(2, RoundEndPath.Notes)) == "* Most profitable\nCause of Death:\n* Mauled by a Bracken.",
            "R1c: a Cause of Death: line carrying more than the heading must stay, the heading must drop in any case, and a heading below the first body line must stay.");
        f.Unbind();
    }

    // #1882: MoreCompany grows vanilla's report arrays past four; the source counts every filled slot while the card
    // imports four, and hands the report to stock past four under every theme (the report outgrows the card).
    private static void SourceCountsEveryFilledStockRow(Action<bool, string> check)
    {
        var f = new Fixture(stockSlots: 8);
        HudRoundEndState state = f.Source.Current;
        f.FillNames("Ava", "Bo", "Cy", "Di", "Ed", "Fay", "Gus", "Hal");
        f.Source.ReadReport(f.Hud);
        check(f.Source.FilledStockRows == 8 && f.Source.HandsReportToStock && state.RowCount == RoundEndPath.RowCount
            && state.Rows[0].Name == "Ava" && state.Rows[3].Name == "Di" && state.Rows[3].Slot == 3,
            "R33: eight filled stock slots must count 8 and hand the report to stock under a card theme, while the card still imports the first four rows in slot order.");

        f.FillNames("Ava", "Bo", "Cy", "Di", "Ed");
        f.Source.ReadReport(f.Hud);
        bool five = f.Source.FilledStockRows == 5 && f.Source.HandsReportToStock && state.RowCount == RoundEndPath.RowCount;
        f.FillNames("Ava", "Bo", "Cy", "Di");
        f.Source.ReadReport(f.Hud);
        bool four = f.Source.FilledStockRows == 4 && !f.Source.HandsReportToStock && state.RowCount == 4;
        f.FillNames("Ava", string.Empty, "Bo", " ", "Cy", string.Empty, string.Empty, "Di");
        f.Source.ReadReport(f.Hud);
        check(five && four && f.Source.FilledStockRows == 4 && !f.Source.HandsReportToStock && state.RowCount == 4
            && state.Rows[1].Slot == 2 && state.Rows[3].Slot == 7,
            "R33: five filled rows must hand the report to stock; four must not, whether in the first four slots or spread over eight with blank and whitespace names between, each row keeping its stock index.");

        f.FillNames("Ava", "Bo", "Cy", "Di", "Ed", "Fay");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        f.Source.ReadReport(f.Hud);
        bool vanilla = f.Source.FilledStockRows == 6 && f.Source.HandsReportToStock;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        bool hairline = f.Source.HandsReportToStock;
        f.Source.Clear();
        check(vanilla && hairline && f.Source.FilledStockRows == 0 && !f.Source.HandsReportToStock,
            "R33: the hand-back must not depend on the theme: an overflowing report read under Vanilla hands back to stock and still does once Hairline is active, and Clear must reset the count to 0.");
        f.Unbind();
    }

    // No renderer declares a capacity (Hairline's card): 4, 5, 6 and 8 filled rows import four into a four-row pool and
    // hand back past four, as before the capacity existed.
    private static void DefaultCapacityKeepsFourRows(Action<bool, string> check)
    {
        var f = new Fixture(stockSlots: 8);
        HudRoundEndRowCapacity.ResetForTests();
        HudRoundEndState state = f.Source.Current;
        var got = new List<string>();
        foreach (int filled in new[] { 4, 5, 6, 8 })
        {
            f.FillNames(CrewNames(filled));
            f.Source.ReadReport(f.Hud);
            got.Add(filled + ":" + f.Source.FilledStockRows + "/" + state.RowCount + "/" + state.Rows.Count + "/" + f.Source.HandsReportToStock
                + "/" + state.Rows[3].Name);
        }
        check(HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default
                && string.Join(" ", got) == "4:4/4/4/False/P3 5:5/4/4/True/P3 6:6/4/4/True/P3 8:8/4/4/True/P3",
            "R36: without a renderer declaring a row capacity the source must import the first four rows into a four-row pool and hand 5, 6 and 8 filled rows to stock (got " + string.Join(" ", got) + ").");
        f.Unbind();
    }

    // Immersive's report renderer declares 50 rows while Y4NGZUI owns the report: every filled row up to 50 imports in slot
    // order with its name, notes and state, and the report stays themed; 51 hands back; declarations clamp to 4..50.
    private static void DeclaredCapacityImportsEveryRowInSlotOrder(Action<bool, string> check)
    {
        var f = new Fixture(stockSlots: 64);
        var renderer = new CapacityRenderer(HudRoundEndRowCapacity.Max);
        UseImmersiveReport(renderer);
        Sprite[] icons = { f.Alive, f.Dead, f.Missing };
        string[] stateNames = { HudRoundEndState.StateAlive, HudRoundEndState.StateDead, HudRoundEndState.StateMissing };
        HudRoundEndState state = f.Source.Current;
        var wrong = new List<string>();
        foreach (int rows in new[] { 5, 8, 16, 50 })
        {
            FillSpreadRows(f, rows, icons, "\n");
            f.Source.ReadReport(f.Hud);
            bool ok = state.RowCount == rows && f.Source.FilledStockRows == rows && !f.Source.HandsReportToStock;
            for (int r = 0; ok && r < rows; r++)
            {
                HudRoundEndRow row = state.Rows[r];
                ok = row.Slot == SpreadSlot(r) && row.Name == "P" + r && row.Notes == "Notes: \n* row " + r
                    && row.StateName == stateNames[r % 3] && ReferenceEquals(row.State, icons[r % 3]);
            }
            if (!ok)
                wrong.Add(rows + " (RowCount " + state.RowCount + ", filled " + f.Source.FilledStockRows + ")");
        }
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Max
                && wrong.Count == 0,
            "R37: a report renderer declaring 50 rows while Y4NGZUI owns the report must import 5, 8, 16 and 50 filled rows whole, in slot order past a blank slot, each with its name, trimmed notes, state icon and state name, and not hand them to stock (wrong: " + string.Join(", ", wrong) + ").");

        FillSpreadRows(f, HudRoundEndRowCapacity.Max + 1, icons, "\n");
        f.Source.ReadReport(f.Hud);
        bool overflow = f.Source.FilledStockRows == HudRoundEndRowCapacity.Max + 1 && f.Source.HandsReportToStock
            && state.RowCount == HudRoundEndRowCapacity.Max && state.Rows.Count == HudRoundEndRowCapacity.Max
            && state.Rows[HudRoundEndRowCapacity.Max - 1].Name == "P49";
        renderer.MaxReportRows = 80;
        int above = HudRoundEndRowCapacity.Current;
        renderer.MaxReportRows = 2;
        int below = HudRoundEndRowCapacity.Current;
        check(overflow && above == HudRoundEndRowCapacity.Max && below == HudRoundEndRowCapacity.Default,
            $"R38: 51 filled rows must import the first 50 and hand the report to stock, and a declaration must clamp to 4..50 (80 read {above}, 2 read {below}).");
        HudRoundEndRowCapacity.ResetForTests();
        f.Unbind();
    }

    // The renderer's capacity counts only for an owner that honours it: Y4NGZUI, or a third party that declared itself (a
    // Contracted build from before the capacity never declares). A stock owner and a renderer without it keep four; a
    // renderer swapped mid-report for one without it hands the report already read back to stock without a new read.
    private static void OwnersThatDeclareTakeTheRenderersCapacity(Action<bool, string> check)
    {
        var f = new Fixture(stockSlots: 8);
        StubThemePackage package = UseImmersiveReport(new CapacityRenderer(HudRoundEndRowCapacity.Max));
        HudRoundEndState state = f.Source.Current;
        f.FillNames(Crew);
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, "example.reportmod", () => true);
        f.Source.ReadReport(f.Hud);
        bool undeclared = HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default && state.RowCount == 4
            && f.Source.HandsReportToStock;
        HudRoundEndRowCapacity.DeclareOwner("EXAMPLE.ReportMod");
        HudRoundEndRowCapacity.DeclareOwner("example.reportmod");
        f.Source.ReadReport(f.Hud);
        bool declared = HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Max && state.RowCount == 8
            && state.Rows[7].Name == "Hal" && !f.Source.HandsReportToStock;
        HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.RoundReport ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
        HudSurfaceOwnership.Resolve();
        bool stockOwner = HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.Stock
            && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default;
        HudSurfaceOwnership.ModeProvider = null;
        HudSurfaceOwnership.Resolve();
        check(undeclared && declared && stockOwner,
            $"R39: a third-party owner that never declared must keep four rows under a renderer declaring 50 (8 rows hand back), one that declared (any case, twice) must take the 50, and a stock owner must keep four (undeclared {undeclared}, declared {declared}, stock {stockOwner}).");

        HudRoundEndRowCapacity.ResetForTests();
        HudThemeContractRows.Reset();
        package = new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.RoundReport, new CapacityRenderer(HudRoundEndRowCapacity.Max));
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        f.Source.ReadReport(f.Hud);
        bool themed = state.RowCount == 8 && !f.Source.HandsReportToStock;
        package.WithRenderer(HudSurface.RoundReport, new StubRenderer());
        HudThemePackages.RefreshRenderers();
        bool live = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default
            && f.Source.HandsReportToStock && state.RowCount == 8;
        f.Source.ReadReport(f.Hud);
        check(themed && live && state.RowCount == 4 && state.Rows[3].Name == "Di" && f.Source.HandsReportToStock,
            $"R40: a report renderer without the capacity must keep four rows: swapped in after an eight-row read it must hand that report to stock with no new read, and the next read must import four (themed {themed}, live {live}, rows {state.RowCount}).");

        package.WithRenderer(HudSurface.RoundReport, new CapacityRenderer(HudRoundEndRowCapacity.Max));
        HudThemePackages.RefreshRenderers();
        for (int slot = 0; slot < f.Notes.Length; slot++)
            f.Notes[slot].text = "vanilla " + slot;
        f.Source.ReadReport(f.Hud);
        var notesBySlot = new string[8];
        notesBySlot[1] = "Contracted 1";
        notesBySlot[6] = "Contracted 6";
        f.Source.SetReportOverride(null, notesBySlot, null, null, null, false);
        bool layered = state.Rows[6].Notes == "Contracted 6" && state.Rows[1].Notes == "Contracted 1"
            && state.Rows[5].Notes == f.Notes[5].text && state.Rows[7].Notes == f.Notes[7].text;
        f.Source.ReadReport(f.Hud);
        bool kept = state.Rows[6].Notes == "Contracted 6";
        f.Source.ClearReportOverride();
        check(layered && kept && state.Rows[6].Notes == f.Notes[6].text,
            $"R41: the owner's notes by slot must reach a row past the fourth (slot 6), leave the other rows vanilla's, outlive a re-read and drop with the layer (layered {layered}, kept {kept}).");
        HudRoundEndRowCapacity.ResetForTests();
        f.Unbind();
    }

    // The pool grows on the first larger read only; the same report read again allocates nothing, a smaller report clears
    // the rows past it and Clear empties every pooled row.
    private static void LargerReportReadAgainAllocatesNothingAndClearEmptiesEveryRow(Action<bool, string> check)
    {
        var f = new Fixture(stockSlots: 24);
        UseImmersiveReport(new CapacityRenderer(HudRoundEndRowCapacity.Max));
        Sprite[] icons = { f.Alive, f.Dead, f.Missing };
        // Nothing per read but the rows: no page root, quota cells or grade text to format, notes with nothing to trim.
        f.Hud.endgameStatsAnimator = null;
        f.Hud.statsUIElements.quotaNumerator = null;
        f.Hud.statsUIElements.quotaDenominator = null;
        f.Hud.statsUIElements.gradeLetter = null;
        FillSpreadRows(f, 16, icons, string.Empty);
        HudRoundEndState state = f.Source.Current;
        f.Source.ReadReport(f.Hud);
        IReadOnlyList<HudRoundEndRow> pool = state.Rows;
        long before = GC.GetAllocatedBytesForCurrentThread();
        f.Source.ReadReport(f.Hud);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0 && state.RowCount == 16 && ReferenceEquals(pool, state.Rows) && state.Rows[15].Name == "P15",
            $"R42: a 16-row report read again must allocate nothing and keep the pool it grew (allocated {allocated} bytes, rows {state.RowCount}).");

        FillSpreadRows(f, 5, icons, string.Empty);
        f.Source.ReadReport(f.Hud);
        bool smaller = state.RowCount == 5 && state.Rows[4].Name == "P4" && Empty(state, 5);
        f.Source.Clear();
        check(smaller && state.RowCount == 0 && state.Rows.Count == 16 && Empty(state, 0)
                && f.Source.FilledStockRows == 0 && !f.Source.HandsReportToStock,
            $"R43: a five-row read after a 16-row one must empty rows 5 to 15, and Clear must empty every pooled row and the filled count (smaller {smaller}).");
        HudRoundEndRowCapacity.ResetForTests();
        f.Unbind();
    }

    // An Immersive package whose round report is renderer, made the active theme over the fixture's Hairline one, with no
    // owner declared.
    private static StubThemePackage UseImmersiveReport(HudSurfaceRenderer renderer)
    {
        HudRoundEndRowCapacity.ResetForTests();
        var package = new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.RoundReport, renderer);
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        return package;
    }

    // Row r of a report whose slot 1 is blank: slot 0, then slot r + 1.
    private static int SpreadSlot(int row) => row == 0 ? 0 : row + 1;

    // rows filled stock slots around a blank slot 1, row r named Pr with notes "Notes: \n* row r" (then noteEnd) and the
    // r-th of icons, cycled; every other slot blank.
    private static void FillSpreadRows(Fixture f, int rows, Sprite[] icons, string noteEnd)
    {
        for (int slot = 0; slot < f.Names.Length; slot++)
        {
            int row = slot == 0 ? 0 : slot - 1;
            bool filled = slot != 1 && row < rows;
            f.Names[slot].text = filled ? "P" + row : string.Empty;
            f.Notes[slot].text = filled ? "Notes: \n* row " + row + noteEnd : string.Empty;
            f.States[slot].enabled = filled;
            f.States[slot].sprite = icons[row % icons.Length];
        }
    }

    // Every pooled row from index from on holds nothing.
    private static bool Empty(HudRoundEndState state, int from)
    {
        for (int i = from; i < state.Rows.Count; i++)
        {
            HudRoundEndRow row = state.Rows[i];
            if (row.Slot != 0 || row.Name != null || row.Notes != null || (object)row.State != null || row.StateName != null)
                return false;
        }
        return true;
    }

    // count crew names, P0 to P(count - 1).
    private static string[] CrewNames(int count)
    {
        var names = new string[count];
        for (int i = 0; i < count; i++)
            names[i] = "P" + i;
        return names;
    }

    // A round report renderer declaring how many rows it draws, as Immersive's does; it attaches nothing.
    private sealed class CapacityRenderer : HudSurfaceRenderer, IHudRoundEndRowCapacity
    {
        internal CapacityRenderer(int rows) => MaxReportRows = rows;

        public int MaxReportRows { get; set; }

        public override HudSurfaceAttachment Attach(Transform root) => null;
    }

    private static void FooterDrawsTheGradeCellOnlyWithAGrade(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport(grade: "B");
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        check(ActiveCells(card) == "0,5" && CellLabel(card, 0) == "COLLECTED" && CellValue(card, 0) == "340 / 900"
            && CellLabel(card, RoundEndPath.GradeCell) == HudRoundEndState.GradeLabel && CellValue(card, RoundEndPath.GradeCell) == "B"
            && !QualifierShown(card, 0) && !QualifierShown(card, RoundEndPath.GradeCell),
            "R2: vanilla's report must draw COLLECTED (numerator / denominator) in Cell0 and the grade in the pinned Cell5, Cells 1..4 disabled, no qualifier line.");

        f.Grade.text = "  ";
        f.Source.ReadReport(f.Hud);
        check(ActiveCells(card) == "0" && CellValue(card, 0) == "340 / 900",
            "R2: without a grade the grade cell must be disabled and the other cells kept.");

        HudRoundEndFooterCell[] owner =
        {
            new HudRoundEndFooterCell("SCRAP", "$340", "RECOVERED", false),
            new HudRoundEndFooterCell("QUOTA", "$900", null, false),
            // Flagged as a grade by the owner: the footer list holds plain cells, so it stays one.
            new HudRoundEndFooterCell("BONUS", "x2", "", true),
            new HudRoundEndFooterCell("FINES", "$64", "3", false),
            new HudRoundEndFooterCell("DAYS", "3", null, false),
            new HudRoundEndFooterCell("EXTRA", "dropped", "dropped", false)
        };
        f.Source.SetReportOverride(null, null, owner, "A", null, false);
        check(ActiveCells(card) == "0,1,2,3,4,5" && CellLabels(card) == "SCRAP,QUOTA,BONUS,FINES,DAYS,GRADE"
            && CellValue(card, 2) == "x2" && CellValue(card, RoundEndPath.GradeCell) == "A",
            "R2: the owner's cells must fill Cell0..4 in its order as plain cells (a sixth is dropped) with the grade cell pinned in Cell5.");
        check(QualifierShown(card, 0) && CellQualifier(card, 0) == "RECOVERED" && QualifierShown(card, 3) && CellQualifier(card, 3) == "3"
            && !QualifierShown(card, 1) && !QualifierShown(card, 2) && !QualifierShown(card, 4) && !QualifierShown(card, RoundEndPath.GradeCell),
            "G3a-3: a cell's Qualifier must show the owner's text when it has one and stay disabled when it is null or empty.");

        owner[0] = new HudRoundEndFooterCell("SCRAP", "$340", null, false);
        owner[1] = new HudRoundEndFooterCell("QUOTA", "$900", "BURN CREDIT", false);
        f.Source.SetReportOverride(null, null, owner, "A", null, false);
        check(!QualifierShown(card, 0) && QualifierShown(card, 1) && CellQualifier(card, 1) == "BURN CREDIT" && CellValue(card, 0) == "$340",
            "G3a-3: a qualifier the owner drops must disable that cell's Qualifier, and one it adds must show.");
        f.Unbind();
    }

    // G3e: vanilla's report has no outcome, so the stamp starts disabled; the owner's layer shows it in the stamp's own
    // authored tint on a success and NO SURVIVORS' authored tint on a failure, and dropping the layer hides it again.
    private static void OutcomeStampFollowsTheOwnersLayer(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport(grade: "B");
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        GameObject stamp = card.transform.Find(RoundEndPath.Outcome).gameObject;
        bool vanilla = !stamp.activeSelf;

        f.Source.SetReportOverride("BLACKOUT AUDIT", null, null, null, "FAILURE", false);
        bool failure = stamp.activeSelf && Text(card, RoundEndPath.Outcome) == "FAILURE"
            && Same(Get<TextMeshProUGUI>(card, RoundEndPath.Outcome).color, Fixture.WarningTint);
        f.Source.SetReportOverride("BLACKOUT AUDIT", null, null, null, "SUCCESSFUL", true);
        bool success = stamp.activeSelf && Text(card, RoundEndPath.Outcome) == "SUCCESSFUL"
            && Same(Get<TextMeshProUGUI>(card, RoundEndPath.Outcome).color, Fixture.AccentTint);
        f.Source.SetReportOverride("BLACKOUT AUDIT", null, null, null, "", true);
        bool blank = !stamp.activeSelf;
        f.Source.SetReportOverride("BLACKOUT AUDIT", null, null, null, "SUCCESSFUL", true);
        f.Source.ClearReportOverride();
        check(vanilla && failure && success && blank && !stamp.activeSelf && Text(card, RoundEndPath.Title) == "PERFORMANCE REPORT",
            "G3e: the outcome stamp must stay disabled on vanilla's report, show the owner's word in the stamp's authored tint on a success and the warning tint on a failure, and go when the owner's outcome is empty or its layer is dropped.");
        f.Unbind();
    }

    private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

    private static void GradeOverrideOutranksTheVanillaGrade(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport(grade: "GRADE:\nA");
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        bool vanilla = CellValue(card, RoundEndPath.GradeCell) == "A";

        f.Source.SetReportOverride(null, null, null, "S", null, false);
        bool owner = CellValue(card, RoundEndPath.GradeCell) == "S" && CellLabel(card, 0) == "COLLECTED";
        f.Source.ReadReport(f.Hud);
        bool kept = CellValue(card, RoundEndPath.GradeCell) == "S";
        f.Source.ClearReportOverride();
        check(vanilla && owner && kept && CellValue(card, RoundEndPath.GradeCell) == "A",
            "R3: the owner's grade must outrank vanilla's (normalised from 'GRADE:\\nA' to 'A') across later vanilla reads, a null footer must keep vanilla's cells, and clearing the layer must bring vanilla's grade back.");

        f.Grade.text = string.Empty;
        f.Source.ReadReport(f.Hud);
        f.Source.SetReportOverride(null, null, null, "  ", null, false);
        bool none = ActiveCells(card) == "0";
        f.Source.SetReportOverride(null, null, null, "C", null, false);
        check(none && ActiveCells(card) == "0,5" && CellValue(card, RoundEndPath.GradeCell) == "C",
            "R3: with no vanilla grade a blank owner grade must leave no grade cell, and an owner grade alone must draw it.");
        f.Unbind();
    }

    // Under Hairline the card's AllDead group shows on a wipe only while the scrap loss is the theme's to report (no
    // package reports it), and then draws its Scrap lane alone; vanilla's picture keeps the enabled state vanilla gave it.
    private static void AllDeadDrawsOnlyTheScrapLaneWhileTheThemeReportsTheLoss(Action<bool, string> check)
    {
        foreach (bool owned in new[] { false, true })
        {
            HudRoundEndStamps.ScrapLostOwned = owned;
            var f = new Fixture();
            f.ReportSlot.Bind(f.Endgame);
            GameObject card = f.Card;
            CanvasGroup flag = Get<CanvasGroup>(card, RoundEndPath.AllDead);

            f.FillReport(allDead: true);
            f.ReportSlot.Refresh();
            bool overlayAsVanilla = f.Overlay.enabled;
            f.Source.ReadReport(f.Hud);
            float wipe = flag.alpha;
            f.FillReport(allDead: false);
            f.Source.ReadReport(f.Hud);
            check(wipe == (owned ? 0f : 1f) && flag.alpha == 0f,
                $"R4a: with the scrap loss {(owned ? "owned by a package" : "the theme's")}, the AllDead group must be {(owned ? 0 : 1)} on a wipe and 0 otherwise.");
            check(!Get<TextMeshProUGUI>(card, RoundEndPath.Survivors).enabled && Get<TextMeshProUGUI>(card, RoundEndPath.Scrap).enabled,
                "R4b: the card's NO SURVIVORS lane must never draw, while its ALL SCRAP LOST lane stays drawable.");
            check(overlayAsVanilla,
                "R4c: the card must leave vanilla's all-dead picture enabled as vanilla set it on a wipe (the stamp rule cuts it instead).");
            f.Unbind();
        }
        HudRoundEndStamps.ScrapLostOwned = false;
    }

    private static void PanelsFollowVanillaPageVisibility(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.FinesSlot.Bind(f.Penalty);
        f.Frame();
        GameObject card = f.Card;
        check((object)card != null && card.activeSelf && Calls(card) == "Play:Hidden" && Shown(card) == "Report",
            "R5: a new card must start hidden (its Animator's Hidden state played, nothing triggered) with the creating tenant's panel selected, before any page shows.");

        f.ReportPage.alpha = 0.02f;
        f.Frame();
        bool faint = Calls(card) == "Play:Hidden";
        f.ReportPage.alpha = 1f;
        f.Frame();
        bool report = Shown(card) == "Report" && Calls(card) == "Play:Hidden,Show";
        // The XP page fades in while the report fades out: the later page wins.
        f.XpPage.alpha = 0.9f;
        f.Frame();
        bool overlap = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Advance";
        f.ReportPage.alpha = 0f;
        f.Frame();
        bool xpOnly = Calls(card) == "Play:Hidden,Show,Advance";
        f.XpPage.alpha = 0f;
        f.FinesPage.alpha = 0.95f;
        f.Frame();
        bool fines = Shown(card) == "Fines" && Calls(card) == "Play:Hidden,Show,Advance,Advance";
        f.FinesPage.alpha = 0f;
        f.Frame();
        f.Frame();
        check(faint && report && overlap && xpOnly && fines && Calls(card) == "Play:Hidden,Show,Advance,Advance,Hide",
            "R5: the card must follow the pages once per frame: Report (above 0.02 only) with Show, XpRank (the last visible page) with Advance, Fines with Advance, and Hide once every page is gone.");

        f.ReportPage.alpha = 1f;
        f.Frame();
        bool again = Shown(card) == "Report" && Calls(card) == "Play:Hidden,Show,Advance,Advance,Hide,Show";
        HudSurfaceAttachment reportTenant = f.ReportSlot.Attachment;
        float played = reportTenant.Play(HudMotionCue.Hide);
        f.Frame();
        bool hidden = Calls(card) == "Play:Hidden,Show,Advance,Advance,Hide,Show,Hide";
        reportTenant.Play(HudMotionCue.Advance);
        f.Frame();
        f.Frame();
        bool stays = Calls(card) == "Play:Hidden,Show,Advance,Advance,Hide,Show,Hide";
        reportTenant.Play(HudMotionCue.Show);
        f.Frame();
        check(again && played == 0f && hidden && stays && Shown(card) == "Report"
            && Calls(card) == "Play:Hidden,Show,Advance,Advance,Hide,Show,Hide,Show",
            "R5: a Hide cue must hide the card with its page still visible, Advance must not bring it back, and the next Show must (Play returns 0).");

        // The theme comes on mid-report: the XP page is already showing and no cue follows.
        f.Unbind();
        bool gone = card == null;
        f.ReportPage.alpha = 0f;
        f.XpPage.alpha = 0.9f;
        f.XpSlot.Bind(f.LevelUp);
        f.Frame();
        GameObject late = f.Card;
        check(gone && (object)late != null && Shown(late) == "XpRank" && Calls(late) == "Play:Hidden,Show",
            "R5: a tenant attached mid-page with no Show cue must show that page's panel.");

        f.FillFired();
        f.Source.ReadFired(f.Hud);
        f.FiredPage.alpha = 1f;
        f.FiredSlot.Bind(f.GameOver);
        f.Frame();
        GameObject fired = f.FiredCard;
        check((object)fired != null && !ReferenceEquals(fired, late) && LiveInstances() == 2
            && Shown(fired) == "Fired" && Calls(fired) == "Play:Hidden,Show"
            && Text(fired, RoundEndPath.FiredTitle) == "YOU ARE FIRED."
            && Text(fired, RoundEndPath.FiredBody) == "You did not meet the quota.\n\nDays on the job: 7"
            && Shown(late) == "XpRank" && Calls(late) == "Play:Hidden,Show",
            "R5: the fired screen must get its own card under GameOverScreen, showing Fired (headline; reason, a blank line, the summary) without touching the report card.");
        f.FiredPage.alpha = 0f;
        f.Frame();
        check(Calls(fired) == "Play:Hidden,Show,Hide",
            "R5: the fired card must hide when GameOverScreen's group fades out.");
        f.Unbind();

        // A prefab without a Hidden state waits with its instance inactive.
        var g = new Fixture(hiddenState: false);
        g.ReportSlot.Bind(g.Endgame);
        g.Frame();
        GameObject waiting = g.Card;
        bool inactive = (object)waiting != null && !waiting.activeSelf && Calls(waiting) == string.Empty;
        g.ReportPage.alpha = 1f;
        g.Frame();
        check(inactive && waiting.activeSelf && Calls(waiting) == "Show" && Shown(waiting) == "Report",
            "R5: without a Hidden state the new card's instance must stay inactive until the first page shows, then show it.");
        g.Unbind();
    }

    private static void ReactivatedCardReplaysEveryTenant(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.FillFines();
        f.Source.ReadReport(f.Hud);
        f.Source.ReadFines(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.FinesSlot.Bind(f.Penalty);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;

        // While the canvas was down the card's writes were lost and a group appeared above the pages.
        f.Canvas.gameObject.SetActive(false);
        Get<TextMeshProUGUI>(card, RoundEndPath.Title).text = "lost";
        Get<TextMeshProUGUI>(card, RoundEndPath.Rank).text = "lost";
        Get<TextMeshProUGUI>(card, RoundEndPath.FinesTotal).text = "lost";
        Get<CanvasGroup>(card, RoundEndPath.Report).alpha = 0f;
        CanvasGroup veil = f.Endgame.gameObject.AddComponent<CanvasGroup>();
        veil.alpha = 0f;
        f.Canvas.gameObject.SetActive(true);
        f.Reenable();
        check(Text(card, RoundEndPath.Title) == "PERFORMANCE REPORT" && Text(card, RoundEndPath.Rank) == "Intern"
            && Text(card, RoundEndPath.FinesTotal) == "DUE: $64" && Shown(card) == "Report"
            && card.GetComponent<Animator>().keepAnimatorStateOnDisable,
            "R6: when the card's parent comes back every tenant must replay (nothing taken as already written), the selected panel must be re-applied, and the Animator must keep its state across deactivation.");
        f.Frame();
        check(Calls(card) == "Play:Hidden,Show,Hide",
            "R6: the pages' groups must be read again when the card comes back: a group added above them while it was away hides the card.");
        f.Unbind();
    }

    private static void TenantsShareOneCardAndTheLastReleaseRestoresStock(Action<bool, string> check)
    {
        var f = new Fixture();
        // As vanilla left them: BGBoxes and Stripe off, Lines and LevelUpBox on.
        f.Boxes.enabled = false;
        string before = Order(f.Canvas);
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        check((object)card != null && Order(f.Canvas) == "Backdrop,RoundEnd,EndgameStats,GameOverScreen,Menus,Y4NGZ_RoundEndRelay",
            "R7: mounted beside its card root, the instance must sit immediately before EndgameStats, so EndgameStats and everything after it draw above the card.");

        f.XpSlot.Bind(f.LevelUp);
        f.FinesSlot.Bind(f.Penalty);
        check(UnityEngine.Object.Instantiated.Count == 1 && f.ReportSource.Rents == 1 && f.XpSource.Rents == 0
            && f.FinesSource.Rents == 0 && f.ReportSource.Leases[0].Disposals == 0
            && f.XpSlot.Attachment is IHudRoundEndView && f.FinesSlot.Attachment is IHudRoundEndView,
            "R7: the report, XP and fines pages must share one instance and one lease, rented by the first page only.");

        Transform box = f.LevelUp.Find("LevelUpBox");
        Transform probe = box.Find(HudRoundEndPrefabAttachment.ProbeName);
        CanvasGroup penaltyGroup = f.PenaltyBody.GetComponent<CanvasGroup>();
        check(f.TextBody.alpha == 0f && (object)penaltyGroup != null && penaltyGroup.alpha == 0f && !f.Boxes.enabled
            && !f.Lines.enabled && !f.Stripe.enabled && !f.LevelUpBox.enabled && (object)probe != null && box.childCount == 3
            && IsProbe(probe),
            "R7: the card must hide its Groups through their CanvasGroups (one added where there is none), disable its Graphics and KeepDrawn Images, and plant one inert probe (an enabled white Image without raycasts under a group at alpha 0, not interactable, no raycasts) in LevelUpBox.");
        check(!HudSuppressionRegistry.IsSuppressed(f.ReportPage) && !HudSuppressionRegistry.IsSuppressed(f.XpPage)
            && !HudSuppressionRegistry.IsSuppressed(f.FinesPage) && !HudSuppressionRegistry.IsSuppressed(f.BoxesPage)
            && !HudSuppressionRegistry.IsSuppressed(f.LinesPage) && (object)f.Endgame.GetComponent<CanvasGroup>() == null
            && HudSuppressionRegistry.SuppressedGroupCount == 2,
            "R7: no page group vanilla's Animator writes and not the card root may be claimed: only the two named Groups are held.");

        // Vanilla raises a held Graphic (Stripe) while the card holds it; the consumer's refresh hides it again.
        f.Stripe.enabled = true;
        f.FinesSlot.Refresh();
        bool reheld = !f.Stripe.enabled;
        f.ReportSlot.Unbind();
        f.XpSlot.Unbind();
        check(reheld && card != null && f.TextBody.alpha == 0f && penaltyGroup.alpha == 0f && !f.Lines.enabled
            && (object)box.Find(HudRoundEndPrefabAttachment.ProbeName) != null && f.ReportSource.Leases[0].Disposals == 0
            && HudSuppressionRegistry.SuppressedGroupCount == 2,
            "R7: disposing all but the last tenant must keep the instance, the lease and every claim.");

        f.FinesSlot.Unbind();
        check(card == null && f.ReportSource.Leases[0].Disposals == 1 && f.ReportSource.Leases[0].LiveAtDispose == 0
            && Order(f.Canvas) == before,
            "R7: the last release must destroy the instance and its relay before disposing the lease once, restoring the canvas's sibling order exactly.");
        check(f.TextBody.alpha == 0.8f && ReferenceEquals(f.Text.Find("Body").GetComponent<CanvasGroup>(), f.TextBody)
            && (object)f.PenaltyBody.GetComponent<CanvasGroup>() == null && f.Lines.enabled && f.LevelUpBox.enabled
            && !f.Boxes.enabled && f.Stripe.enabled && (object)box.Find(HudRoundEndPrefabAttachment.ProbeName) == null
            && box.childCount == 2 && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "R7: the last release must hand every stock child back: the Body group to 0.8, the added group removed, Lines and LevelUpBox enabled again, BGBoxes left off as vanilla had it, Stripe on as vanilla last raised it, the probe gone and nothing suppressed.");

        // GameOverScreen hides through its own group; an empty stock list claims nothing there, never that root.
        f.FiredPage.alpha = 0.5f;
        f.FiredSlot.Bind(f.GameOver);
        GameObject fired = f.FiredCard;
        bool untouched = (object)fired != null && f.FiredPage.alpha == 0.5f && !HudSuppressionRegistry.IsSuppressed(f.FiredPage)
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && (object)f.GameOver.Find("MaskImage").GetComponent<CanvasGroup>() == null;
        f.FiredSlot.Unbind();
        check(untouched && fired == null && f.FiredPage.alpha == 0.5f,
            "R7: a card whose stock is empty must claim nothing, never its card root's own group.");
    }

    private static void ThemeSwitchHandsEveryRoundEndStockChildBack(Action<bool, string> check)
    {
        var f = new Fixture();
        string canvas = Order(f.Canvas);
        string gameOver = Order(f.GameOver);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.FinesSlot.Bind(f.Penalty);
        f.FiredSlot.Bind(f.GameOver);
        GameObject card = f.Card;
        GameObject fired = f.FiredCard;
        Transform box = f.LevelUp.Find("LevelUpBox");
        bool themed = (object)card != null && (object)fired != null && HudSuppressionRegistry.SuppressedGroupCount == 2
            && !f.Lines.enabled && (object)box.Find(HudRoundEndPrefabAttachment.ProbeName) != null;

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        bool changed = f.ReportSlot.Sync() & f.XpSlot.Sync() & f.FinesSlot.Sync() & f.FiredSlot.Sync();
        check(themed && changed && !f.ReportSlot.IsThemed && !f.XpSlot.IsThemed && !f.FinesSlot.IsThemed && !f.FiredSlot.IsThemed
            && card == null && fired == null && f.TextBody.alpha == 0.8f && (object)f.PenaltyBody.GetComponent<CanvasGroup>() == null
            && f.Lines.enabled && f.Boxes.enabled && f.LevelUpBox.enabled && (object)box.Find(HudRoundEndPrefabAttachment.ProbeName) == null
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && f.ReportSource.Leases.Count == 1
            && f.ReportSource.Leases[0].Disposals == 1 && f.FiredSource.Leases.Count == 1 && f.FiredSource.Leases[0].Disposals == 1
            && Order(f.Canvas) == canvas && Order(f.GameOver) == gameOver,
            "R8: a theme switch to Vanilla (no round-end renderers) must hand every round-end stock child back in the slots' Sync: both cards and their relays destroyed, every claim released, both leases disposed once.");
    }

    private static void WrittenLabelsRenderRichTextWithoutStrippingXpTags(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        const string rank = "<color=#6969FF>Applicant</color>";
        const string xp = "<color=#ffff00>120 XP</color>";
        f.Hud.playerLevelText.text = rank;
        f.Hud.playerLevelXPCounter.text = xp;
        f.Source.ReadReport(f.Hud);
        f.XpSlot.Bind(f.LevelUp);
        GameObject card = f.Card;

        check(Text(card, RoundEndPath.Rank) == rank && Text(card, RoundEndPath.XpValue) == xp
            && Get<TextMeshProUGUI>(card, RoundEndPath.Rank).richText && Get<TextMeshProUGUI>(card, RoundEndPath.XpValue).richText,
            "R9: #1523 P5 vanilla colour tags must reach XpRank's rank and value unchanged, with rich text enabled on both labels at bind despite the bundle's authored-off setting.");

        string[] labels =
        {
            RoundEndPath.Title, RoundEndPath.Outcome, RoundEndPath.FinesTitle, RoundEndPath.FinesLine, RoundEndPath.FinesTotal,
            RoundEndPath.FiredTitle, RoundEndPath.FiredBody
        };
        for (int n = 0; n < labels.Length; n++)
        {
            check(Get<TextMeshProUGUI>(card, labels[n]).richText,
                "R9: #1523 P5 RoundEnd must enable rich text at bind even before this panel is written: " + labels[n] + ".");
        }
        for (int n = 0; n < RoundEndPath.RowCount; n++)
        {
            check(Get<TextMeshProUGUI>(card, RowChild(n, RoundEndPath.Name)).richText
                && Get<TextMeshProUGUI>(card, RowChild(n, RoundEndPath.Notes)).richText,
                "R9: #1523 P5 RoundEnd must enable rich text at bind for each report row's name and notes, including inactive rows: " + n + ".");
        }
        for (int n = 0; n < RoundEndPath.MeterCellCount; n++)
        {
            string cell = RoundEndPath.MeterCell(n);
            check(Get<TextMeshProUGUI>(card, cell + "/" + RoundEndPath.Label).richText
                && Get<TextMeshProUGUI>(card, cell + "/" + RoundEndPath.Value).richText
                && Get<TextMeshProUGUI>(card, cell + "/" + RoundEndPath.Qualifier).richText,
                "R9: #1523 P5 RoundEnd must enable rich text at bind for each meter tile's label, value and qualifier: " + n + ".");
        }
        check(!Get<TextMeshProUGUI>(card, RoundEndPath.Survivors).richText
            && !Get<TextMeshProUGUI>(card, RoundEndPath.Scrap).richText,
            "R9: #1523 P5 RoundEnd's authored-only Survivors and Scrap labels must keep their rich text setting.");
        f.Unbind();
    }

    private static void RequiredOnlyAnimatorKeepsTheReportSettled(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;

        f.Source.BeginReveal();
        check(ActiveCells(card) == "0,1,2,3,5" && CellValues(card) == SettledFooterValues
            && Calls(card) == "Play:Hidden,Show",
            "R10: an h9 card with only Show/Advance/Hide must keep every settled footer value when a reveal begins, without optional Animator writes.");
        for (int slot = 0; slot < RoundEndPath.MeterCellCount; slot++)
        {
            f.Source.SetCellValue(slot, slot == RoundEndPath.GradeCell ? "-" : "$0");
            check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Show",
                "R10: the required-only card must ignore the initial count-up value for slot " + slot + ".");
            f.Source.RevealCell(slot);
            check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Show",
                "R10: the required-only card must stay settled without a Reveal cue for slot " + slot + ".");
            f.Source.SetCellValue(slot, slot == RoundEndPath.GradeCell ? "C" : "$12");
            check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Show",
                "R10: the required-only card must never paint transient count-up text for slot " + slot + ".");
            f.Source.ConfirmCell(slot);
            check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Show",
                "R10: the required-only card must stay settled without a Confirm cue for slot " + slot + ".");
        }
        f.Source.EndReveal();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Show",
            "R10: ending the reveal must leave the h9 report settled without attempting the absent Revealing bool.");
        f.Unbind();
    }

    private static void SettledAttachmentReleasesTheRevealBool(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;

        check(ActiveCells(card) == "0,1,2,3,5" && CellValues(card) == SettledFooterValues
            && Calls(card) == "Play:Hidden,Revealing=false",
            "R11: binding a settled report must explicitly release the optional Revealing bool and paint all final values without playing any tile cue.");
        f.Unbind();
    }

    private static void SharedReportAndXpPlayOneReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        card.GetComponent<Animator>().Calls.Clear();
        string[] final = { "$340", "SUCCESS", "1", "$1100", "A" };
        string[] counting = { "$120", "-", "0", "$700", "C" };

        f.Source.BeginReveal();
        foreach (int slot in ContractedSlots)
            f.Source.SetCellValue(slot, slot == RoundEndPath.GradeCell ? "-" : "$0");
        check(LiveInstances() == 1 && Shown(card) == "Report" && Text(card, RoundEndPath.Rank) == "Intern"
            && CellValues(card) == "$0,$0,$0,$0,-" && Calls(card) == "Revealing=true",
            "R12: Report and XP sharing one source must start one reveal on their shared card, with the report's initial count-up values.");
        for (int i = 0; i < ContractedSlots.Length; i++)
        {
            int slot = ContractedSlots[i];
            f.Source.RevealCell(slot);
            f.Source.SetCellValue(slot, counting[i]);
            check(CellValue(card, slot) == counting[i],
                "R12: the shared card must paint the current count-up or grade flicker value in slot " + slot + ".");
            f.Source.SetCellValue(slot, final[i]);
            f.Source.ConfirmCell(slot);
        }
        f.Source.EndReveal();
        check(CellValues(card) == SettledFooterValues
            && Calls(card) == "Revealing=true,Reveal0,Confirm0,Reveal1,Confirm1,Reveal2,Confirm2,Reveal3,Confirm3,Reveal5,Confirm5,Revealing=false",
            "R12: a complete five-tile report (slot 4 unused) must reveal and confirm each of its slots once, in order, and finish settled; the XP tenant must not duplicate any cue.");
        f.Unbind();
    }

    private static void RepublishedReportKeepsTransientValuesUntilEnd(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        card.GetComponent<Animator>().Calls.Clear();

        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.RevealCell(RoundEndPath.GradeCell);
        f.Source.SetCellValue(RoundEndPath.GradeCell, "C");
        check(CellValues(card) == "$12,SUCCESS,1,$1100,C",
            "R13: a running reveal must paint both the numeric count-up and the grade flicker rather than the settled values.");
        f.PublishReportOverride(collected: "$480", grade: "S");
        check(f.Source.Current.Revealing && CellValues(card) == "$12,SUCCESS,1,$1100,C"
            && Calls(card) == "Revealing=true,Reveal0,Reveal5",
            "R13: republishing the report must retain the visible count-up and flicker text without restarting or ending the reveal.");
        f.Source.EndReveal();
        check(CellValues(card) == "$480,SUCCESS,1,$1100,S"
            && Calls(card) == "Revealing=true,Reveal0,Reveal5,Revealing=false",
            "R13: End must replace transient text with the latest republished values, not the values from Begin.");
        f.Unbind();
    }

    private static void LateReportAttachmentDoesNotJoinTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.XpSlot.Bind(f.LevelUp);
        GameObject card = f.Card;
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.ReportSlot.Bind(f.Endgame);

        check(f.Source.Current.Revealing && CellValues(card) == SettledFooterValues
            && Calls(card) == "Play:Hidden,Revealing=false",
            "R14: a Report tenant attached after Begin must paint the settled report and release Revealing, even when XP already owns the card.");
        f.Source.RevealCell(1);
        f.Source.SetCellValue(1, "$0");
        f.Source.ConfirmCell(1);
        f.Source.RevealCell(RoundEndPath.GradeCell);
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        f.Source.ConfirmCell(RoundEndPath.GradeCell);
        f.Source.EndReveal();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Revealing=false",
            "R14: a late attachment must ignore every remaining tile cue and transient value from the reveal it missed, including End.");
        f.Unbind();
    }

    private static void ThemeSwitchDoesNotResumeTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        f.ReportSlot.Sync();
        UnityEngine.Object.EndFrame();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        f.ReportSlot.Sync();
        GameObject card = f.Card;
        check(f.Source.Current.Revealing && CellValues(card) == SettledFooterValues
            && Calls(card) == "Play:Hidden,Revealing=false",
            "R15: switching away from Hairline and back during a reveal must attach a settled report, not resume its partial count-up.");
        f.Source.RevealCell(1);
        f.Source.SetCellValue(1, "$0");
        f.Source.ConfirmCell(1);
        f.Source.EndReveal();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Play:Hidden,Revealing=false",
            "R15: the replacement themed card must ignore the old reveal's remaining cues and values.");
        f.Unbind();
    }

    private static void ReactivatedReportSettlesTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        card.GetComponent<Animator>().Calls.Clear();

        f.Canvas.gameObject.SetActive(false);
        f.Canvas.gameObject.SetActive(true);
        f.Reenable();
        check(f.Source.Current.Revealing && CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false",
            "R16: reactivating the report canvas must settle its count-up and grade, releasing Revealing once despite the shared XP tenant.");
        f.Source.RevealCell(1);
        f.Source.SetCellValue(1, "$0");
        f.Source.ConfirmCell(1);
        f.Source.EndReveal();
        f.Frame();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false",
            "R16: the reactivated card must stop following that reveal, with no later tile cues, transient text or restart on the next frame.");
        f.Unbind();
    }

    private static void AbandonedAndReplacedReportsSettleTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        card.GetComponent<Animator>().Calls.Clear();

        f.Source.ClearReportOverride();
        check(!f.Source.Current.Revealing && ActiveCells(card) == "0,5" && CellValues(card) == "340 / 900,B"
            && Calls(card) == "Revealing=false",
            "R17: abandoning the owner report must end the reveal and restore vanilla's settled collected total and grade, not its transient text.");
        f.Source.RevealCell(1);
        f.Source.SetCellValue(0, "$1");
        f.Source.ConfirmCell(1);
        f.Source.EndReveal();
        check(CellValues(card) == "340 / 900,B" && Calls(card) == "Revealing=false",
            "R17: late beats from an abandoned report must not change the restored vanilla report or play tile cues.");

        f.PublishReportOverride();
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$9");
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        card.GetComponent<Animator>().Calls.Clear();
        f.FillReport(grade: "C");
        f.Hud.statsUIElements.quotaNumerator.text = "80";
        f.Hud.statsUIElements.quotaDenominator.text = "500";
        f.Source.ClearReportOverride();
        f.Source.ReadReport(f.Hud);
        check(!f.Source.Current.Revealing && ActiveCells(card) == "0,5" && CellValues(card) == "80 / 500,C"
            && Calls(card) == "Revealing=false",
            "R17: a new Fill's clear-and-read must end the previous reveal and draw the new report's settled values rather than the previous round's values.");
        f.Source.RevealCell(RoundEndPath.GradeCell);
        f.Source.SetCellValue(RoundEndPath.GradeCell, "F");
        f.Source.ConfirmCell(RoundEndPath.GradeCell);
        f.Source.EndReveal();
        check(CellValues(card) == "80 / 500,C" && Calls(card) == "Revealing=false",
            "R17: beats left over after a new Fill must not overwrite its grade or animate the replacement report.");
        f.Unbind();
    }

    private static void PendingRevealStartsBeforeTheFirstTile(Action<bool, string> check)
    {
        var f = new Fixture(hiddenState: false, revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;

        f.Source.BeginReveal();
        f.Source.SetCellValue(0, "$0");
        f.Source.SetCellValue(RoundEndPath.GradeCell, "-");
        check(!card.activeSelf && CellValues(card) == SettledFooterValues && Calls(card) == "",
            "R18: Begin on an inactive card must hold its initial count-up values without painting them or driving the inactive Animator.");
        f.ReportPage.alpha = 1f;
        f.Frame();
        check(card.activeSelf && CellValues(card) == "$0,SUCCESS,1,$1100,-"
            && Calls(card) == "Revealing=true,Show",
            "R18: when the card becomes live before the first tile cue, its pending reveal must start before Show and paint the held initial values.");
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.ConfirmCell(0);
        check(CellValue(card, 0) == "$12" && Calls(card) == "Revealing=true,Show,Reveal0,Confirm0",
            "R18: a pending reveal that started in time must accept the first tile's cue, count-up and confirmation.");
        f.Source.EndReveal();
        f.Frame();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=true,Show,Reveal0,Confirm0,Revealing=false",
            "R18: ending a reveal that began pending must restore settled values and release Revealing without restarting on another frame.");
        f.Unbind();
    }

    private static void PendingRevealDropsWhenATileCueArrives(Action<bool, string> check)
    {
        foreach (bool confirmFirst in new[] { false, true })
        {
            var f = new Fixture(hiddenState: false, revealParameters: true);
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            f.PublishReportOverride();
            f.ReportSlot.Bind(f.Endgame);
            GameObject card = f.Card;
            string firstCue = confirmFirst ? "Confirm0" : "Reveal0";

            f.Source.BeginReveal();
            f.Source.SetCellValue(0, "$0");
            f.Source.SetCellValue(RoundEndPath.GradeCell, "-");
            if (confirmFirst)
                f.Source.ConfirmCell(0);
            else
                f.Source.RevealCell(0);
            check(!card.activeSelf && CellValues(card) == SettledFooterValues && Calls(card) == "",
                "R19: " + firstCue + " arriving before the Animator is live must discard the pending reveal without painting its held values.");
            f.ReportPage.alpha = 1f;
            f.Frame();
            f.Source.RevealCell(1);
            f.Source.SetCellValue(1, "$0");
            f.Source.ConfirmCell(1);
            f.Source.RevealCell(RoundEndPath.GradeCell);
            f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
            f.Source.ConfirmCell(RoundEndPath.GradeCell);
            check(card.activeSelf && CellValues(card) == SettledFooterValues && Calls(card) == "Show",
                "R19: after missing " + firstCue + ", becoming live must show only the settled report and ignore all remaining reveal cues and transient values.");
            f.Source.EndReveal();
            check(CellValues(card) == SettledFooterValues && Calls(card) == "Show,Revealing=false",
                "R19: End after the dropped " + firstCue + " must leave the report settled, with no deferred tile cues.");
            f.Unbind();
        }
    }

    private static void HiddenReportPageSettlesTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        card.GetComponent<Animator>().Calls.Clear();

        f.ReportPage.alpha = 0f;
        f.Frame();
        check(f.Source.Current.Revealing && CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false,Hide",
            "R20: the report page fading out mid-reveal must hide the card settled, releasing Revealing once despite the shared XP tenant.");
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Source.RevealCell(1);
        f.Source.SetCellValue(1, "$0");
        f.Source.ConfirmCell(1);
        f.Source.EndReveal();
        f.Frame();
        check(Shown(card) == "Report" && CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false,Hide,Show",
            "R20: the report shown again must stay settled and ignore the interrupted reveal's remaining tile cues, transient values and End.");
        f.Unbind();
    }

    private static void HideCueSettlesTheReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        HudSurfaceAttachment report = f.ReportSlot.Attachment;
        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.ConfirmCell(0);
        f.Source.RevealCell(1);
        f.Source.SetCellValue(1, "$3");
        card.GetComponent<Animator>().Calls.Clear();

        report.Play(HudMotionCue.Hide);
        f.Frame();
        check(f.Source.Current.Revealing && CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false,Hide",
            "R21: the report tenant's Hide cue mid-reveal must hide the card settled, with Revealing released and no count-up text left.");
        report.Play(HudMotionCue.Show);
        f.Frame();
        f.Source.SetCellValue(1, "$20");
        f.Source.ConfirmCell(1);
        f.Source.RevealCell(RoundEndPath.GradeCell);
        f.Source.SetCellValue(RoundEndPath.GradeCell, "?");
        f.Source.EndReveal();
        f.Frame();
        check(Shown(card) == "Report" && CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=false,Hide,Show",
            "R21: the report brought back by a Show cue must stay settled and play none of the interrupted reveal's remaining cues.");
        f.Unbind();
    }

    private static void RevealBegunBeforeTheReportShowsRunsOnceShown(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        GameObject card = f.Card;
        card.GetComponent<Animator>().Calls.Clear();

        f.Source.BeginReveal();
        f.Source.SetCellValue(0, "$0");
        f.Frame();
        check(CellValue(card, 0) == "$0" && Calls(card) == "Revealing=true",
            "R22: Begin on a card still hidden before its first Show must start the reveal, and a frame with the card still hidden must not settle it.");
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.ConfirmCell(0);
        check(CellValue(card, 0) == "$12" && Calls(card) == "Revealing=true,Show,Reveal0,Confirm0",
            "R22: once the report shows, a reveal begun before its first Show must play its tile cues and count-up normally.");
        f.Source.EndReveal();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Revealing=true,Show,Reveal0,Confirm0,Revealing=false",
            "R22: End must settle a reveal begun before the first Show.");

        f.ReportPage.alpha = 0f;
        f.Frame();
        f.Source.BeginReveal();
        f.Source.SetCellValue(1, "$1");
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Source.RevealCell(1);
        check(CellValue(card, 1) == "$1"
            && Calls(card) == "Revealing=true,Show,Reveal0,Confirm0,Revealing=false,Hide,Revealing=true,Show,Reveal1",
            "R22: a reveal begun while the report is hidden after an earlier showing must also run once it shows again; only hiding during a reveal settles it.");
        f.Source.EndReveal();
        f.Unbind();
    }

    private static void HidingTheReportDropsAPendingReveal(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        Animator animator = card.GetComponent<Animator>();
        animator.Calls.Clear();

        // The shown card's Animator cannot run, so the reveal waits for it with its initial value held.
        animator.enabled = false;
        f.Source.BeginReveal();
        f.Source.SetCellValue(0, "$0");
        f.ReportPage.alpha = 0f;
        f.Frame();
        animator.enabled = true;
        f.ReportPage.alpha = 1f;
        f.Frame();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Show",
            "R23: hiding the report must drop a reveal still waiting for its Animator, so the reshown card neither starts it nor paints its held value.");
        f.Source.RevealCell(0);
        f.Source.SetCellValue(0, "$12");
        f.Source.ConfirmCell(0);
        f.Source.EndReveal();
        f.Frame();
        check(CellValues(card) == SettledFooterValues && Calls(card) == "Show",
            "R23: the dropped reveal's remaining tile cues, values and End must leave the reshown report settled.");
        f.Unbind();
    }

    // #1523 G3h: the XP panel's optional lines and motion. Next and Gain stay disabled while the entry carries no next
    // rank or gain; XpShow fires when the card comes up on, or moves to, the XP panel. #1523 G3i: Promote fires on a
    // promoted entry's rank change while that panel is selected, never on the first write or on another panel.
    private static void XpPanelCuesItsEntranceAndARankChange(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true);
            f.FillReport();
            f.Hud.playerLevelText.text = "Intern";
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            GameObject card = f.Card;
            check(!IsActive(card, RoundEndPath.XpNext) && !IsActive(card, RoundEndPath.XpGain),
                "R24: the XP panel's optional Next and Gain lines must stay disabled while the entry carries no next rank or gain.");

            // The entry raises the rank from here on.
            HudRoundEndRank.Publish(139, 0, "Part-timer", 50, true);
            f.ReportPage.alpha = 1f;
            f.Frame();
            f.Hud.playerLevelText.text = "Part-timer";
            f.Frame();
            check(Text(card, RoundEndPath.Rank) == "Part-timer" && Calls(card) == "Play:Hidden,Show",
                "R24: a promoted entry's rank change while the report is selected must neither stamp the rank (Promote) nor cue the XP entrance.");

            f.XpPage.alpha = 1f;
            f.Frame();
            check(Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Advance,XpShow",
                "R24: moving the card to the XP panel must fire XpShow after the Advance.");
            f.Hud.playerLevelText.text = "Employee";
            f.Frame();
            f.Frame();
            check(Text(card, RoundEndPath.Rank) == "Employee" && Calls(card) == "Play:Hidden,Show,Advance,XpShow,Promote",
                "R24: a promoted entry's rank change while the XP panel is selected must fire Promote once.");

            f.XpPage.alpha = 0f;
            f.ReportPage.alpha = 0f;
            f.Frame();
            f.XpPage.alpha = 1f;
            f.Frame();
            check(Calls(card) == "Play:Hidden,Show,Advance,XpShow,Promote,Hide,Show,XpShow",
                "R24: a card shown again straight on the XP panel must fire XpShow after its Show.");
            f.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3h: a theme replacement while the XP panel shows (Hairline, Vanilla, Hairline) opens a fresh card on that
    // same XP entry: it comes up settled, with Show but no XpShow (the authored entrance empties the bar). The next real
    // XP entry still cues it once.
    private static void ThemeReplacementMidXpDoesNotReplayItsEntrance(Action<bool, string> check)
    {
        var f = new Fixture(xpParameters: true);
        f.FillReport();
        f.Hud.playerLevelText.text = "Intern";
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.Frame();
        f.ReportPage.alpha = 1f;
        f.XpPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        bool entered = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,XpShow";

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        f.ReportSlot.Sync();
        f.XpSlot.Sync();
        UnityEngine.Object.EndFrame();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        f.ReportSlot.Sync();
        f.XpSlot.Sync();
        f.Frame();
        f.Frame();
        GameObject replacement = f.Card;
        check(entered && (object)replacement != null && !ReferenceEquals(replacement, card) && Shown(replacement) == "XpRank"
            && Calls(replacement) == "Play:Hidden,Show",
            "R25: a theme switched away and back while the XP panel shows must bring the new card up on that panel settled, with Show and no XpShow.");

        f.XpPage.alpha = 0f;
        f.ReportPage.alpha = 0f;
        f.Frame();
        f.XpPage.alpha = 1f;
        f.Frame();
        f.Frame();
        check(Calls(replacement) == "Play:Hidden,Show,Hide,Show,XpShow",
            "R25: the next real XP entry on the replacement card must fire XpShow exactly once.");
        f.Unbind();
    }

    // #1523 G3h: a Begin replacing a running reveal (the source's End, then Begin, in one step) must reach the Animator
    // as a release first: one evaluation with Revealing false and none of the old reveal's tile cues still set, before
    // Revealing goes true again, so the controller moves every tile the old reveal showed back to hidden.
    private static void ReplacingBeginHidesTheOldRevealsTiles(Action<bool, string> check)
    {
        var f = new Fixture(revealParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.PublishReportOverride();
        f.ReportSlot.Bind(f.Endgame);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        Animator animator = card.GetComponent<Animator>();
        animator.Calls.Clear();

        f.Source.BeginReveal();
        f.Source.RevealCell(0);
        f.Source.ConfirmCell(0);
        f.Source.RevealCell(1);
        f.Source.BeginReveal();
        List<string> calls = animator.Calls;
        int begun = calls.LastIndexOf("Revealing=true");
        check(Calls(card) == "Revealing=true,Reveal0,Confirm0,Reveal1,Revealing=false,Revealing=true"
            && animator.Evaluations.Contains(begun + ":"),
            "R26: a Begin replacing a running reveal must release Revealing, then evaluate the Animator with it false and no tile cue set, then set it true; got calls ["
            + Calls(card) + "], evaluations [" + string.Join(" | ", animator.Evaluations) + "].");

        f.Source.RevealCell(0);
        f.Source.EndReveal();
        check(Calls(card) == "Revealing=true,Reveal0,Confirm0,Reveal1,Revealing=false,Revealing=true,Reveal0,Revealing=false"
            && CellValues(card) == SettledFooterValues,
            "R26: the replacement reveal must run its own cues and end settled.");
        f.Unbind();
    }

    // #1523 G3i: the XP panel's gain stamp and next-rank line read the entry's detail: the signed gain in invariant digits
    // whatever the player's culture, and the next rank upper-cased with the XP it still needs, or alone while that is
    // unknown.
    private static void XpDetailLinesReadTheEntry(Action<bool, string> check)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        HudRoundEndRank.ResetEntry();
        try
        {
            // A culture whose minus sign is not ASCII.
            var unicodeMinus = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            unicodeMinus.NumberFormat.NegativeSign = "\u2212";
            CultureInfo.CurrentCulture = unicodeMinus;

            var f = new Fixture(xpParameters: true);
            f.FillReport();
            HudRoundEndRank.Publish(139, 1, "Employee", 757, false);
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            GameObject card = f.Card;
            check(Text(card, RoundEndPath.XpGain) == "+139 XP" && IsActive(card, RoundEndPath.XpGain)
                && Text(card, RoundEndPath.XpNext) == "NEXT: EMPLOYEE  757 XP" && IsActive(card, RoundEndPath.XpNext),
                "R27: a gain of 139 must read +139 XP and the next rank NEXT: EMPLOYEE  757 XP (upper-cased, two spaces before the XP it needs), both shown; got '"
                + Text(card, RoundEndPath.XpGain) + "' and '" + Text(card, RoundEndPath.XpNext) + "'.");

            HudRoundEndRank.Publish(-20, 1, "Employee", -1, false);
            f.Frame();
            check(Text(card, RoundEndPath.XpGain) == "-20 XP" && IsActive(card, RoundEndPath.XpGain)
                && Text(card, RoundEndPath.XpNext) == "NEXT: EMPLOYEE" && IsActive(card, RoundEndPath.XpNext),
                "R27: a loss of 20 must read -20 XP with an ASCII minus whatever the culture, and an unknown remaining XP must leave NEXT: EMPLOYEE alone; got '"
                + Text(card, RoundEndPath.XpGain) + "' and '" + Text(card, RoundEndPath.XpNext) + "'.");
            f.Unbind();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3i: each detail line hides while its value is unknown: a gain of 0 hides the stamp, no next rank (the last
    // rank) hides the line, and the state cleared at a round boundary hides both.
    private static void XpDetailLinesHideWhileUnknown(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true);
            f.FillReport();
            HudRoundEndRank.Publish(139, 1, "Employee", 757, false);
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            GameObject card = f.Card;
            bool shown = IsActive(card, RoundEndPath.XpGain) && IsActive(card, RoundEndPath.XpNext);

            HudRoundEndRank.Publish(0, 1, "Employee", 757, false);
            f.Frame();
            check(shown && !IsActive(card, RoundEndPath.XpGain)
                && IsActive(card, RoundEndPath.XpNext) && Text(card, RoundEndPath.XpNext) == "NEXT: EMPLOYEE  757 XP",
                "R28: a gain of 0 must hide the gain stamp and leave the next-rank line shown.");

            HudRoundEndRank.Publish(139, 4, null, -1, false);
            f.Frame();
            check(IsActive(card, RoundEndPath.XpGain) && Text(card, RoundEndPath.XpGain) == "+139 XP"
                && !IsActive(card, RoundEndPath.XpNext),
                "R28: no next rank (the last rank) must hide the next-rank line, with the gain stamp shown again.");

            // The round boundary: the store empties and the source clears its state.
            HudRoundEndRank.ResetEntry();
            f.Source.Clear();
            f.Frame();
            check(!IsActive(card, RoundEndPath.XpGain) && !IsActive(card, RoundEndPath.XpNext),
                "R28: a cleared state must hide both the gain stamp and the next-rank line.");
            f.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3i: the theme's tier colour tints the rank text; an unknown tier, a tier the theme has no colour for and a
    // renderer without tier colours keep the text's authored colour.
    private static void RankTextTakesTheThemesTierColor(Action<bool, string> check)
    {
        var leader = new Color(0.64f, 0.36f, 1f);
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true, rankTierColor: tier => tier == 3 ? leader : (Color?)null);
            f.FillReport();
            HudRoundEndRank.Publish(139, 3, "Boss", 100, false);
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            TextMeshProUGUI rank = Get<TextMeshProUGUI>(f.Card, RoundEndPath.Rank);
            check(Same(rank.color, leader), "R29: a known tier must tint the rank text with the theme's colour for it.");
            check(rank.overrideColorTags,
                "R29: a tier tint must override colour tags in the rank text so Y4NGZUpgrades' <color> tags cannot beat it (#1523 G3j).");

            HudRoundEndRank.Publish(139, -1, "Boss", 100, false);
            f.Frame();
            check(Same(rank.color, Fixture.RankTint), "R29: an unknown tier must restore the rank text's authored colour.");
            check(!rank.overrideColorTags,
                "R29: an unknown tier must leave colour tags in the rank text live again (#1523 G3j).");

            HudRoundEndRank.Publish(139, 3, "Boss", 100, false);
            f.Frame();
            bool tinted = Same(rank.color, leader);
            HudRoundEndRank.Publish(139, 0, "Boss", 100, false);
            f.Frame();
            check(tinted && Same(rank.color, Fixture.RankTint),
                "R29: a tier the theme has no colour for must restore the rank text's authored colour too.");
            f.Unbind();

            var g = new Fixture(xpParameters: true);
            g.FillReport();
            HudRoundEndRank.Publish(139, 3, "Boss", 100, false);
            g.Source.ReadReport(g.Hud);
            g.ReportSlot.Bind(g.Endgame);
            g.XpSlot.Bind(g.LevelUp);
            g.Frame();
            check(g.Source.Current.RankTier == 3 && Same(Get<TextMeshProUGUI>(g.Card, RoundEndPath.Rank).color, Fixture.RankTint),
                "R29: a renderer without tier colours must keep the rank text's authored colour for any tier.");
            g.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3i: Promote fires once per XP entry, at the first rank-text change of a promoted entry while the XP panel is
    // selected: never for a demotion or on another panel, and again only after a write that is not a promotion or at the
    // next XP entrance.
    private static void PromoteFiresOncePerPromotedEntry(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true);
            f.FillReport();
            f.FillFines();
            HudRoundEndRank.Publish(139, 0, "Part-timer", 50, true);
            f.Source.ReadReport(f.Hud);
            f.Source.ReadFines(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.FinesSlot.Bind(f.Penalty);
            f.Frame();
            f.ReportPage.alpha = 1f;
            f.XpPage.alpha = 1f;
            f.Frame();
            GameObject card = f.Card;
            bool entered = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,XpShow";

            f.Hud.playerLevelText.text = "Part-timer";
            f.Frame();
            f.Hud.playerLevelText.text = "Employee";
            f.Frame();
            check(entered && Text(card, RoundEndPath.Rank) == "Employee" && Calls(card) == "Play:Hidden,Show,XpShow,Promote",
                "R30: a promoted entry whose rank text changes twice on the XP panel (Intern, Part-timer, Employee) must fire Promote exactly once; got "
                + Calls(card) + ".");

            HudRoundEndRank.Publish(-20, 1, "Employee", 10, false);
            f.Hud.playerLevelText.text = "Part-timer";
            f.Frame();
            check(Text(card, RoundEndPath.Rank) == "Part-timer" && Calls(card) == "Play:Hidden,Show,XpShow,Promote",
                "R30: a demotion's rank text change must not fire Promote.");

            HudRoundEndRank.Publish(139, 1, "Employee", 50, true);
            f.Hud.playerLevelText.text = "Employee";
            f.Frame();
            check(Calls(card) == "Play:Hidden,Show,XpShow,Promote,Promote",
                "R30: after a write that is not a promotion, the next promoted rank change must fire Promote once again.");

            f.XpPage.alpha = 0f;
            f.ReportPage.alpha = 0f;
            f.Frame();
            f.XpPage.alpha = 1f;
            f.Frame();
            f.Hud.playerLevelText.text = "Leader";
            f.Frame();
            check(Calls(card) == "Play:Hidden,Show,XpShow,Promote,Promote,Hide,Show,XpShow,Promote",
                "R30: the next XP entrance must let the promoted entry's next rank change fire Promote once again.");

            // Another panel: the fines page shows over the XP page.
            HudRoundEndRank.Publish(139, 3, "Boss", 100, false);
            f.Frame();
            f.FinesPage.alpha = 1f;
            f.Frame();
            HudRoundEndRank.Publish(139, 3, "Boss", 100, true);
            f.Hud.playerLevelText.text = "Boss";
            f.Frame();
            check(Shown(card) == "Fines" && Text(card, RoundEndPath.Rank) == "Boss"
                && Calls(card) == "Play:Hidden,Show,XpShow,Promote,Promote,Hide,Show,XpShow,Promote,Advance",
                "R30: a promoted rank change while another panel is selected must not fire Promote.");
            f.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3i: a theme switched away and back after the promotion fired opens a new card on the same promoted entry:
    // its first rank write is not a change, so it plays neither XpShow nor Promote.
    private static void ThemeReplacementMidXpDoesNotReplayThePromotion(Action<bool, string> check)
    {
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true);
            f.FillReport();
            HudRoundEndRank.Publish(139, 0, "Part-timer", 50, true);
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            f.ReportPage.alpha = 1f;
            f.XpPage.alpha = 1f;
            f.Frame();
            f.Hud.playerLevelText.text = "Part-timer";
            f.Frame();
            GameObject card = f.Card;
            bool promoted = Calls(card) == "Play:Hidden,Show,XpShow,Promote";

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            f.ReportSlot.Sync();
            f.XpSlot.Sync();
            UnityEngine.Object.EndFrame();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            f.ReportSlot.Sync();
            f.XpSlot.Sync();
            f.Frame();
            f.Frame();
            GameObject replacement = f.Card;
            check(promoted && (object)replacement != null && !ReferenceEquals(replacement, card) && Shown(replacement) == "XpRank"
                && Text(replacement, RoundEndPath.Rank) == "Part-timer" && Calls(replacement) == "Play:Hidden,Show",
                "R31: a theme switched away and back after Promote fired must bring the new card up on the promoted entry with Show alone, neither XpShow nor Promote.");
            f.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3i: a prefab without XpRank/Gain and XpRank/Next (one built before G3h) still binds: its rank and tint draw,
    // and the detail writes skip the lines it lacks.
    private static void PrefabWithoutXpDetailLinesSkipsThem(Action<bool, string> check)
    {
        var boss = new Color(0.99f, 0.45f, 0f);
        HudRoundEndRank.ResetEntry();
        try
        {
            var f = new Fixture(xpParameters: true, xpDetail: false, rankTierColor: _ => boss);
            f.FillReport();
            HudRoundEndRank.Publish(139, 4, "Boss", 100, true);
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            GameObject card = f.Card;
            bool drawn = (object)card != null && Text(card, RoundEndPath.Rank) == "Intern"
                && Same(Get<TextMeshProUGUI>(card, RoundEndPath.Rank).color, boss);

            var view = f.XpSlot.Attachment as IHudRoundEndView;
            Exception thrown = null;
            try
            {
                view.SetXpDetail(-20, "Boss", 5);
                view.SetXpDetail(0, null, -1);
                view.SetXpRankColor(null);
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            check(drawn && view != null && thrown == null
                && Same(Get<TextMeshProUGUI>(card, RoundEndPath.Rank).color, Fixture.RankTint)
                && Text(card, Fixture.LegacyGain) == null && IsActive(card, Fixture.LegacyGain)
                && Text(card, Fixture.LegacyNext) == null && IsActive(card, Fixture.LegacyNext),
                "R32: a prefab without XpRank/Gain and XpRank/Next must bind and draw its rank and tint, and every detail write must skip the lines it lacks without throwing"
                + (thrown != null ? "; threw " + thrown.GetType().Name + ": " + thrown.Message : string.Empty) + ".");
            f.Unbind();
        }
        finally
        {
            HudRoundEndRank.ResetEntry();
        }
    }

    // #1523 G3l: a Hide the Animator never took must not leave the card drawn. While the Animator cannot run, the next
    // frame sets the card's root group to 0 (Zeroed), once; once it runs again still in Shown with the card undrawn, it
    // is posed Hidden without a fade (Snapped). A running Animator still in Shown with the card drawn takes Hide again
    // (Reasserted), never mid-transition or once it is hiding; the edge's Hide also clears the pending Show.
    private static void DroppedHideCannotLeaveTheCardDrawn(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.ReportPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        Animator animator = card.GetComponent<Animator>();
        CanvasGroup root = card.GetComponent<CanvasGroup>();
        // #1523 R1: the card is created undrawn; the Show clip draws it (the stub Animator runs no clip).
        root.alpha = 1f;
        bool shown = Shown(card) == "Report" && Calls(card) == "Play:Hidden,Show" && root.alpha == 1f;

        animator.enabled = false;
        f.ReportPage.alpha = 0f;
        f.Frame();
        bool dropped = Calls(card) == "Play:Hidden,Show" && root.alpha == 1f;
        f.Frame();
        bool zeroed = root.alpha == 0f;
        int writes = root.AlphaWrites;
        f.Frame();
        check(shown && dropped && zeroed && root.AlphaWrites == writes && Calls(card) == "Play:Hidden,Show",
            "G3l-1: a Hide dropped on an Animator that cannot run (no Hide set on the edge frame) must set the card's root group to 0 on the next frame, once, with nothing triggered.");

        animator.enabled = true;
        animator.CurrentState = "Shown";
        f.Frame();
        bool snapped = Calls(card) == "Play:Hidden,Show,Play:Hidden";
        animator.CurrentState = "Hidden";
        f.Frame();
        check(snapped && Calls(card) == "Play:Hidden,Show,Play:Hidden" && root.alpha == 0f,
            "G3l-1: an Animator running again still in Shown over an undrawn card must be posed Hidden without a fade (Play:Hidden, no Hide trigger), then left alone once it reads Hidden.");
        f.Unbind();

        var g = new Fixture();
        g.FillReport();
        g.Source.ReadReport(g.Hud);
        g.ReportSlot.Bind(g.Endgame);
        g.ReportPage.alpha = 1f;
        g.Frame();
        GameObject running = g.Card;
        Animator runningAnimator = running.GetComponent<Animator>();
        CanvasGroup runningRoot = running.GetComponent<CanvasGroup>();
        runningRoot.alpha = 1f;
        runningAnimator.CurrentState = "Shown";
        int rootWrites = runningRoot.AlphaWrites;
        g.ReportPage.alpha = 0f;
        g.Frame();
        bool edge = Calls(running) == "Play:Hidden,Show,Hide";
        runningAnimator.Update(0f);
        bool cleared = runningAnimator.Evaluations[runningAnimator.Evaluations.Count - 1] == "3:Hide";
        g.Frame();
        check(edge && cleared && Calls(running) == "Play:Hidden,Show,Hide,Hide" && runningRoot.alpha == 1f
            && runningRoot.AlphaWrites == rootWrites,
            "G3l-1: the edge's Hide must clear the pending Show, and a running Animator still in Shown over a drawn card on the next frame must take Hide again (Reasserted), its root group left to the clips.");

        runningAnimator.InTransition = true;
        g.Frame();
        runningAnimator.InTransition = false;
        runningAnimator.CurrentState = "Hide";
        g.Frame();
        check(Calls(running) == "Play:Hidden,Show,Hide,Hide" && runningRoot.AlphaWrites == rootWrites,
            "G3l-1: a card mid-transition, or in the Hide state, must not take Hide again.");
        g.Unbind();
    }

    // #1523 G3l: an XP presentation ended by its Hide cue stays out while vanilla's LevelUp page stays visible, or shows
    // again, until the next Show cue.
    private static void CueHiddenXpPageStaysOutWhileVisible(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.XpPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        Animator animator = card.GetComponent<Animator>();
        HudSurfaceAttachment xp = f.XpSlot.Attachment;
        bool onXp = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show";

        xp.Play(HudMotionCue.Hide);
        f.Frame();
        bool hidden = Calls(card) == "Play:Hidden,Show,Hide";
        animator.CurrentState = "Hidden";
        for (int i = 0; i < 3; i++)
            f.Frame();
        f.XpPage.alpha = 0f;
        f.Frame();
        f.XpPage.alpha = 1f;
        f.Frame();
        f.Frame();
        check(onXp && hidden && Calls(card) == "Play:Hidden,Show,Hide",
            "G3l-2: after the XP slot's Hide cue the card must hide, and stay hidden (no Show or Advance) while the LevelUp page stays visible or shows again.");

        xp.Play(HudMotionCue.Show);
        f.Frame();
        check(Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Hide,Show",
            "G3l-2: the XP slot's next Show cue must bring the card back on the XP panel.");
        f.Unbind();
    }

    // #1523 G3l: Contracted's XP hand-back (EndXp) plays the XP slot's Advance, then Hide: with vanilla's LevelUp page
    // still visible, the card must end hidden, its XP tenant out until the next Show.
    private static void XpHandBackHidesTheCardOverAVisibleLevelUpPage(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.XpPage.alpha = 1f;
        f.Frame();
        f.ReportPage.alpha = 0f;
        f.Frame();
        GameObject card = f.Card;
        var xp = f.XpSlot.Attachment as HudRoundEndTenant;
        bool onXp = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Advance";

        if (xp != null)
        {
            xp.Play(HudMotionCue.Advance);
            xp.Play(HudMotionCue.Hide);
        }
        f.Frame();
        f.Frame();
        f.Frame();
        check(onXp && xp != null && xp.CueHidden && !xp.EligibleRead && f.XpPage.alpha == 1f
            && Calls(card) == "Play:Hidden,Show,Advance,Hide",
            "G3l-3: the XP slot's Advance then Hide (Contracted's EndXp) over a still-visible LevelUp page must end the card on Hide, its XP tenant reading CueHidden.");
        f.Unbind();
    }

    // #1523 G3l: the round boundary (HudRoundEndCard.EndRound) ends the report and XP presentations on every live card:
    // the card hides on its next frame although both pages stay visible, the Fines tenant is untouched, and the next
    // Show cue on each re-arms it.
    private static void RoundEndEndsTheReportAndXpPresentations(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.FillFines();
        f.Source.ReadReport(f.Hud);
        f.Source.ReadFines(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.FinesSlot.Bind(f.Penalty);
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.XpPage.alpha = 1f;
        f.Frame();
        GameObject card = f.Card;
        var report = f.ReportSlot.Attachment as HudRoundEndTenant;
        var xp = f.XpSlot.Attachment as HudRoundEndTenant;
        var fines = f.FinesSlot.Attachment as HudRoundEndTenant;
        bool onXp = report != null && xp != null && fines != null && Shown(card) == "XpRank"
            && Calls(card) == "Play:Hidden,Show,Advance";

        HudRoundEndCard.EndRound();
        f.Frame();
        f.Frame();
        check(onXp && Calls(card) == "Play:Hidden,Show,Advance,Hide" && report.CueHidden && xp.CueHidden && !fines.CueHidden,
            "G3l-4: EndRound must hide the card on its next frame with the report and XP pages still visible: the Report and XpRank tenants read CueHidden, the Fines tenant does not.");

        f.FinesPage.alpha = 1f;
        f.Frame();
        bool finesShown = Shown(card) == "Fines" && Calls(card) == "Play:Hidden,Show,Advance,Hide,Show";
        f.FinesPage.alpha = 0f;
        f.Frame();
        check(finesShown && Calls(card) == "Play:Hidden,Show,Advance,Hide,Show,Hide",
            "G3l-4: after EndRound the Fines page must still show the card, and with it gone the ended report and XP pages, still visible, must leave the card hidden.");

        report.Play(HudMotionCue.Show);
        f.Frame();
        bool reportBack = Shown(card) == "Report" && Calls(card) == "Play:Hidden,Show,Advance,Hide,Show,Hide,Show";
        xp.Play(HudMotionCue.Show);
        f.Frame();
        check(reportBack && Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Advance,Hide,Show,Hide,Show,Advance"
            && !report.CueHidden && !xp.CueHidden,
            "G3l-4: the next round's Report Show cue must bring the report back, and the XP Show cue the XP panel.");
        f.Unbind();
    }

    // #1523 G3l: the hold on a hidden card leaves a settled one alone: after the usual Show, Advance (with XpShow) and
    // Hide, frames whose Animator reads no card state or Hide over the still-drawn card, then Hidden once the Hide clip
    // lowered it, trigger nothing and never write the root group. #1523 R1: a settled Hidden over a drawn root is no
    // longer left alone; it is zeroed (R1-zero).
    private static void SettledHiddenCardIsLeftAlone(Action<bool, string> check)
    {
        var f = new Fixture(xpParameters: true);
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.Frame();
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.XpPage.alpha = 1f;
        f.Frame();
        f.ReportPage.alpha = 0f;
        f.XpPage.alpha = 0f;
        f.Frame();
        GameObject card = f.Card;
        Animator animator = card.GetComponent<Animator>();
        CanvasGroup root = card.GetComponent<CanvasGroup>();
        bool normal = Calls(card) == "Play:Hidden,Show,Advance,XpShow,Hide";

        // The Show clip drew the card (the stub Animator runs no clip); the Hide clip has yet to lower it.
        root.alpha = 1f;
        int writes = root.AlphaWrites;
        foreach (string state in new[] { null, "Hide" })
        {
            animator.CurrentState = state;
            f.Frame();
            f.Frame();
        }
        bool drawnLeft = root.alpha == 1f && root.AlphaWrites == writes;

        // The Hide clip's end: Hidden over an undrawn root.
        animator.CurrentState = "Hidden";
        root.alpha = 0f;
        writes = root.AlphaWrites;
        f.Frame();
        f.Frame();
        check(normal && drawnLeft && Calls(card) == "Play:Hidden,Show,Advance,XpShow,Hide" && root.AlphaWrites == writes && root.alpha == 0f,
            "G3l-5: the report's Show, the XP panel's Advance and XpShow, then Hide must play as before, and later frames with the Animator in no card state or Hide over a drawn card, or (#1523 R1) in Hidden over an undrawn one, must add no call and write no root alpha.");
        f.Unbind();
    }

    // #1523 G3l: a Show cue reads the page's group chain again, so a CanvasGroup added on it since the bind (here on
    // EndgameStats, above the LevelUp page) counts: at alpha 0 it keeps the card off the XP panel although the page's
    // own group reads 1.
    private static void ShowCueRereadsThePageGroupChain(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.XpSlot.Bind(f.LevelUp);
        f.Frame();
        GameObject card = f.Card;
        CanvasGroup veil = f.Endgame.gameObject.AddComponent<CanvasGroup>();
        veil.alpha = 0f;

        f.XpSlot.Attachment.Play(HudMotionCue.Show);
        f.XpPage.alpha = 1f;
        f.Frame();
        f.Frame();
        check(Calls(card) == "Play:Hidden",
            "G3l-6: after the XP slot's Show cue a group added at alpha 0 above the LevelUp page since the bind must keep the card hidden, though the page's own group reads 1.");

        veil.alpha = 1f;
        f.Frame();
        check(Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show",
            "G3l-6: once that group shows, the card must show the XP panel.");
        f.Unbind();
    }

    // #1523 G3l: with Core's log present, each card move logs one Info line naming its panel and whether its trigger was
    // set, a tenant's eligibility flip one Debug line, and a hide episode its first re-assert at Info and a different
    // result later at Debug, each once; a Show ends the episode.
    private static void CardLogsEveryMoveAndOneReassertPerHideEpisode(Action<bool, string> check)
    {
        var log = new Y4NGZCore.CoreLogRecorder();
        Y4NGZCore.CorePlugin.Log = log;
        try
        {
            var f = new Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            f.Frame();
            GameObject card = f.Card;
            Animator animator = card.GetComponent<Animator>();
            CanvasGroup root = card.GetComponent<CanvasGroup>();

            int start = log.Lines.Count;
            f.ReportPage.alpha = 1f;
            f.Frame();
            List<string> flips = Logged(log, start, "Debug", CardLog + "tenant ");
            // #1523 R1: the card is created undrawn; the Show clip draws it (the stub Animator runs no clip).
            root.alpha = 1f;
            f.XpPage.alpha = 1f;
            f.Frame();
            f.ReportPage.alpha = 0f;
            f.XpPage.alpha = 0f;
            animator.CurrentState = "Shown";
            f.Frame();
            List<string> moves = Logged(log, start, "Info", CardLog);
            check(moves.Count == 3 && moves[0].StartsWith(CardLog + "Show panel=Report driven=true ", StringComparison.Ordinal)
                && moves[1].StartsWith(CardLog + "Advance panel=XpRank driven=true ", StringComparison.Ordinal)
                && moves[2].StartsWith(CardLog + "Hide panel=XpRank driven=true shown=false ", StringComparison.Ordinal)
                && flips.Count == 1 && flips[0].StartsWith(CardLog + "tenant Report(", StringComparison.Ordinal),
                "G3l-7: a Show, an Advance and a Hide must each log one Info line '[Y4NGZCore] [RoundEndCard] <move> panel=<Panel> driven=<bool>', and the report page showing one Debug tenant line, got " + Joined(log, start) + ".");

            int stuck = log.Lines.Count;
            for (int i = 0; i < 5; i++)
                f.Frame();
            List<string> reasserts = Logged(log, stuck, "Info", CardLog);
            check(reasserts.Count == 1
                && reasserts[0].StartsWith(CardLog + "hide re-assert panel=XpRank result=Reasserted shown=false ", StringComparison.Ordinal)
                && Logged(log, stuck, "Debug", CardLog).Count == 0,
                "G3l-7: a card stuck in Shown for 5 frames after its Hide must log exactly one Info hide re-assert line (Reasserted) and nothing else, got " + Joined(log, stuck) + ".");

            int later = log.Lines.Count;
            animator.enabled = false;
            f.Frame();
            f.Frame();
            List<string> zeroed = Logged(log, later, "Debug", CardLog);
            check(root.alpha == 0f && zeroed.Count == 1
                && zeroed[0].StartsWith(CardLog + "hide re-assert panel=XpRank result=Zeroed ", StringComparison.Ordinal)
                && Logged(log, later, "Info", CardLog).Count == 0,
                "G3l-7: a different re-assert result later in the same hide episode (the Animator stopped: Zeroed) must log one Debug line and no Info, got " + Joined(log, later) + ".");

            // The next Show clip draws the card again; this time its Hide is dropped.
            animator.enabled = true;
            root.alpha = 1f;
            int episode = log.Lines.Count;
            f.ReportPage.alpha = 1f;
            f.Frame();
            animator.enabled = false;
            f.ReportPage.alpha = 0f;
            f.Frame();
            f.Frame();
            List<string> second = Logged(log, episode, "Info", CardLog);
            check(second.Count == 3 && second[0].StartsWith(CardLog + "Show panel=Report driven=true ", StringComparison.Ordinal)
                && second[1].StartsWith(CardLog + "Hide panel=Report driven=false ", StringComparison.Ordinal)
                && second[2].StartsWith(CardLog + "hide re-assert panel=Report result=Zeroed ", StringComparison.Ordinal),
                "G3l-7: a Show must end the hide episode: a Hide dropped on an Animator that cannot run must log driven=false, and the new episode's first re-assert (Zeroed again) must log at Info, got " + Joined(log, episode) + ".");
            f.Unbind();
        }
        finally
        {
            Y4NGZCore.CorePlugin.Log = null;
        }
    }

    // #1523 R1: a card bound after vanilla's report and XP pages closed (the theme switched on after the round, or a
    // late bind) must be undrawn from its creation. The shipped prefab authors its root group at alpha 1 and its Hidden
    // state writes nothing, so StartHidden sets the root to 0 in the first Attach, before any frame; with no Show cue
    // and both pages at 0, later frames keep it there and cue nothing.
    private static void CardBoundOverClosedPagesStartsUndrawn(Action<bool, string> check)
    {
        var log = new Y4NGZCore.CoreLogRecorder();
        Y4NGZCore.CorePlugin.Log = log;
        try
        {
            var f = new Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            bool authored = f.ReportSource.Prefab.GetComponent<CanvasGroup>().alpha == 1f;
            int start = log.Lines.Count;
            f.ReportSlot.Bind(f.Endgame);
            GameObject card = f.Card;
            Animator animator = card.GetComponent<Animator>();
            CanvasGroup root = card.GetComponent<CanvasGroup>();
            check(authored && f.ReportPage.alpha == 0f && f.XpPage.alpha == 0f && root.alpha <= 0.02f && Calls(card) == "Play:Hidden",
                "R1-a: the first Attach over closed report and XP pages must create the card posed Hidden with its root group undrawn (alpha at most 0.02, from the prefab's authored 1) before any frame runs (StartHidden's root alpha write).");

            f.XpSlot.Bind(f.LevelUp);
            // Where Play(Hidden) leaves the real Animator.
            animator.CurrentState = "Hidden";
            int writes = root.AlphaWrites;
            for (int i = 0; i < 3; i++)
                f.Frame();
            check(root.alpha == 0f && root.AlphaWrites == writes && Calls(card) == "Play:Hidden"
                && Logged(log, start, "Info", CardLog).Count == 0,
                "R1-a: with no Show cue and both pages closed, 3 frames must keep the root group at 0 without writing it, set no Show, Advance or Hide trigger and log no Show line, got " + Joined(log, start) + ".");
            f.Unbind();
        }
        finally
        {
            Y4NGZCore.CorePlugin.Log = null;
        }
    }

    // #1523 R1: an undone hide under a settled Hidden (the playtest's cardAlpha=1.00 with no eligible tenant). Hidden is
    // a motionless state that writes nothing, so the hold sets the drawn root to 0 itself (Zeroed), once, and logs one
    // Info re-assert. Hide (its clip lowers the root), a transition, and Hidden over an undrawn root write nothing.
    private static void SettledHiddenOverADrawnRootIsZeroed(Action<bool, string> check)
    {
        var log = new Y4NGZCore.CoreLogRecorder();
        Y4NGZCore.CorePlugin.Log = log;
        try
        {
            var f = new Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            GameObject card = f.Card;
            Animator animator = card.GetComponent<Animator>();
            CanvasGroup root = card.GetComponent<CanvasGroup>();
            animator.CurrentState = "Hidden";
            root.alpha = 1f;

            int start = log.Lines.Count;
            int writes = root.AlphaWrites;
            f.Frame();
            bool zeroed = root.alpha == 0f && root.AlphaWrites == writes + 1;
            for (int i = 0; i < 3; i++)
                f.Frame();
            List<string> reasserts = Logged(log, start, "Info", CardLog);
            check(zeroed && root.AlphaWrites == writes + 1 && Calls(card) == "Play:Hidden" && reasserts.Count == 1
                && reasserts[0].StartsWith(CardLog + "hide re-assert panel=Report result=Zeroed shown=false cardAlpha=0.00 ", StringComparison.Ordinal)
                && Logged(log, start, "Debug", CardLog + "hide re-assert").Count == 0,
                "R1-zero: an Animator settled in Hidden over a drawn root (alpha 1) with no eligible tenant must have the root set to 0 on the first frame (Zeroed), once, with no trigger, and log exactly one Info 'hide re-assert panel=Report result=Zeroed shown=false cardAlpha=0.00' line, got " + Joined(log, start) + ".");

            animator.CurrentState = "Hide";
            root.alpha = 1f;
            writes = root.AlphaWrites;
            f.Frame();
            f.Frame();
            bool hideLeft = root.alpha == 1f && root.AlphaWrites == writes;
            animator.CurrentState = "Hidden";
            animator.InTransition = true;
            f.Frame();
            bool transitionLeft = root.alpha == 1f && root.AlphaWrites == writes;
            animator.InTransition = false;
            root.alpha = 0f;
            writes = root.AlphaWrites;
            f.Frame();
            f.Frame();
            check(hideLeft && transitionLeft && root.alpha == 0f && root.AlphaWrites == writes && Calls(card) == "Play:Hidden",
                "R1-zero: the Hide state or a transition over a drawn root (the clip is lowering it), and Hidden over an undrawn root, must write no root alpha and set no trigger (Hiding).");
            f.Unbind();
        }
        finally
        {
            Y4NGZCore.CorePlugin.Log = null;
        }
    }

    // #1523 R1: Contracted's round end on the real card. BeginReport cues Show on the report and XP tenants (bound at
    // fill, pages hidden); the Text page shows the report and the LevelUp page moves the card to XP. Here vanilla's
    // stats clip is held, so Text stays at 1 under LevelUp; EndXp plays XP Advance, XP Hide and report Hide, and the next
    // frame must hide the card though both pages still show. Once the Hide clip ends in Hidden over an undrawn root,
    // later frames stay quiet. Without Contracted (Y4NGZUI's own slots, no Hide cue) the card hides when both pages fade.
    private static void ContractedEndXpHidesTheCardOverHeldPages(Action<bool, string> check)
    {
        var log = new Y4NGZCore.CoreLogRecorder();
        Y4NGZCore.CorePlugin.Log = log;
        try
        {
            var f = new Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            GameObject card = f.Card;
            Animator animator = card.GetComponent<Animator>();
            CanvasGroup root = card.GetComponent<CanvasGroup>();
            HudSurfaceAttachment report = f.ReportSlot.Attachment;
            HudSurfaceAttachment xp = f.XpSlot.Attachment;
            animator.CurrentState = "Hidden";
            report.Play(HudMotionCue.Show);
            xp.Play(HudMotionCue.Show);
            f.Frame();
            bool waiting = Calls(card) == "Play:Hidden" && root.alpha == 0f;

            f.ReportPage.alpha = 1f;
            f.Frame();
            bool onReport = Shown(card) == "Report" && Calls(card) == "Play:Hidden,Show";
            // The Show clip draws the card (the stub Animator runs no clip).
            animator.CurrentState = "Shown";
            root.alpha = 1f;
            f.XpPage.alpha = 1f;
            f.Frame();
            bool onXp = Shown(card) == "XpRank" && Calls(card) == "Play:Hidden,Show,Advance";

            int start = log.Lines.Count;
            xp.Play(HudMotionCue.Advance);
            xp.Play(HudMotionCue.Hide);
            report.Play(HudMotionCue.Hide);
            f.Frame();
            List<string> moves = Logged(log, start, "Info", CardLog);
            check(waiting && onReport && onXp && f.ReportPage.alpha == 1f && f.XpPage.alpha == 1f
                && Calls(card) == "Play:Hidden,Show,Advance,Hide" && moves.Count == 1
                && moves[0].StartsWith(CardLog + "Hide panel=XpRank driven=true shown=false ", StringComparison.Ordinal),
                "R1-b: after Show on Text and Advance on LevelUp, EndXp's XP Advance, XP Hide and report Hide over a held Text page and a visible LevelUp page must cue Hide (driven=true) on the very next frame, got " + Joined(log, start) + ".");

            animator.CurrentState = "Hide";
            f.Frame();
            animator.CurrentState = "Hidden";
            root.alpha = 0f;
            int writes = root.AlphaWrites;
            for (int i = 0; i < 3; i++)
                f.Frame();
            check(Calls(card) == "Play:Hidden,Show,Advance,Hide" && root.alpha == 0f && root.AlphaWrites == writes
                && Logged(log, start, "Info", CardLog + "hide re-assert").Count == 0
                && Logged(log, start, "Debug", CardLog + "hide re-assert").Count == 0,
                "R1-b: once the Hide clip ends in Hidden over an undrawn root, later frames with both pages still visible must add no call, write no root alpha and log no hide re-assert, got " + Joined(log, start) + ".");
            f.Unbind();

            var g = new Fixture();
            g.FillReport();
            g.Source.ReadReport(g.Hud);
            g.ReportSlot.Bind(g.Endgame);
            g.XpSlot.Bind(g.LevelUp);
            GameObject plain = g.Card;
            Animator plainAnimator = plain.GetComponent<Animator>();
            CanvasGroup plainRoot = plain.GetComponent<CanvasGroup>();
            plainAnimator.CurrentState = "Hidden";
            g.ReportSlot.Attachment.Play(HudMotionCue.Show);
            g.XpSlot.Attachment.Play(HudMotionCue.Show);
            g.ReportPage.alpha = 1f;
            g.Frame();
            plainAnimator.CurrentState = "Shown";
            plainRoot.alpha = 1f;
            g.XpPage.alpha = 1f;
            g.Frame();
            // Vanilla's stats clip fades Text (8.683 s), then LevelUp (11.65 s).
            g.ReportPage.alpha = 0f;
            g.Frame();
            bool stillXp = Shown(plain) == "XpRank" && Calls(plain) == "Play:Hidden,Show,Advance";
            int fade = log.Lines.Count;
            g.XpPage.alpha = 0f;
            g.Frame();
            List<string> hide = Logged(log, fade, "Info", CardLog);
            plainAnimator.CurrentState = "Hidden";
            plainRoot.alpha = 0f;
            int plainWrites = plainRoot.AlphaWrites;
            for (int i = 0; i < 3; i++)
                g.Frame();
            check(stillXp && Calls(plain) == "Play:Hidden,Show,Advance,Hide" && hide.Count == 1
                && hide[0].StartsWith(CardLog + "Hide panel=XpRank driven=true shown=false ", StringComparison.Ordinal)
                && plainRoot.alpha == 0f && plainRoot.AlphaWrites == plainWrites
                && Logged(log, fade, "Info", CardLog).Count == 1,
                "R1-b: without Contracted's Hide cues the card must stay on XP while the Text page fades, cue Hide (driven=true) on the frame the LevelUp page fades, and stay quiet once Hidden over an undrawn root, got " + Joined(log, fade) + ".");
            g.Unbind();
        }
        finally
        {
            Y4NGZCore.CorePlugin.Log = null;
        }
    }

    // #1523 R1: the HUD theme switched from Vanilla to Hairline after a finished round. The real slots bound under
    // Vanilla (no renderer) attach the Hairline renderer in Sync over pages vanilla's clips already left at 0, so the new
    // card must start undrawn and stay so with no Show cue.
    private static void ThemeSwitchedOnAfterTheRoundKeepsTheCardUndrawn(Action<bool, string> check)
    {
        var log = new Y4NGZCore.CoreLogRecorder();
        Y4NGZCore.CorePlugin.Log = log;
        try
        {
            var f = new Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            f.ReportSlot.Bind(f.Endgame);
            f.XpSlot.Bind(f.LevelUp);
            bool vanilla = !f.ReportSlot.IsThemed && !f.XpSlot.IsThemed && f.Card == null;

            int start = log.Lines.Count;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            bool attached = f.ReportSlot.Sync();
            GameObject card = f.Card;
            CanvasGroup root = card.GetComponent<CanvasGroup>();
            bool undrawn = attached && root.alpha <= 0.02f && Calls(card) == "Play:Hidden";
            f.XpSlot.Sync();
            // Where Play(Hidden) leaves the real Animator.
            card.GetComponent<Animator>().CurrentState = "Hidden";
            for (int i = 0; i < 3; i++)
                f.Frame();
            check(vanilla && undrawn && f.ReportSlot.IsThemed && f.XpSlot.IsThemed && root.alpha <= 0.02f
                && Calls(card) == "Play:Hidden" && Logged(log, start, "Info", CardLog).Count == 0,
                "R1-c: slots bound under Vanilla must attach the Hairline card in Sync with its root group undrawn (alpha at most 0.02, posed Hidden) over report and XP pages already at 0, and keep it undrawn for 3 frames with no Show cue and no card line logged, got " + Joined(log, start) + ".");
            f.Unbind();
        }
        finally
        {
            Y4NGZCore.CorePlugin.Log = null;
        }
    }

    // #1789 (W4B-a): through the round-end window the card re-asserts its stock every frame, not only on a cued move or a
    // refresh: a claimed group something raised since (a player-count mod's slot, vanilla's clip) is hidden again by the
    // next Flush of a card that stays where it is.
    private static void ShownCardPutsARaisedStockGroupBackInOneFrame(Action<bool, string> check)
    {
        Fixture f = ShownSteadyOnTheReport();
        GameObject card = f.Card;
        bool steady = Calls(card) == "Play:Hidden,Show" && Shown(card) == "Report" && f.TextBody.alpha == 0f;
        f.TextBody.alpha = 1f;
        f.Frame();
        check(steady && Calls(card) == "Play:Hidden,Show" && f.TextBody.alpha == 0f
            && HudSuppressionRegistry.IsSuppressed(f.TextBody),
            "W4B-a: a claimed stock group raised externally (Text/Body to 1) must be back at 0, still suppressed, after one Flush of a card shown steady on the Report, with no move cued.");
        f.Unbind();
    }

    // #1789 (W4B-b): the same per-frame hold covers the stock Graphics the card disables.
    private static void ShownCardDisablesARaisedStockGraphicInOneFrame(Action<bool, string> check)
    {
        Fixture f = ShownSteadyOnTheReport();
        GameObject card = f.Card;
        bool steady = Calls(card) == "Play:Hidden,Show" && Shown(card) == "Report" && !f.Boxes.enabled;
        f.Boxes.enabled = true;
        f.Frame();
        check(steady && Calls(card) == "Play:Hidden,Show" && !f.Boxes.enabled,
            "W4B-b: a held stock Graphic enabled again externally (BGBoxes' Image) must be disabled again after one Flush of a card shown steady on the Report, with no move cued.");
        f.Unbind();
    }

    // #1789 (W4B-c): the landing failsafe (ForceRestoreAll) unwinds every leaked hold but a live card's: a group the card
    // claims keeps its prefab-theme claim alone, hidden, and the card's own release still hands back the first observer's
    // alpha; a group only another holder held is restored at once.
    private static void ForceRestoreKeepsTheCardsStockClaim(Action<bool, string> check)
    {
        var f = new Fixture();
        f.ReportSlot.Bind(f.Endgame);
        CanvasGroup shared = f.TextBody;
        HudSuppressionRegistry.Suppress(shared, HudSuppressionHolders.RoundEndReport);
        CanvasGroup loose = new GameObject("W4B-c Loose").AddComponent<CanvasGroup>();
        loose.alpha = 0.7f;
        HudSuppressionRegistry.Suppress(loose, HudSuppressionHolders.RoundEndReport);
        bool stacked = HudSuppressionRegistry.HolderCount(shared) == 2 && shared.alpha == 0f && loose.alpha == 0f;

        HudSuppressionRegistry.ForceRestoreAll("W4B-c");
        check(stacked && shared.alpha == 0f && HudSuppressionRegistry.IsSuppressed(shared)
            && HudSuppressionRegistry.IsHeldBy(shared, HudSuppressionHolders.PrefabTheme)
            && !HudSuppressionRegistry.IsHeldBy(shared, HudSuppressionHolders.RoundEndReport)
            && HudSuppressionRegistry.HolderCount(shared) == 1
            && loose.alpha == 0.7f && loose.interactable && !HudSuppressionRegistry.IsSuppressed(loose),
            "W4B-c: ForceRestoreAll must keep a live card's claim (Text/Body at 0, held by the prefab theme alone, the round-end report holder dropped) and restore a group only another holder held (back to 0.7).");

        f.Unbind();
        check(shared.alpha == 0.8f && shared.interactable && !HudSuppressionRegistry.IsSuppressed(shared),
            "W4B-c: disposing the card after ForceRestoreAll must hand the kept group its first observer's alpha back (0.8), nothing left suppressed.");
    }

    // #1789 (W4B-d): a stock naming Text's children (ChildGroupsOf, as Hairline's does) claims each child node of Text at
    // bind and, on the consumer's fill-time Refresh, each one built since: a new node and a sibling reusing a name
    // (MoreCompany's cloned slots) each get their own hidden group, which the per-frame hold covers too. A Y4NGZ_ node, a
    // Graphics path (Stripe, its Image disabled instead) and a node a Groups path claims (Body) are never claimed
    // as children.
    private static void ChildGroupsClaimEveryChildOnTheFillRefresh(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var f = new Fixture(childGroupsOf: new[] { "Text" });
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        Transform header = f.Text.Find("HeaderText");
        Transform stripe = f.Text.Find("Stripe");
        // Text/Body and Penalty/Body (Groups) and HeaderText (Text's one other child that is neither a Graphics path nor
        // vanilla's AllDead).
        bool bound = GroupClaimed(header) && GroupClaimed(f.TextBody.transform) && !f.Stripe.enabled
            && (object)stripe.GetComponent<CanvasGroup>() == null && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore + 3;

        Transform slot = NewChild(f.Text, "PlayerSlot1(Clone)");
        Transform twin = NewChild(f.Text, "HeaderText");
        Transform own = NewChild(f.Text, "Y4NGZ_Probe");
        bool pending = (object)slot.GetComponent<CanvasGroup>() == null && (object)twin.GetComponent<CanvasGroup>() == null;
        f.ReportSlot.Refresh();
        check(bound && pending && GroupClaimed(slot) && GroupClaimed(twin) && GroupClaimed(header)
            && (object)own.GetComponent<CanvasGroup>() == null && (object)stripe.GetComponent<CanvasGroup>() == null
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore + 5,
            "W4B-d: the fill-time Refresh must claim each child built under Text since the bind (a new PlayerSlot1(Clone) and a second HeaderText, each its own group at 0), never a Y4NGZ_ child, and never group-claim Stripe, a Graphics path.");

        CanvasGroup twinGroup = twin.GetComponent<CanvasGroup>();
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Frame();
        twinGroup.alpha = 1f;
        f.Frame();
        check(Calls(f.Card) == "Play:Hidden,Show" && twinGroup.alpha == 0f && HudSuppressionRegistry.IsSuppressed(twinGroup),
            "W4B-d: a child claim (the second HeaderText) raised to 1 must be back at 0 after one Flush of the card shown steady on the Report.");

        f.Unbind();
        check((object)slot.GetComponent<CanvasGroup>() == null && (object)twin.GetComponent<CanvasGroup>() == null
            && (object)header.GetComponent<CanvasGroup>() == null && f.TextBody.alpha == 0.8f
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "W4B-d: disposing the card must hand every child claim back: each group it added under Text removed and nothing left suppressed.");
    }

    // #1789 (W4B-e): the per-frame hold runs only in the round-end window (the card shown, or a tenant's page drawn): with
    // the card hidden and its armed Report tenant's page faded, a raised group stays raised until something opens the
    // window again; the page drawn again shows the card and that frame hides the group again.
    private static void StockHoldWaitsOutsideTheRoundEndWindow(Action<bool, string> check)
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.ReportSlot.Attachment.Play(HudMotionCue.Show);
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.ReportPage.alpha = 0f;
        f.Frame();
        f.Frame();
        GameObject card = f.Card;
        bool closed = Calls(card) == "Play:Hidden,Show,Hide" && f.TextBody.alpha == 0f;

        f.TextBody.alpha = 1f;
        f.Frame();
        check(closed && Calls(card) == "Play:Hidden,Show,Hide" && f.TextBody.alpha == 1f
            && HudSuppressionRegistry.IsSuppressed(f.TextBody),
            "W4B-e: outside the round-end window (the card hidden, its armed Report tenant's page at 0) a frame must not re-assert the stock: a claimed group raised to 1 stays at 1, still claimed.");

        f.ReportPage.alpha = 1f;
        f.Frame();
        check(Calls(card) == "Play:Hidden,Show,Hide,Show" && Shown(card) == "Report" && f.TextBody.alpha == 0f
            && HudSuppressionRegistry.IsSuppressed(f.TextBody),
            "W4B-e: the Report page drawn again must show the card and hide the raised group again in that frame.");
        f.Unbind();
    }

    // #1882: MoreCompany's full lobby, in slot order.
    private static readonly string[] Crew = { "Ava", "Bo", "Cy", "Di", "Ed", "Fay", "Gus", "Hal" };

    // #1882 (A2): MoreCompany's report under Y4NGZUI's real binding: eight slots under Text, vanilla's four and four
    // PlayerSlot1(Clone) siblings, one with a group of its own. A report of four rows or fewer binds the card, which
    // claims every slot (Hairline's ChildGroupsOf Text) and rewrites no stock label; the next report fills all eight, and
    // the binding hands it to stock: every slot must come back unclaimed with the name, state icon and notes vanilla wrote.
    private static void StockReportHandsEveryMoreCompanySlotBackReadable(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var f = new Fixture(childGroupsOf: new[] { "Text" }, stockSlots: Crew.Length, slotNodes: true);
        var slots = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, f.Source);
        var nodes = new Transform[Crew.Length];
        for (int i = 0; i < nodes.Length; i++)
            nodes[i] = f.Names[i].transform.parent;
        CanvasGroup own = nodes[5].gameObject.AddComponent<CanvasGroup>();

        FillThroughTheBinding(f, slots, 0);
        GameObject card = f.Card;
        bool claimed = (object)card != null && slots.Report.IsThemed && Shown(card) == "Report" && own.alpha == 0f;
        for (int i = 0; i < nodes.Length; i++)
            claimed &= GroupClaimed(nodes[i]);
        check(claimed && f.Names[0].text == "Ava" && f.Notes[2].text == "Notes: \n* The laziest employee\n"
            && f.States[2].enabled && ReferenceEquals(f.States[2].sprite, f.Dead),
            "R34: a report of four rows or fewer must bind the card over MoreCompany's eight slots, claim each one (the four PlayerSlot1(Clone) siblings and the one with its own group included, each group at 0) and leave vanilla's labels as written (the dead icon not swapped for the theme's).");

        Sprite[] icons = { f.Alive, f.Dead, f.Missing, f.Alive, f.Dead, f.Alive, f.Missing, f.Alive };
        var notes = new string[Crew.Length];
        for (int i = 0; i < Crew.Length; i++)
        {
            notes[i] = i == 1 ? "Cause of Death: \n* Mauled\n" : "Notes: \n* Most profitable\n";
            f.Names[i].text = Crew[i];
            f.States[i].enabled = true;
            f.States[i].sprite = icons[i];
            f.Notes[i].text = notes[i];
        }
        f.Source.ReadReport(f.Hud);
        slots.OnReportFilled(f.Endgame, f.LevelUp, true);
        f.Frame();
        var held = new List<string>();
        for (int i = 0; i < nodes.Length; i++)
        {
            CanvasGroup group = nodes[i].GetComponent<CanvasGroup>();
            bool back = (i == 5 ? ReferenceEquals(group, own) && own.alpha == 1f && own.enabled && !HudSuppressionRegistry.IsSuppressed(own)
                    : (object)group == null)
                && f.Names[i].text == Crew[i] && f.Names[i].enabled && f.Notes[i].text == notes[i] && f.Notes[i].enabled
                && f.States[i].enabled && ReferenceEquals(f.States[i].sprite, icons[i]);
            if (!back)
                held.Add(i + ":" + nodes[i].name);
        }
        check(card == null && f.Card == null && !slots.Report.IsThemed && !slots.Xp.IsThemed && !slots.Fines.IsThemed
            && held.Count == 0 && !HudSuppressionRegistry.IsSuppressed(f.ReportPage)
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            $"R34: an eight-row report handed to stock must release the card and hand every slot back readable: each group the card added removed, the slot's own group back at 1 and enabled, nothing suppressed, and each name, state icon (enabled, its sprite) and notes text as vanilla wrote them (not back: {string.Join(", ", held)}).");
        slots.Unbind();
        f.Unbind();
    }

    // #1882 (A5): the hand-back across the real round boundary (HudRoundEndCard.EndRound, which the ship leaving, the fired
    // reset and a disconnect call) under Y4NGZUI's real binding over the real card. An overflowing report left to stock,
    // the boundary, then a four-row report: the card binds and shows it. A themed report, the boundary (the report and XP
    // presentations ended), then an overflowing report: the binding hands it to stock, the card gone and every claim back.
    private static void RoundBoundaryBetweenStockAndThemedReports(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var f = new Fixture(stockSlots: Crew.Length);
        var slots = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, f.Source);
        FillThroughTheBinding(f, slots, Crew.Length);
        LevelAndFinesThroughTheBinding(f, slots);
        f.Frame();
        bool onStock = f.Card == null && !slots.Report.IsThemed && !slots.Xp.IsThemed && !slots.Fines.IsThemed
            && f.TextBody.alpha == 0.8f && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore;
        HudRoundEndCard.EndRound();
        f.ReportPage.alpha = 0f;
        f.Frame();
        FillThroughTheBinding(f, slots, RoundEndPath.RowCount);
        GameObject card = f.Card;
        check(onStock && (object)card != null && slots.Report.IsThemed && slots.Xp.IsThemed && Shown(card) == "Report"
            && ActiveRows(card) == "0,1,2,3" && Text(card, RowChild(3, RoundEndPath.Name)) == "Di" && f.TextBody.alpha == 0f,
            "R35: an overflowing report left to stock (no card, nothing claimed), then the round boundary, then a four-row report must bind the card and show it with its four rows, the stock claimed again.");
        slots.Unbind();

        groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var g = new Fixture(stockSlots: Crew.Length);
        var next = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, g.Source);
        FillThroughTheBinding(g, next, RoundEndPath.RowCount);
        GameObject themed = g.Card;
        bool shown = (object)themed != null && Shown(themed) == "Report";
        LevelAndFinesThroughTheBinding(g, next);
        var report = next.Report.Attachment as HudRoundEndTenant;
        var xp = next.Xp.Attachment as HudRoundEndTenant;
        bool bound = report != null && xp != null && next.Fines.IsThemed && g.TextBody.alpha == 0f;
        HudRoundEndCard.EndRound();
        g.Frame();
        g.Frame();
        bool ended = bound && report.CueHidden && xp.CueHidden;
        FillThroughTheBinding(g, next, Crew.Length);
        LevelAndFinesThroughTheBinding(g, next);
        g.Frame();
        check(shown && ended && themed == null && g.Card == null && !next.Report.IsThemed && !next.Xp.IsThemed
            && !next.Fines.IsThemed && g.TextBody.alpha == 0.8f && !HudSuppressionRegistry.IsSuppressed(g.TextBody)
            && (object)g.PenaltyBody.GetComponent<CanvasGroup>() == null && g.Lines.enabled && g.LevelUpBox.enabled
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R35: a themed report (report, XP and fines bound), then the round boundary (its report and XP tenants cue-hidden), then an overflowing report must hand the report, XP and fines pages to stock: the card destroyed, Body back at 0.8, the added Penalty group removed, Lines and LevelUpBox enabled and nothing suppressed.");
        next.Unbind();
    }

    // #1882: FillEndGameStats as RoundEndThemePatches drives Y4NGZUI's binding: vanilla writes the report with the first
    // `players` of Crew over the stock slots (0 keeps FillReport's three rows; the rest blank), the source reads it, the
    // call site runs, and vanilla's Text page shows for one frame.
    private static void FillThroughTheBinding(Fixture f, RoundEndThemeSlots slots, int players)
    {
        f.FillReport();
        if (players > 0)
        {
            var names = new string[players];
            Array.Copy(Crew, names, players);
            f.FillNames(names);
        }
        f.Source.ReadReport(f.Hud);
        slots.OnReportFilled(f.Endgame, f.LevelUp, true);
        f.ReportPage.alpha = 1f;
        f.Frame();
    }

    // #1882: SetPlayerLevel, then ApplyPenalty (vanilla's fines read first), as RoundEndThemePatches drives the binding.
    private static void LevelAndFinesThroughTheBinding(Fixture f, RoundEndThemeSlots slots)
    {
        slots.OnLevelSet(f.LevelUp, true);
        f.FillFines();
        f.Source.ReadFines(f.Hud);
        slots.OnPenaltyApplied(f.Penalty, true);
    }

    // #1789 (W4B): a card shown steady on the Report panel: the Report tenant armed (Show cued, as Contracted's report
    // begin cues it), the Text page drawn, one frame for the Show move and one steady frame after it.
    private static Fixture ShownSteadyOnTheReport()
    {
        var f = new Fixture();
        f.FillReport();
        f.Source.ReadReport(f.Hud);
        f.ReportSlot.Bind(f.Endgame);
        f.ReportSlot.Attachment.Play(HudMotionCue.Show);
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Frame();
        return f;
    }

    // #1789 (W4B-d): a node built under parent after the bind, as a player-count mod clones a slot.
    private static Transform NewChild(Transform parent, string name)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    // #1789 (W4B-d): node's own CanvasGroup at 0 under the prefab theme's claim.
    private static bool GroupClaimed(Transform node)
    {
        CanvasGroup group = node.GetComponent<CanvasGroup>();
        return (object)group != null && group.alpha == 0f && HudSuppressionRegistry.IsHeldBy(group, HudSuppressionHolders.PrefabTheme);
    }

    // #1523 G3l: the recorded lines from index `from` on at `level` that start with `prefix`.
    private static List<string> Logged(Y4NGZCore.CoreLogRecorder log, int from, string level, string prefix)
    {
        var lines = new List<string>();
        for (int i = from; i < log.Lines.Count; i++)
        {
            Y4NGZCore.CoreLogLine line = log.Lines[i];
            if (line.Level == level && line.Text != null && line.Text.StartsWith(prefix, StringComparison.Ordinal))
                lines.Add(line.Text);
        }
        return lines;
    }

    private static string Joined(Y4NGZCore.CoreLogRecorder log, int from)
    {
        var lines = new List<string>();
        for (int i = from; i < log.Lines.Count; i++)
            lines.Add(log.Lines[i].ToString());
        return "[" + string.Join(" | ", lines) + "]";
    }

    private static string RowChild(int index, string child) => RoundEndPath.Row(index) + "/" + child;

    private static T Get<T>(GameObject card, string path) => card.transform.Find(path).GetComponent<T>();

    private static string Text(GameObject card, string path) => Get<TextMeshProUGUI>(card, path).text;

    private static string CellLabel(GameObject card, int index) => Text(card, RoundEndPath.MeterCell(index) + "/" + RoundEndPath.Label);

    private static string CellValue(GameObject card, int index) => Text(card, RoundEndPath.MeterCell(index) + "/" + RoundEndPath.Value);

    private static string CellQualifier(GameObject card, int index) => Text(card, RoundEndPath.MeterCell(index) + "/" + RoundEndPath.Qualifier);

    private static bool QualifierShown(GameObject card, int index) =>
        card.transform.Find(RoundEndPath.MeterCell(index) + "/" + RoundEndPath.Qualifier).gameObject.activeSelf;

    private static bool IsActive(GameObject card, string path) => card.transform.Find(path).gameObject.activeSelf;

    private static string CellLabels(GameObject card)
    {
        var labels = new List<string>();
        for (int n = 0; n < RoundEndPath.MeterCellCount; n++)
        {
            if (card.transform.Find(RoundEndPath.MeterCell(n)).gameObject.activeSelf)
                labels.Add(CellLabel(card, n));
        }
        return string.Join(",", labels);
    }

    private static string CellValues(GameObject card)
    {
        var values = new List<string>();
        for (int n = 0; n < RoundEndPath.MeterCellCount; n++)
        {
            if (card.transform.Find(RoundEndPath.MeterCell(n)).gameObject.activeSelf)
                values.Add(CellValue(card, n));
        }
        return string.Join(",", values);
    }

    private static string ActiveRows(GameObject card) => Active(card, RoundEndPath.RowCount, RoundEndPath.Row);

    private static string ActiveCells(GameObject card) => Active(card, RoundEndPath.MeterCellCount, RoundEndPath.MeterCell);

    private static string Active(GameObject card, int count, Func<int, string> path)
    {
        var active = new List<string>();
        for (int n = 0; n < count; n++)
        {
            if (card.transform.Find(path(n)).gameObject.activeSelf)
                active.Add(n.ToString());
        }
        return string.Join(",", active);
    }

    // The one panel at alpha 1 with the other three at 0, else "mixed".
    private static string Shown(GameObject card)
    {
        string[] names = { "Report", "XpRank", "Fines", "Fired" };
        string[] paths = { RoundEndPath.Report, RoundEndPath.XpRank, RoundEndPath.Fines, RoundEndPath.Fired };
        string shown = null;
        for (int i = 0; i < paths.Length; i++)
        {
            float alpha = Get<CanvasGroup>(card, paths[i]).alpha;
            if (alpha == 1f && shown == null)
                shown = names[i];
            else if (alpha != 0f)
                return "mixed";
        }
        return shown ?? "none";
    }

    private static string Calls(GameObject card) => string.Join(",", card.GetComponent<Animator>().Calls);

    private static int LiveInstances()
    {
        int live = 0;
        foreach (GameObject instance in UnityEngine.Object.Instantiated)
        {
            if (instance != null)
                live++;
        }
        return live;
    }

    private static string Order(Transform parent)
    {
        var names = new List<string>();
        for (int i = 0; i < parent.childCount; i++)
            names.Add(parent.GetChild(i).gameObject.name);
        return string.Join(",", names);
    }

    private static bool IsProbe(Transform probe)
    {
        CanvasGroup group = probe.GetComponent<CanvasGroup>();
        Image image = probe.GetComponent<Image>();
        return (object)group != null && group.alpha == 0f && !group.interactable && !group.blocksRaycasts
            && (object)image != null && image.enabled && image.color.a > 0.03f && !image.raycastTarget;
    }

    // Vanilla's Canvas (Backdrop, EndgameStats, GameOverScreen, Menus) with every round-end page hidden, the four
    // Hairline-style renderers registered as the active package, and one vanilla source on every slot.
    internal sealed class Fixture
    {
        // The prefab's authored tints the outcome stamp reads at bind: its own (the accent) and NO SURVIVORS' (the warning).
        internal static readonly Color AccentTint = new Color(0.97f, 0.44f, 0f);
        internal static readonly Color WarningTint = new Color(0.88f, 0.02f, 0.03f);
        // #1523 G3i: the rank text's authored colour, which an unknown tier restores.
        internal static readonly Color RankTint = new Color(0f, 0.7f, 1f);
        // #1523 G3i: where a prefab built before G3h keeps the nodes that are not its detail lines.
        internal const string LegacyGain = "XpRank/LegacyGain";
        internal const string LegacyNext = "XpRank/LegacyNext";

        internal readonly HUDManager Hud = new HUDManager();
        internal readonly StartOfRound Round = new StartOfRound();
        internal readonly HudRoundEndVanillaSource Source = new HudRoundEndVanillaSource();
        internal readonly Sprite Alive = new Sprite();
        internal readonly Sprite Dead = new Sprite();
        internal readonly Sprite Missing = new Sprite();
        internal readonly Sprite ThemeDead = new Sprite();
        internal readonly Sprite AllDeadSprite = new Sprite();
        internal readonly HudSurfaceSlot ReportSlot = new HudSurfaceSlot(HudSurface.RoundReport);
        internal readonly HudSurfaceSlot XpSlot = new HudSurfaceSlot(HudSurface.XpRank);
        internal readonly HudSurfaceSlot FinesSlot = new HudSurfaceSlot(HudSurface.Fines);
        internal readonly HudSurfaceSlot FiredSlot = new HudSurfaceSlot(HudSurface.Quota);
        internal readonly TextMeshProUGUI[] Names;
        internal readonly Image[] States;
        internal readonly TextMeshProUGUI[] Notes;

        // #1882: stockSlots sizes vanilla's name, state and notes arrays; MoreCompany grows them past four. slotNodes puts
        // each slot's name, state and notes under its own node beneath Text, as vanilla's PlayerSlot1..4 and past four
        // MoreCompany's PlayerSlot1(Clone) siblings, instead of under Text/Body. The all-dead picture is built as
        // vanilla builds it, Text/AllDead under its own CanvasGroup (the report clips' alpha, 0 until they run), and
        // left out of the stock as Hairline's stock does; Text/Stripe, a leaf Image off until vanilla raises it, is
        // held as a Graphics path.
        internal Fixture(bool hiddenState = true, bool revealParameters = false, bool columnForm = true, bool xpParameters = false,
            bool xpDetail = true, Func<int, Color?> rankTierColor = null, IReadOnlyList<string> childGroupsOf = null,
            int stockSlots = RoundEndPath.RowCount, bool slotNodes = false)
        {
            Names = new TextMeshProUGUI[stockSlots];
            States = new Image[stockSlots];
            Notes = new TextMeshProUGUI[stockSlots];
            HudThemeContractRows.Reset();
            UnityEngine.Object.EndFrame();
            UnityEngine.Object.Instantiated.Clear();

            Canvas = new GameObject("Canvas").transform;
            Node(Canvas, "Backdrop");
            Endgame = Node(Canvas, "EndgameStats");
            GameOver = Node(Canvas, "GameOverScreen");
            Node(Canvas, "Menus");
            Hud.endgameStatsAnimator = Endgame.gameObject.AddComponent<Animator>();
            Hud.playersFiredAnimator = GameOver.gameObject.AddComponent<Animator>();

            // The pages and the leaf Images on animated nodes, each group as vanilla's clip writes it.
            Text = Node(Endgame, "Text");
            ReportPage = Group(Text, 0f);
            Transform boxes = Node(Endgame, "BGBoxes");
            BoxesPage = Group(boxes, 0f);
            Boxes = boxes.gameObject.AddComponent<Image>();
            Transform lines = Node(Endgame, "Lines");
            LinesPage = Group(lines, 0f);
            Lines = lines.gameObject.AddComponent<Image>();
            LevelUp = Node(Endgame, "LevelUp");
            XpPage = Group(LevelUp, 0f);
            Penalty = Node(Endgame, "Penalty");
            FinesPage = Group(Penalty, 0f);
            FiredPage = Group(GameOver, 0f);

            var stats = new EndOfGameStatUIElements
            {
                playerNamesText = Names,
                playerStates = States,
                playerNotesText = Notes,
                aliveIcon = Alive,
                deceasedIcon = Dead,
                missingIcon = Missing,
                quotaNumerator = Tmp(Text, "Body/Collected"),
                quotaDenominator = Tmp(Text, "Body/InLevel"),
                gradeLetter = Tmp(Text, "Body/Grade"),
                allPlayersDeadOverlay = Node(Text, "AllDead").gameObject.AddComponent<Image>(),
                penaltyAddition = Tmp(Penalty, "Body/Casualties"),
                penaltyTotal = Tmp(Penalty, "Body/Due")
            };
            for (int i = 0; i < stockSlots; i++)
            {
                if (slotNodes)
                {
                    Transform slot = SlotNode(Text, i);
                    Names[i] = Tmp(slot, "Name");
                    States[i] = Node(slot, "State").gameObject.AddComponent<Image>();
                    Notes[i] = Tmp(slot, "Notes");
                    continue;
                }
                Names[i] = Tmp(Text, "Body/Name" + i);
                States[i] = Node(Text, "Body/State" + i).gameObject.AddComponent<Image>();
                Notes[i] = Tmp(Text, "Body/Notes" + i);
            }
            Title = Tmp(Text, "HeaderText");
            Grade = stats.gradeLetter;
            Overlay = stats.allPlayersDeadOverlay;
            Overlay.enabled = false;
            // Vanilla's authored picture: a sprite drawn Simple with its aspect kept, Unity's Radial360 fill from 0 at 1.
            Overlay.sprite = AllDeadSprite;
            Overlay.preserveAspect = true;
            AllDeadGroup = Group(Overlay.transform, 0f);
            Stripe = Node(Text, "Stripe").gameObject.AddComponent<Image>();
            Stripe.enabled = false;
            TextBody = Group(Text.Find("Body"), 0.8f);
            PenaltyBody = Penalty.Find("Body").gameObject;
            PenaltyHeader = Tmp(Penalty, "Header");
            LevelUpBox = Node(LevelUp, "LevelUpBox").gameObject.AddComponent<Image>();
            Hud.playerLevelText = Tmp(LevelUp, "LevelUpBox/Rank");
            Hud.playerLevelXPCounter = Tmp(LevelUp, "LevelUpBox/Counter");
            Hud.playerLevelMeter = Node(LevelUp, "Meter").gameObject.AddComponent<Image>();
            Hud.statsUIElements = stats;
            FiredHeadline = Tmp(GameOver, "MaskImage/HeaderText");
            FiredReason = Tmp(GameOver, "MaskImage/HeaderText (1)");
            Hud.EndOfRunStatsText = Tmp(GameOver, "Stats/StatsText");
            HUDManager.Instance = Hud;
            StartOfRound.Instance = Round;

            GameObject prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.RoundEnd);
            prefab.transform.Find(RoundEndPath.Outcome).GetComponent<TextMeshProUGUI>().color = AccentTint;
            prefab.transform.Find(RoundEndPath.Survivors).GetComponent<TextMeshProUGUI>().color = WarningTint;
            // #1523 G3h: the h9 bundle's rows had no Total; renamed away, the view binds none.
            if (!columnForm)
            {
                for (int n = 0; n < RoundEndPath.RowCount; n++)
                    prefab.transform.Find(RowChild(n, RoundEndPath.Total)).name = "Legacy";
            }
            prefab.transform.Find(RoundEndPath.Rank).GetComponent<TextMeshProUGUI>().color = RankTint;
            // #1523 G3i: a bundle from before G3h had no XpRank/Gain or XpRank/Next; renamed away, the view binds neither.
            if (!xpDetail)
            {
                prefab.transform.Find(RoundEndPath.XpGain).name = "LegacyGain";
                prefab.transform.Find(RoundEndPath.XpNext).name = "LegacyNext";
            }
            if (hiddenState)
                prefab.GetComponent<Animator>().States.Add("Hidden");
            if (revealParameters)
            {
                Animator animator = prefab.GetComponent<Animator>();
                var parameters = new List<AnimatorControllerParameter>(animator.parameters)
                {
                    new AnimatorControllerParameter { name = RoundEndParam.Revealing, type = AnimatorControllerParameterType.Bool }
                };
                for (int slot = 0; slot < RoundEndPath.MeterCellCount; slot++)
                {
                    parameters.Add(new AnimatorControllerParameter { name = RoundEndParam.Reveal[slot], type = AnimatorControllerParameterType.Trigger });
                    parameters.Add(new AnimatorControllerParameter { name = RoundEndParam.Confirm[slot], type = AnimatorControllerParameterType.Trigger });
                }
                animator.parameters = parameters.ToArray();
            }
            if (xpParameters)
            {
                Animator animator = prefab.GetComponent<Animator>();
                animator.parameters = new List<AnimatorControllerParameter>(animator.parameters)
                {
                    new AnimatorControllerParameter { name = RoundEndParam.XpShow, type = AnimatorControllerParameterType.Trigger },
                    new AnimatorControllerParameter { name = RoundEndParam.Promote, type = AnimatorControllerParameterType.Trigger }
                }.ToArray();
            }
            ReportSource = new StubPrefabSource(prefab);
            XpSource = new StubPrefabSource(prefab);
            FinesSource = new StubPrefabSource(prefab);
            FiredSource = new StubPrefabSource(prefab);

            var stock = new HudRoundEndStock(new[] { "Text/Body", "Penalty/Body" },
                new[] { "BGBoxes", "Lines", "Text/Stripe" },
                new[] { "LevelUp/LevelUpBox" });
            // #1789 (W4B-d): only a row naming child-group parents takes the four-list stock; every other row keeps this one.
            if (childGroupsOf != null)
                stock = new HudRoundEndStock(stock.Groups, stock.Graphics, stock.KeepDrawn, childGroupsOf);
            Func<Transform, Transform> endgame = _ => Endgame;
            Func<Transform, HudRoundEndStock> stockOf = root => ReferenceEquals(root, Endgame) ? stock : HudRoundEndStock.None;
            Func<string, Sprite> themeSprites = name => name == HudRoundEndState.StateDead ? ThemeDead : null;
            Package = new StubThemePackage(HudTheme.Hairline)
                .WithRenderer(HudSurface.RoundReport, new HudRoundEndPrefabRenderer(ReportSource, HudRoundEndPanel.Report,
                    endgame, root => root.Find("Text"), stockOf, true, themeSprites))
                .WithRenderer(HudSurface.XpRank, new HudRoundEndPrefabRenderer(XpSource, HudRoundEndPanel.XpRank,
                    endgame, null, stockOf, true) { RankTierColor = rankTierColor })
                .WithRenderer(HudSurface.Fines, new HudRoundEndPrefabRenderer(FinesSource, HudRoundEndPanel.Fines,
                    endgame, null, stockOf, true))
                .WithRenderer(HudSurface.Quota, new HudRoundEndPrefabRenderer(FiredSource, HudRoundEndPanel.Fired,
                    root => root, null, stockOf, false));
            HudThemePackages.Register(Package);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);

            ReportSlot.SetSource(Source);
            XpSlot.SetSource(Source);
            FinesSlot.SetSource(Source);
            FiredSlot.SetSource(Source);
        }

        internal Transform Canvas { get; }
        internal Transform Endgame { get; }
        internal Transform Text { get; }
        internal Transform LevelUp { get; }
        internal Transform Penalty { get; }
        internal Transform GameOver { get; }
        internal CanvasGroup ReportPage { get; }
        internal CanvasGroup XpPage { get; }
        internal CanvasGroup FinesPage { get; }
        internal CanvasGroup FiredPage { get; }
        internal CanvasGroup BoxesPage { get; }
        internal CanvasGroup LinesPage { get; }
        internal CanvasGroup TextBody { get; }
        internal GameObject PenaltyBody { get; }
        internal Image Boxes { get; }
        internal Image Lines { get; }
        internal Image Overlay { get; }
        // The all-dead picture's CanvasGroup.
        internal CanvasGroup AllDeadGroup { get; }
        internal Image Stripe { get; }
        internal Image LevelUpBox { get; }
        internal TextMeshProUGUI Title { get; }
        internal TextMeshProUGUI Grade { get; }
        internal TextMeshProUGUI PenaltyHeader { get; }
        internal TextMeshProUGUI FiredHeadline { get; }
        internal TextMeshProUGUI FiredReason { get; }
        internal StubPrefabSource ReportSource { get; }
        internal StubPrefabSource XpSource { get; }
        internal StubPrefabSource FinesSource { get; }
        internal StubPrefabSource FiredSource { get; }
        // The active Hairline package the four renderers belong to.
        internal StubThemePackage Package { get; }

        // The report card beside EndgameStats, and the fired card under GameOverScreen; null while none lives.
        internal GameObject Card => Child(Canvas, HudPrefabContract.RoundEnd);
        internal GameObject FiredCard => Child(GameOver, HudPrefabContract.RoundEnd);

        // What vanilla's FillEndGameStats writes: Ava alive, slot 1 empty, Bo dead, Cy left behind.
        internal void FillReport(string grade = "B", bool allDead = false)
        {
            Title.text = "PERFORMANCE REPORT";
            string[] names = { "Ava", string.Empty, "Bo", "Cy" };
            Sprite[] icons = { Alive, null, Dead, Missing };
            string[] notes = { "Notes: \n* Most profitable\n", string.Empty, "Notes: \n* The laziest employee\n", "Notes: \n" };
            for (int i = 0; i < RoundEndPath.RowCount; i++)
            {
                Names[i].text = names[i];
                States[i].enabled = (object)icons[i] != null;
                if ((object)icons[i] != null)
                    States[i].sprite = icons[i];
                Notes[i].text = notes[i];
            }
            Hud.statsUIElements.quotaNumerator.text = "340";
            Hud.statsUIElements.quotaDenominator.text = "900";
            Grade.text = grade;
            Round.allPlayersDead = allDead;
            Overlay.enabled = allDead;
            Hud.playerLevelText.text = "Intern";
            Hud.playerLevelXPCounter.text = "120 EXP";
            Hud.playerLevelMeter.fillAmount = 0.25f;
        }

        // #1882: vanilla's names over every stock slot from slot 0, the slots past names left blank.
        internal void FillNames(params string[] names)
        {
            for (int i = 0; i < Names.Length; i++)
                Names[i].text = i < names.Length ? names[i] : string.Empty;
        }

        internal void PublishReportOverride(string collected = "$340", string grade = "A")
        {
            // #1684 S5: Contracted's four plain cells (its themed row: SCRAP, CONTRACT, DEATHS, QUOTA); the grade
            // goes in Cell5 and Cell4 stays off.
            HudRoundEndFooterCell[] footer =
            {
                new HudRoundEndFooterCell("SCRAP", collected, null, false),
                new HudRoundEndFooterCell("CONTRACT", "SUCCESS", null, false),
                new HudRoundEndFooterCell("DEATHS", "1", null, false),
                new HudRoundEndFooterCell("QUOTA", "$1100", null, false)
            };
            Source.SetReportOverride("CONTRACT REPORT", null, footer, grade, "SUCCESSFUL", true);
        }

        // What vanilla's ApplyPenalty writes.
        internal void FillFines()
        {
            PenaltyHeader.text = "FINES";
            Hud.statsUIElements.penaltyAddition.text = "1 casualties: -20%\n(0 bodies recovered)";
            Hud.statsUIElements.penaltyTotal.text = "DUE: $64";
        }

        internal void FillFired()
        {
            FiredHeadline.text = "YOU ARE FIRED.";
            FiredReason.text = "You did not meet the quota.";
            Hud.EndOfRunStatsText.text = "Days on the job: 7";
        }

        // One frame: every card's relay runs its LateUpdate, as Unity would.
        internal void Frame()
        {
            foreach (HudRoundEndCardRelay relay in Relays())
                relay.LateUpdate();
        }

        // The canvas came back: every card's relay gets its OnEnable, as Unity would.
        internal void Reenable()
        {
            foreach (HudRoundEndCardRelay relay in Relays())
                relay.OnEnable();
        }

        internal void Unbind()
        {
            ReportSlot.Unbind();
            XpSlot.Unbind();
            FinesSlot.Unbind();
            FiredSlot.Unbind();
        }

        private List<HudRoundEndCardRelay> Relays()
        {
            var relays = new List<HudRoundEndCardRelay>();
            foreach (Transform parent in new[] { Canvas, GameOver })
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    HudRoundEndCardRelay relay = parent.GetChild(i).GetComponent<HudRoundEndCardRelay>();
                    if ((object)relay != null)
                        relays.Add(relay);
                }
            }
            return relays;
        }

        private static GameObject Child(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                GameObject child = parent.GetChild(i).gameObject;
                if (child.name == name)
                    return child;
            }
            return null;
        }

        private static Transform Node(Transform root, string path)
        {
            Transform node = root;
            foreach (string name in path.Split('/'))
            {
                Transform next = node.Find(name);
                if ((object)next == null)
                {
                    next = new GameObject(name).transform;
                    next.SetParent(node, false);
                }
                node = next;
            }
            return node;
        }

        // #1882: stock slot `index`'s node under text: vanilla's PlayerSlot1..4, then one more PlayerSlot1(Clone) sibling
        // per slot past four, as MoreCompany clones the first slot.
        private static Transform SlotNode(Transform text, int index)
        {
            if (index < RoundEndPath.RowCount)
                return Node(text, "PlayerSlot" + (index + 1));
            Transform clone = new GameObject("PlayerSlot1(Clone)").transform;
            clone.SetParent(text, false);
            return clone;
        }

        private static TextMeshProUGUI Tmp(Transform root, string path) => Node(root, path).gameObject.AddComponent<TextMeshProUGUI>();

        private static CanvasGroup Group(Transform node, float alpha)
        {
            CanvasGroup group = node.gameObject.AddComponent<CanvasGroup>();
            group.alpha = alpha;
            return group;
        }
    }
}
