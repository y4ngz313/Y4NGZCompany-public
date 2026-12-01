namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's desk-sale receipt: places, sizes, levels and times, frame px at 2560 x 1440 (origin top left, y down),
    /// taken from the approved picture's generator (<c>r_mock.py</c> <c>a_receipt</c>, lines 267-292). The generator draws in
    /// design px: a frame x is (design x - 100.1) / 0.9220, a frame y (design y - 12.5) / 0.9846, so a distance down is
    /// design / 0.9846 and one across design / 0.9220. A cap height is its design cap / 0.9846 (the generator's frame font is
    /// cap / 0.9846 over the font's cap ratio, as the contract card's caps are), a letter gap its design gap / 0.9220, a
    /// stroke width its design width / sqrt(0.9220 * 0.9846). A text is heavy where the generator's weight is 0.2 or more,
    /// as the chat's names are. Every place here is flat: the receipt is laid out level and each row is bent onto the glass
    /// with <c>VisorGlassBend</c>. Constants only.
    /// </summary>
    internal static class VisorDeskReceiptTable
    {
        private const float DesignOriginX = 100.1f, DesignScaleX = 0.922f;
        private const float DesignOriginY = 12.5f, DesignScaleY = 0.9846f;

        // ---------------------------------------------------------------------------------------------------- column

        /// <summary>The column's left edge (every left text starts here) and right edge (every right text ends here): design x 1640 and 2100.</summary>
        internal const float Left = (1640f - DesignOriginX) / DesignScaleX, Right = (2100f - DesignOriginX) / DesignScaleX;

        /// <summary>
        /// The right edge of a credited row's "×N": 92 design px left of the column's right edge. On a row that earns no
        /// credits the "×N" ends <see cref="TextGap"/> before NOT CREDITED instead, which is wider than the value column.
        /// </summary>
        internal const float CountRight = Right - 92f / DesignScaleX;

        /// <summary>
        /// The generator's gap between two texts on one line, 14 design px: the least room between a row's name and its
        /// "×N" (a name that would come nearer is cut), and between an uncredited row's "×N" and NOT CREDITED.
        /// </summary>
        internal const float TextGap = 14f / DesignScaleX;

        // ---------------------------------------------------------------------------------------------------- rows

        /// <summary>The heading's baseline: PAYCHECK at the left, the number of objects sold at the right (design y 300).</summary>
        internal const float HeadingY = (300f - DesignOriginY) / DesignScaleY;

        /// <summary>The rule under the heading, this far under its baseline (18 design px).</summary>
        internal const float UpperRuleBelow = 18f / DesignScaleY;

        /// <summary>The first item row's baseline under the heading's (54 design px), and the pitch of the rows after it (32).</summary>
        internal const float FirstRowBelow = 54f / DesignScaleY, RowPitch = 32f / DesignScaleY;

        /// <summary>The item rows drawn; a receipt of more lines shows these and one <c>+N MORE</c> line a pitch under the last.</summary>
        internal const int Rows = 8;

        /// <summary>The rule under the last line, this far under its baseline (20 design px).</summary>
        internal const float LowerRuleBelow = 20f / DesignScaleY;

        /// <summary>TOTAL's baseline and the credits' baseline under the lower rule (44 and 46 design px).</summary>
        internal const float TotalBelow = 44f / DesignScaleY, TotalValueBelow = 46f / DesignScaleY;

        // ---------------------------------------------------------------------------------------------------- texts

        /// <summary>PAYCHECK and TOTAL: cap 12.5 design, letter gap 5, level 0.6.</summary>
        internal const float LabelCap = 12.5f / DesignScaleY, LabelSpacing = 5f / DesignScaleX, LabelLevel = 0.6f;

        /// <summary>The number of objects sold and the <c>+N MORE</c> line: the label's cap and level, letter gap 3.</summary>
        internal const float NoteSpacing = 3f / DesignScaleX;

        /// <summary>An item's name: cap 13.5 design, letter gap 1, level 0.9.</summary>
        internal const float NameCap = 13.5f / DesignScaleY, NameSpacing = 1f / DesignScaleX, NameLevel = 0.9f;

        /// <summary>An item's "×N": cap 12.5 design, no gap, level 0.6.</summary>
        internal const float CountCap = 12.5f / DesignScaleY, CountLevel = 0.6f;

        /// <summary>An item's value: cap 16 design, no gap, level 1, heavy (weight 0.25).</summary>
        internal const float ValueCap = 16f / DesignScaleY, ValueLevel = 1f;

        /// <summary>
        /// A line that earns no credits: its name and "×N" at this level, and NOT CREDITED in its value column in the
        /// note's style (the label's cap, letter gap 3, right-aligned) at this level too.
        /// </summary>
        internal const float UncreditedLevel = 0.45f;

        internal const bool ValueHeavy = true;

        /// <summary>The credits paid: cap 25 design, letter gap 2, level 1 (weight 0.15, light).</summary>
        internal const float TotalCap = 25f / DesignScaleY, TotalSpacing = 2f / DesignScaleX, TotalLevel = 1f;

        // ---------------------------------------------------------------------------------------------------- rules

        /// <summary>Both rules: 1.6 design px wide (1.6 / sqrt(0.9220 * 0.9846)) at level 0.5, from the left edge to the right.</summary>
        internal const float RuleWidth = 1.679f, RuleLevel = 0.5f;

        // ---------------------------------------------------------------------------------------------------- life and light

        /// <summary>The receipt fades in over this on its Show cue (the warning line's fade in); its fade out is the receipt's hide lead.</summary>
        internal const float FadeInSeconds = 0.15f;

        /// <summary>The light covers the receipt's box grown by this on every side: the strokes' and labels' halo, as the contract card's cover.</summary>
        internal const float CoverMargin = 14.5f;
    }
}
