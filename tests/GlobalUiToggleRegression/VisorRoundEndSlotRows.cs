using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;
using Image = UnityEngine.UI.Image;
using P = Y4NGZUI.Themes.Immersive.VisorRoundEndPageModel;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// Y4NGZUI's round-end slots under Immersive, off-engine: the real <see cref="RoundEndThemeSlots"/> over Core's
    /// ownership resolver, package registry, row capacity and vanilla round-end source, the source reading a stub HUD whose
    /// report arrays MoreCompany grew to eight. An Immersive stand-in package (and a Hairline one to switch to) hands one
    /// renderer per page surface and the quota; its report renderer declares <see cref="IHudRoundEndRowCapacity"/> or not.
    /// Each attachment journals its cues and disposal and drives one shared <see cref="VisorRoundEndPageModel"/> through
    /// the real <see cref="VisorRoundEndPageFeed"/>, wired as the frame attachment wires it; the journal stands in for the
    /// frame page where it touches the model: the restart at a report's fill and the notes mirror each frame. The rows step
    /// the page with the stock pages' visibility they set; the frame drawer itself, its layers and the real stock pages are
    /// not exercised here.
    /// </summary>
    internal static class VisorRoundEndSlotRows
    {
        private const string ContractedId = "com.y4ngz.company";

        // The frame font's advance per px of cap, as the page rows measure it.
        private const float Advance = 0.8596f;

        private const HudRoundEndPanel ReportPanel = HudRoundEndPanel.Report, FinesPanel = HudRoundEndPanel.Fines,
            XpPanel = HudRoundEndPanel.XpRank;

        // FillEndGameStats, SetPlayerLevel, ApplyPenalty, DisplayDaysLeft(2), DisplayNewDeadline: every cue and refresh the
        // call sites send for one report-to-new-quota sequence.
        private const string FullSequenceJournal =
            "RoundReport:Refresh RoundReport:Show XpRank:Show RoundReport:Advance XpRank:Advance "
            + "Fines:Show Fines:Advance Quota:Refresh Quota:Show Quota:Refresh Quota:Advance";

        private static readonly HudSurface[] DrawnSurfaces =
        {
            HudSurface.RoundReport, HudSurface.XpRank, HudSurface.Fines, HudSurface.Quota,
        };

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                DeclaredCapacityKeepsLargeReportsThemed(assert);
                CapacityDropHandsTheReportBackBeforeAnyAttach(assert);
                ThemeSwitchReleasesThePageInTheCall(assert);
                MidReportAttachArmsByItsStockPage(assert);
                ThirdPartyOwnerTakesReportAndXp(assert);
                ContractedLayerReachesThePage(assert);
                EndedPageStartsTheNextFillClean(assert);
                LateStockNotesReachThePage(assert);
                FillOrderLeavesOnlyTheNewReport(assert);
                TwoAmountCellTakesTheCollectedRow(assert);
            }
            finally
            {
                Reset();
                TestThemePackages.InstallCustomThemes();
            }
        }

        // H3-R25: five and eight filled rows under a report renderer declaring 50 rows keep the report, XP and fines bound
        // and cued through the whole round end, every row on the page; under a report renderer without the declaration the
        // same reports go back to stock whole while the quota banners stay themed.
        private static void DeclaredCapacityKeepsLargeReportsThemed(Action<bool, string> assert)
        {
            foreach (int players in new[] { 5, Round.StockSlots })
            {
                var round = new Round(HudTheme.Immersive, declares: true);
                round.PlayFullSequence(players);
                round.ShowReport();
                RoundEndThemeSlots slots = round.Slots;
                int rows = round.Page.ShownRows + round.Page.HiddenRows;
                assert(HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Max && !round.Source.HandsReportToStock
                    && round.Journal.Cues == FullSequenceJournal && round.Journal.Attaches == 4
                    && ReferenceEquals(slots.Report.Root, round.Endgame) && ReferenceEquals(slots.Xp.Root, round.LevelUp)
                    && ReferenceEquals(slots.Fines.Root, round.Penalty) && round.Source.Current.RowCount == players
                    && rows == players && round.Page.Shows(ReportPanel),
                    $"H3-R25: {players} filled rows under a report renderer declaring {HudRoundEndRowCapacity.Max} rows must bind "
                    + $"and cue exactly '{FullSequenceJournal}' with all {players} rows on the page (got '{round.Journal.Cues}', "
                    + $"{round.Journal.Attaches} attaches, {rows} page rows).");

                var plain = new Round(HudTheme.Immersive, declares: false);
                plain.PlayFullSequence(players);
                assert(HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default && plain.Source.HandsReportToStock
                    && LeftToStock(plain.Slots) && NoPageAttach(plain.Journal) && NoPageCue(plain.Journal.Cues)
                    && plain.Slots.Quota.IsThemed && !plain.Page.Running,
                    $"H3-R25: {players} filled rows under a report renderer without the declaration must leave the report, XP "
                    + $"and fines to stock, unbound and uncued, while the quota banners bind (cues '{plain.Journal.Cues}').");
            }
        }

        // H3-R26: an eight-row report themed under a declaring renderer goes back to stock the moment the report renderer
        // stops declaring, before anything attaches to the new one, and the page lets go in the same call. A renderer swap
        // moves no owner, so the theme sync hands it back; a switch to Hairline moves owners, so the ownership change, which
        // runs before the sync, hands it back. The declaring renderer coming back leaves that report on stock, and the next
        // fill binds again.
        private static void CapacityDropHandsTheReportBackBeforeAnyAttach(Action<bool, string> assert)
        {
            var swap = new Round(HudTheme.Immersive, declares: true);
            swap.MidReport(Round.StockSlots);
            List<PageAttachment> themed = swap.Journal.Snapshot();
            bool showed = themed.Count == 3 && swap.Page.Shows(ReportPanel);
            HudSurfaceRenderer declaring = HudThemePackages.RendererFor(HudSurface.RoundReport);
            var narrow = new PageRenderer(swap.Journal, HudSurface.RoundReport);
            int ownerChanges = 0;
            HudSurfaceOwnership.OwnershipChanged += () => ownerChanges++;
            swap.Immersive.Set(HudSurface.RoundReport, narrow);
            HudThemePackages.RefreshRenderers();
            assert(showed && ownerChanges == 0 && swap.Source.HandsReportToStock && LeftToStock(swap.Slots)
                && DisposedOnce(themed) && swap.Journal.Attaches == 3 && !swap.Page.Present && !swap.Page.Running,
                "H3-R26: a report renderer swapped for one without the declaration must hand the eight-row report, XP and "
                + $"fines to stock through the theme sync, attach nothing to it and clear the page (owner changes "
                + $"{ownerChanges}, order {swap.Journal.Lifecycle}).");

            swap.Immersive.Set(HudSurface.RoundReport, declaring);
            HudThemePackages.RefreshRenderers();
            bool latched = LeftToStock(swap.Slots) && swap.Journal.Attaches == 3;
            swap.FillReport(Round.StockSlots);
            var again = swap.Slots.Report.Attachment as PageAttachment;
            assert(latched && again != null && ReferenceEquals(again.Renderer, declaring) && swap.Slots.Xp.IsThemed
                && swap.Journal.AttachesBy(narrow) == 0,
                "H3-R26: the declaring renderer coming back must leave that report on stock, and the next eight-row fill "
                + $"must bind the report and XP to it again (order {swap.Journal.Lifecycle}).");

            var switched = new Round(HudTheme.Immersive, declares: true);
            switched.MidReport(Round.StockSlots);
            themed = switched.Journal.Snapshot();
            int version = HudThemePackages.Version;
            int calls = 0;
            bool handedBack = false;
            HudSurfaceOwnership.OwnershipChanged += () =>
            {
                if (calls++ == 0)
                    handedBack = HudThemePackages.Version == version && LeftToStock(switched.Slots) && switched.Journal.Attaches == 3;
            };
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(calls > 0 && handedBack && switched.Source.HandsReportToStock && LeftToStock(switched.Slots)
                && DisposedOnce(themed) && switched.Journal.Attaches == 3 && !switched.Page.Present,
                "H3-R26: a switch to Hairline (no declaration) must hand the eight-row report, XP and fines to stock in the "
                + $"ownership change, before the theme sync runs, and attach nothing to Hairline (order {switched.Journal.Lifecycle}).");
        }

        // H3-R27: a switch away from Immersive while the page shows disposes the report, XP and fines attachments in the
        // switch's own call, so the stock pages are back and the page shows nothing before another frame runs.
        private static void ThemeSwitchReleasesThePageInTheCall(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Immersive, declares: true);
            round.MidReport(HudRoundEndRowCapacity.Default);
            List<PageAttachment> bound = round.Journal.Snapshot();
            bool showed = bound.Count == 3 && round.Page.Shows(ReportPanel) && round.Page.Reads(XpPanel)
                && round.Page.Reads(FinesPanel);
            int steps = round.Page.Steps;
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(showed && DisposedOnce(bound) && round.Journal.Live == 0 && round.Journal.Attaches == 3
                && !round.Slots.Report.IsThemed && !round.Slots.Xp.IsThemed && !round.Slots.Fines.IsThemed
                && !round.Page.Present && !round.Page.Running && round.Page.BlockAlpha(ReportPanel) == 0f
                && round.Page.Steps == steps,
                "H3-R27: a switch to Vanilla with the page showing must dispose the report, XP and fines attachments once "
                + $"and leave nothing of the page in the same call (order {round.Journal.Lifecycle}).");
        }

        // H3-R28: an attachment made in mid-report arms by its stock page. Made while the stock report already shows, it
        // draws the report the source holds at once, whole on its first frame: a switch to Immersive after a four-row fill
        // under Vanilla, and the frame stopping and coming back. Made while the report is live but its stock page has not
        // shown yet, the XP block arms, stays hidden while that page is hidden and while the report shows, and prints from
        // the start when it shows after the report. Made with no report live (a switch after the round's end), nothing arms
        // until a Show cue.
        private static void MidReportAttachArmsByItsStockPage(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Vanilla, declares: true);
            round.FillReport(4);
            round.Slots.OnLevelSet(round.LevelUp, true);
            HudSurfaceOwnership.Resolve();
            round.StockShows[(int)ReportPanel] = true;
            bool bare = round.Journal.Attaches == 0 && round.Journal.ReportLive;
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            var report = round.Slots.Report.Attachment as PageAttachment;
            VisorRoundEndPageModel page = round.Page;
            bool xpArmed = round.Slots.Xp.IsThemed && page.Reads(XpPanel) && !page.Shows(XpPanel);
            round.Step(5f);
            assert(bare && report != null && report.Feed != null && ReferenceEquals(report.Root, round.Endgame)
                && ReferenceEquals(report.Feed.Source, round.Source) && WholeReport(page)
                && page.ShownRows == 4 && page.FullText(P.CrewName(3)) == "EMPLOYEE 3"
                && page.FullText(P.CrewNote(0, 0)) == "MOST PROFITABLE",
                "H3-R28: a switch to Immersive after a four-row fill must attach the report with the source's rows and draw "
                + $"them whole on its first frame (report '{report?.Events}', order {round.Journal.Lifecycle}).");

            round.Step(5.5f);
            bool xpHidden = !page.Shows(XpPanel);
            round.StockShows[(int)XpPanel] = true;
            round.Step(6f);
            xpHidden &= !page.Shows(XpPanel);
            round.StockShows[(int)ReportPanel] = false;
            round.Step(6.1f);
            float xpAt = 6.1f + VisorRoundEndTable.LeaveSeconds + 0.01f;
            round.Step(xpAt);
            bool xpPrints = page.Shows(XpPanel) && !page.Shows(ReportPanel) && page.FullText(P.XpRank) == "EMPLOYEE"
                && page.Text(P.XpRank).Length < page.FullText(P.XpRank).Length;
            round.Step(xpAt + VisorRoundEndTable.XpSeconds + 0.05f);
            bool xpWhole = WholeBlock(page, XpPanel);
            round.StockShows[(int)ReportPanel] = true;
            assert(xpArmed && xpHidden && xpPrints && xpWhole,
                $"H3-R28: an XP block attached while the report is live and its stock page hidden must arm (armed {xpArmed}), "
                + $"stay hidden while that page is hidden and while the report shows (hidden {xpHidden}), and print from the "
                + $"start when it shows after the report (printing {xpPrints}, whole after its section {xpWhole}).");

            round.Immersive.Draws = false;
            HudThemePackages.RefreshRenderers();
            bool stopped = report != null && report.Disposals == 1 && !round.Slots.Report.IsThemed && !page.Present;
            round.Immersive.Draws = true;
            HudThemePackages.RefreshRenderers();
            var back = round.Slots.Report.Attachment as PageAttachment;
            round.Step(7f);
            assert(stopped && back != null && !ReferenceEquals(back, report) && ReferenceEquals(back.Root, round.Endgame)
                && WholeReport(page) && page.FullText(P.CrewName(3)) == "EMPLOYEE 3",
                "H3-R28: the frame stopping in mid-report must release the page, and its return must attach the report again "
                + $"and draw it whole on its first frame (order {round.Journal.Lifecycle}).");

            var between = new Round(HudTheme.Vanilla, declares: true);
            between.FillReport(4);
            between.Slots.OnLevelSet(between.LevelUp, true);
            HudSurfaceOwnership.Resolve();
            between.Slots.OnRoundEnding();
            between.Journal.EndRound();
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            bool idle = between.Slots.Report.IsThemed && between.Slots.Xp.IsThemed && !between.Journal.ReportLive
                && !between.Page.Reads(ReportPanel) && !between.Page.Reads(XpPanel);
            between.Slots.Report.PlayCue(HudMotionCue.Show);
            assert(idle && between.Page.Reads(ReportPanel) && !between.Page.Reads(XpPanel),
                "H3-R28: attachments made with no report live (a switch after the round's end) must not arm until a Show "
                + $"cue, and that cue must arm its own block only (order {between.Journal.Lifecycle}).");
        }

        // H3-R29: a known owner that declared it draws the declared rows taking RoundReport and XpRank in mid-report makes
        // Y4NGZUI's report and XP let go of an eight-row report while its fines stay bound and armed; an owner that never
        // declared drops the capacity to four, so the same report goes back to stock whole, fines included, and stays there
        // when that owner leaves.
        private static void ThirdPartyOwnerTakesReportAndXp(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Immersive, declares: true);
            round.MidReport(Round.StockSlots);
            var report = round.Slots.Report.Attachment as PageAttachment;
            var xp = round.Slots.Xp.Attachment as PageAttachment;
            var fines = round.Slots.Fines.Attachment as PageAttachment;
            HudRoundEndRowCapacity.DeclareOwner(ContractedId);
            RegisterContracted(() => true);
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.ThirdParty(ContractedId)
                && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Max && !round.Source.HandsReportToStock
                && report != null && report.Disposals == 1 && xp != null && xp.Disposals == 1
                && (object)round.Slots.Report.Root == null && (object)round.Slots.Xp.Root == null
                && fines != null && fines.Disposals == 0 && ReferenceEquals(round.Slots.Fines.Attachment, fines)
                && !round.Page.Shows(ReportPanel) && !round.Page.Reads(XpPanel) && round.Page.Reads(FinesPanel),
                "H3-R29: a declared owner taking the report and XP must unbind Y4NGZUI's report and XP once and keep its "
                + $"fines bound and armed (order {round.Journal.Lifecycle}).");

            var undeclared = new Round(HudTheme.Immersive, declares: true);
            undeclared.MidReport(Round.StockSlots);
            List<PageAttachment> bound = undeclared.Journal.Snapshot();
            bool loaded = true;
            RegisterContracted(() => loaded);
            bool stock = HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Default
                && undeclared.Source.HandsReportToStock && LeftToStock(undeclared.Slots) && DisposedOnce(bound)
                && !undeclared.Page.Running;
            loaded = false;
            HudSurfaceOwnership.Resolve();
            assert(stock && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && LeftToStock(undeclared.Slots)
                && undeclared.Journal.Attaches == 3,
                "H3-R29: an owner that never declared taking the report must hand the eight-row report, XP and fines to "
                + $"stock, and its leaving must bind nothing back (order {undeclared.Journal.Lifecycle}).");
        }

        // H3-R30: Contracted, a declared owner of the report with its own source and report slot on the frame's renderer,
        // lays its report over an eight-row fill, and the layer reaches the page through the attachment's feed: the title,
        // the grade over vanilla's letter, the failed outcome, every cell, and the notes it gave a row past the fourth by
        // slot beside vanilla's notes of the first. Its reveal holds the grade and cells until each is revealed, shows a
        // cell's count-up, and settles every cell at its end.
        private static void ContractedLayerReachesThePage(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Immersive, declares: true);
            HudRoundEndRowCapacity.DeclareOwner(ContractedId);
            RegisterContracted(() => true);
            var contracted = new HudRoundEndVanillaSource();
            var report = new HudSurfaceSlot(HudSurface.RoundReport);
            report.SetSource(contracted);
            round.WriteReport(Round.StockSlots);
            contracted.ReadReport(round.Hud);
            round.StockShows[(int)ReportPanel] = true;
            report.Bind(round.Endgame);
            var notes = new string[Round.StockSlots];
            notes[6] = "Notes:\n> Hauled the apparatus";
            var cells = new[]
            {
                new HudRoundEndFooterCell("COLLECTED", "366 / 628", null, false),
                new HudRoundEndFooterCell("CONTRACT", "Retrieval", null, false),
                new HudRoundEndFooterCell("RESULT", "Failure", null, false),
                new HudRoundEndFooterCell("BONUS", "$0", null, false),
            };
            contracted.SetReportOverride("Contract report", notes, cells, "F", "Failure", false);
            round.Step(5f);
            VisorRoundEndPageModel page = round.Page;
            int seventh = ShownEntry(page, 6);
            string seventhNote = seventh >= 0 ? page.FullText(P.CrewNote(seventh, 0)) : "not shown";
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.ThirdParty(ContractedId)
                && HudRoundEndRowCapacity.Current == HudRoundEndRowCapacity.Max && report.Attachment is PageAttachment
                && contracted.Current.RowCount == Round.StockSlots && page.ShownRows == Round.StockSlots
                && page.FullText(P.HeadTitle) == "CONTRACT REPORT" && page.FullText(P.Grade) == "F" && page.Text(P.Grade) == "F"
                && page.FullText(P.Outcome) == "FAILURE" && page.Warn(P.Outcome)
                && page.FullText(P.CollectedGot) == "$366" && page.PlainCells == 3
                && page.FullText(P.CellLabel(0)) == "CONTRACT" && page.FullText(P.CellValue(0)) == "RETRIEVAL"
                && page.FullText(P.CellValue(1)) == "FAILURE" && page.Warn(P.CellValue(1)) && page.FullText(P.CellValue(2)) == "$0"
                && seventhNote == "HAULED THE APPARATUS" && page.FullText(P.CrewNote(0, 0)) == "MOST PROFITABLE",
                $"H3-R30: Contracted's report layer must reach the page: title '{page.FullText(P.HeadTitle)}', grade "
                + $"'{page.FullText(P.Grade)}', outcome '{page.FullText(P.Outcome)}', cells '{page.FullText(P.CellValue(0))}' "
                + $"'{page.FullText(P.CellValue(1))}' '{page.FullText(P.CellValue(2))}', the seventh row's note '{seventhNote}'.");

            contracted.BeginReveal();
            round.Step(5.1f);
            bool held = page.Text(P.Grade).Length == 0 && page.Text(P.CollectedGot).Length == 0
                && page.Text(P.CellValue(0)).Length == 0;
            contracted.RevealCell(RoundEndPath.GradeCell);
            contracted.RevealCell(0);
            contracted.SetCellValue(0, "120 / 628");
            round.Step(5.2f);
            bool counting = page.Text(P.Grade) == "F" && page.Text(P.CollectedGot) == "$120"
                && page.Text(P.CellValue(0)).Length == 0;
            contracted.EndReveal();
            round.Step(5.3f);
            bool settled = page.Text(P.CollectedGot) == "$366" && page.Text(P.CellValue(0)) == "RETRIEVAL"
                && page.Text(P.CellValue(1)) == "FAILURE" && page.Text(P.CellValue(2)) == "$0";
            assert(held && counting && settled,
                "H3-R30: Contracted's reveal must hold the grade and cells until revealed, show the collected count-up, and "
                + $"settle every cell at its end (held {held}, counting {counting}, settled {settled}).");
            report.Unbind();
        }

        // H3-R31: the round's end empties the page in the call: no text, rule, stroke, mark or tick left and nothing armed.
        // The next fill through the same bound attachments prints its own report from the start: its three rows only, no
        // casualty's warning, no fines place, and its own rank, level and counter (nothing of the round before).
        private static void EndedPageStartsTheNextFillClean(Action<bool, string> assert)
        {
            HUDManager previous = HUDManager.Instance;
            try
            {
                var round = new Round(HudTheme.Immersive, declares: true);
                VisorRoundEndPageModel page = round.Page;
                HUDManager.Instance = round.Hud;
                HudRoundEndRank.Publish(30, 1, "Boss", 76, true);
                HudRoundEndRank.PublishLevel(2, 66, 150);
                round.Rank.text = "Intern";
                round.FillReport(Round.StockSlots, dead: 2);
                round.Slots.OnLevelSet(round.LevelUp, true);
                round.ApplyPenalty();
                round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = true;
                round.Step(1f);
                round.Rank.text = "Part-timer";
                round.Source.Poll();
                round.Step(3f);
                bool first = page.FullText(P.XpRank) == "PART-TIMER" && page.FullText(P.XpLevel) == "02"
                    && page.FullText(P.XpCounter) == "66 / 150 XP" && page.FullText(P.CrewStatus(2)) == "DECEASED"
                    && page.Warn(P.CrewStatus(2)) && page.FullText(P.FinesLabel) == "FINES";

                round.Slots.OnRoundEnding();
                round.Journal.EndRound();
                bool empty = NothingShown(page) && !round.Journal.ReportLive;

                HudRoundEndRank.Publish(40, 2, "Leader", 101, true);
                HudRoundEndRank.PublishLevel(3, 10, 200);
                round.Rank.text = "Boss";
                round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = false;
                int attaches = round.Journal.Attaches;
                round.FillReport(3);
                round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = true;
                round.Step(20f);
                bool fresh = page.Present && page.Text(P.HeadTitle).Length == 0;
                round.Step(23f);
                assert(first && empty && fresh && round.Journal.Attaches == attaches
                    && page.ShownRows == 3 && page.HiddenRows == 0 && page.FullText(P.CrewName(3)).Length == 0
                    && page.Text(P.CrewName(2)) == "EMPLOYEE 2" && page.FullText(P.CrewStatus(2)) == "ALIVE"
                    && !page.Warn(P.CrewStatus(2)) && !page.Shows(FinesPanel) && page.Text(P.FinesLabel).Length == 0 && !page.RuleShown(P.FinesRule)
                    && page.FullText(P.XpRank) == "BOSS" && page.FullText(P.XpLevel) == "03" && page.FullText(P.XpCounter) == "10 / 200 XP",
                    $"H3-R31: the round's end must empty the page (empty {empty}) and the next three-row fill print from the "
                    + $"start (fresh {fresh}) without the last round's rows, casualty, fines place or XP (rows "
                    + $"{page.ShownRows}+{page.HiddenRows}, fines shown {page.Shows(FinesPanel)} printed '{page.Text(P.FinesLabel)}' "
                    + $"rule {page.RuleShown(P.FinesRule)}, rank '{page.FullText(P.XpRank)}', level '{page.FullText(P.XpLevel)}', "
                    + $"counter '{page.FullText(P.XpCounter)}').");
            }
            finally
            {
                HUDManager.Instance = previous;
            }
        }

        // H3-R32: a line a mod writes into a row's stock notes after the fill reaches the shown report on the next frame,
        // whole and without a re-print; a source change that leaves that row's notes alone keeps it, and the source's own
        // new notes for the row replace it.
        private static void LateStockNotesReachThePage(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Immersive, declares: true);
            round.MidReport(HudRoundEndRowCapacity.Default);
            VisorRoundEndPageModel page = round.Page;
            int entry = ShownEntry(page, 1);
            bool before = entry >= 0 && page.FullText(P.CrewNote(entry, 0)).Length == 0 && WholeReport(page);
            round.WriteNotes(1, "Notes: \n* Brought a shovel");
            round.Step(3.5f);
            string mirrored = entry >= 0 ? page.Text(P.CrewNote(entry, 0)) : "not shown";
            bool whole = WholeReport(page);
            round.Source.SetReportOverride("Night report", null, null, null, null, false);
            round.Step(3.6f);
            string kept = entry >= 0 ? page.FullText(P.CrewNote(entry, 0)) : "not shown";
            bool titled = page.FullText(P.HeadTitle) == "NIGHT REPORT";
            var notes = new string[Round.StockSlots];
            notes[1] = "Notes:\n> Carried the apparatus";
            round.Source.SetReportOverride("Night report", notes, null, null, null, false);
            round.Step(3.7f);
            string replaced = entry >= 0 ? page.Text(P.CrewNote(entry, 0)) : "not shown";
            assert(before && mirrored == "BROUGHT A SHOVEL" && whole && titled && kept == "BROUGHT A SHOVEL"
                && replaced == "CARRIED THE APPARATUS",
                $"H3-R32: a stock notes line written after the fill must show whole on the next frame (got '{mirrored}', "
                + $"whole {whole}), survive a source change that leaves the row's notes (got '{kept}'), and give way to the "
                + $"source's own new notes (got '{replaced}').");
        }

        // H3-R33: the page holds only the new report whichever fill handler runs first, for an owner with its own source
        // (Contracted on the report and XP): the page's fill handling first, then the owner publishing its last report again
        // and reading the new one; or the owner reading the new report first, then the page's fill handling. Either way the
        // page shows the new report's rows, cells and grade, keeps no fines place for the last report's casualty and shows
        // the new round's rank, with nothing more from the source.
        private static void FillOrderLeavesOnlyTheNewReport(Action<bool, string> assert)
        {
            HUDManager previous = HUDManager.Instance;
            try
            {
                foreach (bool pageFirst in new[] { true, false })
                {
                    var round = new Round(HudTheme.Immersive, declares: true);
                    VisorRoundEndPageModel page = round.Page;
                    HUDManager.Instance = round.Hud;
                    HudRoundEndRowCapacity.DeclareOwner(ContractedId);
                    RegisterContracted(() => true);
                    var contracted = new HudRoundEndVanillaSource();
                    var report = new HudSurfaceSlot(HudSurface.RoundReport);
                    var xp = new HudSurfaceSlot(HudSurface.XpRank);
                    report.SetSource(contracted);
                    xp.SetSource(contracted);
                    HudRoundEndFooterCell[] lastCells = OwnerCells("COLLECTED", "366 / 628", "Retrieval", "Failure", "$0");
                    HudRoundEndFooterCell[] nextCells = OwnerCells("COLLECTED", "512 / 900", "Salvage", "Success", "$120");

                    // The last report: eight players, one dead, a failed contract, the rank flipping from Intern to Part-timer.
                    HudRoundEndRank.Publish(30, 1, "Boss", 76, true);
                    round.Rank.text = "Intern";
                    round.WriteReport(Round.StockSlots, dead: 2);
                    round.Journal.OnReportFilled();
                    contracted.ReadReport(round.Hud);
                    contracted.SetReportOverride("Contract report", null, lastCells, "F", "Failure", false);
                    report.Bind(round.Endgame);
                    xp.Bind(round.LevelUp);
                    report.PlayCue(HudMotionCue.Show);
                    xp.PlayCue(HudMotionCue.Show);
                    round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = true;
                    round.Step(1f);
                    round.Rank.text = "Part-timer";
                    contracted.Poll();
                    round.Step(3f);
                    float lastGap = page.Rule(P.CellsRule).Y - page.Rule(P.CrewRule).Y;
                    bool last = page.ShownRows == Round.StockSlots && page.FullText(P.Grade) == "F"
                        && page.FullText(P.XpRank) == "PART-TIMER" && page.FullText(P.FinesLabel) == "FINES" && page.PlainCells == 3;

                    round.Slots.OnRoundEnding();
                    round.Journal.EndRound();
                    round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = false;

                    // The next fill: three players, all alive, a contract met, the rank text Boss.
                    HudRoundEndRank.Publish(40, 2, "Leader", 101, true);
                    round.Rank.text = "Boss";
                    round.WriteReport(3);
                    if (pageFirst)
                    {
                        round.Journal.OnReportFilled();
                        contracted.SetReportOverride("Contract report", null, lastCells, "F", "Failure", false);
                        contracted.ReadReport(round.Hud);
                        contracted.SetReportOverride("Contract report", null, nextCells, "A", "Success", true);
                        report.PlayCue(HudMotionCue.Show);
                        xp.PlayCue(HudMotionCue.Show);
                    }
                    else
                    {
                        contracted.ReadReport(round.Hud);
                        contracted.SetReportOverride("Contract report", null, nextCells, "A", "Success", true);
                        report.PlayCue(HudMotionCue.Show);
                        xp.PlayCue(HudMotionCue.Show);
                        round.Journal.OnReportFilled();
                    }

                    round.StockShows[(int)ReportPanel] = round.StockShows[(int)XpPanel] = true;
                    round.Step(20f);
                    round.Step(23f);
                    float gap = page.Rule(P.CellsRule).Y - page.Rule(P.CrewRule).Y;
                    float finesPlace = VisorRoundEndTable.RowBelowRule + VisorRoundEndTable.RowRuleBelow;
                    string order = pageFirst ? "the page's fill handling first" : "the owner's read first";
                    assert(last && WholeReport(page) && page.ShownRows == 3 && page.HiddenRows == 0
                        && page.FullText(P.CrewName(3)).Length == 0 && page.FullText(P.CrewStatus(2)) == "ALIVE"
                        && page.FullText(P.Grade) == "A" && page.FullText(P.Outcome) == "SUCCESS" && !page.Warn(P.Outcome)
                        && page.FullText(P.CollectedGot) == "$512" && page.PlainCells == 3
                        && page.FullText(P.CellValue(0)) == "SALVAGE" && page.FullText(P.CellValue(2)) == "$120"
                        && page.FullText(P.FinesLabel).Length == 0 && Math.Abs(lastGap - gap - finesPlace) < 0.01f
                        && page.FullText(P.XpRank) == "BOSS",
                        $"H3-R33: with {order}, the page must hold only the new report (last report drawn {last}; rows "
                        + $"{page.ShownRows}+{page.HiddenRows}, grade '{page.FullText(P.Grade)}', first cell "
                        + $"'{page.FullText(P.CellValue(0))}', fines '{page.FullText(P.FinesLabel)}', cells below crew {gap} "
                        + $"after {lastGap}, rank '{page.FullText(P.XpRank)}').");
                }
            }
            finally
            {
                HUDManager.Instance = previous;
            }
        }

        // H3-R34: a cell holding two amounts takes the collected row whatever its label: SCRAP 366/628 beside an owner's
        // cells draws $366, / $628 and COLLECTED, and SCRAP is no plain cell. A SCRAP cell holding one amount is an
        // ordinary cell, and the page has no collected row.
        private static void TwoAmountCellTakesTheCollectedRow(Action<bool, string> assert)
        {
            var round = new Round(HudTheme.Immersive, declares: true);
            round.MidReport(HudRoundEndRowCapacity.Default);
            VisorRoundEndPageModel page = round.Page;
            round.Source.SetReportOverride(null, null, OwnerCells("SCRAP", "366/628", "Retrieval", "Failure", "$0"), null, null, false);
            round.Step(3.5f);
            bool scrapPlain = false;
            for (int c = 0; c < page.PlainCells; c++)
                scrapPlain |= page.FullText(P.CellLabel(c)) == "SCRAP";
            assert(page.FullText(P.CollectedGot) == "$366" && page.FullText(P.CollectedOf) == "/ $628"
                && page.FullText(P.CollectedLabel) == "COLLECTED" && page.PlainCells == 3 && !scrapPlain,
                $"H3-R34: a SCRAP cell of 366/628 must take the collected row (got '{page.FullText(P.CollectedGot)}', of "
                + $"'{page.FullText(P.CollectedOf)}', label '{page.FullText(P.CollectedLabel)}', {page.PlainCells} plain cells, "
                + $"SCRAP plain {scrapPlain}).");

            round.Source.SetReportOverride(null, null, OwnerCells("SCRAP", "$366", "Retrieval", "Failure", "$0"), null, null, false);
            round.Step(3.6f);
            assert(page.FullText(P.CollectedGot).Length == 0 && page.FullText(P.CollectedOf).Length == 0
                && page.FullText(P.CollectedLabel).Length == 0 && page.PlainCells == 4
                && page.FullText(P.CellLabel(0)) == "SCRAP" && page.FullText(P.CellValue(0)) == "$366",
                $"H3-R34: a SCRAP cell of one amount must stay an ordinary cell with no collected row (got "
                + $"'{page.FullText(P.CollectedGot)}', {page.PlainCells} plain cells, first '{page.FullText(P.CellLabel(0))}' "
                + $"'{page.FullText(P.CellValue(0))}').");
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            HudThemePackages.ResetForTests();
            HudRoundEndRowCapacity.ResetForTests();
            HudRoundEndRank.ResetEntry();
        }

        private static void RegisterContracted(Func<bool> loaded)
        {
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedId, loaded);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedId, loaded);
        }

        private static bool LeftToStock(RoundEndThemeSlots slots) =>
            (object)slots.Report.Root == null && (object)slots.Xp.Root == null && (object)slots.Fines.Root == null
            && !slots.Report.IsThemed && !slots.Xp.IsThemed && !slots.Fines.IsThemed;

        private static bool NoPageAttach(Journal journal) =>
            journal.AttachesFor(HudSurface.RoundReport) == 0 && journal.AttachesFor(HudSurface.XpRank) == 0
            && journal.AttachesFor(HudSurface.Fines) == 0;

        private static bool NoPageCue(string cues) =>
            !cues.Contains("RoundReport:") && !cues.Contains("XpRank:") && !cues.Contains("Fines:");

        private static bool DisposedOnce(List<PageAttachment> attachments)
        {
            foreach (PageAttachment attachment in attachments)
                if (attachment.Disposals != 1)
                    return false;
            return true;
        }

        // The shown entry of source row <paramref name="row"/>, or -1 when that row is past the shown ones.
        private static int ShownEntry(VisorRoundEndPageModel page, int row)
        {
            for (int entry = 0; entry < page.ShownRows; entry++)
                if (page.ShownRow(entry) == row)
                    return entry;
            return -1;
        }

        // The block shows at full alpha with every one of its texts whole.
        private static bool WholeBlock(VisorRoundEndPageModel page, HudRoundEndPanel panel)
        {
            if (!page.Shows(panel) || page.BlockAlpha(panel) != 1f)
                return false;
            for (int slot = 0; slot < page.LabelCount; slot++)
                if (P.Block(slot) == panel && page.Text(slot) != page.FullText(slot))
                    return false;
            return true;
        }

        // The report block whole, its crew rule drawn.
        private static bool WholeReport(VisorRoundEndPageModel page) => WholeBlock(page, ReportPanel) && page.RuleShown(P.CrewRule);

        private static HudRoundEndFooterCell Cell(string label, string value) => new HudRoundEndFooterCell(label, value, null, false);

        // An owner's four cells: a first cell, then the contract, its result and the bonus.
        private static HudRoundEndFooterCell[] OwnerCells(string firstLabel, string firstValue, string contract, string result,
            string bonus) =>
            new[] { Cell(firstLabel, firstValue), Cell("CONTRACT", contract), Cell("RESULT", result), Cell("BONUS", bonus) };

        // Nothing of the page shows: no text, rule, stroke, mark or tick, no block, and nothing armed.
        private static bool NothingShown(VisorRoundEndPageModel page)
        {
            if (page.Present || page.Running || page.TicksShown)
                return false;
            for (int slot = 0; slot < page.LabelCount; slot++)
                if (page.Text(slot).Length > 0)
                    return false;
            for (int rule = 0; rule < P.RuleCount; rule++)
                if (page.RuleShown(rule))
                    return false;
            for (int strip = 0; strip < P.StripCount; strip++)
                if (page.StripShown(strip))
                    return false;
            for (int mark = 0; mark < P.MarkCount; mark++)
                if (page.MarkShown(mark))
                    return false;
            return page.BlockAlpha(ReportPanel) == 0f && page.BlockAlpha(FinesPanel) == 0f && page.BlockAlpha(XpPanel) == 0f;
        }

        /// <summary>One round end: a stub HUD with eight report slots, the real slots and source, the stand-in packages and the page.</summary>
        private sealed class Round
        {
            internal const int StockSlots = 8;

            private readonly TextMeshProUGUI[] _names = new TextMeshProUGUI[StockSlots];
            private readonly TextMeshProUGUI[] _notes = new TextMeshProUGUI[StockSlots];
            private readonly Image[] _states = new Image[StockSlots];
            private readonly EndOfGameStatUIElements _stats;

            internal Round(HudTheme theme, bool declares)
            {
                Reset();
                Page = new VisorRoundEndPageModel();
                Page.SetAdvance(Advance);
                Journal = new Journal(Page, StockShows, StockNotes);

                for (int slot = 0; slot < StockSlots; slot++)
                {
                    _names[slot] = new TextMeshProUGUI();
                    _notes[slot] = new TextMeshProUGUI();
                    _states[slot] = new Image();
                }

                _stats = new EndOfGameStatUIElements
                {
                    playerNamesText = _names,
                    playerNotesText = _notes,
                    playerStates = _states,
                    aliveIcon = new Sprite(),
                    deceasedIcon = new Sprite(),
                    missingIcon = new Sprite(),
                    quotaNumerator = Label("366"),
                    quotaDenominator = Label("628"),
                    gradeLetter = Label("B"),
                    penaltyAddition = Label("1 casualties: -10%\n(0 bodies recovered)"),
                    penaltyTotal = Label("DUE: $36"),
                };
                Rank = Label("Employee");
                Hud = new HUDManager
                {
                    statsUIElements = _stats,
                    playerLevelText = Rank,
                    playerLevelXPCounter = Label("124 EXP"),
                    playerLevelMeter = new Image { fillAmount = 0.3f },
                };

                Immersive = new PagePackage(HudTheme.Immersive, Journal, declares);
                HudThemePackages.Register(Immersive);
                HudThemePackages.Register(new PagePackage(HudTheme.Hairline, Journal, false));
                UiThemeState.PublishHudTheme(theme);

                RoundEndThemeSlots slots = new RoundEndThemeSlots(HudSurfaceOwnership.IsOwnedByY4ngzUi, Source);
                Slots = slots;
                HudSurfaceOwnership.OwnershipChanged += slots.OnOwnershipChanged;
                HudThemePackages.Changed += slots.Sync;
            }

            internal HUDManager Hud { get; }
            internal TextMeshProUGUI Rank { get; }
            internal HudRoundEndVanillaSource Source { get; } = new HudRoundEndVanillaSource();
            internal RoundEndThemeSlots Slots { get; }
            internal PagePackage Immersive { get; }
            internal Journal Journal { get; }
            internal VisorRoundEndPageModel Page { get; }

            // Whether each stock page shows, indexed by HudRoundEndPanel: what the frame page reads off the real pages.
            internal bool[] StockShows { get; } = new bool[3];

            internal Transform Endgame { get; } = new Transform();
            internal Transform LevelUp { get; } = new Transform();
            internal Transform Penalty { get; } = new Transform();
            internal Transform ProfitQuota { get; } = new Transform();

            // Vanilla's report fill on the grown arrays: the first players named, the first one's notes, one dead or none.
            internal void WriteReport(int players, int dead = -1)
            {
                for (int slot = 0; slot < StockSlots; slot++)
                {
                    bool filled = slot < players;
                    _names[slot].text = filled ? "Employee " + slot : string.Empty;
                    _notes[slot].text = filled && slot == 0 ? "Notes: \n* Most profitable" : string.Empty;
                    _states[slot].sprite = !filled ? null : slot == dead ? _stats.deceasedIcon : _stats.aliveIcon;
                }
            }

            // The patched fill's order: the page ends at once and restarts its live panels, the source reads the page, then
            // the slots bind and cue.
            internal void FillReport(int players, int dead = -1)
            {
                WriteReport(players, dead);
                Journal.OnReportFilled();
                Source.ReadReport(Hud);
                Slots.OnReportFilled(Endgame, LevelUp, true);
            }

            // A mod writing a row's stock notes after the fill.
            internal void WriteNotes(int slot, string text) => _notes[slot].text = text;

            internal void ApplyPenalty()
            {
                Source.ReadFines(Hud);
                Slots.OnPenaltyApplied(Penalty, true);
            }

            internal void PlayFullSequence(int players)
            {
                FillReport(players);
                Slots.OnLevelSet(LevelUp, true);
                ApplyPenalty();
                Slots.OnDaysLeftShown(ProfitQuota, 2, true);
                Slots.OnNewDeadline(ProfitQuota, true);
            }

            // The report filled, levelled and fined, its stock page up and printed whole.
            internal void MidReport(int players)
            {
                FillReport(players);
                Slots.OnLevelSet(LevelUp, true);
                ApplyPenalty();
                ShowReport();
            }

            internal void ShowReport()
            {
                StockShows[(int)ReportPanel] = true;
                Step(1f);
                Step(3f);
            }

            // One frame of the page: the notes mirror, then the model's step.
            internal void Step(float now)
            {
                Journal.MirrorNotes();
                Page.Step(now, StockShows[(int)ReportPanel], StockShows[(int)FinesPanel], StockShows[(int)XpPanel]);
            }

            private static TextMeshProUGUI Label(string text) => new TextMeshProUGUI { text = text };

            private string StockNotes(int slot) => (uint)slot < StockSlots ? _notes[slot].text : null;
        }

        /// <summary>
        /// A stand-in package with one stable renderer per drawn surface; <see cref="Draws"/> false hands none, as a frame
        /// that stopped drawing.
        /// </summary>
        private sealed class PagePackage : HudThemePackage
        {
            private readonly Dictionary<HudSurface, HudSurfaceRenderer> _renderers = new Dictionary<HudSurface, HudSurfaceRenderer>();

            internal PagePackage(HudTheme theme, Journal journal, bool declares)
                : base(theme, theme.ToString())
            {
                foreach (HudSurface surface in DrawnSurfaces)
                    _renderers[surface] = declares && surface == HudSurface.RoundReport
                        ? new CapacityRenderer(journal)
                        : new PageRenderer(journal, surface);
            }

            internal bool Draws { get; set; } = true;

            public override bool IsAvailable => true;

            // Swaps one surface's renderer; HudThemePackages.RefreshRenderers re-reads it.
            internal void Set(HudSurface surface, HudSurfaceRenderer renderer) => _renderers[surface] = renderer;

            public override HudSurfaceRenderer GetRenderer(HudSurface surface) =>
                Draws && _renderers.TryGetValue(surface, out HudSurfaceRenderer renderer) ? renderer : null;
        }

        private class PageRenderer : HudSurfaceRenderer
        {
            private readonly Journal _journal;

            internal PageRenderer(Journal journal, HudSurface surface)
            {
                _journal = journal;
                Surface = surface;
            }

            internal HudSurface Surface { get; }

            public override HudSurfaceAttachment Attach(Transform root) => _journal.Attached(this, root);
        }

        private sealed class CapacityRenderer : PageRenderer, IHudRoundEndRowCapacity
        {
            internal CapacityRenderer(Journal journal)
                : base(journal, HudSurface.RoundReport)
            {
            }

            public int MaxReportRows => HudRoundEndRowCapacity.Max;
        }

        /// <summary>Every attachment the stand-in renderers made, and every cue, refresh, attach and dispose, in order.</summary>
        private sealed class Journal
        {
            private readonly List<string> _cues = new List<string>();
            private readonly List<string> _lifecycle = new List<string>();
            private readonly List<PageAttachment> _attachments = new List<PageAttachment>();

            internal Journal(VisorRoundEndPageModel page, bool[] stockShows, Func<int, string> stockNotes)
            {
                Page = page;
                StockShows = stockShows;
                StockNotes = stockNotes;
            }

            internal VisorRoundEndPageModel Page { get; }
            internal bool[] StockShows { get; }
            internal Func<int, string> StockNotes { get; }
            internal int Attaches => _attachments.Count;
            internal int Live { get; private set; }
            internal string Cues => string.Join(" ", _cues);
            internal string Lifecycle => string.Join(" ", _lifecycle);

            // A report was filled and has not ended: a block attached now arms.
            internal bool ReportLive { get; private set; }

            internal List<PageAttachment> Snapshot() => new List<PageAttachment>(_attachments);

            internal int AttachesFor(HudSurface surface)
            {
                int count = 0;
                foreach (PageAttachment attachment in _attachments)
                    if (attachment.Surface == surface)
                        count++;
                return count;
            }

            internal int AttachesBy(HudSurfaceRenderer renderer)
            {
                int count = 0;
                foreach (PageAttachment attachment in _attachments)
                    if (ReferenceEquals(attachment.Renderer, renderer))
                        count++;
                return count;
            }

            internal PageAttachment Attached(PageRenderer renderer, Transform root)
            {
                var attachment = new PageAttachment(this, renderer, root, _attachments.Count + 1);
                _attachments.Add(attachment);
                Live++;
                _lifecycle.Add("A" + attachment.Id);
                return attachment;
            }

            internal void Cue(PageAttachment attachment, string what) => _cues.Add(attachment.Surface + ":" + what);

            // The page at a report's fill, before Y4NGZUI's source reads it: it ends at once, each live panel's feed re-arms
            // when its block was armed or showing and replays, and the report is live.
            internal void OnReportFilled()
            {
                bool report = Page.Reads(ReportPanel), fines = Page.Reads(FinesPanel), xp = Page.Reads(XpPanel);
                Page.EndAtOnce();
                foreach (PageAttachment attachment in _attachments)
                    if (attachment.Disposals == 0 && attachment.Feed != null)
                        attachment.Feed.Restart(attachment.Panel == ReportPanel ? report : attachment.Panel == FinesPanel ? fines : xp);
                ReportLive = true;
            }

            // The page at the round's end: it ends at once, the model forgets every field and no report is live.
            internal void EndRound()
            {
                ReportLive = false;
                Page.EndAtOnce();
            }

            // The page's frame while the report block reads its stock page: the live report feed mirrors the stock notes.
            internal void MirrorNotes()
            {
                if (!Page.Reads(ReportPanel))
                    return;
                foreach (PageAttachment attachment in _attachments)
                    if (attachment.Disposals == 0 && attachment.Panel == ReportPanel)
                        attachment.Feed?.MirrorNotes();
            }

            internal void Disposed(PageAttachment attachment)
            {
                Live--;
                _lifecycle.Add("D" + attachment.Id);
            }
        }

        /// <summary>
        /// One view's hold on the page through the real <see cref="VisorRoundEndPageFeed"/>, wired as the frame attachment
        /// wires it: told when made with its stock page's visibility, its cues played, its source bound, detached once at
        /// dispose. The report's feed reads the stub HUD's stock notes. The quota's attachment has no feed and only journals.
        /// </summary>
        private sealed class PageAttachment : HudSurfaceAttachment
        {
            private readonly Journal _journal;
            private readonly List<string> _events = new List<string>();

            internal PageAttachment(Journal journal, PageRenderer renderer, Transform root, int id)
            {
                _journal = journal;
                Renderer = renderer;
                Root = root;
                Id = id;
                Panel = renderer.Surface == HudSurface.XpRank ? XpPanel
                    : renderer.Surface == HudSurface.Fines ? FinesPanel
                    : ReportPanel;
                if (renderer.Surface == HudSurface.RoundReport || renderer.Surface == HudSurface.XpRank
                    || renderer.Surface == HudSurface.Fines)
                {
                    Feed = new VisorRoundEndPageFeed(journal.Page, Panel, null, Panel == ReportPanel ? journal.StockNotes : null);
                    Feed.Attached(journal.StockShows[(int)Panel], journal.ReportLive);
                }
            }

            internal PageRenderer Renderer { get; }
            internal HudSurface Surface => Renderer.Surface;
            internal HudRoundEndPanel Panel { get; }
            internal VisorRoundEndPageFeed Feed { get; }
            internal Transform Root { get; }
            internal int Id { get; }
            internal int Disposals { get; private set; }
            internal string Events => string.Join(" ", _events);

            public override float Play(HudMotionCue cue)
            {
                _events.Add(cue.ToString());
                _journal.Cue(this, cue.ToString());
                Feed?.Play(cue);
                return 0f;
            }

            public override void Refresh()
            {
                _events.Add("Refresh");
                _journal.Cue(this, "Refresh");
            }

            public override void BindSource(IHudSurfaceSource source) => Feed?.Bind(source as IHudRoundEndSource);

            public override void Dispose()
            {
                Disposals++;
                if (Disposals > 1)
                    return;
                Feed?.Detach();
                _journal.Disposed(this);
            }
        }
    }
}
