using System;
using System.Globalization;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's desk-sale receipt: what each text says, where it sits and how the receipt fades, from the sale's
    /// <see cref="DeskSaleSnapshot"/> and the credits paid. Places are flat frame px (<see cref="VisorDeskReceiptTable"/>); the
    /// drawer bends each row onto the glass with <see cref="VisorGlassBend"/>, and <see cref="BoxLeft"/> to
    /// <see cref="BoxBottom"/> are already bent.
    /// <para>
    /// <b>Texts.</b> PAYCHECK, and at the right the number of objects sold (<c>1 ITEM SOLD</c>, <c>18 ITEMS SOLD</c>). One row
    /// per line of the snapshot (<see cref="DeskSaleSnapshot.GetLine"/>) in its order, at most <see cref="Rows"/>: the name in
    /// capitals with its line breaks as spaces, its <c>×N</c> and its summed value; a line that earns no credits has its
    /// name and <c>×N</c> dimmed and NOT CREDITED for its value. A receipt of more lines adds one <c>+N MORE</c> line for
    /// the N not shown, with no value. Then TOTAL and the credits paid. Nothing scrolls.
    /// </para>
    /// <para>
    /// <b>Cuts.</b> The font is monospace, so n letters of a text are <c>n * advancePerCap * cap + (n - 1) * spacing</c> wide;
    /// the drawer measures <c>advancePerCap</c> once (<see cref="SetFont"/>). A name ends at least
    /// <see cref="VisorDeskReceiptTable.TextGap"/> before its row's <c>×N</c>: one that would come nearer keeps the whole
    /// characters that leave room for the ellipsis (and for the single-glyph ellipsis's dots past its cell) and ends in it.
    /// </para>
    /// <para>
    /// <b>Life.</b> <see cref="Set"/> starts a receipt hidden. <see cref="Show"/> fades it in over
    /// <see cref="VisorDeskReceiptTable.FadeInSeconds"/>, it holds still, and <see cref="Hide"/> fades it out over
    /// <see cref="FadeOutSeconds"/>, the receipt's hide lead, so it is gone as the receipt's lifetime ends. While not visible
    /// (a round reset, an expired or missing receipt, a hidden HUD) its alpha is 0 at once, and a frame it stays hidden
    /// has no work (<see cref="SetVisible"/>). Engine-free; <see cref="Set"/> builds every string once per receipt and the
    /// per-frame members allocate nothing.
    /// </para>
    /// </summary>
    internal sealed class VisorDeskReceiptModel
    {
        internal const string PaycheckText = "PAYCHECK";
        internal const string TotalText = "TOTAL";
        internal const string NotCreditedText = "NOT CREDITED";
        internal const int Rows = VisorDeskReceiptTable.Rows;
        internal const float FadeOutSeconds = DeskSaleReceiptModel.HideLeadSeconds;

        private readonly string[] _rawNames = new string[Rows]; // in capitals, before the cut
        private readonly string[] _names = new string[Rows];
        private readonly string[] _counts = new string[Rows];
        private readonly string[] _values = new string[Rows];
        private readonly bool[] _credited = new bool[Rows];
        private DeskSaleSnapshot _snapshot;
        private int _rows;
        private string _sold = string.Empty;
        private string _more = string.Empty;
        private string _total = string.Empty;
        private float _advance = ImmersiveStyle.DefaultAdvancePerCap;
        private string _ellipsis = "\u2026";
        private float _boxLeft, _boxTop, _boxRight, _boxBottom;
        private bool _visible;
        private float _shownAt = float.NaN; // the Show cue's time, NaN before it
        private float _hiddenAt = float.NaN; // the Hide cue's time, NaN before it

        internal VisorDeskReceiptModel()
        {
            for (int i = 0; i < Rows; i++)
                _rawNames[i] = _names[i] = _counts[i] = _values[i] = string.Empty;
        }

        /// <summary>A receipt is set: the texts below say something.</summary>
        internal bool HasReceipt => _snapshot != null;

        /// <summary>The item rows drawn, 0 to <see cref="Rows"/>.</summary>
        internal int RowCount => _rows;

        /// <summary>The number of objects sold, at the heading's right; empty without a receipt.</summary>
        internal string Sold => _sold;

        /// <summary>Row <paramref name="row"/>'s name, cut to its room.</summary>
        internal string Name(int row) => _names[row];

        /// <summary>Row <paramref name="row"/>'s <c>×N</c>.</summary>
        internal string Count(int row) => _counts[row];

        /// <summary>Row <paramref name="row"/>'s value column: its summed value, or NOT CREDITED (<see cref="Credited"/>).</summary>
        internal string Value(int row) => _values[row];

        /// <summary>
        /// Row <paramref name="row"/>'s line earned credits: its value prints in the value's style. Otherwise its name and
        /// <c>×N</c> are dimmed and its value column says NOT CREDITED in the note's style.
        /// </summary>
        internal bool Credited(int row) => _credited[row];

        /// <summary>Row <paramref name="row"/>'s name level.</summary>
        internal float NameLevel(int row) => _credited[row] ? VisorDeskReceiptTable.NameLevel : VisorDeskReceiptTable.UncreditedLevel;

        /// <summary>Row <paramref name="row"/>'s <c>×N</c> level.</summary>
        internal float CountLevel(int row) => _credited[row] ? VisorDeskReceiptTable.CountLevel : VisorDeskReceiptTable.UncreditedLevel;

        /// <summary><c>+N MORE</c> for the lines past <see cref="Rows"/>; empty when every line has its row.</summary>
        internal string More => _more;

        /// <summary>The credits paid, at TOTAL's right.</summary>
        internal string Total => _total;

        // ----------------------------------------------------------------------------------------------------- content

        /// <summary>
        /// The frame font's advance per px of cap, measured once by the drawer, and the ellipsis it draws (<c>…</c>, or
        /// <c>...</c> when the font has none): every name is cut again.
        /// </summary>
        internal void SetFont(float advancePerCap, string ellipsis)
        {
            if (advancePerCap == _advance && string.Equals(ellipsis, _ellipsis, StringComparison.Ordinal))
                return;
            _advance = advancePerCap;
            _ellipsis = ellipsis;
            Lay();
        }

        /// <summary>
        /// A new receipt: the sale's lines (<paramref name="snapshot"/>, null for none) and the credits paid as the HUD wrote
        /// them (<paramref name="total"/>). Every text is built here, and the receipt waits hidden for its <see cref="Show"/>.
        /// </summary>
        internal void Set(DeskSaleSnapshot snapshot, string total)
        {
            _snapshot = snapshot;
            int lines = snapshot != null ? snapshot.LineCount : 0;
            _rows = Math.Min(lines, Rows);
            for (int i = 0; i < Rows; i++)
            {
                if (i < _rows)
                {
                    DeskSaleLine line = snapshot.GetLine(i);
                    _rawNames[i] = NameText(line.Name);
                    _counts[i] = "\u00d7" + line.Count.ToString(CultureInfo.InvariantCulture);
                    _credited[i] = line.EarnsCredits;
                    _values[i] = ValueText(line);
                }
                else
                {
                    _rawNames[i] = _names[i] = _counts[i] = _values[i] = string.Empty;
                    _credited[i] = true;
                }
            }

            _sold = snapshot != null ? SoldText(snapshot.ItemCount) : string.Empty;
            _more = lines > Rows ? MoreText(lines - Rows) : string.Empty;
            _total = snapshot != null ? total ?? string.Empty : string.Empty;
            _shownAt = _hiddenAt = float.NaN;
            Lay();
        }

        // The heading's count is of the objects sold, not of the lines.
        private static string SoldText(int items) =>
            items.ToString(CultureInfo.InvariantCulture) + (items == 1 ? " ITEM SOLD" : " ITEMS SOLD");

        private static string NameText(string name) =>
            (name ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim().ToUpperInvariant();

        private static string ValueText(DeskSaleLine line) =>
            line.EarnsCredits ? "$" + line.Value.ToString(CultureInfo.InvariantCulture) : NotCreditedText;

        // The lines past the last row are counted only; their values are in the total.
        private static string MoreText(int hidden) => "+" + hidden.ToString(CultureInfo.InvariantCulture) + " MORE";

        // ----------------------------------------------------------------------------------------------------- layout

        /// <summary>The flat baseline of item row <paramref name="row"/>; at <see cref="Rows"/> it is the <c>+N MORE</c> line's.</summary>
        internal static float RowY(int row) =>
            VisorDeskReceiptTable.HeadingY + VisorDeskReceiptTable.FirstRowBelow + row * VisorDeskReceiptTable.RowPitch;

        /// <summary>The flat y of the rule under the heading.</summary>
        internal static float UpperRuleY => VisorDeskReceiptTable.HeadingY + VisorDeskReceiptTable.UpperRuleBelow;

        /// <summary>The flat baseline of the <c>+N MORE</c> line.</summary>
        internal static float MoreY => RowY(Rows);

        /// <summary>The flat y of the rule under the last line drawn (the <c>+N MORE</c> line when there is one).</summary>
        internal float LowerRuleY => RowY(_rows + (_more.Length > 0 ? 1 : 0) - 1) + VisorDeskReceiptTable.LowerRuleBelow;

        /// <summary>TOTAL's flat baseline.</summary>
        internal float TotalY => LowerRuleY + VisorDeskReceiptTable.TotalBelow;

        /// <summary>The credits' flat baseline.</summary>
        internal float TotalValueY => LowerRuleY + VisorDeskReceiptTable.TotalValueBelow;

        /// <summary>The width of <paramref name="chars"/> letters of a text of <paramref name="cap"/> and <paramref name="spacing"/> at the advance last set.</summary>
        internal float Width(int chars, float cap, float spacing) =>
            chars <= 0 ? 0f : chars * _advance * cap + (chars - 1) * spacing;

        /// <summary>
        /// Where row <paramref name="row"/>'s <c>×N</c> ends: the count column on a credited row, else one
        /// <see cref="VisorDeskReceiptTable.TextGap"/> before NOT CREDITED.
        /// </summary>
        internal float CountRight(int row) =>
            _credited[row]
                ? VisorDeskReceiptTable.CountRight
                : VisorDeskReceiptTable.Right - Width(NotCreditedText.Length, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.NoteSpacing)
                    - VisorDeskReceiptTable.TextGap;

        /// <summary>Where row <paramref name="row"/>'s <c>×N</c> starts.</summary>
        internal float CountLeft(int row) => CountRight(row) - Width(_counts[row].Length, VisorDeskReceiptTable.CountCap, 0f);

        /// <summary>Where row <paramref name="row"/>'s name's ink ends, the single-glyph ellipsis's dots included.</summary>
        internal float NameRight(int row)
        {
            string name = _names[row];
            float right = VisorDeskReceiptTable.Left + Width(name.Length, VisorDeskReceiptTable.NameCap, VisorDeskReceiptTable.NameSpacing);
            return _ellipsis.Length == 1 && name.Length > 0 && name[name.Length - 1] == _ellipsis[0] ? right + Overhang : right;
        }

        /// <summary>
        /// The receipt's box on the glass, bent: from the left pens to the right ends, from the highest cap top to the lowest
        /// baseline, every row bent with <see cref="VisorGlassBend"/> and its letters upright on it, and the rules' widths.
        /// Zero without a receipt.
        /// </summary>
        internal float BoxLeft => _boxLeft;

        internal float BoxTop => _boxTop;

        internal float BoxRight => _boxRight;

        internal float BoxBottom => _boxBottom;

        private float Overhang => ImmersiveStyle.EllipsisOverhangPerCap * VisorDeskReceiptTable.NameCap;

        // Every name cut to its room, then the box.
        private void Lay()
        {
            for (int i = 0; i < _rows; i++)
                _names[i] = Cut(_rawNames[i], CountLeft(i) - VisorDeskReceiptTable.TextGap - VisorDeskReceiptTable.Left);
            MeasureBox();
        }

        // The name whole when it fits room, else the whole characters that fit with the ellipsis after them.
        private string Cut(string name, float room)
        {
            if (name.Length <= NameGlyphs(room))
                return name;
            float overhang = _ellipsis.Length == 1 ? Overhang : 0f;
            int keep = NameGlyphs(room - overhang) - _ellipsis.Length;
            return keep < 1 ? string.Empty : name.Substring(0, keep).TrimEnd() + _ellipsis;
        }

        // How many name letters fit in room: floor((room + spacing) / (advance * cap + spacing)).
        private int NameGlyphs(float room) =>
            (int)Math.Floor((room + VisorDeskReceiptTable.NameSpacing)
                / (_advance * VisorDeskReceiptTable.NameCap + VisorDeskReceiptTable.NameSpacing));

        private void MeasureBox()
        {
            if (_snapshot == null)
            {
                _boxLeft = _boxTop = _boxRight = _boxBottom = 0f;
                return;
            }

            _boxLeft = _boxTop = float.MaxValue;
            _boxRight = _boxBottom = float.MinValue;
            float left = VisorDeskReceiptTable.Left;
            float right = VisorDeskReceiptTable.Right;
            float half = VisorDeskReceiptTable.RuleWidth / 2f;
            LeftText(PaycheckText, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelSpacing, VisorDeskReceiptTable.HeadingY);
            RightText(right, _sold, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.NoteSpacing, VisorDeskReceiptTable.HeadingY);
            Extend(left, right, UpperRuleY, half, half);
            for (int i = 0; i < _rows; i++)
            {
                float y = RowY(i);
                if (_names[i].Length > 0)
                    Extend(left, NameRight(i), y, VisorDeskReceiptTable.NameCap, 0f);
                RightText(CountRight(i), _counts[i], VisorDeskReceiptTable.CountCap, 0f, y);
                if (_credited[i])
                    RightText(right, _values[i], VisorDeskReceiptTable.ValueCap, 0f, y);
                else
                    RightText(right, _values[i], VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.NoteSpacing, y);
            }

            LeftText(_more, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.NoteSpacing, MoreY);
            Extend(left, right, LowerRuleY, half, half);
            LeftText(TotalText, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.LabelSpacing, TotalY);
            RightText(right, _total, VisorDeskReceiptTable.TotalCap, VisorDeskReceiptTable.TotalSpacing, TotalValueY);
        }

        private void LeftText(string text, float cap, float spacing, float y)
        {
            if (text.Length > 0)
                Extend(VisorDeskReceiptTable.Left, VisorDeskReceiptTable.Left + Width(text.Length, cap, spacing), y, cap, 0f);
        }

        private void RightText(float right, string text, float cap, float spacing, float y)
        {
            if (text.Length > 0)
                Extend(right - Width(text.Length, cap, spacing), right, y, cap, 0f);
        }

        // A level run from x0 to x1 on the flat row y, bent: above and below are its reach over and under the bent row.
        private void Extend(float x0, float x1, float y, float above, float below)
        {
            float y0 = VisorGlassBend.Y(x0, y);
            float y1 = VisorGlassBend.Y(x1, y);
            _boxLeft = Math.Min(_boxLeft, x0);
            _boxRight = Math.Max(_boxRight, x1);
            _boxTop = Math.Min(_boxTop, Math.Min(y0, y1) - above);
            _boxBottom = Math.Max(_boxBottom, Math.Max(y0, y1) + below);
        }

        // ----------------------------------------------------------------------------------------------------- life

        /// <summary>
        /// The renderer's flag for this frame: whether the receipt may show (a live receipt on a visible HUD). True when the
        /// frame has work, the receipt visible now or hidden by this call; false on every frame it stays hidden, so an idle
        /// receipt does nothing from frame to frame.
        /// </summary>
        internal bool SetVisible(bool visible)
        {
            bool work = visible || _visible;
            _visible = visible;
            return work;
        }

        /// <summary>The Show cue at <paramref name="now"/>: the receipt fades in from here. Returns the fade's length; 0 without a receipt.</summary>
        internal float Show(float now)
        {
            if (_snapshot == null)
                return 0f;
            if (float.IsNaN(_shownAt))
                _shownAt = now;
            return VisorDeskReceiptTable.FadeInSeconds;
        }

        /// <summary>The Hide cue at <paramref name="now"/>: a shown receipt fades out from here. Returns the fade's length; 0 for one never shown.</summary>
        internal float Hide(float now)
        {
            if (float.IsNaN(_shownAt))
                return 0f;
            if (float.IsNaN(_hiddenAt))
                _hiddenAt = now;
            return FadeOutSeconds;
        }

        /// <summary>
        /// The receipt's alpha at <paramref name="now"/>: 0 while not visible (<see cref="SetVisible"/>) or before its Show,
        /// then the fade in times the fade out once its Hide came.
        /// </summary>
        internal float Alpha(float now)
        {
            if (!_visible || float.IsNaN(_shownAt))
                return 0f;
            float alpha = Clamp01((now - _shownAt) / VisorDeskReceiptTable.FadeInSeconds);
            if (!float.IsNaN(_hiddenAt))
                alpha *= 1f - Clamp01((now - _hiddenAt) / FadeOutSeconds);
            return alpha;
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
