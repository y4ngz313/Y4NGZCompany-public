using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.Contracts._Shared;
using UnityEngine;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace PerformanceReportRegression
{
    internal static class Program
    {
        private static int Main()
        {
            PreservesQuietPlayerGap();
            ExpandsForLargePlayerIndex();
            IgnoresInvalidPlayerIndex();
            FormatsVanillaNotesHeader();
            StripsHeaderOnlySlots();
            UsesOneForwardOnlyEndgameAnimatorPass();
            OwnsTheXpPopupEntranceAndExitFade();
            AcceptsExternalPlayerNoteContributions();
            WritesOneLinePerActOnTheReport();
            SpeaksActLinesAsWhatThePlayerDid();
            DecoratesNoteLinesWithCrossPluginXpAmounts();
            KeepsTheShortenedNoteCatalogInBudget();
            KeepsItemSalesPercentagesWideEnough();
            VerifiesEventDrivenUiThemeOwnership();
            RestylesTheReportFromTheContractRetryPass();
            KeepsLedgerLayoutTunableInOnePlace();
            ColorsLedgerValuesByTheirEffectOnTheQuota();
            RendersNotesAtTheLargerSizeWithASafeBullet();
            SizesNotesFromTheirOwnSlotHeight();
            ReadsAsOneFamilyOfCellsInsideTheVanillaPanel();
            SizesTheRowToTheDrawnVanillaPanel();
            KeepsCellsInsideThePlateAndNothingVanillaOverThem();
            SpansTheBottomRowAtEveryCellCount();
            StandsDownWhenQuotaIsDisabled();
            KeepsCellsInsideTheViewportAtReferenceResolutions();
            SaysSuccessfulOrFailure();
            PreviewSampleCoversEveryLayoutCase();
            PreviewLedgerIsHandedBackUntouched();
            ListsEveryXpSourceInTheYourXpPanel();
            Console.WriteLine("Performance report regression tests passed.");
            return 0;
        }

        // #1204: the bottom row's cells used to take their width from the row HEIGHT and only
        // ever shrink, so a five-cell round - one modifier fewer than a six-cell one - drew a
        // small block floating in the middle of the report, and More Company's ~2.5x wider
        // panel left the cells stranded in the centre of a very wide row. The cells now span
        // the row at any cell count, on any panel.
        private static void SpansTheBottomRowAtEveryCellCount()
        {
            string reportUi = ReadReportUi();
            var tuning = new ReportCellLayoutTuning(
                ParseLayoutConstant(reportUi, "CellWidthPerRowHeight") * ParseLayoutConstant(reportUi, "CellWidthScale"),
                ParseLayoutConstant(reportUi, "GradeCellWidthMultiplier"),
                ParseLayoutConstant(reportUi, "CellGap"),
                ParseLayoutConstant(reportUi, "CellGapMaxRowHeightFraction"),
                ParseLayoutConstant(reportUi, "CellGapMaxRowWidthFraction"),
                ParseLayoutConstant(reportUi, "CellVerticalMarginMin"),
                ParseLayoutConstant(reportUi, "CellVerticalMarginRowFraction"));

            // A vanilla report panel at 16:9, and the same band plate under More Company's
            // wider panel (the row is clamped to RowWidthMax there). Five cells and six cells
            // have to look like the same row in all four.
            foreach (int cells in new[] { 5, 6 })
            {
                AssertCellsSpanTheRow(tuning, "16:9 panel", 702f, 68f, cells);
                AssertCellsSpanTheRow(tuning, "21:9 / More Company panel", 1200f, 68f, cells);
                // A row far wider than it is deep for its cell count: the cells stay full
                // width and the aspect caps their height instead of stretching them.
                AssertCellsSpanTheRow(tuning, "narrow tall band", 320f, 110f, cells);
            }

            // The height the placement asks for is the height at which the cells are at their
            // natural aspect, and fewer cells want a taller row because each one is wider.
            float sixWants = PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 6, 5);
            float fiveWants = PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 5, 4);
            Assert(sixWants > 0f && fiveWants > sixWants,
                $"A five-cell row wants a taller row than a six-cell one ({fiveWants:0.0} vs {sixWants:0.0}).");
            Assert(PerformanceReportCellLayout.RowHeightForWidth(tuning, 702f, 0, -1) == 0f,
                "With no cells the solver must hand the row height decision back to the caller.");
        }

        // #874 S6: the row is clamped to the camera viewport less RowScreenMargin at both
        // edges. Viewport widths are in Systems/UI/Canvas/EndgameStats/Text units: 902.5 is
        // the 2560x1440 dump (2026-09-25 Player.log); 888.9 is the 1920x1080 counterpart.
        private static void KeepsCellsInsideTheViewportAtReferenceResolutions()
        {
            string reportUi = ReadReportUi();
            var tuning = new ReportCellLayoutTuning(
                ParseLayoutConstant(reportUi, "CellWidthPerRowHeight") * ParseLayoutConstant(reportUi, "CellWidthScale"),
                ParseLayoutConstant(reportUi, "GradeCellWidthMultiplier"),
                ParseLayoutConstant(reportUi, "CellGap"),
                ParseLayoutConstant(reportUi, "CellGapMaxRowHeightFraction"),
                ParseLayoutConstant(reportUi, "CellGapMaxRowWidthFraction"),
                ParseLayoutConstant(reportUi, "CellVerticalMarginMin"),
                ParseLayoutConstant(reportUi, "CellVerticalMarginRowFraction"));
            float rowWidthMin = ParseLayoutConstant(reportUi, "RowWidthMin");
            float rowWidthMax = ParseLayoutConstant(reportUi, "RowWidthMax");
            float margin = ParseLayoutConstant(reportUi, "RowScreenMargin");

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
                    int gradeIndex = cellCount - 1;
                    var edges = new List<string>(cellCount);
                    for (int index = 0; index < cellCount; index++)
                    {
                        ReportCellRect cell = PerformanceReportCellLayout.Solve(
                            tuning, placement.Width, rowHeight, cellCount, gradeIndex, index);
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
            int gradeIndex = cellCount - 1;
            float band = PerformanceReportCellLayout.BandHeight(tuning, rowHeight);
            float previousMax = 0f;
            float unitWidth = 0f;
            string where = $"{label}, {cellCount} cells";

            for (int i = 0; i < cellCount; i++)
            {
                ReportCellRect cell = PerformanceReportCellLayout.Solve(
                    tuning, rowWidth, rowHeight, cellCount, gradeIndex, i);
                float width = (cell.MaxX - cell.MinX) * rowWidth;
                float height = (cell.MaxY - cell.MinY) * rowHeight;

                Assert(cell.MinX >= previousMax - 0.0005f,
                    $"{where}: cell {i} overlaps the cell before it.");
                Assert(width > 1f && height > 1f, $"{where}: cell {i} collapsed.");
                Assert(height <= band + 0.01f,
                    $"{where}: cell {i} is taller than the row's band ({height:0.0} > {band:0.0}).");
                Assert(Math.Abs((1f - cell.MaxY) - cell.MinY) < 0.0005f,
                    $"{where}: cell {i} is not centred in the band.");

                if (i == gradeIndex)
                {
                    Assert(width > unitWidth * 1.5f,
                        $"{where}: the GRADE cell must stay the wide one ({width:0.0} vs {unitWidth:0.0}).");
                }
                else
                {
                    if (unitWidth > 0f)
                    {
                        Assert(Math.Abs(width - unitWidth) < 0.01f,
                            $"{where}: every cell but GRADE must share one width.");
                    }

                    unitWidth = width;
                }

                if (i == 0)
                    Assert(cell.MinX <= 0.0005f, $"{where}: the row must start at the left edge.");

                previousMax = cell.MaxX;
            }

            Assert(previousMax >= 0.999f,
                $"{where}: the cells must reach the row's right edge (reached {previousMax:0.###}).");
        }

        // #747 (Lawson, 2026-09-03/04): the cells sat on the band plate's edges, a note ran
        // past the panel, the single chevron cluttered the gaps, and vanilla's animator drew a
        // second grade letter over the GRADE cell late in the report.
        private static void KeepsCellsInsideThePlateAndNothingVanillaOverThem()
        {
            string reportUi = ReadReportUi();

            // The row is inset from the measured plate on all four sides, and the inset plate
            // caps the row height whatever the fallback minimum says.
            foreach (string name in new[] { "RowPlateInsetXFraction", "RowPlateInsetXMin", "RowPlateInsetYFraction", "RowPlateInsetYMin" })
            {
                Assert(reportUi.Contains("internal const float " + name, StringComparison.Ordinal),
                    $"Plate inset {name} must be a named layout constant.");
            }
            Assert(reportUi.Contains("bandTop = band.TopY - insetY;", StringComparison.Ordinal)
                   && reportUi.Contains("bandBottom = band.FullBottomY + insetY;", StringComparison.Ordinal)
                   && reportUi.Contains("minX = band.MinX + insetX;", StringComparison.Ordinal)
                   && reportUi.Contains("maxX = band.MaxX - insetX;", StringComparison.Ordinal),
                "The row must be inset from the band plate on all four sides.");
            Assert(reportUi.Contains("height = Mathf.Min(height, Mathf.Max(1f, bandTop - bandBottom));", StringComparison.Ordinal),
                "On the measured plate the inset band must cap the row height.");
            float insetY = ParseLayoutConstant(reportUi, "RowPlateInsetYFraction");
            float insetX = ParseLayoutConstant(reportUi, "RowPlateInsetXFraction");
            Assert(insetY >= 0.08f && insetY <= 0.2f && insetX >= 0.02f && insetX <= 0.08f,
                "Plate insets must be visible but not swallow the plate.");

            // Neither modifier nor result cells draw chevron connectors.
            Assert(!reportUi.Contains("ConnectorStep", StringComparison.Ordinal),
                "The single chevron between modifier cells must be gone.");
            Assert(reportUi.Contains("internal const string ConnectorResult = \"\";", StringComparison.Ordinal),
                "The revised quota must not draw a result chevron.");

            // Notes stay inside the drawn panel.
            Assert(reportUi.Contains("private static void ClampPlayerNotesToPanel(HUDManager hud, RectTransform coordinateRoot)", StringComparison.Ordinal)
                   && reportUi.Contains("internal const float NotePanelRightMargin", StringComparison.Ordinal),
                "Note labels must be clamped inside the drawn panel.");
            int placed = reportUi.IndexOf("bool placedFromVanillaBottomRow = TryPlaceReportRowInVanillaBottomRow(row, hud, reportRoot, boxes);", StringComparison.Ordinal);
            int clamp = reportUi.IndexOf("ClampPlayerNotesToPanel(hud, reportRoot);", StringComparison.Ordinal);
            Assert(placed >= 0 && clamp > placed,
                "The note clamp must run after the panel has been measured by the row placement.");

            // Nothing vanilla draws over the row for the whole report: the hide is re-asserted
            // every LateUpdate by a component that lives and dies with the row.
            int suppressor = reportUi.IndexOf("private sealed class VanillaBottomRowSuppressor : MonoBehaviour", StringComparison.Ordinal);
            int lateUpdate = suppressor >= 0 ? reportUi.IndexOf("private void LateUpdate()", suppressor, StringComparison.Ordinal) : -1;
            int reassert = lateUpdate >= 0 ? reportUi.IndexOf("ReassertVanillaBottomRowHidden();", lateUpdate, StringComparison.Ordinal) : -1;
            Assert(suppressor >= 0 && lateUpdate > suppressor && reassert > lateUpdate && reassert - lateUpdate < 160,
                "A suppressor component must re-assert the vanilla bottom-row hide each LateUpdate.");
            int hide = reportUi.IndexOf("HideVanillaBottomRowBlock(hud, reportRoot);", StringComparison.Ordinal);
            int ensure = reportUi.IndexOf("EnsureVanillaBottomRowSuppressor(row);", StringComparison.Ordinal);
            Assert(hide >= 0 && ensure > hide && ensure - hide < 120,
                "The suppressor must be attached right after the one-shot hide pass.");
            Assert(reportUi.Contains("if (obj == null || !obj.activeSelf)", StringComparison.Ordinal)
                   && reportUi.Contains("_trimmedOutlineSheet.sprite = _trimmedOutlineSheetSprite;", StringComparison.Ordinal),
                "The re-assert must cover both the hidden objects and the trimmed outline sheet.");
            Assert(reportUi.Contains("ReassertedVanillaBottomRowObjects.Clear();", StringComparison.Ordinal),
                "Restore must forget the re-hidden set with the hidden list.");
        }

        // #747: the row is the panel's width and its fill is the panel's own art. The old
        // placement sized the row to the BGBoxes/Lines container rects (about 1.4x the drawn
        // panel on the live build) and widened it further whenever the cells wanted more.
        private static void SizesTheRowToTheDrawnVanillaPanel()
        {
            string reportUi = ReadReportUi();
            string sprites = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared",
                "PerformanceReportSurfaceSprites.cs"));

            Assert(reportUi.Contains("private static Graphic FindVanillaPanelGraphic(", StringComparison.Ordinal)
                   && reportUi.Contains("\"endgameStatsBG\"", StringComparison.Ordinal),
                "The row must measure itself against the drawn panel graphic, found by its vanilla sprite name first.");
            Assert(!reportUi.Contains("maxX = minX + desiredWidth;", StringComparison.Ordinal),
                "The row must never be widened past the panel to suit the cells; the cells shrink to the row.");
            Assert(reportUi.Contains("Mathf.Min(bandTop - bandBottom, heightForWidth)", StringComparison.Ordinal),
                "Row height must also be capped by the width the panel allows, or shrunk cells turn into slivers.");
            Assert(reportUi.Contains("private static bool TryCreateVanillaPanelClone(", StringComparison.Ordinal)
                   && reportUi.Contains("if (TryCreateVanillaPanelClone(row, vanillaPanel))", StringComparison.Ordinal),
                "The row's fill must be a clone of the panel graphic, with the opaque scrub as the fallback only.");
            Assert(reportUi.Contains("private sealed class VanillaPanelCloneFollower : MonoBehaviour", StringComparison.Ordinal)
                   && reportUi.Contains("if (_target.color != _source.color)", StringComparison.Ordinal),
                "The clone must follow the source's live color with a change-guarded write.");
            Assert(reportUi.Contains("PerformanceReportThemeMeshEffect.TryMirror(source, image);", StringComparison.Ordinal),
                "A theme retint of the panel must reach the clone.");
            Assert(reportUi.Contains("if (name == VanillaPanelCloneName)", StringComparison.Ordinal)
                   && reportUi.Contains("else if (name == VanillaBottomScrubName)", StringComparison.Ordinal),
                "The theme pass must skip the clone and recolor the scrub by the name the scrub is actually given.");
            Assert(!reportUi.Contains("\"VanillaBottomRowScrubMask\"", StringComparison.Ordinal),
                "The old scrub name never matched the object; it must not come back.");
            Assert(reportUi.Contains("private static void DumpEndgameStatsHierarchyOnce(", StringComparison.Ordinal)
                   && reportUi.Contains("if (_hierarchyDumped || coordinateRoot == null)", StringComparison.Ordinal),
                "One hierarchy dump per report, so the retry loop cannot flood the log.");
            Assert(reportUi.Contains("_hierarchyDumped = false;", StringComparison.Ordinal)
                   && reportUi.Contains("_vanillaPanelGraphic = null;", StringComparison.Ordinal),
                "Restore must drop the panel reference and re-arm the dump.");
            // The second pass: the row is sized to the DRAWN art, not the padded rect. The
            // panel sprite's plates are measured from its pixels (vanilla table as fallback),
            // mapped through the panel Image's rect so More Company's widening carries them,
            // and the row's fill is the lower band plate carved 1:1 - never the whole sprite
            // stretched into the row. The cell frame is one player box carved from the
            // endgameStatsBoxes sheet; it must never be the panel background again.
            Assert(sprites.Contains("internal static bool TryGetPanelArt(Sprite panelSprite, out VanillaPanelArt art)", StringComparison.Ordinal)
                   && sprites.Contains("private static bool TryMeasurePanelArt(Sprite sprite, out VanillaPanelArt art)", StringComparison.Ordinal)
                   && sprites.Contains("new VanillaPanelArt(60f, 918f, 76f, 822f, 231f, 91f, 76f, \"vanilla table\")", StringComparison.Ordinal),
                "The panel art's drawn extents must be measured from its pixels, with the verified vanilla plate table as the fallback.");
            Assert(sprites.Contains("internal static Sprite GetPanelBandSprite(Sprite panelSprite)", StringComparison.Ordinal)
                   && reportUi.Contains("PerformanceReportSurfaceSprites.GetPanelBandSprite(sourceImage.sprite)", StringComparison.Ordinal)
                   && !reportUi.Contains("image.sprite = sourceImage.sprite;", StringComparison.Ordinal),
                "The row's fill must be the band plate carved from the panel sprite, not the whole padded sprite stretched into the row.");
            Assert(reportUi.Contains("private static bool TryGetDrawnPanelBounds(", StringComparison.Ordinal)
                   && reportUi.Contains("if (image.preserveAspect)", StringComparison.Ordinal)
                   && reportUi.Contains("bandTop = band.TopY - insetY;", StringComparison.Ordinal)
                   && reportUi.Contains("minX = band.MinX + insetX;", StringComparison.Ordinal),
                "The row must be placed on the drawn band plate, mapped through the panel Image's rect.");
            Assert(sprites.Contains("private const string VanillaBoxSheetSpriteName = \"endgameStatsBoxes\";", StringComparison.Ordinal)
                   && sprites.Contains("return CarveVanillaBox(sheet);", StringComparison.Ordinal)
                   && !sprites.Contains("FindDescendantByName(reportRoot, \"BGBoxes\")", StringComparison.Ordinal),
                "The cell frame must be one box carved from the endgameStatsBoxes sheet, never the panel background found under BGBoxes.");
            Assert(reportUi.Contains("_vanillaPanelBand = null;", StringComparison.Ordinal),
                "Restore must drop the band placement with the panel reference.");

            // The third pass: the band plate is translucent, so nothing drawn over the
            // outline sheet can hide its baked COLLECTED box and GRADE label. The sheet is
            // swapped for a copy cut at the band's top edge with its rect shrunk to match,
            // restored on Restore, and with it trimmed the row draws no fill at all. Frames
            // draw their 9-slice at the sheet's on-screen scale, the vanilla family is the
            // two hues vanilla's own text uses, and figure glyphs the report font lacks are
            // dropped instead of drawn by a fallback font.
            Assert(reportUi.Contains("private static void TrimVanillaOutlineSheet(", StringComparison.Ordinal)
                   && reportUi.Contains("TrimVanillaOutlineSheet(cleanupRoot, reportRoot, hiddenDescriptions);", StringComparison.Ordinal)
                   && reportUi.Contains("sheetRect.anchoredPosition.y + (1f - sheetRect.pivot.y) * cutUnits", StringComparison.Ordinal)
                   && sprites.Contains("internal static Sprite GetOutlineSheetAboveBand(Sprite sheet, float cutRowFromBottom)", StringComparison.Ordinal),
                "The outline sheet must be cut at the band's top edge with its rect shrunk from the bottom, keeping the top edge fixed.");
            Assert(reportUi.Contains("RestoreVanillaOutlineSheet();", StringComparison.Ordinal)
                   && reportUi.Contains("_trimmedOutlineSheet.sprite = _trimmedOutlineSheetOriginalSprite;", StringComparison.Ordinal),
                "The trimmed sheet must be restored with the rest of the hidden vanilla objects.");
            Assert(reportUi.Contains("if (OutlineSheetTrimmed)\n                return;", StringComparison.Ordinal)
                   || reportUi.Contains("if (OutlineSheetTrimmed)\r\n                return;", StringComparison.Ordinal),
                "With the sheet trimmed the row draws no fill: a clone over the translucent plate doubles its alpha.");
            Assert(reportUi.Contains("frame.pixelsPerUnitMultiplier = PerformanceReportSurfaceSprites.VanillaBoxFramePixelsPerUnitMultiplier(rect);", StringComparison.Ordinal)
                   && sprites.Contains("return _vanillaOutlineSheetPixelsPerUnit * reference / spritePixelsPerUnit;", StringComparison.Ordinal),
                "The carved frame's 9-slice must draw at the sheet's own pixels per unit, not at canvas scale.");
            Assert(reportUi.Contains("private static readonly Color VanillaReportAccent = new Color(1.00f, 0.196f, 0.00f, 1f);", StringComparison.Ordinal)
                   && reportUi.Contains("private static readonly Color VanillaReportDim = new Color(1.00f, 0.32f, 0.12f, 1f);", StringComparison.Ordinal)
                   && reportUi.Contains("private static readonly Color VanillaReportDanger = VanillaReportAccent;", StringComparison.Ordinal),
                "Under the vanilla family the row draws in vanilla's #FF3200 and #FF521F only; no separate danger red.");
            Assert(reportUi.Contains("private const string ReportFigureGlyphs = \"$+-%/\";", StringComparison.Ordinal)
                   && !reportUi.Contains("FigureGlyph(\"$\")", StringComparison.Ordinal)
                   && reportUi.Contains("return value.ToString(System.Globalization.CultureInfo.InvariantCulture);", StringComparison.Ordinal)
                   && reportUi.Contains("string sign = FigureGlyph(box != null && box.IsIncrease ? \"+\" : \"-\");", StringComparison.Ordinal)
                   && reportUi.Contains("if (FontHasGlyphs(candidates[i].font, ReportFigureGlyphs))", StringComparison.Ordinal),
                "Figure glyphs must come from a vanilla report font that has them, or be dropped, never drawn by a fallback font.");

            // The vanilla family draws in one hue: no white lead, no fourth muted tone.
            Assert(reportUi.Contains("private static Color LeadValueColor => UseVanillaReportFamily ? ThemeAccent : UiTheme.White;",
                       StringComparison.Ordinal),
                "Under the vanilla family the lead value must take the accent, not white.");
            Assert(reportUi.Contains("private static readonly Color VanillaReportMuted = VanillaReportDim;", StringComparison.Ordinal),
                "Under the vanilla family the muted slot must be the dim slot.");
        }

        // #748: Quota Enabled=false switches the whole extension off, on every machine.
        private static void StandsDownWhenQuotaIsDisabled()
        {
            string shared = Path.Combine(FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundEnd = File.ReadAllText(Path.Combine(shared, "MoonContractRoundEndState.cs"));
            string network = File.ReadAllText(Path.Combine(shared, "QuotaSyncNetwork.cs"));

            int predicate = roundEnd.IndexOf("private static bool ShouldRenderPerformanceReport(Outcome outcome)", StringComparison.Ordinal);
            int gate = roundEnd.IndexOf("if (!outcome.QuotaOverhaulEnabled)", StringComparison.Ordinal);
            int hasContract = roundEnd.IndexOf("return outcome.HasContract", predicate, StringComparison.Ordinal);
            Assert(predicate >= 0 && gate > predicate && hasContract > gate,
                "The render predicate must check the quota toggle before anything else.");
            Assert(roundEnd.Contains("QuotaOverhaulEnabled = QuotaOverhaulRules.IsEnabled,", StringComparison.Ordinal),
                "Every captured outcome must carry the host's quota toggle.");
            Assert(roundEnd.Contains("_pending.QuotaOverhaulEnabled = report.QuotaOverhaulEnabled;", StringComparison.Ordinal)
                   && roundEnd.Contains("QuotaOverhaulEnabled = outcome.QuotaOverhaulEnabled,", StringComparison.Ordinal),
                "The toggle must ride the host's round-end report so clients follow the host, not their own config.");
            Assert(network.Contains("writer.WriteValueSafe(report.QuotaOverhaulEnabled ? (byte)1 : (byte)0);", StringComparison.Ordinal),
                "The toggle must be written to the wire.");
            int trailing = network.IndexOf("report.QuotaOverhaulEnabled = true;", StringComparison.Ordinal);
            int tryRead = network.IndexOf("if (reader.TryBeginRead(1))", StringComparison.Ordinal);
            Assert(trailing >= 0 && tryRead > trailing,
                "The toggle is a trailing field: default true, read only when the bytes are there, so an older host still works.");
        }

        // #749: the report and the merged notification say what the DIRECTIVE cell says.
        private static void SaysSuccessfulOrFailure()
        {
            string shared = Path.Combine(FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundEnd = File.ReadAllText(Path.Combine(shared, "MoonContractRoundEndState.cs"));
            string notification = File.ReadAllText(Path.Combine(shared, "ContractResultNotification.cs"));
            string reportUi = ReadReportUi();

            Assert(roundEnd.Contains("\\u00B7 SUCCESSFUL\"", StringComparison.Ordinal)
                   && roundEnd.Contains("\\u00B7 FAILURE\"", StringComparison.Ordinal)
                   && notification.Contains("\\u00B7 SUCCESSFUL\"", StringComparison.Ordinal)
                   && notification.Contains("\\u00B7 FAILURE\"", StringComparison.Ordinal),
                "Titles must read SUCCESSFUL or FAILURE.");
            Assert(!roundEnd.Contains("\\u00B7 FULFILLED\"", StringComparison.Ordinal)
                   && !roundEnd.Contains("\\u00B7 VOIDED\"", StringComparison.Ordinal)
                   && !notification.Contains("VOIDED", StringComparison.Ordinal)
                   && !notification.Contains("FULFILLED", StringComparison.Ordinal),
                "No round-end surface may still say FULFILLED or VOIDED.");
            Assert(reportUi.Contains("value.EndsWith(\" \\u00B7 SUCCESSFUL\"", StringComparison.Ordinal)
                   && reportUi.Contains("value.EndsWith(\" \\u00B7 FAILURE\"", StringComparison.Ordinal)
                   && reportUi.Contains("value.EndsWith(\" \\u00B7 FULFILLED\"", StringComparison.Ordinal)
                   && reportUi.Contains("value.EndsWith(\" \\u00B7 VOIDED\"", StringComparison.Ordinal),
                "Restore must recognise both the new and the old title suffixes.");
        }

        // The endgame clip is held at speed 0 for the whole XP hold window, so the
        // level box can only animate in or out through a fade we drive ourselves.
        private static void OwnsTheXpPopupEntranceAndExitFade()
        {
            string root = FindRepositoryRoot();
            string reportUi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractPerformanceReportUi.cs"));

            Assert(reportUi.Contains("EnsureXpPopupFadeGroup(hud)", StringComparison.Ordinal),
                "XP popup must own a CanvasGroup it can fade.");
            Assert(reportUi.Contains("if (group == _xpPopupFadeGroup)", StringComparison.Ordinal),
                "The owned fade must be excluded from the XP visibility gate, or the entrance never arms.");
            Assert(reportUi.Contains("RestoreXpPopupFadeGroup();", StringComparison.Ordinal),
                "The owned fade must be handed back so a killed sequence cannot hide the box forever.");

            int pause = reportUi.IndexOf("PauseXpPopupAnimatorAtValueStart(hud, plan);", StringComparison.Ordinal);
            int fadeIn = reportUi.IndexOf("yield return FadeXpPopup(hud, 0f, 1f);", StringComparison.Ordinal);
            Assert(pause >= 0 && fadeIn > pause,
                "The entrance fade must run after the animator is frozen, or the held clip overwrites it.");

            int fadeOut = reportUi.IndexOf("yield return FadeXpPopup(hud, _xpPopupFadeGroup", StringComparison.Ordinal);
            int exitAnimator = reportUi.IndexOf("yield return PlayXpPopupExitAnimator(hud, plan);", StringComparison.Ordinal);
            Assert(fadeOut >= 0 && exitAnimator > fadeOut,
                "The exit fade must finish before the endgame animator is released to close.");
        }

        // Sibling plugins put employee facts in the Notes column instead of drawing
        // their own overlay onto the report canvas.
        private static void AcceptsExternalPlayerNoteContributions()
        {
            string root = FindRepositoryRoot();
            string roundStats = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));

            Assert(roundStats.Contains("AddExternalNoteCandidates(candidates, stats, ref order);", StringComparison.Ordinal),
                "Contributed notes must be offered as note candidates.");
            Assert(roundStats.Contains("NoteCategory.EmployeeRecord", StringComparison.Ordinal),
                "Contributed notes need their own category so they cannot evict contract facts.");
            Assert(roundStats.Contains("MaximumExternalNotePriority", StringComparison.Ordinal),
                "Contributed note priority must be clamped below the built-in fact tiers.");
            Assert(roundStats.Contains("PerformanceReportNoteContributions.Clear(reason);", StringComparison.Ordinal),
                "Contributed notes must not leak across rounds.");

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

        // #470. Upgrades tells the report what an action was worth; the report appends
        // " (N XP)" to the line it was already going to write. The seam must be inert
        // when nobody registers, and must never invent a line of its own.
        // #794 (Lawson, 2026-09-03): one Blackout Audit round produced three Notes lines for
        // one act, and a partial restore produced none. Each breaker zone is its own credit to
        // the player who flipped it, the line reads "> Restored the breaker box" (#1202), the full restore
        // merges into it, and a sub-objective line displaces the contract presence filler.
        private static void WritesOneLinePerActOnTheReport()
        {
            string shared = Path.Combine(FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundStats = File.ReadAllText(Path.Combine(shared, "MoonContractRoundStats.cs"));
            // #1202 moved the kind enum into its own engine-free file; the publisher and its kinds
            // are still one text for these structural checks.
            string events = File.ReadAllText(Path.Combine(shared, "ContractProgressionEvents.cs"))
                            + File.ReadAllText(Path.Combine(shared, "ContractProgressionEventKind.cs"));
            string state = File.ReadAllText(Path.Combine(shared, "MoonContractState.cs"));

            Assert(events.Contains("BlackoutBreakerRestored = 18", StringComparison.Ordinal)
                   && events.Contains("internal static void PublishBlackoutBreakerRestored(int zoneIndex, int zoneCount, int restoredCount, ulong actorClientId)", StringComparison.Ordinal),
                "Each restored breaker zone must publish its own attributed progression event.");
            int mark = state.IndexOf("private static void MarkBlackoutBreakerZoneRestored(", StringComparison.Ordinal);
            int zoneRestored = mark >= 0 ? state.IndexOf("zone.Restored = true;", mark, StringComparison.Ordinal) : -1;
            int zonePublish = zoneRestored >= 0
                ? state.IndexOf("ContractProgressionEvents.PublishBlackoutBreakerRestored(", zoneRestored, StringComparison.Ordinal)
                : -1;
            Assert(mark >= 0 && zoneRestored > mark && zonePublish > zoneRestored && zonePublish - zoneRestored < 900,
                "The per-zone credit must be published where the zone is marked restored.");
            int single = state.IndexOf("CompleteBlackoutAudit(\"single breaker box\");", StringComparison.Ordinal);
            Assert(single >= 0 && state.LastIndexOf("PublishBlackoutBreakerRestored(0, 1, 1,", StringComparison.Ordinal) < single
                   && state.LastIndexOf("PublishBlackoutBreakerRestored(0, 1, 1,", StringComparison.Ordinal) > single - 400,
                "The single-breaker fallback path must publish the per-breaker credit too.");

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
            int presence = roundStats.IndexOf("private static void AddContractPresenceNoteCandidate(", StringComparison.Ordinal);
            int suppress = roundStats.IndexOf("if (stats.SubObjectives.Count > 0)", presence >= 0 ? presence : 0, StringComparison.Ordinal);
            int duration = roundStats.IndexOf("string duration = FormatDurationCompact(stats.TimeInsideFactorySeconds);", presence >= 0 ? presence : 0, StringComparison.Ordinal);
            Assert(presence >= 0 && suppress > presence && duration > suppress,
                "A player holding a sub-objective line must not also get the contract presence line.");

            // #805: every contract that can be assigned needs a presence case, or a crew member
            // who earned no sub-objective on it drops off the report with no line at all.
            int presenceEnd = roundStats.IndexOf("private static void AddInteriorNoteCandidate(", presence >= 0 ? presence : 0, StringComparison.Ordinal);
            string presenceBody = presence >= 0 && presenceEnd > presence
                ? roundStats.Substring(presence, presenceEnd - presence)
                : string.Empty;
            string[] contracts =
            {
                "ShadowRaid", "BlackoutAudit", "Survey", "Whistleblower", "ContainmentBreach",
                "PestControl", "WasteDisposal", "Defuse", "Payload",
                "LguDataRetrieval", "LguExtermination", "LguExtraction", "LguExorcism", "LguDefusal"
            };
            foreach (string contract in contracts)
            {
                Assert(presenceBody.Contains("case MoonContractType." + contract + ":", StringComparison.Ordinal),
                    $"MoonContractType.{contract} has no contract presence note case, so a crew member who earned no "
                    + "sub-objective on it gets no line naming the directive at all.");
            }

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

        // #1202 (Lawson, 2026-09-22): an act line says what the player did - verb first, past
        // tense, no trailing period - and a repeat count reads inside the sentence except on the
        // two kinds Lawson kept on a trailing "xN". The wording lives in the engine-free
        // PerformanceReportWording, so this runs it rather than reading it back as source text.
        private static void SpeaksActLinesAsWhatThePlayerDid()
        {
            // Kind, audit-lever variant, whether the count sits inside the sentence, and the line
            // at one act and at three. This is Lawson's approved table, verbatim.
            (ContractProgressionEventKind Kind, bool Lever, bool CountInLabel, string One, string Three)[] table =
            {
                (ContractProgressionEventKind.BlackoutBreakerRestored, false, true, "Restored the breaker box", "Restored 3 breaker boxes"),
                (ContractProgressionEventKind.BlackoutAuditRestored, false, true, "Restored the breaker box", "Restored 3 breaker boxes"),
                (ContractProgressionEventKind.BlackoutAuditRestored, true, true, "Pulled the audit lever", "Pulled the audit lever"),
                (ContractProgressionEventKind.WhistleblowerSighted, false, false, "Spotted the Whistleblower", "Spotted the Whistleblower"),
                (ContractProgressionEventKind.WhistleblowerNeutralized, false, false, "Killed the Whistleblower", "Killed the Whistleblower"),
                (ContractProgressionEventKind.SurveyDronePlaced, false, true, "Planted a survey beacon", "Planted 3 survey beacons"),
                (ContractProgressionEventKind.ShadowRaidDrillAttached, false, false, "Mounted the breach drill", "Mounted the breach drill"),
                (ContractProgressionEventKind.ShadowRaidDrillCompleted, false, false, "Cracked the container", "Cracked the container"),
                (ContractProgressionEventKind.ShadowRaidHardDriveRecovered, false, false, "Recovered the hard drive", "Recovered the hard drive"),
                (ContractProgressionEventKind.ContainmentBreachWaveSurvived, false, true, "Survived wave 1", "Survived wave 3"),
                (ContractProgressionEventKind.DefuseCorrectWire, false, true, "Cut the correct wire", "Cut 3 correct wires"),
                (ContractProgressionEventKind.DefuseCorrectCode, false, false, "Entered the defuse code", "Entered the defuse code"),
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

            // Crew-wide outcomes and the Blacksite departure are stated by the DIRECTIVE box, so
            // they must stay unnamed: an empty line is what makes the report drop them. The #1195
            // side objectives are not contract events and have no report wording either.
            ContractProgressionEventKind[] silentKinds =
            {
                ContractProgressionEventKind.ContractCompleted,
                ContractProgressionEventKind.ContractFailed,
                ContractProgressionEventKind.BlacksiteObjectiveDeparted,
                ContractProgressionEventKind.PayloadPilotSeconds,
                ContractProgressionEventKind.SideObjectiveStepCompleted,
                ContractProgressionEventKind.SideObjectiveCompleted,
                ContractProgressionEventKind.SideObjectiveRewardClaimed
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
                                     "Breach container drilled", "Hard drive recovered", "Defuse wire cut",
                                     "Defuse code accepted", "Specimen contained", "Waste incinerated",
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

            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundStats = File.ReadAllText(Path.Combine(shared, "MoonContractRoundStats.cs"));

            Assert(roundStats.Contains("PerformanceReportXpAmounts.Clear(reason);", StringComparison.Ordinal),
                "XP amounts must be dropped on the round reset, next to the note contributions.");

            // The cap covers the whole rendered line: a decorated candidate spends part of the
            // budget on its suffix.
            Assert(roundStats.Contains("int budget = NoteWordLimit - CountWords(suffix);", StringComparison.Ordinal),
                "A decorated line must reserve its suffix out of the word budget before capping the prose.");
            Assert(roundStats.Contains(
                    "string normalized = EnforceNoteWordLimit(NormalizeNoteBullet(text), budget) + suffix;",
                    StringComparison.Ordinal),
                "The prose must be re-bulleted, capped against the reduced budget, then decorated.");

            BudgetsTheXpSuffixOutOfUnboundedExternalNotes();

            // The ruling on #470: crew-wide contract outcomes get no per-player line, so
            // they must stay unnamed by the act wording and undecorated.
            Assert(PerformanceReportWording.DescribeAct(ContractProgressionEventKind.ContractCompleted, false, 1).Length == 0
                   && PerformanceReportWording.DescribeAct(ContractProgressionEventKind.ContractFailed, false, 1).Length == 0,
                "Contract completion and failure must remain without a per-player note to decorate.");

            // #406 kinds must reach the report at all before they can be decorated.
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

        // The prose was shortened so a decorated line still fits the HUD. Parse the frozen
        // catalog out of the source and measure it the way BuildNoteCatalogAudit does
        // (which cannot run here - it needs UnityEngine).
        private static void KeepsTheShortenedNoteCatalogInBudget()
        {
            string root = FindRepositoryRoot();
            string roundStats = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));

            int start = roundStats.IndexOf("NoteCatalogSamples =", StringComparison.Ordinal);
            Assert(start >= 0, "The frozen note catalog must still exist.");
            int open = roundStats.IndexOf('{', start);
            int close = roundStats.IndexOf("};", open, StringComparison.Ordinal);
            Assert(open > 0 && close > open, "The note catalog literal must be parseable.");

            var samples = new List<string>();
            foreach (string raw in roundStats.Substring(open, close - open).Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith("\"", StringComparison.Ordinal))
                    continue;

                int end = line.IndexOf('"', 1);
                if (end > 1)
                    samples.Add(line.Substring(1, end - 1));
            }

            Assert(samples.Count >= 20, $"Expected the full catalog, parsed {samples.Count}.");

            int total = 0;
            int max = 0;
            foreach (string sample in samples)
            {
                int words = sample.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
                total += words;
                max = Math.Max(max, words);
                Assert(words <= 7, $"Catalog stem over the seven-word budget: '{sample}' ({words}).");
            }

            // Two words of decoration on the longest stem must still clear the hard cap.
            Assert(max + 2 <= 12, $"A decorated worst-case line would exceed the twelve-word cap ({max} + 2).");
            double average = total / (double)samples.Count;
            Assert(average <= 6.0, $"The catalog is still wordy: average {average:0.00} words.");

            // The old wordy register must be gone from the authoring sites too.
            foreach (string phrase in new[]
                     {
                         "in scrap value to the ship", "hostile creature", "during the operation",
                         "reached extraction", "official cause remains unknown"
                     })
            {
                Assert(!roundStats.Contains(phrase, StringComparison.Ordinal),
                    $"Wordy stem '{phrase}' survived the shortening.");
            }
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

        private static void FormatsVanillaNotesHeader()
        {
            Assert(PerformanceReportNoteSlots.FormatHudText(string.Empty) == "Notes: \n",
                "Quiet player should retain the vanilla Notes header.");
            Assert(PerformanceReportNoteSlots.FormatHudText("* Delivered scrap") == "Notes: \n* Delivered scrap",
                "Generated facts should render under the vanilla Notes header.");
        }

        // #654: vanilla seeds slots with a bare "Notes: " header. Capturing that as foreign
        // body text stacked a second header once our writer prepended its own.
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
            Assert(PerformanceReportNoteSlots.FormatHudText("* Ours.", "Notes: ")
                    == "Notes: \n* Ours.",
                "Composing over a header-only slot must yield exactly one header.");
        }

        private static void UsesOneForwardOnlyEndgameAnimatorPass()
        {
            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string reportUi = File.ReadAllText(Path.Combine(shared, "ContractPerformanceReportUi.cs"));
            string patches = File.ReadAllText(Path.Combine(shared, "MoonContractPatches.cs"));

            Assert(!reportUi.Contains("animator.SetTrigger(plan.AnimatorTriggerName);", StringComparison.Ordinal),
                "XP replay must not retrigger displayStats.");
            Assert(!reportUi.Contains("animator.Play(stateHash, 0, 0f);", StringComparison.Ordinal),
                "XP replay must not restart the full report state at normalized zero.");
            Assert(!reportUi.Contains("SetLevelUpCanvasGroupsVisible", StringComparison.Ordinal),
                "XP replay must not force all report ancestor canvas groups visible.");
            Assert(!reportUi.Contains("FastForwardEndgameStatsAnimatorToClose", StringComparison.Ordinal),
                "The shared endgame animator must never close and then rewind for XP.");
            Assert(!reportUi.Contains("SuppressPerformanceReportDuringXpReplay", StringComparison.Ordinal),
                "The live report must remain the same instance while its animator advances into XP.");
            Assert(reportUi.Contains("ContinueEndgameStatsAnimatorIntoXpEntrance", StringComparison.Ordinal),
                "XP sequencing must attach to the active endgame animator pass.");
            Assert(reportUi.Contains("currentNormalizedTime < plan.EntranceStartNormalized", StringComparison.Ordinal),
                "The endgame animator may only seek forward to the XP entrance.");
            Assert(reportUi.Contains("animator.Play(plan.AnimatorStateHash, 0, plan.EntranceStartNormalized);", StringComparison.Ordinal),
                "The single allowed seek must target the XP entrance in the active pass.");
            Assert(!reportUi.Contains("animator.Play(plan.AnimatorStateHash, 0, plan.ValueStartNormalized);", StringComparison.Ordinal),
                "Pausing for XP values must not resample or rewind the endgame state.");
            Assert(reportUi.Contains("Func<bool> externalPresentationActive = null", StringComparison.Ordinal),
                "Company sequencer must wait for the real Upgrades presentation lifecycle.");
            Assert(reportUi.Contains("Time.realtimeSinceStartup - visibleSince >= plan.EntranceSeconds", StringComparison.Ordinal),
                "XP replay must remain visible through the complete entrance interval before pausing.");
            Assert(reportUi.Contains("IsXpRectOnScreen(levelUpBox, canvas)", StringComparison.Ordinal),
                "XP replay visibility must reject an off-screen active hierarchy.");
            Assert(!reportUi.Contains("return animator != null && animator.gameObject.activeInHierarchy;", StringComparison.Ordinal),
                "An active level animator alone must not count as a visible XP popup.");
            Assert(patches.Contains("Coalesced duplicate delayed Y4NGZUpgrades XP/token UI request", StringComparison.Ordinal),
                "Duplicate delayed XP requests must be coalesced.");
            Assert(patches.Contains("WaitForXpPopupSequence(hud, IsUpgradesPresentationActive)", StringComparison.Ordinal),
                "Company sequencer must poll Upgrades presentation completion before exit.");
            Assert(patches.Contains("MarkPresentationWindowReady", StringComparison.Ordinal),
                "Company must resolve the Upgrades readiness handoff.");

            int entranceWait = patches.IndexOf(
                "yield return ContractPerformanceReportUi.WaitForXpPopupEntrance(hud);",
                StringComparison.Ordinal);
            int readySignal = patches.IndexOf("MarkUpgradesPresentationWindowReady(hud);", StringComparison.Ordinal);
            int showRoundXp = patches.IndexOf("_showRoundXpMethod.Invoke", StringComparison.Ordinal);
            Assert(entranceWait >= 0 && readySignal > entranceWait && showRoundXp > readySignal,
                "Visible entrance, readiness handoff, and Upgrades playback must occur in that order.");
        }


        private static void VerifiesEventDrivenUiThemeOwnership()
        {
            string root = FindRepositoryRoot();
            string reportUi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractPerformanceReportUi.cs"));
            Assert(reportUi.Contains("private static Color NeutralColor => ThemeAccent", StringComparison.Ordinal),
                "Performance report neutral color must come from the report family accessors.");
            // #654: under the Default preset nothing retints the vanilla report, so the row
            // resolves a vanilla-red family; any colored preset still resolves UiTheme.
            Assert(reportUi.Contains("UseVanillaReportFamily ? VanillaReportAccent : UiTheme.Accent", StringComparison.Ordinal),
                "Report accent must swap to the vanilla family under Default and UiTheme under presets.");
            Assert(reportUi.Contains("UiTheme.CurrentPreset == HudColorPreset.Default", StringComparison.Ordinal),
                "The vanilla report family must key off the Default preset.");
            Assert(reportUi.Contains("UiTheme.ThemeChanged += OnThemeChanged", StringComparison.Ordinal),
                "A live performance report must react to theme changes.");
            Assert(reportUi.Contains("_activeReportRow", StringComparison.Ordinal),
                "Performance report theme refresh must stay scoped to its active row.");
            Assert(!reportUi.Contains("new Color(1f, 0.2f, 0.05f", StringComparison.Ordinal),
                "Legacy hardcoded orange remains in the performance report.");

            string terminalPalette = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "ShipTerminal", "TerminalPalette.cs"));
            // #613 task 2.1 (then #666): the terminal moved out of Contracted and now lives in
            // Y4NGZTerminalUpgrades.dll, which may not reference Contracted, so it reads the
            // palette from Y4NGZCore's UiThemeState instead of Contracted's UiTheme. Same
            // palette, published by UiTheme on every change; the assertion that matters is
            // unchanged - the accent is themed, never hardcoded.
            Assert(terminalPalette.Contains("UiThemeState.Accent", StringComparison.Ordinal),
                "Terminal rich-text accent must come from the shared UI theme state.");
            Assert(!terminalPalette.Contains("UiTheme.Accent", StringComparison.Ordinal),
                "The terminal must not reach for Contracted's UiTheme; that type is in an assembly Ship Systems does not reference.");
            Assert(!terminalPalette.Contains("#00FF00FF", StringComparison.Ordinal),
                "Terminal focus mode still hardcodes vanilla green.");

            string hotbarEffect = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZUI", "Theme", "HotbarThemeMeshEffect.cs"));
            string polish = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZUI", "Theme", "VanillaUiThemePolish.cs"));
            Assert(hotbarEffect.Contains("BaseMeshEffect", StringComparison.Ordinal),
                "Hotbar theming must run after the Animator in the mesh pipeline.");
            Assert(!polish.Contains("ReapplyHotbarAfterAnimatorSettles", StringComparison.Ordinal),
                "Hotbar theming must not race the Animator with delayed color writes.");

            string motion = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZUI", "Hud", "GameplayHudMotion.cs"));
            Assert(!motion.Contains("willRenderCanvases", StringComparison.Ordinal),
                "HUD compatibility layout must not sample every canvas render.");
            Assert(!motion.Contains("FindObjectsOfTypeAll", StringComparison.Ordinal),
                "HUD compatibility layout must not sweep optional Elads behaviours.");
        }

        // #1160: the report hierarchy is usually not measurable on the frame the panel appears,
        // so Contracted's apply lands on a later retry attempt while Y4NGZUI's FillEndGameStats
        // postfix has already run and finished. Playtest round 2 (2026-09-20) ended with the
        // themed ledger sitting in an un-themed vanilla grid for that reason. The retry that
        // finally applies must ask the presentation plugin to restyle again - through the Core
        // seam, so Y4NGZUI stays optional - and the restyle must say what it did.
        private static void RestylesTheReportFromTheContractRetryPass()
        {
            string root = FindRepositoryRoot();
            string reportUi = ReadReportUi();

            int placed = reportUi.IndexOf(
                "bool placedFromVanillaBottomRow = TryPlaceReportRowInVanillaBottomRow(row, hud, reportRoot, boxes);",
                StringComparison.Ordinal);
            int restyle = reportUi.IndexOf(
                "Action<HUDManager> restyle = Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle;",
                StringComparison.Ordinal);
            int success = reportUi.IndexOf("[MoonContracts.ReportDiag] TryApply success: ", StringComparison.Ordinal);
            Assert(placed >= 0 && restyle > placed && restyle > success,
                "The apply that succeeds - including the retry pass - must re-run the presentation "
                + "restyle after the row is built, not leave it to the one-shot FillEndGameStats postfix.");
            Assert(reportUi.IndexOf("if (restyle != null)", restyle, StringComparison.Ordinal) > restyle,
                "The restyle seam must be null-guarded; Y4NGZUI is optional for Contracted.");

            string seams = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCore", "Modules", "Hud", "UiPresentationSeams.cs"));
            Assert(seams.Contains("public static Action<HUDManager> PerformanceReportRestyle;", StringComparison.Ordinal),
                "The restyle request must live on the Core seam neither plugin has to reference.");
            Assert(seams.Contains("PerformanceReportRestyle = null;", StringComparison.Ordinal),
                "ResetForTests must forget the restyle seam like every other one.");

            string polish = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZUI", "Theme", "VanillaUiThemePolish.cs"));
            Assert(polish.Contains(
                    "Y4NGZCore.Modules.Hud.UiPresentationSeams.PerformanceReportRestyle = ApplyPerformanceReportNow;",
                    StringComparison.Ordinal),
                "Y4NGZUI must install the restyle handler, or Contracted's retry has nothing to call.");
            Assert(polish.Contains("\"[Y4NGZUI] Performance report restyle \"", StringComparison.Ordinal),
                "Every report restyle pass must log whether it applied and why not.");
        }
        // #553. The row is built programmatically with no prefab, so its geometry lives only
        // in source literals. They were spread across the placement, the cell solver and the
        // text builder, which is what made the row impossible to resize. Guard that they are
        // named, that they are in one place, and that the resize actually happened.
        private static void KeepsLedgerLayoutTunableInOnePlace()
        {
            string reportUi = ReadReportUi();

            int layout = reportUi.IndexOf("internal static class ReportLayout", StringComparison.Ordinal);
            Assert(layout >= 0, "The ledger's layout numbers must live in one named place.");

            foreach (string name in new[]
                     {
                         "RowHeightMin", "RowHeightMax", "RowWidthMin", "RowWidthMax",
                         "CellWidthPerRowHeight", "CellWidthScale", "CellGap",
                         "HeadingMinY", "PrimaryMinY", "QualifierMinY",
                         "HeadingFontSize", "PrimaryFontSize", "QualifierFontSize",
                     })
            {
                Assert(reportUi.Contains("internal const float " + name, StringComparison.Ordinal),
                    $"Layout constant {name} must be named rather than inlined.");
            }

            // The clamp the row is actually placed with, raised from the old 42..82.
            Assert(reportUi.Contains("ReportLayout.RowHeightMin,", StringComparison.Ordinal)
                   && reportUi.Contains("ReportLayout.RowHeightMax);", StringComparison.Ordinal),
                "The row height clamp must read from the named constants.");
            Assert(reportUi.Contains("internal const float RowHeightMin = 56f;", StringComparison.Ordinal)
                   && reportUi.Contains("internal const float RowHeightMax = 110f;", StringComparison.Ordinal),
                "The ledger row must keep its raised height clamp.");
            Assert(!reportUi.Contains("42f, 82f", StringComparison.Ordinal),
                "The old 42..82 row clamp must be gone.");

            // Cell width has to be tunable without changing the row height.
            Assert(reportUi.Contains("CellWidthForRowHeight", StringComparison.Ordinal)
                   && reportUi.Contains("CellWidthPerRowHeight * CellWidthScale", StringComparison.Ordinal),
                "Cell width must carry its own scale rather than being fixed to height * 0.92.");
            Assert(!reportUi.Contains("rowHeight * 0.92f", StringComparison.Ordinal)
                   && !reportUi.Contains("height * 0.92f", StringComparison.Ordinal),
                "The hardcoded height*0.92 cell width must be gone.");

            // The taller row must not eat into the player boxes the animator owns.
            int bandTop = reportUi.IndexOf("bandTop = lowerBounds.MaxY + ReportLayout.RowTopPadding;", StringComparison.Ordinal);
            int centerY = reportUi.IndexOf(": bandTop - height * 0.5f;", StringComparison.Ordinal);
            Assert(bandTop >= 0 && centerY > bandTop,
                "Row growth must be anchored to the top of the vanilla bottom band and extend downward.");
            Assert(!reportUi.Contains("float centerY = (lowerBounds.MinY + lowerBounds.MaxY) * 0.5f;", StringComparison.Ordinal),
                "A row centred on the measured band grows upward into the player boxes as it gets taller.");
            // #747: the one place a centred row is allowed is the measured band plate, whose
            // full-width rows lie entirely below the body plate the player boxes sit on.
            Assert(reportUi.Contains("? (bandTop + bandBottom) * 0.5f", StringComparison.Ordinal)
                   && reportUi.Contains("bandBottom = band.FullBottomY + insetY;", StringComparison.Ordinal),
                "On the band plate the row is centred between the plate's inset full-width edges.");
        }

        // #554. Colour is the only thing carrying the sign convention, so it may never be a
        // literal, and every mod-owned object under the row has to be reachable by the theme
        // pass - the pass matches on GameObject name, so an unregistered name silently keeps
        // whatever hue it was born with when the player switches theme mid-report.
        private static void ColorsLedgerValuesByTheirEffectOnTheQuota()
        {
            string reportUi = ReadReportUi();

            // #654: the family accessors resolve UiTheme under a colored preset and the
            // vanilla-red constants under Default; valence colors must ride them, never a
            // per-cell literal.
            Assert(reportUi.Contains("private static Color PenaltyValueColor => ThemeDanger;", StringComparison.Ordinal)
                   && reportUi.Contains("private static Color BenefitValueColor => ThemeAccent;", StringComparison.Ordinal)
                   && reportUi.Contains("private static Color NeutralValueColor => ThemeMuted;", StringComparison.Ordinal),
                "Valence colors must be report-family lookups, never literal hues.");
            Assert(reportUi.Contains("ReportValence.Penalty", StringComparison.Ordinal)
                   && reportUi.Contains("box.IsIncrease ? ReportValence.Penalty : ReportValence.Benefit", StringComparison.Ordinal),
                "A modifier that raises the quota must resolve as a penalty.");

            // The theme pass matches names; the names must be the ones the builders use.
            int theme = reportUi.IndexOf("private static void ApplyActiveReportTheme()", StringComparison.Ordinal);
            Assert(theme >= 0, "The report must still re-theme itself in one place.");
            string themeBody = reportUi.Substring(theme);
            foreach (string token in new[]
                     {
                         "HeadingTextName", "QualifierTextName", "ConnectorNamePrefix", "CellFrameNamePrefix",
                     })
            {
                Assert(themeBody.IndexOf(token, StringComparison.Ordinal) >= 0,
                    $"Objects named with {token} must be re-colored when the theme changes.");
            }
            Assert(themeBody.Contains("ActiveReportPrimaryValues.TryGetValue", StringComparison.Ordinal),
                "A primary value's valence hue must be re-derived on a theme change, not flattened.");
            // The old prefix never matched the frames it was meant to match.
            Assert(!reportUi.Contains("\"LGU_QuotaReportCell_\"", StringComparison.Ordinal),
                "The cell frame prefix must be the one the frames are actually named with.");

            // Unified anatomy: one dominant primary per cell, connectors between the steps.
            Assert(reportUi.Contains("PrimaryTextName", StringComparison.Ordinal)
                   && !reportUi.Contains("\"Amount\",", StringComparison.Ordinal)
                   && !reportUi.Contains("\"Middle\",", StringComparison.Ordinal),
                "Every cell must use the shared heading/primary/qualifier bands.");
            Assert(reportUi.Contains("ConnectorResult", StringComparison.Ordinal)
                   && reportUi.Contains("right.Kind == ReportPerformanceBoxKind.RevisedQuota", StringComparison.Ordinal),
                "The revised-quota cell must be introduced by the result connector.");
            Assert(reportUi.Contains("visual.Connector.gameObject.SetActive(visible)", StringComparison.Ordinal),
                "A connector must reveal with the cell it points at, not ahead of the sequence.");

            // The grade cell's restated "FINAL" line is gone.
            string roundEnd = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundEndState.cs"));
            Assert(!reportUi.Contains("Detail = \"FINAL\"", StringComparison.Ordinal),
                "The grade cell must not restate FINAL under its letter.");
            // #556 reversed #554's casualties layout: every cell now leads with its effect on
            // the quota, so the body count is the qualifier and the percent is the value.
            Assert(!roundEnd.Contains("PrimaryIsCount", StringComparison.Ordinal)
                   && !reportUi.Contains("PrimaryIsCount", StringComparison.Ordinal),
                "A cell that leads with a count instead of its quota effect breaks the row's one reading order.");
            // #747 (Lawson, 2026-09-03): the heading already names the count, so the band is
            // the bare number - "CASUALTIES" over "0", never "CASUALTIES" over "0 CASUALTIES".
            Assert(roundEnd.Contains("Qualifier = dead > 0 ? dead.ToString(CultureInfo.InvariantCulture) : null,", StringComparison.Ordinal)
                   && roundEnd.Contains("ValueOverride = dead > 0 ? null : \"0\",", StringComparison.Ordinal)
                   && !roundEnd.Contains("\" CASUALTIES\"", StringComparison.Ordinal)
                   && reportUi.Contains("return string.IsNullOrWhiteSpace(box.ValueOverride) ? FormatImpactPercent(box, amount) : box.ValueOverride;", StringComparison.Ordinal),
                "Casualties with deaths state the count in the qualifier band; with none the cell is the heading over a bare 0, no percent.");
            Assert(reportUi.Contains("float rule = PerformanceReportSurfaceSprites.VanillaRuleThicknessUnits();", StringComparison.Ordinal),
                "Fallback frame rules must be vanilla-weight, measured from the sheet.");
            Assert(roundEnd.Contains("Heading = \"CONTRACT\",", StringComparison.Ordinal)
                   && !roundEnd.Contains("Heading = \"DIRECTIVE\",", StringComparison.Ordinal)
                   && reportUi.Contains("Qualifier = \"RECOVERED\",", StringComparison.Ordinal),
                "The cells read SCRAP/RECOVERED, CONTRACT/SUCCESS|QUOTA PENALTY and CASUALTIES/<count>.");
            string surfaceSprites = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared",
                "PerformanceReportSurfaceSprites.cs"));
            Assert(surfaceSprites.Contains("originX + Mathf.Round(sheetWidth * VanillaBoxSheetLeftFraction),", StringComparison.Ordinal)
                   && surfaceSprites.Contains("bool wholeTexture = Mathf.Approximately(full.width, texture.width)", StringComparison.Ordinal),
                "The box frame is carved by the sheet's own rect, or in texture coordinates for a trimmed sheet, so both carve the same box.");
            Assert(reportUi.IndexOf("PerformanceReportSurfaceSprites.PrimeFromVanilla(", StringComparison.Ordinal)
                   < reportUi.IndexOf("HideVanillaBottomRowBlock(hud, reportRoot);", StringComparison.Ordinal),
                "Vanilla art must be sourced before the hide pass trims the outline sheet.");
            Assert(roundEnd.Contains("QualifierCarriesValence = true", StringComparison.Ordinal),
                "The band carrying the body count must carry the danger hue with it.");
            Assert(!roundEnd.Contains("MiddleText = \"0 CASUALTIES\"", StringComparison.Ordinal),
                "CASUALTIES over '0 CASUALTIES' was the redundancy this cell was rebuilt to drop.");
            // The suffix existed only to label the casualties percent; the heading does that.
            Assert(!reportUi.Contains("ValueSuffix", StringComparison.Ordinal),
                "An inline value suffix restates the heading directly above it.");
        }

        // #556. The row has to read as one family of cells and as part of the vanilla panel
        // around it. Three separate things carry that: the bottom band is a full statement
        // rather than fine print, a cell with nothing to say says nothing (never dashes), and
        // the strip redraws the vanilla CRT surfaces its own scrub mask covers up.
        private static void ReadsAsOneFamilyOfCellsInsideTheVanillaPanel()
        {
            string reportUi = ReadReportUi();

            // #747 (Lawson, 2026-09-03): the heading and the qualifier are the same size, the
            // two small statements around one dominant figure; neither is fine print.
            Assert(reportUi.Contains("internal const float QualifierFontSize = HeadingFontSize;", StringComparison.Ordinal),
                "The qualifier band must render at the heading's size.");
            Assert(!reportUi.Contains("QualifierFontSize = 6.4f", StringComparison.Ordinal)
                   && !reportUi.Contains("HeadingFontSize = 7.6f", StringComparison.Ordinal),
                "The old fine-print sizes must be gone.");
            // Bands may not overlap, must stay clear of the frame rule, and the heading and
            // qualifier bands are about the same height.
            AssertBandsStack(reportUi);

            // No dash placeholder anywhere a qualifier is resolved or restored.
            Assert(reportUi.Contains("item.MiddleText.text = ResolveQualifierText(item.Box);", StringComparison.Ordinal),
                "The qualifier band must be restored verbatim from the resolver.");
            Assert(!reportUi.Contains("\"----\"", StringComparison.Ordinal),
                "A cell with no qualifier must render nothing, not a row of dashes.");
            Assert(reportUi.Contains("bool hasQualifier = !string.IsNullOrWhiteSpace(qualifier);", StringComparison.Ordinal)
                   && reportUi.Contains("if (hasQualifier)", StringComparison.Ordinal),
                "A cell with no qualifier must not build a bottom band at all.");
            Assert(!reportUi.Contains("SoloPrimaryMinY", StringComparison.Ordinal)
                   && reportUi.Contains("TextAlignmentOptions.Baseline", StringComparison.Ordinal)
                   && reportUi.Contains("2f * ReportLayout.PrimaryMinY - ReportLayout.PrimaryMaxY", StringComparison.Ordinal)
                   && reportUi.Contains("internal const float PrimaryFontSizeRevisedQuota = 24f;", StringComparison.Ordinal),
                "All primary figures share a baseline while the revised quota keeps its larger font cap.");

            // The underline-and-ticks accent covered the band it sat on.
            Assert(!reportUi.Contains("CreateFinalQuotaAccent", StringComparison.Ordinal)
                   && !reportUi.Contains("FinalQuotaAccentUnderline", StringComparison.Ordinal),
                "The revised-quota accent bar drew over the cell's own bottom band and must not come back.");

            // The vanilla surfaces the scrub mask hides.
            Assert(reportUi.Contains("PerformanceReportSurfaceSprites.PrimeFromVanilla", StringComparison.Ordinal)
                   && reportUi.Contains("CreateScanlineOverlay(rect);", StringComparison.Ordinal),
                "The row must redraw the CRT wash its opaque scrub mask covers.");
            Assert(reportUi.Contains("PerformanceReportSurfaceSprites.GetDistressSprite(true)", StringComparison.Ordinal)
                   && reportUi.Contains("PerformanceReportSurfaceSprites.VanillaBoxFrameSprite", StringComparison.Ordinal),
                "Cell borders must wear like the vanilla box outlines, preferring vanilla's own sprite.");

            // Both new surfaces are Images under the row, so both must be reachable by name
            // from the theme pass or they keep the hue they were born with.
            int theme = reportUi.IndexOf("private static void ApplyActiveReportTheme()", StringComparison.Ordinal);
            Assert(theme >= 0, "The report must still re-theme itself in one place.");
            string themeBody = reportUi.Substring(theme);
            Assert(themeBody.Contains("ScanlineOverlayName", StringComparison.Ordinal)
                   && themeBody.Contains("CellFrameSliceName", StringComparison.Ordinal),
                "The scanline overlay and the sliced cell frame must be re-colored on a theme change.");
            // The overlay's branch must be tested before the generic "Scanline" sweep match,
            // or the row-wide wash is painted with the per-cell active accent.
            int overlayBranch = themeBody.IndexOf("name == ScanlineOverlayName", StringComparison.Ordinal);
            int sweepBranch = themeBody.IndexOf("name.IndexOf(\"Scanline\"", StringComparison.Ordinal);
            Assert(overlayBranch >= 0 && sweepBranch > overlayBranch,
                "The row wash must be matched before the per-cell sweep, which shares the word 'Scanline'.");

            // The generated tiles are built once and cached; a per-report texture allocation
            // is a leak the report cannot see.
            string sprites = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared",
                "PerformanceReportSurfaceSprites.cs"));
            Assert(sprites.Contains("if (_primed || reportRoot == null)", StringComparison.Ordinal),
                "The vanilla sprite search must run once, and must not consume a null hierarchy as a result.");
            foreach (string field in new[]
                     {
                         "_proceduralScanlineSprite", "_horizontalDistressSprite", "_verticalDistressSprite",
                     })
            {
                Assert(sprites.Contains("if (" + field + " == null)", StringComparison.Ordinal),
                    $"{field} must be created once and cached, never per report.");
            }
            Assert(sprites.Contains("new System.Random(horizontal ? DistressSeed", StringComparison.Ordinal),
                "The grain must be seeded, or the borders flicker between rounds instead of looking worn.");

            // The notes column keeps its size and gains room instead.
            Assert(reportUi.Contains("internal const float NoteFontSizeMax = 10.5f;", StringComparison.Ordinal),
                "The note cap stays at 10.5pt - the overlap fix is space, not smaller type.");
            Assert(reportUi.Contains("text.margin = new Vector4(0f, 0f, 0f, ReportLayout.NoteBottomMargin);",
                       StringComparison.Ordinal),
                "The note label must hold a bottom margin so its last line clears the vanilla box rule.");
            Assert(!reportUi.Contains("NoteRectBottomReclaim", StringComparison.Ordinal),
                "Reclaiming the bottom edge is what pushed the last note line onto the box boundary.");
            Assert(reportUi.Contains("text.overflowMode = TextOverflowModes.Ellipsis;", StringComparison.Ordinal),
                "A fourth wrapped line must ellipsize rather than overflow the box.");
        }

        /// <summary>
        /// The three cell bands are normalized fractions of one cell, so they are only correct
        /// relative to each other. Parse them out and check they stack without overlapping.
        /// </summary>
        private static void AssertBandsStack(string reportUi)
        {
            float qualifierMin = ParseLayoutConstant(reportUi, "QualifierMinY");
            float qualifierMax = ParseLayoutConstant(reportUi, "QualifierMaxY");
            float primaryMin = ParseLayoutConstant(reportUi, "PrimaryMinY");
            float primaryMax = ParseLayoutConstant(reportUi, "PrimaryMaxY");
            float headingMin = ParseLayoutConstant(reportUi, "HeadingMinY");
            float headingMax = ParseLayoutConstant(reportUi, "HeadingMaxY");
            float insetX = ParseLayoutConstant(reportUi, "BandInsetX");

            Assert(qualifierMin > 0f && qualifierMax <= primaryMin,
                $"The qualifier band overlaps the primary ({qualifierMax:0.###} > {primaryMin:0.###}).");
            Assert(primaryMax <= headingMin,
                $"The primary band overlaps the heading ({primaryMax:0.###} > {headingMin:0.###}).");
            // #747: text must not touch the frame rule (about 3.5 units on a 60-unit cell).
            Assert(qualifierMin >= 0.08f && headingMax <= 0.92f && insetX >= 0.08f,
                "Every band must sit clear of the frame rule on all four sides.");
            Assert(Math.Abs((qualifierMax - qualifierMin) - (headingMax - headingMin)) <= 0.06f,
                "The heading and qualifier bands render at one size, so they must be about the same height.");
        }

        private static float ParseLayoutConstant(string source, string name)
        {
            string token = "internal const float " + name + " = ";
            int start = source.IndexOf(token, StringComparison.Ordinal);
            Assert(start >= 0, $"Layout constant {name} must be named rather than inlined.");
            start += token.Length;
            int end = source.IndexOf(';', start);
            Assert(end > start, $"Layout constant {name} must have a parseable literal value.");
            string literal = source.Substring(start, end - start).Trim().TrimEnd('f');
            Assert(float.TryParse(literal, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value),
                $"Layout constant {name} must be a plain literal, parsed '{literal}'.");
            return value;
        }


        // #555. The notes were fine print. Bigger type is the point, and the bullet has to be
        // a glyph we can be sure the vanilla bitmap report font actually has.
        private static void RendersNotesAtTheLargerSizeWithASafeBullet()
        {
            string reportUi = ReadReportUi();
            Assert(reportUi.Contains("ReclaimNoteRectPadding", StringComparison.Ordinal)
                   && reportUi.Contains("NoteRectMaxReclaim", StringComparison.Ordinal),
                "Widening the note rect must be bounded, because the apply pass retries.");

            string roundStats = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));
            Assert(roundStats.Contains("internal const string NoteBullet = \">\";", StringComparison.Ordinal),
                "The note bullet must be ASCII: an unverified glyph renders as a blank box on every line.");
            foreach (char exotic in new[] { '▸', '•', '›', '⇒' })
            {
                Assert(roundStats.IndexOf(exotic) < 0,
                    $"Note authoring must not emit U+{(int)exotic:X4}; the report font atlas is unverified.");
            }

            // Number-first phrasing: an economy stem leads with its figure, not with a verb.
            foreach (string stem in new[] { "$206 scrap delivered.", "2 hostiles killed.", "540 steps covered." })
            {
                Assert(roundStats.Contains(stem, StringComparison.Ordinal),
                    $"The catalog must carry the number-first stem '{stem}'.");
            }
            foreach (string old in new[] { "Delivered $", "Killed {FormatCount", "Covered {FormatCount(stats.StepsTaken, \"step\")}." })
            {
                Assert(!roundStats.Contains(old, StringComparison.Ordinal),
                    $"Verb-first phrasing '{old}' survived the rewrite.");
            }

            // Economy outranks combat, which outranks the presence lines.
            Assert(roundStats.Contains("NoteCategory.ScrapContribution,\r\n                    100,", StringComparison.Ordinal)
                   || roundStats.Contains("NoteCategory.ScrapContribution,\n                    100,", StringComparison.Ordinal),
                "Scrap must be the top-priority note so the slot reads economy first.");
            Assert(roundStats.Contains("NoteCategory.Combat,\r\n                84,", StringComparison.Ordinal)
                   || roundStats.Contains("NoteCategory.Combat,\n                84,", StringComparison.Ordinal),
                "Combat must sit between the paid objectives and the presence lines.");

            // The external contribution seam still works and still gets the new bullet size.
            PerformanceReportNoteContributions.Clear();
            PerformanceReportNoteContributions.Contribute(1, 60, "> Monitored ship cameras for 4m 12s.");
            Assert(PerformanceReportNoteContributions.ForPlayer(1).Count == 1
                   && PerformanceReportNoteContributions.ForPlayer(1)[0].Text.Contains("Monitored ship cameras"),
                "A sibling plugin's contributed line must survive the note rework verbatim.");
            PerformanceReportNoteContributions.Clear();
        }
        // #874 S6: the note range follows the note rect's own height; the screen height and
        // the slot count are not inputs. At or above the vanilla slot it is exactly [4.2, 10.5].
        private static void SizesNotesFromTheirOwnSlotHeight()
        {
            Vector2 reference = ReportLayout.NoteFontRangeForSlotHeight(ReportLayout.NoteFontReferenceSlotHeight);
            Assert(reference.x == 4.2f && reference.y == 10.5f,
                $"Vanilla slot height: expected [4.2, 10.5], got [{reference.x}, {reference.y}].");

            Vector2 taller = ReportLayout.NoteFontRangeForSlotHeight(ReportLayout.NoteFontReferenceSlotHeight + 5f);
            Assert(taller.x == 4.2f && taller.y == 10.5f,
                $"A taller (reclaimed) slot must not grow the notes, got [{taller.x}, {taller.y}].");

            Vector2 half = ReportLayout.NoteFontRangeForSlotHeight(ReportLayout.NoteFontReferenceSlotHeight * 0.5f);
            Assert(Math.Abs(half.x - 4.2f) < 0.0001f && Math.Abs(half.y - 5.25f) < 0.0001f,
                $"Half slot height: expected [4.2, 5.25], got [{half.x}, {half.y}].");
        }



        private static string ReadReportUi()
        {
            string shared = Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared");
            return File.ReadAllText(Path.Combine(shared, "ContractPerformanceReportUi.cs"))
                + Environment.NewLine
                + File.ReadAllText(Path.Combine(shared, "ContractPerformanceReportLayout.cs"));
        }

        // #1203: the debug preview is only worth having if its sample actually reaches every
        // layout case once it goes through the real ledger and note composition.
        private static void PreviewSampleCoversEveryLayoutCase()
        {
            PerformanceReportPreviewSample six = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.SixCells, slotCount: 4, localSlot: 2, localName: "Lawson");
            PerformanceReportPreviewSample five = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.FiveCells, slotCount: 4, localSlot: 2, localName: "Lawson");

            Assert(six.HazardPayApplied && six.HazardPayPercent > 0 && six.HazardPayWeather.Length > 0,
                "The six-cell preview must carry a HAZARD PAY cell.");
            Assert(!five.HazardPayApplied,
                "The five-cell preview must have no HAZARD PAY cell.");
            Assert(six.RevisedQuota < six.QuotaBeforeModifiers && five.RevisedQuota > five.QuotaBeforeModifiers,
                "The two variants must show both revised-quota directions.");
            Assert(six.ContractName.Length > 0 && six.Grade.Length > 0 && five.Grade.Length > 0,
                "The preview needs a contract title and a grade.");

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
                // the composed XP notes nor be handed back on close.
                Assert(!string.IsNullOrWhiteSpace(six.BuildPlayerNotes(4)[row.Slot]),
                    "Every sample row needs a Company note.");
                if (row.HasLedger)
                    ledgerRow = row;
                if ((row.VanillaNotes ?? string.Empty).Contains("Cause of Death", StringComparison.Ordinal))
                    coronerRow = row;
                if (row.State != PerformanceReportPreviewPlayerState.Alive)
                    dead++;
            }

            Assert(dead == six.PlayersDead, "The CASUALTIES cell must count the dead and missing rows.");
            Assert(ledgerRow != null && ledgerRow.Slot == 2 && six.XpSlot == 2 && ledgerRow.Name == "Lawson",
                "The XP ledger belongs on the local player's slot, under the local name, as in a real round.");

            PerformanceReportXpLedger.Clear();
            Assert(PerformanceReportXpLedger.RecordSources(ledgerRow.Slot, ledgerRow.SourceKeys, ledgerRow.SourceLabels,
                    ledgerRow.SourceAmounts, ledgerRow.SourceTotal),
                "The sample ledger must be a snapshot the real ledger accepts.");
            // #1200: the sample is what the Your XP panel is iterated on, so it has to fill it:
            // many entries, labels long enough to wrap, a hidden crew award and a remainder.
            Assert(PerformanceReportXpLedger.TryGetPanelSources(ledgerRow.Slot, ledgerRow.XpNoteCandidates,
                    out List<PerformanceReportNoteEntry> panelSources, out int panelTotal, out int panelHidden),
                "The sample's ledger slot must give the Your XP panel its sources.");
            bool longLabel = false;
            foreach (PerformanceReportNoteEntry entry in panelSources)
                longLabel |= entry.Label.Length >= 48;
            Assert(panelSources.Count >= 8, $"The Your XP sample needs eight or more paid sources; it has {panelSources.Count}.");
            Assert(longLabel, "The Your XP sample needs a label long enough to wrap.");
            Assert(panelHidden > 0, "The sample needs a hidden crew award, so the Shift total exceeds what is listed.");
            PerformanceReportXpPanelPlan everything = PerformanceReportXpPanelPlanner.Plan(
                panelSources, panelTotal, panelHidden, entry => 1f, float.MaxValue);
            Assert(everything.Listed.Count == panelSources.Count && everything.OtherWork > 0,
                "With room for every entry the sample must still leave an unlisted remainder, so Other work renders.");
            IReadOnlyList<PerformanceReportNoteEntry> notes =
                PerformanceReportXpLedger.ComposeRow(ledgerRow.Slot, ledgerRow.XpNoteCandidates, null, 1);
            Assert(notes.Count == 1 && notes[0].Amount > 0,
                "Beside the Your XP panel the local Notes row keeps its single top line.");
            PerformanceReportXpLedger.Clear();

            Assert(coronerRow != null && coronerRow.State == PerformanceReportPreviewPlayerState.Dead && !coronerRow.HasLedger,
                "One dead crew member without a ledger must carry Coroner's cause of death.");
            string composed = PerformanceReportNoteSlots.FormatHudText(
                six.BuildPlayerNotes(4)[coronerRow.Slot], coronerRow.VanillaNotes);
            int companyLine = composed.IndexOf("Died to Bracken inside.", StringComparison.Ordinal);
            int heading = composed.IndexOf("Cause of Death:", StringComparison.Ordinal);
            int cause = composed.IndexOf("Mauled by a Bracken.", StringComparison.Ordinal);
            Assert(composed.StartsWith("Notes: \n", StringComparison.Ordinal) && companyLine > 0
                   && heading > companyLine && cause > heading
                   && composed.IndexOf("Notes:", 1, StringComparison.Ordinal) < 0,
                "The Coroner row must read our note, then Coroner's heading and cause, under one Notes header.");

            PerformanceReportPreviewSample offRoster = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.SixCells, slotCount: 4, localSlot: 7, localName: null);
            Assert(offRoster.XpSlot == 0 && offRoster.Rows[0].HasLedger && !string.IsNullOrWhiteSpace(offRoster.Rows[0].Name),
                "A local slot past the sample rows must fall back to slot 0 rather than lose the ledger.");
            PerformanceReportPreviewSample twoSlots = PerformanceReportPreviewSample.Build(
                PerformanceReportPreviewVariant.FiveCells, slotCount: 2, localSlot: 1, localName: "Host");
            Assert(twoSlots.Rows.Count == 2 && twoSlots.XpSlot == 1 && twoSlots.Rows[1].HasLedger,
                "A smaller report must get only as many rows as it has slots.");
        }

        // #1203: the preview writes sample snapshots into the shared ledger; closing it must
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
            IReadOnlyList<PerformanceReportNoteEntry> real = PerformanceReportXpLedger.ComposeRow(1, null, null, 2);
            Assert(real.Count == 1 && real[0].Label == "$90 scrap delivered" && real[0].Amount == 20,
                "The real round's snapshot must come back exactly.");
            Assert(PerformanceReportXpLedger.ComposeRow(0, null, null, 2).Count == 0,
                "No sample snapshot may survive the restore.");
            PerformanceReportXpLedger.Clear();
        }

        // #1200 (Lawson, 2026-09-22): the Your XP panel lists every visible source, highest
        // amount first; the lowest collapse into one Other work entry when it runs out of
        // height; and listed + Other work + hidden crew XP is the Shift total the XP bar adds.
        // The local Notes row keeps one line beside it, a slot without it two, and a cause of
        // death stays on the row either way.
        private static void ListsEveryXpSourceInTheYourXpPanel()
        {
            PerformanceReportXpLedger.Clear();
            PerformanceReportXpAmounts.Clear();
            const int slot = 1;
            Assert(PerformanceReportXpLedger.RecordSources(slot,
                    new[] { "scrap.delivered", "combat.kills", "crew.contract.ContractCompleted", "movement.steps", "presence.interior" },
                    new[] { "$406 scrap delivered", "2 hostiles killed", "Contract bonus", "1,200 steps covered", "3m inside the facility" },
                    new[] { 40, 25, 50, 10, 10 }, 160),
                "The panel's snapshot must be accepted.");
            var act = new PerformanceReportNoteEntry("Planted 2 survey beacons", 25, 110);
            var death = new PerformanceReportNoteEntry("Died inside; cause unknown", 0, 900);
            var unpaid = new PerformanceReportNoteEntry("Recovered the hard drive", 0, 40);
            Assert(PerformanceReportXpLedger.TryGetPanelSources(slot, new[] { death, act, unpaid },
                    out List<PerformanceReportNoteEntry> sources, out int total, out int hidden),
                "A slot with a snapshot must give the panel its sources.");
            Assert(total == 160 && hidden == 50, "The Shift total is the snapshot total; the crew award is its hidden part.");

            PerformanceReportXpPanelPlan roomy = PerformanceReportXpPanelPlanner.Plan(sources, total, hidden, entry => 10f, 1000f);
            Assert(roomy.Listed.Count == 5, "With room, every paid source is listed and nothing else.");
            Assert(roomy.Listed[0].Label == "$406 scrap delivered" && roomy.Listed[1].Label == "Planted 2 survey beacons"
                   && roomy.Listed[2].Label == "2 hostiles killed" && roomy.Listed[4].Amount == 10,
                "Entries read highest amount first; a tie keeps the paid act ahead of the general source.");
            foreach (PerformanceReportNoteEntry entry in roomy.Entries)
            {
                Assert(entry.Label != "Contract bonus", "A crew-wide award is never listed.");
                Assert(entry.Amount > 0, "Death and unpaid act lines are not XP sources.");
            }
            Assert(roomy.OtherWork == 0 && Sum(roomy.Listed) + roomy.OtherWork + roomy.Hidden == roomy.Total,
                "Listed lines plus hidden crew XP make the Shift total.");

            // Room for three entries: the two sources plus Other work.
            PerformanceReportXpPanelPlan tight = PerformanceReportXpPanelPlanner.Plan(sources, total, hidden, entry => 10f, 30f);
            Assert(tight.Listed.Count == 2 && tight.OtherWork == 45,
                $"The lowest-value entries collapse into Other work (listed {tight.Listed.Count}, other {tight.OtherWork}).");
            Assert(Sum(tight.Listed) + tight.OtherWork + tight.Hidden == tight.Total,
                "Listed lines, Other work and hidden crew XP make the Shift total.");
            PerformanceReportNoteEntry last = default;
            int drawn = 0;
            foreach (PerformanceReportNoteEntry entry in tight.Entries)
            {
                last = entry;
                drawn++;
            }
            Assert(drawn == 3 && last.Label == PerformanceReportXpPanelPlanner.OtherWorkLabel && last.Amount == 45,
                "Other work is one entry, drawn last.");
            // A two-line entry costs more height, so it collapses sooner.
            PerformanceReportXpPanelPlan tall = PerformanceReportXpPanelPlanner.Plan(
                sources, total, hidden, entry => entry.Label.Length > 20 ? 20f : 10f, 30f);
            Assert(tall.Listed.Count == 1 && tall.OtherWork == 70, "Wrapped entries take their real height.");
            PerformanceReportXpPanelPlan none = PerformanceReportXpPanelPlanner.Plan(sources, total, hidden, entry => 10f, 0f);
            Assert(none.Listed.Count == 0 && none.OtherWork == 110, "With no room everything earned is Other work.");

            // XP no source names shows as Other work even with room to spare.
            Assert(PerformanceReportXpLedger.RecordSources(slot, new[] { "scrap.delivered", "crew.contract.ContractCompleted" },
                    new[] { "$406 scrap delivered", "Contract bonus" }, new[] { 40, 50 }, 105),
                "A snapshot with an unnamed remainder must be accepted.");
            Assert(PerformanceReportXpLedger.TryGetPanelSources(slot, null, out sources, out total, out hidden),
                "The remainder snapshot must give the panel its sources.");
            roomy = PerformanceReportXpPanelPlanner.Plan(sources, total, hidden, entry => 10f, 1000f);
            Assert(roomy.Listed.Count == 1 && roomy.OtherWork == 15 && roomy.Total == 105,
                "The unnamed 15 XP is Other work; the hidden 50 is not.");
            Assert(!PerformanceReportXpLedger.TryGetPanelSources(slot + 1, null, out _, out _, out _),
                "A slot without a snapshot has no panel.");

            // Two lines at the Notes width, "..." only when a third would be needed.
            Func<string, float> chars = text => text.Length;
            PerformanceReportXpPanelLabel one = PerformanceReportXpPanelPlanner.Wrap("3 hostiles killed", 24f, chars);
            Assert(one.LineCount == 1 && !one.Truncated && one.Text == "3 hostiles killed", "A label that fits stays on one line.");
            PerformanceReportXpPanelLabel two = PerformanceReportXpPanelPlanner.Wrap("$1,284 scrap delivered to the Company ship", 24f, chars);
            Assert(two.LineCount == 2 && !two.Truncated && !two.Text.Contains("...")
                   && two.First == "$1,284 scrap delivered" && two.Second == "to the Company ship",
                "A two-line label breaks between words and keeps every word.");
            PerformanceReportXpPanelLabel three = PerformanceReportXpPanelPlanner.Wrap(
                "Recovered a crewmate's body from the lower maintenance tunnels behind the reactor", 24f, chars);
            Assert(three.LineCount == 2 && three.Truncated && three.Second.EndsWith("...", StringComparison.Ordinal)
                   && three.First.Length <= 24 && three.Second.Length <= 24,
                "A label that needs a third line ends its second in '...' inside the width.");
            PerformanceReportXpPanelLabel word = PerformanceReportXpPanelPlanner.Wrap("Supercalifragilisticexpialidocious", 10f, chars);
            Assert(word.First.Length <= 10 && word.Second.Length <= 10 && word.Truncated,
                "A word wider than the line is broken inside the width rather than overrunning it.");

            // The Notes row beside and without the panel.
            PerformanceReportXpLedger.RecordSources(slot,
                new[] { "scrap.delivered", "combat.kills" }, new[] { "$406 scrap delivered", "2 hostiles killed" }, new[] { 40, 25 }, 90);
            IReadOnlyList<PerformanceReportNoteEntry> row = PerformanceReportXpLedger.ComposeRow(
                slot, new[] { death, act, unpaid }, PerformanceReportPreviewSample.CoronerNotes, 1);
            Assert(row.Count == 2 && row[0].IsSurvivalFact && row[0].Label == "Mauled by a Bracken" && row[1].Label == act.Label,
                "Beside the panel the local row keeps its cause of death and its single top line.");
            row = PerformanceReportXpLedger.ComposeRow(slot, new[] { death, act }, null, 1);
            Assert(row.Count == 2 && row[0].Label == death.Label && row[1].Label == act.Label,
                "Without Coroner, Company's own death line is the fact that stays.");
            row = PerformanceReportXpLedger.ComposeRow(slot, new[] { act, unpaid }, null, 2);
            Assert(row.Count == 2 && row[0].Label == act.Label && row[1].Label == "$406 scrap delivered",
                "A slot without the panel keeps its top two lines.");
            foreach (PerformanceReportNoteEntry entry in row)
                Assert(entry.Label != PerformanceReportXpPanelPlanner.OtherWorkLabel, "A Notes row carries no remainder line.");

            // The cause is never shortened, so the XP lines give way to its height. A 40-unit
            // row at 10 units a line: "Notes:" plus a one-line cause is 20.
            Assert(PerformanceReportXpLedger.PersonalLinesUnderSurvivalFact(40f, 20f, 10f, 1) == 1
                   && PerformanceReportXpLedger.PersonalLinesUnderSurvivalFact(40f, 20f, 10f, 2) == 2,
                "A short cause of death leaves the row its normal line count.");
            Assert(PerformanceReportXpLedger.PersonalLinesUnderSurvivalFact(40f, 30f, 10f, 2) == 1,
                "A cause that wraps to two lines leaves room for one XP line.");
            Assert(PerformanceReportXpLedger.PersonalLinesUnderSurvivalFact(40f, 40f, 10f, 2) == 0
                   && PerformanceReportXpLedger.PersonalLinesUnderSurvivalFact(40f, 55f, 10f, 2) == 0,
                "A cause that fills or overruns the row leaves no XP line.");
            PerformanceReportXpLedger.Clear();
        }

        private static int Sum(IEnumerable<PerformanceReportNoteEntry> entries)
        {
            int sum = 0;
            foreach (PerformanceReportNoteEntry entry in entries)
                sum += entry.Amount;
            return sum;
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                // In a git worktree .git is a file, not a directory. Requiring a
                // directory walks straight past the worktree into the main
                // checkout and asserts against whatever that tree happens to
                // have checked out.
                string gitPath = Path.Combine(current.FullName, ".git");
                if ((Directory.Exists(gitPath) || File.Exists(gitPath))
                    && Directory.Exists(Path.Combine(current.FullName, "src", "Y4NGZCompany", "Contracts", "_Shared")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("Repository root not found.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
