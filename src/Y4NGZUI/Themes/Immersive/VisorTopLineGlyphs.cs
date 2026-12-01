namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Whether one face draws a character; the top line asks each face once a character (<see cref="VisorTopLineGlyphs"/>).</summary>
    internal interface IVisorGlyphFace
    {
        bool Draws(char character);
    }

    /// <summary>
    /// The face of one whole top-line text: the primary (vanilla's 3270) unless the text holds a character the primary
    /// refuses and the fallback (the frame font) draws, then the fallback for the whole text, so no text mixes two faces.
    /// Each character the chosen face does not draw becomes <see cref="Missing"/>, or a space when that face lacks it too,
    /// so no character draws as a box. A control character passes as it is. Engine-free; its owner asks it only when a
    /// text changes.
    /// </summary>
    internal static class VisorTopLineGlyphs
    {
        internal const char Missing = '?';

        /// <summary>
        /// True for the primary face. <paramref name="drawn"/> is <paramref name="text"/> itself when the chosen face
        /// draws every character, else a copy with each one it does not draw replaced. A null primary chooses the
        /// fallback; with neither face, the text passes as it is.
        /// </summary>
        internal static bool Choose(string text, IVisorGlyphFace primary, IVisorGlyphFace fallback, out string drawn)
        {
            drawn = text ?? string.Empty;
            bool usePrimary = primary != null && !NeedsFallback(drawn, primary, fallback);
            IVisorGlyphFace face = usePrimary ? primary : fallback;
            if (face == null)
                return usePrimary;

            char[] copy = null;
            char stand = '\0';
            for (int i = 0; i < drawn.Length; i++)
            {
                if (Draws(face, drawn[i]))
                    continue;
                if (copy == null)
                {
                    copy = drawn.ToCharArray();
                    stand = face.Draws(Missing) ? Missing : ' ';
                }

                copy[i] = stand;
            }

            if (copy != null)
                drawn = new string(copy);
            return usePrimary;
        }

        private static bool NeedsFallback(string text, IVisorGlyphFace primary, IVisorGlyphFace fallback)
        {
            if (fallback == null)
                return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!Draws(primary, c) && Draws(fallback, c))
                    return true;
            }

            return false;
        }

        private static bool Draws(IVisorGlyphFace face, char c) => c < ' ' || face.Draws(c);
    }
}
