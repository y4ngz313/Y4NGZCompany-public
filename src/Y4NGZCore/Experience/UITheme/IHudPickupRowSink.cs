namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The three text lines of a pick-up row.</summary>
    internal enum HudPickupRowLine
    {
        Head = 0,
        Name = 1,
        Number = 2
    }

    /// <summary>
    /// What a <see cref="HudPickupRowStack"/> writes to: one pooled row object per index. Every call is made only when
    /// its value changed (all of a row's values on the frame it is shown), so a row at rest makes none. Engine-free.
    /// </summary>
    internal interface IHudPickupRowSink
    {
        void SetRowShown(int row, bool shown);

        /// <summary>The row's offset above the stack's anchor, in px (y up).</summary>
        void SetRowOffset(int row, float up);

        /// <summary>The reveal stage: 0 to 2 (16, 8, 4 px cells), -1 settled.</summary>
        void SetRowStage(int row, int stage);

        /// <summary>True when the name is drawn at the small size.</summary>
        void SetRowName(int row, bool small);

        /// <summary>The line's text changed; <paramref name="text"/>'s buffer is valid until the next call into the stack.</summary>
        void WriteRowText(int row, HudPickupRowLine line, HudDecodeLine text);

        /// <summary>The barcode pattern (-1 hidden) and its alpha factor.</summary>
        void SetRowBarcode(int row, int pattern, float alpha);
    }
}
