namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The control tips column's numbers, frame px at 2560 x 1440 (x right, y down), measured from the approved picture's
    /// dark panels and the scripts that drew it. Row <c>k</c> counts from the bottom (0 is the bottom row): the bottom row
    /// is the LAST line, so a line appended to a set moves every earlier row up one (a four-row set's bottom row is k = 0
    /// and, with one more line after it, k = 1). The picture wins where it and the script differ: its sprites stand 1 px
    /// higher and its caps are measured at 37.8 tall.
    /// </summary>
    internal static class VisorTipsTable
    {
        /// <summary>The rows the column holds; a longer set keeps its first lines.</summary>
        internal const int MaxRows = 12;

        // The row lines are straight: row k's baseline at x is
        // BottomBaseline - RowPitch * k + (BottomSlope - SlopeStep * k) * (x - LineAnchorX).
        internal const float LineAnchorX = 2592f;
        internal const float BottomBaseline = 1329.271f;
        internal const float RowPitch = 49.438f; // between two rows at LineAnchorX

        internal const float BottomSlope = 0.142695f;

        /// <summary>A row's slope falls by this for each row up; the pitch grows by it for each px right.</summary>
        internal const float SlopeStep = 0.0115515f;

        /// <summary>The pictures' right edge, and the label's when a row has no picture.</summary>
        internal const float RightEdge = 2592.1f;

        /// <summary>The distance between two rows' lines at <see cref="RightEdge"/>.</summary>
        internal const float RowPitchAtEdge = RowPitch + SlopeStep * (RightEdge - LineAnchorX);

        /// <summary>
        /// The picture height, frame px at <see cref="RightEdge"/>: a key cap's ink box, and with it the drawn height of every
        /// cell (the ring, d-pad, stick, mouse and trigger as tall, the bumper 18 / 26 of it, each cell's margin 8 design px
        /// either side). Down the row line a picture's height follows the row pitch. 37.8 stretches the sheet's 27 px with the
        /// pitch, as the approved picture does; 27 draws them unstretched.
        /// </summary>
        internal const float CapHeight = 37.8f;

        internal const float SpriteLift = 1f; // every sprite stands this far above the formula in the picture

        // The ink box's design px above and below the baseline; a cell reaches MarginDesign beyond it on every side.
        // CapHeight is CapDesign of them.
        internal const float CapAbove = 19f, CapBelow = 7f, PillAbove = 15f, PillBelow = 3f;
        internal const float CapDesign = CapAbove + CapBelow;
        internal const float MarginDesign = 8f;

        /// <summary>
        /// The widest text a key cap, trigger or bumper shows, at its style's measure: thirteen letters of the Key style
        /// (13 x 10.918 advance plus 12 x 0.542 spacing), the width of RIGHT CONTROL, the longest name a keyboard key shows.
        /// A longer text is cut with the ellipsis and its cap takes this width plus its padding.
        /// </summary>
        internal const float KeyTextMaxWidth = 148.44f;

        /// <summary>A sheet texel across, frame px; every cell has <see cref="MarginTexels"/> round its ink for the baked dark edge.</summary>
        internal const float TexelPx = 0.5423f;
        internal const int MarginTexels = 16;

        // Ink box widths: a key cap grows round its text from CapWidth, a trigger and a bumper round theirs.
        internal const float CapWidth = 28.20f; // key cap minimum, ring, d-pad, stick
        internal const float MouseWidth = 20.61f;
        internal const float KeyPadding = 15.18f; // text width to key cap width
        internal const float TriggerPadding = 19.52f; // text width to trigger and bumper width
        internal const float LabelGap = 15.18f; // the leftmost picture's ink box to the label's right end

        /// <summary>The label's longest width; a longer one is cut with an ellipsis.</summary>
        internal const float LabelMaxWidth = 314f;

        /// <summary>
        /// What a hold row's text ends in, after a space: with the sheet its label's, before the picture, the whole within
        /// <see cref="LabelMaxWidth"/> (the suffix alone for a row with no label); without it its plain line's.
        /// </summary>
        internal const string HoldSuffix = "(HOLD)";

        /// <summary>A picture's text baseline stands this far above the row line, design px: the bumper's letters and the stick's letter.</summary>
        internal const float BumperTextLift = 0.5f, StickTextLift = 2.2f;

        /// <summary>What the light's cover grows the column's ink by on each side, for the change pulse.</summary>
        internal const float CoverMargin = 3f;

        // Ink. The sheet holds its pictures premultiplied at SheetInkAlpha, so a picture's tint is the frame's ink at the one
        // alpha PictureLevel, not through the ink's own maximum (which would count SheetInkAlpha twice). Texts are written at
        // their level through the ink's maximum.

        /// <summary>The ink alpha baked into the sheet's pixels.</summary>
        internal const float SheetInkAlpha = ImmersiveStyle.InkAlphaMax;

        /// <summary>The picture tint's alpha, the frame's ink colour at this alpha over the sheet.</summary>
        internal const float PictureLevel = 1f;

        /// <summary>What a text at <paramref name="level"/> draws at.</summary>
        internal static float TextFinalAlpha(float level) => level * ImmersiveStyle.InkAlphaMax;

        // The column's group alpha is the product of the overlay's fades switched on here (VisorTipColumn.Alpha).
        internal static readonly bool FollowsEntranceFade = true;
        internal static readonly bool FollowsIdleFade = true;

        internal static readonly VisorText Label = new VisorText { Cap = 12.70f, Spacing = 1.627f, Level = 0.74f, Align = VisorAlign.Right };
        internal static readonly VisorText Key = new VisorText { Cap = 12.70f, Spacing = 0.542f, Level = 1f, Align = VisorAlign.Centre };
        internal static readonly VisorText Ring = new VisorText { Cap = 12.70f, Spacing = 0f, Level = 1f, Align = VisorAlign.Centre };
        internal static readonly VisorText Trigger = new VisorText { Cap = 11.68f, Spacing = 0.542f, Level = 1f, Align = VisorAlign.Centre };
        internal static readonly VisorText Stick = new VisorText { Cap = 7.62f, Spacing = 0f, Level = 1f, Align = VisorAlign.Centre };
    }
}
