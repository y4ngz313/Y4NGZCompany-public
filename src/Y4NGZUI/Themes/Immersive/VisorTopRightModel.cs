namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The width <paramref name="text"/> draws at, frame px, in <paramref name="style"/>'s cap and spacing.</summary>
    internal delegate float VisorTextWidth(string text, in VisorText style);

    /// <summary>
    /// How the frame's text lines are cut to a width, engine-free: <see cref="Cut"/> ends a text that does not fit with an
    /// ellipsis, the cut the frame chat and the control tips share. Texts are measured through the caller's <see cref="VisorTextWidth"/>.
    /// </summary>
    internal static class VisorTopRightModel
    {
        /// <summary>
        /// <paramref name="text"/> when it fits <paramref name="width"/>; else its longest start that fits with
        /// <paramref name="ellipsis"/> after it.
        /// </summary>
        internal static string Cut(string text, float width, in VisorText style, VisorTextWidth measure, string ellipsis)
        {
            if (string.IsNullOrEmpty(text) || measure(text, style) <= width)
                return text ?? string.Empty;

            int low = 0; // the longest start known to fit
            int high = text.Length - 1; // the longest start that may
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (measure(text.Substring(0, mid).TrimEnd() + ellipsis, style) <= width)
                    low = mid;
                else
                    high = mid - 1;
            }

            return text.Substring(0, low).TrimEnd() + ellipsis;
        }
    }
}
