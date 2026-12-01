namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Text without TextMeshPro rich-text tags, for the frame's text surfaces that draw their own ink. Engine-free and
    /// BCL-only; it allocates only when a tag is dropped.
    /// </summary>
    internal static class VisorContractText
    {
        // TextMeshPro's rich-text tag names (any case), each opening or closing a tag.
        private static readonly string[] RichTextTags =
        {
            "align", "allcaps", "alpha", "b", "br", "color", "cspace", "font", "font-weight", "gradient", "i", "indent",
            "line-height", "line-indent", "link", "lowercase", "margin", "margin-left", "margin-right", "mark", "material",
            "mspace", "nobr", "noparse", "page", "pos", "rotate", "s", "size", "smallcaps", "space", "sprite", "style", "sub",
            "sup", "u", "uppercase", "voffset", "width",
        };

        /// <summary>
        /// <paramref name="text"/> without its TextMeshPro rich-text tags: one of TextMeshPro's tag names in any case,
        /// opening or closing, with or without a value, and a <c>&lt;#hex&gt;</c> colour. Any other <c>&lt;…&gt;</c> (a
        /// key such as <c>&lt;E&gt;</c>) stays as written. The same instance when nothing is dropped.
        /// </summary>
        internal static string StripTags(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            System.Text.StringBuilder plain = null;
            int kept = 0;
            for (int open = text.IndexOf('<'); open >= 0; open = text.IndexOf('<', open + 1))
            {
                int close = text.IndexOf('>', open + 1);
                if (close < 0)
                    break;
                if (!IsRichTextTag(text, open + 1, close))
                    continue;

                if (plain == null)
                    plain = new System.Text.StringBuilder(text.Length);
                plain.Append(text, kept, open - kept);
                kept = close + 1;
                open = close;
            }

            return plain == null ? text : plain.Append(text, kept, text.Length - kept).ToString();
        }

        // True when text[start, end) is the inside of a TextMeshPro tag: '#' and 3, 4, 6 or 8 hex digits, or one of
        // RichTextTags (after a '/' when closing) ending there or at an '=' or a space.
        private static bool IsRichTextTag(string text, int start, int end)
        {
            if (start < end && text[start] == '#')
            {
                int digits = end - start - 1;
                if (digits != 3 && digits != 4 && digits != 6 && digits != 8)
                    return false;
                for (int i = start + 1; i < end; i++)
                {
                    if (!IsHex(text[i]))
                        return false;
                }

                return true;
            }

            if (start < end && text[start] == '/')
                start++;
            int name = start;
            while (name < end && text[name] != '=' && text[name] != ' ')
                name++;
            int length = name - start;
            for (int i = 0; i < RichTextTags.Length; i++)
            {
                string tag = RichTextTags[i];
                if (tag.Length == length && string.Compare(text, start, tag, 0, length, System.StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
            }

            return false;
        }

        private static bool IsHex(char c) => c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F';
    }
}
