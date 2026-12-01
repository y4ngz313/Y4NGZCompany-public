using System;
using System.Text;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R4): the stock chat log under a non-default colour preset. Vanilla's
    /// <c>HUDManager.AddChatMessage</c> wraps a typed message's author in <c>&lt;color=#FF0000&gt;</c>, the message in
    /// <c>&lt;color=#FFFF00&gt;</c> and a system line in <c>&lt;color=#7069ff&gt;</c>; the preset's role inks replace
    /// exactly those three tags (name, message, system), in the displayed text only. Any other colour tag, including
    /// one another mod writes, is left alone. The game's stored history is never touched: this keeps the vanilla text
    /// it last saw and the text it wrote, so the original comes back exactly.
    ///
    /// <para>Engine-free on purpose (strings only), so <c>tests/GlobalUiToggleRegression</c> links it. A steady frame
    /// is a reference compare per string and allocates nothing; the rewrite runs only when vanilla's text or the tags
    /// change.</para>
    /// </summary>
    internal sealed class StockChatTags
    {
        private const string Open = "<color=#";
        private const int TagLength = 15; // <color=#RRGGBB>
        private const int HexAt = 8;
        private const int CloseAt = 14;

        private string _source;
        private string _written;
        private string _nameTag;
        private string _messageTag;
        private string _systemTag;

        /// <summary>
        /// The text the log must show now. <paramref name="shown"/> is what it shows; the result is the same
        /// reference when nothing is to change. With <paramref name="recolor"/> false the text this wrote goes back to
        /// vanilla's original; a text vanilla has written since is already stock and is returned as is.
        /// </summary>
        internal string Resolve(string shown, bool recolor, string nameTag, string messageTag, string systemTag)
        {
            bool ours = _written != null && Same(shown, _written);
            if (!recolor)
            {
                if (!ours)
                {
                    Reset();
                    return shown;
                }

                string original = _source;
                Reset();
                return original;
            }

            if (ours && Same(_nameTag, nameTag) && Same(_messageTag, messageTag) && Same(_systemTag, systemTag))
                return shown;

            string basis = ours ? _source : shown;
            string result = Rewrite(basis, nameTag, messageTag, systemTag);
            _source = basis;
            _written = result;
            _nameTag = nameTag;
            _messageTag = messageTag;
            _systemTag = systemTag;
            return result;
        }

        /// <summary>Forgets what this wrote, without touching any text (a new HUD, a destroyed log).</summary>
        internal void Reset()
        {
            _source = null;
            _written = null;
            _nameTag = null;
            _messageTag = null;
            _systemTag = null;
        }

        /// <summary>
        /// One pass over <paramref name="source"/>: vanilla's name (<c>#FF0000</c>), message (<c>#FFFF00</c>) and
        /// system (<c>#7069FF</c>, any letter case) tags become the given tags, whole; everything else, including every
        /// other colour tag and every closing tag, is copied. The same reference comes back when no tag matches.
        /// </summary>
        internal static string Rewrite(string source, string nameTag, string messageTag, string systemTag)
        {
            if (string.IsNullOrEmpty(source))
                return source;

            int at = source.IndexOf(Open, StringComparison.Ordinal);
            if (at < 0)
                return source;

            StringBuilder builder = null;
            int copied = 0;
            while (at >= 0)
            {
                string replacement = null;
                if (at + TagLength <= source.Length && source[at + CloseAt] == '>')
                {
                    if (string.CompareOrdinal(source, at + HexAt, "FF0000", 0, 6) == 0)
                        replacement = nameTag;
                    else if (string.CompareOrdinal(source, at + HexAt, "FFFF00", 0, 6) == 0)
                        replacement = messageTag;
                    else if (string.Compare(source, at + HexAt, "7069FF", 0, 6, StringComparison.OrdinalIgnoreCase) == 0)
                        replacement = systemTag;
                }

                if (replacement == null)
                {
                    at = source.IndexOf(Open, at + Open.Length, StringComparison.Ordinal);
                    continue;
                }

                if (builder == null)
                    builder = new StringBuilder(source.Length + 16);
                builder.Append(source, copied, at - copied).Append(replacement);
                copied = at + TagLength;
                at = source.IndexOf(Open, copied, StringComparison.Ordinal);
            }

            if (builder == null)
                return source;

            builder.Append(source, copied, source.Length - copied);
            return builder.ToString();
        }

        private static bool Same(string a, string b) =>
            ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.Ordinal);
    }
}
