using System;
using System.Globalization;
using Y4NGZCompany.Experience.UITheme;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;
using T = Y4NGZUI.Themes.Immersive.VisorRoundEndTable;
using W = Y4NGZUI.Themes.Immersive.VisorRoundEndPageText;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>One flat rule of the page: from <see cref="X0"/> to <see cref="X1"/> along the flat row <see cref="Y"/>.</summary>
    internal readonly struct VisorRoundEndRule
    {
        internal readonly float X0, X1, Y, Level, Width;

        internal VisorRoundEndRule(float x0, float x1, float y, float level, float width)
        {
            X0 = x0;
            X1 = x1;
            Y = y;
            Level = level;
            Width = width;
        }
    }

    /// <summary>One point of a stroke the page bends itself: frame x, the bent frame y and the ink's level.</summary>
    internal readonly struct VisorRoundEndPoint
    {
        internal readonly float X, Y, Level;

        internal VisorRoundEndPoint(float x, float y, float level)
        {
            X = x;
            Y = y;
            Level = level;
        }
    }

    /// <summary>One stroke over <see cref="Count"/> points from <see cref="First"/> (<see cref="VisorRoundEndPageModel.Point"/>).</summary>
    internal readonly struct VisorRoundEndStrip
    {
        internal readonly int First, Count;
        internal readonly float Width;
        internal readonly bool Closed;

        internal VisorRoundEndStrip(int first, int count, float width, bool closed)
        {
            First = first;
            Count = count;
            Width = width;
            Closed = closed;
        }
    }

    /// <summary>One warning triangle: the big one or the small one, its ink's bottom centre at flat (<see cref="X"/>, <see cref="FootY"/>), <see cref="Height"/> tall.</summary>
    internal readonly struct VisorRoundEndMark
    {
        internal readonly bool Big;
        internal readonly float X, FootY, Height;

        internal VisorRoundEndMark(bool big, float x, float footY, float height)
        {
            Big = big;
            X = x;
            FootY = footY;
            Height = height;
        }
    }

    /// <summary>
    /// The frame round-end page: the report block (title, outcome, collected, grade, column heads, crew rows, cells), the
    /// fines block and the XP block (the level, the rank, a segmented bar, the counter, the gain and the token line) as ink
    /// on the glass, from the round-end source's state. Engine-free; laid out flat in frame px
    /// (<see cref="VisorRoundEndTable"/>), labels and rules bent by the drawer and every other stroke bent here
    /// (<see cref="VisorGlassBend"/>).
    /// <para><b>Life.</b> A block follows its own stock page: once armed (its attachment's Show cue, <see cref="Arm"/>) it
    /// appears and prints the first frame that page shows, and fades over <see cref="VisorRoundEndTable.LeaveSeconds"/>
    /// once it goes; the page showing again within the fade keeps the block, and after the fade it prints anew. An
    /// attachment made while its stock page shows arms late: its block's first appearance is already printed. A second
    /// report's fill or the round's end empties the page in the call (<see cref="EndAtOnce"/>); a detached attachment's
    /// block goes in the call (<see cref="Detach"/>). The fines block's place is kept from the fill while any crew member
    /// is dead or missing; a text that changes while its block shows (a row's notes) shows at once, without a re-print.</para>
    /// <para><b>XP block.</b> Its own beat after the report, at fixed places outside the report's flow: it appears only once
    /// neither the report nor the fines block shows (a fading one included), ends at once when either appears, and
    /// otherwise leaves with its stock page. While it shows, a new level (or, with no level known, a new rank name)
    /// re-types the number and the rank, and its token line shows while <see cref="SetTokens"/> counts any. Its counter
    /// lives in a character buffer (<see cref="CounterChars"/>) the drawer hands to the text as is.</para>
    /// <para><b>Rows and cells.</b> Up to <see cref="VisorRoundEndTable.RowBound"/> crew rows in the source's order, laid
    /// out by the first step of the fit ladder (<see cref="VisorRoundEndTable.CrewLadder"/>) that keeps the page's flat
    /// foot at or above <see cref="VisorRoundEndTable.FootLimit"/>; the last step shows as many rows as fit, the local
    /// player's among them, and a "+N MORE" line. Any cell count, four a row.</para>
    /// <para><b>Cost.</b> A text change builds its prefixes once; <see cref="Step"/> allocates nothing, does only the
    /// arming checks while no block shows, and while nothing is armed or shown (<see cref="Running"/> false) the drawer
    /// stops calling it.</para>
    /// </summary>
    internal sealed class VisorRoundEndPageModel
    {
        internal const int HeadTitle = 0, HeadGrade = 1, Outcome = 2, CollectedGot = 3, CollectedOf = 4, CollectedLabel = 5, Grade = 6,
            ColCrew = 7, ColStatus = 8, ColNotes = 9, ColCrewRight = 10, ColStatusRight = 11, ColNotesRight = 12,
            FinesLabel = 13, FinesText = 14, FinesShare = 15, FinesDue = 16,
            XpLabel = 17, XpLevel = 18, XpRank = 19, XpCounter = 20, XpGain = 21, TokenCount = 22, TokenLabel = 23, CrewMore = 24,
            Crew0 = 25, CrewSlots = 2 + T.RowNoteSlots, CellBase = Crew0 + T.RowBound * CrewSlots;

        internal const int HeadRule = 0, CrewRule = 1, FinesRule = 2, CellsRule = 3, RuleCount = 4;

        /// <summary>The strips: a ring per crew row, then the XP bar's fill and outline per segment.</summary>
        internal const int Ring0 = 0, BarFill0 = T.RowBound, BarOutline0 = BarFill0 + T.BarSegments, StripCount = BarOutline0 + T.BarSegments;

        internal const int RowMark0 = 0, OutcomeMark = T.RowBound, FinesMark = OutcomeMark + 1, MarkCount = FinesMark + 1;

        private const int Report = (int)HudRoundEndPanel.Report, Fines = (int)HudRoundEndPanel.Fines, Xp = (int)HudRoundEndPanel.XpRank;
        // The rings' points from 0, then each bar segment's at a fixed place: its fill's two, then its outline's four.
        private const int Panels = 3, Windows = 6, NotesKept = 12, ReportPoints = T.RowBound * T.RingPoints, BarPoints = 6,
            PointCapacity = ReportPoints + T.BarSegments * BarPoints;
        private const float NameOffset = T.NameX - T.Left;

        private static readonly float[] FixedCaps = new float[Crew0];
        private static readonly float[] FixedGaps = new float[Crew0];
        private static readonly float[] FixedLevels = new float[Crew0];
        private static readonly int[] FixedWindow = new int[Crew0];
        private static readonly string[] NoText = { string.Empty };
        private static readonly int[] WindowPanel = { Report, Report, Report, Report, Fines, Xp };
        private static readonly float[] WindowStart = { 0f, T.CollectedStart, T.CollectedEnd, T.CrewEnd, 0f, 0f };
        private static readonly float[] WindowEnd = { T.HeadEnd, T.CollectedEnd, T.CrewEnd, T.ReportEnd, T.FinesSeconds, T.XpSeconds };
        private static readonly float[] SectionSeconds = { T.ReportEnd, T.FinesSeconds, T.XpSeconds };
        private static readonly float[] CellX = { T.CellX0, T.CellX1, T.CellX2, T.CellX3 };
        private static readonly float[] CellLimit =
        {
            T.CellX1 - T.ColumnEndGap, VisorFrameLayout.CentreX - T.CentreGap, T.CellX3 - T.ColumnEndGap, T.Right,
        };

        // Labels: grown with the cells, never shrunk.
        private string[] _full = Array.Empty<string>();
        private string[][] _prefixes = Array.Empty<string[]>();
        private int[] _printed = Array.Empty<int>();
        private float[] _x = Array.Empty<float>();
        private float[] _y = Array.Empty<float>();
        private float[] _level = Array.Empty<float>();
        private bool[] _warn = Array.Empty<bool>();
        private int[] _gate = Array.Empty<int>();
        private int[] _order = Array.Empty<int>();
        private float[] _cap = Array.Empty<float>();
        private float[] _spacing = Array.Empty<float>();
        private const int FootSamples = 8;
        private readonly int[] _windowTotal = new int[Windows];
        private readonly int[] _budget = new int[Windows];

        private readonly VisorRoundEndRule[] _rules = new VisorRoundEndRule[RuleCount];
        private readonly bool[] _rulePresent = new bool[RuleCount];
        private readonly bool[] _ruleShown = new bool[RuleCount];
        private readonly VisorRoundEndPoint[] _points = new VisorRoundEndPoint[PointCapacity];
        private readonly VisorRoundEndStrip[] _strips = new VisorRoundEndStrip[StripCount];
        private readonly bool[] _stripPresent = new bool[StripCount];
        private readonly bool[] _stripShown = new bool[StripCount];
        private readonly VisorRoundEndMark[] _marks = new VisorRoundEndMark[MarkCount];
        private readonly bool[] _markPresent = new bool[MarkCount];
        private readonly bool[] _markShown = new bool[MarkCount];
        private bool _ticksShown;

        private readonly bool[] _armed = new bool[Panels];
        private readonly bool[] _late = new bool[Panels];
        private readonly float[] _appeared = { float.NaN, float.NaN, float.NaN };
        private readonly float[] _goneAt = { float.NaN, float.NaN, float.NaN };
        private readonly float[] _alpha = new float[Panels];

        // The source's raw fields as last given; a row's notes split into lines once per change.
        private readonly string[] _rowName = new string[T.RowBound];
        private readonly string[] _rowNotes = new string[T.RowBound];
        private readonly string[] _rowState = new string[T.RowBound];
        private readonly int[] _rowSlot = new int[T.RowBound];
        private readonly int[] _rowNoteCount = new int[T.RowBound];
        private readonly string[][] _rowLines = new string[T.RowBound][];
        private string[] _cellLabel = new string[8], _cellValue = new string[8], _countUp = new string[8];
        private bool[] _cellGrade = new bool[8];
        private int[] _plain = new int[8];
        private string _title, _outcome, _grade, _finesLine, _finesTotal;
        private bool _outcomeSuccess, _revealing;
        private int _rowCount, _cellCount, _revealed, _plainCount, _collected = -1, _localSlot = -1;

        // The XP block's fields as last given (the rank also as the name it shows), its counter's characters and unit, its
        // token count, and the clocks of its token line and level-up accent (NaN while not running).
        private string _rankLabel, _rankName, _rankValue;
        private int _rankGain, _rankLevel = -1, _rankLevelXp = -1, _rankLevelSpan, _tokens, _counterLength;
        private float _rankFill, _tokensAt = float.NaN, _accentAt = float.NaN;
        private char[] _counter = new char[32], _rankChars = new char[32];
        private bool _counterXp, _xpTextsDirty = true, _counterDirty = true, _barDirty = true, _accentDue;

        // The shown crew rows (indices into the source's rows), the ladder step, and each entry's column and baseline.
        private readonly int[] _shown = new int[T.RowBound];
        private readonly float[] _rowX = new float[T.RowBound + 1];
        private readonly float[] _rowY = new float[T.RowBound + 1];
        private int _shownCount, _moreRows, _step;
        private readonly float[] _ladderFoot = new float[T.CrewLadder.Length];
        private float _crewBottom;

        private float _advance = ImmersiveStyle.DefaultAdvancePerCap;
        private bool _textsDirty = true, _layoutDirty = true;
        private bool _reportOn, _lost, _finesOn, _cellsOn, _ticksPresent;
        private int _ticksLit, _pointCount;
        private float _ticksX, _ticksY, _reportBottom;

        static VisorRoundEndPageModel()
        {
            Style(HeadTitle, 0, T.LabelCap, T.Gap5, T.LabelLevel);
            Style(HeadGrade, 0, T.LabelCap, T.Gap5, T.LabelLevel);
            Style(Outcome, 0, T.LabelCap, T.Gap4, 1f);
            Style(CollectedGot, 1, T.CollectedCap, T.Gap2, 1f);
            Style(CollectedOf, 1, T.CollectedCap, T.Gap2, T.CollectedOfLevel);
            Style(CollectedLabel, 1, T.LabelCap, T.Gap4, T.LabelLevel);
            Style(Grade, 1, T.GradeCap, 0f, 1f);
            for (int s = ColCrew; s <= ColNotesRight; s++)
                Style(s, 2, T.LabelCap, T.Gap4, T.LabelLevel);
            Style(CrewMore, 2, T.LabelCap, T.Gap4, T.LabelLevel);
            Style(FinesLabel, 4, T.LabelCap, T.Gap4, 1f);
            Style(FinesText, 4, T.NotesCap, T.Gap1, T.FinesTextLevel);
            Style(FinesShare, 4, T.AmountCap, T.Gap2, 1f);
            Style(FinesDue, 4, T.AmountCap, T.Gap2, 1f);
            Style(XpLabel, 5, T.XpLabelCap, T.XpLabelGap, T.XpLabelLevel);
            Style(XpLevel, 5, T.XpLevelCap, 0f, 1f);
            Style(XpRank, 5, T.XpRankCap, T.XpRankGap, 1f);
            Style(XpCounter, 5, T.XpCounterCap, T.XpCounterGap, T.XpCounterLevel);
            Style(XpGain, 5, T.XpGainCap, 0f, 1f);
            Style(TokenCount, 5, T.TokenCountCap, 0f, 1f);
            Style(TokenLabel, 5, T.TokenLabelCap, T.TokenLabelGap, T.TokenLabelLevel);
        }

        internal VisorRoundEndPageModel()
        {
            for (int r = 0; r < T.RowBound; r++)
                _rowLines[r] = new string[NotesKept];
            EnsureLabels(CellBase + 2 * T.CellsPerRow);
            ClearData();
        }

        /// <summary>Bumped on every change the drawer shows: a text printed further, a place, a stroke or mark shown or hidden.</summary>
        internal int Version { get; private set; }

        /// <summary>Bumped when a rule, a strip or its points change, or one shows or hides: the drawer rebuilds its strokes then.</summary>
        internal int StrokesVersion { get; private set; }

        /// <summary>How many times <see cref="Step"/> ran: a row's count of the page's frame work.</summary>
        internal int Steps { get; private set; }

        /// <summary>The label slots: <see cref="CellBase"/> and two per cell the cells rows hold so far.</summary>
        internal int LabelCount => _full.Length;

        /// <summary>A block shows, printing, printed or fading.</summary>
        internal bool Present => !float.IsNaN(_appeared[Report]) || !float.IsNaN(_appeared[Fines]) || !float.IsNaN(_appeared[Xp]);

        /// <summary>A block is armed or shows: the drawer steps the page only then.</summary>
        internal bool Running => _armed[Report] || _armed[Fines] || _armed[Xp] || Present;

        /// <summary>The page's bent ink box over the blocks that show, with the light's reach, frame px; zero while none shows.</summary>
        internal float CoverLeft { get; private set; }
        internal float CoverTop { get; private set; }
        internal float CoverRight { get; private set; }
        internal float CoverBottom { get; private set; }

        /// <summary>The page's foot: the lowest text's baseline traced along the bend plus its dark edge; the fit ladder holds it at or above <see cref="VisorRoundEndTable.FootLimit"/>.</summary>
        internal float Foot { get; private set; }

        /// <summary>The fit-ladder step laying out the crew (<see cref="VisorRoundEndTable.CrewLadder"/>).</summary>
        internal int LadderStep => _step;

        /// <summary>The foot step <paramref name="step"/> gave when the page last chose a step (NaN when not tried); the cut step's with the rows it shows.</summary>
        internal float LadderFoot(int step) => _ladderFoot[step];

        /// <summary>The crew rows shown, the source row each one is, and the rows past them ("+N MORE").</summary>
        internal int ShownRows => _shownCount;
        internal int ShownRow(int index) => _shown[index];
        internal int HiddenRows => _moreRows;

        /// <summary>Whether the drawer reads <paramref name="panel"/>'s stock page this frame: armed or showing.</summary>
        internal bool Reads(HudRoundEndPanel panel) =>
            (uint)panel < Panels && (_armed[(int)panel] || !float.IsNaN(_appeared[(int)panel]));

        /// <summary>Whether <paramref name="panel"/>'s block shows (printing, printed or fading).</summary>
        internal bool Shows(HudRoundEndPanel panel) => (uint)panel < Panels && !float.IsNaN(_appeared[(int)panel]);

        /// <summary>Whether the page follows a reveal: a Begin beat came and no End beat or page end since.</summary>
        internal bool Revealing => _revealing;

        /// <summary><paramref name="panel"/>'s block alpha 0..1 (the drawer multiplies the glass gate's into it).</summary>
        internal float BlockAlpha(HudRoundEndPanel panel) => (uint)panel < Panels ? _alpha[(int)panel] : 0f;

        /// <summary>The block a label slot belongs to.</summary>
        internal static HudRoundEndPanel Block(int slot) => (HudRoundEndPanel)WindowPanel[WindowOf(slot)];

        /// <summary>The block a rule belongs to.</summary>
        internal static HudRoundEndPanel RuleBlock(int rule) => rule == FinesRule ? HudRoundEndPanel.Fines : HudRoundEndPanel.Report;

        /// <summary>The block a strip belongs to: the rings the report's, the bar the XP's.</summary>
        internal static HudRoundEndPanel StripBlock(int strip) => strip < BarFill0 ? HudRoundEndPanel.Report : HudRoundEndPanel.XpRank;

        /// <summary>The block a mark belongs to.</summary>
        internal static HudRoundEndPanel MarkBlock(int mark) => mark == FinesMark ? HudRoundEndPanel.Fines : HudRoundEndPanel.Report;

        /// <summary>A shown crew row's name slot; its status is the next slot and its note lines the ones after.</summary>
        internal static int CrewName(int row) => Crew0 + row * CrewSlots;
        internal static int CrewStatus(int row) => CrewName(row) + 1;
        internal static int CrewNote(int row, int line) => CrewName(row) + 2 + line;

        /// <summary>Plain cell <paramref name="cell"/>'s label slot and value slot.</summary>
        internal static int CellLabel(int cell) => CellBase + 2 * cell;
        internal static int CellValue(int cell) => CellBase + 2 * cell + 1;

        /// <summary>The plain cells the cells rows hold.</summary>
        internal int PlainCells => _plainCount;

        /// <summary>The frame font's measured advance per px of cap; a change cuts and places every text again.</summary>
        internal void SetAdvance(float advance)
        {
            if (advance > 0f && advance != _advance)
            {
                _advance = advance;
                _textsDirty = _xpTextsDirty = true;
            }
        }

        /// <summary>The local player's slot (vanilla's player index, -1 for none): its row stays shown when the ladder cuts rows.</summary>
        internal void SetLocalSlot(int slot)
        {
            if (slot != _localSlot)
            {
                _localSlot = slot;
                _textsDirty = true;
            }
        }

        /// <summary>
        /// Arms <paramref name="panel"/>'s block (its attachment's Show cue). <paramref name="late"/>: the attachment was made
        /// while its stock page shows, so the block's first appearance is already printed.
        /// </summary>
        internal void Arm(HudRoundEndPanel panel, bool late)
        {
            if ((uint)panel >= Panels)
                return;
            int p = (int)panel;
            _armed[p] = true;
            if (late && float.IsNaN(_appeared[p]))
                _late[p] = true;
        }

        /// <summary><paramref name="panel"/>'s attachment went: its block goes in the call and waits for a new arm.</summary>
        internal void Detach(HudRoundEndPanel panel)
        {
            if ((uint)panel >= Panels)
                return;
            int p = (int)panel;
            bool shown = !float.IsNaN(_appeared[p]);
            _armed[p] = _late[p] = false;
            _appeared[p] = _goneAt[p] = float.NaN;
            _alpha[p] = 0f;
            if (p == Xp)
                StopXpClocks();
            if (!shown)
                return;
            _layoutDirty = true;
            Version++;
        }

        /// <summary>
        /// A second report's fill or the round's end: every block goes in the call and the page forgets every field, the
        /// XP block's texts, counter, bar and tokens emptied at once.
        /// </summary>
        internal void EndAtOnce()
        {
            for (int p = 0; p < Panels; p++)
                Detach((HudRoundEndPanel)p);
            Array.Clear(_printed, 0, _printed.Length);
            Array.Clear(_ruleShown, 0, RuleCount);
            Array.Clear(_stripShown, 0, StripCount);
            Array.Clear(_markShown, 0, MarkCount);
            _ticksShown = false;
            ClearData();
            Count();
            DeriveXp();
            LayBar();
            Version++;
            StrokesVersion++;
        }

        /// <summary>The report's fields from <paramref name="state"/> (null: none): title, outcome, rows, cells and grade.</summary>
        internal void SetReport(HudRoundEndState state)
        {
            bool changed = Keep(ref _title, state?.Title) | Keep(ref _outcome, state?.Outcome) | Keep(ref _grade, state?.EffectiveGrade);
            bool success = state != null && state.OutcomeSuccess;
            if (success != _outcomeSuccess)
            {
                _outcomeSuccess = success;
                changed = true;
            }

            int cells = state != null ? state.FooterCells.Count : 0;
            changed |= SetCellCount(cells);
            for (int i = 0; i < cells; i++)
            {
                HudRoundEndFooterCell cell = state.FooterCells[i];
                changed |= Keep(ref _cellLabel[i], cell.Label) | Keep(ref _cellValue[i], cell.Value);
                if (cell.IsGrade != _cellGrade[i])
                {
                    _cellGrade[i] = cell.IsGrade;
                    changed = true;
                }
            }

            int rows = state != null ? state.RowCount : 0;
            changed |= SetRowCountCore(rows);
            for (int r = 0; r < _rowCount; r++)
            {
                HudRoundEndRow row = state.Rows[r];
                changed |= SetRowCore(r, row.Slot, row.Name, row.StateName, row.Notes);
            }

            if (changed)
                _textsDirty = true;
        }

        /// <summary>The crew row count, up to <see cref="VisorRoundEndTable.RowBound"/>, for a feed holding more rows than the source state.</summary>
        internal void SetRowCount(int count)
        {
            if (SetRowCountCore(count))
                _textsDirty = true;
        }

        /// <summary>One crew row in the source's order: vanilla's player slot, the name, the state name and the notes text.</summary>
        internal void SetRow(int index, int slot, string name, string stateName, string notes)
        {
            if ((uint)index < (uint)_rowCount && SetRowCore(index, slot, name, stateName, notes))
                _textsDirty = true;
        }

        /// <summary>
        /// Row <paramref name="index"/>'s notes text as the stock page holds it now (a mod writes lines after the fill): a
        /// change lays the page out again and its lines show at once, without a re-print. The same reference costs a compare.
        /// </summary>
        internal void SetRowNotes(int index, string notes)
        {
            if ((uint)index < (uint)_rowCount && KeepNotes(index, notes))
                _textsDirty = true;
        }

        /// <summary>The fines' fields from <paramref name="state"/> (null: none).</summary>
        internal void SetFines(HudRoundEndState state)
        {
            if (Keep(ref _finesLine, state?.FinesLine) | Keep(ref _finesTotal, state?.FinesTotal))
                _textsDirty = true;
        }

        /// <summary>
        /// The XP's fields from <paramref name="state"/> (null: none): rank, counter, fill, gain and level. Only the XP
        /// block follows them; the report's texts and layout never do.
        /// </summary>
        internal void SetXp(HudRoundEndState state)
        {
            int level = state != null ? state.RankLevel : -1, levelXp = state != null ? state.RankLevelXp : -1;
            int span = state != null ? state.RankLevelSpan : 0, gain = state != null ? state.RankGain : 0;
            bool named = _rankName.Length > 0, renamed = Rename(state?.RankLabel), levelled = level != _rankLevel;

            // A level-up while the block shows: the number moved, or with no number known the rank name did.
            if (!float.IsNaN(_appeared[Xp]) && (level >= 1 ? levelled && _rankLevel >= 1 : renamed && named && _rankLevel < 1))
                _accentDue = true;
            if (renamed || levelled || gain != _rankGain)
                _xpTextsDirty = true;
            if (Keep(ref _rankValue, state?.RankValue) | levelled | levelXp != _rankLevelXp | span != _rankLevelSpan)
                _counterDirty = true;
            _rankLevel = level;
            _rankLevelXp = levelXp;
            _rankLevelSpan = span;
            _rankGain = gain;

            float fill = state != null ? state.RankFill : 0f;
            if (fill != _rankFill)
            {
                _rankFill = fill;
                _barDirty = true;
            }
        }

        // The rank as given; true when the name it shows (tags stripped, trimmed, upper-cased) changed. The same text in a new
        // string or a colour-only change costs a compare and allocates nothing.
        private bool Rename(string label)
        {
            if (!Keep(ref _rankLabel, label))
                return false;
            int length = W.CopyUpper(_rankLabel, ref _rankChars);
            if (_rankName.AsSpan().SequenceEqual(new ReadOnlySpan<char>(_rankChars, 0, length)))
                return false;
            _rankName = new string(_rankChars, 0, length);
            return true;
        }

        /// <summary>
        /// The tokens Y4NGZUpgrades' token strip grants now (0 while the strip is hidden or gone): the XP block's token line
        /// shows while the block shows and this is above 0. The same count costs a compare.
        /// </summary>
        internal void SetTokens(int count)
        {
            count = Math.Max(0, count);
            if (count == _tokens)
                return;
            _tokens = count;
            _xpTextsDirty = true;
        }

        /// <summary>
        /// One beat of the owner's reveal: Begin hides every cell and the grade until its Reveal (the footer index, the grade's
        /// <see cref="RoundEndPath.GradeCell"/>); Value is a count-up text for that cell; End settles every cell.
        /// </summary>
        internal void Beat(HudRoundEndBeat beat, int slot, string text)
        {
            switch (beat)
            {
                case HudRoundEndBeat.Begin:
                    _revealing = true;
                    _revealed = 0;
                    Array.Clear(_countUp, 0, _countUp.Length);
                    break;
                case HudRoundEndBeat.Reveal:
                    if ((uint)slot < 31)
                        _revealed |= 1 << slot;
                    break;
                case HudRoundEndBeat.Value:
                    if ((uint)slot >= (uint)_cellCount || string.Equals(_countUp[slot], text, StringComparison.Ordinal))
                        return;
                    _countUp[slot] = text;
                    break;
                case HudRoundEndBeat.End:
                    _revealing = false;
                    Array.Clear(_countUp, 0, _countUp.Length);
                    break;
                default:
                    return;
            }

            _textsDirty = true;
        }

        /// <summary>
        /// One frame at <paramref name="now"/> with whether each block's stock page shows (read only for the panels
        /// <see cref="Reads"/> names): appearances, fades, the print and the strokes shown. True when the drawer has
        /// anything to write. Allocates nothing unless a text changed since the last step.
        /// </summary>
        internal bool Step(float now, bool reportShows, bool finesShows, bool xpShows)
        {
            Steps++;
            if (!Running)
                return false;

            int version = Version;
            bool alphaChanged = false, xpArrived = false;
            for (int p = 0; p < Panels; p++)
            {
                if (!_armed[p] && float.IsNaN(_appeared[p]))
                    continue;
                bool shows = _armed[p] && (p == Report ? reportShows : p == Fines ? finesShows : xpShows);
                if (p == Xp && (!float.IsNaN(_appeared[Report]) || !float.IsNaN(_appeared[Fines])))
                {
                    // The XP block waits while the report or the fines block shows, a fading one included, and a block
                    // appearing over it ends it at once.
                    if (!float.IsNaN(_appeared[p]))
                    {
                        _appeared[p] = _goneAt[p] = float.NaN;
                        _layoutDirty = true;
                    }
                }
                else if (shows)
                {
                    if (float.IsNaN(_appeared[p]))
                    {
                        _appeared[p] = _late[p] ? now - SectionSeconds[p] : now;
                        _late[p] = false;
                        _layoutDirty = true;
                        xpArrived = p == Xp;
                    }

                    _goneAt[p] = float.NaN;
                }
                else if (!float.IsNaN(_appeared[p]))
                {
                    if (float.IsNaN(_goneAt[p]))
                    {
                        _goneAt[p] = now;
                    }
                    else if (now - _goneAt[p] >= T.LeaveSeconds)
                    {
                        _appeared[p] = _goneAt[p] = float.NaN;
                        _layoutDirty = true;
                    }
                }

                float alpha = float.IsNaN(_appeared[p]) ? 0f : float.IsNaN(_goneAt[p]) ? 1f : Clamp01(1f - (now - _goneAt[p]) / T.LeaveSeconds);
                if (alpha != _alpha[p])
                {
                    _alpha[p] = alpha;
                    alphaChanged = true;
                }
            }

            // The XP block's clocks: the token line types on from the block's start, or from the frame its tokens arrive
            // while it shows; a level-up's accent from the frame after it.
            float xp = _appeared[Xp];
            if (float.IsNaN(xp))
                StopXpClocks();
            else if (_tokens <= 0)
                _tokensAt = float.NaN;
            else if (float.IsNaN(_tokensAt))
                _tokensAt = xpArrived ? xp : now;

            if (_accentDue && !float.IsNaN(xp))
                _accentAt = now;
            _accentDue = false;

            if (!Present && !_layoutDirty)
                return alphaChanged;

            if (_textsDirty)
                Derive();
            else if (_layoutDirty)
                Lay();
            if (_counterDirty)
                Count();
            if (_xpTextsDirty)
                DeriveXp();
            if (_barDirty)
                LayBar();

            Print(now);
            PrintXp(now);
            Show(now);
            return alphaChanged || Version != version;
        }

        /// <summary>
        /// The text <paramref name="slot"/> shows now: the printed start of its text, empty while nothing printed. The
        /// counter's is built on each call; the drawer reads <see cref="CounterChars"/> instead.
        /// </summary>
        internal string Text(int slot)
        {
            if (slot == XpCounter)
                return new string(_counter, 0, _printed[slot]);
            string[] prefixes = _prefixes[slot] ?? (_prefixes[slot] = Prefixes(_full[slot]));
            return prefixes[_printed[slot]];
        }

        /// <summary><paramref name="slot"/>'s whole text, printed or not; the counter's is built on each call.</summary>
        internal string FullText(int slot) => slot == XpCounter ? new string(_counter, 0, _counterLength) : _full[slot];

        /// <summary>How many of <paramref name="slot"/>'s characters print now.</summary>
        internal int Printed(int slot) => _printed[slot];

        /// <summary>The XP counter's characters, the first <see cref="CounterLength"/> its text; the drawer hands the printed start to the label as is.</summary>
        internal char[] CounterChars => _counter;
        internal int CounterLength => _counterLength;

        /// <summary><paramref name="slot"/>'s baseline start, flat frame px (the drawer bends it).</summary>
        internal float X(int slot) => _x[slot];
        internal float Y(int slot) => _y[slot];

        /// <summary><paramref name="slot"/>'s cap height, frame px (a crew note's follows the ladder step).</summary>
        internal float Cap(int slot) => _cap[slot];

        /// <summary><paramref name="slot"/>'s letter gap, frame px.</summary>
        internal float Spacing(int slot) => _spacing[slot];

        /// <summary><paramref name="slot"/>'s ink level.</summary>
        internal float Level(int slot) => _level[slot];

        /// <summary>True when <paramref name="slot"/> draws in the warning colour.</summary>
        internal bool Warn(int slot) => _warn[slot];

        /// <summary><paramref name="slot"/>'s width on the flat page, frame px, at the measured advance.</summary>
        internal float Width(int slot) =>
            slot == XpCounter ? W.Width(_counterLength, Cap(slot), Spacing(slot), _advance) : W.Width(_full[slot], Cap(slot), Spacing(slot), _advance);

        internal bool RuleShown(int rule) => _ruleShown[rule];
        internal VisorRoundEndRule Rule(int rule) => _rules[rule];
        internal bool StripShown(int strip) => _stripShown[strip];
        internal VisorRoundEndStrip Strip(int strip) => _strips[strip];
        internal VisorRoundEndPoint Point(int index) => _points[index];
        internal bool MarkShown(int mark) => _markShown[mark];
        internal VisorRoundEndMark Mark(int mark) => _marks[mark];

        /// <summary>The collected ticks show: the first tick's foot centre at flat (<see cref="TicksX"/>, <see cref="TicksY"/>), <see cref="TicksLit"/> of ten lit.</summary>
        internal bool TicksShown => _ticksShown;
        internal float TicksX => _ticksX;
        internal float TicksY => _ticksY;
        internal int TicksLit => _ticksLit;

        private void ClearData()
        {
            _title = _outcome = _grade = _finesLine = _finesTotal = _rankLabel = _rankName = _rankValue = string.Empty;
            _outcomeSuccess = _revealing = false;
            _rowCount = _cellCount = _revealed = _rankGain = _tokens = 0;
            _rankLevel = _rankLevelXp = -1;
            _rankLevelSpan = 0;
            _rankFill = 0f;
            _xpTextsDirty = _counterDirty = _barDirty = true;
            for (int r = 0; r < T.RowBound; r++)
            {
                _rowName[r] = _rowNotes[r] = _rowState[r] = string.Empty;
                _rowSlot[r] = -1;
                _rowNoteCount[r] = 0;
                Array.Clear(_rowLines[r], 0, NotesKept);
            }

            for (int i = 0; i < _cellLabel.Length; i++)
            {
                _cellLabel[i] = _cellValue[i] = string.Empty;
                _cellGrade[i] = false;
                _countUp[i] = null;
            }

            _textsDirty = true;
        }

        private bool SetRowCountCore(int count)
        {
            count = Math.Max(0, Math.Min(count, T.RowBound));
            if (count == _rowCount)
                return false;
            _rowCount = count;
            return true;
        }

        private bool SetRowCore(int index, int slot, string name, string stateName, string notes)
        {
            bool changed = Keep(ref _rowName[index], name) | Keep(ref _rowState[index], stateName) | KeepNotes(index, notes);
            if (slot != _rowSlot[index])
            {
                _rowSlot[index] = slot;
                changed = true;
            }

            return changed;
        }

        private bool KeepNotes(int index, string notes)
        {
            if (!Keep(ref _rowNotes[index], notes))
                return false;
            _rowNoteCount[index] = W.NoteLines(_rowNotes[index], _rowLines[index]);
            return true;
        }

        private bool SetCellCount(int count)
        {
            if (count == _cellCount)
                return false;
            if (count > _cellLabel.Length)
            {
                int old = _cellLabel.Length, size = Math.Max(count, old * 2);
                Array.Resize(ref _cellLabel, size);
                Array.Resize(ref _cellValue, size);
                Array.Resize(ref _countUp, size);
                Array.Resize(ref _cellGrade, size);
                Array.Resize(ref _plain, size);
                for (int i = old; i < size; i++)
                    _cellLabel[i] = _cellValue[i] = string.Empty;
            }

            _cellCount = count;
            return true;
        }

        // Every text from the fields (allocates; only after a field changed), the ladder step, then the places.
        private void Derive()
        {
            _textsDirty = false;
            _reportOn = _rowCount > 0 || _cellCount > 0 || _grade.Length > 0 || _title.Length > 0;
            bool report = _reportOn;
            Put(HeadTitle, report ? (_title.Length > 0 ? W.Upper(_title) : W.ReportTitle) : string.Empty);
            Put(HeadGrade, report && _grade.Length > 0 ? HudRoundEndState.GradeLabel : string.Empty);
            bool outcome = report && W.Upper(_outcome).Length > 0;
            Put(Outcome, outcome ? W.Upper(_outcome) : string.Empty);
            _warn[Outcome] = outcome && !_outcomeSuccess;

            int collected = _collected = CollectedIndex();
            string got = string.Empty, of = string.Empty, label = string.Empty;
            _ticksPresent = false;
            _ticksLit = 0;
            if (report && collected >= 0)
            {
                string value = _countUp[collected] ?? _cellValue[collected];
                if (W.TryCollected(value, out got, out of, out float share))
                {
                    _ticksPresent = true;
                    _ticksLit = W.Lit(share);
                }
                else
                {
                    got = W.Upper(value);
                }

                // The cell feeds the row its amounts; the row's label is always COLLECTED.
                label = W.Collected;
            }

            Put(CollectedGot, got);
            Put(CollectedOf, of);
            Put(CollectedLabel, label);
            _gate[CollectedGot] = _gate[CollectedOf] = _gate[CollectedLabel] = collected;
            Put(Grade, report ? W.Upper(_grade) : string.Empty);
            _gate[Grade] = RoundEndPath.GradeCell;

            _lost = false;
            for (int r = 0; report && r < _rowCount; r++)
                _lost |= _rowState[r] == HudRoundEndState.StateDead || _rowState[r] == HudRoundEndState.StateMissing;

            W.SplitFines(_finesLine, out string finesText, out string finesShare);
            Put(FinesLabel, (_reportOn && _lost) || _finesLine.Length > 0 || _finesTotal.Length > 0 ? W.Fines : string.Empty);
            Put(FinesShare, finesShare);
            Put(FinesDue, W.Due(_finesTotal));
            float amounts = Width(FinesDue) + (Width(FinesShare) > 0f ? T.AmountGap + Width(FinesShare) : 0f);
            Put(FinesText, W.Cut(finesText, T.NotesCap, T.Gap1, _advance, T.Right - amounts - T.ColumnGap - T.StatusX));
            _warn[FinesLabel] = _warn[FinesText] = _warn[FinesShare] = _warn[FinesDue] = true;

            DeriveCells(report);
            ChooseStep(report ? _rowCount : 0);
            Version++;
        }

        // The ladder's first step whose foot holds; the last one keeps as many rows as fit, the local player's among them.
        // Each try derives the crew's texts and lays the page out, so the chosen step leaves both in place.
        private void ChooseStep(int count)
        {
            int last = T.CrewLadder.Length - 1;
            for (int s = 0; s <= last; s++)
                _ladderFoot[s] = float.NaN;
            for (int s = 0; s < last; s++)
            {
                if (Try(s, count, count))
                    return;
            }

            for (int k = count; k >= 1; k--)
            {
                if (Try(last, count, k))
                    return;
            }

            Try(last, count, Math.Min(count, 1));
        }

        // The page laid out with step s showing shown of count rows; true when its foot holds.
        private bool Try(int s, int count, int shown)
        {
            _step = s;
            SelectRows(count, shown);
            _crewBottom = Flow(s);
            DeriveCrew();
            Lay();
            _ladderFoot[s] = Foot;
            return Foot <= T.FootLimit;
        }

        // The first shown rows in the source's order; when rows are left out, the local player's row takes the last place.
        private void SelectRows(int count, int shown)
        {
            _shownCount = shown;
            for (int r = 0; r < shown; r++)
                _shown[r] = r;
            if (shown > 0 && shown < count && _localSlot >= 0)
            {
                for (int r = shown; r < count; r++)
                {
                    if (_rowSlot[r] == _localSlot)
                    {
                        _shown[shown - 1] = r;
                        break;
                    }
                }
            }

            _moreRows = count - shown;
        }

        // Each shown row's column and baseline under step s, a row pair as tall as its taller row, then the "+N MORE" line
        // at the page's left one pitch under the last pair; returns the lowest line's baseline.
        private float Flow(int s)
        {
            VisorRoundEndCrewStep step = T.CrewLadder[s];
            bool two = step.Columns > 1;
            int left = two ? (_shownCount + 1) / 2 : _shownCount;
            float top = T.CrewY, bottom = T.CrewY;
            for (int i = 0; i < left; i++)
            {
                _rowX[i] = T.Left;
                _rowY[i] = top;
                float height = Extra(step, i);
                int b = left + i;
                if (two && b < _shownCount)
                {
                    _rowX[b] = T.RightColumnX;
                    _rowY[b] = top;
                    height = Math.Max(height, Extra(step, b));
                }

                bottom = top + height;
                top = bottom + step.Pitch;
            }

            if (_moreRows > 0)
            {
                _rowX[_shownCount] = T.Left;
                _rowY[_shownCount] = top;
                bottom = top;
            }

            return bottom;
        }

        // How far a shown row's lowest line sits under its baseline in a step.
        private float Extra(VisorRoundEndCrewStep step, int entry)
        {
            if (entry >= _shownCount)
                return 0f;
            int count = _rowNoteCount[_shown[entry]];
            switch (step.Notes)
            {
                case VisorRoundEndNotes.Beside:
                    return Math.Max(0, Math.Min(count, T.RowNoteSlots) - 1) * step.NoteStep;
                case VisorRoundEndNotes.Under:
                    return Math.Min(count, T.RowNoteSlots) * step.NoteStep;
                case VisorRoundEndNotes.Joined:
                    return count > 0 ? step.NoteStep : 0f;
                default:
                    return 0f;
            }
        }

        // The page's foot: the lowest laid text's baseline traced along the bend over its span, plus the text's dark edge.
        private float MeasureFoot()
        {
            float low = float.MinValue;
            for (int slot = 0; slot < _full.Length; slot++)
            {
                if (_full[slot].Length == 0 || (!_finesOn && Block(slot) == HudRoundEndPanel.Fines) || Block(slot) == HudRoundEndPanel.XpRank)
                    continue;
                float x0 = _x[slot], span = Width(slot);
                for (int i = 0; i <= FootSamples; i++)
                    low = Math.Max(low, VisorGlassBend.Y(x0 + span * i / FootSamples, _y[slot]));
            }

            return low == float.MinValue ? T.HeadRuleY : low + T.FootEdge;
        }

        // The shown rows' names, status words and notes in the current step, each cut to its column; the heads over each
        // column; a note slot takes the step's cap, gap and level.
        private void DeriveCrew()
        {
            VisorRoundEndCrewStep step = T.CrewLadder[_step];
            bool two = step.Columns > 1, crew = _shownCount > 0, plus = step.Notes == VisorRoundEndNotes.Count;
            Put(ColCrew, crew ? W.Columns0 : string.Empty);
            Put(ColStatus, crew ? W.Columns1 : string.Empty);
            Put(ColNotes, crew && !two ? W.Columns2 : string.Empty);
            Put(ColCrewRight, crew && two ? W.Columns0 : string.Empty);
            Put(ColStatusRight, crew && two ? W.Columns1 : string.Empty);
            Put(ColNotesRight, string.Empty);

            float nameRoom = two ? T.NameColumn : step.StatusOffset - NameOffset - T.ColumnGap;
            float noteCap = plus ? T.LabelCap : step.NoteCap, noteGap = plus ? T.Gap3 : 0f, noteLevel = plus ? T.LabelLevel : T.NotesLevel;
            for (int r = 0; r < T.RowBound; r++)
            {
                bool live = r < _shownCount;
                int d = live ? _shown[r] : 0;
                Put(CrewName(r), live ? W.Cut(W.Upper(_rowName[d]), T.NameCap, T.Gap15, _advance, nameRoom) : string.Empty);
                string word = live ? W.StateWord(_rowState[d]) : string.Empty;
                bool warn = word == W.Deceased || word == W.Missing;
                Put(CrewStatus(r), word);
                _warn[CrewStatus(r)] = warn;
                _level[CrewStatus(r)] = warn ? 1f : T.AliveLevel;

                int notes = live ? _rowNoteCount[d] : 0;
                float nameX = (live ? _rowX[r] : T.Left) + NameOffset;
                float room = step.Notes == VisorRoundEndNotes.Beside ? T.Right - T.NotesX
                    : (two && nameX < T.RightColumnX ? T.LeftColumnEnd : T.Right) - nameX;
                string[] lines = _rowLines[d];
                for (int k = 0; k < T.RowNoteSlots; k++)
                {
                    int slot = CrewNote(r, k);
                    _cap[slot] = noteCap;
                    _spacing[slot] = noteGap;
                    _level[slot] = noteLevel;
                    string text = null;
                    switch (step.Notes)
                    {
                        case VisorRoundEndNotes.Beside:
                        case VisorRoundEndNotes.Under:
                            if (k < notes)
                                text = W.Cut(k == T.RowNoteSlots - 1 && notes > T.RowNoteSlots ? W.More(notes - k) : lines[k], noteCap, 0f, _advance, room);
                            break;
                        case VisorRoundEndNotes.Joined:
                            if (k == 0)
                                text = W.JoinNotes(lines, notes, noteCap, 0f, _advance, room);
                            break;
                        default:
                            if (k == 0 && notes > 0)
                                text = W.More(notes);
                            break;
                    }

                    Put(slot, text);
                }
            }

            Put(CrewMore, _moreRows > 0 ? W.MoreRows(_moreRows) : string.Empty);
        }

        // The plain cells (every cell but the grade and the collected one), four a row, each cut short of the next column
        // and the centre; a cell repeating the outcome takes its colour.
        private void DeriveCells(bool report)
        {
            _plainCount = 0;
            for (int i = 0; report && i < _cellCount; i++)
            {
                if (!_cellGrade[i] && i != _collected)
                    _plain[_plainCount++] = i;
            }

            EnsureLabels(CellBase + 2 * _plainCount);
            int cells = (LabelCount - CellBase) / 2;
            for (int c = 0; c < cells; c++)
            {
                if (c >= _plainCount)
                {
                    Put(CellLabel(c), string.Empty);
                    Put(CellValue(c), string.Empty);
                    _warn[CellValue(c)] = false;
                    _gate[CellLabel(c)] = _gate[CellValue(c)] = -1;
                    continue;
                }

                int i = _plain[c], column = c % T.CellsPerRow;
                string label = W.Upper(_cellLabel[i]);
                string value = W.Upper(_countUp[i] ?? _cellValue[i]);
                if (value.Length == 0 && label == W.Contract)
                    value = W.NoContract;
                float room = CellLimit[column] - CellX[column];
                Put(CellLabel(c), W.Cut(label, T.LabelCap, T.Gap5, _advance, room));
                Put(CellValue(c), W.Cut(value, T.CellValueCap, T.Gap2, _advance, room));
                _warn[CellValue(c)] = !_outcomeSuccess && W.Repeats(value, _outcome);
                _gate[CellLabel(c)] = _gate[CellValue(c)] = i;
            }
        }

        // The XP block's texts from its fields (allocates; only after one changed) and their fixed places: RANK and the
        // number only while the level is known, the rank cut to the bar's width, the gain in the counter's unit, and the
        // token line while tokens are granted, its count before its label.
        private void DeriveXp()
        {
            _xpTextsDirty = false;
            bool level = _rankLevel >= 1, tokens = _tokens > 0;
            Put(XpLabel, level ? W.Rank : string.Empty);
            Put(XpLevel, level ? _rankLevel.ToString("00", CultureInfo.InvariantCulture) : string.Empty);
            Put(XpRank, W.Cut(_rankName, T.XpRankCap, T.XpRankGap, _advance, T.Right - T.BarLeft));
            Put(XpGain, W.Gain(_rankGain, _counterXp));
            Put(TokenCount, tokens ? W.More(_tokens) : string.Empty);
            Put(TokenLabel, tokens ? (_tokens == 1 ? W.TokenGranted : W.TokensGranted) : string.Empty);
            Place(XpLabel, T.Left, T.XpLabelY);
            Place(XpLevel, T.Left + T.XpLevelLead, T.XpLevelY);
            Place(XpRank, T.BarLeft, T.XpRankY);
            Place(XpCounter, T.BarLeft, T.XpCounterY);
            PlaceRight(XpGain, T.Right, T.XpCounterY);
            PlaceRight(TokenLabel, T.Right, T.TokenY);
            PlaceRight(TokenCount, T.Right - Width(TokenLabel) - T.TokenCountGap, T.TokenY);
            Version++;
        }

        // The counter's characters, allocation-free: the level's XP of its span while the provider states both, else the
        // stock counter text tag-stripped, trimmed and upper-cased. Its unit words the gain.
        private void Count()
        {
            _counterDirty = false;
            _counterLength = _rankLevel >= 1 && _rankLevelSpan > 0 && _rankLevelXp >= 0
                ? W.LevelCounter(_rankLevelXp, _rankLevelSpan, ref _counter)
                : W.CopyUpper(_rankValue, ref _counter);
            if (_printed[XpCounter] > _counterLength)
                _printed[XpCounter] = _counterLength;
            bool xp = W.EndsInXp(_counter, _counterLength);
            if (xp != _counterXp)
            {
                _counterXp = xp;
                _xpTextsDirty = true;
            }

            Version++;
        }

        // The report's and the fines' places, rules, rings and marks from the texts and the flow, then the box; allocation-free.
        private void Lay()
        {
            _layoutDirty = false;
            Array.Clear(_rulePresent, 0, RuleCount);
            Array.Clear(_stripPresent, 0, BarFill0);
            Array.Clear(_markPresent, 0, MarkCount);
            _pointCount = 0;

            Place(HeadTitle, T.Left, T.HeadY);
            PlaceRight(HeadGrade, T.Right, T.HeadY);
            bool failed = _warn[Outcome];
            Place(Outcome, failed ? T.NameX : T.Left, T.OutcomeY);
            SetMark(OutcomeMark, failed, false, T.MarkX, T.OutcomeY + T.MarkBelow, T.OutcomeMarkHeight);

            float x = T.Left;
            Place(CollectedGot, x, T.CollectedY);
            x += Next(CollectedGot, T.CollectedGap);
            Place(CollectedOf, x, T.CollectedY);
            x += Next(CollectedOf, T.CollectedGap);
            Place(CollectedLabel, x, T.CollectedY);
            _ticksX = x + Width(CollectedLabel) + T.TicksGap;
            _ticksY = T.CollectedY;
            PlaceRight(Grade, T.Right, T.GradeY);
            SetRule(HeadRule, _reportOn, T.Left, T.Right, T.HeadRuleY, T.RuleLevel, T.RuleWidth);

            float y = T.HeadRuleY;
            if (_shownCount > 0 || _moreRows > 0)
            {
                LayCrew();
                y = _crewBottom + T.RowRuleBelow;
                SetRule(CrewRule, true, T.Left, T.Right, y, T.RuleLevel, T.RuleWidth);
            }

            _finesOn = !float.IsNaN(_appeared[Fines]) || (_reportOn && _lost);
            if (_finesOn)
            {
                float fy = y + T.RowBelowRule;
                Place(FinesLabel, T.NameX, fy);
                Place(FinesText, T.StatusX, fy);
                float due = T.Right - Width(FinesDue);
                Place(FinesDue, due, fy + T.AmountBelow);
                Place(FinesShare, due - (Width(FinesDue) > 0f ? T.AmountGap : 0f) - Width(FinesShare), fy + T.AmountBelow);
                SetMark(FinesMark, true, true, T.MarkX, fy + T.FinesMarkBelow, T.FinesMarkHeight);
                y = fy + T.RowRuleBelow;
                SetRule(FinesRule, true, T.Left, T.Right, y, T.RuleLevel, T.RuleWidth);
            }

            _reportBottom = _rulePresent[CrewRule] ? _rules[CrewRule].Y : T.HeadRuleY;
            _cellsOn = _reportOn && _plainCount > 0;
            if (_cellsOn)
            {
                int cellRows = (_plainCount + T.CellsPerRow - 1) / T.CellsPerRow;
                for (int c = 0; c < _plainCount; c++)
                {
                    float rowY = y + (c / T.CellsPerRow) * T.CellRowPitch;
                    Place(CellLabel(c), CellX[c % T.CellsPerRow], rowY + T.CellLabelBelow);
                    Place(CellValue(c), CellX[c % T.CellsPerRow], rowY + T.CellValueBelow);
                }

                y += T.CellRuleBelow + (cellRows - 1) * T.CellRowPitch;
                SetRule(CellsRule, true, T.Left, T.Right, y, T.RuleLevel, T.RuleWidth);
                _reportBottom = y;
            }

            Foot = MeasureFoot();
            LayBox();
            Version++;
            StrokesVersion++;
        }

        // The crew entries at their flow places, with their marks and the "+N MORE" line.
        private void LayCrew()
        {
            VisorRoundEndCrewStep step = T.CrewLadder[_step];
            Place(ColCrew, T.Left + NameOffset, T.ColumnsY);
            Place(ColStatus, T.Left + step.StatusOffset, T.ColumnsY);
            Place(ColNotes, T.NotesX, T.ColumnsY);
            Place(ColCrewRight, T.RightColumnX + NameOffset, T.ColumnsY);
            Place(ColStatusRight, T.RightColumnX + step.StatusOffset, T.ColumnsY);
            Place(ColNotesRight, T.RightColumnX + NameOffset, T.ColumnsY);

            for (int r = 0; r < _shownCount; r++)
            {
                float columnX = _rowX[r], row = _rowY[r];
                Place(CrewName(r), columnX + NameOffset, row);
                float status = columnX + step.StatusOffset;
                Place(CrewStatus(r), status, row);
                for (int k = 0; k < T.RowNoteSlots; k++)
                {
                    switch (step.Notes)
                    {
                        case VisorRoundEndNotes.Beside:
                            Place(CrewNote(r, k), T.NotesX, row + k * step.NoteStep);
                            break;
                        case VisorRoundEndNotes.Under:
                        case VisorRoundEndNotes.Joined:
                            Place(CrewNote(r, k), columnX + NameOffset, row + (k + 1) * step.NoteStep);
                            break;
                        default:
                            Place(CrewNote(r, k), status + Width(CrewStatus(r)) + T.PlusGap, row);
                            break;
                    }
                }

                float markX = columnX + (T.MarkX - T.Left);
                if (_warn[CrewStatus(r)])
                    SetMark(RowMark0 + r, true, false, markX, row + T.MarkBelow, T.CrewMarkHeight);
                else if (_full[CrewStatus(r)].Length > 0)
                    Ring(Ring0 + r, markX, row - T.RingAbove);
            }

            if (_moreRows > 0)
                Place(CrewMore, _rowX[_shownCount] + NameOffset, _rowY[_shownCount]);
        }

        // The bar from the meter: segment i lit to its share of fill x 15 - i; a lit share fills from the segment's left at
        // 1.0, an unlit or part-lit segment keeps its outline. Each segment's points sit at a fixed place; allocation-free.
        private void LayBar()
        {
            _barDirty = false;
            float lit = Clamp01(_rankFill) * T.BarSegments;
            for (int i = 0; i < T.BarSegments; i++)
            {
                float x0 = T.BarLeft + i * (T.BarSegmentWidth + T.BarGap), share = Clamp01(lit - i);
                int first = ReportPoints + i * BarPoints;
                _stripPresent[BarFill0 + i] = share > 0f;
                if (share > 0f)
                    LitBand(BarFill0 + i, first, x0, T.BarSegmentWidth * share);
                _stripPresent[BarOutline0 + i] = share < 1f;
                if (share < 1f)
                    SegmentOutline(BarOutline0 + i, first + 2, x0, x0 + T.BarSegmentWidth);
            }

            Version++;
            StrokesVersion++;
        }

        // A lit share as one band, its squared ends reaching the share's edges: along the bar as wide as the bar is tall, or
        // upright as wide as the share when that is narrower.
        private void LitBand(int strip, int first, float x0, float width)
        {
            float h = T.BarHeight;
            if (width >= h)
            {
                float y = T.BarTop + h * 0.5f;
                SetPoint(first, x0 + h * 0.5f, y, 1f);
                SetPoint(first + 1, x0 + width - h * 0.5f, y, 1f);
                _strips[strip] = new VisorRoundEndStrip(first, 2, h, false);
                return;
            }

            float x = x0 + width * 0.5f;
            SetPoint(first, x, T.BarTop + width * 0.5f, 1f);
            SetPoint(first + 1, x, T.BarTop + h - width * 0.5f, 1f);
            _strips[strip] = new VisorRoundEndStrip(first, 2, width, false);
        }

        // A segment's closed outline, inset by half its width.
        private void SegmentOutline(int strip, int first, float x0, float x1)
        {
            float inset = T.BarOutlineWidth * 0.5f, y0 = T.BarTop + inset, y1 = T.BarTop + T.BarHeight - inset;
            SetPoint(first, x0 + inset, y0, T.BarRestLevel);
            SetPoint(first + 1, x1 - inset, y0, T.BarRestLevel);
            SetPoint(first + 2, x1 - inset, y1, T.BarRestLevel);
            SetPoint(first + 3, x0 + inset, y1, T.BarRestLevel);
            _strips[strip] = new VisorRoundEndStrip(first, 4, T.BarOutlineWidth, true);
        }

        // The bent box over the blocks that show, across the page's columns.
        private void LayBox()
        {
            float left = Math.Min(T.Left, T.MarkX - T.FinesMarkHeight * 0.6f), right = T.Right;
            float high = float.MaxValue, low = float.MinValue;
            bool any = false;
            if (!float.IsNaN(_appeared[Report]) && _reportOn)
            {
                Span(left, right, T.HeadY - T.LabelCap, ref high, ref low);
                Span(left, right, _reportBottom, ref high, ref low);
                any = true;
            }

            if (!float.IsNaN(_appeared[Fines]) && _finesOn)
            {
                Span(left, right, _y[FinesLabel] - T.FinesMarkHeight, ref high, ref low);
                Span(left, right, _rules[FinesRule].Y, ref high, ref low);
                any = true;
            }

            if (!float.IsNaN(_appeared[Xp]))
            {
                Span(left, right, T.XpBoxTop, ref high, ref low);
                Span(left, right, T.XpBoxBottom, ref high, ref low);
                any = true;
            }

            if (!any)
            {
                CoverLeft = CoverTop = CoverRight = CoverBottom = 0f;
                return;
            }

            CoverLeft = left - T.CoverMargin;
            CoverRight = right + T.CoverMargin;
            CoverTop = high - T.CoverMargin;
            CoverBottom = low + T.CoverMargin;
        }

        // Each window's characters printed in reading order at its progress; a cell or the grade a reveal holds stays out.
        private void Print(float now)
        {
            Array.Clear(_windowTotal, 0, Windows);
            for (int i = 0; i < _order.Length; i++)
            {
                int slot = _order[i];
                if (!Held(slot))
                    _windowTotal[WindowOf(slot)] += _full[slot].Length;
            }

            for (int w = 0; w < Windows; w++)
            {
                float appeared = _appeared[WindowPanel[w]];
                float progress = float.IsNaN(appeared) ? 0f : Clamp01((now - appeared - WindowStart[w]) / (WindowEnd[w] - WindowStart[w]));
                _budget[w] = (int)Math.Round(_windowTotal[w] * progress, MidpointRounding.AwayFromZero);
            }

            for (int i = 0; i < _order.Length; i++)
            {
                int slot = _order[i], w = WindowOf(slot), printed = 0;
                if (!Held(slot))
                {
                    printed = Math.Min(_full[slot].Length, _budget[w]);
                    _budget[w] -= printed;
                }

                if (printed != _printed[slot])
                {
                    _printed[slot] = printed;
                    Version++;
                }
            }
        }

        // The XP block's print: its texts in reading order over XpSeconds from its appearance (the counter's characters
        // among them), the token line over TokenSeconds from its own start, and a level-up's accent re-typing the number,
        // then the rank, over AccentSeconds.
        private void PrintXp(float now)
        {
            int label = _full[XpLabel].Length, level = _full[XpLevel].Length, rank = _full[XpRank].Length;
            int gain = _full[XpGain].Length, count = _full[TokenCount].Length, granted = _full[TokenLabel].Length;
            int budget = Budget(_appeared[Xp], now, T.XpSeconds, label + level + rank + _counterLength + gain);
            int tokens = Budget(_tokensAt, now, T.TokenSeconds, count + granted);
            int accent = level + rank;
            if (!float.IsNaN(_accentAt))
            {
                if (now - _accentAt >= T.AccentSeconds)
                    _accentAt = float.NaN;
                else
                    accent = Budget(_accentAt, now, T.AccentSeconds, accent);
            }

            int accentLevel = Math.Min(level, accent);
            Type(XpLabel, Take(label, ref budget));
            Type(XpLevel, Math.Min(Take(level, ref budget), accentLevel));
            Type(XpRank, Math.Min(Take(rank, ref budget), accent - accentLevel));
            Type(XpCounter, Take(_counterLength, ref budget));
            Type(XpGain, Take(gain, ref budget));
            Type(TokenCount, Take(count, ref tokens));
            Type(TokenLabel, Take(granted, ref tokens));
        }

        // The characters of total a typewriter started at start prints by now over seconds; none before it starts.
        private static int Budget(float start, float now, float seconds, int total) =>
            float.IsNaN(start) ? 0 : (int)Math.Round(total * Clamp01((now - start) / seconds), MidpointRounding.AwayFromZero);

        // Up to length characters of what is left.
        private static int Take(int length, ref int budget)
        {
            int taken = Math.Min(length, budget);
            budget -= taken;
            return taken;
        }

        private void Type(int slot, int printed)
        {
            if (printed == _printed[slot])
                return;
            _printed[slot] = printed;
            Version++;
        }

        // The XP block's token line and accent stop: it went, or it does not show.
        private void StopXpClocks()
        {
            _tokensAt = _accentAt = float.NaN;
            _accentDue = false;
        }

        // Which rules, strips, marks and ticks show now: rules at their block's times, the rest with the text they belong to.
        private void Show(float now)
        {
            float report = now - _appeared[Report], fines = now - _appeared[Fines];
            bool changed = false, strokes = false, xp = !float.IsNaN(_appeared[Xp]);
            Flag(_ruleShown, HeadRule, _rulePresent[HeadRule] && report >= T.CollectedEnd, true, ref changed, ref strokes);
            Flag(_ruleShown, CrewRule, _rulePresent[CrewRule] && report >= T.CrewEnd, true, ref changed, ref strokes);
            Flag(_ruleShown, FinesRule, _rulePresent[FinesRule] && fines >= T.FinesSeconds, true, ref changed, ref strokes);
            Flag(_ruleShown, CellsRule, _rulePresent[CellsRule] && report >= T.ReportEnd, true, ref changed, ref strokes);
            for (int r = 0; r < T.RowBound; r++)
            {
                bool name = _printed[CrewName(r)] > 0;
                Flag(_stripShown, Ring0 + r, _stripPresent[Ring0 + r] && name, true, ref changed, ref strokes);
                Flag(_markShown, RowMark0 + r, _markPresent[RowMark0 + r] && name, false, ref changed, ref strokes);
            }

            for (int s = BarFill0; s < StripCount; s++)
                Flag(_stripShown, s, _stripPresent[s] && xp, true, ref changed, ref strokes);
            Flag(_markShown, OutcomeMark, _markPresent[OutcomeMark] && _printed[Outcome] > 0, false, ref changed, ref strokes);
            Flag(_markShown, FinesMark, _markPresent[FinesMark] && _printed[FinesLabel] > 0, false, ref changed, ref strokes);
            bool ticks = _ticksPresent && _printed[CollectedLabel] > 0;
            if (ticks != _ticksShown)
            {
                _ticksShown = ticks;
                changed = true;
            }

            if (strokes)
                StrokesVersion++;
            if (changed)
                Version++;
        }

        private static void Flag(bool[] flags, int index, bool on, bool stroke, ref bool changed, ref bool strokes)
        {
            if (flags[index] == on)
                return;
            flags[index] = on;
            changed = true;
            strokes |= stroke;
        }

        private bool Held(int slot)
        {
            int gate = _gate[slot];
            return _revealing && gate >= 0 && gate < 31 && (_revealed & (1 << gate)) == 0;
        }

        // The collected cell: the first plain cell labelled COLLECTED, else the first whose value reads as two amounts.
        private int CollectedIndex()
        {
            for (int i = 0; i < _cellCount; i++)
            {
                if (!_cellGrade[i] && W.Upper(_cellLabel[i]) == W.Collected)
                    return i;
            }

            for (int i = 0; i < _cellCount; i++)
            {
                if (!_cellGrade[i] && W.TryCollected(_cellValue[i], out _, out _, out _))
                    return i;
            }

            return -1;
        }

        // Grows the label slots to count (the cells' slots), never shrinking; the print order follows.
        private void EnsureLabels(int count)
        {
            int old = _full.Length;
            if (count <= old)
                return;
            Array.Resize(ref _full, count);
            Array.Resize(ref _prefixes, count);
            Array.Resize(ref _cap, count);
            Array.Resize(ref _spacing, count);
            Array.Resize(ref _printed, count);
            Array.Resize(ref _x, count);
            Array.Resize(ref _y, count);
            Array.Resize(ref _level, count);
            Array.Resize(ref _warn, count);
            Array.Resize(ref _gate, count);
            for (int i = old; i < count; i++)
            {
                _full[i] = string.Empty;
                _prefixes[i] = NoText;
                _level[i] = BaseLevel(i);
                _cap[i] = BaseCap(i);
                _spacing[i] = BaseSpacing(i);
                _gate[i] = -1;
            }

            // Reading order: head, collected and grade, column heads, crew rows, cells, then fines; the XP block prints on
            // its own (PrintXp).
            var order = new int[count - (TokenLabel - XpLabel + 1)];
            int n = 0;
            for (int s = HeadTitle; s <= ColNotesRight; s++)
                order[n++] = s;
            for (int s = Crew0; s < CellBase; s++)
                order[n++] = s;
            order[n++] = CrewMore;
            for (int s = CellBase; s < count; s++)
                order[n++] = s;
            for (int s = FinesLabel; s <= FinesDue; s++)
                order[n++] = s;
            _order = order;
        }

        private void Put(int slot, string text)
        {
            text = text ?? string.Empty;
            if (string.Equals(_full[slot], text, StringComparison.Ordinal))
                return;
            _full[slot] = text;
            _prefixes[slot] = text.Length == 0 ? NoText : null;

            if (_printed[slot] > text.Length)
                _printed[slot] = text.Length;
            Version++;
        }

        // Every start of text, built once per text change when the drawer first reads it.
        private static string[] Prefixes(string text)
        {
            var prefixes = new string[text.Length + 1];
            prefixes[0] = string.Empty;
            for (int k = 1; k < text.Length; k++)
                prefixes[k] = text.Substring(0, k);
            prefixes[text.Length] = text;
            return prefixes;
        }

        private void Place(int slot, float x, float y)
        {
            _x[slot] = x;
            _y[slot] = y;
        }

        private void PlaceRight(int slot, float right, float y) => Place(slot, right - Width(slot), y);

        // The room a text takes before the next piece on its row: its width and the gap, nothing for no text.
        private float Next(int slot, float gap)
        {
            float width = Width(slot);
            return width > 0f ? width + gap : 0f;
        }

        private void SetRule(int rule, bool present, float x0, float x1, float y, float level, float width)
        {
            _rulePresent[rule] = present;
            _rules[rule] = new VisorRoundEndRule(x0, x1, y, level, width);
        }

        private void SetMark(int mark, bool present, bool big, float x, float footY, float height)
        {
            _markPresent[mark] = present;
            _marks[mark] = new VisorRoundEndMark(big, x, footY, height);
        }

        private void Ring(int strip, float cx, float cy)
        {
            BeginStrip(strip, T.RingWidth, true);
            for (int i = 0; i < T.RingPoints; i++)
            {
                double a = 2d * Math.PI * i / T.RingPoints;
                AddPoint(cx + T.RingRadius * (float)Math.Cos(a), cy + T.RingRadius * (float)Math.Sin(a), T.RingLevel);
            }

            EndStrip(strip);
        }

        private void BeginStrip(int strip, float width, bool closed) => _strips[strip] = new VisorRoundEndStrip(_pointCount, 0, width, closed);

        private void EndStrip(int strip)
        {
            VisorRoundEndStrip begun = _strips[strip];
            _strips[strip] = new VisorRoundEndStrip(begun.First, _pointCount - begun.First, begun.Width, begun.Closed);
            _stripPresent[strip] = true;
        }

        // A ring's point at flat (x, y), bent onto the glass here.
        private void AddPoint(float x, float y, float level)
        {
            if (_pointCount < ReportPoints)
                SetPoint(_pointCount++, x, y, level);
        }

        // A point at flat (x, y) at index, bent onto the glass here.
        private void SetPoint(int index, float x, float y, float level) =>
            _points[index] = new VisorRoundEndPoint(x, VisorGlassBend.Y(x, y), level);

        // The bent row y's highest and lowest frame y from x0 to x1: both ends and every rim sample between.
        private static void Span(float x0, float x1, float y, ref float high, ref float low)
        {
            float a = VisorGlassBend.Y(x0, y), b = VisorGlassBend.Y(x1, y);
            high = Math.Min(high, Math.Min(a, b));
            low = Math.Max(low, Math.Max(a, b));
            for (int i = (int)Math.Floor(x0 / VisorGlassBend.Step - 0.5f) + 1; ; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (!(x < x1))
                    break;
                if (!(x > x0))
                    continue;
                float row = VisorGlassBend.Y(x, y);
                high = Math.Min(high, row);
                low = Math.Max(low, row);
            }
        }

        private static int WindowOf(int slot) => slot < Crew0 ? FixedWindow[slot] : slot < CellBase ? 2 : 3;

        private static int CrewRole(int slot) => Math.Min((slot - Crew0) % CrewSlots, 2);

        private static float BaseCap(int slot) =>
            slot < Crew0 ? FixedCaps[slot]
            : slot < CellBase ? CrewRole(slot) == 0 ? T.NameCap : CrewRole(slot) == 1 ? T.StatusCap : T.NotesCap
            : ((slot - CellBase) & 1) == 0 ? T.LabelCap : T.CellValueCap;

        private static float BaseSpacing(int slot) =>
            slot < Crew0 ? FixedGaps[slot]
            : slot < CellBase ? CrewRole(slot) == 0 ? T.Gap15 : CrewRole(slot) == 1 ? T.Gap3 : 0f
            : ((slot - CellBase) & 1) == 0 ? T.Gap5 : T.Gap2;

        private static float BaseLevel(int slot) =>
            slot < Crew0 ? FixedLevels[slot]
            : slot < CellBase ? CrewRole(slot) == 0 ? T.NameLevel : CrewRole(slot) == 1 ? T.AliveLevel : T.NotesLevel
            : ((slot - CellBase) & 1) == 0 ? T.LabelLevel : 1f;

        private static bool Keep(ref string field, string value)
        {
            value = value ?? string.Empty;
            if (string.Equals(field, value, StringComparison.Ordinal))
                return false;
            field = value;
            return true;
        }

        private static float Clamp01(float value) => !(value > 0f) ? 0f : value > 1f ? 1f : value;

        private static void Style(int slot, int window, float cap, float gap, float level)
        {
            FixedWindow[slot] = window;
            FixedCaps[slot] = cap;
            FixedGaps[slot] = gap;
            FixedLevels[slot] = level;
        }
    }
}
