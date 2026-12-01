using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame round-end page's engine-free rules (<see cref="VisorRoundEndPageModel"/>): each block following its own stock
    /// page, the print, the mock's places, the crew fit ladder from 4 to 50 rows, any number of cells, the outcome's colour,
    /// the cuts, rich-text tags, notes written after the fill, the stroke numbers, the page's frame cost, and the XP gauge:
    /// its places, its beat after the report, its token line, its level-up accent, each provider's texts, its fill cost and
    /// its round life. Design px convert as frame y = (design y - 12.5) / 0.9846.
    /// </summary>
    internal static class VisorRoundEndRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const float Px = 0.1f;
        private const HudRoundEndPanel ReportPanel = HudRoundEndPanel.Report, FinesPanel = HudRoundEndPanel.Fines, XpPanel = HudRoundEndPanel.XpRank;
        private const int XpLabel = VisorRoundEndPageModel.XpLabel, XpLevel = VisorRoundEndPageModel.XpLevel, XpRank = VisorRoundEndPageModel.XpRank,
            XpCounter = VisorRoundEndPageModel.XpCounter, XpGain = VisorRoundEndPageModel.XpGain, TokenCount = VisorRoundEndPageModel.TokenCount,
            TokenLabel = VisorRoundEndPageModel.TokenLabel, BarFill0 = VisorRoundEndPageModel.BarFill0, BarOutline0 = VisorRoundEndPageModel.BarOutline0;

        // The XP gauge's texts in reading order.
        private static readonly int[] XpSlots = { XpLabel, XpLevel, XpRank, XpCounter, XpGain, TokenCount, TokenLabel };

        private static readonly string[] Names = { "OFFTHEMARKET", "JESS", "MARCO", "RIVET" };
        private static readonly string[] FirstNotes =
        {
            "Most profitable", "The most paranoid employee", "Sustained the most injuries", "The laziest employee",
        };

        internal static void Run(Action<bool, string> assert)
        {
            MockStatesLandInTheMockBoxes(assert);
            ReportPrintsInItsWindows(assert);
            BlocksFollowTheirOwnStockPages(assert);
            LateArmShowsPrinted(assert);
            SecondReportEmptiesThePage(assert);
            NothingRunsWhileIdleOrWaiting(assert);
            NotesWrittenAfterTheFillShowWithoutReprint(assert);
            NotesKeepEveryLineButTheHeadings(assert);
            RichTextTagsAreStrippedAndTheUnitKept(assert);
            NineCellsGiveThreeCellsRows(assert);
            CollectedParsesAndLightsTicks(assert);
            NamesAreCutToTheirColumn(assert);
            LadderChoosesTheFirstStepThatFits(assert);
            StrokeNumbersMatchThePicture(assert);
            SteadyPageAllocatesNothing(assert);
            XpGaugeTakesItsPlaces(assert);
            XpGaugeStaysOutOfTheFlow(assert);
            XpGaugeFollowsTheReport(assert);
            TokenLineShowsGrantedTokens(assert);
            LevelUpRetypesTheNumberAndRank(assert);
            XpGaugeShowsEachProvidersTexts(assert);
            XpFillAllocatesNothing(assert);
            XpGaugeForgetsTheLastRound(assert);
        }

        // RE-1: the two mock states (four players; four with a death and a loss) land on the mock's design rows (ladder Open).
        private static void MockStatesLandInTheMockBoxes(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Shown(State(4, false));
            bool rows = true;
            for (int r = 0; r < 4; r++)
                rows &= Near(page.X(VisorRoundEndPageModel.CrewName(r)), VisorRoundEndTable.NameX)
                    && Near(page.Y(VisorRoundEndPageModel.CrewName(r)), Design(482f + 38f * r))
                    && Near(page.X(VisorRoundEndPageModel.CrewStatus(r)), VisorRoundEndTable.StatusX)
                    && Near(page.X(VisorRoundEndPageModel.CrewNote(r, 0)), VisorRoundEndTable.NotesX);
            assert(page.LadderStep == 0 && rows && Near(page.Rule(VisorRoundEndPageModel.CrewRule).Y, Design(622f))
                && page.FullText(VisorRoundEndPageModel.FinesLabel).Length == 0,
                $"RE-1: four players must take the open step on the mock's rows (crew rule {page.Rule(VisorRoundEndPageModel.CrewRule).Y}).");

            VisorRoundEndPageModel lost = Shown(State(4, true));
            assert(lost.LadderStep == 0 && Near(lost.Y(VisorRoundEndPageModel.FinesLabel), Design(666f))
                && Near(lost.Rule(VisorRoundEndPageModel.FinesRule).Y, Design(692f))
                && lost.Warn(VisorRoundEndPageModel.CrewStatus(2)) && lost.FullText(VisorRoundEndPageModel.CrewStatus(3)) == "MISSING"
                && !lost.Warn(VisorRoundEndPageModel.CrewStatus(0)) && Near(lost.Level(VisorRoundEndPageModel.CrewStatus(0)), VisorRoundEndTable.AliveLevel),
                "RE-1: with a death and a loss the fines row keeps its mock place under the crew rule.");
        }

        // RE-2: the report prints over its 1.3 s in reading order; the head rule waits for the collected window, the crew rule for the crew's.
        private static void ReportPrintsInItsWindows(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Page();
            page.SetReport(State(4, false));
            page.Arm(ReportPanel, false);
            page.Step(0f, true, false, false);
            page.Step(0.1f, true, false, false);
            int half = page.Text(VisorRoundEndPageModel.HeadTitle).Length;
            bool early = page.Text(VisorRoundEndPageModel.CrewName(0)).Length == 0 && !page.RuleShown(VisorRoundEndPageModel.HeadRule);
            page.Step(0.45f, true, false, false);
            bool headRule = page.RuleShown(VisorRoundEndPageModel.HeadRule) && !page.RuleShown(VisorRoundEndPageModel.CrewRule);
            page.Step(1.3f, true, false, false);
            bool done = page.Text(VisorRoundEndPageModel.CrewNote(3, 0)) == page.FullText(VisorRoundEndPageModel.CrewNote(3, 0))
                && page.RuleShown(VisorRoundEndPageModel.CrewRule) && page.StripShown(VisorRoundEndPageModel.Ring0 + 3) && page.TicksShown;
            assert(half > 0 && half < "PERFORMANCE REPORT".Length && early && headRule && done,
                $"RE-2: the head must be half printed at 0.1 s ({half} letters), the rules at their windows' ends, all of it at 1.3 s.");
        }

        // RE-3: each block shows and goes with its own stock page: the report fades, the XP waits while the report shows, the
        // fines arrive in their kept place after the report has gone, and a returning report prints anew.
        private static void BlocksFollowTheirOwnStockPages(Action<bool, string> assert)
        {
            HudRoundEndState state = State(4, true);
            state.FinesLine = "2 casualties: -20%\n(1 bodies recovered)";
            state.FinesTotal = "DUE: $86";
            VisorRoundEndPageModel page = Page();
            page.SetReport(state);
            page.SetXp(state);
            page.SetFines(state);
            page.Arm(ReportPanel, false);
            page.Arm(XpPanel, false);
            page.Step(0f, true, false, false);
            page.Step(1.3f, true, false, false);
            float finesY = page.Y(VisorRoundEndPageModel.FinesLabel);
            bool xpWaits = !page.Shows(XpPanel) && page.Text(XpRank).Length == 0;
            page.Step(10f, true, false, true);
            page.Step(10.4f, true, false, true);
            bool xpHeld = !page.Shows(XpPanel) && page.Text(XpRank).Length == 0;
            page.Step(12f, false, false, false);
            page.Step(12.2f, false, false, false);
            float fading = page.BlockAlpha(ReportPanel);
            page.Step(12.41f, false, false, false);
            bool gone = !page.Shows(ReportPanel) && !page.Shows(XpPanel) && !page.Present;
            page.Arm(FinesPanel, false);
            page.Step(13f, false, true, false);
            page.Step(13.3f, false, true, false);
            bool fines = page.Shows(FinesPanel) && !page.Shows(ReportPanel) && Near(page.Y(VisorRoundEndPageModel.FinesLabel), finesY)
                && page.Text(VisorRoundEndPageModel.FinesText) == "2 CASUALTIES  \u00B7  1 BODIES RECOVERED"
                && page.Text(VisorRoundEndPageModel.FinesShare) == "-20%" && page.Text(VisorRoundEndPageModel.FinesDue) == "DUE $86"
                && page.RuleShown(VisorRoundEndPageModel.FinesRule) && page.MarkShown(VisorRoundEndPageModel.FinesMark)
                && Near(page.X(VisorRoundEndPageModel.FinesDue) + page.Width(VisorRoundEndPageModel.FinesDue), VisorRoundEndTable.Right)
                && page.BlockAlpha(FinesPanel) == 1f && page.BlockAlpha(ReportPanel) == 0f;
            page.Step(14f, true, true, false);
            page.Step(14.1f, true, true, false);
            int again = page.Text(VisorRoundEndPageModel.HeadTitle).Length;
            assert(xpWaits && xpHeld && Math.Abs(fading - 0.5f) < 0.02f && gone && fines && again > 0 && again < "PERFORMANCE REPORT".Length,
                $"RE-3: blocks must follow their stock pages (XP held {xpHeld}, fade {fading}, fines {fines}, returning head {again} letters).");
        }

        // RE-4: an attachment made while its stock page shows draws its block printed at once.
        private static void LateArmShowsPrinted(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Page();
            page.SetReport(State(4, false));
            page.Arm(ReportPanel, true);
            page.Step(5f, true, false, false);
            assert(page.Text(VisorRoundEndPageModel.HeadTitle) == "PERFORMANCE REPORT"
                && page.Text(VisorRoundEndPageModel.CrewNote(3, 0)) == page.FullText(VisorRoundEndPageModel.CrewNote(3, 0))
                && page.RuleShown(VisorRoundEndPageModel.CrewRule) && page.BlockAlpha(ReportPanel) == 1f,
                "RE-4: a late arm must show its block fully printed on the first step.");
        }

        // RE-5: a second report's fill empties the page in the call.
        private static void SecondReportEmptiesThePage(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Shown(State(4, false));
            page.EndAtOnce();
            assert(!page.Present && !page.Running && page.Text(VisorRoundEndPageModel.HeadTitle).Length == 0
                && !page.RuleShown(VisorRoundEndPageModel.CrewRule) && page.BlockAlpha(ReportPanel) == 0f,
                "RE-5: EndAtOnce must hide every block and stop the page at once.");
        }

        // RE-6: nothing runs while nothing is armed; an armed page waiting for its stock page does no layout or print work.
        private static void NothingRunsWhileIdleOrWaiting(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Page();
            int version = page.Version;
            bool idle = !page.Running && !page.Step(0f, true, true, true) && page.Version == version && page.Steps == 1
                && !page.Reads(ReportPanel) && !page.Reads(FinesPanel) && !page.Reads(XpPanel);
            page.SetReport(State(4, false));
            page.Arm(ReportPanel, false);
            page.Step(0f, false, false, false);
            version = page.Version;
            bool waiting = true;
            for (int i = 1; i <= 10; i++)
                waiting &= !page.Step(i / 60f, false, false, false);
            assert(idle && waiting && page.Version == version && page.Running && !page.Present && page.Reads(ReportPanel) && !page.Reads(FinesPanel),
                "RE-6: an idle page must not run, and an armed one must only wait for its stock page.");
        }

        // RE-7: notes written after the fill re-lay the page out and show at once, without a re-print.
        private static void NotesWrittenAfterTheFillShowWithoutReprint(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = Page();
            page.SetReport(State(4, false));
            page.Arm(ReportPanel, false);
            page.Step(0f, true, false, false);
            page.Step(1.5f, true, false, false);
            page.SetRowNotes(0, "Notes: \n* Most profitable\n> +25 XP shift\n");
            page.Step(1.52f, true, false, false);
            int second = VisorRoundEndPageModel.CrewNote(0, 1);
            assert(page.FullText(second) == "+25 XP SHIFT" && page.Text(second) == page.FullText(second)
                && page.Text(VisorRoundEndPageModel.HeadTitle) == "PERFORMANCE REPORT"
                && page.Y(second) > page.Y(VisorRoundEndPageModel.CrewNote(0, 0)),
                "RE-7: a notes line written after the fill must show whole at once under the first.");
        }

        // RE-8: every notes line is a note but the Notes: and Cause of Death: headings; a leading * or > goes.
        private static void NotesKeepEveryLineButTheHeadings(Action<bool, string> assert)
        {
            var lines = new string[8];
            int count = VisorRoundEndPageText.NoteLines("Notes: \nCause of Death: \n* Mauled\n> Shift total: 40 XP\nModded line\n\n", lines);
            assert(count == 3 && lines[0] == "MAULED" && lines[1] == "SHIFT TOTAL: 40 XP" && lines[2] == "MODDED LINE",
                $"RE-8: the notes must keep every line but the headings ({count}: {lines[0]} | {lines[1]} | {lines[2]}).");
        }

        // RE-9: rich-text colour tags are stripped from every text, the XP counter keeps its unit and the gain takes it.
        private static void RichTextTagsAreStrippedAndTheUnitKept(Action<bool, string> assert)
        {
            HudRoundEndState state = State(4, false);
            state.RankLabel = "<color=#6969ff>Employee</color>";
            state.RankValue = "<color=#ffff00>124 XP</color>";
            state.Rows[0].Name = "<b>OFFTHEMARKET</b>";
            VisorRoundEndPageModel page = Shown(state);
            assert(page.FullText(XpRank) == "EMPLOYEE" && page.FullText(XpCounter) == "124 XP" && page.FullText(XpGain) == "+14 XP"
                && page.FullText(VisorRoundEndPageModel.CrewName(0)) == "OFFTHEMARKET",
                $"RE-9: tags must be stripped and the XP unit kept ({page.FullText(XpCounter)}, {page.FullText(XpGain)}).");
        }

        // RE-13: nine plain cells give three cells rows of four; the collected cell feeds COLLECTED; CONTRACT blank reads NONE;
        // a cell repeating a failed outcome takes the warning colour.
        private static void NineCellsGiveThreeCellsRows(Action<bool, string> assert)
        {
            HudRoundEndState state = State(0, false);
            state.Outcome = "FAILURE";
            state.OutcomeSuccess = false;
            state.FooterCells.Clear();
            state.FooterCells.Add(new HudRoundEndFooterCell("COLLECTED", "366 / 628", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("CONTRACT", "", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("RESULT", "Failure", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell("SCRAP", "12", null, false));
            for (int i = 0; i < 6; i++)
                state.FooterCells.Add(new HudRoundEndFooterCell("CELL" + i, (i + 1).ToString(), null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell(HudRoundEndState.GradeLabel, "D", null, true));
            VisorRoundEndPageModel page = Shown(state);
            float top = page.Y(VisorRoundEndPageModel.CellLabel(0));
            bool rows = page.PlainCells == 9 && Near(page.Y(VisorRoundEndPageModel.CellLabel(4)), top + VisorRoundEndTable.CellRowPitch)
                && Near(page.Y(VisorRoundEndPageModel.CellLabel(8)), top + 2f * VisorRoundEndTable.CellRowPitch)
                && Near(page.X(VisorRoundEndPageModel.CellLabel(5)), VisorRoundEndTable.CellX1)
                && Near(page.Rule(VisorRoundEndPageModel.CellsRule).Y, top - VisorRoundEndTable.CellLabelBelow + VisorRoundEndTable.CellRuleBelow + 2f * VisorRoundEndTable.CellRowPitch);
            bool texts = page.FullText(VisorRoundEndPageModel.CollectedGot) == "$366" && page.FullText(VisorRoundEndPageModel.CellValue(0)) == "NONE"
                && page.Warn(VisorRoundEndPageModel.CellValue(1)) && !page.Warn(VisorRoundEndPageModel.CellValue(2))
                && Near(page.X(VisorRoundEndPageModel.Outcome), VisorRoundEndTable.NameX) && page.Warn(VisorRoundEndPageModel.Outcome)
                && page.MarkShown(VisorRoundEndPageModel.OutcomeMark) && Overlap(page) == null;
            assert(rows && texts, $"RE-13: nine cells must take three rows (rows {rows}, texts {texts}, overlap {Overlap(page)}).");
        }

        // RE-14: the collected figures read in each form vanilla and the owners write, and the ticks light by share.
        private static void CollectedParsesAndLightsTicks(Action<bool, string> assert)
        {
            bool a = VisorRoundEndPageText.TryCollected("366/628", out string got, out string of, out float share) && got == "$366" && of == "/ $628";
            bool b = VisorRoundEndPageText.TryCollected("$1,366 / $2,000", out got, out of, out share) && got == "$1,366" && Math.Abs(share - 0.683f) < 0.001f;
            bool c = !VisorRoundEndPageText.TryCollected("lots", out _, out _, out _);
            bool lit = VisorRoundEndPageText.Lit(366f / 628f) == 6 && VisorRoundEndPageText.Lit(0.01f) == 1 && VisorRoundEndPageText.Lit(1f) == 10
                && VisorRoundEndPageText.Lit(0f) == 0;
            HudRoundEndState state = State(4, false);
            state.FooterCells.Clear();
            state.FooterCells.Add(new HudRoundEndFooterCell("SCRAP", "366/628", null, false));
            VisorRoundEndPageModel page = Shown(state);
            bool label = page.FullText(VisorRoundEndPageModel.CollectedLabel) == "COLLECTED" && page.FullText(VisorRoundEndPageModel.CollectedGot) == "$366"
                && page.FullText(VisorRoundEndPageModel.CollectedOf) == "/ $628" && page.PlainCells == 0;
            assert(a && b && c && lit && label,
                $"RE-14: the collected forms must parse, the ticks light by share and the row read COLLECTED whatever its cell's label ({page.FullText(VisorRoundEndPageModel.CollectedLabel)}).");
        }

        // RE-15: a name too long for its column is cut with the ellipsis before the status column.
        private static void NamesAreCutToTheirColumn(Action<bool, string> assert)
        {
            HudRoundEndState state = State(4, false);
            state.Rows[0].Name = "AVeryLongPlayerNameFromMoreCompany";
            VisorRoundEndPageModel page = Shown(state);
            int name = VisorRoundEndPageModel.CrewName(0);
            assert(page.FullText(name).EndsWith(VisorRoundEndPageText.Ellipsis, StringComparison.Ordinal)
                && page.X(name) + page.Width(name) <= VisorRoundEndTable.StatusX - VisorRoundEndTable.ColumnGap + 0.01f,
                $"RE-15: a long name must end in the ellipsis short of the status column ({page.FullText(name)}).");
        }

        // RE-16: the fit ladder: the first step whose foot along the bend holds at frame y 960 (every step before it passing
        // 960), no two texts overlapping, and the feet the pictures measured.
        private static void LadderChoosesTheFirstStepThatFits(Action<bool, string> assert)
        {
            // No picture foot is asserted: the pictures bend below the eye along the hotbar's arc, the code along the measured chin lip.
            // Four players with three notes each, a death's fines row and three cells: Open fits.
            Ladder(assert, "RE-16a", "4 rows x 3 notes, fines, three cells", 4, r => 3, true, true, -1, 0, 4);
            // Eight players with two or three notes, fines and three cells: one column passes 960; two columns fit.
            Ladder(assert, "RE-16b", "8 rows x 2-3 notes, fines, three cells", 8, r => r % 2 == 0 ? 3 : 2, true, true, -1, 2, 8);
            Ladder(assert, "RE-16c", "8 rows x 1 note", 8, r => 1, false, false, -1, -1, 8);
            Ladder(assert, "RE-16d", "8 rows x 3 notes", 8, r => 3, false, false, -1, -1, 8);
            // Sixteen players with one note and fines: two columns show all sixteen.
            Ladder(assert, "RE-16e", "16 rows x 1 note, fines", 16, r => 1, true, false, -1, 2, 16);
            Ladder(assert, "RE-16f", "24 rows x 1 note", 24, r => 1, false, false, -1, 4, -1);
            // Fifty players with one note and fines, the local player last: 26 rows, the local player's the last of them, +24 MORE.
            VisorRoundEndPageModel page = Ladder(assert, "RE-16g", "50 rows, local last", 50, r => 1, true, false, 49, 4, 26);
            assert(page.ShownRow(25) == 49 && page.HiddenRows == 24 && page.FullText(VisorRoundEndPageModel.CrewMore) == "+24 MORE"
                && page.FullText(VisorRoundEndPageModel.CrewNote(0, 0)) == "+1" && Near(page.X(VisorRoundEndPageModel.CrewMore), VisorRoundEndTable.NameX),
                $"RE-16h: fifty rows must show the local player's row and +24 MORE at the page's left (row {page.ShownRow(25)}, {page.FullText(VisorRoundEndPageModel.CrewMore)}).");
        }

        // RE-17: the stroke numbers convert the picture's widths (sqrt(0.9220 x 0.9846) = 0.95278) and the page draws them.
        private static void StrokeNumbersMatchThePicture(Action<bool, string> assert)
        {
            const float Scale = 0.95278f;
            bool table = Math.Abs(VisorRoundEndTable.RuleWidth * Scale - 1.6f) < 0.005f && VisorRoundEndTable.RingWidth == VisorRoundEndTable.RuleWidth
                && VisorRoundEndTable.RuleLevel == 0.5f && VisorRoundEndTable.RingLevel == 0.8f;

            VisorRoundEndPageModel page = Shown(State(4, false));
            VisorRoundEndRule rule = page.Rule(VisorRoundEndPageModel.HeadRule);
            VisorRoundEndStrip ring = page.Strip(VisorRoundEndPageModel.Ring0);
            bool drawn = rule.Width == VisorRoundEndTable.RuleWidth && rule.Level == 0.5f
                && ring.Width == VisorRoundEndTable.RingWidth && ring.Count == VisorRoundEndTable.RingPoints && ring.Closed
                && page.Point(ring.First).Level == VisorRoundEndTable.RingLevel;
            assert(table && drawn, $"RE-17: stroke numbers (table {table}, drawn {drawn}).");
        }

        // RE-18: a printed page steps without allocating, and the same fields handed again allocate nothing.
        private static void SteadyPageAllocatesNothing(Action<bool, string> assert)
        {
            HudRoundEndState state = State(4, true);
            state.FinesLine = "2 casualties: -20%\n(1 bodies recovered)";
            state.FinesTotal = "DUE: $86";
            VisorRoundEndPageModel page = Shown(state);
            float now = 5f;
            for (int i = 0; i < 10; i++)
            {
                now += 1f / 60f;
                page.Step(now, true, false, true);
            }

            page.SetReport(state);
            page.SetXp(state);
            page.SetFines(state);
            page.SetRowNotes(0, state.Rows[0].Notes);
            int version = page.Version;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                now += 1f / 60f;
                page.Step(now, true, false, true);
            }

            page.SetReport(state);
            page.SetXp(state);
            page.SetFines(state);
            page.SetRowNotes(0, state.Rows[0].Notes);
            page.Step(now + 1f / 60f, true, false, true);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(allocated == 0 && page.Version == version,
                $"RE-18: a steady page and the same fields again must allocate nothing (allocated {allocated} bytes).");
        }

        // RE-20: the XP gauge on its table (flat frame px, the bar's points bent onto the glass as the page stores them): each
        // text's place, cap, letter gap and level, and the bar's 15 segments from 200 right of the page's left to its right, 6
        // apart, top 672, 20 tall: a lit share a band from the segment's left at 1.0, as wide as the bar is tall along it or as
        // wide as the share upright when narrower; the rest of a segment its closed outline of 1.7 inset by half that, at 0.45.
        private static void XpGaugeTakesItsPlaces(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = XpShown(Levelled(2, 66, 150, 96), 5);
            float left = VisorRoundEndTable.Left, right = VisorRoundEndTable.Right, bar = left + 200f;
            float label = right - page.Width(TokenLabel);
            string bad = null;
            Slot(page, XpLabel, "RANK", left, 640f, 28f, 4f, 0.75f, ref bad);
            Slot(page, XpLevel, "02", left - 4f, 764f, 104f, 0f, 1f, ref bad);
            Slot(page, XpRank, "EMPLOYEE", bar, 652f, 34f, 2f, 1f, ref bad);
            Slot(page, XpCounter, "66 / 150 XP", bar, 735f, 30f, 1f, 0.75f, ref bad);
            Slot(page, XpGain, "+96 XP", right - page.Width(XpGain), 735f, 30f, 0f, 1f, ref bad);
            Slot(page, TokenLabel, "TOKENS GRANTED", label, 800f, 28f, 3f, 0.75f, ref bad);
            Slot(page, TokenCount, "+5", label - 18f - page.Width(TokenCount), 800f, 52f, 0f, 1f, ref bad);

            float width = (right - bar - 6f * 14f) / 15f;
            for (int i = 0; i < 15 && bad == null; i++)
            {
                float x0 = bar + i * (width + 6f), share = Math.Min(1f, Math.Max(0f, 0.3f * 15f - i));
                bool lit = share > 0f, rest = share < 1f;
                VisorRoundEndStrip fill = page.Strip(BarFill0 + i), outline = page.Strip(BarOutline0 + i);
                if (page.StripShown(BarFill0 + i) != lit || page.StripShown(BarOutline0 + i) != rest)
                    bad = $"segment {i} shown (lit {page.StripShown(BarFill0 + i)}, outline {page.StripShown(BarOutline0 + i)})";
                else if (lit && !Band(page, fill, x0 + 10f, 682f, x0 + width * share - 10f, 682f, 20f))
                    bad = $"segment {i} band";
                else if (rest && !(outline.Count == 4 && outline.Closed && outline.Width == 1.7f
                    && Point(page, outline.First, x0 + 0.85f, 672.85f, 0.45f) && Point(page, outline.First + 2, x0 + width - 0.85f, 691.15f, 0.45f)))
                    bad = $"segment {i} outline";
            }

            // A lit share narrower than the bar is tall stands upright, as wide as the share.
            HudRoundEndState narrow = Levelled(2, 66, 150, 96);
            narrow.RankFill = 4.2f / 15f;
            VisorRoundEndPageModel thin = XpShown(narrow, 0);
            float x4 = bar + 4f * (width + 6f), w4 = width * 0.2f;
            bool upright = thin.StripShown(BarFill0 + 4) && thin.StripShown(BarOutline0 + 4)
                && Band(thin, thin.Strip(BarFill0 + 4), x4 + w4 * 0.5f, 672f + w4 * 0.5f, x4 + w4 * 0.5f, 692f - w4 * 0.5f, w4);
            assert(bad == null && upright && Math.Abs(width - VisorRoundEndTable.BarSegmentWidth) < 0.001f,
                $"RE-20: the XP gauge must take its table's places ({bad ?? "texts and bar"}, narrow share upright {upright}).");
        }

        // RE-21: the XP gauge stays out of the report's flow: the ladder step, the rows shown, the foot and every report and
        // fines text are the same with the XP fields set and empty, for 4 players with 3 notes, fines and three cells and for
        // 8 players; no row goes for the gauge.
        private static void XpGaugeStaysOutOfTheFlow(Action<bool, string> assert)
        {
            SameFlow(assert, "RE-21a", "4 rows x 3 notes, fines, three cells", 4, 3, true, true);
            SameFlow(assert, "RE-21b", "8 rows x 1 note", 8, 1, false, false);
        }

        // RE-22: the XP gauge's beat: absent while the report shows or fades, in on the step the report has gone with the XP
        // stock page showing (typed in reading order over 0.4 s, the bar's bands and outlines from its first frame), out 0.4 s
        // after its stock page goes, and gone at once, nothing left drawn, when the fines or a report block appears over it.
        private static void XpGaugeFollowsTheReport(Action<bool, string> assert)
        {
            HudRoundEndState state = Levelled(2, 66, 150, 96);
            VisorRoundEndPageModel page = Page();
            page.SetReport(state);
            page.SetXp(state);
            page.Arm(ReportPanel, false);
            page.Arm(XpPanel, false);
            page.Step(0f, true, false, false);
            page.Step(1.3f, true, false, true);
            bool waits = !page.Shows(XpPanel);
            page.Step(8.6f, false, false, true);
            page.Step(8.9f, false, false, true);
            waits &= !page.Shows(XpPanel) && page.Shows(ReportPanel) && page.BlockAlpha(XpPanel) == 0f;

            float t = 8.6f + VisorRoundEndTable.LeaveSeconds + 0.01f;
            page.Step(t, false, false, true);
            bool arrives = !page.Shows(ReportPanel) && page.Shows(XpPanel) && page.BlockAlpha(XpPanel) == 1f
                && page.Text(XpLabel).Length == 0 && page.StripShown(BarFill0) && page.StripShown(BarOutline0 + 14);
            page.Step(t + 0.2f, false, false, true);
            bool typing = page.Text(XpRank) == "EMPLOYEE" && page.Text(XpCounter).Length > 0 && page.Text(XpGain).Length == 0;
            page.Step(t + 0.45f, false, false, true);
            bool whole = Texts(page) == "RANK|02|EMPLOYEE|66 / 150 XP|+96 XP||";

            page.Step(t + 1f, false, false, false);
            page.Step(t + 1.2f, false, false, false);
            float fading = page.BlockAlpha(XpPanel);
            page.Step(t + 1.41f, false, false, false);
            bool leaves = Math.Abs(fading - 0.5f) < 0.02f && !page.Shows(XpPanel) && page.BlockAlpha(XpPanel) == 0f && !page.Present;

            HudRoundEndState fined = Levelled(2, 66, 150, 96);
            fined.FinesLine = "2 casualties: -20%\n(1 bodies recovered)";
            VisorRoundEndPageModel fines = XpShown(fined, 5);
            fines.SetFines(fined);
            fines.Arm(FinesPanel, false);
            fines.Step(6f, false, true, true);
            VisorRoundEndPageModel report = XpShown(state, 5);
            report.SetReport(state);
            report.Arm(ReportPanel, false);
            report.Step(6f, true, false, true);
            bool ends = fines.Shows(FinesPanel) && Ended(fines) && report.Shows(ReportPanel) && Ended(report);
            assert(waits && arrives && typing && whole && leaves && ends,
                $"RE-22: the XP gauge must follow the report (waits {waits}, arrives {arrives}, typing {typing}, whole {whole}, fade {fading}, ends {ends}).");
        }

        // RE-23: the token line: none at 0; +5 TOKENS GRANTED and +1 TOKEN GRANTED while the gauge shows, typed over 0.3 s from
        // the step tokens arrive and gone again at 0; never printed while the gauge waits; the count read off the strip's text.
        private static void TokenLineShowsGrantedTokens(Action<bool, string> assert)
        {
            HudRoundEndState state = Levelled(2, 66, 150, 96);
            VisorRoundEndPageModel none = XpShown(state, 0);
            bool zero = none.FullText(TokenCount).Length == 0 && none.FullText(TokenLabel).Length == 0;
            VisorRoundEndPageModel five = XpShown(state, 5);
            VisorRoundEndPageModel one = XpShown(state, 1);
            bool shown = five.Text(TokenCount) == "+5" && five.Text(TokenLabel) == "TOKENS GRANTED"
                && one.Text(TokenCount) == "+1" && one.Text(TokenLabel) == "TOKEN GRANTED";

            none.SetTokens(3);
            none.Step(6f, false, false, true);
            bool arriving = none.Printed(TokenCount) == 0 && none.FullText(TokenCount) == "+3";
            none.Step(6.15f, false, false, true);
            arriving &= none.Text(TokenCount) == "+3" && none.Text(TokenLabel) == "TOKENS";
            none.Step(6.3f, false, false, true);
            arriving &= none.Text(TokenLabel) == "TOKENS GRANTED";
            five.SetTokens(0);
            five.Step(6f, false, false, true);
            bool gone = five.FullText(TokenCount).Length == 0 && five.Printed(TokenLabel) == 0;

            VisorRoundEndPageModel waiting = Page();
            waiting.SetReport(state);
            waiting.SetXp(state);
            waiting.SetTokens(5);
            waiting.Arm(ReportPanel, true);
            waiting.Arm(XpPanel, true);
            waiting.Step(5f, true, false, true);
            bool held = !waiting.Shows(XpPanel) && waiting.Printed(TokenCount) == 0 && waiting.Printed(TokenLabel) == 0;

            bool parsed = VisorRoundEndPageText.Tokens("<color=#ffff00>5 TOKENS GRANTED</color>") == 5
                && VisorRoundEndPageText.Tokens("1 TOKEN GRANTED") == 1 && VisorRoundEndPageText.Tokens("<color=#ffff00>12 TOKENS GRANTED</color>") == 12
                && VisorRoundEndPageText.Tokens(null) == 0 && VisorRoundEndPageText.Tokens(string.Empty) == 0
                && VisorRoundEndPageText.Tokens("<color=#ffff00>") == 0;
            assert(zero && shown && arriving && gone && held && parsed,
                $"RE-23: the token line (none at 0 {zero}, shown {shown}, typed on arrival {arriving}, gone at 0 {gone}, held while waiting {held}, parsed {parsed}).");
        }

        // RE-24: a level-up while the gauge shows: the number and the rank follow at once and re-type over 0.25 s, the number
        // first, restarting at a second crossing in the same fill; with no number known a new rank name re-types and a rank
        // whose colour tag alone changes re-types nothing; the bar follows the meter; the same level again re-types nothing; no
        // text reads RANK UP.
        private static void LevelUpRetypesTheNumberAndRank(Action<bool, string> assert)
        {
            HudRoundEndState state = Levelled(2, 135, 150, 96);
            state.RankFill = 0.9f;
            VisorRoundEndPageModel page = XpShown(state, 0);
            state.RankLevel = 3;
            state.RankLevelXp = 15;
            state.RankLevelSpan = 200;
            state.RankFill = 0.1f;
            state.RankLabel = "Boss";
            page.SetXp(state);
            page.Step(6f, false, false, true);
            bool once = page.Text(XpLevel).Length == 0 && page.Text(XpRank).Length == 0 && page.Text(XpCounter) == "15 / 200 XP"
                && page.StripShown(BarFill0 + 1) && !page.StripShown(BarFill0 + 2) && page.StripShown(BarOutline0 + 2);
            page.Step(6.1f, false, false, true);
            once &= page.Text(XpLevel) == "03" && page.Text(XpRank).Length == 0;
            page.Step(6.25f, false, false, true);
            once &= page.Text(XpLevel) == "03" && page.Text(XpRank) == "BOSS";

            state.RankLevel = 4;
            page.SetXp(state);
            page.Step(6.4f, false, false, true);
            state.RankLevel = 5;
            page.SetXp(state);
            page.Step(6.5f, false, false, true);
            bool twice = page.Text(XpLevel).Length == 0 && page.FullText(XpLevel) == "05";
            page.Step(6.75f, false, false, true);
            twice &= page.Text(XpLevel) == "05" && page.Text(XpRank) == "BOSS";
            state.RankFill = 0.5f;
            state.RankLevelXp = 100;
            page.SetXp(state);
            page.Step(6.8f, false, false, true);
            bool same = page.Text(XpLevel) == "05" && page.Text(XpRank) == "BOSS" && page.StripShown(BarFill0 + 7);

            HudRoundEndState plain = State(4, false);
            VisorRoundEndPageModel named = XpShown(plain, 0);
            plain.RankLabel = "Boss";
            named.SetXp(plain);
            named.Step(6f, false, false, true);
            bool name = named.Text(XpRank).Length == 0 && named.FullText(XpLevel).Length == 0;
            named.Step(6.25f, false, false, true);
            name &= named.Text(XpRank) == "BOSS";

            HudRoundEndState tinted = State(4, false);
            tinted.RankLabel = "<color=#6969ff>Boss</color>";
            VisorRoundEndPageModel colour = XpShown(tinted, 0);
            tinted.RankLabel = "<color=#ffff00>Boss</color>";
            colour.SetXp(tinted);
            colour.Step(6f, false, false, true);
            bool tint = colour.Text(XpRank) == "BOSS";
            tinted.RankLabel = "<color=#ffff00>Leader</color>";
            colour.SetXp(tinted);
            colour.Step(6.1f, false, false, true);
            tint &= colour.Text(XpRank).Length == 0 && colour.FullText(XpRank) == "LEADER";
            colour.Step(6.35f, false, false, true);
            tint &= colour.Text(XpRank) == "LEADER";

            bool rankUp = false;
            for (int s = 0; s < page.LabelCount; s++)
                rankUp |= page.FullText(s).Contains("RANK UP");
            for (int s = 0; s < named.LabelCount; s++)
                rankUp |= named.FullText(s).Contains("RANK UP");
            assert(once && twice && same && name && tint && !rankUp,
                $"RE-24: a level-up must re-type the number and rank (once {once}, twice {twice}, same level {same}, name alone {name}, colour alone {tint}, RANK UP {rankUp}).");
        }

        // RE-25: each provider's case gives exactly its texts, never an invented number: a new Y4NGZUpgrades the whole gauge;
        // an older one no number and its stock total; vanilla no number, its EXP counter and the gain in EXP, a loss signed;
        // a level without a span its number over the stock total; an empty counter nothing.
        private static void XpGaugeShowsEachProvidersTexts(Action<bool, string> assert)
        {
            HudRoundEndState current = Levelled(2, 66, 150, 96);
            current.RankValue = "216 XP";
            string full = Texts(XpShown(current, 5));
            HudRoundEndState older = State(4, false);
            older.RankValue = "<color=#ffff00>216 XP</color>";
            older.RankGain = 96;
            string old = Texts(XpShown(older, 2));
            HudRoundEndState vanilla = State(4, false);
            string stock = Texts(XpShown(vanilla, 0));
            vanilla.RankGain = -8;
            string loss = Texts(XpShown(vanilla, 0));
            HudRoundEndState spanless = Levelled(3, 66, 0, 0);
            spanless.RankValue = "216 XP";
            string unspanned = Texts(XpShown(spanless, 0));
            HudRoundEndState empty = State(4, false);
            empty.RankValue = string.Empty;
            empty.RankGain = 0;
            string none = Texts(XpShown(empty, 0));
            assert(full == "RANK|02|EMPLOYEE|66 / 150 XP|+96 XP|+5|TOKENS GRANTED" && old == "||EMPLOYEE|216 XP|+96 XP|+2|TOKENS GRANTED"
                && stock == "||EMPLOYEE|124 EXP|+14 EXP||" && loss == "||EMPLOYEE|124 EXP|-8 EXP||"
                && unspanned == "RANK|03|EMPLOYEE|216 XP|||" && none == "||EMPLOYEE||||",
                $"RE-25: each provider's texts ({full} / {old} / {stock} / {loss} / {unspanned} / {none}).");
        }

        // RE-26: the gauge through a fill allocates nothing per frame: the meter and the level's XP changing every frame, and
        // separately the stock counter text changing through pre-built strings.
        private static void XpFillAllocatesNothing(Action<bool, string> assert)
        {
            HudRoundEndState state = Levelled(2, 0, 150, 96);
            VisorRoundEndPageModel page = XpShown(state, 5);
            long levelled = Fill(page, state, null);

            HudRoundEndState stock = State(4, false);
            VisorRoundEndPageModel plain = XpShown(stock, 0);
            var values = new string[200];
            for (int i = 0; i < values.Length; i++)
                values[i] = "<color=#ffff00>" + (100 + i) + " EXP</color>";
            long counted = Fill(plain, stock, values);
            assert(levelled == 0 && counted == 0 && page.FullText(XpCounter) == "149 / 150 XP" && plain.FullText(XpCounter) == "299 EXP"
                && page.StripShown(BarFill0 + 14) && page.StripShown(BarOutline0 + 14),
                $"RE-26: a fill must allocate nothing per frame (level counter {levelled} bytes, stock counter {counted} bytes).");
        }

        // RE-27: the round's end empties the gauge in the call (no text, bar, token or value of the last round) and the next
        // round's gauge shows only its own fields.
        private static void XpGaugeForgetsTheLastRound(Action<bool, string> assert)
        {
            VisorRoundEndPageModel page = XpShown(Levelled(2, 66, 150, 96), 5);
            page.EndAtOnce();
            bool empty = Ended(page) && !page.Running && page.CounterLength == 0 && Texts(page) == "||||||";
            for (int i = 0; i < XpSlots.Length; i++)
                empty &= page.FullText(XpSlots[i]).Length == 0;

            HudRoundEndState next = State(4, false);
            next.RankValue = "50 EXP";
            next.RankGain = 0;
            next.RankFill = 0f;
            page.SetXp(next);
            page.Arm(XpPanel, false);
            page.Step(7f, false, false, true);
            page.Step(7.5f, false, false, true);
            bool fresh = Texts(page) == "||EMPLOYEE|50 EXP|||" && !page.StripShown(BarFill0) && page.StripShown(BarOutline0);
            assert(empty && fresh, $"RE-27: the round's end must empty the gauge (empty {empty}, next round {Texts(page)}).");
        }

        // Two pages of the same crew, one with the XP fields set and tokens, one with neither: the report's flow must match.
        private static void SameFlow(Action<bool, string> assert, string id, string name, int rows, int notes, bool lost, bool cells)
        {
            VisorRoundEndPageModel bare = Crew(rows, r => notes, lost, cells, -1, null, 0);
            VisorRoundEndPageModel full = Crew(rows, r => notes, lost, cells, -1, Levelled(31, 66, 150, 96), 5);
            string moved = null;
            for (int s = 0; s < bare.LabelCount && moved == null; s++)
            {
                if (VisorRoundEndPageModel.Block(s) != XpPanel
                    && (bare.X(s) != full.X(s) || bare.Y(s) != full.Y(s) || bare.FullText(s) != full.FullText(s) || bare.Printed(s) != full.Printed(s)))
                    moved = bare.FullText(s);
            }

            assert(bare.LadderStep == full.LadderStep && bare.ShownRows == rows && full.ShownRows == rows && bare.Foot == full.Foot
                && moved == null && full.FullText(XpLevel) == "31",
                $"{id}: {name} must lay out the same with the XP set (step {bare.LadderStep}/{full.LadderStep}, rows {bare.ShownRows}/{full.ShownRows}, moved {moved}).");
        }

        // Steps the shown gauge through 100 warm-up frames and 100 measured ones, the meter and the counter changing every
        // frame (the level's XP, or values' stock text when given); the bytes the measured frames allocated.
        private static long Fill(VisorRoundEndPageModel page, HudRoundEndState state, string[] values)
        {
            float now = 5f;
            long before = 0;
            for (int i = 0; i < 200; i++)
            {
                if (i == 100)
                    before = GC.GetAllocatedBytesForCurrentThread();
                state.RankFill = i / 200f;
                if (values != null)
                    state.RankValue = values[i];
                else
                    state.RankLevelXp = i * 3 / 4;
                page.SetXp(state);
                now += 1f / 60f;
                page.Step(now, false, false, true);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // True when the XP gauge went in the call: not shown, alpha 0, nothing printed, no bar segment shown.
        private static bool Ended(VisorRoundEndPageModel page)
        {
            bool ended = !page.Shows(XpPanel) && page.BlockAlpha(XpPanel) == 0f;
            for (int i = 0; i < XpSlots.Length; i++)
                ended &= page.Printed(XpSlots[i]) == 0;
            for (int s = BarFill0; s < VisorRoundEndPageModel.StripCount; s++)
                ended &= !page.StripShown(s);
            return ended;
        }

        // Notes in bad the first way slot misses its text (printed whole), place, cap, letter gap or level.
        private static void Slot(VisorRoundEndPageModel page, int slot, string text, float x, float y, float cap, float gap, float level, ref string bad)
        {
            if (bad == null && !(page.FullText(slot) == text && page.Text(slot) == text && Near(page.X(slot), x) && Near(page.Y(slot), y)
                && page.Cap(slot) == cap && page.Spacing(slot) == gap && page.Level(slot) == level))
            {
                bad = $"{page.FullText(slot)} at ({page.X(slot)}, {page.Y(slot)}) cap {page.Cap(slot)} gap {page.Spacing(slot)} level {page.Level(slot)}";
            }
        }

        // A lit band: two open points at 1.0 from (x0, y0) to (x1, y1), width wide.
        private static bool Band(VisorRoundEndPageModel page, VisorRoundEndStrip strip, float x0, float y0, float x1, float y1, float width) =>
            strip.Count == 2 && !strip.Closed && Math.Abs(strip.Width - width) < 0.001f
            && Point(page, strip.First, x0, y0, 1f) && Point(page, strip.First + 1, x1, y1, 1f);

        // A point at flat (x, y) bent onto the glass, at level.
        private static bool Point(VisorRoundEndPageModel page, int index, float x, float y, float level)
        {
            VisorRoundEndPoint point = page.Point(index);
            return Math.Abs(point.X - x) < 0.01f && Math.Abs(point.Y - VisorGlassBend.Y(x, y)) < 0.01f && point.Level == level;
        }

        // A ladder case: rows with notes(r) notes each, the second row dead when lost (the fines row), three plain cells when
        // cells; the chosen step must be the first whose foot holds (every earlier one past the limit); step and shown are
        // the expectations (-1: not asserted).
        private static VisorRoundEndPageModel Ladder(Action<bool, string> assert, string id, string name, int rows, Func<int, int> notes, bool lost,
            bool cells, int local, int step, int shown)
        {
            VisorRoundEndPageModel page = Crew(rows, notes, lost, cells, local, State(0, false), 0);
            int chosen = page.LadderStep;
            bool first = page.LadderFoot(chosen) <= VisorRoundEndTable.FootLimit;
            for (int s = 0; s < chosen; s++)
                first &= page.LadderFoot(s) > VisorRoundEndTable.FootLimit;
            string overlap = Overlap(page);
            assert((step < 0 || chosen == step) && (shown < 0 || page.ShownRows == shown) && first && page.Foot <= VisorRoundEndTable.FootLimit
                && page.ShownRows + page.HiddenRows == rows && overlap == null,
                $"{id}: {name} must take step {step} with {shown} rows (step {chosen}, rows {page.ShownRows}, foot {page.Foot}, overlap {overlap}).");
            return page;
        }

        // A crew's page: rows with notes(r) notes each, the second row dead when lost (the fines row), three plain cells when
        // cells, the local player's slot local; the XP fed xp (null: none) and tokens; the report and XP attached late and
        // stepped once, so the report shows printed and the XP waits.
        private static VisorRoundEndPageModel Crew(int rows, Func<int, int> notes, bool lost, bool cells, int local, HudRoundEndState xp, int tokens)
        {
            HudRoundEndState state = State(0, false);
            if (cells)
            {
                state.FooterCells.Insert(1, new HudRoundEndFooterCell("CONTRACT", "Retrieval", null, false));
                state.FooterCells.Insert(2, new HudRoundEndFooterCell("RESULT", "Success", null, false));
                state.FooterCells.Insert(3, new HudRoundEndFooterCell("BONUS", "$40", null, false));
            }

            VisorRoundEndPageModel page = Page();
            page.SetReport(state);
            page.SetRowCount(rows);
            for (int r = 0; r < rows; r++)
            {
                string text = "Notes: \n";
                for (int k = 0; k < notes(r); k++)
                    text += "* Survived the shift: " + (k + 27) + " XP\n";
                page.SetRow(r, r, "PLAYER" + (r + 1), lost && r == 1 ? HudRoundEndState.StateDead : HudRoundEndState.StateAlive, text);
            }

            page.SetLocalSlot(local);
            page.SetXp(xp);
            page.SetTokens(tokens);
            page.Arm(ReportPanel, true);
            page.Arm(XpPanel, true);
            page.Step(5f, true, false, true);
            return page;
        }

        // The picture's report: rows of one note each (rows 3 and 4 deceased and missing when lost), COLLECTED 366 / 628,
        // grade B, the rank Employee at 124 EXP, 30% of the way, 14 gained.
        private static HudRoundEndState State(int rows, bool lost)
        {
            var state = new HudRoundEndState { RowCount = rows };
            for (int r = 0; r < rows; r++)
            {
                HudRoundEndRow row = state.Rows[r];
                row.Slot = r;
                row.Name = Names[r];
                row.Notes = "Notes: \n* " + FirstNotes[r] + "\n";
                row.StateName = lost && r == 2 ? HudRoundEndState.StateDead : lost && r == 3 ? HudRoundEndState.StateMissing : HudRoundEndState.StateAlive;
            }

            state.FooterCells.Add(new HudRoundEndFooterCell("COLLECTED", "366 / 628", null, false));
            state.FooterCells.Add(new HudRoundEndFooterCell(HudRoundEndState.GradeLabel, "B", null, true));
            state.Grade = "B";
            state.RankLabel = "Employee";
            state.RankValue = "124 EXP";
            state.RankFill = 0.3f;
            state.RankGain = 14;
            return state;
        }

        private static VisorRoundEndPageModel Page()
        {
            var page = new VisorRoundEndPageModel();
            page.SetAdvance(Advance);
            return page;
        }

        // The picture's state with Y4NGZUpgrades' level: level, its XP of span, and the gain.
        private static HudRoundEndState Levelled(int level, int xp, int span, int gain)
        {
            HudRoundEndState state = State(4, false);
            state.RankLevel = level;
            state.RankLevelXp = xp;
            state.RankLevelSpan = span;
            state.RankGain = gain;
            return state;
        }

        // The XP gauge alone, fed state and tokens and attached late, so it shows printed.
        private static VisorRoundEndPageModel XpShown(HudRoundEndState state, int tokens)
        {
            VisorRoundEndPageModel page = Page();
            page.SetXp(state);
            page.SetTokens(tokens);
            page.Arm(XpPanel, true);
            page.Step(5f, false, false, true);
            return page;
        }

        // The gauge's printed texts in reading order, joined by |.
        private static string Texts(VisorRoundEndPageModel page) => string.Join("|", Array.ConvertAll(XpSlots, page.Text));

        // The report and XP blocks of a state, attached late: the report shows printed and the XP waits for it.
        private static VisorRoundEndPageModel Shown(HudRoundEndState state)
        {
            VisorRoundEndPageModel page = Page();
            page.SetReport(state);
            page.SetXp(state);
            page.SetFines(state);
            page.Arm(ReportPanel, true);
            page.Arm(XpPanel, true);
            page.Step(5f, true, false, true);
            return page;
        }

        // The first two texts whose flat boxes (start to width, cap above the baseline) overlap; null when none do. The XP
        // gauge never shows with the report or the fines, so its texts are compared only with each other.
        private static string Overlap(VisorRoundEndPageModel page)
        {
            for (int a = 0; a < page.LabelCount; a++)
            {
                if (page.FullText(a).Length == 0)
                    continue;
                bool gauge = VisorRoundEndPageModel.Block(a) == XpPanel;
                for (int b = a + 1; b < page.LabelCount; b++)
                {
                    if (page.FullText(b).Length == 0 || (VisorRoundEndPageModel.Block(b) == XpPanel) != gauge)
                        continue;
                    bool x = page.X(a) < page.X(b) + page.Width(b) - Px && page.X(b) < page.X(a) + page.Width(a) - Px;
                    bool y = page.Y(a) - page.Cap(a) < page.Y(b) - Px && page.Y(b) - page.Cap(b) < page.Y(a) - Px;
                    if (x && y)
                        return page.FullText(a) + " / " + page.FullText(b);
                }
            }

            return null;
        }

        private static float Design(float y) => (y - 12.5f) / 0.9846f;

        private static bool Near(float a, float b) => Math.Abs(a - b) < Px;
    }
}
