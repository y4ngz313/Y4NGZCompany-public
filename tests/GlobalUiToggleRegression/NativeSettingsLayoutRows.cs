using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 F1, W7: the real DISPLAY-box entry plan, page planner and settings-root rule, against the stock
    /// LC v81 SettingsPanel geometry. These rows prove the placement and scope rules; they are not
    /// live menu proof.
    /// </summary>
    internal static class NativeSettingsLayoutRows
    {
        // KeybindsPanel is 836.4x435.8; the page content drops a 16-unit inset each side and the
        // title and Back strips, leaving about 330 visible units. The synthetic toggle pages below are
        // worked out against that height.
        private const float PageContentWidth = 836.4f - 2f * 16f;
        private const float PageViewportHeight = 330f;
        // #1882 (S5): the help line between the content and the footer takes about one stock label line
        // (CreateHelpLine: at least 1.2x the row text size) from the viewport, so the real page plans
        // against the shorter height.
        private const float HelpLineHeight = 15f;
        private const float RealViewportHeight = PageViewportHeight - HelpLineHeight;
        // A tripwire for later spacing changes: every state's tallest column stays this far under the 315 viewport (312.5
        // at most), so a looser row or card gap that still fits 315 fails the every-state row. It is not cover for a gap
        // between the planned and the drawn page: the help line is already taken out of the viewport. Today's worst state
        // is Hairline with Contracted, without Monitor Takeover and without ImmersiveVisor: 312.25 of 315.
        private const float R2dHeadroom = 2.5f;
        // Stock FramerateCap dropdown width (the dropdown template).
        private const float StockDropdownWidth = 192.6f;
        private const float SizeTolerance = 0.01f;
        // Lawson's 1x capture (2026-10-23 playtest, 01-settings-page-b.png): the stock label font advances
        // about 6.55 content units per character ('Show clock inside the facility', 30 characters, spans
        // about 196 units). The page draws its text at NativeSettingsPageMetrics.TextScale of that.
        private const float LabelAdvance = 6.55f;
        private const string ContinuationSuffix = " (CONT.)";
        // Smallest hit rect a control box may have.
        private const float MinHitHeight = 20f;

        // Toggle-only pages for the #1684 split rows (rows per section); the arithmetic sits with the rows that use them.
        private static readonly int[] OneRowHeadPage = { 12, 11, 3, 13, 13, 13 };
        private static readonly int[] OneRowTailPage = { 3, 11, 12, 13, 13, 13 };
        private static readonly int[] WholeCardPage = { 3, 3, 4, 3, 3, 3, 3, 12, 3, 3, 3, 3, 3 };
        private static readonly int[] WholeFitPage = { 3, 3, 4, 3, 3, 3, 3 };
        private static readonly int[] TallSectionPage = { 4, 15, 3, 13, 13, 13 };
        // The themes the real page is planned under.
        private static readonly HudTheme[] PageThemes = { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive };

        internal static void Run(Action<bool, string> assert)
        {
            // The real-page rows stage Vanilla and Hairline on the registry, so the Hairline stub must be offered; Immersive
            // is offered per row by StagedTheme.
            TestThemePackages.InstallCustomThemes();
            RunCase("W7 HUD row in DISPLAY box", assert, HudRowIsTheLastRowOfTheDisplayBox);
            RunCase("F1 page plan", assert, PagePlanScalesWithSiblingRows);
            RunCase("M1 one screen", assert, EveryRowFitsOneScreen);
            RunCase("M1 scrollbar on overflow", assert, OverflowReservesTheScrollbarAndSnapsToPages);
            RunCase("M1 real page one screen", assert, RealPageFitsOneScreen);
            RunCase("#1882 R2d every page state", assert, EveryPageStateFitsOneScreen);
            RunCase("#1882 R2d viewport cut", assert, ViewportCutNeverLeavesAOneRowContinuation);
            RunCase("#1882 R2d real state idle card", assert, RealStatesKeepIdleFadeWhole);
            RunCase("#1884 confirm footer geometry", assert, ConfirmFooterClearsTheContent);
            RunCase("#1884 confirm one screen", assert, ConfirmPageFitsOneScreen);
            RunCase("M1 split fragments", assert, SplitsLeaveAtLeastTwoRowsEachSide);
            RunCase("M1 whole cards stay whole", assert, CardsThatFitAreNeverSplit);
            RunCase("M1 split order", assert, SplitPagesKeepRegistrationOrder);
            RunCase("SE label clearance", assert, EveryRealLabelClearsItsControl);
            RunCase("SE slider handle clearance", assert, SliderHandleClearsItsLabelAndTheNextRow);
            RunCase("SE section headers", assert, SectionHeadersAreDistinct);
            RunCase("SE relabelled rows", assert, RelabelledRowsFitOneLine);
            RunCase("SE label wrap", assert, LongLabelWrapsAndPushesTheNextRow);
            RunCase("#1882 S3 indent", assert, IndentedRowsStartInByDepth);
            RunCase("SE cursor icon row", assert, CursorIconRowKeepsItsThreeModes);
            RunCase("F1 main-menu scope", assert, SettingsRootComesFromPanelReferences);
            RunCase("HUD row draws under keybinds and confirm", assert, HudRowDrawsUnderStockPanels);
            RunCase("HUD row on the main-menu page with a panel backdrop", assert, HudRowFitsOverAPanelBackdrop);
        }

        // #1882 (S4): every case plans the fullest page a game can show: a weapon mod present, ImmersiveVisor absent, so
        // every row exists.
        private static void RunCase(string name, Action<bool, string> assert, Action<Action<bool, string>> run)
        {
            using var availability = new SettingsAvailabilityScope(true);
            try { run(assert); }
            catch (Exception exception) { assert(false, name + ": unexpected " + exception); }
        }

        // #1523 W7: the '> HUD settings' row is the last row of the vanilla DISPLAY box. The production selector finds
        // the box by its title and the production plan grows the frame to hold the row and pushes the block under it
        // (the ACCESSIBILITY title and its three toggles) down by the same amount; nothing else moves.
        private static void HudRowIsTheLastRowOfTheDisplayBox(Action<bool, string> assert)
        {
            const string name = "W7 HUD row in DISPLAY box";
            var titles = new List<(string Text, LayoutBox Box)>();
            foreach ((string path, string text) in StockSettingsPanelBoxes.Titles)
                titles.Add((text, StockSettingsPanelBoxes.Find(path)));
            var frames = new List<LayoutBox>();
            foreach (string path in StockSettingsPanelBoxes.Frames)
                frames.Add(StockSettingsPanelBoxes.Find(path));

            int selected = NativeSettingsLayout.SelectHudEntryBox(titles, frames);
            string framePath = selected >= 0 ? StockSettingsPanelBoxes.Frames[selected] : "none";
            assert(framePath == "Headers/BoxFrame (1)",
                $"{name}: the row's box is the DISPLAY frame Headers/BoxFrame (1), found by its title (selected {framePath}).");
            if (selected < 0)
                return;

            // Every captured graphic but the selected frame, as the menu measures them.
            LayoutBox frame = frames[selected];
            var paths = new List<string>();
            var graphics = new List<LayoutBox>();
            StockGraphicsExcept(framePath, paths, graphics);
            LayoutBox template = StockSettingsPanelBoxes.Find("KeybindingsButton");
            var shifted = new List<int>();
            bool planned = NativeSettingsLayout.TryPlanHudEntry(frame, graphics, template.Width, template.Height,
                shifted, out NativeSettingsEntryPlan plan, out _);
            assert(planned, $"{name}: the row fits the vanilla DISPLAY box.");
            if (!planned)
                return;

            LayoutBox entry = plan.Entry;
            LayoutBox grown = plan.Frame;
            float growth = plan.Growth;
            assert(growth > 0f && grown.Contains(entry) && grown.XMin == frame.XMin && grown.XMax == frame.XMax
                    && grown.YMax == frame.YMax && Near(grown.YMin, frame.YMin - growth),
                $"{name}: the frame grows only at its bottom, by {growth:0.##} (y {frame.YMin:0.##} -> {grown.YMin:0.##}), "
                + $"and holds the entry {Describe(entry)}.");

            var moved = new List<LayoutBox>(graphics.Count);
            for (int i = 0; i < graphics.Count; i++)
                moved.Add(shifted.Contains(i) ? graphics[i].Offset(0f, -growth) : graphics[i]);

            string notLast = null;
            string hit = null;
            for (int i = 0; i < graphics.Count; i++)
            {
                bool inBox = frame.Contains(graphics[i]);
                if (inBox && entry.YMax >= moved[i].YMin)
                    notLast ??= paths[i];
                if ((!inBox && grown.Overlaps(moved[i])) || entry.Overlaps(moved[i]))
                    hit ??= paths[i];
            }
            assert(notLast == null,
                $"{name}: the entry's top {entry.YMax:0.##} is below every vanilla graphic in the box (first above it: {notLast}).");
            assert(hit == null,
                $"{name}: with the block moved, neither the grown frame nor the entry overlaps a vanilla graphic outside the box (hit {hit}).");

            var block = new List<string>();
            foreach (int index in shifted)
                block.Add(paths[index]);
            int expected = 0;
            string misplaced = null;
            foreach (string path in paths)
            {
                bool inBlock = path == "Headers/Accessibility" || path.StartsWith("ToggleSprint/", StringComparison.Ordinal)
                    || path.StartsWith("HeadBobbing/", StringComparison.Ordinal)
                    || path.StartsWith("ArachniphobiaMode/", StringComparison.Ordinal);
                expected += inBlock ? 1 : 0;
                if (inBlock != block.Contains(path))
                    misplaced ??= path;
            }
            assert(misplaced == null && block.Count == expected,
                $"{name}: exactly the ACCESSIBILITY title and its three toggles move down by {growth:0.##}; DISPLAY's rows and "
                + $"SetToDefault stay (moved: {string.Join(", ", block)}; first wrong: {misplaced}).");

            float blockBottom = float.PositiveInfinity;
            float resetTop = float.NegativeInfinity;
            float highlightTop = StockSettingsPanelBoxes.Find("SetToDefault/SelectionHighlight").YMax;
            for (int i = 0; i < paths.Count; i++)
            {
                if (paths[i].StartsWith("ArachniphobiaMode/", StringComparison.Ordinal))
                    blockBottom = Math.Min(blockBottom, moved[i].YMin);
                if (paths[i].StartsWith("SetToDefault", StringComparison.Ordinal))
                    resetTop = Math.Max(resetTop, moved[i].YMax);
            }
            assert(blockBottom - resetTop >= NativeSettingsLayout.ShiftClearance - SizeTolerance,
                $"{name}: the moved Arachnophobia toggle (bottom {blockBottom:0.##}) stays at least "
                + $"{NativeSettingsLayout.ShiftClearance:0.#} above SetToDefault (top {resetTop:0.##}, highlight top {highlightTop:0.##}).");

            float capTop = moved[paths.IndexOf("FramerateCap/Label2")].YMax;
            float modeTop = moved[paths.IndexOf("FullscreenMode/Label2")].YMax;
            float brightnessTop = moved[paths.IndexOf("BrightnessSetting/Text (1)")].YMax;
            assert(Near(capTop - modeTop, 68.1f) && Near(modeTop - brightnessTop, 72f),
                $"{name}: DISPLAY's rows keep their pitch 68.1 and 72 (now {capTop - modeTop:0.##} and {modeTop - brightnessTop:0.##}).");

            // Refusal: a graphic that stays, 2 units under the moved block, is closer than ShiftClearance, so the plan
            // is refused and nothing moves.
            LayoutBox reset = StockSettingsPanelBoxes.Find("SetToDefault");
            float crowdTop = blockBottom - 2f;
            var crowded = new List<LayoutBox>(graphics) { new LayoutBox(reset.XMin, crowdTop - reset.Height, reset.XMax, crowdTop) };
            var crowdedShifted = new List<int>();
            bool refused = !NativeSettingsLayout.TryPlanHudEntry(frame, crowded, template.Width, template.Height,
                crowdedShifted, out _, out _);
            assert(refused && crowdedShifted.Count == 0,
                $"{name}: a graphic that stays 2 units under the moved block (top {crowdTop:0.##}) refuses the plan and moves "
                + $"nothing (planned: {!refused}, moved: {crowdedShifted.Count}).");
        }

        // Every captured graphic but the DISPLAY frame, as the menu measures them, with their paths.
        private static void StockGraphicsExcept(string framePath, List<string> paths, List<LayoutBox> graphics)
        {
            foreach ((string path, LayoutBox box) in StockSettingsPanelBoxes.All)
            {
                if (path == framePath)
                    continue;
                paths.Add(path);
                graphics.Add(box);
            }
        }

        // The main-menu Settings page holds the stock boxes of the pause page plus Emblem's SettingsBackground, a
        // black Image stretched over the whole SettingsPanel behind every row. It holds the whole DISPLAY frame, so
        // it is no obstacle: the plan is the one the stock boxes alone give. A graphic that is not a backdrop and
        // reaches into the box still refuses the plan and is named.
        private static void HudRowFitsOverAPanelBackdrop(Action<bool, string> assert)
        {
            const string name = "HUD row over a panel backdrop";
            LayoutBox frame = StockSettingsPanelBoxes.Find("Headers/BoxFrame (1)");
            LayoutBox template = StockSettingsPanelBoxes.Find("KeybindingsButton");
            var paths = new List<string>();
            var stock = new List<LayoutBox>();
            StockGraphicsExcept("Headers/BoxFrame (1)", paths, stock);
            var stockShifted = new List<int>();
            bool stockPlanned = NativeSettingsLayout.TryPlanHudEntry(frame, stock, template.Width, template.Height,
                stockShifted, out _, out _);

            // Emblem's SettingsBackground as measured on the main-menu SettingsPanel at 1280x720.
            var backdrop = new LayoutBox(-508f, -298.8f, 508f, 298.8f);
            var withBackdrop = new List<LayoutBox>(stock) { backdrop };
            int backdropIndex = withBackdrop.Count - 1;
            var shifted = new List<int>();
            bool planned = NativeSettingsLayout.TryPlanHudEntry(frame, withBackdrop, template.Width, template.Height,
                shifted, out NativeSettingsEntryPlan plan, out int blocker);
            assert(stockPlanned && planned && blocker == -1,
                $"{name}: the row is planned with the backdrop {Describe(backdrop)} and names no blocker (stock alone: {stockPlanned}, planned: {planned}, blocker: {blocker}).");
            if (!stockPlanned || !planned)
                return;

            assert(plan.Frame.Contains(plan.Entry),
                $"{name}: the entry {Describe(plan.Entry)} lies inside the grown frame {Describe(plan.Frame)}.");
            bool sameBlock = shifted.Count == stockShifted.Count;
            for (int i = 0; sameBlock && i < shifted.Count; i++)
                sameBlock = shifted[i] == stockShifted[i];
            assert(sameBlock && !shifted.Contains(backdropIndex),
                $"{name}: the moved set is the one the stock boxes alone give ({stockShifted.Count} graphics; with the backdrop {shifted.Count}).");

            string hit = null;
            for (int i = 0; i < withBackdrop.Count; i++)
            {
                if (i == backdropIndex || frame.Contains(withBackdrop[i]))
                    continue;
                LayoutBox at = shifted.Contains(i) ? withBackdrop[i].Offset(0f, -plan.Growth) : withBackdrop[i];
                if (plan.Entry.Overlaps(at) || plan.Frame.Overlaps(at))
                    hit ??= i < paths.Count ? paths[i] : "added";
            }
            assert(hit == null,
                $"{name}: neither the entry nor the grown frame overlaps a graphic outside the box other than the backdrop (hit {hit}).");

            // A row of the neighbouring GRAPHICS box, x -53.5..133.5, y -9.8..20.2, with a cloned SelectionHighlight:
            // a 312.1-wide stock SelectionHighlight on a row at x -53.5, y -9.8..20.2 reaches x 258.2 into DISPLAY.
            var row = new LayoutBox(-53.5f, -9.8f, 133.5f, 20.2f);
            var highlightBox = new LayoutBox(-53.9f, -5.3f, 258.2f, 15.8f);
            var reaching = new List<LayoutBox>(withBackdrop) { row, highlightBox };
            int highlight = reaching.Count - 1;
            bool reachingPlanned = NativeSettingsLayout.TryPlanHudEntry(frame, reaching, template.Width, template.Height,
                shifted, out _, out blocker);
            assert(!reachingPlanned && shifted.Count == 0 && blocker == highlight,
                $"{name}: a highlight {Describe(highlightBox)} reaching into the box still refuses the plan, moves nothing and "
                + $"names it (index {highlight}; planned: {reachingPlanned}, moved: {shifted.Count}, blocker: {blocker}).");
        }

        private static string Describe(LayoutBox box) =>
            $"({box.XMin:0.##}, {box.YMin:0.##}, {box.XMax:0.##}, {box.YMax:0.##})";

        private static void PagePlanScalesWithSiblingRows(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            var registry = new NativeSettingsRegistry();
            NativeHudSettingsBuiltins.Register(registry);
            int builtInRowCount = registry.Count;
            var builtInSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < builtInRowCount; i++)
                builtInSections.Add(registry.SectionAt(i));

            NativeSettingsPagePlan builtins = Plan(registry, metrics);
            string problem = PlanProblem(builtins, metrics);
            assert(problem == null, "F1 page plan: built-in rows are stock-size, inside their frames and the content width, and never overlap: " + problem);

            for (int i = 0; i < 20; i++)
                registry.Register("Sibling A", Descriptor("sibling.a." + i, i % 3));
            for (int i = 0; i < 10; i++)
                registry.Register("Sibling B", Descriptor("sibling.b." + i, i % 3));
            NativeSettingsPagePlan grown = Plan(registry, metrics);
            int siblingAColumns = 0;
            foreach (NativeSettingsColumnPlan column in grown.Columns)
            {
                if (column.Section == builtInSections.Count)
                    siblingAColumns++;
            }
            bool secondPage = grown.ScrollStops.Count > 1;
            assert(grown.Rows.Count == builtins.Rows.Count + 30 && siblingAColumns >= 2 && secondPage,
                $"F1 page plan: 30 sibling rows continue a tall section into further columns ({siblingAColumns}) and start a second page ({secondPage}).");
            assert(grown.Scrolls && grown.ContentHeight > PageViewportHeight,
                $"F1 page plan: a plan taller than the viewport reports that the page scrolls (height {grown.ContentHeight:0.#}).");
            problem = PlanProblem(grown, metrics);
            assert(problem == null, "F1 page plan: with sibling rows every row stays stock-size, inside its frame and the content width, with no overlap: " + problem);
        }

        // #1523 M1: the production rows plus the two sibling plugins' mirrored rows (Contracted, Monitor Takeover) fit one
        // screen at stock geometry under each theme (#1523 S3: rows limited to another theme take no slot, so Vanilla and
        // Hairline plan different pages; a staged Immersive pages as Vanilla, less the Color preset and the rows that yield to its frame while
        // it can draw): no scroll, five columns, no scrollbar width reserved, every control a 20-unit
        // hit rect or more. #1882: the screen is the viewport less the help line, every row exists (RunCase), and the
        // one label that wraps is 'During landing, takeoff and report'.
        private static void EveryRowFitsOneScreen(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            foreach (HudTheme theme in PageThemes)
            {
                using var staged = new StagedTheme(theme);
                NativeSettingsRegistry registry = RealRows();
                NativeSettingsPagePlan plan = Plan(registry, metrics, out List<List<int>> groups, theme);
                var wrapped = new List<string>();
                foreach (NativeSettingsRowPlan row in plan.Rows)
                {
                    if (row.LabelLines > 1)
                        wrapped.Add(registry.ControlAt(groups[row.Section][row.Row]).Label);
                }
                assert(!plan.Scrolls && plan.ContentHeight <= RealViewportHeight && plan.ColumnCount == 5,
                    $"M1 one screen ({theme}): {plan.Rows.Count} rows plan to {plan.ColumnCount} columns with tallest column {plan.ContentHeight:0.##} of {RealViewportHeight:0.#} (scrolls: {plan.Scrolls}).");
                assert(Near(plan.ContentWidth, PageContentWidth) && plan.ScrollStops.Count == 1 && plan.ScrollStops[0] == 0f,
                    $"M1 one screen ({theme}): no scrollbar width is reserved (content width {plan.ContentWidth:0.###}) and the only scroll stop is 0 ({string.Join(", ", plan.ScrollStops)}).");
                assert(plan.Rows.Count == VisibleRows(registry, theme).Count
                        && wrapped.TrueForAll(label => label == "During landing, takeoff and report"),
                    $"M1 one screen ({theme}): every shown row is planned and no label but 'During landing, takeoff and report' wraps (wrapped: {string.Join(" | ", wrapped)}).");
                string problem = PlanProblem(plan, metrics);
                assert(problem == null, $"M1 one screen ({theme}): rows stay inside their frames and the content, clear of each other and of every header, each control at least 20 tall: " + problem);
            }
        }

        // #1523 M1: a page too tall for one screen reserves the scrollbar's width, rests only on page tops
        // that never cut a row, and the engine-free step/snap helpers move between those stops.
        private static void OverflowReservesTheScrollbarAndSnapsToPages(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            NativeSettingsRegistry registry = RealRows();
            for (int i = 0; i < 20; i++)
                registry.Register("Overflow", new HudSettingsToggle("overflow." + i, "Overflow toggle " + i, "Sibling toggle.", true, () => true, _ => { }));
            NativeSettingsPagePlan plan = Plan(registry, metrics);
            IReadOnlyList<float> stops = plan.ScrollStops;
            assert(plan.Scrolls && stops.Count >= 2 && stops[0] == 0f,
                $"M1 scrollbar on overflow: 20 more rows overflow the screen into {stops.Count} page(s) starting at 0 (scrolls: {plan.Scrolls}).");
            float scrollbar = metrics.ScrollbarWidth + metrics.ScrollbarGap;
            assert(Near(scrollbar, 8.669f + 3f) && Near(plan.ContentWidth, PageContentWidth - scrollbar),
                $"M1 scrollbar on overflow: the content narrows by the scrollbar and its gap to {plan.ContentWidth:0.###} (expected {PageContentWidth - scrollbar:0.###}).");
            string problem = PlanProblem(plan, metrics);
            assert(problem == null, "M1 scrollbar on overflow: the overflow plan's rows stay inside their frames and the narrower content with no overlap: " + problem);

            bool ascending = true;
            for (int i = 1; i < stops.Count; i++)
                ascending &= stops[i] > stops[i - 1];
            assert(ascending && Near(plan.ContentHeight - PageViewportHeight, stops[stops.Count - 1]),
                $"M1 scrollbar on overflow: stops ascend and the last ({stops[stops.Count - 1]:0.##}) is the furthest the viewport can scroll ({plan.ContentHeight - PageViewportHeight:0.##}).");

            string cut = null;
            foreach (NativeSettingsRowPlan row in plan.Rows)
            {
                float top = float.NegativeInfinity;
                float bottom = float.PositiveInfinity;
                foreach (LayoutBox box in Boxes(row))
                {
                    top = Math.Max(top, box.YMax);
                    bottom = Math.Min(bottom, box.YMin);
                }
                float page = 0f;
                foreach (float stop in stops)
                {
                    if (stop <= -top + SizeTolerance)
                        page = stop;
                    if (cut == null && bottom < -stop - SizeTolerance && top > -stop + SizeTolerance)
                        cut = $"row {row.Section}/{row.Row} spans stop {stop:0.##}";
                }
                if (cut == null && -bottom > page + PageViewportHeight + SizeTolerance)
                    cut = $"row {row.Section}/{row.Row} ends {-bottom:0.##}, past its page's {page + PageViewportHeight:0.##}";
            }
            assert(cut == null, "M1 scrollbar on overflow: no row is cut by a stop and every row sits inside one viewport of its page's top: " + cut);

            float first = stops[1];
            float last = stops[stops.Count - 1];
            assert(NativeSettingsLayout.StepScrollOffset(stops, 0f, 1) == first
                    && NativeSettingsLayout.StepScrollOffset(stops, first, -1) == 0f
                    && NativeSettingsLayout.StepScrollOffset(stops, last, 1) == last
                    && NativeSettingsLayout.StepScrollOffset(stops, 0f, -1) == 0f
                    && NativeSettingsLayout.StepScrollOffset(stops, first * 0.5f, 1) == first
                    && NativeSettingsLayout.StepScrollOffset(stops, first * 0.5f, -1) == 0f,
                $"M1 scrollbar on overflow: a wheel step moves to the next or previous stop and clamps at both ends (stops {string.Join(", ", stops)}).");
            assert(NativeSettingsLayout.SnapScrollOffset(stops, first - 1f) == first
                    && NativeSettingsLayout.SnapScrollOffset(stops, 1f) == 0f
                    && NativeSettingsLayout.SnapScrollOffset(stops, first * 0.5f) == 0f
                    && NativeSettingsLayout.SnapScrollOffset(stops, -20f) == 0f
                    && NativeSettingsLayout.SnapScrollOffset(stops, last + 40f) == last,
                "M1 scrollbar on overflow: a drag snaps to the nearest stop, a tie to the upper one, and clamps past both ends.");
        }

        // #1882: the real page (RealRows, every row existing) fits one screen in five columns under each theme
        // (#1523 S3: Vanilla, Hairline and Immersive are planned apart; Immersive is staged with its frame able to draw, so
        // it pages as Vanilla less the Color preset and Control tip style, plus Immersive light). Under Vanilla and
        // Immersive its whole cards fit the five 315-unit columns (RealViewportHeight; Idle Fade's whole card is 305);
        // under Hairline, with the Scan section beside Contracted's and Monitor Takeover's rows, they do not, so split
        // packing (#1684) continues sections in the next column. No column of a split section holds fewer than two rows,
        // no column stacks two cards of one section, and the columns keep the page order.
        private static void RealPageFitsOneScreen(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            foreach (HudTheme theme in PageThemes)
            {
                using var staged = new StagedTheme(theme);
                NativeSettingsRegistry registry = RealRows();
                NativeSettingsPagePlan plan = Plan(registry, metrics, out List<List<int>> groups, theme);
                var sectionRows = new int[groups.Count];
                for (int section = 0; section < sectionRows.Length; section++)
                    sectionRows[section] = groups[section].Count;
                string layout = ColumnLayout(plan, section => registry.SectionAt(groups[section][0]));
                string problem = FragmentProblem(plan) ?? StackedSectionProblem(plan) ?? OrderProblem(plan, sectionRows)
                    ?? PlanProblem(plan, metrics);
                assert(!plan.Scrolls && plan.ColumnCount == 5 && Near(plan.ContentWidth, PageContentWidth)
                        && plan.ScrollStops.Count == 1 && plan.ScrollStops[0] == 0f && problem == null,
                    $"M1 real page one screen ({theme}): {plan.Rows.Count} rows plan one screen (scrolls: {plan.Scrolls}, {plan.ColumnCount} columns, "
                    + $"content width {plan.ContentWidth:0.###}, tallest {plan.ContentHeight:0.##} of {RealViewportHeight:0.#}) with "
                    + $"{Continuations(plan)} continuation card(s): {layout}: " + problem);
            }
        }

        // #1882 (R2d): every state of the page. The inputs that change which rows show are the weapon reticle provider
        // (or BetterArmory: both show the cursor icon row), ImmersiveVisor (or LCVR in VR: both only turn the
        // visor stage rows off), and whether Contracted's rows and Monitor Takeover's row are registered: 2^4 states under
        // each theme, planned from the suite's real registry. The idle Compass and Control tips rows show under every
        // theme. Immersive is staged with Helmet immersion and Show visor on, so its frame draws unless ImmersiveVisor is
        // loaded: it then hides Control tip style and Contract card style, and otherwise pages as Vanilla less the Color
        // preset; Insanity HUD dropout shows in every state of every theme. Each state plans one screen
        // with no scroll, five columns, no scrollbar width reserved, its tallest column inside the 315 viewport and no
        // fragment under two rows. The rows of each state are checked against the inputs (so the enumeration is not
        // vacuous), the states give more than one row set, and the fullest state holds every conditional row (Control tip
        // style and Contract card style under Vanilla only).
        // Every section's whole card fits a 315-unit column, so a state cuts (continues as CONT.) nothing unless its
        // whole cards need more than five columns: only Hairline without ImmersiveVisor, with Contracted and Monitor
        // Takeover, which split packing fits by cutting Elements, Idle Fade and Visor and damage (see allowedCuts below).
        private static void EveryPageStateFitsOneScreen(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            const string cursor = "y4ngz.ui.reticle-style";
            const string compassIdle = "y4ngz.ui.compass-idle";
            const string tipsIdle = "y4ngz.ui.control-tips-idle";
            const string tipStyle = "y4ngz.ui.tooltip-type";
            const string card = "y4ngz.contracted.contract-card";
            const string cardStyle = "y4ngz.contracted.card-style";
            const string takeoverId = "y4ngz.takeover.hide-hud";
            const string dropout = "y4ngz.ui.insanity-hud-dropout";
            string[] stageRows =
            {
                HelmetSettings.ImmersionRowId, HelmetSettings.GlassDepthRowId, VisorFogSettings.StrengthRowId,
            };
            foreach (HudTheme theme in PageThemes)
            {
                using var staged = new StagedTheme(theme);
                bool vanilla = theme == HudTheme.Vanilla;
                bool hairline = theme == HudTheme.Hairline;
                var rowSets = new HashSet<string>(StringComparer.Ordinal);
                string firstBad = null;
                var offendingCuts = new List<string>();
                float tallest = 0f;
                HashSet<string> fullest = null;
                for (int mask = 0; mask < 1 << 4; mask++)
                {
                    bool weapon = (mask & 1) != 0, immersive = (mask & 2) != 0;
                    bool contracted = (mask & 4) != 0, takeover = (mask & 8) != 0;
                    NativeSettingsPagePlan plan = PlanAvailabilityState(theme, metrics, weapon, immersive,
                        contracted, takeover, out NativeSettingsRegistry registry, out List<List<int>> groups);
                    var ids = new List<string>(plan.Rows.Count);
                    foreach (NativeSettingsRowPlan row in plan.Rows)
                        ids.Add(registry.ControlAt(groups[row.Section][row.Row]).Id);
                    var planned = new HashSet<string>(ids, StringComparer.Ordinal);
                    ids.Sort(StringComparer.Ordinal);
                    rowSets.Add(string.Join("|", ids));
                    if (fullest == null || planned.Count > fullest.Count)
                        fullest = planned;
                    tallest = Math.Max(tallest, plan.ContentHeight);
                    List<string> cuts = plan.Columns.Where(card => card.IsContinuation)
                        .Select(card => registry.SectionAt(groups[card.Section][0])).Distinct().ToList();
                    // Hairline's fullest states (Contracted and Takeover without ImmersiveVisor) need six columns of whole
                    // cards; split packing fits them in five by cutting Elements, Idle Fade and Visor and damage.
                    bool splits = hairline && !immersive && contracted && takeover;
                    string[] allowedCuts = splits
                        ? new[] { NativeSettingsPageOrder.Elements, NativeSettingsPageOrder.IdleFade, NativeSettingsPageOrder.VisorAndDamage }
                        : new string[0];
                    if (!cuts.All(cut => allowedCuts.Contains(cut)))
                    {
                        offendingCuts.Add($"weapon={Convert.ToInt32(weapon)} immersive={Convert.ToInt32(immersive)} "
                            + $"contracted={Convert.ToInt32(contracted)} takeover={Convert.ToInt32(takeover)}: cuts {string.Join(", ", cuts)}");
                    }

                    // Rows that yield to Immersive's frame leave the page while it can draw (Immersive staged, no ImmersiveVisor).
                    bool frameDraws = theme == HudTheme.Immersive && !immersive;
                    bool pagedAsVanilla = !hairline && !frameDraws;
                    bool rowsMatch = planned.Contains(cursor) == weapon
                        && stageRows.All(id => planned.Contains(id) == !immersive)
                        && planned.Contains(compassIdle)
                        && planned.Contains(tipsIdle)
                        && planned.Contains(tipStyle) == pagedAsVanilla
                        && planned.Contains(card) == contracted
                        && planned.Contains(cardStyle) == (contracted && pagedAsVanilla)
                        && planned.Contains(takeoverId) == takeover
                        && planned.Contains(dropout);
                    bool fits = !plan.Scrolls && plan.ColumnCount == 5 && Near(plan.ContentWidth, PageContentWidth)
                        && plan.ScrollStops.Count == 1 && plan.ScrollStops[0] == 0f && plan.ContentHeight <= RealViewportHeight
                        && plan.ContentHeight <= RealViewportHeight - R2dHeadroom + SizeTolerance;
                    string problem = FragmentProblem(plan) ?? PlanProblem(plan, metrics);
                    if (firstBad == null && (!rowsMatch || !fits || problem != null))
                    {
                        firstBad = $"weapon={Convert.ToInt32(weapon)} immersive={Convert.ToInt32(immersive)} "
                            + $"contracted={Convert.ToInt32(contracted)} takeover={Convert.ToInt32(takeover)}: rows as the inputs say: {rowsMatch}, "
                            + $"scrolls {plan.Scrolls}, {plan.ColumnCount} columns, content width {plan.ContentWidth:0.###}, tallest {plan.ContentHeight:0.##} of {RealViewportHeight:0.#}, {problem}";
                    }
                }

                Console.WriteLine($"[#1882 R2d] every page state, {theme}: worst tallest column {tallest:0.##} of {RealViewportHeight:0.#} over {rowSets.Count} distinct row sets");
                assert(offendingCuts.Count == 0,
                    $"R2d cuts ({theme}): every state plans whole cards but Hairline without ImmersiveVisor, with Contracted and "
                    + "Monitor Takeover, which may cut only Elements, Idle Fade and Visor and damage; "
                    + $"{offendingCuts.Count} offending state(s): {string.Join(" | ", offendingCuts)}");
                assert(firstBad == null,
                    $"R2d every page state ({theme}): all 16 availability states plan one screen with no scroll, five columns, no scrollbar width, "
                    + $"tallest at most {RealViewportHeight:0.#} and at least {R2dHeadroom:0.#} under it, at most {RealViewportHeight - R2dHeadroom:0.#} (worst {tallest:0.##}) and no fragment under two rows; first failure: {firstBad}");
                string[] fullestRows =
                {
                    cursor, VisorFogSettings.StrengthRowId, HelmetSettings.ImmersionRowId,
                    HelmetSettings.GlassDepthRowId, compassIdle, tipsIdle, card, takeoverId, dropout,
                };
                assert(rowSets.Count > 1 && fullest != null && fullestRows.All(fullest.Contains)
                        && fullest.Contains(cardStyle) == vanilla && fullest.Contains(tipStyle) == vanilla,
                    $"R2d every page state ({theme}): the states give {rowSets.Count} distinct row sets and the fullest holds the cursor icon, Fog strength, "
                    + "Helmet immersion, Glass depth, both idle rows, Contract card, During takeover and Insanity HUD dropout (Contract "
                    + "card style and Control tip style under Vanilla only).");
            }
        }

        // The page as one availability state plans it: the suite's real registry and sibling registration under that
        // state's probes (set for the plan only), with the registry and the page-order groups for naming rows.
        private static NativeSettingsPagePlan PlanAvailabilityState(HudTheme theme, NativeSettingsPageMetrics metrics,
            bool weapon, bool immersive, bool contracted, bool takeover,
            out NativeSettingsRegistry registry, out List<List<int>> groups)
        {
            var plugins = new List<string>();
            if (immersive)
                plugins.Add(VisorPostFxCoexistence.ImmersiveVisorGuid);
            using var scope = new SettingsAvailabilityScope(weapon, plugins.ToArray());
            registry = RealRows(contracted, takeover);
            return Plan(registry, metrics, out groups, theme);
        }

        // Idle Fade's whole card is 305 tall (nine rows), inside the 315 viewport, so a state that stacks whole cards never
        // cuts it. With ImmersiveVisor loaded and every other input off, each theme stacks whole cards and Idle Fade's is
        // its tallest column: Vanilla 29 rows, Hairline 32 (no Color preset or Control tip style; Planet information
        // and the Scan rows), and Immersive with no frame to draw 28 (Vanilla's page less the Color preset). Each stays one
        // screen: no scroll, five columns, no continuation card, tallest 305.
        private static void RealStatesKeepIdleFadeWhole(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            var states = new (HudTheme Theme, int Rows)[]
            {
                (HudTheme.Vanilla, 29),
                (HudTheme.Hairline, 32),
                (HudTheme.Immersive, 28),
            };
            foreach ((HudTheme theme, int rows) in states)
            {
                using var staged = new StagedTheme(theme);
                NativeSettingsPagePlan plan = PlanAvailabilityState(theme, metrics, false, true,
                    false, false, out NativeSettingsRegistry registry, out List<List<int>> groups);
                int idleFade = -1;
                for (int section = 0; section < groups.Count; section++)
                {
                    if (registry.SectionAt(groups[section][0]) == NativeSettingsPageOrder.IdleFade)
                        idleFade = section;
                }
                int[] perColumn = RowsPerColumn(plan);
                var idleColumns = new List<int>();
                for (int c = 0; c < plan.Columns.Count; c++)
                {
                    if (plan.Columns[c].Section == idleFade)
                        idleColumns.Add(perColumn[c]);
                }
                string layout = ColumnLayout(plan, section => registry.SectionAt(groups[section][0]));
                assert(plan.Rows.Count == rows && idleColumns.Count == 1 && idleColumns[0] == 9 && Continuations(plan) == 0,
                    $"R2d real state idle card ({theme}, ImmersiveVisor): {plan.Rows.Count} rows (expected {rows}) keep IDLE FADE's nine rows in one "
                    + $"card (got {string.Join(" + ", idleColumns)}) with no continuation card ({Continuations(plan)}): {layout}");
                assert(!plan.Scrolls && plan.ColumnCount == 5 && Near(plan.ContentWidth, PageContentWidth)
                        && plan.ScrollStops.Count == 1 && plan.ScrollStops[0] == 0f && Near(plan.ContentHeight, 305f),
                    $"R2d real state idle card ({theme}): one screen, no scroll (scrolls: {plan.Scrolls}), {plan.ColumnCount} columns, tallest {plan.ContentHeight:0.##} of {RealViewportHeight:0.#} (305, Idle Fade's card).");
            }
        }

        // #1882 (R2d): a section's first card breaks before the row that would pass the viewport, and a continuation
        // is never left with fewer than MinFragmentRows (2) rows. 15 toggle rows against 315: 14 rows are 305.5 tall
        // and fit, 15 are 326 and do not, so the viewport cut alone is 14 + 1, a header over one orphan row; the cut
        // moves one row earlier to 13 + 2. Without that fix this page plans (14, 1) and the row fails. A section too
        // short to give both pieces two rows stays whole: 3 toggle rows against 70 (two rows fit, 59.5 tall) would cut
        // 2 + 1, and a first piece of one row is no better, so it stays one card of 3 (without the fix it plans 2, 1).
        // 4 rows is the shortest that splits, 2 + 2.
        private static void ViewportCutNeverLeavesAOneRowContinuation(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            NativeSettingsPagePlan tall = NativeSettingsLayout.PlanPage(ToggleSections(new[] { 15 }), metrics);
            int[] rows = RowsPerColumn(tall);
            assert(!tall.Scrolls && rows.Length == 2 && rows[0] == 13 && rows[1] == 2 && FragmentProblem(tall) == null,
                $"R2d viewport cut: 15 rows plan 13 + 2, never 14 + 1 (columns: {string.Join(" + ", rows)}; scrolls: {tall.Scrolls}): {ColumnLayout(tall, SyntheticSection)}");

            var shortViewport = new NativeSettingsPageMetrics(PageContentWidth, 70f, StockDropdownWidth);
            NativeSettingsPagePlan whole = NativeSettingsLayout.PlanPage(ToggleSections(new[] { 3 }), shortViewport);
            rows = RowsPerColumn(whole);
            assert(rows.Length == 1 && rows[0] == 3 && Continuations(whole) == 0,
                $"R2d viewport cut: a 3-row section cannot give both pieces two rows and stays one card against a 70-unit viewport (columns: {string.Join(" + ", rows)}): {ColumnLayout(whole, SyntheticSection)}");

            NativeSettingsPagePlan four = NativeSettingsLayout.PlanPage(ToggleSections(new[] { 4 }), shortViewport);
            rows = RowsPerColumn(four);
            assert(rows.Length == 2 && rows[0] == 2 && rows[1] == 2 && FragmentProblem(four) == null,
                $"R2d viewport cut: a 4-row section is the shortest that splits, 2 + 2 (columns: {string.Join(" + ", rows)}): {ColumnLayout(four, SyntheticSection)}");
        }

        private static int[] RowsPerColumn(NativeSettingsPagePlan plan)
        {
            var rows = new int[plan.Columns.Count];
            foreach (NativeSettingsRowPlan row in plan.Rows)
                rows[row.Column]++;
            return rows;
        }

        private static void ConfirmFooterClearsTheContent(Action<bool, string> assert)
        {
            var page = new LayoutBox(0f, 0f, 836.4f, 435.8f);
            var title = LayoutBox.FromTopLeft(16f, 411f, PageContentWidth, 30f);
            NativeSettingsLayout.FooterButtonPositions(33.2f, 90f, 120f, 16f, out float confirmX, out float resetX);
            for (int tallest = 0; tallest < 3; tallest++)
            {
                var back = new LayoutBox(33.2f, 5f, 123.2f, tallest == 0 ? 45f : 35f);
                var confirm = new LayoutBox(confirmX, 5f, confirmX + 120f, tallest == 1 ? 45f : 35f);
                var reset = new LayoutBox(resetX, 5f, resetX + 210f, tallest == 2 ? 45f : 35f);
                LayoutBox area = NativeSettingsLayout.ContentArea(page, title, back, confirm, reset,
                    16f, 8f, 4f, HelpLineHeight, out LayoutBox help);
                assert(Near(confirmX, 139.2f) && Near(resetX, 275.2f)
                    && back.XMin < confirm.XMin && confirm.XMin < reset.XMin
                    && !back.Overlaps(confirm) && !confirm.Overlaps(reset) && !back.Overlaps(reset)
                    && Near(confirm.XMin - back.XMax, 16f) && Near(reset.XMin - confirm.XMax, 16f)
                    && Near(back.YMin, confirm.YMin) && Near(confirm.YMin, reset.YMin),
                    "#1884 confirm footer geometry: Back, Confirm, Reset to defaults share Y and measured-width gaps without overlap.");
                float highestTop = Math.Max(back.YMax, Math.Max(confirm.YMax, reset.YMax));
                assert(Near(help.YMin, highestTop + 4f) && Near(help.Height, HelpLineHeight)
                    && Near(area.YMin, highestTop + 4f + HelpLineHeight + 4f)
                    && Near(area.Width, PageContentWidth) && Near(area.YMax, title.YMin - 8f)
                    && page.Contains(area) && !area.Overlaps(help)
                    && !help.Overlaps(back) && !help.Overlaps(confirm) && !help.Overlaps(reset),
                    $"#1884 confirm footer geometry: button {tallest} is tallest; content clears all three tops and the help line.");
            }
        }

        private static void ConfirmPageFitsOneScreen(Action<bool, string> assert)
        {
            var page = new LayoutBox(0f, 0f, 836.4f, 435.8f);
            // The existing real-page fixture budgets about 330 units before the help line, not a live title measurement.
            var title = LayoutBox.FromTopLeft(16f, 411f, PageContentWidth, 30f);
            var back = new LayoutBox(33.2f, 5f, 33.2f + NativeSettingsLayout.EntryWidth, 5f + NativeSettingsLayout.EntryHeight);
            NativeSettingsLayout.FooterButtonPositions(back.XMin, back.Width, back.Width, 16f, out float confirmX, out float resetX);
            LayoutBox confirm = back.Offset(confirmX - back.XMin, 0f);
            LayoutBox reset = back.Offset(resetX - back.XMin, 0f);
            LayoutBox area = NativeSettingsLayout.ContentArea(page, title, back, confirm, reset,
                16f, 8f, 4f, HelpLineHeight, out _);
            var metrics = new NativeSettingsPageMetrics(area.Width, area.Height, StockDropdownWidth);
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                NativeSettingsRegistry registry = RealRows();
                NativeSettingsPagePlan plan = Plan(registry, metrics, theme);
                string problem = PlanProblem(plan, metrics);
                assert(Near(area.Height, RealViewportHeight) && !plan.Scrolls && plan.ColumnCount == 5
                    && Near(plan.ContentWidth, area.Width) && plan.ScrollStops.Count == 1 && plan.ScrollStops[0] == 0f
                    && page.Contains(back) && page.Contains(confirm) && page.Contains(reset) && problem == null,
                    $"#1884 confirm one screen ({theme}): {plan.Rows.Count} real rows fit five columns above all three footer buttons "
                    + $"and help ({plan.ContentHeight:0.##} of {area.Height:0.##} high): " + problem);
            }
        }

        // #1684: a split never leaves fewer than two rows on either side. Toggle rows only: a card of n rows is
        // 18.5 + 20.5n tall (rows start 18 below the frame top, 0.5 padding, pitch 20.5), cards in a column sit 2
        // apart, five columns of 315. Each page below holds 65 rows in six cards, none taller than 13 rows, and no two
        // of its whole cards share a column (six columns). No column holds more than 13 rows: one card or piece is at
        // most 13 rows (285, and no neighbour fits: 285 + 2 + 39 > 315), two pieces hold at most 13 rows between them
        // (39 + 20.5 x 13 = 305.5; 14 make 326), three hold at most 12 (59.5 + 20.5 x 12 = 305.5) and four at most 11.
        // So 65 = 5 x 13 means a one-screen layout fills every column with exactly 13 rows, and the cuts between
        // columns fall after rows 13, 26, 39 and 52 of the page.
        // Head page 12, 11, 3, 13, 13, 13 rows: the cut after row 13 takes one row of the 11-row card under the
        // 12-row card (264.5 + 2 + 39 = 305.5; two rows make 326), and its other ten rows sit over the 3-row card
        // (223.5 + 2 + 80 = 305.5).
        // Tail page 3, 11, 12, 13, 13, 13 rows: the cut after row 13 takes the first ten rows of the 11-row card
        // under the 3-row card (80 + 2 + 223.5 = 305.5), and its last row sits over the 12-row card (39 + 2 + 264.5 =
        // 305.5; two rows make 326).
        // So each page fits one screen only by leaving one row alone, and must scroll with whole cards.
        private static void SplitsLeaveAtLeastTwoRowsEachSide(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            NativeSettingsRegistry registry = RealRows();
            string problem = null;
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                NativeSettingsPagePlan real = Plan(registry, metrics, out List<List<int>> groups, theme);
                problem = FragmentProblem(real);
                assert(!real.Scrolls && problem == null,
                    $"M1 split fragments ({theme}): the real page fits one screen and every section it splits keeps two rows or more in each column ({ColumnLayout(real, section => registry.SectionAt(groups[section][0]))}): " + problem);
            }

            foreach (int[] page in new[] { OneRowHeadPage, OneRowTailPage })
            {
                NativeSettingsPagePlan plan = NativeSettingsLayout.PlanPage(ToggleSections(page), metrics);
                problem = FragmentProblem(plan);
                assert(plan.Scrolls && Continuations(plan) == 0 && problem == null,
                    $"M1 split fragments: the toggle page {string.Join(", ", page)} fits one screen only by leaving one row alone, so it scrolls with whole cards (scrolls: {plan.Scrolls}; {ColumnLayout(plan, SyntheticSection)}): " + problem);
            }

            // A section taller than a column splits by the same rule. Toggle page 4, 15, 3, 13, 13, 13 rows (100.5,
            // 326, 80, 285 x3): the 15-row section cannot stand whole (326 > 315; 14 rows, 305.5, would) and each
            // 13-row card needs a column of its own, so the 15 rows share two columns with the 4- and 3-row cards. At
            // 285, the shortest height that keeps the 13-row cards whole (one split): 4 rows + 8 of the 15 (100.5 + 2 +
            // 182.5 = 285) | the other 7 + the 3-row card (162 + 2 + 80 = 244) | 13 | 13 | 13 (9 rows with the 4-row
            // card would be 100.5 + 2 + 203 = 305.5 > 285). Packing the viewport-cut cards instead (13 rows, then 2)
            // needs six columns: 4 | 13 | 2 + 3 | 13 | 13 | 13.
            NativeSettingsPagePlan tall = NativeSettingsLayout.PlanPage(ToggleSections(TallSectionPage), metrics);
            problem = FragmentProblem(tall) ?? StackedSectionProblem(tall);
            assert(!tall.Scrolls && tall.ScrollStops.Count == 1 && ColumnsOf(tall, 1) == 2 && problem == null,
                $"M1 split fragments: the toggle page {string.Join(", ", TallSectionPage)} splits its 15-row section once, two rows or more each side, one card per column (scrolls: {tall.Scrolls}; {ColumnLayout(tall, SyntheticSection)}): " + problem);
        }

        // A card that fits the space left in its column is never split. Toggle rows only (n rows: 18.5 + 20.5n;
        // gap 2; five columns of 315). Page 3, 3, 4, 3, 3, 3, 3, 12, 3, 3, 3, 3, 3 rows: the 12-row card (264.5)
        // shares a column with nothing, the five 3-row cards after it need two columns (four make 326) and the seven
        // cards before it three (3+3+4 = 264.5, 3+3+3 = 244, the next 3-row card makes 326), so whole cards need six
        // columns. Splitting the 12-row card 8 + 4 fits five, tallest 264.5: 3+3+4 = 264.5 | 3+3+3 = 244 | 3 + 8
        // rows = 80 + 2 + 182.5 = 264.5 | 4 + 3+3 = 100.5 + 80 + 80 + 4 = 264.5 | 3+3+3 = 244. The 4-row card fits
        // under the first two (80 + 2 + 80 + 2 + 100.5 = 264.5) and stays whole. A planner that splits it anyway
        // (2 + 2: 3+3+2 = 223.5, then 2 + 3+3+3 = 59.5 + 3 x (2 + 80) = 305.5) still fits five columns, at 305.5 with
        // the 12-row card split 10 + 2 (305.5 | 305.5), so it would leave the 4-row card in two columns. The first
        // seven cards alone fit whole.
        private static void CardsThatFitAreNeverSplit(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            NativeSettingsPagePlan plan = NativeSettingsLayout.PlanPage(ToggleSections(WholeCardPage), metrics);
            int fitting = ColumnsOf(plan, 2);
            int split = ColumnsOf(plan, 7);
            assert(!plan.Scrolls && plan.ScrollStops.Count == 1 && fitting == 1 && split == 2 && Near(plan.ContentHeight, 264.5f),
                $"M1 whole cards stay whole: the 4-row card that fits under the first two stays in one column ({fitting}) while the 12-row card splits into two ({split}), one screen (scrolls: {plan.Scrolls}) with the shortest tallest column ({plan.ContentHeight:0.##}, expected 264.5): {ColumnLayout(plan, SyntheticSection)}");

            NativeSettingsPagePlan whole = NativeSettingsLayout.PlanPage(ToggleSections(WholeFitPage), metrics);
            int continuations = Continuations(whole);
            assert(!whole.Scrolls && continuations == 0,
                $"M1 whole cards stay whole: a page whose whole cards fit one screen has no continuation ({continuations}; scrolls: {whole.Scrolls}): {ColumnLayout(whole, SyntheticSection)}");
        }

        // #1684: split packing keeps the order it is given (#1882: the page order GroupBySection applies): sections
        // and their rows run in order across the columns, a continuation picks up at the row after its section's
        // previous column, and columns run top to bottom, then left to right.
        private static void SplitPagesKeepRegistrationOrder(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, RealViewportHeight, StockDropdownWidth);
            NativeSettingsRegistry registry = RealRows();
            NativeSettingsPagePlan real = Plan(registry, metrics, out List<List<int>> groups);
            var realRows = new int[groups.Count];
            for (int section = 0; section < realRows.Length; section++)
                realRows[section] = groups[section].Count;
            string problem = OrderProblem(real, realRows);
            assert(problem == null,
                $"M1 split order: the real page keeps the page order ({ColumnLayout(real, section => registry.SectionAt(groups[section][0]))}): " + problem);

            foreach (int[] page in new[] { WholeCardPage, OneRowHeadPage, OneRowTailPage, WholeFitPage })
            {
                NativeSettingsPagePlan plan = NativeSettingsLayout.PlanPage(ToggleSections(page), metrics);
                problem = OrderProblem(plan, page);
                assert(problem == null,
                    $"M1 split order: the toggle page {string.Join(", ", page)} keeps registration order ({ColumnLayout(plan, SyntheticSection)}): " + problem);
            }
        }

        // #1523 SE: at 1x every built-in and sibling label is painted inside its box: a one-line label's
        // text ends before the box does, a two-line label wraps at the box edge, and no box meets the
        // row's control or slider value. Toggle labels used to run under their toggle.
        private static void EveryRealLabelClearsItsControl(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
            {
                NativeSettingsRegistry registry = RealRows();
                NativeSettingsPagePlan plan = Plan(registry, metrics, out List<List<int>> groups, theme);
                string firstBad = null;
                foreach (NativeSettingsRowPlan row in plan.Rows)
                {
                    string label = registry.ControlAt(groups[row.Section][row.Row]).Label;
                    LayoutBox painted = row.LabelLines == 1
                        ? new LayoutBox(row.Label.XMin, row.Label.YMin, row.Label.XMin + LabelWidth(label), row.Label.YMax)
                        : row.Label;
                    bool clear = row.Label.Contains(painted)
                        && !painted.Overlaps(row.Control)
                        && !(row.HasValue && painted.Overlaps(row.Value));
                    if (!clear && firstBad == null)
                        firstBad = $"'{label}' ({row.Kind}, {row.LabelLines} line(s)): text ends at {painted.XMax:0.#}, box ends at {row.Label.XMax:0.#}, control starts at {row.Control.XMin:0.#}";
                }
                assert(plan.Rows.Count == VisibleRows(registry, theme).Count && firstBad == null,
                    $"SE label clearance ({theme}): every shown built-in and sibling label is painted inside its box, clear of its control and value: " + firstBad);
                string problem = PlanProblem(plan, metrics);
                assert(problem == null, $"SE label clearance ({theme}): the real rows stay stock-size, inside their frames, with no overlap: " + problem);
            }
        }

        // #1523 SE: the slider's handle used to draw 40 units tall (Slider stretches its y anchors, so the
        // 20 sizeDelta.y added to the 20-unit slider), rising over the label line. The plan now carries the
        // drawn extent: for every slider row the handle and fill, at any value, sit a label gap below the
        // row's last label line and above the next row's top, inside the column frame.
        private static void SliderHandleClearsItsLabelAndTheNextRow(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            NativeSettingsRegistry registry = RealRows();
            for (int i = 0; i < 6; i++)
                registry.Register("Sibling", Descriptor("sibling.s." + i, i % 3));
            NativeSettingsPagePlan real = Plan(registry, metrics);
            int sliders = 0;
            foreach (NativeSettingsRowPlan row in real.Rows)
                sliders += row.Kind == HudSettingsControlKind.Slider ? 1 : 0;
            string problem = SliderVisualProblem(real, metrics);
            assert(sliders >= 4 && problem == null,
                $"SE slider handle clearance: all {sliders} real and sibling slider rows draw their handle below the label by the label gap and above the next row: " + problem);

            foreach (float labelWidth in new[] { LabelWidth("Short"), LabelWidth(new string('x', 40)) })
            {
                NativeSettingsPagePlan two = PlanTwo(HudSettingsControlKind.Slider, labelWidth, metrics);
                problem = SliderVisualProblem(two, metrics);
                assert(two.Rows[0].LabelLines == (labelWidth > LabelWidth("Short") ? 2 : 1) && problem == null,
                    $"SE slider handle clearance: a {two.Rows[0].LabelLines}-line slider label keeps the handle clear of it and of the toggle below: " + problem);
            }

            // The check is not vacuous: the old part sizes (sizeDelta.y 20 and 10 under a 20-unit slider,
            // drawn 40 and 30 tall) reach into the label line and past the next row's top.
            NativeSettingsRowPlan sample = real.Rows[0];
            foreach (NativeSettingsRowPlan row in real.Rows)
            {
                if (row.Kind == HudSettingsControlKind.Slider)
                {
                    sample = row;
                    break;
                }
            }
            LayoutBox old = NativeSettingsLayout.SliderVisual(sample.Control,
                NativeSettingsLayout.SliderHandleHeight, NativeSettingsLayout.SliderTrackHeight);
            LayoutBox now = NativeSettingsLayout.SliderVisual(sample.Control);
            assert(Near(old.Height, 40f) && old.Overlaps(sample.Label) && old.YMax > sample.Label.YMin - metrics.LabelGap
                    && Near(now.Height, NativeSettingsLayout.SliderHandleHeight) && !now.Overlaps(sample.Label),
                $"SE slider handle clearance: the old unstretched sizes draw {old.Height:0.#} tall into the label (top {old.YMax:0.#} vs label bottom {sample.Label.YMin:0.#}); the fitted ones draw {now.Height:0.#} clear of it.");
        }

        // Null when every slider row's drawn extent clears its label by the label gap, its value readout,
        // the section header and every later row's boxes, ends at or above the next row's top, and stays
        // inside the column frame; otherwise the first broken rule.
        private static string SliderVisualProblem(NativeSettingsPagePlan plan, NativeSettingsPageMetrics metrics)
        {
            for (int r = 0; r < plan.Rows.Count; r++)
            {
                NativeSettingsRowPlan row = plan.Rows[r];
                if (row.Kind != HudSettingsControlKind.Slider)
                    continue;
                LayoutBox visual = NativeSettingsLayout.SliderVisual(row.Control);
                if (visual.YMax > row.Label.YMin - metrics.LabelGap + SizeTolerance)
                    return $"row {r} handle top {visual.YMax:0.##} is within {metrics.LabelGap:0.#} of the label bottom {row.Label.YMin:0.##}";
                if (visual.Overlaps(row.Label) || visual.Overlaps(row.Value))
                    return $"row {r} handle overlaps its label or value";
                if (!plan.Columns[row.Column].Frame.Contains(visual))
                    return $"row {r} handle extent leaves its column frame";
                if (visual.Overlaps(plan.Columns[row.Column].Header))
                    return $"row {r} handle overlaps its section header";
                for (int other = 0; other < plan.Rows.Count; other++)
                {
                    if (other == r)
                        continue;
                    foreach (LayoutBox box in Boxes(plan.Rows[other]))
                    {
                        if (visual.Overlaps(box))
                            return $"row {r} handle overlaps a box of row {other}";
                    }
                }
                if (r + 1 < plan.Rows.Count && plan.Rows[r + 1].Column == row.Column
                    && visual.YMin < plan.Rows[r + 1].Label.YMax - SizeTolerance)
                    return $"row {r} handle bottom {visual.YMin:0.##} passes the next row's top {plan.Rows[r + 1].Label.YMax:0.##}";
            }
            return null;
        }

        // #1523 SE: no two columns share a header unless the later one is a continuation, and at 1x no
        // Y4NGZUI section is taller than one column (the old Elements section filled three columns all headed
        // ELEMENTS). #1684: a built-in section may still continue when split packing moves its tail to the
        // next column. #1882: against this row's 330-unit column (PageViewportHeight) every built-in section fits on
        // its own, Idle Fade with all nine rows at 305 and Elements with all ten built-in rows at 302.25, inside the real
        // page's 315-unit column too; each theme's page shows nine Elements rows (Vanilla 281.75, Hairline 270.5).
        private static void SectionHeadersAreDistinct(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            var builtIns = new NativeSettingsRegistry();
            NativeHudSettingsBuiltins.Register(builtIns);
            var builtInSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < builtIns.Count; i++)
                builtInSections.Add(builtIns.SectionAt(i));

            NativeSettingsRegistry real = RealRows();
            NativeSettingsPagePlan plan = Plan(real, metrics, out List<List<int>> groups);
            var tooTall = new List<string>();
            foreach (string section in builtInSections)
            {
                var rows = new List<NativeSettingsRowInput>();
                for (int i = 0; i < builtIns.Count; i++)
                {
                    HudSettingsControl control = builtIns.ControlAt(i);
                    if (string.Equals(builtIns.SectionAt(i), section, StringComparison.OrdinalIgnoreCase))
                        rows.Add(new NativeSettingsRowInput(control.Kind, LabelWidth(control.Label), builtIns.Depth(control.Id)));
                }
                NativeSettingsPagePlan alone = NativeSettingsLayout.PlanPage(new IReadOnlyList<NativeSettingsRowInput>[] { rows }, metrics);
                if (Continuations(alone) > 0)
                    tooTall.Add(section);
            }
            assert(tooTall.Count == 0,
                $"SE section headers: at 1x every Y4NGZUI section ({string.Join(", ", builtInSections)}) fits one column on its own (too tall: {string.Join(", ", tooTall)}).");
            assert(HeaderProblem(real, plan, groups) == null,
                "SE section headers: the real rows' columns have distinct headers: " + HeaderProblem(real, plan, groups));

            // A section taller than the viewport continues; each further column says so.
            for (int i = 0; i < 20; i++)
                real.Register("Sibling A", Descriptor("sibling.a." + i, i % 3));
            NativeSettingsPagePlan grown = Plan(real, metrics, out groups);
            int continuations = 0;
            foreach (NativeSettingsColumnPlan column in grown.Columns)
            {
                if (column.IsContinuation)
                    continuations++;
            }
            string grownProblem = HeaderProblem(real, grown, groups);
            assert(continuations >= 1 && grownProblem == null,
                $"SE section headers: a tall sibling section continues ({continuations} continuation column(s)), each headed '<SECTION>{ContinuationSuffix}': " + grownProblem);
        }

        // #1523 SE: the shortened labels, #1684's Contracted card style row, #1523 S3's labels and #1882's new and
        // indented labels each fit one line at 1x under the theme that shows them.
        private static void RelabelledRowsFitOneLine(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            NativeSettingsRegistry registry = RealRows();
            string[] labels =
            {
                "During takeover", "Show clock in facility", "At stations", "Vanilla cursor icon", "Show crosshair",
                "Contract card style", "Control tip style", "Color preset", "Animate pickups and scans",
                "Chat idle opacity", "Reveal tags in a sweep", "Mark creature tags",
                "Hold scan to pin scrap", "Show danger effects", "Hotbar", "Fade HUD when idle", "Idle delay",
                "Resting opacity", "Vitals", "Helmet immersion", "Glass depth", "Fog strength", "Low-health threshold",
            };
            foreach (string label in labels)
            {
                int lines = 0;
                foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
                {
                    NativeSettingsPagePlan plan = Plan(registry, metrics, out List<List<int>> groups, theme);
                    foreach (NativeSettingsRowPlan row in plan.Rows)
                    {
                        if (registry.ControlAt(groups[row.Section][row.Row]).Label == label)
                            lines = Math.Max(lines, row.LabelLines);
                    }
                }
                assert(lines == 1, $"SE relabelled rows: '{label}' plans to one line at 1x (lines: {lines}; 0 = no such row).");
            }
        }

        // #1523 SE: a label wider than its one-line box takes two lines, its row grows by one label line
        // and the next row moves down by exactly that much; a label exactly as wide as its box stays on one.
        private static void LongLabelWrapsAndPushesTheNextRow(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            foreach (HudSettingsControlKind kind in new[] { HudSettingsControlKind.Toggle, HudSettingsControlKind.Slider, HudSettingsControlKind.Dropdown })
            {
                NativeSettingsPagePlan plain = PlanTwo(kind, LabelWidth("Short"), metrics);
                float box = plain.Rows[0].Label.Width;
                NativeSettingsPagePlan fits = PlanTwo(kind, box - SizeTolerance, metrics);
                NativeSettingsPagePlan over = PlanTwo(kind, box + SizeTolerance, metrics);
                NativeSettingsPagePlan wrapped = PlanTwo(kind, LabelWidth("A synthetic sibling label far wider than any box"), metrics);
                NativeSettingsRowPlan wide = wrapped.Rows[0];
                float pushed = plain.Rows[1].Label.YMax - wrapped.Rows[1].Label.YMax;
                assert(plain.Rows[0].LabelLines == 1 && fits.Rows[0].LabelLines == 1 && over.Rows[0].LabelLines == 2 && wide.LabelLines == 2,
                    $"SE label wrap ({kind}): a label within its {box:0.#}-wide box plans one line, one just wider or far wider two (got {plain.Rows[0].LabelLines}/{fits.Rows[0].LabelLines}/{over.Rows[0].LabelLines}/{wide.LabelLines}).");
                assert(Near(wide.Label.Height - plain.Rows[0].Label.Height, metrics.LabelHeight)
                        && Near(pushed, metrics.LabelHeight)
                        && Near(plain.Rows[1].Control.YMax - wrapped.Rows[1].Control.YMax, metrics.LabelHeight),
                    $"SE label wrap ({kind}): the two-line label is one line ({metrics.LabelHeight}) taller and pushes the next row down by it (pushed {pushed:0.##}).");
                assert(Near(wide.Label.Width, box) && !wide.Label.Overlaps(wide.Control) && !(wide.HasValue && wide.Label.Overlaps(wide.Value))
                        && StockSize(wide, metrics) && PlanProblem(wrapped, metrics) == null,
                    $"SE label wrap ({kind}): the wrapped label keeps its box width, clear of a stock-size control: " + PlanProblem(wrapped, metrics));
            }
        }

        // #1882 (S3): a row hanging under a master starts IndentPerDepth in per depth: its label moves right, a
        // toggle keeps its box at the column's right edge, and a dropdown narrows to the room left, centred in it.
        // The label's one-line room shrinks by the indent, so a label that just fits at depth 0 wraps one level down.
        private static void IndentedRowsStartInByDepth(Action<bool, string> assert)
        {
            var metrics = new NativeSettingsPageMetrics(PageContentWidth, PageViewportHeight, StockDropdownWidth);
            float indent = metrics.IndentPerDepth;
            float shortLabel = LabelWidth("Short");
            NativeSettingsPagePlan plan = NativeSettingsLayout.PlanPage(new IReadOnlyList<NativeSettingsRowInput>[]
            {
                new[]
                {
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, shortLabel, 0),
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, shortLabel, 1),
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, shortLabel, 2),
                    new NativeSettingsRowInput(HudSettingsControlKind.Slider, shortLabel, 1),
                    new NativeSettingsRowInput(HudSettingsControlKind.Dropdown, shortLabel, 1),
                    new NativeSettingsRowInput(HudSettingsControlKind.Dropdown, shortLabel, 0),
                },
            }, metrics);
            IReadOnlyList<NativeSettingsRowPlan> rows = plan.Rows;
            float left = rows[0].Label.XMin;
            assert(Near(rows[1].Label.XMin - left, indent) && Near(rows[2].Label.XMin - left, 2f * indent)
                    && Near(rows[3].Label.XMin - left, indent) && Near(rows[4].Label.XMin - left, indent)
                    && Near(rows[5].Label.XMin, left),
                $"#1882 S3 indent: labels start {indent} in per depth (depth 1 at +{rows[1].Label.XMin - left:0.##}, depth 2 at +{rows[2].Label.XMin - left:0.##}).");
            assert(Near(rows[1].Control.XMax, rows[0].Control.XMax) && Near(rows[2].Control.XMax, rows[0].Control.XMax),
                "#1882 S3 indent: an indented toggle keeps its box at the column's right edge.");
            float room = rows[4].Label.Width;
            assert(Near(room, rows[5].Label.Width - indent)
                    && Near(rows[4].Control.Width, Math.Min(metrics.DropdownWidth, room))
                    && Near(rows[4].Control.CenterX, rows[4].Label.CenterX),
                $"#1882 S3 indent: an indented dropdown is {rows[4].Control.Width:0.##} wide in {room:0.##} of room, centred in it.");
            string problem = PlanProblem(plan, metrics);
            assert(problem == null, "#1882 S3 indent: indented rows stay inside their frame, clear of each other: " + problem);

            float justFits = rows[0].Label.Width - 1f;
            NativeSettingsPagePlan wrap = NativeSettingsLayout.PlanPage(new IReadOnlyList<NativeSettingsRowInput>[]
            {
                new[]
                {
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, justFits, 0),
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, justFits, 1),
                },
            }, metrics);
            assert(wrap.Rows[0].LabelLines == 1 && wrap.Rows[1].LabelLines == 2
                    && Near(wrap.Rows[1].Label.Width, wrap.Rows[0].Label.Width - indent),
                $"#1882 S3 indent: a label that just fits at depth 0 wraps at depth 1 (lines {wrap.Rows[0].LabelLines} then {wrap.Rows[1].LabelLines}).");
        }

        // #1523 SE: the reticle row is relabelled after its [Elements] Vanilla Cursor Icon key and stays
        // the key's three-mode dropdown.
        private static void CursorIconRowKeepsItsThreeModes(Action<bool, string> assert)
        {
            var registry = new NativeSettingsRegistry();
            NativeHudSettingsBuiltins.Register(registry);
            HudSettingsControl row = null;
            for (int i = 0; i < registry.Count; i++)
            {
                if (registry.ControlAt(i).Id == "y4ngz.ui.reticle-style")
                    row = registry.ControlAt(i);
            }
            var dropdown = row as HudSettingsDropdown;
            assert(row != null && row.Label == "Vanilla cursor icon" && dropdown != null
                    && string.Join("/", dropdown.Options) == "Hide/Fade/Show",
                $"SE cursor icon row: the reticle-style row reads 'Vanilla cursor icon' and offers Hide, Fade and Show (got '{row?.Label}', {(dropdown != null ? string.Join("/", dropdown.Options) : row?.Kind.ToString())}).");
        }

        // One section: the row under test, then a short toggle below it.
        private static NativeSettingsPagePlan PlanTwo(HudSettingsControlKind kind, float labelWidth, NativeSettingsPageMetrics metrics)
            => NativeSettingsLayout.PlanPage(new IReadOnlyList<NativeSettingsRowInput>[]
            {
                new[]
                {
                    new NativeSettingsRowInput(kind, labelWidth),
                    new NativeSettingsRowInput(HudSettingsControlKind.Toggle, LabelWidth("Short")),
                },
            }, metrics);

        // One section per entry, that many short-labelled toggles each.
        private static IReadOnlyList<IReadOnlyList<NativeSettingsRowInput>> ToggleSections(int[] rowCounts)
        {
            var sections = new IReadOnlyList<NativeSettingsRowInput>[rowCounts.Length];
            for (int section = 0; section < rowCounts.Length; section++)
            {
                var rows = new NativeSettingsRowInput[rowCounts[section]];
                for (int row = 0; row < rows.Length; row++)
                    rows[row] = new NativeSettingsRowInput(HudSettingsControlKind.Toggle, LabelWidth("Short"));
                sections[section] = rows;
            }
            return sections;
        }

        private static string SyntheticSection(int section) => "S" + section;

        private static int Continuations(NativeSettingsPagePlan plan)
        {
            int count = 0;
            foreach (NativeSettingsColumnPlan column in plan.Columns)
                count += column.IsContinuation ? 1 : 0;
            return count;
        }

        private static int ColumnsOf(NativeSettingsPagePlan plan, int section)
        {
            int count = 0;
            foreach (NativeSettingsColumnPlan column in plan.Columns)
                count += column.Section == section ? 1 : 0;
            return count;
        }

        // The plan's columns in order as 'HEADER(rows)', joined by ' | '.
        private static string ColumnLayout(NativeSettingsPagePlan plan, Func<int, string> sectionName)
        {
            var rows = new int[plan.Columns.Count];
            foreach (NativeSettingsRowPlan row in plan.Rows)
                rows[row.Column]++;
            var parts = new string[plan.Columns.Count];
            for (int c = 0; c < parts.Length; c++)
            {
                NativeSettingsColumnPlan column = plan.Columns[c];
                parts[c] = $"{NativeSettingsLayout.ColumnHeader(sectionName(column.Section), column.IsContinuation)}({rows[c]})";
            }
            return string.Join(" | ", parts);
        }

        // Null when every section that spans more than one column keeps at least two rows in each of them;
        // otherwise the first offender.
        private static string FragmentProblem(NativeSettingsPagePlan plan)
        {
            var rows = new int[plan.Columns.Count];
            foreach (NativeSettingsRowPlan row in plan.Rows)
                rows[row.Column]++;
            for (int c = 0; c < rows.Length; c++)
            {
                NativeSettingsColumnPlan column = plan.Columns[c];
                if (ColumnsOf(plan, column.Section) > 1 && rows[c] < 2)
                    return $"column {c} of section {column.Section}{(column.IsContinuation ? " (continuation)" : "")} holds {rows[c]} row(s)";
            }
            return null;
        }

        // Null when no column holds two cards of one section; otherwise the first offender.
        private static string StackedSectionProblem(NativeSettingsPagePlan plan)
        {
            for (int c = 1; c < plan.Columns.Count; c++)
            {
                for (int earlier = 0; earlier < c; earlier++)
                {
                    if (plan.Columns[earlier].Section == plan.Columns[c].Section
                        && Near(plan.Columns[earlier].Frame.XMin, plan.Columns[c].Frame.XMin))
                        return $"cards {earlier} and {c} of section {plan.Columns[c].Section} share a column";
                }
            }
            return null;
        }

        // Null when the plan keeps registration order: rows run section by section, each section's rows 0..n-1
        // in order; each column holds a contiguous run of one section; a continuation column starts at the row
        // after its section's previous column; columns run top to bottom, then left to right (a scrolling page's
        // next page starts below every earlier frame). Otherwise the first broken rule.
        private static string OrderProblem(NativeSettingsPagePlan plan, IReadOnlyList<int> sectionRows)
        {
            if (plan.Rows.Count == 0)
                return "the plan has no rows";
            for (int r = 0; r < plan.Rows.Count; r++)
            {
                NativeSettingsRowPlan row = plan.Rows[r];
                NativeSettingsColumnPlan column = plan.Columns[row.Column];
                if (column.Section != row.Section)
                    return $"row {row.Section}/{row.Row} sits in column {row.Column} of section {column.Section}";
                if (r == 0)
                {
                    if (row.Section != 0 || row.Row != 0 || row.Column != 0 || column.IsContinuation)
                        return $"the first row is {row.Section}/{row.Row} in column {row.Column}";
                    continue;
                }
                NativeSettingsRowPlan previous = plan.Rows[r - 1];
                bool sameSection = row.Section == previous.Section;
                bool follows = sameSection
                    ? row.Row == previous.Row + 1
                    : row.Section == previous.Section + 1 && row.Row == 0 && previous.Row == sectionRows[previous.Section] - 1;
                if (!follows)
                    return $"row {row.Section}/{row.Row} follows {previous.Section}/{previous.Row}";
                if (row.Column == previous.Column)
                    continue;
                if (row.Column != previous.Column + 1)
                    return $"row {row.Section}/{row.Row} jumps from column {previous.Column} to {row.Column}";
                if (column.IsContinuation != sameSection)
                    return $"column {row.Column} starts at row {row.Section}/{row.Row} but is {(column.IsContinuation ? "" : "not ")}a continuation";
            }
            NativeSettingsRowPlan last = plan.Rows[plan.Rows.Count - 1];
            if (last.Section != sectionRows.Count - 1 || last.Row != sectionRows[last.Section] - 1 || last.Column != plan.Columns.Count - 1)
                return $"the last row is {last.Section}/{last.Row} in column {last.Column} of {plan.Columns.Count}";

            for (int c = 1; c < plan.Columns.Count; c++)
            {
                LayoutBox frame = plan.Columns[c].Frame;
                LayoutBox previous = plan.Columns[c - 1].Frame;
                if (Near(frame.XMin, previous.XMin))
                {
                    if (frame.YMax > previous.YMin + SizeTolerance)
                        return $"column {c} is not below column {c - 1} in the same column";
                }
                else if (frame.XMin < previous.XMin)
                {
                    if (!plan.Scrolls)
                        return $"column {c} moves left on a one-screen page";
                    for (int earlier = 0; earlier < c; earlier++)
                    {
                        if (frame.YMax > plan.Columns[earlier].Frame.YMin + SizeTolerance)
                            return $"column {c} starts a new page above column {earlier}";
                    }
                }
            }
            return null;
        }

        // Null when every column after a section's first is marked a continuation and headed
        // '<SECTION> (CONT.)', and no two columns share a header except a continuation; otherwise the
        // first broken rule.
        private static string HeaderProblem(NativeSettingsRegistry registry, NativeSettingsPagePlan plan, List<List<int>> groups)
        {
            var headers = new string[plan.Columns.Count];
            var seen = new HashSet<int>();
            for (int c = 0; c < headers.Length; c++)
            {
                NativeSettingsColumnPlan column = plan.Columns[c];
                string section = registry.SectionAt(groups[column.Section][0]);
                if (column.IsContinuation != !seen.Add(column.Section))
                    return $"column {c} of '{section}' is {(column.IsContinuation ? "" : "not ")}marked a continuation";
                headers[c] = NativeSettingsLayout.ColumnHeader(section, column.IsContinuation);
                string expected = column.IsContinuation ? section.ToUpperInvariant() + ContinuationSuffix : section.ToUpperInvariant();
                if (headers[c] != expected)
                    return $"column {c} of '{section}' is headed '{headers[c]}', not '{expected}'";
                for (int earlier = 0; earlier < c; earlier++)
                {
                    if (headers[earlier] == headers[c] && !headers[c].EndsWith(ContinuationSuffix, StringComparison.Ordinal))
                        return $"columns {earlier} and {c} are both headed '{headers[c]}'";
                }
            }
            return null;
        }

        // The built-in rows and the sibling plugins' real rows. The siblings compile against their own
        // plugins, so their rows are mirrored (SettingsPage.RegisterSiblings) from Contracted ContractHudSettingsRows
        // and Y4NGZMonitorTakeover TakeoverHudSettingsRows.
        private static NativeSettingsRegistry RealRows(bool contracted = true, bool takeover = true)
        {
            var registry = new NativeSettingsRegistry();
            NativeHudSettingsBuiltins.Register(registry);
            SettingsPage.RegisterSiblings(registry, contracted, takeover);
            return registry;
        }

        // The page as a player stages <paramref name="theme"/>. Immersive is offered by a stub package with Helmet
        // immersion and Show visor saved on, so only the case's own inputs (ImmersiveVisor loaded) take its frame away;
        // Dispose withdraws the package and puts both entries back. Vanilla and Hairline stage as they are.
        private sealed class StagedTheme : IDisposable
        {
            private readonly StubThemePackage _immersive;
            private readonly bool _immersionWasOff;
            private readonly bool _showVisorWasOff;

            internal StagedTheme(HudTheme theme)
            {
                if (theme != HudTheme.Immersive)
                    return;
                _immersive = TestThemePackages.InstallImmersive();
                _immersionWasOff = TurnOn(HelmetSettings.ImmersionEntry);
                _showVisorWasOff = TurnOn(VisorSettings.ShowVisor);
            }

            public void Dispose()
            {
                if (_immersive == null)
                    return;
                if (_immersionWasOff)
                    HelmetSettings.ImmersionEntry.Value = false;
                if (_showVisorWasOff)
                    VisorSettings.ShowVisor.Value = false;
                HudThemePackages.Unregister(_immersive);
            }

            private static bool TurnOn(ConfigEntry<bool> entry)
            {
                if (entry == null || entry.Value)
                    return false;
                entry.Value = true;
                return true;
            }
        }

        // Width of a label at the page's text scale.
        private static float LabelWidth(string label) => label.Length * LabelAdvance * NativeSettingsPageMetrics.TextScale;

        private static void SettingsRootComesFromPanelReferences(Action<bool, string> assert)
        {
            // LC v81 level2 (MainMenu): MenuManager sits beside the settings subtree, not above it.
            var canvas = new Node("Canvas", null);
            var manager = new Node("MenuManager", canvas);
            var container = new Node("MenuContainer", canvas);
            var settings = new Node("SettingsPanel", container);
            var keybinds = new Node("KeybindsPanel", settings);
            var confirm = new Node("PleaseConfirmChangesPanel", settings);
            new Node("FramerateCap", settings);
            Func<Node, Node> parentOf = node => node.Parent;

            Node root = NativeSettingsLayout.ResolveSettingsRoot(manager, null, keybinds, confirm, parentOf);
            assert(root == settings && root.HasChild("FramerateCap"),
                $"F1 main-menu scope: MenuManager's KeybindsPanel reference resolves to the SettingsPanel that holds FramerateCap (got '{root?.Name}').");
            assert(!ReferenceEquals(root, manager),
                "F1 main-menu scope: the settings root is never the MenuManager itself.");
            assert(NativeSettingsLayout.ResolveSettingsRoot(manager, null, null, confirm, parentOf) == settings,
                "F1 main-menu scope: with no KeybindsPanel reference the confirm-changes panel's parent is the root.");

            var quickMenu = new Node("QuickMenu", canvas);
            var quickSettings = new Node("SettingsPanel", quickMenu);
            assert(NativeSettingsLayout.ResolveSettingsRoot(quickMenu, quickSettings, new Node("KeybindsPanel", quickSettings), null, parentOf) == quickSettings,
                "F1 main-menu scope: the pause menu's settingsPanel field is the root.");

            var managerChild = new Node("KeybindsPanel", manager);
            assert(NativeSettingsLayout.ResolveSettingsRoot(manager, null, managerChild, null, parentOf) == null,
                "F1 main-menu scope: a panel parented to the manager does not make the manager the root.");
            assert(NativeSettingsLayout.ResolveSettingsRoot(manager, null, null, null, parentOf) == null,
                "F1 main-menu scope: the init scene's MenuManager (all panel fields null) resolves to no root, so nothing injects.");
        }

        private static void HudRowDrawsUnderStockPanels(Action<bool, string> assert)
        {
            const string entry = "Entry";
            // SetSiblingIndex: remove, then insert at the index (-1 leaves the entry in place).
            Func<List<string>, int, List<string>> order = (children, index) =>
            {
                if (index >= 0)
                {
                    children.Remove(entry);
                    children.Insert(index, entry);
                }
                return children;
            };

            var vanilla = new List<string> { "Image", "Headers", "KeybindingsButton", "KeybindsPanel", "PleaseConfirmChangesSettingsPanel", entry };
            order(vanilla, NativeSettingsLayout.EntrySiblingIndex(vanilla.IndexOf(entry), vanilla.IndexOf("KeybindingsButton"),
                vanilla.IndexOf("Image"), vanilla.IndexOf("KeybindsPanel"), vanilla.IndexOf("PleaseConfirmChangesSettingsPanel")));
            int at = vanilla.IndexOf(entry);
            assert(at == vanilla.IndexOf("KeybindsPanel") - 1 && at > vanilla.IndexOf("Headers") && at > vanilla.IndexOf("KeybindingsButton"),
                $"HUD row order: an appended entry ends right before KeybindsPanel and after Headers and KeybindingsButton (got {string.Join(",", vanilla)}).");

            var keybindsFirst = new List<string> { "KeybindsPanel", "Image", "KeybindingsButton", "PleaseConfirmChangesSettingsPanel", entry };
            order(keybindsFirst, NativeSettingsLayout.EntrySiblingIndex(keybindsFirst.IndexOf(entry), keybindsFirst.IndexOf("KeybindingsButton"),
                keybindsFirst.IndexOf("Image"), keybindsFirst.IndexOf("KeybindsPanel"), keybindsFirst.IndexOf("PleaseConfirmChangesSettingsPanel")));
            assert(keybindsFirst.IndexOf(entry) < keybindsFirst.IndexOf("KeybindsPanel")
                    && keybindsFirst.IndexOf(entry) < keybindsFirst.IndexOf("PleaseConfirmChangesSettingsPanel"),
                $"HUD row order: a KeybindsPanel ahead of the frame holder still ends with the entry before it and before the confirm panel (got {string.Join(",", keybindsFirst)}).");

            assert(NativeSettingsLayout.EntrySiblingIndex(5, -1, -1, -1, -1) == -1,
                "HUD row order: with no anchors the entry stays where it is.");
        }

        private static NativeSettingsPagePlan Plan(NativeSettingsRegistry registry, NativeSettingsPageMetrics metrics,
            HudTheme theme = HudTheme.Hairline)
            => Plan(registry, metrics, out _, theme);

        // The registry indices of the rows the page lays out while <paramref name="theme"/> is staged, as the production
        // Layout asks the registry: a row limited to other themes, or unavailable under the case's
        // SettingsAvailabilityScope (#1882 S4), takes no slot.
        private static List<int> VisibleRows(NativeSettingsRegistry registry, HudTheme theme)
        {
            int index = NativeSettingsRegistry.IndexOfTheme(HudThemePackages.Available, theme);
            if (!registry.SetDropdown(NativeSettingsRegistry.ThemeId, index))
                throw new InvalidOperationException($"the {theme} theme cannot be staged (offered themes: {string.Join(", ", HudThemePackages.Available)}).");
            var shown = new List<int>();
            for (int i = 0; i < registry.Count; i++)
            {
                if (registry.IsVisible(registry.ControlAt(i).Id))
                    shown.Add(i);
            }
            return shown;
        }

        // The shown rows grouped and ordered as the page groups them (#1882 S1: the page order, groups hold registry
        // indices), each label's width estimated at the 1x advance and each row at its master depth. Hairline by
        // default: every section has a row then; Vanilla hides the Scan section, Hairline the color preset and the
        // control tip style.
        private static NativeSettingsPagePlan Plan(NativeSettingsRegistry registry, NativeSettingsPageMetrics metrics,
            out List<List<int>> groups, HudTheme theme = HudTheme.Hairline)
        {
            List<int> shown = VisibleRows(registry, theme);
            var sections = new string[shown.Count];
            var ids = new string[shown.Count];
            for (int i = 0; i < sections.Length; i++)
            {
                sections[i] = registry.SectionAt(shown[i]);
                ids[i] = registry.ControlAt(shown[i]).Id;
            }
            groups = new List<List<int>>();
            var inputs = new List<IReadOnlyList<NativeSettingsRowInput>>();
            foreach (List<int> group in NativeSettingsLayout.GroupBySection(sections, ids))
            {
                var rows = new List<int>(group.Count);
                var sectionInputs = new NativeSettingsRowInput[group.Count];
                for (int i = 0; i < group.Count; i++)
                {
                    rows.Add(shown[group[i]]);
                    HudSettingsControl control = registry.ControlAt(shown[group[i]]);
                    sectionInputs[i] = new NativeSettingsRowInput(control.Kind, LabelWidth(control.Label), registry.Depth(control.Id));
                }
                groups.Add(rows);
                inputs.Add(sectionInputs);
            }
            return NativeSettingsLayout.PlanPage(inputs, metrics);
        }

        private static HudSettingsControl Descriptor(string id, int kind)
        {
            switch (kind)
            {
                case 0:
                    return new HudSettingsToggle(id, "Toggle " + id, "Sibling toggle.", true, () => true, _ => { });
                case 1:
                    return new HudSettingsSlider(id, "Slider " + id, "Sibling slider.", 0f, 1f, 0f, 0.5f, () => 0.5f, _ => { });
                default:
                    return new HudSettingsDropdown(id, "Dropdown " + id, "Sibling dropdown.",
                        new[] { "One", "Two" }, 0, () => 0, _ => { });
            }
        }

        // Null when the plan is sound; otherwise the first broken rule.
        private static string PlanProblem(NativeSettingsPagePlan plan, NativeSettingsPageMetrics metrics)
        {
            for (int c = 0; c < plan.Columns.Count; c++)
            {
                LayoutBox frame = plan.Columns[c].Frame;
                if (frame.XMin < 0f || frame.XMax > plan.ContentWidth + SizeTolerance
                    || frame.YMax > 0f || frame.YMin < -plan.ContentHeight - SizeTolerance)
                {
                    return $"column {c} frame outside the content";
                }
                if (frame.Height > metrics.ViewportHeight + SizeTolerance)
                    return $"column {c} is taller than the viewport";
                if (!frame.Contains(plan.Columns[c].Header))
                    return $"column {c} header outside its frame";
                for (int other = c + 1; other < plan.Columns.Count; other++)
                {
                    if (frame.Overlaps(plan.Columns[other].Frame))
                        return $"columns {c} and {other} overlap";
                }
            }

            for (int r = 0; r < plan.Rows.Count; r++)
            {
                NativeSettingsRowPlan row = plan.Rows[r];
                LayoutBox frame = plan.Columns[row.Column].Frame;
                if (plan.Columns[row.Column].Section != row.Section)
                    return $"row {r} sits in another section's column";
                if (!StockSize(row, metrics))
                    return $"row {r} ({row.Kind}) control is {row.Control.Width:0.#}x{row.Control.Height:0.#}, not the planned size";
                if (row.Control.Height < MinHitHeight - SizeTolerance)
                    return $"row {r} ({row.Kind}) control is only {row.Control.Height:0.#} tall";
                foreach (LayoutBox box in Boxes(row))
                {
                    if (!frame.Contains(box))
                        return $"row {r} box outside its frame";
                }
                if (row.Label.Overlaps(row.Control) || (row.HasValue && (row.Value.Overlaps(row.Label) || row.Value.Overlaps(row.Control))))
                    return $"row {r} label, value and control overlap";
                if (plan.Columns[row.Column].Header.Overlaps(row.Label) || plan.Columns[row.Column].Header.Overlaps(row.Control))
                    return $"row {r} overlaps its section header";
                for (int other = r + 1; other < plan.Rows.Count; other++)
                {
                    foreach (LayoutBox mine in Boxes(row))
                    {
                        foreach (LayoutBox theirs in Boxes(plan.Rows[other]))
                        {
                            if (mine.Overlaps(theirs))
                                return $"rows {r} and {other} overlap";
                        }
                    }
                }
            }
            return null;
        }

        // The stock control size, or the room a row leaves when it is narrower than the stock control: #1882 (S3)
        // an indented dropdown or slider narrows to its row's width (a toggle never does).
        private static bool StockSize(NativeSettingsRowPlan row, NativeSettingsPageMetrics metrics)
        {
            switch (row.Kind)
            {
                case HudSettingsControlKind.Toggle:
                    return Near(row.Control.Width, metrics.ToggleBoxSize) && Near(row.Control.Height, metrics.ToggleBoxSize);
                case HudSettingsControlKind.Slider:
                    float sliderRoom = row.Value.XMax - row.Label.XMin - NativeSettingsLayout.SliderHandleWidth;
                    return Near(row.Control.Width, Math.Min(metrics.SliderWidth, sliderRoom)) && Near(row.Control.Height, metrics.SliderHeight);
                default:
                    return Near(row.Control.Width, Math.Min(metrics.DropdownWidth, row.Label.Width)) && Near(row.Control.Height, metrics.DropdownHeight);
            }
        }

        private static IEnumerable<LayoutBox> Boxes(NativeSettingsRowPlan row)
        {
            yield return row.Label;
            yield return row.Control;
            if (row.HasValue)
                yield return row.Value;
        }

        private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < SizeTolerance;

        private sealed class Node
        {
            internal Node(string name, Node parent)
            {
                Name = name;
                Parent = parent;
                parent?.Children.Add(this);
            }

            internal string Name { get; }
            internal Node Parent { get; }
            internal List<Node> Children { get; } = new List<Node>();

            internal bool HasChild(string name) => Children.Exists(child => child.Name == name);
        }
    }
}
