namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The places, sizes, levels and timing of the frame contract card, frame px at 2560 x 1440 (origin top left, y down), seconds
    /// since the Intro cue: the checklist on a spine (candidate L's card Q3). The line is the shipped mesh's, moved by
    /// <see cref="VisorFrameLayout.TopLineShift"/> as the card draws it. Every text hangs from the line: its baseline at x is the
    /// line's y at x plus its <c>*Below</c>. Measured from the approved picture's own generator (<c>c6c_draw.py</c>,
    /// <c>card_q3</c>). Constants only.
    /// </summary>
    internal static class VisorContractCardTable
    {
        // ---------------------------------------------------------------------------------------------------- line

        /// <summary>
        /// The line is straight from its left end to its right end; the start tick sits at the left end, the end tick at the right.
        /// Each end is contract.fbx's y moved by <see cref="VisorFrameLayout.TopLineShift"/>.
        /// </summary>
        internal const float LineLeftX = 2073.644f, LineRightX = 2594.252f;
        internal const float LineLeftY = 114.767f + VisorFrameLayout.TopLineShift, LineRightY = 53.829f + VisorFrameLayout.TopLineShift;

        internal const float LineLevel = 0.72f;

        // ---------------------------------------------------------------------------------------------------- spine

        /// <summary>
        /// The spine: the start tick carried down, upright at <see cref="SpineX"/> from <see cref="SpineTop"/> under the line, at
        /// <see cref="SpineWidth"/> and <see cref="SpineLevel"/>. It breaks <see cref="SpineGap"/> above and below each box and ends
        /// <see cref="SpineGap"/> above the last box or branch shown.
        /// </summary>
        internal const float SpineX = LineLeftX + 0.6f, SpineTop = 9f, SpineWidth = 3.675f, SpineLevel = 0.72f, SpineGap = 2f;

        /// <summary>
        /// A fault or belt line's branch: from the spine at <see cref="BranchRise"/> of the line's cap above its baseline (at
        /// <see cref="LineLeftX"/>), <see cref="BranchReach"/> right along the line's slope, at <see cref="BranchWidth"/> and
        /// <see cref="BranchLevel"/>.
        /// </summary>
        internal const float BranchRise = 0.38f, BranchReach = 6.4f, BranchWidth = 2.94f, BranchLevel = 0.5f;

        // ---------------------------------------------------------------------------------------------------- texts

        /// <summary>The title and every line's text start this far right of the line's left end.</summary>
        internal const float Indent = 16f;

        internal const float TextLeft = LineLeftX + Indent;

        /// <summary>The title's left x, its baseline below the line, cap height, extra advance after each letter and level.</summary>
        internal const float TitleLeft = TextLeft, TitleBelow = 31.485f, TitleCap = 18.282f, TitleSpacing = 2.711f, TitleLevel = 0.96f;

        /// <summary>The timer's right edge x, its baseline below the line, cap height and level (no extra advance).</summary>
        internal const float TimerRight = LineRightX, TimerBelow = 38.594f, TimerCap = 27.422f, TimerLevel = 1f;

        /// <summary>
        /// The objective rows: at most <see cref="MaxRows"/> (Contracted stages the Blackout pair, or the selected row, under an
        /// advancing row), the first baseline <see cref="RowFirstBelow"/> under the line, then one <see cref="RowPitch"/> apart, at
        /// <see cref="RowCap"/>; each row's box is <see cref="BoxSide"/> square.
        /// </summary>
        internal const float RowFirstBelow = 59f, RowPitch = 21f, RowCap = 14.8f, BoxSide = 11.84f;

        internal const int MaxRows = 3;

        /// <summary>
        /// The most lines the card shows under its title: rows, the side row, the fault line and the belt line together. Four
        /// stay inside the cover box's bottom (<see cref="CoverBottom"/>), which the player menu's width rule reads.
        /// </summary>
        internal const int MaxLines = 4;

        /// <summary>The side objective's row, after the objective rows: its cap and box side, and the pitch to the line after it.</summary>
        internal const float SideCap = 13.616f, SideBox = 10.89f, SidePitch = 19.95f;

        /// <summary>
        /// The fault and belt lines, after the side row, each on a branch: their cap, level and pitch. A card with no title has no
        /// objective rows, and its first line has its baseline <see cref="UntitledBelow"/> under the line.
        /// </summary>
        internal const float PlainCap = 13.711f, PlainLevel = 0.64f, PlainStep = 20.32f, UntitledBelow = 58.907f;

        // ---------------------------------------------------------------------------------------------------- row looks

        /// <summary>The row the step is on: its open box's level and its text's.</summary>
        internal const float CurrentBoxLevel = 1f, CurrentTextLevel = 0.92f;

        /// <summary>A later open row, and an open side row.</summary>
        internal const float UpcomingBoxLevel = 0.55f, UpcomingTextLevel = 0.64f;

        /// <summary>A done row: the filled box.</summary>
        internal const float DoneBoxLevel = 0.8f, DoneTextLevel = 0.45f;

        /// <summary>A failed row: the box with its X in the warning ink (the part's own colour), the text in the warning ink.</summary>
        internal const float FailedBoxLevel = 1f, FailedTextLevel = 0.95f;

        // ---------------------------------------------------------------------------------------------------- carets

        /// <summary>The title caret: its left edge <see cref="TitleCaretGap"/> past the printed title, bottom-left on the title's baseline.</summary>
        internal const float TitleCaretGap = 5.423f, TitleCaretLevel = 1f;

        /// <summary>The line caret (every line's while it prints): its left edge <see cref="LineCaretGap"/> past the printed text.</summary>
        internal const float LineCaretGap = 4.338f, LineCaretLevel = 0.9f;

        // ---------------------------------------------------------------------------------------------------- timeline

        /// <summary>The line grows over 0 to this; the end tick shows from it.</summary>
        internal const float LineSeconds = 0.45f;

        /// <summary>The title prints from <see cref="TitleStart"/> over <see cref="TitleSeconds"/>; its caret shows until <see cref="TitleCaretEnd"/>.</summary>
        internal const float TitleStart = 0.05f, TitleSeconds = 0.5f, TitleCaretEnd = 0.6f;

        /// <summary>The timer shows from this.</summary>
        internal const float TimerStart = 0.9f;

        /// <summary>The rows, the side row, the fault line and the belt line print from <see cref="LinesStart"/> over <see cref="LinesSeconds"/> on one character budget.</summary>
        internal const float LinesStart = 1.05f, LinesSeconds = 0.6f;

        /// <summary>The line caret goes and the card is settled; nothing changes after.</summary>
        internal const float PrintEnd = 1.7f;

        // ---------------------------------------------------------------------------------------------------- cover

        /// <summary>
        /// The box the light covers, without the top line's glow, its y measured on contract.fbx and moved by
        /// <see cref="VisorFrameLayout.TopLineShift"/>. Left: a row's box, <see cref="BoxSide"/> / 2 left of the spine, with the
        /// parts' 12 px halo (2056.3). Top and right: the line's mesh bound with its halo (y 39.3, x 2606.3), which carries the
        /// ticks and the timer. Bottom: the lowest a fourth line sits is one <see cref="RowPitch"/> under three rows; its baseline at
        /// the text's left x is y 234.89 on contract.fbx, plus its descenders (about 4.1) and the text's 14.5 px halo: 253.5,
        /// rounded up to 254.
        /// </summary>
        internal const float CoverLeft = SpineX - BoxSide / 2f - 12f, CoverTop = 39.3f + VisorFrameLayout.TopLineShift, CoverRight = 2606.3f,
            CoverBottom = 254f + VisorFrameLayout.TopLineShift;
    }
}
