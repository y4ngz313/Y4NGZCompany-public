using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The parts of the frame contract card whose displayed value changed in a <see cref="VisorContractCardModel.Set"/>.</summary>
    [Flags]
    internal enum VisorContractFields
    {
        None = 0,
        Title = 1,
        Timer = 2,
        // Line i is 4 << i (VisorContractCardModel.LineField): its text, its mark or its place.
    }

    /// <summary>Where the frame contract card is in its life: nothing to show, printing (the renderer keeps the clock), or whole.</summary>
    internal enum VisorContractPhase
    {
        Empty,
        Printing,
        Rest,
    }

    /// <summary>What a contract card line draws on the spine: nothing, a check box of a look, or a branch.</summary>
    internal enum VisorContractMark
    {
        None, // the line is not shown
        Current, // the open row the step is on: the open box at full level
        Upcoming, // a later open row, and an open side row: the open box, dim
        Done, // the filled box
        Failed, // the box with its X; the text in the warning ink
        Branch, // the fault or belt line: a branch off the spine
    }

    /// <summary>What the frame contract card shows at one moment of its print (see <see cref="VisorContractCardModel.At"/>); all zero or false while empty.</summary>
    internal struct VisorContractFrame
    {
        /// <summary>The share of the line drawn, 0 to 1, from its left end; the start tick shows from the first frame the card is not empty.</summary>
        internal float LineShare;

        /// <summary>The end tick shows (the line is whole).</summary>
        internal bool EndTick;

        /// <summary>The characters of the title printed.</summary>
        internal int TitleChars;

        /// <summary>The title caret shows; its left edge and its bottom (on the title's baseline at that x) are <see cref="TitleCaretX"/> and <see cref="TitleCaretY"/>.</summary>
        internal bool TitleCaret;

        internal float TitleCaretX, TitleCaretY;

        /// <summary>The timer's time has come; with no timer text nothing is drawn.</summary>
        internal bool Timer;

        /// <summary>
        /// The characters of the lines printed, in line order on one budget (<see cref="VisorContractCardModel.CharsOf"/> splits it):
        /// every character once the card is settled.
        /// </summary>
        internal int Printed;

        /// <summary>The line caret shows, after the last printed character; its left edge and bottom are <see cref="LineCaretX"/> and <see cref="LineCaretY"/>.</summary>
        internal bool LineCaret;

        internal float LineCaretX, LineCaretY;

        /// <summary>The print is over (or the card is at rest): every value is whole and no caret shows.</summary>
        internal bool Settled;
    }

    /// <summary>
    /// The frame contract card's state, the checklist on a spine (candidate L's card Q3): the displayed title, timer and
    /// lines, where each sits, and the print from the Intro cue on. All places are frame px (2560 x 1440, origin top left, y down);
    /// the numbers are <see cref="VisorContractCardTable"/>'s and <c>t</c> is seconds since the Intro cue. The line is straight;
    /// every text's baseline is the line's y at x plus the text's distance below it, the letters upright. The font is monospace, so
    /// n letters are <c>n * advancePerCap * cap + (n - 1) * spacing</c> wide; the renderer measures <c>advancePerCap</c> once and
    /// passes it to <see cref="SetAdvance"/>.
    /// <para>
    /// <b>Lines.</b> The card has <see cref="Lines"/> fixed lines in print order: up to <see cref="VisorContractCardTable.MaxRows"/>
    /// objective rows (<see cref="HudContractCardState.Objectives"/>, the first ones), the side row (<see cref="SideLine"/>), the
    /// fault line (<see cref="FaultLine"/>) and the belt line (<see cref="BeltLine"/>). Each shown line takes the next place down:
    /// the rows from <see cref="VisorContractCardTable.RowFirstBelow"/> one <see cref="VisorContractCardTable.RowPitch"/> apart, the
    /// side row one <see cref="VisorContractCardTable.SidePitch"/> above the line after it, the fault and belt lines one
    /// <see cref="VisorContractCardTable.PlainStep"/> apart. A card with no title has no rows and starts at
    /// <see cref="VisorContractCardTable.UntitledBelow"/>. At most <see cref="VisorContractCardTable.MaxLines"/> lines show: the
    /// side, fault and belt lines and the current row always do, and when more rows want to the rest give way, done rows first
    /// (oldest first), then upcoming rows (latest first), then failed rows (oldest first); the shown rows keep their order.
    /// </para>
    /// <para>
    /// <b>Content.</b> The first open row is the one the step is on (<see cref="VisorContractMark.Current"/>): it reads the step's
    /// words as given, then <c> k/n</c> when the step's counter totals 2 or more, then <c> · </c> and the context; a row without a
    /// step's words reads its own text. Every other row reads its own text, in the look of its state: a later open row
    /// <see cref="VisorContractMark.Upcoming"/>, a done one <see cref="VisorContractMark.Done"/>, a failed one
    /// <see cref="VisorContractMark.Failed"/>. The side row reads the side objective's text with its state's look (open is upcoming);
    /// the fault line the fault text; the belt line the escalation belt's text without its tags.
    /// </para>
    /// <para>
    /// <b>Cuts.</b> No ink passes the line's right end. In the step's row only the words are cut, with an ellipsis, before the count
    /// and the context, which are never cut; when those alone do not fit they are shown whole and the words are dropped. Every other
    /// line <c>HEADER · NAME: words</c> keeps everything up to and including <c>: </c> and cuts the words after it (with no
    /// <c>: </c>, the end). A text that ends in the single-glyph ellipsis leaves room for the dots' ink past its cell. The title is
    /// never cut.
    /// </para>
    /// <para>
    /// <b>Life.</b> <see cref="Intro"/> prints from zero. A <see cref="Set"/> with content (a title, a side row, a fault line or a belt
    /// line) on an empty card shows it whole at once; a <see cref="Set"/> while printing swaps the text in place and the print goes on,
    /// and one at rest shows the change whole; one with none of them clears every field and empties the card.
    /// <see cref="Bind"/> shows a card that has content whole. <see cref="Settle"/> ends the print. There is no hide: the card stays
    /// until its state is empty. Engine-free; the per-frame members allocate nothing.
    /// </para>
    /// </summary>
    internal sealed class VisorContractCardModel
    {
        /// <summary>The line's slope, frame dy/dx (y down, so it rises to the right).</summary>
        internal const float Slope =
            (VisorContractCardTable.LineRightY - VisorContractCardTable.LineLeftY) / (VisorContractCardTable.LineRightX - VisorContractCardTable.LineLeftX);

        /// <summary>The side row's line, after the objective rows.</summary>
        internal const int SideLine = VisorContractCardTable.MaxRows;

        /// <summary>The fault line's.</summary>
        internal const int FaultLine = SideLine + 1;

        /// <summary>The belt line's.</summary>
        internal const int BeltLine = SideLine + 2;

        /// <summary>The card's lines: the objective rows, the side row, the fault line and the belt line.</summary>
        internal const int Lines = SideLine + 3;

        private const string Separator = " \u00b7 ";

        private readonly string[] _text = new string[Lines];
        private readonly VisorContractMark[] _mark = new VisorContractMark[Lines];
        private readonly float[] _below = new float[Lines];
        private string _title = string.Empty;
        private string _timer = string.Empty;
        private float _advance = ImmersiveStyle.DefaultAdvancePerCap;

        // The last Set's inputs: a displayed line is rebuilt only when its own inputs move, so an identical Set or a clock tick allocates nothing.
        private bool _hasInput;
        private float _inputAdvance;
        private bool _inputEllipsis;
        private int _inputDone, _inputTotal, _inputRows, _inputOthers;
        private bool _inputHasSide;
        private HudCheckState _inputSideState;
        private string _inputTitle, _inputGoal, _inputContext, _inputTimer, _inputFault, _inputSide, _inputBelt;
        private readonly string[] _inputRowText = new string[VisorContractCardTable.MaxRows];
        private readonly HudCheckState[] _inputRowState = new HudCheckState[VisorContractCardTable.MaxRows];
        private readonly bool[] _keep = new bool[VisorContractCardTable.MaxRows]; // the rows the last Set shows, by source row

        internal VisorContractCardModel()
        {
            for (int i = 0; i < Lines; i++)
                _text[i] = string.Empty;
        }

        /// <summary>Empty until the card has content; Printing from <see cref="Intro"/> until <see cref="Settle"/>; Rest when whole.</summary>
        internal VisorContractPhase Phase { get; private set; }

        /// <summary>The displayed title, whole; empty when the card has none.</summary>
        internal string Title => _title;

        /// <summary>The timer's text as published; empty when no clock runs.</summary>
        internal string Timer => _timer;

        /// <summary>Line <paramref name="line"/>'s displayed text, cut to the line's end; empty while it is not shown.</summary>
        internal string Text(int line) => _text[line];

        /// <summary>What line <paramref name="line"/> draws on the spine; <see cref="VisorContractMark.None"/> while it is not shown.</summary>
        internal VisorContractMark Mark(int line) => _mark[line];

        /// <summary>The field bit of line <paramref name="line"/> in what <see cref="Set"/> returns.</summary>
        internal static VisorContractFields LineField(int line) => (VisorContractFields)(4 << line);

        /// <summary>Line <paramref name="line"/>'s cap height: a row's, the side row's or a fault or belt line's.</summary>
        internal static float CapOf(int line) =>
            line < SideLine ? VisorContractCardTable.RowCap : line == SideLine ? VisorContractCardTable.SideCap : VisorContractCardTable.PlainCap;

        /// <summary>The side of a line's box: a row's, the side row's; 0 for the fault and belt lines, which branch.</summary>
        internal static float BoxOf(int line) =>
            line < SideLine ? VisorContractCardTable.BoxSide : line == SideLine ? VisorContractCardTable.SideBox : 0f;

        /// <summary>A mark's text level.</summary>
        internal static float TextLevel(VisorContractMark mark)
        {
            switch (mark)
            {
                case VisorContractMark.Current:
                    return VisorContractCardTable.CurrentTextLevel;
                case VisorContractMark.Upcoming:
                    return VisorContractCardTable.UpcomingTextLevel;
                case VisorContractMark.Done:
                    return VisorContractCardTable.DoneTextLevel;
                case VisorContractMark.Failed:
                    return VisorContractCardTable.FailedTextLevel;
                default:
                    return VisorContractCardTable.PlainLevel;
            }
        }

        /// <summary>A box mark's box level; 0 for a branch or none.</summary>
        internal static float BoxLevel(VisorContractMark mark)
        {
            switch (mark)
            {
                case VisorContractMark.Current:
                    return VisorContractCardTable.CurrentBoxLevel;
                case VisorContractMark.Upcoming:
                    return VisorContractCardTable.UpcomingBoxLevel;
                case VisorContractMark.Done:
                    return VisorContractCardTable.DoneBoxLevel;
                case VisorContractMark.Failed:
                    return VisorContractCardTable.FailedBoxLevel;
                default:
                    return 0f;
            }
        }

        /// <summary>A mark's text ink: the warning colour for a failed row, else the frame's.</summary>
        internal static Color32 InkOf(VisorContractMark mark) => mark == VisorContractMark.Failed ? ImmersiveStyle.Warning : ImmersiveStyle.Frame;

        // ----------------------------------------------------------------------------------------------------- life

        /// <summary>The Intro cue: the card prints from zero with whatever it holds, now or once it is set.</summary>
        internal void Intro() => Phase = VisorContractPhase.Printing;

        /// <summary>An attach or rebind mid-card: whole with no print when there is content, else empty.</summary>
        internal void Bind() => Phase = HasContent ? VisorContractPhase.Rest : VisorContractPhase.Empty;

        /// <summary>The print is over: a printing card is whole from here on.</summary>
        internal void Settle()
        {
            if (Phase == VisorContractPhase.Printing)
                Phase = VisorContractPhase.Rest;
        }

        private bool HasContent => _title.Length > 0 || _mark[SideLine] != VisorContractMark.None || _text[FaultLine].Length > 0
            || _text[BeltLine].Length > 0;

        // ----------------------------------------------------------------------------------------------------- content

        /// <summary>The frame font's advance per px of cap, measured once by the renderer; the cuts of every later <see cref="Set"/> use it.</summary>
        internal void SetAdvance(float advancePerCap) => _advance = advancePerCap;

        /// <summary>
        /// The card's fields from the contract card state: the title, the objective rows, the step's words, its context and its
        /// counter, the clock's text, the side row (read while <paramref name="hasSide"/>), the fault line and the belt's text;
        /// <paramref name="fontHasEllipsis"/> says whether the frame font has the single-glyph ellipsis (else a cut ends in
        /// <c>...</c>). A card with no title, no side row, no fault line and no belt is empty: every field is cleared. Returns the parts
        /// whose displayed value changed. A line is rebuilt only when its own inputs, the advance or the ellipsis moved; a Set with
        /// the inputs of the last one returns <see cref="VisorContractFields.None"/>, neither allocating.
        /// </summary>
        internal VisorContractFields Set(string title, IReadOnlyList<HudCheckRow> rows, string goal, string goalContext, int marksDone,
            int marksTotal, string timer, bool hasSide, HudCheckRow side, string fault, string belt, bool fontHasEllipsis)
        {
            title = title ?? string.Empty;
            timer = timer ?? string.Empty;
            string sideText = hasSide ? side.Text ?? string.Empty : string.Empty;
            bool titled = title.Length > 0;
            int rowCount = titled && rows != null ? Math.Min(rows.Count, VisorContractCardTable.MaxRows) : 0;
            int others = (sideText.Length > 0 ? 1 : 0) + (string.IsNullOrEmpty(fault) ? 0 : 1) + (string.IsNullOrEmpty(belt) ? 0 : 1);
            bool content = titled || others > 0;
            if (!content)
                Phase = VisorContractPhase.Empty;
            else if (Phase == VisorContractPhase.Empty)
                Phase = VisorContractPhase.Rest;

            bool cuts = !_hasInput || _advance != _inputAdvance || fontHasEllipsis != _inputEllipsis;
            bool rowsMoved = cuts || rowCount != _inputRows || others != _inputOthers || marksDone != _inputDone || marksTotal != _inputTotal
                || !Same(goal, _inputGoal) || !Same(goalContext, _inputContext) || !SameRows(rows, rowCount);
            bool sideMoved = cuts || !Same(sideText, _inputSide) || hasSide && side.State != _inputSideState;
            bool faultMoved = cuts || !Same(fault, _inputFault);
            bool beltMoved = cuts || !Same(belt, _inputBelt);
            if (!rowsMoved && !sideMoved && !faultMoved && !beltMoved && Same(title, _inputTitle) && Same(timer, _inputTimer)
                && hasSide == _inputHasSide)
                return VisorContractFields.None;

            _hasInput = true;
            _inputAdvance = _advance;
            _inputEllipsis = fontHasEllipsis;
            _inputDone = marksDone;
            _inputTotal = marksTotal;
            _inputRows = rowCount;
            _inputOthers = others;
            _inputHasSide = hasSide;
            _inputSideState = hasSide ? side.State : HudCheckState.Open;
            _inputTitle = title;
            _inputGoal = goal;
            _inputContext = goalContext;
            _inputTimer = timer;
            _inputFault = fault;
            _inputSide = sideText;
            _inputBelt = belt;
            for (int i = 0; i < VisorContractCardTable.MaxRows; i++)
            {
                _inputRowText[i] = i < rowCount ? rows[i].Text : null;
                _inputRowState[i] = i < rowCount ? rows[i].State : HudCheckState.Open;
            }

            // The title and the timer belong to a titled card; a card of lines alone shows neither.
            VisorContractFields changed = VisorContractFields.None;
            string shownTimer = titled ? timer : string.Empty;
            if (!Same(_title, title))
                changed |= VisorContractFields.Title;
            if (!Same(_timer, shownTimer))
                changed |= VisorContractFields.Timer;
            _title = title;
            _timer = shownTimer;

            string ellipsis = fontHasEllipsis ? "\u2026" : "...";
            if (rowsMoved || !content)
            {
                int current = content ? CurrentRow(rows, rowCount) : -1;
                KeepRows(rows, rowCount, current, VisorContractCardTable.MaxLines - others);
                string count = marksTotal >= 2 ? Mathf.Clamp(marksDone, 0, marksTotal) + "/" + marksTotal : string.Empty;
                int line = 0;
                for (int i = 0; content && i < rowCount; i++)
                {
                    if (!_keep[i])
                        continue;
                    HudCheckRow row = rows[i];
                    string text = i == current && !string.IsNullOrEmpty(goal)
                        ? StepText(goal, goalContext, count, ellipsis)
                        : CutLine(row.Text, ellipsis, VisorContractCardTable.RowCap);
                    changed |= Put(line++, text, MarkOf(row.State, i == current));
                }

                for (; line < VisorContractCardTable.MaxRows; line++)
                    changed |= Put(line, string.Empty, VisorContractMark.None);
            }

            if (sideMoved || !content)
                changed |= Put(SideLine, content && sideText.Length > 0 ? CutLine(sideText, ellipsis, VisorContractCardTable.SideCap) : string.Empty,
                    content && sideText.Length > 0 ? MarkOf(side.State, false) : VisorContractMark.None);
            if (faultMoved || !content)
                changed |= PutPlain(FaultLine, content ? CutLine(fault, ellipsis, VisorContractCardTable.PlainCap) : string.Empty);
            if (beltMoved || !content)
                changed |= PutPlain(BeltLine, content ? CutLine(VisorContractText.StripTags(belt), ellipsis, VisorContractCardTable.PlainCap) : string.Empty);

            return changed | PlaceLines(titled);
        }

        // ----------------------------------------------------------------------------------------------------- layout

        /// <summary>The line's y at frame x <paramref name="x"/>.</summary>
        internal static float LineY(float x) => VisorContractCardTable.LineLeftY + Slope * (x - VisorContractCardTable.LineLeftX);

        /// <summary>The width of <paramref name="chars"/> letters of a text of <paramref name="cap"/> and <paramref name="spacing"/> at the advance last set.</summary>
        internal float Width(int chars, float cap, float spacing) =>
            chars <= 0 ? 0f : chars * _advance * cap + (chars - 1) * spacing;

        /// <summary>The title's pen origin: its left x and its baseline there.</summary>
        internal static void TitleAnchor(out float x, out float y)
        {
            x = VisorContractCardTable.TitleLeft;
            y = LineY(x) + VisorContractCardTable.TitleBelow;
        }

        /// <summary>The timer's right edge x and its baseline there.</summary>
        internal static void TimerAnchor(out float x, out float y)
        {
            x = VisorContractCardTable.TimerRight;
            y = LineY(x) + VisorContractCardTable.TimerBelow;
        }

        /// <summary>Line <paramref name="line"/>'s pen origin: the text's left x and its baseline there.</summary>
        internal void LineAnchor(int line, out float x, out float y)
        {
            x = VisorContractCardTable.TextLeft;
            y = LineY(x) + _below[line];
        }

        /// <summary>The bottom-left corner of line <paramref name="line"/>'s box, its side centred on the spine, on its baseline there; upright.</summary>
        internal void BoxOrigin(int line, out float x, out float y)
        {
            x = VisorContractCardTable.SpineX - BoxOf(line) / 2f;
            y = LineY(x) + _below[line];
        }

        /// <summary>Line <paramref name="line"/>'s branch: from the spine, <see cref="VisorContractCardTable.BranchRise"/> of its cap above its baseline, along the line.</summary>
        internal void Branch(int line, out float x0, out float y0, out float x1, out float y1)
        {
            x0 = VisorContractCardTable.SpineX;
            y0 = LineY(VisorContractCardTable.LineLeftX) + _below[line] - CapOf(line) * VisorContractCardTable.BranchRise;
            x1 = x0 + VisorContractCardTable.BranchReach;
            y1 = y0 + Slope * VisorContractCardTable.BranchReach;
        }

        /// <summary>The spine's top, on the spine.</summary>
        internal static float SpineTop => LineY(VisorContractCardTable.SpineX) + VisorContractCardTable.SpineTop;

        /// <summary>
        /// Where the spine stops being drawn above line <paramref name="line"/>'s mark (<see cref="VisorContractCardTable.SpineGap"/>
        /// over its box's top or its branch) and where it may start again under it (that gap under a box's bottom; the branch's own
        /// y).
        /// </summary>
        internal void SpineBreak(int line, out float above, out float below)
        {
            if (_mark[line] == VisorContractMark.Branch)
            {
                Branch(line, out _, out float y, out _, out _);
                above = y - VisorContractCardTable.SpineGap;
                below = y;
                return;
            }

            BoxOrigin(line, out _, out float bottom);
            above = bottom - BoxOf(line) - VisorContractCardTable.SpineGap;
            below = bottom + VisorContractCardTable.SpineGap;
        }

        // Each shown line takes the next place down; a line not shown takes none. Returns the lines whose place moved.
        private VisorContractFields PlaceLines(bool titled)
        {
            VisorContractFields changed = VisorContractFields.None;
            float below = titled ? VisorContractCardTable.RowFirstBelow : VisorContractCardTable.UntitledBelow;
            for (int i = 0; i < Lines; i++)
            {
                float place = _mark[i] != VisorContractMark.None ? below : 0f;
                if (_below[i] != place)
                {
                    _below[i] = place;
                    changed |= LineField(i);
                }

                if (_mark[i] == VisorContractMark.None)
                    continue;
                below += i < SideLine ? VisorContractCardTable.RowPitch : i == SideLine ? VisorContractCardTable.SidePitch : VisorContractCardTable.PlainStep;
            }

            return changed;
        }

        // ----------------------------------------------------------------------------------------------------- motion

        /// <summary>
        /// What shows <paramref name="t"/> seconds after the Intro cue: the line grows over 0.45 s, the title prints from 0.05 s over 0.5 s
        /// with its caret until 0.6 s, the timer shows from 0.9 s, the lines print in order from 1.05 s over 0.6 s on one character budget
        /// with the line caret until 1.7 s, when the card is settled. An empty card shows nothing; a card at rest is whole.
        /// </summary>
        internal VisorContractFrame At(float t)
        {
            var frame = default(VisorContractFrame);
            if (Phase == VisorContractPhase.Empty)
                return frame;

            int total = TotalChars();
            if (Phase == VisorContractPhase.Rest || t >= VisorContractCardTable.PrintEnd)
            {
                frame.LineShare = 1f;
                frame.EndTick = frame.Timer = frame.Settled = true;
                frame.TitleChars = _title.Length;
                frame.Printed = total;
                return frame;
            }

            frame.LineShare = Mathf.Clamp01(t / VisorContractCardTable.LineSeconds);
            frame.EndTick = t >= VisorContractCardTable.LineSeconds;
            frame.TitleChars = Mathf.RoundToInt(_title.Length * Mathf.Clamp01((t - VisorContractCardTable.TitleStart) / VisorContractCardTable.TitleSeconds));
            frame.TitleCaret = _title.Length > 0 && t >= VisorContractCardTable.TitleStart && t < VisorContractCardTable.TitleCaretEnd;
            if (frame.TitleCaret)
            {
                frame.TitleCaretX = VisorContractCardTable.TitleLeft
                    + Width(frame.TitleChars, VisorContractCardTable.TitleCap, VisorContractCardTable.TitleSpacing) + VisorContractCardTable.TitleCaretGap;
                frame.TitleCaretY = LineY(frame.TitleCaretX) + VisorContractCardTable.TitleBelow;
            }

            frame.Timer = t >= VisorContractCardTable.TimerStart;
            frame.Printed = Mathf.RoundToInt(total * Mathf.Clamp01((t - VisorContractCardTable.LinesStart) / VisorContractCardTable.LinesSeconds));
            frame.LineCaret = total > 0 && t >= VisorContractCardTable.LinesStart;
            if (frame.LineCaret)
                PlaceLineCaret(ref frame);
            return frame;
        }

        /// <summary>The characters of line <paramref name="line"/> a print of <paramref name="printed"/> characters shows: the lines take the budget in order.</summary>
        internal int CharsOf(int line, int printed)
        {
            for (int i = 0; i < line; i++)
                printed -= _text[i].Length;
            return printed <= 0 ? 0 : Math.Min(printed, _text[line].Length);
        }

        /// <summary>Line <paramref name="line"/>'s mark shows at <paramref name="frame"/>: a box once its text starts printing, or whole on a settled card; a branch once its text starts.</summary>
        internal bool MarkShown(int line, in VisorContractFrame frame)
        {
            VisorContractMark mark = _mark[line];
            if (mark == VisorContractMark.None)
                return false;
            return CharsOf(line, frame.Printed) > 0 || frame.Settled && mark != VisorContractMark.Branch;
        }

        private int TotalChars()
        {
            int total = 0;
            for (int i = 0; i < Lines; i++)
                total += _text[i].Length;
            return total;
        }

        // The caret sits after the last printed character of the first line the budget leaves unfinished, or of the line that spent it
        // exactly; at a line's start while that line has none printed.
        private void PlaceLineCaret(ref VisorContractFrame frame)
        {
            int left = frame.Printed;
            for (int i = 0; i < Lines; i++)
            {
                int length = _text[i].Length;
                if (length == 0)
                    continue;
                int shown = Math.Min(left, length);
                left -= shown;
                if (shown == length && left > 0)
                    continue;

                float end = VisorContractCardTable.TextLeft + Width(shown, CapOf(i), 0f);
                frame.LineCaretX = end + VisorContractCardTable.LineCaretGap;
                frame.LineCaretY = LineY(end) + _below[i];
                return;
            }

            frame.LineCaret = false;
        }

        // ----------------------------------------------------------------------------------------------------- helpers

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

        private bool SameRows(IReadOnlyList<HudCheckRow> rows, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!Same(rows[i].Text, _inputRowText[i]) || rows[i].State != _inputRowState[i])
                    return false;
            }

            return true;
        }

        // The first open row: the one the step is on; -1 when every row is settled.
        private static int CurrentRow(IReadOnlyList<HudCheckRow> rows, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (rows[i].State == HudCheckState.Open)
                    return i;
            }

            return -1;
        }

        // The rows that fit in room lines: done rows give way first, oldest first, then upcoming rows, latest first, then failed rows,
        // oldest first; the current row always stays (room is at least 1: the side, fault and belt lines are 3 of MaxLines).
        private void KeepRows(IReadOnlyList<HudCheckRow> rows, int count, int current, int room)
        {
            int kept = count;
            for (int i = 0; i < _keep.Length; i++)
                _keep[i] = i < count;
            for (int i = 0; i < count && kept > room; i++)
                Drop(i, rows[i].State == HudCheckState.Done && i != current, ref kept);
            for (int i = count - 1; i >= 0 && kept > room; i--)
                Drop(i, rows[i].State == HudCheckState.Open && i != current, ref kept);
            for (int i = 0; i < count && kept > room; i++)
                Drop(i, rows[i].State == HudCheckState.Failed, ref kept);
        }

        private void Drop(int row, bool drops, ref int kept)
        {
            if (!drops || !_keep[row])
                return;
            _keep[row] = false;
            kept--;
        }

        private static VisorContractMark MarkOf(HudCheckState state, bool current) =>
            state == HudCheckState.Done ? VisorContractMark.Done
            : state == HudCheckState.Failed ? VisorContractMark.Failed
            : current ? VisorContractMark.Current
            : VisorContractMark.Upcoming;

        // How many letters of cap fit between the text's left x and the line's right end at the advance last set.
        private int FitLimit(float cap) =>
            (int)Math.Floor((VisorContractCardTable.LineRightX - VisorContractCardTable.TextLeft) / (_advance * cap));

        // The same for a text that ends in the ellipsis: the single-glyph one's dots reach past its cell, so its ink must fit too.
        private int CutLimit(string ellipsis, float cap)
        {
            float overhang = ellipsis.Length == 1 ? ImmersiveStyle.EllipsisOverhangPerCap * cap : 0f;
            return (int)Math.Floor((VisorContractCardTable.LineRightX - VisorContractCardTable.TextLeft - overhang) / (_advance * cap));
        }

        // The step's row: its words, then the count, then the context. Only the words are cut, before the count and the context; when
        // those alone do not fit the line they are shown whole and the words are dropped.
        private string StepText(string words, string context, string count, string ellipsis)
        {
            const float cap = VisorContractCardTable.RowCap;
            string tail = (count.Length > 0 ? " " + count : string.Empty) + (string.IsNullOrEmpty(context) ? string.Empty : Separator + context);
            int fit = FitLimit(cap);
            if (tail.Length >= fit)
                return WithoutSeparator(tail, count);
            if (words.Length + tail.Length <= fit)
                return words + tail;

            int keep = (tail.Length == 0 ? CutLimit(ellipsis, cap) : fit - tail.Length) - ellipsis.Length;
            return keep < 1 ? WithoutSeparator(tail, count) : words.Substring(0, keep).TrimEnd() + ellipsis + tail;
        }

        // The count and the context alone, as the row reads without its words: the tail less its leading separator.
        private static string WithoutSeparator(string tail, string count) =>
            tail.Length == 0 ? string.Empty : tail.Substring(count.Length > 0 ? 1 : Separator.Length);

        // A line HEADER · NAME: words keeps everything up to and including ': ' and cuts only the words after it (the end of a text
        // without one); the header alone is kept whole when no word fits after it.
        private string CutLine(string text, string ellipsis, float cap)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            if (text.Length <= FitLimit(cap))
                return text;
            int colon = text.IndexOf(": ", StringComparison.Ordinal);
            int prefix = colon < 0 ? 0 : colon + 2;
            int keep = CutLimit(ellipsis, cap) - prefix - ellipsis.Length;
            if (keep < 1)
                return prefix > 0 ? text.Substring(0, prefix).TrimEnd() : ellipsis;
            return text.Substring(0, prefix) + text.Substring(prefix, keep).TrimEnd() + ellipsis;
        }

        private VisorContractFields PutPlain(int line, string text) =>
            Put(line, text, text.Length > 0 ? VisorContractMark.Branch : VisorContractMark.None);

        private VisorContractFields Put(int line, string text, VisorContractMark mark)
        {
            if (Same(_text[line], text) && _mark[line] == mark)
                return VisorContractFields.None;
            _text[line] = text;
            _mark[line] = mark;
            return LineField(line);
        }
    }
}
