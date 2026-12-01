using System;
using Y4NGZUI.Themes.Hairline;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H3): the round-end layout rules for a runtime-drawn round-end frame, off-engine.
    /// Every rule in <see cref="HairlineRoundEndLayout"/> is fed
    /// vanilla's measured rects (1080p px, L,T – R,B, from the H3 contract and <c>vanilla-hud-anchors.md</c>)
    /// and must land within 2 px of the sheet 32/33 numbers: the report's row boxes on vanilla's baked
    /// art, a panel that grows round a consumer's wider row but not round a slot parked off screen or a
    /// stretched backing, row boxes only for plate slots and named players, a consumer's footer cells
    /// and their frame art, the XP panel, the fines divider, the fired and stats panels, restyled texts
    /// kept to the room their stock font took, the color-tag override of texts that ignore another mod's tags, and
    /// (#1523 G3i) the XP rank's tier colors.
    /// </summary>
    internal static class HairlineRoundEndLayoutRows
    {
        private const float ScreenHeight = 1080f;
        private const float TolerancePx = 2f;

        // Canvas units per 1080p px on the stock 900×450 canvas (2.1333 px per unit).
        private const float CanvasUnit = 1f / 2.1333333f;

        internal static void Run(Action<bool, string> assert)
        {
            RowOneBoxesMatchTheVanillaArt(assert);
            RowBoxPadsScaleWithTheCanvas(assert);
            RowsStackAndRulesSitInTheGaps(assert);
            FooterCellsPadTheirValuesInsideThePlate(assert);
            StockContentLeavesThePlateAsItIs(assert);
            WiderRowGrowsThePanel(assert);
            XpPanelCoversTheBox(assert);
            FinesDividerRunsThePanelInset(assert);
            FiredPanelHangsOffTheHeadline(assert);
            FiredStatsPanelWrapsHeaderAndText(assert);
            DegenerateInputsStayFinite(assert);
            OffCanvasSlotsLeaveThePanelAlone(assert);
            RowBoxesOnlyForPlateSlotsAndNamedPlayers(assert);
            RulesOnlyBetweenStackedRows(assert);
            FooterBandStartsBelowTheLowestRowBox(assert);
            FooterCellsDropTheirFrameArtAndKeepIcons(assert);
            PlateIgnoresAStretchedBacking(assert);
            TextFitRulesKeepToTheStockFootprint(assert);
            TextFitFindsTheLargestFittingSize(assert);
            FlaggedTextsIgnoreColorTagsUntilDetach(assert);
            RankTierColorsFollowVanillasRanks(assert);
        }

        // Contract row-1 inputs: PlayerName1 569,318–806,369 and Symbol1 840,305–984,388; vanilla's
        // baked art draws the name box 558–814 and the state box 830–995, both y 296–399.
        private static void RowOneBoxesMatchTheVanillaArt(Action<bool, string> assert)
        {
            HairlineRoundEndRect name = Screen(569f, 318f, 806f, 369f);
            HairlineRoundEndRect symbol = Screen(840f, 305f, 984f, 388f);
            HairlineRoundEndRect state = HairlineRoundEndLayout.StateBox(symbol, 1f);
            HairlineRoundEndRect nameBox = HairlineRoundEndLayout.NameBox(name, symbol, 1f);

            assert(Matches(state, 830f, 296f, 995f, 399f),
                $"H3-L1: row 1's state box must sit on vanilla's art at 830,296–995,399, got {Describe(state)}.");
            assert(Matches(nameBox, 558f, 296f, 814f, 399f),
                $"H3-L1: row 1's name box must sit on vanilla's art at 558,296–814,399, got {Describe(nameBox)}.");
            assert(Nearly(state.XMin - nameBox.XMax, 16f),
                "H3-L1: the name box must stop 16 px short of the state box.");
        }

        // The same row in canvas units: every pad scales with the view, none is a raw pixel count.
        private static void RowBoxPadsScaleWithTheCanvas(Action<bool, string> assert)
        {
            HairlineRoundEndRect name = Scale(Screen(569f, 318f, 806f, 369f), CanvasUnit);
            HairlineRoundEndRect symbol = Scale(Screen(840f, 305f, 984f, 388f), CanvasUnit);
            HairlineRoundEndRect state = Scale(HairlineRoundEndLayout.StateBox(symbol, CanvasUnit), 1f / CanvasUnit);
            HairlineRoundEndRect nameBox = Scale(HairlineRoundEndLayout.NameBox(name, symbol, CanvasUnit), 1f / CanvasUnit);

            assert(Matches(state, 830f, 296f, 995f, 399f) && Matches(nameBox, 558f, 296f, 814f, 399f),
                $"H3-L2: measured in canvas units the row boxes must land on the same pixels, got {Describe(nameBox)} and {Describe(state)}.");
        }

        // anchors doc: the four Symbol rects (rows 1–4) and Notes1 1024,301–1378,408.
        private static void RowsStackAndRulesSitInTheGaps(Action<bool, string> assert)
        {
            HairlineRoundEndRect[] symbols =
            {
                Screen(842f, 308f, 984f, 390f), Screen(842f, 422f, 984f, 504f),
                Screen(842f, 531f, 984f, 613f), Screen(842f, 643f, 984f, 724f),
            };
            HairlineRoundEndRect notes = Screen(1024f, 301f, 1378f, 408f);

            bool stacked = true;
            bool inGaps = true;
            for (int i = 1; i < symbols.Length; i++)
            {
                HairlineRoundEndRect upper = HairlineRoundEndLayout.StateBox(symbols[i - 1], 1f);
                HairlineRoundEndRect lower = HairlineRoundEndLayout.StateBox(symbols[i], 1f);
                HairlineRoundEndRect rule = HairlineRoundEndLayout.NotesRule(notes, upper, lower, 1f);
                stacked &= upper.YMin > lower.YMax;
                inGaps &= rule.YMax < upper.YMin && rule.YMin > lower.YMax && rule.IsEmpty;
            }
            assert(stacked, "H3-L3: consecutive row boxes must not overlap.");
            assert(inGaps, "H3-L3: each notes rule must be a zero-height span inside the gap between its rows.");

            HairlineRoundEndRect first = HairlineRoundEndLayout.NotesRule(
                notes, HairlineRoundEndLayout.StateBox(symbols[0], 1f), HairlineRoundEndLayout.StateBox(symbols[1], 1f), 1f);
            assert(Nearly(first.XMin, 1019f, TolerancePx) && Nearly(first.XMax, 1336f, TolerancePx)
                    && Nearly(ScreenHeight - first.YMin, 407f, TolerancePx),
                $"H3-L3: the rule under row 1 must run 1019–1336 at y 407 (halfway between the boxes), got {Describe(first)}.");
        }

        // anchors doc: QuotaNumerator 777,790–933,840, QuotaDenominator 777,845–933,895,
        // GradeLetter 1197,780–1353,901; plate 362,122–1554,1000; row 4's box ends at 735.
        private static void FooterCellsPadTheirValuesInsideThePlate(Action<bool, string> assert)
        {
            HairlineRoundEndRect collected = HairlineRoundEndLayout.FooterCell(
                Screen(777f, 790f, 933f, 840f), Screen(777f, 845f, 933f, 895f), 1f);
            HairlineRoundEndRect grade = HairlineRoundEndLayout.FooterCell(Screen(1197f, 780f, 1353f, 901f), 1f);
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);

            assert(Matches(collected, 767f, 780f, 943f, 905f),
                $"H3-L4: the collected cell must wrap collected over total with 10 px, got {Describe(collected)}.");
            assert(Matches(grade, 1187f, 770f, 1363f, 911f),
                $"H3-L4: the grade cell must wrap the grade with 10 px, got {Describe(grade)}.");
            assert(Inside(collected, plate) && Inside(grade, plate) && ScreenHeight - collected.YMax > 735f,
                "H3-L4: both footer cells must sit inside the plate and below the last row box.");
        }

        // Every stock graphic under EndgameStats/Text lies within the plate, so the panel is the plate.
        private static void StockContentLeavesThePlateAsItIs(Action<bool, string> assert)
        {
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect content = Screen(540f, 170f, 1388f, 268f)
                .Union(Screen(575f, 321f, 809f, 371f))
                .Union(Screen(842f, 308f, 984f, 390f))
                .Union(Screen(1024f, 642f, 1378f, 749f))
                .Union(Screen(777f, 845f, 933f, 895f))
                .Union(Screen(1197f, 780f, 1353f, 901f));
            HairlineRoundEndRect panel = HairlineRoundEndLayout.ReportPanel(plate, content, 1f);
            HairlineRoundEndRect empty = HairlineRoundEndLayout.ReportPanel(plate, HairlineRoundEndRect.Empty, 1f);

            assert(Matches(panel, 362f, 122f, 1554f, 1000f),
                $"H3-L5: stock report content must leave the panel on the plate, got {Describe(panel)}.");
            assert(Matches(empty, 362f, 122f, 1554f, 1000f),
                "H3-L5: with no live content the panel must be the plate.");
        }

        // A consumer's summary row wider and lower than the plate: the panel takes it in with 14 px.
        private static void WiderRowGrowsThePanel(Action<bool, string> assert)
        {
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect content = Screen(540f, 170f, 1388f, 268f).Union(Screen(300f, 940f, 1620f, 1012f));
            HairlineRoundEndRect panel = HairlineRoundEndLayout.ReportPanel(plate, content, 1f);

            assert(Matches(panel, 286f, 122f, 1634f, 1026f),
                $"H3-L6: a 300–1620 row down to 1012 must grow the panel to 286,122–1634,1026, got {Describe(panel)}.");

            HairlineRoundEndRect scaled = Scale(
                HairlineRoundEndLayout.ReportPanel(Scale(plate, CanvasUnit), Scale(content, CanvasUnit), CanvasUnit),
                1f / CanvasUnit);
            assert(Matches(scaled, 286f, 122f, 1634f, 1026f),
                "H3-L6: the 14 px of room must scale with the canvas.");
        }

        // Contract: header bar 1094,381–1718,486, body 1094,511–1718,767.
        private static void XpPanelCoversTheBox(Action<bool, string> assert)
        {
            HairlineRoundEndRect header = Screen(1094f, 381f, 1718f, 486f);
            HairlineRoundEndRect panel = HairlineRoundEndLayout.XpPanel(header, Screen(1094f, 511f, 1718f, 767f));

            assert(Matches(panel, 1094f, 381f, 1718f, 767f),
                $"H3-L8: the XP panel must be header bar and body together, 1094,381–1718,767, got {Describe(panel)}.");
        }

        // Contract: panel 650,260–1275,812; anchors doc: DividingLine 704,605–1209,714 (centre 659.5).
        private static void FinesDividerRunsThePanelInset(Action<bool, string> assert)
        {
            HairlineRoundEndRect panel = Screen(650f, 260f, 1275f, 812f);
            HairlineRoundEndRect divider = HairlineRoundEndLayout.FinesDivider(panel, ScreenHeight - 659.5f, 1f);

            assert(Nearly(divider.XMin, 710f, TolerancePx) && Nearly(divider.XMax, 1215f, TolerancePx)
                    && Nearly(ScreenHeight - divider.YMin, 659.5f, TolerancePx) && divider.IsEmpty,
                $"H3-L10: the divider must run the panel inset 60 px at vanilla's divider centre, got {Describe(divider)}.");
        }

        // anchors doc: HeaderText 339,363–1876,639 (right-aligned, 170.67 px), HeaderText (1)
        // 816,564–1834,840 (49.07 px); contract: the panel lands near 556,401–1896,762.
        private static void FiredPanelHangsOffTheHeadline(Action<bool, string> assert)
        {
            HairlineRoundEndRect headline = Screen(339f, 363f, 1876f, 639f);
            HairlineRoundEndRect reason = Screen(816f, 564f, 1834f, 840f);
            HairlineRoundEndRect panel = HairlineRoundEndLayout.FiredPanel(headline, reason, 1f);

            assert(Matches(panel, 556f, 401f, 1896f, 762f),
                $"H3-L11: the fired panel must hang off the headline at 556,401–1896,762, got {Describe(panel)}.");
        }

        // anchors doc: Stats/Header 97,308–1111,584 (left/top, 85.33 px), StatsText 99,528–1113,804.
        private static void FiredStatsPanelWrapsHeaderAndText(Action<bool, string> assert)
        {
            HairlineRoundEndRect header = Screen(97f, 308f, 1111f, 584f);
            HairlineRoundEndRect panel = HairlineRoundEndLayout.StatsPanel(header, Screen(99f, 528f, 1113f, 804f), 1f);

            assert(Matches(panel, 73f, 284f, 1137f, 828f),
                $"H3-L14: the stats panel must wrap header and stats with 24 px, got {Describe(panel)}.");
        }

        private static void DegenerateInputsStayFinite(Action<bool, string> assert)
        {
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect union = HairlineRoundEndRect.Empty.Union(plate).Union(HairlineRoundEndRect.Empty);
            assert(Matches(union, 362f, 122f, 1554f, 1000f) && HairlineRoundEndRect.Empty.IsEmpty,
                "H3-L15: an empty side must not change a union.");

            HairlineRoundEndRect point = HairlineRoundEndRect.Empty.Encapsulate(float.NaN, 5f).Encapsulate(3f, 4f);
            assert(Nearly(point.XMin, 3f) && Nearly(point.XMax, 3f) && Nearly(point.YMin, 4f) && Nearly(point.YMax, 4f),
                "H3-L15: a NaN corner must be ignored when measuring.");
        }

        // Main's pilot (MoreCompany): spare slots parked far off screen, and empty extra columns at
        // 16–452 px left of the plate. Content is only what is centred on the 1920×1080 canvas.
        private static void OffCanvasSlotsLeaveThePanelAlone(Action<bool, string> assert)
        {
            HairlineRoundEndRect canvas = Screen(0f, 0f, 1920f, 1080f);
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect title = Screen(540f, 170f, 1388f, 268f);
            HairlineRoundEndRect parked = Screen(14000f, -9000f, 14234f, -8950f);
            HairlineRoundEndRect column = Screen(27f, 318f, 264f, 369f);
            HairlineRoundEndRect straddling = Screen(-40f, 790f, 300f, 840f);

            HairlineRoundEndRect parkedOnly = HairlineRoundEndRect.Empty;
            foreach (HairlineRoundEndRect rect in new[] { title, parked })
                parkedOnly = HairlineRoundEndLayout.IsOnCanvas(rect, canvas) ? parkedOnly.Union(rect) : parkedOnly;
            HairlineRoundEndRect panel = HairlineRoundEndLayout.ReportPanel(plate, parkedOnly, 1f);
            assert(Matches(panel, 362f, 122f, 1554f, 1000f),
                $"H3-L16: a slot parked off the canvas must not stretch the panel, got {Describe(panel)}.");

            assert(HairlineRoundEndLayout.IsOnCanvas(column, canvas) && HairlineRoundEndLayout.IsOnCanvas(straddling, canvas),
                "H3-L16: a graphic centred on the canvas counts, also one reaching past its edge.");
            assert(HairlineRoundEndLayout.IsOnCanvas(parked, HairlineRoundEndRect.Empty),
                "H3-L16: with no canvas found every graphic counts.");
        }

        // Vanilla's row 1 (name 569,318–806,369) is boxed even empty; a spare column slot at 27–264 or
        // 1474–1711 is boxed only when it shows a name.
        private static void RowBoxesOnlyForPlateSlotsAndNamedPlayers(Action<bool, string> assert)
        {
            HairlineRoundEndRect plate = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect vanilla = Screen(569f, 318f, 806f, 369f);
            HairlineRoundEndRect left = Screen(27f, 318f, 264f, 369f);
            HairlineRoundEndRect right = Screen(1474f, 318f, 1711f, 369f);

            assert(HairlineRoundEndLayout.DrawsRowBox(vanilla, plate, false),
                "H3-L17: a slot inside the plate must be boxed even without a name (vanilla's art boxes all four rows).");
            assert(!HairlineRoundEndLayout.DrawsRowBox(left, plate, false) && !HairlineRoundEndLayout.DrawsRowBox(right, plate, false),
                "H3-L17: an empty slot outside the plate must get no row boxes.");
            assert(HairlineRoundEndLayout.DrawsRowBox(left, plate, true) && HairlineRoundEndLayout.DrawsRowBox(right, plate, true),
                "H3-L17: a named player outside the plate must be boxed.");
        }

        // Rows 1 and 2 stack; a named player in a side column at row 1's height after row 4 does not.
        private static void RulesOnlyBetweenStackedRows(Action<bool, string> assert)
        {
            HairlineRoundEndRect row1 = HairlineRoundEndLayout.StateBox(Screen(842f, 308f, 984f, 390f), 1f);
            HairlineRoundEndRect row2 = HairlineRoundEndLayout.StateBox(Screen(842f, 422f, 984f, 504f), 1f);
            HairlineRoundEndRect row4 = HairlineRoundEndLayout.StateBox(Screen(842f, 643f, 984f, 724f), 1f);
            HairlineRoundEndRect side = HairlineRoundEndLayout.StateBox(Screen(300f, 308f, 442f, 390f), 1f);

            assert(HairlineRoundEndLayout.StacksBelow(row1, row2),
                "H3-L18: row 2 must stack below row 1, so the rule between them is drawn.");
            assert(!HairlineRoundEndLayout.StacksBelow(row4, side) && !HairlineRoundEndLayout.StacksBelow(row2, row1),
                "H3-L18: a row beside or above the previous one must get no rule.");
        }

        // Row 4's boxes end at 735; a consumer's summary cell sits at 785–880, row 4's notes 642–749.
        private static void FooterBandStartsBelowTheLowestRowBox(Action<bool, string> assert)
        {
            float bandTop = HairlineRoundEndLayout.StateBox(Screen(842f, 643f, 984f, 724f), 1f).YMin;
            HairlineRoundEndRect cell = Screen(37f, 785f, 282f, 880f);
            HairlineRoundEndRect notes = Screen(1024f, 642f, 1378f, 749f);
            HairlineRoundEndRect collected = Screen(777f, 790f, 933f, 840f);

            assert(Nearly(ScreenHeight - bandTop, 735f, TolerancePx),
                $"H3-L19: the band must start at row 4's box bottom, 735, got {ScreenHeight - bandTop:0.##}.");
            assert(HairlineRoundEndLayout.InFooterBand(cell, bandTop) && HairlineRoundEndLayout.InFooterBand(collected, bandTop),
                "H3-L19: the summary cell and vanilla's collected value must lie in the footer band.");
            assert(!HairlineRoundEndLayout.InFooterBand(notes, bandTop) && !HairlineRoundEndLayout.InFooterBand(cell, float.NaN),
                "H3-L19: row 4's notes, and anything when no row was drawn, must not.");
        }

        // A 37–282 × 785–880 cell: a strip behind the whole row is a backdrop, the cell's same-size
        // frame and its edge rules and bottom sweep are frame art, the arrow at 0.78–0.94 × 0.3–0.68 is not.
        private static void FooterCellsDropTheirFrameArtAndKeepIcons(Action<bool, string> assert)
        {
            HairlineRoundEndRect cell = Screen(37f, 785f, 282f, 880f);
            HairlineRoundEndRect strip = Screen(37f, 785f, 1876f, 880f);
            HairlineRoundEndRect leftRule = Screen(37f, 785f, 40f, 880f);
            HairlineRoundEndRect sweep = Screen(56.6f, 879.25f, 262.4f, 880.75f);
            HairlineRoundEndRect arrow = Screen(228.1f, 815.4f, 267.3f, 851.5f);

            assert(HairlineRoundEndLayout.IsBackdrop(strip, cell)
                    && !HairlineRoundEndLayout.IsBackdrop(cell, strip) && !HairlineRoundEndLayout.IsBackdrop(cell, cell),
                "H3-L20: a strip holding a smaller cell must be a backdrop; a cell, or its same-size frame, must not.");
            assert(HairlineRoundEndLayout.TouchesEdge(cell, cell, 1f) && HairlineRoundEndLayout.TouchesEdge(cell, leftRule, 1f)
                    && HairlineRoundEndLayout.TouchesEdge(cell, sweep, 1f),
                "H3-L20: the cell's frame, an edge rule and a bottom sweep must count as frame art.");
            assert(!HairlineRoundEndLayout.TouchesEdge(cell, arrow, 1f)
                    && !HairlineRoundEndLayout.TouchesEdge(Scale(cell, CanvasUnit), Scale(arrow, CanvasUnit), CanvasUnit),
                "H3-L20: an icon clear of the cell's edges must stay, at any canvas scale.");
        }

        // More Company scales EndgameStats/BGBoxes 2.5× on x about its centre (958): -532–2448. The box
        // sheet (Lines, vanilla's same 362,122–1554,1000) is not stretched; a consumer may trim it from below.
        private static void PlateIgnoresAStretchedBacking(Action<bool, string> assert)
        {
            HairlineRoundEndRect backing = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect stretched = Screen(-532f, 122f, 2448f, 1000f);
            HairlineRoundEndRect sheet = Screen(362f, 122f, 1554f, 1000f);
            HairlineRoundEndRect trimmed = Screen(362f, 122f, 1554f, 760f);

            HairlineRoundEndRect plate = HairlineRoundEndLayout.ReportPlate(stretched, sheet);
            assert(Matches(plate, 362f, 122f, 1554f, 1000f),
                $"H3-L21: a backing stretched behind extra slots must narrow to the box sheet, got {Describe(plate)}.");
            plate = HairlineRoundEndLayout.ReportPlate(stretched, trimmed);
            assert(Matches(plate, 362f, 122f, 1554f, 1000f),
                $"H3-L21: a sheet trimmed from below must not shorten the plate, got {Describe(plate)}.");
            assert(Matches(HairlineRoundEndLayout.ReportPlate(backing, HairlineRoundEndRect.Empty), 362f, 122f, 1554f, 1000f)
                    && Matches(HairlineRoundEndLayout.ReportPlate(backing, Screen(2000f, 122f, 2200f, 1000f)), 362f, 122f, 1554f, 1000f),
                "H3-L21: with no sheet, or one clear of the backing, the plate must be the backing.");
        }

        // The fired headline YOU ARE FIRED. (80 px): vanilla's font draws it 1000 px wide inside the wipe
        // mask; a font 25 % wider must come back to 64 px. The stats lines (28 px) taller by 20 %: 23.33 px.
        private static void TextFitRulesKeepToTheStockFootprint(Action<bool, string> assert)
        {
            assert(HairlineRoundEndLayout.FitsStock(1000f, 100f, 1000f, 100f) && HairlineRoundEndLayout.FitsStock(1004f, 100f, 1000f, 100f),
                "H3-L22: a text as wide as its stock footprint, give or take measuring noise, must fit.");
            assert(!HairlineRoundEndLayout.FitsStock(1010f, 100f, 1000f, 100f) && !HairlineRoundEndLayout.FitsStock(1000f, 101f, 1000f, 100f)
                    && !HairlineRoundEndLayout.FitsStock(float.NaN, 100f, 1000f, 100f),
                "H3-L22: a text 1 % wider or taller than its footprint, or measured NaN, must not fit.");
            assert(HairlineRoundEndLayout.IsFootprint(1f, 1f) && !HairlineRoundEndLayout.IsFootprint(0f, 100f)
                    && !HairlineRoundEndLayout.IsFootprint(1000f, 0f) && !HairlineRoundEndLayout.IsFootprint(float.NaN, 100f)
                    && !HairlineRoundEndLayout.IsFootprint(float.PositiveInfinity, 100f),
                "H3-L22: only a positive, finite footprint may bound a text.");

            float headline = HairlineRoundEndLayout.TextFitGuess(80f, 1250f, 100f, 1000f, 100f);
            float stats = HairlineRoundEndLayout.TextFitGuess(28f, 400f, 216f, 400f, 180f);
            float floor = HairlineRoundEndLayout.TextFitGuess(80f, 3000f, 100f, 1000f, 100f);
            assert(Nearly(headline, 64f) && Nearly(stats, 23.333f, 0.01f) && Nearly(floor, 40f),
                $"H3-L22: the first guess must scale by the tighter ratio, never under half: got {headline:0.###}, {stats:0.###}, {floor:0.###}.");
            assert(Nearly(HairlineRoundEndLayout.TextFitGuess(80f, 1250f, 100f, 0f, 100f), 80f),
                "H3-L22: a footprint that cannot bound the text must keep its size.");
        }

        // The search, fed by fake fonts at the stock 80 px (footprint 1000 × 96): one 25 % wider, one that
        // wraps to a second line past 71.43 px, one too wide at any size, and one that already fits.
        private static void TextFitFindsTheLargestFittingSize(Action<bool, string> assert)
        {
            int calls = 0;
            HairlineRoundEndLayout.TextMeasure wider = (float size, out float width, out float height) =>
            {
                calls++;
                width = size * 15.625f;
                height = size * 1.2f;
            };
            float fitted = HairlineRoundEndLayout.FitTextSize(80f, 1000f, 96f, wider);
            assert(Nearly(fitted, 64f, 0.32f) && fitted <= 64.32f,
                $"H3-L23: a font 25 % wider must fit at 64 px (within 0.5 %), got {fitted:0.###}.");
            assert(calls == 1 + HairlineRoundEndLayout.TextFitSteps,
                $"H3-L23: a fit must measure once at the stock size and once per step, got {calls} measures.");

            HairlineRoundEndLayout.TextMeasure wrapping = (float size, out float width, out float height) =>
            {
                bool wraps = size * 14f > 1000f;
                width = Math.Min(size * 14f, 1000f);
                height = size * 1.25f * (wraps ? 2f : 1f);
            };
            fitted = HairlineRoundEndLayout.FitTextSize(80f, 1000f, 96f, wrapping);
            wrapping(fitted, out float wrappedWidth, out float wrappedHeight);
            assert(HairlineRoundEndLayout.FitsStock(wrappedWidth, wrappedHeight, 1000f, 96f) && fitted >= 70f && fitted <= 71.43f,
                $"H3-L23: a text wrapping to two lines must fit on one, just under 71.43 px, got {fitted:0.###}.");

            HairlineRoundEndLayout.TextMeasure hopeless = (float size, out float width, out float height) =>
            {
                width = size * 100f;
                height = size;
            };
            assert(Nearly(HairlineRoundEndLayout.FitTextSize(80f, 1000f, 96f, hopeless), 40f),
                "H3-L23: a text that fits at no size must stop at half its stock size.");

            calls = 0;
            HairlineRoundEndLayout.TextMeasure stock = (float size, out float width, out float height) =>
            {
                calls++;
                width = size * 12.5f;
                height = size * 1.2f;
            };
            assert(HairlineRoundEndLayout.FitTextSize(80f, 1000f, 96f, stock) == 80f && calls == 1,
                "H3-L23: a text that already fits must keep its stock size after one measure.");
            calls = 0;
            assert(HairlineRoundEndLayout.FitTextSize(80f, 0f, 96f, stock) == 80f
                    && HairlineRoundEndLayout.FitTextSize(0f, 1000f, 96f, stock) == 0f && calls == 0,
                "H3-L23: no footprint, or no size, must keep the size without measuring.");
        }

        // The XP box's rank name and counter: another mod writes <color> tags into them, so they ignore
        // color tags while restyled. Each value fed in or returned stands for the text's overrideColorTags.
        private static void FlaggedTextsIgnoreColorTagsUntilDetach(Action<bool, string> assert)
        {
            var flagged = new HairlineRoundEndColorTags(true);
            bool applied = flagged.Apply(false);
            bool refreshed = flagged.Apply(applied);
            assert(applied && refreshed,
                "H3-L24: a flagged text must ignore color tags while restyled, also after a refresh.");
            assert(!flagged.Restore(refreshed),
                "H3-L24: a flagged text must get its own color-tag setting back on detach.");

            // A consumer that already ignored the tags turns that off while the theme holds the text.
            var kept = new HairlineRoundEndColorTags(true);
            kept.Apply(true);
            assert(!kept.Restore(false),
                "H3-L24: a consumer's color-tag setting written while the text is restyled must be kept on detach.");

            // The same write found by a refresh becomes the value to put back.
            var adopted = new HairlineRoundEndColorTags(true);
            adopted.Apply(true);
            bool reapplied = adopted.Apply(false);
            assert(reapplied && !adopted.Restore(reapplied),
                "H3-L24: a consumer's color-tag setting a refresh found must be the one put back on detach.");

            var on = new HairlineRoundEndColorTags(false);
            bool onApplied = on.Apply(true);
            bool onRestored = on.Restore(onApplied);
            var off = new HairlineRoundEndColorTags(false);
            bool offApplied = off.Apply(false);
            bool offRestored = off.Restore(offApplied);
            assert(!on.Ignores && onApplied && onRestored && !offApplied && !offRestored,
                "H3-L24: a text not flagged must leave its color-tag setting as it is.");
        }

        // #1523 G3i: the XP panel's rank tint by vanilla rank (Intern, Part-timer, Employee, Leader, Boss): none for an
        // unknown tier, so the rank keeps its authored blue, and Boss's past the last rank.
        private static void RankTierColorsFollowVanillasRanks(Action<bool, string> assert)
        {
            assert(HairlineRankTierColors.Of(-1) == null,
                "H3-L25: an unknown tier must have no color, so the rank text keeps its authored blue.");
            assert(HairlineRankTierColors.Of(0) == new UnityEngine.Color32(0xA0, 0xA0, 0xA0, 0xFF)
                    && HairlineRankTierColors.Of(1) == HairlineStyle.Ink
                    && HairlineRankTierColors.Of(2) == new UnityEngine.Color32(0x00, 0xB2, 0xFF, 0xFF)
                    && HairlineRankTierColors.Of(3) == new UnityEngine.Color32(0xA3, 0x5C, 0xFF, 0xFF)
                    && HairlineRankTierColors.Of(4) == HairlineStyle.Accent,
                "H3-L25: the five vanilla ranks must read Intern #A0A0A0, Part-timer Ink, Employee the authored blue #00B2FF, Leader #A35CFF and Boss Accent.");
            assert(HairlineRankTierColors.Of(9) == HairlineRankTierColors.Of(4),
                "H3-L25: a tier past Boss must take Boss's color.");
        }

        // A 1080p screen rect (L,T – R,B, y down) in a y-up space with its origin at the bottom.
        private static HairlineRoundEndRect Screen(float left, float top, float right, float bottom) =>
            new HairlineRoundEndRect(left, ScreenHeight - bottom, right, ScreenHeight - top);

        private static HairlineRoundEndRect Scale(HairlineRoundEndRect rect, float factor) =>
            new HairlineRoundEndRect(rect.XMin * factor, rect.YMin * factor, rect.XMax * factor, rect.YMax * factor);

        private static bool Matches(HairlineRoundEndRect rect, float left, float top, float right, float bottom) =>
            Nearly(rect.XMin, left, TolerancePx)
            && Nearly(ScreenHeight - rect.YMax, top, TolerancePx)
            && Nearly(rect.XMax, right, TolerancePx)
            && Nearly(ScreenHeight - rect.YMin, bottom, TolerancePx);

        private static bool Inside(HairlineRoundEndRect inner, HairlineRoundEndRect outer) =>
            inner.XMin >= outer.XMin && inner.XMax <= outer.XMax && inner.YMin >= outer.YMin && inner.YMax <= outer.YMax;

        private static bool Nearly(float actual, float expected, float tolerance = 0.01f) =>
            Math.Abs(actual - expected) <= tolerance;

        private static string Describe(HairlineRoundEndRect rect) =>
            $"{rect.XMin:0.##},{ScreenHeight - rect.YMax:0.##}–{rect.XMax:0.##},{ScreenHeight - rect.YMin:0.##}";
    }
}
