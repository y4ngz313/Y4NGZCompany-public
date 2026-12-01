using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>One text of the column: <see cref="X"/> and <see cref="Y"/> are the anchor on the text's baseline, frame px.</summary>
    internal struct VisorTipText
    {
        internal string Text;
        internal float X, Y; // the anchor for Align (the right end of a label, the centre of a picture's text) and the baseline's y there
        internal float Slope; // the baseline's dy/dx; the text shears along it
        internal float Cap, Spacing, Level;
        internal VisorAlign Align;
    }

    /// <summary>
    /// One quad of a picture, frame px: vertical sides at <see cref="X0"/> and <see cref="X1"/>, a top and a bottom edge that
    /// follow the row line (a trapezoid), and the sheet texels it shows (origin top left, y down; U0, V0 the top left).
    /// </summary>
    internal struct VisorTipQuad
    {
        internal float X0, X1;
        internal float TopY0, BottomY0, TopY1, BottomY1; // the y of both edges at X0 and at X1
        internal float U0, V0, U1, V1;

        internal float TopAt(float x) => TopY0 + (TopY1 - TopY0) * (x - X0) / (X1 - X0);

        internal float BottomAt(float x) => BottomY0 + (BottomY1 - BottomY0) * (x - X0) / (X1 - X0);
    }

    /// <summary>
    /// A picture on a row: the sheet cell, its ink box (what the key shows, without the cell's margin for the dark edge), its
    /// text and its quads, which are <see cref="VisorTipColumn.Quad"/> from <see cref="FirstQuad"/> on.
    /// </summary>
    internal struct VisorTipPicture
    {
        internal VisorTipCell Cell;
        internal float InkLeft, InkRight;
        internal float InkTopLeft, InkBottomLeft, InkTopRight, InkBottomRight; // the ink box's top and bottom y at InkLeft and at InkRight
        internal VisorTipText Text; // Text.Text is null for a picture with no text
        internal int FirstQuad, QuadCount;

        internal float InkTop(float x) => InkTopLeft + (InkTopRight - InkTopLeft) * (x - InkLeft) / (InkRight - InkLeft);

        internal float InkBottom(float x) => InkBottomLeft + (InkBottomRight - InkBottomLeft) * (x - InkLeft) / (InkRight - InkLeft);
    }

    /// <summary>One row of the column: its label, drawn right-aligned, and the picture to its right when it has one.</summary>
    internal struct VisorTipRow
    {
        internal int FromBottom; // 0 on the bottom row
        internal VisorTipText Label; // capitals, cut to VisorTipsTable.LabelMaxWidth; X is its right end
        internal float LabelWidth; // the cut text's measured width, so its left end is Label.X - LabelWidth
        internal bool HasPicture;
        internal VisorTipPicture Picture;
    }

    /// <summary>
    /// The Immersive control tips column, engine-free but for the <c>Color</c> of <see cref="PictureTint"/>: up to
    /// <see cref="VisorTipsTable.MaxRows"/> rows drawn right-aligned
    /// down the visor's lower right, each a capitalised label and, to its right, the picture of the key or button the player
    /// has bound, cut from the sprite sheet. The first row is the top one and the last sits on the bottom row line, so a
    /// line appended to the set moves every earlier row up one. The numbers are <see cref="VisorTipsTable"/>'s; the
    /// pictures, in <see cref="VisorTipKey"/> and <see cref="VisorTipSheet"/>.
    /// <para>
    /// The caller hands the set each time the overlay replays, as <see cref="Set"/>. A set equal to the last (the same labels,
    /// tokens, paths, hold and pad flags, the same count, measure, ellipsis and sheet flag) changes nothing and
    /// <see cref="Set"/> returns false, with no allocation, so the renderer rebuilds its quads and measures its texts only when
    /// it returns true; <see cref="Version"/> moves with it. A changed set is laid out again, which allocates only the
    /// capitalised, cut and hold-marked texts. Row places are in <see cref="Row"/> (top first), the quads of every picture in
    /// <see cref="Quad"/>, the area the column covers in <see cref="Bounds"/>. No alpha enters any of them: the column
    /// draws at one group alpha, <see cref="GroupAlpha"/>, and its pictures at one tint, <see cref="PictureTint"/>.
    /// </para>
    /// </summary>
    internal sealed class VisorTipColumn : IVisorTipQuads
    {
        internal const int MaxQuads = VisorTipsTable.MaxRows * 3;

        private struct Input
        {
            internal string Label, Token, Path;
            internal bool Hold, Pad;
        }

        private readonly VisorTipRow[] _rows = new VisorTipRow[VisorTipsTable.MaxRows];
        private readonly VisorTipQuad[] _quads = new VisorTipQuad[MaxQuads];
        private Input[] _current = new Input[VisorTipsTable.MaxRows];
        private Input[] _pending = new Input[VisorTipsTable.MaxRows];
        private int _count;
        private VisorTextWidth _measure;
        private string _ellipsis;
        private bool _sheet;
        private int _quadCount;
        private float _left, _top, _right, _bottom;

        /// <summary>Moves each time <see cref="Set"/> lays out a changed set.</summary>
        internal int Version { get; private set; }

        /// <summary>The rows laid out, 0 to <see cref="VisorTipsTable.MaxRows"/>.</summary>
        internal int Count => _count;

        /// <summary>The quads of all pictures laid out.</summary>
        public int QuadCount => _quadCount;

        /// <summary>Row <paramref name="index"/>, 0 the top row.</summary>
        internal ref readonly VisorTipRow Row(int index) => ref _rows[index];

        public ref readonly VisorTipQuad Quad(int index) => ref _quads[index];

        // ----------------------------------------------------------------------------------------------------- the row lines

        /// <summary>The slope dy/dx of row <paramref name="fromBottom"/>'s line.</summary>
        internal static float Slope(int fromBottom) => VisorTipsTable.BottomSlope - VisorTipsTable.SlopeStep * fromBottom;

        /// <summary>The distance between two rows' lines at <paramref name="x"/>.</summary>
        internal static float Pitch(float x) => VisorTipsTable.RowPitch + VisorTipsTable.SlopeStep * (x - VisorTipsTable.LineAnchorX);

        /// <summary>The y of row <paramref name="fromBottom"/>'s line at <paramref name="x"/>.</summary>
        internal static float BaselineY(int fromBottom, float x) =>
            VisorTipsTable.BottomBaseline - VisorTipsTable.RowPitch * fromBottom + Slope(fromBottom) * (x - VisorTipsTable.LineAnchorX);

        // The y at x of a design offset above the line (below it when negative): a design px is CapHeight / CapDesign frame px
        // at the right edge and follows the pitch along the line.
        private static float Above(int fromBottom, float x, float design) =>
            BaselineY(fromBottom, x)
            - design * (VisorTipsTable.CapHeight / VisorTipsTable.CapDesign) * (Pitch(x) / VisorTipsTable.RowPitchAtEdge);

        // Row `fromBottom`'s line, which its picture stands on: a sprite stands VisorTipsTable.SpriteLift above a text.
        private readonly struct RowLine : IVisorTipLine
        {
            private readonly int _fromBottom;

            internal RowLine(int fromBottom) => _fromBottom = fromBottom;

            public float Slope => VisorTipColumn.Slope(_fromBottom);

            public float TextY(float x, float design) => Above(_fromBottom, x, design);

            public float SpriteY(float x, float design) => Above(_fromBottom, x, design) - VisorTipsTable.SpriteLift;
        }

        // ------------------------------------------------------------------------------------------------------------ alpha

        /// <summary>
        /// The product of the overlay's entrance fade and idle fade, each only while
        /// <see cref="VisorTipsTable.FollowsEntranceFade"/> and <see cref="VisorTipsTable.FollowsIdleFade"/> switch it on.
        /// </summary>
        internal static float Alpha(float entrance, float idle) =>
            Alpha(entrance, idle, VisorTipsTable.FollowsEntranceFade, VisorTipsTable.FollowsIdleFade);

        internal static float Alpha(float entrance, float idle, bool followsEntrance, bool followsIdle) =>
            (followsEntrance ? entrance : 1f) * (followsIdle ? idle : 1f);

        /// <summary>
        /// The alpha the renderer writes on the column's group: <paramref name="layer"/>, the ControlTips prefab layer's alpha,
        /// times the HUD opacity, taken once, of <see cref="Alpha(float, float)"/> of the overlay's two fades as the Idle Fade
        /// "Control tips" row shows it (<paramref name="idleRow"/>; awake, it is that product itself).
        /// </summary>
        internal static float GroupAlpha(float layer, float entrance, float idle, ControlTipIdle idleRow) =>
            layer * HudOpacity.Apply(idleRow.Effective(Alpha(entrance, idle)));

        /// <summary>
        /// The one tint every picture takes: the frame's ink colour at <see cref="VisorTipsTable.PictureLevel"/>, over the
        /// sheet's pixels, which hold the ink's alpha <see cref="VisorTipsTable.SheetInkAlpha"/> already.
        /// </summary>
        internal static UnityEngine.Color PictureTint => VisorFrameSpriteInk.Tint(VisorTipsTable.PictureLevel);

        // ------------------------------------------------------------------------------------------------------------ input

        /// <summary>Forgets the measure, so the next <see cref="Set"/> lays the rows out again: for a renderer whose font changed.</summary>
        internal void Reset() => _measure = null;

        /// <summary>
        /// Lays out the column from <paramref name="count"/> rows of <paramref name="rows"/> from <paramref name="start"/>, top
        /// first (rows the array does not hold are not read); true when the set differs from the last. A row with neither a
        /// label nor a token is no row and the rows above it close up; rows past <see cref="VisorTipsTable.MaxRows"/> are
        /// dropped. A row with no token, or a token with nothing to show (an empty token behind a known path), is its label
        /// alone; a row with a token and no label is its picture alone, at the right edge. A hold row's label ends in
        /// <c>(HOLD)</c>, before any picture (the mark alone for a row with no label), and a label too long for both is cut,
        /// never the mark. <paramref name="measure"/> measures a text's width; <paramref name="ellipsis"/> ends a cut text.
        /// Without <paramref name="sheet"/> (the bundle lacks the sprite sheet) no row has a picture and the model writes each row's
        /// line itself, as the game wrote it: <c>LABEL : [TOKEN]</c>, with <c>(HOLD)</c> after it for a hold row, in capitals,
        /// <c>[TOKEN]</c> for a row with no label, or <c>LABEL</c> alone for a row with no token. The line is built only when
        /// the set changes. The rows' cursor flag is not read.
        /// </summary>
        internal bool Set(ControlTipRow[] rows, int start, int count, VisorTextWidth measure, string ellipsis, bool sheet)
        {
            if (measure == null)
                throw new ArgumentNullException(nameof(measure));

            int pending = 0;
            int end = rows == null ? 0 : Math.Min(start + count, rows.Length);
            for (int i = Math.Max(start, 0); i < end && pending < VisorTipsTable.MaxRows; i++)
            {
                ref readonly ControlTipRow row = ref rows[i];
                if (string.IsNullOrWhiteSpace(row.Label) && string.IsNullOrWhiteSpace(row.Token))
                    continue;

                ref Input input = ref _pending[pending++];
                input.Label = row.Label;
                input.Token = row.Token;
                input.Path = row.Path;
                input.Hold = row.Hold;
                input.Pad = row.Pad;
            }

            ellipsis = ellipsis ?? string.Empty;
            if (Same(pending, measure, ellipsis, sheet))
                return false;

            Input[] older = _current;
            _current = _pending;
            _pending = older;
            _count = pending;
            _measure = measure;
            _ellipsis = ellipsis;
            _sheet = sheet;
            Layout();
            Version++;
            return true;
        }

        private bool Same(int pending, VisorTextWidth measure, string ellipsis, bool sheet)
        {
            if (pending != _count || measure != _measure || sheet != _sheet || !string.Equals(ellipsis, _ellipsis, StringComparison.Ordinal))
                return false;

            for (int i = 0; i < _count; i++)
            {
                ref Input a = ref _current[i];
                ref Input b = ref _pending[i];
                if (a.Pad != b.Pad || a.Hold != b.Hold || !string.Equals(a.Label, b.Label, StringComparison.Ordinal)
                    || !string.Equals(a.Token, b.Token, StringComparison.Ordinal) || !string.Equals(a.Path, b.Path, StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        // ---------------------------------------------------------------------------------------------------------- layout

        private void Layout()
        {
            _quadCount = 0;
            _left = _top = float.MaxValue;
            _right = _bottom = float.MinValue;
            for (int i = 0; i < _count; i++)
            {
                int k = _count - 1 - i;
                ref Input input = ref _current[i];
                ref VisorTipRow row = ref _rows[i];
                row = default;
                row.FromBottom = k;

                VisorTipKey key = _sheet ? VisorTipKey.Of(input.Token, input.Path, input.Pad) : VisorTipKey.None;
                float right = VisorTipsTable.RightEdge;
                if (key.Shown)
                {
                    row.HasPicture = true;
                    row.Picture = Place(k, key);
                    right = row.Picture.InkLeft - VisorTipsTable.LabelGap;
                }

                string line = Line(in input).ToUpperInvariant();
                string text = _sheet && input.Hold
                    ? HoldLabel(line)
                    : VisorTopRightModel.Cut(line, VisorTipsTable.LabelMaxWidth, VisorTipsTable.Label, _measure, _ellipsis);
                row.Label = new VisorTipText
                {
                    Text = text,
                    X = right,
                    Y = BaselineY(k, right),
                    Slope = Slope(k),
                    Cap = VisorTipsTable.Label.Cap,
                    Spacing = VisorTipsTable.Label.Spacing,
                    Level = VisorTipsTable.Label.Level,
                    Align = VisorAlign.Right,
                };
                row.LabelWidth = text.Length == 0 ? 0f : _measure(text, VisorTipsTable.Label);
                Cover(in row);
            }
        }

        // The text of a row's label before it is capitalised and cut: with the sheet the label; without it the line as the game
        // wrote it.
        private string Line(in Input input)
        {
            bool token = !string.IsNullOrWhiteSpace(input.Token);
            string label = string.IsNullOrWhiteSpace(input.Label) ? string.Empty : input.Label;
            if (_sheet || !token)
                return label;

            string tail = input.Hold ? "] " + VisorTipsTable.HoldSuffix : "]";
            return label.Length == 0 ? string.Concat("[", input.Token, tail) : string.Concat(label, " : [", input.Token, tail);
        }

        // A hold row's label with the sheet, beside its picture or alone: the label and VisorTipsTable.HoldSuffix after a
        // space, the suffix alone with no label. The label is cut to what the suffix leaves of VisorTipsTable.LabelMaxWidth,
        // the suffix's share measured as the width it adds to the whole label, so the suffix is never the part cut.
        private string HoldLabel(string label)
        {
            if (label.Length == 0)
                return VisorTipsTable.HoldSuffix;

            const string suffix = " " + VisorTipsTable.HoldSuffix;
            float added = _measure(label + suffix, VisorTipsTable.Label) - _measure(label, VisorTipsTable.Label);
            return VisorTopRightModel.Cut(label, VisorTipsTable.LabelMaxWidth - added, VisorTipsTable.Label, _measure, _ellipsis) + suffix;
        }

        private VisorTipPicture Place(int k, in VisorTipKey key)
        {
            string text = key.Text;
            float width = WidthOf(key.Cell, ref text);
            float right = VisorTipsTable.RightEdge;
            return VisorTipSheet.Picture(new RowLine(k), key.Cell, right - width, right, text, _quads, ref _quadCount);
        }

        // The width of a picture of the cell: a word's text (cut to VisorTipsTable.KeyTextMaxWidth when longer) and the padding.
        private float WidthOf(VisorTipCell cell, ref string text) =>
            VisorTipSheet.PictureWidth(cell, VisorTipSheet.Measured(cell) ? TextWidth(ref text, VisorTipSheet.TextStyle(cell)) : 0f);

        // The width of <text> in <style>; a text wider than VisorTipsTable.KeyTextMaxWidth is cut to it and takes that width.
        private float TextWidth(ref string text, in VisorText style)
        {
            float width = _measure(text, style);
            if (width <= VisorTipsTable.KeyTextMaxWidth)
                return width;

            text = VisorTopRightModel.Cut(text, VisorTipsTable.KeyTextMaxWidth, style, _measure, _ellipsis);
            return VisorTipsTable.KeyTextMaxWidth;
        }

        // ---------------------------------------------------------------------------------------------------------- bounds

        // A row's ink: its label from its cap height to its baseline, its picture's ink box.
        private void Cover(in VisorTipRow row)
        {
            if (row.LabelWidth > 0f)
            {
                float right = row.Label.X;
                float left = right - row.LabelWidth;
                float yLeft = BaselineY(row.FromBottom, left);
                float yRight = BaselineY(row.FromBottom, right);
                Grow(left, Math.Min(yLeft, yRight) - row.Label.Cap, right, Math.Max(yLeft, yRight));
            }

            if (row.HasPicture)
            {
                ref readonly VisorTipPicture p = ref row.Picture;
                Grow(p.InkLeft, Math.Min(p.InkTopLeft, p.InkTopRight), p.InkRight, Math.Max(p.InkBottomLeft, p.InkBottomRight));
            }
        }

        private void Grow(float left, float top, float right, float bottom)
        {
            _left = Math.Min(_left, left);
            _top = Math.Min(_top, top);
            _right = Math.Max(_right, right);
            _bottom = Math.Max(_bottom, bottom);
        }

        /// <summary>
        /// The rectangle the rows that are up cover, for the light's cover: the ink's (<see cref="Ink"/>) grown by
        /// <see cref="VisorTipsTable.CoverMargin"/>. False, and all zero, with no rows: the renderer drops its cover.
        /// </summary>
        internal bool Bounds(out float left, out float top, out float right, out float bottom)
        {
            if (!Ink(out left, out top, out right, out bottom))
                return false;

            left -= VisorTipsTable.CoverMargin;
            top -= VisorTipsTable.CoverMargin;
            right += VisorTipsTable.CoverMargin;
            bottom += VisorTipsTable.CoverMargin;
            return true;
        }

        /// <summary>
        /// The ink of the rows that are up, with no margin: the labels' ink's left edge to the pictures' right edge, the top
        /// row's picture top to the bottom row's picture bottom. False, and all zero, with no rows.
        /// </summary>
        internal bool Ink(out float left, out float top, out float right, out float bottom)
        {
            if (_count == 0)
            {
                left = top = right = bottom = 0f;
                return false;
            }

            left = _left;
            top = _top;
            right = _right;
            bottom = _bottom;
            return true;
        }
    }
}
