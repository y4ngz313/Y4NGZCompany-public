using System;
using System.Collections.Generic;
using System.Reflection;
using Y4NGZCompany.Contracts._Shared;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using Y4NGZCore.Modules.Quota;
using static Checks;

namespace PerformanceReportRegression
{
    internal static partial class Program
    {
        private static int Main()
        {
            HazardPayRows.Run();
            PreservesQuietPlayerGap();
            ExpandsForLargePlayerIndex();
            IgnoresInvalidPlayerIndex();
            StripsHeaderOnlySlots();
            XpHandoffQueuesTheUpgradesCallWhileTheReportIsActive();
            XpHandoffMarksReadyThenInvokesInTheSameTickAfterClose();
            XpHandoffNeverInvokesWhileTheHoldIsTrue();
            XpHandoffLogsAThrowingPresentationOnceAndReleasesTheHold();
            XpHandoffStillRunsVanillaLevelUpAfterTheReportWithoutUpgrades();
            XpHandoffDefersTheFinesPanelUntilTheXpWindowCloses();
            XpHandoffLeavesAVanillaFinesPanelAloneWithoutAReport();
            XpHandoffRunsTheQueuedCallWhenTheReportApplyAborts();
            AcceptsExternalPlayerNoteContributions();
            WritesOneLinePerActOnTheReport();
            SpeaksActLinesAsWhatThePlayerDid();
            DecoratesNoteLinesWithCrossPluginXpAmounts();
            AllotsKindOnlySideObjectiveXpToOneLinePerPlayer();
            KeepsItemSalesPercentagesWideEnough();
            KeepsLedgerLayoutTunableInOnePlace();
            RendersNotesAtTheLargerSizeWithASafeBullet();
            ListsTheThreeLargestSourcesAsXpLines();
            LeadsADeadPlayersNotesWithTheCauseOfDeath();
            ReadsCoronersCauseAndJokeInAnyLanguage();
            ComposesARemoteSlotLikeTheLocalOne();
            KeepsTheCauseFirstWhenTheLedgerArrivesLate();
            WritesNothingForAZeroSourceLedgerUnlessThePlayerDied();
            WritesTheActLineWhenTheSlotHasNoLedger();
            OrdersSourcesByAmountAndCapsTheNotesAtThreeLines();
            DropsTrailingXpLinesWhenTheFactWrapsPastTheSlot();
            ShortensSourceLabelsOnlyAtWordBoundaries();
            HoldsTheHeaderAndThreeLinesInTheVanillaSlot();
            ReclaimsTheNoteRectWithoutReachingIntoTheNextSlot();
            ReadsAsOneFamilyOfCellsInsideTheVanillaPanel();
            SizesTheRowToTheDrawnVanillaPanel();
            KeepsCellsInsideThePlateAndNothingVanillaOverThem();
            SpansTheBottomRowAtEveryCellCount();
            LinesTheRowUpWithTheVanillaGrid();
            PreservesTheQuotaOnRenderTruthTable();
            GatesTheWholeReportOnQuotaOffReceipts();
            KeepsTheHostAndDecodedClientRenderVerdictsInSync();
            KeepsCellsInsideTheViewportAtReferenceResolutions();
            RoundTripsEveryRoundEndReportField();
            FitsTheWorstCaseRoundEndReportInTheWriter();
            ParsesTheRoundEndReportTailFromOlderAndNewerHosts();
            RoundTripsEveryReceiptKindStatusAndDirection();
            ReadsAMalformedReceiptsBlockAsNoReceipts();
            SendsReceiptLabelsAsShortAscii();
            GradesTheRoundFromScrapCasualtiesContractAndObjectives();
            CountsOptionalObjectivesInTheFooterAndTheGrade();
            ListsFooterLinesObjectiveFirstThenReceipts();
            ListsReceiptsInTheFooterInPlanOrder();
            RendersWithQuotaOffOnlyForANonQuotaReceipt();
            StacksFooterLinesUnderTheCellsWithoutMovingThem();
            FitsEveryHeadingInItsVanillaGridCell();
            StatesTheContractDeathsAndQuotaCells();
            PreviewSampleCoversEveryLayoutCase();
            PreviewEightRowsFillEverySlotOnce();
            PreviewLedgerIsHandedBackUntouched();
            PullsNoteLabelsBackOnlyPastTheLimit();
            PrewarmsReportSpritesBeforeTheRoundEnd();
            ReportTimingLinesPrintByCostAndSwitch();
            TearsDownAReportItsRetryAbandonedAtDisconnect();
            QuotaYieldRows.Run();
            DaysLeftPopupRows.Run();
            Console.WriteLine("Performance report regression tests passed.");
            return 0;
        }

