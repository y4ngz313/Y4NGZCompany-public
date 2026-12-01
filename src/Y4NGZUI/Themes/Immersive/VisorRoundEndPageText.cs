using System;
using System.Globalization;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame round-end page's text rules (<see cref="VisorRoundEndPageModel"/>): its fixed words, rich-text tags
    /// stripped, a text's width on the flat page, the "…" cut, the collected figures, the lit ticks, the outcome's repeat
    /// rule, the fines line's split, a row's notes, and the XP block's counter, gain and token count. Engine-free; each
    /// string rule allocates only the strings it returns, so the page runs them once per text change and never per frame;
    /// the counter and token rules allocate nothing.
    /// </summary>
    internal static class VisorRoundEndPageText
    {
        internal const string Ellipsis = "\u2026";
        internal const string Separator = "  \u00B7  ";
        internal const string ReportTitle = "PERFORMANCE REPORT";
        internal const string Collected = "COLLECTED";
        internal const string Contract = "CONTRACT";
        internal const string NoContract = "NONE";
        internal const string Columns0 = "CREW", Columns1 = "STATUS", Columns2 = "NOTES";
        internal const string Alive = "ALIVE", Deceased = "DECEASED", Missing = "MISSING";
        internal const string Fines = "FINES";
        internal const string Rank = "RANK", TokensGranted = "TOKENS GRANTED", TokenGranted = "TOKEN GRANTED";

        private const string NotesHeading = "Notes:";
        private const string CauseOfDeathHeading = "Cause of Death:";

        /// <summary><paramref name="text"/> without its rich-text tags (every <c>&lt;...&gt;</c>); null reads as empty.</summary>
        internal static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            int open = text.IndexOf('<');
            if (open < 0 || text.IndexOf('>', open) < 0)
                return text;

            var kept = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                int close = text[i] == '<' ? text.IndexOf('>', i) : -1;
                if (close > i)
                {
                    i = close;
                    continue;
                }

                kept.Append(text[i]);
            }

            return kept.ToString();
        }

        /// <summary>The text without its tags, trimmed and upper-cased; empty for null or blank.</summary>
        internal static string Upper(string text)
        {
            string plain = Plain(text);
            return string.IsNullOrWhiteSpace(plain) ? string.Empty : plain.Trim().ToUpperInvariant();
        }

        /// <summary>
        /// <paramref name="text"/>'s width on the flat page, frame px: each character <paramref name="advance"/> times
        /// <paramref name="cap"/> wide, <paramref name="spacing"/> between two.
        /// </summary>
        internal static float Width(string text, float cap, float spacing, float advance) =>
            Width(text != null ? text.Length : 0, cap, spacing, advance);

        /// <summary>The width of <paramref name="count"/> characters, as <see cref="Width(string, float, float, float)"/>.</summary>
        internal static float Width(int count, float cap, float spacing, float advance) =>
            count <= 0 ? 0f : count * advance * cap + (count - 1) * spacing;

        /// <summary>
        /// <paramref name="text"/> when it fits <paramref name="room"/>, else its longest start that fits with "…" after it
        /// (the single glyph's dots past its cell counted), the "…" alone when none does; empty for no text or no room.
        /// </summary>
        internal static string Cut(string text, float cap, float spacing, float advance, float room)
        {
            if (string.IsNullOrEmpty(text) || !(room > 0f))
                return string.Empty;
            if (Width(text, cap, spacing, advance) <= room)
                return text;

            float overhang = ImmersiveStyle.EllipsisOverhangPerCap * cap;
            int keep = text.Length - 1;
            while (keep > 0 && Width(text.Substring(0, keep).TrimEnd() + Ellipsis, cap, spacing, advance) + overhang > room)
                keep--;
            return keep > 0 ? text.Substring(0, keep).TrimEnd() + Ellipsis : Ellipsis;
        }

        /// <summary>
        /// Reads a collected cell's value as two amounts: <c>366/628</c>, <c>366 / 628</c>, <c>$366 / $628</c>, thousands
        /// separators and rich-text tags allowed. <paramref name="got"/> and <paramref name="of"/> come back as the page
        /// draws them (<c>$366</c>, <c>/ $628</c>) and <paramref name="share"/> as got over of, 0 to 1. False for anything else.
        /// </summary>
        internal static bool TryCollected(string value, out string got, out string of, out float share)
        {
            got = of = string.Empty;
            share = 0f;
            value = Plain(value);
            if (string.IsNullOrWhiteSpace(value))
                return false;

            int slash = value.IndexOf('/');
            if (slash < 0 || value.IndexOf('/', slash + 1) >= 0)
                return false;
            if (!TryAmount(value.Substring(0, slash), out string gotDigits, out double gotValue)
                || !TryAmount(value.Substring(slash + 1), out string ofDigits, out double ofValue))
                return false;

            got = "$" + gotDigits;
            of = "/ $" + ofDigits;
            share = ofValue > 0d ? (float)Math.Max(0d, Math.Min(1d, gotValue / ofValue)) : 0f;
            return true;
        }

        /// <summary>The lit ticks of ten for <paramref name="share"/>: rounded, at least one above nothing, at most ten.</summary>
        internal static int Lit(float share)
        {
            if (!(share > 0f))
                return 0;
            int lit = (int)Math.Round(share * VisorRoundEndTable.Ticks, MidpointRounding.AwayFromZero);
            return lit < 1 ? 1 : lit > VisorRoundEndTable.Ticks ? VisorRoundEndTable.Ticks : lit;
        }

        /// <summary>
        /// True when a cell's <paramref name="value"/> repeats <paramref name="outcome"/>: equal ignoring case, or one the
        /// other's start (<c>SUCCESS</c> and <c>SUCCESSFUL</c>). False for a blank either.
        /// </summary>
        internal static bool Repeats(string value, string outcome)
        {
            string a = Upper(value), b = Upper(outcome);
            if (a.Length == 0 || b.Length == 0)
                return false;
            return a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal);
        }

        /// <summary>
        /// Splits vanilla's penalty line (<c>2 casualties: -20%</c>, then <c>(1 bodies recovered)</c> on its own line) into
        /// the row's text (<c>2 CASUALTIES · 1 BODIES RECOVERED</c>) and its share (<c>-20%</c>); a line without a share
        /// keeps all of it as the text.
        /// </summary>
        internal static void SplitFines(string line, out string text, out string share)
        {
            text = share = string.Empty;
            line = Plain(line);
            if (string.IsNullOrWhiteSpace(line))
                return;

            var kept = new StringBuilder(line.Length);
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '-' && share.Length == 0 && i + 1 < line.Length && char.IsDigit(line[i + 1]))
                {
                    int end = i + 1;
                    while (end < line.Length && char.IsDigit(line[end]))
                        end++;
                    if (end < line.Length && line[end] == '%')
                    {
                        share = line.Substring(i, end - i + 1);
                        i = end;
                        continue;
                    }
                }

                char c = line[i];
                if (c == '(' || c == ')' || c == '\r')
                    continue;
                kept.Append(c == '\n' ? '\u0001' : c);
            }

            string[] parts = kept.ToString().Split('\u0001');
            var joined = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim().TrimEnd(':').Trim();
                if (part.Length == 0)
                    continue;
                if (joined.Length > 0)
                    joined.Append(Separator);
                joined.Append(part);
            }

            text = Upper(joined.ToString());
        }

        /// <summary>The amount due as the row draws it: vanilla's <c>DUE: $86</c> as <c>DUE $86</c>.</summary>
        internal static string Due(string total) => Upper(total).Replace(":", string.Empty).Replace("  ", " ");

        /// <summary>
        /// A crew row's notes: every line of the stock notes text (another mod's lines too), tags stripped, trimmed, a
        /// leading <c>*</c> or <c>&gt;</c> dropped and upper-cased; only the <c>Notes:</c> and <c>Cause of Death:</c>
        /// headings and empty lines are left out. Fills <paramref name="lines"/> from the start and returns how many notes
        /// the text holds, those past its length included.
        /// </summary>
        internal static int NoteLines(string notes, string[] lines)
        {
            Array.Clear(lines, 0, lines.Length);
            if (string.IsNullOrWhiteSpace(notes))
                return 0;

            int count = 0;
            string[] parts = notes.Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = Plain(parts[i]).Trim();
                if (part.Equals(NotesHeading, StringComparison.OrdinalIgnoreCase)
                    || part.Equals(CauseOfDeathHeading, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (part.StartsWith("*", StringComparison.Ordinal) || part.StartsWith(">", StringComparison.Ordinal))
                    part = part.Substring(1).Trim();
                if (part.Length == 0)
                    continue;
                if (count < lines.Length)
                    lines[count] = part.ToUpperInvariant();
                count++;
            }

            return count;
        }

        /// <summary>The joiner of joined notes: <c> · </c>.</summary>
        internal const string Dot = " \u00B7 ";

        /// <summary>
        /// A row's notes on one line: as many whole notes of <paramref name="count"/> (<paramref name="lines"/> holding
        /// them) as fit <paramref name="room"/>, joined by " · ", then " · +N" for the notes left out; never a partial note.
        /// </summary>
        internal static string JoinNotes(string[] lines, int count, float cap, float spacing, float advance, float room)
        {
            if (count <= 0)
                return string.Empty;

            for (int k = Math.Min(count, lines.Length); k >= 0; k--)
            {
                string joined = k > 0 ? string.Join(Dot, lines, 0, k) : string.Empty;
                if (k < count)
                    joined = (joined.Length > 0 ? joined + Dot : string.Empty) + More(count - k);
                if (Width(joined, cap, spacing, advance) <= room)
                    return joined;
            }

            return More(count);
        }

        /// <summary><c>+N</c>.</summary>
        internal static string More(int count) => "+" + count.ToString(CultureInfo.InvariantCulture);

        /// <summary>The line past the shown crew rows: <c>+N MORE</c>.</summary>
        internal static string MoreRows(int hidden) => More(hidden) + " MORE";

        /// <summary>The XP block's gain in the counter's unit: <c>+96 XP</c>, <c>-8 EXP</c>; empty for none.</summary>
        internal static string Gain(int gain, bool xp) =>
            gain == 0 ? string.Empty : (gain > 0 ? More(gain) : gain.ToString(CultureInfo.InvariantCulture)) + (xp ? " XP" : " EXP");

        /// <summary>
        /// Copies <see cref="Upper"/>'s result for <paramref name="text"/> into <paramref name="chars"/> from the start,
        /// growing it only when it is too short, and returns its length. Allocation-free while it fits.
        /// </summary>
        internal static int CopyUpper(string text, ref char[] chars)
        {
            int n = 0;
            for (int i = 0; text != null && i < text.Length; i++)
            {
                int close = text[i] == '<' ? text.IndexOf('>', i) : -1;
                if (close > i)
                {
                    i = close;
                    continue;
                }

                if (n == 0 && char.IsWhiteSpace(text[i]))
                    continue;
                if (n == chars.Length)
                    Array.Resize(ref chars, Math.Max(16, n * 2));
                chars[n++] = char.ToUpperInvariant(text[i]);
            }

            while (n > 0 && char.IsWhiteSpace(chars[n - 1]))
                n--;
            return n;
        }

        /// <summary>
        /// Writes the level counter <c>66 / 150 XP</c> for <paramref name="xp"/> of <paramref name="span"/> (both 0 or
        /// more) into <paramref name="chars"/> from the start and returns its length. Allocation-free once it holds 26.
        /// </summary>
        internal static int LevelCounter(int xp, int span, ref char[] chars)
        {
            if (chars.Length < LevelCounterChars)
                Array.Resize(ref chars, LevelCounterChars);
            int n = Digits(xp, chars, 0);
            chars[n++] = ' ';
            chars[n++] = '/';
            chars[n++] = ' ';
            n = Digits(span, chars, n);
            chars[n++] = ' ';
            chars[n++] = 'X';
            chars[n++] = 'P';
            return n;
        }

        /// <summary>The counter's unit: XP when its first <paramref name="length"/> characters end in XP but not EXP, else EXP.</summary>
        internal static bool EndsInXp(char[] chars, int length) =>
            length >= 2 && chars[length - 2] == 'X' && chars[length - 1] == 'P' && (length < 3 || chars[length - 3] != 'E');

        /// <summary>
        /// The token count Y4NGZUpgrades' strip states (<c>&lt;color=#ffff00&gt;5 TOKENS GRANTED&lt;/color&gt;</c>): its
        /// first run of digits outside the tags, at most nine; 0 for none, null or empty. Allocation-free.
        /// </summary>
        internal static int Tokens(string text)
        {
            int count = 0, digits = 0;
            for (int i = 0; text != null && i < text.Length; i++)
            {
                char c = text[i];
                int close = c == '<' ? text.IndexOf('>', i) : -1;
                if (close > i && digits == 0)
                {
                    i = close;
                    continue;
                }

                if (c < '0' || c > '9')
                {
                    if (digits > 0)
                        break;
                    continue;
                }

                if (++digits <= 9)
                    count = count * 10 + (c - '0');
            }

            return count;
        }

        /// <summary>The status word for vanilla's state name; empty for an unknown state.</summary>
        internal static string StateWord(string stateName) =>
            stateName == HudRoundEndState.StateAlive ? Alive
            : stateName == HudRoundEndState.StateDead ? Deceased
            : stateName == HudRoundEndState.StateMissing ? Missing
            : string.Empty;

        // The longest level counter: two ints of ten digits each and " /  XP".
        private const int LevelCounterChars = 26;

        // Writes value (0 or more) at chars[at] and returns the index past its last digit.
        private static int Digits(int value, char[] chars, int at)
        {
            int end = at;
            do
            {
                chars[end++] = (char)('0' + value % 10);
                value /= 10;
            }
            while (value > 0);

            for (int a = at, b = end - 1; a < b; a++, b--)
            {
                char swap = chars[a];
                chars[a] = chars[b];
                chars[b] = swap;
            }

            return end;
        }

        // One amount: an optional "$", digits with optional thousands separators; digits come back without the "$".
        private static bool TryAmount(string text, out string digits, out double value)
        {
            digits = text.Trim();
            value = 0d;
            if (digits.StartsWith("$", StringComparison.Ordinal))
                digits = digits.Substring(1).Trim();
            if (digits.Length == 0 || !char.IsDigit(digits[0]) || !char.IsDigit(digits[digits.Length - 1]))
                return false;
            for (int i = 0; i < digits.Length; i++)
            {
                char c = digits[i];
                if (!char.IsDigit(c) && c != ',' && c != '.' && c != '\u00A0' && c != ' ')
                    return false;
            }

            string plain = digits.Replace(",", string.Empty).Replace(".", string.Empty).Replace("\u00A0", string.Empty).Replace(" ", string.Empty);
            return double.TryParse(plain, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }
    }
}
