using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// An axis-aligned box in a menu's local units, y up. #1523 F1: Unity-free so
    /// <c>tests/GlobalUiToggleRegression</c> runs the same geometry as the settings menu.
    /// </summary>
    internal readonly struct LayoutBox
    {
        internal readonly float XMin;
        internal readonly float YMin;
        internal readonly float XMax;
        internal readonly float YMax;

        internal LayoutBox(float xMin, float yMin, float xMax, float yMax)
        {
            XMin = xMin;
            YMin = yMin;
            XMax = xMax;
            YMax = yMax;
        }

        internal static LayoutBox FromTopLeft(float left, float top, float width, float height)
            => new LayoutBox(left, top - height, left + width, top);

        internal float Width => XMax - XMin;
        internal float Height => YMax - YMin;
        internal float CenterX => (XMin + XMax) * 0.5f;
        internal float CenterY => (YMin + YMax) * 0.5f;

        /// <summary>Strict: boxes that only share an edge do not overlap.</summary>
        internal bool Overlaps(LayoutBox other)
            => XMin < other.XMax && other.XMin < XMax && YMin < other.YMax && other.YMin < YMax;

        internal LayoutBox Inflate(float amount)
            => new LayoutBox(XMin - amount, YMin - amount, XMax + amount, YMax + amount);

        internal LayoutBox Offset(float dx, float dy)
            => new LayoutBox(XMin + dx, YMin + dy, XMax + dx, YMax + dy);

        /// <summary>Inclusive: a box contains itself.</summary>
        internal bool Contains(LayoutBox other)
            => other.XMin >= XMin && other.XMax <= XMax && other.YMin >= YMin && other.YMax <= YMax;

        internal LayoutBox Union(LayoutBox other)
            => new LayoutBox(
                Math.Min(XMin, other.XMin),
                Math.Min(YMin, other.YMin),
                Math.Max(XMax, other.XMax),
                Math.Max(YMax, other.YMax));
    }

    /// <summary>
    /// Compact row geometry for the HUD settings page, in settings-panel units: stock control sizes
    /// (hit rects stay at least 20 tall) with text at <see cref="TextScale"/> of the stock templates,
    /// so every row fits one screen. The stock numbers are the LC v81 SettingsPanel controls
    /// (offline UnityPy read, #1523 F1, M1).
    /// </summary>
    internal readonly struct NativeSettingsPageMetrics
    {
        /// <summary>Label, value, header and dropdown-caption font size against the stock templates.</summary>
        internal const float TextScale = 0.75f;

        internal readonly float ContentWidth;
        internal readonly float ViewportHeight;
        /// <summary>The cloned stock dropdown's face width, scaled by <see cref="TextScale"/>.</summary>
        internal readonly float DropdownWidth;

        /// <summary>Narrowest column; the column count is as many of these (plus gaps) as fit the width.</summary>
        internal readonly float MinColumnWidth;
        internal readonly float ColumnGap;
        /// <summary>Vertical gap between cards stacked in one column.</summary>
        internal readonly float CardGap;
        /// <summary>Scroll mode only: gap between one page's lowest frame and the next page.</summary>
        internal readonly float PageGap;
        internal readonly float FrameInset;
        internal readonly float FrameBottomPadding;
        /// <summary>Header centre below the frame top, and the header height.</summary>
        internal readonly float HeaderBelowFrameTop;
        internal readonly float HeaderHeight;
        /// <summary>First row's top below the frame top.</summary>
        internal readonly float RowsBelowFrameTop;
        /// <summary>One label line; a wrapped label adds one per extra line.</summary>
        internal readonly float LabelHeight;
        /// <summary>Label to toggle box and label to value horizontally, and label bottom to slider top.</summary>
        internal readonly float LabelGap;
        /// <summary>After a row's tallest part, before the next row.</summary>
        internal readonly float RowGap;
        /// <summary>Label bottom to dropdown top.</summary>
        internal readonly float DropdownLabelGap;
        /// <summary>
        /// #1882: the dropdown face sits at the 20-unit hit-rect floor (stock 30). Its caption (stock 14, at
        /// <see cref="TextScale"/> 10.5) keeps the template's Overflow mode, so it draws whole inside the face.
        /// </summary>
        internal readonly float DropdownHeight;
        internal readonly float ToggleBoxSize;
        internal readonly float SliderWidth;
        /// <summary>The slider's full drawn height (the handle is its tallest part).</summary>
        internal readonly float SliderHeight;
        internal readonly float ValueWidth;
        /// <summary>Stock KeybindsPanel vertical scrollbar width, and its gap to the content.</summary>
        internal readonly float ScrollbarWidth;
        internal readonly float ScrollbarGap;
        /// <summary>#1882 (S3): how far a row's label and control move right per master above it.</summary>
        internal readonly float IndentPerDepth;

        /// <param name="contentWidth">Width of the page's scroll content.</param>
        /// <param name="viewportHeight">Visible height of the page's scroll viewport.</param>
        /// <param name="dropdownWidth">The cloned stock dropdown's width (FramerateCap: 192.6).</param>
        internal NativeSettingsPageMetrics(float contentWidth, float viewportHeight, float dropdownWidth)
        {
            ContentWidth = contentWidth;
            ViewportHeight = viewportHeight;
            DropdownWidth = dropdownWidth * TextScale;
            MinColumnWidth = 150f;
            ColumnGap = 5f;
            CardGap = 2f;
            PageGap = 12f;
            FrameInset = 4f;
            FrameBottomPadding = 0.5f;
            HeaderBelowFrameTop = 10f;
            HeaderHeight = 17f * TextScale;
            RowsBelowFrameTop = 18f;
            LabelHeight = 15f * TextScale;
            LabelGap = 4f;
            RowGap = 0.5f;
            DropdownLabelGap = 0f;
            DropdownHeight = 20f;
            ToggleBoxSize = 20f;
            SliderWidth = 160f * TextScale;
            SliderHeight = NativeSettingsLayout.SliderHandleHeight;
            ValueWidth = 30f;
            ScrollbarWidth = 8.669f;
            ScrollbarGap = 3f;
            IndentPerDepth = 9f;
        }

        /// <summary>Row slot heights, row gap included, for a one-line label.</summary>
        internal float TogglePitch => Math.Max(ToggleBoxSize, LabelHeight) + RowGap;
        internal float SliderPitch => LabelHeight + LabelGap + SliderHeight + RowGap;
        internal float DropdownPitch => LabelHeight + DropdownLabelGap + DropdownHeight + RowGap;

        /// <summary>How many columns of at least <see cref="MinColumnWidth"/> fit <paramref name="width"/>; at least one.</summary>
        internal int ColumnsFor(float width)
            => Math.Max(1, (int)Math.Floor((width + ColumnGap) / (MinColumnWidth + ColumnGap)));
    }

    /// <summary>
    /// One row for <see cref="NativeSettingsLayout.PlanPage"/>: its control kind, its label's
    /// measured one-line width in page-content units, and how many masters it hangs under.
    /// </summary>
    internal readonly struct NativeSettingsRowInput
    {
        internal readonly HudSettingsControlKind Kind;
        internal readonly float LabelWidth;
        /// <summary>#1882 (S3): the row's label and control start this many indents in from the column's left.</summary>
        internal readonly int Depth;

        internal NativeSettingsRowInput(HudSettingsControlKind kind, float labelWidth, int depth = 0)
        {
            Kind = kind;
            LabelWidth = labelWidth;
            Depth = Math.Max(0, depth);
        }
    }

    /// <summary>One stock-style boxed column: a section, or the continuation of a tall one.</summary>
    internal readonly struct NativeSettingsColumnPlan
    {
        internal readonly int Section;
        /// <summary>True when an earlier column holds the section's first rows.</summary>
        internal readonly bool IsContinuation;
        internal readonly LayoutBox Frame;
        internal readonly LayoutBox Header;

        internal NativeSettingsColumnPlan(int section, bool isContinuation, LayoutBox frame, LayoutBox header)
        {
            Section = section;
            IsContinuation = isContinuation;
            Frame = frame;
            Header = header;
        }
    }

    internal readonly struct NativeSettingsRowPlan
    {
        internal readonly int Section;
        /// <summary>The row's index within its section.</summary>
        internal readonly int Row;
        /// <summary>Index into <see cref="NativeSettingsPagePlan.Columns"/>.</summary>
        internal readonly int Column;
        internal readonly HudSettingsControlKind Kind;
        /// <summary>The label's box, beside or above the control and never sharing its space.</summary>
        internal readonly LayoutBox Label;
        /// <summary>1, or 2 when the measured label is wider than its one-line box.</summary>
        internal readonly int LabelLines;
        internal readonly LayoutBox Control;
        /// <summary>The slider value readout; empty for other kinds.</summary>
        internal readonly LayoutBox Value;

        internal NativeSettingsRowPlan(int section, int row, int column, HudSettingsControlKind kind,
            LayoutBox label, int labelLines, LayoutBox control, LayoutBox value)
        {
            Section = section;
            Row = row;
            Column = column;
            Kind = kind;
            Label = label;
            LabelLines = labelLines;
            Control = control;
            Value = value;
        }

        internal bool HasValue => Kind == HudSettingsControlKind.Slider;
    }

    /// <summary>
    /// Page-content coordinates: x from 0 at the content's left edge, y from 0 at its top edge
    /// downward (negative), so a box maps onto a top-left-anchored child directly.
    /// </summary>
    internal sealed class NativeSettingsPagePlan
    {
        internal NativeSettingsPagePlan(IReadOnlyList<NativeSettingsColumnPlan> columns,
            IReadOnlyList<NativeSettingsRowPlan> rows, float contentWidth, float contentHeight,
            float viewportHeight, int columnCount, IReadOnlyList<float> scrollStops)
        {
            Columns = columns;
            Rows = rows;
            ContentWidth = contentWidth;
            ContentHeight = contentHeight;
            Scrolls = contentHeight > viewportHeight;
            ColumnCount = columnCount;
            ScrollStops = scrollStops;
        }

        internal IReadOnlyList<NativeSettingsColumnPlan> Columns { get; }
        /// <summary>Rows in section order, then page order within a section (<see cref="NativeSettingsLayout.GroupBySection"/>).</summary>
        internal IReadOnlyList<NativeSettingsRowPlan> Rows { get; }
        /// <summary>The content width the plan used: the page width, less the scrollbar when the page scrolls.</summary>
        internal float ContentWidth { get; }
        internal float ContentHeight { get; }
        internal bool Scrolls { get; }
        /// <summary>Columns per page at <see cref="ContentWidth"/>.</summary>
        internal int ColumnCount { get; }
        /// <summary>
        /// Content offsets (positive down, ascending, first 0) where the viewport top may rest: each is a
        /// page top, so a viewport top there never cuts a row.
        /// </summary>
        internal IReadOnlyList<float> ScrollStops { get; }
    }

    /// <summary>
    /// #1523 W7: the "&gt; HUD settings" row as the last row of a vanilla settings box, in settings-root
    /// units: the entry's rect, the box frame grown down to hold it, and how far its bottom moved
    /// (<see cref="Growth"/>); the block under the box moves down by the same amount.
    /// </summary>
    internal readonly struct NativeSettingsEntryPlan
    {
        internal readonly LayoutBox Entry;
        internal readonly LayoutBox Frame;
        internal readonly float Growth;

        internal NativeSettingsEntryPlan(LayoutBox entry, LayoutBox frame, float growth)
        {
            Entry = entry;
            Frame = frame;
            Growth = growth;
        }
    }

    internal static class NativeSettingsLayout
    {
        /// <summary>Stock <c>Slider/Background</c> height; the fill draws this tall.</summary>
        internal const float SliderTrackHeight = 10f;
        /// <summary>The handle keeps S1's bar shape: this wide and the slider's full height.</summary>
        internal const float SliderHandleWidth = 10f;
        internal const float SliderHandleHeight = 20f;

        /// <summary>
        /// The <c>sizeDelta.y</c> that makes a part draw <paramref name="drawnHeight"/> tall under a slider
        /// <paramref name="parentHeight"/> tall. <c>UnityEngine.UI.Slider.UpdateVisuals</c> rewrites the fill's
        /// and the handle's anchors to stretch over the slider's full height (y 0 to 1), so <c>sizeDelta.y</c>
        /// is added to the parent's height: a handle left at <c>sizeDelta.y = 20</c> under a 20-tall slider
        /// draws 40 tall, and its top rose into the label line.
        /// </summary>
        internal static float StretchedSizeDeltaY(float drawnHeight, float parentHeight) => drawnHeight - parentHeight;

        /// <summary>The height a part with stretched y anchors draws: the parent's height plus <c>sizeDelta.y</c>.</summary>
        internal static float StretchedHeight(float parentHeight, float sizeDeltaY) => parentHeight + sizeDeltaY;

        /// <summary>
        /// The root-child index for the HUD settings entry: after the root children holding its template
        /// button and its box frame (so it draws over its box) and before the stock keybinds and confirm
        /// panels (so those screens cover it and take its clicks). Every argument is a root-child sibling
        /// index, -1 when absent; returns the index for <c>SetSiblingIndex</c>, or -1 to leave the entry in place.
        /// </summary>
        internal static int EntrySiblingIndex(int entry, int template, int frame, int keybinds, int confirm)
        {
            int after = Math.Max(IndexAfter(template, entry), IndexAfter(frame, entry));
            int before = Math.Min(IndexBefore(keybinds, entry), IndexBefore(confirm, entry));
            int index = after >= 0 ? Math.Min(after, before) : before;
            return index == int.MaxValue ? -1 : index;
        }

        private static int IndexAfter(int anchor, int entry)
            => anchor < 0 ? -1 : (entry < anchor ? anchor : anchor + 1);

        private static int IndexBefore(int anchor, int entry)
            => anchor < 0 ? int.MaxValue : (entry < anchor ? anchor - 1 : anchor);

        /// <summary>
        /// What a slider's parts draw for a planned control box, handle included, at any value: the handle
        /// reaches half its width past each end of the track, and the taller of the handle and the fill sets
        /// the vertical extent, centred on the control.
        /// </summary>
        internal static LayoutBox SliderVisual(LayoutBox control)
            => SliderVisual(control, StretchedSizeDeltaY(SliderHandleHeight, control.Height),
                StretchedSizeDeltaY(SliderTrackHeight, control.Height));

        /// <summary>The same extent for explicit part <c>sizeDelta.y</c> values (the old, unstretched ones for a regression proof).</summary>
        internal static LayoutBox SliderVisual(LayoutBox control, float handleSizeDeltaY, float fillSizeDeltaY)
        {
            float half = Math.Max(StretchedHeight(control.Height, handleSizeDeltaY),
                StretchedHeight(control.Height, fillSizeDeltaY)) * 0.5f;
            float reach = SliderHandleWidth * 0.5f;
            return new LayoutBox(control.XMin - reach, control.CenterY - half, control.XMax + reach, control.CenterY + half);
        }

        /// <summary>Stock "&gt; Change keybinds" button size; the fallback entry uses it too.</summary>
        internal const float EntryWidth = 209.6f;
        internal const float EntryHeight = 30f;
        /// <summary>Gap between the lowest vanilla graphic of the entry's box and the entry's top.</summary>
        internal const float EntryPadding = 4f;
        /// <summary>
        /// #1523 W7: the title of the vanilla box the "&gt; HUD settings" row joins (LC v81 <c>Headers/Display</c>,
        /// framed by <c>Headers/BoxFrame (1)</c>).
        /// </summary>
        internal const string HudEntryBoxTitle = "DISPLAY";
        /// <summary>The entry's left edge, and the right edge of every entry graphic, stay this far inside the box frame.</summary>
        internal const float EntryFrameInset = 6f;
        /// <summary>A block the grown box pushes down keeps at least this much room to every graphic that stays.</summary>
        internal const float ShiftClearance = 4f;

        // The grown box keeps its own bottom padding (under its last vanilla row) under the entry, within these bounds.
        private const float MinBoxBottomPadding = 6f;
        private const float MaxBoxBottomPadding = 12f;
        // Float noise when comparing a stacked column height to a limit, a scroll offset to a stop, or a
        // measured rect to a box edge.
        private const float Tolerance = 0.01f;
        // Split packing never leaves fewer rows than this on either side of a split, so a continuation card
        // is never a header over one orphan row.
        private const int MinFragmentRows = 2;

        /// <summary>Footer anchors chain Back, Confirm and Reset using the measured button widths.</summary>
        internal static void FooterButtonPositions(float backX, float backWidth, float confirmWidth, float gap,
            out float confirmX, out float resetX)
        {
            confirmX = backX + backWidth + gap;
            resetX = confirmX + confirmWidth + gap;
        }

        /// <summary>The content clears the title, and the help line clears the highest of all three footer buttons.</summary>
        internal static LayoutBox ContentArea(LayoutBox page, LayoutBox title, LayoutBox back, LayoutBox confirm, LayoutBox reset,
            float inset, float titleGap, float helpGap, float helpHeight, out LayoutBox help)
        {
            float top = Math.Min(page.YMax - inset, title.YMin - titleGap);
            float footerTop = Math.Max(back.YMax, Math.Max(confirm.YMax, reset.YMax));
            float helpBottom = Math.Max(page.YMin + inset, footerTop + helpGap);
            help = new LayoutBox(page.XMin + inset, helpBottom, page.XMax - inset, helpBottom + helpHeight);
            float bottom = help.YMax + helpGap;
            return new LayoutBox(page.XMin + inset, bottom, page.XMax - inset, Math.Max(top, bottom + 1f));
        }

        /// <summary>
        /// The settings root a menu manager owns: its settings-panel field, else the parent of
        /// its keybinds panel, else the parent of its confirm-changes panel, else null. Never the
        /// manager itself: the main-menu MenuManager is a sibling of the settings subtree and
        /// holds no settings controls.
        /// </summary>
        internal static T ResolveSettingsRoot<T>(T manager, T settingsPanelField, T keybindsPanel, T confirmPanel,
            Func<T, T> parentOf) where T : class
        {
            if (IsSettingsRoot(settingsPanelField, manager))
                return settingsPanelField;
            T fromKeybinds = keybindsPanel != null ? parentOf(keybindsPanel) : null;
            if (IsSettingsRoot(fromKeybinds, manager))
                return fromKeybinds;
            T fromConfirm = confirmPanel != null ? parentOf(confirmPanel) : null;
            return IsSettingsRoot(fromConfirm, manager) ? fromConfirm : null;
        }

        private static bool IsSettingsRoot<T>(T candidate, T manager) where T : class
            => candidate != null && !ReferenceEquals(candidate, manager);

        /// <summary>
        /// #1882 (S1): row indices grouped by section name (case-insensitive) in the page's own order
        /// (<see cref="NativeSettingsPageOrder"/>), never registration order. Sections it lists come first in its
        /// order, then every other section sorted by name. Within a section, its listed rows in its order, then
        /// every other row grouped by id owner (the id up to its last '.') sorted by name, in registration order
        /// within one owner. <paramref name="rowSections"/> and <paramref name="rowIds"/> are index-aligned and in
        /// registration order. A sibling's row registered under an existing section joins that section's column.
        /// </summary>
        internal static List<List<int>> GroupBySection(IReadOnlyList<string> rowSections, IReadOnlyList<string> rowIds)
        {
            var groups = new List<List<int>>();
            for (int index = 0; index < rowSections.Count; index++)
            {
                List<int> group = null;
                foreach (List<int> candidate in groups)
                {
                    if (string.Equals(rowSections[candidate[0]], rowSections[index], StringComparison.OrdinalIgnoreCase))
                    {
                        group = candidate;
                        break;
                    }
                }
                if (group == null)
                {
                    group = new List<int>();
                    groups.Add(group);
                }
                group.Add(index);
            }

            // Every key below ends on a distinct value (the section name, the registration index), so List.Sort's
            // instability never shows.
            foreach (List<int> group in groups)
                group.Sort((a, b) => CompareRows(rowSections[a], rowIds, a, b));
            groups.Sort((a, b) => CompareSections(rowSections[a[0]], rowSections[b[0]]));
            return groups;
        }

        private static int CompareSections(string a, string b)
        {
            int rankA = NativeSettingsPageOrder.SectionRank(a);
            int rankB = NativeSettingsPageOrder.SectionRank(b);
            if (rankA >= 0 || rankB >= 0)
            {
                if (rankA < 0) return 1;
                if (rankB < 0) return -1;
                return rankA.CompareTo(rankB);
            }
            return NativeSettingsPageOrder.CompareNames(a?.Trim(), b?.Trim());
        }

        private static int CompareRows(string section, IReadOnlyList<string> rowIds, int a, int b)
        {
            int rankA = NativeSettingsPageOrder.RowRank(section, rowIds[a]);
            int rankB = NativeSettingsPageOrder.RowRank(section, rowIds[b]);
            if (rankA >= 0 || rankB >= 0)
            {
                if (rankA < 0) return 1;
                if (rankB < 0) return -1;
                if (rankA != rankB) return rankA.CompareTo(rankB);
                return a.CompareTo(b);
            }
            int owner = NativeSettingsPageOrder.CompareNames(
                NativeSettingsPageOrder.Owner(rowIds[a]), NativeSettingsPageOrder.Owner(rowIds[b]));
            return owner != 0 ? owner : a.CompareTo(b);
        }

        internal static LayoutBox Union(IReadOnlyList<LayoutBox> boxes)
        {
            LayoutBox union = boxes[0];
            for (int i = 1; i < boxes.Count; i++)
                union = union.Union(boxes[i]);
            return union;
        }

        /// <summary>
        /// #1523 W7: the index of the frame of the box titled <see cref="HudEntryBoxTitle"/>. For the first title
        /// whose trimmed text equals it (case-insensitive) and that lies inside a frame, the smallest frame
        /// holding it; -1 when no such title lies inside any frame. Titles and frames are settings-root boxes.
        /// </summary>
        internal static int SelectHudEntryBox(IReadOnlyList<(string Text, LayoutBox Box)> titles,
            IReadOnlyList<LayoutBox> frames)
        {
            for (int t = 0; t < titles.Count; t++)
            {
                (string text, LayoutBox title) = titles[t];
                if (text == null || !string.Equals(text.Trim(), HudEntryBoxTitle, StringComparison.OrdinalIgnoreCase))
                    continue;
                int best = -1;
                float bestArea = float.PositiveInfinity;
                for (int i = 0; i < frames.Count; i++)
                {
                    LayoutBox frame = frames[i];
                    float area = frame.Width * frame.Height;
                    if (!frame.Contains(title) || area >= bestArea)
                        continue;
                    best = i;
                    bestArea = area;
                }
                if (best >= 0)
                    return best;
            }
            return -1;
        }

        /// <summary>
        /// #1523 W7: the "&gt; HUD settings" row as the last row of its box. <paramref name="frame"/> is the box
        /// frame and <paramref name="graphics"/> every other graphic of the settings menu, both settings-root
        /// boxes; the graphics wholly inside the frame are the box's rows. The entry sits
        /// <see cref="EntryFrameInset"/> inside the frame's left edge and <see cref="EntryPadding"/> under the
        /// lowest row, as wide as the template unless the frame is narrower; the frame's bottom edge moves down,
        /// never up, until it keeps the box's own bottom padding (clamped to 6..12) under the entry. The block
        /// under the box that the grown frame would hit moves down by the same amount; its graphic indices fill
        /// <paramref name="shifted"/>. False, with <paramref name="shifted"/> empty, when the entry does not fit
        /// the frame, when the entry or the grown frame would overlap a graphic that stays, or when the moved
        /// block would come within <see cref="ShiftClearance"/> of one. <paramref name="blocker"/> is the index
        /// in <paramref name="graphics"/> of the first staying graphic that crowds the entry, the grown frame or
        /// the moved block, else -1 (also when the entry does not fit the frame, or when the plan succeeds). A
        /// graphic that holds the whole frame is a backdrop behind it, not an obstacle.
        /// </summary>
        internal static bool TryPlanHudEntry(LayoutBox frame, IReadOnlyList<LayoutBox> graphics, float templateWidth,
            float entryHeight, List<int> shifted, out NativeSettingsEntryPlan plan, out int blocker)
        {
            plan = default;
            blocker = -1;
            shifted.Clear();
            if (!TryPlanBoxEntry(frame, graphics, templateWidth, entryHeight, out LayoutBox entry, out LayoutBox grown))
                return false;
            float growth = frame.YMin - grown.YMin;
            ClusterBelow(frame, graphics, growth, shifted);

            LayoutBox inside = frame.Inflate(Tolerance);
            float clearance = ShiftClearance - Tolerance;
            for (int i = 0; i < graphics.Count; i++)
            {
                if (shifted.Contains(i))
                    continue;
                LayoutBox stays = graphics[i];
                // A graphic holding the whole old frame is a backdrop behind the box, not a row to crowd.
                if (stays.Contains(frame))
                    continue;
                // A graphic already across the old frame is no new overlap, unless the entry lands on it.
                bool crowded = !inside.Contains(stays)
                    && (entry.Overlaps(stays) || (!frame.Overlaps(stays) && grown.Overlaps(stays)));
                for (int m = 0; m < shifted.Count && !crowded; m++)
                    crowded = graphics[shifted[m]].Offset(0f, -growth).Inflate(clearance).Overlaps(stays);
                if (crowded)
                {
                    blocker = i;
                    shifted.Clear();
                    return false;
                }
            }
            plan = new NativeSettingsEntryPlan(entry, grown, growth);
            return true;
        }

        // The entry under the box's lowest row and the frame grown to hold it; false when the frame is too
        // narrow for the inset entry or holds no graphic.
        private static bool TryPlanBoxEntry(LayoutBox frame, IReadOnlyList<LayoutBox> graphics, float templateWidth,
            float entryHeight, out LayoutBox entry, out LayoutBox grown)
        {
            entry = default;
            grown = frame;
            float width = Math.Min(templateWidth, frame.Width - 2f * EntryFrameInset);
            if (!(width > 0f) || !(entryHeight > 0f))
                return false;
            LayoutBox inside = frame.Inflate(Tolerance);
            float contentBottom = float.PositiveInfinity;
            for (int i = 0; i < graphics.Count; i++)
            {
                if (inside.Contains(graphics[i]))
                    contentBottom = Math.Min(contentBottom, graphics[i].YMin);
            }
            if (float.IsPositiveInfinity(contentBottom))
                return false;
            float padding = Math.Max(MinBoxBottomPadding, Math.Min(MaxBoxBottomPadding, contentBottom - frame.YMin));
            entry = LayoutBox.FromTopLeft(frame.XMin + EntryFrameInset, contentBottom - EntryPadding, width, entryHeight);
            grown = new LayoutBox(frame.XMin, Math.Min(frame.YMin, entry.YMin - padding), frame.XMax, frame.YMax);
            return true;
        }

        // The block a frame growing `growth` down must push down by the same amount. Of the graphics wholly
        // below the frame and across its x-range, taken by descending top, each joins while its top lies
        // within `growth` of the block's bottom so far (the frame's bottom to start), so it would be hit; the
        // first that does not join ends the block, and it and everything lower stay. Vanilla DISPLAY: the
        // ACCESSIBILITY title and its three toggles, never SetToDefault.
        private static void ClusterBelow(LayoutBox frame, IReadOnlyList<LayoutBox> graphics, float growth, List<int> cluster)
        {
            cluster.Clear();
            if (!(growth > 0f))
                return;
            for (int i = 0; i < graphics.Count; i++)
            {
                LayoutBox box = graphics[i];
                if (box.YMax <= frame.YMin + Tolerance && box.XMin < frame.XMax && frame.XMin < box.XMax)
                    cluster.Add(i);
            }
            // Insertion sort by descending top: a handful of graphics, no allocation.
            for (int i = 1; i < cluster.Count; i++)
            {
                int index = cluster[i];
                int j = i - 1;
                for (; j >= 0 && graphics[cluster[j]].YMax < graphics[index].YMax; j--)
                    cluster[j + 1] = cluster[j];
                cluster[j + 1] = index;
            }
            float bottom = frame.YMin;
            int count = 0;
            for (; count < cluster.Count && graphics[cluster[count]].YMax >= bottom - growth; count++)
                bottom = Math.Min(bottom, graphics[cluster[count]].YMin);
            cluster.RemoveRange(count, cluster.Count - count);
        }

        /// <summary>
        /// Lays sections out as stock-style boxed cards (frame, header, rows) stacked in columns, in
        /// the given section order (<see cref="GroupBySection"/>). When the cards (a section taller than the viewport cut into further cards) fit
        /// the viewport in at most <see cref="NativeSettingsPageMetrics.ColumnsFor"/> columns, the page is one
        /// screen at the smallest column height that holds them. When they need more columns, each section is
        /// packed as one card instead: a card that does not fit the space left in its column splits at a row
        /// boundary and its remaining rows continue at the top of the next column as <c>SECTION (CONT.)</c>,
        /// never leaving fewer than two rows on either side; of the column heights that fit one screen this way,
        /// the one with the fewest splits wins, then the one with the shortest tallest column. Only when that
        /// still overflows does the page scroll: a scrollbar's width is reserved, a section taller than the
        /// viewport continues in a further card, cards otherwise stay whole, and each page of columns is at most
        /// one viewport tall and is a scroll stop. A label wider than its one-line box takes two lines, and its
        /// row grows by one label line. A row's label and control start <see cref="NativeSettingsPageMetrics.IndentPerDepth"/>
        /// per depth in from the column's inner left edge.
        /// </summary>
        internal static NativeSettingsPagePlan PlanPage(IReadOnlyList<IReadOnlyList<NativeSettingsRowInput>> sections,
            NativeSettingsPageMetrics metrics)
        {
            float width = metrics.ContentWidth;
            int count = metrics.ColumnsFor(width);
            List<PlannedCard> cards = BuildCards(sections, width, count, metrics);
            float screen = SmallestFittingHeight(cards, count, metrics);
            if (screen <= metrics.ViewportHeight)
                return Layout(sections, cards, Assign(cards, screen, metrics.CardGap), width, count, false, metrics);

            // Split packing starts again from one card per section, so a section taller than the viewport is cut
            // by the packer's own rule, not at BuildCards' viewport cut.
            List<PlannedCard> sectionCards = SectionCards(sections, InnerWidth(width, count, metrics), metrics, out float[] pitches);
            // A split only adds a frame, so cards taller in total than all the columns together never fit one screen.
            if (TotalHeight(sectionCards) <= count * metrics.ViewportHeight + Tolerance
                && TrySplitHeight(sectionCards, pitches, count, metrics, out float split))
            {
                var pieces = new List<PlannedCard>(sectionCards.Count + count);
                var starts = new List<int>(count);
                PackSplit(sectionCards, pitches, split, metrics, pieces, starts, out _, out _);
                return Layout(sections, pieces, starts, width, count, false, metrics);
            }

            width -= metrics.ScrollbarWidth + metrics.ScrollbarGap;
            count = metrics.ColumnsFor(width);
            cards = BuildCards(sections, width, count, metrics);
            return Layout(sections, cards, Assign(cards, metrics.ViewportHeight, metrics.CardGap), width, count, true, metrics);
        }

        /// <summary>The scroll stop nearest <paramref name="offset"/>; a tie takes the smaller (upper) stop.</summary>
        internal static float SnapScrollOffset(IReadOnlyList<float> stops, float offset)
        {
            if (stops == null || stops.Count == 0)
                return offset;
            float best = stops[0];
            for (int i = 1; i < stops.Count; i++)
            {
                if (Math.Abs(stops[i] - offset) < Math.Abs(best - offset))
                    best = stops[i];
            }
            return best;
        }

        /// <summary>
        /// The next stop down (<paramref name="direction"/> &gt; 0: the first stop past the offset, else the
        /// last) or up (&lt; 0: the last stop before it, else 0). Zero snaps to the nearest stop.
        /// </summary>
        internal static float StepScrollOffset(IReadOnlyList<float> stops, float offset, int direction)
        {
            if (stops == null || stops.Count == 0)
                return offset;
            if (direction > 0)
            {
                foreach (float stop in stops)
                {
                    if (stop > offset + Tolerance)
                        return stop;
                }
                return stops[stops.Count - 1];
            }
            if (direction < 0)
            {
                for (int i = stops.Count - 1; i >= 0; i--)
                {
                    if (stops[i] < offset - Tolerance)
                        return stops[i];
                }
                return 0f;
            }
            return SnapScrollOffset(stops, offset);
        }

        // A card is a run of one section's rows: a section, or a continuation of a tall one.
        private readonly struct PlannedCard
        {
            internal readonly int Section;
            internal readonly int FirstRow;
            internal readonly int RowCount;
            internal readonly float Height;

            internal PlannedCard(int section, int firstRow, int rowCount, float height)
            {
                Section = section;
                FirstRow = firstRow;
                RowCount = rowCount;
                Height = height;
            }
        }

        // Each section becomes one card; a card breaks before a row once its frame would pass the viewport
        // (never before its first row). A cut never leaves fewer than MinFragmentRows rows in the continuation:
        // it moves earlier by the missing rows when the first piece keeps MinFragmentRows. When the section cannot
        // give both pieces that many rows, the rest of the section stays in that piece (for a continuation piece
        // that is the remainder, not the whole section). When two or three rows together are taller than the
        // viewport, that leftover piece stays in one card taller than the viewport, and in scroll mode no scroll
        // stop reaches its last rows unless the card sits on the last page; real rows cannot do this (three rows
        // with their card frame are at most about 160 of 315). The one-screen try and scroll mode stack these
        // whole; split packing starts from SectionCards instead.
        private static List<PlannedCard> BuildCards(IReadOnlyList<IReadOnlyList<NativeSettingsRowInput>> sections,
            float width, int columnCount, NativeSettingsPageMetrics metrics)
        {
            float inner = InnerWidth(width, columnCount, metrics);
            var cards = new List<PlannedCard>();
            for (int section = 0; section < sections.Count; section++)
            {
                IReadOnlyList<NativeSettingsRowInput> inputs = sections[section];
                int row = 0;
                while (row < inputs.Count)
                {
                    int first = row;
                    float used = metrics.RowsBelowFrameTop;
                    while (row < inputs.Count)
                    {
                        float pitch = RowPitch(inputs[row], inner, metrics, out _);
                        if (row > first && used + pitch + metrics.FrameBottomPadding > metrics.ViewportHeight)
                            break;
                        used += pitch;
                        row++;
                    }
                    int remaining = inputs.Count - row;
                    if (remaining > 0 && remaining < MinFragmentRows)
                    {
                        int back = MinFragmentRows - remaining;
                        if (row - first - back >= MinFragmentRows)
                            row -= back;
                        else
                            row = inputs.Count;
                        used = metrics.RowsBelowFrameTop;
                        for (int r = first; r < row; r++)
                            used += RowPitch(inputs[r], inner, metrics, out _);
                    }
                    cards.Add(new PlannedCard(section, first, row - first, used + metrics.FrameBottomPadding));
                }
            }
            return cards;
        }

        // The smallest column height at which the cards, in order, fill at most columnCount columns; the
        // candidates are the contiguous-run sums, so the answer is a real column's height.
        private static float SmallestFittingHeight(List<PlannedCard> cards, int columnCount, NativeSettingsPageMetrics metrics)
        {
            if (cards.Count == 0)
                return 0f;
            float tallest = 0f;
            foreach (PlannedCard card in cards)
                tallest = Math.Max(tallest, card.Height);
            var candidates = new List<float>();
            for (int start = 0; start < cards.Count; start++)
            {
                float run = cards[start].Height;
                for (int end = start; end < cards.Count; end++)
                {
                    if (end > start)
                        run += metrics.CardGap + cards[end].Height;
                    if (run >= tallest)
                        candidates.Add(run);
                }
            }
            candidates.Sort();
            foreach (float height in candidates)
            {
                if (Assign(cards, height, metrics.CardGap).Count <= columnCount)
                    return height;
            }
            return float.PositiveInfinity;
        }

        // Column-major greedy over whole cards (the one-screen try without splits, and scroll mode): each column
        // takes cards top to bottom until the next would pass the height (an empty column always takes one).
        // Returns the index of each column's first card.
        private static List<int> Assign(List<PlannedCard> cards, float height, float cardGap)
        {
            var starts = new List<int>();
            float used = 0f;
            for (int i = 0; i < cards.Count; i++)
            {
                float stacked = starts.Count == 0 ? float.PositiveInfinity : used + cardGap + cards[i].Height;
                if (stacked > height + Tolerance)
                {
                    starts.Add(i);
                    used = cards[i].Height;
                }
                else
                {
                    used = stacked;
                }
            }
            return starts;
        }

        private static float TotalHeight(List<PlannedCard> cards)
        {
            float total = 0f;
            foreach (PlannedCard card in cards)
                total += card.Height;
            return total;
        }

        // Split packing's input: one card per section with all its rows (a section taller than the viewport
        // too, so the packer's split rule cuts it), and each row's pitch in card order so piece heights are
        // summed without measuring labels again. Heights sum in BuildCards' order, so a section BuildCards keeps
        // whole gets the same height here.
        private static List<PlannedCard> SectionCards(IReadOnlyList<IReadOnlyList<NativeSettingsRowInput>> sections,
            float innerWidth, NativeSettingsPageMetrics metrics, out float[] pitches)
        {
            int total = 0;
            for (int section = 0; section < sections.Count; section++)
                total += sections[section].Count;
            var cards = new List<PlannedCard>(sections.Count);
            pitches = new float[total];
            int index = 0;
            for (int section = 0; section < sections.Count; section++)
            {
                IReadOnlyList<NativeSettingsRowInput> inputs = sections[section];
                if (inputs.Count == 0)
                    continue;
                float used = metrics.RowsBelowFrameTop;
                for (int row = 0; row < inputs.Count; row++)
                {
                    float pitch = RowPitch(inputs[row], innerWidth, metrics, out _);
                    pitches[index++] = pitch;
                    used += pitch;
                }
                cards.Add(new PlannedCard(section, 0, inputs.Count, used + metrics.FrameBottomPadding));
            }
            return cards;
        }

        // The column height for split packing. The candidates are every height a split-packed column can
        // reach; of those whose packing fits columnCount columns no taller than the viewport, the fewest splits
        // win (each split adds a (CONT.) card), then the shortest tallest column. False when none fits.
        private static bool TrySplitHeight(List<PlannedCard> cards, float[] pitches, int columnCount,
            NativeSettingsPageMetrics metrics, out float height)
        {
            List<float> candidates = SplitCandidates(cards, pitches, metrics);
            candidates.Sort();
            height = 0f;
            int bestSplits = int.MaxValue;
            float bestTallest = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                float candidate = candidates[i];
                if (i > 0 && candidate == candidates[i - 1])
                    continue;
                int columns = PackSplit(cards, pitches, candidate, metrics, null, null, out int splits, out float tallest);
                if (columns > columnCount || tallest > metrics.ViewportHeight)
                    continue;
                if (splits < bestSplits || (splits == bestSplits && tallest < bestTallest))
                {
                    height = candidate;
                    bestSplits = splits;
                    bestTallest = tallest;
                }
            }
            return bestSplits != int.MaxValue;
        }

        // Every height a split-packed column can reach, up to the viewport: a column starts at any row of any
        // card (mid-card on a continuation), stacks rows and then later cards (a card gap and a frame each),
        // and may end at any row boundary. Summed in PackSplit's order, so a candidate is a real column height.
        private static List<float> SplitCandidates(List<PlannedCard> cards, float[] pitches, NativeSettingsPageMetrics metrics)
        {
            var candidates = new List<float>();
            float limit = metrics.ViewportHeight + Tolerance;
            int topFirst = 0;
            for (int top = 0; top < cards.Count; top++)
            {
                int topEnd = topFirst + cards[top].RowCount;
                for (int start = topFirst; start < topEnd; start++)
                {
                    float column = 0f;
                    int row = start;
                    int end = topEnd;
                    for (int card = top; card < cards.Count && column <= limit; card++)
                    {
                        float stacked = column;
                        float used = metrics.RowsBelowFrameTop;
                        for (; row < end; row++)
                        {
                            used += pitches[row];
                            float piece = used + metrics.FrameBottomPadding;
                            column = card == top ? piece : stacked + metrics.CardGap + piece;
                            if (column > limit)
                                break;
                            candidates.Add(column);
                        }
                        if (card + 1 < cards.Count)
                            end += cards[card + 1].RowCount;
                    }
                }
                topFirst = topEnd;
            }
            return candidates;
        }

        // Split packing at one column height over one card per section: column-major and in section order
        // like Assign. A card that fits the space left in its column goes there whole and is never split.
        // Otherwise its first rows fill that space (an empty column's too, for a section taller than the height)
        // and the rest continue at the top of the next column, as long as both parts keep at least
        // MinFragmentRows rows; when no such split fits, the card moves to the next column whole (an empty
        // column takes it whole even when it is too tall). Returns the column count, with the number of splits
        // and the tallest column. Given lists, it also records each piece (a whole card or a run of its rows)
        // and the index of each column's first piece; without them it only counts, so trying a height allocates
        // nothing.
        private static int PackSplit(List<PlannedCard> cards, float[] pitches, float height,
            NativeSettingsPageMetrics metrics, List<PlannedCard> pieces, List<int> starts, out int splits, out float tallest)
        {
            int columns = 0;
            float used = 0f;
            bool empty = true;
            splits = 0;
            tallest = 0f;
            int first = 0;
            foreach (PlannedCard card in cards)
            {
                int row = 0;
                while (row < card.RowCount)
                {
                    int remaining = card.RowCount - row;
                    float whole = row == 0 ? card.Height : PieceHeight(pitches, first + row, remaining, metrics);
                    bool fitsWhole = (empty ? whole : used + metrics.CardGap + whole) <= height + Tolerance;
                    int take = remaining;
                    float piece = whole;
                    if (!fitsWhole)
                    {
                        int fragment = LargestFragment(pitches, first + row, remaining, empty, used, height, metrics, out float fragmentHeight);
                        if (fragment > 0)
                        {
                            take = fragment;
                            piece = fragmentHeight;
                        }
                        else if (!empty)
                        {
                            // Neither the card nor a split of it fits here: the next column takes it.
                            empty = true;
                            used = 0f;
                            continue;
                        }
                    }

                    if (empty)
                    {
                        columns++;
                        if (starts != null)
                            starts.Add(pieces.Count);
                        used = piece;
                    }
                    else
                    {
                        used = used + metrics.CardGap + piece;
                    }
                    if (pieces != null)
                        pieces.Add(new PlannedCard(card.Section, card.FirstRow + row, take, piece));
                    tallest = Math.Max(tallest, used);
                    empty = false;
                    row += take;
                    if (take < remaining)
                    {
                        // The split piece fills this column; the rest starts the next.
                        splits++;
                        empty = true;
                        used = 0f;
                    }
                }
                first += card.RowCount;
            }
            return columns;
        }

        // The most of a card's remaining rows (from pitches[first]) that fit the space left in the column while
        // both the piece kept and the part continued hold at least MinFragmentRows rows; 0 when no split fits.
        private static int LargestFragment(float[] pitches, int first, int remaining, bool empty, float used,
            float height, NativeSettingsPageMetrics metrics, out float pieceHeight)
        {
            int best = 0;
            pieceHeight = 0f;
            float rows = metrics.RowsBelowFrameTop;
            for (int take = 1; take <= remaining - MinFragmentRows; take++)
            {
                rows += pitches[first + take - 1];
                float piece = rows + metrics.FrameBottomPadding;
                if ((empty ? piece : used + metrics.CardGap + piece) > height + Tolerance)
                    break;
                if (take >= MinFragmentRows)
                {
                    best = take;
                    pieceHeight = piece;
                }
            }
            return best;
        }

        // A piece's frame height: count rows from pitches[first] between the header and the bottom padding,
        // summed in the same order as SectionCards' card heights.
        private static float PieceHeight(float[] pitches, int first, int count, NativeSettingsPageMetrics metrics)
        {
            float used = metrics.RowsBelowFrameTop;
            for (int row = first; row < first + count; row++)
                used += pitches[row];
            return used + metrics.FrameBottomPadding;
        }

        private static NativeSettingsPagePlan Layout(IReadOnlyList<IReadOnlyList<NativeSettingsRowInput>> sections,
            List<PlannedCard> cards, List<int> starts, float width, int columnCount, bool scrolls,
            NativeSettingsPageMetrics metrics)
        {
            var columns = new List<NativeSettingsColumnPlan>(cards.Count);
            var rows = new List<NativeSettingsRowPlan>();
            var stops = new List<float> { 0f };
            float columnWidth = ColumnWidth(width, columnCount, metrics);
            float inner = InnerWidth(width, columnCount, metrics);
            float pageTop = 0f;
            float pageBottom = 0f;
            float lowest = 0f;
            for (int column = 0; column < starts.Count; column++)
            {
                int slot = column % columnCount;
                if (column > 0 && slot == 0)
                {
                    pageTop = pageBottom - metrics.PageGap;
                    pageBottom = pageTop;
                    stops.Add(-pageTop);
                }

                float x = slot * (columnWidth + metrics.ColumnGap);
                float top = pageTop;
                int end = column + 1 < starts.Count ? starts[column + 1] : cards.Count;
                for (int i = starts[column]; i < end; i++)
                {
                    PlannedCard card = cards[i];
                    IReadOnlyList<NativeSettingsRowInput> inputs = sections[card.Section];
                    float innerLeft = x + metrics.FrameInset;
                    float innerRight = x + columnWidth - metrics.FrameInset;
                    float slotTop = top - metrics.RowsBelowFrameTop;
                    for (int row = card.FirstRow; row < card.FirstRow + card.RowCount; row++)
                    {
                        float pitch = RowPitch(inputs[row], inner, metrics, out int lines);
                        float rowLeft = innerLeft + inputs[row].Depth * metrics.IndentPerDepth;
                        rows.Add(PlanRow(card.Section, row, columns.Count, inputs[row].Kind, lines, rowLeft, innerRight, slotTop, metrics));
                        slotTop -= pitch;
                    }

                    float bottom = top - card.Height;
                    float headerCentre = top - metrics.HeaderBelowFrameTop;
                    columns.Add(new NativeSettingsColumnPlan(
                        card.Section,
                        card.FirstRow > 0,
                        new LayoutBox(x, bottom, x + columnWidth, top),
                        new LayoutBox(innerLeft, headerCentre - metrics.HeaderHeight * 0.5f,
                            innerRight, headerCentre + metrics.HeaderHeight * 0.5f)));
                    pageBottom = Math.Min(pageBottom, bottom);
                    lowest = Math.Min(lowest, bottom);
                    top = bottom - metrics.CardGap;
                }
            }

            float contentHeight = -lowest;
            if (scrolls)
            {
                // The last page can reach the viewport top; a card taller than the viewport adds a final stop.
                float last = stops[stops.Count - 1];
                contentHeight = Math.Max(contentHeight, last + metrics.ViewportHeight);
                if (contentHeight - metrics.ViewportHeight > last + Tolerance)
                    stops.Add(contentHeight - metrics.ViewportHeight);
            }
            return new NativeSettingsPagePlan(columns, rows, width, contentHeight, metrics.ViewportHeight, columnCount, stops);
        }

        /// <summary>A column's header: its section in capitals, and <c>SECTION (CONT.)</c> on a continuation.</summary>
        internal static string ColumnHeader(string section, bool isContinuation)
        {
            string header = section.ToUpperInvariant();
            return isContinuation ? header + " (CONT.)" : header;
        }

        private static float ColumnWidth(float width, int columnCount, NativeSettingsPageMetrics metrics)
            => (width - metrics.ColumnGap * (columnCount - 1)) / columnCount;

        private static float InnerWidth(float width, int columnCount, NativeSettingsPageMetrics metrics)
            => ColumnWidth(width, columnCount, metrics) - 2f * metrics.FrameInset;

        // A row's slot height (row gap included) for its label's line count: one stock label line more per wrap. An
        // indented row's label has its indent less room.
        private static float RowPitch(NativeSettingsRowInput input, float innerWidth, NativeSettingsPageMetrics metrics, out int lines)
        {
            float rowWidth = innerWidth - input.Depth * metrics.IndentPerDepth;
            lines = input.LabelWidth > LabelLineWidth(input.Kind, rowWidth, metrics) ? 2 : 1;
            return Pitch(input.Kind, metrics) + (lines - 1) * metrics.LabelHeight;
        }

        private static float Pitch(HudSettingsControlKind kind, NativeSettingsPageMetrics metrics)
        {
            switch (kind)
            {
                case HudSettingsControlKind.Toggle: return metrics.TogglePitch;
                case HudSettingsControlKind.Slider: return metrics.SliderPitch;
                default: return metrics.DropdownPitch;
            }
        }

        // A one-line label's room: beside the toggle or the slider value, or the whole column above a dropdown.
        private static float LabelLineWidth(HudSettingsControlKind kind, float innerWidth, NativeSettingsPageMetrics metrics)
        {
            switch (kind)
            {
                case HudSettingsControlKind.Toggle: return innerWidth - metrics.ToggleBoxSize - metrics.LabelGap;
                case HudSettingsControlKind.Slider: return innerWidth - metrics.ValueWidth - metrics.LabelGap;
                default: return innerWidth;
            }
        }

        private static NativeSettingsRowPlan PlanRow(int section, int row, int column, HudSettingsControlKind kind,
            int lines, float left, float right, float top, NativeSettingsPageMetrics metrics)
        {
            float width = right - left;
            // Each extra label line adds one label height to the label block.
            float extra = (lines - 1) * metrics.LabelHeight;
            switch (kind)
            {
                case HudSettingsControlKind.Toggle:
                {
                    // The toggle centres on the label block, beside every line of it.
                    float size = metrics.ToggleBoxSize;
                    float labelHeight = size + extra;
                    float centre = top - labelHeight * 0.5f;
                    var control = new LayoutBox(right - size, centre - size * 0.5f, right, centre + size * 0.5f);
                    var label = new LayoutBox(left, top - labelHeight, control.XMin - metrics.LabelGap, top);
                    return new NativeSettingsRowPlan(section, row, column, kind, label, lines, control, default);
                }
                case HudSettingsControlKind.Slider:
                {
                    float labelHeight = metrics.LabelHeight + extra;
                    float labelCentre = top - labelHeight * 0.5f;
                    var value = new LayoutBox(right - metrics.ValueWidth, labelCentre - metrics.LabelHeight * 0.5f,
                        right, labelCentre + metrics.LabelHeight * 0.5f);
                    var label = new LayoutBox(left, top - labelHeight, value.XMin - metrics.LabelGap, top);
                    // The slider's drawn extent (handle included) starts one label gap below the label's last line,
                    // and half a handle in from the label's left edge so the handle at its minimum stays inside the frame.
                    float controlTop = top - labelHeight - metrics.LabelGap;
                    float controlLeft = left + NativeSettingsLayout.SliderHandleWidth * 0.5f;
                    float sliderWidth = Math.Min(metrics.SliderWidth, width - NativeSettingsLayout.SliderHandleWidth);
                    var control = new LayoutBox(controlLeft, controlTop - metrics.SliderHeight, controlLeft + sliderWidth, controlTop);
                    return new NativeSettingsRowPlan(section, row, column, kind, label, lines, control, value);
                }
                default:
                {
                    float labelHeight = metrics.LabelHeight + extra;
                    var label = new LayoutBox(left, top - labelHeight, right, top);
                    // The dropdown face hangs DropdownLabelGap below the label's last line.
                    float controlTop = top - labelHeight - metrics.DropdownLabelGap;
                    float half = Math.Min(metrics.DropdownWidth, width) * 0.5f;
                    float middle = (left + right) * 0.5f;
                    var control = new LayoutBox(middle - half, controlTop - metrics.DropdownHeight,
                        middle + half, controlTop);
                    return new NativeSettingsRowPlan(section, row, column, kind, label, lines, control, default);
                }
            }
        }
    }
}
