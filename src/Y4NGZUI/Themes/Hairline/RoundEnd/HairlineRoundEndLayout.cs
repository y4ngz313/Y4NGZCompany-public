using System;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H3): an axis-aligned rectangle in one view's local space, y up (Unity's convention), for
    /// the round-end layout rules. A horizontal rule is a zero-height span and counts as
    /// <see cref="IsEmpty"/>. Engine-free.
    /// </summary>
    internal readonly struct HairlineRoundEndRect
    {
        internal HairlineRoundEndRect(float xMin, float yMin, float xMax, float yMax)
        {
            XMin = xMin;
            YMin = yMin;
            XMax = xMax;
            YMax = yMax;
        }

        internal float XMin { get; }
        internal float YMin { get; }
        internal float XMax { get; }
        internal float YMax { get; }

        internal float Width => XMax - XMin;
        internal float Height => YMax - YMin;
        internal float CenterX => (XMin + XMax) * 0.5f;
        internal float CenterY => (YMin + YMax) * 0.5f;

        /// <summary>Encloses nothing: the starting value for <see cref="Encapsulate"/> and <see cref="Union"/>.</summary>
        internal static HairlineRoundEndRect Empty => new HairlineRoundEndRect(
            float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);

        /// <summary>True when the rect encloses no area, also for <see cref="Empty"/>, a span and NaN edges.</summary>
        internal bool IsEmpty => !(XMax > XMin) || !(YMax > YMin);

        /// <summary>A horizontal rule from <paramref name="xMin"/> to <paramref name="xMax"/> at height <paramref name="y"/>.</summary>
        internal static HairlineRoundEndRect HorizontalSpan(float xMin, float xMax, float y) =>
            new HairlineRoundEndRect(xMin, y, xMax, y);

        /// <summary>This rect grown to hold the point; a point with a NaN coordinate is ignored.</summary>
        internal HairlineRoundEndRect Encapsulate(float x, float y)
        {
            if (float.IsNaN(x) || float.IsNaN(y))
                return this;
            return new HairlineRoundEndRect(Math.Min(XMin, x), Math.Min(YMin, y), Math.Max(XMax, x), Math.Max(YMax, y));
        }

        /// <summary>The smallest rect holding both; an empty side is ignored.</summary>
        internal HairlineRoundEndRect Union(HairlineRoundEndRect other)
        {
            if (other.IsEmpty)
                return this;
            if (IsEmpty)
                return other;
            return new HairlineRoundEndRect(
                Math.Min(XMin, other.XMin), Math.Min(YMin, other.YMin),
                Math.Max(XMax, other.XMax), Math.Max(YMax, other.YMax));
        }

        /// <summary>True when the point lies inside or on this rect; never for a NaN coordinate.</summary>
        internal bool Contains(float x, float y) => x >= XMin && x <= XMax && y >= YMin && y <= YMax;

        /// <summary>This rect grown by <paramref name="by"/> on every side; a negative value insets it.</summary>
        internal HairlineRoundEndRect Pad(float by) => Pad(by, by);

        /// <summary>This rect grown by <paramref name="x"/> left and right and <paramref name="y"/> top and bottom.</summary>
        internal HairlineRoundEndRect Pad(float x, float y) =>
            new HairlineRoundEndRect(XMin - x, YMin - y, XMax + x, YMax + y);
    }

    /// <summary>
    /// #1523 (H3): round-end rules over vanilla's own rects for a runtime-drawn report, XP, fines
    /// and fired frame. Sizes are 1080p pixels
    /// (sheets 32 and 33); every rule takes <c>unit</c>, the view's local units per 1080p pixel, and
    /// works in that view's local space, y up, so the same rule serves any canvas scale. Rects come
    /// from vanilla's live RectTransforms (world corners into the frame's parent), so a consumer that
    /// moves or widens an element is followed. Engine-free.
    /// </summary>
    internal static class HairlineRoundEndLayout
    {
        /// <summary>The report panel's breathing room around content drawn past the vanilla plate.</summary>
        internal const float ReportContentPadPx = 14f;

        /// <summary>The name box's reach left of the player name.</summary>
        internal const float NameBoxLeftPadPx = 11f;

        /// <summary>The gap between a row's name box and its state box (vanilla art: 814 to 830).</summary>
        internal const float RowBoxGapPx = 16f;

        /// <summary>The state box's reach left of the state icon.</summary>
        internal const float StateBoxLeftPadPx = 10f;

        /// <summary>The state box's reach right of the state icon.</summary>
        internal const float StateBoxRightPadPx = 11f;

        /// <summary>A row box's reach above the state icon.</summary>
        internal const float RowBoxTopPadPx = 9f;

        /// <summary>A row box's reach below the state icon.</summary>
        internal const float RowBoxBottomPadPx = 11f;

        /// <summary>Where a notes rule starts, right of the notes' left edge (negative: left of it).</summary>
        internal const float NotesRuleStartPx = -5f;

        /// <summary>Where a notes rule ends, right of the notes' left edge.</summary>
        internal const float NotesRuleEndPx = 312f;

        /// <summary>A footer cell's reach around its value.</summary>
        internal const float FooterCellPadPx = 10f;

        /// <summary>How close to a footer cell's edge an image inside it reaches to count as the cell's frame art.</summary>
        internal const float CellEdgeTolerancePx = 3f;

        /// <summary>A text-holding footer image is a backdrop when it holds one under this share of its area.</summary>
        internal const float BackdropAreaShare = 0.8f;

        /// <summary>The fines divider's inset from the panel's left and right edges.</summary>
        internal const float FinesDividerInsetPx = 60f;

        /// <summary>The fired panel's left edge, left of the right-aligned headline's right edge.</summary>
        internal const float FiredPanelReachLeftPx = 1320f;

        /// <summary>The fired panel's right edge, right of the headline's right edge.</summary>
        internal const float FiredPanelReachRightPx = 20f;

        /// <summary>The fired panel's top, above the headline's centre.</summary>
        internal const float FiredPanelAboveHeadlinePx = 100f;

        /// <summary>The fired panel's bottom, below the reason line's centre.</summary>
        internal const float FiredPanelBelowReasonPx = 60f;

        /// <summary>The fired stats panel's reach around its header and text.</summary>
        internal const float StatsPadPx = 24f;

        /// <summary>A top-aligned label's first line centre below the rect's top, per pixel of font size.</summary>
        internal const float FirstLineCenterEm = 0.6f;

        /// <summary>The smallest share of its stock size a restyled text shrinks to when fitting its stock footprint.</summary>
        internal const float TextFitMinShare = 0.5f;

        /// <summary>How far past its stock footprint a restyled text may reach, as a share of it (measuring noise).</summary>
        internal const float TextFitTolerance = 0.005f;

        /// <summary>The halvings <see cref="FitTextSize"/> runs after its first guess.</summary>
        internal const int TextFitSteps = 6;

        /// <summary>Measures a text at font size <paramref name="size"/>: the width and height it draws.</summary>
        internal delegate void TextMeasure(float size, out float width, out float height);

        /// <summary>
        /// The report's plate: vanilla's backing (<c>EndgameStats/BGBoxes</c>) narrowed to the span of its box
        /// sheet (<c>EndgameStats/Lines</c>) when the two overlap. Vanilla draws both over one rect; a
        /// player-count mod stretches the backing behind the slots it adds (More Company: 2.5× on x) but not
        /// the sheet, and those slots are not the plate. The height stays the backing's, since a consumer may
        /// trim the sheet from below. With no sheet, or one clear of the backing, the backing as it is.
        /// </summary>
        internal static HairlineRoundEndRect ReportPlate(HairlineRoundEndRect backing, HairlineRoundEndRect sheet)
        {
            if (backing.IsEmpty || sheet.IsEmpty)
                return backing;
            float left = Math.Max(backing.XMin, sheet.XMin);
            float right = Math.Min(backing.XMax, sheet.XMax);
            return right > left ? new HairlineRoundEndRect(left, backing.YMin, right, backing.YMax) : backing;
        }

        /// <summary>
        /// The report panel: vanilla's plate (<see cref="ReportPlate"/>) grown to hold everything the
        /// report draws (<paramref name="content"/>, the union of its visible graphics on the canvas, a
        /// slot without row boxes left out) with <see cref="ReportContentPadPx"/> around it, so a
        /// consumer's wider row and a named player seated outside the plate stay inside. Content within
        /// the plate leaves the plate as it is.
        /// </summary>
        internal static HairlineRoundEndRect ReportPanel(HairlineRoundEndRect plate, HairlineRoundEndRect content, float unit) =>
            content.IsEmpty ? plate : plate.Union(content.Pad(ReportContentPadPx * unit));

        /// <summary>
        /// Whether a report graphic counts as content: its centre lies on <paramref name="canvas"/> (the
        /// screen), so a slot a consumer parks far off screen (a player-count mod's spare rows) never
        /// stretches the panel. An empty canvas (none found) admits every graphic.
        /// </summary>
        internal static bool IsOnCanvas(HairlineRoundEndRect rect, HairlineRoundEndRect canvas) =>
            canvas.IsEmpty || canvas.Contains(rect.CenterX, rect.CenterY);

        /// <summary>A report row's state box around its state icon (vanilla art: 830–995 for row 1).</summary>
        internal static HairlineRoundEndRect StateBox(HairlineRoundEndRect symbol, float unit) =>
            new HairlineRoundEndRect(
                symbol.XMin - StateBoxLeftPadPx * unit, symbol.YMin - RowBoxBottomPadPx * unit,
                symbol.XMax + StateBoxRightPadPx * unit, symbol.YMax + RowBoxTopPadPx * unit);

        /// <summary>
        /// A report row's name box: from <see cref="NameBoxLeftPadPx"/> left of the name to
        /// <see cref="RowBoxGapPx"/> short of the state box, as tall as the state box (vanilla art:
        /// 558–814 for row 1).
        /// </summary>
        internal static HairlineRoundEndRect NameBox(HairlineRoundEndRect name, HairlineRoundEndRect symbol, float unit)
        {
            HairlineRoundEndRect state = StateBox(symbol, unit);
            return new HairlineRoundEndRect(
                name.XMin - NameBoxLeftPadPx * unit, state.YMin, state.XMin - RowBoxGapPx * unit, state.YMax);
        }

        /// <summary>
        /// Whether a player slot gets its name and state boxes: one whose name rect is centred inside
        /// vanilla's plate (the baked art boxes its four rows, filled or not), or one showing a name (a
        /// real player a consumer seats outside the plate). A consumer's empty spare slot gets none.
        /// </summary>
        internal static bool DrawsRowBox(HairlineRoundEndRect name, HairlineRoundEndRect plate, bool named) =>
            named || plate.Contains(name.CenterX, name.CenterY);

        /// <summary>
        /// Whether a row's boxes sit wholly below the previous drawn row's, so a rule runs between them;
        /// a slot seated beside the rows (another column) gets none.
        /// </summary>
        internal static bool StacksBelow(HairlineRoundEndRect upperBox, HairlineRoundEndRect lowerBox) =>
            lowerBox.YMax <= upperBox.YMin;

        /// <summary>
        /// The rule between two report rows: halfway between the upper row's boxes and the lower row's,
        /// from <see cref="NotesRuleStartPx"/> to <see cref="NotesRuleEndPx"/> along the upper row's notes.
        /// </summary>
        internal static HairlineRoundEndRect NotesRule(
            HairlineRoundEndRect notes, HairlineRoundEndRect upperBox, HairlineRoundEndRect lowerBox, float unit) =>
            HairlineRoundEndRect.HorizontalSpan(
                notes.XMin + NotesRuleStartPx * unit, notes.XMin + NotesRuleEndPx * unit,
                (upperBox.YMin + lowerBox.YMax) * 0.5f);

        /// <summary>A footer cell around one value (the grade).</summary>
        internal static HairlineRoundEndRect FooterCell(HairlineRoundEndRect value, float unit) =>
            value.Pad(FooterCellPadPx * unit);

        /// <summary>A footer cell around two stacked values (collected over total).</summary>
        internal static HairlineRoundEndRect FooterCell(HairlineRoundEndRect upper, HairlineRoundEndRect lower, float unit) =>
            upper.Union(lower).Pad(FooterCellPadPx * unit);

        /// <summary>
        /// Whether a report graphic lies in the footer band: its centre below <paramref name="bandTop"/>,
        /// the bottom of the lowest row box. A NaN top (no row drawn) has no band.
        /// </summary>
        internal static bool InFooterBand(HairlineRoundEndRect rect, float bandTop) =>
            rect.CenterY < bandTop;

        /// <summary>
        /// Whether <paramref name="holder"/>, a footer-band image holding text, is a backdrop (a strip
        /// behind a consumer's cells) rather than a cell: it holds the centre of <paramref name="other"/>,
        /// another holder under <see cref="BackdropAreaShare"/> of its area. A frame the same size as its
        /// cell is not one.
        /// </summary>
        internal static bool IsBackdrop(HairlineRoundEndRect holder, HairlineRoundEndRect other) =>
            other.Width * other.Height < holder.Width * holder.Height * BackdropAreaShare
            && holder.Contains(other.CenterX, other.CenterY);

        /// <summary>
        /// Whether <paramref name="part"/>, an image inside a footer cell, reaches within
        /// <see cref="CellEdgeTolerancePx"/> of the cell's edge or past it: the cell's own frame art (a
        /// border, a sweep line), which the Hairline cell replaces. An image clear of every edge (an
        /// icon) is content and stays.
        /// </summary>
        internal static bool TouchesEdge(HairlineRoundEndRect cell, HairlineRoundEndRect part, float unit)
        {
            float tolerance = CellEdgeTolerancePx * unit;
            return part.XMin <= cell.XMin + tolerance || part.XMax >= cell.XMax - tolerance
                || part.YMin <= cell.YMin + tolerance || part.YMax >= cell.YMax - tolerance;
        }

        /// <summary>The XP panel: vanilla's header bar and body together.</summary>
        internal static HairlineRoundEndRect XpPanel(HairlineRoundEndRect headerBar, HairlineRoundEndRect body) =>
            headerBar.Union(body);

        /// <summary>The fines divider: across the panel inset <see cref="FinesDividerInsetPx"/>, at vanilla's divider centre.</summary>
        internal static HairlineRoundEndRect FinesDivider(HairlineRoundEndRect panel, float dividerCenterY, float unit) =>
            HairlineRoundEndRect.HorizontalSpan(
                panel.XMin + FinesDividerInsetPx * unit, panel.XMax - FinesDividerInsetPx * unit, dividerCenterY);

        /// <summary>
        /// The fired panel, hung off the right-aligned headline: from <see cref="FiredPanelReachLeftPx"/>
        /// left of its right edge to <see cref="FiredPanelReachRightPx"/> right of it, from
        /// <see cref="FiredPanelAboveHeadlinePx"/> above its centre to <see cref="FiredPanelBelowReasonPx"/>
        /// below the reason line's centre.
        /// </summary>
        internal static HairlineRoundEndRect FiredPanel(HairlineRoundEndRect headline, HairlineRoundEndRect reason, float unit) =>
            new HairlineRoundEndRect(
                headline.XMax - FiredPanelReachLeftPx * unit, reason.CenterY - FiredPanelBelowReasonPx * unit,
                headline.XMax + FiredPanelReachRightPx * unit, headline.CenterY + FiredPanelAboveHeadlinePx * unit);

        /// <summary>The fired stats panel: the header and the stats text together, <see cref="StatsPadPx"/> around them.</summary>
        internal static HairlineRoundEndRect StatsPanel(HairlineRoundEndRect header, HairlineRoundEndRect body, float unit) =>
            header.Union(body).Pad(StatsPadPx * unit);

        /// <summary>
        /// Whether a stock footprint (<see cref="FitsStock"/>) can bound a text: both sides positive and
        /// finite. A text whose stock font measured nothing (no glyphs, no font) keeps its size.
        /// </summary>
        internal static bool IsFootprint(float stockWidth, float stockHeight) =>
            stockWidth > 0f && stockHeight > 0f && !float.IsInfinity(stockWidth) && !float.IsInfinity(stockHeight);

        /// <summary>
        /// Whether a restyled text's drawn size in Hairline's font (<paramref name="width"/> ×
        /// <paramref name="height"/>) keeps within its stock footprint: what the stock font draws at the
        /// same font size and wrap width, give or take <see cref="TextFitTolerance"/>. Vanilla lays its
        /// masks, panels and neighbours round that footprint, not round the text's rect (the fired
        /// headline's rect reaches past its wipe mask; the fired stats lines run past theirs), so a text
        /// inside it is neither clipped nor out of its frame. A NaN size never fits.
        /// </summary>
        internal static bool FitsStock(float width, float height, float stockWidth, float stockHeight) =>
            width <= stockWidth * (1f + TextFitTolerance) && height <= stockHeight * (1f + TextFitTolerance);

        /// <summary>
        /// The first size to try for a text that at <paramref name="size"/> measures <paramref name="width"/>
        /// × <paramref name="height"/> past its stock footprint: <paramref name="size"/> scaled by the tighter
        /// of the two ratios (exact for one line of a monospaced font), never under
        /// <see cref="TextFitMinShare"/> of it nor over it. <paramref name="size"/> itself when the footprint
        /// cannot bound a text (<see cref="IsFootprint"/>) or a ratio is not a number.
        /// </summary>
        internal static float TextFitGuess(float size, float width, float height, float stockWidth, float stockHeight)
        {
            if (!IsFootprint(stockWidth, stockHeight))
                return size;
            float ratio = 1f;
            if (width > 0f)
                ratio = Math.Min(ratio, stockWidth / width);
            if (height > 0f)
                ratio = Math.Min(ratio, stockHeight / height);
            return float.IsNaN(ratio) ? size : size * Math.Max(TextFitMinShare, ratio);
        }

        /// <summary>
        /// The size a restyled text draws at so it keeps within its stock footprint
        /// (<paramref name="stockWidth"/> × <paramref name="stockHeight"/>, measured at
        /// <paramref name="size"/>, its stock size): that size when the text already fits, else the
        /// largest fitting size <paramref name="measure"/> finds from the first guess
        /// (<see cref="TextFitGuess"/>) and <see cref="TextFitSteps"/> halvings of the bracket, never under
        /// <see cref="TextFitMinShare"/> of it (where it stays even if it still does not fit). A footprint
        /// that cannot bound a text (<see cref="IsFootprint"/>), a size that is not positive or no measure
        /// keeps <paramref name="size"/>.
        /// </summary>
        internal static float FitTextSize(float size, float stockWidth, float stockHeight, TextMeasure measure)
        {
            if (measure == null || !(size > 0f) || float.IsInfinity(size) || !IsFootprint(stockWidth, stockHeight))
                return size;

            measure(size, out float width, out float height);
            if (FitsStock(width, height, stockWidth, stockHeight))
                return size;

            float low = size * TextFitMinShare;
            float high = size;
            float probe = TextFitGuess(size, width, height, stockWidth, stockHeight);
            for (int i = 0; i < TextFitSteps; i++)
            {
                measure(probe, out width, out height);
                if (FitsStock(width, height, stockWidth, stockHeight))
                    low = probe;
                else
                    high = probe;
                probe = (low + high) * 0.5f;
            }
            return low;
        }

        private static float NonNegative(float value) => value > 0f && !float.IsInfinity(value) ? value : 0f;
    }
}
