namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The places, sizes, levels and timing of the frame round-end page, frame px at 2560 x 1440 (origin top left, y down),
    /// seconds since a section arrived. Measured from the approved picture's own generator (r_mock.a_report, design px) by
    /// one rule: frame x = (design x - 100.1) / 0.9220 and frame y = (design y - 12.5) / 0.9846; a vertical distance and a
    /// cap height divide by 0.9846, a horizontal distance and a letter gap by 0.9220, a stroke's width by
    /// sqrt(0.9220 x 0.9846) = 0.95278. Every y here is a flat row; the page bends each row onto the glass
    /// (<see cref="VisorGlassBend"/>). Constants, and one entry per crew layout tier (<see cref="CrewTiers"/>).
    /// </summary>
    internal static class VisorRoundEndTable
    {
        // ---------------------------------------------------------------------------------------------------- columns

        /// <summary>The page's left and right edges (design 780 and 1780): every rule spans them; centred on x 1280.</summary>
        internal const float Left = 737.419f, Right = 1822.017f;

        /// <summary>The crew name column and the failed outcome's text (design 810), the status column (1110), the notes column (1260).</summary>
        internal const float NameX = 769.957f, StatusX = 1095.336f, NotesX = 1258.026f;

        /// <summary>The centre of a row's mark, the ring or the triangle (design 789).</summary>
        internal const float MarkX = 747.180f;

        /// <summary>The cells row's four columns (design 780, 1010, 1330 and 1560).</summary>
        internal const float CellX0 = 737.419f, CellX1 = 986.876f, CellX2 = 1333.948f, CellX3 = 1583.406f;

        /// <summary>No cell's ink comes within this of the frame's centre column, and a cell ends this short of the next column.</summary>
        internal const float CentreGap = 28f;

        /// <summary>A one-column crew name ends this short of the status column (design 12).</summary>
        internal const float ColumnGap = 13.015f;

        /// <summary>The left crew column's texts and the first and third cells end this short of the next column (design 20).</summary>
        internal const float ColumnEndGap = 21.692f;

        // ---------------------------------------------------------------------------------------------------- rows

        /// <summary>The head labels' baseline (design 300).</summary>
        internal const float HeadY = 291.997f;

        /// <summary>The outcome line's baseline (design 324).</summary>
        internal const float OutcomeY = 316.372f;

        /// <summary>The collected row's baseline (design 362) and the grade letter's (design 382).</summary>
        internal const float CollectedY = 354.966f, GradeY = 375.279f;

        /// <summary>The rule under the head (design 404).</summary>
        internal const float HeadRuleY = 397.623f;

        /// <summary>The column heads' baseline (design 440) and the first crew row's (design 482).</summary>
        internal const float ColumnsY = 434.186f, CrewY = 476.843f;

        /// <summary>One crew row's baseline to the next one's in the open step (design 38).</summary>
        internal const float CrewPitch = 38.594f;

        /// <summary>A stacked note line under the one above it in the open step.</summary>
        internal const float NoteStep = 18.3f;

        /// <summary>
        /// The crew block's fit ladder: the page lays the crew out with the first step whose foot (<see cref="FootLimit"/>)
        /// holds, the last showing as many rows as fit. Open: one column as the picture, pitch 38.6, notes cap 13.5 stacked
        /// beside the name at 18.3. Tight: one column, pitch 27.4, notes cap 12.5 stacked at 17.2. Two columns: the left
        /// column the first half rounded up, the right from design x 1290, a row's notes stacked under its name at 17.2, a
        /// row pair as tall as its taller row. Two columns, joined: whole notes on one line under the name. Cut: no note
        /// lines, "+N" after the status word, and a "+N MORE" line.
        /// </summary>
        internal static readonly VisorRoundEndCrewStep[] CrewLadder =
        {
            new VisorRoundEndCrewStep(CrewPitch, NoteStep, 1, StatusX - Left, NotesCap, VisorRoundEndNotes.Beside),
            new VisorRoundEndCrewStep(27.422f, 17.2f, 1, StatusX - Left, LabelCap, VisorRoundEndNotes.Beside),
            new VisorRoundEndCrewStep(27.422f, 17.2f, 2, TwoStatusOffset, LabelCap, VisorRoundEndNotes.Under),
            new VisorRoundEndCrewStep(27.422f, 17.2f, 2, TwoStatusOffset, LabelCap, VisorRoundEndNotes.Joined),
            new VisorRoundEndCrewStep(27.422f, 17.2f, 2, TwoStatusOffset, LabelCap, VisorRoundEndNotes.Count),
        };

        /// <summary>
        /// Two columns: a name takes at most 14 letters' room (design 199.8), the status word sits 14 after it (design 30 +
        /// 199.8 + 14 from the column's left), the left column's texts end at design x 1270, and the cut step's "+N" sits
        /// 10 after the status word.
        /// </summary>
        internal const float NameColumn = 216.703f, TwoStatusOffset = 264.425f, LeftColumnEnd = 1268.872f, PlusGap = 10.846f;

        /// <summary>The page's foot is the lowest text's baseline traced along the bend plus this, the text's dark edge.</summary>
        internal const float FootEdge = 2.2f;

        /// <summary>The right crew column's left edge in the two-column steps (design 1290).</summary>
        internal const float RightColumnX = 1290.564f;

        /// <summary>The crew rows the page takes at most (MoreCompany's lobby bound).</summary>
        internal const int RowBound = 50;

        /// <summary>Note lines a crew row draws at most; past them the last reads "+N".</summary>
        internal const int RowNoteSlots = 6;

        /// <summary>The rule under the last crew row's baseline (design 26), and under the fines row's.</summary>
        internal const float RowRuleBelow = 26.407f;

        /// <summary>A row's baseline under the rule above it: the fines row's (design 44).</summary>
        internal const float RowBelowRule = 44.688f;

        /// <summary>The cells rows: the label's baseline, the value's and the closing rule under the rule above (design 30, 58, 76).</summary>
        internal const float CellLabelBelow = 30.469f, CellValueBelow = 58.907f, CellRuleBelow = 77.189f;

        /// <summary>One cells row to the next, four cells a row (design 58).</summary>
        internal const float CellRowPitch = 58.907f;

        /// <summary>The fines amounts' baseline under the fines row's (design 2).</summary>
        internal const float AmountBelow = 2.031f;

        /// <summary>The page's flat foot (the lowest ink of its lowest block, every block's place kept) stays at or above this.</summary>
        internal const float FootLimit = 960f;

        /// <summary>Cells a cells row holds: one per column.</summary>
        internal const int CellsPerRow = 4;

        // ---------------------------------------------------------------------------------------------------- texts

        /// <summary>The head labels, the column heads, the cells' labels and FINES (design cap 12.5).</summary>
        internal const float LabelCap = 12.696f, LabelLevel = 0.6f;

        /// <summary>Letter gaps (design 5, 4, 3, 2, 1.5, 1).</summary>
        internal const float Gap5 = 5.423f, Gap4 = 4.338f, Gap3 = 3.254f, Gap2 = 2.169f, Gap15 = 1.627f, Gap1 = 1.085f;

        /// <summary>The collected figures (design cap 25): got at 1.0, "/ of" at 0.6.</summary>
        internal const float CollectedCap = 25.391f, CollectedOfLevel = 0.6f;

        /// <summary>The space between the collected row's pieces (design 14) and before the ticks (design 22).</summary>
        internal const float CollectedGap = 15.184f, TicksGap = 23.861f;

        /// <summary>The grade letter (design cap 62), right-aligned to <see cref="Right"/>.</summary>
        internal const float GradeCap = 62.970f;

        /// <summary>Crew names (design cap 16 at 0.95, gap 1.5), status words (cap 12.5, gap 3; ALIVE at 0.6), notes (cap 13.5 at 0.8).</summary>
        internal const float NameCap = 16.250f, NameLevel = 0.95f, StatusCap = LabelCap, AliveLevel = 0.6f, NotesCap = 13.711f, NotesLevel = 0.8f;

        /// <summary>The fines text (design cap 13.5 at 0.95, gap 1) and the amounts (cap 21, gap 2, 18 apart).</summary>
        internal const float FinesTextLevel = 0.95f, AmountCap = 21.328f, AmountGap = 19.523f;

        /// <summary>The cells' values (design cap 21, gap 2).</summary>
        internal const float CellValueCap = AmountCap;

        // ---------------------------------------------------------------------------------------------------- strokes

        /// <summary>The rules (design width 1.6 at 0.5).</summary>
        internal const float RuleWidth = 1.679f, RuleLevel = 0.5f;

        /// <summary>A living player's ring: 16 points, centre above the baseline (design 5.5), radius 5.5, width 1.6, at 0.8.</summary>
        internal const int RingPoints = 16;

        internal const float RingAbove = 5.586f, RingRadius = 5.773f, RingWidth = RuleWidth, RingLevel = 0.8f;

        /// <summary>The triangles' ink heights (design 17 for a crew row, 15 for the outcome, 21 for fines), their feet under the baseline (design 1, 1, 2.5).</summary>
        internal const float CrewMarkHeight = 17.266f, OutcomeMarkHeight = 15.235f, FinesMarkHeight = 21.328f, MarkBelow = 1.016f,
            FinesMarkBelow = 2.539f;

        /// <summary>The collected ticks: lit at 1.0, unlit at 0.28 (the authored charge ticks, at their own pitch 8 and height 10).</summary>
        internal const int Ticks = 10;

        internal const float TickLit = 1f, TickUnlit = 0.28f;

        // ---------------------------------------------------------------------------------------------------- XP block

        // The XP block's fixed places, outside the report's flow: x_mock.py x1_end and seg_bar (X1-roundend.png), frame px.

        /// <summary>RANK: cap 28, letter gap 4, at 0.75, its baseline at (<see cref="Left"/>, 640).</summary>
        internal const float XpLabelY = 640f, XpLabelCap = 28f, XpLabelGap = 4f, XpLabelLevel = 0.75f;

        /// <summary>The level number, two digits: cap 104, its baseline at (<see cref="Left"/> - 4, 764).</summary>
        internal const float XpLevelLead = -4f, XpLevelY = 764f, XpLevelCap = 104f;

        /// <summary>The rank name: cap 34, letter gap 2, its baseline at (<see cref="BarLeft"/>, 652), cut to the bar's width.</summary>
        internal const float XpRankY = 652f, XpRankCap = 34f, XpRankGap = 2f;

        /// <summary>The counter (cap 30, gap 1, at 0.75) from <see cref="BarLeft"/> and the gain (cap 30) right-aligned to <see cref="Right"/>, both on baseline 735.</summary>
        internal const float XpCounterY = 735f, XpCounterCap = 30f, XpCounterGap = 1f, XpCounterLevel = 0.75f, XpGainCap = 30f;

        /// <summary>The token line on baseline 800: TOKENS GRANTED (cap 28, gap 3, at 0.75) right-aligned to <see cref="Right"/>, its count (cap 52) 18 before it.</summary>
        internal const float TokenY = 800f, TokenLabelCap = 28f, TokenLabelGap = 3f, TokenLabelLevel = 0.75f, TokenCountCap = 52f,
            TokenCountGap = 18f;

        /// <summary>The bar: <see cref="BarSegments"/> segments from <see cref="BarLeft"/> (200 right of <see cref="Left"/>) to <see cref="Right"/>, 6 apart, top 672, 20 tall.</summary>
        internal const int BarSegments = 15;

        internal const float BarLeft = Left + 200f, BarTop = 672f, BarHeight = 20f, BarGap = 6f,
            BarSegmentWidth = (Right - BarLeft - BarGap * (BarSegments - 1)) / BarSegments;

        /// <summary>A lit segment fills to its share at 1.0; an unlit or part-lit one keeps its outline, width 1.7 at 0.45, inset by half its width.</summary>
        internal const float BarOutlineWidth = 1.7f, BarRestLevel = 0.45f;

        /// <summary>The XP block's ink box for the light: from RANK's cap top to the token line's baseline.</summary>
        internal const float XpBoxTop = XpLabelY - XpLabelCap, XpBoxBottom = TokenY;

        // ---------------------------------------------------------------------------------------------------- timeline

        /// <summary>The report's head labels and the outcome print over 0 to <see cref="HeadEnd"/> after the report arrives.</summary>
        internal const float HeadEnd = 0.2f;

        /// <summary>The collected row, its ticks and the grade print over <see cref="CollectedStart"/> to <see cref="CollectedEnd"/>; the head rule shows at its end.</summary>
        internal const float CollectedStart = 0.1f, CollectedEnd = 0.4f;

        /// <summary>The column heads and the crew rows print over <see cref="CollectedEnd"/> to <see cref="CrewEnd"/>; the crew rule shows at its end.</summary>
        internal const float CrewEnd = 1f;

        /// <summary>The cells row prints over <see cref="CrewEnd"/> to <see cref="ReportEnd"/>, the report's whole block; its rule shows at its end.</summary>
        internal const float ReportEnd = 1.3f;

        /// <summary>The fines row prints over this after the fines arrive; its rule shows at its end.</summary>
        internal const float FinesSeconds = 0.3f;

        /// <summary>
        /// The XP block's texts print over this after it appears; its token line over <see cref="TokenSeconds"/> from its
        /// own start, and a level-up re-types its number and rank over <see cref="AccentSeconds"/>.
        /// </summary>
        internal const float XpSeconds = 0.4f, TokenSeconds = 0.3f, AccentSeconds = 0.25f;

        /// <summary>A block's fade once its stock page goes.</summary>
        internal const float LeaveSeconds = 0.4f;

        /// <summary>A stock page shows while its alpha is above this.</summary>
        internal const float VisibleAlpha = 0.02f;

        // ---------------------------------------------------------------------------------------------------- cover

        /// <summary>The light's cover reaches this far past the page's ink box: the glow's reach (3 sigma) and the edge.</summary>
        internal const float CoverMargin = 14f;
    }

    /// <summary>How a crew step draws a row's notes: beside the name in the notes column, under the name, joined on one line under it, or as a count after the status word.</summary>
    internal enum VisorRoundEndNotes
    {
        Beside,
        Under,
        Joined,
        Count,
    }

    /// <summary>
    /// One crew fit-ladder step (<see cref="VisorRoundEndTable.CrewLadder"/>): row <see cref="Pitch"/>, a note line's
    /// <see cref="NoteStep"/> and <see cref="NoteCap"/>, one or two <see cref="Columns"/>, the status word's offset from
    /// the column's left and the notes' form.
    /// </summary>
    internal readonly struct VisorRoundEndCrewStep
    {
        internal readonly float Pitch, NoteStep, StatusOffset, NoteCap;
        internal readonly int Columns;
        internal readonly VisorRoundEndNotes Notes;

        internal VisorRoundEndCrewStep(float pitch, float noteStep, int columns, float statusOffset, float noteCap, VisorRoundEndNotes notes)
        {
            Pitch = pitch;
            NoteStep = noteStep;
            Columns = columns;
            StatusOffset = statusOffset;
            NoteCap = noteCap;
            Notes = notes;
        }
    }
}