        // The cells span the row at any cell count, on any panel, and every cell, GRADE
        // included, is the same width: a width taken from the row HEIGHT would leave a short row as
        // a small block floating in the middle of the report, and More Company's ~2.5x wider panel
        // would strand the cells in the centre of a very wide row.
        private static void SpansTheBottomRowAtEveryCellCount()
        {
            ReportCellLayoutTuning tuning = ReportLayout.CellLayout;

            // A vanilla report panel at 16:9, and the same band plate under More Company's
            // wider panel (the row is clamped to RowWidthMax there).
            foreach (int cells in new[] { 4, 5, 6 })
            {
                AssertCellsSpanTheRow(tuning, "16:9 panel", 702f, 68f, cells);
                AssertCellsSpanTheRow(tuning, "21:9 / More Company panel", 1200f, 68f, cells);
                // A row far wider than it is deep for its cell count: the cells stay full
                // width and the aspect caps their height instead of stretching them.
                AssertCellsSpanTheRow(tuning, "narrow tall band", 320f, 110f, cells);
            }

            // The height the placement asks for is the height at which the cells are at their
            // natural aspect, and fewer cells want a taller row because each one is wider.
            float sixWants = PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 6);
            float fiveWants = PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 5);
            Assert(sixWants > 0f && fiveWants > sixWants,
                $"A five-cell row wants a taller row than a six-cell one ({fiveWants:0.0} vs {sixWants:0.0}).");
            Assert(PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 0) == 0f,
                "With no cells the solver must hand the row height decision back to the caller.");
        }

        // The row is clamped to the camera viewport less RowScreenMargin at both
        // edges. Viewport widths are in Systems/UI/Canvas/EndgameStats/Text units: 902.5 is
        // the 2560x1440 dump (Player.log); 888.9 is the 1920x1080 counterpart.
        private static void KeepsCellsInsideTheViewportAtReferenceResolutions()
        {
            ReportCellLayoutTuning tuning = ReportLayout.CellLayout;
            float rowWidthMin = ReportLayout.RowWidthMin;
            float rowWidthMax = ReportLayout.RowWidthMax;
            float margin = ReportLayout.RowScreenMargin;

            foreach ((string resolutionLabel, float viewportWidth) in new[] { ("2560x1440", 902.5f), ("1920x1080", 888.9f) })
            {
                float viewportMinX = -viewportWidth * 0.5f;
                float viewportMaxX = viewportWidth * 0.5f;
                float innerMinX = viewportMinX + margin;
                float innerMaxX = viewportMaxX - margin;
                // More Company's drawn plate is wider than the viewport (fullPanel -503.5..518.1).
                float measuredWidth = viewportWidth + 320f;
                bool fitted = PerformanceReportCellLayout.TryFitRowToViewport(
                    -measuredWidth * 0.5f,
                    measuredWidth * 0.5f,
                    innerMinX,
                    innerMaxX,
                    rowWidthMin,
                    rowWidthMax,
                    out ReportRowPlacement placement);

                Assert(fitted, $"{resolutionLabel}: the measured row must fit a non-empty viewport.");
                Assert(Math.Abs(placement.Width - (viewportWidth - 2f * margin)) < 0.001f,
                    $"{resolutionLabel}: a plate wider than the viewport must give a row of viewport - 2*margin, got {placement.Width:0.0}.");
                Assert(placement.MinX >= innerMinX - 0.001f && placement.MaxX <= innerMaxX + 0.001f,
                    $"{resolutionLabel}: row bounds escaped the viewport margin.");
                Assert(Math.Abs(placement.CenterX - (placement.MinX + placement.MaxX) * 0.5f) < 0.001f,
                    $"{resolutionLabel}: row centre does not match its fitted bounds.");
                Console.WriteLine($"[viewport] {resolutionLabel}: viewport=({viewportMinX:0.0}..{viewportMaxX:0.0}) row=({placement.MinX:0.0}..{placement.MaxX:0.0}) width={placement.Width:0.0}");
                // A lower-left-pivot report root has a non-zero anchor reference. The production
                // conversion must recover the same local centre after Unity adds that reference.
                const float parentPivotX = 0.17f;
                const float parentPivotY = 0.31f;
                const float parentWidth = 2800f;
                const float parentHeight = 1600f;
                float anchoredX = PerformanceReportCellLayout.AnchoredPositionForLocalCenter(
                    placement.CenterX, parentWidth, parentPivotX);
                const float desiredY = 123.4f;
                float anchoredY = PerformanceReportCellLayout.AnchoredPositionForLocalCenter(
                    desiredY, parentHeight, parentPivotY);
                float recoveredX = anchoredX + (0.5f - parentPivotX) * parentWidth;
                float recoveredY = anchoredY + (0.5f - parentPivotY) * parentHeight;
                Assert(Math.Abs(recoveredX - placement.CenterX) < 0.001f
                       && Math.Abs(recoveredY - desiredY) < 0.001f,
                    $"{resolutionLabel}: a non-centred parent pivot shifted the row centre.");

                foreach (int cellCount in new[] { 5, 6 })
                {
                    float rowHeight = 68f;
                    var edges = new List<string>(cellCount);
                    for (int index = 0; index < cellCount; index++)
                    {
                        ReportCellRect cell = PerformanceReportCellLayout.Solve(
                            tuning, placement.Width, rowHeight, cellCount, index);
                        float left = placement.MinX + cell.MinX * placement.Width;
                        float right = placement.MinX + cell.MaxX * placement.Width;
                        string where = $"{resolutionLabel}, {cellCount} cells, cell {index}";
                        edges.Add($"{left:0.0}..{right:0.0}");

                        Assert(left >= innerMinX - 0.001f && right <= innerMaxX + 0.001f,
                            $"{where}: cell escaped the viewport margin ({left:0.0}..{right:0.0}).");
                        Assert(cell.MaxX >= cell.MinX && cell.MaxY >= cell.MinY,
                            $"{where}: cell bounds inverted.");
                    }
                    Console.WriteLine($"[viewport] {resolutionLabel}, {cellCount} cells: {string.Join(" | ", edges)}");
                }
            }
        }


        private static void AssertCellsSpanTheRow(
            in ReportCellLayoutTuning tuning,
            string label,
            float rowWidth,
            float rowHeight,
            int cellCount)
        {
            float band = PerformanceReportCellLayout.BandHeight(tuning, rowHeight);
            float previousMax = 0f;
            float firstWidth = 0f;
            string where = $"{label}, {cellCount} cells";

            for (int i = 0; i < cellCount; i++)
            {
                ReportCellRect cell = PerformanceReportCellLayout.Solve(
                    tuning, rowWidth, rowHeight, cellCount, i);
                float width = (cell.MaxX - cell.MinX) * rowWidth;
                float height = (cell.MaxY - cell.MinY) * rowHeight;

                Assert(cell.MinX >= previousMax - 0.0005f,
                    $"{where}: cell {i} overlaps the cell before it.");
                Assert(width > 1f && height > 1f, $"{where}: cell {i} collapsed.");
                Assert(height <= band + 0.01f,
                    $"{where}: cell {i} is taller than the row's band ({height:0.0} > {band:0.0}).");
                Assert(Math.Abs((1f - cell.MaxY) - cell.MinY) < 0.0005f,
                    $"{where}: cell {i} is not centred in the band.");

                if (i == 0)
                    firstWidth = width;
                else
                    Assert(Math.Abs(width - firstWidth) < 0.01f,
                        $"{where}: every cell, GRADE included, must share one width ({width:0.00} vs {firstWidth:0.00}).");

                if (i == 0)
                    Assert(cell.MinX <= 0.0005f, $"{where}: the row must start at the left edge.");

                previousMax = cell.MaxX;
            }

            Assert(previousMax >= 0.999f,
                $"{where}: the cells must reach the row's right edge (reached {previousMax:0.###}).");
        }

        // On the vanilla grid the row is five equal cells across the player boxes' outer
        // edges, in the COLLECTED block under the fourth player row, with the footer line inside the
        // panel's bottom band, and its type is one family that TMP never drops. EndgameStats/Lines
        // is a 559x411.5 rect at (-1,-10) drawing the 964x864 endgameStatsBoxes sheet; the panel's
        // bottom band (endgameStatsBG.png rows 633..787) is local y -105.73..-179.55.
        private static void LinesTheRowUpWithTheVanillaGrid()
        {
            const float rectMinX = -280.5f;
            const float rectWidth = 559f;
            const float rectMaxY = 195.75f;
            const float rectHeight = 411.5f;
            const float sheetHeight = 864f;
            const int cells = 5;

            float left = PerformanceReportCellLayout.SheetColumnToLocalX(
                ReportLayout.GridLeftPixel, ReportLayout.GridSheetWidthPixels, rectMinX, rectWidth);
            float right = PerformanceReportCellLayout.SheetColumnToLocalX(
                ReportLayout.GridRightPixel, ReportLayout.GridSheetWidthPixels, rectMinX, rectWidth);
            float slotBottom = PerformanceReportCellLayout.SheetRowToLocalY(
                ReportLayout.GridSlotBottomPixel, sheetHeight, rectMaxY, rectHeight);
            float blockTop = PerformanceReportCellLayout.SheetRowToLocalY(
                ReportLayout.GridBlockTopPixel, sheetHeight, rectMaxY, rectHeight);
            float blockBottom = PerformanceReportCellLayout.SheetRowToLocalY(
                ReportLayout.GridBlockBottomPixel, sheetHeight, rectMaxY, rectHeight);
            float rowWidth = right - left;

            float heightForWidth = PerformanceReportCellLayout.RowHeightForWidth(ReportLayout.CellLayout, rowWidth, cells);
            ReportRowVerticalPlacement vertical = PerformanceReportCellLayout.PlaceRowInBlock(
                Math.Min(blockTop, slotBottom), blockBottom, heightForWidth, ReportLayout.FooterReserve,
                ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered: true);
            float footerBottom = vertical.Top - vertical.Height - ReportLayout.FooterReserve;
            Assert(vertical.Top <= slotBottom + 0.01f,
                $"The row must not rise above the fourth player row's bottom edge ({vertical.Top:0.00} > {slotBottom:0.00}).");
            Assert(vertical.Top <= -105.73f + 0.01f && footerBottom >= -179.55f - 0.01f,
                $"The cells and the footer line must sit inside the panel's bottom band, -105.73..-179.55 (got {vertical.Top:0.00}..{footerBottom:0.00}).");

            // The vanilla gap between a player row's two boxes: 15 sheet pixels.
            float vanillaGap = 15f * rectWidth / ReportLayout.GridSheetWidthPixels;
            float firstWidth = 0f;
            float previousRight = left;
            ReportCellRect last = default;
            for (int i = 0; i < cells; i++)
            {
                ReportCellRect cell = PerformanceReportCellLayout.Solve(ReportLayout.CellLayout, rowWidth, vertical.Height, cells, i);
                float cellLeft = left + cell.MinX * rowWidth;
                float cellRight = left + cell.MaxX * rowWidth;
                float width = cellRight - cellLeft;
                if (i == 0)
                {
                    firstWidth = width;
                    Assert(Math.Abs(cellLeft - -229.47f) < 0.01f,
                        $"The first cell must start on the player boxes' left edge, -229.47 (got {cellLeft:0.00}).");
                }
                else
                {
                    Assert(Math.Abs(width - firstWidth) < 0.01f,
                        $"Cell {i} must be as wide as the others, GRADE included ({width:0.00} vs {firstWidth:0.00}).");
                    Assert(Math.Abs(cellLeft - previousRight - vanillaGap) < 0.01f,
                        $"The gap before cell {i} must be the vanilla boxes' {vanillaGap:0.00} (got {cellLeft - previousRight:0.00}).");
                }
                previousRight = cellRight;
                last = cell;
            }
            Assert(Math.Abs(previousRight - 215.29f) < 0.01f,
                $"The last cell must end on the player boxes' right edge, +215.29 (got {previousRight:0.00}).");

            // TMP drops a line that is taller than its rect: every band holds its type on this cell.
            float cellHeight = (last.MaxY - last.MinY) * vertical.Height;
            float headingBand = (ReportLayout.HeadingMaxY - ReportLayout.HeadingMinY) * cellHeight;
            float valueRect = (ReportLayout.PrimaryMaxY - (2f * ReportLayout.PrimaryMinY - ReportLayout.PrimaryMaxY)) * cellHeight;
            Assert(headingBand >= ReportLayout.HeadingFontSize && valueRect >= ReportLayout.GradeFontSize
                   && valueRect >= ReportLayout.PrimaryFontSize
                   && ReportLayout.FooterReserve - ReportLayout.FooterGap >= ReportLayout.FooterFontSize,
                $"Each band must hold its type on the grid's {cellHeight:0.00}-unit cell: heading {headingBand:0.00} for "
                + $"{ReportLayout.HeadingFontSize}, value {valueRect:0.00} for {ReportLayout.GradeFontSize}, footer "
                + $"{ReportLayout.FooterReserve - ReportLayout.FooterGap} for {ReportLayout.FooterFontSize}.");
            Assert(ReportLayout.HeadingFontSize >= 11f && ReportLayout.TextAutoSizeMin >= 11f,
                "Headings must be at least 11 units and nothing in the row may autosize below that.");
            Assert(Math.Abs(ReportLayout.GradeFontSize / ReportLayout.PrimaryFontSize - 1.6f) <= 0.1f,
                $"The grade letter must be 1.6 times a value ({ReportLayout.GradeFontSize} / {ReportLayout.PrimaryFontSize}).");

            Assert(PerformanceReportCells.GradeHeading == "GRADE",
                "The grade cell's heading must read GRADE.");
        }

        // The row is held inside the measured plate block, with its footer.
        private static void KeepsCellsInsideThePlateAndNothingVanillaOverThem()
        {
            // A 30-unit plate block is shorter than RowHeightMin: the row is held to the block, less the footer.
            ReportRowVerticalPlacement capped = PerformanceReportCellLayout.PlaceRowInBlock(
                -100f, -130f, 80f, ReportLayout.FooterReserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered: true);
            Assert(Math.Abs(capped.Height - (30f - ReportLayout.FooterReserve)) < 0.001f
                   && capped.Top <= -100f + 0.001f && capped.Top - capped.Height - ReportLayout.FooterReserve >= -130f - 0.001f,
                $"On the measured plate the block must cap the row height below RowHeightMin and hold the row and its footer inside it (height {capped.Height:0.00}, top {capped.Top:0.00}).");
            float insetY = ReportLayout.RowPlateInsetYFraction;
            float insetX = ReportLayout.RowPlateInsetXFraction;
            Assert(insetY >= 0.08f && insetY <= 0.2f && insetX >= 0.02f && insetX <= 0.08f,
                "Plate insets must be visible but not swallow the plate.");
        }

        // The row's height is capped by the width the drawn panel allows.
        private static void SizesTheRowToTheDrawnVanillaPanel()
        {
            // A tall block with a narrow row: the row stops at the height its width asks for.
            ReportRowVerticalPlacement byWidth = PerformanceReportCellLayout.PlaceRowInBlock(
                0f, -200f, 70f, ReportLayout.FooterReserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered: true);
            Assert(Math.Abs(byWidth.Height - 70f) < 0.001f,
                $"Row height must also be capped by the width the panel allows, or shrunk cells turn into slivers (got {byWidth.Height:0.00}).");
        }

        // Exercise the whole production predicate, not a second implementation or its source text.
        private static void PreservesTheQuotaOnRenderTruthTable()
        {
            var owedCredits = new[]
            {
                ContractEffectReceipt.Owed(
                    new ContractEffect(ContractEffectKind.Credits, 100d), ContractEffectDirection.Reward),
            };
            foreach ((bool contract, bool salvage, bool hazard, int crewLoss, bool expected) in new[]
            {
                (false, false, false, -1, false),
                (false, false, false, 0, false),
                (false, false, false, 1, true),
                (false, false, true, 0, true),
                (false, false, true, 1, true),
                (false, true, false, 0, true),
                (false, true, false, 1, true),
                (false, true, true, 0, true),
                (false, true, true, 1, true),
                (true, false, false, 0, true),
                (true, false, false, 1, true),
                (true, false, true, 0, true),
                (true, false, true, 1, true),
                (true, true, false, 0, true),
                (true, true, false, 1, true),
                (true, true, true, 0, true),
                (true, true, true, 1, true),
            })
            {
                foreach (ContractEffectReceipt[] receipts in new[] { null, Array.Empty<ContractEffectReceipt>(), owedCredits })
                {
                    Assert(ContractEffectDisplay.ShouldRenderPerformanceReport(
                            QuotaMathOwnership.Decide(true, false), contract, salvage, hazard, crewLoss, crewLoss > 0 ? 1 : 0, receipts) == expected,
                        $"[1702-S2b-B4] Quota on must render={expected} for contract={contract}, salvage={salvage}, hazard={hazard}, crew loss={crewLoss}.");
                }
            }
        }

        private static void GatesTheWholeReportOnQuotaOffReceipts()
        {
            var credits = new ContractEffect(ContractEffectKind.Credits, 100d);
            var item = new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", "Shovel");
            ContractEffectDirection reward = ContractEffectDirection.Reward;
            var suppressed = new[]
            {
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward),
                ContractEffectReceipt.Suppressed(
                    new ContractEffect(ContractEffectKind.QuotaFlat, 50d), ContractEffectDirection.Penalty),
            };
            foreach ((string what, ContractEffectReceipt[] receipts, bool expected) in new[]
            {
                ("null receipts", (ContractEffectReceipt[])null, false),
                ("empty receipts", Array.Empty<ContractEffectReceipt>(), false),
                ("suppressed quota-only receipts", suppressed, false),
                ("applied credits", new[] { ContractEffectReceipt.Applied(credits, reward, 70d) }, true),
                ("owed credits", new[] { ContractEffectReceipt.Owed(credits, reward) }, true),
                ("an owed item beside a suppressed quota effect",
                    new[] { suppressed[0], ContractEffectReceipt.Owed(item, reward) }, true),
            })
            {
                foreach (bool salvage in new[] { false, true })
                foreach (bool hazard in new[] { false, true })
                foreach (int crewLoss in new[] { -1, 0, 50 })
                {
                    QuotaOwnership quotaOff = QuotaMathOwnership.Decide(false, false);
                    int dead = crewLoss > 0 ? 1 : 0;
                    Assert(ContractEffectDisplay.ShouldRenderPerformanceReport(
                            quotaOff, true, salvage, hazard, crewLoss, dead, receipts) == expected,
                        $"[1702-S2b-B5] Quota off with a contract and {what} must render={expected}, regardless of salvage, hazard pay or crew losses.");
                    Assert(!ContractEffectDisplay.ShouldRenderPerformanceReport(
                            quotaOff, false, salvage, hazard, crewLoss, dead, receipts),
                        $"[1702-S2b-B5] Quota off without a contract must not render for {what}, regardless of salvage, hazard pay or crew losses.");
                }
            }
        }

        private static void KeepsTheHostAndDecodedClientRenderVerdictsInSync()
        {
            ContractEffectDirection reward = ContractEffectDirection.Reward;
            var appliedCredits = new[]
            {
                ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.Credits, 100d), reward, 70d),
            };
            var owedItem = new[]
            {
                ContractEffectReceipt.Owed(
                    new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", "Shovel"), reward),
            };
            var suppressed = new[]
            {
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward),
            };
            foreach (QuotaOwnership ownership in new[]
                     {
                         QuotaMathOwnership.Decide(true, false), QuotaMathOwnership.Decide(false, false), QuotaMathOwnership.Decide(true, true),
                     })
            {
                foreach ((string what, bool contract, ContractEffectReceipt[] receipts, bool quotaOffVerdict) in new[]
                {
                    ("contract with null receipts", true, (ContractEffectReceipt[])null, false),
                    ("contract with empty receipts", true, Array.Empty<ContractEffectReceipt>(), false),
                    ("contract with suppressed quota-only receipts", true, suppressed, false),
                    ("contract with applied credits", true, appliedCredits, true),
                    ("contract with an owed item", true, owedItem, true),
                    ("no contract despite an owed item", false, owedItem, false),
                })
                {
                    QuotaRoundEndReport host = SampleRoundEndReport(flags: true);
                    host.HasContract = contract;
                    host.ContractType = contract ? 7 : 0;
                    host.HazardPayApplied = true;
                    ContractEffectDisplay.CopyEffectsToReport(ref host, ownership, receipts);
                    bool expected = ownership.ReportOn || quotaOffVerdict;
                    string scenario = $"{ownership}, {what}";
                    bool hostVerdict = ContractEffectDisplay.ShouldRenderPerformanceReport(
                        host.Ownership, host.HasContract, !host.HasContract,
                        host.HazardPayApplied, host.CrewLossPenaltyAmount, host.CrewLossPlayersDead, host.Receipts);
                    Assert(hostVerdict == expected,
                        $"[1702-S2b-B6] Host verdict for {scenario} must be {expected}.");

                    QuotaRoundEndReport decoded = RoundTrip(host);
                    Assert(decoded.Ownership == ownership,
                        $"[1955-S19] The decoded verdict for {scenario} must be the host's, got {decoded.Ownership}.");
                    bool decodedVerdict = ContractEffectDisplay.ShouldRenderPerformanceReport(
                        decoded.Ownership, decoded.HasContract, !decoded.HasContract,
                        decoded.HazardPayApplied, decoded.CrewLossPenaltyAmount, decoded.CrewLossPlayersDead, decoded.Receipts);
                    Assert(decodedVerdict == hostVerdict,
                        $"[1702-S2b-B6] Decoded verdict for {scenario} must match host={hostVerdict}.");
                    AssertSameReceipts(receipts, decoded.Receipts, $"[1702-S2b-B6] Snapshot receipts for {scenario}");

                    ContractEffectDisplay.CopyEffectsFromReport(decoded, out QuotaOwnership clientOwnership, out ContractEffectReceipt[] clientReceipts);
                    bool clientVerdict = ContractEffectDisplay.ShouldRenderPerformanceReport(
                        clientOwnership, decoded.HasContract, !decoded.HasContract,
                        decoded.HazardPayApplied, decoded.CrewLossPenaltyAmount, decoded.CrewLossPlayersDead, clientReceipts);
                    Assert(clientVerdict == hostVerdict,
                        $"[1702-S2b-B6] Client verdict for {scenario} must match host={hostVerdict}.");
                }
            }
        }

        // The round-end report the host broadcasts (Y4NGZCompany.QuotaRoundEnd.v1), written and
        // read as real bytes through the one codec the host's send and every client's receive use.
        private static void RoundTripsEveryRoundEndReportField()
        {
            FieldInfo[] fields = typeof(QuotaRoundEndReport).GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            QuotaRoundEndReport[] samples = { SampleRoundEndReport(flags: true), SampleRoundEndReport(flags: false) };
            foreach (FieldInfo field in fields)
            {
                object fallback = field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null;
                Assert(Array.Exists(samples, sample => !Equals(field.GetValue(sample), fallback)),
                    $"The wire samples must set {field.Name}: a field the codec forgot would read back as its default and pass.");
            }

            foreach (QuotaRoundEndReport sent in samples)
            {
                byte[] payload = WriteRoundEndReport(sent);
                var reader = new FastBufferReader(payload);
                QuotaRoundEndReport received = QuotaRoundEndReportCodec.Read(ref reader);
                AssertSameRoundEndReport(sent, received, "A full report");
                Assert(reader.Position == payload.Length,
                    $"The reader must stop exactly where the writer did ({reader.Position} of {payload.Length} bytes).");
            }

            QuotaRoundEndReport graded = SampleRoundEndReport(flags: true);
            foreach (string letter in new[] { "S", "A", "B", "C", "D", "F" })
            {
                graded.Grade = letter;
                Assert(RoundTrip(graded).Grade == letter, $"Grade {letter} must reach the clients as {letter}.");
            }

            foreach (string notAGrade in new[] { null, string.Empty, "E", "a", "S+", "AB" })
            {
                graded.Grade = notAGrade;
                Assert(RoundTrip(graded).Grade == null,
                    $"A host grade of '{notAGrade}' is not a grade letter and must reach the clients as no grade.");
            }

            QuotaRoundEndReport counted = SampleRoundEndReport(flags: true);
            counted.SideObjectivesAvailable = 300;
            counted.SideObjectivesCompleted = -4;
            QuotaRoundEndReport clamped = RoundTrip(counted);
            Assert(clamped.SideObjectivesAvailable == 255 && clamped.SideObjectivesCompleted == 0,
                "Optional-objective counts ride one byte each: clamped to 0..255, never wrapped "
                + $"(read {clamped.SideObjectivesAvailable} and {clamped.SideObjectivesCompleted}).");
        }

        // After the fixed fields come the report byte (1 byte), the grade and optional-objective counts
        // (3 bytes), the receipts block (a ushort length, then the block) and the math byte. Each group is read
        // only when it is all there, so a host on any earlier build and a host on a later one both parse, and a
        // cut receipts block costs the receipts and the math byte, never the report.
        private static void ParsesTheRoundEndReportTailFromOlderAndNewerHosts()
        {
            QuotaRoundEndReport sent = SampleRoundEndReport(flags: true);
            sent.Ownership = QuotaMathOwnership.Decide(false, false);
            byte[] full = WriteRoundEndReport(sent);
            int receiptsTail = ReceiptsTailPrefix(sent).Length;

            QuotaRoundEndReport preReceipts = sent;
            preReceipts.Receipts = null;
            AssertSameRoundEndReport(preReceipts, ReadRoundEndReport(full, receiptsTail),
                "[1702-S2b-W2] A pre-S2b host's report (no receipts, every other field kept)");
            for (int kept = 1; kept < full.Length - 1 - receiptsTail; kept++)
            {
                AssertSameRoundEndReport(preReceipts, ReadRoundEndReport(full, receiptsTail + kept),
                    $"[1702-S2b-W2] A report cut {kept} bytes into its {full.Length - 1 - receiptsTail}-byte receipts tail "
                    + "(no receipts, every other field kept)");
            }

            AssertSameRoundEndReport(sent, ReadRoundEndReport(full, full.Length - 1),
                "[1955-S19] A host's report without the math byte (every field kept, the math following the report byte)");

            QuotaRoundEndReport untailed = preReceipts;
            untailed.Grade = null;
            untailed.SideObjectivesAvailable = 0;
            untailed.SideObjectivesCompleted = 0;
            AssertSameRoundEndReport(untailed, ReadRoundEndReport(full, receiptsTail - 3),
                "A host's report without the grade bytes (no grade, no optional objectives, its report byte kept)");

            QuotaRoundEndReport preReportByte = untailed;
            preReportByte.Ownership = QuotaMathOwnership.Decide(true, false);
            AssertSameRoundEndReport(preReportByte, ReadRoundEndReport(full, receiptsTail - 4),
                "A host's report without the report byte (report on, the math following it)");

            for (int kept = 1; kept <= 2; kept++)
            {
                AssertSameRoundEndReport(untailed, ReadRoundEndReport(full, receiptsTail - 3 + kept),
                    $"A report with {kept} of the three grade bytes (that group all or nothing, and nothing read after it)");
            }

            AssertSameRoundEndReport(sent, ReadRoundEndReport(full, full.Length + 5),
                "[1702-S2b-W2] A later host's report with fields appended after the math byte");

            int gradeByte = receiptsTail - 3;
            foreach (byte notAGrade in new[] { (byte)'E', (byte)'s', (byte)'+', (byte)0xFF })
            {
                byte[] payload = (byte[])full.Clone();
                payload[gradeByte] = notAGrade;
                QuotaRoundEndReport received = ReadRoundEndReport(payload, payload.Length);
                Assert(received.Grade == null
                       && received.SideObjectivesAvailable == sent.SideObjectivesAvailable
                       && received.SideObjectivesCompleted == sent.SideObjectivesCompleted,
                    $"Grade byte 0x{notAGrade:X2} is not a grade letter: it must read as no grade and leave the counts alone.");
            }

            bool threw = false;
            try
            {
                ReadRoundEndReport(full, receiptsTail - 5);
            }
            catch (OverflowException)
            {
                threw = true;
            }

            Assert(threw, "A report cut inside the fixed fields is malformed and must throw for the receive guard to drop.");
        }

        // Every receipt kind, direction and status reaches the clients as the host's receipt, in plan
        // order: a fractional planned percent, an applied amount below the planned one, a target's label (which
        // the client also takes as its id). A host with more than MaxReceipts receipts sends its first ones.
        private static void RoundTripsEveryReceiptKindStatusAndDirection()
        {
            var all = new List<ContractEffectReceipt>();
            foreach (ContractEffectKind kind in Enum.GetValues(typeof(ContractEffectKind)))
            {
                foreach (ContractEffectDirection direction in Enum.GetValues(typeof(ContractEffectDirection)))
                {
                    foreach (ContractEffectStatus status in Enum.GetValues(typeof(ContractEffectStatus)))
                        all.Add(SampleReceipt(kind, direction, status));
                }
            }

            int max = QuotaRoundEndReportCodec.MaxReceipts;
            for (int first = 0; first < all.Count; first += max)
            {
                QuotaRoundEndReport sent = SampleRoundEndReport(flags: first % 2 == 0);
                sent.Receipts = all.GetRange(first, Math.Min(max, all.Count - first)).ToArray();
                AssertSameRoundEndReport(sent, RoundTrip(sent),
                    $"[1702-S2b-W1] A report carrying receipts {first}..{first + sent.Receipts.Length - 1}");
            }

            QuotaRoundEndReport crowded = SampleRoundEndReport(flags: true);
            crowded.Receipts = all.GetRange(0, max + 2).ToArray();
            QuotaRoundEndReport capped = crowded;
            capped.Receipts = all.GetRange(0, max).ToArray();
            AssertSameRoundEndReport(capped, RoundTrip(crowded),
                $"[1702-S2b-W1] A host with {max + 2} receipts must send its first {max}");
        }

        // A receipts block this build cannot read - a count past MaxReceipts, a length past
        // MaxReceiptBlockLength, a kind, direction or status byte no enum defines, a label past
        // MaxReceiptLabelLength or past the block's end, a receipt cut short - reads as no receipts at all, never
        // throws, and leaves every other field as sent. The hand-built blocks spell the documented layout, which
        // the reader is first shown to take, longest block included.
        private static void ReadsAMalformedReceiptsBlockAsNoReceipts()
        {
            QuotaRoundEndReport sent = SampleRoundEndReport(flags: false);
            sent.Receipts = null;
            byte[] prefix = ReceiptsTailPrefix(sent);

            byte[] credits = HandReceipt(kind: 2, direction: 1, status: 0, plannedHundredths: 27500, appliedHundredths: 12000, "");
            byte[] ladder = HandReceipt(kind: 3, direction: 0, status: 1, plannedHundredths: 300, appliedHundredths: 0, "Extension ladder");
            byte[] valid = HandBlock(2, credits, ladder);
            ContractEffectReceipt[] read = ReadReceiptsPayload(WithReceiptsBlock(prefix, valid, valid.Length), sent, "the documented layout");
            Assert(read.Length == 2
                   && read[0].Planned.Kind == ContractEffectKind.Credits && read[0].Direction == ContractEffectDirection.Penalty
                   && read[0].Status == ContractEffectStatus.Applied && read[0].Planned.Amount == 275d && read[0].AppliedAmount == 120d
                   && read[1].Planned.Kind == ContractEffectKind.NextLandingItem && read[1].Direction == ContractEffectDirection.Reward
                   && read[1].Status == ContractEffectStatus.Owed && read[1].Planned.Amount == 3d
                   && read[1].Planned.TargetLabel == "Extension ladder",
                "[1702-S2b-W3] A block in the documented layout (count; kind, direction, status, planned and applied "
                + "hundredths, label) must read as its two receipts.");

            var widest = new byte[QuotaRoundEndReportCodec.MaxReceipts][];
            for (int i = 0; i < widest.Length; i++)
                widest[i] = HandReceipt(4, 0, 0, 100, 100, new string((char)('A' + i), QuotaRoundEndReportCodec.MaxReceiptLabelLength));
            byte[] longest = HandBlock(widest.Length, widest);
            Assert(longest.Length == QuotaRoundEndReportCodec.MaxReceiptBlockLength
                   && ReadReceiptsPayload(WithReceiptsBlock(prefix, longest, longest.Length), sent, "the longest block").Length == widest.Length,
                $"[1702-S2b-W3] The longest block ({longest.Length} bytes: {widest.Length} receipts with full labels) must still read.");

            var nine = new byte[QuotaRoundEndReportCodec.MaxReceipts + 1][];
            for (int i = 0; i < nine.Length; i++)
                nine[i] = HandReceipt(2, 0, 0, 100, 100, "");
            AssertNoReceipts(prefix, HandBlock(nine.Length, nine), sent, $"a count of {nine.Length}");

            byte[] padded = new byte[longest.Length + 1];
            Array.Copy(longest, padded, longest.Length);
            AssertNoReceipts(prefix, padded, sent, $"a {padded.Length}-byte block, one past MaxReceiptBlockLength");

            foreach ((int kind, int direction, int status, string what) in new[]
                     {
                         (6, 0, 0, "kind 6"), (255, 0, 0, "kind 255"), (0, 2, 0, "direction 2"), (0, 0, 4, "status 4"),
                     })
            {
                AssertNoReceipts(prefix, HandBlock(2, credits, HandReceipt(kind, direction, status, 100, 100, "")), sent,
                    $"a valid receipt then one of undefined {what}");
            }

            AssertNoReceipts(prefix,
                HandBlock(1, HandReceipt(3, 0, 1, 100, 0, new string('L', QuotaRoundEndReportCodec.MaxReceiptLabelLength + 1))), sent,
                $"a {QuotaRoundEndReportCodec.MaxReceiptLabelLength + 1}-character label");
            AssertNoReceipts(prefix, HandBlock(2, credits, HandReceipt(3, 0, 1, 100, 0, "Shovel", labelLength: 20)), sent,
                "a label length running past the block's end");
            byte[] cutLadder = new byte[5];
            Array.Copy(ladder, cutLadder, cutLadder.Length);
            AssertNoReceipts(prefix, HandBlock(2, credits, cutLadder), sent, "a second receipt cut short inside the block");
            AssertNoReceipts(prefix, Array.Empty<byte>(), sent, "an empty block without its count byte");
        }

        // A label goes out as at most MaxReceiptLabelLength ASCII characters - anything else reads '?',
        // the rest of a longer label is cut - an untitled target sends its id, and the client takes the label as the
        // target's id and label both.
        private static void SendsReceiptLabelsAsShortAscii()
        {
            const ContractEffectKind item = ContractEffectKind.NextLandingItem;
            const ContractEffectDirection reward = ContractEffectDirection.Reward;
            QuotaRoundEndReport sent = SampleRoundEndReport(flags: true);
            sent.Receipts = new[]
            {
                ContractEffectReceipt.Owed(new ContractEffect(item, 1d, "Pokeball", "P\u00F6k\u00E9ball"), reward),
                ContractEffectReceipt.Owed(new ContractEffect(item, 1d, "Ladder", "ABCDEFGHIJKLMNOPQRSTUVWXYZ1234"), reward),
                ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "TwoStoryShip", ""), reward, 1d),
            };
            ContractEffectReceipt[] received = RoundTrip(sent).Receipts;
            Assert(received.Length == 3, $"[1702-S2b-W4] All three receipts must arrive, got {received.Length}.");
            Assert(received[0].Planned.TargetLabel == "P?k?ball" && received[0].Planned.TargetId == "P?k?ball",
                $"[1702-S2b-W4] A non-ASCII label must read with '?' for each other character, got '{received[0].Planned.TargetLabel}'.");
            Assert(received[1].Planned.TargetLabel == "ABCDEFGHIJKLMNOPQRSTUVWX",
                $"[1702-S2b-W4] A 30-character label must arrive cut to its first 24, got '{received[1].Planned.TargetLabel}'.");
            Assert(received[2].Planned.TargetLabel == "TwoStoryShip" && received[2].Planned.TargetId == "TwoStoryShip",
                $"[1702-S2b-W4] A target without a label must send its id, got '{received[2].Planned.TargetLabel}'.");
        }

        // The real codec's widest report must fit QuotaSyncNetwork's 512-byte wire budget,
        // including capped weather, receipt count/labels and the complete grade/objectives footer.
        private static void FitsTheWorstCaseRoundEndReportInTheWriter()
        {
            const int capacity = 512;
            QuotaRoundEndReport widest = SampleRoundEndReport(flags: true);
            widest.HazardPayWeather = new string('W', QuotaRoundEndReportCodec.MaxTextLength + 16);
            widest.SideObjectivesAvailable = int.MaxValue;
            widest.SideObjectivesCompleted = int.MaxValue;
            var receipts = new ContractEffectReceipt[QuotaRoundEndReportCodec.MaxReceipts + 2];
            for (int i = 0; i < receipts.Length; i++)
            {
                receipts[i] = ContractEffectReceipt.Applied(
                    new ContractEffect(ContractEffectKind.NextLandingItem, 12d, "item", new string((char)('a' + i), 40)),
                    ContractEffectDirection.Reward,
                    12d);
            }
            widest.Receipts = receipts;

            byte[] payload = WriteRoundEndReport(widest);
            Assert(payload.Length <= capacity,
                $"[1702-S2b-W5] The widest round-end report is {payload.Length} bytes; the round-end wire budget is {capacity}.");
            QuotaRoundEndReport received = ReadRoundEndReport(payload, payload.Length);
            QuotaRoundEndReport expected = widest;
            expected.HazardPayWeather = new string('W', QuotaRoundEndReportCodec.MaxTextLength);
            expected.SideObjectivesAvailable = byte.MaxValue;
            expected.SideObjectivesCompleted = byte.MaxValue;
            expected.Receipts = new ContractEffectReceipt[QuotaRoundEndReportCodec.MaxReceipts];
            for (int i = 0; i < expected.Receipts.Length; i++)
            {
                string label = new string((char)('a' + i), QuotaRoundEndReportCodec.MaxReceiptLabelLength);
                expected.Receipts[i] = ContractEffectReceipt.Applied(
                    new ContractEffect(ContractEffectKind.NextLandingItem, 12d, label, label),
                    ContractEffectDirection.Reward, 12d);
            }
            AssertSameRoundEndReport(expected, received, "[1702-S2b-W5] The widest report must read back intact");
        }

        // The host grades the round once (PerformanceReportGrade) and every client shows that
        // letter. Score: scrap ratio >= 0.99 +2, >= 0.60 +1, <= 0.25 -1; nobody dead +1, two dead or half
        // the crew -1; contract success +1, failure -1; every available optional objective done +1.
        private static void GradesTheRoundFromScrapCasualtiesContractAndObjectives()
        {
            const PerformanceReportContractResult success = PerformanceReportContractResult.Success;
            const PerformanceReportContractResult failure = PerformanceReportContractResult.Failure;

            // One letter per score: 3 and up S, 2 A, 1 B, 0 C, -1 D, -2 and down F.
            AssertGrade('S', Grade(100, 100f, 4, 0, success, 1, 1), "full scrap, nobody dead, success, the objective done (5)");
            AssertGrade('S', Grade(100, 100f, 4, 0), "full scrap and nobody dead (3)");
            AssertGrade('A', Grade(100, 100f, 4, 1), "full scrap, one of four dead (2)");
            AssertGrade('B', Grade(60, 100f, 4, 1), "60% scrap, one of four dead (1)");
            AssertGrade('C', Grade(50, 100f, 4, 1), "50% scrap, one of four dead (0)");
            AssertGrade('D', Grade(50, 100f, 4, 2), "50% scrap, two dead (-1)");
            AssertGrade('F', Grade(25, 100f, 4, 2), "25% scrap, two dead (-2)");
            AssertGrade('F', Grade(10, 100f, 4, 3, failure, 2, 1), "10% scrap, three dead, failure (-3)");

            // Scrap thresholds, with one of four dead (0) and no contract (0).
            AssertGrade('A', Grade(99, 100f, 4, 1), "99% scrap is the +2 threshold");
            AssertGrade('B', Grade(98, 100f, 4, 1), "98% scrap is only +1");
            AssertGrade('C', Grade(59, 100f, 4, 1), "59% scrap is below the +1 threshold");
            AssertGrade('C', Grade(26, 100f, 4, 1), "26% scrap is above the -1 threshold");
            AssertGrade('D', Grade(25, 100f, 4, 1), "25% scrap is the -1 threshold");
            AssertGrade('C', Grade(500, 0f, 4, 1), "a level with no scrap total gives no scrap points");
            AssertGrade('C', Grade(0, 0f, 4, 1), "a level with no scrap at all gives no scrap points");

            // Casualties, with 50% scrap (0) and no contract (0).
            AssertGrade('B', Grade(50, 100f, 4, 0), "nobody dead is +1");
            AssertGrade('C', Grade(50, 100f, 3, 1), "one of three dead is under half the crew");
            AssertGrade('D', Grade(50, 100f, 2, 1), "one of two dead is half the crew");
            AssertGrade('D', Grade(50, 100f, 10, 2), "two dead is -1 on any crew size");
            AssertGrade('D', Grade(50, 100f, 0, 1), "a death with no crew count is -1");
            Assert(PerformanceReportGrade.Compute(100, 100f, 4, 4, true, success, 1, 1) == 'F',
                "A round where every player died is F whatever else went right.");

            // Contract result, from the same 0 base.
            AssertGrade('C', Grade(50, 100f, 4, 1), "no contract scores 0");
            AssertGrade('B', Grade(50, 100f, 4, 1, success), "a successful contract is +1");
            AssertGrade('D', Grade(50, 100f, 4, 1, failure), "a failed contract is -1");

            // Optional objectives, from the same 0 base: +1 only when at least one was available and all were done.
            AssertGrade('B', Grade(50, 100f, 4, 1, available: 1, completed: 1), "the one optional objective done");
            AssertGrade('B', Grade(50, 100f, 4, 1, available: 2, completed: 2), "both optional objectives done");
            AssertGrade('C', Grade(50, 100f, 4, 1, available: 2, completed: 1), "one of two optional objectives done");
            AssertGrade('C', Grade(50, 100f, 4, 1, available: 0, completed: 2), "no optional objective available");
        }

        // The footer counts the round's optional objectives; a partial count earns no grade step.
        private static void CountsOptionalObjectivesInTheFooterAndTheGrade()
        {
            const PerformanceReportContractResult success = PerformanceReportContractResult.Success;

            string[] oneOfTwo = PerformanceReportCells.FooterLines(2, 1, null);
            Assert(oneOfTwo.Length == 1 && oneOfTwo[0] == "Optional objectives: 1 of 2 completed",
                $"One of two must read 'Optional objectives: 1 of 2 completed', got [{string.Join(" | ", oneOfTwo)}].");
            char noneAvailable = Grade(1284, 1690f, 4, 1, success);
            Assert(Grade(1284, 1690f, 4, 1, success, 2, 1) == noneAvailable,
                "One of two optional objectives must grade the same as a round with none available.");
            Assert(Grade(1284, 1690f, 4, 1, success, 2, 2) != noneAvailable,
                "Both optional objectives done must lift the grade a step.");

            Assert(PerformanceReportCells.FooterLines(0, 0, null).Length == 0 && PerformanceReportCells.FooterLines(0, 2, null).Length == 0,
                "A round with no optional objective has no objective line.");
            Assert(PerformanceReportCells.FooterLines(2, 5, null)[0] == "Optional objectives: 2 of 2 completed"
                   && PerformanceReportCells.FooterLines(2, -1, null)[0] == "Optional objectives: 0 of 2 completed",
                "The completed count must stay within 0..available.");
        }

        // The footer is the optional-objective line first (when the round had any), then each non-blank
        // receipt line in plan order, never null; while they fit in MaxFooterLines one receipt a line, otherwise
        // packed as many to a line as it takes (two for the most a plan holds), joined by FooterReceiptSeparator.
        private static void ListsFooterLinesObjectiveFirstThenReceipts()
        {
            const string objective = "Optional objectives: 1 of 2 completed";
            string sep = PerformanceReportCells.FooterReceiptSeparator;
            AssertFooter(PerformanceReportCells.FooterLines(0, 0, null), "no objective and no receipts");
            AssertFooter(PerformanceReportCells.FooterLines(0, 0, new string[] { null, "", "   " }), "only blank receipt lines");
            AssertFooter(PerformanceReportCells.FooterLines(2, 1, new[] { "QUOTA -15%", "", null, "  ", "+$200 CREDITS" }),
                "an objective and receipts with blanks between them", objective, "QUOTA -15%", "+$200 CREDITS");
            AssertFooter(PerformanceReportCells.FooterLines(0, 3, new[] { "QUOTA -15%" }),
                "a receipt on a round without optional objectives", "QUOTA -15%");

            string[] receipts = { "R1", "R2", "R3", "R4", "R5", "R6", "R7", "R8" };
            AssertFooter(PerformanceReportCells.FooterLines(2, 1, receipts[..4]),
                "an objective and four receipts (the most one a line)", objective, "R1", "R2", "R3", "R4");
            AssertFooter(PerformanceReportCells.FooterLines(2, 1, receipts[..5]),
                "an objective and five receipts", objective, "R1" + sep + "R2", "R3" + sep + "R4", "R5");
            AssertFooter(PerformanceReportCells.FooterLines(0, 0, receipts[..5]),
                "five receipts and no objective", "R1", "R2", "R3", "R4", "R5");
            AssertFooter(PerformanceReportCells.FooterLines(2, 1, receipts),
                "an objective and the most receipts a plan holds", objective,
                "R1" + sep + "R2", "R3" + sep + "R4", "R5" + sep + "R6", "R7" + sep + "R8");
            Assert(PerformanceReportCells.FooterLines(2, 1, receipts).Length == PerformanceReportCells.MaxFooterLines,
                "[1702-S2b-F1] The fullest footer must use exactly MaxFooterLines lines.");
        }

        private static void AssertFooter(string[] actual, string what, params string[] expected)
        {
            Assert(actual != null && string.Join("\n", actual) == string.Join("\n", expected)
                   && actual.Length <= PerformanceReportCells.MaxFooterLines,
                $"[1702-S2b-F1] With {what} the footer must read [{string.Join(" | ", expected)}], "
                + $"got [{(actual == null ? "null" : string.Join(" | ", actual))}].");
        }

        // The real report's receipt footer lines are the receipts' own words in plan order, under the
        // objective line: an applied effect at the amount that landed (a quota cut the floor shortened reads as what it
        // took), any other at its planned amount with its status; a receipt with no words is left out.
        private static void ListsReceiptsInTheFooterInPlanOrder()
        {
            const ContractEffectDirection reward = ContractEffectDirection.Reward;
            ContractEffectReceipt[] receipts =
            {
                ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward, 12.5d),
                ContractEffectReceipt.Rejected(new ContractEffect((ContractEffectKind)99, 1d), reward),
                ContractEffectReceipt.Owed(new ContractEffect(ContractEffectKind.Credits, 100d), reward),
                ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "WiderShip", "Wider Ship"), reward, 1d),
            };
            string expected = string.Join(" | ",
                "Optional objectives: 1 of 2 completed", "QUOTA -12.5%", "+$100 CREDITS (OWED)", "SHIP UPGRADE: WIDER SHIP");
            string actual = string.Join(" | ", PerformanceReportCells.FooterLines(2, 1, ContractEffectDisplay.ReceiptLines(receipts)));
            Assert(actual == expected, $"[1702-S2b-B3] The footer must read [{expected}], got [{actual}].");
            Assert(ContractEffectDisplay.ReceiptLines(null).Length == 0
                   && ContractEffectDisplay.ReceiptLines(Array.Empty<ContractEffectReceipt>()).Length == 0,
                "[1702-S2b-B3] No receipts (no contract, or an older host's report) must give no receipt lines.");

            ContractEffectReceipt[] xp =
            {
                ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.Xp, 250d), reward, 250d),
                ContractEffectReceipt.Rejected(new ContractEffect(ContractEffectKind.Xp, 250d), reward),
            };
            string xpActual = string.Join(" | ", PerformanceReportCells.FooterLines(0, 0, ContractEffectDisplay.ReceiptLines(xp)));
            Assert(xpActual == "+250 XP | +250 XP (REFUSED)",
                $"[1955-S9-R1] The footer must read [+250 XP | +250 XP (REFUSED)], got [{xpActual}].");
        }

        // With the host's Quota "Enabled" off the report stands down, except for a contract round whose
        // receipts include a kind Quota never switches off - credits, an item, an upgrade, XP - whatever its status (owed
        // or refused is still news). Quota receipts are all Suppressed then and never bring the report back, and a
        // round without a contract has nothing to tell.
        private static void RendersWithQuotaOffOnlyForANonQuotaReceipt()
        {
            const ContractEffectDirection reward = ContractEffectDirection.Reward;
            const ContractEffectDirection penalty = ContractEffectDirection.Penalty;
            var credits = new ContractEffect(ContractEffectKind.Credits, 100d);
            var shovel = new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", "Shovel");
            ContractEffectReceipt[] suppressedOnly =
            {
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaPercent, 15d), reward),
                ContractEffectReceipt.Suppressed(new ContractEffect(ContractEffectKind.QuotaFlat, 50d), reward),
            };

            foreach ((string what, ContractEffectReceipt receipt) in new[]
            {
                ("an applied credit reward", ContractEffectReceipt.Applied(credits, reward, 100d)),
                ("an owed credit penalty", ContractEffectReceipt.Owed(credits, penalty)),
                ("an owed next-landing item", ContractEffectReceipt.Owed(shovel, reward)),
                ("a refused next-landing item", ContractEffectReceipt.Rejected(shovel, reward)),
                ("an applied ship upgrade",
                    ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "WiderShip", "Wider Ship"), reward, 1d)),
                ("an applied xp reward",
                    ContractEffectReceipt.Applied(new ContractEffect(ContractEffectKind.Xp, 250d), reward, 250d)),
            })
            {
                Assert(ContractEffectDisplay.RendersWithQuotaOff(true, new[] { suppressedOnly[0], receipt }),
                    $"[1702-S2b-B1] With Quota off, a contract round carrying {what} must still render the report.");
                Assert(!ContractEffectDisplay.RendersWithQuotaOff(false, new[] { receipt }),
                    $"[1702-S2b-B1] With Quota off, a round without a contract must not render the report, even with {what}.");
            }

            Assert(!ContractEffectDisplay.RendersWithQuotaOff(true, suppressedOnly),
                "[1702-S2b-B1] With Quota off, a contract round whose only receipts are suppressed quota effects must not render the report.");
            Assert(!ContractEffectDisplay.RendersWithQuotaOff(true, Array.Empty<ContractEffectReceipt>())
                   && !ContractEffectDisplay.RendersWithQuotaOff(true, null),
                "[1702-S2b-B1] With Quota off, a contract round without receipts (an empty plan, an older host) must not render the report.");
        }

        // The footer takes a FooterReserve a line under the row, its first line at the footer's base rect.
        // The block holds the cells and that line, so more lines never move or shrink the cells; they stack
        // below it, a line's rect apart, each tall enough for its type.
        private static void StacksFooterLinesUnderTheCellsWithoutMovingThem()
        {
            float reserve = ReportLayout.FooterReserve;
            foreach (bool centered in new[] { true, false })
            {
                // The vanilla grid's COLLECTED block (centred), or a text band stopped by a panel bottom.
                ReportRowVerticalPlacement one = PerformanceReportCellLayout.PlaceRowInBlock(
                    -112.40f, -170.98f, 200f, reserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered,
                    centered ? float.NegativeInfinity : -175f, footerLines: 1);
                Assert(Math.Abs(one.FooterBottom - (one.Top - one.Height - reserve)) < 0.001f,
                    $"[1702-S2b-F2] One footer line must take one FooterReserve (centred {centered}).");
                foreach (int lines in new[] { 0, 2, 3, PerformanceReportCells.MaxFooterLines })
                {
                    ReportRowVerticalPlacement many = PerformanceReportCellLayout.PlaceRowInBlock(
                        -112.40f, -170.98f, 200f, reserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered,
                        centered ? float.NegativeInfinity : -175f, footerLines: lines);
                    Assert(many.Top == one.Top && many.Height == one.Height,
                        $"[1702-S2b-F2] {lines} footer lines must leave the cells where one leaves them "
                        + $"(top {many.Top:0.00} vs {one.Top:0.00}, height {many.Height:0.00} vs {one.Height:0.00}, centred {centered}).");
                    float expected = reserve * Math.Max(1, lines);
                    Assert(Math.Abs(many.FooterHeight - expected) < 0.001f
                           && Math.Abs(many.FooterBottom - (one.FooterBottom - (expected - reserve))) < 0.001f,
                        $"[1702-S2b-F2] {lines} footer lines must reserve {expected:0.##} units under the row, got {many.FooterHeight:0.##}.");
                }
            }

            PerformanceReportCellLayout.FooterLineOffsets(0, reserve, ReportLayout.FooterGap, out float firstBottom, out float firstTop);
            Assert(firstBottom == -reserve && firstTop == -ReportLayout.FooterGap,
                $"[1702-S2b-F2] The first footer line must keep #1684 S5's rect ({-reserve}..{-ReportLayout.FooterGap}), got {firstBottom}..{firstTop}.");
            float previousBottom = 0f;
            for (int line = 0; line < PerformanceReportCells.MaxFooterLines; line++)
            {
                PerformanceReportCellLayout.FooterLineOffsets(line, reserve, ReportLayout.FooterGap, out float bottom, out float top);
                Assert(top <= previousBottom && top - bottom >= ReportLayout.FooterFontSize - 0.001f
                       && Math.Abs(bottom + PerformanceReportCellLayout.FooterReserveFor(reserve, line + 1)) < 0.001f,
                    $"[1702-S2b-F2] Footer line {line} must sit under line {line - 1}, hold its {ReportLayout.FooterFontSize}-unit type "
                    + $"and end on the {line + 1}-line reservation (got {bottom:0.##}..{top:0.##}).");
                previousBottom = bottom;
            }
        }

        // CONTRACT and DEATHS state a word or a count; QUOTA counts to where the quota landed.
        private static void StatesTheContractDeathsAndQuotaCells()
        {
            AssertWordCell(PerformanceReportCells.Contract(true, true), "CONTRACT", "SUCCESS", ReportValence.Benefit);
            AssertWordCell(PerformanceReportCells.Contract(true, false), "CONTRACT", "FAILURE", ReportValence.Penalty);
            AssertWordCell(PerformanceReportCells.Contract(false, false), "CONTRACT", "NONE", ReportValence.Neutral);
            AssertWordCell(PerformanceReportCells.Contract(false, true), "CONTRACT", "NONE", ReportValence.Neutral);
            AssertWordCell(PerformanceReportCells.Casualties(1), "DEATHS", "1", ReportValence.Penalty);
            AssertWordCell(PerformanceReportCells.Casualties(3), "DEATHS", "3", ReportValence.Penalty);
            AssertWordCell(PerformanceReportCells.Casualties(0), "DEATHS", "0", ReportValence.Neutral);

            ContractPerformanceReportBox quota = PerformanceReportCells.Quota(500, 450);
            Assert(quota.Heading == "QUOTA", $"The quota cell must read QUOTA, got '{quota.Heading}'.");
            Assert(quota.HasStartAmount && quota.StartAmount == 500 && quota.Amount == 450 && quota.Animate,
                $"QUOTA must count from 500 to 450, got {quota.StartAmount} to {quota.Amount} (animate {quota.Animate}).");
            Assert(quota.IsFinalQuota && quota.Kind == ReportPerformanceBoxKind.RevisedQuota,
                "QUOTA must stay the revised-quota kind, which the direction arrow belongs to.");
            ContractPerformanceReportBox unchanged = PerformanceReportCells.Quota(500, 500);
            Assert(!unchanged.Animate && unchanged.StartAmount == 500 && unchanged.Amount == 500,
                "An unchanged quota has nothing to count.");
        }

        // The CASUALTIES heading would end in an ellipsis, so the heading is DEATHS. The
        // live row is not the 559-unit model's: Player.log's Debug lines read "[MoonContracts.ReportDiag] Placed quota
        // report in vanilla bottom row: ... block=vanilla grid x=-188.7..176.7 ... size=(365.3,43.6), items=5" and
        // "TryApply success: ... rowSize=(365.3,43.6)" (the same at 1280x720). Solved on that row a cell is 66.10 units
        // and its heading band (BandInsetX in from each side) 52.88, and the heading is fixed at its size, never
        // autosized: CASUALTIES needs 59.4 units against the live 52.9-unit band, which would ellipsize it. The
        // 559-unit model (a 444.77 row, a 65.59 band) would have passed it. TMP ellipsizes only a line wider than its
        // rect, so there is no slack: CONTRACT (47.52) renders whole in game.
        private const float LiveRowWidth = 365.3f;
        private const float LiveRowHeight = 43.6f;
        // Offline UnityPy read of every vanilla IBM 3270 TMP asset (3270-Regular SDF sharedassets0:60, 3270-HUDIngame
        // sharedassets3:34512, b sharedassets3:34515, ...): every heading glyph advances 0.54 em, with
        // normalSpacingOffset 0; the report's template (playerNamesText) has characterSpacing 0 and margins 0.
        private const float Report3270AdvanceEm = 0.54f;

        private static void FitsEveryHeadingInItsVanillaGridCell()
        {
            // Row order: SCRAP, CONTRACT, DEATHS, QUOTA, GRADE.
            string[] headings =
            {
                PerformanceReportCells.ScrapHeading,
                PerformanceReportCells.Contract(true, true).Heading,
                PerformanceReportCells.Casualties(1).Heading,
                PerformanceReportCells.Quota(500, 450).Heading,
                PerformanceReportCells.GradeHeading,
            };
            for (int i = 0; i < headings.Length; i++)
            {
                ReportCellRect cell = PerformanceReportCellLayout.Solve(ReportLayout.CellLayout, LiveRowWidth, LiveRowHeight, headings.Length, i);
                float cellWidth = (cell.MaxX - cell.MinX) * LiveRowWidth;
                float band = cellWidth * (1f - 2f * ReportLayout.BandInsetX);
                float needed = headings[i].Length * Report3270AdvanceEm * ReportLayout.HeadingFontSize;
                Assert(needed <= band,
                    $"The {headings[i]} heading needs {needed:0.00} units at size {ReportLayout.HeadingFontSize} but its band in the live "
                    + $"{LiveRowWidth}x{LiveRowHeight} row's {cellWidth:0.00}-unit cell has {band:0.00} (BandInsetX {ReportLayout.BandInsetX} "
                    + "each side); TMP would end it in an ellipsis.");
            }
        }

        private static void AssertWordCell(ContractPerformanceReportBox box, string heading, string value, ReportValence valence)
        {
            string cell = $"{heading} {value}";
            Assert(box.Heading == heading && box.ValueOverride == value,
                $"{cell}: the cell read '{box.Heading}' over '{box.ValueOverride}'.");
            Assert(box.Valence == valence, $"{cell} must color as {valence}, got {box.Valence}.");
            Assert(string.IsNullOrEmpty(box.Detail),
                $"{cell} states its fact in the value; it must carry no detail line.");
            Assert(!box.Animate,
                $"{cell} must not count up.");
            // Every renderer beat draws an Impact cell's ValueOverride verbatim; an Amount cell swaps it for
            // its number when it reveals, so CONTRACT would end as "0".
            Assert(box.Kind == ReportPerformanceBoxKind.Impact,
                $"{cell} must be a kind whose ValueOverride the renderer keeps, got {box.Kind}.");
        }

        private static char Grade(
            int scrap,
            float levelScrapTotal,
            int crew,
            int deaths,
            PerformanceReportContractResult contract = PerformanceReportContractResult.None,
            int available = 0,
            int completed = 0)
        {
            return PerformanceReportGrade.Compute(scrap, levelScrapTotal, crew, deaths, false, contract, available, completed);
        }

        private static void AssertGrade(char expected, char actual, string why)
        {
            Assert(actual == expected, $"{why} must grade {expected}, got {actual}.");
        }

        // Every field away from its default in one sample or the other, every bool both ways.
        internal static QuotaRoundEndReport SampleRoundEndReport(bool flags)
        {
            return new QuotaRoundEndReport
            {
                HasContract = flags,
                ContractType = 7,
                Completed = !flags,
                RewardApplied = flags,
                RewardAmount = 240,
                UsesExactQuotaCredit = !flags,
                SuccessfulBurnValue = 315,
                PenaltyApplied = flags,
                PenaltyAmount = 96,
                QuotaBeforeModifiers = 1200,
                NewQuota = 1380,
                DirectivePercent = -20,
                RevisedQuota = 1128,
                HazardPayApplied = !flags,
                HazardPayWeather = "Eclipsed",
                HazardPayPercent = 10,
                HazardPayAmount = 120,
                CrewLossCaptured = flags,
                CrewLossPlayersDead = 2,
                CrewLossBodiesInsured = 1,
                CrewLossPlayerCount = 4,
                CrewLossPenaltyFraction = 0.24f,
                CrewLossPenaltyAmount = 288,
                Ownership = flags ? QuotaMathOwnership.Decide(true, true) : QuotaMathOwnership.Decide(true, false),
                Grade = flags ? "B" : "S",
                SideObjectivesAvailable = 3,
                SideObjectivesCompleted = 1,
                Receipts = flags
                    ? new[]
                    {
                        ContractEffectReceipt.Applied(
                            new ContractEffect(ContractEffectKind.QuotaPercent, 15d), ContractEffectDirection.Reward, 15d),
                        ContractEffectReceipt.Owed(
                            new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Walkie-talkie", "Walkie-talkie"),
                            ContractEffectDirection.Reward),
                    }
                    : new[]
                    {
                        ContractEffectReceipt.Applied(
                            new ContractEffect(ContractEffectKind.Credits, 300d), ContractEffectDirection.Penalty, 180d),
                        ContractEffectReceipt.Suppressed(
                            new ContractEffect(ContractEffectKind.QuotaFlat, 120d), ContractEffectDirection.Penalty),
                    },
            };
        }

        // One receipt of each kind, direction and status: a fractional planned percent applied short, the
        // other amounts applied short where the kind can be, a target's label differing from its id.
        private static ContractEffectReceipt SampleReceipt(
            ContractEffectKind kind, ContractEffectDirection direction, ContractEffectStatus status)
        {
            ContractEffect effect;
            double applied;
            switch (kind)
            {
                case ContractEffectKind.QuotaPercent:
                    effect = new ContractEffect(kind, 12.5d);
                    applied = 7.37d;
                    break;
                case ContractEffectKind.QuotaFlat:
                    effect = new ContractEffect(kind, 340d);
                    applied = 210d;
                    break;
                case ContractEffectKind.Credits:
                    effect = new ContractEffect(kind, 275d);
                    applied = 120d;
                    break;
                case ContractEffectKind.NextLandingItem:
                    effect = new ContractEffect(kind, 3d, "ExtensionLadder", "Extension ladder");
                    applied = 3d;
                    break;
                case ContractEffectKind.Xp:
                    effect = new ContractEffect(kind, 250d);
                    applied = 250d;
                    break;
                default:
                    effect = new ContractEffect(kind, 1d, "WiderShip", "Wider Ship");
                    applied = 1d;
                    break;
            }

            switch (status)
            {
                case ContractEffectStatus.Applied:
                    return ContractEffectReceipt.Applied(effect, direction, applied);
                case ContractEffectStatus.Owed:
                    return ContractEffectReceipt.Owed(effect, direction);
                case ContractEffectStatus.Suppressed:
                    return ContractEffectReceipt.Suppressed(effect, direction);
                default:
                    return ContractEffectReceipt.Rejected(effect, direction);
            }
        }

        // The payload up to where its receipts tail starts. A report without receipts still ends in an
        // empty block - length 1, count 0 - then the math byte, so the math byte has a fixed place to start.
        internal static byte[] ReceiptsTailPrefix(QuotaRoundEndReport report)
        {
            report.Receipts = null;
            byte[] payload = WriteRoundEndReport(report);
            int tail = payload.Length - 4;
            Assert(tail > 0 && payload[tail] == 1 && payload[tail + 1] == 0 && payload[tail + 2] == 0,
                "[1702-S2b-W2] A report without receipts must still end in an empty receipts block (ushort length 1, count 0) before the math byte.");
            var prefix = new byte[tail];
            Array.Copy(payload, prefix, tail);
            return prefix;
        }

        // One receipt as QuotaRoundEndReportCodec documents the block: kind, direction, status, the planned and applied
        // amounts in hundredths (little-endian ints), the label's length (labelLength, when given, overrides it) and
        // its bytes.
        internal static byte[] HandReceipt(
            int kind, int direction, int status, int plannedHundredths, int appliedHundredths, string label, int labelLength = -1)
        {
            var bytes = new List<byte> { (byte)kind, (byte)direction, (byte)status };
            AddInt32(bytes, plannedHundredths);
            AddInt32(bytes, appliedHundredths);
            bytes.Add((byte)(labelLength >= 0 ? labelLength : label.Length));
            foreach (char character in label)
                bytes.Add((byte)character);
            return bytes.ToArray();
        }

        internal static byte[] HandBlock(int count, params byte[][] receipts)
        {
            var bytes = new List<byte> { (byte)count };
            foreach (byte[] receipt in receipts)
                bytes.AddRange(receipt);
            return bytes.ToArray();
        }

        private static void AddInt32(List<byte> bytes, int value)
        {
            bytes.Add((byte)value);
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)(value >> 16));
            bytes.Add((byte)(value >> 24));
        }

        internal static byte[] WithReceiptsBlock(byte[] prefix, byte[] block, int declaredLength)
        {
            var bytes = new List<byte>(prefix) { (byte)declaredLength, (byte)(declaredLength >> 8) };
            bytes.AddRange(block);
            return bytes.ToArray();
        }

        // The payload's receipts, after checking that reading it neither threw nor touched any other field.
        private static ContractEffectReceipt[] ReadReceiptsPayload(byte[] payload, QuotaRoundEndReport sentWithoutReceipts, string what)
        {
            QuotaRoundEndReport received;
            try
            {
                received = ReadRoundEndReport(payload, payload.Length);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"[1702-S2b-W3] A receipts block with {what} must never throw ({ex.GetType().Name}: {ex.Message}).");
            }

            Assert(received.Receipts != null, $"[1702-S2b-W3] A receipts block with {what} must read as an array, never null.");
            QuotaRoundEndReport others = received;
            others.Receipts = Array.Empty<ContractEffectReceipt>();
            AssertSameRoundEndReport(sentWithoutReceipts, others, $"[1702-S2b-W3] A receipts block with {what}");
            return received.Receipts;
        }

        private static void AssertNoReceipts(byte[] prefix, byte[] block, QuotaRoundEndReport sentWithoutReceipts, string what)
        {
            ContractEffectReceipt[] receipts = ReadReceiptsPayload(
                WithReceiptsBlock(prefix, block, block.Length), sentWithoutReceipts, what);
            Assert(receipts.Length == 0,
                $"[1702-S2b-W3] A receipts block with {what} must read as no receipts at all, got {receipts.Length}.");
        }

        internal static byte[] WriteRoundEndReport(QuotaRoundEndReport report)
        {
            var writer = new FastBufferWriter(128);
            QuotaRoundEndReportCodec.Write(ref writer, report);
            return writer.ToArray();
        }

        // The payload cut to (or padded with non-zero bytes out to) length.
        internal static QuotaRoundEndReport ReadRoundEndReport(byte[] payload, int length)
        {
            var bytes = new byte[length];
            for (int i = 0; i < length; i++)
                bytes[i] = i < payload.Length ? payload[i] : (byte)(0x41 + i % 7);

            var reader = new FastBufferReader(bytes);
            return QuotaRoundEndReportCodec.Read(ref reader);
        }

        internal static QuotaRoundEndReport RoundTrip(QuotaRoundEndReport report)
        {
            byte[] payload = WriteRoundEndReport(report);
            return ReadRoundEndReport(payload, payload.Length);
        }

        internal static void AssertSameRoundEndReport(QuotaRoundEndReport expected, QuotaRoundEndReport actual, string what)
        {
            foreach (FieldInfo field in typeof(QuotaRoundEndReport).GetFields(
                         BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object sent = field.GetValue(expected);
                object read = field.GetValue(actual);
                if (field.FieldType == typeof(ContractEffectReceipt[]))
                {
                    AssertSameReceipts((ContractEffectReceipt[])sent, (ContractEffectReceipt[])read, $"{what}: {field.Name}");
                    continue;
                }

                Assert(Equals(sent, read), $"{what}: {field.Name} must read back as '{sent}', got '{read}'.");
            }
        }

        // Null sent is none; what a client can see of each receipt must arrive as sent, its target's label
        // standing in for the target id too.
        private static void AssertSameReceipts(ContractEffectReceipt[] expected, ContractEffectReceipt[] actual, string what)
        {
            ContractEffectReceipt[] sent = expected ?? Array.Empty<ContractEffectReceipt>();
            Assert(actual != null, $"{what} must read back as an array, never null.");
            Assert(actual.Length == sent.Length, $"{what}: {sent.Length} receipts were sent, {actual.Length} read back.");
            for (int i = 0; i < sent.Length; i++)
            {
                ContractEffectReceipt want = sent[i];
                ContractEffectReceipt got = actual[i];
                Assert(got.Planned.Kind == want.Planned.Kind && got.Direction == want.Direction && got.Status == want.Status
                       && got.Planned.Amount == want.Planned.Amount && got.AppliedAmount == want.AppliedAmount
                       && got.Planned.TargetLabel == want.Planned.TargetLabel && got.Planned.TargetId == want.Planned.TargetLabel,
                    $"{what}[{i}] must read back as {DescribeReceipt(want)}, got {DescribeReceipt(got)}.");
            }
        }

        private static string DescribeReceipt(ContractEffectReceipt receipt)
        {
            return $"{receipt.Status} {receipt.Direction} {receipt.Planned.Kind} {receipt.Planned.Amount}->{receipt.AppliedAmount} "
                + $"'{receipt.Planned.TargetId}'/'{receipt.Planned.TargetLabel}'";
        }

        // Sibling plugins put employee facts in the Notes column instead of drawing
        // their own overlay onto the report canvas.
        private static void AcceptsExternalPlayerNoteContributions()
        {
            PerformanceReportNoteContributions.Clear();
            Assert(PerformanceReportNoteContributions.ForPlayer(0).Count == 0, "Cleared contributions should be empty.");
            PerformanceReportNoteContributions.Contribute(0, 60, "* Defused two live bombs during the operation.");
            PerformanceReportNoteContributions.Contribute(-1, 60, "* Rejected.");
            PerformanceReportNoteContributions.Contribute(0, 60, "   ");
            Assert(PerformanceReportNoteContributions.ForPlayer(0).Count == 1,
                "Only well-formed contributions for a real player slot should be kept.");
            Assert(PerformanceReportNoteContributions.ForPlayer(3).Count == 0,
                "Contributions must not bleed into other player slots.");
            PerformanceReportNoteContributions.Clear();
        }

        // Each breaker zone and the full restore read as one act line, and every LGU kind has report wording.
        private static void WritesOneLinePerActOnTheReport()
        {
            Assert(PerformanceReportWording.DescribeAct(ContractProgressionEventKind.BlackoutBreakerRestored, false, 1)
                       == "Restored the breaker box"
                   && PerformanceReportWording.DescribeAct(ContractProgressionEventKind.BlackoutBreakerRestored, false, 2)
                       == "Restored 2 breaker boxes",
                "The breaker line must read 'Restored the breaker box' / 'Restored N breaker boxes', in Lawson's words.");
            Assert(PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutAuditRestored, false)
                       == PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutBreakerRestored, false)
                   && PerformanceReportWording.IsCompletionMarker(ContractProgressionEventKind.BlackoutAuditRestored),
                "The full restore must merge into the breaker line without counting as another breaker.");
            Assert(PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutAuditRestored, true)
                       != PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutBreakerRestored, false)
                   && PerformanceReportWording.IsAuditLeverSource("audit lever")
                   && !PerformanceReportWording.IsAuditLeverSource("host zone snapshot"),
                "Only the audit lever - which is not a breaker - keeps a line of its own.");

            // The ten LGU kinds must reach the report: with no wording the event is published and
            // rewarded but silently produces no line.
            ContractProgressionEventKind[] lguKinds =
            {
                ContractProgressionEventKind.LguLaptopLogin, ContractProgressionEventKind.LguDataRecovered,
                ContractProgressionEventKind.LguHoardingBugExterminated, ContractProgressionEventKind.LguNestDestroyed,
                ContractProgressionEventKind.LguScavengerTreated, ContractProgressionEventKind.LguScavengerRecovered,
                ContractProgressionEventKind.LguRitualItemPlaced, ContractProgressionEventKind.LguDemonIdentified,
                ContractProgressionEventKind.LguWireCut, ContractProgressionEventKind.LguDeviceDefused
            };
            foreach (ContractProgressionEventKind kind in lguKinds)
            {
                Assert(PerformanceReportWording.DescribeAct(kind, false, 1).Length > 0,
                    $"ContractProgressionEventKind.{kind} has no report wording, so its credit never reaches a note line.");
            }
        }

        // An act line says what the player did - verb first, past
        // tense, no trailing period - and a repeat count reads inside the sentence except on the
        // two kinds that keep a trailing "xN". The wording lives in the engine-free
        // PerformanceReportWording, so this runs it rather than reading it back as source text.
        private static void SpeaksActLinesAsWhatThePlayerDid()
        {
            // Kind, audit-lever variant, whether the count sits inside the sentence, and the line
            // at one act and at three. This is the approved table, verbatim.
            (ContractProgressionEventKind Kind, bool Lever, bool CountInLabel, string One, string Three)[] table =
            {
                (ContractProgressionEventKind.BlackoutBreakerRestored, false, true, "Restored the breaker box", "Restored 3 breaker boxes"),
                (ContractProgressionEventKind.BlackoutAuditRestored, false, true, "Restored the breaker box", "Restored 3 breaker boxes"),
                (ContractProgressionEventKind.BlackoutAuditRestored, true, true, "Pulled the audit lever", "Pulled the audit lever"),
                (ContractProgressionEventKind.WhistleblowerSighted, false, false, "Spotted the witness", "Spotted the witness"),
                (ContractProgressionEventKind.WhistleblowerNeutralized, false, false, "Neutralized the witness", "Neutralized the witness"),
                (ContractProgressionEventKind.SurveyDronePlaced, false, true, "Planted a survey beacon", "Planted 3 survey beacons"),
                (ContractProgressionEventKind.ShadowRaidDrillAttached, false, false, "Mounted the breach drill", "Mounted the breach drill"),
                (ContractProgressionEventKind.ShadowRaidDrillCompleted, false, false, "Cracked the container", "Cracked the container"),
                (ContractProgressionEventKind.ShadowRaidHardDriveRecovered, false, false, "Recovered the hard drive", "Recovered the hard drive"),
                (ContractProgressionEventKind.ContainmentBreachWaveSurvived, false, true, "Survived wave 1", "Survived wave 3"),
                (ContractProgressionEventKind.PestControlCompleted, false, true, "Trapped a specimen", "Trapped 3 specimens"),
                (ContractProgressionEventKind.PestControlCapture, false, true, "Trapped a specimen", "Trapped 3 specimens"),
                (ContractProgressionEventKind.WasteDisposalCompleted, false, false, "Fired the incinerator", "Fired the incinerator"),
                (ContractProgressionEventKind.WasteDisposalRepaired, false, false, "Fixed the incinerator", "Fixed the incinerator"),
                (ContractProgressionEventKind.LguLaptopLogin, false, false, "Crew logged into laptop", "Crew logged into laptop"),
                (ContractProgressionEventKind.LguDataRecovered, false, false, "Crew pulled survey data", "Crew pulled survey data"),
                (ContractProgressionEventKind.LguHoardingBugExterminated, false, true, "Culled 1 hoarding bug", "Culled 3 hoarding bugs"),
                (ContractProgressionEventKind.LguNestDestroyed, false, false, "Crew destroyed bug nest", "Crew destroyed bug nest"),
                (ContractProgressionEventKind.LguScavengerTreated, false, false, "Crew treated scavenger", "Crew treated scavenger"),
                (ContractProgressionEventKind.LguScavengerRecovered, false, false, "Crew carried scavenger", "Crew carried scavenger"),
                (ContractProgressionEventKind.LguRitualItemPlaced, false, true, "Crew placed 1 ritual item", "Crew placed 3 ritual items"),
                (ContractProgressionEventKind.LguDemonIdentified, false, false, "Crew identified demon", "Crew identified demon"),
                (ContractProgressionEventKind.LguWireCut, false, true, "Crew cut 1 device wire", "Crew cut 3 device wires"),
                (ContractProgressionEventKind.LguDeviceDefused, false, false, "Crew defused the device", "Crew defused the device"),
            };

            foreach ((ContractProgressionEventKind kind, bool lever, bool countInLabel, string one, string three) in table)
            {
                Assert(PerformanceReportWording.DescribeAct(kind, lever, 1) == one,
                    $"{kind} at one act must read '{one}', got '{PerformanceReportWording.DescribeAct(kind, lever, 1)}'.");
                Assert(PerformanceReportWording.DescribeAct(kind, lever, 3) == three,
                    $"{kind} at three acts must read '{three}', got '{PerformanceReportWording.DescribeAct(kind, lever, 3)}'.");

                // Wave survival is a milestone the high-water path flags itself; every other row
                // must agree with the one list the note build reads.
                Assert(kind == ContractProgressionEventKind.ContainmentBreachWaveSurvived
                       || PerformanceReportWording.CountIsInsideLabel(kind) == countInLabel,
                    $"{kind} disagrees with CountIsInsideLabel, so its rendered count would double or vanish.");

                string lineOne = PerformanceReportWording.BuildActLine(">", kind, lever, 1, countInLabel);
                string lineThree = PerformanceReportWording.BuildActLine(">", kind, lever, 3, countInLabel);
                Assert(lineOne == "> " + one, $"{kind} at one act must render '> {one}', got '{lineOne}'.");
                Assert(lineThree == "> " + three + (countInLabel ? string.Empty : " x3"),
                    $"{kind} at three acts must render the count once, got '{lineThree}'.");
                Assert(!lineOne.EndsWith(".", StringComparison.Ordinal) && !lineThree.EndsWith(".", StringComparison.Ordinal),
                    $"{kind} must render without a trailing period.");
            }

            // The payload line counts seconds, not acts, and follows the same no-period rule.
            Assert(PerformanceReportWording.BuildPayloadLine(">", "2m 37s") == "> Piloted the cart 2m 37s",
                "The payload line must read '> Piloted the cart 2m 37s'.");

            // Merging is by the count-independent key. Exactly two pairs may share one: the two
            // Pest Control captures, and the breaker with its full restore. Anything else sharing
            // a key would silently fold two different acts into one line.
            var owners = new Dictionary<string, ContractProgressionEventKind>(StringComparer.OrdinalIgnoreCase);
            foreach (ContractProgressionEventKind kind in Enum.GetValues(typeof(ContractProgressionEventKind)))
            {
                string key = PerformanceReportWording.MergeKey(kind, false);
                if (key.Length == 0)
                    continue;

                if (owners.TryGetValue(key, out ContractProgressionEventKind owner))
                {
                    bool pestPair = owner == ContractProgressionEventKind.PestControlCompleted
                                    && kind == ContractProgressionEventKind.PestControlCapture;
                    bool breakerPair = owner == ContractProgressionEventKind.BlackoutAuditRestored
                                       && kind == ContractProgressionEventKind.BlackoutBreakerRestored;
                    Assert(pestPair || breakerPair,
                        $"{kind} and {owner} share the merge key '{key}', so two different acts would land on one line.");
                    continue;
                }

                owners[key] = kind;
            }

            Assert(PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutAuditRestored, true)
                   != PerformanceReportWording.MergeKey(ContractProgressionEventKind.BlackoutBreakerRestored, false),
                "The audit lever is not a breaker, so it must not merge into the breaker line.");

            // Crew-wide outcomes and the Blacksite departure are stated by the CONTRACT cell, so
            // they must stay unnamed: an empty line is what makes the report drop them. The
            // side objectives (kinds 30-32) are not contract acts, so DescribeAct has no wording for
            // them: a completed or claimed side objective's Notes line is worded by
            // PerformanceReportWording.DescribeSideObjective instead (its rows are in
            // tests/ContractProgressionEventRegression), and a step stays silent. A contract's reward XP
            // (kind 33) is crew-wide reward XP, not an act, so it has no act line either, and neither
            // has the Survey beacons-in-ship fact (kind 34), which no player did.
            ContractProgressionEventKind[] silentKinds =
            {
                ContractProgressionEventKind.ContractCompleted,
                ContractProgressionEventKind.ContractFailed,
                ContractProgressionEventKind.BlacksiteObjectiveDeparted,
                ContractProgressionEventKind.PayloadPilotSeconds,
                ContractProgressionEventKind.SideObjectiveStepCompleted,
                ContractProgressionEventKind.SideObjectiveCompleted,
                ContractProgressionEventKind.SideObjectiveRewardClaimed,
                ContractProgressionEventKind.ContractRewardXp,
                ContractProgressionEventKind.SurveyBeaconsInShip
            };
            foreach (ContractProgressionEventKind silent in silentKinds)
            {
                Assert(PerformanceReportWording.DescribeAct(silent, false, 2).Length == 0
                       && PerformanceReportWording.BuildActLine(">", silent, false, 2, false).Length == 0,
                    $"{silent} must produce no act line of its own.");
            }

            // Every kind is either worded in the table or deliberately silent, so a new kind cannot
            // reach the report (or miss it) without a decision here.
            foreach (ContractProgressionEventKind kind in Enum.GetValues(typeof(ContractProgressionEventKind)))
            {
                Assert(Array.Exists(table, row => row.Kind == kind) || Array.IndexOf(silentKinds, kind) >= 0,
                    $"{kind} is neither in the act wording table nor in the silent list.");
            }

            // No kind, at any count or source, may fall back into the retired noun-first register.
            foreach (ContractProgressionEventKind kind in Enum.GetValues(typeof(ContractProgressionEventKind)))
            {
                for (int count = 1; count <= 3; count++)
                {
                    foreach (bool lever in new[] { false, true })
                    {
                        string line = PerformanceReportWording.DescribeAct(kind, lever, count);
                        Assert(!line.EndsWith(".", StringComparison.Ordinal),
                            $"{kind} must not end an act line with a period.");
                        foreach (string old in new[]
                                 {
                                     "Breaker box restored", "Power restored", "Whistleblower sighted",
                                     "Whistleblower neutralized", "Survey beacon planted", "Breach drill mounted",
                                     "Breach container drilled", "Hard drive recovered", "Specimen contained",
                                     "Waste incinerated",
                                     "Incinerator repaired", "Laptop login opened", "survey.db recovered",
                                     "Hoarding bug culled", "Bug nest destroyed", "Scavenger treated",
                                     "Scavenger carried aboard", "Ritual item placed", "Demon identified",
                                     "Device wire cut", "Device defused", "piloting the payload"
                                 })
                        {
                            Assert(!line.Contains(old, StringComparison.Ordinal),
                                $"{kind} still speaks the noun-first '{old}' at count {count}.");
                        }
                    }
                }
            }
        }

        private static void DecoratesNoteLinesWithCrossPluginXpAmounts()
        {
            PerformanceReportXpAmounts.Clear();
            Assert(PerformanceReportXpAmounts.IsEmpty,
                "A cleared sink must report itself empty.");

            const string scrapLine = "* Delivered $402 in scrap.";
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered),
                    scrapLine),
                "With no amounts recorded the line must come back untouched, character for character.");

            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered, 45);
            Assert(!PerformanceReportXpAmounts.IsEmpty, "A recorded amount must make the sink non-empty.");
            Assert(PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered)
                    == "* Delivered $402 in scrap. (45 XP)",
                "The recorded amount must decorate its own line.");

            // Right player only.
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 1, PerformanceReportXpAmounts.LineKeys.ScrapDelivered),
                    scrapLine),
                "An amount recorded for slot 0 must not decorate slot 1.");
            // Right line only.
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.CombatKills),
                    scrapLine),
                "An amount recorded for one line key must not decorate another.");
            // An unrecognised key is ignored, not rejected: a newer Upgrades against an
            // older Company degrades to plain prose.
            PerformanceReportXpAmounts.RecordAmount(0, "not.a.real.line", 900);
            Assert(PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered)
                    == "* Delivered $402 in scrap. (45 XP)",
                "An unrecognised line key must be ignored, never folded onto a known line.");
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.CombatKills) == 0,
                "An unknown key must not leak onto another line.");

            // Repeat grants for one line sum into a single suffix.
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered, 5);
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered) == 50,
                "Repeat grants for the same line must sum.");

            // Junk input is dropped rather than thrown.
            PerformanceReportXpAmounts.RecordAmount(-1, PerformanceReportXpAmounts.LineKeys.CombatKills, 10);
            PerformanceReportXpAmounts.RecordAmount(0, "   ", 10);
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.CombatKills, 0);
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.CombatKills, -10);
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.CombatKills) == 0,
                "Non-positive amounts must never produce a suffix.");

            Assert(PerformanceReportXpAmounts.SubObjective("SurveyDronePlaced") == "subobjective.surveydroneplaced",
                "Sub-objective keys are the lower-cased event kind name behind a stable prefix.");
            Assert(PerformanceReportXpAmounts.SubObjective(null) == string.Empty,
                "A missing kind name must not produce a half-formed key.");

            PerformanceReportXpAmounts.Clear();
            Assert(PerformanceReportXpAmounts.IsEmpty && PerformanceReportXpAmounts.AmountFor(0,
                       PerformanceReportXpAmounts.LineKeys.ScrapDelivered) == 0,
                "Clear must drop every amount so nothing leaks into the next round.");

            BudgetsTheXpSuffixOutOfUnboundedExternalNotes();

            // Crew-wide contract outcomes get no per-player line, so
            // they must stay unnamed by the act wording and undecorated.
            Assert(PerformanceReportWording.DescribeAct(ContractProgressionEventKind.ContractCompleted, false, 1).Length == 0
                   && PerformanceReportWording.DescribeAct(ContractProgressionEventKind.ContractFailed, false, 1).Length == 0,
                "Contract completion and failure must remain without a per-player note to decorate.");

            // These kinds must reach the report at all before they can be decorated.
            foreach (ContractProgressionEventKind kind in new[]
                     {
                         ContractProgressionEventKind.ContainmentBreachWaveSurvived,
                         ContractProgressionEventKind.ShadowRaidHardDriveRecovered,
                         ContractProgressionEventKind.WasteDisposalRepaired,
                         ContractProgressionEventKind.PestControlCapture
                     })
            {
                Assert(PerformanceReportWording.DescribeAct(kind, false, 1).Length > 0,
                    $"The act wording must name {kind}, or the reward never shows in the report.");
            }
        }

        // Y4NGZUpgrades pays side-objective XP under kind-only keys, so a key cannot say
        // which objective it was for. Each kind's amount decorates the player's first side-objective
        // line that kind fed (Notes candidate order); a second objective in the round reads none of it.
        private static void AllotsKindOnlySideObjectiveXpToOneLinePerPlayer()
        {
            const ContractProgressionEventKind completedKind = ContractProgressionEventKind.SideObjectiveCompleted;
            const ContractProgressionEventKind claimedKind = ContractProgressionEventKind.SideObjectiveRewardClaimed;
            const string completedKey = "subobjective.sideobjectivecompleted";
            const string claimedKey = "subobjective.sideobjectiverewardclaimed";

            // The cross-plugin contract: Upgrades records under SubObjective(kind.ToString()).
            Assert(PerformanceReportXpAmounts.SubObjective(completedKind.ToString()) == completedKey
                   && PerformanceReportXpAmounts.SubObjective(claimedKind.ToString()) == claimedKey,
                "The side-objective XP keys are the kind-only subobjective.sideobjectivecompleted and "
                + "subobjective.sideobjectiverewardclaimed Y4NGZUpgrades records under.");

            PerformanceReportXpAmounts.Clear();
            try
            {
                PerformanceReportXpAmounts.RecordAmount(0, completedKey, 20);
                PerformanceReportXpAmounts.RecordAmount(0, claimedKey, 5);
                PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.CrewWidePrefix + completedKey, 40);
                PerformanceReportXpAmounts.RecordAmount(1, PerformanceReportXpAmounts.LineKeys.CrewWidePrefix + completedKey, 40);

                var spent = new HashSet<ContractProgressionEventKind>();
                int wesley = PerformanceReportWording.TakeSideObjectiveXp(0, Kinds(completedKind, claimedKind), spent);
                int wreck = PerformanceReportWording.TakeSideObjectiveXp(0, Kinds(completedKind), spent);
                Assert(wesley == 25,
                    $"A line fed by the completion and the claim reads both amounts, 20 + 5, and no crew share (read {wesley}).");
                Assert(wreck == 0,
                    $"A second side-objective line fed by the completion in the same round reads 0, not the same 20 again (read {wreck}).");

                // Allotted per kind, not per line: a claim-only line first takes the claim, and the
                // completion still goes to the next line it fed.
                spent = new HashSet<ContractProgressionEventKind>();
                int claimOnly = PerformanceReportWording.TakeSideObjectiveXp(0, Kinds(claimedKind), spent);
                int both = PerformanceReportWording.TakeSideObjectiveXp(0, Kinds(completedKind, claimedKind), spent);
                Assert(claimOnly == 5 && both == 20,
                    $"Each kind's amount goes to the first line that kind fed (read {claimOnly} then {both}, wanted 5 then 20).");

                int crewOnly = PerformanceReportWording.TakeSideObjectiveXp(
                    1, Kinds(completedKind, claimedKind), new HashSet<ContractProgressionEventKind>());
                Assert(crewOnly == 0,
                    $"A crew.subobjective.sideobjectivecompleted share decorates no side-objective line (read {crewOnly}).");

                int nothing = PerformanceReportWording.TakeSideObjectiveXp(
                    2, Kinds(completedKind, claimedKind), new HashSet<ContractProgressionEventKind>());
                Assert(nothing == 0,
                    $"A player with no side-objective XP recorded reads 0, an undecorated line (read {nothing}).");
            }
            finally
            {
                PerformanceReportXpAmounts.Clear();
            }

            static HashSet<ContractProgressionEventKind> Kinds(params ContractProgressionEventKind[] kinds)
            {
                return new HashSet<ContractProgressionEventKind>(kinds);
            }
        }

        // A contributed note is the one note text this repo does not author, and
        // PerformanceReportNoteContributions only trims it - it never counts words. Capping
        // it at twelve and THEN appending the suffix rendered fourteen words. The two source
        // assertions above pin the production code to the rule this exercises: cap the prose
        // at twelve minus the suffix, then decorate.
        private static void BudgetsTheXpSuffixOutOfUnboundedExternalNotes()
        {
            PerformanceReportXpAmounts.Clear();
            PerformanceReportNoteContributions.Clear();

            const string twelveWordNote =
                "* Retrieved Aldo's body from the far side of the main facility";
            PerformanceReportNoteContributions.Contribute(2, 60, twelveWordNote);
            Assert(WordCount(twelveWordNote) == 12, "The fixture must sit exactly on the old cap.");

            PerformanceReportXpAmounts.RecordAmount(2, PerformanceReportXpAmounts.LineKeys.EmployeeRecord, 45);

            string contributed = PerformanceReportNoteContributions.ForPlayer(2)[0].Text;
            int amount = PerformanceReportXpAmounts.AmountFor(2, PerformanceReportXpAmounts.LineKeys.EmployeeRecord);
            Assert(amount == 45, "The contributed note's slot must find its recorded amount.");

            string suffix = PerformanceReportXpAmounts.FormatSuffix(amount);
            int budget = 12 - WordCount(suffix);
            Assert(budget == 10, "A two-word suffix must leave ten words of prose.");

            string rendered = CapWords(contributed, budget) + suffix;
            Assert(WordCount(rendered) <= 12,
                $"A decorated external note rendered at {WordCount(rendered)} words: '{rendered}'.");
            Assert(rendered.EndsWith(" (45 XP)", StringComparison.Ordinal),
                "Truncation must not cost the note its decoration.");

            // Undecorated, the same note keeps the full twelve.
            PerformanceReportXpAmounts.Clear();
            int plainBudget = 12 - WordCount(string.Empty);
            Assert(CapWords(contributed, plainBudget) == twelveWordNote,
                "An undecorated line must still be allowed all twelve words.");

            PerformanceReportNoteContributions.Clear();
            PerformanceReportXpAmounts.Clear();
        }

        private static int WordCount(string text)
        {
            return string.IsNullOrWhiteSpace(text)
                ? 0
                : text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static string CapWords(string text, int limit)
        {
            string[] words = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length <= limit ? text : string.Join(" ", words, 0, limit);
        }

        // Vanilla sizes itemSalesPercentages once and then indexes it blind. A shop
        // item added afterwards throws out of PassTimeToNextDay, killing EndOfGame
        // before SetShipReadyToLand - which strands the ship with routing denied.
        private static void KeepsItemSalesPercentagesWideEnough()
        {
            int[] vanilla = { 100, 90, 100, 80, 100 }; // 3 items + 2 vehicles

            Assert(TerminalSalesMath.BuildExpanded(vanilla, 3, 2) == null,
                "An already-wide array must not be rebuilt.");

            int[] afterTwoNewItems = TerminalSalesMath.BuildExpanded(vanilla, 5, 2);
            Assert(afterTwoNewItems != null && afterTwoNewItems.Length == 7,
                "The array must cover every item and vehicle.");
            Assert(afterTwoNewItems[1] == 90 && afterTwoNewItems[3] == 80,
                "Known percentages must survive the widening.");
            Assert(afterTwoNewItems[5] == 100 && afterTwoNewItems[6] == 100,
                "New slots default to full price.");

            int[] appended = TerminalSalesMath.BuildWithAppendedItem(vanilla, 3, 2);
            Assert(appended.Length == 6, "Appending one item adds exactly one slot.");
            Assert(appended[1] == 90, "Item percentages before the insert stay put.");
            Assert(appended[3] == 100, "The appended item starts at full price.");
            Assert(appended[4] == 80 && appended[5] == 100,
                "Vehicle percentages shift up with their block instead of being overwritten.");

            int[] fromEmpty = TerminalSalesMath.BuildWithAppendedItem(null, 0, 0);
            Assert(fromEmpty.Length == 1 && fromEmpty[0] == 100,
                "A null array must still produce a usable slot for the new item.");
        }

        private static void PreservesQuietPlayerGap()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                4,
                new[]
                {
                    new IndexedPerformanceNote(0, "host facts"),
                    new IndexedPerformanceNote(1, string.Empty),
                    new IndexedPerformanceNote(2, "third-player facts")
                });

            Assert(slots.Count == 4, "Expected all four HUD slots.");
            Assert(slots[0] == "host facts", "Host note moved slots.");
            Assert(slots[1] == string.Empty, "Quiet player slot was compacted away.");
            Assert(slots[2] == "third-player facts", "Third player's note shifted to the wrong name.");
            Assert(slots[3] == null, "Missing player slot should remain untouched.");
        }

        private static void ExpandsForLargePlayerIndex()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                2,
                new[] { new IndexedPerformanceNote(5, "sixth-player facts") });

            Assert(slots.Count == 6, "MoreCompany-sized player index was truncated.");
            Assert(slots[5] == "sixth-player facts", "Expanded player slot lost its note.");
        }

        private static void IgnoresInvalidPlayerIndex()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                2,
                new[] { new IndexedPerformanceNote(-1, "invalid") });

            Assert(slots.Count == 2, "Invalid index changed slot count.");
            Assert(slots[0] == null && slots[1] == null, "Invalid note was assigned to a player.");
        }

        // Vanilla seeds slots with a bare "Notes: " header. Capturing that as foreign
        // body text would stack a second header once our writer prepended its own.
        private static void StripsHeaderOnlySlots()
        {
            Assert(PerformanceReportNoteSlots.StripHudHeader("Notes: ") == string.Empty,
                "A header-only slot must strip to empty, not survive as body text.");
            Assert(PerformanceReportNoteSlots.StripHudHeader("Notes: \n") == string.Empty,
                "A header with a trailing newline and no body must strip to empty.");
            Assert(PerformanceReportNoteSlots.StripHudHeader("Notes: \n* Cause of death: mauled.")
                    == "* Cause of death: mauled.",
                "A foreign note under the header must keep its body.");
            Assert(PerformanceReportNoteSlots.StripHudHeader("* No header line at all.")
                    == "* No header line at all.",
                "A headerless single-line note is body text, not a header.");
        }

        // The report-to-XP hand-off has one pure owner. These rows drive it on the
        // round-end timelines - R1 (every player dead) and R2 (a report
        // still open 25 s in) - and call it exactly as the Harmony prefixes
        // do: a request the hand-off does not take runs on the spot.
        private static void XpHandoffQueuesTheUpgradesCallWhileTheReportIsActive()
        {
            var ran = new List<string>();
            var handoff = new ReportXpHandoff(_ => { }, _ => { });
            Action markReady = () => ran.Add("mark");
            Action showRoundXp = () => ran.Add("invoke");

            handoff.OpenReport(409.68f);
            bool queued = handoff.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 419.41f);
            if (!queued)
                showRoundXp();

            Assert(queued, "An XP request under an open report must be queued, not run.");
            Assert(!handoff.Tick(boxVisible: true, 419.51f),
                "A visible level box must not hand off while the report is still open.");
            Assert(ran.Count == 0, "Nothing may run while the report is open.");
            Assert(handoff.HoldsPresentation, "The hold must stay up while the report is open.");
        }

        private static void XpHandoffMarksReadyThenInvokesInTheSameTickAfterClose()
        {
            var ran = new List<string>();
            ReportXpHandoff handoff = null;
            bool holdSeenByMark = true;
            bool holdSeenByInvoke = true;
            handoff = new ReportXpHandoff(_ => { }, _ => { });
            Action markReady = () => { holdSeenByMark = handoff.HoldsPresentation; ran.Add("mark"); };
            Action showRoundXp = () => { holdSeenByInvoke = handoff.HoldsPresentation; ran.Add("invoke"); };

            // R1: report open at 409.68, Upgrades' request at 419.41 (t=9), report closed at
            // 422.30, level box first visible at 422.90.
            handoff.OpenReport(409.68f);
            TickFramesWithoutHandoff(handoff, 409.78f, 419.41f, boxVisible: false);
            if (!handoff.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 419.41f))
                showRoundXp();
            TickFramesWithoutHandoff(handoff, 419.51f, 422.30f, boxVisible: false);
            handoff.CloseReport(422.30f);
            TickFramesWithoutHandoff(handoff, 422.30f, 422.90f, boxVisible: false);
            Assert(ran.Count == 0, "Nothing may run before the closed report's level box is visible.");

            Assert(handoff.Tick(boxVisible: true, 422.90f), "The first visible frame after close must hand off.");
            Assert(Ran(ran, "mark", "invoke"),
                "The hand-off frame must run the ready mark and then the queued call, both inside that one Tick.");
            Assert(!holdSeenByMark && !holdSeenByInvoke,
                "The hold must already be down when the mark and the replayed call run, or Upgrades parks again.");
        }

        private static void XpHandoffNeverInvokesWhileTheHoldIsTrue()
        {
            var ran = new List<string>();
            var warnings = new List<string>();
            ReportXpHandoff handoff = null;
            bool ranUnderHold = false;
            handoff = new ReportXpHandoff(_ => { }, warnings.Add);
            Action markReady = () => { ranUnderHold |= handoff.HoldsPresentation; ran.Add("mark"); };
            Action showRoundXp = () => { ranUnderHold |= handoff.HoldsPresentation; ran.Add("invoke"); };

            // R2: report open at 1299.49 and still open at 1324.49, 25 s in, until 1326.61; the box stays
            // hidden to 1327.40 and shows at 1327.50.
            handoff.OpenReport(1299.49f);
            TickFramesWithoutHandoff(handoff, 1299.59f, 1324.49f, boxVisible: false);
            bool queued = handoff.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 1324.49f);
            if (!queued)
                showRoundXp();
            Assert(queued, "A request 25 s into a report that is still open must still be queued.");
            TickFramesWithoutHandoff(handoff, 1324.59f, 1326.61f, boxVisible: false);
            Assert(ran.Count == 0 && handoff.HoldsPresentation,
                "No clock may release the hold while the report is still open.");

            handoff.CloseReport(1326.61f);
            TickFramesWithoutHandoff(handoff, 1326.61f, 1327.45f, boxVisible: false);
            Assert(ran.Count == 0, "Nothing may run after close until the level box is visible.");
            Assert(handoff.Tick(boxVisible: true, 1327.50f), "The first visible frame after close must hand off.");
            Assert(Ran(ran, "mark", "invoke"), "The hand-off must run the mark and then the queued call.");
            Assert(!ranUnderHold, "Neither the mark nor the queued call may run while the hold is up.");
            Assert(warnings.Count == 0, "A clean hand-off must not warn.");

            int lateRuns = 0;
            Action lateShowRoundXp = () => lateRuns++;
            bool lateQueued = handoff.TryQueue("Y4NGZUpgrades", markReady, lateShowRoundXp, 1327.60f);
            if (!lateQueued)
                lateShowRoundXp();
            Assert(!lateQueued && lateRuns == 1, "A request after the hand-off must run at once, not be queued.");
        }

        private static void XpHandoffLogsAThrowingPresentationOnceAndReleasesTheHold()
        {
            var warnings = new List<string>();
            var handoff = new ReportXpHandoff(_ => { }, warnings.Add);
            Action throwingShowRoundXp = () => throw new TargetInvocationException(new InvalidOperationException("boom"));

            handoff.OpenReport(0f);
            if (!handoff.TryQueue("Y4NGZUpgrades", null, throwingShowRoundXp, 1f))
                throwingShowRoundXp();
            handoff.CloseReport(2f);
            Assert(handoff.Tick(boxVisible: true, 3f), "A throwing presentation must still complete the hand-off frame.");
            Assert(warnings.Count == 1, "A throwing presentation must be reported exactly once.");
            Assert(warnings[0].Contains("InvalidOperationException", StringComparison.Ordinal)
                    && warnings[0].Contains("boom", StringComparison.Ordinal),
                "The warning must name the exception the reflected call actually threw, not its wrapper.");
            Assert(!handoff.HoldsPresentation, "A throwing presentation must not leave the hold up.");
            int lateRuns = 0;
            Action lateShowRoundXp = () => lateRuns++;
            if (!handoff.TryQueue("Y4NGZUpgrades", null, lateShowRoundXp, 4f))
                lateShowRoundXp();
            Assert(lateRuns == 1, "After a throwing presentation the next request must run, not be queued.");

            var markWarnings = new List<string>();
            var throwingMark = new ReportXpHandoff(_ => { }, markWarnings.Add);
            bool invoked = false;
            Action markReady = () => throw new TargetInvocationException(new InvalidOperationException("mark boom"));
            Action showRoundXp = () => invoked = true;
            throwingMark.OpenReport(0f);
            if (!throwingMark.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 1f))
                showRoundXp();
            throwingMark.CloseReport(2f);
            throwingMark.Tick(boxVisible: true, 3f);
            Assert(invoked, "A throwing ready mark must not stop the queued call.");
            Assert(markWarnings.Count == 1 && markWarnings[0].Contains("mark boom", StringComparison.Ordinal),
                "A throwing ready mark must be reported once.");
        }

        private static void XpHandoffStillRunsVanillaLevelUpAfterTheReportWithoutUpgrades()
        {
            // SetPlayerLevelSmoothly is vanilla's only writer of the local level, so a queued
            // SetPlayerLevel that never runs loses the round's XP.
            var handoff = new ReportXpHandoff(_ => { }, _ => { });
            int levelUps = 0;
            Action setPlayerLevel = () => levelUps++;
            handoff.OpenReport(409.68f);
            bool queued = handoff.TryQueue("vanilla", null, setPlayerLevel, 418.68f);
            if (!queued)
                setPlayerLevel();
            Assert(queued && levelUps == 0, "Vanilla's level-up under the report must be queued.");
            handoff.CloseReport(422.30f);
            Assert(!handoff.Tick(boxVisible: false, 422.40f) && levelUps == 0,
                "Vanilla's level-up must wait for the level box.");
            Assert(handoff.Tick(boxVisible: true, 422.90f) && levelUps == 1,
                "Vanilla's level-up must run once the box is visible, with no ready mark to wait on.");
            Assert(!handoff.Tick(boxVisible: true, 423.00f) && levelUps == 1,
                "Vanilla's level-up must run exactly once.");

            var released = new ReportXpHandoff(_ => { }, _ => { });
            int releasedLevelUps = 0;
            Action releasedSetPlayerLevel = () => releasedLevelUps++;
            released.OpenReport(409.68f);
            if (!released.TryQueue("vanilla", null, releasedSetPlayerLevel, 418.68f))
                releasedSetPlayerLevel();
            Assert(!released.ReleaseWithoutWindow("endgame animator missing or inactive", 420.00f) && releasedLevelUps == 0,
                "Nothing may release the hold while the report is still open.");
            released.CloseReport(422.30f);
            Assert(released.ReleaseWithoutWindow("endgame animator left the stats state", 422.41f),
                "A level box that cannot show must release the hold.");
            Assert(releasedLevelUps == 1, "A release must still run vanilla's level-up once.");
            Assert(!released.HoldsPresentation
                    && !released.Tick(boxVisible: true, 422.90f)
                    && !released.ReleaseWithoutWindow("endgame animator left the stats state", 423.00f)
                    && releasedLevelUps == 1,
                "Vanilla's level-up must run exactly once after a release.");
        }

        private static void XpHandoffDefersTheFinesPanelUntilTheXpWindowCloses()
        {
            var ran = new List<string>();
            ReportXpHandoff handoff = null;
            bool windowSeenByFines = true;
            handoff = new ReportXpHandoff(_ => { }, _ => { });
            Action markReady = () => ran.Add("mark");
            Action showRoundXp = () => ran.Add("invoke");
            Action firePenalty = () => { windowSeenByFines = handoff.OwnsScreen; ran.Add("penalty"); };

            // R1, every player dead: report open at 409.68, XP request at 419.41 (t=9), vanilla's
            // displayPenalty at 422.41 (t=12), report closed at 422.90, box visible at 424.60,
            // stats clip played out at 427.00.
            handoff.OpenReport(409.68f);
            if (!handoff.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 419.41f))
                showRoundXp();
            bool deferred = handoff.TryDeferPenalty(firePenalty, 422.41f);
            if (!deferred)
                firePenalty();
            Assert(deferred && ran.Count == 0, "The fines trigger under the open report must be deferred, not fired.");

            handoff.CloseReport(422.90f);
            TickFramesWithoutHandoff(handoff, 423.00f, 424.60f, boxVisible: false);
            Assert(!handoff.FinishWindow("endgame stats clip finished", 424.50f) && ran.Count == 0,
                "The XP window cannot close before the hand-off, or the fines panel would cut in ahead of the XP.");
            Assert(handoff.Tick(boxVisible: true, 424.60f), "The first visible frame after close must hand off.");
            Assert(Ran(ran, "mark", "invoke"), "The hand-off must run the mark and the XP call, and not the fines panel yet.");
            Assert(handoff.OwnsScreen, "The XP window must outlive the hand-off frame.");

            Assert(handoff.FinishWindow("endgame stats clip finished", 427.00f), "The finished stats clip must close the XP window.");
            Assert(Ran(ran, "mark", "invoke", "penalty"), "The fines panel must fire once, after the XP.");
            Assert(!windowSeenByFines, "The re-fired trigger must see the window closed, or it is deferred again and lost.");
            Assert(!handoff.FinishWindow("endgame stats clip finished", 427.10f) && ran.Count == 3,
                "The deferred fines panel must fire exactly once.");
            int lateFines = 0;
            Action lateFirePenalty = () => lateFines++;
            if (!handoff.TryDeferPenalty(lateFirePenalty, 427.20f))
                lateFirePenalty();
            Assert(lateFines == 1 && !handoff.OwnsScreen, "After the window a fines trigger must play at once.");

            var releasedRan = new List<string>();
            var released = new ReportXpHandoff(_ => { }, _ => { });
            Action releasedMark = () => releasedRan.Add("mark");
            Action releasedShowRoundXp = () => releasedRan.Add("invoke");
            Action releasedFirePenalty = () => releasedRan.Add("penalty");
            released.OpenReport(409.68f);
            if (!released.TryQueue("Y4NGZUpgrades", releasedMark, releasedShowRoundXp, 419.41f))
                releasedShowRoundXp();
            if (!released.TryDeferPenalty(releasedFirePenalty, 422.41f))
                releasedFirePenalty();
            released.CloseReport(422.90f);
            Assert(released.ReleaseWithoutWindow("endgame animator left the stats state", 422.95f),
                "A level box that cannot show must release the hold.");
            Assert(Ran(releasedRan, "invoke", "penalty"),
                "A release must run the XP call with no ready mark, then the deferred fines panel.");
            Assert(!released.OwnsScreen && !released.HoldsPresentation, "A release must end the hold and the window.");
        }

        // Days left waits on a playing fines panel only when the hand-off deferred and fired it;
        // a round with a death and no report must keep vanilla's fines-then-days-left timing.
        private static void XpHandoffLeavesAVanillaFinesPanelAloneWithoutAReport()
        {
            var handoff = new ReportXpHandoff(_ => { }, _ => { });
            int fines = 0;
            Action firePenalty = () => fines++;

            // (a) No report opened: vanilla's displayPenalty at t=12 plays at once.
            if (!handoff.TryDeferPenalty(firePenalty, 412.00f))
                firePenalty();
            Assert(fines == 1 && !handoff.FiredDeferredPenalty,
                "Without a report the fines panel must play at once and must not count as deferred.");

            // (b) A report round with a death: the fines wait for the XP window, then fire.
            handoff.OpenReport(409.68f);
            Assert(!handoff.FiredDeferredPenalty, "A new report window must start with no fired deferred fines.");
            Assert(handoff.TryQueue("Y4NGZUpgrades", () => { }, () => { }, 419.41f),
                "The XP request under the open report must be queued.");
            if (!handoff.TryDeferPenalty(firePenalty, 422.41f))
                firePenalty();
            Assert(fines == 1 && !handoff.FiredDeferredPenalty,
                "A deferred fines panel must not count as fired before the XP window closes.");
            handoff.CloseReport(422.90f);
            Assert(handoff.Tick(boxVisible: true, 424.60f), "The first visible frame after close must hand off.");
            Assert(handoff.FinishWindow("endgame stats clip finished", 427.00f), "The finished stats clip must close the XP window.");
            Assert(fines == 2 && handoff.FiredDeferredPenalty,
                "Fines the hand-off deferred and then fired must be reported as such.");

            // Ship leave: the hand-off holds nothing else by now, and the fact must still clear.
            handoff.Reset("ship leave");
            Assert(!handoff.FiredDeferredPenalty, "A round boundary must clear the fired deferred fines.");

            // The next round has a death and no report: vanilla's fines play at once, unmarked.
            if (!handoff.TryDeferPenalty(firePenalty, 1012.00f))
                firePenalty();
            Assert(fines == 3 && !handoff.FiredDeferredPenalty,
                "A later round without a report must not inherit the previous round's deferred fines.");

            // (c) A report round with no death: nothing is deferred, so nothing counts as fired.
            var noDeath = new ReportXpHandoff(_ => { }, _ => { });
            noDeath.OpenReport(409.68f);
            Assert(noDeath.TryQueue("Y4NGZUpgrades", () => { }, () => { }, 419.41f),
                "The XP request under the open report must be queued.");
            noDeath.CloseReport(422.90f);
            Assert(noDeath.Tick(boxVisible: true, 424.60f), "The first visible frame after close must hand off.");
            Assert(noDeath.FinishWindow("endgame stats clip finished", 427.00f), "The finished stats clip must close the XP window.");
            Assert(!noDeath.FiredDeferredPenalty, "A report round without fines must not report fired deferred fines.");
        }

        private static void XpHandoffRunsTheQueuedCallWhenTheReportApplyAborts()
        {
            // The report apply throws or gives up: the retry coroutine closes the report, which
            // never held the endgame clip, and the hand-off runs off that close alone.
            var ran = new List<string>();
            var handoff = new ReportXpHandoff(_ => { }, _ => { });
            Action markReady = () => ran.Add("mark");
            Action showRoundXp = () => ran.Add("invoke");
            handoff.OpenReport(409.68f);
            if (!handoff.TryQueue("Y4NGZUpgrades", markReady, showRoundXp, 419.41f))
                showRoundXp();
            handoff.CloseReport(419.50f);
            TickFramesWithoutHandoff(handoff, 419.50f, 420.40f, boxVisible: false);
            Assert(ran.Count == 0 && handoff.HoldsPresentation,
                "An aborted apply's close must keep the hold until the level box is visible or cannot show.");
            Assert(handoff.Tick(boxVisible: true, 420.50f), "The first visible frame after the aborted apply must hand off.");
            Assert(Ran(ran, "mark", "invoke"), "The hand-off after an aborted apply must run the mark and then the queued call.");
            Assert(!handoff.HoldsPresentation, "The hand-off after an aborted apply must drop the hold.");

            var releasedRan = new List<string>();
            var released = new ReportXpHandoff(_ => { }, _ => { });
            Action releasedMark = () => releasedRan.Add("mark");
            Action releasedShowRoundXp = () => releasedRan.Add("invoke");
            released.OpenReport(409.68f);
            if (!released.TryQueue("Y4NGZUpgrades", releasedMark, releasedShowRoundXp, 419.41f))
                releasedShowRoundXp();
            released.CloseReport(419.50f);
            TickFramesWithoutHandoff(released, 419.50f, 420.40f, boxVisible: false);
            Assert(releasedRan.Count == 0 && released.HoldsPresentation,
                "An aborted apply's close must keep the hold until the level box is visible or cannot show.");
            Assert(released.ReleaseWithoutWindow("endgame animator left the stats state", 420.50f),
                "A level box that cannot show after an aborted apply must release the hold.");
            Assert(Ran(releasedRan, "invoke"), "The release after an aborted apply must run the queued call once, with no ready mark.");
            Assert(!released.HoldsPresentation && !released.OwnsScreen,
                "The release after an aborted apply must end the hold and the window.");
        }

        // One Tick per 0.1 s frame in [from, until); none may hand off.
        private static void TickFramesWithoutHandoff(ReportXpHandoff handoff, float from, float until, bool boxVisible)
        {
            for (int frame = 0; from + frame * 0.1f < until; frame++)
            {
                Assert(!handoff.Tick(boxVisible, from + frame * 0.1f),
                    "No frame before the closed report's level box is visible may hand off.");
            }
        }

        private static bool Ran(List<string> ran, params string[] expected)
        {
            if (ran.Count != expected.Length)
                return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (!string.Equals(ran[i], expected[i], StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        // The row grows downward from the top of the vanilla bottom band; a centred row sits centred in its block.
        private static void KeepsLedgerLayoutTunableInOnePlace()
        {
            // The taller row must not eat into the player boxes the animator owns: on the
            // measured text band it is anchored to the band's top and grows downward.
            ReportRowVerticalPlacement grows = PerformanceReportCellLayout.PlaceRowInBlock(
                -100f, -300f, 400f, ReportLayout.FooterReserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered: false);
            Assert(grows.Top == -100f && Math.Abs(grows.Height - ReportLayout.RowHeightMax) < 0.001f,
                $"Row growth must be anchored to the top of the vanilla bottom band and extend downward (top {grows.Top:0.00}, height {grows.Height:0.00}).");
            // On a short band RowHeightMin would push the footer below a known panel bottom; the
            // panel bottom caps the row, the minimum included, so row and footer stay inside the panel.
            ReportRowVerticalPlacement floored = PerformanceReportCellLayout.PlaceRowInBlock(
                -100f, -140f, 400f, ReportLayout.FooterReserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax,
                centered: false, floorY: -150f);
            float flooredBottom = floored.Top - floored.Height - ReportLayout.FooterReserve;
            Assert(floored.Top == -100f && flooredBottom >= -150f - 0.001f && flooredBottom <= -150f + 0.001f,
                $"A text-band row must stop with its footer on the panel's bottom (top {floored.Top:0.00}, footer bottom {flooredBottom:0.00}, panel -150).");
            // A centred row is allowed only in a block that lies entirely below the
            // player boxes (the vanilla grid's COLLECTED rows, the band plate): the row and its
            // footer are centred in it.
            ReportRowVerticalPlacement centred = PerformanceReportCellLayout.PlaceRowInBlock(
                -100f, -200f, 40f, ReportLayout.FooterReserve, ReportLayout.RowHeightMin, ReportLayout.RowHeightMax, centered: true);
            float centredBottom = centred.Top - centred.Height - ReportLayout.FooterReserve;
            Assert(Math.Abs((centred.Top + centredBottom) * 0.5f - (-150f)) < 0.001f,
                $"In a block the row and its footer must be centred ({centred.Top:0.00}..{centredBottom:0.00} in -100..-200).");
        }

        // The cell bands stack inside one cell without overlapping.
        private static void ReadsAsOneFamilyOfCellsInsideTheVanillaPanel()
        {
            // Bands may not overlap and must stay clear of the frame rule.
            AssertBandsStack();
        }

        /// <summary>
        /// The two cell bands are normalized fractions of one cell, so they are only correct
        /// relative to each other: the value rect (mirrored below PrimaryMinY, its baseline)
        /// sits under the heading inside the cell.
        /// </summary>
        private static void AssertBandsStack()
        {
            float primaryBottom = 2f * ReportLayout.PrimaryMinY - ReportLayout.PrimaryMaxY;
            Assert(primaryBottom >= 0f && ReportLayout.PrimaryMaxY <= ReportLayout.HeadingMinY
                   && ReportLayout.HeadingMinY < ReportLayout.HeadingMaxY && ReportLayout.HeadingMaxY < 1f,
                $"The value rect ({primaryBottom:0.###}..{ReportLayout.PrimaryMaxY:0.###}) and the heading "
                + $"({ReportLayout.HeadingMinY:0.###}..{ReportLayout.HeadingMaxY:0.###}) must stack inside the cell without overlapping.");
            // Text must not touch the frame rule at the sides.
            Assert(ReportLayout.BandInsetX >= 0.08f,
                "Every band must sit clear of the frame rule at the sides.");
        }

        // A sibling plugin's contributed note line survives verbatim.
        private static void RendersNotesAtTheLargerSizeWithASafeBullet()
        {
            // The external contribution seam still works and still gets the new bullet size.
            PerformanceReportNoteContributions.Clear();
            PerformanceReportNoteContributions.Contribute(1, 60, "> Monitored ship cameras for 4m 12s.");
            Assert(PerformanceReportNoteContributions.ForPlayer(1).Count == 1
                   && PerformanceReportNoteContributions.ForPlayer(1)[0].Text.Contains("Monitored ship cameras"),
                "A sibling plugin's contributed line must survive the note rework verbatim.");
            PerformanceReportNoteContributions.Clear();
        }

        // The shipped font-10 Notes slot. The reclaimed rect holds 32 characters a
        // line; the model reserves one for the panel clamp. TMP's preferred height is a 10-unit
        // first line, 10.45 a line after it, and the 4-unit bottom margin it adds; the vanilla
        // slot is 55.83 tall after the top reclaim. HoldsTheHeaderAndThreeLinesInTheVanillaSlot
        // ties these to the shipped constants.
        private const float Font10NotesSlotHeight = 55.83f;

        private static float Font10NotesLinesHeight(int lines) => 10f + 10.45f * (lines - 1) + 4f;

        private static float Font10NotesBlockHeight(string block)
        {
            int lines = 0;
            foreach (string line in block.Split('\n'))
                lines += MonospaceLineCount(line.Trim(), 31);
            return Font10NotesLinesHeight(lines);
        }

        // Every Notes composition in this suite goes through here, so each result is checked
        // against the contract's shape whatever the test is about.
        private static IReadOnlyList<string> ComposeFont10(
            int slot, IEnumerable<PerformanceReportNoteEntry> company, string companyBlock, string foreignNote)
        {
            IReadOnlyList<string> notes = PerformanceReportXpLedger.ComposeNotes(
                slot, company, companyBlock, foreignNote, Font10NotesBlockHeight, Font10NotesSlotHeight);
            AssertContractShape(notes);
            return notes;
        }

        private static readonly System.Text.RegularExpressions.Regex XpLineShape =
            new System.Text.RegularExpressions.Regex(@"^.+: (\d+) XP$");

        private static readonly System.Text.RegularExpressions.Regex RichTextShape =
            new System.Text.RegularExpressions.Regex("<[^>]*>");

        // The negative half of the Notes contract. An empty list is the "keep
        // the slot's vanilla text" answer; anything else is the header and at most three lines,
        // with no bullet, no Shift total, no Other, no ellipsis, no rich text, and XP lines of
        // the form "label: N XP" from the largest amount down.
        private static void AssertContractShape(IReadOnlyList<string> notes)
        {
            if (notes.Count == 0)
                return;

            string shown = "[" + string.Join(" | ", notes) + "]";
            Assert(notes[0] == "Notes:", $"A written slot starts with the header; got {shown}.");
            Assert(notes.Count <= 4, $"A written slot is the header and at most three lines; got {shown}.");
            int previousAmount = int.MaxValue;
            for (int i = 1; i < notes.Count; i++)
            {
                string line = notes[i];
                Assert(line.Trim().Length > 0 && line != "Notes:", $"Line {i} of {shown} must be a real line, not a blank or a second header.");
                Assert(!line.StartsWith(">", StringComparison.Ordinal), $"No line carries a bullet; got {shown}.");
                Assert(!line.StartsWith("*", StringComparison.Ordinal), $"No line starts with a Coroner '* ' marker; got {shown}.");
                Assert(line.IndexOf("Cause of Death", StringComparison.OrdinalIgnoreCase) < 0, $"No line carries the Coroner 'Cause of Death' heading; got {shown}.");
                Assert(!line.Contains("Shift total", StringComparison.Ordinal) && !line.Contains("Other:", StringComparison.Ordinal),
                    $"No Shift total and no Other line; got {shown}.");
                Assert(!line.Contains("\u2026", StringComparison.Ordinal) && !line.Contains("...", StringComparison.Ordinal),
                    $"Notes must never contain an ellipsis; got {shown}.");
                Assert(!RichTextShape.IsMatch(line), $"Notes carry no rich text; got {shown}.");
                if (line.EndsWith(" XP", StringComparison.Ordinal))
                {
                    System.Text.RegularExpressions.Match xp = XpLineShape.Match(line);
                    Assert(xp.Success, $"An XP line reads 'label: N XP'; got '{line}' in {shown}.");
                    int amount = int.Parse(xp.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    Assert(amount <= previousAmount, $"XP lines run from the largest amount down; got {shown}.");
                    previousAmount = amount;
                }
            }
        }

        private static void AssertNotes(IReadOnlyList<string> actual, params string[] expected)
        {
            Assert(actual.Count == expected.Length,
                $"Expected [{string.Join(" | ", expected)}]; got [{string.Join(" | ", actual)}].");
            AssertContractShape(actual);
            for (int i = 0; i < actual.Count; i++)
                Assert(actual[i] == expected[i], $"Expected Notes line '{expected[i]}'; got '{actual[i]}'.");
        }

        // Word-wrapped at `width` characters; a word wider than a line breaks inside itself.
        private static int MonospaceLineCount(string text, int width)
        {
            if (text.Length <= width)
                return 1;

            int lines = 0;
            int used = 0;
            foreach (string word in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string rest = word;
                int joined = used == 0 ? rest.Length : used + 1 + rest.Length;
                if (joined <= width)
                {
                    used = joined;
                    continue;
                }

                if (used > 0)
                    lines++;
                while (rest.Length > width)
                {
                    lines++;
                    rest = rest.Substring(width);
                }

                used = rest.Length;
            }

            return used > 0 ? lines + 1 : lines;
        }

        // Notes contract: the ledger's own sources, as Contracted composes them
        // for a slot. Records the golden round's four sources, in this recorded order, with a
        // total above their sum so a total line could not be mistaken for a source.
        private static void RecordGoldenLedger(int slot)
        {
            RecordLedger(slot, 20,
                ("kill.snipjack", "Killed 1 snipjack", 24),
                ("scrap.found", "Found 283 of scrap", 16),
                ("scrap.delivered", "Delivered 283 scrap", 71),
                ("survival", "Survived the shift", 27));
        }

        private static void RecordLedger(int slot, int totalAboveSources, params (string Key, string Label, int Amount)[] sources)
        {
            var keys = new string[sources.Length];
            var labels = new string[sources.Length];
            var amounts = new int[sources.Length];
            int total = totalAboveSources;
            for (int i = 0; i < sources.Length; i++)
            {
                keys[i] = sources[i].Key;
                labels[i] = sources[i].Label;
                amounts[i] = sources[i].Amount;
                total += sources[i].Amount;
            }

            Assert(PerformanceReportXpLedger.RecordSources(slot, keys, labels, amounts, total),
                "The ledger snapshot must be accepted.");
        }

        private static readonly string[] GoldenXpLines =
        {
            "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP", "Killed 1 snipjack: 24 XP",
        };

        private static string[] WithHeaderAndFact(string fact, params string[] rest)
        {
            var lines = new List<string> { "Notes:" };
            if (fact != null)
                lines.Add(fact);
            lines.AddRange(rest);
            return lines.ToArray();
        }

        // A slot with a ledger: the header, then the three largest sources as "label: N XP",
        // largest first. Four sources were recorded in a different order; the smallest one and
        // the ledger total are not shown. Company's own act line gives way to the XP lines, and
        // another mod's text without a cause of death (a vanilla award) is not shown.
        private static void ListsTheThreeLargestSourcesAsXpLines()
        {
            PerformanceReportXpLedger.Clear();
            RecordGoldenLedger(0);

            // The single-line rows also prove the height guard leaves the vanilla slot alone:
            // the header and three lines are 45.35 units of its 55.83.
            AssertNotes(ComposeFont10(0, null, "", null), WithHeaderAndFact(null, GoldenXpLines));
            AssertNotes(ComposeFont10(0, null, "> Piloted the cart 2m 37s (12 XP)", null),
                WithHeaderAndFact(null, GoldenXpLines));
            AssertNotes(ComposeFont10(0, null, "", "* The laziest employee."), WithHeaderAndFact(null, GoldenXpLines));
            Assert(ComposeFont10(1, null, "", null).Count == 0,
                "A slot with no ledger, no fact and no block keeps its vanilla text.");
            PerformanceReportXpLedger.Clear();
        }

        // A dead player: the fact comes first and counts toward the three lines. A Coroner cause
        // of death collapses to the cause sentence alone (heading and bullet dropped, rich text
        // stripped, trimmed); without it, Company's own death fact stands, sanitised. Coroner's
        // cause replaces Company's fact.
        private static void LeadsADeadPlayersNotesWithTheCauseOfDeath()
        {
            PerformanceReportXpLedger.Clear();
            RecordGoldenLedger(0);

            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\nMauled by a Bracken."),
                "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // As the report reads it from the vanilla slot: the header stripped, the bullet kept in the input only.
            string slotText = PerformanceReportNoteSlots.StripHudHeader("Notes: \nCause of Death:\n* Mauled by a Bracken.");
            AssertNotes(ComposeFont10(0, null, "", slotText),
                "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // The heading on the cause's own line collapses the same way.
            AssertNotes(ComposeFont10(0, null, "", "* Cause of Death: Mauled by a Bracken."),
                "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\n<color=red>Mauled</color> by a Bracken."),
                "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // A cause block whose last line is an XP line (Upgrades' or an older Contracted's)
            // still yields the cause above it, in either XP format.
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\nMauled by a Bracken\nDelivered 283: 71 XP"),
                "Notes:", "Mauled by a Bracken", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\nMauled by a Bracken\n> Delivered 283 (71 XP)"),
                "Notes:", "Mauled by a Bracken", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");

            PerformanceReportNoteEntry[] death =
            {
                new PerformanceReportNoteEntry("> Died to Bracken inside.", 0, PerformanceReportNoteEntry.SurvivalFactPriority),
                new PerformanceReportNoteEntry("Cracked the container", 30, 110),
            };
            // Company's death fact, bullet and period gone; one of the three lines, so two XP lines follow.
            AssertNotes(ComposeFont10(0, death, "", null),
                "Notes:", "Died to Bracken inside", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // Company's fact only stands in for a missing cause; a Coroner cause replaces it.
            AssertNotes(ComposeFont10(0, death, "", "Cause of Death:\nMauled by a Bracken."),
                "Notes:", "Mauled by a Bracken.", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // A vanilla award is not a cause of death: Company's fact stands and the award is not shown.
            AssertNotes(ComposeFont10(0, death, "", "* The laziest employee."),
                "Notes:", "Died to Bracken inside", "Delivered 283 scrap: 71 XP", "Survived the shift: 27 XP");
            // An act entry is not a survival fact.
            AssertNotes(ComposeFont10(0, new[] { death[1] }, "", null), WithHeaderAndFact(null, GoldenXpLines));
            PerformanceReportXpLedger.Clear();
        }

        // A total with nothing to list - no source, or only crew-wide ones the Notes never name -
        // writes nothing for a living player, so the slot keeps its vanilla text; a dead player
        // still gets the header and the fact.
        private static void WritesNothingForAZeroSourceLedgerUnlessThePlayerDied()
        {
            PerformanceReportXpLedger.Clear();
            PerformanceReportNoteEntry[] death =
            {
                new PerformanceReportNoteEntry("> Died to Bracken inside.", 0, PerformanceReportNoteEntry.SurvivalFactPriority),
            };

            Assert(PerformanceReportXpLedger.RecordSources(0, Array.Empty<string>(), Array.Empty<string>(),
                Array.Empty<int>(), 50), "A total without listed sources must be accepted.");
            Assert(ComposeFont10(0, null, "", null).Count == 0, "A living player with no listable source keeps the vanilla slot.");
            AssertNotes(ComposeFont10(0, death, "", null), "Notes:", "Died to Bracken inside");
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\nMauled by a Bracken."), "Notes:", "Mauled by a Bracken.");

            // Crew-wide keys never get a line but still count toward the total.
            string crewKey = PerformanceReportXpAmounts.LineKeys.CrewWidePrefix + "contract.bonus";
            Assert(!PerformanceReportXpLedger.RecordSources(1, new[] { "scrap.delivered", crewKey },
                new[] { "Delivered 283 scrap", "Crew bonus" }, new[] { 40, 30 }, 60),
                "Sources, crew-wide ones included, may not add up to more than the total.");
            Assert(PerformanceReportXpLedger.RecordSources(1, new[] { crewKey }, new[] { "Crew bonus" }, new[] { 30 }, 50),
                "A crew-wide source alone must be accepted.");
            Assert(ComposeFont10(1, null, "", null).Count == 0, "A crew-wide source is never listed, so a living player keeps the vanilla slot.");
            AssertNotes(ComposeFont10(1, death, "", null), "Notes:", "Died to Bracken inside");
            Assert(PerformanceReportXpLedger.RecordSources(2, new[] { "scrap.delivered", crewKey },
                new[] { "Delivered 283 scrap", "Crew bonus" }, new[] { 40, 30 }, 70),
                "Sources and crew-wide XP that add up to the total must be accepted.");
            AssertNotes(ComposeFont10(2, null, "", null), "Notes:", "Delivered 283 scrap: 40 XP");
            PerformanceReportXpLedger.Clear();
        }

        // Contracted alone has no XP ledger: it writes the death or disconnect fact when there is
        // one, then its own top act line without bullet, amount or decoration. No fact and no act
        // line leaves the slot alone. A snapshot with a zero total counts as no ledger.
        private static void WritesTheActLineWhenTheSlotHasNoLedger()
        {
            PerformanceReportXpLedger.Clear();
            PerformanceReportNoteEntry[] death =
            {
                new PerformanceReportNoteEntry("> Died to Bracken inside.", 0, PerformanceReportNoteEntry.SurvivalFactPriority),
            };
            const string block = "> Piloted the cart 2m 37s (12 XP)\n> Something else";

            AssertNotes(ComposeFont10(0, null, block, null), "Notes:", "Piloted the cart 2m 37s");
            AssertNotes(ComposeFont10(0, death, "> Died to Bracken inside.\n" + block, null),
                "Notes:", "Died to Bracken inside", "Piloted the cart 2m 37s");
            // Company's death line heads its own block; it is the fact and never doubles as the act line.
            AssertNotes(ComposeFont10(0, death, "> Died to Bracken inside.", null), "Notes:", "Died to Bracken inside");
            // A Coroner cause replaces Company's fact, and Company's death line is still not the act line.
            AssertNotes(ComposeFont10(0, death, "> Died to Bracken inside.\n" + block, "Cause of Death:\nMauled by a Bracken."),
                "Notes:", "Mauled by a Bracken.", "Piloted the cart 2m 37s");
            // Text from another mod that is not a cause of death is not shown.
            Assert(ComposeFont10(0, null, "", "* The laziest employee.").Count == 0,
                "No block and no fact leaves the slot's vanilla text alone.");
            Assert(ComposeFont10(0, null, "", null).Count == 0, "Nothing to write leaves the slot alone.");

            Assert(PerformanceReportXpLedger.RecordSources(0, Array.Empty<string>(), Array.Empty<string>(),
                Array.Empty<int>(), 0), "A zero-total snapshot must be accepted.");
            AssertNotes(ComposeFont10(0, null, block, null), "Notes:", "Piloted the cart 2m 37s");
            PerformanceReportXpLedger.Clear();
        }

        // XP lines run from the largest amount down and the earlier recorded source keeps a tie;
        // the Notes never hold more than three lines under the header, however many sources
        // were recorded.
        private static void OrdersSourcesByAmountAndCapsTheNotesAtThreeLines()
        {
            PerformanceReportXpLedger.Clear();
            RecordLedger(0, 0, ("a", "A", 10), ("b", "B", 40), ("c", "C", 25), ("d", "D", 40));
            AssertNotes(ComposeFont10(0, null, "", null), "Notes:", "B: 40 XP", "D: 40 XP", "C: 25 XP");

            // 32 sources with distinct amounts 1..32, recorded out of order.
            var many = new (string Key, string Label, int Amount)[32];
            for (int i = 0; i < many.Length; i++)
                many[i] = ("source." + i, "Source " + i.ToString("00"), (i * 7) % 32 + 1);
            RecordLedger(1, 0, many);
            AssertNotes(ComposeFont10(1, null, "", null),
                "Notes:", "Source 09: 32 XP", "Source 18: 31 XP", "Source 27: 30 XP");

            RecordLedger(2, 0, ("scrap.delivered", "Delivered 283 scrap", 71));
            AssertNotes(ComposeFont10(2, null, "", null), "Notes:", "Delivered 283 scrap: 71 XP");
            PerformanceReportXpLedger.Clear();
        }

        // The height guard. It measures the written block at the vanilla slot and drops trailing
        // XP lines while the block does not fit; it never drops the header or the fact. With
        // single-line rows the slot always holds the header and three lines (the golden above),
        // so the guard only fires when a line wraps - here, a fact that wraps onto three lines or
        // more. In the font-10 model the slot holds five lines.
        private static void DropsTrailingXpLinesWhenTheFactWrapsPastTheSlot()
        {
            const string threeLineCause = "Dragged off into the dark by a Bracken while carrying the apparatus back out.";
            const string fourLineCause = "Dragged off into the dark by a Bracken while carrying the apparatus back out of the facility.";
            string eightLineCause = string.Join(" ", new List<string>(System.Linq.Enumerable.Repeat("overheard", 24)));
            Assert(MonospaceLineCount(threeLineCause, 31) == 3 && MonospaceLineCount(fourLineCause, 31) == 4
                   && MonospaceLineCount(eightLineCause, 31) == 8,
                "The fixtures must wrap onto three, four and eight font-10 lines.");

            PerformanceReportXpLedger.Clear();
            RecordGoldenLedger(0);
            // Header, three fact lines and one XP line are five lines; a second XP line makes six.
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\n" + threeLineCause),
                "Notes:", threeLineCause, "Delivered 283 scrap: 71 XP");
            // Header and a four-line fact are already five lines: no XP line fits.
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\n" + fourLineCause), "Notes:", fourLineCause);
            // A fact taller than the whole slot is never shortened or dropped.
            AssertNotes(ComposeFont10(0, null, "", "Cause of Death:\n" + eightLineCause), "Notes:", eightLineCause);

            // Without a ledger the act line is added only when the block still fits.
            PerformanceReportXpLedger.Clear();
            const string block = "> Piloted the cart 2m 37s";
            AssertNotes(ComposeFont10(0, null, block, "Cause of Death:\n" + threeLineCause),
                "Notes:", threeLineCause, "Piloted the cart 2m 37s");
            AssertNotes(ComposeFont10(0, null, block, "Cause of Death:\n" + fourLineCause), "Notes:", fourLineCause);
            PerformanceReportXpLedger.Clear();
        }

        // A remote slot's ledger, recorded through the seam the way Upgrades' crew share records
        // it, composes by the local slot's rule: three XP lines, highest first, the earlier
        // recorded source keeping a tie; a slot without a ledger stays empty.
        private static void ComposesARemoteSlotLikeTheLocalOne()
        {
            PerformanceReportXpLedger.Clear();
            Assert(PerformanceReportXpLedger.RecordSources(2,
                    new[] { "a", "b", "c", "d", "e" }, new[] { "A", "B", "C", "D", "E" },
                    new[] { 12, 50, 7, 31, 50 }, 150),
                "A remote slot's five-source snapshot must be accepted.");
            AssertNotes(ComposeFont10(2, null, "", null), "Notes:", "B: 50 XP", "E: 50 XP", "D: 31 XP");
            Assert(ComposeFont10(0, null, "", null).Count == 0, "A slot with no ledger keeps its vanilla text.");
            PerformanceReportXpLedger.Clear();
        }

        // The report composes every pass from the slot text captured once at the end
        // game stats, never from the label's current text, so a pass after the ledger arrives late
        // starts from the same captured cause. The cause stays first, the ledger fills the two
        // lines left, and a repeated pass writes the same lines.
        private static void KeepsTheCauseFirstWhenTheLedgerArrivesLate()
        {
            PerformanceReportXpLedger.Clear();
            const string captured = "Cause of Death:\n* Mauled by a Bracken.";
            const string block = "> Piloted the cart 2m 37s";

            AssertNotes(ComposeFont10(1, null, block, captured), "Notes:", "Mauled by a Bracken.", "Piloted the cart 2m 37s");

            Assert(PerformanceReportXpLedger.RecordSources(1,
                    new[] { "a", "b", "c", "d" }, new[] { "A", "B", "C", "D" },
                    new[] { 12, 50, 7, 31 }, 100),
                "The late four-source snapshot must be accepted.");
            AssertNotes(ComposeFont10(1, null, block, captured), "Notes:", "Mauled by a Bracken.", "B: 50 XP", "D: 31 XP");
            AssertNotes(ComposeFont10(1, null, block, captured), "Notes:", "Mauled by a Bracken.", "B: 50 XP", "D: 31 XP");
            PerformanceReportXpLedger.Clear();
        }

        // A source's line is shortened only by dropping whole trailing words until its row
        // measures one line; the ": N XP" suffix is kept and nothing is replaced with an ellipsis.
        // A row of exactly 31 characters is a line; a single word stays whole even when it wraps.
        private static void ShortensSourceLabelsOnlyAtWordBoundaries()
        {
            PerformanceReportXpLedger.Clear();
            string[] labelsAndRows =
            {
                "Delivered 283 scrap to the Company ship", "Delivered 283 scrap to: 71 XP",
                "Docked apparatus,;:- extras", "Docked apparatus: 71 XP",
                "Rescued the survivors", "Rescued the survivors: 71 XP",
                "Supercalifragilisticexpialidocious", "Supercalifragilisticexpialidocious: 71 XP",
            };
            for (int i = 0; i < labelsAndRows.Length; i += 2)
            {
                RecordLedger(0, 0, ("only", labelsAndRows[i], 71));
                AssertNotes(ComposeFont10(0, null, "", null), "Notes:", labelsAndRows[i + 1]);
            }

            Assert("Rescued the survivors: 71 XP".Length == 28 && "Rescued the survivors: 99999 XP".Length == 31,
                "The boundary fixtures must sit on and just past the one-line width.");
            RecordLedger(0, 0, ("only", "Rescued the survivors", 99999));
            AssertNotes(ComposeFont10(0, null, "", null), "Notes:", "Rescued the survivors: 99999 XP");
            RecordLedger(0, 0, ("only", "Rescued the survivors!", 99999));
            AssertNotes(ComposeFont10(0, null, "", null), "Notes:", "Rescued the: 99999 XP");
            PerformanceReportXpLedger.Clear();
        }

        // The Notes label's geometry from the shipped constants and the report
        // font's measured metrics, through TMP's own layout formulas. The header and three lines
        // (45.35 units) sit inside the vanilla slot (55.83 after the top reclaim).
        private static void HoldsTheHeaderAndThreeLinesInTheVanillaSlot()
        {
            // IBM 3270 SDF, sharedassets3.assets pathID 34515: every glyph advances 107.453125 at
            // point size 199, line height 216.91, ascent - descent 199. The vanilla Notes label
            // (level3 pathIDs 6750/6734/6634/6670) adds characterSpacing -1.48 and is 168.7 x 50.83.
            const float advance = 107.453125f;
            const float pointSize = 199f;
            const float lineHeight = 216.91f;
            const float ascentMinusDescent = 199f;
            const float characterSpacing = -1.48f;
            const float vanillaWidth = 168.7f;
            const float vanillaHeight = 50.83f;

            float fontScale = ReportLayout.NoteFontSize / pointSize;
            float emScale = ReportLayout.NoteFontSize * 0.01f;
            float glyph = advance * fontScale;
            float pitch = glyph + characterSpacing * emScale;
            float step = lineHeight * fontScale + ReportLayout.NoteLineSpacing * emScale;
            // GetPreferredValues: the first line, one step per further line, then the label's
            // margins (top 0, bottom NoteBottomMargin).
            float Height(int lines) => ascentMinusDescent * fontScale + step * (lines - 1) + ReportLayout.NoteBottomMargin;

            float slot = vanillaHeight + Math.Min(ReportLayout.NoteRectTopReclaim, ReportLayout.NoteRectMaxReclaim);
            Assert(Math.Abs(Height(4) - 45.35f) < 0.01f && Height(4) <= slot,
                $"The header and three lines need {Height(4):0.00} units (45.35); the vanilla slot after the top reclaim is {slot:0.00}.");

            // TMP wraps a character that would end past the width: 31 need 30 pitches and a glyph.
            float width = vanillaWidth + 2f * Math.Min(ReportLayout.NoteRectSideReclaim, ReportLayout.NoteRectMaxReclaim);
            Assert(30f * pitch + glyph <= width,
                $"A 31-character source row needs {30f * pitch + glyph:0.00} units; the reclaimed rect is {width:0.00}.");

            // The composer rows' hand model is this geometry.
            Assert(Math.Abs(slot - Font10NotesSlotHeight) < 0.001f,
                $"The composer rows model a {Font10NotesSlotHeight}-unit slot; the shipped one is {slot:0.00}.");
            for (int lines = 1; lines <= 4; lines++)
            {
                Assert(Math.Abs(Height(lines) - Font10NotesLinesHeight(lines)) < 0.01f,
                    $"The composer rows model {lines} lines as {Font10NotesLinesHeight(lines):0.00} units; TMP measures {Height(lines):0.00}.");
            }
        }

        // A Notes label's rect after the reclaim depends on its own vanilla rect
        // alone. The sides widen, the top rises, the bottom edge stays: stacked slots, solo or
        // full, are never reached into, and every slot grows by the same amounts.
        private static void ReclaimsTheNoteRectWithoutReachingIntoTheNextSlot()
        {
            // Four vanilla note rects, top to bottom (Unity's y grows upward), 60 units apart.
            var vanilla = new ReportRect[4];
            var reclaimed = new ReportRect[4];
            for (int i = 0; i < vanilla.Length; i++)
            {
                float minY = 120f - 60f * i;
                vanilla[i] = new ReportRect(29.8f, minY, 196f, minY + 50.83f);
                reclaimed[i] = ReportLayout.ReclaimedNoteRect(vanilla[i]);
            }

            for (int i = 0; i < vanilla.Length; i++)
            {
                Assert(reclaimed[i].MinY == vanilla[i].MinY,
                    $"Slot {i}: the bottom edge never moves, or the label reaches into the slot below.");
                Assert(Math.Abs(reclaimed[i].MaxY - (vanilla[i].MaxY + ReportLayout.NoteRectTopReclaim)) < 0.0001f,
                    $"Slot {i}: the top rises by the top reclaim.");
                Assert(Math.Abs(reclaimed[i].MinX - (vanilla[i].MinX - ReportLayout.NoteRectSideReclaim)) < 0.0001f
                       && Math.Abs(reclaimed[i].MaxX - (vanilla[i].MaxX + ReportLayout.NoteRectSideReclaim)) < 0.0001f,
                    $"Slot {i}: both sides widen by the side reclaim.");
                Assert(Math.Abs((reclaimed[i].MaxY - reclaimed[i].MinY) - Font10NotesSlotHeight) < 0.001f,
                    $"Slot {i}: the reclaimed rect is the slot the composer fits the Notes to.");
                if (i + 1 < vanilla.Length)
                {
                    Assert(reclaimed[i].MinY > vanilla[i + 1].MaxY && reclaimed[i].MinY >= reclaimed[i + 1].MaxY,
                        $"Slot {i}'s label must stay above slot {i + 1}'s rect.");
                }
            }
        }

        // The debug preview is only worth having if its sample actually reaches every
        // layout case once it goes through the real ledger and note composition.
        private static void PreviewSampleCoversEveryLayoutCase()
        {
            PerformanceReportPreviewSample six = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.SixCells, slotCount: 4, localSlot: 2, localName: "Lawson");
            PerformanceReportPreviewSample five = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.FiveCells, slotCount: 4, localSlot: 2, localName: "Lawson");

            Assert(six.HazardPayApplied && six.HazardPayPercent > 0 && six.HazardPayWeather.Length > 0 && !five.HazardPayApplied,
                "The SixCells sample must be a hazard-pay round and the FiveCells one a round without.");
            // Hazard pay shows only in where QUOTA lands. The report carries exactly three cell
            // boxes - CONTRACT, DEATHS, QUOTA - so with SCRAP and GRADE every round, both preview
            // variants included, draws five cells.
            var cellBoxes = new List<string>();
            foreach (FieldInfo field in typeof(ContractPerformanceReportData).GetFields(
                         BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType == typeof(ContractPerformanceReportBox))
                    cellBoxes.Add(field.Name);
            }
            cellBoxes.Sort(StringComparer.Ordinal);
            Assert(string.Join(",", cellBoxes) == "CrewLosses,Directive,RevisedQuota",
                $"The report must carry only the CONTRACT, DEATHS and QUOTA boxes, never a HAZARD PAY cell; got {string.Join(", ", cellBoxes)}.");
            Assert(six.RevisedQuota < six.QuotaBeforeModifiers && five.RevisedQuota > five.QuotaBeforeModifiers,
                "The two variants must show both revised-quota directions.");
            Assert(six.ContractName.Length > 0 && six.Grade.Length > 0 && five.Grade.Length > 0,
                "The preview needs a contract title and a grade.");
            // The preview grades its own figures by the host's rule (its contract succeeds), and
            // shows the optional-objective footer.
            foreach (PerformanceReportPreviewSample sample in new[] { six, five })
            {
                char expected = PerformanceReportGrade.Compute(
                    sample.ScrapCollected, sample.ScrapInLevel, sample.Rows.Count, sample.PlayersDead,
                    sample.Rows.Count > 0 && sample.PlayersDead >= sample.Rows.Count,
                    PerformanceReportContractResult.Success,
                    sample.SideObjectivesAvailable, sample.SideObjectivesCompleted);
                Assert(sample.Grade == expected.ToString(),
                    $"The {sample.Variant} preview must grade {expected} from the figures it shows, got '{sample.Grade}'.");
                string[] footer = PerformanceReportCells.FooterLines(
                    sample.SideObjectivesAvailable, sample.SideObjectivesCompleted, sample.FooterReceiptLines);
                Assert(footer.Length > 0 && footer[0].StartsWith("Optional objectives: ", StringComparison.Ordinal),
                    $"The {sample.Variant} preview must show the optional-objective footer line first.");
            }

            // One variant stacks a few receipts one a line under the objective line; the other carries the
            // most a plan holds, packed two to a line - the footer's tallest case.
            string[] stacked = PerformanceReportCells.FooterLines(
                six.SideObjectivesAvailable, six.SideObjectivesCompleted, six.FooterReceiptLines);
            string[] packed = PerformanceReportCells.FooterLines(
                five.SideObjectivesAvailable, five.SideObjectivesCompleted, five.FooterReceiptLines);
            Assert(six.FooterReceiptLines.Count >= 2 && stacked.Length == 1 + six.FooterReceiptLines.Count,
                $"[1702-S2b-F3] The {six.Variant} preview must stack several receipts one a line, got [{string.Join(" | ", stacked)}].");
            Assert(five.FooterReceiptLines.Count == QuotaRoundEndReportCodec.MaxReceipts
                   && packed.Length == PerformanceReportCells.MaxFooterLines
                   && packed[1].Contains(PerformanceReportCells.FooterReceiptSeparator, StringComparison.Ordinal),
                $"[1702-S2b-F3] The {five.Variant} preview must pack the most receipts a plan holds two to a line, got [{string.Join(" | ", packed)}].");

            Assert(six.Rows.Count == 4, "Four player slots must give four sample rows.");
            var slots = new HashSet<int>();
            PerformanceReportPreviewRow ledgerRow = null;
            PerformanceReportPreviewRow coronerRow = null;
            int dead = 0;
            foreach (PerformanceReportPreviewRow row in six.Rows)
            {
                Assert(slots.Add(row.Slot) && row.Slot >= 0 && row.Slot < 4, "Every sample row needs its own vanilla slot.");
                Assert(!string.IsNullOrWhiteSpace(row.Name), "Every sample row needs a name.");
                // A slot the report writes no note to is never captured, so it can neither take
                // the composed Notes nor be handed back on close.
                Assert(!string.IsNullOrWhiteSpace(six.BuildPlayerNotes(4)[row.Slot]),
                    "Every sample row needs a Company note.");
                if (row.HasLedger)
                    ledgerRow = row;
                if ((row.VanillaNotes ?? string.Empty).Contains("Cause of Death", StringComparison.Ordinal))
                    coronerRow = row;
                if (row.State != PerformanceReportPreviewPlayerState.Alive)
                    dead++;
            }

            Assert(dead == six.PlayersDead, "The DEATHS cell must count the dead and missing rows.");
            Assert(ledgerRow != null && ledgerRow.Slot == 2 && six.XpSlot == 2 && ledgerRow.Name == "Lawson",
                "The XP ledger belongs on the local player's slot, under the local name, as in a real round.");

            PerformanceReportXpLedger.Clear();
            Assert(PerformanceReportXpLedger.RecordSources(ledgerRow.Slot, ledgerRow.SourceKeys, ledgerRow.SourceLabels,
                    ledgerRow.SourceAmounts, ledgerRow.SourceTotal),
                "The sample ledger must be a snapshot the real ledger accepts.");

            // Every row's Notes, composed as the report composes them at the shipped slot.
            string[] blocks = six.BuildPlayerNotes(4);
            Func<PerformanceReportPreviewRow, IReadOnlyList<string>> notesOf = row => ComposeFont10(
                row.Slot, row.XpNoteCandidates, blocks[row.Slot], PerformanceReportNoteSlots.StripHudHeader(row.VanillaNotes));
            // The local slot's three largest sources; labels past one line are cut at a word boundary.
            IReadOnlyList<string> local = notesOf(ledgerRow);
            AssertNotes(local, "Notes:", "Containment Breach: 120 XP", "$1,284 scrap delivered: 80 XP",
                "Survived the third and: 45 XP");
            PerformanceReportXpLedger.Clear();

            Assert(coronerRow != null && coronerRow.State == PerformanceReportPreviewPlayerState.Dead && !coronerRow.HasLedger,
                "One dead crew member without a ledger must carry Coroner's cause of death.");
            // Coroner's cause stands first as the bare cause sentence, wrapped onto three lines; Company's
            // act line still fits under it, and Company's own death line is not shown.
            AssertNotes(notesOf(coronerRow), "Notes:",
                "Dragged off into the dark by a Bracken while carrying the apparatus back out.",
                "$120 scrap delivered");
            PerformanceReportPreviewRow plain = null;
            PerformanceReportPreviewRow missing = null;
            foreach (PerformanceReportPreviewRow row in six.Rows)
            {
                if (row.State == PerformanceReportPreviewPlayerState.Missing)
                    missing = row;
                else if (row.State == PerformanceReportPreviewPlayerState.Alive && !row.HasLedger)
                    plain = row;
            }

            Assert(plain != null && missing != null, "The sample needs a living row without a ledger and a missing row.");
            AssertNotes(notesOf(plain), "Notes:", "$206 scrap delivered");
            AssertNotes(notesOf(missing), "Notes:", "Died outside; cause unknown", "1m 12s inside the facility");

            PerformanceReportPreviewSample offRoster = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.SixCells, slotCount: 4, localSlot: 7, localName: null);
            Assert(offRoster.XpSlot == 0 && offRoster.Rows[0].HasLedger && !string.IsNullOrWhiteSpace(offRoster.Rows[0].Name),
                "A local slot past the sample rows must fall back to slot 0 rather than lose the ledger.");
            PerformanceReportPreviewSample twoSlots = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.FiveCells, slotCount: 2, localSlot: 1, localName: "Host");
            Assert(twoSlots.Rows.Count == 2 && twoSlots.XpSlot == 1 && twoSlots.Rows[1].HasLedger,
                "A smaller report must get only as many rows as it has slots.");
        }

        // The preview writes sample snapshots into the shared ledger; closing it must
        // hand back exactly what a real round had recorded, and nothing of the sample.
        private static void PreviewLedgerIsHandedBackUntouched()
        {
            PerformanceReportXpLedger.Clear();
            Assert(PerformanceReportXpLedger.RecordSources(1, new[] { "scrap.delivered" }, new[] { "$90 scrap delivered" },
                    new[] { 20 }, 20),
                "The real snapshot must be accepted.");
            PerformanceReportXpLedger.SavedState saved = PerformanceReportXpLedger.Save();

            PerformanceReportPreviewSample sample = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.SixCells, slotCount: 4, localSlot: 0, localName: "Lawson");
            PerformanceReportXpLedger.Clear();
            foreach (PerformanceReportPreviewRow row in sample.Rows)
            {
                if (row.HasLedger)
                    PerformanceReportXpLedger.RecordSources(row.Slot, row.SourceKeys, row.SourceLabels, row.SourceAmounts, row.SourceTotal);
            }

            PerformanceReportXpLedger.Restore(saved);
            AssertNotes(ComposeFont10(1, null, "", null), "Notes:", "$90 scrap delivered: 20 XP");
            Assert(ComposeFont10(0, null, "", null).Count == 0, "No sample snapshot may survive the restore.");
            PerformanceReportXpLedger.Clear();
        }

        // A Notes label reaching past the drawn panel's note limit is pulled back to it; a
        // label that already starts past the limit cannot be pulled back without inverting its rect.
        private static void PullsNoteLabelsBackOnlyPastTheLimit()
        {
            const float noteLimitX = 214.7f;
            Assert(ReportLayout.NoteClampPullsBack(30.3f, 230.0f, noteLimitX)
                   && !ReportLayout.NoteClampPullsBack(30.3f, 214.9f, noteLimitX)
                   && !ReportLayout.NoteClampPullsBack(246.9f, 415.6f, noteLimitX),
                "The note clamp must pull a Notes label reaching 230 back to 214.7, leave one within half a unit of it, " +
                "and leave a label starting at 246.9 alone.");
        }

        // The report timing lines (assembled / sprite prewarm) share one tier rule. Above
        // 50 ms is a real hitch and always warns; 20-50 ms is a diagnostic and prints at Info only
        // with Performance Timing Logging on; both bounds are strict.
        private static void ReportTimingLinesPrintByCostAndSwitch()
        {
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(10.0, true) == PerformanceReportLogLevel.None,
                "A 10 ms report must not print even with the switch on.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(20.0, true) == PerformanceReportLogLevel.None,
                "Exactly 20 ms is not above the Info threshold.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(20.01, true) == PerformanceReportLogLevel.Info,
                "A 20.01 ms report must print at Info with the switch on.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(35.0, false) == PerformanceReportLogLevel.None,
                "A 35 ms report must stay quiet with the switch off.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(50.0, true) == PerformanceReportLogLevel.Info,
                "Exactly 50 ms is not above the Warning threshold.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(50.01, false) == PerformanceReportLogLevel.Warning,
                "A report over 50 ms must warn even with the switch off.");
            Assert(PerformanceReportAssemblyTiming.ResolveLevel(50.01, true) == PerformanceReportLogLevel.Warning,
                "A report over 50 ms must warn with the switch on.");

            var timing = new PerformanceReportAssemblyTiming();
            timing.BeginFrame();
            timing.Add(PerformanceReportStage.Panel, 35.0);
            Assert(timing.Level(false) == PerformanceReportLogLevel.None && timing.Level(true) == PerformanceReportLogLevel.Info,
                "The assembled line must price the summed stages through the same rule.");
            timing.Add(PerformanceReportStage.Cells, 20.0);
            Assert(timing.Level(false) == PerformanceReportLogLevel.Warning,
                "Stages summing past 50 ms must warn with the switch off.");
        }

        // The vanilla sprites the report reads back from the GPU are read at the doors-open quiet
        // moment, one per frame, through the same cache the report then asks, so the report
        // window pays none; a theme change re-arms the warm for the next quiet moment. Driven
        // through the production schedule, stepper, ledger and cache check.
        private static void PrewarmsReportSpritesBeforeTheRoundEnd()
        {
            var warmup = new PerformanceReportSpriteWarmup();
            var cache = new Dictionary<int, string>();
            int measured = 0;
            Func<int, string> readBack = key =>
            {
                warmup.RecordReadback();
                measured++;
                return "art" + key;
            };

            int[] reportKeys = { 101, 202, 303 };
            var steps = new List<Action>();
            foreach (int key in reportKeys)
                steps.Add(() => PerformanceReportSpriteWarmup.GetOrMeasure(cache, key, key, readBack));
            // A sprite two graphics share: its second step is a cache hit and must not spend a frame.
            steps.Insert(1, () => PerformanceReportSpriteWarmup.GetOrMeasure(cache, 101, 101, readBack));

            // Lobby to landing: the doors open.
            Assert(warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: the doors-open quiet moment did not start the report sprite prewarm.");
            Assert(!warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: a second quiet moment started another prewarm while one was running.");
            int frames = 0;
            bool done = false;
            while (!done)
            {
                Assert(warmup.ShouldContinuePrewarm(presentationActive: false),
                    "#1433 S14 A2: the prewarm stopped on a quiet frame.");
                int before = measured;
                done = warmup.RunFrame(steps);
                frames++;
                Assert(measured - before <= PerformanceReportSpriteWarmup.MaxReadbacksPerFrame,
                    $"#1433 S14 A2: one prewarm frame paid {measured - before} readbacks; the budget is one.");
                Assert(frames <= steps.Count, "#1433 S14 A2: the prewarm never finished its steps.");
            }

            warmup.EndPrewarm(completed: true);
            Assert(warmup.PrewarmReadbacks == reportKeys.Length && frames == reportKeys.Length,
                $"#1433 S14 A2: the prewarm paid {warmup.PrewarmReadbacks} readbacks over {frames} frames; "
                + $"expected {reportKeys.Length} over {reportKeys.Length} (a cache hit spends no frame).");

            // Round end: the report asks for the same sprites.
            warmup.BeginReportWindow();
            foreach (int key in reportKeys)
                Assert(PerformanceReportSpriteWarmup.GetOrMeasure(cache, key, key, readBack) == "art" + key,
                    "#1433 S14 A2: the report got a different measurement than the one the prewarm cached.");
            Assert(warmup.ReportReadbacks == 0,
                $"#1433 S14 A2: the report window read back {warmup.ReportReadbacks} sprite(s) the prewarm should have cached.");
            Assert(!warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: a prewarm started inside the report window.");
            warmup.EndReportWindow();

            // Next landing with nothing new to warm: nothing runs.
            Assert(!warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: a quiet moment with nothing left to warm started a prewarm.");

            // A theme change re-arms it, but only for a quiet moment.
            warmup.MarkDirty();
            Assert(!warmup.TryBeginPrewarm(presentationActive: true),
                "#1433 S14 A2: a prewarm started while the report presentation held the screen.");
            Assert(warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: a theme change did not re-arm the prewarm for the next quiet moment.");

            // A round end that interrupts a prewarm stops it, and the work is redone next time.
            warmup.BeginReportWindow();
            Assert(!warmup.ShouldContinuePrewarm(presentationActive: false),
                "#1433 S14 A2: a prewarm kept running into the report window.");
            warmup.EndPrewarm(completed: false);
            warmup.EndReportWindow();
            Assert(warmup.TryBeginPrewarm(presentationActive: false),
                "#1433 S14 A2: an interrupted prewarm was not retried at the next quiet moment.");
        }

        // The retry that assembles the report over several frames runs on the HUD
        // and closes the report window from its finally. A disconnect or scene unload that destroys
        // the HUD mid-report never reaches that finally, and the window it left open would hold off every
        // later sprite prewarm for the rest of the session. Driven through the same window and
        // warmup production uses; the lifecycle hooks that call the teardown need Unity.
        private static void TearsDownAReportItsRetryAbandonedAtDisconnect()
        {
            var warmup = new PerformanceReportSpriteWarmup();
            var window = new PerformanceReportWindow<object>(warmup);

            // Round end: the report's first attempt opens the window and stage 1 holds the hidden row.
            Assert(window.Open(), "#1433 S14 P2: the report's first attempt did not open the report window.");
            object partialRow = new object();
            window.Hold(partialRow);
            Assert(!warmup.TryBeginPrewarm(window.IsActive),
                "#1433 S14 P2: a prewarm started while a report was part-way through its assembly.");

            // The HUD goes with the report InProgress: the retry's finally never runs, so nothing
            // releases the row or closes the window. Then the player disconnects.
            object abandoned = window.Abandon();
            Assert(ReferenceEquals(abandoned, partialRow),
                "#1433 S14 P2: the disconnect teardown did not hand back the part-built row to destroy.");
            Assert(!window.IsActive,
                "#1433 S14 P2: the report window still read active after the disconnect teardown.");
            Assert(window.Abandon() == null,
                "#1433 S14 P2: a second teardown (a new round after the disconnect) handed the row back again.");

            // The next lobby: the doors open.
            Assert(warmup.TryBeginPrewarm(window.IsActive),
                "#1433 S14 P2: after a disconnect abandoned an InProgress report, the next quiet moment's prewarm was rejected.");
            warmup.EndPrewarm(completed: true);
            Assert(window.Open(),
                "#1433 S14 P2: the next round's report could not open its window after the teardown.");
            window.Close();
        }
    }
}
