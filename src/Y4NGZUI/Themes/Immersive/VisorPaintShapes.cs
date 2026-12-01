using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Where a text's string comes from: the table.</summary>
    internal enum VisorTextKind
    {
        Fixed, // <see cref="VisorText.Text"/>
    }

    /// <summary>Which end of a text sits at its anchor x.</summary>
    internal enum VisorAlign
    {
        Left,
        Centre,
        Right,
    }

    /// <summary>One text's style, frame px: the cap height, the extra advance per glyph, the end at its anchor, level and colour.</summary>
    internal struct VisorText
    {
        internal VisorTextKind Kind;
        internal string Text;
        internal float Cap, Spacing; // cap height; extra advance per glyph
        internal VisorAlign Align;
        internal float Level;
        internal Color32 Colour;
    }
}
