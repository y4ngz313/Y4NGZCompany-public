using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The cells of the Immersive sprite sheet, in the order of <c>hud-sprites.rects.tsv</c>.</summary>
    internal enum VisorTipCell
    {
        White,
        Keycap,
        MouseL,
        MouseR,
        MouseM,
        Ring,
        Stick,
        DpadUp,
        DpadDown,
        DpadLeft,
        DpadRight,
        Trig,
        Pill,
    }

    /// <summary>
    /// One cell of the sheet: its rectangle in texels (origin top left, y down) and the texels at its left and right that
    /// stay whole when the cell is cut in three and only the middle stretches (both 0 for a cell that is not cut).
    /// </summary>
    internal readonly struct VisorTipCellRect
    {
        internal readonly string Name;
        internal readonly int X, Y, W, H;
        internal readonly int BorderLeft, BorderRight;

        internal VisorTipCellRect(string name, int x, int y, int w, int h, int borderLeft, int borderRight)
        {
            Name = name;
            X = x;
            Y = y;
            W = w;
            H = h;
            BorderLeft = borderLeft;
            BorderRight = borderRight;
        }

        internal bool Sliced => BorderLeft > 0 || BorderRight > 0;
    }

    /// <summary>The line a picture stands on, frame px.</summary>
    internal interface IVisorTipLine
    {
        /// <summary>The line's dy/dx, which the picture's text shears along.</summary>
        float Slope { get; }

        /// <summary>The y at <paramref name="x"/> of a text <paramref name="design"/> design px above the line (below when negative).</summary>
        float TextY(float x, float design);

        /// <summary>The y at <paramref name="x"/> of the sprite <paramref name="design"/> design px above the line (below when negative).</summary>
        float SpriteY(float x, float design);
    }

    /// <summary>Quads cut from the sheet, which <see cref="VisorTipSheetGraphic"/> draws.</summary>
    internal interface IVisorTipQuads
    {
        int QuadCount { get; }

        ref readonly VisorTipQuad Quad(int index);
    }

    /// <summary>
    /// The sprite sheet <c>runtime-assets/source/ui-themes/sprites/Immersive/hud-sprites.png</c>: one cell per picture, each
    /// with <see cref="VisorTipsTable.MarginTexels"/> of margin round its ink. The cells are the file
    /// <c>hud-sprites.rects.tsv</c> beside it. A picture's width, text and quads on any line are <see cref="Picture"/>'s.
    /// </summary>
    internal static class VisorTipSheet
    {
        internal const int Width = 512, Height = 256;

        private static readonly VisorTipCellRect[] Rects =
        {
            new VisorTipCellRect("white", 0, 0, 8, 8, 0, 0),
            new VisorTipCellRect("keycap", 14, 4, 84, 84, 32, 32),
            new VisorTipCellRect("mouseL", 102, 4, 70, 84, 0, 0),
            new VisorTipCellRect("mouseR", 176, 4, 70, 84, 0, 0),
            new VisorTipCellRect("mouseM", 250, 4, 70, 84, 0, 0),
            new VisorTipCellRect("ring", 324, 4, 84, 84, 0, 0),
            new VisorTipCellRect("stick", 412, 4, 84, 84, 0, 0),
            new VisorTipCellRect("dpad_up", 14, 92, 84, 84, 0, 0),
            new VisorTipCellRect("dpad_down", 102, 92, 84, 84, 0, 0),
            new VisorTipCellRect("dpad_left", 190, 92, 84, 84, 0, 0),
            new VisorTipCellRect("dpad_right", 278, 92, 84, 84, 0, 0),
            new VisorTipCellRect("trig", 366, 92, 100, 84, 36, 32),
            new VisorTipCellRect("pill", 14, 180, 112, 68, 38, 38),
        };

        internal static int Count => Rects.Length;

        internal static ref readonly VisorTipCellRect Of(VisorTipCell cell) => ref Rects[(int)cell];

        internal static ref readonly VisorTipCellRect At(int index) => ref Rects[index];

        /// <summary>A picture of <paramref name="cell"/> grows round its text, measured in <see cref="TextStyle"/>: a key cap, a trigger, a bumper.</summary>
        internal static bool Measured(VisorTipCell cell) =>
            cell == VisorTipCell.Keycap || cell == VisorTipCell.Trig || cell == VisorTipCell.Pill;

        /// <summary>The style of the text on a picture of <paramref name="cell"/>.</summary>
        internal static ref readonly VisorText TextStyle(VisorTipCell cell)
        {
            switch (cell)
            {
                case VisorTipCell.Ring:
                    return ref VisorTipsTable.Ring;
                case VisorTipCell.Trig:
                case VisorTipCell.Pill:
                    return ref VisorTipsTable.Trigger;
                case VisorTipCell.Stick:
                    return ref VisorTipsTable.Stick;
                default:
                    return ref VisorTipsTable.Key;
            }
        }

        /// <summary>The ink box's width beyond its text for a picture of <paramref name="cell"/> that grows round it (<see cref="Measured"/>); 0 for any other.</summary>
        internal static float Padding(VisorTipCell cell) =>
            cell == VisorTipCell.Keycap ? VisorTipsTable.KeyPadding
            : cell == VisorTipCell.Trig || cell == VisorTipCell.Pill ? VisorTipsTable.TriggerPadding
            : 0f;

        /// <summary>
        /// The ink box's width of a picture of <paramref name="cell"/> whose text, as drawn, is <paramref name="textWidth"/>
        /// px wide: a key cap's text and padding, never under <see cref="VisorTipsTable.CapWidth"/>; a trigger's or bumper's
        /// text and padding; the mouse's width; else the cap width.
        /// </summary>
        internal static float PictureWidth(VisorTipCell cell, float textWidth)
        {
            switch (cell)
            {
                case VisorTipCell.Keycap:
                    return Math.Max(VisorTipsTable.CapWidth, textWidth + VisorTipsTable.KeyPadding);
                case VisorTipCell.MouseL:
                case VisorTipCell.MouseR:
                case VisorTipCell.MouseM:
                    return VisorTipsTable.MouseWidth;
                case VisorTipCell.Trig:
                case VisorTipCell.Pill:
                    return textWidth + VisorTipsTable.TriggerPadding;
                default:
                    return VisorTipsTable.CapWidth;
            }
        }

        /// <summary>
        /// A picture of <paramref name="cell"/> on <paramref name="line"/>, its ink box from <paramref name="left"/> to
        /// <paramref name="right"/>, showing <paramref name="text"/> (null for none) centred on it: the box and text's place,
        /// and its quads written into <paramref name="quads"/> from <paramref name="quadCount"/> on, which moves past them. A
        /// plain cell is one quad; a cell cut in three keeps its end slices' texel width and stretches only the middle.
        /// </summary>
        internal static VisorTipPicture Picture<TLine>(TLine line, VisorTipCell cell, float left, float right, string text,
            VisorTipQuad[] quads, ref int quadCount) where TLine : struct, IVisorTipLine
        {
            bool pill = cell == VisorTipCell.Pill;
            float above = pill ? VisorTipsTable.PillAbove : VisorTipsTable.CapAbove;
            float below = pill ? VisorTipsTable.PillBelow : VisorTipsTable.CapBelow;
            var picture = new VisorTipPicture
            {
                Cell = cell,
                InkLeft = left,
                InkRight = right,
                InkTopLeft = line.SpriteY(left, above),
                InkBottomLeft = line.SpriteY(left, -below),
                InkTopRight = line.SpriteY(right, above),
                InkBottomRight = line.SpriteY(right, -below),
            };

            if (text != null)
            {
                ref readonly VisorText style = ref TextStyle(cell);
                float lift = pill ? VisorTipsTable.BumperTextLift : cell == VisorTipCell.Stick ? VisorTipsTable.StickTextLift : 0f;
                float centre = (left + right) / 2f;
                picture.Text = new VisorTipText
                {
                    Text = text,
                    X = centre,
                    Y = line.TextY(centre, lift),
                    Slope = line.Slope,
                    Cap = style.Cap,
                    Spacing = style.Spacing,
                    Level = style.Level,
                    Align = VisorAlign.Centre,
                };
            }

            picture.FirstQuad = quadCount;
            ref readonly VisorTipCellRect rect = ref Of(cell);
            float margin = VisorTipsTable.MarginTexels * VisorTipsTable.TexelPx;
            float x0 = left - margin;
            float x1 = right + margin;
            float cellAbove = above + VisorTipsTable.MarginDesign;
            float cellBelow = below + VisorTipsTable.MarginDesign;
            if (!rect.Sliced)
            {
                AddQuad(line, quads, ref quadCount, x0, x1, cellAbove, cellBelow, rect.X, rect.X + rect.W, rect.Y, rect.Y + rect.H);
            }
            else
            {
                float a = x0 + rect.BorderLeft * VisorTipsTable.TexelPx;
                float b = x1 - rect.BorderRight * VisorTipsTable.TexelPx;
                int u1 = rect.X + rect.BorderLeft;
                int u2 = rect.X + rect.W - rect.BorderRight;
                AddQuad(line, quads, ref quadCount, x0, a, cellAbove, cellBelow, rect.X, u1, rect.Y, rect.Y + rect.H);
                AddQuad(line, quads, ref quadCount, a, b, cellAbove, cellBelow, u1, u2, rect.Y, rect.Y + rect.H);
                AddQuad(line, quads, ref quadCount, b, x1, cellAbove, cellBelow, u2, rect.X + rect.W, rect.Y, rect.Y + rect.H);
            }

            picture.QuadCount = quadCount - picture.FirstQuad;
            return picture;
        }

        private static void AddQuad<TLine>(TLine line, VisorTipQuad[] quads, ref int quadCount, float x0, float x1, float above,
            float below, float u0, float u1, float v0, float v1) where TLine : struct, IVisorTipLine
        {
            quads[quadCount++] = new VisorTipQuad
            {
                X0 = x0,
                X1 = x1,
                TopY0 = line.SpriteY(x0, above),
                BottomY0 = line.SpriteY(x0, -below),
                TopY1 = line.SpriteY(x1, above),
                BottomY1 = line.SpriteY(x1, -below),
                U0 = u0,
                V0 = v0,
                U1 = u1,
                V1 = v1,
            };
        }
    }

    /// <summary>
    /// A straight line a frame picture stands on, frame px: through (<c>x0</c>, <c>y0</c>) at a slope, a design px of the
    /// approved picture <see cref="VisorFrameHotbarBars.DesignDown"/> frame px down; a sprite stands on it with no lift.
    /// </summary>
    internal readonly struct VisorStraightLine : IVisorTipLine
    {
        private readonly float _x0, _y0, _slope;

        internal VisorStraightLine(float x0, float y0, float slope)
        {
            _x0 = x0;
            _y0 = y0;
            _slope = slope;
        }

        public float Slope => _slope;

        public float TextY(float x, float design) => _y0 + _slope * (x - _x0) - design * VisorFrameHotbarBars.DesignDown;

        public float SpriteY(float x, float design) => TextY(x, design);
    }

    /// <summary>
    /// One bound control's picture outside the control tips (a pull prompt's reload key, the throwable slot's throw key):
    /// the label another mod writes, without brackets, read as <see cref="VisorTipKey"/> reads a token with no path, its
    /// ink box on a <see cref="VisorStraightLine"/>, its measured text cut to fit a box narrower than its whole width.
    /// Without the sheet it is its label alone in capitals in the key cap's style. Engine-free; <see cref="SetLabel"/> reads
    /// and measures the key again only when the label (by reference, then by value), its path, the pad flag or the sheet
    /// flag changes, and <see cref="Lay"/> cuts the text again only when the width changes.
    /// </summary>
    internal sealed class VisorKeyPicture : IVisorTipQuads
    {
        private readonly VisorTipQuad[] _quads = new VisorTipQuad[3];
        private string _label;
        private string _path;
        private bool _pad;
        private bool _sheet;
        private bool _read;
        private bool _shown;
        private VisorTipCell _cell;
        private string _whole; // the text at the whole width, cut to VisorTipsTable.KeyTextMaxWidth; null for none
        private float _width;
        private float _minWidth;
        private float _laidWidth = float.NaN;
        private string _text; // the text as last laid
        private int _quadCount;
        private VisorTipText _place;

        /// <summary>The label shows a picture, or without the sheet its text.</summary>
        internal bool Shown => _shown;

        /// <summary>The picture's cell; a key cap's text alone without the sheet.</summary>
        internal VisorTipCell Cell => _cell;

        /// <summary>The ink box's width with the whole text, frame px; 0 while none shows.</summary>
        internal float Width => _width;

        /// <summary>
        /// The narrowest ink box <see cref="Lay"/> fits the text to: an ellipsis alone, or the whole width for a picture
        /// whose text is not measured.
        /// </summary>
        internal float MinWidth => _minWidth;

        /// <summary>The text as laid and its place; its Text is null with none.</summary>
        internal ref readonly VisorTipText Text => ref _place;

        public int QuadCount => _quadCount;

        public ref readonly VisorTipQuad Quad(int index) => ref _quads[index];

        /// <summary>The text's style: its cell's, a key cap's without the sheet.</summary>
        internal ref readonly VisorText Style()
        {
            if (_sheet)
                return ref VisorTipSheet.TextStyle(_cell);
            return ref VisorTipsTable.Key;
        }

        /// <summary>
        /// The bound control's <paramref name="label"/> (null or blank: none) and its control <paramref name="path"/> (null:
        /// the label alone), read while the player plays on a controller (<paramref name="pad"/>), with or without the
        /// <paramref name="sheet"/>, and measured with <paramref name="measure"/> (<paramref name="ellipsis"/> ends a cut
        /// text); true when it was read again, so the caller lays it again.
        /// </summary>
        internal bool SetLabel(string label, bool pad, bool sheet, VisorTextWidth measure, string ellipsis, string path = null)
        {
            if (_read && pad == _pad && sheet == _sheet
                && (ReferenceEquals(label, _label) || string.Equals(label, _label, StringComparison.Ordinal))
                && (ReferenceEquals(path, _path) || string.Equals(path, _path, StringComparison.Ordinal)))
            {
                _label = label;
                _path = path;
                return false;
            }

            _read = true;
            _label = label;
            _path = path;
            _pad = pad;
            _sheet = sheet;
            _laidWidth = float.NaN;
            if (sheet)
            {
                VisorTipKey key = VisorTipKey.Of(label, path, pad);
                _shown = key.Shown;
                _cell = key.Cell;
                _whole = key.Text;
            }
            else
            {
                _shown = !string.IsNullOrWhiteSpace(label);
                _cell = VisorTipCell.Keycap;
                _whole = _shown ? label.ToUpperInvariant() : null;
            }

            if (!_shown)
            {
                _whole = null;
                _width = _minWidth = 0f;
                return true;
            }

            bool measured = _whole != null && (!sheet || VisorTipSheet.Measured(_cell));
            float text = 0f;
            if (measured)
            {
                text = measure(_whole, Style());
                if (text > VisorTipsTable.KeyTextMaxWidth)
                {
                    _whole = VisorTopRightModel.Cut(_whole, VisorTipsTable.KeyTextMaxWidth, Style(), measure, ellipsis);
                    text = VisorTipsTable.KeyTextMaxWidth;
                }
            }

            _width = Box(text);
            _minWidth = measured ? Math.Min(_width, Box(measure(ellipsis, Style()))) : _width;
            return true;
        }

        /// <summary>
        /// Lays the picture with its ink box from <paramref name="left"/>, <paramref name="width"/> wide (never under
        /// <see cref="MinWidth"/>), on the straight line through (<paramref name="x0"/>, <paramref name="y0"/>) at
        /// <paramref name="slope"/>: its quads with the sheet and its text centred on the box, cut with
        /// <paramref name="ellipsis"/> to fit a box narrower than <see cref="Width"/>. Nothing while none shows.
        /// </summary>
        internal void Lay(float left, float width, float x0, float y0, float slope, VisorTextWidth measure, string ellipsis)
        {
            _quadCount = 0;
            _place = default;
            if (!_shown)
                return;

            width = Math.Max(width, _minWidth);
            if (width != _laidWidth)
            {
                _laidWidth = width;
                _text = width < _width && _whole != null
                    ? VisorTopRightModel.Cut(_whole, width - (_sheet ? VisorTipSheet.Padding(_cell) : 0f), Style(), measure, ellipsis)
                    : _whole;
            }

            var line = new VisorStraightLine(x0, y0, slope);
            if (_sheet)
            {
                _place = VisorTipSheet.Picture(line, _cell, left, left + width, _text, _quads, ref _quadCount).Text;
                return;
            }

            ref readonly VisorText style = ref VisorTipsTable.Key;
            float centre = left + width / 2f;
            _place = new VisorTipText
            {
                Text = _text,
                X = centre,
                Y = line.TextY(centre, 0f),
                Slope = slope,
                Cap = style.Cap,
                Spacing = style.Spacing,
                Level = style.Level,
                Align = VisorAlign.Centre,
            };
        }

        // The ink box round a text `text` px wide: the cell's with the sheet, the text alone without it.
        private float Box(float text) => _sheet ? VisorTipSheet.PictureWidth(_cell, text) : text;
    }
}
